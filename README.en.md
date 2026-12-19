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
  <b>Built with</b> C# · WPF · .NET Framework 4.8 &nbsp;|&nbsp; <b>Platform</b> Windows 10 1809+ / 11 · x64 &nbsp;|&nbsp; <b>Size</b> ~1.45 MB single file &nbsp;|&nbsp; <b>Version</b> v2.3.0 &nbsp;|&nbsp; <b>License</b> MIT
</p>

---

> **Modified fork notice**: this repository is a fork of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay) (original author BillChen, MIT) and has changed quite a bit since v2.x. The UI is Simplified Chinese only, and there is no online update check or auto-update. This is **not a release by the original author**, and has no affiliation with or endorsement from them. The upstream project stopped at v1.2.3.1. What follows is the current documentation for this fork; see "Credits" at the end for the full story.

![PerfOverlay control panel and overlay](docs/screenshot.png)

> Rendered by the current build (v2.3.0): the control panel on the left, and the overlay over dark / light backgrounds on the right.

## Features

> **Positioning and usage advice**: this app is meant to be an in-game performance overlay. It is not a desktop monitor; for CPU, memory and temperature readings, Task Manager or a dedicated monitoring tool will serve you better. Other windowed programs are only worth adding to the whitelist temporarily to check frame rates.
>
> **Whitelist mode (on by default, keep it on)**: only programs on the whitelist get captured and shown on the overlay. An empty whitelist means no capture and no overlay. Several games can be listed and captured at once. If you turn the whitelist off, every foreground program gets captured and displayed without distinction, so there is usually no reason to turn it off. See "Process whitelist and capture target" below for how to add programs.

| Item | Default | Notes |
|---|---|---|
| Frame rate | | |
| FPS | **On** | Present rate of the capture target, counted over the last second. Measured at the Present layer; DLSS generated frames do not occupy Present rows, so with frame generation on this is still the **real frame rate** |
| 1% Low | **On** | Average frame rate of the slowest 1% frames in the last 10 seconds, same definition as CapFrameX / MSI Afterburner |
| 生成帧 (generated) | Off | **DLSS Frame Generation only** (tested; FSR / XeSS not supported). Shows the **total presented frame rate (real + generated)**: steady real 60 fps at 2× reads 120. Hidden when it cannot be detected; the tooltip shows the multiplier and the breakdown |
| FT frame time | Off | Median interval between consecutive Presents in the last second, in milliseconds. The slowest 5% are in the tooltip |
| System resources | | |
| CPU | Off | System-wide CPU utilization |
| Memory | Off | System-wide memory utilization; used and total in the tooltip |
| VRAM | Off | Dedicated VRAM usage, same source as Task Manager |
| GPU | Off | Whole-GPU utilization from the busiest engine, works on NVIDIA / AMD / Intel |
| Temperature | | |
| CT | Off | CPU temperature. With the optional PawnIO temperature component installed it reads the die registers (SMN / MSR) first, otherwise it falls back to the ACPI thermal zone |
| GT | Off | GPU temperature from WDDM adapter performance data; no driver or admin rights needed |
| Time | | |
| Time | Off | `HH:mm:ss`, with a "时" prefix by default; renamable and sortable |
| Uptime | **On** | Running time of the current capture target process, read from its PID like Task Manager does, formatted `HH:mm:ss` |

A fresh install turns on only FPS, 1% Low and Uptime. Unchecked metrics do not open counters or hold handles. When a value is unavailable the whole item hides; you will never see `N/A` or `--`.

Display items live in Settings > Display items. Drag to reorder: the left column top-to-bottom, then the right column, is the order on the overlay. Click a name bubble to rename the item on the overlay or restore the default; long names are cut off with an ellipsis.

The overlay is display-only. It is always click-through and ignores mouse input: no dragging, no double-click, no context menu. Position is limited to three presets (top-left, top-center, top-right), all anchored to the top edge. Show/hide and exit are in the tray icon's context menu; the control panel also opens from the tray, by double-clicking the icon or choosing "控制面板" in that menu.

