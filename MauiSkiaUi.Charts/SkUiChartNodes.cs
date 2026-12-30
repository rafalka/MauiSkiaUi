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

/// <summary>Everything a series's picture depends on, but for its size.</summary>
internal readonly record struct SkUiChartSeriesPaint(SkUiChartSeriesKind Kind, double[] Xs, double[] Ys, SkUiChartSpan[]? Spans, double XStart, double XEnd, double YStart, double YEnd,
    double Band, int Slot, int Slots, SKColor Color, SKColor Surface, float StrokeWidth, bool ShowsMarkers, bool IsSmooth, double AreaOpacity, double MarkerSize, double BarSpacing,
    double MaximumBarWidth, double BarCornerRadius);

/// <summary>Draws one series. Recorded again only when what it draws changed.</summary>
internal sealed class SkUiChartSeriesNode : SkUiChartPlotNode
{
    // Between bars that touch, side by side or on each other: they are told apart without an outline.
    private const float BarGap = 2;
    private const float SmallestBar = 1;
    private const float MarkerRing = 2;
    // On average, a marker has this many of its sizes to itself, or none are drawn.
    private const float MarkerRoom = 1.5f;
    private const float Edge = 0.5f;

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
            (float)series.StrokeWidth, series.ShowsMarkers, series.IsSmooth, style.AreaOpacity, style.MarkerSize, style.BarSpacing, style.MaximumBarWidth, style.BarCornerRadius);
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
        if (_shown.Spans is { } spans)
            PaintBars(canvas, plot, spans, _xAxis, _yAxis);
        else
            PaintLine(canvas, plot, _xAxis, _yAxis);
    }

    private void PaintLine(SKCanvas canvas, SKSize plot, SkUiChartScale xAxis, SkUiChartScale yAxis)
    {
        // A column per DIP: finer ones cannot be seen in a line of this width, and cost with every frame a page scrolls.
        var columns = Math.Max(1, (int)plot.Width);
        var line = SkUiChartGeometry.Line(_shown.Xs, _shown.Ys, xAxis, yAxis, plot, columns);
        var isDense = line.Points.Length > columns;
        var isSmooth = _paint.IsSmooth && !isDense;
        var count = canvas.Save();
        var overshoot = _paint.StrokeWidth / 2;
        canvas.ClipRect(new SKRect(-overshoot, -overshoot, plot.Width + overshoot, plot.Height + overshoot), antialias: true);
        using var paint = new SKPaint { IsAntialias = true, Color = _paint.Color };
        if (_paint.Kind == SkUiChartSeriesKind.Area)
        {
            using var builder = new SKPathBuilder();
            SkUiChartGeometry.AddArea(builder, line, SkUiChartGeometry.Baseline(yAxis, plot), isSmooth);
            using var area = builder.Detach();
            paint.Color = _paint.Color.WithAlpha((byte)Math.Round(_paint.Color.Alpha * _paint.AreaOpacity));
            canvas.DrawPath(area, paint);
            paint.Color = _paint.Color;
        }
        using (var builder = new SKPathBuilder())
        {
            SkUiChartGeometry.AddLine(builder, line, isSmooth);
            using var path = builder.Detach();
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = _paint.StrokeWidth;
            paint.StrokeJoin = SKStrokeJoin.Round;
            paint.StrokeCap = SKStrokeCap.Round;
            canvas.DrawPath(path, paint);
        }
        canvas.RestoreToCount(count);
        paint.Style = SKPaintStyle.Fill;
        PaintMarkers(canvas, plot, line, paint);
    }

    /// <summary>The dots: of every point, and always of a point between two gaps, which has no line.</summary>
    private void PaintMarkers(SKCanvas canvas, SKSize plot, SkUiChartLine line, SKPaint paint)
    {
        var radius = (float)_paint.MarkerSize / 2;
        var showsAll = _paint.ShowsMarkers && line.Points.Length * _paint.MarkerSize * MarkerRoom <= plot.Width;
        var from = 0;
        foreach (var end in line.RunEnds)
        {
            if (showsAll || end - from == 1)
                for (var index = from; index < end; index++)
                {
                    var point = line.Points[index];
                    if (point.X < -Edge || point.X > plot.Width + Edge || point.Y < -Edge || point.Y > plot.Height + Edge)
                        continue;
                    paint.Color = _paint.Surface;
                    canvas.DrawCircle(point, radius + MarkerRing, paint);
                    paint.Color = _paint.Color;
                    canvas.DrawCircle(point, radius, paint);
                }
            from = end;
        }
    }

    private void PaintBars(SKCanvas canvas, SKSize plot, SkUiChartSpan[] spans, SkUiChartScale xAxis, SkUiChartScale yAxis)
    {
        using var builder = new SKPathBuilder();
        using var shape = new SKRoundRect();
        for (var index = 0; index < spans.Length; index++)
        {
            var span = spans[index];
            if (SkUiChartGeometry.Bar(_shown.Xs[index], span, _paint.Band, _paint.Slot, _paint.Slots, _paint.BarSpacing, SmallestBar, xAxis, yAxis, plot, _paint.MaximumBarWidth) is not { } bar
                || bar.Right < 0 || bar.Left > plot.Width || bar.Height <= 0)
                continue;
            var goesDown = span.To < span.From;
            if (_paint.Slots > 1 && bar.Width > 2 * BarGap)
                bar = new SKRect(bar.Left + BarGap / 2, bar.Top, bar.Right - BarGap / 2, bar.Bottom);
            // Exact: only the first bar of a stack starts from zero.
            if (span.From != 0 && bar.Height > 2 * BarGap)
                bar = goesDown ? new SKRect(bar.Left, bar.Top + BarGap, bar.Right, bar.Bottom) : new SKRect(bar.Left, bar.Top, bar.Right, bar.Bottom - BarGap);
            var radius = span.IsEnd ? Math.Min((float)_paint.BarCornerRadius, Math.Min(bar.Width / 2, bar.Height)) : 0;
            var round = new SKPoint(radius, radius);
            shape.SetRectRadii(bar, goesDown ? [default, default, round, round] : [round, round, default, default]);
            builder.AddRoundRect(shape);
        }
        using var path = builder.Detach();
        using var paint = new SKPaint { IsAntialias = true, Color = _paint.Color };
        canvas.ClipRect(new SKRect(0, 0, plot.Width, plot.Height), antialias: true);
        canvas.DrawPath(path, paint);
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
