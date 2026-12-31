# SkUiExpander

A header that shows or hides its content when tapped. FAQ answers, settings groups, details rows, nested menus.

**MAUI counterpart:** Community Toolkit `Expander` (`mct:Expander`). Its XAML ports by changing the prefix, with drawn views as `Header` and `Content`. Beyond the toolkit: `ContentTemplate`, `LazyContentExpansion` and an expand / collapse animation (`AnimationLength`, `AnimationEasing`).

## How it works

- **Header and content.** `Header` is always shown. `Content` shows while `IsExpanded` is `true`, below the header (`Direction="Down"`, the default) or above it (`Up`). Both are drawn views; put native views (Entry, WebView) in an [`SkUiMauiContentView`](SkUiMauiContentView.md).
- **Tapping the header toggles `IsExpanded`.** Tappable views inside the header (a button) keep their own taps. The header activates with Space / Enter from the keyboard. For screen readers it is a button that is expanded or collapsed, in the platform's own terms since 1.23 (TalkBack's expand and collapse actions, Narrator's ExpandCollapse pattern, VoiceOver's expanded status from iOS and Mac Catalyst 18), so the words are the screen reader's. Before iOS 18 VoiceOver, and an old TalkBack (Samsung's on Android 10), read `SkUiStrings.ExpandedStateText` / `CollapsedStateText` ([Accessibility.md](../design/Accessibility.md#expanded-and-collapsed-123)). `IsExpanded` binds two-way by default, so a bound model sees header taps. (The toolkit's default is one-way, which a header tap would break.)
- **Change notifications.** Each change of `IsExpanded` runs `Command` with `CommandParameter`, then raises `ExpandedChanged` (`SkUiExpandedChangedEventArgs.IsExpanded`), at the change and not when an animation ends. This is the toolkit's order. As in the toolkit, `CanExecute` is checked at each change and only decides whether the command runs: a command that cannot execute does not stop the header from toggling (unlike a button, the expander does not disable itself; bind `IsEnabled` for that). `ExpandedChanged` is raised even when the command throws, so the app always learns of the change.
- **Layout.** As the toolkit's two `Auto` grid rows: the header and the content are measured with an unbounded height, the width is the wider of the two, and extra height goes to the end. `Padding` insets both. The expander does not clip its children (`ClipToBounds` is `false`, as for content views), so shadows and press effects may overflow.
- **Content templates.** `ContentTemplate` (a `DataTemplate` or `DataTemplateSelector` of drawn views) creates `Content` when it is not set. It runs once the expander is in a tree, or with `LazyContentExpansion` when the expander first expands. A selector picks again when the binding context changes, and a new template replaces the content.
- **`LazyContentExpansion`.**
  - `false` (default): the content is in the tree from the start (bindings resolve, the template runs) and only hidden while collapsed. Hidden content is not measured, drawn or hit-tested, its views report `IsShown = false`, and hosted native views are hidden.
  - `true`: the content is in the tree only while expanded. It is added when the expander expands, a template running the first time, and removed when it has collapsed, so collapsed content binds, loads and draws nothing. Template content is kept for the next expand. Turning it on while collapsed removes the content at once.

### Animation

- `AnimationLength` (milliseconds, default `0` = none) animates every change of `IsExpanded`.
- **The content grows from the header's side.** It is scaled vertically, anchored at its top for `Down` and its bottom for `Up`, while the expander's height follows it. The views around the expander (the rest of a stack, a scroll view's extent) move along.
- **`AnimationEasing`** (default `CubicInOut`; `null` is linear; XAML takes MAUI's easing names, `AnimationEasing="SpringOut"`) shapes both directions. Easings that overshoot (`SpringOut`, `SpringIn`) stretch the content past its size for a moment; the content never shows less than nothing (no flipped content, the height never drops below the header's).
- **`IsExpanded` changes at once and the content follows.** A change while it animates reverses from where it is, taking the remaining part of the length. `IsAnimating` is `true` meanwhile (observable: it raises `PropertyChanged`). When a collapse ends, the content is hidden (or removed when lazy).
- **Where it runs.** The height is laid out again on every frame on the UI thread, while the scale is composite-time. The surface lays itself out in place before each frame; the native page is asked to lay out only when the surface's own size changes (an expander that is a surface of its own, sized to its content in a MAUI layout, so the native views around it can move), or once when the surface's last measure was at its own size on an axis (iOS measures a surface inside a MAUI `ScrollView` again at its current bounds): only the native layout knows whether that is a real limit or room to grow. Each frame re-records only the views whose size changed (the expander, and ancestors that size to their content, such as a scroller's stack); its content, the views that only move and the shadows of ancestors are not recorded again.
- **When it does not animate:** before the expander is first drawn, while the system reduces motion ([`SkUiMotion`](../design/Architecture.md#animation)), or with a length of 0. The change then applies at once.
- **Native content.** Hosted native views cannot be scaled: while the expander animates they are clipped to it, so they are revealed rather than grown.
- The content's own `ScaleY` / `AnchorY` are never touched; the scale is applied to an internal host around it.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`expander.SetHeader(h).SetIsExpanded(true)`). Getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena. See [EventMechanism.md](../design/EventMechanism.md).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).

## How to use

```xml
<sk:SkUiExpander IsExpanded="{Binding ShowDetails}" AnimationLength="250" AnimationEasing="CubicOut" LazyContentExpansion="True">
  <sk:SkUiExpander.Header>
    <sk:SkUiLabel Text="Details" FontAttributes="Bold" />
  </sk:SkUiExpander.Header>
  <sk:SkUiExpander.ContentTemplate>
    <DataTemplate>
      <local:DetailsCard />
    </DataTemplate>
  </sk:SkUiExpander.ContentTemplate>
</sk:SkUiExpander>
```

From the toolkit, change `mct:Expander` to `sk:SkUiExpander` and the header and content views to drawn ones. `ExpandDirection` becomes `SkUiExpandDirection` and `ExpandedChangedEventArgs` becomes `SkUiExpandedChangedEventArgs`; XAML `Direction="Up"` stays as written. The toolkit's `HandleHeaderTapped` (a workaround for resizing rows of native list views) is not needed and does not exist.

## Key properties

| Property | Default | Notes |
| --- | --- | --- |
| `Header` | — | Drawn view; tapping it toggles `IsExpanded` |
| `Content` / `ContentTemplate` | — | Drawn view, or a template that creates it |
| `IsExpanded` | `false` | Two-way by default |
| `Direction` | `Down` | `Down`: content below the header; `Up`: above |
| `Command` / `CommandParameter` | — | Run on every change of `IsExpanded` |
| `LazyContentExpansion` | `false` | Content in the tree only while expanded |
| `AnimationLength` | `0` | Milliseconds; `0` shows and hides at once |
| `AnimationEasing` | `CubicInOut` | MAUI `Easing`; `null` is linear |
| `Padding` | `0` | Inset around header and content |
| `IsAnimating` | `false` | Expanding or collapsing (read-only) |
| `ExpandedChanged` (event) | — | After `Command`, at each change |

## Core layer

`SkUiCoreExpander` is the Core twin: `Header`, `Content`, `IsExpanded`, `Direction`, `Command` / `CommandParameter`, `ExpandedChanged`, `LazyContentExpansion`, `AnimationLength` / `AnimationEasing`, `Padding` and `IsAnimating`, with fluent `Set*`. It runs on the same rules: the content scaled from the header's side while the height follows on the UI clock, a change while it animates reversing from where it is, the header a button for screen readers and the keyboard, the content's own `ScaleY` / `AnchorY` never touched. Each frame re-records only the nodes whose size changed (the expander and ancestors that size to their content); its content and the containers around it are not recorded again.

```csharp
var section = new SkUiCoreExpander()
    .SetHeader(new SkUiCoreLabel().SetText("Details"))
    .SetContent(details)
    .SetAnimationLength(250);
section.ExpandedChanged += (_, args) => _ = chevron.AnimateAsync(SkUiAnimatableProperty.Rotation, args.IsExpanded ? 90 : 0, 250);
```

Not on Core: `ContentTemplate` (build the content in code; with `LazyContentExpansion` it is in the tree only while expanded) and hosted native views.

## Related

[SkUiAlternateContentView](SkUiAlternateContentView.md) (one of two contents) · [SkUiContentView](SkUiContentView.md) (content loaded when shown) · Gallery: `ExpanderDemoPage` (a header chevron that turns with the expander's length and easing), `ExpanderNestingDemoPage` (bordered expanders three levels deep in a scroll view) · `CoreExpanderDemoPage` (Core FAQ sections) · Tests: `ExpanderTests`, `ExpanderXamlTests`, `CoreExpanderTests`; leak scenarios `ExpanderToggled`, `CoreExpanderToggled`
