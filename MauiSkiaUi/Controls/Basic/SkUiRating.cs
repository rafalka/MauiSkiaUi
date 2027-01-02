using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// A drawn rating (1.20): <see cref="Maximum"/> items (the look's stars, or <see cref="Shape"/>) filled up to <see cref="Value"/>,
/// in steps of <see cref="Precision"/>. A tap or a drag along it sets the value; <see cref="IsReadOnly"/> only shows it. Drawn by
/// <see cref="SkUiLook.DrawRatingItem"/>. User changes are written back, so two-way bindings see them.
/// </summary>
public class SkUiRating : SkUiView, ISkUiKeyHandler
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiRating);

    private double _value;
    private double _requestedValue;
    private bool _recoercing;
    private int _maximum = 5;
    private SkUiRatingPrecision _precision;
    private bool _isReadOnly;
    private double _itemSize = 24;
    private double _spacing = 4;
    private PathF? _shape;
    private Color? _filledColor;
    private Color? _emptyColor;
    private SkUiSliderGestureRecognizer? _gesture;

    /// <summary>Bindable <see cref="Value"/> (two-way by default).</summary>
    public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), BindableDeclaringType, 0d, BindingMode.TwoWay,
        validateValue: SkUiValidate.Finite,
        coerceValue: (view, value) => ((SkUiRating)view).CoerceValue((double)value),
        propertyChanged: (view, _, value) => ((SkUiRating)view).ApplyValue((double)value));

    /// <summary>Bindable <see cref="Maximum"/>.</summary>
    public static readonly BindableProperty MaximumProperty = BindableProperty.Create(nameof(Maximum), typeof(int), BindableDeclaringType, 5,
        validateValue: SkUiValidate.PositiveNumber<int>,
        propertyChanged: (view, _, value) => ((SkUiRating)view).OnMaximumChanged((int)value));

    /// <summary>Bindable <see cref="Precision"/>.</summary>
    public static readonly BindableProperty PrecisionProperty = BindableProperty.Create(nameof(Precision), typeof(SkUiRatingPrecision), BindableDeclaringType,
        SkUiRatingPrecision.Full, validateValue: SkUiValidate.Defined<SkUiRatingPrecision>,
        propertyChanged: (view, _, value) => ((SkUiRating)view).OnPrecisionChanged((SkUiRatingPrecision)value));

    /// <summary>Bindable <see cref="IsReadOnly"/>.</summary>
    public static readonly BindableProperty IsReadOnlyProperty = BindableProperty.Create(nameof(IsReadOnly), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiRating)view).OnIsReadOnlyChanged((bool)value));

    /// <summary>Bindable <see cref="ItemSize"/>.</summary>
    public static readonly BindableProperty ItemSizeProperty = BindableProperty.Create(nameof(ItemSize), typeof(double), BindableDeclaringType, 24d,
        validateValue: SkUiValidate.FinitePositive, propertyChanged: (view, _, value) => ((SkUiRating)view).OnSizeChanged(ref ((SkUiRating)view)._itemSize, (double)value));

    /// <summary>Bindable <see cref="Spacing"/>.</summary>
    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), BindableDeclaringType, 4d,
        validateValue: SkUiValidate.NonNegative, propertyChanged: (view, _, value) => ((SkUiRating)view).OnSizeChanged(ref ((SkUiRating)view)._spacing, (double)value));

    /// <summary>Bindable <see cref="Shape"/>.</summary>
    public static readonly BindableProperty ShapeProperty = BindableProperty.Create(nameof(Shape), typeof(Geometry), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiRating)view).OnShapeChanged((Geometry?)value));

    /// <summary>Bindable <see cref="FilledColor"/>.</summary>
    public static readonly BindableProperty FilledColorProperty = BindableProperty.Create(nameof(FilledColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiRating)view).OnColorChanged(ref ((SkUiRating)view)._filledColor, (Color?)value));

    /// <summary>Bindable <see cref="EmptyColor"/>.</summary>
    public static readonly BindableProperty EmptyColorProperty = BindableProperty.Create(nameof(EmptyColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiRating)view).OnColorChanged(ref ((SkUiRating)view)._emptyColor, (Color?)value));

    /// <summary>
    /// The rating (default 0), between 0 and <see cref="Maximum"/> on the steps of <see cref="Precision"/>. The requested value is
    /// kept and comes back when <see cref="Maximum"/> or <see cref="Precision"/> allows it again (XAML property order does not matter).
    /// </summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>How many items (default 5; at least 1).</summary>
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>Whole items (default), halves, or any value (drawn as a partial fill).</summary>
    public SkUiRatingPrecision Precision { get => (SkUiRatingPrecision)GetValue(PrecisionProperty); set => SetValue(PrecisionProperty, value); }

    /// <summary>Whether the rating only shows its value: no input, no keyboard focus, read by screen readers without actions (default <c>false</c>).</summary>
    public bool IsReadOnly { get => (bool)GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

    /// <summary>The side of each item's square, in DIPs (default 24).</summary>
    public double ItemSize { get => (double)GetValue(ItemSizeProperty); set => SetValue(ItemSizeProperty, value); }

    /// <summary>The gap between items, in DIPs (default 4).</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>The items' shape, fitted into each square keeping its proportions (default <c>null</c>: the look's star).</summary>
    public Geometry? Shape { get => (Geometry?)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

    /// <summary>The filled color (default the look's <see cref="SkUiLook.DefaultRatingFilledColor"/>, the accent).</summary>
    [AllowNull]
    public Color FilledColor { get => (Color?)GetValue(FilledColorProperty) ?? SkUiLookScope.Resolve(this).DefaultRatingFilledColor; set => SetValue(FilledColorProperty, value); }

    /// <summary>The empty color (default the look's <see cref="SkUiLook.DefaultRatingEmptyColor"/>).</summary>
    [AllowNull]
    public Color EmptyColor { get => (Color?)GetValue(EmptyColorProperty) ?? SkUiLookScope.Resolve(this).DefaultRatingEmptyColor; set => SetValue(EmptyColorProperty, value); }

    /// <summary>Raised when <see cref="Value"/> changes, from code or from input.</summary>
    public event EventHandler<ValueChangedEventArgs>? ValueChanged;

    /// <summary>Sets the value (same as the property setter; throws when not finite).</summary>
    public SkUiRating SetRatingValue(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        Value = value;
        return this;
    }

    /// <summary>Sets the number of items (same as the property setter; throws below 1).</summary>
    public SkUiRating SetMaximum(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        Maximum = value;
        return this;
    }

    /// <summary>Sets the precision (same as the property setter).</summary>
    public SkUiRating SetPrecision(SkUiRatingPrecision value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        Precision = value;
        return this;
    }

    /// <summary>Sets whether the rating only shows its value (same as the property setter).</summary>
    public SkUiRating SetIsReadOnly(bool value) { IsReadOnly = value; return this; }

    /// <summary>Sets the item size (same as the property setter; throws when not positive and finite).</summary>
    public SkUiRating SetItemSize(double value)
    {
        SkUiValidate.ThrowIfNotFinitePositive(value, nameof(value));
        ItemSize = value;
        return this;
    }

    /// <summary>Sets the spacing (same as the property setter; throws when negative or not finite).</summary>
    public SkUiRating SetSpacing(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        Spacing = value;
        return this;
    }

    /// <summary>Sets the shape (same as the property setter).</summary>
    public SkUiRating SetShape(Geometry? value) { Shape = value; return this; }

    /// <summary>Sets the filled color (same as the property setter).</summary>
    public SkUiRating SetFilledColor(Color value) { ArgumentNullException.ThrowIfNull(value); FilledColor = value; return this; }

    /// <summary>Sets the empty color (same as the property setter).</summary>
    public SkUiRating SetEmptyColor(Color value) { ArgumentNullException.ThrowIfNull(value); EmptyColor = value; return this; }

    private void OnColorChanged(ref Color? field, Color? value)
    {
        field = value;
        InvalidatePaint();
    }

    private void OnSizeChanged(ref double field, double value)
    {
        field = value;
        InvalidateMeasureOverride();
    }

    private void OnShapeChanged(Geometry? value)
    {
        if (value is null)
            _shape = null;
        else
        {
            var path = new PathF();
            value.AppendPath(path);
            _shape = path;
        }
        InvalidatePaint();
    }

    private void OnIsReadOnlyChanged(bool value)
    {
        _isReadOnly = value;
        RevalidateFocus();
        InvalidateSemantics();
    }

    private double CoerceValue(double value)
    {
        if (!_recoercing)
            _requestedValue = value;
        return SkUiRatingMath.Coerce(value, _maximum, _precision);
    }

    private void OnMaximumChanged(int value)
    {
        _maximum = value;
        InvalidateMeasureOverride();
        // Redrawn and re-read even when the value stays (the items and the screen readers' range change).
        InvalidatePaint();
        InvalidateSemantics();
        Recoerce();
    }

    private void OnPrecisionChanged(SkUiRatingPrecision value)
    {
        _precision = value;
        InvalidateSemantics(); // the step screen readers adjust by
        Recoerce();
    }

    /// <summary>The value as near the requested one as the new maximum or precision allows (bindings in step).</summary>
    private void Recoerce()
    {
        var value = SkUiRatingMath.Coerce(_requestedValue, _maximum, _precision);
        if ((double)GetValue(ValueProperty) != value) // exact: did it change
        {
            _recoercing = true;
            try
            {
                WriteBack(ValueProperty, value);
            }
            finally
            {
                _recoercing = false;
            }
        }
        ApplyValue(value);
    }

    private void ApplyValue(double value)
    {
        if (_value == value) return; // exact: did it change
        var old = _value;
        _value = value;
        InvalidatePaint();
        ValueChanged?.Invoke(this, new ValueChangedEventArgs(old, value));
    }

    /// <summary>A user change (input, a key, a screen reader): writes the value back; returns whether it changed.</summary>
    private bool Commit(double value)
    {
        // Coerced first: it records the user's value as the requested one.
        var coerced = CoerceValue(value);
        if (coerced == _value) // exact: did it change
            return false;
        WriteBack(ValueProperty, coerced);
        ApplyValue(coerced);
        return true;
    }

    private void CommitAt(Point position) =>
        Commit(SkUiRatingMath.ValueAt(position.X, Width, _maximum, _itemSize, _spacing, IsRightToLeft, _precision));

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiRatingMath.Measure(_maximum, _itemSize, _spacing);

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        var enabled = IsEnabled;
        var look = SkUiLook.Current;
        SkUiRatingMath.Draw(canvas, Width, Height, _value, _maximum, _itemSize, _spacing, IsRightToLeft,
            ToSkColor(SkUiColors.EnabledTint(_filledColor ?? look.DefaultRatingFilledColor, enabled)),
            ToSkColor(SkUiColors.EnabledTint(_emptyColor ?? look.DefaultRatingEmptyColor, enabled)), enabled, _shape);
    }

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        base.CollectGestureRecognizers(recognizers);
        if (_isReadOnly)
            return; // taps and drags go to the views around it
        recognizers.Add(_gesture ??= new SkUiSliderGestureRecognizer
        {
            Orientation = static () => StackOrientation.Horizontal,
            Began = CommitAt,
            Moved = CommitAt,
            Ended = static () => { },
            Tapped = CommitAt
        });
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Slider;
        info.IsHorizontal = true;
        info.Range = new SkUiSemanticsRange(0, _maximum, _value);
        info.Value = SkUiRatingMath.ValueText(_value, _maximum);
        if (!_isReadOnly)
            info.Actions |= SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement;
    }

    /// <inheritdoc />
    protected override bool OnSemanticsAction(SkUiSemanticsActions action) => action switch
    {
        SkUiSemanticsActions.Increment when !_isReadOnly => Commit(_value + SkUiRatingMath.Step(_precision)),
        SkUiSemanticsActions.Decrement when !_isReadOnly => Commit(_value - SkUiRatingMath.Step(_precision)),
        _ => base.OnSemanticsAction(action)
    };

    /// <inheritdoc />
    protected override bool OnSemanticsSetValue(double value) => !_isReadOnly && Commit(value);

    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key)
    {
        var delta = SkUiRatingMath.PageDelta(key);
        if (delta == 0 || _isReadOnly || !IsEnabled)
            return false;
        Commit(_value + delta); // Page Up / Page Down are used at either end too: the page does not scroll under a focused rating
        return true;
    }

    /// <inheritdoc />
    protected internal override bool TakesKeyboardFocus => !_isReadOnly;
}
