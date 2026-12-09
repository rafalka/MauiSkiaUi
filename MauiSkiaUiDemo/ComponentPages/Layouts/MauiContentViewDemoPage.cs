using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// Interactive host demo for <see cref="SkUiMauiContentView"/> wrapping Editor and WebView.
/// Uses a 2-column grid that rearranges for phone vs tablet page widths. A sheet (modal, or a panel that is not) opens over the
/// native views: they are frozen while it covers them (1.20 S2).
/// </summary>
public sealed class MauiContentViewDemoPage : ComponentDemoPage
{
    private const double WideBreakpoint = 720;

    private readonly Editor _editor = new()
    {
        AutoSize = EditorAutoSizeOption.TextChanges,
        BackgroundColor = Colors.White,
        TextColor = Ink,
        FontFamily = DemoFonts.RobotoMono
    };
    private readonly WebView _webView = new();
    private readonly SkUiGrid _grid;
    private readonly SkUiLabel _sourceLabel;
    private readonly SkUiMauiContentView _editorHost;
    private readonly SkUiLabel _previewLabel;
    private readonly SkUiMauiContentView _webHost;
    private readonly SkUiButton _refresh;
    private readonly SkUiHorizontalStackLayout _buttons;
    private readonly SkUiSheet _sheet;
    private bool _isWideLayout;

    public MauiContentViewDemoPage() : base(nameof(SkUiMauiContentView), new SkUiGrid { RowSpacing = 8, ColumnSpacing = 12, Padding = 12 },
        widthRange: (220, 1600, 320), heightRange: (300, 560, 440))
    {
        // The width starts at the full page width once it is known.
        SizeChanged += OnFirstSize;
        _editor.Text = "<h3>Live HTML</h3>\n<p>Edit this HTML \u2014 the WebView below updates as you type.</p>";
        _grid = (SkUiGrid)SkiaControl;
        _grid.ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)];
        _grid.RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)];

        _sourceLabel = new SkUiLabel { Text = "HTML source", FontAttributes = FontAttributes.Bold, TextColor = Ink, VerticalTextAlignment = TextAlignment.Center };
        _editorHost = new SkUiMauiContentView { Content = _editor };
        _previewLabel = new SkUiLabel { Text = "Live preview", FontAttributes = FontAttributes.Bold, TextColor = Ink, VerticalTextAlignment = TextAlignment.Center };
        _webHost = new SkUiMauiContentView { Content = _webView };
        _refresh = new SkUiButton { Text = "Refresh", FillColor = Accent, FontSize = 14 };
        var openSheet = new SkUiButton { Text = "Open sheet", FontSize = 14 };
        var openPanel = new SkUiButton { Text = "Open panel", FontSize = 14 };
        _buttons = new SkUiHorizontalStackLayout { Spacing = 8, Children = { _refresh, openSheet, openPanel } };
        var close = new SkUiButton { Text = "Close", FontSize = 14, HorizontalOptions = LayoutOptions.Start };
        _sheet = new SkUiSheet
        {
            Title = "Over the native views",
            Detents = [SkUiSheetDetent.FitContent, SkUiSheetDetent.Fraction(1)],
            Content = new SkUiVerticalStackLayout
            {
                Padding = new Thickness(16, 0, 16, 16),
                Spacing = 12,
                Children =
                {
                    new SkUiLabel
                    {
                        Text = "The editor and the web view this sheet covers are frozen: drawn as snapshots under it, they take no input, "
                            + "and a focused editor loses focus. They are live again once it no longer covers them.",
                        TextColor = Ink
                    },
                    close
                }
            }
        };
        openSheet.Clicked += (_, _) => Open(modal: true);
        openPanel.Clicked += (_, _) => Open(modal: false);
        close.Clicked += (_, _) => _sheet.IsOpen = false;

        _grid.Children.Add(_sourceLabel);
        _grid.Children.Add(_editorHost);
        _grid.Children.Add(_previewLabel);
        _grid.Children.Add(_webHost);
        _grid.Children.Add(_buttons);
        Grid.SetColumnSpan(_buttons, 2);
        _grid.Children.Add(_sheet);
        Grid.SetRowSpan(_sheet, 3);
        Grid.SetColumnSpan(_sheet, 2);

        ApplyResponsiveLayout(Width);
        SizeChanged += (_, _) => ApplyResponsiveLayout(Width);

        // Light document around the edited snippet: without it the WebView follows the system theme (Windows dark
        // mode renders an unstyled page dark, with the snippet's black text).
        void Apply() => _webView.Source = new HtmlWebViewSource
        {
            Html = "<html><head><meta name='color-scheme' content='light'><meta name='viewport' content='width=device-width, initial-scale=1'>"
                + "<style>body{background:#fff;color:#1b1b1b;font-family:sans-serif;margin:8px}</style></head><body>"
                + _editor.Text + "</body></html>"
        };
        Apply();
        _editor.TextChanged += (_, _) => Apply();
        _refresh.Clicked += (_, _) => Apply();
    }

    /// <summary>
    /// Tablet (wide): labels on row 0, Editor|WebView on row 1, the buttons (refresh, open a sheet or a panel) spanning row 2.
    /// Phone (narrow): HTML source|Editor on row 0, Live preview|WebView on row 1, the buttons (refresh, open a sheet or a panel) spanning row 2.
    /// </summary>
    private void ApplyResponsiveLayout(double pageWidth)
    {
        var wide = pageWidth >= WideBreakpoint;
        if (wide == _isWideLayout && pageWidth > 0) return;
        _isWideLayout = wide;

        if (wide)
        {
            // | HTML source | Live preview |
            // |   Editor    |   WebView    |
            // | Refresh · sheet · panel     |
            _grid.ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)];
            _grid.RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)];
            Place(_sourceLabel, row: 0, column: 0);
            Place(_previewLabel, row: 0, column: 1);
            Place(_editorHost, row: 1, column: 0);
            Place(_webHost, row: 1, column: 1);
        }
        else
        {
            // | HTML source | Editor  |
            // | Live preview | WebView |
            // | Refresh · sheet · panel |
            // Labels take only the width they need; the Editor and WebView get the rest.
            _grid.ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)];
            _grid.RowDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Auto)];
            Place(_sourceLabel, row: 0, column: 0);
            Place(_editorHost, row: 0, column: 1);
            Place(_previewLabel, row: 1, column: 0);
            Place(_webHost, row: 1, column: 1);
        }

        Place(_buttons, row: 2, column: 0);
        Grid.SetColumnSpan(_buttons, 2);
    }

    /// <summary>Opens the sheet modal (its scrim covers both native views) or as a panel that is not (only what it covers freezes).</summary>
    private void Open(bool modal)
    {
        _sheet.IsModal = modal;
        _sheet.IsOpen = true;
    }

    private double _autoWidth = double.NaN;

    /// <summary>Keeps the preview at the full page width until the WidthRequest slider is moved.</summary>
    private void OnFirstSize(object? sender, EventArgs args)
    {
        if (Width <= 0)
            return;
        if (!double.IsNaN(_autoWidth) && Math.Abs(SkiaControl.WidthRequest - _autoWidth) > 0.5)
        {
            SizeChanged -= OnFirstSize; // user picked a width
            return;
        }
        // Page padding (12 on each side) is all that separates the preview from the page edges.
        _autoWidth = Math.Clamp(Width - 24, 220, 1600);
        SetNumberInitial(nameof(WidthRequest), _autoWidth);
    }

    private static void Place(BindableObject view, int row, int column)
    {
        Grid.SetRow(view, row);
        Grid.SetColumn(view, column);
        Grid.SetColumnSpan(view, 1);
    }
}
