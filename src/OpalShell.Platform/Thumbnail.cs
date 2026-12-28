using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>A live picture of another window, or the last one of a minimized window (its icon if it was never seen), drawn by Windows on top of ours. This process never sees its pixels.</summary>
public sealed class Thumbnail : IDisposable
{
    nint id;

    Thumbnail(nint id) => this.id = id;

    /// <summary>Null if the window has just closed.</summary>
    public static Thumbnail? Show(nint owner, nint window, Box area)
    {
        if (DwmRegisterThumbnail(owner, window, out nint id) != 0) return null;
        DwmQueryThumbnailSourceSize(id, out SIZE size);
        Box at = PreviewLayout.Fit(area, size.Width, size.Height);
        var p = new Properties { Flags = 1 | 4 | 8, Target = new RECT { Left = at.X, Top = at.Y, Right = at.Right, Bottom = at.Bottom }, Opacity = 255, Visible = 1 };
        DwmUpdateThumbnailProperties(id, p);
        return new Thumbnail(id);
    }

    public void Dispose() { if (id != 0) DwmUnregisterThumbnail(id); id = 0; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Properties { public int Flags; public RECT Target, Source; public byte Opacity; public int Visible, ClientOnly; }

    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(nint owner, nint window, out nint id);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(nint id);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(nint id, out SIZE size);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(nint id, in Properties p);
}
