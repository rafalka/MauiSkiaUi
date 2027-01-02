using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Semantics trees of drawn surfaces (P10 in docs/archive/ImplementationPlan-1.0.md): which drawn nodes of either layer screen readers
/// read, what they read, where they are, and the actions they perform. Labels get a fixed size: without an installed
/// font (Linux CI) text measures empty, and zero-size views are not elements.
/// </summary>
public class AccessibilityTests
{
    private static SkUiVerticalStackLayout Stack(params ISkUiView[] children)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    private static SkUiHorizontalStackLayout Row(params ISkUiView[] children)
    {
        var row = new SkUiHorizontalStackLayout();
        foreach (var child in children)
            row.Children.Add(child);
        return row;
    }

    private static SkUiSemanticsTree Tree(SkUiView root, double width = 300, double height = 400)
    {
        SkUiTestHelpers.Arrange(root, width, height);
        return SkUiSemanticsTree.Build(root);
    }

    private static string Describe(SkUiSemanticsTree tree) =>
        string.Join(" | ", tree.Flatten().Select(node => $"{node.Role}:{node.Label}"));

    /// <summary>Draws its children in another order than they are read in.</summary>
    private sealed class CellRow : SkUiAbsoluteLayout
    {
        public CellRow(params (string Text, double X)[] cells)
        {
            foreach (var (text, x) in cells)
            {
                var label = new SkUiLabel { Text = text };
                AbsoluteLayout.SetLayoutBounds(label, new Rect(x, 0, 40, 20));
                Children.Add(label);
            }
        }

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.IsCellRow = true;
        }
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight, "Text:before | Text:a | Text:b1 | Text:b2 | Text:c | Text:after")]
    [InlineData(FlowDirection.RightToLeft, "Text:before | Text:a | Text:b1 | Text:b2 | Text:c | Text:after")]
    public void ARowOfCellsIsReadFromItsLeadingSide(FlowDirection direction, string expected)
    {
        var root = Stack(new SkUiLabel { Text = "before", HeightRequest = 20, WidthRequest = 50 }, new CellRow(("c", 100), ("a", 0), ("b1", 50), ("b2", 50)) { HeightRequest = 20 },
            new SkUiLabel { Text = "after", HeightRequest = 20, WidthRequest = 50 });
        root.FlowDirection = direction;
        Assert.Equal(expected, Describe(Tree(root)));
        SemanticProperties.SetDescription(root, "group"); // takes the texts around the row, and not the cells
        Assert.Equal("None:group | Text:a | Text:b1 | Text:b2 | Text:c", Describe(Tree(root)));
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void AFingerFindsWhatIsInFrontInARowOfCells(FlowDirection direction)
    {
        var root = Stack(new CellRow(("behind", 30), ("front", 0), ("apart", 100)) { HeightRequest = 20 }, new CellRow(("other behind", 30), ("other front", 0)) { HeightRequest = 20 });
        root.FlowDirection = direction;
        var tree = Tree(root);
        Assert.Equal("Text:front | Text:behind | Text:apart | Text:other front | Text:other behind", Describe(tree));
        foreach (var (front, behind) in new[] { ("front", "behind"), ("other front", "other behind") })
        {
            var (first, second) = (BoundsOf(front), BoundsOf(behind));
            Assert.Equal(front, tree.HitTest(first.Intersect(second).Center)?.Label);
            Assert.Equal(behind, tree.HitTest(new Point(direction == FlowDirection.LeftToRight ? second.Right - 2 : second.Left + 2, second.Center.Y))?.Label);
        }

        Rect BoundsOf(string label) => tree.Flatten().Single(node => node.Label == label).Bounds;
    }

    [Fact]
    public void ASliverIsNoElement()
    {
        var root = new SkUiAbsoluteLayout { ClipToBounds = true };
        foreach (var (text, x) in new[] { ("sliver", 299.995), ("shown", 299d) })
        {
            var label = new SkUiLabel { Text = text };
            AbsoluteLayout.SetLayoutBounds(label, new Rect(x, 0, 40, 20));
            root.Children.Add(label);
        }
        Assert.Equal("Text:shown", Describe(Tree(root)));
    }

    [Fact]
    public void ControlsAreElementsWithTheirRolesAndText()
    {
        var root = Stack(
            new SkUiLabel { Text = "Title", WidthRequest = 80, HeightRequest = 20 },
            new SkUiButton { Text = "Save" },
            new SkUiCheckBox { IsChecked = true },
            new SkUiSwitch(),
            new SkUiRadioButton { Content = "Monthly" },
            new SkUiSlider { Minimum = 0, Maximum = 10, Value = 5 },
            new SkUiProgressBar { Progress = 0.25 },
            new SkUiBox { HeightRequest = 10 },
            new SkUiImage { HeightRequest = 10 });
        var tree = Tree(root);

        Assert.Equal("Text:Title | Button:Save | CheckBox: | Switch: | RadioButton:Monthly | Slider: | ProgressBar:", Describe(tree));
        var nodes = tree.Flatten().ToList();
        Assert.Equal(SkUiCheckState.Checked, nodes[2].CheckState);
        Assert.Equal(SkUiCheckState.Unchecked, nodes[3].CheckState);
        Assert.Equal(new SkUiSemanticsRange(0, 10, 5), nodes[5].Range);
        Assert.Equal(SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement, nodes[5].Actions);
        Assert.Equal(new SkUiSemanticsRange(0, 1, 0.25), nodes[6].Range);
        Assert.Equal(SkUiSemanticsActions.Activate, nodes[1].Actions);
    }

    /// <summary>
    /// TalkBack takes an element that cannot be clicked or focused as part of the surface, so the bridge marks the ones to stop at:
    /// plain text on both layers, described images, progress and disabled controls; not the scroller around them, nor an image it
    /// has nothing to say about.
    /// </summary>
    [Fact]
    public void PlainElementsAreReadingStops()
    {
        var image = new SkUiImage { HeightRequest = 20 };
        SemanticProperties.SetDescription(image, "Company logo");
        var silent = new SkUiImage { HeightRequest = 20 };
        AutomationProperties.SetIsInAccessibleTree(silent, true);
        var scrolled = new SkUiScrollView { HeightRequest = 40, Content = new SkUiLabel { Text = "Scrolled", WidthRequest = 80, HeightRequest = 20 } };
        var tree = Tree(Stack(
            new SkUiLabel { Text = "Title", WidthRequest = 80, HeightRequest = 20 },
            new SkUiCoreHost().SetContent(new SkUiCoreLabel().SetText("Core title").SetWidth(80).SetHeight(20)),
            image,
            silent,
            new SkUiProgressBar { Progress = 0.25 },
            new SkUiProgressBar { IsIndeterminate = true },
            new SkUiButton { Text = "Save", IsEnabled = false },
            new SkUiSwitch { IsEnabled = false },
            scrolled));

        Assert.Equal(
            "Text:Title:True | Text:Core title:True | Image:Company logo:True | Image::False | ProgressBar::True | ProgressBar::False | Button:Save:True | Switch::True"
            + " | ScrollView::False | Text:Scrolled:True",
            string.Join(" | ", tree.Flatten().Select(node => $"{node.Role}:{node.Label}:{node.IsReadingStop}")));
    }

    /// <summary>
    /// A scroller's description is read instead of the texts inside, so the scroller is the stop; a tab's pane, named by its header
    /// only, is not: its texts are.
    /// </summary>
    [Fact]
    public void ADescribedScrollerIsAReadingStop()
    {
        var scroller = new SkUiScrollView { HeightRequest = 40, Content = new SkUiLabel { Text = "Long text", WidthRequest = 80, HeightRequest = 20 } };
        SemanticProperties.SetDescription(scroller, "Terms");
        var element = Assert.Single(Tree(Stack(scroller)).Flatten());
        Assert.Equal((SkUiSemanticsRole.ScrollView, "Terms", true), (element.Role, element.Label, element.IsReadingStop));

        var tabs = new SkUiTabView { HeightRequest = 200 };
        tabs.Tabs.Add(new SkUiTabItem { Header = "First", Content = new SkUiLabel { Text = "Inside", WidthRequest = 80, HeightRequest = 20 } });
        var tree = Tree(Stack(tabs));
        Assert.False(Assert.Single(tree.Flatten(), node => node.Role == SkUiSemanticsRole.ScrollView && node.Label == "First").IsReadingStop);
        Assert.True(Assert.Single(tree.Flatten(), node => node.Label == "Inside").IsReadingStop);
    }

    /// <summary>A card's texts are read as the card, whose label a screen reader stops at once; exposed ids are no stops.</summary>
    [Fact]
    public void ATappableCardIsOneReadingStop()
    {
        var status = new SkUiLabel { Text = "Shipped", AutomationId = "Status", WidthRequest = 80, HeightRequest = 20 };
        var card = Stack(new SkUiLabel { Text = "Order 42", WidthRequest = 80, HeightRequest = 20 }, status);
        card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => { }) });
        var root = Stack(card);
        SkUiTestHelpers.Arrange(root, 300, 400);

        var stop = Assert.Single(SkUiSemanticsTree.Build(root, exposeAutomationIds: true).Flatten(), node => node.IsReadingStop);
        Assert.Equal("Order 42, Shipped", stop.Label);
    }

    [Fact]
    public void SemanticPropertiesApply()
    {
        var image = new SkUiImage { HeightRequest = 20 };
        SemanticProperties.SetDescription(image, "Company logo");
        var heading = new SkUiLabel { Text = "Settings", WidthRequest = 80, HeightRequest = 20 };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        var button = new SkUiButton { Text = "→" };
        SemanticProperties.SetDescription(button, "Next page");
        SemanticProperties.SetHint(button, "Shows the next results");
        var hidden = new SkUiLabel { Text = "Decoration", WidthRequest = 80, HeightRequest = 20 };
        AutomationProperties.SetIsInAccessibleTree(hidden, false);
        var excluded = Stack(new SkUiButton { Text = "Hidden" });
        AutomationProperties.SetExcludedWithChildren(excluded, true);
        var tree = Tree(Stack(image, heading, button, hidden, excluded));

        Assert.Equal("Image:Company logo | Text:Settings | Button:Next page", Describe(tree));
        var nodes = tree.Flatten().ToList();
        Assert.Equal(SemanticHeadingLevel.Level1, nodes[1].HeadingLevel);
        Assert.Equal("Shows the next results", nodes[2].Hint);
    }

    [Fact]
    public void TappableContainerReadsItsTextAsOneElement()
    {
        var card = new SkUiBorder
        {
            Content = Stack(
                new SkUiLabel { Text = "Order 42", WidthRequest = 80, HeightRequest = 20 },
                new SkUiLabel { Text = "Shipped", WidthRequest = 80, HeightRequest = 20 },
                new SkUiButton { Text = "Track" })
        };
        card.Tapped += (_, _) => { };
        var tree = Tree(Stack(card));

        var element = Assert.Single(tree.Root.Children);
        Assert.Equal(SkUiSemanticsRole.None, element.Role);
        Assert.Equal("Order 42, Shipped", element.Label);
        Assert.Equal(SkUiSemanticsActions.Activate, element.Actions);
        // The button inside stays an element of its own, a child of the card.
        var button = Assert.Single(element.Children);
        Assert.Equal("Track", button.Label);
    }

    [Fact]
    public void DescribedContainerReplacesItsText()
    {
        var group = Row(new SkUiLabel { Text = "4.5", WidthRequest = 80, HeightRequest = 20 }, new SkUiLabel { Text = "★★★★☆", WidthRequest = 80, HeightRequest = 20 });
        SemanticProperties.SetDescription(group, "Rated 4.5 of 5");
        var tree = Tree(Stack(group));

        Assert.Equal("None:Rated 4.5 of 5", Describe(tree));
    }

    [Fact]
    public void RadioButtonReadsItsViewContent()
    {
        var radio = new SkUiRadioButton { Content = new SkUiLabel { Text = "Yearly plan", WidthRequest = 80, HeightRequest = 20 } };
        var tree = Tree(Stack(radio));

        Assert.Equal("RadioButton:Yearly plan", Describe(tree));
    }

    [Fact]
    public void CoreNodesReportTheirSemantics()
    {
        var button = new SkUiCoreButton { Text = "Core action" };
        var described = new SkUiCoreImage().SetSemanticDescription("Avatar").SetHeight(20);
        var stack = new SkUiCoreVerticalStackLayout();
        stack.Add(new SkUiCoreLabel().SetText("Core text").SetHeight(20));
        stack.Add(button);
        stack.Add(described);
        stack.Add(new SkUiCoreSwitch().SetIsChecked(true));
        stack.Add(new SkUiCoreSlider().SetValue(0.5));
        var tree = Tree(new SkUiCoreHost().SetContent(stack));

        Assert.Equal("Text:Core text | Button:Core action | Image:Avatar | Switch: | Slider:", Describe(tree));
        Assert.Equal(SkUiCheckState.Checked, tree.Flatten().ElementAt(3).CheckState);
    }

    [Fact]
    public void BoundsAreSurfaceCoordinatesOfTheVisiblePart()
    {
        var label = new SkUiLabel { Text = "Inner", HeightRequest = 30, WidthRequest = 100, Margin = new Thickness(10, 20, 0, 0), HorizontalOptions = LayoutOptions.Start };
        var content = Stack(new SkUiBox { HeightRequest = 50 }, label);
        var scroll = new SkUiScrollView { Content = content, HeightRequest = 100, Margin = new Thickness(5) };
        var root = Stack(scroll);
        var tree = Tree(root);

        var node = tree.Flatten().Single(n => n.Label == "Inner");
        Assert.Equal(new Rect(15, 75, 100, 30), node.Bounds);

        // Scrolled by 80: the label (at 70 in the content) moves up and its top 10 DIPs are cut by the viewport.
        content.Children.Add(new SkUiBox { HeightRequest = 400 });
        SkUiTestHelpers.Arrange(root, 300, 400);
        scroll.ScrollToAsync(0, 80, animated: false);
        tree = SkUiSemanticsTree.Build(root);
        node = tree.Flatten().Single(n => n.Label == "Inner");
        Assert.Equal(new Rect(15, 5, 100, 20), node.Bounds);

        // Scrolled past it: no longer an element.
        scroll.ScrollToAsync(0, 200, animated: false);
        Assert.DoesNotContain(SkUiSemanticsTree.Build(root).Flatten(), n => n.Label == "Inner");
    }

    [Fact]
    public void ScrollViewIsAContainerWithPageActions()
    {
        var content = new SkUiVerticalStackLayout();
        for (var index = 0; index < 20; index++)
            content.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 40 });
        var scroll = new SkUiScrollView { Content = content, HeightRequest = 200 };
        var root = Stack(scroll);
        var tree = Tree(root);

        var scroller = Assert.Single(tree.Root.Children);
        Assert.Equal(SkUiSemanticsRole.ScrollView, scroller.Role);
        Assert.Equal(SkUiSemanticsActions.ScrollForward, scroller.Actions);
        Assert.Equal(5, scroller.Children.Count); // only the visible rows

        using var surface = new SkUiTestSurface(root, 300, 400);
        surface.Frame();
        var owner = new SkUiSemanticsOwner(root);
        Assert.True(owner.Perform(scroller.Id, SkUiSemanticsActions.ScrollForward));
        surface.Frame(0);
        surface.Frame(1000);
        Assert.Equal(160, scroll.ScrollY, 0.5); // a page: 80 % of the viewport
        Assert.Equal(SkUiSemanticsActions.ScrollForward | SkUiSemanticsActions.ScrollBackward, owner.Tree.Find(scroller.Id)!.Actions);
    }

    public static TheoryData<string> Groups => new("Segmented", "CoreSegmented", "Tabs", "CoreTabs", "Calendar", "CoreCalendar");

    private static SkUiView Group(string name) => name switch
    {
        "Segmented" => new SkUiSegmentedControl().SetSegments("Day", "Week", "Month").SetSelectedIndex(1),
        "CoreSegmented" => new SkUiCoreHost().SetContent(new SkUiCoreSegmentedControl().SetSegments("Day", "Week", "Month").SetSelectedIndex(1)),
        "Tabs" => new SkUiTabView { HeightRequest = 120 }.AddTab(new SkUiTabItem("Posts", new SkUiBox())).AddTab(new SkUiTabItem("Media", new SkUiBox())),
        "CoreTabs" => new SkUiCoreHost { HeightRequest = 120 }.SetContent(new SkUiCoreTabView()
            .AddTab(new SkUiCoreTabItem("Posts", new SkUiCoreBox())).AddTab(new SkUiCoreTabItem("Media", new SkUiCoreBox()))),
        "Calendar" => new SkUiCalendar(),
        "CoreCalendar" => new SkUiCoreHost().SetContent(new SkUiCoreCalendar()),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Theory]
    [MemberData(nameof(Groups))]
    public void AReaderGoingPastAGroupsPartsScrollsThePageNotTheGroup(string name)
    {
        // TalkBack scrolls the nearest element around the one it is on that offers to scroll. The group's steps are no scrolling:
        // offering them kept the reader at a segmented control at the page's lower edge (Galaxy S9).
        using var _ = SkUiTestHelpers.UseBundledFont();
        var page = new SkUiScrollView { Content = Stack(Group(name), new SkUiBox { HeightRequest = 2000 }) };
        using var surface = new SkUiTestSurface(page, 300, 400);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(page);
        var parts = owner.Tree.Flatten().Where(static node => node.PartIndex >= 0).ToList();
        Assert.NotEmpty(parts);

        Assert.All(parts, static part =>
        {
            var around = part;
            while (around is not null && around.ScrollAction(forward: true) == SkUiSemanticsActions.None)
                around = around.Parent;
            Assert.Equal(SkUiSemanticsRole.ScrollView, around?.Role);
        });
        var group = parts[0].Parent!;
        Assert.Equal(SkUiSemanticsActions.Increment, group.Actions & SkUiSemanticsActions.Increment); // VoiceOver still steps it
        Assert.Equal(SkUiSemanticsActions.None, group.ScrollAction(forward: true) | group.ScrollAction(forward: false));
    }

    [Fact]
    public void AndroidsScrollActionsStepARangeAndPageAScroller()
    {
        var slider = new SkUiSlider { Maximum = 100, Value = 50 };
        var page = new SkUiScrollView { Content = Stack(slider, new SkUiBox { HeightRequest = 2000 }) };
        using var surface = new SkUiTestSurface(page, 300, 400);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(page);
        var scroller = Assert.Single(owner.Tree.Root.Children);
        var range = Assert.Single(scroller.Children);

        Assert.Equal(SkUiSemanticsActions.ScrollForward, scroller.ScrollAction(forward: true));
        Assert.Equal(SkUiSemanticsActions.None, scroller.ScrollAction(forward: false)); // at the top
        Assert.True(owner.Perform(range.Id, range.ScrollAction(forward: true)));
        Assert.Equal(55, slider.Value, 0.001);
        Assert.True(owner.Perform(range.Id, range.ScrollAction(forward: false)));
        Assert.Equal(50, slider.Value, 0.001);

        slider.IsEnabled = false;
        Assert.Equal(SkUiSemanticsActions.None, new SkUiSemanticsOwner(page).Tree.Find(range.Id)!.ScrollAction(forward: true));
    }

    [Fact]
    public void AStepsNewValueIsInTheTreeAtOnce()
    {
        // VoiceOver reads the value as the step returns: no frame was drawn since.
        using var _ = SkUiTestHelpers.UseBundledFont();
        var slider = new SkUiSlider { Maximum = 100, Value = 50 };
        var coreSlider = new SkUiCoreSlider().SetMaximum(100).SetValue(50);
        var rating = new SkUiRating { Value = 2 };
        var coreRating = new SkUiCoreRating().SetValue(2);
        var range = new SkUiRangeSlider { Maximum = 100, RangeEnd = 80, RangeStart = 20 };
        var coreRange = new SkUiCoreRangeSlider().SetMaximum(100).SetRangeEnd(80).SetRangeStart(20);
        var wheels = new SkUiPickerWheels { FontFamily = SkUiTestHelpers.BundledFontFamily }
            .AddColumn(new SkUiPickerColumn { ItemsSource = new[] { "Red", "Green", "Blue" }, SelectedIndex = 0 })
            .AddColumn(new SkUiPickerColumn { ItemsSource = new[] { "S", "M", "L" }, SelectedIndex = 0 });
        var root = Stack(slider, new SkUiCoreHost().SetContent(coreSlider), rating, new SkUiCoreHost().SetContent(coreRating), range,
            new SkUiCoreHost().SetContent(coreRange), wheels);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame();
        var owner = new SkUiSemanticsOwner(root);
        var steps = owner.Tree.Flatten().Where(static node => (node.Actions & SkUiSemanticsActions.Increment) != 0).Select(static node => node.Id).ToList();
        Assert.Equal(10, steps.Count); // the range sliders have two each, and there are two wheels

        foreach (var id in steps)
        {
            var before = owner.Tree.Find(id)!;
            Assert.True(owner.Perform(id, SkUiSemanticsActions.Increment));
            var up = owner.Tree.Find(id)!;
            if (before.Range is { } old)
                Assert.True(up.Range!.Value.Value > old.Value);
            Assert.NotEqual(before.DisplayValue, up.DisplayValue);
            Assert.True(owner.Perform(id, SkUiSemanticsActions.Decrement));
            Assert.Equal(before.DisplayValue, owner.Tree.Find(id)!.DisplayValue);
        }
    }

    [Fact]
    public void ActivateRunsTheTapOfEachControl()
    {
        var clicks = 0;
        var button = new SkUiButton { Text = "Go" };
        button.Clicked += (_, _) => clicks++;
        var check = new SkUiCheckBox();
        var radio = new SkUiRadioButton { Content = "A" };
        var slider = new SkUiSlider { Maximum = 100, Value = 50 };
        var coreToggled = 0;
        var coreSwitch = new SkUiCoreSwitch();
        coreSwitch.CheckedChanged += (_, _) => coreToggled++;
        var root = Stack(button, check, radio, slider, new SkUiCoreHost().SetContent(coreSwitch));
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root);
        int Id(object node) => owner.Tree.Find((ISkUiAccessibleNode)node)!.Id;

        Assert.True(owner.Perform(Id(button), SkUiSemanticsActions.Activate));
        Assert.True(owner.Perform(Id(check), SkUiSemanticsActions.Activate));
        Assert.True(owner.Perform(Id(radio), SkUiSemanticsActions.Activate));
        Assert.True(owner.Perform(Id(slider), SkUiSemanticsActions.Increment));
        Assert.True(owner.Perform(Id(coreSwitch), SkUiSemanticsActions.Activate));
        Assert.True(owner.SetValue(Id(slider), 20));

        Assert.Equal(1, clicks);
        Assert.True(check.IsChecked);
        Assert.True(radio.IsChecked);
        Assert.Equal(20, slider.Value);
        Assert.Equal(1, coreToggled);
        // Actions a node does not have, or a disabled node's, do nothing.
        Assert.False(owner.Perform(Id(button), SkUiSemanticsActions.Increment));
        button.IsEnabled = false;
        Assert.False(owner.Perform(Id(button), SkUiSemanticsActions.Activate));
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void DisabledCommandReadsAsDisabledButton()
    {
        var button = new SkUiButton { Text = "Send", Command = new Command(() => { }, () => false) };
        var core = new SkUiCoreButton { Text = "Core" }.SetCommand(new Command(() => { }, () => false));
        var tree = Tree(Stack(button, new SkUiCoreHost().SetContent(core)));

        Assert.All(tree.Flatten(), node =>
        {
            Assert.Equal(SkUiSemanticsRole.Button, node.Role);
            Assert.False(node.IsEnabled);
            Assert.Equal(SkUiSemanticsActions.None, node.EnabledActions);
        });
    }

    [Fact]
    public void DisabledAncestorsDisableTheirSubtree()
    {
        var check = new SkUiCoreCheckBox();
        var host = new SkUiCoreHost().SetContent(check);
        var button = new SkUiButton { Text = "Inner" };
        var group = Stack(button);
        var root = Stack(host, group);
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root);
        host.IsEnabled = false;
        group.IsEnabled = false;

        Assert.All(owner.Tree.Flatten(), node => Assert.False(node.IsEnabled));
        Assert.False(owner.Perform(owner.Tree.Find(check)!.Id, SkUiSemanticsActions.Activate));
        Assert.False(check.IsChecked);
    }

    [Fact]
    public void TwoAxisScrollerAdvertisesOnlyPagesItCanScroll()
    {
        var content = new SkUiBox { WidthRequest = 600, HeightRequest = 300 };
        var scroll = new SkUiScrollView { Content = content, Orientation = ScrollOrientation.Both, HeightRequest = 200, WidthRequest = 200, HorizontalOptions = LayoutOptions.Start };
        var root = Stack(scroll);
        SkUiTestHelpers.Arrange(root, 300, 400);
        scroll.ScrollToAsync(0, 100, animated: false); // at the vertical end, room left horizontally

        var node = Assert.Single(SkUiSemanticsTree.Build(root).Root.Children);
        Assert.Equal(SkUiSemanticsActions.ScrollBackward, node.Actions);
    }

    [Fact]
    public void HostedNativeViewsAreLeftToThePlatform()
    {
        var tree = Tree(Stack(new SkUiMauiContentView { Content = new Entry(), HeightRequest = 40 }));

        var node = Assert.Single(tree.Root.Children);
        Assert.True(node.IsNative);
        Assert.Same(node, tree.HitTest(new Point(5, 5)));
    }

    /// <summary>Hosted views in a drawn scroller are its children, in reading order: the Android bridge gives their nodes that parent.</summary>
    [Fact]
    public void HostedNativeViewsAreElementsOfTheScrollerTheyAreIn()
    {
        var border = new SkUiMauiContentView { Content = new Border { Content = new Button { Text = "Native" } }, HeightRequest = 40 };
        var entry = new SkUiMauiContentView { Content = new Entry(), HeightRequest = 40 };
        var label = new SkUiLabel { Text = "Drawn", HeightRequest = 20 };
        var tree = Tree(new SkUiScrollView { Content = Stack(border, label, entry) });

        var scroller = Assert.Single(tree.Root.Children);
        Assert.Equal([border, label, entry], scroller.Children.Select(node => node.Source));
        Assert.Same(scroller, tree.Find(border)!.Parent);
        Assert.Same(scroller, tree.Find(entry)!.Parent);
    }

    [Fact]
    public void SlidersWithMaximumNotAboveMinimumAreFixedAtMinimum()
    {
        var slider = new SkUiSlider { Maximum = 1, Minimum = 5 };
        var core = new SkUiCoreSlider().SetMaximum(1).SetMinimum(5);
        var root = Stack(slider, new SkUiCoreHost().SetContent(core));
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root);

        foreach (var node in new ISkUiAccessibleNode[] { slider, core })
        {
            var element = owner.Tree.Find(node)!;
            Assert.Equal(new SkUiSemanticsRange(5, 5, 5), element.Range);
            Assert.Equal(SkUiSemanticsActions.None, element.Actions & (SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement));
            Assert.False(owner.SetValue(element.Id, 3)); // no Math.Clamp with an inverted range
            Assert.False(owner.Perform(element.Id, SkUiSemanticsActions.Increment));
        }
    }

    [Fact]
    public void HitTestFindsTheFrontmostInnermostElement()
    {
        var button = new SkUiButton { Text = "Inner", HeightRequest = 40 };
        var card = new SkUiBorder { Content = Stack(new SkUiLabel { Text = "Card", HeightRequest = 40 }, button) };
        card.Tapped += (_, _) => { };
        var tree = Tree(Stack(card));

        Assert.Equal("Inner", tree.HitTest(new Point(10, 60))?.Label);
        Assert.Equal("Card", tree.HitTest(new Point(10, 10))?.Label);
        Assert.Null(tree.HitTest(new Point(10, 300)));
    }

    [Fact]
    public void HitTestFindsElementsOverflowingAnUnclippedParent()
    {
        // Translated past the group's right edge; the group does not clip.
        var button = new SkUiButton { Text = "Overflow", HeightRequest = 40, TranslationX = 60 };
        var group = new SkUiContentView { Content = button, WidthRequest = 50, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start };
        group.Tapped += (_, _) => { };
        var tree = Tree(Stack(group, new SkUiLabel { Text = "Below", HeightRequest = 40 }));

        Assert.NotEqual("Overflow", tree.HitTest(new Point(10, 10))?.Label); // moved away from its layout slot
        Assert.Equal("Overflow", tree.HitTest(new Point(75, 10))?.Label); // right of the group, on its unclipped button
        Assert.Equal("Below", tree.HitTest(new Point(10, 50))?.Label);
        Assert.Null(tree.HitTest(new Point(150, 10)));
    }

    [Fact]
    public void IdsStayAcrossRebuildsAndChangesAreReported()
    {
        var label = new SkUiLabel { Text = "One", WidthRequest = 80, HeightRequest = 20 };
        var root = Stack(label, new SkUiButton { Text = "Two" });
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root);
        var first = owner.Tree;
        var reports = new List<(bool Structure, IReadOnlyList<int> Ids)>();
        owner.Changed += (structure, ids) => reports.Add((structure, ids));

        label.Text = "Uno";
        owner.Invalidate();
        owner.Flush();
        Assert.Equal(first.Find(label)!.Id, owner.Tree.Find(label)!.Id);
        var report = Assert.Single(reports);
        Assert.False(report.Structure);
        Assert.Equal([first.Find(label)!.Id], report.Ids);

        root.Children.Add(new SkUiLabel { Text = "Three", WidthRequest = 80, HeightRequest = 20 });
        SkUiTestHelpers.Arrange(root, 300, 400);
        owner.Invalidate();
        owner.Flush();
        Assert.True(reports[^1].Structure);
    }

    [Fact]
    public void SemanticPropertyChangesInvalidateTheSurface()
    {
        var button = new SkUiButton { Text = "Old" };
        var root = Stack(button);
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root);
        _ = owner.Tree;

        SemanticProperties.SetDescription(button, "New");
        Assert.Equal("New", owner.Tree.Find(button)!.Label);
    }

    [Fact]
    public void SetSemanticFocusReachesTheBridge()
    {
        var button = new SkUiButton { Text = "Target" };
        var root = Stack(button);
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root);
        int? requested = null;
        root.SemanticFocusRequested = id => requested = id;

        button.SetSemanticFocus();

        Assert.Equal(owner.Tree.Find(button)!.Id, requested);
    }

    [Fact]
    public void TagIsKeptAndIgnored()
    {
        var model = new object();
        var view = new SkUiButton { Tag = model };
        var node = new SkUiCoreLabel().SetTag(model);

        Assert.Same(model, view.Tag);
        Assert.Same(model, node.Tag);
        Assert.Same(view, view.SetTag(null));
        Assert.Null(view.Tag);
    }

    // Issue #103: a tree built while a fade-in ran (from the start values: left out) is rebuilt once it ends, though the
    // acknowledged end commits no frame.
    [Fact]
    public async Task TreeFollowsTheEndOfARenderThreadAnimation()
    {
        var label = new SkUiLabel { Text = "Shown", WidthRequest = 80, HeightRequest = 20, Opacity = 0 };
        await AssertShownAfterFadeIn(new SkUiContentView { Content = label }, () => label.AnimateAsync(SkUiAnimatableProperty.Opacity, 1, 100));
    }

    [Fact]
    public async Task CoreTreeFollowsTheEndOfARenderThreadAnimation()
    {
        var label = new SkUiCoreLabel().SetText("Shown").SetWidth(80).SetHeight(20).SetOpacity(0);
        await AssertShownAfterFadeIn(new SkUiCoreHost().SetContent(label), () => label.AnimateAsync(SkUiAnimatableProperty.Opacity, 1, 100));
    }

    private static async Task AssertShownAfterFadeIn(SkUiView root, Func<Task<bool>> fadeIn)
    {
        var owner = new SkUiSemanticsOwner(root);
        using var surface = new SkUiTestSurface(root, 100, 40);
        surface.Frame(0);
        Assert.Empty(owner.Tree.Flatten());

        var fade = fadeIn();
        surface.Frame(1000);
        Assert.Empty(owner.Tree.Flatten()); // built mid-animation from the UI values
        surface.Frame(1200);
        Assert.True(await fade.WaitAsync(TimeSpan.FromSeconds(5)));
        surface.Frame(1300);

        Assert.Equal("Text:Shown", Describe(owner.Tree));
    }
}
