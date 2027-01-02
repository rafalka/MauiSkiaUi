using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>How a sparkline draws its values.</summary>
public enum SkUiSparklineKind
{
    /// <summary>A line, from the lowest value at the bottom to the highest at the top.</summary>
    Line,
    /// <summary>A line with the space down to zero filled.</summary>
    Area,
    /// <summary>A bar from zero for each value.</summary>
    Bar
}

/// <summary>
/// A small line, area or row of bars without axes, to show how the number beside it came about (Core analogue of <see cref="SkUiSparkline"/>).
/// It fills the width it gets and is 32 DIPs high unless its parent or <see cref="SkUiCoreNode.Height"/> says otherwise, and is light enough for
/// one in every row of a list. New values are drawn at once.
/// </summary>
/// <remarks>Screen readers pass over it, as the number beside it says more; one with a semantic description is read.</remarks>
public class SkUiCoreSparkline : SkUiCorePanel
{
    private const double DefaultWidth = 100; // where there is no end of space
    private const double DefaultHeight = 32;
    private const double DefaultStrokeWidth = 1.5;
    private const double DotSize = 4; // the diameter of the last point's dot, in stroke widths
    private const double BarSpacing = 0.25;
    private const double BarCornerRadius = 1;

    private readonly PlotNode _plot;
    private readonly SkUiChartDirectionNode _direction = new();
    private readonly SkUiWeakListener<SkUiCoreSparkline> _valuesListener;
    private IReadOnlyList<double>? _values;
    private SkUiSparklineKind _kind;
    private Color? _color;
    private double _strokeWidth = DefaultStrokeWidth;
    private bool _showsLastPoint;
    private double _lineWidth; // the stroke width, or what there is room for
    private double _inset; // around the plot: half the line or the dot, which reach over it

    /// <summary>Creates a sparkline without values.</summary>
    public SkUiCoreSparkline()
    {
        _plot = new PlotNode(this);
        _valuesListener = new SkUiWeakListener<SkUiCoreSparkline>(this, static (sparkline, _) => sparkline.RefreshData());
        Add(_plot);
        Add(_direction);
    }

    /// <summary>
    /// The values, evenly spaced; NaN is a gap. A collection that tells of its changes (<c>ObservableCollection</c>) is followed; after
    /// changing another one call <see cref="RefreshData"/>.
    /// </summary>
    public IReadOnlyList<double>? Values { get => _values; set => SetValues(value); }

    /// <summary>How the values are drawn.</summary>
    public SkUiSparklineKind Kind { get => _kind; set => SetKind(value); }

    /// <summary>The color; <c>null</c>: that of a chart's first series, for the color scheme it is drawn with.</summary>
    public Color? Color { get => _color; set => SetColor(value); }

    /// <summary>Width of the line in DIPs.</summary>
    public double StrokeWidth { get => _strokeWidth; set => SetStrokeWidth(value); }

    /// <summary>Whether the last value has a dot, on a line or an area.</summary>
    public bool ShowsLastPoint { get => _showsLastPoint; set => SetShowsLastPoint(value); }

    /// <summary>Where the values are drawn, for tests.</summary>
    internal SkUiCoreNode Plot => _plot;

    /// <summary>Sets <see cref="Values"/>.</summary>
    public SkUiCoreSparkline SetValues(IReadOnlyList<double>? value)
    {
        if (!SetProperty(ref _values, value, nameof(Values))) return this;
        _valuesListener.Listen(value);
        RefreshData();
        return this;
    }

    /// <summary>Sets <see cref="Kind"/>.</summary>
    public SkUiCoreSparkline SetKind(SkUiSparklineKind value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        if (SetProperty(ref _kind, value, nameof(Kind)))
            InvalidatePlot();
        return this;
    }

    /// <summary>Sets <see cref="Color"/>.</summary>
    public SkUiCoreSparkline SetColor(Color? value)
    {
        if (SetProperty(ref _color, value, nameof(Color)))
            _plot.InvalidatePaint();
        return this;
    }

    /// <summary>Sets <see cref="StrokeWidth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a finite number above zero.</exception>
    public SkUiCoreSparkline SetStrokeWidth(double value)
    {
        SkUiChartBindable.ThrowIfNotSize(value, nameof(value));
        if (SetProperty(ref _strokeWidth, value, nameof(StrokeWidth)))
            InvalidatePlot();
        return this;
    }

