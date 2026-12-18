using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PerfOverlay.Services;

namespace PerfOverlay.Views
{
    /// <summary>
    /// 「快捷添加白名单」选择窗：列出当前所有带可见窗口的程序（按首字母正序）。
    /// 勾选后确认，由调用方把选中的进程名追加进白名单；已在名单内的程序置灰勾选。
    ///
    /// 独立模态窗口而不是面板内嵌层：列表需要滚动，而设置面板有「无滚动条」布局体检，
    /// 把 ScrollViewer 放进面板视觉树会被算成面板自己的滚动条。
    /// </summary>
    public partial class WhitelistPickerWindow : Window
    {
        private readonly HashSet<string> _existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<CheckBox> _boxes = new List<CheckBox>();

        /// <summary>确认后选中的进程名（不含已在名单里的项）。取消时为空数组。</summary>
        public string[] SelectedNames { get; private set; } = new string[0];

        private WhitelistPickerWindow(string existingList, List<RunningApp> apps)
        {
            InitializeComponent();
            foreach (string n in ProcessWhitelist.Parse(existingList)) _existing.Add(n);
            LoadApps(apps ?? RunningApps.Enumerate());
        }

        /// <summary>诊断/配图用：给定样例程序列表构造（离屏、不激活），不枚举本机真实程序。</summary>
        internal static WhitelistPickerWindow CreateForAudit(string existingList, List<RunningApp> apps)
        {
            var w = new WhitelistPickerWindow(existingList, apps)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -4400,
                Top = 0,
                Opacity = 0,
                ShowActivated = false
            };
            return w;
        }

        /// <summary>打开选择窗；返回用户新勾选并确认的进程名（未确认返回空数组）。</summary>
        public static string[] Pick(Window owner, string existingList)
        {
            var w = new WhitelistPickerWindow(existingList, null);
            if (owner != null && owner.IsVisible) w.Owner = owner;
            else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { w.ShowDialog(); } catch (Exception) { }
            return w.SelectedNames ?? new string[0];
        }

        private void LoadApps(List<RunningApp> apps)
        {
            AppList.Children.Clear();
            _boxes.Clear();

            foreach (RunningApp app in apps)
            {
                bool already = _existing.Contains(app.Key);

                var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                line.Children.Add(new TextBlock
                {
                    Text = app.DisplayName,
                    FontSize = 12.5,
                    Foreground = (Brush)FindResource("TextPrimary"),
                    VerticalAlignment = VerticalAlignment.Center
                });

                if (already)
                {
                    line.Children.Add(new TextBlock
                    {
                        Text = "  ·  " + UiText.T("L.WhitelistAlready"),
                        FontSize = 11,
                        Foreground = (Brush)FindResource("TextHint"),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                else if (!string.IsNullOrEmpty(app.Title))
                {
                    line.Children.Add(new TextBlock
                    {
                        Text = "  " + app.Title,
                        FontSize = 11,
                        Foreground = (Brush)FindResource("TextHint"),
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 230
                    });
                }

                var cb = new CheckBox
                {
                    Style = (Style)FindResource("Switch"),
                    Content = line,
                    Tag = app.ProcessName,
                    IsChecked = already,
                    IsEnabled = !already,
                    Margin = new Thickness(0, 0, 0, 10)
                };
                cb.Checked += (s, e) => UpdateCount();
                cb.Unchecked += (s, e) => UpdateCount();

                _boxes.Add(cb);
                AppList.Children.Add(cb);
            }

            bool any = _boxes.Count > 0;
            TxtEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            BtnConfirm.IsEnabled = any;
            UpdateCount();
        }

        private void UpdateCount()
        {
            int picked = 0;
            foreach (CheckBox cb in _boxes)
                if (cb.IsEnabled && cb.IsChecked == true) picked++;
            TxtCount.Text = UiText.F("L.WhitelistPickSelected", picked);
        }

        private void OnConfirmClick(object sender, RoutedEventArgs e)
        {
            var picked = new List<string>();
            foreach (CheckBox cb in _boxes)
                if (cb.IsEnabled && cb.IsChecked == true)
                    picked.Add(cb.Tag as string ?? "");
            SelectedNames = picked.ToArray();
            DialogResult = true;
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            SelectedNames = new string[0];
            Close();
        }

        private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            try { DragMove(); } catch (Exception) { }
        }
    }
}
