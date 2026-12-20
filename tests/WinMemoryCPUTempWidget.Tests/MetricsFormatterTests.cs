using System.Globalization;
using WinMemoryCPUTempWidget.Metrics;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class MetricsFormatterTests
{
    private const ulong GiB = 1UL << 30;
    private const ulong MiB = 1UL << 20;

    // ---- FormatMemory: totals -------------------------------------------------------------

    [Fact]
    public void FormatMemory_ReferenceTestVector_MatchesExpected()
    {
        // Reference vector: used = 12.3 GiB, total = 16 GiB → "12.3 / 16 GB", "77%"
        var (value, percent) = MetricsFormatter.FormatMemory((ulong)(12.3 * GiB), 16 * GiB);
        Assert.Equal("12.3 / 16 GB", value);
        Assert.Equal("77%", percent);
    }

    [Theory]
    [InlineData(8, "8")]
    [InlineData(16, "16")]
    [InlineData(32, "32")]
    [InlineData(64, "64")]
    [InlineData(1, "1")]
    public void FormatMemory_WholeGigabyteTotal_HasNoDecimal(int totalGb, string expectedTotal)
    {
        var (value, _) = MetricsFormatter.FormatMemory(0, (ulong)totalGb * GiB);
        Assert.Equal($"0.0 / {expectedTotal} GB", value);
    }

    [Fact]
    public void FormatMemory_FractionalTotal_ShowsOneDecimal()
    {
        ulong total = (ulong)(15.7 * GiB); // 16857746636 bytes = 15.700000000186264 GiB
        var (value, percent) = MetricsFormatter.FormatMemory(8 * GiB, total);
        Assert.Equal("8.0 / 15.7 GB", value);
        Assert.Equal("51%", percent); // 50.9554…%
    }

    [Fact]
    public void FormatMemory_TotalOneByteBelowWholeGigabyte_IsNotTreatedAsWhole()
    {
        // Reference compares totalGB == totalGB.rounded() exactly; 16 GiB - 1 byte is 15.9999999990… GiB.
        var (value, percent) = MetricsFormatter.FormatMemory(8 * GiB, 16 * GiB - 1);
        Assert.Equal("8.0 / 16.0 GB", value);
        Assert.Equal("50%", percent);
    }

    [Fact]
    public void FormatMemory_TotalOneByteAboveWholeGigabyte_IsNotTreatedAsWhole()
    {
        var (value, _) = MetricsFormatter.FormatMemory(8 * GiB, 16 * GiB + 1);
        Assert.Equal("8.0 / 16.0 GB", value);
    }

    // ---- FormatMemory: used value (printf "%.1f" semantics) -------------------------------

    [Theory]
    [InlineData(0, "0.0")]
    [InlineData(1, "1.0")]
    [InlineData(4, "4.0")]
    [InlineData(8, "8.0")]
    [InlineData(16, "16.0")]
    public void FormatMemory_Used_AlwaysHasOneDecimal(int usedGb, string expectedUsed)
    {
        var (value, _) = MetricsFormatter.FormatMemory((ulong)usedGb * GiB, 16 * GiB);
        Assert.Equal($"{expectedUsed} / 16 GB", value);
    }

    [Fact]
    public void FormatMemory_UsedTieAtQuarterGiB_RoundsToEvenLikePrintf()
    {
        // 12.25 GiB is an exact tie at one decimal; printf("%.1f") rounds ties to even → 12.2.
        var (value, percent) = MetricsFormatter.FormatMemory(12 * GiB + GiB / 4, 16 * GiB);
        Assert.Equal("12.2 / 16 GB", value);
        Assert.Equal("77%", percent); // 76.5625%
    }

    [Fact]
    public void FormatMemory_UsedTieAtThreeQuarterGiB_RoundsToEvenLikePrintf()
    {
        // 12.75 GiB is an exact tie; ties to even → 12.8.
        var (value, percent) = MetricsFormatter.FormatMemory(12 * GiB + 3 * GiB / 4, 16 * GiB);
        Assert.Equal("12.8 / 16 GB", value);
        Assert.Equal("80%", percent); // 79.6875%
    }

    [Fact]
    public void FormatMemory_UsedSlightlyBelowDecimalTie_RoundsDownLikePrintf()
    {
        // 13260711526 bytes = 12.349999999627471 GiB (shortest round-trip decimal "12.35",
        // but the true value is below the tie, so printf("%.1f") yields "12.3").
        var (value, percent) = MetricsFormatter.FormatMemory(13_260_711_526, 16 * GiB);
        Assert.Equal("12.3 / 16 GB", value);
        Assert.Equal("77%", percent);
    }

    [Fact]
    public void FormatMemory_FractionalTotalTie_RoundsToEvenLikePrintf()
    {
        // Total of 12.25 GiB exactly → printf("%.1f") → "12.2".
        var (value, percent) = MetricsFormatter.FormatMemory(6 * GiB, 12 * GiB + GiB / 4);
        Assert.Equal("6.0 / 12.2 GB", value);
        Assert.Equal("49%", percent); // 48.9795…%
    }

    [Fact]
    public void FormatMemory_UsedAboveTotal_IsNotClamped()
    {
        var (value, percent) = MetricsFormatter.FormatMemory(20 * GiB, 16 * GiB);
        Assert.Equal("20.0 / 16 GB", value);
        Assert.Equal("125%", percent);
    }

    [Fact]
    public void FormatMemory_HugeRatioPercent_DoesNotOverflowInt()
    {
        // 2^60 bytes out of 2^30 bytes = 2^30 * 100% = 107374182400%, beyond Int32.MaxValue.
        var (_, percent) = MetricsFormatter.FormatMemory(1UL << 60, 1UL << 30);
        Assert.Equal("107374182400%", percent);
    }

    [Fact]
    public void FormatMemory_UsedEqualsTotal_IsHundredPercent()
    {
        var (value, percent) = MetricsFormatter.FormatMemory(16 * GiB, 16 * GiB);
        Assert.Equal("16.0 / 16 GB", value);
        Assert.Equal("100%", percent);
    }

    [Fact]
    public void FormatMemory_TinyUsage_RoundsToZero()
    {
        var (value, percent) = MetricsFormatter.FormatMemory(1, 16 * GiB);
        Assert.Equal("0.0 / 16 GB", value);
        Assert.Equal("0%", percent);
    }

    // ---- FormatMemory: zero total ---------------------------------------------------------

    [Theory]
    [InlineData(0UL)]
    [InlineData(123456UL)]
    [InlineData(8UL * GiB)]
    public void FormatMemory_ZeroTotal_ShowsPlaceholders(ulong used)
    {
        var (value, percent) = MetricsFormatter.FormatMemory(used, 0);
        Assert.Equal("-- / -- GB", value);
        Assert.Equal("--%", percent);
    }

    // ---- Percent rounding (round half away from zero) ---------------------------------------

    [Theory]
    [InlineData(0, 8, "0%")]
    [InlineData(1, 8, "13%")]   // 12.5 → 13 (half away from zero, not banker's 12)
    [InlineData(3, 8, "38%")]   // 37.5 → 38
    [InlineData(5, 8, "63%")]   // 62.5 → 63 (banker's would be 62)
    [InlineData(7, 8, "88%")]   // 87.5 → 88
    [InlineData(1, 16, "6%")]   // 6.25 → 6
    [InlineData(1, 3, "33%")]   // 33.33… → 33
    [InlineData(2, 3, "67%")]   // 66.66… → 67 (rounds, not truncates)
    [InlineData(3, 4, "75%")]
    [InlineData(5, 4, "125%")]
    [InlineData(2, 1, "200%")]
    public void FormatMemory_Percent_RoundsAwayFromZero(int usedGb, int totalGb, string expected)
    {
        var (_, percent) = MetricsFormatter.FormatMemory((ulong)usedGb * GiB, (ulong)totalGb * GiB);
        Assert.Equal(expected, percent);
    }

    [Theory]
    [InlineData(255, 256, "100%")] // 99.609375%
    [InlineData(1, 256, "0%")]     // 0.390625%
    [InlineData(1, 8192, "0%")]    // 0.0122%
    public void FormatMemory_Percent_SmallAndNearFullRanges(int usedMib, int totalMib, string expected)
    {
        var (_, percent) = MetricsFormatter.FormatMemory((ulong)usedMib * MiB, (ulong)totalMib * MiB);
        Assert.Equal(expected, percent);
    }

    // ---- FormatVram: same rules as memory -------------------------------------------------

    [Fact]
    public void FormatVram_SameRulesAsMemory()
    {
        Assert.Equal(("3.0 / 4 GB", "75%"), MetricsFormatter.FormatVram(3 * GiB, 4 * GiB));
        Assert.Equal(("6.5 / 8 GB", "81%"), MetricsFormatter.FormatVram((ulong)(6.5 * GiB), 8 * GiB)); // 81.25%
        Assert.Equal(("0.0 / 8 GB", "0%"), MetricsFormatter.FormatVram(0, 8 * GiB));
        Assert.Equal(("4.0 / 8 GB", "50%"), MetricsFormatter.FormatVram(4 * GiB, 8 * GiB));
        Assert.Equal(("12.2 / 16 GB", "77%"), MetricsFormatter.FormatVram(12 * GiB + GiB / 4, 16 * GiB));
        Assert.Equal(("0.0 / 15.7 GB", "0%"), MetricsFormatter.FormatVram(0, (ulong)(15.7 * GiB)));
        Assert.Equal(("10.0 / 16 GB", "63%"), MetricsFormatter.FormatVram(10 * GiB, 16 * GiB)); // 62.5% → 63%
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(123456UL)]
    [InlineData(8UL * GiB)]
    public void FormatVram_ZeroTotal_ShowsPlaceholders(ulong used)
    {
        var (value, percent) = MetricsFormatter.FormatVram(used, 0);
        Assert.Equal("-- / -- GB", value);
        Assert.Equal("--%", percent);
    }

    [Fact]
    public void FormatMemory_AndFormatVram_Agree()
    {
        ulong[] usedCases = { 0, 1, 3 * GiB + 12345, 12 * GiB + GiB / 4, 16 * GiB, 20 * GiB };
        ulong[] totalCases = { 0, 4 * GiB, 16 * GiB, 16 * GiB - 1, (ulong)(15.7 * GiB) };
        foreach (ulong used in usedCases)
        foreach (ulong total in totalCases)
            Assert.Equal(MetricsFormatter.FormatMemory(used, total), MetricsFormatter.FormatVram(used, total));
    }

    // ---- FormatTemperature ----------------------------------------------------------------

    [Fact]
    public void FormatTemperature_Null_ShowsPlaceholder()
    {
        Assert.Equal("--°C", MetricsFormatter.FormatTemperature(null));
    }

    [Theory]
    [InlineData(42.4, "42°C")]   // reference test vector
    [InlineData(42.0, "42°C")]
    [InlineData(42.49, "42°C")]
    [InlineData(42.51, "43°C")]
    [InlineData(42.5, "43°C")]   // tie → away from zero (banker's would be 42)
    [InlineData(0.5, "1°C")]     // banker's would be 0
    [InlineData(55.5, "56°C")]
    [InlineData(79.5, "80°C")]
    [InlineData(80.5, "81°C")]   // banker's would be 80
    [InlineData(99.6, "100°C")]
    [InlineData(100.0, "100°C")]
    [InlineData(-0.5, "-1°C")]   // tie → away from zero
    [InlineData(-0.6, "-1°C")]
    [InlineData(-1.5, "-2°C")]   // banker's would be -2 as well
    [InlineData(-42.5, "-43°C")]
    [InlineData(0.0, "0°C")]
    [InlineData(0.4, "0°C")]
    [InlineData(-0.4, "0°C")]    // reference Int((-0.4).rounded()) == 0, never "-0"
    public void FormatTemperature_RoundsAwayFromZero_AndNeverPrintsNegativeZero(double celsius, string expected)
    {
        Assert.Equal(expected, MetricsFormatter.FormatTemperature(celsius));
    }

    [Fact]
    public void FormatTemperature_NegativeZeroInput_PrintsPlainZero()
    {
        double negativeZero = BitConverter.Int64BitsToDouble(unchecked((long)0x8000_0000_0000_0000));
        Assert.True(double.IsNegative(negativeZero));

        Assert.Equal("0°C", MetricsFormatter.FormatTemperature(negativeZero));
        Assert.Equal("0°C", MetricsFormatter.FormatTemperature(-0.25));
        Assert.Equal("0°C", MetricsFormatter.FormatTemperature(-0.49));
        Assert.Equal("-1°C", MetricsFormatter.FormatTemperature(-0.5));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void FormatTemperature_NonFinite_ShowsPlaceholder(double celsius)
    {
        Assert.Equal("--°C", MetricsFormatter.FormatTemperature(celsius));
    }

    // ---- TemperatureFraction --------------------------------------------------------------

    [Theory]
    [InlineData(null, 0.0)]
    [InlineData(-100.0, 0.0)]
    [InlineData(-50.0, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 0.01)]
    [InlineData(25.0, 0.25)]
    [InlineData(50.0, 0.5)]
    [InlineData(80.0, 0.8)]
    [InlineData(99.9, 0.999)]
    [InlineData(100.0, 1.0)]
    [InlineData(120.0, 1.0)]
    [InlineData(150.0, 1.0)]
    public void TemperatureFraction_MapsCelsiusToClampedUnitRange(double? celsius, double expected)
    {
        Assert.Equal(expected, MetricsFormatter.TemperatureFraction(celsius), 12);
    }

    // ---- Culture independence -------------------------------------------------------------

    [Fact]
    public void Formatting_UsesInvariantCulture_RegardlessOfCurrentCulture()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var german = new CultureInfo("de-DE"); // decimal comma
            CultureInfo.CurrentCulture = german;
            CultureInfo.CurrentUICulture = german;

            var (value, percent) = MetricsFormatter.FormatMemory((ulong)(12.3 * GiB), 16 * GiB);
            Assert.Equal("12.3 / 16 GB", value);
            Assert.Equal("77%", percent);
            Assert.Equal("4.0 / 8 GB", MetricsFormatter.FormatMemory(4 * GiB, 8 * GiB).Value);
            Assert.Equal("8.0 / 15.7 GB", MetricsFormatter.FormatMemory(8 * GiB, (ulong)(15.7 * GiB)).Value);
            Assert.Equal("42°C", MetricsFormatter.FormatTemperature(42.4));
            Assert.Equal("--°C", MetricsFormatter.FormatTemperature(null));
            Assert.Equal("0.5", MetricsFormatter.TemperatureFraction(50.0).ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
}
