using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The dock's window: input, placement and keeping the items up to date. Everything here runs on the UI thread.</summary>
sealed class DockWindow : IDisposable
{
    public const string ClassName = "OpalShell.Dock";
    const uint WM_APPBAR = WM_APP + 1;
    const nint RefreshTimer = 1, RestTimer = 2;

    readonly WndProc proc; // kept alive while Windows holds the pointer
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker shell = new(Log.Error);
    readonly Theme theme;
    readonly DockModel model;
    readonly DockRenderer renderer;
    readonly WindowWatcher watcher;
    readonly nint hwnd;
    readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    DockGeometry geometry;
    RECT placed;
    int iconPixels, pressed = -1;
    bool hovering, refreshing, refreshAgain, disposed;

    public DockWindow(Theme theme, IEnumerable<string> pins)
    {
        this.theme = theme;
        model = new DockModel(pins);
        geometry = DockGeometry.Create(theme, 0, 0, 1);
        proc = Handle;
        nint instance = GetModuleHandleW(null);
        var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
        if (RegisterClassExW(cls) == 0) throw new Win32Exception();
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell Dock", WS_POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        renderer = new DockRenderer(hwnd, theme);
        RegisterAppBar();
        model.Update([], 0);
        Arrange();
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        watcher = new WindowWatcher();
        watcher.Changed += () => SetTimer(hwnd, RefreshTimer, 100, 0); // restarts while events keep coming
        Refresh();
    }

    // ---------- items ----------

    void Refresh()
    {
        if (refreshing) { refreshAgain = true; return; }
        refreshing = true;
        shell.Run(() =>
        {
            List<AppWindow>? windows = null;
            try { windows = AppWindows.List(); }
            finally { queue.TryEnqueue(() => Guard(() => Refreshed(windows))); }
        });
    }

    void Refreshed(List<AppWindow>? windows)
    {
        refreshing = false;
        if (disposed) return;
        if (windows != null)
        {
            if (model.Update(windows, GetForegroundWindow())) Arrange(); else renderer.UpdateState(model.Items);
        }
        if (refreshAgain) { refreshAgain = false; Refresh(); }
    }

    /// <summary>Sizes, places and rebuilds the dock for the current items, monitor and scale.</summary>
    void Arrange()
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(MonitorFromPoint(default, 1), ref info); // the primary monitor
        SetWindowPos(hwnd, 0, info.Work.Left, info.Work.Top, 1, 1, SWP_NOACTIVATE | 0x4 | 0x1); // moves there first, so the scale is that monitor's
        double scale = GetDpiForWindow(hwnd) / 96.0;
        int count = model.Items.Count;
        geometry = DockGeometry.Create(theme, model.PinnedCount, count - model.PinnedCount, scale);
        double room = info.Work.Right - info.Work.Left;
        if (geometry.Width > room) // too many apps: shrink everything to fit
            geometry = DockGeometry.Create(theme, model.PinnedCount, count - model.PinnedCount, scale * room / geometry.Width * 0.99);

        int x = (info.Work.Left + info.Work.Right - geometry.Width) / 2;
        int y = info.Work.Bottom - (int)(theme.BottomMargin * scale) - (int)(geometry.BarTop + geometry.BarHeight);
        placed = new RECT { Left = x, Top = y, Right = x + geometry.Width, Bottom = y + geometry.Height };
        SetWindowPos(hwnd, -1, x, y, geometry.Width, geometry.Height, SWP_NOACTIVATE);
        SetClickArea(hovering);

