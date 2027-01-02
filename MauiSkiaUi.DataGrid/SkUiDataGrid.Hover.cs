using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <summary>What a <see cref="SkUiDataGrid"/> highlights around a cell. They can be combined.</summary>
[Flags]
public enum SkUiDataGridHighlight
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The cell's row.</summary>
    Row = 1,

    /// <summary>The cell's column.</summary>
    Column = 2,

    /// <summary>The cell.</summary>
    Cell = 4
}

/// <content>Highlights under the mouse. They are a layer over the rows, created when the mouse is over them first.</content>
public partial class SkUiDataGrid
{
    private PointerGestureRecognizer? _hover;
    private Point? _pointer; // over the rows, in the grid's coordinates: what is under it changes when the rows scroll

    /// <summary>Bindable property for <see cref="HoverHighlight"/>.</summary>
    public static readonly BindableProperty HoverHighlightProperty = BindableProperty.Create(nameof(HoverHighlight), typeof(SkUiDataGridHighlight), BindableDeclaringType, SkUiDataGridHighlight.None,
        validateValue: static (_, value) => value is SkUiDataGridHighlight highlight && IsValid(highlight), propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnHoverHighlightChanged());

    /// <summary>
    /// What is highlighted under a mouse, a trackpad's pointer or a pen that hovers: the row, the column, the cell or several of them
    /// (default <see cref="SkUiDataGridHighlight.None"/>). The colors are the style's (<see cref="SkUiDataGridStyle.HoveredRowColor"/>). A
    /// finger highlights nothing.
    /// </summary>
    public SkUiDataGridHighlight HoverHighlight { get => (SkUiDataGridHighlight)GetValue(HoverHighlightProperty); set => SetValue(HoverHighlightProperty, value); }

    /// <summary>Sets <see cref="HoverHighlight"/>.</summary>
    public SkUiDataGrid SetHoverHighlight(SkUiDataGridHighlight value)
    {
        if (!IsValid(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, $"Not a value of {nameof(SkUiDataGridHighlight)}.");
        HoverHighlight = value;
        return this;
    }

    /// <summary>The highlights, once there were some.</summary>
    internal SkUiDataGridHoverMarks? HoverMarks => Body.HasHoverMarks ? Body.HoverMarks : null;

    private static bool IsValid(SkUiDataGridHighlight value) =>
        (value & ~(SkUiDataGridHighlight.Row | SkUiDataGridHighlight.Column | SkUiDataGridHighlight.Cell)) == 0;

    private void OnHoverHighlightChanged()
    {
        if (Needs(_hover, HoverHighlight != SkUiDataGridHighlight.None, Body.Rows.GestureRecognizers, CreateHover, out _hover) && _hover is null)
            _pointer = null; // nobody tells when it leaves
        UpdateHover();
    }

    private PointerGestureRecognizer CreateHover()
    {
        var hover = new PointerGestureRecognizer { Buttons = 0 }; // takes no part in presses
        hover.PointerMoved += (_, args) => MovePointer(args.GetPosition(Body.Rows));
        hover.PointerExited += (_, _) => MovePointer(null);
        return hover;
    }

    private void MovePointer(Point? inRows)
    {
        _pointer = inRows is { } position ? PositionInGrid(position) : null;
        UpdateHover();
    }

    /// <summary>Highlights what is under the pointer now.</summary>
    private void UpdateHover()
    {
        if (_pointer is null && HoverMarks is not { IsShown: true })
            return;
        var cell = _pointer is { } pointer ? GetCellAt(pointer) : null;
        Body.HoverMarks.Show(HoverHighlight, cell?.RowIndex ?? -1, cell is null ? -1 : Array.IndexOf(Body.Layout.Columns, cell.Value.Column));
    }

    private sealed partial class Parts
    {
        private SkUiDataGridHoverMarks? _hoverMarks;

        public bool HasHoverMarks => _hoverMarks is not null;

        public SkUiDataGridHoverMarks HoverMarks
        {
            get
            {
                if (_hoverMarks is null)
                    AddOverlay(_hoverMarks = new SkUiDataGridHoverMarks(_grid, Layout, Look, Scroller), Root.Children.IndexOf(Scroller) + 1); // under the focus ring
                return _hoverMarks;
            }
        }

        private void AddOverlay(SkUiDataGridOverlay overlay, int index)
        {
            var host = new SkUiCoreHost { InputTransparent = true }.SetContent(overlay);
            Grid.SetRow(host, 1);
            Root.Children.Insert(index, host);
        }
    }
}
