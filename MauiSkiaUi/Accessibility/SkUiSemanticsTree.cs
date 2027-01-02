using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// A drawn node as assistive technologies see it (<see cref="SkUiView"/> or a Core node): what it reports, how it is
/// focused and what it does when activated.
/// </summary>
internal interface ISkUiAccessibleNode : ISkUiRenderable
{
    /// <summary>Fills <paramref name="info"/> (already reset): role, text, state and actions, then description, hint and heading.</summary>
    void GetSemantics(SkUiSemanticsInfo info);

    /// <summary>Performs one action (<see cref="SkUiSemanticsActions"/> flag); returns whether it was done.</summary>
    bool PerformSemanticsAction(SkUiSemanticsActions action);

    /// <summary>Performs one action on a drawn part (<see cref="SkUiSemanticsPart.Index"/>); returns whether it was done.</summary>
    bool PerformSemanticsPartAction(int part, SkUiSemanticsActions action);

    /// <summary>Sets a range value (a slider moved by TalkBack or Narrator); returns whether it was done.</summary>
    bool SetSemanticsValue(double value);

    /// <summary>Sets the range value of an adjustable drawn part (<see cref="SkUiSemanticsPart.Range"/>); returns whether it was done.</summary>
    bool SetSemanticsPartValue(int part, double value) => false;

    /// <summary>Performs the named action at <paramref name="index"/> of <see cref="SkUiSemanticsInfo.CustomActions"/>; returns whether it was done.</summary>
    bool PerformSemanticsCustomAction(int index) => false;

    /// <summary>Whether the node takes keyboard focus now (visible, enabled, a tab stop, interactive).</summary>
    bool IsKeyboardFocusable { get; }

    /// <summary>Tab order key: lower first, ties in tree order (MAUI's <c>TabIndex</c>).</summary>
    int TabIndex { get; }

    /// <summary>Whether the node has keyboard focus.</summary>
    bool IsFocused { get; }

    /// <summary>Applies a focus change from the surface's focus manager: the focused state and whether the ring shows.</summary>
    void SetKeyboardFocus(bool focused, bool ringVisible);

    /// <summary>A key went down while the node or one inside it had keyboard focus: the app's handlers.</summary>
    void RaiseKeyDown(SkUiKeyEventArgs args);
}

/// <summary>
/// An element that reads as expanded or collapsed (<see cref="SkUiSemanticsInfo.IsExpanded"/>) and whose activation does something else
/// (an autocomplete's edits its text). Others open and close as they are activated (a combo box).
/// </summary>
internal interface ISkUiExpandable
{
    /// <summary>A screen reader's expand or collapse; returns whether it was done (not when it is so already).</summary>
    bool SetExpanded(bool expanded);
}

/// <summary>One element of a surface's semantics tree; positions are in surface (root) DIPs.</summary>
internal sealed class SkUiSemanticsNode
{
    /// <summary>Id of the synthetic node for the surface itself.</summary>
    public const int RootId = 0;

    public int Id;
    /// <summary>The drawn node it describes; <c>null</c> for the root.</summary>
    public ISkUiAccessibleNode? Source;
    public SkUiSemanticsNode? Parent;
    public readonly List<SkUiSemanticsNode> Children = [];
    /// <summary>The children in the order they are drawn, where <see cref="Children"/> are read in another one; <c>null</c>: the same.</summary>
    public List<SkUiSemanticsNode>? DrawnChildren;
    /// <summary>The visible part of the element (clipped by ancestors and scroll viewports), surface DIPs.</summary>
    public Rect Bounds;
    /// <summary>The visible boxes of an element over several lines (<see cref="SkUiSemanticsPart.Lines"/>), surface DIPs: only they are hit; <c>null</c>: all of <see cref="Bounds"/>.</summary>
    public List<Rect>? Lines;
    public SkUiSemanticsRole Role;
    /// <summary>What is read as the name: the description, else the element's own text and merged child text.</summary>
    public string? Label;
    public string? Hint;
    public string? Value;
    public SkUiCheckState? CheckState;
    public SkUiSemanticsRange? Range;
    public bool IsEnabled = true;
    public SkUiSemanticsActions Actions;
    /// <summary>Which of <see cref="Actions"/> go round to the other end (a looping carousel's step past its last item).</summary>
    public SkUiSemanticsActions WrappingActions;
    /// <summary>In a looping carousel, next to its last (or first) item, but from the other end (<see cref="IsListed"/>).</summary>
    public bool IsPastWrap;
    public bool IsHorizontal;
    /// <summary>Whether the element is expanded (a combo box: its list is open); <c>null</c> when it does not expand.</summary>
    public bool? IsExpanded;
    /// <summary>
    /// <see cref="IsExpanded"/> in words, for platforms and readers that have no such state of their own; <c>null</c> for what does not expand,
    /// and for combo boxes and text fields, whose list is not read as a state.
    /// </summary>
    public string? ExpansionText;
    /// <summary>A radio button's place in its group; <c>null</c>: not in one, or it cannot be told.</summary>
    public SkUiSemanticsPosition? Position;
    /// <summary>
    /// The element is the one around a radio group, and how many radio buttons the group has; 0: not one. Only Android has them
    /// (<see cref="SkUiSemanticsTree.Build"/>): a reader does not stop there, and hit-testing passes through it.
    /// </summary>
    public int GroupCount;
    /// <summary>The element's named actions (<see cref="SkUiSemanticsInfo.CustomActions"/>), or <c>null</c>.</summary>
    public string[]? CustomActions;
    /// <summary>
    /// The node inside that the last of <see cref="CustomActions"/> belong to, an item's root,
    /// absorbed by its container (<see cref="SkUiSemanticsInfo.AutomationIdRoot"/>); <c>null</c>: all are the source's.
    /// </summary>
    public ISkUiAccessibleNode? RootActionsSource;
    /// <summary>A part drawn inside <see cref="Source"/> (<see cref="SkUiSemanticsPart.Index"/>, a clear button); -1 for the source itself.</summary>
    public int PartIndex = -1;
    /// <summary>An editable text field's selection and flags; <c>null</c> for other elements.</summary>
    public SkUiSemanticsTextField? TextField;
    /// <summary>The element is a pane (an open sheet's panel); <c>null</c>: not one.</summary>
    public SkUiSemanticsPane? Pane;
    public SemanticHeadingLevel HeadingLevel;
    public string? AutomationId;
    public bool IsFocusable;
    public bool IsFocused;
    /// <summary>A hosted native view: not read through this tree (the platform reads the native view).</summary>
    public bool IsNative;
    /// <summary>
    /// Only an <see cref="AutomationId"/> for UI-test drivers (<see cref="SkUiAccessibility.ExposeAutomationIds"/>): a node
    /// that is absorbed by an ancestor element or hidden from screen readers. No label, no actions, not focusable; hit-testing
    /// passes through it.
    /// </summary>
    public bool IsIdOnly;
    /// <summary>The name is a description, read instead of the texts inside: they are not elements.</summary>
    public bool IsDescribed;
    /// <summary>How changes of the element are read (its own live region or the nearest ancestor's).</summary>
    public SkUiLiveRegion LiveRegion;
    /// <summary>The element's value changes often (<see cref="SkUiAccessibility.UpdatesFrequentlyProperty"/>).</summary>
    public bool UpdatesFrequently;
    /// <summary><see cref="Bounds"/> and every descendant's (set for hit-testing: subtrees away from the point are skipped).</summary>
    internal Rect Extent;

