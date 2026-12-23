using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HUDNote.Views;

namespace HUDNote.Services
{
    /// <summary>
    /// v3.1.0 游戏日历诊断（只读、离屏）：临时账本目录里造一批示例会话，切到日历 Tab 量布局并出 PNG。
    /// 不碰用户真实账本（UseDirectoryForTest 指向临时目录，结束后还原）。
    /// </summary>
    public static class CalendarAudit
    {
        public static string Run(string shotPath)
        {
            var sb = new StringBuilder();
            string tmp = Path.Combine(Path.GetTempPath(), "hudnote-calendar-audit-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);
                UsageStore.UseDirectoryForTest(tmp);
                Seed();

                var w = new SettingsWindow();
                w.Bind(new AppSettings());
                w.SetScreens(null, 0);
                w.Opacity = 0;
                w.MoveOffscreen();
                w.Show();
                w.UpdateLayout();
                w.ShowCalendarForAudit();
                w.UpdateLayout();
                System.Threading.Thread.Sleep(100);
                w.UpdateLayout();
                sb.AppendLine(w.CalendarAuditReport());
                if (!string.IsNullOrEmpty(shotPath))
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(shotPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        SavePng(w, shotPath);

                        // 深色主题同一页，看热力色/文字对比是否跟着变
                        try
                        {
                            ThemeManager.Apply(ThemeManager.Dark);
                            w.UpdateLayout();
                            System.Threading.Thread.Sleep(80);
                            w.UpdateLayout();
                            SavePng(w, VariantPath(shotPath, "-dark"));
                        }
                        finally { ThemeManager.Apply(ThemeManager.Light); }
                        w.UpdateLayout();
                        System.Threading.Thread.Sleep(60);
                        w.UpdateLayout();

                        // 按游戏统计切到「今年」（经 Checked 事件），看区间切换与指标行
                        w.ShowCalendarStatsRangeForAudit(StatsRange.Year);
                        w.UpdateLayout();
                        System.Threading.Thread.Sleep(80);
                        w.UpdateLayout();
                        sb.AppendLine("-- 游戏统计（今年）--");
                        sb.AppendLine(w.CalendarAuditReport());
                        SavePng(w, VariantPath(shotPath, "-year"));

                        // 当日明细
                        w.ShowCalendarDayForAudit(DateTime.Today);
                        w.UpdateLayout();
                        System.Threading.Thread.Sleep(80);
                        w.UpdateLayout();
                        sb.AppendLine(w.CalendarDayAuditReport());
                        SavePng(w, VariantPath(shotPath, "-day"));

                        // 第三页：游戏档案
                        w.ShowArchiveForAudit();
                        w.UpdateLayout();
                        System.Threading.Thread.Sleep(80);
                        w.UpdateLayout();
                        sb.AppendLine("-- 游戏档案 --");
                        sb.AppendLine(w.ArchiveAuditReport());
                        SavePng(w, VariantPath(shotPath, "-archive"));
                        sb.AppendLine("shot=" + shotPath + " (+ -dark, -year, -day, -archive)");
                    }
                    catch (Exception ex) { sb.AppendLine("shot FAIL: " + ex.Message); }
                }
                w.CloseForShutdown();
            }
            finally
            {
                UsageStore.UseDirectoryForTest(null);
                try { Directory.Delete(tmp, true); } catch (Exception) { }
            }
            return sb.ToString();
        }

