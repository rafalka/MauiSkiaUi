using System.Runtime.InteropServices;
using SkiaSharp;

namespace MauiSkiaUi.Rendering;

/// <summary>
/// UI-thread half of the pipeline: walks only dirty paths of the drawn tree, re-records pictures for nodes
/// whose content changed, snapshots composite-time properties, and packages the result as a
/// <see cref="SkUiRenderBatch"/> for the compositor. Offset / transform / opacity changes never re-record.
/// </summary>
internal sealed class SkUiRenderRecorder : IDisposable
{
    private readonly SKPictureRecorder _recorder = new();
    private readonly List<ISkUiRenderable> _scratch = [];

    /// <summary>Pictures recorded since creation (diagnostics / tests).</summary>
    internal int RecordedPictures { get; private set; }

    /// <summary>
    /// Records pending changes under <paramref name="root"/> into the empty <paramref name="batch"/>
    /// (<see cref="SkUiCompositor.RentBatch"/>); returns <c>false</c> when nothing changed (the batch stays empty).
    /// </summary>
    internal bool Sync(SkUiRenderBatch batch, ISkUiRenderable root, float rootWidth, float rootHeight, SKColor clearColor, bool forceRoot,
        bool keepsBottom = false)
    {
        SyncNode(root, isRoot: true, batch);
        if (!forceRoot && batch.Updates.Count == 0 && batch.Animations.Count == 0)
            return false;
        batch.Root = root.RenderState.Node;
        batch.RootWidth = rootWidth;
        batch.RootHeight = rootHeight;
        batch.ClearColor = clearColor;
        batch.KeepsBottom = keepsBottom;
        return true;
    }

