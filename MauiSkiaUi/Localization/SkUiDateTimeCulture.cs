using System.Globalization;
using System.Text;
#if IOS || MACCATALYST
using Foundation;
#endif

namespace MauiSkiaUi;

/// <summary>
/// Date and time patterns the platform's settings give and .NET's culture leaves out (<see cref="SkUiDateTimeCulture"/>); a
/// <c>null</c> member keeps the culture's own. Patterns are .NET custom formats.
/// </summary>
internal readonly record struct SkUiPlatformDateTimePatterns(
    string? ShortDate = null,
    string? LongDate = null,
    string? ShortTime = null,
    string? LongTime = null,
    DayOfWeek? FirstDayOfWeek = null);

/// <summary>
/// The culture the date and time pickers, their wheels and the calendar write and order dates with: <see cref="CultureInfo.CurrentCulture"/>
/// with the platform's date and time patterns where .NET ignores the user's settings, as the native pickers follow them.
/// </summary>
/// <remarks>
/// <para>
/// On iOS and Mac Catalyst .NET builds the culture from the locale's language and region only: a region override (System
/// Settings' region when it differs from the language's, <c>en_US@rg=plzzzz</c>), the 24-hour setting and the first day of
/// the week are left out. Apple's formatters (<c>NSDateFormatter</c>, <c>NSCalendar</c>) apply them, so the date patterns come
/// from there as MAUI's native picker takes them (the short date from the <c>yMd</c> template, the long one in the full style), the
/// time patterns from the short and medium time styles (the 24-hour setting), and the first day of the week from the calendar. On Android the 24-hour setting
/// (<c>DateFormat.is24HourFormat</c>) decides the time patterns. Windows needs nothing: .NET applies the user's overrides.
/// </para>
/// <para>
/// Only while <see cref="CultureInfo.CurrentCulture"/> is the culture .NET made from the platform's locale: an app that sets its
/// own culture keeps that culture's patterns. Custom formats (<c>"dd MMM yyyy"</c>) are unchanged; standard ones (<c>"d"</c>,
/// <c>"t"</c>, <c>"g"</c>, …) and the default wheels follow the patterns. Read when a text or a popup is built: a settings change
/// shows in the next one.
/// </para>
/// </remarks>
internal static class SkUiDateTimeCulture
{
    private sealed record Entry(CultureInfo Source, int Version, CultureInfo Culture, SkUiPlatformDateTimePatterns? Patterns)
    {
        /// <summary><see cref="Culture"/> in the Gregorian calendar, made on first use.</summary>
        public CultureInfo? Gregorian;
    }

    private static Entry? _entry;
    private static int _version;

    /// <summary>
    /// The platform's patterns for a culture, or <c>null</c> to keep it (no platform settings, or the app set another culture).
    /// Replaced by tests; call <see cref="Invalidate"/> after replacing it.
    /// </summary>
    internal static Func<CultureInfo, SkUiPlatformDateTimePatterns?> PlatformPatterns { get; set; } = ReadPlatformPatterns;

    /// <summary>The culture for date and time text now (the same instance while nothing changes, so caches keyed by it hold).</summary>
    public static CultureInfo Current => CurrentEntry().Culture;

    /// <summary>
    /// <see cref="Current"/> in the Gregorian calendar the calendar's pages and the date range picker use
    /// (<see cref="SkUiCalendarGrid.Gregorian"/>), with the platform's patterns kept: setting a culture's calendar resets its date
    /// patterns to the culture's own.
    /// </summary>
    public static CultureInfo Gregorian
    {
        get
        {
            var entry = CurrentEntry();
            if (Volatile.Read(ref entry.Gregorian) is { } cached)
                return cached;
            // Already Gregorian (the common case): the culture itself, not another copy of it.
            var gregorian = entry.Source.DateTimeFormat.Calendar is GregorianCalendar ? entry.Culture : SkUiCalendarGrid.Gregorian(entry.Source);
            if (!ReferenceEquals(gregorian, entry.Culture) && entry.Patterns is { } patterns)
                gregorian = Apply(gregorian, patterns);
            Volatile.Write(ref entry.Gregorian, gregorian);
            return gregorian;
        }
    }

    private static Entry CurrentEntry()
    {
        var source = CultureInfo.CurrentCulture;
        var version = Version();
        if (Volatile.Read(ref _entry) is { } entry && ReferenceEquals(entry.Source, source) && entry.Version == version)
            return entry;
        var patterns = PlatformPatterns(source);
        var created = new Entry(source, version, patterns is { } set ? Apply(source, set) : source, patterns);
        Volatile.Write(ref _entry, created);
        return created;
    }

    /// <summary>Forgets the culture built last: the next <see cref="Current"/> reads the platform's settings again.</summary>
    internal static void Invalidate() => Interlocked.Increment(ref _version);

