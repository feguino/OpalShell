namespace OpalShell.Core;

public enum SoundKind { Speakers, Headphones, Headset, Screen, Microphone, Other }

/// <summary>An app that plays or records with a device.</summary>
/// <param name="Key">What tells it from other apps: its program, or System.</param>
/// <param name="Level">0 to 100, as a part of the device's own volume.</param>
public sealed record SoundApp(string Key, string Name, int Level, bool Muted)
{
    /// <summary>The key of Windows' own sounds.</summary>
    public const string System = "system";

    /// <summary>One for each app, as an app can have several sounds at once. Windows' own sounds come last.</summary>
    public static IReadOnlyList<SoundApp> Join(IEnumerable<SoundApp> sounds) => sounds
        .GroupBy(s => s.Key, StringComparer.OrdinalIgnoreCase)
        .Select(g => g.First() with { Level = g.Max(s => s.Level), Muted = g.All(s => s.Muted) })
        .OrderBy(a => a.Key == System).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Key, StringComparer.Ordinal).ToList();
}

/// <summary>A device that plays or records sound and is ready for use.</summary>
/// <param name="Input">It records.</param>
/// <param name="Music">It is the one in use for everything but calls.</param>
/// <param name="Calls">It is the one in use for calls.</param>
public sealed record SoundDevice(string Id, string Name, SoundKind Kind, bool Input, int Level, bool Muted, bool Music, bool Calls, IReadOnlyList<SoundApp> Apps)
{
    /// <summary>Only levels differ, so the sliders can move and nothing else has to be drawn.</summary>
    public static bool OnlyLevelsDiffer(IReadOnlyList<SoundDevice> before, IReadOnlyList<SoundDevice> now) =>
        before.Count == now.Count && before.Zip(now).All(d => Plain(d.First) == Plain(d.Second) && d.First.Apps.Select(Plain).SequenceEqual(d.Second.Apps.Select(Plain)));

    static SoundDevice Plain(SoundDevice device) => device with { Level = 0, Apps = [] };
    static SoundApp Plain(SoundApp app) => app with { Level = 0 };
}
