using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>
/// Says when the user may be about to minimize a window with the Windows key. Windows can only tell of all keys or none, so
/// this hears every key. It keeps only whether the Windows key is down, and exists only while the user wants it.
/// </summary>
public sealed class MinimizeKeyWatch : IDisposable
{
    public const uint Message = RawInput.Message;
    readonly MinimizeKeys keys = new();
    readonly Action<MinimizeKey> pressed;
    readonly byte[] data = new byte[64];

    /// <param name="window">Its thread gets Message, and hands it to Receive.</param>
    public MinimizeKeyWatch(nint window, Action<MinimizeKey> pressed)
    {
        this.pressed = pressed;
        RawInput.Start(RawInput.Keyboard, window);
    }

    public void Receive(nint input)
    {
        if (!RawInput.Read(input, data)) return;
        // RAWKEYBOARD: Flags is at 2, and its first bit means released; VKey is at 6
        MinimizeKey key = keys.Hear(BitConverter.ToUInt16(data, RawInput.Header + 6), (data[RawInput.Header + 2] & 1) == 0);
        Array.Clear(data);
        if (key != MinimizeKey.None) pressed(key);
    }

    /// <summary>Asks Windows itself: locking the PC, for example, swallows the release.</summary>
    public static bool IsWindowsKeyDown => GetAsyncKeyState(MinimizeKeys.LeftWindows) < 0 || GetAsyncKeyState(MinimizeKeys.RightWindows) < 0;

    public void Dispose() => RawInput.Stop(RawInput.Keyboard);

    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
}