    /// <summary>A read-only copy of <paramref name="culture"/> with the patterns that are set.</summary>
    internal static CultureInfo Apply(CultureInfo culture, SkUiPlatformDateTimePatterns patterns)
    {
        if (patterns == default)
            return culture;
        var copy = (CultureInfo)culture.Clone();
        var info = copy.DateTimeFormat;
        if (patterns.ShortDate is { Length: > 1 } shortDate)
            info.ShortDatePattern = shortDate;
        if (patterns.LongDate is { Length: > 1 } longDate)
            info.LongDatePattern = longDate;
        if (patterns.ShortTime is { Length: > 1 } shortTime)
            info.ShortTimePattern = shortTime;
        if (patterns.LongTime is { Length: > 1 } longTime)
            info.LongTimePattern = longTime;
        if (patterns.LongDate is not null || patterns.LongTime is not null)
            info.FullDateTimePattern = info.LongDatePattern + " " + info.LongTimePattern;
        if (patterns.FirstDayOfWeek is { } firstDay)
            info.FirstDayOfWeek = firstDay;
        return CultureInfo.ReadOnly(copy);
    }

    /// <summary>
    /// A Unicode (CLDR, UTS #35) date pattern, as Apple's and Android's formatters give them, as a .NET custom format: <c>y</c> is the
    /// whole year (<c>yyyy</c>), <c>a</c> the day period (<c>tt</c>), <c>E</c> the weekday (<c>ddd</c> / <c>dddd</c>); separators are
    /// literal, not the culture's (<c>/</c> and <c>:</c> are escaped); fields .NET has no counterpart for are dropped. <c>null</c> when
    /// the pattern counts hours from 0 to 11 (<c>K</c>, Japanese 12-hour time: 午前0:30) or from 1 to 24 (<c>k</c>), which .NET cannot
    /// write: the culture's own pattern is kept then.
    /// </summary>
    internal static string? FromUnicodePattern(string pattern)
    {
        var result = new StringBuilder(pattern.Length + 4);
        for (var i = 0; i < pattern.Length;)
        {
            var c = pattern[i];
            if (c == '\'')
            {
                // A quoted literal ('' inside or alone is one quote).
                if (i + 1 < pattern.Length && pattern[i + 1] == '\'')
                {
                    result.Append("\\'");
                    i += 2;
                    continue;
                }
                var literal = new StringBuilder();
                i++;
                while (i < pattern.Length)
                {
                    if (pattern[i] == '\'')
                    {
                        if (i + 1 < pattern.Length && pattern[i + 1] == '\'')
                        {
                            literal.Append('\'');
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }
                    literal.Append(pattern[i++]);
                }
                AppendLiteral(result, literal.ToString());
                continue;
            }
            if (c is 'K' or 'k')
                return null;
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
            {
                var start = i;
                while (i < pattern.Length && pattern[i] == c)
                    i++;
                result.Append(Field(c, i - start));
                continue;
            }
            AppendLiteral(result, c.ToString());
            i++;
        }
        return result.ToString().Trim();
    }

    private static string Field(char letter, int count) => letter switch
    {
        'y' or 'Y' or 'u' => count == 2 ? "yy" : "yyyy",
        'M' or 'L' => count switch { 1 => "M", 2 => "MM", 4 => "MMMM", _ => "MMM" },
        'd' => count == 1 ? "d" : "dd",
        'E' or 'c' or 'e' => count == 4 ? "dddd" : "ddd",
        'H' => count == 1 ? "H" : "HH",
        'h' => count == 1 ? "h" : "hh",
        'm' => count == 1 ? "m" : "mm",
        's' => count == 1 ? "s" : "ss",
        'S' => new string('f', Math.Min(count, 7)),
        'a' or 'b' or 'B' => "tt",
        'G' => "gg",
        'z' or 'Z' or 'O' or 'v' or 'V' or 'x' or 'X' => "zzz",
        _ => ""
    };

    /// <summary>Text drawn as it is: characters .NET reads as format specifiers or separators are escaped.</summary>
    private static void AppendLiteral(StringBuilder result, string text)
    {
        foreach (var c in text)
        {
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '/' or ':' or '%' or '\\' or '"' or '\'')
                result.Append('\\');
            result.Append(c);
        }
    }

    /// <summary>Changes when the platform's settings may have changed (part of the cache's key).</summary>
    private static int Version()
    {
        var version = Volatile.Read(ref _version);
#if IOS || MACCATALYST
        EnsureLocaleObserver();
#elif ANDROID
        // The 24-hour setting has no change event for libraries: it is part of the key, looked up at most once a second (the
        // calendar reads the culture while it paints).
        version = version * 2 + (Is24HourFormatThrottled() ? 1 : 0);
#endif
        return version;
    }

#if IOS || MACCATALYST
    private static NSObject? _localeObserver;

    private static void EnsureLocaleObserver()
    {
        if (_localeObserver is not null)
            return;
        var observer = NSNotificationCenter.DefaultCenter.AddObserver(NSLocale.CurrentLocaleDidChangeNotification, _ => Invalidate());
        if (Interlocked.CompareExchange(ref _localeObserver, observer, null) is not null)
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
    }

