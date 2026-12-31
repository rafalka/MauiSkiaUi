using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Where the screen reader goes as a modal sheet closes, on both layers: back to the element it was on before the sheet opened (usually
/// the button that opened it), and not when that is gone, when the reader is elsewhere by then, or when the page goes away.
/// </summary>
public class SheetReaderReturnTests
{
    private const int Width = 400;
    private const int Height = 800;

    [Theory]
    [InlineData(false, "Breaks", false)]
    [InlineData(true, "Breaks", false)]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    [InlineData(false, "Breaks", true)] // a dialog fades: its elements leave the tree as it starts closing
    [InlineData(true, "Breaks", true)]
    public void ClosingPutsTheReaderBackOnTheOpener(bool core, string? title, bool dialog)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, title, dialog);
        page.Frames();
        page.ReadFrom(sheet.Inside);
        sheet.Close();
        page.Frames();

        Assert.Null(page.Root.ModalPane);
        Assert.Equal("Opener", page.ReaderIsOn);
        Assert.Equal("Opener", page.SentTo[^1]);
        Assert.Equal(title is null ? 1 : 2, page.SentTo.Count);
    }

    /// <summary>
    /// VoiceOver goes to no element that an autocomplete's open list covers, but to the navigation bar, where the next escape leaves the
    /// page: the reader goes to the list's field instead, and that escape closes the list.
    /// </summary>
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)] // the app focuses the opener while the sheet closes
    [InlineData(true, true, true)]
    public void ClosingPutsTheReaderOnTheFieldOfAListThatCoversTheOpener(bool core, bool covered, bool focused)
    {
        using var page = new ReaderPage(core);
        var cities = new[] { "Basel", "Bern", "Zug" };
        Action open;
        Func<bool> isOpen;
        if (core)
        {
            var field = new SkUiCoreAutoComplete().SetItemsSource(cities);
            field.SetPlaceholder("City");
            ((SkUiCoreVerticalStackLayout)((SkUiCoreNode)page.Opener).Parent!).Insert(0, field);
            (open, isOpen) = (() => field.SetIsOpen(true), () => field.IsOpen);
        }
        else
        {
            var field = new SkUiAutoComplete { ItemsSource = cities, Placeholder = "City" };
            ((SkUiVerticalStackLayout)((SkUiView)page.Opener).Parent).Children.Insert(0, field);
            (open, isOpen) = (() => field.IsOpen = true, () => field.IsOpen);
        }
        var far = new SkUiButton { Text = "Far", VerticalOptions = LayoutOptions.End };
        page.Root.Children.Add(far);
        page.Frames(2);
        page.ReadFrom(covered ? page.Opener : far);
        open();
        page.Frames(2);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        page.ReadFrom(sheet.Inside);
        sheet.Close();
        if (focused)
        {
            page.Frames(2);
            Assert.True(page.Focus.Focus(page.Opener));
        }
        page.Frames();

        Assert.True(isOpen());
        if (focused)
            Assert.Same(page.Opener, page.Focus.Focused);
        Assert.Equal(covered ? "City" : "Far", page.ReaderIsOn);
        Assert.True(page.Semantics.Escape(page.Reader));
        Assert.False(isOpen());
    }

    /// <summary>
    /// Platforms drop the reader's focus, or look for another place for it, once told that its element is gone: while the sheet closes they
    /// are told nothing, then of the sheet going and the page coming back at once.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ChangesAreReportedWhenTheSheetIsGone(bool core, bool dialog)
    {
        using var page = new ReaderPage(core);
        var panes = new List<SkUiPaneChange>();
        var reports = 0;
        page.Semantics.Changed += (_, _) => reports++;
        page.Semantics.PaneChanged += (_, change) => panes.Add(change);
        var sheet = page.Show(page.Opener, "Breaks", dialog);
        page.Frames();
        page.Semantics.Flush();
        Assert.Equal([SkUiPaneChange.Appeared], panes);

        reports = 0;
        sheet.Close();
        var closing = 0;
        while (page.Root.ModalPane is not null)
        {
            page.Semantics.Flush();
            Assert.Equal(0, reports);
            page.Frames(1);
            Assert.True(++closing < 120);
        }
        Assert.True(closing > 1);
        page.Semantics.Flush();
        Assert.Equal(1, reports);
        Assert.Equal([SkUiPaneChange.Appeared, SkUiPaneChange.Disappeared], panes);
        Assert.NotNull(page.Semantics.Tree.Find(page.Opener));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpenerThatIsHiddenByThenIsNotGoneTo(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        page.Focus.Focus(page.Other);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        page.HideOpener();
        page.Focused.Clear();
        sheet.Close();
        page.Frames();

        Assert.Equal(["Breaks"], page.SentTo);
        // Keyboard focus went back to its own node, reported: the reader follows that.
        Assert.Equal((page.Other, false), page.Focused[^1]);
    }

    /// <summary>TalkBack acts on a focus event some 200 ms later, and would leave the opener for the node with keyboard focus.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeyboardFocusGoesBackQuietly(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        page.Focus.Focus(page.Other);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        page.Focused.Clear();
        sheet.Close();
        page.Frames();

        Assert.Equal("Opener", page.ReaderIsOn);
        Assert.Same(page.Other, page.Focus.Focused);
        Assert.Equal((page.Other, true), page.Focused[^1]);
        Assert.True(page.Focus.IsFocusQuiet);
        // Focus the app asks for then is reported, though that node has it already.
        page.Focus.Focus(page.Other);
        Assert.Equal((page.Other, false), page.Focused[^1]);
    }

    /// <summary>The app moved the focus on while the sheet was still closing: the reader goes there, not back to the opener.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void FocusMovedWhileTheSheetClosesTakesTheReader(bool core, bool openerGone)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        page.ReadFrom(sheet.Inside);
        if (openerGone)
            page.HideOpener();
        sheet.Close();
        page.Frames(2);
        Assert.NotNull(page.Root.ModalPane); // on its way
        Assert.True(page.Focus.Focus(page.Other));
        page.Frames();

        Assert.Null(page.Root.ModalPane);
        Assert.Same(page.Other, page.Focus.Focused);
        Assert.Equal("Other", page.ReaderIsOn);
        Assert.Equal(["Breaks", "Other"], page.SentTo);
    }

    /// <summary>A dialog with a title still opens as the sheet goes: the reader is sent to that title only, not first to what the app focused in it.</summary>
    [Theory]
    [InlineData(false, 10)]
    [InlineData(true, 10)]
    [InlineData(false, 18)]
    [InlineData(true, 18)]
    public void FocusInADialogThatStillOpensLeavesTheReaderToItsTitle(bool core, int frames)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "A");
        page.Frames();
        page.ReadFrom(sheet.Inside);
        sheet.Close();
        page.Frames(frames);
        Assert.NotNull(page.Root.ModalPane); // on its way
        var dialog = page.Show(page.Opener, "B", dialog: true);
        page.Frames(1);
        Assert.True(page.Focus.Focus(dialog.Inside));
        page.Frames();

        Assert.Equal(["A", "B"], page.SentTo);
    }

    /// <summary>The user went on to native content beside the surface, or the platform cannot say where the reader is (Windows).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReaderThatIsElsewhereStaysThere(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        page.Focus.Focus(page.Other);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        page.Reader = null;
        sheet.Close();
        page.Frames();

        Assert.Equal(["Breaks"], page.SentTo);
        Assert.Equal((page.Other, false), page.Focused[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetThatStopsBeingModalKeepsTheReader(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        sheet.SetIsModal(false);
        page.Frames();

        Assert.Null(page.Root.ModalPane);
        Assert.Equal(["Breaks"], page.SentTo);
        Assert.Equal("Breaks", page.ReaderIsOn);
    }

    /// <summary>The reader is in the sheet as it becomes the modal pane again: not what it goes back to.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ASheetThatIsModalAgainStillGoesBackToTheOpener(bool core, bool hidden)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        page.ReadFrom(sheet.Inside);
        if (hidden)
            page.Root.IsVisible = false;
        else
            sheet.SetIsModal(false);
        page.Frames(2);
        Assert.Null(page.Root.ModalPane);
        if (hidden)
            page.Root.IsVisible = true;
        else
            sheet.SetIsModal(true);
        page.Frames();
        Assert.NotNull(page.Root.ModalPane);
        sheet.Close();
        page.Frames();

        Assert.Equal("Opener", page.ReaderIsOn);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedSheetsGiveTheReaderBackOneByOne(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var outer = page.Show(page.Opener, "Outer");
        page.Frames();
        page.ReadFrom(outer.Inside);
        var inner = page.Show(outer.Inside, "Inner", dialog: true);
        page.Frames();
        Assert.Equal("Inner", page.ReaderIsOn);

        inner.Close();
        page.Frames();
        Assert.Equal("Inside Outer", page.ReaderIsOn);
        outer.Close();
        page.Frames();
        Assert.Equal("Opener", page.ReaderIsOn);
    }

    /// <summary>Both are modal again with the reader in the inner one: the outer one still knows its own opener.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedSheetsHiddenMeanwhileStillGiveTheReaderBack(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var outer = page.Show(page.Opener, "Outer");
        page.Frames();
        page.ReadFrom(outer.Inside);
        var inner = page.Show(outer.Inside, "Inner");
        page.Frames();
        page.ReadFrom(inner.Inside);
        page.Root.IsVisible = false;
        page.Frames(2);
        Assert.Null(page.Root.ModalPane);
        page.Root.IsVisible = true;
        page.Frames();
        Assert.NotNull(page.Root.ModalPane);

        inner.Close();
        page.Frames();
        Assert.Equal("Inside Outer", page.ReaderIsOn);
        outer.Close();
        page.Frames();
        Assert.Equal("Opener", page.ReaderIsOn);
    }

    /// <summary>A row closes its sheet and opens the next one: that one's opener is gone when it closes, the first one's is there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetWhoseOpenerWentWithItsSheetGoesBackToThatSheetsOpener(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var first = page.Show(page.Opener, "First");
        page.Frames();
        page.ReadFrom(first.Inside);
        var second = page.Show(first.Inside, "Second");
        page.Frames();
        page.ReadFrom(second.Inside);
        var third = page.Show(second.Inside, "Third");
        page.Frames();

        first.Close();
        page.Frames();
        second.Close();
        page.Frames();
        Assert.Equal("Third", page.ReaderIsOn);
        third.Close();
        page.Frames();
        Assert.Equal("Opener", page.ReaderIsOn);
    }

    /// <summary>Opened from the first one's <c>Closed</c>, as the reader is back on the page already.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetOpenedAsAnotherClosedGoesBackToTheSameOpener(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var first = page.Show(page.Opener, "First");
        page.Frames();
        Sheet? second = null;
        first.Closed += () => second = page.Show(page.Opener, "Second");
        first.Close();
        page.Frames();
        Assert.Equal("Second", page.ReaderIsOn);
        second!.Close();
        page.Frames();
        Assert.Equal("Opener", page.ReaderIsOn);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhereTheAppSendsTheReaderAfterwardsWins(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        sheet.Closed += () =>
        {
            SkUiSemantics.SetSemanticFocus(page.Other);
            page.Focus.Focus(page.Other);
        };
        sheet.Close();
        page.Frames();

        Assert.Equal("Other", page.ReaderIsOn);
        Assert.Equal((page.Other, false), page.Focused[^1]); // reported, so the reader follows it too
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenedAgainWhileClosingItStillGoesBackToTheOpener(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        sheet.Close();
        page.Frames(3);
        Assert.NotNull(page.Root.ModalPane);
        sheet.Open();
        page.Frames();
        Assert.Equal("Breaks", page.ReaderIsOn);
        sheet.Close();
        page.Frames();
        Assert.Equal("Opener", page.ReaderIsOn);
    }

    /// <summary>Hidden with its page and shown again, with the reader on nothing of the surface by then: the opener is still known.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetHiddenMeanwhileStillGoesBackToTheOpener(bool core)
    {
        using var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks");
        page.Frames();
        sheet.SetIsVisible(false);
        page.Frames(2);
        Assert.Null(page.Root.ModalPane);
        Assert.Equal("Opener", page.ReaderIsOn); // the page is back, the sheet is not there
        page.Reader = null;
        sheet.SetIsVisible(true);
        page.Frames();
        Assert.NotNull(page.Root.ModalPane);
        page.ReadFrom(sheet.Inside);
        sheet.Close();
        page.Frames();
        Assert.Equal("Opener", page.ReaderIsOn);
    }

    /// <summary>The page goes away with its sheet open, or closing (its elements may have left the tree): the reader is the next page's.</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void ASurfaceThatGoesAwaySendsTheReaderNowhere(bool core, bool dialog, bool closing)
    {
        var page = new ReaderPage(core);
        page.ReadFrom(page.Opener);
        var sheet = page.Show(page.Opener, "Breaks", dialog);
        page.Frames();
        if (closing)
        {
            sheet.Close();
            page.Frames(3);
            Assert.NotNull(page.Root.ModalPane);
        }
        page.Dispose();

        Assert.Null(page.Root.ModalPane);
        Assert.Equal(["Breaks"], page.SentTo);
    }

    /// <summary>A modal sheet of either layer, shown over the page.</summary>
    private sealed class Sheet
    {
        public required ISkUiAccessibleNode Inside { get; init; }

        public required Action Open { get; init; }

        public required Action Close { get; init; }

        public required Action<bool> SetIsModal { get; init; }

        public required Action<bool> SetIsVisible { get; init; }

        public event Action? Closed;

        public void RaiseClosed() => Closed?.Invoke();
    }

    /// <summary>A page with two buttons of either layer, and a screen reader that goes where it is sent and says where it is, as TalkBack.</summary>
    private sealed class ReaderPage : IDisposable
    {
        private readonly bool _core;
        private readonly SkUiTestSurface _surface;
        private double _time;

        public ReaderPage(bool core)
        {
            _core = core;
            if (core)
            {
                var stack = new SkUiCoreVerticalStackLayout();
                var (opener, other) = (CoreButton("Opener"), CoreButton("Other"));
                stack.Add(opener);
                stack.Add(other);
                (Opener, Other, HideOpener) = (opener, other, () => opener.SetIsVisible(false));
                Root = new SkUiGrid { Children = { new SkUiCoreHost().SetContent(stack) } };
            }
            else
            {
                var (opener, other) = (new SkUiButton { Text = "Opener" }, new SkUiButton { Text = "Other" });
                (Opener, Other, HideOpener) = (opener, other, () => opener.IsVisible = false);
                Root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Children = { opener, other } } } };
            }
            _surface = new SkUiTestSurface(Root, Width, Height);
            Frames(1);
            Focus.OnNativeFocusChanged(true);
            Semantics = new SkUiSemanticsOwner(Root);
            Root.SemanticFocusAsked = () => Reader;
            Root.SemanticFocusRequested = id =>
            {
                Reader = id;
                SentTo.Add(Semantics.Tree.Find(id)?.Label);
            };
            Focus.FocusChanged += node => Focused.Add((node, Focus.IsQuiet));
        }

        public SkUiGrid Root { get; }

        public ISkUiAccessibleNode Opener { get; }

        public ISkUiAccessibleNode Other { get; }

        public Action HideOpener { get; }

        public SkUiFocusManager Focus => Root.FocusManager;

        public SkUiSemanticsOwner Semantics { get; }

        /// <summary>The element the reader is on; <c>null</c>: elsewhere.</summary>
        public int? Reader { get; set; }

        public string? ReaderIsOn => Reader is { } id ? Semantics.Tree.Find(id)?.Label : null;

        public List<string?> SentTo { get; } = [];

        public List<(ISkUiAccessibleNode? Node, bool Quiet)> Focused { get; } = [];

        /// <summary>The user moves the reader to <paramref name="node"/>.</summary>
        public void ReadFrom(ISkUiAccessibleNode node) => Reader = Assert.IsType<SkUiSemanticsNode>(Semantics.Tree.Find(node)).Id;

        public Sheet Show(ISkUiAccessibleNode anchor, string? title, bool dialog = false)
        {
            var presentation = dialog ? SkUiSheetPresentation.Dialog : SkUiSheetPresentation.Sheet;
            var text = $"Inside {title}";
            Sheet shown;
            if (_core)
            {
                var button = CoreButton(text);
                var sheet = new SkUiCoreSheet().SetTitle(title).SetPresentation(presentation).SetContent(button);
                shown = new Sheet
                {
                    Inside = button, Open = () => sheet.SetIsOpen(true), Close = () => _ = sheet.CloseAsync(),
                    SetIsModal = value => sheet.SetIsModal(value), SetIsVisible = value => sheet.SetIsVisible(value)
                };
                sheet.Closed += (_, _) => shown.RaiseClosed();
                _ = sheet.ShowAsync<string>((SkUiCoreNode)anchor);
            }
            else
            {
                var button = new SkUiButton { Text = text };
                var sheet = new SkUiSheet { Title = title, Presentation = presentation, Content = button };
                shown = new Sheet
                {
                    Inside = button, Open = () => sheet.IsOpen = true, Close = () => sheet.IsOpen = false,
                    SetIsModal = value => sheet.IsModal = value, SetIsVisible = value => sheet.IsVisible = value
                };
                sheet.Closed += (_, _) => shown.RaiseClosed();
                Root.Children.Add(sheet);
                sheet.IsOpen = true;
            }
            return shown;
        }

        /// <summary>Draws frames; a sheet opens or closes in fewer than the default.</summary>
        public void Frames(int count = 120)
        {
            try
            {
                SkUiScreenReader.Override = true; // per thread: set and reset here, not in a constructor and Dispose
                for (var frame = 0; frame < count; frame++)
                    _surface.Frame(_time += 16);
            }
            finally
            {
                SkUiScreenReader.Override = null;
            }
        }

        public void Dispose() => _surface.Dispose();
    }

    private static SkUiCoreButton CoreButton(string text)
    {
        var button = new SkUiCoreButton();
        button.SetText(text);
        return button;
    }
}
