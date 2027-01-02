using System.Collections.Concurrent;

namespace MauiSkiaUi;

/// <summary>
/// The operating system's text size, applied to drawn text whose <c>FontAutoScalingEnabled</c> is set (the default, as in
/// MAUI): Android's font scale (with Android 14's non-linear curve, like <c>sp</c> units), iOS / Mac Catalyst Dynamic
/// Type (the body text style's curve, as MAUI's <c>UIFontMetrics</c> scaling) and Windows' text scaling. Labels, buttons,
/// radio button text and font images (<c>FontImageSource</c>) follow it on both layers; live surfaces re-measure when it
/// changes. Every text size is first multiplied by the current look's <see cref="SkUiLook.FontScale"/> (all text, also
/// without auto scaling), so the drawn size is that prescale × the system scale.
/// </summary>
public static class SkUiFontScaling
{
    private static readonly SkUiWeakEvent _changed = new();
    // Read on every text style build, from any thread: lock-free lookups. A change swaps in a new dictionary instead of
    // clearing this one, so a size read before the change and stored after it lands in the dropped dictionary.
    private static volatile ConcurrentDictionary<double, double> _systemSizes = new();
    private static double? _factor;
    private static int _version;
#if ANDROID
    private static ConfigurationWatcher? _watcher;
#elif IOS || MACCATALYST
    private static Foundation.NSObject? _observer;
#elif WINDOWS
    private static Windows.UI.ViewManagement.UISettings? _settings;
#endif

