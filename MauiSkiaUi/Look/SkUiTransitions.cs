using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>Which state change a <see cref="SkUiTransition"/> animates (<see cref="SkUiLook.GetTransition"/>).</summary>
public enum SkUiTransitionKind
{
    /// <summary>A switch moves to another <see cref="SkUiCheckState"/>.</summary>
    Switch,
    /// <summary>A check box moves to another <see cref="SkUiCheckState"/>.</summary>
    CheckBox,
    /// <summary>A radio button moves to another <see cref="SkUiCheckState"/>.</summary>
    RadioButton,
    /// <summary>A control is pressed: <see cref="SkUiPressVisual.Pressed"/> goes towards 1.</summary>
    Press,
    /// <summary>A press ends: <see cref="SkUiPressVisual.Pressed"/> goes back to 0 and <see cref="SkUiPressVisual.RippleFade"/> to 1.</summary>
    Release,
    /// <summary>A press ripple spreads from the press point: <see cref="SkUiPressVisual.Ripple"/> goes from 0 to 1.</summary>
    Ripple,
    /// <summary>A slider thumb jumps to a tapped value.</summary>
    SliderThumb,
    /// <summary>A determinate progress bar's fill follows a new <c>Progress</c> (<c>ProgressTo</c> animates on its own).</summary>
    Progress,
    /// <summary>
    /// An indicator view's selected indicator moves to a new <c>Position</c> (tapped, set by the app; one linked to a carousel
    /// follows its scrolling instead).
    /// </summary>
    IndicatorPosition,
    /// <summary>A field (a picker) gains or loses keyboard focus or its popup: its focus highlight goes towards 1 or 0.</summary>
    FieldFocus,
    /// <summary>A picker's popup opens or closes: its chevron turns (<see cref="SkUiPickerFieldPaint.Open"/> goes towards 1 or 0).</summary>
    PickerOpen,
    /// <summary>
    /// A collection view item is lifted to be reordered, or put down: it scales to or from
    /// <see cref="SkUiLook.ReorderLiftScale"/>.
    /// </summary>
    ReorderLift,
    /// <summary>
    /// While a collection view item is reordered, the items it passes move aside, and on the drop it moves to its new place.
    /// </summary>
    ReorderMove,
    /// <summary>
    /// A loaded image fades in over its placeholder (<c>FadeAnimationEnabled</c>; its <c>FadeAnimationDuration</c>
    /// replaces this duration, the easing stays the look's).
    /// </summary>
    ImageFadeIn,
    /// <summary>
    /// An item inserted into a collection view fades in where it lands (<c>AnimatesItemChanges</c>; also the rows of an
    /// expanded group).
    /// </summary>
    ItemInsert,
    /// <summary>An item removed from a collection view fades out where it was (also the rows of a collapsed group).</summary>
    ItemRemove,
    /// <summary>The items a collection view change moves glide from their old places to their new ones.</summary>
    ItemMove,
    /// <summary>
    /// A calendar's page slides to the previous or next month (or year, decade, century), and its display mode zooms between
    /// days, months, years and decades. A swipe's settle uses it too.
    /// </summary>
    CalendarPage,
    /// <summary>
    /// A segmented control's selection moves to the segment chosen: the marker slides across (or, in a look whose segments
    /// fade, the old one fades out and the new one in).
    /// </summary>
    SegmentSelection,
    /// <summary>A stacked bar's parts move to new values (or a new maximum): each part's value tweens from what is drawn.</summary>
    StackedBar,
    /// <summary>
    /// A sheet opens, closes or moves to another detent by code (<c>IsOpen</c>, <c>SelectedDetentIndex</c>, the scrim tapped, Back,
    /// Escape); a released drag springs to its detent instead.
    /// </summary>
    Sheet,
    /// <summary>A sheet shown as a dialog fades and scales in, or out.</summary>
    SheetDialog,
    /// <summary>A text field's label moves up as the field gets focus or text, or back into the value's place.</summary>
    FieldLabel,
    /// <summary>A badge grows in (its count goes above 0, it is shown, its icon was loaded).</summary>
    BadgeAppear,
    /// <summary>A badge shrinks away.</summary>
    BadgeDisappear,
    /// <summary>A badge's text changes: it grows to <see cref="SkUiLook.BadgeChangeScale"/> and comes back (the easing is not used).</summary>
    BadgeChange
    // New members go last: the values are compiled into callers (a look built against an earlier 1.x keeps its meaning).
}

