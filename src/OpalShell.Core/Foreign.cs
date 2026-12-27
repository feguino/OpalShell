namespace OpalShell.Core;

/// <summary>For files that other people made, and that may be made to deceive.</summary>
public static class Foreign
{
    const int MaxBytes = 1 << 20;

    /// <summary>Reads a text file, unless it is far larger than any that is meant for OpalShell.</summary>
    /// <exception cref="IOException">It is too large, or can't be read.</exception>
    public static string Read(string file) =>
        new FileInfo(file).Length <= MaxBytes ? File.ReadAllText(file) : throw new IOException("The file is too large.");

    /// <summary>
    /// Characters that change how the text around them looks: a zero ends a message, a line break starts what seems to be
    /// another part of it, and some reverse the order of the letters.
    /// </summary>
    internal static bool Misleads(char c) => char.IsControl(c) || c is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    /// <summary>A name to show, without what doesn't belong in one.</summary>
    internal static string Name(string? text, int longest) => new string((text ?? "").Trim().Where(c => !Misleads(c)).Take(longest).ToArray()).Trim();

    /// <summary>One line for a list in a message. What can't be shown is marked, not left out.</summary>
    public static string Line(string? text)
    {
        const int longest = 300; // more than the longest name of a website, so its end is never cut off
        string line = new((text ?? "").Select(c => Misleads(c) ? '\uFFFD' : c).Take(longest).ToArray());
        return text?.Length > longest ? line + "…" : line;
    }
}
