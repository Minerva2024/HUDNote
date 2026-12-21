<p align="center">
  <img src="docs/logo.png" width="96" height="96" alt="PerfOverlay">
</p>

<h1 align="center">PerfOverlay · Performance Overlay</h1>

<p align="center">
  One line of readings, shown only over the game windows on your whitelist. Transparent, borderless, always click-through.
</p>

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b>
</p>

<p align="center">
  <b>Built with</b> C# · WPF · .NET Framework 4.8 &nbsp;|&nbsp; <b>Platform</b> Windows 10 1809+ / 11 · x64 &nbsp;|&nbsp; <b>Size</b> ~1.5 MB single file &nbsp;|&nbsp; <b>Version</b> v2.5.1 &nbsp;|&nbsp; <b>License</b> MIT
</p>

---

> **Modified version notice**: this repository is a standalone, modified version of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay) (original author BillChen, MIT) based on v1.2.3.1, and has changed quite a bit since v2.x: the UI is Simplified Chinese only, and there is no online update check or auto-update. This is **not a release by the original author**, and has no affiliation with or endorsement from them. See "Credits" at the end for the full story.

![PerfOverlay control panel and overlay](docs/screenshot.png)

> Rendered by the current build (v2.5.1): the control panel on the left, and the overlay over dark / light backgrounds on the right.

## Features

> **Positioning and usage advice**: this app is meant to be an in-game performance overlay. It is not a desktop monitor; for system-wide CPU, memory and temperature readings, Task Manager or a dedicated monitoring tool will serve you better. Other windowed programs are only worth adding to the whitelist temporarily to check frame rates.
>
> **Whitelist mode (on by default, keep it on)**: only programs on the whitelist get captured and shown on the overlay. An empty whitelist means no capture and no overlay. Several games can be listed and captured at once. If you turn the whitelist off, every foreground program gets captured and displayed without distinction, so there is usually no reason to turn it off. See [Process whitelist and capture target](docs/en/whitelist.md) for how to add programs.

| Group / item | Default | Notes |
|---|---|---|
| **Frame rate** | | |
| 真实帧 (real frames) | **On** | Frames the target actually renders, counted over the last second. Generated frames are not included, so with frame generation on this is still the real frame rate |
| 1% Low | **On** | Average frame rate of the slowest 1% frames in the last 10 seconds, same definition as CapFrameX / MSI Afterburner |
| FPS | Off | Total presented frame rate with frame generation on (real frames × generation multiplier): steady real 60 fps at 2× reads 120. DLSS, XeSS and FSR frame generation are supported. Hidden when it cannot be detected |
| 帧时 (frame time) | Off | Median interval between consecutive Presents in the last second, in milliseconds. The slowest 5% are in the tooltip |
| **CPU** | | |
| CPU使用率 (CPU usage) | Off | System-wide CPU utilization |
| 内存使用率 (memory usage) | Off | System-wide memory utilization; used and total in the tooltip |
| CPU温度 (CPU temp) | Off | CPU temperature. With the optional PawnIO temperature component installed it reads the die registers (SMN / MSR) first, otherwise it falls back to the ACPI thermal zone |
| CPU功耗 (CPU power) | Off | Real-time CPU package power (W). On Windows 11 it uses the built-in energy meter, which works on Intel and AMD without a driver or admin rights. Windows 10 falls back to PawnIO (Intel only); hidden when neither can read it |
| **GPU** | | |
| GPU使用率 (GPU usage) | Off | Whole-GPU utilization from the busiest engine, works on NVIDIA / AMD / Intel |
| 显存使用率 (VRAM usage) | Off | Dedicated VRAM usage, same source as Task Manager |
| GPU温度 (GPU temp) | Off | GPU temperature from WDDM adapter performance data; no driver or admin rights needed |
| GPU功耗 (GPU power) | Off | Real-time GPU board power (W). NVIDIA uses NVML, AMD uses the driver's ADL; neither needs admin rights. Hidden on Intel cards or when unreadable |
| **Other** | | |
| 当前时间 (time) | Off | `HH:mm:ss`, with a "当前时间" prefix by default; renamable and sortable |
| 运行时长 (uptime) | **On** | Running time of the current capture target process, read from its PID like Task Manager does, formatted `HH:mm:ss` |

