using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// The headers over neighboring columns with the same <see cref="SkUiDataGridColumn.HeaderGroup"/>, in the upper part of the header's
/// scrolling or frozen group of cells, which moves them. A text begins with its columns and, by a link, stays in view while they go by:
/// a group is often wider than the grid.
/// </summary>
internal sealed class SkUiDataGridHeaderGroups(SkUiDataGridHeader header, SkUiScrollView scroller) : SkUiCorePanel
{
    private readonly record struct Band(SkUiCoreLabel Label, SkUiScrollEffect Stay);

    private readonly List<Band> _bands = []; // the first ones show the groups from _first
    private int _first;
    private int _count;
    private bool _isRightToLeft;
    private SkUiDataGridLayout Columns => header.ColumnLayout;

    /// <summary>The label of a group, or <c>null</c> when it has none now.</summary>
    internal SkUiCoreLabel? LabelOf(int group) => group >= _first && group < _first + _count ? _bands[group - _first].Label : null;

    /// <summary>Has labels for the groups with columns from <paramref name="first"/> to before <paramref name="end"/>.</summary>
    public void Update(int first, int end, bool reconfigure, bool resized)
    {
        var groups = Columns.Groups;
        var from = 0;
        while (from < groups.Length && groups[from].End <= first)
            from++;
        var count = 0;
        while (from + count < groups.Length && groups[from + count].First < end)
            count++;
        if (reconfigure || resized || from != _first || count != _count || _isRightToLeft != Columns.IsRightToLeft)
        {
            (_first, _count, _isRightToLeft) = (from, count, Columns.IsRightToLeft);
            StartUpdating();
            while (_bands.Count < count)
                _bands.Add(CreateBand());
            for (var index = 0; index < _bands.Count; index++)
            {
                var label = _bands[index].Label;
                label.SetIsVisible(index < count);
                if (index >= count)
                    continue;
                header.ConfigureGroup(label);
                label.SetText(groups[from + index].Text);
            }
            InvalidateMeasure();
            InvalidatePaint();
            EndUpdating();
        }
        LinkTexts(); // also the scroller's range can be another one
    }

    private Band CreateBand()
    {
        var label = SkUiDataGridCells.CreateCell(header);
        label.SetIsInAccessibleTree(false); // read with each of its columns
        var stay = SkUiDataGridLinks.Link(SkUiScrollEffectProperty.TranslationX, scroller);
        label.AddScrollEffect(stay);
        Add(label);
        return new Band(label, stay);
    }

    /// <summary>Lets each text move within its group by as much as the group is scrolled past the leading side.</summary>
    private void LinkTexts()
    {
        for (var index = 0; index < _count; index++)
        {
            var group = Columns.Groups[_first + index];
            var (label, stay) = _bands[index];
            var room = group.First < Columns.FrozenCount ? 0 : Math.Max(0, WidthOf(group) - label.Frame.Width);
            // An empty range would jump: without room the link does nothing, whatever it follows.
            var length = Math.Max(1, room);
            var start = Columns.StartOf(group.First) - Columns.FrozenWidth;
            var (from, to) = Columns.IsRightToLeft ? (Columns.MaximumOffset - start - length, Columns.MaximumOffset - start) : (start, start + length);
            stay.SetInput(from, to);
            stay.SetOutput(Columns.IsRightToLeft ? -room : 0, Columns.IsRightToLeft ? 0 : room);
        }
    }

    /// <summary>The width of a group without the line after it.</summary>
    private double WidthOf(in SkUiDataGridLayout.HeaderGroup group) =>
        Math.Max(0, Columns.StartOf(group.End) - Columns.StartOf(group.First) - Columns.LineOf(group.End - 1));

    private double StartOf(in SkUiDataGridLayout.HeaderGroup group) => Columns.StartOf(group.First) - (group.First < Columns.FrozenCount ? 0 : Columns.FrozenWidth);

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        for (var index = 0; index < _count; index++)
            _bands[index].Label.Measure(WidthOf(Columns.Groups[_first + index]), heightConstraint);
        return Size.Zero; // the header gives the size
    }

    protected override void ArrangeContent(Size size)
    {
        var height = Math.Max(0, size.Height - header.GridLook.HorizontalLine);
        for (var index = 0; index < _count; index++)
        {
            var group = Columns.Groups[_first + index];
            var label = _bands[index].Label;
            label.Arrange(new Rect(StartOf(group), 0, Math.Min(label.DesiredSize.Width, WidthOf(group)), height));
        }
        LinkTexts();
    }

    /// <summary>The line below each group, between it and its columns, and the one after it.</summary>
    protected override void OnPaintContent(SKCanvas canvas)
    {
        base.OnPaintContent(canvas);
        var look = header.GridLook;
        using var paint = SkUiDataGridRowBase.CreatePaint();
        for (var index = 0; index < _count; index++)
        {
            var group = Columns.Groups[_first + index];
            var last = group.End - 1;
            var line = Columns.LineOf(last);
            var width = WidthOf(group);
            var start = StartOf(group);
            // Places are mirrored in right to left, what a node draws is not.
            var left = Columns.IsRightToLeft ? Frame.Width - start - width : start;
            paint.Color = ToSkColor(look.GridLineColor);
            canvas.DrawRect((float)left, (float)(Frame.Height - look.HorizontalLine), (float)width, (float)look.HorizontalLine, paint);
            if (line <= 0)
                continue;
            paint.Color = ToSkColor(Columns.HasFrozenLine && last == Columns.FrozenCount - 1 ? look.FrozenLineColor : look.GridLineColor);
            canvas.DrawRect((float)(Columns.IsRightToLeft ? left - line : left + width), 0, (float)line, (float)Frame.Height, paint);
        }
    }
}
