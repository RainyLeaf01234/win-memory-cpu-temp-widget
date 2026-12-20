using System.Drawing;

namespace WinMemoryCPUTempWidget.Metrics;

public static class Sparkline
{
    public const double MinimumSpan = 10.0;
    public const double DefaultLower = 30.0;
    public const double DefaultUpper = 40.0;

    /// <summary>
    /// Computes the Y-axis range for a temperature sparkline, mirroring the reference widget's
    /// <c>Sparkline.dynamicRange(for:minimumSpan:)</c>: one degree of headroom below the minimum and
    /// above the maximum, then — only if the resulting span is strictly narrower than
    /// <paramref name="minimumSpan"/> — symmetric padding around the midpoint so the span equals
    /// <paramref name="minimumSpan"/>. No values (or only non-finite ones) yields the default
    /// 30..40 range regardless of <paramref name="minimumSpan"/>; a non-finite or non-positive
    /// <paramref name="minimumSpan"/> is ignored (never pads).
    /// </summary>
    public static (double Lower, double Upper) DynamicRange(IReadOnlyList<double> values, double minimumSpan = MinimumSpan)
    {
        double lo = double.PositiveInfinity;
        double hi = double.NegativeInfinity;
        bool any = false;
        for (int i = 0; i < values.Count; i++)
        {
            double v = values[i];
            if (!double.IsFinite(v))
                continue;
            if (v < lo) lo = v;
            if (v > hi) hi = v;
            any = true;
        }

        if (!any)
            return (DefaultLower, DefaultUpper);

        double lower = lo - 1.0;
        double upper = hi + 1.0;
        double span = upper - lower;
        if (double.IsFinite(minimumSpan) && span < minimumSpan)
        {
            double pad = (minimumSpan - span) / 2.0;
            lower -= pad;
            upper += pad;
        }

        // Defensive: values near double.MaxValue collapse to a degenerate range; fall back to defaults.
        if (!double.IsFinite(lower) || !double.IsFinite(upper) || !(upper > lower) || !double.IsFinite(upper - lower))
            return (DefaultLower, DefaultUpper);

        return (lower, upper);
    }

    /// <summary>
    /// Maps samples to sparkline polylines in <paramref name="rect"/> coordinates.
    /// </summary>
    /// <remarks>
    /// X: sample <c>i</c> of <c>n</c> is placed at <c>rect.Left + rect.Width * i / (n - 1)</c>, so index 0
    /// is at <see cref="RectangleF.Left"/> and index n-1 at <see cref="RectangleF.Right"/>; missing
    /// (null or non-finite) slots still occupy their x position. Y: linear from
    /// [<paramref name="lower"/>, <paramref name="upper"/>] to [<see cref="RectangleF.Bottom"/>,
    /// <see cref="RectangleF.Top"/>] (lower value at the bottom, higher on top), clamped to the rect.
    /// Missing samples break the line: each maximal run of consecutive finite samples becomes one
    /// segment in order, and a lone single-point run is kept as a 1-point segment so the renderer can
    /// draw a dot. Fewer than 2 values yields no segments (a single sample is never plotted),
    /// as do a non-positive/non-finite rect size or an invalid/non-finite range.
    /// </remarks>
    public static List<List<PointF>> BuildSegments(IReadOnlyList<double?> values, double lower, double upper, RectangleF rect)
    {
        var result = new List<List<PointF>>();
        int n = values.Count;
        if (n < 2 || !float.IsFinite(rect.Width) || !float.IsFinite(rect.Height) || !(rect.Width > 0f) || !(rect.Height > 0f))
            return result;
        if (!double.IsFinite(lower) || !double.IsFinite(upper) || !(upper > lower))
            return result;

        double span = upper - lower;
        if (!double.IsFinite(span))
            return result;
        List<PointF>? current = null;
        for (int i = 0; i < n; i++)
        {
            if (values[i] is not { } v || !double.IsFinite(v))
            {
                if (current is not null)
                {
                    result.Add(current);
                    current = null;
                }
                continue;
            }

            float x = (float)(rect.Left + (double)rect.Width * i / (n - 1));
            double t = Math.Clamp((v - lower) / span, 0.0, 1.0);
            float y = (float)(rect.Bottom - (double)rect.Height * t);
            current ??= new List<PointF>();
            current.Add(new PointF(x, y));
        }

        if (current is not null)
            result.Add(current);
        return result;
    }
}
