using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// The menu bar: one window for each chosen screen, and what they show. It exists only while the bar is turned on, and
/// each part of it only while that item is.
/// </summary>
sealed class MenuBar : IDisposable
{
    const string AppKey = "app", ArrowKey = "arrow", KeyboardKey = "keyboard", NetworkKey = "network", SoundKey = "sound", BatteryKey = "battery", ClockKey = "clock", TrayPrefix = "tray:";
    const string Notifications = "ms-actioncenter:";
    const string KeyboardSettings = "ms-settings:regionlanguage";
    const int MostTrayIcons = 12; // on the bar itself

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly DockGroup docks;
    readonly Preferences preferences;
    readonly AppIcons icons;
    readonly List<BarWindow> bars = [];
    PanelWindow? panel;
    bool placing, drawing;
    volatile bool disposed;

    // The active app.
    nint active;
    string? activeTarget;
    IReadOnlyList<AppWindow> windows = []; // front-most first
    BarWindow? leaving; // its menu has just closed or minimised the window that had the keyboard
    readonly Dictionary<string, (string Name, IconImage? Image)> apps = new(StringComparer.OrdinalIgnoreCase); // those that have been active
    readonly HashSet<string> asked = new(StringComparer.OrdinalIgnoreCase);
    IconStyle style;

    // The others. Each is null while its item is off.
    DispatcherQueueTimer? clock;
    ShellWorker? worker; // for the network and the sound
    Network? network;
    NetworkState networkState;
    bool sound, soundPending, networkPending;
    Volume? volume; // belongs to the worker
    VolumeState volumeState;
    Battery? battery;
    BatteryState? batteryState;
    TrayHost? tray;
    int traySize;
    IReadOnlyList<KeyboardLayout> keyboards = []; // the user's
    IReadOnlyList<string> keyboardCodes = [];
    nint keyboard; // the one in use
    IReadOnlyList<TrayPicture> trayIcons = [];

    public MenuBar(DockGroup docks, Preferences preferences, AppIcons icons) => (this.docks, this.preferences, this.icons) = (docks, preferences, icons);

    bool IsOn(BarItem item) => preferences.BarItems.Any(i => i.Item == item && i.On);

    /// <summary>Follows the settings, the theme and the screens.</summary>
    public void Follow()
    {
        IReadOnlyList<Screen> wanted = Screen.Pick(Screens.List(), preferences.BarScreen);
        if (disposed || wanted.Count == 0) return; // for a moment, while screens are being switched
        foreach (BarWindow gone in bars.Where(b => wanted.All(s => s.Id != b.Screen.Id)).ToList())
        {
            ClosePanel();
            bars.Remove(gone);
            gone.Close();
        }
        foreach (Screen screen in wanted)
        {
            BarWindow? bar = bars.Find(b => b.Screen.Id == screen.Id);
            if (bar == null) bars.Add(bar = new BarWindow(this, screen));
            bar.Place(screen, docks.Theme, preferences.Font.Id);
        }
        var needed = new IconStyle((int)Math.Ceiling(18 * bars.Max(b => b.Scale)), preferences.IconPack, docks.Theme.IsDark, preferences.IconEdition);
        if (needed != style)
        {
            style = needed;
            apps.Clear();
            asked.Clear();
        }
        FollowItems();
        LoadApp();
        Draw();
    }

    /// <summary>Follows once after several changes. Called in the middle of Windows' own messages.</summary>
    public void PlaceSoon()
    {
        if (placing) return;
        placing = true;
        queue.TryEnqueue(() =>
        {
            placing = false;
            if (!disposed) Log.Guard(Follow);
        });
    }

    // ---------- items ----------

