<p align="center">
  <img src="docs/logo.png" width="96" height="96" alt="PerfOverlay">
</p>

<h1 align="center">PerfOverlay · 性能浮窗</h1>

<p align="center">
  只在你白名单里的游戏窗口上出现的一行读数。透明、无边框、恒定点击穿透。
</p>

<p align="center">
  <b>简体中文</b> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <b>开发语言</b> C# · WPF · .NET Framework 4.8 &nbsp;|&nbsp; <b>平台</b> Windows 10 1809+ / 11 · x64 &nbsp;|&nbsp; <b>体积</b> 单文件约 1.5 MB &nbsp;|&nbsp; <b>版本</b> v2.5.1 &nbsp;|&nbsp; <b>许可</b> MIT
</p>

---

> **修改版说明**：本仓库是基于 [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay)（原作者 BillChen，MIT）v1.2.3.1 修改而来的独立仓库，从 v2.x 起改动较大：界面只保留简体中文，不带联网检查更新，也没有自动更新。这里不是原作者发布的版本，与原作者没有隶属或背书关系。详细来源见文末「来源与致谢」。

![PerfOverlay 控制面板与浮窗](docs/screenshot.png)

> 当前版本（v2.5.1）的实机渲染图：左边是控制面板，右上和右下分别是深色、浅色背景上的浮窗。

## 功能一览

> **定位与使用建议**：这个程序只做游戏内性能浮窗，不建议拿它当桌面常驻监控；系统资源监控用任务管理器或专门的工具更合适。其它窗口程序最多临时加进白名单看看帧数。
>
> **白名单模式（默认开启，建议保持开启）**：只有白名单里的程序会被采集并显示浮窗，名单为空时什么都不采、也不显示。多个游戏可以同时加入、同时采集；关掉后所有前台程序都会被无差别采集并显示，所以一般不需要关。添加方法见 [进程白名单与采集目标](docs/zh/whitelist.md)。

| 分组 / 显示项 | 默认 | 说明 |
|---|---|---|
| **帧数** | | |
| 真实帧 | **开** | 采集目标真实渲染的帧率，按最近 1 秒统计，不含生成帧。开了帧生成后，这里显示的仍是游戏实际渲染的帧率 |
| 1% Low | **开** | 最近 10 秒里最慢 1% 帧的平均帧率，口径与 CapFrameX / MSI Afterburner 相同 |
| FPS | 关 | 帧生成开启后的总出屏帧率（真实帧 × 生成倍率），真实 60 帧开 2× 显示 120。DLSS、XeSS、FSR 的帧生成都支持，识别不出时整项隐藏 |
| 帧时 | 关 | 最近 1 秒内相邻两次 Present 间隔的中位数，单位毫秒。悬停可看最慢 5% 帧 |
| **CPU** | | |
| CPU使用率 | 关 | 整机 CPU 利用率 |
| 内存使用率 | 关 | 整机内存利用率，悬停可看已用和总量 |
| CPU温度 | 关 | CPU 温度。装了可选的 PawnIO 温度组件时优先读 die 寄存器（SMN / MSR），否则退回 ACPI 热区 |
| CPU功耗 | 关 | CPU 封装实时功耗（W）。优先读 Windows 11 自带的能耗计量接口，Intel / AMD 都支持，免驱动免管理员；Windows 10 或读不到时回退到 PawnIO（仅 Intel），仍读不到就隐藏 |
| **GPU** | | |
| GPU使用率 | 关 | 整卡利用率，取最忙的引擎，NVIDIA / AMD / Intel 通用 |
| 显存使用率 | 关 | 独占显存占用，与任务管理器同源 |
| GPU温度 | 关 | GPU 温度，读 WDDM 适配器性能数据，免驱动、免管理员 |
| GPU功耗 | 关 | GPU 板卡实时功耗（W）。NVIDIA 走 NVML，AMD 走驱动自带的 ADL，都免管理员；Intel 显卡或读不到时隐藏 |
| **其他** | | |
| 当前时间 | 关 | `时:分:秒`，默认前缀「当前时间」，可改名，也参与排序 |
| 运行时长 | **开** | 当前采集目标进程的运行时长，按 PID 读取启动时刻，口径同任务管理器，格式 `时:分:秒` |

首次启动只打开真实帧、1% Low 和运行时长三项，其余默认关闭；没勾选的指标不会打开计数器，也不占用句柄。某个值暂时读不到时，整项隐藏，不会出现 `N/A` 或 `--`。

