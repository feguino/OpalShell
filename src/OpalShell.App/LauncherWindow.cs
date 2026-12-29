using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The panel with the pinned apps, all apps, or those of one folder. It exists only while it is open, and closes when another window is used.</summary>
sealed class LauncherWindow : IReadable
{
    const string ClassName = "OpalShell.Launcher";
    static readonly WndProc proc = Handle;
    static LauncherWindow? current; // there is never more than one
    static bool registered;

    readonly nint hwnd;
    readonly Theme theme;
    readonly Screen screen;
    readonly LauncherLook look;
    readonly Func<InstalledApp, bool> isPinned;
    readonly DropTarget? drops;
    readonly nint cameFrom = GetForegroundWindow();
    LauncherLayout layout = LauncherLayout.Create(0, default, 1);
    LauncherRenderer? renderer;
    IReadOnlyList<InstalledApp> all = [];
    LauncherPins pins = LauncherPins.From(null);
    bool? showAll; // instead of what is pinned; null until the apps are known
    IReadOnlyList<LauncherItem> items = []; // those that are shown
    LauncherPin? folder; // the open one
    string? naming; // what has been typed as its name, while it is being named
    Func<string, IReadOnlyList<InstalledApp>> find = _ => [];
    Func<string, IconImage?> picture = _ => null;
    string query = "", empty = "";
    char half; // the first part of a character that comes in two
    int selected = -1, scroll, wheel;
    LauncherButton? button; // the keyboard is on it, instead of on an item
    POINT pointer; // where it was when the panel last changed under it
    LauncherItem? pressed; // the left button went down on it
    POINT pressedAt;
    LauncherButton? pressedButton;
    LauncherItem? dragged; // during a drag from this panel
    bool moving; // that is a folder, which this window drags by itself
    LauncherPlace? place; // where it would go
    bool dropped;
    long scrolledAt; // when the drag last scrolled
    object? access;
    bool closed;

    public event Action<InstalledApp>? Chosen;
    public event Action<InstalledApp>? AdministratorChosen;
    /// <summary>To be shown where it is on the disk.</summary>
    public event Action<InstalledApp>? FolderChosen;
    /// <summary>To be pinned, or unpinned.</summary>
    public event Action<InstalledApp, bool>? PinChosen;
    public event Action<LauncherPins>? PinsChanged;
    /// <summary>Account, Settings or Folder.</summary>
    public event Action<LauncherButton>? Pushed;
    public event Action<PowerAction>? PowerChosen;
    public event Action? Closed;

    public LauncherWindow(Theme theme, Screen screen, LauncherLook look, Func<InstalledApp, bool> isPinned)
    {
        (this.theme, this.screen, this.look, this.isPinned) = (theme, screen, look, isPinned);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        current = this;
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell", WS_POPUP, screen.Work.X, screen.Work.Y, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        try { drops = new DropTarget(hwnd, (_, at) => DragOver(at), (_, _) => dropped = true, DragLeft, Log.Error); }
        catch (COMException ex) { Log.Error(ex); }
    }

    public double Scale => GetDpiForWindow(hwnd) / 96.0; // that of the screen it is on

