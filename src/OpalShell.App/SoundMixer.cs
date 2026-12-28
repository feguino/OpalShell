using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>The sound devices and apps for the sound panel, read on a thread of its own. It exists only while that panel is open.</summary>
/// <param name="iconSize">Of the apps, in pixels.</param>
sealed class SoundMixer(int iconSize) : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error, ApartmentState.MTA);
    readonly Dictionary<string, IconImage?> icons = new(StringComparer.OrdinalIgnoreCase); // belongs to the worker, like the devices
    readonly Dictionary<(string Device, string? App), int> wanted = [];
    SoundDevices? devices;
    volatile bool pending;
    bool disposed;

    /// <summary>What there is now, and the icons of the apps by their keys.</summary>
    public event Action<IReadOnlyList<SoundDevice>, IReadOnlyDictionary<string, IconImage?>>? Changed;
    /// <summary>Windows didn't let a device be chosen.</summary>
    public event Action? Refused;

    public void Start() => worker.Run(() =>
    {
        devices = new SoundDevices();
        devices.Changed += () =>
        {
            if (pending) return; // it will read the latest
            pending = true;
            worker.Run(() => { Thread.Sleep(30); Read(); }); // several come for one change
        };
        Read();
    });

    void Read()
    {
        pending = false;
        IReadOnlyList<SoundDevice> now = devices!.Read();
        foreach (string app in now.SelectMany(d => d.Apps).Select(a => a.Key)) if (!icons.ContainsKey(app)) icons[app] = Icon(app);
        var copy = new Dictionary<string, IconImage?>(icons, icons.Comparer);
        Tell(() => Changed?.Invoke(now, copy));
    }

    IconImage? Icon(string app)
    {
        if (!Path.IsPathRooted(app) && !app.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return null; // Windows' own sounds, or an app that Windows doesn't name
        try { return ShellIcon.Load(app, iconSize); }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    void Tell(Action take) => queue.TryEnqueue(() => Log.Guard(() => { if (!disposed) take(); }));

    /// <summary>Only the latest of several values is set.</summary>
    /// <param name="app">Its key, or null for the device itself.</param>
    public void Set(string device, string? app, int level)
    {
        lock (wanted)
        {
            bool waiting = wanted.ContainsKey((device, app));
            wanted[(device, app)] = level;
            if (waiting) return;
        }
        worker.Run(() =>
        {
            int latest;
            lock (wanted) wanted.Remove((device, app), out latest);
            devices?.Set(device, app, latest);
        });
    }

    public void Mute(string device, string? app, bool on) => worker.Run(() => devices?.Mute(device, app, on));

    public void Choose(string device, bool music, bool calls) => worker.Run(() =>
    {
        if (devices?.Choose(device, music, calls) != false) return;
        Log.Write("Windows didn't let the sound device be chosen");
        Tell(() => Refused?.Invoke());
    });

    public void Dispose()
    {
        disposed = true;
        worker.Run(() => devices?.Dispose()); // after what it still has to do
        worker.Dispose();
    }
}
