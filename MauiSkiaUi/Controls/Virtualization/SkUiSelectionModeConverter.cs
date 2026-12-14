using System.Globalization;

namespace MauiSkiaUi;

/// <summary>
/// Binds a view model's MAUI <see cref="SelectionMode"/> to a drawn list's or picker's <see cref="SkUiSelectionMode"/>
/// (<c>SelectionMode="{Binding Mode, Converter={x:Static sk:SkUiSelectionModeConverter.Instance}}"</c>), so a view model
/// written for MAUI's <c>CollectionView</c> keeps its type. A cast between the enums would be wrong: MAUI's
/// <see cref="SelectionMode.Multiple"/> has the value of <see cref="SkUiSelectionMode.SingleDeselect"/>.
/// </summary>
/// <remarks>
/// Each direction converts to the enum the binding asks for: MAUI's <c>None</c>, <c>Single</c> and <c>Multiple</c> become
/// the drawn values of the same names, and back; <see cref="SkUiSelectionMode.SingleDeselect"/>, which MAUI does not have,
/// goes back as <see cref="SelectionMode.Single"/>. A value of the asked type passes as it is. Anything else (null, an
/// undefined value, another type) gives <see cref="BindableProperty.UnsetValue"/>, so the target keeps its default.
/// </remarks>
public sealed class SkUiSelectionModeConverter : IValueConverter
{
    /// <summary>The shared instance (the converter has no state).</summary>
    public static SkUiSelectionModeConverter Instance { get; } = new();

    /// <summary>The drawn selection mode for MAUI's <paramref name="mode"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined <see cref="SelectionMode"/>.</exception>
    public static SkUiSelectionMode ToSkUi(SelectionMode mode) => mode switch
    {
        SelectionMode.None => SkUiSelectionMode.None,
        SelectionMode.Single => SkUiSelectionMode.Single,
        SelectionMode.Multiple => SkUiSelectionMode.Multiple,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, $"Not a defined {nameof(SelectionMode)}.")
    };

    /// <summary>MAUI's selection mode for <paramref name="mode"/>: <see cref="SkUiSelectionMode.SingleDeselect"/> gives <see cref="SelectionMode.Single"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined <see cref="SkUiSelectionMode"/>.</exception>
    public static SelectionMode ToMaui(SkUiSelectionMode mode) => mode switch
    {
        SkUiSelectionMode.None => SelectionMode.None,
        SkUiSelectionMode.Single or SkUiSelectionMode.SingleDeselect => SelectionMode.Single,
        SkUiSelectionMode.Multiple => SelectionMode.Multiple,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, $"Not a defined {nameof(SkUiSelectionMode)}.")
    };

    /// <inheritdoc />
    /// <remarks>To <see cref="SkUiSelectionMode"/>, unless <paramref name="targetType"/> is MAUI's <see cref="SelectionMode"/>.</remarks>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Map(value, targetType, toSkUi: true);

    /// <inheritdoc />
    /// <remarks>To MAUI's <see cref="SelectionMode"/>, unless <paramref name="targetType"/> is <see cref="SkUiSelectionMode"/>.</remarks>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Map(value, targetType, toSkUi: false);

    private static object? Map(object? value, Type? targetType, bool toSkUi)
    {
        // A nullable target (a view model's SelectionMode?) asks for the enum under it.
        targetType = targetType is null ? null : Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (targetType == typeof(SkUiSelectionMode))
            toSkUi = true;
        else if (targetType == typeof(SelectionMode))
            toSkUi = false;
        return (value, toSkUi) switch
        {
            (SelectionMode mode, true) when Enum.IsDefined(mode) => ToSkUi(mode),
            (SkUiSelectionMode mode, true) when Enum.IsDefined(mode) => mode,
            (SkUiSelectionMode mode, false) when Enum.IsDefined(mode) => ToMaui(mode),
            (SelectionMode mode, false) when Enum.IsDefined(mode) => mode,
            _ => BindableProperty.UnsetValue
        };
    }
}
