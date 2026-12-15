using MauiSkiaUi;
using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUiDemo;

/// <summary>
/// Badges on any drawn view (<see cref="SkUiBadge"/>'s attached properties, a <see cref="SkUiCoreBadge"/> on Core): icon
/// buttons with a count, a dot, a long count and an icon anchored to their image, a badge with an icon and a text, one with its
/// own painter, a row of tab-like labels, an avatar, and the same on Core nodes. The count editors (and a tap on the inbox)
/// change the inbox buttons; the visibility, motion, color and size editors every badge; the placement and ring editors only the
/// icon buttons' (both layers), so the other rows keep their own placement. The badges stick out of their views, outside the
/// views' clips.
/// </summary>
public sealed class BadgesDemoPage : ComponentDemoPage
{
    private const string RightToLeft = "Right to left";
    private const string Count = "Count";
    private const double Tolerance = 0.001; // editor values compared back (both layers hold the same)

    private readonly List<SkUiView> _badged = []; // the icon buttons: every editor
    private readonly List<SkUiView> _others = []; // the other rows: the visibility, color and size editors
    private readonly List<SkUiCoreBadge> _coreBadges = [];
    private readonly SkUiButton _inbox;
    private readonly SkUiCoreBadge _coreInbox;
    private int _count = 3;