    /// <summary>Actions that do something now (none while disabled).</summary>
    public SkUiSemanticsActions EnabledActions => IsEnabled ? Actions : SkUiSemanticsActions.None;

    /// <summary>Named actions that do something now (none while disabled).</summary>
    public string[]? EnabledCustomActions => IsEnabled ? CustomActions : null;

    /// <summary>
    /// What Android's scroll forward / backward does on this element: a page of a scroller, a step of a range (as Android's
    /// ScrollView and SeekBar; a slider has it also at its end, where it is refused), <see cref="SkUiSemanticsActions.None"/> on
    /// any other element, which must not offer it. Steps without a range (a segmented control, a tab strip, a calendar) are not scrolling: a reader that reads past the last
    /// visible part scrolls the nearest element around it that offers to, so such a group would keep it from the page's scroller. Nor is
    /// going round (<see cref="WrappingActions"/>): it would never leave a looping carousel.
    /// </summary>
    public SkUiSemanticsActions ScrollAction(bool forward) => EnabledActions & ~WrappingActions & (Range is not null
        ? forward ? SkUiSemanticsActions.Increment : SkUiSemanticsActions.Decrement
        : forward ? SkUiSemanticsActions.ScrollForward : SkUiSemanticsActions.ScrollBackward);

    /// <summary>
    /// Whether TalkBack is told of the element as a child of its scroller while it is on <paramref name="focused"/>. Not of what is
    /// <see cref="IsPastWrap"/>, which it would read on to and so go round, unless it is there or inside already (touched), to go on from it.
    /// </summary>
    public bool IsListed(SkUiSemanticsNode? focused) => !IsPastWrap || focused?.PastWrap?.Id == Id;

    /// <summary>The element, or the one around it, that is <see cref="IsPastWrap"/>; <c>null</c>: none is.</summary>
    public SkUiSemanticsNode? PastWrap
    {
        get
        {
            for (var node = this; node is not null; node = node.Parent)
                if (node.IsPastWrap)
                    return node;
            return null;
        }
    }

    /// <summary>
    /// Whether a screen reader stops at the element itself: it has something to read, or named actions to offer. Not a scroller or
    /// a pane, whose elements are the stops (a pane's title is read as it appears), unless its description stands for them; not an
    /// id-only element or a hosted native view.
    /// Android has to be told: TalkBack takes what cannot be clicked or focused as part of the focusable surface around it.
    /// </summary>
    public bool IsReadingStop => !IsIdOnly && !IsNative
        && (EnabledCustomActions is not null
            || (((Role != SkUiSemanticsRole.ScrollView && Pane is null) || IsDescribed) && (SpokenText is not null || CheckState is not null)));

    /// <summary>Whether the element is at <paramref name="point"/>: in its <see cref="Lines"/>, else in its <see cref="Bounds"/>.</summary>
    public bool Contains(Point point) => Bounds.Contains(point) && (Lines is null || Lines.Exists(line => line.Contains(point)));

