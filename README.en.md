# WinMemoryCPUTempWidget

[中文](README.md)

A lightweight native Windows desktop widget built with C# / WinForms and GDI+. It stays on your desktop and shows memory usage, VRAM usage, CPU temperature, progress bars, and a 60-second trend line.

![Desktop view](assets/screenshot-en.png)

Click the card and it flips to black-on-white for 3 seconds, then switches back:

![Click demo](assets/demo-en.gif)

(The pictures are drawn with the widget's actual card renderer over a synthetic wallpaper; the readings shown are simulated.)

## Features

- Memory Usage: shows used / total and percentage. Works with any amount of RAM (whole GB totals without decimals, otherwise one decimal); above 85% the bar, trend line, and right-hand percentage turn red.
- VRAM Usage: shows dedicated VRAM used / total and percentage; above 85% the bar, trend line, and right-hand percentage turn red. When unavailable it shows `-- / -- GB` and `--%`.
- CPU temperature: reads CPU temperature sensors through LibreHardwareMonitor 0.9.6, displays the highest valid reading between 10 and 120°C, and draws a 60-second trend line; at 80°C or above the bar and trend line turn red. Requires PawnIO and administrator rights; otherwise it shows `--°C`.
- Desktop card: stays in the top-right corner of the primary display's work area (16 logical px margin), below normal windows and above the wallpaper by default; it doesn't steal focus, has no taskbar button, doesn't appear in Alt+Tab, and has no tray icon. Hold the left button to drag it anywhere inside the primary work area.
- Context menu: `Always on Top` (above all normal windows when checked; unchecked returns to bottom-most), `Snap to Top-Right` (reset after dragging), and `Quit`.
- Click: click the card to flip to black text on white; it returns to frosted glass after 3 seconds. Clicking again while it's white switches back immediately. Only the first click of a single click counts (double-clicks don't toggle back and forth), and dragging doesn't trigger a flip; locking or sleeping also switches back immediately.
- UI language: follows the system UI language — Simplified Chinese (`zh` / `zh-Hans*` / `zh-CN*` / `zh-SG*`) shows Chinese, everything else (including Traditional Chinese) shows English; no manual switch. Labels are 内存 / 显存 / CPU 温度 or "Memory / VRAM / CPU Temp", and the context menu follows.
- System events: sampling pauses automatically while locked or asleep, and history is cleared with an immediate sample on unlock / resume; DPI, resolution, and taskbar work-area changes rescale and snap the card back to the top-right corner of the primary display.
- Permissions: memory and VRAM need no extra privileges; CPU temperature needs PawnIO and administrator rights (see Installation).
- Single process, local only: no network access, no config or log files; single instance, where a newly started elevated instance asks a lower-privilege old instance to quit and takes over.

## Installation

There are two ways to install — pick one.

