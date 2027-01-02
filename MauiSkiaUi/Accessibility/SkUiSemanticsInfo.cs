using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>What a drawn element is to assistive technologies (TalkBack, VoiceOver, Narrator).</summary>
public enum SkUiSemanticsRole
{
    /// <summary>
    /// No role of its own: a container. It becomes an element only with a description, a heading level or an action, and is
    /// read as a group then.
    /// </summary>
    None,
    /// <summary>Static text (a label).</summary>
    Text,
    /// <summary>An image; read only with a description.</summary>
    Image,
    /// <summary>A button: activating it runs its action.</summary>
    Button,
    /// <summary>A check box (<see cref="SkUiSemanticsInfo.CheckState"/>).</summary>
    CheckBox,
    /// <summary>A switch (<see cref="SkUiSemanticsInfo.CheckState"/>).</summary>
    Switch,
    /// <summary>A radio button (<see cref="SkUiSemanticsInfo.CheckState"/>).</summary>
    RadioButton,
    /// <summary>An adjustable value (<see cref="SkUiSemanticsInfo.Range"/>, increment / decrement).</summary>
    Slider,
    /// <summary>Progress (<see cref="SkUiSemanticsInfo.Range"/>, or none while indeterminate).</summary>
    ProgressBar,
    /// <summary>A scrolling container: its children are elements, and it scrolls by page.</summary>
    ScrollView,
    /// <summary>
    /// A combo box / pop-up button (a picker): activating it opens its list; <see cref="SkUiSemanticsInfo.Value"/> is the
    /// selected item's text and <see cref="SkUiSemanticsInfo.IsExpanded"/> whether the list is open.
    /// </summary>
    ComboBox,
    /// <summary>
    /// An editable text field (an entry, an editor): <see cref="SkUiSemanticsInfo.Value"/> is its text (bullets for a password),
    /// <see cref="SkUiSemanticsInfo.Text"/> its placeholder; activating it focuses it for typing.
    /// </summary>
    TextField,
    /// <summary>A link: activating it follows it. Links in a label's text are elements of their own with this role.</summary>
    Link
}

/// <summary>Actions assistive technologies (and the keyboard) can perform on a drawn element.</summary>
[Flags]
public enum SkUiSemanticsActions
{
    /// <summary>None.</summary>
    None = 0,
    /// <summary>The tap: click a button, toggle a check box or switch, check a radio button (double tap in TalkBack / VoiceOver, Narrator's invoke, Space / Enter).</summary>
    Activate = 1,
    /// <summary>The long press.</summary>
    LongPress = 2,
    /// <summary>Raise the value one step (slider: arrow keys, swipe up in TalkBack / VoiceOver). TalkBack is offered it only with a <see cref="SkUiSemanticsInfo.Range"/>.</summary>
    Increment = 4,
    /// <summary>Lower the value one step; as <see cref="Increment"/>, TalkBack is offered it only with a <see cref="SkUiSemanticsInfo.Range"/>.</summary>
    Decrement = 8,
    /// <summary>Scroll one page towards the end.</summary>
    ScrollForward = 16,
    /// <summary>Scroll one page towards the start.</summary>
    ScrollBackward = 32,
    /// <summary>
    /// Close the element: a pane such as an open sheet (VoiceOver's escape gesture on the element or inside it, TalkBack's dismiss
    /// action). Offered by panes (<c>SkUiSheet</c>); a control of the app's can offer it too. Narrator has no dismiss: Escape reaches
    /// the focused control as a key.
    /// </summary>
    Dismiss = 64
}

/// <summary>An editable text field as screen readers see it: its selection (UTF-16 indices of the text read), and whether it can be changed.</summary>
/// <param name="SelectionStart">Start of the selection (the caret without one).</param>
/// <param name="SelectionEnd">End of the selection.</param>
/// <param name="IsPassword">The text is masked (read as bullets).</param>
/// <param name="IsReadOnly">The text cannot be changed.</param>
/// <param name="IsMultiline">Several lines (an editor).</param>
/// <param name="HasError">The input is invalid (the field's <c>HasError</c>).</param>
/// <param name="Message">The message under the field (its helper text, or its error text with an error), read after the field.</param>
/// <param name="Count">The count of its characters (<c>ShowsCharacterCount</c>), read after the message.</param>
/// <param name="Placeholder">The placeholder, while it shows under a raised label (which is the field's name then).</param>
internal readonly record struct SkUiSemanticsTextField(int SelectionStart, int SelectionEnd, bool IsPassword, bool IsReadOnly, bool IsMultiline,
    bool HasError = false, string? Message = null, string? Count = null, string? Placeholder = null)
{
    /// <summary>
    /// The hint of Android's <c>EditText</c>, which has no other place for these texts: the field's name, its helper text (an error has
    /// one of its own), the count and the placeholder.
    /// </summary>
    public string? HintText(string? name)
    {
        var helper = HasError ? null : Message;
        // Most fields have a name only: nothing is joined.
        return helper is null && Count is null && Placeholder is null ? name
            : string.Join(", ", new[] { name, helper, Count, Placeholder }.Where(static text => !string.IsNullOrWhiteSpace(text)));
    }
}

