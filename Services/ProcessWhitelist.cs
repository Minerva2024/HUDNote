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
