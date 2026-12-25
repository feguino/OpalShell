namespace OpalShell.Core;

/// <summary>An open window and the app it belongs to. Target is an exe path or "shell:AppsFolder\{app id}".</summary>
public readonly record struct AppWindow(nint Handle, string Target);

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
    ILookup<string, nint> open = Array.Empty<AppWindow>().ToLookup(w => w.Target, w => w.Handle);
    nint foreground;
    (string Target, List<string> Pins, List<string> Extras)? drag;

    public IReadOnlyList<DockItem> Items { get; private set; } = [];
    public IReadOnlyList<string> Pins => pins;

    /// <param name="windows">Front-most window first.</param>
    /// <returns>True when items were added, removed or moved, not only their state.</returns>
    public bool Update(IReadOnlyList<AppWindow> windows, nint foreground)
    {
        this.foreground = foreground;
        open = windows.ToLookup(w => w.Target, w => w.Handle, Same);
        extras.RemoveAll(t => !open.Contains(t));
        foreach (AppWindow w in windows)
            if (!pins.Contains(w.Target, Same) && !extras.Contains(w.Target, Same)) extras.Add(w.Target);
        return Compose();
    }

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
        extras = old.Where(open.Contains).Concat(extras).Where(t => !pins.Contains(t, Same)).ToList();
        Compose();
    }

    /// <summary>Adds the app after the other pins.</summary>
    public void Pin(string target)
    {
        if (pins.Contains(target, Same)) return;
        extras.RemoveAll(t => Same.Equals(t, target));
        pins.Add(target);
        Compose();
    }

    /// <summary>A running app stays in the dock, after the separator, until it closes.</summary>
    public void Unpin(string target)
    {
        int i = pins.FindIndex(t => Same.Equals(t, target));
        if (i < 0) return;
        if (open.Contains(target)) extras.Add(pins[i]);
        pins.RemoveAt(i);
        Compose();
    }

    public void BeginDrag(string target) => drag = (target, [.. pins], [.. extras]);

    /// <summary>
    /// Moves the dragged app to the slot nearest x. A pinned app stays among the pins; another running app is pinned
    /// when it is dragged across the separator.
    /// </summary>
    /// <param name="layout">The layout of the current items.</param>
    /// <returns>True when the order changed.</returns>
    public bool DragTo(DockLayout layout, double x)
    {
        if (drag is not { } d || layout.Slots.Count != Items.Count) return false;
        int shownPins = pins.Count, slot = layout.Nearest(x);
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

    /// <summary>Closed: launch. In the background: bring to front. In front: minimise, or go to the app's next window.</summary>
    public static ClickAction Click(DockItem item, nint foreground)
    {
        if (!item.Running) return new(ClickKind.Launch);
        if (!item.Windows.Contains(foreground)) return new(ClickKind.Activate, item.Windows[0]);
        return item.Windows.Count == 1
            ? new(ClickKind.Minimize, foreground)
            : new(ClickKind.Activate, item.Windows[^1]); // the one used longest ago, so clicks go round them all
    }
}
