#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""生成程序图标（纯程序化，不依赖任何外部图片）。

产物：
  assets/HUDNote-light.ico  给浅色任务栏用（蓝底，与设计稿逐像素一致）
  assets/HUDNote-dark.ico   给深色任务栏用（近黑底 + 一圈细白框）
  app.ico                       exe 主图标（= 浅色版）

用法：python tools/make-icons.py
"""
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, "assets")
ICO_SIZES = [16, 24, 32, 48, 64, 128, 256]

# ----------------------------------------------------------------------
# 图标：圆角色块 + 横贯的心电折线（v3.2.0 起）
#
# 蓝底圆角块 + 白线沿用原来的风格，线形换成横向心电图：左侧平线 → 直上大峰 →
# 直下深谷 → 回基线 → 平线收尾（C 方案：直上直下、干净利落，小尺寸最稳）。
# 早期版本是左下到右上的上升折线，缩到 16/24 时细节和趋势都不如横线好认。
# 三步保证小尺寸清楚：
#   1. 跨度拉满 —— 从左侧平线横贯到右侧平线，峰谷占满高度 0.10~0.90；
#   2. 折点全尺寸同一套 —— 托盘与文件图标是同一条线，不按尺寸简化；
#   3. 抗锯齿遮罩做硬化 —— 下采样后的半透明边不发灰，线宽不会被啃细。
# ----------------------------------------------------------------------
BG_FOR_LIGHT_TASKBAR = (25, 102, 210)    # #1966D2，压在浅灰任务栏上对比 6:1
BG_FOR_DARK_TASKBAR = (14, 17, 22)       # #0E1116 近黑，深色任务栏上的「黑加白」
WHITE = (255, 255, 255)
SUPERSAMPLE = 8                          # 16px 也是 128×128 画，边缘才够平

# 不加描边，两版都不加。
#
# 试过：`rounded_rectangle(outline=…, width=…)` 是沿圆角路径**向内**描边，
# 20px 上「1px 框」等于吃掉 5% 的块、把折线的边距也压掉一圈 —— 那不是「加个框」，
# 是换了个 logo；而且 24px 帧缩到 20px 后白框只剩一圈 50% 灰，比不加更脏。
# 结论：不加。浅色版 ico 与设计稿 sha256 逐字节一致。

# 心电折线：全尺寸共用一套 6 个折点，不做「小尺寸简化」。
#   平线(0.10~0.36, y=0.58) → 峰顶(0.48, 0.10) → 谷底(0.58, 0.90) →
#   回基线(0.70, 0.46) → 收尾平线(0.90, 0.58)
# 峰谷各占满高度、两边留平线头，16px 下也读得出「一下直上直下」而不是斜杠。
LINE = [(0.10, 0.58), (0.36, 0.58), (0.48, 0.10), (0.58, 0.90), (0.70, 0.46), (0.90, 0.58)]


def harden(mask):
    """把抗锯齿的软边收紧：覆盖度 >0.66 判纯白、<0.34 判无，中间线性。

    不收紧的话，白线在蓝底上下采样出来那圈半透明像素会显示成灰色，
    16px 上等于给线包了一层灰边，宽度也被啃掉三分之一。
    """
    lut = []
    for i in range(256):
        v = (i / 255.0 - 0.34) / 0.32
        v = 0.0 if v < 0 else (1.0 if v > 1 else v)
        lut.append(int(round(v * 255)))
    return mask.point(lut)


def render(size, bg):
    """画一张 size×size 的图标：圆角底块 + 白色折线。"""
    big = size * SUPERSAMPLE
    radius = int(round(big * 0.22))

    # 底块在超采样尺度上画：直接按目标尺寸画圆角，16px 下会缺角
    # （PIL 的 rounded_rectangle 在半径小于 3px 时角部不精确）。
    base = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    ImageDraw.Draw(base).rounded_rectangle(
        [0, 0, big - 1, big - 1], radius=radius, fill=bg + (255,))
    im = base.resize((size, size), Image.LANCZOS)

    # 前景单独画在透明层上再叠底：直接在底色上画，下采样的半透明边
    # 会和蓝底混出一圈灰，16px 上特别明显。
    fg = Image.new("L", (big, big), 0)
    fd = ImageDraw.Draw(fg)
    pts = [(x * big, y * big) for x, y in LINE]
    # 线宽下限 2.1px：16px 再细就只剩一条虚影；小尺寸再抬一档，
    # 因为硬化会啃掉边缘半圈，实际视觉宽度比设定值窄。
    coef = 0.130 if size <= 24 else 0.115
    width = max(2.1, size * coef) * SUPERSAMPLE
    fd.line(pts, fill=255, width=int(round(width)), joint="curve")
    for p in (pts[0], pts[-1]):          # 线头补圆，避免端点切成斜角
        rr = width / 2.0
        fd.ellipse([p[0] - rr, p[1] - rr, p[0] + rr, p[1] + rr], fill=255)

    fg = harden(fg.resize((size, size), Image.LANCZOS))

    im.paste(Image.new("RGBA", (size, size), WHITE + (255,)), (0, 0), fg)
    return im


def main():
    if not os.path.isdir(OUT):
        os.makedirs(OUT)

    variants = {
        # 名字是「给哪套主题用」，不是图标颜色
        "light": BG_FOR_LIGHT_TASKBAR,
        "dark": BG_FOR_DARK_TASKBAR,
    }
    for k, bg in variants.items():
        frames = {s: render(s, bg) for s in ICO_SIZES}
        ico = os.path.join(OUT, "HUDNote-%s.ico" % k)
        frames[256].save(ico, format="ICO",
                         sizes=[(s, s) for s in ICO_SIZES],
                         append_images=[frames[s] for s in ICO_SIZES if s != 256])
        print("wrote", ico, os.path.getsize(ico), "bytes")

    # 浅色版同时作为 exe 图标（资源管理器里浅色那版更清楚）
    exe_ico = os.path.join(ROOT, "app.ico")
    backup = os.path.join(ROOT, "_archive", "app.ico.bak")
    if os.path.exists(exe_ico) and not os.path.exists(backup):
        os.makedirs(os.path.dirname(backup), exist_ok=True)
        os.replace(exe_ico, backup)
        print("backup ->", backup)
    with open(exe_ico, "wb") as f:
        f.write(open(os.path.join(OUT, "HUDNote-light.ico"), "rb").read())
    print("wrote", exe_ico, os.path.getsize(exe_ico), "bytes")
    return 0


if __name__ == "__main__":
    sys.exit(main())
