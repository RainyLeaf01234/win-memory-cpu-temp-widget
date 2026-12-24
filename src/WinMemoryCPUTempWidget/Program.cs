using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using WinMemoryCPUTempWidget.Metrics;
using WinMemoryCPUTempWidget.Native;
using WinMemoryCPUTempWidget.Sampling;

namespace WinMemoryCPUTempWidget;

internal static class Program
{
    private const string MutexName = @"Local\WinMemoryCPUTempWidget.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        if (HasFlag(args, "--dump"))
            return RunDump();

        ApplicationConfiguration.Initialize();

        using Mutex? mutex = TryAcquireSingleInstance(out bool createdNew);
        if (mutex is null)
            return 0;
        if (!createdNew && !TryTakeOverExistingInstance(mutex))
            return 0;

        bool topMost = HasFlag(args, "--topmost");
        bool startWhite = HasFlag(args, "--white");

        using var engine = new MetricsEngine();
        using var form = new WidgetForm(engine, topMost, startWhite);
        Application.Run(form);
        GC.KeepAlive(mutex);
        return 0;
    }

    private static Mutex? TryAcquireSingleInstance(out bool createdNew)
    {
        createdNew = false;
        try
        {
            return new Mutex(initiallyOwned: true, MutexName, out createdNew);
        }
        catch (UnauthorizedAccessException)
        {
            // An instance at a higher integrity level already owns the mutex.
            createdNew = false;
            return null;
        }
    }

    /// <summary>
    /// When this process is elevated and another instance in the session already owns the mutex
    /// (for example a manually started, non-elevated copy), ask that instance to close and take
    /// over. The logon task runs elevated so CPU temperature stays available; without takeover the
    /// elevated instance would silently exit and leave the lower-integrity widget running.
    /// </summary>
    private static bool TryTakeOverExistingInstance(Mutex mutex)
    {
        if (!IsCurrentProcessElevated())
            return false;

        int currentPid = Environment.ProcessId;
        int currentSession;
        try
        {
            using Process self = Process.GetCurrentProcess();
            currentSession = self.SessionId;
        }
        catch
        {
            return false;
        }

        // Re-enumerate while waiting: the old instance may still be creating its window when we
        // start, and its shutdown can take a few seconds (sampling-thread join, driver close).
        // Giving up early would leave the lower-integrity widget running instead.
        long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 10;
        bool sawOtherInstance = false;
        while (true)
        {
            var targets = new HashSet<uint>();
            try
            {
                foreach (Process process in Process.GetProcessesByName("WinMemoryCPUTempWidget"))
                {
                    using (process)
                    {
                        try
                        {
                            if (process.Id != currentPid && process.SessionId == currentSession)
                                targets.Add((uint)process.Id);
                        }
                        catch
                        {
                            // The process exited while enumerating.
                        }
                    }
                }
            }
            catch
            {
                return false;
            }

            if (targets.Count > 0)
            {
                sawOtherInstance = true;
                NativeMethods.EnumWindows((hWnd, _) =>
                {
                    NativeMethods.GetWindowThreadProcessId(hWnd, out uint pid);
                    if (targets.Contains(pid) && NativeMethods.IsWindowVisible(hWnd))
                        NativeMethods.PostMessageW(hWnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return true;
                }, IntPtr.Zero);
            }
            else if (!sawOtherInstance)
            {
                return false;
            }

            try
            {
                // Waiting on the mutex succeeds (or reports abandonment) once the old owner exits.
                if (mutex.WaitOne(200))
                    return true;
            }
            catch (AbandonedMutexException)
            {
                return true;
            }

            if (Stopwatch.GetTimestamp() >= deadline)
                return false;
        }
    }

    private static bool IsCurrentProcessElevated()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static bool HasFlag(string[] args, string flag)
    {
        foreach (string arg in args)
        {
            if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static int RunDump()
    {
        if (!Console.IsOutputRedirected)
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);

        var inv = CultureInfo.InvariantCulture;
        try
        {
            if (MemorySampler.TryRead(out MemoryReading memory) && memory.TotalBytes > 0)
            {
                double usedGiB = memory.UsedBytes / 1_073_741_824.0;
                double totalGiB = memory.TotalBytes / 1_073_741_824.0;
                var formatted = MetricsFormatter.FormatMemory(memory.UsedBytes, memory.TotalBytes);
                Console.WriteLine(string.Create(inv, $"memory: {usedGiB:0.00} / {totalGiB:0.00} GiB ({memory.UsedBytes * 100.0 / memory.TotalBytes:0.0}%)  display: {formatted.Value} {formatted.Percent}"));
            }
            else
            {
                Console.WriteLine("memory: unavailable");
            }

            using (var vram = new VramSampler())
            {
                if (vram.TryRead(out VramReading reading) && reading.IsValid)
                {
                    var formatted = MetricsFormatter.FormatVram(reading.UsedBytes, reading.TotalBytes);
                    Console.WriteLine(string.Create(inv, $"vram: {reading.UsedBytes / 1_073_741_824.0:0.00} / {reading.TotalBytes / 1_073_741_824.0:0.00} GiB  display: {formatted.Value} {formatted.Percent}"));
                }
                else
                {
                    Console.WriteLine("vram: unavailable");
                }
                Console.WriteLine("--- VRAM diagnostics ---");
                Console.WriteLine(vram.GetDiagnostics());
            }

            using (var temperature = new CpuTemperatureSampler())
            {
                temperature.Initialize();
                double? c = temperature.ReadTemperatureC();
                Console.WriteLine(c is { } value
                    ? string.Create(inv, $"temperature: {value:0.0}°C  display: {MetricsFormatter.FormatTemperature(value)}")
                    : "temperature: unavailable");
                Console.WriteLine("--- CPU temperature diagnostics ---");
                Console.WriteLine(temperature.GetDiagnostics());
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }

        return 0;
    }
}