A fresh install turns on only 真实帧, 1% Low and 运行时长; unchecked metrics do not open counters or hold handles. When a value is unavailable the whole item hides; you will never see `N/A` or `--`.

The overlay is split into four groups: Frame rate, CPU, GPU and Other, with those names shown by default. In horizontal layout a vertical bar separates the groups; in vertical layout each group title gets its own row. If a group has no checked item, the whole group hides along with its title.

For renaming, grouping, reordering, the eye toggles, appearance, position and tray options, see [Settings and overlay behavior](docs/en/settings.md).

## Quick start

1. Download `PerfOverlay-2.5.1.exe` from [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest) and run it; on first launch it asks once for administrator rights, which frame capture needs. If you decline, the app still runs, but frame-rate items are unavailable.
2. The whitelist is on by default and empty. Double-click the tray icon to open the control panel, go to Behavior > whitelist programs, click "添加白名单程序", tick the program you want the overlay for and confirm. The overlay appears only after that.
3. The overlay starts at the top-right preset. Position, appearance and display items are set in the settings panel; show/hide and exit are in the tray context menu.

Permissions, config paths and uninstall steps: [Usage, permissions and uninstall](docs/en/usage.md).

## Documentation

| Document | Contents |
|---|---|
| [Usage, permissions and uninstall](docs/en/usage.md) | First run, admin rights, config and cache paths, uninstall |
| [Settings and overlay behavior](docs/en/settings.md) | Display items, renaming and ordering, eye toggles, appearance, color thresholds, tray menu |
| [Process whitelist and capture target](docs/en/whitelist.md) | Adding and managing whitelist programs, whitelist hotkey, concurrent capture, follow capture target |
| [Metric definitions](docs/en/metrics.md) | How 真实帧, 1% Low, 帧时, FPS, temperatures and power readings are calculated |
| [Known limitations](docs/en/limitations.md) | Exclusive fullscreen, vsync, capture rights, ETW blocking, multi-monitor and more |
| [Changelog](https://github.com/Minerva2024/PerfOverlay/releases) | Release notes for every version |
| [Third-party notices](THIRD-PARTY-NOTICES.md) | Full copyright and license texts of bundled components |

Chinese docs live in [docs/zh/](docs/zh/).

## Third-party components

| Component | Version | License | Purpose |
|---|---|---|---|
| [PresentMon](https://github.com/GameTechDev/PresentMon) | 2.6.0 | MIT (Intel Corporation) | Reads GPU present events for 真实帧, 1% Low, 帧时 and FPS |
| [PawnIO module AMDFamily17](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | Reads AMD SMN registers for CPU temperature (optional) |
| [PawnIO module IntelMSR](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | Reads Intel MSR registers for CPU temperature, and for fallback CPU power on Windows 10 (optional) |

All three are embedded in the exe as resources. Full copyright and license texts are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and `LICENSES/`. The PawnIO driver itself is not distributed here; it is fetched from upstream only when the user clicks install. On Windows 11, CPU power uses the system's built-in energy meter, and AMD GPU power uses the driver's own `atiadlxx.dll`; neither adds a component. The approach for AMD power, the energy meter and DLSS frame-generation detection comes from LibreHardwareMonitor, Joular Core and GeraFPS Overlay respectively; all are independent rewrites with no copied code, credited in THIRD-PARTY-NOTICES.md. Apart from these, only WPF, Windows Forms and System.Drawing from .NET Framework are used, with no third-party NuGet runtime dependencies.

## Credits

This repository (<https://github.com/Minerva2024/PerfOverlay>) is a modified version of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay), derived from the original author BillChen's v1.2.3.1 (MIT, © 2026 BillChen) and maintained independently. Since v2.x it has changed quite a bit: the UI is Chinese-only, the overlay is display-only, and it adds a process whitelist, follow capture target, generated-frame display, power readings and grouped display, while dropping the online update. It is not a release by the original author and has no affiliation with or endorsement from them. The original copyright and license notice is kept in [LICENSE](LICENSE). The screenshots in this README were rendered by this build with `--shot`.

## License

[MIT](LICENSE) © 2026 BillChen (original work) · © 2026 Minerva (modifications). Release notes live in [Releases](https://github.com/Minerva2024/PerfOverlay/releases).
