using System.Globalization;
using System.Text;

namespace OpalShell.Core;

/// <summary>Dates and times as the user's region writes them.</summary>
public static class BarClock
{
    public static string Time(DateTime now, CultureInfo culture) => now.ToString("t", culture);

    /// <summary>Short, with the day of the week: "Sat, Dec 26" or "Sam. 26 déc.".</summary>
    public static string Date(DateTime now, CultureInfo culture) => Capital(DateWithin(now, culture), culture);

    /// <summary>The same, for the middle of a sentence.</summary>
    public static string DateWithin(DateTime now, CultureInfo culture)
    {
        string day = culture.DateTimeFormat.MonthDayPattern;
        bool monthFirst = day.StartsWith("MMMM", StringComparison.Ordinal);
        return now.ToString((monthFirst ? "ddd, " : "ddd ") + day.Replace("MMMM", "MMM"), culture);
    }

    /// <summary>Ready-made formats to choose from.</summary>
    public static readonly IReadOnlyList<string> Formats =
        ["ddd D MMM   HH:mm", "ddd, MMM D   h:mm A", "dddd D MMMM   HH:mm", "dddd, MMMM D   h:mm A", "DD/MM/YYYY   HH:mm", "MM/DD/YYYY   h:mm A", "YYYY-MM-DD   HH:mm", "HH:mm", "h:mm A"];

    /// <summary>To start an own format with.</summary>
    public const string Example = "ddd D MMM, yy | hh:mm A";

    /// <summary>A format as it can be used: one line, and not longer than fits.</summary>
    public static string Clean(string? format) => Foreign.Name(format, 60);

    /// <summary>
    /// The date and time as the user wants them. In a format, ddd and dddd are the day of the week, D and DD the day, M to MMMM the
    /// month, yy and yyyy the year, H, HH, h and hh the hour, m and mm the minute, and A or a is AM or PM. Text in [brackets] and
    /// everything else stays as it is.
    /// </summary>
    /// <param name="format">Empty for the region's own.</param>
    public static string Text(DateTime now, string format, CultureInfo culture)
    {
        string text = Translate(now, format, culture) is { Length: > 0 } known ? now.ToString(known, culture) : "";
        if (string.IsNullOrWhiteSpace(text)) return $"{Date(now, culture)}   {Time(now, culture)}";
        return format[0] is 'd' or 'M' ? Capital(text, culture) : text;
    }

    /// <summary>The date and the time apart, as the time matters more. An own format stays whole, as nobody knows what comes first in it.</summary>
    /// <returns>No date if there is only one part.</returns>
    public static (string Date, string Time) Parts(DateTime now, string format, CultureInfo culture)
    {
        string text = Text(now, format, culture);
        int gap = format == "" || Formats.Contains(format) ? text.LastIndexOf("   ", StringComparison.Ordinal) : -1;
        return gap < 0 ? ("", text) : (text[..gap], text[(gap + 3)..]);
    }

    /// <summary>The same for .NET, which then also finds the right form of a month's name.</summary>
    static string Translate(DateTime now, string format, CultureInfo culture)
    {
        var all = new StringBuilder();
        for (int i = 0; i < format.Length;)
        {
            char c = format[i];
            if (c == '[' && format.IndexOf(']', i) is > 0 and var end)
            {
                Literal(format[(i + 1)..end]);
                i = end + 1;
                continue;
            }
            int run = 1;
            while (i + run < format.Length && format[i + run] == c) run++;
            var (used, token) = (c, run) switch
            {
                ('d', >= 4) => (4, "dddd"), ('d', 3) => (3, "ddd"), ('d' or 'D', >= 2) => (2, "dd"), ('d' or 'D', _) => (1, "d"),
                ('M', _) => (Math.Min(run, 4), new string('M', Math.Min(run, 4))),
                ('y' or 'Y', >= 4) => (4, "yyyy"), ('y' or 'Y', >= 2) => (2, "yy"),
                ('H' or 'h' or 'm', _) => (Math.Min(run, 2), new string(c, Math.Min(run, 2))),
                _ => (1, ""),
            };
            if (token != "") all.Append(token);
            else if (c is 'A' or 'a') Literal(HalfOfDay(c == 'a'));
            else Literal(c.ToString());
            i += used;
        }
        return all.Length == 1 ? "%" + all : all.ToString(); // a single letter would be one of .NET's own formats

        void Literal(string text) { foreach (char c in text) all.Append('\\').Append(c); }

        string HalfOfDay(bool small)
        {
            string name = now.Hour < 12 ? culture.DateTimeFormat.AMDesignator : culture.DateTimeFormat.PMDesignator;
            if (name == "") name = now.Hour < 12 ? "AM" : "PM";
            return small ? name.ToLower(culture) : name;
        }
    }

    public static string LongDate(DateTime now, CultureInfo culture) => Capital(now.ToString("D", culture), culture);

    internal static string Capital(string text, CultureInfo culture) => text == "" ? text : char.ToUpper(text[0], culture) + text[1..];

    /// <summary>Until the shown minute is over, and a little longer so it never wakes up too early.</summary>
    public static int UntilNextMinute(DateTime now) => 60_000 - now.Second * 1000 - now.Millisecond + 20;
}

public readonly record struct CalendarDay(DateTime Date, string Text, bool InMonth, bool Today);

/// <summary>One month in six weeks, in the user's own calendar.</summary>
public sealed record CalendarMonth(string Title, IReadOnlyList<string> Weekdays, IReadOnlyList<CalendarDay> Days)
{
    /// <summary>The title with a shorter name of the month, for where it doesn't fit.</summary>
    public string Short { get; private init; } = Title;

    /// <summary>How many weeks have a day of the month itself: 4 to 6.</summary>
    public int Weeks => Enumerable.Range(0, Days.Count).Last(i => Days[i].InMonth) / 7 + 1;

    /// <summary>The days a week can start with. Null for the region's own, which stands for any other text too.</summary>
    public static readonly IReadOnlyList<DayOfWeek?> FirstDays = [null, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Saturday];

    internal static DayOfWeek? FirstDay(string text) => FirstDays.FirstOrDefault(d => d.ToString()!.Equals(text, StringComparison.OrdinalIgnoreCase));

    /// <param name="months">0 for this month, 1 for the next one.</param>
    /// <param name="firstDay">Of a week. Null for the region's own.</param>
    public static CalendarMonth Create(DateTime today, int months, CultureInfo culture, DayOfWeek? firstDay = null)
    {
        int start = (int)(firstDay ?? culture.DateTimeFormat.FirstDayOfWeek);
        DateTimeFormatInfo format = culture.DateTimeFormat;
        Calendar calendar = format.Calendar;
        today = today.Date;
        DateTime first = calendar.AddMonths(today.AddDays(1 - calendar.GetDayOfMonth(today)), months);
        int before = ((int)first.DayOfWeek - start + 7) % 7;
        int month = calendar.GetMonth(first);
        var days = Enumerable.Range(0, 42).Select(i => first.AddDays(i - before))
            .Select(d => new CalendarDay(d, calendar.GetDayOfMonth(d).ToString(culture), calendar.GetMonth(d) == month, d == today)).ToList();
        var names = Enumerable.Range(0, 7).Select(i => format.ShortestDayNames[(start + i) % 7]).ToList();
        return new(BarClock.Capital(first.ToString("Y", culture), culture), names, days)
        {
            Short = BarClock.Capital(first.ToString(format.YearMonthPattern.Replace("MMMM", "MMM"), culture), culture),
        };
    }

    /// <summary>The furthest that can be looked at, so that no calendar runs out of years.</summary>
    public const int Furthest = 12 * 50;
}
