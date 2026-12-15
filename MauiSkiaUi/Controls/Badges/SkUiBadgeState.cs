using System.Globalization;
using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>A drawn node with a badge (<see cref="SkUiView"/>, <see cref="Core.SkUiCoreNode"/>).</summary>
internal interface ISkUiBadgeHost : ISkUiTransitionHost
{
    /// <summary>
    /// What the badge shows changed by itself (its icon was loaded, it finished disappearing): draw it again, and with
    /// <paramref name="semantics"/> read it again.
    /// </summary>
    void OnBadgeUpdated(bool semantics);
}

/// <summary>
/// A badge's values and what drawing it keeps (its text layout, last measure, icon and motion), for one view
/// (<see cref="SkUiBadge"/>'s attached properties), one node (<see cref="Core.SkUiCoreBadge"/>) or one tab header (no
/// <see cref="Host"/>: no icon or motion). Made the first time a badge is set: views without one pay nothing. Placement and
/// drawing read the look current while the host records (its look scope).
/// </summary>
internal sealed class SkUiBadgeState
{
    /// <summary>The default <c>MaxCount</c>: a larger count reads "99+".</summary>
    internal const int DefaultMaxCount = 99;

    /// <summary>The <c>Padding</c> sentinel: the look's <see cref="SkUiLook.BadgePadding"/>.</summary>
    internal static readonly Thickness LookPadding = new(-1);

    public string? Text;
    public int? Count;
    public int MaxCount = DefaultMaxCount;
    public double IconSize = -1;
    public Action<SKCanvas, SkUiBadgePaint>? Painter;
    public bool AnimatesChanges = true;
    public bool IsVisible = true;
    public Color? Color;
    public Color? TextColor;
    public Color? BorderColor;
    public double BorderWidth = -1;
    public string? FontFamily;
    public double FontSize = -1;
    public FontAttributes FontAttributes = FontAttributes.Bold;
    public bool FontAutoScalingEnabled = true;
    public Thickness Padding = LookPadding;
    public double DotSize = -1;
    public double MinHeight = -1;
    public double CornerRadius = -1;
    public SkUiBadgeAlignment Alignment = SkUiBadgeAlignment.TopEnd;
    public double Overhang = -1;
    public Point Offset;
    public SkUiBadgeAnchor Anchor = SkUiBadgeAnchor.Bounds;
    public string? SemanticDescription;

    private (int Count, int Max) _countKey;
    private string? _countText;
    private SkUiIconSlot? _iconSlot;

    // What showed at the last Refresh, and the motion that followed from it.
    private string? _shownText;
    private bool _wasShown;
    private SKRect _shownBounds;
    private IDisposable? _leaving;

    private SkUiTextLayout? _layout;
    private string? _layoutText;
    private string? _measuredText;
    private SkUiTextStyle _measuredStyle;
    private Size _textSize;

    /// <summary>
    /// The node that draws the badge, or <c>null</c> (a Core badge not set on a node, a tab header's). It loads the icon and runs
    /// the motion; a badge set on another node starts afresh there.
    /// </summary>
    public ISkUiBadgeHost? Host
    {
        get;
        set
        {
            if (ReferenceEquals(field, value))
                return;
            StopLeaving();
            Motion = null;
            _wasShown = false;
            _shownText = null;
            _iconSlot?.Dispose();
            _iconSlot = null;
            field = value;
            ShowIcon();
        }
    }

    /// <summary>The icon beside the text, or alone in the badge.</summary>
    public ImageSource? Icon
    {
        get;
        set
        {
            (Host as SkUiView)?.AdoptBadgeIcon(field, value);
            field = value;
            ShowIcon();
        }
    }

    private void ShowIcon()
    {
        if (Host is { } host && (Icon is not null || _iconSlot is not null))
            (_iconSlot ??= new SkUiIconSlot(host, OnIconChanged)).Show(Icon);
    }

    // Not read again for every frame of an animated icon: only when the badge comes or goes with it.
    private void OnIconChanged() => Host?.OnBadgeUpdated(semantics: Shows != _wasShown);

    /// <summary>The loaded icon, or <c>null</c>: one that is not loaded (yet) takes no room.</summary>
    private SkUiImageSlot? LoadedIcon => _iconSlot?.Slot is { Size: { Width: > 0, Height: > 0 } } slot ? slot : null;

    /// <summary>The load of the current <see cref="Icon"/> (completed when idle; tests).</summary>
    internal Task IconLoad => _iconSlot?.Slot?.LoadingTask ?? Task.CompletedTask;

