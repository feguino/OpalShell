using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <summary>Lets a window hear of a mouse or a keyboard while other windows are in use. It gets Message, and never holds anything up.</summary>
static class RawInput
{
    public const uint Message = 0xFF; // WM_INPUT
    public const ushort Mouse = 2, Keyboard = 6;
    public static readonly int Header = 8 + 2 * nint.Size;

    public static void Start(ushort what, nint window) => Register(what, 0x100, window); // RIDEV_INPUTSINK: also while another window is in use
    public static void Stop(ushort what) => Register(what, 1, 0); // RIDEV_REMOVE

    /// <summary>Reads what comes with Message. What the user did begins at Header.</summary>
    public static bool Read(nint input, byte[] data)
    {
        int size = data.Length;
        return GetRawInputData(input, 0x10000003, data, ref size, Header) > Header; // RID_INPUT
    }

    static void Register(ushort what, uint flags, nint window) => RegisterRawInputDevices([new Device { Page = 1, Usage = what, Flags = flags, Target = window }], 1, Marshal.SizeOf<Device>());

    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort Page, Usage; public uint Flags; public nint Target; }
    [DllImport("user32")] static extern bool RegisterRawInputDevices(Device[] devices, int count, int size);
    [DllImport("user32")] static extern int GetRawInputData(nint input, uint command, byte[] data, ref int size, int header);
}
