# Localization: SkiaUi's own texts

SkiaUi shows or reads out only a few texts of its own; everything else (labels, titles, items) comes from the app. Those few are in one object, `SkUiStrings`, so an app translates them in one place and switches them at once, as it switches the look ([ControlLook.md](ControlLook.md)).

| Text | Default | Where |
| --- | --- | --- |
| `AcceptText` | "OK" | The OK button of pickers with `UpdateMode="WhenFinished"` ([SkUiPicker](../controls/SkUiPicker.md#when-a-choice-takes-effect)), unless the picker sets its own `AcceptText` |
| `CancelText` | "Cancel" | Their Cancel button (unless the picker sets its own `CancelText`), and the cancel button of MAUI's action sheet (the fallback presenter) |
| `DoneText` | "Done" | What screen readers call the close button (×) in the toolbar of a picker's bottom pane (`PopupPlacement="BottomPane"`, [SkUiPicker](../controls/SkUiPicker.md#the-bottom-pane)), unless the picker sets its own `AcceptText` |
| `ClearText` | "Clear" | The Clear button of picker popups (`IsPopupClearButtonVisible`), unless the picker sets its own `ClearText` |
| `SelectAllText` | "Select all" | The "Select all" row of picker lists with several choices (`IsSelectAllVisible`), unless the picker sets its own `SelectAllText`; the item of a text field's edit menu on Windows |
| `SearchPlaceholderText` | "Search" | The placeholder of a picker list's search field (`IsSearchEnabled`), unless the picker sets its own `SearchPlaceholder` |
| `NoResultsText` | "No results" | What a picker's list shows when nothing matches its search |
| `CutText`, `CopyText`, `PasteText` | "Cut", "Copy", "Paste" | The items of a text field's edit menu on Windows (Android and Apple platforms show their system menu, in the system's language) |
| `MoreEventsFormat` | "+{0}" | A calendar day's line for the events that do not fit (`DayMarkerLayout="Lines"`, 1.15), with their count as `{0}` |
| `MoreTokensFormat` | "+{0}" | The token that stands for the chosen items that do not fit in a picker's field (`MaxTokenLines`), with their count as `{0}` |
| `DayText`, `MonthText`, `YearText` | "Day", "Month", "Year" | The headers of a date picker's wheels (`AreColumnHeadersVisible`), and what screen readers call the wheels, headers shown or not |
| `HourText`, `MinuteText`, `SecondText` | "Hour", "Minute", "Second" | The headers of a time picker's wheels, and what screen readers call them |
| `WheelPositionFormat` | "{0} of {1}" | What screen readers read after the item in a picker wheel's middle row: its place (from 1) as `{0}`, the wheel's item count as `{1}` |
| `ItemPositionFormat` | "{0} of {1}" | What screen readers read after a segment of a segmented control (1.17; tabs too), and VoiceOver and old TalkBacks after a radio button in a group (1.23): its place (from 1) as `{0}`, the count as `{1}` |
| `LoadMoreText` | "Load more" | The default load-more button of `SkUiCollectionView` (`LoadMoreMode="Manual"`) |
| `SelectedStateText` | "Selected" | What screen readers read as the value of a selected collection view item (also a chosen row of a picker with several choices) |
| `SortedAscendingText` / `SortedDescendingText` | "Sorted ascending" / "Sorted descending" | What screen readers read after the header of a data grid's column that sorts the rows (1.24) |
| `ExpandedStateText` / `CollapsedStateText` | "Expanded" / "Collapsed" | What screen readers read after the header of an `SkUiExpander` or a collapsible collection view group where the platform has no such state (since 1.23: before iOS and Mac Catalyst 18, and on Android while it is disabled or with an old TalkBack); elsewhere the screen reader says it in its own words |
| `MoveUpText`, `MoveDownText`, `MoveLeftText`, `MoveRightText` | "Move up", "Move down", "Move left", "Move right" | The screen-reader actions that move an item of a reorderable collection view (`CanReorderItems`) one place, named by the way one place goes on screen |
| `OneSuggestionText` / `SuggestionsCountFormat` | "1 suggestion" / "{0} suggestions" | What screen readers announce when an autocomplete's list opens or its count changes (1.20), the count as `{0}` |
| `CharacterCountFormat` | "{0} / {1}" | A text field's character counter with a `MaxLength` (`ShowsCharacterCount`, 1.22): the count as `{0}`, the limit as `{1}`; without a limit the number alone |
| `CharacterCountOfMaximumText` / `CharacterCountText` | "{0} of {1} characters" / "{0} characters" | What screen readers read for it, with and without a limit |
| `LinkRoleText` | "Link" | What TalkBack calls a link in a label's text, after its text (1.22); VoiceOver and Narrator have their own word |
| `SheetGrabberText` | "Drag handle" | What screen readers read for a sheet's grabber, the button that moves the sheet to its next detent (1.18) |
| `SheetPaneText` | "Sheet" | What screen readers call an open sheet without a `Title` when it appears (its pane title, Narrator's landmark type) (1.20) |
| `DialogPaneText` | "Dialog" | The same for a sheet shown as a dialog (1.20) |

A calendar with a `CalendarSystem` (1.15) writes its titles, month and day names with the current culture when it offers that calendar, else with the calendar's own culture ([SkUiCalendar](../controls/SkUiCalendar.md#how-it-works)). The date and time pickers' month names, AM / PM, the order of their wheels and their fields' texts come from `CultureInfo.CurrentCulture` (read when the field's value changes and at each opening), not from `SkUiStrings`.

**The platform's date and time settings (1.19).** While `CultureInfo.CurrentCulture` is the culture .NET made from the device's locale (the app has not set its own), the pickers and the calendar take the date and time patterns .NET leaves out from the platform, as the native pickers do:

- **iOS and Mac Catalyst:** .NET builds the culture from the locale's language and region only, so a region override (System Settings' region when it differs from the language's: `en_US@rg=plzzzz` is English with Poland's formats), the 24-hour setting and the first day of the week were lost. The short date comes from Apple's `yMd` template and the long date from the full style, as MAUI's own picker writes `"d"` and `"D"`; the short and long times from Apple's short and medium time styles; the first day of the week from the current calendar. A short date format the user typed in System Settings is not used (the native picker does not use it either). Under another calendar (Settings' Buddhist or Japanese calendar) the date patterns stay .NET's: Apple's count that calendar's years and eras, which .NET's Gregorian culture would write as Gregorian ones. A pattern that counts hours 0 to 11 or 1 to 24 (`K`, `k`: Japanese 12-hour time) keeps the culture's own, as .NET cannot write those hours. MAUI's own iOS time picker differs: its field writes `"t"` with the .NET culture and its wheels take that culture's locale, so it shows `12:00 AM` where the system, Mac Catalyst's native picker and the drawn one show `00:00` (checked 30 November 2026 on the iOS 27.2 simulator and Mac Catalyst with `en_US@rg=plzzzz`).
- **Android:** the 24-hour setting decides the short and long time patterns (`DateFormat.is24HourFormat`; .NET reads the locale but not that setting).
- **Windows:** nothing changes; .NET already applies the user's format overrides.

