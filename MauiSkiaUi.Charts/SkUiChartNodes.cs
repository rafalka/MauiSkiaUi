using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>A node that draws something of the plot, in left to right coordinates; mirrored as a whole in right-to-left layouts.</summary>
internal abstract class SkUiChartPlotNode : SkUiCoreNode
{
    private bool _isMirrored;

    protected SkUiChartPlotNode()
    {
        SetClipToBounds(false); // half a line and a marker reach over the plot's edge
        SetInputTransparent(true);
    }

    /// <summary>A color as Skia has it, for the drawing code outside of nodes.</summary>
    internal static SKColor ToColor(Color color) => ToSkColor(color);

    protected SKSize Plot => new((float)Frame.Width, (float)Frame.Height);

    public void SetIsMirrored(bool value)
    {
        if (_isMirrored == value)
            return;
        _isMirrored = value;
        InvalidatePaint();
    }

    protected sealed override void OnPaintContent(SKCanvas canvas)
    {
        if (Plot is not { Width: > 0, Height: > 0 } plot)
            return;
        var count = canvas.Save();
        if (_isMirrored)
        {
            canvas.Translate(plot.Width, 0);
            canvas.Scale(-1, 1);
        }
        PaintPlot(canvas, plot);
        canvas.RestoreToCount(count);
    }

    protected abstract void PaintPlot(SKCanvas canvas, SKSize plot);
}

/// <summary>Nothing to see: placed at the start of its parent, it tells which side that is.</summary>
internal sealed class SkUiChartDirectionNode : SkUiCoreNode
{
    /// <summary>Whether the parent's layout is right to left. Call it while the parent, which must have a width, arranges.</summary>
    public bool IsParentRightToLeft()
    {
        Measure(0, 0);
        Arrange(Rect.Zero);
        return Frame.X > 0;
    }
}

/// <summary>The lines behind the series.</summary>
internal sealed class SkUiChartGridNode : SkUiChartPlotNode
{
    private float[] _rows = [];
    private float[] _columns = [];
    private float _baseline;
    private SKColor _lineColor;
    private SKColor _axisColor;

    /// <summary>Sets what to draw: lines at parts of the height (0: bottom) and the width, and the line the bars start from.</summary>
    public void Update(float[] rows, float[] columns, float baseline, Color lineColor, Color axisColor)
    {
        var (line, axis) = (ToSkColor(lineColor), ToSkColor(axisColor));
        // Exact: the same axis gives the same numbers.
        if (rows.AsSpan().SequenceEqual(_rows) && columns.AsSpan().SequenceEqual(_columns) && baseline == _baseline && line == _lineColor && axis == _axisColor)
            return;
        (_rows, _columns, _baseline, _lineColor, _axisColor) = (rows, columns, baseline, line, axis);
        InvalidatePaint();
    }

    protected override void PaintPlot(SKCanvas canvas, SKSize plot)
    {
        // Width 0: one pixel on every display.
        using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0, Color = _lineColor };
        foreach (var row in _rows)
            canvas.DrawLine(0, (1 - row) * plot.Height, plot.Width, (1 - row) * plot.Height, paint);
        foreach (var column in _columns)
            canvas.DrawLine(column * plot.Width, 0, column * plot.Width, plot.Height, paint);
        paint.Color = _axisColor;
        canvas.DrawLine(0, (1 - _baseline) * plot.Height, plot.Width, (1 - _baseline) * plot.Height, paint);
    }
}

/// <summary>A reference line: where it crosses its axis (a part of it, from the start or the bottom) and how it looks.</summary>
internal readonly record struct SkUiChartLineMark(bool IsLevel, float Position, SKColor Color, float Width, float[]? Dashes)
{
    public bool Equals(SkUiChartLineMark other) =>
        IsLevel == other.IsLevel && Position.Equals(other.Position) && Color == other.Color && Width.Equals(other.Width) && Dashes.AsSpan().SequenceEqual(other.Dashes);

    public override int GetHashCode() => HashCode.Combine(IsLevel, Position, Color, Width, Dashes?.Length);
}

/// <summary>The reference lines over the series, and what makes their texts readable there.</summary>
internal sealed class SkUiChartLinesNode : SkUiChartPlotNode
{
    private const float BackingRadius = 2;
    private const double BackingOpacity = 0.75;
    private SkUiChartLineMark[] _lines = [];
    private SKRect[] _backings = [];
    private SKColor _backing;

    /// <param name="lines">The lines.</param>
    /// <param name="backings">The boxes behind the texts on the plot.</param>
    /// <param name="surface">What the chart is on.</param>
    public void Update(SkUiChartLineMark[] lines, SKRect[] backings, Color surface)
    {
        var backing = ToSkColor(surface.MultiplyAlpha((float)BackingOpacity));
        if (backing == _backing && lines.AsSpan().SequenceEqual(_lines) && backings.AsSpan().SequenceEqual(_backings))
            return;
        (_lines, _backings, _backing) = (lines, backings, backing);
        InvalidatePaint();
    }

