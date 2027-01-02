using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>Sees a key before a node handles it; <c>true</c>: used.</summary>
internal delegate bool SkUiKeyPreview(in SkUiKeyEvent key);

/// <summary>A key press the drawn tree is offered (<see cref="ISkUiKeyHandler"/>).</summary>
/// <param name="Key">The key.</param>
/// <param name="Modifiers">Modifier keys held.</param>
/// <param name="IsRepeat">A key held down repeating.</param>
/// <param name="Character">The character of a <see cref="SkUiKey.Character"/> key (0 otherwise).</param>
internal readonly record struct SkUiKeyEvent(SkUiKey Key, SkUiKeyModifiers Modifiers, bool IsRepeat, char Character = '\0')
{
    /// <summary>Whether a command modifier is held (Control, Alt or Command): the key is a shortcut, not input.</summary>
    public bool HasCommandModifier => (Modifiers & (SkUiKeyModifiers.Control | SkUiKeyModifiers.Alt | SkUiKeyModifiers.Command)) != 0;
}

/// <summary>
/// A drawn node that handles keys itself (a picker's arrow keys, a popup list's navigation and type-ahead): offered every key
/// while it or a descendant has keyboard focus (innermost first), before the focus manager's own handling (Tab, activation,
/// adjusting, scrolling). A surface without a focused node offers keys to its root.
/// </summary>
internal interface ISkUiKeyHandler
{
    /// <summary>Handles <paramref name="key"/>; returns whether it was used (it then goes no further).</summary>
    bool OnKeyDown(in SkUiKeyEvent key);
}

/// <summary>
/// A focusable node with stops of its own that Tab walks before focus leaves it (a range slider's thumbs): told, once Tab has
/// focused it, which way focus came in, so Tab reaches its first stop and Shift+Tab its last.
/// </summary>
internal interface ISkUiTabEntry
{
    /// <summary>Focus arrives by Tab (<paramref name="forward"/>) or Shift+Tab.</summary>
    void OnTabEntered(bool forward);
}

/// <summary>
/// A focusable node whose Tab stops are parts of it that are elements of their own for screen readers (a label's links): Tab and
/// Shift+Tab walk them before focus leaves the node, Enter activates the focused part (its part action), and Space scrolls, as on a
/// web page. The node is focused as a whole; <see cref="FocusedPart"/> says where in it. The platform bridges report the part's
/// element as the focused one.
/// </summary>
internal interface ISkUiPartFocus : ISkUiTabEntry
{
    /// <summary>The element id of the focused part; 0: the node itself (a label with a tap of its own), or no focus.</summary>
    int FocusedPart { get; }

    /// <summary>Whether the node itself is a stop before its parts (a label with a tap of its own), so its own element takes focus.</summary>
    bool TakesFocusItself { get; }

    /// <summary>Moves to the next (<paramref name="forward"/>) or previous stop inside the node; <c>false</c> past either end.</summary>
    bool MoveFocusedPart(bool forward);

    /// <summary>Whether <see cref="MoveFocusedPart"/> would move rather than let focus leave the node.</summary>
    bool CanMoveFocusedPart(bool forward);

    /// <summary>Makes the part with element id <paramref name="part"/> the focused one (a screen reader focused it); <c>false</c>: no stop.</summary>
    bool FocusPart(int part);

    /// <summary>
    /// A press at <paramref name="point"/> (surface DIPs) with <see cref="SkUiFocusManager.PointerPressFocuses"/>: when it is on a part that
    /// is a stop (a link), that part becomes the focused one and <c>true</c> is returned, so the press focuses the node.
    /// </summary>
    bool FocusPartAt(Point point);

    /// <summary>Where the focused part is drawn, in the node's coordinates (scrolled into view), or <c>null</c> for the node.</summary>
    Rect? FocusedPartBounds { get; }

    /// <summary>
    /// After a frame, while focused: the focused part is found in the content as it is now (the text changed: a link that went keeps
    /// focus at its place, on the link there now). Returns whether the focused part changed.
    /// </summary>
    bool SyncFocusedPart();
}

/// <summary>
/// A focusable node whose parts are not focusable themselves (a collection view's items): focus asked for inside it (a press
/// with <see cref="SkUiFocusManager.PointerPressFocuses"/>, a UI Automation client focusing an item) focuses the node with
/// that part as its current one.
/// </summary>
internal interface ISkUiItemFocusTarget
{
    /// <summary>Focus is about to come to the node for <paramref name="inside"/>, a node inside it: its part becomes current.</summary>
    void MakeCurrent(ISkUiRenderable inside);
}

/// <summary>Which nodes are one tab stop together: the same scope and name.</summary>
/// <param name="Scope">
/// What the group is of: the parent of unnamed radio buttons, a named radio group's page, a Core radio group's subscription, a chip group.
/// </param>
/// <param name="Name">The group's name; <c>null</c>: unnamed.</param>
internal readonly record struct SkUiFocusGroupKey(object Scope, string? Name);

/// <summary>A radio button or chip of either layer: its group is one tab stop, and the arrow keys move inside it.</summary>
internal interface ISkUiFocusGroupMember : ISkUiAccessibleNode
{
    /// <summary>Whether Tab enters the group here (the checked radio button, the first selected chip).</summary>
    bool IsChosen { get; }

    /// <summary>Its group; <c>null</c>: none.</summary>
    SkUiFocusGroupKey? FocusGroup { get; }
}

/// <summary>Modifier keys held with a key press, or during a pointer sample (<see cref="SkUiTouchEvent.Modifiers"/>, <see cref="SkUiPointer.Modifiers"/>).</summary>
[Flags]
public enum SkUiKeyModifiers
{
    /// <summary>None held, or the platform does not tell.</summary>
    None = 0,
    /// <summary>Shift.</summary>
    Shift = 1,
    /// <summary>Control (Ctrl).</summary>
    Control = 2,
    /// <summary>Alt (Option on Apple keyboards).</summary>
    Alt = 4,
    /// <summary>Command on Apple keyboards.</summary>
    Command = 8
}

/// <summary>
/// Keyboard focus of one surface (UI thread): at most one drawn node of either layer is focused, while the surface has
/// the platform's keyboard focus. Tab / Shift+Tab walk the focusable nodes (visible, enabled, tab stops, interactive) by
/// MAUI's <c>TabIndex</c>, then tree order (a radio group or a chip group is one stop), and leave the surface at either end; Space / Enter
/// activate the focused node, arrow keys adjust it (a slider), move inside its radio group or scroll its scroller,
/// Page Up / Page Down scroll by page. The look's focus ring shows while focus came from the keyboard (after a key press, or programmatic focus while the keyboard was last used);
/// a pointer press hides it.
/// </summary>
internal sealed class SkUiFocusManager(SkUiView root)
{
    /// <summary>Line step of arrow-key scrolling, DIPs.</summary>
    internal const double LineStep = 40;