    /// <summary>Shows the apps, also when it is open already and they have changed.</summary>
    /// <param name="find">The apps that fit what is typed.</param>
    /// <param name="picture">An app's icon, or null while it isn't loaded.</param>
    /// <param name="empty">Shown if there are no apps at all.</param>
    /// <param name="user">The user's name, and what "picture" knows their picture by or "".</param>
    public void Show(IReadOnlyList<InstalledApp> all, LauncherPins pins, (string Name, string Picture) user, Func<string, IReadOnlyList<InstalledApp>> find, Func<string, IconImage?> picture, string empty, bool animate)
    {
        (this.all, this.pins, this.find, this.picture, this.empty) = (all, pins, find, picture, empty);
        if (all.Count > 0) showAll ??= pins.Arrange(all).Count == 0;
        if (folder != null && LauncherPins.Inside(folder, all).Count == 0) (folder, naming) = (null, null); // its apps are gone
        string? target = selected >= 0 ? items[selected].Target : null;
        bool first = renderer == null;
        renderer?.Dispose();
        layout = LauncherLayout.Create(all.Count, screen.Work, Scale, look) with { Mirrored = Words.RightToLeft }; // keeps its size in folders and while searching
        int longest = new[] { "launcher.all", "launcher.pinned" }.Max(n => TextImage.Width(Words.Of(n), (int)Math.Round(14 * Scale)));
        layout = layout with { ToggleWidth = Math.Clamp(longest + (int)(48 * Scale), layout.ToggleWidth, Math.Max(layout.ToggleWidth, layout.Width / 2)) };
        renderer = new LauncherRenderer(hwnd, theme, layout, picture);
        layout = layout with { AccountWidth = renderer.ShowAccount(user.Name, user.Picture) };
        ShowField();
        Box work = screen.Work;
        SetWindowPos(hwnd, -1, work.X + (work.Width - layout.Width) / 2, work.Y + (work.Height - layout.Height) / 2, layout.Width, layout.Height, SWP_NOACTIVATE);
        List(target);
        if (!first) return;
        if (animate) renderer.FadeIn();
        ShowWindow(hwnd, 5); // SW_SHOW
        SetForegroundWindow(hwnd);
    }

    /// <summary>The pinned apps are showing, and can be arranged.</summary>
    bool Arranging => showAll == false && query == "" && folder == null;

    /// <summary>Shows the open folder, the apps that fit what is typed, all apps, or what is pinned.</summary>
    /// <param name="target">Goes to this one if it is among them, or else to the first.</param>
    /// <param name="stay">Scroll no further than needed from where it is.</param>
    void List(string? target, bool stay = false)
    {
        int was = scroll;
        string? before = Focused;
        items = folder != null ? LauncherPins.Inside(folder, all).Select(a => new LauncherItem(a)).ToList()
            : query != "" ? find(query).Select(a => new LauncherItem(a)).ToList()
            : showAll == false ? pins.Arrange(all)
            : all.Select(a => new LauncherItem(a)).ToList();
        string message = query != "" ? Words.Of("launcher.noMatch") : showAll == false ? Words.Of("launcher.nothingPinned") : empty;
        layout = layout with { Count = items.Count, Names = look.Names || folder == null && (query != "" || showAll != false) };
        renderer?.SetApps(layout, items, message);
        renderer?.ShowToggle(back: !(Arranging || showAll == null));
        (selected, scroll) = (-1, 0);
        FocusOn(null);
        if (stay) ScrollTo(was, false);
        GetCursorPos(out pointer);
        if (access != null) ScreenReader.ItemsChanged(access);
        Select(Math.Max(target == null ? 0 : Index(target), 0), false, told: before);
        if (items.Count == 0 && access != null) ScreenReader.Say(access, message);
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
        if (folder == null) renderer?.ShowSearch(query); else renderer?.ShowFolder(naming ?? folder.Name!, naming != null);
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
        if (index >= 0) FocusOn(null);
        if (index >= 0 && reveal) ScrollTo(layout.Reveal(index, scroll), animate);
        if (index == selected) return;
        selected = index;
        renderer?.Select(index);
        if (button == null) renderer?.Focus(null, Hint);
        if (index >= 0 && access != null && items[index].Target != told) ScreenReader.Focused(access, items[index].Target);
    }

    /// <summary>Moves to a button, or back to the items.</summary>
    void FocusOn(LauncherButton? to)
    {
        if (to == button) return;
        button = to;
        renderer?.Focus(to, Hint);
        if (access == null) return;
        if (Focused is { } target) ScreenReader.Focused(access, target);
    }

    /// <summary>Names what the keyboard or pointer is on, if that has no text of its own.</summary>
    string Hint => button is LauncherButton.Settings or LauncherButton.Folder or LauncherButton.Power ? ButtonName(button.Value)
        : button == null && !layout.Names && selected >= 0 ? items[selected].Name : "";

