using System;
using System.Collections.Generic;

namespace PerfOverlay.Services
{
    /// <summary>
    /// DLSS 帧生成识别（v2.4.6 重写）。
    ///
    /// ── 为什么要重写 ────────────────────────────────────────────
    /// v2.3.0~2.4.5 只认 PresentId 差分（假设「生成帧不占 Present 行，2× 时差分≈2」）。
    /// 2026-12-21 在 XC2 + DLSS 2X + 5080 上实测发现信号变了：生成帧现在占独立 CSV 行，
    /// 每行 PresentId 只 +1（差分恒 1），FPS 行速率直接翻倍到 117。旧判据必然返回 0，
    /// 「生成帧」项整项隐藏 —— 这就是用户看到的失效。
    ///
    /// 关键佐证（同一硬件/游戏，跨天对比）：
    ///   12-20：59 行/秒 × 差分2  = 118 出屏/秒
    ///   12-21：118 行/秒 × 差分1 = 118 出屏/秒
    /// 出屏速率没变，变的是 CSV 记录方式。
    ///
    /// ── 新判据：四路信号自适应，按精度优先 ───────────────────────
    /// 1) FrameType：驱动/SDK 明确标记 generated（XeSS-FG / FSR FG 4.0）→ 精确；
    /// 2) PCL：游戏只对真实渲染帧发 Reflex/PCL 标记（DLSS FG）→ 真实帧数 = 有标记行数；
    ///    参考 GeraFPS Overlay（MIT）的做法：Generated = presented − game frames。
    /// 3) 帧间隔双峰：生成帧紧跟真实帧提交时，间隔呈「极短 + 长」交替，长间隔数 = 真实帧数；
    /// 4) PresentId 差分：老环境/历史 fixture 的兼容回退（老 CSV 无 PCL/FrameType 列）。
    /// 前三路算出的倍率语义是「总出屏 / 真实帧」，且 CSV 行已经是总出屏；
    /// 第四路的语义是「每个真实帧出的屏数」，CSV 行是真实帧，两者显示口径不同 —— 由 mode 区分。
    ///
    /// 返回 0 表示「认不出/未开」，与「倍率≈1」区分开；宁可隐藏也不乱报。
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
        /// <summary>帧间隔双峰判据：小于此值视为「紧邻提交」的短间隔（ms）。</summary>
        public const double ShortGapMs = 4.0;

        /// <summary>识别模式：决定「真实帧率 / 总出屏帧率」怎么从行数换算。</summary>
        public enum Mode
        {
            /// <summary>未识别。</summary>
            None = 0,
            /// <summary>CSV 行 = 真实帧；总出屏 = 行速率 × 倍率（历史环境）。</summary>
            DiffPresentId = 1,
            /// <summary>CSV 行 = 总出屏；真实帧 = 行速率 / 倍率（FrameType 精确标记）。</summary>
            FrameType = 2,
            /// <summary>CSV 行 = 总出屏；真实帧 = 行速率 / 倍率（PCL 标记估算）。</summary>
            PclMarker = 3,
            /// <summary>CSV 行 = 总出屏；真实帧 = 行速率 / 倍率（帧间隔双峰估算）。</summary>
            GapPattern = 4
        }

        /// <summary>一次估算的完整结果。</summary>
        public struct Result
        {
            public double Multiplier;
            public Mode Mode;
            public bool Ok { get { return Multiplier >= MinRatio && Mode != Mode.None; } }
            /// <summary>CSV 行是否是总出屏（前三路为 true，差分回退为 false）。</summary>
            public bool RowsAreTotal { get { return Mode == Mode.FrameType || Mode == Mode.PclMarker || Mode == Mode.GapPattern; } }
        }

        /// <summary>两次倍率是否算「同一档」：差值在容差内。</summary>
        public static bool SameRatio(double a, double b)
        {
            return Math.Abs(a - b) <= StableTolerance;
        }

