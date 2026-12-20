using WinMemoryCPUTempWidget.Sampling;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class CpuTemperatureSamplerTests
{
    private static double? Select(params (string Name, float? Value)[] sensors)
        => CpuTemperatureSampler.SelectTemperature(sensors);

    [Fact]
    public void SelectTemperature_ReturnsNull_WhenEmpty()
    {
        Assert.Null(Select());
        Assert.Null(CpuTemperatureSampler.SelectTemperature(Array.Empty<(string, float?)>()));
    }

    [Fact]
    public void SelectTemperature_PrefersMaxCore_OverPackageAndHigherNonCore()
    {
        double? result = Select(
            ("P-Core #1", 60f),
            ("P-Core #2", 72.5f),
            ("E-Core #1", 55f),
            ("CPU Package", 80f),
            ("System", 95f));

        Assert.Equal<double?>(72.5, result);
    }

    [Fact]
    public void SelectTemperature_SupportsNonHybridCpuCoreNames()
    {
        double? result = Select(
            ("CPU Core #1", 45f),
            ("CPU Core #2", 51f),
            ("Core Max", 51f),
            ("Core Average", 48f),
            ("CPU Package", 55f));

        Assert.Equal<double?>(51.0, result);
    }

    [Fact]
    public void SelectTemperature_MatchesCoreNamesCaseInsensitively()
    {
        Assert.Equal<double?>(49.0, Select(("cpu core #1", 44f), ("CORE #2", 49f), ("cpu package", 60f)));
    }

    [Fact]
    public void SelectTemperature_TakesMax_WhenCoreMaxAndCoreAverageArePresent()
    {
        // LHM derives Core Max = max(cores) and Core Average = avg(cores); taking the max over all
        // "Core" sensors therefore still yields the hottest core.
        double? result = Select(
            ("P-Core #1", 70f),
            ("E-Core #1", 60f),
            ("Core Max", 71f),
            ("Core Average", 65f),
            ("CPU Package", 90f));

        Assert.Equal<double?>(71.0, result);

        Assert.Equal<double?>(70.0, Select(("Core Average", 64f), ("Core Max", 70f)));
        // A core-derived sensor outranks the package sensor.
        Assert.Equal<double?>(64.0, Select(("Core Average", 64f), ("CPU Package", 80f)));
    }

    [Fact]
    public void SelectTemperature_FallsBackToPackage_WhenNoCoreSensorsQualify()
    {
        double? result = Select(
            ("Core Max", null),
            ("Core Average", null),
            ("P-Core #1", null),
            ("E-Core #1", null),
            ("CPU Package", 62f),
            ("P-Core #1 Distance to TjMax", null),
            ("System", 90f),
            ("VRM", 40f));

        Assert.Equal<double?>(62.0, result);
    }

    [Fact]
    public void SelectTemperature_MatchesPackageNamesCaseInsensitively()
    {
        Assert.Equal<double?>(61.5, Select(("Cpu Package", 61.5f), ("System", 90f)));
    }

    [Fact]
    public void SelectTemperature_PrefersExactCpuPackage_AmongPackageSensors()
    {
        // An exact "CPU Package" wins over other "Package" names even when those are higher.
        Assert.Equal<double?>(62.0, Select(("CPU Package", 62f), ("Package", 75f)));
        // Several exact matches: the maximum is used.
        Assert.Equal<double?>(66.0, Select(("CPU Package", 62f), ("cpu package", 66f)));
        // No exact match: the maximum package-named value is used.
        Assert.Equal<double?>(70.0, Select(("Other Package", 66f), ("Package #2", 70f)));
    }

    [Fact]
    public void SelectTemperature_FallsBackToAnyValidSensor_TakingMax()
    {
        double? result = Select(("System", 41f), ("VRM", 48.5f), ("Ambient", 30f));

        Assert.Equal<double?>(48.5, result);
    }

    [Fact]
    public void SelectTemperature_AcceptsInclusiveBoundaries()
    {
        Assert.Equal<double?>(CpuTemperatureSampler.MinValidCelsius, Select(("Core #1", 10f)));
        Assert.Equal<double?>(CpuTemperatureSampler.MaxValidCelsius, Select(("Core #1", 120f)));
        Assert.Equal<double?>(10.0, Select(("CPU Package", 10.0f)));
        Assert.Equal<double?>(120.0, Select(("System", 120.0f)));
    }

    [Fact]
    public void SelectTemperature_FiltersOutOfRangeValues()
    {
        // Out-of-range core values are ignored, so the package value is used instead.
        Assert.Equal<double?>(50.0, Select(("Core #1", 9.99f), ("Core #2", 120.01f), ("CPU Package", 50f)));
        // Out-of-range values never reach the "any valid" fallback.
        Assert.Null(Select(("System", 9.5f), ("VRM", 120.5f), ("Ambient", -40f)));
    }

    [Fact]
    public void SelectTemperature_IgnoresNaNInfinityAndNull()
    {
        double? result = Select(
            ("Core #1", float.NaN),
            ("Core #2", float.PositiveInfinity),
            ("Core #3", float.NegativeInfinity),
            ("Core #4", null),
            ("CPU Package", 55f));

        Assert.Equal<double?>(55.0, result);

        Assert.Null(Select(
            ("Core #1", float.NaN),
            ("CPU Package", float.PositiveInfinity),
            ("System", float.NegativeInfinity),
            ("VRM", null)));
    }

    [Fact]
    public void SelectTemperature_IgnoresDistanceToTjMaxSensors()
    {
        // LHM 0.9.6 on the i9-14900HX exposes "P-Core #n Distance to TjMax" sensors in °C units that are
        // deltas to TjMax, not absolute temperatures; they must never be picked or beat the real cores.
        double? result = Select(
            ("P-Core #1", 62f),
            ("E-Core #1", 58f),
            ("P-Core #1 Distance to TjMax", 100f),
            ("E-Core #1 Distance to TjMax", 100f),
            ("CPU Package", 66f));

        Assert.Equal<double?>(62.0, result);

        Assert.Null(Select(("P-Core #1 Distance to TjMax", 40f)));
        Assert.Null(Select(("core #1 DISTANCE TO TJMAX", 90f)));
    }

    [Fact]
    public void SelectTemperature_HandlesFullRaptorLakeSensorSet()
    {
        // Sensor names as reported by LibreHardwareMonitorLib 0.9.6 for an Intel Core i9-14900HX.
        double? result = Select(
            ("Core Max", 74f),
            ("Core Average", 63f),
            ("P-Core #1", 70f),
            ("P-Core #2", 74f),
            ("P-Core #3", 65f),
            ("E-Core #1", 55f),
            ("E-Core #2", 58f),
            ("CPU Package", 78f),
            ("P-Core #1 Distance to TjMax", 30f),
            ("P-Core #2 Distance to TjMax", 26f),
            ("E-Core #1 Distance to TjMax", 40f),
            ("E-Core #2 Distance to TjMax", 37f));

        Assert.Equal<double?>(74.0, result);

        // Package-only CPU (core sensors null): the package value is used.
        double? packageOnly = Select(
            ("Core Max", null),
            ("Core Average", null),
            ("P-Core #1", null),
            ("E-Core #1", null),
            ("CPU Package", 66f),
            ("P-Core #1 Distance to TjMax", null));

        Assert.Equal<double?>(66.0, packageOnly);
    }

    [Fact]
    public void SelectTemperature_TreatsNullNameAsUnnamedOtherSensor()
    {
        Assert.Equal<double?>(50.0, Select((null!, 50f)));
    }

    [Fact]
    public void Initialize_NeverThrows_AndDiagnosticsAreUsable()
    {
        using CpuTemperatureSampler sampler = new CpuTemperatureSampler();

        Assert.False(sampler.IsInitialized);
        Assert.Null(sampler.LastError);
        Assert.Null(sampler.ReadTemperatureC());

        Exception? exception = Record.Exception(sampler.Initialize);
        Assert.Null(exception);

        if (sampler.IsInitialized)
        {
            double? temperature = sampler.ReadTemperatureC();
            if (temperature.HasValue)
            {
                Assert.InRange(
                    temperature.Value,
                    CpuTemperatureSampler.MinValidCelsius,
                    CpuTemperatureSampler.MaxValidCelsius);
            }
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(sampler.LastError));
            Assert.Null(sampler.ReadTemperatureC());
        }

        string diagnostics = sampler.GetDiagnostics();
        Assert.False(string.IsNullOrWhiteSpace(diagnostics));
        Assert.Contains("IsInitialized", diagnostics);

        // Calling Initialize again and disposing twice must stay harmless.
        Assert.Null(Record.Exception(sampler.Initialize));
        Assert.Null(Record.Exception(sampler.Dispose));
        Assert.Null(Record.Exception(sampler.Dispose));
        Assert.False(sampler.IsInitialized);
        Assert.Null(sampler.ReadTemperatureC());
        Assert.False(string.IsNullOrWhiteSpace(sampler.GetDiagnostics()));
    }
}