/// <summary>
/// A part drawn inside a control that is an element of its own: a button child of the control's element (a text field's or a
/// picker's clear button, a calendar's day, a link in a label's text), activated through the control (<see cref="ISkUiAccessibleNode.PerformSemanticsPartAction"/>).
/// </summary>
/// <param name="Id">Stable element id (<see cref="SkUiSemanticsTree.NewId"/>), kept by the control while it lives.</param>
/// <param name="Index">Which part, for the control's <c>PerformSemanticsPartAction</c>.</param>
/// <param name="Bounds">Where it is drawn, in the control's coordinates.</param>
/// <param name="Label">What it is read as.</param>
/// <param name="AutomationIdSuffix">Appended to the control's <c>AutomationId</c> for the part's; no id without one on the control.</param>
/// <param name="IsEnabled">Whether it can be activated now (a day that cannot be chosen is read, dimmed); the control's state applies too.</param>
/// <param name="Value">Its state read after the label (a day's "Selected, Today"); <c>null</c>: none.</param>
/// <param name="Range">
/// An adjustable part (a range slider's thumb): a slider element with this range, stepped by increment / decrement
/// (<see cref="ISkUiAccessibleNode.PerformSemanticsPartAction"/>) and set by value (<see cref="ISkUiAccessibleNode.SetSemanticsPartValue"/>);
/// <c>null</c>: <paramref name="Role"/>.
/// </param>
/// <param name="Role">What a part without a range is: a button or a link.</param>
/// <param name="Lines">
/// The boxes a part over several lines is drawn in (a wrapped link), in the control's coordinates: only they are hit, not the text beside
/// them inside <paramref name="Bounds"/>; <c>null</c>: all of the bounds.
/// </param>
internal readonly record struct SkUiSemanticsPart(int Id, int Index, Rect Bounds, string Label, string AutomationIdSuffix, bool IsEnabled = true,
    string? Value = null, SkUiSemanticsRange? Range = null, SkUiSemanticsRole Role = SkUiSemanticsRole.Button, IReadOnlyList<Rect>? Lines = null);

/// <summary>
/// A pane: a part of the surface that comes and goes as a whole (an open sheet, a dialog), read by its title when it appears, as
/// Android's pane titles, an iOS modal view and a UI Automation dialog.
/// </summary>
/// <param name="Title">What the pane is read as (a sheet's <c>Title</c>, else what it is: "Sheet", "Dialog").</param>
/// <param name="IsModal">The rest of the surface is not read while it shows (a modal sheet).</param>
/// <param name="Kind">What it is ("Sheet", "Dialog"): Narrator's landmark type.</param>
/// <param name="HasTitle">The title is the pane's own, shown (and read) by an element inside it; else it is the kind, which only the
/// pane carries (VoiceOver, with no pane title, announces it when the pane appears).</param>
internal readonly record struct SkUiSemanticsPane(string Title, bool IsModal, string Kind, bool HasTitle);

/// <summary>A range value: a slider's or a determinate progress bar's.</summary>
/// <param name="Minimum">Lowest value.</param>
/// <param name="Maximum">Highest value.</param>
/// <param name="Value">Current value.</param>
public readonly record struct SkUiSemanticsRange(double Minimum, double Maximum, double Value)
{
    /// <summary>Where <see cref="Value"/> lies between the bounds, from 0 to 1.</summary>
    public double Fraction => Maximum > Minimum ? Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1) : 0;
}

/// <summary>
/// What a drawn view or Core node reports to assistive technologies, filled by its <c>OnPopulateSemantics</c>. The
/// description, hint and heading level come from MAUI's <c>SemanticProperties</c> (SkUi*) or the node's semantic
/// properties (Core) and are applied on top. One instance is reused while the tree is built: do not keep it.
/// </summary>
public sealed class SkUiSemanticsInfo
{
    /// <summary>What the element is.</summary>
    public SkUiSemanticsRole Role { get; set; }

    /// <summary>
    /// The element's own text, read as its name: a label's text, a button's caption, a radio button's text content. A
    /// description replaces it.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>A value read after the name (e.g. "3 of 5"); range elements derive one from <see cref="Range"/> when <c>null</c>.</summary>
    public string? Value { get; set; }

    /// <summary>The checked state of a check box, switch or radio button; <c>null</c> when the element is not checkable.</summary>
    public SkUiCheckState? CheckState { get; set; }

    /// <summary>The range of a slider or a determinate progress bar; <c>null</c> otherwise.</summary>
    public SkUiSemanticsRange? Range { get; set; }

    /// <summary>
    /// Whether the element reacts to its actions (a disabled element is read as dimmed, and its actions do nothing). Default
    /// <c>true</c>.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>What can be done with the element.</summary>
    public SkUiSemanticsActions Actions { get; set; }

    /// <summary>Whether a scrolling element moves horizontally (its page actions scroll left / right).</summary>
    public bool IsHorizontal { get; set; }

