namespace MauiSkiaUi;

/// <summary>
/// Colors the operating system lets the user choose (decision D9 of plan 1.19, step C3). <see cref="GetAccent"/> is the
/// system accent where there is one; <see cref="SkUiColorScheme.UseSystemAccent"/> puts it into the scheme
/// <see cref="SkUiColorScheme.FollowSystemTheme"/> picks.
/// </summary>
public static class SkUiPlatformColors
{
    private static readonly SkUiWeakEvent ChangedEvent = new();

    /// <summary>
    /// The system accent for the light or dark theme, as the platform's own controls take it, or <c>null</c> where the
    /// platform has none (iOS, and anywhere it cannot be read):
    /// <list type="bullet">
    /// <item>Android 12+: the dynamic color palette's <c>system_accent1_600</c> (light) and <c>system_accent1_200</c> (dark),
    /// Material 3's primary; earlier versions: the app theme's <c>colorPrimary</c>, which MAUI's native controls take.</item>
    /// <item>Windows: the accent from <c>UISettings</c>, <c>AccentDark1</c> (light) and <c>AccentLight2</c> (dark), as
    /// WinUI's accent fill.</item>
    /// <item>Mac Catalyst: the accent color chosen in System Settings (the system tint).</item>
    /// </list>
    /// </summary>
    /// <remarks>Read it on the UI thread. The first read starts listening for the system's changes (<see cref="Changed"/>).</remarks>
    public static Color? GetAccent(bool isDark) => Source.GetAccent(isDark);

    /// <summary>Raised on the UI thread after the system accent changes (the user picked another accent or wallpaper).</summary>
    /// <remarks>Subscribers are not kept alive by the event.</remarks>
    public static event EventHandler? Changed
    {
        add => ChangedEvent.Add(value);
        remove => ChangedEvent.Remove(value);
    }

    /// <summary>Where the colors come from: the platform's; tests swap it.</summary>
    internal static ISkUiPlatformAccent Source
    {
        get => field ??= new SkUiSystemAccent();
        set => field = value;
    }

    /// <summary>Reports a change of the system's colors (from the platform source, on the UI thread).</summary>
    internal static void NotifyChanged() => ChangedEvent.Raise(null, EventArgs.Empty);

    /// <summary>
    /// Reports a change noticed on any thread through the UI thread's <paramref name="dispatcher"/> (the app's, resolved when
    /// the change comes). Without one there is no UI yet: nothing is reported, and following reads the accent afresh when the
    /// first surface connects.
    /// </summary>
    internal static void PostChanged(IDispatcher? dispatcher)
    {
        if (dispatcher is null)
            return;
        if (dispatcher.IsDispatchRequired)
            dispatcher.Dispatch(NotifyChanged);
        else
            NotifyChanged();
    }
}

/// <summary>A source of <see cref="SkUiPlatformColors"/>.</summary>
internal interface ISkUiPlatformAccent
{
    /// <summary>The accent for the theme, or <c>null</c>.</summary>
    Color? GetAccent(bool isDark);
}

/// <summary>The platform's accent, and a listener that calls <see cref="SkUiPlatformColors.NotifyChanged"/> when it changes.</summary>
internal sealed class SkUiSystemAccent : ISkUiPlatformAccent
{
#if ANDROID
    private Watcher? _watcher;
#elif MACCATALYST
    private Foundation.NSObject? _colorsObserver;
    private Foundation.NSObject? _activeObserver;
    private Color? _lastLight;
#elif WINDOWS
    private Windows.UI.ViewManagement.UISettings? _settings;
#endif

    public Color? GetAccent(bool isDark)
    {
        try
        {
            return Read(isDark);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceWarning($"SkiaUi: the system accent color could not be read: {exception.Message}");
            return null;
        }
    }

#if ANDROID
    private Color? Read(bool isDark)
    {
        var context = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity ?? (Android.Content.Context?)Android.App.Application.Context;
        if (context is null)
            return null;
        _watcher ??= Watcher.Register(Android.App.Application.Context);
        return ReadAccent(context, isDark);
    }

