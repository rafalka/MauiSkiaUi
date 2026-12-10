using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// The component demos new or changed in a release (<see cref="DemoRelease"/>), each with what changed, in gallery order. The
/// demo starts here while the release has any; without them the page says so and the first gallery is the start page.
/// </summary>
public sealed class ReleaseDemosPage : ContentPage
{
    private bool _navigating;

    public ReleaseDemosPage(string release, IReadOnlyList<ComponentDemo> demos)
    {
        Title = "New in " + release;
        Background = DemoColors.PageBackground;
        Demos = demos;
        var rows = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(16, 8, 16, 24) };
        rows.Children.Add(new SkUiLabel
        {
            Text = demos.Count == 0
                ? $"No demo page is new or changed in {release} yet. Mark one with ChangedIn in ComponentDemos.cs."
                : $"Demo pages new or changed in {release}.",
            TextColor = DemoColors.Caption, FontFamily = DemoFonts.OpenSansRegular, FontSize = 13, Margin = new Thickness(0, 0, 0, 8),
            AutomationId = "ReleaseIntro"
        });
        foreach (var demo in demos)
        {
            // The control and what the page is for, what changed in the release, then the gallery it is in.
            var text = new FormattedString { Spans = { new Span { Text = demo.Title, FontFamily = DemoFonts.OpenSansSemibold, FontSize = 15 } } };
            if (demo.Changes is { Length: > 0 } changes)
                text.Spans.Add(new Span { Text = "\n" + changes, FontFamily = DemoFonts.OpenSansRegular, FontSize = 13 });
            text.Spans.Add(new Span
            {
                Text = "\n" + ComponentCategoryInfo.Title(demo.Category), FontFamily = DemoFonts.OpenSansRegular, FontSize = 12,
                TextColor = DemoColors.Caption
            });
            var row = ComponentGalleryPage.DemoRow(text, "Release" + demo.Name);
            row.Clicked += async (_, _) => await Navigate(demo.Route);
            rows.Children.Add(row);
        }
        Content = new SkUiScrollView { Content = rows, Background = DemoColors.PageBackground, AutomationId = "ReleaseDemos" };
    }

    /// <summary>The demos the page lists.</summary>
    public IReadOnlyList<ComponentDemo> Demos { get; }

    private async Task Navigate(string route)
    {
        if (_navigating) return;
        _navigating = true;
        try { await Shell.Current.GoToAsync(route); }
        finally { _navigating = false; }
    }
}
