# Core layer (`MauiSkiaUi.Core`)

Lightweight Skia nodes **without** MAUI `View` / `BindableObject` identity. Use them to compose complex controls or dense trees; place the tree in the MAUI-compatible surface via **`SkUiCoreHost`**.

**Contract:** [Requirements.md](../design/Requirements.md#core-layer-fr-c) (FR-C*: fluent / INPC / MVVM Toolkit, engines shared with SkUi\*); motivation and decisions: [CoreRequirements.md](../archive/CoreRequirements.md) (archived).

MAUI-compatible controls keep the existing names (`SkUiLabel`, `SkUiButton`, `SkUiAbsoluteLayout`, …).

## When to use which

| Layer | Types | Use for |
| --- | --- | --- |
| **MAUI-compatible** | `SkUiLabel`, `SkUiGrid`, … | XAML, styles, bindings, drop-in pages |
| **Core** | `SkUiCoreLabel`, `SkUiCoreAbsoluteLayout`, … | Building blocks inside custom controls; stress/dense lists |

## Types

| Type | Role |
| --- | --- |
| `ISkUiCoreNode` / `SkUiCoreNode` | Measure / arrange / paint / touch; fluent `Set*`; `INotifyPropertyChanged`; `PaintBackground`/`PaintOverlay` delegates + virtual `OnPaintContent`; `StartUpdating` / `EndUpdating`; `AnimationClock`; composite-time `Opacity` / `TranslationX/Y` / `Rotation` / `RotationX` / `RotationY` (1.19) / `Scale` / `ScaleX` / `ScaleY` (multiplied by `Scale`, as in MAUI) / `AnchorX` / `AnchorY` / `ClipToBounds` (transform-aware hit testing) and render-thread `AnimateAsync`; `Background` (`Paint`: solid or gradient), `Shadow` (`IShadow`) and `Clip` (`IShape`), see [Backgrounds, shadows and clips](#backgrounds-shadows-and-clips); semantic properties and keyboard focus ([below](#accessibility-and-keyboard)); `Tag` (any app object, never read by SkiaUi) |
| `SkUiCoreShadow` | Immutable drop shadow for `SetShadow`: `Paint` (or a `Color`), `Offset`, `Radius` (10), `Opacity` (1) |
| `SkUiCorePanel` | Multi-child base (attach, padding, paint, hit-test) |
| `SkUiCoreAttachedProperty<T>` | Typed per-child value a layout reads (grid row, absolute bounds, shrink factor); `node.GetValue` / `SetValue` / `ClearValue` / `IsSet`. See [Attached properties](#attached-properties) |
| `SkUiCoreAbsoluteLayout` | Absolute (+ optional proportional) layout; MAUI-compatible proportional X/Y and child alignment |
| `SkUiCoreAbsoluteLayoutFlags` | Same idea as MAUI `AbsoluteLayoutFlags` |
| `SkUiCoreVerticalStackLayout` / `SkUiCoreHorizontalStackLayout` / `SkUiCoreStackLayout` (`Orientation`, 1.19) | Stack layouts (owned algorithms; no MAUI managers); children align on the cross axis by `HorizontalAlignment` / `VerticalAlignment`, as MAUI's stacks (every Core container places nodes as MAUI's `ComputeFrame`, so Core and SkUi* frames match) |
| `SkUiCoreOverlayLayout` | Children share one slot (like `SkUiLayout`) |
| `SkUiCoreWrapLayout` | Children wrap onto new rows (`Spacing`, `RowSpacing`); same engine as `SkUiWrapLayout`, see [SkUiWrapLayout.md](SkUiWrapLayout.md) |
| `SkUiCoreTileLayout` | Equal tiles in as many columns as fit (`TileSize`, `MaximumRows`, an overflow tile); same engine as `SkUiTileLayout`, see [SkUiTileLayout.md](SkUiTileLayout.md) |
| `SkUiCoreHorizontalShrinkLayout` / `SkUiCoreVerticalShrinkLayout` | Stacks whose children with a shrink factor (`ShrinkProperty`: `None`, `Auto` or a number; e.g. `Add(child, SkUiShrinkFactor.Auto)`) shrink to fit; see [SkUiShrinkLayout.md](SkUiShrinkLayout.md) |
| `SkUiCoreGrid` | Auto / absolute / star grid + per-track min/max; see [SkUiCoreGrid.md](SkUiCoreGrid.md) |
| `SkUiCoreTable` | Grid + row/column/cell backgrounds and span-aware separators; see [SkUiCoreTable.md](SkUiCoreTable.md) |
| `SkUiCoreContentView` / `SkUiCoreBorder` | Single-child host; the border draws any `StrokeShape` (a Core shape or any MAUI Graphics `IShape`; without one a rectangle rounded by `CornerRadius`) with a `Paint` stroke, dashes, caps and joins, insets the content by the stroke and clips it to the shape ([SkUiBorder.md](SkUiBorder.md)) |
| `SkUiCoreLabel` / `SkUiCoreButton` | Text with the text properties of `SkUiLabel` (`FontAttributes`, `MaxLines`, `LineHeight`, `CharacterSpacing`, `TextDecorations`, `TextTransform`; wrap / truncate via `LineBreakMode` or a custom `LineBreaker`; text that shrinks, tightens or grows to fit; spans: `SkUiCoreSpan` via `SetSpans`) with optional rounded chrome (`FillColor`, or a `Background` paint which replaces it; per-corner `CornerRadii`, `SetCornerRadius(double)` to set all four, `BorderColor`, `BorderWidth`: badges without a wrapping border), and the rounded tap button (`ICommand`) built on it, with an optional image beside its text (`ImageSource`, `ContentLayout`, as [`SkUiButton`](SkUiButton.md#image-and-content-layout)) |
| `SkUiTextLineBreaker` / `SkUiTextLineBreakers` | Custom line breaking for labels on both layers, and the stock breakers ([SkUiLabel.md](SkUiLabel.md#custom-line-breaking)) |
| `SkUiCoreToggleControl` / `CheckBox` / `RadioButton` / `Switch` | Toggles: `CheckState` (Unchecked / Checked / Indeterminate), `IsChecked` view, `IsThreeState`; Switch `IsToggled` / `Toggled`; radio buttons only check on tap and do not group themselves: `SkUiCoreRadioButtons.Group(buttons, onChecked)` makes a list exclude each other (dispose to stop), `Uncheck(buttons)` and `node.UncheckRadioButtons(excluded, recursive)` uncheck them. A bare circle: compose labels and borders around it (`SkUiRadioButton` has MAUI's `Content`) |
| `SkUiCoreSlider` | Horizontal or vertical slider (`Minimum` / `Maximum` / `Value`, drag events, `SetThumbImageSource`) |
| `SkUiCoreStepper` | − and + buttons (`Minimum` / `Maximum` / `Value` / `Increment`, coerced as MAUI's), optionally showing the value, editable ([SkUiStepper.md](SkUiStepper.md)) |
| `SkUiCoreEntry` / `SkUiCoreEditor` / `SkUiCoreSearchBar` (on `SkUiCoreInputView`) | Drawn text fields on the engine of `SkUiEntry` / `SkUiEditor` / `SkUiSearchBar`: text, caret, selection, the platform's keyboard and input methods through the surface's proxy, `TextChanged`, `Completed` / `SearchButtonPressed`; `SetIsEnabled`, `SetIsReadOnly` ([SkUiEntry.md](SkUiEntry.md)) |
| `SkUiCoreNumericEntry` / `SkUiCoreNumericEntry<T>` (on `SkUiCoreNumericEntryBase`) | A numeric entry on the same engine as `SkUiNumericEntry`: `Value` (`T?`), range, increments, `Format` / `Culture`, − / + buttons in the field, `ValueChanged` ([SkUiNumericEntry.md](SkUiNumericEntry.md)) |
| `SkUiCoreProgressBar` | Determinate or indeterminate (render-thread) progress bar, `ProgressTo` |
| `SkUiCoreProgressRing` | Circular progress with a content node in the inner square, determinate or indeterminate (render-thread), `ProgressTo` (1.18; [SkUiProgressRing.md](SkUiProgressRing.md)) |
| `SkUiCoreStackedBar` | One bar of several parts, `SetSegments(SkUiBarValue...)`, `Maximum`, animated changes (1.18; [SkUiStackedBar.md](SkUiStackedBar.md)) |
| `SkUiCoreChip` / `SkUiCoreChipGroup` | Chips (kinds, selection, ×, badge) and groups from items, wrapping or in a scrolling row, `SelectedItem` / `SelectedItems` (1.18; [SkUiChip.md](SkUiChip.md)) |
| `SkUiCoreShape` / `Ellipse` / `Line` / `Rectangle` / `RoundRectangle` / `Path` / `Polygon` / `Polyline` | MAUI's shape model with MAUI Graphics types: `Fill` / `Stroke` paints (`SetFill(Color)`, gradients), `StrokeThickness`, dashes, `LineCap` / `LineJoin`, `SkUiCoreStretch` aspect; paths from `PathF` or markup ([SkUiShape.md](SkUiShape.md)) |
| `SkUiCoreBox` | BoxView twin: `Color` (else `Background`), per-corner `CornerRadius`, 40 × 40 unless sized |
| `SkUiCoreImage` / `SkUiCoreImageButton` | Image from an `SkUiImageSource` (`SetSource`, or `SetSourceFile` (`MauiImage` / raw asset / path), `SetSourceUri`, `SetSourceStream(open, cacheKey)`, `SetSourceFont`) or a decoded `SKImage` (`SetImage`), through the cache shared with SkUi* images; `SetImageColor`, `SetTransformations`, `SetDownsample`, `SetDownsampleToViewSize`, `SetFadeAnimation`, `SetCacheType`, `SetCacheKey`, `SetIsAnimationPlaying`, `SetLoadingPlaceholder` / `SetErrorPlaceholder`, `LoadingStarted` / `LoadingFinished` / `DownloadProgress` and `LoadingProgress` ([SkUiImage.md](SkUiImage.md)). The button adds tap/tint, `Pressed` / `Released`, `Padding`, `CornerRadii` clip (`SetCornerRadius(double)`), border. MAUI `ImageSource`s and strings convert implicitly ([below](#images-from-maui-sources)) |
| `SkUiCoreActivityIndicator` | Indeterminate spinner, rotated by the compositor on the render thread |
| `SkUiCoreScrollView` | Scroller on the shared scroll engine: offsets, render-thread fling / animated scroll, wheel (both axes), nesting with Core and SkUi* scrollers; viewport insets (`SetViewportInsets`); scroll bars (`SetHorizontalScrollBarVisibility`, `SetVerticalScrollBarVisibility`), overscroll (`SetOverscroll`) and its events (`Overscrolled`, `PullReleased`, `SetPullEdges`), snap points (`SetSnapPointsType`, `SetSnapPointsAlignment`), `ScrollToAsync(SkUiCoreNode, ScrollToPosition, bool)` / `GetScrollPositionForNode` ([SkUiScrollView.md](SkUiScrollView.md)) |
| `SkUiCoreSegmentedControl` | The segmented control on the shared segmented engine and look (1.17): `SkUiCoreSegment`s or `SetSegments(...)`, or `ItemsSource` with `ItemDisplay`; `SelectedIndex` / `SelectedItem`, `SegmentWidthMode`, colors, corner radius, font, `Command`, `SelectionChanged` ([SkUiSegmentedControl.md](SkUiSegmentedControl.md#core)) |
| `SkUiCoreTabView` | The tab view on the shared tab strip and carousel engine (1.17): `SkUiCoreTabItem`s (`Header`, `Icon`, `BadgeText`, a `Content` node or a `ContentFactory` called once) whose panes are created when first shown and kept; `SelectedIndex`, `TabStripPlacement`, `TabWidthMode`, `IndicatorStyle`, `IsSwipeEnabled`, colors, font, `SelectionChanged` ([SkUiTabView.md](SkUiTabView.md#core)) |
| `SkUiCoreCarouselView` | The carousel on the shared carousel engine (1.17): an item factory (`SetItemFactory(create, bind, key)`) whose nodes are recycled, `Position` / `CurrentItem` and MAUI's events, looping, peek insets, `ItemExtent`, `ItemsPerSnapPoint`, item effects, autoplay, `VisibleNodes`, an empty view node; `SkUiCoreIndicatorView.SetCarousel` links an indicator ([SkUiCarouselView.md](SkUiCarouselView.md#core-carousel)) |
| `SkUiCoreRefreshIndicator` | The pull-to-refresh indicator drawn by the look (`PullProgress`, `IsRefreshing`, `Style`, `Color`): the one `SkUiRefreshView` and `SkUiCollectionView` show, or one of your own on a scroller's overscroll events ([below](#refresh-indicator)) |
| `SkUiCoreScrollBar` | A scroll bar of a drawn scroller ([below](#scroll-bars)) |
| `SkUiCoreStateContainer` | Content or a keyed state (loading, empty, error): `States` (nodes, or factories run when a state is first named), `CurrentState`, `CanStateChange`, `ChangeStateWithAnimation` and state change animations on the render thread; the twin of the attached `SkUiStateContainer` ([SkUiStateContainer.md](SkUiStateContainer.md#core-layer)) |
| `SkUiCoreExpander` | Header that shows or hides its content, animated from the header's side; the twin of `SkUiExpander` ([SkUiExpander.md](SkUiExpander.md#core-layer)) |
| `SkUiCoreHost` | `SkUiView` bridge that hosts one Core root |

Core types intentionally do **not** implement `IView` and are **not** accepted by `SkUiLayout.Children`. Mixing requires `SkUiCoreHost`.

## Layout: alignment

Every Core container places a node in its slot by `HorizontalAlignment` / `VerticalAlignment` as MAUI's `ComputeFrame` places a view, so Core and SkUi* layouts give the same frames: stacks align their children on the cross axis, content views, borders, overlays and the host on both axes, grids and absolute layouts within their cells.

- `Fill` (default) takes the slot, up to `MaximumWidth` / `MaximumHeight`.
- With an explicit `Width` / `Height`, or a finite maximum, `Fill` **centers** the node in a larger slot, as MAUI does.
- `Start` / `Center` / `End` place the node's desired size.
- One difference from MAUI: a frame never grows past its slot (MAUI lets a view larger than its slot overflow it).


## Attached properties

Core has no bindable properties, but layouts need per-child data (a grid cell, absolute bounds, a shrink factor). That data is stored on the child as a **Core attached property**: the Core counterpart of a MAUI attached property, without bindings or styles.

- A layout declares a static `SkUiCoreAttachedProperty<T>` (name, owner type, default value, optional validation). Stock ones: `SkUiCoreGrid.RowProperty` / `ColumnProperty` / `RowSpanProperty` / `ColumnSpanProperty`, `SkUiCoreAbsoluteLayout.LayoutBoundsProperty` / `LayoutFlagsProperty`, `SkUiCoreShrinkLayout.ShrinkProperty`.
- Any node reads and writes them: `GetValue` (the default when never set), `SetValue` (validated), `ClearValue`, `IsSet`. Writing the default value is the same as `ClearValue`: `IsSet` then returns `false` (unlike MAUI, where writing the default still counts as set).
- A change raises `PropertyChanged` with the property's name and, for layout properties (`affectsParentMeasure`, the default), re-measures the node's parent. Layouts do not subscribe to their children.
- The value lives on the child: it can be set **before** the child is added, and it **stays** with the child when it is removed or moved to another layout (as in MAUI). Layouts keep no per-child tables, so removing a child needs no cleanup.
- The layout helpers (`grid.Add(child, row, column)`, `grid.SetRow`, `absolute.Add(child, bounds)`, `shrink.Add(child, SkUiShrinkFactor.Auto)`, …) write the same values. Layout-scoped setters (`SetPlacement`, `SetLayoutBounds`, `SetShrink`) still require the child to be in that layout; `SetValue` does not.
- Storage is a small array per node, created on the first value; later writes reuse each value's box, so only the first write of a property allocates and reads never do.

```csharp
var cell = new SkUiCoreLabel().SetText("B2");
cell.SetValue(SkUiCoreGrid.RowProperty, 1).SetValue(SkUiCoreGrid.ColumnProperty, 1);
grid.Add(cell); // placed by its own values
```

## Example

```csharp
var root = new SkUiCoreVerticalStackLayout()
    .SetSpacing(8)
    .SetPadding(new Thickness(12));
root.Add(new SkUiCoreLabel().SetText("Title").SetFontSize(18));
root.Add(new SkUiCoreLabel()
    .SetText("Long cell copy that wraps or truncates.")
    .SetLineBreakMode(LineBreakMode.TailTruncation));
root.Add(new SkUiCoreButton().SetText("OK").SetClicked(() => { }));
root.Add(new SkUiCoreSwitch().SetIsChecked(true));

var host = new SkUiCoreHost().SetContent(root);
scroller.SetContent(host);
```

### Core label line breaking

`SkUiCoreLabel` shares the text engine of `SkUiLabel`, with the same properties as CLR properties and `Set*` setters ([SkUiLabel.md](SkUiLabel.md)).

- `LineBreakMode` / `SetLineBreakMode(LineBreakMode)`: stock wrapping and truncation (default `WordWrap`), on HarfBuzz-shaped widths.
- `MaxLines` / `SetMaxLines(int)`: the most lines drawn (-1, the default, or 0: no limit); with `TailTruncation` the text wraps and the last line ends with the ellipsis.
- `LineBreaker` / `SetLineBreaker(SkUiTextLineBreaker?)`: a custom breaker that replaces `LineBreakMode` and can still apply it (`context.Break()`); `null` (default) uses `LineBreakMode`. Each returned line is shaped. Call `InvalidateTextLayout()` when the breaker's own inputs change.
- `ShrinkToFit` / `SetShrinkToFit(bool)` and `MinimumFontScale` / `SetMinimumFontScale(double)`: text that does not fit gets smaller, down to the minimum scale (default 0.5); `AllowsTightening` / `SetAllowsTightening(bool)` tightens it first; `GrowToFill` / `SetGrowToFill(bool)` and `MaximumFontScale` / `SetMaximumFontScale(double)` make text with room larger (default up to 2); `FitGroup` / `SetFitGroup(SkUiTextFitGroup?)` draws shrinking labels at one size, shared with SkUi labels too. As on `SkUiLabel` ([Shrink to fit](SkUiLabel.md#shrink-to-fit), [One size for a group](SkUiLabel.md#one-size-for-a-group)).
- `LineHeight`, `CharacterSpacing`, `FontFeatures`, `TextDecorations`, `TextTransform`, `FontAttributes` (+ `Set*`): as on `SkUiLabel`.
- `FlowDirection` / `SetFlowDirection` on any Core node sets the layout direction (`MatchParent` inherits from the Core parent, then from `SkUiCoreHost.FlowDirection`); RTL mirrors child frames, and labels in `Auto` follow it.
- `TextRendering` / `SetTextRendering(SkUiTextRendering)`: `Auto` (plain Latin text shaped as one run, kerned; anything else shaped in full), `Shaped`, `Simple` (never shapes, for dense plain text / numbers) — see [SkUiLabel.md](SkUiLabel.md).
- `TextDirection` / `SetTextDirection(SkUiTextDirection)` sets the paragraph direction (`Auto` = first strong character, default). Shaping, bidi and font fallback are the same as on [`SkUiLabel`](SkUiLabel.md).

### Text and spans

`SetSpans(...)` / `AddSpan(span)` show `SkUiCoreSpan`s instead of `Text` (MAUI's `FormattedText`, [SkUiLabel.md](SkUiLabel.md#formatted-text-spans)): one paragraph through the same engine, with the label's `LineBreakMode`, `MaxLines`, alignment, padding, direction and chrome. `SetText` clears the spans and `SetSpans` clears `Text`; `SetSpans(null)` goes back to `Text`.

- **Span values** are nullable: `null` is the label's (`TextColor`, `BackgroundColor` (none), `FontFamily`, `FontSize`, `FontAttributes`, `CharacterSpacing`, `FontFeatures`, `LineHeight`, `TextDecorations`); `TextTransform.Default` is the label's transform. Fluent `Set*` setters and `PropertyChanged`; a color, background or decoration change only repaints.
- **Taps:** `span.Tapped += …` makes a span tappable (the sender is the span, the position in the label's coordinates). A press on it takes the tap from the label and its ancestors; a press beside it does not. While pressed it shows the look's highlight ([SkUiLabel.md](SkUiLabel.md#formatted-text-spans)); `SetShowsPressEffect(false)` turns that off. `label.SpanAt(point)` returns the span drawn at a point.
- **HTML:** `SetTextType(TextType.Html)` draws `Text` as HTML ([SkUiLabel.md](SkUiLabel.md#html-text)); `LinkTapped` reports tapped links, `LinkAt(point)` the href at a point. `SkUiHtml.ToCoreSpans(html)` gives the spans to adjust them.
- **Ownership:** a span belongs to one label at a time (`Owner`); showing it in a second label, or twice, throws. `SetSpans(null)` frees the spans.

```csharp
var link = new SkUiCoreSpan("terms").SetTextColor(Colors.Blue).SetTextDecorations(TextDecorations.Underline);
link.Tapped += (_, _) => OpenTerms();
var consent = new SkUiCoreLabel()
    .SetSpans(new SkUiCoreSpan("I accept the "), link, new SkUiCoreSpan(".").SetFontAttributes(FontAttributes.Bold))
    .SetFontSize(15);
```

## Images from MAUI sources

Every Core image property (`SkUiCoreImage.SetSource` and its placeholders, `SkUiCoreImageButton`, `SkUiCoreButton.SetImageSource`, `SkUiCoreSlider.SetThumbImageSource`, `SkUiCoreAvatar.SetImageSource`) takes an `SkUiImageSource`, and MAUI's `ImageSource` and strings convert to it implicitly, as the SkUi\* controls convert them:

- **`SkUiImageSource.FromMaui(ImageSource?)`**: files and `MauiImage`s, URIs with `CachingEnabled` / `CacheValidity`, streams, `FontImageSource` glyphs and `SkUiVectorImageSource` icons. `null` or an empty source gives `null`; an unsupported kind fails when it loads (`LoadError`), as on `SkUiImage`.
- **`SkUiImageSource.FromVector(source, color, size)`** and **`FromVectorText(svg, color, size)`**: an SVG icon, as [`SkUiVectorImageSource`](SkUiImage.md#vector-icons). `color` is the starting value of `currentColor` and `size` the longest edge in DIPs; a string is read as below. Equal sources share one image.
- **`SkUiImageSource.FromString(string?)`**: MAUI's XAML rule (`ImageSourceConverter`): an absolute HTTP(S) URI is downloaded, anything else is a file (a package name such as `icon.png`, an absolute path, a `file:` URI).

```csharp
image.SetSource(viewModel.Photo);                        // a MAUI ImageSource
button.SetImageSource("save.png");                       // a MauiImage by name
avatar.SetImageSource("https://example.com/me.png");     // a download
image.SetSource(null);                                   // no image
```

The conversion is a snapshot: a later change of the MAUI source (its `File`, `Uri`, a font image's `Glyph` or `Color`) is not followed. A control that exposes a bindable MAUI `ImageSource` and draws it with Core nodes sets it again when it changes, listening to the source weakly (MAUI's image sources are `INotifyPropertyChanged`):

```csharp
public sealed class IconTile : SkUiCoreHost
{
    public static readonly BindableProperty IconProperty = BindableProperty.Create(nameof(Icon), typeof(ImageSource), typeof(IconTile),
        propertyChanged: static (view, _, value) => ((IconTile)view).OnIconChanged((ImageSource?)value));

    private readonly SkUiCoreImage _image = new();
    private SkUiWeakListener<IconTile>? _iconListener;

    public IconTile() => SetContent(_image);

    public ImageSource? Icon { get => (ImageSource?)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    private void OnIconChanged(ImageSource? icon)
    {
        // Created on first use: a style can set Icon before the constructor body runs.
        (_iconListener ??= new(this, static (tile, _) => tile._image.SetSource(tile.Icon))).Listen(icon);
        _image.SetSource(icon);
    }
}
```

## Backgrounds, shadows and clips

Every Core node has MAUI's `Background`, `Shadow` and `Clip` with MAUI Graphics types, drawn by the same engine as the SkUi* views ([SkUiView.md](SkUiView.md#backgrounds-shadows-and-clips)):

```csharp
var card = new SkUiCoreBorder().SetCornerRadius(new CornerRadius(14)).SetStrokeThickness(0).SetContent(title);
card.SetBackground(new LinearGradientPaint(
        [new PaintGradientStop(0, Colors.SkyBlue), new PaintGradientStop(1, Colors.SlateBlue)], new Point(0, 0), new Point(1, 0)))
    .SetShadow(new SkUiCoreShadow(Colors.Black, new Point(0, 4), radius: 12, opacity: 0.25f));
avatar.SetClip(new SkUiCoreEllipse());
```

- **`SetBackground(Paint)`** / **`SetBackground(Color)`**: a solid color or a linear or radial gradient mapped onto the node's bounds, drawn by the virtual `OnPaintBackground` unless a `PaintBackground` painter is set (painters can call `PaintDefaultBackground`). Filled controls fill their own shape with it instead of their color: a label's or button's rounded chrome (over `FillColor`), a border's outline (over `BackgroundColor`), a box (when `Color` is null), an image button's rounded bounds, a table under its track fills.
- **`SetShadow(IShadow)`**: a `SkUiCoreShadow` value, or any `IShadow` (MAUI's `Shadow` too, whose changes redraw). Same silhouette rules as the SkUi* layer: an opaque fill casts it from its shape, any other node from what it and its children draw.
- **`SetClip(IShape)`**: a Core shape is placed in the node's bounds (as when it shapes a border: `new SkUiCoreEllipse()` is a circle that follows the size); a MAUI geometry (`EllipseGeometry`, `RectangleGeometry`, …) is in the node's coordinates. Changes of the shape's properties re-clip. Input keeps the rectangular bounds.
- All three are composited: transforms, `AnimateAsync`, scrolling and shadow / clip edits record nothing.

### Scroll-linked effects

`AddScrollEffect(s)`, `RemoveScrollEffect` and `ScrollEffects` tie a node's translation, scale, opacity or a clip to a scroller on the render thread, as `SkUiView.ScrollEffects` does: a Core scroll view, or (through the `SkUiCoreHost`) a SkUi\* one, by `Source` or as the nearest scrolling ancestor. See [scroll-linked effects](SkUiScrollView.md#scroll-linked-effects).

## Styling Core nodes

Core nodes have no MAUI `Style`, `BasedOn` or implicit styles: they are not bindable objects, and there is no resource lookup. Three code-first tools cover the same ground, from app-wide to per node. Sample: **Styles for Core nodes** in the samples app (`CoreStylesSample`).

| On the SkUi* layer | On Core |
| --- | --- |
| Theme colors (`AppThemeBinding`, color resources) | The color scheme (`SkUiColorScheme`); for a subtree that follows the theme, `SetColorScheme(new SkUiThemeColorScheme(light, dark))` |
| How a kind of control is drawn, its default sizes and shape | The look (`SkUiLook`) |
| A named `Style` with setters | A style method: an extension method that calls `Set*` |
| `BasedOn` | A style method that calls another first |
| An implicit `Style` (by type) | A factory method the app creates its nodes through |

**The look and the color scheme: app-wide defaults.** They are shared by both layers, so a page built from SkUi* controls and a Core tree inside it look alike. `SkUiColorScheme.Current` holds the palette (`Accent`, `DefaultForeground`, `DefaultBackground`, `Muted`, `Error`, …): assign `new DarkSkUiColorScheme()` or your own pack. `SkUiLook.Current` decides how controls are drawn and their default sizes: derive from `DefaultSkUiLook` and override members such as `DefaultButtonCornerRadius` or `DefaultButtonMinimumHeight`, or set a painter (`ButtonPainter`, …). Live surfaces measure and draw again when either is replaced (they subscribe to `CurrentChanged`). Changing a token on the current scheme does not do that: code that reads the scheme at paint time sees the new value on the next paint, but a surface is not invalidated by it, so replace `Current` to restyle live surfaces. A property whose default is the look's (a button's corner radius until `SetCornerRadius`) follows later changes; a color a node keeps itself (a label's `TextColor`) takes the scheme's token when the node is made, so swap the scheme before building the tree, or set the color again.

```csharp
public sealed class RoundedLook : DefaultSkUiLook
{
    public override double DefaultButtonCornerRadius => 12;
}

SkUiLook.Current = new RoundedLook();
SkUiColorScheme.Current = new LightSkUiColorScheme { Accent = Color.FromArgb("#5B4BDB") };
```

**Style methods: named sets of values.** A style is an extension method that sets properties and returns the node. Make it generic in the node's type, so the chain keeps that type (`SkUiCoreButton` stays a button, a subclass stays the subclass). `BasedOn` is a call to another style method. Values set after the style win, as a local value wins over a MAUI style. A style method is plain code: it costs what its `Set*` calls cost, and it can take parameters (a size, a state), which MAUI styles cannot.

```csharp
public static class AppStyles
{
    // The base every button shares (BasedOn: the others call it first).
    public static T ButtonBase<T>(this T button) where T : SkUiCoreButton
    {
        button.SetCornerRadius(10).SetPadding(new Thickness(16, 10)).SetFontAttributes(FontAttributes.Bold);
        return button;
    }

    public static T Primary<T>(this T button) where T : SkUiCoreButton
    {
        button.ButtonBase().SetFillColor(Brand.Accent).SetTextColor(Colors.White).SetBorderWidth(0);
        return button;
    }

    public static T Title<T>(this T label) where T : SkUiCoreLabel
    {
        label.SetFontSize(20).SetFontAttributes(FontAttributes.Bold).SetTextColor(Brand.Ink);
        return label;
    }
}

var pay = new SkUiCoreButton().Primary();
pay.SetText("Pay");
```

**Factory methods: the implicit style.** An implicit style gives every control of a type the same values. On Core, create the app's nodes through factory methods that apply the style: every node made there gets it, and what the caller sets afterwards still wins. Nodes made elsewhere (inside SkiaUi's own controls, or a library's) do not get it; they follow the look and the scheme.

```csharp
public static class Ui
{
    public static SkUiCoreButton Button(string text, Action clicked)
    {
        var button = new SkUiCoreButton().Primary();
        button.SetText(text);
        button.SetClicked(clicked);
        return button;
    }
}

root.Add(Ui.Button("Pay", Pay));
root.Add(Ui.Button("Cancel", Cancel).SetTextColor(Brand.Danger)); // a local value over the factory's style
```

**Changing a style at runtime.** A style method sets values once; it does not track them. To restyle live nodes (a density setting, a brand change), keep the nodes (or walk the tree) and call the style methods again; leave colors that should follow light and dark to the color scheme instead of setting them in a style.

**Why Core has no implicit styles by type.** Applying a style when a node attaches to its parent would overwrite what the app set before attaching, unless every property remembered whether it was set locally or by a style: a layered value store like `BindableObject`'s. That store is much of what Core leaves out to build trees an order of magnitude faster ([Stress comparison](#stress-comparison)). Factories give the same result for the nodes an app creates, at no cost per node.

## Listening to shared sources (own controls)

A custom node often follows something that outlives it: a view model, a shared `Paint` or command, an app-wide service. A plain `+=` on such a source keeps the node, and the screen it is part of, alive until it unsubscribes. The drawn controls never do that; use the same two public helpers (namespace `MauiSkiaUi`, both layers):

- **`SkUiWeakListener<TTarget>`** for sources you listen to: `INotifyPropertyChanged` objects, `INotifyCollectionChanged` collections, `ICommand.CanExecuteChanged`, and MAUI's gradient brushes and geometry groups. One subscription per source however many nodes listen, held weakly. The callback gets the target and an `SkUiChange` (`Kind`: `Property`, `Collection`, `CanExecute`, `Invalidated`; `PropertyName`; `Sender`), so it can be `static`.
- **`SkUiWeakEvent`** / **`SkUiWeakEvent<TArgs>`** for long-lived events you publish (a static service, an app setting): subscribers are not kept alive. Handlers on an object (method groups, lambdas that use only `this`) live as long as that object; static handlers and lambdas that capture locals are kept strongly, as by a plain event (a weak closure would stop firing at the next collection). `SkUiLook.CurrentChanged` and `SkUiColorScheme.CurrentChanged` work this way.

```csharp
public sealed class LegendNode : SkUiCoreNode
{
    // Store the listener: the source holds it only weakly, so one nobody keeps stops reporting.
    private readonly SkUiWeakListener<LegendNode> _modelListener;

    public LegendNode() => _modelListener = new(this, static (node, change) =>
    {
        if (change.PropertyName is nameof(ChartModel.Series)) node.InvalidateMeasure();
    });

    public LegendNode SetModel(ChartModel? model) { _modelListener.Listen(model); InvalidateMeasure(); return this; }
}

public static class Units
{
    private static readonly SkUiWeakEvent _changed = new();

    public static event EventHandler? Changed { add => _changed.Add(value); remove => _changed.Remove(value); }

    public static void Notify() => _changed.Raise(null, EventArgs.Empty);
}
```

**When not to:** what a node owns (its children, its own sub-objects) shares its lifetime; subscribe to it plainly and unsubscribe when it is replaced. A weak reference there only hides a missing cleanup. Weak listening does not replace detach cleanup either: a removed node that is still referenced is alive and keeps listening.

**Threads:** callbacks run on the thread that raised the change: a view model set from a background task, a command raising `CanExecuteChanged` from any thread. Nodes and views must be changed on the UI thread, so marshal first when the source may change elsewhere: `MainThread.BeginInvokeOnMainThread(() => node.InvalidateMeasure())`.


## Item texts through a binding (own controls)

A control that shows items as text (chips, tags, a custom list) and takes MAUI's `ItemDisplayBinding`-style binding reads each item's text with **`SkUiDisplayBinding`** (namespace `MauiSkiaUi`, both layers), as `SkUiPicker` and `SkUiPickerColumn` do: `new SkUiDisplayBinding(binding)` (`null`: each item's `ToString()`), `GetText(item)`, `GetTexts(items)` (a list or any sequence, in order). The binding is applied to a private bindable object whose context is each item in turn, only while the texts are read (as MAUI's `Picker` does), then removed and the context cleared: neither the reader nor a binding from app resources keeps the last item alive, and readers and pickers can share one binding instance (not one also applied to a view). Texts are read when asked for: read them again when the items change. On the UI thread.

```csharp
public sealed class TagsNode : SkUiCoreWrapLayout
{
    private SkUiDisplayBinding _display = new(null);

    public TagsNode SetTags(IEnumerable items, BindingBase? displayBinding)
    {
        if (!ReferenceEquals(_display.Binding, displayBinding))
            _display = new SkUiDisplayBinding(displayBinding);
        Clear();
        foreach (var text in _display.GetTexts(items))
            Add(new SkUiCoreLabel().SetText(text));
        return this;
    }
}
```

## Gestures

Core nodes take part in the same gesture arena as SkUi* views:
- **Events:** `Tapped`, `DoubleTapped`, `LongPressed`, `Swiped` (`SetSwipeDirections`), `PanUpdated` (`SetPanAxis`), `PinchUpdated`.
- **Tap command:** `TappedCommand` / `TappedCommandParameter` (`SetTappedCommand`, `SetTappedCommandParameter`), the twin of `SkUiView.TappedCommand`: while it can execute, the node takes taps, keyboard activation and a screen reader's double tap (after its `Tapped` handlers); while it cannot, a node with only the command lets taps through, as a passive node. `CanExecuteChanged` is followed weakly and `CanExecute` is read when it is raised (or the command or parameter changes), not per press. Core buttons run their own `Command` instead.
- **Enabled state:** `IsEnabled` / `SetIsEnabled` as MAUI's: the effective value, `false` while the node, a Core ancestor or the hosting `SkUiCoreHost` (MAUI's effective `IsEnabled`, so also the host's ancestors) is disabled; `SetIsEnabled` sets the node's own value, and `PropertyChanged` reports changes of the effective one (also those an ancestor causes). A disabled node takes the taps on it without acting (what is underneath gets none) while scrollers around it still scroll, is not focusable (a focused one loses focus), is reported disabled to screen readers, and controls draw their disabled look (the same look parameters as their SkUi\* twins). A Core button whose command cannot execute is disabled the same way. The effective value is cached on each node and pushed down when it changes; own controls react in `OnIsEnabledChanged`.
- **Pressed state:** `IsPressed` as `SkUiView.IsPressed`: `true` while an eligible pointer is pressed inside a node with a tap action (`Tapped`, `TappedCommand`, a button or toggle) that is enabled, `false` on release and when its gestures are cancelled (a scroller claims the drag); `PropertyChanged` reports it. An own control draws its pressed look by overriding `protected virtual void OnPressedChanged()` (invalidate paint, start a transition); `ShowsPressEffect` draws the look's overlay without one, or fades the node with `SetPressFeedback(SkUiPressFeedback.Fade)` (to the look's `PressedContentOpacity`; for dark content such as an icon glyph, composited without re-recording). The Core buttons, toggles and pickers keep their pressed look on it.
- **Input transparency:** `InputTransparent` / `SetInputTransparent`: pointers pass through the node and its subtree to what is underneath (MAUI's cascading default); keyboard focus skips the subtree. On containers (panels, content views, the scroll and indicator views), `CascadeInputTransparent` / `SetCascadeInputTransparent(false)` limits it to the container: its children still take pointers and focus. `IsClippedToBounds` is MAUI's name for `ClipToBounds` there.
- **Tooltips:** `ToolTip` / `SetToolTip`, the twin of MAUI's `ToolTipProperties.Text` on SkUi\* views: shown while a mouse or trackpad pointer rests on the node (Mac Catalyst, iPad with a pointer, Windows); a node without one shows its nearest ancestor's. Kept in the attached-value store, so nodes without one pay nothing.
- **Custom recognizers:** `AddGestureRecognizer` (e.g. `SkUiPointerGestureRecognizer` for raw pointer handling, `SkUiPanGestureRecognizer` with `TouchPoints` 2 for a two-finger pan).
- **Buttons and toggles** handle taps intrinsically.
- **Cost:** recognizers exist only while used, so passive nodes carry a single null field.
- **Entry point:** `Touch` is a dispatch entry point (usually called by `SkUiCoreHost`'s surface), not an override point.

## Accessibility and keyboard

Core nodes are read by screen readers and take keyboard focus like SkUi* views ([SkUiView.md](SkUiView.md#accessibility-and-keyboard), [Accessibility.md](../design/Accessibility.md)); their semantic properties are CLR properties with fluent setters instead of MAUI's attached `SemanticProperties`:

```csharp
var title = new SkUiCoreLabel { Text = "Orders" }.SetSemanticHeadingLevel(SemanticHeadingLevel.Level1);
var avatar = new SkUiCoreImage().SetSemanticDescription("Profile picture");
var sms = new SkUiCoreSwitch().SetSemanticDescription("Notify me by SMS").SetSemanticHint("Texts you when it ships");
var divider = new SkUiCoreBox().SetIsInAccessibleTree(false);
var save = new SkUiCoreButton { Text = "Save" }.SetTabIndex(1);
save.Focus();
```

| Member | Role |
| --- | --- |
| `SemanticDescription` / `SemanticHint` / `SemanticHeadingLevel` | MAUI's `SemanticProperties`: the name (replaces the node's text), what is read after it, a heading level |
| `IsInAccessibleTree` (`bool?`) / `ExcludedWithChildren` | MAUI's `AutomationProperties`: force the node in or out (children still read), or hide the whole subtree |
| `Focus()` / `Unfocus()` / `IsFocused` / `Focused` / `Unfocused` | Keyboard focus; interactive nodes (buttons, toggles, sliders, nodes with a `Tapped` handler or a `TappedCommand` that can execute) take it while enabled |
| `KeyDown` / `OnKeyDown`, `TakesKeyboardFocus`, `RevalidateFocus()`, `OnKeyboardFocusChanged`, `ShowsFocusRing`, `IsRightToLeft` | Keys, and keyboard focus of own nodes: as on SkUi* views ([SkUiView.md](SkUiView.md#keys-and-controls-of-your-own)) |
| `IsTabStop` / `TabIndex` | Tab order within the surface, shared with the SkUi* views around the host |
| `AccessibilityActions` / `SetAccessibilityActions` | Named screen reader actions, `SkUiCoreAccessibilityAction`s (`SkUiAccessibility.CustomActions` on SkUi* views, [SkUiView.md](SkUiView.md#accessibility-and-keyboard)): `card.SetAccessibilityActions([new("Archive", Archive)])` |
| `SetSemanticFocus()` | Moves the screen reader to the node |
| `OnPopulateSemantics` / `OnSemanticsAction` / `OnSemanticsSetValue` / `OnSemanticsCustomAction` | What own nodes report and do (`SkUiSemanticsInfo`) |
| `Tag` / `SetTag` | Any object the app keeps with the node; SkiaUi never reads it |

Core labels and buttons follow the system text size like SkUi* ones (`FontAutoScalingEnabled` / `SetFontAutoScalingEnabled`; a `SkUiCoreSpan`'s own `FontAutoScalingEnabled`, `null` by default, overrides the label's for that span); `SkUiImageSource.FromFont(…, fontAutoScalingEnabled)` for glyph images.

## Diagnostics and automation

- **Visual tree:** Core nodes implement `IVisualTreeElement`, so MAUI's visual tree continues from `SkUiCoreHost` into the Core tree (Live Visual Tree, `GetVisualTreeDescendants()`, automation agents).
- **Notifications:** adds and removes are reported to `VisualDiagnostics` only when MAUI diagnostics are enabled (Debug). Release builds pay nothing.
- **`AutomationId` / `SetAutomationId`:** identify a node for automation, like MAUI's `AutomationId`: UI-test drivers find it through the accessibility tree; a node that is not read on its own (inside a tappable row, a plain panel, a box) only with `SkUiAccessibility.ExposeAutomationIds` ([Accessibility.md](../design/Accessibility.md#automation-ids-ui-tests-m3)).
- **`SkUiDiagnostics`:** locates drawn elements, which have no platform view:
  - `GetRootBounds` / `GetWindowBounds`: bounds after transforms and scroll offsets;
  - `HitTest` / `HitTestWindow`: the deepest element at a point;
  - `SimulateTap` / `SimulateTapAt`: press and release through the surface, as a real touch; the `SkUiSimulatedTap` overloads also report which recognizer took the tap, whether it is a tap and whether a real touch would reach native ancestors, and can cancel a press that would not end in a tap.

## Stress comparison

Demo **Stress test** page: toggle **Core layer** to build the same two-column grid of buttons with Core nodes vs MAUI-compatible `SkUiGrid` + `SkUiButton`. **Animate** puts running `SkUiCoreActivityIndicator` / `SkUiActivityIndicator` cells in the second column on either layer. Compare Generate / Add / Render timings (see the measured gap in [CoreRequirements.md](../archive/CoreRequirements.md#motivation-measured)).

## Status

A Core node's measure change re-records only the node (and containers whose size changes, or that draw from their children's layout, as the table and the fields laid out around their leading and trailing views), not every container up to the host (since 1.9). An own container whose `PaintBackground` / `PaintOverlay` painter or `OnPaintContent` draws from its children's frames (separators between rows) calls `InvalidatePaint` from its `ArrangeContent` when they moved: a child's new size no longer re-records it. Open ([roadmap](../design/Roadmap.md#architecture-and-performance)): scheme colors resolved at paint time. Core ships in the `SkiaUi.Maui` assembly; a separate assembly without `Microsoft.Maui.Controls` is [not planned](../design/Roadmap.md#not-planned). SkUi\* controls and their Core twins are separate types that share engines (text, shapes, toggles, scrolling, images) and the `SkUiLook` chrome, rather than SkUi\* controls wrapping Core instances.

Shipped: hand-rolled INPC on `SkUiCoreNode` with `ICommand` commands (`SkUiCoreCommand` helper); fluent `Set*` as the single apply path, with CLR setters calling `Set*`; shared painters, default sizes and state-change transitions via **`SkUiLook`** (FR-18, FR-26: Core toggles, buttons, sliders and progress bars animate like their SkUi* counterparts, through the same internal animators; `ShowsPressEffect` on any node gives a composite button, e.g. a `SkUiCoreBorder` holding an icon and labels, the look's press feedback: see the "Composite buttons" demo) and the shared palette via **`SkUiColorScheme`** / **`SkUiColors`** (FR-19) — neither is MAUI Style/VSM (FR-12); Grid, Table and ScrollView layouts.

## Refresh indicator

`SkUiCoreRefreshIndicator` is the indicator of pull-to-refresh, drawn by the look (`SkUiLook.DrawRefreshIndicator`; by default the look's activity indicator, on a badge as an overlay). `SkUiRefreshView` and `SkUiCollectionView` show one (their `RefreshIndicator`: style its `Color` or `Shadow` there), and it is a control of its own for pulls built on a scroller's overscroll events.

| Member | Notes |
| --- | --- |
| `Color` / `SetColor` | The arc's color; `null`: the accent |
| `Style` / `SetStyle`, `EffectiveStyle` | `Overlay` (badge) or `Inline`; `Default`: the look's |
| `PullProgress` / `SetPullProgress` | The pull over the trigger distance (1: far enough); the look turns it into opacity and rotation at composite time (nothing re-records) |
| `IsRefreshing` / `SetIsRefreshing` | Shown fully and spun on the render thread; read as busy by screen readers |

Its size is `SkUiLook.RefreshIndicatorSize` (40); place it with `TranslationY`. The look gives it a shadow (`GetRefreshIndicatorShadow`) unless one is set.

```csharp
var indicator = new SkUiCoreRefreshIndicator().SetColor(Colors.Teal);
scroller.PullEdges = SkUiScrollEdges.Top;
scroller.Overscrolled += (_, e) =>
{
    var pull = Math.Max(0, -e.OverscrollY);
    indicator.SetPullProgress(pull / 80).SetTranslationY(pull - 40);
};
scroller.PullReleased += async (_, e) =>
{
    if (e.Edge != SkUiScrollEdges.Top || e.Distance < 80) return;
    indicator.SetIsRefreshing(true);
    await ReloadAsync();
    indicator.SetIsRefreshing(false).SetPullProgress(0);
};
```

## Scroll bars

`SkUiCoreScrollBar` is the scroll bar of `SkUiScrollView` and `SkUiCoreScrollView`: both expose theirs as `VerticalScrollBar` / `HorizontalScrollBar` (shown by `VerticalScrollBarVisibility` / `HorizontalScrollBarVisibility`). The bar is the track, a Core node pinned to the viewport edge; its thumb is a child placed by a scroll link, so the compositor moves it from the scroll offset during render-thread flings and fades it, with nothing recorded.

| Member | Meaning |
| --- | --- |
| `SkUiCoreScrollBar(SkUiScrollView, ScrollOrientation)`, `SkUiCoreScrollBar(SkUiCoreScrollView, ScrollOrientation)` | A bar placed by the app that follows the scroller from anywhere in the same surface (held weakly by the scroller) |
| `Orientation` | `Vertical` or `Horizontal` |
| `Visibility` / `SetVisibility` | `Default` (shows while scrolling, fades out), `Always`, `Never`; a scroller's own bar follows the scroller's property (setting it throws) |
| `ThumbColor` / `SetThumbColor` | `null`: the scheme's foreground at 40 % |
| `IsInteractive` / `SetIsInteractive` | A hovering pointer expands the bar and can drag the thumb or page (default `true`) |
| `IsExpanded`, `IsDragging` | Hovered or dragged (thicker, with its track); the thumb is being dragged |

```csharp
var list = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never);
var bar = new SkUiCoreScrollBar(list, ScrollOrientation.Vertical).SetVisibility(ScrollBarVisibility.Always);
var row = new SkUiCoreHorizontalStackLayout().Add(list).Add(bar); // the bar beside the list
```
