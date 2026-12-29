using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Windows' own file and message dialogs. They return when closed; the owner keeps drawing meanwhile.</summary>
public static class Dialogs
{
    static string Profiles => Words.Of("profile.kind") + " (*.json)\0*.json\0\0";
    static string AllFiles => Words.Of("dialog.files") + "\0*.*\0\0";
    static string Calendars => Words.Of("dialog.calendars") + " (*.ics)\0*.ics\0\0";
    static string Pictures => Words.Of("dialog.pictures") + "\0*.png;*.ico;*.jpg;*.jpeg;*.webp;*.bmp;*.gif\0\0";

    /// <returns>The chosen file, or null if canceled.</returns>
    public static string? Save(nint owner, string title, string name) => Ask(owner, title, name, true, Profiles);
    public static string? Open(nint owner, string title) => Ask(owner, title, "", false, Profiles);
    public static string? OpenPicture(nint owner, string title) => Ask(owner, title, "", false, Pictures);

    public static string? OpenCalendar(nint owner, string title) => Ask(owner, title, "", false, Calendars);
    public static string? OpenFile(nint owner, string title) => Ask(owner, title, "", false, AllFiles);

    /// <returns>The chosen folder, or null if canceled.</returns>
    public static string? OpenFolder(nint owner, string title)
    {
        var dialog = (IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"), true)!)!; // FileOpenDialog
        try
        {
            Marshal.ThrowExceptionForHR(dialog.SetOptions(0x20 | 0x40 | 0x8 | 0x800)); // folders, real ones only, keep the current folder, must exist
            Marshal.ThrowExceptionForHR(dialog.SetTitle(title));
            int result = dialog.Show(owner);
            if (result == unchecked((int)0x800704C7)) return null; // canceled
            if (result != 0 || dialog.GetResult(out ShellName.IShellItem item) != 0) throw new IOException(Words.Of("error.folderDialog", $"0x{result:X}"));
            try { return ShellName.Name(item, 0x80058000) ?? throw new IOException(Words.Of("error.folderPath")); } // SIGDN_FILESYSPATH
            finally { Marshal.ReleaseComObject(item); }
        }
        finally { Marshal.ReleaseComObject(dialog); }
    }

    // The unused methods hold their place in the interface.
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(nint owner);
        void SetFileTypes();
        void SetFileTypeIndex();
        void GetFileTypeIndex();
        void Advise();
        void Unadvise();
        [PreserveSig] int SetOptions(uint options);
        void GetOptions();
        void SetDefaultFolder();
        void SetFolder();
        void GetFolder();
        void GetCurrentSelection();
        void SetFileName();
        void GetFileName();
        [PreserveSig] int SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel();
        void SetFileNameLabel();
        [PreserveSig] int GetResult(out ShellName.IShellItem item);
    }

    static readonly int[] ownColors = Enumerable.Repeat(0xFFFFFF, 16).ToArray(); // the dialog's empty places, filled by the user

    /// <param name="now">What the dialog starts with.</param>
    /// <returns>The chosen color, or null if canceled.</returns>
    public static Argb? Color(nint owner, Argb now)
    {
        GCHandle own = GCHandle.Alloc(ownColors, GCHandleType.Pinned);
        try
        {
            var c = new CHOOSECOLOR { Size = Marshal.SizeOf<CHOOSECOLOR>(), Owner = owner, Result = now.R | now.G << 8 | now.B << 16, Custom = own.AddrOfPinnedObject(), Flags = 0x1 | 0x2 }; // start with Result, all parts open
            if (ChooseColorW(ref c)) return new(255, (byte)c.Result, (byte)(c.Result >> 8), (byte)(c.Result >> 16));
            int error = CommDlgExtendedError();
            return error == 0 ? null : throw new IOException(Words.Of("error.colorDialog", $"0x{error:X}"));
        }
        finally { own.Free(); }
    }

    public static void Error(nint owner, string text) => MessageBoxW(owner, text, "OpalShell", 0x10 | Reading);
    public static bool Confirm(nint owner, string text) => MessageBoxW(owner, text, "OpalShell", 0x20 | 1 | Reading) == 1; // OK or Cancel
    static uint Reading => Words.RightToLeft ? 0x180000u : 0; // MB_RIGHT, MB_RTLREADING

    static string? Ask(nint owner, string title, string name, bool save, string filter)
    {
        const int max = 4096;
        nint buffer = Marshal.AllocHGlobal(max * 2);
        try
        {
            Marshal.Copy((name + "\0").ToCharArray(), 0, buffer, name.Length + 1);
            var o = new OPENFILENAME { Size = Marshal.SizeOf<OPENFILENAME>(), Owner = owner, Filter = filter, File = buffer, MaxFile = max, Title = title, DefaultExtension = save ? "json" : null };
            // Explorer style, keep the current folder, path must exist; then ask before replacing, or the file must exist.
            o.Flags = 0x80000 | 0x8 | 0x800 | (save ? 0x2 : 0x1000) | 0x4;
            if (save ? GetSaveFileNameW(ref o) : GetOpenFileNameW(ref o)) return Marshal.PtrToStringUni(buffer);
            int error = CommDlgExtendedError();
            return error == 0 ? null : throw new IOException(Words.Of("error.fileDialog", $"0x{error:X}"));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OPENFILENAME
    {
        public int Size; public nint Owner, Instance; public string Filter; public nint CustomFilter; public int MaxCustomFilter, FilterIndex;
        public nint File; public int MaxFile; public nint FileTitle; public int MaxFileTitle; public string? InitialFolder; public string Title;
        public int Flags; public short FileOffset, FileExtension; public string? DefaultExtension; public nint CustomData, Hook, Template, Reserved;
        public int Reserved2, FlagsEx;
    }

    [DllImport("comdlg32", CharSet = CharSet.Unicode)] static extern bool GetSaveFileNameW(ref OPENFILENAME o);
    [DllImport("comdlg32", CharSet = CharSet.Unicode)] static extern bool GetOpenFileNameW(ref OPENFILENAME o);
    [StructLayout(LayoutKind.Sequential)]
    struct CHOOSECOLOR { public int Size; public nint Owner, Instance; public int Result; public nint Custom; public int Flags; public nint CustomData, Hook, Template; }

    [DllImport("comdlg32")] static extern bool ChooseColorW(ref CHOOSECOLOR c);
    [DllImport("comdlg32")] static extern int CommDlgExtendedError();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
