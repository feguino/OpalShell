namespace OpalShell.Core;

/// <summary>Work on pictures of 4 bytes for each pixel: blue, green, red and how opaque it is, top row first.</summary>
public static class Picture
{
    /// <summary>
    /// Windows gives some icons with full colours at their soft edges, and others with colours already weakened there, as
    /// drawing needs them, and doesn't say which. A colour stronger than its opacity gives it away. Left as they are, such
    /// icons get bright, jagged edges.
    /// </summary>
    public static void Premultiply(byte[] pixels)
    {
        bool full = false;
        for (int i = 0; i < pixels.Length && !full; i += 4) full = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) > pixels[i + 3];
        if (!full) return;
        for (int i = 0; i < pixels.Length; i += 4)
            for (int c = 0; c < 3; c++) pixels[i + c] = (byte)((pixels[i + c] * pixels[i + 3] + 127) / 255);
    }

    /// <summary>The visible part as a square icon, in the middle and as large as it fits, whatever border it had.</summary>
    public static byte[] Fit(byte[] pixels, int width, int height, int size)
    {
        var (left, top, right, bottom) = Visible(pixels, width, height);
        double side = Math.Max(right - left, bottom - top) * Room, step = side / size;
        (int First, float[] Shares)[] across = Shares((left + right - side) / 2), down = Shares((top + bottom - side) / 2);

        // First every column that is needed, then every row.
        var narrow = new float[size * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < size; x++)
                Add(narrow, (y * size + x) * 4, across[x], width, n => pixels.AsSpan((y * width + n) * 4, 4));
        var result = new byte[size * size * 4];
        var sum = new float[4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Array.Clear(sum);
                var (first, shares) = down[y];
                for (int n = Math.Max(0, -first); n < shares.Length && first + n < height; n++)
                    for (int c = 0; c < 4; c++) sum[c] += shares[n] * narrow[((first + n) * size + x) * 4 + c];
                int at = (y * size + x) * 4;
                byte cover = result[at + 3] = (byte)Math.Clamp(sum[3] + 0.5f, 0, 255);
                for (int c = 0; c < 3; c++) result[at + c] = (byte)Math.Clamp(sum[c] + 0.5f, 0, cover); // sharpening may overshoot
            }
        return result;

        // How much each old pixel counts for a new one (Catmull-Rom). What is outside the picture counts as transparent.
        (int, float[])[] Shares(double start)
        {
            double reach = Math.Max(1, step);
            var all = new (int, float[])[size];
            for (int i = 0; i < size; i++)
            {
                double centre = start + (i + 0.5) * step - 0.5;
                int first = (int)Math.Ceiling(centre - 2 * reach), last = (int)Math.Floor(centre + 2 * reach);
                var shares = new float[last - first + 1];
                for (int n = 0; n < shares.Length; n++) shares[n] = (float)Weight(Math.Abs(first + n - centre) / reach);
                float total = shares.Sum();
                for (int n = 0; n < shares.Length; n++) shares[n] /= total;
                all[i] = (first, shares);
            }
            return all;
        }
    }

    delegate ReadOnlySpan<byte> Pixel(int n);

    static void Add(float[] to, int at, (int First, float[] Shares) from, int count, Pixel pixel)
    {
        for (int n = Math.Max(0, -from.First); n < from.Shares.Length && from.First + n < count; n++)
        {
            ReadOnlySpan<byte> p = pixel(from.First + n);
            for (int c = 0; c < 4; c++) to[at + c] += from.Shares[n] * p[c];
        }
    }

    static double Weight(double x) => x < 1 ? (1.5 * x - 2.5) * x * x + 1 : x < 2 ? ((-0.5 * x + 2.5) * x - 4) * x + 2 : 0;

    /// <summary>The icon is this much smaller than its place, which leaves room for soft edges.</summary>
    public const double Room = 1.04;

    /// <summary>The box around everything at least half opaque, so faint shadows don't count.</summary>
    public static (int Left, int Top, int Right, int Bottom) Visible(byte[] pixels, int width, int height)
    {
        int left = width, top = height, right = 0, bottom = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (pixels[(y * width + x) * 4 + 3] >= 128)
                {
                    left = Math.Min(left, x); right = Math.Max(right, x + 1);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1);
                }
        return right > left ? (left, top, right, bottom) : (0, 0, width, height);
    }
}
