using System.Globalization;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Charts;

/// <summary>
/// What a chart consists of: the grid, a node per series, the axes' labels and titles, and the legend. How many labels an axis has
/// depends on the chart's size, so they are chosen while it is arranged; the layout that follows such a change finds the same
/// size and changes nothing.
/// </summary>
internal sealed class SkUiChartArea : SkUiCorePanel
{
    private const double DefaultWidth = 300;
    private const double DefaultHeight = 200;
    private const double LabelSpacing = 8; // between two labels, and between them and the plot
    private const double RowSpacing = 4;
    private const double LegendSpacing = 12;
    private const double RowHeight = 40; // the least distance of two labels of the y axis, unless the text is large
    private const double ColumnWidth = 56; // the same of the x axis, to begin with
    private const double MinimumCategoryWidth = 48; // a longer name is cut before it gets less than this,
    private const double MinimumCategoryRows = 2.5; // or than this many heights of a large text, which would leave nothing of it
    private const int MaximumTicks = 12;
    private const int MinimumTicks = 3;
    private const double LargestLegend = 0.4; // of the chart's width, beside the plot
    private const double LargestYAxis = 0.5; // of the chart's width: numbers cannot be cut, so beyond it there are none
    private const double TooltipSpacing = 12; // between the tooltip and the point
    private const double BandPadding = 4; // on each side of the bars
    private const double Reach = 24; // how far beside the plot a tap still means a point
    private const double Tolerance = 0.01;
    private const double LargestTurnedLabel = 0.4; // of the chart's height
    private const double LargestOverhang = 0.25; // of the chart's width, beside the plot for the outer turned labels
    private const double TurnedRowWidth = 1e6; // no end: how far a label would reach
    private const double TightRow = 1.25; // of the text's height: the least distance of the labels of a step the app chose
    private const double LineTolerance = 1e-9; // of the axis: a line at its end is on it
    private const double LineTextPadding = 3; // around the text of a level line

    private readonly SkUiChartGridNode _grid = new();
    private readonly SkUiChartLinesNode _lines = new();
    private readonly SkUiChartDirectionNode _direction = new();
    private readonly SkUiChartLegendNode _legend = new();
    private readonly SkUiChartSelectionNode _selection = new();
    private readonly SkUiChartTooltipNode _tooltip = new();
    private readonly SkUiCoreLabel _xTitle = CreateLabel();
    private readonly SkUiCoreLabel _yTitle = CreateLabel();
    private readonly List<SkUiCoreLabel> _xLabels = [];
    private readonly List<SkUiCoreLabel> _yLabels = [];
    private readonly List<SkUiCoreLabel> _lineLabels = [];
    private readonly SkUiCoreChart _chart;
    private SkUiChartModel? _model;
    private bool _isModelStale = true;
    private SkUiChartScale _xScale = SkUiChartScale.Category([], 1);
    private SkUiChartScale _yScale = SkUiChartScale.Category([], 1);
    private Layout? _layout;
    private (SkUiChartModel? Model, Layout? Layout, SkUiChartStyle? Style) _placesOf;
    private bool _isMirrored;

    /// <summary>A chosen layout: what it was made for, and where everything is.</summary>
    private sealed record Layout(Size Size, CultureInfo Culture, Rect Plot, List<Placed> Items, SkiaSharp.SKRect[] LineBackings);

    /// <summary>A label or the legend, the width it was measured with, the size it had then, its place, and the angle it is turned by around its middle.</summary>
    private readonly record struct Placed(SkUiCoreNode Node, double Constraint, Size Size, Rect Frame, double Angle = 0);

    public SkUiChartArea(SkUiCoreChart chart)
    {
        _chart = chart;
        Add(_grid);
        Add(_lines); // the series go between them
        Add(_xTitle);
        Add(_yTitle);
        Add(_legend);
        Add(_direction);
        Add(_selection);
        Add(_tooltip); // over everything
        SetExcludedWithChildren(true); // the chart is one element, which tells what the labels do
    }

    /// <summary>How many times the axes were laid out, for tests.</summary>
    internal int LayoutCount { get; private set; }

    /// <summary>The plot, in the coordinates of a left to right layout.</summary>
    internal Rect Plot => _layout?.Plot ?? Rect.Zero;

    /// <summary>Where the points are; <c>null</c> before the first layout.</summary>
    internal SkUiChartPlaces? Places { get; private set; }

    internal SkUiChartModel? Model => _model;

    internal SkUiChartTooltipNode Tooltip => _tooltip;

    internal SkUiChartSelectionNode Selection => _selection;

