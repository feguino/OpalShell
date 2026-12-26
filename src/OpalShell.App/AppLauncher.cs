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
    public AppLauncher(DockGroup docks, Preferences preferences, double scale)
    {
        (this.docks, this.preferences) = (docks, preferences);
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
        var missing = source.Apps.Where(a => asked.Add(a.Target)).Select(a => (a.Target, preferences.ChosenIcon(a.Target))).ToList();
        if (missing.Count == 0) return;
        worker.Run(() => IconProcess.Load(preferences.Folder, missing, wanted, Loaded, () => disposed || wanted != style));

        void Loaded(string target, IconImage image) => queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed || wanted != style) return;
            pictures[target] = image;
            window?.SetPicture(target, image);
        }));
    }

    public void Dispose()
    {
        disposed = true;
        window?.Close(false);
        source.Dispose();
        worker.Dispose();
    }
}
