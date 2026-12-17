using System;
using System.Diagnostics;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 本程序本次运行时长（从进程启动起算，退出即清零，对应浮窗显示项「运行时长」）。
    ///
    /// 用 Stopwatch 而不是两个 DateTime 做差：系统时间被 NTP 校正或用户手动改动时，
    /// 单调时钟不会被拉回 / 跳过；也不需要 Process.StartTime（要拿进程句柄，多一条失败路径）。
    ///
    /// 计时起点：App.StartupCore 一开始就调 <see cref="Touch"/>，让静态构造发生在
    /// 任何 UI / 采集初始化之前 —— 否则「第一次刷新才启动秒表」会把前面那几百毫秒漏掉。
    /// </summary>
    public static class AppRuntime
    {
        private static readonly Stopwatch _sw = Stopwatch.StartNew();

        /// <summary>触发静态构造；在程序启动最早处调用，把计时起点钉在进程启动时刻。</summary>
        public static void Touch() { }

        /// <summary>
        /// 时:分:秒。小时不按 24 取模：跑了 1 天 2 小时显示 26:05:09，
        /// 与浮窗占位符 "88:88:88" 的位数习惯一致；超过 99 小时自然扩成三位。
        /// </summary>
        public static string FormatUptime(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            long h = (long)t.TotalHours;
            return string.Format("{0:00}:{1:00}:{2:00}", h, t.Minutes, t.Seconds);
        }

        public static string FormatUptime() { return FormatUptime(_sw.Elapsed); }

        /// <summary>自检用：直接读当前已运行的秒数，验证秒表在走。</summary>
        public static TimeSpan Elapsed { get { return _sw.Elapsed; } }
    }
}