Standard formats (`"d"`, `"D"`, `"t"`, `"T"`, `"g"`, …), the default wheels (their order, a 24-hour clock) and the calendar's first day follow these patterns; custom formats (`"dd MMM yyyy"`) are the app's. A settings change shows in the next text or popup. An app that sets `CultureInfo.CurrentCulture` itself keeps that culture's own patterns.

## How to translate

**Set the texts** of an instance and make it current, at startup or on a language switch:

```csharp
builder.UseSkiaUi(options => options.Strings = new SkUiStrings
{
    AcceptText = "Übernehmen", CancelText = "Abbrechen", LoadMoreText = "Mehr laden",
    SelectedStateText = "Ausgewählt", ExpandedStateText = "Erweitert", CollapsedStateText = "Reduziert"
});

// Later, another language: replace it as a whole.
SkUiStrings.Current = germanStrings;
```

**Or derive** and read the app's resources in the getters. They are read each time a text is needed (a popup opens, a screen reader reads an element), so they follow `CultureInfo.CurrentUICulture`:

```csharp
public sealed class AppSkUiStrings : SkUiStrings
{
    public override string AcceptText => AppResources.Ok;
    public override string CancelText => AppResources.Cancel;
    public override string LoadMoreText => AppResources.LoadMore;
    public override string SelectedStateText => AppResources.Selected;
    public override string ExpandedStateText => AppResources.Expanded;
    public override string CollapsedStateText => AppResources.Collapsed;
}

builder.UseSkiaUi(options => options.Strings = new AppSkUiStrings());

// After switching the culture:
SkUiStrings.NotifyChanged();
```

## What follows a change

Replacing `SkUiStrings.Current`, setting a text on the current instance, or `SkUiStrings.NotifyChanged()` raises `SkUiStrings.CurrentChanged` (a weak event: subscribers are not kept alive):

- Live surfaces rebuild what screen readers read.
- Drawn texts SkiaUi created take the new text (the load-more button, a text field's character counter).
- Popups read the texts when they open; an open popup keeps the texts it opened with.

Change the texts on the UI thread.

Texts a control takes from the app win over these: a picker's `AcceptText` / `CancelText` (bindable, so they can bind to a localization service), and a presenter that shows its own UI for a typed request instead of the drawn content (its own buttons, its own texts).

New texts SkiaUi shows go into `SkUiStrings` (a virtual property with an English default), never into a control.
