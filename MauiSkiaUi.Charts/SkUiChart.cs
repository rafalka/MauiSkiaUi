using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A drawn chart of lines, areas and bars with axes and a legend: a <see cref="SkUiCoreHost"/> around a <see cref="SkUiCoreChart"/>, the
/// same chart with bindable properties. In XAML the series are its content, with its binding context. It fills the width it gets and is
/// 200 DIPs high unless its parent or <see cref="VisualElement.HeightRequest"/> says otherwise, 4 of them free on each side for the
/// focus ring.
/// </summary>
/// <example>
/// <code>
/// &lt;charts:SkUiChart ShowsLegend="True"&gt;
///     &lt;charts:SkUiChart.XAxis&gt;
///         &lt;charts:SkUiChartAxis Kind="Category" /&gt;
///     &lt;/charts:SkUiChart.XAxis&gt;
///     &lt;charts:SkUiChartSeries Name="Sales" Kind="Bar" ItemsSource="{Binding Months}" XBinding="{Binding Name}" YBinding="{Binding Sales}" /&gt;
/// &lt;/charts:SkUiChart&gt;
/// </code>
/// </example>
[ContentProperty(nameof(Series))]
public class SkUiChart : SkUiCoreHost
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiChart);

    // A field initializer: an implicit style applies inside the base constructor, before the constructor body.
    private readonly SkUiCoreChart _chart = new();
    private readonly HashSet<Element> _attached = []; // the series and axes whose parent this chart became

    /// <summary>Bindable <see cref="XAxis"/>.</summary>
    public static readonly BindableProperty XAxisProperty = BindableProperty.Create(nameof(XAxis), typeof(SkUiChartAxis), BindableDeclaringType, null,
        validateValue: static (_, value) => value is SkUiChartAxis,
        propertyChanged: static (view, _, value) => ((SkUiChart)view).OnAxisChanged((SkUiChartAxis)value, static (chart, axis) => chart.SetXAxis(axis)),
        defaultValueCreator: static _ => new SkUiChartAxis());

    /// <summary>Bindable <see cref="YAxis"/>.</summary>
    public static readonly BindableProperty YAxisProperty = BindableProperty.Create(nameof(YAxis), typeof(SkUiChartAxis), BindableDeclaringType, null,
        validateValue: static (_, value) => value is SkUiChartAxis,
        propertyChanged: static (view, _, value) => ((SkUiChart)view).OnAxisChanged((SkUiChartAxis)value, static (chart, axis) => chart.SetYAxis(axis)),
        defaultValueCreator: static _ => new SkUiChartAxis());

    /// <summary>Bindable <see cref="ShowsLegend"/>.</summary>
    public static readonly BindableProperty ShowsLegendProperty = BindableProperty.Create(nameof(ShowsLegend), typeof(bool), BindableDeclaringType, false,
        propertyChanged: static (view, _, value) => ((SkUiChart)view)._chart.SetShowsLegend((bool)value));

    /// <summary>Bindable <see cref="LegendPlacement"/>.</summary>
    public static readonly BindableProperty LegendPlacementProperty = BindableProperty.Create(nameof(LegendPlacement), typeof(SkUiChartLegendPlacement), BindableDeclaringType,
        SkUiChartLegendPlacement.Bottom, validateValue: SkUiChartBindable.Defined<SkUiChartLegendPlacement>(),
        propertyChanged: static (view, _, value) => ((SkUiChart)view)._chart.SetLegendPlacement((SkUiChartLegendPlacement)value));

    /// <summary>Bindable <see cref="ChartStyle"/>.</summary>
    public static readonly BindableProperty ChartStyleProperty = BindableProperty.Create(nameof(ChartStyle), typeof(SkUiChartStyle), BindableDeclaringType, SkUiChartStyle.Default,
        validateValue: static (_, value) => value is SkUiChartStyle style && style.FindInvalidValue() is null,
        propertyChanged: static (view, _, value) => ((SkUiChart)view)._chart.SetChartStyle((SkUiChartStyle)value));

    /// <summary>Bindable <see cref="IsTooltipEnabled"/>.</summary>
    public static readonly BindableProperty IsTooltipEnabledProperty = BindableProperty.Create(nameof(IsTooltipEnabled), typeof(bool), BindableDeclaringType, true,
        propertyChanged: static (view, _, value) => ((SkUiChart)view)._chart.SetIsTooltipEnabled((bool)value));

    /// <summary>Bindable <see cref="SelectedPoint"/>.</summary>
    public static readonly BindableProperty SelectedPointProperty = BindableProperty.Create(nameof(SelectedPoint), typeof(SkUiChartPoint), BindableDeclaringType, null,
        BindingMode.TwoWay, propertyChanged: static (view, _, value) => ((SkUiChart)view)._chart.SetSelectedPoint((SkUiChartPoint?)value));

    private bool _isActivating;

    /// <summary>Creates a chart without series.</summary>
    public SkUiChart()
    {
        SetContent(_chart);
        _chart.LeaveInputToHost();
        _chart.SeriesChanged += (_, _) => AttachChildren();
        _chart.PropertyChanged += OnChartPropertyChanged;
        _chart.PointSelected += (_, args) => PointSelected?.Invoke(this, args);
        _chart.DescriptionChanged += (_, _) => InvalidateSemantics();
        Tapped += OnChartTapped; // which also makes it a stop for Tab
        var pointer = new PointerGestureRecognizer(); // it moves without a button only: a touch is no hover
        pointer.PointerMoved += (_, args) => _chart.Hover(args.GetPosition(this) is { } position ? OnChart(position) : null);
        pointer.PointerExited += (_, _) => _chart.Hover(null);
        GestureRecognizers.Add(pointer);
        // The defaults are created by the first read: the chart must draw with the axes an app gets and changes.
        _chart.SetXAxis(XAxis);
        _chart.SetYAxis(YAxis);
        AttachChildren();
    }

    /// <inheritdoc cref="SkUiCoreChart.Series" />
    public IList<SkUiChartSeries> Series => _chart.Series;

    /// <inheritdoc cref="SkUiCoreChart.XAxis" />
    public SkUiChartAxis XAxis { get => (SkUiChartAxis)GetValue(XAxisProperty); set => SetValue(XAxisProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.YAxis" />
    public SkUiChartAxis YAxis { get => (SkUiChartAxis)GetValue(YAxisProperty); set => SetValue(YAxisProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.ShowsLegend" />
    public bool ShowsLegend { get => (bool)GetValue(ShowsLegendProperty); set => SetValue(ShowsLegendProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.LegendPlacement" />
    public SkUiChartLegendPlacement LegendPlacement { get => (SkUiChartLegendPlacement)GetValue(LegendPlacementProperty); set => SetValue(LegendPlacementProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.ChartStyle" />
    public SkUiChartStyle ChartStyle { get => (SkUiChartStyle)GetValue(ChartStyleProperty); set => SetValue(ChartStyleProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.IsTooltipEnabled" />
    public bool IsTooltipEnabled { get => (bool)GetValue(IsTooltipEnabledProperty); set => SetValue(IsTooltipEnabledProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.SelectedPoint" />
    public SkUiChartPoint? SelectedPoint { get => (SkUiChartPoint?)GetValue(SelectedPointProperty); set => SetValue(SelectedPointProperty, value); }

    /// <inheritdoc cref="SkUiCoreChart.PointSelected" />
    public event EventHandler<SkUiChartPointEventArgs>? PointSelected;

    /// <summary>The drawn chart, for tests.</summary>
    internal SkUiCoreChart CoreChart => _chart;

    /// <summary>Adds a series.</summary>
    public SkUiChart AddSeries(SkUiChartSeries series) { Series.Add(series); return this; }

    /// <summary>Sets <see cref="XAxis"/>.</summary>
    public SkUiChart SetXAxis(SkUiChartAxis value) { ArgumentNullException.ThrowIfNull(value); XAxis = value; return this; }

    /// <summary>Sets <see cref="YAxis"/>.</summary>
    public SkUiChart SetYAxis(SkUiChartAxis value) { ArgumentNullException.ThrowIfNull(value); YAxis = value; return this; }

    /// <summary>Sets <see cref="ShowsLegend"/>.</summary>
    public SkUiChart SetShowsLegend(bool value) { ShowsLegend = value; return this; }

    /// <summary>Sets <see cref="LegendPlacement"/>.</summary>
    public SkUiChart SetLegendPlacement(SkUiChartLegendPlacement value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        LegendPlacement = value;
        return this;
    }

    /// <summary>Sets <see cref="ChartStyle"/>.</summary>
    /// <exception cref="ArgumentException">A value of the style is out of range.</exception>
    public SkUiChart SetChartStyle(SkUiChartStyle value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.FindInvalidValue() is { } invalid)
            throw new ArgumentException($"{invalid} is out of range.", nameof(value));
        ChartStyle = value;
        return this;
    }

    /// <summary>Sets <see cref="IsTooltipEnabled"/>.</summary>
    public SkUiChart SetIsTooltipEnabled(bool value) { IsTooltipEnabled = value; return this; }

    /// <summary>Sets <see cref="SelectedPoint"/>.</summary>
    public SkUiChart SetSelectedPoint(SkUiChartPoint? value) { SelectedPoint = value; return this; }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        _chart.Describe(info);
    }

    /// <inheritdoc />
    protected override bool OnSemanticsAction(SkUiSemanticsActions action)
    {
        switch (action)
        {
            case SkUiSemanticsActions.Increment or SkUiSemanticsActions.Decrement:
                return _chart.Step(action == SkUiSemanticsActions.Increment);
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
    protected override bool OnSemanticsSetValue(double value) => _chart.StepTo(value);

    private void OnChartTapped(object? sender, SkUiTappedEventArgs args)
    {
        if (_isActivating)
            _chart.Activate();
        else
            _chart.SelectAt(OnChart(args.Position), clears: true);
    }

    private Point OnChart(Point position) => new(position.X - _chart.Frame.X, position.Y - _chart.Frame.Y);

    private void OnChartPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        // As MAUI's controls write what the user did: a two-way binding gets it, and a one-way binding goes on working.
        if (args.PropertyName == nameof(SkUiCoreChart.SelectedPoint) && !Equals(SelectedPoint, _chart.SelectedPoint))
            SetValueFromRenderer(SelectedPointProperty, _chart.SelectedPoint);
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        foreach (var child in _attached.ToArray())
            if (ReferenceEquals(child.Parent, this)) // else it is another chart's by now
                SetInheritedBindingContext(child, BindingContext);
    }

    private void OnAxisChanged(SkUiChartAxis axis, Action<SkUiCoreChart, SkUiChartAxis> set)
    {
        set(_chart, axis);
        AttachChildren();
    }

    /// <summary>
    /// Makes this chart the parent of its series and axes, so its binding context, the app theme and resources reach them, and lets go
    /// of those that left.
    /// </summary>
    private void AttachChildren()
    {
        HashSet<Element> children = [_chart.XAxis, _chart.YAxis, .. Series];
        foreach (var child in _attached.ToArray())
            // One that moved to another chart is that chart's already.
            if (!children.Contains(child) && _attached.Remove(child) && ReferenceEquals(child.Parent, this))
                child.Parent = null;
        foreach (var child in children)
        {
            if (!_attached.Add(child) && child.Parent is not null)
                continue; // here already; without a parent, another chart took it and let it go
            child.Parent = this;
            SetInheritedBindingContext(child, BindingContext);
        }
    }
}
