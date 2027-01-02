using System.ComponentModel;
using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// Base page that hosts a SkiaUi preview, optional MAUI counterpart, and property editors. The editors are drawn (one
/// SkiaUi surface below the previews); the previews stay apart: the SkiaUi preview is a surface of its own (its
/// <see cref="SkUiView.HwAccelerated"/> is an editor) and the MAUI counterpart is a native control in a MAUI grid. An editor
/// with a description (<see cref="EditorHelp"/>) has a (?) button that shows it (<see cref="EditorHelpBubble"/>).
/// Editors are two-way: one named after a property follows it when it changes on a preview (<see cref="SyncFrom"/>).
/// </summary>
public abstract class ComponentDemoPage : ContentPage
{
    /// <summary>Primary body text color for captions and editors.</summary>
    protected static readonly Color Ink = DemoColors.Ink;
    /// <summary>Interactive accent used by editors and sample fills.</summary>
    protected static readonly Color Accent = DemoColors.Accent;
    private const string LookPressedScale = "The look's (-1)";

    /// <summary>The values a <c>PressedScale</c> editor offers by name: the look's, none, then scales down.</summary>
    private static readonly Dictionary<string, double> PressedScales = new()
    {
        [LookPressedScale] = -1, ["None (1)"] = 1, ["97%"] = 0.97, ["95%"] = 0.95, ["90%"] = 0.9, ["80%"] = 0.8
    };
    private readonly Grid _comparisons = new() { ColumnSpacing = 16, RowSpacing = 12 };
    // Control-specific editors (added by the derived page) come first; the common ones the base page adds for every
    // control (HwAccelerated, sizes, opacity, ...) follow under their own heading.
    // Spaced on both sides of the line between two editors.
    private readonly SkUiVerticalStackLayout _specificEditors = new() { Spacing = 7 };
    private readonly SkUiVerticalStackLayout _commonEditors = new() { Spacing = 7 };
    private readonly SkUiVerticalStackLayout _editors = new() { Spacing = 16, Padding = new Thickness(0, 8, 0, 24) };
    // A thicker line than the one between editors, above the common editors' heading once the page has editors of its own.
    private readonly SkUiBox _sectionSeparator = new()
    {
        HeightRequest = 2, Color = DemoColors.Caption, Opacity = 0.5, InputTransparent = true, IsVisible = false, Margin = new Thickness(0, 8, 0, 0)
    };
    private bool _addingCommonEditors;
    private readonly List<Action> _resets = [];
    private readonly List<(string Name, Func<bool> Check)> _checks = [];
    // Two-way editors by name (a nameof(...) editor's name is its property's): each shows the value read from the SkUi
    // preview (false) or the MAUI one (true) when that property changes there.
    private readonly Dictionary<string, List<Action<bool>>> _syncs = [];
    // Properties whose getter gives an effective value instead of the one set: MAUI coerces IsEnabled to false while a
    // command cannot execute or a parent is disabled, and applying that would keep the control disabled afterwards.
    private static readonly HashSet<string> OneWay = [nameof(VisualElement.IsEnabled)];
    private readonly View? _nativePanel;
    private readonly Grid _skiaPanel;
    private readonly SkUiLabel _result;
    private readonly SkUiLabel _skiaStatus;
    private readonly SkUiLabel? _nativeStatus;
    private readonly EditorHelpBubble _help;
    // Where editors named after a property find its documentation: the control, the page's other documented types, the MAUI control.
    private readonly List<Type> _documentedTypes;
    private SkUiContentView _host;
    private bool _hwAccelerated = true;

    /// <summary>Narrowest page width that shows the SkUi and MAUI previews side by side (narrower pages stack them).</summary>
    internal const double SideBySideMinWidth = 720;

    internal SkUiView SkiaControl { get; }
    /// <summary>The drawn surface holding <see cref="SkiaControl"/> (recreated when <c>HwAccelerated</c> changes).</summary>
    internal SkUiContentView PreviewHost => _host;
    internal View? NativeControl { get; }
    internal bool IsWide { get; private set; }
    internal SkUiLayout Editors => _editors;
    internal EditorHelpBubble Help => _help;
    /// <summary>Every editor's title and description (<c>null</c>: no (?) button).</summary>
    internal List<(string Title, bool Property, EditorHelpEntry? Help)> EditorDescriptions { get; } = [];

    /// <summary>Whether the preview host uses a GPU Skia surface (<see cref="SkUiView.HwAccelerated"/>).</summary>
    protected bool HwAccelerated => _hwAccelerated;