    public BadgesDemoPage() : base("Badges", new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(16) }, native: null,
        widthRange: (260, 420, 320), heightRange: (240, 720, 560))
    {
        var stack = (SkUiVerticalStackLayout)SkiaControl;

        // Icon buttons: a count on the image, a dot, a long count.
        _inbox = IconButton("Inbox", DemoAssets.VectorFlag);
        SkUiBadge.SetCount(_inbox, _count);
        _inbox.Clicked += (_, _) => SetCount(_count + 1);
        var settings = IconButton("Settings", DemoAssets.VectorGear);
        SkUiBadge.SetText(settings, "");
        SkUiBadge.SetSemanticDescription(settings, "update available");
        var tasks = IconButton("Done", DemoAssets.VectorCheck);
        SkUiBadge.SetCount(tasks, 1200);
        SkUiBadge.SetMaxCount(tasks, 999);
        var backup = IconButton("Backup", DemoAssets.VectorGear);
        SkUiBadge.SetIcon(backup, BadgeIcon());
        SkUiBadge.SetSemanticDescription(backup, "up to date");
        stack.Children.Add(Caption("Icon buttons, anchored to the image"));
        stack.Children.Add(new SkUiHorizontalStackLayout { Spacing = 28, Padding = new Thickness(4, 10), Children = { _inbox, settings, tasks, backup } });

        // A wide button: the badge just after its centered text, not at the far edge.
        var messages = new SkUiButton { Text = "Messages", WidthRequest = 260, HorizontalOptions = LayoutOptions.Start };
        SkUiBadge.SetText(messages, "5");
        SkUiBadge.SetAnchor(messages, SkUiBadgeAnchor.Text);
        SkUiBadge.SetAlignment(messages, SkUiBadgeAlignment.End);
        SkUiBadge.SetOverhang(messages, 1);
        SkUiBadge.SetOffset(messages, new Point(6, 0));
        _others.Add(messages);
        stack.Children.Add(Caption("A wide button, after the text: anchor Text, End"));
        stack.Children.Add(messages);

        // An icon before the text, and a badge with its own shape.
        var saved = new SkUiButton { Text = "Saved" };
        SkUiBadge.SetText(saved, "new");
        SkUiBadge.SetIcon(saved, BadgeIcon());
        var offer = new SkUiButton { Text = "Offers" };
        SkUiBadge.SetText(offer, "SALE");
        SkUiBadge.SetPainter(offer, DrawTag);
        SkUiBadge.SetPadding(offer, new Thickness(8, 1)); // room for the tag's point
        _others.Add(saved);
        _others.Add(offer);
        stack.Children.Add(Caption("An icon and a text; a painter of its own"));
        stack.Children.Add(new SkUiHorizontalStackLayout { Spacing = 44, Padding = new Thickness(4, 10), Children = { saved, offer } });

        // A tab-like row: badges inside the labels' end (overhang 0), so the row's clip doesn't cut them. Even padding: a label's
        // padding is not mirrored right to left.
        var tabs = new SkUiHorizontalStackLayout { Spacing = 4 };
        foreach (var (name, badge) in new[] { ("Chats", "12"), ("Calls", ""), ("Status", (string?)null) })
        {
            var tab = new SkUiLabel
            {
                Text = name, Padding = new Thickness(30, 10), BackgroundColor = DemoColors.Accent.WithAlpha(0.12f),
                TextColor = DemoColors.Ink, CornerRadius = 8,
            };
            SkUiBadge.SetText(tab, badge);
            SkUiBadge.SetOverhang(tab, 0);
            SkUiBadge.SetOffset(tab, new Point(-3, 3));
            _others.Add(tab);
            tabs.Children.Add(tab);
        }
        stack.Children.Add(Caption("Tab-like labels, inside: overhang 0"));
        stack.Children.Add(tabs);

        // An avatar: a ringed status count at its bottom end, on its circle.
        var avatar = new SkUiAvatarView
        {
            Text = "Ada Lovelace", Initials = SkUiAvatarInitials.FirstAndLastWord, WidthRequest = 48, HeightRequest = 48,
            AvatarColorMode = SkUiAvatarColorMode.LightBackground,
        };
        SkUiBadge.SetText(avatar, "2");
        SkUiBadge.SetAlignment(avatar, SkUiBadgeAlignment.BottomEnd);
        SkUiBadge.SetOverhang(avatar, 0.2);
        SkUiBadge.SetBorderWidth(avatar, 2);
        _others.Add(avatar);
        stack.Children.Add(Caption("An avatar: bottom end, ringed"));
        stack.Children.Add(new SkUiContentView { Padding = new Thickness(4, 4, 12, 12), HorizontalOptions = LayoutOptions.Start, Content = avatar });

        // Core nodes: the same badges as SkUiCoreBadge objects.
        _coreInbox = new SkUiCoreBadge().SetCount(_count).SetAnchor(SkUiBadgeAnchor.Image);
        var coreRow = new SkUiCoreHorizontalStackLayout().SetSpacing(20);
        coreRow.Add(CoreIconButton("Core inbox", DemoAssets.VectorFlag, _coreInbox));
        coreRow.Add(CoreIconButton("Core settings", DemoAssets.VectorGear, new SkUiCoreBadge().SetText("").SetAnchor(SkUiBadgeAnchor.Image)));
        coreRow.Add(CoreIconButton("Core backup", DemoAssets.VectorGear, new SkUiCoreBadge().SetIcon(BadgeIcon()).SetSemanticDescription("up to date").SetAnchor(SkUiBadgeAnchor.Image)));
        stack.Children.Add(Caption("Core nodes: SkUiCoreBadge"));
        stack.Children.Add(new SkUiCoreHost { Margin = new Thickness(4, 10), ClipToBounds = false }.SetContent(coreRow));

        DocumentTypes(typeof(SkUiCoreBadge));
        Number(Count, 0, 1200, _count, value => SetCount((int)value), () => _count, whole: true);
        Number(nameof(SkUiCoreBadge.MaxCount), 1, 999, 99, value =>
        {
            SkUiBadge.SetMaxCount(_inbox, (int)value);
            _coreInbox.SetMaxCount((int)value);
        }, () => Agreed(SkUiBadge.GetMaxCount(_inbox), _coreInbox.MaxCount), whole: true);
        Toggle(nameof(SkUiCoreBadge.AnimatesChanges), true, value => Apply(view => SkUiBadge.SetAnimatesChanges(view, value), badge => badge.SetAnimatesChanges(value), all: true),
            () => SkUiBadge.GetAnimatesChanges(_inbox) && _coreInbox.AnimatesChanges);
        Choice(nameof(SkUiCoreBadge.Alignment), Enum.GetValues<SkUiBadgeAlignment>(), SkUiBadgeAlignment.TopEnd, value => Apply(
                view => SkUiBadge.SetAlignment(view, value), badge => badge.SetAlignment(value)),
            () => SkUiBadge.GetAlignment(_inbox) == _coreInbox.Alignment ? _coreInbox.Alignment : (SkUiBadgeAlignment)(-1));
        Number(nameof(SkUiCoreBadge.Overhang), 0, 1, 0.5, value => Apply(view => SkUiBadge.SetOverhang(view, value), badge => badge.SetOverhang(value)),
            () => Agreed(SkUiBadge.GetOverhang(_inbox) < 0 ? 0.5 : SkUiBadge.GetOverhang(_inbox), _coreInbox.Overhang < 0 ? 0.5 : _coreInbox.Overhang));
        Choice(nameof(SkUiCoreBadge.Anchor), Enum.GetValues<SkUiBadgeAnchor>(), SkUiBadgeAnchor.Image, value => Apply(
                view => SkUiBadge.SetAnchor(view, value), badge => badge.SetAnchor(value)),
            () => SkUiBadge.GetAnchor(_inbox) == _coreInbox.Anchor ? _coreInbox.Anchor : (SkUiBadgeAnchor)(-1));
        Toggle(nameof(SkUiCoreBadge.IsVisible), true, value => Apply(view => SkUiBadge.SetIsVisible(view, value), badge => badge.SetIsVisible(value), all: true),
            () => SkUiBadge.GetIsVisible(_inbox) && _coreInbox.IsVisible);
        ColorEditor(nameof(SkUiCoreBadge.Color), SkUiColors.BadgeBackground, value => Apply(view => SkUiBadge.SetColor(view, value), badge => badge.SetColor(value), all: true),
            () => SkUiBadge.GetColor(_inbox) ?? SkUiColors.BadgeBackground);
        Number(nameof(SkUiCoreBadge.FontSize), 6, 24, 11, value => Apply(view => SkUiBadge.SetFontSize(view, value), badge => badge.SetFontSize(value), all: true),
            () => Agreed(SkUiBadge.GetFontSize(_inbox) < 0 ? 11 : SkUiBadge.GetFontSize(_inbox), _coreInbox.FontSize < 0 ? 11 : _coreInbox.FontSize), whole: true);
        Number(nameof(SkUiCoreBadge.DotSize), 4, 20, 8, value => Apply(view => SkUiBadge.SetDotSize(view, value), badge => badge.SetDotSize(value), all: true),
            () => Agreed(SkUiBadge.GetDotSize(_inbox) < 0 ? 8 : SkUiBadge.GetDotSize(_inbox), _coreInbox.DotSize < 0 ? 8 : _coreInbox.DotSize), whole: true);
        Number(nameof(SkUiCoreBadge.BorderWidth), 0, 4, 0, value => Apply(view => SkUiBadge.SetBorderWidth(view, value), badge => badge.SetBorderWidth(value)),
            () => Agreed(Math.Max(0, SkUiBadge.GetBorderWidth(_inbox)), Math.Max(0, _coreInbox.BorderWidth)));
        Toggle(RightToLeft, false, value => stack.FlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            () => stack.FlowDirection == FlowDirection.RightToLeft);
        OnReset(() => SetCount(3));
    }

    private static double Agreed(double skUi, double core) => Math.Abs(skUi - core) < Tolerance ? skUi : double.NaN;

    private SkUiButton IconButton(string name, string icon)
    {
        var button = new SkUiButton
        {
            ImageSource = new SkUiVectorImageSource { Source = icon, Color = DemoColors.Ink, Size = 24 },
            BackgroundColor = DemoColors.Accent.WithAlpha(0.12f), CornerRadius = 12, Padding = new Thickness(12),
        };
        SemanticProperties.SetDescription(button, name);
        SkUiBadge.SetAnchor(button, SkUiBadgeAnchor.Image);
        button.Clicked += (_, _) => Feedback($"{name} tapped");
        Track(button);
        return button;
    }

    private SkUiCoreButton CoreIconButton(string name, string icon, SkUiCoreBadge badge)
    {
        var button = new SkUiCoreButton().SetImageSource(SkUiImageSource.FromVector(icon, DemoColors.Ink, 24))
            .SetFillColor(DemoColors.Accent.WithAlpha(0.12f)).SetCornerRadii(new CornerRadius(12)).SetBadge(badge);
        button.SetPadding(new Thickness(12));
        button.SetSemanticDescription(name);
        button.Clicked += (_, _) => Feedback($"{name} tapped");
        _coreBadges.Add(badge);
        return button;
    }

    private void Track(SkUiView view) => _badged.Add(view);

    private void SetCount(int count)
    {
        _count = Math.Max(0, count);
        SkUiBadge.SetCount(_inbox, _count); // "99+" past the maximum, nothing at 0
        _coreInbox.SetCount(_count);
    }

    private static SkUiVectorImageSource BadgeIcon() => new() { Source = DemoAssets.VectorCheck, Size = 12 };

    /// <summary>A price tag: a point on the left, square corners on the right.</summary>
    private static void DrawTag(SKCanvas canvas, SkUiBadgePaint paint)
    {
        var bounds = paint.Bounds;
        using var builder = new SKPathBuilder();
        builder.MoveTo(bounds.Left, bounds.MidY);
        builder.LineTo(bounds.Left + 6, bounds.Top);
        builder.LineTo(bounds.Right, bounds.Top);
        builder.LineTo(bounds.Right, bounds.Bottom);
        builder.LineTo(bounds.Left + 6, bounds.Bottom);
        builder.Close();
        using var path = builder.Detach();
        using var fill = new SKPaint { IsAntialias = true, Color = paint.Fill };
        canvas.DrawPath(path, fill);
    }

    /// <summary>Sets a badge value on the icon buttons of both layers, and with <paramref name="all"/> on the other rows' badges too.</summary>
    private void Apply(Action<SkUiView> view, Action<SkUiCoreBadge> core, bool all = false)
    {
        foreach (var badged in _badged)
            view(badged);
        if (all)
            foreach (var other in _others)
                view(other);
        foreach (var badge in _coreBadges)
            core(badge);
    }
}
