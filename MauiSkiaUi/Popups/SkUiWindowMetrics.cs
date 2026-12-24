namespace MauiSkiaUi;

/// <summary>What popups are placed in: the window's size, its safe area, and where a drawn surface sits in it (UI thread).</summary>
internal static class SkUiWindowMetrics
{
    private static bool _unknownWindowTraced;

    /// <summary>
    /// The size in DIPs of the window <paramref name="surfaceRoot"/> is shown in, in the coordinates popups are placed in (those
    /// of <see cref="SurfaceOrigin"/>); zero when unknown.
    /// </summary>
    public static Size WindowSize(SkUiView surfaceRoot) => WindowSize(surfaceRoot.Window, PlatformWindowSize(surfaceRoot));

    /// <summary>
    /// The platform window's size (<paramref name="platformSize"/>) when known, else the frame of <paramref name="window"/>; zero
    /// when neither is. MAUI's frame is in screen points, which on Mac Catalyst (iPad idiom: the app scaled to 77 %) are not
    /// the app's: there the platform window is larger than the frame says.
    /// </summary>
    public static Size WindowSize(Window? window, Size platformSize)
    {
        if (IsKnown(platformSize.Width, platformSize.Height))
            return platformSize;
        return window is { Width: var width, Height: var height } && IsKnown(width, height) ? new Size(width, height) : Size.Zero;
    }

    private static bool IsKnown(double width, double height) => width > 0 && height > 0 && double.IsFinite(width) && double.IsFinite(height);

    /// <summary>
    /// <see cref="WindowSize(SkUiView)"/> for placing a popup: traces once when <paramref name="surfaceRoot"/> is shown in a
    /// window whose size is unknown, so popups are not kept inside it (a custom window handler that never reports the frame
    /// to MAUI, on a platform whose window is not measured directly).
    /// </summary>
    public static Size PopupWindowSize(SkUiView surfaceRoot)
    {
        var size = WindowSize(surfaceRoot);
        if (size == Size.Zero && !_unknownWindowTraced && SkUiDiagnostics.GetWindowOrigin(surfaceRoot) is not null)
        {
            _unknownWindowTraced = true;
            System.Diagnostics.Trace.WriteLine("SkiaUi: a popup opened in a window whose size is unknown (not laid out yet, or MAUI's "
                + "Window.Width / Height are not set), so it is not kept inside the window. A custom window handler should report the "
                + "frame (IWindow.FrameChanged).");
        }
        return size;
    }

    /// <summary>
    /// The bounds of the platform window <paramref name="surfaceRoot"/> is shown in, DIPs, measured from the platform view, so a
    /// custom window handler or an embedded MAUI host that never sets MAUI's <c>Window</c> frame still places popups (issue
    /// #107); zero without one (headless) or before it is laid out.
    /// </summary>
    private static Size PlatformWindowSize(SkUiView surfaceRoot)
    {
#if IOS || MACCATALYST
        if (surfaceRoot.Handler?.PlatformView is UIKit.UIView { Window: { } window })
            return new Size(window.Bounds.Width, window.Bounds.Height);
#elif ANDROID
        // The root of the view's window (the activity's decor view, or a dialog's): what GetLocationInWindow (SurfaceOrigin)
        // measures from.
        if (surfaceRoot.Handler?.PlatformView is Android.Views.View { IsAttachedToWindow: true, RootView: { } root } view)
        {
            var density = view.Resources?.DisplayMetrics?.Density ?? 1;
            return new Size(root.Width / density, root.Height / density);
        }
#elif WINDOWS
        if (surfaceRoot.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { XamlRoot: { } xamlRoot })
            return new Size(xamlRoot.Size.Width, xamlRoot.Size.Height);
#endif
        _ = surfaceRoot;
        return Size.Zero;
    }

    /// <summary>
    /// The position of <paramref name="surfaceRoot"/> (a view with a platform view) in its window, DIPs; the window's origin
    /// without a connected platform view (headless).
    /// </summary>
    public static Point SurfaceOrigin(SkUiView surfaceRoot) => SkUiDiagnostics.GetWindowOrigin(surfaceRoot) ?? Point.Zero;

    /// <summary>
    /// Where <paramref name="surfaceRoot"/> is laid out in its window, DIPs: <see cref="SurfaceOrigin"/> without the pan Android
    /// moves a whole window by while its soft keyboard is up (adjust-pan). What the window's insets are measured against: a layout
    /// made while the window is panned stays when it goes back.
    /// </summary>
    public static Point LayoutOrigin(SkUiView surfaceRoot)
    {
        var origin = SurfaceOrigin(surfaceRoot);
#if ANDROID
        if (surfaceRoot.Handler?.PlatformView is Android.Views.View { IsAttachedToWindow: true, RootView: { } root } view)
        {
            // The window's root is laid out at its origin: anywhere else is the pan.
            var location = new int[2];
            root.GetLocationInWindow(location);
            var density = view.Resources?.DisplayMetrics?.Density ?? 1;
            origin = new Point(origin.X - location[0] / density, origin.Y - location[1] / density);
        }
#endif
        return origin;
    }

    /// <summary>The safe area insets of the window <paramref name="surfaceRoot"/> is shown in (status bar, notch, home indicator), DIPs.</summary>
    public static Thickness SafeAreaInsets(SkUiView surfaceRoot)
    {
#if IOS || MACCATALYST
        if (surfaceRoot.Handler?.PlatformView is UIKit.UIView { Window: { } window })
        {
            var insets = window.SafeAreaInsets;
            return new Thickness(insets.Left, insets.Top, insets.Right, insets.Bottom);
        }
#elif ANDROID
        if (surfaceRoot.Handler?.PlatformView is Android.Views.View { IsAttachedToWindow: true } view
            && AndroidX.Core.View.ViewCompat.GetRootWindowInsets(view) is { } windowInsets)
        {
            var insets = windowInsets.GetInsets(AndroidX.Core.View.WindowInsetsCompat.Type.SystemBars() | AndroidX.Core.View.WindowInsetsCompat.Type.DisplayCutout());
            var density = view.Resources?.DisplayMetrics?.Density ?? 1;
            if (insets is not null)
                return new Thickness(insets.Left / density, insets.Top / density, insets.Right / density, insets.Bottom / density);
        }
#endif
        _ = surfaceRoot;
        return default;
    }
}