    /// <summary>
    /// The text the badge shows: <see cref="Text"/>, else a positive <see cref="Count"/> ("99+" past <see cref="MaxCount"/>);
    /// <c>null</c> for none.
    /// </summary>
    public string? DisplayText
    {
        get
        {
            if (Text is not null || Count is not > 0)
                return Text;
            var key = (Count.Value, MaxCount);
            if (_countText is null || _countKey != key)
            {
                _countKey = key;
                _countText = Count > MaxCount
                    ? string.Create(CultureInfo.InvariantCulture, $"{MaxCount}+")
                    : Count.Value.ToString(CultureInfo.InvariantCulture);
            }
            return _countText;
        }
    }

    /// <summary>Whether the badge is drawn: it is visible and has a text (an empty one is a dot), a count or a loaded icon.</summary>
    public bool Shows => IsVisible && (DisplayText is not null || LoadedIcon is not null);

    /// <summary>The scale the badge is drawn with while it appears, disappears or its text changes.</summary>
    public SkUiRenderAdornmentMotion? Motion { get; private set; }

    /// <summary>
    /// Where the badge still draws while it disappears: its last picture, which is not recorded again; empty when it shows or
    /// is gone.
    /// </summary>
    public SKRect LeavingBounds => _leaving is null ? SKRect.Empty : _shownBounds;

    /// <summary>
    /// After a change: starts the motion that goes with it (it appeared, went, or shows another text) and returns what the host
    /// must mark. Without a drawn host, with motion reduced or <see cref="AnimatesChanges"/> off, changes show at once.
    /// </summary>
    public SkUiRenderDirty Refresh()
    {
        var shows = Shows;
        var text = shows ? DisplayText : null;
        var (wasShown, oldText) = (_wasShown, _shownText);
        (_wasShown, _shownText) = (shows, text);
        if (!shows)
        {
            if (wasShown && TryLeave())
                return SkUiRenderDirty.Props; // the recorded picture shrinks: nothing to record
            return _leaving is null ? SkUiRenderDirty.Adornment : SkUiRenderDirty.None;
        }
        if (!wasShown)
        {
            var from = _leaving is null || Motion is null ? 0 : Motion.ScaleAt(SkUiRenderClock.Now);
            StopLeaving();
            Motion = Transition(SkUiTransitionKind.BadgeAppear) is { IsNone: false } transition
                ? SkUiRenderAdornmentMotion.Scale(from, 1, transition)
                : null;
        }
        else if (!string.Equals(text, oldText, StringComparison.Ordinal) && !IsAppearing)
        {
            Motion = Transition(SkUiTransitionKind.BadgeChange) is { IsNone: false } transition
                ? SkUiRenderAdornmentMotion.Bump((float)Host!.TransitionLook.BadgeChangeScale, transition, Motion)
                : null;
        }
        return SkUiRenderDirty.Adornment;
    }

    private bool IsAppearing => Motion is { IsBump: false } motion && motion.IsRunning(SkUiRenderClock.Now);

    /// <summary>The look's transition of <paramref name="kind"/>; none before the host was drawn (a badge set with its page shows at once).</summary>
    private SkUiTransition Transition(SkUiTransitionKind kind) =>
        AnimatesChanges && Host is { TransitionClock: not null } host ? host.TransitionLook.GetTransition(kind) : SkUiTransition.None;

    /// <summary>
    /// Starts shrinking the picture that shows. A UI-clock animation of the same length takes the badge away at its end, when
    /// its clock stops (the page closed) or when the host leaves it.
    /// </summary>
    private bool TryLeave()
    {
        if (_shownBounds.IsEmpty || Transition(SkUiTransitionKind.BadgeDisappear) is not { IsNone: false } transition
            || Host is not { TransitionClock: { } clock } host)
            return false;
        Motion = SkUiRenderAdornmentMotion.Scale(Motion?.ScaleAt(SkUiRenderClock.Now) ?? 1, 0, transition);
        _leaving = clock.Start(progress =>
        {
            if (progress >= 1 || !ReferenceEquals(host.TransitionClock, clock))
                EndLeaving();
        }, transition.Duration, easing: null, repeat: false, stopped: EndLeaving);
        return true;
    }

    private void EndLeaving()
    {
        if (StopLeaving())
            Host?.OnBadgeUpdated(semantics: false); // read as gone since it was hidden
    }

    /// <summary>The badge no longer disappears (gone, or shown again); <c>false</c> when it did not, so the clock's own stop does nothing.</summary>
    private bool StopLeaving()
    {
        if (_leaving is not { } leaving)
            return false;
        _leaving = null;
        Motion = null;
        leaving.Dispose();
        return true;
    }

