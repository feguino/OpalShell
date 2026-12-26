using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.App;

/// <param name="UseSet">Prefer OpalShell's own images.</param>
/// <param name="Dark">For a dark theme.</param>
readonly record struct IconStyle(int Pixels, bool UseSet, bool Dark);

/// <summary>Finds the picture for anything that can be pinned.</summary>
sealed class AppIcons(IconSet set)
{
    /// <summary>Whether there are images of OpalShell's own.</summary>
    public bool AnySet => set.Any;

    /// <summary>Always gives a picture, if need be a plain stand-in. Slow: call it from a ShellWorker.</summary>
    /// <param name="chosen">The user's own picture for it, or null.</param>
    /// <param name="binIs">Told whether the Recycle Bin is empty, if that is what the target is.</param>
    public IconImage Load(string target, IconStyle style, string? chosen, Action<bool>? binIs = null)
    {
        IconImage? image = FromFile(chosen, style);
        try
        {
            if (PinTarget.IsBin(target))
            {
                bool empty = RecycleBin.IsEmpty();
                binIs?.Invoke(empty);
                if (style.UseSet) image ??= FromFile(set.FindBin(empty, style.Dark), style);
            }
            else if (PinTarget.IsLauncher(target))
                image ??= (style.UseSet ? FromFile(set.FindLauncher(style.Dark), style) : null) ?? GlyphIcon.Apps(style.Pixels);
            else if (style.UseSet) image ??= FromFile(set.Find(target, style.Dark), style);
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
