using System.Globalization;

namespace WinMemoryCPUTempWidget.Metrics;

public static class UiLanguage
{
    public static bool IsChineseTag(string? tag)
    {
        tag = tag?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(tag))
            return false;

        return tag == "zh" || tag.StartsWith("zh-hans", StringComparison.Ordinal) ||
               tag.StartsWith("zh-cn", StringComparison.Ordinal) || tag.StartsWith("zh-sg", StringComparison.Ordinal);
    }

    public static bool IsChinese => IsChineseTag(CultureInfo.CurrentUICulture.Name);

    public static string MemoryLabel => IsChinese ? "内存" : "Memory";
    public static string VramLabel => IsChinese ? "显存" : "VRAM";
    public static string TemperatureLabel => IsChinese ? "CPU 温度" : "CPU Temp";
}
