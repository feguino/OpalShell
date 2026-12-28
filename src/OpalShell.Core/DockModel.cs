namespace OpalShell.Core;

/// <summary>An open window and the app it belongs to. Target is an exe path or "shell:AppsFolder\{app id}".</summary>
public readonly record struct AppWindow(nint Handle, string Target)
{
    /// <summary>The window in use, for a bar that shows its app.</summary>
    /// <param name="front">The one that has the keyboard, which may belong to no app, such as a menu.</param>
    /// <param name="last">The one that was in use before, or 0 once it is minimized.</param>
    /// <param name="desktop">The desktop is in use, so no app is.</param>
    public static AppWindow? InUse(IReadOnlyList<AppWindow> windows, nint front, nint last, bool desktop)
    {
        foreach (AppWindow w in windows) if (w.Handle == front) return w;
        if (!desktop) foreach (AppWindow w in windows) if (w.Handle == last) return w;
        return null;
    }
}

public sealed record DockItem(string Target, bool Pinned, IReadOnlyList<nint> Windows, bool Active)
{
    public bool Running => Windows.Count > 0;
}

public enum ClickKind { Launch, Activate, Minimize }
public readonly record struct ClickAction(ClickKind Kind, nint Window = 0);

/// <summary>Combines pins and open windows into the dock's items. Unpinned apps keep the order they first appeared in.</summary>
public sealed class DockModel(IEnumerable<string> pins)
{
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

    List<string> pins = pins.Distinct(Same).ToList();
    List<string> extras = [];
    readonly Dictionary<string, string> programs = new(Same); // by Start menu target
    IReadOnlyList<AppWindow> windows = [];
    ILookup<string, nint> open = Array.Empty<AppWindow>().ToLookup(w => w.Target, w => w.Handle); // by item
    nint foreground;
    (string Target, List<string> Pins, List<string> Extras)? drag;

    public IReadOnlyList<DockItem> Items { get; private set; } = [];
    public IReadOnlyList<string> Pins => pins;

    /// <param name="windows">Front-most window first.</param>
    /// <returns>True when items were added, removed or moved, not only their state.</returns>
    public bool Update(IReadOnlyList<AppWindow> windows, nint foreground)
    {
        this.foreground = foreground;
        this.windows = windows;
        Assign();
        return Compose();
    }

    /// <summary>Tells the model which program a Start menu target starts, so that its windows join that pin.</summary>
    /// <returns>True when items were added, removed or moved. During a drag nothing changes until the next update.</returns>
    public bool SetProgram(string target, string program)
    {
        programs[target] = program;
        if (drag != null) return false;
        Assign();
        return Compose();
    }

    /// <summary>Every known target for the same app: its program, and the Start menu targets that start it.</summary>
    public IReadOnlyList<string> SameApp(string target)
    {
        string program = programs.GetValueOrDefault(target, target);
        return programs.Where(p => Same.Equals(p.Value, program)).Select(p => p.Key).Append(program).Append(target).Distinct(Same).ToList();
    }

    /// <summary>Gives every window to an item. Needed whenever the windows, pins or programs change.</summary>
    void Assign()
    {
        open = windows.ToLookup(w => Owner(w.Target), w => w.Handle, Same);
        extras.RemoveAll(t => !open.Contains(t) || pins.Contains(t, Same));
        foreach (var item in open)
            if (!pins.Contains(item.Key, Same) && !extras.Contains(item.Key, Same)) extras.Add(item.Key);
    }

    /// <summary>The pin for exactly this app, else the first pin that starts it or another version of it, else the app itself.</summary>
    string Owner(string app) => pins.Contains(app, Same) ? app
        : pins.Find(p => AppVersion.SameInstall.Equals(programs.GetValueOrDefault(p, p), app)) ?? app;

    bool Compose()
    {
        var items = pins.Concat(extras).Select((target, i) =>
        {
            nint[] windows = open[target].ToArray();
            return new DockItem(target, i < pins.Count, windows, windows.Contains(foreground));
        }).ToList();
        bool changed = !items.Select(i => (i.Target.ToUpperInvariant(), i.Pinned)).SequenceEqual(Items.Select(i => (i.Target.ToUpperInvariant(), i.Pinned)));
        Items = items;
        return changed;
    }

    /// <summary>Replaces all pins. Running apps that are no longer pinned move after the separator.</summary>
    public void SetPins(IEnumerable<string> targets)
    {
        List<string> old = pins;
        pins = targets.Distinct(Same).ToList();
        extras = old.Where(open.Contains).SelectMany(t => new[] { t, programs.GetValueOrDefault(t, t) }).Concat(extras).Distinct(Same).ToList();
        Assign();
        Compose();
    }