Appearance options: theme (Light / Dark / Follow system, applied instantly), font size (S / M / L), opacity 30–100%, text color (white / yellow / cyan / green / orange / near-black), text outline, refresh interval (0.25 / 0.5 / 1 / 2 s), horizontal or vertical layout, and which monitor to follow on multi-monitor setups.

Behavior options: start with Windows, show tray icon, follow capture target (on by default), enable whitelist (on by default), overlay position, whitelist hotkey, and adding or managing whitelist programs.

Values turn red at temperatures ≥ 80 °C or memory / VRAM usage ≥ 90%, and go back to normal once they drop.

The tray menu holds the control panel, show/hide overlay, the startup toggle and exit. You cannot turn off the tray icon while the overlay is hidden; the two never go off together.

## Process whitelist and capture target

The whitelist is on by default and starts empty. An empty whitelist means no frame capture and no overlay, so configure it first in Settings > Behavior > whitelist programs.

To add a program, click "添加白名单程序", tick the running programs you want and confirm. Programs already on the list are greyed out. To remove or review, click "管理白名单程序"; entries are sorted alphabetically and can be removed one at a time.

To set a hotkey, click "白名单快捷键" and press a key combination that includes Ctrl, Alt or Shift. A bare Win key is not accepted, and Esc cancels. Pressing the hotkey adds or removes the foreground program: if it is not listed it gets added (and the whitelist is enabled if it was off); if it is already listed it gets removed. The result is saved and reported in a tray balloon. If the foreground window is this app or cannot be identified, the hotkey only shows a notice and changes nothing.

Matching is by process name. `game` and `game.exe` are equivalent, case does not matter, and the config accepts commas, semicolons or spaces as separators, including Chinese punctuation.

Several whitelisted programs can run and be captured at the same time, each with its own capture timer. A whitelisted window keeps being captured and timed after it goes to the background. When the foreground program is not on the whitelist, the overlay hides but background capture continues. Frame capture (PresentMon) pauses only when no whitelisted program is running. System metrics (CPU, memory, VRAM, GPU, temperature) are not subject to the whitelist and keep sampling.

"Follow capture target" is on by default. It pins the overlay inside the client area of the window being captured, at top-left, top-center or top-right relative to that client area. It works only while frame capture is ready; without a frame-rate item enabled, without elevation, or with PresentMon not running, the overlay falls back to a screen position. The overlay hides while the target is covered (not in the foreground), minimized, smaller than the overlay, or closed, and comes back when the target does. Opening the settings panel or using the tray does not count as leaving the target.

The "帧数采集" (frame capture) card in the control panel shows the current target and state. If something is off, click "恢复" (recover) to stop the current capture, clean up leftover ETW sessions and start PresentMon again.

## Metric definitions

- **FPS**: presents by the capture target in the last second divided by the actual elapsed time, shown from 4 frames up. When there are several swapchains, only the densest one is counted so no frame is counted twice. Electron / Chromium apps fall back by process name to the GPU subprocess that does the presenting.
- **FT frame time**: median interval between consecutive presents in the same 1-second window. It is the reciprocal of the frame rate (16.7 ms ≈ 60 FPS, 6.9 ms ≈ 144 FPS). Using the median keeps a single hitch from skewing it; the slowest 5% are in the tooltip. This is submission pacing only, not display latency and not input latency.
- **1% Low**: take the slowest 1% of frames by frame time in the last 10 seconds (rounded up, at least one frame), average their frame times and invert the result. Same definition as CapFrameX / MSI Afterburner. Fewer than 100 frames: no value.
- **生成帧 (generated frames)**: the total presented frame rate with DLSS Frame Generation on, equal to the real frame rate times the generation multiplier. The multiplier is the mean of the `PresentId` deltas and may be fractional. Only DLSS Frame Generation has been verified; FSR Frame Generation and XeSS Frame Generation are not supported at all, see "Known limitations".
  - The test setup was XC2 + DLSS 2× + RTX 5080 + PresentMon 2.6.0. In that setup, DLSS generated frames do not show up as separate Present rows in PresentMon's CSV (`FrameType` stays `Application`), so the FPS item keeps showing the real frame rate.
  - Capture uses `--v2_metrics --track_frame_type --write_display_metadata`. The multiplier is inferred from the `PresentId` delta between consecutive real frames: +2 per frame at 2×, +1 with frame generation off, and around +1.1 when the game is in the background under desktop composition. The multiplier is the mean of those deltas, so fractions are allowed: an even multiplier with a few odd deltas mixed in, or a dynamic multiplier landing between integers, is still reported correctly. A value between 1.5 and 6.5 counts as detected, and two consecutive snapshots with close multipliers must agree before the item appears; otherwise the whole item is hidden, never shown as 0.
  - The tooltip gives the multiplier and the breakdown, for example `DLSS 帧生成 2.0×（平均）：总出屏帧率 120 FPS（真实帧 60 + 生成帧 60）`.