浮窗分帧数、CPU、GPU、其他四组显示，组名默认就是这四个；横排时组与组之间用竖线隔开，竖排时组名单独占一行；某组一项都没勾选时，整组连同组名一起隐藏。

显示项的改名、分组、排序、眼睛开关，以及外观、位置和托盘等设置，见 [设置面板与浮窗行为](docs/zh/settings.md)。

## 快速上手

1. 到 [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest) 下载 `PerfOverlay-2.5.1.exe`，双击运行；首次启动会请求一次管理员权限用于采集帧数，拒绝提权也能运行，但帧率类指标不可用。
2. 白名单默认开启且为空。双击托盘图标打开控制面板，到「行为 → 白名单程序」点「添加白名单程序」，勾选要显示浮窗的程序并确认，浮窗才会出现。
3. 浮窗默认停在右上档，位置、外观和显示项都在设置面板里改；显示/隐藏浮窗和退出在托盘右键菜单里。

权限要求、配置路径与卸载方法见 [使用、权限与卸载](docs/zh/usage.md)。

## 文档

| 文档 | 内容 |
|---|---|
| [使用、权限与卸载](docs/zh/usage.md) | 下载与首次运行、管理员权限、配置与缓存路径、卸载 |
| [设置面板与浮窗行为](docs/zh/settings.md) | 显示项管理、改名与排序、眼睛开关、外观选项、颜色阈值、托盘菜单 |
| [进程白名单与采集目标](docs/zh/whitelist.md) | 白名单添加与管理、白名单快捷键、多程序采集、跟随采集目标 |
| [指标解释](docs/zh/metrics.md) | 真实帧、1% Low、帧时、FPS、温度与功耗等指标的计算口径 |
| [已知限制](docs/zh/limitations.md) | 独占全屏、垂直同步、采集权限、ETW 拦截、多显示器等 |
| [更新记录](https://github.com/Minerva2024/PerfOverlay/releases) | 各版本发行说明 |
| [开源组件](THIRD-PARTY-NOTICES.md) | 第三方组件版权与许可全文 |

英文文档见 [docs/en/](docs/en/)。

## 开源组件

| 组件 | 版本 | 许可 | 用途 |
|---|---|---|---|
| [PresentMon](https://github.com/GameTechDev/PresentMon) | 2.6.0 | MIT（Intel Corporation） | 读取 GPU 呈现事件，计算真实帧、1% Low、帧时与 FPS |
| [PawnIO 模块 AMDFamily17](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | 读 AMD SMN 寄存器取 CPU 温度（可选） |
| [PawnIO 模块 IntelMSR](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | 读 Intel MSR 寄存器取 CPU 温度，以及 Windows 10 上的回退 CPU 功耗（可选） |

三个组件都以嵌入资源的形式打包进 exe，版权和许可全文见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 和 `LICENSES/`。PawnIO 驱动本体不由本项目分发，只在用户点「下载并安装」后从官方获取。CPU 功耗在 Windows 11 上走系统自带的能耗计量接口，AMD 显卡功耗走 AMD 驱动自带的 `atiadlxx.dll`，都不额外引入组件。AMD 功耗、EMI 和 DLSS 帧生成的读取思路分别参考了 LibreHardwareMonitor、Joular Core 和 GeraFPS Overlay，均为独立重写，没有复制代码，致谢与来源写在 THIRD-PARTY-NOTICES.md 里。除此之外只用到 .NET Framework 自带的 WPF、Windows Forms 和 System.Drawing，没有第三方 NuGet 运行时依赖。

## 来源与致谢

本仓库（<https://github.com/Minerva2024/PerfOverlay>）是基于 [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay) 的修改版，以原作者 BillChen 的 v1.2.3.1（MIT，© 2026 BillChen）为基础修改并独立维护。v2.x 起界面只留简体中文，浮窗改成纯展示，加入了进程白名单和跟随采集目标，去掉了联网更新，后来又加了生成帧显示、功耗读数和分组显示。这里不是原作者发布的版本，与原作者没有隶属或背书关系，原版权与许可声明保留在 [LICENSE](LICENSE) 里。README 里的截图都由本版本实机渲染，用 `--shot` 生成。

## 许可

[MIT](LICENSE) © 2026 BillChen（原作）· © 2026 Minerva（修改）· 更新记录见 [Releases](https://github.com/Minerva2024/PerfOverlay/releases)
