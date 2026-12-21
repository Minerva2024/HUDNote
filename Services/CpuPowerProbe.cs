using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace PerfOverlay.Services
{
    /// <summary>
    /// CPU 封装功耗（W）：两条路径按优先级取第一个可用的 ——
    ///   1) v2.4.6 起优先 Windows 11 Energy Meter Interface（EMI）：免驱动、免管理员，
    ///      读系统暴露的 RAPL package 计数器，Intel 与 AMD 都支持（见 EmiCpuPowerProbe）；
    ///   2) 回退 PawnIO + IntelMSR 读 Intel RAPL（仅 Intel，需驱动+管理员）：
    ///      0x606 MSR_RAPL_POWER_UNIT   bits[12:8] = ESU，能量单位 = 1 / 2^ESU 焦耳
    ///      0x611 MSR_PKG_ENERGY_STATUS low 32 位 = 封装能量累计计数（32 位回绕）
    /// 相邻两轮采样差分：power(W) = Δ能量 ÷ Δ时间。第一轮只建立基线，不给值。
    ///
    /// 旧版只走 PawnIO+IntelMSR，AMD 的 RAPL 在 0xC001029B、模块没放行，读不到就隐藏。
    /// EMI 绕开 MSR，因此 AMD 也能读到 CPU 封装功耗。
    /// </summary>
    public sealed class CpuPowerProbe : IDisposable
    {
        private const uint MsrRaplPowerUnit = 0x00000606;
        private const uint MsrPkgEnergyStatus = 0x00000611;
        private const string IntelModuleResource = "PerfOverlay.IntelMSR.bin";
        private const string IntelModuleName = "IntelMSR.bin";

        /// <summary>两次采样间隔下限：太短的差分被计时抖动放大。</summary>
        private const double MinIntervalSec = 0.05;
        /// <summary>指数平滑系数：0.5 兼顾响应与抖动（默认 0.5s 刷新即约 1 秒时间常数）。</summary>
        private const double EmaAlpha = 0.5;

        private EmiCpuPowerProbe _emi;
        private bool _useEmi;
        private PawnIoBridge _io;
        private bool _moduleLoaded;
        private bool _tried;
        private bool _ok;
        private string _why = "未探测";
        private string _state = "";

        private double _energyUnit;
        private bool _hasPrev;
        private uint _prevRaw;
        private long _prevTicks;

        private bool _hasWatts;
        private double _watts;

        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public bool Available { get { return _ok; } }
        public string Status { get { return _why; } }

        /// <summary>unsupported / not_installed / no_access / module_missing / module_failed / read_failed / ready。</summary>
        public string State { get { return _state; } }

        private static bool Supported
        {
            get { return PawnIoCpuTemp.IsIntel && PawnIoCpuTemp.CpuFamily == 0x06; }
        }

        public bool Probe()
        {
            if (_tried) return _ok;
            _tried = true;
            _ok = false;

            // v2.4.6：优先走 Windows 11 EMI（免驱动、免管理员，Intel/AMD 通吃）。
            // 失败再回退老 PawnIO+IntelMSR 路线（仅 Intel）。
            if (_emi == null) _emi = new EmiCpuPowerProbe();
            if (_emi.Probe())
            {
                _useEmi = true;
                _ok = true;
                _state = "ready";
                _why = "就绪（RAPL，Windows Energy Meter）";
                return true;
            }

            if (!Supported)
            {
                _why = "CPU 功耗不可用：EMI 无法读取，PawnIO 路线仅支持 Intel（" + _emi.Status + "）";
                _state = "unsupported";
                return false;
            }

            if (_io == null) _io = new PawnIoBridge();
            string why;
            if (!_io.Open(out why))
            {
                bool device = PawnIoBridge.DeviceInstancePresent();
                bool registered = PawnIoBridge.IsServiceRegistered();
                _why = device && registered ? "无法访问 PawnIO 设备（需要管理员运行）" : "未安装 PawnIO 驱动（CPU 功耗需要该组件）";
                _state = device && registered ? "no_access" : "not_installed";
                _io.Dispose();
                _io = null;
                return false;
            }

            if (!_moduleLoaded)
            {
                byte[] image = ReadModuleImage();
                if (image == null)
                {
                    _why = "安装包内缺少 " + IntelModuleName;
                    _state = "module_missing";
                    return false;
                }
                if (!_io.TryLoadModule(image, IntelModuleName, out why))
                {
                    _why = why;
                    _state = "module_failed";
                    return false;
                }
                _moduleLoaded = true;
            }

            ulong unitRaw;
            if (!_io.TryReadMsr(MsrRaplPowerUnit, out unitRaw, out why))
            {
                _why = "MSR 0x606 读取失败：" + why;
                _state = "read_failed";
                return false;
            }
            int esu = (int)((unitRaw >> 8) & 0x1F);
            if (esu <= 0 || esu > 24)
            {
                _why = string.Format("MSR 0x606 的能量单位异常（ESU={0}）", esu);
                _state = "read_failed";
                return false;
            }
            _energyUnit = 1.0 / Math.Pow(2.0, esu);

            ulong first;
            if (!_io.TryReadMsr(MsrPkgEnergyStatus, out first, out why))
            {
                _why = "MSR 0x611 读取失败：" + why;
                _state = "read_failed";
                return false;
            }
            _prevRaw = (uint)(first & 0xFFFFFFFFu);
            _prevTicks = _clock.ElapsedTicks;
            _hasPrev = true;
            _hasWatts = false;

            _ok = true;
            _state = "ready";
            _why = "就绪（RAPL，PawnIO）";
            return true;
        }

        /// <summary>读一次功耗（W）。第一轮只建立基线返回 false；读不到时 why 给出原因。</summary>
        public bool TryRead(out double watts, out string why)
        {
            watts = 0;
            if (!Probe())
            {
                why = _why;
                return false;
            }

            if (_useEmi)
            {
                if (_emi.TryRead(out watts, out why)) return true;
                _state = _emi.State;
                _why = _emi.Status;
                return false;
            }

            ulong raw;
            if (!_io.TryReadMsr(MsrPkgEnergyStatus, out raw, out why))
            {
                _state = "read_failed";
                _why = "MSR 0x611 读取失败：" + why;
                return false;
            }

            long now = _clock.ElapsedTicks;
            double dt = (double)(now - _prevTicks) / Stopwatch.Frequency;
            if (!_hasPrev || dt < MinIntervalSec)
            {
                why = "采样间隔不足，等待下一轮";
                return false;
            }

            uint cur = (uint)(raw & 0xFFFFFFFFu);
            uint delta = unchecked(cur - _prevRaw);   // 32 位自然回绕
            _prevRaw = cur;
            _prevTicks = now;

            double p = delta * _energyUnit / dt;
            if (p < 0 || p > 1500)
            {
                why = string.Format("功耗读数超出合理范围（{0:0.0} W）", p);
                _state = "read_failed";
                return false;
            }
            if (_hasWatts) _watts = _watts * (1.0 - EmaAlpha) + p * EmaAlpha;
            else { _watts = p; _hasWatts = true; }

            watts = _watts;
            why = "";
            return true;
        }

        private static byte[] ReadModuleImage()
        {
            string[] sidecars = new string[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", IntelModuleName),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, IntelModuleName)
            };
            foreach (string p in sidecars)
            {
                try { if (File.Exists(p)) return File.ReadAllBytes(p); }
                catch (Exception) { }
            }
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(IntelModuleResource))
                {
                    if (s == null) return null;
                    var buf = new byte[s.Length];
                    int read = 0;
                    while (read < buf.Length)
                    {
                        int n = s.Read(buf, read, buf.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    return buf;
                }
            }
            catch (Exception) { return null; }
        }

        public void Dispose()
        {
            if (_emi != null)
            {
                try { _emi.Dispose(); } catch (Exception) { }
                _emi = null;
            }
            _useEmi = false;
            if (_io != null)
            {
                try { _io.Dispose(); } catch (Exception) { }
                _io = null;
            }
            _moduleLoaded = false;
            _tried = false;
            _ok = false;
            _hasPrev = false;
            _hasWatts = false;
        }
    }
}
