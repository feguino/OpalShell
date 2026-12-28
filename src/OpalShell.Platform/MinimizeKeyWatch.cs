using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <summary>
/// Says when the Windows key goes down and up, since a window may then be minimized with it. Windows tells of all keys or
/// none, so this hears the others too, and drops them. It doesn't hear those that Windows itself uses with that key, such as
/// the arrows. It exists only while the user wants it.
/// </summary>
public sealed class MinimizeKeyWatch : IDisposable
{
    public const uint Message = RawInput.Message;
    const int Left = 0x5B, Right = 0x5C; // the two Windows keys
    readonly Action<bool> changed;
    readonly byte[] data = new byte[64];
    bool down;

    /// <param name="window">Its thread gets Message, and hands it to Receive.</param>
    /// <param name="changed">True when the key goes down.</param>
    public MinimizeKeyWatch(nint window, Action<bool> changed)
    {
        this.changed = changed;
        RawInput.Start(RawInput.Keyboard, window);
    }

    public void Receive(nint input)
    {
        if (!RawInput.Read(input, data)) return;
        // RAWKEYBOARD: Flags is at 2, and its first bit means released; VKey is at 6
        int key = BitConverter.ToUInt16(data, RawInput.Header + 6);
        bool now = (data[RawInput.Header + 2] & 1) == 0;
        Array.Clear(data);
        if (key is not (Left or Right) || now == down) return; // a held key repeats
        changed(down = now);
    }

    /// <summary>Asks Windows itself: locking the PC, for example, swallows the release.</summary>
    public static bool IsDown => GetAsyncKeyState(Left) < 0 || GetAsyncKeyState(Right) < 0;

    public void Dispose() => RawInput.Stop(RawInput.Keyboard);

    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
}
