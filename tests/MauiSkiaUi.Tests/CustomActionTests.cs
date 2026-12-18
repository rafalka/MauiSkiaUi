using System.Collections.ObjectModel;
using System.Windows.Input;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Named screen reader actions (1.22 C1): the app's on both layers, a control's own, and a list item's.</summary>
[Collection(RuntimeXamlCollection.Name)]
public class CustomActionTests
{
    private const string Archive = "Archive";
    private const string Share = "Share";
    private const string Delete = "Delete";
    private const string Row = "row";

    /// <summary>A command that outlives what uses it.</summary>
    private sealed class TestCommand(Action<object?> run) : ICommand
    {
        private bool _enabled = true;

        public bool IsEnabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool CanExecute(object? parameter) => _enabled;

        public void Execute(object? parameter) => run(parameter);

        public event EventHandler? CanExecuteChanged;
    }

    private sealed record Item(string Name);

    private sealed class Model
    {
        public List<object?> Archived { get; } = [];
        public string ArchiveText { get; } = "Archive it";
        public ICommand ArchiveCommand { get; }
        public Model() => ArchiveCommand = new TestCommand(Archived.Add);
    }

    /// <summary>Drawn views of a fixed size: without a font (Linux CI) text measures empty.</summary>
    private static SkUiLabel Label(string text) => new() { Text = text, WidthRequest = 80, HeightRequest = 20 };

    private static SkUiSemanticsOwner Owner(SkUiView root)
    {
        SkUiTestHelpers.Arrange(root, 300, 400);
        return new SkUiSemanticsOwner(root);
    }

    private static SkUiSemanticsNode Single(SkUiSemanticsOwner owner) => owner.Tree.Flatten().Single(node => node.CustomActions is not null);

    private static string[] Offered(SkUiSemanticsOwner owner) =>
        owner.Tree.Flatten().SingleOrDefault(node => node.EnabledCustomActions is not null)?.CustomActions ?? [];

    private static bool Perform(SkUiSemanticsOwner owner, string action) =>
        Single(owner) is var node && owner.PerformCustom(node.Id, new SkUiCustomActionKey(action, 0, 1));

    /// <summary>Chooses from a menu that shows <paramref name="shown"/>, as it was read then.</summary>
    private static bool PerformShown(SkUiSemanticsOwner owner, SkUiSemanticsNode shown, int index) =>
        owner.PerformCustom(shown.Id, SkUiCustomActionKey.Of(shown.CustomActions, index));

    /// <summary>The semantics belong to the UI thread; commands and view models may report from any (pull request 228).</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ChangesFromABackgroundThreadWaitForTheUiThread(bool core, bool builtWithoutDispatcher)
    {
        // Built on a background thread there is no dispatcher yet: the first read of the tree, on the UI thread, finds it.
        using var early = builtWithoutDispatcher ? null : SkUiTestHelpers.UseUiThreadDispatcher();
        var command = new TestCommand(static _ => { });
        SkUiView root;
        Action rename, add;
        if (core)
        {
            var action = new SkUiCoreAccessibilityAction().SetText(Archive).SetCommand(command);
            var list = new ObservableCollection<SkUiCoreAccessibilityAction> { action };
            root = new SkUiCoreHost().SetContent(new SkUiCoreLabel().SetText("Order 42").SetWidth(80).SetHeight(20).SetAccessibilityActions(list));
            rename = () => action.SetText(Share);
            add = () => list.Add(new SkUiCoreAccessibilityAction().SetText(Delete));
        }
        else
        {
            var action = new SkUiAccessibilityAction().SetText(Archive).SetCommand(command);
            var list = new ObservableCollection<SkUiAccessibilityAction> { action };
            var label = Label("Order 42");
            SkUiAccessibility.SetCustomActions(label, list);
            root = label;
            rename = () => action.SetText(Share);
            add = () => list.Add(new SkUiAccessibilityAction().SetText(Delete));
        }
        using var late = builtWithoutDispatcher ? SkUiTestHelpers.UseUiThreadDispatcher() : null;
        var owner = Owner(root);
        Assert.Equal([Archive], Offered(owner));

        Check(() => command.IsEnabled = false, []);
        Check(() => command.IsEnabled = true, [Archive]);
        Check(rename, [Share]);
        Check(add, [Share, Delete]);

        void Check(Action change, string[] expected)
        {
            var before = owner.Tree;
            var thread = new Thread(() => change());
            thread.Start();
            thread.Join();
            Assert.Same(before, owner.Tree); // nothing touched it off the UI thread
            Assert.True(TestDispatcherProvider.HasDispatched);
            TestDispatcherProvider.RunDispatched();
            Assert.Equal(expected, Offered(owner));
        }
    }

