using MauiSkiaUi;
using MauiSkiaUiTour;

namespace MauiSkiaUiDemo;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		var items = new Dictionary<DemoFlyoutEntry, ShellItem>();
		// The search and release pages are the flyout's top rows but the last items, so the first gallery is the start page
		// unless the release has new or changed demos (below).
		foreach (var entry in DemoFlyout.Entries)
		{
			var item = new FlyoutItem
			{
				Title = entry.Title,
				Items = { new ShellContent { Title = entry.Title, Route = entry.Route, ContentTemplate = new DataTemplate(entry.Create) } }
			};
			Items.Add(item);
			items.Add(entry, item);
		}
		// During development the demo opens on what this release added or changed; a release with none yet starts on the gallery.
		if (DemoRelease.Demos.Count > 0)
			CurrentItem = items[DemoFlyout.Release];
		// Shell's own flyout list has no group captions: draw the groups ourselves. The header is opaque: on iOS the list
		// scrolls under it.
		FlyoutBackgroundColor = Colors.White;
		FlyoutHeaderBehavior = FlyoutHeaderBehavior.Fixed;
		FlyoutHeader = new SkUiLabel
		{
			Text = Title, TextColor = DemoColors.Ink, FontFamily = DemoFonts.OpenSansSemibold, FontSize = 18, Padding = new Thickness(20, 16, 20, 4),
			Background = Colors.White
		};
		FlyoutContent = new DemoFlyoutView(this, items);
		// Hierarchical routes for per-control demos (pushed from the category galleries).
		foreach (var demo in ComponentDemos.All)
			Routing.RegisterRoute(demo.Route, demo.PageType);
		// Scripted smoke run: SKUI_TOUR=1 opens every flyout page and component demo (scripts/page_tour.sh).
		PageTour.StartIfRequested(this, () =>
		[
			.. DemoFlyout.Entries.Select(entry => new PageTour.Step(entry.Title, () => GoToAsync("//" + entry.Route))),
			.. ComponentDemos.All.Select(demo => new PageTour.Step(demo.Route,
				async () =>
				{
					await GoToAsync("//" + DemoFlyout.Groups[0].Entries[0].Route);
					await GoToAsync(demo.Route);
				},
				() => GoToAsync("..")))
		]);
		// Scripted runs: SKUI_DEMO_ROUTE=effects-stress opens a flyout page at launch, SKUI_DEMO_ROUTE=demo-SkUiBadge a gallery page.
		if (Environment.GetEnvironmentVariable("SKUI_DEMO_ROUTE") is { Length: > 0 } route)
			Loaded += async (_, _) =>
			{
				try
				{
					if (route.StartsWith(ComponentDemo.RoutePrefix, StringComparison.Ordinal))
					{
						await GoToAsync("//" + DemoFlyout.Groups[0].Entries[0].Route);
						await GoToAsync(route);
					}
					else
						await GoToAsync("//" + route);
				}
				catch (Exception ex) { Console.WriteLine($"[Demo] route '{route}': {ex.Message}"); }
			};
	}

	protected override void OnNavigated(ShellNavigatedEventArgs args)
	{
		base.OnNavigated(args);
		if (DemoTrace.LogPath is not null)
			DemoTrace.Enqueue($"navigated {args.Source} -> {args.Current?.Location}");
	}
}
