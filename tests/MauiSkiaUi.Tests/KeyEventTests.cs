using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Keys for controls of an app's own, on both layers: <c>KeyDown</c>, <c>OnKeyDown</c>, <c>TakesKeyboardFocus</c>. In the global
/// collection: whether the keyboard or a pointer was used last is process-wide.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class KeyEventTests
{
    private readonly List<string> _log = [];

    private sealed class KeyView(List<string> log) : SkUiView
    {
        public bool Takes { get; set { field = value; RevalidateFocus(); } } = true;
        public bool ShowsRing { get; init; } = true;
        public HashSet<SkUiKey> Uses { get; } = [];
        public bool GoesForward => !IsRightToLeft;
        protected internal override bool TakesKeyboardFocus => Takes;
        protected internal override bool ShowsFocusRing => ShowsRing;

        protected override void OnKeyDown(SkUiKeyEventArgs args)
        {
            base.OnKeyDown(args);
            if (args.Handled || !Uses.Contains(args.Key))
                return;
            args.Handled = true;
            log.Add($"control {args.Key}");
        }

        protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
        {
            base.OnKeyboardFocusChanged(focused, ringVisible);
            log.Add($"focus {focused} {ringVisible}");
        }
    }

    private sealed class KeyNode(List<string> log) : SkUiCoreNode
    {
        public bool Takes { get; set { field = value; RevalidateFocus(); } } = true;
        public bool ShowsRing { get; init; } = true;
        public HashSet<SkUiKey> Uses { get; } = [];
        protected internal override bool TakesKeyboardFocus => Takes;
        protected internal override bool ShowsFocusRing => ShowsRing;

        protected override void OnKeyDown(SkUiKeyEventArgs args)
        {
            base.OnKeyDown(args);
            if (args.Handled || !Uses.Contains(args.Key))
                return;
            args.Handled = true;
            log.Add($"control {args.Key}");
        }

        protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
        {
            base.OnKeyboardFocusChanged(focused, ringVisible);
            log.Add($"focus {focused} {ringVisible}");
        }
    }

    /// <summary>One control of either layer, seen the same way.</summary>
    private sealed record Control(SkUiView View, Func<bool> Focus, Func<bool> IsFocused, Func<bool> HasRing, HashSet<SkUiKey> Uses,
        Action<EventHandler<SkUiKeyEventArgs>> Add, Action<EventHandler<SkUiKeyEventArgs>> Remove, Action<bool> SetTakes);

    private Control Create(bool core, bool showsRing = true)
    {
        if (core)
        {
            var node = new KeyNode(_log) { ShowsRing = showsRing };
            return new(new SkUiCoreHost { HeightRequest = 40 }.SetContent(node), node.Focus, () => node.IsFocused, () => node.IsFocusRingVisible, node.Uses,
                handler => node.KeyDown += handler, handler => node.KeyDown -= handler, value => node.Takes = value);
        }
        var view = new KeyView(_log) { ShowsRing = showsRing, HeightRequest = 40 };
        return new(view, view.Focus, () => view.IsFocused, () => view.IsFocusRingVisible, view.Uses,
            handler => view.KeyDown += handler, handler => view.KeyDown -= handler, value => view.Takes = value);
    }

    private static SkUiVerticalStackLayout Stack(params ISkUiView[] children)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var child in children)
            stack.Children.Add(child);
        SkUiTestHelpers.Arrange(stack, 300, 600);
        return stack;
    }

    private EventHandler<SkUiKeyEventArgs> Log(string name, SkUiKey? takes = null) => (_, args) =>
    {
        _log.Add($"{name} {args.Key}");
        args.Handled |= args.Key == takes;
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AKeyGoesToTheAppThenTheControlThenOutwards(bool core)
    {
        var control = Create(core);
        control.Uses.Add(SkUiKey.Right);
        var parent = Stack(control.View);
        var root = Stack(parent);
        root.KeyDown += Log("root");
        parent.KeyDown += Log("parent", takes: SkUiKey.Escape);
        control.Add(Log("app", takes: SkUiKey.Down));
        Assert.True(control.Focus());
        _log.Clear();

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Down)); // the app takes it
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Right)); // the control uses it
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape)); // the layout around does
        Assert.False(root.FocusManager.KeyDown(SkUiKey.Insert)); // nobody does: the platform's
        _log.RemoveAll(line => line.StartsWith("focus", StringComparison.Ordinal)); // the ring, when a pointer was used last
        Assert.Equal(["app Down", "app Right", "control Right", "app Escape", "parent Escape", "app Insert", "parent Insert", "root Insert"], _log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEventTellsTheKeyAndAHandlerCanLeave(bool core)
    {
        var control = Create(core);
        var root = Stack(control.View);
        SkUiKeyEventArgs? last = null;
        object? sender = null;
        void Keep(object? from, SkUiKeyEventArgs args) => (sender, last) = (from, args);
        control.Add(Keep);
        control.Focus();
        root.FocusManager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Shift | SkUiKeyModifiers.Alt, isRepeat: true, character: 'x');
        Assert.Equal((SkUiKey.Character, SkUiKeyModifiers.Shift | SkUiKeyModifiers.Alt, true, 'x', false), (last!.Key, last.Modifiers, last.IsRepeat, last.Character, last.Handled));
        Assert.Equal(core ? typeof(KeyNode) : typeof(KeyView), sender!.GetType());
        last = null;
        control.Remove(Keep);
        root.FocusManager.KeyDown(SkUiKey.Down);
        Assert.Null(last);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AControlOfYourOwnIsATabStopWhileItTakesFocus(bool core)
    {
        var (first, second) = (Create(core), Create(core));
        var root = Stack(first.View, new SkUiLabel { Text = "no stop" }, second.View);
        root.FocusManager.KeyDown(SkUiKey.Tab);
        Assert.True(first.IsFocused() && first.HasRing());
        root.FocusManager.KeyDown(SkUiKey.Tab);
        Assert.True(!first.IsFocused() && second.IsFocused());
        _log.Clear();
        second.SetTakes(false); // at once
        Assert.False(second.IsFocused());
        Assert.Equal(["focus False False"], _log);
        Assert.False(second.Focus());
        Assert.Single(root.FocusManager.GetTabOrder());
        second.SetTakes(true);
        Assert.True(second.Focus());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AControlCanShowItsFocusItself(bool core)
    {
        var control = Create(core, showsRing: false);
        var root = Stack(control.View);
        root.FocusManager.KeyDown(SkUiKey.Tab);
        Assert.Equal((true, false), (control.IsFocused(), control.HasRing()));
        SkUiFocusManager.NotePointerInput();
        root.FocusManager.KeyDown(SkUiKey.Down);
        Assert.Equal(["focus True True", "focus True False", "focus True True"], _log);
    }

    [Fact]
    public void AHandledKeyDoesNothingElse()
    {
        var clicks = 0;
        var button = new SkUiButton { Text = "B" };
        button.Clicked += (_, _) => clicks++;
        var (slider, next) = (new SkUiSlider { Value = 0.5 }, new SkUiCheckBox());
        var root = Stack(button, slider, next);
        var manager = root.FocusManager;
        manager.Focus(button);
        manager.KeyDown(SkUiKey.Enter);
        Assert.Equal(1, clicks);

        void TakeAll(object? sender, SkUiKeyEventArgs args) => args.Handled = true;
        button.KeyDown += TakeAll;
        foreach (var key in new[] { SkUiKey.Enter, SkUiKey.Space, SkUiKey.Tab })
            Assert.True(manager.KeyDown(key));
        Assert.Equal((1, true), (clicks, button.IsFocused));
        button.KeyDown -= TakeAll;

        // A control of SkiaUi's own: the app comes before its keys too.
        var rating = new SkUiRating { Value = 2 };
        var ratingRoot = Stack(rating);
        ratingRoot.FocusManager.Focus(rating);
        rating.KeyDown += TakeAll;
        ratingRoot.FocusManager.KeyDown(SkUiKey.Right);
        Assert.Equal(2, rating.Value);
        rating.KeyDown -= TakeAll;
        ratingRoot.FocusManager.KeyDown(SkUiKey.Right);
        Assert.Equal(3, rating.Value);

        slider.KeyDown += (_, args) => args.Handled = args.Key == SkUiKey.Right;
        manager.Focus(slider);
        manager.KeyDown(SkUiKey.Right);
        Assert.Equal(0.5, slider.Value);
        manager.KeyDown(SkUiKey.Left);
        Assert.True(slider.Value < 0.5);
    }

    [Fact]
    public void WithoutAFocusedElementTheRootGetsTheKeys()
    {
        var inner = new SkUiVerticalStackLayout();
        var root = Stack(inner);
        root.KeyDown += Log("root", takes: SkUiKey.Escape);
        inner.KeyDown += Log("inner");
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        Assert.Equal(["root Escape"], _log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TypingInATextFieldRaisesNothing(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (entry, coreEntry) = (new SkUiEntry { Text = "ab" }, new SkUiCoreEntry());
        coreEntry.SetText("ab");
        var root = Stack(core ? new SkUiCoreHost().SetContent(coreEntry) : entry);
        root.KeyDown += Log("root");
        if (core)
            coreEntry.KeyDown += Log("entry");
        else
            entry.KeyDown += Log("entry");
        Assert.True(core ? coreEntry.Focus() : entry.Focus());
        var manager = root.FocusManager;
        manager.KeyDown(SkUiKey.Character, character: 'x');
        manager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control | SkUiKeyModifiers.Alt, character: '@'); // AltGr
        manager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Alt, character: 'ß');
        manager.KeyDown(SkUiKey.Space);
        manager.KeyDown(SkUiKey.Enter);
        Assert.Empty(_log);
        manager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control, character: 's'); // a shortcut
        manager.KeyDown(SkUiKey.Escape);
        Assert.Equal(["entry Character", "root Character", "entry Escape", "root Escape"], _log);
    }

    [Fact]
    public void TheAppCanTakeAnEditingKeyFromATextField()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var entry = new SkUiEntry { Text = "ab" };
        var root = Stack(entry);
        entry.Focus();
        entry.CursorPosition = 2;
        root.FocusManager.KeyDown(SkUiKey.Backspace);
        Assert.Equal("a", entry.Text);
        entry.KeyDown += (_, args) => args.Handled = args.Key == SkUiKey.Backspace;
        root.FocusManager.KeyDown(SkUiKey.Backspace);
        Assert.Equal("a", entry.Text);
    }

    [Fact]
    public void AHandlerCanMoveTheFocusOrRemoveItsControl()
    {
        var (first, second) = (Create(core: false), Create(core: true));
        var root = Stack(first.View, second.View);
        root.KeyDown += Log("root");
        var clicks = 0;
        var button = new SkUiButton { Text = "B" };
        button.Clicked += (_, _) => clicks++;
        root.Children.Add(button);
        first.Add((_, _) => button.Focus()); // without Handled
        first.Focus();
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Enter));
        Assert.Equal((true, 0), (button.IsFocused, clicks)); // not the button's key

        second.Add((_, _) => root.Children.Remove(second.View));
        second.Focus();
        _log.Clear();
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Down));
        Assert.Null(root.FocusManager.Focused);
        Assert.DoesNotContain("root Down", _log);
    }

    [Fact]
    public void RightToLeftIsKnownToTheControl()
    {
        var view = new KeyView(_log);
        var root = Stack(view);
        Assert.True(view.GoesForward);
        root.FlowDirection = FlowDirection.RightToLeft;
        Assert.False(view.GoesForward);
    }
}
