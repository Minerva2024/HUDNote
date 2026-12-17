using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 按 PID 读取进程运行时长：进程创建时刻到现在的间隔（与任务管理器的「运行时长」同口径）。
    ///
    /// 主路径走 Win32 GetProcessTimes（PROCESS_QUERY_LIMITED_INFORMATION 权限，
    /// 同用户进程基本都拿得到，不依赖 .NET 的 Process.StartTime 内部句柄）；
    /// 失败再退回 Process.GetProcessById(pid).StartTime。拿不到返回 false，由调用方显示 0。
    ///
    /// 不缓存创建时刻：PID 会被系统复用，缓存后旧进程退出的 PID 被新进程接走会算出错误时长；
    /// 每轮采样直接查询一次（OpenProcess + GetProcessTimes，开销可忽略）。
    /// </summary>
    public static class ProcessUptime
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr hProcess,
            out FILETIME creation, out FILETIME exit, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr h);

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        /// <summary>读取指定 PID 的进程运行时长（进程启动至今）。</summary>
        public static bool TryGetElapsed(int pid, out TimeSpan elapsed)
        {
            elapsed = TimeSpan.Zero;
            if (pid <= 0) return false;

            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (h != IntPtr.Zero)
                {
                    FILETIME c, e, k, u;
                    if (GetProcessTimes(h, out c, out e, out k, out u))
                    {
                        long ft = ((long)c.High << 32) | c.Low;
                        if (ft > 0)
                        {
                            DateTime createdUtc = DateTime.FromFileTimeUtc(ft);
                            DateTime nowUtc = DateTime.UtcNow;
                            elapsed = nowUtc > createdUtc ? nowUtc - createdUtc : TimeSpan.Zero;
                            return true;
                        }
                    }
                }
            }
            catch (Exception) { }
            finally
            {
                if (h != IntPtr.Zero)
                {
                    try { CloseHandle(h); } catch (Exception) { }
                }
            }

            // 兜底：.NET 的 Process.StartTime（同样需要查询权限）
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    DateTime start = p.StartTime;
                    elapsed = DateTime.Now - start;
                    if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
                    return true;
                }
            }
            catch (Exception)
            {
                elapsed = TimeSpan.Zero;
                return false;
            }
        }

        /// <summary>格式化为 时:分:秒；PID 无效 / 进程已退出时显示 00:00:00。</summary>
        public static string FormatForPid(int pid)
        {
            TimeSpan e;
            if (!TryGetElapsed(pid, out e)) return AppRuntime.FormatUptime(TimeSpan.Zero);
            return AppRuntime.FormatUptime(e);
        }
    }
}