    private void SyncNode(ISkUiRenderable node, bool isRoot, SkUiRenderBatch batch)
    {
        var state = node.RenderState;
        var dirty = state.Dirty;
        if (dirty == SkUiRenderDirty.None)
            return;
        // Clear before recording so invalidations raised while recording schedule a follow-up frame.
        state.Dirty = SkUiRenderDirty.None;
        SkUiRenderUpdate? update = null;

        if ((dirty & (SkUiRenderDirty.Props | SkUiRenderDirty.Content | SkUiRenderDirty.Adornment)) != 0 || !state.HasCommitted)
        {
            var props = SkUiRenderProps.Default;
            node.GetRenderProps(ref props);
            if (isRoot)
                props.X = props.Y = 0;
            var sizeChanged = !state.HasCommitted
                || props.Width != state.Committed.Width || props.Height != state.Committed.Height
                || props.Overflow != state.Committed.Overflow;
            // Exact: the same rectangle draws the same badge (its own changes mark Adornment).
            var adornmentMoved = !state.HasCommitted || props.AdornmentBounds != state.Committed.AdornmentBounds;
            if (!state.HasCommitted || props != state.Committed)
            {
                var explicitChanges = state.HasCommitted ? SkUiRenderProps.ChangedAnimatable(state.Committed, props) : 0;
                if (explicitChanges != 0 && state.ActiveAnimations is { Count: > 0 } active)
                    foreach (var animation in active)
                        // Only animations committed in earlier frames; ones queued with this frame start after it.
                        if ((animation.PropertyMask & explicitChanges) != 0 && animation.Target is not null)
                            animation.Supersede();
                update = batch.NewUpdate(state.Node);
                update.HasProps = true;
                update.Props = props;
                update.ExplicitAnimatable = explicitChanges;
                state.Committed = props;
                state.HasCommitted = true;
            }
            var content = (dirty & SkUiRenderDirty.Content) != 0 || sizeChanged;
            // The adornment records on its own changes, and when the content moved it (an image or text anchor, a new size);
            // a content change that leaves it in place (a press, a transition frame) keeps its picture.
            // One on its way out (a badge shrinking away: not drawn any more, but still with bounds) keeps it until it has none.
            var adornment = ((dirty & SkUiRenderDirty.Adornment) != 0 || sizeChanged || adornmentMoved) && (node.HasAdornment || props.AdornmentBounds.IsEmpty);
            if (content || adornment)
            {
                if (props.IsSkipped && !FadesIn(state, props) && !RecordsTransparent(node, props))
                {
                    // Nothing visible to record; keep the requests until the node can paint again.
                    state.Dirty |= (content ? SkUiRenderDirty.Content : SkUiRenderDirty.None)
                        | (adornment ? SkUiRenderDirty.Adornment : SkUiRenderDirty.None);
                }
                else
                {
                    update ??= batch.NewUpdate(state.Node);
                    if (content)
                    {
                        update.HasContent = true;
                        update.Before = Record(node, props.VisualBounds, Pass.Content);
                        update.After = node.HasOverlay ? Record(node, props.VisualBounds, Pass.Overlay) : null;
                    }
                    if (adornment)
                    {
                        update.HasAdornment = true;
                        update.Adornment = node.HasAdornment ? Record(node, props.VisualBounds, Pass.Adornment, props.AdornmentBounds) : null;
                    }
                }
            }
        }

        if (state.PendingScrollShift != SKPoint.Empty)
        {
            update ??= batch.NewUpdate(state.Node);
            update.ScrollShift = state.PendingScrollShift;
            state.PendingScrollShift = SKPoint.Empty;
        }

        if (state.PendingScrollCorrection != SKPoint.Empty)
        {
            update ??= batch.NewUpdate(state.Node);
            update.ScrollCorrection = state.PendingScrollCorrection;
            state.PendingScrollCorrection = SKPoint.Empty;
        }

        if ((dirty & SkUiRenderDirty.Children) != 0)
        {
            var start = _scratch.Count;
            node.GetRenderChildren(_scratch);
            var count = _scratch.Count - start;
            var committed = state.CommittedSources;
            var changed = committed.Length != count;
            for (var index = 0; !changed && index < count; index++)
                changed = !ReferenceEquals(committed[index], _scratch[start + index]);
            if (changed)
                state.CommittedSources = count == 0 ? [] : CollectionsMarshal.AsSpan(_scratch).Slice(start, count).ToArray();
            _scratch.RemoveRange(start, count);
            SkUiSkeletonScope.SyncChildren(node, state.CommittedSources, changed); // children take their place in a skeleton before they record
            // Child render nodes are replaced when a child is reset, so always resend identities on a children pass.
            var sources = state.CommittedSources;
            var nodes = new SkUiRenderNode[sources.Length];
            for (var index = 0; index < sources.Length; index++)
                nodes[index] = sources[index].RenderState.Node;
            update ??= batch.NewUpdate(state.Node);
            update.Children = nodes;
        }

        if (state.PendingAnimations is { Count: > 0 } pending)
        {
            foreach (var animation in pending)
            {
                if (animation.IsCancelled)
                    continue;
                animation.Target = state.Node;
                batch.Animations.Add(animation);
            }
            pending.Clear();
        }

        if (update is not null)
            batch.Updates.Add(update);

        foreach (var child in state.CommittedSources)
            SyncNode(child, isRoot: false, batch);
    }

    /// <summary>
    /// True when a node hidden only by <c>Opacity == 0</c> has an opacity animation queued or running: the render
    /// thread will make it visible without another UI sync, so its content must be recorded now.
    /// </summary>
    private static bool FadesIn(SkUiRenderState state, in SkUiRenderProps props)
    {
        if (!props.IsVisible || props.Width <= 0 || props.Height <= 0 || state.ActiveAnimations is not { Count: > 0 } active)
            return false;
        foreach (var animation in active)
            if (!animation.IsCancelled && (animation.PropertyMask & (1 << (int)SkUiRenderProperty.Opacity)) != 0)
                return true;
        return false;
    }

    /// <summary>A node hidden only by <c>Opacity == 0</c> that asks to be recorded ahead of being shown.</summary>
    private static bool RecordsTransparent(ISkUiRenderable node, in SkUiRenderProps props) =>
        props.IsVisible && props.Width > 0 && props.Height > 0 && node.RecordsWhenTransparent;

    private enum Pass : byte { Content, Overlay, Adornment }

