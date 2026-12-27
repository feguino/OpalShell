using System.Runtime.InteropServices;
using System.Text;
using OpalShell.Core;
using static OpalShell.Platform.CoreAudio;

namespace OpalShell.Platform;

/// <summary>
/// Which apps are using a microphone or a camera. Windows says when that changes, so nothing is polled. It listens to no
/// sound and opens no camera. Changed is raised on Windows' own threads; everything else belongs on one ShellWorker with MTA.
/// </summary>
public sealed class Capture : IDisposable
{
    readonly IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
    readonly Listener listener;
    readonly List<IAudioSessionManager2> managers = [];
    readonly List<IAudioSessionControl2> sessions = [];
    readonly CameraListener cameras;
    ICameraMonitor? monitor;
    bool started;

    public event Action? Changed;

    /// <param name="log">Told if cameras can't be followed. Microphones can be then all the same.</param>
    public Capture(Action<string> log)
    {
        listener = new(() => Changed?.Invoke());
        cameras = new(() => Changed?.Invoke());
        Marshal.ThrowExceptionForHR(devices.RegisterEndpointNotificationCallback(listener));
        try
        {
            Marshal.ThrowExceptionForHR(MFStartup(0x20070, 1)); // MF_VERSION, without sockets
            started = true;
            Marshal.ThrowExceptionForHR(MFCreateSensorActivityMonitor(cameras, out monitor));
            Marshal.ThrowExceptionForHR(monitor!.Start());
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException or UnauthorizedAccessException) // Windows N has no media parts
        {
            log($"the use of cameras can't be followed: {ex.Message}");
        }
    }

