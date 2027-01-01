using MauiSkiaUi.Rendering;
using System.Windows.Input;

namespace MauiSkiaUi;

/// <summary>What a list asking for more items through <see cref="SkUiLoadMore"/> gives it.</summary>
internal interface ISkUiLoadMoreOwner
{
    /// <summary>The number of items the list has now.</summary>
    int LoadMoreItemCount { get; }

    /// <summary>Whether the end the list loads more at (<see cref="SkUiLoadMore.Position"/>) shows, or the list has no items.</summary>
    bool LoadMoreEndShows { get; }

    /// <summary>Whether someone listens to the list's <c>LoadingMore</c> event.</summary>
    bool HasLoadingMoreHandlers { get; }

    /// <summary>Writes the list's <c>IsLoadMoreActive</c> as the control's own value (<c>WriteBack</c>).</summary>
    void WriteLoadMoreActive(bool value);

    /// <summary>Raises the list's <c>LoadingMore</c> event.</summary>
    void RaiseLoadingMore();

    /// <summary>A setting changed: <see cref="SkUiLoadMore.Check"/> now, or after a layout pass in progress.</summary>
    void RequestLoadMoreCheck();

    /// <summary>Attaches the load-more row the first time it shows (the list places and lays it out).</summary>
    void AdoptLoadMoreRow(SkUiView row);

    /// <summary>The row's content where the list makes it itself, instead of the template or the default; it takes its own taps.</summary>
    ISkUiView? CreateLoadMoreContent() => null;

    /// <summary>The row was shown, hidden or moved to the other end, or the mode or position changed: anchoring, a new layout.</summary>
    void OnLoadMoreRowChanged();
}

/// <summary>
/// Load-more for a list (1.20 L3): the collection view, the virtual stack and so the virtual scroll view. Holds the values of
/// the list's load-more properties (copied in by their change callbacks), decides when to ask for more items, and
/// creates the load-more row, which the list places at the start or the end of its items.
/// </summary>
internal sealed class SkUiLoadMore(ISkUiLoadMoreOwner owner, string ownerName)
{
    private SkUiWeakListener<SkUiLoadMore>? _commandListener;
    private bool _running;
    private bool _recheck;
    private int _itemsAtLoadMore; // the item count when the list last asked for more
    private RowState _notified; // what the list was last told about the row

    /// <summary>What the list lays out and anchors by: the row, its state and place, and the mode and position.</summary>
    private readonly record struct RowState(bool Exists, bool Visible, bool Active, SkUiLoadMoreMode Mode, SkUiLoadMorePosition Position, ISkUiView? Content);

    public SkUiLoadMoreMode Mode { get; private set; }

    public SkUiLoadMorePosition Position { get; private set; }

    public ICommand? Command { get; private set; }

    public object? Parameter { get; private set; }

    public DataTemplate? Template { get; private set; }

    /// <summary>The list's <c>IsLoadMoreActive</c>.</summary>
    public bool IsActive { get; private set; }

    /// <summary>The user dragged the list since its items were replaced (<see cref="SkUiLoadMoreMode.AutoOnUserScroll"/>).</summary>
    public bool UserScrolled { get; set; }

    /// <summary>The load-more row, once created (it shows while <see cref="IsRowVisible"/>).</summary>
    public SkUiContentView? Row { get; private set; }

    /// <summary>Whether the row exists and shows.</summary>
    public bool IsRowVisible => Row is { IsVisible: true };

    /// <summary>The row goes before the first item.</summary>
    public bool AtStart => Position == SkUiLoadMorePosition.Start;

    /// <summary>What shows stays in place when items are inserted at the start, also while the start shows: loading at the start.</summary>
    public bool AnchorsAtStart => Mode != SkUiLoadMoreMode.None && AtStart;

    /// <summary>Whether more can load: the command can execute (without a command, when someone listens to <c>LoadingMore</c>).</summary>
    private bool CanLoadMore => Command is { } command ? command.CanExecute(Parameter) : owner.HasLoadingMoreHandlers;

    /// <summary>The row's content is the list's own (<see cref="ISkUiLoadMoreOwner.CreateLoadMoreContent"/>).</summary>
    private bool _isContentOwn;

    /// <summary>The row takes taps: manual mode, not loading.</summary>
    public bool Tappable => Mode == SkUiLoadMoreMode.Manual && !IsActive && !_isContentOwn;

    public void SetMode(SkUiLoadMoreMode value)
    {
        Mode = value;
        UpdateRow();
        owner.RequestLoadMoreCheck();
    }

    public void SetPosition(SkUiLoadMorePosition value)
    {
        Position = value;
        UpdateRow();
        owner.RequestLoadMoreCheck(); // an automatic mode now watches the other end
    }

    public void SetCommand(ICommand? value)
    {
        Command = value;
        _commandListener ??= new SkUiWeakListener<SkUiLoadMore>(this, static (loadMore, change) =>
        {
            if (change.Kind == SkUiChangeKind.CanExecute)
                loadMore.OnCanLoadMoreChanged();
        });
        _commandListener.Listen(value);
        OnCanLoadMoreChanged();
    }

    public void SetParameter(object? value)
    {
        Parameter = value;
        OnCanLoadMoreChanged();
    }

    public void SetTemplate(DataTemplate? value)
    {
        Template = value;
        if (Row is { } row)
            row.Content = null;
        UpdateRow();
    }

