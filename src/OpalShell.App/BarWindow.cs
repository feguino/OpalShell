using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The menu bar on one screen: its place, drawing and input. What is on it comes from the MenuBar.</summary>
sealed class BarWindow : IReadable
{
    const string ClassName = "OpalShell.MenuBar";
    const uint WM_APPBAR = WM_APP + 1, WM_TIMECHANGE = 0x1E, WM_RBUTTONDOWN = 0x204, WM_LBUTTONDBLCLK = 0x203, WM_MOUSEACTIVATE = 0x21;
    const nint CoverTimer = 1, HideTimer = 2, RevealTimer = 3, RestTimer = 4;
    static readonly WndProc proc = Route; // one for all bars
    static readonly Dictionary<nint, BarWindow> open = [];
    static readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    static bool registered;

    readonly MenuBar owner;
    readonly nint hwnd;
    readonly HintWindow hint;
    readonly FullScreenWatch fullScreen;
    BarRenderer? renderer;
    BarLayout layout = new(0, 0, []);
    BarButton? app;
    IReadOnlyList<BarButton> middle = []; // the status island
    IReadOnlyList<BarButton> right = [];
    Box place; // on the screen
    Box kept; // the part of the screen that is reserved
    bool reserved; // other windows keep clear of it
    HideWhen hides;
    bool tucked, approaching, overlapped, inside; // hidden at the edge; the pointer is at the edge; a window is over its place; the pointer is on the bar
    (Theme? Theme, string Font, Box Place, double Scale, bool Mirrored) drawnFor;
    string? hovered, pressed, middlePressed, lit; // under the pointer; the left button went down on it; the middle one did; open
    int pressedAt;
    (BarItem Item, double Grip, IReadOnlyList<BarItem> Order)? drag; // the item, how far from its middle it is held, and all that can move, as they were at first
    double held; // where the middle of the dragged item is now, from where reading starts
    int wheel;
    nint cameFrom;
    POINT keysAt; // where the pointer was
    object? access;
    bool closed, inMenu;
    bool dismissed; // quick settings, by the click that is under way

    public static bool IsBar(nint window) => open.ContainsKey(window);

    public Screen Screen { get; private set; }
    public nint Handle => hwnd;
    public double Scale => GetDpiForWindow(hwnd) / 96.0;