    /// <summary>Whether everything but the children equals <paramref name="other"/>'s.</summary>
    public bool ContentEquals(SkUiSemanticsNode other) =>
        Id == other.Id && ReferenceEquals(Source, other.Source) && Bounds == other.Bounds && Role == other.Role && Label == other.Label
        && Hint == other.Hint && Value == other.Value && CheckState == other.CheckState && Range == other.Range && IsEnabled == other.IsEnabled
        && Actions == other.Actions && WrappingActions == other.WrappingActions && IsPastWrap == other.IsPastWrap && IsHorizontal == other.IsHorizontal && IsExpanded == other.IsExpanded && ExpansionText == other.ExpansionText
        && Position == other.Position && GroupCount == other.GroupCount && TextField == other.TextField
        && Pane == other.Pane && HeadingLevel == other.HeadingLevel
        && AutomationId == other.AutomationId && IsFocusable == other.IsFocusable && IsFocused == other.IsFocused && IsNative == other.IsNative
        && IsIdOnly == other.IsIdOnly && IsDescribed == other.IsDescribed && PartIndex == other.PartIndex && LiveRegion == other.LiveRegion && UpdatesFrequently == other.UpdatesFrequently
        && (ReferenceEquals(Lines, other.Lines) || (Lines is not null && other.Lines is not null && Lines.SequenceEqual(other.Lines)))
        && (ReferenceEquals(CustomActions, other.CustomActions)
            || (CustomActions is not null && other.CustomActions is not null && CustomActions.AsSpan().SequenceEqual(other.CustomActions)));

    /// <summary>The value read for a range element without an explicit one: a percentage (as native sliders).</summary>
    public string? DisplayValue => Value ?? (Range is { } range ? range.Fraction.ToString("P0", System.Globalization.CultureInfo.CurrentCulture) : null);

    /// <summary><see cref="DisplayValue"/> and <see cref="ExpansionText"/>, for a reader that is told of no expanded state.</summary>
    public string? ValueWithExpansion => (DisplayValue, ExpansionText) switch
    {
        ({ Length: > 0 } value, { } expansion) => $"{value}, {expansion}",
        (var value, null) => value,
        (_, var expansion) => expansion
    };

    /// <summary><see cref="Position"/> in words, for platforms and readers that have no places of their own; <c>null</c>: no place.</summary>
    public string? PlaceText => Position is { } position
        ? string.Format(System.Globalization.CultureInfo.CurrentCulture, SkUiStrings.Current.ItemPositionFormat, position.Place, position.Count)
        : null;

    /// <summary>What a live region reads: the name and the value, or <c>null</c> when both are empty.</summary>
    public string? SpokenText => (Label, ValueWithExpansion) switch
    {
        ({ Length: > 0 } label, { Length: > 0 } value) => $"{label}, {value}",
        ({ Length: > 0 } label, _) => label,
        (_, { Length: > 0 } value) => value,
        _ => null
    };

    public override string ToString() => $"#{Id} {Role} \"{Label}\" {Bounds}";
}

/// <summary>
/// The semantics tree of one surface, built from the drawn tree (both layers): which drawn nodes are elements, what they
/// read and do, and where they are. Rules, after native platforms:
/// <list type="bullet">
/// <item>Controls are elements; text is an element when it has text; images and plain containers only with a description,
/// a heading level or an action (<c>AutomationProperties.IsInAccessibleTree</c> forces either way;
/// <c>ExcludedWithChildren</c> drops the subtree).</item>
/// <item>An actionable element (a tappable card, a button) reads the text of its non-actionable descendants as its name,
/// and they are not elements of their own (like Android's merged clickable groups); actionable descendants stay separate
/// elements. A description replaces the text, and then descendant text is not read at all. A node that stands for its
/// subtree (a loading shimmer: one "Loading" element instead of its skeleton) hides its descendants.</item>
/// <item>Order is the drawn tree's (children in paint order). Bounds are the visible part: elements scrolled or clipped
/// out of view are left out (scroll actions bring them in).</item>
/// <item>Automation ids: an element absorbing a collection item's root takes the root's id
/// and offers its named actions (<see cref="SkUiSemanticsInfo.AutomationIdRoot"/>). With <see cref="SkUiAccessibility.ExposeAutomationIds"/>, other absorbed
/// or hidden nodes with an id become id-only elements (<see cref="SkUiSemanticsNode.IsIdOnly"/>), so UI tests find them.</item>
/// </list>
/// </summary>
internal sealed partial class SkUiSemanticsTree
{
    private static int _nextId;
    private readonly Dictionary<int, SkUiSemanticsNode> _byId = [];

    private SkUiSemanticsTree(SkUiSemanticsNode root) => Root = root;

    /// <summary>A tree with no elements (a surface whose bridge went away).</summary>
    public static SkUiSemanticsTree Empty { get; } = CreateEmpty();

    private static SkUiSemanticsTree CreateEmpty()
    {
        var root = new SkUiSemanticsNode { Id = SkUiSemanticsNode.RootId, Label = string.Empty };
        var tree = new SkUiSemanticsTree(root);
        tree._byId[root.Id] = root;
        return tree;
    }

    /// <summary>The surface (synthetic, <see cref="SkUiSemanticsNode.RootId"/>); its children are the top-level elements.</summary>
    public SkUiSemanticsNode Root { get; }

    /// <summary>Every element, by id (the root included).</summary>
    public IReadOnlyDictionary<int, SkUiSemanticsNode> Nodes => _byId;

    /// <summary>The elements with a live region, in reading order.</summary>
    public IReadOnlyList<SkUiSemanticsNode> LiveNodes => (IReadOnlyList<SkUiSemanticsNode>?)_live ?? [];

    private List<SkUiSemanticsNode>? _live;

    /// <summary>The panes (<see cref="SkUiSemanticsNode.Pane"/>), in reading order: the last is the topmost.</summary>
    public IReadOnlyList<SkUiSemanticsNode> Panes => (IReadOnlyList<SkUiSemanticsNode>?)_panes ?? [];

    private List<SkUiSemanticsNode>? _panes;

    /// <summary>Whether a modal pane shows: the rest of the surface left the tree (iOS: the surface is an accessibility-modal view).</summary>
    public bool HasModalPane => _panes is { } panes && panes.Exists(static pane => pane.Pane is { IsModal: true });

