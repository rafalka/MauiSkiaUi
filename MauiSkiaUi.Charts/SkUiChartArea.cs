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
    private const double MinimumCategoryWidth = 48; // a longer name is cut before it gets less than this
    private const int MaximumTicks = 12;
    private const int MinimumTicks = 3;
    private const double LargestLegend = 0.4; // of the chart's width, beside the plot
    private const double LargestYAxis = 0.5; // of the chart's width: numbers cannot be cut, so beyond it there are none
    private const double TooltipSpacing = 12; // between the tooltip and the point
    private const double BandPadding = 4; // on each side of the bars
    private const double Reach = 24; // how far beside the plot a tap still means a point
    private const double Tolerance = 0.01;

    private readonly SkUiChartGridNode _grid = new();
    private readonly SkUiCoreBox _direction = new();
    private readonly SkUiChartLegendNode _legend = new();
    private readonly SkUiChartSelectionNode _selection = new();
    private readonly SkUiChartTooltipNode _tooltip = new();
    private readonly SkUiCoreLabel _xTitle = CreateLabel();
    private readonly SkUiCoreLabel _yTitle = CreateLabel();
    private readonly List<SkUiCoreLabel> _xLabels = [];
    private readonly List<SkUiCoreLabel> _yLabels = [];
    private readonly SkUiCoreChart _chart;
    private SkUiChartModel? _model;
    private bool _isModelStale = true;
    private SkUiChartScale _xScale = SkUiChartScale.Category([], 1);
    private SkUiChartScale _yScale = SkUiChartScale.Category([], 1);
    private Layout? _layout;
    private (SkUiChartModel? Model, Layout? Layout, SkUiChartStyle? Style) _placesOf;
    private bool _isMirrored;

    /// <summary>A chosen layout: what it was made for, and where everything is.</summary>
    private sealed record Layout(Size Size, CultureInfo Culture, Rect Plot, List<Placed> Items);

    /// <summary>A label or the legend, the width it was measured with, the size it had then, and its place.</summary>
    private readonly record struct Placed(SkUiCoreNode Node, double Constraint, Size Size, Rect Frame);

    public SkUiChartArea(SkUiCoreChart chart)
    {
        _chart = chart;
        Add(_grid);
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
        var plotTop = area.Top + rowHeight / 2; // half of the top label is above the plot
        // Half of the bottom label is below the plot, beside or over the first x label.
        var xLabelTop = Math.Max(plotTop, area.Bottom - rowHeight);
        var plotBottom = Math.Max(plotTop, xLabelTop - Math.Max(LabelSpacing, rowHeight / 2));
        var plotLeft = LayOutYAxis(model, new Rect(area.Left, plotTop, area.Width, plotBottom - plotTop), rowHeight, labels, culture);
        var plot = new Rect(plotLeft, plotTop, Math.Max(0, area.Right - plotLeft), plotBottom - plotTop);
        LayOutXAxis(model, plot, Rect.FromLTRB(area.Left, xLabelTop, area.Right, area.Bottom), labels, culture);
        return new Layout(size, culture, plot, labels);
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
        var maximumTicks = Math.Clamp((int)(plot.Height / Math.Max(RowHeight, 2 * rowHeight)) + 1, MinimumTicks, MaximumTicks);
        _yScale = model.CreateYScale(maximumTicks, culture);
        var ticks = _yScale.Ticks;
        var every = 1;
        while (every < ticks.Count && ticks.Count > 1 && (_yScale.Fraction(ticks[every].Value) - _yScale.Fraction(ticks[0].Value)) * plot.Height < rowHeight)
            every++;
        var widest = 0d;
        var used = 0;
        var first = labels.Count;
        for (var index = 0; index < ticks.Count; index += every, used++)
        {
            var label = GetLabel(_yLabels, used);
            SetText(label, ticks[index].Label, _chart.YAxis, culture);
            var size = label.Measure(double.PositiveInfinity, double.PositiveInfinity);
            widest = Math.Max(widest, size.Width);
            var center = plot.Bottom - _yScale.Fraction(ticks[index].Value) * plot.Height;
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
    }

    /// <summary>Chooses the x axis: as many labels as fit beside each other.</summary>
    private void LayOutXAxis(SkUiChartModel model, Rect plot, Rect labelRow, List<Placed> labels, CultureInfo culture)
    {
        var isCategory = _chart.XAxis.Kind == SkUiChartAxisKind.Category;
        var fewest = isCategory ? 1 : MinimumTicks;
        var maximumTicks = isCategory
            ? Math.Max(fewest, (int)(plot.Width / (MinimumCategoryWidth / 2)))
            : Math.Clamp((int)(plot.Width / ColumnWidth) + 1, fewest, MaximumTicks);
        while (true)
        {
            _xScale = model.CreateXScale(maximumTicks, culture);
            var ticks = _xScale.Ticks;
            var constraint = isCategory && ticks.Count > 1
                ? Math.Max(MinimumCategoryWidth, (_xScale.Fraction(ticks[1].Value) - _xScale.Fraction(ticks[0].Value)) * plot.Width - LabelSpacing)
                : isCategory ? Math.Max(MinimumCategoryWidth, plot.Width) : double.PositiveInfinity;
            var row = new List<Placed>(ticks.Count);
            var fits = true;
            for (var index = 0; index < ticks.Count; index++)
            {
                var label = GetLabel(_xLabels, index);
                SetText(label, ticks[index].Label, _chart.XAxis, culture);
                var placed = PlaceXLabel(label, constraint, plot, labelRow, ticks[index]);
                fits &= row.Count == 0 || row[^1].Frame.Right + LabelSpacing <= placed.Frame.Left + Tolerance;
                row.Add(placed);
            }
            if (fits || maximumTicks <= fewest)
            {
                HideFrom(_xLabels, ticks.Count);
                AddFitting(row, labels, labelRow.Width);
                return;
            }
            maximumTicks = Math.Max(fewest, Math.Min(maximumTicks, ticks.Count) - 1);
        }
    }

    private Placed PlaceXLabel(SkUiCoreLabel label, double constraint, Rect plot, Rect labelRow, SkUiChartTick tick)
    {
        var size = label.Measure(constraint, double.PositiveInfinity);
        // Centered at its tick, but inside the chart.
        var left = plot.Left + _xScale.Fraction(tick.Value) * plot.Width - size.Width / 2;
        left = Math.Max(labelRow.Left, Math.Min(left, labelRow.Right - size.Width));
        return new Placed(label, constraint, size, new Rect(left, labelRow.Top, size.Width, size.Height));
    }

    /// <summary>With no smaller number of ticks left, those stay that do not touch the one before and are not wider than the chart.</summary>
    private static void AddFitting(List<Placed> row, List<Placed> labels, double width)
    {
        var end = double.NegativeInfinity;
        foreach (var placed in row)
        {
            var fits = placed.Frame.Left + Tolerance >= end + LabelSpacing && placed.Size.Width <= width + Tolerance;
            placed.Node.SetIsVisible(fits);
            if (!fits)
                continue;
            end = placed.Frame.Right;
            labels.Add(placed);
        }
    }

    private void Place(Layout layout)
    {
        foreach (var placed in layout.Items)
            placed.Node.Arrange(placed.Frame);

        // An empty box at the left edge: a right-to-left layout puts it at the right one.
        _direction.Measure(0, 0);
        _direction.Arrange(Rect.Zero);
        _isMirrored = _direction.Frame.X > 0;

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
        PlaceTooltip(layout, _model!, style, scheme);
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
            .Select(other => new SkUiChartDot(Places.Box(other).Location, ToSkColor(_chart.GetColor(_chart.Entries[other.Item])))).ToArray();
        _selection.Measure(plot.Width, plot.Height);
        _selection.Arrange(plot);
        _selection.SetIsMirrored(_isMirrored);
        _selection.Update(Places.X(x), hasBars ? Places.BarGroupWidth + 2 * BandPadding : 0, (float)plot.Height, dots,
            hasBars ? SkUiChartStyle.GetBandColor(scheme) : style.GetAxisLineColor(scheme), style.GetSurfaceColor(scheme), style.MarkerSize);
        if (!_chart.IsTooltipEnabled)
            return;

        var culture = layout.Culture;
        _tooltip.Update(model.FormatX(x, culture), [.. places.Select(other => new SkUiChartTooltipRow(model.Items[other.Item].Series.Name,
                model.FormatY(model.Items[other.Item].Ys[other.Index], culture), _chart.GetColor(_chart.Entries[other.Item]),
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
            Insert(1 + _chart.Entries.Count, label); // under the tooltip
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
