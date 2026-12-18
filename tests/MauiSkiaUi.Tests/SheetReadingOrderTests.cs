using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// An open sheet's parts are read, reached by Tab and painted in one order on both layers, whatever order the properties are set in
/// and when: the header (title, then description), the content, the actions.
/// </summary>
public class SheetReadingOrderTests
{
    private const int Width = 400;
    private const int Height = 800;
    private const string Title = "Take a break";
    private const string Description = "Pick one";
    private const string Content = "Lunch";
    private const string OtherContent = "Coffee";
    private const string Actions = "Save";
    private static readonly string[] Parts = [Title, Description, Content, OtherContent, Actions];

    /// <summary>Every order of setting the four properties (T, D, C, A), on both layers.</summary>
    public static TheoryData<bool, string> SetOrders
    {
        get
        {
            var data = new TheoryData<bool, string>();
            foreach (var core in new[] { false, true })
                foreach (var order in Permutations("TDCA"))
                    data.Add(core, order);
            return data;
        }
    }

    private static IEnumerable<string> Permutations(string parts) =>
        parts.Length == 1 ? [parts] : parts.SelectMany((part, index) => Permutations(parts.Remove(index, 1)).Select(rest => part + rest));

    [Theory]
    [MemberData(nameof(SetOrders))]
    public void SetBeforeItOpens(bool core, string order)
    {
        using var sheet = new TestSheet(core);
        foreach (var part in order)
            sheet.Set(part);
        sheet.Open();
        sheet.AssertOrder(Title, Description, Content, Actions);
    }

    [Theory]
    [MemberData(nameof(SetOrders))]
    public void SetWhileItIsOpen(bool core, string order)
    {
        using var sheet = new TestSheet(core);
        sheet.Open();
        foreach (var part in order)
            sheet.Set(part);
        sheet.AssertOrder(Title, Description, Content, Actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutActionsTheTitleStillComesFirst(bool core)
    {
        using var sheet = new TestSheet(core);
        sheet.Set('C');
        sheet.Open();
        sheet.AssertOrder(Content);
        sheet.Set('T');
        sheet.AssertOrder(Title, Content);
        sheet.Set('D');
        sheet.AssertOrder(Title, Description, Content);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartsReplacedAndTakenAwayWhileOpenKeepTheOrder(bool core)
    {
        using var sheet = new TestSheet(core);
        foreach (var part in "TDCA")
            sheet.Set(part);
        sheet.Open();

        sheet.SetContent(OtherContent);
        sheet.AssertOrder(Title, Description, OtherContent, Actions);

        sheet.Clear('T');
        sheet.Clear('D'); // the header goes
        sheet.AssertOrder(OtherContent, Actions);
        sheet.SetContent(Content);
        sheet.AssertOrder(Content, Actions);
        sheet.Set('D');
        sheet.AssertOrder(Description, Content, Actions);
        sheet.Set('T');
        sheet.AssertOrder(Title, Description, Content, Actions);

        sheet.Clear('C');
        sheet.AssertOrder(Title, Description, Actions);
        sheet.Set('C');
        sheet.AssertOrder(Title, Description, Content, Actions);

        sheet.Clear('A');
        sheet.AssertOrder(Title, Description, Content);
        sheet.Set('A');
        sheet.AssertOrder(Title, Description, Content, Actions);
    }

    /// <summary>A sheet of either layer on a surface; its content and actions are buttons, so they are Tab stops too.</summary>
    private sealed class TestSheet : IDisposable
    {
        private readonly SkUiSheet? _view;
        private readonly SkUiCoreSheet? _core;
        private readonly SkUiCoreButton _anchor = CoreButton("Open");
        private readonly SkUiGrid _root;
        private readonly SkUiTestSurface _surface;
        private double _time;

        public TestSheet(bool core)
        {
            _root = new SkUiGrid { Children = { new SkUiCoreHost().SetContent(_anchor) } };
            // At its full height: the actions of a sheet at a lower detent are below the surface, so not read.
            if (core)
                _core = new SkUiCoreSheet().SetDetents([SkUiSheetDetent.Fraction(1)]);
            else
                _root.Children.Add(_view = new SkUiSheet { Detents = [SkUiSheetDetent.Fraction(1)] });
            _surface = new SkUiTestSurface(_root, Width, Height);
            _surface.Frame(_time);
        }

        public void Open()
        {
            if (_view is not null)
                _view.IsOpen = true;
            else
                _ = _core!.ShowAsync<string>(_anchor);
            Settle();
        }

        public void Set(char part)
        {
            switch (part)
            {
                case 'T': SetTitle(Title); break;
                case 'D': SetDescription(Description); break;
                case 'C': SetContent(Content); break;
                default: SetActions(Actions); break;
            }
        }

        public void Clear(char part)
        {
            switch (part)
            {
                case 'T': SetTitle(null); break;
                case 'D': SetDescription(null); break;
                case 'C': SetContent(null); break;
                default: SetActions(null); break;
            }
        }

        private void SetTitle(string? text)
        {
            _view?.SetTitle(text);
            _core?.SetTitle(text);
        }

        private void SetDescription(string? text)
        {
            _view?.SetDescription(text);
            _core?.SetDescription(text);
        }

        public void SetContent(string? text)
        {
            _view?.SetContent(text is null ? null : new SkUiButton { Text = text });
            _core?.SetContent(text is null ? null : CoreButton(text));
        }

        private void SetActions(string? text)
        {
            _view?.SetActions(text is null ? null : new SkUiButton { Text = text });
            _core?.SetActions(text is null ? null : CoreButton(text));
        }

        /// <summary>The parts are read in this order, and Tab goes through the buttons among them in it.</summary>
        public void AssertOrder(params string[] expected)
        {
            Settle();
            var tree = SkUiSemanticsTree.Build(_root);
            Assert.Equal(expected, tree.Flatten().Select(node => node.Label).Where(label => Parts.Contains(label)));
            Assert.Equal(expected.Where(part => part is not (Title or Description)),
                _root.FocusManager.GetTabOrder().Select(node => tree.Find(node)?.Label).Where(label => Parts.Contains(label)));
        }

        private void Settle()
        {
            for (var frame = 0; frame < 60; frame++)
                _surface.Frame(_time += 16);
        }

        private static SkUiCoreButton CoreButton(string text)
        {
            var button = new SkUiCoreButton();
            button.SetText(text);
            return button;
        }

        public void Dispose() => _surface.Dispose();
    }
}