    // The surfaces of this UI thread with a focused node. Per thread: a surface's focus changes on its UI thread only, and a tree
    // change there concerns only that thread's surfaces, so windows with a UI thread each (Windows), and test collections running in
    // parallel, never share it (a shared list let one thread's clean-up drop another thread's live entry, or throw).
    [ThreadStatic] private static List<WeakReference<SkUiFocusManager>>? _threadHolders;
    // Per UI thread too (false until a key press: a thread static starts at its default): a key press on one window's thread
    // shows focus rings there only.
    [ThreadStatic] private static bool _lastInputWasKey;
    private readonly List<ISkUiAccessibleNode> _order = [];
    private readonly List<(int TabIndex, int Position, ISkUiAccessibleNode Node)> _sorted = [];
    private readonly List<ISkUiRenderable> _scratch = [];
    private readonly List<(ISkUiFocusGroupMember Node, SkUiFocusGroupKey Group)> _grouped = [];
    private readonly SkUiSemanticsInfo _info = new();
    private ISkUiAccessibleNode? _focused;
    private bool _ringVisible;
    private bool _hasNativeFocus = true;

    /// <summary>The focused node, or <c>null</c>.</summary>
    public ISkUiAccessibleNode? Focused => _focused;

    /// <summary>Whether the focused node shows its focus ring.</summary>
    public bool IsRingVisible => _ringVisible;

    /// <summary>Set by the platform handler: takes the platform's keyboard focus for the surface; returns whether it has it.</summary>
    public Func<bool>? RequestNativeFocus { get; set; }

    /// <summary>Set by the platform handler: gives the platform's keyboard focus up (the focused drawn node was unfocused).</summary>
    public Action? ReleaseNativeFocus { get; set; }

    /// <summary>
    /// Set by the platform handler where a press gives a surface no keyboard focus (the Mac): the surface gets the window's keys without a
    /// focused node, unless something else in the window has them; returns whether it does (<see cref="OnPanesChanged"/>).
    /// </summary>
    public Func<bool>? RequestNativeKeys { get; set; }

    // The surface has the keys for a modal pane only: given up as the pane goes, unless a node took the focus meanwhile.
    private bool _hasKeysForPane;

    /// <summary>
    /// Set by the platform handler: native scrollers around the surface show this rectangle of it (surface DIPs: the newly
    /// focused node, where drawn scrollers move it), as they do for a focused native control.
    /// </summary>
    public Action<Rect>? RequestNativeReveal { get; set; }

    /// <summary>
    /// Set by the platform handler (or tests): the platform's text input, which a focused text field
    /// (<see cref="ISkUiTextInputNode"/>) is attached to while it has focus.
    /// </summary>
    public ISkUiTextInputProxy? TextInput
    {
        get => _textInput;
        set
        {
            if (ReferenceEquals(_textInput, value))
                return;
            if (_focused is ISkUiTextInputNode { WantsTextInput: true } attached)
                _textInput?.Detach(attached.TextInputClient);
            _textInput = value;
            if (_focused is ISkUiTextInputNode { WantsTextInput: true } focused && _hasNativeFocus)
                value?.Attach(focused.TextInputClient);
        }
    }

    private ISkUiTextInputProxy? _textInput;

    /// <summary>
    /// Whether a pointer press focuses the interactive node it hits (the node or its nearest focusable ancestor), without
    /// the ring: on Windows, as WinUI's controls. Off by default.
    /// </summary>
    public bool PointerPressFocuses { get; set; }

    /// <summary>
    /// A press hit <paramref name="leaf"/>: focuses its nearest focusable node when <see cref="PointerPressFocuses"/>, unless
    /// that is a text field or inside one (a button in a field's leading or trailing view keeps the field focused).
    /// </summary>
    internal void OnPointerPressed(ISkUiRenderable leaf, Point point)
    {
        if (!PointerPressFocuses || !SkUiAccessibility.IsEnabled)
            return;
        // The focused node and part before: a press on another link of the focused label moves only its part.
        var (focused, part) = (_focused, FocusedPart);
        ISkUiAccessibleNode? target = null;
        for (ISkUiRenderable? current = leaf; current is not null; current = current.RenderParent)
        {
            // A text field focuses itself: on a click, or on a tap (a touch that scrolls does not), whose handling depends on
            // whether the field had focus before (a tap on the caret of a focused field opens the edit menu).
            if (current is ISkUiTextInputNode { WantsTextInput: true })
                return;
            // A label whose links are its only stops takes focus from a press on a link only, with that link focused: a press on its
            // text goes on to the card around it, or focuses nothing.
            if (target is null && current is ISkUiAccessibleNode { IsKeyboardFocusable: true } node
                && (node is not ISkUiPartFocus { TakesFocusItself: false } parts || parts.FocusPartAt(point)))
                target = node;
        }
        if (target is null)
            return;
        // A list focused by a press on one of its items makes that item its current one first.
        if (target is ISkUiItemFocusTarget pressed)
            pressed.MakeCurrent(leaf);
        if (Focus(target, ring: false) && ReferenceEquals(focused, target) && ReferenceEquals(_focused, target) && FocusedPart != part)
            PartFocusMoved(reveal: false);
    }

    /// <summary>
    /// Focuses <paramref name="node"/>, or, when it takes no focus itself, the nearest node around it whose parts take focus
    /// through it (a collection view for one of its items, which becomes current); returns whether either is focused.
    /// </summary>
    public bool FocusOrOwner(ISkUiAccessibleNode node)
    {
        if (Focus(node))
            return true;
        for (var current = node.RenderParent; current is not null; current = current.RenderParent)
            if (current is ISkUiItemFocusTarget owner and ISkUiAccessibleNode { IsKeyboardFocusable: true } focusable)
            {
                owner.MakeCurrent(node);
                return Focus(focusable);
            }
        return false;
    }

    /// <summary>Raised after the focused node changed (the platform bridge moves the screen reader's keyboard focus).</summary>
    public event Action<ISkUiAccessibleNode?>? FocusChanged;

    /// <summary>The surfaces of the calling UI thread with a focused node (weakly).</summary>
    private static List<WeakReference<SkUiFocusManager>> Holders => _threadHolders ??= [];

    /// <summary>Whether the last input of this UI thread was a key (focus given then shows its ring).</summary>
    internal static bool LastInputWasKey => _lastInputWasKey;

    /// <summary>A pointer pressed somewhere: focus rings (of this UI thread's surfaces) hide until the next key press (focus-visible).</summary>
    internal static void NotePointerInput()
    {
        if (!_lastInputWasKey)
            return;
        _lastInputWasKey = false;
        for (var index = Holders.Count - 1; index >= 0; index--)
            if (LiveHolder(index) is { } manager)
                manager.SetRingVisible(false);
    }

