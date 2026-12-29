using System.Diagnostics;
using System.Globalization;
using OpalShell.Core;

namespace OpalShell.Core.Tests;

public class CalendarFileTests
{
    static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    static readonly DateTime From = new(2026, 12, 29), To = new(2027, 12, 30);

    static CalendarRead Read(string inside, DateTime? from = null, DateTime? to = null) => CalendarFile.Read(new StringReader($"BEGIN:VCALENDAR\r\nVERSION:2.0\r\n{inside.Replace("\r", "").Replace("\n", "\r\n")}\r\nEND:VCALENDAR\r\n"), from ?? From, to ?? To, Berlin);
    static string Event(string lines) => $"BEGIN:VEVENT\nUID:a\nSUMMARY:x\n{lines}\nEND:VEVENT";
    static string Starts(CalendarRead read, int most = 5) => string.Join(' ', read.Items.Take(most).Select(a => a.Start.ToString(a.AllDay ? "yyMMdd" : "yyMMdd'T'HHmm", CultureInfo.InvariantCulture)));

    [Fact]
    public void An_appointment_has_a_title_a_place_and_the_time_of_this_PC()
    {
        CalendarRead read = Read("""
            BEGIN:VEVENT
            UID:1
            DTSTART;TZID=America/New_York:20270104T090000
            DTEND;TZID=America/New_York:20270104T103000
            SUMMARY:Plans\, and
              more\nof them \\ here
            LOCATION;LANGUAGE="en;x:y":Room 4\; left
            DESCRIPTION:DTSTART:20270101
            BEGIN:VALARM
            TRIGGER:-PT15M
            SUMMARY:Alarm
            END:VALARM
            END:VEVENT
            """);
        Assert.False(read.Incomplete);
        Assert.Equal([new Appointment("Plans, and more of them \\ here", "Room 4; left", new(2027, 1, 4, 15, 0, 0), new(2027, 1, 4, 16, 30, 0), false)], read.Items);
    }

    [Theory]
    [InlineData("DTSTART:20270104T080000Z", "270104T0900", 0)]
    [InlineData("DTSTART:20270104T080000\nDURATION:PT1H30M", "270104T0800", 90)]
    [InlineData("DTSTART;TZID=\"Eastern Standard Time\":20270704T080000\nDTEND:20270704T130000Z", "270704T1400", 60)] // a name from Windows
    [InlineData("DTSTART;TZID=/example.org/20200101/Asia/Tokyo:20270104T080000\nDURATION:PT5M", "270104T0000", 5)]
    [InlineData("DTSTART;VALUE=DATE:20270104", "270104", 1440)]
    [InlineData("DTSTART;VALUE=DATE:20270104\nDTEND;VALUE=DATE:20270104", "270104", 1440)]
    [InlineData("DTSTART;VALUE=DATE:20270104\nDTEND;VALUE=DATE:20270107", "270104", 4320)]
    [InlineData("DTSTART;VALUE=DATE:20270104\nDURATION:P1W", "270104", 10080)]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270327T220000\nDTEND;TZID=Europe/Berlin:20270328T060000", "270327T2200", 480)] // the clocks change meanwhile
    [InlineData("DTSTART;TZID=Europe/Berlin:20270327T220000\nDURATION:PT8H", "270327T2200", 540)] // so this one ends an hour later on the clock
    [InlineData("DTSTART;TZID=Europe/Berlin:20270328T023000", "270328T0330", 0)] // a time that doesn't exist
    [InlineData("DTSTART:20261228T220000\nDTEND:20261229T010000", "261228T2200", 180)] // has begun
    [InlineData("DTSTART:20261228T220000\nDTEND:20261229T000000", "", 0)]
    [InlineData("DTSTART:20270104T080000\nSTATUS:CANCELLED", "", 0)]
    [InlineData("DTSTART:20270104T080000\nDTEND:20270103T080000", "270104T0800", 0)]
    public void Times_can_be_written_in_many_ways(string lines, string start, int minutes)
    {
        CalendarRead read = Read(Event(lines));
        Assert.False(read.Incomplete);
        Assert.Equal(start, Starts(read));
        if (start != "") Assert.Equal(minutes, (read.Items[0].End - read.Items[0].Start).TotalMinutes);
    }

