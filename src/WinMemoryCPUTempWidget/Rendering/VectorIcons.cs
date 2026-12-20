using System.Drawing;
using System.Drawing.Drawing2D;

namespace WinMemoryCPUTempWidget.Rendering;

/// <summary>
/// Minimal rounded-rectangle path helpers shared by the renderer and the vector icons.
/// </summary>
internal static class PathUtil
{
    public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        AddRoundedRect(path, rect, radius);
        return path;
    }

    public static void AddRoundedRect(GraphicsPath path, RectangleF rect, float radius)
    {
        if (rect.Width <= 0f || rect.Height <= 0f)
            return;

        float maxRadius = MathF.Min(rect.Width, rect.Height) * 0.5f;
        if (radius > maxRadius) radius = maxRadius;
        if (radius <= 0.01f)
        {
            path.StartFigure();
            path.AddRectangle(rect);
            return;
        }

        float d = radius * 2f;
        path.StartFigure();
        path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
    }
}

/// <summary>
/// Hand-drawn vector glyphs for the card icons
/// (memory chip, GPU die chip and thermometer).
/// Every glyph lives in a 14 x 20 logical-pixel slot (the metric row it sits in) and is
/// centred both horizontally and vertically inside that slot.
/// </summary>
internal static class VectorIcons
{
    /// <summary>Stroke width (logical px) of every icon line.</summary>
    public const float StrokeWidth = 1.25f;

    private const float HalfStroke = StrokeWidth * 0.5f;

    // ---- memory chip: landscape body with 5 pins on the top edge and 5 on the bottom edge ----
    private const float MemBodyWidth = 10.3f;   // centre-line size
    private const float MemBodyHeight = 6.3f;
    private const float MemBodyRadius = 1.45f;
    private const int MemPinCount = 5;
    private const float MemPinPitch = 1.8f;
    private const float MemPinLength = 1.35f;   // centre-line length outside the body edge

    // ---- GPU / VRAM chip: square package with 3 pins per side and an inner die ----
    private const float GpuBodySize = 8.3f;     // centre-line size
    private const float GpuBodyRadius = 1.9f;
    private const float GpuDieSize = 3.3f;
    private const float GpuDieRadius = 0.9f;
    private const float GpuPinPitch = 2.3f;
    private const float GpuPinLength = 1.45f;   // centre-line length outside the body edge

    // ---- thermometer: capsule stem + bulb outline, filled mercury keyhole, 5 tick marks ----
    private const float ThermHalfHeight = 6.1f;         // ink half height
    private const float ThermStemInkRadius = 2.0f;      // ink half width of the stem
    private const float ThermBulbInkRadius = 3.25f;     // ink radius of the bulb
    private const float ThermAxisOffset = -0.70f;       // axis shift so stem + ticks are centred as a whole
    private const float ThermColumnWidth = 1.2f;        // mercury column width
    private const float ThermColumnTop = -2.5f;         // mercury top, relative to the slot centre
    private const float ThermBulbFillRadius = 1.5f;     // filled mercury pool radius
    private const float ThermTickLength = 2.0f;         // ink length of a tick mark
    private const float ThermTickGap = 0.65f;           // ink gap between stem and tick marks
    private const float ThermTickTop = 0.5f;            // ink top of the first tick, relative to icon top
    private const float ThermTickPitch = 1.42f;
    private const int ThermTickCount = 5;

    /// <summary>Stroke width of the thermometer tick marks (slightly finer than the outline).</summary>
    public const float TickStrokeWidth = 1.0f;

    // Icon geometry is constant for the lifetime of the process; paths are built once per slot.
    private static readonly Dictionary<(float X, float Y), GraphicsPath> MemoryPaths = new();
    private static readonly Dictionary<(float X, float Y), GraphicsPath> GpuPaths = new();
    private static readonly Dictionary<(float X, float Y), GraphicsPath> ThermometerOutlines = new();
    private static readonly Dictionary<(float X, float Y), GraphicsPath> ThermometerTicks = new();
    private static readonly Dictionary<(float X, float Y), GraphicsPath> ThermometerMercuries = new();

