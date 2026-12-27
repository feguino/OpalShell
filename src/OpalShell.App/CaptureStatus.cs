using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>The apps that are using a microphone or a camera. It listens on a thread of its own.</summary>
sealed class CaptureStatus : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error, ApartmentState.MTA); // Windows tells of new recordings only there
    readonly Action<bool> changed;
    Capture? capture; // belongs to the worker
    volatile bool pending, disposed;

    public CaptureUses Uses { get; private set; } = CaptureUses.None;

    /// <param name="changed">Called with whether something is in use that wasn't before.</param>
    public CaptureStatus(Action<bool> changed)
    {
        this.changed = changed;
        worker.Run(() => Try(() =>
        {
            capture = new Capture(Log.Write);
            capture.Changed += () =>
            {
                if (pending) return; // several come at once
                pending = true;
                worker.Run(() => { Thread.Sleep(200); pending = false; Try(Read); });
            };
            Read();
        }));
    }

    static void Try(Action what)
    {
        try { what(); }
        catch (COMException ex) { Log.Write($"microphone and camera: {ex.Message}"); }
    }

    void Read()
    {
        if (disposed || capture == null) return;
        CaptureUses now = capture.Read();
        queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed || now.Same(Uses)) return;
            bool more = now.IsMoreThan(Uses);
            Uses = now;
            changed(more);
        }));
    }

    public void Dispose()
    {
        disposed = true;
        worker.Run(() => capture?.Dispose());
        worker.Dispose();
    }
}
