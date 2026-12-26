using System.ComponentModel;
using System.Runtime.InteropServices;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

public enum PowerAction { Lock, SignOut, Sleep, Hibernate, Restart, ShutDown }

public static class Power
{
    /// <summary>What this PC can do.</summary>
    public static IReadOnlyList<PowerAction> Available()
    {
        var (sleep, modern, hibernate) = Abilities();
        return Enum.GetValues<PowerAction>().Where(a => a switch { PowerAction.Sleep => sleep || modern, PowerAction.Hibernate => hibernate, _ => true }).ToList();
    }

    static (bool Sleep, bool Modern, bool Hibernate) Abilities()
    {
        var can = new byte[128]; // SYSTEM_POWER_CAPABILITIES: single bytes up to here
        if (!GetPwrCapabilities(can)) return default;
        return (can[3] + can[4] + can[5] > 0, can[20] != 0, can[6] != 0 && can[8] != 0); // S1 to S3; AoAc; S4 and its file
    }

    /// <summary>
    /// Does it, as the Start menu would. Nothing is forced: an app with unsaved work can hold up signing out and turning off.
    /// Returns after waking up, if the PC sleeps: call it from a ShellWorker.
    /// </summary>
    /// <exception cref="Win32Exception">Windows refused.</exception>
    public static void Do(PowerAction action)
    {
        const uint signOut = 0, restart = 2, turnOff = 8, fastStart = 0x400000, planned = 0x80000000; // the last is the reason: other, planned
        if (action is not (PowerAction.Lock or PowerAction.SignOut)) Allow();
        switch (action)
        {
            case PowerAction.Lock: Check(LockWorkStation()); break;
            case PowerAction.SignOut: Check(ExitWindowsEx(signOut, planned)); break;
            case PowerAction.Restart: Check(ExitWindowsEx(restart, planned)); break;
            case PowerAction.ShutDown: Check(ExitWindowsEx(turnOff | fastStart, planned)); break;
            case PowerAction.Hibernate: Check(SetSuspendState(true, false, false)); break;
            case PowerAction.Sleep when Abilities().Sleep: Check(SetSuspendState(false, false, false)); break;
            // PCs with modern standby have no other kind of sleep: they enter it when the screen is turned off.
            case PowerAction.Sleep: DefWindowProcW(GetDesktopWindow(), WM_SYSCOMMAND, 0xF170, 2); break; // SC_MONITORPOWER, off
        }
    }

    static void Check(bool done) { if (!done) throw new Win32Exception(); }

    /// <summary>Switches on this process's right to turn the PC off, which every user has but which is off at first.</summary>
    static void Allow()
    {
        Check(OpenProcessToken(GetCurrentProcess(), 0x28, out nint token)); // adjust and query
        try
        {
            var right = new Privilege { Count = 1, Attributes = 2 }; // enabled
            Check(LookupPrivilegeValueW(null, "SeShutdownPrivilege", out right.Id));
            Check(AdjustTokenPrivileges(token, false, right, 0, 0, 0) && Marshal.GetLastPInvokeError() == 0); // it can "succeed" without doing it
        }
        finally { CloseHandle(token); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privilege { public uint Count; public long Id; public uint Attributes; }

    [DllImport("powrprof")] [return: MarshalAs(UnmanagedType.U1)] static extern bool GetPwrCapabilities([Out] byte[] capabilities);
    [DllImport("powrprof", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool noWake);
    [DllImport("user32", SetLastError = true)] static extern bool LockWorkStation();
    [DllImport("user32", SetLastError = true)] static extern bool ExitWindowsEx(uint how, uint reason);
    [DllImport("user32")] static extern nint GetDesktopWindow();
    [DllImport("kernel32")] static extern nint GetCurrentProcess();
    [DllImport("kernel32")] static extern bool CloseHandle(nint handle);
    [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValueW(string? system, string name, out long id);
    [DllImport("advapi32", SetLastError = true)] static extern bool AdjustTokenPrivileges(nint token, bool none, in Privilege wanted, int size, nint before, nint needed);
}
