using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace OpalShell.Core;

/// <summary>The user's current choices, saved as they change.</summary>
public sealed class Preferences
{
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

    readonly string file;
    readonly Action<string> log;
    readonly ThemeStore themes;
    readonly Func<bool> windowsIsLight;
    readonly Func<Argb?> windowsAccent;
    Argb? usedAccent; // null for the theme's own
    string lightTheme, darkTheme; // the last of each kind that was used
    readonly Dictionary<string, string> chosenIcons = new(AppVersion.AnyVersion); // app -> file name; kept when the app is updated
    Dictionary<string, string> written = []; // full path -> as written, so "%ProgramFiles%" stays as it is

    /// <summary>For LanguageStore.Load.</summary>
    public string Language { get; private set; } = "";
    public AppFont Font { get; private set; } = AppFont.Find("");
    public string ThemeId { get; private set; }
    /// <summary>The chosen theme, with the user's own adjustments.</summary>
    public Theme Theme { get; private set; }
    public Adjustments Adjustments { get; private set; } = new();
    Theme plainTheme; // without them
    /// <summary>One of the values in Accent, or a color.</summary>
    public string Accent { get; private set; } = Core.Accent.FromTheme;
    /// <summary>The theme follows Windows' light or dark mode.</summary>
    public bool MatchWindows { get; private set; }
    public bool Previews { get; private set; }
    public bool Badges { get; private set; }
    /// <summary>Minimized windows bend into their icon.</summary>
    public bool Genie { get; private set; }
    public bool GenieKeys { get; private set; }
    public bool HideTaskbar { get; private set; }
    public HideWhen Hide { get; private set; }
    /// <summary>In milliseconds.</summary>
    public int ShowDelay { get; private set; }
    public int HideDelay { get; private set; }
    /// <summary>A dock that hides shows itself while the desktop is in use.</summary>
    public bool ShowOnDesktop { get; private set; }
    public bool ShowWithLauncher { get; private set; }
    /// <summary>Somebody has to follow whether the desktop is in use.</summary>
    public bool FollowsDesktop => ShowOnDesktop && Hide != HideWhen.Never;
    public DockPosition Position { get; private set; }
    /// <summary>For Screen.Pick.</summary>
    public string Screen { get; private set; } = "";
    /// <summary>Moves the keyboard to the dock. Null for none.</summary>
    public Shortcut? Shortcut { get; private set; }
    public Shortcut? LauncherShortcut { get; private set; }
    public bool MenuBar { get; private set; }
    /// <summary>OpalShell asks once a day whether there is a newer one.</summary>
    public bool LookForUpdates { get; private set; }
    /// <summary>For Screen.Pick.</summary>
    public string BarScreen { get; private set; } = "";
    public HideWhen BarHide { get; private set; }
    /// <summary>The dock or the menu bar depends on where the windows are. Otherwise nobody has to follow them.</summary>
    public bool HidesForWindows => Hide == HideWhen.Overlapped || MenuBar && BarHide == HideWhen.Overlapped;
    /// <summary>Every item, from left to right.</summary>
    public IReadOnlyList<(BarItem Item, bool On)> BarItems { get; private set; } = [];
    /// <summary>For BarClock.Text.</summary>
    public string DateFormat { get; private set; } = "";
    /// <summary>For CalendarMonth.Create.</summary>
    public DayOfWeek? FirstDay { get; private set; }
    /// <summary>Where the weather is shown for, or null.</summary>
    public WeatherPlace? WeatherPlace { get; private set; }
    /// <summary>Whether it is in Fahrenheit, or null for what the region uses.</summary>
    public bool? Fahrenheit { get; private set; }
    public bool ShowsFahrenheit => Fahrenheit ?? WeatherReport.UsesFahrenheit(RegionInfo.CurrentRegion.TwoLetterISORegionName);
    /// <summary>The status island shows new notifications.</summary>
    public bool BarNotices { get; private set; }
    public bool BarDevices { get; private set; }
    /// <summary>It shows which apps are using the microphone or the camera.</summary>
    public bool BarCapture { get; private set; }
    /// <summary>It shows lyrics, which it asks an internet service for.</summary>
    public bool BarLyrics { get; private set; }
    /// <summary>Moves the keyboard to the menu bar. Null for none.</summary>
    public Shortcut? BarShortcut { get; private set; }
    /// <summary>The desktop widgets show.</summary>
    public bool Widgets { get; private set; }
    /// <summary>They are kept while they don't show.</summary>
    public IReadOnlyList<Card> Cards { get; private set; } = [];
    /// <summary>The calendar files that the agenda shows. Full paths.</summary>
    public IReadOnlyList<string> AgendaFiles { get; private set; } = [];
    public IReadOnlyList<AgendaLink> AgendaLinks { get; private set; } = [];
    /// <summary>Moves the keyboard to the widgets. Null for none.</summary>
    public Shortcut? WidgetShortcut { get; private set; }
    /// <summary>There is a way to open the app launcher. Otherwise nothing of it is loaded.</summary>
    public bool UsesLauncher => LauncherShortcut != null || Pins.Any(PinTarget.IsLauncher);
    public LauncherPins LauncherPins { get; private set; } = LauncherPins.From(null);
    public LauncherLook LauncherLook { get; private set; } = new();
    /// <summary>For IconPackStore.Open.</summary>
    public string IconPack { get; private set; } = "";
    /// <summary>Goes up each time a pack is chosen, even the same one: its images may have changed.</summary>
    public int IconEdition { get; private set; }
    /// <summary>Full paths, without variables.</summary>
    public IReadOnlyList<string> Pins { get; private set; } = [];
    public IReadOnlyList<ThemeEntry> Themes => themes.List();
    /// <summary>One of them, without using it. Null if it can't be read.</summary>
    public Theme? LoadTheme(string id) => themes.TryLoad(id);
    /// <summary>Where the settings, themes and icons are kept.</summary>
    public string Folder { get; }
    string IconFolder => Path.Combine(Folder, "chosen-icons");
    /// <summary>What was in use before the last import, as a profile.</summary>
    public string BackupFile => Path.Combine(Folder, "before-import.json");

