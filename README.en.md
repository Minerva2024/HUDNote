<p align="center">
  <img src="docs/logo.png" width="96" height="96" alt="PerfOverlay">
</p>

<h1 align="center">PerfOverlay · Performance Overlay</h1>

<p align="center">
  One line of readings, always on your desktop. Transparent, borderless, click-through.
</p>

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b>
</p>

<p align="center">
  <b>Built with</b> C# · WPF · .NET Framework 4.8 &nbsp;|&nbsp; <b>Platform</b> Windows 10 1809+ / 11 · x64 &nbsp;|&nbsp; <b>Size</b> ~1.45 MB single file &nbsp;|&nbsp; <b>Version</b> v2.3.0 &nbsp;|&nbsp; <b>License</b> MIT
</p>

---

> **Modified fork notice**: this repository is a fork of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay) (original author BillChen, MIT) and has been heavily changed since v2.x. It is **not the original author's official release** and is not affiliated with or endorsed by the original author. The upstream project stopped at v1.2.3.1. **The application UI is Simplified Chinese only**; this file is an English translation of the documentation.

![PerfOverlay control panel and overlay](docs/screenshot.png)

> Rendered by the current build (v2.3.0): control panel on the left, overlay examples on dark / light backgrounds on the right.

## Features

| Item | Default | Notes |
|---|---|---|
| FPS | **On** | Present rate of the capture target (1-second window). Measured at the Present layer; DLSS generated frames do not occupy Present rows, so this stays the **real frame rate** even with frame generation on |
| 1% Low | **On** | Average frame rate of the slowest 1% frames in the last 10 seconds (CapFrameX / MSI Afterburner definition) |
| FT frame time | Off | Median interval between consecutive Presents (1-second window), ms; slowest 5% in tooltip |
| CPU | Off | System-wide CPU utilization |
| Memory | Off | System-wide memory utilization; used / total in tooltip |
| VRAM | Off | Dedicated VRAM usage, same source as Task Manager |
| GPU | Off | Whole-GPU utilization (busiest engine), NVIDIA / AMD / Intel |
| CT | Off | CPU temperature: PawnIO register route when the optional temperature component is installed, otherwise ACPI thermal zone |
| GT | Off | GPU temperature: WDDM adapter performance data, no driver / no admin needed |
| Time | Off | `HH:mm:ss`, default prefix "时", renamable and sortable |
| Uptime | **On** | Running time of the current capture target process (by PID, Task Manager definition), `HH:mm:ss` |
| 生成帧 (generated) | Off | **Total presented frame rate (real + generated)** when DLSS Frame Generation is on: steady real 60 fps at 2x shows 120. Hidden when it cannot be detected; tooltip breaks down multiplier, real and generated rates |

A fresh install enables only **FPS, 1% Low and Uptime**. Unchecked metrics do not open counters or hold handles. When a value is unavailable the whole item is hidden — no `N/A` or `--`.

- **Item management**: in Settings > Display items the 12 modules can be dragged to reorder (left column top-to-bottom, then right column = overlay order); click a name bubble to rename it on the overlay or restore the default (long names are ellipsized).
- **Display-only overlay**: always click-through, no mouse interaction at all (no dragging, double-click or context menu). Position is fixed to three presets: top-left / top-center / top-right (top-anchored). Show / hide overlay and exit are in the **tray icon's context menu**; the control panel is opened from the tray (double-click or "控制面板" in the tray menu).
- **Appearance**: theme Light / Dark / Follow system (instant) · font size S / M / L · opacity 30–100% · text color (white / yellow / cyan / green / orange / near-black) · text outline · refresh 0.25 / 0.5 / 1 / 2 s · horizontal / vertical layout · monitor selection on multi-monitor setups
- **Behavior**: start with Windows · tray icon · follow capture target (on by default) · enable whitelist (on by default) · overlay position (three presets) · whitelist hotkey · add / manage whitelist programs
- **Hot colors**: numbers turn red at ≥ 80 °C (temperature) or ≥ 90% (memory / VRAM) and recover automatically
- **Tray**: menu with control panel / hide (show) overlay / startup toggle / exit; the tray icon and the overlay cannot both be turned off at once

## Process whitelist and capture target

The whitelist is **enabled by default and starts empty: an empty whitelist means no frame capture and no overlay**. Configure it first in Settings > Behavior > whitelist programs.

