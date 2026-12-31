using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

public partial class SkUiView
{
    /// <summary>What only a surface root with an overlay or a modal pane needs: one field on every view, made on first use.</summary>
    private sealed class SurfaceRootState
    {
        public SkUiSurfaceOverlay? Overlay;
        public List<ISkUiRenderable>? ModalPanes;
        public List<SkUiMauiContentView>? NativeHosts;
    }

    /// <summary>
    /// The hosted native views in this root's tree (each registers with its outermost drawn ancestor while parented): what the overlay
    /// layer checks when what it covers changes, instead of walking the tree.
    /// </summary>
    internal List<SkUiMauiContentView>? NativeHosts => _surfaceRoot?.NativeHosts;

    /// <summary><paramref name="host"/> is in this root's tree now.</summary>
    internal void RegisterNativeHost(SkUiMauiContentView host)
    {
        var hosts = (_surfaceRoot ??= new SurfaceRootState()).NativeHosts ??= [];
        if (!hosts.Contains(host))
            hosts.Add(host);
    }

    /// <summary><paramref name="host"/> left this root's tree.</summary>
    internal void UnregisterNativeHost(SkUiMauiContentView host) => _surfaceRoot?.NativeHosts?.Remove(host);

    private SurfaceRootState? _surfaceRoot;

    internal SkUiSurfaceOverlay? OverlayIfAny => _surfaceRoot?.Overlay;

    private List<ISkUiRenderable>? ModalPaneList => _surfaceRoot?.ModalPanes;

    /// <summary>
    /// A surface root's overlay layer, created on first use: views drawn above everything else in the surface (the sheets that
    /// <see cref="SkUiSheet.ShowAsync{TResult}"/> and <see cref="SkUiSheetPopupPresenter"/> open), laid out in the root's whole frame and
    /// hit, read and focused before the root's own content. Only a surface root has one.
    /// </summary>
    internal SkUiSurfaceOverlay SurfaceOverlay
    {
        get
        {
            if (OverlayIfAny is { } overlay)
                return overlay;
            overlay = (_surfaceRoot ??= new SurfaceRootState()).Overlay = new SkUiSurfaceOverlay();
            AttachChild(overlay);
            // Created after the root's last layout pass (an open sheet joining the surface): laid out now, as the next pass may not come
            // (an unarranged layer has no bounds: screen readers would read nothing on it).
            if (_laidOut)
                ArrangeSurfaceOverlay(Frame.Size);
            return overlay;
        }
    }

    /// <summary>The overlay layer while this view is a surface root that has one with views in it, else <c>null</c>.</summary>
    private SkUiSurfaceOverlay? ShownSurfaceOverlay => OverlayIfAny is { HasViews: true } overlay && SkiaParent is null ? overlay : null;

    /// <summary>
    /// <see cref="SkiaChildren"/> and, on a surface root, its overlay layer: for the walks that start at a root (the animation
    /// clock, native views attached when the handler connects, what shows).
    /// </summary>
    internal IEnumerable<ISkUiView> SkiaChildrenWithOverlay => OverlayIfAny is { } overlay && SkiaParent is null ? SkiaChildren.Append(overlay) : SkiaChildren;

    /// <summary>Lays the overlay layer out in the root's frame (local coordinates) after the root's own content.</summary>
    private void ArrangeSurfaceOverlay(Size size)
    {
        if (OverlayIfAny is not { } overlay || SkiaParent is not null)
            return;
        // Views placed by what the root's layout moved (an autocomplete's list by its field) take their places first, so the layer lays
        // them out there in this pass and what they cover is read where they are now.
        overlay.OnArranged();
        IView view = overlay;
        view.Measure(size.Width, size.Height);
        view.Arrange(new Rect(0, 0, size.Width, size.Height));
        overlay.ReplaceHoisted();
        overlay.UpdateCoverage(); // what it covers moved with the layout, and so may the native views under it
    }

    /// <summary>
    /// Adds the root-relative rectangles this view draws over while it shows on the overlay layer: the hosted native views under them are
    /// frozen (<see cref="SkUiSurfaceOverlay.UpdateCoverage"/>). Default: its arranged bounds.
    /// </summary>
    internal virtual void AddOverlayCoverage(List<Rect> rects)
    {
        var frame = SkUiMauiContentView.RootRelativeFrame(this);
        if (frame.Width > 0 && frame.Height > 0)
            rects.Add(frame);
    }

