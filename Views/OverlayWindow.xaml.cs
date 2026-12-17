using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PerfOverlay.Controls;
using PerfOverlay.Services;

namespace PerfOverlay.Views
{
    /// <summary>
    /// 裸文字叠加层：一行白字直接压在画面上（FPS 60  LOW 48  CPU 23% …），
    /// 白字带黑色描边，保证在亮背景上也能看清。可在设置里切成淡卡片底。
    /// </summary>
    public partial class OverlayWindow : Window
    {
        private AppSettings _settings = new AppSettings();
        private readonly Dictionary<string, GroupUi> _groups = new Dictionary<string, GroupUi>();
        /// <summary>所有启用字段都可见时的完整内容宽度（DIP）；用于旧配置自定义位置换算中心锚点。</summary>
        private double _fullContentWidth;

        private bool _dragging;
        /// <summary>拖动起点：光标物理坐标（抓的是 GetCursorPos，不是 WPF 的 DIP 点）。</summary>
        private NativeMethods.POINT _dragCursor;
        /// <summary>拖动起点：窗口物理矩形。</summary>
        private System.Drawing.Rectangle _dragRect;

        /// <summary>主屏缩放比。浮窗的**物理**尺寸以它为基准（见 SizeRatio）。</summary>
        private double _refScale;

        /// <summary>最近一次读数：换屏重建会把文字刷回占位符，重建完立刻回填，避免闪一下 N/A。</summary>
        private MetricsSnapshot _lastSnap;

        // ---- 跟随采集目标窗口（v1.3）----
        /// <summary>200ms 轮询：前台切换 / 目标窗口移动缩放 / 最小化都由它跟上。</summary>
        private readonly System.Windows.Threading.DispatcherTimer _followTimer;
        /// <summary>最近一次评估出来的定位模式与锚点（物理像素）。</summary>
        private FollowMode _followMode = FollowMode.Screen;
        private System.Drawing.Rectangle _followAnchor = System.Drawing.Rectangle.Empty;

        /// <summary>
        /// 竖排模式由 <c>_settings.ColumnLayout</c> 决定，是**用户在面板上点的**，
        /// 不再按可用宽度自动折列 —— 自动折列会在窗口一窄时自己变形态，
        /// 用户既不知道为什么变，也钉不住自己喜欢的样式。
        /// </summary>
        private bool ColumnMode { get { return _settings.ColumnLayout; } }

        // ---- 阈值（内置，不做配置 UI）----
        // 温度 80°C 是常见降频起点；占用 90% 是接近爆显存/换页的位置。
        // FPS 故意不设：锁 30/40 帧的游戏会让红字常亮，反而失去警示意义。
        private const double ThresholdTempC = 80.0;
        private const double ThresholdPercent = 90.0;

        /// <summary>超阈值时的字色。选偏亮的红，在深色桌面与浅色桌面上都能读。</summary>
        private static readonly Color HotColor = Color.FromRgb(0xFF, 0x6B, 0x6B);

        /// <summary>冻结的共享笔刷：每项每秒都要比对一次，没必要每次 new 一支。</summary>
        private static readonly Brush HotBrush = MakeFrozen(HotColor);

        /// <summary>诊断用：超阈值字色的 ARGB 字符串。断言与界面同源，免得两边各写一个值。</summary>
        public static string HotColorArgb { get { return HotColor.ToString(); } }

        private static Brush MakeFrozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        // 贴角边距：复位后要紧贴右上角。这里基于「工作区」计算，所以顶部停靠的
        // 任务栏/Dock 已经被工作区让开，不需要再额外加几十像素的固定偏移
        // （以前 EdgeTop=52 是给顶部任务栏留的，在这台机器上等于白留一条 52 DIP 的缝）。
        // EdgeTop 再收到 2：8 的时候肉眼还看得出"没贴上去"（1.25 DPI 下 8 DIP = 10 像素），
        // 2 DIP 在物理屏上只有 2~3 像素，等于贴边但仍留出描边不被屏幕边缘压住的余地。
        public const double EdgeRight = 8;
        public const double EdgeTop = 2;

        /// <summary>
        /// 诊断用：把右键菜单在指定屏幕坐标展开，用于核对菜单皮肤的真实渲染。
        /// 正常运行时不会调用。
        /// </summary>
        public void OpenMenuAt(double x, double y)
        {
            CtxMenu.PlacementTarget = this;
            CtxMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
            CtxMenu.HorizontalOffset = x;
            CtxMenu.VerticalOffset = y;
            CtxMenu.IsOpen = true;
        }

        /// <summary>
        /// 诊断用：竖排形态下「标签左缘」与「数值左缘」各自的极值。
        /// 返回 [标签min, 标签max, 数值min, 数值max]（DIP）。
        ///
        /// 竖排唯一的排版诉求就是这两列各自成一条直线。差 0.4 DIP 在截图里根本看不出来，
        /// 但肉眼能看到的「锯齿」正是这些小差累积出来的，所以必须量、不能看。
        /// </summary>
        public double[] ColumnLineSpread()
        {
            double lmin = double.MaxValue, lmax = double.MinValue;
            double vmin = double.MaxValue, vmax = double.MinValue;

            foreach (var kv in _groups)
            {
                var g = kv.Value;
                if (g.Value == null) continue;
                if (g.Root.Visibility != Visibility.Visible) continue;

                double vx = g.Value.TranslatePoint(new Point(0, 0), this).X;
                if (vx < vmin) vmin = vx;
                if (vx > vmax) vmax = vx;

                if (g.Label == null) continue;   // 时间块没有标签，只参与数值列
                double lx = g.Label.TranslatePoint(new Point(0, 0), this).X;
                if (lx < lmin) lmin = lx;
                if (lx > lmax) lmax = lx;
            }

            if (lmin == double.MaxValue) { lmin = 0; lmax = 0; }
            if (vmin == double.MaxValue) { vmin = 0; vmax = 0; }
            return new[] { lmin, lmax, vmin, vmax };
        }

        /// <summary>诊断用：当前是不是竖排。</summary>
        public bool IsColumnLayout { get { return ColumnMode; } }

        /// <summary>
        /// 诊断用：横排下相邻两组之间的**墨迹间隙**（DIP）。
        ///
        /// 为什么不能只看布局框的间距：数值格子是定宽的，短数字后面天然留白，
        /// 用户眼睛量的是「前一个数的最后一个字 → 后一组标签的第一个字」，
        /// 这段距离 = 组间距 + 格子里的空白。v1.1.0 的「组间缝太大」就是这段一直是 13~18 DIP。
        /// 这里把它逐组量出来，断言直接改它，不再靠肉眼看缩略图。
        /// </summary>
        public double[] InkGaps()
        {
            var gaps = new List<double>();
            double fs = ScaledFontSize();
            double strokeW = ScaledStrokeWidth();
            double pad = strokeW / 2.0;

            double prevRight = double.NaN;
            foreach (var child in RowsHost.Children)
            {
                var fe = child as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible) continue;

                double inkLeft = fe.TranslatePoint(new Point(0, 0), this).X - pad;

                GroupUi g = null;
                foreach (var kv in _groups)
                {
                    if (ReferenceEquals(kv.Value.Root, child)) { g = kv.Value; break; }
                }

                if (g != null && g.Value != null && !double.IsNaN(prevRight))
                    gaps.Add(inkLeft - prevRight);

                if (g != null && g.Value != null) prevRight = InkRight(g.Value, strokeW);
                else prevRight = fe.TranslatePoint(new Point(0, 0), this).X + fe.ActualWidth;
            }
            return gaps.ToArray();
        }

