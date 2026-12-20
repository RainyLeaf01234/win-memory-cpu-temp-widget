using System.Collections.Concurrent;
using WinMemoryCPUTempWidget.Metrics;
using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class MetricsStoreTests
{
    private static MetricsSample Sample(ulong id) =>
        new(MemoryUsedBytes: id, MemoryTotalBytes: 100, VramUsedBytes: id * 2, VramTotalBytes: 200, TemperatureC: id);

    [Fact]
    public void DefaultCapacity_Is60_AndStartsEmpty()
    {
        var store = new MetricsStore();
        Assert.Equal(60, MetricsStore.DefaultCapacity);
        Assert.Equal(60, store.Capacity);
        Assert.Equal(0, store.Count);
        Assert.Empty(store.Snapshot());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-60)]
    [InlineData(int.MinValue)]
    public void Constructor_NonPositiveCapacity_Throws(int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MetricsStore(capacity));
    }

    [Fact]
    public void Constructor_ExplicitCapacity_IsHonoured()
    {
        var store = new MetricsStore(1);
        Assert.Equal(1, store.Capacity);
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void Append_BeforeFull_KeepsInsertionOrder()
    {
        var store = new MetricsStore(5);
        store.Append(Sample(10));
        store.Append(Sample(11));
        store.Append(Sample(12));

        Assert.Equal(3, store.Count);
        Assert.Equal(new[] { 10UL, 11UL, 12UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public void Append_BeyondCapacity_KeepsNewestInOldestToNewestOrder()
    {
        // Reference test: capacity 3, append 0..4 → [2, 3, 4].
        var store = new MetricsStore(3);
        for (ulong i = 0; i < 5; i++)
            store.Append(Sample(i));

        Assert.Equal(3, store.Count);
        Assert.Equal(new[] { 2UL, 3UL, 4UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public void Count_GrowsUpToCapacity_ThenStays()
    {
        var store = new MetricsStore(4);
        int[] expectedCounts = { 1, 2, 3, 4, 4, 4, 4 };
        for (int i = 0; i < expectedCounts.Length; i++)
        {
            store.Append(Sample((ulong)i));
            Assert.Equal(expectedCounts[i], store.Count);
            Assert.Equal(expectedCounts[i], store.Snapshot().Length);
            Assert.Equal(Math.Min(i + 1, 4), store.Count);
        }
    }

    [Fact]
    public void RingBuffer_WrapsRepeatedly_WithoutReordering()
    {
        var store = new MetricsStore(5);
        for (ulong i = 0; i < 13; i++)
            store.Append(Sample(i));

        Assert.Equal(5, store.Count);
        Assert.Equal(new[] { 8UL, 9UL, 10UL, 11UL, 12UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public void RingBuffer_ExactFillAfterOneWrap_IsOrdered()
    {
        var store = new MetricsStore(3);
        for (ulong i = 0; i < 6; i++) // 0..2 fill, 3..5 wrap and fill again exactly
            store.Append(Sample(i));

        Assert.Equal(3, store.Count);
        Assert.Equal(new[] { 3UL, 4UL, 5UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public void CapacityOne_AlwaysHoldsLatestSample()
    {
        var store = new MetricsStore(1);
        store.Append(Sample(1));
        store.Append(Sample(2));
        store.Append(Sample(3));

        Assert.Equal(1, store.Count);
        Assert.Equal(3UL, Assert.Single(store.Snapshot()).MemoryUsedBytes);
    }

    [Fact]
    public void Snapshot_ReturnsNewArrayCopy_EachCall()
    {
        var store = new MetricsStore(4);
        store.Append(Sample(1));
        store.Append(Sample(2));

        var first = store.Snapshot();
        var second = store.Snapshot();

        Assert.NotSame(first, second);
        Assert.Equal(first, second);

        // Mutating a snapshot must not affect the store or later snapshots.
        first[0] = Sample(999);
        first[1] = Sample(999);
        Assert.Equal(new[] { 1UL, 2UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
        Assert.Equal(new[] { 1UL, 2UL }, second.Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public void Snapshot_EmptyStore_ReturnsFreshEmptyArray()
    {
        var store = new MetricsStore();
        var first = store.Snapshot();
        var second = store.Snapshot();

        Assert.Empty(first);
        Assert.Empty(second);
        Assert.NotSame(first, second);
    }

    [Fact]
    public void Snapshot_PreservesAllSampleFields()
    {
        var store = new MetricsStore(3);
        var a = new MetricsSample(1, 2, 3, 4, 55.5);
        var b = new MetricsSample(5, 6, 7, 8, null);
        var c = MetricsSample.Empty;
        store.Append(a);
        store.Append(b);
        store.Append(c);

        Assert.Equal(new[] { a, b, c }, store.Snapshot());
    }

    [Fact]
    public void Clear_ResetsCountAndSnapshot_AndStoreRemainsUsable()
    {
        var store = new MetricsStore(3);
        for (ulong i = 0; i < 5; i++)
            store.Append(Sample(i));

        store.Clear();

        Assert.Equal(0, store.Count);
        Assert.Empty(store.Snapshot());
        Assert.Equal(3, store.Capacity);

        store.Append(Sample(42));
        Assert.Equal(1, store.Count);
        Assert.Equal(new[] { 42UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public void Clear_OnEmptyStore_IsNoOp()
    {
        var store = new MetricsStore(3);
        store.Clear();
        Assert.Equal(0, store.Count);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public void AfterClear_RingWrapsFromScratchInOrder()
    {
        var store = new MetricsStore(3);
        for (ulong i = 0; i < 3; i++)
            store.Append(Sample(i)); // exactly full, head back at 0
        store.Clear();
        for (ulong i = 10; i < 16; i++)
            store.Append(Sample(i));

        Assert.Equal(3, store.Count);
        Assert.Equal(new[] { 13UL, 14UL, 15UL }, store.Snapshot().Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public async Task SingleProducer_WithConcurrentSnapshots_NeverSeesTornHistory()
    {
        const int capacity = 32;
        const ulong total = 5000;
        var store = new MetricsStore(capacity);
        var failures = new ConcurrentQueue<string>();
        using var cts = new CancellationTokenSource();

        var consumer = Task.Run(() =>
        {
            while (!cts.IsCancellationRequested)
            {
                MetricsSample[] snap = store.Snapshot();
                if (snap.Length > capacity)
                    failures.Enqueue($"snapshot length {snap.Length} exceeds capacity");
                // A single producer appends ids 0,1,2,…; any snapshot must be a contiguous ascending window.
                for (int i = 1; i < snap.Length; i++)
                {
                    if (snap[i].MemoryUsedBytes != snap[i - 1].MemoryUsedBytes + 1)
                    {
                        failures.Enqueue($"non-contiguous snapshot: {snap[i - 1].MemoryUsedBytes} → {snap[i].MemoryUsedBytes}");
                        break;
                    }
                }
            }
        });

        for (ulong i = 0; i < total; i++)
            store.Append(Sample(i));

        cts.Cancel();
        await consumer;

        Assert.True(failures.IsEmpty, string.Join("; ", failures.Take(5)));
        Assert.Equal(capacity, store.Count);
        MetricsSample[] final = store.Snapshot();
        Assert.Equal(capacity, final.Length);
        Assert.Equal(Enumerable.Range(0, capacity).Select(k => total - capacity + (ulong)k), final.Select(s => s.MemoryUsedBytes));
    }

    [Fact]
    public async Task ConcurrentProducersAndReader_NeverCorruptState()
    {
        const int capacity = 16;
        const int producersCount = 4;
        const int perProducer = 500;
        var store = new MetricsStore(capacity);
        int violations = 0;
        using var cts = new CancellationTokenSource();

        var reader = Task.Run(() =>
        {
            while (!cts.IsCancellationRequested)
            {
                MetricsSample[] snap = store.Snapshot();
                if (snap.Length > capacity)
                    Interlocked.Increment(ref violations);
                int count = store.Count;
                if (count < 0 || count > capacity)
                    Interlocked.Increment(ref violations);
                // Each producer writes ids in [p*1000, p*1000+perProducer); every stored id must be valid.
                foreach (var s in snap)
                {
                    ulong p = s.MemoryUsedBytes / 1000;
                    ulong k = s.MemoryUsedBytes % 1000;
                    if (p >= producersCount || k >= perProducer)
                        Interlocked.Increment(ref violations);
                }
            }
        });

        var producers = Enumerable.Range(0, producersCount).Select(p => Task.Run(() =>
        {
            for (ulong k = 0; k < perProducer; k++)
                store.Append(Sample((ulong)p * 1000 + k));
        })).ToArray();

        await Task.WhenAll(producers);
        cts.Cancel();
        await reader;

        Assert.Equal(0, violations);
        Assert.Equal(capacity, store.Count);
        Assert.Equal(capacity, store.Snapshot().Length);
    }
}
