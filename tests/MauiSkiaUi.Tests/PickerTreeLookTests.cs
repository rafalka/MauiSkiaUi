using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Pickers in a tree with a look of its own (<c>Look</c> on the picker or a parent), on both layers: presses, screen readers and the
/// field's views use the sizes the field is drawn with, not the app's look's.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PickerTreeLookTests : IDisposable
{
    private const double Tolerance = 0.5;
    private static readonly string[] Monkeys = ["Baboon", "Capuchin Monkey", "Blue Monkey"];
    private static int _pointer = 9500;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly ISkUiPopupPresenter? _previous = SkUiPopups.Presenter;

    public PickerTreeLookTests() => SkUiPopups.Presenter = new RecordingPopupPresenter();

    public void Dispose()
    {
        SkUiPopups.Presenter = _previous;
        _font.Dispose();
        _ui.Dispose();
    }

    /// <summary>Larger picker and chip sizes than the app's look, and where it drew the buttons (field coordinates).</summary>
    private sealed class WideLook : DefaultSkUiLook
    {
        public SKRect ClearButton;
        public readonly List<SKRect> Crosses = [];
        public double ChipPadding = 24;

        public override double PickerChevronWidth => 80;
        public override double PickerClearButtonWidth => 40;
        public override Thickness PickerFieldPadding => new(40, 8);
        public override Thickness DefaultChipPadding => new(ChipPadding, 8);
        public override double TextFieldAdornmentSpacing => 20;

        protected override void DrawPickerClearButtonCore(SKCanvas canvas, SkUiClearButtonPaint button) => ClearButton = button.Bounds;

        protected override void DrawChipCore(SKCanvas canvas, SkUiChipPaint chip) => Crosses.Add(chip.RemoveBounds);
    }

    /// <summary>A picker of either layer, laid out and drawn in a tree with <see cref="WideLook"/>.</summary>
    private sealed class Field
    {
        private readonly SkUiVerticalStackLayout _root = new() { Padding = new Thickness(10, 20) };
        private readonly SkUiView _view;
        private readonly SkUiPicker? _picker;
        private readonly SkUiCorePicker? _core;

        public WideLook Look { get; private set; } = new();

        public Field(bool core, bool onParent, bool tokens)
        {
            if (core)
            {
                _core = new SkUiCorePicker().SetItemsSource(Monkeys);
                _core.SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetIsClearButtonVisible(!tokens);
                _view = new SkUiCoreHost().SetContent(_core);
                if (tokens)
                    _core.SetSelectionMode(SkUiSelectionMode.Multiple).SetSelectedItemsDisplay(SkUiSelectedItemsDisplay.Tokens).SetSelectedItems(Monkeys[..2]);
                else
                    _core.SetSelectedIndex(1);
                if (!onParent)
                    _core.SetLook(Look);
            }
            else
            {
                _view = _picker = new SkUiPicker { ItemsSource = Monkeys, FontFamily = SkUiTestHelpers.BundledFontFamily, IsClearButtonVisible = !tokens };
                if (tokens)
                {
                    _picker.SelectionMode = SkUiSelectionMode.Multiple;
                    _picker.SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens;
                    foreach (var monkey in Monkeys[..2])
                        _picker.SelectedItems.Add(monkey);
                }
                else
                {
                    _picker.SelectedIndex = 1;
                }
                if (!onParent)
                    _picker.Look = Look;
            }
            if (onParent)
                _root.Look = Look;
            _root.Children.Add(_view);
            Draw();
        }

        public int SelectedIndex => _core?.SelectedIndex ?? _picker!.SelectedIndex;
        public bool IsOpen => _core?.IsOpen ?? _picker!.IsOpen;
        public IEnumerable<string> Selected => _core is not null ? _core.SelectedItems.Cast<string>() : _picker!.SelectedItems.Cast<string>();
        public Size Size => _view.Frame.Size;

        public void Draw()
        {
            SkUiTestHelpers.Arrange(_root, 400, 700);
            Look.Crosses.Clear();
            using var bitmap = new SKBitmap(400, 700);
            using var canvas = new SKCanvas(bitmap);
            _root.Paint(canvas);
        }

        /// <summary>Another look on the parent, whose chips have more room around their text; the field's own sizes stay.</summary>
        public void ChangeLook()
        {
            _root.Look = Look = new WideLook { ChipPadding = 60 };
            Draw();
        }

        /// <summary>A tap at a point of the field (its coordinates).</summary>
        public void TapAt(double x, double y)
        {
            var bounds = SkUiDiagnostics.GetRootBounds(_view)!.Value;
            var at = new Point(bounds.X + x, bounds.Y + y);
            var id = ++_pointer;
            _root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
            _root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
        }

        /// <summary>The clear button's element for screen readers, in field coordinates.</summary>
        public Rect ClearButtonElement()
        {
            var bounds = SkUiDiagnostics.GetRootBounds(_view)!.Value;
            var element = SkUiSemanticsTree.Build(_root).Flatten().Single(element => element.Label == SkUiStrings.Current.ClearText).Bounds;
            return element.Offset(-bounds.X, -bounds.Y);
        }
    }

    public static TheoryData<bool, bool> Trees => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    [Theory]
    [MemberData(nameof(Trees))]
    public void ATapOnTheDrawnClearButtonClears(bool core, bool onParent)
    {
        var field = new Field(core, onParent, tokens: false);
        var drawn = field.Look.ClearButton;
        Assert.Equal(field.Size.Width - 120, drawn.Left, Tolerance);

        field.TapAt(drawn.Left + 2, drawn.MidY);

        Assert.Equal(-1, field.SelectedIndex);
        Assert.False(field.IsOpen);
    }

    [Theory]
    [MemberData(nameof(Trees))]
    public void ATapWhereTheAppsLookHasTheClearButtonOpens(bool core, bool onParent)
    {
        var field = new Field(core, onParent, tokens: false);
        var app = SkUiLook.Current;

        field.TapAt(field.Size.Width - app.PickerChevronWidth - app.PickerClearButtonWidth / 2, field.Size.Height / 2);

        Assert.Equal(1, field.SelectedIndex);
        Assert.True(field.IsOpen);
    }

    [Theory]
    [MemberData(nameof(Trees))]
    public void ATapOnATokensDrawnCrossRemovesIt(bool core, bool onParent)
    {
        var field = new Field(core, onParent, tokens: true);
        Assert.Equal(2, field.Look.Crosses.Count);
        var cross = field.Look.Crosses[0];

        field.TapAt(cross.MidX, cross.MidY);

        Assert.Equal([Monkeys[1]], field.Selected);
        Assert.False(field.IsOpen);
    }

    [Theory]
    [MemberData(nameof(Trees))]
    public void ScreenReadersFindTheClearButtonWhereItIsDrawn(bool core, bool onParent)
    {
        var field = new Field(core, onParent, tokens: false);

        var element = field.ClearButtonElement();

        Assert.Equal(field.Look.ClearButton.Left, element.Left, Tolerance);
        Assert.Equal(field.Look.ClearButton.Width, element.Width, Tolerance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewLooksCrossesTakeTheTaps(bool core)
    {
        var field = new Field(core, onParent: true, tokens: true);
        var before = field.Look.Crosses[0];
        field.ChangeLook();
        var cross = field.Look.Crosses[0];
        Assert.True(Math.Abs(before.MidX - cross.MidX) > 10);

        field.TapAt(cross.MidX, cross.MidY);

        Assert.Equal([Monkeys[1]], field.Selected);
    }

    [Theory]
    [MemberData(nameof(Trees))]
    public void TheLeadingViewSitsInTheLooksPadding(bool core, bool onParent)
    {
        var look = new WideLook();
        var root = new SkUiVerticalStackLayout();
        Func<Rect> frame;
        if (core)
        {
            var icon = new SkUiCoreBox().SetWidth(20).SetHeight(14);
            var picker = new SkUiCorePicker().SetItemsSource(Monkeys).SetLeadingView(icon);
            picker.SetLook(onParent ? null : look);
            root.Children.Add(new SkUiCoreHost().SetContent(picker));
            frame = () => icon.Frame;
        }
        else
        {
            var icon = new SkUiBox { WidthRequest = 20, HeightRequest = 14 };
            root.Children.Add(new SkUiPicker { ItemsSource = Monkeys, LeadingView = icon, Look = onParent ? null : look });
            frame = () => icon.Frame;
        }
        if (onParent)
            root.Look = look;

        SkUiTestHelpers.Arrange(root, 400, 700);

        Assert.Equal(look.PickerFieldPadding.Left, frame().Left, Tolerance);
    }

    [Fact]
    public void TheSelectedItemsViewSitsInTheLooksPadding()
    {
        var look = new WideLook();
        var picker = new SkUiPicker
        {
            ItemsSource = Monkeys, SelectedIndex = 1, Look = look,
            SelectedItemTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 60, HeightRequest = 18, HorizontalOptions = LayoutOptions.Start })
        };

        SkUiTestHelpers.Arrange(new SkUiVerticalStackLayout { Children = { picker } }, 400, 700);

        Assert.Equal(look.PickerFieldPadding.Left, picker.FieldView!.Frame.Left, Tolerance);
    }

    [Fact]
    public void ATokensViewSitsInsideItsDrawnChip()
    {
        var look = new WideLook();
        var picker = new SkUiPicker
        {
            ItemsSource = Monkeys, SelectionMode = SkUiSelectionMode.Multiple, SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens, Look = look,
            TokenTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 30, HeightRequest = 10 })
        };
        picker.SelectedItems.Add(Monkeys[0]);

        SkUiTestHelpers.Arrange(new SkUiVerticalStackLayout { Children = { picker } }, 400, 700);

        Assert.Equal(look.PickerFieldPadding.Left + look.DefaultChipPadding.Left, picker.TokenViews[0].Frame.Left, Tolerance);
    }
}
