using System.Globalization;
using System.Text.Json;
using OpalShell.Core;

namespace OpalShell.Core.Tests;

public class WeatherTests
{
    static readonly DateTimeOffset start = new(2026, 12, 29, 22, 0, 0, TimeSpan.FromHours(1)); // late in the evening, in Paris

    /// <summary>An answer of the service, with an hour for each of the next 26 and six days.</summary>
    static string Answer(string now = """ "temperature_2m": 11.4, "apparent_temperature": 7.6, "weather_code": 51, "is_day": 0 """, int offset = 3600)
    {
        long first = start.ToUnixTimeSeconds(), midnight = new DateTimeOffset(start.Date, start.Offset).ToUnixTimeSeconds();
        string All(int count, Func<int, object> value) => string.Join(",", Enumerable.Range(0, count).Select(i => Convert.ToString(value(i), CultureInfo.InvariantCulture)));
        return $$"""
            { "utc_offset_seconds": {{offset}}, "timezone": "Europe/Paris", "current": { "time": {{first + 900}}, {{now}} },
              "hourly": { "time": [{{All(26, i => first + i * 3600)}}], "temperature_2m": [{{All(26, i => 10 - i)}}], "weather_code": [{{All(26, i => 3)}}], "is_day": [{{All(26, i => i % 2)}}] },
              "daily": { "time": [{{All(6, i => midnight + i * 86400)}}], "weather_code": [0, 2, 45, 63, 75, 95], "temperature_2m_max": [{{All(6, i => i + 5)}}], "temperature_2m_min": [{{All(6, i => i)}}], "precipitation_probability_max": [0, null, 101, 40, 50, 60] } }
            """;
    }

    [Fact]
    public void Reads_now_the_hours_and_the_days()
    {
        WeatherReport report = WeatherReport.FromAnswer(Answer());
        Assert.Equal(new WeatherMoment(start.AddMinutes(15), 11.4, Sky.Drizzle, false, 7.6), report.Now(start.AddMinutes(20)));
        Assert.Equal([23, 1, 3], report.Next(start.AddMinutes(20), 3, 2).Select(h => h.At.Hour)); // at the place
        Assert.Equal([Sky.Clear, Sky.PartlyCloudy], report.Days(start.AddMinutes(20), 2).Select(d => d.Sky));
        Assert.Equal([0, null, null, 40], report.Days(start, 4).Select(d => d.Rain));
        Assert.Equal(new DateTime(2026, 12, 30), report.Days(start.AddHours(3), 1)[0].Date); // after midnight there
    }

