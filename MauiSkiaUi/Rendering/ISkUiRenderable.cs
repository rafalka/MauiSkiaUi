using SkiaSharp;

namespace MauiSkiaUi.Rendering;

/// <summary>
/// UI-thread side of a drawn node (<see cref="SkUiView"/> or <see cref="Core.SkUiCoreNode"/>).
/// The frame recorder reads these members on the UI thread only; the render thread never touches them.
/// </summary>
internal interface ISkUiRenderable
{
    /// <summary>Per-node recording bookkeeping and the render-thread node it feeds.</summary>
    SkUiRenderState RenderState { get; }

    /// <summary>The look this node sets for itself and its descendants, or <c>null</c> (they use the ancestors' or the app's).</summary>
    SkUiLook? LookOverride => null;

    /// <summary>
    /// The look this node draws with when it or an ancestor sets one, else <c>null</c> (the app's). Drawn nodes cache it
    /// (<see cref="SkUiTreeLookCache"/>), so resolving a whole tree costs O(nodes), not O(nodes × depth).
    /// </summary>
    SkUiLook? TreeLook => LookOverride ?? RenderParent?.TreeLook;

    /// <summary>The color scheme this node sets for itself and its descendants, or <c>null</c> (they use the ancestors' or the app's).</summary>
    SkUiColorScheme? SchemeOverride => null;

    /// <summary>
    /// The color scheme this node draws with when it or an ancestor sets one, else <c>null</c> (the app's). Cached with
    /// <see cref="TreeLook"/> (<see cref="SkUiTreeLookCache"/>).
    /// </summary>
    SkUiColorScheme? TreeScheme => SchemeOverride is { } scheme ? SkUiColorScheme.ForTree(scheme, TreeLook) : RenderParent?.TreeScheme;

    /// <summary>Drawn parent in the unified render tree, or <c>null</c> for a surface root / detached node.</summary>
    ISkUiRenderable? RenderParent { get; }

    /// <summary>Fills composite-time properties from the live node.</summary>
    void GetRenderProps(ref SkUiRenderProps props);

    /// <summary>Records Background + Content phases (not children) in local DIPs.</summary>
    void RecordContent(SKCanvas canvas);

    /// <summary>Whether <see cref="RecordOverlay"/> draws anything.</summary>
    bool HasOverlay { get; }

    /// <summary>Records the Overlay phase (after children) in local DIPs.</summary>
    void RecordOverlay(SKCanvas canvas);

    /// <summary>Whether <see cref="RecordAdornment"/> draws anything (a badge).</summary>
    bool HasAdornment => false;

    /// <summary>
    /// Records the Adornment phase in local DIPs: drawn after the overlay, outside the node's own clips
    /// (<see cref="SkUiRenderProps.ClipToBounds"/>, <see cref="SkUiRenderProps.ClipPath"/>) but inside its transform and opacity,
    /// and left out of its shadow. It draws in <paramref name="bounds"/>, the <see cref="SkUiRenderProps.AdornmentBounds"/> the node
    /// just returned (so it is not placed twice per record). It is recorded on its own
    /// (<see cref="SkUiRenderDirty.Adornment"/>), and with the content when that moved it (a new size or new
    /// <see cref="SkUiRenderProps.AdornmentBounds"/>); look, scheme and <c>IsEnabled</c> changes mark it.
    /// </summary>
    void RecordAdornment(SKCanvas canvas, SKRect bounds) { }

    /// <summary>
    /// Records its content even while fully transparent (opacity 0), so that showing it later (a render-thread fade, a
    /// scroll bar appearing when scrolling starts) records nothing.
    /// </summary>
    bool RecordsWhenTransparent => false;

    /// <summary>Appends drawn children in paint (back-to-front) order.</summary>
    void GetRenderChildren(List<ISkUiRenderable> children);

    /// <summary>
    /// Called when invalidation reaches a node with no render parent (surface root).
    /// <paramref name="fromDescendant"/> is <c>false</c> when the root itself was marked.
    /// </summary>
    void OnRenderRootDirty(bool fromDescendant);

    /// <summary>
    /// The node's retained pictures are gone (it left its drawn parent, or its surface was torn down): it disposes native
    /// objects it keeps only for drawing (text blobs), rather than leave them to the finalizer, and makes them again when
    /// it is drawn again.
    /// </summary>
    void ReleaseDrawingResources();

    // A skeleton made from a shimmer's content (SkUiSkeletonScope): every drawn node takes part.

