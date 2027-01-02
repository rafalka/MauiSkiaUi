using System.Diagnostics.CodeAnalysis;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>Arguments of a range slider's <c>RangeChanged</c> event: the thumbs' values before and after the change.</summary>
/// <param name="oldStart">The start value before.</param>
/// <param name="oldEnd">The end value before.</param>
/// <param name="newStart">The start value now.</param>
/// <param name="newEnd">The end value now.</param>
public sealed class SkUiRangeChangedEventArgs(double oldStart, double oldEnd, double newStart, double newEnd) : EventArgs
{
    /// <summary>The start value before the change.</summary>
    public double OldStart { get; } = oldStart;

    /// <summary>The end value before the change.</summary>
    public double OldEnd { get; } = oldEnd;

    /// <summary>The start value now.</summary>
    public double NewStart { get; } = newStart;

    /// <summary>The end value now.</summary>
    public double NewEnd { get; } = newEnd;
}

/// <summary>
/// A drawn slider with two thumbs that pick a range (1.20): <see cref="RangeStart"/> and <see cref="RangeEnd"/> between
/// <see cref="Minimum"/> and <see cref="Maximum"/>, at least <see cref="MinimumRange"/> apart, on steps of <see cref="Step"/>.
/// Drawn by <see cref="SkUiLook.DrawRangeSlider"/> with the slider's sizes. A drag moves the nearest thumb (or, with
/// <see cref="IsRangeDraggable"/>, both from inside the range); a tap moves the nearest thumb there. User changes are written
/// back, so two-way bindings see them.
/// </summary>
public class SkUiRangeSlider : SkUiView, ISkUiRangeSliderOwner, ISkUiKeyHandler, ISkUiTabEntry
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiRangeSlider);

    private Color? _minimumTrackColor;
    private Color? _maximumTrackColor;
    private Color? _thumbColor;
    private SkUiSliderGestureRecognizer? _gesture;
    private bool _syncing;
    private bool _focusRing;

    /// <summary>Bindable <see cref="Minimum"/>.</summary>
    public static readonly BindableProperty MinimumProperty = BindableProperty.Create(nameof(Minimum), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.Finite, propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnRulesChanged(minimum: (double)value));

    /// <summary>Bindable <see cref="Maximum"/>.</summary>
    public static readonly BindableProperty MaximumProperty = BindableProperty.Create(nameof(Maximum), typeof(double), BindableDeclaringType, 1d,
        validateValue: SkUiValidate.Finite, propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnRulesChanged(maximum: (double)value));

    /// <summary>Bindable <see cref="RangeStart"/> (two-way by default).</summary>
    public static readonly BindableProperty RangeStartProperty = BindableProperty.Create(nameof(RangeStart), typeof(double), BindableDeclaringType, 0d,
        BindingMode.TwoWay, validateValue: SkUiValidate.Finite,
        coerceValue: (view, value) => ((SkUiRangeSlider)view).CoerceStart((double)value),
        propertyChanged: (view, _, _) => ((SkUiRangeSlider)view).Sync());

    /// <summary>Bindable <see cref="RangeEnd"/> (two-way by default).</summary>
    public static readonly BindableProperty RangeEndProperty = BindableProperty.Create(nameof(RangeEnd), typeof(double), BindableDeclaringType, 1d,
        BindingMode.TwoWay, validateValue: SkUiValidate.Finite,
        coerceValue: (view, value) => ((SkUiRangeSlider)view).CoerceEnd((double)value),
        propertyChanged: (view, _, _) => ((SkUiRangeSlider)view).Sync());

    /// <summary>Bindable <see cref="MinimumRange"/>.</summary>
    public static readonly BindableProperty MinimumRangeProperty = BindableProperty.Create(nameof(MinimumRange), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative, propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnRulesChanged(minimumRange: (double)value));

    /// <summary>Bindable <see cref="Step"/>.</summary>
    public static readonly BindableProperty StepProperty = BindableProperty.Create(nameof(Step), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative, propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnRulesChanged(step: (double)value));

    /// <summary>Bindable <see cref="Orientation"/>.</summary>
    public static readonly BindableProperty OrientationProperty = BindableProperty.Create(nameof(Orientation), typeof(StackOrientation), BindableDeclaringType,
        StackOrientation.Horizontal, validateValue: SkUiValidate.Orientation,
        propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnOrientationChanged((StackOrientation)value));

    /// <summary>Bindable <see cref="IsRangeDraggable"/>.</summary>
    public static readonly BindableProperty IsRangeDraggableProperty = BindableProperty.Create(nameof(IsRangeDraggable), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).Engine.IsRangeDraggable = (bool)value);

    /// <summary>Bindable <see cref="MinimumTrackColor"/>.</summary>
    public static readonly BindableProperty MinimumTrackColorProperty = BindableProperty.Create(nameof(MinimumTrackColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnColorChanged(ref ((SkUiRangeSlider)view)._minimumTrackColor, (Color?)value));

    /// <summary>Bindable <see cref="MaximumTrackColor"/>.</summary>
    public static readonly BindableProperty MaximumTrackColorProperty = BindableProperty.Create(nameof(MaximumTrackColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnColorChanged(ref ((SkUiRangeSlider)view)._maximumTrackColor, (Color?)value));

    /// <summary>Bindable <see cref="ThumbColor"/>.</summary>
    public static readonly BindableProperty ThumbColorProperty = BindableProperty.Create(nameof(ThumbColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiRangeSlider)view).OnColorChanged(ref ((SkUiRangeSlider)view)._thumbColor, (Color?)value));

    // Created on first use: change callbacks can run inside the base constructor (app-level implicit styles).
    private SkUiRangeSliderEngine Engine => field ??= new SkUiRangeSliderEngine(this);

    /// <summary>Smallest value (default 0).</summary>
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    /// <summary>Largest value (default 1).</summary>
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>
    /// The start thumb's value (default 0). Clamped to the limits and put on a step; when it comes closer than
    /// <see cref="MinimumRange"/> to <see cref="RangeEnd"/>, the end thumb gives way (up to the maximum). The requested value is
    /// kept and comes back when the limits widen, as the slider's value does.
    /// </summary>
    public double RangeStart { get => (double)GetValue(RangeStartProperty); set => SetValue(RangeStartProperty, value); }

    /// <summary>The end thumb's value (default 1); as <see cref="RangeStart"/>, the start thumb giving way.</summary>
    public double RangeEnd { get => (double)GetValue(RangeEndProperty); set => SetValue(RangeEndProperty, value); }

    /// <summary>The smallest distance between the thumbs (default 0: they may meet); no more than the limits allow.</summary>
    public double MinimumRange { get => (double)GetValue(MinimumRangeProperty); set => SetValue(MinimumRangeProperty, value); }

    /// <summary>The step of the values from <see cref="Minimum"/> (default 0: continuous). Keys move a thumb by one step.</summary>
    public double Step { get => (double)GetValue(StepProperty); set => SetValue(StepProperty, value); }

    /// <summary>Horizontal (default; minimum at the start) or vertical (minimum at the bottom).</summary>
    public StackOrientation Orientation { get => (StackOrientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    /// <summary>Whether a drag that starts inside the range, away from the thumbs, moves both thumbs together (default <c>false</c>).</summary>
    public bool IsRangeDraggable { get => (bool)GetValue(IsRangeDraggableProperty); set => SetValue(IsRangeDraggableProperty, value); }

    /// <summary>Track color between the thumbs (the slider's name: the selected part).</summary>
    [AllowNull]
    public Color MinimumTrackColor { get => (Color?)GetValue(MinimumTrackColorProperty) ?? SkUiColors.Accent; set => SetValue(MinimumTrackColorProperty, value); }

    /// <summary>Track color outside the thumbs.</summary>
    [AllowNull]
    public Color MaximumTrackColor { get => (Color?)GetValue(MaximumTrackColorProperty) ?? SkUiColors.TrackOff; set => SetValue(MaximumTrackColorProperty, value); }

    /// <summary>Thumb color.</summary>
    [AllowNull]
    public Color ThumbColor { get => (Color?)GetValue(ThumbColorProperty) ?? SkUiLookScope.Resolve(this).DefaultSliderThumbColor; set => SetValue(ThumbColorProperty, value); }

    /// <summary>Whether a thumb or the range is being dragged.</summary>
    public bool IsDragging => Engine.IsDragging;

    /// <summary>Raised when <see cref="RangeStart"/> or <see cref="RangeEnd"/> changes, from code or from input (once for both).</summary>
    public event EventHandler<SkUiRangeChangedEventArgs>? RangeChanged;

    /// <summary>Raised when a drag starts.</summary>
    public event EventHandler? DragStarted;

    /// <summary>Raised when a drag ends.</summary>
    public event EventHandler? DragCompleted;

    /// <summary>Sets the minimum (same as the property setter; throws when not finite).</summary>
    public SkUiRangeSlider SetMinimum(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        Minimum = value;
        return this;
    }

    /// <summary>Sets the maximum (same as the property setter; throws when not finite).</summary>
    public SkUiRangeSlider SetMaximum(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        Maximum = value;
        return this;
    }

    /// <summary>Sets the start value (same as the property setter; throws when not finite).</summary>
    public SkUiRangeSlider SetRangeStart(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        RangeStart = value;
        return this;
    }

    /// <summary>Sets the end value (same as the property setter; throws when not finite).</summary>
    public SkUiRangeSlider SetRangeEnd(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        RangeEnd = value;
        return this;
    }

    /// <summary>Sets the minimum range (same as the property setter; throws when negative or not finite).</summary>
    public SkUiRangeSlider SetMinimumRange(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        MinimumRange = value;
        return this;
    }

    /// <summary>Sets the step (same as the property setter; throws when negative or not finite).</summary>
    public SkUiRangeSlider SetStep(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        Step = value;
        return this;
    }

    /// <summary>Sets the orientation (same as the property setter).</summary>
    public SkUiRangeSlider SetOrientation(StackOrientation value)
    {
        SkUiValidate.ThrowIfNotOrientation(value, nameof(value));
        Orientation = value;
        return this;
    }

    /// <summary>Sets whether the range drags as a whole (same as the property setter).</summary>
    public SkUiRangeSlider SetIsRangeDraggable(bool value) { IsRangeDraggable = value; return this; }

    /// <summary>Sets the track color between the thumbs (same as the property setter).</summary>
    public SkUiRangeSlider SetMinimumTrackColor(Color value) { ArgumentNullException.ThrowIfNull(value); MinimumTrackColor = value; return this; }

    /// <summary>Sets the track color outside the thumbs (same as the property setter).</summary>
    public SkUiRangeSlider SetMaximumTrackColor(Color value) { ArgumentNullException.ThrowIfNull(value); MaximumTrackColor = value; return this; }

    /// <summary>Sets the thumb color (same as the property setter).</summary>
    public SkUiRangeSlider SetThumbColor(Color value) { ArgumentNullException.ThrowIfNull(value); ThumbColor = value; return this; }

    private void OnColorChanged(ref Color? field, Color? value)
    {
        field = value;
        InvalidatePaint();
    }

    private void OnOrientationChanged(StackOrientation value)
    {
        if (Engine.Orientation == value) return;
        Engine.Orientation = value;
        InvalidateMeasureOverride();
    }

    private double CoerceStart(double value)
    {
        if (_syncing)
            return value;
        Engine.RequestStart(value);
        return Engine.Start;
    }

    private double CoerceEnd(double value)
    {
        if (_syncing)
            return value;
        Engine.RequestEnd(value);
        return Engine.End;
    }

    private void OnRulesChanged(double? minimum = null, double? maximum = null, double? minimumRange = null, double? step = null)
    {
        Engine.SetRules(minimum, maximum, minimumRange, step);
        Sync();
    }

    /// <summary>
    /// Brings both properties to the engine's thumbs (a thumb pushed by the other, new limits; bindings in step) as handler
    /// values, then raises <see cref="RangeChanged"/> once.
    /// </summary>
    private void Sync()
    {
        if (_syncing)
            return;
        var engine = Engine;
        _syncing = true;
        try
        {
            WriteBack(RangeStartProperty, engine.Start);
            WriteBack(RangeEndProperty, engine.End);
        }
        finally
        {
            _syncing = false;
        }
        if (engine.Report(out var oldStart, out var oldEnd))
            RangeChanged?.Invoke(this, new SkUiRangeChangedEventArgs(oldStart, oldEnd, engine.Start, engine.End));
    }


    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiLook.Current.MeasureRangeSlider(widthConstraint, heightConstraint, Engine.Orientation);

    /// <inheritdoc />
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones) => SkUiSliderMath.AddSkeletonBones(bones, Engine.Orientation);

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        var enabled = IsEnabled;
        SkUiRangeSliderMath.Draw(canvas, (float)Width, (float)Height, Engine.Orientation, IsRightToLeft, Engine.Paint(
            ToSkColor(SkUiColors.EnabledTint(_minimumTrackColor ?? SkUiColors.Accent, enabled)),
            ToSkColor(SkUiColors.EnabledTint(_maximumTrackColor ?? SkUiColors.TrackOff, enabled)),
            ToSkColor(SkUiColors.EnabledTint(_thumbColor ?? SkUiLook.Current.DefaultSliderThumbColor, enabled)), enabled, _focusRing));
    }

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        base.CollectGestureRecognizers(recognizers);
        recognizers.Add(_gesture ??= Engine.CreateGesture());
    }

    Size ISkUiRangeSliderOwner.RangeSliderSize => new(Width, Height);

    bool ISkUiRangeSliderOwner.IsRangeSliderRightToLeft => IsRightToLeft;

    bool ISkUiRangeSliderOwner.IsRangeSliderEnabled => IsVisualStateEnabled;

    void ISkUiRangeSliderOwner.CommitUserRange() => Sync();

    void ISkUiRangeSliderOwner.InvalidateRangeSlider() => InvalidatePaint();

    void ISkUiRangeSliderOwner.OnRangeSliderDrag(bool started) => (started ? DragStarted : DragCompleted)?.Invoke(this, EventArgs.Empty);

    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key) => Engine.OnKeyDown(key);

    void ISkUiTabEntry.OnTabEntered(bool forward) => Engine.OnTabEntered(forward);

    /// <inheritdoc />
    protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
    {
        if (_focusRing == ringVisible) return;
        _focusRing = ringVisible;
        InvalidatePaint();
    }

    /// <inheritdoc />
    /// <remarks>The ring surrounds the thumb the keys move instead.</remarks>
    protected internal override bool ShowsFocusRing => false;

    /// <inheritdoc />
    private protected override bool DrawsPartFocusRing => _focusRing;

    /// <inheritdoc />
    private protected override void DrawPartFocusRing(SKCanvas canvas)
    {
        using var lookScope = SkUiLookScope.Enter(this);
        Engine.DrawFocusRing(canvas);
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        Engine.PopulateSemantics(info);
    }

    /// <inheritdoc />
    internal override bool OnSemanticsPartAction(int part, SkUiSemanticsActions action) => Engine.PerformPartAction(part, action);

    /// <inheritdoc />
    internal override bool OnSemanticsPartSetValue(int part, double value) => Engine.SetPartValue(part, value);

    /// <inheritdoc />
    protected internal override bool TakesKeyboardFocus => true;
}
