using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>How busy the PC is. Windows has no event for that, but each reading takes only a few microseconds.</summary>
public sealed class SystemInfo
{
    ProcessorTimes before = Times();
    NetworkCount? counted;

    /// <summary>The processor's part and the network's speed are since the last reading.</summary>
    /// <param name="adapter">Whose speed to read, or null for none.</param>
    public SystemLoad Read(Guid? adapter)
    {
        ProcessorTimes now = Times();
        int busy = SystemLoad.Busy(before, now);
        before = now;
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);
        GetDiskFreeSpaceExW(Drive, out _, out ulong all, out ulong free);
        NetworkCount? count = adapter is { } used ? Network.Count(used) : null;
        NetworkSpeed? speed = NetworkSpeed.Between(counted, count);
        counted = count;
        return new(busy, memory.Physical - memory.FreePhysical, memory.Physical, all - free, all, speed);
    }

    /// <summary>The drive with Windows on it, such as "C:\".</summary>
    static string Drive { get; } = Path.GetPathRoot(Environment.SystemDirectory)!;

    static ProcessorTimes Times() => GetSystemTimes(out ulong idle, out ulong kernel, out ulong user) ? new(idle, kernel + user) : default; // the kernel's time includes the idle time

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus { public uint Length, Load; public ulong Physical, FreePhysical, Page, FreePage, Virtual, FreeVirtual, FreeExtended; }

    [DllImport("kernel32")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool GetDiskFreeSpaceExW(string folder, out ulong forUser, out ulong all, out ulong free);
}