    /// <summary>The node's skeleton state field (its <c>Skeleton</c> value, its place in a skeleton, its bones), made when it first matters.</summary>
    ref SkUiSkeletonState? SkeletonStateRef { get; }

    /// <summary>How the node draws in a skeleton made from content when nothing is set on it (scroll bars: hidden).</summary>
    SkUiSkeleton DefaultSkeleton { get; }

    /// <summary>Whether the node is a container in such a skeleton (its children draw the bones): by default, while it has children.</summary>
    bool IsSkeletonContainer { get; }

    /// <summary>The node entered or left such a skeleton, or how it draws in it changed: it records again.</summary>
    void OnSkeletonChanged();

    /// <summary>Adds the node's bones: its own (<paramref name="block"/> <c>false</c>), or one bone of its rectangle (<see cref="SkUiSkeleton.Bone"/>).</summary>
    void AddSkeletonBones(SkUiSkeletonBuilder bones, bool block);
}

/// <summary>What changed on a node since it was last recorded.</summary>
[Flags]
internal enum SkUiRenderDirty : byte
{
    None = 0,
    /// <summary>Content/overlay pictures must be re-recorded.</summary>
    Content = 1,
    /// <summary>Composite-time properties (offset, size, transform, opacity, clip) changed.</summary>
    Props = 2,
    /// <summary>The child list or its order changed.</summary>
    Children = 4,
    /// <summary>This node or a descendant has pending work (walk needed).</summary>
    Subtree = 8,
    /// <summary>Only the adornment picture (<see cref="ISkUiRenderable.RecordAdornment"/>) must be re-recorded.</summary>
    Adornment = 16,
    All = Content | Props | Children | Subtree | Adornment
}

/// <summary>UI-thread recording bookkeeping for one node.</summary>
internal sealed class SkUiRenderState
{
    public SkUiRenderNode Node { get; private set; } = new();
    public SkUiRenderDirty Dirty = SkUiRenderDirty.All;
    public SkUiRenderProps Committed;
    public bool HasCommitted;
    public ISkUiRenderable[] CommittedSources = [];
    public List<SkUiRenderAnimation>? PendingAnimations;
    public List<SkUiRenderAnimation>? ActiveAnimations;
    /// <summary>A scroll correction for the render thread's running scroll motion, sent with the next frame (<see cref="SkUiRenderUpdate.ScrollShift"/>).</summary>
    public SKPoint PendingScrollShift;
    /// <summary>
    /// A scroll correction made while no render-thread motion runs (the offset itself is committed as set), sent with the
    /// next frame so the render node can tell it from scrolling (<see cref="SkUiRenderUpdate.ScrollCorrection"/>).
    /// </summary>
    public SKPoint PendingScrollCorrection;
    /// <summary>The node's id in semantics trees (0 until it first is an element); kept by <see cref="Reset"/>.</summary>
    public int SemanticsId;

    /// <summary>
    /// Records a value the render thread already shows (animation report / completion) as committed, so the next
    /// sync does not treat it as a UI change that would cancel the running animation.
    /// </summary>
    public void Acknowledge(SkUiRenderProperty property, float value)
    {
        if (HasCommitted)
            Committed.Set(property, value);
    }

    /// <summary>Forgets everything sent to the compositor: the next sync records this node from scratch into a new render node.</summary>
    public void Reset()
    {
        // Committed animations are finished by the compositor once it sees the cancel; ones never sent to it
        // would never finish, so they are finished here (after the reset, so handlers see a consistent state).
        SkUiRenderAnimation[]? unsent = PendingAnimations is { Count: > 0 } pending ? [.. pending] : null;
        if (ActiveAnimations is { } active)
        {
            foreach (var animation in active)
                animation.Cancel();
            active.Clear();
        }
        PendingAnimations?.Clear();
        PendingScrollShift = SKPoint.Empty;
        PendingScrollCorrection = SKPoint.Empty;
        Node = new SkUiRenderNode();
        Dirty = SkUiRenderDirty.All;
        HasCommitted = false;
        CommittedSources = [];
        if (unsent is not null)
            foreach (var animation in unsent)
            {
                animation.Cancel();
                animation.NotifyFinished(completed: false);
            }
    }
}

