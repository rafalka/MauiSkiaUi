namespace MauiSkiaUi;

/// <summary>
/// App-wide transparency preference for backdrop blur (<see cref="SkUiView.BackdropBlurRadius"/>,
/// <see cref="Core.SkUiCoreNode.BackdropBlurRadius"/>). By default it follows the operating system: iOS / Mac Catalyst "Reduce
/// Transparency", Windows "Transparency effects" off; Android has no such setting. While transparency is reduced, a blurred view
/// draws a nearly opaque fill (its tint, else the color scheme's background, at 90 % or more) instead of the blur. Read when a
/// view's composite-time properties are next committed: views already showing pick up a change when they next change.
/// </summary>
public static class SkUiTransparency
{
    /// <summary><c>true</c> or <c>false</c> overrides the system setting; <c>null</c> (default) follows it.</summary>
    public static bool? ReduceTransparency { get; set; }

    /// <summary>Whether blurred backdrops draw their opaque fallback instead of the blur.</summary>
    public static bool IsTransparencyReduced => ReduceTransparency ?? IsSystemTransparencyReduced();

#if WINDOWS
    private static Windows.UI.ViewManagement.UISettings? _settings;
#endif

    private static bool IsSystemTransparencyReduced()
    {
#if IOS || MACCATALYST
        return UIKit.UIAccessibility.IsReduceTransparencyEnabled;
#elif WINDOWS
        try
        {
            return !(_settings ??= new Windows.UI.ViewManagement.UISettings()).AdvancedEffectsEnabled;
        }
        catch (Exception)
        {
            return false;
        }
#else
        return false;
#endif
    }
}
