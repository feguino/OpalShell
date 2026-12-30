using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The docks, one for each chosen screen, and what they share. There is always at least one.</summary>
sealed class DockGroup : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly Preferences preferences;
    readonly AppIcons icons;
    readonly List<DockWindow> docks = [];
    readonly WindowWatcher watcher = new();
    MoveWatch? moves; // only while the docks or the menu bar hide for windows
    readonly DispatcherQueueTimer look; // keeps a window that is being moved from being looked at all the time
    readonly TaskbarHider taskbar;
    readonly DispatcherQueueTimer soon; // waits until the windows have stopped changing
    (Argb Back, Argb Text, Argb Highlight)? contrast = HighContrast.Colours;
    (Theme Plain, Theme Shown)? theme;
    const int DockShortcut = 1, LauncherShortcut = 2, BarShortcut = 3, WidgetShortcut = 4;
    readonly Dictionary<int, (nint Hwnd, Shortcut? Shortcut)> shortcuts = []; // registered now
    MenuBar? menuBar; // only while it is turned on
    CardGroup? cards; // only while there are widgets to show
    AppLauncher? launcher; // only while there is a way to open it
    UpdateCheck? updates; // only while the user wants it
    Genie? genie; // only while it is turned on
    nint listening; // the dock that hears of titles and attention, or 0
    readonly HashSet<nint> attention = []; // windows that asked for it
    bool refreshing, refreshAgain, updating, disposed;
    bool desktop; // it is in use. Followed only while that matters

    public ShellWorker Shell { get; } = new(Log.Error);

    public LanguageStore Languages { get; }
    string language; // the choice that is in use
    AppFont font;

    /// <param name="languages">Its choice is in use already.</param>
    public DockGroup(Preferences preferences, AppIcons icons, LanguageStore languages)
    {
        (this.preferences, this.icons, Languages, language, font) = (preferences, icons, languages, preferences.Language, preferences.Font);
        Menus.Look = () => Theme;
        taskbar = new TaskbarHider(queue);
        soon = queue.CreateTimer();
        soon.Interval = TimeSpan.FromMilliseconds(100);
        soon.IsRepeating = false;
        soon.Tick += (_, _) => Log.Guard(Refresh);
        look = queue.CreateTimer();
        look.Interval = TimeSpan.FromMilliseconds(200);
        look.IsRepeating = false;
        look.Tick += (_, _) => Log.Guard(Look);
        watcher.Changed += LookSoon;
        watcher.Changed += soon.Start; // starts again while events keep coming
        watcher.Changed += taskbar.KeepHidden;
        watcher.Changed += () => menuBar?.WindowsChanged();
        watcher.Gone += () => menuBar?.WindowsChanged(); // a program in the tray may have ended
        Place();
        if (docks.Count == 0) throw new InvalidOperationException("Windows reports no screens.");
    }

    /// <summary>The user's theme, in Windows' own colors while a contrast theme is on.</summary>
    public Theme Theme
    {
        get
        {
            Theme plain = preferences.Theme;
            if (contrast is not { } c) return plain;
            if (!ReferenceEquals(theme?.Plain, plain)) theme = (plain, plain.WithContrast(c.Back, c.Text, c.Highlight));
            return theme!.Value.Shown;
        }
    }

    // ---------- screens ----------

    /// <summary>Follows a change of the screens, or of the choice between them.</summary>
    public void Update()
    {
        if (updating) return; // every dock hears of the same change
        updating = true;
        queue.TryEnqueue(() =>
        {
            updating = false;
            if (!disposed) Log.Guard(Place);
        });
    }

    void Place()
    {
        List<Screen> wanted = Screen.Pick(Screens.List(), preferences.Screen).ToList();
        if (wanted.Count == 0) return; // for a moment, while screens are being switched
        var spare = new Queue<DockWindow>(docks.Where(d => wanted.All(s => s.Id != d.Screen.Id)));
        bool added = false;
        foreach (Screen screen in wanted)
        {
            if ((docks.Find(d => d.Screen.Id == screen.Id) ?? (spare.TryDequeue(out var moved) ? moved : null)) is { } dock) dock.MoveTo(screen);
            else { docks.Add(new DockWindow(this, preferences, icons, screen)); added = true; }
        }
        foreach (DockWindow dock in spare)
        {
            docks.Remove(dock); // first, so closing it doesn't quit
            dock.Close();
        }
        if (added) Refresh();
        Log.Guard(FollowMoves);
        ListenForShortcuts();
        ListenForBadges();
        HideTaskbar();
        FollowLauncher();
        FollowUpdates();
        Log.Guard(FollowGenie);
        if (menuBar == null && preferences.MenuBar) queue.TryEnqueue(DispatcherQueuePriority.Low, FollowMenuBar); // the Dock is drawn first
        else FollowMenuBar();
        if (cards == null) queue.TryEnqueue(DispatcherQueuePriority.Low, FollowCards); else FollowCards();
    }

    // ---------- windows over the docks and the menu bar ----------

    /// <summary>Follows the settings. Call it after a change.</summary>
    public void FollowMoves()
    {
        if (preferences.HidesForWindows) moves ??= new MoveWatch(LookSoon);
        else
        {
            moves?.Dispose();
            moves = null;
        }
        if (!preferences.FollowsDesktop) desktop = false;
        if (Looks) LookSoon(); else look.Stop();
    }

    bool Looks => moves != null || preferences.FollowsDesktop;

    /// <summary>A window may have come over a dock or the menu bar, or left it, or the desktop may be in use. However often this is called, the windows are looked at five times a second at most.</summary>
    public void LookSoon()
    {
        if (Looks && !disposed && !look.IsRunning) look.Start();
    }

    void Look()
    {
        if (disposed) return;
        if (preferences.FollowsDesktop && AppWindows.DesktopInUse(desktop) is var now && now != desktop)
        {
            desktop = now;
            ForEach(d => d.FollowWanted());
        }
        if (moves == null) return;
        List<Box> windows = AppWindows.Places();
        ForEach(d => d.SeeWindows(windows));
        menuBar?.SeeWindows(windows);
    }

    /// <summary>The docks show themselves, although they may hide: the desktop is in use or the launcher is open.</summary>
    public bool Wanted => desktop || preferences.ShowWithLauncher && launcher is { IsOpen: true };

    // ---------- menu bar ----------

    /// <summary>Shows the menu bar, removes it, or follows a change of its settings.</summary>
    public void FollowMenuBar()
    {
        if (disposed) return;
        bool had = menuBar != null;
        Log.Guard(FollowMoves);
        if (preferences.MenuBar) Log.Guard(() => (menuBar ??= new MenuBar(this, preferences, icons)).Follow());
        else
        {
            menuBar?.Dispose();
            menuBar = null;
        }
        if (had == (menuBar != null)) return;
        ListenForShortcuts();
        if (menuBar != null) Refresh(); // it needs to know the app in use
    }

    // ---------- what is playing ----------

    MediaStatus? media; // only while somebody uses it
    readonly Dictionary<object, int> mediaUsers = []; // and how large they need the cover

    /// <summary>What is playing, for the status island and the widgets together. Call it again if the size changes, and LeaveMedia in the end.</summary>
    /// <param name="cover">Its size, in pixels. The largest one is made for everybody.</param>
    public MediaStatus UseMedia(object user, int cover)
    {
        mediaUsers[user] = cover;
        media ??= new MediaStatus();
        media.Fit(mediaUsers.Values.Max());
        return media;
    }

    public void LeaveMedia(object user)
    {
        if (!mediaUsers.Remove(user) || mediaUsers.Count > 0) return; // a cover that is too large does no harm
        media?.Dispose();
        media = null;
    }

    // ---------- the weather ----------

    WeatherStatus? weather; // only while somebody shows it
    readonly HashSet<object> weatherUsers = [];

    /// <summary>The weather, for the menu bar and the widgets together, so that it is asked for once. Call it again to follow the settings, and LeaveWeather in the end.</summary>
    public WeatherStatus UseWeather(object user)
    {
        weatherUsers.Add(user);
        weather ??= new WeatherStatus();
        weather.Follow(preferences.WeatherPlace);
        return weather;
    }

    public void LeaveWeather(object user)
    {
        if (!weatherUsers.Remove(user) || weatherUsers.Count > 0) return;
        weather?.Dispose();
        weather = null;
    }

    // ---------- widgets on the desktop ----------

    /// <summary>Shows the widgets, removes them, or follows a change of the settings, the theme or the screens.</summary>
    public void FollowCards()
    {
        if (disposed) return;
        bool had = cards != null;
        if (preferences.Widgets && preferences.Cards.Count > 0) Log.Guard(() => (cards ??= new CardGroup(this, preferences)).Follow());
        else
        {
            cards?.Dispose();
            cards = null;
        }
        if (had != (cards != null)) ListenForShortcuts();
    }

    public void ShowCards(bool on)
    {
        preferences.SetWidgets(on);
        queue.TryEnqueue(FollowCards); // not in the middle of a card's own message
    }

    /// <summary>Adds a widget, and shows them all if they were hidden.</summary>
    /// <param name="screen">Null for the one in use.</param>
    public void AddCard(CardKind kind, Screen? screen = null)
    {
        if (CardGroup.Add(preferences, kind, screen ?? ScreenInUse)) ShowCards(true);
        else Dialogs.Error(docks[0].Handle, Words.Of("widget.full"));
    }

    /// <summary>Opens the Settings window.</summary>
    /// <param name="at">Where it starts: one of the arguments of SettingsProcess.</param>
    public void OpenSettings(string? at = null) => SettingsProcess.Open(preferences.Folder, at);

    // ---------- minimizing ----------

    void FollowGenie()
    {
        if (preferences.Genie) { (genie ??= new Genie(IconsSoon)).HearKeys(preferences.GenieKeys); return; }
        genie?.Dispose();
        genie = null;
    }

    /// <summary>Minimizes a window, into its icon if the user wants that.</summary>
    public void Minimize(nint window)
    {
        if (genie != null) genie.Minimize(window, IconsOf(window)); else WindowCommands.Minimize(window);
    }

    /// <summary>Brings a window to the front.</summary>
    public void Activate(nint window)
    {
        if (genie != null && IsIconic(window)) { genie.Restore(window, IconsOf(window)); return; }
        if (IsIconic(window)) WindowCommands.Restore(window);
        SetForegroundWindow(window);
    }

    List<GenieIcon> IconsOf(nint window) => docks.Select(d => d.IconOf(window)).OfType<GenieIcon>().ToList();

    /// <summary>The same for another thread.</summary>
    Task<List<GenieIcon>> IconsSoon(nint window)
    {
        var icons = new TaskCompletionSource<List<GenieIcon>>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.TryEnqueue(() => { try { icons.SetResult(disposed ? [] : IconsOf(window)); } catch (Exception ex) { icons.SetException(ex); } })) icons.SetResult([]);
        return icons.Task;
    }

    // ---------- new versions ----------

    /// <summary>A newer OpalShell than this one, or null.</summary>
    public Version? NewVersion => updates?.Found;

    void FollowUpdates()
    {
        if (preferences.LookForUpdates) { updates ??= new UpdateCheck(); return; }
        updates?.Dispose();
        updates = null;
    }

    // ---------- Windows taskbar ----------

    /// <summary>Follows the setting. Call it after a change.</summary>
    public void HideTaskbar() => Log.Guard(() => taskbar.Set(preferences.HideTaskbar));

    public void GuardReady(int id) => taskbar.GuardReady(id);

    public void ExplorerRestarted() => taskbar.ExplorerRestarted();

    /// <summary>The user is signing out. Windows would remember the hidden taskbar otherwise.</summary>
    public void SigningOut() => taskbar.Dispose();

    // ---------- badges ----------

    /// <summary>Call it after the setting has changed.</summary>
    public void ListenForBadges()
    {
        nint wanted = preferences.Badges && docks.Count > 0 ? docks[0].Handle : 0;
        if (wanted != listening)
        {
            if (listening != 0) ShellEvents.Stop(listening);
            listening = wanted;
            if (wanted == 0) attention.Clear();
            else if (!ShellEvents.Listen(wanted)) Log.Write("Windows will not report window titles and attention");
        }
        ForEach(d => d.UpdateBadges());
    }

    public bool WantsAttention(nint window) => attention.Contains(window);

    public void HearShell(int what, nint window)
    {
        if (what == ShellEvents.Attention && (window == GetForegroundWindow() || !attention.Add(window))) return;
        if (what is ShellEvents.Attention or ShellEvents.TitleChanged) ForEach(d => d.UpdateBadges());
    }

    // ---------- shortcuts ----------

    void ListenForShortcuts()
    {
        Listen(DockShortcut, preferences.Shortcut);
        Listen(LauncherShortcut, preferences.LauncherShortcut);
        Listen(BarShortcut, menuBar != null ? preferences.BarShortcut : null);
        Listen(WidgetShortcut, cards != null ? preferences.WidgetShortcut : null);
    }

    void Listen(int id, Shortcut? wanted)
    {
        bool registered = shortcuts.TryGetValue(id, out var now);
        if (docks.Count == 0 || registered && now == (docks[0].Handle, wanted)) return;
        if (registered) Hotkey.Unregister(now.Hwnd, id);
        shortcuts.Remove(id);
        if (wanted is not { } s) return;
        if (Hotkey.Register(docks[0].Handle, id, s)) shortcuts[id] = (docks[0].Handle, s);
        else Log.Write($"another app uses the shortcut {s}");
    }

    public void ShortcutPressed(int id)
    {
        if (id == LauncherShortcut) OpenLauncher(ScreenInUse); else if (id == BarShortcut) menuBar?.UseKeys(ScreenInUse); else if (id == WidgetShortcut) cards?.ToggleKeys(ScreenInUse); else UseKeys();
    }

    // ---------- app launcher ----------

    /// <summary>Starts or stops the launcher. Call it after a change of the pins or the shortcut.</summary>
    public void FollowLauncher()
    {
        if (disposed || docks.Count == 0) return;
        if (preferences.UsesLauncher)
        {
            if (launcher != null) return;
            launcher = new AppLauncher(this, preferences, GetDpiForWindow(docks[0].Handle) / 96.0);
            launcher.Toggled += () => { if (!disposed) ForEach(d => d.FollowWanted()); };
        }
        else
        {
            launcher?.Dispose();
            launcher = null;
        }
    }

    /// <summary>Opens the launcher on a screen, or closes it if it is open.</summary>
    public void OpenLauncher(Screen screen) => launcher?.Toggle(screen);

    /// <summary>The one with the window that is in use.</summary>
    Screen ScreenInUse
    {
        get
        {
            var info = new MONITORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfoW(MonitorFromWindow(GetForegroundWindow(), 2), ref info);
            return Screens.List().FirstOrDefault(s => (s.Area.X, s.Area.Y) == (info.Monitor.Left, info.Monitor.Top)) ?? docks[0].Screen;
        }
    }

    public void Open(InstalledApp app) => Run(app.Name, () => Platform.Launcher.Open(app.Target));

    public void OpenAsAdministrator(InstalledApp app) => Run(app.Name, () => Platform.Launcher.RunAsAdministrator(app.Target));

    public void ShowInFolder(InstalledApp app) => Run(app.Name, () => Platform.Launcher.ShowInFolder(app.File!));

    /// <summary>Does something slow in the background, and tells the user if it fails.</summary>
    public void Run(string what, Action action)
    {
        if (docks.Count > 0) docks[0].Start(what, action);
    }

    public bool IsPinned(InstalledApp app) => docks.Count > 0 && docks[0].HasPin(app);

    /// <summary>Pins an app, or unpins it, on every dock.</summary>
    public void SetPin(InstalledApp app, bool pinned)
    {
        if (docks.Count > 0) docks[0].SetPin(app, pinned);
    }

    /// <summary>The user has chosen another icon for these.</summary>
    public void ReloadIcons(IReadOnlyList<string> targets)
    {
        ForEach(d => d.ReloadIcons(targets));
        launcher?.ReloadIcons(targets);
        menuBar?.ReloadIcons(targets);
    }

    // ---------- keyboard: the dock ----------

    /// <summary>Goes to the dock on the screen in use, or back if it is there already.</summary>
    public void UseKeys()
    {
        nint screen = MonitorFromWindow(GetForegroundWindow(), 2);
        DockWindow dock = docks.Find(d => MonitorFromWindow(d.Handle, 2) == screen) ?? docks[0];
        if (dock.Focused != null) dock.LeaveKeys(true); else dock.UseKeys();
    }

    // ---------- shared by all docks ----------

    /// <summary>Reads the open windows again, for every dock.</summary>
    public void Refresh()
    {
        if (disposed) return;
        if (refreshing) { refreshAgain = true; return; }
        refreshing = true;
        Shell.Run(() =>
        {
            List<AppWindow>? windows = null;
            try { windows = AppWindows.List(); }
            finally { queue.TryEnqueue(() => Refreshed(windows)); }
        });
    }

    void Refreshed(List<AppWindow>? windows)
    {
        refreshing = false;
        if (disposed) return;
        attention.Remove(GetForegroundWindow()); // it has been looked at
        attention.RemoveWhere(w => !IsWindow(w));
        if (windows != null) ForEach(d => d.ShowWindows(windows));
        genie?.Tidy();
        if (windows != null) Log.Guard(() => menuBar?.ShowWindows(windows));
        if (refreshAgain) { refreshAgain = false; Refresh(); }
    }

    public void ForEach(Action<DockWindow> action)
    {
        foreach (DockWindow dock in docks.ToList()) Log.Guard(() => action(dock));
    }

    public void Others(DockWindow self, Action<DockWindow> action) => ForEach(d => { if (d != self) action(d); });

    /// <summary>The Settings window has changed the file.</summary>
    public void Reload()
    {
        preferences.Reload();
        if (preferences.Font != font) UseFont(font = preferences.Font); // before everything is drawn again
        if (preferences.Language != language) FollowLanguage();
        Place();
    }

    /// <summary>For everything drawn from now on.</summary>
    public static void UseFont(AppFont font)
    {
        if (!TextFont.Use(font, Path.Combine(AppContext.BaseDirectory, "fonts"))) Log.Write($"the font {font.Id} isn't there");
    }

    /// <summary>Uses the chosen language. Its file is read again even if it is the current one, for those who are writing it.</summary>
    public void FollowLanguage()
    {
        language = preferences.Language;
        Words.Current = Languages.Load(language);
        ForEach(d => d.UseLanguage());
        FollowMenuBar();
        FollowCards();
    }

    /// <summary>Windows' colors, its accent color or its light or dark mode may have changed.</summary>
    public void FollowWindows()
    {
        var colours = HighContrast.Colours;
        bool matched = preferences.FollowWindows();
        if (!matched && colours == contrast) return;
        (contrast, theme) = (colours, null);
        ForEach(d => d.UsePreferences());
        FollowMenuBar();
        FollowCards();
        if (matched) Log.Write($"theme {preferences.ThemeId}, following Windows");
    }

    /// <summary>Shows a slider's value before it is saved.</summary>
    public void TryOut(Adjustable measure, double value)
    {
        if (!Enum.IsDefined(measure)) return;
        preferences.TryOut(measure, value);
        if (measure is Adjustable.BarTransparency or Adjustable.BarItemSize or Adjustable.BarItemSpace) menuBar?.PlaceSoon(trial: true); else ForEach(d => d.TryValue(measure));
    }

    /// <summary>A window has gone. Unless that was only its screen, OpalShell quits.</summary>
    public void Closed(DockWindow dock)
    {
        if (disposed || !docks.Contains(dock)) return;
        Dispose();
        PostQuitMessage(0);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        soon.Stop();
        look.Stop();
        moves?.Dispose();
        watcher.Dispose();
        taskbar.Dispose();
        launcher?.Dispose();
        updates?.Dispose();
        genie?.Dispose();
        Log.Guard(() => menuBar?.Dispose());
        Log.Guard(() => cards?.Dispose());
        SettingsProcess.Close();
        foreach (DockWindow dock in docks) dock.Close();
        Shell.Dispose();
    }
}
