using WinMemoryCPUTempWidget.Metrics;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class ThresholdsTests
{
    [Fact]
    public void ThresholdConstants_MatchReference()
    {
        Assert.Equal(0.85, Thresholds.MemoryHighFraction);
        Assert.Equal(0.85, Thresholds.VramHighFraction);
        Assert.Equal(80.0, Thresholds.TemperatureHighCelsius);
    }

    // ---- Memory: strictly greater than 0.85 -------------------------------------------------

    [Theory]
    [InlineData(0.0, false)]
    [InlineData(0.5, false)]
    [InlineData(0.849999999, false)]
    [InlineData(0.85, false)]      // boundary is NOT high (strict >)
    [InlineData(0.8500000001, true)]
    [InlineData(0.86, true)]       // reference test vector
    [InlineData(0.99, true)]
    [InlineData(1.0, true)]
    [InlineData(1.2, true)]
    public void IsMemoryHigh_IsStrictlyGreaterThanPoint85(double fraction, bool expected)
    {
        Assert.Equal(expected, Thresholds.IsMemoryHigh(fraction));
    }

    [Fact]
    public void IsMemoryHigh_BoundaryNeighbours()
    {
        Assert.False(Thresholds.IsMemoryHigh(0.85));
        Assert.False(Thresholds.IsMemoryHigh(Math.BitDecrement(0.85))); // largest double below 0.85
        Assert.True(Thresholds.IsMemoryHigh(Math.BitIncrement(0.85)));  // smallest double above 0.85
    }

    // ---- VRAM: same rule as memory ----------------------------------------------------------

    [Theory]
    [InlineData(0.0, false)]
    [InlineData(0.5, false)]
    [InlineData(0.849999999, false)]
    [InlineData(0.85, false)]      // boundary is NOT high (strict >)
    [InlineData(0.8500000001, true)]
    [InlineData(0.86, true)]
    [InlineData(1.0, true)]
    [InlineData(1.2, true)]
    public void IsVramHigh_IsStrictlyGreaterThanPoint85(double fraction, bool expected)
    {
        Assert.Equal(expected, Thresholds.IsVramHigh(fraction));
    }

    [Fact]
    public void IsVramHigh_BoundaryNeighbours()
    {
        Assert.False(Thresholds.IsVramHigh(0.85));
        Assert.False(Thresholds.IsVramHigh(Math.BitDecrement(0.85)));
        Assert.True(Thresholds.IsVramHigh(Math.BitIncrement(0.85)));
    }

    // ---- Temperature: greater than or equal to 80 °C ----------------------------------------

    [Theory]
    [InlineData(-40.0, false)]
    [InlineData(0.0, false)]
    [InlineData(79.9, false)]         // reference test vector
    [InlineData(79.999999, false)]
    [InlineData(80.0, true)]          // boundary IS high (>=)
    [InlineData(80.000001, true)]
    [InlineData(80.5, true)]
    [InlineData(100.0, true)]
    public void IsTemperatureHigh_IsGreaterThanOrEqualTo80(double celsius, bool expected)
    {
        Assert.Equal(expected, Thresholds.IsTemperatureHigh(celsius));
    }

    [Fact]
    public void IsTemperatureHigh_BoundaryNeighbours()
    {
        Assert.False(Thresholds.IsTemperatureHigh(Math.BitDecrement(80.0))); // largest double below 80
        Assert.True(Thresholds.IsTemperatureHigh(80.0));
        Assert.True(Thresholds.IsTemperatureHigh(Math.BitIncrement(80.0)));
    }

    [Fact]
    public void Thresholds_WorkOnSampleFractions()
    {
        const ulong gib = 1UL << 30;
        var calm = new MetricsSample(85 * gib / 100, gib, 80 * gib / 100, gib, 79.9);
        var hot = new MetricsSample(86 * gib / 100, gib, 86 * gib / 100, gib, 80.0);

        Assert.False(Thresholds.IsMemoryHigh(calm.MemoryFraction));
        Assert.False(Thresholds.IsVramHigh(calm.VramFraction));
        Assert.False(Thresholds.IsTemperatureHigh(calm.TemperatureC!.Value));

        Assert.True(Thresholds.IsMemoryHigh(hot.MemoryFraction));
        Assert.True(Thresholds.IsVramHigh(hot.VramFraction));
        Assert.True(Thresholds.IsTemperatureHigh(hot.TemperatureC!.Value));
    }
}
