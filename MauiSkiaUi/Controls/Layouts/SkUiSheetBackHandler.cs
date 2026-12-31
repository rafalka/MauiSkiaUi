namespace MauiSkiaUi;

/// <summary>
/// Takes the platform's Back for what is open over the page (through <see cref="ISkUiBackTarget"/>; the last opened is asked first): a
/// modal sheet on either layer while it is the topmost modal pane of its surface, and an autocomplete's list. Android's back button and
/// gesture, through the activity's back dispatcher (ahead of MAUI's navigation, which registered first). Elsewhere there is no Back to
/// take: Escape reaches them through keyboard focus.
/// </summary>
internal static partial class SkUiSheetBackHandler
{
    /// <summary>Starts taking Back for <paramref name="target"/>; disposing stops. <c>null</c> where the platform has no Back.</summary>
    public static IDisposable? Register(ISkUiBackTarget target) => RegisterCore(target);

#if ANDROID
    private static IDisposable? RegisterCore(ISkUiBackTarget target)
    {
        if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is not AndroidX.Activity.ComponentActivity activity)
            return null;
        var callback = new Callback(target, activity.OnBackPressedDispatcher);
        activity.OnBackPressedDispatcher.AddCallback(callback);
        return callback;
    }

    private sealed class Callback(ISkUiBackTarget target, AndroidX.Activity.OnBackPressedDispatcher dispatcher)
        : AndroidX.Activity.OnBackPressedCallback(true), IDisposable
    {
        // Weak: the dispatcher lives as long as the activity, and a sheet or list that went without closing must not stay with it.
        private readonly WeakReference<ISkUiBackTarget> _target = new(target);
        private bool _isDisposed;

        public override void HandleOnBackPressed()
        {
            if (_target.TryGetTarget(out var current) && current.OnBackPressed())
                return;
            // Not the topmost sheet, a list out of reach (or gone): the press goes on to whoever registered before.
            Enabled = false;
            try
            {
                dispatcher.OnBackPressed();
            }
            finally
            {
                // Whoever took the press may have closed this one's target, which disposed this.
                if (!_isDisposed)
                    Enabled = _target.TryGetTarget(out _);
            }
        }

        void IDisposable.Dispose()
        {
            _isDisposed = true;
            Remove();
            base.Dispose();
        }
    }
#else
    private static IDisposable? RegisterCore(ISkUiBackTarget target) => null;
#endif
}
