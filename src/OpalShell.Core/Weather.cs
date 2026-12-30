using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>Where the weather is shown for. The user chose it from what the service found; Windows is never asked for the location.</summary>
/// <param name="Region">What tells it from others with the same name, such as "Ontario, Canada".</param>
public sealed record WeatherPlace(string Name, string Region, double Latitude, double Longitude)
{
    /// <summary>As it can be used, or null if it is no place. About a kilometer is near enough, so no more is kept or sent.</summary>
    public static WeatherPlace? Clean(WeatherPlace? place)
    {
        if (place is not { Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 } || Foreign.Name(place.Name, 80) is not { Length: > 0 } name) return null;
        return new(name, Foreign.Name(place.Region, 120), Math.Round(place.Latitude, 2), Math.Round(place.Longitude, 2));
    }

    [JsonIgnore] public string FullName => Region == "" ? Name : $"{Name}, {Region}";
}

public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Sleet, Snow, Storm }

/// <summary>The weather at one time. All temperatures are in Celsius until they are shown.</summary>
/// <param name="Day">The sun is up.</param>
/// <param name="Feels">What the temperature feels like, if that is known.</param>
public readonly record struct WeatherMoment(DateTimeOffset At, double Temperature, Sky Sky, bool Day, double? Feels = null);

/// <param name="Rain">How likely, from 0 to 100, if that is known.</param>
public readonly record struct WeatherDay(DateTime Date, double Low, double High, Sky Sky, int? Rain);

// What the service answers. It says more, but nothing else is used.
sealed record ForecastAnswer
{
    [JsonPropertyName("utc_offset_seconds")] public int Offset { get; init; }
    public ForecastNow? Current { get; init; }
    public ForecastHours? Hourly { get; init; }
    public ForecastDays? Daily { get; init; }
}
sealed record ForecastNow
{
    public long Time { get; init; }
    [JsonPropertyName("temperature_2m")] public double? Temperature { get; init; }
    [JsonPropertyName("apparent_temperature")] public double? Feels { get; init; }
    [JsonPropertyName("weather_code")] public double? Code { get; init; }
    [JsonPropertyName("is_day")] public double? Day { get; init; }
}
sealed record ForecastHours
{
    public long[]? Time { get; init; }
    [JsonPropertyName("temperature_2m")] public double?[]? Temperature { get; init; }
    [JsonPropertyName("weather_code")] public double?[]? Code { get; init; }
    [JsonPropertyName("is_day")] public double?[]? Day { get; init; }
}
sealed record ForecastDays
{
    public long[]? Time { get; init; }
    [JsonPropertyName("weather_code")] public double?[]? Code { get; init; }
    [JsonPropertyName("temperature_2m_max")] public double?[]? High { get; init; }
    [JsonPropertyName("temperature_2m_min")] public double?[]? Low { get; init; }
    [JsonPropertyName("precipitation_probability_max")] public double?[]? Rain { get; init; }
}
sealed record PlacesAnswer { public PlaceAnswer?[]? Results { get; init; } }
sealed record PlaceAnswer
{
    public string? Name { get; init; }
    public string? Admin1 { get; init; }
    public string? Country { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}

/// <summary>A forecast from Open-Meteo: now, a day of hours, and a few days.</summary>
public sealed class WeatherReport
{
    /// <summary>For the user to read. Its terms ask for a link where the weather is shown.</summary>
    public const string Source = "https://open-meteo.com/";
    const int Most = 200;

    readonly WeatherMoment current;
    readonly IReadOnlyList<WeatherMoment> hours; // by time
    readonly IReadOnlyList<WeatherDay> days;
    readonly TimeSpan offset;

    WeatherReport(WeatherMoment current, IReadOnlyList<WeatherMoment> hours, IReadOnlyList<WeatherDay> days, TimeSpan offset) => (this.current, this.hours, this.days, this.offset) = (current, hours, days, offset);

