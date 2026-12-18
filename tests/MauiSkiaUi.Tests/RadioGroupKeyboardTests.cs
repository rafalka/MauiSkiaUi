using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Radio groups by keyboard (1.22 C2): the arrow keys move inside a group and check, and a group is one tab stop, on both layers.</summary>
[Collection(RuntimeXamlCollection.Name)]
public class RadioGroupKeyboardTests
{
    private const string Plan = "plan";

    private static SkUiRadioButton Radio(string value, string? group = null) =>
        new() { Value = value, GroupName = group, HeightRequest = 30, WidthRequest = 60 };

    private static SkUiCoreRadioButton CoreRadio()
    {
        var radio = new SkUiCoreRadioButton();
        radio.SetHeight(30).SetWidth(60);
        return radio;
    }

    private static SkUiButton Button(string text) => new() { Text = text, HeightRequest = 30, WidthRequest = 60 };

    private static SkUiVerticalStackLayout Stack(params ISkUiView[] children)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    private static SkUiFocusManager Arrange(SkUiView root)
    {
        SkUiTestHelpers.Arrange(root, 300, 600);
        return root.FocusManager;
    }

    private static SkUiRadioButton? Checked(params SkUiRadioButton[] radios) => radios.SingleOrDefault(radio => radio.IsChecked);

    [Fact]
    public void TheArrowsMoveInsideAnUnnamedGroupAndCheckAsATapDoes()
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b"), c = Radio("c"), other = Radio("other");
        var focus = Arrange(Stack(Stack(a, b, c), Stack(other)));
        a.IsChecked = true;
        var taps = new List<object?>();
        foreach (var radio in new[] { a, b, c })
            radio.Tapped += (sender, _) => taps.Add(sender);
        a.Focus();

        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(b.IsFocused);
        Assert.True(focus.IsRingVisible);
        Assert.Same(b, Checked(a, b, c));
        Assert.True(focus.KeyDown(SkUiKey.Right));
        Assert.Same(c, Checked(a, b, c));
        Assert.Equal([b, c], taps);

        // At an end the focus stays, and the key goes no further (the page does not scroll).
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(c.IsFocused);
        Assert.Equal(2, taps.Count);
        Assert.False(other.IsChecked);

