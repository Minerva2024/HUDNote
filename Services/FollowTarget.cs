using System;

namespace PerfOverlay.Services
{
    /// <summary>浮窗「跟随采集目标窗口」时的定位模式。</summary>
    public enum FollowMode
    {
        /// <summary>不跟随 / 没有采集目标：按屏幕工作区定位（原有行为）。</summary>
        Screen = 0,
        /// <summary>目标窗口在前台且可用：浮窗定位到目标窗口客户区内。</summary>
        Target = 1,
        /// <summary>目标不在前台 / 最小化 / 窗口过小 / 找不到窗口：浮窗隐藏（移到屏幕外）。</summary>
        Hidden = 2
    }

    /// <summary>
    /// 「跟随采集目标窗口」的判定规则（纯逻辑，便于 --selftest 用真值表钉死）。
    ///
    /// 背景：浮窗可固定到帧数采集目标（PresentMon 的 TargetPid）的窗口内，而不是整个屏幕。
    /// 目标由 MonitorHost 维护（前台程序，切走就换），这里只管「现在该用哪种模式」：
    ///
    ///   1. 功能关闭 → Screen（保持原有屏幕定位）；
    ///   2. 没有帧数采集目标（未开帧数显示项 / PresentMon 没运行 / 被拦 / 未提权）→ Screen；
    ///   3. 前台既不是目标也不是本程序自己 → Hidden（用户切去别的窗口，目标被遮挡）；
    ///      「本程序自己」（设置面板/浮窗/托盘菜单）在前台时不算离开目标 ——
    ///      否则一打开设置面板浮窗就消失，用户根本看不到自己改的效果；
    ///   4. 目标窗口找不到 / 最小化 / 客户区装不下浮窗 → Hidden；
    ///   5. 其余 → Target（浮窗贴在目标窗口客户区内）。
    ///
    /// 窗口几何（客户区物理像素、浮窗物理尺寸）由调用方量好传进来，本类不碰 Win32。
    /// </summary>
    public static class FollowTarget
    {
        public static FollowMode Decide(bool enabled, bool captureReady, int targetPid,
                                        int foregroundPid, int selfPid,
                                        bool windowFound, bool minimized,
                                        int targetW, int targetH,
                                        int overlayW, int overlayH)
        {
            if (!enabled) return FollowMode.Screen;
            if (!captureReady || targetPid <= 0) return FollowMode.Screen;
            if (foregroundPid != targetPid && foregroundPid != selfPid) return FollowMode.Hidden;
            if (!windowFound || minimized) return FollowMode.Hidden;
            if (targetW <= 0 || targetH <= 0) return FollowMode.Hidden;
            if (targetW < overlayW || targetH < overlayH) return FollowMode.Hidden;
            return FollowMode.Target;
        }
    }
}
