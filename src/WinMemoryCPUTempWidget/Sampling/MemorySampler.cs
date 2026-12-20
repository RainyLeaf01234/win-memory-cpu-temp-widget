using System.Runtime.InteropServices;

namespace WinMemoryCPUTempWidget.Sampling;

public readonly record struct MemoryReading(ulong UsedBytes, ulong TotalBytes);

/// <summary>Physical memory sampler backed by kernel32!GlobalMemoryStatusEx (allocation-free).</summary>
public static class MemorySampler
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    /// <summary>Reads physical memory usage. Returns false (and default reading) if the API fails or total is zero.</summary>
    public static bool TryRead(out MemoryReading reading)
    {
        MEMORYSTATUSEX status = default;
        status.dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>();

        if (!GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0)
        {
            reading = default;
            return false;
        }

        ulong total = status.ullTotalPhys;
        ulong available = Math.Min(status.ullAvailPhys, total);
        reading = new MemoryReading(total - available, total);
        return true;
    }
}
