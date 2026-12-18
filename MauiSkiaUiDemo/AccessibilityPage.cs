using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// Accessibility playground (P10): a drawn form read by TalkBack / VoiceOver / Narrator (MAUI <c>SemanticProperties</c>,
/// tappable groups, cards with named actions, a scroller, a hosted Entry, a drawn search bar whose clear button is an element, Core nodes), keyboard focus (Tab, Space / Enter, arrows, <c>Focus()</c>),
/// the app-wide text prescale (<see cref="SkUiLook.FontScale"/>, on top of the system text size) and the semantics tree the screen readers get, live.
/// The card's labels and the decoration labels carry <c>AutomationId</c>s that screen readers do not read on their own: with
/// <see cref="SkUiAccessibility.ExposeAutomationIds"/> on they become id-only elements a UI-test driver finds.
/// The buttons share one click handler that reads their <see cref="SkUiView.Tag"/>.
/// </summary>
public sealed class AccessibilityPage : ContentPage
{
    private static readonly string[] _scaleNames = ["Text scale 85 %", "Text scale 100 %", "Text scale 130 %", "Text scale 160 %", "Text scale 200 %"];
    private static readonly double[] _scaleFactors = [0.85, 1, 1.3, 1.6, 2];

    private readonly SkUiVerticalStackLayout _surface;
    private readonly SkUiButton _continue;
    private readonly SkUiLabel _status;
    private readonly SkUiLabel _action;
    private readonly SkUiLabel _tree;
    private IDispatcherTimer? _timer;

    public AccessibilityPage()
    {
        Title = "Accessibility";
        Background = DemoColors.PageBackground;
        AutomationId = "AccessibilityPage";

        var description = Caption(
            "The drawn form below is read by TalkBack, VoiceOver and Narrator: turn one on, or use Tab, Shift+Tab, Space / Enter " +
            "and the arrow keys with a hardware keyboard. The tree on the right (below on phones) is what they get. Text scale " +
            "(SkUiLook.FontScale) prescales all drawn text in the app, on top of the system text size, until it is set back to 100 %.");

        var scale = new SkUiPicker
        {
            Title = "Text scale",
            ItemsSource = _scaleNames,
            SelectedIndex = Math.Max(0, Array.IndexOf(_scaleFactors, SkUiLook.Current.FontScale)),
            AutomationId = "TextScalePicker",
            TextColor = DemoColors.Ink,
            FontFamily = DemoFonts.OpenSansRegular
        };
        scale.SelectedIndexChanged += (_, _) => SkUiLook.Current.FontScale = _scaleFactors[Math.Max(0, scale.SelectedIndex)];

        _status = Caption("Focus: none");
        _status.AutomationId = "AccessibilityStatus";
        _action = Caption("Last action: none");
        _action.AutomationId = "AccessibilityAction";
        _tree = new SkUiLabel
        {
            FontFamily = DemoFonts.RobotoMono,
            FontSize = 11,
            TextColor = DemoColors.Ink,
            LineBreakMode = LineBreakMode.WordWrap,
            VerticalOptions = LayoutOptions.Start,
            AutomationId = "SemanticsTree"
        };

        _surface = new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(16), BackgroundColor = Colors.White, AutomationId = "AccessibilitySurface" };
        _continue = Button("Continue", "continue");
        BuildForm();

        // The page's own controls are drawn too, on surfaces apart from the form: the form's surface is the one the screen
        // readers, its focus group and the semantics tree are about.
        var focusFirst = new SkUiButton { Text = "Focus Continue", AutomationId = "FocusContinue" };
        focusFirst.Clicked += (_, _) => _action.Text = $"Last action: Focus() returned {_continue.Focus()}";
        var unfocus = new SkUiButton { Text = "Unfocus", AutomationId = "UnfocusDrawn" };
        unfocus.Clicked += (_, _) =>
        {
            if (_surface.FocusManagerIfCreated?.Focused is VisualElement element)
                element.Unfocus();
            else if (_surface.FocusManagerIfCreated?.Focused is SkUiCoreNode core)
                core.Unfocus();
        };
        var announce = new SkUiButton { Text = "Read Continue", AutomationId = "SemanticFocusContinue" };
        announce.Clicked += (_, _) => _continue.SetSemanticFocus();