    /// <summary>Starts what is turned on, and ends what is turned off.</summary>
    void FollowItems()
    {
        if (IsOn(BarItem.Clock) != (clock != null))
        {
            clock?.Stop();
            clock = null;
            if (IsOn(BarItem.Clock))
            {
                clock = queue.CreateTimer(); // once a minute: Windows has no event for that
                clock.IsRepeating = false;
                clock.Tick += (_, _) => Log.Guard(TimeChanged);
                TimeChanged();
            }
        }
        if (IsOn(BarItem.Battery) != (battery != null))
        {
            battery?.Dispose();
            battery = null;
        }
        if (IsOn(BarItem.Battery) && (battery == null || batteryWindow != bars[0].Handle)) // the first time, or that screen's bar has gone
        {
            battery?.Dispose();
            battery = new Battery(batteryWindow = bars[0].Handle);
            BatteryChanged();
        }

        bool wantsNetwork = IsOn(BarItem.Network), wantsSound = IsOn(BarItem.Sound);
        if (wantsNetwork || wantsSound) worker ??= new ShellWorker(Log.Error);
        if (wantsNetwork != (network != null))
        {
            network?.Dispose();
            network = null;
            if (wantsNetwork)
            {
                network = new Network();
                network.Changed += () => queue.TryEnqueue(ReadNetwork);
                ReadNetwork();
            }
        }
        if (wantsSound != sound)
        {
            sound = wantsSound;
            ShellWorker its = worker!;
            its.Run(sound ? () => StartSound(its) : StopSound);
        }
        if (!wantsNetwork && !wantsSound)
        {
            worker?.Dispose(); // after what it still has to do
            worker = null;
        }

        ReadKeyboard();

        int size = (int)Math.Round(16 * bars.Max(b => b.Scale));
        if (tray != null && (!IsOn(BarItem.Tray) || size != traySize))
        {
            tray.Dispose();
            tray = null;
            trayIcons = [];
        }
        if (tray == null && IsOn(BarItem.Tray))
        {
            traySize = size;
            TrayHost? made = null;
            made = tray = new TrayHost(size, all => queue.TryEnqueue(() => Log.Guard(() =>
            {
                if (disposed || tray != made) return;
                trayIcons = all;
                if (panel is TrayPanel open && !open.Update(HiddenIcons)) ClosePanel();
                Draw();
            })), Log.Error);
        }
    }

    /// <summary>
    /// Finds the keyboard in use. Windows has no event for a change of it, but each change closes and opens a hidden window
    /// of the app that is typed in, and <see cref="ShowWindows"/> hears of that.
    /// </summary>
    /// <returns>Whether there is something new to show.</returns>
    bool ReadKeyboard()
    {
        if (!IsOn(BarItem.Keyboard))
        {
            keyboards = [];
            return false;
        }
        nint[] all = Keyboards.Handles();
        bool others = !all.SequenceEqual(keyboards.Select(k => k.Handle));
        if (others)
        {
            keyboards = all.Select(Keyboards.Describe).ToList();
            keyboardCodes = KeyboardLayout.Codes(keyboards);
        }
        nint now = Keyboards.InUse(GetForegroundWindow());
        if (now == 0 || now == keyboard) return others; // consoles don't say: the last one stays
        keyboard = now;
        return true;
    }

    nint batteryWindow; // that Windows tells of the battery

    public void BatteryChanged()
    {
        if (battery == null) return;
        batteryState = Battery.Read();
        DrawSoon();
    }

    void ReadNetwork()
    {
        if (networkPending || network == null) return; // several come for one change
        networkPending = true;
        worker!.Run(() =>
        {
            Thread.Sleep(200); // until it has settled
            networkPending = false;
            NetworkState now = Network.Read();
            queue.TryEnqueue(() => { networkState = now; DrawSoon(); });
        });
    }

    void StartSound(ShellWorker mine)
    {
        volume = new Volume();
        volume.Changed += () =>
        {
            if (soundPending) return; // it will read the latest
            soundPending = true;
            mine.Run(ReadSound);
        };
        volume.DeviceChanged += () => mine.Run(() => { volume?.Connect(); ReadSound(); });
        ReadSound();
    }

    void StopSound()
    {
        volume?.Dispose();
        volume = null;
    }

    void ReadSound()
    {
        soundPending = false;
        VolumeState now = volume?.Read() ?? default;
        queue.TryEnqueue(() => { volumeState = now; DrawSoon(); });
    }

    public void TimeChanged()
    {
        if (clock == null || disposed) return;
        clock.Stop();
        clock.Interval = TimeSpan.FromMilliseconds(BarClock.UntilNextMinute(DateTime.Now));
        clock.Start();
        if (shownDay != DateTime.Today && panel is CalendarPanel calendar) calendar.Update();
        shownDay = DateTime.Today;
        ReadKeyboard(); // in case a change went by unheard
        DrawSoon();
    }

    DateTime shownDay;

    public void RegionChanged()
    {
        CultureInfo.CurrentCulture.ClearCachedData();
        TimeZoneInfo.ClearCachedData();
        TimeChanged();
        if (panel is CalendarPanel calendar) calendar.Update();
    }

