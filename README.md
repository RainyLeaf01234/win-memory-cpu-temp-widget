# WinMemoryCPUTempWidget

[English](README.en.md)

Windows 桌面小组件：实时监控 **内存、显存、CPU 温度**，目标是低占用、简洁、好看。

![玻璃模式](docs/preview-glass.png) ![白色模式](docs/preview-white.png)

## 特性

- **232×146 圆角卡片**：半透明毛玻璃（Windows 11 DWM 模糊 + 每像素 Alpha 分层窗口），
  点击卡片切换 3 秒白色模式（仅单击触发，双击不会来回切换）。
- **三行指标 + 进度条 + 60 秒迷你趋势图**：内存（已用 / 总量 GB、百分比）、显存、CPU 温度 °C。
  1 Hz 采样，趋势图自动缩放（温度默认 30–40 °C 动态窗口）。
- **高负载变色**：内存/显存占用 > 85%、CPU 温度 ≥ 80 °C 时对应进度条与趋势线变红
  （内存/显存行还包括百分比）。
- **可拖动、默认置底**：主显示器右上角、16 逻辑像素边距；可按住左键拖到主屏工作区内任意位置
  （右键“重新贴靠右上角”复位）。默认位于桌面壁纸与普通窗口之间，
  点击桌面不会把它盖住，普通窗口会正常盖在它上面。
- **不打扰**：不抢焦点、无任务栏按钮、不出现在 Alt+Tab；右键菜单提供 `始终置顶`、
  `重新贴靠右上角`、`退出`。
- **系统事件**：锁屏 / 睡眠自动暂停采样，解锁 / 唤醒后清空历史并立即采样；自适应 DPI 缩放、
  分辨率与任务栏工作区变化（变化时自动缩放并重新贴靠主屏右上角）。
- **中英文界面**：跟随系统 UI 语言（`zh` / `zh-Hans*` / `zh-CN*` / `zh-SG*` 显示中文，其余英文）。
- **单进程、纯本地**：不联网、不写配置或日志文件；单实例运行。

## 快速开始

直接运行发布好的自包含程序（无需安装 .NET；请保留整个 `dist` 目录，
可执行文件旁边的本机库与 `licenses/` 是运行与许可所需）：

```powershell
.\dist\WinMemoryCPUTempWidget.exe
```

可选启动参数：

| 参数 | 作用 |
| --- | --- |
| `--topmost` | 以"始终置顶"状态启动（默认置底） |
| `--white` | 以白色模式启动（3 秒后自动回到玻璃模式） |
| `--dump` | 采样一次并打印内存/显存/温度及诊断信息后退出，例如 `.\dist\WinMemoryCPUTempWidget.exe --dump > dump.txt; Get-Content dump.txt` |

### 交互

- **左键单击卡片**：切换白色模式，3 秒后自动恢复玻璃模式（双击不会来回切换）。
- **左键按住拖动卡片**：在主显示器工作区内移动组件（不会误触发白色模式）。
- **右键单击卡片**：打开菜单（点击菜单外任意位置会关闭菜单并吞掉那次点击）。
  - `始终置顶`：勾选后位于所有普通窗口之上；取消后回到稳定置底。
  - `重新贴靠右上角`：把组件移回主屏右上角（拖动后用它复位）。
  - `退出`：退出程序。

## CPU 温度：PawnIO 与管理员权限

