using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace HUDNote.Services
{
    /// <summary>游戏日历的次数口径。</summary>
    public enum RunCountMode
    {
        /// <summary>按会话起始日计 1 次（跨零点整场只算开始日；跨月只算开始月）。</summary>
        ByStart = 0,
        /// <summary>按会话拆分到的每个自然日各计 1 次（跨零点/跨月在每个月都能被计入次数）。</summary>
        ByActiveDay = 1
    }

    /// <summary>日历里的一天（当月 1 日到月末每天都有格子）。</summary>
    public sealed class CalendarDay
    {
        /// <summary>当天 00:00（本地日期）。</summary>
        public DateTime Date;
        /// <summary>当天时长（秒，跨零点会话已按 UsageTime.SplitByLocalDay 拆分）。</summary>
        public double DurationSec;
        /// <summary>当天次数（随 RunCountMode 口径）。</summary>
        public int Runs;
        /// <summary>0=无记录；1..4 按当月最大日时长线性分档（见 UsageCalendar 注释）。</summary>
        public int HeatLevel;
        /// <summary>当天出现过的游戏展示名：去重、按时长降序、", " 连接；无则空串。</summary>
        public string Games = "";
    }

    /// <summary>某游戏在当月的汇总（身份：ExePath 非空为主键，否则退化为规范化名称）。</summary>
    public sealed class GameMonthStat
    {
        public string Name = "";
        public string ExePath = "";
        public double DurationSec;
        public int Runs;
        public int Sessions;
        public double? AvgFps;
        public double? Low1Pct;
        public double? AvgFrameTimeMs;
        public double? AvgCpuPct;
        public double? AvgGpuPct;
        public double? AvgCpuPowerW;
        public double? AvgGpuPowerW;
    }

    /// <summary>与上一自然月的对比（只列两个月都出现过的游戏）。</summary>
    public sealed class GameMonthChange
    {
        public string Name = "";
        public string ExePath = "";
        public double DurationSecPrev, DurationSecNow;
        public int RunsPrev, RunsNow;
        public double? AvgFpsPrev, AvgFpsNow, AvgGpuPowerWPrev, AvgGpuPowerWNow;
    }

    /// <summary>某年某月的日历统计结果。</summary>
    public sealed class MonthSummary
    {
        public int Year, Month;
        public RunCountMode CountMode;
        public double TotalDurationSec;
        public int TotalRuns;
        public int ActiveDays;
        /// <summary>时长降序（再按 Runs 降序、Name 升序）。</summary>
        public List<GameMonthStat> Games = new List<GameMonthStat>();
        /// <summary>与上一自然月对比，仅两月都出现过的游戏；按时长降序（当月、再上月）。</summary>
        public List<GameMonthChange> Changes = new List<GameMonthChange>();
        /// <summary>当月 1 日到月末每一天（无记录也有格子，DurationSec=0/Runs=0/HeatLevel=0）。</summary>
        public List<CalendarDay> Days = new List<CalendarDay>();
    }

    /// <summary>
    /// 游戏日历统计（v3.1.0）：纯函数，无 WPF 依赖、无 IO、不改输入。
    ///
    /// 口径：
    ///   · 每日时长：每条会话按 UsageTime.SplitByLocalDay 拆分到各自然日，再按年月归集；
    ///     跨月会话的时长分别落入各自月份。
    ///   · 次数：ByStart = UsageTime.CountDate 那天计 1 次；ByActiveDay = 拆分到的每个自然日各计 1 次。
    ///   · 游戏归属当月：该游戏在该月有任何拆分时长（&gt;0）即进入 Games；
    ///     DurationSec 用拆分到当月的部分；Sessions 只数在该月有拆分的会话；Runs 按次数口径归到当月。
    ///   · 均值：仅用「该月有拆分的会话」，权重为拆分到当月的时长；字段为 null 的跳过（不补零）；
    ///     无有效值保持 null；结果保留 3 位小数（与 UsageSession 一致）。
    ///   · 合并键：ExePath 非空 → "E|" + 小写 ExePath；否则 → "N|" + ProcessWhitelist.Normalize(Name)。
    ///     同名不同 ExePath 分开统计；展示名取拆分到当月时长最大的会话的 Name。
    ///   · ActiveDays：当月 DurationSec &gt; 0 的天数。
    ///   · HeatLevel（当月最大日时长 maxD）：
    ///       maxD &lt;= 0 或当天时长 &lt;= 0 → 0；
    ///       否则 ratio = dur / maxD：ratio &gt;= 0.999 → 4；&gt;= 0.66 → 3；&gt;= 0.33 → 2；其余 → 1。
    ///       最大那天 ratio = 1 → 必为 4；无记录日恒为 0。
    ///   · Changes：上一自然月与本月都出现过的游戏；两月数据都保留（含 null），是否比较由 UI 决定。
    ///   · 年份/月份越界由调用方保证（Build 内用 DateTime(year, month, 1) 校验）。
    /// </summary>
    public static class UsageCalendar
    {
        private const int MetricCount = 7;

        private sealed class GameAgg
        {
            public string Key = "";
            public string ExePath = "";
            public string DisplayName = "";
            public double BestShare = -1;
            public double Duration;
            public int Runs;
            public int Sessions;
            public readonly double[] Sums = new double[MetricCount];
            public readonly double[] Weights = new double[MetricCount];
        }

        private sealed class DayAgg
        {
            public DateTime Date;
            public double Duration;
            public int Runs;
            public readonly Dictionary<string, double> GameDur = new Dictionary<string, double>(StringComparer.Ordinal);
        }

        private sealed class GameEntry
        {
            public string Key = "";
            public GameMonthStat Stat;
        }

        private sealed class MonthCore
        {
            public int Year, Month;
            public double TotalDurationSec;
            public int TotalRuns;
            public int ActiveDays;
            public List<CalendarDay> Days = new List<CalendarDay>();
            public List<GameEntry> Entries = new List<GameEntry>();
            public Dictionary<string, GameMonthStat> ByKey = new Dictionary<string, GameMonthStat>(StringComparer.Ordinal);
        }

        /// <summary>构建某年某月的日历统计（月份越界由调用方保证，非法时由 DateTime 构造抛出）。</summary>
        public static MonthSummary Build(IList<UsageSession> sessions, int year, int month, RunCountMode mode)
        {
            // 越界校验：new DateTime 对 year/month 非法值直接抛，符合「由调用方保证」
            DateTime first = new DateTime(year, month, 1);
            RunCountMode normalized = mode == RunCountMode.ByActiveDay ? RunCountMode.ByActiveDay : RunCountMode.ByStart;

            MonthCore cur = ComputeMonth(sessions, first.Year, first.Month, normalized);

            MonthCore prev = null;
            if (!(year == 1 && month == 1))
            {
                DateTime prevFirst = month == 1
                    ? new DateTime(year - 1, 12, 1)
                    : new DateTime(year, month - 1, 1);
                prev = ComputeMonth(sessions, prevFirst.Year, prevFirst.Month, normalized);
            }

            var summary = new MonthSummary
            {
                Year = year,
                Month = month,
                CountMode = normalized,
                TotalDurationSec = cur.TotalDurationSec,
                TotalRuns = cur.TotalRuns,
                ActiveDays = cur.ActiveDays,
                Days = cur.Days,
                Games = new List<GameMonthStat>(),
                Changes = new List<GameMonthChange>()
            };
            for (int i = 0; i < cur.Entries.Count; i++) summary.Games.Add(cur.Entries[i].Stat);

            if (prev != null)
            {
                for (int i = 0; i < cur.Entries.Count; i++)
                {
                    GameEntry e = cur.Entries[i];
                    GameMonthStat p;
                    if (!prev.ByKey.TryGetValue(e.Key, out p)) continue;
                    var c = e.Stat;
                    summary.Changes.Add(new GameMonthChange
                    {
                        Name = c.Name,
                        ExePath = c.ExePath,
                        DurationSecPrev = p.DurationSec,
                        DurationSecNow = c.DurationSec,
                        RunsPrev = p.Runs,
                        RunsNow = c.Runs,
                        AvgFpsPrev = p.AvgFps,
                        AvgFpsNow = c.AvgFps,
                        AvgGpuPowerWPrev = p.AvgGpuPowerW,
                        AvgGpuPowerWNow = c.AvgGpuPowerW
                    });
                }
                summary.Changes.Sort((a, b) =>
                {
                    int c = b.DurationSecNow.CompareTo(a.DurationSecNow);
                    if (c != 0) return c;
                    c = b.DurationSecPrev.CompareTo(a.DurationSecPrev);
                    if (c != 0) return c;
                    c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                    return string.Compare(a.ExePath, b.ExePath, StringComparison.OrdinalIgnoreCase);
                });
            }

            return summary;
        }

        private static MonthCore ComputeMonth(IList<UsageSession> sessions, int year, int month, RunCountMode mode)
        {
            int dayCount = DateTime.DaysInMonth(year, month);
            var dayAggs = new DayAgg[dayCount];
            for (int i = 0; i < dayCount; i++)
                dayAggs[i] = new DayAgg { Date = new DateTime(year, month, i + 1) };

            var gameMap = new Dictionary<string, GameAgg>(StringComparer.Ordinal);

            if (sessions != null)
            {
                for (int si = 0; si < sessions.Count; si++)
                {
                    UsageSession s = sessions[si];
                    if (s == null) continue;
                    double dur = s.DurationSec;
                    if (double.IsNaN(dur) || double.IsInfinity(dur) || dur <= 0) continue;

                    List<KeyValuePair<DateTime, double>> parts;
                    try { parts = UsageTime.SplitByLocalDay(s); }
                    catch (Exception) { continue; }
                    if (parts == null || parts.Count == 0) continue;

                    // 拆分到当月的总时长；为 0 表示该会话与本月无关
                    double monthShare = 0;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        KeyValuePair<DateTime, double> part = parts[i];
                        if (part.Key.Year == year && part.Key.Month == month && part.Value > 0) monthShare += part.Value;
                    }
                    if (monthShare <= 0) continue;

                    // 身份：ExePath 非空为主键，否则用规范化名称
                    string exe = (s.ExePath ?? "").Trim();
                    string normName = ProcessWhitelist.Normalize(s.Name);
                    string key = exe.Length > 0 ? "E|" + exe.ToLowerInvariant() : "N|" + normName;
                    string display = (s.Name ?? "").Trim();
                    if (display.Length == 0)
                    {
                        if (exe.Length > 0)
                        {
                            try { display = Path.GetFileNameWithoutExtension(exe) ?? ""; }
                            catch (Exception) { display = ""; }
                        }
                        if (display.Length == 0) display = normName;
                    }

                    GameAgg g;
                    if (!gameMap.TryGetValue(key, out g))
                    {
                        g = new GameAgg { Key = key, ExePath = exe, DisplayName = display };
                        gameMap[key] = g;
                    }
                    g.Duration += monthShare;
                    g.Sessions++;
                    if (monthShare > g.BestShare)
                    {
                        g.BestShare = monthShare;
                        g.DisplayName = display;
                        if (exe.Length > 0) g.ExePath = exe;
                    }

                    // 加权均值：权重 = 拆分到当月的时长；字段为 null 跳过
                    AddMetric(g, 0, s.AvgFps, monthShare);
                    AddMetric(g, 1, s.Low1Pct, monthShare);
                    AddMetric(g, 2, s.AvgFrameTimeMs, monthShare);
                    AddMetric(g, 3, s.AvgCpuPct, monthShare);
                    AddMetric(g, 4, s.AvgGpuPct, monthShare);
                    AddMetric(g, 5, s.AvgCpuPowerW, monthShare);
                    AddMetric(g, 6, s.AvgGpuPowerW, monthShare);

                    // 次数：ByStart 只算起始日
                    if (mode == RunCountMode.ByStart)
                    {
                        DateTime cd = UsageTime.CountDate(s);
                        if (cd.Year == year && cd.Month == month)
                        {
                            dayAggs[cd.Day - 1].Runs++;
                            g.Runs++;
                        }
                    }

                    // 每日时长 + 当天游戏时长；ByActiveDay 每个拆分日各计 1 次
                    for (int i = 0; i < parts.Count; i++)
                    {
                        KeyValuePair<DateTime, double> part = parts[i];
                        if (part.Key.Year != year || part.Key.Month != month || part.Value <= 0) continue;
                        DayAgg d = dayAggs[part.Key.Day - 1];
                        d.Duration += part.Value;
                        double prevDur;
                        if (d.GameDur.TryGetValue(key, out prevDur)) d.GameDur[key] = prevDur + part.Value;
                        else d.GameDur[key] = part.Value;
                        if (mode == RunCountMode.ByActiveDay)
                        {
                            d.Runs++;
                            g.Runs++;
                        }
                    }
                }
            }

            var core = new MonthCore { Year = year, Month = month };
            double maxDay = 0;
            for (int i = 0; i < dayCount; i++)
            {
                DayAgg d = dayAggs[i];
                core.TotalDurationSec += d.Duration;
                core.TotalRuns += d.Runs;
                if (d.Duration > 0)
                {
                    core.ActiveDays++;
                    if (d.Duration > maxDay) maxDay = d.Duration;
                }
            }

            // 游戏汇总
            var statByKey = new Dictionary<string, GameMonthStat>(StringComparer.Ordinal);
            foreach (GameAgg g in gameMap.Values)
            {
                var stat = new GameMonthStat
                {
                    Name = g.DisplayName ?? "",
                    ExePath = g.ExePath ?? "",
                    DurationSec = g.Duration,
                    Runs = g.Runs,
                    Sessions = g.Sessions,
                    AvgFps = Metric(g, 0),
                    Low1Pct = Metric(g, 1),
                    AvgFrameTimeMs = Metric(g, 2),
                    AvgCpuPct = Metric(g, 3),
                    AvgGpuPct = Metric(g, 4),
                    AvgCpuPowerW = Metric(g, 5),
                    AvgGpuPowerW = Metric(g, 6)
                };
                statByKey[g.Key] = stat;
                core.ByKey[g.Key] = stat;
                core.Entries.Add(new GameEntry { Key = g.Key, Stat = stat });
            }
            core.Entries.Sort((a, b) =>
            {
                GameMonthStat x = a.Stat, y = b.Stat;
                int c = y.DurationSec.CompareTo(x.DurationSec);
                if (c != 0) return c;
                c = y.Runs.CompareTo(x.Runs);
                if (c != 0) return c;
                c = string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                c = string.Compare(x.Name, y.Name, StringComparison.Ordinal);
                if (c != 0) return c;
                return string.Compare(x.ExePath, y.ExePath, StringComparison.OrdinalIgnoreCase);
            });

            // 每天一个格子
            for (int i = 0; i < dayCount; i++)
            {
                DayAgg d = dayAggs[i];
                string gamesText = "";
                if (d.GameDur.Count > 0)
                {
                    var items = new List<KeyValuePair<string, double>>(d.GameDur);
                    items.Sort((a, b) =>
                    {
                        int c = b.Value.CompareTo(a.Value);
                        if (c != 0) return c;
                        string na = DisplayOf(statByKey, a.Key);
                        string nb = DisplayOf(statByKey, b.Key);
                        c = string.Compare(na, nb, StringComparison.OrdinalIgnoreCase);
                        if (c != 0) return c;
                        return string.Compare(a.Key, b.Key, StringComparison.Ordinal);
                    });
                    var names = new List<string>();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int k = 0; k < items.Count; k++)
                    {
                        string name = DisplayOf(statByKey, items[k].Key);
                        if (name.Length == 0) continue;
                        if (seen.Add(name)) names.Add(name);
                    }
                    gamesText = string.Join(", ", names.ToArray());
                }
                core.Days.Add(new CalendarDay
                {
                    Date = d.Date,
                    DurationSec = d.Duration,
                    Runs = d.Runs,
                    HeatLevel = HeatLevelOf(d.Duration, maxDay),
                    Games = gamesText
                });
            }

            return core;
        }

        private static string DisplayOf(Dictionary<string, GameMonthStat> stats, string key)
        {
            GameMonthStat s;
            return stats.TryGetValue(key, out s) && s.Name != null ? s.Name : "";
        }

        private static void AddMetric(GameAgg g, int index, double? value, double weight)
        {
            if (!value.HasValue || weight <= 0) return;
            double v = value.Value;
            if (double.IsNaN(v) || double.IsInfinity(v)) return;
            g.Sums[index] += v * weight;
            g.Weights[index] += weight;
        }

        private static double? Metric(GameAgg g, int index)
        {
            if (g.Weights[index] <= 0) return null;
            double v = g.Sums[index] / g.Weights[index];
            if (double.IsNaN(v) || double.IsInfinity(v)) return null;
            return Math.Round(v, 3);
        }

        /// <summary>
        /// 热力分档：当月最大日时长 maxD；无记录 0；其余 ratio = dur/maxD：
        /// ratio≥0.999 → 4，≥0.66 → 3，≥0.33 → 2，否则 1（最大那天必为 4）。
        /// </summary>
        private static int HeatLevelOf(double dur, double maxDay)
        {
            if (maxDay <= 0 || dur <= 0) return 0;
            double ratio = dur / maxDay;
            if (ratio >= 0.999) return 4;
            if (ratio >= 0.66) return 3;
            if (ratio >= 0.33) return 2;
            return 1;
        }

        /// <summary>
        /// 时长展示串（固定中文，不查资源表）：
        ///   负数/NaN 归 0；秒四舍五入到整数；
        ///   &lt;60 秒 → "X 秒"；&lt;1 小时 → "X 分钟"（向下取整）；≥1 小时 → "X 小时 Y 分"（Y=0 省略 " Y 分"）。
        /// </summary>
        public static string FormatDuration(double sec)
        {
            if (double.IsNaN(sec) || sec <= 0) sec = 0;
            if (double.IsInfinity(sec) || sec > 3153600000.0) sec = 3153600000.0; // 上限 100 年，防 long 溢出
            long total = (long)Math.Round(sec, MidpointRounding.AwayFromZero);
            if (total < 60) return total.ToString(CultureInfo.InvariantCulture) + " 秒";
            if (total < 3600)
            {
                long minutes = total / 60;
                return minutes.ToString(CultureInfo.InvariantCulture) + " 分钟";
            }
            long hours = total / 3600;
            long mins = (total % 3600) / 60;
            if (mins == 0) return hours.ToString(CultureInfo.InvariantCulture) + " 小时";
            return hours.ToString(CultureInfo.InvariantCulture) + " 小时 " + mins.ToString(CultureInfo.InvariantCulture) + " 分";
        }
    }
}
