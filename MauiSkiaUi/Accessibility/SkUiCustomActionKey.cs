namespace MauiSkiaUi;

/// <summary>
/// Which of an element's named actions a screen reader's user chose. Not its position: the list may have changed since it was
/// shown (a command that cannot execute any more takes its action out), and a position would then run another action.
/// </summary>
/// <param name="Label">What the action was read as.</param>
/// <param name="Occurrence">Which of the actions read the same it is (0: the first).</param>
/// <param name="Count">How many read the same: with another number now, which one was meant is not known.</param>
internal readonly record struct SkUiCustomActionKey(string Label, int Occurrence, int Count)
{
    /// <summary>The key of the action at <paramref name="index"/> of <paramref name="labels"/>.</summary>
    public static SkUiCustomActionKey Of(ReadOnlySpan<string> labels, int index) =>
        new(labels[index], labels[..index].Count(labels[index]), labels.Count(labels[index]));

    /// <summary>Where the action is in <paramref name="labels"/> now; -1: not offered any more, or no longer told apart.</summary>
    public int IndexIn(ReadOnlySpan<string> labels)
    {
        if (labels.Count(Label) != Count)
            return -1;
        for (int index = 0, occurrence = 0; index < labels.Length; index++)
            if (labels[index] == Label && occurrence++ == Occurrence)
                return index;
        return -1;
    }
}

/// <summary>
/// Numbers for named actions where the platform hands back only a number (Android's action ids): the same action keeps its
/// number, and a number never comes to mean another action. The oldest are forgotten past <see cref="Capacity"/> (labels made
/// from data), after which choosing one does nothing.
/// </summary>
internal sealed class SkUiCustomActionIds
{
    internal const int Capacity = 1024;

    private readonly Dictionary<SkUiCustomActionKey, int> _ids = [];
    private readonly Queue<SkUiCustomActionKey> _keys = [];
    private int _next;

    /// <summary>The number of <paramref name="key"/>, from 0 up.</summary>
    public int IdOf(SkUiCustomActionKey key)
    {
        if (_ids.TryGetValue(key, out var id))
            return id;
        if (_keys.Count == Capacity)
            _ids.Remove(_keys.Dequeue());
        _keys.Enqueue(key);
        return _ids[key] = _next++;
    }

    /// <summary>The action numbered <paramref name="id"/>; <c>null</c>: none, or forgotten.</summary>
    public SkUiCustomActionKey? KeyOf(int id)
    {
        foreach (var (key, number) in _ids)
            if (number == id)
                return key;
        return null;
    }
}
