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
    readonly List<string> pins = pins.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    readonly List<string> extras = [];

    public IReadOnlyList<DockItem> Items { get; private set; } = [];
    public int PinnedCount => pins.Count;

    /// <param name="windows">Front-most window first.</param>
    /// <returns>True when items were added, removed or moved, not only their state.</returns>
    public bool Update(IReadOnlyList<AppWindow> windows, nint foreground)
    {
        var byTarget = windows.ToLookup(w => w.Target, w => w.Handle, StringComparer.OrdinalIgnoreCase);
        extras.RemoveAll(t => !byTarget.Contains(t));
        foreach (AppWindow w in windows)
            if (!Has(pins, w.Target) && !Has(extras, w.Target)) extras.Add(w.Target);

        var items = pins.Concat(extras).Select((target, i) =>
        {
            nint[] open = byTarget[target].ToArray();
            return new DockItem(target, i < pins.Count, open, open.Contains(foreground));
        }).ToList();
        bool changed = !items.Select(i => i.Target).SequenceEqual(Items.Select(i => i.Target), StringComparer.OrdinalIgnoreCase);
        Items = items;
        return changed;
    }

    static bool Has(List<string> list, string target) => list.Contains(target, StringComparer.OrdinalIgnoreCase);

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
