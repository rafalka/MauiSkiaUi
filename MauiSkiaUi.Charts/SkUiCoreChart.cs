using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A drawn chart of lines, areas and bars with axes and a legend (Core analogue of <see cref="SkUiChart"/>). It fills the width it
/// gets and is 200 DIPs high unless its parent or <see cref="SkUiCoreNode.Height"/> says otherwise. Its
/// <see cref="SkUiCoreContentView.Padding"/> is 4 to begin with, which keeps the focus ring off its texts.
/// </summary>
public class SkUiCoreChart : SkUiCoreContentView
{
    private const string DefaultDescription = "Chart"; // without a name to read; the app's SemanticDescription replaces it
    private const double DefaultWidth = 300;
    private const double DefaultHeight = 200;
    private const double RingSpace = 4; // the look's focus ring is drawn inside the bounds, up to 3 DIPs wide

    private readonly SkUiChartArea _area;
    private readonly SeriesCollection _series = [];
    private readonly List<Entry> _entries = [];
    private readonly SkUiWeakListener<SkUiCoreChart> _xAxisListener;
    private readonly SkUiWeakListener<SkUiCoreChart> _yAxisListener;
    private SkUiChartAxis _xAxis = new();
    private SkUiChartAxis _yAxis = new();
    private SkUiChartStyle _style = SkUiChartStyle.Default;
    private SkUiColorScheme? _scheme; // the scheme it draws with, listened to for token changes
    private bool _showsLegend;
    private SkUiChartLegendPlacement _legendPlacement = SkUiChartLegendPlacement.Bottom;
    private bool _isTooltipEnabled = true;
    private SkUiChartPoint? _selectedPoint;
    private bool _isActivating;

    /// <summary>A series, its node, and which of the style's colors is its own as long as it is in the chart.</summary>
    internal sealed record Entry(SkUiChartSeries Series, SkUiChartSeriesNode Node, int ColorSlot, SkUiWeakListener<SkUiCoreChart> Listener);

    /// <summary>Creates a chart without series.</summary>
    public SkUiCoreChart()
    {
        _area = new SkUiChartArea(this);
        SetContent(_area);
        SetPadding(new Thickness(RingSpace));
        Tapped += OnTapped; // which also makes it a stop for Tab
        AddGestureRecognizer(new SkUiChartScrubber(position => GetPoint(position) is not null, position => SelectAt(position, clears: false)));
        _series.CollectionChanged += OnSeriesChanged;
        _xAxisListener = new SkUiWeakListener<SkUiCoreChart>(this, static (chart, _) => chart._area.Refresh());
        _yAxisListener = new SkUiWeakListener<SkUiCoreChart>(this, static (chart, _) => chart._area.Refresh());
        _xAxisListener.Listen(_xAxis);
        _yAxisListener.Listen(_yAxis);
        SkUiColorScheme.CurrentChanged += OnSchemeChanged; // weak: the scheme does not keep a chart alive
        ListenToScheme();
    }

    /// <summary>The series, in the order they are drawn: later ones over earlier ones. A series can be in it once.</summary>
    public IList<SkUiChartSeries> Series => _series;

    /// <summary>The axis along the bottom.</summary>
    public SkUiChartAxis XAxis { get => _xAxis; set => SetXAxis(value); }

    /// <summary>The axis at the side: left, or right in right-to-left layouts.</summary>
    public SkUiChartAxis YAxis { get => _yAxis; set => SetYAxis(value); }

    /// <summary>Whether the names of the series are shown beside their colors. Show it with two or more series.</summary>
    public bool ShowsLegend { get => _showsLegend; set => SetShowsLegend(value); }

    /// <summary>Where the legend is.</summary>
    public SkUiChartLegendPlacement LegendPlacement { get => _legendPlacement; set => SetLegendPlacement(value); }

    /// <summary>How the chart is drawn.</summary>
    public SkUiChartStyle ChartStyle { get => _style; set => SetChartStyle(value); }

    /// <summary>
    /// Whether the values at a point show in a box beside it: at <see cref="SelectedPoint"/>, and in a <see cref="SkUiChart"/> also at the
    /// point a mouse is over.
    /// </summary>
    public bool IsTooltipEnabled { get => _isTooltipEnabled; set => SetIsTooltipEnabled(value); }

    /// <summary>
    /// The chosen point, or <c>null</c>. The user chooses one with a tap (another tap on it clears it), a touch and hold that can go on as a drag, the
    /// arrow keys, or a screen reader's step up and down. A point that is not in the chart (yet) is kept, and shown once it is. It stays at its
    /// place when items before it come or go, and is cleared when its series leaves the chart.
    /// </summary>
    public SkUiChartPoint? SelectedPoint { get => _selectedPoint; set => SetSelectedPoint(value); }

