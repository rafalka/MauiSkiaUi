using System.Diagnostics;
using MauiSkiaUi.LeakTests;
#if ANDROID
using AndroidX.Core.View;
#endif

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// Android's window pans (adjust-pan, MAUI's default) to keep a low field above the soft keyboard, and goes back when the focus
/// moves to a field that needs no pan, with no layout of its own. The list of an autocomplete sheet opened after such a field must
/// still end where the keyboard begins. Passes without checking anything on other platforms, and where no soft keyboard comes.
/// </summary>
internal static class KeyboardPlaceCheck
{
    private const string Name = "KeyboardPlace";

    /// <summary>Pixels round the numbers.</summary>
    private const double Tolerance = 1.5;

    public static async Task<LeakResult> RunAsync()
    {
#if ANDROID
        var navigation = Shell.Current?.Navigation ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
        if (navigation is null)
            return new LeakResult(Name, LeakStatus.Fail, "No navigation to host the check page.");
        var watch = Stopwatch.StartNew();
        var problems = new List<string>();
        var details = "no soft keyboard came: nothing checked";
        ContentPage? page = null;
        try
        {
            var entry = new SkUiEntry { Text = "low" };
            var cities = new SkUiAutoComplete
            {
                ItemsSource = Enumerable.Range(1, 40).Select(number => $"City {number}").ToList(),
                MinimumPrefixLength = 0,
                MaxSuggestions = 40,
                SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet
            };
            var root = new SkUiContentView
            {
                Content = new SkUiVerticalStackLayout { VerticalOptions = LayoutOptions.End, Padding = new Thickness(20), Spacing = 12, Children = { entry, cities } }
            };
            page = new ContentPage { Title = "Keyboard place", BackgroundColor = Colors.White, Content = root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(500);
            if (root.Handler?.PlatformView is not SkUiOverlayContainer container)
                return new LeakResult(Name, LeakStatus.Fail, "The root has no overlay container.");

            entry.Focus();
            for (var attempt = 0; double.IsPositiveInfinity(KeyboardTop(container)) && attempt < 30; attempt++)
                await Task.Delay(100);
            if (!double.IsPositiveInfinity(KeyboardTop(container)))
            {
                await Task.Delay(1000); // the pan's animation
                var low = KeyboardTop(container);
                Expect("the low field", root.FocusManager.CoveringKeyboardTop, low, problems);

                cities.Focus();
                await Task.Delay(2500);
                var top = KeyboardTop(container);
                Expect("the sheet after the low field", root.FocusManager.CoveringKeyboardTop, top, problems);
                if (cities.Sheet.List is not { } list || SkUiDiagnostics.GetRootBounds(list) is not { } bounds)
                    problems.Add("the sheet did not open");
                else
                {
                    Expect("the end of the sheet's list", bounds.Bottom, Math.Min(top, root.Height), problems);
                    // Opened with no field focused before, the window never panned: the sheet stands where it did after the low field.
                    var after = bounds.Top;
                    cities.IsOpen = false;
                    if (root.FocusManager.Focused is { } focused)
                        root.FocusManager.Unfocus(focused);
                    await Task.Delay(1500);
                    cities.Focus();
                    await Task.Delay(2500);
                    if (cities.Sheet.List is { } again && SkUiDiagnostics.GetRootBounds(again) is { } fresh)
                    {
                        Expect("the sheet's list after the low field and without it", after, fresh.Top, problems);
                        Expect("the end of the list without the low field", fresh.Bottom, Math.Min(KeyboardTop(container), root.Height), problems);
                    }
                    else
                        problems.Add("the sheet did not open again");
                }
                details = $"keyboard at {low:0} behind the low field, at {top:0} behind the sheet";
            }
        }
        catch (Exception exception)
        {
            problems.Add($"{exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            if (page is not null)
                await navigation.PopAsync(animated: false);
        }
        return new LeakResult(Name, problems.Count == 0 ? LeakStatus.Pass : LeakStatus.Fail,
            problems.Count == 0 ? details : string.Join(" · ", problems.Take(8)) + $" ({details})", watch.Elapsed.TotalSeconds);
#else
        await Task.CompletedTask;
        return new LeakResult(Name, LeakStatus.Pass, "Android only");
#endif
    }

#if ANDROID
    /// <summary>Where the keyboard begins now in the surface, in DIPs (positive infinity: none), read from the window each time.</summary>
    private static double KeyboardTop(SkUiOverlayContainer container)
    {
        if (container.RootView is not { } window || ViewCompat.GetRootWindowInsets(container) is not { } insets
            || insets.GetInsets(WindowInsetsCompat.Type.Ime()) is not { Bottom: > 0 and var height })
            return double.PositiveInfinity;
        var location = new int[2];
        container.GetLocationInWindow(location);
        return (window.Height - height - location[1]) / (double)(container.Resources?.DisplayMetrics?.Density ?? 1);
    }

    private static void Expect(string what, double actual, double expected, List<string> problems)
    {
        if (!(Math.Abs(actual - expected) < Tolerance))
            problems.Add($"{what}: {actual:0.0}, expected {expected:0.0}");
    }
#endif
}
