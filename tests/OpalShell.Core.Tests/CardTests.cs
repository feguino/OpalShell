using OpalShell.Core;

namespace OpalShell.Core.Tests;

public class CardTests
{
    static readonly CardSpace Space = new(new(0, 30, 1920, 1050), 1);
    static Card Clock(CardCorner corner, double x, double y, CardSize size = CardSize.Small) => new(CardKind.Clock, size, "a", corner, x, y);

    [Fact]
    public void A_file_with_oddities_still_gives_its_good_cards()
    {
        var cards = Card.From([null, new("moon", "small", "a", "topLeft", 1, 1), new("clock", "small", null, "topLeft", 1, 1), new("CLOCK", "huge", "a", "middle", -5, 1e9), new("clock", "medium", "b", "bottomLeft", 3, 4, true)]);
        Assert.Equal([new(CardKind.Clock, CardSize.Small, "a", CardCorner.TopRight, 0, 20_000), new(CardKind.Clock, CardSize.Small, "b", CardCorner.BottomLeft, 3, 4, true)], cards);
        Assert.Empty(Card.From(null));
        Assert.Equal(Card.Most, Card.From([.. Enumerable.Repeat(new SavedCard("clock", "small", "a", "topLeft", 1, 1), 99)]).Count);
    }

    [Fact]
    public void Preferences_keep_the_cards()
    {
        string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
        try
        {
            Preferences Open() => new(dir, dir, () => false, _ => { });
            Preferences first = Open();
            Assert.Equal((false, 0, "Ctrl+Alt+W"), (first.Widgets, first.Cards.Count, first.WidgetShortcut.ToString()));
            Card[] cards = [Clock(CardCorner.TopRight, 24, 24), Clock(CardCorner.BottomLeft, 12.5, 0, CardSize.Large) with { Seconds = true }];
            first.SetCards(cards);
            Assert.False(Open().Widgets); // they can be there and not show
            first.SetWidgets(true);
            first.SetWidgetShortcut(null);
            Preferences again = Open();
            Assert.Equal(cards, again.Cards);
            Assert.True(again.Widgets);
            Assert.Null(again.WidgetShortcut);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(1700, 60, CardCorner.TopRight, 60, 30)]
    [InlineData(10, 60, CardCorner.TopLeft, 10, 30)]
    [InlineData(10, 900, CardCorner.BottomLeft, 10, 20)]
    [InlineData(1700, 900, CardCorner.BottomRight, 60, 20)]
    public void A_card_keeps_its_distance_from_the_nearest_corner(int x, int y, CardCorner corner, double fromX, double fromY)
    {
        Box at = new(x, y, 160, 160);
        Card card = Space.Anchor(Clock(CardCorner.TopLeft, 0, 0), at);
        Assert.Equal(Clock(corner, fromX, fromY), card);
        Assert.Equal(at, Space.PlaceOf(card));
    }

    [Theory, InlineData(1), InlineData(1.25), InlineData(1.5), InlineData(1.75), InlineData(2)]
    public void A_place_stays_the_same_through_the_file_at_every_scale(double scale)
    {
        CardSpace space = new(new(-1080, -476, 1080, 1872), scale);
        for (int i = 0; i < 700; i += 7)
        {
            var (width, height) = space.SizeOf(CardSize.Small);
            Box at = new(-1080 + i, -476 + i, width, height);
            Card saved = Card.From(Card.Write([space.Anchor(Clock(CardCorner.TopLeft, 0, 0), at)]))[0];
            Assert.Equal(at, space.PlaceOf(saved));
        }
    }

    [Fact]
    public void On_a_smaller_screen_cards_stay_on_it_and_apart()
    {
        Card[] cards = [Clock(CardCorner.TopRight, 24, 24, CardSize.Large), Clock(CardCorner.BottomRight, 24, 24, CardSize.Large), Clock(CardCorner.TopLeft, 900, 700)];
        CardSpace small = new(new(0, 0, 1000, 600), 1);
        var all = small.Arrange(cards);
        for (int i = 0; i < all.Count; i++)
        {
            Assert.True(all[i].X >= 0 && all[i].Y >= 0 && all[i].Right <= 1000 && all[i].Bottom <= 600);
            for (int k = 0; k < i; k++) Assert.False(all[i].Overlaps(all[k]));
        }
        Assert.Equal(cards.Select(Space.PlaceOf), Space.Arrange(cards)); // and back again
    }

    [Theory]
    [InlineData(100, 100, 160, 160, true)] // exactly as large
    [InlineData(0, 0, 1920, 1080, true)]
    [InlineData(101, 100, 160, 160, false)]
    [InlineData(100, 100, 160, 159, false)]
    [InlineData(150, 150, 20, 20, false)] // within it
    public void A_window_covers_a_card_only_if_nothing_sticks_out(int x, int y, int width, int height, bool covers) =>
        Assert.Equal(covers, new Box(x, y, width, height).Covers(new(100, 100, 160, 160)));

    [Fact]
    public void New_cards_fill_the_screen_from_the_top_right()
    {
        var all = new List<Box>();
        while (Space.Free(CardSize.Small, all) is { } free) { Assert.DoesNotContain(all, free.Overlaps); all.Add(free); }
        Assert.Equal([new(1736, 54, 160, 160), new(1736, 226, 160, 160)], all.Take(2));
        Assert.True(all.Count >= 60);
        Assert.Null(Space.Free(CardSize.Large, all));
        Assert.Equal(new Box(1564, 226, 332, 332), Space.Free(CardSize.Large, [all[0]])); // below it
    }

    [Fact]
    public void A_card_is_added_and_changes_its_size_between_the_others()
    {
        Card elsewhere = Clock(CardCorner.TopRight, 24, 24) with { Screen = "b" };
        Card first = Space.Added(CardKind.Clock, "a", [elsewhere])!;
        Assert.Equal(Clock(CardCorner.TopRight, 24, 24), first); // the other one is on another screen
        Card second = Space.Added(CardKind.Clock, "a", [elsewhere, first])!;
        Assert.Equal(Clock(CardCorner.TopRight, 24, 196), second);

        Card alone = Space.Resized([elsewhere, first], 1, CardSize.Large)!;
        Assert.Equal(first with { Size = CardSize.Large }, alone); // it keeps its corner
        Card[] all = [elsewhere, first with { Seconds = true }, second];
        Card large = Space.Resized(all, 1, CardSize.Large)!;
        Assert.Equal((CardSize.Large, "a", true), (large.Size, large.Screen, large.Seconds));
        Assert.False(Space.PlaceOf(large).Overlaps(Space.PlaceOf(second)));

        CardSpace tiny = new(new(0, 0, 200, 200), 1);
        Assert.Null(tiny.Resized([first], 0, CardSize.Large));
        Assert.Null(tiny.Added(CardKind.Clock, "a", [first]));
        Assert.Null(Space.Added(CardKind.Clock, "a", [.. Enumerable.Repeat(elsewhere, Card.Most)]));
    }

    [Theory]
    [InlineData(1730, 60, 1736, 54)] // the corner
    [InlineData(1557, 60, 1564, 54)] // beside the other card, in line with it
    [InlineData(1740, 230, 1736, 226)] // below it
    [InlineData(1000, 500, 1000, 500)] // nothing is near
    [InlineData(-50, 2000, 0, 920)] // never off the screen
    public void A_moved_card_lines_up(int x, int y, int toX, int toY) =>
        Assert.Equal(new Box(toX, toY, 160, 160), Space.Snap(new(x, y, 160, 160), [new(1736, 54, 160, 160)]));

    [Fact]
    public void A_card_put_on_another_goes_beside_it()
    {
        Box other = new(800, 400, 332, 332);
        Assert.Equal(new Box(628, 450, 160, 160), Space.Nearest(new(700, 450, 160, 160), [other]));
        Assert.Equal(new Box(1144, 450, 160, 160), Space.Nearest(new(1100, 450, 160, 160), [other]));
        Assert.Null(new CardSpace(new(0, 0, 200, 200), 1).Nearest(new(0, 0, 160, 160), [new(20, 20, 160, 160)]));
    }

    [Fact]
    public void Two_small_cards_are_as_wide_as_a_medium_one()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        {
            CardSpace space = new(default, scale);
            Assert.Equal(space.SizeOf(CardSize.Medium).Width, 2 * space.SizeOf(CardSize.Small).Width + (int)Math.Round(CardSpace.Gap * scale));
        }
    }