/// <summary>
/// How a look animates one kind of state change: <see cref="Duration"/> and <see cref="Easing"/>. A zero duration
/// (<see cref="None"/>) means no transition: the control shows the new state at once.
/// </summary>
/// <param name="Duration">Length of the full transition; interrupted transitions reverse in proportion.</param>
/// <param name="Easing">Curve applied to the progress (default linear). Symmetric curves reverse exactly.</param>
public readonly record struct SkUiTransition(TimeSpan Duration, Easing? Easing = null)
{
    /// <summary>No transition.</summary>
    public static SkUiTransition None => default;

    /// <summary>Whether this is no transition.</summary>
    public bool IsNone => Duration <= TimeSpan.Zero;

    /// <summary>A transition of <paramref name="milliseconds"/> with <paramref name="easing"/>.</summary>
    public static SkUiTransition FromMilliseconds(double milliseconds, Easing? easing = null) =>
        new(TimeSpan.FromMilliseconds(milliseconds), easing);
}

/// <summary>
/// A toggle's visual state for its look: the state it shows (<see cref="State"/>), the state it comes from
/// (<see cref="From"/>) and how far the transition is (<see cref="Progress"/>, eased; 1 = settled). Use
/// <see cref="Weight"/> or the <c>Blend</c> helpers to draw any point of the transition.
/// </summary>
/// <param name="State">The control's state (the transition's target).</param>
/// <param name="From">The state the transition started from (<see cref="State"/> when settled).</param>
/// <param name="Progress">0 shows <see cref="From"/>, 1 shows <see cref="State"/>.</param>
/// <param name="Pressed">How pressed the control is, 0–1 (animated by the look's press / release transitions).</param>
public readonly record struct SkUiToggleVisual(SkUiCheckState State, SkUiCheckState From, float Progress, float Pressed = 0)
{
    /// <summary>A settled visual showing <paramref name="state"/>.</summary>
    public static SkUiToggleVisual Settled(SkUiCheckState state, float pressed = 0) => new(state, state, 1, pressed);

    /// <summary>Whether no transition is in progress.</summary>
    public bool IsSettled => From == State || Progress >= 1;

    /// <summary>How much of <paramref name="state"/> is shown, 0–1 (the weights of the three states add up to 1).</summary>
    public float Weight(SkUiCheckState state)
    {
        if (IsSettled)
            return state == State ? 1 : 0;
        var progress = Math.Clamp(Progress, 0, 1);
        return (state == State ? progress : 0) + (state == From ? 1 - progress : 0);
    }

    /// <summary>A number per state, blended by the transition (e.g. a thumb position).</summary>
    public float Blend(float whenUnchecked, float whenChecked, float whenIndeterminate) =>
        whenUnchecked * Weight(SkUiCheckState.Unchecked)
        + whenChecked * Weight(SkUiCheckState.Checked)
        + whenIndeterminate * Weight(SkUiCheckState.Indeterminate);

    /// <summary>A color per state, blended by the transition (e.g. a track color).</summary>
    public SKColor Blend(SKColor whenUnchecked, SKColor whenChecked, SKColor whenIndeterminate)
    {
        var u = Weight(SkUiCheckState.Unchecked);
        var c = Weight(SkUiCheckState.Checked);
        var i = Weight(SkUiCheckState.Indeterminate);
        static byte Channel(float a, float b, float c) => (byte)Math.Clamp(Math.Round(a + b + c), 0, 255);
        return new SKColor(
            Channel(whenUnchecked.Red * u, whenChecked.Red * c, whenIndeterminate.Red * i),
            Channel(whenUnchecked.Green * u, whenChecked.Green * c, whenIndeterminate.Green * i),
            Channel(whenUnchecked.Blue * u, whenChecked.Blue * c, whenIndeterminate.Blue * i),
            Channel(whenUnchecked.Alpha * u, whenChecked.Alpha * c, whenIndeterminate.Alpha * i));
    }
}

