using System.Diagnostics;
using WinMemoryCPUTempWidget.Metrics;
using WinMemoryCPUTempWidget.Sampling;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class MetricsEngineTests
{
    private static bool WaitUntil(Func<bool> condition, int timeoutMs = 10000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition())
                return true;
            Thread.Sleep(20);
        }
        return condition();
    }

    [Fact]
    public void Start_RaisesSamples_AndPauseStopsThem()
    {
        var events = new List<MetricsSample[]>();
        var gate = new object();
        int Count() { lock (gate) return events.Count; }

        using var engine = new MetricsEngine();
        Assert.False(engine.IsRunning);
        engine.Updated += snapshot => { lock (gate) events.Add(snapshot); };

        engine.Start();
        Assert.True(engine.IsRunning);

        // The worker samples once immediately, then again right after temperature init.
        Assert.True(WaitUntil(() => Count() >= 2), "expected initial samples");
        MetricsSample[] first;
        lock (gate) first = events[0];
        Assert.NotEmpty(first);

        engine.Pause();
        Assert.False(engine.IsRunning);
        Thread.Sleep(300); // let any in-flight sample finish
        int afterPause;
        lock (gate) afterPause = events.Count;

        Thread.Sleep(1600);
        lock (gate) Assert.Equal(afterPause, events.Count);
    }

    [Fact]
    public void Resume_ClearsHistory_ThenSamplesImmediately()
    {
        var events = new List<MetricsSample[]>();
        var gate = new object();
        int Count() { lock (gate) return events.Count; }

        using var engine = new MetricsEngine();
        engine.Updated += snapshot => { lock (gate) events.Add(snapshot); };
        engine.Start();
        Assert.True(WaitUntil(() => Count() >= 2), "expected initial samples");

        engine.Pause();
        Thread.Sleep(300);
        int mark;
        lock (gate) mark = events.Count;

        engine.Resume();
        Assert.True(engine.IsRunning);

        // Resume raises the emptied history synchronously, then the worker samples at once.
        Assert.True(WaitUntil(() => Count() >= mark + 2, 6000), "expected cleared + fresh snapshot");
        MetricsSample[] cleared, fresh;
        lock (gate)
        {
            cleared = events[mark];
            fresh = events[mark + 1];
        }
        Assert.Empty(cleared);
        Assert.Single(fresh);
    }

    private sealed class FlakyTemperatureSampler : CpuTemperatureSampler
    {
        private int _initializeCalls;
        private volatile bool _ready;

        public override bool IsInitialized => _ready;

        public override void Initialize()
        {
            // First attempt fails (for example PawnIO was not installed yet); the next one succeeds.
            if (Interlocked.Increment(ref _initializeCalls) >= 2)
                _ready = true;
        }

        public override double? ReadTemperatureC() => _ready ? 50.0 : null;
    }

    [Fact]
    public void TemperatureInit_IsRetried_UntilItSucceeds()
    {
        var temperature = new FlakyTemperatureSampler();
        var gate = new object();
        double? latest = null;

        using var engine = new MetricsEngine(temperature);
        engine.Updated += snapshot =>
        {
            if (snapshot.Length > 0)
            {
                lock (gate)
                    latest = snapshot[^1].TemperatureC;
            }
        };
        engine.Start();

        Assert.True(
            WaitUntil(() =>
            {
                lock (gate)
                    return latest is 50.0;
            }, 10000),
            "expected the temperature to appear after Initialize() was retried");
    }
}
