using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace MauiSkiaUi;

/// <summary>
/// The shortest day names on Windows. .NET builds its Windows runtime without ICU's short names, so
/// <see cref="DateTimeFormatInfo.ShortestDayNames"/> holds the narrow ones there ("M", "T"), where Linux gives the short ones
/// ("Mo", "Tu"). This reads the short names from the ICU library that is part of Windows (the one .NET itself uses).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class SkUiWindowsDayNames
{
    // Forwards to icu.dll since Windows 10 1903, and is the library itself on the older versions SkiaUi supports.
    private const string Icu = "icuin.dll";

    // udat.h: UDateFormatStyle and UDateFormatSymbolType.
    private const int DefaultStyle = 2; // the style .NET opens it with; only the symbols are read
    private const int StandaloneNarrowWeekdays = 15;
    private const int StandaloneShorterWeekdays = 21;
    private const int BufferLength = 100;

    private static Names? _names;

    /// <summary>One culture's names from Sunday, both <c>null</c> when ICU has none.</summary>
    private sealed record Names(string Culture, string[]? Narrow, string[]? Short);

    /// <summary>
    /// The culture's short name of <paramref name="day"/> when it holds the narrow names .NET gives on Windows; else its own name
    /// (names the app set, or a runtime that reads the short ones). Names the app set to exactly the narrow ones look like .NET's.
    /// </summary>
    public static string Shortest(DayOfWeek day, CultureInfo culture)
    {
        var format = culture.DateTimeFormat;
        var name = format.GetShortestDayName(day);
        // Read once per culture: a calendar asks for its seven names only when they change.
        var names = _names;
        if (names is null || names.Culture != culture.Name)
            _names = names = Read(culture.Name);
        if (names is not { Narrow: { } narrow, Short: { } shorter })
            return name;
        for (var index = 0; index < narrow.Length; index++)
            if (format.GetShortestDayName((DayOfWeek)index) != narrow[index])
                return name;
        return shorter[(int)day];
    }

    private static Names Read(string culture)
    {
        try
        {
            var status = 0; // ICU does nothing when it is passed an error
            var formatter = Open(DefaultStyle, DefaultStyle, Encoding.ASCII.GetBytes(culture + "@calendar=gregorian\0"), 0, 0, 0, 0, ref status);
            if (formatter == 0)
                return new Names(culture, null, null);
            try
            {
                return status > 0
                    ? new Names(culture, null, null)
                    : new Names(culture, Symbols(formatter, StandaloneNarrowWeekdays), Symbols(formatter, StandaloneShorterWeekdays));
            }
            finally
            {
                Close(formatter);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return new Names(culture, null, null);
        }
    }

    private static string[]? Symbols(nint formatter, int type)
    {
        var names = new string[7];
        var buffer = new char[BufferLength];
        for (var day = 0; day < names.Length; day++)
        {
            var status = 0; // ICU does nothing when it is passed an error
            var length = GetSymbols(formatter, type, day + 1, buffer, buffer.Length, ref status); // its days start at 1
            if (status > 0 || length <= 0 || length > buffer.Length)
                return null;
            names[day] = new string(buffer, 0, length);
        }
        return names;
    }

    [DllImport(Icu, EntryPoint = "udat_open", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint Open(int timeStyle, int dateStyle, byte[] locale, nint timeZone, int timeZoneLength, nint pattern, int patternLength,
        ref int status);

    [DllImport(Icu, EntryPoint = "udat_close", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void Close(nint formatter);

    [DllImport(Icu, EntryPoint = "udat_getSymbols", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetSymbols(nint formatter, int type, int index, [Out] char[] result, int resultLength, ref int status);
}