    /// <summary>
    /// What screen readers hear after the host's name: <see cref="SemanticDescription"/>, else the text or count as it shows;
    /// <c>null</c> while the badge does not show, and for a dot or an icon without a description.
    /// </summary>
    public string? SemanticText => !Shows ? null
        : !string.IsNullOrWhiteSpace(SemanticDescription) ? SemanticDescription
        : string.IsNullOrWhiteSpace(DisplayText) ? null : DisplayText;

    /// <summary>Whether <paramref name="padding"/> is a valid <c>Padding</c>: non-negative and finite, or <see cref="LookPadding"/>.</summary>
    public static bool IsPadding(Thickness padding) => padding == LookPadding || SkUiValidate.IsThickness(padding);

    /// <summary>Where the badge is drawn for a host whose anchor is <paramref name="anchor"/> (local DIPs); empty while it does not show.</summary>
    public SKRect GetBounds(SKRect anchor, bool rightToLeft)
    {
        if (!Shows)
            return SKRect.Empty;
        var look = SkUiLook.Current;
        var size = Measure(look);
        var overhang = Overhang < 0 ? look.BadgeOverhang : Overhang;
        var offset = new Point(rightToLeft ? -Offset.X : Offset.X, Offset.Y);
        return _shownBounds = look.GetBadgeBounds(new SkUiBadgeLayout(anchor, size, Alignment, overhang, offset, rightToLeft));
    }

    /// <summary>
    /// Draws the badge in <paramref name="bounds"/> (from <see cref="GetBounds"/>): the shape (<see cref="Painter"/>'s or the
    /// look's), then the icon and the text, centered in it.
    /// </summary>
    public void Draw(SKCanvas canvas, SKRect bounds, bool enabled, bool rightToLeft)
    {
        if (!Shows || bounds.IsEmpty)
            return;
        var look = SkUiLook.Current;
        var height = bounds.Height;
        var radius = CornerRadius < 0 ? height / 2 : (float)Math.Min(CornerRadius, Math.Min(bounds.Width, height) / 2);
        var borderWidth = (float)(BorderWidth < 0 ? look.BadgeBorderWidth : BorderWidth);
        var border = BorderColor ?? (borderWidth > 0 ? SkUiColors.DefaultBackground : Colors.Transparent);
        var text = DisplayText;
        var size = IconLength(look);
        var icon = size > 0 ? LoadedIcon : null;
        var isDot = string.IsNullOrEmpty(text) && icon is null;
        var shape = new SkUiBadgePaint(bounds, radius, ToSk(Color ?? SkUiColors.BadgeBackground), ToSk(border), Math.Max(0, borderWidth), isDot, enabled);
        if (Painter is { } painter)
            painter(canvas, shape);
        else
            look.DrawBadge(canvas, shape);
        if (isDot)
            return;
        var foreground = TextColor ?? SkUiColors.BadgeForeground;
        var content = bounds;
        if (icon is not null)
        {
            var left = bounds.MidX - size / 2;
            if (!string.IsNullOrEmpty(text))
            {
                // The icon before the text, as one group in the middle.
                var taken = size + (float)look.BadgeIconSpacing;
                var group = taken + (float)Math.Ceiling(TextSize(text, Style(look)).Width);
                var start = bounds.MidX - group / 2;
                left = rightToLeft ? start + group - size : start;
                content = rightToLeft
                    ? new SKRect(start, bounds.Top, start + group - taken, bounds.Bottom)
                    : new SKRect(start + taken, bounds.Top, start + group, bounds.Bottom);
            }
            var area = SKRect.Create(left, bounds.MidY - size / 2, size, size);
            var tint = SkUiImageButtonDrawing.BeginImageColor(canvas, foreground, area);
            icon.Paint(canvas, area, Aspect.AspectFit);
            SkUiImageButtonDrawing.EndImageColor(canvas, tint);
        }
        if (string.IsNullOrEmpty(text))
            return;
        var layout = Layout(text);
        var paint = SkUiTextResources.TextPaint;
        paint.Color = ToSk(foreground);
        var save = canvas.Save();
        canvas.Translate(content.Left, content.Top);
        layout.Draw(canvas, text, Style(look), default, content.Width, height, TextAlignment.Center, TextAlignment.Center, paint);
        canvas.RestoreToCount(save);
    }