    private SKPicture? Record(ISkUiRenderable node, SKRect cull, Pass pass, SKRect adornment = default)
    {
        var canvas = _recorder.BeginRecording(cull);
        using var scope = SkUiLookScope.Enter(node);
        switch (pass)
        {
            case Pass.Overlay: node.RecordOverlay(canvas); break;
            case Pass.Adornment: node.RecordAdornment(canvas, adornment); break;
            default: node.RecordContent(canvas); break;
        }
        var picture = _recorder.EndRecording();
        RecordedPictures++;
        if (picture.ApproximateOperationCount == 0)
        {
            picture.Dispose();
            return null;
        }
        return picture;
    }

    public void Dispose() => _recorder.Dispose();
}

/// <summary>
/// Immediate-mode paint of a live subtree onto any canvas (offscreen snapshots, tests, software fallbacks).
/// Mirrors <see cref="SkUiCompositor"/> composition order exactly, without retained pictures.
/// </summary>
internal static class SkUiImmediatePainter
{
    [ThreadStatic] private static SKPaint? _layerPaint;
    [ThreadStatic] private static SKPaint? _shadowPaint;
    [ThreadStatic] private static SKPaint? _drawablePaint;
    [ThreadStatic] private static SKRoundRect? _clipRoundRect;
    [ThreadStatic] private static SKRoundRect? _backdropRoundRect;
    [ThreadStatic] private static SKPoint[]? _backdropRadii;
    [ThreadStatic] private static SKMatrix _surface;
    [ThreadStatic] private static SKMatrix _space;
    [ThreadStatic] private static List<ISkUiRenderable>? _children;

    internal static void Paint(ISkUiRenderable node, SKCanvas canvas, bool applyOffset)
    {
        // The painted node stands for the surface: drawables are positioned from the canvas it is painted on.
        var (surface, space) = (_surface, _space);
        _surface = _space = canvas.TotalMatrix;
        try
        {
            Paint(node, canvas, applyOffset, pinned: null);
        }
        finally
        {
            (_surface, _space) = (surface, space);
        }
    }

    /// <summary>
    /// Paints <paramref name="node"/> when its <see cref="SkUiRenderProps.Pinned"/> matches <paramref name="pinned"/> (any
    /// when <c>null</c>); returns <c>true</c> when it was left out because it is pinned.
    /// </summary>
    private static bool Paint(ISkUiRenderable node, SKCanvas canvas, bool applyOffset, bool? pinned)
    {
        var props = SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        if (pinned is { } expected && props.Pinned != expected)
            return props.Pinned;
        if (!applyOffset)
            props.X = props.Y = 0;
        // Scroll-linked opacity and clip at the UI side's offsets, as the compositor draws them at the render thread's.
        var opacity = props.EffectiveOpacity;
        var clipped = props.TryGetLinkClip(out var clip);
        if (props.IsSkippedWhenDrawn || opacity <= 0 || (clipped && clip.IsEmpty))
            return false;
        var save = canvas.Save();
        try
        {
            var matrix = props.DrawnMatrix;
            canvas.Concat(in matrix);
            if (canvas.QuickReject(props.InkBounds))
                return false;
            if (opacity < 1)
            {
                var paint = _layerPaint ??= new SKPaint();
                paint.Color = SKColors.White.WithAlpha((byte)(255 * opacity));
                canvas.SaveLayer(props.LayerBounds, paint);
            }
            var roundRect = clipped ? _clipRoundRect ??= new SKRoundRect() : null;
            if (props.Shadow is { } shadow)
            {
                // The compositor rasterizes content shadows; drawn live they give the same pixels.
                var shadowPaint = _shadowPaint ??= new SKPaint();
                if (clipped && shadow.Outline is { } outline)
                {
                    // Cast by the clip's round rectangle where it cuts the outline; whole otherwise (as the compositor does).
                    if (clip.TryGetOutlineShadow(outline.Bounds, shadow.OutlineCornerRadius, out var rect, out var radius, out var hidden))
                    {
                        roundRect!.SetRect(rect, radius, radius);
                        SkUiShadowPainter.DrawRoundRect(canvas, shadow, roundRect, shadowPaint);
                    }
                    else if (!hidden)
                    {
                        SkUiShadowPainter.DrawOutline(canvas, shadow, shadowPaint);
                    }
                }
                else if (shadow.Outline is not null)
                {
                    SkUiShadowPainter.DrawOutline(canvas, shadow, shadowPaint);
                }
                else
                {
                    SkUiShadowPainter.DrawFromContent(canvas, shadow, shadowPaint, (node, props, clipped, clip), static (c, state) =>
                    {
                        var clipSave = c.Save();
                        if (state.clipped)
                            state.clip.Apply(c, _clipRoundRect!);
                        PaintBody(state.node, c, state.props);
                        c.RestoreToCount(clipSave);
                    });
                }
            }
            if (clipped)
                clip.Apply(canvas, roundRect!);
            var space = _space;
            if (props.DrawableSpace)
                _space = canvas.TotalMatrix;
            PaintBody(node, canvas, props);
            _space = space;
            if (node.HasAdornment)
                using (SkUiLookScope.Enter(node))
                    node.RecordAdornment(canvas, props.AdornmentBounds); // outside the node's clips, inside its transform and opacity
            return false;
        }
        finally
        {
            canvas.RestoreToCount(save);
        }
    }

