using System.Text.Json;

namespace OpalShell.Core;

/// <summary>A complete dock setup in one file, made to be shared: data only, and the theme travels with it.</summary>
public sealed record Profile
{
    const string Kind = "OpalShell profile";
    const int CurrentVersion = 1, MaxPins = 200;
    const string AppsFolder = @"shell:AppsFolder\";

    public string? Format { get; init; }
    public int Version { get; init; }
    public IReadOnlyList<string> Pins { get; set; } = [];
    public Theme? Theme { get; init; }

    public static Profile Create(IEnumerable<string> pins, Theme theme) =>
        new() { Format = Kind, Version = CurrentVersion, Pins = pins.Select(Portable).ToList(), Theme = theme };

    public string ToJson() => JsonSerializer.Serialize(this, Json.Default.Profile);

    /// <exception cref="JsonException">The text is not a profile this version can read.</exception>
    public static Profile Parse(string json)
    {
        const string wrong = "This is not an OpalShell profile, or it is damaged.";
        Profile? p;
        try { p = JsonSerializer.Deserialize(json, Json.Default.Profile); }
        catch (JsonException ex) { throw new JsonException(wrong, ex); }
        if (p?.Format != Kind) throw new JsonException(wrong);
        if (p.Version > CurrentVersion) throw new JsonException("This profile needs a newer version of OpalShell.");
        if (p.Theme == null || p.Pins == null) throw new JsonException("The profile is incomplete.");
        if (p.Pins.Count > MaxPins) throw new JsonException($"The profile has more than {MaxPins} pinned apps.");
        return p with { Theme = p.Theme.Limited() };
    }

    /// <summary>
    /// Whether a pin from someone else's file may be used: a Store app, a program or folder on a local drive, or a web link.
    /// Not other files, which may be scripts. Even loading an icon from a network path would send the user's Windows sign-in
    /// to that computer.
    /// </summary>
    public static bool Allowed(string? pin)
    {
        if (string.IsNullOrWhiteSpace(pin)) return false;
        if (pin.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)) 
            return !pin.Contains("..") && !pin.Contains('/') && !pin.Contains(@"\\"); // must stay inside that folder
        if (PinTarget.IsLink(pin) || PinTarget.IsBin(pin) || PinTarget.IsLauncher(pin)) return true;
        return IsLocal(pin) && (PinTarget.IsApp(pin) || Directory.Exists(Environment.ExpandEnvironmentVariables(pin)));
    }

    internal static bool IsLocal(string pin) =>
        Environment.ExpandEnvironmentVariables(pin) is { Length: >= 3 } path && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';

    /// <summary>Writes personal and system folders as variables, so the path works on another PC and hides the user's name.</summary>
    static string Portable(string pin)
    {
        foreach (string name in new[] { "LOCALAPPDATA", "APPDATA", "USERPROFILE", "ProgramFiles(x86)", "ProgramFiles", "WINDIR" })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } folder && pin.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase))
                return $"%{name}%{pin[folder.Length..]}";
        return pin;
    }
}