        private static void Seed()
        {
            DateTime now = DateTime.Today;
            // 示例游戏（路径/名称与真实记录结构一致，仅为看布局）
            var games = new[]
            {
                new { Exe = @"C:\Games\BlackMyth\b1-Win64-Shipping.exe", Name = "黑神话：悟空", Fps = 61.4, Low = 42.0, Ft = 16.3, Cpu = 48.0, Gpu = 92.0, Cpw = 94.0, Gpw = 228.0 },
                new { Exe = @"C:\Games\dota2\dota2.exe", Name = "dota2", Fps = 112.0, Low = 71.0, Ft = 8.9, Cpu = 31.0, Gpu = 68.0, Cpw = 62.0, Gpw = 150.0 },
                new { Exe = @"C:\Games\cs2\cs2.exe", Name = "cs2", Fps = 240.0, Low = 138.0, Ft = 4.2, Cpu = 40.0, Gpu = 55.0, Cpw = 71.0, Gpw = 118.0 },
            };
            int day = Math.Max(1, now.Day);
            // 当月分布：1/2/5/8/... 不超过今天
            int[] offsets = { 0, 1, 2, 4, 6, 9, 12, 16 };
            for (int k = 0; k < offsets.Length; k++)
            {
                int d = day - offsets[k];
                if (d < 1) continue;
                var g = games[k % games.Length];
                var start = new DateTime(now.Year, now.Month, d, 20 + (k % 3), 10, 0);
                AppendSession(g.Exe, g.Name, start, 1500 + k * 420, g.Fps, g.Low, g.Ft, g.Cpu, g.Gpu, g.Cpw, g.Gpw);
                if (k % 3 == 0)
                    AppendSession(games[(k + 1) % games.Length].Exe, games[(k + 1) % games.Length].Name,
                        start.AddMinutes(45), 900, games[(k + 1) % games.Length].Fps, games[(k + 1) % games.Length].Low,
                        games[(k + 1) % games.Length].Ft, games[(k + 1) % games.Length].Cpu, games[(k + 1) % games.Length].Gpu,
                        games[(k + 1) % games.Length].Cpw, games[(k + 1) % games.Length].Gpw);
            }
            // 上个月的 dota2（用于跨月变化对比）
            DateTime prev = new DateTime(now.Year, now.Month, 1).AddMonths(-1);
            var ps = new DateTime(prev.Year, prev.Month, Math.Min(12, DateTime.DaysInMonth(prev.Year, prev.Month)), 21, 0, 0);
            AppendSession(games[1].Exe, games[1].Name, ps, 5400, 95.5, 70.0, 10.5, 33.0, 70.0, 66.0, 182.0);

            // 真实存在的 exe（记事本）：让游戏列表的「读 exe 程序图标」在审计里也有真实样本
            string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            if (File.Exists(notepad) && day > 3)
                AppendSession(notepad, "notepad", new DateTime(now.Year, now.Month, day - 3, 10, 0, 0),
                    1200, 60.0, 60.0, 16.7, 4.0, 3.0, 12.0, 8.0);
        }

        private static void AppendSession(string exe, string name, DateTime start, double dur,
            double fps, double low, double ft, double cpu, double gpu, double cpw, double gpw)
        {
            UsageStore.Append(new UsageSession
            {
                ExePath = exe,
                Name = name,
                StartLocal = UsageTime.FormatLocal(start),
                EndLocal = UsageTime.FormatLocal(start.AddSeconds(dur)),
                ClosedReason = UsageStore.ClosedExit,
                DurationSec = dur,
                AvgFps = fps,
                Low1Pct = low,
                AvgFrameTimeMs = ft,
                AvgCpuPct = cpu,
                AvgGpuPct = gpu,
                AvgCpuPowerW = cpw,
                AvgGpuPowerW = gpw,
                SampleCount = (int)(dur / 1.0)
            });
        }

        private static string VariantPath(string path, string suffix)
        {
            return Path.Combine(Path.GetDirectoryName(path) ?? "",
                Path.GetFileNameWithoutExtension(path) + suffix + Path.GetExtension(path));
        }

        private static void SavePng(Window w, string path)
        {
            var fe = w.Content as FrameworkElement;
            if (fe == null) return;
            int pw = Math.Max(1, (int)Math.Ceiling(fe.ActualWidth));
            int ph = Math.Max(1, (int)Math.Ceiling(fe.ActualHeight));
            // 内容根是透明的，直接渲染出来透明区会变黑；先铺一层当前主题页底色再叠内容
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = w.TryFindResource("PageBg") as Brush ?? Brushes.White;
                dc.DrawRectangle(bg, null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                var vb = new VisualBrush(fe) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
                dc.DrawRectangle(vb, null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
            }
            var rtb = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
        }
    }
}
