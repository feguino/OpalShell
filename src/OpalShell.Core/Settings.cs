using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>
/// Reads and writes the files. The code for it is made while building, which saves time at every start. It gives an "init"
/// property that a file leaves out 0, false or null, whatever its default is: so those with a default have "set".
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(Theme))]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(IconPack))]
[JsonSerializable(typeof(LyricsAnswer))]
[JsonSerializable(typeof(ReleaseAnswer))]
[JsonSerializable(typeof(ForecastAnswer))]
[JsonSerializable(typeof(PlacesAnswer))]
[JsonSerializable(typeof(Dictionary<string, AppUse.Use?>), TypeInfoPropertyName = "Uses")]
[JsonSerializable(typeof(Dictionary<string, string[]?>), TypeInfoPropertyName = "IconMap")]
[JsonSerializable(typeof(Dictionary<string, string>), TypeInfoPropertyName = "Texts")]
sealed partial class Json : JsonSerializerContext;

public sealed record Settings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    /// <summary>A language code such as "fr". Empty for the language of Windows.</summary>
    public string Language { get; set; } = "";
    public string Theme { get; set; } = "opal";
    /// <summary>Use LightTheme or DarkTheme, whichever suits Windows' own mode, instead of Theme.</summary>
    public bool MatchWindows { get; set; }
    public string LightTheme { get; set; } = "pearl";
    public string DarkTheme { get; set; } = "opal";
    /// <summary>The user's own sizes, timing and background, kept when the theme changes.</summary>
    public Adjustments Adjust { get; set; } = new();
    /// <summary>"theme" for the theme's own, "windows", or a color such as "#0078D4".</summary>
    public string Accent { get; set; } = Core.Accent.FromTheme;
    /// <summary>For AppFont.Find.</summary>
    public string Font { get; set; } = AppFont.Default;
    /// <summary>The folder name of an icon pack. Empty for apps' own icons.</summary>
    public string IconPack { get; set; } = IconPackStore.Default;
    /// <summary>Show an app's windows when the pointer rests on it.</summary>
    public bool Previews { get; set; } = true;
    /// <summary>Show unread counts, and which apps ask for attention.</summary>
    public bool Badges { get; set; } = true;
    /// <summary>Minimized windows bend into their icon.</summary>
    public bool Genie { get; set; }
    /// <summary>Also when the user minimizes with the keyboard, for which OpalShell has to hear the keys.</summary>
    public bool GenieKeys { get; set; }
    /// <summary>Slide the dock away while it is not in use.</summary>
    public bool AutoHide { get; set; }
    /// <summary>With AutoHide: only while a window overlaps the dock. On its own it does nothing, so files from before it keep their meaning.</summary>
    public bool HideOverlapped { get; set; }
    /// <summary>How long the pointer rests at the edge before the dock shows, and how long after it leaves the dock hides. In milliseconds.</summary>
    public int ShowDelay { get; set; } = 100;
    public int HideDelay { get; set; } = 800;
    /// <summary>The longest that either can be.</summary>
    public const int LongestDelay = 2000;
    /// <summary>A dock that hides shows itself while the desktop is in use, or while the launcher is open.</summary>
    public bool ShowOnDesktop { get; set; }
    public bool ShowWithLauncher { get; set; }
    /// <summary>Hide the Windows taskbar while OpalShell runs.</summary>
    public bool HideTaskbar { get; set; }
    /// <summary>"bottom", "left" or "right". Text, so an unknown value doesn't spoil the rest of the file.</summary>
    public string Position { get; set; } = "bottom";
    /// <summary>"main", "all" or the ID of one screen.</summary>
    public string Screen { get; set; } = "main";
    /// <summary>Moves the keyboard to the dock, such as "Ctrl+Alt+D". Empty for none.</summary>
    public string Shortcut { get; set; } = "Ctrl+Alt+D";
    /// <summary>Opens the app launcher. Empty for none.</summary>
    public string LauncherShortcut { get; set; } = "";
    /// <summary>The most columns of apps in the launcher.</summary>
    public int LauncherColumns { get; set; } = new LauncherLook().Columns;
    /// <summary>Between the launcher's lines of apps, in pixels at 100%.</summary>
    public int LauncherRowSpace { get; set; } = new LauncherLook().RowSpace;
    /// <summary>Show the names of pinned apps in the launcher.</summary>
    public bool LauncherNames { get; set; } = true;
    /// <summary>Ask GitHub once a day whether there is a newer OpalShell.</summary>
    public bool LookForUpdates { get; set; } = true;
    /// <summary>Show a menu bar at the top of the screen.</summary>
    public bool MenuBar { get; set; }
    /// <summary>"main", "all" or the ID of one screen.</summary>
    public string BarScreen { get; set; } = "main";
    /// <summary>When it slides away: "never", "overlapped" or "always". It has the dock's delays.</summary>
    public string BarHide { get; set; } = "never";
    /// <summary>What the menu bar shows, from left to right. Read it with BarItems.From.</summary>
    public IReadOnlyList<BarChoice?>? BarItems { get; init; }
    /// <summary>For BarClock.Text, such as "ddd D MMM  HH:mm". Empty for the way the region writes it.</summary>
    public string DateFormat { get; set; } = "";
    /// <summary>What a week in the calendar starts with: "sunday", "monday" or "saturday". Empty for the region's own.</summary>
    public string FirstDay { get; set; } = "";
    /// <summary>Only read, from files of when these were parts of one item: see BarItems.OffBefore.</summary>
    public bool BarProcessor { get; set; } = true;
    public bool BarMemory { get; set; } = true;
    public bool BarDrive { get; set; } = true;
    public bool BarSpeed { get; set; }
    /// <summary>Where the weather is shown for, in the menu bar and in widgets. Read it with WeatherPlace.Clean. Null until the user has chosen one.</summary>
    public WeatherPlace? WeatherPlace { get; init; }
    /// <summary>"celsius", "fahrenheit", or empty for what the region uses.</summary>
    public string WeatherUnit { get; set; } = "";
    /// <summary>Show new notifications in the status island.</summary>
    public bool BarNotices { get; set; } = true;
    /// <summary>Show there when a device connects, the power changes or the sound moves to another device.</summary>
    public bool BarDevices { get; set; } = true;
    /// <summary>Show there which apps are using the microphone or the camera.</summary>
    public bool BarCapture { get; set; } = true;
    /// <summary>Show the lyrics of the song there. They come from the internet, so this is off until the user wants it.</summary>
    public bool BarLyrics { get; set; }
    /// <summary>Moves the keyboard to the menu bar while there is one. Empty for none.</summary>
    public string BarShortcut { get; set; } = "Ctrl+Alt+B";
    /// <summary>Show the widgets on the desktop.</summary>
    public bool Widgets { get; set; }
    /// <summary>Those widgets. Read them with Card.From.</summary>
    public IReadOnlyList<SavedCard?>? Cards { get; init; }
    /// <summary>The calendar files (.ics) that the agenda shows. Read them with Agenda.Files.</summary>
    public IReadOnlyList<string?>? AgendaFiles { get; init; }
    /// <summary>The online calendars that it shows. Read them with Agenda.Links.</summary>
    public IReadOnlyList<AgendaLink?>? AgendaLinks { get; init; }
    /// <summary>Brings the widgets to the front, with the keyboard on them, while there are any. Empty for none.</summary>
    public string WidgetShortcut { get; set; } = "Ctrl+Alt+W";
    /// <summary>The apps and folders the launcher opens with. Read them with LauncherPins.From.</summary>
    public IReadOnlyList<LauncherPin?>? LauncherPins { get; init; }
    /// <summary>Folders from before there were LauncherPins. Used only as long as those are missing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<LauncherPin?>? LauncherFolders { get; init; }
    /// <summary>Pictures chosen for single apps: the app, written like a pin, and a file name in "chosen-icons".</summary>
    public IReadOnlyDictionary<string, string> Icons { get; set; } = new Dictionary<string, string>();
    /// <summary>Paths of programs, files or folders (environment variables allowed), web links, or "shell:AppsFolder\{app id}".</summary>
    public IReadOnlyList<string> Pins { get; set; } =
    [
        @"%WINDIR%\explorer.exe",
        @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
        @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App",
        @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
        @"shell:AppsFolder\Microsoft.WindowsTerminal_8wekyb3d8bbwe!App",
        @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel",
    ];

    /// <summary>A copy of the settings as they last were in good order.</summary>
    public static string BackupOf(string path) => Path.ChangeExtension(path, ".backup.json");

    /// <summary>
    /// Reads the settings, or writes the defaults if there are none. A file that can't be understood is kept as
    /// "settings.json.bad", never overwritten, and the backup takes its place.
    /// </summary>
    public static Settings Load(string path, Action<string> log)
    {
        if (File.Exists(path))
        {
            string text = Patiently(() => File.ReadAllText(path));
            try
            {
                Settings s = Parse(text);
                Backup(path, text, log); // it may have been edited by hand
                return s;
            }
            catch (JsonException ex)
            {
                string bad = path + ".bad";
                for (int i = 2; File.Exists(bad); i++) bad = $"{path}.bad{i}";
                File.Move(path, bad);
                Settings? restored = Restore(path, log);
                log($"settings: {ex.Message} {(restored == null ? "Using defaults" : "Restored the backup")}; the old file is {bad}");
                if (restored != null) return restored;
            }
        }
        var defaults = new Settings();
        defaults.Save(path, log);
        return defaults;
    }

    /// <exception cref="JsonException">The text is not settings this version can read.</exception>
    static Settings Parse(string text)
    {
        Settings s = JsonSerializer.Deserialize(text, Json.Default.Settings) ?? throw new JsonException("The file is empty.");
        if (s.Version > CurrentVersion) throw new JsonException($"Version {s.Version} is newer than this OpalShell understands.");
        return s with
        {
            Language = s.Language ?? "", Theme = s.Theme ?? "opal", LightTheme = s.LightTheme ?? "pearl", DarkTheme = s.DarkTheme ?? "opal",
            Screen = s.Screen ?? "main", Shortcut = s.Shortcut ?? new Settings().Shortcut, LauncherShortcut = s.LauncherShortcut ?? "",
            BarScreen = s.BarScreen ?? "main", BarShortcut = s.BarShortcut ?? new Settings().BarShortcut, WidgetShortcut = s.WidgetShortcut ?? new Settings().WidgetShortcut,
            IconPack = s.IconPack ?? IconPackStore.Default, Accent = s.Accent ?? Core.Accent.FromTheme, DateFormat = s.DateFormat ?? "", FirstDay = s.FirstDay ?? "", WeatherUnit = s.WeatherUnit ?? "",
            Adjust = s.Adjust ?? new(),
            Icons = s.Icons ?? new Dictionary<string, string>(),
            Pins = (s.Pins ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).ToList(),
        };
    }

    static Settings? Restore(string path, Action<string> log)
    {
        try
        {
            string text = File.ReadAllText(BackupOf(path));
            Settings s = Parse(text);
            Write(path, text);
            return s;
        }
        catch (FileNotFoundException) { return null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            log($"settings backup: {ex.Message}");
            return null;
        }
    }

    /// <summary>Changes part of the file: anything else edited in it since startup is kept.</summary>
    public static void Change(string path, Func<Settings, Settings> change, Action<string> log) => change(Load(path, log)).Save(path, log);

    void Save(string path, Action<string> log)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string text = JsonSerializer.Serialize(this, Json.Default.Settings);
        Write(path, text);
        Backup(path, text, log); // only now, so one of the two is always whole
    }

    static void Backup(string path, string text, Action<string> log)
    {
        string backup = BackupOf(path);
        try { if (!File.Exists(backup) || File.ReadAllText(backup) != text) Write(backup, text); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log($"settings backup: {ex.Message}"); }
    }

    /// <summary>Replaces the file in one step, once the new text is really on the disk: a power cut leaves the old or the new one.</summary>
    internal static void Write(string path, string text)
    {
        string temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            file.Write(Encoding.UTF8.GetBytes(text));
            file.Flush(flushToDisk: true);
        }
        Patiently(() => { File.Move(temp, path, overwrite: true); return true; });
    }

    /// <summary>Tries again for a moment while the Dock, the Settings window or a virus scanner has the file open.</summary>
    static T Patiently<T>(Func<T> action)
    {
        for (int tries = 1; ; tries++)
        {
            try { return action(); }
            catch (Exception ex) when (tries < 6 && ex is (UnauthorizedAccessException or IOException) and not FileNotFoundException) { Thread.Sleep(20); }
        }
    }
}