- **Add**: click "添加白名单程序" (add whitelist program), tick running programs and confirm (entries already listed are greyed out).
- **Manage**: click "管理白名单程序" (manage whitelist programs) — sorted in ascending order, remove one by one.
- **Hotkey**: click "白名单快捷键" then press a key combo containing Ctrl / Alt / Shift (Win alone is invalid, Esc cancels). Pressing it toggles the **foreground program** in the whitelist: adds it (and enables the whitelist if it was off) or removes it when already listed; the result is saved and shown in a tray balloon; if the foreground is this app or cannot be identified it only notifies and does nothing.
- **Matching**: by process name (`game` and `game.exe` are equivalent, case-insensitive; comma / semicolon / space separated in settings, Chinese punctuation accepted).
- **Multiple targets and background**: several whitelisted programs running at once are all captured and keep their own capture timers; a whitelisted window going to background does not stop capture or timing; the overlay hides when the foreground program is not whitelisted, while background whitelisted capture continues; PresentMon stops only when no whitelisted program is running. System metrics (CPU / memory / VRAM / GPU / temperature) are not affected by the whitelist.
- **Follow capture target** (on by default): the overlay is pinned inside the client area of the capture target window at top-left / top-center / top-right; only active while frame capture is ready (falls back to a screen position when no frame metric is enabled, elevation was declined or PresentMon is not running). Hidden off-screen while the target is covered (not foreground), minimized, smaller than the overlay or closed, and restored when it returns. Opening settings or using the tray does not count as leaving the target.
- **Capture state**: the "帧数采集" card shows the capture target and state, with a "恢复" (recover) button that stops the current capture, cleans leftover ETW sessions and restarts PresentMon.

## Metric definitions

- **FPS**: number of Presents by the capture target in the last second divided by the actual span (at least 4 frames). With multiple swapchains only the densest one is counted, so a frame is never counted twice; Electron / Chromium apps fall back by process name to the GPU process that actually presents.
- **FT frame time**: median interval between consecutive Presents in the same 1-second window; reciprocal of frame rate (16.7 ms ≈ 60 FPS, 6.9 ms ≈ 144 FPS). The median is not dragged away by a single hitch; the slowest 5% is in the tooltip. It is the submission cadence only — **not display latency or input latency**.
- **1% Low**: take the slowest 1% frames (rounded up, at least 1 frame) by frame time in the last 10 seconds, average their frame times and take the reciprocal (CapFrameX / MSI Afterburner definition); requires at least 100 frames.
- **生成帧 (generated / total presented fps)**: total presented frame rate with DLSS Frame Generation (2x–6x) = real frame rate × multiplier.
  - Measured on real hardware (XC2 + DLSS 2x + RTX 5080 + PresentMon 2.6.0): DLSS generated frames do **not** appear as Present rows in PresentMon's CSV (`FrameType` stays `Application`), so the FPS item stays the real frame rate.
  - Capture uses `--v2_metrics --track_frame_type --write_display_metadata`; the multiplier is inferred from the `PresentId` delta between consecutive real frames (+2 per frame at 2x, +1 with frame generation off, about +1.1 while the game is composed in background). It counts only when the mean delta is close to an integer 2–6 and most deltas share that value; two consecutive snapshots must agree before anything is shown, otherwise the item stays hidden (never shows 0).
  - Tooltip breaks it down, e.g. `DLSS 帧生成 2×：总出屏帧率 120 FPS（真实帧 60 + 生成帧 60）`.
- **Uptime**: time since the capture target process started (by PID, same definition as Task Manager), `HH:mm:ss`; hours are not modulo 24 (1 day 2 hours shows `26:05:09`). Keeps counting when the window goes to background; switching capture target shows that process's own uptime.
- **Time**: 24-hour `HH:mm:ss`; overlay defaults to the "时" prefix, click the name bubble in settings to rename or restore it.
- **VRAM**: `\GPU Adapter Memory(*)\Dedicated Usage` matched by LUID, identical to Task Manager; the adapter with the largest physical VRAM is used on multi-GPU systems.
- **GPU**: busiest engine from `\GPU Engine`, same source as Task Manager.
- **CT**: when the optional PawnIO temperature component is installed and readable, **prefer** the embedded AMDFamily17 (AMD Zen1–Zen5) or IntelMSR (Intel Core) module reading SMN / MSR registers directly; otherwise fall back to the firmware ACPI thermal zone (driver-free and admin-free, but many boards only report a constant placeholder). The component is installed by downloading the official signed installer (~3.3 MB, admin consent required); the PawnIO driver itself is not distributed by this project. PawnIO devices are only accessible to SYSTEM and Administrators.
- **GT**: WDDM adapter performance data (driver-free, admin-free, NVIDIA / AMD), falling back to NVML when unavailable.

