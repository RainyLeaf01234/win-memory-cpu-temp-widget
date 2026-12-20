using System.Globalization;

namespace WinMemoryCPUTempWidget.Metrics;

public static class MetricsFormatter
{
    private const decimal Gib = 1_073_741_824m;

    public static (string Value, string Percent) FormatMemory(ulong usedBytes, ulong totalBytes)
        => (FormatUsage(usedBytes, totalBytes), FormatPercent(usedBytes, totalBytes));

    public static (string Value, string Percent) FormatVram(ulong usedBytes, ulong totalBytes)
        => (FormatUsage(usedBytes, totalBytes), FormatPercent(usedBytes, totalBytes));

    public static string FormatTemperature(double? celsius)
    {
        if (celsius is not { } c || !double.IsFinite(c))
            return "--°C";
        // Reference: "\(Int(c.rounded()))°C" — ties away from zero, and "-0" must render as "0"
        // (adding +0.0 normalizes IEEE negative zero produced by rounding values in (-0.5, 0]).
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Round(c, MidpointRounding.AwayFromZero) + 0.0}°C");
    }

    public static double TemperatureFraction(double? celsius)
        => celsius is { } c ? Math.Clamp(c / 100.0, 0.0, 1.0) : 0.0;

    private static string FormatUsage(ulong usedBytes, ulong totalBytes)
    {
        if (totalBytes == 0)
            return "-- / -- GB";

        // Decimal division is exact for byte counts (the 2^30 denominator terminates in base 10),
        // so the rounding below sees the true value.
        decimal usedGB = usedBytes / Gib;
        decimal totalGB = totalBytes / Gib;
        // Reference: totalGB == totalGB.rounded() ? "%.0f" : "%.1f" (exact integer test).
        string totalText = totalGB == Math.Round(totalGB, MidpointRounding.AwayFromZero)
            ? totalGB.ToString("0", CultureInfo.InvariantCulture)
            : FormatOneDecimal(totalGB);
        return string.Create(CultureInfo.InvariantCulture, $"{FormatOneDecimal(usedGB)} / {totalText} GB");
    }

    // Reference formats with printf("%.1f"): round the exact value to one decimal, ties to even.
    // (.NET's "0.0" format instead rounds the shortest decimal representation half away from zero,
    // e.g. 12.25 → "12.3" where printf gives "12.2".)
    private static string FormatOneDecimal(decimal value)
        => Math.Round(value, 1, MidpointRounding.ToEven).ToString("0.0", CultureInfo.InvariantCulture);

    private static string FormatPercent(ulong usedBytes, ulong totalBytes)
    {
        if (totalBytes == 0)
            return "--%";

        double pct = (double)usedBytes / totalBytes * 100.0;
        double rounded = Math.Round(pct, MidpointRounding.AwayFromZero);
        string text = rounded < 9.2e18
            ? ((long)rounded).ToString(CultureInfo.InvariantCulture)
            : ((decimal)rounded).ToString("0", CultureInfo.InvariantCulture);
        return text + "%";
    }
}
