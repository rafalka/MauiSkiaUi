using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// The SkiaUi release the demo is built with, and its component demos that are new or changed in it: the ones whose
/// <see cref="ComponentDemo.ChangedIn"/> is <see cref="Current"/>. Marks of an earlier release stop counting once the
/// product version moves on, so the list starts empty for each release.
/// </summary>
public static class DemoRelease
{
    /// <summary>The library's major and minor version ("1.20"): its prereleases and patches are the same release.</summary>
    public static string Current { get; } = Name(typeof(SkUiView).Assembly.GetName().Version);

    /// <summary>The demos new or changed in <see cref="Current"/>, in gallery order.</summary>
    public static IReadOnlyList<ComponentDemo> Demos { get; } = ComponentDemos.All.Where(demo => demo.ChangedIn == Current).ToList();

    /// <summary>A version's release name: its major and minor parts ("1.20" for 1.20.0.0).</summary>
    public static string Name(Version? version) => version is null ? "" : $"{version.Major}.{version.Minor}";
}
