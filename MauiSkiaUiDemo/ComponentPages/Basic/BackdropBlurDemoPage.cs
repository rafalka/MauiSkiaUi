using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// Backdrop blur (<see cref="SkUiView.BackdropBlurRadius"/>, <see cref="SkUiView.BackdropTint"/>; Core:
/// <see cref="SkUiCoreNode.BackdropBlurRadius"/>): colored cards scroll under a frosted bar at the top, a rounded floating panel and
/// a Core node in a Core host. The editors change all three. Turning <c>HwAccelerated</c> off (a software surface) or reducing
/// transparency shows the fallback, a nearly opaque fill instead of the blur.
/// </summary>
public sealed class BackdropBlurDemoPage : ComponentDemoPage
{
    private const string ReduceTransparency = "Reduce transparency";
    private const string PanelOpacity = "Panel opacity";
    private const string TintNone = "None";
    private const string TintLight = "Light";
    private const string TintDark = "Dark";
    private const string TintAccent = "Accent";
    private const double DefaultRadius = 20;

    private static readonly string[] Tints = [TintNone, TintLight, TintDark, TintAccent];
    private static readonly Color[] CardColors =
        [DemoColors.Accent, DemoColors.SampleA, DemoColors.SampleB, Color.FromArgb("#B45309"), Color.FromArgb("#6366F1"), Color.FromArgb("#DB2777")];

    private readonly SkUiBorder _bar;
    private readonly SkUiBorder _panel;
    private readonly SkUiCoreBox _coreBar;
    private string _tint = TintLight;

    public BackdropBlurDemoPage() : base("Backdrop blur", new SkUiGrid(), native: null, widthRange: (260, 480, 340), heightRange: (300, 900, 560),
        height: PreviewHeight.Fill)
    {
        var grid = (SkUiGrid)SkiaControl;
        grid.Children.Add(new SkUiScrollView { Content = Cards() });

        _bar = new SkUiBorder
        {
            HeightRequest = 64, VerticalOptions = LayoutOptions.Start, StrokeThickness = 0, Padding = new Thickness(16, 0),
            Content = new SkUiLabel { Text = "Frosted bar", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = DemoColors.Ink, VerticalOptions = LayoutOptions.Center },
        };
        grid.Children.Add(_bar);

        _panel = new SkUiBorder
        {
            WidthRequest = 220, HeightRequest = 110, CornerRadius = 22, StrokeThickness = 1, Stroke = Colors.White.WithAlpha(0.5f),
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 0, 96), Padding = new Thickness(16),
            Content = new SkUiLabel
            {
                Text = "A rounded panel: the blur keeps to its corners", FontSize = 14, TextColor = DemoColors.Ink,
                HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center,
            },
        };
        _panel.Tapped += (_, _) => Feedback("Panel tapped");
        grid.Children.Add(_panel);

        // A Core node blurring Core content in the same host.
        var coreTiles = new SkUiCoreHorizontalStackLayout().SetSpacing(6);
        for (var index = 0; index < 6; index++) // 6 × 28 + 5 × 6 DIPs: fits the narrowest preview (260, less the host's margins)
            coreTiles.Add(new SkUiCoreBox().SetColor(CardColors[index % CardColors.Length]).SetCornerRadius(new CornerRadius(8)).SetWidth(28).SetHeight(48));
        _coreBar = new SkUiCoreBox().SetCornerRadius(new CornerRadius(12));
        _coreBar.SetHeight(28).SetVerticalAlignment(LayoutAlignment.Center);
        grid.Children.Add(new SkUiCoreHost
        {
            HeightRequest = 48, VerticalOptions = LayoutOptions.End, Margin = new Thickness(16, 0, 16, 24),
        }.SetContent(new SkUiCoreGrid().Add(coreTiles).Add(_coreBar)));

        DocumentTypes(typeof(SkUiTransparency), typeof(SkUiCoreNode));
        Number(nameof(SkUiView.BackdropBlurRadius), 0, 40, DefaultRadius, value => Apply(view => view.BackdropBlurRadius = value, node => node.SetBackdropBlurRadius(value)),
            () => _bar.BackdropBlurRadius, whole: true);
        Choice(nameof(SkUiView.BackdropTint), Tints, TintLight, SetTint, () => _tint);
        Number(PanelOpacity, 0.2, 1, 1, value => _panel.Opacity = value, () => _panel.Opacity);
        Toggle(ReduceTransparency, false, SetReduceTransparency, () => SkUiTransparency.ReduceTransparency == true);
        Apply(view => view.BackdropBlurRadius = DefaultRadius, node => node.SetBackdropBlurRadius(DefaultRadius));
        SetTint(TintLight);
        OnReset(() => SetReduceTransparency(false));
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        // App-wide: leave the rest of the demo following the system again.
        if (SkUiTransparency.ReduceTransparency is not null)
            SetReduceTransparency(false);
        base.OnDisappearing();
    }

    private static SkUiVerticalStackLayout Cards()
    {
        var list = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(16, 76, 16, 180) };
        for (var index = 0; index < 30; index++)
        {
            var color = CardColors[index % CardColors.Length];
            list.Children.Add(new SkUiBorder
            {
                HeightRequest = 84, CornerRadius = 14, StrokeThickness = 0, Padding = new Thickness(14, 0),
                Background = new LinearGradientBrush([new GradientStop(color, 0), new GradientStop(color.WithLuminosity(0.75f), 1)], new Point(0, 0), new Point(1, 1)),
                Content = new SkUiVerticalStackLayout
                {
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new SkUiLabel { Text = $"Card {index + 1}", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                        new SkUiLabel { Text = "Scroll it under the bar and the panel", FontSize = 13, TextColor = Colors.White.WithAlpha(0.85f) },
                    }
                }
            });
        }
        return list;
    }

    private static Color? TintColor(string tint) => tint switch
    {
        TintLight => Colors.White.WithAlpha(0.55f),
        TintDark => Colors.Black.WithAlpha(0.35f),
        TintAccent => DemoColors.Accent.WithAlpha(0.3f),
        _ => null
    };

    private void SetTint(string tint)
    {
        _tint = tint;
        var color = TintColor(tint);
        Apply(view => view.BackdropTint = color, node => node.SetBackdropTint(color));
    }

    private void SetReduceTransparency(bool reduce)
    {
        SkUiTransparency.ReduceTransparency = reduce ? true : null;
        // Read when the views' props are next committed: nudge the radius so they commit now.
        var radius = _bar.BackdropBlurRadius;
        Apply(view => view.BackdropBlurRadius = 0, node => node.SetBackdropBlurRadius(0));
        Apply(view => view.BackdropBlurRadius = radius, node => node.SetBackdropBlurRadius(radius));
    }

    private void Apply(Action<SkUiView> view, Action<SkUiCoreNode> node)
    {
        view(_bar);
        view(_panel);
        node(_coreBar);
    }
}