    /// <summary>Sets <see cref="ShowsLastPoint"/>.</summary>
    public SkUiCoreSparkline SetShowsLastPoint(bool value)
    {
        if (SetProperty(ref _showsLastPoint, value, nameof(ShowsLastPoint)))
            InvalidatePlot();
        return this;
    }

    /// <summary>Draws the values again, after a change that no event tells of.</summary>
    public void RefreshData() => _plot.InvalidatePaint();

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        new(double.IsInfinity(widthConstraint) ? DefaultWidth : widthConstraint, Math.Min(DefaultHeight, heightConstraint));

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        // In little space the dot gets smaller, down to the line's width, to leave half of it for the values; the line only when it does not fit.
        var space = Math.Min(size.Width, size.Height);
        _lineWidth = Math.Min(_strokeWidth, Math.Max(0, space - 1));
        var line = _lineWidth / 2;
        _inset = _kind == SkUiSparklineKind.Bar ? 0 : _showsLastPoint ? Math.Max(line, Math.Min(line * DotSize, space / 4)) : line;
        var plot = new Size(size.Width - 2 * _inset, size.Height - 2 * _inset);
        _plot.Measure(plot.Width, plot.Height);
        _plot.Arrange(new Rect(new Point(_inset, _inset), plot));
        _plot.SetIsMirrored(_direction.IsParentRightToLeft());
    }

    private void InvalidatePlot()
    {
        _plot.InvalidatePaint();
        InvalidateMeasure(); // the line and the dot need another inset
    }

    /// <summary>Reads the values when they are drawn: however many changes there were since the last frame, they cost one pass.</summary>
    private void PaintPlot(SKCanvas canvas, SKSize plot)
    {
        if (_values is not { Count: > 0 } values)
            return;
        var ys = new double[values.Count];
        for (var index = 0; index < ys.Length; index++)
            ys[index] = values[index];
        var range = default(SkUiChartRange).Include(ys);
        if (range.IsEmpty)
            return;
        if (_kind != SkUiSparklineKind.Line)
            range = range.Include(0);
        var xs = new double[ys.Length];
        for (var index = 0; index < xs.Length; index++)
            xs[index] = index;

        var hasBars = _kind == SkUiSparklineKind.Bar;
        var room = hasBars || xs.Length == 1 ? 0.5 : 0; // half a bar beside the first and the last; one point is in the middle
        var xAxis = SkUiChartScale.Between(-room, xs.Length - 1 + room);
        var yAxis = SkUiChartScale.Between(range.Minimum, range.Maximum);
        var spans = hasBars ? Array.ConvertAll(ys, static y => double.IsFinite(y) ? new SkUiChartSpan(0, y, IsEnd: true) : SkUiChartSpan.None) : null;
        var color = ToSkColor(_color ?? SkUiChartStyle.Default.GetSeriesColor(0, EffectiveColorScheme));
        var paint = new SkUiChartSeriesPaint
        {
            Kind = _kind == SkUiSparklineKind.Area ? SkUiChartSeriesKind.Area : hasBars ? SkUiChartSeriesKind.Bar : SkUiChartSeriesKind.Line,
            Band = hasBars ? 1.0 / xs.Length : 0,
            Slots = 1,
            Color = color,
            StrokeWidth = (float)_lineWidth,
            ShowsLastMarker = _showsLastPoint,
            MarkerSize = 2 * _inset, // also of a point between two gaps, which may be at an edge
            AreaOpacity = SkUiChartStyle.Default.AreaOpacity,
            BarSpacing = BarSpacing,
            MaximumBarWidth = double.PositiveInfinity,
            BarCornerRadius = BarCornerRadius
        };
        SkUiChartSeriesPainter.Paint(canvas, plot, paint, new SkUiChartValues(xs, ys, spans), xAxis, yAxis);
    }

    private sealed class PlotNode(SkUiCoreSparkline owner) : SkUiChartPlotNode
    {
        protected override void PaintPlot(SKCanvas canvas, SKSize plot) => owner.PaintPlot(canvas, plot);
    }
}
