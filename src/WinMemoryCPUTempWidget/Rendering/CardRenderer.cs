using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using WinMemoryCPUTempWidget.Metrics;

namespace WinMemoryCPUTempWidget.Rendering;

/// <summary>
/// GDI+ renderer for the 232x146 card. Draws the rounded card surface and all content
/// in logical coordinates scaled by <paramref name="scale"/> (DPI / 96).
/// </summary>
/// <remarks>
/// Layout follows the reference card design: 14 px padding, 20 px rows with an
/// icon slot (14 px) + 5 px gap, label (11 px medium, secondary) + 10 px gap, value (15 px
/// semibold) and a right-aligned trailing text (12 px semibold); 4 px pill bars (radius 2);
/// 3 sparkline columns with a 56/255 alpha gradient fill and a 1.5 px round-capped stroke.
/// Fonts, brushes and pens are cached per palette; nothing is allocated per frame except a
/// handful of short-lived, deterministically disposed GDI+ objects.
/// </remarks>
public sealed class CardRenderer : IDisposable
{
    // ---- Typography (logical px at 1x) ----
    private const float LabelFontSize = 11f;
    private const float ValueFontSize = 15f;
    private const float RightFontSize = 12f;
    private const float MinValueFontSize = 11f;

    // Segoe UI / Segoe UI Variable: cap height = 1434 / 2048 em. Used to centre the cap-height
    // ink of every text run on the row centre, matching the reference layout.
    private const float CapHeightRatio = 0.70f;

    // ---- Row layout ----
    private const float IconSlotWidth = 14f;   // icon occupies [Padding, Padding + 14], glyph centred inside
    private const float IconLabelGap = 5f;     // icon width + 5 in the reference
    private const float LabelValueGap = 10f;
    private const float ValueRightMinGap = 6f; // minimum breathing room between value and trailing text

    // ---- Surface ----
    private const float TopHighlightFraction = 0.46f; // highlight fades out over the top 46% of the card
    private const float BorderWidth = 1f;

    // ---- Bars / sparklines ----
    private const float SparklineStrokeWidth = 1.5f;
    private const int SparklineFillAlpha = 56; // 0.22 * 255, matching the reference's 0.22 gradient top
    private const float SparklineDotRadius = 0.8f;
    private const int SparklineCapacity = 60;
    private const double DefaultTempLower = 30.0;
    private const double DefaultTempUpper = 40.0;
    // Wider than the 10-degree reference minimum: idle hottest-core readings jitter several degrees per second.
    internal const double TemperatureMinSpan = 25.0;

    private const string FallbackMemoryValue = "-- / -- GB";
    private const string FallbackPercent = "--%";
    private const string FallbackTemperature = "--°C";

    private readonly Font _labelFont;
    private readonly Font? _cjkLabelFont;
    private readonly Font _valueFont;
    private readonly Font _rightFont;
    private readonly Dictionary<int, Font> _valueFontsBySize = new();
    private readonly Dictionary<Font, float> _ascentByFont = new();
    private readonly Dictionary<float, GraphicsPath> _barTrackPaths = new();
    private readonly Dictionary<Color, Pen> _sparklinePens = new();
    private readonly Dictionary<Color, SolidBrush> _dotBrushes = new();
    private readonly double?[] _memoryBuffer = new double?[SparklineCapacity];
    private readonly double?[] _vramBuffer = new double?[SparklineCapacity];
    private readonly double?[] _temperatureBuffer = new double?[SparklineCapacity];
    private readonly List<double> _validTemperaturesBuffer = new(SparklineCapacity);
    private PointF[] _scratchPoints = Array.Empty<PointF>();
    private readonly StringFormat _textFormat;
    private readonly GraphicsPath _cardPath;
    private readonly GraphicsPath _borderPath;
    private readonly Theme _glassTheme;
    private readonly Theme _whiteTheme;
    private bool _disposed;

