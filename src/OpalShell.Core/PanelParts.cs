namespace OpalShell.Core;

/// <summary>
/// The part of a panel that scrolls when there isn't room for all of it, in physical pixels. Its lines keep the place they have
/// before anything is scrolled; "at" is how far they have moved up.
/// </summary>
/// <param name="View">What can be seen of it, in the panel.</param>
/// <param name="Length">Of all lines together.</param>
public readonly record struct PanelScroll(Box View, int Length)
{
    public int Most => Math.Max(0, Length - View.Height);
    public int Clamp(int at) => Math.Clamp(at, 0, Most);

    /// <summary>The nearest position that shows a line completely.</summary>
    /// <param name="first">The first one that can be used: what is above it, such as its heading, is shown too.</param>
    /// <param name="last">The same for what is below the last one.</param>
    public int Reveal(Box line, int at, bool first = false, bool last = false)
    {
        int top = first ? 0 : line.Y - View.Y, bottom = last ? Length : line.Bottom - View.Y;
        if (bottom - top > View.Height) (top, bottom) = (line.Y - View.Y, line.Bottom - View.Y); // both don't fit, so the line itself
        if (bottom - at > View.Height) at = bottom - View.Height;
        return Clamp(Math.Min(at, top));
    }

    /// <summary>Whether any of a line can be seen.</summary>
    public bool Shows(Box line, int at) => (line with { Y = line.Y - at }).Overlaps(View);

    /// <summary>How long the mark at the side is, and how far below the top of the view.</summary>
    /// <param name="shortest">So that it can still be seen when the list is very long.</param>
    public (int Top, int Length) Mark(int at, int shortest)
    {
        if (Most == 0) return (0, View.Height);
        int length = Math.Clamp((int)((long)View.Height * View.Height / Length), Math.Min(shortest, View.Height), View.Height);
        return ((int)((long)(View.Height - length) * Clamp(at) / Most), length);
    }
}

/// <summary>Which page of a panel is open. The first one has no name.</summary>
public sealed class PanelPages
{
    readonly Stack<(string? Page, string From, int Scroll)> before = new();

    public string? Current { get; private set; }

    /// <param name="from">The button that opens it, to go back to.</param>
    /// <param name="scroll">How far the page that is left was scrolled.</param>
    public void Open(string page, string from, int scroll)
    {
        before.Push((Current, from, scroll));
        Current = page;
    }

    /// <returns>Where the user was, or null on the first page.</returns>
    public (string From, int Scroll)? Back()
    {
        if (!before.TryPop(out var was)) return null;
        Current = was.Page;
        return (was.From, was.Scroll);
    }
}