        // App-wide switch (SkUiAccessibility.IsEnabled): off, the drawn form is one native view to screen readers and takes no
        // keyboard focus; text scaling stays.
        var enabled = new SkUiSwitch { IsToggled = SkUiAccessibility.IsEnabled, AutomationId = "DrawnAccessibilitySwitch" };
        enabled.Toggled += (_, args) => SkUiAccessibility.IsEnabled = args.Value;
        var enabledRow = new SkUiHorizontalStackLayout
        {
            Spacing = 8,
            Children = { enabled, new SkUiLabel { Text = "Drawn accessibility (app-wide)", TextColor = DemoColors.Ink, VerticalOptions = LayoutOptions.Center } }
        };
        // UI-test builds turn this on at startup (UseSkiaUi options): absorbed and decorative nodes keep their AutomationIds.
        var exposeIds = new SkUiSwitch { IsToggled = SkUiAccessibility.ExposeAutomationIds, AutomationId = "ExposeAutomationIdsSwitch" };
        exposeIds.Toggled += (_, args) => SkUiAccessibility.ExposeAutomationIds = args.Value;
        var exposeIdsRow = new SkUiHorizontalStackLayout
        {
            Spacing = 8,
            Children = { exposeIds, new SkUiLabel { Text = "Expose automation ids (UI tests)", TextColor = DemoColors.Ink, VerticalOptions = LayoutOptions.Center } }
        };
        var tools = new SkUiHorizontalStackLayout { Spacing = 8, Children = { focusFirst, unfocus, announce } };
        var header = new SkUiVerticalStackLayout { Spacing = 12, Children = { description, enabledRow, exposeIdsRow, tools, _status, _action } };
        var form = new Border
        {
            StrokeThickness = 1,
            Stroke = DemoColors.Border,
            Content = _surface
        };
        var tree = new SkUiScrollView { Orientation = ScrollOrientation.Both, Content = _tree, HeightRequest = 520, Background = DemoColors.PageBackground };
        var columns = new Grid
        {
            ColumnSpacing = 16,
            RowSpacing = 16,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        columns.Add(form, 0, 0);
        columns.Add(tree, 1, 0);
        SizeChanged += (_, _) =>
        {
            var wide = Width >= 700;
            columns.ColumnDefinitions[1].Width = wide ? GridLength.Star : new GridLength(0);
            Grid.SetColumn(tree, wide ? 1 : 0);
            Grid.SetRow(tree, wide ? 0 : 1);
            if (columns.RowDefinitions.Count == 0)
                columns.RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)];
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16),
                Spacing = 12,
                // Three drawn surfaces (the controls, the tree, the text scale picker) around the form, a surface of its own.
                Children = { header, columns, scale }
            }
        };
    }

    private void BuildForm()
    {
        var heading = new SkUiLabel { Text = "Delivery options", FontSize = 22, FontFamily = DemoFonts.OpenSansSemibold, TextColor = DemoColors.Ink };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        Add(heading);
        Add(new SkUiLabel
        {
            Text = "Choose how your order arrives. Every control here is drawn; screen readers and the keyboard reach all of them.",
            FontFamily = DemoFonts.OpenSansRegular,
            TextColor = DemoColors.Caption
        });

        // Toggles labelled by a description; the labels beside them are decoration (read once, as the toggle's name).
        var gift = new SkUiCheckBox();
        SemanticProperties.SetDescription(gift, "Gift wrap");
        Add(Row(gift, Decoration("Gift wrap", "GiftWrapLabel")));

        var express = new SkUiSwitch();
        SemanticProperties.SetDescription(express, "Express delivery");
        SemanticProperties.SetHint(express, "Delivers the next working day");
        Add(Row(express, Decoration("Express delivery", "ExpressLabel")));

        var method = new SkUiLabel { Text = "Delivery method", FontFamily = DemoFonts.OpenSansSemibold, TextColor = DemoColors.Ink };
        SemanticProperties.SetHeadingLevel(method, SemanticHeadingLevel.Level2);
        Add(method);
        foreach (var name in new[] { "Courier", "Pickup point", "Parcel locker" })
            Add(new SkUiRadioButton { Content = name, GroupName = "delivery", IsChecked = name == "Courier", FontFamily = DemoFonts.OpenSansRegular });

        var tip = new SkUiSlider { Maximum = 20, Value = 5 };
        SemanticProperties.SetDescription(tip, "Courier tip");
        Add(tip);
        var progress = new SkUiProgressBar { Progress = 0.6 };
        SemanticProperties.SetDescription(progress, "Checkout progress");
        Add(progress);

        // A tappable card: read as one button with its text. Its labels' ids are found by UI tests with ExposeAutomationIds.
        var card = new SkUiBorder
        {
            AutomationId = "OrderCard",
            Padding = 12,
            Stroke = DemoColors.Border,
            StrokeThickness = 1,
            ShowsPressEffect = true,
            Content = new SkUiVerticalStackLayout
            {
                Children =
                {
                    new SkUiLabel { Text = "Order 42", FontFamily = DemoFonts.OpenSansSemibold, TextColor = DemoColors.Ink, AutomationId = "OrderTitle" },
                    new SkUiLabel
                    {
                        Text = "Shipped yesterday · tap for details", FontFamily = DemoFonts.OpenSansRegular, TextColor = DemoColors.Caption,
                        AutomationId = "OrderStatus"
                    }
                }
            }
        };
        card.Tapped += (_, _) => _action.Text = "Last action: card activated";
        // Named actions (1.22): in TalkBack's actions menu and VoiceOver's rotor, besides the card's tap.
        SkUiAccessibility.SetCustomActions(card, [
            new("Archive", () => _action.Text = "Last action: card archived"),
            new("Share", () => _action.Text = "Last action: card shared")
        ]);
        Add(card);

        // Rows in a drawn scroller: screen readers scroll it (TalkBack past the last row, VoiceOver with three fingers).
        var rows = new SkUiVerticalStackLayout { Spacing = 4 };
        for (var index = 1; index <= 12; index++)
            rows.Children.Add(Button($"Time slot {index}", $"slot {index}"));
        Add(new SkUiScrollView { Content = rows, HeightRequest = 150 });

        // A hosted native Entry keeps its own accessibility.
        Add(new SkUiMauiContentView { Content = new Entry { Placeholder = "Note to the courier", AutomationId = "CourierNote" }, HeightRequest = 48 });
        // A drawn search bar: its clear button is an element of its own, PostcodeSearch_Clear.
        Add(new SkUiSearchBar { Placeholder = "Postcode", Text = "SW1A 1AA", AutomationId = "PostcodeSearch", FontFamily = DemoFonts.OpenSansRegular });

        // Live regions (1.18): the status is read when it changes, without moving to it; the timer updates often (VoiceOver polls it);
        // Announce reads text tied to no element.
        var status = new SkUiLabel { Text = "Clocked out", TextColor = DemoColors.Ink, AutomationId = "ClockStatus" };
        SkUiAccessibility.SetLiveRegion(status, SkUiLiveRegion.Polite);
        var elapsed = new SkUiLabel { Text = "0:00", TextColor = DemoColors.Ink, AutomationId = "ClockTimer" };
        SkUiAccessibility.SetUpdatesFrequently(elapsed, true);
        var clock = new SkUiButton { Text = "Clock in", AutomationId = "ClockIn", FontFamily = DemoFonts.OpenSansSemibold };
        IDispatcherTimer? timer = null;
        var started = DateTime.Now;
        clock.Clicked += (_, _) =>
        {
            var clockingIn = timer is null;
            status.Text = clockingIn ? $"Clocked in at {DateTime.Now:t}" : $"Clocked out at {DateTime.Now:t}";
            clock.Text = clockingIn ? "Clock out" : "Clock in";
            if (clockingIn)
            {
                started = DateTime.Now;
                timer = Dispatcher.CreateTimer();
                timer.Interval = TimeSpan.FromSeconds(1);
                timer.Tick += (_, _) => elapsed.Text = $"{DateTime.Now - started:m\\:ss}";
                timer.Start();
            }
            else
            {
                timer!.Stop();
                timer = null;
            }
        };
        var saved = new SkUiButton { Text = "Announce \"Saved\"", AutomationId = "AnnounceSaved", FontFamily = DemoFonts.OpenSansSemibold };
        saved.Clicked += (_, _) => SkUiAccessibility.Announce(saved, "Saved");
        Add(Row(clock, saved));
        Add(Row(status, elapsed));

        // Core nodes: the semantic properties and focus API of the Core layer.
        var core = new SkUiCoreVerticalStackLayout { Spacing = 8 };
        core.Add(new SkUiCoreLabel { Text = "Core section", FontSize = 18 }.SetSemanticHeadingLevel(SemanticHeadingLevel.Level2));
        core.Add(new SkUiCoreSwitch().SetHorizontalAlignment(LayoutAlignment.Start).SetSemanticDescription("Notify me by SMS"));
        var coreButton = new SkUiCoreButton { Text = "Core button", Tag = "core button" };
        coreButton.Tapped += (sender, _) => _action.Text = $"Last action: clicked {((SkUiCoreNode)sender!).Tag}";
        core.Add(coreButton);
        // Grouped Core radio buttons: one tab stop, the arrow keys move inside the group.
        var times = new SkUiCoreHorizontalStackLayout { Spacing = 12 };
        var timeButtons = new[] { "Morning", "Noon", "Evening" }.Select(time =>
        {
            var button = new SkUiCoreRadioButton();
            button.SetSemanticDescription(time).SetAutomationId("Core" + time);
            times.Add(button);
            times.Add(new SkUiCoreLabel { Text = time, TextColor = DemoColors.Ink, VerticalAlignment = LayoutAlignment.Center }
                .SetIsInAccessibleTree(false)); // the button says it
            return button;
        }).ToArray();
        SkUiCoreRadioButtons.Group(timeButtons, button => _action.Text = $"Last action: {button.SemanticDescription} chosen");
        core.Add(times);
        var coreCard = new SkUiCoreBorder { Padding = 12 }
            .SetContent(new SkUiCoreLabel { Text = "Order 43, with actions", TextColor = DemoColors.Ink });
        core.Add(coreCard.SetAccessibilityActions([
            new("Archive", () => _action.Text = "Last action: Core card archived"),
            new("Share", () => _action.Text = "Last action: Core card shared")
        ]).SetAutomationId("CoreCard"));
        Add(new SkUiCoreHost().SetContent(core));

        var share = new SkUiImageButton
        {
            Source = new FontImageSource { Glyph = "↗", FontFamily = DemoFonts.OpenSansSemibold, Color = DemoColors.Accent, Size = 24 },
            WidthRequest = 44,
            HeightRequest = 44,
            HorizontalOptions = LayoutOptions.Start,
            Tag = "share"
        };
        SemanticProperties.SetDescription(share, "Share order");
        share.Clicked += OnTaggedClicked;
        var cancel = Button("Cancel", "cancel");
        Add(Row(_continue, cancel, share));
    }

    private void Add(ISkUiView view) => _surface.Children.Add(view);

    /// <summary>A label screen readers skip (<c>AutomationProperties.IsInAccessibleTree</c> = false).</summary>
    private static SkUiLabel Decoration(string text, string automationId)
    {
        var label = new SkUiLabel
        {
            Text = text, FontFamily = DemoFonts.OpenSansRegular, TextColor = DemoColors.Ink, VerticalOptions = LayoutOptions.Center,
            AutomationId = automationId
        };
        AutomationProperties.SetIsInAccessibleTree(label, false);
        return label;
    }

    private static SkUiHorizontalStackLayout Row(params ISkUiView[] views)
    {
        var row = new SkUiHorizontalStackLayout { Spacing = 10 };
        foreach (var view in views)
            row.Children.Add(view);
        return row;
    }

    /// <summary>A button whose <see cref="SkUiView.Tag"/> tells the shared handler which one it is.</summary>
    private SkUiButton Button(string text, string tag)
    {
        var button = new SkUiButton { Text = text, Tag = tag, FontFamily = DemoFonts.OpenSansSemibold };
        button.Clicked += OnTaggedClicked;
        return button;
    }

    private void OnTaggedClicked(object? sender, EventArgs args) => _action.Text = $"Last action: clicked {(sender as SkUiView)?.Tag}";

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _timer ??= Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += OnTick;
        _timer.Start();
        OnTick(null, EventArgs.Empty);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_timer is null) return;
        _timer.Stop();
        _timer.Tick -= OnTick;
    }

    private void OnTick(object? sender, EventArgs args)
    {
        _status.Text = _surface.FocusManagerIfCreated?.Focused is { } focused ? $"Focus: {Describe(focused)}" : "Focus: none";
        _tree.Text = Dump(SkUiSemanticsTree.Build(_surface, _surface.FocusManagerIfCreated));
    }

    private static string Describe(object node) => node switch
    {
        SkUiButton button => $"button \"{button.Text}\"",
        SkUiCoreLabel label => $"{label.GetType().Name} \"{label.Text}\"",
        _ => node.GetType().Name
    };

    /// <summary>The tree as indented lines: role, name, state, actions and bounds.</summary>
    private static string Dump(SkUiSemanticsTree tree)
    {
        var builder = new System.Text.StringBuilder();
        void Write(SkUiSemanticsNode node, int depth)
        {
            builder.Append(' ', depth * 2).Append(node.IsNative ? "Native" : node.IsIdOnly ? "IdOnly" : node.Role.ToString());
            if (node.Label is { } label) builder.Append(" \"").Append(label).Append('"');
            if (node.HeadingLevel != SemanticHeadingLevel.None) builder.Append(" heading ").Append((int)node.HeadingLevel);
            if (node.CheckState is { } state) builder.Append(' ').Append(state);
            if (node.DisplayValue is { } value) builder.Append(" = ").Append(value);
            if (node.Hint is { } hint) builder.Append(" (").Append(hint).Append(')');
            if (node.Actions != SkUiSemanticsActions.None) builder.Append(" [").Append(node.Actions).Append(']');
            if (node.CustomActions is { } custom) builder.Append(" {").AppendJoin(", ", custom).Append('}');
            if (!node.IsEnabled) builder.Append(" disabled");
            if (node.IsFocused) builder.Append(" *focused*");
            if (node.AutomationId is { } automationId) builder.Append(" #").Append(automationId);
            builder.Append(FormattableString.Invariant($" @{node.Bounds.X:0},{node.Bounds.Y:0} {node.Bounds.Width:0}x{node.Bounds.Height:0}")).AppendLine();
            foreach (var child in node.Children)
                Write(child, depth + 1);
        }
        foreach (var node in tree.Root.Children)
            Write(node, 0);
        return builder.ToString();
    }

    private static SkUiLabel Caption(string text) => new()
    {
        Text = text,
        TextColor = DemoColors.Caption,
        FontFamily = DemoFonts.OpenSansRegular,
        FontSize = 12,
        LineBreakMode = LineBreakMode.WordWrap
    };
}
