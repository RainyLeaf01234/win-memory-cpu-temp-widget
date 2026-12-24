using System.Globalization;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using LibreHardwareMonitor.Hardware;
using PawnIoDriver = LibreHardwareMonitor.PawnIo.PawnIo;

namespace WinMemoryCPUTempWidget.Sampling;

/// <summary>
/// CPU temperature via LibreHardwareMonitorLib 0.9.6 (CPU-only, PawnIO driver).
/// All methods are safe to call from one background sampling thread and never throw.
/// </summary>
/// <remarks>
/// In LHM 0.9.6 the only kernel driver is PawnIO. <c>Computer.Open()</c> never installs or registers a
/// driver: creating the Intel CPU hardware only tries to open the already-installed PawnIO device
/// (<c>\Device\PawnIO</c>) and loads its MSR module. Without PawnIO - or without the elevation the device
/// requires - <c>Open()</c> still succeeds but every temperature sensor stays null. That is why
/// <see cref="Initialize"/> checks <c>PawnIo.IsInstalled</c> first, refuses to open the Computer when PawnIO
/// is missing, and keeps the real failure mode in <see cref="LastError"/> and <see cref="GetDiagnostics"/>.
/// </remarks>
public class CpuTemperatureSampler : IDisposable
{
    public const double MinValidCelsius = 10.0;
    public const double MaxValidCelsius = 120.0;

    private const string PawnIoMissingMessage =
        "PawnIO is not installed. Install PawnIO and run as administrator for CPU temperature.";

    private const string PackageSensorName = "CPU Package";

    private readonly object _gate = new();
    private readonly List<(string Name, float? Value)> _sensorBuffer = new();

    private Computer? _computer;
    private bool _disposed;
    private bool _initialized;
    private string? _lastError;

    // Diagnostics snapshot, refreshed by Initialize().
    private bool? _isElevated;
    private bool? _pawnIoInstalled;
    private string? _pawnIoVersion;
    private string? _pawnIoProbeError;
    private string _driverState = "unknown (not checked)";
    private string? _openErrorDetail;
    private string? _lastReadError;
    private bool _openAttempted;

    public CpuTemperatureSampler()
    {
    }

    /// <summary>True once the CPU-only Computer is open and at least one CPU hardware was found.</summary>
    public virtual bool IsInitialized
    {
        get
        {
            lock (_gate)
                return _initialized;
        }
    }

    /// <summary>
    /// Reason CPU temperature is unavailable, or a warning when the Computer is open but no temperature can be
    /// read (for example PawnIO is installed but the process is not elevated). Null after full success.
    /// </summary>
    public string? LastError
    {
        get
        {
            lock (_gate)
                return _lastError;
        }
    }

