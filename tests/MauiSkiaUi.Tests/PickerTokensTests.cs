using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Several choices shown as tokens in the field: layout and lines, the × and Backspace, disabled items, "+N", Core; drawn as input
/// chips (1.20 T1) with the look's chip metrics, and the obsolete token painters still honored.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PickerTokensTests : IDisposable
{
    private static readonly string[] Monkeys = ["Baboon", "Capuchin Monkey", "Blue Monkey", "Squirrel Monkey", "Golden Lion Tamarin", "Howler Monkey"];
    private static int _pointer = 7000;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly ISkUiPopupPresenter? _previous = SkUiPopups.Presenter;

    public PickerTokensTests() => SkUiPopups.Presenter = new RecordingPopupPresenter();

    public void Dispose()
    {
        SkUiPopups.Presenter = _previous;
        _font.Dispose();
        _ui.Dispose();
    }

    private static SkUiPicker Picker(params string[] chosen)
    {
        var picker = new SkUiPicker
        {
            ItemsSource = Monkeys, SelectionMode = SkUiSelectionMode.Multiple, SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens,
            FontFamily = SkUiTestHelpers.BundledFontFamily
        };
        foreach (var monkey in chosen)
            picker.SelectedItems.Add(monkey);
        return picker;
    }

    private static SkUiVerticalStackLayout Root(SkUiView view)
    {
        var stack = new SkUiVerticalStackLayout { Padding = new Thickness(10) };
        stack.Children.Add(view);
        SkUiTestHelpers.Arrange(stack, 360, 700);
        return stack;
    }

    private static void TapAt(SkUiView root, SkUiView view, Point point)
    {
        var bounds = SkUiDiagnostics.GetRootBounds(view)!.Value;
        var at = new Point(bounds.X + point.X, bounds.Y + point.Y);
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    [Fact]
    public void ChosenItemsAreTokensInTheOrderOfTheItems()
    {
        var picker = Picker("Howler Monkey", "Baboon");
        Root(picker);

        Assert.Equal(["Baboon", "Howler Monkey"], picker.TokenBoxes.Select(token => token.Text));
        Assert.All(picker.TokenBoxes, token => Assert.NotEqual(Rect.Zero, token.Remove));
    }

    [Fact]
    public void TheFieldGrowsByLines()
    {
        var picker = Picker("Baboon");
        var root = Root(picker);
        var oneLine = picker.Height;

        foreach (var monkey in Monkeys.Skip(1))
            picker.SelectedItems.Add(monkey);
        SkUiTestHelpers.Arrange(root, 360, 700);

        var tops = picker.TokenBoxes.Select(token => token.Bounds.Top).Distinct().Count();
        Assert.True(tops > 1);
        Assert.True(picker.Height > oneLine);
        Assert.All(picker.TokenBoxes, token => Assert.True(token.Bounds.Right <= picker.Width - SkUiLook.Current.PickerChevronWidth + 0.5));
    }

    [Fact]
    public void TokensBeyondTheLinesBecomeACount()
    {
        var picker = Picker(Monkeys);
        picker.MaxTokenLines = 1;
        Root(picker);

        var tokens = picker.TokenBoxes;
        Assert.Single(tokens.Select(token => token.Bounds.Top).Distinct());
        var more = tokens[^1];
        Assert.Equal($"+{Monkeys.Length - (tokens.Count - 1)}", more.Text);
        Assert.Equal(Rect.Zero, more.Remove); // "+N" has no ×
        Assert.Throws<ArgumentOutOfRangeException>(() => picker.SetMaxTokenLines(0));
    }

    [Fact]
    public void ATokensCrossRemovesItsItemWithoutOpening()
    {
        var picker = Picker("Baboon", "Blue Monkey");
        var root = Root(picker);
        var changes = 0;
        picker.SelectionChanged += (_, _) => changes++;

        var remove = picker.TokenBoxes[0].Remove;
        TapAt(root, picker, remove.Center);

        Assert.Equal(["Blue Monkey"], picker.SelectedItems.Cast<string>());
        Assert.Equal(1, changes);
        Assert.False(picker.IsOpen);

        // A tap on a token's text opens the list.
        TapAt(root, picker, new Point(picker.TokenBoxes[0].Bounds.Left + 12, picker.TokenBoxes[0].Bounds.Center.Y));
        Assert.True(picker.IsOpen);
    }

    [Fact]
    public void BackspaceRemovesTheLastToken()
    {
        var picker = Picker("Baboon", "Blue Monkey");
        var root = Root(picker);
        Assert.True(picker.Focus());

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Backspace));
        Assert.Equal(["Baboon"], picker.SelectedItems.Cast<string>());
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Backspace));
        Assert.Empty(picker.SelectedItems);
        Assert.False(root.FocusManager.KeyDown(SkUiKey.Backspace)); // nothing left
    }

    [Fact]
    public void ItemsThatCannotBeChosenHaveNoCross()
    {
        var picker = Picker("Baboon", "Blue Monkey");
        picker.ItemEnabledBinding = new Binding(".", converter: new NotBlue());
        var root = Root(picker);

        Assert.Equal(Rect.Zero, picker.TokenBoxes[1].Remove);
        Assert.True(picker.Focus());
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Backspace)); // Baboon, the last one that can be removed
        Assert.Equal(["Blue Monkey"], picker.SelectedItems.Cast<string>());
        Assert.False(root.FocusManager.KeyDown(SkUiKey.Backspace));
    }

    private sealed class NotBlue : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => !Equals(value, "Blue Monkey");

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }

    [Fact]
    public void TheCountIsTranslatable()
    {
        var original = SkUiStrings.Current;
        try
        {
            SkUiStrings.Current = new SkUiStrings { MoreTokensFormat = "i {0} więcej" };
            var picker = Picker(Monkeys);
            picker.MaxTokenLines = 1;
            Root(picker);
            Assert.StartsWith("i ", picker.TokenBoxes[^1].Text);
        }
        finally
        {
            SkUiStrings.Current = original;
        }
    }

    [Fact]
    public void TheCorePickerHasTokensToo()
    {
        var core = new SkUiCorePicker().SetItemsSource(Monkeys).SetSelectionMode(SkUiSelectionMode.Multiple)
            .SetSelectedItemsDisplay(SkUiSelectedItemsDisplay.Tokens).SetSelectedItems(["Baboon", "Howler Monkey"]);
        var host = new SkUiCoreHost().SetContent(core);
        var root = Root(host);

        Assert.Equal(["Baboon", "Howler Monkey"], core.TokenBoxes.Select(token => token.Text));
        TapAt(root, host, core.TokenBoxes[1].Remove.Center);
        Assert.Equal(["Baboon"], core.SelectedItems.Cast<string>());
    }

    private static List<SkUiChipPaint> PaintedChips(SkUiView view, SkUiLook look, int width = 360, int height = 200)
    {
        var chips = new List<SkUiChipPaint>();
        var previous = look.ChipPainter;
        look.ChipPainter = (_, chip) => chips.Add(chip);
        try
        {
            using var bitmap = new SKBitmap(width, height);
            using var canvas = new SKCanvas(bitmap);
            view.Paint(canvas);
        }
        finally
        {
            look.ChipPainter = previous;
        }
        return chips;
    }

    private static T WithLook<T>(SkUiLook look, Func<T> run)
    {
        var previous = SkUiLook.Current;
        SkUiLook.Current = look;
        try
        {
            return run();
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    [Fact]
    public void TokensAreDrawnAsInputChips()
    {
        var picker = Picker("Baboon", "Howler Monkey");
        Root(picker);

        var chips = PaintedChips(picker, SkUiLook.Current);

        Assert.Equal(2, chips.Count);
        for (var index = 0; index < chips.Count; index++)
        {
            var token = picker.TokenBoxes[index];
            var chip = chips[index];
            Assert.Equal(SkUiChipKind.Input, chip.Kind);
            Assert.False(chip.IsSelected);
            Assert.Equal(token.Bounds.Left, chip.Bounds.Left, 0.5);
            Assert.Equal(token.Bounds.Width, chip.Bounds.Width, 0.5);
            Assert.Equal(token.Bounds.Height, chip.Bounds.Height, 0.5);
            Assert.False(chip.RemoveBounds.IsEmpty);
            Assert.Equal(SkUiLook.Current.ChipIconSize, chip.RemoveBounds.Width, 0.5);
            // The × is drawn where a tap removes the token.
            Assert.True(token.Remove.Contains(new Point(chip.RemoveBounds.MidX, chip.RemoveBounds.MidY)));
        }
    }

    [Fact]
    public void TheCountIsAChipWithoutACross()
    {
        var picker = Picker(Monkeys);
        picker.MaxTokenLines = 1;
        Root(picker);

        var chips = PaintedChips(picker, SkUiLook.Current);

        Assert.Equal(picker.TokenBoxes.Count, chips.Count);
        Assert.True(chips[^1].RemoveBounds.IsEmpty);
        Assert.Equal(SkUiChipKind.Input, chips[^1].Kind);
    }

    public static TheoryData<string> Looks => ["Default", "Android", "Material3", "iOS", "Mac", "Windows"];

    private static SkUiLook LookNamed(string name) => name switch
    {
        "Android" => new AndroidSkUiLook(),
        "Material3" => new AndroidMaterial3SkUiLook(),
        "iOS" => new IosSkUiLook(),
        "Mac" => new MacSkUiLook(),
        "Windows" => new WindowsSkUiLook(),
        _ => new DefaultSkUiLook()
    };

    [Theory]
    [MemberData(nameof(Looks))]
    public void ATokenLooksLikeAnInputChipInEveryLook(string lookName)
    {
        var look = LookNamed(lookName);
        var (token, chip) = WithLook(look, () =>
        {
            var picker = Picker("Baboon");
            Root(picker);
            var inputChip = new SkUiChip { Text = "Baboon", Kind = SkUiChipKind.Input, FontFamily = SkUiTestHelpers.BundledFontFamily };
            Root(inputChip);
            return (PaintedChips(picker, look).Single(), PaintedChips(inputChip, look).Single());
        });

        Assert.Equal(chip.Fill, token.Fill);
        Assert.Equal(chip.Stroke, token.Stroke);
        Assert.Equal(chip.StrokeWidth, token.StrokeWidth);
        Assert.Equal(chip.Foreground, token.Foreground);
        Assert.Equal(chip.CornerRadii, token.CornerRadii);
        Assert.Equal(chip.RemoveBounds.Size, token.RemoveBounds.Size);
        // The × sits as far from the end as on the chip.
        Assert.Equal(chip.Bounds.Right - chip.RemoveBounds.Right, token.Bounds.Right - token.RemoveBounds.Right, 0.5);
    }

    private sealed class RoomyChipLook : DefaultSkUiLook
    {
        public override Thickness DefaultChipPadding => new(20, 7);
        public override float ChipIconSize => 24;
    }

    [Fact]
    public void ATokensRoomFollowsTheLooksChipMetrics()
    {
        var standard = Picker("Baboon");
        Root(standard);
        var before = standard.TokenBoxes[0].Bounds;

        var roomy = WithLook(new RoomyChipLook(), () =>
        {
            var picker = Picker("Baboon");
            Root(picker);
            return picker.TokenBoxes[0].Bounds;
        });

        var look = new DefaultSkUiLook();
        // Padding 20 instead of 12 on each side, a × of 24 instead of 18.
        Assert.Equal(before.Width + 2 * (20 - look.DefaultChipPadding.Left) + (24 - look.ChipIconSize), roomy.Width, 0.5);
        Assert.Equal(before.Height + 2 * (7 - look.DefaultChipPadding.Top), roomy.Height, 0.5);
    }

#pragma warning disable CS0618, CS0672 // the obsolete token painters, which must keep working until 2.0
    private sealed class OwnTokenLook : DefaultSkUiLook
    {
        public readonly List<SkUiPickerTokenPaint> Tokens = [];

        protected override void DrawPickerTokenCore(SKCanvas canvas, SkUiPickerTokenPaint token) => Tokens.Add(token);
    }

    [Fact]
    public void ALookThatDrawsItsOwnTokensStillDoes()
    {
        var look = new OwnTokenLook();
        var chips = WithLook(look, () =>
        {
            var picker = Picker(Monkeys);
            picker.MaxTokenLines = 1;
            Root(picker);
            return PaintedChips(picker, look);
        });

        Assert.Empty(chips);
        Assert.True(look.Tokens.Count > 1);
        Assert.All(look.Tokens[..^1], token => Assert.False(token.IsMore || token.RemoveBounds.IsEmpty));
        Assert.True(look.Tokens[^1].IsMore);
        Assert.True(look.Tokens[^1].RemoveBounds.IsEmpty);
    }

    [Fact]
    public void ATokenPainterStillDrawsTheTokens()
    {
        var look = new DefaultSkUiLook();
        var tokens = new List<SkUiPickerTokenPaint>();
        look.PickerTokenPainter = (_, token) => tokens.Add(token);
        var chips = WithLook(look, () =>
        {
            var picker = Picker("Baboon", "Blue Monkey");
            Root(picker);
            return PaintedChips(picker, look);
        });

        Assert.Empty(chips);
        Assert.Equal(2, tokens.Count);
    }

    [Fact]
    public void ATokenTheAppDrawsIsAChipToo()
    {
        var chips = new List<SkUiChipPaint>();
        var look = new DefaultSkUiLook { ChipPainter = (_, chip) => chips.Add(chip) };
        using var bitmap = new SKBitmap(80, 30);
        using var canvas = new SKCanvas(bitmap);

        look.DrawPickerToken(canvas, new SkUiPickerTokenPaint(new SKRect(0, 0, 60, 20), new SKRect(44, 0, 60, 20), SKColors.LightGray, SKColors.Black,
            true, true, false));

        var chip = Assert.Single(chips);
        Assert.Equal(new SKRect(0, 0, 60, 20), chip.Bounds);
        Assert.Equal(SKColors.LightGray, chip.Fill);
        Assert.Equal(new SKRect(44, 0, 60, 20), chip.RemoveBounds);
        Assert.True(chip.IsRemovePressed);
        Assert.Equal(SkUiChipKind.Input, chip.Kind);
    }
#pragma warning restore CS0618, CS0672

    [Fact]
    public void ThePressedCrossShowsItsPress()
    {
        var picker = Picker("Baboon", "Blue Monkey");
        var root = Root(picker);
        var bounds = SkUiDiagnostics.GetRootBounds(picker)!.Value;
        var remove = picker.TokenBoxes[1].Remove.Center;
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, new Point(bounds.X + remove.X, bounds.Y + remove.Y), TimeSpan.FromSeconds(1)));
        try
        {
            var chips = PaintedChips(picker, SkUiLook.Current);
            Assert.False(chips[0].IsRemovePressed);
            Assert.True(chips[1].IsRemovePressed);
            Assert.Equal(SkUiPressVisual.None, chips[1].Press); // a token takes no press of its own
        }
        finally
        {
            root.Touch(new(id, SkUiTouchAction.Cancelled, new Point(bounds.X + remove.X, bounds.Y + remove.Y), TimeSpan.FromSeconds(1.02)));
        }
    }

    [Fact]
    public void RightToLeftTokensHaveTheirCrossAtTheStart()
    {
        var picker = Picker("Baboon", "Blue Monkey");
        picker.FlowDirection = FlowDirection.RightToLeft;
        var root = Root(picker);

        var token = picker.TokenBoxes[0];
        Assert.True(token.Bounds.Right > picker.TokenBoxes[1].Bounds.Right); // the first token at the right
        Assert.Equal(token.Bounds.Left, token.Remove.Left, 0.5);
        var chip = PaintedChips(picker, SkUiLook.Current)[0];
        Assert.True(chip.RemoveBounds.MidX < chip.Bounds.MidX);

        TapAt(root, picker, token.Remove.Center);
        Assert.Equal(["Blue Monkey"], picker.SelectedItems.Cast<string>());
    }

    /// <summary>The tokens' texts and rectangles of a picker laid out new with <paramref name="setUp"/>: what a change has to end at.</summary>
    private static List<(string, Rect, Rect)> NewBoxes(Action<SkUiPicker> setUp)
    {
        var picker = Picker("Baboon", "Blue Monkey", "Capuchin Monkey");
        setUp(picker);
        Root(picker);
        return [.. picker.TokenBoxes];
    }

    [Fact]
    public void ShownTokensFollowTheFont()
    {
        // The field is as wide as before, so a layout kept by width alone had the chips of the old font ("Ba…").
        var picker = Picker("Baboon", "Blue Monkey", "Capuchin Monkey");
        picker.FontSize = 10;
        var root = Root(picker);
        var small = picker.TokenBoxes[0].Bounds;

        picker.FontSize = 24;
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.True(picker.TokenBoxes[0].Bounds.Width > small.Width);
        Assert.Equal(NewBoxes(other => other.FontSize = 24), picker.TokenBoxes);

        picker.CharacterSpacing = 3;
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.Equal(NewBoxes(other => { other.FontSize = 24; other.CharacterSpacing = 3; }), picker.TokenBoxes);
    }

    [Fact]
    public void ShownTokensFollowTheDirection()
    {
        var picker = Picker("Baboon", "Blue Monkey", "Capuchin Monkey");
        var root = Root(picker);
        var leftToRight = picker.TokenBoxes.ToList();

        picker.FlowDirection = FlowDirection.RightToLeft;
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.Equal(NewBoxes(other => other.FlowDirection = FlowDirection.RightToLeft), picker.TokenBoxes);
        Assert.True(picker.TokenBoxes[0].Bounds.Left > leftToRight[0].Bounds.Left); // from the right edge

        picker.FlowDirection = FlowDirection.LeftToRight;
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.Equal(leftToRight, picker.TokenBoxes);
    }

    [Fact]
    public void ShownCoreTokensFollowTheFont()
    {
        var core = new SkUiCorePicker().SetItemsSource(Monkeys).SetSelectionMode(SkUiSelectionMode.Multiple)
            .SetSelectedItemsDisplay(SkUiSelectedItemsDisplay.Tokens).SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetFontSize(10)
            .SetSelectedItems(["Baboon", "Howler Monkey"]);
        var root = Root(new SkUiCoreHost().SetContent(core));
        var small = core.TokenBoxes[0].Bounds;

        core.SetFontSize(24);
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.True(core.TokenBoxes[0].Bounds.Width > small.Width);
    }
}
