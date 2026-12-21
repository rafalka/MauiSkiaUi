using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>A label of either layer whose links take keyboard focus (<see cref="SkUiLinkFocus"/>).</summary>
internal interface ISkUiLinkFocusOwner
{
    /// <summary>The links of the text as it is now (read again, ids kept); <c>null</c>: none.</summary>
    SkUiLabelLinks? ReadLinks();

    /// <summary>Adds the box of each line <paramref name="link"/> is drawn on, in the label's coordinates; none for one cut off.</summary>
    void AddLinkBoxes(List<SKRect> boxes, in SkUiLabelLinks.Link link);

    /// <summary>Whether the label is a stop itself, before its links (a tap of its own).</summary>
    bool TakesFocusItself { get; }

    /// <summary>The focused link, or whether its ring shows, changed: the label draws its rings again.</summary>
    void OnLinkFocusChanged();
}

/// <summary>
/// Keyboard focus on a label's links (both layers): each link drawn (not cut off by truncation) is a Tab stop, after the label itself
/// when it has a tap of its own. The focused link is kept by its element id (<see cref="SkUiLabelLinks.Link.Id"/>), so it stays as the
/// text around it changes; when it goes, the link at its place takes focus. The ring is drawn around each line box of the focused link.
/// </summary>
internal sealed class SkUiLinkFocus(ISkUiLinkFocusOwner owner)
{
    /// <summary>How far a link's ring is drawn outside its line boxes, DIPs: the look draws the ring inside the bounds it is given.</summary>
    private const float RingOutset = 3;

    /// <summary>Corner radius of a link's ring.</summary>
    private const double RingCornerRadius = 4;

    // The stops in order (0: the label itself, else link ids); rebuilt on each use, as the text may have changed.
    private readonly List<int> _stops = [];
    private readonly List<SKRect> _boxes = [];
    private int _id; // the focused link's id; 0: the label itself (or none yet)
    private int _ordinal; // its place among the stops: where focus stays when it goes
    private bool _stale;

    /// <summary>The focused link's element id; 0: the label itself.</summary>
    internal int FocusedId => _id;

    /// <summary>Whether the label has keyboard focus.</summary>
    internal bool IsFocused { get; private set; }

    /// <summary>Whether the label's focus came from the keyboard (its ring shows).</summary>
    internal bool IsRingVisible { get; private set; }

    /// <summary>Whether a ring is drawn around the focused link.</summary>
    internal bool DrawsRing => IsFocused && IsRingVisible && _id != 0;

    /// <summary>Whether the label shows the whole label's ring: focused from the keyboard on itself, not on a link.</summary>
    internal bool ShowsLabelRing => IsFocused && IsRingVisible && _id == 0;

    /// <summary>Whether any link is a stop now.</summary>
    internal bool HasLinkStops()
    {
        var any = BuildStops(self: false);
        _stops.Clear();
        return any;
    }

    /// <summary>The text changed: the focused link is looked for again after the next frame (<see cref="Sync"/>).</summary>
    internal void MarkStale() => _stale = IsFocused;

    /// <summary>Focus came or went (<paramref name="ringVisible"/>: from the keyboard); a label that is no stop itself focuses a link.</summary>
    internal void OnKeyboardFocusChanged(bool focused, bool ringVisible)
    {
        IsFocused = focused;
        IsRingVisible = ringVisible;
        _stale = false;
        if (focused)
            Resolve();
        owner.OnLinkFocusChanged();
    }

    /// <summary>Tab (<paramref name="forward"/>) reaches the label: its first stop, or with Shift+Tab its last.</summary>
    internal void OnTabEntered(bool forward)
    {
        if (BuildStops(owner.TakesFocusItself))
            Set(forward ? 0 : _stops.Count - 1);
        _stops.Clear();
    }

    /// <summary>Moves to the next or previous stop; <c>false</c> past either end (focus leaves the label).</summary>
    internal bool Move(bool forward)
    {
        var next = Step(forward);
        if (next >= 0)
            Set(next);
        _stops.Clear();
        return next >= 0;
    }

    /// <summary>Whether <see cref="Move"/> would move.</summary>
    internal bool CanMove(bool forward)
    {
        var next = Step(forward);
        _stops.Clear();
        return next >= 0;
    }

    /// <summary>Focuses the link with element id <paramref name="id"/>; <c>false</c> when it is no stop.</summary>
    internal bool Focus(int id)
    {
        BuildStops(owner.TakesFocusItself);
        var index = id == 0 ? -1 : _stops.IndexOf(id);
        if (index >= 0)
            Set(index);
        _stops.Clear();
        return index >= 0;
    }

