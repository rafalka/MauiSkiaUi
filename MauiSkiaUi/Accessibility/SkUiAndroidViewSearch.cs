namespace MauiSkiaUi;

/// <summary>
/// When the Android bridge tells its caller that the surface container has no accessibility node provider. Before Android 10 the framework
/// finds the view of a node by searching the window's views for its id, and the search does not enter a view with a node provider: the
/// hosted native views, which the container's node lists, could not be fetched, so nothing could read them. Android 10 looks the id up in
/// a table instead. Kept apart from the bridge so that it can be tested without a device.
/// </summary>
internal static class SkUiAndroidViewSearch
{
    /// <summary>The first API level that finds views without the search (Android 10).</summary>
    internal const int FirstApiLevelWithout = 29;

    /// <summary>
    /// The question itself: the frames that pass it on (the generated wrapper, the delegate, the view) all have it in their names. The
    /// wrapper's native callback is <c>n_getAccessibilityNodeProvider</c>, or with the trimmable type map (NativeAOT)
    /// <c>n_GetAccessibilityNodeProvider_Landroid_view_View_</c>.
    /// </summary>
    private const string Question = "getAccessibilityNodeProvider";

    /// <summary>The framework's search, a method of <c>ViewGroup</c>. It is hidden, so it cannot be overridden: only its name tells.</summary>
    private const string Search = "findViewByAccessibilityIdTraversal";

    /// <summary>
    /// Whether to answer that there is no provider: only to the search, and only where there are native views for it to find. All other
    /// callers need the provider; where the search has another name, it ends at the container as it would without this.
    /// </summary>
    /// <param name="apiLevel">The device's API level.</param>
    /// <param name="hostsNativeViews">Whether the container hosts native views.</param>
    /// <param name="callers">The names of the methods on the stack, innermost first; asked for only when they decide.</param>
    public static bool HidesProvider(int apiLevel, bool hostsNativeViews, Func<IEnumerable<string?>> callers)
    {
        if (apiLevel >= FirstApiLevelWithout || !hostsNativeViews)
            return false;
        foreach (var name in callers())
            if (name is not null && !name.Contains(Question, StringComparison.OrdinalIgnoreCase))
                return name == Search;
        return false;
    }
}
