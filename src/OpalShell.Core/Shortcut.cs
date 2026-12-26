using System.Diagnostics.CodeAnalysis;

namespace OpalShell.Core;

[Flags]
public enum ShortcutKeys { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 } // Windows' own values

/// <summary>A key combination that works in every app, such as Ctrl+Alt+D.</summary>
/// <param name="Key">Windows' code for the key.</param>
public readonly record struct Shortcut(ShortcutKeys Held, int Key)
{
    static readonly ShortcutKeys[] Order = [ShortcutKeys.Win, ShortcutKeys.Ctrl, ShortcutKeys.Alt, ShortcutKeys.Shift];

    /// <summary>Letters, digits, F1 to F12 and Space, with at least Ctrl, Alt or Win, so it can't get in the way of typing.</summary>
    public bool Usable => KeyName != null && (Held & ~ShortcutKeys.Shift) != 0;

    string? KeyName => Key switch
    {
        (>= 'A' and <= 'Z') or (>= '0' and <= '9') => ((char)Key).ToString(),
        >= 0x70 and <= 0x7B => $"F{Key - 0x6F}",
        0x20 => "Space",
        _ => null,
    };

    /// <summary>With the names of the keys in the language in use. ToString always gives those of the settings file.</summary>
    public string Text => string.Join("+", ToString().Split('+').Select(k => k switch
    {
        "Win" => Words.Of("key.win"), "Ctrl" => Words.Of("key.ctrl"), "Alt" => Words.Of("key.alt"), "Shift" => Words.Of("key.shift"), "Space" => Words.Of("key.space"), _ => k,
    }));

    public override string ToString()
    {
        ShortcutKeys held = Held;
        return string.Join("+", Order.Where(k => (held & k) != 0).Select(k => k.ToString()).Append(KeyName ?? "?"));
    }

    public static bool TryParse(string text, [NotNullWhen(true)] out Shortcut? shortcut)
    {
        shortcut = null;
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        var held = ShortcutKeys.None;
        foreach (string part in parts[..^1])
        {
            int i = Array.FindIndex(Order, k => k.ToString().Equals(part, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return false;
            held |= Order[i];
        }
        for (int key = 0x20; key <= 0x7B; key++)
            if (new Shortcut(held, key) is { Usable: true } found && found.KeyName!.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) { shortcut = found; return true; }
        return false;
    }
}
