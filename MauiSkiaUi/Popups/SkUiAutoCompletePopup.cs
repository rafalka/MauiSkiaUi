using System.Diagnostics;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>What an autocomplete's dropdown (<see cref="SkUiAutoCompleteDropdown"/>) needs from its control, on either layer.</summary>
internal interface ISkUiAutoCompleteOwner
{
    /// <summary>The drawn field: its geometry places the list, and a press on it does not close the list.</summary>
    ISkUiRenderable Node { get; }

    /// <summary>Whether the field lays out right to left.</summary>
    bool IsRightToLeft { get; }

    /// <summary>The control's own presenter; <c>null</c>: the list is drawn on the field's surface overlay.</summary>
    ISkUiPopupPresenter? PopupPresenter { get; }

    /// <summary>How plain rows draw their text (the field's font and text color).</summary>
    SkUiPickerRowStyle RowStyle { get; }

    /// <summary>The rows' template (SkUi* views bound to the item); <c>null</c>: the display text.</summary>
    DataTemplate? ItemTemplate { get; }

    /// <summary>Whether plain rows draw the matched part of their text bold.</summary>
    bool HighlightsMatch { get; }

    /// <summary>The user chose <paramref name="suggestion"/> (a tap on its row).</summary>
    void Choose(SkUiAutoCompleteSuggestion suggestion);

    /// <summary>The list went away by itself (a press outside it, the presenter's dismissal, the window resized): <c>IsOpen</c> follows.</summary>
    void DropdownClosed();
}

/// <summary>
/// An autocomplete's list of suggestions: drawn as a non-modal dropdown on the field's surface overlay (the field keeps keyboard
/// focus), placed under the field or above it and kept above the soft keyboard, following the field as scrollers around it scroll;
/// or, with the control's own presenter, handed to it as an anchored <see cref="SkUiPopupRequest"/>. It closes on a press outside the
/// list and the field, on any surface of the window (which goes on to its target), when the window resizes, when a sheet the field is in
/// closes and, drawn on the overlay, on Android's Back; the control closes it on everything else.
/// </summary>
internal sealed class SkUiAutoCompleteDropdown(ISkUiAutoCompleteOwner owner) : ISkUiBackTarget
{
    private SkUiAutoCompletePopup? _popup;
    private SkUiView? _root;
    private Layer? _layer;
    private SkUiPopupRequest? _request;
    private SkUiSurfaceOverlay? _overlay;
    private SkUiFocusManager? _focus;
    // The window outlives the page: its size is followed weakly, so an open list never keeps the field and its page alive.
    private SkUiWeakListener<SkUiAutoCompleteDropdown>? _windowListener;
    private readonly List<SkUiScrollController> _scrollers = [];
    private readonly List<ScrollView> _nativeScrollers = [];
    private readonly List<SkUiSheetController> _sheets = []; // around the field
    private IDisposable? _backHandler;

    /// <summary>Whether the list shows.</summary>
    public bool IsShown => _popup is not null;

    /// <summary>
    /// The <see cref="SkUiSheetController.OpenedAt"/> of the last sheet open as the list was asked to open: over that one, under those opened later,
    /// also when the list shows late (a provider's answer) or again (a changed look). The control sets it.
    /// </summary>
    public long OpenedAfter { get; set; }

    /// <summary>The list while it shows (tests).</summary>
    internal SkUiAutoCompletePopup? Popup => _popup;

    private ISkUiRenderable Field => owner.Node;

    /// <summary>The highlighted suggestion's index (-1: none, or not shown).</summary>
    public int Highlighted => _popup?.Highlighted ?? -1;

    /// <summary>The highlighted suggestion, if any.</summary>
    public SkUiAutoCompleteSuggestion? HighlightedSuggestion => _popup?.HighlightedSuggestion;