        Assert.True(focus.KeyDown(SkUiKey.Up));
        Assert.Same(b, Checked(a, b, c));
        Assert.True(focus.KeyDown(SkUiKey.Left));
        Assert.True(a.IsFocused);
        Assert.Same(a, Checked(a, b, c));
        Assert.True(focus.KeyDown(SkUiKey.Up));
        Assert.True(a.IsFocused);
    }

    [Fact]
    public void ANamedGroupSpansRowsAndBordersButNotAnotherSurface()
    {
        SkUiRadioButton a = Radio("a", Plan), b = Radio("b", Plan), elsewhere = Radio("c", Plan), size = Radio("s", "size");
        var first = Stack(new SkUiHorizontalStackLayout { Children = { a, size } }, new SkUiBorder { Content = Stack(b) });
        var second = Stack(elsewhere);
        _ = new ContentPage { Content = new VerticalStackLayout { Children = { first, second } } };
        var focus = Arrange(first);
        var otherFocus = Arrange(second);
        elsewhere.IsChecked = true;
        a.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(b.IsFocused);
        Assert.True(b.IsChecked);
        Assert.False(elsewhere.IsChecked); // the same group: excluded
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(b.IsFocused); // not reached: another surface

        elsewhere.Focus();
        Assert.False(otherFocus.KeyDown(SkUiKey.Up)); // alone on its surface
    }

    [Fact]
    public void AGroupLayoutsSelectedValueFollowsAndAOneWayBindingSurvives()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher(); // bindings ask for one
        SkUiRadioButton a = Radio("a"), b = Radio("b"), c = Radio("c");
        var layout = Stack(a, b, c);
        RadioButtonGroup.SetGroupName(layout, Plan);
        RadioButtonGroup.SetSelectedValue(layout, "a");
        var model = new CheckedModel();
        c.SetBinding(SkUiToggleControl.IsCheckedProperty, new Binding(nameof(CheckedModel.IsOn), BindingMode.OneWay, source: model));
        var focus = Arrange(layout);
        a.Focus();
        focus.KeyDown(SkUiKey.Down);
        Assert.Equal("b", RadioButtonGroup.GetSelectedValue(layout));
        focus.KeyDown(SkUiKey.Down);
        Assert.Equal("c", RadioButtonGroup.GetSelectedValue(layout));
        focus.KeyDown(SkUiKey.Up);
        Assert.False(c.IsChecked);
        model.IsOn = true;
        Assert.True(c.IsChecked); // the write-backs left the binding in place
        Assert.Equal("c", RadioButtonGroup.GetSelectedValue(layout));
    }

    private sealed class CheckedModel : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _isOn;

        public bool IsOn
        {
            get => _isOn;
            set
            {
                _isOn = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsOn)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    [Fact]
    public void DisabledAndHiddenButtonsArePassedOver()
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b"), c = Radio("c"), d = Radio("d"), e = Radio("e");
        b.IsEnabled = false;
        c.IsVisible = false;
        d.IsTabStop = false;
        var focus = Arrange(Stack(a, b, c, d, e));
        a.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(e.IsFocused);
        Assert.Same(e, Checked(a, b, c, d, e));
    }

    [Fact]
    public void LeftAndRightSwapRightToLeft()
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b");
        var root = Stack(a, b);
        root.FlowDirection = FlowDirection.RightToLeft;
        SkUiCoreRadioButton coreA = CoreRadio(), coreB = CoreRadio();
        using var group = SkUiCoreRadioButtons.Group([coreA, coreB]);
        var core = new SkUiCoreVerticalStackLayout();
        core.Add(coreA);
        core.Add(coreB);
        root.Children.Add(new SkUiCoreHost().SetContent(core));
        var focus = Arrange(root);
        a.Focus();
        focus.KeyDown(SkUiKey.Left);
        Assert.True(b.IsFocused);
        focus.KeyDown(SkUiKey.Right);
        Assert.True(a.IsFocused);
        focus.KeyDown(SkUiKey.Down);
        Assert.True(b.IsFocused);
        coreA.Focus();
        focus.KeyDown(SkUiKey.Left);
        Assert.True(coreB.IsFocused);
    }

    [Theory]
    [InlineData(SkUiKeyModifiers.Control)]
    [InlineData(SkUiKeyModifiers.Alt)]
    [InlineData(SkUiKeyModifiers.Command)]
    public void AKeyWithACommandModifierIsLeftAlone(SkUiKeyModifiers modifier)
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b");
        var focus = Arrange(Stack(a, b));
        a.Focus();
        Assert.False(focus.KeyDown(SkUiKey.Down, modifier));
        Assert.True(a.IsFocused);
        Assert.Null(Checked(a, b));
    }

    [Fact]
    public void AButtonAloneScrollsThePageAndAMoveBringsTheNextIntoView()
    {
        SkUiRadioButton alone = Radio("alone"), a = Radio("a", Plan), b = Radio("b", Plan);
        var scroll = new SkUiScrollView { Content = Stack(alone, a, new SkUiBox { HeightRequest = 900 }, b) };
        _ = new ContentPage { Content = scroll };
        using var surface = new SkUiTestSurface(scroll, 300, 600);
        surface.Frame();
        var focus = scroll.FocusManager;
        alone.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.Equal(SkUiFocusManager.LineStep, scroll.ScrollY);
        Assert.False(alone.IsChecked);

        a.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(b.IsFocused);
        surface.Frame(0);
        surface.Frame(1000);
        Assert.Equal(390, scroll.ScrollY, 0.5); // its bottom (990) at the viewport's (600)
    }

    [Fact]
    public void CoreButtonsMoveInsideTheirGroupOnly()
    {
        SkUiCoreRadioButton a = CoreRadio(), b = CoreRadio(), c = CoreRadio();
        var stack = new SkUiCoreVerticalStackLayout();
        foreach (var radio in new[] { a, b, c })
            stack.Add(radio);
        var focus = Arrange(new SkUiCoreHost().SetContent(stack));
        a.Focus();
        Assert.False(focus.KeyDown(SkUiKey.Down)); // no group: nothing to move in, nothing to scroll
        Assert.Equal(3, focus.GetTabOrder().Count);

        var chosen = new List<SkUiCoreRadioButton>();
        var group = SkUiCoreRadioButtons.Group([a, b], chosen.Add);
        Assert.Equal([a, c], focus.GetTabOrder()); // the focused one stands for its group
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(b.IsFocused);
        Assert.Equal((false, true, false), (a.IsChecked, b.IsChecked, c.IsChecked));
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(b.IsFocused);
        Assert.Equal([b], chosen);

        // Grouped again with another before the old group ends: the newer group stays.
        var newer = SkUiCoreRadioButtons.Group([b, c]);
        group.Dispose();
        Assert.True(focus.KeyDown(SkUiKey.Down));
        Assert.True(c.IsFocused);
        newer.Dispose();
        Assert.False(focus.KeyDown(SkUiKey.Up));
        Assert.True(c.IsFocused);
    }

    [Fact]
    public void TabStopsOnceInAGroupWithACheckedButton()
    {
        SkUiButton before = Button("before"), after = Button("after");
        SkUiRadioButton a = Radio("a"), b = Radio("b"), c = Radio("c");
        b.IsChecked = true;
        var focus = Arrange(Stack(before, a, b, c, after));
        Assert.Equal([before, b, after], focus.GetTabOrder());
        before.Focus();
        focus.KeyDown(SkUiKey.Tab);
        Assert.True(b.IsFocused);
        focus.KeyDown(SkUiKey.Tab);
        Assert.True(after.IsFocused);
        focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift);
        Assert.True(b.IsFocused);

        // Focus on another button than the checked one (a click elsewhere, code): Tab leaves the group from there too.
        a.Focus();
        focus.KeyDown(SkUiKey.Tab);
        Assert.True(after.IsFocused);
        c.Focus();
        focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift);
        Assert.True(before.IsFocused);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // checked, but it takes no focus
    public void TabEntersAGroupWithoutACheckedButtonAtItsEnds(bool disabledChecked)
    {
        SkUiButton before = Button("before"), after = Button("after");
        SkUiRadioButton a = Radio("a"), b = Radio("b"), c = Radio("c"), disabled = Radio("d");
        disabled.IsChecked = disabledChecked;
        disabled.IsEnabled = false;
        var focus = Arrange(Stack(before, a, b, c, disabled, after));
        before.Focus();
        focus.KeyDown(SkUiKey.Tab);
        Assert.True(a.IsFocused);
        Assert.Equal(disabledChecked ? disabled : null, Checked(a, b, c, disabled)); // reached, not checked
        focus.KeyDown(SkUiKey.Tab);
        Assert.True(after.IsFocused);
        focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift);
        Assert.True(c.IsFocused);
        focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift);
        Assert.True(before.IsFocused);

        focus.KeyDown(SkUiKey.Tab);
        focus.KeyDown(SkUiKey.Space);
        Assert.Same(a, Checked(a, b, c, disabled));
    }

    [Fact]
    public void EachGroupIsAStopOfItsOwn()
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b"), x = Radio("x", Plan), y = Radio("y", Plan);
        a.IsChecked = true;
        y.IsChecked = true;
        var root = Stack(a, x, b, y);
        _ = new ContentPage { Content = root };
        Assert.Equal([a, y], Arrange(root).GetTabOrder());
    }

    [Fact]
    public void TabGoesRoundInAModalSheetWithOneStopForTheGroup()
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b"), behind = Radio("behind");
        var done = Button("Done");
        var sheet = new SkUiSheet { Content = Stack(a, b, done) };
        var root = new SkUiGrid { Children = { Stack(behind), sheet } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        sheet.IsOpen = true;
        for (var frame = 1; frame <= 120; frame++)
            surface.Frame(frame * 16);
        b.IsChecked = true;
        var focus = root.FocusManager;
        Assert.Equal([b, done], focus.GetTabOrder().Where(node => node is SkUiRadioButton || ReferenceEquals(node, done)));
        b.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Up));
        Assert.True(a.IsFocused);
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(done.IsFocused);
        for (var count = focus.GetTabOrder().Count; count > 1; count--)
            focus.KeyDown(SkUiKey.Tab);
        Assert.True(a.IsFocused); // round, past whatever else the sheet has
    }

    [Fact]
    public void NothingMovesWhileAccessibilityIsOff()
    {
        SkUiRadioButton a = Radio("a"), b = Radio("b");
        var focus = Arrange(Stack(a, b));
        a.Focus();
        try
        {
            SkUiAccessibility.IsEnabled = false;
            Assert.False(focus.KeyDown(SkUiKey.Down));
            Assert.Null(Checked(a, b));
        }
        finally
        {
            SkUiAccessibility.IsEnabled = true;
        }
    }
}
