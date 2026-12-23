using System.Globalization;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>What a press on a range slider takes: a thumb, the filled range (<c>IsRangeDraggable</c>), or nothing.</summary>
internal enum SkUiRangeSliderPart
{
    None,
    Start,
    End,
    Range
}

/// <summary>Value rules and drawing shared by <see cref="SkUiRangeSlider"/> and <see cref="Core.SkUiCoreRangeSlider"/>.</summary>
internal static class SkUiRangeSliderMath
{
    /// <summary>Tolerance for comparing values (thumb positions, steps).</summary>
    internal const double Tolerance = 1e-9;

    /// <summary>
    /// <paramref name="value"/> on the nearest step from <paramref name="minimum"/> (<paramref name="step"/> 0: unchanged), inside
    /// the limits; when the last whole step stops short of <paramref name="maximum"/>, the maximum is a stop too. <paramref name="up"/>
    /// rounds up (a thumb pushed to keep the minimum range) or down instead.
    /// </summary>
    public static double Snap(double value, double minimum, double maximum, double step, bool? up = null)
    {
        var clamped = SkUiSliderMath.Clamp(value, minimum, maximum);
        if (step <= 0 || maximum <= minimum)
            return clamped;
        var last = LastStep(minimum, maximum, step);
        if (clamped > last + Tolerance)
            // Between the last whole step and the maximum: one of the two (midway: the maximum).
            return up switch { true => maximum, false => last, _ => clamped - last < maximum - clamped ? last : maximum };
        var steps = (clamped - minimum) / step;
        steps = up switch
        {
            true => Math.Ceiling(steps - Tolerance),
            false => Math.Floor(steps + Tolerance),
            _ => Math.Round(steps, MidpointRounding.AwayFromZero)
        };
        return Math.Clamp(minimum + steps * step, minimum, last);
    }

    /// <summary>The last whole step from <paramref name="minimum"/> (<paramref name="step"/> above 0), never past <paramref name="maximum"/> (rounding).</summary>
    public static double LastStep(double minimum, double maximum, double step) =>
        Math.Min(maximum, minimum + Math.Floor((maximum - minimum) / step + Tolerance) * step);

    /// <summary>
    /// The thumbs for the requested values: each clamped to the limits and put on a step, then at least
    /// <paramref name="minimumRange"/> apart (no more than the limits allow). The thumb that is not <paramref name="moving"/>
    /// gives way only when it must; with neither moving, the end thumb gives way.
    /// </summary>
    public static (double Start, double End) Coerce(double start, double end, double minimum, double maximum, double minimumRange, double step,
        SkUiRangeSliderPart moving)
    {
        if (maximum <= minimum)
            return (minimum, minimum);
        var gap = Math.Min(Math.Max(0, minimumRange), maximum - minimum);
        start = Snap(start, minimum, maximum, step);
        end = Snap(end, minimum, maximum, step);
        if (end - start >= gap - Tolerance)
            return (start, end);
        if (moving == SkUiRangeSliderPart.End)
        {
            // The end thumb leads: the start thumb gives way, down to the minimum; past that the end stops.
            start = Snap(end - gap, minimum, maximum, step, up: false);
            if (start <= minimum + Tolerance)
            {
                start = minimum;
                end = Math.Max(end, Snap(minimum + gap, minimum, maximum, step, up: true));
                // No whole step reaches the gap (the last step stops short of the maximum): the end takes the maximum.
                if (end - start < gap - Tolerance)
                    end = maximum;
            }
            return (start, end);
        }
        // The start thumb leads (or neither): the end thumb gives way, up to the maximum; past that the start stops.
        end = Snap(start + gap, minimum, maximum, step, up: true);
        if (end - start < gap - Tolerance)
        {
            end = maximum;
            start = Math.Min(start, Snap(maximum - gap, minimum, maximum, step, up: false));
        }
        return (start, end);
    }

