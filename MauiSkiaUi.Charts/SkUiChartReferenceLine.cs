using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Shapes;

namespace MauiSkiaUi.Charts;

/// <summary>
/// A line across the plot at a value of an axis, over the series: a goal, a limit, today. It is one of the axis's
/// <see cref="SkUiChartAxis.Lines"/>: level for the y axis, upright for the x axis. Bindable, with the axis's binding context.
/// </summary>
/// <example>
/// <code>
/// &lt;charts:SkUiChart.YAxis&gt;
///     &lt;charts:SkUiChartAxis&gt;
///         &lt;charts:SkUiChartReferenceLine Position="{Binding Goal}" Text="Goal" StrokeDashArray="4,3" /&gt;
///     &lt;/charts:SkUiChartAxis&gt;
/// &lt;/charts:SkUiChart.YAxis&gt;
/// </code>
/// </example>
public class SkUiChartReferenceLine : Element
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiChartReferenceLine);

    /// <summary>Bindable property for <see cref="Position"/>.</summary>
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(nameof(Position), typeof(double?), BindableDeclaringType, null,
        validateValue: static (_, value) => SkUiChartBindable.IsNumberOrNull(value));

    /// <summary>Bindable property for <see cref="Text"/>.</summary>
    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="Color"/>.</summary>
    public static readonly BindableProperty ColorProperty = BindableProperty.Create(nameof(Color), typeof(Color), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="TextColor"/>.</summary>
    public static readonly BindableProperty TextColorProperty = BindableProperty.Create(nameof(TextColor), typeof(Color), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="StrokeWidth"/>.</summary>
    public static readonly BindableProperty StrokeWidthProperty = BindableProperty.Create(nameof(StrokeWidth), typeof(double), BindableDeclaringType, 1d,
        validateValue: static (_, value) => SkUiChartBindable.IsSize(value));

    /// <summary>Bindable property for <see cref="StrokeDashArray"/>.</summary>
    public static readonly BindableProperty StrokeDashArrayProperty = BindableProperty.Create(nameof(StrokeDashArray), typeof(DoubleCollection), BindableDeclaringType, null);

    /// <summary>
    /// Where on the axis the line is; <c>null</c> (default): nowhere. A date is its <see cref="DateTime.Ticks"/>
    /// (<see cref="SetPosition(DateTime?)"/>), a category its place, from 0. An axis without a minimum or maximum of its own makes room for it.
    /// </summary>
    public double? Position { get => (double?)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    /// <summary>
    /// What the line means. For the y axis it is over the line at the end of the plot, for the x axis above the plot beside the line; without
    /// room for it, it is left out. Screen readers get it with the names of the series.
    /// </summary>
    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>The line's color; <c>null</c> (default): that of all texts (<see cref="SkUiChartStyle.TextColor"/>).</summary>
    public Color? Color { get => (Color?)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    /// <summary>The text's color; <c>null</c> (default): that of all texts.</summary>
    public Color? TextColor { get => (Color?)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }

    /// <summary>Width of the line in DIPs.</summary>
    public double StrokeWidth { get => (double)GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }

    /// <summary>
    /// Lengths of dashes and the gaps between them, in stroke widths, as MAUI's shapes have them; <c>null</c> or empty (default): a solid line. Set another
    /// collection to change it.
    /// </summary>
    public DoubleCollection? StrokeDashArray { get => (DoubleCollection?)GetValue(StrokeDashArrayProperty); set => SetValue(StrokeDashArrayProperty, value); }

    /// <summary>Sets <see cref="Position"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiChartReferenceLine SetPosition(double? value) { SkUiChartBindable.ThrowIfNotNumberOrNull(value, nameof(value)); Position = value; return this; }

    /// <summary>Sets <see cref="Position"/> on a date axis.</summary>
    public SkUiChartReferenceLine SetPosition(DateTime? value) { Position = value?.Ticks; return this; }

    /// <summary>Sets <see cref="Text"/>.</summary>
    public SkUiChartReferenceLine SetText(string? value) { Text = value; return this; }

    /// <summary>Sets <see cref="Color"/>.</summary>
    public SkUiChartReferenceLine SetColor(Color? value) { Color = value; return this; }

    /// <summary>Sets <see cref="TextColor"/>.</summary>
    public SkUiChartReferenceLine SetTextColor(Color? value) { TextColor = value; return this; }

    /// <summary>Sets <see cref="StrokeWidth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a finite number above zero.</exception>
    public SkUiChartReferenceLine SetStrokeWidth(double value) { SkUiChartBindable.ThrowIfNotSize(value, nameof(value)); StrokeWidth = value; return this; }

    /// <summary>Sets <see cref="StrokeDashArray"/>.</summary>
    public SkUiChartReferenceLine SetStrokeDashArray(DoubleCollection? value) { StrokeDashArray = value; return this; }

    /// <summary>The dashes in DIPs, in pairs; <c>null</c>: a solid line, also for lengths that cannot be drawn.</summary>
    internal float[]? GetDashes()
    {
        if (StrokeDashArray is not { Count: > 0 } lengths || lengths.Any(length => !double.IsFinite(length) || length < 0) || lengths.Sum() <= 0)
            return null;
        var dashes = lengths.Select(length => (float)(length * StrokeWidth)).ToArray();
        return dashes.Length % 2 == 0 ? dashes : [.. dashes, .. dashes]; // an odd number starts over with a gap
    }
}
