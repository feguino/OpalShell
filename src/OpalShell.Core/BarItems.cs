namespace OpalShell.Core;

/// <summary>What the menu bar can show, in its original order.</summary>
public enum BarItem { App, Island, Tray, Processor, Memory, Drive, Download, Upload, Weather, Keyboard, Bluetooth, Network, Sound, Brightness, Battery, Clock }

/// <summary>An item as it is written in the settings file. The name is text, so an unknown one doesn't spoil the rest of the file.</summary>
public sealed record BarChoice(string? Item, bool On = true);

/// <summary>Which items the menu bar shows, from left to right. The active app is always first, at the left edge, and the status island second, in the middle; the others are at the right.</summary>
public static class BarItems
{
    /// <summary>What the bar says about the PC. They are read together, and open the same panel.</summary>
    public static IReadOnlyList<BarItem> OfSystem { get; } = [BarItem.Processor, BarItem.Memory, BarItem.Drive, BarItem.Download, BarItem.Upload];

    /// <summary>Those the user has to turn on. The weather uses the internet.</summary>
    static readonly BarItem[] offAtFirst = [BarItem.Download, BarItem.Upload, BarItem.Weather];

    const string Together = "system"; // the name of all of them in settings files from when they were one item

    /// <summary>Every item once, whatever the settings file says. Those it doesn't mention are at their original place.</summary>
    /// <param name="off">Which of those are off, or null for the usual ones.</param>
    public static IReadOnlyList<(BarItem Item, bool On)> From(IReadOnlyList<BarChoice?>? choices, IReadOnlyCollection<BarItem>? off = null)
    {
        off ??= offAtFirst;
        var all = new List<(BarItem Item, bool On)>();
        foreach (BarChoice? choice in choices ?? [])
        {
            if (Read(choice?.Item) is { } item) Add(item, choice!.On);
            else if (Together.Equals(choice?.Item, StringComparison.OrdinalIgnoreCase))
                foreach (BarItem part in OfSystem) Add(part, choice!.On && !off.Contains(part));
        }
        foreach (BarItem item in Enum.GetValues<BarItem>())
            if (all.All(a => a.Item != item)) all.Insert(all.FindLastIndex(a => a.Item < item) + 1, (item, !off.Contains(item)));
        return [.. all.Where(a => a.Item < Movable).OrderBy(a => a.Item), .. all.Where(a => a.Item >= Movable)];

        void Add(BarItem item, bool on)
        {
            if (all.All(a => a.Item != item)) all.Add((item, on));
        }
    }

    /// <summary>For From: what was off while the system information was one item with parts.</summary>
    public static IReadOnlyCollection<BarItem> OffBefore(bool processor, bool memory, bool drive, bool speed)
    {
        if (!processor && !memory && !drive && !speed) return offAtFirst; // it always had one
        var off = new List<BarItem> { BarItem.Weather };
        if (!processor) off.Add(BarItem.Processor);
        if (!memory) off.Add(BarItem.Memory);
        if (!drive) off.Add(BarItem.Drive);
        if (!speed) off.AddRange([BarItem.Download, BarItem.Upload]);
        return off;
    }

    /// <summary>The first of those that have no place of their own.</summary>
    const BarItem Movable = BarItem.Tray;

    static BarItem? Read(string? name) => Enum.GetValues<BarItem>().Cast<BarItem?>().FirstOrDefault(i => i.ToString()!.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<BarChoice> Write(IEnumerable<(BarItem Item, bool On)> items) => items.Select(i => new BarChoice(i.Item.ToString().ToLowerInvariant(), i.On)).ToList();

    public static IReadOnlyList<(BarItem Item, bool On)> Set(IReadOnlyList<(BarItem Item, bool On)> items, BarItem item, bool on) =>
        items.Select(i => i.Item == item ? (item, on) : i).ToList();

    /// <summary>The active app and the island can't move, and nothing can take their places.</summary>
    public static bool CanMove(BarItem item) => item >= Movable;

    /// <summary>Items that belong together stand close to each other, with more room before the next kind: icons of other programs, system information, the PC's controls, and the clock.</summary>
    public static int GroupOf(BarItem item) => item switch { BarItem.Tray => 1, (>= BarItem.Processor and <= BarItem.Upload) or BarItem.Weather => 2, BarItem.Clock => 4, _ => 3 };

    /// <summary>Moves an item to where another one is: before it, or after it if it comes from the left. All others keep their order, also those that don't show.</summary>
    public static IReadOnlyList<(BarItem Item, bool On)> Move(IReadOnlyList<(BarItem Item, bool On)> items, BarItem item, BarItem place)
    {
        var all = items.ToList();
        int from = all.FindIndex(i => i.Item == item), to = all.FindIndex(i => i.Item == place);
        if (from == to || !CanMove(item) || !CanMove(place)) return items;
        var moved = all[from];
        all.RemoveAt(from);
        all.Insert(to, moved);
        return all;
    }
}
