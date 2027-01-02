using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// Drawn slider with two thumbs that pick a range (Core analogue of <c>SkUiRangeSlider</c>, 1.20): <see cref="RangeStart"/> and
/// <see cref="RangeEnd"/> between <see cref="Minimum"/> and <see cref="Maximum"/>, at least <see cref="MinimumRange"/> apart, on
/// steps of <see cref="Step"/>. Same rules, input and drawing as <see cref="SkUiRangeSlider"/>.
/// </summary>
public class SkUiCoreRangeSlider : SkUiCoreNode, ISkUiRangeSliderOwner, ISkUiKeyHandler, ISkUiTabEntry
{
    private double _minimum;
    private double _maximum = 1;
    private double _rangeStart;
    private double _rangeEnd = 1;
    private double _minimumRange;
    private double _step;
    private StackOrientation _orientation = StackOrientation.Horizontal;
    private bool _isRangeDraggable;
    private Color? _minimumTrackColor;
    private Color? _maximumTrackColor;
    private Color? _thumbColor;
    private SkUiSliderGestureRecognizer? _gesture;

    private SkUiRangeSliderEngine Engine => field ??= new SkUiRangeSliderEngine(this);

    /// <summary>Smallest value (default 0).</summary>
    public double Minimum { get => _minimum; set => SetMinimum(value); }

    /// <summary>Largest value (default 1).</summary>
    public double Maximum { get => _maximum; set => SetMaximum(value); }

    /// <summary>The start thumb's value (default 0); as <see cref="SkUiRangeSlider.RangeStart"/>.</summary>
    public double RangeStart { get => _rangeStart; set => SetRangeStart(value); }

    /// <summary>The end thumb's value (default 1); as <see cref="SkUiRangeSlider.RangeEnd"/>.</summary>
    public double RangeEnd { get => _rangeEnd; set => SetRangeEnd(value); }

    /// <summary>The smallest distance between the thumbs (default 0).</summary>
    public double MinimumRange { get => _minimumRange; set => SetMinimumRange(value); }

    /// <summary>The step of the values from <see cref="Minimum"/> (default 0: continuous).</summary>
    public double Step { get => _step; set => SetStep(value); }

    /// <summary>Horizontal (default; minimum at the start) or vertical (minimum at the bottom).</summary>
    public StackOrientation Orientation { get => _orientation; set => SetOrientation(value); }

    /// <summary>Whether a drag inside the range, away from the thumbs, moves both thumbs (default <c>false</c>).</summary>
    public bool IsRangeDraggable { get => _isRangeDraggable; set => SetIsRangeDraggable(value); }

    /// <summary>Track color between the thumbs.</summary>
    public Color MinimumTrackColor { get => _minimumTrackColor ?? SkUiColors.Accent; set => SetMinimumTrackColor(value); }

    /// <summary>Track color outside the thumbs.</summary>
    public Color MaximumTrackColor { get => _maximumTrackColor ?? SkUiColors.TrackOff; set => SetMaximumTrackColor(value); }

    /// <summary>Thumb color.</summary>
    public Color ThumbColor { get => _thumbColor ?? SkUiLookScope.Resolve(this).DefaultSliderThumbColor; set => SetThumbColor(value); }

    /// <summary>Whether a thumb or the range is being dragged.</summary>
    public bool IsDragging => Engine.IsDragging;

    /// <summary>Raised when <see cref="RangeStart"/> or <see cref="RangeEnd"/> changes, from code or from input (once for both).</summary>
    public event EventHandler<SkUiRangeChangedEventArgs>? RangeChanged;

    /// <summary>Raised when a drag starts.</summary>
    public event EventHandler? DragStarted;

    /// <summary>Raised when a drag ends.</summary>
    public event EventHandler? DragCompleted;

    /// <summary>Sets the minimum (throws when not finite).</summary>
    public SkUiCoreRangeSlider SetMinimum(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        if (!SetProperty(ref _minimum, value, nameof(Minimum))) return this;
        Engine.SetRules(minimum: value);
        return Sync();
    }

    /// <summary>Sets the maximum (throws when not finite).</summary>
    public SkUiCoreRangeSlider SetMaximum(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        if (!SetProperty(ref _maximum, value, nameof(Maximum))) return this;
        Engine.SetRules(maximum: value);
        return Sync();
    }