    /// <summary>The node in its own coordinates, inside its clips: content, children, overlay (the compositor's <c>DrawBody</c>).</summary>
    private static void PaintBody(ISkUiRenderable node, SKCanvas canvas, in SkUiRenderProps props)
    {
        var save = canvas.Save();
        try
        {
            if (props.ClipToBounds)
                canvas.ClipRect(props.Bounds);
            if (props.ClipPath is { } clipPath)
                canvas.ClipPath(clipPath, antialias: true);
            // A still picture does not blur what is behind it: the fill that stands in for the blur and its tint, as software surfaces draw.
            if (props.Backdrop is { } backdrop && SkUiBackdrop.FillWithoutBlur(backdrop) is { Alpha: > 0 } fill)
                SkUiBackdrop.Fill(canvas, props.Bounds, backdrop, fill, _backdropRoundRect ??= new SKRoundRect(), _backdropRadii ??= new SKPoint[4]);
            using (SkUiLookScope.Enter(node))
                node.RecordContent(canvas);
            var layer = props.ChildrenLayer ? canvas.SaveLayer(props.Bounds, null) : -1;
            PaintChildren(node, canvas, props);
            if (props.Drawable is { } drawable)
            {
                // A still frame: the drawable at time zero.
                var paint = _drawablePaint ??= new SKPaint();
                paint.Reset();
                paint.IsAntialias = true;
                drawable.Draw(canvas, new SkUiRenderDrawContext(props.Bounds, TimeSpan.Zero, in _surface, in _space, paint));
            }
            if (layer >= 0)
                canvas.RestoreToCount(layer);
            if (node.HasOverlay)
                node.RecordOverlay(canvas);
        }
        finally
        {
            canvas.RestoreToCount(save);
        }
    }

    /// <summary>The node's children, inside its children clip and transform; pinned ones above, outside the children clip.</summary>
    private static void PaintChildren(ISkUiRenderable node, SKCanvas canvas, in SkUiRenderProps props)
    {
        var children = _children ??= [];
        var start = children.Count;
        node.GetRenderChildren(children);
        var end = children.Count;
        if (end == start)
            return;
        var childSave = canvas.Save();
        if (!props.ChildrenClipRect.IsEmpty)
            canvas.ClipRect(props.ChildrenClipRect);
        if (props.ChildrenClipPath is { } path)
            canvas.ClipPath(path, antialias: true);
        try
        {
            // Unpinned children in the children space, then pinned ones (in local coordinates, outside the
            // children clip) above them.
            props.TransformChildren(canvas);
            var pinned = false;
            for (var index = start; index < end; index++)
                pinned |= Paint(children[index], canvas, applyOffset: true, pinned: false);
            canvas.RestoreToCount(childSave);
            if (pinned)
                for (var index = start; index < end; index++)
                    Paint(children[index], canvas, applyOffset: true, pinned: true);
        }
        finally
        {
            canvas.RestoreToCount(childSave);
            children.RemoveRange(start, end - start);
        }
    }
}