    /// <summary>
    /// The thumb a press at <paramref name="at"/> takes (fractions of the travel): the nearest one; where they sit together, the
    /// end thumb at the minimum, the start thumb at the maximum, else the one on the press's side. With
    /// <paramref name="rangeDraggable"/>, a press between the thumbs farther than <paramref name="thumbReach"/> from both takes
    /// the range.
    /// </summary>
    public static SkUiRangeSliderPart Pick(double at, double start, double end, bool rangeDraggable, double thumbReach)
    {
        var toStart = Math.Abs(at - start);
        var toEnd = Math.Abs(at - end);
        if (rangeDraggable && at > start && at < end && toStart > thumbReach && toEnd > thumbReach)
            return SkUiRangeSliderPart.Range;
        if (Math.Abs(toStart - toEnd) > Tolerance)
            return toStart < toEnd ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End;
        if (end - start > Tolerance)
            return at < (start + end) / 2 ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End; // midway: by side
        if (start <= Tolerance)
            return SkUiRangeSliderPart.End;
        if (end >= 1 - Tolerance)
            return SkUiRangeSliderPart.Start;
        return at < start ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End;
    }

    /// <summary>A fraction of the travel under a point in the control's coordinates (as <see cref="SkUiSliderMath.ValueAt"/>).</summary>
    public static double FractionAt(Point local, Size size, StackOrientation orientation, bool rightToLeft) =>
        SkUiSliderMath.ValueAt(local, size, orientation, rightToLeft, 0, 1);

    /// <summary>Draws through the look in horizontal left-to-right coordinates (rotated / mirrored as needed).</summary>
    public static void Draw(SKCanvas canvas, float width, float height, StackOrientation orientation, bool rightToLeft, SkUiRangeSliderPaint paint)
    {
        var save = canvas.Save();
        SKRect bounds;
        if (orientation == StackOrientation.Vertical)
        {
            // Rotated -90° about the bottom-left corner: X runs up the slider, Y across it.
            canvas.Translate(0, height);
            canvas.RotateDegrees(-90);
            bounds = new SKRect(0, 0, height, width);
        }
        else
        {
            if (rightToLeft)
                canvas.Scale(-1, 1, width / 2, 0);
            bounds = new SKRect(0, 0, width, height);
        }
        SkUiLook.Current.DrawRangeSlider(canvas, paint with { Bounds = bounds });
        canvas.RestoreToCount(save);
    }

    /// <summary>How far the focus ring is outside the thumb it surrounds, DIPs (less where the control ends).</summary>
    private const double RingOutset = 3;

    /// <summary>Draws the look's focus ring around the thumb at <paramref name="fraction"/>, inside the control.</summary>
    public static void DrawFocusRing(SKCanvas canvas, double fraction, Size size, StackOrientation orientation, bool rightToLeft)
    {
        var look = SkUiLook.Current;
        var thumb = look.SliderThumbSize;
        var vertical = orientation == StackOrientation.Vertical;
        var (length, thickness) = vertical ? (size.Height, size.Width) : (size.Width, size.Height);
        var along = Along(fraction, length);
        var halfAlong = Math.Min(thumb.Width / 2 + RingOutset, Math.Min(along, length - along));
        var halfAcross = Math.Min(thumb.Height / 2 + RingOutset, thickness / 2);
        var ring = vertical
            ? new SKRect((float)(thickness / 2 - halfAcross), (float)(length - along - halfAlong), (float)(thickness / 2 + halfAcross), (float)(length - along + halfAlong))
            : new SKRect((float)((rightToLeft ? length - along : along) - halfAlong), (float)(thickness / 2 - halfAcross),
                (float)((rightToLeft ? length - along : along) + halfAlong), (float)(thickness / 2 + halfAcross));
        look.DrawFocusRing(canvas, SkUiFocusRingPaint.For(ring, new CornerRadius(Math.Min(halfAlong, halfAcross))));
    }

