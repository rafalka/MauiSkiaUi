using System.Reflection;
using System.Text;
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
        var library = LibrarySources();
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
                var declaringType = DeclaringTypeArgument(source, match.Index + match.Length);
                if (declaringType is not null && TypeOf().IsMatch(declaringType))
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

    // The library's sources, found from the test's output folder: CI builds map source paths to /_/, so CallerFilePath
    // cannot locate them there.
    private static string LibrarySources()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var library = Path.Combine(dir.FullName, "MauiSkiaUi");
            if (File.Exists(Path.Combine(library, "MauiSkiaUi.csproj")))
                return library;
        }
        Assert.Fail($"MauiSkiaUi/MauiSkiaUi.csproj not found above {AppContext.BaseDirectory}");
        return "";
    }

    // The declaringType argument of the call whose argument list starts at start: a named "declaringType:" argument
    // anywhere, else the third positional one (null when neither is there).
    private static string? DeclaringTypeArgument(string source, int start)
    {
        var arguments = TopLevelArguments(source, start);
        foreach (var argument in arguments)
        {
            if (NamedDeclaringType().Match(argument) is { Success: true } named)
                return argument[named.Length..].Trim();
        }
        return arguments.Count > 2 && !NamedArgument().IsMatch(arguments[2]) ? arguments[2] : null;
    }

    // The top-level arguments of the call whose argument list starts at start (after its opening parenthesis), trimmed and
    // without comments, so a comment before an argument cannot hide a typeof.
    private static List<string> TopLevelArguments(string source, int start)
    {
        var arguments = new List<string>();
        var current = new StringBuilder();
        var depth = 0;
        for (var i = start; i < source.Length; i++)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c == '/' && next is '/' or '*')
            {
                var end = next == '/' ? source.IndexOf('\n', i) : source.IndexOf("*/", i + 2, StringComparison.Ordinal) + 1;
                if (end <= 0)
                    break;
                current.Append(' ');
                i = end;
                continue;
            }
            if (c is '"' or '\'')
            {
                var end = LiteralEnd(source, i);
                current.Append(source, i, end - i + 1);
                i = end;
                continue;
            }
            if (c is '(' or '[' or '{')
                depth++;
            else if (c is ')' or ']' or '}')
            {
                if (depth == 0)
                {
                    arguments.Add(current.ToString().Trim());
                    return arguments;
                }
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                arguments.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        return arguments;
    }

    // The index of the quote that closes the literal opening at start: raw strings ("""...""") close on the same number of
    // quotes, verbatim strings (@"..." or $@"...") take "" as their only escape, other literals take backslash escapes.
    private static int LiteralEnd(string source, int start)
    {
        var quote = source[start];
        var verbatim = quote == '"' && start > 0 &&
                       (source[start - 1] == '@' || (source[start - 1] == '$' && start > 1 && source[start - 2] == '@'));
        if (quote == '"' && !verbatim)
        {
            var run = 0;
            while (start + run < source.Length && source[start + run] == '"')
                run++;
            if (run >= 3)
            {
                var close = source.IndexOf(new string('"', run), start + run, StringComparison.Ordinal);
                return close < 0 ? source.Length - 1 : close + run - 1;
            }
        }
        for (var i = start + 1; i < source.Length; i++)
        {
            if (verbatim && source[i] == '"')
            {
                if (i + 1 < source.Length && source[i + 1] == '"')
                {
                    i++;
                    continue;
                }
                return i;
            }
            if (!verbatim && source[i] == '\\')
                i++;
            else if (source[i] == quote)
                return i;
        }
        return source.Length - 1;
    }

    [GeneratedRegex(@"\bBindableProperty\.Create(?:Attached)?(?:ReadOnly)?\(")]
    private static partial Regex CreateCall();

    [GeneratedRegex(@"^typeof\s*\(")]
    private static partial Regex TypeOf();

    [GeneratedRegex(@"^declaringType\s*:")]
    private static partial Regex NamedDeclaringType();

    [GeneratedRegex(@"^@?[A-Za-z_]\w*\s*:(?!:)")]
    private static partial Regex NamedArgument();
}