    /// <summary>
    /// The topmost modal pane of this surface root (an open modal sheet), or <c>null</c>: only it and what is inside it are read by
    /// screen readers; the rest of the surface leaves the semantics tree. Keyboard focus stays in <see cref="FocusPane"/>.
    /// </summary>
    internal ISkUiRenderable? ModalPane => ModalPaneList is { Count: > 0 } panes ? panes[^1] : null;

    /// <summary>
    /// The modal pane keyboard focus stays in, or <c>null</c>: the topmost one that is not a sheet on its way out. A closing sheet holds
    /// no focus back: the app may move it on at once (or an autocomplete open its next sheet), not only when the motion has ended.
    /// </summary>
    internal ISkUiRenderable? FocusPane
    {
        get
        {
            if (ModalPaneList is not { } panes)
                return null;
            for (var index = panes.Count - 1; index >= 0; index--)
                if (!IsLeaving(panes[index]))
                    return panes[index];
            return null;
        }
    }

    /// <summary>Whether <paramref name="node"/> is a modal pane of this surface root on its way out: a sheet closing, or closed and about to leave the panes.</summary>
    internal bool IsLeavingPane(ISkUiRenderable node) => IsLeaving(node) && ModalPaneList?.Contains(node) == true;

    private static bool IsLeaving(ISkUiRenderable pane) => pane is ISkUiSheetPane { SheetController.IsOpenOrOpening: false };

    /// <summary>The modal pane right above <paramref name="pane"/> (a modal sheet opened after it), or <c>null</c> when it is the topmost, or none.</summary>
    internal ISkUiRenderable? ModalPaneAbove(ISkUiRenderable pane) =>
        ModalPaneList is { } panes && panes.IndexOf(pane) is >= 0 and var index && index + 1 < panes.Count ? panes[index + 1] : null;

    /// <summary>
    /// The <see cref="SkUiSheetController.OpenedAt"/> of the first modal sheet of this surface root that opened after <paramref name="openedAt"/>
    /// (<see cref="long.MaxValue"/>: none).
    /// </summary>
    internal long FirstModalOpenedAfter(long openedAt)
    {
        if (ModalPaneList is { } panes)
            foreach (var pane in panes)
                if (pane is ISkUiSheetPane { SheetController.OpenedAt: var opened } && opened > openedAt)
                    return opened;
        return long.MaxValue;
    }

    /// <summary>
    /// Makes <paramref name="pane"/> this surface root's topmost modal pane (again, when it was one below); the keyboard focus goes straight
    /// to <paramref name="focus"/> in it, when given.
    /// </summary>
    internal void AddModalPane(ISkUiRenderable pane, ISkUiAccessibleNode? focus = null)
    {
        var state = _surfaceRoot ??= new SurfaceRootState();
        var panes = state.ModalPanes ??= [];
        panes.Remove(pane);
        panes.Add(pane);
        SkUiSurfaceOverlay.SortByOpenOrder(panes); // last, unless it was hidden and is shown again under later sheets
        if (focus is not null)
            _focusManager?.Focus(focus);
        OnModalPanesChanged();
    }

    /// <summary>Takes <paramref name="pane"/> out of this surface root's modal panes.</summary>
    internal void RemoveModalPane(ISkUiRenderable pane)
    {
        if (ModalPaneList?.Remove(pane) == true)
            OnModalPanesChanged();
    }

    private void OnModalPanesChanged()
    {
        // Focus outside the new topmost pane is let go of (it moves in where the pane asks); the tree is built again.
        _focusManager?.OnPanesChanged();
        OverlayIfAny?.UpdateOrder(); // a control's list is under the modal sheets its control is behind
        SemanticsOwner?.Invalidate();
    }
}

/// <summary>
/// A view on the overlay layer that belongs to a control and is not modal (an autocomplete's list): the screen reader's escape closes it
/// (<see cref="SkUiSurfaceOverlay.Escape"/>), and it is read with the control, also while a modal pane is open around that.
/// </summary>
internal interface ISkUiControlOverlay
{
    /// <summary>The control's drawn node.</summary>
    ISkUiRenderable Control { get; }

