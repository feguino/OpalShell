using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.App;

/// <summary>
/// The volume and the microphone, all sound devices, and a page for each device with the volume of every app. The volume shows at
/// once; the rest follows as soon as it has been read.
/// </summary>
sealed class SoundPanel : ControlPanel
{
    const string Level = "level", Microphone = "microphone", Device = "device", App = "app:";
    readonly SoundMixer mixer;
    readonly Action<int> set;
    readonly Action<bool> mute;
    readonly Action settings;
    VolumeState now;
    IReadOnlyList<SoundDevice> devices = [];
    IReadOnlyDictionary<string, IconImage?> icons = new Dictionary<string, IconImage?>();
    bool stale; // something came that couldn't be drawn while a slider was held

    public SoundPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, VolumeState now, Action<int> set, Action<bool> mute, Action settings)
        : base(theme, scale, Top + SliderRow + 6 + Foot, below, screen, cameFrom)
    {
        (this.now, this.set, this.mute, this.settings) = (now, set, mute, settings);
        mixer = new(Px(20));
        mixer.Changed += Update;
        mixer.Refused += () => { Close(false); settings(); };
        Closed += mixer.Dispose;
        mixer.Start();
    }

    public override string Title => Words.Of("settings.bar.sound");

    protected override void Fill()
    {
        if (Page != null && Open is { } device) FillPage(device); else FillAll();
    }

    SoundDevice? Open => devices.FirstOrDefault(d => d.Id == Page);
    SoundDevice? MicrophoneInUse => devices.FirstOrDefault(d => d is { Input: true, Music: true });

    void FillAll()
    {
        Heading(Title);
        Lines(() =>
        {
            if (now.Available) AddSliderLine(Level, Words.Of("panel.volume"), Symbol(now), Words.Of(now.Muted ? "panel.unmute" : "panel.mute"), () => mute(!now.Muted), now.Level, set);
            else AddNote(Words.Of("bar.sound.none"));
            if (MicrophoneInUse is { } m) AddDeviceLevel(Microphone, Words.Of("panel.sound.microphone"), m);
            AddDevices(Words.Of("panel.sound.output"), devices.Where(d => !d.Input).ToList());
            AddDevices(Words.Of("panel.sound.input"), devices.Where(d => d.Input).ToList());
        }, "settings", Words.Of("bar.menu.sound"), settings);
    }

    void AddDevices(string title, List<SoundDevice> all)
    {
        if (all.Count == 0) return;
        AddSection(title);
        foreach (SoundDevice d in all)
        {
            string use = d is { Music: true, Calls: true } ? Words.Of("panel.sound.inUse") : d.Music ? Words.Of("panel.sound.music") : d.Calls ? Words.Of("panel.sound.calls") : "";
            string id = d.Id, name = NameOf(d);
            AddLine("use:" + id, name, SymbolOf(d), () => { if (!d.Music || !d.Calls) mixer.Choose(id, !d.Music, !d.Calls); }, use, use != "",
                more: (Words.Of("panel.sound.more", name), () => OpenPage(id, "use:" + id + More, name)));
        }
    }

    void FillPage(SoundDevice d)
    {
        Heading(NameOf(d), 0);
        Lines(() =>
        {
            AddDeviceLevel(Device, Words.Of("panel.volume"), d);
            AddUse("music", Words.Of("panel.sound.use.music"), "\uE8D6", d.Music);
            AddUse("calls", Words.Of("panel.sound.use.calls"), "\uE717", d.Calls);
            AddSection(Words.Of("panel.sound.apps"));
            if (d.Apps.Count == 0) AddNote(Words.Of("panel.sound.noApps"));
            foreach (SoundApp app in d.Apps)
            {
                string name = app.Key == SoundApp.System ? Words.Of("panel.sound.system") : app.Name == "" ? Words.Of("bar.capture.unknown") : app.Name;
                AddSliderLine(App + app.Key, name, app.Muted ? "\uE74F" : app.Key == SoundApp.System ? "\uE770" : "\uECAA", Words.Of(app.Muted ? "panel.unmute.one" : "panel.mute.one", name),
                    () => mixer.Mute(d.Id, app.Key, !app.Muted), app.Level, level => mixer.Set(d.Id, app.Key, level), caption: name, picture: app.Muted ? null : icons.GetValueOrDefault(app.Key));
            }
        }, "settings", Words.Of("bar.menu.sound"), settings);

        void AddUse(string key, string text, string symbol, bool on) =>
            AddLine(key, text, symbol, () => { if (!on) mixer.Choose(d.Id, key == "music", key == "calls"); }, on ? Words.Of("panel.sound.inUse") : "", on);
    }

    void AddDeviceLevel(string key, string name, SoundDevice d) =>
        AddSliderLine(key, name, d.Input ? d.Muted ? "\uEC54" : "\uE720" : Symbol(new(true, d.Level, d.Muted)), Words.Of(d.Muted ? "panel.unmute.one" : "panel.mute.one", key == Device ? NameOf(d) : name),
            () => mixer.Mute(d.Id, null, !d.Muted), d.Level, level => mixer.Set(d.Id, null, level));

    static string NameOf(SoundDevice d) => d.Name == "" ? Words.Of("panel.sound.unnamed") : d.Name;

    static string SymbolOf(SoundDevice d) => d.Kind switch
    {
        SoundKind.Headphones => "\uE7F6", SoundKind.Headset => "\uE95B", SoundKind.Screen => "\uE7F4", SoundKind.Microphone => "\uE720", _ => "\uE7F5",
    };

    public static string Symbol(VolumeState v) => !v.Available || v.Muted ? "\uE74F" : v.Level == 0 ? "\uE992" : v.Level < 34 ? "\uE993" : v.Level < 67 ? "\uE994" : "\uE995";

    /// <summary>The volume has changed, here or somewhere else.</summary>
    public void Update(VolumeState state)
    {
        bool same = Page != null || Symbol(state) == Symbol(now) && state.Available == now.Available && state.Muted == now.Muted;
        now = state;
        Draw(same);
    }

    void Update(IReadOnlyList<SoundDevice> found, IReadOnlyDictionary<string, IconImage?> pictures)
    {
        SoundDevice? before = Open;
        bool same = SoundDevice.OnlyLevelsDiffer(devices, found);
        (devices, icons) = (found, pictures);
        if (Page != null && Open == null && GoBack()) return; // the device has gone
        if (same && before is { Input: false } && Open is { } open) same = Symbol(new(true, before.Level, before.Muted)) == Symbol(new(true, open.Level, open.Muted));
        Draw(same);
    }

    void Draw(bool onlyLevels)
    {
        if (!onlyLevels && !SliderHeld) { stale = false; Refill(); return; }
        stale |= !onlyLevels;
        ShowSlider(Level, now.Level);
        if (MicrophoneInUse is { } m) ShowSlider(Microphone, m.Level);
        if (Open is not { } d) return;
        ShowSlider(Device, d.Level);
        foreach (SoundApp app in d.Apps) ShowSlider(App + app.Key, app.Level);
    }

    protected override void SliderLeft() { if (stale) Draw(false); }

    protected override void Turned(int notches) => StepSlider(Page == null ? Level : Device, notches * 2);
}
