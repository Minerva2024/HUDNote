# 第三方组件声明 / Third-Party Notices

HUDNote 自身以 MIT 许可发布（见 `LICENSE`）。发布用的单个 exe 里嵌入了下列第三方组件，
按各自许可要求在此保留版权与许可声明。

---

## PresentMon 2.6.1

- 用途：采集 GPU 提交的帧事件，用于「真实帧」「1% Low」「帧时」和「FPS」几项指标
  （FPS 项还需要 `--track_pc_latency --write_frame_id` 输出的 `PCLFrameId` 列来区分真实帧与生成帧）。
- 来源：<https://github.com/GameTechDev/PresentMon>
- 二进制：`PresentMon.exe`，980,320 字节，SHA-256
  `809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A`
- 分发方式：以**嵌入资源**的形式打进 `HUDNote.exe`；首次运行时释放到
  `%LOCALAPPDATA%\HUDNote\bin\<版本>\PresentMon.exe`，由 HUDNote 作为子进程调用。
  这属于再分发，因此下方许可全文随本仓库一并提供。
- 许可：MIT

```
Copyright (C) 2017-2024 Intel Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"),
to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom
the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included
in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.  IN NO EVENT SHALL
THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES
OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE,
ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE
OR OTHER DEALINGS IN THE SOFTWARE.
```

---

## PawnIO 模块 `AMDFamily17.bin`（用于 CPU 温度）

- 用途：通过 PawnIO 驱动读 AMD 的 SMN 寄存器（`THM_TCON_CUR_TMP` @ `0x00059800`），
  得到 CPU 封装温度（CT）。只在用户主动安装温度组件、且处理器为 AMD 17h~1Ah 时才会被加载。
- 来源：<https://github.com/namazso/PawnIO.Modules>（模块包 `release_0_2_11.zip`，
  上游项目 <https://github.com/namazso/PawnIO>）
- 二进制：`AMDFamily17.bin`，10,652 字节，SHA-256
  `DAE74615761B78BDF064DFB3E136252DDCC6FC727D88F14738D0E5800D427A91`
- 分发方式：以**嵌入资源**打进 `HUDNote.exe`，运行时整块喂给 PawnIO 设备。
  程序目录下的 `tools\AMDFamily17.bin`（或根目录同名文件）**优先于内嵌版本**，
  因此用户可以替换成自己编译的模块，不需要重新编译本程序。
- 许可：**LGPL-2.1**，全文见 `LICENSES/LGPL-2.1-PawnIO-Modules.txt`。
  源码获取：<https://github.com/namazso/PawnIO.Modules>（同名 `AMDFamily17.p`）。

## PawnIO 模块 `IntelMSR.bin`（用于 CPU 温度与 CPU 功耗回退）

- 用途：通过 PawnIO 驱动读 Intel 的 MSR —— `IA32_TEMPERATURE_TARGET`（`0x1A2`，取 TjMax）
  与 `IA32_PACKAGE_THERM_STATUS`（`0x1B1`，取当前偏移），相减得到 CPU 封装温度（CT）；
  Windows 10 没有能耗计量接口时，还用 `0x606` / `0x611` 读 RAPL 能量计数器估算 CPU 功耗。
  只在用户主动安装温度组件、且处理器为 Intel Core（family 6）时才会被加载。
- 来源：<https://github.com/namazso/PawnIO.Modules>（同一模块包 `release_0_2_11.zip`）
- 二进制：`IntelMSR.bin`，5,324 字节，SHA-256
  `D6ED85D65AB17A22F813EF98207D6D537155EE2DED5976A21CB48413C9B92E5F`
- 分发方式：与 `AMDFamily17.bin` 相同 —— 嵌入资源打进 exe，程序目录下的同名 `.bin` 优先。
- 许可：**LGPL-2.1**，全文见 `LICENSES/LGPL-2.1-PawnIO-Modules.txt`。
  源码获取：<https://github.com/namazso/PawnIO.Modules>（同名 `IntelMSR.p`）。

### 关于 PawnIO 驱动本体

驱动与官方安装器 `PawnIO_setup.exe` **不由本项目分发**：程序只会在用户点击「下载并安装」后
从官方地址取一份，校验数字签名者为 `namazso` 之后交给它自己安装。

驱动为 GPL-2.0（附特殊例外，全文见 <https://github.com/namazso/PawnIO>）。本程序
**不链接 `PawnIOLib.dll`**，只通过 `DeviceIoControl` 与设备通信 —— 这正是该例外明文允许的用法：

> In addition, as a special exception, the copyright holders of PawnIO give you permission
> to combine PawnIO program with free software programs or libraries that are released under
> the GNU LGPL and with independent modules that communicate with PawnIO **solely through
> the device IO control interface**.

因此本项目的 MIT 许可不受影响。

---

## 参考实现（仅参考思路或公开接口定义，未复制代码）

下面这些开源项目在本程序实现功耗与帧生成读取时作为参考。对应模块都是独立重写的 C#
P/Invoke 实现，不链接、不打包也不复制它们的源码，仅在此说明来源。

### LibreHardwareMonitor（MPL-2.0）

- 来源：<https://github.com/LibreHardwareMonitor/LibreHardwareMonitor>
- 参考处：AMD 显卡功耗（`Services/AdlGpuPowerProbe.cs`）借用了它读 AMD 整卡功耗的调用
  流程，ADL 结构体字段布局与 `ADL2_*` 函数签名源自 AMD 公开的 ADL SDK 头文件。

### GeraFPS Overlay（MIT）

- 来源：<https://github.com/junior9283/gerafps-overlay>
- 参考处：DLSS 帧生成识别（`Services/FrameGen.cs`）借用了「游戏只给真实帧打 Reflex /
  PCL 标记，生成帧 = 总 Present − 真实帧」这一判据。

### Joular Core（LGPL-3.0）

- 来源：<https://github.com/joular/joularcore>
- 参考处：Windows 11 能耗计量接口（EMI）读 RAPL 的调用流程（`Services/EmiCpuPowerProbe.cs`），
  IOCTL 编号与设备 GUID 来自微软公开文档。

### AMD ADL SDK

- 来源：AMD Display Library（`atiadlxx.dll`）随 AMD 显卡驱动安装，公开的接口头文件
  `adl_sdk.h` 定义了 `ADLAdapterInfo` 等结构与函数原型，本项目据此做 P/Invoke 声明。

---

## 系统与驱动自带接口（不随本项目分发）

| 接口 | 来源 | 用途 |
|---|---|---|
| NVIDIA NVML（`nvml.dll`） | NVIDIA 驱动自带 | NVIDIA 显卡功耗 |
| AMD ADL（`atiadlxx.dll`） | AMD 驱动自带 | AMD 显卡功耗 |
| Windows 能耗计量接口（EMI） | Windows 11 自带 | CPU 封装功耗（Intel / AMD 通用） |
| PDH、WDDM、DXGI、ACPI 热区 | Windows 自带 | CPU/GPU 使用率、显存、温度 |

这些接口运行时从系统或驱动加载，本项目不打包也不分发它们的二进制。

---

## .NET Framework / WPF / Windows Forms

应用程序基于 .NET Framework 4.8 编写，运行时随 Windows 提供，**不随本项目分发**，
因此不涉及再分发义务。本项目不依赖任何第三方 NuGet 运行时包
（`Microsoft.NETFramework.ReferenceAssemblies` 1.0.3，MIT，仅在编译期用作引用程序集）。
