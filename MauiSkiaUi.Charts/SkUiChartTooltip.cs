using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>A dot of the selection: where, and in which color.</summary>
internal readonly record struct SkUiChartDot(SKPoint Center, SKColor Color);

/// <summary>Marks the x the tooltip is about: a line with a dot on each series, or a band over its bars.</summary>
internal sealed class SkUiChartSelectionNode : SkUiChartPlotNode
{
    private const float Ring = 2;
    private SKRect _band;
    private bool _isBand;
    private SKColor _color;
    private SKColor _surface;
    private float _radius;
    private SkUiChartDot[] _dots = [];

    /// <param name="x">Where the line is.</param>
    /// <param name="bandWidth">The width of the band; 0: a line.</param>
    /// <param name="height">The plot's height.</param>
    /// <param name="dots">The points of the lines there.</param>
    /// <param name="color">Color of the line or band.</param>
    /// <param name="surface">Color of the ring around the dots.</param>
    /// <param name="dotSize">Diameter of a dot.</param>
    public void Update(float x, double bandWidth, float height, SkUiChartDot[] dots, Color color, Color surface, double dotSize)
    {
        var band = new SKRect(x - (float)bandWidth / 2, 0, x + (float)bandWidth / 2, height);
        var (line, ring, radius, isBand) = (ToSkColor(color), ToSkColor(surface), (float)dotSize / 2, bandWidth > 0);
        // Exact: the same point gives the same numbers.
        if (band == _band && isBand == _isBand && line == _color && ring == _surface && radius == _radius && dots.AsSpan().SequenceEqual(_dots))
            return;
        (_band, _isBand, _color, _surface, _radius, _dots) = (band, isBand, line, ring, radius, dots);
        InvalidatePaint();
    }

    protected override void PaintPlot(SKCanvas canvas, SKSize plot)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = _color };
        if (_isBand)
            canvas.DrawRect(_band, paint);
        else
        {
            paint.StrokeWidth = 1;
            canvas.DrawLine(_band.MidX, 0, _band.MidX, plot.Height, paint);
        }
        foreach (var dot in _dots)
        {
            paint.Color = _surface;
            canvas.DrawCircle(dot.Center, _radius + Ring, paint);
            paint.Color = dot.Color;
            canvas.DrawCircle(dot.Center, _radius, paint);
        }
    }
}

/// <summary>A series's row in the tooltip.</summary>
internal readonly record struct SkUiChartTooltipRow(string? Name, string Value, Color Color, bool IsLine);

/// <summary>The box with the values at an x: its title, and a row per series.</summary>
internal sealed class SkUiChartTooltipNode : SkUiCorePanel
{
    private const double Inset = 8;
    private const double RowSpacing = 4;
    private const double MarkSpacing = 6;
    private const double ValueSpacing = 12;
    private const float Corner = 6;
    private readonly SkUiCoreLabel _title = CreateLabel();
    private readonly List<(SkUiChartSwatchNode Mark, SkUiCoreLabel Name, SkUiCoreLabel Value)> _rows = [];
    private SKColor _fill;
    private SKColor _stroke;

    public SkUiChartTooltipNode()
    {
        SetInputTransparent(true);
        Add(_title);
    }

    /// <summary>The texts it shows, for tests.</summary>
    internal string[] Texts => [_title.Text ?? "", .. _rows.Select(row => $"{row.Name.Text} {row.Value.Text}".Trim())];