    /// <summary>
    /// The platform focus of the surface changed. Gained by Tab (<paramref name="forward"/> set) focuses the first or last
    /// node; lost unfocuses the focused node (MAUI's <c>IsFocused</c> follows keyboard focus). Returns whether a drawn node
    /// has focus afterwards: a surface tabbed into with nothing to focus passes focus on.
    /// </summary>
    public bool OnNativeFocusChanged(bool focused, bool? forward = null)
    {
        _hasNativeFocus = focused;
        if (!focused)
        {
            SetFocused(null, ring: false);
            return false;
        }
        if (_focused is null && forward is { } direction && SkUiAccessibility.IsEnabled)
        {
            _lastInputWasKey = true;
            BuildOrder();
            var first = _order.Count == 0 ? null : direction ? _order[0] : _order[^1];
            _order.Clear();
            if (first is not null)
                FocusByTab(first, direction);
        }
        return _focused is not null;
    }

    /// <summary>
    /// Whether any node of the surface takes keyboard focus now (UIKit asks on focus searches): stops at the first one, no
    /// order is built.
    /// </summary>
    public bool HasFocusableNodes => SkUiAccessibility.IsEnabled && AnyFocusable(Scope);

    /// <summary>Where focus can go: the topmost modal pane (an open modal sheet, which traps focus; not one closing), else the whole surface.</summary>
    private ISkUiRenderable Scope => root.FocusPane ?? root;

    private bool AnyFocusable(ISkUiRenderable node)
    {
        if (IsBlocked(node) || root.IsLeavingPane(node) || node is ISkUiKeyboardScope { TakesTabStops: false })
            return false;
        if (node is ISkUiAccessibleNode { IsKeyboardFocusable: true })
            return true;
        var start = _scratch.Count;
        node.GetRenderChildren(_scratch);
        try
        {
            for (var index = start; index < _scratch.Count; index++)
                if (AnyFocusable(_scratch[index]))
                    return true;
        }
        finally
        {
            _scratch.RemoveRange(start, _scratch.Count - start);
        }
        return false;
    }

    /// <summary>
    /// Whether keyboard focus skips <paramref name="node"/> and its subtree: hidden, input-transparent, disabled, hiding its
    /// subtree from input (a skeleton), or taken out of accessibility (<see cref="SkUiView.IsAccessibilityEnabled"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="textInput">For a text field: subtrees taken out of accessibility do not block it (a field is typed in either way).</param>
    private static bool IsBlocked(ISkUiRenderable node, bool textInput = false) =>
        (node is ISkUiInputNode input && (!input.IsHitTestVisible || !input.IsInputEnabled || !input.HitTestsChildren))
        || (!textInput && node is SkUiView { IsAccessibilityEnabled: false });

    /// <summary>
    /// Whether <paramref name="node"/> can have focus now: a text field when it can take text focus (visible and enabled, also
    /// without being a tab stop or with accessibility off), any other node when it is keyboard focusable and accessibility is on.
    /// </summary>
    private bool CanFocus(ISkUiAccessibleNode node) => node is ISkUiTextInputNode { WantsTextInput: true } textField
        ? textField.CanTakeTextFocus && IsLive(node, textInput: true)
        : SkUiAccessibility.IsEnabled && node.IsKeyboardFocusable && node is not ISkUiInputNode { HitTestsSelf: false } && IsLive(node);

    /// <summary>Platform hooks are set and the surface starts without keyboard focus.</summary>
    public void Connect() => _hasNativeFocus = false;

    /// <summary>The surface went away: nothing stays focused.</summary>
    public void Disconnect()
    {
        SetFocused(null, ring: false);
        TextInput = null;
        RequestNativeFocus = null;
        ReleaseNativeFocus = null;
        RequestNativeKeys = null;
        _hasKeysForPane = false;
        RequestNativeReveal = null;
        _hasNativeFocus = true;
    }

    /// <summary>Focuses <paramref name="node"/> (taking the surface's platform focus first); returns whether it is focused.</summary>
    public bool Focus(ISkUiAccessibleNode node, bool? ring = null)
    {
        if (!CanFocus(node))
            return false;
        // Asked every time rather than trusting the last report: platform focus events can arrive late (WinUI raises
        // GotFocus / LostFocus asynchronously). The request returns at once when the surface has focus already; the gain it
        // reports (OnNativeFocusChanged, no direction) focuses nothing itself.
        if (RequestNativeFocus is { } request)
        {
            if (!request())
                return false;
            _hasNativeFocus = true;
        }
        else if (!_hasNativeFocus)
        {
            return false;
        }
        SetFocused(node, ring ?? _lastInputWasKey);
        Reveal(node);
        return true;
    }

    /// <summary>Scrolls <paramref name="node"/> (its focused part) into view, in drawn scrollers and then in native ones.</summary>
    private void Reveal(ISkUiAccessibleNode node)
    {
        if (SkUiSemantics.BringIntoView(node, (node as ISkUiPartFocus)?.FocusedPartBounds) is { } bounds)
            RequestNativeReveal?.Invoke(bounds);
    }

    /// <summary>
    /// Focuses <paramref name="node"/> as Tab (<paramref name="forward"/>) or Shift+Tab reaches it. A node with stops of its own is told
    /// first when its parts take focus (<see cref="ISkUiPartFocus"/>: the part is reported and scrolled to as focus arrives), else after.
    /// </summary>
    private bool FocusByTab(ISkUiAccessibleNode node, bool forward)
    {
        if (node is ISkUiPartFocus parts)
        {
            // Tab coming round to the focused node (a modal pane with one stop) focuses nothing new: the part is reported here.
            var had = ReferenceEquals(_focused, node) ? parts.FocusedPart : -1;
            parts.OnTabEntered(forward);
            if (!Focus(node, ring: true))
                return false;
            if (had >= 0 && had != parts.FocusedPart)
                PartFocusMoved(reveal: false);
            return true;
        }
        if (!Focus(node, ring: true))
            return false;
        (node as ISkUiTabEntry)?.OnTabEntered(forward);
        return true;
    }

    /// <summary>
    /// The focused node's focused part changed while the node kept focus: it is scrolled into view (<paramref name="reveal"/>), the
    /// semantics are built again and the platform bridges move the reader's focus to it.
    /// </summary>
    private void PartFocusMoved(bool reveal)
    {
        if (_focused is not { } node)
            return;
        if (reveal)
            Reveal(node);
        SkUiSemantics.Invalidate(root);
        if (IsQuiet)
            IsFocusQuiet = true;
        else
            FocusChanged?.Invoke(node);
    }

    /// <summary>
    /// A press on a part of <paramref name="node"/> (a link) made it the focused part (<paramref name="moved"/>: another than before), the
    /// one Tab goes on from. When the node has focus, the reader's focus follows; else, with <see cref="PointerPressFocuses"/>, the node
    /// takes focus without the ring (it took the press on its link from what is around it).
    /// </summary>
    internal void OnPartPressed(ISkUiAccessibleNode node, bool moved)
    {
        if (ReferenceEquals(_focused, node))
        {
            if (moved)
                PartFocusMoved(reveal: false);
        }
        else if (PointerPressFocuses && SkUiAccessibility.IsEnabled)
            Focus(node, ring: false);
    }