    /// <summary>Where a thumb's center is along a slider of <paramref name="length"/>, from its minimum end.</summary>
    private static double Along(double fraction, double length)
    {
        var inset = SkUiLook.Current.SliderThumbTravelInset;
        return inset + Math.Max(0, length - 2 * inset) * Math.Clamp(fraction, 0, 1);
    }

    /// <summary>A thumb's rectangle in the control's coordinates (for screen readers), as the look's thumb travels.</summary>
    public static Rect ThumbBounds(double fraction, Size size, StackOrientation orientation, bool rightToLeft)
    {
        var look = SkUiLook.Current;
        var vertical = orientation == StackOrientation.Vertical;
        var length = vertical ? size.Height : size.Width;
        var along = Along(fraction, length);
        var half = Math.Max(look.SliderThumbRadius, 12); // at least a 24-DIP target
        return vertical
            ? new Rect(0, size.Height - along - half, size.Width, 2 * half)
            : new Rect((rightToLeft ? size.Width - along : along) - half, 0, 2 * half, size.Height);
    }
}

/// <summary>What the range slider engine needs from its control (<see cref="SkUiRangeSlider"/> or <see cref="Core.SkUiCoreRangeSlider"/>).</summary>
internal interface ISkUiRangeSliderOwner : ISkUiTransitionHost
{
    /// <summary>The control's size.</summary>
    Size RangeSliderSize { get; }

    /// <summary>The control lays out right to left.</summary>
    bool IsRangeSliderRightToLeft { get; }

    /// <summary>The control takes input.</summary>
    bool IsRangeSliderEnabled { get; }

    /// <summary>The thumbs moved by input (or a screen reader, a key): the control writes them back, then calls <see cref="SkUiRangeSliderEngine.Report"/>.</summary>
    void CommitUserRange();

    /// <summary>Redraws the control.</summary>
    void InvalidateRangeSlider();

    /// <summary>A drag started (<paramref name="started"/>) or ended: the control raises its events.</summary>
    void OnRangeSliderDrag(bool started);
}

/// <summary>
/// The range slider's state and behavior on both layers: the requested and applied thumbs, input (drags, taps, keys), screen
/// reader parts and transitions. Like the slider, each thumb's requested value is kept, so it comes back when the limits widen
/// (XAML property order does not matter).
/// </summary>
internal sealed class SkUiRangeSliderEngine(ISkUiRangeSliderOwner owner)
{
    /// <summary>Screen reader part of the start thumb.</summary>
    public const int StartPart = 0;

    /// <summary>Screen reader part of the end thumb.</summary>
    public const int EndPart = 1;

    private readonly SkUiTween _startThumb = new(owner);
    private readonly SkUiTween _endThumb = new(owner);
    private readonly SkUiTween _startPressed = new(owner);
    private readonly SkUiTween _endPressed = new(owner);
    private double _requestedStart;
    private double _requestedEnd = 1;
    private double _reportedStart;
    private double _reportedEnd = 1;
    private SkUiRangeSliderPart _dragging;
    private double _grab; // a range drag: the press's fraction minus the start thumb's
    private bool _animate;
    private int _startId;
    private int _endId;

    public double Minimum { get; private set; }
    public double Maximum { get; private set; } = 1;
    public double MinimumRange { get; private set; }
    public double Step { get; private set; }
    public double Start { get; private set; }
    public double End { get; private set; } = 1;
    public StackOrientation Orientation { get; set; } = StackOrientation.Horizontal;
    public bool IsRangeDraggable { get; set; }

    /// <summary>The thumb keys move: the last one pressed, or chosen with Tab (the start thumb when Tab brings focus in, the end thumb with Shift+Tab).</summary>
    public SkUiRangeSliderPart ActiveThumb { get; private set; } = SkUiRangeSliderPart.Start;

    public bool IsDragging => _dragging != SkUiRangeSliderPart.None;

