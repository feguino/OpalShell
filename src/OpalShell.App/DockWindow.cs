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
sealed class DockWindow : IDisposable, IReadable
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
    readonly AppIcons icons;
    IconStyle iconStyle;
    string? pressed, hovered;
    POINT pressedAt;
    readonly FullScreenWatch fullScreen;
    bool tucked, approaching, menuOpen; // hidden at the edge; the pointer is at the edge
    bool overlapped; // a window is over the dock's place. Followed only while that matters
    bool dragging, dropping, hovering, trying, showingOff, disposed;

    /// <summary>The screen it is on.</summary>
    public Screen Screen { get; private set; }
    Theme theme => docks.Theme;

    /// <summary>What the loaded icons were made for. When it changes, they are all loaded again.</summary>

    public DockWindow(DockGroup docks, Preferences preferences, AppIcons icons, Screen screen)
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
        hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP, ClassName, "OpalShell", WS_POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (hwnd == 0) throw new Win32Exception();
        open[hwnd] = this;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, 1, 4);
        renderer = new DockRenderer(hwnd, theme);
        fullScreen = new(hwnd, CoverTimer, () => Screen.Area);
        fullScreen.Changed += on => { ClosePreview(); ShowWindow(hwnd, on ? SW_HIDE : SW_SHOWNOACTIVATE); };
        AppBar.Register(hwnd, WM_APPBAR);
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
        geometry = DockGeometry.Fit(work, theme, pins, others, scale, preferences.Position, preferences.Hide != HideWhen.Never, Words.RightToLeft, IsSeparator);

        Box at = geometry.OnScreen(work);
        placed = new RECT { Left = at.X, Top = at.Y, Right = at.Right, Bottom = at.Bottom };
        SetWindowPos(hwnd, -1, at.X, at.Y, at.Width, at.Height, SWP_NOACTIVATE);
        SetClickArea(Enlarged);

        var style = keepIcons ? iconStyle : new IconStyle((int)Math.Ceiling(geometry.IconSize * Math.Max(2, theme.Magnification)), // halved, an icon stays sharp
             preferences.IconPack, theme.IsDark, preferences.IconEdition);
        List<string> targets = model.Items.Select(i => i.Target).ToList();
        // In a new style every icon is loaded again; the old ones stay visible until then.
        List<string> missing = targets.Where(t => style != iconStyle || !renderer.HasIcon(t)).ToList();
        if (style != iconStyle) { iconStyle = style; renderer.ForgetIconsExcept(targets); }
        renderer.Build(geometry, model.Items, geometry.Upright ? at.Y : geometry.Mirrored ? -at.Right : at.X, Animations);
        if (tucked) { renderer.Slide(HiddenBy, false); renderer.Rest(); }
        WatchBin();
        foreach (string t in missing) { if (!PinTarget.IsSeparator(t)) LoadIcon(t, style); LoadDetails(t); }
        FollowPointer();
        if (Focused is { } target) Focus(model.Items.Any(i => i.Target == target) ? target : model.Items.FirstOrDefault()?.Target);
        if (access != null) ScreenReader.ItemsChanged(access);
        docks.LookSoon(); // a longer dock may reach a window
    }

    bool IsSeparator(int index) => PinTarget.IsSeparator(model.Items[index].Target);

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
        shell.Run(() =>
        {
            IconImage image = icons.Load(target, style, chosen, empty => queue.TryEnqueue(() => binEmpty = empty));
            queue.TryEnqueue(() => Guard(() => { if (!disposed && style == iconStyle) renderer.SetIcon(target, image); }));
        });
    }

    void ChooseIcon(string target)
    {
        string? path = null;
        WithFile(() => path = Dialogs.OpenPicture(hwnd, Words.Of("dialog.icon")));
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
        docks.ReloadIcons(app);
    }

    public void ReloadIcons(IReadOnlyList<string> targets)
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
                if (!dragging && hovered == target && preview?.Target != target && !PinTarget.IsSeparator(target)) renderer.ShowLabel(target, name, Animations);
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
    object? access; // an ItemsAccess, once a screen reader has asked

    public string Title => Words.Of("dock.title");
    public IReadOnlyList<string> Targets => model.Items.Select(i => i.Target).ToList();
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
        else if (geometry.Mirrored && key is 0x25 or 0x27) key = 0x4C - key; // the first item is at the right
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
        if (all.Skip(at + 1).Concat(all.Take(at + 1)).FirstOrDefault(t => !PinTarget.IsSeparator(t) && names.GetValueOrDefault(t, "").StartsWith(letter.ToString(), StringComparison.CurrentCultureIgnoreCase)) is { } next) Focus(next);
    }

    public bool IsLine(string target) => PinTarget.IsSeparator(target);

    /// <summary>What a screen reader says for an item.</summary>
    public string Describe(string target)
    {
        string name = names.GetValueOrDefault(target, Path.GetFileNameWithoutExtension(target));
        if (PinTarget.IsBin(target)) return Words.Of(binEmpty ? "dock.bin.empty" : "dock.bin.full", name);
        string text = (model.Items.FirstOrDefault(i => i.Target == target)?.Windows.Count ?? 0) switch { 0 => name, 1 => Words.Of("dock.window", name), var n => Words.Of("dock.windows", name, n) };
        return !badges.TryGetValue(target, out Badge badge) ? text : badge.Count > 0 ? Words.Of("dock.unread", text, badge.Text) : Words.Of("dock.attention", text);
    }

    /// <summary>Where an item is on the screen, at its normal size.</summary>
    public Box Bounds(int index)
    {
        DockSlot slot = geometry.Layout.Slots[index];
        int left = (int)(geometry.BarLeft + slot.Center - slot.Width / 2);
        Box b = geometry.Area(left, (int)geometry.BarTop, left + (int)slot.Width, (int)(geometry.BarTop + geometry.BarHeight));
        return b with { X = placed.Left + b.X, Y = placed.Top + b.Y };
    }

    /// <summary>Where the app of a window is on this dock, or null.</summary>
    public GenieIcon? IconOf(nint window) => model.Items.ToList().FindIndex(i => i.Windows.Contains(window)) is >= 0 and var index ? new(Screen.Area, Bounds(index), geometry.Position, hwnd) : null;

    /// <summary>Opens an item for a screen reader, which must not wait for it.</summary>
    public void OpenSoon(string target) => queue.TryEnqueue(() => Guard(() =>
    {
        if (!disposed && model.Items.FirstOrDefault(i => i.Target == target) is { } item) Click(item);
    }));

    // ---------- hiding ----------

    /// <summary>How far the dock goes to be out of sight.</summary>
    float HiddenBy => geometry.Depth - geometry.BarTop;

    bool MayHide => !docks.Wanted && (preferences.Hide == HideWhen.Always || preferences.Hide == HideWhen.Overlapped && overlapped);

    /// <summary>The group wants the docks to be seen, or no longer does.</summary>
    public void FollowWanted()
    {
        if (disposed || preferences.Hide == HideWhen.Never) return;
        if (docks.Wanted) Reveal(); else HideSoon();
    }

    /// <summary>Takes in where the windows are now.</summary>
    public void SeeWindows(List<Box> windows)
    {
        if (disposed) return;
        Box bar = geometry.Bar;
        bar = bar with { X = placed.Left + bar.X, Y = placed.Top + bar.Y };
        bool now = windows.Any(bar.Overlaps);
        if (now == overlapped) return;
        overlapped = now;
        if (preferences.Hide != HideWhen.Overlapped) return;
        if (now) HideSoon(); else Reveal();
    }

    void HideSoon()
    {
        if (MayHide && !tucked) SetTimer(hwnd, HideTimer, (uint)preferences.HideDelay, 0);
    }

    /// <summary>Hides the dock if it is not in use. While something is open or being dragged, the timer asks again.</summary>
    void TryHide()
    {
        if (!MayHide || hovering || tucked) { KillTimer(hwnd, HideTimer); return; } // PointerLeft starts it again
        if (dragging || dropping || showingOff || menuOpen || pressed != null || preview != null || Focused != null) { SetTimer(hwnd, HideTimer, (uint)Math.Max(preferences.HideDelay, 250), 0); return; } // a short delay would ask all the time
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
        SetTimer(hwnd, RevealTimer, (uint)preferences.ShowDelay, 0);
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
        if (target != null && target != preview?.Target && !PinTarget.IsSeparator(target) && names.TryGetValue(target, out string? name)) renderer.ShowLabel(target, name, Animations);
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
        preview.Chosen += window => { ClosePreview(); docks.Activate(window); };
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
        geometry = geometry with { Layout = geometry.Layout.Regroup(model.Pins.Count, model.Items.Count - model.Pins.Count, IsSeparator) };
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
            renderer.ShowLabel(target, Words.Of("dock.recycle"), Animations);
            return DropKind.Recycle;
        }
        renderer.ShowLabel(target, Words.Of("dock.openWith", names.GetValueOrDefault(target) ?? Words.Of("app.this")), Animations);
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

    public static bool Animations => SystemParametersInfoW(0x1042, 0, out int on, 0) && on != 0; // SPI_GETCLIENTAREAANIMATION

    void Click(DockItem item)
    {
        if (PinTarget.IsSeparator(item.Target)) return;
        if (PinTarget.IsLauncher(item.Target)) { docks.OpenLauncher(Screen); return; }
        nint front = GetForegroundWindow();
        ClickAction action = DockModel.Click(item, IsIconic(front) ? 0 : front); // Windows can leave a minimized window in front
        switch (action.Kind)
        {
            case ClickKind.Launch:
                Start(item.Target, () => Launcher.Open(FollowUpdate(item.Target)));
                break;
            case ClickKind.Minimize: docks.Minimize(action.Window); break;
            case ClickKind.Activate: docks.Activate(action.Window); break;
        }
    }

    /// <summary>Starts something off the UI thread, and says why if that fails.</summary>
    public void Start(string what, Action start) => shell.Run(() =>
    {
        try { start(); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { } // the user said no to Windows' question
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            string reason = ex is Win32Exception w ? new Win32Exception(w.NativeErrorCode).Message : ex.Message;
            Log.Write($"could not open {what}: {reason}");
            queue.TryEnqueue(() => { if (!disposed) Dialogs.Error(hwnd, Words.Of("error.open", what, reason)); });
        }
    });

    const int FirstCard = 30, FirstHide = 40, FirstPosition = 50, FirstScreen = 60, FirstPack = 100, FirstTheme = 300, FirstLanguage = 1000; // menu ids from here on are widgets to add, ways to hide, positions, screens, icon packs, themes and languages

    const int FirstWindow = 30, MaxWindows = 15; // menu ids for an app's windows

    /// <summary>An item's menu is only about that item. What is about the whole Dock is in the menu of its empty parts, and in Settings.</summary>
    /// <param name="keys">Opened from the keyboard, so it goes beside the item instead of the pointer.</param>
    /// <param name="x">Where the click was, for the menu of the Dock itself.</param>
    void ShowMenu(string? target, bool keys = false, int x = 0)
    {
        if (Menus.IsOpen) return;
        if (target != null) ShowItemMenu(target, keys); else ShowDockMenu(x);
    }

    void ShowItemMenu(string target, bool keys)
    {
        ClosePreview();
        Reveal();
        bool pinned = model.Pins.Contains(target, StringComparer.OrdinalIgnoreCase), line = PinTarget.IsSeparator(target);
        IReadOnlyList<nint> windows = model.Items.FirstOrDefault(i => i.Target == target)?.Windows.Order().Take(MaxWindows).ToList() ?? [];
        nint menu = CreatePopupMenu();
        for (int i = 0; i < windows.Count; i++)
            if (PreviewWindow.Title(windows[i]) is { Length: > 0 } title) AppendMenuW(menu, 0, FirstWindow + i, (title.Length > 60 ? title[..60] + "..." : title).Replace("&", "&&"));
        if (windows.Count > 0) AppendMenuW(menu, 0x800, 0, ""); // separator
        AppendMenuW(menu, 0, 2, Words.Of(line ? "menu.removeSeparator" : pinned ? "menu.unpin" : "menu.pin"));
        if (PinTarget.IsBin(target)) AppendMenuW(menu, binEmpty ? 1u : 0, 15, Words.Of("menu.emptyBin")); // 1: grayed
        if (!line) AppendMenuW(menu, 0, 9, Words.Of("menu.chooseIcon"));
        if (preferences.ChosenIcon(target) != null) AppendMenuW(menu, 0, 10, Words.Of("menu.originalIcon"));
        AppendMenuW(menu, 0x800, 0, "");
        AppendMenuW(menu, 0, 11, Words.Of("menu.settings"));
        GetCursorPos(out POINT at);
        if (keys && model.Items.ToList().FindIndex(i => i.Target == target) is >= 0 and var index)
        {
            Box b = Bounds(index);
            at = new POINT { X = preferences.Position == DockPosition.Left || geometry.Mirrored ? b.Right : b.X, Y = preferences.Position == DockPosition.Bottom ? b.Y : b.Bottom };
        }
        int chosen = Choose(menu, at);
        if (disposed) return;
        if (chosen >= FirstWindow && chosen < FirstWindow + windows.Count) docks.Activate(windows[chosen - FirstWindow]);
        if (chosen == 15) RecycleBin.Empty(hwnd);
        if (chosen == 9) ChooseIcon(target);
        if (chosen == 10) UseIcon(target, null);
        if (chosen == 11) docks.OpenSettings();
        if (chosen != 2) return;
        if (pinned) model.Unpin(target); else model.Pin(target);
        Arrange();
        SavePins();
    }

    /// <returns>The choice, or 0.</returns>
    int Choose(nint menu, POINT at)
    {
        SetForegroundWindow(hwnd); // or the menu would stay open when clicking elsewhere
        menuOpen = true;
        int chosen = Menus.Show(menu, 0x20, at.X, at.Y, hwnd); // open upwards
        menuOpen = false;
        DestroyMenu(menu);
        return chosen;
    }

    void ShowDockMenu(int x)
    {
        int between = geometry.Layout.Drop(x - geometry.BarLeft, model.Pins.Count, _ => false).Insert; // the pins around the click
        ClosePreview();
        Reveal();
        nint menu = CreatePopupMenu();
        nint addMenu = CreatePopupMenu(); // destroyed with the main menu, like the others below
        AppendMenuW(addMenu, 0, 12, Words.Of("menu.add.file"));
        AppendMenuW(addMenu, 0, 13, Words.Of("menu.add.folder"));
        AppendMenuW(addMenu, 0, 14, Words.Of("menu.add.link"));
        AppendMenuW(addMenu, 0, 26, Words.Of("menu.add.taskbar"));
        if (!model.Pins.Any(PinTarget.IsLauncher)) AppendMenuW(addMenu, 0, 20, Words.Of("menu.add.launcher"));
        if (!model.Pins.Any(PinTarget.IsBin)) AppendMenuW(addMenu, 0, 16, Words.Of("menu.add.bin"));
        AppendMenuW(addMenu, 0, 25, Words.Of("separator"));
        AppendMenuW(menu, 0x10, addMenu, Words.Of("menu.add")); // 0x10: submenu
        IReadOnlyList<ThemeEntry> themes = preferences.Themes;
        nint themeMenu = CreatePopupMenu(), profileMenu = CreatePopupMenu();
        AppendMenuW(themeMenu, preferences.MatchWindows ? 8u : 0, 7, Words.Of("menu.theme.match"));
        AppendMenuW(themeMenu, 0x800, 0, "");
        for (int i = 0; i < Math.Min(themes.Count, FirstLanguage - FirstTheme); i++)
            AppendMenuW(themeMenu, themes[i].Id.Equals(preferences.ThemeId, StringComparison.OrdinalIgnoreCase) ? 8u : 0, FirstTheme + i, themes[i].Name.Replace("&", "&&"));
        AppendMenuW(profileMenu, 0, 4, Words.Of("menu.profile.export"));
        AppendMenuW(profileMenu, 0, 5, Words.Of("menu.profile.import"));
        AppendMenuW(menu, 0x10, themeMenu, Words.Of("menu.theme"));
        AppendMenuW(menu, 0x10, profileMenu, Words.Of("menu.profile"));
        IReadOnlyList<IconPackEntry> packs = icons.Packs.List();
        string pack = icons.Packs.InUse(preferences.IconPack);
        nint iconMenu = CreatePopupMenu();
        AppendMenuW(iconMenu, pack == "" ? 8u : 0, 8, Words.Of("menu.icons.own"));
        AppendMenuW(iconMenu, 0x800, 0, "");
        for (int i = 0; i < Math.Min(packs.Count, FirstTheme - FirstPack); i++)
            AppendMenuW(iconMenu, packs[i].Id.Equals(pack, StringComparison.OrdinalIgnoreCase) ? 8u : 0, FirstPack + i, packs[i].Name.Replace("&", "&&"));
        AppendMenuW(iconMenu, 0x800, 0, "");
        AppendMenuW(iconMenu, 0, 22, Words.Of("menu.icons.new"));
        AppendMenuW(iconMenu, 0, 23, Words.Of("menu.icons.folder"));
        AppendMenuW(menu, 0x10, iconMenu, Words.Of("menu.icons"));
        nint positionMenu = CreatePopupMenu();
        foreach (DockPosition p in Enum.GetValues<DockPosition>()) AppendMenuW(positionMenu, preferences.Position == p ? 8u : 0, FirstPosition + (int)p, PositionName(p));
        AppendMenuW(menu, 0x10, positionMenu, Words.Of("menu.position"));
        List<string> screenIds = [Screen.MainScreen, Screen.AllScreens];
        if (Screens.List() is { Count: > 1 } screens)
        {
            nint screenMenu = CreatePopupMenu();
            AddScreen(Words.Of("screen.main"), 0);
            AddScreen(Words.Of("screen.all"), 1);
            AppendMenuW(screenMenu, 0x800, 0, "");
            foreach (Screen s in screens.Take(FirstPack - FirstScreen - 2))
            {
                screenIds.Add(s.Id);
                AddScreen(s.Name, screenIds.Count - 1);
            }
            AppendMenuW(menu, 0x10, screenMenu, Words.Of("menu.screen"));

            void AddScreen(string name, int i) => AppendMenuW(screenMenu, screenIds[i].Equals(preferences.Screen, StringComparison.OrdinalIgnoreCase) ? 8u : 0, FirstScreen + i, name);
        }
        nint hideMenu = CreatePopupMenu();
        AppendMenuW(hideMenu, preferences.Hide == HideWhen.Never ? 8u : 0, FirstHide, Words.Of("hide.never"));
        AppendMenuW(hideMenu, preferences.Hide == HideWhen.Overlapped ? 8u : 0, FirstHide + 1, Words.Of("hide.overlapped"));
        AppendMenuW(hideMenu, preferences.Hide == HideWhen.Always ? 8u : 0, FirstHide + 2, Words.Of("hide.always"));
        AppendMenuW(menu, 0x10, hideMenu, Words.Of("menu.hide"));
        AppendMenuW(menu, preferences.HideTaskbar ? 8u : 0, 19, Words.Of("menu.taskbar"));
        AppendMenuW(menu, preferences.MenuBar ? 8u : 0, 21, Words.Of("menu.bar"));
        nint widgetMenu = CreatePopupMenu();
        AppendMenuW(widgetMenu, preferences.Cards.Count == 0 ? 1u : preferences.Widgets ? 8u : 0, 27, Words.Of("menu.widgets.show")); // grayed; ticked
        AppendMenuW(widgetMenu, 0x800, 0, "");
        foreach (CardKind kind in Enum.GetValues<CardKind>()) AppendMenuW(widgetMenu, 0, FirstCard + (int)kind, Words.Of("menu.widgets.add", Card.NameOf(kind)));
        AppendMenuW(menu, 0x10, widgetMenu, Words.Of("menu.widgets"));
        AppendMenuW(menu, preferences.Previews ? 8u : 0, 6, Words.Of("menu.previews"));
        AppendMenuW(menu, preferences.Badges ? 8u : 0, 18, Words.Of("menu.badges"));
        List<LanguageEntry> languages = [new("", Words.Of("language.windows")), .. docks.Languages.List()];
        nint languageMenu = CreatePopupMenu();
        for (int i = 0; i < languages.Count; i++)
        {
            AppendMenuW(languageMenu, languages[i].Id.Equals(preferences.Language, StringComparison.OrdinalIgnoreCase) ? 8u : 0, FirstLanguage + i, languages[i].Name.Replace("&", "&&"));
            if (i == 0) AppendMenuW(languageMenu, 0x800, 0, "");
        }
        AppendMenuW(menu, 0x10, languageMenu, Words.Of("menu.language"));
        bool startup = Startup.Enabled;
        AppendMenuW(menu, startup ? 8u : 0, 3, Words.Of("menu.startup")); // 8: ticked
        AppendMenuW(menu, 0x800, 0, "");
        if (docks.NewVersion is { } version) AppendMenuW(menu, 0, 24, Words.Of("menu.update", version));
        AppendMenuW(menu, 0, 11, Words.Of("menu.settings"));
        AppendMenuW(menu, 0, 1, Words.Of("menu.quit"));
        GetCursorPos(out POINT at);
        int chosen = Choose(menu, at);
        if (chosen == 1) DestroyWindow(hwnd);
        if (chosen == 3) { Startup.Set(!startup); Log.Write($"start with Windows: {!startup}"); }
        if (disposed) return;
        if (chosen == 4) WithFile(() => ProfileFiles.Export(hwnd, preferences));
        if (chosen == 5) ImportProfile();
        if (chosen == 6) preferences.SetPreviews(!preferences.Previews);
        if (chosen is >= FirstPosition and < FirstScreen)
        {
            preferences.SetPosition((DockPosition)(chosen - FirstPosition));
            docks.ForEach(d => d.UsePreferences());
        }
        if (chosen is >= FirstScreen and < FirstPack)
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
        if (chosen == 21)
        {
            preferences.SetMenuBar(!preferences.MenuBar);
            docks.FollowMenuBar();
        }
        if (chosen == 27) docks.ShowCards(!preferences.Widgets);
        if (chosen is >= FirstCard and < FirstHide) docks.AddCard((CardKind)(chosen - FirstCard), Screen);
        if (chosen is >= FirstHide and < FirstPosition)
        {
            preferences.SetHide((HideWhen)(chosen - FirstHide));
            docks.FollowMoves();
            docks.ForEach(d => d.UsePreferences());
        }
        if (chosen == 11) docks.OpenSettings();
        if (chosen == 12) Add(() => Dialogs.OpenFile(hwnd, Words.Of("dialog.file")));
        if (chosen == 13) Add(() => Dialogs.OpenFolder(hwnd, Words.Of("dialog.folder")));
        if (chosen == 14) Add(() => PinTarget.FindLink(Clipboard.Text(hwnd)) ?? throw new IOException(Words.Of("error.link")));
        if (chosen == 16) Add(() => PinTarget.RecycleBin);
        if (chosen == 24) docks.OpenSettings(SettingsProcess.UpdateArgument);
        if (chosen == 26) docks.OpenSettings(SettingsProcess.TaskbarPinsArgument);
        if (chosen == 20) Add(() => PinTarget.Launcher);
        if (chosen == 25)
        {
            model.PinAt(between, [PinTarget.NewSeparator(model.Pins)]);
            Arrange();
            SavePins();
        }
        bool packChosen = chosen == 8 || chosen is >= FirstPack and < FirstTheme;
        if (packChosen)
        {
            preferences.SetIconPack(chosen == 8 ? "" : packs[chosen - FirstPack].Id);
            docks.ForEach(d => d.Arrange());
        }
        if (chosen == 22) docks.Run(Words.Of("menu.icons"), () => Launcher.Open(icons.Packs.Create(preferences.Pins)));
        if (chosen == 23) docks.Run(Words.Of("menu.icons"), () => Launcher.Open(Directory.CreateDirectory(icons.Packs.UserFolder).FullName));
        if (chosen == 7)
        {
            preferences.SetMatchWindows(!preferences.MatchWindows);
            docks.ForEach(d => d.UsePreferences());
        }
        if (chosen >= FirstLanguage)
        {
            preferences.SetLanguage(languages[chosen - FirstLanguage].Id);
            docks.FollowLanguage();
            return;
        }
        if (chosen >= FirstTheme && preferences.UseTheme(themes[chosen - FirstTheme].Id)) docks.ForEach(d => d.UsePreferences());
        if (chosen == 7 || packChosen || chosen >= FirstTheme) docks.FollowMenuBar();
        if (chosen == 7 || chosen >= FirstTheme) docks.FollowCards();
    }

    static string PositionName(DockPosition position) => position switch
    {
        DockPosition.Left => Words.Of("menu.position.left"), DockPosition.Right => Words.Of("menu.position.right"), _ => Words.Of("menu.position.bottom"),
    };

    /// <summary>The language has changed.</summary>
    public void UseLanguage()
    {
        if (disposed) return;
        names.Clear(); // a few of them are OpalShell's own
        foreach (DockItem item in model.Items) LoadDetails(item.Target);
        UsePreferences();
    }

    public bool HasPin(InstalledApp app) => model.PinOf(app.Target, app.Program) != null;

    /// <summary>Pins an app after the others, or unpins it.</summary>
    public void SetPin(InstalledApp app, bool pinned)
    {
        if (disposed || dragging || HasPin(app) == pinned) return;
        if (app.Program != null) model.SetProgram(app.Target, app.Program); // so that its windows join at once
        if (pinned) model.Pin(app.Target); else model.Unpin(model.PinOf(app.Target, app.Program)!);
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
        docks.FollowLauncher();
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

    void ImportProfile() => WithFile(() =>
    {
        if (!ProfileFiles.Import(hwnd, preferences, Log.Write) || disposed) return;
        docks.ForEach(d => d.UsePreferences());
        docks.FollowLauncher();
        docks.FollowMenuBar();
        docks.FollowCards();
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

    static nint Route(nint h, uint message, nint w, nint l) =>
        open.TryGetValue(h, out DockWindow? dock) ? dock.Receive(h, message, w, l) : DefWindowProcW(h, message, w, l); // being created or destroyed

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
                case WM_RBUTTONUP: if (!dragging) ShowMenu(ItemAt(x, y, icon: true), x: x); break;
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
                case WM_APPBAR when w == AppBar.FullScreen: fullScreen.Follow(l != 0); break;
                case WM_TIMER when w == CoverTimer: fullScreen.Check(); break;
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
                case Hotkey.Message: docks.ShortcutPressed((int)w); break;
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
                        AppBar.Register(hwnd, WM_APPBAR);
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

    /// <param name="icon">Not beside it: the space between icons is the Dock's own.</param>
    string? ItemAt(int x, int y, bool icon = false) => !tucked && InDock(x, y) && (icon ? geometry.Layout.IconAt(x - geometry.BarLeft) : geometry.Layout.HitTest(x - geometry.BarLeft)) is >= 0 and var i ? model.Items[i].Target : null;

    static void Guard(Action action) => Log.Guard(action);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        open.Remove(hwnd);
        ClosePreview();
        drops?.Dispose();
        binWatcher?.Dispose();
        AppBar.Remove(hwnd);
        renderer.Dispose();
    }
}