    /// <summary>Closes it; returns whether it was open.</summary>
    /// <param name="from">The node the reader is on, when known.</param>
    bool Escape(ISkUiRenderable? from);
}

/// <summary>A press on a surface (<see cref="SkUiSurfaceOverlay.SurfacePressed"/>).</summary>
/// <param name="Leaf">The deepest drawn node it hit; <c>null</c>: none.</param>
/// <param name="Position">Where, in the surface's coordinates.</param>
internal readonly record struct SkUiSurfacePress(Rendering.ISkUiRenderable? Leaf, Point Position);

/// <summary>A view on the overlay layer that is no sheet but has its place among them (an autocomplete's list).</summary>
internal interface ISkUiAboveSheet
{
    /// <summary>
    /// The <see cref="SkUiSheetController.OpenedAt"/> of the sheet it goes right above now: over that one and those before it, under the later
    /// ones. It may change as sheets open and close (<see cref="SkUiSurfaceOverlay.UpdateOrder"/>).
    /// </summary>
    long AboveSheet { get; }
}

/// <summary>
/// A surface root's overlay layer (<see cref="SkUiView.SurfaceOverlay"/>): views placed over the whole surface, last opened on top. It
/// lets pointers through itself (what it holds takes them) and keeps the root's measure out of its own.
/// </summary>
internal sealed class SkUiSurfaceOverlay : SkUiView
{
    private readonly List<SkUiView> _views = [];
    private readonly List<SkUiView> _shown = [];

    /// <summary>
    /// Open sheets placed in layouts and drawn here (on this UI thread): while there are none, drawn views skip the check that keeps
    /// them out of their layout's drawn children.
    /// </summary>
    [ThreadStatic] internal static int HoistedCount;

    /// <summary>Whether the layer shows a view (its own, or an open sheet drawn here).</summary>
    public bool HasViews => _shown.Count > 0;

    /// <summary>The layer's own views (<see cref="Add"/>), back to front.</summary>
    public IReadOnlyList<SkUiView> Views => _views;

    /// <summary>What the layer shows, back to front: its own views and the sheets drawn here, in the order they were opened.</summary>
    public IReadOnlyList<SkUiView> Shown => _shown;

    // Per UI thread, made with the first listener: a press on a surface costs nothing before that.
    [ThreadStatic] private static SkUiWeakEvent<SkUiSurfacePress>? _surfacePressed;

    /// <summary>
    /// Raised on each press on any surface of this UI thread (the sender: its root), before any gesture sees it: a view shown over a
    /// surface that is not modal (an autocomplete's list) closes on a press outside it and the view it belongs to, also one on another
    /// surface of the page. Its listeners are held weakly.
    /// </summary>
    public static event EventHandler<SkUiSurfacePress>? SurfacePressed
    {
        add => (_surfacePressed ??= new SkUiWeakEvent<SkUiSurfacePress>()).Add(value);
        remove => _surfacePressed?.Remove(value);
    }

    /// <summary>A press on the surface <paramref name="root"/> hit <paramref name="leaf"/> (the pointer router).</summary>
    internal static void OnSurfacePressed(SkUiView root, Rendering.ISkUiRenderable? leaf, Point position) =>
        _surfacePressed?.Raise(root, new SkUiSurfacePress(leaf, position));

    /// <summary>
    /// Raised after the root laid out its content and this layer (an autocomplete's list re-places itself by its field, which a layout
    /// pass may have moved: the soft keyboard's padding, a resize above it).
    /// </summary>
    public event Action? Arranged;

    /// <summary>The root arranged this layer after its content.</summary>
    internal void OnArranged() => Arranged?.Invoke();

    /// <summary>
    /// The screen reader's escape: closes the topmost list a control shows here (an autocomplete's), as the Escape key does; returns whether
    /// one was. Not one the reader cannot reach, behind an open modal sheet, nor one an open sheet is drawn over, unless the reader is on
    /// the list or its control: the sheet closes from inside it (<see cref="SkUiSemanticsOwner.Escape"/>). A sheet on its way out has nothing
    /// left to close and holds nothing back.
    /// </summary>
    /// <param name="from">The node the reader is on, when known.</param>
    internal bool Escape(ISkUiRenderable? from)
    {
        var root = SkiaParent as SkUiView;
        // A sheet flung away holds no focus any more, but is still the one to close.
        var modal = root?.ModalPane is ISkUiSheetPane { SheetController.CanDismiss: true } ? root.ModalPane : root?.FocusPane;
        return CloseTopList(from, modal);
    }

