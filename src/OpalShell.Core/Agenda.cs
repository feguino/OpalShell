using System.Globalization;

namespace OpalShell.Core;

/// <summary>A line of the agenda: the name of a day, or an appointment.</summary>
/// <param name="Detail">When, and where. Empty for a day.</param>
/// <param name="Running">It has begun.</param>
public sealed record AgendaRow(bool Heading, string Text, string Detail = "", bool Running = false);

/// <summary>A link to a calendar on the internet. Whoever has it can read that calendar.</summary>
/// <param name="Name">What the calendar calls itself.</param>
/// <param name="Secret">The address, in a form that only this Windows user can read: see Secrets in OpalShell.Platform.</param>
public sealed record AgendaLink(string Name, string Secret);

/// <summary>The next appointments, day by day.</summary>
public static class Agenda
{
    public const int MostFiles = 10;

    /// <summary>What can be used of a settings file: full paths, each once.</summary>
    public static IReadOnlyList<string> Files(IEnumerable<string?>? saved) =>
        (saved ?? []).OfType<string>().Where(f => f.Length < 1000 && !f.Contains('\0') && Path.IsPathFullyQualified(f)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MostFiles).ToList();

    /// <summary>What can be used of a settings file.</summary>
    public static IReadOnlyList<AgendaLink> Links(IEnumerable<AgendaLink?>? saved) =>
        (saved ?? []).OfType<AgendaLink>().Where(l => l.Secret is { Length: > 0 and < 10_000 }).Select(l => l with { Name = Foreign.Name(l.Name, 60) is { Length: > 0 } name ? name : "?" }).DistinctBy(l => l.Secret).Take(MostFiles).ToList();

    /// <summary>The address of a calendar as the user types it. Only a secure one, as others on the way could read the rest, and the link itself.</summary>
    /// <returns>Null if it can't be used.</returns>
    public static Uri? Address(string? typed)
    {
        string text = (typed ?? "").Trim();
        foreach (string start in new[] { "webcals://", "webcal://" }) if (text.StartsWith(start, StringComparison.OrdinalIgnoreCase)) text = text[start.Length..] is var rest && rest.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? rest : "https://" + rest;
        return text.Length <= 2000 && !text.Any(c => char.IsWhiteSpace(c) || Foreign.Misleads(c)) && Uri.TryCreate(text, UriKind.Absolute, out Uri? address) && address.Scheme == Uri.UriSchemeHttps && address.UserInfo == "" && address.Host != "" ? address : null;
    }

    /// <summary>How far ahead it looks.</summary>
    public static DateTime Until(DateTime now) => now.Date.AddDays(366);

    /// <summary>As many lines as there is room for. A day is only named if at least one of its appointments fits too.</summary>
    /// <param name="room">In the same unit as the heights of the two kinds of lines.</param>
    public static IReadOnlyList<AgendaRow> Rows(IEnumerable<Appointment> all, DateTime now, CultureInfo culture, int room, int heading, int row)
    {
        var rows = new List<AgendaRow>();
        DateTime day = default, minute = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
        // One that began on another day belongs to today.
        foreach (Appointment one in all.Where(a => a.End > now || a.End == a.Start && a.Start >= minute).OrderBy(a => DayOf(a)).ThenBy(a => !a.AllDay).ThenBy(a => a.Start).ThenBy(a => a.End))
        {
            bool first = rows.Count == 0 || DayOf(one) != day;
            if ((room -= row + (first ? heading : 0)) < 0) break;
            day = DayOf(one);
            if (first) rows.Add(new(true, day == now.Date ? Words.Of("widget.agenda.today") : day == now.Date.AddDays(1) ? Words.Of("widget.agenda.tomorrow") : DateFace.Of(day, culture).Full));
            string when = When(one);
            rows.Add(new(false, one.Title == "" ? Words.Of("widget.agenda.untitled") : one.Title, one.Place == "" ? when : $"{when} \u00B7 {one.Place}", !one.AllDay && one.Start <= now));
        }
        return rows;

        DateTime DayOf(Appointment a) => a.Start < now.Date ? now.Date : a.Start.Date;

        string When(Appointment a)
        {
            if (a.AllDay) return a.End <= DayOf(a).AddDays(1) ? Words.Of("widget.agenda.allDay") : Words.Of("widget.agenda.untilDate", BarClock.DateWithin(a.End.AddDays(-1), culture));
            if (a.Start < now && a.End > now) return a.End.Date == now.Date ? Words.Of("widget.agenda.until", Time(a.End)) : Words.Of("widget.agenda.untilDate", $"{BarClock.DateWithin(a.End, culture)} {Time(a.End)}");
            if (a.End == a.Start) return Time(a.Start);
            return $"{Time(a.Start)} \u2013 {(a.End - a.Start < TimeSpan.FromDays(1) ? "" : BarClock.DateWithin(a.End, culture) + " ")}{Time(a.End)}";
        }

        string Time(DateTime at) => BarClock.Time(at, culture);
    }
}
