using Android.App;
using Android.Content.PM;
using Android.OS;
using MauiSkiaUiTour;

namespace MauiSkiaUiDemo;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : MauiAppCompatActivity
{
	/// <summary>
	/// Scripted runs: string extras named <c>SKUI_*</c> become environment variables before the shell is created, e.g.
	/// <c>adb shell am start -n …/crc….MainActivity -e SKUI_DEMO_ROUTE effects-stress -e SKUI_EFFECTS_STRESS matrix</c>.
	/// </summary>
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		PageTour.ReadExtras(Intent);
		base.OnCreate(savedInstanceState);
	}
}
