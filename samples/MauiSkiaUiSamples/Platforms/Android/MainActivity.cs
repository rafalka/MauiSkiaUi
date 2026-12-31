using Android.App;
using Android.Content.PM;
using Android.OS;
using MauiSkiaUiTour;

namespace MauiSkiaUiSamples;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Scripted runs: <c>adb shell am start -n …/crc….MainActivity -e SKUI_TOUR 1</c>.</summary>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        PageTour.ReadExtras(Intent);
        base.OnCreate(savedInstanceState);
    }
}