    /// <summary>The point at a pointer's position in this node; <c>null</c> beside the plot or without points.</summary>
    public SkUiChartPoint? GetPoint(Point position)
    {
        if (_layout is null || Places is null || _model is null)
            return null;
        var x = (_isMirrored ? _layout.Size.Width - position.X : position.X) - _layout.Plot.X;
        var y = position.Y - _layout.Plot.Y;
        if (x < -Reach || y < -Reach || x > _layout.Plot.Width + Reach || y > _layout.Plot.Height + Reach)
            return null;
        return Places.Nearest(new SkiaSharp.SKPoint((float)x, (float)y)) is { } place ? new SkUiChartPoint(_model.Items[place.Item].Series, place.Index) : null;
    }

    /// <summary>The tooltip is about another point, or gone.</summary>
    public void RefreshSelection()
    {
        if (_layout is not null)
            InvalidateMeasure();
    }

    /// <summary>Puts a series's node at <paramref name="index"/> of the series; later ones are drawn over earlier ones.</summary>
    public void InsertSeries(int index, SkUiChartSeriesNode node) => Insert(1 + index, node); // after the grid

    /// <summary>Something the chart shows changed.</summary>
    public void Refresh(bool keepsModel = false)
    {
        if (!keepsModel)
            _isModelStale = true;
        _layout = null;
        InvalidateMeasure();
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        new(double.IsInfinity(widthConstraint) ? DefaultWidth : widthConstraint, Math.Min(heightConstraint, DefaultHeight));

    protected override void ArrangeContent(Size size)
    {
        if (_isModelStale || _model is null)
        {
            _model = SkUiChartModel.Create([.. _chart.Entries.Select(entry => entry.Series)], _chart.XAxis, _chart.YAxis, _model);
            _isModelStale = false;
        }
        StartUpdating(); // new labels ask for one more layout, not for one each
        if (_layout is null || _layout.Size != size || !_layout.Culture.Equals(CultureInfo.CurrentCulture) || HasResizedItems(_layout))
        {
            LayoutCount++;
            _layout = CreateLayout(size, _model);
        }
        Place(_layout);
        EndUpdating();
    }

    /// <summary>A text can change its size by itself: a font arrived, or the system's text size changed.</summary>
    private static bool HasResizedItems(Layout layout) =>
        layout.Items.Any(placed => placed.Node.Measure(placed.Constraint, double.PositiveInfinity) != placed.Size);

    private Layout CreateLayout(Size size, SkUiChartModel model)
    {
        var culture = CultureInfo.CurrentCulture;
        var labels = new List<Placed>();
        var area = new Rect(Point.Zero, size);
        PlaceLegend(labels, ref area);

        // From the outside in: the titles, the row of x labels, the y labels beside what is left, then the x labels below that.
        var yTitle = PlaceTitle(_yTitle, _chart.YAxis.Title, labels, area, isAtBottom: false);
        if (yTitle.Height > 0)
            area = Rect.FromLTRB(area.Left, yTitle.Bottom + LabelSpacing, area.Right, area.Bottom);
        var xTitle = PlaceTitle(_xTitle, _chart.XAxis.Title, labels, area, isAtBottom: true);
        if (xTitle.Height > 0)
            area = Rect.FromLTRB(area.Left, area.Top, area.Right, xTitle.Top - RowSpacing);

        var rowHeight = GetRowHeight(_yLabels);
        // The texts of upright lines are above the plot.
        var lineTextHeight = GetUprightTexts(model, culture) ? rowHeight + RowSpacing : 0;
        var firstLabel = labels.Count;
        var angle = _chart.XAxis.LabelAngle;
        var isTurnable = Math.Abs(angle) > Tolerance;
        var plot = LayOutPlot(rowHeight);
        var row = CreateXLabels(model, plot, LabelRow(rowHeight), 0, takesFewer: !isTurnable, culture);
        if (row is null)
        {
            // Turned, the labels need more height, and the outer one room beside the plot. Both change the axes, so they are chosen again.
            row = CreateXLabels(model, plot, LabelRow(area.Height * LargestTurnedLabel).Inflate(TurnedRowWidth, 0), angle, takesFewer: true, culture)!;
            var height = row.Count == 0 ? rowHeight : row.Max(placed => TurnedHeight(placed.Size, angle));
            var (before, after) = GetOverhang(row, plot, area);
            labels.RemoveRange(firstLabel, labels.Count - firstLabel);
            plot = LayOutPlot(height, before, after);
            row = CreateXLabels(model, plot, LabelRow(height), angle, takesFewer: true, culture)!;
        }
        AddFitting(row, labels, area.Width);
        var backings = LayOutLines(plot, labels, culture);
        return new Layout(size, culture, plot, labels, backings);

        Rect LabelRow(double height) => Rect.FromLTRB(area.Left, plot.Bottom + Math.Max(LabelSpacing, rowHeight / 2), area.Right, plot.Bottom + Math.Max(LabelSpacing, rowHeight / 2) + height);

        Rect LayOutPlot(double xLabelHeight, double before = 0, double after = 0)
        {
            var top = area.Top + lineTextHeight + rowHeight / 2; // half of the top label is above the plot
            // Half of the bottom label is below the plot, beside or over the first x label.
            var bottom = Math.Max(top, area.Bottom - xLabelHeight - Math.Max(LabelSpacing, rowHeight / 2));
            var left = LayOutYAxis(model, new Rect(area.Left, top, area.Width, bottom - top), rowHeight, labels, culture);
            return new Rect(left + before, top, Math.Max(0, area.Right - left - before - after), bottom - top);
        }
    }

    private void PlaceLegend(List<Placed> items, ref Rect area)
    {
        _legend.SetIsVisible(_chart.ShowsLegend);
        if (!_chart.ShowsLegend)
            return;
        var isBeside = _chart.LegendPlacement is SkUiChartLegendPlacement.Start or SkUiChartLegendPlacement.End;
        _legend.SetIsColumn(isBeside);
        var width = isBeside ? area.Width * LargestLegend : area.Width;
        var size = _legend.Measure(width, double.PositiveInfinity);
        var frame = _chart.LegendPlacement switch
        {
            SkUiChartLegendPlacement.Top => new Rect(area.Left, area.Top, area.Width, size.Height),
            SkUiChartLegendPlacement.Bottom => new Rect(area.Left, Math.Max(area.Top, area.Bottom - size.Height), area.Width, size.Height),
            SkUiChartLegendPlacement.Start => new Rect(area.Left, area.Top, size.Width, size.Height),
            _ => new Rect(area.Right - size.Width, area.Top, size.Width, size.Height)
        };
        items.Add(new Placed(_legend, width, size, frame));
        if (size.Height <= 0) // no series has a name
            return;
        area = _chart.LegendPlacement switch
        {
            SkUiChartLegendPlacement.Top => Rect.FromLTRB(area.Left, frame.Bottom + LegendSpacing, area.Right, area.Bottom),
            SkUiChartLegendPlacement.Bottom => Rect.FromLTRB(area.Left, area.Top, area.Right, frame.Top - LegendSpacing),
            SkUiChartLegendPlacement.Start => Rect.FromLTRB(frame.Right + LegendSpacing, area.Top, area.Right, area.Bottom),
            _ => Rect.FromLTRB(area.Left, area.Top, frame.Left - LegendSpacing, area.Bottom)
        };
    }

    private Rect PlaceTitle(SkUiCoreLabel label, string? text, List<Placed> labels, Rect area, bool isAtBottom)
    {
        label.SetIsVisible(!string.IsNullOrEmpty(text));
        if (string.IsNullOrEmpty(text))
            return Rect.Zero;
        label.SetText(text);
        _chart.SetLabelStyle(label);
        var width = Math.Max(0, area.Width);
        var size = label.Measure(width, double.PositiveInfinity);
        var frame = isAtBottom
            ? new Rect(area.Left + (width - size.Width) / 2, area.Bottom - size.Height, size.Width, size.Height)
            : new Rect(area.Left, area.Top, size.Width, size.Height);
        labels.Add(new Placed(label, width, size, frame));
        return frame;
    }

    /// <summary>The height of a label with a digit in it.</summary>
    private double GetRowHeight(List<SkUiCoreLabel> pool)
    {
        var label = GetLabel(pool, 0);
        if (string.IsNullOrEmpty(label.Text))
            label.SetText("0");
        return label.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
    }

    /// <summary>Chooses the y axis for the plot's height; gives where the plot starts, after the widest label.</summary>
    private double LayOutYAxis(SkUiChartModel model, Rect plot, double rowHeight, List<Placed> labels, CultureInfo culture)
    {
        var maximumTicks = _chart.YAxis.Step is null
            ? Math.Clamp((int)(plot.Height / Math.Max(RowHeight, 2 * rowHeight)) + 1, MinimumTicks, MaximumTicks)
            : Math.Max(MinimumTicks, (int)(plot.Height / (TightRow * rowHeight)) + 1);
        _yScale = model.CreateYScale(maximumTicks, culture);
        var ticks = _yScale.Ticks.Where(tick => !tick.IsEnd).ToArray();
        var every = 1;
        while (every < ticks.Length && Distance(ticks[every], ticks[0]) < rowHeight)
            every++;
        var ends = _yScale.Ticks.Where(tick => tick.IsEnd).ToArray();
        if (ends.Length > 1 && Distance(ends[0], ends[^1]) < rowHeight)
            ends = [ends[0]];
        var widest = 0d;
        var used = 0;
        var first = labels.Count;
        foreach (var tick in ticks.Where((tick, index) => index % every == 0 && ends.All(end => Distance(end, tick) >= rowHeight)).Concat(ends))
        {
            var label = GetLabel(_yLabels, used++);
            SetText(label, tick.Label, _chart.YAxis, culture);
            var size = label.Measure(double.PositiveInfinity, double.PositiveInfinity);
            widest = Math.Max(widest, size.Width);
            var center = plot.Bottom - _yScale.Fraction(tick.Value) * plot.Height;
            labels.Add(new Placed(label, double.PositiveInfinity, size, new Rect(0, center - size.Height / 2, size.Width, size.Height)));
        }
        if (widest > plot.Width * LargestYAxis)
        {
            used = 0;
            labels.RemoveRange(first, labels.Count - first);
        }
        HideFrom(_yLabels, used);
        for (var index = first; index < labels.Count; index++) // numbers end at the plot
            labels[index] = labels[index] with { Frame = labels[index].Frame with { X = plot.Left + widest - labels[index].Size.Width } };
        return plot.Left + (used > 0 ? widest + LabelSpacing : 0);

        double Distance(SkUiChartTick one, SkUiChartTick other) => Math.Abs(_yScale.Fraction(one.Value) - _yScale.Fraction(other.Value)) * plot.Height;
    }

    /// <summary>Chooses the x axis: as many labels as fit beside each other.</summary>
    /// <param name="model">The values.</param>
    /// <param name="plot">The plot.</param>
    /// <param name="labelRow">Where the labels go: they start at its top, and turned ones end at its bottom.</param>
    /// <param name="angle">The angle they are turned by.</param>
    /// <param name="takesFewer">Whether to go on with fewer labels when not all fit; else there is no result then.</param>
    /// <param name="culture">The culture.</param>
    private List<Placed>? CreateXLabels(SkUiChartModel model, Rect plot, Rect labelRow, double angle, bool takesFewer, CultureInfo culture)
    {
        var axis = _chart.XAxis;
        var isCategory = axis.Kind == SkUiChartAxisKind.Category;
        var isLevel = Math.Abs(angle) <= Tolerance;
        var fewest = isCategory ? 1 : MinimumTicks;
        var narrowest = Math.Max(MinimumCategoryWidth, MinimumCategoryRows * GetRowHeight(_xLabels));
        var room = (int)(plot.Width / LabelSpacing) + 1; // no label is narrower than the space beside it
        var maximumTicks = isCategory
            ? isLevel && takesFewer ? (int)(plot.Width / (narrowest / 2)) : Math.Min(model.Categories.Count, room)
            : axis.Step is null ? Math.Min(MaximumTicks, (int)(plot.Width / ColumnWidth) + 1) : room;
        maximumTicks = Math.Max(fewest, maximumTicks);
        if (isCategory && !takesFewer && model.Categories.Count > maximumTicks)
            return null;
        while (true)
        {
            _xScale = model.CreateXScale(maximumTicks, culture);
            var ticks = _xScale.Ticks;
            // Names that can be turned are cut only when they are turned.
            var constraint = !isCategory || !takesFewer ? double.PositiveInfinity
                : Math.Max(narrowest, ticks.Count > 1 ? (_xScale.Fraction(ticks[1].Value) - _xScale.Fraction(ticks[0].Value)) * plot.Width - LabelSpacing : plot.Width);
            var row = new List<Placed>(ticks.Count);
            for (var index = 0; index < ticks.Count; index++)
            {
                var label = GetLabel(_xLabels, index);
                SetText(label, ticks[index].Label, axis, culture);
                row.Add(isLevel ? PlaceXLabel(label, constraint, plot, labelRow, ticks[index]) : PlaceTurnedLabel(label, plot, labelRow, ticks[index], angle));
            }
            HideFrom(_xLabels, ticks.Count);
            MakeRoomForEnds(row, ticks);
            var fits = true;
            for (var index = 1; index < row.Count; index++)
                fits &= IsClear(row[index - 1], row[index]);
            if (fits || (takesFewer && maximumTicks <= fewest))
                return row;
            if (!takesFewer)
                return null;
            maximumTicks = Math.Max(fewest, Math.Min(maximumTicks, ticks.Count) - 1);
        }
    }

    /// <summary>Takes the labels away that touch one of an end.</summary>
    private static void MakeRoomForEnds(List<Placed> row, IReadOnlyList<SkUiChartTick> ticks)
    {
        if (row.Count < 2 || !ticks[0].IsEnd || !ticks[^1].IsEnd)
            return;
        var (first, last) = (row[0], row[^1]);
        for (var index = row.Count - 2; index > 0; index--)
        {
            if (IsClear(first, row[index]) && IsClear(row[index], last))
                continue;
            row[index].Node.SetIsVisible(false);
            row.RemoveAt(index);
        }
    }

    /// <summary>Whether two labels, turned by the same angle, have space between them: beside each other, or one line of text above the other.</summary>
    private static bool IsClear(Placed one, Placed other)
    {
        var (sin, cos) = Math.SinCos(one.Angle * Math.PI / 180);
        var (x, y) = (other.Frame.Center.X - one.Frame.Center.X, other.Frame.Center.Y - one.Frame.Center.Y);
        return Math.Abs(x * cos + y * sin) + Tolerance >= (one.Size.Width + other.Size.Width) / 2 + LabelSpacing
            || Math.Abs(y * cos - x * sin) + Tolerance >= (one.Size.Height + other.Size.Height) / 2;
    }

    /// <summary>How much narrower the plot has to be at its start and its end for turned labels to stay in the chart.</summary>
    private static (double Before, double After) GetOverhang(List<Placed> row, Rect plot, Rect area)
    {
        var (before, after) = (0d, 0d);
        if (plot.Width <= 0)
            return (before, after);
        foreach (var placed in row)
        {
            var (sin, cos) = Math.SinCos(Math.Abs(placed.Angle) * Math.PI / 180);
            var (center, half) = (placed.Frame.Center.X, (placed.Size.Width * cos + placed.Size.Height * sin) / 2);
            // A tick moves by its part of what the plot loses at one end.
            var at = Math.Clamp((center - Math.Sign(placed.Angle) * placed.Size.Width / 2 * cos - plot.Left) / plot.Width, 0, 1);
            before = Math.Max(before, (area.Left - center + half) / Math.Max(0.5, 1 - at));
            after = Math.Max(after, (center + half - area.Right) / Math.Max(0.5, at));
        }
        var most = area.Width * LargestOverhang;
        return (Math.Min(before, most), Math.Min(after, most));
    }

    private static double TurnedHeight(Size size, double angle)
    {
        var (sin, cos) = Math.SinCos(Math.Abs(angle) * Math.PI / 180);
        return size.Width * sin + size.Height * cos;
    }

    private Placed PlaceXLabel(SkUiCoreLabel label, double constraint, Rect plot, Rect labelRow, SkUiChartTick tick)
    {
        var size = label.Measure(constraint, double.PositiveInfinity);
        // Centered at its tick, but inside the chart.
        var left = plot.Left + _xScale.Fraction(tick.Value) * plot.Width - size.Width / 2;
        left = Math.Max(labelRow.Left, Math.Min(left, labelRow.Right - size.Width));
        return new Placed(label, constraint, size, new Rect(left, labelRow.Top, size.Width, size.Height));
    }

    /// <summary>A label with its upper end at the tick; cut where it would leave the row.</summary>
    private Placed PlaceTurnedLabel(SkUiCoreLabel label, Rect plot, Rect labelRow, SkUiChartTick tick, double angle)
    {
        var (sin, cos) = Math.SinCos(Math.Abs(angle) * Math.PI / 180);
        var x = plot.Left + _xScale.Fraction(tick.Value) * plot.Width;
        var height = label.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
        var beside = (angle < 0 ? x - labelRow.Left : labelRow.Right - x) - height / 2 * sin;
        var constraint = Math.Max(0, Math.Min((labelRow.Height - height * cos + Tolerance) / sin, cos > Tolerance ? beside / cos : double.PositiveInfinity));
        var size = label.Measure(constraint, double.PositiveInfinity);
        var center = new Point(x + Math.Sign(angle) * size.Width / 2 * cos, labelRow.Top + TurnedHeight(size, angle) / 2);
        return new Placed(label, constraint, size, new Rect(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height), angle);
    }

    /// <summary>Whether a line of the x axis with a text is on the plot, which then has room for it above.</summary>
    private bool GetUprightTexts(SkUiChartModel model, CultureInfo culture)
    {
        if (!_chart.XAxis.Lines.Any(line => line.Position is not null && !string.IsNullOrEmpty(line.Text)))
            return false;
        _xScale = model.CreateXScale(MinimumTicks, culture);
        return GetLinesOnAxis(_chart.XAxis, _xScale).Any(line => !string.IsNullOrEmpty(line.Line.Text));
    }

    private static IEnumerable<(SkUiChartReferenceLine Line, double Fraction)> GetLinesOnAxis(SkUiChartAxis axis, SkUiChartScale scale) =>
        axis.Lines.Where(line => line.Position is not null).Select(line => (line, scale.Fraction(line.Position!.Value))).Where(line => line.Item2 is >= -LineTolerance and <= 1 + LineTolerance);

    /// <summary>Places the texts of the lines across the plot; gives the boxes behind those on it.</summary>
    private SkiaSharp.SKRect[] LayOutLines(Rect plot, List<Placed> labels, CultureInfo culture)
    {
        var used = 0;
        // Upright lines: above the plot, centered at the line; two that touch go to the outer sides of their lines.
        var row = new List<(Placed Text, double X)>();
        foreach (var (line, fraction) in GetLinesOnAxis(_chart.XAxis, _xScale).Where(line => !string.IsNullOrEmpty(line.Line.Text)).OrderBy(line => line.Fraction))
        {
            var x = plot.Left + fraction * plot.Width;
            var text = CreateText(line, _chart.XAxis);
            var next = At(text, x - text.Size.Width / 2);
            if (row.Count > 0 && !IsClear(row[^1].Text, next))
            {
                var (last, lastX) = row[^1];
                var before = At(last, lastX - last.Size.Width);
                next = At(text, x);
                if (IsClear(before, next) && (row.Count == 1 || IsClear(row[^2].Text, before)))
                    row[^1] = (before, lastX);
                if (!IsClear(row[^1].Text, next))
                {
                    text.Node.SetIsVisible(false);
                    continue;
                }
            }
            row.Add((next, x));
        }
        labels.AddRange(row.Select(text => text.Text));

        // Level lines, from the bottom up: over the line at the end of the plot, or under it at the top; of two that touch, the lower one goes under its line.
        var stack = new List<(Placed Text, Rect Box, SkUiChartReferenceLine Line, double Y)>();
        foreach (var (line, fraction) in GetLinesOnAxis(_chart.YAxis, _yScale).Where(line => !string.IsNullOrEmpty(line.Line.Text)).OrderBy(line => line.Fraction))
        {
            var text = CreateText(line, _chart.YAxis);
            var y = plot.Bottom - fraction * plot.Height;
            var box = Beside(text, line, y, isOver: true);
            if (box.Top < plot.Top)
                box = Beside(text, line, y, isOver: false);
            if (stack.Count > 0 && stack[^1].Box.IntersectsWith(box))
            {
                var last = stack[^1];
                var under = Beside(last.Text, last.Line, last.Y, isOver: false);
                if (under.Bottom <= plot.Bottom + Tolerance && !under.IntersectsWith(box) && (stack.Count == 1 || !stack[^2].Box.IntersectsWith(under)))
                    stack[^1] = last with { Box = under };
            }
            if (box.Bottom <= plot.Bottom + Tolerance && !(stack.Count > 0 && stack[^1].Box.IntersectsWith(box)))
                stack.Add((text, box, line, y));
            else
                text.Node.SetIsVisible(false);
        }
        labels.AddRange(stack.Select(item => item.Text with { Frame = new Rect(item.Box.Left + LineTextPadding, item.Box.Top, item.Text.Size.Width, item.Text.Size.Height) }));
        HideFrom(_lineLabels, used);
        return [.. stack.Select(item => item.Box.Offset(-plot.Left, -plot.Top)).Select(box => new SkiaSharp.SKRect((float)box.Left, (float)box.Top, (float)box.Right, (float)box.Bottom))];

        Rect Beside(Placed text, SkUiChartReferenceLine line, double y, bool isOver) => new(plot.Right - text.Size.Width - 2 * LineTextPadding,
            isOver ? y - line.StrokeWidth / 2 - text.Size.Height : y + line.StrokeWidth / 2, text.Size.Width + 2 * LineTextPadding, text.Size.Height);

        Placed At(Placed text, double left) => text with
        {
            Frame = new Rect(Math.Max(plot.Left, Math.Min(left, plot.Right - text.Size.Width)), plot.Top - text.Size.Height - RowSpacing, text.Size.Width, text.Size.Height)
        };

        Placed CreateText(SkUiChartReferenceLine line, SkUiChartAxis axis)
        {
            var label = GetLabel(_lineLabels, used++);
            label.SetText(line.Text);
            label.SetTextDirection(SkUiTextDirection.Auto);
            if (line.TextColor is { } color)
                label.SetTextColor(color);
            var constraint = Math.Max(0, plot.Width - (ReferenceEquals(axis, _chart.YAxis) ? 2 * LineTextPadding : 0));
            return new Placed(label, constraint, label.Measure(constraint, double.PositiveInfinity), Rect.Zero);
        }
    }

    /// <summary>The lines with a text and their values as text: "Goal 20".</summary>
    public string DescribeLines()
    {
        if (_model is not { } model || _layout is not { } layout)
            return "";
        return string.Join(", ", Describe(_chart.YAxis, _yScale, model.FormatY).Concat(Describe(_chart.XAxis, _xScale, model.FormatX)));

        IEnumerable<string> Describe(SkUiChartAxis axis, SkUiChartScale scale, Func<double, CultureInfo, string> format) =>
            GetLinesOnAxis(axis, scale).Where(line => !string.IsNullOrEmpty(line.Line.Text)).Select(line => $"{line.Line.Text} {format(line.Line.Position!.Value, layout.Culture)}");
    }

    /// <summary>With no smaller number of ticks left, those stay that do not touch the one before and are not wider than their room.</summary>
    private static void AddFitting(List<Placed> row, List<Placed> labels, double width)
    {
        Placed? last = null;
        foreach (var placed in row)
        {
            var fits = (last is not { } before || IsClear(before, placed)) && placed.Size.Width > 0
                // Of a name cut to nothing, the three dots stay; a turned one would leave the chart.
                && placed.Size.Width <= (Math.Abs(placed.Angle) > Tolerance ? placed.Constraint : width) + Tolerance;
            placed.Node.SetIsVisible(fits);
            if (!fits)
                continue;
            last = placed;
            labels.Add(placed);
        }
    }

    private void Place(Layout layout)
    {
        // An empty box at the left edge: a right-to-left layout puts it at the right one.
        _isMirrored = _direction.IsRightToLeft();
        foreach (var placed in layout.Items)
        {
            placed.Node.SetRotation(_isMirrored ? -placed.Angle : placed.Angle);
            placed.Node.Arrange(placed.Frame);
        }

        var style = _chart.ChartStyle;
        var scheme = EffectiveColorScheme;
        _grid.Measure(layout.Plot.Width, layout.Plot.Height);
        _grid.Arrange(layout.Plot);
        _grid.SetIsMirrored(_isMirrored);
        _grid.Update(GetLines(_chart.YAxis.ShowsGridLines ?? true, _yScale), GetLines(_chart.XAxis.ShowsGridLines ?? false, _xScale),
            (float)_yScale.Fraction(Math.Clamp(0, _yScale.Minimum, _yScale.Maximum)), style.GetGridLineColor(scheme), style.GetAxisLineColor(scheme));

        for (var index = 0; index < _chart.Entries.Count; index++)
        {
            var node = _chart.Entries[index].Node;
            node.Measure(layout.Plot.Width, layout.Plot.Height);
            node.Arrange(layout.Plot);
            node.SetIsMirrored(_isMirrored);
            node.Update(_model!.Items[index], _model, _xScale, _yScale, _chart.GetColor(_chart.Entries[index]), style.GetSurfaceColor(scheme), style);
        }
        _lines.Measure(layout.Plot.Width, layout.Plot.Height);
        _lines.Arrange(layout.Plot);
        _lines.SetIsMirrored(_isMirrored);
        _lines.Update([.. GetMarks(_chart.XAxis, _xScale, isLevel: false), .. GetMarks(_chart.YAxis, _yScale, isLevel: true)], layout.LineBackings, style.GetSurfaceColor(scheme));
        PlaceTooltip(layout, _model!, style, scheme);

        IEnumerable<SkUiChartLineMark> GetMarks(SkUiChartAxis axis, SkUiChartScale scale, bool isLevel) => GetLinesOnAxis(axis, scale).Select(line =>
            new SkUiChartLineMark(isLevel, (float)line.Fraction, ToSkColor(line.Line.Color ?? style.GetTextColor(scheme)), (float)line.Line.StrokeWidth, line.Line.GetDashes()));
    }

    /// <summary>Marks the x of the active point and shows the values there beside it.</summary>
    private void PlaceTooltip(Layout layout, SkUiChartModel model, SkUiChartStyle style, SkUiColorScheme scheme)
    {
        if (!ReferenceEquals(_placesOf.Model, model) || !ReferenceEquals(_placesOf.Layout, layout) || !ReferenceEquals(_placesOf.Style, style) || Places is null)
        {
            _placesOf = (model, layout, style);
            Places = new SkUiChartPlaces(model, _xScale, _yScale, new SkiaSharp.SKSize((float)layout.Plot.Width, (float)layout.Plot.Height), style.BarSpacing, style.MaximumBarWidth);
            _chart.OnPlacesChanged();
        }
        var active = Places.Find(_chart.HoveredPoint) ?? Places.Find(_chart.SelectedPoint);
        _selection.SetIsVisible(active is not null);
        _tooltip.SetIsVisible(active is not null && _chart.IsTooltipEnabled);
        if (active is not { } place)
            return;

        var plot = layout.Plot;
        var x = model.Items[place.Item].Xs[place.Index];
        var places = Places.At(x);
        // Two points of a series at one x: the one that is meant.
        var own = places.FindIndex(other => other.Item == place.Item);
        if (own >= 0)
            places[own] = place;
        var hasBars = places.Exists(other => model.Items[other.Item].HasBars);
        var dots = places.Where(other => !model.Items[other.Item].HasBars && Places.IsOnPlot(other))
            .Select(other => new SkUiChartDot(Places.Box(other).Location, ToSkColor(_chart.GetColor(_chart.Entries[other.Item], model.Items[other.Item], other.Index)))).ToArray();
        _selection.Measure(plot.Width, plot.Height);
        _selection.Arrange(plot);
        _selection.SetIsMirrored(_isMirrored);
        _selection.Update(Places.X(x), hasBars ? Places.BarGroupWidth + 2 * BandPadding : 0, (float)plot.Height, dots,
            hasBars ? SkUiChartStyle.GetBandColor(scheme) : style.GetAxisLineColor(scheme), style.GetSurfaceColor(scheme), style.MarkerSize);
        if (!_chart.IsTooltipEnabled)
            return;

        var culture = layout.Culture;
        _tooltip.Update(model.FormatX(x, culture), [.. places.Select(other => new SkUiChartTooltipRow(model.Items[other.Item].Series.Name,
                model.FormatY(model.Items[other.Item].Ys[other.Index], culture), _chart.GetColor(_chart.Entries[other.Item], model.Items[other.Item], other.Index),
                model.Items[other.Item].Series.Kind == SkUiChartSeriesKind.Line))],
            style.GetTooltipColor(scheme), style.GetAxisLineColor(scheme), _chart.SetLabelStyle);
        _tooltip.SetDirections(GetDirection(model.XAxis, culture), GetDirection(model.YAxis, culture));
        var size = _tooltip.Measure(layout.Size.Width, double.PositiveInfinity);
        var half = hasBars ? Places.BarGroupWidth / 2 : 0;
        var center = plot.Left + Places.X(x);
        var left = center + half + TooltipSpacing;
        if (left + size.Width > layout.Size.Width)
            left = center - half - TooltipSpacing - size.Width;
        if (left < 0) // no room on either side: over the point
            left = Math.Clamp(center - size.Width / 2, 0, Math.Max(0, layout.Size.Width - size.Width));
        var top = Math.Clamp(plot.Top + Places.Box(place).Top - size.Height / 2, 0, Math.Max(0, layout.Size.Height - size.Height));
        _tooltip.Arrange(new Rect(left, top, size.Width, size.Height));
    }

    /// <summary>Numbers go left to right also in a right-to-left layout, unless the culture's do not: "-3" must not become "3-".</summary>
    private static SkUiTextDirection GetDirection(SkUiChartAxis axis, CultureInfo culture) =>
        axis.Kind == SkUiChartAxisKind.Numeric && !culture.TextInfo.IsRightToLeft ? SkUiTextDirection.LeftToRight : SkUiTextDirection.Auto;

    /// <summary>The points at an x as text: "Mar: North 12, South 7".</summary>
    public string Describe(double x)
    {
        if (_model is null || Places is null || _layout is null)
            return "";
        var values = Places.At(x).Select(place => $"{_model.Items[place.Item].Series.Name} {_model.FormatY(_model.Items[place.Item].Ys[place.Index], _layout.Culture)}".Trim());
        return $"{_model.FormatX(x, _layout.Culture)}: {string.Join(", ", values)}";
    }

    private static float[] GetLines(bool isShown, SkUiChartScale scale) => isShown ? [.. scale.Ticks.Select(tick => (float)scale.Fraction(tick.Value))] : [];

    private SkUiCoreLabel GetLabel(List<SkUiCoreLabel> pool, int index)
    {
        while (pool.Count <= index)
        {
            var label = CreateLabel();
            pool.Add(label);
            Insert(2 + _chart.Entries.Count, label); // over the grid, the series and the lines, under the tooltip
        }
        pool[index].SetIsVisible(true);
        _chart.SetLabelStyle(pool[index]);
        return pool[index];
    }

    /// <summary>
    /// Shows a tick's text. A number keeps the order of its culture in a right-to-left layout too, or its minus sign would move behind
    /// it; a right-to-left culture brings its own marks for that.
    /// </summary>
    private static void SetText(SkUiCoreLabel label, string text, SkUiChartAxis axis, CultureInfo culture)
    {
        label.SetText(text);
        label.SetTextDirection(GetDirection(axis, culture));
    }

    private static void HideFrom(List<SkUiCoreLabel> pool, int index)
    {
        for (; index < pool.Count; index++)
            pool[index].SetIsVisible(false);
    }

    private static SkUiCoreLabel CreateLabel()
    {
        var label = new SkUiCoreLabel().SetMaxLines(1).SetLineBreakMode(LineBreakMode.TailTruncation);
        label.SetInputTransparent(true);
        return label;
    }

    /// <summary>Shows the names of the series that have one.</summary>
    public void UpdateLegend() =>
        _legend.Update([.. _chart.Entries.Where(entry => !string.IsNullOrEmpty(entry.Series.Name)).Select(entry =>
            (entry.Series.Name!, _chart.GetColor(entry), entry.Series.Kind == SkUiChartSeriesKind.Line))], _chart.SetLabelStyle);
}
