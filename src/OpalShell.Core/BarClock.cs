using System.Globalization;

namespace OpalShell.Core;

/// <summary>Dates and times as the user's region writes them.</summary>
public static class BarClock
{
    public static string Time(DateTime now, CultureInfo culture) => now.ToString("t", culture);

    /// <summary>Short, with the day of the week: "Sat, Dec 26" or "Sam. 26 déc.".</summary>
    public static string Date(DateTime now, CultureInfo culture)
    {
        string day = culture.DateTimeFormat.MonthDayPattern;
        bool monthFirst = day.StartsWith("MMMM", StringComparison.Ordinal);
        return Capital(now.ToString((monthFirst ? "ddd, " : "ddd ") + day.Replace("MMMM", "MMM"), culture), culture);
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
    /// <param name="months">0 for this month, 1 for the next one.</param>
    public static CalendarMonth Create(DateTime today, int months, CultureInfo culture)
    {
        DateTimeFormatInfo format = culture.DateTimeFormat;
        Calendar calendar = format.Calendar;
        today = today.Date;
        DateTime first = calendar.AddMonths(today.AddDays(1 - calendar.GetDayOfMonth(today)), months);
        int before = ((int)first.DayOfWeek - (int)format.FirstDayOfWeek + 7) % 7;
        int month = calendar.GetMonth(first);
        var days = Enumerable.Range(0, 42).Select(i => first.AddDays(i - before))
            .Select(d => new CalendarDay(d, calendar.GetDayOfMonth(d).ToString(culture), calendar.GetMonth(d) == month, d == today)).ToList();
        var names = Enumerable.Range(0, 7).Select(i => format.ShortestDayNames[((int)format.FirstDayOfWeek + i) % 7]).ToList();
        return new(BarClock.Capital(first.ToString("Y", culture), culture), names, days);
    }

    /// <summary>The furthest that can be looked at, so that no calendar runs out of years.</summary>
    public const int Furthest = 12 * 50;
}
