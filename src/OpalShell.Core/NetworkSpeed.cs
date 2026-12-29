using System.Globalization;

namespace OpalShell.Core;

/// <summary>What has gone through an adapter until now, in bytes.</summary>
/// <param name="At">When it was read, in milliseconds.</param>
public readonly record struct NetworkCount(Guid Adapter, ulong Down, ulong Up, long At);

/// <summary>How much goes through the network, in bytes a second.</summary>
public readonly record struct NetworkSpeed(double Down, double Up)
{
    /// <summary>Between two readings, or null if they can't be compared: another adapter is in use, or Windows has started counting again.</summary>
    public static NetworkSpeed? Between(NetworkCount? before, NetworkCount? now)
    {
        if (before is not { } a || now is not { } b || a.Adapter != b.Adapter || b.At <= a.At || b.Down < a.Down || b.Up < a.Up) return null;
        double seconds = (b.At - a.At) / 1000.0;
        return new((b.Down - a.Down) / seconds, (b.Up - a.Up) / seconds);
    }

    /// <summary>Such as "120 KB/s" or "2.4 MB/s".</summary>
    /// <param name="digits">The number gets wide spaces before it until it is this long, so that what follows moves less.</param>
    public static string Text(double speed, CultureInfo culture, int digits = 0)
    {
        double size = speed / 1024;
        string unit = "speed.kb";
        if (Math.Round(size) >= 1000) (size, unit) = (size / 1024, "speed.mb");
        if (Math.Round(size) >= 1000) (size, unit) = (size / 1024, "speed.gb");
        bool part = unit != "speed.kb" && size < 9.95;
        return Words.Of(unit, size.ToString(part ? "0.0" : "0", culture).PadLeft(digits, '\u2007'));
    }

    /// <summary>The longest texts there are, to keep room for.</summary>
    public static IEnumerable<string> Widest => new[] { "speed.kb", "speed.mb", "speed.gb" }.Select(unit => Words.Of(unit, "999"));
}
