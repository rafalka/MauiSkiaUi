using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// The same controls under each platform look at once (<see cref="SkUiView.Look"/> on one border per look), next to MAUI's
/// native controls on the platform the demo runs on. Each section draws with its look's light scheme
/// (<see cref="SkUiView.ColorScheme"/>) and paints its own background from it. The page is one drawn surface; the native
/// sections are hosted in it
/// (<see cref="SkUiMauiContentView"/>).
/// </summary>
public sealed class LooksSideBySidePage : ContentPage
{
    private const string NativeTitle = "Native MAUI controls (app styles)";
    private const string UnstyledNativeTitle = "Native MAUI controls (platform defaults)";

    public LooksSideBySidePage()
    {
        Title = "Looks side by side";
        var stack = new SkUiVerticalStackLayout { Padding = 16, Spacing = 16 };
        stack.Children.Add(new SkUiMauiContentView { Content = UnstyledNativeSection() });
        stack.Children.Add(new SkUiMauiContentView { Content = NativeSection(NativeTitle) });
        // Hosted by itself, without a size request: its size is the platform style's (on Windows 32 x 32).
        stack.Children.Add(new SkUiMauiContentView { Content = new ActivityIndicator { IsRunning = true }, HorizontalOptions = LayoutOptions.Start });
        foreach (var (name, look) in new (string, DefaultSkUiLook)[]
                 {
                     ("Default look", DefaultSkUiLook.Instance), ("Android (Material 2)", AndroidSkUiLook.Instance),
                     ("Android (Material 3)", AndroidMaterial3SkUiLook.Instance),
                     ("iOS", IosSkUiLook.Instance), ("macOS", MacSkUiLook.Instance), ("Windows (Fluent)", WindowsSkUiLook.Instance)
                 })
        {
            stack.Children.Add(new SkUiBorder
            {
                Look = look,
                ColorScheme = look.GetColorScheme(false),
                Padding = 12,
                StrokeThickness = 1,
                CornerRadius = 8,
                BackgroundColor = look.GetColorScheme(false).DefaultBackground,
                Content = Section(name)
            });
        }
        Content = new SkUiScrollView { Content = stack, Background = Colors.White };
    }

    /// <summary>The controls with their default colors: the section's scheme supplies them.</summary>
    private static SkUiVerticalStackLayout Section(string name) => new()
    {
        Spacing = 8,
        Children =
        {
            new SkUiLabel { Text = name, FontAttributes = FontAttributes.Bold },
            new SkUiButton { Text = "Button", HorizontalOptions = LayoutOptions.Start },
            new SkUiSwitch { IsToggled = true, HorizontalOptions = LayoutOptions.Start },
            new SkUiCheckBox { IsChecked = true, HorizontalOptions = LayoutOptions.Start },
            new SkUiRadioButton { Content = "Radio button", IsChecked = true },
            new SkUiSlider { Value = 0.4, Maximum = 1 },
            new SkUiProgressBar { Progress = 0.6 },
            new SkUiActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Start },
            new SkUiSegmentedControl { SelectedIndex = 1 }.SetSegments("Day", "Week", "Month"),
            Tabs()
        }
    };

    private static SkUiTabView Tabs()
    {
        var tabs = new SkUiTabView { HeightRequest = 120 };
        foreach (var header in new[] { "Posts", "Media", "About" })
            tabs.AddTab(new SkUiTabItem(header, new SkUiLabel
            {
                Text = $"The {header.ToLowerInvariant()} pane",
                HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
            }));
        tabs.Tabs[1].BadgeText = "3";
        return tabs;
    }

    /// <summary>
    /// Native controls without the app's implicit styles (empty implicit styles here win over the app's), so they show the
    /// platform's own defaults, which is what the platform looks mimic.
    /// </summary>
    private static Border UnstyledNativeSection()
    {
        var section = NativeSection(UnstyledNativeTitle);
        foreach (var type in new[] { typeof(Label), typeof(Button), typeof(Switch), typeof(CheckBox), typeof(RadioButton), typeof(Slider), typeof(ProgressBar), typeof(ActivityIndicator), typeof(Border) })
            section.Resources.Add(new Style(type));
        return section;
    }

    /// <summary>The native controls follow the system's light or dark mode, and so does what is behind them (the page stays light).</summary>
    private static Border NativeSection(string title)
    {
        var section = new Border
        {
            Padding = 12,
            StrokeThickness = 1,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = title, FontAttributes = FontAttributes.Bold },
                    new Button { Text = "Button", HorizontalOptions = LayoutOptions.Start },
                    new Switch { IsToggled = true, HorizontalOptions = LayoutOptions.Start },
                    new CheckBox { IsChecked = true, HorizontalOptions = LayoutOptions.Start },
                    new RadioButton { Content = "Radio button", IsChecked = true },
                    new Slider { Value = 0.4, Maximum = 1 },
                    new ProgressBar { Progress = 0.6 },
                    new ActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Start }
                }
            }
        };
        section.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White, Color.FromArgb("#1F1F1F"));
        return section;
    }
}
