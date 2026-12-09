using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 S1: an open sheet's panel is a pane for screen readers: read by its title (else "Sheet" or "Dialog"), modal while the sheet
/// is its surface's modal pane, closed by their escape and dismiss actions, and reported when it appears, goes or is renamed
/// (Android's pane events).
/// </summary>
[Collection(GlobalStateCollection.Name)] // swaps SkUiStrings.Current
public class SheetPaneTests
{
    private const int Width = 400;
    private const int Height = 800;

    private static SkUiGrid Page(out SkUiSheet sheet, out SkUiButton inside)
    {
        inside = new SkUiButton { Text = "Inside" };
        sheet = new SkUiSheet { Content = new SkUiVerticalStackLayout { HeightRequest = 200, Children = { inside } } };
        return new SkUiGrid { Children = { new SkUiButton { Text = "Page" }, sheet } };
    }

    private static void Settle(SkUiTestSurface surface, ref double time)
    {
        for (var frame = 0; frame < 120; frame++)
        {
            time += 16;
            surface.Frame(time);
        }
    }

    private static bool IsInside(SkUiSemanticsNode node, SkUiSemanticsNode pane)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
            if (ReferenceEquals(current, pane))
                return true;
        return false;
    }

    [Fact]
    public void OpenSheetIsAPaneReadByItsTitle()
    {
        var root = Page(out var sheet, out var inside);
        sheet.Title = "Breaks";
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.Empty(SkUiSemanticsTree.Build(root).Panes);

        sheet.IsOpen = true;
        Settle(surface, ref time);
        var tree = SkUiSemanticsTree.Build(root);
        var pane = Assert.Single(tree.Panes);
        Assert.Equal(new SkUiSemanticsPane("Breaks", IsModal: true, SkUiStrings.Current.SheetPaneText, HasTitle: true), pane.Pane);
        Assert.True(tree.HasModalPane);
        Assert.Equal(SkUiSemanticsRole.None, pane.Role);
        Assert.Null(pane.Label); // a container: its parts are read, not merged into it
        Assert.True((pane.Actions & SkUiSemanticsActions.Dismiss) != 0);
        Assert.True((pane.Actions & SkUiSemanticsActions.Activate) == 0);
        // The title, the grabber and the content are elements inside it.
        Assert.True(IsInside(tree.Find(inside)!, pane));
        Assert.Contains(tree.Flatten(), node => node.Label == "Breaks" && IsInside(node, pane));
        Assert.Contains(tree.Flatten(), node => node.Label == SkUiStrings.Current.SheetGrabberText && IsInside(node, pane));

        // Not modal: still a pane, but the page stays and it is not modal.
        sheet.IsModal = false;
        Settle(surface, ref time);
        tree = SkUiSemanticsTree.Build(root);
        Assert.False(Assert.Single(tree.Panes).Pane!.Value.IsModal);
        Assert.False(tree.HasModalPane);
        Assert.Contains(tree.Flatten(), node => node.Label == "Page");

        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.Empty(SkUiSemanticsTree.Build(root).Panes);
    }

    [Fact]
    public void WithoutATitleItIsReadAsWhatItIs()
    {
        var strings = SkUiStrings.Current;
        try
        {
            SkUiStrings.Current = new SkUiStrings { SheetPaneText = "Blatt", DialogPaneText = "Dialogfeld" };
            var root = Page(out var sheet, out _);
            sheet.Title = "  ";
            using var surface = new SkUiTestSurface(root, Width, Height);
            var time = 0d;
            sheet.IsOpen = true;
            Settle(surface, ref time);
            Assert.Equal(new SkUiSemanticsPane("Blatt", true, "Blatt", HasTitle: false), Assert.Single(SkUiSemanticsTree.Build(root).Panes).Pane);

            sheet.Presentation = SkUiSheetPresentation.Dialog;
            Settle(surface, ref time);
            Assert.Equal(new SkUiSemanticsPane("Dialogfeld", true, "Dialogfeld", HasTitle: false), Assert.Single(SkUiSemanticsTree.Build(root).Panes).Pane);

            sheet.Title = " Pick a time ";
            Settle(surface, ref time);
            Assert.Equal(new SkUiSemanticsPane("Pick a time", true, "Dialogfeld", HasTitle: true), Assert.Single(SkUiSemanticsTree.Build(root).Panes).Pane);
        }
        finally
        {
            SkUiStrings.Current = strings;
        }
    }

    [Fact]
    public void DismissActionClosesTheSheet()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var dismissed = 0;
        sheet.Closed += (_, args) => dismissed += args.IsDismissed ? 1 : 0;
        var owner = new SkUiSemanticsOwner(root);
        var pane = Assert.Single(owner.Tree.Panes);

        Assert.True(owner.Perform(pane.Id, SkUiSemanticsActions.Dismiss));
        Assert.False(sheet.IsOpen);
        // Closing: nothing more to dismiss.
        Assert.False(owner.Perform(pane.Id, SkUiSemanticsActions.Dismiss));
        Settle(surface, ref time);
        Assert.Equal(1, dismissed); // closed as dismissed (no result), as by Escape and Back
        Assert.Empty(owner.Tree.Panes);
    }

    [Fact]
    public void EscapeClosesThePaneAroundTheElementElseTheModalOne()
    {
        var root = Page(out var sheet, out var inside);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        var owner = new SkUiSemanticsOwner(root);

        // Nothing open: nothing to escape.
        surface.Frame(time);
        Assert.False(owner.Escape(null));

        // From an element inside.
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(owner.Escape(owner.Tree.Find(inside)!.Id));
        Assert.False(sheet.IsOpen);
        Settle(surface, ref time);

        // From the surface (a native view, or the container itself): the modal pane.
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(owner.Escape(null));
        Assert.False(sheet.IsOpen);
        Settle(surface, ref time);

        // A sheet that is not modal closes from inside, not from the page around it.
        sheet.IsModal = false;
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var page = owner.Tree.Flatten().First(node => node.Label == "Page");
        Assert.False(owner.Escape(page.Id));
        Assert.False(owner.Escape(null));
        Assert.True(sheet.IsOpen);
        Assert.True(owner.Escape(owner.Tree.Find(inside)!.Id));
        Assert.False(sheet.IsOpen);
    }

    /// <summary>A control of the app's that a screen reader can dismiss (a banner).</summary>
    private sealed class Dismissable : SkUiView
    {
        public int Dismissed;

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.Role = SkUiSemanticsRole.Text;
            info.Text = "Banner";
            info.Actions |= SkUiSemanticsActions.Dismiss;
        }

        protected override bool OnSemanticsAction(SkUiSemanticsActions action)
        {
            if (action != SkUiSemanticsActions.Dismiss)
                return base.OnSemanticsAction(action);
            Dismissed++;
            return true;
        }
    }

    [Fact]
    public void EscapeReachesAControlOfTheAppsThatOffersDismiss()
    {
        var banner = new Dismissable { HeightRequest = 40 };
        var child = new SkUiButton { Text = "Inside" };
        var root = new SkUiVerticalStackLayout { Children = { banner, child } };
        SkUiTestHelpers.Arrange(root, Width, Height);
        var owner = new SkUiSemanticsOwner(root);

        Assert.True(owner.Escape(owner.Tree.Find(banner)!.Id));
        Assert.Equal(1, banner.Dismissed);
        // Not from beside it, and not from the surface: only panes are found from there.
        Assert.False(owner.Escape(owner.Tree.Find(child)!.Id));
        Assert.False(owner.Escape(null));
        Assert.Equal(1, banner.Dismissed);
    }

    [Fact]
    public void PaneChangesAreReported()
    {
        var root = Page(out var sheet, out _);
        sheet.Title = "Breaks";
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var owner = new SkUiSemanticsOwner(root);
        var reports = new List<(SkUiPaneChange Change, string Title)>();
        owner.Changed += (_, _) => { };
        owner.PaneChanged += (node, change) => reports.Add((change, node.Pane!.Value.Title));

        sheet.IsOpen = true;
        Settle(surface, ref time);
        owner.Flush();
        Assert.Equal([(SkUiPaneChange.Appeared, "Breaks")], reports);

        reports.Clear();
        sheet.Title = "Lunch";
        Settle(surface, ref time);
        owner.Flush();
        Assert.Equal([(SkUiPaneChange.TitleChanged, "Lunch")], reports);

        reports.Clear();
        sheet.IsOpen = false;
        Settle(surface, ref time);
        owner.Flush();
        Assert.Equal([(SkUiPaneChange.Disappeared, "Lunch")], reports);
    }

    [Fact]
    public void APaneOpenWhenTheScreenReaderStartsIsNotReportedAsAppearing()
    {
        var root = Page(out var sheet, out var inside);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var owner = new SkUiSemanticsOwner(root);
        var reports = new List<SkUiPaneChange>();
        owner.Changed += (_, _) => { };
        owner.PaneChanged += (_, change) => reports.Add(change);

        inside.Text = "Changed";
        Settle(surface, ref time);
        owner.Flush();
        Assert.Empty(reports);
    }
}