    string ButtonName(LauncherButton which) => which switch
    {
        LauncherButton.All => Words.Of(Arranging || showAll == null ? "launcher.allApps" : "launcher.pinnedApps"),
        LauncherButton.Account => Words.Of("launcher.account"),
        LauncherButton.Settings => Words.Of("launcher.settings"),
        LauncherButton.Folder => Words.Of("launcher.userFolder"),
        _ => Words.Of("launcher.power"),
    };

    void Push(LauncherButton which)
    {
        EndNaming(true);
        switch (which)
        {
            case LauncherButton.All:
                showAll = Arranging || showAll == null;
                (folder, query) = (null, "");
                ShowField();
                List(null);
                break;
            case LauncherButton.Power: ShowPower(); break;
            default: Pushed?.Invoke(which); break;
        }
    }

    public static string PowerName(PowerAction action) => action switch
    {
        PowerAction.Lock => Words.Of("power.lock"), PowerAction.SignOut => Words.Of("power.signOut"), PowerAction.Sleep => Words.Of("power.sleep"),
        PowerAction.Hibernate => Words.Of("power.hibernate"), PowerAction.Restart => Words.Of("power.restart"), _ => Words.Of("power.shutDown"),
    };

    void ShowPower()
    {
        if (Menus.IsOpen) return;
        FocusOn(LauncherButton.Power);
        nint menu = CreatePopupMenu();
        foreach (PowerAction action in Power.Available())
        {
            string glyph = action switch
            {
                PowerAction.Lock => "\uE72E", PowerAction.SignOut => "\uF3B1", PowerAction.Sleep => "\uE708",
                PowerAction.Hibernate => "\uE74E", PowerAction.Restart => "\uE72C", _ => "\uE7E8",
            };
            if (action is PowerAction.Sleep or PowerAction.Restart) AppendMenuW(menu, 0x800, 0, ""); // separator
            AppendMenuW(menu, 0, 1 + (int)action, PowerName(action));
            Menus.Glyph(menu, 1 + (int)action, glyph);
        }
        Box at = OnScreen(layout.Button(LauncherButton.Power));
        int chosen = Menus.Show(menu, 0x20 | 8, layout.Mirrored ? at.X : at.Right, at.Y - (int)(4 * layout.Scale), hwnd); // above, and away from the corner
        DestroyMenu(menu);
        if (closed) return;
        GetCursorPos(out pointer);
        if (chosen > 0) PowerChosen?.Invoke((PowerAction)(chosen - 1));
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
            StartNaming(folder.Name!);
            return;
        }
        EndNaming(true);
        if (layout.ButtonAt(x, y) is { } b) { pressedButton = b; return; }
        pressed = layout.At(x, y, scroll) is >= 0 and var at ? items[at] : null;
        pressedAt = new POINT { X = x, Y = y };
        if (pressed != null) SetCapture(hwnd); // so a quick drag out of the panel is noticed
    }

    void Release(int x, int y)
    {
        if (moving) { StopMoving(true); return; }
        LauncherButton? pushed = pressedButton;
        pressedButton = null;
        if (pushed is { } b && layout.ButtonAt(x, y) == b) { Push(b); return; }
        if (pressed is not { } item) return;
        pressed = null;
        ReleaseCapture();
        if (layout.At(x, y, scroll) is >= 0 and var at && items[at].Target == item.Target) Choose(at);
    }

    // ---------- dragging ----------

    /// <summary>Drags the pressed item to another place here. Apps also go to the dock, or anywhere else that takes one.</summary>
    void Drag()
    {
        LauncherItem item = pressed!;
        pressed = null;
        if (item.App == null)
        {
            if (!Arranging) return;
            (dragged, moving) = (item, true); // Windows has nothing to drag for a folder, so the pointer stays captured
            SetTimer(hwnd, MoveTimer, 15, 0); // for scrolling at the edges
            return;
        }
        ReleaseCapture();
        (dragged, dropped, place) = (item, false, null);
        try { AppDrag.Run(hwnd, item.Target, picture(item.Target)); }
        finally { dragged = null; }
        GetCursorPos(out pointer);
        if (!closed && dropped && place is { } to) Put(item, to);
    }

    const int MoveTimer = 1;

    void StopMoving(bool drop)
    {
        LauncherItem item = dragged!;
        (dragged, moving) = (null, false); // first: letting go of the pointer leads here again
        KillTimer(hwnd, MoveTimer);
        ReleaseCapture();
        renderer?.ShowPlace(null);
        GetCursorPos(out pointer);
        if (drop && place is { } to) Put(item, to);
    }

    void Put(LauncherItem item, LauncherPlace to)
    {
        if (!Arranging || to.Index > items.Count) return; // the list has changed meanwhile
        if (to.Into && to.Index < items.Count)
        {
            if (items[to.Index].Folder is { } f) AddTo(f, item.App!); else MakeFolder(items[to.Index].Target, item.Target);
        }
        else MoveBefore(item.Target, to.Index);
    }

    /// <param name="index">The item it goes in front of, or the end of the list.</param>
    void MoveBefore(string target, int index)
    {
        Use(pins.Move(target, index < items.Count ? items[index].Target : null));
        List(target, stay: true);
        Say(Words.Of("launcher.said.moved"));
    }

    /// <summary>Shows where the dragged item would go. Windows calls this all the time during a drag.</summary>
    DropKind DragOver(POINT at)
    {
        if (closed || dragged == null) return DropKind.None; // only from this panel
        ScreenToClient(hwnd, ref at);
        ScrollNearEdge(at.Y);
        place = Arranging ? layout.Place(at.X, at.Y, scroll, mayGroup: dragged.App != null) : null;
        if (place is { Into: true } p && items[p.Index].Target == dragged.Target) place = null;
        renderer?.ShowPlace(place);
        Select(place is { Into: true } into ? into.Index : Index(dragged.Target), false, reveal: false);
        return place != null ? DropKind.Pin : DropKind.None;
    }

    void DragLeft()
    {
        if (closed || dragged == null) return;
        renderer?.ShowPlace(null);
        Select(Index(dragged.Target), false, reveal: false);
        if (!dropped) place = null;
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

    void OpenFolder(LauncherPin open)
    {
        (folder, query, showAll) = (open, "", false);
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

    void Use(LauncherPins changed)
    {
        pins = changed;
        PinsChanged?.Invoke(changed);
    }

    /// <summary>Makes a folder and asks for its name.</summary>
    void MakeFolder(params string[] apps)
    {
        var (changed, made) = pins.CreateFolder(apps);
        Use(changed);
        OpenFolder(made);
        StartNaming("");
    }

    void AddTo(LauncherPin to, InstalledApp app)
    {
        var (changed, into) = pins.Add(to, app.Target);
        Use(changed);
        List(Arranging ? into.Target : app.Target, stay: true);
        Say(Words.Of("launcher.said.added", into.Name));
    }

    /// <summary>Pins or unpins an app, or takes it out of its folder.</summary>
    void Change(InstalledApp app, LauncherPins changed, string said)
    {
        LauncherPin? left = folder?.Apps.Where(a => a != app.Target).Select(changed.FolderOf).FirstOrDefault(f => f != null);
        Use(changed);
        int at = selected;
        if (folder != null) folder = left != null && LauncherPins.Inside(left, all).Count > 0 ? left : null;
        ShowField();
        List(app.Target, stay: true);
        if (Index(app.Target) < 0 && items.Count > 0) Select(Math.Clamp(at, 0, items.Count - 1), false);
        Say(said);
    }

    void Ungroup(LauncherItem item)
    {
        Use(pins.Ungroup(item.Folder!));
        List(item.Inside[0].Target, stay: true);
        Say(Words.Of("launcher.said.ungrouped"));
    }

    /// <summary>The open folder's name is typed from now on, starting with this text.</summary>
    void StartNaming(string text)
    {
        if (naming != null) return;
        naming = text;
        ShowField();
        Say(Words.Of("launcher.said.naming"));
    }

    void EndNaming(bool save)
    {
        if (naming is not { } name || folder == null) return;
        naming = null;
        if (save)
        {
            (LauncherPins changed, folder) = pins.Rename(folder, name);
            Use(changed);
        }
        if (closed) return;
        ShowField();
        Say(folder.Name!);
    }

    void Say(string text)
    {
        if (access != null) ScreenReader.Say(access, text);
    }

    // ---------- menu and keyboard ----------

    /// <param name="keys">Opened from the keyboard, so it goes below the item instead of at the pointer.</param>
    void ShowMenu(int index, bool keys)
    {
        if (index < 0 || index >= items.Count || pressed != null || moving || Menus.IsOpen) return;
        EndNaming(true);
        const int open = 1, pin = 2, rename = 3, ungroup = 4, newFolder = 5, takeOut = 6, keep = 7, administrator = 8, location = 9, firstFolder = 100;
        LauncherItem item = items[index]; // the list can change while the menu is open
        Select(index, false);
        GetCursorPos(out POINT at);
        if (keys && Bounds(index) is var b) at = new POINT { X = b.X + b.Width / 2, Y = b.Y + b.Height / 2 };
        nint menu = CreatePopupMenu();
        AppendMenuW(menu, 0, open, Words.Of(item.App == null ? "launcher.menu.open" : "launcher.menu.run"));
        bool pinned = item.App != null && isPinned(item.App);
        bool kept = pins.Has(item.Target);
        List<LauncherPin> others = [];
        if (item.App == null)
        {
            AppendMenuW(menu, 0, rename, Words.Of("launcher.menu.rename"));
            AppendMenuW(menu, 0, ungroup, Words.Of("launcher.menu.ungroup"));
        }
        else
        {
            if (item.App.Elevates) AppendMenuW(menu, 0, administrator, Words.Of("launcher.menu.administrator"));
            if (item.App.File != null) AppendMenuW(menu, 0, location, Words.Of("launcher.menu.location"));
            AppendMenuW(menu, 0x800, 0, ""); // separator
            AppendMenuW(menu, 0, pin, Words.Of(pinned ? "menu.unpin" : "menu.pin"));
            AppendMenuW(menu, 0, keep, Words.Of(kept ? "launcher.menu.unpin" : "launcher.menu.pin"));
            if (pins.FolderOf(item.Target) != null) AppendMenuW(menu, 0, takeOut, Words.Of("launcher.menu.takeOut"));
            else
            {
                others = pins.Arrange(all).Select(i => i.Folder).OfType<LauncherPin>().ToList();
                nint add = CreatePopupMenu(); // destroyed with the menu
                for (int i = 0; i < others.Count; i++) AppendMenuW(add, 0, firstFolder + i, others[i].Name!.Replace("&", "&&"));
                if (others.Count > 0) AppendMenuW(add, 0x800, 0, ""); // separator
                AppendMenuW(add, 0, newFolder, LauncherPins.NewName);
                AppendMenuW(menu, 0x10, add, Words.Of("launcher.menu.addTo")); // 0x10: submenu
            }
        }
        int chosen = Menus.Show(menu, 0, at.X, at.Y, hwnd);
        DestroyMenu(menu);
        if (closed) return;
        GetCursorPos(out pointer);
        switch (chosen)
        {
            case open when item.Folder != null: OpenFolder(item.Folder); break;
            case open: Chosen?.Invoke(item.App!); break;
            case administrator: AdministratorChosen?.Invoke(item.App!); break;
            case location: FolderChosen?.Invoke(item.App!); break;
            case pin:
                PinChosen?.Invoke(item.App!, !pinned);
                Say(Words.Of(pinned ? "launcher.said.unpinnedDock" : "launcher.said.pinnedDock"));
                break;
            case rename: Rename(item.Folder!); break;
            case ungroup: Ungroup(item); break;
            case newFolder: MakeFolder(item.Target); break;
            case takeOut: Change(item.App!, pins.TakeOut(item.Target), Words.Of("launcher.said.takenOut")); break;
            case keep: Change(item.App!, kept ? pins.Unpin(item.Target) : pins.Pin(item.Target), Words.Of(kept ? "launcher.said.unpinned" : "launcher.said.pinned")); break;
            case >= firstFolder: AddTo(others[chosen - firstFolder], item.App!); break;
        }
    }

    void Rename(LauncherPin which)
    {
        OpenFolder(which);
        StartNaming(which.Name!);
    }

    /// <returns>False if the key means nothing here.</returns>
    bool KeyPressed(int key)
    {
        if (naming != null)
        {
            if (key is 0x0D or 0x1B) { EndNaming(key == 0x0D); return true; } // Enter or Esc
            if (key is >= 0x23 and <= 0x25 or 0x27) return true; // End, Home, Left and Right: the cursor stays at the end
        }
        if (moving) { if (key == 0x1B) StopMoving(false); return true; } // Esc
        if (key == 9) { EndNaming(true); NextPart(back: GetKeyState(0x10) < 0); return true; } // Tab, or back with Shift
        if (layout.Mirrored && key is 0x25 or 0x27) key = 0x4C - key; // the first item is at the right
        if (button is { } b)
        {
            if (key is 0x0D or 0x20) { Push(b); return true; } // Enter or Space
            if (key is 0x25 or 0x27 && b != LauncherButton.All) // Left and Right
            {
                FocusOn((LauncherButton)Math.Clamp((int)b + (key == 0x25 ? -1 : 1), (int)LauncherButton.Account, (int)LauncherButton.Power));
                return true;
            }
            if (key == (b == LauncherButton.All ? 0x28 : 0x26)) { Select(Math.Max(selected, 0), false); return true; } // Down or Up: to the items
            if (key is >= 0x21 and <= 0x28) return true;
        }
        if (key is 0x25 or 0x27 && GetKeyState(0x11) < 0 && Arranging && selected >= 0) // Ctrl+Left and Ctrl+Right
        {
            int to = key == 0x25 ? selected - 1 : selected + 2;
            if (to >= 0 && to <= items.Count) MoveBefore(items[selected].Target, to);
            return true;
        }
        LauncherMove? move = key switch
        {
            0x25 => LauncherMove.Left, 0x26 => LauncherMove.Up, 0x27 => LauncherMove.Right, 0x28 => LauncherMove.Down,
            0x21 => LauncherMove.PageUp, 0x22 => LauncherMove.PageDown, 0x24 => LauncherMove.First, 0x23 => LauncherMove.Last,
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

    /// <summary>Goes from the items to the bar at the bottom, then to the button at the top.</summary>
    void NextPart(bool back)
    {
        LauncherButton? next = button switch
        {
            null => back ? LauncherButton.All : LauncherButton.Account,
            LauncherButton.All => back ? LauncherButton.Power : null,
            _ => back ? null : LauncherButton.All,
        };
        if (next == null && items.Count == 0) next = back ? LauncherButton.All : LauncherButton.Account;
        if (next == null) Select(Math.Max(selected, 0), false); else FocusOn(next);
    }

    /// <summary>A letter for the folder's name while that is being typed, or else for the search.</summary>
    void Typed(char letter)
    {
        char first = half;
        half = '\0';
        if (letter == ' ' && button != null) return; // it has pushed the button
        string text = naming ?? query;
        if (letter == '\b' && text != "") Type(text[..^(text.Length > 1 && char.IsSurrogatePair(text, text.Length - 2) ? 2 : 1)]);
        else if (letter == '\x7F') Type(text.TrimEnd() is var rest && rest.LastIndexOf(' ') is >= 0 and var end ? rest[..(end + 1)] : ""); // Ctrl+Backspace: a word
        else if (char.IsControl(letter) || letter == ' ' && text == "" || text.Length >= (naming != null ? LauncherPins.LongestName : 100)) return;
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
        if (moving) { FollowPointer(); return; }
        if (pressed != null)
        {
            if (Math.Max(Math.Abs(x - pressedAt.X), Math.Abs(y - pressedAt.Y)) > 6 * layout.Scale) Drag();
            return;
        }
        GetCursorPos(out POINT now);
        if ((now.X, now.Y) == (pointer.X, pointer.Y)) return; // the apps moved, not the pointer
        if (layout.At(x, y, scroll) is >= 0 and var at) Select(at, false, reveal: false);
        else if (layout.ButtonAt(x, y) is { } b) FocusOn(b);
    }

    void FollowPointer()
    {
        if (!moving) return;
        GetCursorPos(out POINT at);
        DragOver(at);
    }

    // ---------- screen readers ----------

    nint IReadable.Handle => hwnd;
    public string Title => folder != null ? Words.Of("launcher.title.folder", folder.Name) : query != "" ? Words.Of("launcher.title.found", items.Count, query) : Words.Of(showAll == false ? "launcher.title.pinned" : "launcher.title.all");
    public IReadOnlyList<string> Targets => [.. items.Select(i => i.Target), .. Enum.GetValues<LauncherButton>().Select(ButtonTarget)];
    const string ButtonPrefix = @"opalshell:button\";
    static string ButtonTarget(LauncherButton which) => ButtonPrefix + which;
    static LauncherButton? ButtonOf(string target) => target.StartsWith(ButtonPrefix, StringComparison.Ordinal) ? Enum.Parse<LauncherButton>(target[ButtonPrefix.Length..]) : null;
    public string? Focused => button is { } b ? ButtonTarget(b) : selected >= 0 ? items[selected].Target : null;
    public string Describe(string target) => ButtonOf(target) is { } b ? ButtonName(b) : Index(target) is not (>= 0 and var i) ? "" : items[i].Folder == null ? items[i].Name : items[i].Inside.Count == 1 ? Words.Of("launcher.folder.one", items[i].Name) : Words.Of("launcher.folder.many", items[i].Name, items[i].Inside.Count);
    public Box Bounds(int index)
    {
        if (index >= items.Count) return OnScreen(layout.Button((LauncherButton)(index - items.Count)));
        Box cell = layout.Cell(index), view = layout.View;
        return OnScreen(cell with { X = view.X + cell.X, Y = view.Y + cell.Y - scroll });
    }
    Box OnScreen(Box box)
    {
        GetWindowRect(hwnd, out RECT at);
        return box with { X = at.Left + box.X, Y = at.Top + box.Y };
    }
    public void UseKeys(string? target = null)
    {
        SetForegroundWindow(hwnd);
        if (target == null) return;
        if (ButtonOf(target) is { } b) FocusOn(b); else Select(Index(target), true);
    }
    public void OpenSoon(string target) => DispatcherQueue.GetForCurrentThread().TryEnqueue(() => Log.Guard(() => { if (closed) return; if (ButtonOf(target) is { } b) Push(b); else Choose(Index(target)); }));

    // ---------- window ----------

    nint Receive(uint message, nint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        switch (message)
        {
            case WM_MOUSEMOVE: PointerMoved(x, y); return 0;
            case WM_LBUTTONDOWN: Press(x, y); return 0;
            case WM_LBUTTONUP: Release(x, y); return 0;
            case WM_CAPTURECHANGED: pressed = null; if (moving) StopMoving(false); return 0; // something else took the pointer
            case WM_RBUTTONUP: ShowMenu(layout.At(x, y, scroll), keys: false); return 0;
            case WM_TIMER when w == MoveTimer: FollowPointer(); return 0;
            case WM_CONTEXTMENU: if (button == null) ShowMenu(selected, keys: true); return 0; // the menu key, or Shift+F10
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
