namespace OpalShell.Core;

/// <summary>A button on the menu bar.</summary>
public readonly record struct BarCell(string Key, Box Box);

/// <summary>Where the menu bar's buttons are, in physical pixels from its left edge.</summary>
public sealed record BarLayout(int Width, int Height, IReadOnlyList<BarCell> Cells)
{
    /// <summary>In device-independent pixels.</summary>
    public const int BarHeight = 32;

    /// <param name="app">The active app's button, or null.</param>
    /// <param name="right">The buttons at the right, from left to right.</param>
    /// <param name="middle">The status island, or null. It moves aside, and gets shorter, if the others leave no room in the middle.</param>
    /// <param name="mirrored">For languages written from right to left. The order of the cells stays the same.</param>
    /// <returns>The app's button gets only what the others leave, and none if that is hardly anything.</returns>
    public static BarLayout Create(int width, double scale, (string Key, int Width)? app, IReadOnlyList<(string Key, int Width)> right, bool mirrored = false, (string Key, int Width)? middle = null)
    {
        int height = (int)Math.Round(BarHeight * scale), edge = (int)Math.Round(6 * scale);
        var cells = new List<BarCell>();
        int x = width - edge;
        for (int i = right.Count - 1; i >= 0 && x - right[i].Width >= edge; i--) // from the edge, so the clock is the last to go
        {
            x -= right[i].Width;
            cells.Insert(0, new(right[i].Key, new(x, 0, right[i].Width, height)));
        }
        int least = app is { } first ? (int)Math.Min(first.Width, 60 * scale) + edge : 0; // what the app keeps
        if (middle is { } m && x - 2 * edge - least is var free && free >= Math.Min(m.Width, 80 * scale))
        {
            int length = Math.Min(m.Width, free);
            x = Math.Clamp((width - length) / 2, edge + least, x - edge - length);
            cells.Insert(0, new(m.Key, new(x, 0, length, height)));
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

    public Box? Find(string key)
    {
        foreach (BarCell cell in Cells) if (cell.Key == key) return cell.Box;
        return null;
    }
}
