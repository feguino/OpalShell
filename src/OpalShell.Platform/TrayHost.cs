using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <param name="Name">What it says about itself, or its program's name.</param>
/// <param name="Shown">The user has chosen, in Windows' own settings, to see it at all times.</param>
public sealed record TrayPicture(TrayIcon Icon, string Name, IconImage? Image, bool Shown);

/// <summary>
/// Receives the icons that programs put beside the Windows clock. Windows sends them to the first window with the taskbar's
/// class name, so there is one here, which hands everything on to the real taskbar. That keeps the taskbar complete, and
/// nothing has to be put back when this ends. None of it is documented. It has a thread of its own, so that programs never
/// wait for the rest of OpalShell, and a failure here leaves only these icons out.
/// </summary>
public sealed class TrayHost : IDisposable
{
    const uint WM_COPYDATA = 0x4A, WM_COMMAND = 0x111, WM_USER = 0x400;
    static readonly uint refresh = RegisterWindowMessageW("OpalShell.Tray.Refresh"); // unlike any message meant for the taskbar
    const string Settings = @"Control Panel\NotifyIconSettings";

    readonly Action<IReadOnlyList<TrayPicture>> changed;
    readonly Action<Exception> failed;
    readonly WndProc proc;
    readonly TrayList list = new();
    readonly Dictionary<string, (TrayIcon Icon, IconImage? Image, bool Shown)> details = []; // what was last reported, by icon
    readonly Dictionary<string, string> programs = []; // by icon
    readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase); // by program
    readonly int size;
    readonly ManualResetEvent choicesChanged = new(false);
    RegisteredWaitHandle? waiting;
    RegistryKey? choices;
    nint hwnd, taskbar;
    volatile bool disposed;
    bool dirty, asked;
    static volatile nint current; // the window, while there is one

    /// <param name="size">Of the pictures, in pixels.</param>
    /// <param name="changed">Told all the icons, on this object's own thread.</param>
    public TrayHost(int size, Action<IReadOnlyList<TrayPicture>> changed, Action<Exception> failed)
    {
        (this.size, this.changed, this.failed, proc) = (size, changed, failed, Handle);
        new Thread(() => Guard(Run)) { IsBackground = true, Name = "tray" }.Start();
    }

    void Run()
    {
        nint instance = GetModuleHandleW(null);
        var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = Taskbar.ClassName };
        if (RegisterClassExW(cls) == 0) throw new Win32Exception();
        try
        {
            RECT at = default;
            if (Taskbar.Main is not 0 and var real) GetWindowRect(real, out at); // for programs that look where the taskbar is
            hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, Taskbar.ClassName, "", WS_POPUP, at.Left, at.Top, at.Right - at.Left, at.Bottom - at.Top, 0, 0, instance, 0); // never shown
            if (hwnd == 0) throw new Win32Exception();
            if (disposed) { DestroyWindow(hwnd); return; }
            current = hwnd;
            GoFirst();
            WatchChoices();
            while (GetMessageW(out MSG message, 0, 0, 0) > 0) DispatchMessageW(message);
        }
        finally
        {
            current = 0;
            waiting?.Unregister(null);
            choices?.Dispose();
            choicesChanged.Dispose();
            UnregisterClassW(Taskbar.ClassName, instance);
        }
    }

    /// <summary>Call it when windows have opened, closed or come forward: the real taskbar may have got in front, and programs may have ended.</summary>
    public void Check()
    {
        if (hwnd != 0) PostMessageW(hwnd, refresh, 0, 0);
    }

    /// <summary>
    /// While Start or quick settings is open, Windows keeps its taskbar in a layer that no other program can reach. What
    /// programs say in that time is missed here, until they say it again.
    /// </summary>
    void GoFirst()
    {
        if (FindWindowW(Taskbar.ClassName, null) != hwnd) SetWindowPos(hwnd, -1, 0, 0, 0, 0, SWP_NOACTIVATE | 3); // no move, no size
        if (asked || FindWindowW(Taskbar.ClassName, null) != hwnd) return;
        asked = true;
        SendNotifyMessageW(0xFFFF, RegisterWindowMessageW("TaskbarCreated"), 0, 0); // asks every program to add its icons again
    }

    /// <summary>
    /// Lets this program speak to the real taskbar itself, until the result is disposed. To reserve space on the screen, Windows
    /// shares a piece of memory with the first taskbar it finds. Handed on from here, Explorer can't read that.
    /// </summary>
    public static IDisposable StepAside()
    {
        nint window = current;
        if (window == 0 || FindWindowW(Taskbar.ClassName, null) != window) return new Aside(0);
        SetWindowPos(window, 1, 0, 0, 0, 0, SWP_NOACTIVATE | 3); // HWND_BOTTOM
        return new Aside(window);
    }

    sealed class Aside(nint window) : IDisposable
    {
        public void Dispose() { if (window != 0) SetWindowPos(window, -1, 0, 0, 0, 0, SWP_NOACTIVATE | 3); }
    }

    nint Handle(nint h, uint message, nint w, nint l)
    {
        switch (message)
        {
            case WM_COPYDATA:
                nint answer = 0;
                Guard(() => answer = Received(w, l));
                return answer;
            case WM_CLOSE: DestroyWindow(h); return 0;
            case WM_DESTROY: PostQuitMessage(0); return 0;
        }
        if (message == refresh)
        {
            Guard(() =>
            {
                GoFirst();
                if (w == 1) { ReadChoices(); dirty = true; }
                if (list.Sweep(i => IsWindow((nint)i)) || dirty) Report();
            });
            return 0;
        }
        // Windows and other programs also ask the taskbar for things, such as opening quick settings.
        if (message is WM_COMMAND or >= WM_USER) return HandOn(message, w, l);
        return DefWindowProcW(h, message, w, l);
    }

    unsafe nint Received(nint sender, nint data)
    {
        var copy = (CopyData*)data;
        // Read first: the sender may change it, and handing it on lets other messages in.
        TrayMessage? message = copy->Kind == 1 && copy->Length is > 0 and < 65536 ? TrayMessage.Read(new ReadOnlySpan<byte>((void*)copy->Data, copy->Length)) : null;
        nint answer = HandOn(WM_COPYDATA, sender, data);
        if (message == null) return answer;
        TrayIcon? icon = list.Apply(message);
        if (icon == null) { if (message.Action == TrayAction.Remove) ReportSoon(); return answer; }
        var before = details.GetValueOrDefault(icon.Key);
        if (!details.ContainsKey(icon.Key))
        {
            programs[icon.Key] = AppWindows.Program((nint)icon.Window) ?? "";
            before.Shown = IsChosen(icon);
        }
        IconImage? image = message.Icon == null ? before.Image : message.Icon == 0 ? null : IconPixels.Read((nint)message.Icon, size) ?? before.Image;
        bool same = before.Icon != null && before.Icon with { Icon = 0 } == icon with { Icon = 0 }
            && (image == before.Image || image != null && before.Image != null && image.Pixels.AsSpan().SequenceEqual(before.Image.Pixels));
        details[icon.Key] = (icon, image, before.Shown);
        if (!same) ReportSoon();
        return message.Action == TrayAction.Add ? 1 : answer; // the real taskbar says no to an icon it has already, and the program would keep trying
    }

    /// <summary>Gives a message to the real taskbar.</summary>
    /// <returns>Its answer.</returns>
    nint HandOn(uint message, nint w, nint l)
    {
        if (!IsWindow(taskbar)) taskbar = Taskbar.Main;
        if (taskbar == 0) return 0; // Explorer isn't running
        if (!InSendMessage()) { PostMessageW(taskbar, message, w, l); return 0; } // nobody waits for an answer
        SendMessageTimeoutW(taskbar, message, w, l, 2, 3000, out nint answer); // SMTO_ABORTIFHUNG
        return answer;
    }

    /// <summary>Once for all the messages that are waiting.</summary>
    void ReportSoon()
    {
        if (dirty) return;
        dirty = true;
        PostMessageW(hwnd, refresh, 0, 0);
    }

    void Report()
    {
        dirty = false;
        foreach (string gone in details.Keys.Except(list.Icons.Select(i => i.Key)).ToList()) { details.Remove(gone); programs.Remove(gone); }
        changed(list.Icons.Where(i => !i.Hidden).Select(i => new TrayPicture(i, NameOf(i), details.GetValueOrDefault(i.Key).Image, details.GetValueOrDefault(i.Key).Shown)).ToList());
    }

    string NameOf(TrayIcon icon)
    {
        if (icon.Tip != "") return icon.Tip;
        string program = programs.GetValueOrDefault(icon.Key, "");
        if (names.TryGetValue(program, out string? name)) return name;
        if (program == "") return Words.Of("app.nameless");
        name = File.Exists(program) ? FileVersionInfo.GetVersionInfo(program).FileDescription?.Trim() : null;
        return names[program] = !string.IsNullOrEmpty(name) ? name : Path.GetFileNameWithoutExtension(program);
    }

    // ---------- the user's choice in Windows' settings ----------

    List<(string Program, uint? Number, Guid Id)> chosen = [];

    void WatchChoices()
    {
        choices = Registry.CurrentUser.OpenSubKey(Settings);
        ReadChoices();
        if (choices == null) return;
        waiting = ThreadPool.RegisterWaitForSingleObject(choicesChanged, (_, _) =>
        {
            choicesChanged.Reset();
            PostMessageW(hwnd, refresh, 1, 0);
        }, null, Timeout.Infinite, executeOnlyOnce: false);
    }

    void ReadChoices()
    {
        if (choices == null) return;
        // Asked again each time, and before reading, so no change is missed. It lasts as long as this thread, which waits for messages anyway.
        RegNotifyChangeKeyValue(choices.Handle, true, 5, choicesChanged.SafeWaitHandle, true); // names and values
        chosen = [];
        foreach (string name in choices.GetSubKeyNames())
        {
            using RegistryKey? key = choices.OpenSubKey(name);
            if (key?.GetValue("IsPromoted") is not 1 || key.GetValue("ExecutablePath") is not string program) continue;
            chosen.Add((KnownFolder.Expand(program), key.GetValue("UID") is int number ? (uint)number : null, Guid.TryParse(key.GetValue("IconGuid") as string, out Guid id) ? id : default));
        }
        foreach (TrayIcon icon in list.Icons) if (details.TryGetValue(icon.Key, out var d)) details[icon.Key] = d with { Shown = IsChosen(icon) };
    }

    bool IsChosen(TrayIcon icon) => chosen.Any(c => c.Id != default ? c.Id == icon.Id : c.Number == icon.Number && c.Program.Equals(programs.GetValueOrDefault(icon.Key), StringComparison.OrdinalIgnoreCase));

    void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { failed(ex); }
    }

    public void Dispose()
    {
        disposed = true;
        if (hwnd != 0) PostMessageW(hwnd, WM_CLOSE, 0, 0);
    }

    // ---------- clicks ----------

    /// <summary>Tells the icon's program of a click, as the taskbar would.</summary>
    /// <param name="at">On the screen.</param>
    public static void Click(TrayIcon icon, bool right, bool twice, POINT at)
    {
        const uint leftDown = 0x201, leftUp = 0x202, doubled = 0x203, rightDown = 0x204, rightUp = 0x205, select = 0x400, menu = 0x7B;
        GetWindowThreadProcessId((nint)icon.Window, out uint program);
        AllowSetForegroundWindow(program); // or its menu would open behind other windows
        if (right) { Tell(rightDown); Tell(rightUp); if (icon.Version >= 3) Tell(menu); }
        else { Tell(twice ? doubled : leftDown); Tell(leftUp); if (icon.Version >= 3 && !twice) Tell(select); }

        void Tell(uint what)
        {
            if (icon.Callback == 0) return;
            var (w, l) = icon.Message(what, at.X, at.Y);
            SendNotifyMessageW((nint)icon.Window, icon.Callback, (nint)w, (nint)l);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct CopyData { public nint Kind; public int Length; public nint Data; }

    [DllImport("user32")] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32")] static extern bool InSendMessage();
    [DllImport("user32")] static extern bool SendNotifyMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool UnregisterClassW(string name, nint instance);
    [DllImport("advapi32")] static extern int RegNotifyChangeKeyValue(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, bool subtree, uint filter, Microsoft.Win32.SafeHandles.SafeWaitHandle handle, bool asynchronous);
}

/// <summary>Paths that begin with a folder's ID, as Windows writes them in places.</summary>
static class KnownFolder
{
    public static string Expand(string path)
    {
        if (!path.StartsWith('{') || path.IndexOf('}') is not (> 0 and var end) || !Guid.TryParse(path[..(end + 1)], out Guid id)) return path;
        if (SHGetKnownFolderPath(id, 0, 0, out nint text) != 0) { Marshal.FreeCoTaskMem(text); return path; }
        string folder = Marshal.PtrToStringUni(text)!;
        Marshal.FreeCoTaskMem(text);
        return folder + path[(end + 1)..];
    }

    [DllImport("shell32")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