    /// <summary>
    /// A press on the span at <paramref name="span"/>: its link becomes the focused one, the one Tab goes on from (as in browsers).
    /// Returns whether that changed it.
    /// </summary>
    internal bool OnPressed(int span) => LinkOf(span) is not 0 and var link && link != _id && Focus(link);

    /// <summary>The id of the link the span at <paramref name="span"/> is part of; 0: none.</summary>
    internal int LinkOf(int span)
    {
        if (span < 0 || owner.ReadLinks() is not { } links)
            return 0;
        foreach (var link in links.Links)
            if (span >= link.Start && span < link.Start + link.Count)
                return link.Id;
        return 0;
    }

    /// <summary>After a frame: when the text changed while focused, the focused link is found again. Returns whether it changed.</summary>
    internal bool Sync()
    {
        if (!_stale)
            return false;
        _stale = false;
        var before = _id;
        Resolve();
        if (before == _id)
            return false;
        owner.OnLinkFocusChanged();
        return true;
    }

    /// <summary>Where the focused link is drawn (the union of its line boxes, label coordinates); <c>null</c> for the label itself.</summary>
    internal Rect? FocusedBounds()
    {
        if (!AddFocusedBoxes())
            return null;
        var bounds = _boxes[0];
        foreach (var box in _boxes)
            bounds.Union(box);
        _boxes.Clear();
        return new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
    }

    /// <summary>Draws the look's focus ring around each line box of the focused link, inside the label's <paramref name="bounds"/>.</summary>
    internal void DrawRing(SKCanvas canvas, SKRect bounds)
    {
        if (!AddFocusedBoxes())
            return;
        var look = SkUiLook.Current;
        foreach (var box in _boxes)
        {
            var ring = box;
            ring.Inflate(RingOutset, RingOutset);
            if (ring.IntersectsWith(bounds))
            {
                ring.Intersect(bounds);
                look.DrawFocusRing(canvas, SkUiFocusRingPaint.For(ring, new CornerRadius(RingCornerRadius)));
            }
        }
        _boxes.Clear();
    }

    /// <summary>Fills <see cref="_boxes"/> with the focused link's line boxes; <c>false</c> (empty) for none.</summary>
    private bool AddFocusedBoxes()
    {
        _boxes.Clear();
        if (_id == 0 || owner.ReadLinks()?.Find(_id) is not { } link)
            return false;
        owner.AddLinkBoxes(_boxes, link);
        return _boxes.Count > 0;
    }

    /// <summary>
    /// Keeps the focused stop valid: the same link where it still is a stop, else the one at its place (the last when fewer are left);
    /// a label that is no stop itself has a link focused. With no stops left, the label itself (it then loses focus: no longer a stop).
    /// </summary>
    private void Resolve()
    {
        if (!BuildStops(owner.TakesFocusItself))
        {
            _id = 0;
            _ordinal = 0;
            return;
        }
        var index = _stops.IndexOf(_id);
        Set(index >= 0 ? index : Math.Min(_ordinal, _stops.Count - 1), notify: false);
        _stops.Clear();
    }

    /// <summary>The index in <see cref="_stops"/> (built here) of the stop after (<paramref name="forward"/>) or before the focused one; -1: none.</summary>
    private int Step(bool forward)
    {
        if (!BuildStops(owner.TakesFocusItself))
            return -1;
        var index = _stops.IndexOf(_id);
        // The focused link went since the last frame: the stop at its place comes next going forward.
        var next = index >= 0 ? index + (forward ? 1 : -1) : forward ? _ordinal : _ordinal - 1;
        return next >= 0 && next < _stops.Count ? next : -1;
    }

    private void Set(int index, bool notify = true)
    {
        _ordinal = index;
        var id = _stops[index];
        if (id == _id)
            return;
        _id = id;
        if (notify && IsFocused) // the ring is drawn only while focused
            owner.OnLinkFocusChanged();
    }

    /// <summary>Fills <see cref="_stops"/>: the label itself first (<paramref name="self"/>), then every link drawn. Returns whether any.</summary>
    private bool BuildStops(bool self)
    {
        _stops.Clear();
        if (self)
            _stops.Add(0);
        if (owner.ReadLinks() is { } links)
            foreach (var link in links.Links)
            {
                _boxes.Clear();
                owner.AddLinkBoxes(_boxes, link);
                if (_boxes.Count > 0)
                    _stops.Add(link.Id);
            }
        _boxes.Clear();
        return _stops.Count > 0;
    }
}
