using MauiSkiaUi.Core;
using MauiSkiaUi.Markdown;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Links in a label's text by keyboard (1.22): each link drawn is a Tab stop of its own, Enter opens it, Space scrolls, the focus ring
/// is drawn around each line box of the focused link, and screen readers that follow keyboard focus are told the link; on both layers.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class LinkKeyboardTests
{
    private const string Terms = "https://example.com/terms";
    private const string Privacy = "https://example.com/privacy";
    private const double Tolerance = 0.5;

    private sealed record Piece(string Text, Action? Tap = null);

    /// <summary>The same label on either layer.</summary>
    private sealed class Subject
    {
        public SkUiLabel? Label;
        public SkUiCoreLabel? Core;
        public SkUiView View = null!;

        public ISkUiAccessibleNode Node => Label is not null ? Label : Core!;

        public ISkUiPartFocus Parts => (ISkUiPartFocus)Node;

        public bool IsFocused => Node.IsFocused;

        public static Subject Spans(bool core, params Piece[] pieces)
        {
            var subject = new Subject();
            if (core)
                subject.Core = new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetSpans(pieces.Select(CoreSpan));
            else
            {
                var formatted = new FormattedString();
                foreach (var piece in pieces)
                    formatted.Spans.Add(Span(piece));
                subject.Label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, FormattedText = formatted };
            }
            return subject.Wrap();
        }

        public static Subject Html(bool core, string html, Action<string> tapped)
        {
            var subject = new Subject();
            if (core)
            {
                subject.Core = new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetTextType(TextType.Html).SetText(html);
                subject.Core.LinkTapped += (_, args) => tapped(args.Href);
            }
            else
            {
                subject.Label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, TextType = TextType.Html, Text = html };
                subject.Label.LinkTapped += (_, args) => tapped(args.Href);
            }
            return subject.Wrap();
        }

        private Subject Wrap()
        {
            View = Label ?? (SkUiView)new SkUiCoreHost().SetContent(Core!);
            View.HorizontalOptions = LayoutOptions.Start;
            return this;
        }

        public Subject With(Action<SkUiLabel> label, Action<SkUiCoreLabel> core)
        {
            if (Label is not null) label(Label); else core(Core!);
            return this;
        }

        public void SetSpans(params Piece[] pieces) => With(label =>
        {
            var formatted = new FormattedString();
            foreach (var piece in pieces)
                formatted.Spans.Add(Span(piece));
            label.FormattedText = formatted;
        }, core => core.SetSpans(pieces.Select(CoreSpan)));
    }

    private static Span Span(Piece piece)
    {
        var span = new Span { Text = piece.Text };
        if (piece.Tap is { } tap)
            span.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(tap) });
        return span;
    }

    private static SkUiCoreSpan CoreSpan(Piece piece)
    {
        var span = new SkUiCoreSpan(piece.Text);
        if (piece.Tap is { } tap)
            span.Tapped += (_, _) => tap();
        return span;
    }

    private static SkUiButton Button(string text) => new() { Text = text, HeightRequest = 30, WidthRequest = 80, HorizontalOptions = LayoutOptions.Start };

    private static SkUiVerticalStackLayout Stack(params ISkUiView[] children)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    private static SkUiFocusManager Arrange(SkUiView root, double width = 300, double height = 600)
    {
        SkUiTestHelpers.Arrange(root, width, height);
        return root.FocusManager;
    }

    /// <summary>The link elements of the surface, freshly built (focus state included).</summary>
    private static SkUiSemanticsNode[] Links(SkUiView root) =>
        [.. new SkUiSemanticsOwner(root).Tree.Flatten().Where(node => node.Role == SkUiSemanticsRole.Link)];

    private static string? FocusedLink(SkUiView root, SkUiFocusManager focus) =>
        Links(root).SingleOrDefault(link => link.Id == focus.FocusedPart)?.Label;

    private static Piece[] Consent(List<string> log) =>
        [new("Accept "), new("terms", () => log.Add("terms")), new(" and "), new("privacy", () => log.Add("privacy"))];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TabReachesEachLinkInTurnThenLeavesAndShiftTabComesBack(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, Consent(log));
        SkUiButton before = Button("Before"), after = Button("After");
        var root = Stack(before, subject.View, after);
        var focus = Arrange(root);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(before.IsFocused);
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(subject.IsFocused);
        Assert.Equal("terms", FocusedLink(root, focus));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(subject.IsFocused);
        Assert.Equal("privacy", FocusedLink(root, focus));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(after.IsFocused);
        Assert.Equal(0, focus.FocusedPart);

        Assert.True(focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift));
        Assert.Equal("privacy", FocusedLink(root, focus)); // Shift+Tab enters at the last link
        Assert.True(focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift));
        Assert.Equal("terms", FocusedLink(root, focus));
        Assert.True(focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift));
        Assert.True(before.IsFocused);

        // One stop in the surface's order: the label (its links inside it).
        Assert.Equal([before, subject.Node, after], focus.GetTabOrder());
        Assert.Empty(log); // nothing opened by moving
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TabLeavesTheSurfaceOnlyAfterTheLastLink(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, Consent([]));
        var focus = Arrange(Stack(subject.View));

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.CanMoveFocus(forward: true)); // UIKit asks before handing Tab over
        Assert.False(focus.CanMoveFocus(forward: false));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.False(focus.CanMoveFocus(forward: true));
        Assert.True(focus.CanMoveFocus(forward: false));
        Assert.False(focus.KeyDown(SkUiKey.Tab)); // to the next native control
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnterOpensTheFocusedLinkAndSpaceScrolls(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, Consent(log));
        var content = Stack(subject.View, new SkUiLabel { Text = "Spacer", HeightRequest = 1000 });
        var scroll = new SkUiScrollView { Content = content, HeightRequest = 200 };
        var focus = Arrange(Stack(scroll));

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal(["privacy"], log);
        Assert.True(focus.KeyDown(SkUiKey.Enter, isRepeat: true)); // a held key opens it once
        Assert.Equal(["privacy"], log);

        Assert.True(focus.KeyDown(SkUiKey.Space));
        Assert.Equal(["privacy"], log); // Space does not open a link
        Assert.Equal(175, scroll.ScrollY, Tolerance); // it scrolls by a page, as on a web page
        Assert.True(focus.KeyDown(SkUiKey.Space, SkUiKeyModifiers.Shift));
        Assert.Equal(0, scroll.ScrollY, Tolerance);
        Assert.True(subject.IsFocused);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HtmlLinksAreReachedAndOpenWithTheirHref(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var opened = new List<string>();
        var subject = Subject.Html(core, $"Read the <a href=\"{Terms}\">terms <b>here</b></a> and <a href=\"{Privacy}\">privacy</a>.", opened.Add);
        var root = Stack(subject.View);
        var focus = Arrange(root);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.Equal("terms here", FocusedLink(root, focus)); // one link in two styles is one stop
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal([Terms, Privacy], opened);
        Assert.False(focus.KeyDown(SkUiKey.Tab));
    }

    [Fact]
    public void MarkdownLinksAreReachedAndOpen()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var opened = new List<string>();
        var view = new SkUiMarkdownView
        {
            MarkdownStyle = new SkUiMarkdownStyle { FontFamily = SkUiTestHelpers.BundledFontFamily, MaximumInPlaceParseLength = int.MaxValue },
            Text = $"See [the **terms**]({Terms}) and [privacy]({Privacy})."
        };
        view.LinkTapped += (_, args) => opened.Add(args.Href);
        var root = Stack(view);
        var focus = Arrange(root);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.Equal("the terms", FocusedLink(root, focus));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.Equal("privacy", FocusedLink(root, focus));
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal([Privacy], opened);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TheRingIsDrawnAroundEachLineOfTheFocusedLink(bool core, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var rings = new List<SKRect>();
        var subject = Subject.Spans(core, new Piece("Read "), new("the terms of use", () => { }), new(" now"));
        subject.View.WidthRequest = 110; // "Read the" / "terms of" / "use now": the link runs on three lines
        if (rightToLeft)
            subject.View.FlowDirection = FlowDirection.RightToLeft;
        var root = Stack(subject.View);
        root.Look = new DefaultSkUiLook { FocusRingPainter = (_, ring) => rings.Add(ring.Bounds) };
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame();
        var focus = root.FocusManager;

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        surface.Frame(16);

        var link = Assert.Single(Links(root));
        Assert.True(link.IsFocused);
        Assert.NotNull(link.Lines);
        Assert.True(link.Lines!.Count > 1);
        // One ring per line box, just outside it (the label's own ring is not drawn).
        Assert.Equal(link.Lines.Count, rings.Count);
        Assert.False(core ? subject.Core!.IsFocusRingVisible : subject.Label!.IsFocusRingVisible);
        // The label is at the surface's origin: its coordinates are the surface's. Rings are cut to the label's bounds.
        var bounds = new SKRect(0, 0, (float)subject.View.Width, (float)subject.View.Height);
        foreach (var (line, ring) in link.Lines.OrderBy(line => line.Top).Zip(rings.OrderBy(ring => ring.Top)))
        {
            var expected = new SKRect((float)line.Left - 3, (float)line.Top - 3, (float)line.Right + 3, (float)line.Bottom + 3);
            expected.Intersect(bounds);
            Assert.Equal(expected.Left, ring.Left, Tolerance);
            Assert.Equal(expected.Right, ring.Right, Tolerance);
            Assert.Equal(expected.Top, ring.Top, Tolerance);
            Assert.Equal(expected.Bottom, ring.Bottom, Tolerance);
        }

        // A pointer press hides it (focus-visible); the link keeps focus.
        rings.Clear();
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(-50, -50)));
        surface.Frame(32);
        Assert.Empty(rings);
        Assert.True(link.Id == focus.FocusedPart);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkCutOffIsNoStopAndALabelWithOnlyCutLinksIsNone(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, new Piece("aaaa "), new("bbbb", () => { }), new(" cccc "), new("dddd", () => { }))
            .With(label => { label.LineBreakMode = LineBreakMode.TailTruncation; label.MaxLines = 1; },
                label => label.SetLineBreakMode(LineBreakMode.TailTruncation).SetMaxLines(1));
        subject.View.WidthRequest = 100; // "aaaa bbbb c…"
        var root = Stack(subject.View);
        var focus = Arrange(root);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.Equal("bbbb", FocusedLink(root, focus));
        Assert.False(focus.KeyDown(SkUiKey.Tab)); // "dddd" is cut off

        var cut = Subject.Spans(core, new Piece("aaaa bbbb cccc "), new("dddd", () => { }))
            .With(label => { label.LineBreakMode = LineBreakMode.TailTruncation; label.MaxLines = 1; },
                label => label.SetLineBreakMode(LineBreakMode.TailTruncation).SetMaxLines(1));
        cut.View.WidthRequest = 100;
        root = Stack(cut.View);
        Assert.Empty(Arrange(root).GetTabOrder());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TabScrollsTheFocusedLinkIntoViewNotJustTheLabel(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var pieces = new List<Piece> { new("first", () => { }) };
        for (var line = 0; line < 40; line++)
            pieces.Add(new Piece($" line {line:00} of the text"));
        pieces.Add(new Piece(" "));
        pieces.Add(new Piece("last", () => { }));
        var subject = Subject.Spans(core, [.. pieces]);
        subject.View.WidthRequest = 200;
        var scroll = new SkUiScrollView { Content = Stack(subject.View), HeightRequest = 200 };
        var root = Stack(scroll);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame();
        var focus = root.FocusManager;
        Assert.True(subject.View.Height > 600);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        surface.Frame(0);
        surface.Frame(1000);
        Assert.Equal(0, scroll.ScrollY, Tolerance); // the first link shows

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        surface.Frame(1016);
        surface.Frame(2000);
        var last = Links(root).Single(link => link.Label == "last");
        Assert.True(last.IsFocused);
        Assert.InRange(last.Bounds.Bottom, 0, 200 + Tolerance); // where it ends up in the viewport
        Assert.InRange(last.Bounds.Top, 0, 200);
        Assert.True(scroll.ScrollY < subject.View.Height - 200 + Tolerance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedTextKeepsTheFocusedLinkOrMovesToTheOneAtItsPlace(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, Consent(log));
        var root = Stack(subject.View);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame();
        var focus = root.FocusManager;
        var reported = new List<ISkUiAccessibleNode?>();
        focus.FocusChanged += reported.Add;
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        var privacy = focus.FocusedPart;
        Assert.Equal(2, reported.Count);

        // The text around it changes: the same link keeps focus, by its id.
        subject.With(label => label.FormattedText!.Spans[0].Text = "Please accept ", label => label.Spans[0].SetText("Please accept "));
        surface.Frame(16);
        Assert.Equal(privacy, focus.FocusedPart);
        Assert.Equal(2, reported.Count);

        // It goes: the link at its place (the last left) takes focus, and readers are told.
        subject.SetSpans(new Piece("Accept "), new("terms", () => log.Add("terms")), new(" only"));
        surface.Frame(32);
        Assert.True(subject.IsFocused);
        Assert.Equal("terms", FocusedLink(root, focus));
        Assert.Equal(3, reported.Count);
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal(["terms"], log);

        // No link left: the label is no stop any more and loses focus.
        subject.SetSpans(new Piece("Accepted"));
        surface.Frame(48);
        Assert.False(subject.IsFocused);
        Assert.Null(focus.Focused);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALabelWithATapOfItsOwnIsAStopBeforeItsLinks(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, Consent(log))
            .With(label => label.Tapped += (_, _) => log.Add("label"), label => label.Tapped += (_, _) => log.Add("label"));
        var root = Stack(subject.View);
        var focus = Arrange(root);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(subject.IsFocused);
        Assert.Equal(0, focus.FocusedPart); // the label itself, with its own ring
        Assert.True(core ? subject.Core!.IsFocusRingVisible : subject.Label!.IsFocusRingVisible);
        Assert.True(focus.KeyDown(SkUiKey.Space)); // the label's own activation
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.Equal("terms", FocusedLink(root, focus));
        Assert.False(core ? subject.Core!.IsFocusRingVisible : subject.Label!.IsFocusRingVisible);
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal(["label", "terms"], log);

        var owner = new SkUiSemanticsOwner(root);
        var text = owner.Tree.Flatten().Single(node => node.Role == SkUiSemanticsRole.Text);
        Assert.True(text.IsFocusable);
        Assert.False(text.IsFocused); // the link has focus
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IsTabStopFalseTakesTheLinksOutOfTab(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, Consent([])).With(label => label.IsTabStop = false, label => label.SetIsTabStop(false));
        var root = Stack(subject.View);
        var focus = Arrange(root);
        Assert.Empty(focus.GetTabOrder());
        Assert.False(focus.KeyDown(SkUiKey.Tab));
        Assert.All(Links(root), link => Assert.False(link.IsFocusable));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InATappableCardTheLinksComeAfterTheCardAndReadersAreGivenTheCard(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, Consent(log));
        var card = new SkUiBorder { Content = subject.View };
        card.Tapped += (_, _) => log.Add("card");
        var root = Stack(card);
        var focus = Arrange(root);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(card.IsFocused);
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(subject.IsFocused);
        Assert.NotEqual(0, focus.FocusedPart);
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal(["terms"], log); // the link, not the card

        // The link is no element of its own there: platforms report the card's element.
        var tree = new SkUiSemanticsOwner(root).Tree;
        var element = Assert.Single(tree.Flatten());
        Assert.Same(element, tree.FindFocused(subject.Node, focus.FocusedPart));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithPressFocusAPressOnALinkFocusesItAndOneOnTheTextGoesToTheCard(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, Consent([]));
        var card = new SkUiBorder { Content = subject.View };
        card.Tapped += (_, _) => { };
        var root = Stack(card);
        var focus = Arrange(root);
        focus.PointerPressFocuses = true; // Windows
        // The links are no elements inside the card: their boxes come from the label, focused on each by Tab.
        var origin = SkUiScrollController.GetContentBounds(root, subject.Node)!.Value.Location;
        focus.KeyDown(SkUiKey.Tab);
        focus.KeyDown(SkUiKey.Tab);
        var termsId = focus.FocusedPart;
        var terms = subject.Parts.FocusedPartBounds!.Value.Offset(origin.X, origin.Y);
        focus.KeyDown(SkUiKey.Tab);
        var privacyId = focus.FocusedPart;
        var privacy = subject.Parts.FocusedPartBounds!.Value.Offset(origin.X, origin.Y);
        Assert.NotEqual(termsId, privacyId);
        focus.Unfocus(subject.Node);
        Assert.Null(focus.Focused);
        var reported = new List<(ISkUiAccessibleNode? Node, int Part)>();
        focus.FocusChanged += node => reported.Add((node, focus.FocusedPart));

        void Click(Point at)
        {
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, at));
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, at));
        }

        Click(new Point(privacy.Left - 40, privacy.Center.Y)); // on " and ", plain text
        Assert.True(card.IsFocused);
        Assert.Equal([((ISkUiAccessibleNode)card, 0)], reported);

        // A press on a link focuses the label with that link (not the one focused last), once: the card does not take it first.
        reported.Clear();
        Click(terms.Center);
        Assert.True(subject.IsFocused);
        Assert.Equal(termsId, focus.FocusedPart);
        Assert.False(focus.IsRingVisible);
        Assert.Equal([(subject.Node, termsId)], reported);

        // Another link while the label has focus: that link, and readers are told.
        reported.Clear();
        Click(privacy.Center);
        Assert.True(subject.IsFocused);
        Assert.Equal(privacyId, focus.FocusedPart);
        Assert.Equal([(subject.Node, privacyId)], reported);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadersAreToldTheFocusedLinkAndCanFocusOne(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, Consent([]));
        var root = Stack(Button("Before"), subject.View);
        var focus = Arrange(root);
        var reported = new List<int>();
        focus.FocusChanged += node => reported.Add(node is null ? -1 : focus.FocusedPart);

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        var links = Links(root);
        Assert.Equal([0, links[0].Id, links[1].Id], reported); // each link as focus reaches it
        var tree = new SkUiSemanticsOwner(root).Tree;
        Assert.Equal(links[1].Id, tree.FindFocused(subject.Node, focus.FocusedPart)!.Id);
        Assert.Equal([false, true], links.Select(link => link.IsFocused));
        Assert.False(tree.Flatten().Single(node => node.Role == SkUiSemanticsRole.Text).IsFocusable); // the links are the stops

        // A screen reader (TalkBack's keyboard focus, UI Automation's SetFocus) focuses a link: the label, with that link.
        Assert.True(focus.FocusElement(subject.Node, links[0].PartIndex));
        Assert.Equal(links[0].Id, focus.FocusedPart);
        Assert.Equal(links[0].Id, reported[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProgrammaticFocusFocusesTheFirstLinkAndAPressMakesALinkTheOneTabGoesOnFrom(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, [.. Consent([]), new Piece(" or "), new("cookies", () => { })]);
        var root = Stack(subject.View);
        var focus = Arrange(root);

        Assert.True(core ? subject.Core!.Focus() : subject.Label!.Focus());
        Assert.Equal("terms", FocusedLink(root, focus));

        var privacy = Links(root).Single(link => link.Label == "privacy");
        var at = privacy.Bounds.Center;
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, at));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, at));
        Assert.Equal(privacy.Id, focus.FocusedPart);
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.Equal("cookies", FocusedLink(root, focus));
    }

    [Fact]
    public void AButtonWithTappableSpansStaysOneStop()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var formatted = new FormattedString();
        formatted.Spans.Add(Span(new Piece("Accept ")));
        formatted.Spans.Add(Span(new Piece("terms", () => { })));
        var button = new SkUiButton { FontFamily = SkUiTestHelpers.BundledFontFamily, FormattedText = formatted };
        button.Clicked += (_, _) => { };
        var focus = Arrange(Stack(button));

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(button.IsFocused);
        Assert.Equal(0, focus.FocusedPart);
        Assert.False(focus.KeyDown(SkUiKey.Tab));
    }
}