    /// <summary>
    /// Android's Back: closes the topmost list a control shows here, by what is drawn on top, as the user sees it (a list is under the modal
    /// sheets its control is behind); returns whether one was. Not one an open sheet is drawn over, unless its control has the focus.
    /// </summary>
    /// <param name="focused">The node with keyboard focus, if any.</param>
    internal bool GoBack(ISkUiRenderable? focused) => CloseTopList(focused, readPane: null);

    /// <param name="from">Where the user is.</param>
    /// <param name="readPane">The modal pane, when only the lists of its controls count: it alone is read, so sheets that are not modal cover none.</param>
    private bool CloseTopList(ISkUiRenderable? from, ISkUiRenderable? readPane)
    {
        var isCovered = false;
        for (var index = _shown.Count - 1; index >= 0; index--)
        {
            var view = _shown[index];
            if (view is ISkUiControlOverlay list)
            {
                if (readPane is not null && !IsInside(list.Control, readPane))
                    continue;
                if (isCovered && !IsInside(from, view) && !IsInside(from, list.Control))
                    continue; // the user can be on another list under the sheet
                return list.Escape(from);
            }
            isCovered |= readPane is null && view is ISkUiSheetPane { SheetController.CanDismiss: true };
        }
        return false;
    }

    /// <summary>Whether <paramref name="node"/> is <paramref name="ancestor"/> or drawn inside it.</summary>
    internal static bool IsInside(ISkUiRenderable? node, ISkUiRenderable ancestor)
    {
        for (; node is not null; node = node.RenderParent)
            if (ReferenceEquals(node, ancestor))
                return true;
        return false;
    }

    /// <summary>Places <paramref name="view"/> on top of the layer, as its own child; what is no sheet: under the sheets it does not go above.</summary>
    public void Add(SkUiView view)
    {
        ValidateChild(view);
        _views.Add(view);
        _shown.Add(view);
        // A sheet is added right before it opens: it takes its place then (UpdateOrder).
        if (view is ISkUiAboveSheet)
            SortByOpenOrder(_shown);
        AttachChild(view);
        // The root lists the layer among its drawn children only while it shows views.
        SkiaParent?.InvalidateRender(SkUiRenderDirty.Children);
        UpdateCoverage();
    }

    /// <summary>Takes <paramref name="view"/> off the layer; returns whether it was on it.</summary>
    public bool Remove(SkUiView view)
    {
        if (!_views.Remove(view))
            return false;
        _shown.Remove(view);
        DetachChild(view); // detached: its pictures are reset, its gestures cancelled, focus inside it let go of
        AfterShownRemoved();
        return true;
    }

    /// <summary>
    /// Draws <paramref name="sheet"/>, an open sheet placed in a layout, on top of the layer: its layout keeps it as a child (bindings,
    /// look, measure) but no longer draws it. Its render nodes start again, as the compositor lets go of what its layout drew.
    /// </summary>
    public void Hoist(SkUiView sheet)
    {
        var parent = sheet.SkiaParent;
        _shown.Add(sheet);
        SortByOpenOrder(_shown); // last, unless it was hidden and is shown again under later sheets, or a field in it has its list open
        HoistedCount++;
        Rendering.SkUiRenderInvalidation.ResetSubtree(sheet);
        parent?.InvalidateRender(SkUiRenderDirty.Children);
        InvalidateRender(SkUiRenderDirty.Children);
        SkiaParent?.InvalidateRender(SkUiRenderDirty.Children);
        UpdateCoverage();
    }

    /// <summary>Draws <paramref name="sheet"/> in its layout again (it closed, or left the surface).</summary>
    public void Unhoist(SkUiView sheet)
    {
        if (!_shown.Remove(sheet))
            return;
        HoistedCount--;
        Rendering.SkUiRenderInvalidation.ResetSubtree(sheet);
        sheet.SkiaParent?.InvalidateRender(SkUiRenderDirty.Children);
        AfterShownRemoved();
    }