    /// <summary>The element with <paramref name="id"/>, or <c>null</c>.</summary>
    public SkUiSemanticsNode? Find(int id) => _byId.GetValueOrDefault(id);

    /// <summary>The element of <paramref name="source"/>, or <c>null</c> when it is not one (merged, hidden, not drawn).</summary>
    public SkUiSemanticsNode? Find(ISkUiAccessibleNode source) =>
        source.RenderState.SemanticsId is var id and > 0 && Find(id) is { IsIdOnly: false } node && ReferenceEquals(node.Source, source) ? node : null;

    /// <summary>
    /// The element that has keyboard focus while <paramref name="node"/> has it with its <paramref name="part"/> focused
    /// (<see cref="SkUiFocusManager.FocusedPart"/>): the part's element (a link), else the node's; a link that is no element of its own
    /// (a label read as part of a tappable card) is reported as the element it is read in. <c>null</c>: none.
    /// </summary>
    public SkUiSemanticsNode? FindFocused(ISkUiAccessibleNode node, int part)
    {
        if (part == 0)
            return Find(node);
        if (Find(part) is { IsIdOnly: false } element && ReferenceEquals(element.Source, node))
            return element;
        for (ISkUiRenderable? current = node; current is not null; current = current.RenderParent)
            if (current is ISkUiAccessibleNode accessible && Find(accessible) is { } around)
                return around;
        return null;
    }

    /// <summary>
    /// The front-most, innermost element at <paramref name="point"/> (surface DIPs), or <c>null</c> (the surface). Id-only
    /// elements are not hit: what is behind them is.
    /// </summary>
    public SkUiSemanticsNode? HitTest(Point point)
    {
        // The tree does not change once built: extents are computed on the first hit-test (hover asks many times).
        if (!_hasExtents)
        {
            ComputeExtent(Root);
            _hasExtents = true;
        }
        return HitTest(Root, point);
    }

    private bool _hasExtents;

    private static Rect ComputeExtent(SkUiSemanticsNode node)
    {
        var extent = node.Bounds;
        foreach (var child in node.Children)
            if (ComputeExtent(child) is { IsEmpty: false } inner)
                extent = extent.IsEmpty ? inner : extent.Union(inner);
        return node.Extent = extent;
    }

    private static SkUiSemanticsNode? HitTest(SkUiSemanticsNode node, Point point)
    {
        var children = node.DrawnChildren ?? node.Children; // what is drawn last is in front
        for (var index = children.Count - 1; index >= 0; index--)
        {
            var child = children[index];
            if (!child.Extent.Contains(point))
                continue;
            // A child that does not clip may hold elements outside its own bounds.
            if (HitTest(child, point) is { } inner)
                return inner;
            if (child.Contains(point) && child is { IsIdOnly: false, GroupCount: 0 })
                return child;
        }
        return null;
    }

    /// <summary>Every element in reading order (depth first), the root excluded.</summary>
    public IEnumerable<SkUiSemanticsNode> Flatten()
    {
        var stack = new Stack<SkUiSemanticsNode>();
        for (var index = Root.Children.Count - 1; index >= 0; index--)
            stack.Push(Root.Children[index]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            for (var index = node.Children.Count - 1; index >= 0; index--)
                stack.Push(node.Children[index]);
        }
    }

    /// <summary>
    /// Compares with an older tree of the same surface: whether elements were added, removed or reordered, and the ids
    /// whose content changed (in both trees).
    /// </summary>
    public (bool StructureChanged, List<int> Changed) Diff(SkUiSemanticsTree? previous)
    {
        var changed = new List<int>();
        if (previous is null)
            return (true, changed);
        var structure = previous._byId.Count != _byId.Count;
        foreach (var (id, node) in _byId)
        {
            if (!previous._byId.TryGetValue(id, out var old))
            {
                structure = true;
                continue;
            }
            if (!structure && !SameChildren(node, old))
                structure = true;
            if (!node.ContentEquals(old))
                changed.Add(id);
        }
        return (structure, changed);
    }

    private static bool SameChildren(SkUiSemanticsNode node, SkUiSemanticsNode old)
    {
        if (node.Children.Count != old.Children.Count || node.Parent?.Id != old.Parent?.Id)
            return false;
        for (var index = 0; index < node.Children.Count; index++)
            if (node.Children[index].Id != old.Children[index].Id)
                return false;
        return true;
    }

    /// <summary>
    /// Builds the tree of the surface rooted at <paramref name="root"/> (UI thread). <paramref name="exposeAutomationIds"/>:
    /// whether absorbed and hidden nodes with an id become id-only elements; <c>null</c>: <see cref="SkUiAccessibility.ExposeAutomationIds"/>.
    /// <paramref name="addRadioGroups"/>: whether each radio group gets an element around it (<see cref="SkUiSemanticsNode.GroupCount"/>);
    /// <c>null</c>: on Android, where a reader reads an item's place only in a collection (<see cref="SkUiSemanticsOwner.AddsRadioGroups"/>).
    /// </summary>
    public static SkUiSemanticsTree Build(SkUiView root, SkUiFocusManager? focus = null, bool? exposeAutomationIds = null, bool? addRadioGroups = null)
    {
        var props = GetProps(root);
        var rootNode = new SkUiSemanticsNode
        {
            Id = SkUiSemanticsNode.RootId,
            Bounds = new Rect(0, 0, props.Width, props.Height),
            Label = string.Empty
        };
        var tree = new SkUiSemanticsTree(rootNode);
        tree._byId[rootNode.Id] = rootNode;
        // The surface shows the root's local space: its own frame offset is outside the surface.
        props.X = props.Y = 0;
        var builder = new Builder(tree, focus, root, exposeAutomationIds ?? SkUiAccessibility.ExposeAutomationIds);
        builder.Visit(root, props, SKMatrix.Identity, new SKRect(0, 0, props.Width, props.Height), rootNode, absorber: null, enabled: true,
            live: SkUiLiveRegion.None);
        if (builder.Radios is { } radios)
            tree.PlaceRadioButtons(radios, root.ModalPane ?? root, addRadioGroups ?? OperatingSystem.IsAndroid());
        return tree;
    }

