using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace HUDNote.Services
{
    /// <summary>
    /// 会话账本记录器（v3.0.0）：把「当前正在采集哪些程序」变成 usage.json 里一条条会话记录。
    ///
    /// 线程：只在 MonitorHost 的采样线程里 Tick（外加 Stop 时 CloseAll 兜底收尾），内部不加锁。
    /// 开销：每轮采样只做几次浮点累加；不进 Present 逐帧回调，不新开线程，不提高采样频率。
    ///
    /// 口径（均已拍板）：
    ///   · 被采集的白名单程序才记；挂机也算，只记累计，不做前台活跃判断（后续开关再议）；
    ///   · 时长按单调时钟逐步累加（采样间隔加权），一次性超过 SuspendGapSeconds 的间隔视为
    ///     休眠/暂停，不计入时长、不参与均值（布局里也说过：休眠不算玩）；
    ///   · 均值按采样间隔加权；探针读不到的指标留 null，绝不补零；
    ///   · 不足 MinSessionSeconds 的会话当作误启动丢弃，不计次数也不落盘；
    ///   · 身份以 exe 路径为主、进程名为展示名（同名的不同路径分开记）。
    /// </summary>
    public sealed class UsageRecorder
    {
        /// <summary>短会话门槛：低于这个时长的运行不计入账本（防双击/误启动撑高次数）。</summary>
        public const double MinSessionSeconds = 60.0;
        /// <summary>进行中会话的心跳间隔（秒）：写 usage.open.json，崩溃后按最后一次心跳结账。</summary>
        public const double HeartbeatIntervalSeconds = 60.0;
        /// <summary>单次采样间隔超过这个秒数视为休眠/中断，不计时也不采样（正常刷新 0.1~2 秒）。</summary>
        public const double SuspendGapSeconds = 15.0;

        private sealed class ActiveSession
        {
            public int Pid;
            public string ExePath = "";
            public string Name = "";
            public DateTime StartLocal;
            public double LastMono;
            public double ActiveSec;
            public int SampleCount;

            public double FpsSum, FpsWeight;
            public double LowSum, LowWeight;
            public double FtSum, FtWeight;
            public double CpuSum, CpuWeight;
            public double GpuSum, GpuWeight;
            public double CpuPowerSum, CpuPowerWeight;
            public double GpuPowerSum, GpuPowerWeight;

            public void Accumulate(double dt, MetricsSnapshot snap)
            {
                if (dt <= 0) return;
                ActiveSec += dt;
                SampleCount++;

                if (snap != null)
                {
                    if (snap.FpsOk && snap.Fps > 0)
                    {
                        FpsSum += snap.Fps * dt;
                        FpsWeight += dt;
                    }
                    if (snap.LowFps > 0)
                    {
                        LowSum += snap.LowFps * dt;
                        LowWeight += dt;
                    }
                    if (snap.RawFrameTimeOk && snap.RawFrameTimeMs > 0)
                    {
                        FtSum += snap.RawFrameTimeMs * dt;
                        FtWeight += dt;
                    }
                    if (snap.CpuOk)
                    {
                        CpuSum += snap.CpuPercent * dt;
                        CpuWeight += dt;
                    }
                    if (snap.GpuOk)
                    {
                        GpuSum += snap.GpuPercent * dt;
                        GpuWeight += dt;
                    }
                    if (snap.CpuPowerOk)
                    {
                        CpuPowerSum += snap.CpuPowerW * dt;
                        CpuPowerWeight += dt;
                    }
                    if (snap.GpuPowerOk)
                    {
                        GpuPowerSum += snap.GpuPowerW * dt;
                        GpuPowerWeight += dt;
                    }
                }
            }

            public UsageSession Build(DateTime endLocal, string closedReason)
            {
                return new UsageSession
                {
                    ExePath = ExePath,
                    Name = Name,
                    StartLocal = UsageTime.FormatLocal(StartLocal),
                    EndLocal = UsageTime.FormatLocal(endLocal),
                    DurationSec = Math.Round(ActiveSec, 1),
                    AvgFps = Avg(FpsSum, FpsWeight),
                    Low1Pct = Avg(LowSum, LowWeight),
                    AvgFrameTimeMs = Avg(FtSum, FtWeight),
                    AvgCpuPct = Avg(CpuSum, CpuWeight),
                    AvgGpuPct = Avg(GpuSum, GpuWeight),
                    AvgCpuPowerW = Avg(CpuPowerSum, CpuPowerWeight),
                    AvgGpuPowerW = Avg(GpuPowerSum, GpuPowerWeight),
                    SampleCount = SampleCount,
                    ClosedReason = closedReason ?? ""
                };
            }

            private static double? Avg(double sum, double weight)
            {
                if (weight <= 0) return null;
                return Math.Round(sum / weight, 3);
            }
        }

        private readonly Dictionary<int, ActiveSession> _active = new Dictionary<int, ActiveSession>();
        private readonly Func<int, string> _resolveExePath;
        private double _lastHeartbeatMono = double.NaN;
        private bool _openDirty;

        public UsageRecorder(Func<int, string> exePathResolver = null)
        {
            _resolveExePath = exePathResolver ?? ResolveExePath;
        }

        public int ActiveCount { get { return _active.Count; } }
        /// <summary>累计丢弃的短会话数（诊断用）。</summary>
        public int DroppedShort { get; private set; }
        /// <summary>累计收尾并落盘的会话数（诊断用）。</summary>
        public int ClosedCount { get; private set; }
        /// <summary>检测到的休眠/中断间隔次数（诊断用）。</summary>
        public int SuspendGaps { get; private set; }

        /// <summary>
        /// 采样线程每轮调用：维护会话起止（目标集合变化 / 进程退出）并累加指标。
        /// targets = 当前采集目标（白名单程序）；空列表表示没有采集目标。
        /// </summary>
        public void Tick(IList<CaptureTarget> targets, MetricsSnapshot snap, double nowMono, DateTime nowLocal)
        {
            // 1) 先关掉已经不在目标集合里的会话（进程退出、移出白名单、白名单暂停）
            List<int> gone = null;
            foreach (var kv in _active)
            {
                bool still = false;
                if (targets != null)
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        if (targets[i].Pid == kv.Key) { still = true; break; }
                    }
                }
                if (!still)
                {
                    if (gone == null) gone = new List<int>();
                    gone.Add(kv.Key);
                }
            }
            if (gone != null)
            {
                for (int i = 0; i < gone.Count; i++) CloseOne(gone[i], nowLocal, UsageStore.ClosedExit, false);
            }

            // 2) 新目标开会话；已存在的累加本段时长
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    int pid = targets[i].Pid;
                    if (pid <= 0) continue;
                    ActiveSession s;
                    if (!_active.TryGetValue(pid, out s))
                    {
                        s = StartSession(pid, targets[i].Name, nowLocal, nowMono);
                        _active[pid] = s;
                        _openDirty = true;
                        continue;
                    }
                    double dt = nowMono - s.LastMono;
                    s.LastMono = nowMono;
                    if (dt <= 0) continue;
                    if (dt > SuspendGapSeconds)
                    {
                        // 休眠/暂停：这一段不计入时长，也不采样本
                        SuspendGaps++;
                        continue;
                    }
                    s.Accumulate(dt, snap);
                }
            }

            // 3) 心跳：有活动会话时定期落一份未收尾快照（文件很小，只含进行中的会话）
            if (_active.Count > 0)
            {
                if (_openDirty || double.IsNaN(_lastHeartbeatMono)
                    || nowMono - _lastHeartbeatMono >= HeartbeatIntervalSeconds)
                {
                    FlushOpen(nowLocal, nowMono);
                }
            }
            else if (_openDirty || !double.IsNaN(_lastHeartbeatMono))
            {
                // 会话全部结束：把 open 文件清掉（CloseOne 已清理，这里兜底）
                UsageStore.SaveOpen(null);
                _openDirty = false;
                _lastHeartbeatMono = double.NaN;
            }
        }

        /// <summary>收尾全部进行中的会话（程序退出 / 停止采集时调用）。</summary>
        public void CloseAll(DateTime nowLocal, string reason)
        {
            if (_active.Count == 0)
            {
                if (_openDirty || !double.IsNaN(_lastHeartbeatMono)) UsageStore.SaveOpen(null);
                _openDirty = false;
                _lastHeartbeatMono = double.NaN;
                return;
            }
            var pids = new List<int>(_active.Keys);
            for (int i = 0; i < pids.Count; i++) CloseOne(pids[i], nowLocal, reason ?? UsageStore.ClosedExit, false);
            UsageStore.SaveOpen(null);
            _openDirty = false;
            _lastHeartbeatMono = double.NaN;
        }

        /// <summary>当前进行中会话的快照（诊断 / 心跳用）。</summary>
        public List<UsageSession> SnapshotOpen(DateTime nowLocal)
        {
            var list = new List<UsageSession>();
            foreach (var kv in _active) list.Add(kv.Value.Build(nowLocal, ""));
            return list;
        }

        private ActiveSession StartSession(int pid, string fallbackName, DateTime nowLocal, double nowMono)
        {
            string exe = "";
            try { exe = (_resolveExePath(pid) ?? "").Trim(); }
            catch (Exception) { exe = ""; }

            string name = ProcessWhitelist.Normalize(fallbackName);
            if (name.Length == 0 && exe.Length > 0) name = ProcessWhitelist.Normalize(Path.GetFileName(exe));

            return new ActiveSession
            {
                Pid = pid,
                ExePath = exe,
                Name = name,
                StartLocal = nowLocal,
                LastMono = nowMono,
                ActiveSec = 0,
                SampleCount = 0
            };
        }

        private void CloseOne(int pid, DateTime nowLocal, string reason, bool flushOpen)
        {
            ActiveSession s;
            if (!_active.TryGetValue(pid, out s)) return;
            _active.Remove(pid);

            if (s.ActiveSec < MinSessionSeconds)
            {
                DroppedShort++;
                UsageStore.Trace?.Invoke(string.Format("会话过短已丢弃：{0}（{1:0.0} 秒）",
                    s.Name.Length > 0 ? s.Name : ("pid " + pid), s.ActiveSec));
            }
            else
            {
                var rec = s.Build(nowLocal, reason);
                UsageStore.Append(rec);
                ClosedCount++;
                UsageStore.Trace?.Invoke(string.Format("会话入账：{0}，{1:0.0} 分钟（{2}）",
                    s.Name, s.ActiveSec / 60.0, rec.ClosedReason));
            }

            _openDirty = true;
            if (flushOpen || _active.Count == 0) FlushOpen(nowLocal, double.NaN);
        }

        private void FlushOpen(DateTime nowLocal, double nowMono)
        {
            if (_active.Count == 0)
            {
                UsageStore.SaveOpen(null);
                _lastHeartbeatMono = double.NaN;
            }
            else
            {
                UsageStore.SaveOpen(SnapshotOpen(nowLocal));
                if (!double.IsNaN(nowMono)) _lastHeartbeatMono = nowMono;
            }
            _openDirty = false;
        }

        /// <summary>按 PID 取可执行文件完整路径；权限不足 / 进程刚退出时返回空串（记名不记路径，不抛）。</summary>
        private static string ResolveExePath(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    var mm = p.MainModule;
                    return mm != null ? (mm.FileName ?? "") : "";
                }
            }
            catch (Exception) { return ""; }
        }
    }
}