    public BarWindow(MenuBar owner, Screen screen)
    {
        (this.owner, Screen) = (owner, screen);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Style = 8, Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) }; // CS_DBLCLKS
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP, ClassName, Title, WS_POPUP, screen.Area.X, screen.Area.Y, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        open[hwnd] = this;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        hint = new HintWindow(hwnd);
        fullScreen = new(hwnd, CoverTimer, () => Screen.Area);
        fullScreen.Changed += on =>
        {
            if (on) { owner.ClosePanel(); inside = false; }
            ShowWindow(hwnd, on ? SW_HIDE : SW_SHOWNOACTIVATE);
        };
        AppBar.Register(hwnd, WM_APPBAR);
    }

    /// <summary>The scale of its icons and texts.</summary>
    public double ItemScale => owner.Look.BarSizes(Scale).Items;

    /// <summary>Takes its place on a screen, and draws itself again if the place or theme is new.</summary>
    /// <param name="trial">A slider is still moving. The space for windows stays, or they would all change their size at every step.</param>
    public void Place(Screen screen, Theme theme, string font, bool trial = false)
    {
        if (closed) return;
        if (screen.Id != Screen.Id) SetWindowPos(hwnd, 0, screen.Area.X, screen.Area.Y, 1, 1, SWP_NOACTIVATE | 0x4); // there first, so the scale is that screen's
        Screen = screen;
        double scale = Scale;
        int height = theme.BarSizes(scale).Height;
        bool reserve = owner.Hides == HideWhen.Never, changed = hides != owner.Hides;
        hides = owner.Hides;
        if (reserved && !reserve) AppBar.ReserveNothing(hwnd, screen.Area);
        if (trial && reserved && reserve) place = kept with { Height = height };
        else place = kept = reserve ? AppBar.ReserveTop(hwnd, screen.Area, height, reserved ? kept : default) : AppBar.FindTop(hwnd, screen.Area, height);
        reserved = reserve;
        SetWindowPos(hwnd, -1, place.X, place.Y, place.Width, place.Height, SWP_NOACTIVATE);
        var wanted = (theme, font, place, scale, Words.RightToLeft);
        if (drawnFor == wanted) { if (changed) Reappear(); return; }
        bool first = renderer == null, colourOnly = drawnFor.Theme is { } old && (old with { Tint = theme.Tint, BarTint = theme.BarTint, Blur = theme.Blur, Vertical = theme.Vertical, Surface = theme.Surface }, font, place, scale, Words.RightToLeft) == wanted;
        drawnFor = wanted;
        if (colourOnly) { renderer!.SetBackground(theme); Reappear(); return; } // follows a slider without flickering
        renderer?.Dispose();
        renderer = new BarRenderer(hwnd, theme, place.Width, place.Height, theme.BarSizes(scale));
        if (tucked) { renderer.Slide(true, false); renderer.Rest(); }
        Draw();
        if (first) ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        Reappear();
    }

    public void Show(BarButton? app, IReadOnlyList<BarButton> middle, IReadOnlyList<BarButton> right)
    {
        if (closed || app == this.app && middle.SequenceEqual(this.middle) && right.SequenceEqual(this.right)) return;
        bool others = !right.Select(b => b.Key).SequenceEqual(this.right.Select(b => b.Key)) || app == null != (this.app == null) || !middle.Select(b => b.Key).SequenceEqual(this.middle.Select(b => b.Key));
        (this.app, this.middle, this.right) = (app, middle, right);
        Draw();
        if (others && access != null) ScreenReader.ItemsChanged(access);
    }

    void Draw()
    {
        if (renderer == null) return;
        layout = renderer.Show(app, middle, right, drag == null);
        if (Focused != null && layout.Find(Focused) == null) Focused = layout.Cells.Count > 0 ? layout.Cells[0].Key : null;
        if (hovered != null && layout.Find(hovered) == null) hovered = null;
        Hold();
        Mark();
        ShowHint();
    }

    BarButton? Button(string? key) => app?.Key == key ? app : middle.Concat(right).FirstOrDefault(b => b.Key == key);

    /// <summary>Shows a button as open, or none.</summary>
    public void Light(string? key)
    {
        lit = key;
        Mark();
        ShowHint();
        if (key != null) Reveal(); else HideSoon();
    }

    // ---------- hiding ----------

    bool MayHide => hides == HideWhen.Always || hides == HideWhen.Overlapped && overlapped;

    /// <summary>Takes in where the windows are now.</summary>
    public void SeeWindows(List<Box> windows)
    {
        bool now = windows.Any(place.Overlaps);
        if (closed || now == overlapped) return;
        overlapped = now;
        if (hides != HideWhen.Overlapped) return;
        if (now) HideSoon(); else Reveal();
    }

    /// <summary>Shows the bar for a moment at least, because it has changed or has something to say.</summary>
    public void Reappear()
    {
        if (closed) return;
        Reveal();
        HideSoon();
    }

    void HideSoon()
    {
        if (MayHide && !tucked && !closed) SetTimer(hwnd, HideTimer, (uint)owner.Delays.Hide, 0);
    }

    /// <summary>Hides the bar if it is not in use. While something is open or being dragged, the timer asks again.</summary>
    void TryHide()
    {
        GetCursorPos(out POINT at);
        if (!MayHide || tucked || inside && place.Contains(at.X, at.Y)) { KillTimer(hwnd, HideTimer); return; } // the pointer starts it again when it leaves
        if (inMenu || drag != null || pressed != null || lit != null || Focused != null || owner.Rings) { SetTimer(hwnd, HideTimer, (uint)Math.Max(owner.Delays.Hide, 250), 0); return; } // a short delay would ask all the time
        KillTimer(hwnd, HideTimer);
        tucked = true;
        inside = false;
        Activatable(false);
        Hover(null);
        renderer?.Slide(true, DockWindow.Animations);
        SetTimer(hwnd, RestTimer, DockRenderer.SlideMs + 30, 0);
    }

    /// <summary>The bar has finished sliding away. Only a strip at the edge still feels the pointer.</summary>
    void Rested()
    {
        KillTimer(hwnd, RestTimer);
        if (!tucked) return;
        renderer?.Rest();
        SetWindowRgn(hwnd, CreateRectRgn(0, 0, place.Width, Math.Max(2, (int)(2 * Scale))), false); // Windows owns the region from here
    }

    /// <summary>The pointer is at the edge. It has to stay a moment, so passing by does nothing.</summary>
    void Approach()
    {
        if (approaching) return;
        approaching = true;
        TrackLeaving();
        SetTimer(hwnd, RevealTimer, (uint)owner.Delays.Show, 0);
    }

    void StopApproaching()
    {
        KillTimer(hwnd, RevealTimer);
        approaching = false;
    }

    void Reveal()
    {
        StopApproaching();
        if (!tucked) return;
        tucked = false;
        KillTimer(hwnd, RestTimer);
        SetWindowRgn(hwnd, 0, false);
        renderer?.Slide(false, DockWindow.Animations);
        HideSoon();
    }

    /// <summary>Shows the bar to the pointer that waited for it.</summary>
    void RevealToPointer()
    {
        Reveal();
        GetCursorPos(out POINT at);
        if (place.Contains(at.X, at.Y)) PointerMoved(at.X - place.X, at.Y - place.Y);
    }

    void Mark() => renderer?.Mark(drag != null ? [HeldAt] : new[] { hovered, lit }.OfType<string>().Distinct().Select(layout.Find).OfType<Box>(), drag != null || lit == null ? null : layout.Find(lit), Focused == null ? null : layout.Find(Focused));

    void ShowHint() => hint.Set(drag == null && lit == null && hovered != null && hovered != app?.Key ? Button(hovered)?.Hint ?? "" : "", hovered == null ? default : layout.Find(hovered) ?? default);

    void Hover(string? key)
    {
        if (key == hovered) return;
        hovered = key;
        Mark();
        ShowHint();
    }

    /// <summary>Whether the pointer or the keyboard is on a button.</summary>
    public bool IsOn(string key) => hovered == key || Focused == key;

    /// <summary>Where a button is on the screen.</summary>
    public Box OnScreen(string key) => (layout.Find(key) ?? default) is var b ? b with { X = place.X + b.X, Y = place.Y + b.Y } : default;

    /// <summary>The middle of the bar on the screen, for what has no button now.</summary>
    public Box Middle => place with { X = place.X + place.Width / 2, Width = 0 };

    /// <summary>For a screen reader.</summary>
    public void Say(string text) { if (access != null) ScreenReader.Say(access, text); }

    /// <summary>Shows a Windows menu below the bar.</summary>
    /// <param name="key">The button it belongs to, or null for the pointer.</param>
    /// <returns>The choice, or 0.</returns>
    public int Menu(nint menu, string? key)
    {
        if (Menus.IsOpen) { DestroyMenu(menu); return 0; }
        GetCursorPos(out POINT at);
        if (key != null && OnScreen(key) is var b) at = new POINT { X = Words.RightToLeft ? b.Right : b.X, Y = b.Bottom };
        nint before = Before;
        SetForegroundWindow(hwnd); // or the menu would stay open when clicking elsewhere
        Light(key);
        inMenu = true;
        int chosen = Menus.Show(menu, 0, at.X, at.Y, hwnd);
        inMenu = false;
        Activatable(false); // the choice may close or minimize the window in use
        DestroyMenu(menu);
        if (closed) return 0;
        Light(null);
        Focused = null;
        Mark();
        if (GetForegroundWindow() == hwnd && before != 0) SetForegroundWindow(before);
        return chosen;
    }

    /// <summary>
    /// Whether Windows may give this window the keyboard: only while the pointer is on it, for a click (see WM_MOUSEACTIVATE).
    /// Otherwise it would, whenever the window in use is closed.
    /// </summary>
    void Activatable(bool on)
    {
        int now = GetWindowLongW(hwnd, GWL_EXSTYLE), wanted = on ? now & ~(int)WS_EX_NOACTIVATE : now | (int)WS_EX_NOACTIVATE;
        if (now != wanted) SetWindowLongW(hwnd, GWL_EXSTYLE, wanted);
    }

    /// <summary>Passes the keyboard on if it is here for no reason.</summary>
    public void Rest()
    {
        if (closed || inMenu || Focused != null) return;
        cameFrom = owner.Active;
        GiveBack();
    }

    /// <summary>Leaves the keyboard to the window that had it.</summary>
    void GiveBack()
    {
        if (GetForegroundWindow() == hwnd && cameFrom != 0) SetForegroundWindow(cameFrom);
    }

    /// <summary>The window to go back to after the bar has been used.</summary>
    public nint Before => GetForegroundWindow() is var front && front != hwnd ? front : cameFrom;

    // ---------- moving items ----------

    IReadOnlyList<(BarItem Item, DockSlot Slot)> Movable => layout.Movable(MenuBar.ItemOf, Words.RightToLeft);

    /// <summary>A place on the bar from where reading starts, or back.</summary>
    double Along(double x) => Words.RightToLeft ? layout.Width - x : x;

    void BeginDrag(BarItem item)
    {
        var all = Movable;
        owner.ClosePanel();
        Hover(null);
        drag = (item, Along(pressedAt) - all.First(m => m.Item == item).Slot.Center, all.Select(m => m.Item).ToList());
        if (renderer != null) renderer.Slides = true;
        Draw(); // without the room between groups, which would change while the item moves
    }

    void DragTo(int x)
    {
        if (drag is not { } d) return;
        var all = Movable;
        int from = all.ToList().FindIndex(m => m.Item == d.Item);
        if (from < 0) { EndDrag(false); return; } // it has just gone
        double half = all[from].Slot.Width / 2, first = all[0].Slot.Center - all[0].Slot.Width / 2, last = all[^1].Slot.Center + all[^1].Slot.Width / 2;
        held = Math.Clamp(Along(x) - d.Grip, first + half, last - half);
        int to = DockSlot.Place(all.Select(m => m.Slot).ToList(), from, held);
        if (to != from && to < d.Order.Count) owner.TryPlace(d.Item, d.Order[to]); // draws the bar, which comes back to Hold
        Hold();
        Mark();
    }

    /// <summary>Keeps the dragged item at the pointer.</summary>
    void Hold()
    {
        if (drag is not { } d || Movable.FirstOrDefault(m => m.Item == d.Item).Slot is not { Width: > 0 } slot) return;
        double by = Along(held) - Along(slot.Center);
        foreach (BarCell cell in layout.Cells) if (MenuBar.ItemOf(cell.Key) == d.Item) renderer?.Hold(cell.Key, (float)Math.Round(cell.Box.X + by));
    }

    Box HeldAt => drag is { } d && Movable.FirstOrDefault(m => m.Item == d.Item).Slot is { Width: > 0 } slot ? new((int)Math.Round(Along(held) - slot.Width / 2), 0, (int)slot.Width, layout.Height) : default;

    void EndDrag(bool keep)
    {
        if (drag == null) return;
        drag = null;
        pressed = null;
        ReleaseCapture();
        owner.EndPlacing(keep);
        Draw(); // slides from the pointer to its place
        if (renderer != null) renderer.Slides = false;
        TrackLeaving();
    }

    /// <summary>Moves the item the keyboard is on one place.</summary>
    void Step(int by)
    {
        var all = Movable.Select(m => m.Item).ToList();
        int from = Focused != null && MenuBar.ItemOf(Focused) is { } item ? all.IndexOf(item) : -1, to = from + by;
        if (from < 0 || to < 0 || to >= all.Count || drag != null) return;
        owner.TryPlace(all[from], all[to]);
        owner.EndPlacing(true);
    }

    // ---------- keyboard and screen readers ----------

    public string Title => Words.Of("bar.title");
    public string? Focused { get; private set; }
    public IReadOnlyList<string> Targets => layout.Cells.Select(c => c.Key).ToList();
    public string Describe(string target) => Button(target)?.Hint ?? "";
    public Box Bounds(int index) => OnScreen(layout.Cells[index].Key);

    /// <summary>Moves the keyboard to the bar.</summary>
    public void UseKeys(string? target = null)
    {
        if (closed || !IsWindowVisible(hwnd) || layout.Cells.Count == 0) return;
        Reveal();
        cameFrom = Before;
        SetForegroundWindow(hwnd);
        Focus(target ?? layout.Cells[0].Key);
    }

    public void LeaveKeys(bool back)
    {
        if (Focused == null) return;
        Focused = null;
        Mark();
        HideSoon();
        if (back && cameFrom != 0) SetForegroundWindow(cameFrom);
    }

    void Focus(string key)
    {
        if (layout.Find(key) == null) return;
        GetCursorPos(out keysAt);
        bool moved = key != Focused;
        Focused = key;
        Mark();
        if (moved && access != null) ScreenReader.Focused(access, key);
    }

    public void OpenSoon(string target) => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (closed) return; Reappear(); owner.Click(this, target, right: false, twice: false, keys: true); }));

    /// <returns>False if the key means nothing here.</returns>
    bool KeyPressed(int key)
    {
        if (Focused == null) return false;
        int count = layout.Cells.Count, at = layout.Cells.ToList().FindIndex(c => c.Key == Focused);
        bool move = GetKeyState(0x11) < 0 && key is 0x25 or 0x27; // Ctrl
        if (key == 9) key = GetKeyState(0x10) < 0 ? 0x25 : 0x27; // Tab, or back with Shift
        else if (Words.RightToLeft && key is 0x25 or 0x27) key = 0x4C - key; // the first button is at the right
        switch (key)
        {
            case 0x25 or 0x27 when move: Step(key == 0x25 ? -1 : 1); return true;
            case 0x25: Focus(layout.Cells[(at - 1 + count) % count].Key); return true; // Left
            case 0x27: Focus(layout.Cells[(at + 1) % count].Key); return true; // Right
            case 0x24: Focus(layout.Cells[0].Key); return true; // Home
            case 0x23: Focus(layout.Cells[^1].Key); return true; // End
            case 0x0D or 0x20 or 0x28: owner.Click(this, Focused, right: false, twice: false, keys: true); return true; // Enter, Space, Down
            case 0x1B: LeaveKeys(true); return true; // Esc
            default: return false;
        }
    }

    // ---------- window ----------

    void PointerMoved(int x, int y)
    {
        if (tucked) { Approach(); return; }
        inside = true;
        GetCursorPos(out POINT now);
        if (Focused != null && (now.X, now.Y) != (keysAt.X, keysAt.Y)) LeaveKeys(true);
        Activatable(true);
        if (drag == null && pressed != null && Math.Abs(x - pressedAt) > 6 * Scale && MenuBar.ItemOf(pressed) is { } item && Movable.Any(m => m.Item == item)) BeginDrag(item);
        if (drag != null) DragTo(x); else Hover(layout.At(x, y));
        TrackLeaving();
    }

    void TrackLeaving()
    {
        var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
        TrackMouseEvent(ref track);
    }

    nint Receive(uint message, nint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        switch (message)
        {
            case WM_MOUSEACTIVATE when tucked: return 4; // MA_NOACTIVATEANDEAT: nothing is there to click on
            case WM_LBUTTONDOWN or WM_LBUTTONUP or WM_LBUTTONDBLCLK or WM_RBUTTONUP or WM_MBUTTONDOWN or WM_MBUTTONUP or WM_MOUSEWHEEL when tucked: return 0;
            case WM_MOUSEMOVE: PointerMoved(x, y); return 0;
            case WM_MOUSELEAVE: inside = false; StopApproaching(); Activatable(false); Hover(null); HideSoon(); return 0;
            case WM_MOUSEACTIVATE:
                // The bar leaves the keyboard where it is, except for quick settings: only the window in use may give it the
                // keyboard, and it closes by losing that.
                GetCursorPos(out POINT over);
                ScreenToClient(hwnd, ref over);
                dismissed = QuickSettings.IsOpen;
                if (!dismissed && !MenuBar.OpensQuickSettings(layout.At(over.X, over.Y))) return 3; // MA_NOACTIVATE
                cameFrom = owner.Active;
                return 1; // MA_ACTIVATE
            case WM_LBUTTONDOWN:
                (pressed, pressedAt) = (layout.At(x, y), x);
                if (pressed != null) SetCapture(hwnd); // keeps the pointer's messages coming if it leaves the bar
                return 0;
            case WM_CAPTURECHANGED: pressed = null; EndDrag(false); return 0; // something else took the pointer
            case WM_LBUTTONUP:
                if (drag != null)
                {
                    EndDrag(true);
                    dismissed = false;
                    GiveBack();
                    return 0;
                }
                string? was = pressed;
                pressed = null;
                ReleaseCapture();
                TrackLeaving();
                bool quick = was != null && layout.At(x, y) == was && MenuBar.OpensQuickSettings(was), again = quick && dismissed;
                dismissed = false;
                if (!quick || again) GiveBack();
                if (again) return 0;
                if (was != null && layout.At(x, y) == was) owner.Click(this, was, right: false, twice: false, keys: false);
                return 0;
            case WM_LBUTTONDBLCLK: if (layout.At(x, y) is { } twice) owner.Click(this, twice, right: false, twice: true, keys: false); return 0;
            case WM_RBUTTONUP when drag != null: return 0;
            case WM_RBUTTONUP: owner.Click(this, layout.At(x, y), right: true, twice: false, keys: false); return 0;
            case WM_MBUTTONDOWN: middlePressed = layout.At(x, y); return 0;
            case WM_MBUTTONUP:
                if (middlePressed is { } middle && layout.At(x, y) == middle) owner.MiddleClick(middle);
                middlePressed = null;
                return 0;
            case WM_CONTEXTMENU: if (Focused != null) owner.Click(this, Focused, right: true, twice: false, keys: true); return 0;
            case WM_MOUSEWHEEL:
                var at = new POINT { X = x, Y = y };
                ScreenToClient(hwnd, ref at);
                wheel += (short)((w >> 16) & 0xFFFF);
                if (layout.At(at.X, at.Y) is { } turned && wheel / 60 != 0) owner.Turned(this, turned, wheel / 60); // a notch, 120, is two steps
                wheel %= 60;
                return 0;
            case WM_KEYDOWN when KeyPressed((int)w): return 0;
            case WM_ACTIVATE when (w & 0xFFFF) == 0: LeaveKeys(false); return 0; // another window is in use
            case WM_ACTIVATE when (w & 0xFFFF) == 1: // not by a click: perhaps Windows chose it because another window closed
                DispatcherQueue.GetForCurrentThread().TryEnqueue(Rest);
                return 0;
            case WM_APPBAR when w == AppBar.PlaceChanged: owner.PlaceSoon(); return 0;
            case WM_APPBAR when w == AppBar.FullScreen: fullScreen.Follow(l != 0); return 0;
            case WM_TIMER when w == CoverTimer: fullScreen.Check(); return 0;
            case WM_TIMER when w == HideTimer: TryHide(); return 0;
            case WM_TIMER when w == RevealTimer: RevealToPointer(); return 0;
            case WM_TIMER when w == RestTimer: Rested(); return 0;
            case WM_TIMECHANGE: owner.TimeChanged(); return 0;
            case WM_SETTINGCHANGE when l != 0 && Marshal.PtrToStringUni(l) == "intl": owner.RegionChanged(); return 0;
            case WM_DISPLAYCHANGE or WM_DPICHANGED: owner.PlaceSoon(); return 0;
            case Battery.Message:
                if (w == Battery.Changed) owner.BatteryChanged();
                else if (w == 0x12) owner.TimeChanged(); // PBT_APMRESUMEAUTOMATIC: the PC was asleep
                return 1;
            case WM_CLOSE: return 0; // it goes with the setting
            case WM_GETOBJECT when (int)l == -25: return ScreenReader.Answer(this, ref access, w, l); // UiaRootObjectId
            default:
                if (message == taskbarCreated) // Explorer restarted, and knows nothing of the reserved space
                {
                    AppBar.Register(hwnd, WM_APPBAR);
                    (place, kept, reserved) = (default, default, false);
                    owner.PlaceSoon();
                }
                return DefWindowProcW(hwnd, message, w, l);
        }
    }

    static nint Route(nint h, uint message, nint w, nint l)
    {
        if (!open.TryGetValue(h, out BarWindow? self)) return DefWindowProcW(h, message, w, l); // being created or destroyed
        try { return self.Receive(message, w, l); }
        catch (Exception ex) { Log.Error(ex); return 0; } // must never cross into Windows' code
    }

    /// <summary>Removes the bar and gives its space back.</summary>
    public void Close()
    {
        if (closed) return;
        EndDrag(false);
        closed = true;
        open.Remove(hwnd);
        AppBar.Remove(hwnd);
        hint.Dispose();
        renderer?.Dispose();
        DestroyWindow(hwnd);
    }
}
