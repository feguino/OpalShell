using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Windows' own menus, drawn in the theme. Windows still opens them, moves through them and closes them, so the mouse, the
/// keyboard and screen readers work as in any other program. They are made with CreatePopupMenu and AppendMenuW.
/// </summary>
public static unsafe class Menus
{
    /// <param name="Text">"" for a line.</param>
    sealed record Item(string Text, string Glyph, bool Ticked, bool Off, bool Line, bool Opens, bool Marks)
    {
        public nint Menu { get; init; }
    }

    static readonly Dictionary<(nint Menu, int Id), string> glyphs = [];
    static readonly List<Item> items = [];
    static readonly List<nint> data = []; // what Windows keeps with each item // of the open menu and what opens from it; a number in Windows' item points here
    static readonly Dictionary<nint, nint> windows = []; // the open menus' windows, and what Windows does with their messages
    static readonly WndProc ownerProc = Owner, menuProc = MenuWindow;
    static readonly HookProc hookProc = Created;
    static Theme theme = new();
    static double scale = 1;
    static nint ownerBefore;

    /// <summary>The theme to draw in. Asked each time a menu opens.</summary>
    public static Func<Theme> Look { get; set; } = () => new Theme();

    /// <summary>Puts a symbol before a choice.</summary>
    /// <param name="glyph">A letter of Windows' own icon font.</param>
    public static void Glyph(nint menu, int id, string glyph) => glyphs[(menu, id)] = glyph;

    /// <summary>Whether a menu is open. Its windows still get clicks and keys meanwhile, which can ask for another one.</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>Opens a menu and waits until it is closed. Does nothing while another one is open: Windows shows one at a time.</summary>
    /// <param name="flags">0x20: above the point; 8: to the left of it, or to the right in languages written from right to left.</param>
    /// <param name="h">A window of this thread.</param>
    /// <returns>The choice, or 0.</returns>
    public static int Show(nint menu, uint flags, int x, int y, nint h)
    {
        if (IsOpen) return 0; // or Owner would be kept as the window's own procedure, and call itself without end
        IsOpen = true;
        try { return Open(menu, flags, x, y, h); }
        finally { IsOpen = false; }
    }

    static int Open(nint menu, uint flags, int x, int y, nint h)
    {
        (theme, scale) = (Look(), GetDpiForWindow(h) / 96.0);
        items.Clear();
        Argb back = Back;
        nint brush = Gdi.CreateSolidBrush((uint)(back.R | back.G << 8 | back.B << 16));
        Prepare(menu, brush);
        ownerBefore = SetWindowLongPtrW(h, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(ownerProc));
        nint hook = SetWindowsHookExW(5, hookProc, 0, GetCurrentThreadId()); // WH_CBT: only this thread
        try { return TrackPopupMenu(menu, 0x100 | (Words.RightToLeft ? flags ^ 0x8008 : flags), x, y, 0, h, 0); } // TPM_RETURNCMD, TPM_LAYOUTRTL
        finally
        {
            UnhookWindowsHookEx(hook);
            if (IsWindow(h)) SetWindowLongPtrW(h, GWLP_WNDPROC, ownerBefore);
            var info = new MenuInfo { Size = sizeof(MenuInfo), Mask = 0x80000002 };
            SetMenuInfo(menu, info); // the brush is not the menu's to delete
            Gdi.DeleteObject(brush);
            glyphs.Clear();
            windows.Clear();
            foreach (nint one in data)
            {
                Marshal.FreeHGlobal(((Spoken*)one)->Text);
                NativeMemory.Free((void*)one);
            }
            data.Clear();
        }
    }

    static Argb Back => theme.LabelBackground with { A = 255 };

