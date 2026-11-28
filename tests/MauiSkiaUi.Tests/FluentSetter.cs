using System.Reflection;
using System.Runtime.CompilerServices;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A fluent <c>SetX</c> found by reflection: an instance method, or a generic extension member
/// (<c>extension&lt;T&gt;(T node) where T : SkUiCoreLabel { public T SetText(...) }</c>, compiled to a static
/// <c>SetText&lt;T&gt;(T, string?)</c>) closed over the type it is looked up on. Reflection tests that probe setters use it, so
/// they see both forms while the library moves from one to the other (decision D13 of plan 1.19, proposed).
/// </summary>
internal sealed record FluentSetter(MethodInfo Method, bool IsExtension)
{
    /// <summary>The setter's name (<c>SetText</c>).</summary>
    public string Name => Method.Name;

    /// <summary>The value parameters (an extension's receiver left out).</summary>
    public ParameterInfo[] Parameters => IsExtension ? Method.GetParameters()[1..] : Method.GetParameters();

    /// <summary>What the setter returns (for an extension closed over a type: that type).</summary>
    public Type ReturnType => Method.ReturnType;

    /// <summary>Calls the setter on <paramref name="target"/>; it throws a <see cref="TargetInvocationException"/>.</summary>
    public object? Invoke(object target, object?[] arguments) =>
        IsExtension ? Method.Invoke(null, [target, .. arguments]) : Method.Invoke(target, arguments);

    /// <summary>
    /// The public <c>Set*</c> methods of <paramref name="type"/>: its instance ones (declared on it, or on it and its bases), and
    /// the extension members whose receiver constraint is the type (or, unless <paramref name="declaredOnly"/>, a base of it).
    /// </summary>
    public static IEnumerable<FluentSetter> Of(Type type, bool declaredOnly = false)
    {
        var flags = BindingFlags.Public | BindingFlags.Instance | (declaredOnly ? BindingFlags.DeclaredOnly : 0);
        foreach (var method in type.GetMethods(flags))
        {
            if (method.Name.StartsWith("Set", StringComparison.Ordinal) && !method.IsSpecialName)
                yield return new FluentSetter(method, false);
        }
        if (type.ContainsGenericParameters)
            yield break;
        foreach (var extension in ExtensionSetters(type.Assembly).Concat(ExtensionSetters(typeof(SkUiView).Assembly)).Distinct())
        {
            var constraints = extension.GetGenericArguments()[0].GetGenericParameterConstraints();
            var applies = declaredOnly
                ? constraints.Length == 1 && constraints[0] == type
                : constraints.All(c => c.IsAssignableFrom(type));
            if (applies)
                yield return new FluentSetter(extension.MakeGenericMethod(type), true);
        }
    }

    private static readonly Dictionary<Assembly, MethodInfo[]> Cache = [];

    /// <summary>
    /// The public generic extension methods named <c>Set*</c> whose receiver is their one type parameter (classic
    /// <c>this T</c> methods and the implementations of C# 14 extension blocks look the same in metadata).
    /// </summary>
    private static MethodInfo[] ExtensionSetters(Assembly assembly)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(assembly, out var found))
                return found;
            found = [.. assembly.GetExportedTypes()
                .Where(t => t is { IsAbstract: true, IsSealed: true, IsGenericType: false }
                    && t.IsDefined(typeof(ExtensionAttribute), false))
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(m => m.Name.StartsWith("Set", StringComparison.Ordinal) && m.IsDefined(typeof(ExtensionAttribute), false)
                    && m.IsGenericMethodDefinition && m.GetGenericArguments() is [var t]
                    && m.GetParameters() is [{ ParameterType: var receiver }, ..] && receiver == t && m.ReturnType == t)];
            Cache[assembly] = found;
            return found;
        }
    }
}
