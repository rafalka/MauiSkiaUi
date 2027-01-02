namespace MauiSkiaUi.DataGrid;

/// <summary>
/// How wide the columns are, where they are, and which of them have cells: the one place that knows, used by the header and every
/// row. Distances run from the leading side (the right one in right to left).
/// </summary>
/// <param name="onGrown">Told when a cell wants its column wider, also outside a layout of the grid: a scroll makes rows by itself.</param>
internal sealed class SkUiDataGridLayout(Action onGrown)
{
    /// <summary>
    /// How far beyond the viewport columns have cells already, in DIPs: the render thread scrolls on while the UI thread makes the next
    /// ones. The fastest flick goes 50 DIPs per frame at 60 Hz.
    /// </summary>
    internal const double Margin = 200;

    /// <summary>How many columns past the margin keep their cells until the next one comes, which takes one of them over.</summary>
    private const int Kept = 2;

    /// <summary>Widths closer than this are one: sums of shares are not exact.</summary>
    internal const double Tolerance = 0.001;

    private double[] _starts = [0];
    private double[] _widths = []; // the next ones, while they are resolved
    private bool[] _sizedByContent = [];
    private double _viewport;
    private double _line;
    private double _frozenLine;

    /// <summary>Neighboring columns with one header over theirs: from <paramref name="First"/> to before <paramref name="End"/>.</summary>
    public readonly record struct HeaderGroup(string Text, int First, int End);

    /// <summary>The groups of the visible columns, in order.</summary>
    public HeaderGroup[] Groups { get; private set; } = [];

    /// <summary>The visible columns, in order.</summary>
    public SkUiDataGridColumn[] Columns { get; private set; } = [];

    /// <summary>Changes with everything the cells are made from: the columns and how they are read.</summary>
    public int Version { get; private set; }

    /// <summary>Changes with the widths.</summary>
    public int WidthVersion { get; private set; }

    /// <summary>How many of <see cref="Columns"/> are frozen.</summary>
    public int FrozenCount { get; private set; }

    /// <summary>Whether a column shares what the others leave of the viewport, so that the widths follow it.</summary>
    public bool HasStars { get; private set; }

    /// <summary>Whether a cell wants its column wider than it is (<see cref="ReportContent"/>).</summary>
    public bool HasGrown { get; private set; }

    public double FrozenWidth => _starts[FrozenCount];

    public double TotalWidth => _starts[^1];

    /// <summary>The width of the columns that scroll.</summary>
    public double ScrollingWidth => TotalWidth - FrozenWidth;

    public bool IsRightToLeft { get; private set; }

    /// <summary>The width the rows show in.</summary>
    public double Viewport => _viewport;

    /// <summary>How far the columns are scrolled from the leading side.</summary>
    public double Offset { get; private set; }

    /// <summary>The scroller's largest horizontal offset, where a right-to-left grid starts.</summary>
    public double MaximumOffset => Math.Max(0, TotalWidth - _viewport);

    /// <summary>The first scrolling column that has cells.</summary>
    public int First { get; private set; }

    /// <summary>The column after the last that has cells.</summary>
    public int End { get; private set; }

    public double StartOf(int column) => _starts[column];

    public double WidthOf(int column) => _starts[column + 1] - _starts[column];

    /// <summary>Whether the column is as wide as its content.</summary>
    public bool IsSizedByContent(int column) => _sizedByContent[column];

    /// <summary>What a column gives of its width to the line after it: there is one after the last frozen column whatever the others have.</summary>
    public double LineOf(int column) => HasFrozenLine && column == FrozenCount - 1 ? _frozenLine : _line;

    /// <summary>Whether a line shows where the frozen columns cut the others off.</summary>
    public bool HasFrozenLine => FrozenCount > 0 && FrozenCount < Columns.Length;

    /// <summary>
    /// Takes other columns, or the same ones read another way, and the thickness of the lines after a column and after the last frozen
    /// one. The widths are to be resolved again.
    /// </summary>
    public void SetColumns(SkUiDataGridColumn[] columns, int frozenCount, double line, double frozenLine)
    {
        _line = line;
        _frozenLine = frozenLine;
        Columns = columns;
        Groups = FindGroups(columns);
        FrozenCount = Math.Min(frozenCount, columns.Length);
        foreach (var group in Groups)
            if (FrozenCount > group.First && FrozenCount < group.End)
                FrozenCount = group.End; // one header cannot both stay and scroll
        _starts = new double[columns.Length + 1];
        _widths = new double[columns.Length];
        _sizedByContent = new bool[columns.Length];
        Version++;
    }