内存与显存无需任何额外权限；**CPU 温度** 依赖
[LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
和它的内核驱动 [PawnIO](https://pawnio.eu/)：

1. 从 PawnIO 官网 <https://pawnio.eu/> 下载官方安装包 `PawnIO_setup.exe`。安装器**不带参数
   时只会打印用法而不会安装**，请在管理员 PowerShell 中执行标准签名版安装（不要加
   `-unrestricted`）：

   ```powershell
   .\PawnIO_setup.exe -install
   ```

   需要管理员同意与 UAC。本应用**不会**自动下载或安装任何驱动。
2. 以**管理员身份**运行本应用（PawnIO 设备需要提升后的进程才能打开），
   或使用下面的计划任务脚本以最高权限登录自启。

未安装 PawnIO 或未提权时，内存/显存照常显示，CPU 温度显示 `--°C`，不会弹窗或报错。
可用下面的命令查看诊断原因：

```powershell
.\dist\WinMemoryCPUTempWidget.exe --dump > dump.txt; Get-Content dump.txt
```

## 开机自启（可选，需要管理员权限）

脚本只安装程序并注册一个"登录时以最高权限运行"的计划任务（任务名 `WinMemoryCPUTempWidget`），
**不会**安装 PawnIO 或修改其他系统设置。在"以管理员身份运行"的 PowerShell 中执行：

```powershell
# 发布目录复制到 %ProgramFiles%\WinMemoryCPUTempWidget 并注册登录自启任务（默认源：dist\WinMemoryCPUTempWidget.exe）
powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1 -StartNow

# 移除任务；加 -RemoveFiles 同时删除安装目录
powershell -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1 -RemoveFiles
```

由于计划任务以最高权限运行，`install.ps1` 会把整个发布目录复制到
`%ProgramFiles%\WinMemoryCPUTempWidget`，并用 `icacls` 将其权限收紧为：SYSTEM 与 Administrators
完全控制、Users 只读执行（普通权限进程无法替换程序），任务指向安装目录而不是可写的
仓库目录。发布版不再把 .NET 本机库自解压到用户可写的 `%TEMP%\.net`。

- 更新版本：重新发布后再次运行 `install.ps1` 即可；若已安装的组件正在运行，请先从右键菜单
  退出（脚本也会检测并提示）。
- `-ExePath <路径>` 指定其他发布位置的可执行文件所在目录；`-TaskName <名称>` 自定义任务名
  （`uninstall.ps1` 同样支持 `-TaskName`，两者均拒绝通配符）；`-StartNow` 表示注册后立即启动。
- 若已有手动启动的低权限实例，登录任务/`-StartNow` 启动的高权限实例会请求它正常退出后接管，
  避免停留在无 CPU 温度的 `--°C` 实例。
- 任务以**运行该脚本的已提升账户**注册：请用需要自启的那个用户账户提权执行；
  若改用其他管理员账户提权，任务会注册给那个管理员账户而不是当前登录用户。

## 已知限制与设计取舍

- **没有玻璃折射/透镜效果**：Windows 不向应用暴露桌面合成采样，玻璃模式使用 DWM 模糊 +
  半透明着色 + 顶部高光近似，仅提供毛玻璃观感，不含折射/透镜效果。
- **置底不是"壁纸与桌面图标之间"**：Windows 的层级限制下，小组件是一个不激活的顶层窗口，
  位于壁纸之上、普通窗口之下；点击桌面不会遮挡它，但普通窗口会盖住它。
- **仅主显示器**：支持在主显示器工作区内拖动，但不支持多显示器选择、设置界面；
  重启、DPI/分辨率/工作区变化后回到右上角默认位置（保持极简范围）。
- **CPU 温度需要 PawnIO + 管理员权限**，且取决于 CPU/主板传感器支持；无数据时显示 `--°C`。
- **显存**取 DXGI 专用显存最大的非软件适配器，占用来自 PDH 计数器
  `\GPU Adapter Memory(*)\Dedicated Usage`（按适配器 LUID 匹配）；多 GPU / 混合输出环境可能只反映独显。
- 仅支持 64 位 Windows 10 / 11。
- **发布目录而非单个孤立 exe**：托管程序集打包在 `WinMemoryCPUTempWidget.exe` 中，.NET 本机库留在同目录
  并随程序一起分发/复制，因此默认运行时不向 `%TEMP%` 解压任何文件（仅当手动以
  `IncludeNativeLibrariesForSelfExtract=true` 发布时才会解压）。除此之外应用不写配置或日志文件。

## 构建、测试与发布

需要 .NET 10 SDK（x64）。

```powershell
dotnet build .\WinMemoryCPUTempWidget.slnx -c Release
dotnet test .\tests\WinMemoryCPUTempWidget.Tests\WinMemoryCPUTempWidget.Tests.csproj

# 自包含发布（不使用裁剪：LibreHardwareMonitor 依赖反射；本机库留在 exe 同目录，不自解压到 %TEMP%）
dotnet publish .\src\WinMemoryCPUTempWidget\WinMemoryCPUTempWidget.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false `
  -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=None -p:DebugSymbols=false `
  -o .\dist
```

`dist` 目录包含 `WinMemoryCPUTempWidget.exe`、一组 .NET 本机库、`THIRD-PARTY-NOTICES.md` 与 `licenses/`；
分发或运行前请保持这些文件在同一目录。更新已安装的自启版本时，先退出运行中的组件，再重新
发布并运行 `scripts\install.ps1`。

## 性能实测

环境：Windows 11 (26300)、2560×1600 @ 150%、i9-14900HX、RTX 5060 Laptop。

**无 PawnIO 温度源**（单文件发布，启动后持续运行 4 分钟）：

| 指标 | 数值 |
| --- | --- |
| 工作集（Working Set） | 约 70–71 MB（启动约 60 秒后趋于平稳） |
| 私有内存（Private Bytes） | 约 25–26 MB |
| CPU（稳态） | 约 0.08–0.16% 单核（32 逻辑核上约 0.003–0.005% 整机占用） |
| CPU（含启动与 JIT 的 4 分钟累计平均） | 约 0.23% 单核（约 0.007% 整机占用） |
| 常驻线程 / 句柄 | 9–12 / 约 391–402 |

**启用 PawnIO 2.2.0 读取 CPU 温度**（管理员权限，进程运行至 24–27 分钟时连续采样 3 分钟，
采样时窗口位于桌面底部/被遮挡）：

| 指标 | 数值 |
| --- | --- |
| 工作集（Working Set） | 约 11–20 MB（被遮挡/裁剪后的稳态；启动初期约 40–67 MB） |
| 私有内存（Private Bytes） | 约 44.2–44.4 MB（稳定平台；启动后前约 15 分钟会缓慢涨到此值再进入平台） |
| CPU（稳态区间） | 每次采样 0.31–0.83% 单核，3 分钟平均约 0.49% 单核（32 逻辑核上约 0.0155% 整机） |
| CPU（含启动累计平均） | 运行 23.7 分钟时累计约 0.66% 单核（约 0.021% 整机占用） |
| 常驻线程 / 句柄 | 8 / 349 |

工作集包含 .NET 运行时共享页；被遮挡时系统会裁剪工作集，切到可见时会回升。启用 PawnIO 后
主要额外开销来自 LibreHardwareMonitor 每次读取 CPU 温度时产生的短生命周期托管对象：.NET GC
约十几分钟才回收一次，期间私有内存会从约 30 MB 缓慢升至约 44 MB 后进入平台；强制 GC 探针
显示存活托管对象仅约 0.4 MB，GDI/USER 句柄与线程数长期恒定，不存在泄漏。

## 项目结构

```
WinMemoryCPUTempWidget/
├─ src/WinMemoryCPUTempWidget/
│  ├─ Program.cs              # 入口、单实例、--dump / --topmost / --white
│  ├─ WidgetForm.cs           # 分层窗口、置底/置顶、右键菜单、DPI/会话/电源事件
│  ├─ LayeredSurface.cs       # 32bpp DIB + UpdateLayeredWindow 呈现
│  ├─ MetricsEngine.cs        # 1 Hz 采样线程与暂停/恢复
│  ├─ Metrics/                # 数据模型、环形缓冲、格式化、阈值、趋势线几何、语言
│  ├─ Rendering/              # GDI+ 卡片渲染、矢量图标、布局与配色
│  ├─ Sampling/               # 内存、显存（DXGI+PDH）、CPU 温度（LHM+PawnIO）
│  └─ Native/                 # Win32 P/Invoke 与结构体
├─ tests/WinMemoryCPUTempWidget.Tests/  # xUnit 测试（274 项）
├─ scripts/                   # 登录自启计划任务安装/卸载脚本
├─ licenses/                  # MIT / Apache-2.0 / MPL-2.0 许可全文
├─ docs/                      # 预览图
└─ THIRD-PARTY-NOTICES.md     # 第三方组件许可说明
```

## 第三方与致谢

见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。界面的布局与交互设计参考了一个同样采用
MIT 许可的开源桌面小组件项目；本项目使用 C# / WinForms 独立重新实现，未复制其源代码。

## 许可

MIT，见 [LICENSE](LICENSE)。
