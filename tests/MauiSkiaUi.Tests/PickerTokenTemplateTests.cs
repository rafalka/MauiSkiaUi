using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary><see cref="SkUiPicker.TokenTemplate"/> (1.20 T2): a view per token inside its chip, sized by the view, kept in step with the choice.</summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PickerTokenTemplateTests : IDisposable
{
    private static readonly string[] Monkeys = ["Baboon", "Capuchin Monkey", "Blue Monkey", "Squirrel Monkey", "Golden Lion Tamarin", "Howler Monkey"];
    private static int _pointer = 7500;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly ISkUiPopupPresenter? _previous = SkUiPopups.Presenter;

    public PickerTokenTemplateTests() => SkUiPopups.Presenter = new RecordingPopupPresenter();

    public void Dispose()
    {
        SkUiPopups.Presenter = _previous;
        _font.Dispose();
        _ui.Dispose();
    }

    /// <summary>A label with the item's text after a star.</summary>
    private static DataTemplate Starred() => new(() =>
    {
        var label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily };
        label.SetBinding(SkUiLabel.TextProperty, new Binding(".", stringFormat: "* {0}"));
        return label;
    });

    private static SkUiPicker Picker(DataTemplate? template, params string[] chosen)
    {
        var picker = new SkUiPicker
        {
            ItemsSource = Monkeys, SelectionMode = SkUiSelectionMode.Multiple, SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens,
            FontFamily = SkUiTestHelpers.BundledFontFamily, TokenTemplate = template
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

    private static List<ISkUiRenderable> RenderChildren(SkUiView view)
    {
        var children = new List<ISkUiRenderable>();
        view.AddRenderChildren(children);
        return children;
    }

    [Fact]
    public void EachTokenShowsAViewBoundToItsItemInsideItsChip()
    {
        var picker = Picker(Starred(), "Howler Monkey", "Baboon");
        Root(picker);

        var views = picker.TokenViews;
        Assert.Equal(["* Baboon", "* Howler Monkey"], views.Cast<SkUiLabel>().Select(label => label.Text));
        Assert.All(views, view => Assert.Same(picker, view.Parent));
        Assert.All(views, view => Assert.True(view.InputTransparent));
        Assert.Equal(2, RenderChildren(picker).Count);
        var look = SkUiLook.Current;
        for (var slot = 0; slot < views.Count; slot++)
        {
            var token = picker.TokenBoxes[slot];
            var frame = views[slot].Frame;
            Assert.Equal(token.Bounds.Left + look.DefaultChipPadding.Left, frame.Left, 0.5);
            // Before the ×, and the token as wide as the view needs.
            Assert.Equal(token.Bounds.Right - look.DefaultChipPadding.Right - look.ChipIconSize - look.ChipIconSpacing, frame.Right, 0.5);
            Assert.Equal(views[slot].DesiredSize.Width, frame.Width, 0.5);
            Assert.True(frame.Top >= token.Bounds.Top - 0.5 && frame.Bottom <= token.Bounds.Bottom + 0.5);
        }
    }

    [Fact]
    public void ATokenIsAsWideAsItsView()
    {
        var plain = Picker(null, "Baboon");
        Root(plain);
        var box = Picker(new DataTemplate(() => new SkUiBox { WidthRequest = 120, HeightRequest = 30, Color = Colors.Red }), "Baboon");
        Root(box);

        var look = SkUiLook.Current;
        Assert.Equal(120 + look.DefaultChipPadding.HorizontalThickness + look.ChipIconSize + look.ChipIconSpacing, box.TokenBoxes[0].Bounds.Width, 0.5);
        Assert.Equal(30 + look.DefaultChipPadding.VerticalThickness, box.TokenBoxes[0].Bounds.Height, 0.5);
        Assert.True(box.Height > plain.Height);
    }

    [Fact]
    public void TheViewsFollowTheChoiceAndTheCrossStillRemoves()
    {
        var picker = Picker(Starred(), "Baboon", "Blue Monkey");
        var root = Root(picker);
        var (kept, dropped) = (picker.TokenViews[0], picker.TokenViews[1]);

        TapAt(root, picker, picker.TokenBoxes[0].Remove.Center);

        Assert.Equal(["Blue Monkey"], picker.SelectedItems.Cast<string>());
        SkUiTestHelpers.Arrange(root, 360, 700);
        // Views are kept by place: the first one shows the item now first, the one past the end goes.
        var view = Assert.Single(picker.TokenViews);
        Assert.Same(kept, view);
        Assert.Equal("* Blue Monkey", ((SkUiLabel)view).Text);
        Assert.Null(dropped.Parent);
        Assert.Null(dropped.BindingContext);

        picker.SelectedItems.Add("Squirrel Monkey");
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.Equal(["* Blue Monkey", "* Squirrel Monkey"], picker.TokenViews.Cast<SkUiLabel>().Select(label => label.Text));
        Assert.Same(kept, picker.TokenViews[0]); // a view whose template still applies is bound again, not made again

        picker.SelectedItems.Clear();
        Assert.Empty(picker.TokenViews);
        Assert.Null(kept.Parent);
        Assert.Null(kept.BindingContext);
    }

    [Fact]
    public void ClearingTheTemplateOrTheTokensRemovesTheViews()
    {
        var picker = Picker(Starred(), "Baboon", "Blue Monkey");
        var root = Root(picker);
        var views = picker.TokenViews;

        picker.SelectedItemsDisplay = SkUiSelectedItemsDisplay.Text;
        Assert.Empty(picker.TokenViews);
        Assert.All(views, view => Assert.Null(view.Parent));

        picker.SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens;
        Assert.Equal(2, picker.TokenViews.Count);
        picker.TokenTemplate = null;
        Assert.Empty(picker.TokenViews);
        SkUiTestHelpers.Arrange(root, 360, 700);
        Assert.Empty(RenderChildren(picker));

        picker.TokenTemplate = Starred();
        picker.SelectionMode = SkUiSelectionMode.Single;
        Assert.Empty(picker.TokenViews);
    }

    private sealed class ByLength : DataTemplateSelector
    {
        public readonly DataTemplate Short = new(() => new SkUiLabel { Text = "short" });
        public readonly DataTemplate Long = new(() => new SkUiLabel { Text = "long" });

        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => ((string)item).Length > 8 ? Long : Short;
    }

    [Fact]
    public void ASelectorPicksTheTemplatePerItem()
    {
        var picker = Picker(new ByLength(), "Baboon", "Golden Lion Tamarin");
        Root(picker);

        Assert.Equal(["short", "long"], picker.TokenViews.Cast<SkUiLabel>().Select(label => label.Text));
    }

    private sealed class TallFirst : DataTemplateSelector
    {
        // Each view is wider than half the field, so every token is a line of its own.
        public readonly DataTemplate Tall = new(() => new SkUiBox { WidthRequest = 180, HeightRequest = 60 });
        public readonly DataTemplate Short = new(() => new SkUiBox { WidthRequest = 180, HeightRequest = 20 });

        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => Equals(item, "Baboon") ? Tall : Short;
    }

    [Fact]
    public void ATallTokenOnOneLineLeavesTheOtherLinesAtTheirHeight()
    {
        var picker = Picker(new TallFirst(), "Baboon", "Blue Monkey", "Squirrel Monkey");
        Root(picker);

        var tokens = picker.TokenBoxes;
        var padding = SkUiLook.Current.DefaultChipPadding.VerticalThickness;
        Assert.Equal(3, tokens.Select(token => token.Bounds.Top).Distinct().Count());
        Assert.Equal(60 + padding, tokens[0].Bounds.Height, 0.5);
        Assert.Equal(20 + padding, tokens[1].Bounds.Height, 0.5);
        Assert.Equal(20 + padding, tokens[2].Bounds.Height, 0.5);
        // Each line starts below the one above it, a gap apart.
        Assert.Equal(tokens[1].Bounds.Top - tokens[0].Bounds.Bottom, tokens[2].Bounds.Top - tokens[1].Bounds.Bottom, 0.5);
    }

    private sealed class Growing : DataTemplateSelector
    {
        // Each view is wider than half the field, so every token is a line of its own; heights 20, 30, 40.
        private readonly Dictionary<string, DataTemplate> _templates = new()
        {
            ["Baboon"] = new(() => new SkUiBox { WidthRequest = 180, HeightRequest = 20 }),
            ["Blue Monkey"] = new(() => new SkUiBox { WidthRequest = 180, HeightRequest = 30 }),
            ["Squirrel Monkey"] = new(() => new SkUiBox { WidthRequest = 180, HeightRequest = 40 })
        };

        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => _templates[(string)item];
    }

    [Fact]
    public void LinesOfGrowingHeightsDoNotOverlap()
    {
        var picker = Picker(new Growing(), "Baboon", "Blue Monkey", "Squirrel Monkey");
        Root(picker);

        var tokens = picker.TokenBoxes;
        var padding = SkUiLook.Current.DefaultChipPadding.VerticalThickness;
        Assert.Equal([20 + padding, 30 + padding, 40 + padding], tokens.Select(token => Math.Round(token.Bounds.Height, 2)));
        for (var line = 1; line < tokens.Count; line++)
            Assert.True(tokens[line].Bounds.Top >= tokens[line - 1].Bounds.Bottom, $"line {line} overlaps the one above it");
        // The block: the lines' own heights and the gaps between them.
        var gap = tokens[1].Bounds.Top - tokens[0].Bounds.Bottom;
        Assert.True(gap > 0);
        Assert.Equal(90 + 3 * padding + 2 * gap, tokens[^1].Bounds.Bottom - tokens[0].Bounds.Top, 0.5);
    }

    [Fact]
    public void ViewsOfTokensTheCountStandsForAreNotDrawn()
    {
        var picker = Picker(Starred(), Monkeys);
        picker.MaxTokenLines = 1;
        Root(picker);

        var shown = picker.TokenBoxes.Count - 1; // the last one is "+N"
        Assert.True(shown < Monkeys.Length);
        Assert.Equal(Monkeys.Length, picker.TokenViews.Count);
        Assert.Equal(picker.TokenViews.Take(shown), RenderChildren(picker).Cast<SkUiView>());
        Assert.StartsWith("+", picker.TokenBoxes[^1].Text);
    }

    [Fact]
    public void AViewThatGrowsWidensItsToken()
    {
        var picker = Picker(new DataTemplate(() => new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, Text = "ab" }), "Baboon");
        var root = Root(picker);
        var before = picker.TokenBoxes[0].Bounds.Width;

        ((SkUiLabel)picker.TokenViews[0]).Text = "abcdefgh";
        SkUiTestHelpers.Arrange(root, 360, 700);

        Assert.True(picker.TokenBoxes[0].Bounds.Width > before + 10);
        Assert.Equal(picker.TokenViews[0].DesiredSize.Width, picker.TokenViews[0].Frame.Width, 0.5);
    }

    [Fact]
    public void RightToLeftViewsAreArrangedForMirroring()
    {
        var picker = Picker(Starred(), "Baboon", "Blue Monkey");
        picker.FlowDirection = FlowDirection.RightToLeft;
        Root(picker);

        for (var slot = 0; slot < 2; slot++)
        {
            // Arranged left to right, the views are mirrored into place (their frames report where they are drawn): after the × at the left.
            var token = picker.TokenBoxes[slot];
            var frame = picker.TokenViews[slot].Frame;
            Assert.Equal(token.Remove.Right, frame.Left, 0.5);
            Assert.Equal(token.Bounds.Right - SkUiLook.Current.DefaultChipPadding.Left, frame.Right, 0.5);
        }
    }

    [Fact]
    public void ATemplateWithoutADrawnViewShowsTheTexts()
    {
        var picker = Picker(new DataTemplate(() => new Label()), "Baboon");
        Root(picker);

        Assert.Empty(picker.TokenViews);
        Assert.Equal("Baboon", picker.TokenBoxes[0].Text);
    }

    [Fact]
    public void TheChipsAreStillDrawn()
    {
        var picker = Picker(Starred(), "Baboon", "Blue Monkey");
        Root(picker);
        var chips = new List<SkUiChipPaint>();
        var look = SkUiLook.Current;
        var previous = look.ChipPainter;
        look.ChipPainter = (_, chip) => chips.Add(chip);
        try
        {
            using var bitmap = new SKBitmap(360, 200);
            using var canvas = new SKCanvas(bitmap);
            picker.Paint(canvas);
        }
        finally
        {
            look.ChipPainter = previous;
        }
        Assert.Equal(2, chips.Count);
        Assert.All(chips, chip => Assert.False(chip.RemoveBounds.IsEmpty));
    }
}
