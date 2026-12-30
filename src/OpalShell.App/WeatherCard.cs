using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>The weather now, and in the larger sizes the next days and hours. For the same place as in the menu bar.</summary>
sealed class WeatherCard(CardGroup group, Card card) : CardWindow(group, card)
{
    const int Edge = 12, Side = 160, Hours = 5, HoursHigh = 78;

    /// <summary>What is on it was made for these.</summary>
    sealed record Shape(string Place, WeatherReport? Report, WeatherMoment? Now, DateTime Today, DateTimeOffset? Hour, bool Old, bool Failed, bool Fahrenheit, string Clock);

    WeatherStatus? weather; // only while the card shows
    Shape? shown;
    static CultureInfo Region => CultureInfo.CurrentCulture;

    protected override string Name => Core.Card.NameOf(CardKind.Weather);
    public override IEnumerable<Choice> Choices =>
    [
        new(Words.Of("bar.menu.weather.refresh"), "", () => weather?.Refresh(), Off: weather?.CanRefresh != true),
        new(Words.Of("widget.weather.place"), "", Group.OpenSettings),
        new("Open-Meteo.com", "", Group.OpenWeatherSource), // its terms ask for a link
    ];

    protected override string Said
    {
        get
        {
            if (shown is not { Report: { } report, Now: { } now }) return Missing;
            IEnumerable<string> said = [Words.Of("bar.weather", shown.Place, WeatherReport.Name(now.Sky), Degrees(now.Temperature))];
            if (shown.Old) said = said.Append(Made(report));
            return string.Join(". ", said.Concat(Days(report).Select(d => Words.Of("panel.weather.day", DayName(d, "dddd"), WeatherReport.Name(d.Sky), Degrees(d.Low), Degrees(d.High)))));
        }
    }

    string Missing => Words.Of(shown is null or { Place: "" } ? "widget.weather.choose" : shown.Failed ? "panel.weather.failed" : "panel.weather.asking");

    protected override void ShownChanged()
    {
        if (Shown)
        {
            weather = Group.UseWeather(this);
            weather.Changed += WeatherChanged;
            WeatherChanged(); // the menu bar may have it already
        }
        else if (weather != null)
        {
            weather.Changed -= WeatherChanged;
            weather = null;
            Group.LeaveWeather(this);
        }
    }

    void WeatherChanged() => Tick(DateTime.Now);

    protected override void Draw() => shown = null; // Tick follows

    protected override void Clicked(int x, int y) { if (weather is { Place: null }) Group.OpenSettings(); }

    public override void Tick(DateTime time)
    {
        if (weather == null) return; // it comes with ShownChanged
        Group.UseWeather(this); // the place may be another one, or the forecast due
        DateTimeOffset now = time;
        WeatherReport? report = weather.Report;
        bool hours = Card.Size == CardSize.Large;
        var wanted = new Shape(weather.PlaceName, report, report?.Now(now), report?.Today(now) ?? default, hours ? report?.Next(now, 1, 1).Select(h => (DateTimeOffset?)h.At).FirstOrDefault() : null,
            report?.IsOld(now) == true, weather.Failed, Group.Fahrenheit, Region.DateTimeFormat.ShortTimePattern + Region.Name);
        if (wanted == shown) return;
        shown = wanted;
        Visuals.Clear(Content);
        if (report == null || wanted.Now is not { } current)
        {
            bool named = wanted.Place != "";
            if (named) Write(wanted.Place, 13, new(Edge, 10, Wide - 2 * Edge, 18), Theme.AccentText, strong: true);
            SpriteVisual text = Compositor.Text(Surfaces, Missing, Px(Card.Size == CardSize.Small ? 13 : 14), (int)Size.X - 2 * Px(Edge), Theme.Label, lines: 5);
            text.Centre(new(0, named ? Px(28) : 0, (int)Size.X, (int)Size.Y - (named ? Px(36) : 0)));
            Content.Children.InsertAtTop(text);
            return;
        }
        DrawNow(wanted.Place, current, report);
        if (Card.Size == CardSize.Medium)
        {
            Line(new(Side, 14, 1, Side - 28));
            DrawDays(Days(report), Side + 12, 12, Side - 6, 34, "ddd");
        }
        if (hours)
        {
            Line(new(Edge, 112, Wide - 2 * Edge, 1));
            DrawHours(report.Next(now, Hours, 2), 116);
            Line(new(Edge, 116 + HoursHigh, Wide - 2 * Edge, 1));
            DrawDays(Days(report), Edge, 116 + HoursHigh + 5, Wide - 2 * Edge, 30, "dddd");
        }
    }

    // ---------- its parts ----------

    int Wide => (int)Math.Round(Size.X / Scale);

    /// <summary>The next days. The medium size has today beside them, and the small one only today.</summary>
    IEnumerable<WeatherDay> Days(WeatherReport report) => report.Days(DateTimeOffset.Now, 5).Where(d => Card.Size switch
    {
        CardSize.Small => d.Date == shown!.Today, CardSize.Medium => d.Date > shown!.Today, _ => true,
    }).Take(4);

