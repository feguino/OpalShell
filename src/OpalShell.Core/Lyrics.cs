using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>What the lyrics service answers. It says more, but nothing else is used.</summary>
sealed record LyricsAnswer { public string? SyncedLyrics { get; init; } }

/// <summary>The words of a song, each line with the moment it is sung.</summary>
public sealed partial class Lyrics
{
    const int MostLines = 2000, Longest = 200;

    readonly IReadOnlyList<(TimeSpan At, string Text)> lines; // by time

    Lyrics(IReadOnlyList<(TimeSpan, string)> lines) => this.lines = lines;

    /// <summary>
    /// Where to ask for the lyrics of a track, or null if it doesn't look like a song. Songs have an album; a video in a
    /// browser doesn't, and nobody else has to know which one is being watched.
    /// </summary>
    public static Uri? Address(MediaState? track)
    {
        if (track is not { Title: not "", Artist: not "", Album: not "" } || track.Length.TotalSeconds is < 1 or > 3600) return null;
        return new($"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(track.Artist)}&track_name={Uri.EscapeDataString(track.Title)}&duration={(int)Math.Round(track.Length.TotalSeconds)}");
    }

    /// <returns>Null if the service has no lyrics with times.</returns>
    /// <exception cref="JsonException">It isn't an answer of the service.</exception>
    public static Lyrics? FromAnswer(string json) => Parse(JsonSerializer.Deserialize(json, Json.Default.LyricsAnswer)?.SyncedLyrics);

    /// <summary>Reads the LRC format: [01:02.50] before each line, more than once if it is sung again.</summary>
    public static Lyrics? Parse(string? text)
    {
        var found = new List<(TimeSpan At, string Text)>();
        foreach (string line in (text ?? "").Split('\n'))
        {
            Match times = Times().Match(line);
            if (!times.Success) continue; // such as [ar:...], who made it
            string words = Foreign.Name(WordTime().Replace(line[times.Length..], ""), Longest);
            foreach (Capture time in times.Groups[1].Captures)
            {
                string[] parts = time.Value.Split(':');
                if (found.Count < MostLines) found.Add((TimeSpan.FromSeconds(int.Parse(parts[0], CultureInfo.InvariantCulture) * 60 + double.Parse(parts[1], CultureInfo.InvariantCulture)), words));
            }
        }
        return found.Any(l => l.Text != "") ? new(found.OrderBy(l => l.At).ToList()) : null;
    }

    /// <summary>The line that is sung at a moment, or -1 before the first.</summary>
    public int IndexAt(TimeSpan position)
    {
        int low = 0, high = lines.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (lines[middle].At <= position) low = middle + 1; else high = middle;
        }
        return low - 1;
    }

    /// <summary>Empty where nothing is sung, and outside the song.</summary>
    public string this[int index] => index >= 0 && index < lines.Count ? lines[index].Text : "";

    /// <summary>When a line begins, or null after the last.</summary>
    public TimeSpan? Start(int index) => index >= 0 && index < lines.Count ? lines[index].At : null;

    [GeneratedRegex(@"^\s*(?:\[(\d{1,3}:\d{1,2}(?:\.\d{1,3})?)\]\s*)+", RegexOptions.CultureInvariant)] private static partial Regex Times();
    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:\.\d{1,3})?>", RegexOptions.CultureInvariant)] private static partial Regex WordTime(); // of a single word
}
