using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 采集目标窗口的 Win32 查询：前台窗口 + PID、按 PID 找主窗口、客户区物理矩形。
    /// 全部只读、免权限（同用户进程即可）；不注入、不挂钩目标程序。
    /// </summary>
    public static class TargetWindowProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();

        private const uint GW_OWNER = 4;

        /// <summary>当前进程 PID（「前台属于本程序」判定用；不走 Process 对象，省一次句柄）。</summary>
        public static int SelfPid { get { return (int)GetCurrentProcessId(); } }

        /// <summary>当前前台窗口及其进程 ID；没有前台窗口时返回 IntPtr.Zero。</summary>
        public static IntPtr GetForeground(out int pid)
        {
            pid = 0;
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return IntPtr.Zero;
            uint p;
            GetWindowThreadProcessId(h, out p);
            pid = (int)p;
            return h;
        }

        public static bool IsMinimized(IntPtr h) { return h != IntPtr.Zero && IsIconic(h); }

        /// <summary>
        /// 按 PID 找主窗口：枚举该进程的可见、无 owner 顶层窗口，取面积最大者；
        /// 一个可见的都没有但存在最小化窗口时返回那个最小化窗口（调用方据此判 Hidden）。
        /// 仅在「本程序自己的窗口在前台」（设置面板/浮窗/菜单）时使用 —— 此时前台窗口不是目标，
        /// 要靠 PID 把原目标窗口找回来，浮窗才能继续显示在它里面。
        /// </summary>
        public static IntPtr FindMainWindow(int pid)
        {
            if (pid <= 0) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero, minimized = IntPtr.Zero;
            long bestArea = 0;
            EnumWindowsProc cb = (h, l) =>
            {
                uint p;
                GetWindowThreadProcessId(h, out p);
                if ((int)p != pid) return true;
                if (!IsWindowVisible(h)) return true;
                if (GetWindow(h, GW_OWNER) != IntPtr.Zero) return true;
                if (IsIconic(h)) { if (minimized == IntPtr.Zero) minimized = h; return true; }
                RECT r;
                if (!GetWindowRect(h, out r)) return true;
                long area = (long)Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
                if (area > bestArea) { bestArea = area; best = h; }
                return true;
            };
            try { EnumWindows(cb, IntPtr.Zero); }
            catch (Exception) { return IntPtr.Zero; }
            return best != IntPtr.Zero ? best : minimized;
        }

        /// <summary>窗口客户区在屏幕上的物理像素矩形（不含标题栏与边框）。</summary>
        public static bool TryGetClientRect(IntPtr hWnd, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            if (hWnd == IntPtr.Zero) return false;
            RECT cr;
            if (!GetClientRect(hWnd, out cr)) return false;
            int w = cr.Right - cr.Left, h = cr.Bottom - cr.Top;
            if (w <= 0 || h <= 0) return false;
            POINT tl = new POINT();
            tl.X = cr.Left;
            tl.Y = cr.Top;   // 通常都是 0,0，仍照通用写法带上
            if (!ClientToScreen(hWnd, ref tl)) return false;
            rect = new Rectangle(tl.X, tl.Y, w, h);
            return true;
        }
    }
}
