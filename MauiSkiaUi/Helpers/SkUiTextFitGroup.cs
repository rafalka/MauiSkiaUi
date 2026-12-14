namespace MauiSkiaUi;

/// <summary>
/// Labels that shrink their text to fit (<c>ShrinkToFit</c>) drawn at one size: each fits as it would alone, and every member
/// draws at the smallest scale among them, as a row of buttons whose captions shrink together. Create one and share it as the
/// labels' <c>FitGroup</c> (<see cref="SkUiLabel.FitGroup"/>, <see cref="Core.SkUiCoreLabel.FitGroup"/>; buttons are labels).
/// </summary>
/// <remarks>
/// Only shrinking takes part: a label that grows (<c>GrowToFill</c>) or only tightens keeps its own fit, and one without
/// <c>ShrinkToFit</c> neither counts nor follows. Fitted text is laid out at its own fit and drawn with a canvas scale, so a change
/// of the group's scale records the members again and lays nothing out; a member's lines stay where its own fit broke them.
/// A member counts while it is shown (it and its ancestors visible, on a drawn surface), laid out and has text. Members are held weakly: a label the app lets go of
/// leaves the group by itself. Use it on the UI thread.
/// </remarks>
public sealed class SkUiTextFitGroup
{
    /// <summary>Groups a member's text or visibility changed in, settled before the next frame records (per UI thread).</summary>
    [ThreadStatic] private static List<SkUiTextFitGroup>? _stale;

    /// <summary>Groups that have had members on this thread, held weakly: a visibility change anywhere marks them stale.</summary>
    [ThreadStatic] private static List<WeakReference<SkUiTextFitGroup>>? _groups;

    private readonly List<Member> _members = [];
    private float _scale = 1;
    private bool _dirty;
    private bool _queued;

    /// <summary>The scale the members draw at: the smallest their own fits shrink to (1: none shrinks).</summary>
    public double Scale
    {
        get
        {
            Settle(null);
            return _scale;
        }
    }

    /// <summary>How many members are alive (tests).</summary>
    internal int Count
    {
        get
        {
            _members.RemoveAll(static member => !member.Node.TryGetTarget(out _));
            return _members.Count;
        }
    }

    /// <summary>A label joined: the scale is worked out again, and the others record again when it changes.</summary>
    internal void Add(ISkUiTextFitMember member)
    {
        if (_members.Count == 0)
            Register();
        _members.Add(new Member(new WeakReference<ISkUiTextFitMember>(member)));
        _dirty = true;
        Settle(member);
    }

    /// <summary>A label left (its <c>FitGroup</c> changed).</summary>
    internal void Remove(ISkUiTextFitMember member)
    {
        _members.RemoveAll(entry => !entry.Node.TryGetTarget(out var node) || ReferenceEquals(node, member));
        _dirty = true;
        Settle(member);
    }

    /// <summary>A member's text, style or visibility changed: the scale is settled again after the next layout, before recording.</summary>
    internal void MarkStale()
    {
        _dirty = true;
        if (_queued)
            return;
        _queued = true;
        (_stale ??= []).Add(this);
    }

    private void Register()
    {
        var groups = _groups ??= [];
        groups.RemoveAll(static entry => !entry.TryGetTarget(out _));
        foreach (var entry in groups)
            if (entry.TryGetTarget(out var group) && ReferenceEquals(group, this))
                return;
        groups.Add(new WeakReference<SkUiTextFitGroup>(this));
    }

    /// <summary>
    /// A view's or node's <c>IsVisible</c> changed: a member under it may be shown or hidden now, so every group is settled
    /// again before the next frame records. Free while no group has had members.
    /// </summary>
    internal static void VisibilityChanged()
    {
        if (_groups is not { Count: > 0 } groups)
            return;
        foreach (var entry in groups)
            if (entry.TryGetTarget(out var group) && group._members.Count > 0)
                group.MarkStale();
    }

    /// <summary>
    /// Settles the groups marked stale (<see cref="MarkStale"/>) once the frame is laid out and before it records, so a member
    /// whose text changed and the members it rescales all record at the new scale in the same frame.
    /// </summary>
    internal static void SettleStale()
    {
        if (_stale is not { Count: > 0 } stale)
            return;
        // Settling may mark more (a member's draw state); those wait for the next frame.
        var groups = stale.ToArray();
        stale.Clear();
        foreach (var group in groups)
        {
            group._queued = false;
            group.Settle(null);
        }
    }

    /// <summary>
    /// The scale <paramref name="member"/> draws at now: its own fit is checked first (it changes with its text, style and size),
    /// so a change there settles the group and records the other members again.
    /// </summary>
    internal float ScaleFor(ISkUiTextFitMember member)
    {
        foreach (var entry in _members)
        {
            if (!entry.Node.TryGetTarget(out var node) || !ReferenceEquals(node, member))
                continue;
            var own = member.OwnFitScale();
            if (own != entry.Last) // exact: any change of the member's own fit
            {
                entry.Last = own;
                _dirty = true;
            }
            break;
        }
        Settle(member);
        return _scale;
    }

    /// <summary>
    /// Works the scale out again when a member changed: every live member's own fit, the smallest wins; when that moves, the members other than <paramref name="caller"/> (which is drawing) record again.
    /// </summary>
    private void Settle(ISkUiTextFitMember? caller)
    {
        if (!_dirty)
            return;
        _dirty = false;
        var scale = 1f;
        for (var index = _members.Count - 1; index >= 0; index--)
        {
            var entry = _members[index];
            if (!entry.Node.TryGetTarget(out var node))
            {
                _members.RemoveAt(index);
                continue;
            }
            entry.Last = node.OwnFitScale(); // cached fits: cheap
            scale = Math.Min(scale, entry.Last);
        }
        if (scale == _scale) // exact: unchanged, nothing to record again
            return;
        _scale = scale;
        foreach (var entry in _members)
            if (entry.Node.TryGetTarget(out var node) && !ReferenceEquals(node, caller))
                node.GroupScaleChanged();
    }

    private sealed class Member(WeakReference<ISkUiTextFitMember> node)
    {
        public WeakReference<ISkUiTextFitMember> Node { get; } = node;

        /// <summary>The member's own fit scale when last asked (1: not shrunk or not counted).</summary>
        public float Last { get; set; } = 1;
    }
}

/// <summary>A label in an <see cref="SkUiTextFitGroup"/>, on either layer.</summary>
internal interface ISkUiTextFitMember
{
    /// <summary>The scale the label's own fit shrinks its text to; 1 when it is not shrunk, shrinks nothing, or does not count now.</summary>
    float OwnFitScale();

    /// <summary>The group's scale changed: the label records again.</summary>
    void GroupScaleChanged();
}
