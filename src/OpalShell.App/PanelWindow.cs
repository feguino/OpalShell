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
        /// <summary>Its name didn't fit, so it shows at the pointer.</summary>
        public bool Cut { get; init; }
        /// <summary>For a switch: whether it is on.</summary>
        public bool? On { get; init; }
        /// <summary>The heading it is under.</summary>
        public string? Section { get; init; }
        /// <summary>For a place to type in.</summary>
        public PanelField? Field { get; init; }
        /// <summary>It is in the part that scrolls. Its box is where it is before anything is scrolled.</summary>
        public bool Scrolls { get; init; }
    }

    /// <summary>A secret that the user types, such as a password. New letters always go to its end.</summary>
    protected sealed class PanelField
    {
        const int Longest = 100;
        public string Text { get; private set; } = "";
        /// <summary>Shown as it is, instead of as dots.</summary>
        public bool Open { get; set; }
        public Action? Changed { get; set; }
        /// <summary>For the Enter key.</summary>
        public Action? Done { get; set; }

        public void Set(string text)
        {
            Text = text.Length > Longest ? text[..Longest] : text;
            Changed?.Invoke();
        }

        public void Clear() => (Text, Open, Changed) = ("", false, null);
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
    readonly int centre, top; // of the button it belongs to, and its own top side
    readonly Box screen;
    readonly PanelPages pages = new();
    Vector2 size;
    string? hovered, focused, pressed;
    PanelSlider? held; // by the pointer
    OutsideWatch? outside; // while another program shows its menu
    POINT pointer;
    (int X, int Y)? over; // where the pointer is in the panel
    object? access;
    string? section, note, said; // the heading of the lines being added, and the sentence shown instead of lines
    string? typesInto; // the field that had the keyboard when a key went down, before its letter arrives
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
        int width = Px(size.Width), height = Px(size.Height), x = Left(width);
        top = below.Bottom + Px(6);
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell", WS_POPUP, x, top, width, height, 0, 0, instance, 0);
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
        SetSize(Px(width), Px(height));
        Refill();
    }

    /// <summary>For Fill, once it knows how high the panel has to be.</summary>
    protected void SetHeight(int pixels) { if (pixels != (int)size.Y) SetSize((int)size.X, pixels); }

    void SetSize(int width, int height)
    {
        SetWindowPos(hwnd, 0, Left(width), top, width, height, SWP_NOACTIVATE | 4); // SWP_NOZORDER
        Frame(width, height);
    }

    /// <summary>How high it can be on this screen, in device-independent pixels.</summary>
    protected int Room => (int)((screen.Bottom - top) / Scale) - 6;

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
        var switches = access == null ? [] : buttons.Where(b => b.On != null).ToList();
        if (lines != null) Visuals.Clear(lines); // .NET would not hurry to free its texts
        Visuals.Clear(content);
        buttons.Clear();
        held = null;
        (lines, moving, lineMarks, bar, scroll, section, note) = (null, null, null, null, default, null, null);
        Fill();
        bool lost = focused != null && Find(focused) == null;
        if (lost) focused = null;
        if (over != null) Hover(UnderPointer()); // something else may be there now
        Mark();
        if (lost && Page != null) Focus(buttons.FirstOrDefault()?.Key); // the way back, so that the keyboard stays in the panel
        if (access == null) return;
        ScreenReader.ItemsChanged(access);
        foreach (PanelButton was in switches) if (Find(was.Key)?.On is { } on && on != was.On) ScreenReader.Switched(access, was.Key, on);
        if (note != null && note != said) Say(note);
        said = note;
    }

    // ---------- the part that scrolls ----------

    ContainerVisual? lines, moving, lineMarks; // only if the panel has such a part
    SpriteVisual? bar;
    PanelScroll scroll;
    int scrolled, wheel;
    bool listing; // what is added now goes into it

    /// <summary>Everything added until EndList can scroll.</summary>
    protected void StartList()
    {
        moving = Compositor.CreateContainerVisual();
        moving.Children.InsertAtTop(lineMarks = Compositor.CreateContainerVisual());
        moving.Children.InsertAtTop(lines = Compositor.CreateContainerVisual());
        listing = true;
    }

    /// <param name="view">Where the lines can be seen, in physical pixels.</param>
    /// <param name="length">Of all lines together, from the top of the view.</param>
    protected void EndList(Box view, int length)
    {
        listing = false;
        section = null;
        scroll = new(view, length);
        ContainerVisual window = Compositor.CreateContainerVisual();
        window.Offset = new(view.X, view.Y, 0);
        window.Size = new(view.Width, view.Height);
        window.Clip = Compositor.CreateInsetClip();
        window.Children.InsertAtTop(moving);
        moving!.Offset = new(-view.X, -view.Y, 0); // so that lines are placed like everything else in the panel
        Add(window);
        if (scroll.Most > 0)
        {
            int thick = Px(4);
            Add(bar = Compositor.Plate(Turn(new(view.Right - Px(4) - thick, view.Y, thick, scroll.Mark(0, Px(24)).Length)), thick / 2f, Theme.Label with { A = 0x60 }));
        }
        scrolled = scroll.Clamp(scrolled);
        ShowScroll(false);
    }

    void ShowScroll(bool animate)
    {
        animate &= DockWindow.Animations;
        moving?.SlideTo(-scroll.View.Y - scrolled, animate);
        bar?.SlideTo(scroll.View.Y + scroll.Mark(scrolled, Px(24)).Top, animate);
    }

    void ScrollTo(int to, bool animate)
    {
        to = scroll.Clamp(to);
        if (to == scrolled) return;
        scrolled = to;
        ShowScroll(animate);
        if (over != null) Hover(UnderPointer());
    }

    /// <summary>Scrolls no further than needed to show a button.</summary>
    void Reveal(PanelButton button)
    {
        if (button.Scrolls) ScrollTo(scroll.Reveal(button.Box, scrolled, buttons.Find(b => b.Scrolls)?.Key == button.Key, buttons.FindLast(b => b.Scrolls)?.Key == button.Key), true);
    }

    /// <summary>Where a button is now.</summary>
    Box Place(PanelButton button) => button.Scrolls ? button.Box with { Y = button.Box.Y - scrolled } : button.Box;
    PanelButton? At(int x, int y) => buttons.Find(b => Place(b).Contains(x, y) && (!b.Scrolls || scroll.View.Contains(x, y)));
    PanelButton? UnderPointer() => over is { } p ? At(p.X, p.Y) : null;

    // ---------- pages ----------

    /// <summary>The page that is open, or null for the first one.</summary>
    protected string? Page => pages.Current;

    /// <param name="from">The key of the button that opens it.</param>
    /// <param name="title">For screen readers.</param>
    protected void OpenPage(string page, string from, string title)
    {
        pages.Open(page, from, scrolled);
        TurnPage(0, null, title);
    }

    /// <summary>To the page before this one, where the user left it.</summary>
    /// <returns>False if this is the first one.</returns>
    protected bool GoBack()
    {
        if (closed || pages.Back() is not { } was) return false;
        PageLeft();
        TurnPage(was.Scroll, was.From, Title);
        return true;
    }

    /// <summary>The user has gone back from a page.</summary>
    protected virtual void PageLeft() { }

    void TurnPage(int scrollTo, string? button, string title)
    {
        bool keys = focused != null || over == null; // without the pointer, it was the keyboard or a screen reader
        (scrolled, focused) = (scrollTo, null);
        Refill();
        Say(title);
        if (keys) Focus(Find(button)?.Key ?? buttons.FirstOrDefault()?.Key);
    }

    /// <summary>A place in the panel, counted from the side where reading starts.</summary>
    protected Box Turn(Box box) => Words.RightToLeft ? box.Mirror((int)size.X) : box;

    protected int Px(double value) => (int)Math.Round(value * Scale);
    protected void Add(Visual visual) => (listing ? lines! : content).Children.InsertAtTop(visual);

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

    protected void AddButton(PanelButton button) => buttons.Add(button with { Scrolls = listing, Section = section });

    /// <summary>The lines that follow are under this heading.</summary>
    protected void SetSection(string text) => section = text;
    /// <summary>A sentence shown instead of lines, which a screen reader must say too.</summary>
    protected void SetNote(string text) => note = note == null ? text : $"{note} {text}";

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

    /// <summary>Whether there is a button, a slider or a field with this key now.</summary>
    protected bool Shows(string key) => Find(key) != null;

    /// <returns>False if another program is using the clipboard just now.</returns>
    protected bool Copy(string text) => Clipboard.Copy(hwnd, text);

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
        SliderLeft();
    }

    /// <summary>The pointer has let go of a slider.</summary>
    protected virtual void SliderLeft() { }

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
        if (lineMarks != null) Visuals.Clear(lineMarks);
        if (Find(hovered) is { Slider: null } h) Under(h).Children.InsertAtTop(Compositor.Plate(h.Box, Px(8), Theme.Label with { A = 0x24 }));
        if (Find(focused) is not { } f) return;
        ShapeVisual ring = Compositor.Ring(new(f.Box.Width, f.Box.Height), Px(8), MathF.Max(1, MathF.Round(1.5f * (float)Scale)), Compositor.Paint(Theme.ActiveIndicator));
        ring.Offset = new(f.Box.X, f.Box.Y, 0);
        Under(f).Children.InsertAtTop(ring);

        ContainerVisual Under(PanelButton button) => button.Scrolls ? lineMarks! : marks;
    }

    void Focus(string? key)
    {
        if (key == focused) return;
        Find(focused)?.Slider?.Use(false);
        focused = key;
        Find(focused)?.Slider?.Use(true);
        Mark();
        if (Find(focused) is { } button) Reveal(button);
        if (key != null && access != null) ScreenReader.Focused(access, key);
    }

    void Hover(PanelButton? button)
    {
        if (button?.Key == hovered) return;
        if (Find(hovered)?.Slider is { } left && left != held) left.Use(false);
        hovered = button?.Key;
        button?.Slider?.Use(true);
        hint.Set(button is { Slider: null, Detail: null, On: null } or { Cut: true } ? button.Name : "", button == null ? default : Place(button));
        Mark();
    }

    void Click(string? key, bool right)
    {
        if (!closed) Find(key)?.Click(right);
    }

    /// <summary>The keys that mean something else while the user types.</summary>
    bool FieldKey(int key)
    {
        if (Find(focused)?.Field is not { } field) return false;
        bool control = GetKeyState(0x11) < 0 && GetKeyState(0x12) >= 0; // not with Alt, which together write some letters
        switch (key)
        {
            case 0x0D: field.Done?.Invoke(); return true; // Enter
            case 0x08: field.Set(control || field.Text == "" ? "" : field.Text[..^1]); return true; // Backspace
            case 'V' when control: field.Set(field.Text + (Clipboard.Text(hwnd) ?? "").Split('\r', '\n')[0]); return true;
            default: return key is >= 0x20 and <= 0x25 or 0x27; // Space, Page Up and Down, End, Home, Left, Right
        }
    }

    bool Key(int key)
    {
        if (KeyPressed(key) || SliderKey(key) || FieldKey(key)) return true;
        int at = buttons.FindIndex(b => b.Key == focused), columns = Columns == int.MaxValue ? 1 : Columns;
        int by = key switch { 9 => GetKeyState(0x10) < 0 ? -1 : 1, 0x25 => Words.RightToLeft ? 1 : -1, 0x27 => Words.RightToLeft ? -1 : 1, 0x26 => -columns, 0x28 => columns, _ => 0 }; // Tab, Left, Right, Up, Down
        if (by != 0 && buttons.Count > 0)
        {
            int to = at < 0 ? 0 : key == 9 ? (at + by + buttons.Count) % buttons.Count : at + by;
            if (to >= 0 && to < buttons.Count) Focus(buttons[to].Key);
            return true;
        }
        if (scroll.Most > 0 && buttons.Count > 0 && key is >= 0x21 and <= 0x24) { Focus(buttons[Far(key, Math.Max(0, at))].Key); return true; }
        if (key is 0x0D or 0x20) { Click(focused, false); return true; } // Enter, Space
        if (key == 0x1B) { if (!GoBack()) Close(true); return true; } // Esc
        return key == 0x08 && GoBack(); // Backspace
    }

    /// <summary>The button that Page Up, Page Down, End or Home goes to.</summary>
    int Far(int key, int from)
    {
        if (key is 0x23 or 0x24) return key == 0x24 ? 0 : buttons.Count - 1;
        int step = key == 0x21 ? -1 : 1, to = from;
        bool Has(int i) => i >= 0 && i < buttons.Count;
        while (Has(to + step) && buttons[from].Scrolls && buttons[to + step].Scrolls && Math.Abs(buttons[to + step].Box.Y - buttons[from].Box.Y) < scroll.View.Height - buttons[from].Box.Height) to += step;
        return to == from && Has(to + step) ? to + step : to;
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
    string IReadable.Title => note == null ? Title : $"{Title}: {note}";
    public IReadOnlyList<string> Targets => buttons.Select(b => b.Key).ToList();
    public string? Focused => focused;
    public string Describe(string target) => Find(target) is { } b ? b.Detail != null ? $"{b.Name}: {b.Detail()}" : b.Name : "";
    public (int Value, Action<int> Set)? Range(string target) => Find(target)?.Slider is { } slider ? (slider.Value, value => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (!closed) slider.Choose(value); }))) : null;
    public Action<string>? Secret(string target) => Find(target)?.Field is { } field ? text => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (!closed) field.Set(text); })) : null;
    public Box Bounds(int index) => OnScreen(Place(buttons[index]));
    public bool? On(string target) => Find(target)?.On;
    public string? SectionOf(string target) => Find(target)?.Section;
    public bool InView(string target) => Find(target) is not { Scrolls: true } button || scroll.Shows(button.Box, scrolled);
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
        switch (message)
        {
            case WM_MOUSEMOVE when held != null: held.Point(x); return 0;
            case WM_MOUSEMOVE:
                GetCursorPos(out POINT now);
                if ((now.X, now.Y) != (pointer.X, pointer.Y) && Find(focused)?.Field == null) Focus(null); // typing goes on
                pointer = now;
                over = (x, y);
                Hover(UnderPointer());
                var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
                TrackMouseEvent(ref track);
                return 0;
            case WM_MOUSELEAVE: over = null; Hover(null); return 0;
            case WM_LBUTTONDOWN:
                pressed = At(x, y)?.Key;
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
                if (was != null && At(x, y)?.Key == was) Click(was, false);
                return 0;
            case WM_RBUTTONUP: Click(At(x, y)?.Key, true); return 0;
            case 0x20C when w >> 16 == 1: GoBack(); return 1; // WM_XBUTTONUP: the mouse's back button
            case WM_CONTEXTMENU: Click(focused, true); return 0;
            case WM_MOUSEWHEEL:
                int turned = (short)((w >> 16) & 0xFFFF), notches = turned / 120;
                if (scroll.Most > 0) // also over a slider, which would otherwise change in passing
                {
                    if (held != null) return 0;
                    wheel += turned * Px(60);
                    int by = wheel / 120;
                    wheel %= 120;
                    ScrollTo(scrolled - by, Math.Abs(turned) >= 120); // a touchpad sends many small steps
                    return 0;
                }
                if (Find(hovered)?.Slider is { } under) under.Choose(under.Value + 2 * notches); else Turned(notches);
                return 0;
            case OutsideWatch.Message: outside?.Receive(l); break; // DefWindowProc cleans up
            case WM_KEYDOWN:
                typesInto = Find(focused)?.Field == null ? null : focused; // the key that opens a page must not type there
                if (Key((int)w)) return 0;
                break;
            case WM_CHAR:
                if (w >= ' ' && w != 0x7F && typesInto == focused && Find(typesInto)?.Field is { } typed) typed.Set(typed.Text + (char)w);
                return 0;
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
