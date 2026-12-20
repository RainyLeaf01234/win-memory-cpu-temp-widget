namespace WinMemoryCPUTempWidget.Rendering;

/// <summary>All measurements are logical pixels (96 DPI); the renderer scales by DPI.</summary>
public static class CardLayout
{
    public const float Width = 232f;
    public const float Height = 146f;
    public const float CornerRadius = 18f;
    public const float Padding = 14f;
    public const float ContentWidth = Width - Padding * 2f;

    public const float LineHeight = 20f;
    public const float BarHeight = 4f;
    public const float SparklineY = 112f;
    public const float SparklineHeight = 22f;
    public const float SparklineGap = 10f;
    public const float SparklineColumnWidth = (ContentWidth - SparklineGap * 2f) / 3f;

    public const float RowMemoryY = 10f;
    public const float BarMemoryY = 33f;
    public const float RowVramY = 44f;
    public const float BarVramY = 67f;
    public const float RowTemperatureY = 78f;
    public const float BarTemperatureY = 101f;
}
