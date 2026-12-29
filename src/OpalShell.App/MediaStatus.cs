using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// Follows what is playing, on a thread of its own, as players can be slow to answer. The status island and the widgets share one:
/// see DockGroup.UseMedia.
/// </summary>
sealed class MediaStatus : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly DispatcherQueueTimer gone, rest;
    int size; // in use now, by the UI thread
    int wantedSize; // these four belong to the worker
    Media? media;
    byte[]? file;
    IconImage? cover;
    volatile bool pending, disposed;
    long wantedPlace = -1; // still to be set

    /// <summary>Null while nothing is playing or paused.</summary>
    public MediaState? State { get; private set; }
    /// <summary>For the panel.</summary>
    public IconImage? Cover { get; private set; }
    /// <summary>It has been paused for a while, so the wave at rest is enough.</summary>
    public bool Compact { get; private set; }

    /// <summary>There is something new to show.</summary>
    public event Action? Changed;
    /// <summary>Whether the user is just looking at the status island, so that it has to stay as it is.</summary>
    public Func<bool>? InUse { get; set; }

    public MediaStatus()
    {
        gone = queue.CreateTimer();
        gone.Interval = TimeSpan.FromSeconds(2); // some players say for a moment, between two tracks, that they have none
        gone.IsRepeating = false;
        gone.Tick += (_, _) => { if (!disposed && State != null) { (State, Cover, Compact) = (null, null, false); Tell(); } };
        rest = queue.CreateTimer();
        rest.Interval = TimeSpan.FromSeconds(3); // a short pause changes nothing
        rest.IsRepeating = false;
        rest.Tick += (_, _) => Log.Guard(() =>
        {
            if (disposed || State is not { Playing: false }) return;
            if (InUse?.Invoke() == true) { rest.Start(); return; }
            Compact = true;
            Tell();
        });
        worker.Run(() =>
        {
            media = new Media();
            media.Changed += () =>
            {
                if (pending) return; // several come for one change
                pending = true;
                worker.Run(() => { Thread.Sleep(100); pending = false; Read(); });
            };
            Read();
        });
    }

    /// <summary>One that fails must not keep the news from the others.</summary>
    void Tell() { foreach (Action one in Changed?.GetInvocationList() ?? []) Log.Guard(one); }

    /// <param name="size">Of the cover, in pixels.</param>
    public void Fit(int size)
    {
        if (this.size == size) return;
        this.size = size;
        worker.Run(() =>
        {
            (wantedSize, file, cover) = (size, null, null); // made again from the file
            if (media != null) Read();
        });
    }

    void Read()
    {
        MediaState? now = null;
        try { now = media!.Read(); }
        catch (Exception ex) when (ex is COMException or TimeoutException) { Log.Write($"media player: {ex.Message}"); }
        if (now != null && !(media!.Cover ?? []).AsSpan().SequenceEqual(file ?? []))
        {
            file = media.Cover;
            cover = file != null && ImageFile.Cover(file, wantedSize) is [var one] ? one : null;
        }
        IconImage? its = cover;
        queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed) return;
            if (now == null) { if (State != null) gone.Start(); return; }
            gone.Stop();
            if (now == State && its == Cover) return;
            if (now.Playing || now.Text != State?.Text) // another title is worth reading, even in a pause
            {
                Compact = false;
                rest.Stop();
            }
            if (!now.Playing && !Compact && !rest.IsRunning) rest.Start(); // some players tell the same again and again
            (State, Cover) = (now, its);
            Tell();
        }));
    }

    void Ask(Action<Media> what) => worker.Run(() =>
    {
        if (media == null) return;
        try { what(media); }
        catch (Exception ex) when (ex is COMException or TimeoutException) { Log.Write($"media player: {ex.Message}"); }
    });

    public void Toggle() => Ask(m => m.Toggle());
    public void Previous() => Ask(m => m.Previous());
    public void Next() => Ask(m => m.Next());
    public void Shuffle(bool on) => Ask(m => m.Shuffle(on));
    public void Repeat(MediaRepeat mode) => Ask(m => m.Repeat(mode));

    /// <summary>Only the latest of several places is used.</summary>
    public void Seek(TimeSpan place)
    {
        if (Interlocked.Exchange(ref wantedPlace, place.Ticks) < 0) Ask(m => m.Seek(new(Interlocked.Exchange(ref wantedPlace, -1))));
    }

    public void Dispose()
    {
        disposed = true;
        gone.Stop();
        rest.Stop();
        worker.Run(() => media?.Dispose());
        worker.Dispose();
    }
}
