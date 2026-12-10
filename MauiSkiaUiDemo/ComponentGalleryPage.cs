using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>Gallery of the dedicated component demos of one <see cref="ComponentCategory"/> (one flyout entry per category).</summary>
public sealed class ComponentGalleryPage : ContentPage
{
    private bool _navigating;

    // Shown while the page is too narrow for the SkUi and MAUI previews side by side, or too short for the previews and the
    // editors: a phone in landscape is wide enough, but has no height left. A tablet in landscape (~650 tall under the bars) fits.
    private readonly SkUiLabel _narrowNote = new()
    {
        Text = "This demo works best on larger screens like tablets or desktops.",
        TextColor = DemoColors.Caption, Background = DemoColors.SoftSurface, FontFamily = DemoFonts.OpenSansRegular, FontSize = 12,
        Padding = new Thickness(16, 8), IsVisible = false, AutomationId = "NarrowScreenNote"
    };

    public ComponentGalleryPage(ComponentCategory category)
    {
        Category = category;
        Title = ComponentCategoryInfo.Title(category);
        Background = DemoColors.PageBackground;
        var rows = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(16, 8, 16, 24) };
        if (ComponentCategoryInfo.Intro(category) is { } intro)
            rows.Children.Add(new SkUiLabel
            {
                Text = intro, TextColor = DemoColors.Caption, FontFamily = DemoFonts.OpenSansRegular, FontSize = 13,
                Margin = new Thickness(0, 0, 0, 8), AutomationId = "GalleryIntro"
            });
        foreach (var demo in ComponentDemos.All.Where(demo => demo.Category == category))
        {
            // The control's type and what the page is for, then which MAUI control it replaces.
            var text = new FormattedString { Spans = { new Span { Text = demo.Title, FontFamily = DemoFonts.OpenSansSemibold, FontSize = 15 } } };
            if (demo.Description is { Length: > 0 } description)
                text.Spans.Add(new Span
                {
                    Text = "\n" + description, FontFamily = DemoFonts.OpenSansRegular, FontSize = 12, TextColor = DemoColors.Caption
                });
            var button = DemoRow(text, "Open" + demo.Name);
            button.Clicked += async (_, _) => await Navigate(demo.Route);
            rows.Children.Add(button);
        }
        // One drawn surface: the note above the scrolling list of demos.
        var catalog = new SkUiScrollView { Content = rows, AutomationId = "ComponentCatalog" };
        Grid.SetRow(catalog, 1);
        Content = new SkUiGrid
        {
            Background = DemoColors.PageBackground, RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)],
            Children = { _narrowNote, catalog }
        };
        SizeChanged += (_, _) => UpdateNarrowNote(Width, Height);
    }

    /// <summary>A gallery row: a white card with the demo's text that opens it when clicked (also on the release page).</summary>
    internal static SkUiButton DemoRow(FormattedString text, string automationId) => new()
    {
        FormattedText = text, Background = Colors.White, TextColor = DemoColors.Ink, LineBreakMode = LineBreakMode.WordWrap,
        HorizontalTextAlignment = TextAlignment.Start, Padding = new Thickness(16, 8), MinimumHeightRequest = 52, CornerRadius = 4,
        BorderColor = DemoColors.Border, BorderWidth = 1, AutomationId = automationId
    };

    /// <summary>The category whose demos this page lists.</summary>
    public ComponentCategory Category { get; }

    internal bool ShowsNarrowNote => _narrowNote.IsVisible;

    /// <summary>Shortest page that shows no note: a judgment value, below a tablet in landscape (~650) and above a phone in landscape (~340).</summary>
    internal const double NarrowNoteMinHeight = 480;

    internal void UpdateNarrowNote(double width, double height) =>
        _narrowNote.IsVisible = width > 0 && height > 0 && (width < ComponentDemoPage.SideBySideMinWidth || height < NarrowNoteMinHeight);

    private async Task Navigate(string route)
    {
        if (_navigating) return;
        _navigating = true;
        try { await Shell.Current.GoToAsync(route); }
        finally { _navigating = false; }
    }
}