    /// <summary>Also starts to follow microphones and recordings that are new.</summary>
    public CaptureUses Read()
    {
        var found = new List<(uint Process, bool Camera)>();
        Release();
        if (devices.EnumAudioEndpoints(Recording, 1, out IMMDeviceCollection? all) == 0 && all != null) // 1: active
        {
            all.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                if (all.Item(i, out IMMDevice? device) != 0 || device == null) continue;
                Follow(device, found);
                Marshal.ReleaseComObject(device);
            }
            Marshal.ReleaseComObject(all);
        }
        found.AddRange(cameras.Processes().Select(p => (p, true)));
        return CaptureUses.From(found.Where(f => AppWindows.IsRunning(f.Process)).Select(f => new CaptureUse(AppWindows.NameOf(f.Process) ?? "", f.Camera)));
    }

    void Follow(IMMDevice device, List<(uint, bool)> found)
    {
        if (device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, 0, out object? made) != 0 || made is not IAudioSessionManager2 manager) return;
        managers.Add(manager);
        manager.RegisterSessionNotification(listener); // before the list, so that none is missed
        if (manager.GetSessionEnumerator(out IAudioSessionEnumerator? list) != 0 || list == null) return;
        list.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            if (list.GetSession(i, out IAudioSessionControl2? session) != 0 || session == null) continue;
            sessions.Add(session);
            session.RegisterAudioSessionNotification(listener); // before the state, for the same reason
            if (session.GetState(out int state) == 0 && state == 1 && session.GetProcessId(out uint process) >= 0) found.Add((process, false)); // 1: recording now
        }
        Marshal.ReleaseComObject(list);
    }

    void Release()
    {
        foreach (IAudioSessionControl2 session in sessions)
        {
            session.UnregisterAudioSessionNotification(listener);
            Marshal.ReleaseComObject(session);
        }
        foreach (IAudioSessionManager2 manager in managers)
        {
            manager.UnregisterSessionNotification(listener);
            Marshal.ReleaseComObject(manager);
        }
        sessions.Clear();
        managers.Clear();
    }

    public void Dispose()
    {
        devices.UnregisterEndpointNotificationCallback(listener);
        Release();
        Marshal.ReleaseComObject(devices);
        if (monitor != null)
        {
            monitor.Stop();
            Marshal.ReleaseComObject(monitor);
            monitor = null;
        }
        if (started) MFShutdown();
        started = false;
    }

    sealed class Listener(Action changed) : IMMNotificationClient, IAudioSessionNotification, IAudioSessionEvents
    {
        public int OnDeviceStateChanged(string id, int state) { changed(); return 0; }
        public int OnDeviceAdded(string id) => 0; // its state changes too
        public int OnDeviceRemoved(string id) => 0;
        public int OnDefaultDeviceChanged(int flow, int role, string? id) => 0;
        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;

        public int OnSessionCreated(nint session) { changed(); return 0; }

        public int OnDisplayNameChanged(nint name, nint context) => 0;
        public int OnIconPathChanged(nint path, nint context) => 0;
        public int OnSimpleVolumeChanged(float level, int muted, nint context) => 0;
        public int OnChannelVolumeChanged(int channels, nint levels, int channel, nint context) => 0;
        public int OnGroupingParamChanged(nint group, nint context) => 0;
        public int OnStateChanged(int state) { changed(); return 0; }
        public int OnSessionDisconnected(int reason) { changed(); return 0; }
    }

    /// <summary>Keeps who uses each camera, because Windows only tells of those that have changed.</summary>
    sealed class CameraListener(Action changed) : ICameraReportsListener
    {
        readonly Dictionary<string, List<uint>> users = [];

        public IReadOnlyList<uint> Processes() { lock (users) return users.Values.SelectMany(p => p).Distinct().ToList(); }

        public int OnActivitiesReport(ICameraReports reports)
        {
            reports.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                if (reports.GetActivityReport(i, out ICameraReport? report) != 0 || report == null) continue;
                var link = new StringBuilder(1024);
                report.GetSymbolicLink(link, (uint)link.Capacity, out _);
                report.GetProcessCount(out uint processes);
                var now = new List<uint>();
                for (uint p = 0; p < processes; p++)
                    if (report.GetProcessActivity(p, out ICameraUser? user) == 0 && user != null && user.GetStreamingState(out bool on) == 0 && on && user.GetProcessId(out uint process) == 0) now.Add(process);
                lock (users) users[link.ToString()] = now;
            }
            changed();
            return 0;
        }
    }

    // The unused methods hold their place in the interfaces.
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? list);
        [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification listener);
        [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification listener);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int i, out IAudioSessionControl2? session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        void GetDisplayName();
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents listener);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents listener);
        void GetSessionIdentifier();
        void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint process);
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionNotification { [PreserveSig] int OnSessionCreated(nint session); }

    [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEvents
    {
        [PreserveSig] int OnDisplayNameChanged(nint name, nint context);
        [PreserveSig] int OnIconPathChanged(nint path, nint context);
        [PreserveSig] int OnSimpleVolumeChanged(float level, int muted, nint context);
        [PreserveSig] int OnChannelVolumeChanged(int channels, nint levels, int channel, nint context);
        [PreserveSig] int OnGroupingParamChanged(nint group, nint context);
        [PreserveSig] int OnStateChanged(int state);
        [PreserveSig] int OnSessionDisconnected(int reason);
    }

    // IMFSensorActivityMonitor and what belongs to it.
    [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICameraMonitor
    {
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
    }

    [ComImport, Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICameraReportsListener { [PreserveSig] int OnActivitiesReport(ICameraReports reports); }

    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICameraReports
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetActivityReport(uint i, out ICameraReport? report);
    }

    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICameraReport
    {
        void GetFriendlyName();
        [PreserveSig] int GetSymbolicLink([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder link, uint room, out uint written);
        [PreserveSig] int GetProcessCount(out uint count);
        [PreserveSig] int GetProcessActivity(uint i, out ICameraUser? user);
    }

    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICameraUser
    {
        [PreserveSig] int GetProcessId(out uint process);
        [PreserveSig] int GetStreamingState([MarshalAs(UnmanagedType.Bool)] out bool on);
    }

    [DllImport("mfplat")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat")] static extern int MFShutdown();
    [DllImport("mfsensorgroup")] static extern int MFCreateSensorActivityMonitor(ICameraReportsListener listener, out ICameraMonitor? monitor);
}
