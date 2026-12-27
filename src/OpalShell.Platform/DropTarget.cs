using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using OpalShell.Core;

namespace OpalShell.Platform;

public enum DropKind { None, Open, Pin, Recycle }

/// <summary>Lets other programs drag files, apps and web links onto a window.</summary>
public sealed class DropTarget : IDisposable
{
    const int MaxItems = 100;

    readonly nint hwnd;
    readonly Receiver receiver; // kept alive while Windows holds it

    /// <param name="over">Says what would happen at a point on the screen. Called often.</param>
    /// <param name="drop">Called once, at the end, unless the drag leaves.</param>
    public DropTarget(nint hwnd, Func<IReadOnlyList<string>, POINT, DropKind> over, Action<IReadOnlyList<string>, POINT> drop, Action leave, Action<Exception> failed)
    {
        this.hwnd = hwnd;
        receiver = new Receiver(hwnd, over, drop, leave, failed);
        Marshal.ThrowExceptionForHR(OleInitialize(0)); // for the life of the thread
        Marshal.ThrowExceptionForHR(RegisterDragDrop(hwnd, receiver));
    }

    public void Dispose() => RevokeDragDrop(hwnd);

    /// <summary>What is being dragged, as things that can be pinned. Empty if there is nothing usable.</summary>
    static List<string> Read(IDataObject data)
    {
        var found = new List<string>();
        Guid iid = typeof(ShellItems.IShellItemArray).GUID;
        if (SHCreateShellItemArrayFromDataObject(data, iid, out var items) == 0 && items != null)
            try
            {
                items.GetCount(out uint count);
                for (uint i = 0; i < Math.Min(count, MaxItems + 1); i++)
                {
                    if (items.GetItemAt(i, out ShellName.IShellItem item) != 0) continue;
                    try { if (Target(item) is { } target) found.Add(target); }
                    finally { Marshal.ReleaseComObject(item); }
                }
            }
            finally { Marshal.ReleaseComObject(items); }
        if (found.Count == 0) found = Files(data);
        if (found.Count == 0 && PinTarget.FindLink(Link(data)) is { } link) found.Add(link);
        return found.Count > MaxItems ? [] : found;
    }

    static string? Target(ShellName.IShellItem item)
    {
        if (ShellName.Name(item, 0x80058000) is { Length: > 0 } path) return path; // SIGDN_FILESYSPATH
        // A Start menu entry gives only its app ID. Other things without a path, such as This PC, are not in that folder.
        return ShellName.Name(item, 0x80028000) is { Length: > 0 } id && ShellName.Exists(AppWindows.AppsFolder + id) ? AppWindows.AppsFolder + id : null;
    }

    /// <summary>The plain list of files that programs other than Explorer offer.</summary>
    static List<string> Files(IDataObject data)
    {
        var found = new List<string>();
        Use(data, 15, drop => // CF_HDROP
        {
            uint count = DragQueryFileW(drop, uint.MaxValue, null, 0);
            for (uint i = 0; i < Math.Min(count, MaxItems + 1); i++)
            {
                var path = new char[DragQueryFileW(drop, i, null, 0) + 1];
                uint length = DragQueryFileW(drop, i, path, (uint)path.Length);
                if (length > 0) found.Add(new string(path, 0, (int)length));
            }
        });
        return found;
    }

    static string? Link(IDataObject data)
    {
        string? link = null;
        Use(data, RegisterClipboardFormatW("UniformResourceLocatorW"), memory =>
        {
            nint text = GlobalLock(memory);
            if (text == 0) return;
            try { link = Marshal.PtrToStringUni(text, (int)Math.Min(GlobalSize(memory) / 2, 4000)).Split('\0')[0]; }
            finally { GlobalUnlock(memory); }
        });
        return link;
    }

