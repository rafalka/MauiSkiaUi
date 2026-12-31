using MauiSkiaUi.Rendering;
using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// The parts a picker's popup content shares around its list or wheels: the title of window popups, and the footer of buttons:
/// Clear, and OK / Cancel for popups whose choice waits to be accepted (<see cref="SkUiPickerUpdateMode.WhenFinished"/>); or, in a
/// bottom pane, a toolbar on top with the title, a close button (×) and those buttons.
/// </summary>
internal static class SkUiPopupParts
{
    /// <summary>The space between the footer's buttons.</summary>
    private const double ButtonSpacing = 8;

    /// <summary>The least height of a bottom pane's toolbar (iOS's).</summary>
    private const double ToolbarHeight = 44;

    /// <summary>The thickness of the line under a bottom pane's toolbar.</summary>
    private const double ToolbarDividerThickness = 0.5;

    [ThreadStatic] private static SkUiThemeColorScheme? _openersPair;

    /// <summary>
    /// The opener's tree's color scheme, in its scope (<see cref="EnterOpener"/>): the pair of a tree that follows the theme, so that
    /// the popup follows it too; <c>null</c> when it draws with the app's.
    /// </summary>
    public static SkUiColorScheme? OpenersScheme => _openersPair ?? SkUiColorScheme.Scoped;

    /// <summary>The <see cref="SkUiLookScope"/> of <paramref name="opener"/> to build its popup and the popup's request in.</summary>
    public static OpenerScope EnterOpener(ISkUiRenderable opener) => new(opener);

    /// <summary>The scope of <see cref="EnterOpener"/>; disposing it restores the one before.</summary>
    internal readonly struct OpenerScope : IDisposable
    {
        private readonly SkUiLookScope _scope;
        private readonly SkUiThemeColorScheme? _previous;

        public OpenerScope(ISkUiRenderable opener)
        {
            _scope = SkUiLookScope.Enter(opener);
            _previous = _openersPair;
            _openersPair = SkUiColorScheme.TreesFollowTheme ? PairOf(opener) : null;
        }

        public void Dispose()
        {
            _openersPair = _previous;
            _scope.Dispose();
        }

        /// <summary>The pair <paramref name="opener"/>'s tree follows the theme with, or <c>null</c> when its scheme is a fixed one or the app's.</summary>
        private static SkUiThemeColorScheme? PairOf(ISkUiRenderable opener)
        {
            for (var node = opener; node is not null; node = SkUiTreeLookCache.ParentOf(node))
                if (node.SchemeOverride is { } scheme)
                    return scheme is not SkUiThemeColorScheme pair ? null
                        : ReferenceEquals(node.TreeLook, opener.TreeLook) ? pair
                        : pair.Of(node.TreeLook ?? SkUiLook.App); // the popup takes the opener's look, the pair stays its tree's
            return null;
        }
    }

    /// <summary>
    /// Gives <paramref name="surface"/> the look and color scheme of the tree it is opened from, as its own: a popup is a surface of
    /// its own (or sits on its surface's overlay layer), so it has no drawn parent to take them from. Called first while it is built, in the
    /// opener's scope (<see cref="EnterOpener"/>); without a tree look or scheme nothing is set, and the popup uses the app's. It keeps
    /// them while it shows, whatever the opener's tree sets meanwhile (a pair goes on following the theme).
    /// </summary>
    public static void TakeOpenersLook(SkUiView surface)
    {
        if (SkUiLook.Scoped is { } look)
            surface.Look = look;
        if (OpenersScheme is { } scheme)
            surface.ColorScheme = scheme;
    }

