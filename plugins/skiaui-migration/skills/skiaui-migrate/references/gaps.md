# Not available in drawn trees (yet)

Check the region for these before converting. If one is central to the page (the page is a list), convert around it or leave the page native and say so.

| MAUI | Status | Do instead |
| --- | --- | --- |
| `ListView`, `TableView`, cells, compatibility layouts | Obsolete in MAUI; not planned | `SkUiCollectionView` (or `SkUiVirtualScrollView` for plain lists); `SkUiBorder` for `Frame` |
| `ImageBrush` | Internal in MAUI 10 (only an `ImageSourcePaint` converts to one) | Draw an `SkUiImage` behind the content |
| Drag and drop, context flyouts | Not planned | Keep native |
| `WebView`, maps, media | Native by design | `SkUiMauiContentView` |
| Third-party controls | Native | `SkUiMauiContentView` or outside the region |
| Pages, Shell, navigation, toolbar, popups | Stay MAUI | — |

Native islands (`SkUiMauiContentView`) sit above the drawn surface: drawn content in the page cannot cover them, and while their scroller moves they show a snapshot on Android and Windows. Sheets, dialogs, `SkUiSheetPopupPresenter` popups and `SkUiAutoComplete`'s list (drawn on the surface's overlay layer) freeze the native islands they cover as snapshots that take no input (1.20); avoid other drawn popovers that open over native islands.