    public Preferences(string folder, string bundledThemes, Func<bool> windowsIsLight, Action<string> log, Func<Argb?>? windowsAccent = null)
    {
        (Folder, this.windowsIsLight, this.log, this.windowsAccent) = (folder, windowsIsLight, log, windowsAccent ?? (() => null));
        file = Path.Combine(folder, "settings.json");
        themes = new ThemeStore(bundledThemes, Path.Combine(folder, "themes"), log);
        Reload();
    }

    /// <summary>Reads the settings file again, after another process or the user changed it.</summary>
    [MemberNotNull(nameof(ThemeId), nameof(Theme), nameof(plainTheme), nameof(lightTheme), nameof(darkTheme))]
    public void Reload()
    {
        Settings settings = Settings.Load(file, log);
        chosenIcons.Clear();
        Remember(settings.Pins);
        (Previews, Badges, Hide, HideTaskbar, IconPack) = (settings.Previews, settings.Badges, !settings.AutoHide ? HideWhen.Never : settings.HideOverlapped ? HideWhen.Overlapped : HideWhen.Always, settings.HideTaskbar, settings.IconPack);
        (Language, Screen, Font) = (settings.Language, settings.Screen, AppFont.Find(settings.Font));
        (Shortcut, LauncherShortcut) = (Read(settings.Shortcut), Read(settings.LauncherShortcut));
        (MenuBar, BarScreen, BarItems, BarShortcut) = (settings.MenuBar, settings.BarScreen, Core.BarItems.From(settings.BarItems, Core.BarItems.OffBefore(settings.BarProcessor, settings.BarMemory, settings.BarDrive, settings.BarSpeed)), Read(settings.BarShortcut));
        (LookForUpdates, Genie, GenieKeys) = (settings.LookForUpdates, settings.Genie, settings.GenieKeys);
        (BarNotices, BarDevices, BarCapture, BarLyrics) = (settings.BarNotices, settings.BarDevices, settings.BarCapture, settings.BarLyrics);
        (WeatherPlace, Fahrenheit) = (WeatherPlace.Clean(settings.WeatherPlace), settings.WeatherUnit switch { "fahrenheit" => true, "celsius" => false, _ => null });
        (Widgets, Cards, AgendaFiles, WidgetShortcut) = (settings.Widgets, Card.From(settings.Cards), Agenda.Files(settings.AgendaFiles), Read(settings.WidgetShortcut));
        AgendaLinks = Agenda.Links(settings.AgendaLinks);
        (ShowOnDesktop, ShowWithLauncher) = (settings.ShowOnDesktop, settings.ShowWithLauncher);
        (ShowDelay, HideDelay, DateFormat, FirstDay) = (Limited(settings.ShowDelay), Limited(settings.HideDelay), BarClock.Clean(settings.DateFormat), CalendarMonth.FirstDay(settings.FirstDay));
        LauncherPins = LauncherPins.From(settings.LauncherPins ?? settings.LauncherFolders);
        LauncherLook = new LauncherLook(settings.LauncherColumns, settings.LauncherRowSpace, settings.LauncherNames).Limited();
        Shortcut? Read(string text)
        {
            if (!Core.Shortcut.TryParse(text, out Shortcut? shortcut) && text != "") log($"settings: {text} can't be used as a shortcut");
            return shortcut;
        }
        BarHide = Enum.TryParse(settings.BarHide, true, out HideWhen when) && Enum.IsDefined(when) ? when : HideWhen.Never;
        Position = Enum.TryParse(settings.Position, true, out DockPosition position) && Enum.IsDefined(position) ? position : DockPosition.Bottom;
        foreach (var (app, name) in settings.Icons)
            if (Path.GetFileName(name) is { Length: > 0 } inside) chosenIcons[Environment.ExpandEnvironmentVariables(app)] = inside; // never outside the folder
        ThemeId = settings.Theme;
        (Adjustments, Accent) = (settings.Adjust, Core.Accent.Clean(settings.Accent));
        Dress(themes.TryLoad(ThemeId) ?? new Theme());
        (MatchWindows, lightTheme, darkTheme) = (settings.MatchWindows, settings.LightTheme, settings.DarkTheme);
        FollowWindows();
    }

