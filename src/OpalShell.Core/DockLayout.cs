namespace OpalShell.Core;

/// <summary>
/// Magnification maths. Everything is a pure function of the pointer position, so the compositor can evaluate the same
/// formulas on the GPU. An icon at distance d from the pointer is scaled by 1 + A·cos²(πd/2R); its center moves by the
/// integral of that growth, which keeps neighbors from overlapping and leaves the point under the pointer still.
/// </summary>
public readonly record struct Magnifier(double Amount, double Range)
{
    /// <summary>Furthest any point can move sideways.</summary>
    public double MaxShift => Amount * Range / 2;

    public double Scale(double distance)
    {
        double d = Math.Clamp(distance, -Range, Range);
        return 1 + Amount * (1 + Math.Cos(Math.PI * d / Range)) / 2;
    }

    public double Shift(double distance)
    {
        double d = Math.Clamp(distance, -Range, Range);
        return Amount * (d / 2 + Range / (2 * Math.PI) * Math.Sin(Math.PI * d / Range));
    }
}

public readonly record struct DockSlot(double Center, double Width)
{
    /// <summary>
    /// Where a dragged slot goes among the others, which may have other widths: to the place whose center would be the closest.
    /// The answer stays the same once it has moved there, so it never jumps back and forth.
    /// </summary>
    /// <param name="slots">In their order now.</param>
    /// <param name="dragged">The index of the dragged one.</param>
    /// <param name="center">Where it is held.</param>
    /// <returns>Its new index.</returns>
    public static int Place(IReadOnlyList<DockSlot> slots, int dragged, double center)
    {
        double half = slots[dragged].Width / 2;
        int best = dragged;
        for (int i = 0; i < slots.Count; i++) if (Away(i) < Away(best)) best = i;
        return best;

        // Those between its old and new place move over by its width.
        double Away(int i) => Math.Abs(center - (slots[i].Center + (i < dragged ? half - slots[i].Width / 2 : slots[i].Width / 2 - half)));
    }
}

/// <summary>Where each item sits when the dock is at rest, measured from the dock's left edge.</summary>
public sealed class DockLayout
{
    readonly double iconSize, spacing, padding;
    readonly List<double> ends; // the start of the first slot, then the end of each

    public IReadOnlyList<DockSlot> Slots { get; }
    /// <summary>Center of the line between pinned and other running apps, if both exist.</summary>
    public double? Separator { get; }
    public double Width { get; }
    /// <summary>What a separator among the pins has instead of the size of an icon. An even number, so that its middle is a whole pixel.</summary>
    public double LineRoom => 2 * Math.Round(iconSize / 12);

    /// <param name="keepSeparator">Show the separator even if everything is pinned, so the width can't change during a drag.</param>
    /// <param name="isLine">Whether the item at an index is a separator among the pins, which is narrower.</param>
    public DockLayout(int pinned, int unpinned, double iconSize, double spacing, double padding, bool keepSeparator = false, Func<int, bool>? isLine = null)
    {
        (this.iconSize, this.spacing, this.padding) = (iconSize, spacing, padding);
        var slots = new List<DockSlot>(pinned + unpinned);
        double x = padding;
        ends = [x];
        for (int i = 0; i <= pinned + unpinned; i++)
        {
            if (i == pinned && pinned > 0 && (unpinned > 0 || keepSeparator))
            {
                Separator = x + Math.Floor(spacing / 2);
                x += spacing;
            }
            if (i == pinned + unpinned) break;
            double size = isLine?.Invoke(i) == true ? LineRoom : iconSize;
            slots.Add(new DockSlot(x + Math.Floor(spacing / 2) + size / 2, size + spacing)); // the icon starts on a whole pixel
            ends.Add(x += size + spacing);
        }
        Slots = slots;
        Width = x + padding;
    }

    /// <summary>The same dock with apps moved across the separator. The width stays the same.</summary>
    public DockLayout Regroup(int pinned, int unpinned, Func<int, bool>? isLine = null) => new(pinned, unpinned, iconSize, spacing, padding, Separator != null, isLine);

    /// <summary>
    /// Index of the item under the pointer, or -1. Magnification never moves the point under the pointer, so the resting
    /// positions give the right answer at any magnification.
    /// </summary>
    public int HitTest(double x)
    {
        for (int i = 0; i < Slots.Count; i++) if (Math.Abs(x - Slots[i].Center) <= Slots[i].Width / 2) return i;
        return -1;
    }

    /// <summary>Index of the item whose icon is under the pointer, or -1 between two icons. There is always some room between them. All the room of a separator is its own.</summary>
    public int IconAt(double x)
    {
        int i = HitTest(x);
        return i >= 0 && (Slots[i].Width < iconSize + spacing || Math.Abs(x - Slots[i].Center) <= Math.Min(iconSize / 2, Slots[i].Width / 2 - iconSize * 0.08)) ? i : -1;
    }

    /// <summary>Where something dragged onto the dock would go.</summary>
    /// <param name="opens">Whether an item can take it. If so, the middle of its icon does; the edges are for pinning beside it.</param>
    /// <returns>The item to open it with, or -1; then Insert is its place among the pins.</returns>
    public (int Item, int Insert) Drop(double x, int pinned, Func<int, bool> opens)
    {
        int i = HitTest(x);
        if (i >= 0 && Math.Abs(x - Slots[i].Center) <= iconSize * 0.35 && opens(i)) return (i, -1);
        return (-1, Slots.Take(pinned).Count(s => s.Center < x));
    }

    /// <summary>The point between two pins, before the one at this index.</summary>
    public double Before(int index) => ends[index];
}
