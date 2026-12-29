namespace OpalShell.Core;

/// <summary>How long the processor has been idle, and has existed, since Windows started. Any unit.</summary>
public readonly record struct ProcessorTimes(ulong Idle, ulong All);

/// <summary>What the menu bar says about the PC. Memory and the drive are in bytes.</summary>
/// <param name="Speed">Of the network, or null if nobody asked or it isn't known yet.</param>
public readonly record struct SystemLoad(int Processor, ulong MemoryUsed, ulong Memory, ulong DriveUsed, ulong Drive, NetworkSpeed? Speed = null)
{
    public int MemoryPart => Part(MemoryUsed, Memory);
    public int DrivePart => Part(DriveUsed, Drive);

    /// <summary>How busy the processor was between two moments, from 0 to 100.</summary>
    public static int Busy(ProcessorTimes before, ProcessorTimes now)
    {
        if (now.All <= before.All || now.Idle < before.Idle) return 0;
        ulong all = now.All - before.All, idle = Math.Min(now.Idle - before.Idle, all);
        return Part(all - idle, all);
    }

    static int Part(ulong used, ulong all) => all == 0 ? 0 : (int)Math.Round(100.0 * Math.Min(used, all) / all);

    /// <summary>In gigabytes, as Windows counts them.</summary>
    public static double Gigabytes(ulong bytes) => bytes / (double)(1 << 30);
}
