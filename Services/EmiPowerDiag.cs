using System;
using System.Globalization;
using System.Text;
using System.Threading;

namespace PerfOverlay.Services
{
    /// <summary>
    /// --cpu-power-diag 诊断：直接读 EMI 探针若干次，验证 Windows Energy Meter 是否可用、
    /// 读数是否合理；同时打印处理器信息。只读，不改配置、不碰正在运行的浮窗会话。
    /// </summary>
    internal static class EmiPowerDiag
    {
        public static int Run(int seconds)
        {
            if (seconds < 2) seconds = 2;
            if (seconds > 20) seconds = 20;

            var sb = new StringBuilder();
            sb.AppendLine("PerfOverlay CPU 功耗诊断（Windows Energy Meter Interface）");
            sb.AppendLine("  OS: " + Environment.OSVersion.VersionString);
            sb.AppendLine("  CPU: " + (PawnIoCpuTemp.CpuName ?? "未知"));
            sb.AppendLine("  Intel=" + PawnIoCpuTemp.IsIntel + "  AMD=" + !PawnIoCpuTemp.IsIntel);
            sb.AppendLine();

            var emi = new EmiCpuPowerProbe();
            sb.AppendLine("  EMI Probe: " + (emi.Probe() ? "可用" : "不可用")
                          + "  state=" + emi.State + "  why=" + emi.Status);
            if (emi.Available)
            {
                sb.AppendLine("  package 通道数: " + emi.PackageCount + "  基线能量: " + emi.LastEnergyPwh + " pWh");
                sb.AppendLine("  采样（每 0.5 秒，共 " + seconds + " 秒）：");
                int n = seconds * 2;
                double sum = 0; int count = 0;
                for (int i = 0; i < n; i++)
                {
                    Thread.Sleep(500);
                    double w; string why;
                    if (emi.TryRead(out w, out why))
                    {
                        sb.AppendLine(string.Format("    #{0}: {1:0.0} W  (energy={2} pWh)", i + 1, w, emi.LastEnergyPwh));
                        sum += w; count++;
                    }
                    else
                        sb.AppendLine("    #" + (i + 1) + ": -- (" + why + ")");
                }
                if (count > 0)
                    sb.AppendLine(string.Format("  平均: {0:0.0} W（{1}/{2} 次有效）",
                        sum / count, count, n));
            }
            emi.Dispose();

            sb.AppendLine();
            sb.AppendLine("  说明：应用内 CPU 功耗现在优先走上面这条 EMI 路径（Intel/AMD 通用，免驱动）；");
            sb.AppendLine("        EMI 不可用时才回退 PawnIO+IntelMSR（仅 Intel，需驱动+管理员）。");

            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "perfoverlay-cpupower-diag.txt");
            try { System.IO.File.WriteAllText(path, sb.ToString(), Encoding.UTF8); } catch (Exception) { }
            return 0;
        }
    }
}
