using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The appointments of the chosen calendars, for all agendas together. Files are read on another thread: when one changes, on a new day and
/// in another time zone. Links are read every half an hour. Nothing about them is saved, and neither the appointments nor the names of
/// the calendars are written to the log.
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
    (IReadOnlyList<Appointment> Items, string Notice, bool Incomplete)? inFiles; // null until they have been read for the first time
    DateTime day, looked;
    TimeZoneInfo? zone;
    volatile bool pending, disposed;

    /// <summary>From the start of today. Null until there is something to say.</summary>
    public IReadOnlyList<Appointment>? Items { get; private set; }
    /// <summary>What the user should know about the calendars, or empty.</summary>
    public string Notice { get; private set; } = "";
    public bool HasCalendars => files.Count + online.Count > 0;

    public event Action? Changed;

    /// <summary>Call it when the settings may have changed, and each minute.</summary>
    public void Follow(IReadOnlyList<string> wanted, IReadOnlyList<AgendaLink> links, DateTime now)
    {
        bool others = !wanted.SequenceEqual(files), moved = !TimeZoneInfo.Local.Equals(zone);
        bool gone = FollowLinks(links, now.Date != day, moved);
        if (others || now.Date != day || moved)
        {
            (files, day, zone, looked) = (wanted, now.Date, TimeZoneInfo.Local, now);
            if (others) inFiles = null;
            if (files.Count > 0) worker.Run(() => Read(wanted));
            else if (others) worker.Run(() => { if (!disposed) Watch(wanted); });
        }
        else if (files.Count > 0 && (now - looked).Duration() >= lookAgain)
        {
            looked = now;
            worker.Run(() => { if (wanted.Any(f => !stamps.TryGetValue(f, out var was) || was != Stamp(f))) Read(wanted); });
        }
        if (others || gone) Gather(); // whoever calls this looks at the result, so nobody is told
    }

    /// <summary>Puts together what there is of all calendars.</summary>
    void Gather()
    {
        var all = new HashSet<Appointment>(inFiles?.Items ?? []); // one that is in two calendars shows once
        foreach (Online one in online) all.UnionWith(one.Items ?? []);
        bool waiting = files.Count > 0 && inFiles == null || online.Any(o => o.Items == null && o.Notice == "");
        Items = waiting && all.Count == 0 ? null : [.. all.OrderBy(a => a.Start).Take(500)];
        string[] notices = [inFiles?.Notice ?? "", .. online.Select(o => o.Notice), (inFiles?.Incomplete == true || online.Any(o => o.Incomplete)) ? Words.Of("widget.agenda.incomplete") : ""];
        Notice = notices.FirstOrDefault(n => n != "") ?? "";
    }

    void Tell()
    {
        Gather();
        foreach (Action one in Changed?.GetInvocationList() ?? []) Log.Guard(one);
    }

    // ---------- links ----------

    static readonly TimeSpan pace = TimeSpan.FromMinutes(30), old = TimeSpan.FromHours(3);
    static readonly TimeSpan[] patience = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), pace]; // after it didn't work, once and more often

    sealed class Online(AgendaLink link)
    {
        public AgendaLink Link { get; } = link;
        public IReadOnlyList<Appointment>? Items;
        public bool Incomplete, Asking;
        public string Notice = "";
        public string? Version; // of what was read last, if it may be used again
        public DateTime Read;
        public long Due, Edition; // Edition: an answer to an older question doesn't count
        public int Failures;
    }

    readonly List<Online> online = [];
    OnlineCalendar? service; // only while there are links

    /// <returns>Whether what they show may have changed at once.</returns>
    bool FollowLinks(IReadOnlyList<AgendaLink> links, bool newDay, bool moved)
    {
        bool others = !links.SequenceEqual(online.Select(o => o.Link));
        if (others)
        {
            List<Online> now = [.. links.Select(l => online.Find(o => o.Link == l) ?? new Online(l))];
            online.Clear();
            online.AddRange(now);
            if (online.Count == 0)
            {
                service?.Dispose();
                service = null;
            }
        }
        foreach (Online one in online)
        {
            if (moved) (one.Items, one.Notice) = (null, ""); // these are in the old time, and a wrong time is worse than none
            if (moved || newDay) (one.Version, one.Due, one.Asking) = (null, 0, false);
            if (!one.Asking && Environment.TickCount64 >= one.Due) Ask(one);
        }
        return others || moved;
    }

    void Ask(Online one)
    {
        if (Secrets.Read(one.Link.Secret) is not { } text || Agenda.Address(text) is not { } address)
        {
            (one.Notice, one.Due) = (Words.Of("widget.agenda.refused", one.Link.Name), long.MaxValue); // from another PC: it can't get better by itself
            queue.TryEnqueue(() => { if (!disposed) Tell(); });
            return;
        }
        service ??= new OnlineCalendar();
        one.Asking = true;
        long edition = ++one.Edition;
        OnlineCalendar its = service;
        string? version = one.Version;
        TimeZoneInfo here = TimeZoneInfo.Local;
        Task.Run(async () =>
        {
            (CalendarRead? Read, string? Version) answer = default;
            Exception? failed = null;
            DateTime now = DateTime.Now;
            try { answer = await its.Read(address, now.Date, Agenda.Until(now), here, version); }
            catch (Exception ex) when (OnlineCalendar.IsExpected(ex)) { failed = ex; }
            queue.TryEnqueue(() => Log.Guard(() => { if (!disposed && one.Edition == edition && online.Contains(one)) Answered(one, answer.Read, answer.Version, failed); }));
        });
    }

    void Answered(Online one, CalendarRead? read, string? version, Exception? failed)
    {
        one.Asking = false;
        one.Failures = failed == null ? 0 : one.Failures + 1;
        bool refused = failed != null && (OnlineCalendar.Refuses(failed) || failed is FormatException);
        one.Due = Environment.TickCount64 + (long)(failed == null || refused ? pace : patience[Math.Min(one.Failures, patience.Length) - 1]).TotalMilliseconds;
        if (failed == null)
        {
            if (read != null) (one.Items, one.Incomplete) = ([.. read.Items.Take(500)], read.Incomplete);
            (one.Version, one.Read, one.Notice) = (version, DateTime.Now, "");
        }
        else
        {
            Log.Write($"agenda: an online calendar: {OnlineCalendar.Describe(failed)}");
            CultureInfo region = CultureInfo.CurrentCulture;
            one.Notice = refused ? Words.Of("widget.agenda.refused", one.Link.Name) : one.Items == null ? Words.Of("widget.agenda.unreachable", one.Link.Name)
                : DateTime.Now - one.Read >= old ? Words.Of("widget.agenda.old", one.Link.Name, $"{BarClock.DateWithin(one.Read, region)} {BarClock.Time(one.Read, region)}") : "";
        }
        Tell();
    }

    // ---------- files ----------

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
        var all = new HashSet<Appointment>();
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
            inFiles = (items, broken != null ? Words.Of("widget.agenda.broken", Foreign.Name(broken, 100)) : "", incomplete);
            Tell();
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
        service?.Dispose();
        worker.Run(Forget);
        worker.Dispose();
    }
}
