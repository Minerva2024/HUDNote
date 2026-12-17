using System;

namespace PerfOverlay.Services
{
    /// <summary>
    /// 浮窗固定位置策略（v2.1）：
    /// 浮窗只做展示，不再支持拖动和自定义偏移，只保留三档固定位置：0 左上 / 1 中上 / 2 右上，
    /// 纵向统一贴锚点顶部。老配置里的自定义位置（HAlign = -1、或旧版无 HAlign 且偏移非零）
    /// 在读入后按「离哪一档最近」归档；无法分辨或等距时默认右上档。
    /// </summary>
    public static class PositionPolicy
    {
        public const int AlignLeft = 0;
        public const int AlignCenter = 1;
        public const int AlignRight = 2;
        public const int DefaultAlign = AlignRight;

        /// <summary>合法档位原样返回；非法值（-1 或越界）一律给默认右上档。</summary>
        public static int ClampAlign(int align)
        {
            return (align >= AlignLeft && align <= AlignRight) ? align : DefaultAlign;
        }

        /// <summary>三档对应的窗口左边界（DIP）；锚点左右边界与窗口宽度都是 DIP。</summary>
        public static double LeftFor(int align, double anchorLeft, double anchorRight, double windowWidth, double edge)
        {
            if (align == AlignCenter) return anchorLeft + (anchorRight - anchorLeft - windowWidth) / 2.0;
            if (align == AlignLeft) return anchorLeft + edge;
            return anchorRight - windowWidth - edge;
        }

        /// <summary>三档对应的「窗口水平中心相对锚点中心的偏移」：左负、中为 0、右正。</summary>
        public static double CenterOffsetOf(int align, double anchorLeft, double anchorRight, double windowWidth, double edge)
        {
            double anchorCenter = (anchorLeft + anchorRight) / 2.0;
            double left = LeftFor(align, anchorLeft, anchorRight, windowWidth, edge);
            return left + windowWidth / 2.0 - anchorCenter;
        }

        /// <summary>
        /// 把旧版保存的「窗口中心偏移」归到最近固定档位。
        /// 距离相同（或锚点窄到三档重叠）时保留右上档，符合「默认右上」的约定。
        /// </summary>
        public static int NearestFixedAlign(double oldCenterOffset, double anchorLeft, double anchorRight, double windowWidth, double edge)
        {
            double distRight = Math.Abs(oldCenterOffset - CenterOffsetOf(AlignRight, anchorLeft, anchorRight, windowWidth, edge));
            double distCenter = Math.Abs(oldCenterOffset - CenterOffsetOf(AlignCenter, anchorLeft, anchorRight, windowWidth, edge));
            double distLeft = Math.Abs(oldCenterOffset - CenterOffsetOf(AlignLeft, anchorLeft, anchorRight, windowWidth, edge));

            int best = AlignRight;
            double bestDist = distRight;
            // 只有严格更近才替换：平手保持右上（默认档）
            if (distCenter < bestDist - 0.001)
            {
                best = AlignCenter;
                bestDist = distCenter;
            }
            if (distLeft < bestDist - 0.001) best = AlignLeft;
            return best;
        }

        /// <summary>
        /// 旧版「自定义位置」换算成窗口中心相对锚点中心的偏移（DIP）：
        ///   - v2.0.2 起的自定义配置直接带 CenterOffsetX；
        ///   - 更早的配置只带 OffsetX（相对右基准），且按旧版完整宽度布局保存，
        ///     先按旧公式换算：oldLeft = anchorRight - fullWidth - edge + offsetX，
        ///     centerOffset = oldLeft + fullWidth / 2 - anchorCenter。
        /// </summary>
        public static double LegacyCenterOffset(double centerOffsetX, bool offsetPending, double offsetX,
                                                double fullContentWidth, double windowWidth,
                                                double anchorLeft, double anchorRight, double edge)
        {
            if (!offsetPending) return centerOffsetX;
            double anchorCenter = (anchorLeft + anchorRight) / 2.0;
            double fullW = fullContentWidth > 0 ? fullContentWidth : windowWidth;
            double oldLeft = anchorRight - fullW - edge + offsetX;
            return oldLeft + fullW / 2.0 - anchorCenter;
        }
    }
}
