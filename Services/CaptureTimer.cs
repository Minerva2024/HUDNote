using System;
using System.Collections.Generic;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 「当前采集程序的采集时长」计时器（浮窗「运行时长」显示项）。
    ///
    /// 规则（v1.4 多目标）：
    ///   · 每个采集目标（PID）各算各的时长：加入目标集合即从 0 起算；
    ///   · 目标仍在运行（即使窗口不在前台）→ 继续计时，不归零；
    ///   · 目标退出 / 关闭窗口 / 白名单不再包含它 → 从集合移除并清零；
    ///   · 集合为空（白名单没有运行中的程序 / 采集暂停）→ 全部清零。
    ///
    /// 纯逻辑、时间由调用方注入，--selftest 可用合成时间点逐条钉住，无需起采集线程。
    /// </summary>
    public sealed class CaptureTimer
    {
        private readonly Dictionary<int, TimeSpan> _starts = new Dictionary<int, TimeSpan>();
        private TimeSpan _now;
        private int _singlePid;

        /// <summary>单目标兼容口径：当前正在计时的 PID（0 = 未在计时）。</summary>
        public int TargetPid { get { return _singlePid; } }
        public bool Running { get { return _singlePid > 0 && _starts.ContainsKey(_singlePid); } }
        /// <summary>最近一次操作的时长（单目标口径；多目标请用 ElapsedFor）。</summary>
        public TimeSpan Elapsed { get; private set; }

        /// <summary>单目标接口（兼容旧调用与真值表）：active=false 或 pid≤0 时清零。</summary>
        public TimeSpan Update(int targetPid, bool active, TimeSpan now)
        {
            _now = now;
            if (!active || targetPid <= 0)
            {
                _starts.Clear();
                _singlePid = 0;
                Elapsed = TimeSpan.Zero;
                return Elapsed;
            }
            if (_starts.Count != 1 || !_starts.ContainsKey(targetPid))
            {
                _starts.Clear();
                _starts[targetPid] = now;
            }
            _singlePid = targetPid;
            Elapsed = Compute(targetPid);
            return Elapsed;
        }

        /// <summary>
        /// 多目标同步：activePids 是当前所有仍在采集的目标 PID 集合。
        /// 新加入的从 now 起算；消失的移除（再回来算重新开始）；留存的时长自然累加。
        /// </summary>
        public void Sync(IList<int> activePids, TimeSpan now)
        {
            _now = now;
            var keep = new HashSet<int>();
            if (activePids != null)
            {
                for (int i = 0; i < activePids.Count; i++)
                    if (activePids[i] > 0) keep.Add(activePids[i]);
            }
            if (_starts.Count > 0)
            {
                var dead = new List<int>();
                foreach (var kv in _starts)
                    if (!keep.Contains(kv.Key)) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++) _starts.Remove(dead[i]);
            }
            foreach (int pid in keep)
                if (!_starts.ContainsKey(pid)) _starts[pid] = now;
            if (keep.Count == 0) _singlePid = 0;
            Elapsed = _singlePid > 0 && _starts.ContainsKey(_singlePid) ? Compute(_singlePid) : TimeSpan.Zero;
        }

        /// <summary>某个采集目标自开始采集以来的时长；不在采集中返回 0。</summary>
        public TimeSpan ElapsedFor(int pid)
        {
            if (pid <= 0 || !_starts.ContainsKey(pid)) return TimeSpan.Zero;
            return Compute(pid);
        }

        private TimeSpan Compute(int pid)
        {
            TimeSpan start;
            if (!_starts.TryGetValue(pid, out start)) return TimeSpan.Zero;
            TimeSpan d = _now - start;
            return d > TimeSpan.Zero ? d : TimeSpan.Zero;
        }

        public void Reset()
        {
            _starts.Clear();
            _singlePid = 0;
            Elapsed = TimeSpan.Zero;
        }
    }
}