    private static SkUiPlatformDateTimePatterns? ReadPlatformPatterns(CultureInfo culture)
    {
        try
        {
            var locale = NSLocale.AutoUpdatingCurrentLocale;
            if (!IsPlatformCulture(culture, locale.LocaleIdentifier))
                return null;
            // The dates as MAUI's own iOS and Mac Catalyst picker writes them: "d" from the "yMd" template (the region's order and
            // separators with a four-digit year; a short date format the user set in System Settings is not used, as the native
            // picker does not use it), "D" in the full style. Only in the Gregorian calendar: under another (Buddhist, Japanese)
            // Apple's patterns count years and eras that .NET's Gregorian culture would write as Gregorian ones.
            var gregorian = UsesPlatformDates(locale.CalendarIdentifier);
            return new SkUiPlatformDateTimePatterns(
                gregorian && NSDateFormatter.GetDateFormatFromTemplate("yMd", 0, locale) is { Length: > 0 } shortDate ? FromUnicodePattern(shortDate) : null,
                gregorian ? AppleDatePattern(locale, NSDateFormatterStyle.Full, NSDateFormatterStyle.None) : null,
                AppleDatePattern(locale, NSDateFormatterStyle.None, NSDateFormatterStyle.Short),
                AppleDatePattern(locale, NSDateFormatterStyle.None, NSDateFormatterStyle.Medium),
                (DayOfWeek)(((int)NSCalendar.CurrentCalendar.FirstWeekDay + 6) % 7)); // NSCalendar: 1 is Sunday
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceWarning($"SkiaUi: Could not read the platform's date and time formats: {exception.Message}");
            return null;
        }
    }

    private static string? AppleDatePattern(NSLocale locale, NSDateFormatterStyle date, NSDateFormatterStyle time)
    {
        using var formatter = new NSDateFormatter();
        formatter.Locale = locale;
        formatter.DateStyle = date;
        formatter.TimeStyle = time;
        return formatter.DateFormat is { Length: > 0 } pattern ? FromUnicodePattern(pattern) : null;
    }
#elif ANDROID
    private const long Is24HourRecheckMilliseconds = 1000;
    private static long _is24HourReadAt = -Is24HourRecheckMilliseconds; // read on first use (TickCount64 starts at 0 or later)
    private static bool _is24Hour;

    private static bool Is24HourFormatThrottled()
    {
        var now = Environment.TickCount64;
        if (now - Volatile.Read(ref _is24HourReadAt) >= Is24HourRecheckMilliseconds)
        {
            _is24Hour = Is24HourFormat();
            Volatile.Write(ref _is24HourReadAt, now);
        }
        return _is24Hour;
    }

    private static bool Is24HourFormat() =>
        Android.App.Application.Context is { } context && Android.Text.Format.DateFormat.Is24HourFormat(context);

    private static SkUiPlatformDateTimePatterns? ReadPlatformPatterns(CultureInfo culture)
    {
        try
        {
            var locale = Java.Util.Locale.Default;
            if (!IsPlatformCulture(culture, locale.ToLanguageTag()))
                return null;
            var is24 = Is24HourFormat();
            return new SkUiPlatformDateTimePatterns(
                ShortTime: AndroidTimePattern(locale, is24 ? "Hm" : "hm"),
                LongTime: AndroidTimePattern(locale, is24 ? "Hms" : "hms"));
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceWarning($"SkiaUi: Could not read the platform's time formats: {exception.Message}");
            return null;
        }
    }

    private static string? AndroidTimePattern(Java.Util.Locale locale, string skeleton) =>
        Android.Text.Format.DateFormat.GetBestDateTimePattern(locale, skeleton) is { Length: > 0 } pattern ? FromUnicodePattern(pattern) : null;
#else
    private static SkUiPlatformDateTimePatterns? ReadPlatformPatterns(CultureInfo culture) => null;
#endif

    /// <summary>Whether the platform's date patterns apply: its calendar is the Gregorian one (or unknown).</summary>
    internal static bool UsesPlatformDates(string? calendarIdentifier) => calendarIdentifier is null or "" or "gregorian";

    /// <summary>
    /// Whether <paramref name="culture"/> is the one .NET made from the platform's locale identifier (<c>en_US@rg=plzzzz</c>,
    /// <c>en-US</c>): its language, script and region, without the locale's keywords.
    /// </summary>
    internal static bool IsPlatformCulture(CultureInfo culture, string? localeIdentifier)
    {
        if (string.IsNullOrEmpty(localeIdentifier))
            return false;
        var keywords = localeIdentifier.IndexOf('@');
        var name = (keywords >= 0 ? localeIdentifier[..keywords] : localeIdentifier).Replace('_', '-');
        var extension = name.IndexOf("-u-", StringComparison.OrdinalIgnoreCase); // a BCP 47 tag's Unicode extension
        if (extension >= 0)
            name = name[..extension];
        return string.Equals(culture.Name, name, StringComparison.OrdinalIgnoreCase);
    }
}
