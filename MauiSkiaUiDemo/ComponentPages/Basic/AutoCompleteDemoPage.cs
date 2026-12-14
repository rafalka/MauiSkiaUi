using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiAutoComplete"/> (1.20 U7): an entry suggesting cities from a list as you type, or from a slow fake provider (a
/// 600 ms search, cancelled by the next keystroke), the match bold, a choice by a tap or the keys, and free text on or off. MAUI has
/// no autocomplete; the drawn control stands alone.
/// </summary>
public sealed class AutoCompleteDemoPage : ComponentDemoPage
{
    private const string ListSource = "ItemsSource (a list)";
    private const string SlowSource = "SuggestionsProvider (slow, 600 ms)";

    internal static readonly string[] Cities =
    [
        "Amsterdam", "Athens", "Barcelona", "Basel", "Berlin", "Bern", "Bratislava", "Brussels", "Bucharest", "Budapest", "Copenhagen",
        "Dublin", "Edinburgh", "Florence", "Geneva", "Hamburg", "Helsinki", "Kraków", "Lausanne", "Lisbon", "Ljubljana", "London",
        "Lugano", "Luxembourg", "Luzern", "Lyon", "Madrid", "Milan", "Munich", "Naples", "Oslo", "Paris", "Porto", "Prague", "Reykjavík",
        "Riga", "Rome", "Seville", "Sofia", "Stockholm", "Tallinn", "Valencia", "Vienna", "Vilnius", "Warsaw", "Zagreb", "Zug", "Zürich"
    ];

    public AutoCompleteDemoPage() : base(nameof(SkUiAutoComplete), CreatePreview(out var field), widthRange: (200, 640, 420), heightRange: (200, 480, 340), height: PreviewHeight.Fill)
    {
        DocumentTypes(typeof(SkUiAutoComplete));
        field.SuggestionChosen += (_, args) => Feedback($"Chose {args.Text}");
        field.TextChanged += (_, args) => Feedback(field.SelectedItem is null ? $"Text \"{args.NewTextValue}\"" : $"Selected {field.SelectedItem}");
        Choice("Source", [ListSource, SlowSource], ListSource, value => field.SuggestionsProvider = value == SlowSource ? SearchSlowlyAsync : null,
            () => field.SuggestionsProvider is null ? ListSource : SlowSource);
        Choice(nameof(SkUiAutoComplete.FilterMode), [SkUiAutoCompleteFilterMode.StartsWith, SkUiAutoCompleteFilterMode.Contains],
            SkUiAutoCompleteFilterMode.StartsWith, value => field.FilterMode = value, () => field.FilterMode);
        Number(nameof(SkUiAutoComplete.MinimumPrefixLength), 0, 3, 1, value => field.MinimumPrefixLength = (int)value, () => field.MinimumPrefixLength, whole: true);
        Number(nameof(SkUiAutoComplete.MaxSuggestions), 1, 20, 8, value => field.MaxSuggestions = (int)value, () => field.MaxSuggestions, whole: true);
        Number(nameof(SkUiAutoComplete.DebounceMilliseconds), 0, 1000, 150, value => field.DebounceMilliseconds = (int)value, () => field.DebounceMilliseconds,
            whole: true);
        Toggle(nameof(SkUiAutoComplete.HighlightsMatch), true, value => field.HighlightsMatch = value, () => field.HighlightsMatch);
        LookColorEditor(nameof(SkUiAutoComplete.TextColor), value => field.TextColor = value, () => field.TextColor);
        LookColorEditor(nameof(SkUiAutoComplete.PlaceholderColor), value => field.PlaceholderColor = value, () => field.PlaceholderColor);
        Toggle(nameof(SkUiAutoComplete.AllowsFreeText), true, value => field.AllowsFreeText = value, () => field.AllowsFreeText);
        // Sheet: a tap on the field opens a full-height sheet with its own field and the list; Auto: that on phones.
        Choice(nameof(SkUiAutoComplete.SuggestionsPresentation), Enum.GetValues<SkUiAutoCompletePresentation>(), SkUiAutoCompletePresentation.Dropdown,
            value => field.SuggestionsPresentation = value, () => field.SuggestionsPresentation);
        ActionButton("Open list", () => field.IsOpen = true);
    }

    /// <summary>The field at the top of a preview tall enough for its list (drawn on the preview's surface).</summary>
    private static SkUiView CreatePreview(out SkUiAutoComplete field)
    {
        field = CreateSample();
        return new SkUiVerticalStackLayout { Children = { field } };
    }

    internal static SkUiAutoComplete CreateSample() => new()
    {
        Placeholder = "City", ItemsSource = Cities, ClearButtonVisibility = ClearButtonVisibility.WhileEditing, AutomationId = "AutoComplete"
    };

    /// <summary>A search that takes its time: the cities containing the text, after 600 ms (cancelled by the next keystroke).</summary>
    private static async Task<IReadOnlyList<object>> SearchSlowlyAsync(string text, CancellationToken token)
    {
        await Task.Delay(600, token);
        return [.. Cities.Where(city => city.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
    }
}
