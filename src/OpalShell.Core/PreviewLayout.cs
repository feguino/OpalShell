namespace OpalShell.Core;

public readonly record struct Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>One window in the preview panel.</summary>
public readonly record struct PreviewCard(Box Area, Box Title, Box Close, Box Picture);

/// <summary>Where the window previews go, in physical pixels from the panel's top left corner.</summary>
public sealed record PreviewLayout(int Width, int Height, IReadOnlyList<PreviewCard> Cards)
{
    /// <param name="room">The widest the panel may be. Cards shrink to fit; those that still don't fit are left out.</param>
    public static PreviewLayout Create(int windows, double scale, int room)
    {
        int Px(double v) => (int)Math.Round(v * scale);
        int margin = Px(6), gap = Px(4), inner = Px(8), title = Px(24), picture = Px(124), smallest = Px(110);
        int fits = Math.Max(1, (room - 2 * margin + gap) / (smallest + gap));
        int count = Math.Min(windows, fits);
        if (count <= 0) return new(0, 0, []);
        int width = Math.Min(Px(216), (room - 2 * margin - (count - 1) * gap) / count);
        int height = inner + title + Px(4) + picture + inner;
        var cards = new List<PreviewCard>(count);
        for (int i = 0; i < count; i++)
        {
            int x = margin + i * (width + gap), y = margin;
            cards.Add(new(new(x, y, width, height),
                new(x + inner, y + inner, width - 2 * inner - title - gap, title),
                new(x + width - inner - title, y + inner, title, title),
                new(x + inner, y + inner + title + Px(4), width - 2 * inner, picture)));
        }
        return new(2 * margin + count * width + (count - 1) * gap, 2 * margin + height, cards);
    }

    /// <summary>The largest centred box with these proportions, never bigger than the original.</summary>
    public static Box Fit(Box area, int width, int height)
    {
        if (width <= 0 || height <= 0) return area;
        double scale = Math.Min(1, Math.Min(area.Width / (double)width, area.Height / (double)height));
        int w = Math.Max(1, (int)(width * scale)), h = Math.Max(1, (int)(height * scale));
        return new(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
    }
}
