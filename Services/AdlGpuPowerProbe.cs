using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PerfOverlay.Services
{
    /// <summary>
    /// AMD 显卡功耗（W）：ADL（AMD Display Library）读整卡功耗。
    ///
    /// ADL 随 AMD 驱动安装（atiadlxx.dll），是普通 C 接口，不需要注入、不需要管理员。
    /// 流程：ADL2_Main_Control_Create 初始化 → 枚举适配器找 AMD 卡（VendorID 0x1002）
    /// → ADL2_Overdrive_Caps 确认 OD6 → ADL2_Overdrive6_CurrentPower_Get 读功率。
    /// 返回值是 1/256 瓦的定点数，右移 8 位得瓦。
    ///
    /// 方案参考 LibreHardwareMonitor（MPL-2.0）的 AmdGpu / AtiAdlxx 实现，
    /// 这里是独立重写的精简版：只取整卡功耗一项，不碰温度/风扇/超频。
    /// 本机是 N 卡，无法实测 AMD 读值 —— 只保证编译通过与逻辑正确，需 AMD 卡验证。
    /// </summary>
    internal sealed class AdlGpuPowerProbe : IDisposable
    {
        private const string DllName = "atiadlxx.dll";
        private const int AmdVendorId = 0x1002;
        private const int AdlMaxPath = 256;
        private const int AdlOk = 0;

        private IntPtr _context = IntPtr.Zero;
        private int _adapterIndex = -1;
        private bool _tried;
        private bool _ok;
        private string _why = "未探测";

        // ADL 要求内存分配回调在 context 存活期间一直有效，必须保持强引用。
        private static readonly MainMemoryAllocDelegate Alloc = Marshal.AllocHGlobal;

        public bool Available { get { return _ok; } }
        public string Status { get { return _why; } }

        public bool Probe()
        {
            if (_tried) return _ok;
            _tried = true;
            _ok = false;

            try
            {
                var status = ADL2_Main_Control_Create(Alloc, 1, ref _context);
                if (status != AdlOk || _context == IntPtr.Zero)
                {
                    _why = "ADL 初始化失败（状态 " + status + "，可能没装 AMD 驱动）";
                    CloseContext();
                    return false;
                }

                int count = 0;
                if (ADL2_Adapter_NumberOfAdapters_Get(_context, ref count) != AdlOk || count <= 0)
                {
                    _why = "ADL 没有枚举到适配器";
                    CloseContext();
                    return false;
                }

                int size = Marshal.SizeOf(typeof(AdapterInfo));
                IntPtr buf = Marshal.AllocHGlobal(count * size);
                try
                {
                    if (ADL2_Adapter_AdapterInfo_Get(_context, buf, count * size) != AdlOk)
                    {
                        _why = "ADL 读取适配器信息失败";
                        CloseContext();
                        return false;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        var info = (AdapterInfo)Marshal.PtrToStructure(
                            new IntPtr(buf.ToInt64() + i * size), typeof(AdapterInfo));
                        int vendor = info.VendorId;
                        // Windows 上 ADL 的 VendorID 字段常有误，从 UDID 里补正。
                        var m = Regex.Match(info.Udid ?? "", "PCI_VEN_([A-Fa-f0-9]{1,4})&");
                        if (m.Success) vendor = Convert.ToInt32(m.Groups[1].Value, 16);
                        if (vendor != AmdVendorId) continue;

                        int supported = 0, enabled = 0, version = 0;
                        if (ADL2_Overdrive_Caps(_context, info.AdapterIndex, ref supported, ref enabled, ref version) == AdlOk
                            && version >= 6 && supported != 0)
                        {
                            _adapterIndex = info.AdapterIndex;
                            break;
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }

                if (_adapterIndex < 0)
                {
                    _why = "ADL 没找到支持 Overdrive6 的 AMD 显卡";
                    CloseContext();
                    return false;
                }

                _ok = true;
                _why = "就绪（ADL，AMD 整卡功耗）";
                return true;
            }
            catch (DllNotFoundException)
            {
                _why = "系统里没有 atiadlxx.dll（没装 AMD 驱动）";
                CloseContext();
                return false;
            }
            catch (Exception ex)
            {
                _why = "ADL 初始化异常：" + ex.Message;
                CloseContext();
                return false;
            }
        }

        /// <summary>读整卡功耗（W）。读不到返回 false 并给出原因。</summary>
        public bool TryRead(out double watts, out string why)
        {
            watts = 0;
            if (!Probe())
            {
                why = _why;
                return false;
            }
            int raw = 0;
            var status = ADL2_Overdrive6_CurrentPower_Get(
                _context, _adapterIndex, PowerType.TotalPower, ref raw);
            if (status != AdlOk || raw <= 0)
            {
                why = "ADL 功耗读取失败（状态 " + status + "）";
                return false;
            }
            double w = raw >> 8;   // 1/256 瓦定点数
            if (w <= 0 || w > 1000)
            {
                why = "ADL 功耗读数超出合理范围（" + w.ToString("0.0") + " W）";
                return false;
            }
            watts = w;
            why = "";
            return true;
        }

        private void CloseContext()
        {
            if (_context != IntPtr.Zero)
            {
                try { ADL2_Main_Control_Destroy(_context); } catch (Exception) { }
                _context = IntPtr.Zero;
            }
            _adapterIndex = -1;
        }

        public void Dispose()
        {
            CloseContext();
            _tried = false;
            _ok = false;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr MainMemoryAllocDelegate(int size);

        private enum PowerType { TotalPower = 0, PptPower = 1, SocketPower = 2, ChipPower = 3 }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdapterInfo
        {
            public int Size;
            public int AdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)] public string Udid;
            public int BusNumber;
            public int DeviceNumber;
            public int FunctionNumber;
            public int VendorId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)] public string AdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)] public string DisplayName;
            public int Present;
            public int Exist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)] public string DriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)] public string DriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)] public string PnpString;
            public int OSDisplayIndex;
        }

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int ADL2_Main_Control_Create(MainMemoryAllocDelegate callback, int connectedAdapters, ref IntPtr context);
        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int ADL2_Main_Control_Destroy(IntPtr context);
        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, ref int count);
        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr info, int size);
        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int ADL2_Overdrive_Caps(IntPtr context, int adapterIndex, ref int supported, ref int enabled, ref int version);
        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int ADL2_Overdrive6_CurrentPower_Get(IntPtr context, int adapterIndex, PowerType powerType, ref int currentValue);
    }
}
