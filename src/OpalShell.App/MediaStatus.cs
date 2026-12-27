using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <param name="Small">For the bar.</param>
/// <param name="Large">For the panel.</param>
sealed record MediaCover(IconImage Small, IconImage Large);

/// <summary>Follows what is playing, on a thread of its own, as players can be slow to answer.</summary>
sealed class MediaStatus : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly DispatcherQueueTimer gone, rest;
    readonly Action changed;
    readonly int small, large;
    Media? media; // these three belong to the worker
    byte[]? file;
    MediaCover? cover;
    volatile bool pending, disposed;
    long wantedPlace = -1; // still to be set

    /// <summary>Null while nothing is playing or paused.</summary>
    public MediaState? State { get; private set; }
    public MediaCover? Cover { get; private set; }
    /// <summary>It has been paused for a while, so the cover alone is enough.</summary>
    public bool Compact { get; private set; }

    /// <param name="small">The size of the cover in the bar, in pixels.</param>
    /// <param name="inUse">Whether the user is just looking at it, so that it has to stay as it is.</param>
    /// <param name="changed">Called when there is something new to show.</param>
    public MediaStatus(int small, int large, Func<bool> inUse, Action changed)
    {
        (this.small, this.large, this.changed) = (small, large, changed);
        gone = queue.CreateTimer();
        gone.Interval = TimeSpan.FromSeconds(2); // some players say for a moment, between two tracks, that they have none
        gone.IsRepeating = false;
        gone.Tick += (_, _) => { if (!disposed && State != null) { (State, Cover, Compact) = (null, null, false); Log.Guard(changed); } };
        rest = queue.CreateTimer();
        rest.Interval = TimeSpan.FromSeconds(3); // a short pause changes nothing
        rest.IsRepeating = false;
        rest.Tick += (_, _) => Log.Guard(() =>
        {
            if (disposed || State is not { Playing: false }) return;
            if (inUse()) { rest.Start(); return; }
            Compact = true;
            changed();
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

    public bool Fits(int small, int large) => (this.small, this.large) == (small, large);

    void Read()
    {
        MediaState? now = null;
        try { now = media!.Read(); }
        catch (Exception ex) when (ex is COMException or TimeoutException) { Log.Write($"media player: {ex.Message}"); }
        if (now != null && !(media!.Cover ?? []).AsSpan().SequenceEqual(file ?? []))
        {
            file = media.Cover;
            cover = file != null && ImageFile.Cover(file, small, large) is [var one, var two] ? new(one, two) : null;
        }
        MediaCover? its = cover;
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
            changed();
        }));
    }

    void Tell(Action<Media> what) => worker.Run(() =>
    {
        if (media == null) return;
        try { what(media); }
        catch (Exception ex) when (ex is COMException or TimeoutException) { Log.Write($"media player: {ex.Message}"); }
    });

    public void Toggle() => Tell(m => m.Toggle());
    public void Previous() => Tell(m => m.Previous());
    public void Next() => Tell(m => m.Next());
    public void Shuffle(bool on) => Tell(m => m.Shuffle(on));
    public void Repeat(MediaRepeat mode) => Tell(m => m.Repeat(mode));

    /// <summary>Only the latest of several places is used.</summary>
    public void Seek(TimeSpan place)
    {
        if (Interlocked.Exchange(ref wantedPlace, place.Ticks) < 0) Tell(m => m.Seek(new(Interlocked.Exchange(ref wantedPlace, -1))));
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
