using System.Globalization;
using SkiaSharp;

namespace MauiSkiaUi;

// The field's floating label and its character counter (1.22, docs/design/FieldLabel.md).
internal sealed partial class SkUiTextFieldModel
{
    #region Label

    // The space between a label on the border and the ends of the border's opening around it, in DIPs (as Material's).
    private const float LabelGapSpacing = 4;

    /// <summary>The control's <c>Label</c>; <c>null</c> or empty: none (the field then makes nothing for it).</summary>
    public string? Label;

    /// <summary>The control's <c>LabelMode</c>.</summary>
    public SkUiFieldLabelMode LabelMode;

    /// <summary>The control's <c>LabelColor</c>; <c>null</c>: the muted color, the accent color while focused.</summary>
    public Color? LabelColor;

    /// <summary>What drawing a label needs: made for a field that has one, so the others carry a reference only.</summary>
    private sealed class LabelState(ISkUiTextFieldOwner owner)
    {
        public readonly SkUiTextLayout Layout = new(owner);

        /// <summary>0: the label rests where the value would be; 1: it is raised.</summary>
        public readonly SkUiTween Raise = new(owner);

        /// <summary>The label's size on one line at the value's font size, and what it was measured from (layouts keep only their last width).</summary>
        public (string? Text, SkUiTextStyle Style, float Width, float Height) Measured;
    }

    private LabelState? _label;

    private LabelState LabelParts => _label ??= new LabelState(_owner);

    /// <summary>Whether the field draws a label (<see cref="Label"/>; a search bar and a composite control's inner field have none).</summary>
    internal bool HasLabel => !string.IsNullOrEmpty(Label) && FieldArea is null && !IsSearch;

    /// <summary>How far the label is raised: 0 (in the value's place) to 1.</summary>
    internal float LabelRaise => _label?.Raise.Value ?? 0;

    private bool RaisesLabel => LabelMode == SkUiFieldLabelMode.Always || _owner.IsFocused || Editor.Text.Length > 0;

    // An outline without its line (BorderWidth 0, a filled pill) has nothing the label could sit on.
    private bool IsLabelOnBorder => Chrome.BorderWidth is not 0 && Look.GetTextFieldLabelPlacement(FieldStyle) == SkUiFieldLabelPlacement.OnBorder;

    private float LabelScale => (float)Look.TextFieldLabelScale;

    /// <summary>The label's text at rest: the value's, on one line (Android's font padding is the value's line's own).</summary>
    private SkUiTextStyle LabelStyle => TextStyle with { LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1, IncludeFontPadding = false };

    /// <summary>The padding around the text: the control's <see cref="Padding"/>, else the look's (its own for a label inside the field).</summary>
    private Thickness EffectivePadding =>
        Padding ?? (HasLabel && !IsLabelOnBorder ? Look.TextFieldLabelPadding : Look.TextFieldPadding);

    /// <summary>The label's size on one line at the value's font size.</summary>
    private Size LabelSize
    {
        get
        {
            var parts = LabelParts;
            var style = LabelStyle;
            if (!ReferenceEquals(parts.Measured.Text, Label) || parts.Measured.Style != style)
            {
                var size = parts.Layout.Measure(Label!, style, default, double.PositiveInfinity);
                parts.Measured = (Label, style, (float)size.Width, (float)size.Height);
            }
            return new Size(parts.Measured.Width, parts.Measured.Height);
        }
    }

    /// <summary>The raised label's height.</summary>
    private float RaisedLabelHeight => (float)LabelSize.Height * LabelScale;

    /// <summary>The room a label on the border takes above the field's chrome: the half of it above the border; 0 without one.</summary>
    private float LabelRoomAbove => HasLabel && IsLabelOnBorder ? RaisedLabelHeight / 2 : 0;

    /// <summary>The room a label inside the field takes above the value, always (the field keeps its height as the label moves); 0 without one.</summary>
    private float LabelRoomInside => HasLabel && !IsLabelOnBorder ? RaisedLabelHeight : 0;

    /// <summary>The label, its mode or the field's style changed: the field is measured and drawn again, the label at once in its place.</summary>
    public void LabelChanged()
    {
        if (HasLabel)
            LabelParts.Raise.Jump(RaisesLabel ? 1 : 0);
        TextChanged();
    }

