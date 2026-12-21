using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PerfOverlay.Services
{
    /// <summary>
    /// CPU 封装功耗（W）：Windows 11 Energy Meter Interface（EMI）读 RAPL。
    ///
    /// EMI 是微软公开的电源计量接口（Windows 11 内置，无需第三方驱动、无需管理员）：
    ///   · cfgmgr32.dll 按 GUID_DEVICE_ENERGY_METER 枚举计量设备；
    ///   · DeviceIoControl 拿 V2 metadata，找到名字以 "_PKG" 结尾的通道（每个 socket 一个，= RAPL package）；
    ///   · 按通道读测量值，单位 picowatt-hour（pWh），相邻两次差分即封装能耗。
    /// 因为走的是 Windows 暴露的 RAPL package，Intel 与 AMD 处理器一视同仁 —— 这正是
    /// 取代旧 PawnIO+IntelMSR（只认 Intel 0x606/0x611）的原因。
    ///
    /// 参考实现：Joular Core（LGPL-3.0）src/windows/joular_core-rapl_emi_windows.adb；
    /// 微软文档：https://learn.microsoft.com/windows-hardware/drivers/powermeter/energy-meter-interface
    /// 本文件是独立重写的 C# P/Invoke 实现，不链接其代码。
    /// </summary>
    internal sealed class EmiCpuPowerProbe : IDisposable
    {
        // GUID_DEVICE_ENERGY_METER {45BD8344-7ED6-49CF-A440-C276C933B053}
        private static readonly Guid DeviceEnergyMeter = new Guid("45BD8344-7ED6-49CF-A440-C276C933B053");

        private const uint FileReadAccess = 1;
        private const uint FileDeviceUnknown = 0x00000022;
        private const uint MethodBuffered = 0;
        private const uint IoctlGetVersion = 0x224000;
        private const uint IoctlGetMetadataSize = 0x224004;
        private const uint IoctlGetMetadata = 0x224008;
        private const uint IoctlGetMeasurement = 0x22400C;

        private const ushort EmiVersionV2 = 2;
        private const ulong EmiUnitPicowattHours = 0;
        private const int ChannelCountOffset = 66;
        private const int MetadataHeaderSize = 68;
        private const int ChannelHeaderSize = 6;
        private const int MeasurementSize = 16;
        private const int MaxChannels = 32;
        private const int MaxMetadataSize = 65536;
        private const uint CrSuccess = 0;
        private const uint CrBufferSmall = 26;
        private const uint PresentDevicesOnly = 0;

        private const double MinIntervalSec = 0.05;
        private const double EmaAlpha = 0.5;

        private IntPtr _device = new IntPtr(-1);
        private readonly List<int> _packageOffsets = new List<int>();
        private int _channelCount;
        private bool _tried;
        private bool _ok;
        private string _why = "未探测";

        private bool _hasPrev;
        private ulong _prevEnergyPwh;
        private long _prevTicks;
        private bool _hasWatts;
        private double _watts;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public bool Available { get { return _ok; } }
        public string Status { get { return _why; } }
        /// <summary>最近一次读到的原始能量计数（pWh），诊断用。</summary>
        public ulong LastEnergyPwh { get { return _prevEnergyPwh; } }
        /// <summary>已识别的 package 通道数，诊断用。</summary>
        public int PackageCount { get { return _packageOffsets.Count; } }

        /// <summary>探针状态：unsupported / no_device / read_failed / ready。</summary>
        public string State { get; private set; }

        public bool Probe()
        {
            if (_tried) return _ok;
            _tried = true;
            _ok = false;

            if (Environment.OSVersion.Version.Major < 10
                || Environment.OSVersion.Version.Build < 22000)
            {
                _why = "Windows 11 才内置 Energy Meter Interface";
                State = "unsupported";
                return false;
            }

            try
            {
                IntPtr cfgmgr = LoadLibraryW("cfgmgr32.dll");
                if (cfgmgr == IntPtr.Zero)
                {
                    _why = "系统缺少 cfgmgr32.dll";
                    State = "unsupported";
                    return false;
                }
                try
                {
                    IntPtr pSize = GetProcAddress(cfgmgr, "CM_Get_Device_Interface_List_SizeW");
                    IntPtr pList = GetProcAddress(cfgmgr, "CM_Get_Device_Interface_ListW");
                    if (pSize == IntPtr.Zero || pList == IntPtr.Zero)
                    {
                        _why = "cfgmgr32.dll 缺少设备枚举接口（size=" + (pSize != IntPtr.Zero) + ", list=" + (pList != IntPtr.Zero) + "）";
                        State = "unsupported";
                        return false;
                    }
                    var getSize = Marshal.GetDelegateForFunctionPointer<GetListSizeFn>(pSize);
                    var getList = Marshal.GetDelegateForFunctionPointer<GetListFn>(pList);
                    if (!Enumerate(getSize, getList)) return false;
                }
                finally { FreeLibrary(cfgmgr); }

                if (!Examine())
                {
                    CloseDevice();
                    return false;
                }

                ulong first;
                if (!ReadEnergy(out first) || first == 0)
                {
                    _why = "EMI 计量通道读数为 0";
                    State = "read_failed";
                    CloseDevice();
                    return false;
                }
                _prevEnergyPwh = first;
                _prevTicks = _clock.ElapsedTicks;
                _hasPrev = true;
                _hasWatts = false;

                _ok = true;
                State = "ready";
                _why = "就绪（RAPL，Windows Energy Meter）";
                return true;
            }
            catch (Exception ex)
            {
                _why = "EMI 初始化异常：" + ex.Message;
                State = "read_failed";
                CloseDevice();
                return false;
            }
        }

        private bool Enumerate(GetListSizeFn getSize, GetListFn getList)
        {
            IntPtr guidPtr = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.StructureToPtr(DeviceEnergyMeter, guidPtr, false);
                return EnumerateCore(getSize, getList, guidPtr);
            }
            finally { Marshal.FreeHGlobal(guidPtr); }
        }

        private bool EnumerateCore(GetListSizeFn getSize, GetListFn getList, IntPtr guidPtr)
        {
            uint length = 0;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint status = getSize(ref length, guidPtr, IntPtr.Zero, PresentDevicesOnly);
                if (status != CrSuccess || length < 2 || length > 32768)
                {
                    _why = "EMI 设备列表探测失败（状态 " + status + "）";
                    State = "no_device";
                    return false;
                }
                IntPtr buf = Marshal.AllocHGlobal((int)length * 2);
                try
                {
                    status = getList(guidPtr, IntPtr.Zero, buf, length, PresentDevicesOnly);
                    if (status == CrSuccess)
                    {
                        string list = Marshal.PtrToStringUni(buf, (int)length);
                        // 路径以 UTF-16 NUL 分隔，末尾一个额外 NUL
                        int pos = 0;
                        while (pos < list.Length)
                        {
                            int end = list.IndexOf('\0', pos);
                            if (end < 0) break;
                            if (end > pos && TryDevice(list.Substring(pos, end - pos))) return true;
                            pos = end + 1;
                        }
                        _why = "未找到可读的 EMI 计量设备";
                        State = "no_device";
                        return false;
                    }
                    if (status != CrBufferSmall)
                    {
                        _why = "EMI 设备列表读取失败（状态 " + status + "）";
                        State = "no_device";
                        return false;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            _why = "EMI 设备列表在重试后仍不稳定";
            State = "no_device";
            return false;
        }

        private bool TryDevice(string path)
        {
            IntPtr h = CreateFileW(path, FileReadAccess, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return false;
            _device = h;
            if (!Examine())
            {
                CloseDevice();
                return false;
            }
            return true;
        }

        private bool Examine()
        {
            ushort version = 0;
            uint returned;
            if (!Control(IoctlGetVersion, out version, 2, out returned) || returned != 2 || version != EmiVersionV2)
            {
                _why = "EMI 版本不是 V2（实际 " + version + "）";
                State = "no_device";
                return false;
            }
            uint metaSize = 0;
            if (!Control(IoctlGetMetadataSize, out metaSize, 4, out returned) || returned != 4
                || metaSize <= MetadataHeaderSize || metaSize > MaxMetadataSize)
            {
                _why = "EMI metadata 尺寸异常（" + metaSize + "）";
                State = "no_device";
                return false;
            }
            byte[] meta = new byte[metaSize];
            if (!Control(IoctlGetMetadata, meta, out returned) || returned != metaSize)
            {
                _why = "EMI metadata 读取失败";
                State = "no_device";
                return false;
            }
            return SelectChannels(meta);
        }

        private bool SelectChannels(byte[] meta)
        {
            int count = (int)ReadLe(meta, ChannelCountOffset, 2);
            if (count < 1 || count > MaxChannels) return false;
            int offset = MetadataHeaderSize;
            _channelCount = count;
            _packageOffsets.Clear();
            for (int i = 0; i < count; i++)
            {
                if (offset + ChannelHeaderSize > meta.Length) return false;
                ulong unit = ReadLe(meta, offset, 4);
                int nameSize = (int)ReadLe(meta, offset + 4, 2);
                if (unit != EmiUnitPicowattHours || nameSize < 2
                    || offset + ChannelHeaderSize + nameSize > meta.Length) return false;
                string name = ReadUtf16(meta, offset + ChannelHeaderSize, nameSize);
                if (name != null && name.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase))
                    _packageOffsets.Add(i * MeasurementSize);
                offset += ChannelHeaderSize + nameSize;
            }
            if (_packageOffsets.Count == 0)
            {
                _why = "EMI 没有 RAPL package 通道";
                State = "no_device";
                return false;
            }
            return true;
        }

        private static string ReadUtf16(byte[] buf, int offset, int size)
        {
            if (size % 2 != 0) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i + 1 < size; i += 2)
            {
                byte lo = buf[offset + i], hi = buf[offset + i + 1];
                if (lo == 0 && hi == 0) break;
                if (hi != 0 || lo < 32 || lo > 126) return null;
                sb.Append((char)lo);
            }
            return sb.ToString();
        }

        private static ulong ReadLe(byte[] buf, int offset, int size)
        {
            ulong value = 0;
            for (int i = size - 1; i >= 0; i--)
                value = (value << 8) | buf[offset + i];
            return value;
        }

        /// <summary>各 package 通道能量之和（pWh）。任一通道读失败整次作废。</summary>
        private bool ReadEnergy(out ulong total)
        {
            total = 0;
            if (_device == new IntPtr(-1) || _channelCount == 0) return false;
            byte[] buf = new byte[_channelCount * MeasurementSize];
            uint returned;
            if (!Control(IoctlGetMeasurement, buf, out returned)
                || returned != buf.Length) return false;
            foreach (int off in _packageOffsets)
            {
                if (off + 8 > buf.Length) return false;
                total += ReadLe(buf, off, 8);
            }
            return true;
        }

        private bool Control(uint code, out ushort value, int size, out uint returned)
        {
            var buf = new byte[size];
            bool ok = Control(code, buf, out returned);
            value = ok && returned >= 2 ? (ushort)ReadLe(buf, 0, 2) : (ushort)0;
            return ok && returned == size;
        }

        private bool Control(uint code, out uint value, int size, out uint returned)
        {
            var buf = new byte[size];
            bool ok = Control(code, buf, out returned);
            value = ok && returned >= 4 ? (uint)ReadLe(buf, 0, 4) : 0;
            return ok && returned == size;
        }

        private bool Control(uint code, byte[] buf, out uint returned)
        {
            returned = 0;
            if (_device == new IntPtr(-1)) return false;
            return DeviceIoControl(_device, code, IntPtr.Zero, 0, buf, (uint)buf.Length, out returned, IntPtr.Zero);
        }

        /// <summary>读一次功耗（W）。第一轮只建立基线返回 false。</summary>
        public bool TryRead(out double watts, out string why)
        {
            watts = 0;
            if (!Probe())
            {
                why = _why;
                return false;
            }
            ulong energy;
            if (!ReadEnergy(out energy))
            {
                State = "read_failed";
                _why = "EMI 测量值读取失败";
                why = _why;
                return false;
            }
            long now = _clock.ElapsedTicks;
            double dt = (double)(now - _prevTicks) / Stopwatch.Frequency;
            if (!_hasPrev || dt < MinIntervalSec)
            {
                why = "采样间隔不足，等待下一轮";
                return false;
            }
            ulong delta = energy > _prevEnergyPwh ? energy - _prevEnergyPwh : 0;
            _prevEnergyPwh = energy;
            _prevTicks = now;
            // 1 pWh = 9/2500 µJ = 3.6e-9 J，即 J = pWh × 9 / 2.5e9。
            // 先除后乘避免 ulong 溢出：µJ = delta/2500*9 + (delta%2500)*9/2500，再 /1e6 转 J。
            double microJ = (double)(delta / 2500) * 9.0 + (delta % 2500) * 9.0 / 2500.0;
            double joules = microJ / 1000000.0;
            double p = joules / dt;
            if (p < 0 || p > 1500)
            {
                _why = string.Format("功耗读数超出合理范围（{0:0.0} W）", p);
                State = "read_failed";
                why = _why;
                return false;
            }
            if (_hasWatts) _watts = _watts * (1.0 - EmaAlpha) + p * EmaAlpha;
            else { _watts = p; _hasWatts = true; }
            watts = _watts;
            why = "";
            return true;
        }

        private void CloseDevice()
        {
            if (_device != new IntPtr(-1))
            {
                try { CloseHandle(_device); } catch (Exception) { }
                _device = new IntPtr(-1);
            }
            _channelCount = 0;
            _packageOffsets.Clear();
            _hasPrev = false;
            _hasWatts = false;
        }

        public void Dispose()
        {
            CloseDevice();
            _tried = false;
            _ok = false;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint GetListSizeFn(ref uint length, IntPtr interfaceClass, IntPtr device, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint GetListFn(IntPtr interfaceClass, IntPtr device, IntPtr buffer, uint length, uint flags);

        // 显式 W 后缀 + ExactSpelling=true：否则 CharSet.Unicode 会再拼一个 W 变成 XxxWW。
        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string name);
        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr lib, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr lib);
        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(IntPtr device, uint code, IntPtr inBuf, uint inSize, byte[] outBuf, uint outSize, out uint returned, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