    public void SavePins(IEnumerable<string> pins)
    {
        Pins = pins.ToList();
        Save(s => s with { Pins = Written.ToList() });
    }

    /// <summary>Switches theme and stops matching Windows. The theme's file is read again even if it is the current one.</summary>
    public bool UseTheme(string id)
    {
        if (themes.TryLoad(id) is not { } theme) return false;
        Choose(id, theme);
        Save(WithTheme);
        return true;
    }

    /// <summary>Turning it off keeps the theme that is showing.</summary>
    public void SetMatchWindows(bool on)
    {
        MatchWindows = on;
        FollowWindows();
        Save(WithTheme);
    }

    /// <summary>Call when Windows may have changed between light and dark, or its accent color.</summary>
    /// <returns>True when the theme changed.</returns>
    public bool FollowWindows()
    {
        string id = !MatchWindows ? ThemeId : windowsIsLight() ? lightTheme : darkTheme;
        if (!Same.Equals(id, ThemeId) && themes.TryLoad(id) is { } theme) ThemeId = id;
        else if (Accent == Core.Accent.FromWindows && windowsAccent() != usedAccent) theme = plainTheme;
        else return false;
        Dress(theme);
        return true;
    }

    [MemberNotNull(nameof(Theme), nameof(plainTheme))]
    void Dress(Theme theme)
    {
        usedAccent = Accent == Core.Accent.FromWindows ? windowsAccent() : Core.Accent.Color(Accent);
        Theme = Adjustments.Apply(plainTheme = theme);
        if (usedAccent is { } accent) Theme = Theme.WithAccent(accent);
    }

