namespace WinMemoryCPUTempWidget.Metrics;

public static class Thresholds
{
    public const double MemoryHighFraction = 0.85;
    public const double VramHighFraction = 0.85;
    public const double TemperatureHighCelsius = 80.0;

    public static bool IsMemoryHigh(double fraction) => fraction > MemoryHighFraction;

    public static bool IsVramHigh(double fraction) => fraction > VramHighFraction;

    public static bool IsTemperatureHigh(double celsius) => celsius >= TemperatureHighCelsius;
}
