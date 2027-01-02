using System.Numerics;
using MauiSkiaUi.Core;
using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// Base class of the drawn shapes (<see cref="SkUiEllipse"/>, <see cref="SkUiLine"/>, <see cref="SkUiRectangle"/>,
/// <see cref="SkUiRoundRectangle"/>, <see cref="SkUiPath"/>, <see cref="SkUiPolygon"/>, <see cref="SkUiPolyline"/>) with
/// MAUI's <c>Shape</c> API: <see cref="Fill"/> and <see cref="Stroke"/> brushes (solid colors and gradients),
/// <see cref="StrokeThickness"/>, dashes, caps, joins and <see cref="Aspect"/>. Shapes measure, stretch and place their
/// geometry as MAUI's shapes do, and are MAUI <see cref="IShape"/>s, so they also shape a <see cref="SkUiBorder"/>.
/// </summary>
/// <remarks>Input uses the rectangular arranged bounds. Image paints (MAUI's <c>ImageBrush</c> is internal) are not drawn.</remarks>
public abstract class SkUiShape : SkUiView, IShape, ISkUiShapeOutline
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiShape);

    private Brush? _fill;
    private Brush? _stroke;
    private double _strokeThickness = 1;
    private double _strokeDashOffset;
    private PenLineCap _strokeLineCap;
    private PenLineJoin _strokeLineJoin;
    private double _strokeMiterLimit = 10;
    private Stretch _aspect;
    private SkUiWeakListener<SkUiShape>? _fillListener;
    private SkUiWeakListener<SkUiShape> FillListener => _fillListener ??= new(this, static (shape, _) => shape.InvalidatePaint());
    private SkUiWeakListener<SkUiShape>? _strokeListener;
    private SkUiWeakListener<SkUiShape> StrokeListener => _strokeListener ??= new(this, static (shape, _) => shape.InvalidatePaint());
    private SkUiWeakListener<SkUiShape>? _dashListener;
    private SkUiWeakListener<SkUiShape> DashListener => _dashListener ??= new(this, static (shape, _) => shape.InvalidatePaint());

    /// <summary>Bindable <see cref="Fill"/>.</summary>
    public static readonly BindableProperty FillProperty = BindableProperty.Create(nameof(Fill), typeof(Brush), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnFillChanged((Brush?)value));
    /// <summary>Bindable <see cref="Stroke"/>.</summary>
    public static readonly BindableProperty StrokeProperty = BindableProperty.Create(nameof(Stroke), typeof(Brush), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeChanged((Brush?)value));
    /// <summary>Bindable <see cref="StrokeThickness"/>.</summary>
    public static readonly BindableProperty StrokeThicknessProperty = BindableProperty.Create(nameof(StrokeThickness), typeof(double), BindableDeclaringType, 1d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeThicknessChanged((double)value));
    /// <summary>Bindable <see cref="StrokeDashArray"/>.</summary>
    public static readonly BindableProperty StrokeDashArrayProperty = BindableProperty.Create(nameof(StrokeDashArray), typeof(DoubleCollection), BindableDeclaringType, null,
        defaultValueCreator: view => ((SkUiShape)view).UseDashArray([])!,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeDashArrayChanged((DoubleCollection?)value));
    /// <summary>Bindable <see cref="StrokeDashOffset"/>.</summary>
    public static readonly BindableProperty StrokeDashOffsetProperty = BindableProperty.Create(nameof(StrokeDashOffset), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.Finite,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeDashOffsetChanged((double)value));
    /// <summary>Bindable <see cref="StrokeLineCap"/>.</summary>
    public static readonly BindableProperty StrokeLineCapProperty = BindableProperty.Create(nameof(StrokeLineCap), typeof(PenLineCap), BindableDeclaringType, PenLineCap.Flat,
        validateValue: SkUiValidate.Defined<PenLineCap>,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeLineCapChanged((PenLineCap)value));
    /// <summary>Bindable <see cref="StrokeLineJoin"/>.</summary>
    public static readonly BindableProperty StrokeLineJoinProperty = BindableProperty.Create(nameof(StrokeLineJoin), typeof(PenLineJoin), BindableDeclaringType, PenLineJoin.Miter,
        validateValue: SkUiValidate.Defined<PenLineJoin>,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeLineJoinChanged((PenLineJoin)value));
    /// <summary>Bindable <see cref="StrokeMiterLimit"/>.</summary>
    public static readonly BindableProperty StrokeMiterLimitProperty = BindableProperty.Create(nameof(StrokeMiterLimit), typeof(double), BindableDeclaringType, 10d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnStrokeMiterLimitChanged((double)value));
    /// <summary>Bindable <see cref="Aspect"/>.</summary>
    public static readonly BindableProperty AspectProperty = BindableProperty.Create(nameof(Aspect), typeof(Stretch), BindableDeclaringType, Stretch.None,
        defaultValueCreator: view => ((SkUiShape)view).DefaultAspect,
        validateValue: SkUiValidate.Defined<Stretch>,
        propertyChanged: (view, _, value) => ((SkUiShape)view).OnAspectChanged((Stretch)value));

    /// <summary>Creates a shape with no fill and no stroke, as MAUI's shapes.</summary>
    protected SkUiShape()
    {
        _aspect = StyledOr(AspectProperty, DefaultAspect);
    }

    /// <summary>The brush that paints the interior (<c>null</c>: none). XAML accepts colors and gradients (<c>Fill="Red"</c>).</summary>
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    /// <summary>The brush that paints the outline (<c>null</c>: none).</summary>
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    /// <summary>The outline width in DIPs (1 by default, as MAUI).</summary>
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    /// <summary>Dashes and gaps of the outline, in multiples of <see cref="StrokeThickness"/> (empty: solid). XAML: <c>"4,2"</c>.</summary>
    public DoubleCollection StrokeDashArray { get => (DoubleCollection)GetValue(StrokeDashArrayProperty); set => SetValue(StrokeDashArrayProperty, value); }
    /// <summary>MAUI's <c>StrokeDashPattern</c>: <see cref="StrokeDashArray"/> as a new float array on every read (empty: solid).</summary>
    public float[] StrokeDashPattern => SkUiStrokeStyle.DashPattern(StrokeDashArray);
    /// <summary>Where the dash pattern starts, in multiples of <see cref="StrokeThickness"/>.</summary>
    public double StrokeDashOffset { get => (double)GetValue(StrokeDashOffsetProperty); set => SetValue(StrokeDashOffsetProperty, value); }
    /// <summary>The caps at the ends of open figures and dashes.</summary>
    public PenLineCap StrokeLineCap { get => (PenLineCap)GetValue(StrokeLineCapProperty); set => SetValue(StrokeLineCapProperty, value); }
    /// <summary>The joins at the vertices of the outline.</summary>
    public PenLineJoin StrokeLineJoin { get => (PenLineJoin)GetValue(StrokeLineJoinProperty); set => SetValue(StrokeLineJoinProperty, value); }
    /// <summary>The limit on the ratio of a miter join's length to half the stroke thickness (10 by default).</summary>
    public double StrokeMiterLimit { get => (double)GetValue(StrokeMiterLimitProperty); set => SetValue(StrokeMiterLimitProperty, value); }
    /// <summary>
    /// How the geometry is fitted into the bounds: <see cref="Stretch.None"/> by default; rectangles and ellipses default
    /// to <see cref="Stretch.Fill"/>, as in MAUI.
    /// </summary>
    public Stretch Aspect { get => (Stretch)GetValue(AspectProperty); set => SetValue(AspectProperty, value); }

    /// <summary>Sets the fill brush (same as the property setter).</summary>
    public SkUiShape SetFill(Brush? value) { Fill = value; return this; }
    /// <summary>Sets the stroke brush (same as the property setter).</summary>
    public SkUiShape SetStroke(Brush? value) { Stroke = value; return this; }
    /// <summary>Sets the stroke thickness (same as the property setter).</summary>
    public SkUiShape SetStrokeThickness(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); StrokeThickness = value; return this; }
    /// <summary>Sets the dash pattern, in multiples of the stroke thickness (no values: solid).</summary>
    public SkUiShape SetStrokeDashArray(params double[] value) { StrokeDashArray = [.. value]; return this; }
    /// <summary>Sets the dash pattern, in multiples of the stroke thickness (no values: solid), without a params array.</summary>
    public SkUiShape SetStrokeDashArray(params ReadOnlySpan<double> value) { StrokeDashArray = [.. value]; return this; }
    /// <summary>Sets the dash offset (same as the property setter).</summary>
    public SkUiShape SetStrokeDashOffset(double value) { SkUiValidate.ThrowIfNotFinite(value, nameof(value)); StrokeDashOffset = value; return this; }
    /// <summary>Sets the line caps (same as the property setter).</summary>
    public SkUiShape SetStrokeLineCap(PenLineCap value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); StrokeLineCap = value; return this; }
    /// <summary>Sets the line joins (same as the property setter).</summary>
    public SkUiShape SetStrokeLineJoin(PenLineJoin value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); StrokeLineJoin = value; return this; }
    /// <summary>Sets the miter limit (same as the property setter).</summary>
    public SkUiShape SetStrokeMiterLimit(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); StrokeMiterLimit = value; return this; }
    /// <summary>Sets the aspect (same as the property setter).</summary>
    public SkUiShape SetAspect(Stretch value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); Aspect = value; return this; }

    private void OnFillChanged(Brush? value)
    {
        if (!ReferenceEquals(_fill, _stroke)) // a brush used for both keeps the context while the stroke uses it
            ReleaseBrushBindingContext(_fill, value);
        _fill = value;
        FillListener.Listen(value);
        InheritBrushBindingContext(value);
        InvalidatePaint();
    }

    private void OnStrokeChanged(Brush? value)
    {
        if (!ReferenceEquals(_stroke, _fill))
            ReleaseBrushBindingContext(_stroke, value);
        var insetChanged = _stroke is null != value is null;
        _stroke = value;
        StrokeListener.Listen(value);
        InheritBrushBindingContext(value);
        if (insetChanged)
            InvalidateMeasureOverride();
        else
            InvalidatePaint();
    }

    private void OnStrokeThicknessChanged(double value) { if (_strokeThickness == value) return; _strokeThickness = value; InvalidateMeasureOverride(); }
    private void OnStrokeDashArrayChanged(DoubleCollection? value) { UseDashArray(value); InvalidatePaint(); }

    /// <summary>Draws with <paramref name="value"/> and follows changes inside it: a set array, or the default one made on the first read.</summary>
    private DoubleCollection? UseDashArray(DoubleCollection? value)
    {
        _strokeDashArray = value;
        DashListener.Listen(value);
        return value;
    }

    private DoubleCollection? _strokeDashArray; // null until set or first read
    private void OnStrokeDashOffsetChanged(double value) { _strokeDashOffset = value; InvalidatePaint(); }
    private void OnStrokeLineCapChanged(PenLineCap value) { _strokeLineCap = value; InvalidatePaint(); }
    private void OnStrokeLineJoinChanged(PenLineJoin value) { _strokeLineJoin = value; InvalidatePaint(); }
    private void OnStrokeMiterLimitChanged(double value) { _strokeMiterLimit = value; InvalidatePaint(); }
    private void OnAspectChanged(Stretch value) { if (_aspect == value) return; _aspect = value; InvalidateMeasureOverride(); }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        InheritBrushBindingContext(_fill);
        InheritBrushBindingContext(_stroke);
    }

    /// <summary>The <see cref="Aspect"/> until one is set (<see cref="Stretch.Fill"/> for rectangles and ellipses).</summary>
    private protected virtual Stretch DefaultAspect => Stretch.None;

    /// <summary>
    /// Whether the geometry is the drawing area itself (rectangles and ellipses: <see cref="CreatePath"/> gets the bounds
    /// inset by half the stroke) instead of coordinates placed into it by <see cref="Aspect"/>.
    /// </summary>
    private protected virtual bool SizesToBounds => false;

    /// <summary>The fill rule of the geometry.</summary>
    private protected virtual WindingMode Winding => WindingMode.NonZero;

    /// <summary>A transform applied to the placed geometry when drawing (MAUI's <c>Path.RenderTransform</c>).</summary>
    private protected virtual Matrix3x2? GeometryTransform => null;

    /// <summary>The geometry (MAUI's <c>GetPath</c>): in <paramref name="area"/> when <see cref="SizesToBounds"/>, else in its own coordinates.</summary>
    private protected abstract PathF CreatePath(Rect area);

    /// <summary>The inset left for the stroke (<see cref="SkUiShapeGeometry.StrokeInset"/>).</summary>
    private double StrokeInset => SkUiShapeGeometry.StrokeInset(_stroke is not null, _strokeThickness);

    /// <summary>The geometry placed in <paramref name="bounds"/>, inset by <paramref name="strokeInset"/> for the stroke.</summary>
    private PathF PlacedPath(Rect bounds, double strokeInset)
    {
        if (SizesToBounds)
            return CreatePath(bounds.Inflate(-strokeInset / 2, -strokeInset / 2));
        var path = CreatePath(bounds);
        SkUiShapeGeometry.PlaceInBounds(path, bounds, strokeInset, (SkUiCoreStretch)_aspect);
        return path;
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => SkUiShapeGeometry.Measure(
        SizesToBounds ? default : SkUiShapeGeometry.Bounds(CreatePath(default)), (SkUiCoreStretch)_aspect, StrokeInset, widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        Paint? fill = _fill; // MAUI's conversion: solid, linear and radial paints (null stays null)
        Paint? stroke = _stroke;
        var stroked = _strokeThickness > 0 && SkUiShapePainter.IsVisible(stroke);
        if (!stroked && !SkUiShapePainter.IsVisible(fill)) return;
        var bounds = new Rect(0, 0, Width, Height);
        using var path = SkUiShapeGeometry.ToSkia(PlacedPath(bounds, StrokeInset), Winding, GeometryTransform);
        SkUiShapePainter.Draw(canvas, path, fill, new SKRect(0, 0, (float)Width, (float)Height), stroked ? stroke : null, StrokeStyle());
    }

    /// <inheritdoc />
    /// <remarks>An opaque background casts from the rectangle, else an opaque fill (and stroke) from the shape itself.</remarks>
    internal override SKPath? CreateShadowOutline(float width, float height)
    {
        if (base.CreateShadowOutline(width, height) is { } background)
            return background;
        if (PaintBackground is not null)
            return null;
        Paint? fill = _fill;
        Paint? stroke = _stroke;
        var path = SkUiShapeGeometry.ToSkia(PlacedPath(new Rect(0, 0, width, height), StrokeInset), Winding, GeometryTransform);
        return SkUiShapePainter.ShapeShadowOutline(path, fill, stroke, StrokeStyle());
    }

    private SkUiStrokeStyle StrokeStyle()
    {
        var dashes = _strokeDashArray is { Count: > 0 } dashArray ? SkUiStrokeStyle.DashPattern(dashArray) : null;
        return new SkUiStrokeStyle(_strokeThickness, dashes, _strokeDashOffset, _strokeLineCap switch
        {
            PenLineCap.Round => LineCap.Round,
            PenLineCap.Square => LineCap.Square,
            _ => LineCap.Butt
        }, _strokeLineJoin switch
        {
            PenLineJoin.Round => LineJoin.Round,
            PenLineJoin.Bevel => LineJoin.Bevel,
            _ => LineJoin.Miter
        }, _strokeMiterLimit);
    }

    /// <summary>The geometry placed in <paramref name="bounds"/> inset by half the stroke, as MAUI's <c>IShape.PathForBounds</c>.</summary>
    PathF IShape.PathForBounds(Rect bounds) => PlacedPath(bounds, StrokeInset);

    /// <inheritdoc />
    WindingMode ISkUiShapeOutline.Winding => Winding;

    /// <inheritdoc />
    PathF ISkUiShapeOutline.GetOutline(Rect bounds) => PlacedPath(bounds, 0);

    /// <inheritdoc />
    bool ISkUiShapeOutline.TryGetRoundRect(out CornerRadius radii) => TryGetRoundRect(out radii);

    /// <summary>A rounded rectangle's radii: borders draw it with the look's rounded geometry.</summary>
    private protected virtual bool TryGetRoundRect(out CornerRadius radii)
    {
        radii = default;
        return false;
    }
}
