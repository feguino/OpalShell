using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;
using Launcher = OpalShell.Platform.Launcher; // Windows.System has one too

namespace OpalShell.App;

/// <summary>The dock's window: input, placement and keeping the items up to date. Everything here runs on the UI thread.</summary>
sealed class DockWindow : IDisposable
{
    public const string ClassName = "OpalShell.Dock";
    /// <summary>Sent by the Settings window after it changes the settings file.</summary>
    public const uint SettingsChanged = WM_APP + 2;
    /// <summary>A slider is moving in the Settings window: a Adjustable, and its value in thousandths. Not saved yet.</summary>
    public const uint TryOut = WM_APP + 3;
    /// <summary>The process that would bring the Windows taskbar back is watching. Its ID comes along.</summary>
    public const uint GuardReady = WM_APP + 5;
    /// <summary>Stop hiding the Windows taskbar.</summary>
    public const uint ShowTaskbar = WM_APP + 6;
    const uint WM_APPBAR = WM_APP + 1, BinChanged = WM_APP + 4;
    const nint CoverTimer = 1, RestTimer = 2, PreviewTimer = 3, ShowOffTimer = 4, BinTimer = 5, HideTimer = 6, RevealTimer = 7;

    static readonly WndProc proc = Route; // one for all docks
    static readonly Dictionary<nint, DockWindow> open = [];
    static bool registered;
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly DockGroup docks;
    ShellWorker shell => docks.Shell;
    readonly Preferences preferences;
    readonly DockModel model;
    readonly DockRenderer renderer;
    readonly DropTarget? drops;
    RecycleBin.Watcher? binWatcher;
    bool binWatched; // only while the Recycle Bin is pinned
    bool binEmpty;
    readonly nint hwnd;
    public nint Handle => hwnd;
    readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    DockGeometry geometry;
    RECT placed;
    readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<(string Pin, string App)> compared = []; // so each pair is looked into once
    PreviewWindow? preview;
    Dictionary<string, Badge> badges = [];
    readonly IconSet icons;
    IconStyle iconStyle;
    string? pressed, hovered;
    POINT pressedAt;
    nint fullScreen; // the last window that filled this screen
    bool tucked, approaching, menuOpen; // hidden at the edge; the pointer is at the edge
    bool dragging, dropping, hovering, trying, showingOff, disposed;

    /// <summary>The screen it is on.</summary>
    public Screen Screen { get; private set; }
    Theme theme => docks.Theme;

    /// <summary>What the loaded icons were made for. When it changes, they are all loaded again.</summary>
    readonly record struct IconStyle(int Pixels, bool UseSet, bool Dark);