    private static HeaderGroup[] FindGroups(SkUiDataGridColumn[] columns)
    {
        var groups = new List<HeaderGroup>();
        for (var column = 0; column < columns.Length; column++)
        {
            if (columns[column].HeaderGroup is not { } text)
                continue;
            if (groups.Count > 0 && groups[^1] is var last && last.End == column && last.Text == text)
                groups[^1] = last with { End = column + 1 };
            else
                groups.Add(new HeaderGroup(text, column, column + 1));
        }
        return [.. groups];
    }

    /// <summary>Decides which columns are as wide as their content: star ones too where there is no width to share.</summary>
    public void SetSizing(bool isUnbounded)
    {
        HasStars = false;
        for (var column = 0; column < Columns.Length; column++)
        {
            var width = Columns[column].Width;
            HasStars |= width.IsStar;
            var isSizedByContent = width.IsAuto || (isUnbounded && width.IsStar);
            if (_sizedByContent[column] == isSizedByContent)
                continue;
            _sizedByContent[column] = isSizedByContent;
            WidthVersion++; // its cells are measured another way, whatever its width
        }
    }

    /// <summary>Gives the columns their widths, the star ones from what the others leave of <paramref name="available"/>.</summary>
    public void Resolve(double available)
    {
        HasGrown = false;
        var viewport = available;
        var stars = 0;
        for (var column = 0; column < Columns.Length; column++)
        {
            var source = Columns[column];
            if (source.Width.IsStar && !_sizedByContent[column])
            {
                _widths[column] = double.NaN; // not shared out yet
                stars++;
            }
            else
            {
                _widths[column] = source.Clamp(_sizedByContent[column] ? source.ContentWidth + LineOf(column) : source.Width.Value);
                available -= _widths[column];
            }
        }
        while (stars > 0)
            ShareOut(ref available, ref stars);

        var changed = false;
        var start = 0d;
        for (var column = 0; column < Columns.Length; column++)
        {
            changed |= Math.Abs(WidthOf(column) - _widths[column]) >= Tolerance;
            _widths[column] += start; // the end of the column
            start = _widths[column];
        }
        // Shares that fill the viewport fill it exactly: nothing is left to scroll by.
        if (HasStars && Math.Abs(start - viewport) < Tolerance)
            _widths[^1] = viewport;
        if (changed)
        {
            _widths.CopyTo(_starts, 1);
            WidthVersion++;
        }
        (First, End) = (FrozenCount, FrozenCount); // what was kept counted other columns or widths
        UpdateWindow();
    }

    /// <summary>
    /// One round: the star columns share <paramref name="available"/> by their weights. When that puts some beyond a limit, those
    /// take it, and the others share the rest in the next round. Of the two limits, the one that changes more
    /// goes first, so that what it gives or takes counts for the others.
    /// </summary>
    private void ShareOut(ref double available, ref int stars)
    {
        double weights = 0, below = 0, above = 0;
        for (var column = 0; column < Columns.Length; column++)
            if (double.IsNaN(_widths[column]))
                weights += Columns[column].Width.Value;
        var unit = Math.Max(0, available) / weights;
        for (var column = 0; column < Columns.Length; column++)
        {
            if (!double.IsNaN(_widths[column]))
                continue;
            var share = Columns[column].Width.Value * unit;
            var change = Columns[column].Clamp(share) - share;
            below += Math.Max(0, change);
            above += Math.Max(0, -change);
        }
        var limited = below > 0 || above > 0;
        for (var column = 0; column < Columns.Length; column++)
        {
            if (!double.IsNaN(_widths[column]))
                continue;
            var share = Columns[column].Width.Value * unit;
            var width = Columns[column].Clamp(share);
            if (limited && !(below >= above ? width > share : width < share))
                continue;
            _widths[column] = width;
            stars--;
            if (limited)
                available -= width;
        }
    }

