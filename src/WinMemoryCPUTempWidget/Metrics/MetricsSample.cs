namespace WinMemoryCPUTempWidget.Metrics;

/// <summary>One 1 Hz measurement. A zero total means that metric is unavailable for this sample.</summary>
public readonly record struct MetricsSample(
    ulong MemoryUsedBytes,
    ulong MemoryTotalBytes,
    ulong VramUsedBytes,
    ulong VramTotalBytes,
    double? TemperatureC)
{
    public bool HasMemory => MemoryTotalBytes > 0;
    public bool HasVram => VramTotalBytes > 0;

    public double MemoryFraction => MemoryTotalBytes > 0 ? (double)MemoryUsedBytes / MemoryTotalBytes : 0;
    public double VramFraction => VramTotalBytes > 0 ? (double)VramUsedBytes / VramTotalBytes : 0;

    public static MetricsSample Empty => default;
}