    protected override void PaintPlot(SKCanvas canvas, SKSize plot)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = _backing };
        foreach (var box in _backings)
            canvas.DrawRoundRect(box, BackingRadius, BackingRadius, paint);
        paint.Style = SKPaintStyle.Stroke;
        foreach (var line in _lines)
        {
            using var dashes = line.Dashes is { } lengths ? SKPathEffect.CreateDash(lengths, 0) : null;
            paint.Color = line.Color;
            paint.StrokeWidth = line.Width;
            paint.PathEffect = dashes;
            var (x, y) = (line.Position * plot.Width, (1 - line.Position) * plot.Height);
            if (line.IsLevel)
                canvas.DrawLine(0, y, plot.Width, y, paint);
            else
                canvas.DrawLine(x, 0, x, plot.Height, paint);
            paint.PathEffect = null;
        }
    }
}

/// <summary>Draws one series. Recorded again only when what it draws changed.</summary>
internal sealed class SkUiChartSeriesNode : SkUiChartPlotNode
{
    private SkUiChartSeriesPaint _paint;
    private SkUiChartScale? _xAxis;
    private SkUiChartScale? _yAxis;
    private SkUiChartValues _shown = new([], [], null);
    private IDisposable? _transition;
    private SkUiAnimationClock? _transitionClock;
    private SkUiChartModel? _model;

    /// <summary>How many times the series was drawn, for tests.</summary>
    internal int PaintCount { get; private set; }

    public void Update(SkUiChartModelItem item, SkUiChartModel model, SkUiChartScale xAxis, SkUiChartScale yAxis, Color color, Color surface, SkUiChartStyle style)
    {
        var series = item.Series;
        // Not for a new size, which can change the axis too, nor for another kind of axis: a place on dates is none on names.
        var canMove = _model is not null && !ReferenceEquals(model, _model) && model.XAxisKind == _model.XAxisKind;
        _model = model;
        var paint = new SkUiChartSeriesPaint(series.Kind, item.Xs, item.Ys, item.Spans, xAxis.Minimum, xAxis.Maximum, yAxis.Minimum, yAxis.Maximum,
            item.HasBars ? SkUiChartGeometry.Band(model.BarSpacing, xAxis) : 0, item.BarSlot, item.HasBars ? model.BarSlots : 0, ToSkColor(color), ToSkColor(surface),
            (float)series.StrokeWidth, series.ShowsMarkers, series.IsSmooth, style.AreaOpacity, style.MarkerSize, style.BarSpacing, style.MaximumBarWidth, style.BarCornerRadius,
            PointColors: item.Colors);
        var (previous, previousX, previousY) = (_paint, _xAxis, _yAxis);
        (_xAxis, _yAxis) = (xAxis, yAxis);
        if (paint == previous)
            return;
        _paint = paint;
        InvalidatePaint();
        var isSamePlace = paint.Xs == previous.Xs && paint.Ys == previous.Ys && paint.Spans == previous.Spans
            && paint.XStart.Equals(previous.XStart) && paint.XEnd.Equals(previous.XEnd) && paint.YStart.Equals(previous.YStart) && paint.YEnd.Equals(previous.YEnd);
        if (isSamePlace)
            return; // a color: on the way as well
        StopTransition();
        var values = new SkUiChartValues(paint.Xs, paint.Ys, paint.Spans);
        var moves = PaintCount > 0 && style.TransitionDuration > TimeSpan.Zero && !SkUiMotion.IsMotionReduced && canMove && IsInView()
            && _shown.Xs.Length > 0 && Math.Max(_shown.Xs.Length, values.Xs.Length) <= Frame.Width;
        if (!moves)
        {
            _shown = values;
            return;
        }
        var transition = SkUiChartTransition.Create(_shown, previousX!, previousY!, values, xAxis, yAxis);
        _transitionClock = AnimationClock;
        _transition = _transitionClock.Start(progress =>
        {
            _shown = transition.At(progress);
            if (progress >= 1)
                StopTransition();
            InvalidatePaint();
        }, style.TransitionDuration, Easing.CubicOut);
        _transitionClock.RunningChanged += OnClockRunningChanged;
    }

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        FinishTransition();
    }

    private void StopTransition()
    {
        if (_transitionClock is not null)
            _transitionClock.RunningChanged -= OnClockRunningChanged;
        _transitionClock = null;
        _transition?.Dispose();
        _transition = null;
    }

    /// <summary>The clock was stopped halfway, as when the surface goes away: there is no next step.</summary>
    private void OnClockRunningChanged(object? sender, EventArgs e)
    {
        if (_transitionClock is { IsRunning: false })
            FinishTransition();
    }

    /// <summary>Whether a view draws it, whose clock runs: that of a Core chart drawn by itself does not.</summary>
    private bool IsInView()
    {
        for (IVisualTreeElement? element = this; element is not null; element = element.GetVisualParent())
            if (element is SkUiView)
                return true;
        return false;
    }

    private void FinishTransition()
    {
        if (_transition is null)
            return;
        StopTransition();
        _shown = new SkUiChartValues(_paint.Xs, _paint.Ys, _paint.Spans);
        InvalidatePaint();
    }

    protected override void PaintPlot(SKCanvas canvas, SKSize plot)
    {
        PaintCount++;
        if (_xAxis is null || _yAxis is null)
            return;
        SkUiChartSeriesPainter.Paint(canvas, plot, _paint, _shown, _xAxis, _yAxis);
    }
}

