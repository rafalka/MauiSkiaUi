using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi.DataGrid;

/// <summary>Shared declarations of the package's bindable properties, as SkiaUi.Maui's own <c>SkUiBindable</c>.</summary>
internal static class SkUiDataGridBindable
{
    /// <summary>
    /// The members <see cref="BindableProperty.Create"/> requires of its declaring type. Each class passes itself through a private
    /// <c>BindableDeclaringType</c> with these members: the trim analyzer walks a <c>typeof</c> at the call again for every property.
    /// </summary>
    internal const DynamicallyAccessedMemberTypes DeclaringTypeMembers = DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;

    /// <summary>Whether a value is the size of a column or row.</summary>
    internal static bool IsSize(object? value) => value is double size && double.IsFinite(size) && size > 0;

    internal static void ThrowIfNotSize(double value, string name)
    {
        if (!IsSize(value))
            throw new ArgumentOutOfRangeException(name, value, "The size must be finite and above zero.");
    }

    internal static void ThrowIfNotDefined<TEnum>(TEnum value, string name) where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(name, value, $"Not a value of {typeof(TEnum).Name}.");
    }
}