    [Theory]
    [InlineData("en-US", "Tuesday", "December 29", "Dec 29", "Tuesday, December 29", "6:03", "PM")]
    [InlineData("en-GB", "Tuesday", "29 December", "29 Dec", "Tuesday 29 December", "18:03", "")]
    [InlineData("fr-FR", "Mardi", "29 d\u00E9cembre", "29 d\u00E9c.", "Mardi 29 d\u00E9cembre", "18:03", "")]
    [InlineData("es-ES", "Martes", "29 de diciembre", "29 de dic", "Martes 29 de diciembre", "18:03", "")]
    [InlineData("ko-KR", null, null, null, null, "6:03", "\uC624\uD6C4")] // AM and PM come first
    public void The_date_is_written_as_in_the_region(string region, string? weekday, string? date, string? shorter, string? full, string time, string half)
    {
        DateFace face = DateFace.Of(new(2026, 12, 29, 18, 3, 0), new System.Globalization.CultureInfo(region, false));
        Assert.Equal((time, half), (face.Time, face.Half));
        if (weekday != null) Assert.Equal((weekday, date, shorter, full), (face.Weekday, face.Date, face.Short, face.Full));
    }

    [Fact]
    public void Every_region_has_a_time_and_a_date()
    {
        foreach (var region in System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.SpecificCultures))
        {
            DateFace face = DateFace.Of(new(2026, 12, 29, 18, 3, 0), region);
            Assert.True(face is { Weekday.Length: > 0, Full.Length: > 0, Short.Length: > 0 } && face.Time.Contains('3') && !face.Time.Contains('t') && (face.Half == "" || !face.Time.Contains(face.Half)), $"{region.Name}: {face}");
        }
    }

    [Theory]
    [InlineData(2026, 2, 4)] // from a Sunday, 28 days
    [InlineData(2026, 12, 5)]
    [InlineData(2026, 8, 6)]
    public void A_small_calendar_shows_only_the_weeks_of_the_month(int year, int month, int weeks)
    {
        CalendarMonth it = CalendarMonth.Create(new(year, month, 5), 0, new System.Globalization.CultureInfo("en-US", false));
        Assert.Equal(weeks, it.Weeks);
        Assert.Contains(it.Days.Skip((weeks - 1) * 7).Take(7), d => d.InMonth);
        Assert.DoesNotContain(it.Days.Skip(weeks * 7), d => d.InMonth);
    }

    [Theory]
    [InlineData("en-US", "September 2026", "Sep 2026")]
    [InlineData("es-ES", "Septiembre de 2026", "Sept de 2026")]
    [InlineData("fr-FR", "Septembre 2026", "Sept. 2026")]
    public void A_long_month_has_a_shorter_title(string region, string title, string shorter)
    {
        CalendarMonth it = CalendarMonth.Create(new(2026, 9, 5), 0, new System.Globalization.CultureInfo(region, false));
        Assert.Equal((title, shorter), (it.Title, it.Short));
    }

    [Fact]
    public void A_player_has_one_size()
    {
        Assert.Equal(CardSize.Medium, Card.From([new("player", "small", "a", "topRight", 24, 24)])[0].Size);
        Card added = Space.Added(CardKind.Player, "a", [])!;
        Assert.Equal((CardSize.Medium, new Box(1564, 54, 332, 160)), (added.Size, Space.PlaceOf(added)));
    }

    [Fact]
    public void A_weather_has_every_size()
    {
        Assert.Equal([CardSize.Small, CardSize.Medium, CardSize.Large], Card.SizesOf(CardKind.Weather));
        var cards = Card.From([new("weather", "medium", "a", "topRight", 24, 24), new("weather", "huge", "a", "topRight", 24, 24)]);
        Assert.Equal([(CardKind.Weather, CardSize.Medium), (CardKind.Weather, CardSize.Small)], cards.Select(c => (c.Kind, c.Size)));
        Assert.Equal("weather", Card.Write(cards)[0].Kind);
    }

    [Fact]
    public void A_date_is_small_or_medium()
    {
        var cards = Card.From([new("date", "medium", "a", "topRight", 24, 24), new("date", "large", "a", "topRight", 24, 24)]);
        Assert.Equal([(CardKind.Date, CardSize.Medium), (CardKind.Date, CardSize.Small)], cards.Select(c => (c.Kind, c.Size)));
        Assert.Equal("date", Card.Write(cards)[0].Kind);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(12, 0, 30, 0, 0, 180)]
    [InlineData(15, 30, 59, 105, 180, 354)]
    [InlineData(23, 59, 0, 359.5, 354, 0)]
    public void Hands_show_the_time(int hour, int minute, int second, float h, float m, float s) => Assert.Equal((h, m, s), ClockFace.Hands(new(2026, 12, 29, hour, minute, second)));
}