    /// <summary>
    /// Puts <paramref name="list"/> in the order sheets opened on either layer (<see cref="SkUiSheetController.OpenedAt"/>), a control's list
    /// between them (<see cref="ISkUiAboveSheet"/>); anything else counts as opened last, and equals keep their order. Returns whether it changed.
    /// </summary>
    internal static bool SortByOpenOrder<T>(List<T> list) where T : class
    {
        var changed = false;
        for (var i = 1; i < list.Count; i++)
        {
            var item = list[i];
            var order = OpenOrderOf(item);
            var index = i;
            for (; index > 0 && OpenOrderOf(list[index - 1]) > order; index--)
                list[index] = list[index - 1];
            if (index == i)
                continue;
            list[index] = item;
            changed = true;
        }
        return changed;
    }

    // Doubled: a list has a place of its own between the sheet it goes above and the next one.
    private static long OpenOrderOf(object item) => item switch
    {
        ISkUiSheetPane pane => pane.SheetController.OpenedAt * 2,
        ISkUiAboveSheet above => above.AboveSheet * 2 + 1,
        _ => long.MaxValue
    };

    /// <summary>
    /// Puts what is shown here back in order: a sheet opened (again while it was closing: on top of every other, under the lists of the fields
    /// in it), or a modal one came or went.
    /// </summary>
    public void UpdateOrder()
    {
        if (!SortByOpenOrder(_shown))
            return;
        InvalidateRender(SkUiRenderDirty.Children);
        UpdateCoverage();
    }

    private void AfterShownRemoved()
    {
        // Empty, the layer leaves the root's drawn children and the compositor lets its render node go: it starts again from a new one
        // when it shows the next view (else that view would sync into a node nothing draws).
        if (!HasViews)
            Rendering.SkUiRenderInvalidation.ResetSubtree(this);
        SortByOpenOrder(_shown); // the list of a field in the sheet that closed
        InvalidateRender(SkUiRenderDirty.Children);
        SkiaParent?.InvalidateRender(SkUiRenderDirty.Children);
        UpdateCoverage();
    }

    #region Covered native views

    // What the views shown here cover (root-relative), each with its place in _shown: a hosted native view is frozen under what a view
    // above its own layer covers (a native view in a sheet, under a sheet opened from it).
    private readonly List<(int Layer, Rect Rect)> _coverage = [];
    private readonly List<Rect> _coverageScratch = [];
    private bool _covering;

    /// <summary>
    /// Overlay layers (on this UI thread) whose views cover something: while there are none, hosted native views that move skip the check
    /// whether they are covered.
    /// </summary>
    [ThreadStatic] internal static int CoveringCount;

    /// <summary>Whether a view shown here covers part of the surface.</summary>
    internal bool IsCovering => _covering;

    /// <summary>What the views shown here cover (root-relative), each with its place in <see cref="Shown"/> (tests).</summary>
    internal IReadOnlyList<(int Layer, Rect Rect)> Coverage => _coverage;

    /// <summary>
    /// Works out again what the views shown here cover (<see cref="SkUiView.AddOverlayCoverage"/>), and freezes the hosted native views
    /// of the surface under it: each is captured, hidden and drawn as its snapshot under the overlay, and takes no input
    /// (<see cref="SkUiMauiContentView.SetCovered"/>); the others are live. Runs when a view shows or goes, the surface is laid out, and
    /// a sheet shown here starts or stops moving; a native view that moves checks itself (<see cref="Covers"/>).
    /// </summary>
    internal void UpdateCoverage()
    {
        _coverage.Clear();
        for (var i = 0; i < _shown.Count; i++)
        {
            _coverageScratch.Clear();
            _shown[i].AddOverlayCoverage(_coverageScratch);
            foreach (var rect in _coverageScratch)
                _coverage.Add((i, rect));
        }
        var covering = _coverage.Count > 0;
        if (covering != _covering)
        {
            _covering = covering;
            CoveringCount += covering ? 1 : -1;
        }
        else if (!covering)
        {
            return; // nothing was covered, nor is now
        }
        // Each host checks itself, as when it moves (on a surface that shows no native views, none is covered).
        if (SkiaParent is not SkUiView { NativeHosts: { Count: > 0 } hosts })
            return;
        using var snapshot = new SkUiListSnapshot<SkUiMauiContentView>(hosts);
        foreach (var host in snapshot.Span)
            host.UpdateCovered();
    }