    /// <param name="accent">One of the values in Accent, or a color.</param>
    public void SetAccent(string accent)
    {
        Accent = Core.Accent.Clean(accent);
        Dress(plainTheme);
        Save(s => s with { Accent = Accent });
    }

    /// <summary>Uses a value without saving it, while it is being chosen.</summary>
    public void TryOut(Adjustable measure, double value)
    {
        Adjustments = Adjustments.With(measure, value);
        Dress(plainTheme);
    }

    public void SetAdjustments(Adjustments adjustments)
    {
        Adjustments = adjustments;
        Dress(plainTheme);
        Save(s => s with { Adjust = adjustments });
    }

    void Choose(string id, Theme theme)
    {
        (ThemeId, MatchWindows) = (id, false);
        Dress(theme);
        if (theme.IsDark) darkTheme = id; else lightTheme = id;
    }

    Settings WithTheme(Settings s) => s with { Theme = ThemeId, MatchWindows = MatchWindows, LightTheme = lightTheme, DarkTheme = darkTheme };

    /// <param name="id">Or "" to follow Windows.</param>
    public void SetLanguage(string id)
    {
        Language = id;
        Save(s => s with { Language = id });
    }

    public void SetFont(AppFont font)
    {
        Font = font;
        Save(s => s with { Font = font.Id });
    }

    /// <param name="id">Or "" for apps' own icons.</param>
    public void SetIconPack(string id)
    {
        IconPack = id;
        IconEdition++;
        Save(s => s with { IconPack = id });
    }

    /// <summary>The picture the user chose for this app, or null.</summary>
    public string? ChosenIcon(string app) => chosenIcons.TryGetValue(app, out string? name) ? Path.Combine(IconFolder, name) : null;

    /// <summary>Copies a picture into the settings folder, so it stays if the original is moved. Any thread may call it.</summary>
    /// <returns>The name to give to <see cref="ChooseIcon"/>.</returns>
    public string CopyIcon(string path)
    {
        byte[] picture = File.ReadAllBytes(path);
        string name = Convert.ToHexString(SHA256.HashData(picture))[..16].ToLowerInvariant() + Path.GetExtension(path).ToLowerInvariant();
        Directory.CreateDirectory(IconFolder);
        File.WriteAllBytes(Path.Combine(IconFolder, name), picture);
        return name;
    }

