using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The brightness of each screen that lets a program change it. Screens answer slowly, so this has a thread of its own, and only
/// the latest of several new values is sent.
/// </summary>
sealed class ScreenBrightness : IDisposable
{
    public sealed record Light(Screen Screen, int Level, bool Own);

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly Dictionary<string, (Light Light, int Level)> wanted = []; // still to be sent
    readonly Action changed;
    IReadOnlyList<Screen> asked = [];
    int changes; // by the user, so that an older reading doesn't undo them
    readonly DispatcherQueueTimer again;
    int tries; // left for screens that don't answer
    bool disposed;

    public IReadOnlyList<Light> All { get; private set; } = [];

    /// <param name="changed">Called when there is something new to show.</param>
    public ScreenBrightness(Action changed)
    {
        this.changed = changed;
        again = queue.CreateTimer();
        again.IsRepeating = false;
        again.Interval = TimeSpan.FromSeconds(30);
        again.Tick += (_, _) => Log.Guard(Read);
    }

    /// <summary>Asks the screens, if these are others than before.</summary>
    public void Follow(IReadOnlyList<Screen> screens)
    {
        if (screens.SequenceEqual(asked)) return;
        asked = screens;
        tries = 3; // one that has just been switched on can take a while
        Read();
    }

    /// <summary>Asks the screens again: they don't say when their own buttons are used.</summary>
    public void Read()
    {
        IReadOnlyList<Screen> screens = asked;
        int before = changes;
        worker.Run(() =>
        {
            var found = new List<Light>();
            var silent = new List<Screen>();
            foreach (Screen screen in screens)
            {
                if (Brightness.Read(screen, own: false) is { } level) found.Add(new(screen, level, false));
                else silent.Add(screen);
            }
            // Windows doesn't say which of the silent ones is the PC's own, so with several it stays out.
            if (silent.Count == 1 && Brightness.Read(silent[0], own: true) is { } its) found.Add(new(silent[0], its, true));
            queue.TryEnqueue(() => Log.Guard(() =>
            {
                if (disposed || before != changes || !ReferenceEquals(screens, asked)) return;
                foreach (Light old in All) // a screen that was there a moment ago hasn't lost its brightness
                    if (silent.Any(s => s.Id == old.Screen.Id) && found.All(f => f.Screen.Id != old.Screen.Id)) found.Add(old);
                if (silent.Count > 0 && tries-- > 0) again.Start();
                List<Light> all = found.OrderBy(l => l.Screen.Number).ToList();
                if (all.SequenceEqual(All)) return;
                All = all;
                changed();
            }));
        });
    }

    public Light? Of(Screen screen) => All.FirstOrDefault(l => l.Screen.Id == screen.Id);

    public void Set(string screen, int level)
    {
        if (All.FirstOrDefault(l => l.Screen.Id == screen) is not { } light) return;
        level = Math.Clamp(level, 0, 100);
        if (level == light.Level) return;
        changes++;
        All = All.Select(l => l == light ? l with { Level = level } : l).ToList();
        lock (wanted)
        {
            bool waiting = wanted.ContainsKey(screen);
            wanted[screen] = (light, level);
            if (!waiting) worker.Run(() => Send(screen));
        }
        changed();
    }

    void Send(string screen)
    {
        (Light Light, int Level) next;
        lock (wanted) if (!wanted.Remove(screen, out next)) return;
        if (!Brightness.Set(next.Light.Screen, next.Level, next.Light.Own)) Log.Write("a screen didn't take its new brightness");
    }

    public void Dispose()
    {
        disposed = true;
        again.Stop();
        worker.Dispose();
    }
}
