using System.Globalization;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.21 U (D3 in docs/archive/ImplementationPlan-1.21.md): an autocomplete's <see cref="SkUiAutoCompletePresentation.Sheet"/>
/// presentation on both layers. Focusing the field opens a full-height sheet with a field of its own, focused, and the list under
/// it; typing there suggests; a choice writes back; closing it keeps free text, or without free text only an item's text, and
/// otherwise leaves the field's text; <c>IsOpen</c>; <c>Auto</c> on phones; an app's presenter still gets the dropdown.
/// </summary>
public sealed class AutoCompleteSheetTests : IDisposable
{
    private static readonly string[] Cities = ["Zürich", "Zug", "Bern", "Basel", "Lausanne", "Lugano", "Luzern", "Geneva"];
    private static long _pointer = 240_000;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public AutoCompleteSheetTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
        _ui.Dispose();
    }

    private static (SkUiVerticalStackLayout Root, SkUiAutoComplete Field, SkUiTestSurface Surface) Page(Action<SkUiAutoComplete>? configure = null)
    {
        var field = new SkUiAutoComplete
        {
            FontFamily = SkUiTestHelpers.BundledFontFamily,
            ItemsSource = Cities,
            Placeholder = "City",
            SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet
        };
        configure?.Invoke(field);
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { field, new SkUiButton { Text = "Other" } } };
        var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        return (root, field, surface);
    }

    private static void Type(SkUiView root, string text)
    {
        foreach (var character in text)
            root.FocusManager.KeyDown(character == ' ' ? SkUiKey.Space : SkUiKey.Character, character: character);
    }

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    private static void Settle(SkUiTestSurface surface)
    {
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(frame * 16);
    }

    private static string[] Shown(SkUiAutoCompleteSheet sheet) =>
        sheet.List is { } list ? [.. list.Suggestions.Select(static suggestion => suggestion.Text)] : [];

    private static Rect Bounds(object element) => SkUiDiagnostics.GetRootBounds(element) ?? Rect.Zero;

    /// <summary>Taps the list's row <paramref name="index"/>.</summary>
    private static void TapRow(SkUiView root, SkUiAutoCompleteSheet sheet, int index)
    {
        var list = Bounds(sheet.List!);
        Tap(root, new Point(list.Center.X, list.Top + SkUiLook.Current.PopupItemHeight * (index + 0.5)));
    }

    /// <summary>
    /// The list ends where the soft keyboard begins, however the platform reports it (iOS: the keyboard the focused field is kept
    /// above; Android: one its window's soft input mode handles), and is as tall as the sheet again without it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheListEndsAboveTheSoftKeyboard(bool covering)
    {
        var (root, field, surface) = Page(field => field.MinimumPrefixLength = 0);
        using var _ = surface;
        Action<double> report = covering ? root.FocusManager.SetCoveringKeyboardTop : root.FocusManager.SetKeyboardTop;
        field.Focus();
        Settle(surface);
        var sheet = field.Sheet;
        var full = Bounds(sheet.List!);
        Assert.True(full.Bottom > 700);

        report(500);
        SettleReveal();
        Assert.Equal(500, Bounds(sheet.List!).Bottom, 1);
        Assert.Equal(full.Top, Bounds(sheet.List!).Top, 1);

        report(double.PositiveInfinity);
        SettleReveal();
        Assert.Equal(full, Bounds(sheet.List!));

        // Closed with the keyboard up: a sheet opened again starts from the keyboard there is.
        report(500);
        field.IsOpen = false;
        SettleReveal();
        field.IsOpen = true;
        SettleReveal();
        Assert.Equal(500, Bounds(field.Sheet.List!).Bottom, 1);

        // The focused field is scrolled above the keyboard by queued steps: the first report's too must have run.
        void SettleReveal()
        {
            Settle(surface);
            _ui.RunPending();
            Settle(surface);
        }
    }

    [Fact]
    public void FocusOpensTheSheetWhoseOwnFieldSuggests()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        Assert.True(field.Focus());
        Settle(surface);
        var sheet = field.Sheet;
        Assert.True(sheet.IsShown);
        Assert.True(field.IsOpen);
        Assert.False(field.Dropdown.IsShown);
        Assert.Contains(root.SurfaceOverlay.Views, view => ReferenceEquals(view, sheet.View));
        // The sheet's field took focus from the control's, with its placeholder and font.
        Assert.True(sheet.Field!.IsFocused);
        Assert.False(field.IsFocused);
        Assert.Equal("City", sheet.Field.Placeholder);
        Assert.Equal(SkUiTestHelpers.BundledFontFamily, sheet.Field.FontFamily);
        // At full height, the field at its top and the list under it.
        Assert.True(Bounds(sheet.Field).Top < 120, $"{Bounds(sheet.Field)}");
        Assert.True(Bounds(sheet.List!).Top >= Bounds(sheet.Field).Bottom - 0.5);

        Type(root, "lu");
        surface.Frame(1000);
        Assert.Equal(["Lugano", "Luzern"], Shown(sheet));
        Assert.Equal("lu", sheet.Text);
        Assert.True(string.IsNullOrEmpty(field.Text)); // the control's field waits for a choice or the close
        Type(root, "x");
        Assert.Empty(Shown(sheet));
        Assert.True(sheet.IsShown); // no suggestions: the sheet stays, the field is still typed in
        Assert.True(field.IsOpen);
    }

    [Fact]
    public void TheSheetsFieldSelectsAllAndShrinksAsTheControlsField()
    {
        var (root, field, surface) = Page(control =>
        {
            control.Text = "lu";
            control.SelectsAllOnFocus = true;
            control.ShrinkToFit = true;
            control.MinimumFontScale = 0.7;
            control.Label = "City";
            control.LabelMode = SkUiFieldLabelMode.Always;
            control.LabelColor = Colors.Red;
            control.ShowsCharacterCount = true;
        });
        using var _ = surface;
        Assert.True(field.Focus());
        Settle(surface);
        var sheetField = field.Sheet.Field!;
        Assert.Equal((true, 0.7), (sheetField.ShrinkToFit, sheetField.MinimumFontScale));
        Assert.Equal(("City", SkUiFieldLabelMode.Always, Colors.Red, true),
            (sheetField.Label, sheetField.LabelMode, sheetField.LabelColor, sheetField.ShowsCharacterCount));
        Assert.Equal("lu", sheetField.Model.Editor.SelectedText);
        Type(root, "g");
        Assert.Equal("g", field.Sheet.Text);
    }

    [Fact]
    public void TheSheetsFieldLimitsInputAndShowsTextAsTheControlsField()
    {
        var features = SkUiFontFeatures.Parse("tnum");
        var (root, field, surface) = Page(control =>
        {
            control.MaxLength = 4;
            control.CaretColor = Colors.Red;
            control.SelectionColor = Colors.Orange;
            control.PlaceholderFontAttributes = FontAttributes.Italic;
            control.PlaceholderFontFamily = SkUiTestHelpers.BundledFontFamily;
            control.FontFeatures = features;
            control.VerticalTextAlignment = TextAlignment.End;
            control.SetInputFormatters(new SkUiFilteringFormatter("[A-Za-z]"));
        });
        using var _ = surface;
        Assert.True(field.Focus());
        Settle(surface);
        var sheetField = field.Sheet.Field!;
        Assert.Equal(4, sheetField.MaxLength);
        Assert.Equal(Colors.Red, sheetField.CaretColor);
        Assert.Equal(Colors.Orange, sheetField.SelectionColor);
        Assert.Equal(FontAttributes.Italic, sheetField.PlaceholderFontAttributes);
        Assert.Equal(SkUiTestHelpers.BundledFontFamily, sheetField.PlaceholderFontFamily);
        Assert.Equal(features, sheetField.FontFeatures);
        Assert.Equal(TextAlignment.End, sheetField.VerticalTextAlignment);
        // What the user types in the sheet is filtered and cut as in the control.
        Type(root, "L4u-sanne");
        Assert.Equal("Lusa", sheetField.Text); // the digit and the dash filtered out, then cut at 4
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
        Settle(surface);
        Type(root, "z");
        surface.Frame(1000);
        read.Clear();
        root.FocusManager.KeyDown(SkUiKey.Down);
        root.FocusManager.KeyDown(SkUiKey.Down);
        root.FocusManager.KeyDown(SkUiKey.Up);
        Assert.Equal([("Zürich", SkUiLiveRegion.Assertive), ("Zug", SkUiLiveRegion.Assertive), ("Zürich", SkUiLiveRegion.Assertive)], read);
    }

    [Fact]
    public void AChoiceWritesBackAndClosesTheSheet()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var chosen = new List<string>();
        field.SuggestionChosen += (_, args) => chosen.Add(args.Text);
        field.Focus();
        Settle(surface);
        Type(root, "z");
        surface.Frame(1000);
        TapRow(root, field.Sheet, 1);
        Assert.Equal("Zug", field.Text);
        Assert.Equal("Zug", field.SelectedItem);
        Assert.Equal(["Zug"], chosen);
        Assert.False(field.IsOpen);
        Assert.False(field.Sheet.IsShown);
        Settle(surface);
        Assert.False(root.SurfaceOverlay.HasViews);

        // The return key chooses the highlighted row (Down highlights the first).
        field.Focus();
        Settle(surface);
        Assert.Equal("Zug", field.Sheet.Text);
        root.FocusManager.KeyDown(SkUiKey.Backspace);
        root.FocusManager.KeyDown(SkUiKey.Backspace);
        surface.Frame(2000);
        Assert.Equal(["Zürich", "Zug"], Shown(field.Sheet));
        root.FocusManager.KeyDown(SkUiKey.Down);
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal("Zürich", field.Text);
        Assert.False(field.Sheet.IsShown);
    }

    [Fact]
    public void ClosingKeepsFreeTextOrOnlyAnItemsText()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.SelectedItem = "Bern";
        Assert.Equal("Bern", field.Text);

        // Free text: Escape closes the sheet and the field takes what was typed, letting go of the item.
        field.Focus();
        Settle(surface);
        root.FocusManager.KeyDown(SkUiKey.Character, character: 'x');
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        Settle(surface);
        Assert.False(field.Sheet.IsShown);
        Assert.False(field.IsOpen);
        Assert.Equal("Bernx", field.Text);
        Assert.Null(field.SelectedItem);
        Assert.False(root.SurfaceOverlay.HasViews);

        // Without free text: closing it as Back does (a full-height sheet leaves no scrim in the default look), text that is no
        // item's leaves the field as it was.
        field.AllowsFreeText = false;
        field.SelectedItem = "Bern";
        field.Focus();
        Settle(surface);
        Type(root, "zz");
        field.Sheet.View!.Dismiss();
        Settle(surface);
        Assert.False(field.Sheet.IsShown);
        Assert.Equal("Bern", field.Text);
        Assert.Equal("Bern", field.SelectedItem);

        // An item's text (case aside) selects it.
        field.Focus();
        Settle(surface);
        field.Sheet.Field!.Text = "basel";
        field.Sheet.View!.Dismiss();
        Settle(surface);
        Assert.Equal("Basel", field.Text);
        Assert.Equal("Basel", field.SelectedItem);
    }

    [Fact]
    public void IsOpenOpensTheSheetWithEverySuggestionAndClosesItLeavingTheText()
    {
        var (root, field, surface) = Page(field => field.Text = "Ge");
        using var _ = surface;
        field.IsOpen = true;
        Settle(surface);
        Assert.True(field.Sheet.IsShown);
        Assert.Equal(["Geneva"], Shown(field.Sheet));
        field.Sheet.Field!.Text = "Gen";
        field.IsOpen = false;
        Settle(surface);
        Assert.False(field.Sheet.IsShown);
        Assert.Equal("Ge", field.Text); // the app closed it: nothing is written
        Assert.False(root.SurfaceOverlay.HasViews);

        // Disabling the field closes it too.
        field.Focus();
        Settle(surface);
        Assert.True(field.Sheet.IsShown);
        field.IsEnabled = false;
        Assert.False(field.Sheet.IsShown);
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void ASheetReopenedWhileTheLastOneClosesLeavesNothingBehind()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.IsOpen = true;
        Settle(surface);
        var first = field.Sheet.List!;
        field.IsOpen = false; // closing: its motion runs
        surface.Frame(2000);
        field.IsOpen = true;
        var second = field.Sheet.List!;
        Assert.NotSame(first, second);
        field.IsOpen = false;
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.Null(first.List.ItemsSource); // each sheet released its own list
        Assert.Null(second.List.ItemsSource);
    }

    /// <summary>
    /// The sheet the control closed is still on its way out: the field focused then (or <c>IsOpen</c> set) opens a new one, with the focus
    /// in its field. The closing sheet, which was the modal pane, used to keep the focus from both.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASheetReopenedWhileTheLastOneClosesTakesTheFocus(bool byFocus)
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.Focus();
        Settle(surface);
        var first = field.Sheet.View!;
        field.IsOpen = false;
        surface.Frame(2000);
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosing);

        if (byFocus)
            Assert.True(field.Focus());
        else
            field.IsOpen = true;
        Assert.True(field.Sheet.IsShown);
        Assert.NotSame(first, field.Sheet.View);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosed);
        Assert.True(field.IsOpen);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
    }

    /// <summary>The user's own closing counts as done once the field has the focus again: the next sheet starts from the text it left.</summary>
    [Fact]
    public void ASheetFocusedAgainWhileTheUserClosesItOpensWithTheTextLeft()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.SelectedItem = "Bern";
        field.Focus();
        Settle(surface);
        root.FocusManager.KeyDown(SkUiKey.Character, character: 'x');
        var first = field.Sheet.View!;
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        surface.Frame(2000);
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosing);

        Assert.True(field.Focus());
        Assert.NotSame(first, field.Sheet.View);
        Assert.Equal("Bernx", field.Text);
        Assert.Null(field.SelectedItem);
        Assert.Equal("Bernx", field.Sheet.Text);
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosed);
        Assert.True(field.IsOpen);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        field.IsOpen = false;
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(5000 + frame * 16);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void AFieldDisabledAsTheDismissalSettlesOpensNoSheet()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.Focus();
        Settle(surface);
        root.FocusManager.KeyDown(SkUiKey.Character, character: 'x');
        field.TextChanged += (_, _) => field.IsEnabled = false;
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        surface.Frame(2000);
        field.Focus();
        Assert.False(field.IsEnabled);
        Assert.False(field.Sheet.IsShown);
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void FocusMovedOnAsTheDismissalSettlesOpensNoSheet()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var other = (SkUiButton)root.Children[1];
        field.Focus();
        Settle(surface);
        root.FocusManager.KeyDown(SkUiKey.Character, character: 'x');
        field.TextChanged += (_, _) => Assert.True(other.Focus());
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        surface.Frame(2000);
        field.Focus();
        Assert.True(other.IsFocused);
        Assert.False(field.Sheet.IsShown);
        Assert.False(field.IsOpen);
    }

    /// <summary>The usual way to close a sheet on a phone: the field focused while it slides out opens the next one.</summary>
    [Fact]
    public void AFieldFocusedWhileItsSheetIsFlungAwayOpensANewOne()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.Focus();
        Settle(surface);
        var first = field.Sheet.View!;
        FlingAway(surface, first);

        Assert.True(field.Focus());
        Assert.True(field.Sheet.IsShown);
        Assert.NotSame(first, field.Sheet.View);
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosed);
        Assert.True(field.IsOpen);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
    }

    /// <summary>
    /// The control lets go of a flung sheet (its page disabled, or its next sheet opened): that sheet closes for good. Nothing holds it any
    /// more, so it must not come back when something stops the fling's motion.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFlungSheetTheFieldLetGoOfDoesNotComeBack(bool focusedAgain)
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        field.Focus();
        Settle(surface);
        var first = field.Sheet.View!;
        FlingAway(surface, first);
        if (focusedAgain)
        {
            Assert.True(field.Focus());
            Assert.NotSame(first, field.Sheet.View);
        }
        root.IsEnabled = false;
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        root.IsEnabled = true;
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(5000 + frame * 16);
        Assert.False(first.IsOpen);
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosed);
        Assert.NotSame(first, root.ModalPane);
        Assert.DoesNotContain(first, root.SurfaceOverlay.Shown);
    }

    /// <summary>Flings the sheet down and draws two frames: it is on its way out.</summary>
    private static void FlingAway(SkUiTestSurface surface, SkUiSheet sheet)
    {
        var top = 800 - sheet.Position;
        var id = ++_pointer;
        surface.Root.Touch(new(id, SkUiTouchAction.Pressed, new Point(200, top + 10), TimeSpan.FromMilliseconds(2000)));
        for (var step = 1; step <= 5; step++)
            surface.Root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, top + 10 + step * 40), TimeSpan.FromMilliseconds(2000 + step * 10)));
        surface.Root.Touch(new(id, SkUiTouchAction.Released, new Point(200, top + 210), TimeSpan.FromMilliseconds(2060)));
        surface.Frame(2070);
        surface.Frame(2086);
        Assert.InRange(sheet.Position, 50, 790);
    }

    [Fact]
    public void FocusMovesToTheSheetsFieldAsTheLastFocusChange()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var changes = new List<ISkUiAccessibleNode?>();
        root.FocusManager.FocusChanged += changes.Add;
        field.Focus();
        Settle(surface);
        var sheetField = field.Sheet.Field!;
        Assert.True(sheetField.IsFocused);
        Assert.Same(sheetField, root.FocusManager.Focused);
        // The control's focus ended inside its own change (it gave focus to the sheet's field): it is not reported last.
        Assert.Same(sheetField, changes[^1]);
        Assert.DoesNotContain(changes, node => ReferenceEquals(node, field));
    }

    [Fact]
    public void AutoIsASheetOnPhonesAndAPresenterStillGetsTheDropdown()
    {
        var (root, field, surface) = Page(field => field.SuggestionsPresentation = SkUiAutoCompletePresentation.Auto);
        using var _ = surface;
        DefaultSkUiLook.PhoneOverride.Value = false;
        try
        {
            field.Focus();
            Type(root, "lu");
            Assert.False(field.Sheet.IsShown);
            Assert.True(field.Dropdown.IsShown);
            field.Unfocus();
            Assert.False(field.IsOpen);

            DefaultSkUiLook.PhoneOverride.Value = true;
            field.Focus();
            Settle(surface);
            Assert.True(field.Sheet.IsShown);
            field.IsOpen = false;
            Settle(surface);

            // An app's presenter wins over the presentation.
            field.PopupPresenter = new SkUiSheetPopupPresenter();
            field.SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet;
            field.Focus();
            Assert.False(field.Sheet.IsShown);
            Assert.True(field.IsFocused);
        }
        finally
        {
            DefaultSkUiLook.PhoneOverride.Value = null;
        }
    }

    [Fact]
    public void TheCoreTwinOpensTheSameSheet()
    {
        var core = new SkUiCoreAutoComplete().SetItemsSource(Cities).SetSuggestionsPresentation(SkUiAutoCompletePresentation.Sheet);
        core.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        Assert.ThrowsAny<ArgumentException>(() => core.SetSuggestionsPresentation((SkUiAutoCompletePresentation)7));
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { new SkUiCoreHost().SetContent(core) } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        var changes = new List<string?>();
        core.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        core.Focus();
        Settle(surface);
        Assert.True(core.Sheet.IsShown);
        Assert.True(core.IsOpen);
        Type(root, "lu");
        surface.Frame(1000);
        Assert.Equal(["Lugano", "Luzern"], Shown(core.Sheet));
        TapRow(root, core.Sheet, 1);
        Assert.Equal("Luzern", core.Text);
        Assert.Equal("Luzern", core.SelectedItem);
        Assert.False(core.IsOpen);
        Assert.Contains(nameof(SkUiCoreAutoComplete.IsOpen), changes);
        surface.Frame(2000);
        core.Focus(); // the first one is still on its way out
        Assert.True(core.Sheet.IsShown);
        Assert.Same(core.Sheet.Field, root.FocusManager.Focused);
        core.SetIsOpen(false);
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    /// <summary>
    /// The control is inside an open modal sheet, which keeps the focus in it until the suggestion sheet above it is the modal pane: the
    /// suggestion sheet's own field takes the focus all the same, as it opens, on the first open and each time after.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InsideAnotherModalSheetTheSheetsFieldTakesTheFocus(bool core)
    {
        SkUiAutoComplete? field = null;
        SkUiCoreAutoComplete? twin = null;
        SkUiView content;
        if (core)
        {
            twin = new SkUiCoreAutoComplete().SetItemsSource(Cities).SetSuggestionsPresentation(SkUiAutoCompletePresentation.Sheet);
            twin.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
            content = new SkUiCoreHost().SetContent(twin);
        }
        else
            content = field = new SkUiAutoComplete
            {
                FontFamily = SkUiTestHelpers.BundledFontFamily,
                ItemsSource = Cities,
                SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet
            };
        var outer = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { content, new SkUiButton { Text = "Other" } } } };
        var root = new SkUiGrid { Children = { new SkUiButton { Text = "Page" }, outer } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        outer.IsOpen = true;
        var time = 0;
        Run();
        Assert.Same(outer, root.ModalPane);

        for (var open = 0; open < 3; open++)
        {
            Assert.True(field?.Focus() ?? twin!.Focus());
            var sheet = field?.Sheet ?? twin!.Sheet;
            Assert.True(sheet.IsShown);
            Assert.Same(sheet.Field, root.FocusManager.Focused);
            Run();
            Assert.Same(sheet.View, root.ModalPane);
            Assert.Same(sheet.Field, root.FocusManager.Focused);
            Assert.Null(((ISkUiSheetPane)sheet.View!).SheetController.FocusBefore); // the control gave its focus up: it would open the sheet again
            Type(root, "lu");
            Run();
            Assert.Equal("lu", sheet.Text);

            // The control closes it: the outer sheet is the modal pane again, and nothing opens the suggestions by itself.
            if (field is not null)
                field.IsOpen = false;
            else
                twin!.SetIsOpen(false);
            Run();
            Assert.False(sheet.IsShown);
            Assert.True(outer.IsOpen);
            Assert.Same(outer, root.ModalPane);
        }

        void Run()
        {
            for (var frame = 0; frame < 60; frame++)
                surface.Frame(time += 16);
        }
    }

    /// <summary>
    /// The sheet the app opens takes the focus from what had it, whose handler closes the sheet (or disables the control) before the
    /// sheet's field has the focus: nothing stays open, on both layers, and the focus is back where it was.
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ASheetClosedByTheHandlerOfTheFocusItTakesLeavesNothingOpen(bool core, bool disables)
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var twin = new SkUiCoreAutoComplete().SetItemsSource(Cities).SetSuggestionsPresentation(SkUiAutoCompletePresentation.Sheet);
        twin.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        root.Children.Add(new SkUiCoreHost().SetContent(twin));
        var other = new SkUiEntry();
        root.Children.Add(other);
        surface.Frame();
        Assert.True(other.Focus());
        other.Unfocused += (_, _) =>
        {
            if (core && disables)
                twin.SetIsEnabled(false);
            else if (core)
                twin.SetIsOpen(false);
            else if (disables)
                field.IsEnabled = false;
            else
                field.IsOpen = false;
        };
        if (core)
            twin.SetIsOpen(true);
        else
            field.IsOpen = true;
        AssertClosed();
        Settle(surface);
        AssertClosed();
        Assert.Null(root.ModalPane);
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.Same(other, root.FocusManager.Focused);
        Assert.True(other.IsFocused);

        void AssertClosed()
        {
            Assert.False(core ? twin.IsOpen : field.IsOpen);
            Assert.False(core ? twin.Sheet.IsShown : field.Sheet.IsShown);
        }
    }

    /// <summary>What had the focus opens another modal sheet as it loses it: the suggestion sheet's field gets the focus once that one closes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASheetOpenedByTheHandlerOfTheFocusItTakesGivesItToTheField(bool withEntry)
    {
        var (page, field, surface) = Page();
        surface.Dispose();
        var other = new SkUiEntry();
        page.Children.Add(other);
        var above = new SkUiSheet { Content = withEntry ? new SkUiEntry() : new SkUiLabel { Text = "Above" } };
        var root = new SkUiGrid { Children = { page, above } };
        using var shown = new SkUiTestSurface(root, 400, 800);
        shown.Frame();
        var time = 0;
        Assert.True(other.Focus());
        var opened = false;
        other.Unfocused += (_, _) =>
        {
            if (!opened)
                above.IsOpen = opened = true;
        };
        field.IsOpen = true;
        Run();
        Assert.True(field.Sheet.IsShown);
        Assert.Same(above, root.ModalPane);
        above.IsOpen = false;
        Run();
        Assert.Same(field.Sheet.View, root.ModalPane);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        Type(root, "lu");
        Assert.Equal("lu", field.Sheet.Text);
        field.IsOpen = false;
        Run();
        Assert.Same(other, root.FocusManager.Focused);

        void Run()
        {
            for (var frame = 0; frame < 60; frame++)
                shown.Frame(time += 16);
        }
    }

    /// <summary>Closed and opened again by the app, however quickly, the last sheet gives the focus back to what had it before the first.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(60)]
    public void FocusGoesBackAfterTheAppReopensTheSheet(int frames)
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var other = new SkUiEntry();
        root.Children.Add(other);
        surface.Frame();
        var time = 0;
        Assert.True(other.Focus());
        field.IsOpen = true;
        Run(60);
        for (var again = 0; again < 2; again++)
        {
            field.IsOpen = false;
            Run(frames);
            field.IsOpen = true;
            Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        }
        Run(60);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        field.IsOpen = false;
        Run(60);
        Assert.Same(other, root.FocusManager.Focused);

        void Run(int count)
        {
            for (var frame = 0; frame < count; frame++)
                surface.Frame(time += 16);
        }
    }

    /// <summary>The user moved on to the control while the sheet the app opened closes: the next sheet gives the focus back to nothing before that.</summary>
    [Fact]
    public void TheControlFocusedWhileTheAppsSheetClosesIsWhereTheFocusWas()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var other = new SkUiEntry();
        root.Children.Add(other);
        surface.Frame();
        Assert.True(other.Focus());
        field.IsOpen = true;
        Settle(surface);
        field.IsOpen = false;
        surface.Frame(2000);
        Assert.True(field.Focus());
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(3000 + frame * 16);
        field.IsOpen = false;
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(5000 + frame * 16);
        Assert.False(field.IsOpen);
        Assert.Null(root.FocusManager.Focused);
    }

    /// <summary>The user's closing is settled before the focus goes back: the handler there sees the text and a closed control.</summary>
    [Fact]
    public void ADismissalIsSettledBeforeTheFocusGoesBack()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var other = new SkUiEntry();
        root.Children.Add(other);
        surface.Frame();
        Assert.True(other.Focus());
        field.IsOpen = true;
        Settle(surface);
        Type(root, "abc");
        var seen = new List<(string?, bool)>();
        other.Focused += (_, _) =>
        {
            seen.Add((field.Text, field.IsOpen));
            field.IsOpen = false;
        };
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(2000 + frame * 16);
        Assert.Equal([("abc", false)], seen);
        Assert.Equal("abc", field.Text);
        Assert.Same(other, root.FocusManager.Focused);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    /// <summary>
    /// A handler of what the suggestion sheet settles opens another modal sheet: the focus moves into that one, and back to what had it
    /// before the suggestions as it closes.
    /// </summary>
    [Theory]
    [InlineData("text", false)]
    [InlineData("text", true)]
    [InlineData("isopen", false)]
    [InlineData("isopen", true)]
    [InlineData("chosen", false)]
    [InlineData("chosen", true)]
    public void ASheetOpenedAsTheSuggestionsSettleGivesTheFocusBackToThePage(string handler, bool focuses)
    {
        var (page, field, surface) = Page();
        surface.Dispose();
        var other = new SkUiEntry();
        page.Children.Add(other);
        var inside = new SkUiEntry();
        var dialog = new SkUiSheet { Content = inside };
        var root = new SkUiGrid { Children = { page, dialog } };
        using var shown = new SkUiTestSurface(root, 400, 800);
        shown.Frame();
        var time = 0;
        Assert.True(other.Focus());
        field.IsOpen = true;
        Run();
        Type(root, "z");
        Run();
        if (handler == "text")
            field.TextChanged += (_, _) => Open();
        else if (handler == "isopen")
            field.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(SkUiAutoComplete.IsOpen) && !field.IsOpen)
                    Open();
            };
        else
            field.SuggestionChosen += (_, _) => Open();

        if (handler == "chosen")
            TapRow(root, field.Sheet, 1);
        else
            Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        Run();
        Assert.Equal(handler == "chosen" ? "Zug" : "z", field.Text);
        Assert.Same(dialog, root.ModalPane);
        Assert.Same(inside, root.FocusManager.Focused);
        dialog.IsOpen = false;
        Run();
        Assert.Null(root.ModalPane);
        Assert.Same(other, root.FocusManager.Focused);

        void Open()
        {
            dialog.IsOpen = true;
            if (focuses)
                Assert.True(inside.Focus());
        }

        void Run()
        {
            for (var frame = 0; frame < 60; frame++)
                shown.Frame(time += 16);
        }
    }

    /// <summary>The focus goes back to a control inside its own loss of it: its ring stays.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AControlThatGetsTheFocusBackAsItLosesItKeepsItsRing(bool core)
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var button = (SkUiButton)root.Children[1];
        var twin = new SkUiCoreButton().SetText("Core");
        root.Children.Add(new SkUiCoreHost().SetContent(twin));
        surface.Frame();
        ISkUiAccessibleNode node = core ? twin : button;
        Assert.True(root.FocusManager.Focus(node, ring: true));
        Assert.True(HasRing());
        root.FocusManager.KeyDown(SkUiKey.None); // the last input was a key
        button.Unfocused += (_, _) => field.IsEnabled = false; // closes the sheet at once, in the handler
        twin.Unfocused += (_, _) => field.IsEnabled = false;
        field.IsOpen = true;
        Settle(surface);
        Assert.False(field.IsOpen);
        Assert.Same(node, root.FocusManager.Focused);
        Assert.True(node.IsFocused);
        Assert.True(HasRing());

        bool HasRing() => core ? twin.IsFocusRingVisible : button.IsFocusRingVisible;
    }

    /// <summary>Opened by the app while another control has the focus, the sheet gives it back, as every modal sheet does.</summary>
    [Fact]
    public void FocusGoesBackToTheOtherControlThatHadItWhenIsOpenOpenedTheSheet()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var other = new SkUiEntry();
        root.Children.Add(other);
        surface.Frame();
        Assert.True(other.Focus());
        field.IsOpen = true;
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        Settle(surface);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        Assert.Same(other, ((ISkUiSheetPane)field.Sheet.View!).SheetController.FocusBefore);
        field.IsOpen = false;
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(2000 + frame * 16);
        Assert.Null(root.ModalPane);
        Assert.Same(other, root.FocusManager.Focused);
        Assert.False(field.IsOpen);
    }

    /// <summary>
    /// The sheet around the control closes under the open suggestion sheet: what had the focus before the suggestions was in it, so the
    /// focus goes back to what had it before both.
    /// </summary>
    [Fact]
    public void FocusGoesBackToThePageWhenTheSheetAroundTheControlClosesFirst()
    {
        var field = new SkUiAutoComplete
        {
            FontFamily = SkUiTestHelpers.BundledFontFamily,
            ItemsSource = Cities,
            SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet
        };
        var other = new SkUiEntry();
        var outer = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { other, field } } }; // the sheet moves the focus to the first
        var pageButton = new SkUiButton { Text = "Page" };
        var root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Children = { new SkUiButton { Text = "First" }, pageButton } }, outer } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        var time = 0;
        Assert.True(pageButton.Focus());
        outer.IsOpen = true;
        Run();
        Assert.Same(other, root.FocusManager.Focused);
        field.IsOpen = true;
        Run();
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        Assert.Same(other, ((ISkUiSheetPane)field.Sheet.View!).SheetController.FocusBefore);

        outer.IsOpen = false;
        Run();
        field.IsOpen = false;
        Run();
        Assert.Null(root.ModalPane);
        Assert.Same(pageButton, root.FocusManager.Focused);

        void Run()
        {
            for (var frame = 0; frame < 60; frame++)
                surface.Frame(time += 16);
        }
    }

    /// <summary>
    /// Inside another modal sheet too, the suggestion sheet flung away holds nothing back while it slides out: the field focused again, or
    /// <c>IsOpen</c> after the control closed it, opens a new one with the focus, and the sheet around the control stays.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InsideAnotherModalSheetASheetReopenedWhileTheLastOneClosesTakesTheFocus(bool flung)
    {
        var field = new SkUiAutoComplete
        {
            FontFamily = SkUiTestHelpers.BundledFontFamily,
            ItemsSource = Cities,
            SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet
        };
        var outer = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { field } } };
        var root = new SkUiGrid { Children = { new SkUiButton { Text = "Page" }, outer } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        outer.IsOpen = true;
        var time = 0;
        Run();
        Assert.True(field.Focus());
        Run();
        var first = field.Sheet.View!;
        if (flung)
        {
            var top = 800 - first.Position;
            var id = ++_pointer;
            root.Touch(new(id, SkUiTouchAction.Pressed, new Point(200, top + 10), TimeSpan.FromMilliseconds(time)));
            for (var step = 1; step <= 5; step++)
                root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, top + 10 + step * 40), TimeSpan.FromMilliseconds(time + step * 10)));
            root.Touch(new(id, SkUiTouchAction.Released, new Point(200, top + 210), TimeSpan.FromMilliseconds(time += 60)));
        }
        else
            field.IsOpen = false;
        surface.Frame(time += 10);
        surface.Frame(time += 16);
        Assert.InRange(first.Position, 50, 799); // on its way
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosing);

        if (flung)
            Assert.True(field.Focus());
        else
            field.IsOpen = true;
        Assert.True(field.Sheet.IsShown);
        Assert.NotSame(first, field.Sheet.View);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        Run();
        Assert.True(((ISkUiSheetPane)first).SheetController.IsClosed);
        Assert.Same(field.Sheet.View, root.ModalPane);
        Assert.Same(field.Sheet.Field, root.FocusManager.Focused);
        Assert.True(outer.IsOpen);

        void Run()
        {
            for (var frame = 0; frame < 60; frame++)
                surface.Frame(time += 16);
        }
    }
}