    [Theory]
    [InlineData("20201229T090000", "FREQ=DAILY", "261229T0900 261230T0900 261231T0900 270101T0900 270102T0900")]
    [InlineData("20261228T090000", "FREQ=DAILY;COUNT=3", "261229T0900 261230T0900")]
    [InlineData("20261201T090000", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,TH", "261229T0900 261231T0900 270112T0900 270114T0900 270126T0900")]
    [InlineData("20270105T090000", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=MO", "270105T0900 270110T0900 270119T0900 270124T0900")]
    [InlineData("20270105T090000", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=SU", "270105T0900 270117T0900 270119T0900 270131T0900")]
    [InlineData("20200131T090000", "FREQ=MONTHLY", "261231T0900 270131T0900 270331T0900 270531T0900 270731T0900")]
    [InlineData("20200131T090000", "FREQ=MONTHLY;BYMONTHDAY=-1", "261231T0900 270131T0900 270228T0900 270331T0900 270430T0900")]
    [InlineData("20260130T090000", "FREQ=MONTHLY;BYDAY=-1FR", "270129T0900 270226T0900 270326T0900 270430T0900 270528T0900")]
    [InlineData("20260130T090000", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1", "261231T0900 270129T0900 270226T0900 270331T0900 270430T0900")]
    [InlineData("20200229T090000", "FREQ=YEARLY", "")] // the next one is in 2028
    [InlineData("16010105T090000", "FREQ=YEARLY", "270105T0900")] // Outlook's birthdays
    [InlineData("20101128T090000", "FREQ=YEARLY;BYMONTH=11;BYDAY=4TH", "271125T0900")]
    [InlineData("20260101T090000", "FREQ=YEARLY;BYDAY=20MO", "270517T0900")]
    [InlineData("20261201T090000", "FREQ=DAILY;UNTIL=20261230T080000Z", "261229T0900 261230T0900")] // 9:00 is 8:00 UTC
    [InlineData("20261201T090000", "FREQ=DAILY;UNTIL=20261230T075959Z", "261229T0900")]
    [InlineData("20261201T090000", "FREQ=DAILY;UNTIL=20261230", "261229T0900 261230T0900")]
    public void They_can_repeat(string start, string rule, string expected)
    {
        CalendarRead read = Read(Event($"DTSTART;TZID=Europe/Berlin:{start}\nRRULE:{rule}"));
        Assert.False(read.Incomplete);
        Assert.Equal(expected, Starts(read));
    }

    [Fact]
    public void A_repeat_keeps_its_time_on_the_clock_where_it_is()
    {
        CalendarRead read = Read(Event("DTSTART;TZID=America/New_York:20270310T090000\nRRULE:FREQ=WEEKLY;COUNT=4"));
        Assert.Equal("270310T1500 270317T1400 270324T1400 270331T1500", Starts(read)); // the clocks change on other days there
    }

    [Fact]
    public void Single_ones_can_be_left_out_added_or_moved()
    {
        CalendarRead read = Read("""
            BEGIN:VEVENT
            UID:a
            SUMMARY:Team
            DTSTART;TZID=Europe/Berlin:20261228T090000
            DTEND;TZID=Europe/Berlin:20261228T100000
            RRULE:FREQ=DAILY;COUNT=6
            EXDATE;TZID=Europe/Berlin:20261229T090000
            RDATE:20270110T080000Z
            END:VEVENT
            BEGIN:VEVENT
            UID:a
            SUMMARY:Team\, later
            RECURRENCE-ID:20261230T080000Z
            DTSTART;TZID=Europe/Berlin:20261230T140000
            DTEND;TZID=Europe/Berlin:20261230T150000
            END:VEVENT
            BEGIN:VEVENT
            UID:a
            RECURRENCE-ID;TZID=Europe/Berlin:20261231T090000
            DTSTART;TZID=Europe/Berlin:20261231T090000
            STATUS:CANCELLED
            END:VEVENT
            """);
        Assert.False(read.Incomplete);
        Assert.Equal("261230T1400 270101T0900 270102T0900 270110T0900", Starts(read));
        Assert.Equal(["Team, later", "Team"], read.Items.Take(2).Select(a => a.Title));
    }

    [Fact]
    public void Only_the_newest_of_two_versions_counts()
    {
        CalendarRead read = Read($"{Event("SEQUENCE:2\nDTSTART:20270102T100000")}\n{Event("SEQUENCE:1\nDTSTART:20270103T100000")}");
        Assert.Equal("270102T1000", Starts(read));
    }

    const string OwnZone = """
        BEGIN:VTIMEZONE
        TZID:Customized Time Zone
        BEGIN:STANDARD
        DTSTART:16010101T030000
        TZOFFSETFROM:+0200
        TZOFFSETTO:+0100
        RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10
        END:STANDARD
        BEGIN:DAYLIGHT
        DTSTART:16010101T020000
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0200
        RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3
        END:DAYLIGHT
        END:VTIMEZONE

        """;

    [Fact]
    public void A_time_zone_can_be_described_in_the_file()
    {
        // All year, also around the changes: the same as the one that Windows knows.
        foreach (string time in new[] { "0000", "0130", "0200", "0230", "0300", "1200" })
        {
            string Lines(string zone) => Event($"DTSTART;TZID={zone}:20261201T{time}00\nDURATION:PT4H\nRRULE:FREQ=DAILY");
            CalendarRead read = Read(OwnZone + Lines("Customized Time Zone"));
            Assert.False(read.Incomplete);
            Assert.Equal(Read(Lines("Europe/Berlin")).Items, read.Items);
        }
    }

    [Theory]
    [InlineData("DTSTART:20261201T090000\nRRULE:FREQ=HOURLY")]
    [InlineData("DTSTART:20261201T090000\nRRULE:FREQ=YEARLY;BYWEEKNO=20")]
    [InlineData("DTSTART:20261201T090000\nRRULE:FREQ=DAILY;INTERVAL=0")]
    [InlineData("DTSTART:20261201T090000\nRRULE:")]
    [InlineData("DTSTART;TZID=Nowhere/Land:20270101T090000")]
    [InlineData("DTSTART:20270199T090000")]
    [InlineData("SUMMARY:No time")]
    [InlineData("DTSTART:20270101T090000\nDURATION:P1X")]
    [InlineData("DTSTART:20270101T090000\nEXDATE:soon")]
    [InlineData("DTSTART:20270101T090000\nBEGIN:VALARM")] // never ends
    public void What_cant_be_understood_is_reported(string lines) => Assert.True(Read(Event(lines)).Incomplete);

    [Fact]
    public void An_old_repeat_that_is_over_doesnt_matter() => Assert.False(Read(Event("DTSTART:20101201T090000\nRRULE:FREQ=HOURLY;UNTIL=20101202T090000Z")).Incomplete);

    [Fact]
    public void The_others_still_show()
    {
        CalendarRead read = Read($"{Event("DTSTART:never")}\nBEGIN:VEVENT\nUID:b\nDTSTART:20270101T090000\nEND:VEVENT\nBEGIN:VTODO\nDTSTART:20270102T090000\nEND:VTODO");
        Assert.True(read.Incomplete);
        Assert.Equal("270101T0900", Starts(read));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("{\"a\": 1}")]
    [InlineData("<html>\r\nBEGIN:VCALENDAR")]
    [InlineData("BEGIN:VCARD\r\nEND:VCARD")]
    public void Another_file_is_refused(string text) => Assert.Throws<FormatException>(() => CalendarFile.Read(new StringReader(text), From, To, Berlin));

    [Fact]
    public void An_empty_calendar_is_fine_also_with_a_mark_at_the_start()
    {
        CalendarRead read = CalendarFile.Read(new StringReader("\uFEFFBEGIN:VCALENDAR\nEND:VCALENDAR"), From, To, Berlin);
        Assert.Equal((0, false), (read.Items.Count, read.Incomplete));
    }

    [Fact]
    public void A_calendar_can_have_a_name() => Assert.Equal("Work, mostly", Read("X-WR-CALNAME:Work\\, mostly\n" + Event("DTSTART:20270101T090000\nNAME:Not this")).Name);

    [Fact]
    public void Texts_cant_deceive_or_be_endless()
    {
        CalendarRead read = Read(Event($"DTSTART:20270101T090000\nLOCATION:a\u202Eb\\nc\nSUMMARY:{new string('y', 50_000)}"));
        Assert.Equal(("ab c", 200), (read.Items[0].Place, read.Items[0].Title.Length));
    }

    [Fact]
    public void A_file_made_to_keep_it_busy_is_given_up()
    {
        string many = string.Concat(Enumerable.Range(0, 20_000).Select(i => $"BEGIN:VEVENT\nUID:{i}\nDTSTART:16010101T000000\nRRULE:FREQ=DAILY;BYMONTHDAY=31;BYMONTH=2;COUNT=9\nEND:VEVENT\n"));
        var watch = Stopwatch.StartNew();
        Assert.True(Read(many).Incomplete);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed}");
    }
}

public class AgendaTests
{
    static readonly CultureInfo British = new("en-GB", false);
    static readonly DateTime Now = new(2026, 12, 29, 10, 30, 20);
    static Appointment At(string title, int day, double from, double hours, string place = "") => new(title, place, new DateTime(2026, 12, 29).AddDays(day).AddHours(from), new DateTime(2026, 12, 29).AddDays(day).AddHours(from + hours), false);
    static Appointment Day(string title, int day, int days = 1) => new(title, "", new DateTime(2026, 12, 29).AddDays(day), new DateTime(2026, 12, 29).AddDays(day + days), true);
    static string[] Rows(int room, params Appointment[] all) => [.. Agenda.Rows(all, Now, British, room, 18, 34).Select(r => r.Heading ? $"# {r.Text}" : $"{(r.Running ? "* " : "")}{r.Text} | {r.Detail}")];

    [Fact]
    public void Days_have_names_and_the_past_is_left_out() => Assert.Equal(
        ["# Today", "Trip | Until Thu 31 Dec", "Birthday | All day", "* Now | Until 11:00 · Room 4", "Lunch | 12:00 – 13:00", "# Tomorrow", "Call | 09:00", "# Monday 4 January", "Night | 22:00 – 06:00", "Fair | 23:00 – Wed 6 Jan 23:00"],
        Rows(1000, At("Fair", 6, 23, 48), At("Night", 6, 22, 8), At("Call", 1, 9, 0), At("Lunch", 0, 12, 1), At("Now", 0, 10, 1, "Room 4"), At("Over", 0, 9, 1.5), Day("Birthday", 0), Day("Trip", -2, 5), At("Missed", 0, 10, 0)));

    [Fact]
    public void One_without_an_end_stays_for_its_minute() => Assert.Equal(["# Today", "* Now | 10:30"], Rows(1000, At("Now", 0, 10.5, 0)));

    [Theory]
    [InlineData(51, 0)]
    [InlineData(52, 2)]
    [InlineData(103, 2)] // tomorrow needs a line for its name too
    [InlineData(104, 4)]
    public void Only_whole_lines_show(int room, int rows) => Assert.Equal(rows, Rows(room, At("a", 0, 12, 1), At("b", 1, 12, 1)).Length);

    [Fact]
    public void Only_full_paths_are_files() => Assert.Equal([@"C:\a.ics", @"D:\b.ics"], Agenda.Files([@"C:\a.ics", null, "", "b.ics", @"c:\A.ICS", @"D:\b.ics"]));

    [Theory]
    [InlineData(" https://example.org/a/basic.ics ", "https://example.org/a/basic.ics")]
    [InlineData("webcal://example.org/a.ics?x=1", "https://example.org/a.ics?x=1")]
    [InlineData("WEBCALS://example.org/a.ics", "https://example.org/a.ics")]
    [InlineData("http://example.org/a.ics", null)]
    [InlineData("file:///C:/a.ics", null)]
    [InlineData(@"\\server\a.ics", null)]
    [InlineData("example.org/a.ics", null)]
    [InlineData("https://name:word@example.org/a.ics", null)]
    [InlineData("https://example.org/a b", null)]
    [InlineData("https://", null)]
    [InlineData("webcal://https://example.org/a.ics", "https://example.org/a.ics")]
    [InlineData(null, null)]
    public void Only_a_secure_link_is_used(string? typed, string? address) => Assert.Equal(address, Agenda.Address(typed)?.AbsoluteUri);

    [Fact]
    public void Links_are_kept_with_a_name_to_show()
    {
        var links = Agenda.Links([new("Wo\u202Erk", "AA=="), null, new(null!, "BB=="), new("No link", null!), new("Again", "AA==")]);
        Assert.Equal([new AgendaLink("Work", "AA=="), new AgendaLink("?", "BB==")], links);
    }

    [Fact]
    public void An_agenda_is_medium_or_large() => Assert.Equal([CardSize.Medium, CardSize.Large], Card.SizesOf(CardKind.Agenda));
}
