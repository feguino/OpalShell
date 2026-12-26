using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The docks, one for each chosen screen, and what they share. There is always at least one.</summary>
sealed class DockGroup : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly Preferences preferences;
    readonly IconSet icons;
    readonly List<DockWindow> docks = [];
    readonly WindowWatcher watcher = new();
    readonly DispatcherQueueTimer soon; // waits until the windows have stopped changing
    bool refreshing, refreshAgain, updating, disposed;

    public ShellWorker Shell { get; } = new(Log.Error);

    public DockGroup(Preferences preferences, IconSet icons)
    {
        (this.preferences, this.icons) = (preferences, icons);
        soon = queue.CreateTimer();
        soon.Interval = TimeSpan.FromMilliseconds(100);
        soon.IsRepeating = false;
        soon.Tick += (_, _) => Log.Guard(Refresh);
        watcher.Changed += soon.Start; // starts again while events keep coming
        Place();
        if (docks.Count == 0) throw new InvalidOperationException("Windows reports no screens.");
    }

    // ---------- screens ----------

    /// <summary>Follows a change of the screens, or of the choice between them.</summary>
    public void Update()
    {
        if (updating) return; // every dock hears of the same change
        updating = true;
        queue.TryEnqueue(() =>
        {
            updating = false;
            if (!disposed) Log.Guard(Place);
        });
    }

    void Place()
    {
        List<Screen> wanted = Screen.Pick(Screens.List(), preferences.Screen).ToList();
        if (wanted.Count == 0) return; // for a moment, while screens are being switched
        var spare = new Queue<DockWindow>(docks.Where(d => wanted.All(s => s.Id != d.Screen.Id)));
        bool added = false;
        foreach (Screen screen in wanted)
        {
            if ((docks.Find(d => d.Screen.Id == screen.Id) ?? (spare.TryDequeue(out var moved) ? moved : null)) is { } dock) dock.MoveTo(screen);
            else { docks.Add(new DockWindow(this, preferences, icons, screen)); added = true; }
        }
        foreach (DockWindow dock in spare)
        {
            docks.Remove(dock); // first, so closing it doesn't quit
            dock.Close();
        }
        if (added) Refresh();
    }

    // ---------- shared by all docks ----------

    /// <summary>Reads the open windows again, for every dock.</summary>
    public void Refresh()
    {
        if (disposed) return;
        if (refreshing) { refreshAgain = true; return; }
        refreshing = true;
        Shell.Run(() =>
        {
            List<AppWindow>? windows = null;
            try { windows = AppWindows.List(); }
            finally { queue.TryEnqueue(() => Refreshed(windows)); }
        });
    }

    void Refreshed(List<AppWindow>? windows)
    {
        refreshing = false;
        if (disposed) return;
        if (windows != null) ForEach(d => d.ShowWindows(windows));
        if (refreshAgain) { refreshAgain = false; Refresh(); }
    }

    public void ForEach(Action<DockWindow> action)
    {
        foreach (DockWindow dock in docks.ToList()) Log.Guard(() => action(dock));
    }

    public void Others(DockWindow self, Action<DockWindow> action) => ForEach(d => { if (d != self) action(d); });

    /// <summary>The Settings window has changed the file.</summary>
    public void Reload()
    {
        preferences.Reload();
        Place();
    }

    public void FollowWindows()
    {
        if (!preferences.FollowWindows()) return;
        ForEach(d => d.UsePreferences());
        Log.Write($"theme {preferences.ThemeId}, to match Windows");
    }

    /// <summary>Shows a slider's value before it is saved.</summary>
    public void TryOut(Adjustable measure, double value)
    {
        if (!Enum.IsDefined(measure)) return;
        preferences.TryOut(measure, value);
        ForEach(d => d.TryValue(measure));
    }

    /// <summary>A window has gone. Unless that was only its screen, OpalShell quits.</summary>
    public void Closed(DockWindow dock)
    {
        if (disposed || !docks.Contains(dock)) return;
        Dispose();
        PostQuitMessage(0);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        soon.Stop();
        watcher.Dispose();
        SettingsProcess.Close();
        foreach (DockWindow dock in docks) dock.Close();
        Shell.Dispose();
    }
}
