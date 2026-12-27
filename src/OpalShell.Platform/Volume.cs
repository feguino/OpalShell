using System.Runtime.InteropServices;
using static OpalShell.Platform.CoreAudio;

namespace OpalShell.Platform;

/// <param name="Level">0 to 100.</param>
public readonly record struct VolumeState(bool Available, int Level, bool Muted);

/// <summary>
/// The volume of the sound device in use. Windows says when it changes, so nothing is polled. Changed is raised on Windows' own
/// threads; everything else belongs on a ShellWorker, because the sound service can be slow.
/// </summary>
public sealed class Volume : IDisposable
{
    readonly IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
    readonly DeviceListener deviceListener;
    readonly LevelListener levelListener;
    IAudioEndpointVolume? endpoint;

    /// <summary>The level has changed.</summary>
    public event Action? Changed;
    /// <summary>Another device is in use. Call Connect.</summary>
    public event Action? DeviceChanged;

    public Volume()
    {
        deviceListener = new(() => DeviceChanged?.Invoke());
        levelListener = new(() => Changed?.Invoke());
        Marshal.ThrowExceptionForHR(devices.RegisterEndpointNotificationCallback(deviceListener));
        Connect();
    }

    /// <summary>Follows the device that is in use now.</summary>
    public void Connect()
    {
        Release();
        if (devices.GetDefaultAudioEndpoint(Render, Multimedia, out IMMDevice? device) != 0 || device == null) return; // no sound device
        try
        {
            if (device.Activate(typeof(IAudioEndpointVolume).GUID, AllContexts, 0, out object? found) != 0) return;
            endpoint = found as IAudioEndpointVolume;
            endpoint?.RegisterControlChangeNotify(levelListener);
        }
        finally { Marshal.ReleaseComObject(device); }
    }

    public VolumeState Read() => endpoint is { } e && e.GetMasterVolumeLevelScalar(out float level) == 0 && e.GetMute(out bool muted) == 0
        ? new(true, (int)Math.Round(level * 100), muted) : default;

    /// <summary>Makes it louder or quieter.</summary>
    /// <param name="by">In hundredths.</param>
    public void Step(int by)
    {
        if (endpoint is { } e && Read() is { Available: true } now) e.SetMasterVolumeLevelScalar(Math.Clamp(now.Level + by, 0, 100) / 100f, 0);
    }

    /// <param name="level">0 to 100.</param>
    public void Set(int level)
    {
        if (endpoint is not { } e) return;
        e.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 100) / 100f, 0);
        if (level > 0) e.SetMute(false, 0); // or the change would not be heard
    }

    public void Mute(bool on) => endpoint?.SetMute(on, 0);

    void Release()
    {
        if (endpoint == null) return;
        endpoint.UnregisterControlChangeNotify(levelListener);
        Marshal.ReleaseComObject(endpoint);
        endpoint = null;
    }

    public void Dispose()
    {
        devices.UnregisterEndpointNotificationCallback(deviceListener);
        Release();
        Marshal.ReleaseComObject(devices);
    }

    sealed class LevelListener(Action changed) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(nint data) { changed(); return 0; }
    }

    sealed class DeviceListener(Action changed) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string id, int state) => 0;
        public int OnDeviceAdded(string id) => 0;
        public int OnDeviceRemoved(string id) => 0;
        public int OnDefaultDeviceChanged(int flow, int role, string? id) { if (flow == Render && role == Multimedia) changed(); return 0; }
        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;
    }

    // The unused methods hold their place in the interface.
    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(nint data); }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
        void GetChannelCount();
        void SetMasterVolumeLevel();
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint context);
        void GetMasterVolumeLevel();
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel();
        void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();
        void GetChannelVolumeLevelScalar();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, nint context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