    public float StartFraction => SkUiSliderMath.Fraction(Start, Minimum, Maximum);
    public float EndFraction => SkUiSliderMath.Fraction(End, Minimum, Maximum);

    /// <summary>The code asked for a start value.</summary>
    public void RequestStart(double value)
    {
        _requestedStart = value;
        Resolve(SkUiRangeSliderPart.Start);
    }

    /// <summary>The code asked for an end value.</summary>
    public void RequestEnd(double value)
    {
        _requestedEnd = value;
        Resolve(SkUiRangeSliderPart.End);
    }

    /// <summary>The limits, the minimum range or the step changed: the thumbs move back as near their requested values as the rules allow.</summary>
    public void SetRules(double? minimum = null, double? maximum = null, double? minimumRange = null, double? step = null)
    {
        Minimum = minimum ?? Minimum;
        Maximum = maximum ?? Maximum;
        MinimumRange = minimumRange ?? MinimumRange;
        Step = step ?? Step;
        Resolve(SkUiRangeSliderPart.None);
        // Redrawn and re-read even when the thumbs stay: their places along the track and the screen readers' ranges change.
        owner.InvalidateRangeSlider();
    }

    private void Resolve(SkUiRangeSliderPart moving)
    {
        var (start, end) = SkUiRangeSliderMath.Coerce(_requestedStart, _requestedEnd, Minimum, Maximum, MinimumRange, Step, moving);
        // A thumb pushed by the other one stays where it was pushed (it does not spring back when the other returns).
        if (moving == SkUiRangeSliderPart.Start && end != End)
            _requestedEnd = end;
        else if (moving == SkUiRangeSliderPart.End && start != Start)
            _requestedStart = start;
        Start = start;
        End = end;
    }

    /// <summary>
    /// Takes a change of the applied thumbs since the last report: moves the drawn thumbs (gliding after a tap) and returns
    /// whether there was one, with the old values.
    /// </summary>
    public bool Report(out double oldStart, out double oldEnd)
    {
        oldStart = _reportedStart;
        oldEnd = _reportedEnd;
        if (oldStart == Start && oldEnd == End) // exact: did the values change
            return false;
        _reportedStart = Start;
        _reportedEnd = End;
        Move(_startThumb, SkUiSliderMath.Fraction(oldStart, Minimum, Maximum), StartFraction);
        Move(_endThumb, SkUiSliderMath.Fraction(oldEnd, Minimum, Maximum), EndFraction);
        owner.InvalidateRangeSlider();
        return true;
    }

    private void Move(SkUiTween thumb, float from, float to)
    {
        if (!_animate)
        {
            thumb.Jump(to);
            return;
        }
        if (!thumb.IsRunning)
            thumb.Jump(from);
        thumb.AnimateTo(to, SkUiTransitionKind.SliderThumb);
    }

    /// <summary>What the look draws (bounds filled in by <see cref="SkUiRangeSliderMath.Draw"/>).</summary>
    /// <param name="rangeTrack">Track color between the thumbs.</param>
    /// <param name="outerTrack">Track color outside them.</param>
    /// <param name="thumb">Thumb color.</param>
    /// <param name="enabled">The control is enabled.</param>
    /// <param name="focusRing">The control shows its keyboard focus ring: the look marks the thumb the keys move.</param>
    public SkUiRangeSliderPaint Paint(SKColor rangeTrack, SKColor outerTrack, SKColor thumb, bool enabled, bool focusRing)
    {
        var start = _startThumb.IsRunning ? _startThumb.Value : StartFraction;
        var end = _endThumb.IsRunning ? _endThumb.Value : EndFraction;
        var focused = focusRing ? ActiveThumb : SkUiRangeSliderPart.None;
        return new SkUiRangeSliderPaint(default, start, end, Orientation, rangeTrack, outerTrack, thumb, _startPressed.Value, _endPressed.Value, enabled)
        {
            FocusedThumb = focused == SkUiRangeSliderPart.Start ? 1 : focused == SkUiRangeSliderPart.End ? 2 : 0
        };
    }