    /// <summary>Sets the start value (throws when not finite).</summary>
    public SkUiCoreRangeSlider SetRangeStart(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        Engine.RequestStart(value);
        return Sync();
    }

    /// <summary>Sets the end value (throws when not finite).</summary>
    public SkUiCoreRangeSlider SetRangeEnd(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        Engine.RequestEnd(value);
        return Sync();
    }

    /// <summary>Sets the minimum range (throws when negative or not finite).</summary>
    public SkUiCoreRangeSlider SetMinimumRange(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (!SetProperty(ref _minimumRange, value, nameof(MinimumRange))) return this;
        Engine.SetRules(minimumRange: value);
        return Sync();
    }

    /// <summary>Sets the step (throws when negative or not finite).</summary>
    public SkUiCoreRangeSlider SetStep(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (!SetProperty(ref _step, value, nameof(Step))) return this;
        Engine.SetRules(step: value);
        return Sync();
    }

    /// <summary>Sets the orientation.</summary>
    public SkUiCoreRangeSlider SetOrientation(StackOrientation value)
    {
        SkUiValidate.ThrowIfNotOrientation(value, nameof(value));
        if (!SetProperty(ref _orientation, value, nameof(Orientation))) return this;
        Engine.Orientation = value;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets whether the range drags as a whole.</summary>
    public SkUiCoreRangeSlider SetIsRangeDraggable(bool value)
    {
        if (SetProperty(ref _isRangeDraggable, value, nameof(IsRangeDraggable)))
            Engine.IsRangeDraggable = value;
        return this;
    }

    /// <summary>Sets the track color between the thumbs.</summary>
    public SkUiCoreRangeSlider SetMinimumTrackColor(Color value) => SetColor(ref _minimumTrackColor, value, nameof(MinimumTrackColor));

    /// <summary>Sets the track color outside the thumbs.</summary>
    public SkUiCoreRangeSlider SetMaximumTrackColor(Color value) => SetColor(ref _maximumTrackColor, value, nameof(MaximumTrackColor));

    /// <summary>Sets the thumb color.</summary>
    public SkUiCoreRangeSlider SetThumbColor(Color value) => SetColor(ref _thumbColor, value, nameof(ThumbColor));

    private SkUiCoreRangeSlider SetColor(ref Color? field, Color value, string name)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (SetProperty(ref field, value, name))
            InvalidatePaint();
        return this;
    }

    /// <summary>Brings both values to the engine's thumbs, then raises <see cref="RangeChanged"/> once.</summary>
    private SkUiCoreRangeSlider Sync()
    {
        var engine = Engine;
        SetProperty(ref _rangeStart, engine.Start, nameof(RangeStart));
        SetProperty(ref _rangeEnd, engine.End, nameof(RangeEnd));
        if (engine.Report(out var oldStart, out var oldEnd))
            RangeChanged?.Invoke(this, new SkUiRangeChangedEventArgs(oldStart, oldEnd, engine.Start, engine.End));
        return this;
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiLook.Current.MeasureRangeSlider(widthConstraint, heightConstraint, _orientation);

    /// <inheritdoc />
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones) => SkUiSliderMath.AddSkeletonBones(bones, _orientation);

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        var enabled = IsEnabled;
        SkUiRangeSliderMath.Draw(canvas, (float)Frame.Width, (float)Frame.Height, _orientation, IsRightToLeft, Engine.Paint(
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

    Size ISkUiRangeSliderOwner.RangeSliderSize => Frame.Size;

    bool ISkUiRangeSliderOwner.IsRangeSliderRightToLeft => IsRightToLeft;

    bool ISkUiRangeSliderOwner.IsRangeSliderEnabled => IsInteractionEnabled;

    void ISkUiRangeSliderOwner.CommitUserRange() => Sync();

    void ISkUiRangeSliderOwner.InvalidateRangeSlider() => InvalidatePaint();

    void ISkUiRangeSliderOwner.OnRangeSliderDrag(bool started) => (started ? DragStarted : DragCompleted)?.Invoke(this, EventArgs.Empty);

    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key) => Engine.OnKeyDown(key);

    void ISkUiTabEntry.OnTabEntered(bool forward) => Engine.OnTabEntered(forward);

    private bool _focusRing;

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
