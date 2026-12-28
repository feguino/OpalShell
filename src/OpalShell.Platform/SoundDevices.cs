using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.CoreAudio;

namespace OpalShell.Platform;

/// <summary>
/// All sound devices, and the volume of every app that uses them, for as long as this exists. Windows says when something changes,
/// so nothing is polled. Changed is raised on Windows' own threads; everything else belongs on one ShellWorker with MTA.
/// </summary>
public sealed class SoundDevices : IDisposable
{
    sealed record Sound(string Key, string Name, IAudioSessionControl2 Session, ISimpleAudioVolume Volume);
    sealed record Entry(SoundDevice Shown, IMMDevice Device, IAudioEndpointVolume Volume, IAudioSessionManager2? Manager, List<Sound> Sounds);

    readonly IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
    readonly Listener listener;
    readonly List<Entry> entries = [];
    readonly Dictionary<uint, (string Key, string Name)> apps = []; // by process, as looking them up is slow
    volatile bool moved = true; // something has come or gone, so everything is read again

    public event Action? Changed;

    public SoundDevices()
    {
        listener = new(all => { moved |= all; Changed?.Invoke(); });
        Marshal.ThrowExceptionForHR(devices.RegisterEndpointNotificationCallback(listener));
    }

    /// <summary>Also starts to follow what is new.</summary>
    public IReadOnlyList<SoundDevice> Read()
    {
        if (moved)
        {
            moved = false; // before reading, so that nothing is missed
            Release();
            foreach (int flow in (int[])[Render, Recording]) Find(flow);
        }
        return entries.Select(Now).OrderBy(d => d.Input).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Id, StringComparer.Ordinal).ToList();
    }

    static SoundDevice Now(Entry e)
    {
        e.Volume.GetMasterVolumeLevelScalar(out float level);
        e.Volume.GetMute(out bool muted);
        return e.Shown with { Level = Hundredths(level), Muted = muted, Apps = SoundApp.Join(e.Sounds.Select(One)) };

        static SoundApp One(Sound s)
        {
            s.Volume.GetMasterVolume(out float level);
            s.Volume.GetMute(out bool muted);
            return new(s.Key, s.Name, Hundredths(level), muted);
        }
    }

    static int Hundredths(float level) => (int)Math.Round(level * 100);

    void Find(int flow)
    {
        string? music = DefaultId(devices, flow, Multimedia), calls = DefaultId(devices, flow, Communications);
        if (devices.EnumAudioEndpoints(flow, 1, out IMMDeviceCollection? all) != 0 || all == null) return; // 1: active
        all.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            if (all.Item(i, out IMMDevice? device) != 0 || device == null) continue;
            if (device.GetId(out string? id) != 0 || id == null || device.Activate(typeof(IAudioEndpointVolume).GUID, AllContexts, 0, out object? made) != 0 || made is not IAudioEndpointVolume volume)
            {
                Marshal.ReleaseComObject(device); // it has just gone
                continue;
            }
            volume.RegisterControlChangeNotify(listener);
            var (name, kind) = About(device, flow);
            var entry = new Entry(new(id, name, kind, flow == Recording, 0, false, id == music, id == calls, []), device, volume,
                device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, 0, out object? found) == 0 ? found as IAudioSessionManager2 : null, []);
            entries.Add(entry);
            if (entry.Manager != null) Follow(entry.Manager, entry.Sounds);
        }
        Marshal.ReleaseComObject(all);
    }

    void Follow(IAudioSessionManager2 manager, List<Sound> sounds)
    {
        manager.RegisterSessionNotification(listener); // before the list, so that none is missed
        if (manager.GetSessionEnumerator(out IAudioSessionEnumerator? list) != 0 || list == null) return;
        list.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            if (list.GetSession(i, out IAudioSessionControl2? session) != 0 || session == null) continue;
            bool system = session.IsSystemSoundsSession() == 0;
            session.GetProcessId(out uint process);
            if (session.GetState(out int state) != 0 || state == 2 || session is not ISimpleAudioVolume volume || !system && !AppWindows.IsRunning(process)) // 2: it is over
            {
                Marshal.ReleaseComObject(session);
                continue;
            }
            session.RegisterAudioSessionNotification(listener);
            var (key, name) = system ? (SoundApp.System, "") : AppOf(process);
            sounds.Add(new(key, name, session, volume));
        }
        Marshal.ReleaseComObject(list);
    }

    (string Key, string Name) AppOf(uint process)
    {
        if (!apps.TryGetValue(process, out var app))
            apps[process] = app = AppWindows.AppOf(process) is { } found ? (found.Target, Foreign.Name(found.Name, 60)) : ("process " + process, "");
        return app;
    }

    static (string, SoundKind) About(IMMDevice device, int flow)
    {
        string name = "";
        int form = -1;
        if (device.OpenPropertyStore(0, out AppWindows.IPropertyStore? about) == 0 && about != null)
        {
            name = Foreign.Name(AppWindows.Text(about, new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14) ?? "", 80); // PKEY_Device_FriendlyName
            form = AppWindows.Number(about, new("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"), 0) ?? -1; // PKEY_AudioEndpoint_FormFactor
            Marshal.ReleaseComObject(about);
        }
        SoundKind kind = form switch { 1 => SoundKind.Speakers, 3 => SoundKind.Headphones, 4 => SoundKind.Microphone, 5 or 6 => SoundKind.Headset, 9 => SoundKind.Screen, _ => flow == Recording ? SoundKind.Microphone : SoundKind.Other };
        return (name, kind);
    }

    // ---------- changes ----------

    /// <param name="level">0 to 100.</param>
    /// <param name="app">Its key, or null for the device itself.</param>
    public void Set(string device, string? app, int level)
    {
        float to = Math.Clamp(level, 0, 100) / 100f;
        if (EntryOf(device) is not { } e) return;
        bool heard = level > 0 && !e.Shown.Input; // or the change would not be heard; but a microphone never turns on by itself
        if (app == null)
        {
            e.Volume.SetMasterVolumeLevelScalar(to, 0);
            if (heard) e.Volume.SetMute(false, 0);
        }
        else foreach (Sound sound in Of(e, app))
        {
            sound.Volume.SetMasterVolume(to, 0);
            if (heard) sound.Volume.SetMute(false, 0);
        }
    }

    public void Mute(string device, string? app, bool on)
    {
        if (EntryOf(device) is not { } e) return;
        if (app == null) e.Volume.SetMute(on, 0);
        else foreach (Sound sound in Of(e, app)) sound.Volume.SetMute(on, 0);
    }

    /// <summary>Makes a device the one in use.</summary>
    /// <returns>False if Windows didn't let it. If the device has gone meanwhile, there is nothing to do.</returns>
    public bool Choose(string device, bool music, bool calls)
    {
        if (EntryOf(device) is not { } e) return true;
        int flow = e.Shown.Input ? Recording : Render;
        return (!music || SoundChoice.Set(devices, device, flow, Multimedia)) && (!calls || SoundChoice.Set(devices, device, flow, Communications));
    }

    Entry? EntryOf(string device) => entries.Find(e => e.Shown.Id == device);
    static IEnumerable<Sound> Of(Entry e, string app) => e.Sounds.Where(s => s.Key.Equals(app, StringComparison.OrdinalIgnoreCase));

    void Release()
    {
        foreach (Entry e in entries)
        {
            foreach (Sound sound in e.Sounds)
            {
                sound.Session.UnregisterAudioSessionNotification(listener);
                Marshal.ReleaseComObject(sound.Session);
            }
            if (e.Manager != null)
            {
                e.Manager.UnregisterSessionNotification(listener);
                Marshal.ReleaseComObject(e.Manager);
            }
            e.Volume.UnregisterControlChangeNotify(listener);
            Marshal.ReleaseComObject(e.Volume);
            Marshal.ReleaseComObject(e.Device);
        }
        entries.Clear();
    }

    public void Dispose()
    {
        devices.UnregisterEndpointNotificationCallback(listener);
        Release();
        Marshal.ReleaseComObject(devices);
    }

    /// <param name="changed">Told whether something has come or gone. Otherwise only levels have changed.</param>
    sealed class Listener(Action<bool> changed) : IMMNotificationClient, IAudioSessionNotification, IAudioSessionEvents, IAudioEndpointVolumeCallback
    {
        int Tell(bool all) { changed(all); return 0; }

        public int OnDeviceStateChanged(string id, int state) => Tell(true);
        public int OnDeviceAdded(string id) => 0; // its state changes too
        public int OnDeviceRemoved(string id) => 0;
        public int OnDefaultDeviceChanged(int flow, int role, string? id) => Tell(true);
        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;

        public int OnNotify(nint data) => Tell(false);

        public int OnSessionCreated(nint session) => Tell(true);

        public int OnDisplayNameChanged(nint name, nint context) => 0;
        public int OnIconPathChanged(nint path, nint context) => 0;
        public int OnSimpleVolumeChanged(float level, int muted, nint context) => Tell(false);
        public int OnChannelVolumeChanged(int channels, nint levels, int channel, nint context) => 0;
        public int OnGroupingParamChanged(nint group, nint context) => 0;
        public int OnStateChanged(int state) => state == 2 ? Tell(true) : 0; // 2: it is over
        public int OnSessionDisconnected(int reason) => Tell(true);
    }
}