    // ── Input ──

    private SkUiRangeSliderPart _pressedPart;
    private double _pressedAt;

    /// <summary>The gesture recognizer the control adds (a drag along the axis, or a tap).</summary>
    public SkUiSliderGestureRecognizer CreateGesture() => new()
    {
        Orientation = () => Orientation,
        Pressed = position =>
        {
            _pressedAt = FractionAt(position);
            _pressedPart = SkUiRangeSliderMath.Pick(_pressedAt, StartFraction, EndFraction, IsRangeDraggable, ThumbReach());
        },
        Began = position =>
        {
            _dragging = _pressedPart == SkUiRangeSliderPart.None ? SkUiRangeSliderPart.End : _pressedPart;
            _grab = _pressedAt - StartFraction;
            if (_dragging != SkUiRangeSliderPart.Range)
                ActiveThumb = _dragging;
            _startThumb.Jump(StartFraction);
            _endThumb.Jump(EndFraction);
            SetPressed(true);
            owner.OnRangeSliderDrag(true);
            DragTo(position);
        },
        Moved = DragTo,
        Ended = () =>
        {
            SetPressed(false);
            _dragging = SkUiRangeSliderPart.None;
            owner.InvalidateRangeSlider();
            owner.OnRangeSliderDrag(false);
        },
        Tapped = position =>
        {
            // The nearest thumb glides to a tapped value (the values themselves change at once).
            var at = FractionAt(position);
            var thumb = SkUiRangeSliderMath.Pick(at, StartFraction, EndFraction, rangeDraggable: false, 0);
            ActiveThumb = thumb;
            _animate = true;
            try
            {
                SetThumb(thumb, ValueOf(at));
            }
            finally
            {
                _animate = false;
            }
        }
    };

    private double ThumbReach() =>
        Math.Max(SkUiLook.Current.SliderThumbRadius, 12) / Math.Max(1, (Orientation == StackOrientation.Vertical ? owner.RangeSliderSize.Height : owner.RangeSliderSize.Width)
            - 2 * SkUiLook.Current.SliderThumbTravelInset);

    private double FractionAt(Point position) =>
        SkUiRangeSliderMath.FractionAt(position, owner.RangeSliderSize, Orientation, owner.IsRangeSliderRightToLeft);

    private double ValueOf(double fraction) => Minimum + (Math.Max(Minimum, Maximum) - Minimum) * fraction;

    private void SetPressed(bool pressed)
    {
        var kind = pressed ? SkUiTransitionKind.Press : SkUiTransitionKind.Release;
        if (!pressed || _dragging is SkUiRangeSliderPart.Start or SkUiRangeSliderPart.Range)
            _startPressed.AnimateTo(pressed ? 1 : 0, kind);
        if (!pressed || _dragging is SkUiRangeSliderPart.End or SkUiRangeSliderPart.Range)
            _endPressed.AnimateTo(pressed ? 1 : 0, kind);
    }

    private void DragTo(Point position)
    {
        var at = FractionAt(position);
        switch (_dragging)
        {
            case SkUiRangeSliderPart.Start or SkUiRangeSliderPart.End:
                SetThumb(_dragging, ValueOf(at));
                break;
            case SkUiRangeSliderPart.Range:
            {
                // Both thumbs move together and stop at the limits. The start thumb moves by whole steps and the end keeps the
                // width, unsnapped: an end the minimum range put on a maximum off the steps would otherwise snap and change it.
                var width = End - Start;
                var start = ValueOf(at - _grab);
                start = Math.Clamp(start, Minimum, Math.Max(Minimum, Maximum - width));
                start = SkUiRangeSliderMath.Snap(start, Minimum, Maximum - width, Step);
                if (start == Start) // exact: did it move
                    return;
                Start = _requestedStart = start;
                End = _requestedEnd = Math.Min(Maximum, start + width);
                owner.CommitUserRange();
                break;
            }
        }
    }