    /// <param name="widthRange">
    /// The <c>WidthRequest</c> editor's range and initial value; given, the preview starts at that width (else at its own,
    /// with a range from its natural width once loaded).
    /// </param>
    /// <param name="heightRange">
    /// The range and initial value of a fixed <c>HeightRequest</c> (else from the natural height once loaded). The preview
    /// starts at its own height unless <paramref name="height"/> says otherwise; with <see cref="PreviewHeight.Fill"/> the
    /// initial value is the preview area's height.
    /// </param>
    /// <param name="minimumWidth">
    /// Without a width range: the preview starts at a fixed <c>WidthRequest</c> of its natural width, at least this, for
    /// controls whose natural width is too narrow to try them (a text input sized to its short placeholder).
    /// </param>
    /// <param name="height">How the preview's height starts: its own (the default), filling the area, or fixed.</param>
    protected ComponentDemoPage(string name, SkUiView skia, View? native = null, (double Min, double Max, double Initial)? widthRange = null,
        (double Min, double Max, double Initial)? heightRange = null, double minimumWidth = 0, PreviewHeight height = PreviewHeight.Own)
    {
        _minimumWidth = minimumWidth;
        _heightMode = height;
        // The gallery's title for the page (control and purpose), so the two never disagree.
        Title = ComponentDemos.All.FirstOrDefault(demo => demo.PageType == GetType())?.Title ?? name;
        Background = DemoColors.PageBackground;
        SkiaControl = skia;
        NativeControl = native;
        skia.AutomationId = "SkiaPreview";
        if (native is not null) native.AutomationId = "NativePreview";
        _host = CreatePreviewHost(skia, hwAccelerated: true);
        _host.PaintInvalidated += OnPreviewPaintInvalidated;
        skia.HorizontalOptions = LayoutOptions.Center;
        if (native is not null)
        {
            native.HorizontalOptions = LayoutOptions.Center;
            native.HandlerChanged += (_, _) => UseLightAppearance(native);
        }
        _skiaPanel = MakePanel("SkUi", _host, out _skiaStatus);
        _comparisons.Add(_skiaPanel);
        if (native is not null)
        {
            // Clipped like the drawn host, so a native control larger than its area cannot cover the other panel or the editors.
            var nativeArea = new Grid { IsClippedToBounds = true, Children = { native } };
            _nativePanel = MakePanel("MAUI", nativeArea, out var status);
            _nativeStatus = status;
            _comparisons.Add(_nativePanel);
        }
        _result = Caption("", "PropertyCheckResult");
        // Shown with a check's result only, so the editors reach the page's bottom.
        _result.HeightRequest = 40;
        _result.Margin = new Thickness(0, 8, 0, 0);
        _result.IsVisible = false;
        // The editors and the check result: one drawn surface, down to the window's bottom edge (under Android's navigation
        // bar) and keeping its content clear of the bars there itself.
        var propertyArea = new SkUiScrollView { Content = _editors, AutomationId = "PropertyEditors" };
        var editorsArea = new SkUiGrid
        {
            Background = DemoColors.PageBackground, RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.Container),
            Children = { propertyArea, _result }
        };
        Grid.SetRow(_result, 1);
        _help = new EditorHelpBubble(editorsArea);
        propertyArea.Scrolled += (_, _) => _help.Hide();
        // The control the gallery lists the page for (the preview may be a container of it), then the preview's own type.
        _documentedTypes = ComponentDemos.All.Where(demo => demo.PageType == GetType()).Select(demo => demo.ComponentType)
            .Append(skia.GetType()).Distinct().ToList();
        if (native is not null)
            _documentedTypes.Add(native.GetType());
        // The previews' row is as tall as their area (ApplyAreaHeight) until the splitter below it resizes it; the
        // splitter's height is the spacing between the previews and the editors.
        _previewRow = new RowDefinition(GridLength.Auto);
        var editorsRow = new RowDefinition(GridLength.Star);
        SkUiGridSplitter.SetMinimumLength(editorsRow, MinEditorsHeight);
        _previewRow.SizeChanged += OnPreviewRowChanged;
        var root = new Grid
        {
            Padding = new Thickness(EditorsPadding / 2, 12, EditorsPadding / 2, 0), RowDefinitions = [_previewRow, new(GridLength.Auto), editorsRow],
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.None)
        };
        root.Add(_comparisons);
        root.Add(CreateSplitter(), 0, 1);
        root.Add(editorsArea, 0, 2);
        Content = root;
        // Rarely used, so in the page's "three dots" menu.
        ToolbarItems.Add(MenuItem("Reset", ResetProperties));
        ToolbarItems.Add(MenuItem("Check properties", () => CheckProperties()));
        // Blocks the UI thread to demonstrate that HW surfaces keep compositing, spinning and flinging on the
        // render thread (start a fling or watch a spinner, then choose this).
        ToolbarItems.Add(MenuItem("Stall 2s", () => Thread.Sleep(2000), "StallUi"));
        SizeChanged += (_, _) =>
        {
            UpdateComparisonLayout(Width);
            UpdateEditorLayout(Width - EditorsPadding);
            // After this layout pass: a size changed inside it does not reach the drawn preview host.
            if (!_areaFitted)
                Dispatcher.Dispatch(FitAreaToPage);
        };
        UpdateComparisonLayout(0);
        skia.SizeChanged += (_, _) => UpdateBounds();
        if (native is not null) native.SizeChanged += (_, _) => UpdateBounds();
        SyncFrom(skia);
        if (native is not null) SyncFrom(native, native: true);
        _editors.Children.Add(_specificEditors);
        _editors.Children.Add(_sectionSeparator);
        _editors.Children.Add(new SkUiLabel
        {
            Text = "Common properties", TextColor = DemoColors.Caption, FontSize = 13, FontFamily = DemoFonts.OpenSansSemibold
        });
        _editors.Children.Add(_commonEditors);
        _addingCommonEditors = true;
        Toggle("HwAccelerated", true, ApplyHwAcceleration, () => _hwAccelerated);
        // The sizes: each editor's switch sets a fixed size (the slider's) or leaves the control at its own (-1). Without a
        // range, the slider's range and initial value come from the control's natural size (its SkUiLook default), measured
        // once the page is loaded. The preview area starts at the control's height plus a margin (a check box gets a short
        // area, a scroller a tall one) and grows with it; the splitter below it changes it.
        _naturalWidthRange = widthRange is null;
        _naturalHeightRange = heightRange is null;
        OptionalNumber(nameof(View.WidthRequest), OwnSize, widthRange?.Min ?? 60, widthRange?.Max ?? 260, widthRange?.Initial ?? Math.Max(220, minimumWidth),
            widthRange is not null || minimumWidth > 0, value => SetBoth(View.WidthRequestProperty, value ?? -1),
            () => Request(skia.WidthRequest), native is null ? null : () => Request(native.WidthRequest));
        var fill = height == PreviewHeight.Fill;
        var fillArea = heightRange?.Initial ?? DefaultFillArea;
        OptionalNumber(nameof(View.HeightRequest), fill ? FillArea : OwnSize, heightRange?.Min ?? 40, heightRange?.Max ?? (fill ? fillArea * 2 : 160),
            heightRange?.Initial ?? 120, height == PreviewHeight.Fixed, value =>
            {
                SetBoth(View.HeightRequestProperty, value ?? -1);
                // Filling the area while the size is the control's own; centered in it otherwise.
                var options = fill && value is null ? LayoutOptions.Fill : LayoutOptions.Center;
                skia.VerticalOptions = options;
                if (native is not null)
                    native.VerticalOptions = options;
                if (value is { } fixedHeight)
                    GrowAreaFor(fixedHeight);
                else
                {
                    // Measured again even at the same height: the area may have shrunk while the size was fixed.
                    _ownHeight = -1;
                    ScheduleOwnHeightCheck();
                }
            }, () => Request(skia.HeightRequest), native is null ? null : () => Request(native.HeightRequest));
        // A filling preview's area is known at once, as a fixed height's from its range; the control's own height once loaded.
        if (fill)
        {
            SetAreaHeight(fillArea);
            _initialAreaHeight = fillArea;
        }
        _areaKnown = fill || (height == PreviewHeight.Fixed && heightRange is not null);
        Loaded += OnLoadedSize;
        Number(nameof(VisualElement.Opacity), 0, 1, 1, value => SetBoth(VisualElement.OpacityProperty, value), () => skia.Opacity, native is null ? null : () => native.Opacity);
        Toggle(nameof(VisualElement.IsEnabled), true, value => SetBoth(VisualElement.IsEnabledProperty, value), () => skia.IsEnabled, native is null ? null : () => native.IsEnabled);
        Toggle(nameof(VisualElement.IsVisible), true, value => SetBoth(VisualElement.IsVisibleProperty, value), () => skia.IsVisible, native is null ? null : () => native.IsVisible);
        // Set on both preview panels so the SkUi host (and any recreated host) and the native control inherit it.
        Choice(nameof(VisualElement.FlowDirection), [FlowDirection.MatchParent, FlowDirection.LeftToRight, FlowDirection.RightToLeft], FlowDirection.MatchParent,
            value => { _skiaPanel.FlowDirection = value; if (_nativePanel is not null) _nativePanel.FlowDirection = value; },
            () => _skiaPanel.FlowDirection, _nativePanel is null ? null : () => _nativePanel.FlowDirection);
        _addingCommonEditors = false;
    }

    /// <summary>
    /// An item of the page's "three dots" menu. Not made with the constructor that takes an icon: it turns a <c>null</c>
    /// icon into an image source without a file, which crashes iOS Shell (<c>UIImage.FromBundle(null)</c>) for menu items.
    /// </summary>
    private static ToolbarItem MenuItem(string text, Action action, string? automationId = null)
    {
        var item = new ToolbarItem { Text = text, Order = ToolbarItemOrder.Secondary, AutomationId = automationId };
        item.Clicked += (_, _) => action();
        return item;
    }

    /// <summary>
    /// The comparison panels are always light (a very light yellow). On Apple platforms a native control follows the system's appearance where MAUI
    /// does not set its colors (Mac Catalyst's <c>UIDatePicker</c> ignores <c>TextColor</c>: white text on the white panel in
    /// dark mode), so it is given the light appearance too.
    /// </summary>
    private static void UseLightAppearance(View native)
    {
#if IOS || MACCATALYST
        if (native.Handler?.PlatformView is UIKit.UIView view)
            view.OverrideUserInterfaceStyle = UIKit.UIUserInterfaceStyle.Light;
#endif
    }

    /// <summary>How a <see cref="ComponentDemoPage"/>'s preview starts sized vertically.</summary>
    protected enum PreviewHeight
    {
        /// <summary>
        /// Its own height (<c>HeightRequest</c> -1), as the control sizes itself: the preview area grows with it (a picker
        /// whose tokens wrap, a label with more lines, an expander opening).
        /// </summary>
        Own,
        /// <summary>
        /// Filling the preview area (a scroller, a carousel, anything holding a whole page): the splitter below the area sets
        /// its height. Its <c>HeightRequest</c> -1 shows "Fill".
        /// </summary>
        Fill,
        /// <summary>
        /// A fixed <c>HeightRequest</c> from the start, for a control that shows how it fits a given height (an image's aspect,
        /// a shrink layout, a splitter's rows). A control without a height of its own starts fixed anyway.
        /// </summary>
        Fixed
    }

    /// <summary>The value an optional size editor shows while the size is the control's own.</summary>
    private const string OwnSize = "Own";
    /// <summary>The value the height editor shows while the control fills the preview area.</summary>
    private const string FillArea = "Fill";
    /// <summary>The area a filling preview starts with when its page gives no height range.</summary>
    private const double DefaultFillArea = 420;
    /// <summary>Sizes closer than this are the same (own heights: no new check of the area).</summary>
    private const double SizeTolerance = 0.5;

    private readonly PreviewHeight _heightMode;
    private readonly double _minimumWidth;
    // No range given: the size editor's range and initial value come from the natural size once loaded.
    private readonly bool _naturalWidthRange;
    private readonly bool _naturalHeightRange;
    // The control's own height at the last check (-1: check again), so the area grows when it changes, and a splitter
    // drag that shortens the area stays until the control grows.
    private double _ownHeight = -1;
    private bool _ownHeightCheckPending;
    // The page itself sets the sizes for a measure: no editor follows.
    private bool _syncPaused;

    /// <summary>A size request as an optional size editor shows it: <c>null</c> for unset (negative).</summary>
    private static double? Request(double value) => value < 0 ? null : value;

    /// <summary>Room above and below the control in the preview area.</summary>
    private const double AreaMargin = 24;
    /// <summary>Shortest preview area the splitter allows.</summary>
    private const double MinAreaHeight = 40;
    /// <summary>Shortest the splitter leaves the editors.</summary>
    private const double MinEditorsHeight = 96;
    /// <summary>Share of the page height the previews start with at most, so the editors stay in view on phones.</summary>
    private const double MaxInitialAreaShare = 0.6;
    /// <summary>Height of a panel's heading.</summary>
    private const double HeadingHeight = 24;
    /// <summary>Height of a panel's status line.</summary>
    private const double StatusHeight = 32;
    /// <summary>A panel's heading and status rows: a panel is this much taller than its preview area.</summary>
    private const double PanelChrome = HeadingHeight + StatusHeight;
    /// <summary>The page's left and right padding together: the editors area is this much narrower than the page.</summary>
    private const double EditorsPadding = 24;
    /// <summary>Height of the splitter below the previews (also their spacing to the editors).</summary>
    private const double SplitterHeight = 24;

    private readonly RowDefinition _previewRow;
    // ApplyAreaHeight sets the previews' row: its change is not the splitter's.
    private bool _applyingArea;

    /// <summary>Height of the preview area, the same for the SkUi and MAUI panels.</summary>
    private double _areaHeight = -1;
    internal double AreaHeight => _areaHeight;
    /// <summary>The area Reset returns to.</summary>
    private double _initialAreaHeight = -1;
    // The control's initial height is known (at once with explicit size ranges, once loaded for natural sizes).
    private bool _areaKnown;
    // The initial area was fitted to the page height, or the user resized it: the page size no longer changes it.
    private bool _areaFitted;

    /// <summary>
    /// Once loaded: the size editors without a range get one from the control's natural size; a control without a size of
    /// its own gets a fixed one; the preview area fits the control's height (a filling preview's is known already).
    /// </summary>
    private void OnLoadedSize(object? sender, EventArgs args)
    {
        Loaded -= OnLoadedSize;
        SizeToControl();
    }

    /// <summary>What <see cref="OnLoadedSize"/> does (tests call it: a page without a window is never loaded).</summary>
    internal void SizeToControl()
    {
        if (_naturalWidthRange)
        {
            var natural = MeasureNatural(double.PositiveInfinity, width: true).Width;
            var width = Math.Max(natural >= 1 ? Math.Ceiling(natural) : 220, _minimumWidth);
            SetNumberInitial(nameof(View.WidthRequest), width, Math.Max(8, Math.Floor(width / 4)), Math.Max(width * 2, 320));
            // Without a width of its own, or taking all the width it is offered (a slider, a progress bar: their native
            // counterparts may have no width of their own), the control starts at a fixed width, its natural one.
            if (natural < 1 || TakesTheAreaWidth(natural))
                SetOptionalInitial(nameof(View.WidthRequest), true);
        }
        // A fixed height with its own range needs no natural height: its area is known already.
        if (_heightMode != PreviewHeight.Fill && (_naturalHeightRange || !IsOptionalOn(nameof(View.HeightRequest))))
        {
            var natural = MeasureNatural(OwnHeightWidth(), width: false).Height;
            if (_naturalHeightRange)
            {
                // Controls without a natural height (empty views, layouts of proportional children) get the old default.
                var height = natural >= 1 ? Math.Ceiling(natural) : 120;
                // The range holds the natural height, also of a control thinner than 8 (the Windows look's progress bar: 3).
                SetNumberInitial(nameof(View.HeightRequest), height, Math.Max(Math.Min(8, height), Math.Floor(height / 4)), height * 2);
            }
            if (natural < 1)
                SetOptionalInitial(nameof(View.HeightRequest), true);
            if (IsOptionalOn(nameof(View.HeightRequest)))
                SetAreaHeight(_numbers[nameof(View.HeightRequest)].Slider.Value + 2 * AreaMargin);
            else
            {
                _ownHeight = Math.Ceiling(natural);
                SetAreaHeight(_ownHeight + 2 * AreaMargin);
            }
        }
        _initialAreaHeight = _areaHeight;
        _areaKnown = true;
        FitAreaToPage();
    }

    /// <summary>
    /// The control's natural size at <paramref name="widthConstraint"/>: measured with its height request cleared, and its
    /// width request too for its natural <paramref name="width"/>. The requests come back as they were.
    /// </summary>
    private Size MeasureNatural(double widthConstraint, bool width)
    {
        var skia = SkiaControl;
        var (widthRequest, heightRequest) = (skia.WidthRequest, skia.HeightRequest);
        _syncPaused = true;
        try
        {
            if (width)
                skia.WidthRequest = -1;
            skia.HeightRequest = -1;
            return MeasureUnlimited(widthConstraint);
        }
        finally
        {
            skia.WidthRequest = widthRequest;
            skia.HeightRequest = heightRequest;
            _syncPaused = false;
        }
    }

    /// <summary>
    /// The control's size at <paramref name="widthConstraint"/> without the area's height limit. The measure is then made
    /// again for the area, so the size the host arranges it at stays the area's (a measure keeps one constraint's result).
    /// </summary>
    private Size MeasureUnlimited(double widthConstraint)
    {
        IView skia = SkiaControl;
        var size = skia.Measure(widthConstraint, double.PositiveInfinity);
        if (_host.Width > 0 && _host.Height > 0)
            skia.Measure(_host.Width, _host.Height);
        return size;
    }

    /// <summary>Whether the control, <paramref name="natural"/> wide, grows to the area's width when offered it.</summary>
    private bool TakesTheAreaWidth(double natural)
    {
        var area = _host.Width;
        return area > natural + SizeTolerance && !IsOptionalOn(nameof(View.WidthRequest))
            && MeasureUnlimited(area).Width >= area - SizeTolerance;
    }

    /// <summary>The width the control's own height is measured at: its request, else the area's (a label wraps there).</summary>
    private double OwnHeightWidth() =>
        SkiaControl.WidthRequest >= 0 ? SkiaControl.WidthRequest : _host.Width > 0 ? _host.Width : double.PositiveInfinity;

    /// <summary>
    /// Something in the preview changed. Drawn views raise no <c>MeasureInvalidated</c>, but a measure invalidation also
    /// invalidates paint, which the surface root reports once per frame: a control at its own height is measured again,
    /// once per dispatch.
    /// </summary>
    private void OnPreviewPaintInvalidated(object? sender, EventArgs args) => ScheduleOwnHeightCheck();

    /// <summary>
    /// The area follows the control's own height: known, not filling it, no fixed height. Checked before dispatching, so an
    /// animated or scrolled preview that cannot grow the area costs no dispatch per frame.
    /// </summary>
    private bool AreaFollowsControl => _areaKnown && _heightMode != PreviewHeight.Fill && !IsOptionalOn(nameof(View.HeightRequest));

    private void ScheduleOwnHeightCheck()
    {
        if (_ownHeightCheckPending || !AreaFollowsControl)
            return;
        _ownHeightCheckPending = true;
        Dispatcher.Dispatch(() =>
        {
            _ownHeightCheckPending = false;
            GrowAreaForOwnHeight();
        });
    }

    /// <summary>
    /// A control at its own height (<c>HeightRequest</c> -1, not filling the area) whose height changed grows the area to its
    /// height measured without the area's limit; it never shrinks it, and stops at the share of the page an initial area
    /// gets (<see cref="FitAreaToPage"/>), so the editors stay in view. The splitter can still make the area shorter.
    /// </summary>
    internal void GrowAreaForOwnHeight()
    {
        if (!AreaFollowsControl)
            return;
        var height = Math.Ceiling(MeasureUnlimited(OwnHeightWidth()).Height);
        if (height < 1 || Math.Abs(height - _ownHeight) < SizeTolerance)
            return;
        _ownHeight = height;
        var area = height + 2 * AreaMargin;
        if (Height > 0)
            area = Math.Min(area, MaxFittedArea());
        if (area > _areaHeight)
            SetAreaHeight(area);
    }

    /// <summary>Grows the preview area to fit a control of <paramref name="height"/> (it never shrinks it).</summary>
    private void GrowAreaFor(double height)
    {
        if (height + 2 * AreaMargin <= _areaHeight)
            return;
        SetAreaHeight(height + 2 * AreaMargin);
        if (_initialAreaHeight < 0)
            _initialAreaHeight = _areaHeight;
    }

    /// <summary>
    /// Once the page has a height: an initial area taller than <see cref="MaxInitialAreaShare"/> of it (a scroller on a
    /// phone, where the panels stack) is shortened, with the control's height, so the editors stay in view.
    /// </summary>
    private void FitAreaToPage()
    {
        if (_areaFitted || !_areaKnown || Height <= 0)
            return;
        _areaFitted = true;
        var max = MaxFittedArea();
        if (_areaHeight <= max)
            return;
        // A fixed height shortens with the area; the control's own height is clipped by it, a filling one follows it.
        if (IsOptionalOn(nameof(View.HeightRequest)))
            SetNumberInitial(nameof(View.HeightRequest), max - 2 * AreaMargin);
        // The control's range may not go as low (it is then clipped); the area keeps the limit.
        SetAreaHeight(max);
        _initialAreaHeight = max;
    }

    /// <summary>The tallest preview area that keeps the previews within <see cref="MaxInitialAreaShare"/> of the page height.</summary>
    private double MaxFittedArea()
    {
        var panels = PanelRows;
        return Math.Max(MinAreaHeight, (Height * MaxInitialAreaShare - _comparisons.RowSpacing * (panels - 1)) / panels - PanelChrome);
    }

    /// <summary>Preview panels stacked in the comparison grid: two on narrow pages with a MAUI counterpart.</summary>
    private int PanelRows => _nativePanel is not null && !IsWide ? 2 : 1;

    private void SetAreaHeight(double height)
    {
        _areaHeight = height;
        ApplyAreaHeight();
    }

    /// <summary>The previews' row for a preview (and native comparison) area of <see cref="_areaHeight"/>.</summary>
    private void ApplyAreaHeight()
    {
        if (_areaHeight <= 0)
            return;
        _applyingArea = true;
        try
        {
            _previewRow.Height = new GridLength(RowHeight(_areaHeight));
            SkUiGridSplitter.SetMinimumLength(_previewRow, RowHeight(MinAreaHeight));
        }
        finally
        {
            _applyingArea = false;
        }
    }

    /// <summary>Height of the previews' row for panels with a preview area of <paramref name="area"/>.</summary>
    private double RowHeight(double area) => PanelRows * (area + PanelChrome) + (PanelRows - 1) * _comparisons.RowSpacing;

    /// <summary>The splitter resized the previews' row: the area follows it.</summary>
    private void OnPreviewRowChanged(object? sender, EventArgs args)
    {
        if (_applyingArea || !_previewRow.Height.IsAbsolute)
            return;
        _areaHeight = AreaFor(_previewRow.Height.Value);
    }

    /// <summary>The preview area of each panel in a previews' row of <paramref name="rowHeight"/> (the inverse of <see cref="RowHeight"/>).</summary>
    private double AreaFor(double rowHeight) => (rowHeight - (PanelRows - 1) * _comparisons.RowSpacing) / PanelRows - PanelChrome;

    /// <summary>
    /// A <see cref="SkUiGridSplitter"/> below the previews that resizes their row: drag it down to test a scroller in a
    /// taller viewport, up to make room for the editors.
    /// </summary>
    private SkUiGridSplitter CreateSplitter()
    {
        var splitter = new SkUiGridSplitter
        {
            HeightRequest = SplitterHeight, Background = DemoColors.PageBackground, GripColor = DemoColors.Caption, AutomationId = "PreviewSplitter"
        };
        SemanticProperties.SetDescription(splitter, "Preview area height");
        ToolTipProperties.SetText(splitter, "Drag to resize the preview area");
        // The user's size from now on: the page size no longer fits the area.
        splitter.DragStarted += (_, _) => _areaFitted = true;
        return splitter;
    }

    private static SkUiContentView CreatePreviewHost(ISkUiView? content, bool hwAccelerated)
    {
        // Ctor defaults HwAccelerated=true; set before the host joins the visual tree / gets a handler.
        var host = new SkUiContentView
        {
            Background = DemoColors.PreviewBackground,
            BackgroundColor = DemoColors.PreviewBackground,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            AutomationId = "PreviewHost",
        };
        host.HwAccelerated = hwAccelerated;
        host.Content = content;
        return host;
    }

    /// <summary>
    /// Recreates the preview <see cref="SkUiContentView"/> host with the given acceleration mode
    /// (required because <see cref="SkUiView.HwAccelerated"/> is frozen at handler creation).
    /// </summary>
    private void ApplyHwAcceleration(bool enabled)
    {
        if (_hwAccelerated == enabled && _host.HwAccelerated == enabled)
            return;

        _hwAccelerated = enabled;
        var content = _host.Content;
        _host.Content = null;
        _host.AnimationClock.StopAll();
        _skiaPanel.Remove(_host);
        _host.PaintInvalidated -= OnPreviewPaintInvalidated;
        _host = CreatePreviewHost(content, enabled);
        _host.PaintInvalidated += OnPreviewPaintInvalidated;
        _skiaPanel.Add(_host, 0, 1);
        UpdateBounds();
    }

    // The panels stay MAUI grids: the SkiaUi preview is a surface of its own and the MAUI one a native control. Their
    // captions are drawn labels (each a small surface).
    private static Grid MakePanel(string title, View view, out SkUiLabel status)
    {
        status = Caption("", title + "Status");
        status.HeightRequest = StatusHeight;
        var heading = Caption(title, title + "Heading");
        heading.HeightRequest = HeadingHeight;
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], Background = DemoColors.PreviewBackground };
        grid.Add(heading);
        grid.Add(view, 0, 1);
        grid.Add(status, 0, 2);
        return grid;
    }

    internal void UpdateComparisonLayout(double width)
    {
        var panels = PanelRows;
        IsWide = width >= SideBySideMinWidth && _nativePanel is not null;
        // The area stays; the previews' row holds one or two panels of it.
        if (panels != PanelRows)
            ApplyAreaHeight();
        _comparisons.ColumnDefinitions = IsWide ? [new(GridLength.Star), new(GridLength.Star)] : [new(GridLength.Star)];
        // The panels share the previews' row; narrow screens stack them.
        _comparisons.RowDefinitions = PanelRows == 2 ? [new(GridLength.Star), new(GridLength.Star)] : [new(GridLength.Star)];
        if (_nativePanel is not null)
        {
            Grid.SetColumn(_nativePanel, IsWide ? 1 : 0);
            Grid.SetRow(_nativePanel, IsWide ? 0 : 1);
        }
    }

    protected static SkUiLabel Caption(string text, string? automationId = null) => new()
    {
        Text = text, TextColor = Ink, FontSize = 13, FontFamily = DemoFonts.OpenSansRegular,
        AutomationId = automationId, VerticalTextAlignment = TextAlignment.Center
    };

    /// <summary>
    /// Adds an editor row under its caption; a native view is hosted in the drawn editors (<see cref="SkUiMauiContentView"/>).
    /// The caption has a (?) button when the editor has a description: its section of <c>EditorHelp.md</c>, else (unless
    /// <paramref name="property"/> is <c>false</c>) the documentation of the property <paramref name="title"/> names.
    /// </summary>
    protected void AddEditor(string title, View editor, bool property = true)
    {
        var editors = _addingCommonEditors ? _commonEditors : _specificEditors;
        if (!_addingCommonEditors)
            _sectionSeparator.IsVisible = true;
        var view = editor as ISkUiView ?? new SkUiMauiContentView { Content = editor };
        var header = new SkUiHorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Start, Children = { Caption(title) } };
        var help = EditorHelp.Shared.Find(GetType(), _documentedTypes, title, property);
        if (help is not null)
            header.Children.Add(_help.CreateButton(header, title, help));
        EditorDescriptions.Add((title, property, help));
        var row = new EditorRow(header, view);
        _editorRows.Add(row);
        _rowsByTitle[title] = row;
        row.Apply(row.HeaderWidth <= _labelWidth ? _labelWidth : 0);
        // A line between editors (not above a section's first).
        if (editors.Children.Count > 0)
            editors.Children.Add(new SkUiBox { HeightRequest = 1, Color = DemoColors.Border, InputTransparent = true });
        editors.Children.Add(row.Grid);
    }

    /// <summary>Narrowest editors area that puts the titles beside their editors (narrower areas put them above).</summary>
    internal const double InlineEditorsMinWidth = 540;
    /// <summary>Widest the titles' column gets, as a share of the editors area; a longer title stays above its editor.</summary>
    private const double MaxLabelShare = 0.4;
    /// <summary>Widest the titles' column gets.</summary>
    private const double MaxLabelWidth = 260;

    private readonly List<EditorRow> _editorRows = [];
    private readonly Dictionary<string, EditorRow> _rowsByTitle = [];

    /// <summary>
    /// Enables the editor titled <paramref name="title"/> or dims and disables it: for an editor that only does something
    /// while another editor has a given value (its help says which). Its title and help stay usable. No editor of that title
    /// yet (the other editor's first apply runs before it is added): nothing happens.
    /// </summary>
    protected void EnableEditor(string title, bool enabled)
    {
        if (_rowsByTitle.TryGetValue(title, out var row))
            row.SetEditorEnabled(enabled);
    }
    /// <summary>Width of the titles' column beside the editors; 0 puts every title above its editor.</summary>
    private double _labelWidth;

    /// <summary>
    /// Puts the editors' titles in one column beside them when the editors area is <paramref name="width"/> wide enough (tablets,
    /// desktops, phones in landscape), above them otherwise. The column is as wide as the longest title that fits
    /// <see cref="MaxLabelShare"/> of the area, so the editors line up; a longer title stays above its editor.
    /// </summary>
    internal void UpdateEditorLayout(double width)
    {
        var labelWidth = 0d;
        if (width >= InlineEditorsMinWidth)
        {
            var limit = Math.Min(MaxLabelWidth, width * MaxLabelShare);
            foreach (var row in _editorRows)
                if (row.HeaderWidth <= limit)
                    labelWidth = Math.Max(labelWidth, row.HeaderWidth);
        }
        _labelWidth = Math.Ceiling(labelWidth);
        foreach (var row in _editorRows)
            row.Apply(row.HeaderWidth <= _labelWidth ? _labelWidth : 0);
    }

    /// <summary>An editor and its title: side by side in a titles' column of a given width, or the title above the editor.</summary>
    private sealed class EditorRow
    {
        /// <summary>Space between the titles' column and the editors.</summary>
        private const double ColumnSpacing = 12;
        /// <summary>Editors taller than this (a multi-line text, a layout) have their title at the top instead of centered.</summary>
        private const double TallEditorHeight = 64;

        private readonly SkUiLayout _header;
        private readonly View _editor;
        // -1: not applied yet; 0: title above the editor.
        private double _labelWidth = -1;

        public EditorRow(SkUiLayout header, ISkUiView editor)
        {
            _header = header;
            _editor = (View)editor;
            Grid = new SkUiGrid { ColumnSpacing = ColumnSpacing, RowSpacing = 2, Children = { header, editor } };
            _editor.SizeChanged += (_, _) => UpdateHeaderAlignment();
        }

        public SkUiGrid Grid { get; }

        /// <summary>Dims and disables the editor, leaving its title and help button as they are.</summary>
        public void SetEditorEnabled(bool enabled)
        {
            _editor.IsEnabled = enabled;
            _editor.Opacity = enabled ? 1 : 0.4;
        }

        /// <summary>The title's natural width (its caption and (?) button).</summary>
        public double HeaderWidth => ((IView)_header).Measure(double.PositiveInfinity, double.PositiveInfinity).Width;

        /// <param name="labelWidth">The titles' column; 0 puts the title above the editor.</param>
        public void Apply(double labelWidth)
        {
            // Exact: the column width the page computed, compared to skip re-applying the same layout.
            if (labelWidth == _labelWidth)
                return;
            _labelWidth = labelWidth;
            var inline = labelWidth > 0;
            Grid.ColumnDefinitions = inline ? [new(labelWidth), new(GridLength.Star)] : [new(GridLength.Star)];
            Grid.RowDefinitions = inline ? [new(GridLength.Auto)] : [new(GridLength.Auto), new(GridLength.Auto)];
            Microsoft.Maui.Controls.Grid.SetColumn(_editor, inline ? 1 : 0);
            Microsoft.Maui.Controls.Grid.SetRow(_editor, inline ? 0 : 1);
            UpdateHeaderAlignment();
        }

        // Beside a one-line editor the title is centered on it; beside a tall one it stays at the top.
        private void UpdateHeaderAlignment() =>
            _header.VerticalOptions = _labelWidth > 0 && _editor.Height <= TallEditorHeight ? LayoutOptions.Center : LayoutOptions.Start;
    }

    /// <summary>
    /// Types whose properties the page's editors also set (an item's, a hosted control's), documented after the control's own;
    /// call before adding their editors.
    /// </summary>
    protected void DocumentTypes(params Type[] types) => _documentedTypes.InsertRange(1, types);

    /// <summary>
    /// Makes the editors named after a property of <paramref name="source"/> follow it when it changes there: the user types
    /// in a preview, drags its slider, taps a password's reveal button. The previews themselves are watched already; call it
    /// for the object the editors read when the preview is a container of it (a control in a layout, a hosted Core node).
    /// The editor shows the value its getter reads (the SkUi one, or the MAUI one when <paramref name="native"/>) and applies
    /// it as if the user had picked it, so the other preview follows too.
    /// </summary>
    protected void SyncFrom(INotifyPropertyChanged source, bool native = false) =>
        source.PropertyChanged += (_, args) =>
        {
            if (!_syncPaused && args.PropertyName is { } name && !OneWay.Contains(name) && _syncs.TryGetValue(name, out var syncs))
                foreach (var sync in syncs)
                    sync(native);
        };

    /// <summary>
    /// Registers an editor as two-way and returns its <paramref name="apply"/>, which the editor calls instead: <paramref name="show"/>
    /// puts a value read from a preview into the editor (raising its change event, so it is applied), except while the editor's
    /// own value is being applied (a formatted or clamped value never rewrites what the user is typing).
    /// </summary>
    private Action<T> Synced<T>(string name, Action<T> apply, Func<T> skia, Func<T>? native, Action<T> show)
    {
        var applying = false;
        if (!_syncs.TryGetValue(name, out var syncs))
            _syncs[name] = syncs = [];
        syncs.Add(fromNative =>
        {
            if (applying || (fromNative ? native : skia) is not { } read)
                return;
            show(read());
        });
        return value =>
        {
            applying = true;
            try { apply(value); }
            finally { applying = false; }
        };
    }

    private void SetBoth(BindableProperty property, object value)
    {
        SkiaControl.SetValue(property, value);
        NativeControl?.SetValue(property, value);
    }

    /// <param name="whole">Snaps the slider to whole numbers (for <c>int</c> properties such as a button's <c>CornerRadius</c>).</param>
    /// <param name="follow">
    /// The value the editor follows when the property changes on the SkUi preview (default <paramref name="skia"/>, which the check
    /// compares); <see cref="double.NaN"/> is not followed: a cleared nullable value stays cleared instead of becoming 0.
    /// </param>
    protected void Number(string name, double minimum, double maximum, double initial, Action<double> apply, Func<double> skia, Func<double>? native = null,
        bool whole = false, Func<double>? follow = null)
    {
        var slider = new SkUiSlider { Minimum = minimum, Maximum = maximum, Value = initial, MinimumTrackColor = Accent, AutomationId = "Edit" + name };
        var (valueEntry, showValue) = ValueEntry(name, slider, whole, allowNull: false);
        Grid.SetColumn(valueEntry, 1);
        var row = new SkUiGrid { ColumnDefinitions = [new(GridLength.Star), new(new GridLength(ValueEntryWidth))], ColumnSpacing = 8, Children = { slider, valueEntry } };
        // Out of range or (whole) fractional values are not shown: the slider would clamp or round them and apply that.
        // NaN fails every comparison below: not shown.
        apply = Synced(name, apply, follow ?? skia, native, value =>
        {
            if (Math.Abs(value - slider.Value) >= 0.001 && value >= slider.Minimum && value <= slider.Maximum
                && (!whole || Math.Abs(value - Math.Round(value)) < 0.001))
                slider.Value = value;
        });
        void Apply(double value) { apply(value); showValue(value); }
        slider.ValueChanged += (_, args) =>
        {
            if (whole && args.NewValue != Math.Round(args.NewValue))
                slider.Value = Math.Round(args.NewValue); // raises ValueChanged again with the whole number
            else
                Apply(args.NewValue);
        };
        AddEditor(name, row);
        _numbers[name] = (slider, initial, Apply);
        _resets.Add(() => SetSlider(_numbers[name].Slider, _numbers[name].Initial, Apply));
        _checks.Add((name, () => Math.Abs(skia() - slider.Value) < 0.001 && (native is null || Math.Abs(native() - slider.Value) < 0.001)));
        apply(initial);
    }

    private const double ValueEntryWidth = 72;

    /// <summary>
    /// The box beside a number editor's slider: shows the slider's value (<c>show</c>; <c>null</c> shows the placeholder) and
    /// moves the slider to a value typed in it, on Return or when focus leaves, clamped to the slider's range (which it follows).
    /// </summary>
    private static (SkUiNumericEntry Entry, Action<double?> Show) ValueEntry(string name, SkUiSlider slider, bool whole, bool allowNull)
    {
        var entry = new SkUiNumericEntry
        {
            Minimum = slider.Minimum, Maximum = slider.Maximum, Value = slider.Value, AllowNull = allowNull, Format = "0.##",
            MaximumDecimalDigits = whole ? 0 : null, HorizontalTextAlignment = TextAlignment.End, VerticalOptions = LayoutOptions.Center,
            FontSize = 13, FontFamily = DemoFonts.OpenSansRegular, TextColor = Ink, PlaceholderColor = DemoColors.Caption, FillColor = Colors.White,
            TextPadding = new Thickness(6, 4), HeightRequest = 30, AutomationId = "Edit" + name + "Value"
        };
        SemanticProperties.SetDescription(entry, name);
        // The slider changes its range one end at a time, keeping Minimum <= Maximum (SetNumberInitial): the entry follows each step.
        slider.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SkUiSlider.Minimum))
                entry.Minimum = slider.Minimum;
            else if (args.PropertyName == nameof(SkUiSlider.Maximum))
                entry.Maximum = slider.Maximum;
        };
        // A value the entry is shown (or rounds, or clamps while its range follows the slider's) is not typed: not applied.
        var showing = false;
        entry.ValueChanged += (_, args) =>
        {
            if (showing)
                return;
            if (args.NewValue is not { } value)
                Show(slider.Value); // cleared: the slider's value comes back
            else if (Math.Abs(value - slider.Value) >= 0.001)
                slider.Value = value; // its ValueChanged applies the value and shows it here
        };
        return (entry, Show);

        void Show(double? value)
        {
            showing = true;
            try { entry.Value = value; }
            finally { showing = false; }
        }
    }

    // Assigning the same Value does not raise ValueChanged; only then apply explicitly.
    private static void SetSlider(SkUiSlider slider, double value, Action<double> apply)
    {
        if (Math.Abs(slider.Value - value) < 0.001) apply(value);
        else slider.Value = value;
    }

    private readonly Dictionary<string, (SkUiSlider Slider, double Initial, Action<double> Apply)> _numbers = [];

    /// <summary>
    /// Replaces the initial (and Reset) value of a <see cref="Number"/> editor and applies it, clamped to its range
    /// (optionally replaced too); e.g. a size known only after layout.
    /// </summary>
    protected void SetNumberInitial(string name, double value, double? minimum = null, double? maximum = null)
    {
        if (!_numbers.TryGetValue(name, out var number))
            return;
        var slider = number.Slider;
        if (minimum is { } min && maximum is { } max)
        {
            // Keep Minimum <= Maximum at every step.
            if (min > slider.Maximum) { slider.Maximum = max; slider.Minimum = min; }
            else { slider.Minimum = min; slider.Maximum = max; }
        }
        value = Math.Clamp(value, slider.Minimum, slider.Maximum);
        _numbers[name] = (slider, value, number.Apply);
        SetSlider(slider, value, number.Apply);
    }

    /// <summary>
    /// Moves a <see cref="Number"/> editor to <paramref name="value"/> (clamped) and applies it, as a user would (presets); an
    /// <see cref="OptionalNumber"/> is switched on.
    /// </summary>
    protected void SetNumber(string name, double value)
    {
        if (!_numbers.TryGetValue(name, out var number))
            return;
        SetSlider(number.Slider, Math.Clamp(value, number.Slider.Minimum, number.Slider.Maximum), number.Apply);
        if (_optionals.TryGetValue(name, out var optional))
            optional.Toggle.IsToggled = true;
    }

    /// <summary>
    /// A number that may be left unset: a switch turns the slider on (its value applied, within its range) or off (<c>null</c>
    /// applied, the slider disabled and <paramref name="offText"/> shown), e.g. a size request: off for the control's own
    /// size (-1), which a slider's range cannot hold. <paramref name="skia"/> and <paramref name="native"/> read <c>null</c>
    /// while unset. The slider is a <see cref="Number"/> editor otherwise: <see cref="SetNumberInitial"/> moves it (applied
    /// only while on) and <see cref="SetNumber"/> switches it on.
    /// </summary>
    protected void OptionalNumber(string name, string offText, double minimum, double maximum, double initial, bool initiallyOn,
        Action<double?> apply, Func<double?> skia, Func<double?>? native = null)
    {
        var toggle = new SkUiSwitch { IsToggled = initiallyOn, OnColor = Accent, VerticalOptions = LayoutOptions.Center, AutomationId = "Edit" + name + "On" };
        SemanticProperties.SetDescription(toggle, $"Set {name}");
        ToolTipProperties.SetText(toggle, $"On: the slider's {name}. Off: {offText} (unset).");
        var slider = new SkUiSlider
        {
            Minimum = minimum, Maximum = maximum, Value = initial, MinimumTrackColor = Accent, IsEnabled = initiallyOn, AutomationId = "Edit" + name
        };
        // Off, the entry is empty and disabled, its placeholder the off text.
        var (valueEntry, showValue) = ValueEntry(name, slider, whole: false, allowNull: true);
        valueEntry.Placeholder = offText;
        valueEntry.IsEnabled = initiallyOn;
        showValue(initiallyOn ? initial : null);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(valueEntry, 2);
        var row = new SkUiGrid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(new GridLength(ValueEntryWidth))], ColumnSpacing = 8,
            Children = { toggle, slider, valueEntry }
        };
        // A value from a preview: unset switches off; a value the slider holds is shown, then switched on (applying it).
        apply = Synced(name, apply, skia, native, value =>
        {
            if (value is not { } number)
                toggle.IsToggled = false;
            else if (number >= slider.Minimum && number <= slider.Maximum)
            {
                slider.Value = number;
                toggle.IsToggled = true;
            }
        });
        void Apply()
        {
            apply(toggle.IsToggled ? slider.Value : null);
            showValue(toggle.IsToggled ? slider.Value : null);
        }
        // The slider's value applies only while on; off, it is kept for the switch.
        void ApplySlider(double value)
        {
            if (toggle.IsToggled)
                Apply();
        }
        slider.ValueChanged += (_, args) => ApplySlider(args.NewValue);
        toggle.Toggled += (_, _) =>
        {
            slider.IsEnabled = valueEntry.IsEnabled = toggle.IsToggled;
            Apply();
        };
        AddEditor(name, row);
        _numbers[name] = (slider, initial, ApplySlider);
        _optionals[name] = (toggle, initiallyOn);
        _resets.Add(() =>
        {
            var on = _optionals[name].InitiallyOn;
            // The slider first, so switching on applies its initial value; then once more for a switch already right.
            if (!on)
                toggle.IsToggled = false;
            SetSlider(slider, _numbers[name].Initial, ApplySlider);
            toggle.IsToggled = on;
            Apply();
        });
        _checks.Add((name, () => Matches(skia()) && (native is null || Matches(native()))));
        apply(initiallyOn ? initial : null);
        return;

        bool Matches(double? value) => toggle.IsToggled ? value is { } number && Math.Abs(number - slider.Value) < 0.001 : value is null;
    }

    private readonly Dictionary<string, (SkUiSwitch Toggle, bool InitiallyOn)> _optionals = [];

    /// <summary>Whether an <see cref="OptionalNumber"/> editor is on (its value set).</summary>
    private bool IsOptionalOn(string name) => _optionals.TryGetValue(name, out var optional) && optional.Toggle.IsToggled;

    /// <summary>Switches an <see cref="OptionalNumber"/> editor on or off, from now on also on Reset (e.g. a control without a size of its own).</summary>
    private void SetOptionalInitial(string name, bool on)
    {
        if (!_optionals.TryGetValue(name, out var optional))
            return;
        _optionals[name] = (optional.Toggle, on);
        optional.Toggle.IsToggled = on;
    }

    /// <summary>Moves a <see cref="Choice{T}"/> editor to <paramref name="value"/> and applies it, as a user would (presets).</summary>
    protected void SetChoice<T>(string name, T value) where T : notnull
    {
        if (_choices.TryGetValue(name, out var choice) && Array.IndexOf(choice.Values, value) is >= 0 and var index)
            choice.Picker.SelectedIndex = index;
    }

    private readonly Dictionary<string, (SkUiPicker Picker, object[] Values)> _choices = [];

    /// <summary>Whether the pulled edge is the end of <paramref name="view"/>'s content (the left side right to left), where a refresh then adds.</summary>
    protected static bool IsEnd(SkUiRefreshEdge edge, VisualElement view)
    {
        var rightToLeft = ((IVisualElementController)view).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft);
        return edge == SkUiRefreshEdge.Bottom || edge == (rightToLeft ? SkUiRefreshEdge.Left : SkUiRefreshEdge.Right);
    }

    protected void Toggle(string name, bool initial, Action<bool> apply, Func<bool> skia, Func<bool>? native = null)
    {
        var toggle = new SkUiSwitch { IsToggled = initial, OnColor = Accent, HorizontalOptions = LayoutOptions.Start, AutomationId = "Edit" + name };
        apply = Synced(name, apply, skia, native, value => toggle.IsToggled = value);
        toggle.Toggled += (_, args) => apply(args.Value);
        AddEditor(name, toggle);
        _resets.Add(() =>
        {
            if (toggle.IsToggled == initial) apply(initial);
            else toggle.IsToggled = initial;
        });
        _checks.Add((name, () => skia() == toggle.IsToggled && (native is null || native() == toggle.IsToggled)));
        apply(initial);
    }

    protected void Text(string name, string initial, Action<string> apply, Func<string> skia, Func<string>? native = null)
    {
        var entry = new SkUiEntry { Text = initial, FillColor = Colors.White, TextColor = Ink, PlaceholderColor = DemoColors.Caption, AutomationId = "Edit" + name };
        apply = Synced(name, apply, skia, native, value => entry.Text = value);
        entry.TextChanged += (_, args) => apply(args.NewTextValue ?? string.Empty);
        AddEditor(name, entry);
        _resets.Add(() =>
        {
            if (entry.Text == initial) apply(initial);
            else entry.Text = initial;
        });
        _checks.Add((name, () => skia() == entry.Text && (native is null || native() == entry.Text)));
        apply(initial);
    }

    /// <summary>A multi-line text editor (e.g. for Label's Text) using an <see cref="SkUiEditor"/> instead of a single-line entry.</summary>
    protected SkUiEditor MultilineText(string name, string initial, Action<string> apply, Func<string> skia, Func<string>? native = null)
    {
        var editor = new SkUiEditor
        {
            Text = initial, FillColor = Colors.White, TextColor = Ink, PlaceholderColor = DemoColors.Caption,
            AutoSize = EditorAutoSizeOption.TextChanges, HeightRequest = 90, AutomationId = "Edit" + name
        };
        apply = Synced(name, apply, skia, native, value =>
        {
            if (Lines(value) != Lines(editor.Text))
                editor.Text = value;
        });
        editor.TextChanged += (_, args) => apply(args.NewTextValue ?? string.Empty);
        AddEditor(name, editor);
        _resets.Add(() =>
        {
            if (editor.Text == initial) apply(initial);
            else editor.Text = initial;
        });
        // Line breaks compared as \n: MAUI's Editor (the native preview) on Windows gives them as \r, a drawn editor takes them as \n.
        _checks.Add((name, () => Lines(skia()) == Lines(editor.Text) && (native is null || Lines(native()) == Lines(editor.Text))));
        apply(initial);
        return editor;

        static string Lines(string? text) => (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
    }

    protected void Choice<T>(string name, T[] values, T initial, Action<T> apply, Func<T> skia, Func<T>? native = null) where T : notnull
    {
        var picker = new SkUiPicker { Title = name, FillColor = Colors.White, TextColor = Ink, TitleColor = DemoColors.Caption, AutomationId = "Edit" + name };
        foreach (var value in values) picker.Items.Add(value.ToString()!);
        picker.SelectedIndex = Array.IndexOf(values, initial);
        // A value the editor does not offer is not shown.
        apply = Synced(name, apply, skia, native, value =>
        {
            if (Array.IndexOf(values, value) is >= 0 and var index)
                picker.SelectedIndex = index;
        });
        picker.SelectedIndexChanged += (_, _) => { if (picker.SelectedIndex >= 0) apply(values[picker.SelectedIndex]); };
        AddEditor(name, picker);
        _choices[name] = (picker, values.Cast<object>().ToArray());
        var initialIndex = Array.IndexOf(values, initial);
        _resets.Add(() =>
        {
            if (picker.SelectedIndex == initialIndex) apply(initial);
            else picker.SelectedIndex = initialIndex;
        });
        _checks.Add((name, () => picker.SelectedIndex >= 0 && EqualityComparer<T>.Default.Equals(skia(), values[picker.SelectedIndex])
            && (native is null || EqualityComparer<T>.Default.Equals(native(), values[picker.SelectedIndex]))));
        apply(initial);
    }

    /// <summary>A color editor: swatches of transparent, the neutrals, <paramref name="initial"/> and the samples.</summary>
    protected void ColorEditor(string name, Color initial, Action<Color> apply, Func<Color> skia, Func<Color>? native = null) =>
        // The palette offers no unset value here: every color applied is one of its swatches.
        Palette(name, initial, value => apply(value!), () => skia(), native is null ? null : () => native());

    /// <summary>
    /// A color editor for a property the look colors while it is unset (<c>null</c>): it starts unset, its first swatch "Look"
    /// sets it back, and the others are those of <see cref="ColorEditor"/>.
    /// </summary>
    protected void LookColorEditor(string name, Action<Color?> apply, Func<Color?> skia, Func<Color?>? native = null) =>
        Palette(name, null, apply, skia, native);

    private void Palette(string name, Color? initial, Action<Color?> apply, Func<Color?> skia, Func<Color?>? native)
    {
        var selected = initial;
        apply = Synced(name, apply, skia, native, value =>
        {
            if (Equals(selected, value))
                return;
            selected = value;
            apply(value);
        });
        // The look's (unset) first where the editor has it, then transparent and the neutrals (the most used), the initial color
        // and the samples; a color already offered is not repeated (an initial white).
        Color?[] order = initial is null ? [null, .. NeutralSwatches, .. SampleSwatches] : [.. NeutralSwatches, initial, .. SampleSwatches];
        var colors = new List<Color?>();
        foreach (var color in order)
            if (!colors.Contains(color))
                colors.Add(color);
        // As many columns as the longest palette, so the swatches of every color editor line up.
        var palette = new SkUiGrid { ColumnSpacing = 6 };
        for (var column = 0; column <= NeutralSwatches.Length + SampleSwatches.Length; column++)
            palette.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var index = 0; index < colors.Count; index++)
        {
            var color = colors[index];
            var swatch = new SkUiButton { HeightRequest = 44, BorderColor = Colors.Gray, BorderWidth = 1, CornerRadius = 4, AutomationId = $"Edit{name}{index}" };
            var text = SwatchName(color);
            if (color is null)
            {
                // Unset: the look's color.
                swatch.Background = Colors.White;
                swatch.Text = LookSwatch;
                swatch.TextColor = Ink;
                swatch.FontSize = 12;
            }
            else
                // Transparent shows as stripes of white and gray (as an image editor's checkerboard).
                swatch.Background = color.Alpha < InvisibleAlpha ? TransparentSwatch : color;
            SemanticProperties.SetDescription(swatch, name + " " + text);
            ToolTipProperties.SetText(swatch, text);
            swatch.Clicked += (_, _) => { selected = color; apply(color); };
            palette.Add(swatch, index);
        }
        AddEditor(name, palette);
        _resets.Add(() => { selected = initial; apply(initial); });
        _checks.Add((name, () => Equals(skia(), selected) && (native is null || Equals(native(), selected))));
        apply(initial);

        static string SwatchName(Color? color) => color is null ? "The look's (unset)" : color.Alpha < InvisibleAlpha ? "Transparent" : color.ToArgbHex();
    }

    /// <summary>Colors less opaque than this show as transparent.</summary>
    private const float InvisibleAlpha = 0.01f;

    /// <summary>The text of the swatch that unsets a <see cref="LookColorEditor"/>'s color.</summary>
    private const string LookSwatch = "Look";

    /// <summary>The colors a color editor offers first: transparent, white, light gray, dark gray and black.</summary>
    private static readonly Color[] NeutralSwatches =
        [Colors.Transparent, Colors.White, Color.FromArgb("#D1D5DB"), Color.FromArgb("#4B5563"), Colors.Black];

    /// <summary>
    /// The colors a color editor offers after the initial one (the demo's near-black ink only where it is the initial color,
    /// beside black).
    /// </summary>
    private static readonly Color[] SampleSwatches = [DemoColors.SampleA, DemoColors.SampleB];

    /// <summary>How the transparent swatch looks: diagonal stripes of white and light gray.</summary>
    private static LinearGradientBrush TransparentSwatch
    {
        get
        {
            const int Stripes = 6;
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            for (var stripe = 0; stripe < Stripes; stripe++)
            {
                var color = stripe % 2 == 0 ? Colors.White : Color.FromArgb("#E5E7EB");
                brush.GradientStops.Add(new GradientStop(color, (float)stripe / Stripes));
                brush.GradientStops.Add(new GradientStop(color, (float)(stripe + 1) / Stripes));
            }
            return brush;
        }
    }

    private static readonly string[] BrushNames = ["Solid", "Linear gradient", "Radial gradient"];
    private static readonly string[] ShadowNames = ["None", "Soft", "Sharp", "Gradient"];
    private static readonly string[] ClipNames = ["None", "Ellipse", "Rounded rectangle"];

    /// <summary>
    /// MAUI parity P7 editors on both previews: a solid or gradient <c>Background</c> (<paramref name="setBackground"/> applies a
    /// gradient, or <c>null</c> for the page's solid fill, e.g. a BoxView's color), a <c>Shadow</c> and a <c>Clip</c> geometry.
    /// </summary>
    protected void EffectEditors(VisualElement skia, VisualElement? native, Action<VisualElement, Brush?>? setBackground = null)
    {
        setBackground ??= (view, brush) => view.Background = brush;
        Choice("Background brush", BrushNames, "Solid", name =>
        {
            setBackground(skia, CreateBrush(name));
            if (native is not null) setBackground(native, CreateBrush(name));
        }, () => BrushName(skia.Background), native is null ? null : () => BrushName(native.Background));
        Choice(nameof(VisualElement.Shadow), ShadowNames, "None", name =>
        {
            skia.Shadow = CreateShadow(name)!;
            if (native is not null) native.Shadow = CreateShadow(name)!;
        }, () => ShadowName(skia.Shadow), native is null ? null : () => ShadowName(native.Shadow));
        Choice(nameof(VisualElement.Clip), ClipNames, "None", name =>
        {
            skia.Clip = CreateClip(name, skia);
            if (native is not null) native.Clip = CreateClip(name, native);
        }, () => ClipName(skia.Clip), native is null ? null : () => ClipName(native.Clip));
    }

    private static Brush? CreateBrush(string name) => name switch
    {
        "Linear gradient" => new LinearGradientBrush([new GradientStop(Accent, 0), new GradientStop(DemoColors.SampleA, 1)], new Point(0, 0), new Point(1, 1)),
        "Radial gradient" => new RadialGradientBrush([new GradientStop(DemoColors.SampleA, 0), new GradientStop(Accent, 1)], new Point(0.5, 0.5), 0.6),
        _ => null
    };

    private static string BrushName(Brush? brush) => brush switch
    {
        LinearGradientBrush => "Linear gradient",
        RadialGradientBrush => "Radial gradient",
        _ => "Solid"
    };

    private static Shadow? CreateShadow(string name) => name switch
    {
        "Soft" => new Shadow { Brush = Colors.Black, Offset = new Point(6, 8), Radius = 14, Opacity = 0.45f },
        "Sharp" => new Shadow { Brush = DemoColors.Ink, Offset = new Point(8, 8), Radius = 0, Opacity = 0.8f },
        "Gradient" => new Shadow
        {
            Brush = new LinearGradientBrush([new GradientStop(DemoColors.SampleA, 0), new GradientStop(Accent, 1)], new Point(0, 0), new Point(1, 0)),
            Offset = new Point(0, 10), Radius = 12, Opacity = 0.9f
        },
        _ => null
    };

    private static string ShadowName(Shadow? shadow) => shadow switch
    {
        null => "None",
        { Brush: GradientBrush } => "Gradient",
        { Radius: 0 } => "Sharp",
        _ => "Soft"
    };

    /// <summary>A clip in the view's coordinates (MAUI geometries do not follow the size): sized from its current bounds.</summary>
    private static Microsoft.Maui.Controls.Shapes.Geometry? CreateClip(string name, VisualElement view)
    {
        var width = view.Width > 0 ? view.Width : 160;
        var height = view.Height > 0 ? view.Height : 100;
        return name switch
        {
            "Ellipse" => new Microsoft.Maui.Controls.Shapes.EllipseGeometry { Center = new Point(width / 2, height / 2), RadiusX = width / 2, RadiusY = height / 2 },
            "Rounded rectangle" => new Microsoft.Maui.Controls.Shapes.RoundRectangleGeometry(new CornerRadius(24, 4, 24, 4), new Rect(0, 0, width, height)),
            _ => null
        };
    }

    private static string ClipName(Microsoft.Maui.Controls.Shapes.Geometry? clip) => clip switch
    {
        Microsoft.Maui.Controls.Shapes.EllipseGeometry => "Ellipse",
        Microsoft.Maui.Controls.Shapes.RoundRectangleGeometry => "Rounded rectangle",
        _ => "None"
    };

    protected void ActionButton(string title, Action action)
    {
        var button = new SkUiButton { Text = title, Background = Accent, TextColor = Colors.White, AutomationId = title.Replace(" ", "") };
        button.Clicked += (_, _) => action();
        AddEditor(title, button, property: false);
    }

    protected void OnReset(Action action) => _resets.Add(action);

    /// <summary>
    /// A <c>FontFeatures</c> editor: a multiple-choice list of the features the control's font has
    /// (<see cref="SkUiFontFeatures.SupportedBy"/>), each row with its name and description (<see cref="SkUiFontFeature.Info"/>).
    /// A feature the font applies by default is offered turned off; those the shaper needs for the script are left out. The list
    /// follows the font (<paramref name="fontFamily"/>, <paramref name="fontAttributes"/>); chosen features the font lacks stay
    /// listed, marked.
    /// </summary>
    protected void FontFeaturesEditor(Func<string?> fontFamily, Func<FontAttributes> fontAttributes, Action<SkUiFontFeatures?> apply,
        Func<SkUiFontFeatures?> skia)
    {
        const string name = nameof(SkUiLabel.FontFeatures);
        var picker = new SkUiPicker
        {
            Title = name, SelectionMode = SkUiSelectionMode.Multiple, FillColor = Colors.White, TextColor = Ink, TitleColor = DemoColors.Caption,
            AutomationId = "Edit" + name, ItemTemplate = new DataTemplate(() => new FontFeatureRow())
        };
        var updating = false; // the editor writes the picker or the property: no echo back
        HashSet<SkUiFontFeature> Chosen() => [.. picker.SelectedItems.OfType<FontFeatureItem>().Select(item => item.Feature)];
        void Rebuild()
        {
            var current = SkUiFontFeatures.OrNull(skia());
            var fontTags = SkUiFontFeatures.SupportedBy(fontFamily(), fontAttributes());
            var items = fontTags.Select(FontFeatureItem.For).OfType<FontFeatureItem>().ToList();
            // One row per tag: a value set in code (kern on, salt=2, a script feature) takes its tag's row.
            foreach (var feature in current ?? SkUiFontFeatures.Empty)
            {
                if (items.Exists(item => item.Feature == feature))
                    continue;
                items.RemoveAll(item => item.Feature.Tag == feature.Tag && !current!.Contains(item.Feature)); // rows of the list stay
                items.Add(FontFeatureItem.Set(feature, inFont: fontTags.Contains(feature.Tag)));
            }
            items.Sort((first, second) => StringComparer.CurrentCulture.Compare(first.Title, second.Title));
            updating = true;
            try
            {
                picker.ItemsSource = items;
                picker.SelectedItems = [.. items.Where(item => current?.Contains(item.Feature) == true)];
                picker.Title = items.Count > 0 ? name : "No OpenType features in this font";
                picker.IsEnabled = items.Count > 0;
            }
            finally { updating = false; }
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (updating)
                return;
            var chosen = picker.SelectedItems.OfType<FontFeatureItem>().Select(item => item.Feature).ToArray();
            updating = true;
            try { apply(chosen.Length == 0 ? null : SkUiFontFeatures.Create(chosen)); }
            finally { updating = false; }
        };
        AddEditor(name, picker);
        // A new font has other features; a value set elsewhere shows.
        foreach (var watched in new[] { nameof(SkUiLabel.FontFamily), nameof(SkUiLabel.FontAttributes), name })
        {
            if (!_syncs.TryGetValue(watched, out var syncs))
                _syncs[watched] = syncs = [];
            syncs.Add(fromNative =>
            {
                if (!fromNative && !updating)
                    Rebuild();
            });
        }
        _resets.Add(() =>
        {
            updating = true;
            try { apply(null); }
            finally { updating = false; }
            Rebuild();
        });
        _checks.Add((name, () => Chosen().SetEquals(skia() ?? SkUiFontFeatures.Empty)));
        Rebuild();
    }

    /// <summary>A row of the <c>FontFeatures</c> editor: the feature it adds and what it is; the field shows the features' text.</summary>
    private sealed record FontFeatureItem(SkUiFontFeature Feature, string Title, string Description)
    {
        /// <summary>The row of a font's feature <paramref name="tag"/>; <c>null</c> for one the shaper applies for the script.</summary>
        public static FontFeatureItem? For(string tag)
        {
            var info = SkUiFontFeature.Describe(tag);
            return info?.Default switch
            {
                SkUiFontFeatureDefault.Required => null,
                SkUiFontFeatureDefault.On => new(SkUiFontFeature.Disable(tag), $"{info.Name} off", info.Description + " On by default."),
                null => new(SkUiFontFeature.Enable(tag), tag, "The font's own feature (not in the OpenType registry)."),
                _ => new(SkUiFontFeature.Enable(tag), info.Name, info.Description)
            };
        }

        /// <summary>The row of a <paramref name="feature"/> set elsewhere that no font row offers: a value of its own, or a tag the font lacks.</summary>
        public static FontFeatureItem Set(SkUiFontFeature feature, bool inFont) =>
            new(feature, (feature.Info?.Name ?? feature.Tag) + feature.Value switch { 0 => " off", 1 => " on", var value => $" {value}" },
                inFont ? feature.Info?.Description ?? "The font's own feature." : "Not in this font: it draws nothing different.");

        public override string ToString() => Feature.ToString();
    }

    /// <summary>The look of a <see cref="FontFeatureItem"/> in the list: its name and text form, its description under it.</summary>
    private sealed class FontFeatureRow : SkUiVerticalStackLayout
    {
        private readonly SkUiLabel _title = new() { FontSize = 15, TextColor = DemoColors.Ink };
        private readonly SkUiLabel _description = new() { FontSize = 12, TextColor = DemoColors.Caption, LineBreakMode = LineBreakMode.WordWrap };

        public FontFeatureRow()
        {
            Spacing = 1;
            Padding = new Thickness(0, 4);
            Children.Add(_title);
            Children.Add(_description);
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not FontFeatureItem item)
                return;
            _title.Text = $"{item.Title} ({item.Feature})";
            _description.Text = item.Description;
        }
    }

    /// <summary>A <c>PressedScale</c> editor: the look's (-1), none (1) or a scale down; <paramref name="skia"/> reads it back.</summary>
    protected void PressedScaleChoice(Action<double> apply, Func<double> skia) =>
        Choice(nameof(SkUiView.PressedScale), PressedScales.Keys.ToArray(), LookPressedScale, name => apply(PressedScales[name]),
            // Exact: the editor's own values come back unchanged.
            () => PressedScales.FirstOrDefault(entry => entry.Value == skia()).Key ?? skia().ToString(System.Globalization.CultureInfo.InvariantCulture));

    private const string LookPressColor = "The look's";
    private static readonly Dictionary<string, Color?> PressColors = new()
    {
        [LookPressColor] = null, ["Gold, half see-through"] = Colors.Gold.WithAlpha(0.5f), ["Red, opaque"] = Colors.Red
    };

    /// <summary>A press feedback color editor (<c>PressEffectColor</c>; a native control's Android <c>RippleColor</c>): the look's, or a color.</summary>
    protected void PressColorChoice(Action<Color?> apply, Func<Color?> skia, string name = nameof(SkUiView.PressEffectColor)) =>
        Choice(name, PressColors.Keys.ToArray(), LookPressColor, choice => apply(PressColors[choice]),
            () => PressColors.FirstOrDefault(entry => Equals(entry.Value, skia())).Key ?? skia()!.ToArgbHex(true));

    protected void Feedback(string skia, string? native = null)
    {
        _skiaStatus.Text = skia;
        if (_nativeStatus is not null) _nativeStatus.Text = native ?? string.Empty;
    }

    private void UpdateBounds()
    {
        var hw = _hwAccelerated ? "on" : "off";
        Feedback(
            $"Bounds {SkiaControl.Width:F0} x {SkiaControl.Height:F0}  ·  HW {hw}",
            NativeControl is null ? null : $"Bounds {NativeControl.Width:F0} x {NativeControl.Height:F0}");
    }

    internal string[] CheckProperties()
    {
        var failures = _checks.Where(check => !check.Check()).Select(check => check.Name).ToArray();
        _result.Text = failures.Length == 0 ? $"PASS: {_checks.Count} property checks" : "FAIL: " + string.Join(", ", failures);
        _result.TextColor = failures.Length == 0 ? DemoColors.Pass : DemoColors.Fail;
        _result.IsVisible = true;
        return failures;
    }

    internal void ResetProperties()
    {
        foreach (var reset in _resets) reset();
        if (_initialAreaHeight > 0)
            SetAreaHeight(_initialAreaHeight);
        _result.Text = string.Empty;
        _result.IsVisible = false;
        UpdateBounds();
    }

    protected override void OnDisappearing()
    {
        _help.Hide();
        _host.AnimationClock.StopAll();
        base.OnDisappearing();
    }
}
