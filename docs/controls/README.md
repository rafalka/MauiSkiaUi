# SkiaUi control documentation (NFR-5)

Per-control guides for public `SkUi*` types. For MAUI reimplementations, baseline behavior lives in the linked Microsoft docs; each page focuses on **SkiaUi differences and extensions**.

Shared pipelines: [Architecture.md](../design/Architecture.md) · [LayoutSystem.md](../design/LayoutSystem.md) · [RenderingPipeline.md](../design/RenderingPipeline.md) · [ControlLook.md](../design/ControlLook.md) · [ColorScheme.md](../design/ColorScheme.md) · [Localization.md](../design/Localization.md) (SkiaUi's own texts: `SkUiStrings`) · [EventMechanism.md](../design/EventMechanism.md) · [ScrollingAndCollectionViews.md](../design/ScrollingAndCollectionViews.md) · [Accessibility.md](../design/Accessibility.md) (screen readers, keyboard focus, text size: [SkUiView.md](SkUiView.md#accessibility-and-keyboard))

**Shared property sets.** Controls with the same set of properties implement one interface for it on both layers, so code that styles them (a helper that brands every field) takes the interface instead of each control: `ISkUiFontElement` (`FontFamily`, `FontSize`, `FontAttributes`, `FontAutoScalingEnabled`: labels and buttons, radio buttons, avatars, text fields, pickers, steppers), `ISkUiFieldChromeElement` (`FillColor`, `BorderColor`, `BorderWidth`, `CornerRadii`, each `null` for the look's: text fields and pickers) and `ISkUiBorderElement` (`BorderColor`, `BorderWidth`, `CornerRadii`: labels, buttons, image buttons). Setting through the interface is setting the control's property: an invalid value is ignored with a warning on the SkUi layer and throws on the Core layer.

## Core layer (lightweight, no MAUI View)

| Type | Doc | Notes |
| --- | --- | --- |
| `SkUiCoreNode` / `ISkUiCoreNode` | [SkUiCore.md](SkUiCore.md) | Public Core tree; fluent + INPC |
| `SkUiCorePanel` / stacks / absolute / overlay / **grid** / **table** / **scroll view** | [SkUiCore.md](SkUiCore.md), [SkUiCoreGrid.md](SkUiCoreGrid.md), [SkUiCoreTable.md](SkUiCoreTable.md) | Core-only layouts; `SkUiCoreScrollView` shares the `SkUiScrollView` engine; `SkUiCoreScrollBar` is the scroll bar of both scroll views |
| `SkUiCoreVirtualStackLayout` | [SkUiVirtualVerticalStackLayout.md](SkUiVirtualVerticalStackLayout.md#core-twin-skuicorevirtualstacklayout) | Virtualized Core list, vertical or horizontal, inside an `SkUiCoreScrollView`; same engine as the SkUi virtual stacks |
| `SkUiCoreDragger` | [SkUiDragger.md](SkUiDragger.md) | A handle that reports drags for your own handling; same engine as `SkUiDragger` |
| `SkUiCoreGridSplitter` | [SkUiGridSplitter.md](SkUiGridSplitter.md) | Resizes the rows or columns of a Core grid or table (column grips in a table header); same engine as `SkUiGridSplitter` |
| `SkUiCoreWrapLayout` / `SkUiCoreTileLayout` / `SkUiCoreHorizontalShrinkLayout` / `SkUiCoreVerticalShrinkLayout` / `SkUiCoreHorizontalAlignStackLayout` | [SkUiWrapLayout.md](SkUiWrapLayout.md), [SkUiTileLayout.md](SkUiTileLayout.md), [SkUiShrinkLayout.md](SkUiShrinkLayout.md), [SkUiHorizontalAlignStackLayout.md](SkUiHorizontalAlignStackLayout.md) | Same engines as the SkUi* twins (no Core flex layout) |
| `SkUiCoreLabel` / `Button` / toggles / `Slider` / `ProgressBar` / Image / shapes / … | [SkUiCore.md](SkUiCore.md) | Core primitives & basic controls |
| `SkUiCoreCarouselView` | [SkUiCarouselView.md](SkUiCarouselView.md#core-carousel) | The carousel on Core (1.17): the same layout engine, an item factory instead of a template, a linked `SkUiCoreIndicatorView` |
| `SkUiCoreHost` | [SkUiCore.md](SkUiCore.md) | `SkUiView` bridge for Core roots |
| `SkUiWeakListener<T>` / `SkUiWeakEvent` | [SkUiCore.md](SkUiCore.md#listening-to-shared-sources-own-controls) | Weak listening to shared sources and weak app-wide events, for your own controls (both layers) |
| `SkUiDisplayBinding` | [SkUiCore.md](SkUiCore.md#item-texts-through-a-binding-own-controls) | Item texts through an `ItemDisplayBinding`-style binding, without keeping the last item alive, for your own controls (both layers) |

## Basic controls

| Control | Doc | MAUI counterpart |
| --- | --- | --- |
| `SkUiView` | [SkUiView.md](SkUiView.md) | — (base) |
| `SkUiLabel` | [SkUiLabel.md](SkUiLabel.md) | Label |
| `SkUiButton` | [SkUiButton.md](SkUiButton.md) | Button |
| `SkUiImage` | [SkUiImage.md](SkUiImage.md) | Image |
| `SkUiImageButton` | [SkUiImageButton.md](SkUiImageButton.md) | ImageButton |
| `SkUiMarkdownView` / `SkUiCoreMarkdown` | [SkUiMarkdownView.md](SkUiMarkdownView.md) | — (package `SkiaUi.Maui.Markdown`) |
| `SkUiChart` / `SkUiCoreChart` | [SkUiChart.md](SkUiChart.md) | — (package `SkiaUi.Maui.Charts`, preview): lines, areas and bars with axes, a legend, a tooltip and reference lines |
| `SkUiDonutChart` / `SkUiCoreDonutChart` | [SkUiDonutChart.md](SkUiDonutChart.md) | — (package `SkiaUi.Maui.Charts`, preview): a ring or pie for the parts of a whole |
| `SkUiSparkline` / `SkUiCoreSparkline` | [SkUiSparkline.md](SkUiSparkline.md) | — (package `SkiaUi.Maui.Charts`, preview): a small line, area or bars beside a number |
| `SkUiBadge` (attached) / `SkUiCoreBadge` | [SkUiBadge.md](SkUiBadge.md) | None (1.19; Core twin included): a dot, a count, a short text or an icon on any drawn view, drawn outside its clips |
| `SkUiAvatarView` / `SkUiCoreAvatar` | [SkUiAvatarView.md](SkUiAvatarView.md) | Community Toolkit `AvatarView` (plus initials of the text, colors by the text, a status badge) |
| `SkUiActivityIndicator` | [SkUiActivityIndicator.md](SkUiActivityIndicator.md) | ActivityIndicator |
| `SkUiSwitch` | [SkUiSwitch.md](SkUiSwitch.md) | Switch |
| `SkUiCheckBox` | [SkUiCheckBox.md](SkUiCheckBox.md) | CheckBox |
| `SkUiRadioButton` | [SkUiRadioButton.md](SkUiRadioButton.md) | RadioButton (`Content`, `ControlTemplate`; MAUI's `RadioButtonGroup` works on drawn layouts) |
| `SkUiSegmentedControl` / `SkUiCoreSegmentedControl` | [SkUiSegmentedControl.md](SkUiSegmentedControl.md) | None (1.17; Core twin included): one of a few options in a drawn row, the selection marker by the look |
| `SkUiSlider` | [SkUiSlider.md](SkUiSlider.md) | Slider (plus vertical) |
| `SkUiRangeSlider` / `SkUiCoreRangeSlider` | [SkUiRangeSlider.md](SkUiRangeSlider.md) | None (1.20; Core twin included): two thumbs picking a range, a minimum range, steps, a draggable range |
| `SkUiRating` / `SkUiCoreRating` | [SkUiRating.md](SkUiRating.md) | None (1.20; Core twin included): stars or any shape, whole, half or exact values, read-only |
| `SkUiAutoComplete` / `SkUiCoreAutoComplete` | [SkUiAutoComplete.md](SkUiAutoComplete.md) | None (1.20; Core twin included): an entry suggesting from a list or an async provider, the match bold, a non-modal drawn list |
| `SkUiProgressBar` | [SkUiProgressBar.md](SkUiProgressBar.md) | ProgressBar (plus indeterminate) |
| `SkUiProgressRing` / `SkUiCoreProgressRing` | [SkUiProgressRing.md](SkUiProgressRing.md) | None (1.18; Core twin included): circular progress with content in the middle |
| `SkUiStackedBar` / `SkUiCoreStackedBar` | [SkUiStackedBar.md](SkUiStackedBar.md) | None (1.18; Core twin included): one bar of several coloured parts |
| `SkUiChip` / `SkUiChipGroup` / Core twins | [SkUiChip.md](SkUiChip.md) | None (1.18): action, filter, input and suggestion chips; groups that wrap or scroll in a row |
| `SkUiStepper` / `SkUiCoreStepper`, `SkUiStepper<T>` / `SkUiCoreStepper<T>` | [SkUiStepper.md](SkUiStepper.md) | Stepper (plus stacked buttons, `Orientation`, texts in place of − / +, corner radius and outline, and typed values) |
| `SkUiEntry` / `SkUiCoreEntry` | [SkUiEntry.md](SkUiEntry.md) | Entry (drawn; the platform's keyboard and input methods through a proxy) |
| `SkUiEditor` / `SkUiCoreEditor` | [SkUiEditor.md](SkUiEditor.md) | Editor (drawn) |
| `SkUiSearchBar` / `SkUiCoreSearchBar` | [SkUiSearchBar.md](SkUiSearchBar.md) | SearchBar (drawn) |
| `SkUiNumericEntry` / `SkUiCoreNumericEntry`, `SkUiNumericEntry<T>` / `SkUiCoreNumericEntry<T>` | [SkUiNumericEntry.md](SkUiNumericEntry.md) | — (replaces an `Entry` with `Keyboard.Numeric` and component libraries' numeric entries: numbers only, − / + in the field, a formatted value, typed values) |
| `SkUiPicker` / `SkUiCorePicker` | [SkUiPicker.md](SkUiPicker.md) | Picker (the list on the app's popup system: `ISkUiPopupPresenter`; plus several choices) |
| `SkUiMultiColumnPicker` / `SkUiCoreMultiColumnPicker` | [SkUiMultiColumnPicker.md](SkUiMultiColumnPicker.md) | — (wheels of several columns on the app's popup system) |
| `SkUiPickerWheels` | [SkUiPickerWheels.md](SkUiPickerWheels.md) | — (the same wheels inline, always open, no field) |
| `SkUiValuePicker<T>` / `SkUiCoreValuePicker<T>`, pickers on `SkUiPickerBase` | [CustomPickers.md](CustomPickers.md) | — (pickers of your own: a value of your type, your popup body, SkiaUi's field and popups) |
| `SkUiDatePicker` / `SkUiCoreDatePicker` | [SkUiDatePicker.md](SkUiDatePicker.md) | DatePicker (wheels of the day, month and year, or a month calendar) |
| `SkUiCalendar` / `SkUiCoreCalendar` | [SkUiCalendar.md](SkUiCalendar.md) | — (a drawn calendar: month, year, decade and century pages; single, multiple, range and multiple-range selection; events under the days) |
| `SkUiDateRangePicker` / `SkUiCoreDateRangePicker` | [SkUiDateRangePicker.md](SkUiDateRangePicker.md) | — (a field of a run of days; a calendar popup in range selection) |
| `SkUiTimePicker` / `SkUiCoreTimePicker` | [SkUiTimePicker.md](SkUiTimePicker.md) | TimePicker (wheels of the hour, minute, AM / PM) |
| `SkUiDateTimePicker` / `SkUiCoreDateTimePicker` | [SkUiDateTimePicker.md](SkUiDateTimePicker.md) | — (a day and a time on one popup) |
| `SkUiToggleControl` | [SkUiToggleControl.md](SkUiToggleControl.md) | — (abstract) |

## Layouts

| Control | Doc | MAUI counterpart |
| --- | --- | --- |
| `SkUiContentView` | [SkUiContentView.md](SkUiContentView.md) | ContentView (`ContentTemplate`, `ControlTemplate`, content loaded when shown) |
| `SkUiZoomView` / `SkUiCoreZoomView` | [SkUiZoomView.md](SkUiZoomView.md) | — |
| `SkUiContentPresenter` | [SkUiContentPresenter.md](SkUiContentPresenter.md) | ContentPresenter (in drawn `ControlTemplate`s) |
| `SkUiAlternateContentView` | [SkUiAlternateContentView.md](SkUiAlternateContentView.md) | — (content or alternate content, animated switches) |
| `SkUiShimmer` / `SkUiCoreShimmer` | [SkUiShimmer.md](SkUiShimmer.md) | — (a skeleton of your views, or of the content itself, while loading: wave, pulse or color effects on the render thread, every shimmer in phase) |
| `SkUiShimmerBone` / `SkUiCoreShimmerBone` | [SkUiShimmer.md](SkUiShimmer.md#bones-a-skeleton-with-chrome) | — (a bone that shimmers by itself among chrome that does not) |
| `SkUiMauiContentView` | [SkUiMauiContentView.md](SkUiMauiContentView.md) | — (native host) |
| `SkUiBorder` | [SkUiBorder.md](SkUiBorder.md) | Border |
| `SkUiLayout` | [SkUiLayout.md](SkUiLayout.md) | — (overlay) |
| `SkUiGrid` | [SkUiGrid.md](SkUiGrid.md) | Grid |
| `SkUiDragger` | [SkUiDragger.md](SkUiDragger.md) | — (a handle that reports drags in its parent's coordinates: resize or move anything from its events) |
| `SkUiGridSplitter` | [SkUiGridSplitter.md](SkUiGridSplitter.md) | — (drag or arrow keys to resize a `SkUiGrid`'s or MAUI `Grid`'s rows or columns) |
| `SkUiVerticalStackLayout` | [SkUiVerticalStackLayout.md](SkUiVerticalStackLayout.md) | VerticalStackLayout |
| `SkUiHorizontalStackLayout` | [SkUiHorizontalStackLayout.md](SkUiHorizontalStackLayout.md) | HorizontalStackLayout |
| `SkUiStackLayout` / `SkUiCoreStackLayout` | [SkUiStackLayout.md](SkUiStackLayout.md) | StackLayout (an orientation that changes at run time) |
| `SkUiAbsoluteLayout` | [SkUiAbsoluteLayout.md](SkUiAbsoluteLayout.md) | AbsoluteLayout |
| `SkUiFlexLayout` | [SkUiFlexLayout.md](SkUiFlexLayout.md) | FlexLayout |
| `SkUiWrapLayout` | [SkUiWrapLayout.md](SkUiWrapLayout.md) | — (chips / tags) |
| `SkUiTileLayout` | [SkUiTileLayout.md](SkUiTileLayout.md) | — (galleries of equal tiles, an overflow tile) |
| `SkUiDockLayout` (SkiaUi.Maui.CommunityToolkit) | [SkUiDockLayout.md](SkUiDockLayout.md) | Community Toolkit `DockLayout` |
| `SkUiUniformItemsLayout` (SkiaUi.Maui.CommunityToolkit) | [SkUiUniformItemsLayout.md](SkUiUniformItemsLayout.md) | Community Toolkit `UniformItemsLayout` |
| `SkUiHorizontalShrinkLayout` / `SkUiVerticalShrinkLayout` | [SkUiShrinkLayout.md](SkUiShrinkLayout.md) | — (stacks whose children shrink to fit) |
| `SkUiHorizontalAlignStackLayout` | [SkUiHorizontalAlignStackLayout.md](SkUiHorizontalAlignStackLayout.md) | — (children placed by alignment: a bar's title stays centered) |
| `SkUiStateContainer` / `SkUiStateView` (attached properties on any drawn layout) | [SkUiStateContainer.md](SkUiStateContainer.md) | Community Toolkit `StateContainer` / `StateView` |
| `SkUiExpander` | [SkUiExpander.md](SkUiExpander.md) | Community Toolkit `Expander` |
| `SkUiSwipeView` / `SkUiSwipeItemView` | [SkUiSwipeView.md](SkUiSwipeView.md) | SwipeView (MAUI's `SwipeItems` / `SwipeItem`) / SwipeItemView |

## Graphics

| Control | Doc | MAUI counterpart |
| --- | --- | --- |
| `SkUiShape` | [SkUiShape.md](SkUiShape.md) | Shape (abstract): brushes, stroke model, `Aspect` |
| `SkUiBox` | [SkUiBox.md](SkUiBox.md) | BoxView |
| `SkUiEllipse` | [SkUiEllipse.md](SkUiEllipse.md) | Ellipse |
| `SkUiLine` | [SkUiLine.md](SkUiLine.md) | Line |
| `SkUiRectangle` | [SkUiRectangle.md](SkUiRectangle.md) | Rectangle |
| `SkUiRoundRectangle` | [SkUiRoundRectangle.md](SkUiRoundRectangle.md) | RoundRectangle |
| `SkUiPath` | [SkUiPath.md](SkUiPath.md) | Path |
| `SkUiPolygon` | [SkUiPolygon.md](SkUiPolygon.md) | Polygon |
| `SkUiPolyline` | [SkUiPolyline.md](SkUiPolyline.md) | Polyline |

## Scrolling

| Control | Doc | MAUI counterpart |
| --- | --- | --- |
| `SkUiScrollView` | [SkUiScrollView.md](SkUiScrollView.md) | ScrollView (plus snap points, overscroll and its events) |
| `SkUiRefreshView` | [SkUiRefreshView.md](SkUiRefreshView.md) | RefreshView (pull-to-refresh around drawn content: through its scrollers, or the view itself) |
| `SkUiCollectionView` | [SkUiCollectionView.md](SkUiCollectionView.md) | CollectionView (+ RefreshView): lists and grids, vertical or horizontal, single and multiple selection, item taps, groups (collapsible, sticky headers), sticky header / footer, empty view, load more, pull-to-refresh; SkiaUi's own API |
| `SkUiDataGrid` | [SkUiDataGrid.md](SkUiDataGrid.md) | — (package `SkiaUi.Maui.DataGrid`, preview): a table with virtualized rows and columns, a header and leading columns that stay, sorting, filters, resizable columns, row selection, loading more |
| `SkUiCarouselView` | [SkUiCarouselView.md](SkUiCarouselView.md) | CarouselView: one card per swipe, looping without an end, peek insets, several cards in view, item effects drawn by the compositor (cover flow, scaling, your own), load more; the items layout as properties |
| `SkUiTabView` / `SkUiCoreTabView` | [SkUiTabView.md](SkUiTabView.md) | None inside a page (1.17; Core twin included): a tab strip over swiped panes that are kept once created, its indicator following the panes on the render thread |
| `SkUiSheet` | [SkUiSheet.md](SkUiSheet.md) | None inside a page (1.18; Core twin `SkUiCoreSheet` in 1.20, shown over a surface): a bottom or side sheet on detents, or a dialog, dragged and flung on the render thread, with a scrim, stacking and `ShowAsync<TResult>`; `SkUiSheetPopupPresenter` shows pickers' popups in one |
| `SkUiIndicatorView` / `SkUiCoreIndicatorView` | [SkUiIndicatorView.md](SkUiIndicatorView.md) | IndicatorView, drawn by the look (dots, a pill, a painter of your own); the selection slides with a linked carousel |
| `SkUiVirtualVerticalStackLayout` / `SkUiVirtualHorizontalStackLayout` / `SkUiVirtualScrollView` / `SkUiVirtualVerticalStackLayoutBase` | [SkUiVirtualVerticalStackLayout.md](SkUiVirtualVerticalStackLayout.md) | — (virtualized lists, vertical or horizontal: items created near the viewport, recycled; plain `CollectionView` lists; the abstract engine for list controls of your own) |