    /// <summary>
    /// Shows <paramref name="suggestions"/>: opens the list, or shows them in the open one (the highlight starts again); none closes
    /// it. Returns whether the list shows (not on a surface: it cannot).
    /// </summary>
    public bool Show(IReadOnlyList<SkUiAutoCompleteSuggestion> suggestions)
    {
        if (suggestions.Count == 0)
        {
            Close();
            return false;
        }
        if (_popup is { } shown)
        {
            shown.Show(suggestions);
            Place();
            return true;
        }
        if (SkUiDiagnostics.GetSurfaceRoot(owner.Node) is not { } root || AnchorOf(owner.Node) is not { } anchor)
            return false;
        _root = root;
        SkUiAutoCompletePopup popup;
        using (SkUiPopupParts.EnterOpener(owner.Node))
            popup = _popup = new SkUiAutoCompletePopup(owner.RowStyle, owner.ItemTemplate, owner.HighlightsMatch, owner.IsRightToLeft, owner.Choose);
        popup.Show(suggestions);
        var presenter = owner.PopupPresenter;
        Watch(root, anchor, follows: presenter is null);
        if (presenter is null)
        {
            _layer = new Layer(this, root, OpenedAfter);
            _layer.Children.Add(popup);
            root.SurfaceOverlay.Add(_layer);
            _overlay!.Arranged += Place;
            popup.IsShownChanged += OnPopupShownChanged;
            using (SkUiLookScope.Enter(popup))
                popup.Shadow = SkUiLook.Current.GetPopupShadow(SkUiPopupPlacement.Anchored)!; // none: no shadow
            Place();
        }
        else
        {
            SkUiPopupRequest request;
            using (SkUiPopupParts.EnterOpener(popup))
            {
                request = _request = new SkUiPopupRequest(anchor, root, popup, Layout(root, popup, inWindow: true)) { IsAnimated = !SkUiMotion.IsMotionReduced };
                request.CornerRadius = request.Look.GetPopupCornerRadius(SkUiPopupPlacement.Anchored);
                request.Shadow = request.Look.GetPopupShadow(SkUiPopupPlacement.Anchored);
            }
            SkUiPopupParts.Fit(popup, request.Bounds, request.CornerRadius);
            _ = RunAsync(presenter, request);
        }
        return true;
    }

    /// <summary>Moves the highlight by <paramref name="rows"/> (clamped; above the first row: none); returns whether the list shows.</summary>
    public bool MoveHighlight(int rows)
    {
        if (_popup is not { } popup)
            return false;
        var count = popup.Count;
        var from = popup.Highlighted;
        var to = from < 0 && rows > 0 ? rows - 1 : from + rows;
        popup.Highlight(Math.Clamp(to, -1, count - 1));
        return true;
    }

    /// <summary>How many rows Page Up / Page Down move: the rows that show (at the height the list was placed at), less one.</summary>
    public int PageRows => _popup is { HeightRequest: > 0 } popup ? Math.Max(1, (int)(popup.HeightRequest / popup.EffectiveLook.PopupItemHeight) - 1) : 1;

    /// <summary>Closes the list, or stops waiting for it (the control's call: it updates <c>IsOpen</c> itself).</summary>
    public void Close()
    {
        UnfollowSheets();
        if (_popup is not { } popup)
            return;
        _popup = null;
        popup.IsShownChanged -= OnPopupShownChanged;
        StopWatching();
        if (_layer is { } layer)
        {
            _layer = null;
            _overlay?.Remove(layer);
            layer.Children.Clear();
        }
        _overlay = null;
        if (_request is { } request)
        {
            _request = null;
            request.Close();
        }
        _root = null;
        popup.Release();
    }

    /// <summary>The list went away without the control: closed, and the control hears of it.</summary>
    private void Dismiss()
    {
        if (_popup is null)
            return;
        Close();
        owner.DropdownClosed();
    }

