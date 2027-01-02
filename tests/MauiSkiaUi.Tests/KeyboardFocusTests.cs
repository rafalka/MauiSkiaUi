using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Keyboard focus of drawn surfaces (P10 in docs/archive/ImplementationPlan-1.0.md): MAUI's <c>Focus()</c> / <c>Unfocus()</c> /
/// <c>IsFocused</c> on drawn views, Core focus, tab order, activation and arrow keys, the focus ring. In the global
/// collection: whether the keyboard or a pointer was used last is process-wide.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class KeyboardFocusTests
{
    private static SkUiVerticalStackLayout Stack(params ISkUiView[] children)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var child in children)
            stack.Children.Add(child);
        SkUiTestHelpers.Arrange(stack, 300, 600);
        return stack;
    }

    private static List<string> Order(SkUiView root) =>
        root.FocusManager.GetTabOrder().Select(node => node switch
        {
            SkUiButton button => button.Text,
            SkUiCoreLabel label => label.Text,
            _ => node.GetType().Name
        }).ToList();

    [Fact]
    public void TabOrderFollowsTabIndexThenTreeOrder()
    {
        var core = new SkUiCoreButton { Text = "Core" };
        var root = Stack(
            new SkUiButton { Text = "A" },
            new SkUiLabel { Text = "Not focusable" },
            new SkUiButton { Text = "B", TabIndex = 2 },
            new SkUiButton { Text = "C", IsTabStop = false },
            new SkUiButton { Text = "D", IsEnabled = false },
            new SkUiButton { Text = "E", IsVisible = false },
            new SkUiButton { Text = "F", TabIndex = 1 },
            new SkUiCoreHost().SetContent(core),
            new SkUiCheckBox(),
            new SkUiSlider());

        Assert.Equal(["A", "Core", "SkUiCheckBox", "SkUiSlider", "F", "B"], Order(root));
        core.SetTabIndex(-1);
        Assert.Equal("Core", Order(root)[0]);
    }

    /// <summary>A bindable wrapper whose Core row runs its <see cref="SkUiView.TappedCommand"/> and shows the press.</summary>
    private sealed class RowView : SkUiCoreHost
    {
        public RowView(bool passesCommand)
        {
            PassesCommand = passesCommand;
            Row.SetShowsPressEffect(true);
            SetContent(Row);
        }

        public SkUiCoreLabel Row { get; } = new SkUiCoreLabel().SetText("Priority").SetFontFamily(SkUiTestHelpers.BundledFontFamily);

        private bool PassesCommand { get; }

        protected override bool RunsTappedCommand => !PassesCommand;

        protected override void OnPropertyChanged(string? propertyName = null)
        {
            base.OnPropertyChanged(propertyName);
            if (propertyName == nameof(TappedCommand))
                Row.SetTappedCommand(TappedCommand);
            else if (propertyName == nameof(AutomationId))
                Row.SetAutomationId(AutomationId);
        }
    }

    [Fact]
    public void AHostThatPassesItsTappedCommandOnIsOneButtonWithItsContent()
    {
        using var _ = SkUiTestHelpers.UseBundledFont(); // the row's text gives it its size: Linux CI has no system fonts
        var runs = 0;
        foreach (var passes in new[] { false, true })
        {
            var row = new RowView(passes) { AutomationId = "PriorityRow", TappedCommand = new Command(() => runs++) };
            var root = Stack(row);
            var activatable = SkUiSemanticsTree.Build(root).Flatten().Count(node => node.Actions.HasFlag(SkUiSemanticsActions.Activate));
            // Without the opt-out, the host and its row are two nested buttons and two tab stops.
            Assert.Equal(passes ? 1 : 2, activatable);
            Assert.Equal(passes ? ["Priority"] : ["RowView", "Priority"], Order(root));
        }

        // The row runs the command once per tap; the host no longer runs it too.
        var passing = new RowView(passesCommand: true) { TappedCommand = new Command(() => runs++) };
        runs = 0;
        var tapped = Stack(passing);
        tapped.Touch(new(1, SkUiTouchAction.Pressed, new Point(20, 10), TimeSpan.Zero));
        Assert.True(passing.Row.IsPressed);
        tapped.Touch(new(1, SkUiTouchAction.Released, new Point(20, 10), TimeSpan.FromMilliseconds(50)));
        Assert.Equal(1, runs);
    }

    [Fact]
    public void MauiFocusAndUnfocusWorkOnDrawnViews()
    {
        var first = new SkUiButton { Text = "First" };
        var second = new SkUiButton { Text = "Second" };
        var label = new SkUiLabel { Text = "Label" };
        var root = Stack(first, second, label);
        var events = new List<string>();
        first.Focused += (_, args) => events.Add($"first focused {args.IsFocused}");
        first.Unfocused += (_, args) => events.Add($"first unfocused {args.IsFocused}");
        VisualStateManager.SetVisualStateGroups(first, [new VisualStateGroup { Name = "FocusStates", States = { new VisualState { Name = "Focused" }, new VisualState { Name = "Unfocused" } } }]);

        Assert.True(first.Focus());
        Assert.True(first.IsFocused);
        Assert.Equal("Focused", VisualStateManager.GetVisualStateGroups(first)[0].CurrentState?.Name);
        Assert.Same(first, root.FocusManager.Focused);

        Assert.True(second.Focus());
        Assert.False(first.IsFocused);
        Assert.True(second.IsFocused);
        Assert.Equal("Unfocused", VisualStateManager.GetVisualStateGroups(first)[0].CurrentState?.Name);

        Assert.False(label.Focus());
        second.Unfocus();
        Assert.False(second.IsFocused);
        Assert.Null(root.FocusManager.Focused);
        Assert.Equal(["first focused True", "first unfocused False"], events);
    }

    /// <summary>
    /// Enter, Space and a screen reader's double tap are a primary tap: a view that only takes right clicks is no tab stop and
    /// offers no action, and one that takes the primary button too is activated as that button.
    /// </summary>
    [Theory]
    [InlineData(ButtonsMask.Secondary, false)]
    [InlineData(ButtonsMask.Primary, true)]
    [InlineData(ButtonsMask.Primary | ButtonsMask.Secondary, true)]
    public void AMauiTapRecognizerIsActivatedOnlyForThePrimaryButton(ButtonsMask buttons, bool activates)
    {
        var box = new SkUiBox { HeightRequest = 40, AutomationId = "Box" };
        var taps = 0;
        box.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = buttons, Command = new Command(() => taps++) });
        var root = Stack(box);

        AssertActivates(root, box, activates);
        Assert.Equal(activates ? 3 : 0, taps);
    }

    /// <summary>A right-click recognizer beside others changes nothing for them: a primary single tap activates, a double tap does not.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void ARightClickRecognizerBesideAPrimaryOneLeavesTheActivationToThat(int primaryTaps, bool activates)
    {
        var box = new SkUiBox { HeightRequest = 40, AutomationId = "Box" };
        var log = new List<string>();
        box.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = ButtonsMask.Secondary, Command = new Command(() => log.Add("menu")) });
        box.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = primaryTaps, Command = new Command(() => log.Add("tap")) });
        var root = Stack(box);

        AssertActivates(root, box, activates);
        Assert.Equal(activates ? ["tap", "tap", "tap"] : [], log);
    }

    /// <summary>The view's own tap is activated whatever a right-click recognizer beside it takes, and that one does not run.</summary>
    [Fact]
    public void ARightClickRecognizerBesideTheViewsOwnTapLeavesTheActivationToThat()
    {
        var box = new SkUiBox { HeightRequest = 40, AutomationId = "Box" };
        var log = new List<string>();
        box.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = ButtonsMask.Secondary, Command = new Command(() => log.Add("menu")) });
        box.Tapped += (_, _) => log.Add("own");
        var root = Stack(box);

        AssertActivates(root, box, true);
        Assert.Equal(["own", "own", "own"], log);
    }

    /// <summary>A recognizer changed in place draws nothing anew: the element screen readers have, and the focus, follow it all the same.</summary>
    [Theory]
    [InlineData(nameof(TapGestureRecognizer.Buttons))]
    [InlineData(nameof(TapGestureRecognizer.NumberOfTapsRequired))]
    public void AChangedMauiTapRecognizerChangesTheActionAndTheFocus(string property)
    {
        var recognizer = new TapGestureRecognizer();
        var box = new SkUiBox { HeightRequest = 40, AutomationId = "Box", GestureRecognizers = { recognizer } };
        var root = Stack(box);
        var owner = new SkUiSemanticsOwner(root);
        Assert.True(Activates());

        SetActivates(recognizer, false);
        Assert.False(Activates());
        SetActivates(recognizer, true);
        Assert.True(Activates());

        // One added later is followed too, one taken out no longer.
        var other = new TapGestureRecognizer();
        box.GestureRecognizers.Add(other);
        SetActivates(recognizer, false);
        Assert.True(Activates());
        box.GestureRecognizers.Remove(recognizer);
        SetActivates(other, false);
        Assert.False(Activates());

        bool Activates() => owner.Tree.Flatten().Any(node => ReferenceEquals(node.Source, box) && node.Actions.HasFlag(SkUiSemanticsActions.Activate));

        void SetActivates(TapGestureRecognizer tap, bool activates)
        {
            if (property == nameof(TapGestureRecognizer.Buttons))
                tap.Buttons = activates ? ButtonsMask.Primary : ButtonsMask.Secondary;
            else
                tap.NumberOfTapsRequired = activates ? 1 : 2;
        }
    }

    /// <summary>Also without a screen reader: a focused view that only takes right clicks now loses the focus at once.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFocusedViewLosesTheFocusWithItsPrimaryTap(bool addedLater)
    {
        var recognizer = new TapGestureRecognizer();
        var box = new SkUiBox { HeightRequest = 40, GestureRecognizers = { recognizer } };
        var root = Stack(box);
        Assert.True(box.Focus());
        if (addedLater)
        {
            var first = recognizer;
            recognizer = new TapGestureRecognizer();
            box.GestureRecognizers.Add(recognizer);
            box.GestureRecognizers.Remove(first);
        }
        Assert.True(box.IsFocused);

        recognizer.Buttons = ButtonsMask.Secondary;
        Assert.False(box.IsFocused);
        Assert.Null(root.FocusManager.Focused);
    }

    /// <summary>Checks the tab stop, the semantics action, and that Enter, Space and a screen reader's activation are taken or not.</summary>
    private static void AssertActivates(SkUiView root, SkUiView view, bool activates)
    {
        var focus = root.FocusManager;
        var node = (ISkUiAccessibleNode)view;
        Assert.Equal(activates, node.IsKeyboardFocusable);
        Assert.Equal(activates, focus.GetTabOrder().Contains(view));
        Assert.Equal(activates, view.Focus());
        Assert.Equal(activates, focus.KeyDown(SkUiKey.Enter));
        Assert.Equal(activates, focus.KeyDown(SkUiKey.Space));
        var info = new SkUiSemanticsInfo();
        node.GetSemantics(info);
        Assert.Equal(activates ? SkUiSemanticsActions.Activate : SkUiSemanticsActions.None, info.Actions);
        Assert.Equal(activates, node.PerformSemanticsAction(SkUiSemanticsActions.Activate));
    }

    [Fact]
    public void CoreNodesTakeFocus()
    {
        var button = new SkUiCoreButton { Text = "Core" };
        var label = new SkUiCoreLabel { Text = "Text" };
        var stack = new SkUiCoreVerticalStackLayout();
        stack.Add(button);
        stack.Add(label);
        var root = Stack(new SkUiCoreHost().SetContent(stack));
        var events = new List<string>();
        button.Focused += (_, _) => events.Add("focused");
        button.Unfocused += (_, _) => events.Add("unfocused");

        Assert.True(button.Focus());
        Assert.True(button.IsFocused);
        Assert.False(label.Focus());
        button.Unfocus();
        Assert.False(button.IsFocused);
        Assert.Equal(["focused", "unfocused"], events);
        Assert.Null(root.FocusManager.Focused);
    }

    /// <summary>
    /// The handler of the focus one control loses moves it on, takes it back or removes the control about to get it: that one never had the
    /// focus, and hears nothing of it.
    /// </summary>
    [Theory]
    [InlineData(false, "on")]
    [InlineData(false, "back")]
    [InlineData(false, "removed")]
    [InlineData(true, "on")]
    [InlineData(true, "back")]
    [InlineData(true, "removed")]
    public void AControlTheFocusIsMovedPastHearsNothingOfIt(bool core, string handler)
    {
        var heard = new List<string>();
        var handled = false;
        SkUiVerticalStackLayout root;
        ISkUiAccessibleNode first, second, third;
        Action remove;
        if (core)
        {
            var (a, b, c) = (new SkUiCoreButton().SetText("A"), new SkUiCoreButton().SetText("B"), new SkUiCoreButton().SetText("C"));
            var stack = new SkUiCoreVerticalStackLayout();
            stack.Add(a);
            stack.Add(b);
            stack.Add(c);
            root = Stack(new SkUiCoreHost().SetContent(stack));
            (first, second, third) = (a, b, c);
            remove = () => stack.Remove(b);
            a.Unfocused += (_, _) => Handle();
            b.Focused += (_, _) => heard.Add("focused");
            b.Unfocused += (_, _) => heard.Add("unfocused");
        }
        else
        {
            var (a, b, c) = (new SkUiButton { Text = "A" }, new SkUiButton { Text = "B" }, new SkUiButton { Text = "C" });
            root = Stack(a, b, c);
            (first, second, third) = (a, b, c);
            remove = () => root.Children.Remove(b);
            a.Unfocused += (_, _) => Handle();
            b.Focused += (_, _) => heard.Add("focused");
            b.Unfocused += (_, _) => heard.Add("unfocused");
        }
        var manager = root.FocusManager;
        Assert.True(manager.Focus(first));
        manager.Focus(second);

        Assert.True(handled);
        Assert.Empty(heard);
        Assert.False(second.IsFocused);
        var expected = handler switch { "on" => third, "back" => first, _ => null };
        Assert.Same(expected, manager.Focused);
        Assert.Equal(handler == "on", third.IsFocused);
        Assert.Equal(handler == "back", first.IsFocused);

        void Handle()
        {
            if (handled)
                return;
            handled = true;
            if (handler == "removed")
                remove();
            else
                root.FocusManager.Focus(handler == "on" ? third : first);
        }
    }

    [Fact]
    public void ButtonsLoseFocusWhenTheirCommandStopsExecuting()
    {
        var canExecute = true;
        var command = new Command(() => { }, () => canExecute);
        var button = new SkUiButton { Text = "Drawn", Command = command };
        var parameterized = new SkUiImageButton { Command = new Command<int>(_ => { }, value => value > 0), CommandParameter = 1, WidthRequest = 40, HeightRequest = 40 };
        var core = new SkUiCoreButton { Text = "Core" }.SetCommand(command);
        var coreImage = new SkUiCoreImageButton().SetCommand(new Command<int>(_ => { }, value => value > 0)).SetCommandParameter(1);
        var stack = new SkUiCoreVerticalStackLayout();
        stack.Add(core);
        stack.Add(coreImage);
        Stack(button, parameterized, new SkUiCoreHost().SetContent(stack));

        Assert.True(button.Focus());
        canExecute = false;
        command.ChangeCanExecute();
        Assert.False(button.IsFocused);
        Assert.False(button.Focus());

        canExecute = true;
        command.ChangeCanExecute();
        Assert.True(core.Focus());
        canExecute = false;
        command.ChangeCanExecute();
        Assert.False(core.IsFocused);

        // A parameter the command does not take.
        Assert.True(parameterized.Focus());
        parameterized.CommandParameter = 0;
        Assert.False(parameterized.IsFocused);
        Assert.True(coreImage.Focus());
        coreImage.SetCommandParameter(0);
        Assert.False(coreImage.IsFocused);
    }

    [Fact]
    public void DisabledOrInputTransparentCoreSubtreesLoseAndRefuseFocus()
    {
        var button = new SkUiCoreButton { Text = "Core" };
        var group = new SkUiCoreVerticalStackLayout();
        group.Add(button);
        var host = new SkUiCoreHost().SetContent(group);
        var root = Stack(host);

        Assert.True(button.Focus());
        group.SetIsEnabled(false);
        Assert.False(button.IsFocused);
        Assert.False(button.Focus());
        Assert.Empty(root.FocusManager.GetTabOrder());
        group.SetIsEnabled(true);

        Assert.True(button.Focus());
        host.IsEnabled = false;
        Assert.False(button.IsFocused);
        Assert.False(button.Focus());
        host.IsEnabled = true;

        Assert.True(button.Focus());
        group.SetInputTransparent(true);
        Assert.False(button.IsFocused);
        Assert.False(button.Focus());
        group.SetInputTransparent(false);
        Assert.True(button.Focus());

        // Without cascading, only the group is transparent: its button keeps focus until the transparency cascades.
        group.SetCascadeInputTransparent(false).SetInputTransparent(true);
        Assert.True(button.IsFocused);
        group.SetCascadeInputTransparent(true);
        Assert.False(button.IsFocused);
        Assert.False(button.Focus());
    }

    [Fact]
    public void TabMovesThroughTheSurfaceAndLeavesAtTheEnds()
    {
        var a = new SkUiButton { Text = "A" };
        var b = new SkUiButton { Text = "B" };
        var root = Stack(a, b);
        var focus = root.FocusManager;

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(a.IsFocused);
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(b.IsFocused);
        // Past the last node the platform moves focus on (to the next native control).
        Assert.False(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift));
        Assert.True(a.IsFocused);
        Assert.False(focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift));
    }

    [Fact]
    public void ActivationKeysRunTheControlAction()
    {
        var clicks = 0;
        var button = new SkUiButton { Text = "Go" };
        button.Clicked += (_, _) => clicks++;
        var check = new SkUiCheckBox();
        var tapped = 0;
        var card = new SkUiBorder { Content = new SkUiLabel { Text = "Card" } };
        card.Tapped += (_, _) => tapped++;
        var root = Stack(button, check, card);
        var focus = root.FocusManager;

        button.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        check.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Space));
        card.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Space));

        Assert.Equal(1, clicks);
        Assert.True(check.IsChecked);
        Assert.Equal(1, tapped);
    }

    [Fact]
    public void CanMoveFocusTellsWhetherTabStaysInTheSurface()
    {
        var a = new SkUiButton { Text = "A" };
        var hidden = new SkUiButton { Text = "Hidden", IsVisible = false };
        var b = new SkUiButton { Text = "B" };
        var root = Stack(a, hidden, b);
        var focus = root.FocusManager;

        Assert.True(focus.CanMoveFocus(forward: true)); // nothing focused: Tab enters at the first node
        a.Focus();
        Assert.True(focus.CanMoveFocus(forward: true));
        Assert.False(focus.CanMoveFocus(forward: false)); // Shift+Tab leaves before the first
        b.Focus();
        Assert.False(focus.CanMoveFocus(forward: true)); // the hidden node is skipped: B is the last
        Assert.True(focus.CanMoveFocus(forward: false));
        Assert.True(b.IsFocused); // asking moves nothing
        Assert.False(Stack(new SkUiLabel { Text = "Text only" }).FocusManager.CanMoveFocus(forward: true));
    }

    [Fact]
    public void HeldActivationKeysDoNotRepeat()
    {
        var clicks = 0;
        var button = new SkUiButton { Text = "Go" };
        button.Clicked += (_, _) => clicks++;
        var root = Stack(button);
        button.Focus();

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Enter));
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Enter, isRepeat: true));
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Enter, isRepeat: true));

        Assert.Equal(1, clicks);
    }

    [Fact]
    public void FocusOnASurfaceRootFocusesItsFirstNode()
    {
        var label = new SkUiLabel { Text = "Title" };
        var first = new SkUiButton { Text = "First" };
        var root = Stack(label, first, new SkUiButton { Text = "Second" });

        Assert.True(root.Focus());
        Assert.True(first.IsFocused);
        Assert.False(root.IsFocused);
        Assert.False(new SkUiVerticalStackLayout().Focus()); // nothing to focus
    }

    [Fact]
    public void ArrowKeysAdjustSlidersAndHomeEndJump()
    {
        var slider = new SkUiSlider { Maximum = 100, Value = 50 };
        var rtl = new SkUiSlider { Maximum = 100, Value = 50, FlowDirection = FlowDirection.RightToLeft };
        var root = Stack(slider, rtl);
        var focus = root.FocusManager;

        slider.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Right));
        Assert.Equal(55, slider.Value);
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(focus.KeyDown(SkUiKey.Left));
        Assert.Equal(45, slider.Value);
        Assert.True(focus.KeyDown(SkUiKey.End));
        Assert.Equal(100, slider.Value);
        Assert.True(focus.KeyDown(SkUiKey.Home));
        Assert.Equal(0, slider.Value);

        rtl.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Left));
        Assert.Equal(55, rtl.Value);
    }

    [Fact]
    public void ArrowAndPageKeysScrollTheFocusedNodesScroller()
    {
        var content = new SkUiVerticalStackLayout();
        var first = new SkUiButton { Text = "First", HeightRequest = 50 };
        content.Children.Add(first);
        for (var index = 0; index < 20; index++)
            content.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 50 });
        var scroll = new SkUiScrollView { Content = content, HeightRequest = 200 };
        var root = Stack(scroll);
        var focus = root.FocusManager;

        // Nothing focused: the surface's scroller.
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.Equal(SkUiFocusManager.LineStep, scroll.ScrollY);
        first.Focus();
        Assert.True(focus.KeyDown(SkUiKey.PageDown));
        Assert.Equal(SkUiFocusManager.LineStep + 175, scroll.ScrollY);
        Assert.True(focus.KeyDown(SkUiKey.Up));
        Assert.Equal(175, scroll.ScrollY);
    }

    [Fact]
    public void KeysPassThroughAScrollViewThatPassesPointersThrough()
    {
        // Input-transparent without cascading: pointers and the wheel pass through the inner scroll view to its
        // children and the scroller below; so do the keys of a focused child.
        var inner = new SkUiVerticalStackLayout();
        var button = new SkUiButton { Text = "Inside", HeightRequest = 50 };
        inner.Children.Add(button);
        for (var index = 0; index < 10; index++)
            inner.Children.Add(new SkUiLabel { Text = $"Inner {index}", HeightRequest = 50 });
        var innerScroll = new SkUiScrollView { Content = inner, HeightRequest = 150, InputTransparent = true, CascadeInputTransparent = false };
        var outer = new SkUiVerticalStackLayout { Children = { innerScroll } };
        for (var index = 0; index < 20; index++)
            outer.Children.Add(new SkUiLabel { Text = $"Outer {index}", HeightRequest = 50 });
        var outerScroll = new SkUiScrollView { Content = outer, HeightRequest = 300 };
        var root = Stack(outerScroll);
        var focus = root.FocusManager;

        button.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.Equal(0, innerScroll.ScrollY);
        Assert.Equal(SkUiFocusManager.LineStep, outerScroll.ScrollY);
    }

    [Fact]
    public void FocusBringsTheNodeIntoView()
    {
        var content = new SkUiVerticalStackLayout();
        for (var index = 0; index < 10; index++)
            content.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 50 });
        var last = new SkUiButton { Text = "Last", HeightRequest = 50 };
        content.Children.Add(last);
        var scroll = new SkUiScrollView { Content = content, HeightRequest = 200 };
        var root = Stack(scroll);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame();

        Assert.True(last.Focus());
        surface.Frame(0);
        surface.Frame(1000);

        Assert.Equal(350, scroll.ScrollY, 0.5); // the button's bottom (550) at the viewport's bottom
    }

    [Fact]
    public void FocusAsksNativeScrollersToShowTheNodeWhereDrawnScrollersMoveIt()
    {
        var content = new SkUiVerticalStackLayout();
        for (var index = 0; index < 10; index++)
            content.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 50 });
        var inScroller = new SkUiButton { Text = "In scroller", HeightRequest = 50 };
        content.Children.Add(inScroller);
        var below = new SkUiButton { Text = "Below", HeightRequest = 50 };
        // A surface taller than a native scroller around it would show: the label pushes the second button down.
        var root = Stack(new SkUiScrollView { Content = content, HeightRequest = 200 }, new SkUiLabel { Text = "Spacer", HeightRequest = 300 }, below);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame();
        var reveals = new List<Rect>();
        root.FocusManager.RequestNativeReveal = reveals.Add;

        Assert.True(inScroller.Focus());
        Assert.True(below.Focus());

        // The drawn scroller moves its button to the viewport's bottom (0..200): the native scroller is asked for that place.
        Assert.Equal([new Rect(0, 150, 300, 50), new Rect(0, 500, 300, 50)], reveals);
    }

    [Fact]
    public void HiddenDisabledOrDetachedFocusIsCleared()
    {
        var a = new SkUiButton { Text = "A" };
        var b = new SkUiButton { Text = "B" };
        var c = new SkUiButton { Text = "C" };
        var root = Stack(a, b, c);

        a.Focus();
        a.IsVisible = false;
        Assert.False(a.IsFocused);
        b.Focus();
        b.IsEnabled = false;
        Assert.False(b.IsFocused);
        c.Focus();
        root.Children.Remove(c);
        Assert.False(c.IsFocused);
        Assert.Null(root.FocusManager.Focused);
    }

    [Fact]
    public void RingShowsForKeyboardFocusAndHidesAfterAPointerPress()
    {
        var a = new SkUiButton { Text = "A" };
        var b = new SkUiButton { Text = "B" };
        var root = Stack(a, b);
        var focus = root.FocusManager;
        SkUiFocusManager.NotePointerInput();

        // Programmatic focus after pointer input: focused, no ring.
        a.Focus();
        Assert.True(a.IsFocused);
        Assert.False(a.IsFocusRingVisible);
        // A key press shows it; Tab moves it.
        focus.KeyDown(SkUiKey.Tab);
        Assert.True(b.IsFocusRingVisible);
        Assert.False(a.IsFocusRingVisible);
        // A pointer press hides it and keeps focus.
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(-50, -50)));
        Assert.True(b.IsFocused);
        Assert.False(b.IsFocusRingVisible);
    }

    [Fact]
    public void RingIsDrawnOverTheFocusedControl()
    {
        var button = new SkUiButton { Text = "", BackgroundColor = Colors.White, WidthRequest = 100, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start };
        var root = Stack(button);
        root.BackgroundColor = Colors.White;
        using var surface = new SkUiTestSurface(root, 300, 600);
        var before = surface.Frame().GetPixel(1, 20);

        root.FocusManager.KeyDown(SkUiKey.Tab);
        var after = surface.Frame().GetPixel(1, 20);

        Assert.True(button.IsFocusRingVisible);
        Assert.NotEqual(before, after);
    }

    [Fact]
    public void PointerPressFocusesOnlyWhenEnabled()
    {
        var button = new SkUiButton { Text = "Button", HeightRequest = 40 };
        var card = new SkUiBorder { Content = new SkUiLabel { Text = "Card", HeightRequest = 40 } };
        card.Tapped += (_, _) => { };
        var plain = new SkUiBox { HeightRequest = 40 };
        var root = Stack(button, card, plain);
        void Press(double y)
        {
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(10, y)));
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Cancelled, new Point(10, y)));
        }

        // Off by default (Apple, Android): a press does not move keyboard focus.
        Press(20);
        Assert.False(button.IsFocused);

        // On (Windows): the press focuses the control it hits, or its focusable ancestor, without the ring.
        root.FocusManager.PointerPressFocuses = true;
        Press(20);
        Assert.True(button.IsFocused);
        Assert.False(button.IsFocusRingVisible);
        Press(60); // the label inside the tappable card
        Assert.True(card.IsFocused);
        Press(100); // nothing interactive: focus stays
        Assert.True(card.IsFocused);
    }

    [Fact]
    public void NativeFocusIsTakenAndFollowed()
    {
        var a = new SkUiButton { Text = "A" };
        var b = new SkUiButton { Text = "B" };
        var root = Stack(a, b);
        var focus = root.FocusManager;
        var requests = 0;
        var releases = 0;
        var granted = false;
        focus.RequestNativeFocus = () => { requests++; return granted; };
        focus.ReleaseNativeFocus = () => releases++;
        focus.Connect();

        Assert.False(a.Focus()); // the platform refused
        granted = true;
        Assert.True(a.Focus());
        Assert.Equal(2, requests);

        // Another native control took focus: the drawn node loses it.
        focus.OnNativeFocusChanged(false);
        Assert.False(a.IsFocused);
        // Shift+Tab into the surface focuses its last node.
        focus.OnNativeFocusChanged(true, forward: false);
        Assert.True(b.IsFocused);
        b.Unfocus();
        Assert.Equal(1, releases);
    }

    [Fact]
    public void ASheetOpenedWithTheMouseGetsTheKeysWithoutFocusSoEscapeClosesIt()
    {
        // A click gives a surface no keyboard focus on the Mac: Escape went nowhere until the focus was in the sheet (1.22 device pass).
        using var ui = TestUiContext.Install();
        var inside = new SkUiButton { Text = "Inside" };
        var sheet = new SkUiSheet { Content = inside };
        var root = new SkUiGrid { Children = { new SkUiButton { Text = "Open" }, sheet } };
        using var surface = new SkUiTestSurface(root, 300, 400);
        surface.Frame(0);
        var focus = root.FocusManager;
        var (keys, releases) = (0, 0);
        var refuses = false;
        focus.RequestNativeKeys = () =>
        {
            keys++;
            if (!refuses)
                focus.OnNativeFocusChanged(true);
            return !refuses;
        };
        focus.ReleaseNativeFocus = () =>
        {
            releases++;
            focus.OnNativeFocusChanged(false);
        };
        focus.Connect();

        sheet.IsOpen = true;
        Settle(surface, 0);
        Assert.Equal(1, keys);
        Assert.Null(focus.Focused); // nothing is focused and no ring shows
        Assert.True(focus.KeyDown(SkUiKey.Escape));
        Assert.False(sheet.IsOpen);
        Settle(surface, 2000);
        Assert.Equal(1, releases); // the keys go back

        // Something else has them (a native field the user types into): the sheet opens without.
        refuses = true;
        sheet.IsOpen = true;
        Settle(surface, 4000);
        Assert.Equal(2, keys);
        sheet.IsOpen = false;
        Settle(surface, 6000);
        Assert.Equal(1, releases);
    }

    [Fact]
    public void ASheetOpenedWithTheMouseWhileAFieldHasTheFocusTakesTheKeysToo()
    {
        // A click moves no focus on the Mac: a field on the page still has it, and its input view gives the keys up without a report.
        using var ui = TestUiContext.Install();
        var field = new SkUiEntry { Text = "one" };
        var sheet = new SkUiSheet { Content = new SkUiLabel { Text = "Nothing to focus" } };
        var root = new SkUiGrid { Children = { field, sheet } };
        using var surface = new SkUiTestSurface(root, 300, 400);
        surface.Frame(0);
        var focus = root.FocusManager;
        var keys = 0;
        focus.RequestNativeFocus = () =>
        {
            focus.OnNativeFocusChanged(true);
            return true;
        };
        focus.RequestNativeKeys = () => ++keys > 0;
        focus.Connect();
        field.Focus();
        Assert.True(field.IsFocused);

        sheet.IsOpen = true;
        Settle(surface, 0);
        Assert.Equal(1, keys);
        Assert.True(focus.KeyDown(SkUiKey.Escape));
        Assert.False(sheet.IsOpen);
    }

    private static void Settle(SkUiTestSurface surface, double fromMs)
    {
        for (var ms = fromMs; ms < fromMs + 1500; ms += 16)
        {
            surface.Root.AnimationClock.Tick(TimeSpan.FromMilliseconds(ms));
            surface.Frame(ms);
        }
    }
}
