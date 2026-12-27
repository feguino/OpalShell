using OpalShell.Core;
using Windows.ApplicationModel;

namespace OpalShell.Platform;

/// <summary>
/// The installed desktop and Store apps, kept up to date until disposed. Windows doesn't say when its own list changes,
/// so this watches what changes it: the Start menu's folders and the Store's packages.
/// </summary>
public sealed class InstalledApps : IDisposable
{
    // Windows takes a few seconds to update its list after an app is added, and longer on a busy PC.
    static readonly int[] waits = [2000, 3000, 7000];

    readonly ShellWorker worker;
    readonly Action<Exception> failed;
    readonly List<FileSystemWatcher> menus = [];
    readonly Timer timer;
    readonly Lock gate = new();
    PackageCatalog? packages;
    int step = -1; // before the first change
    bool disposed;

    /// <summary>Sorted by name. Empty until the first Changed.</summary>
    public IReadOnlyList<InstalledApp> Apps { get; private set; } = [];

    /// <summary>Apps has a new list. Raised on a background thread.</summary>
    public event Action? Changed;

    /// <param name="worker">Where the list is read. That takes about half a second, so not the one the dock waits for.</param>
    public InstalledApps(ShellWorker worker, Action<Exception> failed)
    {
        (this.worker, this.failed) = (worker, failed);
        timer = new Timer(_ => Next());
    }

    /// <summary>Reads the list for the first time and starts watching. Call it once, after subscribing to Changed.</summary>
    public void Start() => worker.Run(() =>
    {
        lock (gate) if (!disposed) Watch(); // first, so that nothing is missed in between
        Update();
        lock (gate)
        {
            // Once more a little later: Windows' own list may not be complete yet, for example just after signing in.
            if (disposed || step >= 0) return;
            step = waits.Length - 1;
            timer.Change(10_000, Timeout.Infinite);
        }
    });

    void Watch()
    {
        foreach (var place in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
            try
            {
                var menu = new FileSystemWatcher(Environment.GetFolderPath(place)) { IncludeSubdirectories = true };
                menus.Add(menu);
                menu.Created += (_, _) => Soon();
                menu.Deleted += (_, _) => Soon();
                menu.Renamed += (_, _) => Soon();
                menu.Changed += (_, _) => Soon();
                menu.Error += (_, _) => Soon(); // too many changes at once to name them
                menu.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException) { failed(ex); } // the rest still works
        try
        {
            packages = PackageCatalog.OpenForCurrentUser();
            packages.PackageInstalling += (_, e) => { if (e.IsComplete) Soon(); };
            packages.PackageUpdating += (_, e) => { if (e.IsComplete) Soon(); };
            packages.PackageUninstalling += (_, e) => { if (e.IsComplete) Soon(); };
        }
        catch (Exception ex) { failed(ex); }
    }

    /// <summary>Something has changed: reads the list a few times, starting again if more changes come.</summary>
    void Soon()
    {
        lock (gate)
        {
            step = 0;
            if (!disposed) timer.Change(waits[0], Timeout.Infinite);
        }
    }

    void Next()
    {
        lock (gate)
        {
            if (disposed) return;
            worker.Run(Update);
            if (++step < waits.Length) timer.Change(waits[step], Timeout.Infinite);
        }
    }

    void Update()
    {
        if (disposed) return;
        List<InstalledApp> now = List();
        if (disposed || now.Count == 0 || now.SequenceEqual(Apps)) return; // no apps at all: Explorer is restarting
        Apps = now;
        Changed?.Invoke();
    }

    /// <summary>Reads Windows' list. Takes about half a second.</summary>
    public static List<InstalledApp> List()
    {
        var found = new List<InstalledApp>();
        foreach (object entry in ShellFolder.Items("shell:AppsFolder"))
        {
            var item = (ShellName.IShellItem)entry;
            if (ShellName.Name(item, 0x80028000) is not { Length: > 0 } id || ShellName.Name(item, 0)?.Trim() is not { Length: > 0 } name) continue;
            var (opens, arguments) = ShellProgram.Link(entry);
            string target = AppWindows.AppsFolder + id;
            if (InstalledApp.IsApp(id, opens, arguments)) found.Add(new(target, name, ShellProgram.Of(target, opens, arguments), Path.IsPathFullyQualified(opens ?? "") ? opens : null, ShellProgram.Elevates(entry, opens)));
        }
        return InstalledApp.Sort(found);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            timer.Dispose();
            foreach (var menu in menus) menu.Dispose();
            packages = null;
        }
    }
}
