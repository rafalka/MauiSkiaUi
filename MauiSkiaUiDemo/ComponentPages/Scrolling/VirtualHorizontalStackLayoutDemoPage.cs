using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiVirtualHorizontalStackLayout"/> in a horizontal <see cref="SkUiScrollView"/>: a strip of photo cards of
/// different widths, created only near the viewport. The widths can come from
/// <see cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize"/> (known up front: scrolling to an item is exact) or be measured
/// as cards come into view; the prefetch distance can be set in DIPs instead of viewport widths. With
/// <see cref="SkUiVirtualScrollMode.Loop"/> the strip wraps around both ways (fewer cards show it sooner).
/// </summary>
public sealed class VirtualHorizontalStackLayoutDemoPage : ComponentDemoPage
{
    private const double CardHeight = 140;
    private readonly SkUiVirtualHorizontalStackLayout _strip;
    private int _count = 10_000;
    private int _created;

    private static readonly Func<int, object?, double> CardWidth = (_, item) => item is Photo photo ? photo.Width : double.NaN;

    public VirtualHorizontalStackLayoutDemoPage() : base(nameof(SkUiVirtualHorizontalStackLayout),
        new SkUiScrollView { Orientation = ScrollOrientation.Horizontal }, widthRange: (160, 600, 340), heightRange: (120, 260, 180), height: PreviewHeight.Fill)
    {
        var scroller = (SkUiScrollView)SkiaControl;
        _strip = new SkUiVirtualHorizontalStackLayout { ItemSpacing = 8, Padding = new Thickness(8), QueryItemSize = CardWidth };
        _strip.ItemTemplate = new DataTemplate(() => { _created++; return new PhotoCard(); });
        _strip.VisibleRangeChanged += (_, _) => Status();
        scroller.Content = _strip;
        Rebuild();

        Number("ItemCount", 0, 100_000, _count, value => { _count = (int)value; Rebuild(); }, () => _strip.ItemCount, whole: true);
        Toggle("Widths from " + nameof(SkUiVirtualHorizontalStackLayout.QueryItemSize), true,
            value => _strip.QueryItemSize = value ? CardWidth : null, () => _strip.QueryItemSize is not null);
        Number(nameof(SkUiVirtualHorizontalStackLayout.PrefetchDistance), -1, 2000, -1, value => _strip.PrefetchDistance = value,
            () => _strip.PrefetchDistance, whole: true);
        Choice(nameof(SkUiVirtualHorizontalStackLayout.VirtualScrollMode), [SkUiVirtualScrollMode.Normal, SkUiVirtualScrollMode.Loop], SkUiVirtualScrollMode.Normal,
            value =>
            {
                _strip.VirtualScrollMode = value;
                // A loop's bar would map its strip of copies, not the cards.
                scroller.HorizontalScrollBarVisibility = value == SkUiVirtualScrollMode.Loop ? ScrollBarVisibility.Never : ScrollBarVisibility.Default;
            }, () => _strip.VirtualScrollMode);
        Toggle("Right to left", false, value => scroller.FlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            () => scroller.FlowDirection == FlowDirection.RightToLeft);
        ActionButton("Scroll to the middle item", async () =>
        {
            try
            {
                await _strip.ScrollToIndex(_count / 2, ScrollToPosition.Start, animated: true);
            }
            catch (OperationCanceledException)
            {
                // A drag or another scroll took over.
            }
        });
        OnReset(() => scroller.ScrollTo(0, 0));
    }

    private void Rebuild()
    {
        var photos = new Photo[_count];
        for (var index = 0; index < photos.Length; index++)
            photos[index] = new Photo(index, (index % 4) switch { 0 => 100, 1 => 180, 2 => 140, _ => 220 },
                (index % 3) switch { 0 => Accent, 1 => DemoColors.SampleA, _ => DemoColors.SampleB });
        _strip.ItemsSource = photos;
    }

    private void Status()
    {
        var (first, last) = _strip.RealizedRange;
        Feedback($"{_strip.ItemCount} cards · visible {_strip.FirstVisibleIndex}–{_strip.LastVisibleIndex} · realized {first}–{last} · {_created} cards created · "
            + $"{_strip.Sizes.MeasuredCount} widths known");
    }

    internal sealed record Photo(int Index, double Width, Color Color);

    /// <summary>A recycled card: it takes its photo from the binding context.</summary>
    private sealed class PhotoCard : SkUiBorder
    {
        private readonly SkUiLabel _caption = new()
        {
            FontSize = 13, TextColor = Colors.White, VerticalOptions = LayoutOptions.End, Margin = new Thickness(10, 0, 10, 8)
        };

        public PhotoCard()
        {
            HeightRequest = CardHeight;
            StrokeThickness = 0;
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 };
            Content = _caption;
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not Photo photo)
                return;
            WidthRequest = photo.Width; // what a measured card reports when the widths are not queried
            Background = photo.Color;
            _caption.Text = $"Photo {photo.Index + 1} · {photo.Width:F0}";
        }
    }
}