    /// <summary>The element id of the focused node's focused part (<see cref="ISkUiPartFocus"/>), or 0.</summary>
    public int FocusedPart => (_focused as ISkUiPartFocus)?.FocusedPart ?? 0;

    /// <summary>
    /// Focuses the drawn node of a screen reader's element (<paramref name="source"/>, with its <paramref name="part"/> index, -1 for
    /// none): a link of a label focuses the label with that link focused, an item of a list the list (<see cref="FocusOrOwner"/>).
    /// </summary>
    public bool FocusElement(ISkUiAccessibleNode source, int part)
    {
        if (part <= 0 || source is not ISkUiPartFocus parts)
            return FocusOrOwner(source);
        if (!CanFocus(source) || !parts.FocusPart(part))
            return false;
        if (!ReferenceEquals(_focused, source))
            return Focus(source);
        PartFocusMoved(reveal: true);
        return true;
    }

    // A field this close above the keyboard's top counts as above it.
    private const double KeyboardTolerance = 0.5;

    private double _keyboardTop = double.PositiveInfinity;
    // The drawn scrollers that made room for the keyboard, innermost first.
    private readonly List<WeakReference<ISkUiScrollHost>> _keyboardScrollers = [];
    // Bumped by each reveal: one still scrolling stops when a newer one (another field, keyboard top) started.
    private int _revealVersion;
    private Rect _fieldBounds;

    /// <summary>
    /// Set by the platform's text input: where the soft keyboard begins, in surface DIPs (positive infinity: no keyboard over the
    /// surface). A focused text field is kept above it: its vertical drawn scrollers let their content scroll out from under the
    /// keyboard and show the field, innermost first; without one, or when they cannot, native scrollers around the surface are
    /// asked to show it.
    /// </summary>
    public void SetKeyboardTop(double surfaceY)
    {
        // Exact: the same report changes nothing.
        if (surfaceY == _keyboardTop)
            return;
        _keyboardTop = surfaceY;
        KeyboardTopChanged?.Invoke();
        // A root whose SafeAreaEdges keep its bottom clear of the keyboard lays out again and reveals the field after that,
        // in the smaller viewports; revealing now would scroll by the old geometry first.
        if (!root.OnKeyboardTopChanged(surfaceY, this))
            RevealFocusedField();
    }

    /// <summary>Where the soft keyboard begins, in surface DIPs (<see cref="SetKeyboardTop"/>); positive infinity: none over the surface.</summary>
    internal double KeyboardTop => _keyboardTop;

    private double _coveringKeyboardTop = double.PositiveInfinity;

    /// <summary>
    /// Set by a platform whose own soft input mode keeps the focused field in view (Android's adjust-pan and adjust-resize): where
    /// the soft keyboard begins, in surface DIPs (positive infinity: none over the surface). Unlike <see cref="SetKeyboardTop"/>
    /// nothing scrolls or pads for it; only what asks for <see cref="CoveringKeyboardTop"/> keeps clear of the keyboard.
    /// </summary>
    public void SetCoveringKeyboardTop(double surfaceY)
    {
        // Exact: the same report changes nothing.
        if (surfaceY == _coveringKeyboardTop)
            return;
        _coveringKeyboardTop = surfaceY;
        KeyboardTopChanged?.Invoke();
    }

    /// <summary>Where the soft keyboard begins on every platform, in surface DIPs, for a sheet that ends above it; positive infinity: none over the surface.</summary>
    internal double CoveringKeyboardTop => Math.Min(_keyboardTop, _coveringKeyboardTop);

    /// <summary>
    /// Raised when <see cref="KeyboardTop"/> or <see cref="CoveringKeyboardTop"/> changed (an autocomplete's list keeps above the
    /// keyboard).
    /// </summary>
    internal event Action? KeyboardTopChanged;

    /// <summary>
    /// Where a keyboard <paramref name="height"/> DIPs tall, beginning at <paramref name="top"/> in a surface's coordinates, begins
    /// in a surface <paramref name="surfaceHeight"/> DIPs tall: positive infinity when it begins at or below the surface's bottom
    /// (hidden, a hardware keyboard's bar below it, or a surface that ends at the keyboard's top) or has no height.
    /// </summary>
    internal static double KeyboardTopInSurface(double top, double height, double surfaceHeight) =>
        height <= 0 || top >= surfaceHeight - KeyboardTolerance ? double.PositiveInfinity : top;

    /// <summary>How many times <see cref="RevealFocusedField"/> ran (a root's arrange reveals once).</summary>
    internal int RevealCount => _revealVersion;

    /// <summary>Keeps the focused text field above the soft keyboard (see <see cref="SetKeyboardTop"/>).</summary>
    internal void RevealFocusedField()
    {
        var version = ++_revealVersion;
        List<ISkUiScrollHost>? scrollers = null;
        if (_focused is ISkUiTextInputNode { WantsTextInput: true } field && !double.IsPositiveInfinity(_keyboardTop))
        {
            // Every vertical drawn scroller that scrolls the field makes room for the part of its viewport the keyboard covers (not the
            // page behind a sheet shown over it).
            for (var scroller = SkUiSemantics.ScrollHostAround(field); scroller is not null; scroller = SkUiSemantics.ScrollHostAround(scroller))
                if (scroller.Scroller.Vertical && SkUiDiagnostics.GetRootBounds(scroller) is { } port)
                {
                    scroller.KeyboardInset = Math.Max(0, Math.Min(port.Height, port.Bottom - _keyboardTop));
                    (scrollers ??= []).Add(scroller);
                }
            if (scrollers is not null)
                _ = RevealAsync(field, scrollers, version);
            else if (field.TextInputClient.GetFieldBounds() is var fieldBounds && fieldBounds.Bottom > _keyboardTop)
                RequestNativeReveal?.Invoke(fieldBounds);
        }
        // The scrollers that made room before and no longer hold the focused field (another field's, or none now) give it back.
        foreach (var reference in _keyboardScrollers)
            if (reference.TryGetTarget(out var previous) && scrollers?.Contains(previous) != true)
                previous.KeyboardInset = 0;
        _keyboardScrollers.Clear();
        if (scrollers is not null)
            foreach (var scroller in scrollers)
                _keyboardScrollers.Add(new WeakReference<ISkUiScrollHost>(scroller));
    }

