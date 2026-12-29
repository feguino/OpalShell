using System.Globalization;
using System.Text;

namespace OpalShell.Core;

/// <summary>An appointment, in the time of this PC.</summary>
/// <param name="End">Not part of it any more: an appointment for the whole of one day ends at the start of the next one.</param>
public sealed record Appointment(string Title, string Place, DateTime Start, DateTime End, bool AllDay);

/// <param name="Incomplete">Something in the file couldn't be understood, so appointments may be missing.</param>
/// <param name="Name">What the calendar calls itself, or empty.</param>
public sealed record CalendarRead(IReadOnlyList<Appointment> Items, bool Incomplete, string Name = "");

/// <summary>
/// Reads the appointments of a calendar file (.ics, RFC 5545), with those that repeat. The file may come from anybody: it is only
/// text, and one that is made to keep OpalShell busy is given up. What can't be understood is reported, never guessed.
/// </summary>
public static class CalendarFile
{
    public const long MostBytes = 20 << 20;
    const int MostLine = 1 << 16, MostEvents = 100_000, MostFound = 20_000, LongestText = 200, FirstYear = 1600, LastYear = 9000;

    /// <summary>Everything else is skipped, such as descriptions and the people invited: that is most of a large file.</summary>
    static readonly HashSet<string> used = ["BEGIN", "END", "TZID", "UID", "SEQUENCE", "SUMMARY", "LOCATION", "STATUS", "DTSTART", "DTEND", "DURATION", "RRULE", "EXRULE", "RDATE", "EXDATE", "RECURRENCE-ID", "TZOFFSETFROM", "TZOFFSETTO", "X-WR-CALNAME", "NAME"];
    static readonly Dictionary<string, string> nothing = [];

    /// <summary>One line: its name and parameters in capitals, and its value as it is written.</summary>
    sealed record Line(string Name, IReadOnlyDictionary<string, string> With, string Value);

    /// <summary>A time as it is written in the file.</summary>
    /// <param name="Zone">Null for the time of whoever reads it.</param>
    readonly record struct Moment(DateTime Wall, Zone? Zone, bool Date);

    sealed class Event
    {
        public string Id = "";
        public int Sequence;
        public Moment Start;
        public TimeSpan Length;
        public bool ByClock; // it ends at the same time on the clock each time, also when the clocks change meanwhile
        public Repeat? Rule;
        public Moment? Instead; // it takes the place of the one that would be then
        public readonly List<Moment> Also = [], Except = [];
        public string Title = "", Place = "";
        public bool Cancelled, Odd; // Odd: some of its repeats aren't understood
    }

