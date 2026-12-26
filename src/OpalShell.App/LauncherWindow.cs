using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The panel with all apps. It exists only while it is open, and closes when another window is used.</summary>
sealed class LauncherWindow : IReadable
{
    const string ClassName = "OpalShell.Launcher";
    static readonly WndProc proc = Handle;
    static LauncherWindow? current; // there is never more than one
    static bool registered;

    readonly nint hwnd;
    readonly Theme theme;
    readonly Screen screen;
    readonly nint cameFrom = GetForegroundWindow();
    LauncherLayout layout = LauncherLayout.Create(0, default, 1);
    LauncherRenderer? renderer;
    IReadOnlyList<InstalledApp> apps = [];
    int selected = -1, scroll, wheel;
    POINT pointer; // where it was when the panel last changed under it
    object? access;
    bool closed;

    public event Action<InstalledApp>? Chosen;
    public event Action? Closed;

    public LauncherWindow(Theme theme, Screen screen)
    {
        (this.theme, this.screen) = (theme, screen);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        current = this;
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOREDIRECTIONBITMAP, ClassName, Title, WS_POPUP, screen.Work.X, screen.Work.Y, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
    }

    public double Scale => GetDpiForWindow(hwnd) / 96.0; // that of the screen it is on

    /// <summary>Shows these apps, also when it is open already.</summary>
    /// <param name="picture">An app's icon, or null while it isn't loaded.</param>
    /// <param name="message">Shown instead if there are no apps.</param>
    public void Show(IReadOnlyList<InstalledApp> list, Func<string, IconImage?> picture, string message, bool animate)
    {
        string? target = Focused;
        bool first = renderer == null;
        renderer?.Dispose();
        apps = list;
        layout = LauncherLayout.Create(apps.Count, screen.Work, Scale);
        renderer = new LauncherRenderer(hwnd, theme, layout, apps, picture);
        if (apps.Count == 0) renderer.ShowMessage(message);
        Box work = screen.Work;
        SetWindowPos(hwnd, -1, work.X + (work.Width - layout.Width) / 2, work.Y + (work.Height - layout.Height) / 2, layout.Width, layout.Height, SWP_NOACTIVATE);
        (selected, scroll) = (-1, 0);
        Select(Math.Max(target == null ? 0 : Index(target), 0), false);
        if (access != null) ScreenReader.ItemsChanged(access);
        if (!first) return;
        if (animate) renderer.FadeIn();
        ShowWindow(hwnd, 5); // SW_SHOW
        SetForegroundWindow(hwnd);
    }

    public void SetPicture(string target, IconImage image)
    {
        if (Index(target) is >= 0 and var i) renderer?.SetPicture(i, image);
    }

    /// <param name="back">Also go back to the window that was in use before.</param>
    public void Close(bool back)
    {
        if (closed) return;
        closed = true;
        back &= GetForegroundWindow() == hwnd;
        renderer?.Dispose();
        if (current == this) current = null;
        DestroyWindow(hwnd);
        if (back && cameFrom != 0) SetForegroundWindow(cameFrom);
        Closed?.Invoke();
    }

    // ---------- choosing ----------

