using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// Live pictures of one app's windows. Click a picture to go to that window, or its cross to close it. It exists only
/// while it is on screen.
/// </summary>
sealed class PreviewWindow : IDisposable
{
    const string ClassName = "OpalShell.Preview";
    static readonly WndProc proc = Handle;
    static PreviewWindow? current; // there is never more than one
    static bool registered;

    readonly nint hwnd;
    readonly Theme theme;
    readonly double scale;
    readonly PreviewLayout layout;
    readonly List<Thumbnail> pictures = [];
    readonly string[] titles;
    int hot = -1;
    bool hotClose;

    public string Target { get; }
    public IReadOnlyList<nint> Windows { get; }

    public event Action<nint>? Chosen, CloseRequested;
    public event Action? PointerLeft;

    /// <param name="centre">Screen position of the middle of the panel, along the dock.</param>
    /// <param name="near">Screen position of its side next to the dock.</param>
    public PreviewWindow(nint owner, Theme theme, string target, IReadOnlyList<nint> windows, double scale, DockPosition dock, int centre, int near, RECT work)
    {
        (this.theme, this.scale, Target, Windows) = (theme, scale, target, windows);
        int room = dock switch { DockPosition.Left => work.Right - near, DockPosition.Right => near - work.Left, _ => work.Right - work.Left };
        layout = PreviewLayout.Create(windows.Count, scale, room, Words.RightToLeft);
        titles = windows.Take(layout.Cards.Count).Select(Title).ToArray();
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        int x = dock switch
        {
            DockPosition.Left => near,
            DockPosition.Right => near - layout.Width,
            _ => Math.Clamp(centre - layout.Width / 2, work.Left, Math.Max(work.Left, work.Right - layout.Width)),
        };
        int y = dock == DockPosition.Bottom ? near - layout.Height : Math.Clamp(centre - layout.Height / 2, work.Top, Math.Max(work.Top, work.Bottom - layout.Height));
        current = this;
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, ClassName, Words.Of("menu.previews"), WS_POPUP, x, y, layout.Width, layout.Height, owner, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        DwmSetWindowAttribute(hwnd, 33, 2, 4); // DWMWA_WINDOW_CORNER_PREFERENCE: round, with Windows' own shadow
        for (int i = 0; i < titles.Length; i++)
            if (!IsIconic(windows[i]) && Thumbnail.Show(hwnd, windows[i], layout.Cards[i].Picture) is { } picture) pictures.Add(picture);
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    }

    public bool HasPointer => GetCursorPos(out POINT p) && GetWindowRect(hwnd, out RECT r) && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;

    public static string Title(nint window)
    {
        var text = new char[256];
        return new string(text, 0, GetWindowTextW(window, text, text.Length));
    }

    void Paint() => Canvas.Paint(hwnd, layout.Width, layout.Height, c =>
    {
        Argb back = theme.LabelBackground, ink = theme.Label;
        c.Fill(new(0, 0, layout.Width, layout.Height), back);
        for (int i = 0; i < titles.Length; i++)
        {
            PreviewCard card = layout.Cards[i];
            if (i == hot) c.Fill(card.Area, Mix(back, ink, 0.12));
            c.Text(titles[i], card.Title, Px(12), ink);
            if (IsIconic(Windows[i])) c.Text(Words.Of("preview.minimised"), card.Picture, Px(12), Mix(back, ink, 0.6), centred: true);
            if (i != hot) continue;
            if (hotClose) c.Fill(card.Close, Argb.Parse("#C42B1C"));
            c.Text("\uE8BB", card.Close, Px(10), hotClose ? Argb.Parse("#FFFFFF") : ink, centred: true, "Segoe Fluent Icons"); // a cross
        }
    });

    int Px(double v) => (int)Math.Round(v * scale);

    static Argb Mix(Argb a, Argb b, double part)
    {
        byte M(byte x, byte y) => (byte)(x + (y - x) * part);
        return new(255, M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
    }

    void Point(int x, int y)
    {
        int at = -1;
        for (int i = 0; i < titles.Length; i++) if (layout.Cards[i].Area.Contains(x, y)) at = i;
        bool close = at >= 0 && layout.Cards[at].Close.Contains(x, y);
        if (at == hot && close == hotClose) return;
        (hot, hotClose) = (at, close);
        InvalidateRect(hwnd, 0, false);
    }

    nint Receive(uint message, nint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        switch (message)
        {
            case WM_PAINT: Paint(); return 0;
            case WM_ERASEBKGND: return 1; // Paint covers everything
            case WM_MOUSEMOVE:
                Point(x, y);
                var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
                TrackMouseEvent(ref track);
                return 0;
            case WM_MOUSELEAVE: Point(-1, -1); PointerLeft?.Invoke(); return 0;
            case WM_LBUTTONUP:
                Point(x, y);
                if (hot >= 0) (hotClose ? CloseRequested : Chosen)?.Invoke(Windows[hot]);
                return 0;
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    static nint Handle(nint h, uint message, nint w, nint l)
    {
        if (current is not { } self || self.hwnd != h) return DefWindowProcW(h, message, w, l); // being created or destroyed
        try { return self.Receive(message, w, l); }
        catch (Exception ex) { Log.Error(ex); return 0; } // must never cross into Windows' code
    }

    public void Dispose()
    {
        if (current == this) current = null;
        foreach (Thumbnail p in pictures) p.Dispose();
        pictures.Clear();
        DestroyWindow(hwnd);
    }
}
