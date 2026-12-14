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

/// <summary>Where an autocomplete shows its suggestions (<c>SuggestionsPresentation</c>).</summary>
public enum SkUiAutoCompletePresentation
{
    /// <summary>A list under the field (or above it), on the field's surface; the field keeps keyboard focus (the default).</summary>
    Dropdown,

    /// <summary>
    /// A sheet at full height: a field of its own at its top, focused, and the suggestions under it. A tap on the field opens it;
    /// a choice or closing it writes the text back to the field.
    /// </summary>
    Sheet,

    /// <summary>A sheet on phones (Android and iOS), the dropdown elsewhere.</summary>
    Auto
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
