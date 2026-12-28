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
    (string Name, string Picture) user = (Environment.UserName, "");
    const string UserPicture = @"opalshell:user\"; // followed by its file
    IconStyle style;
    LauncherWindow? window;
    bool listed;
    volatile bool disposed;

    public bool IsOpen => window != null;
    /// <summary>It has opened or closed.</summary>
    public event Action? Toggled;

    /// <param name="scale">Of the screen it will probably open on.</param>
    public AppLauncher(DockGroup docks, Preferences preferences, double scale)
    {
        (this.docks, this.preferences) = (docks, preferences);
        UseStyle(scale);
        use = new AppUse(Path.Combine(preferences.Folder, "app-use.json"), Log.Write);
        source = new InstalledApps(worker, Log.Error);
        source.Changed += () => queue.TryEnqueue(() => Log.Guard(Listed));
        source.Start();
        worker.Run(() =>
        {
            string name = Account.Name();
            queue.TryEnqueue(() => { if (!disposed) Log.Guard(() => { user.Name = name; Show(); }); });
        });
    }

    /// <summary>Opens the launcher, or closes it if it is open.</summary>
    public void Toggle(Screen screen)
    {
        if (window != null) { window.Close(true); return; }
        window = new LauncherWindow(docks.Theme, screen, preferences.LauncherLook, docks.IsPinned);
        window.Closed += () => { window = null; Toggled?.Invoke(); };
        window.Chosen += app =>
        {
            window?.Close(false);
            docks.Open(app);
            worker.Run(use.Add(app.Target, Today));
        };
        window.AdministratorChosen += app =>
        {
            window?.Close(false);
            docks.OpenAsAdministrator(app);
            worker.Run(use.Add(app.Target, Today));
        };
        window.FolderChosen += app =>
        {
            window?.Close(false);
            docks.ShowInFolder(app);
        };
        window.PinChosen += docks.SetPin;
        window.PinsChanged += preferences.SetLauncherPins;
        window.Pushed += button =>
        {
            window?.Close(false);
            if (button == LauncherButton.Settings) docks.OpenSettings();
            else if (button == LauncherButton.Account) docks.Run(Words.Of("launcher.account"), () => Platform.Launcher.Open("ms-settings:yourinfo"));
            else docks.Run(Words.Of("launcher.userFolder"), () => Platform.Launcher.Open(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        };
        window.PowerChosen += action =>
        {
            window?.Close(true);
            docks.Run(LauncherWindow.PowerName(action), () => Power.Do(action));
        };
        UseStyle(window.Scale);
        user.Picture = Account.Picture(style.Pixels) is { } file ? UserPicture + file : "";
        LoadPictures();
        Show();
        Toggled?.Invoke();
    }

    void Show() => window?.Show(source.Apps, preferences.LauncherPins, user, text => search.Find(text, app => use.Score(app, Today)), pictures.GetValueOrDefault, listed ? Words.Of("launcher.none") : Words.Of("launcher.looking"), DockWindow.Animations);

    static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    void Listed()
    {
        if (disposed) return;
        listed = true;
        search = new AppSearch(source.Apps);
        var now = source.Apps.Select(a => a.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string gone in asked.Where(t => !now.Contains(t) && t != user.Picture).ToList()) Drop(gone);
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
        var wanted = new IconStyle(LauncherLayout.Create(0, default, scale).IconSize, preferences.IconPack, docks.Theme.IsDark, preferences.IconEdition);
        if (wanted == style) return;
        style = wanted;
        pictures.Clear();
        asked.Clear();
    }

    void LoadPictures()
    {
        IconStyle wanted = style;
        var missing = source.Apps.Where(a => asked.Add(a.Target)).Select(a => (a.Target, preferences.ChosenIcon(a.Target))).ToList();
        if (user.Picture != "" && asked.Add(user.Picture)) missing.Insert(0, (user.Picture, user.Picture[UserPicture.Length..]));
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
