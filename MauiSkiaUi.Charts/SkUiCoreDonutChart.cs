using System.Collections;
using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A ring with a slice per item, for the parts of a whole; a pie with an <see cref="InnerRadius"/> of 0 (Core analogue of
/// <see cref="SkUiDonutChart"/>). It is as large as fits in the middle of its space, and 100 DIPs unless its parent or a size says otherwise.
/// New values are drawn at once.
/// </summary>
/// <remarks>
/// <para>The hole is free: put a text over it. Names are not drawn, so show beside it which color means what.</para>
/// <para>
/// Screen readers get the names with their values; without <see cref="SliceName"/> and <see cref="NameBinding"/> they pass over it, unless it has a
/// semantic description.
/// </para>
/// </remarks>
public class SkUiCoreDonutChart : SkUiCoreNode
{
    internal const double DefaultInnerRadius = 0.6;
    internal const double DefaultStartAngle = -90;
    private const double DefaultSize = 100;
    private const float LargestGap = 2; // between two slices: they are told apart without an outline
    private const float GapPart = 0.06f; // of the radius, for a small ring
    private const double FullCircle = 360;

    private readonly SkUiWeakListener<SkUiCoreDonutChart> _itemsListener;
    private IEnumerable? _itemsSource;
    private Func<object, double>? _sliceValue;
    private Func<object, string?>? _sliceName;
    private Func<object, Color?>? _sliceColor;
    private BindingBase? _valueBinding;
    private BindingBase? _nameBinding;
    private BindingBase? _colorBinding;
    private double _innerRadius = DefaultInnerRadius;
    private double _startAngle = DefaultStartAngle;
    private SkUiChartStyle _style = SkUiChartStyle.Default;
    private SkUiChartData? _data;

    /// <summary>Creates a donut without slices.</summary>
    public SkUiCoreDonutChart() =>
        _itemsListener = new SkUiWeakListener<SkUiCoreDonutChart>(this, static (donut, change) =>
        {
            if (change.Kind == SkUiChangeKind.Collection)
                donut.RefreshData();
        });

    /// <summary>
    /// The items, one per slice, in the direction of a clock. A collection that tells of its changes (<c>ObservableCollection</c>) is followed; after a
    /// change inside an item call <see cref="RefreshData"/>.
    /// </summary>
    public IEnumerable? ItemsSource { get => _itemsSource; set => SetItemsSource(value); }

    /// <summary>
    /// Reads how large an item's slice is, compared with the others; without it <see cref="ValueBinding"/> does, else the item is the number itself. What is
    /// not above zero has no slice; without any there is a faint ring.
    /// </summary>
    public Func<object, double>? SliceValue { get => _sliceValue; set => SetSliceValue(value); }

    /// <summary>Reads the name of an item, for screen readers; without it <see cref="NameBinding"/> does.</summary>
    public Func<object, string?>? SliceName { get => _sliceName; set => SetSliceName(value); }

    /// <summary>
    /// Reads the color of an item's slice; where it gives <c>null</c>, and without it, <see cref="ColorBinding"/> does, else the slice has the next of
    /// <see cref="SkUiChartStyle.SeriesColors"/>.
    /// </summary>
    public Func<object, Color?>? SliceColor { get => _sliceColor; set => SetSliceColor(value); }

    /// <summary>The binding that gives an item's value, e.g. <c>{Binding Count}</c>.</summary>
    public BindingBase? ValueBinding { get => _valueBinding; set => SetValueBinding(value); }

    /// <summary>The binding that gives an item's name, e.g. <c>{Binding State}</c>.</summary>
    public BindingBase? NameBinding { get => _nameBinding; set => SetNameBinding(value); }

    /// <summary>The binding that gives an item's color, a <see cref="Color"/>, e.g. <c>{Binding StateColor}</c>.</summary>
    public BindingBase? ColorBinding { get => _colorBinding; set => SetColorBinding(value); }

    /// <summary>The radius of the hole as a part of the ring's, 0 (a pie) to less than 1.</summary>
    public double InnerRadius { get => _innerRadius; set => SetInnerRadius(value); }

    /// <summary>Where the first slice starts, in degrees clockwise from 3 o'clock (default -90: the top).</summary>
    public double StartAngle { get => _startAngle; set => SetStartAngle(value); }

    /// <summary>The colors of the slices (<see cref="SkUiChartStyle.SeriesColors"/>) and of the ring without any (<see cref="SkUiChartStyle.GridLineColor"/>).</summary>
    public SkUiChartStyle ChartStyle { get => _style; set => SetChartStyle(value); }

    /// <summary>Raised when what a screen reader is told changed.</summary>
    internal event EventHandler? DescriptionChanged;

    private SkUiChartData Data => _data ??= SkUiChartReader.Read(_itemsSource, null, _sliceName, _nameBinding, _sliceValue, _valueBinding,
        readsNames: _sliceName is not null || _nameBinding is not null, _sliceColor, _colorBinding);

    /// <summary>Sets <see cref="ItemsSource"/>.</summary>
    public SkUiCoreDonutChart SetItemsSource(IEnumerable? value)
    {
        if (!SetProperty(ref _itemsSource, value, nameof(ItemsSource))) return this;
        _itemsListener.Listen(value);
        RefreshData();
        return this;
    }

    /// <summary>Sets <see cref="SliceValue"/>.</summary>
    public SkUiCoreDonutChart SetSliceValue(Func<object, double>? value) => SetReader(ref _sliceValue, value, nameof(SliceValue));

    /// <summary>Sets <see cref="SliceName"/>.</summary>
    public SkUiCoreDonutChart SetSliceName(Func<object, string?>? value) => SetReader(ref _sliceName, value, nameof(SliceName));

    /// <summary>Sets <see cref="SliceColor"/>.</summary>
    public SkUiCoreDonutChart SetSliceColor(Func<object, Color?>? value) => SetReader(ref _sliceColor, value, nameof(SliceColor));

    /// <summary>Sets <see cref="ValueBinding"/>.</summary>
    public SkUiCoreDonutChart SetValueBinding(BindingBase? value) => SetReader(ref _valueBinding, value, nameof(ValueBinding));

    /// <summary>Sets <see cref="NameBinding"/>.</summary>
    public SkUiCoreDonutChart SetNameBinding(BindingBase? value) => SetReader(ref _nameBinding, value, nameof(NameBinding));

    /// <summary>Sets <see cref="ColorBinding"/>.</summary>
    public SkUiCoreDonutChart SetColorBinding(BindingBase? value) => SetReader(ref _colorBinding, value, nameof(ColorBinding));

    /// <summary>Sets <see cref="InnerRadius"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not from 0 to less than 1.</exception>
    public SkUiCoreDonutChart SetInnerRadius(double value)
    {
        ThrowIfNotInnerRadius(value);
        if (SetProperty(ref _innerRadius, value, nameof(InnerRadius)))
            InvalidatePaint();
        return this;
    }

    /// <summary>Sets <see cref="StartAngle"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiCoreDonutChart SetStartAngle(double value)
    {
        ThrowIfNotAngle(value);
        if (SetProperty(ref _startAngle, value, nameof(StartAngle)))
            InvalidatePaint();
        return this;
    }

    /// <summary>Sets <see cref="ChartStyle"/>.</summary>
    /// <exception cref="ArgumentException">A value of the style is out of range.</exception>
    public SkUiCoreDonutChart SetChartStyle(SkUiChartStyle value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.FindInvalidValue() is { } invalid)
            throw new ArgumentException($"{invalid} is out of range.", nameof(value));
        if (SetProperty(ref _style, value, nameof(ChartStyle)))
            InvalidatePaint();
        return this;
    }

    /// <summary>Reads the items' values again, after a change that no event tells of.</summary>
    public void RefreshData()
    {
        _data = null;
        InvalidatePaint();
        InvalidateSemantics();
        DescriptionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal static bool IsInnerRadius(object? value) => value is double and >= 0 and < 1;

    internal static void ThrowIfNotInnerRadius(double value)
    {
        if (!IsInnerRadius(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "The inner radius must be from 0 to less than 1.");
    }

    internal static void ThrowIfNotAngle(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "The angle must be finite.");
    }

    /// <summary>What the donut is to a screen reader: a picture, told by its slices. Nothing without names.</summary>
    internal void Describe(SkUiSemanticsInfo info)
    {
        if (Data.Names is not { Length: > 0 } names)
            return;
        info.Role = SkUiSemanticsRole.Image;
        info.Text = string.Join(", ", names.Select((name, index) => $"{name} {Format(GetSize(Data.Ys[index]))}"));

        static string Format(double value) => value.ToString(SkUiChartScale.FormatOf(value), CultureInfo.CurrentCulture);
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        Describe(info);
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var size = Math.Min(DefaultSize, Math.Min(widthConstraint, heightConstraint));
        return new Size(size, size);
    }

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        var radius = (float)Math.Min(Frame.Width, Frame.Height) / 2;
        if (radius <= 0)
            return;
        var center = new SKPoint((float)Frame.Width / 2, (float)Frame.Height / 2);
        var hole = radius * (float)_innerRadius;
        var sizes = Array.ConvertAll(Data.Ys, GetSize);
        var largest = sizes.Length == 0 ? 0 : sizes.Max();
        using var paint = new SKPaint { IsAntialias = true };
        if (largest <= 0)
        {
            paint.Color = ToSkColor(_style.GetGridLineColor(EffectiveColorScheme));
            PaintRing(canvas, center, radius, hole, paint);
            return;
        }
        // Compared with the largest one first: a sum of huge values is infinite.
        var total = sizes.Sum(size => size / largest);
        var isWhole = sizes.Count(size => size > 0) == 1;
        var gap = Math.Min(LargestGap, radius * GapPart);
        var start = _startAngle % FullCircle;
        for (var index = 0; index < sizes.Length; index++)
        {
            if (sizes[index] <= 0)
                continue;
            paint.Color = ToSkColor(Data.Colors?[index] ?? _style.GetSeriesColor(index, EffectiveColorScheme));
            if (isWhole)
            {
                PaintRing(canvas, center, radius, hole, paint);
                return;
            }
            var sweep = sizes[index] / largest / total * FullCircle;
            PaintSlice(canvas, center, radius, hole, (float)start, (float)sweep, gap, paint);
            start += sweep;
        }
    }

    private static double GetSize(double value) => double.IsFinite(value) ? Math.Max(0, value) : 0;

    private static void PaintRing(SKCanvas canvas, SKPoint center, float radius, float hole, SKPaint paint)
    {
        using var outer = new SKRoundRect();
        using var inner = new SKRoundRect();
        outer.SetOval(Circle(center, radius));
        inner.SetOval(Circle(center, hole));
        if (hole > 0)
            canvas.DrawRoundRectDifference(outer, inner, paint);
        else
            canvas.DrawRoundRect(outer, paint);
    }

    /// <summary>A slice, with half of the gap free on both sides. The gap is as wide at the hole as at the edge; a pie's slices meet in the middle.</summary>
    private static void PaintSlice(SKCanvas canvas, SKPoint center, float radius, float hole, float start, float sweep, float gap, SKPaint paint)
    {
        // A slice hardly wider than the gap keeps half of its own width, so it can be seen.
        var outside = Math.Min(HalfGap(radius), sweep / 4);
        var inside = Math.Min(HalfGap(hole), sweep / 2);
        using var builder = new SKPathBuilder();
        builder.ArcTo(Circle(center, radius), start + outside, sweep - 2 * outside, forceMoveTo: true);
        if (hole > 0)
            builder.ArcTo(Circle(center, hole), start + sweep - inside, 2 * inside - sweep, forceMoveTo: false);
        else
            builder.LineTo(center);
        builder.Close();
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);

        float HalfGap(float at) => at <= gap / 2 ? float.PositiveInfinity : (float)(Math.Asin(gap / 2 / at) * 180 / Math.PI);
    }

    private static SKRect Circle(SKPoint center, float radius) => new(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);

    private SkUiCoreDonutChart SetReader<T>(ref T? field, T? value, string name) where T : class
    {
        if (SetProperty(ref field, value, name))
            RefreshData();
        return this;
    }
}
