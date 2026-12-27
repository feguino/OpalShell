using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>Shows each new notification for a moment. It reads them on a thread of its own.</summary>
sealed class NoticeStatus : IDisposable
{
    static readonly TimeSpan moment = TimeSpan.FromSeconds(7), more = TimeSpan.FromSeconds(2);

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly DispatcherQueueTimer gone;
    readonly Action changed;
    Notices? notices; // belongs to the worker
    volatile bool pending, disposed;

    /// <summary>Null while there is nothing new.</summary>
    public Notice? Current { get; private set; }
    /// <summary>The icon of the app, for the bar and for the panel. Null if it has none.</summary>
    public (IconImage Small, IconImage Large)? Icon { get; private set; }

    /// <param name="load">Finds the icons of an app, and gives them back later on this thread.</param>
    /// <param name="inUse">Whether the user is just looking at it, so that it has to stay.</param>
    /// <param name="changed">Called when there is something new to show.</param>
    public NoticeStatus(Action<string, Action<(IconImage, IconImage)>> load, Func<bool> inUse, Action changed)
    {
        this.changed = changed;
        gone = queue.CreateTimer();
        gone.IsRepeating = false;
        gone.Tick += (_, _) => Log.Guard(() =>
        {
            if (disposed) return;
            if (inUse()) { gone.Interval = more; gone.Start(); }
            else Set(null, null);
        });
        worker.Run(() => Try(() =>
        {
            notices = new Notices();
            notices.Changed += () =>
            {
                if (pending) return; // several can come at once
                pending = true;
                worker.Run(() =>
                {
                    Thread.Sleep(50);
                    pending = false;
                    Try(() => Read(load));
                });
            };
            if (Notices.MustAsk) queue.TryEnqueue(() => Log.Guard(Notices.Ask));
        }));
    }

    static void Try(Action what)
    {
        try { what(); }
        catch (Exception ex) when (ex is COMException or TimeoutException or Win32Exception) { Log.Write($"notifications: {ex.Message}"); }
    }

    void Read(Action<string, Action<(IconImage, IconImage)>> load)
    {
        if (disposed || notices!.Read() is not { } notice) return;
        queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed) return;
            if (notice.Target == null) Show(null); else load(notice.Target, icons => Show(icons));
        }));

        void Show((IconImage, IconImage)? icon)
        {
            if (disposed) return;
            gone.Stop();
            Set(notice, icon);
            gone.Interval = moment;
            gone.Start();
        }
    }

    void Set(Notice? notice, (IconImage, IconImage)? icon)
    {
        (Current, Icon) = (notice, icon);
        changed();
    }

    /// <summary>The user is done with it: Windows may forget it too.</summary>
    public void Remove(Notice notice)
    {
        worker.Run(() => Try(() => Notices.Remove(notice.Id)));
        if (Current?.Id != notice.Id) return; // another has come meanwhile
        gone.Stop();
        Set(null, null);
    }

    public void Dispose()
    {
        disposed = true;
        gone.Stop();
        worker.Run(() => notices?.Dispose());
        worker.Dispose();
    }
}