    private static SkUiRenderProps GetProps(ISkUiRenderable node)
    {
        var props = SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        return props;
    }

    /// <summary>Gives <paramref name="node"/> its stable id (kept while the node lives, also across surfaces).</summary>
    internal static int IdOf(ISkUiRenderable node)
    {
        var state = node.RenderState;
        if (state.SemanticsId == 0)
            state.SemanticsId = NewId();
        return state.SemanticsId;
    }

    /// <summary>A new element id, for a drawn part (<see cref="SkUiSemanticsPart"/>) that keeps it while its control lives.</summary>
    internal static int NewId() => Interlocked.Increment(ref _nextId);

    private sealed class Builder(SkUiSemanticsTree tree, SkUiFocusManager? focus, SkUiView root, bool exposeAutomationIds)
    {
        private readonly SkUiSemanticsInfo _info = new();
        private readonly List<ISkUiRenderable> _children = [];

        /// <summary>The tree's radio buttons that are in a group, in reading order; <c>null</c>: none.</summary>
        public List<(SkUiSemanticsNode Node, SkUiFocusGroupKey Group)>? Radios { get; private set; }

        // The topmost modal pane (an open modal sheet) and its ancestors up to the root: only the pane's own subtree is visited, so the
        // rest of the surface leaves the tree (screen readers read and announce nothing behind the pane). Null without one.
        private readonly ISkUiRenderable? _modal = root.ModalPane;
        private readonly HashSet<ISkUiRenderable>? _modalPath = ModalPath(root);

        private static HashSet<ISkUiRenderable>? ModalPath(SkUiView root)
        {
            if (root.ModalPane is not { } modal)
                return null;
            var path = new HashSet<ISkUiRenderable>(ReferenceEqualityComparer.Instance);
            for (var current = modal.RenderParent; current is not null; current = current.RenderParent)
                path.Add(current);
            // What a control in the pane shows over the surface (an autocomplete's list) is drawn beside the pane, and read with it.
            if (root.OverlayIfAny is { } overlay)
                foreach (var view in overlay.Shown)
                    if (BelongsTo(view, modal))
                        for (var current = ((ISkUiRenderable)view).RenderParent; current is not null; current = current.RenderParent)
                            path.Add(current);
            return path;
        }

        /// <summary>Whether <paramref name="node"/> is what a control in <paramref name="pane"/> shows over the surface.</summary>
        private static bool BelongsTo(ISkUiRenderable node, ISkUiRenderable pane) =>
            node is ISkUiControlOverlay { Control: var control } && SkUiSurfaceOverlay.IsInside(control, pane);

        /// <summary>
        /// An element that reads its descendants' text as its name: <see cref="Merged"/> collects the text, or (with a
        /// description) nothing is collected and the text is dropped.
        /// </summary>
        internal sealed class Absorber(SkUiSemanticsNode element, bool collects)
        {
            public SkUiSemanticsNode Element { get; } = element;
            public bool Collects { get; } = collects;
            public List<string>? Merged;
            /// <summary>The descendant whose id the element takes when it absorbs it (<see cref="SkUiSemanticsInfo.AutomationIdRoot"/>).</summary>
            public ISkUiRenderable? AutomationIdRoot;
        }