    public CardRenderer()
    {
        _labelFont = CreateLabelFont(LabelFontSize);
        _cjkLabelFont = CreateCjkLabelFont(LabelFontSize);
        _valueFont = CreateSemiboldFont(ValueFontSize);
        _rightFont = CreateSemiboldFont(RightFontSize);
        _valueFontsBySize[SizeKey(ValueFontSize)] = _valueFont;

        _textFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
        _textFormat.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;

        _cardPath = PathUtil.CreateRoundedRect(
            new RectangleF(0f, 0f, CardLayout.Width, CardLayout.Height), CardLayout.CornerRadius);
        _borderPath = PathUtil.CreateRoundedRect(
            new RectangleF(BorderWidth * 0.5f, BorderWidth * 0.5f,
                CardLayout.Width - BorderWidth, CardLayout.Height - BorderWidth),
            CardLayout.CornerRadius - BorderWidth * 0.5f);

        _glassTheme = new Theme(CardPalette.GlassDark, glass: true);
        _whiteTheme = new Theme(CardPalette.WhiteMode, glass: false);
    }

    /// <summary>
    /// Renders one frame at origin (0,0). <paramref name="g"/> should have a transparent
    /// background in glass mode so the DWM blur behind the window shows through.
    /// </summary>
    public bool Render(Graphics g, float scale, IReadOnlyList<MetricsSample> samples, bool whiteMode)
    {
        if (_disposed || g is null)
            return false;
        if (!float.IsFinite(scale) || scale <= 0f)
            scale = 1f;

        GraphicsState state = g.Save();
        try
        {
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;

            Theme theme = whiteMode ? _whiteTheme : _glassTheme;
            DrawSurface(g, theme, whiteMode);

            // Content is clipped to the rounded card so nothing can spill outside the surface.
            GraphicsState contentState = g.Save();
            try
            {
                g.SetClip(_cardPath, CombineMode.Intersect);
                DrawContent(g, theme, samples, scale);
            }
            finally
            {
                g.Restore(contentState);
            }
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // A 1 Hz desktop widget must never take the UI thread down because of bad data.
            Debug.WriteLine($"CardRenderer.Render failed: {ex}");
            return false;
        }
        finally
        {
            g.Restore(state);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _glassTheme.Dispose();
        _whiteTheme.Dispose();
        _cardPath.Dispose();
        _borderPath.Dispose();
        _textFormat.Dispose();
        _labelFont.Dispose();
        _cjkLabelFont?.Dispose();
        _rightFont.Dispose();
        foreach (Font font in _valueFontsBySize.Values)
            font.Dispose();
        _valueFontsBySize.Clear();
        _ascentByFont.Clear();
        foreach (GraphicsPath path in _barTrackPaths.Values)
            path.Dispose();
        _barTrackPaths.Clear();
        foreach (Pen pen in _sparklinePens.Values)
            pen.Dispose();
        _sparklinePens.Clear();
        foreach (SolidBrush brush in _dotBrushes.Values)
            brush.Dispose();
        _dotBrushes.Clear();
    }

    // ------------------------------------------------------------------ surface

    private void DrawSurface(Graphics g, Theme theme, bool whiteMode)
    {
        if (whiteMode)
        {
            // Opaque white card; no glass tint, highlight or border (palette carries none).
            g.FillPath(theme.Backdrop, _cardPath);
            return;
        }

        g.FillPath(theme.GlassTint, _cardPath);

        if (theme.TopHighlight is { } highlight)
        {
            float bandBottom = CardLayout.Height * TopHighlightFraction;
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(new RectangleF(0f, 0f, CardLayout.Width, bandBottom), CombineMode.Intersect);
                g.FillPath(highlight, _cardPath);
            }
            finally
            {
                g.Restore(state);
            }
        }

        // 1 px inner border following the rounded silhouette.
        g.DrawPath(theme.BorderPen, _borderPath);
    }

    // ------------------------------------------------------------------ content