- **Uptime**: time since the capture target process started, read from its PID the same way Task Manager does, formatted `HH:mm:ss`. Hours are not taken modulo 24: a day and two hours reads `26:05:09`. The timer keeps running in the background; when the capture target switches, the item shows that process's own uptime.
- **Time**: 24-hour `HH:mm:ss`, with a "时" prefix on the overlay by default. Click the name bubble in settings to rename it or restore the default.
- **VRAM**: `\GPU Adapter Memory(*)\Dedicated Usage` matched to the right adapter by LUID, same as Task Manager. On multi-GPU systems the adapter with the largest physical VRAM is used; there is no per-GPU switching.
- **GPU**: the busiest engine from `\GPU Engine`, the same source Task Manager uses.
- **CT**: when the optional PawnIO temperature component is installed and readable, the app prefers the embedded AMDFamily17 (AMD Zen1–Zen5) or IntelMSR (Intel Core) module and reads the SMN / MSR registers directly. If the component is missing, unreadable, or stuck on a constant value while the other source keeps moving, it falls back to the firmware ACPI thermal zone. ACPI needs no driver and no admin rights, but plenty of boards only report a fixed placeholder. Installing the temperature component is opt-in: the app opens the official signed installer (about 3.3 MB, requires admin consent). The PawnIO driver itself is not distributed here, and skipping the component does not affect other metrics. PawnIO devices are accessible only to SYSTEM and Administrators, so reading them needs admin rights.
- **GT**: WDDM adapter performance data, no driver and no admin needed, works on NVIDIA and AMD alike. NVML is used as a fallback when unavailable.

## Known limitations

- No auto-hide in game and auto-show on exit. Windows offers no public, reliable way to tell whether the foreground app is a game, so this project uses a process whitelist plus follow capture target instead.
- No update check and no auto-update. The app never goes online to look for versions. To upgrade, download the new exe from Releases and replace the old one yourself.
- Simplified Chinese UI only. Language switching and English resources were removed in v2.1; `README.en.md` is documentation only, the app itself stays Chinese.
- Invisible over exclusive fullscreen. The app does not inject into games or hook their rendering, and Windows does not compose overlay windows over exclusive fullscreen. Use borderless or windowed fullscreen instead.
- Detection limits of "生成帧". A 30 fps game doubled to 60 Hz by vsync flips the screen twice per row as well, which looks the same as 2× generation in `PresentId`. With Dynamic Multi Frame Generation the multiplier changes and the app shows the window average with one decimal place; it hides only when the average drops below 1.5 or climbs above 6.5. When the game goes to the background under desktop composition the flip ratio drops to about 1 and the item hides until the game is foreground again. PresentMon capture requires admin rights. When detection fails the item is hidden; no number is made up.
- FSR / XeSS frame generation is not supported. Only DLSS Frame Generation has been measured; if FSR FG or XeSS XeFG report generated frames as separate Present rows, the `PresentId` delta between rows is around 1, so "生成帧" will not detect anything and will hide rather than show a wrong value. Supporting them would need separate testing.
- Unavailable values hide the whole item. If a metric has no value for the moment (capture not ready, temperature unreadable, no whitelisted program running, etc.), the label and value both disappear and come back once there is data. When the width changes, the top-left / top-center / top-right presets keep their anchor, with top-center staying centered. Frame-rate items hiding while the foreground app is not presenting is expected, not a capture failure.
- Anti-cheat or security software may block ETW and make frame metrics unavailable. The UI states "采集被拦截" (capture blocked); it clears after the game exits, or click "恢复" in the panel to rebuild capture.
- Display-only overlay: no mouse interaction, always click-through. Position is fixed to top-left / top-center / top-right and anchored to the top edge; it cannot be placed in the taskbar area. Old configs with a custom position are migrated on upgrade to the nearest preset, defaulting to top-right. The control panel opens from the tray only.
- FT is frame interval, not display latency. Render queueing, composition, scan-out and panel response are not included, so do not use it as input latency or end-to-end latency.
- Reading CT needs admin. PawnIO devices are accessible only to SYSTEM and Administrators; if elevation is declined, CT is unavailable and hidden while other metrics are unaffected.
- ACPI placeholders. A constant reading is treated as a dead value and the app switches to the other source. When ACPI is the only readable source and its value never moves, a warning icon appears next to CT: it means the number is not trustworthy, not that a driver is missing.
- Multi-monitor. You can pick which monitor to follow; if that monitor is unplugged, the overlay falls back to the primary one.
- Compatibility. PerMonitorV2 DPI aware, so anchor position and font size stay the same at 125% / 150% scaling. On multi-monitor setups it uses the chosen monitor's work area and avoids the taskbar. Portable: it writes nothing to system folders and installs no service (except the optional PawnIO temperature component).