    private async Task RunAsync(ISkUiPopupPresenter presenter, SkUiPopupRequest request)
    {
        try
        {
            await presenter.ShowAsync(request, request.CloseRequested);
        }
        catch (OperationCanceledException)
        {
            // Closed: the same as returning.
        }
        catch (Exception exception)
        {
            Trace.WriteLine($"SkiaUi: showing an autocomplete's suggestions failed: {exception.Message}");
        }
        finally
        {
            request.MarkCompleted();
            // The presenter closed it (a dismissal): the control hears of it; closed by the control, it is no longer this one.
            if (ReferenceEquals(_request, request))
                Dismiss();
        }
    }

    /// <summary>Places the list for its rows now: on the overlay, at its new bounds; on a presenter, moved when it follows them.</summary>
    private void Place()
    {
        if (_popup is not { } popup || _root is not { } root)
            return;
        var radius = popup.EffectiveLook.GetPopupCornerRadius(SkUiPopupPlacement.Anchored);
        if (_request is { } request)
        {
            var moved = Layout(root, popup, inWindow: true).Bounds;
            SkUiPopupParts.Fit(popup, moved, radius);
            if (request.FollowsBounds)
                request.MoveTo(moved);
            return;
        }
        var bounds = Layout(root, popup, inWindow: false).Bounds;
        // Exact: re-placed after every layout pass, it changes nothing (no new clip, no invalidation) while the field stays put.
        if (SkUiAbsoluteLayout.GetLayoutBounds(popup) == bounds)
            return;
        SkUiPopupParts.Fit(popup, bounds, radius);
        SkUiAbsoluteLayout.SetLayoutBounds(popup, bounds);
    }

    /// <summary>
    /// Where the list goes: as wide as the field, under it (above when there is more room there), as tall as its rows up to the room;
    /// <paramref name="inWindow"/>: in window coordinates within the window (a presenter's), else in the surface's within the surface
    /// above the soft keyboard.
    /// </summary>
    private SkUiPopupLayout Layout(SkUiView root, SkUiAutoCompletePopup popup, bool inWindow)
    {
        var look = popup.EffectiveLook;
        var rootBounds = SkUiDiagnostics.GetRootBounds(owner.Node) ?? Rect.Zero;
        var width = rootBounds.Width;
        var preferred = new Size(width, popup.PreferredHeight(width));
        Rect anchorBounds;
        Size room;
        Thickness safeArea;
        if (inWindow)
        {
            var origin = SkUiWindowMetrics.SurfaceOrigin(root);
            anchorBounds = rootBounds.Offset(origin.X, origin.Y);
            room = SkUiWindowMetrics.PopupWindowSize(root);
            safeArea = SkUiWindowMetrics.SafeAreaInsets(root);
        }
        else
        {
            anchorBounds = rootBounds;
            var keyboardTop = _focus?.KeyboardTop ?? double.PositiveInfinity;
            room = new Size(root.Width, Math.Max(0, Math.Min(root.Height, keyboardTop)));
            safeArea = default;
        }
        return SkUiPopupGeometry.Layout(new SkUiPopupPlacementInput(anchorBounds, rootBounds, room, safeArea, look.PopupMargin, look.PopupAnchorGap,
            SkUiPopupPlacement.Anchored, LayoutOptions.Start, LayoutOptions.Start, preferred, double.PositiveInfinity, default, owner.IsRightToLeft,
            width, width));
    }

    /// <summary>
    /// Follows what moves the field (<paramref name="follows"/>: the list moves with it; else it closes, as a presenter's popup cannot
    /// follow) and watches presses on the surface and the window's size.
    /// </summary>
    private void Watch(SkUiView root, View anchor, bool follows)
    {
        FollowSheets();
        for (var current = owner.Node.RenderParent; current is not null; current = current.RenderParent)
            if (current is ISkUiScrollHost host)
            {
                host.Scroller.Scrolled += follows ? Place : Dismiss;
                _scrollers.Add(host.Scroller);
            }
        if (!follows)
            for (var element = root.Parent; element is not null; element = element.Parent)
                if (element is ScrollView scrollView)
                {
                    scrollView.Scrolled += OnNativeScrolled;
                    _nativeScrollers.Add(scrollView);
                }
        _overlay = root.SurfaceOverlay;
        SkUiSurfaceOverlay.SurfacePressed += OnSurfacePressed;
        if (follows) // a presenter's popup takes Back itself
            _backHandler = SkUiSheetBackHandler.Register(this);
        if (follows && root.FocusManagerIfCreated is { } focus)
        {
            _focus = focus;
            focus.KeyboardTopChanged += Place;
        }
        if (anchor.Window is { } window)
            (_windowListener ??= new SkUiWeakListener<SkUiAutoCompleteDropdown>(this, static (dropdown, change) =>
            {
                if (change.PropertyName is nameof(Window.Width) or nameof(Window.Height))
                    dropdown.Dismiss();
            })).Listen(window);
    }

