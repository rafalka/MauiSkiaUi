using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// A drawn rating (Core analogue of <c>SkUiRating</c>, 1.20): <see cref="Maximum"/> items (the look's stars, or <see cref="Shape"/>)
/// filled up to <see cref="Value"/>, in steps of <see cref="Precision"/>. Same rules, input and drawing as <see cref="SkUiRating"/>.
/// </summary>
public class SkUiCoreRating : SkUiCoreNode, ISkUiKeyHandler
{
    private double _value;
    private double _requestedValue;
    private int _maximum = 5;
    private SkUiRatingPrecision _precision;
    private bool _isReadOnly;
    private double _itemSize = 24;
    private double _spacing = 4;
    private PathF? _shape;
    private Color? _filledColor;
    private Color? _emptyColor;
    private SkUiSliderGestureRecognizer? _gesture;

    /// <summary>The rating (default 0); as <see cref="SkUiRating.Value"/>.</summary>
    public double Value { get => _value; set => SetValue(value); }

    /// <summary>How many items (default 5; at least 1).</summary>
    public int Maximum { get => _maximum; set => SetMaximum(value); }

    /// <summary>Whole items (default), halves, or any value.</summary>
    public SkUiRatingPrecision Precision { get => _precision; set => SetPrecision(value); }

    /// <summary>Whether the rating only shows its value (default <c>false</c>).</summary>
    public bool IsReadOnly { get => _isReadOnly; set => SetIsReadOnly(value); }

    /// <summary>The side of each item's square, in DIPs (default 24).</summary>
    public double ItemSize { get => _itemSize; set => SetItemSize(value); }

    /// <summary>The gap between items, in DIPs (default 4).</summary>
    public double Spacing { get => _spacing; set => SetSpacing(value); }

    /// <summary>The items' shape, fitted into each square (default <c>null</c>: the look's star).</summary>
    public PathF? Shape { get => _shape; set => SetShape(value); }

    /// <summary>The filled color (default the look's <see cref="SkUiLook.DefaultRatingFilledColor"/>).</summary>
    public Color FilledColor { get => _filledColor ?? SkUiLookScope.Resolve(this).DefaultRatingFilledColor; set => SetFilledColor(value); }

    /// <summary>The empty color (default the look's <see cref="SkUiLook.DefaultRatingEmptyColor"/>).</summary>
    public Color EmptyColor { get => _emptyColor ?? SkUiLookScope.Resolve(this).DefaultRatingEmptyColor; set => SetEmptyColor(value); }

    /// <summary>Raised when <see cref="Value"/> changes, from code or from input.</summary>
    public event EventHandler<ValueChangedEventArgs>? ValueChanged;

    /// <summary>Sets the value, coerced to 0…<see cref="Maximum"/> and to <see cref="Precision"/> (throws when not finite).</summary>
    public SkUiCoreRating SetValue(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        _requestedValue = value;
        return ApplyValue(value);
    }

    /// <summary>Sets the number of items (throws below 1).</summary>
    public SkUiCoreRating SetMaximum(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        if (!SetProperty(ref _maximum, value, nameof(Maximum))) return this;
        InvalidateMeasure();
        // Redrawn and re-read even when the value stays (the items and the screen readers' range change).
        InvalidatePaint();
        InvalidateSemantics();
        return ApplyValue(_requestedValue);
    }

    /// <summary>Sets the precision.</summary>
    public SkUiCoreRating SetPrecision(SkUiRatingPrecision value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _precision, value, nameof(Precision))) return this;
        InvalidateSemantics(); // the step screen readers adjust by
        return ApplyValue(_requestedValue);
    }

    /// <summary>Sets whether the rating only shows its value.</summary>
    public SkUiCoreRating SetIsReadOnly(bool value)
    {
        if (!SetProperty(ref _isReadOnly, value, nameof(IsReadOnly))) return this;
        RevalidateFocus();
        InvalidateSemantics();
        return this;
    }

    /// <summary>Sets the item size (throws when not positive and finite).</summary>
    public SkUiCoreRating SetItemSize(double value)
    {
        SkUiValidate.ThrowIfNotFinitePositive(value, nameof(value));
        if (SetProperty(ref _itemSize, value, nameof(ItemSize)))
            InvalidateMeasure();
        return this;
    }

    /// <summary>Sets the spacing (throws when negative or not finite).</summary>
    public SkUiCoreRating SetSpacing(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _spacing, value, nameof(Spacing)))
            InvalidateMeasure();
        return this;
    }

    /// <summary>Sets the shape (<c>null</c>: the look's star).</summary>
    public SkUiCoreRating SetShape(PathF? value)
    {
        if (SetProperty(ref _shape, value, nameof(Shape)))
            InvalidatePaint();
        return this;
    }

    /// <summary>Sets the filled color.</summary>
    public SkUiCoreRating SetFilledColor(Color value) => SetColor(ref _filledColor, value, nameof(FilledColor));

    /// <summary>Sets the empty color.</summary>
    public SkUiCoreRating SetEmptyColor(Color value) => SetColor(ref _emptyColor, value, nameof(EmptyColor));

    private SkUiCoreRating SetColor(ref Color? field, Color value, string name)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (SetProperty(ref field, value, name))
            InvalidatePaint();
        return this;
    }

    private SkUiCoreRating ApplyValue(double value)
    {
        var old = _value;
        if (!SetProperty(ref _value, SkUiRatingMath.Coerce(value, _maximum, _precision), nameof(Value))) return this;
        InvalidatePaint();
        ValueChanged?.Invoke(this, new ValueChangedEventArgs(old, _value));
        return this;
    }

    /// <summary>A user change (input, a key, a screen reader); returns whether the value changed.</summary>
    private bool Commit(double value)
    {
        var old = _value;
        _requestedValue = value;
        ApplyValue(value);
        return _value != old; // exact: did it change
    }

    private void CommitAt(Point position) =>
        Commit(SkUiRatingMath.ValueAt(position.X, Frame.Width, _maximum, _itemSize, _spacing, IsRightToLeft, _precision));

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiRatingMath.Measure(_maximum, _itemSize, _spacing);

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        var enabled = IsEnabled;
        var look = SkUiLook.Current;
        SkUiRatingMath.Draw(canvas, Frame.Width, Frame.Height, _value, _maximum, _itemSize, _spacing, IsRightToLeft,
            ToSkColor(SkUiColors.EnabledTint(_filledColor ?? look.DefaultRatingFilledColor, enabled)),
            ToSkColor(SkUiColors.EnabledTint(_emptyColor ?? look.DefaultRatingEmptyColor, enabled)), enabled, _shape);
    }

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        base.CollectGestureRecognizers(recognizers);
        if (_isReadOnly)
            return;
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