    /// <summary>The title above the content (a heading for screen readers), in the picker's font, bold.</summary>
    public static SkUiLabel Title(string title, in SkUiPickerRowStyle style)
    {
        var padding = SkUiLook.Current.PopupItemPadding;
        var label = new SkUiLabel
        {
            Text = title,
            FontAttributes = FontAttributes.Bold,
            FontFamily = style.FontFamily,
            FontSize = style.FontSize,
            FontAutoScalingEnabled = style.FontAutoScalingEnabled,
            TextColor = style.TextColor!, // none: the scheme's foreground as it draws
            Padding = new Thickness(padding.Left, 16, padding.Right, 8),
            LineBreakMode = LineBreakMode.TailTruncation,
            MaxLines = 2
        };
        SemanticProperties.SetHeadingLevel(label, SemanticHeadingLevel.Level1);
        return label;
    }

    /// <summary>
    /// The footer: a Clear button at the start side (<see cref="SkUiPickerPopupChrome.ShowsClear"/>, which calls
    /// <paramref name="clear"/>), and Cancel and OK at the end side (<see cref="SkUiPickerPopupChrome.RequiresAccept"/>; ordered by the
    /// look's <see cref="SkUiLook.PopupAcceptButtonFirst"/>, mirrored right to left), in the picker's font, styled by the look's
    /// <see cref="SkUiLook.StylePopupButton"/>; they cancel or accept the request <paramref name="request"/> returns (the content's, once it
    /// has one). <paramref name="restyle"/> takes their colors again (<see cref="Restyle"/>). With <see cref="SkUiPickerPopupChrome.ShowsOkAlone"/>,
    /// OK without Cancel; it runs <paramref name="accept"/> when the content gives one.
    /// </summary>
    public static SkUiGrid Buttons(in SkUiPickerPopupChrome chrome, in SkUiPickerRowStyle style, Func<SkUiPopupRequest?> request, Action clear, out Action? restyle,
        Action? accept = null)
    {
        restyle = null;
        var padding = SkUiLook.Current.PopupItemPadding;
        var footer = new SkUiGrid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            Padding = new Thickness(padding.Left, 8, padding.Right, 12)
        };
        if (chrome.ShowsClear)
        {
            var clearButton = Button(chrome.ClearText ?? SkUiStrings.Current.ClearText, style, SkUiPopupButton.Clear, ref restyle);
            clearButton.Clicked += (_, _) => clear();
            footer.Children.Add(clearButton);
        }
        if (chrome.ShowsOkAlone)
        {
            var ok = Button(chrome.AcceptText, style, SkUiPopupButton.Accept, ref restyle);
            ok.Clicked += (_, _) =>
            {
                if (accept is not null)
                    accept();
                else
                    request()?.Accept();
            };
            footer.Children.Add(ok);
            Grid.SetColumn(ok, 2);
        }
        if (chrome.RequiresAccept)
        {
            var cancel = Button(chrome.CancelText, style, SkUiPopupButton.Cancel, ref restyle);
            var okButton = Button(chrome.AcceptText, style, SkUiPopupButton.Accept, ref restyle);
            cancel.Clicked += (_, _) => request()?.Cancel();
            okButton.Clicked += (_, _) => request()?.Accept();
            var end = new SkUiHorizontalStackLayout { Spacing = ButtonSpacing };
            // The look orders them (Windows: OK first).
            if (SkUiLook.Current.PopupAcceptButtonFirst)
            {
                end.Children.Add(okButton);
                end.Children.Add(cancel);
            }
            else
            {
                end.Children.Add(cancel);
                end.Children.Add(okButton);
            }
            footer.Children.Add(end);
            Grid.SetColumn(end, 2);
        }
        return footer;
    }

    /// <summary>
    /// The buttons of a popup's content: the toolbar of a bottom pane (<see cref="SkUiPickerPopupChrome.IsToolbar"/>, with
    /// <paramref name="title"/>), the footer when it has buttons, else <c>null</c>. The content calls <paramref name="restyle"/>
    /// through <see cref="Restyle"/> when its look or color scheme changes.
    /// </summary>
    public static SkUiView? Buttons(in SkUiPickerPopupChrome chrome, in SkUiPickerRowStyle style, string? title, Func<SkUiPopupRequest?> request, Action clear,
        out Action? restyle, Action? accept = null)
    {
        if (chrome.IsToolbar)
            return Toolbar(chrome, style, title, request, clear, out restyle);
        if (chrome.HasButtons)
            return Buttons(chrome, style, request, clear, out restyle, accept);
        restyle = null;
        return null;
    }

    /// <summary>The look or color scheme of <paramref name="surface"/> changed: its buttons take their colors again, in its scope.</summary>
    public static void Restyle(SkUiView surface, Action? restyle)
    {
        if (restyle is null)
            return;
        using var scope = SkUiLookScope.Enter(surface);
        restyle();
    }

    /// <summary>
    /// A bottom pane's toolbar: Cancel (<see cref="SkUiPickerPopupChrome.RequiresAccept"/>) and Clear
    /// (<see cref="SkUiPickerPopupChrome.ShowsClear"/>) at the start side, the title centered in the pane whatever the sides hold
    /// (moved aside only when it would overlap them), a close button (×, read as the accept text; it accepts what the popup shows)
    /// at the end side, over a hairline; mirrored right to left.
    /// </summary>
    public static SkUiGrid Toolbar(in SkUiPickerPopupChrome chrome, in SkUiPickerRowStyle style, string? title, Func<SkUiPopupRequest?> request, Action clear,
        out Action? restyle)
    {
        restyle = null;
        var padding = SkUiLook.Current.PopupItemPadding;
        var bar = new SkUiGrid
        {
            Padding = new Thickness(padding.Left / 2, 0, padding.Right / 2, 0),
            MinimumHeightRequest = ToolbarHeight
        };
        var row = new SkUiHorizontalAlignStackLayout { Spacing = ButtonSpacing };
        if (chrome.RequiresAccept)
        {
            var cancel = Button(chrome.CancelText, style, SkUiPopupButton.Cancel, ref restyle);
            cancel.HorizontalOptions = LayoutOptions.Start;
            cancel.VerticalOptions = LayoutOptions.Center;
            cancel.Clicked += (_, _) => request()?.Cancel();
            row.Children.Add(cancel);
        }
        if (chrome.ShowsClear)
        {
            var clearButton = Button(chrome.ClearText ?? SkUiStrings.Current.ClearText, style, SkUiPopupButton.Clear, ref restyle);
            clearButton.HorizontalOptions = LayoutOptions.Start;
            clearButton.VerticalOptions = LayoutOptions.Center;
            clearButton.Clicked += (_, _) => clear();
            row.Children.Add(clearButton);
        }
        if (title is not null)
        {
            var label = Title(title, style);
            label.Padding = new Thickness(0);
            label.MaxLines = 1;
            label.HorizontalOptions = LayoutOptions.Center;
            label.VerticalOptions = LayoutOptions.Center;
            row.Children.Add(label);
        }
        var close = new SkUiPopupCloseButton(() => request()?.Accept()) { HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetDescription(close, chrome.AcceptText);
        row.Children.Add(close);
        bar.Children.Add(row);
        var divider = new SkUiBox
        {
            Color = DividerColor,
            HeightRequest = ToolbarDividerThickness,
            VerticalOptions = LayoutOptions.End,
            Margin = new Thickness(-padding.Left / 2, 0, -padding.Right / 2, 0),
            InputTransparent = true
        };
        AutomationProperties.SetIsInAccessibleTree(divider, false);
        bar.Children.Add(divider);
        restyle += () => divider.Color = DividerColor;
        return bar;
    }

    /// <summary>The line under a bottom pane's toolbar.</summary>
    private static Color DividerColor => SkUiColors.Muted.WithAlpha(0.3f);

    /// <summary>A footer button with its text in the picker's font, styled by the look (again in <paramref name="restyle"/>).</summary>
    private static SkUiButton Button(string text, in SkUiPickerRowStyle style, SkUiPopupButton kind, ref Action? restyle)
    {
        var button = new SkUiButton { Text = text, FontFamily = style.FontFamily, FontAutoScalingEnabled = style.FontAutoScalingEnabled };
        SkUiLook.Current.StylePopupButton(button, kind);
        restyle += () => SkUiLook.Current.StylePopupButton(button, kind);
        return button;
    }

    /// <summary>
    /// The content's root: <paramref name="body"/> alone, or in a column under the title and the app's header, over the app's footer
    /// and the buttons (each when there is one; <paramref name="buttonsOnTop"/>: a toolbar above all); the body takes the room left.
    /// </summary>
    public static ISkUiView Compose(SkUiView? title, SkUiView? header, SkUiView body, SkUiView? footer, SkUiView? buttons, bool buttonsOnTop = false)
    {
        if (title is null && header is null && footer is null && buttons is null)
            return body;
        var grid = new SkUiGrid();
        Column(grid, body, buttonsOnTop ? [buttons, title, header, body, footer] : [title, header, body, footer, buttons]);
        return grid;
    }

    /// <summary>
    /// Lays <paramref name="parts"/> (each when there is one) out in <paramref name="grid"/> as a column in their order, the
    /// <paramref name="body"/> taking the room left. Again for the same grid, its parts move to their new rows.
    /// </summary>
    public static void Column(SkUiGrid grid, SkUiView body, params SkUiView?[] parts)
    {
        grid.RowDefinitions.Clear();
        var row = 0;
        foreach (var part in parts)
        {
            if (part is null)
                continue;
            grid.RowDefinitions.Add(new RowDefinition(part == body ? GridLength.Star : GridLength.Auto));
            if (!grid.Children.Contains(part))
                grid.Children.Add(part);
            Grid.SetRow(part, row++);
        }
    }

    /// <summary>Sizes a popup's content to <paramref name="bounds"/>, clipped to the popup's corners whatever the presenter draws.</summary>
    public static void Fit(View surface, Rect bounds, CornerRadius cornerRadius)
    {
        surface.WidthRequest = bounds.Width;
        surface.HeightRequest = bounds.Height;
        surface.Clip = SkUiCornerRadii.HasAny(cornerRadius)
            ? new RoundRectangleGeometry(cornerRadius, new Rect(0, 0, bounds.Width, bounds.Height))
            : null;
    }

    /// <summary>The height <paramref name="parts"/> add at <paramref name="width"/>.</summary>
    public static double ExtraHeight(double width, params SkUiView?[] parts) =>
        parts.Sum(part => part?.Measure(width, double.PositiveInfinity).Height ?? 0);
}

/// <summary>
/// The close button (×) of a bottom pane's toolbar: a touch target as tall as the toolbar, drawn by the look
/// (<see cref="SkUiLook.DrawPopupCloseButton"/>), a button for screen readers (named by the toolbar); a tap runs <paramref name="close"/>.
/// </summary>
internal sealed class SkUiPopupCloseButton(Action close) : SkUiView
{
    /// <summary>The touch target's side (iOS's least).</summary>
    internal const double TargetSize = 44;

    /// <summary>The circle's opacity over the muted color.</summary>
    private const float CircleAlpha = 0.16f;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(TargetSize, TargetSize);

    /// <inheritdoc />
    protected override bool HandlesTap => true;

    /// <inheritdoc />
    protected override void OnTapped(SkUiTappedEventArgs args)
    {
        RaiseTapped(args);
        close();
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Button;
    }

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas) =>
        SkUiLook.Current.DrawPopupCloseButton(canvas, new SkUiClearButtonPaint(new SKRect(0, 0, (float)Width, (float)Height),
            ToSkColor(SkUiColors.DefaultForeground), ToSkColor(SkUiColors.Muted.WithAlpha(CircleAlpha)), IsPressed, IsEnabled));
}
