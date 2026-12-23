using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HUDNote.Services
{
    /// <summary>用户配置。用 DataContractJsonSerializer 序列化，避免第三方依赖。</summary>
    [DataContract]
    public class AppSettings
    {
        // ---- 显示项 ----
        // 首次启动只开「帧数」两项，其余一律关（v1.3 起「运行时长」也默认开启，见下方 ShowUptime）。
        // 理由：这两项是核心诉求，而且不需要驱动 / 管理员权限之外的东西就能拿到；
        // CPU、内存、显存这些想看自己去设置里勾，浮窗因此默认只占很短一条。
        // 注意：仅影响「没有配置文件」的首启。反序列化不走初始化器，老配置原样保留。
        [DataMember(Order = 1)] public bool ShowCpu = false;
        [DataMember(Order = 2)] public bool ShowMemory = false;
        [DataMember(Order = 3)] public bool ShowFps = true;
        [DataMember(Order = 4)] public bool ShowLowFps = true;
        [DataMember(Order = 5)] public bool ShowVram = false;

        // 0.9.4 新增三项：默认关闭，关闭时连采样器都不初始化（不占资源）。
        // 注意 DataContractJsonSerializer 反序列化不走构造函数，缺字段时取类型默认值 false，
        // 正好等于「默认关闭」；以后若要加默认开启的字段，必须在 Load 之后做版本迁移。
        [DataMember(Order = 22)] public bool ShowClock = false;   // 时间（时:分）
        [DataMember(Order = 23)] public bool ShowGpu = false;     // GPU 利用率

        [DataMember(Order = 25)] public bool ShowCpuTemp = false;  // CT：CPU 温度
        [DataMember(Order = 26)] public bool ShowGpuTemp = false;  // GT：GPU 温度

        /// <summary>
        /// FT 帧时：相邻两次 Present 的间隔（毫秒），取 1 秒窗口的中位数。
        /// 0.9.8 起取代原来的「显示延迟」——出屏延迟在独立翻转 / 全屏独占下系统不上报，
        /// 而帧时与 FPS 同源，任何路径都有值。
        ///
        /// JSON 键名沿用旧的 ShowDisplayLatency：DataContractJsonSerializer 按 Name 匹配，
        /// 老配置里那一格的开关状态会原样接过来，升级后不会凭空多出一项、也不会丢选择。
        /// </summary>
        [DataMember(Name = "ShowDisplayLatency", Order = 29)] public bool ShowFrameTime = false;

        /// <summary>
        /// 运行时长：本程序本次启动至今的时长，时:分:秒。默认开启，排在「时间」之后。
        /// </summary>
        [DataMember(Order = 51)] public bool ShowUptime = true;

        // ---- v2.3.0 新增（默认关闭，不影响原有默认显示）----
        // DLSS 帧生成：只新增一项「生成帧」——开启帧生成后的总出屏帧率（真实帧 + 生成帧）。
        // 真实帧与原有 FPS 项相同，不再单独设项。勾选此项才开启识别，未勾选零开销。
        /// <summary>生成帧（总出屏帧率）：真实帧 + DLSS 生成帧的合计出屏帧率。</summary>
        [DataMember(Order = 57)] public bool ShowGenFps = false;

        // ---- v2.4.0 新增：CPU / GPU 实时功耗（W），默认关闭 ----
        [DataMember(Order = 62)] public bool ShowCpuPower = false;
        [DataMember(Order = 63)] public bool ShowGpuPower = false;
        [DataMember(Order = 64)] public string NameCpuPower = "";
        [DataMember(Order = 65)] public string NameGpuPower = "";

        // ---- v2.4.0 分组与逐项标签 ----
        // 四个固定分组（帧数 / CPU / GPU / 其他）的显示名：空串 = 内置默认名。
        // 分组顺序与成员固定，不随用户拖动改变；组名与组内项名都可改。
        [DataMember(Order = 66)] public string NameGroupFps = "";
        [DataMember(Order = 67)] public string NameGroupCpu = "";
        [DataMember(Order = 68)] public string NameGroupGpu = "";
        [DataMember(Order = 69)] public string NameGroupOther = "";
        /// <summary>不显示名称前缀的项（逗号分隔 key，如 "cpu,ct"）。空串 = 全部显示名称。</summary>
        [DataMember(Order = 70)] public string HideLabels = "";
        /// <summary>不显示组名的分组（逗号分隔组 key，如 "cpu,gpu"）。空串 = 四组都显示组名。</summary>
        [DataMember(Order = 71)] public string HideGroupLabels = "";

        /// <summary>游戏日历记录保留月数：0 = 全部保留；支持 6 / 12 / 24。默认 0（不删旧数据）。</summary>
        [DataMember(Order = 72)] public int UsageRetentionMonths = 0;

        /// <summary>
        /// 浮窗定位基准：true = 跟随帧数采集目标窗口（贴在目标窗口客户区内），false = 屏幕工作区定位。默认开启。
        /// </summary>
        [DataMember(Order = 53)] public bool FollowTargetWindow = true;

        /// <summary>
        /// 监控桌面程序（默认关闭）。白名单恒开（v3.2.0 起没有关闭入口）：只有名单内程序采集并计入游戏日历；
        /// 开启本项后，没在运行任何白名单游戏时，前台任意程序（桌面程序/浏览器等）也采集并显示浮窗，
        /// 但**不写入游戏日历账本**。白名单游戏一启动就回到游戏模式。
        /// </summary>
        [DataMember(Order = 54)] public bool DesktopMonitorEnabled = false;

        /// <summary>白名单进程名列表（逗号/分号/空白分隔，可带或不带 .exe，忽略大小写）。</summary>
        [DataMember(Order = 55)] public string WhitelistProcesses = "";

        /// <summary>
        /// 浮窗横向固定档位（v2.1 收起为三档）：0 左上 / 1 中上 / 2 右上，纵向统一贴锚点顶部。
        /// 浮窗不再支持拖动、锁定位置与鼠标穿透开关，位置只由这三档决定；
        /// 字段隐藏/恢复导致宽度变化时，每次都按锚点（屏幕工作区或目标窗口客户区）重新对齐。
        /// -1 仅作为读入旧配置后的「待按最近档归档」标记，运行期由 OverlayWindow 归一并落盘。
        /// 老配置没有这个字段，反序列化收尾时按 OffsetX/OffsetY 推断。
        /// </summary>
        [DataMember(Order = 60)] public int HAlign = 2;

        /// <summary>旧版自定义位置的中心偏移（DIP）；只用于升级时按最近档位归档，归档后清零。</summary>
        [DataMember(Order = 61)] public double CenterOffsetX = 0;

        /// <summary>老配置从 OffsetX 换算中心锚点的过渡标记；只用于升级归档，不序列化。</summary>
        [System.Runtime.Serialization.IgnoreDataMember]
        internal bool CenterOffsetPending;

        [OnDeserializing]
        private void OnDeserializingPos(StreamingContext ctx)
        {
            HAlign = -99;      // 哨兵：区分「JSON 里没有这个字段」与真实的 0
        }

        [OnDeserialized]
        private void OnDeserializedPos(StreamingContext ctx)
        {
            if (HAlign == -99)
            {
                bool atDefault = Math.Abs(OffsetX) < 0.001 && Math.Abs(OffsetY) < 0.001;
                if (atDefault) HAlign = 2;              // 旧版默认右上档
                else { HAlign = -1; CenterOffsetPending = true; }   // 旧版拖过的位置：按旧完整宽度换算中心
            }
            else if (HAlign < -1 || HAlign > 2) HAlign = -1;
        }

        /// <summary>
        /// 配置结构版本。HUDNote 3.0.0 起从 1 重新计数，不做旧版迁移（3.0 之前的配置不再兼容，
        /// 旧字段反序列化时忽略）；后续结构变更时递增。
        /// </summary>
        [DataMember(Order = 27)] public int SchemaVersion = 1;

        // ---- 外观 ----
        /// <summary>
        /// 界面主题：light / dark / auto（跟随系统「应用模式」）。
        /// DataContractJsonSerializer 不走初始化器，老配置读出来是 null，用之前一律判空，
        /// 判空后按 light 处理（见 ThemeManager.Resolve）—— 升级用户不该突然被换配色。
        /// </summary>
        [DataMember(Order = 28)] public string Theme = "light";

        [DataMember(Order = 6)] public int RefreshMs = 500;
        [DataMember(Order = 7)] public double Opacity = 1.0;
        [DataMember(Order = 8)] public string SizeMode = "M";     // S / M / L
        [DataMember(Order = 9)] public bool Compact = false;      // 已废弃，保留字段以兼容旧配置
        [DataMember(Order = 10)] public bool ShowLabels = true;   // 是否显示 FPS/CPU 等前缀

        // ---- 行为 ----
        // v2.1 起移除 LockPosition（锁定位置）与 ClickThrough（鼠标穿透）：
        // 浮窗只做展示、恒为鼠标穿透，旧配置里的这两个键反序列化时被忽略。
        [DataMember(Order = 13)] public bool StartWithWindows = false;
        [DataMember(Order = 14)] public bool ShowTrayIcon = true;
        [DataMember(Order = 15)] public bool OverlayVisible = true;

        // ---- 位置（旧版兼容字段，不再参与定位）----
        // 旧的拖动/贴角偏移：仅用于读入老配置并在升级时把旧自定义位置归档到最近固定档；
        // 归位后一律清零，新配置不再写入非零值。
        [DataMember(Order = 16)] public double OffsetX = 0;
        [DataMember(Order = 17)] public double OffsetY = 0;

        /// <summary>
        /// 浮窗所在显示器的设备名（如 "\\.\DISPLAY2"）。空 = 主屏（老配置天然就是这个值）。
        ///
        /// 存设备名而不是屏幕序号：插拔显示器后序号会整体错位，昨天记的「2 号屏」
        /// 今天可能变成另一块。设备名跟着那块屏走，更稳。
        /// 该屏不在时（拔了）回落主屏 —— 别把浮窗丢到一个不存在的坐标上。
        /// </summary>
        [DataMember(Order = 32)] public string MonitorId = "";

        [DataMember(Order = 18)] public bool FirstRunDone = false;

        // ---- 文字外观 ----
        /// <summary>
        /// 浮窗布局：false = 横排（所有指标挤在一行，默认），true = 竖排（每项一行）。
        ///
        /// 早先的做法是「行宽超过屏幕就自动折列」，但那是程序替用户做决定：
        /// 窗口一窄就自己变竖排，用户既不知道为什么变，也没法钉住自己喜欢的形态。
        /// 现在改成外观卡片里一枚显式按钮，只有用户点它才变。
        /// </summary>
        [DataMember(Order = 31)] public bool ColumnLayout = false;

        /// <summary>文字颜色 "#RRGGBB"。默认纯白。</summary>
        [DataMember(Order = 19)] public string TextColor = "#FFFFFF";
        /// <summary>是否给文字加描边（关掉后只剩纯色文字）。</summary>
        [DataMember(Order = 20)] public bool ShowOutline = true;

        /// <summary>
        /// 白名单切换快捷键，形如 "Ctrl+Alt+P"（必须包含 Ctrl / Alt / Shift 之一）。空串 = 不设。
        /// v2.2 起取代原来的「显示 / 隐藏浮窗」热键：按下时把当前前台程序加入或移出白名单。
        /// 旧配置文件里没有这个字段，反序列化后会是 null，用之前一律判空。
        /// </summary>
        [DataMember(Order = 21)] public string Hotkey = "";

        // ---- v1.2.0：显示项顺序与自定义名称 ----
        /// <summary>
        /// 浮窗显示项的顺序，逗号分隔的 key 列表，如 "fps,low,cpu,mem"。
        ///
        /// 空串 = 用内置默认顺序（与 v1.1.0 完全一致），所以老配置升级后不会突然换排列。
        /// 解析时按 MetricKeys 的白名单过滤，未知 key 直接丢掉；缺的项自动补到末尾 ——
        /// 手改配置少写一项，不该让那一项从浮窗上消失。
        /// </summary>
        [DataMember(Order = 40)] public string ItemOrder = "";

        // 浮窗上的自定义名称。空串 = 用内置默认名（FPS / low(1%) / CPU …）。
        // 单独字段而不是 Dictionary：DataContractJsonSerializer 对字典的序列化是键值数组，
        // 手改不直观，而且缺字段时的默认值也不好控。
        [DataMember(Order = 41)] public string NameFps = "";
        [DataMember(Order = 42)] public string NameLowFps = "";
        [DataMember(Order = 43)] public string NameFrameTime = "";
        [DataMember(Order = 44)] public string NameCpu = "";
        [DataMember(Order = 45)] public string NameMemory = "";
        [DataMember(Order = 46)] public string NameVram = "";
        [DataMember(Order = 47)] public string NameGpu = "";
        [DataMember(Order = 48)] public string NameCpuTemp = "";
        [DataMember(Order = 49)] public string NameGpuTemp = "";
        [DataMember(Order = 50)] public string NameClock = "";
        [DataMember(Order = 52)] public string NameUptime = "";
        [DataMember(Order = 59)] public string NameGenFps = "";

        /// <summary>显示项 key 的白名单与默认顺序（也是默认名称的索引）。</summary>
        public static readonly string[] MetricKeys =
        {
            // 新增项一律追加在末尾：老配置里缺的项自动补到末尾，默认顺序不被打乱。
            "fps", "low", "ft", "cpu", "mem", "vram", "gpu", "ct", "gt", "clock", "uptime",
            "gen", "cpup", "gpup"
        };

        /// <summary>四个固定分组的 key（顺序即浮窗/面板上的组顺序）。</summary>
        public static readonly string[] GroupKeys = { "fps", "cpu", "gpu", "other" };

        /// <summary>显示项 → 所属分组（固定归属，不提供跨组移动）。</summary>
        public static string GroupOf(string key)
        {
            switch (key)
            {
                case "fps":
                case "low":
                case "ft":
                case "gen":
                    return "fps";
                case "cpu":
                case "mem":
                case "ct":
                case "cpup":
                    return "cpu";
                case "gpu":
                case "vram":
                case "gt":
                case "gpup":
                    return "gpu";
                default:
                    return "other";
            }
        }

        public static string DefaultGroupName(string group)
        {
            switch (group)
            {
                case "fps": return "帧数";
                case "cpu": return "CPU";
                case "gpu": return "GPU";
                default: return "其他";
            }
        }

        /// <summary>分组显示名：自定义优先，空串回落默认。</summary>
        public string GroupDisplayName(string group)
        {
            string v = RawGroupName(group);
            return v.Length > 0 ? v : DefaultGroupName(group);
        }

        public string RawGroupName(string group)
        {
            string v;
            switch (group)
            {
                case "fps": v = NameGroupFps; break;
                case "cpu": v = NameGroupCpu; break;
                case "gpu": v = NameGroupGpu; break;
                case "other": v = NameGroupOther; break;
                default: v = ""; break;
            }
            return (v ?? "").Trim();
        }

        public void SetGroupName(string group, string value)
        {
            string v = value == null ? "" : value.Trim();
            switch (group)
            {
                case "fps": NameGroupFps = v; break;
                case "cpu": NameGroupCpu = v; break;
                case "gpu": NameGroupGpu = v; break;
                case "other": NameGroupOther = v; break;
            }
        }

        /// <summary>各组内置的项顺序（首次启动 / 未自定义顺序时使用，比旧的平铺默认顺序更符合组内阅读习惯）。</summary>
        public static string[] DefaultGroupMetricOrder(string group)
        {
            switch (group)
            {
                case "fps": return new[] { "fps", "low", "ft", "gen" };
                case "cpu": return new[] { "cpu", "mem", "ct", "cpup" };
                case "gpu": return new[] { "gpu", "vram", "gt", "gpup" };
                case "other": return new[] { "clock", "uptime" };
                default: return new string[0];
            }
        }

        /// <summary>
        /// 按 ItemOrder 排出的组内项顺序（组内相对顺序来自拖动，缺项补末尾）。
        /// 未设置过 ItemOrder 的老配置用内置组内顺序，不沿用旧平铺顺序（否则 GPU 组会变成 显存/GPU/GT 的怪序）。
        /// </summary>
        public List<string> OrderedKeysInGroup(string group)
        {
            var result = new List<string>();
            string[] defs = DefaultGroupMetricOrder(group);
            if (string.IsNullOrEmpty(ItemOrder))
            {
                for (int i = 0; i < defs.Length; i++) result.Add(defs[i]);
                return result;
            }
            var all = OrderedKeys();
            for (int i = 0; i < all.Count; i++)
                if (GroupOf(all[i]) == group) result.Add(all[i]);
            for (int i = 0; i < defs.Length; i++)
                if (!result.Contains(defs[i])) result.Add(defs[i]);
            return result;
        }

        /// <summary>该项是否隐藏名称前缀（逐项开关，独立于全局 ShowLabels）。</summary>
        public bool IsLabelHidden(string key)
        {
            if (string.IsNullOrEmpty(HideLabels) || string.IsNullOrEmpty(key)) return false;
            string[] parts = HideLabels.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string k = (parts[i] ?? "").Trim().ToLowerInvariant();
                if (k.Length > 0 && k == key.ToLowerInvariant()) return true;
            }
            return false;
        }

        public void SetLabelHidden(string key, bool hidden)
        {
            if (string.IsNullOrEmpty(key)) return;
            string k = key.Trim().ToLowerInvariant();
            if (Array.IndexOf(MetricKeys, k) < 0) return;
            var list = new List<string>();
            if (!string.IsNullOrEmpty(HideLabels))
            {
                string[] parts = HideLabels.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = (parts[i] ?? "").Trim().ToLowerInvariant();
                    if (p.Length == 0 || Array.IndexOf(MetricKeys, p) < 0 || list.Contains(p)) continue;
                    list.Add(p);
                }
            }
            int idx = list.IndexOf(k);
            if (hidden)
            {
                if (idx < 0) list.Add(k);      // 已在列表里保持原位置，重复设置不挪动
            }
            else if (idx >= 0)
            {
                list.RemoveAt(idx);
            }
            HideLabels = string.Join(",", list.ToArray());
        }

        /// <summary>该分组的组名是否在浮窗上隐藏（逐组开关，独立于组名自定义）。</summary>
        public bool IsGroupLabelHidden(string group)
        {
            if (string.IsNullOrEmpty(HideGroupLabels) || string.IsNullOrEmpty(group)) return false;
            string want = group.Trim().ToLowerInvariant();
            string[] parts = HideGroupLabels.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string k = (parts[i] ?? "").Trim().ToLowerInvariant();
                if (k.Length > 0 && k == want) return true;
            }
            return false;
        }

        public void SetGroupLabelHidden(string group, bool hidden)
        {
            if (string.IsNullOrEmpty(group)) return;
            string k = group.Trim().ToLowerInvariant();
            if (Array.IndexOf(GroupKeys, k) < 0) return;
            var list = new List<string>();
            if (!string.IsNullOrEmpty(HideGroupLabels))
            {
                string[] parts = HideGroupLabels.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = (parts[i] ?? "").Trim().ToLowerInvariant();
                    if (p.Length == 0 || Array.IndexOf(GroupKeys, p) < 0 || list.Contains(p)) continue;
                    list.Add(p);
                }
            }
            int idx = list.IndexOf(k);
            if (hidden)
            {
                if (idx < 0) list.Add(k);
            }
            else if (idx >= 0)
            {
                list.RemoveAt(idx);
            }
            HideGroupLabels = string.Join(",", list.ToArray());
        }

        /// <summary>浮窗上的默认标签（前缀）。与设置面板上的静态项名保持一致，全部可改名。</summary>
        public static string DefaultMetricName(string key)
        {
            switch (key)
            {
                case "fps": return "真实帧";
                case "low": return "1% Low";
                case "ft": return "帧时";
                case "cpu": return "CPU使用率";
                case "mem": return "内存使用率";
                case "vram": return "显存使用率";
                case "gpu": return "GPU使用率";
                case "ct": return "CPU温度";
                case "gt": return "GPU温度";
                case "clock": return "当前时间";
                case "uptime": return "运行时长";
                case "gen": return "FPS";
                case "cpup": return "CPU功耗";
                case "gpup": return "GPU功耗";
                default: return "";
            }
        }

        /// <summary>按 ItemOrder 解析出的完整顺序（白名单过滤 + 缺项补末尾）。</summary>
        public List<string> OrderedKeys()
        {
            var result = new List<string>();
            if (!string.IsNullOrEmpty(ItemOrder))
            {
                string[] parts = ItemOrder.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string k = (parts[i] ?? "").Trim().ToLowerInvariant();
                    if (k.Length == 0) continue;
                    if (Array.IndexOf(MetricKeys, k) < 0) continue;
                    if (result.Contains(k)) continue;
                    result.Add(k);
                }
            }
            for (int i = 0; i < MetricKeys.Length; i++)
            {
                if (!result.Contains(MetricKeys[i])) result.Add(MetricKeys[i]);
            }
            return result;
        }

        /// <summary>进程白名单判定：白名单恒开（v3.2.0 起不再提供关闭入口），空白名单 = 全部拒。</summary>
        public bool AllowsProcess(string processName)
        {
            return ProcessWhitelist.IsAllowed(true, WhitelistProcesses, processName);
        }

        public void SetOrder(IList<string> keys)
        {
            if (keys == null || keys.Count == 0) { ItemOrder = ""; return; }
            var clean = new List<string>();
            for (int i = 0; i < keys.Count; i++)
            {
                string k = (keys[i] ?? "").Trim().ToLowerInvariant();
                if (Array.IndexOf(MetricKeys, k) >= 0 && !clean.Contains(k)) clean.Add(k);
            }
            ItemOrder = string.Join(",", clean.ToArray());
        }

        /// <summary>取某项的浮窗显示名：自定义优先，空则回落默认名。</summary>
        public string DisplayName(string key)
        {
            string v = null;
            switch (key)
            {
                case "fps": v = NameFps; break;
                case "low": v = NameLowFps; break;
                case "ft": v = NameFrameTime; break;
                case "cpu": v = NameCpu; break;
                case "mem": v = NameMemory; break;
                case "vram": v = NameVram; break;
                case "gpu": v = NameGpu; break;
                case "ct": v = NameCpuTemp; break;
                case "gt": v = NameGpuTemp; break;
                case "clock": v = NameClock; break;
                case "uptime": v = NameUptime; break;
                case "gen": v = NameGenFps; break;
                case "cpup": v = NameCpuPower; break;
                case "gpup": v = NameGpuPower; break;
            }
            if (string.IsNullOrEmpty(v)) return DefaultMetricName(key);
            return v;
        }

        /// <summary>
        /// 自定义名的原始值（未设置时为空串）。与 <see cref="DisplayName"/> 的区别是**不回落默认名** ——
        /// 自检要先把用户的原值存下来、改完再放回去，拿到 "FPS" 这种回落值是还不回去的。
        /// </summary>
        public string RawName(string key)
        {
            switch (key)
            {
                case "fps": return NameFps ?? "";
                case "low": return NameLowFps ?? "";
                case "ft": return NameFrameTime ?? "";
                case "cpu": return NameCpu ?? "";
                case "mem": return NameMemory ?? "";
                case "vram": return NameVram ?? "";
                case "gpu": return NameGpu ?? "";
                case "ct": return NameCpuTemp ?? "";
                case "gt": return NameGpuTemp ?? "";
                case "clock": return NameClock ?? "";
                case "uptime": return NameUptime ?? "";
                case "gen": return NameGenFps ?? "";
                case "cpup": return NameCpuPower ?? "";
                case "gpup": return NameGpuPower ?? "";
                default: return "";
            }
        }

        public void SetDisplayName(string key, string value)
        {
            string v = value == null ? "" : value.Trim();
            switch (key)
            {
                case "fps": NameFps = v; break;
                case "low": NameLowFps = v; break;
                case "ft": NameFrameTime = v; break;
                case "cpu": NameCpu = v; break;
                case "mem": NameMemory = v; break;
                case "vram": NameVram = v; break;
                case "gpu": NameGpu = v; break;
                case "ct": NameCpuTemp = v; break;
                case "gt": NameGpuTemp = v; break;
                case "clock": NameClock = v; break;
                case "uptime": NameUptime = v; break;
                case "gen": NameGenFps = v; break;
                case "cpup": NameCpuPower = v; break;
                case "gpup": NameGpuPower = v; break;
            }
        }

        /// <summary>可选文字颜色（控制面板上的色块）。</summary>
        public static readonly string[] ColorChoices =
        {
            "#FFFFFF", // 白
            "#FFD84D", // 黄
            "#5CE1E6", // 青
            "#7DFF9E", // 绿
            "#FF9F45", // 橙
            "#101418", // 近黑
        };

        // ---- 运行时派生 ----
        public static readonly int[] RefreshChoices = { 250, 500, 1000, 2000 };

        public int FontSizeMain
        {
            get
            {
                if (SizeMode == "S") return 15;
                if (SizeMode == "L") return 22;
                return 18;
            }
        }

        public int FontSizeLabel
        {
            get
            {
                if (SizeMode == "S") return 11;
                if (SizeMode == "L") return 15;
                return 13;
            }
        }

        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }

        public bool AnyMetricVisible()
        {
            return ShowCpu || ShowMemory || ShowFps || ShowLowFps || ShowVram
                || ShowClock || ShowGpu || ShowCpuTemp || ShowGpuTemp || ShowFrameTime || ShowUptime
                || ShowGenFps || ShowCpuPower || ShowGpuPower;
        }

        /// <summary>是否需要向 nvml.dll 要数据（GPU 温度、利用率与功耗共用一份句柄）。</summary>
        public bool NeedsGpuProbe()
        {
            return ShowGpu || ShowGpuTemp || ShowGpuPower;
        }

        /// <summary>
        /// 配置归一化（HUDNote 3.0.0 起不做跨版本迁移，SchemaVersion 固定为 1）：
        /// 只把 null 字符串补成空串、三档配置里的历史位置字段清零、主题/显示器名补默认值。
        /// DataContractJsonSerializer 不走构造函数，缺字段得到的类型默认值（false/0/null）原样保留。
        /// </summary>
        internal static AppSettings Normalize(AppSettings s)
        {
            s.SchemaVersion = 1;

            // 三档配置上残留的历史位置字段直接清零；待归档的自定义位置（HAlign=-1）原样保留，
            // 由浮窗首次定位时按最近档位归档（见 OverlayWindow）。
            if (s.HAlign >= 0 && s.HAlign <= 2)
            {
                s.CenterOffsetX = 0;
                s.CenterOffsetPending = false;
                s.OffsetX = 0;
                s.OffsetY = 0;
            }
            if (s.HAlign < -1 || s.HAlign > 2) s.HAlign = -1;

            if (s.WhitelistProcesses == null) s.WhitelistProcesses = "";
            if (s.NameCpuPower == null) s.NameCpuPower = "";
            if (s.NameGpuPower == null) s.NameGpuPower = "";
            if (s.NameGroupFps == null) s.NameGroupFps = "";
            if (s.NameGroupCpu == null) s.NameGroupCpu = "";
            if (s.NameGroupGpu == null) s.NameGroupGpu = "";
            if (s.NameGroupOther == null) s.NameGroupOther = "";
            if (s.HideLabels == null) s.HideLabels = "";
            if (s.HideGroupLabels == null) s.HideGroupLabels = "";

            // 界面主题：老配置缺失时补 light（其余配置项不补，保持反序列化后的原值）。
            if (string.IsNullOrEmpty(s.Theme)) s.Theme = ThemeManager.Light;

            // 空串即主屏。
            if (s.MonitorId == null) s.MonitorId = "";

            // 保留月数只认 0（全部保留）/ 6 / 12 / 24；其它值（老配置缺省为 0、手改越界）归 0，不误删账本。
            if (s.UsageRetentionMonths != 0 && s.UsageRetentionMonths != 6
                && s.UsageRetentionMonths != 12 && s.UsageRetentionMonths != 24)
                s.UsageRetentionMonths = 0;

            return s;
        }
    }

    public static class SettingsStore
    {
        private static string _dir;
        private static string _filePath;

        // 序列化器构造要反射整个类型，没必要每次存盘都做一遍。
        // DataContractJsonSerializer 的 Read/Write 不是线程安全的，所以配一把锁串行用。
        private static readonly object SerGate = new object();
        private static DataContractJsonSerializer _ser;

        private static DataContractJsonSerializer Ser
        {
            get
            {
                if (_ser == null) _ser = new DataContractJsonSerializer(typeof(AppSettings));
                return _ser;
            }
        }

        public static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HUDNote");
                try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); } catch (Exception) { }
                _dir = d;
                return _dir;
            }
        }

        public static string FilePath
        {
            get
            {
                if (_filePath == null) _filePath = Path.Combine(Dir, "settings.json");
                return _filePath;
            }
        }

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new AppSettings();
                lock (SerGate)
                {
                    using (var fs = File.OpenRead(FilePath))
                    {
                        var s = (AppSettings)Ser.ReadObject(fs);
                        if (s != null) return AppSettings.Normalize(s);
                    }
                }
            }
            catch (Exception)
            {
                // 配置损坏不应阻塞启动：回落默认值，旧文件留作 .bak
                try
                {
                    var bak = FilePath + ".bak";
                    if (File.Exists(bak)) File.Delete(bak);
                    if (File.Exists(FilePath)) File.Move(FilePath, bak);
                }
                catch (Exception) { }
            }
            return new AppSettings();
        }

        /// <summary>
        /// 「只读模式」：自检入口（--selftest / --measure-settings / --window-audit / --shot）
        /// 会构造真实视图、模拟点击按钮，那条链路末端是延时落盘。
        /// 自检分支一律先把它置 true，避免探针改动用户配置。
        /// </summary>
        public static bool SaveSuppressed;

        public static bool Save(AppSettings s)
        {
            if (s == null) return false;
            if (SaveSuppressed) return true;   // 当作成功：调用方不需要区分「没写」和「写失败」
            try
            {
                // 先写临时文件再替换：掉电/强杀时不会留下半个 JSON
                var tmp = FilePath + ".tmp";
                lock (SerGate)
                {
                    using (var fs = File.Create(tmp)) Ser.WriteObject(fs, s);
                }
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
