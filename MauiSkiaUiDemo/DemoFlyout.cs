namespace MauiSkiaUiDemo;

/// <summary>One flyout entry: a root page of the demo shell.</summary>
/// <param name="Title">Flyout and page title.</param>
/// <param name="Route">Shell route (<c>SKUI_DEMO_ROUTE</c> opens it at launch).</param>
/// <param name="Create">Factory that builds the page when it is first shown.</param>
/// <param name="Icon">Path markup of a 16×16 outline icon drawn before the title in the flyout, or <see langword="null"/>.</param>
public sealed record DemoFlyoutEntry(string Title, string Route, Func<Page> Create, string? Icon = null);

/// <summary>A captioned group of flyout entries.</summary>
public sealed record DemoFlyoutGroup(string Title, IReadOnlyList<DemoFlyoutEntry> Entries);

/// <summary>
/// The demo shell's flyout: <see cref="Search"/> on top, then every other root page, grouped. <see cref="AppShell"/> builds
/// its items from it.
/// </summary>
public static class DemoFlyout
{
    /// <summary>The search page: the flyout's top row, outside the groups so it is not the start page.</summary>
    public static DemoFlyoutEntry Search { get; } = new("Search demos", "search", () => new DemoSearchPage(SearchablePages()),
        Icon: "M 12 6.5 A 5.5 5.5 0 1 1 1 6.5 A 5.5 5.5 0 1 1 12 6.5 M 10.5 10.5 L 15 15");

    /// <summary>
    /// The demos new or changed in this release (<see cref="DemoRelease"/>): the row under <see cref="Search"/>, and the start
    /// page while there are any.
    /// </summary>
    public static DemoFlyoutEntry Release { get; } = new("New in " + DemoRelease.Current, "release",
        () => new ReleaseDemosPage(DemoRelease.Current, DemoRelease.Demos),
        Icon: "M 8 1.5 L 9.9 5.8 L 14.5 6.2 L 11 9.3 L 12.1 13.8 L 8 11.4 L 3.9 13.8 L 5 9.3 L 1.5 6.2 L 6.1 5.8 Z");

    /// <summary>Groups in flyout order; the first entry is the start page when the release has no new or changed demos.</summary>
    public static IReadOnlyList<DemoFlyoutGroup> Groups { get; } =
    [
        new("Controls",
        [
            .. ComponentCategoryInfo.Order.Select(category => new DemoFlyoutEntry(
                ComponentCategoryInfo.Title(category), ComponentCategoryInfo.Route(category), () => new ComponentGalleryPage(category))),
            // After the categories: the start page and the page tour's base stay the light first gallery.
            new("All controls", "all-controls", () => new ControlsGalleryPage())
        ]),
        new("Showcase",
        [
            new("Composition", "composition", () => new ControlsPage()),
            new("Native nesting", "nesting", () => new NativeNestingPage()),
            new("Accessibility", "accessibility", () => new AccessibilityPage()),
            new("Primitives", "primitives", () => new MainPage())
        ]),
        new("Look",
        [
            new("Look & colors", "look", () => new LookAndColorSchemePage()),
            new("Looks side by side", "looks", () => new LooksSideBySidePage()),
            new("Look comparison", "look-comparison", () => new LookComparisonPage())
        ]),
        new("Performance",
        [
            new("Stress", "stress", () => new StressPage()),
            new("Effects stress", "effects-stress", () => new EffectsStressPage()),
            new("Scroll lag", "scroll-lag", () => new ScrollLagPage())
        ])
    ];

    /// <summary>Every flyout entry: the grouped pages in flyout order, then <see cref="Release"/> and <see cref="Search"/>.</summary>
    public static IEnumerable<DemoFlyoutEntry> Entries => Groups.SelectMany(group => group.Entries).Append(Release).Append(Search);

    // Every grouped page, captioned with its group.
    private static IEnumerable<DemoSearchItem> SearchablePages() =>
        Groups.SelectMany(group => group.Entries.Select(entry => new DemoSearchItem(entry.Title, group.Title + " · Page", "//" + entry.Route)));
}
