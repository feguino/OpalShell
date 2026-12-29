using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The appointments of the chosen calendar files, for all agendas together. They are read on another thread: when a file changes, on a new
/// day and in another time zone. Nothing about them is saved, and neither they nor the names of the files are written to the log.
/// </summary>
sealed class AgendaStatus : IDisposable
{
    static readonly TimeSpan lookAgain = TimeSpan.FromMinutes(10); // Windows doesn't tell of changes on every drive

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly List<FileSystemWatcher> watchers = []; // this and the next two belong to the worker
    readonly Dictionary<string, (DateTime Changed, long Size)> stamps = [];
    IReadOnlyList<string> watched = [];
    IReadOnlyList<string> files = [];
    DateTime day, looked;
    TimeZoneInfo? zone;
    volatile bool pending, disposed;

    /// <summary>From the start of today. Null until they have been read for the first time.</summary>
    public IReadOnlyList<Appointment>? Items { get; private set; }
    /// <summary>What the user should know about the files, or empty.</summary>
    public string Notice { get; private set; } = "";
    public bool HasFiles => files.Count > 0;

    public event Action? Changed;

    /// <summary>Call it when the settings may have changed, and each minute.</summary>
    public void Follow(IReadOnlyList<string> wanted, DateTime now)
    {
        bool others = !wanted.SequenceEqual(files);
        if (others || now.Date != day || !TimeZoneInfo.Local.Equals(zone))
        {
            (files, day, zone, looked) = (wanted, now.Date, TimeZoneInfo.Local, now);
            if (others) Items = null;
            worker.Run(() => Read(wanted));
        }
        else if (HasFiles && (now - looked).Duration() >= lookAgain)
        {
            looked = now;
            worker.Run(() => { if (wanted.Any(f => !stamps.TryGetValue(f, out var was) || was != Stamp(f))) Read(wanted); });
        }
    }

    static (DateTime, long) Stamp(string file)
    {
        try { return new FileInfo(file) is { Exists: true } its ? (its.LastWriteTimeUtc, its.Length) : default; }
        catch (Exception ex) when (IsExpected(ex)) { return default; }
    }

    static bool IsExpected(Exception ex) => ex is IOException or UnauthorizedAccessException or FormatException;

    void Read(IReadOnlyList<string> wanted)
    {
        if (disposed) return;
        if (!wanted.SequenceEqual(watched)) Watch(wanted);
        DateTime now = DateTime.Now;
        var all = new HashSet<Appointment>(); // one that is in two files shows once
        string? broken = null;
        bool incomplete = false;
        foreach (string file in wanted)
        {
            stamps[file] = Stamp(file);
            for (int tries = 4; ; tries--)
                try
                {
                    CalendarRead read = CalendarFile.Load(file, now.Date, Agenda.Until(now), TimeZoneInfo.Local);
                    all.UnionWith(read.Items);
                    incomplete |= read.Incomplete;
                    break;
                }
                catch (IOException ex) when (tries > 1 && ex is not (FileNotFoundException or DirectoryNotFoundException)) { Thread.Sleep(500); } // another program may still be writing it
                catch (Exception ex) when (IsExpected(ex))
                {
                    Log.Write($"agenda: a calendar file can't be read: {ex.GetType().Name}");
                    broken ??= Path.GetFileName(file);
                    break;
                }
        }
        List<Appointment> items = [.. all.OrderBy(a => a.Start).Take(500)];
        queue.TryEnqueue(() =>
        {
            if (disposed || !wanted.SequenceEqual(files)) return;
            Items = items;
            Notice = broken != null ? Words.Of("widget.agenda.broken", Foreign.Name(broken, 100)) : incomplete ? Words.Of("widget.agenda.incomplete") : "";
            foreach (Action one in Changed?.GetInvocationList() ?? []) Log.Guard(one);
        });
    }

    void Watch(IReadOnlyList<string> wanted)
    {
        Forget();
        watched = wanted;
        stamps.Clear();
        foreach (string file in wanted)
            try
            {
                var one = new FileSystemWatcher(Path.GetDirectoryName(file)!, Path.GetFileName(file)) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                watchers.Add(one);
                one.Changed += (_, _) => ReadSoon();
                one.Created += (_, _) => ReadSoon();
                one.Deleted += (_, _) => ReadSoon();
                one.Renamed += (_, _) => ReadSoon();
                one.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { Log.Write($"agenda: a folder can't be watched: {ex.GetType().Name}"); } // looked at every ten minutes
    }

    void ReadSoon()
    {
        if (pending) return; // several come for one change
        pending = true;
        worker.Run(() => { Thread.Sleep(500); pending = false; Read(watched); });
    }

    void Forget()
    {
        foreach (FileSystemWatcher one in watchers) one.Dispose();
        watchers.Clear();
    }

    public void Dispose()
    {
        disposed = true;
        worker.Run(Forget);
        worker.Dispose();
    }
}
