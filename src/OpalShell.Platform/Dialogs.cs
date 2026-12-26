using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <summary>Windows' own file and message dialogs. They return when closed; the owner keeps drawing meanwhile.</summary>
public static class Dialogs
{
    const string Profiles = "OpalShell profile (*.json)\0*.json\0\0";
    const string Pictures = "Pictures\0*.png;*.ico;*.jpg;*.jpeg;*.webp;*.bmp;*.gif\0\0";

    /// <returns>The chosen file, or null if cancelled.</returns>
    public static string? Save(nint owner, string title, string name) => Ask(owner, title, name, true, Profiles);
    public static string? Open(nint owner, string title) => Ask(owner, title, "", false, Profiles);
    public static string? OpenPicture(nint owner, string title) => Ask(owner, title, "", false, Pictures);

    public static void Error(nint owner, string text) => MessageBoxW(owner, text, "OpalShell", 0x10);
    public static bool Confirm(nint owner, string text) => MessageBoxW(owner, text, "OpalShell", 0x20 | 1) == 1; // OK or Cancel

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
            return error == 0 ? null : throw new IOException($"Windows could not open the file dialog (error 0x{error:X}).");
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
    [DllImport("comdlg32")] static extern int CommDlgExtendedError();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
