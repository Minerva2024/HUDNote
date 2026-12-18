<p align="center">
  <img src="https://testingcf.jsdelivr.net/gh/cjx2022/PerfOverlay@v1.2.3/docs/logo.png" width="96" height="96" alt="PerfOverlay">
</p>

<h1 align="center">PerfOverlay</h1>

<p align="center">
  One line of live numbers, always on top in the corner. Transparent, borderless, click-through friendly.
</p>

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b>
</p>

<p align="center">
  <b>Built with</b> C# · WPF · .NET Framework 4.8 &nbsp;|&nbsp; <b>Platform</b> Windows 10 1809+ / 11 · x64 &nbsp;|&nbsp; <b>Size</b> 1.4 MB single file &nbsp;|&nbsp; <b>Version</b> v2.3.0 &nbsp;|&nbsp; <b>License</b> MIT
</p>

---

![PerfOverlay control panel and overlay](https://testingcf.jsdelivr.net/gh/cjx2022/PerfOverlay@v1.2.3/docs/screenshot.png)

> Left: control panel. Top right: overlay on a dark background. Bottom right: overlay on a light background.

## Metrics

| Metric | Default | Description |
|---|---|---|
| CPU usage | off | Whole-system, kernel counters |
| Memory usage | off | Whole-system, hover for used / total |
| FPS | **on** | Presentation rate of the foreground app, 1-second window |
| 1% Low | **on** | Average of the slowest 1% of frames over the last 10 s |
| Frame time | off | Median interval between presents, in ms |
| VRAM usage | off | Dedicated memory, same source as Task Manager |
| GPU usage | off | Whole-GPU utilization, NVIDIA / AMD / Intel |
| CT | off | CPU temperature, registers first, ACPI fallback |
| GT | off | GPU temperature, no driver and no admin needed |
| Time | off | Hour:minute:second, with a renameable prefix (default "时"), reorderable |
| Uptime | **on** | Runtime of the current capture target process (by PID, same as Task Manager), hh:mm:ss; after Time by default |

Only **FPS**, **1% Low** and **Uptime** are on at first launch — the default is one short line. Metrics you leave off never open a counter and hold no handles. **The process whitelist is on by default and starts empty: nothing is captured and no overlay is shown until you click "Add whitelist app" under Behavior → Processes in the control panel and pick from running programs; click "Manage whitelist app" to review or remove entries. Only those programs are captured and shown while they are in the foreground.**

- **Appearance**: theme Light / Dark / System (instant) · font size S / M / L · six text colors · text outline · opacity 30–100% · refresh 0.25–2 s · horizontal / vertical layout
- **Items**: drag to reorder (left column top-down, then the right column) · click the name bubble to rename a metric on the overlay, with one-click restore
- **Interaction**: the overlay is display-only and accepts no mouse interaction (always click-through; no dragging, double-click or right-click menu); show/hide it via the tray menu, and open the control panel by double-clicking or right-clicking the tray icon
- **Behavior**: start at login · tray icon · follow capture target (on by default) · process whitelist (on by default) · whitelist hotkey (adds/removes the foreground app; must include Ctrl / Alt / Shift) · monitor selection · three fixed overlay positions (Left / Center / Right)
- **Color shift**: temperature ≥ 80 °C and memory / VRAM ≥ 90% turn the number red, and it reverts when the reading comes back down

<p align="center">
  <img src="https://testingcf.jsdelivr.net/gh/cjx2022/PerfOverlay@v1.2.3/docs/console-dark.png" width="620" alt="Control panel, dark theme">
</p>

## How the numbers are computed

- **FPS**: presents of that app within 1 s divided by the actual elapsed time; at least 4 frames before it reports anything.
- **Frame time**: the **median** interval between consecutive `Present` calls in the same window. It is the reciprocal of FPS: 16.7 ms = 60 FPS, 6.9 ms = 144 FPS. The median ignores one-off hitches and answers "how long is a typical frame"; the slowest 5% lives in the hover text.
- **1% Low**: take the slowest 1% of frame times over the last 10 s, average them, invert — same definition as CapFrameX / MSI Afterburner. Nothing is reported below 100 frames.
- **VRAM**: `\GPU Adapter Memory(*)\Dedicated Usage` matched to the adapter by LUID, identical to Task Manager.
- **GPU**: `\GPU Engine`, busiest engine selected, same source as Task Manager.
- **CT / GT**: CT reads the die registers when the temperature component is installed, otherwise falls back to the firmware ACPI thermal zone; GT uses WDDM adapter performance data.
- **Uptime**: runtime of the current capture target process since launch (read from the process start time by PID, same as Task Manager), formatted `hh:mm:ss`; hours do not wrap at 24 (1 day 2 hours shows `26:05:09`). It keeps counting while the window is in the background; switching to another capture target shows that process's own runtime, and it falls back to 00:00:00 once the process exits.
- **Time**: 24-hour `hh:mm:ss`; the overlay shows a prefix by default ("时") that can be renamed (e.g. to "Now") or reset from the name bubble in the settings panel.
- Multiple swapchains: only the busiest one counts, a frame is never counted twice. Electron / Chromium apps fall back to the GPU child process by name, so the overlay doesn't go `N/A` just because the main process doesn't present.

## Known limitations

- **No "auto-hide in games / auto-show on exit"**: Windows exposes no public, reliable way to tell whether the foreground app is a game. Guessing by process name only covers default install paths, guessing by fullscreen cannot separate a game from a video, and windowed games slip through. If it cannot be dependable, the switch is not offered.
- **No built-in update check**: the app never checks for new versions online and does not auto-update; upgrade by downloading the new build manually.
- **Not visible in exclusive fullscreen**: this is a non-injected overlay, nothing hooks the game's frame. Windows does not compose overlay windows over exclusive fullscreen, so use borderless / windowed fullscreen instead.
- **Process whitelist** (on by default): only listed programs are captured and shown; an empty list captures and shows nothing. Matching is by process name (`game` and `game.exe` are equivalent, case-insensitive; comma / semicolon / space separated). **Multiple listed programs running at the same time are captured simultaneously**; a whitelisted window losing the foreground no longer stops capture and its capture duration keeps counting. When the foreground program is not listed the overlay is hidden, but background capture and timing of listed programs continue; capture pauses (PresentMon stopped) only when no whitelisted program is running at all. This only affects frame capture and overlay visibility — CPU / memory / GPU / temperature sampling continues. Use "Add whitelist app" in the control panel to pick from running programs; the "Manage whitelist app" button opens a dialog listing every entry alphabetically with per-item remove. With a whitelist hotkey configured, pressing it toggles the foreground program in the whitelist (remove if already listed, otherwise add; adding auto-enables the whitelist when it was off; it does nothing when this app is in the foreground or the target cannot be identified). The hotkey must be a combo containing at least Ctrl / Alt / Shift; Win alone is not accepted.
- **Follow capture target** (on by default): pins the overlay inside the client area of the frame-capture target (the foreground app) window; the position is one of the three fixed presets relative to that window's client area. Only active while frame capture is ready — if no frame metric is enabled, elevation was declined or PresentMon is not running, the overlay falls back to the screen position. When the target is covered (no longer foreground), minimized, smaller than the overlay or closed, the overlay is hidden off-screen and returns when the target comes back. Opening the settings panel or using the tray does not count as leaving the target.
- **Frame time is not display latency**: it excludes render queueing, composition, scan-out and panel response. Do not use it as input or end-to-end latency.
- **Anti-cheat / security software** may block ETW and make FPS unavailable. The panel says "capture blocked" and recovers automatically when you leave the game, or you can press "Recover" to rebuild the session.
- **Unavailable fields are hidden**: when a metric has no readable value (frame capture not ready, temperature unavailable, etc.) the overlay hides the whole field (label and value) instead of showing `N/A`, and shows it again once data returns. When hiding/showing fields changes the width, each preset stays aligned to its anchor (Left/Right stay at the edge, Center stays centered). Hiding frame metrics while the foreground app stops presenting (paused, minimized, static desktop) is expected, not a capture failure.
- **Display-only overlay (v2.1)**: the overlay accepts no mouse interaction (always click-through; no dragging, double-click or right-click menu) and the "Lock position" / "Click-through" switches are gone. Position is fixed to the Left / Center / Right presets at the top; placing it over the taskbar is no longer supported. Legacy configs that were dragged to a custom position are snapped to the nearest fixed preset on upgrade (default: Right). Open the control panel from the tray.
- **Multi-GPU**: the adapter with the largest dedicated memory is used, no per-adapter switching.
- **Multi-monitor**: you pick which display to follow; if that display is unplugged the overlay falls back to the primary one.
- **CT needs administrator**: the PawnIO device is only granted to SYSTEM and Administrators. If you decline elevation, CT shows `--` and every other metric keeps working.
- **ACPI placeholder values**: a constant reading from the board is treated as a dead value and the other path is tried; when only ACPI is readable and it does not move, an exclamation mark appears next to CT — meaning "don't trust this number", not "driver missing".

## Download and usage

1. Grab `PerfOverlay-2.3.0.exe` from [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest).
2. Run it. First launch asks for administrator once (needed for frame capture).
3. The overlay appears in the top-right corner (the Right preset of the three fixed positions); switch between Left / Center / Right under Position in the control panel. Open the control panel by double-clicking or right-clicking the tray icon.
4. The process whitelist is on by default and empty: on first use click "Add whitelist app" under Behavior → Processes in the control panel and pick the programs you want the overlay for, otherwise nothing is captured or shown. While the whitelist is empty the overlay is not visible — right-click the tray icon to open the control panel.

Settings live in `%APPDATA%\PerfOverlay\settings.json`; the capture binaries are unpacked to `%LOCALAPPDATA%\PerfOverlay\bin\{version}\`. A `tools\PresentMon.exe` next to the exe takes priority. To uninstall, delete those two folders and the exe.

**Compatibility**　PerMonitorV2 DPI aware — corner snapping and font sizes match at 125% / 150% · works on the selected monitor's work area and avoids the taskbar · portable, writes nothing to system folders and installs no service

**Permissions**　Frame capture relies on ETW DXGI events. If elevation is declined the app still runs: CPU / memory / VRAM work, FPS and 1% Low show `N/A`, and nothing is faked. Accounts already in the local **Performance Log Users** group can capture without elevation.

## Changelog

### v2.3.0 (vs v2.2.0)

**Added (off by default; existing items unchanged)**

- One new display item, "生成帧" (generated frames), enabled in Settings > Display items: when DLSS Frame Generation is active it shows the total presented frame rate (real frames + generated frames), e.g. a steady 60 fps with 2x enabled shows 120. The existing FPS item remains the real frame rate (DLSS generated frames do not occupy Present rows).
  - On real hardware DLSS generated frames do not appear as separate Present rows in PresentMon CSV (FrameType stays Application). Capture now uses `--v2_metrics --track_frame_type --write_display_metadata` (PresentId stays 0 without `--track_frame_type`) and reads the display-flip count from the `PresentId` delta between consecutive real frames (+2 per frame at 2x, +1 with frame generation off) to detect the 2x-6x multiplier; the value appears only after two consecutive snapshots agree, otherwise the item stays hidden. The tooltip breaks the total down into real and generated rates.
  - Limits: a 30 fps game repeated on a 60 Hz display also flips twice per row and cannot be told apart from 2x generation; a rapidly changing dynamic multiplier is averaged over the window and hidden when unstable; when the game goes to the background (desktop composition) the ratio drops to about 1 and the item hides until it returns to the foreground.
- Settings panel: one new display item (unchecked by default, stays off after upgrading); drag-to-reorder, rename and default tail order follow the existing items.

### v2.2.0 (vs v2.1.0)

**Added / Changed**

- The "show overlay" hotkey becomes the "whitelist hotkey": pressing it adds the foreground program to the whitelist, or removes it when already listed. If the whitelist is off, adding also enables it (the settings panel stays in sync) and the result is shown in a tray balloon; it does nothing when this app is in the foreground or the target cannot be identified.
- The hotkey rule is stricter: it must be a combo containing at least Ctrl / Alt / Shift (Win alone is no longer valid; Shift+key is allowed).

### v2.1.0 (vs v2.0.1)

**Changed**

- The overlay is display-only: dragging, double-click, the right-click menu and all mouse interaction are removed; clicks always pass through.
- The "Lock position" and "Click-through" switches are removed; the overlay position is fixed to three presets (Left / Center / Right) at the top. The settings section title stays "Position".
- The whitelist manual input is removed; two equal-width buttons sit side by side: "Add whitelist app" and "Manage whitelist app".
- Language switching and the English language resources are removed; the app UI is Chinese only.
- Legacy configs dragged to a custom position are snapped to the nearest fixed preset on upgrade (default: Right), and the old offsets are cleared.

### v2.0.1 (vs v1.2.3)

**Fixed**

- **The control panel could stop opening after long fullscreen sessions**: the topmost guard called an API that requires a privilege this process cannot obtain, every 250 ms. Each failed call still consumed a system handle — about 4 per second during fullscreen games — until the window-manager limit was hit and no new handle could be created, so the panel stopped opening and the process crashed. The API is now disabled after its first failure.
- Opening the panel before the overlay exists threw a null reference exception; it now returns early.
- **The update installed, but the version label still showed the old number** and the update was offered again on every launch; the fourth segment is now displayed too.

### v1.2.3 (vs v1.2.2)

**Fixed**

- Metric name bubbles did not follow the theme: starting in dark and switching to light (or the reverse) left the bubble background and text on the old palette. The colours were captured as fixed brushes when the bubble was created, so swapping the resource dictionary never reached them. They now use resource references and follow both directions instantly.
- The monitor icons in the overlay-position row were frozen the same way; they now use resource references too.
- Three more spots used the same pattern (language switch, layout switch, hotkey error state) and were corrected as well.

**Changed**

- Bubbles moved next to their own metric name: they used to stretch to the right edge, leaving only 7 DIP to the next column's switch, so a bubble read like a label for the wrong row. They now have a fixed width and sit left-aligned — closer to their own name, 12 DIP further from the next column.
- The CPU-temperature warning dot moved to the right of the bubble (11 DIP gap): it used to share the switch cell with the label and got covered once the bubble moved left.
- The dot no longer appears once the temperature driver is installed — it only flags a missing component; "installed but not elevated" is covered by the note at the bottom of the panel.

**Other**

- The theme check now asserts the bubble and position-segment background/text colours in both directions (light→dark and dark→light).
- The layout check now measures both the name-to-bubble gap and the bubble's distance to the module's right edge, in Chinese and English; the temperature dot is lit up and measured separately.

### v1.2.2 (vs v1.2.1)

**Fixed**

- Settings panel freezing after long runs: each DPI-scaled tray-icon refresh leaked one icon handle; once the per-process limit was reached the panel could no longer open. Old handles are now released.
- Added a handle health check every 60 seconds (logged to `%TEMP%\perfoverlay-handles.log`) to make similar leaks easy to diagnose.

### v1.2.1 (vs v1.2.0)

Version-number-only release: identical to v1.2.0 in behaviour. It exists so a real cross-version update (v1.2.0 → v1.2.1) can be exercised.

### v1.2.0 (vs v1.1.0)

**Added**

- Reorderable metrics: arrange all ten freely, left column top-down then the right column; applied and remembered on drop. The clock can be reordered like any other item.
- Custom metric names: rename via the name bubble, mirrored to the overlay instantly, with one-click restore.
- One-click update: "Auto update" downloads, verifies, swaps the exe in place and restarts; the always-visible "Download" button just opens the release page.

**Improved**

- Overlay labels truncate to the available width with an ellipsis, so a long name no longer squeezes its neighbours.
- The settings list is now a module grid — switch and name on one row, with a larger hit area.

**Fixed**

- Overlay sat slightly inside the right edge: the right margin was subtracted twice; it now snaps to the work area correctly.

**Notes**

- No "auto-hide in games"; see [Known limitations](#known-limitations).
- The download is checked against the asset size and the sha256 published in the release notes; anything that fails is deleted immediately.
- Store (MSIX) builds and folders that are not writable skip the in-place swap, open the download page, and say why.
- The exe name follows the version: installing `PerfOverlay-1.2.0.exe` and updating to 1.2.1 leaves `PerfOverlay-1.2.1.exe` on disk. The old file is renamed `.old` and removed on the next start.
- Because the name changes, old shortcuts on the desktop, public desktop, Start menu and taskbar are re-pointed to the new file automatically (only those whose target is exactly "this program's folder + the old file name"); entries in public locations need admin and are reported by count. The startup entry follows the new path too.
- An "Update complete" window appears after a successful update, naming both versions, the new file name and how many shortcuts were re-pointed, with an "Open folder" button. It can be dragged and must be dismissed manually.

## Third-party components

| Component | Version | License | Purpose |
|---|---|---|---|
| [PresentMon](https://github.com/GameTechDev/PresentMon) | 2.6.0 | MIT (Intel Corporation) | Reads GPU present events for FPS and 1% Low |
| [PawnIO module AMDFamily17](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | AMD SMN registers for CPU temperature (optional) |
| [PawnIO module IntelMSR](https://github.com/namazso/PawnIO.Modules) | 0.2.11 | LGPL-2.1 | Intel MSR temperature registers for CPU temperature (optional) |

All three ship inside the exe as embedded resources; copyright and full license texts are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The PawnIO driver itself is not redistributed here — it is fetched from the official source only after you click "download and install". Beyond these, only the WPF / Windows Forms / System.Drawing that ship with .NET Framework are used; no third-party NuGet runtime dependency.

## License

## Credits

This repository (<https://github.com/Minerva2024/PerfOverlay>) is a modified version of [cjx2022/PerfOverlay](https://github.com/cjx2022/PerfOverlay): forked from the original author BillChen's v1.2.3.1 (MIT, © 2026 BillChen) and heavily changed (Chinese-only since v2.x, display-only overlay, process whitelist, no online update, DLSS frame generation display, etc.). It is **not the original author's official release** and is not affiliated with or endorsed by the original author. The original copyright and license notice is kept in [LICENSE](LICENSE).

## License

[MIT](LICENSE) © 2026 BillChen (original work) · © 2026 Minerva (modifications) · changelog in [Releases](https://github.com/Minerva2024/PerfOverlay/releases)
