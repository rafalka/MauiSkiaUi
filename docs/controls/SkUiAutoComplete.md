# SkUiAutoComplete

An entry that suggests as you type: matches from a list, or from an async source of your own, in a drawn list under the field; the matched part of each suggestion is bold. Core twin: `SkUiCoreAutoComplete` (1.20).

**MAUI counterpart:** none. Component libraries ship one (Syncfusion `SfAutocomplete`, Telerik `RadAutoComplete`, DevExpress `AutoCompleteEdit`); Material calls it an exposed dropdown menu and Flutter `Autocomplete`. See [Migration.md](../Migration.md#autocomplete).

## How it works

- **An entry.** `SkUiAutoComplete` derives from [`SkUiEntry`](SkUiEntry.md) (Core: `SkUiCoreAutoComplete : SkUiCoreEntry`): text, placeholder, label and character counter (also on the sheet's field), fonts, field chrome, the clear button, keyboard, input methods, autofill, `Completed` and validation states are the entry's.
- **Suggestions from a list.** `ItemsSource` holds the items. Each shows as its `ItemDisplayBinding` (Core: `ItemDisplay`, a function), else its `ToString()`. `FilterMode` picks what matches the text: `StartsWith` (default) or `Contains`, ignoring case and accents in the current culture, or `Custom` with your `Filter(item, text)`. At most `MaxSuggestions` (default 8) show, in the items' order. The items are read at each keystroke, so a list that changes needs no notification.
- **Suggestions from your source.** `SuggestionsProvider(text, token)` replaces the list's filtering: it runs `DebounceMilliseconds` (default 150) after the last keystroke, and each new keystroke cancels the call before it. A result that comes back after a newer keystroke is dropped. A provider that throws shows no suggestions (one `Trace` line).
- **When the list opens.** Typing opens it once the text has `MinimumPrefixLength` characters (default 1; 0 opens it on an empty field too) and there are matches; it closes when nothing matches. Setting `Text` from code does not open it. `IsOpen` (two-way) opens it for the current text, or closes it.
- **Choosing.** A tap on a suggestion, or Enter on the highlighted one, writes its text into the field (caret at the end), sets `SelectedItem` (two-way), closes the list and raises `SuggestionChosen`. Typing again clears `SelectedItem` once the text no longer is the chosen item's. An item the app or a binding sets shows in the field as its text (an edit form opens with its value); setting `null` leaves the text.
- **Free text.** With `AllowsFreeText` (default) the field keeps whatever was typed. Without it, leaving the field keeps only an item: text that is an item's (ignoring case and accents; an item of `ItemsSource`, or of the provider's last answer) selects that item, anything else goes back to the item last chosen or set (which typing let go of), or empty.
- **The list** is a drawn, virtualized list on the field's surface, under the field (above it when there is more room there), at least as wide as the field, as tall as its rows up to the room left above the soft keyboard. It is not modal: the field keeps keyboard focus, so typing goes on while it shows. It closes on a choice, Escape, a press outside the field and the list (since 1.23 also one on another SkiaUi surface of the window; a press on a native control beside the surfaces closes it when that control takes the focus), when the field loses focus, on Android's Back (since 1.23; before, Back closed the sheet around the field or left the page with it), when a sheet the field is in closes (since 1.23 also without the focus in the field), and when the field is disabled, hidden or leaves the page; it follows the field when a scroller around it scrolls. Rows are the display text with the match in bold (`HighlightsMatch`, default on), or your `ItemTemplate` (SkUi\* views; its binding context is the item). The row under the keyboard highlight uses the selection background, as a picker's list.
- **On a presenter.** The list is drawn in the field's own surface, so it cannot reach past it (a field in a small `SkUiContentView` inside a MAUI layout). Set `PopupPresenter` on the control to show it through your popup system instead, as a picker's anchored popup (an `SkUiPopupRequest` with `Anchored` placement); the presenter must leave keyboard focus with the field (a non-modal popup), or typing stops. It closes instead of following a scroll. The app-wide `SkUiPopups.Presenter` is not used: window popups take focus. A bottom sheet with a field of its own for phones is not in 1.20.
- **In a sheet (phones).** On a phone the soft keyboard takes half the screen, and a dropdown under the field has little room left. `SuggestionsPresentation="Sheet"` shows the suggestions in a sheet instead ([`SkUiSheet`](SkUiSheet.md), modal, at full height). `"Auto"` does that on phones (Android and iOS) and keeps the dropdown elsewhere; `"Dropdown"` is the default.
  - **Opening:** a tap on the field opens it, or focus by any other means, or `IsOpen`. At its top is a field of its own with the control's text, placeholder, keyboard, fonts, text alignment and colors, focused; it limits input as the control does (`MaxLength`, `InputFormatters`), since its text becomes the control's. The field's chrome is the sheet's own. Under it is the same list, fed by the same items or provider, by the same rules (`MinimumPrefixLength`; `IsOpen` and Down suggest at any length). With no suggestions the list is empty and the sheet stays. The field focused while a sheet is still closing opens a new one; so does `IsOpen`, after a choice or `IsOpen = false` closed it.
  - **Soft keyboard:** the list ends above it, and takes the room back when it closes.
  - **Choosing** (a tap on a row, or the return key on the row Down highlighted) writes the text and `SelectedItem` back as in the dropdown and closes the sheet.
  - **Closing it otherwise** (Back, Escape, a drag down, the return key with no highlighted row) keeps what was typed with `AllowsFreeText`, and lets go of a `SelectedItem` that is not its text. Without free text, only an item's text is kept (it selects that item); other text leaves the field as it was. Setting `IsOpen` to `false`, disabling or hiding the field closes it and leaves the field's text.
  - **Where the focus goes when it closes:** opened by focusing the control, nowhere: the control's field gave its focus to the sheet's and does not take it back (it would open the sheet again), so the keyboard goes away with the sheet. Opened with `IsOpen` while another control has the focus, back to that control, as with every modal sheet, after the text and `SelectedItem` are written; when that is a text field, the keyboard stays for it. That also holds when `IsOpen` closes and opens the sheet again quickly.
  - A `PopupPresenter` on the control wins: the list goes to it, as a dropdown.
- **Keys.** Down opens the list (for the current text, whatever its length) and moves the highlight; Up moves it back (above the first row: none); Enter chooses the highlighted suggestion (without one, it is the entry's `Completed`); Escape closes the list and the field keeps the focus (on the Mac since 1.23). Page Up / Page Down move a page.
- **Screen readers.** The field reads as expanded or collapsed while there are suggestions, and the count is announced when the list opens or changes ("5 suggestions", `SkUiStrings.SuggestionsCountFormat`). The suggestion the keys highlight is announced too (at once, interrupting what is read), as the field keeps the focus readers follow. The rows are read as a list on the surface's overlay; a tap on one chooses it. Expand and collapse (UI Automation, TalkBack's actions) focus the field and open the list for the current text, as Down does, or close it (since 1.23); activating the field edits its text. VoiceOver's escape gesture (two-finger scrub) closes the list from wherever the reader is on the surface (since 1.23; not while the list's field is behind an open modal sheet, nor while another open sheet is over the list, unless the reader is on the list or its field), and from a suggestion the reader goes back to the field. The rows are read also when the field is in an open modal sheet (since 1.23), where the rest of the page is not.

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

`ItemsSource` (`IEnumerable?`), `ItemDisplayBinding` (Core: `ItemDisplay`, `Func<object?, string>?`), `ItemTemplate` (SkUi layer), `FilterMode` (`StartsWith`), `Filter` (`Func<object, string, bool>?`, for `Custom`), `SuggestionsProvider` (`Func<string, CancellationToken, Task<IReadOnlyList<object>>>?`), `MinimumPrefixLength` (1; at least 0; a change applies to the text being typed), `DebounceMilliseconds` (150; at least 0; provider only), `MaxSuggestions` (8; at least 1), `HighlightsMatch` (`true`), `SelectedItem` (two-way), `AllowsFreeText` (`true`), `IsOpen` (two-way), `SuggestionsPresentation` (`Dropdown`; `Sheet`, `Auto`), `PopupPresenter`. Event: `SuggestionChosen` (`SkUiSuggestionChosenEventArgs`: `Item`, `Text`). Fluent `Set*` for each.

## Related

[`SkUiEntry`](SkUiEntry.md) · [`SkUiPicker`](SkUiPicker.md) (a searchable list: `IsSearchEnabled`) · [Pickers of your own](CustomPickers.md) · Gallery: `AutoCompleteDemoPage`
