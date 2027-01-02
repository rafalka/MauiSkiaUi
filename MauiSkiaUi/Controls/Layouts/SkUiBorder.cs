using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A single-child host with a drawn outline, as MAUI's <c>Border</c>: the background fills the <see cref="StrokeShape"/>
/// (any shape of either drawn layer or MAUI's, <c>"RoundRectangle 10"</c> in XAML; without one, a rectangle rounded by
/// <see cref="CornerRadius"/>), the <see cref="Stroke"/> brush outlines it with dashes, caps and joins, and the content sits
/// inside <see cref="SkUiContentView.Padding"/> plus the stroke and is clipped to the stroke's inner edge.
/// </summary>
/// <remarks>
/// As MAUI on Android and Windows, the stroke is centered on the shape fitted into the bounds inset by half the stroke, so
/// it stays inside the bounds. Input uses the rectangular arranged bounds.
/// </remarks>
public class SkUiBorder : SkUiContentView
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiBorder);

    private Brush? _stroke;
    private double _strokeThickness = 1;
    private double _strokeDashOffset;
    private PenLineCap _strokeLineCap;
    private PenLineJoin _strokeLineJoin;
    private double _strokeMiterLimit = 10;
    private CornerRadius _cornerRadius;
    private IShape? _strokeShape;
    private readonly SkUiBorderGeometry _geometry = new();
    private SkUiWeakListener<SkUiBorder>? _strokeListener;
    private SkUiWeakListener<SkUiBorder> StrokeListener => _strokeListener ??= new(this, static (border, _) => border.InvalidatePaint());
    private SkUiWeakListener<SkUiBorder>? _dashListener;
    private SkUiWeakListener<SkUiBorder> DashListener => _dashListener ??= new(this, static (border, _) => border.InvalidatePaint());
    private SkUiWeakListener<SkUiBorder>? _shapeListener;
    private SkUiWeakListener<SkUiBorder> ShapeListener => _shapeListener ??= new(this, static (border, change) => border.OnStrokeShapeEdited(change.PropertyName));

    /// <summary>Bindable <see cref="StrokeShape"/>.</summary>
    public static readonly BindableProperty StrokeShapeProperty = BindableProperty.Create(nameof(StrokeShape), typeof(IShape), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeShapeChanged((IShape?)value));
    /// <summary>Bindable <see cref="Stroke"/>.</summary>
    public static readonly BindableProperty StrokeProperty = BindableProperty.Create(nameof(Stroke), typeof(Brush), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeChanged((Brush?)value));
    /// <summary>Bindable <see cref="StrokeThickness"/>.</summary>
    public static readonly BindableProperty StrokeThicknessProperty = BindableProperty.Create(nameof(StrokeThickness), typeof(double), BindableDeclaringType, 1d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeThicknessChanged((double)value),
        coerceValue: (view, value) => ((SkUiBorder)view).OnSetOrCleared(StrokeThicknessProperty!, value)); // runs once the field is set
    /// <summary>Bindable <see cref="StrokeDashArray"/>.</summary>
    public static readonly BindableProperty StrokeDashArrayProperty = BindableProperty.Create(nameof(StrokeDashArray), typeof(DoubleCollection), BindableDeclaringType, null,
        defaultValueCreator: view => ((SkUiBorder)view).UseDashArray([])!,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeDashArrayChanged((DoubleCollection?)value));
    /// <summary>Bindable <see cref="StrokeDashOffset"/>.</summary>
    public static readonly BindableProperty StrokeDashOffsetProperty = BindableProperty.Create(nameof(StrokeDashOffset), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.Finite,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeDashOffsetChanged((double)value));
    /// <summary>Bindable <see cref="StrokeLineCap"/>.</summary>
    public static readonly BindableProperty StrokeLineCapProperty = BindableProperty.Create(nameof(StrokeLineCap), typeof(PenLineCap), BindableDeclaringType, PenLineCap.Flat,
        validateValue: SkUiValidate.Defined<PenLineCap>,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeLineCapChanged((PenLineCap)value));
    /// <summary>Bindable <see cref="StrokeLineJoin"/>.</summary>
    public static readonly BindableProperty StrokeLineJoinProperty = BindableProperty.Create(nameof(StrokeLineJoin), typeof(PenLineJoin), BindableDeclaringType, PenLineJoin.Miter,
        validateValue: SkUiValidate.Defined<PenLineJoin>,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeLineJoinChanged((PenLineJoin)value));
    /// <summary>Bindable <see cref="StrokeMiterLimit"/>.</summary>
    public static readonly BindableProperty StrokeMiterLimitProperty = BindableProperty.Create(nameof(StrokeMiterLimit), typeof(double), BindableDeclaringType, 10d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnStrokeMiterLimitChanged((double)value));
    /// <summary>Bindable <see cref="CornerRadius"/>.</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(CornerRadius), BindableDeclaringType, default(CornerRadius),
        validateValue: SkUiValidate.CornerRadii,
        propertyChanged: (view, _, value) => ((SkUiBorder)view).OnCornerRadiusChanged((CornerRadius)value),
        coerceValue: (view, value) => ((SkUiBorder)view).OnSetOrCleared(CornerRadiusProperty!, value)); // runs once the field is set

    /// <summary>Creates a border that paints fill in <see cref="SkUiView.PaintBackground"/> and stroke in <see cref="SkUiView.PaintOverlay"/> (after content).</summary>
    public SkUiBorder()
    {
        _backgroundPainter = PaintBorderBackground;
        _overlayPainter = PaintBorderOverlay;
        SetPaintBackground(_backgroundPainter);
        SetPaintOverlay(_overlayPainter);
    }

    private readonly Action<SKCanvas> _backgroundPainter;
    private readonly Action<SKCanvas> _overlayPainter;

    /// <summary>
    /// The shape of the outline: a shape of either drawn layer (<see cref="SkUiRoundRectangle"/>, <see cref="SkUiEllipse"/>,
    /// <see cref="SkUiPath"/>, …), MAUI's own (<c>RoundRectangle</c>, …) or any <see cref="IShape"/>. XAML takes MAUI's
    /// markup: <c>"RoundRectangle 10"</c>, <c>"Ellipse"</c>, <c>"Path M 0,0 …"</c>. <c>null</c> (default): a rectangle rounded by
    /// <see cref="CornerRadius"/>, which is MAUI's default rectangle until a radius is set.
    /// </summary>
    [System.ComponentModel.TypeConverter(typeof(StrokeShapeTypeConverter))]
    public IShape? StrokeShape { get => (IShape?)GetValue(StrokeShapeProperty); set => SetValue(StrokeShapeProperty, value); }
    /// <summary>The brush of the outline (<c>null</c>: none). XAML accepts colors and gradients.</summary>
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    /// <summary>The outline width in DIPs (1 by default, as MAUI); the content is inset by it.</summary>
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    /// <summary>Dashes and gaps of the outline, in multiples of <see cref="StrokeThickness"/> (empty: solid). XAML: <c>"4,2"</c>.</summary>
    public DoubleCollection StrokeDashArray { get => (DoubleCollection)GetValue(StrokeDashArrayProperty); set => SetValue(StrokeDashArrayProperty, value); }
    /// <summary>MAUI's <c>StrokeDashPattern</c>: <see cref="StrokeDashArray"/> as a new float array on every read (empty: solid).</summary>
    public float[] StrokeDashPattern => SkUiStrokeStyle.DashPattern(StrokeDashArray);
    /// <summary>Where the dash pattern starts, in multiples of <see cref="StrokeThickness"/>.</summary>
    public double StrokeDashOffset { get => (double)GetValue(StrokeDashOffsetProperty); set => SetValue(StrokeDashOffsetProperty, value); }
    /// <summary>The caps of the dashes.</summary>
    public PenLineCap StrokeLineCap { get => (PenLineCap)GetValue(StrokeLineCapProperty); set => SetValue(StrokeLineCapProperty, value); }
    /// <summary>The joins at the corners of the outline.</summary>
    public PenLineJoin StrokeLineJoin { get => (PenLineJoin)GetValue(StrokeLineJoinProperty); set => SetValue(StrokeLineJoinProperty, value); }
    /// <summary>The limit on the ratio of a miter join's length to half the stroke thickness (10 by default).</summary>
    public double StrokeMiterLimit { get => (double)GetValue(StrokeMiterLimitProperty); set => SetValue(StrokeMiterLimitProperty, value); }
    /// <summary>
    /// Per-corner radii of the outline when no <see cref="StrokeShape"/> is set (SkiaUi shorthand for
    /// <c>StrokeShape="RoundRectangle …"</c>; <c>"10"</c> or <c>"16,4,4,16"</c> in XAML: top-left, top-right, bottom-left,
    /// bottom-right). 0 by default: a rectangle, as MAUI's default shape.
    /// </summary>
    public CornerRadius CornerRadius { get => (CornerRadius)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    /// <summary>Sets the outline shape (same as the property setter).</summary>
    public SkUiBorder SetStrokeShape(IShape? value) { StrokeShape = value; return this; }
    /// <summary>Sets the outline brush (same as the property setter).</summary>
    public SkUiBorder SetStroke(Brush? value) { Stroke = value; return this; }
    /// <summary>Sets the outline width (same as the property setter).</summary>
    public SkUiBorder SetStrokeThickness(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); StrokeThickness = value; return this; }
    /// <summary>Sets the dash pattern, in multiples of the stroke thickness (no values: solid).</summary>
    public SkUiBorder SetStrokeDashArray(params double[] value) { StrokeDashArray = [.. value]; return this; }
    /// <summary>Sets the dash pattern, in multiples of the stroke thickness (no values: solid), without a params array.</summary>
    public SkUiBorder SetStrokeDashArray(params ReadOnlySpan<double> value) { StrokeDashArray = [.. value]; return this; }
    /// <summary>Sets the dash offset (same as the property setter).</summary>
    public SkUiBorder SetStrokeDashOffset(double value) { SkUiValidate.ThrowIfNotFinite(value, nameof(value)); StrokeDashOffset = value; return this; }
    /// <summary>Sets the dash caps (same as the property setter).</summary>
    public SkUiBorder SetStrokeLineCap(PenLineCap value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); StrokeLineCap = value; return this; }
    /// <summary>Sets the corner joins (same as the property setter).</summary>
    public SkUiBorder SetStrokeLineJoin(PenLineJoin value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); StrokeLineJoin = value; return this; }
    /// <summary>Sets the miter limit (same as the property setter).</summary>
    public SkUiBorder SetStrokeMiterLimit(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); StrokeMiterLimit = value; return this; }
    /// <summary>Sets a uniform corner radius (same as the property setter).</summary>
    public SkUiBorder SetCornerRadius(double uniformRadius) => SetCornerRadius(new CornerRadius(uniformRadius));
    /// <summary>Sets independent corner radii (same as the property setter).</summary>
    public SkUiBorder SetCornerRadius(CornerRadius value) { SkUiCornerRadii.Validate(value, nameof(value)); CornerRadius = value; return this; }

    private void OnStrokeShapeChanged(IShape? value)
    {
        if (!ReferenceEquals(_strokeShape, value))
            ReleaseBindingContext(_strokeShape as BindableObject);
        _strokeShape = value;
        ShapeListener.Listen(value);
        if (value is BindableObject bindable)
            SetInheritedBindingContext(bindable, BindingContext);
        InvalidateShape();
    }

    /// <summary>A property of the stroke shape changed (its corner radius, points, data, …).</summary>
    private void OnStrokeShapeEdited(string? propertyName)
    {
        if (propertyName is nameof(Window) or nameof(Parent) or nameof(BindingContext)) return;
        _geometry.Invalidate();
        InvalidateShape();
    }

    private void OnStrokeChanged(Brush? value)
    {
        // A brush that is also the background keeps the context (MAUI gives the background one too).
        if (!ReferenceEquals(_stroke, value) && !ReferenceEquals(_stroke, Background) && (_stroke is GradientBrush || _stroke?.GetType() == typeof(SolidColorBrush)))
            ReleaseBindingContext(_stroke);
        _stroke = value;
        StrokeListener.Listen(value);
        if (value is GradientBrush || value?.GetType() == typeof(SolidColorBrush))
            SetInheritedBindingContext(value, BindingContext);
        InvalidatePaint();
    }

    private void OnStrokeThicknessChanged(double value)
    {
        _strokeThickness = value;
        InvalidateMeasureOverride(); // the content is inset by the stroke
        InvalidateRender(Rendering.SkUiRenderDirty.Props);
    }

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

    private void OnCornerRadiusChanged(CornerRadius value)
    {
        _cornerRadius = value;
        InvalidateShape();
    }

    /// <summary>The outline changed: repaint and re-clip the content.</summary>
    private protected void InvalidateShape()
    {
        InvalidatePaint();
        InvalidateRender(Rendering.SkUiRenderDirty.Props);
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (_strokeShape is BindableObject shape)
            SetInheritedBindingContext(shape, BindingContext);
        if (_stroke is GradientBrush || _stroke?.GetType() == typeof(SolidColorBrush))
            SetInheritedBindingContext(_stroke, BindingContext);
    }

    /// <summary>As MAUI's Border, the content sits inside the padding plus the stroke.</summary>
    private protected override Thickness ContentInset => Padding + OutlineThickness;

    /// <summary>The paint the outline is stroked with (<see cref="Stroke"/>; subclasses may supply a default).</summary>
    private protected virtual Paint? OutlinePaint => _stroke;

    /// <summary>The width the outline is stroked with and the content inset by (<see cref="StrokeThickness"/>).</summary>
    private protected virtual double OutlineThickness => _strokeThickness;

    /// <summary>The radii of the outline without a <see cref="StrokeShape"/>, for a border of that size (<see cref="CornerRadius"/>).</summary>
    private protected virtual CornerRadius OutlineCornerRadius(double width, double height) => _cornerRadius;

    /// <summary>The fill of the outline (<see cref="VisualElement.Background"/>, else <see cref="VisualElement.BackgroundColor"/>; <c>null</c>: none).</summary>
    private protected virtual SkUiFill? BorderFill => ResolveBackgroundFill();

    /// <summary>
    /// Fills the outline with the background (a solid color or a gradient; registered as <see cref="SkUiView.PaintBackground"/>).
    /// Subclasses may call or re-register this painter.
    /// </summary>
    protected void PaintBorderBackground(SKCanvas canvas)
    {
        if (BorderFill is not { IsVisible: true } fill) return;
        SkUiShapePainter.Fill(canvas, Outline(), fill, new SKRect(0, 0, (float)Width, (float)Height));
    }

    /// <inheritdoc />
    internal override void ReleaseDrawingResources()
    {
        base.ReleaseDrawingResources();
        _geometry.Release();
    }

    /// <inheritdoc />
    /// <remarks>An opaque background casts the shadow from the outline (with an opaque stroke, its outer edge), as MAUI on Android.</remarks>
    internal override SKPath? CreateShadowOutline(float width, float height)
    {
        if (!ReferenceEquals(PaintBackground, _backgroundPainter) || !ReferenceEquals(PaintOverlay, _overlayPainter))
            return null;
        return SkUiBorderGeometry.ShadowOutline(Outline(), BorderFill?.ToPaint(), OutlinePaint, OutlineThickness);
    }

    /// <summary>
    /// Strokes the outline, registered as <see cref="SkUiView.PaintOverlay"/> so opaque content cannot cover the border.
    /// </summary>
    protected void PaintBorderOverlay(SKCanvas canvas)
    {
        var stroke = OutlinePaint;
        if (OutlineThickness > 0 && SkUiShapePainter.IsVisible(stroke))
            SkUiShapePainter.Stroke(canvas, Outline(), stroke, new SKRect(0, 0, (float)Width, (float)Height), StrokeStyle());
        PaintOverOutline(canvas);
    }

    /// <summary>Draws over the stroked outline (an avatar's badge); nothing by default.</summary>
    private protected virtual void PaintOverOutline(SKCanvas canvas) { }

    private SKPath Outline() => _geometry.Outline(_strokeShape, OutlineCornerRadius(Width, Height), (float)Width, (float)Height, OutlineThickness);

    /// <summary>
    /// The inside of the stroke at the current size, to clip what the border draws itself while recording (children are
    /// clipped by the compositor). The path is the one committed for the children: recording copies it, never dispose it.
    /// </summary>
    private protected SKPath ContentClip() =>
        _geometry.ContentClip(_strokeShape, OutlineCornerRadius(Width, Height), (float)Width, (float)Height, OutlineThickness);

    private SkUiStrokeStyle StrokeStyle()
    {
        var dashes = _strokeDashArray is { Count: > 0 } dashArray ? SkUiStrokeStyle.DashPattern(dashArray) : null;
        return new SkUiStrokeStyle(OutlineThickness, dashes, _strokeDashOffset,
            _strokeLineCap switch { PenLineCap.Round => LineCap.Round, PenLineCap.Square => LineCap.Square, _ => LineCap.Butt },
            _strokeLineJoin switch { PenLineJoin.Round => LineJoin.Round, PenLineJoin.Bevel => LineJoin.Bevel, _ => LineJoin.Miter },
            _strokeMiterLimit);
    }

    /// <inheritdoc />
    internal override CornerRadius PressEffectCornerRadii => _strokeShape switch
    {
        null => OutlineCornerRadius(Width, Height),
        RoundRectangle shape => shape.CornerRadius,
        SkUiRoundRectangle shape => shape.CornerRadius,
        _ => default
    };

    /// <summary>Clips children to the inside of the stroke (applied by the compositor).</summary>
    internal override void OnGetRenderProps(ref MauiSkiaUi.Rendering.SkUiRenderProps props) =>
        props.ChildrenClipPath = _geometry.ContentClip(_strokeShape, OutlineCornerRadius(props.Width, props.Height), props.Width, props.Height, OutlineThickness);
}
