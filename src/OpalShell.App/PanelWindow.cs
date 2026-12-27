using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// A small panel below the menu bar. It exists only while it is open, and closes when another window is used. What is in it
/// comes from the classes made from this one.
/// </summary>
abstract class PanelWindow : IReadable
{
    const string ClassName = "OpalShell.Panel";
    static readonly WndProc proc = Route;
    static readonly Dictionary<nint, PanelWindow> open = [];
    static bool registered;

    /// <param name="Click">Told whether it was the right button.</param>
    protected sealed record PanelButton(string Key, string Name, Box Box, Action<bool> Click);

    readonly nint hwnd, cameFrom;
    readonly DesktopWindowTarget target;
    readonly HintWindow hint;
    readonly ContainerVisual root, content, marks;
    readonly List<PanelButton> buttons = [];
    readonly Vector2 size;
    string? hovered, focused, pressed;
    POINT pointer;
    object? access;
    bool closed;

    protected Compositor Compositor { get; } = new();
    protected SurfaceFactory Surfaces { get; }
    protected Theme Theme { get; }
    protected double Scale { get; }

    public event Action? Closed;

    /// <param name="size">In device-independent pixels.</param>
    /// <param name="below">The button it belongs to, on the screen.</param>
    /// <param name="cameFrom">The window to go back to.</param>
    protected PanelWindow(Theme theme, double scale, (int Width, int Height) size, Box below, Box screen, nint cameFrom)
    {
        (Theme, Scale, this.cameFrom) = (theme, scale, cameFrom);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        int width = Px(size.Width), height = Px(size.Height), gap = Px(6);
        int x = Math.Clamp(below.X + (below.Width - width) / 2, screen.X + gap, Math.Max(screen.X + gap, screen.Right - gap - width));
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell", WS_POPUP, x, below.Bottom + gap, width, height, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        open[hwnd] = this;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        target = Compositor.CreateTarget(hwnd);
        Surfaces = new SurfaceFactory(Compositor);
        this.size = new(width, height);
        root = Compositor.CreateContainerVisual();
        root.Size = this.size;
        float radius = Math.Min((float)theme.CornerRadius, 14) * (float)scale;
        root.Clip = Compositor.Rounded(root.Size, radius);
        target.Root = root;
        Compositor.Backdrop(root, theme.LabelBackground, theme.Blur);
        root.Children.InsertAtTop(Compositor.Ring(root.Size, radius, MathF.Max(1, (float)scale), Compositor.Gradient(theme.Border, theme.Vertical)));
        root.Children.InsertAtTop(marks = Compositor.CreateContainerVisual());
        root.Children.InsertAtTop(content = Compositor.CreateContainerVisual());
        hint = new HintWindow(hwnd);
        GetCursorPos(out pointer);
    }

    /// <summary>Draws the panel with Add and AddButton.</summary>
    protected abstract void Fill();
    public abstract string Title { get; }
    /// <returns>False if the key means nothing here.</returns>
    protected virtual bool KeyPressed(int key) => false;
    protected virtual void Turned(int notches) { }
    /// <summary>Buttons in a line, for the arrow keys.</summary>
    protected virtual int Columns => int.MaxValue;

    /// <param name="keys">Opened from the keyboard, so that is on the first button.</param>
    public void Show(bool keys)
    {
        Refill();
        ShowWindow(hwnd, 5); // SW_SHOW
        SetForegroundWindow(hwnd);
        if (keys && buttons.Count > 0) Focus(buttons[0].Key);
    }

    protected void Refill()
    {
        if (closed) return;
        Visuals.Clear(content);
        buttons.Clear();
        Fill();
        if (focused != null && Find(focused) == null) focused = null;
        Mark();
        if (access != null) ScreenReader.ItemsChanged(access);
    }

    /// <summary>A place in the panel, counted from the side where reading starts.</summary>
    protected Box Turn(Box box) => Words.RightToLeft ? box.Mirror((int)size.X) : box;

    protected int Px(double value) => (int)Math.Round(value * Scale);
    protected void Add(Visual visual) => content.Children.InsertAtTop(visual);

    protected SpriteVisual AddText(string text, double size, Box box, bool centred = true, string? face = null, Argb? colour = null)
    {
        SpriteVisual visual = Compositor.Text(Surfaces, text, Px(size), box.Width, colour ?? Theme.Label, face);
        visual.Centre(centred ? box : box with { X = Words.RightToLeft ? box.Right - (int)visual.Size.X : box.X, Width = (int)visual.Size.X });
        Add(visual);
        return visual;
    }

    protected void AddButton(PanelButton button) => buttons.Add(button);

    protected void Say(string text) { if (access != null) ScreenReader.Say(access, text); }

    public bool HasKeys => focused != null;

    /// <param name="back">Also go back to the window that was in use before.</param>
    public void Close(bool back)
    {
        if (closed) return;
        closed = true;
        back &= GetForegroundWindow() == hwnd;
        open.Remove(hwnd);
        hint.Dispose();
        target.Dispose();
        Surfaces.Dispose();
        Compositor.Dispose();
        DestroyWindow(hwnd);
        if (back && cameFrom != 0) SetForegroundWindow(cameFrom);
        Closed?.Invoke();
    }