    [Fact]
    public void An_old_forecast_gives_what_it_expected_for_this_hour_until_it_ends()
    {
        WeatherReport report = WeatherReport.FromAnswer(Answer());
        Assert.Equal(5, report.Now(start.AddHours(5.5))!.Value.Temperature);
        Assert.Null(report.Now(start.AddHours(5.5))!.Value.Feels);
        Assert.Null(report.Now(start.AddHours(27)));
        Assert.Empty(report.Next(start.AddHours(27), 6, 2));
        Assert.Equal((false, true), (report.IsOld(start.AddMinutes(100)), report.IsOld(start.AddMinutes(105)))); // it was made at a quarter past
        Assert.Equal((start.Date, start.Date.AddDays(1)), (report.Today(start.AddHours(1)), report.Today(start.AddHours(2)))); // in the time of the place
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{ "error": true, "reason": "Too many requests" }""")]
    [InlineData("""{ "current": { "time": 1798567200, "temperature_2m": 11, "weather_code": 12345 } }""")]
    [InlineData("""{ "current": { "time": 1798567200, "temperature_2m": 9999, "weather_code": 1 } }""")]
    [InlineData("""{ "current": { "time": -5, "temperature_2m": 11, "weather_code": 1 } }""")]
    [InlineData("""{ "utc_offset_seconds": 999999999, "current": { "time": 1798567200, "temperature_2m": 11, "weather_code": 1 } }""")]
    public void Anything_else_is_refused(string json) => Assert.ThrowsAny<JsonException>(() => WeatherReport.FromAnswer(json));

    [Fact]
    public void Parts_that_are_missing_or_of_different_lengths_are_left_out()
    {
        WeatherReport report = WeatherReport.FromAnswer("""{ "current": { "time": 1798567200, "temperature_2m": 11, "weather_code": 1 }, "hourly": { "time": [1798567200, 1798570800], "temperature_2m": [1] }, "daily": { "time": [1798502400], "weather_code": [3], "temperature_2m_max": [null], "temperature_2m_min": [1] } }""");
        DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1798567200);
        Assert.Equal(11, report.Now(now)!.Value.Temperature);
        Assert.Empty(report.Next(now.AddDays(-1), 6, 1));
        Assert.Empty(report.Days(now.AddDays(-1), 6));
    }

    [Fact]
    public void Finds_places_and_tells_them_apart()
    {
        IReadOnlyList<WeatherPlace> all = WeatherReport.Places("""{ "results": [ { "name": "London", "admin1": "England", "country": "United Kingdom", "latitude": 51.50853, "longitude": -0.12574 }, null, { "name": "Nowhere" }, { "name": "Odd\u202Ename\n", "country": "X", "latitude": 95, "longitude": 1 }, { "name": "Singapore", "country": "Singapore", "latitude": 1.28967, "longitude": 103.85007 } ] }""");
        Assert.Equal(["London, England, United Kingdom", "Singapore"], all.Select(p => p.FullName));
        Assert.Equal((51.51, -0.13), (all[0].Latitude, all[0].Longitude)); // no more than is needed
        Assert.Empty(WeatherReport.Places("""{ "generationtime_ms": 0.5 }""")); // how it says that there is none
    }

    [Fact]
    public void Sends_only_what_it_says()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("fr-FR"); // which writes 51,51
            string forecast = WeatherReport.Forecast(new("London", "England", 51.51, -0.13)).AbsoluteUri;
            Assert.StartsWith("https://api.open-meteo.com/v1/forecast?latitude=51.51&longitude=-0.13&", forecast);
            Assert.DoesNotContain("London", forecast);
        }
        finally { CultureInfo.CurrentCulture = before; }
        Assert.Equal("https://geocoding-api.open-meteo.com/v1/search?count=6&format=json&language=pt&name=S%C3%A3o%20Paulo%26x%3D1", WeatherReport.Search(" São Paulo&x=1\n", "pt-BR").AbsoluteUri);
    }

    [Theory]
    [InlineData(11.4, false, "11°")]
    [InlineData(-0.4, false, "0°")]
    [InlineData(-3.5, false, "-4°")]
    [InlineData(11.4, true, "53°")]
    public void Degrees_are_whole(double celsius, bool fahrenheit, string text) => Assert.Equal(text, WeatherReport.Degrees(celsius, fahrenheit, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("en-US", "3 PM")]
    [InlineData("fr-FR", "15:00")]
    public void Hours_are_short(string region, string text) => Assert.Equal(text, WeatherReport.Hour(new(2026, 12, 29, 15, 0, 0, TimeSpan.Zero), new CultureInfo(region, false)));

    [Fact]
    public void Every_weather_has_a_name_and_a_drawing()
    {
        foreach (Sky sky in Enum.GetValues<Sky>())
        {
            Assert.NotEqual("", WeatherReport.Name(sky));
            Assert.NotNull(Symbols.Find(WeatherReport.Symbol(sky, true)));
            Assert.NotNull(Symbols.Find(WeatherReport.Symbol(sky, false)));
        }
        Assert.Null(WeatherReport.SkyOf(null));
    }

    [Fact]
    public void The_place_turns_it_on_and_is_kept()
    {
        string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
        try
        {
            Preferences Open() => new(dir, dir, () => false, _ => { });
            Preferences first = Open();
            Assert.Null(first.WeatherPlace);
            Assert.Contains((BarItem.Weather, false), first.BarItems);
            first.SetWeatherPlace(new("Oslo", "Norway", 59.91, 10.75), bar: false); // only for a widget
            Assert.Equal("Oslo", first.WeatherPlace!.Name);
            Assert.Contains((BarItem.Weather, false), Open().BarItems);
            first.SetWeatherPlace(new("Paris", "France", 48.85341, 2.3488));
            first.SetFahrenheit(true);
            Preferences again = Open();
            Assert.Equal((new WeatherPlace("Paris", "France", 48.85, 2.35), true), (again.WeatherPlace, again.Fahrenheit));
            Assert.Contains((BarItem.Weather, true), again.BarItems);
            File.WriteAllText(Path.Combine(dir, "settings.json"), """{ "version": 1, "weatherPlace": { "name": "Mars", "latitude": 300 }, "weatherUnit": null }""");
            Assert.Equal((null, null), (Open().WeatherPlace, Open().Fahrenheit));
        }
        finally { Directory.Delete(dir, true); }
    }
}