    public static void DrawMemoryChip(Graphics g, Pen pen, float slotX, float rowY)
    {
        var key = (slotX, rowY);
        if (!MemoryPaths.TryGetValue(key, out GraphicsPath? path))
        {
            path = BuildMemoryChipPath(slotX, rowY);
            MemoryPaths[key] = path;
        }
        g.DrawPath(pen, path);
    }

    public static void DrawGpuChip(Graphics g, Pen pen, float slotX, float rowY)
    {
        var key = (slotX, rowY);
        if (!GpuPaths.TryGetValue(key, out GraphicsPath? path))
        {
            path = BuildGpuChipPath(slotX, rowY);
            GpuPaths[key] = path;
        }
        g.DrawPath(pen, path);
    }

    public static void DrawThermometer(Graphics g, Pen outlinePen, Pen tickPen, Brush fill, float slotX, float rowY)
    {
        var key = (slotX, rowY);

        if (!ThermometerOutlines.TryGetValue(key, out GraphicsPath? outline))
        {
            outline = BuildThermometerOutline(slotX, rowY);
            ThermometerOutlines[key] = outline;
        }
        g.DrawPath(outlinePen, outline);

        if (!ThermometerTicks.TryGetValue(key, out GraphicsPath? ticks))
        {
            ticks = BuildThermometerTicks(slotX, rowY);
            ThermometerTicks[key] = ticks;
        }
        g.DrawPath(tickPen, ticks);

        if (!ThermometerMercuries.TryGetValue(key, out GraphicsPath? mercury))
        {
            mercury = BuildThermometerMercury(slotX, rowY);
            ThermometerMercuries[key] = mercury;
        }
        g.FillPath(fill, mercury);
    }

    private static GraphicsPath BuildMemoryChipPath(float slotX, float rowY)
    {
        float cx = slotX + 7f;
        float cy = rowY + CardLayout.LineHeight * 0.5f;

        float halfW = MemBodyWidth * 0.5f;
        float halfH = MemBodyHeight * 0.5f;

        GraphicsPath path = PathUtil.CreateRoundedRect(
            new RectangleF(cx - halfW, cy - halfH, MemBodyWidth, MemBodyHeight), MemBodyRadius);

        for (int i = 0; i < MemPinCount; i++)
        {
            float x = cx + (i - (MemPinCount - 1) * 0.5f) * MemPinPitch;
            path.StartFigure();
            path.AddLine(x, cy - halfH, x, cy - halfH - MemPinLength);
            path.StartFigure();
            path.AddLine(x, cy + halfH, x, cy + halfH + MemPinLength);
        }

        return path;
    }

    private static GraphicsPath BuildGpuChipPath(float slotX, float rowY)
    {
        float cx = slotX + 7f;
        float cy = rowY + CardLayout.LineHeight * 0.5f;

        float half = GpuBodySize * 0.5f;
        float halfDie = GpuDieSize * 0.5f;

        GraphicsPath path = PathUtil.CreateRoundedRect(
            new RectangleF(cx - half, cy - half, GpuBodySize, GpuBodySize), GpuBodyRadius);
        PathUtil.AddRoundedRect(path,
            new RectangleF(cx - halfDie, cy - halfDie, GpuDieSize, GpuDieSize), GpuDieRadius);

        for (int i = -1; i <= 1; i++)
        {
            float y = cy + i * GpuPinPitch;
            path.StartFigure();
            path.AddLine(cx - half, y, cx - half - GpuPinLength, y);
            path.StartFigure();
            path.AddLine(cx + half, y, cx + half + GpuPinLength, y);
        }

        return path;
    }

