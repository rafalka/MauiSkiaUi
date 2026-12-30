using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi.Charts;

/// <summary>Shared declarations of the package's bindable properties, as SkiaUi.Maui's own <c>SkUiBindable</c>.</summary>
internal static class SkUiChartBindable
{
    /// <summary>
    /// The members <see cref="BindableProperty.Create"/> requires of its declaring type. Each class passes itself through a private
    /// <c>BindableDeclaringType</c> with these members: the trim analyzer walks a <c>typeof</c> at the call again for every property.
    /// </summary>
    internal const DynamicallyAccessedMemberTypes DeclaringTypeMembers = DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;

    internal static BindableProperty.ValidateValueDelegate Defined<TEnum>() where TEnum : struct, Enum => static (_, value) => value is TEnum item && Enum.IsDefined(item);

    /// <summary>Whether a value is a width or size to draw with.</summary>
    internal static bool IsSize(object? value) => value is double size && double.IsFinite(size) && size > 0;

    internal static void ThrowIfNotSize(double value, string name)
    {
        if (!IsSize(value))
            throw new ArgumentOutOfRangeException(name, value, "The width must be finite and above zero.");
    }

    /// <summary>Whether a value is a place on an axis, or none.</summary>
    internal static bool IsNumberOrNull(object? value) => value is null || (value is double number && double.IsFinite(number));

    internal static void ThrowIfNotNumberOrNull(double? value, string name)
    {
        if (!IsNumberOrNull(value))
            throw new ArgumentOutOfRangeException(name, value, "A place on an axis must be a finite number.");
    }

    internal static void ThrowIfNotDefined<TEnum>(TEnum value, string name) where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(name, value, $"Not a value of {typeof(TEnum).Name}.");
    }
}