## Known limitations

- **No "auto-hide in game / auto-show on exit"**: Windows has no public, reliable way to tell whether the foreground program is a game; the process whitelist plus follow capture target covers this instead.
- **No update check / auto-update**: the program never checks for updates online and never updates itself; to upgrade, download the new exe from Releases and replace the old one manually.
- **Simplified Chinese UI only**: language switching and English UI resources were removed in v2.1; `README.en.md` is documentation only.
- **Exclusive fullscreen**: the app is not injected and does not hook the game; Windows does not compose overlay windows over exclusive fullscreen, so use borderless / windowed fullscreen.
- **Limits of the "generated frames" detection**:
  - A 30 fps game repeated on a 60 Hz display also flips twice per row and is indistinguishable from 2x generation in `PresentId` — an inherent blind spot of this signal.
  - Dynamic Multi Frame Generation changes the multiplier; the window average is used and the item hides when it is unstable.
  - After the game goes to background desktop composition the ratio drops to about 1 and the item hides until it returns to the foreground.
  - Requires administrator privileges (PresentMon capture); when detection fails the item is hidden and nothing is fabricated.
- **Unavailable items are hidden**: when a metric temporarily has no value (capture not ready, temperature unavailable, no whitelisted program running, etc.) the whole field is hidden; it re-appears when the value returns, and the overlay keeps anchoring to the chosen top-left / top-center / top-right preset (top-center stays centered).
- **Anti-cheat / security software** may block ETW and make frame metrics unavailable; the UI says "采集被拦截", recovers after the game exits, or use "恢复" in the panel to rebuild capture.
- **Display-only overlay**: no mouse interaction (always click-through); position is fixed to top-left / top-center / top-right (top-anchored), not placeable into the taskbar area; old custom positions are migrated to the nearest preset (default top-right). The control panel opens from the tray only.
- **FT is frame interval, not display latency**: it excludes render queueing, composition, scan-out and panel response.
- **CT needs administrator for PawnIO**: when elevation is declined CT is unavailable and hidden; other metrics are unaffected.
- **ACPI placeholder**: a constant reading is treated as a dead value and the source switches automatically; when only ACPI is readable and static, a warning icon appears next to CT — it means "not trustworthy", not "driver missing".
- **Multi-monitor**: the overlay can follow the selected monitor; unplugging it falls back to the primary monitor.
- **Compatibility**: PerMonitorV2 DPI aware (consistent anchor and font size at 125% / 150%); positions against the selected monitor's work area and avoids the taskbar; portable, writes nothing to system folders and installs no service (except the optional PawnIO temperature component).

## Download and usage

1. Get `PerfOverlay-2.3.0.exe` from [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest).
2. Run it. On first launch it asks for administrator privileges once (needed for ETW frame capture). If elevation is declined the app still runs, but FPS / 1% Low / FT / generated frames are unavailable and hidden; CPU / memory / VRAM / GPU / GT and ACPI-based CT (when readable) keep working.
3. Double-click the tray icon (or right-click → "控制面板") to open the control panel.
4. The process whitelist is enabled and empty by default: go to Behavior > whitelist programs, click "添加白名单程序", tick the program you want the overlay for and confirm; nothing is captured or shown before that.
5. The overlay starts at the top-right preset; switch top-left / top-center / top-right in Behavior > overlay position. Hide / show / exit are in the tray context menu.

