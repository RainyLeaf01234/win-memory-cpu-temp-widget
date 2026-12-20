# Third-Party Notices

WinMemoryCPUTempWidget links against the following third-party packages. The table lists the versions
resolved for `net10.0-windows` at build time.

| Component | Version | License | Copyright / Project |
| --- | --- | --- | --- |
| LibreHardwareMonitorLib | 0.9.6 | MPL-2.0 | LibreHardwareMonitor — https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| BlackSharp.Core | 1.0.7 | MPL-2.0 | Blacktempel — https://github.com/Blacktempel/BlackSharp |
| DiskInfoToolkit | 1.1.2 | MPL-2.0 | Blacktempel — https://github.com/Blacktempel/DiskInfoToolkit |
| RAMSPDToolkit-NDD | 1.4.2 | MPL-2.0 | Blacktempel — https://github.com/Blacktempel/RAMSPDToolkit |
| HidSharp | 2.6.4 | Apache-2.0 | Copyright 2010-2025 James F. Bellinger — https://software.seekye.com/hidsharp |
| Vortice.DXGI, Vortice.DirectX | 3.9.0 | MIT | Copyright (c) Amer Koleci and Contributors — https://github.com/amerkoleci/Vortice.Windows |
| Vortice.Mathematics | 2.1.0 | MIT | Copyright (c) Amer Koleci and Contributors — https://github.com/amerkoleci/Vortice.Mathematics |
| SharpGen.Runtime, SharpGen.Runtime.COM | 2.4.2-beta | MIT | (c) 2010-2017 Alexandre Mutel, 2017-2023 Jeremy Koritzinsky, 2023-2024 Amer Koleci — https://github.com/SharpGenTools/SharpGenTools |
| Mono.Posix.NETStandard | 1.0.0 | MIT | Copyright (c) Microsoft Corporation — https://github.com/mono/mono |
| System.IO.Ports | 10.0.3 | MIT | Copyright (c) .NET Foundation and Contributors — https://dot.net/ |
| System.Management | 10.0.2 | MIT | Copyright (c) .NET Foundation and Contributors — https://dot.net/ |
| .NET runtime (bundled by self-contained publish) | 10.0 | MIT | Copyright (c) .NET Foundation and Contributors — https://github.com/dotnet/runtime |

## License texts

Full copies of the licenses are distributed with the application in the `licenses/` folder:

- `licenses/MIT.txt` — MIT License (with the copyright notices listed above)
- `licenses/Apache-2.0.txt` — Apache License 2.0 (including the HIDSharp copyright notice)
- `licenses/MPL-2.0.txt` — Mozilla Public License 2.0

The MPL-2.0 components are used unmodified as published on NuGet; their corresponding source
is available at the project URLs above. LHM 0.9.6 corresponds to commit
`3d331e3370efb858411f19511373eff65a218701` of LibreHardwareMonitor.

## Optional external software (not bundled)

CPU temperature support uses [PawnIO](https://pawnio.eu/), a separately installed kernel driver.
It is not downloaded, installed or redistributed by this project and is governed by its own
license.

## Test-only packages (not distributed)

xunit (Apache-2.0), xunit.runner.visualstudio (Apache-2.0), Microsoft.NET.Test.Sdk (MIT) and
coverlet.collector (MIT) are used only to build and run the test project.

## Acknowledgements

The layout, interactions and behaviour are an original C#/WinForms reimplementation inspired by
the visual design of an earlier MIT-licensed desktop widget by the same author. No source code
from that project is included.
