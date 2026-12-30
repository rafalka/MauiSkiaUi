using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A small line, area or row of bars without axes, to show how the number beside it came about: a <see cref="SkUiCoreHost"/> around a
/// <see cref="SkUiCoreSparkline"/>, the same with bindable properties. It fills the width it gets and is 32 DIPs high unless its parent or
/// <see cref="VisualElement.HeightRequest"/> says otherwise. New values are drawn at once.
/// </summary>
/// <remarks>Screen readers pass over it, as the number beside it says more; one with <c>SemanticProperties.Description</c> is read.</remarks>
/// <example>
/// <code>&lt;charts:SkUiSparkline Values="{Binding Prices}" ShowsLastPoint="True" WidthRequest="80" /&gt;</code>
/// </example>
public class SkUiSparkline : SkUiCoreHost
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiSparkline);

    // A field initializer: an implicit style applies inside the base constructor, before the constructor body.
    private readonly SkUiCoreSparkline _sparkline = new();

    /// <summary>Bindable <see cref="Values"/>.</summary>
    public static readonly BindableProperty ValuesProperty = BindableProperty.Create(nameof(Values), typeof(IReadOnlyList<double>), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiSparkline)view)._sparkline.SetValues((IReadOnlyList<double>?)value));

    /// <summary>Bindable <see cref="Kind"/>.</summary>
    public static readonly BindableProperty KindProperty = BindableProperty.Create(nameof(Kind), typeof(SkUiSparklineKind), BindableDeclaringType, SkUiSparklineKind.Line,
        validateValue: SkUiChartBindable.Defined<SkUiSparklineKind>(), propertyChanged: static (view, _, value) => ((SkUiSparkline)view)._sparkline.SetKind((SkUiSparklineKind)value));

    /// <summary>Bindable <see cref="Color"/>.</summary>
    public static readonly BindableProperty ColorProperty = BindableProperty.Create(nameof(Color), typeof(Color), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiSparkline)view)._sparkline.SetColor((Color?)value));

    /// <summary>Bindable <see cref="StrokeWidth"/>.</summary>
    public static readonly BindableProperty StrokeWidthProperty = BindableProperty.Create(nameof(StrokeWidth), typeof(double), BindableDeclaringType, 1.5,
        validateValue: static (_, value) => SkUiChartBindable.IsSize(value), propertyChanged: static (view, _, value) => ((SkUiSparkline)view)._sparkline.SetStrokeWidth((double)value));

    /// <summary>Bindable <see cref="ShowsLastPoint"/>.</summary>
    public static readonly BindableProperty ShowsLastPointProperty = BindableProperty.Create(nameof(ShowsLastPoint), typeof(bool), BindableDeclaringType, false,
        propertyChanged: static (view, _, value) => ((SkUiSparkline)view)._sparkline.SetShowsLastPoint((bool)value));

    /// <summary>Creates a sparkline without values.</summary>
    public SkUiSparkline() => SetContent(_sparkline);

    /// <inheritdoc cref="SkUiCoreSparkline.Values" />
    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }

    /// <inheritdoc cref="SkUiCoreSparkline.Kind" />
    public SkUiSparklineKind Kind { get => (SkUiSparklineKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <inheritdoc cref="SkUiCoreSparkline.Color" />
    public Color? Color { get => (Color?)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    /// <inheritdoc cref="SkUiCoreSparkline.StrokeWidth" />
    public double StrokeWidth { get => (double)GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }

    /// <inheritdoc cref="SkUiCoreSparkline.ShowsLastPoint" />
    public bool ShowsLastPoint { get => (bool)GetValue(ShowsLastPointProperty); set => SetValue(ShowsLastPointProperty, value); }

    /// <summary>The drawn sparkline, for tests.</summary>
    internal SkUiCoreSparkline CoreSparkline => _sparkline;

    /// <inheritdoc cref="SkUiCoreSparkline.RefreshData" />
    public void RefreshData() => _sparkline.RefreshData();

    /// <summary>Sets <see cref="Values"/>.</summary>
    public SkUiSparkline SetValues(IReadOnlyList<double>? value) { Values = value; return this; }

    /// <summary>Sets <see cref="Kind"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a <see cref="SkUiSparklineKind"/>.</exception>
    public SkUiSparkline SetKind(SkUiSparklineKind value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        Kind = value;
        return this;
    }

    /// <summary>Sets <see cref="Color"/>.</summary>
    public SkUiSparkline SetColor(Color? value) { Color = value; return this; }

    /// <summary>Sets <see cref="StrokeWidth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a finite number above zero.</exception>
    public SkUiSparkline SetStrokeWidth(double value)
    {
        SkUiChartBindable.ThrowIfNotSize(value, nameof(value));
        StrokeWidth = value;
        return this;
    }

    /// <summary>Sets <see cref="ShowsLastPoint"/>.</summary>
    public SkUiSparkline SetShowsLastPoint(bool value) { ShowsLastPoint = value; return this; }
}