    /// <summary>Takes the width the content of a cell needs, without the line after it. The column gets it with the next <see cref="Resolve"/>.</summary>
    public void ReportContent(int column, double width)
    {
        var source = Columns[column];
        if (!source.TakeContentWidth(width))
            return;
        if (HasGrown || source.Clamp(source.ContentWidth + LineOf(column)) <= WidthOf(column) + Tolerance)
            return;
        HasGrown = true;
        onGrown();
    }

    /// <summary>The offset that keeps the first column in view where it is, after columns before it got other widths.</summary>
    public double AnchoredOffset(double[] before, double offset)
    {
        var column = FrozenCount;
        while (column < Columns.Length - 1 && before[column + 1] - before[FrozenCount] <= offset)
            column++;
        return column >= Columns.Length ? offset : offset + (_starts[column] - FrozenWidth) - (before[column] - before[FrozenCount]);
    }

    /// <summary>A copy of where the columns start, for <see cref="AnchoredOffset"/>.</summary>
    public double[] CopyStarts() => [.. _starts];

    /// <summary>Takes the scroller's physical offset and the width it shows; returns whether the rows need an update: other columns need cells, or the links another range.</summary>
    public bool Scroll(double scrollX, double viewport, bool isRightToLeft)
    {
        var range = (MaximumOffset, IsRightToLeft);
        _viewport = double.IsFinite(viewport) ? Math.Max(0, viewport) : TotalWidth;
        IsRightToLeft = isRightToLeft;
        Offset = isRightToLeft ? MaximumOffset - scrollX : scrollX;
        return UpdateWindow() | range != (MaximumOffset, IsRightToLeft); // both, always
    }

    private bool UpdateWindow()
    {
        var first = FrozenCount;
        var end = FrozenCount;
        // Nothing scrolls into view where the frozen columns take it all.
        if (_viewport > FrozenWidth)
        {
            first = Math.Max(FrozenCount, ColumnAt(Offset + FrozenWidth - Margin));
            end = Math.Min(Columns.Length, ColumnAt(Offset + _viewport + Margin) + 1);
        }
        // A column coming near is worth updating every row for, one leaving is not.
        if (first >= First && end <= End && End - First <= end - first + Kept)
            return false;
        (First, End) = (first, end);
        return true;
    }

    /// <summary>The column that shows at a distance from the left side of the rows; -1: none.</summary>
    public int ColumnAtPoint(double x)
    {
        if (x < 0 || x >= _viewport)
            return -1;
        var distance = IsRightToLeft ? _viewport - x : x;
        if (distance >= FrozenWidth)
            distance += Offset;
        return distance < TotalWidth ? ColumnAt(distance) : -1;
    }

    /// <summary>
    /// The column whose far edge shows nearest to a distance from the left side of the rows, within <paramref name="reach"/>; -1: none.
    /// Of two at one place the later one, which a drag can make wide again.
    /// </summary>
    public int EdgeAt(double x, double reach, Func<SkUiDataGridColumn, bool> canDrag)
    {
        var distance = IsRightToLeft ? _viewport - x : x;
        var nearest = -1;
        for (var column = 0; column < End; column = column == FrozenCount - 1 ? Math.Max(First, FrozenCount) : column + 1)
        {
            var edge = StartOf(column + 1) - (column < FrozenCount ? 0 : Offset);
            if ((column >= FrozenCount && edge <= FrozenWidth) || Math.Abs(edge - distance) > reach || !canDrag(Columns[column]))
                continue;
            nearest = column;
            reach = Math.Abs(edge - distance);
        }
        return nearest;
    }

    /// <summary>Where a column is now, from the left side of the rows.</summary>
    public double LeftOf(int column)
    {
        var start = StartOf(column) - (column < FrozenCount ? 0 : Offset);
        return IsRightToLeft ? _viewport - start - WidthOf(column) : start;
    }

    /// <summary>The column at a distance from the leading side; the first or last one beyond them.</summary>
    private int ColumnAt(double distance)
    {
        var index = Array.BinarySearch(_starts, distance);
        return Math.Clamp(index >= 0 ? index : ~index - 1, 0, Math.Max(0, Columns.Length - 1));
    }
}
