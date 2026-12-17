using System;
using System.Diagnostics;
using System.Reflection;

namespace PerfOverlay.Services
{
    /// <summary>程序自身信息（版本号 / 当前 exe 路径 / 仓库地址）。</summary>
    public static class AppInfo
    {
        public const string RepoUrl = "https://github.com/cjx2022/PerfOverlay";

        /// <summary>当前版本，如 "1.2.3.1"。取程序集版本，改版本号只改 csproj。</summary>
        public static string CurrentVersion
        {
            get
            {
                try
                {
                    var v = Assembly.GetExecutingAssembly().GetName().Version;
                    if (v == null) return "0.0.0";
                    return v.Revision > 0
                        ? string.Format("{0}.{1}.{2}.{3}", v.Major, v.Minor, v.Build, v.Revision)
                        : string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
                }
                catch (Exception) { return "0.0.0"; }
            }
        }

        /// <summary>当前进程正在跑的 exe 完整路径。</summary>
        public static string CurrentExePath
        {
            get
            {
                try { return Process.GetCurrentProcess().MainModule.FileName; }
                catch (Exception)
                {
                    try { return Assembly.GetExecutingAssembly().Location; }
                    catch (Exception) { return ""; }
                }
            }
        }
    }
}