/// <summary>The mark of a series in the legend: a piece of its line, or a square of its bars or area.</summary>
internal sealed class SkUiChartSwatchNode : SkUiCoreNode
{
    private const double LineWidth = 16;
    private const double SquareWidth = 10;
    private const float SquareRadius = 2;
    private SKColor _color;
    private bool _isLine;

    public void Update(Color color, bool isLine)
    {
        var next = ToSkColor(color);
        if (next != _color)
        {
            _color = next;
            InvalidatePaint();
        }
        if (isLine == _isLine)
            return;
        _isLine = isLine;
        InvalidateMeasure();
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(_isLine ? LineWidth : SquareWidth, SquareWidth);

    protected override void OnPaintContent(SKCanvas canvas)
    {
        var (width, height) = ((float)Frame.Width, (float)Frame.Height);
        using var paint = new SKPaint { IsAntialias = true, Color = _color };
        if (!_isLine)
        {
            canvas.DrawRoundRect(0, 0, width, height, SquareRadius, SquareRadius, paint);
            return;
        }
        paint.StrokeWidth = 2;
        paint.StrokeCap = SKStrokeCap.Round;
        canvas.DrawLine(1, height / 2, width - 1, height / 2, paint);
    }
}

/// <summary>The names of the series beside their marks, in rows that wrap or one below the other.</summary>
internal sealed class SkUiChartLegendNode : SkUiCorePanel
{
    private const double MarkSpacing = 6;
    private const double ItemSpacing = 16;
    private const double RowSpacing = 4;
    private readonly List<(SkUiChartSwatchNode Mark, SkUiCoreLabel Name)> _entries = [];
    private bool _isColumn;

    /// <summary>One item per row, for a legend beside the plot.</summary>
    public void SetIsColumn(bool value)
    {
        if (_isColumn == value)
            return;
        _isColumn = value;
        InvalidateMeasure();
    }

    public void Update(IReadOnlyList<(string Name, Color Color, bool IsLine)> items, Action<SkUiCoreLabel> setStyle)
    {
        while (_entries.Count > items.Count)
        {
            var (mark, name) = _entries[^1];
            _entries.RemoveAt(_entries.Count - 1);
            Remove(mark);
            Remove(name);
        }
        while (_entries.Count < items.Count)
        {
            var entry = (Mark: new SkUiChartSwatchNode(), Name: new SkUiCoreLabel());
            _entries.Add(entry);
            Add(entry.Mark);
            Add(entry.Name);
        }
        for (var index = 0; index < items.Count; index++)
        {
            var (mark, name) = _entries[index];
            mark.Update(items[index].Color, items[index].IsLine);
            name.SetText(items[index].Name);
            setStyle(name);
        }
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Flow(widthConstraint, null);

    protected override void ArrangeContent(Size size) => Flow(size.Width, static (node, frame) => node.Arrange(frame));

    private Size Flow(double width, Action<SkUiCoreNode, Rect>? place)
    {
        var (x, y, rowHeight, widest) = (0d, 0d, 0d, 0d);
        foreach (var (mark, name) in _entries)
        {
            var markSize = mark.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var nameSize = name.Measure(Math.Max(0, width - markSize.Width - MarkSpacing), double.PositiveInfinity);
            var itemWidth = markSize.Width + MarkSpacing + nameSize.Width;
            if (x > 0 && (_isColumn || x + itemWidth > width))
            {
                (x, y) = (0, y + rowHeight + RowSpacing);
                rowHeight = 0;
            }
            var itemHeight = Math.Max(markSize.Height, nameSize.Height);
            place?.Invoke(mark, new Rect(x, y + (itemHeight - markSize.Height) / 2, markSize.Width, markSize.Height));
            place?.Invoke(name, new Rect(x + markSize.Width + MarkSpacing, y + (itemHeight - nameSize.Height) / 2, nameSize.Width, nameSize.Height));
            widest = Math.Max(widest, x + itemWidth);
            rowHeight = Math.Max(rowHeight, itemHeight);
            x += itemWidth + ItemSpacing;
        }
        return new Size(widest, y + rowHeight);
    }
}