    [Fact]
    public void APlainLayoutWithActionsIsOneElementReadWithItsTexts()
    {
        var log = new List<string>();
        var card = new SkUiVerticalStackLayout { Children = { Label("Order 42"), Label("Shipped") } };
        SkUiAccessibility.SetCustomActions(card, [new(Archive, () => log.Add(Archive)), new(Share, () => log.Add(Share))]);
        var owner = Owner(new SkUiVerticalStackLayout { Children = { card } });

        var element = Assert.Single(owner.Tree.Flatten());
        Assert.Equal("Order 42, Shipped", element.Label);
        Assert.Equal([Archive, Share], element.CustomActions!);
        Assert.Equal(SkUiSemanticsActions.None, element.Actions);
        Assert.True(Perform(owner, Share));
        Assert.Equal([Share], log);
        Assert.False(Perform(owner, "Unknown"));
    }

    [Fact]
    public void ACoreNodeOffersItsActions()
    {
        var log = new List<string>();
        var card = new SkUiCoreBorder().SetContent(new SkUiCoreLabel().SetText("Order 42").SetWidth(80).SetHeight(20));
        card.SetAccessibilityActions([new(Archive, () => log.Add(Archive)), new(Share, () => log.Add(Share))]);
        var owner = Owner(new SkUiCoreHost().SetContent(card));

        var element = Assert.Single(owner.Tree.Flatten());
        Assert.Equal("Order 42", element.Label);
        Assert.True(Perform(owner, Share));
        Assert.Equal([Share], log);

        card.SetAccessibilityActions(null);
        Assert.Empty(Offered(owner));
        Assert.Null(card.AccessibilityActions);
    }

    [Fact]
    public void AnImageAndAnEmptyLabelWithActionsAreElements()
    {
        var image = new SkUiImage { HeightRequest = 20, WidthRequest = 20 };
        SkUiAccessibility.SetCustomActions(image, [new(Share, () => { })]);
        var label = new SkUiLabel { HeightRequest = 20, WidthRequest = 20 };
        SkUiAccessibility.SetCustomActions(label, [new(Archive, () => { })]);
        var owner = Owner(new SkUiVerticalStackLayout { Children = { image, label } });
        Assert.Equal([SkUiSemanticsRole.Image, SkUiSemanticsRole.Text], owner.Tree.Flatten().Select(node => node.Role));
    }

    [Fact]
    public void XamlFillsTheListAndItsActionsBindToTheViewsContext()
    {
        var root = new SkUiContentView();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, """
            <sk:SkUiContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiBorder>
                <sk:SkUiAccessibility.CustomActions>
                  <sk:SkUiAccessibilityAction Text="{Binding ArchiveText}" Command="{Binding ArchiveCommand}" CommandParameter="{Binding .}" />
                  <sk:SkUiAccessibilityAction Text="Share" />
                </sk:SkUiAccessibility.CustomActions>
              </sk:SkUiBorder>
            </sk:SkUiContentView>
            """);
        var model = new Model();
        root.BindingContext = model;
        var owner = Owner(root);
        Assert.Equal([model.ArchiveText, Share], Offered(owner));
        Assert.True(Perform(owner, model.ArchiveText));
        Assert.Same(model, Assert.Single(model.Archived));

