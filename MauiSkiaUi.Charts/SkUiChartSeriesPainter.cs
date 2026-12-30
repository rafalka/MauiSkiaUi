using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>Everything a series's picture depends on, but for its size.</summary>
internal readonly record struct SkUiChartSeriesPaint(SkUiChartSeriesKind Kind, double[] Xs, double[] Ys, SkUiChartSpan[]? Spans, double XStart, double XEnd, double YStart, double YEnd,
    double Band, int Slot, int Slots, SKColor Color, SKColor Surface, float StrokeWidth, bool ShowsMarkers, bool IsSmooth, double AreaOpacity, double MarkerSize, double BarSpacing,
    double MaximumBarWidth, double BarCornerRadius, bool ShowsLastMarker = false, Color?[]? PointColors = null)
{
    /// <summary>The color of an item's bar or marker; that of the series for a point without its own.</summary>
    public SKColor ColorOf(int index) =>
        PointColors is { } colors && index >= 0 && index < colors.Length && colors[index] is { } own ? SkUiChartPlotNode.ToColor(own) : Color;
}

/// <summary>Draws the values of a series on a plot, in left to right coordinates: for a chart and for a sparkline.</summary>
internal static class SkUiChartSeriesPainter
{
    // Between bars that touch, side by side or on each other: they are told apart without an outline.
    private const float BarGap = 2;
    private const float SmallestBar = 1;
    private const float MarkerRing = 2;
    // On average, a marker has this many of its sizes to itself, or none are drawn.
    private const float MarkerRoom = 1.5f;
    private const float Edge = 0.5f;

    public static void Paint(SKCanvas canvas, SKSize plot, in SkUiChartSeriesPaint look, SkUiChartValues shown, SkUiChartScale xAxis, SkUiChartScale yAxis)
    {
        if (shown.Spans is { } spans)
            PaintBars(canvas, plot, look, shown, spans, xAxis, yAxis);
        else
            PaintLine(canvas, plot, look, shown, xAxis, yAxis);
    }

    private static void PaintLine(SKCanvas canvas, SKSize plot, in SkUiChartSeriesPaint look, SkUiChartValues shown, SkUiChartScale xAxis, SkUiChartScale yAxis)
    {
        // A column per DIP: finer ones cannot be seen in a line of this width, and cost with every frame a page scrolls.
        var columns = Math.Max(1, (int)plot.Width);
        var line = SkUiChartGeometry.Line(shown.Xs, shown.Ys, xAxis, yAxis, plot, columns, keepsSources: look.PointColors is not null);
        var isDense = line.Points.Length > columns;
        var isSmooth = look.IsSmooth && !isDense;
        var count = canvas.Save();
        var overshoot = look.StrokeWidth / 2;
        canvas.ClipRect(new SKRect(-overshoot, -overshoot, plot.Width + overshoot, plot.Height + overshoot), antialias: true);
        using var paint = new SKPaint { IsAntialias = true, Color = look.Color };
        if (look.Kind == SkUiChartSeriesKind.Area)
        {
            using var builder = new SKPathBuilder();
            SkUiChartGeometry.AddArea(builder, line, SkUiChartGeometry.Baseline(yAxis, plot), isSmooth);
            using var area = builder.Detach();
            paint.Color = look.Color.WithAlpha((byte)Math.Round(look.Color.Alpha * look.AreaOpacity));
            canvas.DrawPath(area, paint);
            paint.Color = look.Color;
        }
        using (var builder = new SKPathBuilder())
        {
            SkUiChartGeometry.AddLine(builder, line, isSmooth);
            using var path = builder.Detach();
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = look.StrokeWidth;
            paint.StrokeJoin = SKStrokeJoin.Round;
            paint.StrokeCap = SKStrokeCap.Round;
            canvas.DrawPath(path, paint);
        }
        canvas.RestoreToCount(count);
        paint.Style = SKPaintStyle.Fill;
        PaintMarkers(canvas, plot, look, line, paint);
    }

    /// <summary>The dots: of every point or of the last one, and always of a point between two gaps, which has no line.</summary>
    private static void PaintMarkers(SKCanvas canvas, SKSize plot, in SkUiChartSeriesPaint look, SkUiChartLine line, SKPaint paint)
    {
        var radius = (float)look.MarkerSize / 2;
        var showsAll = look.ShowsMarkers && line.Points.Length * look.MarkerSize * MarkerRoom <= plot.Width;
        var from = 0;
        foreach (var end in line.RunEnds)
        {
            var hasLast = look.ShowsLastMarker && end == line.Points.Length;
            if (showsAll || hasLast || end - from == 1)
                for (var index = showsAll ? from : end - 1; index < end; index++)
                {
                    var point = line.Points[index];
                    if (point.X < -Edge || point.X > plot.Width + Edge || point.Y < -Edge || point.Y > plot.Height + Edge)
                        continue;
                    paint.Color = look.Surface;
                    canvas.DrawCircle(point, radius + MarkerRing, paint);
                    paint.Color = line.Sources is { } sources ? look.ColorOf(sources[index]) : look.Color;
                    canvas.DrawCircle(point, radius, paint);
                }
            from = end;
        }
    }

    private static void PaintBars(SKCanvas canvas, SKSize plot, in SkUiChartSeriesPaint look, SkUiChartValues shown, SkUiChartSpan[] spans, SkUiChartScale xAxis, SkUiChartScale yAxis)
    {
        using var builder = new SKPathBuilder(); // the bars of one color are one path
        using var shape = new SKRoundRect();
        using var paint = new SKPaint { IsAntialias = true, Color = look.Color };
        canvas.ClipRect(new SKRect(0, 0, plot.Width, plot.Height), antialias: true);
        for (var index = 0; index < spans.Length; index++)
        {
            var span = spans[index];
            if (SkUiChartGeometry.Bar(shown.Xs[index], span, look.Band, look.Slot, look.Slots, look.BarSpacing, SmallestBar, xAxis, yAxis, plot, look.MaximumBarWidth) is not { } bar
                || bar.Right < 0 || bar.Left > plot.Width || bar.Height <= 0)
                continue;
            var goesDown = span.To < span.From;
            if (look.Slots > 1 && bar.Width > 2 * BarGap)
                bar = new SKRect(bar.Left + BarGap / 2, bar.Top, bar.Right - BarGap / 2, bar.Bottom);
            // Exact: only the first bar of a stack starts from zero.
            if (span.From != 0 && bar.Height > 2 * BarGap)
                bar = goesDown ? new SKRect(bar.Left, bar.Top + BarGap, bar.Right, bar.Bottom) : new SKRect(bar.Left, bar.Top, bar.Right, bar.Bottom - BarGap);
            var radius = span.IsEnd ? Math.Min((float)look.BarCornerRadius, Math.Min(bar.Width / 2, bar.Height)) : 0;
            var round = new SKPoint(radius, radius);
            shape.SetRectRadii(bar, goesDown ? [default, default, round, round] : [round, round, default, default]);
            if (look.PointColors is null)
            {
                builder.AddRoundRect(shape);
                continue;
            }
            paint.Color = look.ColorOf(index);
            canvas.DrawRoundRect(shape, paint);
        }
        if (look.PointColors is not null)
            return;
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
    }
}