    /// <summary>The control's <c>FieldStyle</c> or <c>BorderWidth</c> changed: a label may move (and take other room), else it is paint only.</summary>
    public void FieldStyleChanged()
    {
        if (HasLabel)
            TextChanged();
        else
            PaintChanged();
    }

    /// <summary>The field gained or lost focus or text: the label moves up, or back into the value's place.</summary>
    private void MoveLabel()
    {
        if (!HasLabel || _label?.Raise is not { } raise)
            return;
        var target = RaisesLabel ? 1f : 0f;
        // Exact: a target is 0 or 1.
        if (raise.Target != target)
            raise.AnimateTo(target, SkUiTransitionKind.FieldLabel);
    }

    /// <summary>Where the label is drawn now: its top-left, its scale and the width it is laid out in (before the scale).</summary>
    private readonly record struct LabelPlace(float Left, float Top, float Scale, float Width)
    {
        public static LabelPlace Lerp(in LabelPlace from, in LabelPlace to, float amount) => new(from.Left + (to.Left - from.Left) * amount,
            from.Top + (to.Top - from.Top) * amount, from.Scale + (to.Scale - from.Scale) * amount, from.Width + (to.Width - from.Width) * amount);
    }

    /// <summary>The label in the value's place, at its size and alignment.</summary>
    private LabelPlace RestingLabel(SKRect area, SKRect box)
    {
        var size = LabelSize;
        var width = Math.Min((float)size.Width, box.Width);
        var free = box.Width - width;
        var fromStart = HorizontalTextAlignment switch { TextAlignment.Center => free / 2, TextAlignment.End => free, _ => 0 };
        // One line rests in the middle of the field, not of the room the raised label leaves; an editor's on the value's first line.
        var slot = box;
        if (!IsMultiline)
        {
            var (barTop, _) = BarRoom;
            slot.Top = Math.Min(slot.Top, area.Top + barTop + (float)EffectivePadding.Top);
        }
        return new LabelPlace(_owner.IsRightToLeft ? box.Right - fromStart - width : box.Left + fromStart, AlignedTop(slot, (float)size.Height), 1, width);
    }

    /// <summary>The raised label: centered on the top border at the field's start, or inside the field above the value's start.</summary>
    private LabelPlace RaisedLabel(SKRect area, SKRect box)
    {
        var size = LabelSize;
        var scale = LabelScale;
        var height = (float)size.Height * scale;
        float start, end, top;
        if (IsLabelOnBorder)
        {
            var padding = EffectivePadding;
            var radii = Chrome.CornerRadii ?? new CornerRadius((Look as DefaultSkUiLook)?.FieldCornerRadius ?? 0);
            var (startRadius, endRadius) = _owner.IsRightToLeft ? (radii.TopRight, radii.TopLeft) : (radii.TopLeft, radii.TopRight);
            // Past a rounded corner, which is at most half the field.
            float Side(double side, double radius) => Math.Max((float)side, radius > 0 ? (float)Math.Min(radius, area.Height / 2) + LabelGapSpacing : 0);
            start = Side(_owner.IsRightToLeft ? padding.Right : padding.Left, startRadius);
            end = Side(_owner.IsRightToLeft ? padding.Left : padding.Right, endRadius);
            top = Math.Max(0, area.Top - height / 2);
        }
        else
        {
            start = _owner.IsRightToLeft ? area.Right - box.Right : box.Left - area.Left;
            end = _owner.IsRightToLeft ? box.Left - area.Left : area.Right - box.Right;
            var (barTop, _) = BarRoom;
            // A field too short for both keeps the value's line (TextBox): the label moves up with it.
            top = Math.Max(area.Top, Math.Min(area.Top + barTop + (float)EffectivePadding.Top, box.Top - height));
        }
        var width = Math.Min((float)size.Width, Math.Max(0, area.Width - start - end) / scale);
        return new LabelPlace(_owner.IsRightToLeft ? area.Right - start - width * scale : area.Left + start, top, scale, width);
    }

    private LabelPlace PlaceLabel(SKRect area, SKRect box) => LabelRaise switch
    {
        <= 0 => RestingLabel(area, box),
        >= 1 => RaisedLabel(area, box),
        var raise => LabelPlace.Lerp(RestingLabel(area, box), RaisedLabel(area, box), raise)
    };

