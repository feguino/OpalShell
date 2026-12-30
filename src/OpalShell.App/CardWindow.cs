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

/// <summary>A widget on the desktop: its window, its surface, and moving it. What is on it comes from the classes made from this one.</summary>
abstract class CardWindow : IReadable
{
    const string ClassName = "OpalShell.Card";
    const uint WM_MOUSEACTIVATE = 0x21, WM_TIMECHANGE = 0x1E, WM_WINDOWPOSCHANGING = 0x46, WM_POWERBROADCAST = 0x218, WM_WTSSESSION_CHANGE = 0x2B1;
    static readonly WndProc proc = Route;
    static readonly Dictionary<nint, CardWindow> open = [];
    static readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    static bool registered;

    readonly nint hwnd;
    protected CardGroup Group { get; }
    readonly DesktopWindowTarget target;
    readonly ContainerVisual root, back, marks;
    (Card, Theme, Box, double, Language, AppFont)? drawn; // what is on it was made for these
    object? access;
    (int X, int Y)? pressed; // where, on the card
    int wheel; // a touchpad sends parts of a notch
    bool dragged, closed;

    protected Compositor Compositor { get; } = new();
    protected SurfaceFactory Surfaces { get; }
    protected ContainerVisual Content { get; }
    protected Theme Theme { get; private set; } = new();
    protected double Scale { get; private set; } = 1;
    /// <summary>In physical pixels.</summary>
    protected Vector2 Size => root.Size;

    public Card Card { get; private set; }
    public nint Handle => hwnd;
    /// <summary>On the screen, also while it is being moved.</summary>
    public Box Place { get; private set; }
    /// <summary>Its screen is connected.</summary>
    public bool Shown { get; private set; }

    public static CardWindow Create(CardGroup group, Card card) => card.Kind switch { CardKind.Date => new DateCard(group, card), CardKind.Calendar => new CalendarCard(group, card), CardKind.Agenda => new AgendaCard(group, card), CardKind.Player => new PlayerCard(group, card), CardKind.Weather => new WeatherCard(group, card), _ => new ClockCard(group, card) };