    /// <summary>
    /// Shows the field from the innermost scroller out, each after the one inside it settled, while the keyboard still covers it
    /// (a short scroller nested in a taller one cannot show it alone); native scrollers around the surface last.
    /// </summary>
    private async Task RevealAsync(ISkUiTextInputNode field, List<ISkUiScrollHost> scrollers, int version)
    {
        foreach (var scroller in scrollers)
        {
            await ((scroller, field) switch
            {
                (SkUiScrollView view, Element element) => view.ScrollToAsync(element, ScrollToPosition.MakeVisible, animated: true),
                (SkUiScrollView view, Core.SkUiCoreNode node) => view.ScrollToAsync(node, ScrollToPosition.MakeVisible, animated: true),
                (Core.SkUiCoreScrollView view, Core.SkUiCoreNode node) => view.ScrollToAsync(node, ScrollToPosition.MakeVisible, animated: true),
                _ => Task.CompletedTask
            });
            if (version != _revealVersion || !ReferenceEquals(_focused, field))
                return;
            if (field.TextInputClient.GetFieldBounds().Bottom <= _keyboardTop + KeyboardTolerance)
                return;
        }
        RequestNativeReveal?.Invoke(field.TextInputClient.GetFieldBounds());
    }

    /// <summary>
    /// A frame was committed: a focused text field that moved (scrolled, laid out again) tells the platform's text input, whose
    /// candidate window and menus follow it.
    /// </summary>
    internal void OnFrameCommitted()
    {
        // The text of a label whose link has focus changed: the link there now has it, or the label lost its last stop.
        if (_focused is ISkUiPartFocus parts && parts.SyncFocusedPart())
        {
            Validate();
            PartFocusMoved(reveal: false);
        }
        if (_textInput is null || _focused is not ISkUiTextInputNode { WantsTextInput: true } field)
            return;
        var client = field.TextInputClient;
        var bounds = client.GetFieldBounds();
        if (bounds == _fieldBounds)
            return;
        _fieldBounds = bounds;
        _textInput.GeometryChanged(client);
    }

    /// <summary>
    /// Whether <paramref name="node"/> edits text changed (a stepper showing or hiding its value): while focused, it is attached to
    /// or detached from the platform's text input.
    /// </summary>
    internal void TextInputChanged(ISkUiTextInputNode node)
    {
        if (!ReferenceEquals(_focused, node) || !_hasNativeFocus)
            return;
        if (node.WantsTextInput)
            _textInput?.Attach(node.TextInputClient);
        else
            _textInput?.Detach(node.TextInputClient);
    }

    /// <summary>Unfocuses <paramref name="node"/> when it is the focused node; the surface gives its platform focus up.</summary>
    public void Unfocus(ISkUiAccessibleNode node)
    {
        if (!ReferenceEquals(_focused, node))
            return;
        SetFocused(null, ring: false);
        ReleaseNativeFocus?.Invoke();
    }

    /// <summary>
    /// A key went down while the surface has keyboard focus; returns whether the drawn tree used it (otherwise the
    /// platform handles it, e.g. Tab past the last node moves to the next native control).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">Modifier keys held.</param>
    /// <param name="isRepeat">A key held down repeating: it does not activate again (a held Enter would click many times).</param>
    /// <param name="character">The character of a <see cref="SkUiKey.Character"/> key.</param>
    public bool KeyDown(SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None, bool isRepeat = false, char character = '\0')
    {
        if (!SkUiAccessibility.IsEnabled && _focused is not ISkUiTextInputNode { WantsTextInput: true })
            return false;
        _lastInputWasKey = true;
        Validate();
        if (_focused is not null && !_ringVisible && key is not (SkUiKey.None or SkUiKey.Character))
            SetRingVisible(true);
        if (key != SkUiKey.None && OfferKey(new SkUiKeyEvent(key, modifiers, isRepeat, character)))
            return true;
        switch (key)
        {
            case SkUiKey.Tab when (modifiers & (SkUiKeyModifiers.Control | SkUiKeyModifiers.Alt | SkUiKeyModifiers.Command)) == 0:
                return MoveFocus(forward: (modifiers & SkUiKeyModifiers.Shift) == 0);
            // A focused part (a link) opens with Enter only, as links do on the web and macOS; Space scrolls by a page.
            case SkUiKey.Enter when _focused is ISkUiPartFocus { FocusedPart: > 0 and var part }:
                return isRepeat || _focused.PerformSemanticsPartAction(part, SkUiSemanticsActions.Activate);
            case SkUiKey.Space when _focused is ISkUiPartFocus { FocusedPart: > 0 }:
                return ScrollFocused(forward: (modifiers & SkUiKeyModifiers.Shift) == 0, page: true);
            case SkUiKey.Enter or SkUiKey.Space:
                // A repeat of a key that activated is used (not handed to the platform), without activating again.
                return _focused is not null && (isRepeat || Perform(_focused, SkUiSemanticsActions.Activate));
            case SkUiKey.Left or SkUiKey.Right or SkUiKey.Up or SkUiKey.Down:
                return Arrow(key);
            case SkUiKey.PageUp or SkUiKey.PageDown:
                return ScrollFocused(key == SkUiKey.PageDown, page: true);
            case SkUiKey.Home or SkUiKey.End:
                return HomeEnd(key == SkUiKey.End);
        }
        return false;
    }

    /// <summary>
    /// Offers <paramref name="key"/> to the focused node and those around it, innermost first (the root without focus): at each the app's
    /// handlers (<see cref="SkUiView.KeyDown"/>), then what the control does with it. A modal sheet the user is flinging away holds no
    /// focus any more, but Escape still closes it, as Back does: it comes first when the focus is not in it.
    /// </summary>
    private bool OfferKey(in SkUiKeyEvent key)
    {
        if (root.ModalPane is ISkUiSheetPane { SheetController: { IsFlungAway: true } flung } pane
            && (_focused is null || !ReferenceEquals(LeavingPaneAround(_focused), pane)) && flung.OnKeyDown(key))
            return true;
        var args = IsTyping(key) ? null : new SkUiKeyEventArgs(key.Key, key.Modifiers, key.IsRepeat, key.Character);
        var modal = root.FocusPane;
        var focused = _focused;
        for (ISkUiRenderable? current = _focused ?? Scope; current is not null; current = current.RenderParent)
        {
            if (args is not null && current is ISkUiAccessibleNode node)
            {
                node.RaiseKeyDown(args);
                // A handler that moved the focus used the key: it must not go on to what has the focus now (Enter would activate it).
                if (args.Handled || !ReferenceEquals(_focused, focused))
                    return true;
            }
            if (current is ISkUiKeyHandler handler && handler.OnKeyDown(key))
                return true;
            // What is behind a modal pane gets no keys: a page's shortcuts do not run under a dialog.
            if (ReferenceEquals(current, modal))
                args = null;
        }
        return false;
    }