    /// <summary>
    /// Detects elevation and PawnIO availability, then opens a CPU-only Computer. Never throws; failures are
    /// kept in <see cref="LastError"/>. When PawnIO is not installed the Computer is not opened at all.
    /// Safe to call again after a failed attempt (retries); a no-op once initialized or disposed.
    /// </summary>
    public virtual void Initialize()
    {
        lock (_gate)
        {
            if (_disposed || _computer is not null)
                return;

            _isElevated = TryIsAdministrator();
            _pawnIoProbeError = null;
            _openErrorDetail = null;
            _lastReadError = null;
            _openAttempted = false;
            _driverState = "unknown (not checked)";

            (bool? installed, string? version, string? probeError) = ProbePawnIo();
            _pawnIoInstalled = installed;
            _pawnIoVersion = version;
            _pawnIoProbeError = probeError;

            if (installed == false)
            {
                // No driver: Computer.Open() cannot produce a reading, so do not touch any driver path.
                _driverState = "no (PawnIO is not installed)";
                _initialized = false;
                _lastError = PawnIoMissingMessage;
                return;
            }

            Computer? computer = null;
            try
            {
                // Only IsCpuEnabled: Computer.AddGroups() then adds only the CPU group and never touches
                // motherboard/SuperIO/EC/GPU/storage paths.
                computer = new Computer
                {
                    IsCpuEnabled = true,
                    IsMotherboardEnabled = false,
                    IsControllerEnabled = false,
                    IsGpuEnabled = false,
                    IsMemoryEnabled = false,
                    IsNetworkEnabled = false,
                    IsStorageEnabled = false,
                    IsBatteryEnabled = false,
                    IsPsuEnabled = false,
                    IsPowerMonitorEnabled = false,
                };

                _openAttempted = true;
                computer.Open();

                bool hasCpu = false;
                foreach (IHardware hardware in computer.Hardware)
                {
                    if (hardware.HardwareType == HardwareType.Cpu)
                    {
                        hasCpu = true;
                        break;
                    }
                }

                if (!hasCpu)
                {
                    SafeClose(computer);
                    _driverState = "unknown (no CPU hardware)";
                    _initialized = false;
                    _lastError = "LibreHardwareMonitor opened but exposed no CPU hardware (HardwareType.Cpu).";
                    return;
                }

                _computer = computer;
                _initialized = true;

                // First sample: tells whether the PawnIO device was actually opened and temperatures are readable.
                double? first = ReadTemperatureLocked(computer);
                if (first.HasValue)
                {
                    _driverState = "yes (CPU temperature sensors return values)";
                    _lastError = null;
                }
                else
                {
                    _driverState = _isElevated == false
                        ? "no (driver not accessible from a non-elevated process)"
                        : "no (no CPU temperature sensor returned a valid value)";
                    _lastError = DescribeNoTemperatureWarning();
                }
            }
            catch (Exception ex)
            {
                _openErrorDetail = Describe(ex);
                SafeClose(computer);
                _computer = null;
                _initialized = false;
                _driverState = "unknown (Computer.Open failed)";
                _lastError = "LibreHardwareMonitor failed to open CPU sensors: " + _openErrorDetail;
            }
        }
    }

    /// <summary>Returns a valid temperature in [10, 120] °C, or null when unavailable.</summary>
    public virtual double? ReadTemperatureC()
    {
        lock (_gate)
        {
            if (_disposed || !_initialized || _computer is null)
                return null;

            try
            {
                return ReadTemperatureLocked(_computer);
            }
            catch (Exception ex)
            {
                _lastReadError = Describe(ex);
                return null;
            }
        }
    }

    /// <summary>Multi-line diagnostics: elevation, driver state, discovered CPU temperature sensors.</summary>
    public string GetDiagnostics()
    {
        lock (_gate)
        {
            StringBuilder sb = new();
            try
            {
                sb.AppendLine("CPU temperature sampler (LibreHardwareMonitorLib 0.9.6, CPU-only, PawnIO)");
                sb.Append("  Elevated (administrator): ").AppendLine(FormatTriState(_isElevated));
                sb.Append("  PawnIO installed: ").AppendLine(_pawnIoInstalled switch
                {
                    true => "yes",
                    false => "no",
                    null => _pawnIoProbeError is null ? "unknown" : "unknown (probe failed: " + _pawnIoProbeError + ")",
                });
                sb.Append("  PawnIO version: ").AppendLine(_pawnIoVersion ?? "(none)");
                sb.Append("  PawnIO driver loaded: ").AppendLine(_driverState);
                sb.Append("  IsInitialized: ").AppendLine(_initialized ? "true" : "false");
                sb.Append("  LastError: ").AppendLine(_lastError ?? "(none)");
                sb.Append("  Open attempted: ").AppendLine(_openAttempted ? "yes" : "no");
                if (_openErrorDetail is not null)
                    sb.Append("  Open error: ").AppendLine(_openErrorDetail);
                if (_disposed)
                    sb.AppendLine("  Disposed: true");

                Computer? computer = _computer;
                if (computer is null)
                {
                    sb.AppendLine("  CPU hardware: (none - Computer is not open)");
                    if (_disposed)
                        sb.AppendLine("  CPU temperature sensors: (none - sampler disposed)");
                    else
                        sb.Append("  CPU temperature sensors: (none - not initialized: ")
                          .Append(_lastError ?? "Initialize() has not run")
                          .AppendLine(")");
                    return sb.ToString();
                }

                List<string> hardwareNames = new();
                List<(string Name, float? Value)> temperatures = new();
                foreach (IHardware hardware in computer.Hardware)
                {
                    if (hardware.HardwareType != HardwareType.Cpu)
                        continue;
                    hardwareNames.Add(hardware.Name ?? "(unnamed)");
                    CollectCpuTemperatures(hardware, temperatures);
                }

                double? selected = SelectTemperature(temperatures);
                int validCount = 0;
                foreach (var (_, value) in temperatures)
                {
                    if (TryGetValidCelsius(value, out _))
                        validCount++;
                }

                sb.Append("  CPU hardware: ").AppendLine(hardwareNames.Count == 0 ? "(none)" : string.Join(", ", hardwareNames));
                sb.Append("  CPU temperature sensors (").Append(temperatures.Count).Append(" total, ")
                  .Append(validCount).AppendLine(" in valid range):");
                foreach (var (name, value) in temperatures)
                {
                    sb.Append("    ").Append(name).Append(" = ")
                      .AppendLine(value is float v ? v.ToString("0.###", CultureInfo.InvariantCulture) : "(null)");
                }

                sb.Append("  Selected temperature: ")
                  .AppendLine(selected is double c ? c.ToString("0.###", CultureInfo.InvariantCulture) + " C" : "(none)");
                if (_lastReadError is not null)
                    sb.Append("  Last read error: ").AppendLine(_lastReadError);
            }
            catch (Exception ex)
            {
                sb.AppendLine("  (diagnostics error: " + Describe(ex) + ")");
            }

            return sb.ToString();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _initialized = false;
            _sensorBuffer.Clear();
            Computer? computer = _computer;
            _computer = null;
            SafeClose(computer);
        }
    }

