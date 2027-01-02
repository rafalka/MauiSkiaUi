using SkiaSharp;

namespace MauiSkiaUi.Core;

// Accessibility of Core nodes: what screen readers read (the semantic properties, the Core counterpart of MAUI's
// SemanticProperties / AutomationProperties), what they can do, and keyboard focus.
public partial class SkUiCoreNode : ISkUiAccessibleNode
{
    private CoreSemantics? _semantics;
    private bool _isTabStop = true;
    private int _tabIndex;
    private bool _isFocused;
    private bool _focusRingVisible;

    /// <summary>Semantic values, created on the first set (most nodes have none).</summary>
    private sealed class CoreSemantics
    {
        public string? Description;
        public string? Hint;
        public SemanticHeadingLevel HeadingLevel;
        public bool? IsInAccessibleTree;
        public bool ExcludedWithChildren;
        public SkUiLiveRegion LiveRegion;
        public bool UpdatesFrequently;
        public SkUiAccessibilityActionSet<SkUiCoreAccessibilityAction>? Actions;
    }

    /// <summary>
    /// What screen readers read for the node (MAUI's <c>SemanticProperties.Description</c>): replaces its own text, makes an
    /// image or a container an element, and a container with it is read as one element (its text descendants are not read).
    /// </summary>
    public string? SemanticDescription { get => _semantics?.Description; set => SetSemanticDescription(value); }

    /// <summary>What screen readers read after the name, e.g. what activating does (MAUI's <c>SemanticProperties.Hint</c>).</summary>
    public string? SemanticHint { get => _semantics?.Hint; set => SetSemanticHint(value); }

    /// <summary>Marks the node as a heading of a level (MAUI's <c>SemanticProperties.HeadingLevel</c>); screen readers jump between headings.</summary>
    public SemanticHeadingLevel SemanticHeadingLevel { get => _semantics?.HeadingLevel ?? SemanticHeadingLevel.None; set => SetSemanticHeadingLevel(value); }

    /// <summary>
    /// Forces the node into (<c>true</c>) or out of (<c>false</c>) the elements screen readers read; its children are read
    /// either way. <c>null</c> (default): decided by its role, text and actions (MAUI's <c>AutomationProperties.IsInAccessibleTree</c>).
    /// </summary>
    public bool? IsInAccessibleTree { get => _semantics?.IsInAccessibleTree; set => SetIsInAccessibleTree(value); }

    /// <summary>Hides the node and its whole subtree from screen readers (MAUI's <c>AutomationProperties.ExcludedWithChildren</c>).</summary>
    public bool ExcludedWithChildren { get => _semantics?.ExcludedWithChildren ?? false; set => SetExcludedWithChildren(value); }

    /// <summary>
    /// Makes the node a live region: a screen reader reads its new text when it changes (<see cref="SkUiAccessibility.LiveRegionProperty"/>,
    /// which says when and how). On a container it applies to the elements inside.
    /// </summary>
    public SkUiLiveRegion LiveRegion { get => _semantics?.LiveRegion ?? SkUiLiveRegion.None; set => SetLiveRegion(value); }

    /// <summary>The node's value changes often (<see cref="SkUiAccessibility.UpdatesFrequentlyProperty"/>).</summary>
    public bool UpdatesFrequently { get => _semantics?.UpdatesFrequently ?? false; set => SetUpdatesFrequently(value); }