    /// <summary>A user change of one thumb (input, a key, a screen reader); returns whether a value changed.</summary>
    public bool SetThumb(SkUiRangeSliderPart thumb, double value)
    {
        double start = Start, end = End;
        if (thumb == SkUiRangeSliderPart.Start)
            _requestedStart = value;
        else
            _requestedEnd = value;
        Resolve(thumb);
        // The user's values are the requested ones from now on.
        _requestedStart = Start;
        _requestedEnd = End;
        if (start == Start && end == End) // exact: did a value change
            return false;
        owner.CommitUserRange();
        return true;
    }

    private double Value(SkUiRangeSliderPart thumb) => thumb == SkUiRangeSliderPart.End ? End : Start;

    /// <summary>One step of a key or a screen reader: the step, else a twentieth of the range (as the slider).</summary>
    private double LineStep => Step > 0 ? Step : SkUiSemantics.RangeStep(Minimum, Maximum);

    /// <summary>A page: a tenth of the range, at least a step.</summary>
    private double PageStep => Math.Max(Step, (Maximum - Minimum) / 10);

    /// <summary>
    /// Where a key or a screen reader moves a thumb from <paramref name="value"/>: <paramref name="amount"/> on; with steps, the
    /// farthest stop within that (at least the next stop), so an off-step maximum is a stop on the way in both directions.
    /// </summary>
    private double MoveTarget(double value, bool increase, double amount)
    {
        var target = value + (increase ? amount : -amount);
        if (Step <= 0)
            return target;
        var stop = SkUiRangeSliderMath.Snap(target, Minimum, Maximum, Step, up: !increase);
        if (Math.Abs(stop - value) > SkUiRangeSliderMath.Tolerance)
            return stop;
        // Nothing within the amount (rounding at the last step, short of an off-step maximum): the next stop, worked out.
        var last = SkUiRangeSliderMath.LastStep(Minimum, Maximum, Step);
        var tolerance = SkUiRangeSliderMath.Tolerance;
        if (increase)
            return value >= last - tolerance ? Maximum : Math.Min(last, Minimum + (Math.Floor((value - Minimum) / Step + tolerance) + 1) * Step);
        return value > last + tolerance ? last : Math.Max(Minimum, Minimum + (Math.Ceiling((value - Minimum) / Step - tolerance) - 1) * Step);
    }

    /// <summary>Focus arrives by Tab (<paramref name="forward"/>: the start thumb is active) or Shift+Tab (the end thumb).</summary>
    public void OnTabEntered(bool forward)
    {
        var thumb = forward ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End;
        if (ActiveThumb == thumb) return;
        ActiveThumb = thumb;
        owner.InvalidateRangeSlider();
    }

    /// <summary>
    /// Keys while the control has keyboard focus: arrows move the active thumb a step (Up / Right raise it; Left in right to
    /// left), Page Up / Page Down a tenth of the range, Home / End to the limits; Tab moves from the start thumb to the end
    /// thumb and Shift+Tab back, before focus leaves the control.
    /// </summary>
    public bool OnKeyDown(in SkUiKeyEvent key)
    {
        if (!owner.IsRangeSliderEnabled || key.HasCommandModifier || Maximum <= Minimum)
            return false;
        var thumb = ActiveThumb;
        switch (key.Key)
        {
            case SkUiKey.Tab:
            {
                var back = (key.Modifiers & SkUiKeyModifiers.Shift) != 0;
                var next = back ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End;
                if (thumb == next)
                    return false; // focus leaves the control
                ActiveThumb = next;
                owner.InvalidateRangeSlider();
                return true;
            }
            case SkUiKey.Left or SkUiKey.Right or SkUiKey.Up or SkUiKey.Down:
            {
                var increase = key.Key == SkUiKey.Up || (key.Key == SkUiKey.Right) != owner.IsRangeSliderRightToLeft;
                SetThumb(thumb, MoveTarget(Value(thumb), increase, LineStep));
                return true;
            }
            case SkUiKey.PageUp or SkUiKey.PageDown:
                SetThumb(thumb, MoveTarget(Value(thumb), key.Key == SkUiKey.PageUp, PageStep));
                return true;
            case SkUiKey.Home or SkUiKey.End:
                SetThumb(thumb, key.Key == SkUiKey.End ? Maximum : Minimum);
                return true;
        }
        return false;
    }

