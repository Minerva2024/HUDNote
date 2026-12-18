using System;
using System.Collections.Generic;

namespace PerfOverlay.Services
{
    /// <summary>
    /// DLSS 帧生成识别：真实帧 / 生成帧（估算）。
    ///
    /// ── 实测结论（2026-12-18，XC2 + DLSS 2X + RTX 5080 / PresentMon 2.6.0）──
    /// 1) DLSS 生成的帧**不会**作为独立的 Present 事件出现在 PresentMon 的 CSV 里：
    ///    CSV 的行只有应用提交的真实帧（每行 CPUBusy ≈ 16.5ms、FrameTime ≈ 16.7ms，
    ///    即真实帧 60fps），FrameType 列全部是 Application（驱动不上报 FrameType）。
    /// 2) 但生成帧真的被送到屏幕了：打开 --v2_metrics 后配合 --write_display_metadata，
    ///    CSV 会带出 VidPnSourceId / LayerIndex / PresentId。出屏翻转（flip）时 PresentId
    ///    递增，实测 2X 开启后相邻两行真实帧之间 PresentId 平均 +2.02（≈ 每个真实帧
    ///    对应 2 次出屏，1 真实 + 1 生成）；关闭/未生效时 +1~+1.1（只有真实帧）。
    /// 3) 所以倍率 k = 相邻 PresentId 差分的均值（四舍五入到 2..6），要求差分均值贴近整数
    ///    且多数差分为同一值；k≥2 时：真实帧 FPS = 现有 FPS（行速率），
    ///    生成帧 FPS = 真实帧 FPS × (k-1)。
    ///
    /// ── 为什么不用帧间隔节奏启发式 ────────────────────────────────────
    /// 真机实测真实帧的提交间隔是均匀的 ~16.7ms（窗口化/独立翻转下由 pacer 排平），
    /// 原来「长间隔 + 短间隔交替」的相位分组判据在真实数据上恒返回 0（浮窗两项一直不显示），
    /// 已废弃。PresentId 差分是出屏层面的硬信号，不依赖节奏形状。
    ///
    /// ── 边界与限制 ─────────────────────────────────────────────────
    /// · PresentId 回绕 / 切换模式导致回退：该对差分丢弃，只用剩余的连续对；
    /// · 差分 > 16 视为异常跳变（切层/重置），丢弃；
    /// · 有效对不足 20 或差分均值离 2..6 的整数超过 ±0.18 → 返回 0（不显示）；
    /// · 30fps 游戏被 60Hz 垂直同步重复显示时，出屏次数也会是行数的 2 倍，
    ///   与 2× 生成在 PresentId 上不可区分 —— 这是该信号的固有盲区（需要 120Hz+ 屏
    ///   或高真实帧率场景才可靠）；倍率动态变化的 Multi Frame Gen 取的是窗口均值。
    /// </summary>
    public static class FrameGen
    {
        public const int MinMultiplier = 2;
        public const int MaxMultiplier = 6;

        private const int MinPairs = 20;
        private const uint MaxDiff = 16;
        private const double RatioTolerance = 0.18;
        private const double ModeFraction = 0.55;

        /// <summary>
        /// 从一段连续真实帧的 PresentId 序列（按时间顺序或逆序均可）估算每个真实帧
        /// 对应的出屏次数 k（2..6）。识别不到返回 0（≠1，避免把「没开」和「认不出」混在一起）。
        /// </summary>
        public static int EstimateMultiplier(IList<ulong> presentIds)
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
            var hist = new int[MaxDiff + 1];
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
                hist[d]++;
            }
            if (pairs < MinPairs) return 0;

            double ratio = sumDiff / pairs;
            int k = (int)Math.Round(ratio);
            if (k < MinMultiplier || k > MaxMultiplier) return 0;
            if (Math.Abs(ratio - k) > RatioTolerance) return 0;
            if ((double)hist[k] / pairs < ModeFraction) return 0;
            return k;
        }
    }
}
