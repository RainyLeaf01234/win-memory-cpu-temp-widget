using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Vortice.DXGI;

namespace WinMemoryCPUTempWidget.Sampling;

public readonly record struct VramReading(ulong UsedBytes, ulong TotalBytes, bool IsValid);

/// <summary>
/// System-wide dedicated VRAM: DXGI gives the adapter total and LUID; PDH's
/// "\GPU Adapter Memory(*)\Dedicated Usage" (English counter path) gives system-wide usage.
/// </summary>
public sealed class VramSampler : IDisposable
{
    private const string CounterPath = @"\GPU Adapter Memory(*)\Dedicated Usage";

    private readonly object _gate = new();

    // DXGI objects (kept alive for the sampler's lifetime).
    private IDXGIFactory1? _factory;
    private IDXGIAdapter1? _adapter;

    // PDH state.
    private IntPtr _query;
    private IntPtr _counter;
    private bool _pdhReady;
    private IntPtr _buffer;
    private uint _bufferSize;

    // Selected adapter facts.
    private string _adapterName = string.Empty;
    private uint _vendorId;
    private uint _deviceId;
    private string _instanceName = string.Empty;
    private ulong _totalBytes;

    // Last observed state (diagnostics only).
    private uint _lastStatus;
    private uint _lastItemStatus;
    private long _lastRawValue;
    private bool _lastInstanceMatched;
    private string? _lastError;

    private bool _disposed;

    public VramSampler()
    {
    }