    /// <summary>The dynamic accent (Android 12+), else the theme's <c>colorPrimary</c>.</summary>
    private static Color? ReadAccent(Android.Content.Context context, bool isDark)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
            return FromArgb(context.Resources!.GetColor(isDark ? Android.Resource.Color.SystemAccent1200 : Android.Resource.Color.SystemAccent1600, context.Theme));
        var value = new Android.Util.TypedValue();
        if (context.Theme is not { } theme || !theme.ResolveAttribute(Android.Resource.Attribute.ColorPrimary, value, true))
            return null;
        if (value.Type is >= Android.Util.DataType.FirstColorInt and <= Android.Util.DataType.LastColorInt)
            return FromArgb(value.Data);
        return value.ResourceId != 0 ? FromArgb(AndroidX.Core.Content.ContextCompat.GetColor(context, value.ResourceId)) : null;
    }

    private static Color FromArgb(int argb) => Color.FromUint(unchecked((uint)argb));

    /// <summary>Reads the accents again on every configuration change (a new wallpaper palette arrives as one).</summary>
    private sealed class Watcher : Java.Lang.Object, Android.Content.IComponentCallbacks
    {
        private Android.Content.Context _context = null!;
        private Color? _light;
        private Color? _dark;

        public static Watcher Register(Android.Content.Context context)
        {
            var watcher = new Watcher { _context = context };
            watcher.Remember();
            context.RegisterComponentCallbacks(watcher);
            return watcher;
        }

        private bool Remember()
        {
            var context = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity ?? _context;
            var (light, dark) = (ReadAccent(context, isDark: false), ReadAccent(context, isDark: true));
            var changed = !Equals(light, _light) || !Equals(dark, _dark);
            (_light, _dark) = (light, dark);
            return changed;
        }

        public void OnConfigurationChanged(Android.Content.Res.Configuration newConfig)
        {
            try
            {
                if (Remember())
                    SkUiPlatformColors.NotifyChanged();
            }
            catch (Exception exception)
            {
                System.Diagnostics.Trace.TraceWarning($"SkiaUi: the system accent color could not be read: {exception.Message}");
            }
        }

        public void OnLowMemory() { }
    }
#elif MACCATALYST
    private Color? Read(bool isDark)
    {
        if (!Foundation.NSThread.IsMain)
            return null;
        if (_colorsObserver is null)
        {
            // AppKit posts this when the user picks another accent; activation covers a change made while the app was away.
            _colorsObserver = Foundation.NSNotificationCenter.DefaultCenter.AddObserver(new Foundation.NSString("NSSystemColorsDidChangeNotification"),
                _ => UIKit.UIApplication.SharedApplication.BeginInvokeOnMainThread(Recheck));
            _activeObserver = UIKit.UIApplication.Notifications.ObserveDidBecomeActive((_, _) => Recheck());
            _lastLight = ReadTint(isDark: false);
        }
        return ReadTint(isDark);
    }

    private void Recheck()
    {
        var light = ReadTint(isDark: false);
        if (Equals(light, _lastLight))
            return;
        _lastLight = light;
        SkUiPlatformColors.NotifyChanged();
    }

    /// <summary>The system tint, which Mac Catalyst resolves to the accent color chosen in System Settings.</summary>
    private static Color? ReadTint(bool isDark)
    {
        var traits = UIKit.UITraitCollection.FromUserInterfaceStyle(isDark ? UIKit.UIUserInterfaceStyle.Dark : UIKit.UIUserInterfaceStyle.Light);
        var color = UIKit.UIColor.Tint.GetResolvedColor(traits);
        color.GetRGBA(out var red, out var green, out var blue, out var alpha); // extended sRGB: a P3 accent may leave 0–1
        return new Color(Unit(red), Unit(green), Unit(blue), Unit(alpha));

        static float Unit(System.Runtime.InteropServices.NFloat value) => Math.Clamp((float)value, 0, 1);
    }
#elif WINDOWS
    private Color? Read(bool isDark)
    {
        if (_settings is null)
        {
            _settings = new Windows.UI.ViewManagement.UISettings();
            var light = Accent(_settings, isDark: false);
            _settings.ColorValuesChanged += (settings, _) =>
            {
                var now = Accent(settings, isDark: false);
                if (Equals(now, light))
                    return; // also raised for the light / dark switch, which RequestedThemeChanged reports
                light = now;
                // Raised on a background thread: report on the app's UI thread (resolved now, not at the first read, which
                // may have run elsewhere), where the scheme is applied.
                SkUiPlatformColors.PostChanged(Application.Current?.Dispatcher);
            };
        }
        return Accent(_settings, isDark);
    }

    private static Color Accent(Windows.UI.ViewManagement.UISettings settings, bool isDark)
    {
        var color = settings.GetColorValue(isDark ? Windows.UI.ViewManagement.UIColorType.AccentLight2 : Windows.UI.ViewManagement.UIColorType.AccentDark1);
        return Color.FromRgba(color.R, color.G, color.B, color.A);
    }
#else
    private static Color? Read(bool isDark) => null; // iOS has no system accent; headless has no system
#endif
}