    /// <summary>When it was made, in the time of the place.</summary>
    public DateTimeOffset Made => current.At;

    // ---------- asking ----------

    /// <summary>Where to ask for a place by its name. What was typed is all it gets, and the language to answer in.</summary>
    public static Uri Search(string name, string language) =>
        new($"https://geocoding-api.open-meteo.com/v1/search?count=6&format=json&language={Uri.EscapeDataString(language.Split('-')[0].ToLowerInvariant())}&name={Uri.EscapeDataString(Foreign.Name(name, 80))}");

    /// <exception cref="JsonException">It isn't an answer of the service.</exception>
    public static IReadOnlyList<WeatherPlace> Places(string json) =>
        (JsonSerializer.Deserialize(json, Json.Default.PlacesAnswer)?.Results ?? []).Take(6)
            .Select(p => p is { Latitude: { } north, Longitude: { } east } ? WeatherPlace.Clean(new(p.Name ?? "", string.Join(", ", new[] { p.Admin1, p.Country }.Where(r => !string.IsNullOrWhiteSpace(r) && r != p.Name)), north, east)) : null)
            .OfType<WeatherPlace>().Distinct().ToList();

    /// <summary>Where to ask for the forecast. The place is all it gets.</summary>
    public static Uri Forecast(WeatherPlace place) => new(string.Create(CultureInfo.InvariantCulture,
        $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:0.##}&longitude={place.Longitude:0.##}&timezone=auto&timeformat=unixtime&current=temperature_2m,apparent_temperature,weather_code,is_day&hourly=temperature_2m,weather_code,is_day&forecast_hours=26&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&forecast_days=6"));

    /// <exception cref="JsonException">It isn't an answer of the service.</exception>
    public static WeatherReport FromAnswer(string json)
    {
        if (JsonSerializer.Deserialize(json, Json.Default.ForecastAnswer) is not { Current: { } now } answer || Math.Abs(answer.Offset) > 14 * 3600) throw new JsonException("There is no weather in it.");
        TimeSpan offset = TimeSpan.FromMinutes(answer.Offset / 60);
        WeatherMoment current = Moment(now.Time, now.Temperature, now.Code, now.Day) ?? throw new JsonException("There is no weather of now in it.");
        if (now.Feels is { } feels && IsTemperature(feels)) current = current with { Feels = feels };
        ForecastHours h = answer.Hourly ?? new();
        var hours = (h.Time ?? []).Take(Most).Select((t, i) => Moment(t, At(h.Temperature, i), At(h.Code, i), At(h.Day, i))).OfType<WeatherMoment>().OrderBy(m => m.At).ToList();
        ForecastDays d = answer.Daily ?? new();
        var days = new List<WeatherDay>();
        for (int i = 0; i < Math.Min(d.Time?.Length ?? 0, Most); i++)
            if (Time(d.Time![i]) is { } at && At(d.Low, i) is { } low && At(d.High, i) is { } high && IsTemperature(low) && IsTemperature(high) && SkyOf(At(d.Code, i)) is { } sky)
                days.Add(new(at.Date, low, high, sky, At(d.Rain, i) is >= 0 and <= 100 and var rain ? (int)Math.Round(rain) : null));
        return new(current, hours, days, offset);

        static double? At(double?[]? all, int i) => i < all?.Length ? all[i] : null;
        DateTimeOffset? Time(long seconds) => seconds is > 0 and < 10_000_000_000 ? DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(offset) : null;
        WeatherMoment? Moment(long time, double? temperature, double? code, double? day) =>
            Time(time) is { } at && temperature is { } t && IsTemperature(t) && SkyOf(code) is { } sky ? new(at, t, sky, day != 0) : null;
    }

    static bool IsTemperature(double t) => t is > -100 and < 80;

    /// <summary>From the numbers of the World Meteorological Organization, or null for one that isn't used.</summary>
    public static Sky? SkyOf(double? code) => code switch
    {
        0 or 1 => Sky.Clear, 2 => Sky.PartlyCloudy, 3 => Sky.Cloudy, 45 or 48 => Sky.Fog,
        51 or 53 or 55 => Sky.Drizzle, 61 or 63 or 65 or 80 or 81 or 82 => Sky.Rain,
        56 or 57 or 66 or 67 => Sky.Sleet, 71 or 73 or 75 or 77 or 85 or 86 => Sky.Snow, 95 or 96 or 99 => Sky.Storm, _ => null,
    };

    // ---------- reading ----------

    /// <summary>The weather now. If no newer forecast came for a while, it is what this one expected for this hour. Null once it is too old.</summary>
    public WeatherMoment? Now(DateTimeOffset now)
    {
        if (!IsOld(now)) return current;
        foreach (WeatherMoment hour in hours) if (now >= hour.At && now - hour.At < TimeSpan.FromHours(1)) return hour;
        return null;
    }

    /// <summary>No newer forecast came for a while, so the weather now is what this one expected.</summary>
    public bool IsOld(DateTimeOffset now) => now - current.At >= TimeSpan.FromMinutes(90);

    /// <summary>The date at the place.</summary>
    public DateTime Today(DateTimeOffset now) => now.ToOffset(offset).Date;

    /// <summary>Some of the hours that follow, in the time of the place.</summary>
    public IReadOnlyList<WeatherMoment> Next(DateTimeOffset now, int count, int step) => hours.Where(h => h.At > now).Where((_, i) => i % step == 0).Take(count).ToList();

    /// <summary>Today, as it is at the place, and the days that follow.</summary>
    public IReadOnlyList<WeatherDay> Days(DateTimeOffset now, int count) => days.Where(d => d.Date >= Today(now)).Take(count).ToList();

    // ---------- showing ----------

    /// <summary>Such as "11°".</summary>
    public static string Degrees(double celsius, bool fahrenheit, CultureInfo culture) => ((int)Math.Round(fahrenheit ? celsius * 9 / 5 + 32 : celsius, MidpointRounding.AwayFromZero)).ToString(culture) + "°";

    /// <summary>Whether people there use Fahrenheit.</summary>
    /// <param name="region">Two letters, such as "US".</param>
    public static bool UsesFahrenheit(string region) => region is "US" or "BS" or "BZ" or "KY" or "LR" or "PW" or "FM" or "MH";

    /// <summary>An hour as short as the region writes it: "15:00" or "3 PM".</summary>
    public static string Hour(DateTimeOffset at, CultureInfo culture) => culture.DateTimeFormat.ShortTimePattern.Contains('H') ? at.ToString("HH':00'", CultureInfo.InvariantCulture) : at.ToString("h tt", culture).Trim();

    public static string Name(Sky sky) => sky switch
    {
        Sky.Clear => Words.Of("weather.clear"), Sky.PartlyCloudy => Words.Of("weather.partlyCloudy"), Sky.Cloudy => Words.Of("weather.cloudy"), Sky.Fog => Words.Of("weather.fog"),
        Sky.Drizzle => Words.Of("weather.drizzle"), Sky.Rain => Words.Of("weather.rain"), Sky.Sleet => Words.Of("weather.sleet"), Sky.Snow => Words.Of("weather.snow"), _ => Words.Of("weather.storm"),
    };

    /// <summary>Its character in Symbols.</summary>
    public static string Symbol(Sky sky, bool day) => sky switch
    {
        Sky.Clear => day ? "\uE706" : "\uE708", Sky.PartlyCloudy => day ? "\uF8E0" : "\uF8E1", Sky.Cloudy => "\uE753", Sky.Fog => "\uF8E2",
        Sky.Drizzle => "\uF8E3", Sky.Rain => "\uF8E4", Sky.Sleet => "\uF8E5", Sky.Snow => "\uF8E6", _ => "\uF8E7",
    };
}
