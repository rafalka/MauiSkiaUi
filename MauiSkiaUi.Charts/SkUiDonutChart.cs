using System.Collections;
using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A ring with a slice per item, for the parts of a whole; a pie with an <see cref="InnerRadius"/> of 0: a <see cref="SkUiCoreHost"/> around a
/// <see cref="SkUiCoreDonutChart"/>, the same with bindable properties. It is as large as fits in the middle of its space, and 100 DIPs unless its parent
/// or a size request says otherwise. New values are drawn at once.
/// </summary>
/// <remarks>
/// <para>The hole is free: put a text over it. Names are not drawn, so show beside it which color means what.</para>
/// <para>
/// Screen readers get the names with their values; without <see cref="SliceName"/> and <see cref="NameBinding"/> they pass over it, unless it has a
/// <c>SemanticProperties.Description</c>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// &lt;charts:SkUiDonutChart ItemsSource="{Binding States}" ValueBinding="{Binding Count}" NameBinding="{Binding Name}"
///                        ColorBinding="{Binding Color}" WidthRequest="80" HeightRequest="80" /&gt;
/// </code>
/// </example>
public class SkUiDonutChart : SkUiCoreHost
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiDonutChart);

    // A field initializer: an implicit style applies inside the base constructor, before the constructor body.
    private readonly SkUiCoreDonutChart _donut = new();

    /// <summary>Bindable <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiDonutChart)view)._donut.SetItemsSource((IEnumerable?)value));

    /// <summary>Bindable <see cref="InnerRadius"/>.</summary>
    public static readonly BindableProperty InnerRadiusProperty = BindableProperty.Create(nameof(InnerRadius), typeof(double), BindableDeclaringType, SkUiCoreDonutChart.DefaultInnerRadius,
        validateValue: static (_, value) => SkUiCoreDonutChart.IsInnerRadius(value), propertyChanged: static (view, _, value) => ((SkUiDonutChart)view)._donut.SetInnerRadius((double)value));

    /// <summary>Bindable <see cref="StartAngle"/>.</summary>
    public static readonly BindableProperty StartAngleProperty = BindableProperty.Create(nameof(StartAngle), typeof(double), BindableDeclaringType, SkUiCoreDonutChart.DefaultStartAngle,
        validateValue: static (_, value) => value is double angle && double.IsFinite(angle), propertyChanged: static (view, _, value) => ((SkUiDonutChart)view)._donut.SetStartAngle((double)value));

    /// <summary>Bindable <see cref="ChartStyle"/>.</summary>
    public static readonly BindableProperty ChartStyleProperty = BindableProperty.Create(nameof(ChartStyle), typeof(SkUiChartStyle), BindableDeclaringType, SkUiChartStyle.Default,
        validateValue: static (_, value) => value is SkUiChartStyle style && style.FindInvalidValue() is null,
        propertyChanged: static (view, _, value) => ((SkUiDonutChart)view)._donut.SetChartStyle((SkUiChartStyle)value));

    /// <summary>Creates a donut without slices.</summary>
    public SkUiDonutChart()
    {
        SetContent(_donut);
        _donut.SetExcludedWithChildren(true); // this view tells what it shows
        _donut.DescriptionChanged += (_, _) => InvalidateSemantics();
    }

    /// <inheritdoc cref="SkUiCoreDonutChart.ItemsSource" />
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <inheritdoc cref="SkUiCoreDonutChart.SliceValue" />
    public Func<object, double>? SliceValue { get => _donut.SliceValue; set => SetReader(_donut.SliceValue, value, static (donut, reader) => donut.SetSliceValue(reader), nameof(SliceValue)); }

    /// <inheritdoc cref="SkUiCoreDonutChart.SliceName" />
    public Func<object, string?>? SliceName { get => _donut.SliceName; set => SetReader(_donut.SliceName, value, static (donut, reader) => donut.SetSliceName(reader), nameof(SliceName)); }

    /// <inheritdoc cref="SkUiCoreDonutChart.SliceColor" />
    public Func<object, Color?>? SliceColor { get => _donut.SliceColor; set => SetReader(_donut.SliceColor, value, static (donut, reader) => donut.SetSliceColor(reader), nameof(SliceColor)); }

    /// <inheritdoc cref="SkUiCoreDonutChart.ValueBinding" />
    public BindingBase? ValueBinding { get => _donut.ValueBinding; set => SetReader(_donut.ValueBinding, value, static (donut, reader) => donut.SetValueBinding(reader), nameof(ValueBinding)); }

    /// <inheritdoc cref="SkUiCoreDonutChart.NameBinding" />
    public BindingBase? NameBinding { get => _donut.NameBinding; set => SetReader(_donut.NameBinding, value, static (donut, reader) => donut.SetNameBinding(reader), nameof(NameBinding)); }

    /// <inheritdoc cref="SkUiCoreDonutChart.ColorBinding" />
    public BindingBase? ColorBinding { get => _donut.ColorBinding; set => SetReader(_donut.ColorBinding, value, static (donut, reader) => donut.SetColorBinding(reader), nameof(ColorBinding)); }

    /// <inheritdoc cref="SkUiCoreDonutChart.InnerRadius" />
    public double InnerRadius { get => (double)GetValue(InnerRadiusProperty); set => SetValue(InnerRadiusProperty, value); }

    /// <inheritdoc cref="SkUiCoreDonutChart.StartAngle" />
    public double StartAngle { get => (double)GetValue(StartAngleProperty); set => SetValue(StartAngleProperty, value); }

    /// <inheritdoc cref="SkUiCoreDonutChart.ChartStyle" />
    public SkUiChartStyle ChartStyle { get => (SkUiChartStyle)GetValue(ChartStyleProperty); set => SetValue(ChartStyleProperty, value); }

    /// <summary>The drawn donut, for tests.</summary>
    internal SkUiCoreDonutChart CoreDonut => _donut;

    /// <inheritdoc cref="SkUiCoreDonutChart.RefreshData" />
    public void RefreshData() => _donut.RefreshData();

    /// <summary>Sets <see cref="ItemsSource"/>.</summary>
    public SkUiDonutChart SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Sets <see cref="SliceValue"/>.</summary>
    public SkUiDonutChart SetSliceValue(Func<object, double>? value) { SliceValue = value; return this; }

    /// <summary>Sets <see cref="SliceName"/>.</summary>
    public SkUiDonutChart SetSliceName(Func<object, string?>? value) { SliceName = value; return this; }

    /// <summary>Sets <see cref="SliceColor"/>.</summary>
    public SkUiDonutChart SetSliceColor(Func<object, Color?>? value) { SliceColor = value; return this; }

    /// <summary>Sets <see cref="ValueBinding"/>.</summary>
    public SkUiDonutChart SetValueBinding(BindingBase? value) { ValueBinding = value; return this; }

    /// <summary>Sets <see cref="NameBinding"/>.</summary>
    public SkUiDonutChart SetNameBinding(BindingBase? value) { NameBinding = value; return this; }

    /// <summary>Sets <see cref="ColorBinding"/>.</summary>
    public SkUiDonutChart SetColorBinding(BindingBase? value) { ColorBinding = value; return this; }

    /// <summary>Sets <see cref="InnerRadius"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not from 0 to less than 1.</exception>
    public SkUiDonutChart SetInnerRadius(double value) { SkUiCoreDonutChart.ThrowIfNotInnerRadius(value); InnerRadius = value; return this; }

    /// <summary>Sets <see cref="StartAngle"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiDonutChart SetStartAngle(double value) { SkUiCoreDonutChart.ThrowIfNotAngle(value); StartAngle = value; return this; }

    /// <summary>Sets <see cref="ChartStyle"/>.</summary>
    /// <exception cref="ArgumentException">A value of the style is out of range.</exception>
    public SkUiDonutChart SetChartStyle(SkUiChartStyle value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.FindInvalidValue() is { } invalid)
            throw new ArgumentException($"{invalid} is out of range.", nameof(value));
        ChartStyle = value;
        return this;
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        _donut.Describe(info);
    }

    private void SetReader<T>(T? current, T? value, Action<SkUiCoreDonutChart, T?> set, string name) where T : class
    {
        if (ReferenceEquals(current, value))
            return;
        OnPropertyChanging(name);
        set(_donut, value);
        OnPropertyChanged(name);
    }
}