    /// <summary>
    /// The badge's size in <paramref name="look"/>: a dot's diameter; a circle around an icon alone; else the pill around the
    /// icon and the text (at least <c>MinHeight</c> tall and as wide as it is tall).
    /// </summary>
    public SKSize Measure(SkUiLook look)
    {
        var text = DisplayText;
        var icon = IconLength(look);
        if (string.IsNullOrEmpty(text) && icon <= 0)
        {
            var dot = (float)(DotSize < 0 ? look.BadgeDotSize : DotSize);
            return new SKSize(dot, dot);
        }
        var padding = Padding == LookPadding ? look.BadgePadding : Padding;
        var minHeight = MinHeight < 0 ? look.BadgeMinHeight : MinHeight;
        if (string.IsNullOrEmpty(text))
        {
            // Around an icon the padding's smaller side is enough: a circle, not a pill.
            var side = (float)Math.Max(minHeight, icon + Math.Min(padding.VerticalThickness, padding.HorizontalThickness));
            return new SKSize(side, side);
        }
        var textSize = TextSize(text, Style(look));
        var width = Math.Ceiling(textSize.Width) + padding.HorizontalThickness + (icon > 0 ? icon + look.BadgeIconSpacing : 0);
        var height = (float)Math.Max(minHeight, Math.Max(Math.Ceiling(textSize.Height), icon) + padding.VerticalThickness);
        return new SKSize((float)Math.Max(height, width), height);
    }

    /// <summary>The icon's side, growing with the text; 0 without a loaded icon.</summary>
    private float IconLength(SkUiLook look) => LoadedIcon is null ? 0 : (float)SkUiFontScaling.ScaleFontSize(IconSize < 0 ? look.BadgeIconSize : IconSize, FontAutoScalingEnabled);

    private Size TextSize(string text, in SkUiTextStyle style)
    {
        if (!string.Equals(_measuredText, text, StringComparison.Ordinal) || _measuredStyle != style)
        {
            _textSize = Layout(text).Measure(text, style, default, double.PositiveInfinity);
            _measuredText = text;
            _measuredStyle = style;
        }
        return _textSize;
    }

    /// <summary>The text layout, for <paramref name="text"/>: it keeps its lines by style and width, not by text, so a new text is broken again.</summary>
    private SkUiTextLayout Layout(string text)
    {
        var layout = _layout ??= new SkUiTextLayout();
        if (!string.Equals(_layoutText, text, StringComparison.Ordinal))
        {
            layout.Invalidate();
            _layoutText = text;
        }
        return layout;
    }

    private SkUiTextStyle Style(SkUiLook look)
    {
        var size = FontSize < 0 ? look.BadgeFontSize : FontSize;
        return new SkUiTextStyle(SkUiTypefaces.Resolve(FontFamily, FontAttributes), SkUiFontScaling.ScaleFontSize(size, FontAutoScalingEnabled),
            LineBreakMode.NoWrap, null, 1, -1, 0, SkUiTextDirection.Auto, SkUiTextRendering.Default, FontAttributes);
    }

    /// <summary>The look, the fonts or the system text size changed: measure again.</summary>
    public void Invalidate()
    {
        _measuredText = _layoutText = null;
        _layout?.Invalidate();
    }

    /// <summary>The host's pictures are gone: disposes the text layout's native objects (made again when it draws).</summary>
    public void Release()
    {
        StopLeaving();
        Motion = null;
        _measuredText = _layoutText = null;
        _layout?.Release();
    }

    /// <summary>
    /// Where an image of <paramref name="image"/> size is drawn in <paramref name="area"/> with <paramref name="aspect"/>, cut to
    /// the area (a badge's <see cref="SkUiBadgeAnchor.Image"/>); <c>null</c> without an image.
    /// </summary>
    internal static Rect? FitImage(Rect area, Size image, Aspect aspect)
    {
        if (image.Width <= 0 || image.Height <= 0 || area.Width <= 0 || area.Height <= 0)
            return null;
        var drawn = SkUiChrome.ComputeImageDestination((float)area.Width, (float)area.Height, (float)image.Width, (float)image.Height, aspect);
        var fitted = new Rect(area.X + drawn.Left, area.Y + drawn.Top, drawn.Width, drawn.Height).Intersect(area);
        return fitted.Width > 0 && fitted.Height > 0 ? fitted : null;
    }

    [ThreadStatic] private static List<SKRect>? _lines;

    /// <summary>
    /// The rectangle around the lines <paramref name="addLines"/> adds (a label's drawn text: a badge's
    /// <see cref="SkUiBadgeAnchor.Text"/>), or <c>null</c> without any.
    /// </summary>
    internal static Rect? TextBounds<T>(T owner, Action<T, List<SKRect>> addLines)
    {
        var lines = _lines ??= [];
        lines.Clear();
        addLines(owner, lines);
        if (lines.Count == 0)
            return null;
        var union = lines[0];
        for (var index = 1; index < lines.Count; index++)
            union.Union(lines[index]);
        lines.Clear();
        return new Rect(union.Left, union.Top, union.Width, union.Height);
    }

    private static SKColor ToSk(Color color) => SkUiToggleDrawing.ToSkColor(color);
}