    static void Prepare(nint menu, nint brush)
    {
        var look = new MenuInfo { Size = sizeof(MenuInfo), Mask = 0x12, Style = 0x80000000, Back = brush }; // MIM_BACKGROUND, MIM_STYLE; MNS_NOCHECK: room for ticks is made here
        SetMenuInfo(menu, look);
        int count = GetMenuItemCount(menu), first = items.Count;
        var letters = new char[512];
        for (uint i = 0; i < count; i++)
            fixed (char* text = letters)
            {
                var item = new MenuItem { Size = sizeof(MenuItem), Mask = 0x147, Text = (nint)text, Length = letters.Length }; // MIIM_STATE, ID, SUBMENU, STRING, FTYPE
                if (!GetMenuItemInfoW(menu, i, true, ref item)) continue;
                bool line = (item.Type & 0x800) != 0;
                items.Add(new(line ? "" : new string(text).Replace("&&", "&"), glyphs.GetValueOrDefault((menu, item.Id), ""), (item.State & 8) != 0, (item.State & 3) != 0, line, item.SubMenu != 0, false) { Menu = menu });
                string name = items[^1].Text;
                var spoken = (Spoken*)NativeMemory.Alloc((nuint)sizeof(Spoken));
                *spoken = new() { Signature = 0xAA0DF00D, Length = name.Length, Text = Marshal.StringToHGlobalUni(name), Index = items.Count };
                data.Add((nint)spoken);
                var drawn = new MenuItem { Size = sizeof(MenuItem), Mask = 0x120, Type = item.Type | 0x100, Data = (nint)spoken }; // MIIM_FTYPE, MIIM_DATA; MFT_OWNERDRAW
                SetMenuItemInfoW(menu, i, true, drawn);
                if (item.SubMenu != 0) Prepare(item.SubMenu, brush);
            }
        bool marks = items.Skip(first).Any(i => i.Menu == menu && (i.Ticked || i.Glyph != ""));
        for (int i = first; i < items.Count; i++) if (items[i].Menu == menu) items[i] = items[i] with { Marks = marks };
    }

    static byte Between(byte a, byte b, double part) => (byte)Math.Round(a + (b - a) * part);

    static int Px(double value) => (int)Math.Round(value * scale);

    // ---------- the window that opened the menu ----------

    static nint Owner(nint h, uint message, nint w, nint l)
    {
        switch (message)
        {
            case 0x2C when ((MeasureItem*)l)->Kind == 1 && Find(((MeasureItem*)l)->Data) is { } item: // WM_MEASUREITEM, ODT_MENU
                var size = (MeasureItem*)l;
                size->Height = Px(item.Line ? 9 : 32);
                size->Width = item.Line ? 1 : Px(14 + (item.Marks ? 28 : 0) + 22 + (item.Opens ? 22 : 0)) + TextImage.Width(item.Text, Px(13));
                return 1;
            case 0x2B when ((DrawItem*)l)->Kind == 1 && Find(((DrawItem*)l)->Data) is { } item: // WM_DRAWITEM
                Draw(*(DrawItem*)l, item);
                return 1;
            case 0x120: // WM_MENUCHAR: a letter goes to the next choice that starts with it, and takes it if it is the only one
                return Letter((char)(w & 0xFFFF), l);
        }
        return CallWindowProcW(ownerBefore, h, message, w, l);
    }

    static Item? Find(nint item) => data.Contains(item) ? items[((Spoken*)item)->Index - 1] : null;

    static nint Letter(char letter, nint menu)
    {
        int count = GetMenuItemCount(menu), at = -1;
        var found = new List<int>();
        List<Item> its = items.Where(i => i.Menu == menu).ToList();
        for (int i = 0; i < Math.Min(count, its.Count); i++)
        {
            if ((GetMenuState(menu, (uint)i, 0x400) & 0x80) != 0) at = i; // MF_BYPOSITION, MF_HILITE
            if (!its[i].Off && its[i].Text.StartsWith(letter.ToString(), StringComparison.CurrentCultureIgnoreCase)) found.Add(i);
        }
        if (found.Count == 0) return 0;
        int next = found.Where(i => i > at).DefaultIfEmpty(found[0]).First();
        return next | (found.Count == 1 ? 2 : 3) << 16; // MNC_EXECUTE, MNC_SELECT
    }

    // ---------- drawing ----------