    /// <summary>
    /// Picks the CPU temperature from (name, value) sensor pairs, or null when none qualifies.
    /// </summary>
    /// <remarks>
    /// Names are matched case-insensitively. Priority:
    /// <list type="number">
    /// <item><description>Core sensors - names containing "Core" (LHM 0.9.6 names Intel hybrid cores
    /// "P-Core #n" / "E-Core #n", older CPUs "CPU Core #n" / "CPU Core", plus the derived "Core Max" and
    /// "Core Average"): maximum valid value. Taking the maximum is consistent for the derived sensors because
    /// LHM computes "Core Max" as the maximum of the core sensors and "Core Average" never exceeds it.</description></item>
    /// <item><description>Package sensors - names containing "Package": an exact "CPU Package" match is
    /// preferred; otherwise the maximum valid package value.</description></item>
    /// <item><description>Any other valid CPU temperature sensor: maximum valid value.</description></item>
    /// </list>
    /// "Distance to TjMax" sensors are deltas to TjMax, not absolute temperatures, and are ignored in every
    /// tier. Values must be finite and within [<see cref="MinValidCelsius"/>, <see cref="MaxValidCelsius"/>]
    /// inclusive.
    /// </remarks>
    internal static double? SelectTemperature(IEnumerable<(string Name, float? Value)> sensors)
    {
        if (sensors is null)
            return null;

        double? bestCore = null;
        double? bestNamedPackage = null;
        double? bestPackage = null;
        double? bestOther = null;

        foreach (var (name, value) in sensors)
        {
            if (!TryGetValidCelsius(value, out double celsius))
                continue;

            string sensorName = name ?? string.Empty;
            if (IsTjMaxDistanceSensor(sensorName))
                continue;

            if (sensorName.Contains("Core", StringComparison.OrdinalIgnoreCase))
            {
                bestCore = Max(bestCore, celsius);
            }
            else if (sensorName.Contains("Package", StringComparison.OrdinalIgnoreCase))
            {
                bestPackage = Max(bestPackage, celsius);
                if (sensorName.Trim().Equals(PackageSensorName, StringComparison.OrdinalIgnoreCase))
                    bestNamedPackage = Max(bestNamedPackage, celsius);
            }
            else
            {
                bestOther = Max(bestOther, celsius);
            }
        }

        return bestCore ?? bestNamedPackage ?? bestPackage ?? bestOther;
    }