/// <summary>
/// A pressable control's press feedback for its look: how pressed it is and, for ripples, where the press started
/// and how far the ripple has spread and faded.
/// </summary>
/// <param name="Pressed">0 (released) to 1 (pressed), animated by the look's press / release transitions.</param>
/// <param name="Origin">Where the last press started, in the control's coordinates.</param>
/// <param name="Ripple">How far the last press's ripple has spread, 0–1 (it keeps spreading after a release).</param>
/// <param name="RippleFade">How far the ripple has faded after the release, 0 (visible) to 1 (gone).</param>
public readonly record struct SkUiPressVisual(float Pressed, SKPoint Origin, float Ripple, float RippleFade)
{
    /// <summary>No press feedback.</summary>
    public static SkUiPressVisual None => new(0, default, 0, 1);

    /// <summary>A settled press (<c>true</c>: fully pressed at <paramref name="origin"/>).</summary>
    public static SkUiPressVisual Settled(bool pressed, SKPoint origin = default) =>
        pressed ? new(1, origin, 1, 0) : None;

    /// <summary>Whether a ripple is visible.</summary>
    public bool HasRipple => Ripple > 0 && RippleFade < 1;
}

/// <summary>How a look draws activity indicators (<see cref="DefaultSkUiLook.ActivityIndicatorStyle"/>).</summary>
public enum SkUiActivityIndicatorStyle
{
    /// <summary>A rotating arc (Material).</summary>
    Arc,
    /// <summary>Spokes that fade around a circle (iOS).</summary>
    Spokes,
    /// <summary>A short rotating arc without a track (Fluent's indeterminate progress ring).</summary>
    Ring
}

/// <summary>How a look draws focus rings (<see cref="DefaultSkUiLook.FocusRingStyle"/>).</summary>
public enum SkUiFocusRingStyle
{
    /// <summary>An outer line and a thin inner line of the background color (Fluent).</summary>
    Double,
    /// <summary>One soft, thick line (the Mac's focus halo).</summary>
    Halo
}

/// <summary>How a look draws switches (<see cref="DefaultSkUiLook.SwitchStyle"/>).</summary>
public enum SkUiSwitchStyle
{
    /// <summary>A filled pill with a round thumb that stretches when pressed (iOS-like).</summary>
    Pill,
    /// <summary>An outlined track while off, filled while on; the thumb is small and grows when on (Material 3 and Fluent).</summary>
    Outlined,
    /// <summary>A thin track under a larger round thumb with a shadow, centered in the control (Material 2's in its 48 dp touch target).</summary>
    ThumbOverTrack
}

/// <summary>How a look draws sliders (<see cref="DefaultSkUiLook.SliderStyle"/>).</summary>
public enum SkUiSliderStyle
{
    /// <summary>A round or capsule thumb on a track (iOS, Material 2, Fluent).</summary>
    Thumb,
    /// <summary>A bar handle between the active and the inactive track, with gaps and a stop dot (Material 3).</summary>
    Handle
}

/// <summary>How a look draws radio buttons (<see cref="DefaultSkUiLook.RadioButtonStyle"/>).</summary>
public enum SkUiRadioButtonStyle
{
    /// <summary>A ring with a dot of the ring's color while checked (iOS, Material).</summary>
    Dot,
    /// <summary>A thin ring that fills with the accent color around a light dot while checked (Fluent).</summary>
    Filled
}

/// <summary>How <see cref="DefaultSkUiLook"/> draws indicator views (<see cref="DefaultSkUiLook.IndicatorStyle"/>).</summary>
public enum SkUiIndicatorStyle
{
    /// <summary>The look's (<see cref="DefaultSkUiLook.BaseIndicatorStyle"/>): dots; a pill in <see cref="AndroidSkUiLook"/>.</summary>
    Default,
    /// <summary>Dots (or squares) of the same size; the selected one takes the selected color (iOS-like).</summary>
    Dots,
    /// <summary>The selected indicator stretches into a pill twice the size longer, and slides between positions (Material-like).</summary>
    Pill,
    /// <summary>
    /// Pips (Fluent's pips pager): small dots two thirds of the indicator size; the selected one, and one under the pointer,
    /// at the full size. Pair it with the view's <c>NavigationButtonVisibility</c> for the previous / next buttons.
    /// </summary>
    Pips
}

/// <summary>When an indicator view shows its previous / next buttons (its <c>NavigationButtonVisibility</c>).</summary>
public enum SkUiIndicatorButtonVisibility
{
    /// <summary>No buttons, and no room for them (default).</summary>
    Collapsed,
    /// <summary>Always, except the previous one on the first item and the next one on the last (unless the selection wraps).</summary>
    Visible,
    /// <summary>As <see cref="Visible"/>, while a mouse or pen hovers over the view; the room is kept, so nothing moves.</summary>
    VisibleOnPointerOver
}

