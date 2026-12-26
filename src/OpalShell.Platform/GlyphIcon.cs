using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Icons drawn by OpalShell: a white symbol on a rounded square.</summary>
public static class GlyphIcon
{
    public static IconImage Link(int size) => Draw("\uE774", size, Argb.Parse("#2F7FE6"));     // a globe
    public static IconImage Apps(int size) => Draw("\uF0E2", size, Argb.Parse("#5B5BD6"));     // a grid
    public static IconImage Missing(int size) => Draw("\uE7C3", size, Argb.Parse("#7A8290"));  // a page

    static IconImage Draw(string glyph, int size, Argb back)
    {
        var pixels = new byte[size * size * 4];
        double radius = size * 0.22, half = size / 2.0;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance to the edge of the rounded square, as how much of the pixel is inside it.
                double dx = Math.Max(0, Math.Abs(x + 0.5 - half) - (half - radius)), dy = Math.Max(0, Math.Abs(y + 0.5 - half) - (half - radius));
                double cover = Math.Clamp(radius - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1);
                Set(pixels, (y * size + x) * 4, back.B * cover, back.G * cover, back.R * cover, 255 * cover);
            }

        IconImage symbol = TextImage.Draw(glyph, (int)(size * 0.6), size, 255, 255, 255, "Segoe Fluent Icons");
        int left = (size - symbol.Width) / 2, top = (size - symbol.Height) / 2;
        for (int y = Math.Max(0, -top); y < symbol.Height && y + top < size; y++)
            for (int x = 0; x < symbol.Width; x++)
            {
                int at = ((y + top) * size + x + left) * 4;
                double ink = symbol.Pixels[(y * symbol.Width + x) * 4 + 3] / 255.0;
                Set(pixels, at, Mix(pixels[at]), Mix(pixels[at + 1]), Mix(pixels[at + 2]), Mix(pixels[at + 3]));
                double Mix(byte under) => under + (255 - under) * ink;
            }
        return new IconImage(size, size, pixels);
    }

    static void Set(byte[] p, int at, double b, double g, double r, double a) =>
        (p[at], p[at + 1], p[at + 2], p[at + 3]) = ((byte)b, (byte)g, (byte)r, (byte)a);
}
