using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace PerfOverlay.Services
{
    /// <summary>
    /// --fg-probe 探针：抓一段 PresentMon 2.x 原始 CSV（--v2_metrics --track_frame_type
    /// --write_display_metadata），回答「DLSS 帧生成到底给了什么信号」：
    ///   1) FrameType 列对 DLSS 有没有值（Generated / Application / 空）；
    ///   2) 帧间隔的真实节奏（是否均匀、是否交替、各相位中位数）；
    ///   3) 每帧 GPU/CPU 列（MsGPUBusy / MsGPUTime / MsCPUBusy）在真实帧与生成帧之间是否有差异；
    ///   4) 供离线分析的原始行另存为 %TEMP%\perfoverlay-fgprobe.csv。
    /// 只读不改：不碰正在运行的浮窗采集会话（自己的会话名 + 退出前显式终止）。
    /// </summary>
    internal static class FgProbe
    {
        public static int Run(int seconds)
        {
            if (seconds < 3) seconds = 3;
            if (seconds > 30) seconds = 30;

            var sb = new StringBuilder();
            sb.AppendLine("PerfOverlay 帧生成探针（PresentMon v2 + track_frame_type）");
            sb.AppendLine();

            string pm = MonitorHost.PresentMonPath();
            sb.AppendLine("  PresentMon: " + pm);
            if (!File.Exists(pm))
            {
                sb.AppendLine("  ✗ 不存在");
                return Write(sb, 2);
            }

            string session = "PerfOverlayFg_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var psi = new ProcessStartInfo
            {
                FileName = pm,
                Arguments = "--output_stdout --no_console_stats --v2_metrics --track_frame_type "
                          + "--write_display_metadata --exclude PerfOverlay.exe "
                          + "--session_name " + session,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(pm)
            };

            var lines = new List<string>(40000);
            var err = new StringBuilder();
            Process p = null;
            try
            {
                p = Process.Start(psi);
                if (p == null) { sb.AppendLine("  ✗ 启动失败"); return Write(sb, 2); }

                var t = new Thread(() =>
                {
                    try
                    {
                        string l;
                        while ((l = p.StandardOutput.ReadLine()) != null)
                            lock (lines) { if (lines.Count < 300000) lines.Add(l); }
                    }
                    catch (Exception) { }
                });
                t.IsBackground = true; t.Start();

                var te = new Thread(() =>
                {
                    try
                    {
                        string l;
                        while ((l = p.StandardError.ReadLine()) != null)
                            lock (err) { if (err.Length < 1200) err.AppendLine(l); }
                    }
                    catch (Exception) { }
                });
                te.IsBackground = true; te.Start();

                Thread.Sleep(seconds * 1000);
            }
            catch (Exception ex)
            {
                sb.AppendLine("  ✗ 异常: " + ex.Message);
                return Write(sb, 2);
            }
            finally
            {
                try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(1500); } } catch (Exception) { }
                TerminateSession(pm, session);
            }

            List<string> snap;
            lock (lines) { snap = new List<string>(lines); }
            sb.AppendLine("  读到行数: " + snap.Count);
            string e0; lock (err) { e0 = err.ToString().Trim(); }
            if (e0.Length > 0) sb.AppendLine("  采集器 stderr: " + e0.Replace("\n", " | "));
            sb.AppendLine();

            if (snap.Count < 2)
            {
                sb.AppendLine("✗ 没有数据行（权限 / 会话 / 反作弊）");
                return Write(sb, 2);
            }

            var hdr = SplitCsv(snap[0]);
            for (int i = 0; i < hdr.Length; i++) hdr[i] = hdr[i].Trim();
            sb.AppendLine("  表头（" + hdr.Length + " 列）: " + string.Join(" | ", hdr));
            sb.AppendLine();

            int iApp = IndexOf(hdr, "Application");
            int iPid = IndexOf(hdr, "ProcessID");
            int iChain = IndexOf(hdr, "SwapChainAddress");
            int iType = IndexOf(hdr, "FrameType");
            int iBetween = IndexOf(hdr, "FrameTime");
            if (iBetween < 0) iBetween = IndexOf(hdr, "MsBetweenPresents");
            int iPresent = IndexOf(hdr, "MsInPresentAPI");
            int iGpuBusy = IndexOf(hdr, "GPUBusy");
            if (iGpuBusy < 0) iGpuBusy = IndexOf(hdr, "MsGPUBusy");
            int iGpuTime = IndexOf(hdr, "GPUTime");
            if (iGpuTime < 0) iGpuTime = IndexOf(hdr, "MsGPUTime");
            int iCpuBusy = IndexOf(hdr, "CPUBusy");
            if (iCpuBusy < 0) iCpuBusy = IndexOf(hdr, "MsCPUBusy");
            int iCpuWait = IndexOf(hdr, "CPUWait");
            if (iCpuWait < 0) iCpuWait = IndexOf(hdr, "MsCPUWait");
            int iDisplay = IndexOf(hdr, "DisplayLatency");
            int iShown = IndexOf(hdr, "DisplayedTime");
            int iMode = IndexOf(hdr, "PresentMode");
            int iStart = IndexOf(hdr, "CPUStartTime");
            int iPresentId = IndexOf(hdr, "PresentId");
            int iDispChange = IndexOf(hdr, "MsBetweenDisplayChange");
            int iUntil = IndexOf(hdr, "MsUntilDisplayed");

            sb.AppendLine("  关键列索引: FrameType=" + iType + "  MsBetweenPresents=" + iBetween
                          + "  MsGPUBusy=" + iGpuBusy + "  MsGPUTime=" + iGpuTime
                          + "  MsCPUBusy=" + iCpuBusy + "  CPUStartTime=" + iStart
                          + "  PresentMode=" + iMode);
            sb.AppendLine();

            // 按进程统计
            var perApp = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var rows = new List<string[]>(Math.Min(snap.Count, 40000));
            for (int i = 1; i < snap.Count; i++)
            {
                if (snap[i].Length == 0) continue;
                var f = SplitCsv(snap[i]);
                if (f.Length < 5) continue;
                rows.Add(f);
                string app = iApp >= 0 && iApp < f.Length ? f[iApp] : "?";
                int c; perApp.TryGetValue(app, out c); perApp[app] = c + 1;
            }
            var apps = new List<KeyValuePair<string, int>>(perApp);
            apps.Sort((a, b) => b.Value.CompareTo(a.Value));
            sb.AppendLine("  ---- 各进程行数 ----");
            foreach (var kv in apps) sb.AppendLine("    " + kv.Key.PadRight(26) + kv.Value);
            sb.AppendLine();

            if (apps.Count == 0) { sb.AppendLine("✗ 无有效数据行"); return Write(sb, 2); }

            // 目标进程：行数最多且不是 dwm / 桌面的那个；若 --fg-proc 指定则优先
            string wantProc = Environment.GetEnvironmentVariable("PERFOVERLAY_FG_PROC");
            string target = apps[0].Key;
            if (!string.IsNullOrEmpty(wantProc))
            {
                foreach (var kv in apps)
                    if (string.Equals(kv.Key, wantProc, StringComparison.OrdinalIgnoreCase)) { target = kv.Key; break; }
            }
            else
            {
                foreach (var kv in apps)
                {
                    if (string.Equals(kv.Key, "dwm.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    target = kv.Key; break;
                }
            }
            sb.AppendLine("  目标进程: " + target);
            sb.AppendLine();

            // 目标进程按 swapchain 分组，取行数最多的一条链
            var perChain = new Dictionary<string, List<string[]>>();
            foreach (var f in rows)
            {
                string app = iApp >= 0 && iApp < f.Length ? f[iApp] : "?";
                if (!string.Equals(app, target, StringComparison.OrdinalIgnoreCase)) continue;
                string ch = iChain >= 0 && iChain < f.Length ? f[iChain] : "?";
                List<string[]> list;
                if (!perChain.TryGetValue(ch, out list)) { list = new List<string[]>(); perChain[ch] = list; }
                list.Add(f);
            }
            List<string[]> main = null; string mainChain = "";
            foreach (var kv in perChain)
                if (main == null || kv.Value.Count > main.Count) { main = kv.Value; mainChain = kv.Key; }
            if (main == null || main.Count == 0) { sb.AppendLine("✗ 目标进程没有数据行"); return Write(sb, 2); }
            sb.AppendLine("  主 swapchain: " + mainChain + "  行数: " + main.Count + "  （共 " + perChain.Count + " 条链）");

            // 1) FrameType 分布
            sb.AppendLine();
            sb.AppendLine("  ---- FrameType 分布 ----");
            if (iType < 0) sb.AppendLine("    （表头没有 FrameType 列）");
            else
            {
                var cnt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in main)
                {
                    string v = iType < f.Length ? f[iType].Trim() : "";
                    if (v.Length == 0) v = "(空)";
                    int c; cnt.TryGetValue(v, out c); cnt[v] = c + 1;
                }
                foreach (var kv in cnt) sb.AppendLine("    " + kv.Key.PadRight(16) + kv.Value);
            }

            // 2) 帧间隔序列样本 + 直方图
            sb.AppendLine();
            sb.AppendLine("  ---- 帧间隔（MsBetweenPresents）----");
            var iv = new List<double>();
            var typeOf = new List<int>();
            double sumGpuBusy = 0, sumGpuTime = 0, sumCpuBusy = 0;
            int nGpuBusy = 0;
            for (int i = 0; i < main.Count; i++)
            {
                var f = main[i];
                double v; string s;
                if (iBetween >= 0 && iBetween < f.Length && TryD(f[iBetween], out v) && v > 0 && v < 5000) iv.Add(v);
                typeOf.Add(iType >= 0 && iType < f.Length ? f[iType].Trim().GetHashCode() : 0);
                if (iGpuBusy >= 0 && iGpuBusy < f.Length && TryD(f[iGpuBusy], out v)) { sumGpuBusy += v; nGpuBusy++; }
                if (iGpuTime >= 0 && iGpuTime < f.Length && TryD(f[iGpuTime], out v)) sumGpuTime += v;
                if (iCpuBusy >= 0 && iCpuBusy < f.Length && TryD(f[iCpuBusy], out v)) sumCpuBusy += v;
                s = null;
            }
            sb.AppendLine("    样本数: " + iv.Count + "  均值: " + Mean(iv).ToString("0.000")
                          + "  中位: " + Median(iv).ToString("0.000"));
            if (nGpuBusy > 0)
                sb.AppendLine("    平均 MsGPUBusy=" + (sumGpuBusy / nGpuBusy).ToString("0.000")
                              + "  MsGPUTime=" + (sumGpuTime / main.Count).ToString("0.000")
                              + "  MsCPUBusy=" + (sumCpuBusy / main.Count).ToString("0.000"));
            sb.AppendLine("    前 40 个间隔(ms): " + JoinDoubles(iv, 0, Math.Min(40, iv.Count)));

            if (iv.Count > 4)
            {
                // 直方图：按 1ms 分箱（从 0 到中位的 2 倍）
                double med = Median(iv);
                int bins = Math.Max(8, (int)Math.Ceiling(med * 2.0 / 1.0) + 4);
                var hist = new int[bins];
                int over = 0;
                foreach (var v in iv)
                {
                    int b = (int)Math.Floor(v);
                    if (b < 0) continue;
                    if (b >= bins) over++; else hist[b]++;
                }
                sb.AppendLine("    直方图(1ms 箱):");
                for (int b = 0; b < bins; b++)
                    if (hist[b] > 0)
                        sb.AppendLine(string.Format("      {0,2}-{1,2}ms: {2,5}  {3}", b, b + 1, hist[b], new string('#', Math.Min(60, hist[b] * 60 / Math.Max(1, iv.Count)))));
                if (over > 0) sb.AppendLine("      >" + bins + "ms: " + over);
            }

            // 3) 相位节奏：k=2..6 相位组中位数（与 FrameGen.EstimateMultiplier 同口径）
            sb.AppendLine();
            sb.AppendLine("  ---- 相位分组中位数（k=2..6，按行序 i%k）----");
            for (int k = 2; k <= 6; k++)
            {
                var g = new List<double>[k];
                for (int j = 0; j < k; j++) g[j] = new List<double>();
                for (int i = 0; i < iv.Count; i++) g[i % k].Add(iv[i]);
                var sb2 = new StringBuilder();
                for (int j = 0; j < k; j++)
                    sb2.AppendFormat("g{0}:n={1},med={2:0.00}  ", j, g[j].Count, Median(g[j]));
                sb.AppendLine("    k=" + k + ": " + sb2);
            }
            var ids = new List<ulong>();
            for (int i = 0; i < main.Count; i++)
            {
                ulong pid2; double dummy;
                if (iPresentId >= 0 && iPresentId < main[i].Length && ulong.TryParse(main[i][iPresentId].Trim(), out pid2) && pid2 > 0)
                    ids.Add(pid2);
            }
            var diffHist = new Dictionary<ulong, int>();
            for (int i = 1; i < ids.Count; i++)
            {
                ulong dd = ids[i] > ids[i - 1] ? ids[i] - ids[i - 1] : 0;
                if (dd > 16) dd = 99;
                int cc; diffHist.TryGetValue(dd, out cc); diffHist[dd] = cc + 1;
            }
            var dh = new StringBuilder();
            foreach (var kv in diffHist) dh.AppendFormat("diff{0}×{1} ", kv.Key, kv.Value);
            sb.AppendLine("    PresentId 差分: " + dh);
            sb.AppendLine("    EstimateMultiplier(PresentId)=" + FrameGen.EstimateMultiplier(ids));
            sb.AppendLine("    PresentMode(最近5帧): " + Recent(main, iMode, 5));

            // 4) 存原始 CSV（目标进程主链 + 表头）
            string csvPath = Path.Combine(Path.GetTempPath(), "perfoverlay-fgprobe.csv");
            try
            {
                using (var w = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
                {
                    w.WriteLine(snap[0]);
                    // 用原始行重取：Split 后拼回可能改变引号，这里直接从 snap 里再筛一遍
                    for (int i = 1; i < snap.Count; i++)
                    {
                        if (snap[i].Length == 0) continue;
                        var f = SplitCsv(snap[i]);
                        if (f.Length < 5) continue;
                        string app = iApp >= 0 && iApp < f.Length ? f[iApp] : "";
                        if (!string.Equals(app, target, StringComparison.OrdinalIgnoreCase)) continue;
                        if (mainChain != "?" && !(iChain >= 0 && iChain < f.Length && f[iChain] == mainChain)) continue;
                        w.WriteLine(snap[i]);
                    }
                }
                sb.AppendLine();
                sb.AppendLine("  原始 CSV（目标主链）: " + csvPath);
            }
            catch (Exception ex) { sb.AppendLine("  写 CSV 失败: " + ex.Message); }

            sb.AppendLine("   前 12 帧原始行:");
            for (int i = 0; i < Math.Min(12, main.Count); i++)
                sb.AppendLine("     " + string.Join(",", main[i]));

            return Write(sb, 0);
        }

        private static string[] SplitCsv(string line)
        {
            // 简化 CSV 切分：兼容双引号包裹字段内的逗号
            var res = new List<string>(32);
            var cur = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"') { q = !q; continue; }
                if (c == ',' && !q) { res.Add(cur.ToString()); cur.Length = 0; continue; }
                cur.Append(c);
            }
            res.Add(cur.ToString());
            return res.ToArray();
        }

        private static int IndexOf(string[] hdr, string name)
        {
            for (int i = 0; i < hdr.Length; i++)
                if (string.Equals(hdr[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private static bool TryD(string s, out double v)
        {
            return double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        private static double Mean(List<double> a)
        {
            if (a.Count == 0) return 0;
            double s = 0; for (int i = 0; i < a.Count; i++) s += a[i];
            return s / a.Count;
        }

        private static double Median(List<double> a)
        {
            if (a.Count == 0) return 0;
            var c = new List<double>(a); c.Sort();
            return (c.Count & 1) == 1 ? c[c.Count / 2] : (c[c.Count / 2 - 1] + c[c.Count / 2]) * 0.5;
        }

        private static string JoinDoubles(List<double> a, int start, int count)
        {
            var sb = new StringBuilder();
            for (int i = start; i < start + count && i < a.Count; i++)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(a[i].ToString("0.00", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static string Recent(List<string[]> rows, int col, int n)
        {
            if (col < 0) return "(无)";
            var sb = new StringBuilder();
            for (int i = Math.Max(0, rows.Count - n); i < rows.Count; i++)
            {
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(col < rows[i].Length ? rows[i][col] : "");
            }
            return sb.ToString();
        }

        private static void TerminateSession(string pm, string session)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = pm,
                    Arguments = "--session_name " + session + " --terminate_existing_session --no_csv",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var x = Process.Start(psi))
                {
                    if (x != null)
                    {
                        x.WaitForExit(1500);
                        if (!x.HasExited) { try { x.Kill(); } catch (Exception) { } }
                    }
                }
            }
            catch (Exception) { }
        }

        private static int Write(StringBuilder sb, int code)
        {
            string path = Path.Combine(Path.GetTempPath(), "perfoverlay-fgprobe.txt");
            try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); } catch (Exception) { }
            return code;
        }
    }
}