/// <summary>How <see cref="DefaultSkUiLook"/> draws picker fields (<see cref="DefaultSkUiLook.PickerFieldStyle"/>).</summary>
public enum SkUiPickerFieldStyle
{
    /// <summary>The look's (<see cref="DefaultSkUiLook.DefaultPickerFieldStyle"/>): an outline; Material's underline in <see cref="AndroidSkUiLook"/>.</summary>
    Default,
    /// <summary>A line under the field, thicker and in the accent color while focused or open.</summary>
    Underline,
    /// <summary>A rounded outline, thicker and in the accent color while focused or open.</summary>
    Outline,
    /// <summary>A tinted fill with rounded top corners over an underline (Material's filled field).</summary>
    Filled,
    /// <summary>A rounded, control-filled field with up and down chevrons (the Mac's pop-up button).</summary>
    PopUpButton,
    /// <summary>A light, rounded field with a faint outline, a slightly darker bottom edge and a small chevron, an accent line along the bottom while focused (Fluent's combo box).</summary>
    ComboBox,
    /// <summary>No chrome: the chevron only (the app draws its own, e.g. with a border around the picker).</summary>
    None
}

/// <summary>How <see cref="DefaultSkUiLook"/> draws text fields (<see cref="DefaultSkUiLook.TextFieldStyle"/>).</summary>
public enum SkUiTextFieldStyle
{
    /// <summary>The look's (<see cref="DefaultSkUiLook.DefaultTextFieldStyle"/>): an outline; Material's underline in <see cref="AndroidSkUiLook"/>.</summary>
    Default,
    /// <summary>A line under the field, thicker and in the accent color while focused.</summary>
    Underline,
    /// <summary>A rounded outline, thicker and in the accent color while focused.</summary>
    Outline,
    /// <summary>A tinted fill with rounded top corners over an underline (Material's filled field).</summary>
    Filled,
    /// <summary>No chrome (the app draws its own, e.g. with a border around the field).</summary>
    None,
    /// <summary>A light, rounded field with a faint outline and a darker bottom line, a thicker accent line while focused (Fluent's text box).</summary>
    TextBox
}

/// <summary>When a text field's label (<see cref="SkUiEntry.Label"/>) is raised out of the value's place.</summary>
public enum SkUiFieldLabelMode
{
    /// <summary>While the field is focused or has text; an empty field without focus shows the label in the value's place.</summary>
    Auto,
    /// <summary>Always.</summary>
    Always
}

/// <summary>Where a look puts a text field's raised label (<see cref="SkUiLook.GetTextFieldLabelPlacement"/>).</summary>
public enum SkUiFieldLabelPlacement
{
    /// <summary>In the field, on a line above the value.</summary>
    Inside,
    /// <summary>Centered on the top border, which is open there (<see cref="SkUiTextFieldPaint.LabelGap"/>).</summary>
    OnBorder
}

/// <summary>
/// How a view or node with <c>ShowsPressEffect</c> shows that it is pressed (<see cref="SkUiView.PressFeedback"/>,
/// <see cref="Core.SkUiCoreNode.PressFeedback"/>).
/// </summary>
public enum SkUiPressFeedback
{
    /// <summary>The look's press overlay over the content (<see cref="SkUiLook.DrawPressOverlay"/>): a dark tint, a ripple in <see cref="AndroidSkUiLook"/>.</summary>
    Overlay,
    /// <summary>
    /// The view and its children fade to <see cref="SkUiLook.PressedContentOpacity"/> while pressed, as iOS icon buttons do: it
    /// shows on dark content (a dark glyph), where a dark tint hardly does. No overlay is drawn.
    /// </summary>
    Fade
}

/// <summary>Press feedback style of <see cref="DefaultSkUiLook"/> buttons.</summary>
public enum SkUiPressEffect
{
    /// <summary>The look's (<see cref="DefaultSkUiLook.BasePressEffect"/>): a dim; a ripple in <see cref="AndroidSkUiLook"/>.</summary>
    Default,
    /// <summary>The fill fades while pressed (iOS-like).</summary>
    Dim,
    /// <summary>A ripple spreads from the press point and fades after the release (Material-like).</summary>
    Ripple
}
