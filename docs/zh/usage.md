# 使用、权限与卸载

> PerfOverlay v2.5.1 文档。返回 [README](../../README.md)。

## 下载与使用

1. 到 [Releases](https://github.com/Minerva2024/PerfOverlay/releases/latest) 下载 `PerfOverlay-2.5.1.exe`。
2. 双击运行。首次启动会请求一次管理员权限，用来采集帧数。如果拒绝提权，程序照常运行，但真实帧、1% Low、帧时和 FPS 开不了 ETW 会话，会隐藏；CPU使用率、内存使用率、显存使用率、GPU使用率、GPU温度，还有走 ACPI 兜底的 CPU温度（能读到的话）照常显示。CPU功耗在 Windows 11 上走系统能耗计量接口，不受提权影响；只有回退到 PawnIO 读取（Windows 10 或系统不提供该接口）时才需要权限，拿不到就隐藏。
3. 双击托盘图标，或者右键选「控制面板」，打开设置面板。
4. 白名单默认开启而且是空的。先到「行为 → 白名单程序」点「添加白名单程序」，勾选要显示浮窗的程序，确认之后浮窗才会出现；不配置的话不会采集，也不会显示任何浮窗。详见 [进程白名单与采集目标](whitelist.md)。
5. 浮窗默认停在右上档，可以在「行为 → 浮窗位置」里换成左上、中上或右上。隐藏、显示和退出都在托盘的右键菜单里。

配置放在 `%APPDATA%\PerfOverlay\settings.json`；采集器和内嵌组件释放到 `%LOCALAPPDATA%\PerfOverlay\bin\<版本>\`；如果 exe 旁边有 `tools\PresentMon.exe`，会优先用它。卸载时删掉这两处目录和 exe 即可。

## 权限要求

帧数依赖 ETW 的 DXGI 事件，需要管理员权限，或者账号在本地 **Performance Log Users** 组里。CPU温度用 PawnIO 温度组件读寄存器，同样需要管理员；CPU功耗优先走 Windows 11 自带的能耗计量接口，不需要管理员，回退到 PawnIO 时才需要。除 .NET Framework 4.8 这个系统组件外，没有别的运行时依赖。