    /// <summary>
    /// The list is wanted (it shows, or a provider is asked for it): it closes when a sheet around the field does, so an answer that comes
    /// later does not open it over the page. Until <see cref="Close"/>.
    /// </summary>
    public void FollowSheets()
    {
        UnfollowSheets();
        for (var current = owner.Node.RenderParent; current is not null; current = current.RenderParent)
            // A Core sheet and its host have the same controller.
            if (current is ISkUiSheetPane { SheetController: var sheet } && !_sheets.Contains(sheet))
            {
                sheet.Leaves += OnSheetLeaves;
                _sheets.Add(sheet);
            }
    }

    private void UnfollowSheets()
    {
        foreach (var sheet in _sheets)
            sheet.Leaves -= OnSheetLeaves;
        _sheets.Clear();
    }

    private void OnSheetLeaves() => owner.DropdownClosed();

    private void StopWatching()
    {
        foreach (var scroller in _scrollers)
        {
            scroller.Scrolled -= Place;
            scroller.Scrolled -= Dismiss;
        }
        _scrollers.Clear();
        _backHandler?.Dispose();
        _backHandler = null;
        foreach (var scrollView in _nativeScrollers)
            scrollView.Scrolled -= OnNativeScrolled;
        _nativeScrollers.Clear();
        SkUiSurfaceOverlay.SurfacePressed -= OnSurfacePressed;
        if (_overlay is not null)
            _overlay.Arranged -= Place;
        if (_focus is not null)
            _focus.KeyboardTopChanged -= Place;
        _focus = null;
        _windowListener?.Listen(null);
    }

    /// <summary>
    /// Back was pressed with the list open: it closes, as with the screen reader's escape (not behind an open modal sheet, nor under
    /// another open sheet unless the field has the focus). Returns whether it did.
    /// </summary>
    public bool OnBackPressed() => _overlay?.Escape(_root?.FocusManagerIfCreated?.Focused) == true;

    /// <summary>
    /// A press on a surface of the window, the field's or another: outside the list and the field, the list closes (the press goes on to
    /// what it hit).
    /// </summary>
    private void OnSurfacePressed(object? sender, SkUiSurfacePress press)
    {
        if (sender is not SkUiView pressed || _root is not { } root)
            return;
        if (IsInside(press.Leaf))
            return;
        if (!ReferenceEquals(pressed, root))
        {
            if (!ReferenceEquals(pressed.Window, root.Window))
                return;
            // A surface in a native view that the list or the field hosts.
            for (var around = pressed.Parent; around is not null; around = around.Parent)
                if (IsInside(around as ISkUiRenderable))
                    return;
            // A surface around the field's (which a native view hosted there holds) can see a press on it too, as one on what holds it.
            for (var around = root.Parent; around is not null; around = around.Parent)
                if (around is SkUiMauiContentView host && ReferenceEquals(SkUiDiagnostics.GetSurfaceRoot(host), pressed))
                {
                    if (SkUiDiagnostics.GetRootBounds(host) is { } bounds && bounds.Contains(press.Position))
                        return;
                    break;
                }
        }
        Dismiss();
    }

