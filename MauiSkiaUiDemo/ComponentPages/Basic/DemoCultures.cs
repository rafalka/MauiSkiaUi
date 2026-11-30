using System.Globalization;

namespace MauiSkiaUiDemo;

/// <summary>
/// The formatting culture on the date and time comparison pages: the device's (with its date and time settings, which the drawn
/// pickers take from the platform as the native ones do) or a culture the app sets, as an app with its own language would.
/// </summary>
internal static class DemoCultures
{
    public const string Device = "Device (its region and 24-hour settings)";

    /// <summary>The choices: the device's, then cultures that order dates and write times differently.</summary>
    public static readonly string[] Names = [Device, "en-US", "en-GB", "pl-PL", "de-DE", "ja-JP", "ar-SA"];

    private static readonly CultureInfo DeviceCulture = CultureInfo.CurrentCulture;

    /// <summary>The choice in effect.</summary>
    public static string Current => ReferenceEquals(CultureInfo.CurrentCulture, DeviceCulture) ? Device : CultureInfo.CurrentCulture.Name;

    /// <summary>Sets the culture (for the whole app until <see cref="Restore"/>), then <paramref name="refresh"/> writes the fields again.</summary>
    public static void Apply(string name, Action refresh)
    {
        CultureInfo.CurrentCulture = name == Device ? DeviceCulture : CultureInfo.GetCultureInfo(name);
        refresh();
    }

    /// <summary>Back to the device's culture (a page that changed it is left).</summary>
    public static void Restore() => CultureInfo.CurrentCulture = DeviceCulture;
}
