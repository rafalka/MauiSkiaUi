# SkUiCoreGrid

Core grid layout with Auto, absolute, and star tracks, optional **per-track min/max**, spans, and spacing. Owned algorithm — does **not** call MAUI `GridLayoutManager`.

**Related:** [SkUiGrid.md](SkUiGrid.md) (MAUI-compatible wrapper), [SkUiCore.md](SkUiCore.md), [SkUiCoreTable.md](SkUiCoreTable.md)

## How it works

Extends [`SkUiCorePanel`](SkUiCore.md). Child placement is stored on each child as Core attached properties (`SkUiCoreGrid.RowProperty`, `ColumnProperty`, `RowSpanProperty`, `ColumnSpanProperty`; see [Attached properties](SkUiCore.md#attached-properties)). Set them with `Add(child, row, col, …)`, `SetPlacement` / `SetRow` / `SetColumn` / spans, or `child.SetValue(...)`, also before the child is added.

Empty `RowDefinitions` / `ColumnDefinitions` imply one star track each (MAUI parity).

Row/column definitions support Avalonia/WinUI-style clamps:

- `SkUiCoreRowDefinition.MinHeight` / `MaxHeight`
- `SkUiCoreColumnDefinition.MinWidth` / `MaxWidth`

Min and max clamp the resolved track size. For a star track, the share of leftover space is calculated first; min applies only when that share is smaller, and max only when it is larger. Leftover after a clamp is redistributed to the other stars.

Star tracks size as in MAUI's `Grid`:

- **Measure** reports each star track at what its content needs, at least its min and at most its share of the constraint. A `*,Auto` grid measured at 300 wide with short text reports the text plus the Auto column, not 300; long text gets the width that is left and truncates or wraps.
- **Arrange** shares the frame among the stars when the grid fills its slot (`HorizontalAlignment` / `VerticalAlignment` is `Fill`, the default, or the grid has an explicit `Width` / `Height`). While the frame holds the stars' content (a `Fill` grid in a wrap layout gets just its desired size), each star keeps at least its content size, so the split is then not by weight alone. A grid aligned `Start`, `Center` or `End` gets its desired size as its frame and its stars keep their content size, also in a slot too small for them, where they overflow the frame (as in MAUI). A content-sized chip (text and a remove button) is a `*,Auto` grid aligned `Start` placed in a [`SkUiCoreWrapLayout`](SkUiWrapLayout.md).
- Between measure and arrange, the track metrics (`GetColumnWidth`, offsets, `GetCellBounds`) report star tracks at their content size, matching the desired size.
- A cell spanning star tracks counts the spacing between them when it works out what they need, and what a star capped at its share or max cannot take goes to the span's other stars. MAUI's grid adds the spacing on top and drops what a capped star cannot take.

Layout math lives in internal `SkUiCoreGridStructure` so subclasses (e.g. table) can reuse track metrics after arrange. **No cell/track chrome** — use [`SkUiCoreTable`](SkUiCoreTable.md) for backgrounds and separators.

## How to use

```csharp
var grid = new SkUiCoreGrid()
    .SetPadding(new Thickness(8))
    .SetRowSpacing(6)
    .SetColumnSpacing(6)
    .SetRowDefinitions([
        new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto),
        new SkUiCoreRowDefinition(SkUiCoreGridLength.Star).SetMinHeight(40)
    ])
    .SetColumnDefinitions([
        new SkUiCoreColumnDefinition(new SkUiCoreGridLength(80)).SetMaxWidth(120),
        new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
    ]);

grid.Add(new SkUiCoreLabel().SetText("Title"), 0, 0);
grid.Add(new SkUiCoreButton().SetText("OK"), 0, 1);
grid.Add(new SkUiCoreBox(), 1, 0, columnSpan: 2);

var host = new SkUiCoreHost().SetContent(grid);
```

## Key properties / APIs

| API | Role |
| --- | --- |
| `RowDefinitions` / `ColumnDefinitions` | Read-only track list; mutate with `Set*Definitions` / `Add*Definition` |
| `SetRowDefinitions` / `SetColumnDefinitions` / `AddRowDefinition` / `AddColumnDefinition` | Structural definition changes (subscribe + invalidate) |
| `RowSpacing` / `ColumnSpacing` / `Padding` | Gaps and inset |
| `Add` / `SetPlacement` / `SetRow` / … / `GetPlacement` / `GetRow` / … | Cell indices and spans |
| `Insert` / `Remove` / `RemoveAt` / `IndexOf` / `Clear` | Children (`SkUiCorePanel`'s, as on every Core layout) |
| `GetRowOffset` / `GetColumnOffset` / `GetRowHeight` / `GetColumnWidth` / `GetCellBounds` | Metrics after measure/arrange (for subclasses / tests) |

## Differences from MAUI / SkUiGrid

| Topic | Core |
| --- | --- |
| Children | `ISkUiCoreNode` only |
| Placement | Fluent / dictionary APIs (no `BindableObject` attached props) |
| Def min/max | Supported on Core definitions |
| Star span measure | Counts the spacing inside the span and moves what a capped star cannot take to the other stars (MAUI does neither) |
| Hosting | Via `SkUiCoreHost` |

## Related

Gallery: `CoreGridDemoPage` (layout / min-max editors) · Tests: `CoreGridLayoutTests` · Chrome: [`SkUiCoreTable`](SkUiCoreTable.md) · Resizable rows or columns: [`SkUiCoreGridSplitter`](SkUiGridSplitter.md)
