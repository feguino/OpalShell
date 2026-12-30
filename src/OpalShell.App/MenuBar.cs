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
    const string AppKey = "app", IslandKey = "island", TimerKey = "timer", NoticeKey = "notice", DeviceKey = "device", CaptureKey = "capture", ArrowKey = "arrow", ProcessorKey = "processor", MemoryKey = "memory", DriveKey = "drive", DownloadKey = "download", UploadKey = "upload", WeatherKey = "weather", KeyboardKey = "keyboard", BluetoothKey = "bluetooth", NetworkKey = "network", SoundKey = "sound", BrightnessKey = "brightness", BatteryKey = "battery", ClockKey = "clock", TrayPrefix = "tray:";
    const string Notifications = "ms-actioncenter:";
    const string KeyboardSettings = "ms-settings:regionlanguage", SoundSettings = "ms-settings:sound", DisplaySettings = "ms-settings:display", BluetoothSettings = "ms-settings:bluetooth", PowerSettings = "ms-settings:powersleep", MicrophoneSettings = "ms-settings:privacy-microphone", CameraSettings = "ms-settings:privacy-webcam";
    const string Storage = "ms-settings:storagesense", TaskManager = "taskmgr.exe";
    /// <summary>The symbol for music without a cover.</summary>
    public const string Note = "\uE8D6", TimerSymbol = "\uE916", Bell = "\uEA8F";
    const int MostTrayIcons = 12; // on the bar itself

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly DockGroup docks;
    readonly Preferences preferences;
    readonly AppIcons icons;
    readonly List<BarWindow> bars = [];
    PanelWindow? panel;
    bool placing, trying, drawing;
    volatile bool disposed;

    // The active app.
    nint active;
    string? activeTarget;
    IReadOnlyList<AppWindow> windows = []; // front-most first
    BarWindow? leaving; // its menu has just closed or minimized the window that had the keyboard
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
    int wantedVolume = -1; // still to be set
    ScreenBrightness? brightness;
    BluetoothStatus? bluetooth;
    MediaStatus? media;
    LyricsStatus? lyrics;
    readonly TrackWheel trackWheel = new();
    NoticeStatus? notices;
    DeviceStatus? devices;
    CaptureStatus? capture;
    BarTimer? timer; // from the first time it is opened
    DispatcherQueueTimer? meter;
    SystemInfo? system;
    SystemLoad load;
    WeatherStatus? weather; // shared with the widgets
    WeatherPlace? weatherPlace;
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

    public Theme Look => docks.Theme;
    public HideWhen Hides => preferences.BarHide;
    public (int Show, int Hide) Delays => (preferences.ShowDelay, preferences.HideDelay);
    /// <summary>The timer is over, and the user has to be able to see why there is a sound.</summary>
    public bool Rings => timer?.IsOver == true;

    /// <summary>Takes in where the windows are now.</summary>
    public void SeeWindows(List<Box> windows) { foreach (BarWindow bar in bars) bar.SeeWindows(windows); }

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
        docks.LookSoon(); // a new bar doesn't know yet what is over it
        var needed = new IconStyle((int)Math.Ceiling(18 * bars.Max(b => b.ItemScale)), preferences.IconPack, docks.Theme.IsDark, preferences.IconEdition);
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
    /// <param name="trial">Only shows a slider's value that isn't saved yet.</param>
    public void PlaceSoon(bool trial = false)
    {
        trying = trial && (trying || !placing);
        if (placing) return;
        placing = true;
        queue.TryEnqueue(() =>
        {
            placing = false;
            if (!disposed) Log.Guard(trying ? ShowTry : Follow);
        });
    }

    /// <summary>Icons are stretched until the value is saved: loading them again would take longer than the slider's next step.</summary>
    void ShowTry()
    {
        foreach (BarWindow bar in bars) bar.Place(bar.Screen, docks.Theme, preferences.Font.Id, trial: true);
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
        bool wantsDevices = IsOn(BarItem.Island) && preferences.BarDevices, wantsBattery = IsOn(BarItem.Battery) || wantsDevices;
        if (wantsDevices != (devices != null))
        {
            devices?.Dispose();
            devices = wantsDevices ? new DeviceStatus(() => bars.Any(b => b.IsOn(DeviceKey)), DevicesChanged) : null;
            devices?.Power(batteryState = Battery.Read()); // to start from
        }
        bool wantsCapture = IsOn(BarItem.Island) && preferences.BarCapture;
        if (wantsCapture != (capture != null))
        {
            capture?.Dispose();
            capture = wantsCapture ? new CaptureStatus(CaptureChanged) : null;
        }
        if (wantsBattery != (battery != null))
        {
            battery?.Dispose();
            battery = null;
        }
        if (wantsBattery && (battery == null || batteryWindow != bars[0].Handle)) // the first time, or that screen's bar has gone
        {
            battery?.Dispose();
            battery = new Battery(batteryWindow = bars[0].Handle);
            BatteryChanged();
        }

        bool wantsNetwork = IsOn(BarItem.Network) || ShowsSpeed, wantsSound = IsOn(BarItem.Sound) || IsOn(BarItem.Island); // the music panel has the volume too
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

        if (IsOn(BarItem.Brightness) != (brightness != null))
        {
            brightness?.Dispose();
            brightness = IsOn(BarItem.Brightness) ? new ScreenBrightness(BrightnessChanged) : null;
        }
        brightness?.Follow(Screens.List());
        if (IsOn(BarItem.Bluetooth) != (bluetooth != null))
        {
            bluetooth?.Dispose();
            bluetooth = IsOn(BarItem.Bluetooth) ? new BluetoothStatus(BluetoothChanged) : null;
        }
        double most = bars.Max(b => b.Scale);
        int cover = (int)Math.Round(72 * most);
        if (!IsOn(BarItem.Island)) LeaveMedia();
        else
        {
            MediaStatus shared = docks.UseMedia(this, cover);
            if (media == null)
            {
                media = shared;
                media.InUse = () => panel is MediaPanel || bars.Any(b => b.IsOn(IslandKey));
                media.Changed += MediaChanged;
            }
        }
        bool wantsLyrics = IsOn(BarItem.Island) && preferences.BarLyrics;
        if (wantsLyrics != (lyrics != null))
        {
            lyrics?.Dispose();
            lyrics = wantsLyrics ? new LyricsStatus(LyricsChanged) : null;
            lyrics?.Follow(media?.State);
            LyricsChanged();
        }
        bool wantsNotices = IsOn(BarItem.Island) && preferences.BarNotices;
        if (wantsNotices != (notices != null))
        {
            if (panel is NoticePanel) ClosePanel();
            notices?.Dispose();
            notices = wantsNotices ? new NoticeStatus(NoticeIcons, () => panel is NoticePanel || bars.Any(b => b.IsOn(NoticeKey)), DrawSoon) : null;
        }
        bool wantsSystem = BarItems.OfSystem.Any(IsOn);
        if (wantsSystem != (meter != null))
        {
            meter?.Stop();
            (meter, system) = (null, null);
            if (wantsSystem)
            {
                system = new SystemInfo();
                meter = queue.CreateTimer(); // Windows has no event for how busy it is
                meter.Interval = MeterPace;
                meter.Tick += (_, _) => Log.Guard(ReadSystem);
                meter.Start();
                ReadSystem();
            }
        }

        WeatherPlace? place = IsOn(BarItem.Weather) ? preferences.WeatherPlace : null;
        if (place != weatherPlace && panel is WeatherPanel) ClosePanel();
        weatherPlace = place;
        if (place == null) LeaveWeather();
        else
        {
            WeatherStatus shared = docks.UseWeather(this);
            if (weather == null)
            {
                weather = shared;
                weather.Changed += WeatherChanged;
            }
        }

        ReadKeyboard();

        int size = (int)Math.Round(16 * bars.Max(b => b.ItemScale));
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
        devices?.Power(batteryState);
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
        queue.TryEnqueue(() => Log.Guard(() =>
        {
            volumeState = now;
            (panel as SoundPanel)?.Update(now);
            (panel as MediaPanel)?.Update(now);
            DrawSoon();
        }));
    }

    /// <summary>Only the latest of several values is set.</summary>
    void SetVolume(int level)
    {
        if (Interlocked.Exchange(ref wantedVolume, level) < 0) worker?.Run(() =>
        {
            int latest = Interlocked.Exchange(ref wantedVolume, -1);
            if (latest >= 0) volume?.Set(latest);
        });
    }

    void Mute(bool on) => worker?.Run(() => volume?.Mute(on));

    IReadOnlyList<(string Id, string Name, int Level)> Lights => brightness!.All.Select(l => (l.Screen.Id, l.Screen.Name, l.Level)).ToList();

    void BrightnessChanged()
    {
        if (brightness?.All.Count > 0) (panel as BrightnessPanel)?.Update(Lights);
        DrawSoon();
    }

    void BluetoothChanged()
    {
        (panel as BluetoothPanel)?.Update();
        DrawSoon();
    }

    void OpenTimer(BarWindow bar, bool keys)
    {
        timer ??= new BarTimer(() => { (panel as TimerPanel)?.Update(); DrawSoon(); }, () => { foreach (BarWindow b in bars) { b.Reappear(); b.Say(Words.Of("bar.timer.over")); } });
        ClosePanel();
        timer.Quiet();
        Box at = bar.OnScreen(TimerKey);
        Open(bar, TimerKey, keys, new TimerPanel(docks.Theme, bar.Scale, at.Width > 0 ? at : bar.Middle, bar.Screen.Area, bar.Before, timer));
    }

    Choice TimerChoice(BarWindow bar) => new(Words.Of("bar.menu.timer"), TimerSymbol, () => OpenTimer(bar, false));

    /// <summary>For the bar and for the panel.</summary>
    void NoticeIcons(string target, Action<(IconImage, IconImage)> give)
    {
        IconStyle its = style;
        int large = (int)Math.Ceiling(32 * bars.Max(b => b.Scale)); // for the panel, which doesn't grow with the bar
        string? chosen = preferences.ChosenIcon(target);
        docks.Shell.Run(() =>
        {
            var both = (icons.Load(target, its, chosen), icons.Load(target, its with { Pixels = large }, chosen));
            queue.TryEnqueue(() => Log.Guard(() => give(both)));
        });
    }

    void OpenNotice(Notice notice)
    {
        Open(notice.App, notice.Target!);
        notices?.Remove(notice);
    }

    void DevicesChanged()
    {
        if (devices?.Current is { } alert) foreach (BarWindow bar in bars) bar.Say(TextOf(alert));
        DrawSoon();
    }

    static string TextOf(DeviceAlert alert) => alert.Event switch
    {
        DeviceEvent.Connected => Words.Of("bar.device.connected", alert.Name),
        DeviceEvent.Disconnected => Words.Of("bar.device.disconnected", alert.Name),
        DeviceEvent.PluggedIn => Words.Of("bar.device.pluggedIn", alert.Level),
        DeviceEvent.OnBattery => Words.Of("bar.device.onBattery", alert.Level),
        DeviceEvent.LowBattery => Words.Of("bar.device.lowBattery", alert.Level),
        _ => Words.Of("bar.device.sound", alert.Name),
    };

    /// <summary>The page of Windows' settings that an alert is about.</summary>
    static (string Name, string Symbol, string Page) PageOf(DeviceAlert alert) => alert.Event switch
    {
        DeviceEvent.Connected or DeviceEvent.Disconnected => (Words.Of("bar.menu.bluetooth"), "\uE702", BluetoothSettings),
        DeviceEvent.SoundOutput => (Words.Of("bar.menu.sound"), "\uE767", SoundSettings),
        _ => (Words.Of("bar.menu.power"), BatterySymbol(alert.Level, alert.Event == DeviceEvent.PluggedIn), PowerSettings),
    };

    void OpenDevice(DeviceAlert alert)
    {
        var (name, _, page) = PageOf(alert);
        Open(name, page);
        if (devices?.Current == alert) devices.Next();
    }

    /// <param name="more">Not only less than before.</param>
    void CaptureChanged(bool more)
    {
        if (more) foreach (BarWindow bar in bars) bar.Say(HintOf(capture!.Uses));
        DrawSoon();
    }

    const string MicrophoneSymbol = "\uE720", CameraSymbol = "\uE714";

    static string NameOf(string app) => app == "" ? Words.Of("bar.capture.unknown") : app;

    static string HintOf(CaptureUses uses)
    {
        var parts = new List<string>();
        if (uses.Camera) parts.Add(Words.Of("bar.capture.camera", string.Join(", ", uses.Apps(true).Select(NameOf))));
        if (uses.Microphone) parts.Add(Words.Of("bar.capture.microphone", string.Join(", ", uses.Apps(false).Select(NameOf))));
        return string.Join("\n", parts);
    }

    static BarButton ButtonOf(CaptureUses uses)
    {
        IReadOnlyList<string> apps = uses.Apps();
        return new(CaptureKey, HintOf(uses), apps.Count == 1 ? NameOf(apps[0]) : $"{NameOf(apps[0])} +{apps.Count - 1}", string.Join(" ", new[] { uses.Camera ? CameraSymbol : "", uses.Microphone ? MicrophoneSymbol : "" }.Where(s => s != "")), Pill: true);
    }

    void LyricsChanged()
    {
        (panel as MediaPanel)?.Update(lyrics?.Lines);
        DrawSoon();
    }

    void LeaveMedia()
    {
        if (media == null) return;
        if (panel is MediaPanel) ClosePanel();
        media.Changed -= MediaChanged;
        media.InUse = null;
        media = null;
        docks.LeaveMedia(this);
    }

    void MediaChanged()
    {
        lyrics?.Follow(media?.State);
        (panel as MediaPanel)?.Update();
        DrawSoon();
    }

    void LeaveWeather()
    {
        if (weather == null) return;
        weather.Changed -= WeatherChanged;
        weather = null;
        docks.LeaveWeather(this);
    }

    void WeatherChanged()
    {
        (panel as WeatherPanel)?.Update();
        DrawSoon();
    }

    static readonly TimeSpan MeterPace = TimeSpan.FromSeconds(5), OpenMeterPace = TimeSpan.FromSeconds(1); // while its panel is open

    void Pace(TimeSpan pace)
    {
        if (meter == null) return;
        meter.Stop();
        meter.Interval = pace;
        meter.Start();
    }

    void ReadSystem()
    {
        if (system == null || disposed) return;
        load = system.Read(ShowsSpeed ? networkState.Adapter : null);
        (panel as SystemPanel)?.Update(load);
        DrawSoon();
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
        if (ReadKeyboard())
        {
            (panel as KeyboardPanel)?.Update(keyboards, keyboard);
            DrawSoon();
        }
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

    IReadOnlyList<(BarItem Item, bool On)>? trial; // the order while an item is dragged

    /// <summary>Shows an item where another one is, without saving that. It counts from the saved order each time, so going back undoes it.</summary>
    public void TryPlace(BarItem item, BarItem place)
    {
        trial = BarItems.Move(preferences.BarItems, item, place);
        Draw();
    }

    public void EndPlacing(bool keep)
    {
        if (trial is not { } order) return;
        trial = null;
        if (keep) { if (!order.SequenceEqual(preferences.BarItems)) preferences.SetBarItems(order); }
        else DrawSoon();
    }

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
        if (IsOn(BarItem.App) && activeTarget != null && apps.TryGetValue(activeTarget, out var a)) app = new(AppKey, a.Name, a.Name, "", a.Image, Strong: true);
        var right = new List<BarButton>();
        foreach (var (item, on) in trial ?? preferences.BarItems)
            if (on) right.AddRange(Buttons(item));
        var island = new List<BarButton>();
        if (timer?.Current is { } left)
        {
            string time = left.Text(BarTimer.Now);
            island.Add(timer.IsOver ? new(TimerKey, Words.Of("bar.timer.over"), Words.Of("bar.timer.over"), TimerSymbol, Pill: true, Strong: true)
                : new(TimerKey, Words.Of(left.Paused ? "bar.timer.paused" : "bar.timer", time), time, TimerSymbol, Faint: left.Paused, Numbers: true, Pill: true));
        }
        if (devices?.Current is { } alert)
            island.Add(new(DeviceKey, TextOf(alert), TextOf(alert), PageOf(alert).Symbol, Pill: true, Strong: alert.Event == DeviceEvent.LowBattery));
        if (capture?.Uses is { Any: true } uses) island.Add(ButtonOf(uses));
        if (notices?.Current is { } notice)
            island.Add(new(NoticeKey, notice.App == "" ? notice.Text : $"{notice.App}: {notice.Text}", notice.Text, notices.Icon == null ? Bell : "", notices.Icon?.Small, Pill: true));
        if (media?.State is { } playing)
        {
            string? sung = playing.Playing && lyrics?.Line is { Length: > 0 } words ? words : null; // the title in between
            island.Add(new(IslandKey, Words.Of(playing.Playing ? "bar.island.playing" : "bar.island.paused", playing.Text), media.Compact ? "" : sung ?? playing.Text, Faint: !playing.Playing, Pill: true, Wave: playing.Playing, Room: sung == null ? 260 : 420));
        }
        foreach (BarWindow bar in bars) bar.Show(app, island, right);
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
            case BarItem.Processor: yield return Part(ProcessorKey, "panel.processor", '\uEEA1', load.Processor); break;
            case BarItem.Memory: yield return Part(MemoryKey, "panel.memory", '\uEEA0', load.MemoryPart); break;
            case BarItem.Drive: yield return Part(DriveKey, "panel.drive", '\uEDA2', load.DrivePart); break;
            case BarItem.Download: yield return Speed(DownloadKey, "settings.bar.download", '\uE74B', load.Speed?.Down); break;
            case BarItem.Upload: yield return Speed(UploadKey, "settings.bar.upload", '\uE74A', load.Speed?.Up); break;
            case BarItem.Weather when weather != null:
                weather.Freshen();
                yield return weather.Report?.Now(DateTimeOffset.Now) is { } sky
                    ? new(WeatherKey, Words.Of("bar.weather", weather.PlaceName, WeatherReport.Name(sky.Sky), Degrees(sky.Temperature)), Degrees(sky.Temperature), WeatherReport.Symbol(sky.Sky, sky.Day))
                    : new(WeatherKey, Words.Of("bar.weather.none", weather.PlaceName), "–", WeatherReport.Symbol(Sky.Cloudy, true), Faint: true);
                break;
            case BarItem.Bluetooth when bluetooth?.State is { Available: true } radio:
                yield return new(BluetoothKey, Words.Of(radio.On ? "bar.bluetooth.on" : "bar.bluetooth.off"), Symbol: "\uE702", Faint: !radio.On);
                break;
            case BarItem.Brightness when brightness?.All is { Count: > 0 } lights:
                yield return new(BrightnessKey, lights.Count == 1 ? Words.Of("bar.brightness", lights[0].Level) : Words.Of("settings.bar.brightness"), Symbol: "\uE706");
                break;
            case BarItem.Network:
                NetworkState n = networkState;
                yield return new(NetworkKey, n.Kind == NetworkKind.None ? Words.Of("bar.network.none") : n.Internet ? Words.Of("bar.network", n.Name) : Words.Of("bar.network.noInternet", n.Name),
                    Symbol: n.Kind switch { NetworkKind.None => "\uF384", NetworkKind.Wired => "\uE839", NetworkKind.Wireless => "\uE701", _ => "\uEC3B" });
                break;
            case BarItem.Sound:
                VolumeState v = volumeState;
                yield return new(SoundKey, !v.Available ? Words.Of("bar.sound.none") : v.Muted ? Words.Of("bar.sound.muted") : Words.Of("bar.sound", v.Level),
                    Symbol: SoundPanel.Symbol(v));
                break;
            case BarItem.Battery when batteryState is { } b:
                yield return new(BatteryKey, b.PluggedIn ? Words.Of("bar.battery.pluggedIn", b.Level) : Words.Of("bar.battery", b.Level), Symbol: BatterySymbol(b.Level, b.PluggedIn));
                break;
            case BarItem.Battery when Battery.IsMissing:
                yield return new(BatteryKey, Words.Of("bar.power"), Symbol: Symbols.Plug.ToString());
                break;
            case BarItem.Clock:
                var (date, time) = BarClock.Parts(now, preferences.DateFormat, region);
                yield return new(ClockKey, $"{BarClock.LongDate(now, region)}, {BarClock.Time(now, region)}", time, Strong: date != "", Before: date);
                break;
        }
    }

    static string BatterySymbol(int level, bool pluggedIn)
    {
        int tenth = Math.Clamp((int)Math.Round(level / 10.0), 0, 10);
        return Symbols.Battery(tenth, pluggedIn).ToString();
    }

    /// <summary>The user's choice, or what the region uses.</summary>
    bool Fahrenheit => preferences.ShowsFahrenheit;
    string Degrees(double celsius) => WeatherReport.Degrees(celsius, Fahrenheit, CultureInfo.CurrentCulture);

    bool ShowsSpeed => IsOn(BarItem.Download) || IsOn(BarItem.Upload);

    /// <summary>The number stays at its symbol, and has room for two digits, so that the next item rarely moves.</summary>
    static BarButton Part(string key, string name, char symbol, int part)
    {
        string text = Words.Of("settings.unit.percent", part);
        return new(key, Words.Of("bar.value", Words.Of(name), text), symbol + text, Numbers: true, Widest: Words.Of("settings.unit.percent", 99));
    }

    static BarButton Speed(string key, string name, char symbol, double? speed)
    {
        string text = speed is { } s ? NetworkSpeed.Text(s, CultureInfo.CurrentCulture) : "–";
        return new(key, Words.Of("bar.value", Words.Of(name), text), symbol + text, Numbers: true, Widest: string.Join('\n', NetworkSpeed.Widest));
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
        else if (key == KeyboardKey)
        {
            nint typedIn = TypedIn(bar);
            Open(bar, key, keys, new KeyboardPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, keyboards, keyboard, k => Keyboards.Use(typedIn, k.Handle), () => Open(Words.Of("bar.menu.keyboard"), KeyboardSettings)));
        }
        else if (OpensQuickSettings(key)) docks.Run(Words.Of("bar.quickSettings"), QuickSettings.Open);
        else if (key == SoundKey) Open(bar, key, keys, new SoundPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, volumeState, SetVolume, Mute, () => Open(Words.Of("bar.menu.sound"), SoundSettings)));
        else if (key == BrightnessKey && brightness != null)
        {
            Open(bar, key, keys, new BrightnessPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, Lights, (id, level) => brightness?.Set(id, level), () => Open(Words.Of("bar.menu.display"), DisplaySettings)));
            brightness.Read(); // the screen's own buttons may have been used
        }
        else if (key == BluetoothKey && bluetooth is { } its)
        {
            Open(bar, key, keys, new BluetoothPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, its, () => Open(Words.Of("bar.menu.bluetooth"), BluetoothSettings)));
            panel!.Closed += () => its.Watch(false);
            its.Watch(true);
        }
        else if (key == NetworkKey)
        {
            var found = new NetworkStatus();
            var made = new NetworkPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, found, Open);
            found.Changed += made.Update;
            made.Closed += found.Dispose;
            Open(bar, key, keys, made);
        }
        else if (key == TimerKey) OpenTimer(bar, keys);
        else if (key == DeviceKey) { if (devices?.Current is { } alert) OpenDevice(alert); }
        else if (key == CaptureKey) { if (capture?.Uses is { Any: true } uses) Open(Words.Of(uses.Camera ? "bar.menu.camera" : "bar.menu.microphone"), uses.Camera ? CameraSettings : MicrophoneSettings); }
        else if (key == NoticeKey && notices?.Current is { } notice)
            Open(bar, key, keys, NoticePanel.Create(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, notice, notices.Icon?.Large,
                notice.Target == null ? null : () => OpenNotice(notice), () => notices?.Remove(notice), () => Open(Words.Of("bar.notifications"), Notifications)));
        else if (key == IslandKey && media is { State: not null } player) Open(bar, key, keys, new MediaPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, player, volumeState, SetVolume, Mute, lyrics?.Lines));
        else if (key != null && ItemOf(key) is { } part && BarItems.OfSystem.Contains(part))
        {
            Open(bar, key, keys, new SystemPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, load, ShowsSpeed ? () => networkState.Name : null,
                () => Open(Words.Of("bar.menu.taskManager"), TaskManager), () => Open(Words.Of("bar.menu.storage"), Storage), () => Open(Words.Of("bar.menu.network"), "ms-settings:network")));
            panel!.Closed += () => Pace(MeterPace);
            Pace(OpenMeterPace);
        }
        else if (key == WeatherKey && weather != null)
        {
            weather.Freshen();
            Open(bar, key, keys, new WeatherPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, weather, Fahrenheit, () => Open("Open-Meteo", WeatherReport.Source)));
        }
        else if (key == ClockKey) Open(bar, key, keys, new CalendarPanel(docks.Theme, bar.Scale, bar.OnScreen(key), bar.Screen.Area, bar.Before, () => Open(Words.Of("bar.notifications"), Notifications), IsOn(BarItem.Island) ? () => OpenTimer(bar, keys) : null, preferences.FirstDay));
        else if (key == ArrowKey) Open(bar, key, keys, TrayPanel.Create(docks.Theme, bar.Scale, HiddenIcons, bar.OnScreen(key), bar.Screen.Area, bar.Before, (icon, other, at) => TrayHost.Click(icon, other, false, at)));
    }

    public static bool OpensQuickSettings(string? key) => key is BatteryKey;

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
    public void Turned(BarWindow bar, string key, int steps)
    {
        if (key == SoundKey && sound) worker?.Run(() => volume?.Step(steps));
        if (key == BrightnessKey && brightness?.Of(bar.Screen) is { } light) brightness.Set(light.Screen.Id, light.Level + steps * 2);
        if (key == IslandKey && media?.State is { } state)
        {
            int to = trackWheel.Turn(steps, Environment.TickCount64);
            if (to > 0 && state.CanNext) media.Next();
            if (to < 0 && state.CanPrevious) media.Previous();
        }
    }

    public void MiddleClick(string key) { if (key == IslandKey && media?.State is { CanToggle: true }) media.Toggle(); }

    // ---------- menus ----------

    static readonly Choice Line = new("");

    /// <summary>Shows a menu, and does what is chosen.</summary>
    static void ShowMenu(BarWindow bar, string? key, IReadOnlyList<Choice> choices)
    {
        nint menu = CreatePopupMenu();
        for (int i = 0; i < choices.Count; i++)
        {
            Choice c = choices[i];
            if (c.Text == "") { AppendMenuW(menu, 0x800, 0, ""); continue; } // separator
            AppendMenuW(menu, (c.Off ? 1u : 0) | (c.Ticked ? 8u : 0), i + 1, c.Text.Replace("&", "&&")); // grayed, ticked
            if (c.Symbol != "") Menus.Glyph(menu, i + 1, c.Symbol);
        }
        int chosen = bar.Menu(menu, key);
        if (chosen > 0) choices[chosen - 1].Do?.Invoke();
    }

    Choice Page(string name, string symbol, string target) => new(name, symbol, () => Open(name, target));

    void ShowAppMenu(BarWindow bar)
    {
        if (AppChoices(bar) is { Count: > 0 } choices) ShowMenu(bar, AppKey, choices);
    }

    IReadOnlyList<Choice> AppChoices(BarWindow bar)
    {
        nint window = active; // another app can come forward while the menu is open
        if (!IsWindow(window)) return [];
        IReadOnlyList<Screen> screens = Screens.List();
        bool large = WindowCommands.IsMaximized(window);
        List<Choice> all =
        [
            new(large ? Words.Of("bar.app.restore") : Words.Of("bar.app.maximise"), large ? "\uE923" : "\uE922", With(large ? WindowCommands.Restore : WindowCommands.Maximize), Off: !large && !WindowCommands.CanMaximize(window)),
            new(Words.Of("bar.app.minimise"), "\uE921", With(w => { leaving = bar; docks.Minimize(w); }), Off: !WindowCommands.CanMinimize(window)),
        ];
        if (screens.Count > 1) all.Add(new(Words.Of("bar.app.move"), "\uE7F4", With(w => WindowCommands.ToNextScreen(w, screens))));
        all.AddRange([Line, new(Words.Of("bar.app.close"), "\uE8BB", With(w => { leaving = bar; WindowCommands.Close(w); }))]);
        return all;

        Action With(Action<nint> command) => () => { if (IsWindow(window)) command(window); };
    }

    IReadOnlyList<Choice> KeyboardChoices(BarWindow bar) =>
        [.. keyboards.Select(k => new Choice(k.FullName, "", () => UseKeyboard(bar, k), k.Handle == keyboard)), Line, Page(Words.Of("bar.menu.keyboard"), "\uE713", KeyboardSettings)];

    void UseKeyboard(BarWindow bar, KeyboardLayout chosen)
    {
        if (!Keyboards.Use(TypedIn(bar), chosen.Handle)) Log.Write("the window in use belongs to an administrator's program, so its keyboard can't be changed");
    }

    /// <summary>The window that is typed in, also while the bar has the keyboard.</summary>
    nint TypedIn(BarWindow bar) => bar.Before != 0 ? bar.Before : Active;

    /// <summary>What can be done with one button.</summary>
    IReadOnlyList<Choice> Choices(BarWindow bar, string? key) => key switch
    {
        AppKey => AppChoices(bar),
        ArrowKey => [Page(Words.Of("bar.menu.icons"), "\uE713", "ms-settings:taskbar")],
        KeyboardKey => KeyboardChoices(bar),
        ProcessorKey or MemoryKey => [Page(Words.Of("bar.menu.taskManager"), "\uE9D9", TaskManager), Page(Words.Of("bar.menu.about"), "\uE946", "ms-settings:about")],
        DriveKey => [Page(Words.Of("bar.menu.storage"), "\uEDA2", Storage), Page(Words.Of("bar.menu.about"), "\uE946", "ms-settings:about")],
        DownloadKey or UploadKey => [Page(Words.Of("bar.menu.taskManager"), "\uE9D9", TaskManager), Page(Words.Of("bar.menu.network"), "\uE713", "ms-settings:network")],
        WeatherKey => [new(Words.Of("bar.menu.weather.refresh"), "\uE72C", () => weather?.Refresh(), Off: weather?.CanRefresh != true), Page("Open-Meteo.com", "\uE8A7", WeatherReport.Source)],
        BluetoothKey =>
        [
            new(Words.Of(bluetooth?.State.On == true ? "bar.menu.bluetooth.off" : "bar.menu.bluetooth.on"), "\uE702", () => bluetooth?.Turn(!bluetooth.State.On)),
            Line,
            Page(Words.Of("bar.menu.bluetooth"), "\uE713", BluetoothSettings),
        ],
        IslandKey when media?.State is { } state =>
        [
            new(Words.Of(state.Playing ? "panel.media.pause" : "panel.media.play"), state.Playing ? "\uE769" : "\uE768", () => media?.Toggle(), Off: !state.CanToggle),
            new(Words.Of("panel.media.next"), "\uE893", () => media?.Next(), Off: !state.CanNext),
            new(Words.Of("panel.media.previous"), "\uE892", () => media?.Previous(), Off: !state.CanPrevious),
            Line,
            TimerChoice(bar),
            .. lyrics == null ? [] : new Choice[] { Line, new(Words.Of("bar.menu.lyrics.off"), "\uED1A", () =>
            {
                preferences.SetBarLyrics(false);
                queue.TryEnqueue(() => Log.Guard(Follow));
            }) },
        ],
        TimerKey when timer?.Current is { } its =>
        [
            .. timer.IsOver ? new Choice[] { new(Words.Of("panel.timer.done"), "\uE73E", timer.Cancel) } :
            [
                new(Words.Of(its.Paused ? "panel.timer.resume" : "panel.media.pause"), its.Paused ? "\uE768" : "\uE769", timer.Toggle),
                new(Words.Of("panel.timer.more"), "\uE710", timer.AddMinute),
                Line,
                new(Words.Of("panel.timer.cancel"), "\uE711", timer.Cancel),
            ],
        ],
        DeviceKey when devices?.Current is { } alert =>
        [
            new(PageOf(alert).Name, "\uE713", () => OpenDevice(alert)),
            Line,
            new(Words.Of("bar.menu.devices.off"), "\uED1A", () =>
            {
                preferences.SetBarDevices(false);
                queue.TryEnqueue(() => Log.Guard(Follow));
            }),
        ],
        CaptureKey when capture?.Uses is { } uses =>
        [
            .. uses.Camera ? new[] { Page(Words.Of("bar.menu.camera"), CameraSymbol, CameraSettings) } : [],
            .. uses.Microphone ? new[] { Page(Words.Of("bar.menu.microphone"), MicrophoneSymbol, MicrophoneSettings) } : [],
            Line,
            new(Words.Of("bar.menu.capture.off"), "\uED1A", () =>
            {
                preferences.SetBarCapture(false);
                queue.TryEnqueue(() => Log.Guard(Follow));
            }),
        ],
        NoticeKey when notices?.Current is { } notice =>
        [
            new(Words.Of("panel.notice.open"), "\uE8A7", () => OpenNotice(notice), Off: notice.Target == null),
            new(Words.Of("panel.notice.dismiss"), "\uE711", () => notices?.Remove(notice)),
            Line,
            Page(Words.Of("bar.notifications"), Bell, Notifications),
            new(Words.Of("bar.menu.notices.off"), "\uED1A", () =>
            {
                preferences.SetBarNotices(false);
                queue.TryEnqueue(() => Log.Guard(Follow));
            }),
        ],
        NetworkKey =>
        [
            Page(Words.Of("bar.menu.networks"), "\uE701", "ms-availablenetworks:"),
            new(Words.Of("bar.quickSettings"), "\uE9E9", () => docks.Run(Words.Of("bar.quickSettings"), QuickSettings.Open)),
            Line,
            Page(Words.Of("bar.menu.network"), "\uE713", "ms-settings:network"),
        ],
        SoundKey =>
        [
            new(Words.Of(volumeState.Muted ? "panel.unmute" : "panel.mute"), volumeState.Muted ? "\uE767" : "\uE74F", () => Mute(!volumeState.Muted), Off: !volumeState.Available),
            Line,
            Page(Words.Of("bar.menu.mixer"), "\uE9E9", "ms-settings:apps-volume"),
            Page(Words.Of("bar.menu.sound"), "\uE713", SoundSettings),
        ],
        BrightnessKey =>
        [
            Page(Words.Of("bar.menu.nightLight"), "\uE708", "ms-settings:nightlight"),
            Page(Words.Of("bar.menu.display"), "\uE713", DisplaySettings),
        ],
        BatteryKey =>
        [
            .. batteryState == null ? Array.Empty<Choice>() : [Page(Words.Of("bar.menu.saver"), "\uE863", "ms-settings:batterysaver")],
            Page(Words.Of("bar.menu.power"), "\uE713", PowerSettings),
        ],
        ClockKey =>
        [
            .. IsOn(BarItem.Island) ? new[] { TimerChoice(bar) } : [],
            Page(Words.Of("bar.notifications"), "\uEA8F", Notifications),
            Page(Words.Of("bar.menu.date"), "\uE713", "ms-settings:dateandtime"),
        ],
        _ => [.. IsOn(BarItem.Island) ? new[] { TimerChoice(bar) } : [], Page(Words.Of("bar.menu.taskManager"), "\uE9D9", TaskManager)],
    };

    public static BarItem? ItemOf(string? key) => key switch
    {
        _ when key?.StartsWith(TrayPrefix, StringComparison.Ordinal) == true => BarItem.Tray,
        AppKey => BarItem.App, IslandKey => BarItem.Island, ArrowKey => BarItem.Tray, ProcessorKey => BarItem.Processor, MemoryKey => BarItem.Memory, DriveKey => BarItem.Drive, DownloadKey => BarItem.Download, UploadKey => BarItem.Upload, WeatherKey => BarItem.Weather, KeyboardKey => BarItem.Keyboard, BluetoothKey => BarItem.Bluetooth, NetworkKey => BarItem.Network,
        SoundKey => BarItem.Sound, BrightnessKey => BarItem.Brightness, BatteryKey => BarItem.Battery, ClockKey => BarItem.Clock, _ => null,
    };

    void ShowMenu(BarWindow bar, string? key, bool keys)
    {
        List<Choice> all = [.. Choices(bar, key)];
        if (all.Count > 0) all.Add(Line);
        if (ItemOf(key) is { } item) all.Add(new(Words.Of("bar.menu.hide"), "\uED1A", () =>
        {
            preferences.SetBarItems(BarItems.Set(preferences.BarItems, item, false));
            queue.TryEnqueue(() => Log.Guard(Follow));
        }));
        all.Add(new(Words.Of("bar.menu.settings"), "\uE713", () => docks.OpenSettings(SettingsProcess.MenuBarArgument)));
        if (key == null && docks.NewVersion is { } version) all.Add(new(Words.Of("menu.update", version), "\uE896", () => docks.OpenSettings(SettingsProcess.UpdateArgument)));
        if (key == null) all.Add(new(Words.Of("bar.menu.off"), "\uE7E8", () =>
        {
            preferences.SetMenuBar(false);
            queue.TryEnqueue(docks.FollowMenuBar); // not in the middle of the bar's own message
        }));
        ShowMenu(bar, key, all);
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
        meter?.Stop();
        LeaveWeather();
        brightness?.Dispose();
        bluetooth?.Dispose();
        LeaveMedia();
        lyrics?.Dispose();
        timer?.Dispose();
        notices?.Dispose();
        devices?.Dispose();
        capture?.Dispose();
        tray?.Dispose();
        if (sound) worker?.Run(StopSound);
        worker?.Dispose();
        foreach (BarWindow bar in bars) bar.Close();
        bars.Clear();
    }
}