    int Index(string target)
    {
        for (int i = 0; i < apps.Count; i++) if (apps[i].Target.Equals(target, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <param name="reveal">Scroll so that it is completely visible.</param>
    void Select(int index, bool animate, bool reveal = true)
    {
        if (index >= apps.Count) index = -1;
        if (index >= 0 && reveal) ScrollTo(layout.Reveal(index, scroll), animate);
        if (index == selected) return;
        selected = index;
        renderer?.Select(index);
        if (index >= 0 && access != null) ScreenReader.Focused(access, apps[index].Target);
    }

    void ScrollTo(int to, bool animate)
    {
        GetCursorPos(out pointer);
        to = Math.Clamp(to, 0, layout.MaxScroll);
        if (to == scroll) return;
        scroll = to;
        renderer?.ScrollTo(to, animate && DockWindow.Animations);
    }

    void Choose(int index)
    {
        if (index >= 0 && index < apps.Count) Chosen?.Invoke(apps[index]);
    }

    /// <returns>False if the key means nothing here.</returns>
    bool KeyPressed(int key)
    {
        LauncherMove? move = key switch
        {
            0x25 => LauncherMove.Left, 0x26 => LauncherMove.Up, 0x27 => LauncherMove.Right, 0x28 => LauncherMove.Down,
            0x21 => LauncherMove.PageUp, 0x22 => LauncherMove.PageDown, 0x24 => LauncherMove.First, 0x23 => LauncherMove.Last,
            9 => GetKeyState(0x10) < 0 ? LauncherMove.Left : LauncherMove.Right, // Tab, or back with Shift
            _ => null,
        };
        if (move is { } m) { Select(selected < 0 ? layout.Move(0, LauncherMove.First) : layout.Move(selected, m), true); return true; }
        if (key == 0x1B) { Close(true); return true; } // Esc
        if (key == 0x0D) { Choose(selected); return true; } // Enter
        return false;
    }

    /// <summary>Goes to the next app whose name starts with this letter.</summary>
    void LetterTyped(char letter)
    {
        if (letter <= ' ') return;
        for (int i = 1; i <= apps.Count; i++)
            if ((selected + i) % apps.Count is var at && apps[at].Name.StartsWith(letter.ToString(), StringComparison.CurrentCultureIgnoreCase)) { Select(at, true); return; }
    }

    void PointerMoved(int x, int y)
    {
        GetCursorPos(out POINT now);
        if ((now.X, now.Y) == (pointer.X, pointer.Y)) return; // the apps moved, not the pointer
        if (layout.At(x, y, scroll) is >= 0 and var at) Select(at, false, reveal: false);
    }

    // ---------- screen readers ----------

    nint IReadable.Handle => hwnd;
    public string Title => "OpalShell Apps";
    public IReadOnlyList<string> Targets => apps.Select(a => a.Target).ToList();
    public string? Focused => selected >= 0 ? apps[selected].Target : null;
    public string Describe(string target) => Index(target) is >= 0 and var i ? apps[i].Name : "";
    public Box Bounds(int index)
    {
        GetWindowRect(hwnd, out RECT at);
        Box cell = layout.Cell(index), view = layout.View;
        return cell with { X = at.Left + view.X + cell.X, Y = at.Top + view.Y + cell.Y - scroll };
    }
    public void UseKeys(string? target = null)
    {
        SetForegroundWindow(hwnd);
        if (target != null) Select(Index(target), true);
    }
    public void OpenSoon(string target) => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (!closed) Choose(Index(target)); }));

    // ---------- window ----------

    nint Receive(uint message, nint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        switch (message)
        {
            case WM_MOUSEMOVE: PointerMoved(x, y); return 0;
            case WM_LBUTTONUP: Choose(layout.At(x, y, scroll)); return 0;
            case WM_MOUSEWHEEL:
                wheel += (short)((w >> 16) & 0xFFFF) * layout.CellHeight; // a notch, 120, is one line
                ScrollTo(scroll - wheel / 120, Math.Abs(wheel) >= 120 * layout.CellHeight);
                wheel %= 120;
                return 0;
            case WM_KEYDOWN when KeyPressed((int)w): return 0;
            case WM_CHAR: LetterTyped((char)w); return 0;
            case WM_ACTIVATE when (w & 0xFFFF) == 0: Close(false); return 0; // another window is in use
            case WM_CLOSE: Close(true); return 0;
            case WM_DISPLAYCHANGE or WM_DPICHANGED: Close(true); return 0;
            case WM_GETOBJECT when (int)l == -25: return ScreenReader.Answer(this, ref access, w, l); // UiaRootObjectId
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    static nint Handle(nint h, uint message, nint w, nint l)
    {
        if (current is not { } self || self.hwnd != h) return DefWindowProcW(h, message, w, l); // being created or destroyed
        try { return self.Receive(message, w, l); }
        catch (Exception ex) { Log.Error(ex); return 0; } // must never cross into Windows' code
    }
}
