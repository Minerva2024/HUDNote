# Usage, permissions and uninstall

> PerfOverlay v2.4.5 docs. Back to [README](../../README.en.md).

## Download and usage

1. Download `PerfOverlay-2.4.5.exe` from [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest).
2. Run it. On first launch it asks once for administrator rights, which frame capture needs. If you decline, the app still runs, but 真实帧, 1% Low, 帧时 and FPS cannot open ETW sessions and stay hidden. CPU使用率, 内存使用率, 显存使用率, GPU使用率, GPU温度 and ACPI-based CPU温度 (when readable) still work; CPU功耗 hides because it needs PawnIO access.
3. Double-click the tray icon, or right-click it and choose "控制面板", to open the settings panel.
4. The whitelist is on by default and empty. Go to Behavior > whitelist programs, click "添加白名单程序", tick the program you want the overlay for and confirm. Nothing is captured or displayed until you do. See [Process whitelist and capture target](whitelist.md) for details.
5. The overlay starts at the top-right preset; change it under Behavior > overlay position. Hide, show and exit are all in the tray context menu.

Config lives in `%APPDATA%\PerfOverlay\settings.json`; the capture binary and embedded components are unpacked to `%LOCALAPPDATA%\PerfOverlay\bin\<version>\`. A `tools\PresentMon.exe` next to the exe takes priority. To uninstall, delete those two folders and the exe.

## Permission requirements

Frame metrics rely on ETW DXGI events and need admin rights, or an account in the local **Performance Log Users** group. CPU温度 and CPU功耗 share the PawnIO temperature component, which needs admin as well. Beyond the system-provided .NET Framework 4.8 there are no runtime dependencies.