## Download and usage

1. Download `PerfOverlay-2.3.0.exe` from [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest).
2. Run it. On first launch it asks once for administrator rights, which frame capture needs. If you decline, the app still runs, but FPS, 1% Low, FT and generated frames cannot open ETW sessions and stay hidden. CPU, memory, VRAM, GPU, GT and ACPI-based CT (when readable) still work.
3. Double-click the tray icon, or right-click it and choose "控制面板", to open the settings panel.
4. The whitelist is on by default and empty. Go to Behavior > whitelist programs, click "添加白名单程序", tick the program you want the overlay for and confirm. Nothing is captured or displayed until you do.
5. The overlay starts at the top-right preset; change it under Behavior > overlay position. Hide, show and exit are all in the tray context menu.

Config lives in `%APPDATA%\PerfOverlay\settings.json`; the capture binary and embedded components are unpacked to `%LOCALAPPDATA%\PerfOverlay\bin\<version>\`. A `tools\PresentMon.exe` next to the exe takes priority. To uninstall, delete those two folders and the exe.

Frame metrics rely on ETW DXGI events and need administrator rights, or an account in the local **Performance Log Users** group. The PawnIO temperature component needs admin as well. Beyond the system-provided .NET Framework 4.8 there are no runtime dependencies.

## Changelog

Release notes for each version are in [Releases](https://github.com/Minerva2024/PerfOverlay/releases); they cover every release of this fork.

## Third-party components

| Component | Version | License | Purpose |
|---|---|---|---|
| [PresentMon](https://github.com/GameTechDev/PresentMon) | 2.6.0 | MIT (Intel Corporation) | Reads GPU present events for FPS, 1% Low, FT and generated frames |
| [PawnIO module AMDFamily17](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | Reads AMD SMN registers for CPU temperature (optional) |
| [PawnIO module IntelMSR](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | Reads Intel MSR registers for CPU temperature (optional) |

All three are embedded in the exe as resources. Full copyright and license texts are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and `LICENSES/`. The PawnIO driver itself is not distributed here; it is fetched from upstream only when the user clicks install. Apart from these, only WPF, Windows Forms and System.Drawing from .NET Framework are used, with no third-party NuGet runtime dependencies.

## Credits

This repository (<https://github.com/Minerva2024/PerfOverlay>) is a modified version of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay). It is forked from the original author BillChen's v1.2.3.1 (MIT, © 2026 BillChen), with heavy changes since v2.x: a Chinese-only UI, a display-only overlay, a process whitelist, follow capture target, no online update, generated-frame display, and more. It is not a release by the original author and has no affiliation with or endorsement from them. The original copyright and license notice is kept in [LICENSE](LICENSE). The screenshots in this README were rendered by this build with `--shot`.

## License

[MIT](LICENSE) © 2026 BillChen (original work) · © 2026 Minerva (modifications). Release notes live in [Releases](https://github.com/Minerva2024/PerfOverlay/releases).