        public void Visit(ISkUiRenderable node, SkUiRenderProps props, SKMatrix parentToRoot, SKRect clip, SkUiSemanticsNode parent, Absorber? absorber,
            bool enabled, SkUiLiveRegion live)
        {
            if (props.IsSkipped)
                return;
            // Faded out or clipped away by a scroll link: hidden, with its subtree; partly clipped: the part that shows,
            // which also clips its children.
            var linkClipped = false;
            var linkClip = default(SkUiRenderLinkClip);
            if (props.Links is not null)
            {
                if (props.LinkValues.Opacity <= 0)
                    return;
                linkClipped = props.TryGetLinkClip(out linkClip);
                if (linkClipped && linkClip.IsEmpty)
                    return;
            }
            var clipsChildren = props.ClipToBounds || linkClipped;
            var toRoot = parentToRoot.PreConcat(props.Matrix);
            if (node is ISkUiInputNode { UncoveredRect: { } uncovered })
                clip = Intersect(clip, toRoot.MapRect(uncovered)); // what is drawn over the rest of it is read there
            var ownRect = toRoot.MapRect(linkClipped ? Intersect(linkClip.Rect, props.Bounds) : props.Bounds);
            var visible = Intersect(ownRect, clip);
            // Outside the visible area (scrolled away in a long list) and clipping its children to itself: nothing of the
            // subtree shows, so it is not walked (the tree is rebuilt when it scrolls in). Inside an absorbing element the
            // text is still collected, as the group reads all its text.
            if (visible.IsEmpty && clipsChildren && absorber is null)
                return;
            var element = parent;
            var childAbsorber = absorber;
            var childrenHidden = false;
            string? badge = null; // the element's badge, read after its name and what it merged
            List<SkUiSemanticsNode>? parts = null;
            var isCellRow = false;
            if (node is ISkUiAccessibleNode accessible)
            {
                _info.Reset();
                accessible.GetSemantics(_info);
                _info.IsEnabled &= enabled;
                if (_info.ExcludedWithChildren)
                    return;
                childrenHidden = _info.ChildrenHidden;
                isCellRow = _info.IsCellRow;
                if (isCellRow)
                    childAbsorber = null;
                if (_info.LiveRegion != SkUiLiveRegion.None)
                    live = _info.LiveRegion;
                if (_info.IsNative)
                {
                    if (!visible.IsEmpty)
                        Add(parent, NewNode(accessible, visible, label: null, native: true));
                    return;
                }
                var text = Clean(_info.Description) ?? Clean(_info.Text);
                var ownBadge = Clean(_info.Badge);
                if (IsElement(_info, text))
                {
                    var interactive = (_info.Actions & (SkUiSemanticsActions.Activate | SkUiSemanticsActions.LongPress)) != 0
                        || _info.Role is SkUiSemanticsRole.Button or SkUiSemanticsRole.Link or SkUiSemanticsRole.CheckBox or SkUiSemanticsRole.Switch
                            or SkUiSemanticsRole.RadioButton or SkUiSemanticsRole.Slider or SkUiSemanticsRole.ComboBox;
                    // An item's root with nothing but named actions stays part of its container's element, which offers them.
                    var givesActions = !interactive && _info.HasCustomActions && absorber is { Element.RootActionsSource: null }
                        && ReferenceEquals(absorber.AutomationIdRoot, node) && _info.Role != SkUiSemanticsRole.ScrollView;
                    var actionable = interactive || (_info.HasCustomActions && !givesActions);
                    if (absorber is not null && !actionable && _info.Role != SkUiSemanticsRole.ScrollView)
                    {
                        // Read as part of the actionable (or described) ancestor.
                        if (absorber.Collects && Join(text, ownBadge) is { } read)
                            (absorber.Merged ??= []).Add(read);
                        // A live text inside a group: the group reads its changes.
                        if (live > absorber.Element.LiveRegion)
                            SetLive(absorber.Element, live);
                        if (givesActions)
                        {
                            TakeActions(absorber.Element, accessible);
                            // Its description stands for the texts inside it, as on an element of its own.
                            if (Clean(_info.Description) is not null)
                                childAbsorber = new Absorber(absorber.Element, collects: false);
                        }
                    }
                    else if (!visible.IsEmpty)
                    {
                        element = NewNode(accessible, SlopFrame(node, props, toRoot, clip) ?? visible, text, native: false);
                        Add(parent, element);
                        if (element.Pane is not null)
                            (tree._panes ??= []).Add(element);
                        if (element.Role == SkUiSemanticsRole.RadioButton && node is ISkUiFocusGroupMember { FocusGroup: { } group })
                            (Radios ??= []).Add((element, group));
                        if (live != SkUiLiveRegion.None)
                            SetLive(element, live);
                        parts = NewPartNodes(accessible, toRoot, visible);
                        badge = ownBadge;
                        var described = element.IsDescribed = Clean(_info.Description) is not null;
                        childAbsorber = actionable || described ? new Absorber(element, collects: !described) { AutomationIdRoot = _info.AutomationIdRoot } : null;
                    }
                }
                else if (ownBadge is not null && absorber is { Collects: true } && _info.IsInAccessibleTree != false)
                    (absorber.Merged ??= []).Add(ownBadge); // a container's badge, read by the group around it
                // Not an element of its own (absorbed, decorative, hidden from screen readers): its id would be lost to UI tests.
                if (ReferenceEquals(element, parent) && !visible.IsEmpty && !ReferenceEquals(node, root)
                    && _info.AutomationId is { } automationId && !string.IsNullOrWhiteSpace(automationId))
                {
                    if (absorber is { Element.AutomationId: null } && ReferenceEquals(absorber.AutomationIdRoot, node))
                        absorber.Element.AutomationId = automationId; // an item container takes its item's id
                    else if (exposeAutomationIds)
                    {
                        element = NewIdOnlyNode(accessible, visible, automationId);
                        Add(parent, element);
                    }
                }
            }

            if (childrenHidden)
                return;

            // Children: in the children space (scroll offset, overscroll scale), clipped as drawn; pinned children (scroll
            // bars, pinned headers) in local coordinates, outside the children clip.
            // The children are clipped as drawn: by the node's bounds when it clips to them, and by its scroll-linked clip,
            // which can reach past the bounds (an axis it does not clip, a header growing while pulled).
            var ownClip = props.ClipToBounds ? Intersect(clip, toRoot.MapRect(props.Bounds)) : clip;
            if (linkClipped)
                ownClip = Intersect(ownClip, toRoot.MapRect(linkClip.Rect));
            if (props.ClipPath is { } clipPath)
                ownClip = Intersect(ownClip, toRoot.MapRect(clipPath.Bounds));
            var childrenClip = props.ChildrenClipRect.IsEmpty ? ownClip : Intersect(ownClip, toRoot.MapRect(props.ChildrenClipRect));
            var childrenToRoot = toRoot.PreConcat(props.ChildrenMatrix);
            // A disabled node (pointers and keys blocked) disables its subtree for screen readers too.
            var childrenEnabled = enabled && node is not ISkUiInputNode { IsInputEnabled: false };
            var firstElement = element.Children.Count;
            var start = _children.Count;
            node.GetRenderChildren(_children);
            var end = _children.Count;
            // Above the modal pane, only the way down to it (and to what a control in it shows over the surface).
            var onModalPath = _modalPath is not null && _modalPath.Contains(node);
            try
            {
                for (var index = start; index < end; index++)
                {
                    var child = _children[index];
                    if (onModalPath && !ReferenceEquals(child, _modal) && !_modalPath!.Contains(child) && !BelongsTo(child, _modal!))
                        continue;
                    var childProps = GetProps(child);
                    if (childProps.Pinned)
                        Visit(child, childProps, toRoot, ownClip, element, childAbsorber, childrenEnabled, live);
                    else
                        Visit(child, childProps, childrenToRoot, childrenClip, element, childAbsorber, childrenEnabled, live);
                }
            }
            finally
            {
                _children.RemoveRange(start, _children.Count - start);
            }
            if (isCellRow)
                SortFromLeadingSide(element, firstElement, node is SkUiView { IsRightToLeft: true } or Core.SkUiCoreNode { IsRightToLeft: true });

            if (!ReferenceEquals(element, parent) && childAbsorber is { Merged: { Count: > 0 } merged } && ReferenceEquals(childAbsorber.Element, element))
                element.Label = element.Label is { } own ? own + ", " + string.Join(", ", merged) : string.Join(", ", merged);
            if (badge is not null && !ReferenceEquals(element, parent))
                element.Label = Join(element.Label, badge);
            if (!ReferenceEquals(element, parent) && node is ISkUiScrollHost { Scroller.Stepper: { } stepper })
                foreach (var child in element.Children)
                    child.IsPastWrap = child.Source is { } source && stepper.IsPastWrap(source);
            // Drawn parts (a clear button) after the control's children: they sit at its end side.
            if (parts is not null)
                foreach (var part in parts)
                    Add(element, part);
        }