    public void SetActive(bool value)
    {
        IsActive = value;
        UpdateRow();
        // Done: once the new items are laid out, the end may still show (a short page): ask again then. Only when items
        // came: an empty answer would otherwise be asked again after every layout (scrolling, or a new command or
        // parameter, still asks).
        if (!value && owner.LoadMoreItemCount != _itemsAtLoadMore)
            _recheck = true;
    }

    /// <summary>The command, its parameter or its <c>CanExecute</c> changed: the row, and an automatic load if the end shows.</summary>
    public void OnCanLoadMoreChanged()
    {
        UpdateRow();
        owner.RequestLoadMoreCheck();
    }

    /// <summary>The first listener of <c>LoadingMore</c> came or the last one went: without a command, the manual row shows by it.</summary>
    public void OnHandlersChanged() => UpdateRow();

    /// <summary>Asks for more items now (the row's tap, or the end reached): <c>IsLoadMoreActive</c>, the event, the command.</summary>
    public void Run()
    {
        if (Mode == SkUiLoadMoreMode.None || IsActive || !CanLoadMore || _running)
            return;
        _running = true;
        _itemsAtLoadMore = owner.LoadMoreItemCount;
        try
        {
            owner.WriteLoadMoreActive(true);
            owner.RaiseLoadingMore();
            if (Command is { } command && command.CanExecute(Parameter))
                command.Execute(Parameter);
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>Automatic modes: asks for more when the load-more end of the items shows (or there are none).</summary>
    public void Check()
    {
        if (Mode is not (SkUiLoadMoreMode.Auto or SkUiLoadMoreMode.AutoOnUserScroll) || IsActive || _running)
            return;
        if (Mode == SkUiLoadMoreMode.AutoOnUserScroll && !UserScrolled)
            return;
        if (owner.LoadMoreEndShows && CanLoadMore)
            Run();
    }

    /// <summary>After a layout: a check left for when the items loaded have been laid out.</summary>
    public void Recheck()
    {
        if (!_recheck)
            return;
        _recheck = false;
        Check();
    }

    /// <summary>Shows, hides and updates the row (created the first time it shows).</summary>
    private void UpdateRow()
    {
        var visible = Mode != SkUiLoadMoreMode.None && (IsActive || (Mode == SkUiLoadMoreMode.Manual && CanLoadMore));
        if (visible || Row is not null)
        {
            if (Row is null)
            {
                Row = new SkUiLoadMoreRow(this);
                owner.AdoptLoadMoreRow(Row);
            }
            var row = Row;
            if (row.Content is null)
            {
                var own = owner.CreateLoadMoreContent();
                _isContentOwn = own is not null;
                row.Content = own ?? (Template is { } template ? CreateFromTemplate(template) : new SkUiLoadMoreDefaultView(this));
            }
            (row.Content as SkUiLoadMoreDefaultView)?.Show(manual: Mode == SkUiLoadMoreMode.Manual, IsActive);
            if (row.IsVisible != visible)
                row.IsVisible = visible;
        }
        // Only a change: CanExecuteChanged may be raised often without changing anything (each would lay the list out again).
        var state = new RowState(Row is not null, visible, IsActive, Mode, Position, Row?.Content);
        if (state == _notified)
            return;
        _notified = state;
        owner.OnLoadMoreRowChanged();
    }

    private ISkUiView CreateFromTemplate(DataTemplate template) =>
        template.CreateContent() as ISkUiView
        ?? throw new InvalidOperationException($"LoadMoreTemplate of {ownerName} must create drawn (SkUi*) views; put native views inside an SkUiMauiContentView.");
}

/// <summary>The load-more row's host: in manual mode a tap on it loads (views inside keep their taps).</summary>
internal sealed class SkUiLoadMoreRow(SkUiLoadMore loadMore) : SkUiContentView
{
    protected override bool HandlesTap => loadMore.Tappable && Content is not SkUiLoadMoreDefaultView;

    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.AutomationIdRoot = Content as ISkUiRenderable;
    }

    protected override void OnTapped(SkUiTappedEventArgs args)
    {
        RaiseTapped(args);
        loadMore.Run();
    }
}

/// <summary>The default load-more row: a "Load more" button (manual mode; its text follows <see cref="SkUiStrings"/>), a spinner while loading.</summary>
internal sealed class SkUiLoadMoreDefaultView : SkUiContentView
{
    private readonly SkUiButton _button;
    private readonly SkUiActivityIndicator _spinner = new() { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };

    public SkUiLoadMoreDefaultView(SkUiLoadMore loadMore)
    {
        Padding = new Thickness(8);
        _button = new SkUiButton { Text = SkUiStrings.Current.LoadMoreText, HorizontalOptions = LayoutOptions.Center };
        _button.Clicked += (_, _) => loadMore.Run();
        // Weak: the app-wide event does not keep the list alive.
        SkUiStrings.CurrentChanged += OnStringsChanged;
    }

    // The texts change on the UI thread (SkUiStrings).
    private void OnStringsChanged(object? sender, EventArgs args) => _button.Text = SkUiStrings.Current.LoadMoreText;

    public void Show(bool manual, bool active)
    {
        _spinner.IsRunning = active;
        ISkUiView? content = active ? _spinner : manual ? _button : null;
        if (!ReferenceEquals(Content, content))
            Content = content;
    }
}
