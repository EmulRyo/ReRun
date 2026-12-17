using System.Runtime.InteropServices;
using ReRun.Interop;

namespace ReRun.Services;

public readonly record struct MemorySnapshot(long TotalBytes, long AvailableBytes, int LoadPercent)
{
    public long UsedBytes => TotalBytes - AvailableBytes;
}

public static class MemoryInfo
{
    public static MemorySnapshot Get()
    {
        var status = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
            return new MemorySnapshot(0, 0, 0);
        return new MemorySnapshot((long)status.ullTotalPhys, (long)status.ullAvailPhys, (int)status.dwMemoryLoad);
    }
}