        /// <summary>诊断用：逐组打印 标签宽 / 格子宽 / 当前值的墨迹宽。</summary>
        public string[] GapBreakdown()
        {
            var list = new List<string>();
            double fs = ScaledFontSize();
            double strokeW = ScaledStrokeWidth();
            foreach (var child in RowsHost.Children)
            {
                var fe = child as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible) continue;
                GroupUi g = null;
                foreach (var kv in _groups)
                    if (ReferenceEquals(kv.Value.Root, child)) { g = kv.Value; break; }
                if (g == null || g.Value == null) continue;
                double cell = g.Value.ActualWidth > 0 ? g.Value.ActualWidth : g.Value.Width;
                double ink = TextWidth(g.Value.Text ?? "", g.Value.FontSize, g.Value.FontWeight);
                string lab = g.Label == null ? "(时间)" :
                    (g.Label.Text + "=" + g.Label.ActualWidth.ToString("0.0"));
                list.Add(string.Format("{0,-14} 格={1,5:0.0} 墨={2,5:0.0} 空={3,5:0.0}", lab, cell, ink, cell - ink));
            }
            return list.ToArray();
        }

        /// <summary>某个数值控件里「字的最后一笔」落在哪个 X（DIP）。</summary>
        private double InkRight(OutlineText v, double strokeW)
        {
            double left = v.TranslatePoint(new Point(0, 0), this).X;
            double w = v.ActualWidth > 0 ? v.ActualWidth : v.Width;
            string t = v.Text ?? "";
            double tw = TextWidth(t, v.FontSize, v.FontWeight);
            double pad = strokeW / 2.0;

            if (v.TextAlignment == TextAlignment.Center) left += (w - tw) / 2.0;
            else if (v.TextAlignment == TextAlignment.Right) left += w - tw - pad;

            return left + tw + pad;
        }

        /// <summary>
        /// 诊断用：浮窗上实际的组顺序 + 标签文字 + 标签墨迹宽，格式 "key|标签|宽度"。
        /// 拖动排序、改名、截断这三件事只能靠它定案 ——
        /// 截图里 "FPS" 和 "FPS…" 差不了几个像素，肉眼判不了。
        /// </summary>
        public string[] GroupLabelsForAudit()
        {
            var list = new List<string>();
            double fs = ScaledFontSize();
            foreach (var child in RowsHost.Children)
            {
                GroupUi g = null;
                string key = "";
                foreach (var kv in _groups)
                {
                    if (!ReferenceEquals(kv.Value.Root, child)) continue;
                    g = kv.Value;
                    key = kv.Key;
                    break;
                }
                if (g == null) continue;
                string text = g.Label == null ? "" : (g.Label.Text ?? "");
                double w = TextWidth(text, fs, FontWeights.Normal);
                list.Add(key + "|" + text + "|" + w.ToString("0.0"));
            }
            return list.ToArray();
        }

        /// <summary>
        /// 诊断用：标签允许的最大墨迹宽（字符串会被 FitLabel 裁到这个宽度内）。
        /// 判「超长名字会不会把整行撑爆」必须拿这个上限比，不能自己拍一个 DIP 数。
        /// </summary>
        public double GroupLabelCapForAudit { get { return ScaledFontSize() * 6.0; } }

        /// <summary>诊断用：某项数值的字色（ARGB）。阈值变色只能靠取色定案 ——
        /// #FF6B6B 与纯白在深色壁纸的截图里都可能被看成「偏亮」，肉眼分辨不了。
        /// </summary>
        /// <summary>诊断用：当前实际可见的分组 key（隐藏字段不应出现在这里）。</summary>
        public string[] VisibleGroupKeysForAudit()
        {
            var list = new List<string>();
            foreach (var kv in _groups)
            {
                var g = kv.Value;
                if (g != null && g.Root != null && g.Root.Visibility == Visibility.Visible)
                    list.Add(kv.Key);
            }
            return list.ToArray();
        }

        public string ValueFillOf(string key)
        {
            GroupUi g;
            if (!_groups.TryGetValue(key, out g) || g.Value == null) return "";
            var b = g.Value.Fill as SolidColorBrush;
            return b == null ? "" : b.Color.ToString();
        }

        /// <summary>
        /// 诊断用：右键菜单三项的文案。
        /// ContextMenu 是**独立弹出层**，资源查找链和主窗口不一样 ——
        /// 主面板的文案全对，不代表它也能解析到语言字典，必须单独量。
        /// </summary>
        public string[] MenuTexts()
        {
            var list = new System.Collections.Generic.List<string>();
            foreach (object it in CtxMenu.Items)
            {
                var mi = it as System.Windows.Controls.MenuItem;
                if (mi != null) list.Add(mi.Header as string ?? "(非字符串)");
            }
            return list.ToArray();
        }

        /// <summary>
        /// 诊断用：右键菜单本体（主题体检要遍历它的文字颜色与底色）。
        /// 正常运行时不会碰。
        /// </summary>
        internal System.Windows.Controls.ContextMenu CtxMenuForProbe { get { return CtxMenu; } }

        public event EventHandler SettingsRequested;
        public event EventHandler HideRequested;
        public event EventHandler ExitRequested;
        public event EventHandler<AppSettings> PositionChanged;

        public OverlayWindow()
        {
            InitializeComponent();

            // 玻璃试验版：只给右键菜单换玻璃皮肤。浮窗本身永远是裸描边字，
            // 这里不碰 RowsHost / OutlineText，几何与探针零回归。
            if (GlassUi.Enabled)
            {
                var glassMenu = TryFindResource("FloatingMenuGlass") as Style;
                if (glassMenu != null) CtxMenu.Style = glassMenu;
            }

            MouseLeftButtonDown += OnCardMouseDown;
            MouseMove += OnCardMouseMove;
            MouseLeftButtonUp += OnCardMouseUp;
            MouseRightButtonUp += OnCardRightClick;

            // 鼠标捕获被系统抢走（弹窗、UAC、切换窗口）时不会再收到 MouseUp，
            // 不把 _dragging 复位就变成「窗口黏在光标上」，只能重启程序。
            LostMouseCapture += OnCardLostCapture;

            _followTimer = new System.Windows.Threading.DispatcherTimer();
            _followTimer.Interval = TimeSpan.FromMilliseconds(200);
            _followTimer.Tick += (s, e) => FollowTick();

            // 宽度在 BuildGroups 里按实测文字算定，这里只需定位
            Loaded += (s, e) => { RefreshWindowSize(); Reposition(); _followTimer.Start(); };
            SizeChanged += (s, e) => Reposition();

            // 跨到 DPI 不同的屏时 WPF 会按新缩放比重排内容。定位本身走物理坐标，
            // 这里只需要在布局完成后把位置再钉一次（拖动中会被 Reposition 自己挡掉）。
            DpiChanged += (s, e) => RefreshForScreen();

            // 窗口关掉就停掉层级守护与跟随轮询：定时器跨窗口存活，句柄失效后再
            // SetWindowPos 只是白费调用，还会让探针的 ReassertCount 继续涨、误导断言。
            Closed += (s, e) =>
            {
                _followTimer.Stop();
                TopmostGuard.Detach();
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyWindowStyle();
        }

        /// <summary>
        /// 浮窗是**工具窗口**（WS_EX_TOOLWINDOW）：不进任务栏、不进 Alt+Tab。
        ///
        /// 1.0.1 我误以为「无法显示在任务栏」是指任务栏里缺按钮，于是把这个样式去掉了 ——
        /// 结果任务栏凭空多出一个 PerfOverlay 图标，点它还会把浮窗拉出来，纯属噪音。
        /// 用户要的是「浮窗能拖到任务栏那块区域上面」，不是「浮窗变成任务栏里的一个程序」。
        /// 这里改回工具窗口，位置问题由 ClampToScreen 单独负责，两者互不相干。
        /// </summary>
        private void ApplyWindowStyle()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int ex = NativeMethods.GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TOOLWINDOW;
            ex &= ~WS_EX_NOACTIVATE;

            // 点击穿透只加 WS_EX_TRANSPARENT：TRANSPARENT 本身已经保证鼠标点不到浮窗，
            // NOACTIVATE 是多余的，而它会让窗口彻底不可激活（连带工具窗口语义更死）。
            if (_settings.ClickThrough) ex |= WS_EX_TRANSPARENT;
            else ex &= ~WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLong(hwnd, GWL_EXSTYLE, ex);

            // 改扩展样式后要让 shell 重新读一遍窗口属性，否则任务栏按钮可能残留不消失
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE
                | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE
                | NativeMethods.SWP_FRAMECHANGED);

            // 全屏应用会把全屏窗口顶到最上层，WPF 的 Topmost 只在下一次 SetWindowPos
            // 之前有效。挂上守护定时器，检测到前台是全屏窗口就把自己重新钉回去。
            TopmostGuard.Attach(hwnd);
        }

        // ==================================================================
        // 配置
        // ==================================================================

        public void ApplySettings(AppSettings s, bool rebuildRows)
        {
            // 档位必须在换配置之前读：OffsetX 按「当前宽度 + 当前偏移」编码，
            // 读的是浮窗此刻的真实位置。放在 _settings = s 之后读，
            // 一旦 s 里的偏移是旧值（面板克隆滞后），档位就会判错。
            // -2 = 启动首次应用（窗口还没加载），不做复位，照常还原保存的位置。
            int mode = -2;
            if (rebuildRows && IsLoaded) mode = CurrentAlignMode();

            _settings = s;
            Opacity = Math.Max(0.3, Math.Min(1.0, s.Opacity));

            if (rebuildRows)
            {
                BuildGroups();
                UpdateLayout();

                // 落在左上/中上/右上三档之一：重建后按新宽度重新贴一次该档。
                // 自定义位置（拖过的）不用动：OffsetX 是「相对右边缘的偏移」，
                // 宽度变了右边缘照样钉在原地，等于「点一下显示项开关就把位置弄丢」那套已经不存在了。
                if (mode >= 0) AlignHorizontal(mode);
            }

            ApplyWindowStyle();
            Reposition();

            // 夹紧后的真实位置要写回偏移，否则旧的越界坐标会一直留在 settings.json 里，
            // 每次启动都得再夹一次。只在窗口已加载时同步：构造期 Left/Top 还是 NaN；
            // 跟随隐藏时窗口停在屏幕外，绝不能拿那个坐标去反算偏移。
            if (IsLoaded && _followMode != FollowMode.Hidden) SyncOffsetFromPosition();
        }

        /// <summary>把窗口此刻的真实位置反算成 OffsetX/OffsetY。不对外通知（避免递归）。</summary>
        private void SyncOffsetFromPosition()
        {
            EncodePositionFromWindow(false);
        }

        /// <summary>拖动结束后把窗口的真实位置记进配置（物理 → 目标屏 DIP 偏移）。</summary>
        private void CommitPositionFromWindow()
        {
            EncodePositionFromWindow(true);
        }

        private void EncodePositionFromWindow(bool notify)
        {
            var r = PhysicalRect();

            // 跟随模式：偏移改为相对目标窗口客户区右上角；跟随隐藏（屏幕外）不写偏移 ——
            // 否则会把屏幕外坐标当成偏移落盘，下次启动浮窗直接飞到天边。
            System.Drawing.Rectangle anchor;
            FollowMode fm = EvaluateAnchor(out anchor);
            if (fm == FollowMode.Hidden) return;
            if (fm == FollowMode.Target)
            {
                double st = WindowScale();
                _settings.OffsetX = (r.Left - (anchor.Right - r.Width)) / st + EdgeRight;
                _settings.OffsetY = (r.Top - anchor.Top) / st - EdgeTop;
                if (_settings.HAlign == -1)
                {
                    double aCenter = (anchor.Left + (double)anchor.Right) / 2.0 / st;
                    double wCenter = (r.Left + r.Width / 2.0) / st;
                    _settings.CenterOffsetX = wCenter - aCenter;
                    _settings.CenterOffsetPending = false;
                }
                if (!notify) return;
                var ht = PositionChanged;
                if (ht != null) ht(this, _settings);
                return;
            }

            var sc = ScreenOfRect(r) ?? ResolveScreen();
            if (sc == null) return;

            // 先记屏幕、再用**这块屏**的缩放比反算偏移 ——
            // 顺序反了就拿旧屏的坐标编码新屏的位置，下次启动直接跳到别处。
            _settings.MonitorId = sc.DeviceName;

            // 一律用**窗口自己的**缩放比做 DIP ↔ 物理换算，不用目标屏的缩放。
            // 浮窗是分层窗口（AllowsTransparency=True），WPF 不会跟随跨屏 DPI：
            // 实测窗口句柄 DPI 已到 192，WPF 仍停在 125% —— 此时 Left/Top/ActualWidth
            // 全部活在 125% 的坐标系里，拿 200% 去除就会把落点算到屏幕外（右边距 119 DIP）。
            // 用 WindowScale() 的好处是不写死：将来换成非分层窗口，它会自己变成屏的缩放。
            double s = WindowScale();
            // 公式里那个 +EdgeRight 不是笔误，是 1.1.0 一直在用的 -EdgeRight 把边距减了两遍：
            // (r.Left - (workRight - w)) / s 得到的是「窗口左边缘离贴右基准的 DIP 距离」，
            // 这个距离本身就等于 OffsetX - EdgeRight，所以回算要 +EdgeRight。
            // 用 -EdgeRight 时每次松手/换屏都会额外左移 2×8 = 16 DIP，表现是「拖完自己跳一下」
            // 且档位从「右上(2)」掉到「自定义(-1)」，下次启动还沿用这个偏移继续往左漂。
            _settings.OffsetX = (r.Left - (sc.WorkingArea.Right - r.Width)) / s + EdgeRight;
            _settings.OffsetY = (r.Top - sc.WorkingArea.Top) / s - EdgeTop;
            if (_settings.HAlign == -1)
            {
                double aCenter = (anchor.Left + (double)anchor.Right) / 2.0 / s;
                double wCenter = (r.Left + r.Width / 2.0) / s;
                _settings.CenterOffsetX = wCenter - aCenter;
                _settings.CenterOffsetPending = false;
            }

            if (!notify) return;
            var h = PositionChanged;
            if (h != null) h(this, _settings);
        }

        private void BuildGroups()
        {
            RowsHost.Children.Clear();
            _groups.Clear();

            bool column = ColumnMode;
            // 形态跟着设置走：横排 = 一整行，竖排 = 每项占一行。
            RowsHost.Orientation = column ? Orientation.Vertical : Orientation.Horizontal;

            // 字号**不做**按屏折算，见 ScaledFontSize 的注释：
            // 分层窗口下 WPF 跨屏不换 DPI，折算只会把字号等比缩小，
            // 表现就是「用按钮切到屏 2 之后特别小」。
            double fs = ScaledFontSize();
            // 标签与数值的间隙：0.34 偏松（"FPS   60" 中间能塞进两个字），先收到 0.22；
            // 换字体后字宽整体变大，0.22 仍显松，v1.1.0 再减半到 0.11。
            double labelGap = Math.Round(fs * 0.11);
            // 组间距：用户量到的「FT 6 和 CPU 1% 之间那条缝」其实是两段叠起来的 ——
            // 数值格子按最宽数字定宽、又左对齐，短数字后面那段**空出来的格子**才是主犯。
            // v1.2.0 把数值改成格内居中（空出来的部分左右对半分），
            // 这段显式间距就只负责「组与组之间真的要有呼吸」这一件事，所以给得很克制。
            double groupGap = Math.Round(fs * 0.18);
            // 竖排的行距：groupGap 是横向呼吸，3 DIP 在纵向只够贴边。
            // 行高约 1.2 字高，行间给到 0.42 字高才分得开，又不至于散成一堆孤立数字。
            double rowGap = Math.Round(fs * 0.42);

            // 颜色与描边：描边关掉时 strokeW=0，宽度和绘制都不再预留外扩空间
            Color textColor = ParseColor(_settings.TextColor);
            Brush valueBrush = new SolidColorBrush(textColor);
            Brush labelBrush = new SolidColorBrush(Color.FromArgb(0xE6, textColor.R, textColor.G, textColor.B));
            Brush outlineBrush = _settings.ShowOutline ? ContrastOutline(textColor) : null;
            double strokeW = ScaledStrokeWidth();

            // 每一项自带「数值宽度模板」：按该项上限定宽，既防抖动，又不会让
            // "144" 在按 100% 定的格子里右端空出一大截、把组间空隙撑得忽大忽小。
            // v1.3 起时间与运行时长也走这张表：时间默认带「时」前缀（可改名），格式时:分:秒。

            // 顺序由用户拖动决定（ItemOrder），缺省即内置顺序；隐藏的项不参与。
            // 每项 = { key, 显示名（浮窗前缀，可自定义）, 数值宽度模板 }。
            var items = new List<string[]>();
            List<string> order = _settings.OrderedKeys();
            for (int k = 0; k < order.Count; k++)
            {
                string key = order[k];
                string ph;
                bool on;
                switch (key)
                {
                    case "fps":  on = _settings.ShowFps;      ph = "888";  break;
                    case "low":  on = _settings.ShowLowFps;   ph = "888";  break;
                    case "ft":   on = _settings.ShowFrameTime; ph = "88.8"; break;
                    case "cpu":  on = _settings.ShowCpu;      ph = "100%"; break;
                    case "mem":  on = _settings.ShowMemory;   ph = "100%"; break;
                    case "vram": on = _settings.ShowVram;     ph = "100%"; break;
                    case "gpu":  on = _settings.ShowGpu;      ph = "100%"; break;
                    case "ct":   on = _settings.ShowCpuTemp;  ph = "100°"; break;
                    case "gt":   on = _settings.ShowGpuTemp;  ph = "100°"; break;
                    // 时间：时:分:秒（v1.3 起统一到秒）；默认带「时」前缀，可像其它项一样改名。
                    case "clock":  on = _settings.ShowClock;  ph = "88:88:88"; break;
                    // 运行时长固定 8 位（时:分:秒，小时可扩成三位）；格子按占位符定宽，
                    // 秒数跳动（59→00）时不会把相邻组挤来挤去。
                    case "uptime": on = _settings.ShowUptime; ph = "88:88:88"; break;
                    default:     on = false; ph = ""; break;
                }
                if (!on) continue;

                // 重命名后标签变长是用户的自由，但不能长到把整行撑爆：
                // 超过 6 字宽就截断加省略号，宽度上限按字号算，不写死 DIP。
                string label = FitLabel(_settings.DisplayName(key), fs, FontWeights.Normal, fs * 6.0);
                items.Add(new[] { key, label, ph });
            }

            // 占位符宽度必须算进格子：N/A 比 "888" 还宽，格子只按数字定宽时它会顶出去，
            // 直接压到下一组的标签上（「显示 N/A 时 fps 和 low 挤在一起」就是这么来的）。
            double placeholderW = Math.Ceiling(TextWidth("N/A", fs, FontWeights.SemiBold));

            // 先算出每项自己的标签宽 / 数值宽（时间与运行时长同样按 "88:88:88" 占位）。
            double[] labelWs = new double[items.Count];
            double[] cellWs = new double[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                labelWs[i] = Math.Ceiling(TextWidth(items[i][1], fs, FontWeights.Normal)) + strokeW;
                cellWs[i] = Math.Max(
                    Math.Ceiling(TextWidth(items[i][2], fs, FontWeights.SemiBold)),
                    placeholderW) + strokeW;
            }

            // 竖排时把格子统一到最宽的那一档：各用各的宽度竖着堆，标签（"FPS" 与 "low(1%)"
            // 差一大截）左边缘不齐，数值的右边缘也跟着歪，整块看着像锯齿。
            // 横排看不出来，竖排一眼就乱。统一后数值列能连成一条直线。
            if (column && items.Count > 0)
            {
                double lw = 0, cw = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    if (labelWs[i] > lw) lw = labelWs[i];
                    if (cellWs[i] > cw) cw = cellWs[i];
                }
                for (int i = 0; i < items.Count; i++)
                {
                    labelWs[i] = lw;
                    cellWs[i] = cw;
                }
            }

            // 全量宽度：用于旧版自定义偏移换算「中心锚点」（旧版无论数值是否缺失都保留分组布局）
            double fullContentW = 0;
            for (int i = 0; i < items.Count; i++)
            {
                double one = labelWs[i] + labelGap + cellWs[i];
                if (column) { if (one > fullContentW) fullContentW = one; }
                else fullContentW += one + (i == items.Count - 1 ? 0 : groupGap);
            }
            _fullContentWidth = 4.0 + fullContentW;     // RowsHost 左右边距 2+2

            for (int i = 0; i < items.Count; i++)
            {
                bool isLast = i == items.Count - 1;
                double gapAfter = isLast ? 0 : (column ? rowGap : groupGap);
                AddGroup(items[i][0], items[i][1], fs, labelWs[i], cellWs[i],
                         labelGap, gapAfter, strokeW,
                         labelBrush, valueBrush, outlineBrush, column);
            }

            // 重建会把文字刷回占位符；手上有最近一次读数就直接回填，避免换屏瞬间闪 N/A。
            if (_lastSnap != null) UpdateMetrics(_lastSnap);
        }

        /// <summary>
        /// 把标签裁到指定宽度内，超出部分用省略号收尾。
        /// 逐字回退而不是按字符数估 —— 中英混排、全角半角宽度差一倍，估算必然偏。
        /// </summary>
        private static string FitLabel(string text, double fs, FontWeight weight, double maxW)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (TextWidth(text, fs, weight) <= maxW) return text;
            string t = text;
            while (t.Length > 1 && TextWidth(t + "…", fs, weight) > maxW)
                t = t.Substring(0, t.Length - 1);
            return t + "…";
        }

        private static double StrokeWidth(double fs)
        {
            return Math.Max(2.0, fs * 0.11);
        }

        /// <summary>解析 "#RRGGBB"；失败回落纯白，不让一个坏配置把文字变透明。</summary>
        private static Color ParseColor(string hex)
        {
            try
            {
                if (!string.IsNullOrEmpty(hex))
                {
                    string h = hex.TrimStart('#');
                    if (h.Length == 6)
                    {
                        return Color.FromRgb(
                            Convert.ToByte(h.Substring(0, 2), 16),
                            Convert.ToByte(h.Substring(2, 2), 16),
                            Convert.ToByte(h.Substring(4, 2), 16));
                    }
                }
            }
            catch (Exception) { }
            return Colors.White;
        }

        /// <summary>
        /// 描边色按文字颜色自动取反：亮字配黑边，暗字配白边。
        /// 这样只需暴露「描边开/关」，不必再让用户选描边颜色。
        /// </summary>
        private static Brush ContrastOutline(Color c)
        {
            double lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
            return lum > 0.5 ? Brushes.Black : Brushes.White;
        }

        /// <summary>用 FormattedText 精确量文字宽度（DIP），与布局系统无关。</summary>
        private static double TextWidth(string text, double fontSize, FontWeight weight)
        {
            try
            {
                var tf = PerfOverlay.Services.UiFonts.Typeface(weight);
                var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture,
                                           FlowDirection.LeftToRight, tf, fontSize, Brushes.Black, 1.0);
                return ft.WidthIncludingTrailingWhitespace;
            }
            catch (Exception)
            {
                return text.Length * fontSize * 0.62;
            }
        }

        private void AddGroup(string key, string label, double fs,
                              double labelW, double valueW, double labelGap, double groupGap,
                              double strokeW, Brush labelBrush, Brush valueBrush, Brush outlineBrush,
                              bool column)
        {
            var root = new StackPanel
            {
                Visibility = Visibility.Collapsed,     // 有值才显示，无值整项隐藏（不再显示 N/A）
                Orientation = Orientation.Horizontal,
                // 间距方向必须跟着排列方向走：横排的间隙在右边，竖排的要换到底边。
                // 只写一边，另一形态就变成「全都挤在一起」。
                Margin = column ? new Thickness(0, 0, 0, groupGap)
                                : new Thickness(0, 0, groupGap, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var lbl = new OutlineText
            {
                Text = label,
                FontSize = fs,
                Fill = labelBrush,
                Outline = outlineBrush,
                OutlineWidth = strokeW,
                TextAlignment = TextAlignment.Left,
                Width = labelW,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, labelGap, 2),
                IsHitTestVisible = false
            };

            var val = new OutlineText
            {
                Text = "",
                FontSize = fs,
                FontWeight = FontWeights.SemiBold,
                Fill = valueBrush,
                Outline = outlineBrush,
                OutlineWidth = strokeW,
                // 数值左对齐时，短值（"60"）后面会空出半个到一个字的格子宽度，
                // 再叠上组间距，就成了一看就嫌大的「组间缝」。改成格内居中：
                // 空出来的部分左右对半分，两侧都不突兀，组与组的节奏也稳定。
                // 竖排不动 —— 那一列要的是左边缘连成直线，居中反而会散。
                TextAlignment = column ? TextAlignment.Left : TextAlignment.Center,
                Width = valueW,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 2),
                IsHitTestVisible = false
            };

            root.Children.Add(lbl);
            root.Children.Add(val);
            RowsHost.Children.Add(root);

            _groups[key] = new GroupUi { Root = root, Label = lbl, Value = val, BaseFill = valueBrush };
        }

        // ==================================================================
        // 刷新
        // ==================================================================

        public void UpdateMetrics(MetricsSnapshot s)
        {
            if (s == null) return;
            _lastSnap = s;
            if (!_settings.AnyMetricVisible()) return;

            if (_settings.ShowCpu)
                Set("cpu", s.CpuOk ? FormatPercent(s.CpuPercent) : null,
                    s.CpuOk ? null : L10n.T("L.TipCpuFail"));

            if (_settings.ShowMemory)
            {
                bool ok = s.MemoryTotal > 0;
                string tip = ok
                    ? L10n.F("L.TipUsedTotal", s.MemoryUsed / 1073741824.0, s.MemoryTotal / 1073741824.0)
                    : L10n.T("L.TipMemFail");
                Set("mem", ok ? FormatPercent(s.MemoryPercent) : null, tip);
            }

            if (_settings.ShowFps)
            {
                if (s.FpsOk)
                    Set("fps", ((int)Math.Round(s.Fps)).ToString(),
                        s.TargetProcess.Length > 0 ? L10n.F("L.TipForeground", s.TargetProcess) : null);
                else
                    Set("fps", null, s.FpsMessage);
            }

            if (_settings.ShowLowFps)
                Set("low", s.FpsOk ? ((int)Math.Round(s.LowFps)).ToString() : null,
                    s.FpsOk ? L10n.T("L.TipLowFps") : s.FpsMessage);

            if (_settings.ShowFrameTime)
            {
                // 值不带单位（跟 FPS 一样裸数字），毫秒数写进悬停提示。
                // 拿不到就显示 -- 而不是 0：0 会被读成「零延迟」。
                Set("ft", s.FrameTimeOk ? FormatFrameTime(s.FrameTimeMs) : null,
                    s.FrameTimeDetail, "--");
            }

            if (_settings.ShowVram)
            {
                if (s.VramOk)
                    Set("vram", FormatPercent(s.VramPercent),
                        L10n.F("L.TipUsedTotal",
                            s.VramUsed / 1073741824.0, s.VramBudget / 1073741824.0));
                else
                    Set("vram", null, L10n.T("L.TipVramNA"));
            }

            if (_settings.ShowClock)
                Set("clock", string.IsNullOrEmpty(s.ClockText) ? null : s.ClockText, null);

            if (_settings.ShowUptime)
                Set("uptime", string.IsNullOrEmpty(s.UptimeText) ? null : s.UptimeText,
                    L10n.T("L.TipUptime"));

            if (_settings.ShowGpu)
                Set("gpu", s.GpuOk ? FormatPercent(s.GpuPercent) : null,
                    s.GpuOk ? s.GpuDetail
                            : (string.IsNullOrEmpty(s.GpuDetail) ? L10n.T("L.TipGpuNA") : s.GpuDetail));

            if (_settings.ShowCpuTemp)
            {
                // CT = CPU 温度；读不到就把原因挂在 tooltip 上，别只留一个哑的 N/A
                Set("ct", s.TempCpuOk ? FormatTemp(s.TempCpuC) : null,
                    s.TempCpuOk ? s.TempCpuDetail
                                : (string.IsNullOrEmpty(s.TempCpuDetail) ? L10n.T("L.TipCpuTempNA") : s.TempCpuDetail),
                    "--");
            }

            if (_settings.ShowGpuTemp)
            {
                Set("gt", s.TempGpuOk ? FormatTemp(s.TempGpuC) : null,
                    s.TempGpuOk ? s.TempGpuDetail
                                : (string.IsNullOrEmpty(s.TempGpuDetail) ? L10n.T("L.TipGpuTempNA") : s.TempGpuDetail),
                    "--");
            }
        }

        private static string FormatTemp(double celsius)
        {
            return ((int)Math.Round(celsius)).ToString() + "°";
        }

        /// <summary>
        /// 帧时：100 ms 以下保留一位小数。6.9 与 7.4 在 144Hz 上是「差一帧 vs 差半帧」，
        /// 取整会把它们显示成同一个数；100 ms 以上一位小数没有意义。
        /// </summary>
        private static string FormatFrameTime(double ms)
        {
            return ms < 100 ? ms.ToString("0.0") : ((int)Math.Round(ms)).ToString();
        }

        private static string FormatPercent(double v)
        {
            return ((int)Math.Round(v)).ToString() + "%";
        }

        /// <summary>
        /// 是否越过内置阈值。只认带数字的显示值：
        /// 温度 ≥80℃、显存/内存 ≥90%。
        ///
        /// FPS 与帧时**故意不设阈值** —— 锁 30/40 帧的游戏会让红字常亮，
        /// 常亮等于没有警示作用，还让人以为程序坏了。
        /// </summary>
        private static bool IsHot(string key, string text)
        {
            double v;
            if (!TryParseLeadingNumber(text, out v)) return false;

            switch (key)
            {
                case "ct":
                case "gt":
                    return v >= ThresholdTempC;
                case "mem":
                case "vram":
                    return v >= ThresholdPercent;
                default:
                    return false;
            }
        }

        /// <summary>从 "82°" / "93%" 这类显示值里取出开头那段数字；取不到返回 false。</summary>
        private static bool TryParseLeadingNumber(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;

            int end = 0;
            while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.')) end++;
            if (end == 0) return false;

            return double.TryParse(text.Substring(0, end),
                                   System.Globalization.NumberStyles.Float,
                                   System.Globalization.CultureInfo.InvariantCulture,
                                   out value);
        }

        private void Set(string key, string text, string tooltip)
        {
            Set(key, text, tooltip, "N/A");
        }

        /// <summary>
        /// 数值缺失（text 为空 / null）时整项隐藏（标签 + 数值一起折叠），不再显示 N/A 或 --；
        /// 恢复有数时自动重新显示，窗口宽度随内容自适应（SizeChanged 会重新贴边）。
        /// </summary>
        private void Set(string key, string text, string tooltip, string placeholder)
        {
            GroupUi g;
            if (!_groups.TryGetValue(key, out g)) return;

            bool hasValue = !string.IsNullOrEmpty(text);
            Visibility wantVis = hasValue ? Visibility.Visible : Visibility.Collapsed;
            if (g.Root.Visibility != wantVis) g.Root.Visibility = wantVis;

            string show = hasValue ? text : "";
            // 先判等再赋值：值没变不触发依赖属性变更通知
            bool changed = g.Value.Text != show;
            if (changed) g.Value.Text = show;

            if (Math.Abs(g.Value.Opacity - 1.0) > 0.001) g.Value.Opacity = 1.0;

            // 阈值变色：只有真读到值才判，读不到时不能误报成「温度超标」。
            Brush want = (hasValue && IsHot(key, text)) ? HotBrush : g.BaseFill;
            if (!ReferenceEquals(g.Value.Fill, want)) g.Value.Fill = want;

            // 显示值没变就不用管 tooltip（它同源，晚一拍更新无感）
            if (!changed) return;
            var curTip = g.Value.ToolTip as string;
            bool tipEmpty = string.IsNullOrEmpty(tooltip);
            if (tipEmpty ? curTip == null : string.Equals(curTip, tooltip, StringComparison.Ordinal)) return;
            g.Value.ToolTip = tipEmpty ? null : tooltip;
        }

        // ==================================================================
        // 定位：贴主屏右上角
        // ==================================================================

        public void Reposition()
        {
            // 拖动中一律不动：那段时间窗口位置由「光标物理坐标」驱动，
            // 任何一次重排（跨屏换 DPI 会触发 SizeChanged）都会拿还没更新的
            // OffsetX 把它弹回旧位置 —— 这正是「拖到第二块屏会抖/会失败」的根因。
            if (_dragging) return;

            // 先判定定位模式：Target=目标窗口客户区，Screen=屏幕工作区，Hidden=移到屏幕外。
            System.Drawing.Rectangle anchor;
            FollowMode mode = EvaluateAnchor(out anchor);
            _followMode = mode;
            _followAnchor = anchor;

            if (mode == FollowMode.Hidden)
            {
                ParkOffscreen();
                return;
            }

            // 一律用**窗口自己的**缩放比做 DIP ↔ 物理换算，不用目标屏的缩放。
            // 浮窗是分层窗口（AllowsTransparency=True），WPF 不会跟随跨屏 DPI：
            // 实测窗口句柄 DPI 已到 192，WPF 仍停在 125% —— 此时 Left/Top/ActualWidth
            // 全部活在 125% 的坐标系里，拿 200% 去除就会把落点算到屏幕外（右边距 119 DIP）。
            // 用 WindowScale() 的好处是不写死：将来换成非分层窗口，它会自己变成屏的缩放。
            double s = WindowScale();
            double w = CurrentWidth();
            double h = WindowHeight();
            int halign = _settings.HAlign;

            if (mode == FollowMode.Target)
            {
                // 目标窗口客户区：位置三档 / 自定义中心都相对客户区计算，并夹紧在客户区内
                double aLeft = anchor.Left / s;
                double aTop = anchor.Top / s;
                double aRight = anchor.Right / s;
                double aBottom = anchor.Bottom / s;
                double left = HorizontalLeftFor(halign, aLeft, aRight, w, anchor, s);
                double top = aTop + EdgeTop + _settings.OffsetY;
                if (left < aLeft) left = aLeft;
                if (left > aRight - w) left = aRight - w;
                if (top < aTop) top = aTop;
                if (top > aBottom - h) top = aBottom - h;
                SetPositionPhysical(left * s, top * s);
                return;
            }

            // Screen：原有逻辑（选定屏幕的工作区，夹紧按整块屏）
            var sc = ResolveScreen();
            if (sc == null) return;

            // 目标屏自己的 DIP 空间：工作区与窗口宽度用同一个缩放比换算，
            // 换屏时基准跟着这块屏走，不会出现「按主屏 125% 算出来的位置落在 100% 屏上」。
            double workTop = sc.WorkingArea.Top / s;
            double workLeft = sc.WorkingArea.Left / s;
            double workRight = sc.WorkingArea.Right / s;

            // 边界夹紧按整块屏幕算 —— 用户往上拖到任务栏/屏幕底是合法操作。
            double left2 = HorizontalLeftFor(halign, workLeft, workRight, w, anchor, s);
            double top2 = workTop + EdgeTop + _settings.OffsetY;

            ClampToScreen(ref left2, ref top2, w, h,
                sc.Bounds.Left / s, sc.Bounds.Top / s, sc.Bounds.Right / s, sc.Bounds.Bottom / s);

            SetPositionPhysical(left2 * s, top2 * s);
        }

        /// <summary>
        /// 按横向定位档位算左边界（DIP）：
        ///   0 左上贴左 / 1 中上始终居中 / 2 右上贴右 —— 每次按锚点当前宽度重算，
        ///   所以字段隐藏导致宽度变化时中心档仍居中、左右档仍贴边；
        ///   -1 自定义：按保存的中心偏移保持窗口整体水平中心不动（宽度增减左右对称）。
        /// </summary>
        private double HorizontalLeftFor(int halign, double anchorLeft, double anchorRight, double w,
                                         System.Drawing.Rectangle anchorPhysical, double s)
        {
            if (halign == 0) return anchorLeft + EdgeRight;
            if (halign == 1) return anchorLeft + ((anchorRight - anchorLeft) - w) / 2.0;
            if (halign == 2) return anchorRight - w - EdgeRight;

            // -1 自定义：先把旧配置的 OffsetX 换算成中心锚点（只做一次）
            if (_settings.CenterOffsetPending)
            {
                double fullW = _fullContentWidth > 0 ? _fullContentWidth : w;
                double anchorCenterOld = anchorRight;
                double fullLeft = anchorCenterOld - fullW - EdgeRight + _settings.OffsetX;
                double anchorCenter = (anchorLeft + anchorRight) / 2.0;
                _settings.CenterOffsetX = (fullLeft + fullW / 2.0) - anchorCenter;
                _settings.CenterOffsetPending = false;
            }
            double center = (anchorLeft + anchorRight) / 2.0 + _settings.CenterOffsetX;
            return center - w / 2.0;
        }

        /// <summary>
        /// 评估当前定位模式与锚点（物理像素）：
        ///   Target → 目标窗口客户区；Screen → 选定屏工作区；Hidden → 空（停到屏幕外）。
        /// 判定规则在 FollowTarget.Decide（纯逻辑，自检用真值表钉死）；这里只负责采数据：
        /// 快照里的采集目标 PID / 就绪标记、前台窗口 PID、目标窗口客户区、浮窗物理尺寸。
        /// </summary>
        private FollowMode EvaluateAnchor(out System.Drawing.Rectangle anchor)
        {
            anchor = System.Drawing.Rectangle.Empty;

            // 进程白名单：当前程序不在名单内 → 不显示（停到屏幕外），与是否跟随无关。
            MetricsSnapshot snap = _lastSnap;
            if (snap != null && !snap.WhitelistAllowed) return FollowMode.Hidden;

            if (_settings == null) return FollowMode.Screen;

            bool ready = false;
            int targetPid = 0;
            if (snap != null)
            {
                ready = snap.FollowCaptureReady;
                targetPid = snap.TargetPid;
            }
            int selfPid = TargetWindowProbe.SelfPid;

            int fgPid = 0;
            bool windowFound = false, minimized = false;
            int tw = 0, th = 0;
            System.Drawing.Rectangle client = System.Drawing.Rectangle.Empty;

            if (_settings.FollowTargetWindow && ready && targetPid > 0)
            {
                IntPtr fg = TargetWindowProbe.GetForeground(out fgPid);
                IntPtr hwnd = IntPtr.Zero;
                if (fgPid == targetPid) hwnd = fg;                                              // 目标就在前台
                else if (fgPid == selfPid) hwnd = TargetWindowProbe.FindMainWindow(targetPid);  // 本程序窗口在前台：按 PID 找回目标
                if (hwnd != IntPtr.Zero)
                {
                    windowFound = true;
                    minimized = TargetWindowProbe.IsMinimized(hwnd);
                    if (!minimized && TargetWindowProbe.TryGetClientRect(hwnd, out client))
                    {
                        tw = client.Width;
                        th = client.Height;
                    }
                }
            }

            double s = WindowScale();
            int ow = (int)Math.Ceiling(CurrentWidth() * s);
            int oh = (int)Math.Ceiling(WindowHeight() * s);

            FollowMode mode = FollowTarget.Decide(
                _settings.FollowTargetWindow, ready, targetPid,
                fgPid, selfPid, windowFound, minimized, tw, th, ow, oh);

            if (mode == FollowMode.Target)
            {
                anchor = client;
                return mode;
            }
            if (mode == FollowMode.Hidden) return mode;

            // Screen：锚点 = 选定屏幕的工作区
            var sc = ResolveScreen();
            if (sc != null) anchor = sc.WorkingArea;
            return FollowMode.Screen;
        }

        /// <summary>立即按当前状态刷新跟随模式与锚点（拖动开始时用它把基准钉在当前目标上）。</summary>
        private void RefreshFollowState()
        {
            System.Drawing.Rectangle a;
            _followMode = EvaluateAnchor(out a);
            _followAnchor = a;
        }

        /// <summary>
        /// 跟随轮询：前台切换、目标窗口移动/缩放、最小化都靠它跟上（200ms）。
        /// 只有「模式 / 锚点」真的变了才重定位，窗口静止时不碰 SetWindowPos。
        /// </summary>
        private void FollowTick()
        {
            if (!IsLoaded || _dragging || !IsVisible) return;

            MetricsSnapshot snap = _lastSnap;

            // 白名单：不放行时浮窗应隐藏（与跟随开关无关）—— 已隐藏就不动，否则重定位一次。
            bool whiteOk = snap == null || snap.WhitelistAllowed;
            if (!whiteOk)
            {
                if (_followMode != FollowMode.Hidden) Reposition();
                return;
            }

            if (_settings == null || !_settings.FollowTargetWindow)
            {
                if (_followMode != FollowMode.Screen) Reposition();
                return;
            }
            // 没有采集目标且已经在屏幕定位：不用每 200ms 再枚举屏幕（未提权/未开帧数时就是这条路径）。
            bool ready = snap != null && snap.FollowCaptureReady && snap.TargetPid > 0;
            if (!ready && _followMode == FollowMode.Screen) return;

            System.Drawing.Rectangle anchor;
            FollowMode mode = EvaluateAnchor(out anchor);
            if (mode != _followMode
                || (mode != FollowMode.Hidden && anchor != _followAnchor))
                Reposition();
        }

        /// <summary>
        /// 跟随隐藏：把浮窗停到整个虚拟桌面之外（所有屏的左侧外 64 像素）。
        /// 不调 Window.Hide() —— 显隐状态机由 App 的 OverlayVisible 单独管，这里只挪位置，
        /// 避免「跟随隐藏」和用户的「隐藏浮窗 / 显示浮窗 / 托盘互斥」互相打架。
        /// </summary>
        private void ParkOffscreen()
        {
            try
            {
                var v = System.Windows.Forms.SystemInformation.VirtualScreen;
                double s = WindowScale();
                int px = (int)Math.Round(v.Left - CurrentWidth() * s - 64);
                int py = v.Top;
                var cur = PhysicalRect();
                if (cur.Left == px && cur.Top == py) return;   // 已经停好，不重复 SetWindowPos
                SetPositionPhysical(px, py);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 按内容重定窗口尺寸。
        ///
        /// 坑：窗口句柄还没建时 WPF 会把「默认非客户区」算进 SizeToContent 的测量里
        /// （实测多出 11~15 DIP），之后内容变矮它又不会收回来 —— 表现是文字在一行浮窗里
        /// 上下各留一条缝、上边距量出来总是差 1~8 DIP。把 Width/Height 置空再排一次，
        /// 让它按真实内容重新定尺寸。
        /// </summary>
        private void RefreshWindowSize()
        {
            Width = double.NaN;
            Height = double.NaN;
            InvalidateMeasure();
            UpdateLayout();
        }

        /// <summary>窗口宽度：布局没跑完时依次退回 Width / DesiredSize。</summary>
        private double CurrentWidth()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            if (double.IsNaN(w) || w <= 0) w = DesiredSize.Width;
            if (double.IsNaN(w) || w <= 0) w = 200;
            return w;
        }

        /// <summary>窗口高度：布局没跑完时依次退回 Height / DesiredSize。</summary>
        private double WindowHeight()
        {
            double h = ActualHeight > 0 ? ActualHeight : Height;
            if (double.IsNaN(h) || h <= 0) h = DesiredSize.Height;
            if (double.IsNaN(h) || h <= 0) h = 40;
            return h;
        }

        // ==================================================================
        // 物理像素：多屏定位的唯一真相
        //
        // 为什么不用 WPF 的 Left/Top 当基准：它们是「按窗口当前所在屏的缩放比
        // 折算出来的 DIP」，窗口一换屏，同一对数字代表的物理位置就变了。
        // 混合 DPI 下这就是「拖到副屏会抖、会跳、会变大」的来源。
        // 这里改成：位置全部以物理像素读写，DIP 只出现在配置里的偏移量那一层
        // （偏移量按**目标屏**的缩放比折算，所以换屏后仍是同一个像素距离）。
        // ==================================================================

        /// <summary>窗口此刻的物理像素矩形。句柄还没建时按当前 DIP 折算。</summary>
        internal System.Drawing.Rectangle PhysicalRect()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.RECT r;
            if (hwnd != IntPtr.Zero && NativeMethods.GetWindowRect(hwnd, out r))
                return System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);

            double s = WindowScale();
            double left = double.IsNaN(Left) ? 0 : Left;
            double top = double.IsNaN(Top) ? 0 : Top;
            return new System.Drawing.Rectangle(
                (int)Math.Round(left * s), (int)Math.Round(top * s),
                (int)Math.Round(CurrentWidth() * s), (int)Math.Round(WindowHeight() * s));
        }

        /// <summary>窗口当前 DPI 缩放（WPF 视角）。只在拿不到目标屏 DPI 时兜底。</summary>
        private double WindowScale()
        {
            try
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                return dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            }
            catch (Exception) { return 1.0; }
        }

        /// <summary>
        /// 某块屏的缩放比（物理 / DIP）。用 GetDpiForMonitor 而不是窗口的 DPI：
        /// 刚把窗口挪过去、还没收到 WM_DPICHANGED 时，窗口的 DPI 还是旧屏的。
        /// </summary>
        private static double ScaleOfScreen(System.Windows.Forms.Screen sc, double fallback)
        {
            if (sc == null) return fallback;
            try
            {
                var pt = new NativeMethods.POINT
                {
                    X = sc.Bounds.Left + sc.Bounds.Width / 2,
                    Y = sc.Bounds.Top + sc.Bounds.Height / 2
                };
                var hmon = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
                uint dx, dy;
                if (hmon != IntPtr.Zero
                    && NativeMethods.GetDpiForMonitor(hmon, NativeMethods.MDT_EFFECTIVE_DPI, out dx, out dy) == 0
                    && dx > 0)
                {
                    return dx / 96.0;
                }
            }
            catch (Exception) { }
            return fallback;
        }

        private double ScreenScale(System.Windows.Forms.Screen sc)
        {
            return ScaleOfScreen(sc, WindowScale());
        }

        /// <summary>
        /// 实际使用的字号。
        ///
        /// 这里**不做**按屏折算。曾经试过「主屏缩放 / 当前屏缩放」把字号折回去，
        /// 但浮窗是分层窗口，WPF 跨屏根本不换 DPI，折算就变成了纯缩小：
        /// 切到 200% 的屏上字号掉到 0.625 倍，用户看到的就是「切过去特别小」。
        /// 现在保持基准字号，物理尺寸由 WPF 的 125% 渲染决定，
        /// 两块屏的物理尺寸自然一致（实测都是 584 物理宽）。
        /// </summary>
        private double ScaledFontSize()
        {
            return _settings.FontSizeMain;
        }

        /// <summary>实际使用的描边宽度（与字号同一个基准）。</summary>
        private double ScaledStrokeWidth()
        {
            return _settings.ShowOutline ? StrokeWidth(_settings.FontSizeMain) : 0;
        }

        /// <summary>
        /// 屏幕或缩放比变了之后重排一次：字号折算值变了，宽度、行高、组间距都要跟着换。
        /// 重建后立刻回填最近一次读数，别让用户看到一瞬间的 N/A。
        /// </summary>
        public void RefreshForScreen()
        {
            BuildGroups();
            UpdateLayout();
            Reposition();
        }

        /// <summary>
        /// 把消息泵跑空。</summary>
        /// <remarks>
        /// 跨屏时 WM_DPICHANGED 是排队投递的：SetWindowPos 返回那一刻 WPF 的 DpiScale 还是旧值。
        /// 不泵就立刻重建，等于又按旧 DPI 算了一遍 —— 这正是「切到屏 2 变小」的成因。
        /// </remarks>
        private static void DrainDispatcher(int rounds)
        {
            for (int i = 0; i < rounds; i++)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
        }

        /// <summary>按物理像素摆窗口（尺寸交给 WPF 的 SizeToContent）。</summary>
        private void SetPositionPhysical(double x, double y)
        {
            int px = (int)Math.Round(x);
            int py = (int)Math.Round(y);

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, px, py, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER
                    | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
                return;
            }

            // 句柄未建（构造期）：只能退回 WPF 坐标，等 Loaded 后重新落一次
            double s = WindowScale();
            Left = px / s;
            Top = py / s;
        }

        /// <summary>窗口矩形落在哪块屏上（按交集面积最大算，物理像素）。</summary>
        private static System.Windows.Forms.Screen ScreenOfRect(System.Drawing.Rectangle rect)
        {
            try
            {
                System.Windows.Forms.Screen best = null;
                long bestArea = -1;
                foreach (var sc in System.Windows.Forms.Screen.AllScreens)
                {
                    var r = System.Drawing.Rectangle.Intersect(rect, sc.Bounds);
                    long area = (long)r.Width * r.Height;
                    if (area > bestArea) { bestArea = area; best = sc; }
                }
                if (best != null) return best;
                return System.Windows.Forms.Screen.PrimaryScreen;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 把窗口矩形夹进**整块屏幕**（不是工作区）。
        ///
        /// 1.0.1 在这里犯了个方向性错误：把纵向夹到 <c>workBottom - h</c>，也就是工作区底边
        /// 往上收一整个窗口高度。而工作区底边 = 任务栏顶边，所以浮窗永远进不了任务栏那一块，
        /// 表现就是「拖到任务栏就停住 / 拖不上去」。这是把用户的诉求做反了 ——
        /// 用户要的恰恰是能贴到屏幕最底部、压在任务栏上（右下角那块常年空着，最适合放浮窗）。
        ///
        /// 现在基线换成 <c>Screen.Bounds</c>（含任务栏），只保证**至少留 VisibleGrip 能抓住**：
        /// - 纵向：可以一路拖到屏幕底，最多让窗口底部超出屏幕，但顶部必须留 24 DIP 在屏内；
        /// - 横向：留 40 DIP 在屏内，避免拖出屏幕后彻底找不回来。
        ///
        /// 压在任务栏之上这件事不归几何管 —— 那是 Z 序问题，由 TopmostGuard 负责。
        /// 位置放开但层级压不上去，视觉上仍然是"被任务栏盖住"，两件事必须一起修。
        /// </summary>
        private const double VisibleGrip = 24;

        /// <summary>拖动夹紧留给屏幕内的最小可见量（物理像素）。</summary>
        private const int KeepVisiblePx = 40;

        private static void ClampToScreen(ref double left, ref double top,
            double w, double h, double screenLeft, double screenTop, double screenRight, double screenBottom)
        {
            if (left < screenLeft - (w - 40)) left = screenLeft - (w - 40);
            if (left > screenRight - 40) left = screenRight - 40;

            if (top < screenTop) top = screenTop;

            // 允许底部越出屏幕（贴着屏幕最底时必然发生），但顶部别走丢
            double maxTop = screenBottom - VisibleGrip;
            if (maxTop < screenTop) maxTop = screenTop;
            if (top > maxTop) top = maxTop;
        }

        /// <summary>
        /// 把浮窗横向贴到 0=左上 / 1=中上 / 2=右上。纵向一律回到顶部。
        /// 位置仍以 OffsetX 表达，「拖动」那条路径不用改。
        /// 宽度取**物理矩形**反算：跨屏换缩放比后 ActualWidth 与真实像素宽可能差一帧，
        /// 用错了这一档就会偏出几像素。
        /// </summary>
        public void AlignHorizontal(int mode)
        {
            // 基准随跟随模式走：Target = 目标窗口客户区，Screen = 选定屏工作区。
            System.Drawing.Rectangle anchor;
            FollowMode fm = EvaluateAnchor(out anchor);
            if (fm == FollowMode.Hidden || anchor.Width <= 0 || anchor.Height <= 0) return;

            // 一律用**窗口自己的**缩放比做 DIP ↔ 物理换算，不用目标屏的缩放。
            // 浮窗是分层窗口（AllowsTransparency=True），WPF 不会跟随跨屏 DPI：
            // 实测窗口句柄 DPI 已到 192，WPF 仍停在 125% —— 此时 Left/Top/ActualWidth
            // 全部活在 125% 的坐标系里，拿 200% 去除就会把落点算到屏幕外（右边距 119 DIP）。
            // 用 WindowScale() 的好处是不写死：将来换成非分层窗口，它会自己变成屏的缩放。
            double s = WindowScale();
            var r = PhysicalRect();
            double w = r.Width / s;

            double workLeft = anchor.Left / s;
            double workRight = anchor.Right / s;

            double baseLeft = workRight - w - EdgeRight;
            double target;
            if (mode == 0) target = workLeft + EdgeRight;
            else if (mode == 1) target = workLeft + (workRight - workLeft - w) / 2.0;
            else target = baseLeft;

            _settings.OffsetX = target - baseLeft;
            _settings.OffsetY = 0;
            _settings.HAlign = mode < 0 || mode > 2 ? -1 : mode;
            _settings.CenterOffsetPending = false;
            Reposition();
        }

        /// <summary>当前落在哪一档（0/1/2）；拖到别处就是 -1。容差 3 DIP。</summary>
        public int CurrentAlignMode()
        {
            if (_settings == null) return -1;
            int h = _settings.HAlign;
            return (h >= 0 && h <= 2) ? h : -1;
        }

        /// <summary>诊断用：当前 DPI 缩放（窗口所在屏）。</summary>
        public double GetDpiScale()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            return dpi.DpiScaleX;
        }

        /// <summary>窗口右边缘到工作区右边缘的距离（DIP，按目标屏缩放比折算），正常应等于 EdgeRight。</summary>
        public double RightMargin
        {
            get
            {
                var sc = ResolveScreen();
                if (sc == null) return double.NaN;
                // 一律用**窗口自己的**缩放比做 DIP ↔ 物理换算，不用目标屏的缩放。
            // 浮窗是分层窗口（AllowsTransparency=True），WPF 不会跟随跨屏 DPI：
            // 实测窗口句柄 DPI 已到 192，WPF 仍停在 125% —— 此时 Left/Top/ActualWidth
            // 全部活在 125% 的坐标系里，拿 200% 去除就会把落点算到屏幕外（右边距 119 DIP）。
            // 用 WindowScale() 的好处是不写死：将来换成非分层窗口，它会自己变成屏的缩放。
            double s = WindowScale();
                var r = PhysicalRect();
                return (sc.WorkingArea.Right - r.Right) / s;
            }
        }

        /// <summary>窗口上边缘到工作区上边缘的距离（DIP），正常应等于 EdgeTop。</summary>
        public double TopMargin
        {
            get
            {
                var sc = ResolveScreen();
                if (sc == null) return double.NaN;
                // 一律用**窗口自己的**缩放比做 DIP ↔ 物理换算，不用目标屏的缩放。
            // 浮窗是分层窗口（AllowsTransparency=True），WPF 不会跟随跨屏 DPI：
            // 实测窗口句柄 DPI 已到 192，WPF 仍停在 125% —— 此时 Left/Top/ActualWidth
            // 全部活在 125% 的坐标系里，拿 200% 去除就会把落点算到屏幕外（右边距 119 DIP）。
            // 用 WindowScale() 的好处是不写死：将来换成非分层窗口，它会自己变成屏的缩放。
            double s = WindowScale();
                return (PhysicalRect().Top - sc.WorkingArea.Top) / s;
            }
        }

        /// <summary>诊断用：目标屏的工作区与窗口实际矩形（DIP，按该屏缩放比折算）。</summary>
        public string GetWorkAreaText()
        {
            var sc = ResolveScreen();
            if (sc == null) return "无屏幕信息";

            // 一律用**窗口自己的**缩放比做 DIP ↔ 物理换算，不用目标屏的缩放。
            // 浮窗是分层窗口（AllowsTransparency=True），WPF 不会跟随跨屏 DPI：
            // 实测窗口句柄 DPI 已到 192，WPF 仍停在 125% —— 此时 Left/Top/ActualWidth
            // 全部活在 125% 的坐标系里，拿 200% 去除就会把落点算到屏幕外（右边距 119 DIP）。
            // 用 WindowScale() 的好处是不写死：将来换成非分层窗口，它会自己变成屏的缩放。
            double s = WindowScale();
            var r = PhysicalRect();
            return string.Format(
                "L={0:0.0} T={1:0.0} R={2:0.0} B={3:0.0} DPI={4:0.00}  |  Left={5:0.0} Top={6:0.0} Width={7:0.0} 右边距={8:0.0}",
                sc.WorkingArea.Left / s, sc.WorkingArea.Top / s,
                sc.WorkingArea.Right / s, sc.WorkingArea.Bottom / s, s,
                r.Left / s, r.Top / s, r.Width / s, (sc.WorkingArea.Right - r.Right) / s);
        }

        /// <summary>
        /// 浮窗该落在哪块屏：优先配置里记住的设备名，找不到（拔了/换了接口）就回落主屏。
        /// 返回 null 表示连屏幕枚举都失败了。
        /// </summary>
        private System.Windows.Forms.Screen ResolveScreen()
        {
            try
            {
                string want = _settings.MonitorId;
                if (!string.IsNullOrEmpty(want))
                {
                    foreach (var sc in System.Windows.Forms.Screen.AllScreens)
                    {
                        if (string.Equals(sc.DeviceName, want, StringComparison.OrdinalIgnoreCase))
                            return sc;
                    }
                }
                return System.Windows.Forms.Screen.PrimaryScreen;
            }
            catch (Exception) { return null; }
        }

        // ---- 显示器列表 / 切换（面板上那枚「1|2」小按钮走这里）----

        /// <summary>诊断用：屏幕数量。</summary>
        public int ScreenCount
        {
            get
            {
                try { return System.Windows.Forms.Screen.AllScreens.Length; }
                catch (Exception) { return 1; }
            }
        }

        /// <summary>诊断用：当前浮窗停在第几块屏（0 基）。</summary>
        public int CurrentScreenIndex
        {
            get
            {
                try
                {
                    var sc = ResolveScreen();
                    if (sc == null) return 0;
                    var all = System.Windows.Forms.Screen.AllScreens;
                    for (int i = 0; i < all.Length; i++)
                        if (string.Equals(all[i].DeviceName, sc.DeviceName, StringComparison.OrdinalIgnoreCase))
                            return i;
                }
                catch (Exception) { }
                return 0;
            }
        }

        /// <summary>
        /// 把浮窗搬到第 N 块屏（0 基）。位置策略：
        /// - 当前落在左上/中上/右上某一档 → 在新屏上还是那一档（用户选的是「档位」，不是坐标）；
        /// - 当前是拖出来的自定义位置 → 原样带过去，越界时由 Reposition 夹紧。
        /// 采集目标不受影响：日志仍然盯前台应用，换屏只挪窗口。
        /// </summary>
        public void MoveToScreen(int index)
        {
            System.Windows.Forms.Screen target = null;
            try
            {
                var all = System.Windows.Forms.Screen.AllScreens;
                if (all.Length == 0) return;
                if (index < 0) index = 0;
                if (index >= all.Length) index = all.Length - 1;
                target = all[index];
            }
            catch (Exception) { return; }
            if (target == null) return;

            int mode = CurrentAlignMode();          // 先量档位，再换 MonitorId
            _settings.MonitorId = target.DeviceName;

            // 顺序是这里最容易错的地方：
            // 先在**旧 DPI** 下重建，等于按旧缩放算字号，搬到 200% 的屏上物理尺寸只剩 0.63 倍
            // （用户看到的就是「切到屏 2 特别小」）。必须先把窗口真的挪到目标屏，
            // 让系统按跨屏路径发 WM_DPICHANGED，等 WPF 把 DpiScale 换过来之后再重建。
            var wa = target.WorkingArea;
            SetPositionPhysical(wa.Left + 40, wa.Top + 40);
            DrainDispatcher(3);

            RefreshForScreen();
            DrainDispatcher(2);

            if (mode >= 0) AlignHorizontal(mode);
            else
            {
                // 自定义位置：把「离右边缘多少」原样搬过去，纵向归零（新屏顶边对不齐旧屏时更安全）
                _settings.OffsetY = 0;
                Reposition();
            }
            DrainDispatcher(2);
            CommitPositionFromWindow();
        }

        /// <summary>面板上那排「1|2|3」用的屏幕清单（设备名，顺序与 AllScreens 一致）。</summary>
        public string[] ScreenNames()
        {
            var list = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var sc in System.Windows.Forms.Screen.AllScreens)
                    list.Add(sc.DeviceName);
            }
            catch (Exception) { }
            return list.ToArray();
        }

        /// <summary>
        /// 诊断用：按物理像素平移窗口，并走完「松手」时的记账流程 —— 等价于拖了一次。
        /// 拖拽本身要真鼠标，探针没法抓；但「跨屏之后位置记对没记对」可以这样验。
        /// </summary>
        public void DebugDragBy(int dx, int dy)
        {
            var r = PhysicalRect();
            int x = r.Left + dx, y = r.Top + dy;
            ClampPhysical(ref x, ref y, r.Width, r.Height);
            SetPositionPhysical(x, y);
            CommitPositionFromWindow();
        }

        /// <summary>诊断用：窗口的物理矩形（left,top,w,h）。</summary>
        public string PhysicalRectText()
        {
            var r = PhysicalRect();
            return string.Format("{0},{1} {2}x{3}", r.Left, r.Top, r.Width, r.Height);
        }

        /// <summary>诊断用：全部屏幕的「设备名 / 主屏 / 物理矩形 / 缩放比」。</summary>
        public string[] ScreenInfos()
        {
            var list = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var sc in System.Windows.Forms.Screen.AllScreens)
                {
                    double s = ScaleOfScreen(sc, WindowScale());
                    list.Add(string.Format("{0} primary={1} bounds={2} work={3} dpi={4:0.00}",
                        sc.DeviceName, sc.Primary, sc.Bounds, sc.WorkingArea, s));
                }
            }
            catch (Exception) { }
            return list.ToArray();
        }

        /// <summary>
        /// 全部显示器拼成的虚拟桌面（**物理像素**，含任务栏）。拖动时用它当边界：
        /// 单块屏当边界会让窗口在跨屏那一刻「跳」一下。
        /// 这里不做 DIP 换算 —— 混合 DPI 下虚拟桌面根本没有统一的 DIP 尺寸。
        /// </summary>
        private System.Drawing.Rectangle VirtualScreenPhysical()
        {
            try { return System.Windows.Forms.SystemInformation.VirtualScreen; }
            catch (Exception) { }
            var r = PhysicalRect();
            return new System.Drawing.Rectangle(r.Left - 4000, r.Top - 4000, r.Width + 8000, r.Height + 8000);
        }

        // ==================================================================
        // 交互
        // ==================================================================

        private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                var h = SettingsRequested;
                if (h != null) h(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            if (_settings.LockPosition || _settings.ClickThrough) return;

            // 拖动期间 timer 被 _dragging 挡住不重定位，先把当前基准（目标客户区 / 虚拟屏）钉住，
            // OnCardMouseMove 用它夹紧：跟随模式下浮窗不能拖出目标窗口。
            RefreshFollowState();

            _dragging = true;
            // 抓「光标物理坐标 + 窗口物理矩形」当锚点：整段拖动只在物理像素里做加法，
            // 不碰 DIP，也就不存在「按哪块屏的缩放比换算」这个问题。
            NativeMethods.POINT pt;
            if (NativeMethods.GetCursorPos(out pt)) _dragCursor = pt;
            _dragRect = PhysicalRect();
            CaptureMouse();
            e.Handled = true;
        }

        private void OnCardMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;

            NativeMethods.POINT cur;
            if (!NativeMethods.GetCursorPos(out cur)) return;

            int dx = cur.X - _dragCursor.X;
            int dy = cur.Y - _dragCursor.Y;
            if (dx == 0 && dy == 0) return;

            // 起点 + 总位移（不是逐帧累加）：逐帧累加在跨屏换 DPI 那一帧会吃到
            // 一次错误的缩放比，误差会一直留着，表现就是「越拖越偏」。
            int x = _dragRect.Left + dx;
            int y = _dragRect.Top + dy;

            // 尺寸用**当前**真实像素尺寸：跨屏后 WPF 会按新 DPI 重排内容，
            // 沿用拖动开始时的尺寸去夹紧，会把窗口卡在离边缘很远的地方。
            var now = PhysicalRect();
            if (_followMode == FollowMode.Target && _followAnchor.Width > 0)
                ClampToRect(ref x, ref y, now.Width, now.Height, _followAnchor);
            else
                ClampPhysical(ref x, ref y, now.Width, now.Height);

            SetPositionPhysical(x, y);
        }

        private void OnCardMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            ReleaseMouseCapture();
            e.Handled = true;

            _settings.HAlign = -1;              // 拖到自定义位置：之后宽度变化保持窗口整体居中
            _settings.CenterOffsetPending = false;
            CommitPositionFromWindow();
        }

        /// <summary>捕获被系统抢走：按「松手」处理，别让窗口黏在光标上。</summary>
        private void OnCardLostCapture(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _settings.HAlign = -1;
            _settings.CenterOffsetPending = false;
            CommitPositionFromWindow();
        }

        /// <summary>
        /// 物理像素夹紧：边界是整个虚拟桌面（不按单块屏），
        /// 保证窗口至少留一点在屏内，别拖出去找不回来。
        /// 纵向允许压到任务栏上/屏幕最底（用户要的正是那个角落）。
        /// </summary>
        private void ClampPhysical(ref int x, ref int y, int w, int h)
        {
            var v = VirtualScreenPhysical();

            int minX = v.Left - (w - KeepVisiblePx);
            int maxX = v.Right - KeepVisiblePx;
            if (minX > maxX) minX = maxX = v.Left;

            if (x < minX) x = minX;
            if (x > maxX) x = maxX;

            if (y < v.Top) y = v.Top;
            int maxY = v.Bottom - KeepVisiblePx;
            if (maxY < v.Top) maxY = v.Top;
            if (y > maxY) y = maxY;
        }

        /// <summary>跟随目标窗口时拖动夹紧：整扇浮窗都留在目标窗口客户区内。</summary>
        private static void ClampToRect(ref int x, ref int y, int w, int h, System.Drawing.Rectangle bounds)
        {
            int minX = bounds.Left, minY = bounds.Top;
            int maxX = bounds.Right - w, maxY = bounds.Bottom - h;
            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;
            if (x < minX) x = minX;
            if (x > maxX) x = maxX;
            if (y < minY) y = minY;
            if (y > maxY) y = maxY;
        }

        private void OnCardRightClick(object sender, MouseButtonEventArgs e)
        {
            if (_settings.ClickThrough) return;
            CtxMenu.PlacementTarget = this;
            CtxMenu.IsOpen = true;
            e.Handled = true;
        }

        private void OnMenuSettings(object sender, RoutedEventArgs e)
        {
            var h = SettingsRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void OnMenuHide(object sender, RoutedEventArgs e)
        {
            var h = HideRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void OnMenuExit(object sender, RoutedEventArgs e)
        {
            var h = ExitRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        private sealed class GroupUi
        {
            public StackPanel Root;
            public OutlineText Label;
            public OutlineText Value;
            /// <summary>该项的常规字色。阈值变色是「临时覆盖」，回落时要还原成这支笔刷。</summary>
            public Brush BaseFill;
        }
    }

    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        // ---- 多屏定位要用的几条 ----
        // 位置一律按**物理像素**读写：混合 DPI 下每块屏的 DIP 空间各不相同，
        // 把 A 屏的 DIP 当成 B 屏的用，误差就是一个缩放比（125% ↔ 100% 差 20%）。

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT pt);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        /// <summary>MDT_EFFECTIVE_DPI：拿这块屏「用户在显示设置里选的那个缩放比」。</summary>
        [System.Runtime.InteropServices.DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType,
            out uint dpiX, out uint dpiY);

        /// <summary>进程级 DPI 感知：0=不感知 1=系统级 2=每显示器。</summary>
        [System.Runtime.InteropServices.DllImport("shcore.dll")]
        public static extern int GetProcessDpiAwareness(IntPtr hprocess, out int value);

        /// <summary>线程级 DPI 上下文（值 -1~-5，PerMonitorV2 = -4）。</summary>
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern IntPtr GetThreadDpiAwarenessContext();

        /// <summary>窗口当前 DPI（96 的倍数）。比 WPF 的 VisualTreeHelper 更直接。</summary>
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        public const uint MONITOR_DEFAULTTONEAREST = 2;
        public const int MDT_EFFECTIVE_DPI = 0;
    }
}