    /// <summary>Raised when the user chose a point; <see cref="SelectedPoint"/> has it already.</summary>
    public event EventHandler<SkUiChartPointEventArgs>? PointSelected;

    /// <summary>The point under a mouse, told by the view.</summary>
    internal SkUiChartPoint? HoveredPoint { get; private set; }

    /// <summary>Raised when what a screen reader is told changed.</summary>
    internal event EventHandler? DescriptionChanged;

    internal IReadOnlyList<Entry> Entries => _entries;

    internal SkUiChartArea Area => _area;

    /// <summary>Raised after <see cref="Series"/> changed.</summary>
    internal event EventHandler? SeriesChanged;

    /// <summary>Adds a series.</summary>
    public SkUiCoreChart AddSeries(SkUiChartSeries series)
    {
        _series.Add(series);
        return this;
    }

    /// <summary>Sets <see cref="XAxis"/>.</summary>
    public SkUiCoreChart SetXAxis(SkUiChartAxis value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _xAxis, value, nameof(XAxis))) return this;
        _xAxisListener.Listen(value);
        _area.Refresh();
        return this;
    }

    /// <summary>Sets <see cref="YAxis"/>.</summary>
    public SkUiCoreChart SetYAxis(SkUiChartAxis value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _yAxis, value, nameof(YAxis))) return this;
        _yAxisListener.Listen(value);
        _area.Refresh();
        return this;
    }

    /// <summary>Sets <see cref="ShowsLegend"/>.</summary>
    public SkUiCoreChart SetShowsLegend(bool value)
    {
        if (SetProperty(ref _showsLegend, value, nameof(ShowsLegend)))
            _area.Refresh(keepsModel: true);
        return this;
    }

    /// <summary>Sets <see cref="LegendPlacement"/>.</summary>
    public SkUiCoreChart SetLegendPlacement(SkUiChartLegendPlacement value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        if (SetProperty(ref _legendPlacement, value, nameof(LegendPlacement)))
            _area.Refresh(keepsModel: true);
        return this;
    }

    /// <summary>Sets <see cref="ChartStyle"/>.</summary>
    /// <exception cref="ArgumentException">A value of the style is out of range.</exception>
    public SkUiCoreChart SetChartStyle(SkUiChartStyle value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.FindInvalidValue() is { } invalid)
            throw new ArgumentException($"{invalid} is out of range.", nameof(value));
        if (SetProperty(ref _style, value, nameof(ChartStyle)))
            OnLookChanged();
        return this;
    }

    /// <summary>Sets <see cref="IsTooltipEnabled"/>.</summary>
    public SkUiCoreChart SetIsTooltipEnabled(bool value)
    {
        if (!SetProperty(ref _isTooltipEnabled, value, nameof(IsTooltipEnabled)))
            return this;
        HoveredPoint = null;
        _area.RefreshSelection();
        return this;
    }

    /// <summary>Sets <see cref="SelectedPoint"/>.</summary>
    public SkUiCoreChart SetSelectedPoint(SkUiChartPoint? value)
    {
        if (!SetProperty(ref _selectedPoint, value, nameof(SelectedPoint)))
            return this;
        if (value is not null)
            HoveredPoint = null; // the later one shows; the mouse's is back when it moves
        _area.RefreshSelection();
        OnPlacesChanged();
        return this;
    }

    internal Color GetColor(Entry entry) => entry.Series.Color ?? _style.GetSeriesColor(entry.ColorSlot, EffectiveColorScheme);

    /// <summary>The color of one point: its own, or that of its series.</summary>
    internal Color GetColor(Entry entry, SkUiChartModelItem item, int index) => item.Colors?.ElementAtOrDefault(index) ?? GetColor(entry);

    internal void SetLabelStyle(SkUiCoreLabel label) =>
        label.SetFontFamily(_style.FontFamily).SetFontSize(_style.LabelFontSize).SetTextColor(_style.GetTextColor(EffectiveColorScheme));

    /// <summary>The view around this chart takes the taps, keyboard focus and screen readers, as every view does itself.</summary>
    internal void LeaveInputToHost()
    {
        Tapped -= OnTapped;
        SetExcludedWithChildren(true);
    }

    /// <summary>A mouse is at a position in this chart, or gone.</summary>
    internal void Hover(Point? position)
    {
        var point = position is { } at && _isTooltipEnabled ? GetPoint(at) : null;
        if (point == HoveredPoint)
            return;
        HoveredPoint = point;
        _area.RefreshSelection();
    }

    /// <summary>The user means the point nearest to a position. Beside the plot, and on the chosen point, a tap clears the choice.</summary>
    internal void SelectAt(Point position, bool clears)
    {
        var point = GetPoint(position);
        if (point is null || (clears && point == _selectedPoint))
        {
            if (clears)
                ClearChoice();
            return;
        }
        Choose(point);
    }

    /// <summary>What the chart is to a screen reader: a value that steps through the x positions.</summary>
    internal void Describe(SkUiSemanticsInfo info)
    {
        var names = string.Join(", ", _entries.Select(entry => entry.Series.Name).Where(name => !string.IsNullOrEmpty(name)));
        info.Text = (_yAxis.Title, names) switch
        {
            ({ Length: > 0 } title, { Length: > 0 }) => $"{title}: {names}",
            ({ Length: > 0 } title, _) => title,
            (_, { Length: > 0 }) => names,
            _ => DefaultDescription
        };
        if (_area.DescribeLines() is { Length: > 0 } lines)
            info.Text = $"{info.Text}, {lines}";
        info.Role = SkUiSemanticsRole.Image;
        if (_area.Places?.Stops is not { Length: > 0 } stops || _area.Model is not { } model)
            return;
        var current = GetStop(stops);
        info.Role = SkUiSemanticsRole.Slider;
        info.Range = new SkUiSemanticsRange(0, stops.Length - 1, Math.Max(0, current));
        info.Actions |= SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement;
        info.Value = current >= 0
            ? _area.Describe(stops[current])
            : $"{model.FormatX(stops[0], System.Globalization.CultureInfo.CurrentCulture)} – {model.FormatX(stops[^1], System.Globalization.CultureInfo.CurrentCulture)}";
    }

    /// <summary>One x further, or back; without a choice, the first or the last one. <c>false</c> without points.</summary>
    internal bool Step(bool forward)
    {
        if (_area.Places?.Stops is not { Length: > 0 } stops)
            return false;
        var current = GetStop(stops);
        return ChooseStop(stops, current < 0 ? forward ? 0 : stops.Length - 1 : current + (forward ? 1 : -1));
    }

    /// <summary>Goes to an x by its place, as <see cref="SkUiSemanticsInfo.Range"/> counts them.</summary>
    internal bool StepTo(double place) => _area.Places?.Stops is { Length: > 0 } stops && double.IsFinite(place) && ChooseStop(stops, (int)Math.Round(Math.Clamp(place, 0, stops.Length - 1)));

    /// <summary>Enter, or a screen reader's double tap: starts with the first point, or clears the choice.</summary>
    internal void Activate()
    {
        if (_area.Places?.Find(_selectedPoint) is null)
            Step(forward: true);
        else
            ClearChoice();
    }

    private void ClearChoice()
    {
        HoveredPoint = null; // the tooltip goes as well
        SetSelectedPoint(null);
    }

    /// <summary>The points are elsewhere, or another one is chosen.</summary>
    internal void OnPlacesChanged()
    {
        InvalidateSemantics();
        DescriptionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        // With its padding: the space around the content does not make the chart larger.
        var size = new Size(double.IsInfinity(widthConstraint) ? DefaultWidth : widthConstraint, Math.Min(heightConstraint, DefaultHeight));
        base.MeasureContent(size.Width, size.Height);
        return size;
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        Describe(info);
    }

    /// <inheritdoc />
    protected override bool OnSemanticsAction(SkUiSemanticsActions action)
    {
        switch (action)
        {
            case SkUiSemanticsActions.Increment or SkUiSemanticsActions.Decrement:
                return Step(action == SkUiSemanticsActions.Increment);
            case SkUiSemanticsActions.Activate:
                _isActivating = true; // it comes back as a tap in the middle, which the app may listen to
                try
                {
                    return base.OnSemanticsAction(action);
                }
                finally
                {
                    _isActivating = false;
                }
            default:
                return base.OnSemanticsAction(action);
        }
    }

    /// <inheritdoc />
    protected override bool OnSemanticsSetValue(double value) => StepTo(value);

    private void OnTapped(object? sender, SkUiTappedEventArgs args)
    {
        if (_isActivating)
            Activate();
        else
            SelectAt(args.Position, clears: true);
    }

    private SkUiChartPoint? GetPoint(Point position) => _area.GetPoint(new Point(position.X - _area.Frame.X, position.Y - _area.Frame.Y));

    /// <summary>Which of the x positions the chosen point is at; -1: none.</summary>
    private int GetStop(double[] stops) =>
        _area.Places?.Find(_selectedPoint) is { } place ? Array.BinarySearch(stops, _area.Model!.Items[place.Item].Xs[place.Index]) : -1;

    private bool ChooseStop(double[] stops, int stop)
    {
        // The same series as before, if it has a point there. At either end the key is used all the same, or it would scroll the page.
        var places = _area.Places!.At(stops[Math.Clamp(stop, 0, stops.Length - 1)]);
        var items = _area.Model!.Items;
        var place = places[Math.Max(0, places.FindIndex(place => ReferenceEquals(items[place.Item].Series, _selectedPoint?.Series)))];
        Choose(new SkUiChartPoint(items[place.Item].Series, place.Index));
        return true;
    }

    private void Choose(SkUiChartPoint point)
    {
        if (point == _selectedPoint)
        {
            if (HoveredPoint is not null)
            {
                HoveredPoint = null; // the choice shows again
                _area.RefreshSelection();
            }
            return;
        }
        SetSelectedPoint(point);
        PointSelected?.Invoke(this, new SkUiChartPointEventArgs(point));
    }

    /// <inheritdoc />
    protected override void OnEffectiveLookChanged()
    {
        base.OnEffectiveLookChanged();
        if (ReferenceEquals(_scheme, EffectiveColorScheme))
            return;
        ListenToScheme();
        OnLookChanged();
    }

    private void OnSchemeChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(_scheme, EffectiveColorScheme))
            return;
        ListenToScheme();
        OnLookChanged();
    }

    private void OnSchemeTokensChanged(object? sender, EventArgs e) => OnLookChanged();

    private void ListenToScheme()
    {
        if (_scheme is not null)
            _scheme.Changed -= OnSchemeTokensChanged;
        _scheme = EffectiveColorScheme; // a subtree's own scheme, else the app's
        _scheme.Changed += OnSchemeTokensChanged; // weak, as CurrentChanged
    }

    private void OnLookChanged()
    {
        _area.UpdateLegend();
        _area.Refresh(keepsModel: true);
    }

    private void OnSeriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        for (var index = _entries.Count - 1; index >= 0; index--)
        {
            if (_series.Contains(_entries[index].Series))
                continue;
            var removed = _entries[index];
            removed.Listener.Listen(null);
            _area.Remove(removed.Node);
            _entries.RemoveAt(index);
            if (ReferenceEquals(HoveredPoint?.Series, removed.Series))
                HoveredPoint = null;
            if (ReferenceEquals(_selectedPoint?.Series, removed.Series))
                SetSelectedPoint(null);
        }
        for (var index = 0; index < _series.Count; index++)
        {
            var series = _series[index];
            var current = _entries.FindIndex(entry => ReferenceEquals(entry.Series, series));
            if (current == index)
                continue;
            Entry entry;
            if (current < 0)
            {
                var listener = new SkUiWeakListener<SkUiCoreChart>(this, static (chart, change) => chart.OnSeriesPropertyChanged(change.PropertyName));
                listener.Listen(series);
                entry = new Entry(series, new SkUiChartSeriesNode(), GetFreeColorSlot(), listener);
            }
            else
            {
                entry = _entries[current];
                _entries.RemoveAt(current);
                _area.Remove(entry.Node);
            }
            _entries.Insert(index, entry);
            _area.InsertSeries(index, entry.Node);
        }
        _area.UpdateLegend();
        _area.Refresh();
        SeriesChanged?.Invoke(this, EventArgs.Empty);
    }

    private int GetFreeColorSlot()
    {
        var slot = 0;
        while (_entries.Exists(entry => entry.ColorSlot == slot))
            slot++;
        return slot;
    }

    private void OnSeriesPropertyChanged(string? name)
    {
        switch (name)
        {
            case nameof(SkUiChartSeries.Name) or nameof(SkUiChartSeries.Color) or nameof(SkUiChartSeries.Kind):
                _area.UpdateLegend();
                break;
            // What reads the values raises DataChanged as well; a binding context reaches the chart as the changes it causes.
            case nameof(SkUiChartSeries.ItemsSource) or nameof(SkUiChartSeries.XValue) or nameof(SkUiChartSeries.XText) or nameof(SkUiChartSeries.YValue)
                or nameof(SkUiChartSeries.XBinding) or nameof(SkUiChartSeries.YBinding)
                or nameof(SkUiChartSeries.PointColor) or nameof(SkUiChartSeries.PointColorBinding) or nameof(BindableObject.BindingContext):
                return;
        }
        _area.Refresh(keepsModel: name is not (SkUiChartSeries.DataChanged or nameof(SkUiChartSeries.Kind)));
    }

    private sealed class SeriesCollection : ObservableCollection<SkUiChartSeries>
    {
        protected override void InsertItem(int index, SkUiChartSeries item)
        {
            ThrowIfNotNew(item);
            base.InsertItem(index, item);
        }

        protected override void SetItem(int index, SkUiChartSeries item)
        {
            if (!ReferenceEquals(item, this.ElementAtOrDefault(index)))
                ThrowIfNotNew(item);
            base.SetItem(index, item);
        }

        private void ThrowIfNotNew(SkUiChartSeries item)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (Contains(item))
                throw new ArgumentException("The series is in the chart already.", nameof(item));
        }
    }
}
