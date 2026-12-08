namespace MauiSkiaUi;

/// <summary>Which items of an autocomplete's <c>ItemsSource</c> it suggests for the typed text.</summary>
public enum SkUiAutoCompleteFilterMode
{
    /// <summary>Items whose text starts with the typed text, ignoring case and accents in the current culture.</summary>
    StartsWith,

    /// <summary>Items whose text contains the typed text, ignoring case and accents in the current culture.</summary>
    Contains,

    /// <summary>Items the autocomplete's <c>Filter</c> accepts (none without one).</summary>
    Custom
}

/// <summary>An autocomplete's suggestion was chosen (a tap, Enter): the item and the text the field took.</summary>
/// <param name="item">The chosen item (of <c>ItemsSource</c>, or what the <c>SuggestionsProvider</c> returned).</param>
/// <param name="text">Its display text, now the field's text.</param>
public sealed class SkUiSuggestionChosenEventArgs(object item, string text) : EventArgs
{
    /// <summary>The chosen item.</summary>
    public object Item { get; } = item;

    /// <summary>Its display text, now the field's text.</summary>
    public string Text { get; } = text;
}