    /// <summary>
    /// Whether <paramref name="key"/> types into the focused text field: no key event, on any platform. Only some deliver typing as keys
    /// (Android's hardware keyboards); the others hand it to their input method.
    /// </summary>
    private bool IsTyping(in SkUiKeyEvent key)
    {
        if (_focused is not ISkUiTextInputNode { WantsTextInput: true } || key.Key is not (SkUiKey.Character or SkUiKey.Space or SkUiKey.Enter))
            return false;
        // Control with Alt is AltGr, which types characters.
        return (key.Modifiers & (SkUiKeyModifiers.Control | SkUiKeyModifiers.Alt)) == (SkUiKeyModifiers.Control | SkUiKeyModifiers.Alt)
            || (key.Modifiers & (SkUiKeyModifiers.Control | SkUiKeyModifiers.Command)) == 0;
    }

    /// <summary>Moves focus to the next / previous node in tab order; <c>false</c> at either end (focus leaves the surface).</summary>
    public bool MoveFocus(bool forward)
    {
        // Stops inside the focused node (a label's links) come first.
        if (_focused is ISkUiPartFocus parts && CanFocus(_focused) && parts.MoveFocusedPart(forward))
        {
            SetRingVisible(true);
            PartFocusMoved(reveal: true);
            return true;
        }
        var target = NextInOrder(forward);
        return target is not null && FocusByTab(target, forward);
    }

    /// <summary>Whether Tab (<paramref name="forward"/>) or Shift+Tab would move the drawn focus rather than leave the surface.</summary>
    public bool CanMoveFocus(bool forward) =>
        (_focused is ISkUiPartFocus parts && parts.CanMoveFocusedPart(forward)) || NextInOrder(forward) is not null;

    /// <summary>The node Tab / Shift+Tab moves to, or <c>null</c> past either end.</summary>
    private ISkUiAccessibleNode? NextInOrder(bool forward)
    {
        BuildOrder();
        var index = PlaceInOrder is { } place ? _order.IndexOf(place) : -1;
        var next = index < 0 ? (forward ? 0 : _order.Count - 1) : index + (forward ? 1 : -1);
        // A modal pane traps focus: past either end, Tab goes round to the other.
        if (root.FocusPane is not null && _order.Count > 0)
            next = (next + _order.Count) % _order.Count;
        var target = next >= 0 && next < _order.Count ? _order[next] : null;
        // The order is rebuilt each time: keeping it would keep removed nodes alive.
        _order.Clear();
        return target;
    }

    /// <summary>
    /// The node Tab goes on from: the focused one, or, when that is in a sheet on its way out (no longer in the order), the one the sheet
    /// gives the focus back to, so the user keeps their place on the page. That may be in another closing sheet, which has one of its own.
    /// </summary>
    private ISkUiAccessibleNode? PlaceInOrder
    {
        get
        {
            var place = _focused;
            // Bounded: two sheets made modal again in turn can each have had the focus before the other.
            for (var sheets = 0; sheets < MaximumClosingSheets && place is not null && LeavingPaneAround(place) is { } pane; sheets++)
                place = pane.SheetController.FocusBefore;
            return place;
        }
    }

    private const int MaximumClosingSheets = 8;

    private ISkUiSheetPane? LeavingPaneAround(ISkUiRenderable node)
    {
        for (ISkUiRenderable? current = node; current is not null; current = current.RenderParent)
            if (root.IsLeavingPane(current))
                return current as ISkUiSheetPane;
        return null;
    }

    /// <summary>Focuses the first node in tab order (focus asked of a surface root that is not focusable itself).</summary>
    public bool FocusFirst()
    {
        BuildOrder();
        var first = _order.Count > 0 ? _order[0] : null;
        _order.Clear();
        return first is not null && Focus(first);
    }

    /// <summary>
    /// <see cref="FocusFirst"/> while the screen reader is sent to another element (an opened sheet's title): a reader that follows
    /// keyboard focus must not come after it (<see cref="IsQuiet"/>).
    /// </summary>
    public bool FocusFirstQuietly()
    {
        _focusesQuietly = true;
        try
        {
            return FocusFirst();
        }
        finally
        {
            _focusesQuietly = false;
        }
    }

    /// <summary><see cref="Focus"/> while the screen reader is sent to an element of its own (<see cref="IsQuiet"/>), as a sheet closes.</summary>
    public bool FocusQuietly(ISkUiAccessibleNode node)
    {
        _focusesQuietly = true;
        try
        {
            return Focus(node);
        }
        finally
        {
            _focusesQuietly = false;
        }
    }

    private bool _focusesQuietly;

    /// <summary>
    /// Whether a focus change made now is one the screen reader is not to follow: in <see cref="FocusFirstQuietly"/> and
    /// <see cref="FocusQuietly"/>, and while a modal sheet with a title opens (the reader goes to the title as it is open). Android's
    /// bridge sends no focus event then: TalkBack acts on one up to some 200 ms later, after it was sent elsewhere, and moves to the
    /// focused node.
    /// </summary>
    public bool IsQuiet => _focusesQuietly || root.ModalPane is ISkUiSheetPane { SheetController.IsOpeningToTitle: true };

    /// <summary>
    /// Whether the reader was sent elsewhere as the focused node took focus, or was focused again, quietly: focusing it once more (a Core
    /// node's <c>Focus()</c>, Tab coming round to it) reports it then. MAUI's <c>Focus()</c> does nothing on a view that has focus.
    /// </summary>
    public bool IsFocusQuiet { get; private set; }

    /// <summary>The focusable nodes in tab order (tests, diagnostics).</summary>
    internal IReadOnlyList<ISkUiAccessibleNode> GetTabOrder()
    {
        BuildOrder();
        ISkUiAccessibleNode[] order = [.. _order];
        _order.Clear();
        return order;
    }

    /// <summary>
    /// Clears focus from a node that left the surface or stopped being focusable (hidden, disabled, taken out of
    /// accessibility; or accessibility switched off app-wide).
    /// </summary>
    public void Validate()
    {
        if (_focused is { } focused && !CanFocus(focused))
            SetFocused(null, ring: false);
    }

    /// <summary>
    /// The surface's modal panes changed: focus outside the topmost is let go of, and Escape must reach a sheet opened with the mouse, when
    /// nothing has the focus. The surface then takes the keys alone: no node is focused and no ring shows, as after any press.
    /// </summary>
    public void OnPanesChanged()
    {
        Validate();
        if (HasPane)
        {
            // Asked whatever _hasNativeFocus says: a field that had the focus on the page has given its input view up without a report.
            if (_focused is null && RequestNativeKeys?.Invoke() == true)
                _hasKeysForPane = true;
        }
        else if (_hasKeysForPane)
        {
            _hasKeysForPane = false;
            if (_focused is null)
                ReleaseNativeFocus?.Invoke();
        }
    }

    /// <summary>Whether a modal pane (an open modal sheet) holds the keyboard focus: it takes keys, such as Escape, also with nothing focused.</summary>
    public bool HasPane => root.FocusPane is not null;

