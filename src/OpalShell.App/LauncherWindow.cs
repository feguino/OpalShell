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
    IReadOnlyList<InstalledApp> apps = []; // those that are shown
    Func<string, IReadOnlyList<InstalledApp>> find = _ => [];
    string query = "", empty = "";
    char half; // the first part of a character that comes in two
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
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOREDIRECTIONBITMAP, ClassName, Caption, WS_POPUP, screen.Work.X, screen.Work.Y, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
    }

    public double Scale => GetDpiForWindow(hwnd) / 96.0; // that of the screen it is on

    /// <summary>Shows the apps, also when it is open already and they have changed.</summary>
    /// <param name="find">The apps that fit what is typed, or all of them for "".</param>
    /// <param name="picture">An app's icon, or null while it isn't loaded.</param>
    /// <param name="empty">Shown if there are no apps at all.</param>
    public void Show(Func<string, IReadOnlyList<InstalledApp>> find, Func<string, IconImage?> picture, string empty, bool animate)
    {
        (this.find, this.empty) = (find, empty);
        string? target = Focused;
        bool first = renderer == null;
        renderer?.Dispose();
        layout = LauncherLayout.Create(find("").Count, screen.Work, Scale); // keeps its size while searching
        renderer = new LauncherRenderer(hwnd, theme, layout, picture);
        if (query != "") renderer.ShowQuery(query);
        Box work = screen.Work;
        SetWindowPos(hwnd, -1, work.X + (work.Width - layout.Width) / 2, work.Y + (work.Height - layout.Height) / 2, layout.Width, layout.Height, SWP_NOACTIVATE);
        List(target);
        if (!first) return;
        if (animate) renderer.FadeIn();
        ShowWindow(hwnd, 5); // SW_SHOW
        SetForegroundWindow(hwnd);
    }

    /// <summary>Shows the apps that fit what is typed.</summary>
    /// <param name="target">Goes to this one if it is among them, or else to the first.</param>
    void List(string? target)
    {
        string? before = Focused;
        apps = find(query);
        layout = layout with { Count = apps.Count };
        renderer?.SetApps(layout, apps, query == "" ? empty : "No apps match");
        (selected, scroll) = (-1, 0);
        GetCursorPos(out pointer);
        if (access != null) ScreenReader.ItemsChanged(access);
        Select(Math.Max(target == null ? 0 : Index(target), 0), false, told: before);
        if (apps.Count == 0 && access != null) ScreenReader.Say(access, query == "" ? empty : "No apps match");
    }

    void Search(string text)
    {
        if (text == query) return;
        query = text;
        renderer?.ShowQuery(text);
        List(null);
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
    /// <param name="told">The app a screen reader is on already.</param>
    void Select(int index, bool animate, bool reveal = true, string? told = null)
    {
        if (index >= apps.Count) index = -1;
        if (index >= 0 && reveal) ScrollTo(layout.Reveal(index, scroll), animate);
        if (index == selected) return;
        selected = index;
        renderer?.Select(index);
        if (index >= 0 && access != null && apps[index].Target != told) ScreenReader.Focused(access, apps[index].Target);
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
        if (key == 0x1B) { if (query == "") Close(true); else Search(""); return true; } // Esc
        if (key == 0x0D) { Choose(selected); return true; } // Enter
        return false;
    }

    void Typed(char letter)
    {
        char first = half;
        half = '\0';
        if (letter == '\b' && query != "") Search(query[..^(query.Length > 1 && char.IsSurrogatePair(query, query.Length - 2) ? 2 : 1)]);
        else if (letter == '\x7F') Search(query.TrimEnd() is var text && text.LastIndexOf(' ') is >= 0 and var end ? text[..(end + 1)] : ""); // Ctrl+Backspace: a word
        else if (char.IsControl(letter) || letter == ' ' && query == "" || query.Length >= 100) return;
        else if (char.IsHighSurrogate(letter)) half = letter;
        else if (!char.IsLowSurrogate(letter)) Search(query + letter);
        else if (first != '\0') Search(query + first + letter);
    }

    void PointerMoved(int x, int y)
    {
        GetCursorPos(out POINT now);
        if ((now.X, now.Y) == (pointer.X, pointer.Y)) return; // the apps moved, not the pointer
        if (layout.At(x, y, scroll) is >= 0 and var at) Select(at, false, reveal: false);
    }

    // ---------- screen readers ----------

    nint IReadable.Handle => hwnd;
    const string Caption = "OpalShell Apps";
    public string Title => query == "" ? $"{Caption}, type to search" : $"{Caption}, {apps.Count} for {query}";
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
            case WM_CHAR: Typed((char)w); return 0;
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