    static void Draw(DrawItem draw, Item item)
    {
        int width = draw.Area.Right - draw.Area.Left, height = draw.Area.Bottom - draw.Area.Top;
        if (width <= 0 || height <= 0) return;
        bool mirrored = (GetLayout(draw.Dc) & 1) != 0; // Windows turns everything round, so letters are turned here first
        var picture = new Pixels(width, height, Back);
        Argb ink = theme.Label with { A = 255 };
        bool chosen = (draw.State & 1) != 0 && !item.Off;
        if (item.Line) picture.Plate(Px(12), height / 2, width - Px(24), Math.Max(1, Px(1)), 0, ink, 0.16);
        else
        {
            if (chosen) picture.Plate(Px(4), Px(1), width - Px(8), height - Px(2), Px(6), ink, 0.13);
            int x = Px(14);
            double strength = item.Off ? 0.42 : 1;
            string mark = item.Glyph != "" ? item.Glyph : item.Ticked ? "\uE73E" : "";
            if (mark != "") Put(mark, x, Px(18), Px(item.Glyph != "" ? 15 : 12), item.Ticked ? theme.ActiveIndicator : ink, Symbols);
            if (item.Marks) x += Px(28);
            Put(item.Text, x, 0, Px(13), ink, null);
            if (item.Glyph != "" && item.Ticked) Put("\uE73E", width - Px(26), Px(14), Px(11), theme.ActiveIndicator, Symbols);
            if (item.Opens) Put("\uE76C", width - Px(26), Px(14), Px(10), ink, Symbols);

            void Put(string text, int left, int room, int size, Argb colour, string? face)
            {
                IconImage image = TextImage.Draw(text, size, Math.Max(1, width - left - Px(6)), colour.R, colour.G, colour.B, face);
                picture.Image(image, room > 0 ? left + (room - image.Width) / 2 : left, (height - image.Height) / 2, strength, mirrored && !(face != null && item.Opens && text == "\uE76C"));
            }
        }
        picture.CopyTo(draw.Dc, draw.Area.Left, draw.Area.Top);
        ExcludeClipRect(draw.Dc, draw.Area.Left, draw.Area.Top, draw.Area.Right, draw.Area.Bottom); // or Windows would add its own arrow
    }

    const string Symbols = Core.Symbols.Font;

    /// <summary>A small opaque picture.</summary>
    sealed class Pixels
    {
        readonly int width, height;
        readonly byte[] data;

        public Pixels(int width, int height, Argb back)
        {
            (this.width, this.height, data) = (width, height, new byte[width * height * 4]);
            for (int i = 0; i < data.Length; i += 4) (data[i], data[i + 1], data[i + 2], data[i + 3]) = (back.B, back.G, back.R, 255);
        }

        void Mix(int x, int y, Argb colour, double part)
        {
            if (x < 0 || y < 0 || x >= width || y >= height || part <= 0) return;
            int i = (y * width + x) * 4;
            data[i] = Between(data[i], colour.B, part);
            data[i + 1] = Between(data[i + 1], colour.G, part);
            data[i + 2] = Between(data[i + 2], colour.R, part);
        }