    /// <summary>Reads one format, if it is offered.</summary>
    static void Use(IDataObject data, uint kind, Action<nint> read)
    {
        var format = new FORMATETC { cfFormat = (short)kind, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        if (data.QueryGetData(ref format) != 0) return;
        data.GetData(ref format, out STGMEDIUM medium);
        try { if (medium.tymed == TYMED.TYMED_HGLOBAL) read(medium.unionmember); }
        finally { ReleaseStgMedium(ref medium); }
    }

    sealed class Receiver(nint hwnd, Func<IReadOnlyList<string>, POINT, DropKind> over, Action<IReadOnlyList<string>, POINT> drop, Action leave, Action<Exception> failed) : IDropTarget
    {
        IReadOnlyList<string> items = [];
        AppDrag.IDropTargetHelper? picture; // draws what is dragged, during a drag

        int IDropTarget.DragEnter(IDataObject data, uint keys, POINT at, ref uint effect)
        {
            items = [];
            Guard(() => items = Read(data));
            uint shown = effect = Allowed(at, effect);
            Guard(() => (picture ??= (AppDrag.IDropTargetHelper)new AppDrag.DragHelper()).DragEnter(hwnd, data, at, shown));
            return 0;
        }

        int IDropTarget.DragOver(uint keys, POINT at, ref uint effect)
        {
            effect = Allowed(at, effect);
            picture?.DragOver(at, effect);
            return 0;
        }

        uint Allowed(POINT at, uint offered)
        {
            var kind = DropKind.None;
            if (items.Count > 0) Guard(() => kind = over(items, at));
            return Effect(kind, offered);
        }

        int IDropTarget.DragLeave()
        {
            items = [];
            picture?.DragLeave();
            Forget();
            Guard(leave);
            return 0;
        }

        void Forget()
        {
            if (picture != null) Marshal.ReleaseComObject(picture);
            picture = null;
        }

        int IDropTarget.Drop(IDataObject data, uint keys, POINT at, ref uint effect)
        {
            uint offered = effect;
            picture?.Drop(data, at, effect); // first, so it is gone before any question appears
            Forget();
            var kind = DropKind.None;
            if (items.Count > 0) Guard(() => { kind = over(items, at); if (Effect(kind, offered) != 0) drop(items, at); });
            // For the bin, "none" tells the source that the files are taken care of, so it doesn't delete them itself.
            effect = kind == DropKind.Recycle ? 0 : Effect(kind, offered);
            items = [];
            Guard(leave);
            return 0;
        }

        /// <summary>
        /// A link or a copy, whichever is offered. Only the bin shows a move, and only if the source lets its files go.
        /// </summary>
        static uint Effect(DropKind kind, uint offered)
        {
            const uint copy = 1, move = 2, link = 4;
            if (kind == DropKind.None) return 0;
            if (kind == DropKind.Recycle) return offered & move;
            uint first = kind == DropKind.Pin ? link : copy;
            return (offered & first) != 0 ? first : offered & (copy | link);
        }

        void Guard(Action action) // an exception must never cross into Windows' code
        {
            try { action(); }
            catch (Exception ex) { failed(ex); }
        }
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDropTarget
    {
        [PreserveSig] int DragEnter(IDataObject data, uint keys, POINT at, ref uint effect);
        [PreserveSig] int DragOver(uint keys, POINT at, ref uint effect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop(IDataObject data, uint keys, POINT at, ref uint effect);
    }

    [DllImport("ole32")] static extern int OleInitialize(nint reserved);
    [DllImport("ole32")] static extern int RegisterDragDrop(nint hwnd, IDropTarget target);
    [DllImport("ole32")] static extern int RevokeDragDrop(nint hwnd);
    [DllImport("ole32")] static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    [DllImport("shell32")] static extern int SHCreateShellItemArrayFromDataObject(IDataObject data, in Guid iid, out ShellItems.IShellItemArray? items);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern uint DragQueryFileW(nint drop, uint i, char[]? path, uint length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string name);
    [DllImport("kernel32")] static extern nint GlobalLock(nint data);
    [DllImport("kernel32")] static extern bool GlobalUnlock(nint data);
    [DllImport("kernel32")] static extern nuint GlobalSize(nint data);
}
