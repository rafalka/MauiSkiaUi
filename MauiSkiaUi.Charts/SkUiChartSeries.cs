using System.Collections;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A series of a <see cref="SkUiChart"/> or <see cref="SkUiCoreChart"/>: its items, how x and y are read from them, and how they are
/// drawn. Bindable, so XAML binds it to the chart's view model; charts follow every change and are not kept alive.
/// </summary>
/// <remarks>
/// <para>
/// The values are copied when the series is first drawn and again when <see cref="ItemsSource"/> or its collection changes. A change
/// inside an item is not followed: call <see cref="RefreshData"/> then. Change a followed collection on the UI thread.
/// </para>
/// <para>
/// x comes from <see cref="XValue"/>, else <see cref="XBinding"/>, else it is the item's position. y comes from <see cref="YValue"/>, else
/// <see cref="YBinding"/>, else it is the item itself. Dates count as their <see cref="DateTime.Ticks"/>. A value that is no number, NaN or an
/// infinity is a gap.
/// </para>
/// </remarks>
public class SkUiChartSeries : Element
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiChartSeries);

    /// <summary>The name this series raises <see cref="BindableObject.PropertyChanged"/> with when its values have to be read again.</summary>
    internal const string DataChanged = "Data";

    private readonly SkUiWeakListener<SkUiChartSeries> _sourceListener;
    private SkUiChartData? _data;

    /// <summary>Creates a series without items.</summary>
    public SkUiChartSeries() =>
        _sourceListener = new SkUiWeakListener<SkUiChartSeries>(this, static (series, change) =>
        {
            if (change.Kind == SkUiChangeKind.Collection)
                series.RefreshData();
        });

    /// <summary>Bindable property for <see cref="Kind"/>.</summary>
    public static readonly BindableProperty KindProperty = BindableProperty.Create(nameof(Kind), typeof(SkUiChartSeriesKind), BindableDeclaringType, SkUiChartSeriesKind.Line,
        validateValue: SkUiChartBindable.Defined<SkUiChartSeriesKind>());

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType, null,
        propertyChanged: static (series, _, value) => ((SkUiChartSeries)series).OnItemsSourceChanged(value));

    /// <summary>Bindable property for <see cref="Name"/>.</summary>
    public static readonly BindableProperty NameProperty = BindableProperty.Create(nameof(Name), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="Color"/>.</summary>
    public static readonly BindableProperty ColorProperty = BindableProperty.Create(nameof(Color), typeof(Color), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="StrokeWidth"/>.</summary>
    public static readonly BindableProperty StrokeWidthProperty = BindableProperty.Create(nameof(StrokeWidth), typeof(double), BindableDeclaringType, 2d,
        validateValue: static (_, value) => SkUiChartBindable.IsSize(value));

    /// <summary>Bindable property for <see cref="ShowsMarkers"/>.</summary>
    public static readonly BindableProperty ShowsMarkersProperty = BindableProperty.Create(nameof(ShowsMarkers), typeof(bool), BindableDeclaringType, false);

    /// <summary>Bindable property for <see cref="IsSmooth"/>.</summary>
    public static readonly BindableProperty IsSmoothProperty = BindableProperty.Create(nameof(IsSmooth), typeof(bool), BindableDeclaringType, false);

    /// <summary>How the series is drawn.</summary>
    public SkUiChartSeriesKind Kind { get => (SkUiChartSeriesKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>The items, one per point; an <see cref="INotifyCollectionChanged"/> one is followed, weakly.</summary>
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>The name in the legend; a series without one is not in it.</summary>
    public string? Name { get => (string?)GetValue(NameProperty); set => SetValue(NameProperty, value); }

    /// <summary>The color; <c>null</c> (default): the next of <see cref="SkUiChartStyle.SeriesColors"/>.</summary>
    public Color? Color { get => (Color?)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    /// <summary>Width of a line in DIPs.</summary>
    public double StrokeWidth { get => (double)GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }

    /// <summary>Whether a line has a dot at each point. Left out while there are more points than the plot has room for.</summary>
    public bool ShowsMarkers { get => (bool)GetValue(ShowsMarkersProperty); set => SetValue(ShowsMarkersProperty, value); }

    /// <summary>Whether a line is curved between the points. It never goes above or below two neighboring points.</summary>
    public bool IsSmooth { get => (bool)GetValue(IsSmoothProperty); set => SetValue(IsSmoothProperty, value); }

    /// <summary>Reads an item's x.</summary>
    public Func<object, double>? XValue { get; set => SetReader(ref field, value); }

    /// <summary>Reads an item's name on a category axis; without it, the value of <see cref="XBinding"/> as text.</summary>
    public Func<object, string?>? XText { get; set => SetReader(ref field, value); }

    /// <summary>Reads an item's y.</summary>
    public Func<object, double>? YValue { get; set => SetReader(ref field, value); }

    /// <summary>The binding that gives an item's x (a number, a date, or on a category axis any value), e.g. <c>{Binding Month}</c>.</summary>
    public BindingBase? XBinding { get; set => SetReader(ref field, value); }

    /// <summary>The binding that gives an item's y, e.g. <c>{Binding Sales}</c>.</summary>
    public BindingBase? YBinding { get; set => SetReader(ref field, value); }

    /// <summary>
    /// Reads the color of an item's point; where it gives <c>null</c>, and without it, <see cref="PointColorBinding"/> does, else the point has the
    /// series's color. It is the color of a bar, of a line's marker, and in the tooltip; a line itself and the legend keep that of the series.
    /// </summary>
    public Func<object, Color?>? PointColor { get; set => SetReader(ref field, value); }

    /// <summary>The binding that gives the color of an item's point, a <see cref="Microsoft.Maui.Graphics.Color"/>, e.g. <c>{Binding StateColor}</c>.</summary>
    public BindingBase? PointColorBinding { get; set => SetReader(ref field, value); }

    /// <summary>Reads the items' values again, after a change that no event tells of.</summary>
    public void RefreshData()
    {
        _data = null;
        OnPropertyChanged(DataChanged);
    }

    /// <summary>Sets <see cref="Kind"/>.</summary>
    public SkUiChartSeries SetKind(SkUiChartSeriesKind value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        Kind = value;
        return this;
    }

    /// <summary>Sets <see cref="ItemsSource"/>.</summary>
    public SkUiChartSeries SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Sets <see cref="Name"/>.</summary>
    public SkUiChartSeries SetName(string? value) { Name = value; return this; }

    /// <summary>Sets <see cref="Color"/>.</summary>
    public SkUiChartSeries SetColor(Color? value) { Color = value; return this; }

    /// <summary>Sets <see cref="StrokeWidth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a finite number above zero.</exception>
    public SkUiChartSeries SetStrokeWidth(double value)
    {
        SkUiChartBindable.ThrowIfNotSize(value, nameof(value));
        StrokeWidth = value;
        return this;
    }

    /// <summary>Sets <see cref="ShowsMarkers"/>.</summary>
    public SkUiChartSeries SetShowsMarkers(bool value) { ShowsMarkers = value; return this; }

    /// <summary>Sets <see cref="IsSmooth"/>.</summary>
    public SkUiChartSeries SetIsSmooth(bool value) { IsSmooth = value; return this; }

    /// <summary>Sets <see cref="XValue"/>.</summary>
    public SkUiChartSeries SetXValue(Func<object, double>? value) { XValue = value; return this; }

    /// <summary>Sets <see cref="XText"/>.</summary>
    public SkUiChartSeries SetXText(Func<object, string?>? value) { XText = value; return this; }

    /// <summary>Sets <see cref="YValue"/>.</summary>
    public SkUiChartSeries SetYValue(Func<object, double>? value) { YValue = value; return this; }

    /// <summary>Sets <see cref="XBinding"/>.</summary>
    public SkUiChartSeries SetXBinding(BindingBase? value) { XBinding = value; return this; }

    /// <summary>Sets <see cref="YBinding"/>.</summary>
    public SkUiChartSeries SetYBinding(BindingBase? value) { YBinding = value; return this; }

    /// <summary>Sets <see cref="PointColor"/>.</summary>
    public SkUiChartSeries SetPointColor(Func<object, Color?>? value) { PointColor = value; return this; }

    /// <summary>Sets <see cref="PointColorBinding"/>.</summary>
    public SkUiChartSeries SetPointColorBinding(BindingBase? value) { PointColorBinding = value; return this; }

    /// <summary>The items' values, read once; with their names when <paramref name="readsNames"/>.</summary>
    internal SkUiChartData Read(bool readsNames)
    {
        if (_data is null || (readsNames && _data.Names is null))
            _data = SkUiChartReader.Read(ItemsSource, XValue, XText, XBinding, YValue, YBinding, readsNames, PointColor, PointColorBinding);
        return _data;
    }

    private void OnItemsSourceChanged(object? value)
    {
        _sourceListener.Listen(value);
        RefreshData();
    }

    private void SetReader<T>(ref T? field, T? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null) where T : class
    {
        if (ReferenceEquals(field, value))
            return;
        OnPropertyChanging(name);
        field = value;
        OnPropertyChanged(name);
        RefreshData();
    }
}
