- 修复 DLSS 帧生成识别：采集补上 `--write_frame_id`，按 `PCLFrameId` 列区分真实帧与生成帧；开「动态帧生成」切档时识别不再反复清零。
- 修复使用记录「平均帧时」一直为空。
- 内置 PresentMon 升到 2.6.1（上游补丁版）。
- A 卡 FSR 帧生成：FSR SDK 4.0.0 交换链（DX12、RX 9000 及更新显卡）上报的帧类型按生成帧计数（PresentMon 2.6.x 读成 `Unknown`、后续版本读成 `AMD FSR-FG`，两种都认）；FSR 3.x 与 Vulkan 仍靠帧间隔双峰兜底。

下载 `HUDNote-3.6.6.exe` 即可，Windows 10 1809+ / 11 x64，约 1.7 MB。
