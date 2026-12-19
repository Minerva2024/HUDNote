using System;
using System.Collections.Generic;

namespace PerfOverlay.Services
{
    /// <summary>
    /// DLSS 帧生成识别：按 PresentId 出屏翻转差分均值估算倍率（允许小数）。
    ///
    /// ── 实测结论（2026-12-18，XC2 + DLSS 2X + RTX 5080 / PresentMon 2.6.0）──
    /// 1) DLSS 生成的帧不作为独立 Present 出现在 CSV 里：每行都是应用提交的真实帧，
    ///    FrameType 恒 Application；但生成帧确实送到屏幕，--v2_metrics 配合
    ///    --write_display_metadata 带出的 PresentId 在出屏翻转时递增。
    /// 2) 2× 下相邻真实帧的 PresentId 差分均值 ≈2.02；未开时 ≈1~1.1。
    ///    所以倍率 = 差分均值。插帧由 pacer 异步调度，偶数档位也会掺 1/3/5
    ///    这样的奇数差分，动态倍率还会落在 2.5 之类 —— 不要求整数。
    ///
    /// ── 判据（v2.4）────────────────────────────────────────────
    /// · 只统计方向一致、差值在 1..MaxDiff 的相邻差分（回绕/重置对丢弃），求均值；
    /// · 有效对 &lt; MinPairs → 返回 0；
    /// · 均值不在 [MinRatio, MaxRatio] → 返回 0（含未开的 ~1.0 与卡顿灰区）；
    /// · 不再四舍五入到整数，也不再要求「众数占比 ≥55%」；
    /// · 跨快照稳定性交由 PresentMonEngine 的 SameRatio 判定。
    /// 返回 0 表示「认不出/未开」，与「倍率≈1」区分开。
    ///
    /// ── 限制 ──────────────────────────────────────────────────
    /// · 30fps@60Hz 垂直同步重复显示时差分也是 2，与 2× 不可区分；
    /// · 差分 &gt; MaxDiff 视为异常跳变丢弃；动态倍率取 2 秒窗口均值；
    /// · FSR FG / XeSS XeFG 若让生成帧占独立 Present 行，差分≈1 会隐藏而非乱报。
    /// </summary>
    public static class FrameGen
    {
        /// <summary>倍率下限。低于此值（含未开的 ~1.0）视为未识别。</summary>
        public const double MinRatio = 1.5;
        /// <summary>倍率上限，覆盖多帧生成最高档并留抖动余量。</summary>
        public const double MaxRatio = 6.5;
        /// <summary>相邻两次快照的倍率差不超过此值，视为同一稳定倍率。</summary>
        public const double StableTolerance = 0.2;

        private const int MinPairs = 20;
        private const uint MaxDiff = 16;

        /// <summary>两次倍率是否算「同一档」：差值在容差内。</summary>
        public static bool SameRatio(double a, double b)
        {
            return Math.Abs(a - b) <= StableTolerance;
        }

        /// <summary>
        /// 从一段连续真实帧的 PresentId 序列（按时间顺序或逆序均可）估算平均出屏倍率
        /// （1.5..6.5，允许小数）。识别不到返回 0。
        /// </summary>
        public static double EstimateMultiplier(IList<ulong> presentIds)
        {
            if (presentIds == null || presentIds.Count < MinPairs + 1) return 0;

            // 调用方可能按时间正序或逆序传入（引擎窗口从最新往回扫）；中途还可能有
            // PresentId 重置。先数两种方向的合法对（差 1..16），谁多就按哪个方向统计。
            int ascPairs = 0, descPairs = 0;
            for (int i = 1; i < presentIds.Count; i++)
            {
                ulong a = presentIds[i - 1], b = presentIds[i];
                if (b > a && b - a <= MaxDiff) ascPairs++;
                if (a > b && a - b <= MaxDiff) descPairs++;
            }
            bool descending = descPairs > ascPairs;

            int pairs = 0;
            double sumDiff = 0;
            for (int i = 1; i < presentIds.Count; i++)
            {
                ulong a = presentIds[i - 1], b = presentIds[i];
                ulong d;
                if (descending)
                {
                    if (a <= b) continue;          // 回退 / 重置：这一对不要
                    d = a - b;
                }
                else
                {
                    if (b <= a) continue;
                    d = b - a;
                }
                if (d > MaxDiff) continue;         // 异常跳变：不要
                pairs++;
                sumDiff += d;
            }
            if (pairs < MinPairs) return 0;

            double ratio = sumDiff / pairs;
            if (ratio < MinRatio || ratio > MaxRatio) return 0;
            return ratio;
        }
    }
}