    public void Update(string title, IReadOnlyList<SkUiChartTooltipRow> rows, Color fill, Color stroke, Action<SkUiCoreLabel> setStyle)
    {
        var (nextFill, nextStroke) = (ToSkColor(fill), ToSkColor(stroke));
        if (nextFill != _fill || nextStroke != _stroke)
        {
            (_fill, _stroke) = (nextFill, nextStroke);
            InvalidatePaint();
        }
        _title.SetText(title);
        setStyle(_title);
        while (_rows.Count > rows.Count)
        {
            var (mark, name, value) = _rows[^1];
            _rows.RemoveAt(_rows.Count - 1);
            Remove(mark);
            Remove(name);
            Remove(value);
        }
        while (_rows.Count < rows.Count)
        {
            var row = (Mark: new SkUiChartSwatchNode(), Name: CreateLabel(), Value: CreateLabel());
            _rows.Add(row);
            Add(row.Mark);
            Add(row.Name);
            Add(row.Value);
        }
        for (var index = 0; index < rows.Count; index++)
        {
            var (mark, name, value) = _rows[index];
            mark.Update(rows[index].Color, rows[index].IsLine);
            name.SetText(rows[index].Name ?? "");
            value.SetText(rows[index].Value);
            setStyle(name);
            setStyle(value);
        }
    }

    public void SetDirections(SkUiTextDirection title, SkUiTextDirection values)
    {
        _title.SetTextDirection(title);
        foreach (var row in _rows)
            row.Value.SetTextDirection(values);
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var room = Math.Max(0, widthConstraint - 2 * Inset);
        var title = _title.Measure(room, double.PositiveInfinity);
        var (width, height) = (title.Width, title.Height);
        foreach (var row in _rows)
        {
            var (mark, name, value) = Measure(row, room);
            width = Math.Max(width, mark.Width + MarkSpacing + (name.Width > 0 ? name.Width + ValueSpacing : 0) + value.Width);
            height += RowSpacing + Math.Max(mark.Height, Math.Max(name.Height, value.Height));
        }
        return new Size(width + 2 * Inset, height + 2 * Inset);
    }

    protected override void ArrangeContent(Size size)
    {
        var room = Math.Max(0, size.Width - 2 * Inset);
        var title = _title.Measure(room, double.PositiveInfinity);
        _title.Arrange(new Rect(Inset, Inset, title.Width, title.Height));
        var top = Inset + title.Height;
        foreach (var row in _rows)
        {
            var (mark, name, value) = Measure(row, room);
            var height = Math.Max(mark.Height, Math.Max(name.Height, value.Height));
            top += RowSpacing;
            row.Mark.Arrange(new Rect(Inset, top + (height - mark.Height) / 2, mark.Width, mark.Height));
            row.Name.Arrange(new Rect(Inset + mark.Width + MarkSpacing, top + (height - name.Height) / 2, name.Width, name.Height));
            row.Value.Arrange(new Rect(size.Width - Inset - value.Width, top + (height - value.Height) / 2, value.Width, value.Height));
            top += height;
        }
    }

    /// <summary>The value has its room first: a long name is cut, never a number.</summary>
    private static (Size Mark, Size Name, Size Value) Measure((SkUiChartSwatchNode Mark, SkUiCoreLabel Name, SkUiCoreLabel Value) row, double room)
    {
        var mark = row.Mark.Measure(double.PositiveInfinity, double.PositiveInfinity);
        var value = row.Value.Measure(double.PositiveInfinity, double.PositiveInfinity);
        var name = string.IsNullOrEmpty(row.Name.Text)
            ? Size.Zero
            : row.Name.Measure(Math.Max(0, room - mark.Width - MarkSpacing - ValueSpacing - value.Width), double.PositiveInfinity);
        return (mark, name, value);
    }

    protected override void OnPaintContent(SKCanvas canvas)
    {
        var box = new SKRect(0.5f, 0.5f, (float)Frame.Width - 0.5f, (float)Frame.Height - 0.5f);
        using var paint = new SKPaint { IsAntialias = true, Color = _fill };
        canvas.DrawRoundRect(box, Corner, Corner, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 1;
        paint.Color = _stroke;
        canvas.DrawRoundRect(box, Corner, Corner, paint);
    }

    private static SkUiCoreLabel CreateLabel() => new SkUiCoreLabel().SetMaxLines(1).SetLineBreakMode(LineBreakMode.TailTruncation);
}
