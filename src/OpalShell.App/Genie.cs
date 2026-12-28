using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>Where a window can fly to: its icon on one dock.</summary>
/// <param name="Screen">The whole screen of that dock.</param>
readonly record struct GenieIcon(Box Screen, Box Place, DockPosition Side, nint Dock);

/// <summary>
/// The genie effect: a window bends into its icon when it is minimized, and comes back out of it. It has a thread of its own, so
/// the Dock never waits for it. A window that is minimized with its own button is gone at once, so its picture is made when the
/// pointer reaches the button or, if the user wants that, when the Windows key goes down. Whatever goes wrong, the window is still minimized or brought back, only without the effect.
/// </summary>
sealed class Genie : IDisposable
{
    const int MostPacked = 64 << 20; // bytes, for all pictures together
    static readonly TimeSpan patience = TimeSpan.FromMilliseconds(300); // a slow program gets no effect
    const int Fresh = 300; // milliseconds: while the pointer moves on the button, an older picture is made again

    /// <summary>The picture of a minimized window, for the way back. It is only ever in memory.</summary>
    sealed class Kept(WindowPicture picture)
    {
        public Box At => picture.At;
        IconImage? raw = picture.Image;
        byte[]? packed;
        public long Bytes => packed?.Length ?? 0;
        public void Pack(byte[] bytes) => (packed, raw, picture) = (bytes, null, picture with { Image = new(picture.Image.Width, picture.Image.Height, []) });
        public IconImage Read() => raw is { } image ? image : picture.Image with { Pixels = WindowPixels.Unpack(packed!, picture.Image.Width * picture.Image.Height * 4) };
    }

