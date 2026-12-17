using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PerfOverlay.Services
{
    /// <summary>当前正在运行（有可见顶层窗口）的一个程序。</summary>
    public sealed class RunningApp
    {
        /// <summary>进程名，不带 .exe（与 Process.ProcessName 口径一致，如 msedge）。</summary>
        public string ProcessName = "";
        /// <summary>当前窗口标题（可能为空）。</summary>
        public string Title = "";

        public string Key { get { return ProcessWhitelist.Normalize(ProcessName); } }
        public string DisplayName { get { return ProcessWhitelist.DisplayName(ProcessName); } }
    }

    /// <summary>
    /// 枚举「当前全部前台程序」：有可见顶层窗口且带标题的进程，按进程名去重、按首字母正序。
    /// 只做只读枚举，不注入、不修改目标进程；用于快捷添加白名单的选择列表。
    /// </summary>
    public static class RunningApps
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

        private const uint GW_OWNER = 4;
        private const int DWMWA_CLOAKED = 14;

        /// <summary>
        /// 枚举当前所有带可见窗口的程序。返回按归一化进程名排序、去重的列表；
        /// 本程序自身不列出（添加自己进白名单没有意义）。
        /// </summary>
        public static List<RunningApp> Enumerate()
        {
            int selfPid = 0;
            try { selfPid = Process.GetCurrentProcess().Id; } catch (Exception) { }

            var map = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
            var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                EnumWindows((hWnd, lParam) =>
                {
                    try
                    {
                        if (!IsWindowVisible(hWnd) || !IsWindow(hWnd)) return true;
                        // 有 owner 的窗口是被主窗口带出来的弹窗 / 工具窗，不算独立程序
                        if (GetWindow(hWnd, GW_OWNER) != IntPtr.Zero) return true;

                        int cloaked;
                        if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                            return true;

                        int len = GetWindowTextLength(hWnd);
                        if (len <= 0) return true;
                        var sb = new StringBuilder(len + 2);
                        GetWindowText(hWnd, sb, sb.Capacity);
                        string title = sb.ToString().Trim();
                        if (title.Length == 0) return true;

                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (pid == 0 || (int)pid == selfPid) return true;

                        string procName = "";
                        try
                        {
                            using (var p = Process.GetProcessById((int)pid))
                                procName = p.ProcessName ?? "";
                        }
                        catch (Exception) { }
                        if (procName.Length == 0) return true;

                        string key = ProcessWhitelist.Normalize(procName);
                        if (key.Length == 0 || key == "perfoverlay") return true;

                        RunningApp app;
                        if (!map.TryGetValue(key, out app))
                        {
                            app = new RunningApp { ProcessName = procName, Title = title };
                            map[key] = app;
                        }
                        else if (!titles.ContainsKey(key))
                        {
                            // 同名多窗口时优先保留带标题的那个（首个别名为空的窗口不要抢占）
                            app.Title = title;
                        }
                        titles[key] = title;
                    }
                    catch (Exception) { }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception) { }

            var list = new List<RunningApp>(map.Values);
            list.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            return list;
        }
    }
}
