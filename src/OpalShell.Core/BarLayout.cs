namespace OpalShell.Core;

/// <summary>A button on the menu bar.</summary>
public readonly record struct BarCell(string Key, Box Box);

/// <summary>The menu bar's sizes in physical pixels.</summary>
/// <param name="Scale">Of the screen.</param>
/// <param name="Size">Of an icon, in device-independent pixels.</param>
/// <param name="Space">Between the items. The bar's height doesn't depend on it.</param>
public readonly record struct BarMeasures(double Scale, double Size = 16, double Space = 8)
{
    /// <summary>For icons and texts, which are designed for icons of 16.</summary>
    public double Items => Scale * Size / 16;
    /// <summary>With 8 above and below an icon.</summary>
    public int Height => (int)Math.Round((Size + 16) * Scale);
    /// <summary>Room beside something, which is this much with a space of 8.</summary>
    public int Beside(double usual) => (int)Math.Round(usual * Space / 8 * Scale);
}

/// <summary>Where the menu bar's buttons are, in physical pixels from its left edge.</summary>
public sealed record BarLayout(int Width, int Height, IReadOnlyList<BarCell> Cells)
{
    /// <param name="app">The active app's button, or null.</param>
    /// <param name="right">The buttons at the right, from left to right.</param>
    /// <param name="middle">The parts of the status island, the most important first. They move aside if the others leave no room in the middle. Then the last one gets shorter, or goes.</param>
    /// <param name="groupOf">Between two buttons at the right that differ in this, there is more room. Null for the same room everywhere.</param>
    /// <param name="mirrored">For languages written from right to left. The order of the cells stays the same.</param>
    /// <returns>The app's button gets only what the others leave, and none if that is hardly anything.</returns>
    public static BarLayout Create(int width, BarMeasures sizes, (string Key, int Width)? app, IReadOnlyList<(string Key, int Width)> right, bool mirrored = false, IReadOnlyList<(string Key, int Width)>? middle = null, Func<string, int>? groupOf = null)
    {
        int height = sizes.Height, edge = sizes.Beside(6), apart = sizes.Beside(10);
        double scale = sizes.Items;
        var cells = new List<BarCell>();
        int x = width - edge;
        for (int i = right.Count - 1; i >= 0; i--) // from the edge, so the clock is the last to go
        {
            int before = i < right.Count - 1 && groupOf != null && groupOf(right[i].Key) != groupOf(right[i + 1].Key) ? apart : 0;
            if (x - before - right[i].Width < edge) break;
            x -= before + right[i].Width;
            cells.Insert(0, new(right[i].Key, new(x, 0, right[i].Width, height)));
        }
        int least = app is { } first ? (int)Math.Min(first.Width, 60 * scale) + edge : 0; // what the app keeps
        var island = new List<(string Key, int Width)>();
        int free = x - 2 * edge - least, length = 0;
        foreach (var part in middle ?? [])
        {
            int gap = island.Count > 0 ? edge : 0, left = free - length - gap;
            if (left < Math.Min(part.Width, 80 * scale)) break;
            island.Add((part.Key, Math.Min(part.Width, left)));
            length += gap + island[^1].Width;
        }
        if (island.Count > 0)
        {
            int at = x = Math.Clamp((width - length) / 2, edge + least, x - edge - length);
            cells.InsertRange(0, island.Select(part =>
            {
                var cell = new BarCell(part.Key, new(at, 0, part.Width, height));
                at += part.Width + edge;
                return cell;
            }));
        }
        int room = x - 2 * edge;
        if (app is { } a && room >= Math.Min(a.Width, 60 * scale)) cells.Insert(0, new(a.Key, new(edge, 0, Math.Min(a.Width, room), height)));
        return new(width, height, mirrored ? cells.Select(c => c with { Box = c.Box.Mirror(width) }).ToList() : cells);
    }

    /// <summary>The button at a point, or null.</summary>
    public string? At(int x, int y)
    {
        foreach (BarCell cell in Cells) if (cell.Box.Contains(x, y)) return cell.Key;
        return null;
    }

    /// <summary>The items that can be moved, in reading order. All buttons of an item move together.</summary>
    /// <returns>Their places, measured from where reading starts.</returns>
    public IReadOnlyList<(BarItem Item, DockSlot Slot)> Movable(Func<string, BarItem?> itemOf, bool mirrored) =>
        Cells.Select(c => (Item: itemOf(c.Key), c.Box)).Where(c => c.Item is { } i && BarItems.CanMove(i)).GroupBy(c => c.Item!.Value, c => c.Box).Select(g =>
        {
            int left = g.Min(b => b.X), right = g.Max(b => b.Right);
            double center = (left + right) / 2.0;
            return (g.Key, new DockSlot(mirrored ? Width - center : center, right - left));
        }).ToList();

    public Box? Find(string key)
    {
        foreach (BarCell cell in Cells) if (cell.Key == key) return cell.Box;
        return null;
    }
}
