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
        /// <summary>拥有该窗口的进程 PID。</summary>
        public int Pid;
        /// <summary>进程名，不带 .exe（与 Process.ProcessName 口径一致，如 msedge）。</summary>
        public string ProcessName = "";
        /// <summary>当前窗口标题（可能为空）。</summary>
        public string Title = "";

        public string Key { get { return ProcessWhitelist.Normalize(ProcessName); } }
        public string DisplayName { get { return ProcessWhitelist.DisplayName(ProcessName); } }
    }

    /// <summary>一个采集目标：PID + 进程名（白名单多目标采集用）。</summary>
    public struct CaptureTarget
    {
        public int Pid;
        public string Name;
    }

    /// <summary>
    /// 枚举「当前全部前台程序」：有可见顶层窗口且带标题的进程。
    /// 只做只读枚举，不注入、不修改目标进程；供白名单选择列表与多目标采集使用。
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
        /// 枚举当前所有带可见窗口的程序（按进程名去重 —— 供「添加白名单」选择列表用）。
        /// 本程序自身不列出。
        /// </summary>
        public static List<RunningApp> Enumerate()
        {
            var map = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
            foreach (RunningApp app in ScanWindows())
            {
                RunningApp cur;
                if (!map.TryGetValue(app.Key, out cur) || cur.Title.Length == 0)
                    map[app.Key] = app;
            }
            var list = new List<RunningApp>(map.Values);
            list.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        /// <summary>
        /// 枚举当前所有带可见窗口的进程（按 PID 去重 —— 供白名单多目标采集用：
        /// 同一进程名可能有多个实例，全部都要能采集；同名 GPU 子进程由引擎按名字回落）。
        /// 本程序自身不列出。
        /// </summary>
        public static List<RunningApp> EnumerateProcesses()
        {
            var map = new Dictionary<int, RunningApp>();
            foreach (RunningApp app in ScanWindows())
            {
                RunningApp cur;
                if (!map.TryGetValue(app.Pid, out cur) || cur.Title.Length == 0)
                    map[app.Pid] = app;
            }
            var list = new List<RunningApp>(map.Values);
            list.Sort((a, b) =>
            {
                int c = string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : a.Pid.CompareTo(b.Pid);
            });
            return list;
        }

        private static List<RunningApp> ScanWindows()
        {
            int selfPid = 0;
            try { selfPid = Process.GetCurrentProcess().Id; } catch (Exception) { }

            var list = new List<RunningApp>();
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

                        list.Add(new RunningApp { Pid = (int)pid, ProcessName = procName, Title = title });
                    }
                    catch (Exception) { }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception) { }
            return list;
        }
    }
}
