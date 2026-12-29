using System.Globalization;
using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>One part of a symbol: a path as in SVG files, on a square of 24 by 24.</summary>
/// <param name="Solid">Filled. Otherwise it is a line of 1.5 with round ends.</param>
/// <param name="Strength">Less than 1 for what is there but not reached, such as the waves of a low volume.</param>
/// <param name="Gap">What is under it stays clear of it.</param>
public readonly record struct SymbolPart(string Path, bool Solid = false, double Strength = 1, bool Gap = false);

/// <summary>Turns the drawings in <see cref="Symbols"/> into pixels, sharp at every size.</summary>
public static partial class SymbolArt
{
    public const double Side = 24;
    const double Line = 1.5, Room = 1.4;
    const double Thinnest = 1.2; // pixels: thinner lines look gray

    /// <summary>How much of each pixel the symbol covers, top row first.</summary>
    public static byte[] Draw(IReadOnlyList<SymbolPart> parts, int size)
    {
        double scale = size / Side, half = Math.Max(Line * scale, Thinnest) / 2;
        var cover = new double[size * size];
        List<List<(double X, double Y)>>[] outlines = [.. parts.Select(p => Outline(p.Path))];
        double middle = Whole(size) % 2 / 2.0; // where the middle of a line belongs in a pixel
        List<List<(double X, double Y)>>[] thin = [.. outlines.Where((_, i) => !parts[i].Solid)];
        (double, double)[] columns = Fit(thin.SelectMany(o => Straight(o, true)), scale, middle), rows = Fit(thin.SelectMany(o => Straight(o, false)), scale, middle);
        for (int i = 0; i < parts.Count; i++)
        {
            SymbolPart part = parts[i];
            List<List<(double X, double Y)>> lines = outlines[i];
            if (part.Solid) Move(lines, scale, Fit(Straight(lines, true), scale, 0), Fit(Straight(lines, false), scale, 0)); else Move(lines, scale, columns, rows);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double away = Distance(lines, x + 0.5, y + 0.5, part.Solid) - (part.Solid ? 0 : half);
                    ref double pixel = ref cover[y * size + x];
                    if (part.Gap) pixel *= 1 - Math.Clamp(0.5 - away + Room * scale, 0, 1);
                    pixel = Math.Max(pixel, part.Strength * Math.Clamp(0.5 - away, 0, 1));
                }
        }
        return [.. cover.Select(c => (byte)Math.Round(c * 255))];
    }

    /// <summary>The nearest size where a line in the middle of a symbol covers whole pixels, so that both halves look the same.</summary>
    public static int SizeFor(double pixels)
    {
        int size = Math.Max(1, (int)Math.Round(pixels, MidpointRounding.AwayFromZero));
        return size % 2 == Whole(size) % 2 ? size : size + 1;
    }

    /// <summary>The width of a line in whole pixels.</summary>
    static int Whole(int size) => Math.Max(1, (int)Math.Round(Line * size / Side, MidpointRounding.AwayFromZero));

    /// <summary>Where the upright, or the level, straight lines are.</summary>
    static IEnumerable<double> Straight(List<List<(double X, double Y)>> lines, bool upright)
    {
        foreach (List<(double X, double Y)> line in lines)
            for (int i = 1; i < line.Count; i++)
            {
                var (a, b) = (line[i - 1], line[i]);
                double same = upright ? Math.Abs(a.X - b.X) : Math.Abs(a.Y - b.Y), along = upright ? Math.Abs(a.Y - b.Y) : Math.Abs(a.X - b.X);
                if (same < 0.001 && along > 1) yield return Math.Round(upright ? a.X : a.Y, 3);
            }
    }

    /// <summary>
    /// Straight lines between two pixels would be blurred over both. This gives each its nearest whole pixel, as fonts do
    /// for small letters.
    /// </summary>
    static (double From, double To)[] Fit(IEnumerable<double> straight, double scale, double middle) =>
        [.. straight.Distinct().Order().Select(at => (at * scale, Nearest(at * scale - middle, scale) + middle))];

    /// <summary>Halves go away from the middle, on both sides of it.</summary>
    static double Nearest(double at, double scale)
    {
        double low = Math.Floor(at), part = at - low;
        return Math.Abs(part - 0.5) > 0.0001 ? Math.Round(at) : at < Side * scale / 2 ? low : low + 1;
    }

    /// <summary>To pixels, with all that lies between the fitted lines moved along with them.</summary>
    static void Move(List<List<(double X, double Y)>> lines, double scale, (double From, double To)[] columns, (double From, double To)[] rows)
    {
        foreach (List<(double X, double Y)> line in lines)
            for (int i = 0; i < line.Count; i++) line[i] = (Along(columns, line[i].X * scale), Along(rows, line[i].Y * scale));

        static double Along((double From, double To)[] fitted, double at)
        {
            if (fitted.Length == 0) return at;
            int next = Array.FindIndex(fitted, f => f.From >= at);
            if (next < 0) return at + fitted[^1].To - fitted[^1].From;
            if (next == 0) return at + fitted[0].To - fitted[0].From;
            var (a, b) = (fitted[next - 1], fitted[next]);
            return a.To + (at - a.From) / (b.From - a.From) * (b.To - a.To);
        }
    }

    /// <summary>To the nearest line, or below 0 inside a solid shape.</summary>
    static double Distance(List<List<(double X, double Y)>> lines, double x, double y, bool solid)
    {
        double nearest = double.MaxValue;
        bool inside = false;
        foreach (List<(double X, double Y)> line in lines)
            for (int i = 1; i < line.Count; i++)
            {
                var (a, b) = (line[i - 1], line[i]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
                double along = length == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / length, 0, 1);
                double u = x - a.X - along * dx, v = y - a.Y - along * dy;
                nearest = Math.Min(nearest, u * u + v * v);
                if (a.Y > y != b.Y > y && x < a.X + (y - a.Y) / dy * dx) inside = !inside;
            }
        nearest = Math.Sqrt(nearest);
        return solid && inside ? -nearest : nearest;
    }

    /// <summary>A path as short straight lines. It knows the commands M, L, H, V, C, A (only parts of circles) and Z.</summary>
    public static List<List<(double X, double Y)>> Outline(string path)
    {
        var lines = new List<List<(double X, double Y)>>();
        string[] words = [.. Words().Matches(path).Select(m => m.Value)];
        double x = 0, y = 0;
        char command = ' ';
        for (int i = 0; i < words.Length;)
        {
            if (char.IsAsciiLetter(words[i][0])) command = words[i++][0];
            bool near = char.IsAsciiLetterLower(command); // counted from the point before
            double fromX = near ? x : 0, fromY = near ? y : 0;
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    (x, y) = (fromX + Next(), fromY + Next());
                    lines.Add([(x, y)]);
                    command = near ? 'l' : 'L';
                    break;
                case 'L': To(fromX + Next(), fromY + Next()); break;
                case 'H': To(fromX + Next(), y); break;
                case 'V': To(x, fromY + Next()); break;
                case 'C':
                    double x0 = x, y0 = y, x1 = fromX + Next(), y1 = fromY + Next(), x2 = fromX + Next(), y2 = fromY + Next(), x3 = fromX + Next(), y3 = fromY + Next();
                    for (int n = 1; n <= 24; n++)
                    {
                        double t = n / 24.0, s = 1 - t;
                        To(s * s * s * x0 + 3 * s * s * t * x1 + 3 * s * t * t * x2 + t * t * t * x3, s * s * s * y0 + 3 * s * s * t * y1 + 3 * s * t * t * y2 + t * t * t * y3);
                    }
                    break;
                case 'A':
                    double radius = Next();
                    if (Next() != radius || Next() != 0) throw new FormatException("Only circles: " + path);
                    bool large = Next() != 0, clockwise = Next() != 0;
                    Arc(radius, large, clockwise, fromX + Next(), fromY + Next());
                    break;
                case 'Z': To(lines[^1][0].X, lines[^1][0].Y); break;
                default: throw new FormatException("Not a path: " + path);
            }

            double Next() => i < words.Length ? double.Parse(words[i++], CultureInfo.InvariantCulture) : throw new FormatException("A path without its end: " + path);
        }
        return lines;

        void To(double toX, double toY)
        {
            (x, y) = (toX, toY);
            lines[^1].Add((x, y));
        }

        void Arc(double radius, bool large, bool clockwise, double toX, double toY)
        {
            double dx = toX - x, dy = toY - y, apart = Math.Sqrt(dx * dx + dy * dy);
            if (apart == 0) return;
            radius = Math.Max(radius, apart / 2);
            double aside = Math.Sqrt(radius * radius - apart * apart / 4) / apart * (large == clockwise ? -1 : 1);
            double middleX = (x + toX) / 2 - aside * dy, middleY = (y + toY) / 2 + aside * dx;
            double from = Math.Atan2(y - middleY, x - middleX), turn = Math.Atan2(toY - middleY, toX - middleX) - from;
            if (clockwise && turn < 0) turn += Math.Tau; else if (!clockwise && turn > 0) turn -= Math.Tau;
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(turn) / 0.13));
            for (int n = 1; n < steps; n++) To(middleX + radius * Math.Cos(from + turn * n / steps), middleY + radius * Math.Sin(from + turn * n / steps));
            To(toX, toY);
        }
    }

    [GeneratedRegex(@"[A-Za-z]|-?(\d+\.?\d*|\.\d+)")] private static partial Regex Words();
}
