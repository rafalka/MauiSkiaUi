using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi.Charts;

/// <summary>
/// An axis of a <see cref="SkUiChart"/> or <see cref="SkUiCoreChart"/>: what its values are, where it starts and ends, and its
/// texts. Bindable, so XAML binds it to the chart's view model; charts follow every change and are not kept alive.
/// </summary>
public class SkUiChartAxis : Element
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiChartAxis);

    /// <summary>Bindable property for <see cref="Kind"/>.</summary>
    public static readonly BindableProperty KindProperty = BindableProperty.Create(nameof(Kind), typeof(SkUiChartAxisKind), BindableDeclaringType, SkUiChartAxisKind.Numeric,
        validateValue: SkUiChartBindable.Defined<SkUiChartAxisKind>());

    /// <summary>Bindable property for <see cref="Minimum"/>.</summary>
    public static readonly BindableProperty MinimumProperty = BindableProperty.Create(nameof(Minimum), typeof(double?), BindableDeclaringType, null, validateValue: IsEnd);

    /// <summary>Bindable property for <see cref="Maximum"/>.</summary>
    public static readonly BindableProperty MaximumProperty = BindableProperty.Create(nameof(Maximum), typeof(double?), BindableDeclaringType, null, validateValue: IsEnd);

    /// <summary>Bindable property for <see cref="Title"/>.</summary>
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="LabelFormat"/>.</summary>
    public static readonly BindableProperty LabelFormatProperty = BindableProperty.Create(nameof(LabelFormat), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="ShowsGridLines"/>.</summary>
    public static readonly BindableProperty ShowsGridLinesProperty = BindableProperty.Create(nameof(ShowsGridLines), typeof(bool?), BindableDeclaringType, null);

    /// <summary>What the values are.</summary>
    public SkUiChartAxisKind Kind { get => (SkUiChartAxisKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>
    /// Where the axis starts, exactly; <c>null</c> (default): from the data, on a numeric axis moved out to a round value. A date is its
    /// <see cref="DateTime.Ticks"/> (<see cref="SetMinimum(DateTime?)"/>). Not used by a category axis.
    /// </summary>
    public double? Minimum { get => (double?)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    /// <summary>Where the axis ends, exactly; <c>null</c> (default): from the data, as <see cref="Minimum"/>.</summary>
    public double? Maximum { get => (double?)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>What the axis shows, e.g. "Orders per day".</summary>
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>
    /// .NET format of the labels in the current culture (<c>"C0"</c>, <c>"MMM yyyy"</c>); <c>null</c> (default): as many digits, or parts of a
    /// date, as the distance between two labels needs. A format that does not fit the axis's values is ignored.
    /// </summary>
    public string? LabelFormat { get => (string?)GetValue(LabelFormatProperty); set => SetValue(LabelFormatProperty, value); }

    /// <summary>Whether a line crosses the plot at each label; <c>null</c> (default): on the y axis only.</summary>
    public bool? ShowsGridLines { get => (bool?)GetValue(ShowsGridLinesProperty); set => SetValue(ShowsGridLinesProperty, value); }

    /// <summary>Sets <see cref="Kind"/>.</summary>
    public SkUiChartAxis SetKind(SkUiChartAxisKind value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        Kind = value;
        return this;
    }

    /// <summary>Sets <see cref="Minimum"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiChartAxis SetMinimum(double? value) { ThrowIfNoEnd(value); Minimum = value; return this; }

    /// <summary>Sets <see cref="Minimum"/> of a date axis.</summary>
    public SkUiChartAxis SetMinimum(DateTime? value) { Minimum = value?.Ticks; return this; }

    /// <summary>Sets <see cref="Maximum"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiChartAxis SetMaximum(double? value) { ThrowIfNoEnd(value); Maximum = value; return this; }

    /// <summary>Sets <see cref="Maximum"/> of a date axis.</summary>
    public SkUiChartAxis SetMaximum(DateTime? value) { Maximum = value?.Ticks; return this; }

    /// <summary>Sets <see cref="Title"/>.</summary>
    public SkUiChartAxis SetTitle(string? value) { Title = value; return this; }

    /// <summary>Sets <see cref="LabelFormat"/>.</summary>
    public SkUiChartAxis SetLabelFormat(string? value) { LabelFormat = value; return this; }

    /// <summary>Sets <see cref="ShowsGridLines"/>.</summary>
    public SkUiChartAxis SetShowsGridLines(bool? value) { ShowsGridLines = value; return this; }

    private static bool IsEnd(BindableObject axis, object? value) => value is null || (value is double end && double.IsFinite(end));

    private static void ThrowIfNoEnd(double? value)
    {
        if (value is { } end && !double.IsFinite(end))
            throw new ArgumentOutOfRangeException(nameof(value), value, "The end of an axis must be a finite number.");
    }
}