    private double? ReadTemperatureLocked(Computer computer)
    {
        List<(string Name, float? Value)> sensors = _sensorBuffer;
        sensors.Clear();
        _lastReadError = null;

        foreach (IHardware hardware in computer.Hardware)
        {
            if (hardware.HardwareType == HardwareType.Cpu)
                CollectCpuTemperatures(hardware, sensors);
        }

        return SelectTemperature(sensors);
    }

    private void CollectCpuTemperatures(IHardware hardware, List<(string Name, float? Value)> sink)
    {
        try
        {
            hardware.Update();
        }
        catch (Exception ex)
        {
            _lastReadError = Describe(ex);
        }

        ISensor[] sensors;
        try
        {
            sensors = hardware.Sensors;
        }
        catch (Exception ex)
        {
            _lastReadError = Describe(ex);
            sensors = [];
        }

        foreach (ISensor sensor in sensors)
        {
            if (sensor is null)
                continue;

            try
            {
                if (sensor.SensorType == SensorType.Temperature)
                    sink.Add((sensor.Name ?? string.Empty, sensor.Value));
            }
            catch (Exception ex)
            {
                _lastReadError = Describe(ex);
            }
        }

        IHardware[] subHardware;
        try
        {
            subHardware = hardware.SubHardware;
        }
        catch (Exception ex)
        {
            _lastReadError = Describe(ex);
            subHardware = [];
        }

        foreach (IHardware sub in subHardware)
        {
            if (sub is not null)
                CollectCpuTemperatures(sub, sink);
        }
    }

    private static bool TryGetValidCelsius(float? value, out double celsius)
    {
        celsius = 0;
        if (value is not float raw || !float.IsFinite(raw))
            return false;

        double candidate = raw;
        if (candidate < MinValidCelsius || candidate > MaxValidCelsius)
            return false;

        celsius = candidate;
        return true;
    }

    private static bool IsTjMaxDistanceSensor(string name)
        => name.Contains("Distance", StringComparison.OrdinalIgnoreCase)
           || name.Contains("TjMax", StringComparison.OrdinalIgnoreCase);

    private static double? Max(double? current, double value)
        => current is double existing && existing >= value ? current : value;

    private static bool? TryIsAdministrator()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static (bool? Installed, string? Version, string? ProbeError) ProbePawnIo()
    {
        try
        {
            // PawnIo.IsInstalled / Version only read the HKLM uninstall key; they never open the driver device.
            bool installed = PawnIoDriver.IsInstalled;
            Version? version = PawnIoDriver.Version;
            return (installed, version?.ToString(), null);
        }
        catch (Exception ex)
        {
            return (null, null, Describe(ex));
        }
    }

    private string DescribeNoTemperatureWarning()
    {
        bool elevated = _isElevated != false;
        if (_pawnIoInstalled == true)
        {
            string version = _pawnIoVersion is null ? string.Empty : " " + _pawnIoVersion;
            return elevated
                ? "PawnIO" + version + " is installed but CPU temperature sensors returned no value; the driver may not be loaded or blocked, or this CPU is unsupported."
                : "PawnIO" + version + " is installed but no CPU temperature could be read; run as administrator so the driver can be opened.";
        }

        return elevated
            ? "CPU temperature sensors returned no value; the PawnIO driver may not be loaded or blocked, or this CPU is unsupported."
            : "No CPU temperature could be read; the PawnIO driver requires an elevated (administrator) process.";
    }

    private static void SafeClose(Computer? computer)
    {
        if (computer is null)
            return;

        try
        {
            computer.Close();
        }
        catch (Exception)
        {
            // Closing is best effort; never surface errors from cleanup.
        }
    }

    private static string FormatTriState(bool? value) => value switch
    {
        true => "yes",
        false => "no",
        null => "unknown (check failed)",
    };

    private static string Describe(Exception ex)
    {
        Exception root = ex;
        while (root is TypeInitializationException or TargetInvocationException && root.InnerException is not null)
            root = root.InnerException;

        string message = root.Message.ReplaceLineEndings(" ").Trim();
        string described = string.IsNullOrEmpty(message) ? root.GetType().Name : root.GetType().Name + ": " + message;
        return ReferenceEquals(root, ex) ? described : ex.GetType().Name + " -> " + described;
    }
}
