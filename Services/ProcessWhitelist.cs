using System;
using System.Collections.Generic;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 进程白名单：按进程名匹配（写 game 或 game.exe 等价，忽略大小写）。
    ///
    /// 语义（用户确认）：
    ///   · 功能关闭 → 全部放行（不限制）；
    ///   · 功能开启且名单为空 → 没有任何程序被允许（不采集帧数、不显示浮窗）；
    ///   · 功能开启且名单非空 → 只有名单内的进程放行。
    ///
    /// 解析和匹配都是纯函数，--selftest 直接用真值表钉死。
    /// </summary>
    public static class ProcessWhitelist
    {
        private static readonly char[] Separators = { ',', ';', '，', '；', '、', ' ', '\t', '\r', '\n' };

        /// <summary>归一化单个进程名：去空白、去首尾引号、去 .exe 后缀、转小写。</summary>
        public static string Normalize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string s = name.Trim().Trim('"').Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - 4);
            return s.Trim().ToLowerInvariant();
        }

        /// <summary>把名单文本拆成归一化后的进程名数组（去重、忽略空项）。</summary>
        public static string[] Parse(string raw)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(raw)) return list.ToArray();
            string[] parts = raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string n = Normalize(parts[i]);
                if (n.Length == 0) continue;
                if (!list.Contains(n)) list.Add(n);
            }
            return list.ToArray();
        }

        /// <summary>展示用名称：归一化名 + .exe（例：msedge → msedge.exe）。</summary>
        public static string DisplayName(string name)
        {
            string n = Normalize(name);
            return n.Length == 0 ? "" : n + ".exe";
        }

        /// <summary>
        /// 名单解析结果按首字母正序（不区分大小写）排好 —— 管理列表与写回文本都走这里。
        /// </summary>
        public static string[] Sorted(string raw)
        {
            string[] names = Parse(raw);
            Array.Sort(names, StringComparer.OrdinalIgnoreCase);
            return names;
        }

        /// <summary>把名单数组拼回配置文件里的文本（逗号 + 空格）。</summary>
        public static string Join(IEnumerable<string> names)
        {
            if (names == null) return "";
            var list = new List<string>();
            foreach (string n in names)
            {
                string v = Normalize(n);
                if (v.Length > 0 && !list.Contains(v)) list.Add(v);
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(", ", list.ToArray());
        }

        /// <summary>
        /// 往名单里追加若干个进程名：归一化、去重、按首字母正序后写回文本。
        /// 快捷添加按钮走这里，保证名单始终有序。
        /// </summary>
        public static string Merge(string raw, IEnumerable<string> adds)
        {
            var list = new List<string>(Parse(raw));
            if (adds != null)
            {
                foreach (string a in adds)
                {
                    string n = Normalize(a);
                    if (n.Length > 0 && !list.Contains(n)) list.Add(n);
                }
            }
            return Join(list);
        }

        /// <summary>从名单里删掉一个进程名（按归一化名匹配），返回排序后的新文本。</summary>
        public static string Remove(string raw, string name)
        {
            string want = Normalize(name);
            var list = new List<string>(Parse(raw));
            if (want.Length > 0) list.RemoveAll(x => string.Equals(x, want, StringComparison.OrdinalIgnoreCase));
            return Join(list);
        }

        /// <summary>
        /// 切换名单中的某个进程（白名单快捷键用）：已在名单内 → 移出，否则 → 加入。
        /// 返回整理排序后的新名单文本；removed = true 表示本次是移出。
        /// </summary>
        public static string Toggle(string raw, string name, out bool removed)
        {
            string n = Normalize(name);
            removed = n.Length > 0 && IsAllowed(true, raw, n);
            return removed ? Remove(raw, n) : Merge(raw, new[] { n });
        }

        /// <summary>判定某个进程当前是否放行。</summary>
        public static bool IsAllowed(bool enabled, string rawList, string processName)
        {
            if (!enabled) return true;               // 白名单功能关闭：不限制
            string want = Normalize(processName);
            if (want.Length == 0) return false;
            string[] names = Parse(rawList);
            if (names.Length == 0) return false;     // 空白名单：没有程序被允许
            for (int i = 0; i < names.Length; i++)
                if (names[i] == want) return true;
            return false;
        }
    }
}