    /// <param name="app">Every target that stands for the app.</param>
    /// <param name="name">From <see cref="CopyIcon"/>, or null to go back to the original icon.</param>
    public void ChooseIcon(IReadOnlyCollection<string> app, string? name)
    {
        List<string> old = app.Select(a => chosenIcons.GetValueOrDefault(a)).OfType<string>().ToList();
        foreach (string a in app)
            if (name == null) chosenIcons.Remove(a); else chosenIcons[a] = name;
        Save(s =>
        {
            var icons = s.Icons.Where(i => !app.Contains(Environment.ExpandEnvironmentVariables(i.Key), AppVersion.AnyVersion)).ToDictionary();
            if (name != null) foreach (string a in app) icons[a] = name;
            return s with { Icons = icons };
        });
        foreach (string unused in old.Except(chosenIcons.Values, Same))
            try { File.Delete(Path.Combine(IconFolder, unused)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log($"old icon {unused}: {ex.Message}"); }
    }

    public void SetPreviews(bool on)
    {
        Previews = on;
        Save(s => s with { Previews = on });
    }

    public void SetPosition(DockPosition position)
    {
        Position = position;
        Save(s => s with { Position = position.ToString().ToLowerInvariant() });
    }

    public void SetScreen(string choice)
    {
        Screen = choice;
        Save(s => s with { Screen = choice });
    }

    public void SetShortcut(Shortcut? shortcut)
    {
        Shortcut = shortcut;
        Save(s => s with { Shortcut = shortcut?.ToString() ?? "" });
    }

    public void SetLauncherShortcut(Shortcut? shortcut)
    {
        LauncherShortcut = shortcut;
        Save(s => s with { LauncherShortcut = shortcut?.ToString() ?? "" });
    }

    public void SetMenuBar(bool on)
    {
        MenuBar = on;
        Save(s => s with { MenuBar = on });
    }

    public void SetBarScreen(string choice)
    {
        BarScreen = choice;
        Save(s => s with { BarScreen = choice });
    }

    public void SetBarHide(HideWhen when)
    {
        BarHide = when;
        Save(s => s with { BarHide = when.ToString().ToLowerInvariant() });
    }

    public void SetBarItems(IReadOnlyList<(BarItem Item, bool On)> items)
    {
        BarItems = items;
        Save(s => s with { BarItems = Core.BarItems.Write(items) });
    }

    public void SetLookForUpdates(bool on)
    {
        LookForUpdates = on;
        Save(s => s with { LookForUpdates = on });
    }

    public void SetBarNotices(bool on)
    {
        BarNotices = on;
        Save(s => s with { BarNotices = on });
    }

    public void SetBarDevices(bool on)
    {
        BarDevices = on;
        Save(s => s with { BarDevices = on });
    }

    public void SetBarCapture(bool on)
    {
        BarCapture = on;
        Save(s => s with { BarCapture = on });
    }

    public void SetBarLyrics(bool on)
    {
        BarLyrics = on;
        Save(s => s with { BarLyrics = on });
    }

    public void SetBarShortcut(Shortcut? shortcut)
    {
        BarShortcut = shortcut;
        Save(s => s with { BarShortcut = shortcut?.ToString() ?? "" });
    }

    public void SetWidgets(bool on)
    {
        Widgets = on;
        Save(s => s with { Widgets = on });
    }

    public void SetAgendaFiles(IEnumerable<string> files)
    {
        AgendaFiles = Agenda.Files(files);
        Save(s => s with { AgendaFiles = AgendaFiles });
    }

    public void SetAgendaLinks(IEnumerable<AgendaLink> links)
    {
        AgendaLinks = Agenda.Links(links);
        Save(s => s with { AgendaLinks = AgendaLinks });
    }

    public void SetCards(IReadOnlyList<Card> cards)
    {
        Cards = cards;
        Save(s => s with { Cards = Card.Write(cards) });
    }

    public void SetWidgetShortcut(Shortcut? shortcut)
    {
        WidgetShortcut = shortcut;
        Save(s => s with { WidgetShortcut = shortcut?.ToString() ?? "" });
    }

    public void SetLauncherPins(LauncherPins pins)
    {
        LauncherPins = pins;
        Save(s => s with { LauncherPins = pins.List, LauncherFolders = null });
    }

    public void SetLauncherLook(LauncherLook look)
    {
        LauncherLook = look = look.Limited();
        Save(s => s with { LauncherColumns = look.Columns, LauncherRowSpace = look.RowSpace, LauncherNames = look.Names });
    }

    public void SetHideTaskbar(bool on)
    {
        HideTaskbar = on;
        Save(s => s with { HideTaskbar = on });
    }

    public void SetGenie(bool on)
    {
        Genie = on;
        Save(s => s with { Genie = on });
    }

    public void SetGenieKeys(bool on)
    {
        GenieKeys = on;
        Save(s => s with { GenieKeys = on });
    }

    public void SetBadges(bool on)
    {
        Badges = on;
        Save(s => s with { Badges = on });
    }

    public void SetHide(HideWhen when)
    {
        Hide = when;
        Save(s => s with { AutoHide = when != HideWhen.Never, HideOverlapped = when == HideWhen.Overlapped });
    }

    public void SetShowOnDesktop(bool on)
    {
        ShowOnDesktop = on;
        Save(s => s with { ShowOnDesktop = on });
    }

    public void SetShowWithLauncher(bool on)
    {
        ShowWithLauncher = on;
        Save(s => s with { ShowWithLauncher = on });
    }

    static int Limited(int delay) => Math.Clamp(delay, 0, Settings.LongestDelay);

    public void SetDelays(int show, int hide)
    {
        (ShowDelay, HideDelay) = (Limited(show), Limited(hide));
        Save(s => s with { ShowDelay = ShowDelay, HideDelay = HideDelay });
    }

    /// <param name="format">Or "" for the region's own.</param>
    public void SetDateFormat(string format)
    {
        DateFormat = BarClock.Clean(format);
        Save(s => s with { DateFormat = DateFormat });
    }

    /// <param name="day">Or null for the region's own.</param>
    public void SetFirstDay(DayOfWeek? day)
    {
        FirstDay = day;
        Save(s => s with { FirstDay = day?.ToString().ToLowerInvariant() ?? "" });
    }

    /// <param name="bar">Also show it in the menu bar if it was off there until now.</param>
    public void SetWeatherPlace(WeatherPlace place, bool bar = true)
    {
        WeatherPlace = WeatherPlace.Clean(place);
        if (bar) BarItems = Core.BarItems.Set(BarItems, BarItem.Weather, true);
        Save(s => s with { WeatherPlace = WeatherPlace, BarItems = Core.BarItems.Write(BarItems) });
    }

    /// <param name="fahrenheit">Or null for what the region uses.</param>
    public void SetFahrenheit(bool? fahrenheit)
    {
        Fahrenheit = fahrenheit;
        Save(s => s with { WeatherUnit = fahrenheit switch { true => "fahrenheit", false => "celsius", _ => "" } });
    }

    public void Export(string path) => File.WriteAllText(path, Profile.Create(Written, Theme).ToJson());

    /// <summary>The profile's pins that can be used on this PC, and those that can't.</summary>
    /// <param name="own">It is this PC's own backup, so files are allowed too.</param>
    public static (IReadOnlyList<string> Usable, IReadOnlyList<string> Skipped) Check(Profile profile, bool own = false)
    {
        var usable = profile.Pins.Select(p => Profile.Allowed(p) ? Current(p) : p).ToLookup(p => 
            Profile.Allowed(p) ? !Profile.IsLocal(p) || Path.Exists(Environment.ExpandEnvironmentVariables(p))
            : own && !string.IsNullOrWhiteSpace(p) && Profile.IsLocal(p) && File.Exists(Environment.ExpandEnvironmentVariables(p)));
        return (usable[true].ToList(), usable[false].ToList());
    }

    /// <summary>Whether a file is the backup made by the last import.</summary>
    public bool IsBackup(string path) => Same.Equals(Path.GetFullPath(path), Path.GetFullPath(BackupFile));

    /// <summary>Replaces the pins and theme, after saving the current ones to <see cref="BackupFile"/>.</summary>
    public void Import(Profile profile, bool own = false)
    {
        Export(BackupFile);
        (Adjustments, Accent) = (new(), Core.Accent.FromTheme); // the profile's theme has its sender's
        string id = themes.Add(profile.Theme!);
        Remember(Check(profile, own).Usable);
        Choose(id, profile.Theme!);
        Save(s => WithTheme(s) with { Adjust = Adjustments, Accent = Accent, Pins = Written.ToList() });
    }

    IEnumerable<string> Written => Pins.Select(p => written.GetValueOrDefault(p, p));

    /// <summary>The pin, or where its program has moved to.</summary>
    static string Current(string pin) => AppVersion.Find(Environment.ExpandEnvironmentVariables(pin)) ?? pin;

    void Remember(IEnumerable<string> pins)
    {
        pins = pins.Select(Current);
        written = pins.DistinctBy(Environment.ExpandEnvironmentVariables, Same).ToDictionary(Environment.ExpandEnvironmentVariables, Same);
        Pins = written.Keys.ToList();
    }

    void Save(Func<Settings, Settings> change) => Settings.Change(file, change, log);
}