    /// <summary>Whether <paramref name="node"/> is the list, the field or something drawn in them.</summary>
    private bool IsInside(ISkUiRenderable? node)
    {
        for (var current = node; current is not null; current = current.RenderParent)
            if (ReferenceEquals(current, _popup) || ReferenceEquals(current, owner.Node))
                return true;
        return false;
    }

    private void OnNativeScrolled(object? sender, ScrolledEventArgs args) => Dismiss();

    /// <summary>
    /// The list on the overlay stopped showing: when its surface is released (the page went away) nothing else would close it, so
    /// it closes, letting go of what it watches.
    /// </summary>
    private void OnPopupShownChanged(object? sender, EventArgs args)
    {
        if (_popup is { IsShown: false } && _root?.HasLiveSurface != true)
            Dismiss();
    }

    /// <summary>The MAUI view a request anchors to: the control itself, or for a Core node its host (the nearest drawn view).</summary>
    private static View? AnchorOf(ISkUiRenderable node)
    {
        for (ISkUiRenderable? current = node; current is not null; current = current.RenderParent)
            if (current is SkUiView view)
                return view;
        return null;
    }

    /// <summary>The overlay layer's view the list sits in: the whole surface, letting pointers through outside the list.</summary>
    /// <param name="dropdown">The list's dropdown.</param>
    /// <param name="root">The surface it shows on.</param>
    /// <param name="openedAfter"><see cref="OpenedAfter"/>.</param>
    internal sealed class Layer(SkUiAutoCompleteDropdown dropdown, SkUiView root, long openedAfter) : SkUiAbsoluteLayout, ISkUiControlOverlay, ISkUiAboveSheet
    {
        /// <inheritdoc />
        ISkUiRenderable ISkUiControlOverlay.Control => dropdown.Field;

        /// <inheritdoc />
        /// <remarks>A reader on a suggestion goes back to the field, as the suggestion is gone.</remarks>
        bool ISkUiControlOverlay.Escape(ISkUiRenderable? from)
        {
            if (!dropdown.IsShown)
                return false;
            var wasInside = SkUiSurfaceOverlay.IsInside(from, this);
            var field = dropdown.Field;
            dropdown.Dismiss();
            if (wasInside && field is ISkUiAccessibleNode accessible)
                SkUiSemantics.SetSemanticFocus(accessible);
            return true;
        }

        /// <inheritdoc />
        /// <remarks>
        /// Always over the open sheets the field is in, also one that opened after the list; never over a modal one opened over those, which
        /// the field is behind.
        /// </remarks>
        long ISkUiAboveSheet.AboveSheet
        {
            get
            {
                var own = 0L;
                for (var node = dropdown.Field.RenderParent; node is not null; node = node.RenderParent)
                    if (node is ISkUiSheetPane { SheetController: { IsClosed: false } sheet })
                        own = Math.Max(own, sheet.OpenedAt);
                return Math.Min(Math.Max(openedAfter, own), root.FirstModalOpenedAfter(own) - 1);
            }
        }

        internal override bool HitsSelfAt(Point local) => false;

        /// <inheritdoc />
        /// <remarks>The list only: the layer lets everything else through.</remarks>
        internal override void AddOverlayCoverage(List<Rect> rects)
        {
            foreach (var child in Children)
            {
                if (child is SkUiView { IsVisible: true } view)
                    view.AddOverlayCoverage(rects);
            }
        }
    }
}

/// <summary>
/// The suggestions of an autocomplete: a virtualized list of rows (the display text, its match bold; or the app's template), the
/// keyboard's highlight drawn as the selection. A tap on a row chooses it. It takes no keyboard focus: the field keeps it and moves
/// the highlight. Holds the suggestions it shows, and the control only until it is released.
/// </summary>
internal sealed class SkUiAutoCompletePopup : SkUiContentView
{
    private readonly SkUiCollectionView _list;
    private readonly SkUiPickerRowStyle _style;
    private readonly DataTemplate? _template;
    private readonly bool _highlightsMatch;
    private readonly bool _inSheet; // the sheet's panel is its background
    private Action<SkUiAutoCompleteSuggestion>? _choose;
    private Row[] _rows = [];
    private RowView? _probe;

