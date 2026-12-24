using System.Diagnostics;
using MauiSkiaUi.LeakTests;
#if ANDROID
using Android.Views.InputMethods;
#endif

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// Android's input connections of a focused drawn field: when the input method changes (a keyboard hands over to its dictation
/// and back), Android asks for a new connection and may go on using the one before. Both must edit the same text: a connection
/// with a copy of its own put its old caret back after every tap. Passes without checking anything on other platforms, which have no such connections.
/// </summary>
internal static class InputConnectionCheck
{
    private const string Name = "InputConnection";

    public static async Task<LeakResult> RunAsync()
    {
#if ANDROID
        var navigation = Shell.Current?.Navigation ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
        if (navigation is null)
            return new LeakResult(Name, LeakStatus.Fail, "No navigation to host the check page.");
        var watch = Stopwatch.StartNew();
        var problems = new List<string>();
        ContentPage? page = null;
        try
        {
            var entry = new SkUiEntry { Text = "one two three" };
            var root = new SkUiContentView { Content = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { entry } } };
            page = new ContentPage { Title = "Input connection", BackgroundColor = Colors.White, Content = root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(500);
            if (root.Handler?.PlatformView is not SkUiOverlayContainer container)
                return new LeakResult(Name, LeakStatus.Fail, "The root has no overlay container.");
            entry.Focus();
            for (var attempt = 0; container.TextInput?.Connection is null && attempt < 20; attempt++)
                await Task.Delay(100);
            if (container.TextInput?.Connection is not { } first)
                return new LeakResult(Name, LeakStatus.Fail, "The input method never connected to the focused entry.");

            // Dictation replaces a word and leaves it composing.
            first.SetSelection(4, 7);
            first.SetComposingText(new Java.Lang.String("four"), 1);
            Expect("dictated", entry, "one four three", 8, problems);

            // Android asks for the next connection; the field is then edited from elsewhere (a tap moves the caret).
            if (container.OnCreateInputConnection(new EditorInfo()) is not { } second || ReferenceEquals(first, second))
                return new LeakResult(Name, LeakStatus.Fail, "No second connection.");
            entry.CursorPosition = 2;
            first.FinishComposingText();
            Expect("the connection before ended its composition after a tap", entry, "one four three", 2, problems);
            if (entry.Model.Editor.HasComposition)
                problems.Add("the composition did not end");
            entry.CursorPosition = 3;
            first.CommitText(new Java.Lang.String("X"), 1);
            Expect("the connection before typed", entry, "oneX four three", 4, problems);
            second.CommitText(new Java.Lang.String("Y"), 1);
            Expect("the new connection typed", entry, "oneXY four three", 5, problems);

            // Closed in the middle of a batch: what it wrote is kept, and the next edit goes on from it. Below Android 7 nothing closes
            // a connection and its batch stays open; the next edit takes the text along all the same, as each connection counts its own batches.
            first.BeginBatchEdit();
            first.CommitText(new Java.Lang.String("Z"), 1);
            if (OperatingSystem.IsAndroidVersionAtLeast(24))
                first.CloseConnection();
            second.CommitText(new Java.Lang.String("!"), 1);
            Expect("typed after a connection was left in a batch", entry, "oneXYZ! four three", 7, problems);

            // The next connection comes while a batch is open: what the batch wrote so far stays, and it goes on.
            second.BeginBatchEdit();
            second.CommitText(new Java.Lang.String("A"), 1);
            if (container.OnCreateInputConnection(new EditorInfo()) is not { } third)
                return new LeakResult(Name, LeakStatus.Fail, "No third connection.");
            Expect("a new connection while a batch was open", entry, "oneXYZ!A four three", 8, problems);
            second.CommitText(new Java.Lang.String("B"), 1);
            second.EndBatchEdit();
            third.CommitText(new Java.Lang.String("C"), 1);
            Expect("typed after that batch", entry, "oneXYZ!ABC four three", 10, problems);

            // A change of the options restarts the input: until Android asks for the next connection, the text still follows the field.
            entry.IsSpellCheckEnabled = !entry.IsSpellCheckEnabled;
            entry.Text = "new";
            entry.CursorPosition = 1;
            third.FinishComposingText();
            Expect("the app wrote after a change of options", entry, "new", 1, problems);

            entry.Unfocus();
            await Task.Delay(300);
            first.CommitText(new Java.Lang.String("late"), 1);
            second.CommitText(new Java.Lang.String("late"), 1);
            if (entry.Text != "new")
                problems.Add($"a connection of a field that let go still typed: \"{entry.Text}\"");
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
            problems.Count == 0 ? "two connections edited one text" : string.Join(" · ", problems.Take(8)), watch.Elapsed.TotalSeconds);
#else
        await Task.CompletedTask;
        return new LeakResult(Name, LeakStatus.Pass, "Android only");
#endif
    }

#if ANDROID
    private static void Expect(string when, SkUiEntry entry, string text, int caret, List<string> problems)
    {
        if (entry.Text != text || entry.CursorPosition != caret || entry.SelectionLength != 0)
            problems.Add($"{when}: \"{entry.Text}\", caret {entry.CursorPosition}+{entry.SelectionLength}, expected \"{text}\", {caret}");
    }
#endif
}