    /// <summary>Reads system-wide dedicated VRAM usage. Lazily initializes; never throws.</summary>
    public bool TryRead(out VramReading reading)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                reading = default;
                return false;
            }

            try
            {
                if (_adapter is null && !TrySelectAdapter())
                {
                    reading = new VramReading(0, _totalBytes, false);
                    return false;
                }

                if (!_pdhReady && !TryOpenPdh())
                {
                    reading = new VramReading(0, _totalBytes, false);
                    return false;
                }

                uint status = PdhNative.PdhCollectQueryData(_query);
                if (status != 0)
                {
                    FailQuery(status, "PdhCollectQueryData");
                    reading = new VramReading(0, _totalBytes, false);
                    return false;
                }

                if (!TryFindInstance(out long raw))
                {
                    reading = new VramReading(0, _totalBytes, false);
                    return false;
                }

                _lastRawValue = raw;
                ulong used = raw > 0 ? (ulong)raw : 0UL;
                if (used > _totalBytes)
                {
                    used = _totalBytes;
                }

                reading = new VramReading(used, _totalBytes, true);
                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.GetType().Name + ": " + ex.Message;
                reading = new VramReading(0, _totalBytes, false);
                return false;
            }
        }
    }

    /// <summary>Multi-line human-readable state of the adapter selection and PDH query. Never throws.</summary>
    public string GetDiagnostics()
    {
        lock (_gate)
        {
            var sb = new StringBuilder();
            try
            {
                sb.AppendLine("VramSampler");
                sb.Append("  state: ").AppendLine(_disposed ? "disposed" : "active");

                if (!_disposed && _adapter is null && _adapterName.Length == 0)
                {
                    TrySelectAdapter();
                }

                if (_adapterName.Length == 0)
                {
                    sb.AppendLine("  adapter: <not selected>");
                }
                else
                {
                    sb.Append("  adapter: ").AppendLine(_adapterName);
                    sb.Append("  vendor/device: 0x").Append(_vendorId.ToString("X4", CultureInfo.InvariantCulture))
                        .Append(" / 0x").Append(_deviceId.ToString("X4", CultureInfo.InvariantCulture)).AppendLine();
                    sb.Append("  dedicated total: ").Append(_totalBytes.ToString(CultureInfo.InvariantCulture))
                        .Append(" bytes (").Append((_totalBytes / (1024.0 * 1024.0 * 1024.0)).ToString("F2", CultureInfo.InvariantCulture))
                        .AppendLine(" GiB)");
                    sb.Append("  luid: ").AppendLine(_instanceName);
                }

                string queryText = _query != IntPtr.Zero ? "0x" + _query.ToString("X", CultureInfo.InvariantCulture) : "<none>";
                string counterText = _counter != IntPtr.Zero ? "0x" + _counter.ToString("X", CultureInfo.InvariantCulture) : "<none>";
                sb.Append("  pdh path: ").AppendLine(CounterPath);
                sb.Append("  pdh ready: ").Append(_pdhReady ? "true" : "false")
                    .Append(", query: ").Append(queryText).Append(", counter: ").AppendLine(counterText);
                sb.Append("  last status: 0x").Append(_lastStatus.ToString("X8", CultureInfo.InvariantCulture))
                    .Append(" (").Append(PdhNative.DescribeStatus(_lastStatus)).AppendLine(")");
                sb.Append("  instance matched: ").Append(_lastInstanceMatched ? "true" : "false")
                    .Append(", item status: 0x").Append(_lastItemStatus.ToString("X8", CultureInfo.InvariantCulture))
                    .Append(" (").Append(PdhNative.DescribeStatus(_lastItemStatus)).AppendLine(")");
                sb.Append("  last raw value: ").Append(_lastRawValue.ToString(CultureInfo.InvariantCulture)).AppendLine(" bytes");
                sb.Append("  last error: ").AppendLine(_lastError ?? "<none>");

                if (!_disposed && _adapter is not null && _pdhReady)
                {
                    uint collect = PdhNative.PdhCollectQueryData(_query);
                    if (collect == 0)
                    {
                        sb.Append("  pdh instances: ");
                        AppendInstances(sb);
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.Append("  pdh instances: <collect failed, status 0x")
                            .Append(collect.ToString("X8", CultureInfo.InvariantCulture)).AppendLine(">");
                    }
                }
            }
            catch (Exception ex)
            {
                sb.Append("  diagnostics error: ").AppendLine(ex.Message);
            }

            return sb.ToString();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ClosePdh();

            if (_buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_buffer);
                _buffer = IntPtr.Zero;
                _bufferSize = 0;
            }

            _adapter?.Dispose();
            _adapter = null;
            _factory?.Dispose();
            _factory = null;
        }
    }

    internal static string FormatLuid(uint highPart, uint lowPart, uint partition = 0)
        => string.Create(CultureInfo.InvariantCulture, $"luid_0x{highPart:X8}_0x{lowPart:X8}_phys_{partition}");

    /// <summary>Enumerates DXGI adapters (1.1+) and keeps the non-software adapter with the largest dedicated video memory.</summary>
    private bool TrySelectAdapter()
    {
        IDXGIFactory1? factory = null;
        IDXGIAdapter1? best = null;
        try
        {
            factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            if (factory is null)
            {
                _lastError = "DXGI.CreateDXGIFactory1 failed";
                return false;
            }

            ulong bestDedicated = 0;
            string bestName = string.Empty;
            uint bestVendor = 0;
            uint bestDevice = 0;
            uint bestHigh = 0;
            uint bestLow = 0;

            for (uint index = 0; ; index++)
            {
                var hr = factory.EnumAdapters1(index, out IDXGIAdapter1? adapter);
                if (hr.Failure || adapter is null)
                {
                    break;
                }

                AdapterDescription1 desc;
                try
                {
                    desc = adapter.Description1;
                }
                catch
                {
                    adapter.Dispose();
                    continue;
                }

                ulong dedicated = desc.DedicatedVideoMemory;
                if ((desc.Flags & AdapterFlags.Software) != 0 || dedicated == 0 || dedicated <= bestDedicated)
                {
                    adapter.Dispose();
                    continue;
                }

                best?.Dispose();
                best = adapter;
                bestDedicated = dedicated;
                bestName = desc.Description ?? string.Empty;
                bestVendor = desc.VendorId;
                bestDevice = desc.DeviceId;
                bestHigh = unchecked((uint)desc.Luid.HighPart);
                bestLow = desc.Luid.LowPart;
            }

            if (best is null)
            {
                _lastError = "No hardware DXGI adapter with dedicated video memory found";
                return false;
            }

            _factory = factory;
            _adapter = best;
            factory = null;
            best = null;
            _adapterName = bestName;
            _vendorId = bestVendor;
            _deviceId = bestDevice;
            _totalBytes = bestDedicated;
            _instanceName = FormatLuid(bestHigh, bestLow);
            return true;
        }
        catch (Exception ex)
        {
            _lastError = "DXGI adapter selection failed: " + ex.Message;
            return false;
        }
        finally
        {
            best?.Dispose();
            factory?.Dispose();
        }
    }

    /// <summary>Opens a PDH query and adds the English wildcard counter. On failure nothing stays open so a later call retries.</summary>
    private bool TryOpenPdh()
    {
        ClosePdh();

        uint status = PdhNative.PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out IntPtr query);
        if (status != 0)
        {
            _lastStatus = status;
            _lastError = "PdhOpenQuery failed (0x" + status.ToString("X8", CultureInfo.InvariantCulture) + ")";
            return false;
        }

        status = PdhNative.PdhAddEnglishCounterW(query, CounterPath, IntPtr.Zero, out IntPtr counter);
        if (status != 0)
        {
            PdhNative.PdhCloseQuery(query);
            _lastStatus = status;
            _lastError = "PdhAddEnglishCounter failed (0x" + status.ToString("X8", CultureInfo.InvariantCulture)
                + " " + PdhNative.DescribeStatus(status) + ")";
            return false;
        }

        _query = query;
        _counter = counter;
        _pdhReady = true;
        return true;
    }

    private void ClosePdh()
    {
        _pdhReady = false;
        _counter = IntPtr.Zero;
        if (_query != IntPtr.Zero)
        {
            PdhNative.PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }

    private void FailQuery(uint status, string what)
    {
        _lastStatus = status;
        _lastError = what + " failed (0x" + status.ToString("X8", CultureInfo.InvariantCulture)
            + " " + PdhNative.DescribeStatus(status) + ")";
        // Drop the query so a later call opens a fresh one.
        ClosePdh();
    }

    /// <summary>Reads the formatted counter array from the last collected sample and extracts this adapter's raw value.</summary>
    private bool TryFindInstance(out long rawValue)
    {
        rawValue = 0;
        _lastInstanceMatched = false;
        _lastItemStatus = 0;

        uint size = 0;
        uint count = 0;
        uint status = PdhNative.PdhGetFormattedCounterArrayW(
            _counter, PdhNative.PDH_FMT_LARGE, ref size, ref count, IntPtr.Zero);
        if (status != 0 && status != PdhNative.PDH_MORE_DATA)
        {
            _lastStatus = status;
            _lastError = "PdhGetFormattedCounterArray failed (0x" + status.ToString("X8", CultureInfo.InvariantCulture)
                + " " + PdhNative.DescribeStatus(status) + ")";
            return false;
        }

        if (count == 0 || size == 0)
        {
            _lastStatus = status;
            _lastError = "PDH returned no GPU adapter memory instances";
            return false;
        }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!EnsureBuffer(size))
            {
                _lastStatus = status;
                _lastError = "PDH result buffer allocation failed";
                return false;
            }

            uint capacity = _bufferSize;
            uint itemCount = 0;
            status = PdhNative.PdhGetFormattedCounterArrayW(
                _counter, PdhNative.PDH_FMT_LARGE, ref capacity, ref itemCount, _buffer);
            if (status == PdhNative.PDH_MORE_DATA)
            {
                // The instance set grew between the two calls; grow the buffer and retry once.
                size = capacity;
                continue;
            }

            if (status != 0)
            {
                _lastStatus = status;
                _lastError = "PdhGetFormattedCounterArray failed (0x" + status.ToString("X8", CultureInfo.InvariantCulture)
                    + " " + PdhNative.DescribeStatus(status) + ")";
                return false;
            }

            for (uint i = 0; i < itemCount; i++)
            {
                PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W item = ReadItem(_buffer, (int)i);
                if (item.szName == IntPtr.Zero || !NameMatches(item.szName))
                {
                    continue;
                }

                _lastInstanceMatched = true;
                _lastItemStatus = item.CStatus;
                if (item.CStatus == PdhNative.PDH_CSTATUS_VALID_DATA || item.CStatus == PdhNative.PDH_CSTATUS_NEW_DATA)
                {
                    _lastStatus = 0;
                    _lastError = null;
                    rawValue = item.largeValue;
                    return true;
                }

                _lastStatus = item.CStatus;
                _lastError = "PDH item status 0x" + item.CStatus.ToString("X8", CultureInfo.InvariantCulture)
                    + " (" + PdhNative.DescribeStatus(item.CStatus) + ")";
                return false;
            }

            _lastStatus = 0;
            _lastError = "PDH instance '" + _instanceName + "' not found";
            return false;
        }

        _lastStatus = status;
        _lastError = "PdhGetFormattedCounterArray kept returning PDH_MORE_DATA";
        return false;
    }

    /// <summary>Reads one PDH_FMT_COUNTERVALUE_ITEM_W from the unmanaged array without marshaling (allocation-free).</summary>
    private static unsafe PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W ReadItem(IntPtr buffer, int index)
        => ((PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W*)buffer)[index];

    /// <summary>Case-insensitive comparison of a native UTF-16 instance name against the adapter LUID instance name.</summary>
    private bool NameMatches(IntPtr szName)
    {
        unsafe
        {
            char* name = (char*)szName;
            if (name is null)
            {
                return false;
            }

            var span = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name);
            return span.Equals(_instanceName, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Ensures the unmanaged PDH buffer holds at least <paramref name="requiredBytes"/>; only ever grows.</summary>
    private bool EnsureBuffer(uint requiredBytes)
    {
        if (requiredBytes == 0)
        {
            return false;
        }

        if (_buffer != IntPtr.Zero && _bufferSize >= requiredBytes)
        {
            return true;
        }

        try
        {
            IntPtr newBuffer = Marshal.AllocHGlobal((nint)requiredBytes);
            if (_buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_buffer);
            }

            _buffer = newBuffer;
            _bufferSize = requiredBytes;
            return true;
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
    }

    private void AppendInstances(StringBuilder sb)
    {
        uint size = 0;
        uint count = 0;
        uint status = PdhNative.PdhGetFormattedCounterArrayW(
            _counter, PdhNative.PDH_FMT_LARGE, ref size, ref count, IntPtr.Zero);
        if (status != 0 && status != PdhNative.PDH_MORE_DATA)
        {
            sb.Append('<').Append(PdhNative.DescribeStatus(status)).Append('>');
            return;
        }

        if (count == 0 || size == 0 || !EnsureBuffer(size))
        {
            sb.Append("<none>");
            return;
        }

        uint capacity = _bufferSize;
        uint itemCount = 0;
        status = PdhNative.PdhGetFormattedCounterArrayW(
            _counter, PdhNative.PDH_FMT_LARGE, ref capacity, ref itemCount, _buffer);
        if (status != 0)
        {
            sb.Append('<').Append(PdhNative.DescribeStatus(status)).Append('>');
            return;
        }

        if (itemCount == 0)
        {
            sb.Append("<none>");
            return;
        }

        for (uint i = 0; i < itemCount; i++)
        {
            PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W item = ReadItem(_buffer, (int)i);
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(item.szName != IntPtr.Zero ? Marshal.PtrToStringUni(item.szName) : "<null>");
            sb.Append('=').Append(item.largeValue.ToString(CultureInfo.InvariantCulture));
            if (item.CStatus != PdhNative.PDH_CSTATUS_VALID_DATA && item.CStatus != PdhNative.PDH_CSTATUS_NEW_DATA)
            {
                sb.Append(" [status 0x").Append(item.CStatus.ToString("X8", CultureInfo.InvariantCulture)).Append(']');
            }
        }
    }
}