    private void DrawContent(Graphics g, Theme theme, IReadOnlyList<MetricsSample>? samples, float scale)
    {
        int count = samples?.Count ?? 0;
        bool hasLatest = count > 0;
        MetricsSample latest = hasLatest ? samples![count - 1] : default;

        // ---- latest readings -------------------------------------------------
        bool hasMemory = hasLatest && latest.HasMemory;
        bool hasVram = hasLatest && latest.HasVram;
        double? temperature = hasLatest && latest.TemperatureC is { } tc && double.IsFinite(tc) ? tc : null;

        double memoryFraction = hasMemory ? Clamp01(latest.MemoryFraction) : 0.0;
        double vramFraction = hasVram ? Clamp01(latest.VramFraction) : 0.0;
        double temperatureFraction = Clamp01(MetricsFormatter.TemperatureFraction(temperature));

        bool memoryHigh = hasMemory && Thresholds.IsMemoryHigh(memoryFraction);
        bool vramHigh = hasVram && Thresholds.IsVramHigh(vramFraction);
        bool temperatureHigh = temperature is { } t && Thresholds.IsTemperatureHigh(t);

        (string memoryValue, string memoryPercent) = hasMemory
            ? MetricsFormatter.FormatMemory(latest.MemoryUsedBytes, latest.MemoryTotalBytes)
            : (FallbackMemoryValue, FallbackPercent);
        (string vramValue, string vramPercent) = hasVram
            ? MetricsFormatter.FormatVram(latest.VramUsedBytes, latest.VramTotalBytes)
            : (FallbackMemoryValue, FallbackPercent);
        string temperatureValue = MetricsFormatter.FormatTemperature(temperature);

        if (string.IsNullOrEmpty(memoryValue)) memoryValue = FallbackMemoryValue;
        if (string.IsNullOrEmpty(memoryPercent)) memoryPercent = FallbackPercent;
        if (string.IsNullOrEmpty(vramValue)) vramValue = FallbackMemoryValue;
        if (string.IsNullOrEmpty(vramPercent)) vramPercent = FallbackPercent;
        if (string.IsNullOrEmpty(temperatureValue)) temperatureValue = FallbackTemperature;

        // ---- rows -------------------------------------------------------------
        DrawMetricRow(g, theme, IconKind.Memory, CardLayout.RowMemoryY,
            UiLanguage.MemoryLabel, memoryValue, memoryPercent, memoryHigh, scale);
        DrawMetricRow(g, theme, IconKind.Vram, CardLayout.RowVramY,
            UiLanguage.VramLabel, vramValue, vramPercent, vramHigh, scale);
        DrawMetricRow(g, theme, IconKind.Temperature, CardLayout.RowTemperatureY,
            UiLanguage.TemperatureLabel, temperatureValue, string.Empty, false, scale);

        // ---- bars -------------------------------------------------------------
        DrawBar(g, theme, CardLayout.BarMemoryY, memoryFraction, memoryHigh ? theme.AccentHot : theme.AccentMemory);
        DrawBar(g, theme, CardLayout.BarVramY, vramFraction, vramHigh ? theme.AccentHot : theme.AccentVram);
        DrawBar(g, theme, CardLayout.BarTemperatureY, temperatureFraction,
            temperatureHigh ? theme.AccentHot : theme.AccentTemperature);

        // ---- sparklines -------------------------------------------------------
        DrawSparklines(g, theme, samples, count, memoryHigh, vramHigh, temperatureHigh);
    }

    private void DrawMetricRow(Graphics g, Theme theme, IconKind icon, float rowY,
        string label, string value, string rightText, bool rightHigh, float scale)
    {
        float centerY = rowY + CardLayout.LineHeight * 0.5f;

        // Icon: centred inside the 14 px slot at the left padding.
        switch (icon)
        {
            case IconKind.Memory:
                VectorIcons.DrawMemoryChip(g, theme.IconPen, CardLayout.Padding, rowY);
                break;
            case IconKind.Vram:
                VectorIcons.DrawGpuChip(g, theme.IconPen, CardLayout.Padding, rowY);
                break;
            default:
                VectorIcons.DrawThermometer(g, theme.IconPen, theme.IconTickPen, theme.TextSecondary, CardLayout.Padding, rowY);
                break;
        }

        // Label: 11 px medium, secondary color.
        float labelX = CardLayout.Padding + IconSlotWidth + IconLabelGap;
        float labelWidth = DrawLabel(g, label, theme.TextSecondary, labelX, BaselineFor(centerY, _labelFont), scale);

        // Value: 15 px semibold, primary color, 10 px after the measured label advance.
        float valueX = labelX + labelWidth + LabelValueGap;
        Font valueFont = _valueFont;
        bool hasRight = !string.IsNullOrEmpty(rightText);
        float rightStart = 0f;
        if (hasRight)
        {
            float rightWidth = MeasureText(g, rightText, _rightFont);
            rightStart = CardLayout.Width - CardLayout.Padding - rightWidth;

            // Safety net for unusually long values (e.g. "999.9 / 1024 GB"): step the value down
            // a few sizes instead of letting it collide with the trailing text.
            valueFont = FitValueFont(g, value, valueX, rightStart - ValueRightMinGap - valueX);
        }

        DrawText(g, value, valueFont, theme.TextPrimary, valueX, BaselineFor(centerY, valueFont), scale);

        if (hasRight)
        {
            // Right text: 12 px semibold, right-aligned to Width - Padding; turns hot on high load.
            Brush rightBrush = rightHigh ? theme.AccentHot : theme.TextPrimary;
            DrawText(g, rightText, _rightFont, rightBrush, rightStart, BaselineFor(centerY, _rightFont), scale);
        }
    }

