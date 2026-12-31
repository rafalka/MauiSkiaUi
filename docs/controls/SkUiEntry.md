# SkUiEntry

A single-line text field drawn by SkiaUi: the text, caret, selection, placeholder and chrome are drawn on the surface, and the platform's keyboard and input methods (composition, autocorrect, dictation, the edit menu) reach it through the surface's text input proxy. No native view is created for it, so it clips, scrolls, transforms and fades with the drawn tree, sits under drawn popups, and works in Core trees and in recycled list rows.

**MAUI counterpart:** [`Entry`](https://learn.microsoft.com/dotnet/maui/user-interface/controls/entry), by member name: a page ports by changing the prefix. Beyond MAUI: `CaretColor`, `SelectionColor`, `AutofillHint`, `InputFormatters` / `FormatsAssignedText`, `LeadingView` / `TrailingView`, `HasError` / `ErrorText` / `HelperText` / `ErrorColor`, `IsPasswordRevealed` / `ShowsPasswordRevealButton` / `HidesPasswordOnUnfocus` / `PasswordRevealMode`, `SelectsAllOnFocus`, `ShrinkToFit` / `MinimumFontScale`, `Label` / `LabelMode` / `LabelColor`, `ShowsCharacterCount`. Core twin: `SkUiCoreEntry` (fluent `Set*`, `INotifyPropertyChanged`; the cascading `IsEnabled` of Core nodes). The fields share their base with [`SkUiEditor`](SkUiEditor.md) and [`SkUiSearchBar`](SkUiSearchBar.md) (`SkUiInputView` / `SkUiCoreInputView`, MAUI's `InputView`); [`SkUiStepper`](SkUiStepper.md) edits its value with the same engine.

## How it works

- **Engine.** One engine for every drawn field on both layers ([TextInput.md](../design/TextInput.md)): the editing model (`SkUiTextEditor`: text, selection, the input method's composition, undo / redo), its layout on the shared text engine (`SkUiTextEditLayout`: HarfBuzz shaping, bidi, fallback fonts; carets and selection follow clusters and right-to-left runs), and the field model that draws, scrolls and handles input.
- **Platform input.** While the field has keyboard focus it is attached to the surface's text input ([proxy per platform](../design/TextInput.md#proxy-decision-d0)): Android's `InputConnection` on the surface, a hidden `UITextInput` view on iOS and Mac Catalyst, a hidden `TextBox` on Windows. The soft keyboard shows on focus and hides when focus leaves the fields (moving between fields keeps it). `Keyboard`, `ReturnType`, `IsPassword`, `IsSpellCheckEnabled`, `IsTextPredictionEnabled`, `TextTransform` and `AutofillHint` choose the keyboard, its return key, corrections and autofill, as MAUI's native entries map them.
- **Focus.** A tap focuses the field (and shows the keyboard again after it was dismissed); so do `Focus()`, Tab and a screen reader's activation. Text fields take focus also when accessibility is switched off (`SkUiAccessibility.IsEnabled`) and when they are not tab stops (`IsTabStop="False"` only takes them out of Tab). The field draws its own focus highlight (the look's focused chrome), not the focus ring.
- **Return.** `Completed`, then `ReturnCommand`. Then, as MAUI's native entries: `ReturnType.Next` moves focus to the next field (Tab order); otherwise iOS gives focus up and Android hides the keyboard.
- **Typing and keys.** Typed text arrives through the input method (composition is underlined until committed). Hardware keys: arrows (by grapheme; Ctrl or ⌥ by word; Shift selects), Home / End, ⌘ + arrows on Apple platforms, Backspace / Delete (by word with Ctrl / ⌥), the clipboard and undo shortcuts (Ctrl / ⌘ + A, C, X, V, Z, Y, Shift + Z). Undo joins typing word by word and a composition into one step; setting `Text` from code clears the undo history.
- **Pointer.** A mouse click places the caret, a drag selects, a double click selects a word and a triple click the text; a right click opens the edit menu and leaves the selection as it is (without one the caret moves to the click; native fields on the Mac select the word). On the Mac the menu is the system's, as in native fields: Cut, Copy and Paste, spelling, substitutions, speech, and AutoFill (contacts, passwords, credit cards). On touch, a tap places the caret (a tap on the caret toggles the edit menu), a double tap selects a word, and a long press selects the word under it (a drag after it extends the selection by words); on iOS, since 1.23, press and hold places the caret instead, which follows the finger under the loupe, and the edit menu opens on release, as in native fields (a read-only field still selects the word). A selection shows handles to drag its ends, and the platform's edit menu (cut, copy, paste, select all) opens over it. The caret moves by touch too: on Android a tap shows a handle under the caret (for a few seconds) that drags it; elsewhere the caret itself is dragged, as on iOS. The platform's magnifier (Android's magnifier, iOS's loupe) shows the text under the finger while a handle or the caret moves. A drag that does not start on a handle or the caret scrolls the page.
- **Scrolling.** Text longer than the field scrolls horizontally to keep the caret in view. In drawn scrollers (`SkUiScrollView`, `SkUiCoreScrollView`, nested ones too), a focused field is kept above the soft keyboard ([keyboard avoidance](../design/TextInput.md#integration-d6)).
- **Selecting all on focus** (SkiaUi, 1.22). With `SelectsAllOnFocus`, taking focus (a tap, a click, Tab, `Focus()`, a screen reader) selects all the text, so typing replaces it. The tap or click that focuses the field keeps the selection; the next one places the caret. A mouse press that focuses and then drags selects from where it started, and a double click its word. On every text field; the numeric entries have it on by default.
- **Shrinking to fit** (SkiaUi, 1.22). With `ShrinkToFit`, text wider than the field is drawn smaller as it is typed, down to `MinimumFontScale` (0.5) of the font size, and scrolls only when it does not fit at that size either; shorter text grows back. The names and defaults are the labels'. The field keeps the height, and asks for the width, of the text at its own size; the placeholder keeps its size and is truncated. Single-line fields on the entry only (numeric entries and the autocomplete too).
- **Caret.** A bar in `CaretColor` (else the look's), blinking by `SkUiLook.CaretBlinkInterval`: a composite-time drawable, so moving or blinking it records nothing; typing shows it solid.
- **Input formatters.** `InputFormatters` rewrite or refuse the user's edits, in order (Flutter's `TextInputFormatter`): typing, an input method's committed text (a composition is formatted when committed, not while composed), paste, cut, Backspace / Delete and a screen reader's set-text. Each gets the value before the edit and the value after it (`SkUiTextEditValue`: text and selection) and returns the value the field takes, so a formatter can filter, cap, re-mask the whole text and place the caret. What the last returns is one edit and one undo step; undo / redo are not formatted, and text the app sets is formatted only with `FormatsAssignedText` (as if pasted into an empty field; `Text` follows the result). Built in: `SkUiFilteringFormatter` (allow or deny by a regular expression or a character predicate, `DigitsOnly()`), `SkUiLengthLimitingFormatter` (graphemes, digits, or letters and digits) and `SkUiMaskFormatter` (`0` digit, `L` letter, `A` letter or digit, `&` any, `\` escapes; `MaskedTextProvider`'s other mask characters `9 # ? a C < > |` are reserved: escape them for a literal; literals typed in as the user reaches them; `Unmask`, `IsComplete`). `SkUiTextInputFormatter.Create` wraps a function; a subclass overrides `Format`. In `Allow` mode an edit after which nothing matches is refused (a deletion stands), so a whole-text pattern such as `^[0-9]*$` refuses a wrong character instead of clearing the field. `MaxLength` still holds after them: it counts UTF-16 code units of the whole text as shown, a mask's literals included, and the formatted text is cut at it, which can cut a mask short (`MaxLength="6"` with `(000) 000-0000` keeps `(555) `). A mask caps its text itself (text past its end is cut), so leave `MaxLength` unset on a masked field; cap digits or graphemes with `SkUiLengthLimitingFormatter`.
- **Leading and trailing views.** `LeadingView` and `TrailingView` put any drawn view inside the field's chrome, before and after the text (Material's leading / trailing icons and prefix / suffix text; Avalonia's `InnerLeftContent` / `InnerRightContent`): an `SkUiImage` icon, an `SkUiLabel` unit, an `SkUiImageButton`. Each is measured at its own size (a taller one makes the field taller), placed inside the padding with `TextFieldAdornmentSpacing` (8) to the text, and aligned with the text (`VerticalTextAlignment`: centered in an entry, at the top of an editor); the text is inset so they never overlap, and they mirror in right-to-left. A search bar's icon comes before the leading view; the clear button sits between the text and the trailing view. A press on a view that handles pointers itself (a button, a view with a tap gesture; in a layout, only on that view, not on the layout's empty space) is the view's: it does not focus the field, move its caret or (on Windows) take focus from it, so a button can act on a focused field with its keyboard up. A press on an icon or a label focuses the field. The views are the field's children: they inherit its binding context, a hidden one (`IsVisible="False"`) takes no room, and screen readers read a label's text with the field's name and a button as its own element. A view is in one slot of one field.
- **Label** (SkiaUi, 1.22). `Label` names the field inside it, as Material's floating label: while the field is empty and not focused it is drawn in the value's place, at the value's size, and the placeholder is hidden; with focus or text it moves up at 0.75 of that size, and an empty field then shows its placeholder (an example: "Phone" above "+41 …"). `LabelMode="Always"` keeps it up. An `Outline` field has it on the top border, which opens around it; the other styles, and an outline with `BorderWidth="0"`, inside the field above the value. The field keeps its height as the label moves: an outlined field is taller by half a label line, above its border (so its border does not line up with an unlabeled field's beside it), the others by the label's line (Material 3's look takes it from the padding). The label is one line, truncated; muted, in the accent color while focused (`LabelColor` replaces both), in the error color with `HasError`. A height too small for both keeps the value's line. It is also on [`SkUiEditor`](SkUiEditor.md) (resting on the first line), the numeric entries and the autocomplete; a search bar has none.
- **Character counter** (SkiaUi, 1.22). `ShowsCharacterCount` draws the number of characters at the end of the line under the field: "12", or "12 / 100" with a `MaxLength`. The helper or error text wraps beside it, and it has that text's font and color. It counts what `MaxLength` counts, UTF-16 units, so the field stops taking text at "100 / 100"; an emoji is two or more. `SkUiStrings.CharacterCountFormat` is its format.
- **Validation chrome.** `HasError` marks the input invalid (Material 3's error state): the look draws the outline or underline in the error color (`ErrorColor`, else the color scheme's `Error`), thicker while focused. `HelperText` is a message under the field (Material's supporting text: a hint that stays while the user types, unlike `Placeholder`) in the muted color; while `HasError` is set, `ErrorText` takes its place in that color (an empty `ErrorText` keeps the helper text, in the error color). The message wraps at the field's width and makes the field taller (an unconstrained field is at least as wide as its message); in a field of fixed height it takes its room from the field while the field keeps its own height, and hangs below the field otherwise (over what follows: leave room, or let the field size itself). A press on it does not focus the field, also where it hangs below the field (nor does it reach a passive view under it). The field does not validate: the app sets `HasError` (bound to a view model's error, a Community Toolkit validation behavior's `IsNotValid`, or set in `TextChanged`), so it complements whatever validation the app uses. Visual states while enabled: `Invalid`, `InvalidFocused` (focused, when defined; else `Invalid`) and `Valid`, in a group of their own (`ValidityStates`) or as `Invalid` / `InvalidFocused` in `CommonStates`, where they take the place of the field's state. Screen readers read the message after the field; TalkBack also hears the error as an `EditText`'s error, and VoiceOver reads an error with the field's name (so users who turn hints off hear it) and announces it when it appears on the field it is on.
- **Password.** `IsPassword` draws one bullet per character (grapheme), turns off copying, cutting and suggestions, and asks for a password keyboard (and the password autofill hint).
- **Showing a password** (SkiaUi). `IsPasswordRevealed` draws the text instead of the bullets; `ShowsPasswordRevealButton` adds the look's reveal button at the field's end (an eye, struck through while the text is masked, as Material's password toggle), which toggles it; with `PasswordRevealMode="WhilePressed"` it shows the text only while held down (released or moved off, the text is masked again; a touch on it is the field's at once, so a scroller around does not take the hold; screen readers, which cannot hold, still toggle it). The button is a tap target of its own: it does not focus the field or bring up the keyboard. The field stays a password field for the platform while revealed (Android's password input type, iOS's `secureTextEntry`, Windows' masked proxy box), so the keyboard, autofill and password managers behave as before, and copying stays off; only the drawing stops masking, and the caret and selection stay on the same characters. Screen readers read the text only while it shows, and read the button as "Show password" / "Hide password" (`SkUiStrings.ShowPasswordText` / `HidePasswordText`, id `{AutomationId}_Reveal`). The text is masked again when the field loses focus (`HidesPasswordOnUnfocus`, default on); `IsPasswordRevealed` is two-way, so a view model hears of both. The look sizes and draws the button (`TextFieldPasswordRevealButtonWidth`, `DrawTextFieldPasswordRevealButtonCore` / `DrawPasswordRevealGlyph`, or a `TextFieldPasswordRevealButtonPainter`). MAUI's `Entry` has no reveal: a MAUI app toggles `IsPassword`, which restarts the keyboard and drops the password autofill.
- **Screen readers.** An editable text field (TalkBack's `EditText`, Narrator's Edit with a settable value, VoiceOver's text field): the label is its name (without one the placeholder; under a label the placeholder is read as a hint while it shows), the text (bullets for a password, unless revealed) its value, with the selection; TalkBack and Narrator can set the text and the selection. VoiceOver's rotor moves through the characters, words and lines (an editor's wrapped lines) with the caret following, and reads the selection; a password is read as bullets only. The helper or error text is read after it (TalkBack: the hint, or the `EditText`'s error and invalid state; VoiceOver: an error with the name, announced when it appears), then the character count ("12 of 100 characters"); typing up to the limit is announced once.

## Look

The look draws the chrome behind the text: `SkUiLook.DrawTextField(canvas, SkUiTextFieldPaint)` (or `TextFieldPainter`), with the field's bounds (above its message), accent, border and text colors, how focused it is (0–1, the `FieldFocus` transition), pointer over, enabled, read-only, multiline, right to left, and an error (`HasError`, and `Error`: the field's `ErrorColor`, else the scheme's). `DefaultSkUiLook.TextFieldStyle` picks `Underline`, `Outline`, `Filled`, `TextBox` or `None` for every field (`Default`: the look's `DefaultTextFieldStyle`, an outline; `AndroidSkUiLook`: Material's underline); a field's own `FieldStyle` wins over it, and its own chrome comes in `SkUiTextFieldPaint.Style` and `Chrome` (see [Field chrome](#field-chrome)). A label on the border: `SkUiTextFieldPaint.LabelGap` is the part of the border to leave open; `GetTextFieldLabelPlacement(style)` decides `OnBorder` or `Inside`, `TextFieldLabelScale` (0.75) is the raised size, `TextFieldLabelPadding` (the `TextFieldPadding`) the field's padding with a label inside, and `FieldLabel` the transition. The clear button: `DrawTextFieldClearButton` (or `TextFieldClearButtonPainter`); selection handles: `DrawTextSelectionHandle` (or `TextSelectionHandlePainter`). The caret's handle (where `ShowsTextInsertionHandle`, default on Android): `DrawTextInsertionHandle` (or `TextInsertionHandlePainter`), `GetTextInsertionHandleBounds`, `TextInsertionHandleTimeout` (4 s). Sizes and timing: `DefaultTextFieldMinimumHeight` (44), `TextFieldPadding` (12, 8), `TextFieldClearButtonWidth` (32), `TextFieldAdornmentSpacing` (8, between a leading or trailing view and the text), `TextFieldMessageSpacing` (4, between the field and its message) and `TextFieldMessageFontSize` (12), `CaretWidth` (2), `CaretBlinkInterval` (500 ms; zero: no blinking), `DefaultCaretColor` and `DefaultSelectionColor` (the accent, and the accent at 30 %), `TextSelectionHandleTouchRadius` (22).

## Field chrome

A field can set its own chrome over the look's, so one form mixes bordered, borderless, underlined and pill fields (a subtree's own look gives a whole screen one style). The same properties are on `SkUiEntry`, `SkUiEditor`, `SkUiSearchBar`, the numeric entries and their Core twins (`Set*`), and, without `TextPadding`, on every picker ([SkUiPicker.md](SkUiPicker.md#field-chrome)):

| Property | Default | Notes |
| --- | --- | --- |
| `FieldStyle` | `Default` | `SkUiTextFieldStyle`: `Outline`, `Underline`, `Filled`, `TextBox` (Fluent), `None`; `Default`: the look's `TextFieldStyle` |
| `TextPadding` | `null` | The space between the field's edges and its text (`Thickness?`); `null`: the look's `TextFieldPadding`. The leading and trailing views, the clear button and a numeric entry's buttons keep their room inside it; the message under the field follows its start and end |
| `FillColor` | `null` | The field's fill inside its corners, drawn as set (also while disabled: use a `Disabled` visual state for another); `null`: the style's (none for an outline or an underline) |
| `BorderColor` | `null` | The idle outline's or underline's color; `null`: the color scheme's muted color |
| `BorderWidth` | `null` | The idle outline's or underline's width (0: none while idle); `null`: 1. With `None`, an outline of this width in the state's color |
| `CornerRadii`, `CornerRadius` | `null` | The chrome's corners (a large radius gives a pill); `CornerRadius` is the uniform `int` view, as the labels' and buttons'; Core: `SetCornerRadii`, `SetCornerRadius(double?)`. `null`: the style's (`FieldCornerRadius`; a filled field's top corners) |

Focus, error and disabled emphasis stay the look's: a focused outline still thickens and turns to the accent color, an invalid field draws its error color (at least 1 DIP, also with `BorderWidth="0"`), a disabled field's lines are dimmed. A search bar's `Default` style is the look's search field, which takes the fill, the corner radii and an idle outline of `BorderWidth`; any other style draws that text field with the search icon in it.

```xml
<Style x:Key="PillEntry" TargetType="sk:SkUiEntry">
    <Setter Property="BorderWidth" Value="0" />
    <Setter Property="FillColor" Value="#EEF1F3" />
    <Setter Property="CornerRadius" Value="22" />
    <Setter Property="TextPadding" Value="18,10" />
</Style>
<sk:SkUiEntry Placeholder="Email" FieldStyle="Underline" TextPadding="0,10" />
<sk:SkUiBorder Stroke="#D9E0E4" CornerRadius="12" Padding="4">
    <sk:SkUiEditor FieldStyle="None" HeightRequest="96" />
</sk:SkUiBorder>
```

```csharp
var amount = new SkUiCoreEntry().SetFieldStyle(SkUiTextFieldStyle.Filled).SetCornerRadius(12).SetTextPadding(new Thickness(16, 12));
```

The samples app's "Field styles in one form" has them on one page.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates; `BindableProperty` + fluent `Set*` setters (invalid values: `Set*` throws, XAML and bindings ignore them with a warning); `StartUpdating` / `EndUpdating`; SkiaUi's gesture arena. User input writes back: typing sets `Text` (two-way by default), moving the caret sets `CursorPosition` / `SelectionLength`, the reveal button sets `IsPasswordRevealed`; as handler values, so one-way bindings keep applying ([SkUiView](SkUiView.md#shared-conventions)).

## How to use

```xml
<sk:SkUiEntry Placeholder="Email" Keyboard="Email" ReturnType="Next"
              Text="{Binding Email}" ClearButtonVisibility="WhileEditing" />
<sk:SkUiEntry Placeholder="Password" IsPassword="True" ShowsPasswordRevealButton="True" ReturnCommand="{Binding SignInCommand}" />
```

```csharp
var name = new SkUiEntry().SetPlaceholder("Name").SetMaxLength(40).SetReturnType(ReturnType.Done);
name.Completed += (_, _) => Save(name.Text);

var core = new SkUiCoreEntry().SetPlaceholder("Search").SetKeyboard(Keyboard.Plain);
var password = new SkUiCoreEntry().SetPlaceholder("Password").SetIsPassword(true).SetShowsPasswordRevealButton(true);
```

Input formatters (mask-as-you-type, filters, caps):

```xml
<sk:SkUiEntry Placeholder="Phone" Keyboard="Telephone" Text="{Binding Phone}" FormatsAssignedText="True">
    <sk:SkUiEntry.InputFormatters>
        <sk:SkUiMaskFormatter Mask="(000) 000-0000" />
    </sk:SkUiEntry.InputFormatters>
</sk:SkUiEntry>
<sk:SkUiEntry Placeholder="Code" Keyboard="Numeric">
    <sk:SkUiEntry.InputFormatters>
        <sk:SkUiFilteringFormatter Pattern="[0-9]" />
        <sk:SkUiLengthLimitingFormatter MaxLength="6" />
    </sk:SkUiEntry.InputFormatters>
</sk:SkUiEntry>
```

Validation chrome (a helper text, an error the view model reports):

```xml
<sk:SkUiEntry Placeholder="Email" Keyboard="Email" Text="{Binding Email}"
              HelperText="Your work address"
              HasError="{Binding HasEmailError}" ErrorText="{Binding EmailError}">
    <VisualStateManager.VisualStateGroups>
        <VisualStateGroup x:Name="ValidityStates">
            <VisualState x:Name="Valid" />
            <VisualState x:Name="Invalid">
                <VisualState.Setters>
                    <Setter Property="TextColor" Value="DarkRed" />
                </VisualState.Setters>
            </VisualState>
        </VisualStateGroup>
    </VisualStateManager.VisualStateGroups>
</sk:SkUiEntry>
```

```csharp
var age = new SkUiEntry().SetPlaceholder("Age").SetKeyboard(Keyboard.Numeric).SetErrorText("Enter a whole number");
age.TextChanged += (_, e) => age.HasError = !int.TryParse(e.NewTextValue, out _);
var core = new SkUiCoreEntry().SetPlaceholder("Code").SetHelperText("6 digits");
```

Leading and trailing views (icons, units, buttons):

```xml
<sk:SkUiEntry Placeholder="Weight" Keyboard="Numeric" Text="{Binding Weight}">
    <sk:SkUiEntry.LeadingView>
        <sk:SkUiImage Source="scale.png" WidthRequest="20" HeightRequest="20" />
    </sk:SkUiEntry.LeadingView>
    <sk:SkUiEntry.TrailingView>
        <sk:SkUiLabel Text="kg" TextColor="Gray" />
    </sk:SkUiEntry.TrailingView>
</sk:SkUiEntry>
```

```csharp
var code = new SkUiEntry().SetPlaceholder("Coupon")
    .SetTrailingView(new SkUiImageButton { Source = "qr.png", WidthRequest = 24, HeightRequest = 24, Command = ScanCommand });
var core = new SkUiCoreEntry().SetPlaceholder("Amount").SetLeadingView(new SkUiCoreLabel().SetText("$"));
```

```csharp
var tag = new SkUiEntry().SetInputFormatters(
    new SkUiFilteringFormatter(@"\s", SkUiFilteringMode.Deny, "-"),
    SkUiTextInputFormatter.Create((old, value) => value with { Text = value.Text.ToLowerInvariant() }));
```

## Key properties

| Property | Default | Notes |
| --- | --- | --- |
| `Text` | `null` | Two-way; `TextChanged` with MAUI's `TextChangedEventArgs`. Text longer than `MaxLength` is cut |
| `Placeholder`, `PlaceholderColor` | `null` | The color scheme's muted color by default |
| `PlaceholderFontFamily`, `PlaceholderFontAttributes` | `null` | The placeholder's font, when it differs from the text's (a regular hint, a semibold value); `null`: `FontFamily` / `FontAttributes` (SkiaUi) |
| `TextColor`, `FontFamily`, `FontSize` (16), `FontAttributes`, `FontAutoScalingEnabled`, `CharacterSpacing` | | As labels |
| `FontFeatures` | `null` | OpenType features the text and placeholder are shaped with (`[SkUiFontFeature.TabularFigures]`; XAML `"tnum"`), as [labels](SkUiLabel.md#how-it-works). SkiaUi extension (1.18) |
| `HorizontalTextAlignment`, `VerticalTextAlignment` | Start, Center | Start follows the text's direction |
| `MaxLength` | `int.MaxValue` | Input is cut there (never inside a surrogate pair) |
| `IsReadOnly` | `false` | Selectable and copyable; no caret, no keyboard |
| `Keyboard`, `ReturnType`, `IsSpellCheckEnabled`, `IsTextPredictionEnabled` | Default, Default, true, true | The platform keyboard's options |
| `IsPassword` | `false` | Bullets; no copying or suggestions |
| `IsPasswordRevealed` (SkiaUi) | `false` | Two-way: a password's text is drawn instead of bullets; still a password field for the platform (see above) |
| `ShowsPasswordRevealButton` (SkiaUi) | `false` | The look's reveal button at the end of a password field; toggles `IsPasswordRevealed` |
| `HidesPasswordOnUnfocus` (SkiaUi) | `true` | A revealed password is masked again when the field loses focus |
| `PasswordRevealMode` (SkiaUi) | `Toggle` | `Toggle`: a tap on the reveal button shows or hides the text; `WhilePressed`: shown only while the button is held |
| `TextTransform` | Default | Upper / lower case: applied to input, to text set by the app and, when it changes, to the text already there; `Text` follows the transformed text |
| `CursorPosition`, `SelectionLength` | 0 | Follow the user; setting them selects |
| `ClearButtonVisibility` | Never | `WhileEditing`: a clear button while focused with text. Screen readers and UI tests get it as a button of its own, "Clear text" (`SkUiStrings.ClearTextButtonText`), with the id `{AutomationId}_Clear` ([Accessibility.md](../design/Accessibility.md#drawn-parts-clear-buttons-m7)) |
| `ReturnCommand`, `ReturnCommandParameter` | | Run after `Completed` |
| `CaretColor` (SkiaUi) | `null` | The look's `DefaultCaretColor` |
| `SelectionColor` (SkiaUi) | `null` | The look's `DefaultSelectionColor` |
| `SelectsAllOnFocus` (SkiaUi) | `false` | Taking focus selects all the text (see above); `true` in the numeric entries |
| `ShrinkToFit` (SkiaUi) | `false` | Text wider than the field is drawn smaller instead of scrolling (iOS's `AdjustsFontSizeToFitWidth`) |
| `MinimumFontScale` (SkiaUi) | 0.5 | The smallest scale `ShrinkToFit` uses, more than 0 and at most 1 |
| `Label` (SkiaUi) | `null` | The field's name, drawn in the value's place or smaller above it (see above) |
| `LabelMode` (SkiaUi) | `Auto` | `Auto`: raised while focused or with text; `Always` |
| `LabelColor` (SkiaUi) | `null` | The scheme's muted color, its accent while focused; the error color with `HasError` in any case |
| `ShowsCharacterCount` (SkiaUi) | `false` | The number of characters under the field at its end, with `MaxLength` as "12 / 100" |
| `InputFormatters` (SkiaUi) | empty | `SkUiTextInputFormatter`s run in order on the user's edits (see above); changing them formats the text already in the field, and `Text` follows |
| `FormatsAssignedText` (SkiaUi) | `false` | Text the app sets goes through `InputFormatters` too, and `Text` follows; turning it on formats the text already there |
| `LeadingView`, `TrailingView` (SkiaUi) | `null` | Drawn views inside the field before and after the text (Core: `SkUiCoreNode`s); see above |
| `HasError` (SkiaUi) | `false` | Error chrome: the outline and message in the color scheme's `Error`; visual states `Invalid` / `InvalidFocused` / `Valid` |
| `ErrorText` (SkiaUi) | `null` | The message under the field while `HasError`, in place of `HelperText` |
| `HelperText` (SkiaUi) | `null` | A message under the field (muted); wraps and makes the field taller |
| `ErrorColor` (SkiaUi) | `null` | The error chrome's and message's color; the color scheme's `Error` by default |
| `FieldStyle`, `TextPadding`, `FillColor`, `BorderColor`, `BorderWidth`, `CornerRadii` / `CornerRadius` (SkiaUi) | `null` / `Default` | The field's own chrome over the look's; see [Field chrome](#field-chrome) |
| `AutofillHint` (SkiaUi) | `null` | `SkUiAutofillHints` (`Username`, `Password`, `NewPassword`, `OneTimeCode`, …) or a platform's own hint; a password field is a password. One hint: a value with white space is ignored with a warning (`SetAutofillHint` throws), white space being reserved for a list of hints |

## Differences from MAUI Entry

| Topic | SkiaUi |
| --- | --- |
| Native view | None: the field is drawn; the platform's input talks to it through a proxy |
| Default font size | 16 (as SkiaUi's labels), not the platform's |
| `TextTransform` | The field holds the transformed text and `Text` follows it (a two-way binding gets it), as MAUI's Android and iOS fields push back the text they show; `Default` leaves text as it is (it does not restore the original case) |
| Selection UI | Drawn handles (iOS-style bars for the selection, Android's drop under the caret) and the platform's edit menu and magnifier (Android 9+, iOS 17+) |
| Password reveal | `IsPasswordRevealed`, `ShowsPasswordRevealButton`, `HidesPasswordOnUnfocus`, `PasswordRevealMode`: MAUI has none (apps toggle `IsPassword`, which also changes the keyboard and autofill) |
| Autofill | `AutofillHint`: iOS's text content type; Android's autofill framework sees a surface's drawn fields as virtual `EditText`s (hints, value, input type, placeholder), so password managers fill them and save what was typed. Call `SkUiAutofill.Commit()` when the form is submitted (`Cancel()` when it is refused): Android then offers to save. In a Shell app on Android, a flyout or tab root page sits in a `ViewPager2` that hides it from autofill (MAUI's `Entry` too): put the sign-in form on a pushed page |
| Device verification | Physical Android and iOS devices, Mac Catalyst, the Windows touch keyboard and IMEs; Android autofill with Samsung Pass on a Galaxy S9 (offered on the drawn fields, save offered on `Commit`); CJK and Korean composition, dictation and the other password managers still to be checked ([Testing.md](../design/Testing.md#input-method-composition-cjk-korean)) |

## Related

[`SkUiEditor`](SkUiEditor.md) · [`SkUiSearchBar`](SkUiSearchBar.md) · [`SkUiStepper`](SkUiStepper.md) · [`SkUiMauiContentView`](SkUiMauiContentView.md) (a hosted native `Entry`, for native-only needs) · [TextInput.md](../design/TextInput.md) · Gallery: `EntryDemoPage`
