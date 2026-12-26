using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace OpalShell.Platform;

/// <summary>Lets the user drag an app out of a window, as from the Start menu. Call it while the left button is down.</summary>
public static class AppDrag
{
    /// <summary>Returns when the app has been dropped or the drag was cancelled. The window keeps working meanwhile.</summary>
    /// <param name="target">An app's Start menu target.</param>
    /// <param name="picture">Shown at the pointer.</param>
    public static void Run(nint hwnd, string target, IconImage? picture)
    {
        ShellItems.IShellItemArray items = ShellItems.Of([target]);
        object? data = null;
        try
        {
            Marshal.ThrowExceptionForHR(items.BindToHandler(0, ShellItems.DataObject, typeof(IDataObject).GUID, out data));
            if (picture != null) Show(picture, (IDataObject)data);
            const uint link = 4; // never moves or copies the app itself
            Marshal.ThrowExceptionForHR(SHDoDragDrop(hwnd, (IDataObject)data, 0, link, out _));
        }
        finally
        {
            if (data != null) Marshal.ReleaseComObject(data);
            Marshal.ReleaseComObject(items);
        }
    }

    static void Show(IconImage picture, IDataObject data)
    {
        nint bitmap = TextImage.Bitmap(picture.Width, picture.Height, out nint bits);
        if (bitmap == 0) return;
        Marshal.Copy(picture.Pixels, 0, bits, picture.Pixels.Length);
        var image = new DragImage { Width = picture.Width, Height = picture.Height, X = picture.Width / 2, Y = picture.Height / 2, Bitmap = bitmap, Transparent = -1 };
        object helper = new DragHelper();
        try { if (((IDragSourceHelper)helper).InitializeFromBitmap(image, data) != 0) Gdi.DeleteObject(bitmap); } // Windows owns it otherwise
        finally { Marshal.ReleaseComObject(helper); }
    }

    /// <summary>Windows' own drawing of what is being dragged.</summary>
    [ComImport, Guid("4657278A-411B-11D2-839A-00C04FD918D0")] internal class DragHelper;

    [ComImport, Guid("4657278B-411B-11D2-839A-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDropTargetHelper
    {
        [PreserveSig] int DragEnter(nint hwnd, IDataObject data, in POINT at, uint effect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int DragOver(in POINT at, uint effect);
        [PreserveSig] int Drop(IDataObject data, in POINT at, uint effect);
    }

    [ComImport, Guid("DE5BF786-477A-11D2-839D-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDragSourceHelper { [PreserveSig] int InitializeFromBitmap(in DragImage image, IDataObject data); }

    [StructLayout(LayoutKind.Sequential)] struct DragImage { public int Width, Height, X, Y; public nint Bitmap; public int Transparent; }

    [DllImport("shell32")] static extern int SHDoDragDrop(nint hwnd, IDataObject data, nint source, uint effects, out uint effect);
}
