using System.Globalization;

namespace OpalShell.Core;

/// <summary>What the Windows taskbar was like before OpalShell hid it. Kept in a file, so that it survives a crash.</summary>
/// <param name="Flags">The user's own taskbar setting, as Windows reports it. 1: hides automatically.</param>
/// <param name="Owner">The process that hid it.</param>
public readonly record struct TaskbarState(uint Flags, int Owner)
{
    public const uint AutoHide = 1;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Flags} {Owner}");

    /// <summary>Reads the file's text. If it is damaged, the answer is Windows' default: a taskbar that is always shown.</summary>
    public static TaskbarState Parse(string text)
    {
        string[] parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint flags)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int owner) ? new(flags, owner) : default;
    }
}
