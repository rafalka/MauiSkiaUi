using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A text field's floating <c>Label</c> and its character counter (1.22 B1, docs/design/FieldLabel.md) on both layers: where the label
/// rests and where it is raised per style and look, the field's constant height, the border's opening, hits and the caret under it,
/// the counter's room and limit, and what screen readers read.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class FieldLabelTests : IDisposable
{
    private const float Width = 300;
    private const double Tolerance = 0.01;
    private const float GapSpacing = 4;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public FieldLabelTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
        _ui.Dispose();
    }

    private static T Arranged<T>(T field, double width = Width) where T : SkUiInputView
    {
        field.FontFamily = SkUiTestHelpers.BundledFontFamily;
        _ = new SkUiVerticalStackLayout { Children = { field } };
        Arrange(field, width);
        return field;
    }

    private static SkUiView Arrange(SkUiView field, double width = Width)
    {
        var root = (SkUiView)field.Parent;
        SkUiTestHelpers.Arrange(root, width, 600);
        return root;
    }

    private static SKRect LabelOf(SkUiInputView field) => field.Model.LabelBounds((float)field.Width, (float)field.Height);

    private static Rect Text(SkUiInputView field) => field.Model.GetTextBounds();

    private static void Type(SkUiView root, string text)
    {
        foreach (var character in text)
            root.FocusManager.KeyDown(SkUiKey.Character, character: character);
    }

    public static TheoryData<string, SkUiTextFieldStyle> LooksAndStyles()
    {
        var data = new TheoryData<string, SkUiTextFieldStyle>();
        foreach (var look in (string[])["Default", "Ios", "Android", "Material3", "Windows"])
            foreach (var style in Enum.GetValues<SkUiTextFieldStyle>())
                data.Add(look, style);
        return data;
    }

    private static SkUiLook Look(string name) => name switch
    {
        "Ios" => new IosSkUiLook(),
        "Android" => new AndroidSkUiLook(),
        "Material3" => new AndroidMaterial3SkUiLook(),
        "Windows" => new WindowsSkUiLook(),
        _ => new DefaultSkUiLook()
    };

    [Theory]
    [MemberData(nameof(LooksAndStyles))]
    public void TheFieldKeepsItsHeightAndItsValuesPlaceAsTheLabelMoves(string look, SkUiTextFieldStyle style)
    {
        var entry = Arranged(new SkUiEntry { Look = Look(look), FieldStyle = style, Label = "Phone", Placeholder = "+41" });
        var (height, text, rest) = (entry.Height, Text(entry), LabelOf(entry));
        Assert.Equal(0, entry.Model.LabelRaise);

        Assert.True(entry.Focus());
        Arrange(entry);
        Assert.Equal(1, entry.Model.LabelRaise);
        var raised = LabelOf(entry);
        Assert.Equal((height, text), (entry.Height, Text(entry)));
        Assert.Equal(rest.Height * 0.75, raised.Height, 2);
        Assert.Equal(rest.Width * 0.75, raised.Width, 2);
        Assert.True(raised.Top >= 0 && raised.Top < rest.Top);

        // With text it stays up without focus; emptied, it comes back.
        entry.Text = "1";
        entry.Unfocus();
        Arrange(entry);
        Assert.Equal((height, raised), (entry.Height, LabelOf(entry)));
        entry.Text = string.Empty;
        Arrange(entry);
        Assert.Equal((height, rest), (entry.Height, LabelOf(entry)));
    }

    [Theory]
    [MemberData(nameof(LooksAndStyles))]
    public void TheRaisedLabelIsOnAnOutlinesBorderAndInsideTheOtherStyles(string name, SkUiTextFieldStyle style)
    {
        var look = Look(name);
        var entry = Arranged(new SkUiEntry { Look = look, FieldStyle = style, Label = "Phone", Text = "1" });
        SkUiTextFieldPaint? drawn = null;
        look.TextFieldPainter = (_, paint) => drawn = paint;
        using var recorder = new SKPictureRecorder();
        entry.Paint(recorder.BeginRecording(new SKRect(0, 0, Width, 200)));
        var label = LabelOf(entry);
        var field = drawn!.Value;
        // An unset style is the look's: an outline in these looks but Material 3 (filled) and Windows (text box).
        if (look.GetTextFieldLabelPlacement(style) == SkUiFieldLabelPlacement.OnBorder)
        {
            Assert.True(style is SkUiTextFieldStyle.Outline or SkUiTextFieldStyle.Default);
            Assert.Equal(label.MidY, field.Bounds.Top, Tolerance);
            Assert.Equal(0, label.Top, Tolerance);
            Assert.Equal((label.Left - GapSpacing, label.Right + GapSpacing), (field.LabelGap.Left, field.LabelGap.Right));
            // The label's lower half does not reach the value.
            Assert.True(label.Bottom <= Text(entry).Top + Tolerance);
        }
        else
        {
            Assert.NotEqual(SkUiTextFieldStyle.Outline, style);
            Assert.Equal(0, field.Bounds.Top);
            Assert.True(field.LabelGap.IsEmpty);
            Assert.Equal(Text(entry).Top, label.Bottom, Tolerance);
            Assert.Equal(Text(entry).Left, label.Left, Tolerance);
        }
    }

    [Fact]
    public void AFieldWithoutALabelIsAsBeforeAndMakesNothingForIt()
    {
        var entry = Arranged(new SkUiEntry { Text = "1" });
        Assert.Equal(SkUiLook.Current.DefaultTextFieldMinimumHeight, entry.Height, Tolerance);
        using var recorder = new SKPictureRecorder();
        entry.Paint(recorder.BeginRecording(new SKRect(0, 0, Width, 200)));
        Assert.Equal((false, false), entry.Model.HasLabelLayouts);
        // Taken away again, the field is as without one.
        entry.Label = "Phone";
        entry.ShowsCharacterCount = true;
        Arrange(entry);
        Assert.True(entry.Height > SkUiLook.Current.DefaultTextFieldMinimumHeight + 10);
        entry.Label = null;
        entry.ShowsCharacterCount = false;
        Arrange(entry);
        Assert.Equal(SkUiLook.Current.DefaultTextFieldMinimumHeight, entry.Height, Tolerance);
        Assert.Equal(0, Text(entry).Top - SkUiLook.Current.TextFieldPadding.Top, Tolerance);
    }

    [Fact]
    public void AlwaysKeepsTheLabelUpAndThePlaceholderShown()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Placeholder = "+41", LabelMode = SkUiFieldLabelMode.Always });
        Assert.Equal(1, entry.Model.LabelRaise);
        entry.LabelMode = SkUiFieldLabelMode.Auto;
        Assert.Equal(0, entry.Model.LabelRaise);
    }

    [Fact]
    public void ThePlaceholderShowsOnlyUnderARaisedLabel()
    {
        var entry = Arranged(new SkUiEntry { Label = "L", Placeholder = "WWWWWWWW", PlaceholderColor = Colors.Red });
        int Red()
        {
            using var bitmap = new SKBitmap((int)Width, 80);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            entry.Paint(canvas);
            return bitmap.Pixels.Count(static pixel => pixel is { Red: > 200, Green: < 100, Blue: < 100 });
        }
        Assert.Equal(0, Red());
        entry.Focus();
        Assert.True(Red() > 50);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(20)]
    [InlineData(100)] // a pill: more than half the field
    public void TheBorderIsOpenAroundTheRaisedLabelOnly(int cornerRadius)
    {
        var entry = Arranged(new SkUiEntry { Label = "iiiiiiiiii", LabelColor = Colors.Transparent, BorderColor = Colors.Black, CornerRadius = cornerRadius });
        int Line()
        {
            using var bitmap = new SKBitmap((int)Width, 80);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            entry.Paint(canvas);
            var y = (int)Math.Round(LabelRoom(entry) + 0.5);
            return Enumerable.Range(0, (int)Width).Count(x => Enumerable.Range(y - 1, 3).Any(row => bitmap.GetPixel(x, row).Red < 200));
        }
        var closed = Line();
        Assert.True(closed > Width - 20 - 2 * Math.Min(cornerRadius, 22));
        entry.Text = " ";
        var label = LabelOf(entry);
        Assert.Equal(closed - label.Width - 2 * GapSpacing, Line(), 2.0);

        static double LabelRoom(SkUiEntry entry) => Text(entry).Top - SkUiLook.Current.TextFieldPadding.Top;
    }

    [Theory]
    [InlineData(SkUiTextFieldStyle.Outline)]
    [InlineData(SkUiTextFieldStyle.Filled)]
    public void InRightToLeftTheLabelIsMirrored(SkUiTextFieldStyle style)
    {
        SkUiEntry Entry(FlowDirection direction) => Arranged(new SkUiEntry
        {
            Label = "Phone", FieldStyle = style, FlowDirection = direction, LeadingView = new SkUiLabel { Text = "@" }, ShowsCharacterCount = true
        });
        var (left, right) = (Entry(FlowDirection.LeftToRight), Entry(FlowDirection.RightToLeft));
        for (var raised = 0; raised < 2; raised++)
        {
            var (a, b) = (LabelOf(left), LabelOf(right));
            Assert.Equal(a.Left, Width - b.Right, Tolerance);
            Assert.Equal(a.Top, b.Top, Tolerance);
            left.Text = right.Text = "1";
        }
        // On the border it starts at the field's padding, past the leading view; inside, at the value's start.
        var start = LabelOf(left).Left;
        Assert.Equal(style == SkUiTextFieldStyle.Outline ? SkUiLook.Current.TextFieldPadding.Left : Text(left).Left, start, Tolerance);
        // The counter is drawn at each end side.
        Assert.InRange(CounterInk(left).Left, Width / 2, Width);
        Assert.InRange(CounterInk(right).Right, 1, Width / 2);
    }

    private static SKRectI CounterInk(SkUiInputView field)
    {
        using var bitmap = new SKBitmap((int)Width, (int)Math.Ceiling(field.Height));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        field.Paint(canvas);
        var ink = SKRectI.Empty;
        for (var y = (int)(Text(field).Bottom + SkUiLook.Current.TextFieldPadding.Bottom) + 3; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).Red < 220)
                    ink = ink.IsEmpty ? new SKRectI(x, y, x + 1, y + 1) : SKRectI.Union(ink, new SKRectI(x, y, x + 1, y + 1));
        return ink;
    }

    [Fact]
    public void TheCounterReadsInTheSameOrderInRightToLeft()
    {
        // "1 / 88": most of the ink is the 88's, at the right in both directions.
        foreach (var direction in (FlowDirection[])[FlowDirection.LeftToRight, FlowDirection.RightToLeft])
        {
            var entry = Arranged(new SkUiEntry { Text = "1", MaxLength = 88, ShowsCharacterCount = true, FlowDirection = direction });
            var ink = CounterInk(entry);
            using var bitmap = new SKBitmap(ink.Width, ink.Height);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            canvas.Translate(-ink.Left, -ink.Top);
            entry.Paint(canvas);
            var dark = Enumerable.Range(0, ink.Width).Select(x => Enumerable.Range(0, ink.Height).Sum(y => 255 - bitmap.GetPixel(x, y).Red)).ToArray();
            Assert.True(dark.Take(ink.Width / 2).Sum() < dark.Skip(ink.Width / 2).Sum(), $"{direction}");
        }
    }

    [Fact]
    public void AnEditorsLeadingViewStaysBesideItsFirstLineUnderALabel()
    {
        foreach (var style in (SkUiTextFieldStyle[])[SkUiTextFieldStyle.Outline, SkUiTextFieldStyle.Filled])
        {
            double Offset(string? label)
            {
                var icon = new SkUiBox { WidthRequest = 10, HeightRequest = 10 };
                var editor = Arranged(new SkUiEditor { Label = label, Text = "1", FieldStyle = style, LeadingView = icon, TextPadding = new Thickness(8, 2) });
                return icon.Frame.Top - Text(editor).Top;
            }
            Assert.Equal(Offset(null), Offset("Notes"), Tolerance);
        }
    }

    [Fact]
    public void ALongLabelIsTruncatedInsideTheField()
    {
        var entry = Arranged(new SkUiEntry { Label = string.Join(' ', Enumerable.Repeat("label", 30)) });
        var padding = SkUiLook.Current.TextFieldPadding;
        Assert.Equal(Width - padding.Right, LabelOf(entry).Right, Tolerance);
        entry.Text = "1";
        Assert.Equal(Width - padding.Right, LabelOf(entry).Right, Tolerance);
    }

    [Fact]
    public void APillsLabelStartsPastItsCorner()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Text = "1", CornerRadius = 100 });
        var chrome = entry.Height - LabelOf(entry).Height / 2;
        Assert.Equal(chrome / 2 + GapSpacing, LabelOf(entry).Left, Tolerance);
    }

    [Theory]
    [InlineData(SkUiTextFieldStyle.Outline, 26)]
    [InlineData(SkUiTextFieldStyle.Filled, 26)]
    [InlineData(SkUiTextFieldStyle.Filled, 34)]
    public void AFixedHeightTooShortForBothKeepsTheValuesLine(SkUiTextFieldStyle style, double height)
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Text = "1", FieldStyle = style, HeightRequest = height, MinimumHeightRequest = 0 });
        Assert.Equal(height, entry.Height, Tolerance);
        Assert.InRange(LabelOf(entry).Top, 0, height);
        var caret = entry.Model.GetCaretBounds(0);
        Assert.InRange(caret.Top, 0, height);
        Assert.InRange(caret.Bottom, 0, height + Tolerance);
    }

    [Fact]
    public void AnEditorsLabelRestsOnItsFirstLineAndItsTextStaysBelowARaisedOne()
    {
        foreach (var style in (SkUiTextFieldStyle[])[SkUiTextFieldStyle.Outline, SkUiTextFieldStyle.Filled])
        {
            var editor = Arranged(new SkUiEditor { Label = "Notes", FieldStyle = style, HeightRequest = 90, Look = new IosSkUiLook() });
            Assert.Equal(Text(editor).Top, LabelOf(editor).Top, Tolerance);
            editor.Text = string.Join('\n', Enumerable.Range(0, 20));
            editor.Focus();
            editor.CursorPosition = editor.Text.Length;
            Arrange(editor);
            Assert.True(editor.Model.GetCaretBounds(0).Top < 0); // scrolled
            Assert.True(LabelOf(editor).Bottom <= Text(editor).Top + Tolerance);
        }
    }

    [Fact]
    public void APressOnTheRaisedLabelFocusesTheField()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Text = "1", HelperText = "help" });
        var root = (SkUiView)entry.Parent;
        var label = LabelOf(entry);
        var point = new Point(label.MidX, label.Top + 1);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, point, TimeSpan.Zero, Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, point, TimeSpan.FromMilliseconds(50), Device: SkUiPointerDevice.Mouse));
        Assert.True(entry.IsFocused);
    }

    [Fact]
    public void APressFindsTheTextWithTheFieldsOwnLook()
    {
        // The app's look puts the label on the border, this field's inside, where the value is lower.
        var entry = Arranged(new SkUiEntry { Look = new WindowsSkUiLook(), Label = "Phone", Text = "1" });
        Assert.Equal(SkUiFieldLabelPlacement.OnBorder, SkUiLook.Current.GetTextFieldLabelPlacement(SkUiTextFieldStyle.Default));
        Assert.Equal(LabelOf(entry).Bottom, Text(entry).Top, Tolerance);
        Assert.Equal(new WindowsSkUiLook().TextFieldPadding.Left, Text(entry).Left, Tolerance);
    }

    [Fact]
    public void ANumericEntrysSplitButtonsStayInTheFieldUnderTheLabel()
    {
        foreach (var orientation in (StackOrientation[])[StackOrientation.Horizontal, StackOrientation.Vertical])
            foreach (var style in (SkUiTextFieldStyle[])[SkUiTextFieldStyle.Outline, SkUiTextFieldStyle.Filled])
            {
                var entry = Arranged(new SkUiNumericEntry
                {
                    Label = "Amount", Value = 5, FieldStyle = style, ButtonPlacement = SkUiStepButtonPlacement.Split, ButtonOrientation = orientation
                });
                var (decrement, increment) = entry.Model.StepButtonBounds();
                var label = LabelOf(entry);
                var above = style == SkUiTextFieldStyle.Outline ? label.MidY : 0;
                Assert.Equal(above, increment.Top, Tolerance);
                Assert.Equal(entry.Height, decrement.Bottom, Tolerance);
                if (style == SkUiTextFieldStyle.Filled)
                    Assert.False(label.IntersectsWith(increment) || label.IntersectsWith(decrement));
            }
    }

    [Fact]
    public void TheLabelMovesWithItsTransitionAndTheBorderOpensWithIt()
    {
        var entry = new SkUiEntry { Label = "Phone", FontFamily = SkUiTestHelpers.BundledFontFamily };
        using var surface = new SkUiTestSurface(new SkUiVerticalStackLayout { Children = { entry } }, (int)Width, 200);
        surface.Frame(0);
        var rest = LabelOf(entry);
        entry.Text = "1";
        surface.Root.AnimationClock.Tick(TimeSpan.Zero);
        surface.Root.AnimationClock.Tick(TimeSpan.FromMilliseconds(60));
        Assert.InRange(entry.Model.LabelRaise, 0.05, 0.95);
        var moving = LabelOf(entry);
        surface.Frame(60);
        surface.Root.AnimationClock.Tick(TimeSpan.FromMilliseconds(500));
        Assert.Equal(1, entry.Model.LabelRaise);
        var raised = LabelOf(entry);
        Assert.InRange(moving.Top, raised.Top, rest.Top);
        Assert.InRange(moving.Height, raised.Height, rest.Height);
    }

    [Fact]
    public void TheStyleMovesTheLabelAndMeasuresTheFieldAgain()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Text = "1" });
        Assert.Equal(0, LabelOf(entry).Top, Tolerance);
        entry.FieldStyle = SkUiTextFieldStyle.Filled;
        Arrange(entry);
        Assert.Equal(SkUiLook.Current.TextFieldLabelPadding.Top, LabelOf(entry).Top, Tolerance);
        Assert.Equal(Text(entry).Top, LabelOf(entry).Bottom, Tolerance);
    }

    [Fact]
    public void AnOutlineWithoutItsLineHasTheLabelInside()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Text = "1", FillColor = Colors.LightGray });
        Assert.Equal(0, LabelOf(entry).Top, Tolerance);
        entry.BorderWidth = 0;
        Arrange(entry);
        Assert.Equal(SkUiLook.Current.TextFieldLabelPadding.Top, LabelOf(entry).Top, Tolerance);
        Assert.Equal(Text(entry).Top, LabelOf(entry).Bottom, Tolerance);
        var core = new SkUiCoreEntry().SetLabel("Phone");
        core.SetText("1").SetBorderWidth(0);
        Assert.Equal(SkUiLook.Current.TextFieldLabelPadding.Top, core.Model.LabelBounds(Width, 60).Top, Tolerance);
    }

    [Fact]
    public void TheCounterCountsWhatTheLimitCounts()
    {
        var entry = Arranged(new SkUiEntry { ShowsCharacterCount = true });
        Assert.Equal("0", entry.Model.CounterText);
        entry.Text = "a😀";
        Assert.Equal("3", entry.Model.CounterText);
        entry.MaxLength = 5;
        Assert.Equal("3 / 5", entry.Model.CounterText);
        entry.Focus();
        Type((SkUiView)entry.Parent, "xyz");
        Assert.Equal("5 / 5", entry.Model.CounterText);
        Assert.Equal(5, entry.Text.Length);
        // A lower limit cuts the text, and the counter follows.
        entry.MaxLength = 1;
        Assert.Equal("1 / 1", entry.Model.CounterText);
    }

    [Fact]
    public void TheCounterHasItsLineWithoutAMessageAndTheMessageWrapsBesideIt()
    {
        var entry = Arranged(new SkUiEntry());
        var field = entry.Height;
        entry.HelperText = "x";
        Arrange(entry);
        var line = entry.Height - field;
        entry.HelperText = null;
        entry.ShowsCharacterCount = true;
        entry.MaxLength = 100;
        Arrange(entry);
        Assert.Equal(field + line, entry.Height, Tolerance);
        var ink = CounterInk(entry);
        Assert.InRange(ink.Right, Width - SkUiLook.Current.TextFieldPadding.Right - 3, Width - SkUiLook.Current.TextFieldPadding.Right + 1);
        // A message as wide as the field fits its line without the counter, and wraps beside it.
        entry.HelperText = new string('m', 8) + " " + new string('m', 26);
        Arrange(entry);
        Assert.True(entry.Height > field + line + 5);
        entry.ShowsCharacterCount = false;
        Arrange(entry);
        Assert.Equal(field + line, entry.Height, Tolerance);
    }

    [Fact]
    public void TypingNeverWrapsTheMessageAnew()
    {
        var entry = Arranged(new SkUiEntry { ShowsCharacterCount = true, MaxLength = 100, HelperText = "A message that takes two lines beside its counter" });
        entry.Focus();
        var (height, message) = (entry.Height, entry.Model.GetTextBounds());
        for (var count = 0; count < 100; count++)
        {
            Type((SkUiView)entry.Parent, "x");
            Arrange(entry);
            Assert.Equal((height, message), (entry.Height, entry.Model.GetTextBounds()));
        }
        Assert.Equal("100 / 100", entry.Model.CounterText);
    }

    [Fact]
    public void AnEditorsCounterWithoutALimitTakesRoomForAFourthDigit()
    {
        // The widest message that fits one line beside three digits: the fourth wraps it, which only a new measure shows.
        var editor = Arranged(new SkUiEditor { ShowsCharacterCount = true, Text = new string('x', 999), HeightRequest = -1 });
        var root = (SkUiView)editor.Parent;
        var plain = editor.Height;
        var length = 0;
        do
        {
            editor.HelperText = new string('m', ++length) + " m";
            Arrange(editor);
        } while (editor.Height <= plain + Tolerance);
        editor.HelperText = new string('m', length - 1) + " m";
        Arrange(editor);
        Assert.Equal(plain, editor.Height, Tolerance);
        editor.Focus();
        editor.CursorPosition = 999;
        Type(root, "x");
        Arrange(editor);
        Assert.Equal("1000", editor.Model.CounterText);
        Assert.True(editor.Height > plain + 5);
    }

    [Fact]
    public void ACounterTakesChangedTextsAtOnce()
    {
        var entry = Arranged(new SkUiEntry { Text = "1", MaxLength = 88, ShowsCharacterCount = true, HelperText = "Twenty letters or so" });
        var (height, count) = (entry.Height, CounterInk(entry));
        var strings = SkUiStrings.Current;
        try
        {
            SkUiStrings.Current = new SkUiStrings { CharacterCountFormat = "{0} characters of {1}" };
            Arrange(entry);
            Assert.Equal("1 characters of 88", entry.Model.CounterText);
            Assert.True(entry.Height > height + 5);
            Assert.NotEqual(count, CounterInk(entry));
        }
        finally
        {
            SkUiStrings.Current = strings;
        }
    }

    [Fact]
    public void ScreenReadersReadTheLabelThePlaceholderAndTheCount()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Placeholder = "+41", HelperText = "Mobile", ShowsCharacterCount = true });
        var root = (SkUiView)entry.Parent;
        SkUiSemanticsNode Node() => SkUiSemanticsTree.Build(root).Find(entry)!;
        Assert.Equal(("Phone", "Mobile, 0 characters"), (Node().Label, Node().Hint));
        entry.Focus();
        Assert.Equal("Mobile, 0 characters, +41", Node().Hint);
        SemanticProperties.SetHint(entry, "With the country code");
        Assert.Equal("Mobile, 0 characters, With the country code", Node().Hint);
        SemanticProperties.SetHint(entry, null);
        // TalkBack's hint of an EditText, the only one Android has for a field.
        Assert.Equal("Phone, Mobile, 0 characters, +41", Node().TextField!.Value.HintText(Node().Label));
        entry.HasError = true;
        entry.ErrorText = "Required";
        Assert.Equal("Phone, 0 characters, +41", Node().TextField!.Value.HintText(Node().Label));
        entry.HasError = false;
        entry.MaxLength = 10;
        entry.Text = "12";
        Assert.Equal("Phone, Mobile, 2 of 10 characters", Node().TextField!.Value.HintText(Node().Label));
        Assert.Equal(("Phone", "Mobile, 2 of 10 characters"), (Node().Label, Node().Hint));
        Assert.Equal("Mobile", Node().TextField!.Value.Message);
        entry.Label = null;
        Assert.Equal("+41", Node().Label);
    }

    [Fact]
    public void TheLimitIsAnnouncedOnceWhenTheUserReachesIt()
    {
        var entry = Arranged(new SkUiEntry { ShowsCharacterCount = true, MaxLength = 3 });
        var root = (SkUiView)entry.Parent;
        var owner = new SkUiSemanticsOwner(root);
        var read = new List<string>();
        owner.Announcement += (_, text, _) => read.Add(text);
        entry.Text = "123"; // the app's text is not announced
        entry.Text = "1";
        entry.Focus();
        entry.CursorPosition = 1;
        Type(root, "2");
        Assert.Empty(read);
        Type(root, "3456");
        Assert.Equal(["3 of 3 characters"], read);
    }

    [Fact]
    public void TheCoreFieldsHaveTheSameLabelAndCounter()
    {
        var entry = Arranged(new SkUiEntry { Label = "Phone", Placeholder = "+41", ShowsCharacterCount = true, MaxLength = 20, Text = "12" });
        var core = new SkUiCoreEntry().SetLabel("Phone").SetShowsCharacterCount(true);
        core.SetPlaceholder("+41").SetMaxLength(20).SetText("12").SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        var editor = new SkUiCoreEditor().SetLabel("Notes").SetLabelMode(SkUiFieldLabelMode.Always).SetLabelColor(Colors.Red).SetShowsCharacterCount(true);
        var host = new SkUiCoreHost();
        var stack = new SkUiCoreVerticalStackLayout();
        stack.Add(core);
        stack.Add(editor);
        host.SetContent(stack);
        SkUiTestHelpers.Arrange(new SkUiVerticalStackLayout { Children = { host } }, Width, 400);
        Assert.Equal(entry.Height, core.Frame.Height, Tolerance);
        Assert.Equal(LabelOf(entry), core.Model.LabelBounds(Width, (float)core.Frame.Height));
        Assert.Equal("2 / 20", core.Model.CounterText);
        Assert.Equal(("Notes", SkUiFieldLabelMode.Always, Colors.Red, true), (editor.Label, editor.LabelMode, editor.LabelColor, editor.ShowsCharacterCount));
        Assert.Equal(1, editor.Model.LabelRaise);
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetLabelMode((SkUiFieldLabelMode)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiEditor().SetLabelMode((SkUiFieldLabelMode)9));
    }
}