    /// <summary>Continues what waited on the effect's own thread.</summary>
    sealed class Context(DispatcherQueue queue) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback what, object? state) => queue.TryEnqueue(() => Log.Guard(() => what(state)));
    }

    readonly DispatcherQueue queue;
    GenieLayer? layer; // all of these belong to the effect's thread
    readonly Dictionary<nint, Kept> kept = [];
    int flights;
    nint current, returning; // the window of the last flight; the one that is on its way back
    volatile bool disposed;

    /// <summary>The picture of a window that may be minimized next. It is already in the layer, but not seen.</summary>
    sealed record Prepared(nint Window, WindowPicture Picture, Box? Place, long At);
    readonly Func<nint, Task<List<GenieIcon>>> iconsOf;
    Prepared? prepared;
    MinimizeWatch? watch;
    DispatcherQueueTimer? soon, rest; // to look where the pointer is; to forget the picture if nothing happens
    bool looking;
    MinimizeKeyWatch? keys;
    long keysUntil, staysUntil; // the time until which the window in use may be minimized with the keyboard; until which it surely isn't

    /// <param name="iconsOf">The icons of a window, on every dock. Called on the effect's thread.</param>
    public Genie(Func<nint, Task<List<GenieIcon>>> iconsOf)
    {
        this.iconsOf = iconsOf;
        var ready = new TaskCompletionSource<DispatcherQueue>();
        var thread = new Thread(() => Work(ready)) { IsBackground = true, Name = "genie" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        queue = ready.Task.GetAwaiter().GetResult(); // takes about a millisecond: the slow part comes after it
    }

    void Work(TaskCompletionSource<DispatcherQueue> ready)
    {
        try
        {
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new() { Size = 12, ThreadType = 2, ApartmentType = 0 }, out _));
            var own = DispatcherQueue.GetForCurrentThread();
            SynchronizationContext.SetSynchronizationContext(new Context(own));
            ready.SetResult(own);
        }
        catch (Exception ex) { ready.TrySetException(ex); return; }
        Log.Guard(() => { layer = new GenieLayer(); Watch(); }); // without it, windows are minimized as usual
        while (GetMessageW(out MSG message, 0, 0, 0) > 0)
        {
            if (message.Message == MinimizeKeyWatch.Message) Log.Guard(() => keys?.Receive(message.L));
            DispatchMessageW(message);
        }
        watch?.Dispose();
        keys?.Dispose();
        Log.Guard(() => layer?.Dispose());
    }

    /// <param name="icons">Of that window, on every dock.</param>
    public void Minimize(nint window, IReadOnlyList<GenieIcon> icons)
    {
        if (disposed || !queue.TryEnqueue(() => _ = Send(window, icons))) WindowCommands.Minimize(window);
    }

    /// <summary>Brings a minimized window back and gives it the keyboard.</summary>
    public void Restore(nint window, IReadOnlyList<GenieIcon> icons)
    {
        if (disposed || !queue.TryEnqueue(() => _ = Return(window, icons))) BringBack(window);
    }

    /// <summary>Forgets the windows that have been closed, or brought back in another way.</summary>
    public void Tidy() => queue.TryEnqueue(() =>
    {
        foreach (nint window in kept.Keys.Where(w => w != current && !IsIconic(w)).ToList()) kept.Remove(window);
    });

    static void BringBack(nint window)
    {
        if (IsIconic(window)) WindowCommands.Restore(window);
        SetForegroundWindow(window);
    }

    /// <summary>Ends the flight that is under way, and starts to count another.</summary>
    int Begin(nint window)
    {
        Forget();
        layer?.Finish();
        layer?.Hide();
        current = window;
        return ++flights;
    }

    /// <summary>Takes the picture off the screen, unless another flight has begun meanwhile.</summary>
    void End(int flight, nint window)
    {
        if (flight == flights) { layer?.Hide(); current = 0; soon?.Start(); } // the next window can have its button there
        if (current != window) WindowPicture.Animate(window, true);
    }

    static GenieIcon? Near(IReadOnlyList<GenieIcon> icons, Box window)
    {
        foreach (GenieIcon icon in icons) if (icon.Screen.Contains(window.X + window.Width / 2, window.Y + window.Height / 2)) return icon;
        return null;
    }

    static IconImage Turned(IconImage image, DockPosition side) => side == DockPosition.Bottom ? image : new(image.Height, image.Width, WindowPixels.Turn(image.Pixels, image.Width, image.Height, side));

    async Task Send(nint window, IReadOnlyList<GenieIcon> icons)
    {
        if (window == current) return; // a second click
        int flight = Begin(window);
        bool sent = false;
        try
        {
            if (layer == null || !DockWindow.Animations || icons.Count == 0) return;
            Task<WindowPicture?> taking = Task.Run(() => WindowPicture.Take(window));
            if (await Task.WhenAny(taking, Task.Delay(patience)) != taking || await taking is not { } picture || Near(icons, picture.At) is not { } icon) return;
            IconImage rows = await Task.Run(() => Turned(picture.Image, icon.Side));
            if (flight != flights) return;
            layer.Show(rows, picture.At, icon, away: false);
            WindowPicture.Animate(window, false);
            await Task.Run(() => { WindowPicture.WaitForScreen(); WindowPicture.WaitForScreen(); }); // now the picture covers the window
            WindowCommands.Minimize(window);
            sent = true;
            if (!await Until(() => IsIconic(window))) return; // it doesn't want to
            await Land(window, picture, flight, flight == flights ? layer.Fly(away: true) : Task.CompletedTask);
        }
        catch (Exception ex) { Log.Error(ex); }
        finally
        {
            if (!sent) WindowCommands.Minimize(window);
            End(flight, window);
        }
    }

    /// <summary>Waits for the picture of a minimized window to reach the icon, and keeps it for the way back.</summary>
    async Task Land(nint window, WindowPicture picture, int flight, Task flying)
    {
        var mine = kept[window] = new Kept(picture);
        await flying;
        if (flight == flights) layer?.Hide();
        byte[] packed = await Task.Run(() => WindowPixels.Pack(picture.Image.Pixels));
        if (!kept.TryGetValue(window, out Kept? still) || still != mine) return;
        mine.Pack(packed);
        foreach (nint old in kept.Keys.ToList()) if (old != window && kept.Values.Sum(k => k.Bytes) > MostPacked) kept.Remove(old);
    }

    // ---------- the window's own button, and the keyboard ----------

    void Watch()
    {
        var own = DispatcherQueue.GetForCurrentThread();
        (soon, rest) = (own.CreateTimer(), own.CreateTimer());
        (soon.Interval, soon.IsRepeating, rest.Interval, rest.IsRepeating) = (TimeSpan.FromMilliseconds(30), false, TimeSpan.FromSeconds(10), false);
        soon.Tick += (_, _) => { if (looking) soon.Start(); else _ = Look(); };
        rest.Tick += (_, _) => Forget();
        watch = new(() => { if (!soon.IsRunning) soon.Start(); }, window => Log.Guard(() => Gone(window)));
    }

    /// <summary>Whether to listen for the keys that minimize a window.</summary>
    public void HearKeys(bool on) => queue.TryEnqueue(() => Log.Guard(() =>
    {
        if (!on || layer == null) { keys?.Dispose(); keys = null; keysUntil = 0; }
        else keys ??= new(layer.Handle, Hear);
    }));

    void Hear(MinimizeKey key)
    {
        switch (key)
        {
            case MinimizeKey.Ready:
                keysUntil = long.MaxValue;
                if (looking) soon!.Start(); else _ = Look(); // there is hardly a tenth of a second
                break;
            case MinimizeKey.Done:
                keysUntil = Environment.TickCount64 + 400; // Windows may still be about to minimize it
                soon!.Start();
                break;
            case MinimizeKey.Other or MinimizeKey.Down when key == MinimizeKey.Other || WindowCommands.IsMaximized(GetForegroundWindow()):
                staysUntil = Environment.TickCount64 + 400; // it is moved, maximized or restored, and Windows' own animation should play
                Forget();
                break;
        }
    }

    /// <summary>The window in use, while the Windows key is down and shortly after; or 0.</summary>
    nint ByKeys()
    {
        if (keysUntil == long.MaxValue && !MinimizeKeyWatch.IsWindowsKeyDown) keysUntil = Environment.TickCount64 + 400;
        if (Environment.TickCount64 >= keysUntil) return 0;
        if (keysUntil != long.MaxValue) soon!.Start(); // to look again until the time is over
        nint window = GetForegroundWindow();
        return WindowCommands.CanMinimize(window) ? window : 0;
    }

    /// <summary>Makes a picture ready if the pointer is on a minimize button, or the Windows key is down.</summary>
    async Task Look()
    {
        if (disposed || layer == null || current != 0 || !DockWindow.Animations || MinimizeWatch.Pressed) return; // in a flight, or a button is held down
        looking = true;
        try
        {
            int flight = flights;
            nint window = ByKeys();
            if (window != 0 && Environment.TickCount64 < staysUntil) { soon!.Start(); return; }
            if (window == 0) window = await Task.Run(MinimizeWatch.Under);
            if (flight != flights) return;
            Box? place = window == 0 ? null : WindowPicture.PlaceOf(window);
            if (window == 0 || window != prepared?.Window || place != prepared.Place) Forget();
            if (window == 0 || prepared != null && Environment.TickCount64 - prepared.At < Fresh) return;
            Task<WindowPicture?> taking = Task.Run(() => WindowPicture.Take(window));
            if (await Task.WhenAny(taking, Task.Delay(patience)) != taking || await taking is not { } picture || Near(await iconsOf(window), picture.At) is not { } icon) return;
            IconImage rows = await Task.Run(() => Turned(picture.Image, icon.Side));
            if (disposed || flight != flights || IsIconic(window) || Environment.TickCount64 < staysUntil) return;
            layer.Show(rows, picture.At, icon, away: false, secret: true);
            WindowPicture.Animate(window, false); // only now: without a picture, Windows' own animation plays
            prepared = new(window, picture, place, Environment.TickCount64);
            watch!.Follow = window;
            rest!.Start();
        }
        catch (Exception ex) { Log.Error(ex); }
        finally { looking = false; }
    }

    /// <summary>The window isn't about to be minimized after all.</summary>
    void Forget()
    {
        if (watch != null) watch.Follow = 0;
        rest?.Stop();
        if (prepared is not { } old) return;
        prepared = null;
        layer?.Hide();
        WindowPicture.Animate(old.Window, true);
    }

    /// <summary>A window begins to minimize. Whoever minimized it, it flies if its picture is ready.</summary>
    void Gone(nint window)
    {
        if (prepared is not { } ready || ready.Window != window || layer == null) return;
        prepared = null;
        watch!.Follow = 0;
        rest?.Stop();
        current = window;
        _ = Leave(window, ready.Picture, ++flights);
    }

    async Task Leave(nint window, WindowPicture picture, int flight)
    {
        try
        {
            layer!.Reveal();
            Task flying = layer.Fly(away: true);
            if (await Until(() => IsIconic(window))) await Land(window, picture, flight, flying);
        }
        catch (Exception ex) { Log.Error(ex); }
        finally { End(flight, window); }
    }

    async Task Return(nint window, IReadOnlyList<GenieIcon> icons)
    {
        if (window == returning) return;
        int flight = Begin(window);
        returning = window;
        try
        {
            if (!kept.Remove(window, out Kept? picture) || layer == null || !DockWindow.Animations || !IsIconic(window) || Near(icons, picture.At) is not { } icon) return;
            IconImage rows = await Task.Run(() => Turned(picture.Read(), icon.Side));
            if (flight != flights) return;
            layer.Show(rows, picture.At, icon, away: true);
            WindowPicture.Animate(window, false);
            await layer.Fly(away: false);
        }
        catch (Exception ex) { Log.Error(ex); }
        finally
        {
            BringBack(window);
            if (returning == window) returning = 0;
            if (flight == flights && await Until(() => !IsIconic(window))) await Task.Delay(120); // it draws itself below its picture
            End(flight, window);
        }
    }

    static async Task<bool> Until(Func<bool> done)
    {
        for (int i = 0; i < 40; i++) { if (done()) return true; await Task.Delay(8); }
        return done();
    }

    public void Dispose()
    {
        disposed = true;
        queue.TryEnqueue(() => { Forget(); layer?.Finish(); kept.Clear(); queue.TryEnqueue(DispatcherQueuePriority.Low, () => PostQuitMessage(0)); });
    }
}
