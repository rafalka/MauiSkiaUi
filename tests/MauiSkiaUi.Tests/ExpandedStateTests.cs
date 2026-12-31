using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The expanded / collapsed state of expanders and group headers as platforms are told it (1.23), on both layers.</summary>
[Collection(RuntimeXamlCollection.Name)]
public class ExpandedStateTests
{
    private sealed class Section(string name, IEnumerable<string> items) : List<string>(items)
    {
        public string Name { get; } = name;
    }

    /// <summary>An app's own control that expands and has a value besides.</summary>
    private sealed class Disclosure : SkUiBox
    {
        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.Role = SkUiSemanticsRole.Button;
            info.Text = "Filters";
            info.Value = "3 set";
            info.IsExpanded = false;
        }
    }

    private static SkUiSemanticsOwner Owner(ISkUiView content)
    {
        var root = new SkUiContentView { Content = new SkUiVerticalStackLayout { Children = { content } } };
        SkUiTestHelpers.Arrange(root, 200, 300);
        return new SkUiSemanticsOwner(root);
    }

    private static void ExpandsAndCollapses(SkUiSemanticsOwner owner, ISkUiAccessibleNode header, Func<bool> isExpanded)
    {
        var element = owner.Tree.Find(header)!;
        Assert.Equal((false, "Collapsed", null), (element.IsExpanded, element.ExpansionText, element.Value));
        Assert.Equal("Details, Collapsed", element.SpokenText);

        Assert.False(owner.SetExpanded(element.Id, false)); // so already
        Assert.True(owner.SetExpanded(element.Id, true));
        Assert.True(isExpanded());
        // The new state is there at once: TalkBack reads it as the action returns.
        Assert.Equal((true, "Expanded"), (owner.Tree.Find(header)!.IsExpanded, owner.Tree.Find(header)!.ExpansionText));
        Assert.False(owner.SetExpanded(element.Id, true));
        Assert.True(owner.SetExpanded(element.Id, false));
        Assert.False(isExpanded());
    }

    [Fact]
    public void AnExpandersHeaderExpandsAndCollapses()
    {
        var expander = new SkUiExpander { Header = new SkUiLabel { Text = "Details", WidthRequest = 80, HeightRequest = 20 }, Content = new SkUiBox { HeightRequest = 30 } };
        var owner = Owner(expander);
        ExpandsAndCollapses(owner, expander.HeaderHost, () => expander.IsExpanded);

        expander.IsEnabled = false;
        owner.Invalidate();
        var element = owner.Tree.Find(expander.HeaderHost)!;
        Assert.Equal("Collapsed", element.ExpansionText); // still said
        Assert.False(owner.SetExpanded(element.Id, true));
        Assert.False(expander.IsExpanded);
    }

    [Fact]
    public void ACoreExpandersHeaderExpandsAndCollapses()
    {
        var label = new SkUiCoreLabel().SetText("Details");
        label.SetWidth(80).SetHeight(20);
        var content = new SkUiCoreBox();
        content.SetHeight(30);
        var expander = new SkUiCoreExpander { Header = label, Content = content };
        ExpandsAndCollapses(Owner(new SkUiCoreHost().SetContent(expander)), expander.HeaderHost, () => expander.IsExpanded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACollapsibleGroupHeaderExpandsAndCollapses(bool collapsible)
    {
        var list = new SkUiCollectionView
        {
            IsGrouped = true,
            AllowGroupExpandCollapse = collapsible,
            ItemsSource = new[] { new Section("Fruit", ["Apple", "Pear"]) },
            HeightRequest = 200,
            GroupHeaderTemplate = new DataTemplate(static () => new SkUiBox { HeightRequest = 20 }),
            ItemTemplate = new DataTemplate(static () => new SkUiBox { HeightRequest = 20 })
        };
        var owner = Owner(list);
        var header = owner.Tree.Flatten().SingleOrDefault(static node => node.IsExpanded is not null);
        if (!collapsible)
        {
            Assert.Null(header);
            return;
        }
        Assert.Equal((true, "Expanded", null), (header!.IsExpanded, header.ExpansionText, header.Value));
        Assert.True(owner.SetExpanded(header.Id, false));
        Assert.False(owner.Tree.Find(header.Id)!.IsExpanded);
    }

    /// <summary>What TalkBack is told while it is on the header (an old one in these words, from Android 16 as an event): each new state once, and nothing that it read as it came.</summary>
    [Fact]
    public void ANewStateIsReadOnceWhileTheReaderIsOnTheHeader()
    {
        var expander = new SkUiExpander { Header = new SkUiLabel { Text = "Details", WidthRequest = 80, HeightRequest = 20 }, Content = new SkUiBox { HeightRequest = 30 } };
        var other = new SkUiExpander { Header = new SkUiLabel { Text = "More", WidthRequest = 80, HeightRequest = 20 }, Content = new SkUiBox { HeightRequest = 30 } };
        var owner = Owner(new SkUiVerticalStackLayout { Children = { expander, other } });
        var (id, otherId) = (owner.Tree.Find(expander.HeaderHost)!.Id, owner.Tree.Find(other.HeaderHost)!.Id);

        Assert.Null(owner.TakeNewExpansion(id)); // nothing read yet
        owner.RememberValue(id);
        Assert.Null(owner.TakeNewExpansion(id));
        Assert.True(owner.Perform(id, SkUiSemanticsActions.Activate));
        Assert.Equal("Expanded", owner.TakeNewExpansion(id));
        Assert.Null(owner.TakeNewExpansion(id));
        expander.IsExpanded = false;
        owner.Invalidate();
        Assert.Equal("Collapsed", owner.TakeNewExpansion(id));

        other.IsExpanded = true;
        owner.Invalidate();
        Assert.Null(owner.TakeNewExpansion(id));
        owner.RememberValue(otherId);
        Assert.Null(owner.TakeNewExpansion(otherId)); // read as the reader came to it
    }

    [Fact]
    public void AnAppsOwnControlHasTheStateAfterItsValueAndAPickerNone()
    {
        var disclosure = new Disclosure { WidthRequest = 60, HeightRequest = 30 };
        var picker = new SkUiPicker { ItemsSource = new[] { "a", "b" }, SelectedIndex = 1, WidthRequest = 100, HeightRequest = 40 };
        var tree = Owner(new SkUiVerticalStackLayout { Children = { disclosure, picker } }).Tree;
        Assert.Equal(("3 set", "3 set, Collapsed"), (tree.Find(disclosure)!.DisplayValue, tree.Find(disclosure)!.ValueWithExpansion));
        var combo = tree.Find(picker)!;
        Assert.Equal((false, null, combo.Value), (combo.IsExpanded, combo.ExpansionText, combo.ValueWithExpansion));
    }
}
