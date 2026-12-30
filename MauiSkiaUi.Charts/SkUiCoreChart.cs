using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A drawn chart of lines, areas and bars with axes and a legend (Core analogue of <see cref="SkUiChart"/>). It fills the width it
/// gets and is 200 DIPs high unless its parent or <see cref="SkUiCoreNode.Height"/> says otherwise.
/// </summary>
public class SkUiCoreChart : SkUiCoreContentView
{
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

    /// <summary>A series, its node, and which of the style's colors is its own as long as it is in the chart.</summary>
    internal sealed record Entry(SkUiChartSeries Series, SkUiChartSeriesNode Node, int ColorSlot, SkUiWeakListener<SkUiCoreChart> Listener);

    /// <summary>Creates a chart without series.</summary>
    public SkUiCoreChart()
    {
        _area = new SkUiChartArea(this);
        SetContent(_area);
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

    internal Color GetColor(Entry entry) => entry.Series.Color ?? _style.GetSeriesColor(entry.ColorSlot, EffectiveColorScheme);

    internal void SetLabelStyle(SkUiCoreLabel label) =>
        label.SetFontFamily(_style.FontFamily).SetFontSize(_style.LabelFontSize).SetTextColor(_style.GetTextColor(EffectiveColorScheme));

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
            _entries[index].Listener.Listen(null);
            _area.Remove(_entries[index].Node);
            _entries.RemoveAt(index);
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
                or nameof(SkUiChartSeries.XBinding) or nameof(SkUiChartSeries.YBinding) or nameof(BindableObject.BindingContext):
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