        int pixels = (int)Math.Ceiling(geometry.IconSize * theme.Magnification);
        if (pixels != iconPixels) { iconPixels = pixels; renderer.ForgetIcons(); }
        List<string> missing = model.Items.Select(i => i.Target).Where(t => !renderer.HasIcon(t)).ToList();
        renderer.Build(geometry, model.Items);
        foreach (string target in missing) LoadIcon(target, pixels);
    }

    void LoadIcon(string target, int pixels) => shell.Run(() =>
    {
        IconImage image;
        try { image = ShellIcon.Load(target, pixels); }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.Write($"icon for {target}: {ex.Message}");
            image = ShellIcon.Load(Path.Combine(Environment.SystemDirectory, "cmd.exe"), pixels); // a plain stand-in
        }
        queue.TryEnqueue(() => Guard(() => { if (!disposed && pixels == iconPixels) renderer.SetIcon(target, image); }));
    });

    // ---------- pointer ----------

    void PointerMoved(int x, int y)
    {
        if (!InDock(x, y)) { PointerLeft(); return; }
        renderer.MovePointer(x);
        if (hovering) return;
        hovering = true;
        KillTimer(hwnd, RestTimer);
        SetClickArea(true);
        renderer.SetMagnified(true, Animations);
        var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
        TrackMouseEvent(ref track);
    }

    void PointerLeft()
    {
        pressed = -1;
        if (!hovering) return;
        hovering = false;
        renderer.SetMagnified(false, Animations);
        SetTimer(hwnd, RestTimer, (uint)theme.AnimationMs + 30, 0); // keep the large icons visible until they have shrunk
    }

    bool InDock(int x, int y)
    {
        if (!hovering) return y >= geometry.BarTop && x >= geometry.BarLeft && x < geometry.BarRight;
        Magnifier m = geometry.Magnifier;
        return y >= geometry.IconBottom - geometry.IconSize * (1 + m.Amount)
            && x >= geometry.BarLeft + m.Shift(geometry.BarLeft - x) && x < geometry.BarRight + m.Shift(geometry.BarRight - x);
    }

    /// <summary>At rest only the bar takes clicks; the empty space above it, where icons grow, belongs to the apps behind.</summary>
    void SetClickArea(bool whole)
    {
        DockGeometry g = geometry;
        nint region = whole ? CreateRectRgn(0, 0, g.Width, g.Height)
            : CreateRectRgn((int)g.BarLeft - 1, (int)g.BarTop - 1, (int)MathF.Ceiling(g.BarRight) + 1, g.Height);
        SetWindowRgn(hwnd, region, false); // Windows owns the region from here
    }

    static bool Animations => SystemParametersInfoW(0x1042, 0, out int on, 0) && on != 0; // SPI_GETCLIENTAREAANIMATION

    void Click(int index)
    {
        DockItem item = model.Items[index];
        ClickAction action = DockModel.Click(item, GetForegroundWindow());
        switch (action.Kind)
        {
            case ClickKind.Launch:
                shell.Run(() =>
                {
                    try { Process.Start(new ProcessStartInfo(item.Target) { UseShellExecute = true })?.Dispose(); }
                    catch (Win32Exception ex) { Log.Write($"could not start {item.Target}: {ex.Message}"); }
                });
                break;
            case ClickKind.Minimize: ShowWindowAsync(action.Window, SW_MINIMIZE); break;
            case ClickKind.Activate:
                if (IsIconic(action.Window)) ShowWindowAsync(action.Window, SW_RESTORE);
                SetForegroundWindow(action.Window);
                break;
        }
    }

    void ShowMenu()
    {
        nint menu = CreatePopupMenu();
        AppendMenuW(menu, 0, 1, "Quit OpalShell");
        GetCursorPos(out POINT p);
        SetForegroundWindow(hwnd); // or the menu would stay open when clicking elsewhere
        int chosen = TrackPopupMenu(menu, 0x100 | 0x20, p.X, p.Y, 0, hwnd, 0); // return the choice, open upwards
        DestroyMenu(menu);
        if (chosen == 1) DestroyWindow(hwnd);
    }

    // ---------- window ----------

    /// <summary>Registering as an app bar makes Windows report full-screen apps. No screen space is reserved.</summary>
    void RegisterAppBar()
    {
        var d = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Hwnd = hwnd, Callback = WM_APPBAR };
        SHAppBarMessage(0, ref d);
    }

    nint Handle(nint h, uint message, nint w, nint l)
    {
        nint result = 0;
        bool handled = true;
        // An exception must never cross into Windows' code.
        Guard(() =>
        {
            int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
            switch (message)
            {
                case WM_MOUSEMOVE: PointerMoved(x, y); break;
                case WM_MOUSELEAVE: PointerLeft(); break;
                case WM_LBUTTONDOWN: pressed = ItemAt(x, y); break;
                case WM_LBUTTONUP:
                    int released = ItemAt(x, y);
                    if (released >= 0 && released == pressed) Click(released);
                    pressed = -1;
                    break;
                case WM_RBUTTONUP: ShowMenu(); break;
                case WM_TIMER when w == RefreshTimer: KillTimer(hwnd, RefreshTimer); Refresh(); break;
                case WM_TIMER when w == RestTimer: KillTimer(hwnd, RestTimer); SetClickArea(hovering); break;
                case WM_APPBAR when w == 2: ShowWindow(hwnd, l != 0 ? SW_HIDE : SW_SHOWNOACTIVATE); break; // full-screen app opened or closed
                case WM_SETTINGCHANGE when w == 0x2F: // SPI_SETWORKAREA
                case WM_DISPLAYCHANGE:
                case WM_DPICHANGED: Later(Arrange); break;
                case WM_DESTROY: Dispose(); PostQuitMessage(0); break;
                default:
                    if (message == taskbarCreated) RegisterAppBar(); // Explorer restarted
                    handled = false;
                    break;
            }
        });
        return handled ? result : DefWindowProcW(h, message, w, l);
    }

    int ItemAt(int x, int y) => InDock(x, y) ? geometry.Layout.HitTest(x - geometry.BarLeft) : -1;

    bool later;
    void Later(Action action)
    {
        if (later) return;
        later = true;
        queue.TryEnqueue(() => { later = false; if (!disposed) Guard(action); });
    }

    static void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Error(ex); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        watcher?.Dispose();
        var d = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Hwnd = hwnd };
        SHAppBarMessage(1, ref d);
        shell.Dispose();
        renderer.Dispose();
    }
}
