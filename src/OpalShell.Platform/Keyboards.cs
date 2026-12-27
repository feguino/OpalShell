using System.Runtime.InteropServices;
using Microsoft.Win32;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>The keyboards the user can type with, and the one in use.</summary>
public static class Keyboards
{
    const string Known = @"SYSTEM\CurrentControlSet\Control\Keyboard Layouts";

    /// <summary>Windows' numbers for them. Quick.</summary>
    public static nint[] Handles()
    {
        var all = new nint[GetKeyboardLayoutList(0, null)];
        int count = GetKeyboardLayoutList(all.Length, all);
        return count < all.Length ? all[..count] : all;
    }

    public static KeyboardLayout Describe(nint handle)
    {
        var name = new char[85]; // LOCALE_NAME_MAX_LENGTH
        int length = LCIDToLocaleName((uint)(handle & 0xFFFF), name, name.Length, 0);
        return new(handle, length > 1 ? new string(name, 0, length - 1) : "", NameOf(handle));
    }

    /// <summary>The one used in a window, or 0 if Windows doesn't say, as for some consoles.</summary>
    public static nint InUse(nint window) => GetWindowThreadProcessId(window, out _) is not 0 and var thread ? GetKeyboardLayout(thread) : 0;

    /// <summary>Asks a window to change to another one. Windows then uses it everywhere, unless the user gave each window its own.</summary>
    /// <returns>False if Windows doesn't allow it: that window belongs to an administrator's program.</returns>
    public static bool Use(nint window, nint layout) => PostMessageW(window, 0x50, 0, layout); // WM_INPUTLANGCHANGEREQUEST

    static string NameOf(nint handle)
    {
        uint number = (uint)handle, high = number >> 16;
        using RegistryKey? all = Registry.LocalMachine.OpenSubKey(Known);
        if (all == null) return "";
        string? id = (high & 0xF000) switch
        {
            0xF000 => all.GetSubKeyNames().FirstOrDefault(n => Text(all, n, "Layout Id") is { } own && own.Equals($"{high & 0xFFF:x4}", StringComparison.OrdinalIgnoreCase)), // a variant
            0xE000 => $"{number:x8}", // an older input method
            _ => $"{high:x8}",
        };
        if (id == null) return "";
        if (Text(all, id, "Layout Display Name") is { } display) // in Windows' language
        {
            var text = new char[260];
            if (SHLoadIndirectString(display, text, text.Length, 0) == 0) return new string(text, 0, Array.IndexOf(text, '\0'));
        }
        return Text(all, id, "Layout Text") ?? "";
    }

    static string? Text(RegistryKey all, string id, string value)
    {
        using RegistryKey? key = all.OpenSubKey(id);
        return key?.GetValue(value) as string;
    }

    [DllImport("user32")] static extern int GetKeyboardLayoutList(int count, nint[]? list);
    [DllImport("user32")] static extern nint GetKeyboardLayout(uint thread);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int LCIDToLocaleName(uint locale, [Out] char[] name, int count, uint flags);
    [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, [Out] char[] text, int count, nint reserved);
}
