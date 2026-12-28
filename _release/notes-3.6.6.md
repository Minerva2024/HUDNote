内置的 PresentMon 升到 2.6.1（上游补丁版，采集参数与 PCL 帧号列不变）。

同时把 A 卡 FSR 帧生成的识别范围写清并校验：「FPS」项的帧类型标记路从 FSR SDK 4.0.0 的交换链起可用（限 DX12、RX 9000 及更新显卡会上报生成帧类型；PresentMon 2.6.x 把它读成 Unknown、后续版本读成 AMD FSR-FG，两种写法都按生成帧计数）。FSR 3.x 和 Vulkan 的帧生成仍没有标记，只能靠帧间隔双峰兜底；驱动级 AFMF 继续走帧类型标记。

下载 `HUDNote-3.6.6.exe` 即可，Windows 10 1809+ / 11 x64，约 1.7 MB。