    // ---------- active app ----------

    /// <summary>A window has opened, closed or come to the front.</summary>
    public void WindowsChanged() => tray?.Check();

    /// <summary>Takes in the windows that are open now.</summary>
    public void ShowWindows(IReadOnlyList<AppWindow> windows)
    {
        this.windows = windows;
        leaving?.Rest();
        leaving = null;
        if (disposed) return;
        if (ReadKeyboard()) DrawSoon();
        if (!IsOn(BarItem.App)) return;
        nint front = GetForegroundWindow();
        var name = new char[64];
        string kind = new(name, 0, GetClassNameW(front, name, name.Length));
        AppWindow? now = AppWindow.InUse(windows, GetAncestor(front, 3), IsIconic(active) ? 0 : active, kind is "Progman" or "WorkerW"); // 3: GA_ROOTOWNER, as a dialog belongs to its app
        (active, activeTarget) = (now?.Handle ?? 0, now?.Target);
        LoadApp();
        Draw();
    }

    void LoadApp()
    {
        if (activeTarget is not { } target || !asked.Add(target)) return;
        IconStyle wanted = style;
        string? chosen = preferences.ChosenIcon(target);
        docks.Shell.Run(() =>
        {
            string name = ShellName.Of(target);
            Give(name, null); // the name first, as an icon can be slow
            Give(name, icons.Load(target, wanted, chosen));
        });

        void Give(string name, IconImage? image) => queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed || wanted != style) return;
            apps[target] = (name, image);
            Draw();
        }));
    }

    /// <summary>The user has chosen other icons for these.</summary>
    public void ReloadIcons(IReadOnlyList<string> targets)
    {
        foreach (string target in targets) asked.Remove(target);
        LoadApp();
    }

    // ---------- what is shown ----------

    void DrawSoon()
    {
        if (drawing) return;
        drawing = true;
        queue.TryEnqueue(() =>
        {
            drawing = false;
            if (!disposed) Log.Guard(Draw);
        });
    }

    void Draw()
    {
        BarButton? app = null;
        if (IsOn(BarItem.App) && activeTarget != null && apps.TryGetValue(activeTarget, out var a)) app = new(AppKey, a.Name, a.Name, "", a.Image);
        var right = new List<BarButton>();
        foreach (var (item, on) in preferences.BarItems)
            if (on) right.AddRange(Buttons(item));
        foreach (BarWindow bar in bars) bar.Show(app, right);
    }

    IEnumerable<BarButton> Buttons(BarItem item)
    {
        DateTime now = DateTime.Now;
        CultureInfo region = CultureInfo.CurrentCulture;
        switch (item)
        {
            case BarItem.Tray:
                if (HiddenIcons.Count > 0) yield return new(ArrowKey, Words.Of("bar.hiddenIcons"), Symbol: "\uE70D");
                foreach (TrayPicture icon in ShownIcons) yield return new(TrayPrefix + icon.Icon.Key, icon.Name, Image: icon.Image);
                break;
            case BarItem.Keyboard when keyboards.Count > 1: // nothing to choose otherwise
                if (keyboards.ToList().FindIndex(k => k.Handle == keyboard) is >= 0 and var used) yield return new(KeyboardKey, Words.Of("bar.keyboard", keyboards[used].FullName), keyboardCodes[used]);
                break;
            case BarItem.Network:
                NetworkState n = networkState;
                yield return new(NetworkKey, n.Kind == NetworkKind.None ? Words.Of("bar.network.none") : n.Internet ? Words.Of("bar.network", n.Name) : Words.Of("bar.network.noInternet", n.Name),
                    Symbol: n.Kind switch { NetworkKind.None => "\uF384", NetworkKind.Wired => "\uE839", NetworkKind.Wireless => "\uE701", _ => "\uEC3B" });
                break;
            case BarItem.Sound:
                VolumeState v = volumeState;
                yield return new(SoundKey, !v.Available ? Words.Of("bar.sound.none") : v.Muted ? Words.Of("bar.sound.muted") : Words.Of("bar.sound", v.Level),
                    Symbol: !v.Available || v.Muted ? "\uE74F" : v.Level == 0 ? "\uE992" : v.Level < 34 ? "\uE993" : v.Level < 67 ? "\uE994" : "\uE995");
                break;
            case BarItem.Battery when batteryState is { } b:
                int tenth = (int)Math.Round(b.Level / 10.0);
                char symbol = (tenth, b.PluggedIn) switch { (10, false) => '\uE83F', (10, true) => '\uEA93', (9, true) => '\uE83E', (_, true) => (char)('\uE85A' + tenth), _ => (char)('\uE850' + tenth) };
                yield return new(BatteryKey, b.PluggedIn ? Words.Of("bar.battery.pluggedIn", b.Level) : Words.Of("bar.battery", b.Level), Symbol: symbol.ToString());
                break;
            case BarItem.Clock:
                yield return new(ClockKey, $"{BarClock.LongDate(now, region)}, {BarClock.Time(now, region)}", $"{BarClock.Date(now, region)}   {BarClock.Time(now, region)}");
                break;
        }
    }

    IEnumerable<TrayPicture> ShownIcons => trayIcons.Where(i => i.Shown).Take(MostTrayIcons);
    List<TrayPicture> HiddenIcons => trayIcons.Except(ShownIcons).ToList();

    // ---------- clicks ----------

    /// <param name="key">The button, or null for the empty part of the bar.</param>
    /// <param name="keys">From the keyboard or a screen reader.</param>
    public void Click(BarWindow bar, string? key, bool right, bool twice, bool keys)
    {
        bool same = panel != null && panelKey == (bar, key); // clicking its button again closes it
        ClosePanel();
        if (key?.StartsWith(TrayPrefix, StringComparison.Ordinal) == true)
        {
            if (trayIcons.FirstOrDefault(i => i.Icon.Key == key[TrayPrefix.Length..]) is not { } icon) return;
            Box box = bar.OnScreen(key);
            GetCursorPos(out POINT at);
            if (keys) at = new POINT { X = box.X + box.Width / 2, Y = box.Bottom };
            TrayHost.Click(icon.Icon, right, twice, at);
        }
        else if (right) ShowMenu(bar, key, keys);
        else if (twice || same) return;
        else if (key == AppKey) ShowAppMenu(bar);
        else if (key == KeyboardKey) ShowKeyboardMenu(bar);
        else if (OpensQuickSettings(key)) docks.Run(Words.Of("bar.quickSettings"), QuickSettings.Open);
        else if (key == ClockKey) Open(bar, key, keys, new CalendarPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, () => Open(Words.Of("bar.notifications"), Notifications)));
        else if (key == ArrowKey) Open(bar, key, keys, TrayPanel.Create(docks.Theme, bar.Scale, HiddenIcons, bar.OnScreen(key), bar.Screen.Area, bar.Before, (icon, other, at) => TrayHost.Click(icon, other, false, at)));
    }

    public static bool OpensQuickSettings(string? key) => key is NetworkKey or SoundKey or BatteryKey;

    /// <summary>The window of the active app, or the next one if that has gone, or the desktop.</summary>
    public nint Active => windows.Select(w => w.Handle).Prepend(active).FirstOrDefault(w => IsWindowVisible(w) && !IsIconic(w), FindWindowW("Progman", null));

    (BarWindow Bar, string? Key) panelKey;

    void Open(BarWindow bar, string key, bool keys, PanelWindow made)
    {
        (panel, panelKey) = (made, (bar, key));
        made.Closed += () =>
        {
            if (panel == made) panel = null;
            bar.Light(null);
        };
        bar.Light(key);
        made.Show(keys);
    }

    public void ClosePanel() => panel?.Close(false);

    void Open(string name, string target) => docks.Run(name, () => Platform.Launcher.Open(target));

    /// <summary>The wheel has been turned over a button.</summary>
    public void Turned(string key, int steps)
    {
        if (key == SoundKey && sound) worker?.Run(() => volume?.Step(steps));
    }

    void ShowAppMenu(BarWindow bar)
    {
        const int size = 1, minimize = 2, move = 3, close = 4;
        nint window = active; // another app can come forward while the menu is open
        if (!IsWindow(window)) return;
        IReadOnlyList<Screen> screens = Screens.List();
        bool large = WindowCommands.IsMaximized(window);
        nint menu = CreatePopupMenu();
        AppendMenuW(menu, large || WindowCommands.CanMaximize(window) ? 0u : 1, size, large ? Words.Of("bar.app.restore") : Words.Of("bar.app.maximise")); // 1: greyed
        AppendMenuW(menu, WindowCommands.CanMinimize(window) ? 0u : 1, minimize, Words.Of("bar.app.minimise"));
        if (screens.Count > 1) AppendMenuW(menu, 0, move, Words.Of("bar.app.move"));
        AppendMenuW(menu, 0x800, 0, ""); // separator
        AppendMenuW(menu, 0, close, Words.Of("bar.app.close"));
        int chosen = bar.Menu(menu, AppKey);
        if (!IsWindow(window)) return;
        if (chosen == size && large) WindowCommands.Restore(window);
        if (chosen == size && !large) WindowCommands.Maximize(window);
        if (chosen is minimize or close) leaving = bar;
        if (chosen == minimize) WindowCommands.Minimize(window);
        if (chosen == move) WindowCommands.ToNextScreen(window, screens);
        if (chosen == close) WindowCommands.Close(window);
    }

    void ShowKeyboardMenu(BarWindow bar)
    {
        const int settings = 1, first = 10;
        IReadOnlyList<KeyboardLayout> all = keyboards; // the list can change while the menu is open
        nint menu = CreatePopupMenu();
        for (int i = 0; i < all.Count; i++) AppendMenuW(menu, all[i].Handle == keyboard ? 8u : 0, first + i, all[i].FullName.Replace("&", "&&")); // 8: ticked
        AppendMenuW(menu, 0x800, 0, "");
        AppendMenuW(menu, 0, settings, Words.Of("bar.menu.keyboard"));
        int chosen = bar.Menu(menu, KeyboardKey);
        if (chosen == settings) Open(Words.Of("bar.menu.keyboard"), KeyboardSettings);
        if (chosen < first) return;
        nint window = bar.Before != 0 ? bar.Before : Active; // the one that is typed in
        if (!Keyboards.Use(window, all[chosen - first].Handle)) Log.Write("the window in use belongs to an administrator's program, so its keyboard can't be changed");
    }

    void ShowMenu(BarWindow bar, string? key, bool keys)
    {
        const int settings = 1, tasks = 2, off = 3, more = 4;
        var (name, page) = key switch
        {
            ArrowKey => (Words.Of("bar.menu.icons"), "ms-settings:taskbar"),
            KeyboardKey => (Words.Of("bar.menu.keyboard"), KeyboardSettings),
            NetworkKey => (Words.Of("bar.menu.network"), "ms-settings:network"),
            SoundKey => (Words.Of("bar.menu.sound"), "ms-settings:sound"),
            BatteryKey => (Words.Of("bar.menu.power"), "ms-settings:powersleep"),
            ClockKey => (Words.Of("bar.menu.date"), "ms-settings:dateandtime"),
            _ => ("", ""),
        };
        nint menu = CreatePopupMenu();
        if (name != "")
        {
            AppendMenuW(menu, 0, more, name);
            AppendMenuW(menu, 0x800, 0, "");
        }
        AppendMenuW(menu, 0, settings, Words.Of("bar.menu.settings"));
        AppendMenuW(menu, 0, tasks, Words.Of("bar.menu.taskManager"));
        AppendMenuW(menu, 0x800, 0, "");
        AppendMenuW(menu, 0, off, Words.Of("bar.menu.off"));
        int chosen = bar.Menu(menu, keys ? key : null);
        if (chosen == more) Open(name, page);
        if (chosen == settings) docks.OpenSettings(menuBar: true);
        if (chosen == tasks) Open(Words.Of("bar.menu.taskManager"), "taskmgr.exe");
        if (chosen != off) return;
        preferences.SetMenuBar(false);
        queue.TryEnqueue(docks.FollowMenuBar); // not in the middle of the bar's own message
    }

    /// <summary>Goes to the bar on the screen in use, or back if it is there already.</summary>
    public void UseKeys(Screen screen)
    {
        if ((bars.Find(b => b.Screen.Id == screen.Id) ?? bars.FirstOrDefault()) is not { } bar) return;
        if (bar.Focused != null) bar.LeaveKeys(true); else bar.UseKeys();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ClosePanel();
        clock?.Stop();
        network?.Dispose();
        battery?.Dispose();
        tray?.Dispose();
        if (sound) worker?.Run(StopSound);
        worker?.Dispose();
        foreach (BarWindow bar in bars) bar.Close();
        bars.Clear();
    }
}
