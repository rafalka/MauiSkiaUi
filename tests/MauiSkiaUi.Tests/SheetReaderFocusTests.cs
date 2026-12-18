using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Where a modal sheet that opens puts the screen reader, on both layers: on its title, with keyboard focus moved to its first
/// focusable node quietly (<see cref="SkUiFocusManager.IsQuiet"/>: TalkBack would follow a reported focus and leave the title); without
/// a title on that node, with the focus reported.
/// </summary>
public class SheetReaderFocusTests
{
    private const int Width = 400;
    private const int Height = 800;

    [Theory]
    [InlineData(false, "Breaks", false)]
    [InlineData(true, "Breaks", false)]
    [InlineData(false, "Breaks", true)]
    [InlineData(true, "Breaks", true)]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    [InlineData(false, "  ", false)] // nothing to read: no element to go to
    [InlineData(true, "  ", false)]
    public void OpeningPutsTheReaderOnTheTitleElseOnTheFirstNode(bool core, string? title, bool byTab)
    {
        using var page = new SheetPage(core, title);
        page.Open();
        page.Frames();

        var hasTitle = !string.IsNullOrWhiteSpace(title);
        var focused = page.Focused;
        Assert.Same(page.Inside, page.Focus.Focused);
        Assert.Equal((page.Inside, hasTitle), Assert.Single(focused));
        Assert.Equal(hasTitle ? [title] : [], page.ReaderSentTo.Select(sent => sent.Label));

        // Focus the app asks for, or Tab coming round to the only node, is reported though that node has focus already; once.
        if (byTab)
            Assert.True(page.Focus.KeyDown(SkUiKey.Tab));
        else
            Assert.True(page.Focus.Focus(page.Inside));
        Assert.Equal((page.Inside, false), focused[^1]);
        Assert.Equal(hasTitle ? 2 : 1, focused.Count);
        page.Focus.Focus(page.Inside);
        Assert.Equal(hasTitle ? 2 : 1, focused.Count);

        page.Focus.OnNativeFocusChanged(false);
        Assert.Equal((null, false), focused[^1]);
    }

    /// <summary>
    /// The reader may be on the title still: it gets another element, since TalkBack reads neither the one it has nor one that lost its
    /// focus a moment ago.
    /// </summary>
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)] // sent elsewhere by the app meanwhile; the user can swipe back to the title
    [InlineData(true, true, true)]
    public void OpenedAgainTheTitleIsAnotherElement(bool core, bool whileClosing, bool sentElsewhere)
    {
        using var page = new SheetPage(core, "Breaks");
        page.Open();
        page.Frames();
        if (sentElsewhere)
        {
            SkUiSemantics.SetSemanticFocus(page.Inside);
            Assert.Equal("Inside", page.ReaderSentTo[^1].Label);
            page.ReaderSentTo.RemoveAt(1);
        }
        page.Close();
        page.Frames(whileClosing ? 3 : 120);
        Assert.Equal(whileClosing, page.Root.ModalPane is not null);
        page.Open();
        page.Frames();

        Assert.Equal(["Breaks", "Breaks"], page.ReaderSentTo.Select(sent => sent.Label));
        Assert.NotEqual(page.ReaderSentTo[0].Id, page.ReaderSentTo[1].Id);
        Assert.Null(page.Semantics.Tree.Find(page.ReaderSentTo[0].Id));
    }

    /// <summary>TalkBack acts on a focus event up to some 200 ms later: one from before the sheet is open would take it off the title.</summary>
    [Theory]
    [InlineData(false, "Breaks")]
    [InlineData(true, "Breaks")]
    [InlineData(false, null)]
    [InlineData(true, null)]
    public void FocusWhileTheSheetOpensIsQuietWithATitle(bool core, string? title)
    {
        using var page = new SheetPage(core, title);
        page.Open();
        page.Frames(5);
        Assert.Empty(page.ReaderSentTo); // still opening
        Assert.True(page.Focus.Focus(page.Inside));
        page.Frames();

        Assert.Equal((page.Inside, title is not null), Assert.Single(page.Focused));
        Assert.Equal(title is not null, page.Focus.IsFocusQuiet);
        Assert.Equal(title is null ? 0 : 1, page.ReaderSentTo.Count);
    }

    /// <summary>The node has focus, and was reported, as the sheet is caught while closing: no event now, but the next focus is one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFocusedNodeTurnsQuietAsTheSheetOpensAgain(bool core)
    {
        using var page = new SheetPage(core, "Breaks");
        page.Open();
        page.Frames();
        page.Focus.Focus(page.Inside);
        Assert.False(page.Focus.IsFocusQuiet);
        page.Close();
        page.Frames(3);
        page.Focused.Clear();
        page.Open();
        page.Frames();

        Assert.Same(page.Inside, page.Focus.Focused);
        Assert.Empty(page.Focused);
        Assert.True(page.Focus.IsFocusQuiet);
        page.Focus.Focus(page.Inside);
        Assert.Equal((page.Inside, false), Assert.Single(page.Focused));
    }

    /// <summary>A page with a modal sheet of either layer, read by a screen reader.</summary>
    private sealed class SheetPage : IDisposable
    {
        private readonly SkUiTestSurface _surface;
        private double _time;

        public SheetPage(bool core, string? title)
        {
            var anchor = CoreButton("Open");
            Root = new SkUiGrid { Children = { new SkUiCoreHost().SetContent(anchor) } };
            if (core)
            {
                var button = CoreButton("Inside");
                var sheet = new SkUiCoreSheet().SetTitle(title).SetContent(button);
                Inside = button;
                Open = () =>
                {
                    if (Root.ModalPane is null)
                        _ = sheet.ShowAsync<string>(anchor);
                    else
                        sheet.SetIsOpen(true); // caught while closing: it shows still
                };
                Close = () => _ = sheet.CloseAsync();
            }
            else
            {
                var button = new SkUiButton { Text = "Inside" };
                var sheet = new SkUiSheet { Title = title, Content = button };
                Root.Children.Add(sheet);
                (Inside, Open, Close) = (button, () => sheet.IsOpen = true, () => sheet.IsOpen = false);
            }
            _surface = new SkUiTestSurface(Root, Width, Height);
            _surface.Frame(_time);
            Focus.OnNativeFocusChanged(true);
            Semantics = new SkUiSemanticsOwner(Root); // a screen reader reads the surface
            Root.SemanticFocusRequested = id => ReaderSentTo.Add((id, Semantics.Tree.Find(id)?.Label));
            Focus.FocusChanged += node => Focused.Add((node, Focus.IsQuiet));
        }

        public SkUiGrid Root { get; }

        public SkUiFocusManager Focus => Root.FocusManager;

        public SkUiSemanticsOwner Semantics { get; }

        public ISkUiAccessibleNode Inside { get; }

        public Action Open { get; }

        public Action Close { get; }

        public List<(int Id, string? Label)> ReaderSentTo { get; } = [];

        public List<(ISkUiAccessibleNode? Node, bool Quiet)> Focused { get; } = [];

        /// <summary>Draws frames; the sheet opens or closes in fewer than the default.</summary>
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
