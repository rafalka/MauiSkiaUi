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
        var anchor = CoreButton("Open");
        var root = new SkUiGrid { Children = { new SkUiCoreHost().SetContent(anchor) } };
        ISkUiAccessibleNode inside;
        Action open;
        if (core)
        {
            var button = CoreButton("Inside");
            var sheet = new SkUiCoreSheet().SetTitle(title).SetContent(button);
            (inside, open) = (button, () => _ = sheet.ShowAsync<string>(anchor));
        }
        else
        {
            var button = new SkUiButton { Text = "Inside" };
            var sheet = new SkUiSheet { Title = title, Content = button };
            root.Children.Add(sheet);
            (inside, open) = (button, () => sheet.IsOpen = true);
        }
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        root.FocusManager.OnNativeFocusChanged(true);
        var owner = new SkUiSemanticsOwner(root); // a screen reader reads the surface
        List<string?> readerSentTo = [];
        root.SemanticFocusRequested = id => readerSentTo.Add(owner.Tree.Find(id)?.Label);
        List<(ISkUiAccessibleNode? Node, bool Quiet)> focused = [];
        root.FocusManager.FocusChanged += node => focused.Add((node, root.FocusManager.IsQuiet));

        try
        {
            SkUiScreenReader.Override = true; // per thread: set and reset here, not in a constructor and Dispose
            open();
            for (var frame = 0; frame < 120; frame++)
                surface.Frame(time += 16);
        }
        finally
        {
            SkUiScreenReader.Override = null;
        }

        var hasTitle = !string.IsNullOrWhiteSpace(title);
        Assert.Same(inside, root.FocusManager.Focused);
        Assert.Equal((inside, hasTitle), Assert.Single(focused));
        Assert.Equal(hasTitle ? [title] : [], readerSentTo);

        // Focus the app asks for, or Tab coming round to the only node, is reported though that node has focus already; once.
        if (byTab)
            Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        else
            Assert.True(root.FocusManager.Focus(inside));
        Assert.Equal((inside, false), focused[^1]);
        Assert.Equal(hasTitle ? 2 : 1, focused.Count);
        root.FocusManager.Focus(inside);
        Assert.Equal(hasTitle ? 2 : 1, focused.Count);

        root.FocusManager.OnNativeFocusChanged(false);
        Assert.Equal((null, false), focused[^1]);
    }

    private static SkUiCoreButton CoreButton(string text)
    {
        var button = new SkUiCoreButton();
        button.SetText(text);
        return button;
    }
}
