using System.Drawing;
using WinMemoryCPUTempWidget.Metrics;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class SparklineTests
{
    private static void AssertClose(double expected, double actual, double tolerance = 1e-4)
        => Assert.True(Math.Abs(expected - actual) <= tolerance, $"expected {expected:R}, got {actual:R} (tolerance {tolerance})");

    private static void AssertRange((double Lower, double Upper) range, double expectedLower, double expectedUpper, double tolerance = 1e-9)
    {
        AssertClose(expectedLower, range.Lower, tolerance);
        AssertClose(expectedUpper, range.Upper, tolerance);
    }

    // ================= DynamicRange =================

    [Fact]
    public void Constants_MatchReferenceDefaults()
    {
        Assert.Equal(10.0, Sparkline.MinimumSpan);
        Assert.Equal(30.0, Sparkline.DefaultLower);
        Assert.Equal(40.0, Sparkline.DefaultUpper);
    }

    [Fact]
    public void TemperatureMinSpan_Is25C()
    {
        const double minSpan = WinMemoryCPUTempWidget.Rendering.CardRenderer.TemperatureMinSpan;
        Assert.Equal(25.0, minSpan);
        // [50, 60] → [49, 61], span 12 < 25 → pad 6.5 each side → [42.5, 67.5].
        Assert.Equal((42.5, 67.5), Sparkline.DynamicRange(new[] { 50.0, 60.0 }, minSpan));
        // [40, 70] → [39, 71], span 32 > 25 → only the ±1 headroom.
        Assert.Equal((39.0, 71.0), Sparkline.DynamicRange(new[] { 40.0, 70.0 }, minSpan));
    }

    [Fact]
    public void DynamicRange_Empty_ReturnsDefault30To40()
    {
        var range = Sparkline.DynamicRange(Array.Empty<double>());
        Assert.Equal((30.0, 40.0), range);
    }

    [Fact]
    public void DynamicRange_Empty_IgnoresMinimumSpan()
    {
        // Reference returns defaultRange before ever looking at minimumSpan.
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(Array.Empty<double>(), 50.0));
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(Array.Empty<double>(), 0.0));
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(Array.Empty<double>(), double.NaN));
    }

    [Fact]
    public void DynamicRange_OnlyNonFinite_ReturnsDefault30To40()
    {
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(new[] { double.NaN }));
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }));
    }

    [Fact]
    public void DynamicRange_SingleValue_PadsSymmetricallyToMinimumSpan()
    {
        // 42 → [41, 43], span 2 < 10 → pad 4 each side → [37, 47].
        Assert.Equal((37.0, 47.0), Sparkline.DynamicRange(new[] { 42.0 }));
        Assert.Equal((25.0, 35.0), Sparkline.DynamicRange(new[] { 30.0 }));
        Assert.Equal((-5.0, 5.0), Sparkline.DynamicRange(new[] { 0.0 }));
    }

    [Fact]
    public void DynamicRange_SingleValue_WithSmallMinimumSpan()
    {
        // Span 2 with minimumSpan 2 → not strictly narrower → no padding.
        Assert.Equal((41.0, 43.0), Sparkline.DynamicRange(new[] { 42.0 }, 2.0));
        // minimumSpan 4 → pad 1 each side.
        Assert.Equal((40.0, 44.0), Sparkline.DynamicRange(new[] { 42.0 }, 4.0));
        // Larger than default.
        Assert.Equal((32.0, 52.0), Sparkline.DynamicRange(new[] { 42.0 }, 20.0));
    }

    [Fact]
    public void DynamicRange_ReferenceNarrowCase_40And42()
    {
        // Reference: [40, 42] → 36...46.
        Assert.Equal((36.0, 46.0), Sparkline.DynamicRange(new[] { 40.0, 42.0 }));
    }

    [Fact]
    public void DynamicRange_ReferenceWideCase_40And60_NoPadding()
    {
        // Reference: [40, 60] → 39...61 (span 22 > 10, only ±1 headroom).
        Assert.Equal((39.0, 61.0), Sparkline.DynamicRange(new[] { 40.0, 60.0 }));
    }

    [Fact]
    public void DynamicRange_SpanExactlyMinimumSpan_IsNotPadded()
    {
        // [40, 48] → [39, 49], span 10 == minimumSpan; the condition is span < minimumSpan (strict).
        Assert.Equal((39.0, 49.0), Sparkline.DynamicRange(new[] { 40.0, 48.0 }));
    }

    [Fact]
    public void DynamicRange_SpanJustAboveMinimumSpan_IsNotPadded()
    {
        AssertRange(Sparkline.DynamicRange(new[] { 40.0, 48.1 }), 39.0, 49.1);
    }

    [Fact]
    public void DynamicRange_SpanJustBelowMinimumSpan_IsPaddedSymmetrically()
    {
        // [40, 47.9] → [39, 48.9], span 9.9 → pad 0.05 each side → [38.95, 48.95].
        var range = Sparkline.DynamicRange(new[] { 40.0, 47.9 });
        AssertClose(38.95, range.Lower);
        AssertClose(48.95, range.Upper);
        AssertClose(10.0, range.Upper - range.Lower, 1e-9);
        AssertClose((40.0 + 47.9) / 2, (range.Lower + range.Upper) / 2, 1e-9);
    }

    [Fact]
    public void DynamicRange_SymmetricPadding_PreservesMidpointAndMinimumSpan()
    {
        (double[] values, double minSpan)[] cases =
        {
            (new[] { 10.0, 12.5 }, 10.0),
            (new[] { 40.0, 42.0 }, 10.0),
            (new[] { -5.0, -3.0 }, 10.0),
            (new[] { 0.0, 0.0 }, 10.0),
            (new[] { 55.1, 56.4 }, 10.0),
            (new[] { 40.1, 42.2 }, 20.0),
            (new[] { 1000.0, 1001.0 }, 5.0), // headroom span is 3.0 < 5.0 → pad 1 each side
        };

        foreach (var (values, minSpan) in cases)
        {
            var range = Sparkline.DynamicRange(values, minSpan);
            double expectedMid = (values.Min() + values.Max()) / 2;
            AssertClose(expectedMid, (range.Lower + range.Upper) / 2, 1e-9);
            AssertClose(minSpan, range.Upper - range.Lower, 1e-9);
            Assert.True(range.Lower < range.Upper);
        }
    }

    [Fact]
    public void DynamicRange_OneDegreeHeadroomOnEachSide_WhenWide()
    {
        Assert.Equal((39.0, 61.0), Sparkline.DynamicRange(new[] { 40.0, 60.0 }));
        Assert.Equal((9.0, 31.0), Sparkline.DynamicRange(new[] { 10.0, 30.0 }));
        Assert.Equal((-41.0, 0.0), Sparkline.DynamicRange(new[] { -40.0, -1.0 }));
    }

    [Fact]
    public void DynamicRange_CustomMinimumSpan_WideEnough_NoPadding()
    {
        // Span 22 already exceeds minimumSpan 5 → only ±1 headroom.
        Assert.Equal((39.0, 61.0), Sparkline.DynamicRange(new[] { 40.0, 60.0 }, 5.0));
    }

    [Fact]
    public void DynamicRange_IsOrderIndependent()
    {
        Assert.Equal(Sparkline.DynamicRange(new[] { 40.0, 42.0, 41.0 }), Sparkline.DynamicRange(new[] { 42.0, 40.0, 41.0 }));
    }

    [Fact]
    public void DynamicRange_IgnoresNonFiniteValues()
    {
        double[] dirty = { double.NaN, 40.0, double.PositiveInfinity, 42.0, double.NegativeInfinity, double.NaN };
        Assert.Equal((36.0, 46.0), Sparkline.DynamicRange(dirty));
    }

    [Fact]
    public void DynamicRange_NegativeTemperatures()
    {
        // [-5, -3] → [-6, -2], span 4 < 10 → pad 3 → [-9, 1].
        Assert.Equal((-9.0, 1.0), Sparkline.DynamicRange(new[] { -5.0, -3.0 }));
    }

    [Fact]
    public void DynamicRange_NegativeMinimumSpanOrNaNAndInfinity_AreIgnoredDefensively()
    {
        // None of these can pad a span of 4: no padding → [39, 43].
        Assert.Equal((39.0, 43.0), Sparkline.DynamicRange(new[] { 40.0, 42.0 }, 0.0));
        Assert.Equal((39.0, 43.0), Sparkline.DynamicRange(new[] { 40.0, 42.0 }, -10.0));
        Assert.Equal((39.0, 43.0), Sparkline.DynamicRange(new[] { 40.0, 42.0 }, double.NaN));
        Assert.Equal((39.0, 43.0), Sparkline.DynamicRange(new[] { 40.0, 42.0 }, double.PositiveInfinity));
    }

    [Fact]
    public void DynamicRange_ExtremeValuesThatCollapse_FallBackToDefaults()
    {
        // Around double.MaxValue, ±1 and padding vanish in floating point; a degenerate range is useless.
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(new[] { double.MaxValue }));
        Assert.Equal((30.0, 40.0), Sparkline.DynamicRange(new[] { double.MaxValue, double.MaxValue }));
    }

    [Fact]
    public void DynamicRange_MixedSignExtremes_StillFinite()
    {
        var range = Sparkline.DynamicRange(new[] { -double.MaxValue, double.MaxValue });
        Assert.True(double.IsFinite(range.Lower) && double.IsFinite(range.Upper));
        Assert.True(range.Lower < range.Upper);
        Assert.Equal((Sparkline.DefaultLower, Sparkline.DefaultUpper), range);
    }

    [Fact]
    public void BuildSegments_NonFiniteSpan_ReturnsNoSegments()
    {
        var segments = Sparkline.BuildSegments(
            new double?[] { -double.MaxValue, double.MaxValue }, -double.MaxValue, double.MaxValue, UnitRect);
        Assert.Empty(segments);
    }

    // ================= BuildSegments =================

    private static readonly RectangleF UnitRect = new(0f, 0f, 100f, 20f);

    [Fact]
    public void BuildSegments_ReferenceCase_LeadingNullsKeepTheirSlots()
    {
        // Reference: values [nil, nil, 0.0, 1.0], range 0...1, rect (0,0,100,20).
        var segments = Sparkline.BuildSegments(new double?[] { null, null, 0.0, 1.0 }, 0.0, 1.0, UnitRect);

        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(100.0 * 2 / 3, seg[0].X); // x of third sample = 66.666…
        AssertClose(20.0, seg[0].Y);          // 0.0 at bottom
        AssertClose(100.0, seg[1].X);         // last sample at right edge
        AssertClose(0.0, seg[1].Y);           // 1.0 at top
    }

    [Fact]
    public void BuildSegments_ReferenceCase_GapSplitsAndSinglePointRunIsKept()
    {
        // Reference: [0.5, nil, 0.5, 0.5] → 2 segments, first has 1 point.
        var segments = Sparkline.BuildSegments(new double?[] { 0.5, null, 0.5, 0.5 }, 0.0, 1.0, UnitRect);

        Assert.Equal(2, segments.Count);
        var first = segments[0];
        Assert.Single(first);
        AssertClose(0.0, first[0].X);
        AssertClose(10.0, first[0].Y);

        var second = segments[1];
        Assert.Equal(2, second.Count);
        AssertClose(100.0 * 2 / 3, second[0].X);
        AssertClose(10.0, second[0].Y);
        AssertClose(100.0, second[1].X);
        AssertClose(10.0, second[1].Y);
    }

    [Fact]
    public void BuildSegments_ReferenceCase_ValuesOutsideRangeAreClamped()
    {
        // Reference: [-1.0, 2.0] in 0...1 → y=20 then y=0.
        var segments = Sparkline.BuildSegments(new double?[] { -1.0, 2.0 }, 0.0, 1.0, UnitRect);

        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(20.0, seg[0].Y); // clamp low → bottom
        AssertClose(0.0, seg[1].Y);  // clamp high → top
    }

    [Fact]
    public void BuildSegments_SingleSample_ReturnsNoSegments_PerReferenceGuard()
    {
        // Reference: values.count > 1 guard; [0.5] → [].
        Assert.Empty(Sparkline.BuildSegments(new double?[] { 0.5 }, 0.0, 1.0, UnitRect));
        Assert.Empty(Sparkline.BuildSegments(new double?[] { null }, 0.0, 1.0, UnitRect));
    }

    [Fact]
    public void BuildSegments_EmptyValues_ReturnsEmptyList()
    {
        Assert.Empty(Sparkline.BuildSegments(Array.Empty<double?>(), 0.0, 1.0, UnitRect));
    }

    [Fact]
    public void BuildSegments_AllNull_ReturnsEmptyList()
    {
        Assert.Empty(Sparkline.BuildSegments(new double?[] { null, null, null, null }, 0.0, 1.0, UnitRect));
    }

    [Fact]
    public void BuildSegments_EmptyResult_IsStillAUsableList()
    {
        // Returned list must be non-null and independent per call.
        var a = Sparkline.BuildSegments(Array.Empty<double?>(), 0.0, 1.0, UnitRect);
        var b = Sparkline.BuildSegments(Array.Empty<double?>(), 0.0, 1.0, UnitRect);
        Assert.NotNull(a);
        Assert.NotSame(a, b);
    }

    [Fact]
    public void BuildSegments_LinearMapping_HigherValueIsHigherOnScreen()
    {
        // 0.25 → 25% up from bottom → y = 20 - 5 = 15; 0.75 → y = 5.
        var segments = Sparkline.BuildSegments(new double?[] { 0.25, 0.75 }, 0.0, 1.0, UnitRect);

        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(0.0, seg[0].X);
        AssertClose(15.0, seg[0].Y);
        AssertClose(100.0, seg[1].X);
        AssertClose(5.0, seg[1].Y);
        Assert.True(seg[1].Y < seg[0].Y, "higher value must map to a smaller Y (higher on screen)");
    }

    [Fact]
    public void BuildSegments_TwoSamples_UseLeftAndRightEdgesExactly()
    {
        var segments = Sparkline.BuildSegments(new double?[] { 0.0, 1.0 }, 0.0, 1.0, UnitRect);
        var seg = Assert.Single(segments);
        Assert.Equal(new PointF(0f, 20f), seg[0]);
        Assert.Equal(new PointF(100f, 0f), seg[1]);
    }

    [Fact]
    public void BuildSegments_ThreeSamples_MiddleAtHalfWidth()
    {
        var segments = Sparkline.BuildSegments(new double?[] { 0.0, 0.5, 1.0 }, 0.0, 1.0, UnitRect);
        var seg = Assert.Single(segments);
        Assert.Equal(3, seg.Count);
        Assert.Equal(new PointF(0f, 20f), seg[0]);
        Assert.Equal(new PointF(50f, 10f), seg[1]);
        Assert.Equal(new PointF(100f, 0f), seg[2]);
    }

    [Fact]
    public void BuildSegments_LeadingNulls_SegmentStartsAtCorrectSlot()
    {
        var segments = Sparkline.BuildSegments(new double?[] { null, 0.5, 0.6 }, 0.0, 1.0, UnitRect);
        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(50.0, seg[0].X);
        AssertClose(10.0, seg[0].Y);
        AssertClose(100.0, seg[1].X);
        AssertClose(8.0, seg[1].Y);
    }

    [Fact]
    public void BuildSegments_TrailingNulls_DoNotStretchLineToRightEdge()
    {
        var segments = Sparkline.BuildSegments(new double?[] { 1.0, 0.0, null, null }, 0.0, 1.0, UnitRect);
        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(0.0, seg[0].X);
        AssertClose(0.0, seg[0].Y);
        AssertClose(100.0 / 3, seg[1].X); // slot 1 of 4
        AssertClose(20.0, seg[1].Y);
    }

    [Fact]
    public void BuildSegments_InternalNulls_SplitIntoRunsWithOriginalXSlots()
    {
        // n = 5: slots at x = 0, 25, 50, 75, 100.
        var segments = Sparkline.BuildSegments(new double?[] { 0.2, null, null, 0.8, 0.4 }, 0.0, 1.0, UnitRect);

        Assert.Equal(2, segments.Count);

        var first = segments[0];
        Assert.Single(first);
        AssertClose(0.0, first[0].X);
        AssertClose(16.0, first[0].Y);

        var second = segments[1];
        Assert.Equal(2, second.Count);
        AssertClose(75.0, second[0].X);
        AssertClose(4.0, second[0].Y);
        AssertClose(100.0, second[1].X);
        AssertClose(12.0, second[1].Y);
    }

    [Fact]
    public void BuildSegments_MultipleRuns_ReturnsAllInOrder()
    {
        // n = 8: slots 0..7 → x = 0, 14.2857, 28.5714, 42.8571, 57.1429, 71.4286, 85.7143, 100.
        double?[] values = { 0.1, 0.2, null, 0.3, null, 0.4, 0.5, 0.6 };
        var segments = Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);

        Assert.Equal(3, segments.Count);
        Assert.Equal(new[] { 2, 1, 3 }, segments.Select(s => s.Count).ToArray());

        AssertClose(0.0, segments[0][0].X);
        AssertClose(100.0 * 1 / 7, segments[0][1].X);

        AssertClose(100.0 * 3 / 7, segments[1][0].X);
        AssertClose(14.0, segments[1][0].Y); // 0.3 → 20 - 20*0.3 = 14

        AssertClose(100.0 * 5 / 7, segments[2][0].X);
        AssertClose(100.0 * 6 / 7, segments[2][1].X);
        AssertClose(100.0, segments[2][2].X);
        AssertClose(12.0, segments[2][0].Y); // 0.4 → 12
        AssertClose(10.0, segments[2][1].Y); // 0.5 → 10
        AssertClose(8.0, segments[2][2].Y);  // 0.6 → 8
    }

    [Fact]
    public void BuildSegments_NonFiniteValues_BreakSegmentsLikeNulls()
    {
        // n = 7; NaN at 1, +Inf at 4, -Inf at 6 act as gaps.
        double?[] values = { 0.2, double.NaN, 0.4, 0.6, double.PositiveInfinity, 0.8, double.NegativeInfinity };
        var segments = Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);

        Assert.Equal(3, segments.Count);
        Assert.Equal(new[] { 1, 2, 1 }, segments.Select(s => s.Count).ToArray());

        AssertClose(0.0, segments[0][0].X);
        AssertClose(100.0 * 2 / 6, segments[1][0].X);
        AssertClose(100.0 * 3 / 6, segments[1][1].X);
        AssertClose(100.0 * 5 / 6, segments[2][0].X);
        AssertClose(4.0, segments[2][0].Y); // 0.8 → 20 - 16 = 4
        foreach (var p in segments.SelectMany(s => s))
            Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y));
    }

    [Fact]
    public void BuildSegments_LoneSingleNullPaddedPoint_IsOnePointSegmentAtRightEdge()
    {
        // What the renderer gets when only one real sample exists in a 60-slot series.
        var values = new double?[60];
        values[59] = 0.5;
        var segments = Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);

        var seg = Assert.Single(segments);
        var p = Assert.Single(seg);
        AssertClose(100.0, p.X); // last slot = right edge
        AssertClose(10.0, p.Y);
    }

    [Fact]
    public void BuildSegments_NilPadded60SlotSeries_MapsLatestSamplesToRightSlots()
    {
        // Mirrors the reference layout: padCount = 60 - samples.count leading nils, then 2 real samples.
        var values = new double?[60];
        values[58] = 0.3;
        values[59] = 0.7;
        var segments = Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);

        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(100.0 * 58 / 59, seg[0].X);
        AssertClose(14.0, seg[0].Y);
        AssertClose(100.0, seg[1].X);
        AssertClose(6.0, seg[1].Y);
    }

    [Fact]
    public void BuildSegments_NilPadded60SlotSeries_FullHistoryUsesEverySlot()
    {
        var values = new double?[60];
        for (int i = 0; i < 60; i++)
            values[i] = i / 59.0; // 0 → 1 across the range
        var segments = Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);

        var seg = Assert.Single(segments);
        Assert.Equal(60, seg.Count);
        AssertClose(0.0, seg[0].X);
        AssertClose(20.0, seg[0].Y);   // value 0 (lower bound) sits at the bottom
        AssertClose(100.0, seg[59].X);
        AssertClose(0.0, seg[59].Y);   // value 1 (upper bound) sits at the top
        AssertClose(100.0 * 30 / 59, seg[30].X);
        for (int i = 0; i < 60; i++)
        {
            AssertClose(100.0 * i / 59, seg[i].X);
            AssertClose(20.0 * (1 - i / 59.0), seg[i].Y);
        }
    }

    [Fact]
    public void BuildSegments_NonZeroOriginRect_UsesLeftRightBottomTop()
    {
        // Layout-like sparkline rect: x=14, y=112, w=58.5, h=22.
        var rect = new RectangleF(14f, 112f, 58.5f, 22f);
        var segments = Sparkline.BuildSegments(new double?[] { 0.0, 1.0 }, 0.0, 1.0, rect);

        var seg = Assert.Single(segments);
        Assert.Equal(2, seg.Count);
        AssertClose(rect.Left, seg[0].X);    // 14
        AssertClose(rect.Bottom, seg[0].Y);  // 134
        AssertClose(rect.Right, seg[1].X);   // 72.5
        AssertClose(rect.Top, seg[1].Y);     // 112
        Assert.Equal(14f, seg[0].X);
        Assert.Equal(134f, seg[0].Y);
        Assert.Equal(72.5f, seg[1].X);
        Assert.Equal(112f, seg[1].Y);
    }

    [Fact]
    public void BuildSegments_NegativeRangeTempLike_MapsMidpointToMidHeight()
    {
        var segments = Sparkline.BuildSegments(new double?[] { -10.0, 0.0, 10.0 }, -10.0, 10.0, UnitRect);
        var seg = Assert.Single(segments);
        Assert.Equal(3, seg.Count);
        AssertClose(20.0, seg[0].Y);
        AssertClose(10.0, seg[1].Y);
        AssertClose(0.0, seg[2].Y);
    }

    [Fact]
    public void BuildSegments_WithDynamicRange_TemperatureSeries()
    {
        // Temperatures 40..42 → range 36..46. Sample 40 sits 40% up (y = 12), 42 sits 60% up (y = 8),
        // 41 sits 50% up (y = 10).
        double?[] values = { 40.0, null, 42.0, 41.0 };
        var (lower, upper) = Sparkline.DynamicRange(new[] { 40.0, 42.0, 41.0 });
        Assert.Equal((36.0, 46.0), (lower, upper));

        var segments = Sparkline.BuildSegments(values, lower, upper, UnitRect);
        Assert.Equal(2, segments.Count);

        var first = Assert.Single(segments[0]);
        AssertClose(0.0, first.X);
        AssertClose(12.0, first.Y);

        var second = segments[1];
        Assert.Equal(2, second.Count);
        AssertClose(100.0 * 2 / 3, second[0].X);
        AssertClose(8.0, second[0].Y);
        AssertClose(100.0, second[1].X);
        AssertClose(10.0, second[1].Y);
    }

    [Fact]
    public void BuildSegments_ClampsValuesBeyondBothEnds()
    {
        var segments = Sparkline.BuildSegments(new double?[] { 35.0, 36.0, 41.0, 46.0, 47.0 }, 36.0, 46.0, UnitRect);
        var seg = Assert.Single(segments);
        Assert.Equal(5, seg.Count);
        AssertClose(20.0, seg[0].Y); // 35 < lower → bottom
        AssertClose(20.0, seg[1].Y); // lower → bottom
        AssertClose(10.0, seg[2].Y); // midpoint
        AssertClose(0.0, seg[3].Y);  // upper → top
        AssertClose(0.0, seg[4].Y);  // 47 > upper → top
        foreach (var p in seg)
        {
            Assert.InRange(p.Y, 0f, 20f);
            Assert.InRange(p.X, 0f, 100f);
        }
    }

    [Theory]
    [InlineData(1.0, 1.0)]     // upper == lower
    [InlineData(2.0, 1.0)]     // upper < lower
    [InlineData(double.NaN, 1.0)]
    [InlineData(0.0, double.NaN)]
    [InlineData(double.NegativeInfinity, double.PositiveInfinity)]
    [InlineData(0.0, double.PositiveInfinity)]
    public void BuildSegments_InvalidRange_ReturnsEmpty(double lower, double upper)
    {
        Assert.Empty(Sparkline.BuildSegments(new double?[] { 0.5, 0.6 }, lower, upper, UnitRect));
    }

    [Fact]
    public void BuildSegments_NonPositiveOrNonFiniteRect_ReturnsEmpty()
    {
        double?[] values = { 0.5, 0.6 };
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, 0f, 20f)));
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, 100f, 0f)));
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, -100f, 20f)));
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, 100f, -20f)));
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, float.NaN, 20f)));
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, 100f, float.NaN)));
        Assert.Empty(Sparkline.BuildSegments(values, 0.0, 1.0, new RectangleF(0f, 0f, float.PositiveInfinity, 20f)));
    }

    [Fact]
    public void BuildSegments_DoesNotMutateInput()
    {
        double?[] values = { 0.5, null, 0.25 };
        double?[] copy = (double?[])values.Clone();
        Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);
        Assert.Equal(copy, values);
    }

    [Fact]
    public void BuildSegments_SegmentsAreIndependentLists()
    {
        double?[] values = { 0.1, null, 0.2, 0.3, null, null, 0.4 };
        var segments = Sparkline.BuildSegments(values, 0.0, 1.0, UnitRect);
        Assert.Equal(3, segments.Count);
        segments[0].Add(new PointF(1f, 1f)); // mutating one segment must not touch the others
        Assert.Equal(2, segments[1].Count);
        Assert.Single(segments[2]);
    }
}
