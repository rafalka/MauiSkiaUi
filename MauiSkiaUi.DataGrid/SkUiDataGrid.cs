using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A table of an app's items: a row per item, a column per value, a header that stays at the top and leading columns that can stay at
/// the side. Rows are created for what shows and recycled, and within a row only the columns near the viewport have cells, so neither
/// many rows nor many columns cost more than what is on screen.
/// </summary>
/// <remarks>
/// <para>
/// It scrolls by itself, both ways: give it a height (a star row, a <see cref="VisualElement.HeightRequest"/>). An
/// <see cref="INotifyCollectionChanged"/> list is followed, and so are items that are <see cref="INotifyPropertyChanged"/>, both without
/// being kept alive or keeping the grid alive. Change a followed list on the UI thread.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// &lt;grid:SkUiDataGrid ItemsSource="{Binding Orders}" FrozenColumnCount="1"&gt;
///     &lt;grid:SkUiDataGridColumn Header="Customer" Binding="{Binding Customer}" Width="160" /&gt;
///     &lt;grid:SkUiDataGridColumn Header="Total" Binding="{Binding Total}" Format="N2" HorizontalTextAlignment="End" /&gt;
/// &lt;/grid:SkUiDataGrid&gt;
/// </code>
/// </example>
[ContentProperty(nameof(Columns))]
public class SkUiDataGrid : SkUiContentView
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiDataGridBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiDataGridBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiDataGrid);

    private const double DefaultRowHeight = 44;

    // Created on first use: an implicit style applies inside the base constructor, before the constructor body.
    private Parts? _parts;
    private Parts Body => _parts ??= new Parts(this);

    private readonly HashSet<SkUiDataGridColumn> _attached = [];
    private bool _columnsChanged = true;

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).OnItemsSourceChanged((IEnumerable?)value));

    /// <summary>Bindable property for <see cref="FrozenColumnCount"/>.</summary>
    public static readonly BindableProperty FrozenColumnCountProperty = BindableProperty.Create(nameof(FrozenColumnCount), typeof(int), BindableDeclaringType, 0,
        validateValue: static (_, value) => value is >= 0, propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnColumnsChanged());

    /// <summary>Bindable property for <see cref="RowHeight"/>.</summary>
    public static readonly BindableProperty RowHeightProperty = BindableProperty.Create(nameof(RowHeight), typeof(double), BindableDeclaringType, DefaultRowHeight,
        validateValue: static (_, value) => SkUiDataGridBindable.IsSize(value),
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).Body.Rows.ItemExtent = (double)value);

    /// <summary>Bindable property for <see cref="HeaderHeight"/>.</summary>
    public static readonly BindableProperty HeaderHeightProperty = BindableProperty.Create(nameof(HeaderHeight), typeof(double), BindableDeclaringType, DefaultRowHeight,
        validateValue: static (_, value) => SkUiDataGridBindable.IsSize(value),
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).Body.HeaderHost.HeightRequest = (double)value);

    /// <summary>Creates a grid without columns.</summary>
    public SkUiDataGrid()
    {
        Columns = new ObservableCollection<SkUiDataGridColumn>();
        ((INotifyCollectionChanged)Columns).CollectionChanged += (_, _) => AttachColumns();
        Content = Body.Root;
    }

    /// <summary>The columns, in order. Changes show at once; the scroll offset stays.</summary>
    public IList<SkUiDataGridColumn> Columns { get; }

    /// <summary>The items, one per row.</summary>
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>How many of the visible columns, from the leading side, stay in place while the others scroll (default 0). Keep them narrower than the grid.</summary>
    public int FrozenColumnCount { get => (int)GetValue(FrozenColumnCountProperty); set => SetValue(FrozenColumnCountProperty, value); }

    /// <summary>The height of every row in DIPs (default 44). Longer texts end in an ellipsis.</summary>
    public double RowHeight { get => (double)GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }

    /// <summary>The height of the header in DIPs (default 44).</summary>
    public double HeaderHeight { get => (double)GetValue(HeaderHeightProperty); set => SetValue(HeaderHeightProperty, value); }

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

    internal SkUiScrollView Scroller => Body.Scroller;
    internal SkUiDataGridRows Rows => Body.Rows;
    internal SkUiDataGridHeader Header => Body.Header;
    internal SkUiDataGridLayout ColumnLayout => Body.Layout;

    private void OnItemsSourceChanged(IEnumerable? source)
    {
        foreach (var column in _attached)
            column.ForgetItem();
        Body.Rows.SetSource(source);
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
            column.ForgetItem();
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
    }

    private void OnColumnPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(SkUiDataGridColumn.Header) or nameof(SkUiDataGridColumn.Width) or nameof(SkUiDataGridColumn.IsVisible)
            or nameof(SkUiDataGridColumn.Format) or nameof(SkUiDataGridColumn.HorizontalTextAlignment) or nameof(SkUiDataGridColumn.Value) or nameof(SkUiDataGridColumn.Binding))
            OnColumnsChanged();
    }

    /// <summary>
    /// Several changes are one: the columns are laid out again with the next layout. Asked for as a change inside the grid, which its
    /// surface lays out before its next frame; the page around it is asked only when the grid's own size changes.
    /// </summary>
    private void OnColumnsChanged()
    {
        _columnsChanged = true;
        ((IView)Body.Root).InvalidateMeasure();
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        UpdateColumns(widthConstraint);
        return base.MeasureContent(widthConstraint, heightConstraint);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        // The width the grid got, where it is not the one it was measured with.
        UpdateColumns(size.Width);
        base.ArrangeContent(size);
        // Arranging moves the offset too: to the right end at the start of a right-to-left grid, back in from beyond a new end.
        UpdateColumns(size.Width);
    }

    private void UpdateColumns(double width)
    {
        if (_columnsChanged)
        {
            _columnsChanged = false;
            Body.Layout.SetColumns([.. Columns.Where(static column => column.IsVisible)], FrozenColumnCount);
            Body.Scroll(width);
            Body.Update();
        }
        else if (Body.Scroll(width))
            Body.Update();
    }

    /// <summary>What the grid is made of.</summary>
    private sealed class Parts
    {
        private readonly SkUiDataGrid _grid;
        private double _width;

        public Parts(SkUiDataGrid grid)
        {
            _grid = grid;
            Layout = new SkUiDataGridLayout();
            Scroller = new SkUiScrollView { Orientation = ScrollOrientation.Both };
            Rows = new SkUiDataGridRows(grid, Layout, Scroller) { ItemExtent = DefaultRowHeight };
            Scroller.Content = Rows;
            Header = new SkUiDataGridHeader(Layout, Scroller);
            HeaderHost = new SkUiCoreHost { HeightRequest = DefaultRowHeight }.SetContent(Header);
            Root = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)], Children = { HeaderHost, Scroller } };
            Grid.SetRow(Scroller, 1);
            Scroller.Scrolled += (_, _) =>
            {
                if (Scroll(_width))
                    Update();
            };
        }

        public SkUiDataGridLayout Layout { get; }
        public SkUiScrollView Scroller { get; }
        public SkUiDataGridRows Rows { get; }
        public SkUiDataGridHeader Header { get; }
        public SkUiCoreHost HeaderHost { get; }
        public SkUiGrid Root { get; }

        /// <summary>Takes the scroller's offset; returns whether the rows need an update.</summary>
        public bool Scroll(double width)
        {
            _width = width;
            var isRightToLeft = (((IVisualElementController)_grid).EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0;
            // What the scroller shows, which a scroll bar beside it makes narrower; before its first layout, the grid's width at the leading side.
            var isLaidOut = Scroller.ViewportSize.Width > 0;
            var viewport = isLaidOut ? Math.Min(width, Scroller.ViewportSize.Width) : width;
            var offset = isLaidOut || !isRightToLeft ? Scroller.ScrollX : Math.Max(0, Layout.TotalWidth - viewport);
            return Layout.Scroll(offset, viewport, isRightToLeft);
        }

        public void Update()
        {
            Header.Update(rebind: false);
            Rows.UpdateRows();
        }
    }
}
