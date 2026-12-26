using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The panel with all apps, or those of one folder. It exists only while it is open, and closes when another window is used.</summary>
sealed class LauncherWindow : IReadable
{
    const string ClassName = "OpalShell.Launcher";
    static readonly WndProc proc = Handle;
    static LauncherWindow? current; // there is never more than one
    static bool registered;

    readonly nint hwnd;
    readonly Theme theme;
    readonly Screen screen;
    readonly Func<InstalledApp, bool> isPinned;
    readonly DropTarget? drops;
    readonly nint cameFrom = GetForegroundWindow();
    LauncherLayout layout = LauncherLayout.Create(0, default, 1);
    LauncherRenderer? renderer;
    IReadOnlyList<InstalledApp> all = [];
    AppFolders folders = AppFolders.From(null);
    IReadOnlyList<LauncherItem> items = []; // those that are shown
    AppFolder? folder; // the open one
    string? naming; // what has been typed as its name, while it is being named
    Func<string, IReadOnlyList<InstalledApp>> find = _ => [];
    Func<string, IconImage?> picture = _ => null;
    string query = "", empty = "";
    char half; // the first part of a character that comes in two
    int selected = -1, scroll, wheel;
    POINT pointer; // where it was when the panel last changed under it
    LauncherItem? pressed; // the left button went down on it
    POINT pressedAt;
    InstalledApp? dragged; // during a drag from this panel
    LauncherItem? droppedOn;
    long scrolledAt; // when the drag last scrolled
    object? access;
    bool closed;

    public event Action<InstalledApp>? Chosen;
    /// <summary>To be pinned, or unpinned.</summary>
    public event Action<InstalledApp, bool>? PinChosen;
    public event Action<AppFolders>? FoldersChanged;
    public event Action? Closed;

    public LauncherWindow(Theme theme, Screen screen, Func<InstalledApp, bool> isPinned)
    {
        (this.theme, this.screen, this.isPinned) = (theme, screen, isPinned);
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
        try { drops = new DropTarget(hwnd, (_, at) => DragOver(at), (_, _) => droppedOn = selected >= 0 ? items[selected] : null, DragLeft, Log.Error); }
        catch (COMException ex) { Log.Error(ex); }
    }

    public double Scale => GetDpiForWindow(hwnd) / 96.0; // that of the screen it is on

    /// <summary>Shows the apps, also when it is open already and they have changed.</summary>
    /// <param name="find">The apps that fit what is typed.</param>
    /// <param name="picture">An app's icon, or null while it isn't loaded.</param>
    /// <param name="empty">Shown if there are no apps at all.</param>
    public void Show(IReadOnlyList<InstalledApp> all, AppFolders folders, Func<string, IReadOnlyList<InstalledApp>> find, Func<string, IconImage?> picture, string empty, bool animate)
    {
        (this.all, this.folders, this.find, this.picture, this.empty) = (all, folders, find, picture, empty);
        if (folder != null && AppFolders.Inside(folder, all).Count == 0) (folder, naming) = (null, null); // its apps are gone
        string? target = Focused;
        bool first = renderer == null;
        renderer?.Dispose();
        layout = LauncherLayout.Create(all.Count, screen.Work, Scale); // keeps its size in folders and while searching
        renderer = new LauncherRenderer(hwnd, theme, layout, picture);
        ShowField();
        Box work = screen.Work;
        SetWindowPos(hwnd, -1, work.X + (work.Width - layout.Width) / 2, work.Y + (work.Height - layout.Height) / 2, layout.Width, layout.Height, SWP_NOACTIVATE);
        List(target);
        if (!first) return;
        if (animate) renderer.FadeIn();
        ShowWindow(hwnd, 5); // SW_SHOW
        SetForegroundWindow(hwnd);
    }

    /// <summary>Shows the open folder, the apps that fit what is typed, or else everything.</summary>
    /// <param name="target">Goes to this one if it is among them, or else to the first.</param>
    void List(string? target)
    {
        string? before = Focused;
        items = folder != null ? AppFolders.Inside(folder, all).Select(a => new LauncherItem(a)).ToList()
            : query != "" ? find(query).Select(a => new LauncherItem(a)).ToList()
            : folders.Arrange(all);
        layout = layout with { Count = items.Count };
        renderer?.SetApps(layout, items, query == "" ? empty : "No apps match");
        (selected, scroll) = (-1, 0);
        GetCursorPos(out pointer);
        if (access != null) ScreenReader.ItemsChanged(access);
        Select(Math.Max(target == null ? 0 : Index(target), 0), false, told: before);
        if (items.Count == 0 && access != null) ScreenReader.Say(access, query == "" ? empty : "No apps match");
    }