    private Font FitValueFont(Graphics g, string text, float x, float available)
    {
        if (available <= 0f)
            return GetValueFont(MinValueFontSize);
        if (MeasureText(g, text, _valueFont) <= available)
            return _valueFont;

        for (float size = ValueFontSize - 1f; size > MinValueFontSize; size -= 1f)
        {
            Font candidate = GetValueFont(size);
            if (MeasureText(g, text, candidate) <= available)
                return candidate;
        }

        return GetValueFont(MinValueFontSize);
    }

    private Font GetValueFont(float pixelSize)
    {
        int key = SizeKey(pixelSize);
        if (_valueFontsBySize.TryGetValue(key, out Font? font))
            return font;

        font = CreateSemiboldFont(pixelSize);
        _valueFontsBySize[key] = font;
        return font;
    }

    // ------------------------------------------------------------------ bars

    private void DrawBar(Graphics g, Theme theme, float y, double fraction, SolidBrush fillBrush)
    {
        var rect = new RectangleF(CardLayout.Padding, y, CardLayout.ContentWidth, CardLayout.BarHeight);
        float radius = CardLayout.BarHeight * 0.5f;

        if (!_barTrackPaths.TryGetValue(y, out GraphicsPath? track))
        {
            track = PathUtil.CreateRoundedRect(rect, radius);
            _barTrackPaths[y] = track;
        }
        g.FillPath(theme.Track, track);

        double f = double.IsFinite(fraction) ? Math.Clamp(fraction, 0.0, 1.0) : 0.0;
        if (f <= 0.0)
            return;

        float fillWidth = (float)(CardLayout.ContentWidth * f);
        // Like the reference, a sub-half-pixel sliver is skipped; anything visible keeps the
        // fully rounded pill shape (minimum width == bar height).
        if (fillWidth <= 0.5f)
            return;
        fillWidth = MathF.Min(MathF.Max(fillWidth, CardLayout.BarHeight), rect.Width);

        var fillRect = new RectangleF(rect.X, rect.Y, fillWidth, rect.Height);
        using GraphicsPath fill = PathUtil.CreateRoundedRect(fillRect, MathF.Min(radius, fillWidth * 0.5f));
        g.FillPath(fillBrush, fill);
    }

    // ------------------------------------------------------------------ sparklines

    private void DrawSparklines(Graphics g, Theme theme, IReadOnlyList<MetricsSample>? samples, int count,
        bool memoryHigh, bool vramHigh, bool temperatureHigh)
    {
        int available = Math.Min(Math.Max(count, 0), SparklineCapacity);
        int pad = SparklineCapacity - available;

        double?[] memoryValues = _memoryBuffer;
        double?[] vramValues = _vramBuffer;
        double?[] temperatureValues = _temperatureBuffer;
        List<double> validTemperatures = _validTemperaturesBuffer;
        Array.Clear(memoryValues, 0, SparklineCapacity);
        Array.Clear(vramValues, 0, SparklineCapacity);
        Array.Clear(temperatureValues, 0, SparklineCapacity);
        validTemperatures.Clear();

        if (samples is not null && available > 0)
        {
            int start = count - available;
            for (int i = 0; i < available; i++)
            {
                MetricsSample sample = samples[start + i];
                int index = pad + i;

                if (sample.HasMemory)
                {
                    double f = sample.MemoryFraction;
                    if (double.IsFinite(f))
                        memoryValues[index] = Math.Clamp(f, 0.0, 1.0);
                }

                if (sample.HasVram)
                {
                    double f = sample.VramFraction;
                    if (double.IsFinite(f))
                        vramValues[index] = Math.Clamp(f, 0.0, 1.0);
                }

                if (sample.TemperatureC is { } temp && double.IsFinite(temp))
                {
                    temperatureValues[index] = temp;
                    validTemperatures.Add(temp);
                }
            }
        }

        (double tempLower, double tempUpper) = ResolveTemperatureRange(validTemperatures);

        DrawSparklineColumn(g, memoryValues, 0, 0.0, 1.0,
            memoryHigh ? theme.Palette.AccentHot : theme.Palette.AccentMemory);
        DrawSparklineColumn(g, vramValues, 1, 0.0, 1.0,
            vramHigh ? theme.Palette.AccentHot : theme.Palette.AccentVram);
        DrawSparklineColumn(g, temperatureValues, 2, tempLower, tempUpper,
            temperatureHigh ? theme.Palette.AccentHot : theme.Palette.AccentTemperature);
    }

