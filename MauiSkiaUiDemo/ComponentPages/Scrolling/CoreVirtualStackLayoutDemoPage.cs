using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiCoreVirtualStackLayout"/> (1.20 L5) in an <see cref="SkUiCoreScrollView"/>: 10,000 rows of different
/// heights made by an item factory and recycled per key (a plain row and a header row), on the same engine as the SkUi
/// virtual stacks. Editors switch the orientation, the spacing, a fixed item extent, the prefetch factor and right to left;
/// the feedback line reports the visible and realized ranges and how many nodes the factory made.
/// </summary>
public sealed class CoreVirtualStackLayoutDemoPage : ComponentDemoPage
{
    private const string RowKey = "row";
    private const string HeaderKey = "header";

    private readonly SkUiCoreVirtualStackLayout _stack;
    private readonly SkUiCoreScrollView _scroller;
    private int _count = 10_000;
    private int _created;

    public CoreVirtualStackLayoutDemoPage()
        : base(nameof(SkUiCoreVirtualStackLayout), CreateHost(out var stack, out var scroller), native: null,
            widthRange: (160, 600, 340), heightRange: (160, 600, 360), height: PreviewHeight.Fill)
    {
        _stack = stack;
        _scroller = scroller;
        stack.SetItemFactory(item =>
        {
            _created++;
            return Create(item);
        }, Bind, Key);
        stack.VisibleRangeChanged += (_, _) => Status();
        stack.ItemRealized += (_, _) => Status();
        Rebuild();

        Number("ItemCount", 0, 100_000, _count, value => { _count = (int)value; Rebuild(); }, () => stack.ItemCount, whole: true);
        Toggle("Horizontal", false, value =>
        {
            stack.SetOrientation(value ? StackOrientation.Horizontal : StackOrientation.Vertical);
            scroller.SetOrientation(value ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical);
            Rebuild(); // rebinds every row with its size along the new axis
        }, () => stack.Orientation == StackOrientation.Horizontal);
        Number(nameof(SkUiCoreVirtualStackLayout.ItemSpacing), 0, 24, 4, value => stack.SetItemSpacing(value), () => stack.ItemSpacing, whole: true);
        Number(nameof(SkUiCoreVirtualStackLayout.ItemExtent), 0, 200, 0, value => stack.SetItemExtent(value), () => stack.ItemExtent, whole: true);
        Number(nameof(SkUiCoreVirtualStackLayout.PrefetchFactor), 0, 4, 1, value => stack.SetPrefetchFactor(value), () => stack.PrefetchFactor);
        Toggle("Right to left", false, value => scroller.SetFlowDirection(value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight),
            () => scroller.FlowDirection == FlowDirection.RightToLeft);
        ActionButton("Scroll to the middle item", async () =>
        {
            try
            {
                await stack.ScrollToIndex(_count / 2, ScrollToPosition.Start, animated: true);
            }
            catch (OperationCanceledException)
            {
                // A drag or another scroll took over.
            }
        });
        OnReset(() => scroller.ScrollTo(0, 0));
    }

    internal static SkUiCoreHost CreateHost(out SkUiCoreVirtualStackLayout stack, out SkUiCoreScrollView scroller)
    {
        stack = new SkUiCoreVirtualStackLayout().SetItemSpacing(4);
        stack.SetPadding(new Thickness(8));
        scroller = new SkUiCoreScrollView();
        scroller.SetContent(stack);
        return new SkUiCoreHost().SetContent(scroller);
    }

    /// <summary>The gallery's preview: a short list with the default label rows.</summary>
    internal static SkUiCoreHost CreateSample()
    {
        var host = CreateHost(out var stack, out _);
        stack.SetItemsSource(Enumerable.Range(1, 1_000).Select(index => $"Core row {index:N0}").ToList());
        return host;
    }

    private void Rebuild()
    {
        var items = new Entry[_count];
        for (var index = 0; index < items.Length; index++)
            items[index] = new Entry(index, index % 25 == 0, 36 + index % 4 * 14);
        _stack.SetItemsSource(items);
    }

    private void Status()
    {
        var (first, last) = _stack.Engine.RealizedRange;
        Feedback($"{_stack.ItemCount:N0} items · visible {_stack.FirstVisibleIndex}–{_stack.LastVisibleIndex} · realized {first}–{last} · {_created} nodes made");
    }

    private static object Key(object? item) => item is Entry { IsHeader: true } ? HeaderKey : RowKey;

    private static SkUiCoreNode Create(object? item)
    {
        var label = new SkUiCoreLabel().SetFontSize(item is Entry { IsHeader: true } ? 15 : 13).SetTextColor(Colors.White);
        label.SetVerticalAlignment(LayoutAlignment.Center);
        var border = new SkUiCoreBorder().SetCornerRadius(8);
        border.SetPadding(new Thickness(10, 4));
        border.SetContent(label);
        return border;
    }

    private void Bind(SkUiCoreNode node, object? item)
    {
        if (item is not Entry entry || node is not SkUiCoreBorder { Content: SkUiCoreLabel label } border)
            return;
        border.SetBackgroundColor(entry.IsHeader ? Accent : (entry.Index % 2 == 0 ? DemoColors.SampleA : DemoColors.SampleB));
        // The size along the stack: a height in a vertical stack, a width in a horizontal one (the stack fills the other).
        var horizontal = _stack.Orientation == StackOrientation.Horizontal;
        border.SetHeight(horizontal ? double.NaN : entry.Size);
        border.SetWidth(horizontal ? entry.Size * 2.5 : double.NaN);
        label.SetText(entry.IsHeader ? $"Section {entry.Index / 25 + 1}" : $"Item {entry.Index + 1:N0} · {entry.Size:F0}");
    }

    private sealed record Entry(int Index, bool IsHeader, double Size);
}