        public void Plate(int left, int top, int w, int h, int radius, Argb colour, double part)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double dx = Math.Max(radius - x - 0.5, x + 0.5 - (w - radius)), dy = Math.Max(radius - y - 0.5, y + 0.5 - (h - radius));
                    double inside = dx > 0 && dy > 0 ? Math.Clamp(radius - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1) : 1;
                    Mix(left + x, top + y, colour, part * inside);
                }
        }

        public void Image(IconImage image, int left, int top, double strength, bool turned)
        {
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                {
                    int i = (y * image.Width + x) * 4, cover = image.Pixels[i + 3], at = left + (turned ? image.Width - 1 - x : x);
                    if (cover == 0) continue;
                    var colour = new Argb(255, (byte)(image.Pixels[i + 2] * 255 / cover), (byte)(image.Pixels[i + 1] * 255 / cover), (byte)(image.Pixels[i] * 255 / cover));
                    Mix(at, top + y, colour, cover / 255.0 * strength);
                }
        }

        public void CopyTo(nint dc, int x, int y)
        {
            nint bitmap = TextImage.Bitmap(width, height, out nint bits);
            if (bitmap == 0) return;
            Marshal.Copy(data, 0, bits, data.Length);
            nint from = Gdi.CreateCompatibleDC(dc), old = Gdi.SelectObject(from, bitmap);
            BitBlt(dc, x, y, width, height, from, 0, 0, 0xCC0020); // SRCCOPY
            Gdi.SelectObject(from, old);
            Gdi.DeleteDC(from);
            Gdi.DeleteObject(bitmap);
        }
    }

    // ---------- the menu's own window ----------

    static nint Created(int code, nint w, nint l)
    {
        if (code == 3 && !windows.ContainsKey(w)) // HCBT_CREATEWND
        {
            var name = new char[16];
            if (new string(name, 0, GetClassNameW(w, name, name.Length)) == "#32768")
            {
                windows[w] = SetWindowLongPtrW(w, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(menuProc));
            }
        }
        return CallNextHookEx(0, code, w, l);
    }

    static Argb Edge // of the window
    {
        get
        {
            Argb a = Back, b = theme.Label;
            return new(255, Between(a.R, b.R, 0.22), Between(a.G, b.G, 0.22), Between(a.B, b.B, 0.22));
        }
    }

    static nint MenuWindow(nint h, uint message, nint w, nint l)
    {
        if (!windows.TryGetValue(h, out nint before)) return DefWindowProcW(h, message, w, l);
        if (message is 0x18 or 0x47) // WM_SHOWWINDOW, WM_WINDOWPOSCHANGED: Windows forgets it earlier
        {
            Argb edge = Edge;
            DwmSetWindowAttribute(h, 33, 2, 4); // DWMWA_WINDOW_CORNER_PREFERENCE: round
            DwmSetWindowAttribute(h, 34, edge.R | edge.G << 8 | edge.B << 16, 4); // DWMWA_BORDER_COLOR
        }
        nint result = CallWindowProcW(before, h, message, w, l);
        if (message == 0x85) // WM_NCPAINT: Windows draws a frame in its own colors
        {
            nint dc = GetWindowDC(h);
            PaintFrame(h, dc);
            ReleaseDC(h, dc);
        }
        if (message == 0x317) PaintFrame(h, w); // WM_PRINT, while it fades in
        if (message == 0x82) { SetWindowLongPtrW(h, GWLP_WNDPROC, before); windows.Remove(h); } // WM_NCDESTROY
        return result;
    }

    static void PaintFrame(nint h, nint dc)
    {
        GetWindowRect(h, out RECT all);
        var origin = new POINT();
        ClientToScreen(h, ref origin);
        GetClientRect(h, out RECT client);
        int width = all.Right - all.Left, height = all.Bottom - all.Top, side = Math.Max(0, (width - client.Right) / 2), top = Math.Max(0, origin.Y - all.Top);
        Argb back = Back;
        nint brush = Gdi.CreateSolidBrush((uint)(back.R | back.G << 8 | back.B << 16));
        foreach (RECT part in new[]
        {
            new RECT { Right = width, Bottom = top }, new RECT { Top = top + client.Bottom, Right = width, Bottom = height },
            new RECT { Right = side, Bottom = height }, new RECT { Left = width - side, Right = width, Bottom = height },
        }) FillRect(dc, part, brush);
        Gdi.DeleteObject(brush);
    }

    // ---------- Windows ----------

    const int GWLP_WNDPROC = -4;
    delegate nint HookProc(int code, nint w, nint l);

    [StructLayout(LayoutKind.Sequential)] struct MenuItem { public int Size, Mask, Type, State, Id; public nint SubMenu, Checked, Unchecked, Data, Text; public int Length; public nint Bitmap; }
    /// <summary>MSAAMENUINFO: Windows tells screen readers the text of a menu that a program draws itself only if it finds it like this.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Spoken { public uint Signature; public int Length; public nint Text; public int Index; }
    [StructLayout(LayoutKind.Sequential)] struct MenuInfo { public int Size; public uint Mask, Style, Height; public nint Back; public uint Help; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] struct MeasureItem { public int Kind, Control, Id, Width, Height; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] struct DrawItem { public int Kind, Control, Id, Action, State; public nint Window, Dc; public RECT Area; public nint Data; }

    [DllImport("user32")] static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint h, nint rect);
    [DllImport("user32")] static extern bool SetMenuInfo(nint menu, in MenuInfo info);
    [DllImport("user32")] static extern int GetMenuItemCount(nint menu);
    [DllImport("user32")] static extern uint GetMenuState(nint menu, uint item, uint flags);
    [DllImport("user32")] static extern bool GetMenuItemInfoW(nint menu, uint item, bool byPosition, ref MenuItem info);
    [DllImport("user32")] static extern bool SetMenuItemInfoW(nint menu, uint item, bool byPosition, in MenuItem info);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint h, int index, nint value);
    [DllImport("user32")] static extern nint CallWindowProcW(nint proc, nint h, uint message, nint w, nint l);
    [DllImport("user32")] static extern nint SetWindowsHookExW(int kind, HookProc proc, nint module, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] static extern nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [DllImport("user32")] static extern nint GetWindowDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("user32")] static extern bool GetClientRect(nint h, out RECT r);
    [DllImport("user32")] static extern bool ClientToScreen(nint h, ref POINT p);
    [DllImport("user32")] static extern int FillRect(nint dc, in RECT r, nint brush);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("gdi32")] static extern int ExcludeClipRect(nint dc, int l, int t, int r, int b);
    [DllImport("gdi32")] static extern uint GetLayout(nint dc);
    [DllImport("gdi32")] static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how);
}