    /// <summary>The drawn tree changed (a subtree detached, a node hidden or disabled): every surface of this UI thread re-checks its focused node.</summary>
    internal static void ValidateAll()
    {
        for (var index = Holders.Count - 1; index >= 0; index--)
            LiveHolder(index)?.Validate();
    }

    /// <summary>The surface at <paramref name="index"/> while it still has a focused node; drops it from the list otherwise.</summary>
    private static SkUiFocusManager? LiveHolder(int index)
    {
        var holders = Holders;
        if (index < holders.Count && holders[index].TryGetTarget(out var manager) && manager._focused is not null)
            return manager;
        if (index < holders.Count)
            holders.RemoveAt(index);
        return null;
    }

    private void SetFocused(ISkUiAccessibleNode? node, bool ring)
    {
        var previous = _focused;
        if (ReferenceEquals(previous, node))
        {
            SetRingVisible(ring && node is not null);
            if (IsQuiet)
            {
                IsFocusQuiet = node is not null; // not reported: the event is what the reader would follow
            }
            else if (IsFocusQuiet)
            {
                IsFocusQuiet = false;
                FocusChanged?.Invoke(node);
            }
            return;
        }
        _focused = node;
        IsFocusQuiet = IsQuiet && node is not null;
        _ringVisible = ring && node is not null;
        if (node is not null && previous is null)
            Holders.Add(new WeakReference<SkUiFocusManager>(this));
        // The platform's text input follows: the field leaving lets it go before the next one takes it.
        if (previous is ISkUiTextInputNode { WantsTextInput: true } left)
            _textInput?.Detach(left.TextInputClient);
        previous?.SetKeyboardFocus(false, false);
        if (ReferenceEquals(_focused, node))
            node?.SetKeyboardFocus(true, _ringVisible);
        // A focus handler moved focus on (an autocomplete handing it to its sheet's field): that change ran in full, events
        // included, and this one is over.
        if (!ReferenceEquals(_focused, node))
            return;
        if (node is ISkUiTextInputNode { WantsTextInput: true } entered && ReferenceEquals(_focused, node))
            _textInput?.Attach(entered.TextInputClient);
        if (!double.IsPositiveInfinity(_keyboardTop))
            RevealFocusedField();
        SkUiSemantics.Invalidate(root);
        FocusChanged?.Invoke(node);
    }

    /// <summary>The node with the keyboard focus on the surface of <paramref name="node"/>, if any.</summary>
    internal static ISkUiAccessibleNode? FocusedAround(ISkUiAccessibleNode node) => SkUiDiagnostics.GetSurfaceRoot(node)?.FocusManagerIfCreated?._focused;

    /// <summary>
    /// Whether a handler of <paramref name="node"/>, told that it is <paramref name="focused"/> or not, turned that round: that change ran in
    /// full, and this one is over. Read from what has the focus now and had it <paramref name="before"/> the handlers ran, as MAUI's
    /// <c>IsFocused</c> is stale inside its own change.
    /// </summary>
    internal static bool WasTurnedRound(ISkUiAccessibleNode node, bool focused, ISkUiAccessibleNode? before) =>
        FocusedAround(node) is var now && !ReferenceEquals(now, before) && ReferenceEquals(now, node) != focused;

    private void SetRingVisible(bool visible)
    {
        if (_ringVisible == visible || _focused is not { } focused)
            return;
        _ringVisible = visible;
        focused.SetKeyboardFocus(true, visible);
    }

    private static bool Perform(ISkUiAccessibleNode node, SkUiSemanticsActions action) => node.PerformSemanticsAction(action);

    private bool Arrow(SkUiKey key)
    {
        if (_focused is { } focused)
        {
            var info = _info;
            info.Reset();
            focused.GetSemantics(info);
            if (info.Range is not null && (info.Actions & (SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement)) != 0)
            {
                // Up / Right raise the value; Left raises it in a right-to-left layout, as native sliders.
                var rightToLeft = focused is SkUiView { IsRightToLeft: true } || focused is Core.SkUiCoreNode { IsRightToLeft: true };
                var increase = key == SkUiKey.Up || (key == SkUiKey.Right) != rightToLeft;
                return focused.PerformSemanticsAction(increase ? SkUiSemanticsActions.Increment : SkUiSemanticsActions.Decrement);
            }
        }
        if (key is SkUiKey.Up or SkUiKey.Down)
            return ScrollFocused(key == SkUiKey.Down, page: false);
        return ScrollFocused(key == SkUiKey.Right, page: false, horizontal: true);
    }

    private bool HomeEnd(bool end)
    {
        if (_focused is { } focused)
        {
            var info = _info;
            info.Reset();
            focused.GetSemantics(info);
            if (info.Range is { } range && info.IsEnabled && (info.Actions & (SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement)) != 0)
                return focused.SetSemanticsValue(end ? range.Maximum : range.Minimum);
        }
        if (FindScroller() is not { } scroller)
            return false;
        if (scroller.Stepper is { } stepper)
            return stepper.StepToEdge(end);
        var x = scroller.Horizontal && !scroller.Vertical ? (end ? scroller.MaxX : 0) : scroller.X;
        var y = scroller.Vertical ? (end ? scroller.MaxY : 0) : scroller.Y;
        if (x == scroller.X && y == scroller.Y)
            return false;
        _ = scroller.ScrollToAsync(x, y, animated: true);
        return true;
    }

    /// <summary>Scrolls the focused node's innermost scroller (else the surface's first one) by a line or a page.</summary>
    private bool ScrollFocused(bool forward, bool page, bool horizontal = false)
    {
        if (FindScroller(horizontal) is not { } scroller)
            return false;
        if (scroller.Stepper is { } stepper)
            return stepper.Step(forward, page);
        var useX = horizontal || (scroller.Horizontal && !scroller.Vertical);
        var extent = scroller.PageLength(vertical: !useX);
        var step = (forward ? 1 : -1) * (page ? extent * 0.875 : LineStep);
        // Wheel deltas are positive towards the start.
        return scroller.Wheel(useX ? -step : 0, useX ? 0 : -step) != new Point(useX ? -step : 0, useX ? 0 : -step);
    }

    private SkUiScrollController? FindScroller(bool horizontal = false)
    {
        bool Fits(SkUiScrollController scroller) => horizontal ? scroller.Horizontal : scroller.Vertical || scroller.Horizontal;
        // A scroll view that passes pointers through (input-transparent, not cascading) passes keys on too, as the wheel.
        for (ISkUiRenderable? current = _focused; current is not null; current = current.RenderParent)
            if (current is ISkUiScrollHost { HitTestsSelf: true } host && Fits(host.Scroller))
                return host.Scroller;
        return _focused is null ? FirstScroller(Scope, horizontal) : null;
    }

