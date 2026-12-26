using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.App;

/// <param name="Pack">For IconPackStore.Open.</param>
/// <param name="Dark">For a dark theme.</param>
/// <param name="Edition">Another number reads the pack again.</param>
readonly record struct IconStyle(int Pixels, string Pack, bool Dark, int Edition);

/// <summary>Finds the picture for anything that can be pinned.</summary>
sealed class AppIcons(IconPackStore packs)
{
    readonly Lock reading = new();
    (string Pack, int Edition, IconSet? Set)? last;

    public IconPackStore Packs => packs;

    IconSet? Set(IconStyle style)
    {
        lock (reading)
        {
            if (last is not { } l || (l.Pack, l.Edition) != (style.Pack, style.Edition)) last = l = (style.Pack, style.Edition, packs.Open(style.Pack));
            return l.Set;
        }
    }

    /// <summary>Always gives a picture, if need be a plain stand-in. Slow: call it from a ShellWorker.</summary>
    /// <param name="chosen">The user's own picture for it, or null.</param>
    /// <param name="binIs">Told whether the Recycle Bin is empty, if that is what the target is.</param>
    public IconImage Load(string target, IconStyle style, string? chosen, Action<bool>? binIs = null)
    {
        IconImage? image = FromFile(chosen, style);
        IconSet? set = Set(style);
        try
        {
            if (PinTarget.IsBin(target))
            {
                bool empty = RecycleBin.IsEmpty();
                binIs?.Invoke(empty);
                image ??= FromFile(set?.FindBin(empty, style.Dark), style);
            }
            else if (PinTarget.IsLauncher(target))
                image ??= FromFile(set?.FindLauncher(style.Dark), style) ?? GlyphIcon.Apps(style.Pixels);
            else image ??= FromFile(set?.Find(target, style.Dark), style);
            return image ?? (PinTarget.IsLink(target) ? GlyphIcon.Link(style.Pixels) : ShellIcon.Load(target, style.Pixels));
        }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.Write($"icon for {target}: {ex.Message}");
            // A plain stand-in, for example while its drive is unplugged.
            return PinTarget.IsApp(target) ? ShellIcon.Load(Path.Combine(Environment.SystemDirectory, "cmd.exe"), style.Pixels) : GlyphIcon.Missing(style.Pixels);
        }
    }

    static IconImage? FromFile(string? file, IconStyle style)
    {
        if (file == null) return null;
        try { return ImageFile.Load(file, style.Pixels); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"icon {file}: {ex.Message}");
            return null; // the next best icon
        }
    }
}