    /// <summary>Sets <see cref="LiveRegion"/>.</summary>
    public SkUiCoreNode SetLiveRegion(SkUiLiveRegion value)
    {
        if (!Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Not a defined live region.");
        return SetSemantic(LiveRegion, value, static (semantics, region) => semantics.LiveRegion = region, nameof(LiveRegion));
    }

    /// <summary>Sets <see cref="UpdatesFrequently"/>.</summary>
    public SkUiCoreNode SetUpdatesFrequently(bool value) =>
        SetSemantic(UpdatesFrequently, value, static (semantics, frequent) => semantics.UpdatesFrequently = frequent, nameof(UpdatesFrequently));

    /// <summary>
    /// Named actions a screen reader offers on the node, after those the control offers itself; <c>null</c>: none. The Core twin
    /// of <see cref="SkUiAccessibility.CustomActionsProperty"/>, which says more. Changes of a list that reports them
    /// (an <c>ObservableCollection</c>) and of its actions are followed.
    /// </summary>
    public IList<SkUiCoreAccessibilityAction>? AccessibilityActions { get => _semantics?.Actions?.Actions; set => SetAccessibilityActions(value); }

    /// <summary>Sets <see cref="AccessibilityActions"/>: <c>node.SetAccessibilityActions([new("Archive", Archive)])</c>.</summary>
    public SkUiCoreNode SetAccessibilityActions(IList<SkUiCoreAccessibilityAction>? value)
    {
        if (ReferenceEquals(AccessibilityActions, value))
            return this;
        var semantics = _semantics ??= new CoreSemantics();
        (semantics.Actions ??= new SkUiAccessibilityActionSet<SkUiCoreAccessibilityAction>(this)).SetActions(value);
        OnPropertyChanged(nameof(AccessibilityActions));
        return this;
    }

    /// <summary>Sets <see cref="SemanticDescription"/>.</summary>
    public SkUiCoreNode SetSemanticDescription(string? value) =>
        SetSemantic(_semantics?.Description, value, static (semantics, text) => semantics.Description = text, nameof(SemanticDescription));

    /// <summary>Sets <see cref="SemanticHint"/>.</summary>
    public SkUiCoreNode SetSemanticHint(string? value) =>
        SetSemantic(_semantics?.Hint, value, static (semantics, text) => semantics.Hint = text, nameof(SemanticHint));

    /// <summary>Sets <see cref="SemanticHeadingLevel"/>.</summary>
    public SkUiCoreNode SetSemanticHeadingLevel(SemanticHeadingLevel value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        return SetSemantic(SemanticHeadingLevel, value, static (semantics, level) => semantics.HeadingLevel = level, nameof(SemanticHeadingLevel));
    }

    /// <summary>Sets <see cref="IsInAccessibleTree"/>.</summary>
    public SkUiCoreNode SetIsInAccessibleTree(bool? value) =>
        SetSemantic(IsInAccessibleTree, value, static (semantics, inTree) => semantics.IsInAccessibleTree = inTree, nameof(IsInAccessibleTree));

    /// <summary>Sets <see cref="ExcludedWithChildren"/>.</summary>
    public SkUiCoreNode SetExcludedWithChildren(bool value) =>
        SetSemantic(ExcludedWithChildren, value, static (semantics, excluded) => semantics.ExcludedWithChildren = excluded, nameof(ExcludedWithChildren));

    private SkUiCoreNode SetSemantic<T>(T current, T value, Action<CoreSemantics, T> apply, string propertyName)
    {
        if (EqualityComparer<T>.Default.Equals(current, value))
            return this;
        apply(_semantics ??= new CoreSemantics(), value);
        OnPropertyChanged(propertyName);
        SkUiSemantics.Invalidate(this);
        return this;
    }

    /// <summary>Whether keyboard navigation (Tab) stops at the node when it takes focus (interactive nodes do). Default <c>true</c>.</summary>
    public bool IsTabStop { get => _isTabStop; set => SetIsTabStop(value); }

    /// <summary>Tab order within the surface: lower values first, equal values in tree order. Default 0.</summary>
    public int TabIndex { get => _tabIndex; set => SetTabIndex(value); }

    /// <summary>Whether the node has keyboard focus (<see cref="Focus"/>, Tab).</summary>
    public bool IsFocused => _isFocused;

    /// <summary>Raised when the node gains keyboard focus.</summary>
    public event EventHandler? Focused;

    /// <summary>Raised when the node loses keyboard focus.</summary>
    public event EventHandler? Unfocused;

    /// <summary>Sets <see cref="IsTabStop"/>.</summary>
    public SkUiCoreNode SetIsTabStop(bool value)
    {
        if (SetProperty(ref _isTabStop, value, nameof(IsTabStop)) && !value)
            SkUiFocusManager.ValidateAll();
        return this;
    }

    /// <summary>Sets <see cref="TabIndex"/>.</summary>
    public SkUiCoreNode SetTabIndex(int value)
    {
        SetProperty(ref _tabIndex, value, nameof(TabIndex));
        return this;
    }

    /// <summary>
    /// Gives the node keyboard focus (its surface takes the platform's focus first); returns whether it has it. Nodes that
    /// react to taps (buttons, toggles, sliders, nodes with a <see cref="Tapped"/> handler) take focus while visible and a tab stop.
    /// </summary>
    public bool Focus() => SkUiSemantics.RootOf(this)?.FocusManager.Focus(this) == true;

    /// <summary>Removes keyboard focus from the node (its surface gives the platform's focus up).</summary>
    public void Unfocus()
    {
        if (_isFocused)
            SkUiSemantics.RootOf(this)?.FocusManager.Unfocus(this);
    }

    /// <summary>
    /// Moves the screen reader's focus (TalkBack, VoiceOver, Narrator) to this node (MAUI's <c>SetSemanticFocus</c>); nothing
    /// happens when no screen reader is on or the node is not an element of its surface.
    /// </summary>
    public void SetSemanticFocus() => SkUiSemantics.SetSemanticFocus(this);

    /// <summary>
    /// Fills what this node reports to assistive technologies: its role, text, value, state and actions. The base sets the
    /// tap and long-press actions when the node has handlers for them; controls add theirs (call the base first). The
    /// semantic properties (<see cref="SemanticDescription"/>, …) apply on top. Call <see cref="InvalidateSemantics"/> when
    /// something it reads changes without a redraw.
    /// </summary>
    protected virtual void OnPopulateSemantics(SkUiSemanticsInfo info) { }

    /// <summary>
    /// Performs an assistive-technology or keyboard action (double tap in TalkBack / VoiceOver, Narrator's invoke, Space /
    /// Enter on the focused node). The base runs the tap (<see cref="Tapped"/> and a control's own action) for
    /// <see cref="SkUiSemanticsActions.Activate"/> and the long press for <see cref="SkUiSemanticsActions.LongPress"/>.
    /// </summary>
    protected virtual bool OnSemanticsAction(SkUiSemanticsActions action)
    {
        var center = new Point(Frame.Width / 2, Frame.Height / 2);
        switch (action)
        {
            case SkUiSemanticsActions.Activate when HasTapAction:
                RunTap(new SkUiTappedEventArgs(center));
                return true;
            case SkUiSemanticsActions.LongPress when _gestures?.WantsLongPress == true:
                _gestures.RaiseLongPressed(new SkUiLongPressedEventArgs(center));
                return true;
        }
        return false;
    }

    /// <summary>Sets the value of a range element (TalkBack's and Narrator's set-value); returns whether it was done.</summary>
    protected virtual bool OnSemanticsSetValue(double value) => false;

    /// <summary>
    /// A screen reader's user chose a named action (<see cref="SkUiSemanticsInfo.AddCustomAction"/>): <paramref name="index"/> is its
    /// index among those the last <see cref="OnPopulateSemantics"/> offered. Check that it can still run, and call
    /// <see cref="InvalidateSemantics"/> whenever the actions offered change without a redraw. Returns whether it was done. Not
    /// called for the app's own actions (<see cref="AccessibilityActions"/>).
    /// </summary>
    protected virtual bool OnSemanticsCustomAction(int index) => false;

    /// <summary>Performs an action on a part the control reported (<see cref="SkUiSemanticsInfo.AddPart"/>): a clear button.</summary>
    internal virtual bool OnSemanticsPartAction(int part, SkUiSemanticsActions action) => false;

    /// <summary>Sets the value of an adjustable part the control reported (<see cref="SkUiSemanticsPart.Range"/>): a range slider's thumb.</summary>
    internal virtual bool OnSemanticsPartSetValue(int part, double value) => false;

    /// <summary>Rebuilds the surface's semantics tree, for changes of what <see cref="OnPopulateSemantics"/> reads that do not redraw.</summary>
    protected void InvalidateSemantics() => SkUiSemantics.Invalidate(this);

    /// <summary>
    /// A key of a hardware keyboard went down while the node or one inside it has keyboard focus: innermost first, until a handler sets
    /// <see cref="SkUiKeyEventArgs.Handled"/>. It comes before what the control itself does with the key, and before Tab moves the focus,
    /// Space and Enter activate and arrows scroll. Without a focused element the surface's root gets the keys, where the platform sends them.
    /// Typing into a text field raises nothing (use its text events), and a page behind an open modal sheet gets no keys.
    /// </summary>
    public event EventHandler<SkUiKeyEventArgs>? KeyDown { add => GestureSet.KeyDown += value; remove => GestureSet.KeyDown -= value; }

    /// <summary>
    /// Raises <see cref="KeyDown"/>. A control of your own overrides it to handle keys: call the base first, so an app's handler can take
    /// the key, and set <see cref="SkUiKeyEventArgs.Handled"/> for those it used. See <see cref="TakesKeyboardFocus"/>.
    /// </summary>
    protected virtual void OnKeyDown(SkUiKeyEventArgs args) => _gestures?.KeyDown?.Invoke(this, args);

    void ISkUiAccessibleNode.RaiseKeyDown(SkUiKeyEventArgs args) => OnKeyDown(args);

    /// <summary>
    /// Whether the node takes keyboard focus (Tab, <c>Focus()</c>) while it is visible, enabled and a tab stop; the base: when it reacts to
    /// taps. A control of your own with keys returns <c>true</c>. When the answer changes, call <see cref="RevalidateFocus"/>.
    /// </summary>
    protected internal virtual bool TakesKeyboardFocus => HasTapAction;

    /// <summary>Corner radii of the focus ring (default: the press effect's).</summary>
    internal virtual CornerRadius FocusRingCornerRadii => PressEffectCornerRadii;

    /// <summary>Whether a focus ring is drawn around a focused part instead of the whole (a label's focused link); see <see cref="DrawPartFocusRing"/>.</summary>
    private protected virtual bool DrawsPartFocusRing => false;

    /// <summary>Draws the focus ring around the focused part (overlay layer), while <see cref="DrawsPartFocusRing"/>.</summary>
    private protected virtual void DrawPartFocusRing(SKCanvas canvas) { }

    /// <summary>Whether the look's focus ring is drawn while the node has keyboard focus from the keyboard (a text field shows its own highlight instead).</summary>
    protected internal virtual bool ShowsFocusRing => true;

    void ISkUiAccessibleNode.GetSemantics(SkUiSemanticsInfo info)
    {
        info.IsEnabled = IsInteractionEnabled;
        if (HasTapAction)
            info.Actions |= SkUiSemanticsActions.Activate;
        if (_gestures?.WantsLongPress == true)
            info.Actions |= SkUiSemanticsActions.LongPress;
        OnPopulateSemantics(info);
        if (_semantics is { } semantics)
        {
            info.Description = semantics.Description;
            info.Hint = semantics.Hint ?? info.Hint;
            info.HeadingLevel = semantics.HeadingLevel;
            info.IsInAccessibleTree = semantics.IsInAccessibleTree;
            info.ExcludedWithChildren = semantics.ExcludedWithChildren;
            info.LiveRegion = semantics.LiveRegion;
            info.UpdatesFrequently = semantics.UpdatesFrequently;
        }
        info.AutomationId = AutomationId;
        if (_badge is not null && DrawsBadge)
            info.Badge = _badge.State.SemanticText;
        _semantics?.Actions?.Populate(info);
    }

    bool ISkUiAccessibleNode.PerformSemanticsAction(SkUiSemanticsActions action) => IsInteractionEnabled && OnSemanticsAction(action);

    bool ISkUiAccessibleNode.SetSemanticsValue(double value) => IsInteractionEnabled && OnSemanticsSetValue(value);

    bool ISkUiAccessibleNode.PerformSemanticsPartAction(int part, SkUiSemanticsActions action) => IsInteractionEnabled && OnSemanticsPartAction(part, action);

    bool ISkUiAccessibleNode.SetSemanticsPartValue(int part, double value) => IsInteractionEnabled && OnSemanticsPartSetValue(part, value);

    bool ISkUiAccessibleNode.PerformSemanticsCustomAction(int index) => IsInteractionEnabled
        && (_semantics?.Actions is { } actions && actions.Contains(index) ? actions.Perform(index) : OnSemanticsCustomAction(index));

    bool ISkUiAccessibleNode.IsKeyboardFocusable => _isVisible && _isTabStop && IsInteractionEnabled && TakesKeyboardFocus;

    /// <summary>
    /// Call it when <see cref="TakesKeyboardFocus"/> may have changed: a focused node that no longer takes keyboard focus loses it, as a
    /// disabled native control does.
    /// </summary>
    protected void RevalidateFocus()
    {
        if (_isFocused)
            SkUiFocusManager.ValidateAll();
    }

    void ISkUiAccessibleNode.SetKeyboardFocus(bool focused, bool ringVisible)
    {
        if (_isFocused != focused)
        {
            var before = SkUiFocusManager.FocusedAround(this);
            _isFocused = focused;
            OnPropertyChanged(nameof(IsFocused));
            (focused ? Focused : Unfocused)?.Invoke(this, EventArgs.Empty);
            if (SkUiFocusManager.WasTurnedRound(this, focused, before))
                return;
        }
        OnKeyboardFocusChanged(focused, focused && ringVisible);
        SetFocusRingVisible(focused && ringVisible && ShowsFocusRing);
    }

    /// <summary>The node's keyboard focus, or whether it came from the keyboard (<paramref name="ringVisible"/>), changed; called before the ring is drawn or hidden.</summary>
    protected virtual void OnKeyboardFocusChanged(bool focused, bool ringVisible) { }

    /// <summary>Draws or hides the look's focus ring over the node.</summary>
    internal void SetFocusRingVisible(bool visible)
    {
        if (_focusRingVisible == visible)
            return;
        _focusRingVisible = visible;
        InvalidatePaint();
    }

    /// <summary>Whether the focus ring is drawn (focused from the keyboard).</summary>
    internal bool IsFocusRingVisible => _focusRingVisible;

    /// <summary>Draws the look's focus ring over the node (overlay layer).</summary>
    private void DrawFocusRing(SKCanvas canvas) =>
        SkUiLook.Current.DrawFocusRing(canvas, SkUiFocusRingPaint.For(new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height), FocusRingCornerRadii));
}
