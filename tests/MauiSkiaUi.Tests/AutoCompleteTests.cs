using System.Globalization;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 U4–U5 <see cref="SkUiAutoComplete"/>: typing opens the drawn list on the surface overlay (under the field, above the soft
/// keyboard, following a scroller), a tap or Enter chooses, the keys drive the list from the field, a press outside closes it,
/// leaving the field keeps only an item's text without free text, <c>IsOpen</c> both ways, a provider, a presenter of the app's,
/// and what screen readers hear.
/// </summary>
public sealed class AutoCompleteTests : IDisposable
{
    private static readonly string[] Cities = ["Zürich", "Zug", "Bern", "Basel", "Lausanne", "Lugano", "Luzern", "Geneva"];
    private static long _pointer = 220_000;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public AutoCompleteTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
        _ui.Dispose();
    }

    private static SkUiAutoComplete Field(SkUiAutoComplete? field = null)
    {
        field ??= new SkUiAutoComplete();
        field.FontFamily = SkUiTestHelpers.BundledFontFamily;
        field.ItemsSource ??= Cities;
        return field;
    }

    private static (SkUiVerticalStackLayout Root, SkUiAutoComplete Field, SkUiTestSurface Surface) Page(SkUiAutoComplete? field = null, int height = 600)
    {
        var autoComplete = Field(field);
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { autoComplete, new SkUiButton { Text = "Other" } } };
        var surface = new SkUiTestSurface(root, 400, height);
        surface.Frame();
        return (root, autoComplete, surface);
    }

    private static void Type(SkUiView root, string text)
    {
        foreach (var character in text)
            root.FocusManager.KeyDown(character == ' ' ? SkUiKey.Space : SkUiKey.Character, character: character);
    }

    private static bool Key(SkUiView root, SkUiKey key) => root.FocusManager.KeyDown(key);

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    private static string[] Shown(SkUiAutoComplete field) =>
        field.Dropdown.Popup is { } popup ? [.. popup.Suggestions.Select(static suggestion => suggestion.Text)] : [];

    private static IEnumerable<SkUiView> Descendants(SkUiView view)
    {
        yield return view;
        foreach (var child in view.SkiaChildren.OfType<SkUiView>())
            foreach (var descendant in Descendants(child))
                yield return descendant;
    }

    private static Rect Bounds(object element) => SkUiDiagnostics.GetRootBounds(element) ?? Rect.Zero;

    [Fact]
    public void TypingOpensTheListUnderTheFieldOnTheOverlay()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        Assert.True(field.Focus());
        Type(root, "lu");
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.Equal(["Lugano", "Luzern"], Shown(field));
        var popup = field.Dropdown.Popup!;
        Assert.Contains(root.SurfaceOverlay.Views, view => ReferenceEquals(view, popup.Parent));
        var fieldBounds = Bounds(field);
        var listBounds = Bounds(popup);
        Assert.Equal(fieldBounds.Width, listBounds.Width, 1);
        Assert.Equal(fieldBounds.Left, listBounds.Left, 1);
        Assert.True(listBounds.Top >= fieldBounds.Bottom - 0.5, $"{listBounds} under {fieldBounds}");
        Assert.Equal(2 * SkUiLook.Current.PopupItemHeight, listBounds.Height, 1);
        // The field keeps keyboard focus, and typing on narrows the list.
        Assert.True(field.IsFocused);
        Type(root, "z");
        Assert.Equal(["Luzern"], Shown(field));
        Type(root, "x");
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void ASelectedItemTheAppOrABindingSetsShowsInTheField()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher(); // the binding writes back to the view model
        var model = new CountryModel { Country = "Bern" };
        var field = new SkUiAutoComplete { AllowsFreeText = false };
        field.SetBinding(SkUiAutoComplete.SelectedItemProperty, new Binding(nameof(CountryModel.Country), BindingMode.TwoWay));
        field.BindingContext = model;
        var (root, _, surface) = Page(field);
        using var _ = surface;
        Assert.Equal("Bern", field.Text);
        // Focused and left untouched, the item stays, and the view model keeps its value.
        field.Focus();
        field.Unfocus();
        Assert.Equal("Bern", field.Text);
        Assert.Equal("Bern", model.Country);
        // Set by the app: shown; null leaves the text.
        field.SelectedItem = "Zug";
        Assert.Equal("Zug", field.Text);
        Assert.Equal("Zug", model.Country);
        field.SelectedItem = null;
        Assert.Equal("Zug", field.Text);
    }

    [Fact]
    public void TheListFollowsItsFieldWhenALayoutPassMovesIt()
    {
        var above = new SkUiBox { HeightRequest = 20 };
        var field = Field();
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { above, field } };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame();
        field.Focus();
        Type(root, "lu");
        surface.Frame();
        var popup = field.Dropdown.Popup!;
        var gap = Bounds(popup).Top - Bounds(field).Bottom;
        above.HeightRequest = 120;
        surface.Frame();
        surface.Frame();
        Assert.Equal(Bounds(field).Bottom + gap, Bounds(popup).Top, 1);
        Assert.True(field.IsOpen);
    }

    [Fact]
    public void AWindowResizeClosesTheList()
    {
        var field = Field();
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { field } };
        var window = new Window(new ContentPage { Content = root });
        ((IWindow)window).FrameChanged(new Rect(0, 0, 400, 600));
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame();
        field.Focus();
        Type(root, "lu");
        Assert.True(field.IsOpen);
        ((IWindow)window).FrameChanged(new Rect(0, 0, 500, 600));
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void TheListLetsGoWhenItsSurfaceIsReleased()
    {
        var (root, field, surface) = Page();
        field.IsOpen = true;
        surface.Frame();
        Assert.True(field.Dropdown.IsShown);
        // The page went away with the list open (opened by the app, the field unfocused): nothing else would close it.
        surface.Dispose();
        Assert.False(field.Dropdown.IsShown);
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void ShorterThanTheMinimumPrefixAndAppTextDoNotOpen()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { MinimumPrefixLength = 2 });
        using var _ = surface;
        field.Focus();
        Type(root, "l");
        Assert.False(field.IsOpen);
        field.Text = "Lu";
        Assert.False(field.IsOpen);
        Type(root, "g");
        Assert.True(field.IsOpen);
        Assert.Equal(["Lugano"], Shown(field));
    }

    [Fact]
    public void ATapOnASuggestionChoosesIt()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var chosen = new List<(object Item, string Text)>();
        field.SuggestionChosen += (_, args) => chosen.Add((args.Item, args.Text));
        field.Focus();
        Type(root, "z");
        surface.Frame();
        var popup = field.Dropdown.Popup!;
        var row = Bounds(popup);
        Tap(root, new Point(row.Center.X, row.Top + SkUiLook.Current.PopupItemHeight * 1.5)); // the second row
        surface.Frame();
        Assert.Equal("Zug", field.Text);
        Assert.Equal("Zug", field.SelectedItem);
        Assert.Equal([("Zug", "Zug")], chosen.Select(static choice => (choice.Item, choice.Text)));
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.Equal(3, field.CursorPosition);
        Assert.True(field.IsFocused);
        // Typing on lets go of the chosen item once the text is no longer its.
        Type(root, "x");
        Assert.Null(field.SelectedItem);
    }

    [Fact]
    public void KeysDriveTheListFromTheField()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { MaxSuggestions = 20 });
        using var _ = surface;
        var completed = 0;
        field.Completed += (_, _) => completed++;
        field.Focus();
        // Down on an empty field: every item.
        Assert.True(Key(root, SkUiKey.Down));
        Assert.True(field.IsOpen);
        Assert.Equal(Cities, Shown(field));
        Assert.Equal(-1, field.Dropdown.Highlighted);
        Key(root, SkUiKey.Down);
        Key(root, SkUiKey.Down);
        Assert.Equal(1, field.Dropdown.Highlighted);
        Assert.Same(field.Dropdown.Popup!.List.SelectedItem, field.Dropdown.Popup.List.ItemsSource!.Cast<object>().ElementAt(1));
        Key(root, SkUiKey.Up);
        Key(root, SkUiKey.Up);
        Assert.Equal(-1, field.Dropdown.Highlighted);
        Key(root, SkUiKey.End); // the field's: the caret
        Assert.True(field.IsOpen);
        Key(root, SkUiKey.PageDown);
        Assert.True(field.Dropdown.Highlighted > 0);
        Key(root, SkUiKey.Escape);
        Assert.False(field.IsOpen);
        Assert.False(Key(root, SkUiKey.Escape)); // closed: not used

        // Enter chooses the highlighted suggestion, not the entry's Completed.
        Type(root, "ba");
        Key(root, SkUiKey.Down);
        Key(root, SkUiKey.Enter);
        Assert.Equal("Basel", field.Text);
        Assert.Equal("Basel", field.SelectedItem);
        Assert.Equal(0, completed);
        // Without a highlight, Enter closes the list and completes.
        field.Text = string.Empty;
        Type(root, "b");
        Assert.True(field.IsOpen);
        Key(root, SkUiKey.Enter);
        Assert.False(field.IsOpen);
        Assert.Equal(1, completed);
    }

    [Fact]
    public void APressOutsideTheListAndTheFieldClosesIt()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.Focus();
        Type(root, "b");
        surface.Frame();
        // A press on the field keeps it open.
        var fieldBounds = Bounds(field);
        Tap(root, fieldBounds.Center);
        Assert.True(field.IsOpen);
        // A press elsewhere closes it.
        Tap(root, new Point(390, 590));
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void APressOnAnotherSurfaceOfThePageClosesIt()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var other = new SkUiContentView { Content = new SkUiBox { Color = Colors.Red } };
        using var otherSurface = new SkUiTestSurface(other, 100, 100);
        otherSurface.Frame(0);
        field.Focus();
        Type(root, "b");
        Assert.True(field.IsOpen);

        Tap(other, new Point(50, 50));
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.True(field.IsFocused); // the press moved no focus
    }

    [Fact]
    public void APressASurfaceAroundTheFieldsSeesTooLeavesItOpen()
    {
        // The field's surface sits in a native view hosted on another surface, which can be told of the press as one on what holds it.
        var (root, field, surface) = Page();
        using var _ = surface;
        var outer = new SkUiContentView { Content = new SkUiMauiContentView { Content = new ContentView { Content = root } } };
        using var outerSurface = new SkUiTestSurface(outer, 400, 600);
        outerSurface.Frame(0);
        field.Focus();
        Type(root, "b");
        Assert.True(field.IsOpen);

        Tap(outer, new Point(390, 590));
        Assert.True(field.IsOpen);
    }

    [Fact]
    public void APressOnTheSurfaceAroundTheFieldsBesideItClosesIt()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var outer = new SkUiGrid { Children = { new SkUiMauiContentView
        {
            Content = new ContentView { Content = root },
            HeightRequest = 300, VerticalOptions = LayoutOptions.Start
        } } };
        using var outerSurface = new SkUiTestSurface(outer, 400, 600);
        outerSurface.Frame(0);
        field.Focus();
        Type(root, "b");
        Tap(outer, new Point(200, 200));
        Assert.True(field.IsOpen); // on the view that holds the field's surface
        Tap(outer, new Point(200, 500));
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void APressOnASurfaceHostedInARowLeavesTheListOpen()
    {
        var nested = new SkUiContentView { Content = new SkUiBox { Color = Colors.Red } };
        var (root, field, surface) = Page(new SkUiAutoComplete
        {
            ItemTemplate = new DataTemplate(() => new SkUiMauiContentView { HeightRequest = 40 })
        });
        using var _ = surface;
        field.Focus();
        Type(root, "b");
        surface.Frame();
        Assert.True(field.IsOpen);
        var row = Descendants(field.Dropdown.Popup!).OfType<SkUiMauiContentView>().First();
        row.Content = new ContentView { Content = nested };
        using var nestedSurface = new SkUiTestSurface(nested, 100, 40);
        nestedSurface.Frame(0);
        Tap(nested, new Point(50, 20));
        Assert.True(field.IsOpen);
    }

    [Fact]
    public void LeavingTheFieldClosesTheListAndKeepsOnlyAnItemWithoutFreeText()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { AllowsFreeText = false });
        using var _ = surface;
        field.Focus();
        Type(root, "zurich");
        Assert.True(field.IsOpen);
        field.Unfocus();
        Assert.False(field.IsOpen);
        Assert.Equal("Zürich", field.Text); // an item's text: that item
        Assert.Equal("Zürich", field.SelectedItem);

        field.Focus();
        Type(root, "xx");
        field.Unfocus();
        Assert.Equal("Zürich", field.Text); // no item's: back to the selected item's
        Assert.Equal("Zürich", field.SelectedItem);

        field.SelectedItem = null;
        field.Focus();
        Type(root, "q");
        field.Unfocus();
        Assert.Equal(string.Empty, field.Text);

        // Free text stays.
        field.AllowsFreeText = true;
        field.Focus();
        Type(root, "Bernina");
        field.Unfocus();
        Assert.Equal("Bernina", field.Text);
        Assert.Null(field.SelectedItem);
    }

    [Fact]
    public void IsOpenOpensAndClosesTheList()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { Text = "L" });
        using var _ = surface;
        field.IsOpen = true;
        Assert.Equal(["Lausanne", "Lugano", "Luzern"], Shown(field));
        Assert.True(root.SurfaceOverlay.HasViews);
        field.IsOpen = false;
        Assert.Null(field.Dropdown.Popup);
        Assert.False(root.SurfaceOverlay.HasViews);
        // Nothing matches: it does not stay open.
        field.Text = "q";
        field.IsOpen = true;
        Assert.False(field.IsOpen);
        // Disabled: it closes.
        field.Text = "b";
        field.IsOpen = true;
        field.IsEnabled = false;
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void AProviderAnswersAfterTheDebounceAndALateAnswerIsDropped()
    {
        var answers = new List<(string Text, TaskCompletionSource<IReadOnlyList<object>> Answer)>();
        var field = new SkUiAutoComplete
        {
            DebounceMilliseconds = 0,
            SuggestionsProvider = (text, _) =>
            {
                var answer = new TaskCompletionSource<IReadOnlyList<object>>();
                answers.Add((text, answer));
                return answer.Task;
            }
        };
        var (root, _, surface) = Page(field);
        using var _ = surface;
        field.Focus();
        Type(root, "p");
        Type(root, "a");
        Assert.Equal(["p", "pa"], answers.Select(static asked => asked.Text));
        Assert.False(field.Dropdown.IsShown);
        answers[1].Answer.SetResult(["Paris", "Panama"]);
        _ui.RunPending();
        Assert.Equal(["Paris", "Panama"], Shown(field));
        answers[0].Answer.SetResult(["Prague"]); // for "p": dropped
        _ui.RunPending();
        Assert.Equal(["Paris", "Panama"], Shown(field));
    }

    [Fact]
    public void IsOpenIsTrueWhileTheProviderIsAskedAndFalseCancelsIt()
    {
        var answers = new List<TaskCompletionSource<IReadOnlyList<object>>>();
        var field = new SkUiAutoComplete
        {
            DebounceMilliseconds = 0,
            SuggestionsProvider = (_, _) =>
            {
                var answer = new TaskCompletionSource<IReadOnlyList<object>>();
                answers.Add(answer);
                return answer.Task;
            }
        };
        var (root, _, surface) = Page(field);
        using var _ = surface;
        field.Focus();
        Type(root, "p");
        Assert.True(field.IsOpen); // awaiting the answer
        Assert.False(field.Dropdown.IsShown);
        field.IsOpen = false; // the app: cancelled
        answers[0].SetResult(["Paris"]);
        _ui.RunPending();
        Assert.False(field.Dropdown.IsShown);
        Assert.False(field.IsOpen);
        // Escape cancels too.
        Type(root, "a");
        Assert.True(field.IsOpen);
        Key(root, SkUiKey.Escape);
        Assert.False(field.IsOpen);
        answers[1].SetResult(["Panama"]);
        _ui.RunPending();
        Assert.False(field.Dropdown.IsShown);
    }

    [Fact]
    public void WithoutFreeTextAProvidersExactItemIsKeptOnLeaving()
    {
        var field = new SkUiAutoComplete
        {
            AllowsFreeText = false,
            DebounceMilliseconds = 0,
            SuggestionsProvider = static (text, _) => Task.FromResult<IReadOnlyList<object>>(["Paris", "Panama"])
        };
        var (root, _, surface) = Page(field); // the provider's items are not in ItemsSource
        using var _ = surface;
        field.Focus();
        Type(root, "paris");
        _ui.RunPending();
        field.Unfocus();
        Assert.Equal("Paris", field.Text);
        Assert.Equal("Paris", field.SelectedItem);
    }

    [Fact]
    public void AChangedMinimumPrefixLengthAppliesToTheTypedText()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { MinimumPrefixLength = 2 });
        using var _ = surface;
        field.Focus();
        Type(root, "l");
        Assert.False(field.IsOpen);
        field.MinimumPrefixLength = 1; // lowered: the list opens for the text
        Assert.True(field.IsOpen);
        Assert.Equal(["Lausanne", "Lugano", "Luzern"], Shown(field));
        field.MinimumPrefixLength = 3; // raised: it closes
        Assert.False(field.IsOpen);
        Assert.False(field.Dropdown.IsShown);
        // Opened with Down (whatever the length), it stays.
        Key(root, SkUiKey.Down);
        Assert.True(field.IsOpen);
        field.MinimumPrefixLength = 4;
        Assert.True(field.Dropdown.IsShown);
    }

    [Fact]
    public void TheListStaysAboveTheSoftKeyboard()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { MaxSuggestions = 20 });
        using var _ = surface;
        field.Focus();
        Key(root, SkUiKey.Down);
        surface.Frame();
        var tall = Bounds(field.Dropdown.Popup!);
        Assert.Equal(Cities.Length * SkUiLook.Current.PopupItemHeight, tall.Height, 1);
        root.FocusManager.SetKeyboardTop(250);
        surface.Frame();
        var shortened = Bounds(field.Dropdown.Popup!);
        Assert.True(shortened.Bottom <= 250, $"{shortened} above the keyboard");
        Assert.True(shortened.Top >= Bounds(field).Bottom - 0.5);
    }

    [Fact]
    public void TheListFollowsAScrollerAroundTheField()
    {
        var field = Field();
        var scroll = new SkUiScrollView
        {
            Content = new SkUiVerticalStackLayout { Children = { new SkUiContentView { HeightRequest = 200 }, field, new SkUiContentView { HeightRequest = 1000 } } }
        };
        var root = new SkUiContentView { Content = scroll };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame();
        field.Focus();
        Type(root, "b");
        surface.Frame();
        var before = Bounds(field.Dropdown.Popup!).Top;
        _ = scroll.ScrollToAsync(0, 50, false);
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.Equal(before - 50, Bounds(field.Dropdown.Popup!).Top, 1);
        Assert.Equal(Bounds(field).Bottom, Bounds(field.Dropdown.Popup!).Top - SkUiLook.Current.PopupAnchorGap, 1);
    }

    [Fact]
    public void SuggestionsHaveTheFontSizeOfTheFieldsOwnLook()
    {
        // Neither sets a font size: the field draws its text at its look's size (14), not at the app look's (16).
        var look = new WindowsSkUiLook();
        Assert.NotEqual(SkUiLook.Current.DefaultFontSize, look.DefaultFontSize);
        var (root, field, surface) = Page(new SkUiAutoComplete { Look = look, HighlightsMatch = false });
        using var _ = surface;
        field.Focus();
        Type(root, "b");
        surface.Frame();
        var rows = Descendants(field.Dropdown.Popup!).OfType<SkUiLabel>().Where(static label => label.Text is "Bern" or "Basel").ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, label => Assert.Equal(look.DefaultFontSize, label.FontSize));
    }

    [Fact]
    public void RowsDrawTheMatchBold()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { FilterMode = SkUiAutoCompleteFilterMode.Contains });
        using var _ = surface;
        field.Focus();
        Type(root, "er");
        surface.Frame();
        var labels = Descendants(field.Dropdown.Popup!).OfType<SkUiLabel>().Where(static label => label.FormattedText is not null).ToList();
        var bern = Assert.Single(labels, static label => label.FormattedText!.ToString() == "Bern");
        Assert.Equal(["B", "er", "n"], bern.FormattedText!.Spans.Select(static span => span.Text));
        Assert.Equal(FontAttributes.Bold, bern.FormattedText.Spans[1].FontAttributes);
        field.HighlightsMatch = false;
        Assert.DoesNotContain(Descendants(field.Dropdown.Popup!).OfType<SkUiLabel>(), static label => label.FormattedText is not null);
    }

    /// <summary>A page with a field of its own and a placed sheet with another.</summary>
    private static (SkUiGrid Root, SkUiAutoComplete OnPage, SkUiAutoComplete InSheet, SkUiSheet Sheet, SkUiTestSurface Surface) PageWithSheet()
    {
        var (onPage, inSheet) = (Field(), Field());
        var sheet = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { inSheet } } };
        var root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Children = { onPage } }, sheet } };
        var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame();
        return (root, onPage, inSheet, sheet, surface);
    }

    private static SkUiView LayerOf(SkUiAutoComplete field) => (SkUiView)field.Dropdown.Popup!.Parent;

    /// <summary>What the overlay shows, back to front, by reference: xUnit compares (and prints) layouts as the collections they are.</summary>
    private static void AssertShown(SkUiView root, params SkUiView[] expected) =>
        Assert.True(expected.SequenceEqual(root.SurfaceOverlay.Shown, ReferenceEqualityComparer.Instance),
            string.Join(", ", root.SurfaceOverlay.Shown.Select(static view => view.GetType().Name)));

    /// <summary>A list opened from code has no focus to lose, so it stays open: the sheet opened after it goes over it.</summary>
    [Fact]
    public void ASheetOpenedAfterAListIsDrawnOverIt()
    {
        var (root, onPage, inSheet, sheet, surface) = PageWithSheet();
        using var _ = surface;
        onPage.IsOpen = true;
        sheet.IsOpen = true;
        surface.Frame();
        Assert.True(onPage.IsOpen);
        AssertShown(root, LayerOf(onPage), sheet);
        inSheet.IsOpen = true;
        AssertShown(root, LayerOf(onPage), sheet, LayerOf(inSheet));
    }

    /// <summary>The list of a field behind an open modal sheet shows late (a provider's answer, a changed look): not over the sheet.</summary>
    [Fact]
    public void AListOpenedBehindAModalSheetStaysBehindIt()
    {
        var (root, onPage, _, sheet, surface) = PageWithSheet();
        using var __ = surface;
        sheet.IsOpen = true;
        surface.Frame();
        onPage.IsOpen = true;
        AssertShown(root, LayerOf(onPage), sheet);
        onPage.HighlightsMatch = false; // shows the list again
        AssertShown(root, LayerOf(onPage), sheet);
    }

    [Fact]
    public void AListOpenedBehindSeveralModalSheetsStaysBehindThoseItsFieldIsBehind()
    {
        var (root, onPage, inSheet, sheet, surface) = PageWithSheet();
        using var _ = surface;
        var upper = new SkUiSheet();
        root.Children.Add(upper);
        sheet.IsOpen = true;
        upper.IsOpen = true;
        surface.Frame();
        onPage.IsOpen = true;
        inSheet.IsOpen = true;
        AssertShown(root, LayerOf(onPage), sheet, LayerOf(inSheet), upper);
    }

    [Fact]
    public void AListOpenedAfterASheetThatIsNotModalIsDrawnOverIt()
    {
        var (root, onPage, _, sheet, surface) = PageWithSheet();
        using var __ = surface;
        sheet.IsModal = false;
        sheet.IsOpen = true;
        surface.Frame();
        onPage.IsOpen = true;
        AssertShown(root, sheet, LayerOf(onPage));
        // Hidden and shown again, the sheet goes back under the list opened after it.
        sheet.IsVisible = false;
        surface.Frame();
        sheet.IsVisible = true;
        surface.Frame();
        AssertShown(root, sheet, LayerOf(onPage));
    }

    [Fact]
    public void AListOpenedBeforeTheSheetItsFieldIsInStaysOverThatSheet()
    {
        var (root, _, inSheet, sheet, surface) = PageWithSheet();
        using var __ = surface;
        inSheet.IsOpen = true;
        sheet.IsOpen = true;
        surface.Frame();
        Assert.True(inSheet.IsOpen);
        AssertShown(root, sheet, LayerOf(inSheet));
    }

    [Fact]
    public void AnotherSheetInBetweenLeavesAListOverTheSheetItsFieldIsIn()
    {
        var (root, _, inSheet, sheet, surface) = PageWithSheet();
        using var __ = surface;
        var other = new SkUiSheet();
        root.Children.Add(other);
        inSheet.IsOpen = true;
        other.IsOpen = true;
        AssertShown(root, LayerOf(inSheet), other); // its own sheet is closed: behind the modal one
        sheet.IsOpen = true;
        surface.Frame();
        AssertShown(root, other, sheet, LayerOf(inSheet));
    }

    [Fact]
    public void ASheetOpenedAgainWhileItClosesStaysUnderTheListOfAFieldInIt()
    {
        var (root, _, inSheet, sheet, surface) = PageWithSheet();
        using var __ = surface;
        sheet.IsOpen = true;
        for (var time = 0; time < 1000; time += 16)
            surface.Frame(time);
        inSheet.IsOpen = true;
        AssertShown(root, sheet, LayerOf(inSheet));
        sheet.IsOpen = false;
        Assert.False(inSheet.IsOpen); // closes with its sheet
        surface.Frame(1016);
        inSheet.IsOpen = true;
        sheet.IsOpen = true; // caught before it closed
        surface.Frame(1032);
        Assert.True(inSheet.IsOpen);
        AssertShown(root, sheet, LayerOf(inSheet));
    }

    /// <summary>A sheet that is not modal, over a modal one: a field in it is not behind the modal one.</summary>
    [Fact]
    public void AListOpensOverTheSheetsOpenedAfterItsOwnThatAreNotModal()
    {
        var (root, _, inSheet, sheet, surface) = PageWithSheet();
        using var __ = surface;
        var (modal, later) = (new SkUiSheet(), new SkUiSheet { IsModal = false });
        root.Children.Add(modal);
        root.Children.Add(later);
        sheet.IsModal = false;
        modal.IsOpen = true;
        sheet.IsOpen = true;
        later.IsOpen = true;
        surface.Frame();
        inSheet.IsOpen = true;
        AssertShown(root, modal, sheet, later, LayerOf(inSheet));
    }

    [Fact]
    public void AModalSheetHiddenWhileAListOpensCoversItWhenItShowsAgain()
    {
        var (root, onPage, _, sheet, surface) = PageWithSheet();
        using var __ = surface;
        sheet.IsOpen = true;
        surface.Frame();
        sheet.IsVisible = false;
        surface.Frame();
        onPage.IsOpen = true;
        sheet.IsVisible = true;
        surface.Frame();
        Assert.Same(sheet, root.ModalPane);
        Assert.True(onPage.IsOpen);
        AssertShown(root, LayerOf(onPage), sheet);
    }

    /// <summary>The list's place is from when it opened: not from when its look changed, or a provider answered.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpenListKeepsItsPlaceUnderASheetOpenedLater(bool answersLate)
    {
        var (root, onPage, _, sheet, surface) = PageWithSheet();
        using var __ = surface;
        var answer = new TaskCompletionSource<IReadOnlyList<object>>();
        if (answersLate)
            (onPage.DebounceMilliseconds, onPage.SuggestionsProvider) = (0, (_, _) => answer.Task);
        sheet.IsModal = false;
        onPage.IsOpen = true;
        sheet.IsOpen = true;
        surface.Frame();
        if (answersLate)
        {
            answer.SetResult(["Bern"]);
            _ui.RunPending();
        }
        else
            onPage.HighlightsMatch = false; // shows the list again
        AssertShown(root, LayerOf(onPage), sheet);
        // Closed and opened again, it is over the sheet.
        onPage.IsOpen = false;
        onPage.SuggestionsProvider = null;
        onPage.IsOpen = true;
        AssertShown(root, sheet, LayerOf(onPage));
    }

    /// <summary>The sheet a field is in closed (the list was opened without the focus): its list goes too, and the modal sheet below is on top again.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AListWhoseSheetClosedLeavesTheModalSheetBelowOnTop(bool isModal)
    {
        var (root, _, inSheet, sheet, surface) = PageWithSheet();
        using var __ = surface;
        var other = new SkUiSheet();
        root.Children.Add(other);
        sheet.IsModal = isModal;
        other.IsOpen = true;
        sheet.IsOpen = true;
        var time = 0;
        for (; time < 1000; time += 16)
            surface.Frame(time);
        inSheet.IsOpen = true;
        AssertShown(root, other, sheet, LayerOf(inSheet));
        sheet.IsOpen = false;
        for (; time < 3000; time += 16)
            surface.Frame(time);
        Assert.Same(other, root.ModalPane);
        Assert.False(inSheet.IsOpen);
        AssertShown(root, other);
    }

    /// <summary>The app moves the focus on from the field: the list, which closes as its field loses the focus, does not open without it.</summary>
    [Fact]
    public void ExpandingAFieldThatGivesItsFocusAwayOpensNothing()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var next = Field();
        root.Children.Add(next);
        surface.Frame();
        field.Focused += (_, _) => next.Focus();
        var owner = new SkUiSemanticsOwner(root);
        Assert.False(owner.SetExpanded(owner.Tree.Find(field)!.Id, true));
        Assert.False(field.IsOpen);
        Assert.True(next.IsFocused);
    }

    /// <summary>A client that expands and collapses at once: the answer that comes after opens nothing.</summary>
    [Fact]
    public void CollapsingWhileAProviderIsAskedCancelsTheList()
    {
        var answer = new TaskCompletionSource<IReadOnlyList<object>>();
        var (root, field, surface) = Page(new SkUiAutoComplete { DebounceMilliseconds = 0, SuggestionsProvider = (_, _) => answer.Task });
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        var id = owner.Tree.Find(field)!.Id;
        Assert.True(owner.SetExpanded(id, true));
        Assert.True(field.IsOpen);
        Assert.Null(field.Dropdown.Popup); // not answered yet
        Assert.True(owner.SetExpanded(id, false));
        Assert.False(field.IsOpen);
        answer.SetResult(["Bern"]);
        _ui.RunPending();
        Assert.Null(field.Dropdown.Popup);
        Assert.False(field.IsOpen);
    }

    /// <summary>UI Automation's Expand and Collapse, TalkBack's expand and collapse actions.</summary>
    [Fact]
    public void AScreenReaderExpandsAndCollapsesTheList()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        var id = owner.Tree.Find(field)!.Id;
        Assert.False(owner.SetExpanded(id, false)); // closed already
        Assert.True(owner.SetExpanded(id, true));
        Assert.Equal(Cities, Shown(field)); // at any length, as Down
        Assert.True(field.IsOpen);
        Assert.True(field.IsFocused);
        Assert.False(owner.SetExpanded(id, true)); // open already
        Assert.True(owner.SetExpanded(id, false));
        Assert.False(field.IsOpen);
        Assert.True(field.IsFocused);
        // The double tap still edits the text: it opens nothing.
        Assert.True(owner.Perform(id, SkUiSemanticsActions.Activate));
        Assert.False(field.IsOpen);
        // Nothing to suggest, or not to be changed: not done.
        field.Text = "q";
        Assert.False(owner.SetExpanded(id, true));
        field.Text = "";
        field.IsReadOnly = true;
        Assert.False(owner.SetExpanded(id, true));
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void AScreenReaderExpandsAFieldThatSuggestsInASheet()
    {
        var (root, field, surface) = Page(new SkUiAutoComplete { SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet });
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        Assert.True(owner.SetExpanded(owner.Tree.Find(field)!.Id, true));
        surface.Frame();
        Assert.True(field.Sheet.IsShown);
        Assert.Single(root.SurfaceOverlay.Shown);
    }

    [Fact]
    public void WhatDoesNotExpandIsNotExpanded()
    {
        var (root, _, surface) = Page();
        using var __ = surface;
        var owner = new SkUiSemanticsOwner(root);
        Assert.False(owner.SetExpanded(owner.Tree.Find((SkUiButton)root.Children[1])!.Id, true));
    }

    [Fact]
    public void ScreenReadersHearTheCountAndTheExpandedState()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        var read = new List<string>();
        owner.Announcement += (_, text, _) => read.Add(text);
        field.Focus();
        Type(root, "l");
        Type(root, "u");
        Assert.Equal(["3 suggestions", "2 suggestions"], read);
        Assert.True(SkUiSemanticsTree.Build(root).Find(field)!.IsExpanded);
        Type(root, "g");
        Assert.Equal("1 suggestion", read[^1]);
        Key(root, SkUiKey.Escape);
        Assert.False(SkUiSemanticsTree.Build(root).Find(field)!.IsExpanded);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AReadersEscapeClosesTheListNotThePageOrTheSheetAroundTheField(bool core, bool inSheet)
    {
        // VoiceOver's scrub went past the list: to the page, which navigated back, or to the sheet the field is in.
        var field = Field();
        var twin = new SkUiCoreAutoComplete().SetItemsSource(Cities);
        twin.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        SkUiView control = core ? new SkUiCoreHost().SetContent(twin) : field;
        var other = new SkUiButton { Text = "Other" };
        var content = new SkUiVerticalStackLayout { Children = { control, other } };
        var sheet = new SkUiSheet();
        var root = new SkUiGrid();
        if (inSheet)
            sheet.Content = content;
        else
            root.Children.Add(content);
        root.Children.Add(sheet);
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        sheet.IsOpen = inSheet;
        for (var ms = 0; ms < 1000; ms += 16)
            surface.Frame(ms);
        var owner = new SkUiSemanticsOwner(root);
        var sentTo = new List<int>();
        root.SemanticFocusRequested = sentTo.Add;
        ISkUiAccessibleNode node = core ? twin : field;
        bool IsOpen() => core ? twin.IsOpen : field.IsOpen;

        // From the field, from beside it, from the surface (a native view) and from a suggestion.
        for (var from = 0; from < 4; from++)
        {
            Assert.True(core ? twin.Focus() : field.Focus());
            if (core)
                twin.SetIsOpen(true);
            else
                field.IsOpen = true;
            surface.Frame(2000 + from * 100);
            Assert.True(IsOpen());
            int? id = from switch
            {
                0 => owner.Tree.Find(node)!.Id,
                1 => owner.Tree.Find(other)!.Id,
                2 => null,
                _ => owner.Tree.Flatten().First(static element => element.Label == "Bern").Id
            };
            Assert.True(owner.Escape(id));
            Assert.False(IsOpen());
            Assert.Equal(inSheet, sheet.IsOpen);
            Assert.Same(node, root.FocusManager.Focused); // the field keeps the keyboard, as with the key
        }
        // Only the reader that was on a suggestion moves: back to the field.
        Assert.Equal([owner.Tree.Find(node)!.Id], sentTo);

        // The next one is the page's (the system navigates back), or the sheet's.
        Assert.Equal(inSheet, owner.Escape(null));
        Assert.False(sheet.IsOpen);
    }

    /// <summary>A page with a button and a field whose list is open (without the focus), then a sheet of either layer, placed or shown over it.</summary>
    private static (SkUiGrid Root, SkUiAutoComplete Field, SkUiTestSurface Surface, Func<bool> IsSheetOpen) ListThenSheet(bool shown, bool core, bool isModal)
    {
        var field = Field();
        var anchor = new SkUiCoreBox();
        var root = new SkUiGrid
        {
            Children = { new SkUiVerticalStackLayout { Children = { field, new SkUiButton { Text = "Page" }, new SkUiCoreHost().SetContent(anchor) } } }
        };
        var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        field.IsOpen = true;
        Func<bool> isOpen = static () => false;
        if (core)
        {
            _ = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreLabel().SetText("Sheet"), sheet =>
            {
                sheet.SetIsModal(isModal);
                isOpen = () => sheet.IsOpen;
            });
        }
        else if (shown)
        {
            _ = SkUiSheet.ShowAsync<string>(root, new SkUiLabel { Text = "Sheet" }, sheet =>
            {
                sheet.IsModal = isModal;
                isOpen = () => sheet.IsOpen;
            });
        }
        else
        {
            var sheet = new SkUiSheet { Content = new SkUiLabel { Text = "Sheet" }, IsModal = isModal };
            root.Children.Add(sheet);
            sheet.IsOpen = true;
            isOpen = () => sheet.IsOpen;
        }
        Frames(surface, 0);
        Assert.True(field.IsOpen);
        Assert.True(isOpen());
        return (root, field, surface, isOpen);
    }

    private static void Frames(SkUiTestSurface surface, double fromMs)
    {
        for (var ms = fromMs; ms < fromMs + 1000; ms += 16)
            surface.Frame(ms);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AReadersEscapeClosesAModalSheetBeforeTheListOfAFieldBehindIt(bool shown, bool core)
    {
        // A sheet placed in a layout is drawn under the list, one shown over the page above it: the reader reaches only the sheet.
        var (root, field, surface, isSheetOpen) = ListThenSheet(shown, core, isModal: true);
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        Assert.DoesNotContain(owner.Tree.Flatten(), static element => element.Label == "Bern");
        Assert.True(owner.Escape(null));
        Assert.Equal((true, false), (field.IsOpen, isSheetOpen()));
        Frames(surface, 1000);
        Assert.True(owner.Escape(null));
        Assert.False(field.IsOpen);
        Frames(surface, 2000);
        _ui.RunPending(); // the shown sheet's task ends
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReadersEscapeLeavesAListUnderASheetThatIsNotModalAlone(bool core)
    {
        var (root, field, surface, isSheetOpen) = ListThenSheet(shown: true, core, isModal: false);
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        int IdOf(string label) => owner.Tree.Flatten().First(element => element.Label == label).Id;

        // From the surface and the page: neither the covered list nor, as without a list, the sheet.
        Assert.False(owner.Escape(null));
        Assert.False(owner.Escape(IdOf("Page")));
        Assert.Equal((true, true), (field.IsOpen, isSheetOpen()));
        // On the list or its field, the list is what the reader means (the page would navigate back).
        Assert.True(owner.Escape(IdOf("Bern")));
        Assert.Equal((false, true), (field.IsOpen, isSheetOpen()));
        field.IsOpen = true;
        surface.Frame(1000);
        Assert.True(owner.Escape(owner.Tree.Find(field)!.Id));
        Assert.Equal((false, true), (field.IsOpen, isSheetOpen()));
        field.IsOpen = true;
        surface.Frame(1016);
        // Opened again, the list is drawn over the sheet and closes first.
        Assert.True(owner.Escape(IdOf("Sheet")));
        Assert.Equal((false, true), (field.IsOpen, isSheetOpen()));
        Assert.True(owner.Escape(IdOf("Sheet")));
        Assert.False(isSheetOpen());
        Frames(surface, 1100);
        _ui.RunPending(); // the sheet's task ends
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AReadersEscapeUnderASheetThatIsNotModalClosesTheListTheReaderIsOn(int on)
    {
        // Two lists the app opened, both under the sheet: the reader's one closes, whichever is on top.
        SkUiAutoComplete[] fields = [Field(), Field()];
        var root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Spacing = 200, Children = { fields[0], fields[1] } } } };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        fields[0].IsOpen = true;
        fields[1].IsOpen = true;
        SkUiSheet? sheet = null;
        _ = SkUiSheet.ShowAsync<string>(root, new SkUiLabel { Text = "Sheet" }, shown =>
        {
            sheet = shown;
            shown.IsModal = false;
        });
        Frames(surface, 0);
        Assert.True(fields[0].IsOpen && fields[1].IsOpen);
        var owner = new SkUiSemanticsOwner(root);
        Assert.False(owner.Escape(null));
        Assert.True(owner.Escape(owner.Tree.Find(fields[on])!.Id));
        Assert.Equal((on != 0, on != 1), (fields[0].IsOpen, fields[1].IsOpen));
        sheet!.IsOpen = false;
        Frames(surface, 1000);
        _ui.RunPending(); // the sheet's task ends
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AListOpenedFromCodeClosesWithTheSheetAroundItsField(bool core, bool dismissed)
    {
        // Without the focus in the field, whose loss closes the list otherwise.
        var (dropdown, sheet, surface) = ListInSheet(core);
        using var _ = surface;
        if (dismissed)
            sheet.Dismiss();
        else
            sheet.Close(null, hasResult: true);
        Assert.False(dropdown.IsShown); // at once, not when the sheet is gone
        Frames(surface, 2000);
        Assert.True(sheet.IsClosed);
        Assert.False(dropdown.IsShown);
        _ui.RunPending(); // the shown sheet's task ends
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BackClosesTheListThenTheSheetAroundItsField(bool core, bool sheetFirst)
    {
        // The last to register for Back is asked first: the list, or the sheet when the list opened before the sheet was laid out.
        var (dropdown, sheet, surface) = ListInSheet(core);
        using var _ = surface;
        Assert.True(sheetFirst ? sheet.OnBackPressed() : dropdown.OnBackPressed());
        Assert.False(dropdown.IsShown);
        Assert.True(sheet.IsOpenOrOpening);
        Assert.False(dropdown.OnBackPressed());
        Assert.True(sheet.OnBackPressed());
        Frames(surface, 2000);
        Assert.True(sheet.IsClosed);
        _ui.RunPending(); // the shown sheet's task ends
    }

    [Fact]
    public void ALateAnswerDoesNotOpenTheListOfAFieldWhoseSheetClosed()
    {
        var answer = new TaskCompletionSource<IReadOnlyList<object>>();
        var field = new SkUiAutoComplete { DebounceMilliseconds = 0, SuggestionsProvider = (_, _) => answer.Task };
        var sheet = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { field } } };
        var root = new SkUiGrid { Children = { sheet } };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        sheet.IsOpen = true;
        Frames(surface, 0);
        field.IsOpen = true; // from code, without the focus
        Assert.True(field.IsOpen);
        Assert.False(field.Dropdown.IsShown); // awaiting the answer
        sheet.IsOpen = false;
        Assert.False(field.IsOpen);
        Frames(surface, 1000);
        answer.SetResult(["Paris"]);
        _ui.RunPending();
        surface.Frame(2000);
        Assert.False(field.Dropdown.IsShown);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetOpenedAgainAsItsListClosesStaysOpen(bool core)
    {
        SkUiSheet? sheet = null;
        SkUiCoreSheet? coreSheet = null;
        var (dropdown, controller, surface) = ListInSheet(core, onListClosed: () =>
        {
            if (sheet is not null)
                sheet.IsOpen = true;
            coreSheet?.SetIsOpen(true);
        }, shown => (sheet, coreSheet) = (shown as SkUiSheet, shown as SkUiCoreSheet));
        using var _ = surface;
        if (core)
            coreSheet!.SetIsOpen(false);
        else
            sheet!.IsOpen = false;
        Frames(surface, 2000);
        Assert.False(dropdown.IsShown);
        Assert.True(controller.IsOpenOrOpening);
        Assert.True(core ? coreSheet!.IsOpen : sheet!.IsOpen);
        controller.Dismiss();
        Frames(surface, 3000);
        _ui.RunPending(); // the shown sheet's task ends
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BackLeavesAListOutOfReachAlone(bool isModal)
    {
        var (root, field, surface, isSheetOpen) = ListThenSheet(shown: true, core: false, isModal);
        using var _ = surface;
        Assert.False(field.Dropdown.OnBackPressed());
        Assert.Equal((true, true), (field.IsOpen, isSheetOpen()));
        root.SurfaceOverlay.Shown.OfType<ISkUiSheetPane>().Single().SheetController.Dismiss();
        Frames(surface, 1000);
        Assert.True(field.Dropdown.OnBackPressed()); // in reach again
        Assert.False(field.IsOpen);
        _ui.RunPending(); // the sheet's task ends
    }

    /// <summary>
    /// Over a modal sheet, a sheet that is not modal: Back closes what is on top, whichever of the two has the list. A screen reader reads
    /// the modal sheet only, so its escape closes the list there.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void BackClosesWhatIsOnTopOfAModalSheet(bool listInUpper, bool sheetFirst)
    {
        var (root, _, field, sheet, surface) = PageWithSheet();
        using var __ = surface;
        var other = new SkUiSheet();
        root.Children.Add(other);
        var (modal, upper) = listInUpper ? (other, sheet) : (sheet, other);
        upper.IsModal = false;
        modal.IsOpen = true;
        if (listInUpper)
            upper.IsOpen = true;
        Frames(surface, 0);
        field.IsOpen = true;
        upper.IsOpen = true;
        Frames(surface, 1000);
        var list = LayerOf(field);
        AssertShown(root, listInUpper ? [modal, upper, list] : [modal, list, upper]);

        Back();
        Assert.Equal((!listInUpper, listInUpper, true), (field.IsOpen, upper.IsOpen, modal.IsOpen));
        Frames(surface, 2000);
        Back();
        Assert.Equal((false, false, true), (field.IsOpen, upper.IsOpen, modal.IsOpen));
        Frames(surface, 3000);
        Back();
        Assert.False(modal.IsOpen);

        // The last to register for Back is asked first, and the next one when it does not take it.
        void Back()
        {
            var controller = ((ISkUiSheetPane)modal).SheetController;
            Assert.True(sheetFirst ? controller.OnBackPressed() || field.Dropdown.OnBackPressed() : field.Dropdown.OnBackPressed() || controller.OnBackPressed());
        }
    }

    [Fact]
    public void AReadersEscapeClosesTheListOfTheModalSheetUnderASheetThatIsNotModal()
    {
        var (root, _, field, sheet, surface) = PageWithSheet();
        using var __ = surface;
        var upper = new SkUiSheet { IsModal = false };
        root.Children.Add(upper);
        sheet.IsOpen = true;
        Frames(surface, 0);
        field.IsOpen = true;
        upper.IsOpen = true;
        Frames(surface, 1000);
        Assert.True(new SkUiSemanticsOwner(root).Escape(null));
        Assert.Equal((false, true, true), (field.IsOpen, upper.IsOpen, sheet.IsOpen));
    }

    /// <summary>A field in an open modal sheet of either layer, its list opened from code without the focus.</summary>
    private static (SkUiAutoCompleteDropdown Dropdown, SkUiSheetController Sheet, SkUiTestSurface Surface) ListInSheet(bool core, Action? onListClosed = null, Action<object>? onSheet = null)
    {
        var anchor = new SkUiCoreBox();
        var root = new SkUiGrid { Children = { new SkUiCoreHost().SetContent(anchor) } };
        var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        SkUiAutoCompleteDropdown dropdown;
        SkUiSheetController controller = null!;
        Action open;
        if (core)
        {
            var field = new SkUiCoreAutoComplete().SetItemsSource(new[] { "Basel", "Bern" });
            dropdown = field.Dropdown;
            open = () => field.SetIsOpen(true);
            field.PropertyChanged += (_, args) => RunOnClosed(args.PropertyName, field.IsOpen);
            _ = SkUiCoreSheet.ShowAsync<string>(anchor, field, sheet =>
            {
                controller = ((ISkUiSheetPane)sheet).SheetController;
                onSheet?.Invoke(sheet);
            });
        }
        else
        {
            var field = Field();
            dropdown = field.Dropdown;
            open = () => field.IsOpen = true;
            var sheet = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { field } } };
            field.PropertyChanged += (_, args) => RunOnClosed(args.PropertyName, field.IsOpen);
            controller = ((ISkUiSheetPane)sheet).SheetController;
            onSheet?.Invoke(sheet);
            root.Children.Add(sheet);
            sheet.IsOpen = true;
        }
        Frames(surface, 0);
        open();
        surface.Frame(1000);
        Assert.True(dropdown.IsShown);
        return (dropdown, controller, surface);

        void RunOnClosed(string? property, bool isOpen)
        {
            if (property == nameof(SkUiAutoComplete.IsOpen) && !isOpen)
                onListClosed?.Invoke();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReadersEscapeInASheetThatIsNotModalClosesItBeforeTheListUnderIt(bool core)
    {
        var (root, field, surface, isSheetOpen) = ListThenSheet(shown: true, core, isModal: false);
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        Assert.True(owner.Escape(owner.Tree.Flatten().First(static element => element.Label == "Sheet").Id));
        Assert.Equal((true, false), (field.IsOpen, isSheetOpen()));
        Frames(surface, 1000);
        Assert.True(owner.Escape(null)); // nothing covers the list now
        Assert.False(field.IsOpen);
        _ui.RunPending(); // the sheet's task ends
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void AReadersEscapeAgainWhileTheSheetAboveSlidesAwayClosesTheList(bool core, bool isModal)
    {
        var field = Field();
        var anchor = new SkUiCoreBox();
        var root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Children = { field, new SkUiCoreHost().SetContent(anchor) } } } };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        field.IsOpen = true;
        if (core)
            _ = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreLabel().SetText("Shown"), shown => shown.SetIsModal(isModal));
        else
            _ = SkUiSheet.ShowAsync<string>(root, new SkUiLabel { Text = "Shown" }, shown => shown.IsModal = isModal);
        for (var ms = 0; ms < 1000; ms += 16)
            surface.Frame(ms);
        var owner = new SkUiSemanticsOwner(root);
        var inside = owner.Tree.Flatten().First(static element => element.Label == "Shown").Id;
        Assert.True(owner.Escape(inside));
        Assert.True(field.IsOpen); // the sheet above it first
        surface.Frame(1016);
        surface.Frame(1032);
        Assert.NotNull(owner.Tree.Find(inside)); // the reader is still on it
        Assert.True(owner.Escape(inside)); // not left to the page, which would navigate back
        Assert.False(field.IsOpen);
        for (var ms = 1048; ms < 2000; ms += 16)
            surface.Frame(ms);
        _ui.RunPending(); // the sheet's task ends
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuggestionsOfAFieldInAModalSheetAreReadWithTheSheet(bool core)
    {
        // The list is drawn beside the sheet, on the overlay: readers, who read only the topmost modal sheet, found no suggestions.
        var field = Field();
        var twin = new SkUiCoreAutoComplete().SetItemsSource(Cities);
        twin.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        var anchor = new SkUiCoreBox();
        var root = new SkUiGrid { Children = { new SkUiButton { Text = "Page" }, new SkUiCoreHost().SetContent(anchor) } };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        if (core)
            _ = SkUiCoreSheet.ShowAsync<string>(anchor, twin, static sheet => sheet.SetTitle("Form"));
        else
            _ = SkUiSheet.ShowAsync<string>(root, field, static sheet => sheet.Title = "Form");
        for (var ms = 0; ms < 1000; ms += 16)
            surface.Frame(ms);
        var owner = new SkUiSemanticsOwner(root);
        Assert.True(core ? twin.Focus() : field.Focus());
        Assert.DoesNotContain(owner.Tree.Flatten(), static element => element.Label == "Bern");
        Type(root, "b");
        surface.Frame(1100);

        var read = owner.Tree.Flatten().Select(static element => element.Label).ToList();
        Assert.Contains("Form", read);
        Assert.Contains("Basel", read);
        Assert.DoesNotContain("Page", read); // the page stays out
        // Found under a finger, and chosen.
        var bern = owner.Tree.Flatten().First(static element => element.Label == "Bern");
        Assert.Equal(bern.Id, owner.Tree.HitTest(bern.Bounds.Center)!.Id);
        Assert.True(owner.Perform(bern.Id, SkUiSemanticsActions.Activate));
        Assert.Equal("Bern", core ? twin.Text : field.Text);
        Assert.DoesNotContain(owner.Tree.Flatten(), static element => element.Label == "Basel");
        Assert.True(owner.Tree.HasModalPane);

        Assert.True(owner.Escape(null));
        for (var ms = 1200; ms < 2200; ms += 16)
            surface.Frame(ms);
        _ui.RunPending(); // the sheet's task ends
        Assert.Contains(owner.Tree.Flatten(), static element => element.Label == "Page");
    }

    [Fact]
    public void SuggestionsOfAFieldBehindAModalSheetAreNotReadWithIt()
    {
        var field = Field();
        var sheet = new SkUiSheet { Content = new SkUiLabel { Text = "Sheet" } };
        var root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Children = { field } }, sheet } };
        using var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame(0);
        field.IsOpen = true;
        surface.Frame(16);
        var owner = new SkUiSemanticsOwner(root);
        Assert.Contains(owner.Tree.Flatten(), static element => element.Label == "Bern");
        sheet.IsOpen = true;
        for (var ms = 32; ms < 1000; ms += 16)
            surface.Frame(ms);
        Assert.True(field.IsOpen);
        Assert.Contains(owner.Tree.Flatten(), static element => element.Label == "Sheet");
        Assert.DoesNotContain(owner.Tree.Flatten(), static element => element.Label == "Bern");
    }

    [Fact]
    public void ScreenReadersHearTheSuggestionTheKeysMoveTo()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        var read = new List<(string Text, SkUiLiveRegion Politeness)>();
        owner.Announcement += (_, text, politeness) => read.Add((text, politeness));
        field.Focus();
        Type(root, "lu");
        read.Clear();
        Key(root, SkUiKey.Down);
        var first = field.Dropdown.HighlightedSuggestion!.Value.Text;
        Key(root, SkUiKey.Down);
        var second = field.Dropdown.HighlightedSuggestion!.Value.Text;
        Assert.NotEqual(first, second);
        // Two suggestions: the highlight stays on the last one, which is not read again.
        Key(root, SkUiKey.Down);
        Key(root, SkUiKey.Up);
        Key(root, SkUiKey.Up);
        Assert.Equal(-1, field.Dropdown.Highlighted);
        Assert.Equal([(first, SkUiLiveRegion.Assertive), (second, SkUiLiveRegion.Assertive), (first, SkUiLiveRegion.Assertive)], read);
    }

    [Fact]
    public void APresenterOfTheAppsShowsTheListAnchored()
    {
        var presenter = new HoldingPresenter();
        var (root, field, surface) = Page(new SkUiAutoComplete { PopupPresenter = presenter });
        using var _ = surface;
        field.Focus();
        Type(root, "lu");
        var request = Assert.Single(presenter.Requests);
        Assert.Equal(SkUiPopupPlacement.Anchored, request.Placement);
        Assert.Same(field.Dropdown.Popup, request.Content);
        Assert.False(root.SurfaceOverlay.HasViews);
        // It moves with the suggestions.
        Type(root, "g");
        Assert.Equal(SkUiLook.Current.PopupItemHeight, request.Bounds.Height, 1);
        // Dismissed by the presenter: IsOpen follows.
        presenter.Dismiss();
        _ui.RunPending();
        Assert.False(field.IsOpen);
        Assert.Null(field.Dropdown.Popup);
        // Closed by the control: the presenter's token is cancelled.
        Type(root, "x");
        field.Text = "b";
        field.IsOpen = true;
        var second = presenter.Requests[^1];
        field.IsOpen = false;
        Assert.True(second.CloseRequested.IsCancellationRequested);
    }

    private sealed class HoldingPresenter : ISkUiPopupPresenter
    {
        private TaskCompletionSource? _shown;

        public List<SkUiPopupRequest> Requests { get; } = [];

        public async Task ShowAsync(SkUiPopupRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            request.BoundsChanged += (_, _) => { };
            _shown = new TaskCompletionSource();
            await using var _ = cancellationToken.Register(() => _shown.TrySetResult());
            await _shown.Task;
        }

        public void Dismiss() => _shown?.TrySetResult();
    }

    private sealed class CountryModel : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public object? Country
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Country)));
            }
        }
    }
}
