# SkUiAutoComplete

An entry that suggests as you type: matches from a list, or from an async source of your own, in a drawn list under the field; the matched part of each suggestion is bold. Core twin: `SkUiCoreAutoComplete` (1.20).

**MAUI counterpart:** none. Component libraries ship one (Syncfusion `SfAutocomplete`, Telerik `RadAutoComplete`, DevExpress `AutoCompleteEdit`); Material calls it an exposed dropdown menu and Flutter `Autocomplete`. See [Migration.md](../Migration.md#autocomplete).

## How it works

- **An entry.** `SkUiAutoComplete` derives from [`SkUiEntry`](SkUiEntry.md) (Core: `SkUiCoreAutoComplete : SkUiCoreEntry`): text, placeholder, fonts, field chrome, the clear button, keyboard, input methods, autofill, `Completed` and validation states are the entry's.
- **Suggestions from a list.** `ItemsSource` holds the items. Each shows as its `ItemDisplayBinding` (Core: `ItemDisplay`, a function), else its `ToString()`. `FilterMode` picks what matches the text: `StartsWith` (default) or `Contains`, ignoring case and accents in the current culture, or `Custom` with your `Filter(item, text)`. At most `MaxSuggestions` (default 8) show, in the items' order. The items are read at each keystroke, so a list that changes needs no notification.
- **Suggestions from your source.** `SuggestionsProvider(text, token)` replaces the list's filtering: it runs `DebounceMilliseconds` (default 150) after the last keystroke, and each new keystroke cancels the call before it. A result that comes back after a newer keystroke is dropped. A provider that throws shows no suggestions (one `Trace` line).
- **When the list opens.** Typing opens it once the text has `MinimumPrefixLength` characters (default 1; 0 opens it on an empty field too) and there are matches; it closes when nothing matches. Setting `Text` from code does not open it. `IsOpen` (two-way) opens it for the current text, or closes it.
- **Choosing.** A tap on a suggestion, or Enter on the highlighted one, writes its text into the field (caret at the end), sets `SelectedItem` (two-way), closes the list and raises `SuggestionChosen`. Typing again clears `SelectedItem` once the text no longer is the chosen item's. An item the app or a binding sets shows in the field as its text (an edit form opens with its value); setting `null` leaves the text.
- **Free text.** With `AllowsFreeText` (default) the field keeps whatever was typed. Without it, leaving the field keeps only an item: text that is an item's (ignoring case and accents; an item of `ItemsSource`, or of the provider's last answer) selects that item, anything else goes back to the item last chosen or set (which typing let go of), or empty.
- **The list** is a drawn, virtualized list on the field's surface, under the field (above it when there is more room there), at least as wide as the field, as tall as its rows up to the room left above the soft keyboard. It is not modal: the field keeps keyboard focus, so typing goes on while it shows. It closes on a choice, Escape, a press outside the field and the list, when the field loses focus, and when the field is disabled, hidden or leaves the page; it follows the field when a scroller around it scrolls. Rows are the display text with the match in bold (`HighlightsMatch`, default on), or your `ItemTemplate` (SkUi\* views; its binding context is the item). The row under the keyboard highlight uses the selection background, as a picker's list.
- **On a presenter.** The list is drawn in the field's own surface, so it cannot reach past it (a field in a small `SkUiContentView` inside a MAUI layout). Set `PopupPresenter` on the control to show it through your popup system instead, as a picker's anchored popup (an `SkUiPopupRequest` with `Anchored` placement); the presenter must leave keyboard focus with the field (a non-modal popup), or typing stops. It closes instead of following a scroll. The app-wide `SkUiPopups.Presenter` is not used: window popups take focus. A bottom sheet with a field of its own for phones is not in 1.20.
- **Keys.** Down opens the list (for the current text, whatever its length) and moves the highlight; Up moves it back (above the first row: none); Enter chooses the highlighted suggestion (without one, it is the entry's `Completed`); Escape closes the list. Page Up / Page Down move a page.
- **Screen readers.** The field reads as expanded or collapsed while there are suggestions, and the count is announced when the list opens or changes ("5 suggestions", `SkUiStrings.SuggestionsCountFormat`). The rows are read as a list on the surface's overlay; a tap on one chooses it.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change.

## How to use

```xml
<sk:SkUiAutoComplete Placeholder="Country" ItemsSource="{Binding Countries}" ItemDisplayBinding="{Binding Name}"
                     FilterMode="Contains" SelectedItem="{Binding Country}" AllowsFreeText="False" />
```

```csharp
var search = new SkUiAutoComplete { Placeholder = "City", DebounceMilliseconds = 250 }
    .SetSuggestionsProvider(async (text, token) => await api.FindCitiesAsync(text, token));
search.SuggestionChosen += (_, args) => ShowCity((City)args.Item);

var core = new SkUiCoreAutoComplete().SetItemsSource(names).SetFilterMode(SkUiAutoCompleteFilterMode.Contains);
```

## Key properties

`ItemsSource` (`IEnumerable?`), `ItemDisplayBinding` (Core: `ItemDisplay`, `Func<object?, string>?`), `ItemTemplate` (SkUi layer), `FilterMode` (`StartsWith`), `Filter` (`Func<object, string, bool>?`, for `Custom`), `SuggestionsProvider` (`Func<string, CancellationToken, Task<IReadOnlyList<object>>>?`), `MinimumPrefixLength` (1; at least 0; a change applies to the text being typed), `DebounceMilliseconds` (150; at least 0; provider only), `MaxSuggestions` (8; at least 1), `HighlightsMatch` (`true`), `SelectedItem` (two-way), `AllowsFreeText` (`true`), `IsOpen` (two-way), `PopupPresenter`. Event: `SuggestionChosen` (`SkUiSuggestionChosenEventArgs`: `Item`, `Text`). Fluent `Set*` for each.

## Related

[`SkUiEntry`](SkUiEntry.md) · [`SkUiPicker`](SkUiPicker.md) (a searchable list: `IsSearchEnabled`) · [Pickers of your own](CustomPickers.md) · Gallery: `AutoCompleteDemoPage`
