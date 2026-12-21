using MauiSkiaUi.Core;
using MauiSkiaUi.Markdown;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Links in a label's text (tappable spans, HTML links) as elements of their own for screen readers (1.22 C3): the label is read in full
/// and each link follows as its child, where it is drawn, and activating it is a tap on it; on both layers.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class LinkSemanticsTests
{
    private const string Terms = "https://example.com/terms";
    private const string Privacy = "https://example.com/privacy";
    private const double Tolerance = 0.5;
    private const double Left = 10;
    private const double Top = 20;

    private sealed record Piece(string Text, Action? Tap = null, string? Target = null, string? Description = null);

    /// <summary>The same label on either layer, in a padded stack of 300 × 400.</summary>
    private sealed class Subject
    {
        public SkUiLabel? Label;
        public SkUiCoreLabel? Core;
        public SkUiView View = null!;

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

        public static Subject Html(bool core, string html, Action<string>? tapped = null)
        {
            var subject = new Subject();
            if (core)
            {
                subject.Core = new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetTextType(TextType.Html).SetText(html);
                subject.Core.LinkTapped += (_, args) => tapped?.Invoke(args.Href);
            }
            else
            {
                subject.Label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, TextType = TextType.Html, Text = html };
                subject.Label.LinkTapped += (_, args) => tapped?.Invoke(args.Href);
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

        public int SpanAt(Point point) => Label is not null
            ? Label.SpanAt(point) is { } span ? Label.FormattedText!.Spans.IndexOf(span) : -1
            : Core!.SpanAt(point) is { } coreSpan ? Array.IndexOf([.. Core.Spans], coreSpan) : -1;

        public void SetText(string text) => With(label => label.Text = text, core => core.SetText(text));
    }

    private static Span Span(Piece piece)
    {
        var span = new Span { Text = piece.Text };
        if (piece.Tap is { } tap)
            span.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(tap) });
        if (piece.Target is { } target)
            SkUiSpan.SetLinkTarget(span, target);
        if (piece.Description is { } description)
            SemanticProperties.SetDescription(span, description);
        return span;
    }

    private static SkUiCoreSpan CoreSpan(Piece piece)
    {
        var span = new SkUiCoreSpan(piece.Text).SetLinkTarget(piece.Target).SetSemanticDescription(piece.Description);
        if (piece.Tap is { } tap)
            span.Tapped += (_, _) => tap();
        return span;
    }

    private static SkUiSemanticsOwner Owner(SkUiView view)
    {
        var root = new SkUiVerticalStackLayout { Padding = new Thickness(Left, Top) };
        root.Children.Add(view);
        SkUiTestHelpers.Arrange(root, 300, 400);
        return new SkUiSemanticsOwner(root);
    }

    private static SkUiSemanticsNode[] Links(SkUiSemanticsOwner owner) =>
        [.. owner.Tree.Flatten().Where(node => node.Role == SkUiSemanticsRole.Link)];

    private static string[] Labels(SkUiSemanticsOwner owner) => [.. Links(owner).Select(link => link.Label ?? "")];

    private static double Advance()
    {
        using var typeface = SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "RobotoMono-Regular.ttf"));
        using var font = new SKFont(typeface, 16) { LinearMetrics = true };
        return font.MeasureText("0");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TappableSpansAreLinksUnderTheLabelReadInFull(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, new Piece("Accept "), new("terms", () => log.Add("terms")), new(" and "), new("privacy", () => log.Add("privacy")))
            .With(label => label.AutomationId = "Consent", label => label.SetAutomationId("Consent"));
        var owner = Owner(subject.View);

        var text = Assert.Single(owner.Tree.Root.Children);
        Assert.Equal((SkUiSemanticsRole.Text, "Accept terms and privacy"), (text.Role, text.Label));
        Assert.Equal(SkUiSemanticsActions.None, text.Actions);
        Assert.Equal(["terms", "privacy"], text.Children.Select(link => link.Label!));
        var advance = Advance();
        foreach (var (link, start, length, id) in new[] { (text.Children[0], 7, 5, "Consent_Link0"), (text.Children[1], 17, 7, "Consent_Link1") })
        {
            Assert.Equal((SkUiSemanticsRole.Link, SkUiSemanticsActions.Activate, true, id), (link.Role, link.Actions, link.IsEnabled, link.AutomationId));
            Assert.True(link.IsFocusable); // a Tab stop (LinkKeyboardTests)
            Assert.Equal(Left + start * advance, link.Bounds.Left, Tolerance);
            Assert.Equal(length * advance, link.Bounds.Width, Tolerance);
            Assert.InRange(link.Bounds.Center.Y, text.Bounds.Top, text.Bounds.Bottom);
            Assert.Same(link, owner.Tree.HitTest(link.Bounds.Center));
        }
        Assert.Same(text, owner.Tree.HitTest(new Point(Left + advance * 2, text.Bounds.Center.Y)));

        Assert.True(owner.Perform(text.Children[1].Id, SkUiSemanticsActions.Activate));
        Assert.Equal(["privacy"], log);
        Assert.False(owner.Perform(text.Children[1].Id, SkUiSemanticsActions.LongPress));
        Assert.False(owner.Perform(text.Id, SkUiSemanticsActions.Activate));

        // The ids stay between builds: the reader keeps its place.
        var ids = text.Children.Select(link => link.Id).ToArray();
        owner.Invalidate();
        Assert.Equal(ids, Links(owner).Select(link => link.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnHtmlLinkInTwoStylesIsOneLinkAndOpensOnce(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var tapped = new List<string>();
        var subject = Subject.Html(core, $"See <a href=\"{Terms}\">the <b>terms</b></a> or <a href=\"{Privacy}\">privacy</a>.", tapped.Add);
        var commands = new List<object?>();
        subject.With(label => label.LinkTappedCommand = new Command<string>(commands.Add), _ => { });
        var owner = Owner(subject.View);

        var text = Assert.Single(owner.Tree.Root.Children);
        Assert.Equal("See the terms or privacy.", text.Label);
        Assert.Equal(["the terms", "privacy"], Labels(owner));
        Assert.Equal(9 * Advance(), Links(owner)[0].Bounds.Width, Tolerance);
        Assert.True(owner.Perform(Links(owner)[0].Id, SkUiSemanticsActions.Activate));
        Assert.Equal([Terms], tapped);
        if (!core)
            Assert.Equal([Terms], commands);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NeighboringSpansWithOneTargetAreOneLink(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        Piece[] pieces =
        [
            new("read ", () => log.Add("first"), Terms), new("more", () => log.Add("second"), Terms), new("next", () => log.Add("next"), Privacy),
            new(" and ", null, Privacy), new("again", () => log.Add("again"), Privacy), new("a", () => log.Add("a")), new("b", () => log.Add("b"))
        ];
        var owner = Owner(Subject.Spans(core, pieces).View);
        Assert.Equal(["read more", "next", "again", "a", "b"], Labels(owner));
        Assert.True(owner.Perform(Links(owner)[0].Id, SkUiSemanticsActions.Activate));
        Assert.Equal(["first"], log);
    }

    [Fact]
    public void HtmlConvertedToSpansKeepsItsLinksWhole()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        const string html = $"See <a href=\"{Terms}\">the <b>terms</b></a>";
        var tapped = new List<string>();
        var view = Owner(new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, FormattedText = SkUiHtml.ToFormattedString(html, 16, tapped.Add) });
        var core = Owner(new SkUiCoreHost().SetContent(
            new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetSpans(SkUiHtml.ToCoreSpans(html, 16, tapped.Add))));
        foreach (var owner in new[] { view, core })
        {
            Assert.Equal(["the terms"], Labels(owner));
            Assert.True(owner.Perform(Links(owner)[0].Id, SkUiSemanticsActions.Activate));
        }
        Assert.Equal([Terms, Terms], tapped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWrappedLinkIsHitOnItsLinesOnly(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var advance = Advance();
        // "aaaa bbbb" / "cccc dddd": the link runs from the end of one line to the start of the next.
        var subject = Subject.Spans(core, new Piece("aaaa "), new("bbbb cccc", () => { }), new(" dddd"));
        subject.View.WidthRequest = advance * 9.5;
        var owner = Owner(subject.View);
        var text = Assert.Single(owner.Tree.Root.Children);
        var link = Assert.Single(text.Children);
        Assert.Equal("bbbb cccc", link.Label);
        Assert.Equal(Left, link.Bounds.Left, Tolerance);
        Assert.Equal(advance * 9, link.Bounds.Width, Tolerance);
        Assert.Equal(text.Bounds.Height, link.Bounds.Height, 3.0);

        var line = text.Bounds.Height / 2;
        Assert.Same(text, owner.Tree.HitTest(new Point(Left + advance * 2, Top + line * 0.5)));
        Assert.Same(link, owner.Tree.HitTest(new Point(Left + advance * 7, Top + line * 0.5)));
        Assert.Same(link, owner.Tree.HitTest(new Point(Left + advance * 2, Top + line * 1.5)));
        Assert.Same(text, owner.Tree.HitTest(new Point(Left + advance * 7, Top + line * 1.5)));
    }

    [Theory]
    [InlineData(false, LineBreakMode.TailTruncation)]
    [InlineData(true, LineBreakMode.TailTruncation)]
    [InlineData(false, LineBreakMode.WordWrap)]
    [InlineData(true, LineBreakMode.WordWrap)]
    public void ALinkCutOffIsNoElementAndAPartlyCutOneIsWhereItShows(bool core, LineBreakMode mode)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var advance = Advance();
        var log = new List<string>();
        var subject = Subject.Spans(core, new Piece("aaaa "), new("bbbb", () => { }), new(" cccc "), new("dddd", () => log.Add("cut")))
            .With(label => { label.LineBreakMode = mode; label.MaxLines = 1; }, label => label.SetLineBreakMode(mode).SetMaxLines(1));
        subject.View.WidthRequest = advance * 9.5; // "aaaa b..." or "aaaa bbbb"
        var owner = Owner(subject.View);
        var link = Assert.Single(Links(owner));
        Assert.Equal("bbbb", link.Label);
        Assert.Equal(Left + advance * 9, link.Bounds.Right, Tolerance);

        // One the truncation cuts after its element was read: nothing opens that does not show.
        subject.View.WidthRequest = advance * 40;
        owner = Owner(Detach(subject.View));
        var cut = Links(owner)[1];
        Assert.True(owner.Perform(cut.Id, SkUiSemanticsActions.Activate));
        subject.View.WidthRequest = advance * 8.5;
        SkUiTestHelpers.Arrange((SkUiView)subject.View.Parent, 300, 400);
        Assert.False(((ISkUiAccessibleNode)(core ? subject.Core! : subject.Label!)).PerformSemanticsPartAction(cut.PartIndex, SkUiSemanticsActions.Activate));
        Assert.Equal(["cut"], log);
    }

    private static SkUiView Detach(SkUiView view)
    {
        ((SkUiVerticalStackLayout)view.Parent).Children.Remove(view);
        return view;
    }

    public static TheoryData<bool, string> Placements
    {
        get
        {
            var data = new TheoryData<bool, string>();
            foreach (var core in new[] { false, true })
                foreach (var placement in new[] { "padded", "centered", "shrunk", "grown", "rtl" })
                    data.Add(core, placement);
            return data;
        }
    }

    /// <summary>However the text is placed, the link's box is where a tap hits the span, and nowhere else.</summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void ALinksFrameIsWhereItsSpanIsTapped(bool core, string placement)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var text = placement == "rtl" ? ("אבג ", "דהו זח", " טי") : ("aaaa ", "bbbb cc", " dddd");
        var subject = Subject.Spans(core, new Piece(text.Item1), new(text.Item2, () => { }), new(text.Item3));
        subject.View.WidthRequest = placement == "shrunk" ? 90 : 260;
        subject.View.HeightRequest = 60;
        switch (placement)
        {
            case "padded":
                subject.With(label => label.Padding = new Thickness(30, 10, 5, 0), label => label.SetPadding(new Thickness(30, 10, 5, 0)));
                break;
            case "centered":
                subject.With(label => label.HorizontalTextAlignment = label.VerticalTextAlignment = TextAlignment.Center,
                    label => label.SetHorizontalTextAlignment(TextAlignment.Center).SetVerticalTextAlignment(TextAlignment.Center));
                break;
            case "shrunk":
                subject.With(label => { label.ShrinkToFit = true; label.MaxLines = 1; label.Padding = new Thickness(6, 4); },
                    label => label.SetShrinkToFit(true).SetMaxLines(1).SetPadding(new Thickness(6, 4)));
                break;
            case "grown":
                subject.With(label => { label.GrowToFill = true; label.MaxLines = 1; label.MaximumFontScale = 3; },
                    label => label.SetGrowToFill(true).SetMaxLines(1).SetMaximumFontScale(3));
                break;
        }
        var link = Assert.Single(Links(Owner(subject.View)));
        Assert.Null(link.Lines);
        var box = link.Bounds.Offset(-Left, -Top);
        Assert.True(box.Width > 10);
        for (var x = 0.5; x < subject.View.WidthRequest; x += 1)
            if (Math.Abs(x - box.Left) > Tolerance && Math.Abs(x - box.Right) > Tolerance)
                Assert.Equal(x > box.Left && x < box.Right, subject.SpanAt(new Point(x, box.Center.Y)) == 1);
        Assert.NotEqual(1, subject.SpanAt(new Point(box.Center.X, box.Top - 4)));
        Assert.Equal(1, subject.SpanAt(new Point(box.Center.X, box.Top + 1)));
    }

    [Fact]
    public void OnlyTheLinksOfAScrolledLabelThatShowAreElements()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Html(core: false, $"<a href=\"{Terms}\">first</a><br>2<br>3<br>4<br>5<br>6<br>7<br>8<br>9<br><a href=\"{Privacy}\">last</a>");
        var scroll = new SkUiScrollView { Content = subject.View, HeightRequest = 60 };
        var owner = Owner(scroll);
        Assert.Equal(["first"], Labels(owner));
        scroll.ScrollToAsync(0, 1000, false);
        owner.Invalidate();
        Assert.Equal(["last"], Labels(owner));
        Assert.InRange(Links(owner)[0].Bounds.Bottom, Top, Top + 60);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkTakesTheActivationFromTheLabelsOwnTap(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, new Piece("Open "), new("terms", () => log.Add("link")))
            .With(label => label.Tapped += (_, _) => log.Add("label"), label => label.Tapped += (_, _) => log.Add("label"));
        var owner = Owner(subject.View);
        var text = Assert.Single(owner.Tree.Root.Children);
        Assert.Equal(SkUiSemanticsActions.Activate, text.Actions);
        var link = Assert.Single(text.Children);
        Assert.True(owner.Perform(link.Id, SkUiSemanticsActions.Activate));
        Assert.Equal(["link"], log);
        Assert.True(owner.Perform(text.Id, SkUiSemanticsActions.Activate));
        Assert.Equal(["link", "label"], log);
    }

    [Fact]
    public void ASpansRecognizersAreActivatedByTheirOwnCountAndButton()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        TapGestureRecognizer Tap(string name, int taps, ButtonsMask buttons = ButtonsMask.Primary) =>
            new() { NumberOfTapsRequired = taps, Buttons = buttons, Command = new Command(() => log.Add(name)) };
        var twice = new Span { Text = "twice", GestureRecognizers = { Tap("double", 2) } };
        var both = new Span { Text = "both", GestureRecognizers = { Tap("two", 2), Tap("right", 1, ButtonsMask.Secondary), Tap("one", 1) } };
        var right = new Span { Text = "right", GestureRecognizers = { Tap("secondary", 1, ButtonsMask.Secondary) } };
        var label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, FormattedText = new FormattedString { Spans = { twice, both, right } } };
        Point? position = null;
        ((TapGestureRecognizer)twice.GestureRecognizers[0]).Tapped += (_, args) => position = args.GetPosition(label);
        var owner = Owner(label);
        foreach (var link in Links(owner))
            Assert.True(owner.Perform(link.Id, SkUiSemanticsActions.Activate));
        Assert.Equal(["double", "one", "secondary"], log);
        Assert.Equal(Links(owner)[0].Bounds.Center.X - Left, position!.Value.X, Tolerance); // the middle of its first line
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InsideATappableCardOrADescribedGroupTheLinksAreNotSeparate(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var card = new SkUiBorder { Content = Subject.Spans(core, new Piece("Accept "), new("terms", () => { })).View };
        card.Tapped += (_, _) => { };
        var element = Assert.Single(Owner(card).Tree.Flatten());
        Assert.Equal("Accept terms", element.Label);

        var group = new SkUiBorder { Content = Subject.Spans(core, new Piece("Accept "), new("terms", () => { })).View };
        SemanticProperties.SetDescription(group, "Consent");
        element = Assert.Single(Owner(group).Tree.Flatten());
        Assert.Equal("Consent", element.Label);
    }

    [Theory]
    [InlineData(SkUiSelectionMode.None, 2)]
    [InlineData(SkUiSelectionMode.Single, 0)]
    public void ASelectableRowStaysOneElementAndAPlainOneHasItsLinks(SkUiSelectionMode mode, int links)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var list = new SkUiCollectionView
        {
            HeightRequest = 200, SelectionMode = mode, ItemsSource = new[] { "One", "Two" },
            ItemTemplate = new DataTemplate(() => Subject.Html(core: false, $"See <a href=\"{Terms}\">terms</a>").View)
        };
        var owner = Owner(list);
        Assert.Equal(links, Links(owner).Length);
        Assert.Equal(2, owner.Tree.Flatten().Count(node => node.Label == "See terms"));
    }

    [Fact]
    public void ButtonsWithTappableSpansStayOneElement()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var button = new SkUiButton { FontFamily = SkUiTestHelpers.BundledFontFamily, FormattedText = new FormattedString { Spans = { Span(new("Go", () => { })) } } };
        var core = new SkUiCoreButton();
        core.SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetSpans(CoreSpan(new("Go", () => { })));
        foreach (var view in new SkUiView[] { button, new SkUiCoreHost().SetContent(core) })
        {
            var element = Assert.Single(Owner(view).Tree.Flatten());
            Assert.Equal((SkUiSemanticsRole.Button, "Go"), (element.Role, element.Label));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkThatStaysKeepsItsIdAndOneThatWentOpensNothing(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var tapped = new List<string>();
        var subject = Subject.Html(core, $"<a href=\"{Terms}\">terms</a> <a href=\"{Privacy}\">privacy</a>", tapped.Add);
        var owner = Owner(subject.View);
        var (terms, privacy) = (Links(owner)[0], Links(owner)[1]);

        // The text changed and no tree was read since: the second link is the first run now.
        subject.SetText($"<a href=\"{Privacy}\">privacy</a> now");
        SkUiTestHelpers.Arrange((SkUiView)subject.View.Parent, 300, 400);
        var node = (ISkUiAccessibleNode)(core ? subject.Core! : subject.Label!);
        Assert.False(node.PerformSemanticsPartAction(terms.PartIndex, SkUiSemanticsActions.Activate));
        Assert.True(node.PerformSemanticsPartAction(privacy.PartIndex, SkUiSemanticsActions.Activate));
        Assert.Equal([Privacy], tapped);

        owner.Invalidate();
        Assert.Equal(privacy.Id, Assert.Single(Links(owner)).Id);
        subject.SetText("nothing to open");
        owner.Invalidate();
        Assert.Empty(Links(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATapAddedToASpanLaterMakesItALink(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, new Piece("Accept "), new("terms"));
        var owner = Owner(subject.View);
        Assert.Empty(Links(owner));
        var tap = new TapGestureRecognizer();
        EventHandler<SkUiTappedEventArgs> handler = (_, _) => { };
        subject.With(label => label.FormattedText!.Spans[1].GestureRecognizers.Add(tap), label => label.Spans[1].Tapped += handler);
        Assert.Equal(["terms"], Labels(owner));
        subject.With(label => label.FormattedText!.Spans[1].GestureRecognizers.Remove(tap), label => label.Spans[1].Tapped -= handler);
        Assert.Empty(Links(owner));
    }

    [Fact]
    public void ALabelStopsListeningToSpansItNoLongerShows()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var label = Subject.Spans(core: false, new Piece("terms", () => { })).Label!;
        var owner = Owner(label);
        Assert.Single(Links(owner));
        var span = label.FormattedText!.Spans[0];
        label.FormattedText = new FormattedString { Spans = { new Span { Text = "other" } } };
        owner.Invalidate(); // the next frame does
        Assert.Empty(Links(owner));
        var version = owner.Version;
        span.GestureRecognizers.Clear();
        Assert.NotNull(owner.Tree);
        Assert.Equal(version, owner.Version);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADisabledLabelsLinksAreDimmedAndDoNothing(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var log = new List<string>();
        var subject = Subject.Spans(core, new Piece("terms", () => log.Add("link"))).With(label => label.IsEnabled = false, label => label.SetIsEnabled(false));
        var owner = Owner(subject.View);
        var link = Assert.Single(Links(owner));
        Assert.False(link.IsEnabled);
        Assert.False(owner.Perform(link.Id, SkUiSemanticsActions.Activate));
        Assert.Empty(log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkIsReadAsDrawnOrByItsDescription(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, new Piece("read "), new("here", () => { }, Description: "The terms"), new(" or "), new("there", () => { }), new("?", () => { }, Privacy))
            .With(label => label.TextTransform = TextTransform.Uppercase, label => label.SetTextTransform(TextTransform.Uppercase));
        // An icon with no text: where it leads.
        var icon = new SkUiInlineObject(16, 16, 16, _ => { });
        subject.With(label => { SkUiSpan.SetInlineObject(label.FormattedText!.Spans[4], icon); label.FormattedText.Spans[4].Text = null; },
            label => label.Spans[4].SetInlineObject(icon).SetText(null));
        var owner = Owner(subject.View);
        Assert.Equal("READ HERE OR THERE", Assert.Single(owner.Tree.Root.Children).Label);
        Assert.Equal(["The terms", "THERE", Privacy], Labels(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALabelOfIconLinksIsReadByTheirNames(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var icon = new SkUiInlineObject(16, 16, 16, _ => { });
        // Described, with a target only, and with nothing to read: no element.
        var subject = Subject.Spans(core, new Piece("x", () => { }, Description: "Our page"), new("x", () => { }, Privacy), new("x", () => { }))
            .With(label =>
            {
                foreach (var span in label.FormattedText!.Spans)
                {
                    SkUiSpan.SetInlineObject(span, icon);
                    span.Text = null;
                }
            }, label =>
            {
                foreach (var span in label.Spans)
                    span.SetInlineObject(icon).SetText(null);
            });
        var owner = Owner(subject.View);
        Assert.Equal($"Our page, {Privacy}", Assert.Single(owner.Tree.Root.Children).Label);
        Assert.Equal(["Our page", Privacy], Labels(owner));
    }

    [Fact]
    public void AHiddenLabelHasNoLinksAndAHeadingKeepsThem()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core: false, new Piece("terms", () => { }));
        SemanticProperties.SetHeadingLevel(subject.Label!, SemanticHeadingLevel.Level1);
        var owner = Owner(subject.View);
        Assert.Equal(SemanticHeadingLevel.Level1, Assert.Single(owner.Tree.Root.Children).HeadingLevel);
        Assert.Equal(SemanticHeadingLevel.None, Assert.Single(Links(owner)).HeadingLevel);
        AutomationProperties.SetIsInAccessibleTree(subject.Label!, false);
        owner.Invalidate();
        Assert.Empty(owner.Tree.Flatten());
    }

    [Fact]
    public void AMarkdownLinkInTwoStylesIsOneLink()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var tapped = new List<string>();
        var view = new SkUiMarkdownView
        {
            MarkdownStyle = new SkUiMarkdownStyle { FontFamily = SkUiTestHelpers.BundledFontFamily, MaximumInPlaceParseLength = int.MaxValue },
            Text = $"See [the **terms**]({Terms}) and [privacy]({Privacy})."
        };
        view.LinkTapped += (_, args) => tapped.Add(args.Href);
        var owner = Owner(view);
        Assert.Equal(["the terms", "privacy"], Labels(owner));
        Assert.True(owner.Perform(Links(owner)[0].Id, SkUiSemanticsActions.Activate));
        Assert.Equal([Terms], tapped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpansNewTargetOrDescriptionReachesReadersWithoutAFrame(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var subject = Subject.Spans(core, new Piece("read ", () => { }, Terms), new("more", () => { }, Terms));
        var owner = Owner(subject.View);
        Assert.Equal(["read more"], Labels(owner));

        subject.With(label => SkUiSpan.SetLinkTarget(label.FormattedText!.Spans[1], Privacy), label => label.Spans[1].SetLinkTarget(Privacy));
        Assert.Equal(["read", "more"], Labels(owner));

        subject.With(label => SemanticProperties.SetDescription(label.FormattedText!.Spans[1], "Privacy policy"),
            label => label.Spans[1].SetSemanticDescription("Privacy policy"));
        Assert.Equal(["read", "Privacy policy"], Labels(owner));
    }

    private sealed class WrappedPart : SkUiBorder
    {
        private readonly int _id = SkUiSemanticsTree.NewId();
        public double Break = 40;

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.AddPart(new SkUiSemanticsPart(_id, _id, new Rect(0, 0, 100, 40), "terms", "_Link0", Role: SkUiSemanticsRole.Link,
                Lines: [new Rect(0, 0, 100, 20), new Rect(0, 20, Break, 20)]));
        }
    }

    [Fact]
    public void ALinkThatWrapsElsewhereInTheSameBoundsIsReportedAsChanged()
    {
        var view = new WrappedPart { WidthRequest = 100, HeightRequest = 40 };
        var owner = Owner(view);
        var before = owner.Tree;
        owner.Invalidate();
        Assert.Empty(owner.Tree.Diff(before).Changed);

        view.Break = 60;
        owner.Invalidate();
        var after = owner.Tree;
        Assert.Equal(Assert.Single(before.Flatten(), node => node.Role == SkUiSemanticsRole.Link).Bounds, Assert.Single(Links(owner)).Bounds);
        Assert.Equal([Links(owner)[0].Id], after.Diff(before).Changed);
    }

    private sealed class LinkView : SkUiBorder
    {
        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.Role = SkUiSemanticsRole.Link;
        }
    }

    [Fact]
    public void AControlOfTheAppsWithTheLinkRoleReadsItsTextsAsOne()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var element = Assert.Single(Owner(new LinkView { Content = new SkUiLabel { Text = "Docs", FontFamily = SkUiTestHelpers.BundledFontFamily } }).Tree.Flatten());
        Assert.Equal((SkUiSemanticsRole.Link, "Docs"), (element.Role, element.Label));
    }
}