    /// <summary>The label's rectangle as drawn, in node coordinates (tests); empty without one.</summary>
    internal SKRect LabelBounds(float width, float height)
    {
        if (!HasLabel)
            return SKRect.Empty;
        var place = PlaceLabel(Area(width, height), TextBox(width, height));
        return new SKRect(place.Left, place.Top, place.Left + place.Width * place.Scale, place.Top + (float)LabelSize.Height * place.Scale);
    }

    /// <summary>
    /// The opening a label on the border needs in it (<see cref="SkUiTextFieldPaint.LabelGap"/>): around the raised label, opening from
    /// its start side as the label comes; empty without one.
    /// </summary>
    private SKRect LabelGap(SKRect area, SKRect box)
    {
        var raise = LabelRaise;
        if (raise <= 0 || !HasLabel || !IsLabelOnBorder)
            return SKRect.Empty;
        var place = RaisedLabel(area, box);
        if (place.Width <= 0)
            return SKRect.Empty;
        var gap = new SKRect(place.Left - LabelGapSpacing, place.Top, place.Left + place.Width * place.Scale + LabelGapSpacing,
            place.Top + (float)LabelSize.Height * place.Scale);
        if (_owner.IsRightToLeft)
            gap.Left = gap.Right - gap.Width * raise;
        else
            gap.Right = gap.Left + gap.Width * raise;
        return gap;
    }

    /// <summary>How opaque the placeholder is: hidden while the label is in its place, fading in as the label arrives at the top.</summary>
    private float PlaceholderOpacity => HasLabel ? Math.Clamp(LabelRaise * 2 - 1, 0, 1) : 1;

    private void DrawLabel(SKCanvas canvas, SKRect area, SKRect box, SKPaint paint)
    {
        if (!HasLabel)
            return;
        var place = PlaceLabel(area, box);
        if (place.Width <= 0)
            return;
        var color = HasError ? ToSkColor(ErrorColor ?? SkUiColors.Error)
            : LabelColor is { } own ? ToSkColor(own)
            : SkUiIndicatorLayout.Blend(ToSkColor(SkUiColors.Muted), ToSkColor(SkUiColors.Accent), _focus.Value);
        paint.Color = IsEnabled ? color : color.WithAlpha((byte)(color.Alpha * 0.5f));
        canvas.Save();
        // Too short for both lines: the value stays readable, the label gets what is left above it.
        if (!IsLabelOnBorder && LabelRaise >= 1 && place.Top + (float)LabelSize.Height * place.Scale > box.Top)
            canvas.ClipRect(new SKRect(area.Left, area.Top, area.Right, box.Top));
        canvas.Translate(place.Left, place.Top);
        canvas.Scale(place.Scale);
        // Laid out a rounding error wider than measured, so a label that fits is never truncated.
        LabelParts.Layout.Draw(canvas, Label!, LabelStyle, default, place.Width + SkUiTextLayout.FitTolerance, LabelSize.Height, TextAlignment.Start, TextAlignment.Start, paint);
        canvas.Restore();
    }

    #endregion

    #region Character counter

    // The fewest digits a counter without a limit reserves room for, so that a message beside it does not wrap anew at 10 and 100.
    private const int MinimumCounterDigits = 3;

    /// <summary>The control's <c>ShowsCharacterCount</c>: the count of characters at the end of the message's line.</summary>
    public bool ShowsCharacterCount;

    /// <summary>What drawing a counter needs, as <see cref="LabelState"/>.</summary>
    private sealed class CounterState(ISkUiTextFieldOwner owner)
    {
        public readonly SkUiTextLayout Layout = new(owner);

        /// <summary>The counter's room, and what it was measured from.</summary>
        public (int Digits, int MaxLength, SkUiTextStyle Style, string? Format, float Width, float Height) Measured;
    }

    private CounterState? _counter;

    /// <summary>
    /// The counter's text: the message's, with the direction of its own words: "7 / 20" has none and stays in this order also in a
    /// right-to-left field (as Material's), a translated "7 من 20" runs right to left.
    /// </summary>
    private SkUiTextStyle CounterStyle => MessageStyle with { Direction = SkUiTextDirection.Auto };

    private CounterState CounterParts
    {
        get
        {
            if (_counter is null)
            {
                _counter = new CounterState(_owner);
                // Weak: the app-wide event does not keep the field alive.
                SkUiStrings.CurrentChanged += OnStringsChanged;
            }
            return _counter;
        }
    }