    protected CardWindow(CardGroup group, Card card)
    {
        (Group, Card) = (group, card);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            if (RegisterClassExW(new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) }) == 0) throw new Win32Exception();
            registered = true;
        }
        hwnd = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell", WS_POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        open[hwnd] = this;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        target = Compositor.CreateTarget(hwnd);
        Surfaces = new SurfaceFactory(Compositor);
        target.Root = root = Compositor.CreateContainerVisual();
        root.Children.InsertAtTop(back = Compositor.CreateContainerVisual());
        root.Children.InsertAtTop(Content = Compositor.CreateContainerVisual());
        root.Children.InsertAtTop(marks = Compositor.CreateContainerVisual());
        WTSRegisterSessionNotification(hwnd, 0); // locked and unlocked, of this session
    }

    // ---------- for each kind ----------

    /// <summary>What it is called.</summary>
    protected abstract string Name { get; }
    /// <summary>What it shows now, for screen readers.</summary>
    protected abstract string Said { get; }
    /// <summary>Puts everything on an empty Content.</summary>
    protected abstract void Draw();
    /// <summary>The time has changed.</summary>
    public abstract void Tick(DateTime now);
    /// <summary>It has something that changes every second.</summary>
    public virtual bool WantsSeconds => false;
    /// <summary>It has come to its screen, after Draw, or left it. What it needs from others is asked for and given back here.</summary>
    protected virtual void ShownChanged() { }
    /// <summary>What can be chosen only for this kind.</summary>
    public virtual IEnumerable<Choice> Choices => [];

    /// <summary>It was clicked, and not dragged.</summary>
    protected virtual void Clicked(int x, int y) { }
    /// <summary>The pointer is there, or null once it has left.</summary>
    protected virtual void Pointed((int X, int Y)? at) { }
    /// <summary>The wheel was turned over it, away from the user if positive.</summary>
    protected virtual void Turned(int notches) { }
    /// <returns>False if the key means nothing here.</returns>
    public virtual bool KeyPressed(int key) => false;

    protected int Px(double value) => (int)Math.Round(value * Scale);

    // ---------- its place and look ----------

    /// <summary>Shows a card at a place. Only what has changed is drawn again.</summary>
    public void Show(Card card, Theme theme, Box place, double scale)
    {
        (Card, Theme, Scale) = (card, theme, scale);
        MoveTo(place);
        var now = (card with { Corner = default, X = 0, Y = 0, Screen = "" }, theme, new Box(0, 0, place.Width, place.Height), scale, Words.Current, Group.Font);
        if (!now.Equals(drawn))
        {
            drawn = now;
            root.Size = back.Size = new(place.Width, place.Height);
            root.Clip = Compositor.Rounded(root.Size, Radius);
            Visuals.Clear(back);
            Compositor.Backdrop(back, Compositor.Gradient(theme.Panel, theme.Vertical), theme.Blur);
            back.Children.InsertAtTop(Compositor.Ring(root.Size, Radius, MathF.Max(1, (float)scale), Compositor.Gradient(theme.Border, theme.Vertical)));
            Visuals.Clear(Content);
            Draw();
            Tick(DateTime.Now);
            Mark();
        }
        if (Shown) return;
        Shown = true;
        ShownChanged();
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    }

    float Radius => Math.Min((float)Theme.CornerRadius, 20) * (float)Scale;

    public void MoveTo(Box place)
    {
        if (place == Place) return;
        Place = place;
        SetWindowPos(hwnd, 0, place.X, place.Y, place.Width, place.Height, SWP_NOACTIVATE | 4); // SWP_NOZORDER
    }

    /// <summary>Its screen isn't there.</summary>
    public void Hide()
    {
        if (!Shown) return;
        Shown = false;
        ShownChanged();
        ShowWindow(hwnd, SW_HIDE);
    }

    // ---------- keyboard and screen readers ----------

    public string Title => Name;
    public IReadOnlyList<string> Targets => ["card"];
    public string? Focused => Group.Focused == this ? "card" : null;
    public string Describe(string target) => Words.Of("bar.value", Name, Said);
    public Box Bounds(int index) => Place;
    public void UseKeys(string? target = null) => Group.UseKeys(this);
    public void OpenSoon(string target) => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => { if (!closed) Log.Guard(() => Group.ShowMenu(this, keys: true)); });

    /// <summary>The keyboard has come to it, or left it.</summary>
    public void FocusChanged()
    {
        Mark();
        if (Focused != null && access != null) ScreenReader.Focused(access, "card");
    }

    public void Say(string text) { if (access != null) ScreenReader.Say(access, text); }

    void Mark()
    {
        Visuals.Clear(marks);
        if (Focused != null) marks.Children.InsertAtTop(Compositor.Ring(root.Size, Radius, MathF.Max(2, 2.5f * (float)Scale), Compositor.Paint(Theme.ActiveIndicator with { A = 255 })));
    }

    // ---------- window ----------

    static nint Route(nint h, uint m, nint w, nint l)
    {
        nint? done = null;
        if (open.TryGetValue(h, out CardWindow? card)) Log.Guard(() => done = card.Receive(m, w, l));
        return done ?? DefWindowProcW(h, m, w, l);
    }

    /// <returns>Null if Windows should do what it always does.</returns>
    nint? Receive(uint message, nint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        switch (message)
        {
            case WM_MOUSEACTIVATE: return 3; // MA_NOACTIVATE: a click doesn't bring it forward
            case WM_WINDOWPOSCHANGING: // nor does the keyboard, for its menu. Only DesktopLayer decides what is above it
                uint flags = (uint)Marshal.ReadInt32(l, 32);
                if ((flags & SWP_NOACTIVATE) == 0) Marshal.WriteInt32(l, 32, (int)(flags | 4)); // SWP_NOZORDER
                return null;
            case WM_LBUTTONDOWN:
                if (Group.Focused != null) Group.LeaveKeys(true);
                (pressed, dragged) = ((x, y), false);
                SetCapture(hwnd);
                return 0;
            case WM_MOUSEMOVE when pressed is { } from:
                if (!dragged && Math.Abs(x - from.X) < 5 * Scale && Math.Abs(y - from.Y) < 5 * Scale) return 0;
                dragged = true;
                Group.Drag(this, Place with { X = Place.X + x - from.X, Y = Place.Y + y - from.Y });
                return 0;
            case WM_MOUSEMOVE:
                Pointed((x, y));
                var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
                TrackMouseEvent(ref track);
                return 0;
            case WM_MOUSELEAVE: Pointed(null); return 0;
            case WM_MOUSEWHEEL:
                wheel += (short)((w >> 16) & 0xFFFF);
                int notches = wheel / 120;
                wheel %= 120;
                if (notches != 0) Turned(notches);
                return 0;
            case WM_LBUTTONUP when pressed != null:
                pressed = null;
                ReleaseCapture();
                if (dragged) Group.Drop(this); else Clicked(x, y);
                return 0;
            case WM_CAPTURECHANGED when pressed != null: // something else has taken the pointer
                pressed = null;
                if (dragged) Group.PlaceSoon();
                return 0;
            case WM_RBUTTONUP: if (pressed == null) Group.ShowMenu(this, keys: false); return 0;
            case WM_CONTEXTMENU when Focused != null: Group.ShowMenu(this, keys: true); return 0;
            case WM_KEYDOWN when Focused != null && Group.KeyPressed((int)w): return 0;
            case WM_ACTIVATE when (w & 0xFFFF) == 0: if (!open.ContainsKey(l)) Group.LeaveKeys(false); return 0; // another window is in use
            case WM_GETOBJECT when (int)l == -25: return ScreenReader.Answer(this, ref access, w, l); // UiaRootObjectId
            case WM_DISPLAYCHANGE or WM_DPICHANGED: Group.PlaceSoon(); return 0;
            case WM_SETTINGCHANGE: Group.PlaceSoon(); return null; // the menu bar or the taskbar may leave other room
            case WM_TIMECHANGE: Group.TimeChanged(); return 0;
            case WM_POWERBROADCAST when w is 7 or 0x12: Group.TimeChanged(); return 1; // awake again
            case WM_WTSSESSION_CHANGE when w is 7 or 8: Group.SetLocked(w == 7); return 0;
        }
        if (message == taskbarCreated) Group.PlaceSoon(); // Explorer has made a new desktop
        return null;
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        if (Shown)
        {
            Shown = false;
            Log.Guard(ShownChanged);
        }
        open.Remove(hwnd);
        WTSUnRegisterSessionNotification(hwnd);
        target.Dispose();
        DestroyWindow(hwnd);
        Surfaces.Dispose();
        Compositor.Dispose();
    }

    [DllImport("wtsapi32")] static extern bool WTSRegisterSessionNotification(nint h, uint flags);
    [DllImport("wtsapi32")] static extern bool WTSUnRegisterSessionNotification(nint h);
}