    private static (double Lower, double Upper) ResolveTemperatureRange(List<double> validTemperatures)
    {
        try
        {
            (double lower, double upper) = Sparkline.DynamicRange(validTemperatures, TemperatureMinSpan);
            if (double.IsFinite(lower) && double.IsFinite(upper) && upper > lower)
                return (lower, upper);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"Sparkline.DynamicRange failed: {ex}");
        }

        return (DefaultTempLower, DefaultTempUpper);
    }

    private void DrawSparklineColumn(Graphics g, IReadOnlyList<double?> values, int column,
        double lower, double upper, Color accent)
    {
        float columnX = CardLayout.Padding + column * (CardLayout.SparklineColumnWidth + CardLayout.SparklineGap);
        var rect = new RectangleF(columnX, CardLayout.SparklineY, CardLayout.SparklineColumnWidth, CardLayout.SparklineHeight);

        List<List<PointF>>? segments;
        try
        {
            segments = Sparkline.BuildSegments(values, lower, upper, rect);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"Sparkline.BuildSegments failed: {ex}");
            return;
        }

        if (segments is null || segments.Count == 0)
            return;

        PointF[] scratch = _scratchPoints;
        foreach (List<PointF>? segment in segments)
        {
            if (segment is null || segment.Count == 0)
                continue;

            // Drop any non-finite points defensively.
            bool valid = true;
            for (int i = 0; i < segment.Count; i++)
            {
                PointF p = segment[i];
                if (!float.IsFinite(p.X) || !float.IsFinite(p.Y)) { valid = false; break; }
            }
            if (!valid)
                continue;

            if (segment.Count == 1)
            {
                // Isolated reading (e.g. a single sample so far, or a lone reading between gaps).
                PointF p = segment[0];
                g.FillEllipse(GetDotBrush(accent), p.X - SparklineDotRadius, p.Y - SparklineDotRadius,
                    SparklineDotRadius * 2f, SparklineDotRadius * 2f);
                continue;
            }

            int needed = segment.Count + 2;
            if (scratch.Length < needed)
            {
                scratch = new PointF[needed];
                _scratchPoints = scratch;
            }

            // ---- gradient fill under the polyline, down to the column bottom ----
            float gradientTop = rect.Bottom;
            for (int i = 0; i < segment.Count; i++)
            {
                PointF p = segment[i];
                float y = Math.Clamp(p.Y, rect.Top, rect.Bottom);
                scratch[i + 1] = new PointF(p.X, y);
                if (y < gradientTop) gradientTop = y;
            }
            if (rect.Bottom - gradientTop < 0.05f)
                gradientTop = rect.Top; // degenerate flat-at-bottom segment: nothing visible to fade

            PointF first = scratch[1];
            PointF last = scratch[segment.Count];
            scratch[0] = new PointF(first.X, rect.Bottom);
            scratch[segment.Count + 1] = new PointF(last.X, rect.Bottom);

            using (var fillPath = new GraphicsPath())
            {
                fillPath.AddPolygon(scratch.AsSpan(0, needed));

                GraphicsState state = g.Save();
                try
                {
                    // Confine the fill to its own column.
                    g.SetClip(rect, CombineMode.Intersect);
                    using var gradient = new LinearGradientBrush(
                        new PointF(rect.Left, gradientTop), new PointF(rect.Left, rect.Bottom),
                        Color.FromArgb(SparklineFillAlpha, accent), Color.FromArgb(0, accent));
                    g.FillPath(gradient, fillPath);
                }
                finally
                {
                    g.Restore(state);
                }
            }

            // ---- polyline stroke: 1.5 px, round caps and joins; round caps on the end points ----
            using (var linePath = new GraphicsPath())
            {
                linePath.AddLines(scratch.AsSpan(1, segment.Count));
                GraphicsState state = g.Save();
                try
                {
                    // Allow the round caps / joins to overhang the column by a hair, never reaching
                    // a neighbouring column.
                    var strokeClip = RectangleF.Inflate(rect, 1.5f, 1.5f);
                    g.SetClip(strokeClip, CombineMode.Intersect);
                    g.DrawPath(GetSparklinePen(accent), linePath);
                }
                finally
                {
                    g.Restore(state);
                }
            }
        }
    }

    // ------------------------------------------------------------------ text helpers

    private float MeasureText(Graphics g, string text, Font font)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;
        return g.MeasureString(text, font, new SizeF(4096f, 512f), _textFormat).Width;
    }

    /// <summary>
    /// Draws a row label as Latin/CJK runs, using an explicit YaHei UI font for ideographs.
    /// GDI+ font linking under-measures linked CJK glyphs, which made the value collide with
    /// the label; measuring and drawing each run with the same font keeps the advance exact.
    /// </summary>
    private float DrawLabel(Graphics g, string text, Brush brush, float x, float baseline, float scale)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;
        if (_cjkLabelFont is null)
        {
            DrawText(g, text, _labelFont, brush, x, baseline, scale);
            return MeasureText(g, text, _labelFont);
        }

        float cursor = x;
        int i = 0;
        while (i < text.Length)
        {
            bool cjk = IsCjk(text[i]);
            int start = i;
            while (i < text.Length && IsCjk(text[i]) == cjk)
                i++;

            string run = text.Substring(start, i - start);
            Font font = cjk ? _cjkLabelFont : _labelFont;
            DrawText(g, run, font, brush, cursor, baseline, scale);
            cursor += MeasureText(g, run, font);
        }
        return cursor - x;
    }

    private static bool IsCjk(char c) => c >= '\u2E80';

    /// <summary>
    /// Draws <paramref name="text"/> so that its baseline lands on <paramref name="baseline"/>
    /// (logical px). Origin x and baseline y are snapped to the device pixel grid for crisp stems.
    /// </summary>
    private void DrawText(Graphics g, string text, Font font, Brush brush, float x, float baseline, float scale)
    {
        if (string.IsNullOrEmpty(text))
            return;

        float ascent = GetCachedAscent(font);
        float originX = Snap(x, scale);
        float originY = Snap(baseline, scale) - ascent;
        g.DrawString(text, font, brush, originX, originY, _textFormat);
    }

    private static float GetAscent(Font font)
    {
        FontFamily family = font.FontFamily;
        int emHeight = family.GetEmHeight(font.Style);
        if (emHeight <= 0)
            return font.Size;
        return family.GetCellAscent(font.Style) * font.Size / emHeight;
    }

    private float GetCachedAscent(Font font)
    {
        // font.FontFamily hands out a fresh finalizable native wrapper on every access; cache once.
        if (!_ascentByFont.TryGetValue(font, out float ascent))
        {
            ascent = GetAscent(font);
            _ascentByFont[font] = ascent;
        }
        return ascent;
    }

    private Pen GetSparklinePen(Color accent)
    {
        if (!_sparklinePens.TryGetValue(accent, out Pen? pen))
        {
            pen = new Pen(accent, SparklineStrokeWidth)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            _sparklinePens[accent] = pen;
        }
        return pen;
    }

    private SolidBrush GetDotBrush(Color accent)
    {
        if (!_dotBrushes.TryGetValue(accent, out SolidBrush? brush))
        {
            brush = new SolidBrush(accent);
            _dotBrushes[accent] = brush;
        }
        return brush;
    }

    /// <summary>Baseline that vertically centres the font's cap height on <paramref name="centerY"/>.</summary>
    private static float BaselineFor(float centerY, Font font) => centerY + font.Size * CapHeightRatio * 0.5f;

    private static float Snap(float logical, float scale) => MathF.Round(logical * scale) / scale;

    private static double Clamp01(double value) => double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 0.0;

    private static int SizeKey(float pixelSize) => (int)MathF.Round(pixelSize * 10f);

    // ------------------------------------------------------------------ font selection

    private static Font CreateLabelFont(float pixelSize)
    {
        // Medium weight is not addressable through GDI+ for the variable Segoe UI family, so the
        // Regular optical-size "Text" face (with a secondary color) stands in for SF's .medium.
        if (TryCreateFont("Segoe UI Variable Text Semibold", pixelSize, FontStyle.Regular, out Font? font))
            return font;
        if (TryCreateFont("Segoe UI Semibold", pixelSize, FontStyle.Regular, out font))
            return font;
        if (TryCreateFont("Segoe UI Variable Text", pixelSize, FontStyle.Regular, out font))
            return font;
        if (TryCreateFont("Segoe UI", pixelSize, FontStyle.Regular, out font))
            return font;
        return new Font(FontFamily.GenericSansSerif, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private static Font? CreateCjkLabelFont(float pixelSize)
    {
        if (TryCreateFont("Microsoft YaHei UI", pixelSize, FontStyle.Regular, out Font? font))
            return font;
        if (TryCreateFont("Microsoft YaHei", pixelSize, FontStyle.Regular, out font))
            return font;
        return null;
    }

    private static Font CreateSemiboldFont(float pixelSize)
    {
        if (TryCreateFont("Segoe UI Variable Text Semibold", pixelSize, FontStyle.Regular, out Font? font))
            return font;
        if (TryCreateFont("Segoe UI Semibold", pixelSize, FontStyle.Regular, out font))
            return font;
        if (TryCreateFont("Segoe UI Variable Display", pixelSize, FontStyle.Bold, out font))
            return font;
        if (TryCreateFont("Segoe UI", pixelSize, FontStyle.Bold, out font))
            return font;
        return new Font(FontFamily.GenericSansSerif, pixelSize, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private static bool TryCreateFont(string familyName, float pixelSize, FontStyle style, out Font font)
    {
        font = null!;
        try
        {
            using var family = new FontFamily(familyName);
            if (!string.Equals(family.Name, familyName, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!family.IsStyleAvailable(style))
                return false;
            font = new Font(familyName, pixelSize, style, GraphicsUnit.Pixel);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ nested types

    private enum IconKind
    {
        Memory,
        Vram,
        Temperature,
    }

    /// <summary>Brushes, pens and gradient for one palette. Created once, disposed with the renderer.</summary>
    private sealed class Theme : IDisposable
    {
        public CardPalette Palette { get; }
        public SolidBrush TextPrimary { get; }
        public SolidBrush TextSecondary { get; }
        public SolidBrush AccentMemory { get; }
        public SolidBrush AccentVram { get; }
        public SolidBrush AccentTemperature { get; }
        public SolidBrush AccentHot { get; }
        public SolidBrush Track { get; }
        public SolidBrush Backdrop { get; }
        public SolidBrush GlassTint { get; }
        public Pen IconPen { get; }
        public Pen IconTickPen { get; }
        public Pen BorderPen { get; }
        public LinearGradientBrush? TopHighlight { get; }

        public Theme(CardPalette palette, bool glass)
        {
            Palette = palette;
            TextPrimary = new SolidBrush(palette.TextPrimary);
            TextSecondary = new SolidBrush(palette.TextSecondary);
            AccentMemory = new SolidBrush(palette.AccentMemory);
            AccentVram = new SolidBrush(palette.AccentVram);
            AccentTemperature = new SolidBrush(palette.AccentTemperature);
            AccentHot = new SolidBrush(palette.AccentHot);
            Track = new SolidBrush(palette.Track);
            Backdrop = new SolidBrush(palette.WhiteBackdrop);
            GlassTint = new SolidBrush(palette.GlassTint);

            IconPen = new Pen(palette.TextSecondary, VectorIcons.StrokeWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            IconTickPen = new Pen(palette.TextSecondary, VectorIcons.TickStrokeWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            BorderPen = new Pen(palette.GlassBorder, BorderWidth);

            if (glass)
            {
                float bandBottom = CardLayout.Height * TopHighlightFraction;
                Color top = palette.GlassTopHighlight;
                TopHighlight = new LinearGradientBrush(
                    new PointF(0f, 0f), new PointF(0f, bandBottom),
                    top, Color.FromArgb(0, top.R, top.G, top.B));
            }
        }

        public void Dispose()
        {
            TextPrimary.Dispose();
            TextSecondary.Dispose();
            AccentMemory.Dispose();
            AccentVram.Dispose();
            AccentTemperature.Dispose();
            AccentHot.Dispose();
            Track.Dispose();
            Backdrop.Dispose();
            GlassTint.Dispose();
            IconPen.Dispose();
            IconTickPen.Dispose();
            BorderPen.Dispose();
            TopHighlight?.Dispose();
        }
    }
}
