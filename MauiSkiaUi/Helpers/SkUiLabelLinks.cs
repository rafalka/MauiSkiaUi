using System.Collections.Specialized;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// The links of a label (tappable spans, HTML links) as elements of their own for screen readers: which spans make one link, what it
/// is read as, and its element id. Filled by the label (both layers) when a semantics tree is built and when a link is activated:
/// <see cref="Begin"/>, then <see cref="Add"/> for each tappable span in order. Ids stay while a link stays, also when the text around it
/// changes, so the reader keeps its place, and a link that went away is not found by its old id.
/// </summary>
/// <param name="changed">Called when a watched span may have become a link or stopped being one (<see cref="Watch"/>).</param>
internal sealed class SkUiLabelLinks(Action changed)
{
    /// <summary>One link: the spans <paramref name="Start"/> to <paramref name="Start"/> + <paramref name="Count"/> - 1.</summary>
    /// <param name="Id">Element id, also its part index (<see cref="SkUiSemanticsPart.Index"/>).</param>
    /// <param name="Start">Its first span.</param>
    /// <param name="Count">How many spans it has.</param>
    /// <param name="Text">What it is read as.</param>
    /// <param name="Target">What tells it from other links: an <c>href</c>, a span's link target.</param>
    /// <param name="Span">The span itself when it has no target; weak, so a list not read again keeps no removed span.</param>
    internal readonly record struct Link(int Id, int Start, int Count, string Text, string? Target, WeakReference<object>? Span);

    private List<Link> _links = [];
    private List<Link> _previous = [];

    /// <summary>The links, in text order.</summary>
    internal IReadOnlyList<Link> Links => _links;

    /// <summary>Starts over; links added again keep their ids.</summary>
    internal void Begin()
    {
        (_links, _previous) = (_previous, _links);
        _links.Clear();
    }

    /// <summary>
    /// Adds the tappable span at <paramref name="index"/>: part of the link before it when that ends right there and has the same
    /// <paramref name="target"/>, else a link of its own.
    /// </summary>
    internal void Add(int index, string? target, object? span, string? text)
    {
        if (target is not null && _links.Count > 0 && _links[^1] is var last && last.Start + last.Count == index && last.Target == target)
        {
            _links[^1] = last with { Count = last.Count + 1, Text = last.Text + text };
            return;
        }
        var reference = target is null && span is not null ? new WeakReference<object>(span) : null;
        _links.Add(new Link(TakeId(target, span), index, 1, text ?? string.Empty, target, reference));
    }

    /// <summary>The id this link had before (the first not taken yet among links with the same target), or a new one.</summary>
    private int TakeId(string? target, object? span)
    {
        for (var index = 0; index < _previous.Count; index++)
        {
            var previous = _previous[index];
            if (target is not null ? previous.Target != target : previous.Span?.TryGetTarget(out var known) != true || !ReferenceEquals(known, span))
                continue;
            _previous.RemoveAt(index);
            return previous.Id;
        }
        return SkUiSemanticsTree.NewId();
    }

    private List<INotifyCollectionChanged>? _watched;
    private NotifyCollectionChangedEventHandler? _tapsChanged;

    /// <summary>
    /// Listens to the recognizers of <paramref name="spans"/>, and to no others any more: one added or removed makes the span a link or
    /// not, and nothing else says so, as nothing is drawn differently. (A Core span tells its label.)
    /// </summary>
    internal void Watch(IList<Span>? spans)
    {
        if (IsWatched(spans))
            return;
        _tapsChanged ??= (_, _) => changed();
        foreach (var taps in _watched ?? [])
            taps.CollectionChanged -= _tapsChanged;
        _watched = null;
        foreach (var span in spans ?? [])
            if (span.GestureRecognizers is INotifyCollectionChanged taps)
            {
                taps.CollectionChanged += _tapsChanged;
                (_watched ??= []).Add(taps);
            }
    }

    private bool IsWatched(IList<Span>? spans)
    {
        var count = spans?.Count ?? 0;
        if (count != (_watched?.Count ?? 0))
            return false;
        for (var index = 0; index < count; index++)
            if (!ReferenceEquals(_watched![index], spans![index].GestureRecognizers))
                return false;
        return true;
    }

    /// <summary>The link with <paramref name="id"/>, or <c>null</c>.</summary>
    internal Link? Find(int id)
    {
        foreach (var link in _links)
            if (link.Id == id)
                return link;
        return null;
    }

    /// <summary>
    /// The spans drawn pressed while <paramref name="span"/> is: those of its link on either side of it, up to one that
    /// <paramref name="showsPress"/> says shows no press; it alone when it is in no link (none for -1).
    /// </summary>
    internal static (int First, int Count) PressedSpans(SkUiLabelLinks? links, int span, Func<int, bool> showsPress)
    {
        if (span < 0)
            return default;
        foreach (var link in links?._links ?? [])
        {
            if (span < link.Start || span >= link.Start + link.Count)
                continue;
            var (first, end) = (span, span + 1);
            while (first > link.Start && showsPress(first - 1))
                first--;
            while (end < link.Start + link.Count && showsPress(end))
                end++;
            return (first, end - first);
        }
        return (span, 1);
    }

    /// <summary>
    /// What a label with these links and <paramref name="text"/> is read as: the text, or the links' names when there is none to read
    /// (a row of icons), as a label without a name would be no element and its links with it.
    /// </summary>
    internal string? LabelText(string? text) => !string.IsNullOrWhiteSpace(text)
        ? text
        : string.Join(", ", _links.Select(link => NameOf(link)).Where(name => name.Length > 0));

    /// <summary>What <paramref name="link"/> is read as: its text, for an icon without one its target (as browsers do), or nothing.</summary>
    private static string NameOf(in Link link) => (!string.IsNullOrWhiteSpace(link.Text) ? link.Text : link.Target ?? string.Empty).Trim();

    /// <summary>
    /// Reports <paramref name="link"/> as an element drawn in <paramref name="boxes"/>, one per line it runs on. Not one that is cut off
    /// (no boxes), nor one with nothing to read.
    /// </summary>
    internal static void AddPart(SkUiSemanticsInfo info, in Link link, int ordinal, List<SKRect> boxes)
    {
        if (boxes.Count == 0 || NameOf(link) is not { Length: > 0 } name)
            return;
        var lines = new Rect[boxes.Count];
        for (var index = 0; index < lines.Length; index++)
            lines[index] = new Rect(boxes[index].Left, boxes[index].Top, boxes[index].Width, boxes[index].Height);
        var bounds = lines[0];
        foreach (var line in lines)
            bounds = bounds.Union(line);
        info.AddPart(new SkUiSemanticsPart(link.Id, link.Id, bounds, name, "_Link" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Role: SkUiSemanticsRole.Link, Lines: lines.Length > 1 ? lines : null));
    }
}
