using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Hosted native views in the accessibility tree before Android 10: only the framework's search for a node's view is told that the surface
/// container has no node provider (<see cref="SkUiAndroidViewSearch"/>).
/// </summary>
public class AndroidViewSearchTests
{
    private const int Android9 = 28;
    private const int Android10 = 29;

    /// <summary>The native callback's name in the generated wrapper: the classic generator's, and the trimmable type map's (NativeAOT).</summary>
    public static TheoryData<string> Callbacks => ["n_getAccessibilityNodeProvider", "n_GetAccessibilityNodeProvider_Landroid_view_View_"];

    /// <summary>The frames between the bridge and whoever asked, innermost first: the callback, the wrapper, the delegate, the view.</summary>
    private static bool Hides(string callback, int apiLevel, bool hostsNativeViews, params string?[] callers) =>
        SkUiAndroidViewSearch.HidesProvider(apiLevel, hostsNativeViews,
            () => [callback, "getAccessibilityNodeProvider", "getAccessibilityNodeProvider", "getAccessibilityNodeProvider", .. callers]);

    private static bool Hides(int apiLevel, bool hostsNativeViews, params string?[] callers) =>
        Hides("n_getAccessibilityNodeProvider", apiLevel, hostsNativeViews, callers);

    [Theory]
    [MemberData(nameof(Callbacks))]
    public void TheCallbackIsNotTheCaller(string callback)
    {
        Assert.True(Hides(callback, Android9, true, "findViewByAccessibilityIdTraversal"));
        Assert.False(Hides(callback, Android9, true, "prefetchAccessibilityNodeInfos"));
    }

    [Theory]
    [InlineData(21)]
    [InlineData(26)]
    [InlineData(27)]
    [InlineData(Android9)]
    public void TheSearchGoesOnToHostedNativeViews(int apiLevel) =>
        Assert.True(Hides(apiLevel, true, "findViewByAccessibilityIdTraversal", "findViewByAccessibilityIdTraversal", "findViewByAccessibilityId"));

    /// <summary>What else asks on Android 9: without the provider the drawn elements would be gone.</summary>
    [Theory]
    [InlineData("prefetchAccessibilityNodeInfos")]
    [InlineData("createAccessibilityNodeInfoInternal")]
    [InlineData("onInitializeAccessibilityNodeInfoInternal")]
    [InlineData("addChildrenForAccessibility")]
    [InlineData("findFocusUiThread")]
    [InlineData("findViewsWithText")]
    [InlineData("isImportantForAccessibility")]
    public void OtherCallersGetTheProvider(string caller) => Assert.False(Hides(Android9, true, caller, "handleMessage"));

    [Fact]
    public void OnlyTheNearestCallerCounts() =>
        Assert.False(Hides(Android9, true, "isImportantForAccessibility", "includeForAccessibility", "findViewByAccessibilityIdTraversal"));

    [Fact]
    public void AnUnknownCallerGetsTheProvider()
    {
        Assert.False(Hides(Android9, true));
        Assert.False(Hides(Android9, true, null, "findViewByAccessibilityIdRenamed"));
    }

    [Theory]
    [InlineData(Android10, true)]
    [InlineData(36, true)]
    [InlineData(Android9, false)]
    public void TheStackIsNotReadWhereItDoesNotMatter(int apiLevel, bool hostsNativeViews) =>
        Assert.False(SkUiAndroidViewSearch.HidesProvider(apiLevel, hostsNativeViews, () => throw new InvalidOperationException("Read the stack")));
}