    // ---------- buttons ----------

    PanelButton? Find(string? key) => buttons.Find(b => b.Key == key);

    void Mark()
    {
        Visuals.Clear(marks);
        if (Find(hovered) is { } h) marks.Children.InsertAtTop(Compositor.Plate(h.Box, Px(8), Theme.Label with { A = 0x24 }));
        if (Find(focused) is not { } f) return;
        ShapeVisual ring = Compositor.Ring(new(f.Box.Width, f.Box.Height), Px(8), MathF.Max(1, MathF.Round(1.5f * (float)Scale)), Compositor.Paint(Theme.ActiveIndicator));
        ring.Offset = new(f.Box.X, f.Box.Y, 0);
        marks.Children.InsertAtTop(ring);
    }

    void Focus(string? key)
    {
        if (key == focused) return;
        focused = key;
        Mark();
        if (key != null && access != null) ScreenReader.Focused(access, key);
    }

    void Hover(PanelButton? button)
    {
        if (button?.Key == hovered) return;
        hovered = button?.Key;
        hint.Set(button?.Name ?? "", button?.Box ?? default);
        Mark();
    }

    void Click(string? key, bool right)
    {
        if (!closed) Find(key)?.Click(right);
    }

    bool Key(int key)
    {
        if (KeyPressed(key)) return true;
        int at = buttons.FindIndex(b => b.Key == focused), columns = Columns == int.MaxValue ? 1 : Columns;
        int by = key switch { 9 => GetKeyState(0x10) < 0 ? -1 : 1, 0x25 => Words.RightToLeft ? 1 : -1, 0x27 => Words.RightToLeft ? -1 : 1, 0x26 => -columns, 0x28 => columns, _ => 0 }; // Tab, Left, Right, Up, Down
        if (by != 0 && buttons.Count > 0)
        {
            int to = at < 0 ? 0 : key == 9 ? (at + by + buttons.Count) % buttons.Count : at + by;
            if (to >= 0 && to < buttons.Count) Focus(buttons[to].Key);
            return true;
        }
        if (key is 0x0D or 0x20) { Click(focused, false); return true; } // Enter, Space
        if (key == 0x1B) { Close(true); return true; } // Esc
        return false;
    }

    /// <summary>The middle of a button, for a program that wants to know where it was clicked.</summary>
    protected POINT Middle(Box box) { Box at = OnScreen(box); return new POINT { X = at.X + at.Width / 2, Y = at.Y + at.Height / 2 }; }

    Box OnScreen(Box box)
    {
        GetWindowRect(hwnd, out RECT at);
        return box with { X = at.Left + box.X, Y = at.Top + box.Y };
    }

    // ---------- screen readers ----------

    nint IReadable.Handle => hwnd;
    public IReadOnlyList<string> Targets => buttons.Select(b => b.Key).ToList();
    public string? Focused => focused;
    public string Describe(string target) => Find(target)?.Name ?? "";
    public Box Bounds(int index) => OnScreen(buttons[index].Box);
    public void UseKeys(string? target = null)
    {
        SetForegroundWindow(hwnd);
        Focus(target ?? buttons.FirstOrDefault()?.Key);
    }
    public void OpenSoon(string target) => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => Click(target, false)));

    // ---------- window ----------

    nint Receive(uint message, nint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        PanelButton? At() => buttons.Find(b => b.Box.Contains(x, y));
        switch (message)
        {
            case WM_MOUSEMOVE:
                GetCursorPos(out POINT now);
                if ((now.X, now.Y) != (pointer.X, pointer.Y)) Focus(null);
                pointer = now;
                Hover(At());
                var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
                TrackMouseEvent(ref track);
                return 0;
            case WM_MOUSELEAVE: Hover(null); return 0;
            case WM_LBUTTONDOWN: pressed = At()?.Key; return 0;
            case WM_LBUTTONUP:
                string? was = pressed;
                pressed = null;
                if (was != null && At()?.Key == was) Click(was, false);
                return 0;
            case WM_RBUTTONUP: Click(At()?.Key, true); return 0;
            case WM_CONTEXTMENU: Click(focused, true); return 0;
            case WM_MOUSEWHEEL: Turned((short)((w >> 16) & 0xFFFF) / 120); return 0;
            case WM_KEYDOWN when Key((int)w): return 0;
            case WM_ACTIVATE when (w & 0xFFFF) == 0: Close(false); return 0; // another window is in use
            case WM_CLOSE: Close(true); return 0;
            case WM_DISPLAYCHANGE or WM_DPICHANGED: Close(true); return 0;
            case WM_GETOBJECT when (int)l == -25: return ScreenReader.Answer(this, ref access, w, l); // UiaRootObjectId
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    static nint Route(nint h, uint message, nint w, nint l)
    {
        if (!open.TryGetValue(h, out PanelWindow? self)) return DefWindowProcW(h, message, w, l); // being created or destroyed
        try { return self.Receive(message, w, l); }
        catch (Exception ex) { Log.Error(ex); return 0; } // must never cross into Windows' code
    }
}
