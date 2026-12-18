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
    /// 白名单管理窗：按首字母正序展示所有白名单程序，每项可单独移除。
    /// 关闭后把更新过的名单文本交回设置面板写回（与输入框保持同一份数据源）。
    /// </summary>
    public partial class WhitelistManageWindow : Window
    {
        private readonly List<string> _names = new List<string>();

        /// <summary>关闭时的名单文本（排序后的逗号分隔列表）。</summary>
        public string ResultList { get; private set; } = "";

        private WhitelistManageWindow(string rawList)
        {
            InitializeComponent();
            string[] sorted = ProcessWhitelist.Sorted(rawList);
            for (int i = 0; i < sorted.Length; i++) _names.Add(sorted[i]);
            Rebuild();
        }

        /// <summary>诊断/配图用：给定名单文本离屏构造（不激活）。</summary>
        internal static WhitelistManageWindow CreateForAudit(string rawList)
        {
            var w = new WhitelistManageWindow(rawList ?? "")
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -4400,
                Top = 0,
                Opacity = 0,
                ShowActivated = false
            };
            return w;
        }

        /// <summary>打开管理窗；返回更新后的名单文本（取消/关窗也返回当前状态，未改动时与传入相同）。</summary>
        public static string Manage(Window owner, string rawList)
        {
            var w = new WhitelistManageWindow(rawList ?? "");
            if (owner != null && owner.IsVisible) w.Owner = owner;
            else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { w.ShowDialog(); } catch (Exception) { }
            return w.ResultList;
        }

        private void Rebuild()
        {
            ItemList.Children.Clear();
            bool any = _names.Count > 0;
            TxtEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            ListScroll.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < _names.Count; i++)
            {
                string name = _names[i];
                var row = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 4, 6, 4),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                row.SetResourceReference(Border.BackgroundProperty, "InputBg");
                row.SetResourceReference(Border.BorderBrushProperty, "CardBorder");

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var txt = new TextBlock
                {
                    Text = ProcessWhitelist.DisplayName(name),
                    FontSize = 12.5,
                    VerticalAlignment = VerticalAlignment.Center
                };
                txt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                Grid.SetColumn(txt, 0);
                grid.Children.Add(txt);

                var btn = new Button
                {
                    Content = UiText.T("L.WhitelistRemove"),
                    Style = (Style)FindResource("GhostButton"),
                    FontSize = 11,
                    Padding = new Thickness(8, 2, 8, 2),
                    Tag = name,
                    VerticalAlignment = VerticalAlignment.Center
                };
                btn.Click += OnRemoveClick;
                Grid.SetColumn(btn, 1);
                grid.Children.Add(btn);

                row.Child = grid;
                ItemList.Children.Add(row);
            }

            TxtCount.Text = UiText.F("L.WhitelistManageCount", _names.Count);
            ResultList = ProcessWhitelist.Join(_names);
        }

        private void OnRemoveClick(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            string name = fe != null ? fe.Tag as string : null;
            if (string.IsNullOrEmpty(name)) return;
            _names.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            Rebuild();
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            ResultList = ProcessWhitelist.Join(_names);
            Close();
        }

        private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            try { DragMove(); } catch (Exception) { }
        }
    }
}