        /// <summary>Puts the elements of a row of cells (<see cref="SkUiSemanticsInfo.IsCellRow"/>), from <paramref name="first"/> on, in the order of their places.</summary>
        private static void SortFromLeadingSide(SkUiSemanticsNode parent, int first, bool isRightToLeft)
        {
            var elements = parent.Children;
            // An insertion sort: few elements, mostly in order, and those at the same place stay as drawn.
            for (var index = first + 1; index < elements.Count; index++)
            {
                var element = elements[index];
                var place = index;
                for (; place > first && IsBefore(element, elements[place - 1]); place--)
                {
                    parent.DrawnChildren ??= [.. elements];
                    elements[place] = elements[place - 1];
                }
                elements[place] = element;
            }

            bool IsBefore(SkUiSemanticsNode element, SkUiSemanticsNode other) =>
                isRightToLeft ? element.Bounds.Right > other.Bounds.Right : element.Bounds.Left < other.Bounds.Left;
        }

        /// <summary>
        /// The control's drawn parts that show (<see cref="SkUiSemanticsInfo.Parts"/>) as button or link elements, or slider elements
        /// for parts with a range, in surface DIPs.
        /// </summary>
        private List<SkUiSemanticsNode>? NewPartNodes(ISkUiAccessibleNode source, SKMatrix toRoot, SKRect visible)
        {
            if (_info.Parts is not { Count: > 0 } infoParts)
                return null;
            List<SkUiSemanticsNode>? nodes = null;
            // The parts of a node with stops of its own (a label's links) take keyboard focus with it.
            var partsFocusable = source is ISkUiPartFocus && source.IsKeyboardFocusable;
            var focusedPart = focus is not null && ReferenceEquals(focus.Focused, source) ? focus.FocusedPart : 0;
            foreach (var part in infoParts)
            {
                List<Rect>? lines = null;
                SKRect bounds;
                if (part.Lines is { } partLines)
                {
                    bounds = SKRect.Empty;
                    foreach (var partLine in partLines)
                    {
                        if (PartBounds(partLine) is not { IsEmpty: false } line)
                            continue;
                        (lines ??= []).Add(new Rect(line.Left, line.Top, line.Width, line.Height));
                        bounds = bounds.IsEmpty ? line : SKRect.Union(bounds, line);
                    }
                }
                else
                    bounds = PartBounds(part.Bounds);
                if (bounds.IsEmpty)
                    continue;
                (nodes ??= []).Add(new SkUiSemanticsNode
                {
                    Id = part.Id,
                    Source = source,
                    PartIndex = part.Index,
                    Bounds = new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height),
                    Lines = lines,
                    Role = part.Range is null ? part.Role : SkUiSemanticsRole.Slider,
                    Label = part.Label,
                    Value = Clean(part.Value),
                    Range = part.Range,
                    IsHorizontal = part.Range is not null && _info.IsHorizontal,
                    IsEnabled = _info.IsEnabled && part.IsEnabled,
                    Actions = part.Range is null ? SkUiSemanticsActions.Activate
                        : part.Range.Value.Maximum > part.Range.Value.Minimum ? SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement
                        : SkUiSemanticsActions.None,
                    AutomationId = string.IsNullOrWhiteSpace(_info.AutomationId) ? null : _info.AutomationId + part.AutomationIdSuffix,
                    IsFocusable = partsFocusable && part.Range is null,
                    IsFocused = focusedPart != 0 && focusedPart == part.Id
                });
            }
            return nodes;

            SKRect PartBounds(Rect part) =>
                Intersect(toRoot.MapRect(new SKRect((float)part.Left, (float)part.Top, (float)part.Right, (float)part.Bottom)), visible);
        }

