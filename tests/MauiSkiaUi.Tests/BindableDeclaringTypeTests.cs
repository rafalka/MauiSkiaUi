using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The library passes each class's annotated <c>BindableDeclaringType</c> to <c>BindableProperty.Create*</c>, never a
/// <c>typeof(...)</c>: the trim analyzer walks every member of a <c>typeof</c>'s type at each call, which cost ~80 s per
/// library build (<c>SkUiBindable.DeclaringTypeMembers</c>). A <c>typeof</c> compiles and passes the analyzer, so only this
/// scan of the sources catches one.
/// </summary>
public partial class BindableDeclaringTypeTests
{
    [Fact]
    public void BindablePropertiesTakeTheAnnotatedDeclaringType()
    {
        var library = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "MauiSkiaUi"));
        Assert.True(Directory.Exists(library), library);
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(library, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{sep}obj{sep}") && !path.Contains($"{sep}bin{sep}"))
            .ToList();

        var calls = 0;
        var offenders = new List<string>();
        foreach (var path in files)
        {
            var source = File.ReadAllText(path);
            foreach (Match match in CreateCall().Matches(source))
            {
                calls++;
                var declaringType = ThirdArgument(source, match.Index + match.Length);
                if (declaringType is not null && declaringType.StartsWith("typeof(", StringComparison.Ordinal))
                {
                    var line = source.AsSpan(0, match.Index).Count('\n') + 1;
                    offenders.Add($"{Path.GetRelativePath(library, path)}:{line} {declaringType}");
                }
            }
        }

        Assert.True(calls > 500, $"found only {calls} BindableProperty.Create calls under {library}");
        Assert.True(offenders.Count == 0, "Pass BindableDeclaringType, not typeof(...):\n" + string.Join("\n", offenders));
    }

    // The source scan cannot see a wrong BindableDeclaringType (typeof(Sibling)) or a nested class that falls back to its
    // outer class's: both compile and pass the analyzer, but give the properties the wrong declaring type. A field that
    // reuses another class's property (SkUiLayout.IsClippedToBoundsProperty = SkUiView's) is fine when that class holds it.
    [Fact]
    public void EveryBindablePropertyIsDeclaredByTheClassThatCreatesIt()
    {
        var checkedFields = 0;
        var offenders = new List<string>();
        // Generic controls (SkUiValuePicker<T>, SkUiStepper<T>, SkUiNumericEntry<T>) are read closed over int.
        foreach (var type in typeof(SkUiView).Assembly.GetTypes().Where(type => BindableFields(type).Any()))
        {
            var owner = type.IsGenericTypeDefinition
                ? type.MakeGenericType(type.GetGenericArguments().Select(_ => typeof(int)).ToArray())
                : type;
            foreach (var field in BindableFields(owner))
            {
                if (PropertyOf(field.GetValue(null)) is not { } property)
                    continue;
                checkedFields++;
                if (property.DeclaringType == owner || IsHeldBy(property.DeclaringType, property))
                    continue;
                offenders.Add($"{owner.Name}.{field.Name}: declared by {property.DeclaringType.Name}");
            }
        }

        Assert.True(checkedFields > 500, $"checked only {checkedFields} bindable property fields");
        Assert.True(offenders.Count == 0, "Each class passes its own BindableDeclaringType:\n" + string.Join("\n", offenders));
    }

    private static IEnumerable<FieldInfo> BindableFields(Type type) =>
        type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(field => field.FieldType == typeof(BindableProperty) || field.FieldType == typeof(BindablePropertyKey));

    private static BindableProperty? PropertyOf(object? value) =>
        value as BindableProperty ?? (value as BindablePropertyKey)?.BindableProperty;

    private static bool IsHeldBy(Type type, BindableProperty property) =>
        BindableFields(type).Any(field => ReferenceEquals(PropertyOf(field.GetValue(null)), property));

    // The third positional argument of the call whose argument list starts at start (null when it is named or missing).
    private static string? ThirdArgument(string source, int start)
    {
        var depth = 0;
        var index = 0;
        var argumentStart = start;
        for (var i = start; i < source.Length; i++)
        {
            var c = source[i];
            if (c == '"')
            {
                i = source.IndexOf('"', i + 1);
                if (i < 0)
                    return null;
                continue;
            }
            if (c is '(' or '[' or '{')
                depth++;
            else if (c is ')' or ']' or '}')
            {
                if (depth == 0)
                    return index == 2 ? Argument(source, argumentStart, i) : null;
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                if (index == 2)
                    return Argument(source, argumentStart, i);
                index++;
                argumentStart = i + 1;
            }
        }
        return null;
    }

    private static string? Argument(string source, int from, int to)
    {
        var argument = source[from..to].Trim();
        return argument.Contains(':') && !argument.StartsWith("typeof(", StringComparison.Ordinal) ? null : argument;
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    [GeneratedRegex(@"\bBindableProperty\.Create(?:Attached)?(?:ReadOnly)?\(")]
    private static partial Regex CreateCall();
}