        /// <summary>
        /// FrameType 列的值是否表示「驱动/SDK 明确标记的生成帧」。
        /// Application / Unspecified / NotSet / 空 = 真实帧；
        /// XeSS-FG（Intel_XEFG）、AMD-AFMF、AMD-FSR-FG、Generated 等 = 生成帧。
        /// 抽成纯函数便于自检覆盖各厂商取值。
        /// </summary>
        public static bool IsGeneratedFrameType(string frameType)
        {
            if (string.IsNullOrEmpty(frameType)) return false;
            string v = frameType.Trim();
            if (v.Length == 0) return false;
            if (v.Equals("Application", StringComparison.OrdinalIgnoreCase)
                || v.Equals("Unspecified", StringComparison.OrdinalIgnoreCase)
                || v.Equals("NotSet", StringComparison.OrdinalIgnoreCase)
                || v.Equals("Original", StringComparison.OrdinalIgnoreCase)
                || v.Equals("Presented", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>
        /// 多路信号自适应估算。参数都是同一个 2 秒窗口内的计数：
        /// totalRows 总行数；generatedByType FrameType 标生成的行数；realByPcl 有 PCL 标记的行数；
        /// gapsMs 相邻帧间隔（ms）；presentIds 出屏 PresentId 序列（差分回退用）。
        /// </summary>
        public static Result Estimate(int totalRows, int generatedByType, int realByPcl,
                                      IList<double> gapsMs, IList<ulong> presentIds)
        {
            // 1) FrameType 精确：驱动明确标了哪些行是生成的。
            if (generatedByType >= MinPairs / 2 && generatedByType < totalRows)
            {
                double k = RatioFromParts(totalRows, totalRows - generatedByType);
                if (k > 0) return new Result { Multiplier = k, Mode = Mode.FrameType };
            }

            // 2) PCL 标记：有标记的行 = 游戏真实渲染帧。要求标记数够多且确实少于总行数。
            if (realByPcl >= MinPairs && realByPcl < totalRows * 0.9)
            {
                double k = RatioFromParts(totalRows, realByPcl);
                if (k > 0) return new Result { Multiplier = k, Mode = Mode.PclMarker };
            }

            // 3) 帧间隔双峰：短间隔（<4ms）来自紧邻提交的生成帧，长间隔数 = 真实帧数。
            if (gapsMs != null && gapsMs.Count >= MinPairs)
            {
                int longGaps = 0;
                for (int i = 0; i < gapsMs.Count; i++)
                    if (gapsMs[i] >= ShortGapMs) longGaps++;
                if (longGaps >= MinPairs && longGaps < gapsMs.Count * 0.9)
                {
                    // 长间隔数 = 真实帧数；总帧数 = 间隔数 + 1。2× 下 239 个间隔里
                    // 120 个长 → 240/120 = 2.0。分子 +1 即可，分母别再 +1（否则 240/121=1.98）。
                    double k = RatioFromParts(gapsMs.Count + 1, longGaps);
                    if (k > 0) return new Result { Multiplier = k, Mode = Mode.GapPattern };
                }
            }

            // 4) 差分回退：老环境（生成帧不占行、PresentId 差分≈倍率）。
            double old = EstimateMultiplier(presentIds);
            if (old > 0) return new Result { Multiplier = old, Mode = Mode.DiffPresentId };

            return new Result { Multiplier = 0, Mode = Mode.None };
        }

        /// <summary>由「总量 / 真实量」算倍率，做上下限与合法性检查。</summary>
        private static double RatioFromParts(double total, double real)
        {
            if (real <= 0 || total <= real) return 0;
            double k = total / real;
            return (k < MinRatio || k > MaxRatio) ? 0 : k;
        }

        /// <summary>
        /// 旧算法（兼容回退）：从一段连续真实帧的 PresentId 序列估算平均出屏倍率。
        /// 只统计方向一致、差值在 1..MaxDiff 的相邻差分（回绕/重置对丢弃），求均值。
        /// </summary>
        public static double EstimateMultiplier(IList<ulong> presentIds)
        {
            if (presentIds == null || presentIds.Count < MinPairs + 1) return 0;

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
                    if (a <= b) continue;
                    d = a - b;
                }
                else
                {
                    if (b <= a) continue;
                    d = b - a;
                }
                if (d > MaxDiff) continue;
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
