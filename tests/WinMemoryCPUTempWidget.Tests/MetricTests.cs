using WinMemoryCPUTempWidget.Metrics;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class MetricTests
{
    private const ulong GiB = 1UL << 30;

    [Fact]
    public void Empty_HasZeroTotals_NoTemperature_AndPlaceholderFractions()
    {
        MetricsSample empty = MetricsSample.Empty;

        Assert.Equal(0UL, empty.MemoryUsedBytes);
        Assert.Equal(0UL, empty.MemoryTotalBytes);
        Assert.Equal(0UL, empty.VramUsedBytes);
        Assert.Equal(0UL, empty.VramTotalBytes);
        Assert.Null(empty.TemperatureC);
        Assert.False(empty.HasMemory);
        Assert.False(empty.HasVram);
        Assert.Equal(0.0, empty.MemoryFraction);
        Assert.Equal(0.0, empty.VramFraction);
    }

    [Theory]
    [InlineData(0UL, 8UL, 0.0)]
    [InlineData(2UL, 8UL, 0.25)]
    [InlineData(4UL, 8UL, 0.5)]
    [InlineData(6UL, 8UL, 0.75)]
    [InlineData(8UL, 8UL, 1.0)]
    [InlineData(12UL, 8UL, 1.5)] // not clamped, same as reference Double(used) / Double(total)
    public void MemoryFraction_IsUsedOverTotal(ulong usedGb, ulong totalGb, double expected)
    {
        var sample = new MetricsSample(usedGb * GiB, totalGb * GiB, 0, 0, null);
        Assert.Equal(expected, sample.MemoryFraction, 12);
    }

    [Fact]
    public void MemoryFraction_ZeroTotal_IsZero()
    {
        Assert.Equal(0.0, new MetricsSample(4 * GiB, 0, 0, 0, null).MemoryFraction);
        Assert.Equal(0.0, new MetricsSample(4 * GiB, 0, 2 * GiB, 4 * GiB, null).MemoryFraction); // vram does not leak in
    }

    [Theory]
    [InlineData(0UL, 6UL, 0.0)]
    [InlineData(3UL, 6UL, 0.5)]
    [InlineData(4UL, 6UL, 0.6666666666666666)]
    [InlineData(6UL, 6UL, 1.0)]
    [InlineData(9UL, 6UL, 1.5)]
    public void VramFraction_IsUsedOverTotal(ulong usedGb, ulong totalGb, double expected)
    {
        var sample = new MetricsSample(0, 16 * GiB, usedGb * GiB, totalGb * GiB, null);
        Assert.Equal(expected, sample.VramFraction, 12);
    }

    [Fact]
    public void VramFraction_ZeroTotal_IsZero()
    {
        Assert.Equal(0.0, new MetricsSample(0, 16 * GiB, 2 * GiB, 0, null).VramFraction);
    }

    [Fact]
    public void HasMemory_AndHasVram_DependOnlyOnTotal()
    {
        Assert.True(new MetricsSample(0, 1, 0, 0, null).HasMemory);         // zero used but total known
        Assert.False(new MetricsSample(4 * GiB, 0, 0, 0, null).HasMemory);  // used set but total unknown
        Assert.True(new MetricsSample(0, 0, 0, 1, null).HasVram);
        Assert.False(new MetricsSample(0, 0, 4 * GiB, 0, null).HasVram);
    }

    [Fact]
    public void Fractions_ZeroTotal_AreZero_ForHighThresholdsToo()
    {
        MetricsSample empty = MetricsSample.Empty;
        Assert.False(Thresholds.IsMemoryHigh(empty.MemoryFraction));
        Assert.False(Thresholds.IsVramHigh(empty.VramFraction));
    }

    [Fact]
    public void ValueEquality_ComparesAllFields()
    {
        var a = new MetricsSample(1, 2, 3, 4, 55.5);
        var b = new MetricsSample(1, 2, 3, 4, 55.5);

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());

        Assert.NotEqual(a, a with { MemoryUsedBytes = 9 });
        Assert.NotEqual(a, a with { MemoryTotalBytes = 9 });
        Assert.NotEqual(a, a with { VramUsedBytes = 9 });
        Assert.NotEqual(a, a with { VramTotalBytes = 9 });
        Assert.NotEqual(a, a with { TemperatureC = 56.0 });
        Assert.NotEqual(a, a with { TemperatureC = null });
    }

    [Fact]
    public void Temperature_IsNullable_AndCarriedThrough()
    {
        var withTemp = new MetricsSample(1, 2, 3, 4, 42.5);
        var noTemp = new MetricsSample(1, 2, 3, 4, null);

        Assert.Equal(42.5, withTemp.TemperatureC);
        Assert.Null(noTemp.TemperatureC);
        Assert.Equal("43°C", MetricsFormatter.FormatTemperature(withTemp.TemperatureC));
        Assert.Equal("--°C", MetricsFormatter.FormatTemperature(noTemp.TemperatureC));
    }

    [Fact]
    public void SampleFlowsThroughStoreAndFormatter()
    {
        var store = new MetricsStore(3);
        store.Append(new MetricsSample(8 * GiB, 16 * GiB, 3 * GiB, 4 * GiB, 55.5));
        store.Append(new MetricsSample(14 * GiB, 16 * GiB, 4 * GiB, 4 * GiB, 82.0));
        store.Append(MetricsSample.Empty);

        MetricsSample[] snapshot = store.Snapshot();
        Assert.Equal(3, snapshot.Length);

        var latest = snapshot[1];
        Assert.True(Thresholds.IsMemoryHigh(latest.MemoryFraction)); // 87.5% > 85%
        Assert.True(Thresholds.IsVramHigh(latest.VramFraction));     // 100% > 85%
        Assert.True(Thresholds.IsTemperatureHigh(latest.TemperatureC!.Value));
        Assert.Equal(("14.0 / 16 GB", "88%"), MetricsFormatter.FormatMemory(latest.MemoryUsedBytes, latest.MemoryTotalBytes)); // 87.5% → 88
        Assert.Equal(("4.0 / 4 GB", "100%"), MetricsFormatter.FormatVram(latest.VramUsedBytes, latest.VramTotalBytes));
        Assert.Equal("82°C", MetricsFormatter.FormatTemperature(latest.TemperatureC));
        Assert.Equal(0.82, MetricsFormatter.TemperatureFraction(latest.TemperatureC), 12);

        // Last sample is the empty/unavailable one: formatter placeholders.
        var unavailable = snapshot[2];
        Assert.False(unavailable.HasMemory);
        Assert.Equal(("-- / -- GB", "--%"), MetricsFormatter.FormatMemory(unavailable.MemoryUsedBytes, unavailable.MemoryTotalBytes));
        Assert.Equal(("-- / -- GB", "--%"), MetricsFormatter.FormatVram(unavailable.VramUsedBytes, unavailable.VramTotalBytes));
        Assert.Equal("--°C", MetricsFormatter.FormatTemperature(unavailable.TemperatureC));
        Assert.Equal(0.0, MetricsFormatter.TemperatureFraction(unavailable.TemperatureC));
    }
}
