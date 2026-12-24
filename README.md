# WinMemoryCPUTempWidget

[English](README.en.md)

一个轻量的原生 Windows 桌面小组件，用 C# / WinForms 和 GDI+ 写成。常驻桌面，显示内存占用、显存占用、CPU 温度、进度条和 60 秒趋势线。

![桌面效果](assets/screenshot.png)

在卡片上点一下切成白底黑字，3 秒后自动变回：

![点击演示](assets/demo.gif)

（图是用组件实际的卡片渲染器绘制的，背景是合成壁纸；卡片上的读数是模拟数据。）

## 功能

- 内存占用：显示已用 / 总量和百分比，任意内存总量都能显示（总量是整数 GB 时不带小数，否则一位小数），超过 85% 时进度条、趋势线和右侧百分比变红。
- 显存占用：显示专用显存（取专用显存最大的非软件适配器）的已用 / 总量和百分比，超过 85% 时进度条、趋势线和右侧百分比变红；读不到时显示 `-- / -- GB` 和 `--%`。
- CPU 温度：通过 LibreHardwareMonitor 0.9.6 读取 CPU 温度传感器，显示 10–120°C 内有效读数中的最高值，配 60 秒趋势线，达到 80°C 时进度条和趋势线变红。需要 PawnIO 和管理员权限，否则显示 `--°C`。
- 桌面卡片：常驻主屏工作区右上角（16 逻辑像素边距），默认压在普通窗口下面、壁纸之上，不抢焦点，没有任务栏按钮、不出现在 Alt+Tab，也没有托盘图标。按住左键可以拖到主屏工作区内任意位置。
- 右键菜单：`始终置顶`（勾选后位于所有普通窗口之上，取消后回到置底）、`重新贴靠右上角`（拖动后复位）、`退出`。
- 点击：点一下切成白底黑字，3 秒后自动变回毛玻璃；白底时再点一下马上切回。只认单击的第一下（双击不会来回切换），按住拖动不会误触发；锁屏 / 睡眠时也会立刻切回。
- 界面语言：跟着系统 UI 语言走，简体中文（`zh` / `zh-Hans*` / `zh-CN*` / `zh-SG*`）显示中文，其他语言（包括繁体中文）显示英文，没有手动切换。标签是「内存 / 显存 / CPU 温度」或 "Memory / VRAM / CPU Temp"，右键菜单同步切换。
- 系统事件：锁屏 / 睡眠自动暂停采样，解锁 / 唤醒后清空历史并立即采样；DPI、分辨率、任务栏工作区变化时自动缩放并重新贴靠主屏右上角。
- 权限：内存和显存不需要任何额外权限；CPU 温度需要 PawnIO 和管理员权限（见「安装」）。
- 单进程、纯本地：不联网、不写配置或日志文件；单实例运行，高权限实例启动时会请低权限旧实例正常退出后接管。

## 安装

两种装法，挑一个：