/// <summary>Invalidation helpers shared by <see cref="SkUiView"/> and <see cref="Core.SkUiCoreNode"/>.</summary>
internal static class SkUiRenderInvalidation
{
    /// <summary>
    /// Marks <paramref name="node"/> dirty and propagates a <see cref="SkUiRenderDirty.Subtree"/> mark upward,
    /// stopping at the first ancestor already marked. Only the first mark per frame reaches the root, so N
    /// invalidations cost O(N + depth) instead of O(N × depth).
    /// </summary>
    public static void Mark(ISkUiRenderable node, SkUiRenderDirty flags)
    {
        var state = node.RenderState;
        var alreadyMarked = (state.Dirty & SkUiRenderDirty.Subtree) != 0;
        state.Dirty |= flags | SkUiRenderDirty.Subtree;
        if (alreadyMarked)
        {
            // A root whose previous frame was skipped (e.g. zero size) keeps stale marks; always wake it.
            if (node.RenderParent is null)
                node.OnRenderRootDirty(fromDescendant: false);
            return;
        }
        var current = node;
        while (true)
        {
            var parent = current.RenderParent;
            if (parent is null)
            {
                current.OnRenderRootDirty(fromDescendant: !ReferenceEquals(current, node));
                return;
            }
            var parentState = parent.RenderState;
            if ((parentState.Dirty & SkUiRenderDirty.Subtree) != 0)
                return;
            parentState.Dirty |= SkUiRenderDirty.Subtree;
            current = parent;
        }
    }

    /// <summary>
    /// The look or color scheme changed: every drawn node under <paramref name="node"/> forgets its cached measure and
    /// re-records. Marks stop at already-marked ancestors, so the walk costs O(nodes); the caller re-lays out the root. Views
    /// walk their logical children (<see cref="SkUiView.GetLookChildren"/>): an open sheet drawn on the overlay layer takes
    /// its layout's look, so a look set on that layout reaches it.
    /// </summary>
    public static void MarkLookChanged(ISkUiRenderable node, List<ISkUiRenderable>? scratch = null)
    {
        switch (node)
        {
            case SkUiView view: view.MarkLookChanged(); break;
            case Core.SkUiCoreNode core: core.MarkLookChanged(); break;
            default: Mark(node, SkUiRenderDirty.Content); break;
        }
        scratch ??= [];
        var start = scratch.Count;
        AddLookChildren(node, scratch);
        var end = scratch.Count;
        for (var index = start; index < end; index++)
            MarkLookChanged(scratch[index], scratch);
        scratch.RemoveRange(start, end - start);
    }

    /// <summary>
    /// The theme changed: the trees under <paramref name="node"/> that follow it (<see cref="SkUiThemeColorScheme"/>) re-record as
    /// in <see cref="MarkLookChanged"/> and are laid out again with the nodes above them; the rest keeps its recordings.
    /// </summary>
    public static void MarkThemeChanged(ISkUiRenderable node, List<ISkUiRenderable>? scratch = null)
    {
        var follows = node.SchemeOverride is SkUiThemeColorScheme;
        if (follows)
            MarkLookChanged(node, scratch);
        switch (node)
        {
            case SkUiView view: view.ThemeChanged(follows); break;
            case Core.SkUiCoreNode core: core.ThemeChanged(follows); break;
        }
        if (follows)
            return;
        scratch ??= [];
        var start = scratch.Count;
        AddLookChildren(node, scratch);
        var end = scratch.Count;
        for (var index = start; index < end; index++)
            MarkThemeChanged(scratch[index], scratch);
        scratch.RemoveRange(start, end - start);
    }

    private static void AddLookChildren(ISkUiRenderable node, List<ISkUiRenderable> children)
    {
        if (node is SkUiView parent)
            parent.GetLookChildren(children);
        else
            node.GetRenderChildren(children);
    }

    /// <summary>
    /// Resets a detached subtree so a later attach re-records it into fresh render nodes, and lets its nodes release what
    /// they keep for drawing (<see cref="ISkUiRenderable.ReleaseDrawingResources"/>).
    /// </summary>
    public static void ResetSubtree(ISkUiRenderable node, List<ISkUiRenderable>? scratch = null)
    {
        node.RenderState.Reset();
        node.ReleaseDrawingResources();
        scratch ??= [];
        var start = scratch.Count;
        node.GetRenderChildren(scratch);
        var end = scratch.Count;
        for (var index = start; index < end; index++)
            ResetSubtree(scratch[index], scratch);
        scratch.RemoveRange(start, end - start);
    }

    /// <summary>Queues a render-thread animation on the node; it is sent with the next committed frame.</summary>
    public static void Enqueue(ISkUiRenderable node, SkUiRenderAnimation animation)
    {
        var state = node.RenderState;
        (state.PendingAnimations ??= []).Add(animation);
        (state.ActiveAnimations ??= []).Add(animation);
        animation.Owner = state;
        Mark(node, SkUiRenderDirty.None);
    }
}
