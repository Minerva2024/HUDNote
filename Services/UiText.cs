using System;
using System.Globalization;
using System.Windows;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 界面文案读取（仅中文）：XAML 侧用 {DynamicResource L.Xxx} 直接取 Themes/Lang.zh.xaml，
    /// C# 侧用 UiText.T / UiText.F 读取同一份字典。程序不提供语言切换。
    /// 取不到时返回 key 本身，方便自检发现漏键。
    /// </summary>
    public static class UiText
    {
        public static string T(string key)
        {
            try
            {
                var app = Application.Current;
                if (app != null)
                {
                    object v = app.TryFindResource(key);
                    if (v is string) return (string)v;
                }
            }
            catch (Exception) { }
            return key;
        }

        public static string F(string key, params object[] args)
        {
            string fmt = T(key);
            try { return string.Format(CultureInfo.CurrentCulture, fmt, args); }
            catch (Exception) { return fmt; }
        }
    }
}
