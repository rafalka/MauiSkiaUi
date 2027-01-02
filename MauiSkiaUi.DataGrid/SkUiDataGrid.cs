using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A table of an app's items: a row per item, a column per value, a header that stays at the top and leading columns that can stay at
/// the side. Rows are created for what shows and recycled, and within a row only the columns near the viewport have cells, so neither
/// many rows nor many columns cost more than what is on screen.
/// </summary>
/// <remarks>
/// <para>
/// It scrolls by itself, both ways, where it has a height: in a star row, or with a <see cref="VisualElement.HeightRequest"/>. Where it may
/// be as tall as it likes, on a page in a <see cref="SkUiScrollView"/> or with <see cref="View.VerticalOptions"/> <c>Start</c>, it is as tall
/// as its rows; the page then scrolls them, header included, and still only the rows on screen exist. An
/// <see cref="INotifyCollectionChanged"/> list is followed, and so are items that are <see cref="INotifyPropertyChanged"/>, both without
/// being kept alive or keeping the grid alive. Change a followed list on the UI thread.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// &lt;grid:SkUiDataGrid ItemsSource="{Binding Orders}" FrozenColumnCount="1"&gt;
///     &lt;grid:SkUiDataGridColumn Header="Customer" Binding="{Binding Customer}" Width="*" MinimumWidth="120" /&gt;
///     &lt;grid:SkUiDataGridColumn Header="Total" Binding="{Binding Total}" Format="N2" HorizontalTextAlignment="End" /&gt;
/// &lt;/grid:SkUiDataGrid&gt;
/// </code>
/// </example>
[ContentProperty(nameof(Columns))]
public partial class SkUiDataGrid : SkUiContentView
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiDataGridBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiDataGridBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiDataGrid);

    private const double DefaultRowHeight = 44;
    private const double DefaultHeaderGroupHeight = 32;

    // Created on first use: an implicit style applies inside the base constructor, before the constructor body.
    private Parts? _parts;
    private Parts Body => _parts ??= new Parts(this);

    private readonly HashSet<SkUiDataGridColumn> _attached = [];
    private bool _columnsChanged = true;
    private bool _widthsChanged; // only those: the cells stay as they are
    private bool _isWidthUnbounded; // where the grid was measured last
    private SkUiColorScheme? _scheme;  // the scheme it draws with, listened to for token changes

    /// <summary>How many items give a column as wide as its content its first width: about what shows at first.</summary>
    private const int MeasuredItems = 20;

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).OnItemsSourceChanged((IEnumerable?)value));

    /// <summary>Bindable property for <see cref="FrozenColumnCount"/>.</summary>
    public static readonly BindableProperty FrozenColumnCountProperty = BindableProperty.Create(nameof(FrozenColumnCount), typeof(int), BindableDeclaringType, 0,
        validateValue: static (_, value) => value is >= 0, propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnColumnsChanged());

    /// <summary>Bindable property for <see cref="RowHeight"/>.</summary>
    public static readonly BindableProperty RowHeightProperty = BindableProperty.Create(nameof(RowHeight), typeof(double), BindableDeclaringType, DefaultRowHeight,
        validateValue: static (_, value) => SkUiDataGridBindable.IsSize(value),
        propertyChanged: static (view, _, value) =>
        {
            ((SkUiDataGrid)view).Body.Rows.ItemExtent = (double)value;
            ((SkUiDataGrid)view).OnColumnsChanged(); // views from templates are measured for it
        });

    /// <summary>Bindable property for <see cref="HeaderHeight"/>.</summary>
    public static readonly BindableProperty HeaderHeightProperty = BindableProperty.Create(nameof(HeaderHeight), typeof(double), BindableDeclaringType, DefaultRowHeight,
        validateValue: static (_, value) => SkUiDataGridBindable.IsSize(value), propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnColumnsChanged());

    /// <summary>Bindable property for <see cref="HeaderGroupHeight"/>.</summary>
    public static readonly BindableProperty HeaderGroupHeightProperty = BindableProperty.Create(nameof(HeaderGroupHeight), typeof(double), BindableDeclaringType, DefaultHeaderGroupHeight,
        validateValue: static (_, value) => SkUiDataGridBindable.IsSize(value), propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnColumnsChanged());

    /// <summary>Bindable property for <see cref="GridStyle"/>.</summary>
    public static readonly BindableProperty GridStyleProperty = BindableProperty.Create(nameof(GridStyle), typeof(SkUiDataGridStyle), BindableDeclaringType, SkUiDataGridStyle.Default,
        validateValue: static (_, value) => value is SkUiDataGridStyle style && style.FindInvalidValue() is null, propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnStyleChanged());

    /// <summary>Creates a grid without columns.</summary>
    public SkUiDataGrid()
    {
        Columns = new ObservableCollection<SkUiDataGridColumn>();
        ((INotifyCollectionChanged)Columns).CollectionChanged += (_, _) => AttachColumns();
        Content = Body.Root;
        SkUiColorScheme.CurrentChanged += OnSchemeChanged; // weak: the scheme does not keep a grid alive
        ListenToScheme();
        UpdateHeaderGestures();
    }

    /// <summary>The columns, in order. Changes show at once; the scroll offset stays.</summary>
    public IList<SkUiDataGridColumn> Columns { get; }

    /// <summary>The items, one per row.</summary>
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>
    /// How many of the visible columns, from the leading side, stay in place while the others scroll (default 0). Keep them narrower than
    /// the grid. When it ends within a <see cref="SkUiDataGridColumn.HeaderGroup"/>, the rest of the group stays too.
    /// </summary>
    public int FrozenColumnCount { get => (int)GetValue(FrozenColumnCountProperty); set => SetValue(FrozenColumnCountProperty, value); }

    /// <summary>The height of every row in DIPs (default 44). Longer texts end in an ellipsis.</summary>
    public double RowHeight { get => (double)GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }

    /// <summary>The height of the header in DIPs (default 44).</summary>
    public double HeaderHeight { get => (double)GetValue(HeaderHeightProperty); set => SetValue(HeaderHeightProperty, value); }

    /// <summary>The height of the headers over groups of columns in DIPs (default 32), above <see cref="HeaderHeight"/>; nothing while no column has a <see cref="SkUiDataGridColumn.HeaderGroup"/>.</summary>
    public double HeaderGroupHeight { get => (double)GetValue(HeaderGroupHeightProperty); set => SetValue(HeaderGroupHeightProperty, value); }

    /// <summary>How the grid is drawn: fonts, colors, lines. What depends on an item is in <see cref="RowStyle"/> and <see cref="SkUiDataGridColumn.CellStyle"/>.</summary>
    public SkUiDataGridStyle GridStyle { get => (SkUiDataGridStyle)GetValue(GridStyleProperty); set => SetValue(GridStyleProperty, value); }

    /// <summary>
    /// The style of a row, from its item; <c>null</c>: as the others. Asked when a row shows an item and when the item says it changed
    /// (<see cref="INotifyPropertyChanged"/>); call <see cref="Refresh"/> when anything else it reads changes. Keep it fast, as it runs while
    /// scrolling.
    /// </summary>
    public Func<object, SkUiDataGridCellStyle?>? RowStyle
    {
        get;
        set
        {
            if (ReferenceEquals(field, value))
                return;
            OnPropertyChanging();
            field = value;
            OnPropertyChanged();
            ForgetContentWidths(); // bold is wider
            OnColumnsChanged();
            Body.Rows.RebindRows();
        }
    }

    /// <summary>
    /// Filters and sorts the items again and reads their values and styles: for a list or items that do not say when they change, and to
    /// put items that did in their place.
    /// </summary>
    public void Refresh()
    {
        ForgetContentWidths();
        OnColumnsChanged();
        Body.Rows.Refresh();
    }

    /// <summary>Sets <see cref="ItemsSource"/>.</summary>
    public SkUiDataGrid SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Adds a column after the others.</summary>
    public SkUiDataGrid AddColumn(SkUiDataGridColumn column) { Columns.Add(column); return this; }

    /// <summary>Sets <see cref="FrozenColumnCount"/>.</summary>
    public SkUiDataGrid SetFrozenColumnCount(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        FrozenColumnCount = value;
        return this;
    }

    /// <summary>Sets <see cref="RowHeight"/>.</summary>
    public SkUiDataGrid SetRowHeight(double value) { SkUiDataGridBindable.ThrowIfNotSize(value, nameof(value)); RowHeight = value; return this; }

    /// <summary>Sets <see cref="HeaderHeight"/>.</summary>
    public SkUiDataGrid SetHeaderHeight(double value) { SkUiDataGridBindable.ThrowIfNotSize(value, nameof(value)); HeaderHeight = value; return this; }

    /// <summary>Sets <see cref="HeaderGroupHeight"/>.</summary>
    public SkUiDataGrid SetHeaderGroupHeight(double value) { SkUiDataGridBindable.ThrowIfNotSize(value, nameof(value)); HeaderGroupHeight = value; return this; }

    /// <summary>Sets <see cref="GridStyle"/>.</summary>
    public SkUiDataGrid SetGridStyle(SkUiDataGridStyle value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.FindInvalidValue() is { } name)
            throw new ArgumentException($"The style's {name} cannot be drawn with.", nameof(value));
        GridStyle = value;
        return this;
    }

    /// <summary>Sets <see cref="RowStyle"/>.</summary>
    public SkUiDataGrid SetRowStyle(Func<object, SkUiDataGridCellStyle?>? value) { RowStyle = value; return this; }

    internal SkUiScrollView Scroller => Body.Scroller;
    internal SkUiDataGridRows Rows => Body.Rows;
    internal SkUiDataGridHeader Header => Body.Header;
    internal SkUiDataGridLayout ColumnLayout => Body.Layout;

    private void OnItemsSourceChanged(IEnumerable? source)
    {
        ForgetContentWidths();
        Body.Rows.SetSource(source);
        OnColumnsChanged();
        CheckEnd();
    }

    private void ForgetContentWidths()
    {
        foreach (var column in _attached)
            column.ForgetContentWidth();
    }

    private void OnStyleChanged()
    {
        Body.Look.Update(GridStyle, EffectiveColorScheme);
        ForgetContentWidths(); // for its font and padding
        OnColumnsChanged();
    }

    /// <inheritdoc />
    protected override void OnEffectiveLookChanged()
    {
        base.OnEffectiveLookChanged();
        OnSchemeChanged(this, EventArgs.Empty);
    }

    private void OnSchemeChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(_scheme, EffectiveColorScheme))
            return;
        ListenToScheme();
        OnSchemeTokensChanged(sender, e);
    }

    private void OnSchemeTokensChanged(object? sender, EventArgs e)
    {
        Body.Look.Update(GridStyle, EffectiveColorScheme);
        OnColumnsChanged();
    }

    private void ListenToScheme()
    {
        if (_scheme is not null)
            _scheme.Changed -= OnSchemeTokensChanged;
        _scheme = EffectiveColorScheme; // a subtree's own scheme, else the app's
        _scheme.Changed += OnSchemeTokensChanged; // weak, as CurrentChanged
    }

    /// <summary>Makes this grid the parent of its columns, so its binding context and resources reach them, and lets go of those that left.</summary>
    private void AttachColumns()
    {
        foreach (var column in _attached.ToArray())
        {
            if (Columns.Contains(column))
                continue;
            _attached.Remove(column);
            column.PropertyChanged -= OnColumnPropertyChanged;
            column.ActualWidth = 0;
            RemoveSort(column);
            if (ReferenceEquals(column.Parent, this)) // not when another grid took it
                column.Parent = null;
        }
        foreach (var column in Columns)
        {
            if (!_attached.Add(column))
                continue;
            column.Parent = this;
            SetInheritedBindingContext(column, BindingContext);
            column.PropertyChanged += OnColumnPropertyChanged;
        }
        OnColumnsChanged();
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        foreach (var column in _attached)
            SetInheritedBindingContext(column, BindingContext);
        ReselectEmptyView();
    }

    private void OnColumnPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(SkUiDataGridColumn.Header) or nameof(SkUiDataGridColumn.Format) or nameof(SkUiDataGridColumn.Value) or nameof(SkUiDataGridColumn.Binding)
                or nameof(SkUiDataGridColumn.CellStyle) or nameof(SkUiDataGridColumn.CellTemplate) or nameof(SkUiDataGridColumn.HeaderTemplate):
                if (args.PropertyName is nameof(SkUiDataGridColumn.Value) or nameof(SkUiDataGridColumn.Binding))
                    OnSortKeysChanged((SkUiDataGridColumn)sender!);
                goto case nameof(SkUiDataGridColumn.CanSort);
            case nameof(SkUiDataGridColumn.CanSort):
                ((SkUiDataGridColumn)sender!).ForgetContentWidth();
                OnColumnsChanged();
                break;
            case nameof(SkUiDataGridColumn.SortKey) or nameof(SkUiDataGridColumn.SortComparer):
                OnSortKeysChanged((SkUiDataGridColumn)sender!);
                break;
            case nameof(SkUiDataGridColumn.CanResize):
                Body.Header.UpdateMarks();
                break;
            case nameof(SkUiDataGridColumn.Width) or nameof(SkUiDataGridColumn.MinimumWidth) or nameof(SkUiDataGridColumn.MaximumWidth):
                _widthsChanged = true;
                ((IView)Body.Root).InvalidateMeasure();
                break;
            case nameof(SkUiDataGridColumn.HeaderGroup) or nameof(SkUiDataGridColumn.IsVisible) or nameof(SkUiDataGridColumn.HorizontalTextAlignment):
                OnColumnsChanged();
                break;
        }
    }

    /// <summary>
    /// Several changes are one: the columns are laid out again with the next layout. Asked for as a change inside the grid, which its
    /// surface lays out before its next frame; the page around it is asked only when the grid's own size changes.
    /// </summary>
    private void OnColumnsChanged()
    {
        _columnsChanged = true;
        KeepCurrentColumn();
        Body.HeaderHost.HeightRequest = HeaderHeight + (Columns?.Any(static column => column is { IsVisible: true, HeaderGroup: not null }) == true ? HeaderGroupHeight : 0); // no columns yet in the base constructor
        ((IView)Body.Root).InvalidateMeasure();
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        _isWidthUnbounded = double.IsPositiveInfinity(widthConstraint);
        UpdateColumns(widthConstraint);
        return base.MeasureContent(widthConstraint, heightConstraint);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        // The width the grid got, where it is not the one it was measured with.
        UpdateColumns(size.Width);
        base.ArrangeContent(size);
        // Arranging moves the offset too: to the right end at the start of a right-to-left grid, back in from beyond a new end. And it
        // shows what a scroll bar beside the rows takes.
        Body.TakeScrollBar(size.Width);
        UpdateColumns(size.Width);
        Body.RestoreOffset();
        RunScrollRequest();
        UpdateRing(); // the viewport can be another one
        UpdateHover();
        OnContentGrown();
        LoadAtEnd();
    }

    /// <summary>A cell needs a wider column: it gets it when nothing scrolls, so that no column moves under a finger or in a fling.</summary>
    private void OnContentGrown()
    {
        if (Body.Layout.HasGrown && !Body.Scroller.IsScrolling)
            ((IView)Body.Root).InvalidateMeasure(); // laid out again before the frame
    }

    private void UpdateColumns(double width)
    {
        var layout = Body.Layout;
        // Items came to a grid measured without any.
        if (Body.IsMeasuredEmpty && Body.Rows.ItemCount > 0)
        {
            ForgetContentWidths();
            Body.IsMeasuredEmpty = false;
            _columnsChanged = true;
        }
        var columnsChanged = _columnsChanged || _widthsChanged;
        if (columnsChanged)
            Body.KeepOffset(grows: false);
        _widthsChanged = false;
        if (_columnsChanged)
        {
            _columnsChanged = false;
            layout.SetColumns([.. Columns.Where(static column => column.IsVisible)], FrozenColumnCount, Body.Look.VerticalLine, GridStyle.GridLineThickness);
        }
        var grows = layout.HasGrown && !Body.Scroller.IsScrolling;
        if (columnsChanged || grows || Body.IsResizing(width, _isWidthUnbounded))
        {
            layout.SetSizing(_isWidthUnbounded);
            for (var column = 0; column < layout.Columns.Length; column++)
            {
                if (!layout.IsSizedByContent(column) || !double.IsNaN(layout.Columns[column].ContentWidth))
                    continue;
                Body.Header.MeasureContentWidth(layout.Columns[column], Body.Rows.FirstItems(MeasuredItems));
                Body.IsMeasuredEmpty |= Body.Rows.ItemCount == 0;
            }
            if (!columnsChanged)
                Body.KeepOffset(grows);
            Body.Resolve(width, _isWidthUnbounded);
            foreach (var column in Columns)
                if (!column.IsVisible)
                    column.ActualWidth = 0;
            for (var column = 0; column < layout.Columns.Length; column++)
                layout.Columns[column].ActualWidth = layout.WidthOf(column);
            Body.Scroll(width);
            Body.Update();
        }
        else if (Body.Scroll(width))
            Body.Update();
    }

    /// <summary>What the grid is made of.</summary>
    private sealed partial class Parts
    {
        private readonly SkUiDataGrid _grid;
        private double _width;
        private double _scrollBar;      // what a scroll bar that always shows takes of the width
        private double _resolvedWidth = double.NaN;
        private bool _resolvedUnbounded;
        private (double Offset, double[]? Starts)? _kept; // the offset to restore when the new widths are arranged

        public Parts(SkUiDataGrid grid)
        {
            _grid = grid;
            Layout = new SkUiDataGridLayout(grid.OnContentGrown);
            Look = new SkUiDataGridLook(grid.EffectiveColorScheme);
            Scroller = new SkUiScrollView { Orientation = ScrollOrientation.Both };
            Rows = new SkUiDataGridRows(grid, Layout, Look, Scroller) { ItemExtent = DefaultRowHeight };
            Scroller.Content = Content = new SkUiDataGridContent(Rows, Layout, Scroller);
            Header = new SkUiDataGridHeader(grid, Layout, Look, Scroller);
            HeaderHost = new SkUiDataGridRowView(grid, Header, Scroller) { HeightRequest = DefaultRowHeight };
            Root = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)], Children = { HeaderHost, Scroller } };
            Grid.SetRow(Scroller, 1);
            FollowLoadMore();
            Scroller.Scrolled += (_, _) =>
            {
                if (Scroll(_width))
                    Update();
                grid.UpdateHover(); // another cell is under the pointer
            };
            Scroller.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(SkUiScrollView.IsScrolling))
                    grid.OnContentGrown();
            };
        }

        public SkUiDataGridLayout Layout { get; }
        public SkUiDataGridLook Look { get; }
        public SkUiScrollView Scroller { get; }
        public SkUiDataGridRows Rows { get; }
        public SkUiDataGridContent Content { get; }
        public SkUiDataGridHeader Header { get; }
        public SkUiDataGridRowView HeaderHost { get; }
        public SkUiGrid Root { get; }

        /// <summary>Whether a column as wide as its content was measured while there were no items.</summary>
        public bool IsMeasuredEmpty { get; set; }

        /// <summary>Whether columns that follow the grid's width need it again.</summary>
        public bool IsResizing(double width, bool isUnbounded) =>
            Layout.HasStars && (isUnbounded != _resolvedUnbounded || (!isUnbounded && Math.Abs(width - _scrollBar - _resolvedWidth) >= SkUiDataGridLayout.Tolerance));

        public void Resolve(double width, bool isUnbounded)
        {
            _resolvedWidth = width - _scrollBar;
            _resolvedUnbounded = isUnbounded;
            var total = Layout.TotalWidth;
            Layout.Resolve(_resolvedWidth);
            if (Math.Abs(total - Layout.TotalWidth) >= SkUiDataGridLayout.Tolerance)
                ((IView)Rows).InvalidateMeasure(); // as wide as the columns, also without a row to say so
        }

        public void TakeScrollBar(double width) => _scrollBar = Math.Max(0, width - Scroller.ViewportSize.Width);

        /// <summary>
        /// Remembers the offset from the leading side before the widths change. <paramref name="grows"/>: columns grow by themselves,
        /// and the first one in view stays where it is.
        /// </summary>
        public void KeepOffset(bool grows)
        {
            if (Scroller.ViewportSize.Width > 0)
                _kept ??= (Layout.Offset, grows ? Layout.CopyStarts() : null);
        }

        /// <summary>Puts the offset back: right to left it is counted from the far end, which moves with the widths.</summary>
        public void RestoreOffset()
        {
            if (_kept is not { } kept)
                return;
            _kept = null;
            if (Scroller.IsScrolling)
                return; // a motion goes on from where it is
            var offset = Math.Clamp(kept.Starts is { } starts ? Layout.AnchoredOffset(starts, kept.Offset) : kept.Offset, 0, Layout.MaximumOffset);
            var physical = Layout.IsRightToLeft ? Layout.MaximumOffset - offset : offset;
            if (Math.Abs(physical - Scroller.ScrollX) >= SkUiDataGridLayout.Tolerance)
                Scroller.ScrollTo(physical, Scroller.ScrollY);
        }

        /// <summary>Takes the scroller's offset; returns whether the rows need an update.</summary>
        public bool Scroll(double width)
        {
            _width = width;
            var isRightToLeft = (((IVisualElementController)_grid).EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0;
            var viewport = width - _scrollBar;
            // Before the first layout: at the leading side.
            var offset = Scroller.ViewportSize.Width > 0 || !isRightToLeft ? Scroller.ScrollX : Math.Max(0, Layout.TotalWidth - viewport);
            var before = Layout.Viewport;
            var needsUpdate = Layout.Scroll(offset, viewport, isRightToLeft);
            if (Math.Abs(before - Layout.Viewport) >= SkUiDataGridLayout.Tolerance)
                Content.OnViewportChanged();
            return needsUpdate;
        }

        public void Update()
        {
            Header.Update(rebind: false);
            Rows.UpdateRows();
            Content.UpdateLinks();
            _grid.UpdateRing();
        }
    }
}
