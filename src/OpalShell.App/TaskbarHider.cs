using System.Diagnostics;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// Keeps the Windows taskbar hidden while the Dock runs. A second OpalShell.exe, the guard, brings it back if the Dock
/// crashes or is stopped by force. The taskbar is never hidden without one.
/// </summary>
sealed class TaskbarHider : IDisposable
{
    public const string GuardArgument = "--guard-taskbar", RestoreArgument = "--restore-taskbar";

    readonly DispatcherQueue queue;
    Process? guard;
    bool hidden, failed, closed;

    public TaskbarHider(DispatcherQueue queue)
    {
        this.queue = queue;
        Log.Guard(() => Taskbar.Restore()); // left behind if the guard was stopped too, or the PC lost power
    }

    public void Set(bool on)
    {
        if (closed) return; // the taskbar's return changes the space on the screen, which leads here again
        if (!on) { failed = false; Stop(); }
        else if (guard == null && !failed)
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!);
            start.ArgumentList.Add(GuardArgument);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            Process started = guard = Process.Start(start)!;
            started.Exited += (_, _) => queue.TryEnqueue(() => Log.Guard(() => Lost(started)));
            started.EnableRaisingEvents = true;
        }
    }

    /// <summary>A guard says that it is watching.</summary>
    public void GuardReady(int id)
    {
        if (guard?.Id != id || hidden) return;
        hidden = true; // first, so that a failure halfway is undone as well
        if (!Taskbar.Hide()) { hidden = false; failed = true; Stop(); }
        Log.Write(hidden ? "the Windows taskbar is hidden" : "the Windows taskbar was not found");
    }

    public void KeepHidden() { if (hidden) Taskbar.KeepHidden(); }

    public void ExplorerRestarted()
    {
        if (hidden) Taskbar.HideAgain(); else Taskbar.Restore();
    }

    void Lost(Process ended)
    {
        if (ended != guard) return;
        Log.Write("the taskbar's guard has stopped, so the taskbar stays visible");
        failed = true;
        Stop();
    }

    void Stop()
    {
        bool restored = !hidden || Taskbar.Restore();
        if (hidden) Log.Write(restored ? "the Windows taskbar is back" : "the Windows taskbar will be back when Explorer is");
        hidden = false;
        if (guard is not { } old) return;
        guard = null;
        if (restored && !old.HasExited) old.Kill(); // otherwise the guard tries again once the Dock has closed
        old.Dispose();
    }

    public void Dispose()
    {
        closed = true;
        Log.Guard(Stop);
    }

    // ---------- the other process ----------

    /// <summary>Waits until the Dock has gone, however that happens, and puts right what it left behind.</summary>
    public static void Guard(int dockId)
    {
        try
        {
            using Process dock = Process.GetProcessById(dockId);
            nint handle = dock.Handle; // from here on, its end can't be missed
            if (FindWindowW(DockWindow.ClassName, null) is not 0 and var window) PostMessageW(window, DockWindow.GuardReady, Environment.ProcessId, 0);
            dock.WaitForExit();
        }
        catch (ArgumentException) { } // it has gone already
        for (int i = 0; i < 120 && !Taskbar.Restore(dockId); i++) Thread.Sleep(1000); // Explorer may be restarting
    }

    /// <summary>For someone left without a taskbar. The running Dock, if any, stops hiding it.</summary>
    public static void RestoreNow()
    {
        if (FindWindowW(DockWindow.ClassName, null) is not 0 and var dock) PostMessageW(dock, DockWindow.ShowTaskbar, 0, 0);
        Taskbar.Restore();
        Taskbar.Show();
    }
}