    /// <exception cref="FormatException">It isn't a calendar.</exception>
    /// <exception cref="IOException">It is too large, or can't be read.</exception>
    public static CalendarRead Load(string file, DateTime from, DateTime to, TimeZoneInfo here)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        if (stream.Length > MostBytes) throw new IOException("The file is too large.");
        using var text = new StreamReader(stream);
        return Read(text, from, to, here);
    }

    /// <param name="from">In the time of this PC, as is everything that comes back. Appointments that have started but not ended count.</param>
    /// <exception cref="FormatException">It isn't a calendar.</exception>
    public static CalendarRead Read(TextReader text, DateTime from, DateTime to, TimeZoneInfo here)
    {
        var events = new List<List<Line>>();
        var zones = new Dictionary<string, List<(bool Summer, List<Line> Lines)>>();
        var open = new Stack<string>();
        List<Line>? into = null;
        List<(bool, List<Line>)>? rules = null;
        string zone = "", name = "";
        bool calendar = false, bad = false;
        foreach (string whole in Unfold(text, () => bad = true))
        {
            if (whole == "") continue;
            if (Split(whole) is not { } line) { if (!calendar) throw new FormatException(); bad |= into != null; continue; }
            if (line.Name == "BEGIN")
            {
                string part = line.Value.Trim().ToUpperInvariant();
                if (!calendar && part != "VCALENDAR") throw new FormatException();
                calendar = true;
                if (open.Count > 20) throw new FormatException();
                string? parent = open.Count > 0 ? open.Peek() : null;
                open.Push(part);
                if (part == "VEVENT" && parent == "VCALENDAR")
                {
                    if (events.Count == MostEvents) { bad = true; break; }
                    events.Add(into = []);
                }
                else if (part == "VTIMEZONE") (rules, zone) = ([], "");
                else if (part is "STANDARD" or "DAYLIGHT" && rules != null) rules.Add((part == "DAYLIGHT", into = []));
                continue;
            }
            if (!calendar) throw new FormatException();
            if (!used.Contains(line.Name)) continue;
            if (line.Name == "END")
            {
                string part = line.Value.Trim().ToUpperInvariant();
                if (open.Count == 0 || open.Pop() != part) { bad = true; continue; }
                if (part is "VEVENT" or "STANDARD" or "DAYLIGHT") into = null;
                if (part == "VTIMEZONE")
                {
                    if (zone != "" && rules != null) zones.TryAdd(zone, rules);
                    rules = null;
                }
                continue;
            }
            if (open.Count == 0) continue;
            string inside = open.Peek();
            if (inside == "VCALENDAR") { if (name == "" && line.Name is "NAME" or "X-WR-CALNAME") name = Plain(line.Value); }
            else if (inside == "VTIMEZONE" && line.Name == "TZID") zone = line.Value.Trim();
            else if (into != null && inside is "VEVENT" or "STANDARD" or "DAYLIGHT") into?.Add(line); // and not those of an alarm in it
        }
        if (!calendar) throw new FormatException();
        if (open.Count > 0) bad = true; // the end is missing

        var its = new Zones(zones, here);
        var known = new List<Event>();
        foreach (List<Line> lines in events)
            if (Understand(lines, its, from, here) is { } one) known.Add(one);
            else bad = true;

        var found = new HashSet<Appointment>();
        var work = new Work(5_000_000);
        foreach (var same in known.Select((e, i) => (Event: e, Key: e.Id == "" ? $"\n{i}" : e.Id)).GroupBy(e => e.Key, e => e.Event))
        {
            var instead = same.Where(e => e.Instead != null).GroupBy(e => At(e.Instead!.Value, here)).Select(Latest).ToList();
            if (same.Any(e => e.Instead == null))
            {
                Event main = Latest(same.Where(e => e.Instead == null));
                if (!main.Cancelled)
                {
                    foreach (Event e in instead) main.Except.Add(e.Instead!.Value);
                    if (!Add(main)) bad = true;
                }
            }
            foreach (Event e in instead) if (!e.Cancelled && !Add(e)) bad = true;
        }
        return new(found.OrderBy(a => a.Start).ThenBy(a => !a.AllDay).ThenBy(a => a.End).ThenBy(a => a.Title, StringComparer.CurrentCulture).ToList(), bad, name);

        static Event Latest(IEnumerable<Event> all) => all.Aggregate((a, b) => b.Sequence >= a.Sequence ? b : a);

        // False if some may be missing.
        bool Add(Event e)
        {
            bool whole = !e.Odd;
            HashSet<DateTime> except = [.. e.Except.Where(x => x.Date == e.Start.Date).Select(x => At(x, here))], days = [.. e.Except.Where(x => x.Date && !e.Start.Date).Select(x => x.Wall.Date)];
            if (e.Start.Date) days.UnionWith(e.Except.Where(x => !x.Date).Select(x => x.Wall.Date));
            DateTime first = Earlier(from, e.Length + TimeSpan.FromDays(2)), last = to.AddDays(2); // zones are at most a day apart
            IEnumerable<DateTime> starts = e.Rule == null ? [e.Start.Wall] : e.Rule.From(e.Start.Wall, first, last, w => At(e.Start with { Wall = w }, TimeZoneInfo.Utc), work);
            foreach (Moment start in starts.Select(w => e.Start with { Wall = w }).Concat(e.Also))
            {
                if (start.Wall < first || start.Wall > last) continue;
                if (except.Contains(At(start, here)) || days.Contains(start.Wall.Date)) continue;
                DateTime begin = At(start, here), end = start.Date || start.Zone == null ? begin + e.Length : e.ByClock ? At(start with { Wall = start.Wall + e.Length }, here) : Local(start.Zone.ToUtc(start.Wall) + e.Length, here);
                if (end < begin) end = begin; // into the hour that is skipped in spring
                if (begin >= to || (end > begin ? end <= from : begin < from)) continue;
                if (found.Count >= MostFound) return false;
                found.Add(new(e.Title, e.Place, begin, end, start.Date));
            }
            return whole && !work.Done;
        }
    }

    static DateTime Earlier(DateTime at, TimeSpan by) => at.Ticks > by.Ticks ? at - by : DateTime.MinValue;
    static DateTime At(Moment m, TimeZoneInfo here) => m.Date || m.Zone == null ? m.Wall : Local(m.Zone.ToUtc(m.Wall), here);
    static DateTime Local(DateTime utc, TimeZoneInfo here) => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), here), DateTimeKind.Unspecified);

    // ---------- an appointment ----------

    /// <returns>Null if it can't be shown at all.</returns>
    static Event? Understand(List<Line> lines, Zones zones, DateTime from, TimeZoneInfo here)
    {
        var e = new Event();
        Moment? start = null, end = null;
        TimeSpan? length = null;
        Line? rule = null;
        foreach (Line line in lines)
            switch (line.Name)
            {
                case "UID": e.Id = line.Value.Trim(); break;
                case "SEQUENCE": _ = int.TryParse(line.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out e.Sequence); break;
                case "SUMMARY": e.Title = Plain(line.Value); break;
                case "LOCATION": e.Place = Plain(line.Value); break;
                case "STATUS": e.Cancelled = line.Value.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
                case "DTSTART": if ((start = Time(line, line.Value, zones)) == null) return null; break;
                case "DTEND": if ((end = Time(line, line.Value, zones)) == null) return null; break;
                case "DURATION": if ((length = Duration(line.Value)) == null) return null; break;
                case "RRULE": if (rule != null) e.Odd = true; rule = line; break;
                case "EXRULE": e.Odd = true; break;
                case "RECURRENCE-ID":
                    if (Time(line, line.Value, zones) is not { } instead) return null;
                    e.Instead = instead;
                    e.Odd |= line.With.ContainsKey("RANGE"); // also changes all that follow
                    break;
                case "RDATE" or "EXDATE":
                    foreach (string one in line.Value.Split(','))
                        if (Time(line, one, zones) is { } at) (line.Name == "RDATE" ? e.Also : e.Except).Add(at);
                        else e.Odd = true;
                    break;
            }
        if (start is not { } its) return null;
        e.Start = its;
        if (end is { } same && !same.Date && its.Zone != null && same.Zone == its.Zone) (e.Length, e.ByClock) = (same.Wall - its.Wall, true);
        else if (end is { } until) e.Length = its.Date || its.Zone == null ? At(until, here) - its.Wall : (until.Zone?.ToUtc(until.Wall) ?? TimeZoneless(until, here)) - its.Zone.ToUtc(its.Wall);
        else e.Length = length ?? (its.Date ? TimeSpan.FromDays(1) : TimeSpan.Zero);
        if (e.Length < TimeSpan.Zero) e.Length = TimeSpan.Zero;
        if (its.Date) e.Length = TimeSpan.FromDays(Math.Max(1, Math.Ceiling(e.Length.TotalDays)));
        if (rule != null && e.Instead == null)
        {
            var (repeat, last) = Repeat.Parse(rule.Value, its.Date);
            if (last is { } day && day < Earlier(from, e.Length + TimeSpan.FromDays(2)) && e.Also.Count == 0) { e.Odd = false; e.Rule = repeat; }
            else if ((e.Rule = repeat) == null) e.Odd = true;
        }
        return e;
    }

    static DateTime TimeZoneless(Moment m, TimeZoneInfo here) => new Zone(here).ToUtc(m.Wall);

    /// <summary>A text on one line, without what doesn't belong in one.</summary>
    static string Plain(string value)
    {
        var text = new StringBuilder();
        for (int i = 0; i < value.Length && text.Length < 2 * LongestText; i++)
            if (value[i] == '\\' && i + 1 < value.Length) text.Append(value[++i] is 'n' or 'N' ? ' ' : value[i]);
            else text.Append(value[i] == '\t' ? ' ' : value[i]);
        return Foreign.Name(string.Join(' ', text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)), LongestText);
    }

    static Moment? Time(Line line, string value, Zones zones)
    {
        value = value.Trim();
        bool utc = value.EndsWith('Z') || value.EndsWith('z');
        if (utc) value = value[..^1];
        if (value.Length == 8)
            return DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day) && IsUsual(day) ? new(day, null, true) : null;
        if (value.EndsWith("60", StringComparison.Ordinal)) value = value[..^2] + "59"; // a leap second
        if (!DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime at) || !IsUsual(at)) return null;
        if (utc) return new(at, Zone.Utc, false);
        if (!line.With.TryGetValue("TZID", out string? id)) return new(at, null, false);
        return zones.Find(id) is { } zone ? new(at, zone, false) : null;
    }

    static bool IsUsual(DateTime at) => at.Year is >= FirstYear and <= LastYear;

    /// <summary>Such as "PT1H30M", "P1D" or "P2W".</summary>
    static TimeSpan? Duration(string value)
    {
        value = value.Trim().ToUpperInvariant();
        bool less = value.StartsWith('-');
        value = value.TrimStart('+', '-');
        if (!value.StartsWith('P') || value.Length < 3) return null;
        double seconds = 0;
        int number = -1;
        bool time = false;
        foreach (char c in value.AsSpan(1))
        {
            if (char.IsAsciiDigit(c)) { number = Math.Max(number, 0) * 10 + c - '0'; if (number > 10_000_000) return null; continue; }
            if (c == 'T' && !time && number < 0) { time = true; continue; }
            int unit = (c, time) switch { ('W', false) => 604800, ('D', false) => 86400, ('H', true) => 3600, ('M', true) => 60, ('S', true) => 1, _ => 0 };
            if (unit == 0 || number < 0) return null;
            seconds += (double)number * unit;
            number = -1;
        }
        return number >= 0 || seconds > 1e10 ? null : TimeSpan.FromSeconds(less ? -seconds : seconds);
    }

    // ---------- lines ----------

    /// <summary>A line that starts with a space goes on where the one before it ended.</summary>
    static IEnumerable<string> Unfold(TextReader text, Action tooLong)
    {
        var whole = new StringBuilder();
        bool any = false;
        while (text.ReadLine() is { } line)
        {
            if (!any) line = line.TrimStart('\uFEFF');
            if (line.Length > 0 && line[0] is ' ' or '\t' && any)
            {
                if (whole.Length + line.Length <= MostLine) whole.Append(line, 1, line.Length - 1); // the rest of a long description
                continue;
            }
            if (any) yield return whole.ToString();
            whole.Clear();
            any = true;
            if (line.Length > MostLine) { tooLong(); continue; }
            whole.Append(line);
        }
        if (any) yield return whole.ToString();
    }

    static Line? Split(string line)
    {
        int at = 0;
        string name = Until(":;").Trim().ToUpperInvariant();
        if (name == "" || at == line.Length) return null;
        Dictionary<string, string>? with = null;
        while (at < line.Length && line[at] == ';')
        {
            at++;
            string key = Until("=:;").ToUpperInvariant();
            if (at == line.Length) return null;
            if (line[at] != '=') continue;
            at++;
            (with ??= []).TryAdd(key, Until(":;").Replace("\"", ""));
        }
        return at == line.Length ? null : new(name, with ?? nothing, used.Contains(name) ? line[(at + 1)..] : "");

        // Up to one of these, unless it is in quotes.
        string Until(string ends)
        {
            int from = at;
            bool quoted = false;
            for (; at < line.Length; at++)
                if (line[at] == '"') quoted = !quoted;
                else if (!quoted && ends.Contains(line[at])) break;
            return line[from..at];
        }
    }

    // ---------- time zones ----------

    sealed class Zones(Dictionary<string, List<(bool Summer, List<Line> Lines)>> written, TimeZoneInfo here)
    {
        readonly Dictionary<string, Zone?> found = [];

        /// <summary>The one that Windows knows by this name, or else the one the file describes. Null if there is neither.</summary>
        public Zone? Find(string id)
        {
            id = id.Trim();
            if (found.TryGetValue(id, out Zone? known)) return known;
            Zone? zone = System(id);
            if (zone == null && written.TryGetValue(id, out var rules)) zone = Zone.Of(rules, this);
            return found[id] = zone;
        }

        Zone? System(string id)
        {
            if (id.Length is 0 or > 200) return null;
            if (id.ToUpperInvariant() is "UTC" or "GMT" or "Z" or "ETC/UTC") return Zone.Utc;
            string[] parts = id.Split('/', StringSplitOptions.RemoveEmptyEntries); // some put their own name and a date before it
            for (int from = 0; from < parts.Length; from++)
            {
                if (from > 0 && from == parts.Length - 1) break; // "Berlin" alone would be a guess
                if (TimeZoneInfo.TryFindSystemTimeZoneById(string.Join('/', parts[from..]), out TimeZoneInfo? zone)) return new(zone);
            }
            return id == here.Id ? new(here) : null;
        }
    }

    /// <summary>Turns the time on a clock somewhere into the one that is the same everywhere.</summary>
    sealed class Zone
    {
        public static readonly Zone Utc = new(TimeZoneInfo.Utc);
        readonly TimeZoneInfo? known;
        readonly List<(DateTime From, Repeat? Rule, List<DateTime> Also, TimeSpan Before, TimeSpan After)> changes = [];

        public Zone(TimeZoneInfo known) => this.known = known;
        Zone() { }

        /// <summary>As the file describes it. Null if that can't be understood.</summary>
        public static Zone? Of(List<(bool Summer, List<Line> Lines)> rules, Zones zones)
        {
            var zone = new Zone();
            foreach (var (_, lines) in rules)
            {
                DateTime? from = null;
                TimeSpan? before = null, after = null;
                Repeat? repeat = null;
                var also = new List<DateTime>();
                foreach (Line line in lines)
                    switch (line.Name)
                    {
                        case "DTSTART": from = Time(line, line.Value, zones)?.Wall; break;
                        case "TZOFFSETFROM": before = Offset(line.Value); break;
                        case "TZOFFSETTO": after = Offset(line.Value); break;
                        case "RRULE": if ((repeat = Repeat.Parse(line.Value, false).Rule) == null) return null; break;
                        case "RDATE":
                            foreach (string one in line.Value.Split(',')) if (Time(line, one, zones) is { } at) also.Add(at.Wall); else return null;
                            break;
                    }
                if (from is not { } start || before is not { } b || after is not { } a) return null;
                zone.changes.Add((start, repeat, also, b, a));
            }
            return zone.changes.Count > 0 ? zone : null;
        }

        /// <summary>Such as "+0100" or "-033000".</summary>
        static TimeSpan? Offset(string value)
        {
            value = value.Trim();
            if (value.Length is not (5 or 7) || value[0] is not ('+' or '-') || !int.TryParse(value.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int digits)) return null;
            if (value.Length == 5) digits *= 100;
            var offset = new TimeSpan(digits / 10000, digits / 100 % 100, digits % 100);
            return offset > TimeSpan.FromHours(18) ? null : value[0] == '-' ? -offset : offset;
        }

        /// <summary>A time that the clocks skip in spring counts as if they hadn't changed yet, and one that comes twice in autumn is the first.</summary>
        public DateTime ToUtc(DateTime wall)
        {
            if (known == null) return DateTime.SpecifyKind(wall - OffsetAt(wall), DateTimeKind.Utc);
            TimeSpan offset = known.IsAmbiguousTime(wall) ? known.GetAmbiguousTimeOffsets(wall).Max() : known.IsInvalidTime(wall) ? known.GetUtcOffset(wall.AddDays(-1)) : known.GetUtcOffset(wall);
            return DateTime.SpecifyKind(wall - offset, DateTimeKind.Utc);
        }

        readonly Dictionary<int, List<(DateTime At, TimeSpan Before, TimeSpan After)>> years = [];

        TimeSpan OffsetAt(DateTime wall)
        {
            if (!years.TryGetValue(wall.Year, out var list)) years[wall.Year] = list = Changes(wall.Year);
            TimeSpan offset = changes.MinBy(c => c.From).Before;
            foreach (var (at, before, after) in list)
            {
                // The change is written in the time before it. Between that and the time after it, clocks skip or repeat an hour.
                if (wall < at + (after > before ? after - before : TimeSpan.Zero)) break;
                offset = after;
            }
            return offset;
        }

        /// <summary>All that matter in a year, with the last one before it.</summary>
        List<(DateTime At, TimeSpan Before, TimeSpan After)> Changes(int year)
        {
            var all = new List<(DateTime At, TimeSpan Before, TimeSpan After)>();
            DateTime from = new(year - 1, 1, 1), to = new(year + 1, 1, 2);
            foreach (var (first, rule, also, before, after) in changes)
            {
                if (first <= to) all.Add((first, before, after));
                foreach (DateTime at in also) if (at <= to) all.Add((at, before, after));
                if (rule == null || first > to) continue;
                var work = new Work(100_000);
                foreach (DateTime at in rule.From(first, rule.Last is { } end && end < from ? Earlier(end, TimeSpan.FromDays(800)) : from, to, w => w - before, work)) if (at > first) all.Add((at, before, after));
            }
            return [.. all.OrderBy(c => c.At)];
        }
    }

    // ---------- repeats ----------

    /// <summary>How much may still be done for one file.</summary>
    internal sealed class Work(int steps)
    {
        public bool Done { get; private set; }
        public bool More(int by = 1)
        {
            if ((steps -= by) < 0) Done = true;
            return !Done;
        }
    }

    /// <summary>A rule such as "FREQ=MONTHLY;BYDAY=-1FR": on the last Friday of each month.</summary>
    internal sealed class Repeat
    {
        enum Each { Day, Week, Month, Year }

        Each each;
        int every = 1, count;
        DateTime? until; // the last one, in UTC or in its own time
        bool untilUtc;
        DayOfWeek weekStart = DayOfWeek.Monday;
        readonly List<(int Nth, DayOfWeek Day)> days = [];
        readonly List<int> monthDays = [], months = [], places = [];

        /// <summary>About when it ends, if it says so.</summary>
        public DateTime? Last => until;

        /// <returns>No rule if it can't be understood. The time it ends is there even then, if it is known.</returns>
        public static (Repeat? Rule, DateTime? Last) Parse(string text, bool dates)
        {
            var rule = new Repeat();
            bool good = true, each = false;
            foreach (string part in text.Trim().ToUpperInvariant().Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int at = part.IndexOf('=');
                if (at < 1) { good = false; continue; }
                string value = part[(at + 1)..].Trim();
                switch (part[..at].Trim())
                {
                    case "FREQ":
                        each = value is "DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY";
                        rule.each = value switch { "DAILY" => Each.Day, "WEEKLY" => Each.Week, "MONTHLY" => Each.Month, _ => Each.Year };
                        break;
                    case "INTERVAL": good &= Number(value, 1, 10_000, out rule.every); break;
                    case "COUNT": good &= Number(value, 1, int.MaxValue, out rule.count); break;
                    case "UNTIL":
                        rule.untilUtc = value.EndsWith('Z');
                        value = value.TrimEnd('Z');
                        if (DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day)) (rule.until, rule.untilUtc) = (day.Year < LastYear ? day.AddDays(1).AddTicks(-1) : day, false);
                        else if (DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time))
                            (rule.until, rule.untilUtc) = dates ? (time.Date, false) : (time, rule.untilUtc);
                        else good = false;
                        break;
                    case "WKST": if (Weekday(value) is { } first) rule.weekStart = first; else good = false; break;
                    case "BYDAY":
                        foreach (string one in value.Split(','))
                        {
                            string its = one.Trim();
                            int nth = 0;
                            if (its.Length < 2 || Weekday(its[^2..]) is not { } on || its.Length > 2 && (!int.TryParse(its[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out nth) || nth == 0 || Math.Abs(nth) > 53)) { good = false; continue; }
                            rule.days.Add((nth, on));
                        }
                        break;
                    case "BYMONTHDAY": good &= Numbers(value, 31, true, rule.monthDays); break;
                    case "BYMONTH": good &= Numbers(value, 12, false, rule.months); break;
                    case "BYSETPOS": good &= Numbers(value, 366, true, rule.places); break;
                    default: good = false; break; // such as BYHOUR, BYWEEKNO and the calendars of RSCALE
                }
            }
            good &= each && !(rule.count > 0 && rule.until != null);
            if (rule.each is Each.Day or Each.Week) good &= rule.days.All(d => d.Nth == 0);
            if (rule.each == Each.Day) good &= rule.places.Count == 0;
            if (rule.each == Each.Week) good &= rule.monthDays.Count == 0;
            if (rule.monthDays.Count > 0) good &= rule.days.All(d => d.Nth == 0);
            return (good ? rule : null, rule.until);
        }

        static bool Number(string text, int least, int most, out int number) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= least && number <= most;

        static bool Numbers(string text, int most, bool fromEnd, List<int> into)
        {
            foreach (string one in text.Split(','))
            {
                if (!int.TryParse(one.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) || number == 0 || Math.Abs(number) > most || number < 0 && !fromEnd) return false;
                into.Add(number);
            }
            return true;
        }

        static DayOfWeek? Weekday(string text) => text switch
        {
            "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday, "TH" => DayOfWeek.Thursday, "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, "SU" => DayOfWeek.Sunday, _ => null,
        };

        /// <summary>When it takes place, in order. The first time always counts, also if the rule wouldn't give it.</summary>
        /// <param name="from">Earlier ones may be left out.</param>
        public IEnumerable<DateTime> From(DateTime start, DateTime from, DateTime to, Func<DateTime, DateTime> toUtc, Work work)
        {
            if (start > to || IsOver(start)) yield break;
            yield return start;
            int left = count > 0 ? count - 1 : int.MaxValue;
            if (left == 0) yield break;
            DateTime day = start.Date, week = day.AddDays(-(((int)day.DayOfWeek - (int)weekStart + 7) % 7));
            int skip = count > 0 || from <= start ? 0 : Math.Max(0, each switch
            {
                Each.Day => (from.Date - day).Days, Each.Week => (from.Date - week).Days / 7, Each.Month => (from.Year - day.Year) * 12 + from.Month - day.Month, _ => from.Year - day.Year,
            } / every - 1);
            for (long period = skip; ; period++)
            {
                if (!work.More()) yield break;
                long step = period * every;
                if (step > 4_000_000) yield break;
                List<DateTime> its = [];
                DateTime begins;
                switch (each)
                {
                    case Each.Day: begins = day.AddDays(step); break;
                    case Each.Week: begins = week.AddDays(7 * step); break;
                    case Each.Month: begins = new DateTime(day.Year, day.Month, 1).AddMonths((int)step); break;
                    default: if (day.Year + step > LastYear) yield break; begins = new(day.Year + (int)step, 1, 1); break;
                }
                if (begins > to) yield break;
                switch (each)
                {
                    case Each.Day: if (Fits(begins)) its.Add(begins); break;
                    case Each.Week:
                        for (int i = 0; i < 7; i++)
                            if (begins.AddDays(i) is var d && (days.Count == 0 ? d.DayOfWeek == day.DayOfWeek : days.Any(x => x.Day == d.DayOfWeek)) && (months.Count == 0 || months.Contains(d.Month))) its.Add(d);
                        break;
                    case Each.Month: if (months.Count == 0 || months.Contains(begins.Month)) InMonth(begins, day.Day, its); break;
                    default: InYear(begins.Year, day, its); if (!work.More(12)) yield break; break;
                }
                IEnumerable<DateTime> chosen = its.Order().Distinct();
                if (places.Count > 0)
                {
                    List<DateTime> all = [.. chosen];
                    chosen = places.Select(p => p > 0 ? p - 1 : all.Count + p).Where(i => i >= 0 && i < all.Count).Order().Distinct().Select(i => all[i]);
                }
                foreach (DateTime date in chosen)
                {
                    DateTime at = date + start.TimeOfDay;
                    if (at <= start) continue;
                    if (at > to || IsOver(at)) yield break;
                    yield return at;
                    if (--left == 0) yield break;
                }
            }

            bool IsOver(DateTime at) => until is { } end && (untilUtc ? toUtc(at) : at) > end;
        }

        bool Fits(DateTime d) => (months.Count == 0 || months.Contains(d.Month)) && (days.Count == 0 || days.Any(x => x.Day == d.DayOfWeek)) && (monthDays.Count == 0 || IsMonthDay(d));

        bool IsMonthDay(DateTime d) => monthDays.Contains(d.Day) || monthDays.Contains(d.Day - DateTime.DaysInMonth(d.Year, d.Month) - 1);

        void InMonth(DateTime first, int usual, List<DateTime> into)
        {
            int length = DateTime.DaysInMonth(first.Year, first.Month);
            if (days.Count == 0 && monthDays.Count == 0) { if (usual <= length) into.Add(first.AddDays(usual - 1)); return; } // no 31st, none in that month
            if (monthDays.Count > 0) { for (int i = 0; i < length; i++) if (first.AddDays(i) is var d && IsMonthDay(d) && (days.Count == 0 || days.Any(x => x.Day == d.DayOfWeek))) into.Add(d); }
            else Weekdays(first, length, into);
        }

        /// <summary>The days of the week in a month or a year, all of them or only the ones with a number.</summary>
        void Weekdays(DateTime first, int length, List<DateTime> into)
        {
            foreach (var (nth, on) in days)
            {
                int one = ((int)on - (int)first.DayOfWeek + 7) % 7, there = (length - one + 6) / 7;
                if (nth == 0) for (int i = 0; i < there; i++) into.Add(first.AddDays(one + 7 * i));
                else if (Math.Abs(nth) <= there) into.Add(first.AddDays(one + 7 * (nth > 0 ? nth - 1 : there + nth)));
            }
        }

        void InYear(int year, DateTime start, List<DateTime> into)
        {
            if (months.Count == 0 && monthDays.Count == 0 && days.Count > 0) { Weekdays(new(year, 1, 1), DateTime.IsLeapYear(year) ? 366 : 365, into); return; }
            IEnumerable<int> which = months.Count > 0 ? months : monthDays.Count > 0 ? Enumerable.Range(1, 12) : [start.Month];
            foreach (int month in which) InMonth(new(year, month, 1), start.Day, into);
        }
    }
}