    void Search(string text)
    {
        if (text == query) return;
        (query, folder) = (text, null);
        ShowField();
        List(null);
    }

    void ShowField()
    {
        if (folder == null) renderer?.ShowSearch(query); else renderer?.ShowFolder(naming ?? folder.Name, naming != null);
    }

    public void SetPicture(string app, IconImage image) => renderer?.SetPicture(app, image);

    /// <param name="back">Also go back to the window that was in use before.</param>
    public void Close(bool back)
    {
        if (closed) return;
        closed = true;
        Log.Guard(() => EndNaming(true)); // keeps what has been typed
        back &= GetForegroundWindow() == hwnd;
        renderer?.Dispose();
        if (current == this) current = null;
        drops?.Dispose();
        DestroyWindow(hwnd);
        if (back && cameFrom != 0) SetForegroundWindow(cameFrom);
        Closed?.Invoke();
    }

    // ---------- choosing ----------

    int Index(string target)
    {
        for (int i = 0; i < items.Count; i++) if (items[i].Target.Equals(target, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <param name="reveal">Scroll so that it is completely visible.</param>
    /// <param name="told">The app a screen reader is on already.</param>
    void Select(int index, bool animate, bool reveal = true, string? told = null)
    {
        if (index >= items.Count) index = -1;
        if (index >= 0 && reveal) ScrollTo(layout.Reveal(index, scroll), animate);
        if (index == selected) return;
        selected = index;
        renderer?.Select(index);
        if (index >= 0 && access != null && items[index].Target != told) ScreenReader.Focused(access, items[index].Target);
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
        if (index < 0 || index >= items.Count) return;
        if (items[index].Folder is { } f) OpenFolder(f); else Chosen?.Invoke(items[index].App!);
    }

    void Press(int x, int y)
    {
        if (folder != null && layout.Search.Contains(x, y))
        {
            if (layout.Symbol.Contains(x, y)) LeaveFolder(); else StartNaming(folder.Name);
            return;
        }
        EndNaming(true);
        pressed = layout.At(x, y, scroll) is >= 0 and var at ? items[at] : null;
        pressedAt = new POINT { X = x, Y = y };
        if (pressed != null) SetCapture(hwnd); // so a quick drag out of the panel is noticed
    }

    void Release(int x, int y)
    {
        if (pressed is not { } item) return;
        pressed = null;
        ReleaseCapture();
        if (layout.At(x, y, scroll) is >= 0 and var at && items[at].Target == item.Target) Choose(at);
    }

    // ---------- dragging ----------

    /// <summary>Drags the pressed app to the dock, onto another app or folder here, or anywhere else that takes one.</summary>
    void Drag()
    {
        InstalledApp? app = pressed!.App;
        pressed = null;
        ReleaseCapture();
        if (app == null) return; // folders stay where they are
        (dragged, droppedOn) = (app, null);
        try { AppDrag.Run(hwnd, app.Target, picture(app.Target)); }
        finally { dragged = null; }
        GetCursorPos(out pointer);
        if (closed || droppedOn is not { } on) return;
        if (on.Folder is { } f) AddTo(f, app); else MakeFolder(on.Target, app.Target);
    }

    /// <summary>Marks the app or folder under the pointer. Windows calls this all the time during a drag.</summary>
    DropKind DragOver(POINT at)
    {
        if (closed || dragged == null) return DropKind.None; // only from this panel
        ScreenToClient(hwnd, ref at);
        ScrollNearEdge(at.Y);
        int index = folder == null && query == "" ? layout.At(at.X, at.Y, scroll) : -1;
        if (index >= 0 && items[index].Target == dragged.Target) index = -1;
        Select(index, false, reveal: false);
        return index >= 0 ? DropKind.Pin : DropKind.None;
    }

    void DragLeft()
    {
        if (!closed && dragged != null) Select(Index(dragged.Target), false, reveal: false);
    }

    void ScrollNearEdge(int y)
    {
        double edge = 24 * layout.Scale;
        int way = y < layout.View.Y + edge ? -1 : y > layout.View.Bottom - edge ? 1 : 0;
        long now = Environment.TickCount64, passed = Math.Min(now - scrolledAt, 50);
        scrolledAt = now;
        if (way != 0) ScrollTo(scroll + way * (int)Math.Ceiling(passed * 0.6 * layout.Scale), false);
    }

    // ---------- folders ----------

    void OpenFolder(AppFolder open)
    {
        (folder, query) = (open, "");
        ShowField();
        List(null);
    }

    void LeaveFolder()
    {
        EndNaming(true);
        string? left = folder?.Target;
        folder = null;
        ShowField();
        List(left);
    }

    void Use(AppFolders changed)
    {
        folders = changed;
        FoldersChanged?.Invoke(changed);
    }

    /// <summary>Makes a folder and asks for its name.</summary>
    void MakeFolder(params string[] apps)
    {
        var (changed, made) = folders.Create(apps);
        Use(changed);
        OpenFolder(made);
        StartNaming("");
    }

    void AddTo(AppFolder to, InstalledApp app)
    {
        var (changed, into) = folders.Add(to, app.Target);
        Use(changed);
        List(query == "" ? into.Target : app.Target);
        Say($"Added to {into.Name}");
    }

    void TakeOut(InstalledApp app)
    {
        var (changed, left) = folders.Remove(app.Target);
        Use(changed);
        bool leave = folder != null && (left == null || AppFolders.Inside(left, all).Count == 0);
        if (folder != null) folder = leave ? null : left;
        ShowField();
        List(folder == null ? app.Target : null);
        Say("Removed from folder");
    }

    void Ungroup(LauncherItem item)
    {
        Use(folders.Ungroup(item.Folder!));
        List(item.Inside[0].Target);
        Say("Folder removed");
    }

    /// <summary>The open folder's name is typed from now on, starting with this text.</summary>
    void StartNaming(string text)
    {
        if (naming != null) return;
        naming = text;
        ShowField();
        Say("Type a name for the folder, then press Enter");
    }

    void EndNaming(bool save)
    {
        if (naming is not { } name || folder == null) return;
        naming = null;
        if (save)
        {
            (AppFolders changed, folder) = folders.Rename(folder, name);
            Use(changed);
        }
        if (closed) return;
        ShowField();
        Say(folder.Name);
    }

    void Say(string text)
    {
        if (access != null) ScreenReader.Say(access, text);
    }

    // ---------- menu and keyboard ----------

    /// <param name="keys">Opened from the keyboard, so it goes below the item instead of at the pointer.</param>
    void ShowMenu(int index, bool keys)
    {
        if (index < 0 || index >= items.Count || pressed != null) return;
        EndNaming(true);
        const int open = 1, pin = 2, rename = 3, ungroup = 4, newFolder = 5, takeOut = 6, firstFolder = 100;
        LauncherItem item = items[index]; // the list can change while the menu is open
        Select(index, false);
        GetCursorPos(out POINT at);
        if (keys && Bounds(index) is var b) at = new POINT { X = b.X + b.Width / 2, Y = b.Y + b.Height / 2 };
        nint menu = CreatePopupMenu();
        AppendMenuW(menu, 0, open, "Open");
        bool pinned = item.App != null && isPinned(item.App);
        List<AppFolder> others = [];
        if (item.App == null)
        {
            AppendMenuW(menu, 0, rename, "Rename");
            AppendMenuW(menu, 0, ungroup, "Ungroup");
        }
        else
        {
            AppendMenuW(menu, 0, pin, pinned ? "Unpin from Dock" : "Pin to Dock");
            if (folders.Of(item.Target) != null) AppendMenuW(menu, 0, takeOut, "Remove from folder");
            else
            {
                others = folders.Arrange(all).Select(i => i.Folder).OfType<AppFolder>().ToList();
                nint add = CreatePopupMenu(); // destroyed with the menu
                for (int i = 0; i < others.Count; i++) AppendMenuW(add, 0, firstFolder + i, others[i].Name.Replace("&", "&&"));
                if (others.Count > 0) AppendMenuW(add, 0x800, 0, ""); // separator
                AppendMenuW(add, 0, newFolder, "New folder");
                AppendMenuW(menu, 0x10, add, "Add to folder"); // 0x10: submenu
            }
        }
        int chosen = TrackPopupMenu(menu, 0x100, at.X, at.Y, 0, hwnd, 0); // return the choice
        DestroyMenu(menu);
        if (closed) return;
        GetCursorPos(out pointer);
        switch (chosen)
        {
            case open when item.Folder != null: OpenFolder(item.Folder); break;
            case open: Chosen?.Invoke(item.App!); break;
            case pin:
                PinChosen?.Invoke(item.App!, !pinned);
                Say(pinned ? "Unpinned from Dock" : "Pinned to Dock");
                break;
            case rename: Rename(item.Folder!); break;
            case ungroup: Ungroup(item); break;
            case newFolder: MakeFolder(item.Target); break;
            case takeOut: TakeOut(item.App!); break;
            case >= firstFolder: AddTo(others[chosen - firstFolder], item.App!); break;
        }
    }

    void Rename(AppFolder which)
    {
        OpenFolder(which);
        StartNaming(which.Name);
    }

    /// <returns>False if the key means nothing here.</returns>
    bool KeyPressed(int key)
    {
        if (naming != null)
        {
            if (key is 0x0D or 0x1B) { EndNaming(key == 0x0D); return true; } // Enter or Esc
            if (key is >= 0x23 and <= 0x25 or 0x27) return true; // End, Home, Left and Right: the cursor stays at the end
        }
        LauncherMove? move = key switch
        {
            0x25 => LauncherMove.Left, 0x26 => LauncherMove.Up, 0x27 => LauncherMove.Right, 0x28 => LauncherMove.Down,
            0x21 => LauncherMove.PageUp, 0x22 => LauncherMove.PageDown, 0x24 => LauncherMove.First, 0x23 => LauncherMove.Last,
            9 => GetKeyState(0x10) < 0 ? LauncherMove.Left : LauncherMove.Right, // Tab, or back with Shift
            _ => null,
        };
        if (move is { } m)
        {
            EndNaming(true);
            Select(selected < 0 ? layout.Move(0, LauncherMove.First) : layout.Move(selected, m), true);
            return true;
        }
        if (key == 0x1B) // Esc: one step back
        {
            if (folder != null) LeaveFolder(); else if (query != "") Search(""); else Close(true);
            return true;
        }
        if (key == 0x0D) { Choose(selected); return true; } // Enter
        if (key == 0x71 && naming == null && (folder ?? (selected >= 0 ? items[selected].Folder : null)) is { } f) { Rename(f); return true; } // F2
        return false;
    }

    /// <summary>A letter for the folder's name while that is being typed, or else for the search.</summary>
    void Typed(char letter)
    {
        char first = half;
        half = '\0';
        string text = naming ?? query;
        if (letter == '\b' && text != "") Type(text[..^(text.Length > 1 && char.IsSurrogatePair(text, text.Length - 2) ? 2 : 1)]);
        else if (letter == '\x7F') Type(text.TrimEnd() is var rest && rest.LastIndexOf(' ') is >= 0 and var end ? rest[..(end + 1)] : ""); // Ctrl+Backspace: a word
        else if (char.IsControl(letter) || letter == ' ' && text == "" || text.Length >= (naming != null ? AppFolders.LongestName : 100)) return;
        else if (char.IsHighSurrogate(letter)) half = letter;
        else if (!char.IsLowSurrogate(letter)) Type(text + letter);
        else if (first != '\0') Type(text + first + letter);

        void Type(string now)
        {
            if (naming == null) { Search(now); return; }
            naming = now;
            ShowField();
        }
    }

    void PointerMoved(int x, int y)
    {
        if (pressed != null)
        {
            if (Math.Max(Math.Abs(x - pressedAt.X), Math.Abs(y - pressedAt.Y)) > 6 * layout.Scale) Drag();
            return;
        }
        GetCursorPos(out POINT now);
        if ((now.X, now.Y) == (pointer.X, pointer.Y)) return; // the apps moved, not the pointer
        if (layout.At(x, y, scroll) is >= 0 and var at) Select(at, false, reveal: false);
    }

    // ---------- screen readers ----------

    nint IReadable.Handle => hwnd;
    const string Caption = "OpalShell Apps";
    public string Title => folder != null ? $"{Caption}, folder {folder.Name}" : query == "" ? $"{Caption}, type to search" : $"{Caption}, {items.Count} for {query}";
    public IReadOnlyList<string> Targets => items.Select(i => i.Target).ToList();
    public string? Focused => selected >= 0 ? items[selected].Target : null;
    public string Describe(string target) => Index(target) is not (>= 0 and var i) ? "" : items[i].Folder == null ? items[i].Name : $"{items[i].Name}, folder, {items[i].Inside.Count} {(items[i].Inside.Count == 1 ? "app" : "apps")}";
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
            case WM_LBUTTONDOWN: Press(x, y); return 0;
            case WM_LBUTTONUP: Release(x, y); return 0;
            case WM_CAPTURECHANGED: pressed = null; return 0; // something else took the pointer
            case WM_RBUTTONUP: ShowMenu(layout.At(x, y, scroll), keys: false); return 0;
            case WM_CONTEXTMENU: ShowMenu(selected, keys: true); return 0; // the menu key, or Shift+F10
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
