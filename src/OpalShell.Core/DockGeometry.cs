namespace OpalShell.Core;

/// <summary>The edge of the screen that the dock sits on.</summary>
public enum DockPosition { Bottom, Left, Right }

/// <summary>When the dock slides out of sight.</summary>
public enum HideWhen { Never, Overlapped, Always }

/// <summary>
/// Dock measurements in physical pixels, inside the dock's window. They are all written as if the dock were at the bottom:
/// "left" to "right" runs along the dock (downwards at the sides), and "top" to "bottom" runs toward the edge of the screen.
/// Only Across, Area, FromWindow and OnScreen know where the dock really is, and that it may be mirrored.
/// </summary>
public sealed record DockGeometry(DockPosition Position, DockLayout Layout, Magnifier Magnifier, float Scale, float IconSize,
    float BarLeft, float BarTop, float BarHeight, float IconBottom, int Width, int Depth, int Edge, float LabelBottom, float LabelHeight, float LabelMax)
{
    public float BarRight => BarLeft + (float)Layout.Width;
    /// <summary>At the bottom, the first item is at the right, for languages written from right to left.</summary>
    public bool Mirrored { get; init; }
    public bool Upright => Position != DockPosition.Bottom;

    /// <param name="reachEdge">Make the window reach the edge of the screen, so the dock can slide out of sight there.</param>
    /// <param name="isLine">Whether the item at an index is a separator among the pins.</param>
    public static DockGeometry Create(Theme t, int pinned, int unpinned, double scale, DockPosition position = DockPosition.Bottom, bool reachEdge = false, bool mirrored = false, Func<int, bool>? isLine = null)
    {
        // Whole pixels, so that every icon rests on them and stays sharp at 125% and 150% too.
        double icon = Math.Round(t.IconSize * scale), spacing = Math.Round(t.Spacing * scale), padding = Math.Round(t.Padding * scale);
        var layout = new DockLayout(pinned, unpinned, icon, spacing, padding, isLine: isLine);
        var mag = new Magnifier(t.Magnification - 1, t.MagnificationRange * (icon + spacing));
        double rim = Math.Ceiling(2 * scale), dots = 5 * scale;
        double labelHeight = Math.Round(26 * scale), labelMax = Math.Round(220 * scale);
        // Labels are always written from left to right: above the icons at the bottom, beside them at the sides.
        var (labelLength, labelDepth) = position == DockPosition.Bottom ? (labelMax, labelHeight) : (labelHeight, labelMax);
        // Room at the ends for the dock growing, and for a full-size label over the first or last icon.
        double left = Math.Ceiling(Math.Max(mag.MaxShift, labelLength / 2 - padding - icon / 2) + rim);
        double bar = Math.Round(icon + 2 * padding + dots);
        double top = Math.Ceiling(Math.Max(0, icon * mag.Amount - padding) + 8 * scale + labelDepth + rim);
        int edge = (int)(top + bar) + (int)(t.BottomMargin * scale), depth = (int)Math.Ceiling(top + bar + rim);
        return new(position, layout, mag, (float)scale, (float)icon, (float)left, (float)top, (float)bar, (float)(top + padding + icon),
            (int)Math.Ceiling(2 * left + layout.Width), reachEdge ? Math.Max(edge, depth) : depth, edge, (float)(rim + labelDepth), (float)labelHeight, (float)labelMax) { Mirrored = mirrored && position == DockPosition.Bottom };
    }

    /// <summary>As large as the scale asks for, or smaller if there are too many items for the screen.</summary>
    /// <param name="work">The part of the screen that isn't taken by the taskbar.</param>
    public static DockGeometry Fit(Box work, Theme t, int pinned, int unpinned, double scale, DockPosition position, bool reachEdge, bool mirrored, Func<int, bool>? isLine = null)
    {
        DockGeometry g = Create(t, pinned, unpinned, scale, position, reachEdge, mirrored, isLine);
        double room = g.Upright ? work.Height : work.Width, least = scale / 20;
        while (g.Width > room && scale > least) // more than once if rounding makes it too wide again
        {
            scale *= room / g.Width * 0.99;
            g = Create(t, pinned, unpinned, scale, position, reachEdge, mirrored, isLine);
        }
        return g;
    }

    /// <summary>The real x (at the sides) or y (at the bottom) of something this deep in the window.</summary>
    public float Across(float top, float depth) => Position == DockPosition.Left ? Depth - top - depth : top;

    /// <summary>A part of the window, in its real place.</summary>
    public Box Area(int left, int top, int right, int bottom)
    {
        int across = (int)Across(top, bottom - top);
        return Upright ? new(across, left, bottom - top, right - left) : new(Mirrored ? Width - right : left, across, right - left, bottom - top);
    }

    /// <summary>The bar at rest, in its real place in the window. Without the room for labels and large icons.</summary>
    public Box Bar => Area((int)BarLeft, (int)BarTop, (int)BarRight, (int)(BarTop + BarHeight));

    /// <summary>A pixel of the window, as if the dock were at the bottom.</summary>
    public (int X, int Y) FromWindow(int x, int y) => Position switch
    {
        DockPosition.Left => (y, Depth - 1 - x),
        DockPosition.Right => (y, x),
        _ => (Mirrored ? Width - 1 - x : x, y),
    };

    /// <summary>Where the window goes, in the middle of its edge.</summary>
    /// <param name="work">The part of the screen that isn't taken by the taskbar.</param>
    public Box OnScreen(Box work) => Position switch
    {
        DockPosition.Left => new(work.X + Edge - Depth, work.Y + (work.Height - Width) / 2, Depth, Width),
        DockPosition.Right => new(work.Right - Edge, work.Y + (work.Height - Width) / 2, Depth, Width),
        _ => new(work.X + (work.Width - Width) / 2, work.Bottom - Edge, Width, Depth),
    };
}
