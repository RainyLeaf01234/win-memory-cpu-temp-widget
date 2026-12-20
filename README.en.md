# WinMemoryCPUTempWidget

[简体中文](README.md)

A Windows desktop widget that monitors **memory, VRAM, and CPU temperature** in real time,
aiming to be lightweight, simple, and good-looking.

![Glass mode](docs/preview-glass.png) ![White mode](docs/preview-white.png)

## Features

- **232×146 rounded card**: translucent glass (Windows 11 DWM blur + per-pixel alpha layered window);
  clicking the card toggles a 3-second white mode (single click only, double-click does not toggle back and forth).
- **Three metric rows + progress bars + 60-second mini trend chart**: memory (used / total GB, percentage),
  VRAM, CPU temperature °C. Sampled at 1 Hz; the trend chart scales automatically
  (dynamic 30–40 °C window for temperature by default).
- **High-load color change**: when memory/VRAM usage is > 85% or CPU temperature is ≥ 80 °C, the corresponding
  progress bar and trend line turn red (memory/VRAM rows also include the percentage).
- **Draggable, pinned to the bottom by default**: top-right corner of the primary display with a 16 logical-pixel
  margin; hold the left mouse button to drag it anywhere within the primary display's work area
  (right-click "Snap to Top-Right" to reset). By default it sits between the desktop wallpaper and normal windows:
  clicking the desktop does not cover it, while normal windows cover it as usual.
- **Non-intrusive**: does not steal focus, has no taskbar button, and does not appear in Alt+Tab;
  the right-click menu provides `Always on Top`, `Snap to Top-Right`, and `Quit`.
- **System events**: sampling pauses automatically on lock/sleep and resumes on unlock/wake, clearing history
  and sampling immediately; adaptive DPI scaling and resolution/taskbar work-area changes
  (automatically rescales and re-snaps to the top-right corner of the primary display).
- **Chinese/English UI**: follows the system UI language (`zh` / `zh-Hans*` / `zh-CN*` / `zh-SG*` show Chinese,
  everything else shows English).
- **Single process, purely local**: no network access, no config or log files written; single-instance only.

## Quick Start

Run the published self-contained build directly (no .NET installation required; keep the entire `dist` folder,
since the native libraries next to the executable and `licenses/` are needed for running and licensing):

```powershell
.\dist\WinMemoryCPUTempWidget.exe
```

Optional command-line arguments:

| Argument | Purpose |
| --- | --- |
| `--topmost` | Start with "Always on Top" enabled (bottom-pinned by default) |
| `--white` | Start in white mode (automatically returns to glass mode after 3 seconds) |
| `--dump` | Sample once, print memory/VRAM/temperature and diagnostic info, then exit, e.g. `.\dist\WinMemoryCPUTempWidget.exe --dump > dump.txt; Get-Content dump.txt` |

### Interaction

- **Left-click the card**: toggles white mode, which automatically reverts to glass mode after 3 seconds
  (double-click does not toggle back and forth).
- **Left-click and drag the card**: moves the widget within the primary display's work area
  (does not accidentally trigger white mode).
- **Right-click the card**: opens the menu (clicking anywhere outside the menu closes it and swallows that click).
  - `Always on Top`: when checked, the widget stays above all normal windows; when unchecked, it returns to the
    stable bottom position.
  - `Snap to Top-Right`: moves the widget back to the top-right corner of the primary display
    (use this to reset after dragging).
  - `Quit`: exits the application.

## CPU Temperature: PawnIO and Administrator Rights