Prebuilt (no .NET SDK needed): download `WinMemoryCPUTempWidget-1.0.2-win-x64.zip` from [Releases](https://github.com/RainyLeaf01234/win-memory-cpu-temp-widget/releases), unzip it, then run inside the folder from an **elevated PowerShell** (Run as administrator):

    powershell -ExecutionPolicy Bypass -File .\install-prebuilt.ps1

Note: the prebuilt package is not code-signed, so SmartScreen may warn on first launch after downloading ("More info → Run anyway"). The script installs to `%ProgramFiles%\WinMemoryCPUTempWidget`, tightens the folder permissions, registers an elevated logon task, and starts the widget right away; only run it if you trust both the script and the package. If you'd rather not, read [install-prebuilt.ps1](install-prebuilt.ps1) yourself or build from source below.

From source (needs the .NET 10 SDK; see Requirements):

    powershell -ExecutionPolicy Bypass -File .\install.ps1

Both methods install the whole publish folder to `%ProgramFiles%\WinMemoryCPUTempWidget` (permissions tightened to SYSTEM and Administrators full control, Users read-only execute), register the logon task `WinMemoryCPUTempWidget` running with highest privileges, and start it immediately. You don't have to babysit it: it launches at login; if the immediate launch dies while the session is still settling (for example right after resuming from sleep or hibernation), a second logon trigger one minute later starts it again (skipped while the widget is already running); and the task is configured to retry after an unexpected exit once a minute, up to 3 times. After changing the code, just run `.\install.ps1` again; if the installed widget is running, quit it from its right-click menu first.

To remove it:

    powershell -ExecutionPolicy Bypass -File .\install.ps1 uninstall     # or .\install-prebuilt.ps1 uninstall; stops it and removes the app and logon task

    Stop-ScheduledTask -TaskName WinMemoryCPUTempWidget                  # stop it for now (elevated); it comes back next login

    powershell -ExecutionPolicy Bypass -File .\test.ps1                  # run tests

    powershell -ExecutionPolicy Bypass -File .\build.ps1                 # build the publish folder into dist\ only

    .\dist\WinMemoryCPUTempWidget.exe --dump > dump.txt; Get-Content dump.txt    # print current readings (memory, VRAM, temperature) and diagnostics

**CPU temperature needs PawnIO and administrator rights.** Memory and VRAM do not. Download the official `PawnIO_setup.exe` from <https://pawnio.eu/> and run the standard signed install from an elevated PowerShell (do not add `-unrestricted`):

    .\PawnIO_setup.exe -install

Without arguments the installer only prints usage and does not install; it needs administrator consent and UAC. Neither the app nor the install scripts download or install any driver, including PawnIO. Without PawnIO, or without running as administrator, memory and VRAM keep working, CPU temperature shows `--°C`, and nothing pops up or errors; use `--dump` to see why. The scheduled task is registered for the elevated account that ran the install script, so elevate from the account that should autostart.

Optional launch arguments: `--topmost` starts with "Always on Top"; `--white` starts in white mode (back to glass after 3 seconds); `--dump` samples once, prints the readings and diagnostics, and exits.

## Requirements

- Windows 10 / 11 (x64). 64-bit x64 only; ARM64 is not supported.
- A graphical login session. The widget is a desktop window, and the frosted glass relies on DWM composition (on by default on Windows 10 / 11).
- Building from source needs the .NET 10 SDK (x64); the prebuilt package doesn't.
- CPU temperature needs an installed PawnIO driver and administrator rights (see Installation); memory and VRAM don't.

## Compatibility

Tested on a single computer only: Windows 11 (26300) / i9-14900HX (32 logical cores) / 16 GB / RTX 5060 Laptop / 2560×1600 @ 150% / single display. Anything below not marked "Tested" has not been tested — don't treat it as supported.

| Platform / case | Status |
| --- | --- |
| Windows 11 (26300) (this computer) | Tested |
| Windows 10 x64, other Windows 11 versions | Not tested, not guaranteed |
| i9-14900HX + RTX 5060 Laptop (this computer) | Tested |
| Other CPUs / motherboards (CPU temperature sensors) | Not tested, not guaranteed |
| Other GPUs, multiple GPUs, hybrid output | Not tested, not guaranteed (VRAM uses the non-software adapter with the largest dedicated VRAM) |
| Multiple displays (selection, per-display copy) | Unsupported; primary display only |
| Changing resolution / DPI / taskbar position | Not tested individually (notifications are handled in code) |
| Sleep / lock pause & resume | Not tested (notifications are handled in code) |
| Fast user switching | Not tested, not guaranteed |
| Virtual computers, headless / remote service sessions | Unsupported / not guaranteed (needs a graphical session; temperature depends on CPU sensors) |
| ARM64 | Unsupported |

## Privacy

- Day to day it only receives mouse events on its own card through window messages (left click / drag, context menu); it doesn't listen for global mouse or keyboard input.
- Only while the context menu is open does it install a low-level mouse hook (`WH_MOUSE_LL`), used solely to tell whether a click landed outside the menu, close the menu, and swallow that click; the hook is removed as soon as the menu closes (when clicking outside, after that click's button release). No click history is stored.
- Single instance: a newly started elevated instance enumerates same-named processes in the current session only to ask a lower-privilege old instance to quit and take over.
- No network access and no data leaves the computer; no config or log files; `--dump` only prints to stdout.
- The install scripts only create `%ProgramFiles%\WinMemoryCPUTempWidget`, tighten its permissions, and register / remove the scheduled task; they don't install PawnIO or change any other system settings. Uninstalling only stops processes whose executable path equals `WinMemoryCPUTempWidget.exe` inside the install directory.

## Resource Usage

Measured on this computer (Windows 11 26300 / i9-14900HX 32 logical cores / 16 GB / RTX 5060 Laptop / 2560×1600 @ 150%).

**With PawnIO 2.2.0 reading CPU temperature** (administrator, sampled for 3 minutes while the process was 24–27 minutes old, window at the bottom of the desktop / covered):

- Memory: working set about 11–20 MB (steady state after being covered / trimmed; about 40–67 MB right after startup); private bytes about 44.2–44.4 MB (a stable plateau; it climbs slowly from about 30 MB during the first ~15 minutes and then levels off).
- CPU: 0.31–0.83% of one core per sample, 3-minute mean about 0.49% of one core (about 0.0155% of all 32 logical cores); at 23.7 minutes of uptime the lifetime average including startup was about 0.66% of one core (about 0.021% overall).
- 8 threads / 349 handles; no child processes, no network, writes no data. Flipping the card to white only changes the appearance and costs nothing extra.

**Without a PawnIO temperature source** (single-file publish, 4 minutes after startup):

- Memory: working set about 70–71 MB (leveling off about 60 seconds after startup), private bytes about 25–26 MB.
- CPU: steady state about 0.08–0.16% of one core (about 0.003–0.005% of all 32 logical cores); 4-minute cumulative average including startup and JIT about 0.23% of one core (about 0.007% overall).
- 9–12 threads / about 391–402 handles.

The working set includes shared .NET runtime pages; the system trims them while the window is covered, and it grows back when visible. With PawnIO, the main extra cost comes from short-lived managed objects that LibreHardwareMonitor creates each time it reads the temperature: the .NET GC only collects every dozen or so minutes, so private bytes creep from about 30 MB up to about 44 MB and then plateau; a forced-GC probe shows only about 0.4 MB of live managed objects, while GDI / USER handles and thread count stay constant over time, so there is no leak.

## Technical Details

- Pure C# / WinForms (.NET 10) with GDI+ drawing; no Electron, WebView, or frontend runtime. The card is 232×146 logical px (18 px corner radius), scaled to the primary display DPI (PerMonitorV2); each frame is drawn into a 32bpp premultiplied ARGB DIB and presented with `UpdateLayeredWindow`, redrawn once per second along with the 1 Hz sample.
- Memory accounting: `kernel32!GlobalMemoryStatusEx` physical total and available memory (`ullTotalPhys - ullAvailPhys`) — the system-reported used physical memory.
- VRAM accounting: DXGI enumerates adapters and picks the non-software adapter with the largest dedicated video memory (`DedicatedVideoMemory`) as the total; usage comes from the PDH counter `\GPU Adapter Memory(*)\Dedicated Usage`, matching the instance by that adapter's LUID. It is system-wide dedicated VRAM usage, not per-process usage.
- Temperature: LibreHardwareMonitorLib 0.9.6 with only the CPU group enabled (motherboard, controller, GPU, memory, storage, etc. are never touched). At startup it checks the registry uninstall key to see whether PawnIO is installed; it only tries to open an already-installed PawnIO device to read CPU sensors and never installs or registers a driver. Sensor selection: among sensors whose names contain `Core` (including Intel hybrid `P-Core #n` / `E-Core #n`, `CPU Core #n`, and the derived `Core Max` / `Core Average`) take the highest value within 10–120°C; otherwise `Package` sensors (preferring the exact `CPU Package`), otherwise any other valid CPU temperature sensor; `Distance` / `TjMax` delta sensors are excluded. Initialization happens on the background sampling thread; while it has not succeeded (for example PawnIO is not installed yet, or the first open failed at a busy logon) it is retried there with a 2 s to 30 s back-off, so installing PawnIO afterwards or a transient failure recovers without a restart.
- Frosted glass: a borderless layered window (`WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`); `SetWindowCompositionAttribute` (`ACCENT_ENABLE_BLURBEHIND`) lets DWM blur the desktop behind the card, overlaid with a translucent tint, a top highlight, and a thin border. White mode disables the blur and draws an opaque pure-white rounded backdrop instead (black text, bar colors unchanged), returning after 3 seconds; locking or sleeping switches back immediately.
- Click / drag: the window never activates (`WM_MOUSEACTIVATE` returns `MA_NOACTIVATE`), has no taskbar button, and doesn't appear in Alt+Tab. Only the first click of a single click counts (`Clicks == 1`); right-clicks and the remaining clicks of a double-click are ignored. Moving more than 4 logical px while pressed counts as a drag, which doesn't flip the card on release and is clamped to the primary work area.
- Z-order: by default `HWND_BOTTOM` and `WM_WINDOWPOSCHANGING` keep it below other normal windows and above the wallpaper; checking "Always on Top" switches to `HWND_TOPMOST`, and unchecking returns to bottom-most. While the context menu is open, a low-level mouse hook lets the menu on this non-activating window close on an outside click and swallow that click, like a normal menu.
- Screen / system events: pinned to the top-right corner of the primary work area (16 logical px margin); handles `WM_DPICHANGED`, `WM_DISPLAYCHANGE`, and `WM_SETTINGCHANGE` (`SPI_SETWORKAREA`) to recompute scale and snap back to the top-right corner; `WTSRegisterSessionNotification` watches lock / unlock and `WM_POWERBROADCAST` watches sleep / resume; either lock or sleep pauses 1 Hz sampling, and once both clear, history is cleared and a sample is taken immediately.
- Single instance: named mutex `Local\WinMemoryCPUTempWidget.SingleInstance`; a newly started elevated instance enumerates same-named processes in the same session and asks the old instance to quit before taking over, so the elevated logon instance isn't blocked by a lower-privilege instance and left showing `--°C`.
- Display: temperature is shown in °C only (rounded to the nearest integer); "GB" is actually GiB (1024³ bytes); used memory / VRAM is shown with one decimal, and a whole-GB total has no decimal; percentages are rounded to the nearest integer. The trend line holds 60 samples, one per second: memory / VRAM use a fixed 0–100% Y axis, temperature uses a dynamic axis (window at least 25°C wide, default 30–40°C, one degree of headroom below and above). The UI is fixed dark frosted glass with white text, independent of the system's light / dark mode.
- Release build: `PublishSingleFile=true` packs the managed assemblies into one exe; `IncludeNativeLibrariesForSelfExtract=false` leaves the .NET native libraries next to the exe to ship with the folder, so the default runtime extracts nothing to `%TEMP%`; `PublishTrimmed=false` (LibreHardwareMonitor relies on reflection). The install script copies the whole publish folder to Program Files and tightens its ACL.
- Release: bump `<Version>` in `src/WinMemoryCPUTempWidget/WinMemoryCPUTempWidget.csproj`, run `./package.ps1` to produce `build/WinMemoryCPUTempWidget-<version>-win-x64.zip` (containing the `dist/` publish folder, `scripts/install.ps1`, `scripts/uninstall.ps1`, and `install-prebuilt.ps1`), and upload it to the Release.
- CI: GitHub Actions (windows-latest runner + .NET 10 SDK) runs `./test.ps1` and `./package.ps1` automatically on pushes and tags; the zip is also available as a workflow artifact.

## Known Limitations

- No glass refraction / lens effect: Windows doesn't expose desktop composition samples to apps, so glass mode approximates the look with DWM blur, a translucent tint, and a top highlight — frosted glass appearance only, no refraction or lens effect.
- Bottom-most is not "between the wallpaper and desktop icons": under Windows' layering rules the widget is a non-activating top-level window above the wallpaper and below normal windows; normal windows (including full-screen / maximized apps) cover it.
- There is only one card, pinned to the primary display; it doesn't duplicate across displays and doesn't follow the mouse. There is no multi-display selection and no settings UI. The dragged position isn't saved (no config file), so a restart or a DPI / resolution / work-area change returns it to the top-right default.
- VRAM uses the non-software DXGI adapter with the largest dedicated VRAM, with usage from PDH's `\GPU Adapter Memory(*)\Dedicated Usage` (matched by adapter LUID); multiple GPUs / hybrid output may only reflect the discrete GPU, and when it can't be read only the VRAM row is lost (showing `-- / -- GB`, `--%`, and an empty trend line).
- CPU temperature needs PawnIO and administrator rights and depends on CPU / motherboard sensor support; the reading is the highest core sensor value, which may differ from the average or package temperature other tools show, and idle readings across tools can differ by 1–3°C. When unavailable it shows `--°C` (temperature only; memory and VRAM keep working). Sensor naming and availability on other CPUs / motherboards have not been verified individually.
- Only 64-bit x64 Windows 10 / 11 is supported; ARM64, virtual computers, and headless environments are unsupported or not guaranteed.
- The release folder, not a single standalone exe: managed assemblies are packed into `WinMemoryCPUTempWidget.exe`, while the .NET native libraries stay next to it and are distributed / copied together, so by default nothing is extracted to `%TEMP%` (only a manual publish with `IncludeNativeLibrariesForSelfExtract=true` would extract). Apart from that it writes no config or log files.
- The prebuilt package is not code-signed, so SmartScreen may warn on first launch after downloading; if you'd rather not, read the scripts yourself or build from source.

## License

MIT, see [LICENSE](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
