using System.Globalization;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 U6 <see cref="SkUiCoreAutoComplete"/>: the twin on the same logic and list, hosted in a <see cref="SkUiCoreHost"/>: typing
/// opens the list on the host's surface under the node, Enter and a tap choose, property changes are raised, leaving the field
/// without free text keeps an item's text, and an app's <c>IsOpen</c>.
/// </summary>
public sealed class CoreAutoCompleteTests : IDisposable
{
    private static readonly string[] Cities = ["Zürich", "Zug", "Bern", "Basel", "Lausanne", "Lugano", "Luzern", "Geneva"];
    private static long _pointer = 230_000;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public CoreAutoCompleteTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
        _ui.Dispose();
    }

    private static (SkUiVerticalStackLayout Root, SkUiCoreAutoComplete Field, SkUiTestSurface Surface) Page(Action<SkUiCoreAutoComplete>? configure = null)
    {
        var field = new SkUiCoreAutoComplete().SetItemsSource(Cities);
        field.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        configure?.Invoke(field);
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(20), Children = { new SkUiCoreHost().SetContent(field), new SkUiButton { Text = "Other" } } };
        var surface = new SkUiTestSurface(root, 400, 600);
        surface.Frame();
        return (root, field, surface);
    }

    private static void Type(SkUiView root, string text)
    {
        foreach (var character in text)
            root.FocusManager.KeyDown(SkUiKey.Character, character: character);
    }

    private static string[] Shown(SkUiCoreAutoComplete field) =>
        field.Dropdown.Popup is { } popup ? [.. popup.Suggestions.Select(static suggestion => suggestion.Text)] : [];

    private static Rect Bounds(object element) => SkUiDiagnostics.GetRootBounds(element) ?? Rect.Zero;

    [Fact]
    public void ScreenReadersHearTheSuggestionTheKeysMoveTo()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        var read = new List<(string Text, SkUiLiveRegion Politeness)>();
        owner.Announcement += (_, text, politeness) => read.Add((text, politeness));
        field.Focus();
        Type(root, "l");
        var shown = Shown(field);
        read.Clear();
        root.FocusManager.KeyDown(SkUiKey.Down);
        Assert.Equal([(shown[0], SkUiLiveRegion.Assertive)], read);
    }

    [Fact]
    public void AScreenReaderExpandsAndCollapsesTheList()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var owner = new SkUiSemanticsOwner(root);
        var id = owner.Tree.Find(field)!.Id;
        Assert.True(owner.SetExpanded(id, true));
        Assert.NotEmpty(Shown(field));
        Assert.True(field.IsOpen);
        Assert.True(owner.SetExpanded(id, false));
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void ACoreSheetOpenedAgainWhileItClosesStaysUnderTheListOfAFieldInIt()
    {
        var (root, onPage, surface) = Page();
        using var __ = surface;
        var field = new SkUiCoreAutoComplete().SetItemsSource(Cities);
        SkUiCoreSheet? sheet = null;
        _ = SkUiCoreSheet.ShowAsync<string>(onPage, field, shown => sheet = shown);
        for (var time = 0; time < 1000; time += 16)
            surface.Frame(time);
        onPage.IsOpen = true;
        field.IsOpen = true;
        Assert.Equal(["Layer", "SkUiCoreSheetHost", "Layer"], Kinds());
        sheet!.SetIsOpen(false);
        Assert.False(field.IsOpen); // closes with its sheet
        surface.Frame(1016);
        field.IsOpen = true;
        sheet.SetIsOpen(true); // caught before it closed
        surface.Frame(1032);
        Assert.True(field.IsOpen);
        Assert.Equal(["Layer", "SkUiCoreSheetHost", "Layer"], Kinds());
        Assert.True(ReferenceEquals(field.Dropdown.Popup!.Parent, root.SurfaceOverlay.Shown[^1])); // Assert.Same prints layouts without end
        sheet.SetIsOpen(false);
        for (var time = 1048; time < 2000; time += 16)
            surface.Frame(time);
        _ui.RunPending(); // xUnit waits for what is still posted

        IEnumerable<string> Kinds() => root.SurfaceOverlay.Shown.Select(static view => view.GetType().Name);
    }

    [Fact]
    public void IsOpenIsTrueWhileTheProviderIsAsked()
    {
        var answer = new TaskCompletionSource<IReadOnlyList<object>>();
        var (root, field, surface) = Page(field => field.SetDebounceMilliseconds(0).SetSuggestionsProvider((_, _) => answer.Task));
        using var _ = surface;
        field.Focus();
        Type(root, "p");
        Assert.True(field.IsOpen);
        answer.SetResult(["Paris"]);
        _ui.RunPending();
        Assert.Equal(["Paris"], Shown(field));
        Assert.True(field.IsOpen);
    }

    [Fact]
    public void AChangedMinimumPrefixLengthAppliesToTheTypedText()
    {
        var (root, field, surface) = Page(static field => field.SetMinimumPrefixLength(2));
        using var _ = surface;
        field.Focus();
        Type(root, "l");
        Assert.False(field.IsOpen);
        field.SetMinimumPrefixLength(1);
        Assert.Equal(["Lausanne", "Lugano", "Luzern"], Shown(field));
        field.SetMinimumPrefixLength(3);
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void ASelectedItemTheAppSetsShowsInTheFieldAsItsDisplay()
    {
        var (_, field, surface) = Page(static field => field.SetSelectedItem("Bern"));
        using var _ = surface;
        Assert.Equal("Bern", field.Text);
        field.SetItemDisplay(static item => ((string)item!).ToUpperInvariant());
        Assert.Equal("BERN", field.Text);
        field.SetSelectedItem(null);
        Assert.Equal("BERN", field.Text);
    }

    [Fact]
    public void TypingOpensTheListUnderTheNodeAndEnterChooses()
    {
        var (root, field, surface) = Page();
        using var _ = surface;
        var changed = new List<string?>();
        field.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        var chosen = new List<object>();
        field.SuggestionChosen += (_, args) => chosen.Add(args.Item);
        Assert.True(field.Focus());
        Type(root, "lu");
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.Contains(nameof(SkUiCoreAutoComplete.IsOpen), changed);
        Assert.Equal(["Lugano", "Luzern"], Shown(field));
        var listBounds = Bounds(field.Dropdown.Popup!);
        var fieldBounds = Bounds(field);
        Assert.Equal(fieldBounds.Width, listBounds.Width, 1);
        Assert.True(listBounds.Top >= fieldBounds.Bottom - 0.5);

        root.FocusManager.KeyDown(SkUiKey.Down);
        root.FocusManager.KeyDown(SkUiKey.Down);
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal("Luzern", field.Text);
        Assert.Equal("Luzern", field.SelectedItem);
        Assert.Equal(["Luzern"], chosen);
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.Contains(nameof(SkUiCoreAutoComplete.SelectedItem), changed);
    }

    [Fact]
    public void ATapOnASuggestionChoosesIt()
    {
        var (root, field, surface) = Page(static field => field.SetFilterMode(SkUiAutoCompleteFilterMode.Contains));
        using var _ = surface;
        field.Focus();
        Type(root, "ne");
        surface.Frame();
        Assert.Equal(["Lausanne", "Geneva"], Shown(field));
        var list = Bounds(field.Dropdown.Popup!);
        var at = new Point(list.Center.X, list.Top + SkUiLook.Current.PopupItemHeight * 1.5);
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
        Assert.Equal("Geneva", field.Text);
        Assert.Equal("Geneva", field.SelectedItem);
        Assert.False(field.IsOpen);
    }

    [Fact]
    public void LeavingTheFieldWithoutFreeTextKeepsAnItemsText()
    {
        var (root, field, surface) = Page(static field => field.SetAllowsFreeText(false).SetItemDisplay(static item => $"{item}!"));
        using var _ = surface;
        field.Focus();
        Type(root, "bern!");
        field.Unfocus();
        Assert.Equal("Bern!", field.Text);
        Assert.Equal("Bern", field.SelectedItem);
        field.Focus();
        Type(root, "x");
        Assert.Null(field.SelectedItem);
        field.Unfocus();
        Assert.Equal("Bern!", field.Text);
        Assert.Equal("Bern", field.SelectedItem);
    }

    [Fact]
    public void IsOpenOpensAndClosesTheList()
    {
        var (root, field, surface) = Page(static field => field.SetText("B"));
        using var _ = surface;
        field.SetIsOpen(true);
        Assert.Equal(["Bern", "Basel"], Shown(field));
        field.SetIsOpen(false);
        Assert.Null(field.Dropdown.Popup);
        Assert.False(root.SurfaceOverlay.HasViews);
        field.SetIsOpen(true);
        field.IsVisible = false;
        Assert.False(field.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public void SettersRejectWhatTheSkUiLayerRejects()
    {
        var field = new SkUiCoreAutoComplete();
        Assert.Throws<ArgumentOutOfRangeException>(() => field.SetMinimumPrefixLength(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => field.SetDebounceMilliseconds(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => field.SetMaxSuggestions(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => field.SetFilterMode((SkUiAutoCompleteFilterMode)9));
        var skUi = new SkUiAutoComplete();
        Assert.Throws<ArgumentOutOfRangeException>(() => skUi.SetMaxSuggestions(0));
        skUi.MaxSuggestions = 0; // XAML, bindings, styles: ignored
        Assert.Equal(8, skUi.MaxSuggestions);
    }
}
