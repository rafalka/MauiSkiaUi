#if ANDROID
using System.Runtime.CompilerServices;
using Android.Views;
using Android.Widget;
using AView = Android.Views.View;

namespace MauiSkiaUi;

/// <summary>
/// Marks what a hosted native view has to read as reading stops (<c>ScreenReaderFocusable</c>), as drawn elements are, while a screen reader
/// runs: a native text or progress bar is a stop by itself only as a direct child of a scroller or with nothing focusable around it, and the
/// surface is focusable. <see cref="SkUiAccessibilityHelper"/> says when.
/// </summary>
internal sealed class SkUiHostedReadingStops(ViewGroup clip)
{
    // Weak: a view that left the hosted one is not kept. Only these marks are taken back, not one the app set.
    private readonly ConditionalWeakTable<AView, object> _marked = new();
    private bool _isMarking;
    private bool _isUpdateAsked;

    /// <summary>
    /// Marks the views that have something to read, and takes back the mark of one that has no more. Only what a service gets by itself: a
    /// label in a tappable or described layout is part of that. A mark stays, harmlessly, on a view that became part of one later, on one the
    /// app moved to another hosted view, and on one whose .NET peer went.
    /// </summary>
    public void Mark()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(28) || _isMarking)
            return;
        _isMarking = true;
        try
        {
            MarkIn(clip);
        }
        finally
        {
            _isMarking = false;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    private void MarkIn(ViewGroup group)
    {
        // A Java list: a .NET one would be copied, and the copy filled.
        using var views = new Android.Runtime.JavaList<AView>();
        group.AddChildrenForAccessibility(views);
        foreach (var view in views)
        {
            if (view is null)
                continue;
            var isMarked = _marked.TryGetValue(view, out _);
            if (view.ScreenReaderFocusable && !isMarked)
                continue;
            var isPassive = view is { Clickable: false, LongClickable: false, Focusable: false };
            var isStop = isPassive && (view is TextView { Text.Length: > 0 } or Android.Widget.ProgressBar || HasDescription(view));
            if (isStop != isMarked)
            {
                view.ScreenReaderFocusable = isStop;
                if (isStop)
                    _marked.Add(view, _marked);
                else
                    _marked.Remove(view);
            }
            // Android lists what is important for accessibility and stops there: a layout with an AutomationId or a pan gesture is, with
            // nothing to read itself.
            if (isPassive && !isStop && view is ViewGroup inner)
                MarkIn(inner);
        }
    }

    /// <summary>
    /// Something in the hosted view changed while a reader runs, maybe a label got its text: looks again, once for all changes of this turn.
    /// The reader does not ask for the clip's node again then.
    /// </summary>
    public void UpdateLater(Func<bool> isReaderRunning)
    {
        if (_isMarking || _isUpdateAsked) // setting a mark is reported as a change too
            return;
        _isUpdateAsked = clip.Post(() =>
        {
            _isUpdateAsked = false;
            if (isReaderRunning())
                Mark();
        });
    }

    /// <summary>Takes all marks back: no reader runs any more, or the view leaves the surface.</summary>
    public void Clear()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(28))
            return;
        foreach (var (view, _) in _marked)
            if (view.Handle != IntPtr.Zero)
                view.ScreenReaderFocusable = false;
        _marked.Clear();
    }

    /// <summary>
    /// Whether <paramref name="view"/> has a description to read. Its node says: MAUI's accessibility delegate puts the semantic description
    /// there only, and takes out an <c>AutomationId</c>, which MAUI writes into the view's own description.
    /// </summary>
    private static bool HasDescription(AView view)
    {
        using var node = view.CreateAccessibilityNodeInfo();
        return !string.IsNullOrEmpty(node?.ContentDescription);
    }
}
#endif
