namespace MauiSkiaUi.DataGrid;

/// <summary>What the row after the last one shows: a button to load more and a spinner while loading, or the app's view.</summary>
internal sealed class SkUiDataGridLoadMoreView : SkUiDataGridMessage
{
    private const double DefaultPadding = 8;
    private readonly SkUiDataGrid _grid;
    private DataTemplate? _template;
    private SkUiButton? _button;
    private SkUiActivityIndicator? _spinner;

    public SkUiDataGridLoadMoreView(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiScrollView scroller) : base(new TapArea(grid), layout, scroller)
    {
        _grid = grid;
        Update();
    }

    /// <summary>Shows the grid's template, or whether it is loading.</summary>
    public void Update()
    {
        if (_grid.LoadMoreTemplate is { } template)
        {
            if (ReferenceEquals(template, _template))
                return; // the app's view shows by itself whether it is loading
            _template = template;
            Host.Padding = 0;
            Host.Content = template.CreateContent() as ISkUiView
                ?? throw new InvalidOperationException($"{nameof(SkUiDataGrid.LoadMoreTemplate)} of {nameof(SkUiDataGrid)} must create drawn (SkUi*) views; put native views inside an SkUiMauiContentView.");
            return;
        }
        _template = null;
        Host.Padding = DefaultPadding;
        var isActive = _grid.IsLoadMoreActive;
        if (isActive && _button is { IsFocused: true })
            _grid.Focus(); // the button goes, and the keys go on in the rows
        if (isActive)
            _spinner ??= new SkUiActivityIndicator { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        _spinner?.IsRunning = isActive;
        ISkUiView? content = isActive ? _spinner : _grid.LoadMoreMode == SkUiLoadMoreMode.Manual ? _button ??= CreateButton() : null;
        if (!ReferenceEquals(Host.Content, content))
            Host.Content = content;
    }

    private SkUiButton CreateButton()
    {
        var button = new SkUiButton { Text = SkUiStrings.Current.LoadMoreText, HorizontalOptions = LayoutOptions.Center };
        button.Clicked += (_, _) => _grid.LoadMore();
        SkUiStrings.CurrentChanged += OnStringsChanged; // weak: the app-wide event does not keep the grid alive
        return button;
    }

    private void OnStringsChanged(object? sender, EventArgs args) => _button!.Text = SkUiStrings.Current.LoadMoreText;

    /// <summary>A tap beside what takes taps itself loads too, in a view of the app's.</summary>
    private sealed class TapArea(SkUiDataGrid grid) : SkUiContentView
    {
        protected override bool HandlesTap => grid is { LoadMoreTemplate: not null, LoadMoreMode: SkUiLoadMoreMode.Manual, IsLoadMoreActive: false };

        protected override void OnTapped(SkUiTappedEventArgs args)
        {
            base.OnTapped(args);
            grid.LoadMore();
        }
    }
}
