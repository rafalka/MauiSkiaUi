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

#if ANDROID
    private const int SampleMilliseconds = 100;

    /// <summary>
    /// The most a state is waited for (15 s and more), not a time things take: a slow emulator needs seconds for what a phone does in a
    /// third of one, so each step waits for what it needs and goes on once it is there. In samples: a stall of the UI thread is one.
    /// </summary>
    private const int MaximumSamples = 150;

    /// <summary>Samples in a row with nothing moved: the pan, the keyboard and the sheet have come to rest.</summary>
    private const int RestSamples = 8;
#endif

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

            var keyboardCame = false;
            SkUiSheet? arrived = null; // the last sheet whose opening motion ended
            entry.Focus();
            var rested = await RestAsync(() => IsKeyboardUp(container));
            if (IsKeyboardUp(container))
            {
                if (!rested)
                    problems.Add("the keyboard and the low field did not come to rest");
                var low = KeyboardTop(container);
                Expect("the low field", root.FocusManager.CoveringKeyboardTop, low, problems);

                OpenSheet();
                var opened = await RestAsync(() => IsSheetOpen() && IsKeyboardUp(container));
                var top = KeyboardTop(container);
                Expect("the sheet after the low field", root.FocusManager.CoveringKeyboardTop, top, problems);
                if (!opened || ListBounds() is not { } bounds)
                    problems.Add($"the sheet did not open ({State()})");
                else
                {
                    Expect("the end of the sheet's list", bounds.Bottom, Math.Min(top, root.Height), problems);
                    // Opened with no field focused before, the window never panned: the sheet stands where it did after the low field.
                    var after = bounds.Top;
                    cities.IsOpen = false;
                    if (root.FocusManager.Focused is { } focused)
                        root.FocusManager.Unfocus(focused);
                    if (!await RestAsync(() => root.ModalPane is null && !IsKeyboardUp(container)))
                        problems.Add($"the sheet or the keyboard did not go ({State()})");
                    OpenSheet();
                    if (await RestAsync(() => IsSheetOpen() && IsKeyboardUp(container)) && ListBounds() is { } fresh)
                    {
                        Expect("the sheet's list after the low field and without it", after, fresh.Top, problems);
                        Expect("the end of the list without the low field", fresh.Bottom, Math.Min(KeyboardTop(container), root.Height), problems);
                    }
                    else
                        problems.Add($"the sheet did not open again ({State()})");
                }
                details = $"keyboard at {low:0} behind the low field, at {top:0} behind the sheet";
            }
            else if (keyboardCame)
                problems.Add("the keyboard came for the low field and went again");

            void OpenSheet()
            {
                cities.Focus();
                if (cities.Sheet.View is { } sheet)
                    sheet.Opened += (_, _) => arrived = sheet;
            }

            // Open and moved in: it is the modal pane before it is laid out, and a slow emulator can leave it below the screen for longer
            // than the samples that count as rest.
            bool IsSheetOpen() => cities.Sheet.View is { } sheet && ReferenceEquals(sheet, arrived)
                && ((ISkUiSheetPane)sheet).SheetController is { IsOpenOrOpening: true, IsModalPane: true } && ListBounds() is { Height: > 0 };

            Rect? ListBounds() => cities.Sheet.List is { } list ? SkUiDiagnostics.GetRootBounds(list) : null;

            string State() => $"sheet {(cities.Sheet.IsShown ? "shown" : "not shown")}, modal pane {(root.ModalPane is null ? "none" : "there")}, " +
                $"moved in {arrived is not null && ReferenceEquals(arrived, cities.Sheet.View)}, field focused {cities.IsFocused}, keyboard at {KeyboardTop(container):0}";

            // Whether the state came and nothing moved any more, within the limit. Not what the check is after: that is compared afterwards.
            async Task<bool> RestAsync(Func<bool> reached)
            {
                (double, double, Rect?) last = default;
                var still = 0;
                for (var sample = 0; sample < MaximumSamples && still < RestSamples; sample++)
                {
                    await Task.Delay(SampleMilliseconds);
                    keyboardCame |= IsKeyboardUp(container);
                    // Exact: at rest, the same numbers come again.
                    var now = (KeyboardTop(container), root.FocusManager.CoveringKeyboardTop, ListBounds());
                    still = reached() && now == last ? still + 1 : 0;
                    last = now;
                }
                return still >= RestSamples;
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
    private static bool IsKeyboardUp(SkUiOverlayContainer container) => !double.IsPositiveInfinity(KeyboardTop(container));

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
