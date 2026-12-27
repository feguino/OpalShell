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
    protected sealed record PanelButton(string Key, string Name, Box Box, Action<bool> Click)
    {
        public PanelSlider? Slider { get; init; }
        /// <summary>What else a screen reader says, as it is now.</summary>
        public Func<string>? Detail { get; init; }
    }

    /// <summary>A text at the end of a line that changes often. Only a new text is drawn.</summary>
    protected sealed class TextSpot(PanelWindow panel, int pixels, Box box)
    {
        readonly ContainerVisual place = panel.AddPlace();
        string? shown;

        public void Set(string text)
        {
            if (text == shown) return;
            shown = text;
            Visuals.Clear(place);
            SpriteVisual visual = panel.Compositor.Text(panel.Surfaces, text, pixels, box.Width, panel.Theme.Label);
            visual.Centre(box with { X = Words.RightToLeft ? box.X : box.Right - (int)visual.Size.X, Width = (int)visual.Size.X });
            place.Children.InsertAtTop(visual);
        }
    }

    readonly nint hwnd, cameFrom;
    readonly DesktopWindowTarget target;
    readonly HintWindow hint;
    readonly ContainerVisual root, back, content, marks;
    readonly List<PanelButton> buttons = [];
    readonly int centre; // of the button it belongs to
    readonly Box screen;
    Vector2 size;
    string? hovered, focused, pressed;
    PanelSlider? held; // by the pointer
    OutsideWatch? outside; // while another program shows its menu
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
        (Theme, Scale, this.cameFrom, this.screen, centre) = (theme, scale, cameFrom, screen, below.X + below.Width / 2);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        int width = Px(size.Width), height = Px(size.Height), gap = Px(6), x = Left(width);
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell", WS_POPUP, x, below.Bottom + gap, width, height, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        open[hwnd] = this;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        target = Compositor.CreateTarget(hwnd);
        Surfaces = new SurfaceFactory(Compositor);
        root = Compositor.CreateContainerVisual();
        target.Root = root;
        root.Children.InsertAtTop(back = Compositor.CreateContainerVisual());
        Frame(width, height);
        root.Children.InsertAtTop(marks = Compositor.CreateContainerVisual());
        root.Children.InsertAtTop(content = Compositor.CreateContainerVisual());
        hint = new HintWindow(hwnd);
        GetCursorPos(out pointer);
    }

    /// <summary>Its left side, below the middle of its button but always on the screen.</summary>
    int Left(int width) => Math.Clamp(centre - width / 2, screen.X + Px(6), Math.Max(screen.X + Px(6), screen.Right - Px(6) - width));

    void Frame(int width, int height)
    {
        size = new(width, height);
        root.Size = back.Size = size;
        float radius = Math.Min((float)Theme.CornerRadius, 14) * (float)Scale;
        root.Clip = Compositor.Rounded(size, radius);
        Visuals.Clear(back);
        Compositor.Backdrop(back, Compositor.Gradient(Theme.Panel, Theme.Vertical), Theme.Blur);
        back.Children.InsertAtTop(Compositor.Ring(size, radius, MathF.Max(1, (float)Scale), Compositor.Gradient(Theme.Border, Theme.Vertical)));
    }

    /// <summary>Gives the panel another size, in device-independent pixels, and draws it again.</summary>
    protected void Resize(int width, int height)
    {
        if (closed) return;
        GetWindowRect(hwnd, out RECT at);
        SetWindowPos(hwnd, 0, Left(Px(width)), at.Top, Px(width), Px(height), SWP_NOACTIVATE | 4); // SWP_NOZORDER
        Frame(Px(width), Px(height));
        Refill();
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
        held = null;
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

    /// <summary>For something that changes on its own.</summary>
    protected ContainerVisual AddPlace()
    {
        ContainerVisual place = Compositor.CreateContainerVisual();
        Add(place);
        return place;
    }

    protected void AddButton(PanelButton button) => buttons.Add(button);

    // ---------- sliders ----------

    /// <param name="number">Where its value is written.</param>
    protected void AddSlider(string key, string name, Box box, int value, Action<int> set, Box number)
    {
        var text = new TextSpot(this, Px(13), number);
        AddSlider(key, name, box, value, set, v => text.Set(Words.Of("settings.unit.percent", v)));
    }

    /// <param name="shown">Called with each value it shows, to write it somewhere.</param>
    protected void AddSlider(string key, string name, Box box, int value, Action<int> set, Action<int> shown)
    {
        var slider = new PanelSlider(Compositor, Theme, Scale, box, value, set, shown);
        Add(slider.Visual);
        AddButton(new(key, name, box, _ => { }) { Slider = slider });
    }

    protected bool SliderHeld => held != null;
    protected bool Holds(string key) => held != null && Find(key)?.Slider == held;

    /// <summary>Shows a value that comes from elsewhere, unless the user is just choosing one.</summary>
    protected void ShowSlider(string key, int value)
    {
        if (!closed && Find(key)?.Slider is { } slider && slider != held && slider.Value != value) slider.Show(value);
    }

    protected void StepSlider(string key, int by) { if (Find(key)?.Slider is { } slider) slider.Choose(slider.Value + by); }

    void LetGo()
    {
        if (held is not { } slider) return;
        held = null;
        ReleaseCapture();
        slider.Use(hovered != null && Find(hovered)?.Slider == slider);
    }

    /// <summary>The keys that move the slider the keyboard is on.</summary>
    bool SliderKey(int key)
    {
        if (Find(focused)?.Slider is not { } slider) return false;
        int forward = Words.RightToLeft ? 0x25 : 0x27;
        int? to = key switch { 0x25 or 0x27 => slider.Value + (key == forward ? 2 : -2), 0x21 => slider.Value + 10, 0x22 => slider.Value - 10, 0x24 => 0, 0x23 => 100, _ => null }; // Left, Right, Page Up, Page Down, Home, End
        if (to is not { } value) return false;
        slider.Choose(value);
        return true;
    }

    // ---------- another program's menu ----------

    /// <summary>Stays open while this program shows a menu, until the user turns to something else.</summary>
    protected void StayFor(nint window)
    {
        GetWindowThreadProcessId(window, out uint program);
        outside?.Dispose();
        outside = new OutsideWatch(hwnd, program, BarWindow.IsBar, () => { if (!closed) DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (outside != null) Close(false); })); });
    }

    void StopStaying()
    {
        outside?.Dispose();
        outside = null;
    }

    protected void Say(string text) { if (access != null) ScreenReader.Say(access, text); }

    public bool HasKeys => focused != null;

    /// <param name="back">Also go back to the window that was in use before.</param>
    public void Close(bool back)
    {
        if (closed) return;
        closed = true;
        StopStaying();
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
        if (Find(hovered) is { Slider: null } h) marks.Children.InsertAtTop(Compositor.Plate(h.Box, Px(8), Theme.Label with { A = 0x24 }));
        if (Find(focused) is not { } f) return;
        ShapeVisual ring = Compositor.Ring(new(f.Box.Width, f.Box.Height), Px(8), MathF.Max(1, MathF.Round(1.5f * (float)Scale)), Compositor.Paint(Theme.ActiveIndicator));
        ring.Offset = new(f.Box.X, f.Box.Y, 0);
        marks.Children.InsertAtTop(ring);
    }

    void Focus(string? key)
    {
        if (key == focused) return;
        Find(focused)?.Slider?.Use(false);
        focused = key;
        Find(focused)?.Slider?.Use(true);
        Mark();
        if (key != null && access != null) ScreenReader.Focused(access, key);
    }

    void Hover(PanelButton? button)
    {
        if (button?.Key == hovered) return;
        if (Find(hovered)?.Slider is { } left && left != held) left.Use(false);
        hovered = button?.Key;
        button?.Slider?.Use(true);
        hint.Set(button is { Slider: null, Detail: null } ? button.Name : "", button?.Box ?? default);
        Mark();
    }

    void Click(string? key, bool right)
    {
        if (!closed) Find(key)?.Click(right);
    }

    bool Key(int key)
    {
        if (KeyPressed(key) || SliderKey(key)) return true;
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
    public string Describe(string target) => Find(target) is { } b ? b.Detail != null ? $"{b.Name}: {b.Detail()}" : b.Name : "";
    public (int Value, Action<int> Set)? Range(string target) => Find(target)?.Slider is { } slider ? (slider.Value, value => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (!closed) slider.Choose(value); }))) : null;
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
            case WM_MOUSEMOVE when held != null: held.Point(x); return 0;
            case WM_MOUSEMOVE:
                GetCursorPos(out POINT now);
                if ((now.X, now.Y) != (pointer.X, pointer.Y)) Focus(null);
                pointer = now;
                Hover(At());
                var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
                TrackMouseEvent(ref track);
                return 0;
            case WM_MOUSELEAVE: Hover(null); return 0;
            case WM_LBUTTONDOWN:
                pressed = At()?.Key;
                if (Find(pressed)?.Slider is not { } slider) return 0;
                held = slider;
                SetCapture(hwnd);
                slider.Use(true);
                slider.Point(x);
                return 0;
            case WM_CAPTURECHANGED: LetGo(); return 0;
            case WM_LBUTTONUP when held != null: LetGo(); return 0;
            case WM_LBUTTONUP:
                string? was = pressed;
                pressed = null;
                if (was != null && At()?.Key == was) Click(was, false);
                return 0;
            case WM_RBUTTONUP: Click(At()?.Key, true); return 0;
            case WM_CONTEXTMENU: Click(focused, true); return 0;
            case WM_MOUSEWHEEL:
                int notches = (short)((w >> 16) & 0xFFFF) / 120;
                if (Find(hovered)?.Slider is { } over) over.Choose(over.Value + 2 * notches); else Turned(notches);
                return 0;
            case OutsideWatch.Message: outside?.Receive(l); break; // DefWindowProc cleans up
            case WM_KEYDOWN when Key((int)w): return 0;
            case WM_ACTIVATE when (w & 0xFFFF) == 0: if (outside == null) Close(false); return 0; // another window is in use
            case WM_ACTIVATE: StopStaying(); return 0; // the user is back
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
