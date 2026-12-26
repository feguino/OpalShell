using System.Text.Json;

namespace OpalShell.Core;

static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

public sealed record Settings
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public string Theme { get; init; } = "opal";
    /// <summary>Use LightTheme or DarkTheme, whichever suits Windows' own mode, instead of Theme.</summary>
    public bool MatchWindows { get; init; }
    public string LightTheme { get; init; } = "pearl";
    public string DarkTheme { get; init; } = "opal";
    /// <summary>Use OpalShell's images for the apps that have one.</summary>
    public bool IconSet { get; init; } = true;
    /// <summary>Show an app's windows when the pointer rests on it.</summary>
    public bool Previews { get; init; } = true;
    /// <summary>Pictures chosen for single apps: the app, written like a pin, and a file name in "chosen-icons".</summary>
    public IReadOnlyDictionary<string, string> Icons { get; init; } = new Dictionary<string, string>();
    /// <summary>Exe paths (environment variables allowed) or "shell:AppsFolder\{app id}".</summary>
    public IReadOnlyList<string> Pins { get; init; } =
    [
        @"%WINDIR%\explorer.exe",
        @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
        @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App",
        @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
        @"shell:AppsFolder\Microsoft.WindowsTerminal_8wekyb3d8bbwe!App",
        @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel",
    ];

    /// <summary>
    /// Reads the settings, or writes the defaults if there are none. A file that can't be understood is kept as
    /// "settings.json.bad", never overwritten.
    /// </summary>
    public static Settings Load(string path, Action<string> log)
    {
        if (File.Exists(path))
        {
            try
            {
                Settings s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json.Options) ?? throw new JsonException("The file is empty.");
                if (s.Version > CurrentVersion) throw new JsonException($"Version {s.Version} is newer than this OpalShell understands.");
                return s with { Theme = s.Theme ?? "opal", LightTheme = s.LightTheme ?? "pearl", DarkTheme = s.DarkTheme ?? "opal", Icons = s.Icons ?? new Dictionary<string, string>(), Pins = (s.Pins ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).ToList() };
            }
            catch (JsonException ex)
            {
                string bad = path + ".bad";
                for (int i = 2; File.Exists(bad); i++) bad = $"{path}.bad{i}";
                log($"settings: {ex.Message} Using defaults; the old file is {bad}");
                File.Move(path, bad);
            }
        }
        var defaults = new Settings();
        defaults.Save(path);
        return defaults;
    }

    /// <summary>Changes part of the file: anything else edited in it since startup is kept.</summary>
    public static void Change(string path, Func<Settings, Settings> change, Action<string> log) => change(Load(path, log)).Save(path);

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json.Options));
        File.Move(temp, path, overwrite: true);
    }
}