    public DockWindow(DockGroup docks, Preferences preferences, IconSet icons, Screen screen)
    {
        (this.docks, Screen) = (docks, screen);
        this.icons = icons;
        this.preferences = preferences;
        model = new DockModel(preferences.Pins);
        geometry = DockGeometry.Create(theme, 0, 0, 1);
        nint instance = GetModuleHandleW(null);
        if (!registered)
        {
            var cls = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = proc, Instance = instance, Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassExW(cls) == 0) throw new Win32Exception();
            registered = true;
        }
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell Dock", WS_POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        open[hwnd] = this;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        renderer = new DockRenderer(hwnd, theme);
        RegisterAppBar();
        model.Update([], 0);
        Arrange();
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        try { drops = new DropTarget(hwnd, DropOver, Drop, DropLeave, Log.Error); }
        catch (COMException ex) { Log.Error(ex); } // the rest of the dock works without it
        HideSoon();
    }

    // ---------- items ----------

    /// <summary>Takes in the windows that are open now.</summary>
    public void ShowWindows(List<AppWindow> windows)
    {
        if (disposed || dragging) return; // a finished drag refreshes again
        if (model.Update(windows, GetForegroundWindow())) Arrange(); else renderer.UpdateState(model.Items);
        RefreshPreview();
        UpdateBadges();
        FollowUpdates(windows);
    }

    /// <summary>Reads what the apps' windows say now.</summary>
    public void UpdateBadges()
    {
        if (disposed) return;
        badges = !preferences.Badges ? [] : model.Items.Where(i => i.Running)
            .Select(i => (i.Target, Badge: new Badge(i.Windows.Max(w => Badge.CountIn(PreviewWindow.Title(w), i.Target, names.GetValueOrDefault(i.Target, ""))), i.Windows.Any(docks.WantsAttention))))
            .Where(b => b.Badge.Any).ToDictionary(b => b.Target, b => b.Badge, StringComparer.OrdinalIgnoreCase);
        renderer.ShowBadges(badges);
    }

    /// <summary>A window of another version than the pinned one: the app may have been updated.</summary>
    void FollowUpdates(List<AppWindow> windows)
    {
        foreach (string app in windows.Select(w => w.Target).Distinct().Except(model.Pins, StringComparer.OrdinalIgnoreCase))
            foreach (string pin in model.Pins.Where(p => AppVersion.AnyVersion.Equals(p, app)))
                if (compared.Add((pin, app))) shell.Run(() => FollowUpdate(pin));
    }

    /// <summary>Finds a pinned program that was moved by an update, and repairs the pin. Runs on the shell thread.</summary>
    /// <returns>Where the program is.</returns>
    string FollowUpdate(string pin)
    {
        if (AppVersion.Find(pin) is not { } now) return pin;
        queue.TryEnqueue(() => Guard(() =>
        {
            if (disposed || !model.MovePin(pin, now)) return;
            SavePins();
            Log.Write($"pin moved from {pin} to {now}");
            Arrange();
            RefreshPreview();
        }));
        return now;
    }

    /// <summary>Sizes, places and rebuilds the dock for the current items, monitor and scale.</summary>
    /// <param name="keepIcons">Stretch the loaded icons to a new size instead of loading them again.</param>
    void Arrange(bool keepIcons = false)
    {
        Box work = Screen.Work;
        SetWindowPos(hwnd, 0, work.X, work.Y, 1, 1, SWP_NOACTIVATE | 0x4 | 0x1); // moves there first, so the scale is that screen's
        double scale = GetDpiForWindow(hwnd) / 96.0;
        int pins = model.Pins.Count, others = model.Items.Count - pins;
        geometry = DockGeometry.Create(theme, pins, others, scale, preferences.Position, preferences.AutoHide);
        double room = geometry.Upright ? work.Height : work.Width;
        if (geometry.Width > room) // too many apps: shrink everything to fit
            geometry = DockGeometry.Create(theme, pins, others, scale * room / geometry.Width * 0.99, preferences.Position, preferences.AutoHide);

        Box at = geometry.OnScreen(work);
        placed = new RECT { Left = at.X, Top = at.Y, Right = at.Right, Bottom = at.Bottom };
        SetWindowPos(hwnd, -1, at.X, at.Y, at.Width, at.Height, SWP_NOACTIVATE);
        SetClickArea(Enlarged);

        var style = keepIcons ? iconStyle : new IconStyle((int)Math.Ceiling(geometry.IconSize * theme.Magnification), preferences.IconSet, theme.IsDark);
        List<string> targets = model.Items.Select(i => i.Target).ToList();
        // In a new style every icon is loaded again; the old ones stay visible until then.
        List<string> missing = targets.Where(t => style != iconStyle || !renderer.HasIcon(t)).ToList();
        if (style != iconStyle) { iconStyle = style; renderer.ForgetIconsExcept(targets); }
        renderer.Build(geometry, model.Items, geometry.Upright ? at.Y : at.X, Animations);
        if (tucked) { renderer.Slide(HiddenBy, false); renderer.Rest(); }
        WatchBin();
        foreach (string t in missing) { LoadIcon(t, style); LoadDetails(t); }
        FollowPointer();
        if (Focused is { } target) Focus(model.Items.Any(i => i.Target == target) ? target : model.Items.FirstOrDefault()?.Target);
        if (access != null) ScreenReader.ItemsChanged(access);
    }

    void WatchBin()
    {
        bool wanted = model.Pins.Any(PinTarget.IsBin);
        if (wanted == binWatched) return;
        binWatched = wanted;
        binWatcher?.Dispose();
        binWatcher = null;
        if (wanted) shell.Run(() =>
        {
            var found = new RecycleBin.Watcher();
            queue.TryEnqueue(() => Guard(() =>
            {
                if (disposed || !binWatched || binWatcher != null) { found.Dispose(); return; }
                binWatcher = found;
                if (!found.Start(hwnd, BinChanged)) Log.Write("Windows will not report changes to the Recycle Bin");
            }));
        });
    }

    void LoadIcon(string target, IconStyle style)
    {
        string? chosen = preferences.ChosenIcon(target);
        shell.Run(() => LoadIcon(target, style, chosen));
    }

    void LoadIcon(string target, IconStyle style, string? chosen)
    {
        IconImage? image = FromFile(chosen, style) ?? (style.UseSet && !PinTarget.IsBin(target) ? FromFile(icons.Find(target, style.Dark), style) : null);
        try
        {
            if (PinTarget.IsBin(target))
            {
                bool empty = RecycleBin.IsEmpty();
                queue.TryEnqueue(() => binEmpty = empty);
                if (style.UseSet) image ??= FromFile(icons.FindBin(empty, style.Dark), style);
            }
            image ??= PinTarget.IsLink(target) ? GlyphIcon.Link(style.Pixels) : ShellIcon.Load(target, style.Pixels);
        }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.Write($"icon for {target}: {ex.Message}");
            // A plain stand-in, for example while its drive is unplugged.
            image = PinTarget.IsApp(target) ? ShellIcon.Load(Path.Combine(Environment.SystemDirectory, "cmd.exe"), style.Pixels) : GlyphIcon.Missing(style.Pixels);
        }
        queue.TryEnqueue(() => Guard(() => { if (!disposed && style == iconStyle) renderer.SetIcon(target, image); }));
    }

    static IconImage? FromFile(string? file, IconStyle style)
    {
        if (file == null) return null;
        try { return ImageFile.Load(file, style.Pixels); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"icon {file}: {ex.Message}");
            return null; // the next best icon
        }
    }

    void ChooseIcon(string target)
    {
        string? path = null;
        WithFile(() => path = Dialogs.OpenPicture(hwnd, "Choose an icon"));
        if (path == null) return;
        shell.Run(() =>
        {
            string? name = null, problem = null;
            try
            {
                ImageFile.Load(path, 64); // refuses what can't be shown
                name = preferences.CopyIcon(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problem = ex.Message; }
            queue.TryEnqueue(() => Guard(() =>
            {
                if (disposed) return;
                if (name != null) { UseIcon(target, name); return; }
                Log.Write($"icon {path}: {problem}");
                Dialogs.Error(hwnd, problem!);
            }));
        });
    }

    /// <param name="name">The chosen picture, or null for the original icon.</param>
    void UseIcon(string target, string? name)
    {
        IReadOnlyList<string> app = model.SameApp(target);
        preferences.ChooseIcon(app, name);
        docks.ForEach(d => d.ReloadIcons(app));
    }

    void ReloadIcons(IReadOnlyList<string> targets)
    {
        foreach (string t in targets.Where(renderer.HasIcon)) LoadIcon(t, iconStyle);
    }

    /// <summary>Finds the app's name and, for a desktop app pinned from the Start menu, its program.</summary>
    void LoadDetails(string target)
    {
        if (names.ContainsKey(target)) return;
        shell.Run(() =>
        {
            string name = ShellName.Of(target);
            string? program = ShellProgram.Of(target);
            queue.TryEnqueue(() => Guard(() =>
            {
                if (disposed) return;
                names[target] = name;
                UpdateBadges(); // a count can depend on the name
                if (!dragging && hovered == target && preview?.Target != target) renderer.ShowLabel(target, name, Animations);
                if (program == null || !model.SetProgram(target, program)) return;
                Arrange();
                RefreshPreview();
            }));
        });
    }

    // ---------- pointer ----------

    void PointerMoved(int x, int y)
    {
        if (dropping) return;
        if (tucked) { Approach(); return; }
        if (Focused != null)
        {
            GetCursorPos(out POINT now);
            if ((now.X, now.Y) == (keysAt.X, keysAt.Y)) return; // the dock moved, not the pointer
            LeaveKeys(false);
        }
        if (dragging) { DragTo(x); return; }
        if (pressed != null && Math.Max(Math.Abs(x - pressedAt.X), Math.Abs(y - pressedAt.Y)) > 6 * geometry.Scale) { BeginDrag(x); return; }
        if (!InDock(x, y)) { if (pressed == null) PointerLeft(); return; }
        renderer.MovePointer(x);
        Hover(ItemAt(x, y));
        if (hovering) return;
        hovering = true;
        KillTimer(hwnd, RestTimer);
        SetClickArea(true);
        renderer.SetMagnified(true, Animations);
        TrackLeaving();
    }

    void TrackLeaving()
    {
        var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = 2, Hwnd = hwnd }; // TME_LEAVE
        TrackMouseEvent(ref track);
    }

    void PointerLeft()
    {
        if (dragging || dropping) return;
        if (Focused != null) { hovering = false; return; } // the keyboard keeps the dock large
        if (approaching) { approaching = false; KillTimer(hwnd, RevealTimer); }
        Hover(null);
        if (!hovering) return;
        hovering = false;
        HideSoon();
        renderer.SetMagnified(false, Animations);
        SetTimer(hwnd, RestTimer, (uint)theme.AnimationMs + 30, 0); // keep the large icons visible until they have shrunk
    }

    /// <summary>Catches up with a pointer that stayed still while the dock changed under it.</summary>
    void FollowPointer()
    {
        if (hovering && !dragging && !dropping) FindPointer();
    }

    void FindPointer()
    {
        GetCursorPos(out POINT p);
        var (x, y) = FromScreen(p);
        PointerMoved(x, y);
    }

    // ---------- keyboard and screen readers ----------

    /// <summary>The item the keyboard is on.</summary>
    public string? Focused { get; private set; }
    POINT keysAt; // where the pointer was
    nint cameFrom;
    object? access; // a DockAccess, once a screen reader has asked

    public IReadOnlyList<DockItem> Items => model.Items;
    bool Enlarged => hovering || showingOff || Focused != null;

    /// <summary>Moves the keyboard to the dock.</summary>
    public void UseKeys(string? target = null)
    {
        if (disposed || dragging || dropping || !IsWindowVisible(hwnd) || model.Items.Count == 0) return; // not over a full-screen app
        Reveal();
        if (GetForegroundWindow() is var front && front != hwnd) cameFrom = front;
        SetForegroundWindow(hwnd);
        Focus(target ?? (model.Items.FirstOrDefault(i => i.Active) ?? model.Items[0]).Target);
    }

    /// <param name="back">Also go back to the window that was in use before.</param>
    public void LeaveKeys(bool back)
    {
        if (Focused == null) return;
        Focused = null;
        renderer.ShowFocus(null);
        renderer.HideLabel();
        if (!Enlarged)
        {
            renderer.SetMagnified(false, Animations);
            SetTimer(hwnd, RestTimer, (uint)theme.AnimationMs + 30, 0);
        }
        HideSoon();
        if (back && cameFrom != 0) SetForegroundWindow(cameFrom);
    }

    void Focus(string? target)
    {
        int index = model.Items.ToList().FindIndex(i => i.Target == target);
        if (index < 0) { LeaveKeys(false); return; }
        bool first = !Enlarged, moved = Focused != target;
        Focused = target;
        GetCursorPos(out keysAt);
        ClosePreview();
        renderer.MovePointer(geometry.BarLeft + (float)geometry.Layout.Slots[index].Center);
        if (first)
        {
            KillTimer(hwnd, RestTimer);
            SetClickArea(true);
            renderer.SetMagnified(true, Animations);
        }
        renderer.ShowFocus(target);
        if (names.TryGetValue(target!, out string? name)) renderer.ShowLabel(target!, name, Animations);
        if (moved && access != null) ScreenReader.Focused(access, target!);
    }

    /// <returns>False if the key means nothing here.</returns>
    bool KeyPressed(int key)
    {
        int count = model.Items.Count, at = model.Items.ToList().FindIndex(i => i.Target == Focused);
        if (count == 0) return false;
        bool ctrl = GetKeyState(0x11) < 0;
        if (key == 9) key = GetKeyState(0x10) < 0 ? 0x25 : 0x27; // Tab, or back with Shift
        switch (key)
        {
            case 0x25 or 0x26 or 0x27 or 0x28: // left, up, right, down
                int by = key <= 0x26 ? -1 : 1;
                if (!ctrl) { Focus(model.Items[at < 0 ? 0 : (at + by + count) % count].Target); return true; }
                if (Focused == null || !model.Step(Focused, by)) return true;
                Arrange();
                SavePins();
                return true;
            case 0x24: Focus(model.Items[0].Target); return true; // Home
            case 0x23: Focus(model.Items[^1].Target); return true; // End
            case 0x0D or 0x20 when at >= 0: Click(model.Items[at]); return true; // Enter, Space
            case 0x1B: LeaveKeys(true); return true; // Esc
            default: return false;
        }
    }

    /// <summary>Goes to the next item whose name starts with this letter.</summary>
    void LetterTyped(char letter)
    {
        if (letter <= ' ') return;
        List<string> all = model.Items.Select(i => i.Target).ToList();
        int at = all.IndexOf(Focused ?? "");
        if (all.Skip(at + 1).Concat(all.Take(at + 1)).FirstOrDefault(t => names.GetValueOrDefault(t, "").StartsWith(letter.ToString(), StringComparison.CurrentCultureIgnoreCase)) is { } next) Focus(next);
    }

    /// <summary>What a screen reader says for an item.</summary>
    public string Describe(string target)
    {
        string name = names.GetValueOrDefault(target, Path.GetFileNameWithoutExtension(target));
        if (PinTarget.IsBin(target)) return $"{name} - {(binEmpty ? "empty" : "contains files")}";
        string text = (model.Items.FirstOrDefault(i => i.Target == target)?.Windows.Count ?? 0) switch { 0 => name, 1 => $"{name} - 1 running window", var n => $"{name} - {n} running windows" };
        return !badges.TryGetValue(target, out Badge badge) ? text : badge.Count > 0 ? $"{text}, {badge.Text} unread" : $"{text}, asks for attention";
    }

    /// <summary>Where an item is on the screen, at its normal size.</summary>
    public Box Bounds(int index)
    {
        DockSlot slot = geometry.Layout.Slots[index];
        int left = (int)(geometry.BarLeft + slot.Center - slot.Width / 2);
        Box b = geometry.Area(left, (int)geometry.BarTop, left + (int)slot.Width, (int)(geometry.BarTop + geometry.BarHeight));
        return b with { X = placed.Left + b.X, Y = placed.Top + b.Y };
    }

    /// <summary>Opens an item for a screen reader, which must not wait for it.</summary>
    public void OpenSoon(string target) => queue.TryEnqueue(() => Guard(() =>
    {
        if (!disposed && model.Items.FirstOrDefault(i => i.Target == target) is { } item) Click(item);
    }));

    // ---------- hiding ----------

    /// <summary>How far the dock goes to be out of sight.</summary>
    float HiddenBy => geometry.Depth - geometry.BarTop;

    void HideSoon()
    {
        if (preferences.AutoHide && !tucked) SetTimer(hwnd, HideTimer, 600, 0);
    }

    /// <summary>Hides the dock if it is not in use. While something is open or being dragged, the timer asks again.</summary>
    void TryHide()
    {
        if (!preferences.AutoHide || hovering || tucked) { KillTimer(hwnd, HideTimer); return; } // PointerLeft starts it again
        if (dragging || dropping || showingOff || menuOpen || pressed != null || preview != null || Focused != null) return;
        KillTimer(hwnd, HideTimer);
        tucked = true;
        renderer.HideLabel();
        renderer.Slide(HiddenBy, Animations);
        SetTimer(hwnd, RestTimer, DockRenderer.SlideMs + 30, 0);
    }

    /// <summary>The pointer is at the edge. It has to stay a moment, so passing by does nothing.</summary>
    void Approach()
    {
        if (approaching) return;
        approaching = true;
        TrackLeaving();
        SetTimer(hwnd, RevealTimer, 80, 0);
    }

    void Reveal()
    {
        KillTimer(hwnd, RevealTimer);
        approaching = false;
        if (!tucked) return;
        tucked = false;
        KillTimer(hwnd, RestTimer);
        SetClickArea(Enlarged);
        renderer.Slide(0, Animations);
        HideSoon();
    }

    /// <summary>The dock has finished shrinking or sliding away.</summary>
    void Rested()
    {
        KillTimer(hwnd, RestTimer);
        SetClickArea(Enlarged);
        if (tucked) renderer.Rest();
    }

    void Hover(string? target)
    {
        if (target != hovered)
        {
            hovered = target;
            if (preview != null || (preferences.Previews && IsRunning(target))) SetTimer(hwnd, PreviewTimer, target == null ? 300u : preview == null ? 450u : 150u, 0);
        }
        if (target != null && target != preview?.Target && names.TryGetValue(target, out string? name)) renderer.ShowLabel(target, name, Animations);
        else renderer.HideLabel();
    }

    // ---------- window previews ----------

    bool IsRunning(string? target) => target != null && model.Items.Any(i => i.Target == target && i.Running);

    /// <summary>The pointer has rested on an app, or has been away from the open preview for a moment.</summary>
    void UpdatePreview()
    {
        KillTimer(hwnd, PreviewTimer);
        if (preview is { HasPointer: true } || dragging || pressed != null) return;
        if (hovered == null || !preferences.Previews || !IsRunning(hovered)) ClosePreview();
        else if (preview?.Target != hovered) OpenPreview(hovered);
    }

    void OpenPreview(string target)
    {
        ClosePreview();
        int index = model.Items.ToList().FindIndex(i => i.Target == target);
        if (index < 0 || !model.Items[index].Running) return;
        docks.Others(this, d => d.ClosePreview()); // there is only ever one
        Box work = Screen.Work;
        int centre = (int)(geometry.BarLeft + geometry.Layout.Slots[index].Center), near = (int)geometry.LabelBottom;
        Box place = geometry.Area(centre, near, centre, near);
        // By handle, so the order stays the same whichever window was used last.
        preview = new PreviewWindow(hwnd, theme, target, model.Items[index].Windows.Order().ToList(), GetDpiForWindow(hwnd) / 96.0,
            geometry.Position, geometry.Upright ? placed.Top + place.Y : placed.Left + place.X, geometry.Upright ? placed.Left + place.X : placed.Top + place.Y, new RECT { Left = work.X, Top = work.Y, Right = work.Right, Bottom = work.Bottom });
        preview.Chosen += window => { ClosePreview(); Activate(window); };
        preview.CloseRequested += window => PostMessageW(window, WM_SYSCOMMAND, 0xF060, 0); // SC_CLOSE: the app may still ask to save
        preview.PointerLeft += () => SetTimer(hwnd, PreviewTimer, 300, 0);
        renderer.HideLabel();
    }

    /// <summary>Keeps an open preview in step with the app's windows.</summary>
    void RefreshPreview()
    {
        if (preview is not { } p) return;
        IReadOnlyList<nint> windows = model.Items.FirstOrDefault(i => i.Target == p.Target)?.Windows ?? [];
        if (windows.Order().SequenceEqual(p.Windows)) return;
        OpenPreview(p.Target);
        SetTimer(hwnd, PreviewTimer, 600, 0); // it may no longer be under the pointer
    }

    void ClosePreview()
    {
        KillTimer(hwnd, PreviewTimer);
        preview?.Dispose();
        preview = null;
    }

    static void Activate(nint window)
    {
        if (IsIconic(window)) ShowWindowAsync(window, SW_RESTORE);
        SetForegroundWindow(window);
    }

    void Press(int x, int y)
    {
        ClosePreview();
        pressed = ItemAt(x, y);
        pressedAt = new POINT { X = x, Y = y };
        if (pressed != null) SetCapture(hwnd); // keeps the pointer's messages coming if it leaves the dock
    }

    void Release(int x, int y)
    {
        if (dragging) { EndDrag(true); return; }
        string? target = pressed;
        pressed = null;
        ReleaseCapture();
        if (target != null && ItemAt(x, y) == target && model.Items.FirstOrDefault(i => i.Target == target) is { } item) Click(item);
        FollowPointer();
    }

    // ---------- dragging ----------

    void BeginDrag(int x)
    {
        dragging = true;
        Hover(null);
        model.BeginDrag(pressed!);
        DragTo(x);
    }

    void DragTo(int x)
    {
        float at = Math.Clamp(x, geometry.BarLeft, geometry.BarRight);
        renderer.MovePointer(at);
        renderer.Drag(pressed!, at);
        if (!model.DragTo(geometry.Layout, at - geometry.BarLeft)) return;
        geometry = geometry with { Layout = geometry.Layout.Regroup(model.Pins.Count, model.Items.Count - model.Pins.Count) };
        renderer.Reorder(geometry, model.Items, pressed!, Animations);
    }

    void EndDrag(bool keep)
    {
        if (!dragging) return;
        dragging = false;
        pressed = null;
        ReleaseCapture();
        bool changed = model.EndDrag(keep);
        TrackLeaving();
        Arrange();
        if (changed) SavePins();
        docks.Refresh(); // windows may have opened or closed meanwhile
    }

    // ---------- files and apps dragged from other programs ----------

    DropKind DropOver(IReadOnlyList<string> targets, POINT screen)
    {
        if (disposed || dragging) return DropKind.None;
        var (x, y) = FromScreen(screen);
        if (!InDock(x, y)) { DropLeave(); return DropKind.None; }
        Reveal();
        if (!dropping)
        {
            ClosePreview();
            Hover(null);
            dropping = true;
        }
        renderer.MovePointer(x);
        if (!hovering)
        {
            hovering = true;
            KillTimer(hwnd, RestTimer);
            SetClickArea(true);
            renderer.SetMagnified(true, Animations);
        }
        var (item, insert) = DropPlace(targets, x);
        renderer.ShowInsertion(item >= 0 ? null : geometry.BarLeft + (float)geometry.Layout.Before(insert));
        if (item < 0) { renderer.HideLabel(); return DropKind.Pin; }
        string target = model.Items[item].Target;
        if (PinTarget.IsBin(target))
        {
            renderer.ShowLabel(target, "Move to Recycle Bin", Animations);
            return DropKind.Recycle;
        }
        renderer.ShowLabel(target, $"Open with {names.GetValueOrDefault(target, "this app")}", Animations);
        return DropKind.Open;
    }

    (int X, int Y) FromScreen(POINT p)
    {
        ScreenToClient(hwnd, ref p);
        return geometry.FromWindow(p.X, p.Y);
    }

    (int Item, int Insert) DropPlace(IReadOnlyList<string> targets, int x)
    {
        // Apps, shortcuts and links are only ever pinned.
        bool files = !targets.Any(t => PinTarget.IsApp(t) || PinTarget.IsLink(t) || IsShortcut(t));
        bool recyclable = targets.All(RecycleBin.Takes);
        return geometry.Layout.Drop(x - geometry.BarLeft, model.Pins.Count, i => PinTarget.IsBin(model.Items[i].Target) ? recyclable :
            files && PinTarget.IsApp(model.Items[i].Target) && Launcher.CanOpenFiles(model.Items[i].Target, model.ProgramOf(model.Items[i].Target)));
    }

    static bool IsShortcut(string path) => path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

    void DropLeave()
    {
        if (!dropping) return;
        dropping = false;
        renderer.ShowInsertion(null);
        PointerLeft();
    }

    void Drop(IReadOnlyList<string> targets, POINT screen)
    {
        var (item, insert) = DropPlace(targets, FromScreen(screen).X);
        if (item >= 0)
        {
            string app = model.Items[item].Target;
            if (PinTarget.IsBin(app)) { RecycleBin.Add(hwnd, targets); return; }
            string? program = model.ProgramOf(app);
            Start(names.GetValueOrDefault(app, app), () => Launcher.OpenWith(FollowUpdate(app), program, targets));
            return;
        }
        shell.Run(() =>
        {
            // A shortcut to a program is pinned as the program, so its windows join the pin.
            var pins = targets.Select(t => (Target: IsShortcut(t) ? ShellProgram.Of(t) ?? t : t, Program: IsShortcut(t) ? null : ShellProgram.Of(t))).ToList();
            queue.TryEnqueue(() => Guard(() =>
            {
                if (disposed || dragging) return;
                foreach (var (target, program) in pins) if (program != null) model.SetProgram(target, program);
                model.PinAt(insert, pins.Select(p => p.Target));
                Arrange();
                SavePins();
            }));
        });
    }

    /// <summary>The position is measured as if the dock were at the bottom, like all others here; see DockGeometry.</summary>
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
        int left = (int)g.BarLeft - 1, right = (int)MathF.Ceiling(g.BarRight) + 1;
        Box area = tucked ? g.Area(left, g.Edge - Math.Max(2, (int)(4 * g.Scale)), right, g.Depth) // a strip along the edge
            : whole ? g.Area(0, 0, g.Width, g.Depth)
            : g.Area(left, (int)g.BarTop - 1, right, g.Depth);
        nint region = CreateRectRgn(area.X, area.Y, area.Right, area.Bottom);
        SetWindowRgn(hwnd, region, false); // Windows owns the region from here
    }

    static bool Animations => SystemParametersInfoW(0x1042, 0, out int on, 0) && on != 0; // SPI_GETCLIENTAREAANIMATION

    void Click(DockItem item)
    {
        ClickAction action = DockModel.Click(item, GetForegroundWindow());
        switch (action.Kind)
        {
            case ClickKind.Launch:
                Start(item.Target, () => Launcher.Open(FollowUpdate(item.Target)));
                break;
            case ClickKind.Minimize: ShowWindowAsync(action.Window, SW_MINIMIZE); break;
            case ClickKind.Activate: Activate(action.Window); break;
        }
    }

    /// <summary>Starts something off the UI thread, and says why if that fails.</summary>
    void Start(string what, Action start) => shell.Run(() =>
    {
        try { start(); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { } // the user said no to Windows' question
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            string reason = ex is Win32Exception w ? new Win32Exception(w.NativeErrorCode).Message : ex.Message;
            Log.Write($"could not open {what}: {reason}");
            queue.TryEnqueue(() => { if (!disposed) Dialogs.Error(hwnd, $"This could not be opened:\n{what}\n\n{reason}"); });
        }
    });

    const int FirstPosition = 50, FirstScreen = 60, FirstTheme = 100; // menu ids from here on are positions, screens and themes

    const int FirstWindow = 30, MaxWindows = 15; // menu ids for an app's windows

    /// <param name="keys">Opened from the keyboard, so it goes beside the item instead of the pointer.</param>
    void ShowMenu(string? target, bool keys = false)
    {
        ClosePreview();
        Reveal();
        bool pinned = target != null && model.Pins.Contains(target, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<nint> windows = model.Items.FirstOrDefault(i => i.Target == target)?.Windows.Order().Take(MaxWindows).ToList() ?? [];
        nint menu = CreatePopupMenu();
        if (target != null)
        {
            for (int i = 0; i < windows.Count; i++)
                if (PreviewWindow.Title(windows[i]) is { Length: > 0 } title) AppendMenuW(menu, 0, FirstWindow + i, (title.Length > 60 ? title[..60] + "..." : title).Replace("&", "&&"));
            if (windows.Count > 0) AppendMenuW(menu, 0x800, 0, "");
            AppendMenuW(menu, 0, 2, pinned ? "Unpin from Dock" : "Pin to Dock");
            if (PinTarget.IsBin(target)) AppendMenuW(menu, binEmpty ? 1u : 0, 15, "Empty Recycle Bin..."); // 1: greyed
            AppendMenuW(menu, 0, 9, "Choose icon...");
            if (preferences.ChosenIcon(target) != null) AppendMenuW(menu, 0, 10, "Use original icon");
            AppendMenuW(menu, 0x800, 0, ""); // separator
        }
        nint addMenu = CreatePopupMenu(); // destroyed with the main menu, like the others below
        AppendMenuW(addMenu, 0, 12, "File...");
        AppendMenuW(addMenu, 0, 13, "Folder...");
        AppendMenuW(addMenu, 0, 14, "Copied web link");
        if (!model.Pins.Any(PinTarget.IsBin)) AppendMenuW(addMenu, 0, 16, "Recycle Bin");
        AppendMenuW(menu, 0x10, addMenu, "Add to Dock"); // 0x10: submenu
        IReadOnlyList<ThemeEntry> themes = preferences.Themes;
        nint themeMenu = CreatePopupMenu(), profileMenu = CreatePopupMenu();
        AppendMenuW(themeMenu, preferences.MatchWindows ? 8u : 0, 7, "Match Windows");
        AppendMenuW(themeMenu, 0x800, 0, "");
        for (int i = 0; i < themes.Count; i++)
            AppendMenuW(themeMenu, themes[i].Id.Equals(preferences.ThemeId, StringComparison.OrdinalIgnoreCase) ? 8u : 0, FirstTheme + i, themes[i].Name.Replace("&", "&&"));
        AppendMenuW(profileMenu, 0, 4, "Export...");
        AppendMenuW(profileMenu, 0, 5, "Import...");
        AppendMenuW(menu, 0x10, themeMenu, "Theme");
        AppendMenuW(menu, 0x10, profileMenu, "Profile");
        if (icons.Any) AppendMenuW(menu, preferences.IconSet ? 8u : 0, 8, "OpalShell icons");
        nint positionMenu = CreatePopupMenu();
        foreach (DockPosition p in Enum.GetValues<DockPosition>()) AppendMenuW(positionMenu, preferences.Position == p ? 8u : 0, FirstPosition + (int)p, p.ToString());
        AppendMenuW(menu, 0x10, positionMenu, "Position");
        List<string> screenIds = [Screen.MainScreen, Screen.AllScreens];
        if (Screens.List() is { Count: > 1 } screens)
        {
            nint screenMenu = CreatePopupMenu();
            AddScreen("Main screen", 0);
            AddScreen("All screens", 1);
            AppendMenuW(screenMenu, 0x800, 0, "");
            foreach (Screen s in screens.Take(FirstTheme - FirstScreen - 2))
            {
                screenIds.Add(s.Id);
                AddScreen(s.Name, screenIds.Count - 1);
            }
            AppendMenuW(menu, 0x10, screenMenu, "Screen");

            void AddScreen(string name, int i) => AppendMenuW(screenMenu, screenIds[i].Equals(preferences.Screen, StringComparison.OrdinalIgnoreCase) ? 8u : 0, FirstScreen + i, name);
        }
        AppendMenuW(menu, preferences.AutoHide ? 8u : 0, 17, "Hide automatically");
        AppendMenuW(menu, preferences.HideTaskbar ? 8u : 0, 19, "Hide the Windows taskbar");
        AppendMenuW(menu, preferences.Previews ? 8u : 0, 6, "Window previews");
        AppendMenuW(menu, preferences.Badges ? 8u : 0, 18, "Badges");
        bool startup = Startup.Enabled;
        AppendMenuW(menu, startup ? 8u : 0, 3, "Start with Windows"); // 8: ticked
        AppendMenuW(menu, 0x800, 0, "");
        AppendMenuW(menu, 0, 11, "Settings...");
        AppendMenuW(menu, 0, 1, "Quit OpalShell");
        GetCursorPos(out POINT at);
        if (keys && model.Items.ToList().FindIndex(i => i.Target == target) is >= 0 and var index)
        {
            Box b = Bounds(index);
            at = new POINT { X = preferences.Position == DockPosition.Left ? b.Right : b.X, Y = preferences.Position == DockPosition.Bottom ? b.Y : b.Bottom };
        }
        SetForegroundWindow(hwnd); // or the menu would stay open when clicking elsewhere
        menuOpen = true;
        int chosen = TrackPopupMenu(menu, 0x100 | 0x20, at.X, at.Y, 0, hwnd, 0); // return the choice, open upwards
        menuOpen = false;
        DestroyMenu(menu);
        if (chosen == 1) DestroyWindow(hwnd);
        if (chosen == 3) { Startup.Set(!startup); Log.Write($"start with Windows: {!startup}"); }
        if (disposed) return;
        if (chosen >= FirstWindow && chosen < FirstWindow + windows.Count) Activate(windows[chosen - FirstWindow]);
        if (chosen == 4) ExportProfile();
        if (chosen == 5) ImportProfile();
        if (chosen == 6) preferences.SetPreviews(!preferences.Previews);
        if (chosen is >= FirstPosition and < FirstScreen)
        {
            preferences.SetPosition((DockPosition)(chosen - FirstPosition));
            docks.ForEach(d => d.UsePreferences());
        }
        if (chosen is >= FirstScreen and < FirstTheme)
        {
            preferences.SetScreen(screenIds[chosen - FirstScreen]);
            docks.Update();
        }
        if (chosen == 18)
        {
            preferences.SetBadges(!preferences.Badges);
            docks.ListenForBadges();
        }
        if (chosen == 19) SetHideTaskbar(!preferences.HideTaskbar);
        if (chosen == 17)
        {
            preferences.SetAutoHide(!preferences.AutoHide);
            docks.ForEach(d => d.UsePreferences());
        }
        if (chosen == 11) SettingsProcess.Open(preferences.Folder);
        if (chosen == 12) Add(() => Dialogs.OpenFile(hwnd, "Add a file to the Dock"));
        if (chosen == 13) Add(() => Dialogs.OpenFolder(hwnd, "Add a folder to the Dock"));
        if (chosen == 14) Add(() => PinTarget.FindLink(Clipboard.Text(hwnd)) ?? throw new IOException("Copy a web address first, such as https://example.com, then try again."));
        if (chosen == 15) RecycleBin.Empty(hwnd);
        if (chosen == 16) Add(() => PinTarget.RecycleBin);
        if (chosen == 9) ChooseIcon(target!);
        if (chosen == 10) UseIcon(target!, null);
        if (chosen == 8)
        {
            preferences.SetIconSet(!preferences.IconSet);
            docks.ForEach(d => d.Arrange());
        }
        if (chosen == 7)
        {
            preferences.SetMatchWindows(!preferences.MatchWindows);
            docks.ForEach(d => d.UsePreferences());
        }
        if (chosen >= FirstTheme && preferences.UseTheme(themes[chosen - FirstTheme].Id)) docks.ForEach(d => d.UsePreferences());
        if (chosen != 2) return;
        if (pinned) model.Unpin(target!); else model.Pin(target!);
        Arrange();
        SavePins();
    }

    void Add(Func<string?> choose) => WithFile(() =>
    {
        if (choose() is not { } target || disposed) return;
        model.Pin(target);
        Arrange();
        SavePins();
    });

    /// <summary>Shows a value that isn't saved yet.</summary>
    public void TryValue(Adjustable measure)
    {
        if (measure == Adjustable.Magnification && !hovering) showingOff = true;
        if (trying) return; // one redraw for all the values that arrive meanwhile
        trying = true;
        queue.TryEnqueue(() =>
        {
            trying = false;
            if (!disposed) Guard(ShowTry);
        });
    }

    void ShowTry()
    {
        EndDrag(false);
        ClosePreview();
        renderer.SetTheme(theme);
        Reveal();
        HideSoon(); // starts again with every value
        Arrange(keepIcons: true);
        if (!showingOff) return;
        renderer.MovePointer(geometry.Width / 2f);
        renderer.SetMagnified(true, false);
        SetTimer(hwnd, ShowOffTimer, 900, 0);
    }

    /// <summary>Lets the dock shrink again after showing a new magnification.</summary>
    void StopShowingOff()
    {
        KillTimer(hwnd, ShowOffTimer);
        showingOff = false;
        if (Enlarged) return;
        renderer.SetMagnified(false, Animations);
        SetTimer(hwnd, RestTimer, (uint)theme.AnimationMs + 30, 0);
    }

    /// <summary>Shows the preferences as they are now, pins included.</summary>
    public void UsePreferences()
    {
        if (disposed) return;
        EndDrag(false);
        ClosePreview();
        if (!model.Pins.SequenceEqual(preferences.Pins, StringComparer.OrdinalIgnoreCase)) model.SetPins(preferences.Pins);
        renderer.SetTheme(theme);
        Reveal(); // shows what has changed
        Arrange();
        HideSoon();
    }

    void SavePins()
    {
        preferences.SavePins(model.Pins);
        docks.Others(this, d => d.UsePreferences());
    }

    public void MoveTo(Screen screen)
    {
        Screen = screen;
        UsePreferences();
    }

    /// <summary>Closes this dock only.</summary>
    public void Close()
    {
        if (!disposed) DestroyWindow(hwnd);
    }

    void ExportProfile() => WithFile(() =>
    {
        if (Dialogs.Save(hwnd, "Export profile", "OpalShell profile.json") is { } path) preferences.Export(path);
    });

    void ImportProfile() => WithFile(() =>
    {
        if (Dialogs.Open(hwnd, "Import profile") is not { } path) return;
        if (new FileInfo(path).Length > 1 << 20) throw new JsonException("The file is too large to be a profile.");
        Profile profile = Profile.Parse(File.ReadAllText(path));
        bool own = preferences.IsBackup(path);
        var (usable, skipped) = Preferences.Check(profile, own);
        List<string> links = usable.Where(PinTarget.IsLink).Select(PinTarget.LinkName).ToList();
        string text = $"Replace your pins and theme with this profile?\n\nPins: {usable.Count}\nTheme: {profile.Theme!.Name}\n";
        if (links.Count > 0) text += $"\nWeb links:\n{Some(links)}\n";
        if (skipped.Count > 0) text += $"\nNot found or not allowed, so left out:\n{Some(skipped)}\n";
        if (!Dialogs.Confirm(hwnd, text + $"\nYour current setup will be saved to:\n{preferences.BackupFile}") || disposed) return;
        preferences.Import(profile, own);
        docks.ForEach(d => d.UsePreferences());
        Log.Write($"imported a profile: {usable.Count} pins, {skipped.Count} left out, theme {preferences.ThemeId}");

        static string Some(IReadOnlyList<string> all) => string.Join("\n", all.Take(8)) + (all.Count > 8 ? $"\nand {all.Count - 8} more" : "");
    });

    void WithFile(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"not done: {ex.Message}");
            Dialogs.Error(hwnd, ex.Message);
        }
    }

    void SetHideTaskbar(bool on)
    {
        preferences.SetHideTaskbar(on);
        docks.HideTaskbar();
    }

    // ---------- window ----------

    /// <summary>Registering as an app bar makes Windows report full-screen apps. No screen space is reserved.</summary>
    void RegisterAppBar()
    {
        var d = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Hwnd = hwnd, Callback = WM_APPBAR };
        SHAppBarMessage(0, ref d);
    }

    static nint Route(nint h, uint message, nint w, nint l) =>
        open.TryGetValue(h, out DockWindow? dock) ? dock.Receive(h, message, w, l) : DefWindowProcW(h, message, w, l); // being created or destroyed

    /// <summary>
    /// Leaves the screen to a full-screen app. Windows also says that one has ended when another screen is used, while a
    /// film, for example, still fills this one. The dock then stays away until it really has.
    /// </summary>
    void FollowFullScreen(bool on)
    {
        if (on && Fills(GetForegroundWindow())) fullScreen = GetForegroundWindow();
        bool waiting = !on && StillCovered();
        if (waiting) SetTimer(hwnd, CoverTimer, 500, 0); else KillTimer(hwnd, CoverTimer);
        if (waiting) return;
        ClosePreview();
        ShowWindow(hwnd, on ? SW_HIDE : SW_SHOWNOACTIVATE);
    }

    bool StillCovered() => Fills(fullScreen) && MonitorFromWindow(GetForegroundWindow(), 2) != MonitorFromWindow(fullScreen, 2);

    bool Fills(nint window)
    {
        if (window == 0 || !IsWindowVisible(window) || IsIconic(window) || !GetWindowRect(window, out RECT r)) return false;
        if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return false; // on another virtual desktop
        Box all = Screen.Area;
        return r.Left <= all.X && r.Top <= all.Y && r.Right >= all.Right && r.Bottom >= all.Bottom;
    }

    nint Receive(nint h, uint message, nint w, nint l)
    {
        nint result = 0;
        bool handled = true;
        // An exception must never cross into Windows' code.
        Guard(() =>
        {
            int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
            (x, y) = geometry.FromWindow(x, y);
            switch (message)
            {
                case WM_MOUSEMOVE: PointerMoved(x, y); break;
                case WM_MOUSELEAVE: PointerLeft(); break;
                case WM_LBUTTONDOWN: Press(x, y); break;
                case WM_LBUTTONUP: Release(x, y); break;
                case WM_CAPTURECHANGED: pressed = dragging ? pressed : null; EndDrag(false); break; // something else took the pointer
                case WM_RBUTTONUP: if (!dragging) ShowMenu(ItemAt(x, y)); break;
                case WM_TIMER when w == RestTimer: Rested(); break;
                case WM_TIMER when w == HideTimer: TryHide(); break;
                case WM_TIMER when w == RevealTimer: Reveal(); FindPointer(); break;
                case BinChanged: SetTimer(hwnd, BinTimer, 300, 0); break; // several come for one change
                case WM_TIMER when w == BinTimer:
                    KillTimer(hwnd, BinTimer);
                    if (model.Pins.FirstOrDefault(PinTarget.IsBin) is { } bin) LoadIcon(bin, iconStyle);
                    break;
                case WM_TIMER when w == ShowOffTimer: StopShowingOff(); break;
                case WM_TIMER when w == PreviewTimer: UpdatePreview(); break;
                case WM_APPBAR when w == 2: FollowFullScreen(l != 0); break;
                case WM_TIMER when w == CoverTimer: if (!StillCovered()) FollowFullScreen(false); break;
                case WM_SETTINGCHANGE when w == 0x2F: // SPI_SETWORKAREA
                case WM_DISPLAYCHANGE:
                case WM_DPICHANGED: docks.Update(); break;
                case WM_SYSCOLORCHANGE:
                case WM_SETTINGCHANGE when w == 0x43 || WindowsMode.MayHaveChanged(l): // SPI_SETHIGHCONTRAST
                    queue.TryEnqueue(() => Guard(docks.FollowWindows)); break;
                case TryOut: docks.TryOut((Adjustable)(int)w, (int)l / 1000.0); break;
                case SettingsChanged: queue.TryEnqueue(() => { if (!disposed) Guard(docks.Reload); }); break;
                case GuardReady: docks.GuardReady((int)w); break;
                case ShowTaskbar: queue.TryEnqueue(() => { if (!disposed) Guard(() => SetHideTaskbar(false)); }); break;
                case WM_ENDSESSION when w != 0: docks.SigningOut(); break;
                case Hotkey.Message: docks.UseKeys(); break;
                case WM_KEYDOWN: handled = KeyPressed((int)w); break;
                case WM_CHAR: LetterTyped((char)w); break;
                case WM_CONTEXTMENU when Focused != null: ShowMenu(Focused, keys: true); break; // the menu key, or Shift+F10
                case WM_ACTIVATE when (w & 0xFFFF) == 0: LeaveKeys(false); break; // another window is in use
                case WM_GETOBJECT when (int)l == -25: // UiaRootObjectId: a screen reader asks what is in the window
                    result = ScreenReader.Answer(this, ref access, w, l);
                    break;
                case WM_DESTROY: Dispose(); docks.Closed(this); break;
                default:
                    if (message == ShellEvents.Message) docks.HearShell((int)w, l);
                    if (message == taskbarCreated) // Explorer restarted
                    {
                        RegisterAppBar();
                        docks.ExplorerRestarted();
                        binWatched = false; // it was Explorer that sent the news
                        WatchBin();
                    }
                    handled = false;
                    break;
            }
        });
        return handled ? result : DefWindowProcW(h, message, w, l);
    }

    string? ItemAt(int x, int y) => !tucked && InDock(x, y) && geometry.Layout.HitTest(x - geometry.BarLeft) is >= 0 and var i ? model.Items[i].Target : null;

    static void Guard(Action action) => Log.Guard(action);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        open.Remove(hwnd);
        ClosePreview();
        drops?.Dispose();
        binWatcher?.Dispose();
        var d = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Hwnd = hwnd };
        SHAppBarMessage(1, ref d);
        renderer.Dispose();
    }
}
