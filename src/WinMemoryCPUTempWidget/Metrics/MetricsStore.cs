namespace WinMemoryCPUTempWidget.Metrics;

/// <summary>
/// Thread-safe bounded FIFO history of samples (60 entries by default, matching the reference
/// widget's sparkline capacity). Once full, <see cref="Append"/> overwrites the oldest sample.
/// </summary>
public sealed class MetricsStore
{
    public const int DefaultCapacity = 60;

    private readonly object _gate = new();
    private readonly MetricsSample[] _buffer;
    private int _head;  // index of the oldest sample
    private int _count;

    public int Capacity { get; }

    public int Count
    {
        get
        {
            lock (_gate)
                return _count;
        }
    }

    public MetricsStore(int capacity = DefaultCapacity)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be greater than zero.");

        Capacity = capacity;
        _buffer = new MetricsSample[capacity];
    }

    public void Append(MetricsSample sample)
    {
        lock (_gate)
        {
            if (_count < Capacity)
            {
                _buffer[(_head + _count) % Capacity] = sample;
                _count++;
            }
            else
            {
                // Full: overwrite the oldest slot and advance the head.
                _buffer[_head] = sample;
                _head = (_head + 1) % Capacity;
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _head = 0;
            _count = 0;
        }
    }

    /// <summary>Returns a NEW array of the stored samples ordered oldest to newest (length == Count).</summary>
    public MetricsSample[] Snapshot()
    {
        lock (_gate)
        {
            var result = new MetricsSample[_count];
            if (_count == 0)
                return result;

            int firstRun = Math.Min(_count, Capacity - _head);
            Array.Copy(_buffer, _head, result, 0, firstRun);
            if (firstRun < _count)
                Array.Copy(_buffer, 0, result, firstRun, _count - firstRun);
            return result;
        }
    }
}