预编译版（不用装 .NET SDK）：去 [Releases](https://github.com/RainyLeaf01234/win-memory-cpu-temp-widget/releases) 下载 `WinMemoryCPUTempWidget-1.0.2-win-x64.zip`，解压后进目录，在**管理员 PowerShell** 里运行：

    powershell -ExecutionPolicy Bypass -File .\install-prebuilt.ps1

注意：预编译包没有代码签名，从网络下载后首次运行可能被 SmartScreen 拦（「更多信息 → 仍要运行」）。脚本会安装到 `%ProgramFiles%\WinMemoryCPUTempWidget`、收紧目录权限、注册以最高权限运行的登录任务，并立即启动组件；跑之前请确认你信任脚本和这个包，介意的话自己看 [install-prebuilt.ps1](install-prebuilt.ps1)，或者走下面的源码构建。

从源码构建（需要 .NET 10 SDK，见「环境要求」）：

    powershell -ExecutionPolicy Bypass -File .\install.ps1

两种装法都会把整个发布目录安装到 `%ProgramFiles%\WinMemoryCPUTempWidget`（目录权限收紧为 SYSTEM 与 Administrators 完全控制、Users 只读执行），注册登录时以最高权限运行的计划任务 `WinMemoryCPUTempWidget`，并立即启动。跑起来以后不用管：每次登录自动开；如果紧跟登录的首次启动在会话尚未稳定时就退出了（例如睡眠 / 休眠刚恢复），登录 1 分钟后还有一个补救触发器会再启动一次（组件已在运行时忽略）；任务另外配置了异常退出后每分钟重试、最多 3 次。改了代码重新跑一次 `.\install.ps1` 就行；若已安装的组件正在运行，请先从右键菜单退出，再重新安装。

不想用了：

    powershell -ExecutionPolicy Bypass -File .\install.ps1 uninstall     # 或者 .\install-prebuilt.ps1 uninstall；停掉并删除程序和自启任务

    Stop-ScheduledTask -TaskName WinMemoryCPUTempWidget                  # 只临时停掉（管理员）；下次登录还会起来

    powershell -ExecutionPolicy Bypass -File .\test.ps1                  # 跑测试

    powershell -ExecutionPolicy Bypass -File .\build.ps1                 # 只构建发布目录到 dist\

    .\dist\WinMemoryCPUTempWidget.exe --dump > dump.txt; Get-Content dump.txt    # 打印当前读数（内存、显存和温度）及诊断

**CPU 温度需要 PawnIO 和管理员权限。** 内存和显存不需要。从 PawnIO 官网 <https://pawnio.eu/> 下载官方安装包 `PawnIO_setup.exe`，在管理员 PowerShell 里执行标准签名版安装（不要加 `-unrestricted`）：

    .\PawnIO_setup.exe -install

安装器不带参数时只会打印用法而不会安装；需要管理员同意和 UAC。本应用和安装脚本都**不会**自动下载或安装任何驱动，也不会安装 PawnIO。未安装 PawnIO 或未以管理员身份运行时，内存和显存照常显示，CPU 温度显示 `--°C`，不会弹窗或报错；可用 `--dump` 查看诊断原因。计划任务以运行安装脚本的已提升账户注册，请用需要自启的那个账户提权执行。

可选启动参数：`--topmost` 以「始终置顶」启动；`--white` 以白色模式启动（3 秒后自动回到玻璃模式）；`--dump` 采样一次并打印读数与诊断信息后退出。

## 环境要求

- Windows 10 / 11（x64）。只支持 64 位 x64，ARM64 不支持。
- 能登录桌面的图形会话。组件是桌面窗口，毛玻璃依赖 DWM 合成（Windows 10 / 11 默认开启）。
- 从源码构建需要 .NET 10 SDK（x64）；预编译版不需要。
- CPU 温度需要已安装的 PawnIO 驱动和管理员权限（见「安装」）；内存和显存不需要。

## 兼容性

只在一台电脑上实测过：Windows 11 (26300) / i9-14900HX（32 逻辑核）/ 16 GB / RTX 5060 Laptop / 2560×1600 @ 150% / 单屏。没写「实测」的都只是没测过，别当成支持。

| 平台 / 情况 | 状态 |
| --- | --- |
| Windows 11 (26300)（本机） | 实测 |
| Windows 10 x64、其他 Windows 11 版本 | 没测，不保证 |
| i9-14900HX + RTX 5060 Laptop（本机） | 实测 |
| 其他 CPU / 主板（CPU 温度传感器） | 没测，不保证 |
| 其他显卡、多显卡、混合输出 | 没测，不保证（显存取专用显存最大的非软件适配器） |
| 多显示器（选择、每屏复制） | 不支持，只贴主显示器 |
| 改分辨率 / DPI / 任务栏位置 | 没逐一实测（代码里处理了通知） |
| 休眠 / 锁屏暂停恢复 | 没实测（代码里处理了通知） |
| 快速切换用户 | 没测，不保证 |
| 虚拟机、无头 / 远程服务会话 | 不支持 / 不保证（需要图形会话；温度依赖 CPU 传感器） |
| ARM64 | 不支持 |

## 隐私

- 平时只通过窗口消息接收自己卡片上的鼠标事件（左键单击 / 拖动、右键菜单），不监听全局鼠标或键盘输入。
- 只有右键菜单打开时临时安装低级鼠标钩子（`WH_MOUSE_LL`），只用来判断点击是否落在菜单外、关掉菜单并吞掉那次点击；菜单关闭后立即卸载（点在菜单外时，等该次按键抬起后卸载）。不记录点击历史。
- 单实例：已提权的新实例启动时会在当前会话内枚举同名进程，只用于请低权限旧实例正常退出后接管。
- 不联网，不上传任何数据；不写配置或日志文件；`--dump` 只打印到标准输出。
- 安装脚本只创建 `%ProgramFiles%\WinMemoryCPUTempWidget`、收紧其权限并注册 / 删除计划任务，不安装 PawnIO、不修改其他系统设置；卸载时只结束可执行文件路径等于安装目录内 `WinMemoryCPUTempWidget.exe` 的进程。

## 资源占用

本机（Windows 11 26300 / i9-14900HX 32 逻辑核 / 16 GB / RTX 5060 Laptop / 2560×1600 @ 150%）实测。

**启用 PawnIO 2.2.0 读取 CPU 温度**（管理员权限，进程运行至 24–27 分钟时连续采样 3 分钟，采样时窗口位于桌面底部 / 被遮挡）：

- 内存：工作集约 11–20 MB（被遮挡 / 裁剪后的稳态；启动初期约 40–67 MB）；私有内存约 44.2–44.4 MB（稳定平台；启动后前约 15 分钟从约 30 MB 缓慢涨到此值再进入平台）。
- CPU：每次采样 0.31–0.83% 单核，3 分钟平均约 0.49% 单核（32 逻辑核上约 0.0155% 整机）；运行 23.7 分钟时含启动的累计平均约 0.66% 单核（约 0.021% 整机）。
- 8 个线程 / 349 个句柄；没有子进程，不联网，不写数据。点卡片切白底只换外观，不会多占资源。

**无 PawnIO 温度源**（单文件发布，启动后持续运行 4 分钟）：

- 内存：工作集约 70–71 MB（启动约 60 秒后趋于平稳），私有内存约 25–26 MB。
- CPU：稳态约 0.08–0.16% 单核（32 逻辑核上约 0.003–0.005% 整机）；含启动与 JIT 的 4 分钟累计平均约 0.23% 单核（约 0.007% 整机）。
- 9–12 个线程 / 约 391–402 个句柄。

工作集包含 .NET 运行时共享页，被遮挡时系统会裁剪，切到可见时会回升。启用 PawnIO 后主要额外开销来自 LibreHardwareMonitor 每次读温度时产生的短生命周期托管对象：.NET GC 约十几分钟才回收一次，期间私有内存从约 30 MB 缓慢升至约 44 MB 后进入平台；强制 GC 探针显示存活托管对象约 0.4 MB，GDI / USER 句柄与线程数长期恒定，不存在泄漏。

## 技术细节

- 纯 C# / WinForms（.NET 10）+ GDI+ 自绘，没有 Electron、WebView 或前端运行时。卡片 232×146 逻辑像素（圆角 18），按主屏 DPI 缩放（PerMonitorV2）；每帧画到 32bpp 预乘 ARGB DIB，再经 `UpdateLayeredWindow` 提交，每秒随 1 Hz 采样重绘一次。
- 内存口径：`kernel32!GlobalMemoryStatusEx` 的物理内存总量与可用量（`ullTotalPhys - ullAvailPhys`），即系统报告的已用物理内存。
- 显存口径：用 DXGI 枚举适配器，选专用显存（`DedicatedVideoMemory`）最大的非软件适配器作为总量；占用取 PDH 计数器 `\GPU Adapter Memory(*)\Dedicated Usage` 中按该适配器 LUID 匹配的实例，是系统级专用显存占用，不是单进程占用。
- 温度：LibreHardwareMonitorLib 0.9.6，只启用 CPU 组（不碰主板、控制器、GPU、内存、存储等）。启动时先读注册表卸载项检查 PawnIO 是否安装；只尝试打开已安装的 PawnIO 设备读取 CPU 传感器，不安装或注册驱动。传感器选择：名字含 `Core` 的读数（含 Intel 混合架构的 `P-Core #n` / `E-Core #n`、`CPU Core #n`、派生的 `Core Max` / `Core Average`）中取 10–120°C 内最大值；没有则取 `Package`（优先精确的 `CPU Package`），再没有取其他有效 CPU 温度传感器；排除 `Distance` / `TjMax` 差值传感器。初始化在后台采样线程上完成；未初始化成功时（例如还没装 PawnIO，或启动时会话繁忙导致首次打开失败）会在采样线程上按 2 秒到 30 秒的退避重试，装好 PawnIO 或环境恢复后无需重启即可显示温度。
- 毛玻璃：无边框分层窗口（`WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`），通过 `SetWindowCompositionAttribute`（`ACCENT_ENABLE_BLURBEHIND`）让 DWM 在卡片后面模糊桌面，再叠加半透明着色、顶部高光和细边框。白色模式关闭模糊并改画不透明纯白圆角底（黑字，进度条颜色不变），3 秒后切回；锁屏 / 睡眠时立刻切回。
- 点击 / 拖动：窗口不激活（`WM_MOUSEACTIVATE` 返回 `MA_NOACTIVATE`），没有任务栏按钮，不出现在 Alt+Tab。只认单击的第一下（`Clicks == 1`），右键和双击后几下忽略；按下后移动超过 4 逻辑像素算拖动，松手不触发切白，拖动范围限制在主屏工作区内。
- 层级：默认通过 `HWND_BOTTOM` 与 `WM_WINDOWPOSCHANGING` 保持在其他普通窗口之下、壁纸之上；右键勾选「始终置顶」改成 `HWND_TOPMOST`，取消后回到置底。右键菜单打开期间用低级鼠标钩子，让非激活窗口上的菜单也能被外部点击关闭并吞掉那次点击。
- 屏幕 / 系统事件：贴主屏工作区右上角（16 逻辑像素边距）；处理 `WM_DPICHANGED`、`WM_DISPLAYCHANGE`、`WM_SETTINGCHANGE`（`SPI_SETWORKAREA`）后重新计算缩放并贴回右上角；用 `WTSRegisterSessionNotification` 监听锁屏 / 解锁，用 `WM_POWERBROADCAST` 监听睡眠 / 唤醒；锁屏或睡眠任一状态都暂停 1 Hz 采样，两者都解除后清空历史并立即采样。
- 单实例：命名互斥体 `Local\WinMemoryCPUTempWidget.SingleInstance`；已提权的新实例会枚举同会话同名进程，请旧实例正常退出后接管，避免登录任务启动的高权限实例被低权限实例挡住而只剩 `--°C`。
- 显示：温度只显示 °C（四舍五入到整数）；「GB」其实是 GiB（1024³ 字节）；内存 / 显存已用值保留一位小数，总量是整数 GB 时不带小数；百分比四舍五入到整数。趋势图 60 个样本、每秒 1 点：内存 / 显存纵轴固定 0–100%，温度纵轴动态（窗口宽度至少 25°C，默认 30–40°C，上下各留 1°C 余量）。界面固定深色毛玻璃白字，不随系统深浅色变化。
- 发布版：`PublishSingleFile=true` 把托管程序集打进单个 exe；`IncludeNativeLibrariesForSelfExtract=false` 让 .NET 本机库留在 exe 同目录随目录分发，默认运行时不向 `%TEMP%` 解压任何文件；`PublishTrimmed=false`（LibreHardwareMonitor 依赖反射）。安装脚本把整个发布目录复制到 Program Files 并收紧 ACL。
- 发版：改 `src/WinMemoryCPUTempWidget/WinMemoryCPUTempWidget.csproj` 里的 `<Version>`，跑 `./package.ps1` 会生成 `build/WinMemoryCPUTempWidget-<版本>-win-x64.zip`（里面是 `dist/` 发布目录、`scripts/install.ps1`、`scripts/uninstall.ps1` 和 `install-prebuilt.ps1`），传到 Release 就行。
- CI：仓库带 GitHub Actions（windows-latest runner + .NET 10 SDK），推代码、打 tag 会自动跑 `./test.ps1` 和 `./package.ps1`，构建出的 zip 在 Actions 的 artifact 里也能下。

## 已知限制

- 没有玻璃折射 / 透镜效果：Windows 不向应用暴露桌面合成采样，玻璃模式用 DWM 模糊 + 半透明着色 + 顶部高光近似，只提供毛玻璃观感，不含折射 / 透镜效果。
- 置底不是「壁纸与桌面图标之间」：Windows 的层级限制下，组件是一个不激活的顶层窗口，位于壁纸之上、普通窗口之下；普通窗口（含全屏 / 最大化应用）会盖住它。
- 只有一张卡片，只贴主显示器，不会每屏复制，也不跟鼠标走；不支持多显示器选择，没有设置界面。拖动后的位置不保存（不写配置文件），重启、DPI / 分辨率 / 工作区变化后回到右上角默认位置。
- 显存取 DXGI 专用显存最大的非软件适配器，占用来自 PDH 的 `\GPU Adapter Memory(*)\Dedicated Usage`（按适配器 LUID 匹配）；多 GPU / 混合输出环境可能只反映独显，读不到时只丢显存行（显示 `-- / -- GB`、`--%` 和空趋势线）。
- CPU 温度需要 PawnIO 和管理员权限，且取决于 CPU / 主板传感器支持；读数是核心传感器中的最高值，不一定等于其他工具显示的平均值或封装温度，空闲时不同工具可能有 1–3°C 的差异。读不到时显示 `--°C`（只丢温度，内存和显存照常）。不同 CPU / 主板的传感器命名和可用性未逐一验证。
- 只支持 64 位 x64 的 Windows 10 / 11；ARM64、虚拟机和无头环境不支持或不保证。
- 发布目录而非单个孤立 exe：托管程序集打包在 `WinMemoryCPUTempWidget.exe` 中，.NET 本机库留在同目录并随程序一起分发 / 复制，因此默认运行时不向 `%TEMP%` 解压任何文件（仅当手动以 `IncludeNativeLibrariesForSelfExtract=true` 发布时才会解压）。除此之外不写配置或日志文件。
- 预编译包没有代码签名，从网络下载后首次运行可能被 SmartScreen 拦；介意的话自己看脚本，或者从源码构建。

## 许可

MIT，见 [LICENSE](LICENSE)。第三方组件见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
