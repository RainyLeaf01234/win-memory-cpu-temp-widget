using System.Runtime.InteropServices;

namespace WinMemoryCPUTempWidget.Sampling;

/// <summary>PDH (Performance Data Helper) P/Invoke surface used by <see cref="VramSampler"/>.</summary>
internal static class PdhNative
{
    public const uint PDH_FMT_LARGE = 0x00000400;

    public const uint PDH_CSTATUS_VALID_DATA = 0x00000000;
    public const uint PDH_CSTATUS_NEW_DATA = 0x00000001;
    public const uint PDH_CSTATUS_NO_INSTANCE = 0x800007D1;
    public const uint PDH_MORE_DATA = 0x800007D2;
    public const uint PDH_NO_DATA = 0x800007D5;
    public const uint PDH_CSTATUS_NO_OBJECT = 0xC0000BB8;
    public const uint PDH_CSTATUS_NO_COUNTER = 0xC0000BB9;
    public const uint PDH_INVALID_HANDLE = 0xC0000BBC;
    public const uint PDH_INVALID_DATA = 0xC0000BC6;
    public const uint PDH_ACCESS_DENIED = 0xC0000BDB;

    /// <summary>
    /// PDH_FMT_COUNTERVALUE_ITEM_W. Sequential layout matches the native x64 struct (24 bytes:
    /// szName 8, CStatus 4 + 4 padding, largeValue 8 for the PDH_FMT_LARGE union member).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PDH_FMT_COUNTERVALUE_ITEM_W
    {
        public IntPtr szName;
        public uint CStatus;
        public long largeValue;
    }

    [DllImport("pdh.dll", ExactSpelling = true)]
    public static extern uint PdhOpenQueryW(IntPtr dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll", ExactSpelling = true)]
    public static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", ExactSpelling = true)]
    public static extern uint PdhGetFormattedCounterArrayW(
        IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll", ExactSpelling = true)]
    public static extern uint PdhCloseQuery(IntPtr query);

    /// <summary>Maps well-known PDH status codes to readable names (diagnostics only).</summary>
    public static string DescribeStatus(uint status) => status switch
    {
        PDH_CSTATUS_VALID_DATA => "PDH_CSTATUS_VALID_DATA",
        PDH_CSTATUS_NEW_DATA => "PDH_CSTATUS_NEW_DATA",
        PDH_CSTATUS_NO_INSTANCE => "PDH_CSTATUS_NO_INSTANCE",
        PDH_MORE_DATA => "PDH_MORE_DATA",
        PDH_NO_DATA => "PDH_NO_DATA",
        PDH_CSTATUS_NO_OBJECT => "PDH_CSTATUS_NO_OBJECT",
        PDH_CSTATUS_NO_COUNTER => "PDH_CSTATUS_NO_COUNTER",
        PDH_INVALID_HANDLE => "PDH_INVALID_HANDLE",
        PDH_INVALID_DATA => "PDH_INVALID_DATA",
        PDH_ACCESS_DENIED => "PDH_ACCESS_DENIED",
        _ => "unknown",
    };
}
