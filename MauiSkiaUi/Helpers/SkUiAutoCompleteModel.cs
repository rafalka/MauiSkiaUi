using System.Collections;
using System.Diagnostics;
using System.Globalization;

namespace MauiSkiaUi;

/// <summary>A suggestion: the item, its display text, and the part of that text that matched what was typed (length 0: none).</summary>
internal readonly record struct SkUiAutoCompleteSuggestion(object Item, string Text, int MatchStart, int MatchLength);

/// <summary>
/// What an autocomplete suggests, on either layer: the items of a list filtered by the typed text (at once), or a provider's
/// answer, asked for after a debounce, each query cancelling the one before it and an answer to an older query dropped. Results
/// are applied on the thread that queried (the UI thread: the provider's continuation comes back to its synchronization context),
/// and <c>changed</c> runs after each.
/// </summary>
internal sealed class SkUiAutoCompleteModel(Action changed, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>How text matches: ignoring case and accents ("zurich" finds "Zürich"), as a picker's search.</summary>
    private const CompareOptions MatchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private CancellationTokenSource? _pending;
    // Bumped by each query and cancellation: an answer for an older one is dropped.
    private int _version;

    public IEnumerable? Items;
    public Func<object?, string> Display = DefaultDisplay;
    public SkUiAutoCompleteFilterMode FilterMode;
    public Func<object, string, bool>? Filter;
    public Func<string, CancellationToken, Task<IReadOnlyList<object>>>? Provider;
    public int MinimumPrefixLength = 1;
    public int DebounceMilliseconds = 150;
    public int MaxSuggestions = 8;

    /// <summary>The current suggestions (empty: none).</summary>
    public IReadOnlyList<SkUiAutoCompleteSuggestion> Suggestions { get; private set; } = [];

    /// <summary>Whether a provider's answer is awaited.</summary>
    public bool IsQuerying => _pending is not null;

    /// <summary>The text of an item: its <c>ToString()</c>, empty for <c>null</c>.</summary>
    public static string DefaultDisplay(object? item) => item?.ToString() ?? string.Empty;

    /// <summary>
    /// Suggests for <paramref name="text"/>: nothing while it is shorter than <see cref="MinimumPrefixLength"/> (unless
    /// <paramref name="force"/>: Down, or the app opening the list); else the list's matches at once, or the provider's answer later.
    /// </summary>
    public void Query(string? text, bool force = false)
    {
        Cancel();
        var phrase = (text ?? string.Empty).TrimStart();
        if (!force && phrase.Length < MinimumPrefixLength)
        {
            Apply([]);
            return;
        }
        if (Provider is { } provider)
            _ = AskAsync(provider, phrase);
        else
            Apply(FilterItems(Items, phrase, FilterMode, Filter, Display, MaxSuggestions));
    }

    /// <summary>Cancels a provider's pending answer, so it is not applied.</summary>
    public void Cancel()
    {
        _version++;
        if (_pending is not { } pending)
            return;
        _pending = null;
        pending.Cancel();
        pending.Dispose();
    }

    /// <summary>Cancels what is pending and forgets the suggestions (the list closed), without <c>changed</c>.</summary>
    public void Clear()
    {
        Cancel();
        Suggestions = [];
    }

    private async Task AskAsync(Func<string, CancellationToken, Task<IReadOnlyList<object>>> provider, string phrase)
    {
        var source = _pending = new CancellationTokenSource();
        var token = source.Token;
        var version = _version;
        try
        {
            if (DebounceMilliseconds > 0)
                await _delay(TimeSpan.FromMilliseconds(DebounceMilliseconds), token);
            if (version != _version)
                return;
            var answer = await provider(phrase, token);
            if (version != _version)
                return;
            Done(source);
            Apply(FromAnswer(answer, phrase, Display, MaxSuggestions));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer query or the list closing cancelled it.
        }
        catch (Exception exception)
        {
            if (version != _version)
                return;
            Trace.WriteLine($"SkiaUi: an autocomplete's suggestions provider failed: {exception.Message}");
            Done(source);
            Apply([]);
        }
    }

    private void Done(CancellationTokenSource source)
    {
        if (!ReferenceEquals(_pending, source))
            return;
        _pending = null;
        source.Dispose();
    }

    private void Apply(IReadOnlyList<SkUiAutoCompleteSuggestion> suggestions)
    {
        Suggestions = suggestions;
        changed();
    }

    /// <summary>
    /// The items of <paramref name="items"/> that match <paramref name="phrase"/> by <paramref name="mode"/>, in their order, at most
    /// <paramref name="max"/>; each with the part of its text that matched (for <see cref="SkUiAutoCompleteFilterMode.Custom"/>: where
    /// the text contains the phrase, if it does). Null items are skipped.
    /// </summary>
    public static IReadOnlyList<SkUiAutoCompleteSuggestion> FilterItems(IEnumerable? items, string phrase, SkUiAutoCompleteFilterMode mode,
        Func<object, string, bool>? filter, Func<object?, string> display, int max)
    {
        if (items is null || max <= 0 || (mode == SkUiAutoCompleteFilterMode.Custom && filter is null))
            return [];
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        var found = new List<SkUiAutoCompleteSuggestion>(Math.Min(max, 16));
        foreach (var item in items)
        {
            if (item is null)
                continue;
            var text = display(item);
            int start, length;
            switch (mode)
            {
                case SkUiAutoCompleteFilterMode.StartsWith:
                    if (!compare.IsPrefix(text, phrase, MatchOptions))
                        continue;
                    start = 0;
                    length = MatchedLength(compare, text, 0, phrase);
                    break;
                case SkUiAutoCompleteFilterMode.Contains:
                    start = compare.IndexOf(text, phrase, MatchOptions);
                    if (start < 0)
                        continue;
                    length = MatchedLength(compare, text, start, phrase);
                    break;
                default:
                    if (!filter!(item, phrase))
                        continue;
                    (start, length) = Match(compare, text, phrase);
                    break;
            }
            found.Add(new SkUiAutoCompleteSuggestion(item, text, start, length));
            if (found.Count >= max)
                break;
        }
        return found;
    }

    /// <summary>A provider's answer as suggestions: its first <paramref name="max"/> items (null ones skipped), with where each text contains the phrase.</summary>
    public static IReadOnlyList<SkUiAutoCompleteSuggestion> FromAnswer(IReadOnlyList<object>? answer, string phrase, Func<object?, string> display, int max)
    {
        if (answer is null || answer.Count == 0 || max <= 0)
            return [];
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        var found = new List<SkUiAutoCompleteSuggestion>(Math.Min(max, answer.Count));
        foreach (var item in answer)
        {
            if (item is null)
                continue;
            var text = display(item);
            var (start, length) = Match(compare, text, phrase);
            found.Add(new SkUiAutoCompleteSuggestion(item, text, start, length));
            if (found.Count >= max)
                break;
        }
        return found;
    }

    /// <summary>Where <paramref name="text"/> contains <paramref name="phrase"/>; (0, 0) when it does not or the phrase is empty.</summary>
    private static (int Start, int Length) Match(CompareInfo compare, string text, string phrase)
    {
        if (phrase.Length == 0)
            return (0, 0);
        var start = compare.IndexOf(text, phrase, MatchOptions);
        return start < 0 ? (0, 0) : (start, MatchedLength(compare, text, start, phrase));
    }

    /// <summary>
    /// How many characters of <paramref name="text"/> from <paramref name="start"/>, where <paramref name="phrase"/> was found, the
    /// match covers: the phrase's own length unless accents written as separate marks make it differ, and a mark after the match
    /// stays with its letter. The <see cref="CompareInfo"/> overloads that return the length throw on Apple platforms (hybrid
    /// globalization), so the length is found by comparing.
    /// </summary>
    internal static int MatchedLength(CompareInfo compare, string text, int start, string phrase)
    {
        var rest = text.AsSpan(start);
        var length = -1;
        if (phrase.Length <= rest.Length && compare.Compare(rest[..phrase.Length], phrase, MatchOptions) == 0)
            length = phrase.Length;
        else
            for (var candidate = 1; candidate <= rest.Length; candidate++)
                if (compare.Compare(rest[..candidate], phrase, MatchOptions) == 0)
                {
                    length = candidate;
                    break;
                }
        if (length < 0)
            return Math.Min(phrase.Length, rest.Length);
        while (length < rest.Length && CharUnicodeInfo.GetUnicodeCategory(rest[length]) == UnicodeCategory.NonSpacingMark)
            length++;
        return length;
    }

    /// <summary>The first item of <paramref name="items"/> whose text is <paramref name="text"/>, ignoring case and accents; <c>null</c>: none.</summary>
    public static object? ItemWithText(IEnumerable? items, string text, Func<object?, string> display)
    {
        if (items is null || text.Length == 0)
            return null;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        foreach (var item in items)
            if (item is not null && compare.Compare(display(item), text, MatchOptions) == 0)
                return item;
        return null;
    }
}
