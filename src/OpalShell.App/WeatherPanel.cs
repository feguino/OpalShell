using System.Globalization;
using OpalShell.Core;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>The weather now, in the next hours and in the next days.</summary>
/// <param name="open">Opens the website of the service.</param>
sealed class WeatherPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, WeatherStatus weather, bool fahrenheit, Action open)
    : ControlPanel(theme, scale, 420, below, screen, cameFrom)
{
    const int Hours = 6, Days = 5, NowHigh = 64, HoursHigh = 82, DayHigh = 30;
    static CultureInfo Region => CultureInfo.CurrentCulture;

    public override string Title => Words.Of("panel.weather", weather.Place.Name);

    public void Update() => Refill();

    protected override void Fill()
    {
        Heading(weather.Place.Name, beside: 0);
        DateTimeOffset now = DateTimeOffset.Now;
        if (weather.Report is not { } report || report.Now(now) is not { } current)
        {
            Lines(() => AddNote(Words.Of(weather.Failed ? "panel.weather.failed" : "panel.weather.asking")), "source", Words.Of("panel.weather.source"), open);
            return;
        }
        var said = new List<string>(); // for a screen reader, which has no buttons here to go to
        int y = Top;
        AddText(WeatherReport.Symbol(current.Sky, current.Day), 38, Place(6, y, 52, NowHigh - 8), face: Visuals.Symbols);
        AddText(Degrees(current.Temperature), 34, Place(66, y, 84, NowHigh - 8), centred: false);
        bool two = current.Feels != null;
        AddText(WeatherReport.Name(current.Sky), 13, Place(150, y + (two ? 6 : 17), Wide - 2 * Edge - 154, 22), centred: false);
        said.Add($"{Degrees(current.Temperature)}, {WeatherReport.Name(current.Sky)}");
        if (current.Feels is { } feels)
        {
            string text = Words.Of("panel.weather.feels", Degrees(feels));
            AddText(text, 12, Place(150, y + 28, Wide - 2 * Edge - 154, 20), centred: false).Opacity = 0.75f;
            said.Add(text);
        }
        y += NowHigh;

        IReadOnlyList<WeatherMoment> hours = report.Next(now, Hours, 2);
        if (hours.Count > 0)
        {
            Split(y);
            int wide = (Wide - 2 * Edge) / Hours;
            for (int i = 0; i < hours.Count; i++)
            {
                WeatherMoment hour = hours[i];
                AddText(WeatherReport.Hour(hour.At, Region), 11, Place(i * wide, y + 8, wide, 18)).Opacity = 0.75f;
                AddText(WeatherReport.Symbol(hour.Sky, hour.Day), 18, Place(i * wide, y + 28, wide, 24), face: Visuals.Symbols);
                AddText(Degrees(hour.Temperature), 13, Place(i * wide, y + 54, wide, 20));
            }
            y += HoursHigh;
        }

        Split(y);
        y += 6;
        foreach (WeatherDay day in report.Days(now, Days))
        {
            string name = day.Date == now.ToOffset(report.Made.Offset).Date ? Words.Of("calendar.today") : Region.TextInfo.ToTitleCase(day.Date.ToString("dddd", Region));
            AddText(name, 13, Place(6, y, 118, DayHigh), centred: false);
            AddText(WeatherReport.Symbol(day.Sky, true), 16, Place(126, y, 28, DayHigh), face: Visuals.Symbols);
            if (day.Rain is >= 10 and var rain) AddText(Words.Of("settings.unit.percent", rain), 12, Place(156, y, 42, DayHigh)).Opacity = 0.75f;
            AddText(Degrees(day.Low), 13, Place(198, y, 38, DayHigh)).Opacity = 0.75f;
            AddText(Degrees(day.High), 13, Place(238, y, 38, DayHigh));
            said.Add(Words.Of("panel.weather.day", name, WeatherReport.Name(day.Sky), Degrees(day.Low), Degrees(day.High)));
            y += DayHigh;
        }

        string made = Words.Of("panel.weather.made", BarClock.Time(report.Made.ToLocalTime().DateTime, Region));
        AddText(made, 11, Place(6, y + 2, Wide - 2 * Edge - 12, 20), centred: false).Opacity = 0.7f;
        said.Add(made);
        SetNote(string.Join(". ", said));
        SetHeight(Px(y + 22 + Foot));
        Link(y + 22 + Foot, "source", Words.Of("panel.weather.source"), open);
    }

    string Degrees(double celsius) => WeatherReport.Degrees(celsius, fahrenheit, Region);

    /// <summary>Counted from the inner edge where reading starts.</summary>
    Box Place(int x, int y, int width, int height) => Turn(new(Px(Edge + x), Px(y), Px(width), Px(height)));

    void Split(int y) => Add(Compositor.Plate(new(Px(Edge), Px(y), Px(Wide - 2 * Edge), Math.Max(1, Px(1))), 0, Theme.Label with { A = 0x24 }));
}
