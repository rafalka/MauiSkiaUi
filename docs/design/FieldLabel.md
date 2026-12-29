# Floating label and character counter

**Goal:** a label that sits in an empty field and moves up when the user types there, and a count of the characters under the field, on both layers. Step B1 of [1.22](Roadmap.md).

**Status:** built on 15 December 2026 and shipped in 1.22.0. What is not checked on a device yet is in [Checks](#checks).

Without it a field has a `Placeholder`, which goes away with the first character, so a filled form no longer says what each field is. Apps add an `SkUiLabel` above each field and a counter label below it, and connect them by hand.

## Behavior

### Label

- `Label` is a text of its own; it does not replace `Placeholder`. Empty and unfocused, the label is drawn where the value would be, at the value's size, and the placeholder is hidden. Focused or with text, the label moves up at 0.75 of that size, and an empty field shows its placeholder under it ("Phone" above "+41 …").
- `LabelMode`: `Auto` (the above) or `Always` (the label stays up).
- **Where it goes depends on the field's style:**

| Style | Raised label |
| --- | --- |
| `Outline` | On the top border, which opens around it. At the field's start padding, also when a leading view pushes the text in |
| `Filled`, `Underline`, `TextBox`, `None`, and `Outline` with `BorderWidth="0"` (no line to sit on) | Inside the field, on a line above the value, at the value's start |

- **The field does not change height** when the label moves: the raised label's room is always measured. An outlined field gets half a label line above its border, inside the node's bounds, so no parent clips it. The other styles get one label line above the value.
- **Color:** the muted color; the accent color while focused; the error color with `HasError`. `LabelColor` replaces the first two. Dimmed when disabled.
- One line, truncated at its end. It follows the system text size, mirrors in right-to-left, and moves without animation under Reduce Motion.
- In an editor it rests on the first line; scrolled text never runs under the raised label.

### Counter

- `ShowsCharacterCount` draws the count at the end of the line under the field, where `HelperText` and `ErrorText` are: "12", or "12 / 100" with a `MaxLength`. The message wraps beside it. Without a message the line holds the counter alone.
- It has the message's font and color, so it turns to the error color with `HasError`.
- **It counts what `MaxLength` counts**, UTF-16 units, so the field stops accepting text exactly at "100 / 100". One emoji counts as two or more. Flutter counts whole characters, but its `maxLength` does too; a counter that disagrees with the limit looks broken.
- The room is measured for the widest count ("100 / 100"; three digits without a limit), so typing does not re-wrap the message.
- The message always makes room for the counter. In a field under about 120 DIPs wide little is left for it, and it wraps at a few letters: leave one of the two out there.
- "7 / 20" keeps this order in a right-to-left field, as Material's; a translated format with right-to-left words runs right to left.

### Screen readers

- The label is the field's name; without one the placeholder is. The placeholder is then read as a hint while it shows. `SemanticProperties.Description` still wins over both.
- The count is read after the message ("12 of 100 characters"). It is not announced on each key, only once when the limit is reached.

## API

On `SkUiEntry` and `SkUiEditor` and their Core twins (`Set*`), so the numeric entries and the autocomplete have it too. The autocomplete's sheet copies them to its own field.

| Property | Type, default |
| --- | --- |
| `Label` | `string?`, `null` (no label, no cost) |
| `LabelMode` | `SkUiFieldLabelMode`: `Auto`, `Always` |
| `LabelColor` | `Color?`, `null` |
| `ShowsCharacterCount` | `bool`, `false` |

`SkUiSearchBar` gets neither: its pill has no border or line to carry a label.

Look: `TextFieldLabelScale` (0.75), `TextFieldLabelPadding` (the field's padding when the label is inside it; the Material 3 look needs a smaller one than its 19.8 to stay at 56 high), a `FieldLabel` transition (150 ms, as `FieldFocus`), and the border's opening in `SkUiTextFieldPaint.LabelGap`. An app's own `TextFieldPainter` that draws an outline must leave that gap open, or the line runs through the label; fields without a label are not affected.

Texts: the count's format and its two screen reader texts in `SkUiStrings`.

MAUI has neither feature, so nothing changes for its API. The migration docs get a line for component libraries' input layouts (`Hint` → `Label`).

## How it is built

- **Geometry.** Everything in the field is already placed from `Area` and `Inset` in `SkUiTextFieldModel`. The outlined label moves the top of `Area` down; the inside label adds to `Inset`'s top. The text box, adornments, buttons, hit-testing and caret follow. A fixed height too small for both keeps the value's line and lets the label take what is left.
- **Drawing.** One `SkUiTextLayout` at the value's size, made when a label is first set, drawn under a canvas scale and offset between the two places. The field records again on each frame of the move, as for its focus highlight.
- **Style.** Only the look resolves `Default`, so the look says where a style's label goes (`GetTextFieldLabelPlacement`).
- **Counter.** Part of the message band (`MessageHeight`, `DrawMessage`), which also exists without a message.

## Decisions

Agreed on 15 December 2026, all as proposed.

1. **A separate `Label`, or let the placeholder float** (Avalonia's `UseFloatingPlaceholder`)? Proposed: separate. An example of the format and the field's name are two texts, and screen readers need the name after the placeholder has gone. The cost is a second property when an app has only one text.
2. **An outlined field's label takes room above the border** (about 6 DIPs, as Material's Android library), or hangs outside the bounds (as Flutter)? Proposed: takes room. Nothing clips it and it cannot cover what is above. The cost: next to a field without a label, the two borders do not line up at the top.
3. **Pickers later, or now?** A form that mixes entries and pickers looks uneven until pickers have labels too. They have their own field model and a `Title` that acts as the placeholder. Proposed: later, as its own step, with the same property names.
4. **No soft limit for now.** Material can count past a limit and turn red instead of refusing text. Here `MaxLength` refuses, and an app that wants a soft limit sets `HasError` itself, without the "/ 100". Proposed: leave it out until someone asks.

## Checks

Headless (`FieldLabelTests`): the height unchanged as the label moves, and the placement, for each look and style; right-to-left, a leading view, an editor, split number buttons, a height too small, the border's opening; a press on the raised label; semantics on both the shared tree and Android's hint; the count at the limit, with emoji, without a message and while typing to the limit.

On devices: a labeled form on Mac Catalyst at rest, with a label always up, and with a filled and an outlined field focused (15 December 2026). In the 1.22 device pass: the label's motion, the border's opening, right to left and large text on a Galaxy S9, an iPhone 8 and the Mac, dark on the Mac, and VoiceOver on the Mac. Open: dark on the phones and TalkBack ([verification backlog](Roadmap.md#verification-backlog)), and Windows with Narrator.
