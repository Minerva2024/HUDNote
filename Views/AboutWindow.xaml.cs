using System;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Input;
using PerfOverlay.Services;

namespace PerfOverlay.Views
{
    /// <summary>关于：显示当前版本与基本信息（不再内置检查更新 / 自动更新）。</summary>
    public partial class AboutWindow : Window
    {
        /// <summary>诊断用：底部两个按钮（打开 GitHub / 完成）。</summary>
        public System.Windows.FrameworkElement[] ActionButtons()
        {
            return new System.Windows.FrameworkElement[] { BtnRepo, BtnDone };
        }

        public AboutWindow()
        {
            InitializeComponent();
            TxtVersion.Text = "v" + AppInfo.CurrentVersion;
        }

        private void OnOpenRepo(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(AppInfo.RepoUrl) { UseShellExecute = true }); }
            catch (Exception) { }
        }

        private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        /// <summary>探针用：把窗口挪到屏幕外，不抢焦点也不闪。</summary>
        public void MoveOffscreen()
        {
            Left = -20000;
            Top = -20000;
        }

        /// <summary>探针用：量两个按钮的间距与是否被压窄。</summary>
        public string GeometryReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("window = " + ActualWidth.ToString("F1") + " x " + ActualHeight.ToString("F1"));
            var repo = Box(BtnRepo, this);
            var done = Box(BtnDone, this);
            double gap = done.Left - repo.Right;
            sb.AppendLine("repo = [" + repo.Left.ToString("F1") + ".." + repo.Right.ToString("F1") + "]");
            sb.AppendLine("done = [" + done.Left.ToString("F1") + ".." + done.Right.ToString("F1") + "]");
            sb.AppendLine("gap = " + gap.ToString("F1") + " => " + (gap >= 0 ? "OK" : "OVERLAP"));

            foreach (var b in new[] { BtnRepo, BtnDone })
            {
                double actual = b.ActualWidth;
                var margin = b.Margin;
                b.Margin = new Thickness(0);
                b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double need = b.DesiredSize.Width;
                b.Margin = margin;
                bool ok = actual + 0.5 >= need;
                if (done.Right > ActualWidth + 0.5) ok = false;
                sb.AppendLine("btn[" + b.Content + "] actual=" + actual.ToString("F1")
                              + " need=" + need.ToString("F1")
                              + " => " + (ok ? "OK" : "SQUEEZED"));
            }
            return sb.ToString();
        }

        private static Rect Box(FrameworkElement e, UIElement root)
        {
            var p = e.TranslatePoint(new Point(0, 0), root);
            return new Rect(p.X, p.Y, e.ActualWidth, e.ActualHeight);
        }
    }
}