    /// <summary>Draws the focus ring around the thumb the keys move.</summary>
    public void DrawFocusRing(SKCanvas canvas) => SkUiRangeSliderMath.DrawFocusRing(canvas, ActiveThumb == SkUiRangeSliderPart.End ? EndFraction : StartFraction,
        owner.RangeSliderSize, Orientation, owner.IsRangeSliderRightToLeft);

    // ── Screen readers ──

    /// <summary>
    /// For screen readers: the control is a group read with both values ("20 to 80"), and each thumb an adjustable element of its
    /// own ("Minimum" / "Maximum", <see cref="SkUiStrings"/>) with its range, read with its value (not a percentage).
    /// </summary>
    public void PopulateSemantics(SkUiSemanticsInfo info)
    {
        var strings = SkUiStrings.Current;
        var culture = CultureInfo.CurrentCulture;
        info.Actions &= ~SkUiSemanticsActions.Activate;
        info.IsHorizontal = Orientation == StackOrientation.Horizontal;
        info.Value = string.Format(culture, strings.RangeValueFormat, Start.ToString("G4", culture), End.ToString("G4", culture));
        var size = owner.RangeSliderSize;
        var rtl = owner.IsRangeSliderRightToLeft;
        var empty = Maximum <= Minimum;
        if (_startId == 0)
        {
            _startId = SkUiSemanticsTree.NewId();
            _endId = SkUiSemanticsTree.NewId();
        }
        info.AddPart(new SkUiSemanticsPart(_startId, StartPart, SkUiRangeSliderMath.ThumbBounds(StartFraction, size, Orientation, rtl),
            strings.RangeStartText, "_Start", !empty, Start.ToString("G4", culture), new SkUiSemanticsRange(Minimum, empty ? Minimum : Maximum, Start)));
        info.AddPart(new SkUiSemanticsPart(_endId, EndPart, SkUiRangeSliderMath.ThumbBounds(EndFraction, size, Orientation, rtl),
            strings.RangeEndText, "_End", !empty, End.ToString("G4", culture), new SkUiSemanticsRange(Minimum, empty ? Minimum : Maximum, End)));
    }

    /// <summary>A screen reader's increment / decrement on a thumb.</summary>
    public bool PerformPartAction(int part, SkUiSemanticsActions action)
    {
        if (!owner.IsRangeSliderEnabled || Maximum <= Minimum || part is not (StartPart or EndPart))
            return false;
        var thumb = part == StartPart ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End;
        return action switch
        {
            SkUiSemanticsActions.Increment => SetThumb(thumb, MoveTarget(Value(thumb), increase: true, LineStep)),
            SkUiSemanticsActions.Decrement => SetThumb(thumb, MoveTarget(Value(thumb), increase: false, LineStep)),
            _ => false
        };
    }

    /// <summary>A screen reader's set-value on a thumb (TalkBack, Narrator).</summary>
    public bool SetPartValue(int part, double value) =>
        owner.IsRangeSliderEnabled && Maximum > Minimum && part is StartPart or EndPart
        && SetThumb(part == StartPart ? SkUiRangeSliderPart.Start : SkUiRangeSliderPart.End, value);
}
