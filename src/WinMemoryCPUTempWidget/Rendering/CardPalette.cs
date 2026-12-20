using System.Drawing;

namespace WinMemoryCPUTempWidget.Rendering;

public sealed class CardPalette
{
    public Color TextPrimary { get; init; }
    public Color TextSecondary { get; init; }
    public Color Track { get; init; }
    public Color AccentMemory { get; init; }
    public Color AccentVram { get; init; }
    public Color AccentTemperature { get; init; }
    public Color AccentHot { get; init; }

    /// <summary>Semi-transparent rounded backdrop painted over the DWM blur in glass mode.</summary>
    public Color GlassTint { get; init; }
    public Color GlassTopHighlight { get; init; }
    public Color GlassBorder { get; init; }

    /// <summary>Opaque backdrop painted in white mode.</summary>
    public Color WhiteBackdrop { get; init; }

    public static CardPalette GlassDark { get; } = new()
    {
        TextPrimary = Color.FromArgb(235, 255, 255, 255),
        TextSecondary = Color.FromArgb(150, 255, 255, 255),
        Track = Color.FromArgb(28, 255, 255, 255),
        AccentMemory = Color.FromArgb(255, 10, 132, 255),
        AccentVram = Color.FromArgb(255, 191, 90, 242),
        AccentTemperature = Color.FromArgb(255, 48, 209, 88),
        AccentHot = Color.FromArgb(255, 255, 69, 58),
        GlassTint = Color.FromArgb(104, 20, 22, 28),
        GlassTopHighlight = Color.FromArgb(26, 255, 255, 255),
        GlassBorder = Color.FromArgb(42, 255, 255, 255),
        WhiteBackdrop = Color.FromArgb(255, 255, 255, 255),
    };

    public static CardPalette WhiteMode { get; } = new()
    {
        TextPrimary = Color.FromArgb(224, 0, 0, 0),
        TextSecondary = Color.FromArgb(150, 0, 0, 0),
        Track = Color.FromArgb(26, 0, 0, 0),
        AccentMemory = Color.FromArgb(255, 0, 122, 255),
        AccentVram = Color.FromArgb(255, 175, 82, 222),
        AccentTemperature = Color.FromArgb(255, 52, 199, 89),
        AccentHot = Color.FromArgb(255, 255, 59, 48),
        GlassTint = Color.FromArgb(0, 255, 255, 255),
        GlassTopHighlight = Color.FromArgb(0, 255, 255, 255),
        GlassBorder = Color.FromArgb(0, 0, 0, 0),
        WhiteBackdrop = Color.FromArgb(255, 255, 255, 255),
    };
}
