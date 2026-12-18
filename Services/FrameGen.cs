using System;
using System.Collections.Generic;

namespace PerfOverlay.Services
{
    /// <summary>
    /// DLSS 帧生成识别（估算）：只从 Present 帧间隔序列里推断「每个真实帧伴随几个生成帧」。
    ///
    /// ── 为什么能这么算 ──────────────────────────────────────────────
    /// DLSS 帧生成的生成帧由 Streamline 的 sl.dlss_g 在同一个进程里、同一条 swapchain 上
    /// 额外 Present 出来，PresentMon 看到的仍是「一行一帧」。官方 --track_frame_type
    /// 的 FrameType 列依赖驱动上报 Intel-PresentMon 的仪表事件，2.3.0 起只覆盖
    /// Intel XeFG / AMD AFMF，NVIDIA 驱动对 DLSS 不上报 —— 没有现成列可读。
    ///
    /// 但真实帧和生成帧的 Present 时刻不是均匀的：真实帧要等渲染完成才提交，它前面那段
    /// 间隔（相邻两次 Present 之间）明显长于生成帧之间的间隔，而且每个周期（真实帧 + k-1 个
    /// 生成帧）重复同样的节奏。例如 2×：[长, 短, 长, 短]；4×：[长, 短, 短, 短]。
    ///
    /// ── 判据（保守，宁可不出数也不乱出）─────────────────────────────
    /// 对候选倍率 k∈[2,6] 把序列按 i % k 分相位组，取各组中位数：
    ///   1) 必须存在且只存在一个「长」相位（最长组与次长组差距要拉开），
    ///      其余相位组彼此接近 —— 排除「k 为真周期倍数」时的多个长相位；
    ///   2) 长相位与最短相位的差 ≥ max(0.35ms, 12% 总体中位间隔)；
    ///   3) 按中点二分验证：长相位组至少 75% 样本高于中点，其余每组至少 75% 低于中点；
    ///   4) 样本量足够：总帧数 ≥ 48，每组 ≥ 6。
    /// 多个 k 同时通过时取分离度（差 / 总体中位）最大的；若两个 k 分离度在 5% 内难分伯仲，
    /// 取较大的 k（真周期为 k 的倍数时，较大者才可能是真周期）。
    ///
    /// 识别不了的情况（返回 0，上层隐藏这两项）：帧间隔被拉成均匀节奏（锁帧 / 垂直同步把
    /// 真实帧和生成帧的提交间隔抹平）、动态倍率频繁变化、窗口内有掉帧把相位打乱、样本不足。
    ///
    /// 折半规则：只读 Present 调用时刻（msBetweenPresents），不依赖出屏时间或 GPU 列。
    /// </summary>
    public static class FrameGen
    {
        public const int MinMultiplier = 2;
        public const int MaxMultiplier = 6;

        private const int MinFrames = 48;
        private const int MinPerPhase = 6;
        private const double MinSpreadMs = 0.35;
        private const double MinSpreadRatio = 0.12;
        private const double PhaseSeparation = 0.35;   // 其余相位组的离散度上限（相对总差）
        private const double MinSideFraction = 0.75;   // 中点二分正确率下限
        private const double TieTolerance = 0.05;

        /// <summary>
        /// 从一段连续的帧间隔（毫秒，时间顺序或逆序均可）估算总帧 / 真实帧倍率 k。
        /// 返回 2..6；识别不到返回 0（不是 1 —— 1 会让「没开帧生成」和「识别失败」混为一谈）。
        /// </summary>
        public static int EstimateMultiplier(IList<double> intervals)
        {
            if (intervals == null) return 0;

            // 过滤非法值（<=0 / 异常大），保持原顺序
            var vals = new List<double>(intervals.Count);
            for (int i = 0; i < intervals.Count; i++)
            {
                double v = intervals[i];
                if (v > 0 && v < 5000) vals.Add(v);
            }
            int n = vals.Count;
            if (n < MinFrames) return 0;

            double overall = Median(vals);
            if (overall <= 0) return 0;

            int bestK = 0;
            double bestScore = 0;
            for (int k = MinMultiplier; k <= MaxMultiplier; k++)
            {
                double score;
                if (!TryPhase(k, vals, overall, out score)) continue;

                if (bestK == 0 || score > bestScore * (1.0 + TieTolerance))
                {
                    bestK = k;
                    bestScore = score;
                }
                else if (score >= bestScore * (1.0 - TieTolerance) && k > bestK)
                {
                    bestK = k;
                    if (score > bestScore) bestScore = score;
                }
            }
            return bestK;
        }

        private static bool TryPhase(int k, List<double> vals, double overall, out double score)
        {
            score = 0;
            int n = vals.Count;

            var groups = new List<double>[k];
            for (int g = 0; g < k; g++) groups[g] = new List<double>(n / k + 1);
            for (int i = 0; i < n; i++) groups[i % k].Add(vals[i]);

            for (int g = 0; g < k; g++)
                if (groups[g].Count < MinPerPhase) return false;

            var med = new double[k];
            for (int g = 0; g < k; g++) med[g] = Median(groups[g]);

            int r = 0;
            for (int g = 1; g < k; g++) if (med[g] > med[r]) r = g;

            double max = med[r];
            double second = double.MinValue, min = double.MaxValue;
            for (int g = 0; g < k; g++)
            {
                if (g == r) { if (med[g] < min) min = med[g]; continue; }
                if (med[g] > second) second = med[g];
                if (med[g] < min) min = med[g];
            }
            if (second == double.MinValue) return false;   // k<2 不会走到

            double spread = max - min;
            if (spread < MinSpreadMs || spread < overall * MinSpreadRatio) return false;

            // 只能有一个长相位；其余相位组要彼此接近（排除「真周期的倍数」）
            if (second - min > spread * PhaseSeparation) return false;

            // 中点二分：长相位组绝大多数在中点之上，其余组绝大多数在中点之下
            double mid = min + spread * 0.5;
            for (int g = 0; g < k; g++)
            {
                var list = groups[g];
                int good = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (g == r ? list[i] > mid : list[i] < mid) good++;
                }
                if ((double)good / list.Count < MinSideFraction) return false;
            }

            score = spread / overall;
            return score > 0;
        }

        private static double Median(List<double> list)
        {
            int n = list.Count;
            if (n == 0) return 0;
            var arr = list.ToArray();
            Array.Sort(arr);
            if ((n & 1) == 1) return arr[n / 2];
            return (arr[n / 2 - 1] + arr[n / 2]) * 0.5;
        }
    }
}
