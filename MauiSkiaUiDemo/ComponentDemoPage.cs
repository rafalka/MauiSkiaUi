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
    internal View? NativeControl { get; }
    internal bool IsWide { get; private set; }
    internal SkUiLayout Editors => _editors;
    internal EditorHelpBubble Help => _help;
    /// <summary>Every editor's title and description (<c>null</c>: no (?) button).</summary>
    internal List<(string Title, bool Property, EditorHelpEntry? Help)> EditorDescriptions { get; } = [];

    /// <summary>Whether the preview host uses a GPU Skia surface (<see cref="SkUiView.HwAccelerated"/>).</summary>
    protected bool HwAccelerated => _hwAccelerated;

    /// <param name="minimumWidth">
    /// Without size ranges: the least initial <c>WidthRequest</c>, for controls whose natural width is too narrow to try them
    /// (a text input sized to its short placeholder); the height stays natural.
    /// </param>
    /// <param name="fillHeight">
    /// The preview fills the area's height (a scroller holding a whole page): no <c>HeightRequest</c> editor, the area starts
    /// this tall (shortened on small pages) and the splitter below it sets the preview's height. Replaces <paramref name="heightRange"/>.
    /// </param>
    protected ComponentDemoPage(string name, SkUiView skia, View? native = null, (double Min, double Max, double Initial)? widthRange = null,
        (double Min, double Max, double Initial)? heightRange = null, double minimumWidth = 0, double? fillHeight = null)
    {
        _minimumWidth = minimumWidth;
        // The gallery's title for the page (control and purpose), so the two never disagree.
        Title = ComponentDemos.All.FirstOrDefault(demo => demo.PageType == GetType())?.Title ?? name;
        Background = DemoColors.PageBackground;
        SkiaControl = skia;
        NativeControl = native;
        skia.AutomationId = "SkiaPreview";
        if (native is not null) native.AutomationId = "NativePreview";
        _host = CreatePreviewHost(skia, hwAccelerated: true);
        // Pages whose height range starts below 0 can leave the control at its own height (HeightRequest -1: a picker whose
        // tokens add lines), and the area grows with it. Only those: a scroller (fillHeight) measures to its whole content.
        _growsWithControl = heightRange is { Min: < 0 } && fillHeight is null;
        if (_growsWithControl)
        {
            // Drawn views raise no MeasureInvalidated, but a measure invalidation also invalidates their paint: checked once per
            // dispatch (the measure is cached, and the area only grows, so this settles).
            skia.PaintInvalidated += (_, _) =>
            {
                if (_ownHeightCheckPending)
                    return;
                _ownHeightCheckPending = true;
                Dispatcher.Dispatch(() =>
                {
                    _ownHeightCheckPending = false;
                    GrowAreaForOwnHeight();
                });
            };
            Loaded += (_, _) => GrowAreaForOwnHeight();
        }
        skia.HorizontalOptions = LayoutOptions.Center;
        skia.VerticalOptions = fillHeight is null ? LayoutOptions.Center : LayoutOptions.Fill;
        if (native is not null)
        {
            native.HorizontalOptions = LayoutOptions.Center;
            native.VerticalOptions = LayoutOptions.Center;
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
        ToolbarItems.Add(new ToolbarItem("Reset", null, ResetProperties));
        ToolbarItems.Add(new ToolbarItem("Check properties", null, () => CheckProperties()));
        // Blocks the UI thread to demonstrate that HW surfaces keep compositing, spinning and flinging on the
        // render thread (start a fling or watch a spinner, then tap this).
        // Primary order: iOS Shell turns Secondary items into UIMenu actions that require an icon
        // (a null IconImageSource crashes in UIImage.FromBundle).
        ToolbarItems.Add(new ToolbarItem("Stall 2s", null, () => Thread.Sleep(2000)) { AutomationId = "StallUi" });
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
        // Without explicit ranges the sizes switch to the control's natural size (its SkUiLook default), measured once
        // the page is loaded. The preview area starts at the control's initial height plus a margin (a check box gets a
        // short area, a scroller a tall one) and grows with HeightRequest; the splitter below it changes it.
        _autoSize = widthRange is null && heightRange is null && fillHeight is null;
        _areaKnown = !_autoSize;
        Number(nameof(View.WidthRequest), widthRange?.Min ?? 60, widthRange?.Max ?? 260, widthRange?.Initial ?? 220, value => SetBoth(View.WidthRequestProperty, value), () => skia.WidthRequest, native is null ? null : () => native.WidthRequest);
        if (fillHeight is { } area)
        {
            SetAreaHeight(area);
            _initialAreaHeight = area;
        }
        else
            Number(nameof(View.HeightRequest), heightRange?.Min ?? 40, heightRange?.Max ?? 160, heightRange?.Initial ?? 120, value =>
            {
                // A height range starting below 0: the low end of the slider is the control's own height (-1).
                if (_growsWithControl && value < OwnHeightBelow)
                    value = -1;
                SetBoth(View.HeightRequestProperty, value);
                if (value < 0)
                    GrowAreaForOwnHeight();
                else
                    GrowAreaFor(value);
            }, () => skia.HeightRequest, native is null ? null : () => native.HeightRequest);
        if (_autoSize)
            Loaded += OnLoadedAutoSize;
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
    /// The comparison panels are always light. On Apple platforms a native control follows the system's appearance where MAUI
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

    private readonly bool _autoSize;
    private readonly double _minimumWidth;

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
    /// <summary>The area Reset returns to.</summary>
    private double _initialAreaHeight = -1;
    // The control's initial height is known (at once with explicit size ranges, once loaded for natural sizes).
    private bool _areaKnown;
    // The initial area was fitted to the page height, or the user resized it: the page size no longer changes it.
    private bool _areaFitted;

    private void OnLoadedAutoSize(object? sender, EventArgs args)
    {
        Loaded -= OnLoadedAutoSize;
        // The fallback size was applied at construction; clear it to measure the natural size.
        SkiaControl.WidthRequest = -1;
        SkiaControl.HeightRequest = -1;
        var natural = ((IView)SkiaControl).Measure(double.PositiveInfinity, double.PositiveInfinity);
        // Controls without a natural size (empty views, layouts) keep the old defaults. Scrollers measure to their whole
        // content, so their pages pass explicit size ranges instead.
        var width = Math.Max(natural.Width >= 1 ? Math.Ceiling(natural.Width) : 220, _minimumWidth);
        var height = natural.Height >= 1 ? Math.Ceiling(natural.Height) : 120;
        SetNumberInitial(nameof(View.WidthRequest), width, Math.Max(8, Math.Floor(width / 4)), Math.Max(width * 2, 320));
        SetNumberInitial(nameof(View.HeightRequest), height, Math.Max(8, Math.Floor(height / 4)), height * 2);
        // Shrinks the fallback size's area to the natural size's.
        SetAreaHeight(height + 2 * AreaMargin);
        _initialAreaHeight = _areaHeight;
        _areaKnown = true;
        FitAreaToPage();
    }

    /// <summary>
    /// A control at its own height (<c>HeightRequest</c> -1) grows the preview area to its height at its width, measured
    /// without the area's limit (it never shrinks it). Pages that size the control from its natural size do so once loaded.
    /// </summary>
    private bool _ownHeightCheckPending;

    /// <summary>The preview area's height (tests).</summary>
    internal double PreviewAreaHeight => _areaHeight;

    /// <summary>The page's height range starts below 0: the control may keep its own height, and the area grows with it.</summary>
    private readonly bool _growsWithControl;

    /// <summary>With <see cref="_growsWithControl"/>, HeightRequest editor values below this are the control's own height (-1).</summary>
    private const double OwnHeightBelow = 24;

    private void GrowAreaForOwnHeight()
    {
        var skia = SkiaControl;
        // _previewRow is null while the constructor still builds the page (a dispatcher may run this at once).
        if (!_growsWithControl || skia.HeightRequest >= 0 || _previewRow is null)
            return;
        var width = skia.WidthRequest >= 0 ? skia.WidthRequest : double.PositiveInfinity;
        var height = ((IView)skia).Measure(width, double.PositiveInfinity).Height;
        if (height >= 1)
            GrowAreaFor(Math.Ceiling(height));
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
        var panels = PanelRows;
        var max = Math.Max(MinAreaHeight, (Height * MaxInitialAreaShare - _comparisons.RowSpacing * (panels - 1)) / panels - PanelChrome);
        if (_areaHeight <= max)
            return;
        SetNumberInitial(nameof(View.HeightRequest), max - 2 * AreaMargin);
        // The control's range may not go as low (it is then clipped); the area keeps the limit.
        SetAreaHeight(max);
        _initialAreaHeight = max;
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
            Background = Colors.White,
            BackgroundColor = Colors.White,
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
        _host = CreatePreviewHost(content, enabled);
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
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], Background = Colors.White };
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
            if (args.PropertyName is { } name && !OneWay.Contains(name) && _syncs.TryGetValue(name, out var syncs))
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
        var valueLabel = Caption(initial.ToString("0.##"));
        Grid.SetColumn(valueLabel, 1);
        var row = new SkUiGrid { ColumnDefinitions = [new(GridLength.Star), new(new GridLength(48))], ColumnSpacing = 8, Children = { slider, valueLabel } };
        // Out of range or (whole) fractional values are not shown: the slider would clamp or round them and apply that.
        // NaN fails every comparison below: not shown.
        apply = Synced(name, apply, follow ?? skia, native, value =>
        {
            if (Math.Abs(value - slider.Value) >= 0.001 && value >= slider.Minimum && value <= slider.Maximum
                && (!whole || Math.Abs(value - Math.Round(value)) < 0.001))
                slider.Value = value;
        });
        void Apply(double value) { apply(value); valueLabel.Text = value.ToString("0.##"); }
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

    /// <summary>Moves a <see cref="Number"/> editor to <paramref name="value"/> (clamped) and applies it, as a user would (presets).</summary>
    protected void SetNumber(string name, double value)
    {
        if (_numbers.TryGetValue(name, out var number))
            SetSlider(number.Slider, Math.Clamp(value, number.Slider.Minimum, number.Slider.Maximum), number.Apply);
    }

    /// <summary>Moves a <see cref="Choice{T}"/> editor to <paramref name="value"/> and applies it, as a user would (presets).</summary>
    protected void SetChoice<T>(string name, T value) where T : notnull
    {
        if (_choices.TryGetValue(name, out var choice) && Array.IndexOf(choice.Values, value) is >= 0 and var index)
            choice.Picker.SelectedIndex = index;
    }

    private readonly Dictionary<string, (SkUiPicker Picker, object[] Values)> _choices = [];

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

    protected void ColorEditor(string name, Color initial, Action<Color> apply, Func<Color> skia, Func<Color>? native = null)
    {
        var selected = initial;
        apply = Synced(name, apply, skia, native, value =>
        {
            if (selected.Equals(value))
                return;
            selected = value;
            apply(value);
        });
        var palette = new SkUiGrid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
        var colors = new[] { initial, DemoColors.SampleA, DemoColors.SampleB, DemoColors.Ink };
        for (var index = 0; index < colors.Length; index++)
        {
            var color = colors[index];
            var swatch = new SkUiButton { Background = color, HeightRequest = 44, BorderColor = Colors.Gray, BorderWidth = 1, CornerRadius = 4, AutomationId = $"Edit{name}{index}" };
            SemanticProperties.SetDescription(swatch, name + " " + color.ToArgbHex());
            ToolTipProperties.SetText(swatch, color.ToArgbHex());
            swatch.Clicked += (_, _) => { selected = color; apply(color); };
            palette.Add(swatch, index);
        }
        AddEditor(name, palette);
        _resets.Add(() => { selected = initial; apply(initial); });
        _checks.Add((name, () => skia().Equals(selected) && (native is null || native().Equals(selected))));
        apply(initial);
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
