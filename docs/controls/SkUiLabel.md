# SkUiLabel

Drawn text with wrapping, truncation, fonts, alignment, padding and MAUI Label's text properties, spans with their own styles and tap recognizers (`FormattedText`), HTML text (`TextType="Html"`) with tappable links, text that shrinks or grows to fit, custom line breaking (shorter forms instead of an ellipsis) and optional rounded chrome for badges, chips and tags.

**MAUI counterpart:** [`Label`](https://learn.microsoft.com/dotnet/maui/user-interface/controls/label)

## How it works

Text is shaped with **HarfBuzz**: ligatures, kerning, Arabic joining, Indic reordering and mark placement. **Bidirectional** paragraphs (RTL and mixed LTR/RTL) are resolved with the Unicode bidi algorithm. **Font fallback** is per character, so a font that lacks a script or emoji falls back to a system font that has it. The primary font is always used where it has the glyph, including spaces and punctuation. Measure accounts for padding and the line-break mode.

Line breaking works on the shaped widths and never splits a grapheme. It breaks after spaces and hyphens, and between CJK ideographs and kana. A line may be up to 0.05 DIP wider than the width it is broken at and still fit, so text arranged at its measured width (less a rounding error of the layout's arithmetic) is never wrapped or truncated. Shaped lines are cached as text blobs per wrap width, so color and alignment changes don't re-shape. Passive by default: does not consume taps unless `Tapped` / `TappedCommand` is set.

**Rendering modes (`TextRendering`):**

| Mode | Behavior | Use for |
| --- | --- | --- |
| `Default` | Uses the global `SkUiTextOptions.DefaultRendering` (initially `Auto`) | Most labels |
| `Auto` | **Plain path** for text made only of Latin / digits / common punctuation that the font fully covers, in an LTR paragraph: shaped with HarfBuzz as one run, so it kerns as the platforms' text does, without the bidi, itemization and fallback lookups of full shaping (about the cost of the former unshaped path: [benchmarks](../design/Benchmarks.md)). Anything else is shaped in full | Most text |
| `Shaped` | Always shaped in full: bidi and font fallback even for plain Latin | Testing the full path |
| `Simple` | Never shapes: no kerning, bidi or font fallback (Skia's advances). Complex scripts render incorrectly and missing glyphs show as .notdef. Until 1.4 this was `Auto`'s path for plain Latin | Dense grids of plain text or numbers |

On the Apple looks, fonts with an optical size axis (the system font: 17 to 96) are drawn at the optical size of their point size, as CoreText draws them (`SkUiLook.AppliesOpticalSize`): large text gets the display design, about 11 % tighter at 28 pt than the text design. The Windows look does the same with Segoe UI Variable, at the optical size of the size in points (`SkUiLook.OpticalSizeScale`: 0.75 of an epx), as DirectWrite does.

A label measured at one width and drawn at a wider one reuses its lines when nothing had to wrap, so measure and draw cost one layout.

**Text properties (MAUI Label's):**

| Property | Behavior |
| --- | --- |
| `LineBreakMode` | `WordWrap` (default; buttons: `NoWrap`, as MAUI), `CharacterWrap`, `NoWrap`, head / middle / tail truncation. A `NoWrap` line wider than the label starts at the start side whatever the alignment, and is cut at the end, as native labels show it |
| `MaxLines` | The most lines drawn; `-1` (default) or `0`: no limit. Wrapped lines past it are dropped. With `TailTruncation` the text wraps and the last line ends with the ellipsis, as on MAUI; without `MaxLines`, tail truncation keeps one line per paragraph. Explicit newlines count as lines |
| `LineHeight` | Multiplier of the font's line spacing (`1.8`: 80 % more); `-1` (default) or `0`: the font's. The extra space is split above and below each line (CSS half-leading), so a single line stays centered in its taller box. The font's own line gap is placed the same way: half above the glyphs, half below |
| `CharacterSpacing` | DIPs added after each character (grapheme, or ligature), negative for tighter; measure, wrapping and truncation count it. Plain Latin text keeps the `Auto` fast path |
| `FontFeatures` | OpenType features the text is shaped with (`SkUiFontFeatures`, see [Font features](#font-features)): `[SkUiFontFeature.TabularFigures]` in code (digits of one width, for clocks and countdowns that must not jitter), `FontFeatures="tnum, -liga"` in XAML; `null` (default) or none: the font's. Part of the layout cache key; a font without a feature draws as before. Text with features is always shaped with HarfBuzz, also with `TextRendering="Simple"`. Spans take the label's unless they set `SkUiSpan.FontFeatures` (Core: `SkUiCoreSpan.FontFeatures`), which replaces it for the span. SkiaUi extension (1.18) |
| `TextDecorations` | `Underline`, `Strikethrough` or both, in the text color, at the font's positions (also under text in a fallback font; an underline stays inside the line), across each line's glyphs (all of its bidi runs). Paint-only: no re-layout |
| `TextTransform` | `Uppercase` / `Lowercase` (invariant culture, as MAUI) change the displayed text; `Text` keeps its value. `Default` / `None`: as written |

**Rounded chrome:** `CornerRadii` (per corner, MAUI's `CornerRadius` type as on [`SkUiBorder`](SkUiBorder.md)), `BorderColor` and `BorderWidth` shape the `Background` (solid or gradient) / `BackgroundColor` fill, drawn through `SkUiLook.DrawRoundedBox` like [`SkUiButton`](SkUiButton.md) (which inherits them). `CornerRadius` (an `int`, as on MAUI's `Button`) sets all four corners at once and reads the top-left one, rounded; use `CornerRadii` for fractional radii; whichever of the two is set last wins. A badge is a single label, without a wrapping [`SkUiBorder`](SkUiBorder.md), so it costs no extra layout node or picture. Radii larger than the label allows are scaled down, so a large uniform radius gives a pill. The border is drawn inside the bounds and `Padding` is not adjusted. With a radius, text is clipped to the rounded shape; hit bounds stay rectangular. A label with square corners and no border draws its background as before.

**Bold and italic:** `FontAttributes` picks the family's bold / italic face (system families, and fonts MAUI registered with CoreText on iOS / Mac Catalyst). A face that has none, such as a `ConfigureFonts` font with only a regular file, is drawn with synthetic bold (Skia's emboldened outlines) and a synthetic slant, as Android does. Font fallback keeps the style.

**Justify:** `HorizontalTextAlignment="Justify"` widens the spaces of each wrapped line so it fills the width; a paragraph's last line, and a line without spaces, stay at `Start`. Justified labels measure as wide as the width they are given. `VerticalTextAlignment="Justify"` spreads the lines over the label's height (a single line stays at the top); MAUI has no vertical justify.

**Direction:** effective `FlowDirection` RTL (explicit on the label or inherited from any ancestor) makes paragraphs RTL. `FlowDirection="LeftToRight"` forces LTR. The default (`MatchParent` under an LTR parent) lets the first strong character decide, like Android's `firstStrong`. `HorizontalTextAlignment` `Start` / `End` follow the resolved paragraph direction, so `Start` is the right edge for RTL text.

`Padding` swaps sides in an RTL layout: `Padding.Left` is then on the right, as on MAUI's Android and iOS labels since .NET 10 SR6, on both layers. Only the effective `FlowDirection` decides this, not the text: Hebrew text in an LTR layout, or a Core label's `TextDirection`, leaves the padding where it is. [Buttons](SkUiButton.md) and chips keep `Padding.Left` on the left, as MAUI's buttons do.


## Shrink to fit

`ShrinkToFit="True"` draws text that does not fit the label smaller, down to `MinimumFontScale` (default `0.5`: half the font size; more than 0, at most 1), as iOS's `adjustsFontSizeToFitWidth` and Android's auto-size do. `AllowsTightening="True"` first takes a little space from between the characters, and `GrowToFill="True"` makes text with room larger, up to `MaximumFontScale`. MAUI's Label has none of these.

```xml
<sk:SkUiLabel Text="{Binding Headline}" FontSize="24" LineBreakMode="TailTruncation"
              ShrinkToFit="True" MinimumFontScale="0.6" AllowsTightening="True" />

<!-- A number that fills its tile -->
<sk:SkUiLabel Text="{Binding Score}" LineBreakMode="NoWrap" WidthRequest="120" HeightRequest="80"
              GrowToFill="True" MaximumFontScale="4" ShrinkToFit="True" />
```

- **When it fits:** the text fits when nothing would be truncated or left past `MaxLines`, word wrap would break no word inside, no `NoWrap` line is wider than the label, and the lines are no taller than it. Words that wrap whole fit, so a wrapping label without a height limit keeps its size. `CharacterWrap` breaks words by design and does not shrink for them.
- **The order:** the largest text that fits, from the largest to the smallest: grown (with `GrowToFill`, down from `MaximumFontScale`), the text as set, tightened (with `AllowsTightening`), then shrunk (with `ShrinkToFit`, fully tightened, down to `MinimumFontScale`). Each property works alone: tightening without shrinking only keeps text from being truncated a little earlier; growing without shrinking never goes below the text as set.
- **Shrinking and growing** scale every font size and character spacing alike, also of spans and HTML, so formatted text keeps its proportions; line heights are multipliers and follow. Sizes are a quarter DIP of font size apart, so the text is less than that from the best size. Padding, the chrome and the label's own size properties do not scale.
- **Tightening** takes up to 0.05 em (5 % of each span's font size) from the space after each character, in 0.1 DIP steps, as little as fits, as iOS's `allowsDefaultTighteningForTruncation` and SwiftUI's `allowsTightening` do. `CharacterSpacing` stays as set when the text fits.
- **Text still too long** at the end of the order is drawn there (the minimum scale, fully tightened) and broken as `LineBreakMode` says (an ellipsis, wrapping, `MaxLines`). A custom `LineBreaker` gets the fitted text: fitting comes first, and the breaker shortens what still does not fit (whether the text fits is decided by the mode it falls back to, `context.LineBreakMode`).
- **Which space:** measuring fits the text to the space the label is offered (the width, and the height when it is limited: a `HeightRequest`, a fixed grid row), so the label asks for the fitted size. Drawing fits it to the slot it was arranged in: a label given less than it asked for shrinks further there. A label measured without a width limit (in a horizontal stack) has nothing to shrink for, and one that grows grows to the maximum there.
- **Growing needs a size to fill:** a width, and for wrapped text a height or `MaxLines`; without a height limit, wrapped text grows until a word no longer fits a line (Android's auto-size asks for a fixed size for the same reason). Growing measures the label larger, so it pushes its neighbours as a larger font would.
- **Scale and system text size:** both scales apply to the size as drawn, after `FontAutoScalingEnabled` and `SkUiLook.FontScale`.
- **Cost:** off by default and free when off. A fitted label lays its text out again only when its text, a text property or its space changes, and the fitted size is remembered for the measured and the arranged slot (measure and draw share one layout; a repaint needs none). Text that fits as set costs one layout. Fitted text is laid out at its own font size in a slot as much wider or narrower as it is scaled, and drawn with a canvas scale, so trials create no fonts and the trial that fits is the layout drawn; the paragraphs are shaped once per fit and reused by its trials. From how far one line overflows (or how much room it has) the size that fits is computed exactly: one line that shrinks costs two or three layouts, one that grows one; wrapped text a few more. In the headless benchmarks (`core-labels-fit`, `core-labels-grow`), 1,000 labels of which 750 shrink measure in about 11 ms instead of 4 ms, and 1,000 growing numbers in 1.7 ms instead of 1.2 ms.

### One size for a group

Labels and buttons that shrink to fit in a row (captions of a tab bar, a dialog's buttons) shrink each by its own text, so they end up at different sizes. Shared as their `FitGroup`, an `SkUiTextFitGroup` draws all of them at the smallest scale among them:

```xml
<ContentPage.Resources>
    <skui:SkUiTextFitGroup x:Key="Captions" />
</ContentPage.Resources>
<skui:SkUiButton Text="OK" ShrinkToFit="True" FitGroup="{StaticResource Captions}" />
<skui:SkUiButton Text="Save a copy as…" ShrinkToFit="True" FitGroup="{StaticResource Captions}" />
```

- **Who counts:** a member that shrinks (`ShrinkToFit`), is visible and laid out, and has text. Its own fit decides how it is measured and where its lines break; the group only draws it smaller. A label without `ShrinkToFit` neither counts nor follows, and one that grows (`GrowToFill`) or only tightens keeps its own fit.
- **When it changes:** a member's text, style, size or visibility. The group is settled after the frame's layout and before it records, so every member is drawn at the new scale in the same frame; the members record again and nothing is laid out again (fitted text is drawn with a canvas scale).
- **Lifetime:** the group holds its members weakly, so one in app resources keeps no page alive; a label the app lets go of leaves it by itself. Core: `SetFitGroup(group)`; one group may hold labels of both layers. MAUI has no counterpart.

`SkUiButton` inherits these properties (a title that does not fit gets tighter or smaller), and Core labels and buttons have them too (`SetShrinkToFit`, `SetMinimumFontScale`, `SetAllowsTightening`, `SetGrowToFill`, `SetMaximumFontScale`, `SetFitGroup`). The samples app shows a headline that tightens and shrinks, a year that grows, and a row of labels (Apollo 11's craft and landing site) shrinking each on its own next to one sharing a `FitGroup`, beside the custom breakers (**Controls › Text that fits**).

## Custom line breaking

`LineBreaker` (an `SkUiTextLineBreaker`) replaces `LineBreakMode` with your own code: it gets the text and the available width and returns the lines to draw. Use it when "..." is the wrong way to shorten text:

- **Shorter forms**, longest first: a number with fewer decimals, an abbreviation. `SkUiTextLineBreakers.FirstFit(context => forms)` draws the text as it is when it fits, else the first form that fits, else the last form broken by `LineBreakMode`.
- **Another ellipsis:** `SkUiTextLineBreakers.WithEllipsis("…")` or `" (more)"`, with the label's own `LineBreakMode` and `MaxLines`.
- **Anything else**, e.g. a context-aware ellipsis such as "Alice, Bob +2": a lambda over `SkUiTextLineBreakContext`.

The context (valid during the call):

| Member | |
| --- | --- |
| `Text` | The displayed text (after `TextTransform`) |
| `AvailableWidth` | Content width in DIPs (label width minus `Padding`); infinite when measured unconstrained. A label that shrinks or grows its text gives the width at the text's own size (the content width divided by the scale), and `Font` is at that size too: the breaker sees the text unscaled |
| `MaxLines`, `LineBreakMode` | The label's settings |
| `Font`, `Owner` | The primary `SKFont`; the label (`SkUiLabel` or `SkUiCoreLabel`), e.g. to read its `BindingContext` |
| `Measure(text)`, `Fits(text)` | One-line width as the label draws it: shaping, fallback fonts, character spacing |
| `Break()`, `Break(text, mode, ellipsis)` | The stock breaking, to fall back to or reuse |

Each returned string is one line, shaped as its own paragraph; lines past `MaxLines` are dropped. The breaker runs when the text, a text property or the width changes (stock modes reuse cached lines across widths; a custom breaker runs again at each new width). If it reads other state, call `InvalidateTextLayout()` when that changes. The stock instances (`SkUiTextLineBreakers.WordWrap`, …, `For(mode)`) are their `LineBreakMode`. Core labels take the same breakers (`SetLineBreaker`).

```csharp
// A distance that drops decimals before it is truncated: "384,400.12" → "384,400.1" → "384,400".
distance.LineBreaker = SkUiTextLineBreakers.FirstFit(_ =>
    Enumerable.Range(0, 3).Reverse().Select(decimals => km.ToString($"N{decimals}")));

// As many names as fit, then how many more: "Alice, Bob +2".
people.LineBreaker = context =>
{
    var names = context.Text.Split(", ");
    for (var shown = names.Length; shown > 0; shown--)
    {
        var candidate = string.Join(", ", names[..shown]) + (shown < names.Length ? $" +{names.Length - shown}" : "");
        if (context.Fits(candidate))
            return [candidate];
    }
    return context.Break(); // not even one name: the label's LineBreakMode
};
```

The samples app shows these side by side (**Controls › Text that fits**).

## Font features

`FontFeatures` turns OpenType features of the font on or off (1.18). The value is an immutable `SkUiFontFeatures` list of
`SkUiFontFeature`s, applied in order (a later setting of a tag wins):

```csharp
clock.FontFeatures = [SkUiFontFeature.TabularFigures];                  // digits of one width: no jitter as it ticks
title.FontFeatures = [SkUiFontFeature.StandardLigatures.Disabled, SkUiFontFeature.StylisticSet(1)];
code.FontFeatures = [SkUiFontFeature.SlashedZero, new SkUiFontFeature("salt", 2)]; // any registered tag, an alternate
price.SetFontFeatures(SkUiFontFeatures.Parse("tnum, -liga"));           // the text form, as in XAML
```

```xml
<skui:SkUiLabel FontFeatures="tnum, -liga" />
<Span Text="Caps" skui:SkUiSpan.FontFeatures="smcp, c2sc" />
```

- **Names:** `SkUiFontFeature` has members for the common features (`Kerning`, `StandardLigatures`, `ContextualAlternates`,
  `DiscretionaryLigatures`, `TabularFigures`, `ProportionalFigures`, `OldstyleFigures`, `LiningFigures`, `SlashedZero`,
  `Fractions`, `Ordinals`, `Superscript`, `Subscript`, `SmallCaps`, `CapitalsToSmallCaps`, `CaseSensitiveForms`,
  `StylisticAlternates`, `Swash`), `StylisticSet(1–20)` and `CharacterVariant(1–99)`; `.Disabled` turns one off,
  `.WithValue(n)` picks an alternate. Other tags: `new SkUiFontFeature(tag, value)`, `Enable(tag)`, `Disable(tag)`
  ([registry](https://learn.microsoft.com/typography/opentype/spec/featurelist)). The tag is checked when it is written: four
  ASCII letters or digits, as registered tags are.
- **Text form:** CSS's `font-feature-settings` as HarfBuzz reads it (`"tnum"`, `"-liga"`, `"salt=2"`, `"kern off"`), comma
  separated: XAML and style setters (a type converter), `SkUiFontFeatures.Parse` / `TryParse`, and `ToString()` back. Ranges
  (`"liga[3:5]"`) are not taken: give that text a span. MAUI's bindings do not run type converters, so a view model binds an
  `SkUiFontFeatures`, not text.
- **What a feature is:** `SkUiFontFeature.Describe("tnum")` (or `feature.Info`) gives a short name ("Tabular figures"), a
  one-sentence description and whether text has it by default (`SkUiFontFeatureDefault`: `Off`; `On`, as kerning and
  ligatures, which a list turns off; `Required`, applied by the shaper for a script or layout, or of no use to horizontal text, as vertical forms). `SkUiFontFeature.Known` lists every
  registered feature: with `SupportedBy`, enough for a feature picker (the demo's label page has one).
- **What a font has:** `SkUiFontFeatures.SupportedBy("OpenSansRegular")` lists the tags of the font's substitution and
  positioning tables, sorted. A feature the font lacks draws nothing different; text that falls back to another font (another
  script, emoji) gets that font's features. Fonts with only Apple's AAT tables (some system fonts) list none.
- `null` or an empty list: the font's defaults. A span's own list replaces the label's for the span (an empty one, `[]` or
  `skui:SkUiSpan.FontFeatures=""`: the font's defaults). Text with features is always shaped with HarfBuzz, also with `TextRendering="Simple"`.

## Formatted text (spans)

`FormattedText` takes MAUI's own `FormattedString` and `Span`s, so MAUI XAML ports by changing the label's prefix only:

```xml
<sk:SkUiLabel LineBreakMode="WordWrap">
    <sk:SkUiLabel.FormattedText>
        <FormattedString>
            <Span Text="Red Bold, " TextColor="Red" FontAttributes="Bold" />
            <Span Text="here" TextColor="Blue" TextDecorations="Underline">
                <Span.GestureRecognizers>
                    <TapGestureRecognizer Command="{Binding TapCommand}" CommandParameter="https://learn.microsoft.com/dotnet/maui/" />
                </Span.GestureRecognizers>
            </Span>
            <Span Text=" italic small." FontAttributes="Italic" FontSize="12" />
        </FormattedString>
    </sk:SkUiLabel.FormattedText>
</sk:SkUiLabel>
```

- **One paragraph:** the spans' text is shaped, wrapped, truncated and aligned as one text. Bidi levels are resolved across span boundaries, so RTL and mixed text reorder as in a plain label; each span falls back from its own font for characters it lacks. Newlines inside spans start paragraphs.
- **Per span:** `FontFamily`, `FontSize`, `FontAttributes`, `TextColor`, `BackgroundColor` (behind the span's glyphs, from the font's ascent to its descent), `TextDecorations` (in the span's color, at its font's positions, also under text in a fallback font), `CharacterSpacing`, `LineHeight` and `TextTransform`. As on MAUI, what a span does not set is the label's: its font, size, attributes, color, decorations, spacing, line height (a span's `LineHeight` of -1) and transform (a span's `Default`). Span `Style`s and bindings work: the label parents the formatted string and hands it its binding context.
- **Line heights:** a line is as tall as its tallest span; each span's line height adds its extra space above and below that span's glyphs, as with a plain label.
- **Label settings:** `LineBreakMode`, `MaxLines`, alignment (also `Justify`), padding, direction and the rounded chrome apply. Truncation keeps the spans' styles; the ellipsis takes the style of the text it replaces. `LineBreaker` and `TextRendering` do not apply: spans are always shaped with HarfBuzz.
- **Taps:** a span's `TapGestureRecognizer`s run when that span is tapped: the command (when it can execute), then `Tapped` with the label as the sender and `GetPosition(label)` in the label's coordinates. `NumberOfTapsRequired` 1 and 2 work (primary button). A press on a tappable span takes the tap from the label's own `Tapped` and from its ancestors; a press beside it (other spans, empty space) leaves them as they are. A tap counts when it is released on the span it was pressed on. `SpanAt(point)` returns the span drawn at a point. MAUI raises a recognizer's `Tapped` only from an internal method, which SkiaUi calls through an `UnsafeAccessor` (trimming- and Native-AOT-safe): if a future MAUI renames it, `Command` still runs but `Tapped` does not fire, so prefer commands; the headless tests check it against the pinned MAUI version. A span is hit on its glyph advances on its line (as MAUI), not on a wider target.
- **Links for screen readers (1.22):** each tappable span is a link a screen reader can find and activate, after the label's text. A link whose words have different styles is several spans: give them the same `SkUiSpan.LinkTarget` (`SkUiCoreSpan.LinkTarget`) and they are one. `SemanticProperties.Description` on a span (`SkUiCoreSpan.SemanticDescription`) is read instead of its text, for an icon or a "here". An icon without a text needs one, or a link target: a link with nothing to read is no element. A label of icons only is read by its links' names. Inside a tappable card or a selectable list item the links are not separate: offer them there as [custom actions](../design/Accessibility.md#custom-actions-122).
- **Press feedback:** while a press holds a tappable span (or an HTML link), the label draws the look's highlight behind it, over its background: `SkUiLook.DrawSpanPressHighlight` with one box per line the span runs on (a wrapped span has several; right to left, where it is drawn). A link made of several spans side by side with one target (`SkUiSpan.LinkTarget`, or an HTML link with mixed styles) is highlighted whole, on either side of the pressed span up to one with `ShowsPressEffect="False"`. The default look fills them, a little larger and rounded, in the span's text color at a fifth of its opacity, which shows on light and dark backgrounds; `SpanPressHighlightPainter` or a look override draws something else. It shows once the press is the label's (at once when nothing else competes, after `PressDelay` inside a scroll view) and goes on release or cancel. Only the label records again. `skui:SkUiSpan.ShowsPressEffect="False"` on a span turns it off (Core: `SkUiCoreSpan.ShowsPressEffect`); MAUI's native labels show no press feedback on spans.
- **Links by keyboard (1.22):** Tab reaches each link that shows (tappable spans, HTML links), after the label itself when it has a tap of its own; the look's focus ring is drawn around each line of the focused link, Enter opens it and Space scrolls. `IsTabStop="False"` on the label keeps its links out of Tab, `TabIndex` places them. Details: [Accessibility.md](../design/Accessibility.md#links-by-keyboard-122).
- **Text and FormattedText:** setting `Text` clears `FormattedText`, and setting `FormattedText` clears `Text`, as on MAUI's Label.
- **Updates:** adding, removing or changing spans updates the label. A change that only repaints (colors, backgrounds, decorations) keeps the shaped lines; the rest lays the text out again.

Core labels take `SkUiCoreSpan`s with the same rules (`SetSpans`, `AddSpan`, a span's `Tapped` event); see [SkUiCore.md](SkUiCore.md#text-and-spans).

## Baseline shift

A span can sit above or below the line's baseline: a fraction of its font size, positive up, and the line grows to hold it. `<sup>` and `<sub>` in HTML text use it (`SkUiSpan.SuperscriptShift`, `SkUiSpan.SubscriptShift`).

```csharp
var core = new SkUiCoreSpan("2").SetFontSize(11).SetBaselineShift(SkUiSpan.SuperscriptShift);

var span = new Span { Text = "2", FontSize = 11 };
SkUiSpan.SetBaselineShift(span, SkUiSpan.SuperscriptShift);
```

```xml
<Span Text="2" FontSize="11" sk:SkUiSpan.BaselineShift="0.45" />
```

## Inline objects

A span can draw something in the line instead of its text: `SkUiInlineObject` has a fixed width and height, a baseline, and a callback that draws it. It wraps, aligns and takes taps as a word of its size, and follows the line's bidi order. The span's `Text` stays what screen readers read.

```csharp
var formula = new SkUiInlineObject(width: 40, height: 18, baseline: 14, canvas => DrawFormula(canvas));
label.SetSpans(new SkUiCoreSpan("Area: "), new SkUiCoreSpan("pi r squared").SetInlineObject(formula));

// A node, drawn at the size it measures to now. It has no parent and takes no input of its own: use the span's Tapped.
var box = new SkUiCoreBox().SetColor(Colors.Red);
box.SetWidth(12);
box.SetHeight(12);
var inline = SkUiInlineObject.FromNode(box);
```

On MAUI's spans it is the attached `SkUiSpan.InlineObject`. The callback runs while the label records, on the UI thread, so what it draws is part of the label's picture. Its size is fixed: to change it, set a new object. To redraw it, call `InvalidatePaint` on the label. Text without an inline object pays only a comparison per character, as it is laid out. A span's text is read for screen readers as drawn: its `TextTransform` applies, except to the span of an object. An object from `FromNode` lets go of what its node drew when its label does.

## HTML text

`TextType="Html"` (MAUI's) draws `Text` as HTML. SkiaUi parses the markup itself (`SkUiHtml`, no dependency) into styled runs drawn like spans, so the result is the same on every platform and does not need the platform's HTML importer (MAUI uses Android's `Html.fromHtml`, WebKit on iOS / Mac Catalyst and its own XHTML reader on Windows, which differ).

```xml
<sk:SkUiLabel TextType="Html" LinkTappedCommand="{Binding OpenCommand}">
    <![CDATA[
    <h3>Release notes</h3>
    <p>Now with <b>bold</b>, <span style="color:red">color</span> and <a href="https://learn.microsoft.com/dotnet/maui/">a link</a>.</p>
    <ul><li>One</li><li>Two</li></ul>
    ]]>
</sk:SkUiLabel>
```

| Markup | Drawn as |
| --- | --- |
| `b`, `strong` / `i`, `em`, `cite`, `dfn` | Bold / italic (added to the label's `FontAttributes`) |
| `u`, `ins` / `s`, `strike`, `del` | Underline / strikethrough |
| `h1`–`h6` | Bold paragraph, 1.5× … 1× the label's size |
| `big`, `small`, `sub`, `sup` | 1.25×, 0.8×, 0.7×, 0.7×; `sub` and `sup` sit below and above the baseline, and nested ones add up |
| `tt`, `code`, `kbd`, `pre` | The platform's monospace font; `pre` keeps whitespace and line breaks |
| `font color face size` | Color, family, HTML size 1–7 (or `+1` / `-1`) |
| `style="…"` on any element | `color`, `background-color`, `font-size` (px, pt, em, %, keywords), `font-weight`, `font-style`, `font-family`, `text-decoration` |
| `p`, `div`, `blockquote`, `br`, `hr` | Paragraphs (one line break between blocks, none at the edges) and line breaks |
| `ul`, `ol`, `li` | "• " bullets, "1. " numbers, nested lists indented |
| `a href` | Link: accent color, underline, tappable |
| `img`, `script`, `style`, comments | Not shown; other tags show their content |

- Whitespace collapses as in HTML and entities are decoded (`&amp;`, `&nbsp;`, `&#x1F600;`). Broken markup (unclosed, stray or misnested tags) is read leniently and never throws.
- The label's font, size, attributes, color, decorations, character spacing, line height, alignment, `LineBreakMode`, `MaxLines`, padding and chrome are the defaults the markup overrides. `TextTransform`, `LineBreaker` and `TextRendering` do not apply. `FormattedText` wins over `TextType`, as on MAUI.
- **Links:** a tap on an `<a href>` raises `LinkTapped` (`Href`, `Position`) and runs `LinkTappedCommand` with the href; nothing opens by itself (MAUI's HTML labels do not make links tappable at all). `LinkAt(point)` returns the href at a point. A press on a link takes the tap from the label and its ancestors.
- To change the result, convert it to spans yourself: `SkUiHtml.ToFormattedString(html, fontSize, href => …)` (MAUI spans, links with tap recognizers) or `SkUiHtml.ToCoreSpans(...)`.
- Core labels: `SetTextType(TextType.Html)` and the `LinkTapped` event.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

```xml
<sk:SkUiLabel Text="Oceans cover about 71 percent of Earth."
              FontSize="17" TextColor="#202A2C"
              LineBreakMode="WordWrap" Padding="0,8" />
```

```csharp
label.SetText("Hello").SetFontFamily("OpenSansRegular").SetFontSize(20);
```

Two lines with an ellipsis, spaced and underlined (MAUI's markup, prefix changed):

```xml
<sk:SkUiLabel Text="{Binding Description}" LineBreakMode="TailTruncation" MaxLines="2"
              LineHeight="1.2" CharacterSpacing="0.5" TextDecorations="Underline" TextTransform="Uppercase" />
```

A badge:

```xml
<sk:SkUiLabel Text="12" FontSize="12" TextColor="White" BackgroundColor="#C62828"
              CornerRadius="100" Padding="8,2" HorizontalOptions="Start" />
```

A tab with rounded top corners (`CornerRadii` order: top-left, top-right, bottom-left, bottom-right):

```xml
<sk:SkUiLabel Text="Details" BackgroundColor="#E0F2F1" CornerRadii="12,12,0,0" Padding="16,8" />
```

Fonts registered with MAUI's `ConfigureFonts` (`fonts.AddFont("file.ttf", "Alias")`, as `MauiFont` items or embedded resources) work by their alias, on every platform. On iOS and Mac Catalyst a font's PostScript name works too (`AvertaPE-Medium` for a font added as `AvertaPEMedium`), as on MAUI's native controls there, which look up a family that is no alias with `UIFont.FromName`; Android and Windows need the alias, as MAUI does. `SkUiFonts.Register(alias, openStream)` registers a font for drawn text only, or overrides one.

## Key properties

`Text`, `FormattedText`, `TextType`, `LinkTappedCommand`, `TextColor`, `FontSize`, `FontAutoScalingEnabled`, `ShrinkToFit`, `MinimumFontScale`, `FitGroup`, `AllowsTightening`, `GrowToFill`, `MaximumFontScale`, `FontFamily`, `FontAttributes`, `LineBreakMode`, `MaxLines`, `LineHeight`, `CharacterSpacing`, `FontFeatures`, `TextDecorations`, `TextTransform`, `LineBreaker`, `HorizontalTextAlignment`, `VerticalTextAlignment`, `TextRendering`, `Padding`, `CornerRadii`, `CornerRadius`, `BorderColor`, `BorderWidth` (+ matching `Set*` setters); `InvalidateTextLayout()`, `SpanAt(point)`, `LinkAt(point)`; `LinkTapped`.

## Differences from MAUI Label

| Topic | SkiaUi |
| --- | --- |
| Spans (`FormattedText`) | Supported, with span tap recognizers. Spans ignore `LineBreaker` and `TextRendering` (always shaped). Only `TapGestureRecognizer` on spans (as MAUI); `TappedEventArgs.GetPosition` answers for the label only |
| HTML (`TextType="Html"`) | Parsed by SkiaUi (the Android tag subset, plus inline `style`), the same on every platform; links are tappable (`LinkTapped`); no images or block indents |
| `<sk:SkUiLabel>text</sk:SkUiLabel>` | `Text` is the content property, as on MAUI |
| Span decorations | A span without its own `TextDecorations` takes the label's (as MAUI on Android; iOS draws none) |
| `HorizontalTextAlignment="Justify"` | Justified on every platform (MAUI's Android Label ignores it) |
| `FontAttributes` without a bold / italic face | Synthetic bold and slant on every platform (MAUI synthesizes on Android only) |
| `CharacterSpacing` | DIPs at every font size (as iOS); Android and Windows scale MAUI's value with the font size (1/16 em), so they match at 16 DIPs |
| `LineHeight` | Extra space split above and below each line (iOS adds it above, Android below) |
| `MaxLines` with `HeadTruncation` / `MiddleTruncation` / `NoWrap` | One line per paragraph, then at most `MaxLines` lines (MAUI shows a single line) |
| Custom line breaking | `LineBreaker` (MAUI has none) |
| Text that fits | `ShrinkToFit` / `MinimumFontScale`, `FitGroup`, `AllowsTightening`, `GrowToFill` / `MaximumFontScale` (MAUI has none) |
| Bidi / complex scripts | Supported (HarfBuzz + UAX #9 implicit levels). Explicit embedding / isolate control characters (LRE…PDI) are treated as neutral; LRM / RLM / ALM work |
| Fallback fonts | Chosen by Skia's font manager per character; may differ from the native text stack's choice (e.g. a different Hebrew face on iOS) |
| Selection / copy | Not supported |
| Fonts | System names, `ConfigureFonts` aliases (on iOS / Mac Catalyst also PostScript names) or `SkUiFonts.Register`, through SkiaUi's text engine (not MAUI's font manager) |
| System text size | Followed as MAUI's (`FontAutoScalingEnabled`, default `true`; spans and HTML sizes too): Android's font scale (non-linear on Android 14+), Dynamic Type, Windows text scaling (applied linearly); `SkUiLook.FontScale` prescales all text app-wide, also with auto scaling off |
| Accessibility | Read as text (its `Text`, the spans' or the HTML's text); a heading with `SemanticProperties.HeadingLevel`; its links (tappable spans, HTML links) follow as elements of their own ([links in text](../design/Accessibility.md#links-in-text-122)) |
| Gestures | Opt-in `Tapped` / `TappedCommand` only |
| Rounded background / border | Built in (`CornerRadii` / `CornerRadius`, `BorderColor`, `BorderWidth`); MAUI needs a `Border` around the label |

## Related

Gallery: `LabelDemoPage`
