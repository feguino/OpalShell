namespace OpalShell.Core;

/// <summary>
/// Magnification maths. Everything is a pure function of the pointer position, so the compositor can evaluate the same
/// formulas on the GPU. An icon at distance d from the pointer is scaled by 1 + A·cos²(πd/2R); its centre moves by the
/// integral of that growth, which keeps neighbours from overlapping and leaves the point under the pointer still.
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

public readonly record struct DockSlot(double Center, double Width);

/// <summary>Where each item sits when the dock is at rest, measured from the dock's left edge.</summary>
public sealed class DockLayout
{
    readonly double iconSize, spacing, padding;

    public IReadOnlyList<DockSlot> Slots { get; }
    /// <summary>Centre of the line between pinned and other running apps, if both exist.</summary>
    public double? Separator { get; }
    public double Width { get; }

    /// <param name="keepSeparator">Show the separator even if everything is pinned, so the width can't change during a drag.</param>
    public DockLayout(int pinned, int unpinned, double iconSize, double spacing, double padding, bool keepSeparator = false)
    {
        (this.iconSize, this.spacing, this.padding) = (iconSize, spacing, padding);
        var slots = new List<DockSlot>(pinned + unpinned);
        double step = iconSize + spacing, x = padding;
        for (int i = 0; i <= pinned + unpinned; i++)
        {
            if (i == pinned && pinned > 0 && (unpinned > 0 || keepSeparator))
            {
                Separator = x + spacing / 2;
                x += spacing;
            }
            if (i == pinned + unpinned) break;
            slots.Add(new DockSlot(x + step / 2, step));
            x += step;
        }
        Slots = slots;
        Width = x + padding;
    }

    /// <summary>The same dock with apps moved across the separator. The width stays the same.</summary>
    public DockLayout Regroup(int pinned, int unpinned) => new(pinned, unpinned, iconSize, spacing, padding, Separator != null);

    /// <summary>
    /// Index of the item under the pointer, or -1. Magnification never moves the point under the pointer, so the resting
    /// positions give the right answer at any magnification.
    /// </summary>
    public int HitTest(double x)
    {
        int i = Nearest(x);
        return i >= 0 && Math.Abs(x - Slots[i].Center) <= Slots[i].Width / 2 ? i : -1;
    }

    /// <summary>Index of the closest item, or -1 when there are none.</summary>
    public int Nearest(double x)
    {
        int best = -1;
        for (int i = 0; i < Slots.Count; i++)
            if (best < 0 || Math.Abs(x - Slots[i].Center) < Math.Abs(x - Slots[best].Center)) best = i;
        return best;
    }
}