    public SkUiAutoCompletePopup(SkUiPickerRowStyle style, DataTemplate? template, bool highlightsMatch, bool rightToLeft, Action<SkUiAutoCompleteSuggestion> choose,
        bool inSheet = false)
    {
        _inSheet = inSheet;
        _style = style;
        _template = template;
        _highlightsMatch = highlightsMatch;
        _choose = choose;
        SkUiPopupParts.TakeOpenersLook(this);
        var look = SkUiLook.Current;
        FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        BackgroundColor = inSheet ? Colors.Transparent : SkUiColors.DefaultBackground;
        _list = new SkUiCollectionView
        {
            SelectionBackground = style.SelectionBackground ?? new SolidColorBrush(look.PopupHighlightColor),
            ItemTemplate = new DataTemplate(NewRow),
            SelectionMode = SkUiSelectionMode.Single,
            // The field keeps keyboard focus (a press on a row would focus the list on Windows).
            IsTabStop = false
        };
        if (template is null)
            _list.ItemExtent = look.PopupItemHeight;
        _list.ItemTapped += OnItemTapped;
        Content = _list;
    }

    /// <summary>What the list took from the color scheme and the look as it was built (background, highlight): again when they change.</summary>
    private protected override void ForgetLookDefaults()
    {
        base.ForgetLookDefaults();
        using var scope = SkUiLookScope.Enter(this);
        BackgroundColor = _inSheet ? Colors.Transparent : SkUiColors.DefaultBackground;
        // Not made yet while the constructor takes the opener's look.
        if (_list is not null && _style.SelectionBackground is null)
            _list.SelectionBackground = new SolidColorBrush(SkUiLook.Current.PopupHighlightColor);
    }

    /// <summary>The list (tests).</summary>
    internal SkUiCollectionView List => _list;

    /// <summary>How many suggestions show.</summary>
    public int Count => _rows.Length;

    /// <summary>The suggestions shown.</summary>
    public IEnumerable<SkUiAutoCompleteSuggestion> Suggestions => _rows.Select(static row => row.Suggestion);

    /// <summary>The highlighted row (-1: none).</summary>
    public int Highlighted { get; private set; } = -1;

    /// <summary>The highlighted suggestion, if any.</summary>
    public SkUiAutoCompleteSuggestion? HighlightedSuggestion => Highlighted >= 0 && Highlighted < _rows.Length ? _rows[Highlighted].Suggestion : null;

    /// <summary>Shows <paramref name="suggestions"/>, from the top, with no highlight.</summary>
    public void Show(IReadOnlyList<SkUiAutoCompleteSuggestion> suggestions)
    {
        var rows = new Row[suggestions.Count];
        for (var index = 0; index < rows.Length; index++)
            rows[index] = new Row(suggestions[index]);
        _rows = rows;
        Highlighted = -1;
        _list.SelectedItem = null;
        _list.ItemsSource = rows;
        if (rows.Length > 0)
            _ = _list.ScrollToIndex(0, ScrollToPosition.Start, animated: false);
    }

    /// <summary>Highlights row <paramref name="index"/> (-1: none) and scrolls it into view.</summary>
    public void Highlight(int index)
    {
        Highlighted = index >= 0 && index < _rows.Length ? index : -1;
        _list.SelectedItem = Highlighted >= 0 ? _rows[Highlighted] : null;
        if (Highlighted >= 0)
            _ = _list.ScrollToIndex(Highlighted, ScrollToPosition.MakeVisible, animated: false);
    }

    /// <summary>A row, built from the list's look (the list makes rows as it scrolls, not only in a measure).</summary>
    private RowView NewRow()
    {
        using var scope = SkUiLookScope.Enter(this);
        return new RowView(_template, _style, _highlightsMatch);
    }

