using System.Diagnostics;
using WinMemoryCPUTempWidget.Metrics;
using WinMemoryCPUTempWidget.Sampling;

namespace WinMemoryCPUTempWidget;

/// <summary>
/// Single background sampling thread: 1 Hz RAM + VRAM + CPU temperature, kept in a 60-sample
/// <see cref="MetricsStore"/>, pushing immutable snapshots to listeners. Pauses with no wakeups
/// while the session is locked or the system sleeps.
/// </summary>
public sealed class MetricsEngine : IDisposable
{
    private static readonly long IntervalTicks = Stopwatch.Frequency;
    private static readonly long TemperatureRetryInitialTicks = Stopwatch.Frequency * 2;
    private static readonly long TemperatureRetryMaxTicks = Stopwatch.Frequency * 30;

    private readonly MetricsStore _store = new();
    private readonly VramSampler _vram = new();
    private readonly CpuTemperatureSampler _temperature;
    private readonly AutoResetEvent _wake = new(false);
    private readonly object _gate = new();

    private Thread? _thread;
    private volatile bool _running;
    private volatile bool _stop;
    private long _generation;
    private bool _disposed;

    public MetricsEngine() : this(new CpuTemperatureSampler())
    {
    }

    internal MetricsEngine(CpuTemperatureSampler temperature)
    {
        _temperature = temperature;
    }

    /// <summary>Raised from the sampling thread with the full history, oldest to newest.</summary>
    public event Action<MetricsSample[]>? Updated;

    /// <summary>True while the 1 Hz loop is active (false when paused for lock/sleep).</summary>
    public bool IsRunning => _running;

    /// <summary>Starts sampling. Non-blocking; the temperature sampler initializes on the worker thread.</summary>
    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread is not null)
                return;

            _stop = false;
            _running = true;
            _thread = new Thread(Worker)
            {
                IsBackground = true,
                Name = "WinMemoryCPUTempWidget.Sampling",
                Priority = ThreadPriority.BelowNormal,
            };
            _thread.Start();
        }
    }

    /// <summary>Stops sampling until <see cref="Resume"/>; keeps the last values on screen.</summary>
    public void Pause()
    {
        lock (_gate)
        {
            if (!_running)
                return;
            _running = false;
            // Invalidate any sample already in flight so it cannot be appended while paused.
            _generation++;
        }
        _wake.Set();
    }

    /// <summary>Clears history, notifies listeners of the empty history and samples immediately.</summary>
    public void Resume()
    {
        lock (_gate)
        {
            if (_disposed || _thread is null || _running)
                return;

            _generation++;
            _store.Clear();
            _running = true;
            RaiseUpdated(Array.Empty<MetricsSample>());
        }

        _wake.Set();
    }

    private void Worker()
    {
        // First sample is fast (RAM/VRAM only) so the card appears populated without waiting for
        // the temperature backend; then initialize temperature and sample again.
        TrySample();
        TryInitializeTemperature();

        long nextTick = Stopwatch.GetTimestamp();
        long temperatureRetryDelay = TemperatureRetryInitialTicks;
        long nextTemperatureInit = nextTick + temperatureRetryDelay;
        while (!_stop)
        {
            if (!_running)
            {
                _wake.WaitOne();
                nextTick = Stopwatch.GetTimestamp();
                continue;
            }

            long now = Stopwatch.GetTimestamp();
            long remaining = nextTick - now;
            if (remaining > 0)
            {
                int waitMs = (int)Math.Min(int.MaxValue, Math.Ceiling(remaining * 1000.0 / Stopwatch.Frequency));
                _wake.WaitOne(Math.Max(1, waitMs));
                continue;
            }

            // Temperature is optional and may become available later (PawnIO installed while the
            // widget is already running, or the first open failed at a busy logon), so keep
            // retrying initialization with a capped back-off until it succeeds.
            if (!_temperature.IsInitialized && now >= nextTemperatureInit)
            {
                TryInitializeTemperature();
                temperatureRetryDelay = Math.Min(temperatureRetryDelay * 2, TemperatureRetryMaxTicks);
                nextTemperatureInit = Stopwatch.GetTimestamp() + temperatureRetryDelay;
            }

            TrySample();
            nextTick += IntervalTicks;
            now = Stopwatch.GetTimestamp();
            if (nextTick <= now)
                nextTick = now + IntervalTicks;
        }
    }

    private void TryInitializeTemperature()
    {
        try
        {
            _temperature.Initialize();
        }
        catch
        {
            // CpuTemperatureSampler never throws, but keep the worker alive regardless.
        }
    }

    private void TrySample()
    {
        long generation = Volatile.Read(ref _generation);
        if (!MemorySampler.TryRead(out MemoryReading memory) || memory.TotalBytes == 0)
            return;

        VramReading vram = default;
        try
        {
            if (!_vram.TryRead(out vram) || !vram.IsValid)
                vram = default;
        }
        catch
        {
            vram = default;
        }

        double? temperature = null;
        try
        {
            temperature = _temperature.ReadTemperatureC();
        }
        catch
        {
            temperature = null;
        }

        ulong vramUsed = vram.IsValid ? Math.Min(vram.UsedBytes, vram.TotalBytes) : 0;
        ulong vramTotal = vram.IsValid ? vram.TotalBytes : 0;

        var sample = new MetricsSample(memory.UsedBytes, memory.TotalBytes, vramUsed, vramTotal, temperature);
        lock (_gate)
        {
            // A sample that was in flight across Pause/Resume belongs to the old history; drop it.
            if (_stop || !_running || generation != _generation)
                return;
            _store.Append(sample);
            RaiseUpdated(_store.Snapshot());
        }
    }

    private void RaiseUpdated(MetricsSample[] snapshot)
    {
        try
        {
            Updated?.Invoke(snapshot);
        }
        catch
        {
            // Listener exceptions must never kill the sampling thread.
        }
    }

    public void Dispose()
    {
        Thread? thread;
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            _stop = true;
            _running = false;
            thread = _thread;
            _thread = null;
        }

        _wake.Set();
        // If the worker is stuck in a driver call, disposing the samplers would block on the same
        // lock it holds; leave them (and the wake event) for process teardown instead.
        bool workerExited = thread is null || (thread != Thread.CurrentThread && thread.Join(3000));
        if (workerExited)
        {
            _temperature.Dispose();
            _vram.Dispose();
            _wake.Dispose();
        }
    }
}
