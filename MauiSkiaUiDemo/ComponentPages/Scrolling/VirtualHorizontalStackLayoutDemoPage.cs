using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiVirtualHorizontalStackLayout"/> in a horizontal <see cref="SkUiScrollView"/>: a strip of photo cards of
/// different widths, created only near the viewport. The widths can come from
/// <see cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize"/> (known up front: scrolling to an item is exact) or be measured
/// as cards come into view; the prefetch distance can be set in DIPs instead of viewport widths. With
/// <see cref="SkUiVirtualScrollMode.Loop"/> the strip wraps around both ways (fewer cards show it sooner), its scroll bar maps one
/// round of the cards, and a card inserted where the strip shows keeps the other cards' views (the status counts the cards created).
/// </summary>
public sealed class VirtualHorizontalStackLayoutDemoPage : ComponentDemoPage
{
    private const double CardHeight = 140;
    private const string InsertCard = "Insert a card after the first shown";
    private readonly SkUiVirtualHorizontalStackLayout _strip;
    private int _count = 10_000;
    private int _created;
    private int _inserted;
    private System.Collections.ObjectModel.ObservableCollection<Photo> _photos = [];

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
            // The bar maps one round of the cards in a loop (1.21 L2): its thumb wraps to the start with them.
            value => _strip.VirtualScrollMode = value, () => _strip.VirtualScrollMode);
        Toggle("Right to left", false, value => scroller.FlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            () => scroller.FlowDirection == FlowDirection.RightToLeft);
        // A loop keeps the views of the cards an insertion does not touch (1.21 L1): "cards created" grows by about one.
        ActionButton(InsertCard, () =>
        {
            _inserted++;
            _photos.Insert(Math.Max(0, _strip.FirstVisibleIndex + 1), new Photo(-_inserted, 120, DemoColors.Caption));
        });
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
        _photos = new System.Collections.ObjectModel.ObservableCollection<Photo>(photos);
        _strip.ItemsSource = _photos;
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
            _caption.Text = photo.Index < 0 ? $"Inserted {-photo.Index}" : $"Photo {photo.Index + 1} · {photo.Width:F0}";
        }
    }
}
