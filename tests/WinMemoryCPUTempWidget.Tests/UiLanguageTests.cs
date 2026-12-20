using System.Globalization;
using WinMemoryCPUTempWidget.Metrics;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class UiLanguageTests
{
    // ---- IsChineseTag: mirrors the reference language resolution -----------------------------

    [Theory]
    [InlineData("zh", true)]
    [InlineData("zh-Hans", true)]
    [InlineData("zh-Hans-CN", true)]
    [InlineData("zh-CN", true)]
    [InlineData("zh-SG", true)]
    [InlineData("zh-hans", true)]
    [InlineData("zh-hans-cn", true)]
    [InlineData("zh-cn", true)]
    [InlineData("zh-sg", true)]
    [InlineData("ZH", true)]
    [InlineData("ZH-CN", true)]
    [InlineData("ZH-HANS", true)]
    [InlineData("Zh-Sg", true)]
    [InlineData("  zh-CN  ", true)] // trimmed defensively
    [InlineData("zh-Hant", false)]
    [InlineData("zh-Hant-TW", false)]
    [InlineData("zh-TW", false)]
    [InlineData("zh-HK", false)]
    [InlineData("zh-MO", false)]
    [InlineData("zh-cn-hant", true)] // prefix rule: anything starting with zh-cn matches
    [InlineData("zhx", false)]
    [InlineData("zho", false)]       // only exact "zh" matches, not any "zh*"
    [InlineData("en", false)]
    [InlineData("en-US", false)]
    [InlineData("ja-JP", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsChineseTag_MatchesReferenceRules(string? tag, bool expected)
    {
        Assert.Equal(expected, UiLanguage.IsChineseTag(tag));
    }

    // ---- Labels driven by CurrentUICulture --------------------------------------------------

    private static T WithUiCulture<T>(string cultureName, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
            return body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Theory]
    [InlineData("zh")]
    [InlineData("zh-CN")]
    [InlineData("zh-Hans")]
    [InlineData("zh-Hans-CN")]
    [InlineData("zh-SG")]
    public void ChineseCultures_UseChineseLabels(string cultureName)
    {
        WithUiCulture(cultureName, () =>
        {
            Assert.True(UiLanguage.IsChinese);
            Assert.Equal("内存", UiLanguage.MemoryLabel);
            Assert.Equal("显存", UiLanguage.VramLabel);
            Assert.Equal("CPU 温度", UiLanguage.TemperatureLabel);
            return 0;
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("en-US")]
    [InlineData("en-GB")]
    [InlineData("ja-JP")]
    [InlineData("de-DE")]
    [InlineData("zh-TW")]
    [InlineData("zh-HK")]
    [InlineData("zh-Hant-TW")]
    public void NonSimplifiedChineseCultures_FallBackToEnglishLabels(string cultureName)
    {
        WithUiCulture(cultureName, () =>
        {
            Assert.False(UiLanguage.IsChinese);
            Assert.Equal("Memory", UiLanguage.MemoryLabel);
            Assert.Equal("VRAM", UiLanguage.VramLabel);
            Assert.Equal("CPU Temp", UiLanguage.TemperatureLabel);
            return 0;
        });
    }

    [Fact]
    public void InvariantCulture_UsesEnglishLabels()
    {
        CultureInfo previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            Assert.False(UiLanguage.IsChinese);
            Assert.Equal("Memory", UiLanguage.MemoryLabel);
            Assert.Equal("VRAM", UiLanguage.VramLabel);
            Assert.Equal("CPU Temp", UiLanguage.TemperatureLabel);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void IsChinese_AgreesWithIsChineseTagOnCurrentUiCulture()
    {
        foreach (string name in new[] { "zh-CN", "zh-SG", "zh-Hans", "en-US", "ja-JP", "zh-TW" })
        {
            WithUiCulture(name, () =>
            {
                Assert.Equal(UiLanguage.IsChineseTag(CultureInfo.CurrentUICulture.Name), UiLanguage.IsChinese);
                return 0;
            });
        }
    }

    [Fact]
    public void Labels_MatchReferenceStrings()
    {
        // Reference: zhHans "内存" / "CPU 温度"; en "Memory" / "CPU Temp". VRAM is our addition.
        WithUiCulture("en-US", () =>
        {
            Assert.Equal("Memory", UiLanguage.MemoryLabel);
            Assert.Equal("CPU Temp", UiLanguage.TemperatureLabel);
            return 0;
        });
        WithUiCulture("zh-CN", () =>
        {
            Assert.Equal("内存", UiLanguage.MemoryLabel);
            Assert.Equal("CPU 温度", UiLanguage.TemperatureLabel);
            return 0;
        });
    }
}
