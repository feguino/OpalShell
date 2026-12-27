namespace OpalShell.Core;

/// <summary>What the menu bar can show, in its original order.</summary>
public enum BarItem { App, Tray, System, Keyboard, Bluetooth, Network, Sound, Brightness, Battery, Clock }

/// <summary>An item as it is written in the settings file. The name is text, so an unknown one doesn't spoil the rest of the file.</summary>
public sealed record BarChoice(string? Item, bool On = true);

/// <summary>Which items the menu bar shows, from left to right. The active app is always first, at the left edge; the others are at the right.</summary>
public static class BarItems
{
    /// <summary>Every item once, whatever the settings file says. Those it doesn't mention are on, at their original place.</summary>
    public static IReadOnlyList<(BarItem Item, bool On)> From(IReadOnlyList<BarChoice?>? choices)
    {
        var all = new List<(BarItem Item, bool On)>();
        foreach (BarChoice? choice in choices ?? [])
            if (Read(choice?.Item) is { } item && all.All(a => a.Item != item)) all.Add((item, choice!.On));
        foreach (BarItem item in Enum.GetValues<BarItem>())
            if (all.All(a => a.Item != item)) all.Insert(all.FindLastIndex(a => a.Item < item) + 1, (item, true));
        int app = all.FindIndex(a => a.Item == BarItem.App);
        var first = all[app];
        all.RemoveAt(app);
        all.Insert(0, first);
        return all;
    }

    static BarItem? Read(string? name) => Enum.GetValues<BarItem>().Cast<BarItem?>().FirstOrDefault(i => i.ToString()!.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<BarChoice> Write(IEnumerable<(BarItem Item, bool On)> items) => items.Select(i => new BarChoice(i.Item.ToString().ToLowerInvariant(), i.On)).ToList();

    public static IReadOnlyList<(BarItem Item, bool On)> Set(IReadOnlyList<(BarItem Item, bool On)> items, BarItem item, bool on) =>
        items.Select(i => i.Item == item ? (item, on) : i).ToList();

    /// <summary>Moves an item one place. Nothing can take the active app's place, and that can't move.</summary>
    public static IReadOnlyList<(BarItem Item, bool On)> Move(IReadOnlyList<(BarItem Item, bool On)> items, BarItem item, int by)
    {
        var all = items.ToList();
        int from = all.FindIndex(i => i.Item == item), to = from + by;
        if (from < 1 || to < 1 || to >= all.Count) return items;
        (all[from], all[to]) = (all[to], all[from]);
        return all;
    }
}
