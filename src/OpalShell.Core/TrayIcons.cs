using System.Buffers.Binary;
using System.Text;

namespace OpalShell.Core;

public enum TrayAction { Add, Change, Remove, Focus, SetVersion }

/// <summary>
/// What a program sends when it puts an icon beside the Windows clock. The format isn't documented, and any program can send
/// anything, so nothing in it is taken on trust.
/// </summary>
/// <param name="Window">The program's window that hears of clicks, or 0 if only the ID is given.</param>
/// <param name="Icon">Windows' number for the picture, or null if it stays the same.</param>
public sealed record TrayMessage(TrayAction Action, uint Window, uint Number, Guid Id, uint? Callback, uint? Icon, string? Tip, bool? Hidden, uint Version)
{
    const int Length = 964;

    /// <returns>Null if this is something else.</returns>
    public static TrayMessage? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < Length || Number(data, 0) != 0x34753423 || Number(data, 4) > 4 || Number(data, 8) < Length - 8) return null;
        uint flags = Number(data, 20);
        bool Has(uint flag) => (flags & flag) != 0;
        string? tip = null;
        if (Has(4))
        {
            tip = Encoding.Unicode.GetString(data[32..288]);
            if (tip.IndexOf('\0') is >= 0 and var end) tip = tip[..end];
            tip = tip.ReplaceLineEndings("\n").Trim();
        }
        return new((TrayAction)Number(data, 4), Number(data, 12), Number(data, 16), Has(0x20) ? new Guid(data[944..960]) : default,
            Has(1) ? Number(data, 24) : null, Has(2) ? Number(data, 28) : null, tip,
            Has(8) && (Number(data, 292) & 1) != 0 ? (Number(data, 288) & 1) != 0 : null, Number(data, 808));

        static uint Number(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
    }
}

/// <summary>An icon beside the Windows clock.</summary>
public sealed record TrayIcon(string Key, uint Window, uint Number, Guid Id, uint Callback = 0, uint Icon = 0, string Tip = "", bool Hidden = false, uint Version = 0)
{
    /// <summary>The first line of what the program says about it.</summary>
    public string Name => Tip.Split('\n')[0];

    /// <summary>What the program expects to hear when something happens to its icon. Since version 4 the pointer's place comes along.</summary>
    public (uint W, uint L) Message(uint what, int x, int y) =>
        Version >= 4 ? ((uint)(ushort)x | (uint)(ushort)y << 16, what | (Number & 0xFFFF) << 16) : (Number, what);
}

/// <summary>The icons of all programs, kept up to date from their messages.</summary>
public sealed class TrayList
{
    const int Most = 200;
    /// <summary>Windows' own sound, network and battery icons. The bar has its own.</summary>
    static readonly Guid[] Own = [new("7820AE73-23E3-4229-82C1-E41CB67D5B9C"), new("7820AE74-23E3-4229-82C1-E41CB67D5B9C"), new("7820AE75-23E3-4229-82C1-E41CB67D5B9C")];

    readonly List<TrayIcon> icons = [];

    public IReadOnlyList<TrayIcon> Icons => icons;

    /// <returns>The icon as it is now, or null if there is nothing to show for this message.</returns>
    public TrayIcon? Apply(TrayMessage message)
    {
        if (Own.Contains(message.Id)) return null;
        int at = icons.FindIndex(i => message.Id != default ? i.Id == message.Id : i.Window == message.Window && i.Number == message.Number);
        if (message.Action == TrayAction.Remove)
        {
            if (at >= 0) icons.RemoveAt(at);
            return null;
        }
        if (message.Action == TrayAction.Focus) return null;
        if (at < 0)
        {
            // A change to an unknown icon: it was added before anyone listened here.
            if (message.Window == 0 || message.Action == TrayAction.SetVersion || icons.Count >= Most) return null;
            string key = message.Id != default ? message.Id.ToString() : $"{message.Window}:{message.Number}";
            at = icons.Count;
            icons.Add(new(key, message.Window, message.Number, message.Id));
        }
        TrayIcon icon = icons[at];
        if (message.Action == TrayAction.SetVersion) return icons[at] = icon with { Version = message.Version };
        return icons[at] = icon with
        {
            // An updated program can come back with the same ID and a new window.
            Window = message.Window != 0 ? message.Window : icon.Window, Number = message.Window != 0 ? message.Number : icon.Number,
            Callback = message.Callback ?? icon.Callback, Icon = message.Icon ?? icon.Icon, Tip = message.Tip ?? icon.Tip, Hidden = message.Hidden ?? icon.Hidden,
        };
    }

    /// <summary>Drops the icons of programs that have gone without removing them.</summary>
    public bool Sweep(Func<uint, bool> exists) => icons.RemoveAll(i => !exists(i.Window)) > 0;
}