    /// <summary>
    /// The control is a row of cells, as in a table: the elements inside are read from the leading side to the trailing one, whatever the
    /// order they are drawn in, and one by one, also where a control around the row has a description. The row itself is no element. Default
    /// <c>false</c>: in the order they are drawn.
    /// </summary>
    public bool IsCellRow { get; set; }

    /// <summary>
    /// Whether the element is expanded: a combo box's list is open, the content under a header shows. <c>null</c> (default): it does not
    /// expand. Except for a combo box and a text field it is read after the name, by the screen reader's own words where the platform has
    /// such a state, else as <see cref="SkUiStrings.ExpandedStateText"/> or <see cref="SkUiStrings.CollapsedStateText"/>: do not add it to
    /// <see cref="Value"/>. A screen reader's expand and collapse activate the element (<see cref="SkUiSemanticsActions.Activate"/>).
    /// </summary>
    public bool? IsExpanded { get; set; }

    /// <summary>An editable text field's state (<see cref="SkUiSemanticsRole.TextField"/>): screen readers edit and select its text.</summary>
    internal SkUiSemanticsTextField? TextField;

    /// <summary>The element is a pane (an open sheet's panel): a container read by its title when it appears; <c>null</c>: not one.</summary>
    internal SkUiSemanticsPane? Pane;

    /// <summary>Which of <see cref="Actions"/> go round to the other end (<see cref="ISkUiScrollStepper.WrapsAround"/>).</summary>
    internal SkUiSemanticsActions WrappingActions;

    internal string? Description;

    /// <summary>The node's badge as screen readers hear it (<see cref="SkUiBadge"/>), read after its name; <c>null</c>: none.</summary>
    internal string? Badge;
    internal string? Hint;
    internal SemanticHeadingLevel HeadingLevel;
    internal bool? IsInAccessibleTree;
    internal bool ExcludedWithChildren;
    /// <summary>The node's own live region (<see cref="SkUiAccessibility.LiveRegionProperty"/>); elements inside inherit it.</summary>
    internal SkUiLiveRegion LiveRegion;
    /// <summary>The value changes often (<see cref="SkUiAccessibility.UpdatesFrequentlyProperty"/>).</summary>
    internal bool UpdatesFrequently;
    /// <summary>The element stands for its subtree: its descendants are not read (a loading shimmer's skeleton).</summary>
    internal bool ChildrenHidden;
    internal string? AutomationId;
    /// <summary>
    /// A descendant whose <c>AutomationId</c> the element takes when it absorbs that descendant and has none of its own (a
    /// collection item container: its item's root), so UI tests find the item by the id the app gave it. Its named actions
    /// (<see cref="CustomActions"/>) are offered by the element too, so the item stays one element.
    /// </summary>
    internal ISkUiRenderable? AutomationIdRoot;
    /// <summary>A hosted native view (<see cref="SkUiMauiContentView"/>): the platform reads it itself.</summary>
    internal bool IsNative;
    /// <summary>Parts drawn inside the control that are elements of their own (<see cref="AddPart"/>).</summary>
    internal List<SkUiSemanticsPart>? Parts;

    /// <summary>Reports a drawn part as an element of its own, a child of the control's.</summary>
    internal void AddPart(in SkUiSemanticsPart part) => (Parts ??= []).Add(part);

    /// <summary>
    /// Named actions besides <see cref="Actions"/> (a reorderable item's "Move up"), in the order screen readers offer them;
    /// performed by their index (<see cref="ISkUiAccessibleNode.PerformSemanticsCustomAction"/>).
    /// </summary>
    internal List<string>? CustomActions;

    /// <summary>
    /// Offers a named action besides <see cref="Actions"/>, in TalkBack's actions menu and VoiceOver's actions rotor (none on
    /// Windows, where UI Automation has no such actions), in the order added. Returns its index, with which
    /// <c>OnSemanticsCustomAction</c> is called when the user chooses it; a control that derives from one with actions of its own
    /// calls the base first, so its indexes follow the base's.
    /// </summary>
    /// <param name="label">What the action is read as.</param>
    public int AddCustomAction(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        (CustomActions ??= []).Add(label);
        return CustomActions.Count - 1;
    }

    internal bool HasCustomActions => CustomActions is { Count: > 0 };

    internal void Reset()
    {
        Role = SkUiSemanticsRole.None;
        Text = Value = Description = Badge = Hint = AutomationId = null;
        AutomationIdRoot = null;
        CheckState = null;
        Range = null;
        IsEnabled = true;
        Actions = WrappingActions = SkUiSemanticsActions.None;
        IsHorizontal = false;
        IsCellRow = false;
        IsExpanded = null;
        TextField = null;
        Pane = null;
        HeadingLevel = SemanticHeadingLevel.None;
        IsInAccessibleTree = null;
        ExcludedWithChildren = false;
        ChildrenHidden = false;
        LiveRegion = SkUiLiveRegion.None;
        UpdatesFrequently = false;
        IsNative = false;
        Parts?.Clear();
        CustomActions?.Clear();
    }
}
