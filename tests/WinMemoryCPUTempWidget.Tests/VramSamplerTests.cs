using System.Globalization;
using WinMemoryCPUTempWidget.Sampling;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class VramSamplerTests
{
    [Fact]
    public void FormatLuid_MatchesPdhInstanceNameFormat()
    {
        Assert.Equal("luid_0x00000000_0x00014FEB_phys_0", VramSampler.FormatLuid(0, 0x00014FEB));
    }

    [Fact]
    public void FormatLuid_UsesUppercaseHex_WithEightDigitPadding()
    {
        Assert.Equal("luid_0x0000000A_0x0000ABCD_phys_0", VramSampler.FormatLuid(0x0000000A, 0x0000ABCD));
        Assert.Equal("luid_0xDEADBEEF_0xFFFFFFFF_phys_0", VramSampler.FormatLuid(0xDEADBEEF, 0xFFFFFFFF));
    }

    [Fact]
    public void FormatLuid_HonorsPartitionArgument()
    {
        Assert.Equal("luid_0x00000001_0x00000002_phys_3", VramSampler.FormatLuid(1, 2, 3));
    }

    [Fact]
    public void FormatLuid_IsCultureInvariant()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("luid_0x00000000_0x00014FEB_phys_0", VramSampler.FormatLuid(0, 0x14FEB));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void TryRead_NeverThrows()
    {
        using var sampler = new VramSampler();
        Exception? ex = Record.Exception(() => sampler.TryRead(out _));
        Assert.Null(ex);
    }

    [Fact]
    public void TryRead_RepeatedCalls_NeverThrow_AndRespectInvariants()
    {
        using var sampler = new VramSampler();
        for (int i = 0; i < 3; i++)
        {
            VramReading reading = default;
            bool ok = false;
            Exception? ex = Record.Exception(() => ok = sampler.TryRead(out reading));
            Assert.Null(ex);

            if (ok)
            {
                Assert.True(reading.IsValid);
                Assert.True(reading.TotalBytes > 0);
                Assert.True(reading.UsedBytes <= reading.TotalBytes);
            }
            else
            {
                Assert.False(reading.IsValid);
            }
        }
    }

    [Fact]
    public void TryRead_AfterDispose_ReturnsFalseAndDefaultReading()
    {
        var sampler = new VramSampler();
        sampler.Dispose();

        bool ok = sampler.TryRead(out VramReading reading);

        Assert.False(ok);
        Assert.Equal(default, reading);
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var sampler = new VramSampler();
        Exception? ex = Record.Exception(() =>
        {
            sampler.Dispose();
            sampler.Dispose();
            sampler.Dispose();
        });
        Assert.Null(ex);
    }

    [Fact]
    public void GetDiagnostics_NeverThrows_AndReturnsMultiLineText()
    {
        using var sampler = new VramSampler();
        string? text = null;
        Exception? ex = Record.Exception(() => text = sampler.GetDiagnostics());

        Assert.Null(ex);
        Assert.NotNull(text);
        Assert.Contains("VramSampler", text);
        Assert.Contains("adapter:", text);
        Assert.Contains("last error:", text);
        Assert.True(text!.Split('\n').Length > 3);
    }

    [Fact]
    public void GetDiagnostics_AfterDispose_NeverThrows()
    {
        var sampler = new VramSampler();
        _ = sampler.TryRead(out _);
        sampler.Dispose();

        string? text = null;
        Exception? ex = Record.Exception(() => text = sampler.GetDiagnostics());

        Assert.Null(ex);
        Assert.NotNull(text);
        Assert.Contains("disposed", text);
    }

    /// <summary>
    /// Tolerant integration test: on a system with a hardware GPU and the PDH counter available,
    /// reads must be valid and sane; otherwise the sampler must simply report invalid without throwing.
    /// </summary>
    [Fact]
    public void TryRead_Integration_ReturnsSaneValues_WhenCounterAvailable()
    {
        using var sampler = new VramSampler();

        bool ok = sampler.TryRead(out VramReading reading);
        string diag = sampler.GetDiagnostics();

        if (!ok)
        {
            Assert.False(reading.IsValid, diag);
            Assert.Equal(0UL, reading.UsedBytes);
            return;
        }

        Assert.True(reading.IsValid, diag);
        Assert.True(reading.TotalBytes > 0, diag);
        Assert.True(reading.UsedBytes <= reading.TotalBytes, diag);

        // Second read exercises the steady-state path (no re-init).
        Assert.True(sampler.TryRead(out VramReading second), diag);
        Assert.True(second.IsValid, diag);
        Assert.Equal(reading.TotalBytes, second.TotalBytes);
        Assert.True(second.UsedBytes <= second.TotalBytes, diag);
    }
}