    /// <summary>
    /// Whether a view shown here above <paramref name="host"/>'s own layer (the page, or the sheet it is in) covers part of what shows of
    /// it (its frame within the viewports around it).
    /// </summary>
    internal bool Covers(SkUiMauiContentView host)
    {
        if (_coverage.Count == 0)
            return false;
        var visible = host.ComputeRootRelativeFrame().Intersect(host.ComputeRootRelativeClip());
        if (visible.Width <= 0 || visible.Height <= 0)
            return false;
        var layer = LayerOf(host);
        foreach (var (index, rect) in _coverage)
        {
            if (index > layer && rect.IntersectsWith(visible))
                return true;
        }
        return false;
    }

    /// <summary>The place in <see cref="Shown"/> of the view <paramref name="view"/> is in (-1: the surface's own content).</summary>
    private int LayerOf(SkUiView view)
    {
        for (var node = view.Parent; node is not null && !ReferenceEquals(node, SkiaParent); node = node.Parent)
        {
            if (node is SkUiView ancestor && _shown.IndexOf(ancestor) is var index and >= 0)
                return index;
        }
        return -1;
    }

    #endregion

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren => _views;

    /// <inheritdoc />
    internal override void AddRenderChildren(List<Rendering.ISkUiRenderable> children)
    {
        foreach (var view in _shown)
            children.Add(view);
    }

    /// <inheritdoc />
    /// <remarks>Its own views only: a look change reaches the sheets drawn here through their layouts.</remarks>
    internal override void AddLookChildren(List<Rendering.ISkUiRenderable> children)
    {
        foreach (var view in _views)
            children.Add(view);
    }

    /// <summary>
    /// The surface was laid out: the sheets drawn here take their place again, where their layouts are now (a layout around one moved),
    /// and the window's insets that reach them there.
    /// </summary>
    internal void ReplaceHoisted()
    {
        if (_shown.Count == _views.Count)
            return;
        using var snapshot = new SkUiListSnapshot<SkUiView>(_shown); // a sheet laid out again may open, and the app's handler show or close another
        foreach (var view in snapshot.Span)
        {
            if (ReferenceEquals(view.SkiaParent, this) || !_shown.Contains(view))
                continue;
            view.InvalidateRender(SkUiRenderDirty.Props);
            (view as ISkUiSheetPane)?.SheetController.OnSurfaceArranged();
        }
    }

    /// <summary>
    /// <paramref name="scroller"/> scrolled: sheets drawn on the overlay layer whose layouts it scrolls move with them (their native views
    /// do as well), and so does what they cover.
    /// </summary>
    internal static void ReplaceHoistedIn(SkUiScrollView scroller)
    {
        if (HoistedCount == 0)
            return;
        SkUiView root = scroller;
        while (root.SkiaParent is { } parent)
            root = parent;
        if (root.OverlayIfAny is not { } overlay)
            return;
        var moved = false;
        foreach (var view in overlay._shown)
        {
            if (ReferenceEquals(view.SkiaParent, overlay) || !IsIn(view, scroller))
                continue;
            view.InvalidateRender(SkUiRenderDirty.Props);
            moved = true;
        }
        if (moved)
            overlay.UpdateCoverage();
    }

    private static bool IsIn(SkUiView view, SkUiView ancestor)
    {
        for (var node = view.SkiaParent; node is not null; node = node.SkiaParent)
            if (ReferenceEquals(node, ancestor))
                return true;
        return false;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Pinned to the root's own space at its origin: over the whole surface root, outside its children clip and its scrolling (a root
    /// that is a scroller draws its sheets where it shows, not where its content scrolled to).
    /// </remarks>
    internal override void OnGetRenderProps(ref Rendering.SkUiRenderProps props)
    {
        base.OnGetRenderProps(ref props);
        props.Pinned = true;
        props.X = 0;
        props.Y = 0;
    }

    /// <inheritdoc />
    internal override bool HitsSelfAt(Point local) => false;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        foreach (var view in _views)
            ((IView)view).Measure(widthConstraint, heightConstraint);
        return new Size(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        foreach (var view in _views)
        {
            ((IView)view).Measure(size.Width, size.Height);
            ((IView)view).Arrange(new Rect(0, 0, size.Width, size.Height));
        }
    }
}
