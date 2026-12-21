# Process whitelist and capture target

> PerfOverlay v2.5.1 docs. Back to [README](../../README.en.md).

The whitelist is on by default and starts empty. An empty whitelist means no frame capture and no overlay, so configure it first in Settings > Behavior > whitelist programs.

To add a program, click "添加白名单程序", tick the running programs you want and confirm. Programs already on the list are greyed out. To remove or review, click "管理白名单程序"; entries are sorted alphabetically and can be removed one at a time.

To set a hotkey, click "白名单快捷键" and press a key combination that includes Ctrl, Alt or Shift. A bare Win key is not accepted, and Esc cancels. Pressing the hotkey adds or removes the foreground program: if it is not listed it gets added (and the whitelist is enabled if it was off); if it is already listed it gets removed. The result is saved and reported in a tray balloon. If the foreground window is this app or cannot be identified, the hotkey only shows a notice and changes nothing.

Matching is by process name. `game` and `game.exe` are equivalent, case does not matter, and the config accepts commas, semicolons or spaces as separators, including Chinese punctuation.

Several whitelisted programs can run and be captured at the same time, each with its own capture timer. A whitelisted window keeps being captured and timed after it goes to the background. When the foreground program is not on the whitelist, the overlay hides but background capture continues. Frame capture (PresentMon) pauses only when no whitelisted program is running. System metrics (CPU usage, memory usage, VRAM usage, GPU usage, temperature) are not subject to the whitelist and keep sampling.

"Follow capture target" is on by default. It pins the overlay inside the client area of the window being captured, at top-left, top-center or top-right relative to that client area. It works only while frame capture is ready; without a frame-rate item enabled, without elevation, or with PresentMon not running, the overlay falls back to a screen position. The overlay hides while the target is covered (not in the foreground), minimized, smaller than the overlay, or closed, and comes back when the target does. Opening the settings panel or using the tray does not count as leaving the target.

The "帧数采集" (frame capture) card in the control panel shows the current target and state. If something is off, click "恢复" (recover) to stop the current capture, clean up leftover ETW sessions and start PresentMon again.