Memory and VRAM require no extra privileges; **CPU temperature** relies on
[LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
and its kernel driver [PawnIO](https://pawnio.eu/):

1. Download the official installer `PawnIO_setup.exe` from the PawnIO website <https://pawnio.eu/>.
   **Without arguments the installer only prints usage and does not install anything**; run the standard signed
   install from an elevated PowerShell (do not pass `-unrestricted`):

   ```powershell
   .\PawnIO_setup.exe -install
   ```

   Administrator consent and UAC are required. This application does **not** download or install any driver
   automatically.
2. Run this application **as administrator** (the PawnIO device requires an elevated process to open),
   or use the scheduled-task script below to auto-start at logon with highest privileges.

If PawnIO is not installed or the process is not elevated, memory/VRAM still display normally, CPU temperature
shows `--°C`, and no dialog or error is shown. Use the command below to inspect the diagnostic reason:

```powershell
.\dist\WinMemoryCPUTempWidget.exe --dump > dump.txt; Get-Content dump.txt
```

## Auto-Start at Logon (Optional, Requires Administrator Rights)

The script only installs the program and registers a "run with highest privileges at logon" scheduled task
(task name `WinMemoryCPUTempWidget`); it does **not** install PawnIO or change any other system settings.
Run the following in a PowerShell window started "as administrator":

```powershell
# Copy the publish folder to %ProgramFiles%\WinMemoryCPUTempWidget and register the logon task (default source: dist\WinMemoryCPUTempWidget.exe)
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1 -StartNow

# Remove the task; add -RemoveFiles to also delete the installation folder
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1 -RemoveFiles
```

Because the scheduled task runs with highest privileges, `install.ps1` copies the entire publish folder to
`%ProgramFiles%\WinMemoryCPUTempWidget` and tightens its permissions with `icacls`: full control for SYSTEM and
Administrators, read-and-execute for Users (standard-privilege processes cannot replace the program), and the task
points to the installation folder rather than the writable repository folder. The published build no longer
self-extracts .NET native libraries into the user-writable `%TEMP%\.net`.

- Updating: re-publish and run `install.ps1` again; if the installed widget is running, quit it from its right-click
  menu first (the script also detects this and shows a message).
- `-ExePath <path>` specifies the folder containing the executable for another publish location; `-TaskName <name>`
  customizes the task name (`uninstall.ps1` also supports `-TaskName`; both reject wildcards); `-StartNow` starts the
  widget immediately after registration.
- If a manually started, non-elevated instance is already running, the elevated instance started by the logon task
  or `-StartNow` asks it to exit cleanly and takes over, avoiding being stuck with an instance that shows `--°C`
  without CPU temperature.
- The task is registered for **the elevated account that runs the script**: elevate using the user account that
  should auto-start the widget; if you elevate with a different administrator account, the task is registered for that
  administrator account instead of the currently signed-in user.

## Known Limitations and Design Trade-offs

- **No glass refraction/lens effect**: Windows does not expose desktop composition sampling to applications, so glass
  mode uses DWM blur + translucent tinting + a top highlight as an approximation; it provides a frosted-glass look
  only and does not include refraction/lens effects.
- **Bottom-pinned does not mean "between wallpaper and desktop icons"**: given Windows window-ordering constraints,
  the widget is a non-activating top-level window located above the wallpaper and below normal windows; clicking the
  desktop does not cover it, but normal windows will cover it.
- **Primary display only**: dragging is supported within the primary display's work area, but multi-display selection
  and a settings UI are not supported; after a restart or a DPI/resolution/work-area change, the widget returns to the
  default top-right position (keeping the scope minimal).
- **CPU temperature requires PawnIO + administrator rights** and depends on CPU/motherboard sensor support; when no
  data is available it shows `--°C`.
- **VRAM** uses the non-software adapter with the largest DXGI dedicated video memory, and usage comes from the PDH
  counter `\GPU Adapter Memory(*)\Dedicated Usage` (matched by adapter LUID); multi-GPU / hybrid-output setups may
  only reflect the discrete GPU.
- 64-bit Windows 10 / 11 only.
- **A publish folder rather than a single standalone exe**: managed assemblies are bundled inside
  `WinMemoryCPUTempWidget.exe`, while .NET native libraries stay in the same folder and are distributed/copied with
  the program, so by default nothing is extracted to `%TEMP%` at runtime (extraction only happens if you manually
  publish with `IncludeNativeLibrariesForSelfExtract=true`). Apart from that, the application writes no config or log
  files.

## Build, Test, and Publish

Requires the .NET 10 SDK (x64).

```powershell
dotnet build .\WinMemoryCPUTempWidget.slnx -c Release
dotnet test .\tests\WinMemoryCPUTempWidget.Tests\WinMemoryCPUTempWidget.Tests.csproj

# Self-contained publish (no trimming: LibreHardwareMonitor relies on reflection; native libraries stay next to the exe and are not self-extracted to %TEMP%)
dotnet publish .\src\WinMemoryCPUTempWidget\WinMemoryCPUTempWidget.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false `
  -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=None -p:DebugSymbols=false `
  -o .\dist
```

The `dist` folder contains `WinMemoryCPUTempWidget.exe`, a set of .NET native libraries, `THIRD-PARTY-NOTICES.md`,
and `licenses/`; keep these files in the same folder before distributing or running. To update an installed
auto-start copy, quit the running widget first, then re-publish and run `scripts\install.ps1`.

## Measured Performance

Environment: Windows 11 (26300), 2560×1600 @ 150%, i9-14900HX, RTX 5060 Laptop.

**Without a PawnIO temperature source** (single-file publish, running continuously for 4 minutes after startup):

| Metric | Value |
| --- | --- |
| Working Set | about 70–71 MB (levels off about 60 seconds after startup) |
| Private Bytes | about 25–26 MB |
| CPU (steady state) | about 0.08–0.16% of one core (about 0.003–0.005% total on 32 logical cores) |
| CPU (4-minute cumulative average including startup and JIT) | about 0.23% of one core (about 0.007% total) |
| Resident threads / handles | 9–12 / about 391–402 |

**With PawnIO 2.2.0 enabled for CPU temperature** (administrator rights; continuous 3-minute sampling while the
process had been running for 24–27 minutes, with the window at the bottom of the desktop / occluded during sampling):

| Metric | Value |
| --- | --- |
| Working Set | about 11–20 MB (steady state after being occluded/trimmed; about 40–67 MB early after startup) |
| Private Bytes | about 44.2–44.4 MB (stable plateau; grows slowly to this value during the first ~15 minutes after startup and then plateaus) |
| CPU (steady-state range) | 0.31–0.83% of one core per sample, 3-minute average about 0.49% of one core (about 0.0155% total on 32 logical cores) |
| CPU (cumulative average including startup) | about 0.66% of one core at 23.7 minutes of uptime (about 0.021% total) |
| Resident threads / handles | 8 / 349 |

Working Set includes shared .NET runtime pages; when occluded, Windows trims the working set, and it rises again when
the widget becomes visible. With PawnIO enabled, the main extra overhead comes from short-lived managed objects
created by LibreHardwareMonitor on every CPU temperature read: the .NET GC only collects them roughly every ten-plus
minutes, during which Private Bytes slowly climb from about 30 MB to about 44 MB before plateauing; a forced-GC probe
shows only about 0.4 MB of live managed objects, GDI/USER handles and thread counts stay constant over time, and there
is no leak.

## Project Structure

```
WinMemoryCPUTempWidget/
├─ src/WinMemoryCPUTempWidget/
│  ├─ Program.cs              # entry point, single instance, --dump / --topmost / --white
│  ├─ WidgetForm.cs           # layered window, bottom/top-most, right-click menu, DPI/session/power events
│  ├─ LayeredSurface.cs       # 32bpp DIB + UpdateLayeredWindow presentation
│  ├─ MetricsEngine.cs        # 1 Hz sampling thread and pause/resume
│  ├─ Metrics/                # data models, ring buffer, formatting, thresholds, trend-line geometry, language
│  ├─ Rendering/              # GDI+ card rendering, vector icons, layout and palette
│  ├─ Sampling/               # memory, VRAM (DXGI+PDH), CPU temperature (LHM+PawnIO)
│  └─ Native/                 # Win32 P/Invoke and structs
├─ tests/WinMemoryCPUTempWidget.Tests/  # xUnit tests (274 tests)
├─ scripts/                   # logon auto-start scheduled task install/uninstall scripts
├─ licenses/                  # full MIT / Apache-2.0 / MPL-2.0 license texts
├─ docs/                      # preview images
└─ THIRD-PARTY-NOTICES.md     # third-party component license notices
```

## Third-Party Components and Acknowledgements

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The layout and interaction design were inspired by a similar
open-source desktop widget project under the MIT license; this project is an independent reimplementation in
C# / WinForms and contains no source code copied from it.

## License

MIT, see [LICENSE](LICENSE).