    // The counter's format is one of the texts: another may be wider.
    private void OnStringsChanged(object? sender, EventArgs args)
    {
        if (ShowsCharacterCount)
            MessageChanged();
    }

    /// <summary>Whether anything is under the field: a message or the counter.</summary>
    internal bool HasMessageBand => FieldArea is null && (ShowsCharacterCount || Message is not null);

    private bool HasMaxLength => Editor.MaxLength != int.MaxValue;

    /// <summary>The count as drawn: what <c>MaxLength</c> counts (UTF-16 units), with the limit when there is one.</summary>
    internal string CounterText => FormatCounter(Editor.Text.Length.ToString(CultureInfo.CurrentCulture));

    private string FormatCounter(string count) => HasMaxLength
        ? string.Format(CultureInfo.CurrentCulture, SkUiStrings.Current.CharacterCountFormat, count, Editor.MaxLength)
        : count;

    /// <summary>The digits the counter's room is measured for: the limit's, or the count's (at least <see cref="MinimumCounterDigits"/>).</summary>
    private int CounterDigits => HasMaxLength ? Digits(Editor.MaxLength) : Math.Max(MinimumCounterDigits, Digits(Editor.Text.Length));

    private static int Digits(int value) => value < 10 ? 1 : 1 + Digits(value / 10);

    /// <summary>
    /// The counter's room: the width of its widest count (a zero is as wide as any digit in text fonts), so that typing does not wrap
    /// the message beside it anew.
    /// </summary>
    private Size CounterSize
    {
        get
        {
            var style = CounterStyle;
            var digits = CounterDigits;
            var format = SkUiStrings.Current.CharacterCountFormat;
            var parts = CounterParts;
            if (parts.Measured.Digits != digits || parts.Measured.MaxLength != Editor.MaxLength || parts.Measured.Style != style || parts.Measured.Format != format)
            {
                // The layout does not see another text: here the widest, then the count again.
                parts.Layout.Invalidate();
                var size = parts.Layout.Measure(FormatCounter(new string('0', digits)), style, default, double.PositiveInfinity);
                parts.Layout.Invalidate();
                parts.Measured = (digits, Editor.MaxLength, style, format, (float)Math.Ceiling(size.Width), (float)size.Height);
            }
            return new Size(parts.Measured.Width, parts.Measured.Height);
        }
    }

    /// <summary>The text changed: the counter counts again, and is measured again when it needs another digit.</summary>
    private void CountChanged()
    {
        if (!ShowsCharacterCount)
            return;
        _counter?.Layout.Invalidate();
        if (_counter?.Measured.Digits != CounterDigits)
            _owner.InvalidateMeasure();
    }

    private void DrawCounter(SKCanvas canvas, float width, float top, SKPaint paint)
    {
        var sides = MessageSides;
        var text = CounterText;
        var size = CounterParts.Layout.Measure(text, CounterStyle, default, double.PositiveInfinity);
        // At the end side of its room: the right, the left in right-to-left.
        var left = _owner.IsRightToLeft ? sides.Left : Math.Max(sides.Left, width - sides.Right - size.Width);
        canvas.Save();
        canvas.Translate((float)left, top);
        CounterParts.Layout.Draw(canvas, text, CounterStyle, default, size.Width + SkUiTextLayout.FitTolerance, size.Height, TextAlignment.Start, TextAlignment.Start, paint);
        canvas.Restore();
    }

    /// <summary>The count as screen readers read it after the message ("12 of 100 characters").</summary>
    private string? SpokenCount => !ShowsCharacterCount || FieldArea is not null ? null : HasMaxLength
        ? string.Format(CultureInfo.CurrentCulture, SkUiStrings.Current.CharacterCountOfMaximumText, Editor.Text.Length, Editor.MaxLength)
        : string.Format(CultureInfo.CurrentCulture, SkUiStrings.Current.CharacterCountText, Editor.Text.Length);

    /// <summary>The user typed up to the limit: said once, as the keys that follow do nothing.</summary>
    private void AnnounceLimit(int oldLength)
    {
        if (HasMaxLength && oldLength < Editor.MaxLength && Editor.Text.Length >= Editor.MaxLength && SpokenCount is { } count)
            SkUiSemantics.RootOf(_owner.Node)?.SemanticsOwner?.Announce(count, SkUiLiveRegion.Polite);
    }

    #endregion
}
