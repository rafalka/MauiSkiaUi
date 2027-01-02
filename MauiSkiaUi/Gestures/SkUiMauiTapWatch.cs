using System.Collections.Specialized;

namespace MauiSkiaUi;

/// <summary>
/// Follows a drawn view's MAUI tap recognizers for what depends on them without a press or a redraw: the Activate action
/// screen readers were given and the view's keyboard focus. The recognizers are read anew at each press, so taps need none.
/// The view creates it when its semantics are read or it takes focus, and keeps it: it lives as long as the collection.
/// </summary>
internal sealed class SkUiMauiTapWatch
{
    private readonly IList<IGestureRecognizer> _recognizers;
    private readonly Action _changed;
    private readonly List<SkUiWeakListener<SkUiMauiTapWatch>> _taps = []; // weak: an app may share a recognizer that outlives the view

    /// <param name="recognizers">The view's <see cref="View.GestureRecognizers"/>.</param>
    /// <param name="changed">Called when one was added or removed, or takes other buttons or another number of taps.</param>
    internal SkUiMauiTapWatch(IList<IGestureRecognizer> recognizers, Action changed)
    {
        (_recognizers, _changed) = (recognizers, changed);
        if (recognizers is INotifyCollectionChanged collection)
            collection.CollectionChanged += (_, _) =>
            {
                Listen();
                _changed();
            };
        Listen();
    }

    private void Listen()
    {
        var count = 0;
        for (var index = 0; index < _recognizers.Count; index++)
        {
            if (_recognizers[index] is not TapGestureRecognizer tap)
                continue;
            if (count == _taps.Count)
                _taps.Add(new SkUiWeakListener<SkUiMauiTapWatch>(this, static (watch, change) =>
                {
                    if (change.PropertyName is nameof(TapGestureRecognizer.Buttons) or nameof(TapGestureRecognizer.NumberOfTapsRequired))
                        watch._changed();
                }));
            _taps[count++].Listen(tap);
        }
        for (var index = _taps.Count - 1; index >= count; index--)
        {
            _taps[index].Listen(null);
            _taps.RemoveAt(index);
        }
    }
}
