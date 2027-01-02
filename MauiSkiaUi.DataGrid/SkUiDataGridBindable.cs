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

    /// <summary>Whether a value is a column's width: a size above zero, a share above zero or as wide as the content.</summary>
    internal static bool IsColumnWidth(object? value) => value is GridLength length && (length.IsAuto || IsSize(length.Value));

    internal static void ThrowIfNotColumnWidth(GridLength value, string name)
    {
        if (!IsColumnWidth(value))
            throw new ArgumentOutOfRangeException(name, value, "The width must be finite and above zero, or Auto.");
    }

    internal static void ThrowIfNotMinimum(double value, string name)
    {
        if (!IsMinimum(value))
            throw new ArgumentOutOfRangeException(name, value, "The smallest size must be finite and not negative.");
    }

    internal static bool IsMinimum(object? value) => value is double size && double.IsFinite(size) && size >= 0;

    internal static void ThrowIfNotMaximum(double value, string name)
    {
        if (!IsMaximum(value))
            throw new ArgumentOutOfRangeException(name, value, "The largest size must be above zero; it can be infinite.");
    }

    internal static bool IsMaximum(object? value) => value is > 0d;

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