        // Another context (a recycled row).
        var other = new Model();
        root.BindingContext = other;
        Assert.True(Perform(owner, other.ArchiveText));
        Assert.Same(other, Assert.Single(other.Archived));
        Assert.Single(model.Archived);
    }

    [Fact]
    public void AStylesSharedListRunsForTheViewActedOn()
    {
        var root = new SkUiVerticalStackLayout();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, """
            <sk:SkUiVerticalStackLayout xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiVerticalStackLayout.Resources>
                <Style TargetType="sk:SkUiBorder">
                  <Setter Property="sk:SkUiAccessibility.CustomActions">
                    <Setter.Value>
                      <sk:SkUiAccessibilityActions>
                        <sk:SkUiAccessibilityAction Text="Archive" CommandParameter="{Binding .}" />
                      </sk:SkUiAccessibilityActions>
                    </Setter.Value>
                  </Setter>
                </Style>
              </sk:SkUiVerticalStackLayout.Resources>
              <sk:SkUiBorder HeightRequest="20" />
              <sk:SkUiBorder HeightRequest="20" />
            </sk:SkUiVerticalStackLayout>
            """);
        var rows = root.Children.Cast<SkUiBorder>().ToArray();
        rows[0].BindingContext = "First";
        rows[1].BindingContext = "Second"; // the last to give the shared action its context
        var actions = SkUiAccessibility.GetCustomActions(rows[0])!;
        Assert.Same(actions, SkUiAccessibility.GetCustomActions(rows[1]));
        var archived = new List<object?>();
        var elements = new List<object>();
        actions[0].Command = new TestCommand(archived.Add);
        actions[0].Invoked += (_, args) => elements.Add(args.Element);

        var owner = Owner(root);
        var nodes = owner.Tree.Flatten().Where(node => node.CustomActions is not null).ToArray();
        Assert.Equal(2, nodes.Length);
        Assert.True(owner.PerformCustom(nodes[0].Id, SkUiCustomActionKey.Of(nodes[0].CustomActions, 0)));
        Assert.True(owner.PerformCustom(nodes[1].Id, SkUiCustomActionKey.Of(nodes[1].CustomActions, 0)));
        Assert.Equal(["First", "Second"], archived);
        Assert.Equal(rows, elements);
    }

    [Fact]
    public void ChangesOfTheListAndItsActionsAreFollowed()
    {
        var card = new SkUiBorder { HeightRequest = 20 };
        var action = new SkUiAccessibilityAction();
        FollowsChanges(new SkUiVerticalStackLayout { Children = { card } }, SkUiAccessibility.GetCustomActions(card)!, action,
            text => action.Text = text, command => action.Command = command, new SkUiAccessibilityAction { Text = Share });
    }

    [Fact]
    public void ChangesOfACoreNodesListAndItsActionsAreFollowed()
    {
        var node = new SkUiCoreBorder();
        var list = new ObservableCollection<SkUiCoreAccessibilityAction>();
        node.SetAccessibilityActions(list).SetHeight(20);
        var action = new SkUiCoreAccessibilityAction();
        FollowsChanges(new SkUiCoreHost().SetContent(node), list, action,
            text => action.Text = text, command => action.Command = command, new SkUiCoreAccessibilityAction().SetText(Share));
    }

    private static void FollowsChanges<TAction>(SkUiView root, IList<TAction> list, TAction archive, Action<string> setText,
        Action<System.Windows.Input.ICommand?> setCommand, TAction share)
    {
        var command = new TestCommand(_ => { });
        setText(Archive);
        setCommand(command);
        var owner = Owner(root);
        Assert.Empty(Offered(owner));
        list.Add(archive);
        Assert.Equal([Archive], Offered(owner));
        setText("Put away");
        Assert.Equal(["Put away"], Offered(owner));
        setText(" ");
        Assert.Empty(Offered(owner));
        setText(Archive);
        command.IsEnabled = false;
        Assert.Empty(Offered(owner));
        setCommand(null);
        Assert.Equal([Archive], Offered(owner));
        setCommand(command);
        Assert.Empty(Offered(owner));
        command.IsEnabled = true;
        list.Insert(0, share);
        Assert.Equal([Share, Archive], Offered(owner));
        list.Remove(archive);
        Assert.Equal([Share], Offered(owner));
        list.Clear();
        Assert.Empty(Offered(owner));
    }

    [Fact]
    public void ACoreActionRunsItsCommandWithItsParameterThenInvoked()
    {
        var log = new List<object?>();
        var node = new SkUiCoreBorder();
        var action = new SkUiCoreAccessibilityAction(Archive, () => log.Add("invoked")).SetCommand(new TestCommand(log.Add)).SetCommandParameter(7);
        action.Invoked += (_, args) => log.Add(args.Element);
        node.SetAccessibilityActions([action]).SetHeight(20);
        Assert.True(Perform(Owner(new SkUiCoreHost().SetContent(node)), Archive));
        Assert.Equal([7, "invoked", node], log);
    }

    [Fact]
    public void AnActionThatCannotRunAnyMoreDoesNothing()
    {
        // A command that does not report that it changed: the action is still offered.
        var enabled = true;
        var runs = 0;
        var card = new SkUiBorder { HeightRequest = 20 };
        var invoked = 0;
        var action = new SkUiAccessibilityAction { Text = Archive, Command = new Command(() => runs++, () => enabled) };
        action.Invoked += (_, _) => invoked++;
        SkUiAccessibility.SetCustomActions(card, [action]);
        var owner = Owner(new SkUiVerticalStackLayout { Children = { card } });
        Assert.Equal([Archive], Offered(owner));
        enabled = false;
        Assert.False(Perform(owner, Archive));
        Assert.Equal((0, 0), (runs, invoked));

        enabled = true;
        action.Text = Share; // read again
        Assert.True(Perform(owner, Share));
        Assert.Equal((1, 1), (runs, invoked));

        // A disabled view is read without its actions.
        card.IsEnabled = false;
        owner.Invalidate(); // as the redrawn frame does
        Assert.Empty(Offered(owner));
        Assert.False(((ISkUiAccessibleNode)card).PerformSemanticsCustomAction(0));
        Assert.Equal(1, runs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnActionChosenFromAListThatChangedSinceRunsItselfOrNothing(bool core)
    {
        var log = new List<string>();
        const string delete = "Delete";
        TestCommand archive = new(_ => log.Add(Archive)), remove = new(_ => log.Add(delete));
        SkUiView root;
        if (core)
        {
            var node = new SkUiCoreBorder();
            node.SetAccessibilityActions([new() { Text = Archive, Command = archive }, new() { Text = delete, Command = remove }]).SetHeight(20);
            root = new SkUiCoreHost().SetContent(node);
        }
        else
        {
            var card = new SkUiBorder { HeightRequest = 20 };
            SkUiAccessibility.SetCustomActions(card, [new() { Text = Archive, Command = archive }, new() { Text = delete, Command = remove }]);
            root = new SkUiVerticalStackLayout { Children = { card } };
        }
        var owner = Owner(root);
        var shown = Single(owner); // the menu is open
        Assert.Equal([Archive, delete], shown.CustomActions!);
        archive.IsEnabled = false;
        Assert.False(PerformShown(owner, shown, 0));
        Assert.Empty(log);
        Assert.True(PerformShown(owner, shown, 1));
        Assert.Equal([delete], log);
    }

    [Fact]
    public void AReadForAKeyDoesNotShiftTheActions()
    {
        var log = new List<string>();
        var canArchive = true;
        var slider = new SkUiSlider { HeightRequest = 30 };
        SkUiAccessibility.SetCustomActions(slider,
        [
            new() { Text = Archive, Command = new Command(() => log.Add(Archive), () => canArchive) },
            new() { Text = Share, Command = new Command(() => log.Add(Share)) }
        ]);
        var root = new SkUiVerticalStackLayout { Children = { slider } };
        var owner = Owner(root);
        slider.Focus();
        var shown = Single(owner);
        canArchive = false; // not reported, so the tree still has both
        root.FocusManager.KeyDown(SkUiKey.Left); // at the minimum: reads the slider's semantics, changes nothing
        Assert.Same(shown, Single(owner));
        Assert.False(PerformShown(owner, shown, 0));
        Assert.True(PerformShown(owner, shown, 1));
        Assert.Equal([Share], log);
    }

    [Fact]
    public void ActionsReadTheSameAreToldApartWhileTheirNumberStays()
    {
        string[] shown = ["Call", Share, "Call"];
        var second = SkUiCustomActionKey.Of(shown, 2);
        Assert.Equal(2, second.IndexIn(shown));
        Assert.Equal(1, second.IndexIn(["Call", "Call", Share]));
        Assert.Equal(-1, second.IndexIn(["Call", Share]));
        Assert.Equal(0, SkUiCustomActionKey.Of(shown, 1).IndexIn([Share]));
    }

    [Fact]
    public void AnActionsNumberNeverComesToMeanAnother()
    {
        var ids = new SkUiCustomActionIds();
        string[] first = [Archive, Share];
        var archive = ids.IdOf(SkUiCustomActionKey.Of(first, 0));
        var share = ids.IdOf(SkUiCustomActionKey.Of(first, 1));
        Assert.Equal(share, ids.IdOf(SkUiCustomActionKey.Of([Share], 0))); // Archive is gone: Share keeps its number
        Assert.Equal(Archive, ids.KeyOf(archive)?.Label);
        for (var index = 0; index < SkUiCustomActionIds.Capacity; index++)
            ids.IdOf(new SkUiCustomActionKey($"Delete message {index}", 0, 1));
        Assert.Null(ids.KeyOf(archive)); // forgotten, not reused
        Assert.NotEqual(archive, ids.IdOf(SkUiCustomActionKey.Of(first, 0)));
        Assert.Null(ids.KeyOf(-1));
    }

    [Fact]
    public void TheControlsOwnActionsComeFirst()
    {
        var log = new List<string>();
        SkUiAccessibilityAction[] share = [new(Share, () => log.Add(Share))];
        var remove = SkUiStrings.Current.RemoveText;

        var chip = new SkUiChip { Text = "Tag", ShowsRemoveButton = true, HeightRequest = 30, WidthRequest = 90 };
        chip.Removed += (_, _) => log.Add(remove);
        SkUiAccessibility.SetCustomActions(chip, share);
        var core = new SkUiCoreChip { Text = "Tag", ShowsRemoveButton = true };
        core.Removed += (_, _) => log.Add(remove);
        core.SetAccessibilityActions([new(Share, () => log.Add(Share))]).SetHeight(30).SetWidth(90);
        var swipe = new SkUiSwipeView { Content = Label("Row"), RightItems = [new SwipeItem { Text = remove, Command = new Command(() => log.Add(remove)) }] };
        SkUiAccessibility.SetCustomActions(swipe, share);

        foreach (var control in new SkUiView[] { chip, new SkUiCoreHost().SetContent(core), swipe })
        {
            log.Clear();
            var owner = Owner(new SkUiVerticalStackLayout { Children = { control } });
            Assert.Equal([remove, Share], Offered(owner));
            Assert.True(Perform(owner, Share));
            Assert.True(Perform(owner, remove));
            Assert.Equal([Share, remove], log);
        }
    }

    /// <summary>A control of an app's own that derives from one with an action.</summary>
    private sealed class PinnableChip : SkUiChip
    {
        private int _pin = -1;
        public bool WasPinned { get; private set; }

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            _pin = info.AddCustomAction("Pin");
        }

        protected override bool OnSemanticsCustomAction(int index) =>
            index == _pin ? WasPinned = true : base.OnSemanticsCustomAction(index);
    }

    private sealed class PinNode : SkUiCoreNode
    {
        public bool WasPinned { get; private set; }

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            Assert.Equal(0, info.AddCustomAction("Pin"));
        }

        protected override bool OnSemanticsCustomAction(int index) => index == 0 && (WasPinned = true);
    }

    [Fact]
    public void ControlsOfTheAppsOwnOfferActions()
    {
        var removed = 0;
        var chip = new PinnableChip { Text = "Tag", ShowsRemoveButton = true, HeightRequest = 30, WidthRequest = 90 };
        chip.Removed += (_, _) => removed++;
        var owner = Owner(new SkUiVerticalStackLayout { Children = { chip } });
        Assert.Equal([SkUiStrings.Current.RemoveText, "Pin"], Offered(owner));
        Assert.True(Perform(owner, "Pin"));
        Assert.Equal((true, 0), (chip.WasPinned, removed));
        Assert.True(Perform(owner, SkUiStrings.Current.RemoveText));
        Assert.Equal(1, removed);

        var node = new PinNode();
        node.SetHeight(20).SetWidth(20);
        owner = Owner(new SkUiCoreHost().SetContent(node));
        Assert.True(Perform(owner, "Pin"));
        Assert.True(node.WasPinned);
        Assert.Throws<ArgumentNullException>(() => new SkUiSemanticsInfo().AddCustomAction(null!));
    }

    [Theory]
    [InlineData(SkUiSelectionMode.None)]
    [InlineData(SkUiSelectionMode.Single)]
    public void AListItemIsOneElementWithTheActionsOfItsRoot(SkUiSelectionMode mode)
    {
        var archived = new List<object?>();
        var command = new TestCommand(archived.Add);
        var list = new SkUiCollectionView
        {
            SelectionMode = mode,
            ItemsSource = new[] { new Item("One"), new Item("Two") },
            ItemTemplate = new DataTemplate(() =>
            {
                var label = Label("");
                label.SetBinding(SkUiLabel.TextProperty, nameof(Item.Name));
                var card = new SkUiBorder { Content = label, AutomationId = Row };
                var action = new SkUiAccessibilityAction { Text = Archive, Command = command };
                action.SetBinding(SkUiAccessibilityAction.CommandParameterProperty, ".");
                SkUiAccessibility.SetCustomActions(card, [action]);
                return card;
            })
        };
        var owner = Owner(list);
        var items = owner.Tree.Flatten().Where(node => node.Role != SkUiSemanticsRole.ScrollView).ToArray();
        Assert.Equal(["One", "Two"], items.Select(node => node.Label));
        Assert.All(items, node => Assert.Equal((Row, mode != SkUiSelectionMode.None),
            (node.AutomationId, (node.Actions & SkUiSemanticsActions.Activate) != 0)));
        Assert.All(items, node => Assert.Equal([Archive], node.CustomActions!));
        Assert.True(owner.PerformCustom(items[1].Id, SkUiCustomActionKey.Of(items[1].CustomActions, 0)));
        Assert.Equal([new Item("Two")], archived);
    }

    [Fact]
    public void ASelectableSwipeRowIsOneElementWithItsMovesAndItsItems()
    {
        var log = new List<string>();
        var list = new SkUiCollectionView
        {
            SelectionMode = SkUiSelectionMode.Single,
            CanReorderItems = true,
            ItemsSource = new System.Collections.ObjectModel.ObservableCollection<string> { "One", "Two" },
            ItemTemplate = new DataTemplate(() =>
            {
                var swipe = new SkUiSwipeView { Content = Label("Text") };
                swipe.SetBinding(SemanticProperties.DescriptionProperty, ".");
                SemanticProperties.SetHint(swipe, "Opens it");
                var delete = new SwipeItem { Text = Delete };
                delete.Invoked += (_, _) => log.Add(Delete);
                swipe.RightItems = [delete];
                SkUiAccessibility.SetCustomActions(swipe, [new(Share, () => log.Add((string)swipe.BindingContext))]);
                return swipe;
            })
        };
        var owner = Owner(list);
        var items = owner.Tree.Flatten().Where(node => node.Role != SkUiSemanticsRole.ScrollView).ToArray();
        Assert.Equal(["One", "Two"], items.Select(node => node.Label)); // the description stands for the text inside
        Assert.Equal("Opens it", items[0].Hint);
        Assert.Equal([SkUiStrings.Current.MoveDownText, Delete, Share], items[0].CustomActions!);
        Assert.True(owner.PerformCustom(items[0].Id, SkUiCustomActionKey.Of(items[0].CustomActions, 1)));
        Assert.True(owner.PerformCustom(items[0].Id, SkUiCustomActionKey.Of(items[0].CustomActions, 2)));
        Assert.Equal([Delete, "One"], log);
        Assert.True(owner.PerformCustom(items[0].Id, SkUiCustomActionKey.Of(items[0].CustomActions, 0))); // the container's own
        Assert.Equal(["Two", "One"], (IEnumerable<string>)list.ItemsSource);
    }

    [Fact]
    public void ATappableItemRootKeepsItsActionsOnItsOwnElement()
    {
        var list = new SkUiCollectionView
        {
            SelectionMode = SkUiSelectionMode.Single,
            ItemsSource = new[] { "One" },
            ItemTemplate = new DataTemplate(() =>
            {
                var button = new SkUiButton { Text = "Open", HeightRequest = 30 };
                SkUiAccessibility.SetCustomActions(button, [new(Share, () => { })]);
                return button;
            })
        };
        Assert.Equal(SkUiSemanticsRole.Button, Single(Owner(list)).Role);
    }

    [Fact]
    public void ViewsWithoutActionsMakeNone()
    {
        var label = Label("Text");
        Owner(new SkUiVerticalStackLayout { Children = { label } }).Tree.Flatten().ToArray();
        Assert.False(label.IsSet(SkUiAccessibility.CustomActionsProperty));
    }
}
