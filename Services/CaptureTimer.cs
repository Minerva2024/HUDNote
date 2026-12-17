using System;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 「当前采集程序的采集时长」计时器（浮窗「运行时长」显示项的新口径）。
    ///
    /// 规则：
    ///   · 采集目标 PID 变化（切换到另一个程序）→ 从 0 重新计时；
    ///   · 白名单不放行 / 采集暂停 / 没有目标 → 清零并停表；
    ///   · 恢复采集后从 0 起算（采集确实停过，不能把停掉的时间算进去）。
    ///
    /// 纯逻辑、时间由调用方注入，--selftest 可用合成时间点逐条钉住，无需起采集线程。
    /// </summary>
    public sealed class CaptureTimer
    {
        private int _pid;
        private bool _running;
        private TimeSpan _start;

        /// <summary>当前正在计时的采集目标 PID（0 = 未在采集）。</summary>
        public int TargetPid { get { return _pid; } }
        public bool Running { get { return _running; } }
        /// <summary>最近一次 Update 得到的时长。</summary>
        public TimeSpan Elapsed { get; private set; }

        /// <summary>
        /// 每轮采样调用一次。active = 当前允许采集（白名单放行等），targetPid = 当前采集目标。
        /// 返回最新时长（时:分:秒 的原始值）。
        /// </summary>
        public TimeSpan Update(int targetPid, bool active, TimeSpan now)
        {
            if (!active || targetPid <= 0)
            {
                _pid = 0;
                _running = false;
                Elapsed = TimeSpan.Zero;
                return Elapsed;
            }

            if (!_running || _pid != targetPid)
            {
                // 首次开始 / 换了采集目标：从这一刻起算
                _pid = targetPid;
                _running = true;
                _start = now;
                Elapsed = TimeSpan.Zero;
                return Elapsed;
            }

            Elapsed = now > _start ? now - _start : TimeSpan.Zero;
            return Elapsed;
        }

        public void Reset()
        {
            _pid = 0;
            _running = false;
            Elapsed = TimeSpan.Zero;
        }
    }
}
