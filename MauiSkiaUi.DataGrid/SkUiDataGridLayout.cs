namespace MauiSkiaUi.DataGrid;

/// <summary>
/// Where the columns are, and which of them have cells: the one place that knows, used by the header and every row. Distances run from
/// the leading side (the right one in right to left).
/// </summary>
internal sealed class SkUiDataGridLayout
{
    /// <summary>
    /// How far beyond the viewport columns have cells already, in DIPs: the render thread scrolls on while the UI thread makes the next
    /// ones. The fastest flick goes 50 DIPs per frame at 60 Hz.
    /// </summary>
    internal const double Margin = 200;

    /// <summary>How many columns past the margin keep their cells until the next one comes, which takes one of them over.</summary>
    private const int Kept = 2;

    private double[] _starts = [0];
    private double _offset;
    private double _viewport;

    /// <summary>The visible columns, in order.</summary>
    public SkUiDataGridColumn[] Columns { get; private set; } = [];

    /// <summary>Changes with everything the cells are made from: columns, their readers and their widths.</summary>
    public int Version { get; private set; }

    /// <summary>How many of <see cref="Columns"/> are frozen.</summary>
    public int FrozenCount { get; private set; }

    public double FrozenWidth => _starts[FrozenCount];

    public double TotalWidth => _starts[^1];

    /// <summary>The width of the columns that scroll.</summary>
    public double ScrollingWidth => TotalWidth - FrozenWidth;

    public bool IsRightToLeft { get; private set; }

    /// <summary>The scroller's largest horizontal offset, where a right-to-left grid starts.</summary>
    public double MaximumOffset => Math.Max(0, TotalWidth - _viewport);

    /// <summary>The first scrolling column that has cells.</summary>
    public int First { get; private set; }

    /// <summary>The column after the last that has cells.</summary>
    public int End { get; private set; }

    public double StartOf(int column) => _starts[column];

    public double WidthOf(int column) => _starts[column + 1] - _starts[column];

    public void SetColumns(SkUiDataGridColumn[] columns, int frozenCount)
    {
        Columns = columns;
        FrozenCount = Math.Min(frozenCount, columns.Length);
        _starts = new double[columns.Length + 1];
        for (var column = 0; column < columns.Length; column++)
            _starts[column + 1] = _starts[column] + columns[column].Width;
        Version++;
        (First, End) = (FrozenCount, FrozenCount); // what was kept counted other columns
        UpdateWindow();
    }

    /// <summary>Takes the scroller's physical offset and the width it shows; returns whether the rows need an update: other columns need cells, or the links another range.</summary>
    public bool Scroll(double scrollX, double viewport, bool isRightToLeft)
    {
        var range = (MaximumOffset, IsRightToLeft);
        _viewport = double.IsFinite(viewport) ? Math.Max(0, viewport) : TotalWidth;
        IsRightToLeft = isRightToLeft;
        _offset = isRightToLeft ? MaximumOffset - scrollX : scrollX;
        return UpdateWindow() | range != (MaximumOffset, IsRightToLeft); // both, always
    }

    private bool UpdateWindow()
    {
        var first = FrozenCount;
        var end = FrozenCount;
        // Nothing scrolls into view where the frozen columns take it all.
        if (_viewport > FrozenWidth)
        {
            first = Math.Max(FrozenCount, ColumnAt(_offset + FrozenWidth - Margin));
            end = Math.Min(Columns.Length, ColumnAt(_offset + _viewport + Margin) + 1);
        }
        // A column coming near is worth updating every row for, one leaving is not.
        if (first >= First && end <= End && End - First <= end - first + Kept)
            return false;
        (First, End) = (first, end);
        return true;
    }

    /// <summary>The column at a distance from the leading side; the first or last one beyond them.</summary>
    private int ColumnAt(double distance)
    {
        var index = Array.BinarySearch(_starts, distance);
        return Math.Clamp(index >= 0 ? index : ~index - 1, 0, Math.Max(0, Columns.Length - 1));
    }
}