    private static GraphicsPath BuildThermometerOutline(float slotX, float rowY)
    {
        float cx = slotX + 7f;
        float cy = rowY + CardLayout.LineHeight * 0.5f;

        float rc = ThermStemInkRadius - HalfStroke;   // stem centre-line radius
        float rbc = ThermBulbInkRadius - HalfStroke;  // bulb centre-line radius
        float xb = cx + ThermAxisOffset;              // stem / bulb axis
        float top = cy - ThermHalfHeight;
        float bulbCenterY = cy + ThermHalfHeight - ThermBulbInkRadius;
        float stemTopCenterY = top + HalfStroke + rc;
        float stemJoinY = bulbCenterY - MathF.Sqrt(rbc * rbc - rc * rc);

        // outline: stem capsule sides + top, bulb circle (one DrawPath: blends once)
        var outline = new GraphicsPath();

        outline.StartFigure();
        outline.AddLine(xb - rc, stemJoinY, xb - rc, stemTopCenterY);
        outline.StartFigure();
        outline.AddLine(xb + rc, stemJoinY, xb + rc, stemTopCenterY);

        outline.StartFigure();
        outline.AddArc(xb - rc, stemTopCenterY - rc, rc * 2f, rc * 2f, 180f, 180f);

        outline.StartFigure();
        outline.AddEllipse(xb - rbc, bulbCenterY - rbc, rbc * 2f, rbc * 2f);

        return outline;
    }

    private static GraphicsPath BuildThermometerTicks(float slotX, float rowY)
    {
        float cx = slotX + 7f;
        float cy = rowY + CardLayout.LineHeight * 0.5f;

        float xb = cx + ThermAxisOffset;
        float top = cy - ThermHalfHeight;

        // tick marks on the right of the stem
        float halfTick = TickStrokeWidth * 0.5f;
        float tickStartX = xb + ThermStemInkRadius + ThermTickGap + halfTick;
        float tickEndX = xb + ThermStemInkRadius + ThermTickGap + ThermTickLength - halfTick;
        var ticks = new GraphicsPath();
        for (int i = 0; i < ThermTickCount; i++)
        {
            float y = top + ThermTickTop + halfTick + i * ThermTickPitch;
            ticks.StartFigure();
            ticks.AddLine(tickStartX, y, tickEndX, y);
        }
        return ticks;
    }

    private static GraphicsPath BuildThermometerMercury(float slotX, float rowY)
    {
        float cx = slotX + 7f;
        float cy = rowY + CardLayout.LineHeight * 0.5f;

        float xb = cx + ThermAxisOffset;
        float bulbCenterY = cy + ThermHalfHeight - ThermBulbInkRadius;

        // filled mercury: a single "keyhole" contour (rounded column flowing into the bulb pool)
        // so the semi-transparent fill is blended exactly once
        float halfCol = ThermColumnWidth * 0.5f;
        float colTop = cy + ThermColumnTop;
        float colArcCenterY = colTop + halfCol;
        float joinAngle = MathF.Acos(halfCol / ThermBulbFillRadius) * (180f / MathF.PI); // above the +x axis
        float joinY = bulbCenterY - MathF.Sqrt(ThermBulbFillRadius * ThermBulbFillRadius - halfCol * halfCol);
        float arcStart = 360f - joinAngle;
        float arcSweep = 360f - arcStart + 180f + joinAngle;

        var mercury = new GraphicsPath();
        mercury.StartFigure();
        mercury.AddArc(xb - halfCol, colTop, halfCol * 2f, halfCol * 2f, 180f, 180f);
        mercury.AddLine(xb + halfCol, colArcCenterY, xb + halfCol, joinY);
        mercury.AddArc(xb - ThermBulbFillRadius, bulbCenterY - ThermBulbFillRadius,
            ThermBulbFillRadius * 2f, ThermBulbFillRadius * 2f, arcStart, arcSweep);
        mercury.AddLine(xb - halfCol, joinY, xb - halfCol, colArcCenterY);
        mercury.CloseFigure();
        return mercury;
    }
}