**Config**: `%APPDATA%\PerfOverlay\settings.json`; the capture binary and embedded components are unpacked to `%LOCALAPPDATA%\PerfOverlay\bin\<version>\`; a `tools\PresentMon.exe` next to the exe takes priority. To uninstall, delete those two folders and the exe.

**Permissions**: frame metrics rely on ETW DXGI events and need administrator (or local **Performance Log Users** group) privileges; the PawnIO temperature component also needs administrator. No runtime dependency beyond .NET Framework 4.8.

## Changelog

> Entries below cover this fork (v2.x). v1.2.3.1 and earlier belong to the original author; see the [upstream repo](https://github.com/cjx2022/PerfOverlay/releases).

### v2.3.0 (vs v2.2.0)

**Added (off by default; existing items unchanged)**

- New display item "生成帧" (generated / total presented fps): with DLSS Frame Generation on it shows the **total presented frame rate (real + generated)** — steady real 60 fps at 2x shows 120. The FPS item stays the real frame rate (generated frames do not occupy Present rows).
  - Capture now uses `--v2_metrics --track_frame_type --write_display_metadata` (`PresentId` stays 0 without `--track_frame_type`) and infers the 2x–6x multiplier from the `PresentId` delta between consecutive real frames; shown only after two consecutive snapshots agree, otherwise hidden; tooltip shows multiplier, real and generated rates.
  - See "Known limitations" above.
- Settings: one new display item (unchecked by default, stays off after upgrading); drag-to-reorder and rename behave like other items, default order at the tail.
- About window: added links to this repository and the upstream repository; README and LICENSE credit the original author; README rewritten for the current version; screenshots regenerated from v2.3.0.

### v2.2.0 (vs v2.1.0)

**Added / Changed**

- The "show overlay hotkey" becomes the "whitelist hotkey": pressing it toggles the foreground program in the whitelist (adds it, enabling the whitelist if off, or removes it when already listed); result saved and shown in a tray balloon; does nothing when the foreground is this app or cannot be identified.
- Hotkey rule is stricter: must be a combo containing at least Ctrl / Alt / Shift (Win alone no longer valid; Shift+key valid).

### v2.1.0 (vs v2.0.1)

**Changed**

- The overlay is display-only: no dragging, double-click, context menu or any mouse interaction; always click-through.
- Removed "lock position" and "mouse pass-through" toggles; overlay position is fixed to top-left / top-center / top-right (top-anchored).
- Whitelist manual input removed; replaced by two equal-width buttons "add whitelist program" and "manage whitelist programs".
- Language switching and English resources removed; UI is Chinese-only.
- Old custom positions are migrated to the nearest of the three presets (default top-right) and old offsets cleared.

### v2.0.1 (vs upstream v1.2.3.1)

**Changed**

- Whitelist quick add / manage, follow capture target, uptime, whitelist hotkey and other v1.3–v2.0 work added on top of upstream v1.2.3.1; online update check and auto-update removed; the "open GitHub" button removed; author credit changed to Minerva; Chinese-only UI.

**Fixed**

- **Control panel would not open after long fullscreen sessions**: the topmost guard called an API it had no privilege for every 250 ms, leaking a USER handle each time (~4/s); once the handle limit was reached the window manager stopped handing out handles. Now the API is disabled after a failure.
- Null-reference crash when opening the panel before the overlay was created.
- Version label stayed on the old value after an update; all four version parts are now shown.

## Third-party components

| Component | Version | License | Purpose |
|---|---|---|---|
| [PresentMon](https://github.com/GameTechDev/PresentMon) | 2.6.0 | MIT (Intel Corporation) | Reads GPU present events for FPS / 1% Low / FT / generated frames |
| [PawnIO module AMDFamily17](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | AMD SMN registers for CPU temperature (optional) |
| [PawnIO module IntelMSR](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | Intel MSR registers for CPU temperature (optional) |

All three are embedded into the exe as resources; full copyright and license texts are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and `LICENSES/`. The PawnIO driver itself is not distributed here and is downloaded from upstream only when the user clicks install. Otherwise only .NET Framework's own WPF / Windows Forms / System.Drawing are used; no third-party NuGet runtime dependencies.

## Credits

This repository (<https://github.com/Minerva2024/PerfOverlay>) is a modified version of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay): forked from the original author BillChen's v1.2.3.1 (MIT, © 2026 BillChen) and heavily changed (Chinese-only UI since v2.x, display-only overlay, process whitelist, follow capture target, no online update, generated-frame display, etc.). It is **not the original author's official release** and is not affiliated with or endorsed by the original author. The original copyright and license notice is kept in [LICENSE](LICENSE). Screenshots are rendered by this build (`--shot`).

## License

[MIT](LICENSE) © 2026 BillChen (original work) · © 2026 Minerva (modifications) · changelog in [Releases](https://github.com/Minerva2024/PerfOverlay/releases)
