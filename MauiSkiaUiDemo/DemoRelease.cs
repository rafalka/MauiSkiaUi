using System.Globalization;
using System.Reflection;
using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// The SkiaUi release the demo's source is working toward, and its component demos that are new or changed in it: the ones whose
/// <see cref="ComponentDemo.ChangedIn"/> is <see cref="Current"/>. The release follows from the product version (<see cref="InDevelopment"/>),
/// so the list starts empty as soon as a release is published, with nothing to reset by hand.
/// </summary>
public static class DemoRelease
{
    /// <summary>The release in development ("1.21"): its prereleases and patches are the same release.</summary>
    public static string Current { get; } =
        InDevelopment(typeof(SkUiView).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The demos new or changed in <see cref="Current"/>, in gallery order.</summary>
    public static IReadOnlyList<ComponentDemo> Demos { get; } = ComponentDemos.All.Where(demo => demo.ChangedIn == Current).ToList();

    /// <summary>A version's release name: its major and minor parts ("1.20" for 1.20.0.0).</summary>
    public static string Name(Version? version) => version is null ? "" : $"{version.Major}.{version.Minor}";

    /// <summary>
    /// The release a product version (Directory.Build.props, as <c>AssemblyInformationalVersion</c>) is working toward: a prerelease's
    /// own ("1.21.0-Prerelease02" → "1.21"); after a stable version ("1.20.0", "1.20.1") the next minor ("1.21"). The publish workflow
    /// writes the version it released (docs/Releasing.md), so what is built from <c>devel</c> after a stable release belongs to the
    /// next one, as <c>scripts/release_version.py</c>'s <c>release</c> bump computes it.
    /// </summary>
    public static string InDevelopment(string? informationalVersion)
    {
        var text = informationalVersion ?? "";
        var metadata = text.IndexOf('+', StringComparison.Ordinal); // build metadata (the commit)
        if (metadata >= 0)
            text = text[..metadata];
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        var prerelease = dash >= 0;
        if (!Version.TryParse(prerelease ? text[..dash] : text, out var version))
            return "";
        return prerelease ? Name(version) : string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor + 1}");
    }
}