    void DrawNow(string place, WeatherMoment now, WeatherReport report)
    {
        string range = report.Days(DateTimeOffset.Now, 1).Where(d => d.Date == shown!.Today).Select(d => $"{Degrees(d.Low)} \u2013 {Degrees(d.High)}").FirstOrDefault("");
        string below = shown!.Old ? Made(report) : Card.Size == CardSize.Large && now.Feels is { } feels ? Words.Of("panel.weather.feels", Degrees(feels)) : range;
        if (Card.Size == CardSize.Large)
        {
            Write(place, 14, new(Edge + 2, 10, Wide - 2 * Edge - 4, 20), Theme.AccentText, strong: true, centred: false);
            Write(WeatherReport.Symbol(now.Sky, now.Day), 44, new(Edge, 40, 60, 60), Theme.Label, face: Visuals.Symbols);
            Write(Degrees(now.Temperature), Fit(44, 92), new(Edge + 66, 40, 92, 60), Theme.Label, strong: true, centred: false);
            Write(WeatherReport.Name(now.Sky), 14, new(Edge + 164, below == "" ? 58 : 48, Wide - 2 * Edge - 166, 22), Theme.Label, centred: false);
            Write(below, 12, new(Edge + 164, 72, Wide - 2 * Edge - 166, 18), Theme.Label, Theme.Quiet, centred: false);
            return;
        }
        Write(place, 13, new(Edge, 12, Side - 2 * Edge, 18), Theme.AccentText, strong: true);
        Write(WeatherReport.Symbol(now.Sky, now.Day), 38, new(Edge, 42, 56, 52), Theme.Label, face: Visuals.Symbols);
        Write(Degrees(now.Temperature), Fit(38, Side - 2 * Edge - 58), new(Edge + 58, 42, Side - 2 * Edge - 58, 52), Theme.Label, strong: true);
        Write(WeatherReport.Name(now.Sky), 13, new(Edge, 106, Side - 2 * Edge, 18), Theme.Label);
        Write(below, 12, new(Edge, 126, Side - 2 * Edge, 18), Theme.Label, Theme.Quiet);

        int Fit(int size, int room) // "-32°" is wider than "8°"
        {
            while (size > 16 && TextImage.Width(Degrees(now.Temperature), Px(size)) * 1.08 > Px(room)) size -= 2; // 1.08: Width is that of the lighter letters
            return size;
        }
    }

    void DrawHours(IReadOnlyList<WeatherMoment> hours, int y)
    {
        int wide = (Wide - 2 * Edge) / Hours;
        for (int i = 0; i < hours.Count; i++)
        {
            int x = Edge + i * wide;
            Write(WeatherReport.Hour(hours[i].At, Region), 12, new(x, y + 5, wide, 18), Theme.Label, Theme.Quiet);
            Write(WeatherReport.Symbol(hours[i].Sky, hours[i].Day), 20, new(x, y + 25, wide, 26), Theme.Label, face: Visuals.Symbols);
            Write(Degrees(hours[i].Temperature), 13, new(x, y + 53, wide, 18), Theme.Label);
        }
    }

    /// <param name="format">Of the names of the days.</param>
    void DrawDays(IEnumerable<WeatherDay> days, int x, int y, int width, int high, string format)
    {
        const int Degree = 38, Drawing = 28, Rain = 44;
        bool rain = width > 200; // there is room for how likely it is
        int name = width - 2 * Degree - Drawing - (rain ? Rain : 0);
        foreach (WeatherDay day in days)
        {
            Write(DayName(day, format), 13, new(x + 2, y, name - 4, high), Theme.Label, centred: false);
            Write(WeatherReport.Symbol(day.Sky, true), 17, new(x + name, y, Drawing, high), Theme.Label, face: Visuals.Symbols);
            if (rain && day.Rain is >= 10 and var likely) Write(Words.Of("settings.unit.percent", likely), 12, new(x + name + Drawing, y, Rain, high), Theme.Label, Theme.Quiet);
            Write(Degrees(day.Low), 13, new(x + width - 2 * Degree, y, Degree, high), Theme.Label, Theme.Quiet);
            Write(Degrees(day.High), 13, new(x + width - Degree, y, Degree, high), Theme.Label);
            y += high;
        }
    }

    string DayName(WeatherDay day, string format) => day.Date == shown!.Today ? Words.Of("calendar.today") : Region.TextInfo.ToTitleCase(day.Date.ToString(format, Region));

    static string Made(WeatherReport report) => Words.Of("panel.weather.made", BarClock.Time(report.Made.ToLocalTime().DateTime, Region));

    string Degrees(double celsius) => WeatherReport.Degrees(celsius, Group.Fahrenheit, Region);

    /// <param name="box">In device-independent pixels, counted from where reading starts.</param>
    void Write(string text, double size, Box box, Argb colour, double opacity = 1, bool strong = false, bool centred = true, string? face = null)
    {
        if (text == "") return;
        Box room = Turn(box);
        SpriteVisual line = Compositor.Text(Surfaces, text, Px(size), room.Width, colour, face, strong: strong);
        line.Centre(centred ? room : room with { X = Words.RightToLeft ? room.Right - (int)line.Size.X : room.X, Width = (int)line.Size.X });
        line.Opacity = (float)opacity;
        Content.Children.InsertAtTop(line);
    }

    void Line(Box box)
    {
        Box line = Turn(box);
        Content.Children.InsertAtTop(Compositor.Plate(line with { Width = Math.Max(1, line.Width), Height = Math.Max(1, line.Height) }, 0, Theme.Label with { A = 0x24 }));
    }

    Box Turn(Box box)
    {
        var physical = new Box(Px(box.X), Px(box.Y), Px(box.Width), Px(box.Height));
        return Words.RightToLeft ? physical.Mirror((int)Size.X) : physical;
    }
}