    private SkUiScrollController? FirstScroller(ISkUiRenderable node, bool horizontal)
    {
        if (node is ISkUiScrollHost { HitTestsSelf: true } host && (horizontal ? host.Scroller.Horizontal : host.Scroller.MaxY > 0 || host.Scroller.MaxX > 0))
            return host.Scroller;
        var start = _scratch.Count;
        node.GetRenderChildren(_scratch);
        try
        {
            for (var index = start; index < _scratch.Count; index++)
                if (_scratch[index] is ISkUiInputNode { IsHitTestVisible: true } && FirstScroller(_scratch[index], horizontal) is { } found)
                    return found;
        }
        finally
        {
            _scratch.RemoveRange(start, _scratch.Count - start);
        }
        return null;
    }

    private static readonly Comparison<(int TabIndex, int Position, ISkUiAccessibleNode Node)> _byTabIndex =
        static (a, b) => a.TabIndex != b.TabIndex ? a.TabIndex.CompareTo(b.TabIndex) : a.Position.CompareTo(b.Position);

    /// <summary>
    /// An arrow key on the focused <paramref name="radio"/>: Up / Left move the focus to the previous radio button of its group on
    /// this surface, Down / Right to the next (Left / Right swapped right to left), and check it as a tap does. At an end the focus
    /// stays. Returns whether the key was used: not by a group with nothing else to move to, so the page still scrolls.
    /// </summary>
    internal bool MoveInRadioGroup(ISkUiFocusGroupMember radio, in SkUiKeyEvent key, bool rightToLeft)
    {
        if (!ReferenceEquals(_focused, radio) || key.HasCommandModifier || radio.FocusGroup is not { } group)
            return false;
        var step = key.Key switch
        {
            SkUiKey.Up => -1,
            SkUiKey.Down => 1,
            SkUiKey.Left => rightToLeft ? 1 : -1,
            SkUiKey.Right => rightToLeft ? -1 : 1,
            _ => 0
        };
        if (step == 0)
            return false;
        BuildOrder(wholeGroups: true);
        _order.RemoveAll(node => node is not ISkUiFocusGroupMember other || other.FocusGroup != group);
        var count = _order.Count;
        var next = _order.IndexOf(radio) + step;
        var target = next >= 0 && next < count ? _order[next] : null;
        _order.Clear();
        if (count < 2)
            return false;
        // A focus handler may have moved the focus on: then nothing is checked.
        if (target is not null && Focus(target, ring: true) && ReferenceEquals(_focused, target))
            Perform(target, SkUiSemanticsActions.Activate);
        return true;
    }

    /// <summary>
    /// Leaves one tab stop per group (radio buttons, a chip group's chips) in the order: the focused node, so Tab leaves the group from
    /// any of them, else the first chosen one. Without either (none is chosen, or the chosen one takes no focus) all stay: Tab enters at
    /// the first, Shift+Tab at the last.
    /// </summary>
    private void KeepOneStopPerGroup()
    {
        foreach (var node in _order)
            if (node is ISkUiFocusGroupMember { FocusGroup: { } group } member)
                _grouped.Add((member, group));
        if (_grouped.Count < 2)
        {
            _grouped.Clear();
            return;
        }
        var stops = new Dictionary<SkUiFocusGroupKey, ISkUiFocusGroupMember>();
        foreach (var (member, group) in _grouped)
            if (ReferenceEquals(member, _focused) || (member.IsChosen && !stops.ContainsKey(group)))
                stops[group] = member;
        var at = 0;
        _order.RemoveAll(node =>
        {
            if (at == _grouped.Count || !ReferenceEquals(node, _grouped[at].Node))
                return false;
            return stops.TryGetValue(_grouped[at++].Group, out var stop) && !ReferenceEquals(stop, node);
        });
        _grouped.Clear();
    }

    /// <summary>Fills <see cref="_order"/> with the tab stops, or with <paramref name="wholeGroups"/> every focusable node.</summary>
    private void BuildOrder(bool wholeGroups = false)
    {
        _order.Clear();
        Collect(Scope);
        if (!wholeGroups)
            KeepOneStopPerGroup();
        // Stable: equal tab indexes keep tree order (the position breaks ties; List.Sort itself is not stable).
        for (var index = 0; index < _order.Count; index++)
            _sorted.Add((_order[index].TabIndex, index, _order[index]));
        _sorted.Sort(_byTabIndex);
        for (var index = 0; index < _sorted.Count; index++)
            _order[index] = _sorted[index].Node;
        _sorted.Clear();
    }

    private void Collect(ISkUiRenderable node)
    {
        if (IsBlocked(node) || root.IsLeavingPane(node) || node is ISkUiKeyboardScope { TakesTabStops: false })
            return;
        if (node is ISkUiAccessibleNode accessible && accessible.IsKeyboardFocusable)
            _order.Add(accessible);
        var start = _scratch.Count;
        node.GetRenderChildren(_scratch);
        var end = _scratch.Count;
        try
        {
            for (var index = start; index < end; index++)
                Collect(_scratch[index]);
        }
        finally
        {
            _scratch.RemoveRange(start, _scratch.Count - start);
        }
    }

    /// <summary>
    /// Adds the surface's text fields that can be typed in now (visible and enabled, also with accessibility off) to
    /// <paramref name="fields"/>, in tree order: the form the platform's autofill sees (D14).
    /// </summary>
    internal void CollectTextFields(List<ISkUiTextInputClient> fields) => CollectTextFields(Scope, fields);

    private void CollectTextFields(ISkUiRenderable node, List<ISkUiTextInputClient> fields)
    {
        if (IsBlocked(node, textInput: true))
            return;
        if (node is ISkUiTextInputNode { WantsTextInput: true, CanTakeTextFocus: true } field)
            fields.Add(field.TextInputClient);
        var start = _scratch.Count;
        node.GetRenderChildren(_scratch);
        var end = _scratch.Count;
        try
        {
            for (var index = start; index < end; index++)
                CollectTextFields(_scratch[index], fields);
        }
        finally
        {
            _scratch.RemoveRange(start, _scratch.Count - start);
        }
    }

    /// <summary>
    /// Whether <paramref name="node"/> is under this surface's root, with no hidden, disabled or detached ancestor, and inside the
    /// modal pane focus stays in when there is one (<see cref="SkUiView.FocusPane"/>). A modal sheet that is closing takes no focus any
    /// more; the node in it that has it may keep it until the sheet is gone.
    /// </summary>
    private bool IsLive(ISkUiRenderable node, bool textInput = false)
    {
        var modal = root.FocusPane;
        var inScope = modal is null;
        for (ISkUiRenderable? current = node; current is not null; current = current.RenderParent)
        {
            if (IsBlocked(current, textInput))
                return false;
            if (root.IsLeavingPane(current))
            {
                if (!ReferenceEquals(node, _focused))
                    return false;
                inScope = true;
            }
            inScope |= ReferenceEquals(current, modal);
            if (ReferenceEquals(current, root))
                return inScope;
        }
        return false;
    }
}
