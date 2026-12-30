using System.Collections;
using System.Globalization;

namespace MauiSkiaUi.Charts;

/// <summary>A series's values, copied from its items: drawing never reads the app's objects.</summary>
/// <param name="Xs">The x of each point; on a category axis, its place in the source.</param>
/// <param name="Ys">The y of each point; NaN is a gap.</param>
/// <param name="Names">The category of each point; <c>null</c> when they were not read.</param>
/// <param name="Colors">The color of each point that has its own; <c>null</c> when nothing gives any.</param>
internal sealed record SkUiChartData(double[] Xs, double[] Ys, string[]? Names, Color?[]? Colors = null)
{
    public SkUiChartRange XRange { get; } = default(SkUiChartRange).Include(Xs);

    public SkUiChartRange YRange { get; } = default(SkUiChartRange).Include(Ys);
}

/// <summary>Reads the values of items through functions or bindings.</summary>
internal static class SkUiChartReader
{
    public static SkUiChartData Read(IEnumerable? source, Func<object, double>? xValue, Func<object, string?>? xText, BindingBase? xBinding,
        Func<object, double>? yValue, BindingBase? yBinding, bool readsNames, Func<object, Color?>? color = null, BindingBase? colorBinding = null)
    {
        // Plain numbers, the common case of a long line: no boxing.
        if (source is ICollection<double> numbers && xValue is null && xText is null && xBinding is null && yValue is null && yBinding is null
            && color is null && colorBinding is null)
        {
            var values = new double[numbers.Count];
            numbers.CopyTo(values, 0);
            return new SkUiChartData(Positions(values.Length), values, readsNames ? Array.ConvertAll(Positions(values.Length), PositionName) : null);
        }

        var items = source is null ? [] : source.Cast<object?>().ToArray();
        var xs = xValue is not null ? Array.ConvertAll(items, item => item is null ? double.NaN : xValue(item)) : null;
        var ys = yValue is not null ? Array.ConvertAll(items, item => item is null ? double.NaN : yValue(item)) : null;
        var bound = xBinding is null || (xs is not null && !readsNames) ? null : ReadBinding(items, xBinding);
        ys ??= Array.ConvertAll(yBinding is null ? items : ReadBinding(items, yBinding), ToNumber);
        string[]? names = null;
        if (readsNames)
        {
            names = new string[items.Length];
            for (var index = 0; index < items.Length; index++)
                names[index] = (xText is not null && items[index] is { } item ? xText(item) : Convert.ToString(bound?[index], CultureInfo.CurrentCulture)) is { Length: > 0 } name
                    ? name
                    : PositionName(index);
        }
        xs ??= bound is null ? Positions(items.Length) : Array.ConvertAll(bound, ToNumber);
        return new SkUiChartData(xs, ys, names, ReadColors(items, color, colorBinding));
    }

    private static Color?[]? ReadColors(object?[] items, Func<object, Color?>? color, BindingBase? binding)
    {
        if (color is null && binding is null)
            return null;
        var colors = binding is null ? new Color?[items.Length] : Array.ConvertAll(ReadBinding(items, binding), static value => value as Color);
        if (color is not null)
            for (var index = 0; index < items.Length; index++)
                if (items[index] is { } item && color(item) is { } own)
                    colors[index] = own;
        return colors;
    }

    /// <summary>A value as a number: a date or time as its ticks, NaN (a gap) for what is none.</summary>
    internal static double ToNumber(object? value) => value switch
    {
        double number => number,
        DateTime date => date.Ticks,
        DateTimeOffset date => date.DateTime.Ticks,
        DateOnly date => date.ToDateTime(TimeOnly.MinValue).Ticks,
        TimeSpan time => time.Ticks,
        string text => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN,
        IConvertible number when number.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal => number.ToDouble(CultureInfo.InvariantCulture),
        _ => double.NaN
    };

    private static double[] Positions(int count)
    {
        var positions = new double[count];
        for (var index = 0; index < count; index++)
            positions[index] = index;
        return positions;
    }

    private static string PositionName(double index) => (index + 1).ToString(CultureInfo.CurrentCulture);

    private static object?[] ReadBinding(object?[] items, BindingBase binding)
    {
        var probe = new Probe();
        try
        {
            return Array.ConvertAll(items, item => probe.Read(item, binding));
        }
        finally
        {
            probe.Release();
        }
    }

    /// <summary>Evaluates a binding for one item at a time, its binding context. The binding is applied only while values are read, so series can share it.</summary>
    private sealed class Probe : BindableObject
    {
        private static readonly BindableProperty ValueProperty = BindableProperty.CreateAttached("ChartValue", typeof(object), typeof(Probe), null);
        private bool _isApplied;

        public object? Read(object? item, BindingBase binding)
        {
            BindingContext = item;
            if (!_isApplied)
            {
                _isApplied = true; // first: a binding that fails is applied all the same
                SetBinding(ValueProperty, binding);
            }
            return GetValue(ValueProperty);
        }

        public void Release()
        {
            if (_isApplied)
                RemoveBinding(ValueProperty);
            BindingContext = null;
        }
    }
}