    /// <summary>
    /// A linear factor that replaces the system text size for text that auto scales (1: no system scaling), e.g. in tests;
    /// <c>null</c> (default) follows the system. Setting it raises <see cref="Changed"/>. For an app's own text size setting
    /// that keeps the system's, use <see cref="SkUiLook.FontScale"/>.
    /// </summary>
    public static double? Factor
    {
        get => _factor;
        set
        {
            if (value is { } factor && (!double.IsFinite(factor) || factor <= 0))
                throw new ArgumentOutOfRangeException(nameof(value), value, "The factor must be finite and positive.");
            if (_factor == value) return;
            _factor = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Raised when the text size changes (the system setting, or <see cref="Factor"/>); live surfaces then re-measure and
    /// redraw. Raised on the UI thread for system changes (on Windows, whose setting changes arrive on a background thread:
    /// on the thread that first read the text size, when it has a dispatcher, which is the UI thread of a drawn surface), and
    /// on the setting thread for <see cref="Factor"/>. Subscribers are not kept alive by the event.
    /// </summary>
    public static event EventHandler? Changed
    {
        add => _changed.Add(value);
        remove => _changed.Remove(value);
    }

    static SkUiFontScaling() => SkUiLook.CurrentChanged += OnLookChanged;

    /// <summary>A look swap or change may change <see cref="SkUiLook.FontScale"/>: text caches rebuild (surfaces re-measure by themselves).</summary>
    private static void OnLookChanged(object? sender, EventArgs args) => Interlocked.Increment(ref _version);

    /// <summary>
    /// The size drawn for <paramref name="fontSize"/> (DIPs) when auto scaling is on: prescaled by
    /// <see cref="SkUiLook.FontScale"/>, then by the system text size (or <see cref="Factor"/>).
    /// </summary>
    public static double ScaleFontSize(double fontSize) => ScaleFontSize(fontSize, autoScalingEnabled: true);

    /// <summary>
    /// The size drawn for <paramref name="fontSize"/> (DIPs): prescaled by <see cref="SkUiLook.FontScale"/>, then, with
    /// <paramref name="autoScalingEnabled"/>, by the system text size (or <see cref="Factor"/>).
    /// </summary>
    public static double ScaleFontSize(double fontSize, bool autoScalingEnabled) =>
        Scale(fontSize, SkUiLook.Current.FontScale, autoScalingEnabled);

    /// <summary>
    /// The size drawn for <paramref name="fontSize"/> (DIPs) with auto scaling on, prescaled by <paramref name="look"/>'s
    /// <see cref="SkUiLook.FontScale"/> instead of the current look's: for work done outside a node's measure or drawing
    /// that must match it, with the node's <c>EffectiveLook</c>.
    /// </summary>
    public static double ScaleFontSize(double fontSize, SkUiLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return Scale(fontSize, look.FontScale, autoScalingEnabled: true);
    }

    private static double Scale(double fontSize, double lookScale, bool autoScalingEnabled)
    {
        if (!double.IsFinite(fontSize) || fontSize <= 0)
            return fontSize;
        fontSize *= lookScale;
        return autoScalingEnabled ? SystemScaled(fontSize) : fontSize;
    }

    private static double SystemScaled(double fontSize)
    {
        if (_factor is { } factor)
            return fontSize * factor;
#if !(ANDROID || IOS || MACCATALYST || WINDOWS)
        // No system text size on this platform (headless, tests): nothing to look up or cache.
        if (SystemScaleForTests is null)
            return fontSize;
#endif
        // Read the dictionary before the system size: a change between the two drops what this call stores.
        var sizes = _systemSizes;
        if (sizes.TryGetValue(fontSize, out var cached))
            return cached;
        // Not cached when null: on iOS / Mac Catalyst that only means "not on the main thread", which a later call may be.
        if (SystemScale(fontSize) is not { } scaled)
            return fontSize;
        sizes[fontSize] = scaled;
        return scaled;
    }

    /// <summary>Increments on every change (caches of text built at the old sizes compare it).</summary>
    internal static int Version => Volatile.Read(ref _version);

    private static void NotifyChanged()
    {
        _systemSizes = new ConcurrentDictionary<double, double>();
        Interlocked.Increment(ref _version);
        SkUiLook.AppChanged();
        _changed.Raise(null, EventArgs.Empty);
    }

    /// <summary>The system's size for <paramref name="fontSize"/>, or <c>null</c> when it cannot be read here (keep the size).</summary>
    private static double? SystemScale(double fontSize)
    {
#if ANDROID
        if (Android.App.Application.Context is not { Resources.DisplayMetrics: { } metrics } context || metrics.Density <= 0)
            return null;
        _watcher ??= ConfigurationWatcher.Register(context);
        // As sp units: Android 14+ grows large text less than small text (non-linear font scale).
        return Android.Util.TypedValue.ApplyDimension(Android.Util.ComplexUnitType.Sp, (float)fontSize, metrics) / metrics.Density;
#elif IOS || MACCATALYST
        // UIKit: the main thread only (a font image may be created elsewhere; it then keeps its size).
        if (!Foundation.NSThread.IsMain)
            return null;
        _observer ??= UIKit.UIApplication.Notifications.ObserveContentSizeCategoryChanged((_, _) => NotifyChanged());
        return UIKit.UIFontMetrics.DefaultMetrics.GetScaledValue((System.Runtime.InteropServices.NFloat)fontSize);
#elif WINDOWS
        try
        {
            if (_settings is null)
            {
                // UISettings raises on a background thread: report on the reading (UI) thread, where surfaces re-measure.
                var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread();
                _settings = new Windows.UI.ViewManagement.UISettings();
                _settings.TextScaleFactorChanged += (_, _) =>
                {
                    if (dispatcher is { IsDispatchRequired: true })
                        dispatcher.Dispatch(NotifyChanged);
                    else
                        NotifyChanged();
                };
            }
            return fontSize * _settings.TextScaleFactor;
        }
        catch (Exception)
        {
            return null;
        }
#else
        return SystemScaleForTests?.Invoke(fontSize);
#endif
    }

#if !(ANDROID || IOS || MACCATALYST || WINDOWS)
    /// <summary>Tests: stands in for the platform's text size (<c>null</c>: none, as headless). Setting it is a change.</summary>
    internal static Func<double, double?>? SystemScaleForTests
    {
        get;
        set
        {
            field = value;
            NotifyChanged();
        }
    }
#endif

#if ANDROID
    /// <summary>Clears the cached sizes when the font scale changes (the activity may also be recreated).</summary>
    private sealed class ConfigurationWatcher : Java.Lang.Object, Android.Content.IComponentCallbacks
    {
        private float _fontScale;

        public static ConfigurationWatcher Register(Android.Content.Context context)
        {
            var watcher = new ConfigurationWatcher { _fontScale = context.Resources?.Configuration?.FontScale ?? 1 };
            context.RegisterComponentCallbacks(watcher);
            return watcher;
        }

        public void OnConfigurationChanged(Android.Content.Res.Configuration newConfig)
        {
            if (newConfig.FontScale == _fontScale)
                return;
            _fontScale = newConfig.FontScale;
            NotifyChanged();
        }

        public void OnLowMemory() { }
    }
#endif
}
