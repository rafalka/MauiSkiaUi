using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>Shared declarations for the drawn controls' bindable properties.</summary>
internal static class SkUiBindable
{
    /// <summary>
    /// The members <see cref="BindableProperty.Create"/> requires of its <c>declaringType</c> argument (MAUI's
    /// <c>[DynamicallyAccessedMembers]</c> on that parameter).
    /// </summary>
    /// <remarks>
    /// Each class passes its own type to <c>BindableProperty.Create</c> through a private static
    /// <c>BindableDeclaringType</c> property annotated with these members, never a <c>typeof(...)</c> at the call.
    /// For a <c>typeof</c> that flows into an annotated parameter, the trim analyzer (ILLink's
    /// <c>DynamicallyAccessedMembersAnalyzer</c>) walks every public method and property of the type and all its base
    /// types at each call, without caching. Across the library's ~850 bindable properties that took ~80 s of every
    /// library build. The annotated property is walked once per class, and each call then only compares
    /// annotations. The trimmer keeps the same members either way. If MAUI widens the parameter's annotation, the
    /// analyzer reports the calls (IL2072, an error in this build), and this constant has to follow.
    /// </remarks>
    internal const DynamicallyAccessedMemberTypes DeclaringTypeMembers =
        DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;
}