        /// <summary>
        /// The frame of a node with a hit slop (<see cref="ISkUiInputNode.HitSlop"/>): its rectangle grown by the slop, cut by
        /// <paramref name="clip"/> as the press is; <c>null</c> without one.
        /// </summary>
        private static SKRect? SlopFrame(ISkUiRenderable node, in SkUiRenderProps props, SKMatrix toRoot, SKRect clip)
        {
            if (!SkUiHitSlop.Any || node is not ISkUiInputNode input || input.HitSlop is var slop && !SkUiHitSlop.Has(slop, 0))
                return null;
            var grown = new SKRect((float)-slop.Left, (float)-slop.Top, props.Width + (float)slop.Right, props.Height + (float)slop.Bottom);
            return Intersect(toRoot.MapRect(grown), clip);
        }

        private static bool IsElement(SkUiSemanticsInfo info, string? text)
        {
            if (info.IsInAccessibleTree is { } forced)
                return forced;
            if (Clean(info.Description) is not null || info.HeadingLevel != SemanticHeadingLevel.None || info.Pane is not null)
                return true;
            return info.Role switch
            {
                // A group of drawn parts (a range slider's thumbs): the parts are elements under it.
                SkUiSemanticsRole.None => info.Actions != SkUiSemanticsActions.None || info.HasCustomActions || info.Parts is { Count: > 0 },
                SkUiSemanticsRole.Text => text is not null || info.Actions != SkUiSemanticsActions.None || info.HasCustomActions,
                // Decorative unless described: by semantic properties, or by its own text (an avatar's name).
                SkUiSemanticsRole.Image => text is not null || info.Actions != SkUiSemanticsActions.None || info.HasCustomActions,
                _ => true
            };
        }

        private SkUiSemanticsNode NewIdOnlyNode(ISkUiAccessibleNode source, SKRect visible, string automationId) => new()
        {
            Id = IdOf(source),
            Source = source,
            Bounds = new Rect(visible.Left, visible.Top, visible.Width, visible.Height),
            IsEnabled = _info.IsEnabled,
            AutomationId = automationId,
            IsIdOnly = true
        };

        private SkUiSemanticsNode NewNode(ISkUiAccessibleNode source, SKRect visible, string? label, bool native)
        {
            var info = _info;
            return new SkUiSemanticsNode
            {
                Id = IdOf(source),
                Source = source,
                Bounds = new Rect(visible.Left, visible.Top, visible.Width, visible.Height),
                Role = info.Role,
                Label = label,
                Hint = Clean(WithMessage(WithMessage(info.Hint, info.TextField?.Count), info.TextField?.Message)),
                Value = Clean(info.Value),
                CheckState = info.CheckState,
                Range = info.Range,
                IsEnabled = info.IsEnabled,
                Actions = info.Actions,
                WrappingActions = info.WrappingActions,
                IsHorizontal = info.IsHorizontal,
                IsExpanded = info.IsExpanded,
                ExpansionText = info is { IsExpanded: { } expanded, Role: not (SkUiSemanticsRole.ComboBox or SkUiSemanticsRole.TextField) }
                    ? SkUiStrings.Current.ExpansionStateText(expanded)
                    : null,
                CustomActions = info.HasCustomActions ? info.CustomActions!.ToArray() : null,
                TextField = info.TextField,
                Pane = info.Pane,
                HeadingLevel = info.HeadingLevel,
                AutomationId = info.AutomationId,
                // A label whose links are its only stops is not focusable itself, nor focused while one of them is.
                IsFocusable = !native && source.IsKeyboardFocusable && source is not ISkUiPartFocus { TakesFocusItself: false },
                IsFocused = !native && (focus?.Focused is { } focused ? ReferenceEquals(focused, source) && focus.FocusedPart == 0 : source.IsFocused),
                UpdatesFrequently = info.UpdatesFrequently,
                IsNative = native
            };
        }

        /// <summary><paramref name="element"/> offers the named actions of <paramref name="root"/>, the absorbed root it stands for (the current info).</summary>
        private void TakeActions(SkUiSemanticsNode element, ISkUiAccessibleNode root)
        {
            element.Hint ??= Clean(_info.Hint);
            if (!_info.IsEnabled)
                return;
            element.RootActionsSource = root;
            element.CustomActions = [.. element.CustomActions ?? [], .. _info.CustomActions!];
        }

        /// <summary>Gives <paramref name="node"/> a live region (the tree lists it once).</summary>
        private void SetLive(SkUiSemanticsNode node, SkUiLiveRegion live)
        {
            if (node.LiveRegion == SkUiLiveRegion.None)
                (tree._live ??= []).Add(node);
            node.LiveRegion = live;
        }

        private void Add(SkUiSemanticsNode parent, SkUiSemanticsNode node)
        {
            node.Parent = parent;
            parent.Children.Add(node);
            parent.DrawnChildren?.Add(node);
            tree._byId[node.Id] = node;
        }

        private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        // A name and what is read after it (a badge): "Messages, 3".
        private static string? Join(string? first, string? second) =>
            first is null ? second : second is null ? first : string.Concat(first, ", ", second);

        // A text field's message (its helper or error text) is read first in the hint, before the app's own hint.
        private static string? WithMessage(string? hint, string? message) =>
            string.IsNullOrWhiteSpace(message) ? hint : string.IsNullOrWhiteSpace(hint) ? message : $"{message.Trim()}, {hint.Trim()}";

        /// <summary>Less than this (DIPs) does not show: a scroll link's rounding leaves slivers of what is just outside.</summary>
        private const float SmallestShown = 0.01f;

        private static SKRect Intersect(SKRect a, SKRect b)
        {
            var result = SKRect.Intersect(a, b);
            return result.Width < SmallestShown || result.Height < SmallestShown ? SKRect.Empty : result;
        }
    }
}
