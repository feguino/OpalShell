using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// Keeps the list of apps and their icons ready while there is a way to open the launcher, so that it opens at once.
/// </summary>
sealed class AppLauncher : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly DockGroup docks;
    readonly Preferences preferences;
    readonly AppIcons icons;
    readonly ShellWorker worker = new(Log.Error); // its own: loading every icon takes seconds, and the dock must not wait for that
    readonly InstalledApps source;
    readonly AppUse use;
    AppSearch search = new([]);
    readonly Dictionary<string, IconImage> pictures = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> asked = new(StringComparer.OrdinalIgnoreCase); // pictures that are loaded, or will be
    IconStyle style;
    LauncherWindow? window;
    bool listed;
    volatile bool disposed;

    /// <param name="scale">Of the screen it will probably open on.</param>
    public AppLauncher(DockGroup docks, Preferences preferences, AppIcons icons, double scale)
    {
        (this.docks, this.preferences, this.icons) = (docks, preferences, icons);
        UseStyle(scale);
        use = new AppUse(Path.Combine(preferences.Folder, "app-use.json"), Log.Write);
        source = new InstalledApps(worker, Log.Error);
        source.Changed += () => queue.TryEnqueue(() => Log.Guard(Listed));
        source.Start();
    }

    /// <summary>Opens the launcher, or closes it if it is open.</summary>
    public void Toggle(Screen screen)
    {
        if (window != null) { window.Close(true); return; }
        window = new LauncherWindow(docks.Theme, screen, docks.IsPinned);
        window.Closed += () => window = null;
        window.Chosen += app =>
        {
            window?.Close(false);
            docks.Open(app);
            worker.Run(use.Add(app.Target, Today));
        };
        window.PinChosen += docks.SetPin;
        window.FoldersChanged += preferences.SetLauncherFolders;
        UseStyle(window.Scale);
        LoadPictures();
        Show();
    }

    void Show() => window?.Show(source.Apps, preferences.LauncherFolders, text => search.Find(text, app => use.Score(app, Today)), pictures.GetValueOrDefault, listed ? "No apps found" : "Looking for your apps...", DockWindow.Animations);

    static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    void Listed()
    {
        if (disposed) return;
        listed = true;
        search = new AppSearch(source.Apps);
        var now = source.Apps.Select(a => a.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string gone in asked.Where(t => !now.Contains(t)).ToList()) Drop(gone);
        LoadPictures();
        Show();
    }

    /// <summary>The user has chosen other icons for these.</summary>
    public void ReloadIcons(IEnumerable<string> targets)
    {
        foreach (string target in targets) Drop(target);
        LoadPictures();
    }

    void Drop(string target) { pictures.Remove(target); asked.Remove(target); }

    /// <summary>In another size or kind, every icon has to be loaded again.</summary>
    void UseStyle(double scale)
    {
        var wanted = new IconStyle(LauncherLayout.Create(0, default, scale).IconSize, preferences.IconSet, docks.Theme.IsDark);
        if (wanted == style) return;
        style = wanted;
        pictures.Clear();
        asked.Clear();
    }

    void LoadPictures()
    {
        IconStyle wanted = style;
        int before = asked.Count;
        foreach (InstalledApp app in source.Apps)
        {
            if (!asked.Add(app.Target)) continue;
            string? chosen = preferences.ChosenIcon(app.Target);
            worker.Run(() =>
            {
                if (disposed || wanted != style) return;
                IconImage image = icons.Load(app.Target, wanted, chosen);
                queue.TryEnqueue(() => Log.Guard(() =>
                {
                    if (disposed || wanted != style) return;
                    pictures[app.Target] = image;
                    window?.SetPicture(app.Target, image);
                }));
            });
        }
        // Reading many pictures leaves tens of megabytes behind that .NET would keep for a long time.
        if (asked.Count > before + 20) worker.Run(() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true));
    }

    public void Dispose()
    {
        disposed = true;
        window?.Close(false);
        source.Dispose();
        worker.Dispose();
    }
}
