using System.Text.Json;

namespace OpalShell.Core;

/// <summary>
/// How often apps are opened from the launcher, so that search can put those first. Each opening counts for half after a
/// month. It is kept in a file on this PC; deleting the file starts again.
/// </summary>
public sealed class AppUse
{
    sealed record Use(double Score, DateOnly Day);

    const int Most = 200;
    readonly string file;
    readonly Dictionary<string, Use> uses = new(StringComparer.OrdinalIgnoreCase);

    public AppUse(string file, Action<string> log)
    {
        this.file = file;
        try
        {
            if (!File.Exists(file)) return;
            foreach (var (app, use) in JsonSerializer.Deserialize<Dictionary<string, Use?>>(File.ReadAllText(file), Json.Options) ?? [])
                if (use is { Score: > 0 and < 1e6 }) uses[app] = use;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { log($"{file}: {ex.Message}"); }
    }

    public double Score(string app, DateOnly today) =>
        uses.TryGetValue(app, out Use? use) ? use.Score * Math.Pow(0.5, Math.Max(0, today.DayNumber - use.Day.DayNumber) / 30.0) : 0;

    /// <summary>The app is being opened.</summary>
    /// <returns>Writes the file. It may run on another thread.</returns>
    public Action Add(string app, DateOnly today)
    {
        uses[app] = new(Math.Round(Score(app, today) + 1, 3), today);
        foreach (string old in uses.Keys.OrderByDescending(k => Score(k, today)).Skip(Most).ToList()) uses.Remove(old);
        string text = JsonSerializer.Serialize(uses, Json.Options);
        return () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            Settings.Write(file, text);
        };
    }
}