    /// <summary>Points a pin to where its program is now, in the same place on the dock.</summary>
    /// <returns>False if there is no such pin, or during a drag.</returns>
    public bool MovePin(string from, string to)
    {
        int i = pins.FindIndex(t => Same.Equals(t, from));
        if (i < 0 || drag != null) return false;
        pins[i] = to;
        pins = pins.Distinct(Same).ToList(); // it may have been pinned by itself already
        Assign();
        Compose();
        return true;
    }

    /// <summary>Adds the app after the other pins.</summary>
    public void Pin(string target)
    {
        if (pins.Contains(target, Same)) return;
        pins.Add(target);
        Assign();
        Compose();
    }

    /// <summary>Pins these at a place among the pins. Any that are pinned already move there, also under their other name.</summary>
    public void PinAt(int index, IEnumerable<string> targets)
    {
        if (drag != null) return;
        List<string> moved = targets.Select(t => SameApp(t).FirstOrDefault(s => pins.Contains(s, Same)) ?? t).Distinct(Same).ToList();
        List<string> Rest(IEnumerable<string> some) => some.Where(p => !moved.Contains(p, Same)).ToList();
        pins = [.. Rest(pins.Take(index)), .. moved, .. Rest(pins.Skip(index))];
        Assign();
        Compose();
    }

    /// <summary>Moves a pin one place back (-1) or forward (1).</summary>
    /// <returns>False if it is not pinned, or already at that end.</returns>
    public bool Step(string target, int by)
    {
        int from = pins.FindIndex(t => Same.Equals(t, target)), to = from + by;
        if (drag != null || from < 0 || to < 0 || to >= pins.Count) return false;
        (pins[from], pins[to]) = (pins[to], pins[from]);
        Compose();
        return true;
    }

    /// <summary>The program behind a Start menu target, if known.</summary>
    public string? ProgramOf(string target) => programs.GetValueOrDefault(target);

    /// <summary>The pin for this app, also if it was pinned as its program or from another place. Null if there is none.</summary>
    /// <param name="program">The program it starts, if known.</param>
    public string? PinOf(string target, string? program) => pins.Find(p => Same.Equals(p, target))
        ?? (program == null ? null : pins.Find(p => AppVersion.SameInstall.Equals(programs.GetValueOrDefault(p, p), program)));

    /// <summary>A running app stays in the dock, after the separator, until it closes.</summary>
    public void Unpin(string target)
    {
        int i = pins.FindIndex(t => Same.Equals(t, target));
        if (i < 0) return;
        pins.RemoveAt(i);
        Assign();
        Compose();
    }

    public void BeginDrag(string target) => drag = (target, [.. pins], [.. extras]);

    /// <summary>
    /// Moves the dragged item to the place nearest x. A pinned app stays among the pins; another running app is pinned
    /// when it is dragged across the separator.
    /// </summary>
    /// <param name="layout">The layout of the current items.</param>
    /// <returns>True when the order changed.</returns>
    public bool DragTo(DockLayout layout, double x)
    {
        if (drag is not { } d || layout.Slots.Count != Items.Count) return false;
        int from = Items.ToList().FindIndex(i => Same.Equals(i.Target, d.Target));
        if (from < 0) return false;
        int shownPins = pins.Count, slot = DockSlot.Place(layout.Slots, from, x);
        bool wasPinned = d.Pins.Contains(d.Target, Same);
        bool intoPins = wasPinned || (layout.Separator is { } line && x < line);

        pins = d.Pins.Where(t => !Same.Equals(t, d.Target)).ToList();
        extras = d.Extras.Where(t => !Same.Equals(t, d.Target)).ToList();
        if (intoPins) pins.Insert(Math.Min(slot, pins.Count), d.Target);
        else extras.Insert(Math.Clamp(slot - shownPins, 0, extras.Count), d.Target);
        return Compose();
    }

    /// <returns>True when the pins now differ from before the drag.</returns>
    public bool EndDrag(bool keep)
    {
        if (drag is not { } d) return false;
        drag = null;
        if (!keep) { pins = d.Pins; extras = d.Extras; Compose(); }
        return !pins.SequenceEqual(d.Pins, Same);
    }

    /// <summary>Closed: launch. In the background: bring to front. In front: minimize, or go to the app's next window.</summary>
    public static ClickAction Click(DockItem item, nint foreground)
    {
        if (!item.Running) return new(ClickKind.Launch);
        if (!item.Windows.Contains(foreground)) return new(ClickKind.Activate, item.Windows[0]);
        return item.Windows.Count == 1
            ? new(ClickKind.Minimize, foreground)
            : new(ClickKind.Activate, item.Windows[^1]); // the one used longest ago, so clicks go round them all
    }
}