    /// <summary>The height of the rows at <paramref name="width"/>: plain rows the look's item height, templated rows measured one by one.</summary>
    public double PreferredHeight(double width)
    {
        if (_template is null)
            return _rows.Length * EffectiveLook.PopupItemHeight;
        if (_probe is not { } probe)
        {
            probe = _probe = NewRow();
            // In no tree: the list's look and scheme, as its rows.
            probe.Look = Look;
            probe.ColorScheme = ColorScheme;
        }
        var height = 0d;
        foreach (var row in _rows)
        {
            probe.BindingContext = row;
            height += ((IView)probe).Measure(width, double.PositiveInfinity).Height;
        }
        probe.BindingContext = null;
        return height;
    }

    private void OnItemTapped(object? sender, SkUiItemTappedEventArgs args)
    {
        if (args.Item is Row row)
            _choose?.Invoke(row.Suggestion);
    }

    /// <summary>The list closed: lets go of the control and the suggestions.</summary>
    public void Release()
    {
        _choose = null;
        _rows = [];
        _list.ItemsSource = null;
        _probe = null;
    }

    /// <summary>A row's item: one suggestion.</summary>
    internal sealed class Row(SkUiAutoCompleteSuggestion suggestion)
    {
        public SkUiAutoCompleteSuggestion Suggestion { get; } = suggestion;

        public override string ToString() => Suggestion.Text;
    }

    /// <summary>A row: the display text with its match bold, or the app's template bound to the item.</summary>
    private sealed class RowView : SkUiContentView
    {
        private readonly DataTemplate? _template;
        private readonly SkUiLabel? _label;
        private readonly bool _highlightsMatch;
        private DataTemplate? _shownTemplate;

        public RowView(DataTemplate? template, SkUiPickerRowStyle style, bool highlightsMatch)
        {
            _template = template;
            _highlightsMatch = highlightsMatch;
            if (template is not null)
                return;
            _label = new SkUiLabel
            {
                FontFamily = style.FontFamily,
                FontSize = style.FontSize,
                FontAttributes = style.FontAttributes,
                FontAutoScalingEnabled = style.FontAutoScalingEnabled,
                CharacterSpacing = style.CharacterSpacing,
                TextColor = style.TextColor!, // none: the scheme's foreground as it draws
                Padding = SkUiLook.Current.PopupItemPadding,
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation,
                MaxLines = 1
            };
            Content = _label;
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            var row = BindingContext as Row;
            if (_label is not null)
            {
                ShowText(_label, row?.Suggestion);
                return;
            }
            var item = row?.Suggestion.Item;
            var template = _template is DataTemplateSelector selector && item is not null ? selector.SelectTemplate(item, this) : _template;
            if (!ReferenceEquals(template, _shownTemplate) || Content is null)
            {
                _shownTemplate = template;
                // The item before the content is attached: it never inherits the internal Row (see the picker's rows, issue #108).
                var created = template?.CreateContent() as ISkUiView;
                if (created is BindableObject fresh)
                    fresh.BindingContext = item;
                Content = created;
            }
            else if (Content is BindableObject content)
            {
                content.BindingContext = item;
            }
        }

        private void ShowText(SkUiLabel label, SkUiAutoCompleteSuggestion? shown)
        {
            if (shown is not { } suggestion)
            {
                label.FormattedText = null;
                label.Text = string.Empty;
                return;
            }
            var text = suggestion.Text;
            var start = suggestion.MatchStart;
            var length = suggestion.MatchLength;
            if (!_highlightsMatch || length <= 0 || start < 0 || start + length > text.Length)
            {
                label.FormattedText = null;
                label.Text = text;
                return;
            }
            var formatted = new FormattedString();
            if (start > 0)
                formatted.Spans.Add(new Span { Text = text[..start] });
            formatted.Spans.Add(new Span { Text = text.Substring(start, length), FontAttributes = FontAttributes.Bold });
            if (start + length < text.Length)
                formatted.Spans.Add(new Span { Text = text[(start + length)..] });
            label.Text = string.Empty;
            label.FormattedText = formatted;
        }
    }
}
