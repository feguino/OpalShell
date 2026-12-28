namespace OpalShell.Core;

public enum BluetoothKind { Other, Keyboard, Mouse, Controller, Headphones, Speaker, Phone, Computer }

/// <summary>What a device says of itself: standard numbers, or -1 for what it doesn't say.</summary>
/// <param name="Major">Its class, from classic Bluetooth.</param>
/// <param name="Look">Its appearance, from Bluetooth Low Energy.</param>
public readonly record struct BluetoothClues(int Major = -1, int Minor = -1, int Look = -1, int LookPart = -1)
{
    public BluetoothKind Kind => Major switch
    {
        1 => BluetoothKind.Computer,
        2 => BluetoothKind.Phone,
        4 => Minor switch { 1 or 2 or 6 => BluetoothKind.Headphones, 5 or 7 or 8 or 10 => BluetoothKind.Speaker, _ => BluetoothKind.Other },
        5 => (Minor & 15) is 1 or 2 ? BluetoothKind.Controller : (Minor & 0x10) != 0 ? BluetoothKind.Keyboard : (Minor & 0x20) != 0 ? BluetoothKind.Mouse : BluetoothKind.Other, // the keyboard first: some have both
        _ => Look switch
        {
            1 => BluetoothKind.Phone,
            2 => BluetoothKind.Computer,
            15 => LookPart switch { 1 => BluetoothKind.Keyboard, 2 => BluetoothKind.Mouse, 3 or 4 => BluetoothKind.Controller, _ => BluetoothKind.Other },
            33 => BluetoothKind.Speaker,
            37 => BluetoothKind.Headphones,
            _ => BluetoothKind.Other,
        },
    };
}

/// <summary>A Bluetooth device that is paired with this PC, or nearby and could be.</summary>
/// <param name="Id">Windows' name for it, for pairing.</param>
/// <param name="Name">Empty if it doesn't say.</param>
/// <param name="LowEnergy">It was found with Bluetooth Low Energy. Many devices are found both ways.</param>
public sealed record BluetoothEntry(string Id, string Address, string Name, BluetoothKind Kind, bool LowEnergy, bool Paired, bool Connected)
{
    /// <summary>
    /// Each device once. Paired ones come first, those that are connected before the others. Devices nearby stay in the order they were
    /// found, so that none moves away from under the pointer.
    /// </summary>
    public static IReadOnlyList<BluetoothEntry> Join(IEnumerable<BluetoothEntry> found)
    {
        List<BluetoothEntry> all = found.GroupBy(e => e.Address == "" ? e.Id : e.Address, StringComparer.OrdinalIgnoreCase).Select(One).ToList();
        return [.. all.Where(e => e.Paired).OrderBy(e => !e.Connected).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Id, StringComparer.Ordinal), .. all.Where(e => !e.Paired)];

        static BluetoothEntry One(IGrouping<string, BluetoothEntry> same)
        {
            BluetoothEntry main = same.OrderBy(e => !e.Paired).ThenBy(e => e.LowEnergy).First(); // headphones play only when paired the classic way
            return main with
            {
                Name = main.Name != "" ? main.Name : same.FirstOrDefault(e => e.Name != "")?.Name ?? "",
                Kind = main.Kind != BluetoothKind.Other ? main.Kind : same.FirstOrDefault(e => e.Kind != BluetoothKind.Other)?.Kind ?? BluetoothKind.Other,
                Connected = same.Any(e => e.Connected),
            };
        }
    }
}

public enum PairStage
{
    Working,
    /// <summary>The user has to say whether the device shows the same code.</summary>
    Compare,
    /// <summary>The user has to type the code on the device.</summary>
    Type,
    Done,
    /// <summary>It didn't answer, or refused.</summary>
    Failed,
    /// <summary>The codes were not the same, or nobody said so in time.</summary>
    WrongCode,
    /// <summary>It can only be paired in Windows' settings.</summary>
    Elsewhere,
}

/// <param name="Code">For Compare and Type.</param>
public readonly record struct PairStep(PairStage Stage, string Code = "");
