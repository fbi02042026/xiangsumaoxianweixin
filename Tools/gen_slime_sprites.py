# -*- coding: utf-8 -*-
"""史莱姆序列帧生成器 v3（2026-12-16）

对三张史莱姆原图做形变 + 局部表情替换 + 程序化特效，导出透明 PNG 序列帧。
身体/皇冠/翅膀/配色 100% 来自原图；只改眼睛和嘴的表情。

v3 改动（按主人 12-16 第二轮反馈）：
  1. 出现 spawn：从地下破土蹦出（土包隆起 → 挤出 → 冲出腾空 → 落地压扁 → 果冻回弹），
     地面线以下裁剪 + 腾空阴影 + 土粒/尘土/星芒特效
  2. 走路 walk 与待机 idle 明确区分：walk 是两步果冻弹跳蠕动（大跳/倾斜/左右位移/尘土），
     idle 是原地呼吸+眨眼+偶尔飘小星
  3. 果冻感：随高度衰减的行波（底部固定顶部摆动）+ 落地欠阻尼余震
  4. 特效：破土土粒/尘土、落地尘土环、冲击环、品质色星芒/液滴、闪耀光点
v3.2 补充（12-16 第三轮）：
  - 表情口径：只有「眨眼」(blink) 与「按扁/死亡」(squint >< X 眼) 改眼睛；
    其余（含张嘴笑 happy）一律保留原图圆眼，happy 只换张开的嘴（不要对钩/弯月眼）
  - 特效加强：液滴/星芒从身体上方外侧迸出（避免同色叠在压扁身体上看不见），
    尘土画在主体前层，星芒白芯加大，阴影加深，土包加小石子

用法： python Tools/gen_slime_sprites.py
"""
import os
import re
import math
import uuid
import random
import zipfile
from PIL import Image, ImageDraw, ImageFilter
import numpy as np

ROOT = r'Y:\xiangsumaoxian-weixin'
SRC_DIR = os.path.join(ROOT, 'Assets', 'Resources', 'UI', '抽奖', '史莱姆农场')
OUT_ROOT = os.path.join(SRC_DIR, '动画序列')
PREVIEW_DIR = os.path.join(ROOT, 'output', 'slime_frames')
FPS = 12

SLIMES = [
    ('普通', '史莱姆_普通.png', 'Common'),
    ('稀有', '史莱姆_稀有.png', 'Rare'),
    ('史诗', '史莱姆_史诗.png', 'Epic'),
]

# 表情框（像素坐标，由连通域检测得到）
FACE = {
    '普通': dict(eyes=[(72, 80, 91, 105), (127, 76, 144, 100)], mouth=(103, 97, 118, 106)),
    '稀有': dict(eyes=[(106, 119, 130, 152), (176, 114, 197, 145)], mouth=(146, 141, 165, 152)),
    '史诗': dict(eyes=[(128, 134, 159, 179), (220, 127, 247, 169)], mouth=(180, 165, 207, 181)),
}

# 品质主题色（与抽奖界面配色一致）
THEME = {
    '普通': dict(main=(126, 214, 255), deep=(64, 152, 246), light=(214, 244, 255)),
    '稀有': dict(main=(204, 146, 255), deep=(142, 82, 236), light=(238, 214, 255)),
    '史诗': dict(main=(255, 214, 112), deep=(250, 164, 48), light=(255, 242, 200)),
}
DUST_COLOR = (248, 240, 226)
EARTH = (158, 112, 70)
EARTH_LT = (198, 152, 98)
EARTH_DK = (98, 64, 40)

# 动作关键帧：(t, scaleX, scaleY, 旋转°, dx/H0, dy/H0, alpha)
ACTIONS = {
    'spawn': dict(frames=24, loop=False, picks=[3, 7, 11, 18], keys=[
        (0.00, 0.92, 0.92, 0.0, 0.0, 0.95, 1.0),      # 埋在地下
        (0.05, 1.10, 0.70, 0.0, 0.0, 0.50, 1.0),      # 顶破土、露头（露出约 0.20H0）
        (0.11, 1.18, 0.76, 0.0, 0.0, 0.36, 1.0),      # 挤出来
        (0.17, 1.16, 0.88, 0.0, 0.0, 0.18, 1.0),      # 挤出大半
        (0.23, 0.94, 1.12, 0.0, 0.0, 0.02, 1.0),      # 拔起
        (0.28, 0.80, 1.30, 0.0, 0.0, -0.05, 1.0),     # 冲出地面（拉长）
        (0.36, 0.86, 1.22, 2.5, 0.01, -0.25, 1.0),    # 腾空
        (0.45, 0.94, 1.10, 0.0, 0.01, -0.33, 1.0),    # 最高点
        (0.54, 0.90, 1.17, -2.5, 0.0, -0.23, 1.0),    # 下落（拉长）
        (0.61, 0.95, 1.08, 0.0, 0.0, -0.08, 1.0),     # 快落地
        (0.67, 1.24, 0.74, 0.0, 0.0, 0.015, 1.0),     # 落地压扁（大）
        (0.73, 0.90, 1.14, 0.0, 0.0, 0.0, 1.0),       # 回弹拉长
        (0.79, 1.10, 0.89, 0.0, 0.0, 0.0, 1.0),       # 再压
        (0.84, 0.95, 1.06, 0.0, 0.0, 0.0, 1.0),
        (0.89, 1.04, 0.96, 0.0, 0.0, 0.0, 1.0),
        (0.94, 0.98, 1.02, 0.0, 0.0, 0.0, 1.0),
        (1.00, 1.00, 1.00, 0.0, 0.0, 0.0, 1.0),
    ], expr=[(0.21, 'happy'), (0.66, 'normal')]),
    'idle': dict(frames=20, loop=True, picks=[0, 8, 13, 17], keys=[
        (0.00, 1.000, 1.000, 0.0, 0.0, 0.0, 1.0),
        (0.14, 0.960, 1.060, -1.2, 0.0, 0.0, 1.0),
        (0.30, 0.990, 1.015, 0.0, 0.0, 0.0, 1.0),
        (0.46, 1.045, 0.940, 1.3, 0.0, 0.0, 1.0),
        (0.60, 1.020, 0.975, 0.5, 0.0, 0.0, 1.0),
        (0.76, 0.955, 1.065, -1.3, 0.0, 0.0, 1.0),
        (0.90, 0.990, 1.015, 0.0, 0.0, 0.0, 1.0),
        (1.00, 1.000, 1.000, 0.0, 0.0, 0.0, 1.0),
    ], expr=[(0.38, 'blink'), (0.50, 'normal'), (0.88, 'blink'), (0.97, 'normal')]),
    'walk': dict(frames=20, loop=True, picks=[4, 7, 8, 14], keys=[
        (0.000, 1.00, 1.00, 0.0, 0.000, 0.000, 1.0),
        (0.060, 1.12, 0.84, -5.0, -0.030, 0.000, 1.0),   # 蓄力下压（左倾）
        (0.130, 0.84, 1.20, 4.0, -0.015, -0.110, 1.0),   # 蹬地腾空
        (0.200, 0.94, 1.08, 6.5, 0.030, -0.160, 1.0),    # 第一步最高点
        (0.270, 0.88, 1.15, 3.0, 0.055, -0.070, 1.0),    # 下落
        (0.320, 1.14, 0.84, -2.5, 0.060, 0.000, 1.0),    # 落地压扁
        (0.370, 0.95, 1.06, -4.0, 0.040, -0.012, 1.0),   # 回弹
        (0.430, 1.03, 0.97, -1.5, 0.020, 0.000, 1.0),
        (0.500, 1.00, 1.00, 0.0, 0.000, 0.000, 1.0),
        (0.560, 1.12, 0.84, 5.0, 0.030, 0.000, 1.0),     # 第二步（右倾）
        (0.630, 0.84, 1.20, -4.0, 0.015, -0.110, 1.0),
        (0.700, 0.94, 1.08, -6.5, -0.030, -0.160, 1.0),
        (0.770, 0.88, 1.15, -3.0, -0.055, -0.070, 1.0),
        (0.820, 1.14, 0.84, 2.5, -0.060, 0.000, 1.0),
        (0.870, 0.95, 1.06, 4.0, -0.040, -0.012, 1.0),
        (0.930, 1.03, 0.97, 1.5, -0.020, 0.000, 1.0),
        (1.000, 1.00, 1.00, 0.0, 0.000, 0.000, 1.0),
    ], expr=[(0.0, 'happy')]),
    'squash': dict(frames=24, loop=False, picks=[0, 6, 9, 13], keys=[
        (0.00, 1.00, 1.00, 0.0, 0.0, 0.000, 1.00),
        (0.09, 1.13, 0.80, 0.0, 0.0, 0.004, 1.00),    # 蓄力
        (0.18, 1.42, 0.44, 0.0, 0.0, 0.012, 1.00),    # 快速压扁
        (0.27, 1.58, 0.22, 0.0, 0.0, 0.020, 1.00),    # 最扁
        (0.36, 1.50, 0.26, 0.0, 0.0, 0.018, 1.00),    # 果冻回弹
        (0.45, 1.60, 0.19, 0.0, 0.0, 0.022, 1.00),
        (0.54, 1.52, 0.24, 0.0, 0.0, 0.020, 1.00),
        (0.63, 1.44, 0.17, 0.0, 0.0, 0.024, 0.94),    # 摊开淡出
        (0.73, 1.34, 0.12, 0.0, 0.0, 0.027, 0.70),
        (0.84, 1.22, 0.075, 0.0, 0.0, 0.030, 0.38),
        (0.93, 1.12, 0.04, 0.0, 0.0, 0.032, 0.14),
        (1.00, 1.05, 0.02, 0.0, 0.0, 0.034, 0.00),    # 消失
    ], expr=[(0.14, 'squint')]),
}

ACTION_CN = {'spawn': '出现', 'idle': '待机', 'walk': '行走', 'squash': '按扁'}


# ---------------- 基础工具 ----------------

def bottom_anchor(im):
    a = np.array(im.getchannel('A'))
    ys, xs = np.where(a > 128)
    bottom = int(ys.max())
    band = a[max(0, bottom - 4):bottom + 1]
    yy, xx = np.where(band > 128)
    return float(np.median(xx)), float(bottom)


def content_span(im):
    a = np.array(im.getchannel('A'))
    ys, xs = np.where(a > 24)
    return int(ys.min()), int(ys.max())


def interp(keys, t):
    if t <= keys[0][0]:
        return keys[0][1:]
    if t >= keys[-1][0]:
        return keys[-1][1:]
    for i in range(len(keys) - 1):
        k0, k1 = keys[i], keys[i + 1]
        if k0[0] <= t <= k1[0]:
            u = (t - k0[0]) / (k1[0] - k0[0])
            s = (1 - math.cos(u * math.pi)) / 2.0
            return tuple(k0[j] + (k1[j] - k0[j]) * s for j in range(1, len(k0)))
    return keys[-1][1:]


def expr_at(cfg, t):
    e = 'normal'
    for tt, name in cfg.get('expr', []):
        if t >= tt:
            e = name
    return e


def warp(im, sx, sy, rot_deg, dx, dy, W, H, cx, cy, ox, oy):
    th = math.radians(rot_deg)
    c, s = math.cos(th), math.sin(th)
    a = c / sx
    b = s / sy
    d = -s / sx
    e = c / sy
    ax = ox + dx
    ay = oy + dy
    matrix = (a, b, cx - a * ax - b * ay, d, e, cy - d * ax - e * ay)
    return im.transform((W, H), Image.Transform.AFFINE, matrix,
                        resample=Image.Resampling.BICUBIC)


def wobble_rows(im, amp, phase, cycles, top, bottom):
    """果冻行波：每一行沿水平方向按 envelope(y)*sin(...) 平移，底部固定、顶部摆动。
    预乘 alpha 做双线性插值，左右各扩 pad 像素避免裁切。
    返回 (新图, pad)。"""
    if amp < 0.25 or bottom <= top:
        return im, 0
    pad = int(math.ceil(amp)) + 2
    src = np.asarray(im).astype(np.float32)
    H0, W0 = src.shape[:2]
    W2 = W0 + 2 * pad
    pre = src.copy()
    pre[:, :, :3] *= pre[:, :, 3:4] / 255.0
    ys = np.arange(H0, dtype=np.float32)
    span = float(bottom - top)
    env = np.clip((bottom - ys) / span, 0.0, 1.0)
    env = env * env * (3.0 - 2.0 * env)
    shift = amp * env * np.sin(2.0 * math.pi * cycles * (bottom - ys) / span + phase)
    xs = np.arange(W2, dtype=np.float32)[None, :]
    xsrc = xs - pad - shift[:, None]
    x0 = np.floor(xsrc).astype(np.int32)
    fr = (xsrc - x0)[..., None]
    rows = np.arange(H0, dtype=np.int32)[:, None]
    c0 = pre[rows, np.clip(x0, 0, W0 - 1)] * ((x0 >= 0) & (x0 < W0))[..., None]
    c1 = pre[rows, np.clip(x0 + 1, 0, W0 - 1)] * ((x0 + 1 >= 0) & (x0 + 1 < W0))[..., None]
    out = c0 * (1.0 - fr) + c1 * fr
    a = out[:, :, 3:4]
    rgb = np.where(a > 0.5, out[:, :, :3] * 255.0 / np.maximum(a, 1e-3), 0.0)
    res = np.concatenate([np.clip(rgb, 0, 255), np.clip(a, 0, 255)], axis=2)
    return Image.fromarray((res + 0.5).astype(np.uint8)), pad


def wobble_params(act, t, W0):
    """返回 (amp_px, phase, cycles)。"""
    if act == 'idle':
        return 0.024 * W0, 2 * math.pi * t, 0.80
    if act == 'walk':
        return 0.055 * W0, 2 * math.pi * t * 2.0 + 0.5, 0.95
    if act == 'spawn':
        if t < 0.58:
            return 0.022 * W0, 2 * math.pi * t * 2.2, 1.0
        if t < 0.65:
            k = (t - 0.58) / 0.07
            return (0.022 + 0.048 * k) * W0, 2 * math.pi * t * 2.2, 1.0
        dt = t - 0.65
        return 0.070 * W0 * math.exp(-6.5 * dt), 2 * math.pi * t * 3.0, 1.0
    if act == 'squash':
        if t < 0.14:
            amp = 0.015 * W0
        elif t < 0.62:
            amp = 0.070 * W0 * (0.55 + 0.45 * math.exp(-1.6 * (t - 0.14)))
        else:
            amp = 0.070 * W0 * 0.50 * max(0.0, 1 - (t - 0.62) / 0.38)
        return amp, 2 * math.pi * t * 3.2, 1.0
    return 0.0, 0.0, 1.0


# ---------------- 表情替换 ----------------

def erase_region(arr, box):
    """横向线性插值填充：取眼睛/嘴左右两侧干净身体色，铺满整个框。"""
    x0, y0, x1, y1 = box
    H, W = arr.shape[:2]
    span = x1 - x0 + 1
    pad = max(3, span // 3)
    for y in range(y0, y1 + 1):
        lx0, lx1 = max(0, x0 - pad), max(1, x0)
        rx0, rx1 = min(W - 1, x1), min(W, x1 + 1 + pad)
        yy0, yy1 = max(0, y - 2), min(H, y + 3)
        left = np.median(arr[yy0:yy1, lx0:lx1, :3].reshape(-1, 3), axis=0)
        right = np.median(arr[yy0:yy1, rx0:rx1, :3].reshape(-1, 3), axis=0)
        for x in range(x0, x1 + 1):
            u = (x - x0) / max(1, span - 1)
            arr[y, x, :3] = left * (1 - u) + right * u
    return arr


def eye_color(arr, box):
    x0, y0, x1, y1 = box
    crop = arr[y0:y1 + 1, x0:x1 + 1, :3].reshape(-1, 3)
    lum = crop.mean(axis=1)
    dark = crop[lum <= np.percentile(lum, 25)]
    return tuple(int(v) for v in np.median(dark, axis=0))


def draw_thick(dr, p0, p1, color, width):
    dr.line([p0, p1], fill=color + (255,), width=width)
    r = max(1, width // 2)
    for p in (p0, p1):
        dr.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=color + (255,))


def face_variant(src, cn, expr):
    if expr == 'normal':
        return src.copy()
    face = FACE[cn]
    arr = np.array(src).copy()
    ec_list = [eye_color(arr, b) for b in face['eyes']]
    # 只有眨眼和「>< 眼」（按扁/死亡）改眼睛；其余表情一律保留原图圆眼
    if expr in ('blink', 'squint'):
        for b in face['eyes']:
            arr = erase_region(arr, b)
    arr = erase_region(arr, face['mouth'])
    im = Image.fromarray(arr)
    dr = ImageDraw.Draw(im)
    if expr == 'blink':
        for (x0, y0, x1, y1), ec in zip(face['eyes'], ec_list):
            cy = (y0 + y1) // 2
            w = max(2, (y1 - y0) // 5)
            draw_thick(dr, (x0 + 2, cy), (x1 - 2, cy), ec, w)
    elif expr == 'squint':          # > < 眼
        for (x0, y0, x1, y1), ec in zip(face['eyes'], ec_list):
            w = max(2, min(x1 - x0, y1 - y0) // 5)
            draw_thick(dr, (x0 + 2, y0 + 2), (x1 - 2, y1 - 2), ec, w)
            draw_thick(dr, (x0 + 2, y1 - 2), (x1 - 2, y0 + 2), ec, w)
        mx0, my0, mx1, my1 = face['mouth']
        mc = eye_color(np.array(src), face['mouth'])
        draw_thick(dr, (mx0, my0 + 2), (mx0 + (mx1 - mx0) // 2, my1), mc, 3)
        draw_thick(dr, (mx0 + (mx1 - mx0) // 2, my1), (mx1, my0 + 2), mc, 3)
    elif expr == 'happy':           # 张嘴笑：圆眼不变，只换张开的嘴
        mx0, my0, mx1, my1 = face['mouth']
        mc = eye_color(np.array(src), face['mouth'])
        dr.ellipse([mx0 - 1, my0 - 2, mx1 + 1, my1 + 4], fill=mc + (255,))
        tc = tuple(int(v) for v in np.array(src)[my1 + 6, (mx0 + mx1) // 2, :3])
        dr.ellipse([mx0 + 2, my1 + 1, mx1 - 2, my1 + 4], fill=tc + (255,))
    return im


# ---------------- 特效系统 ----------------

_DISC_CACHE = {}


def soft_disc(d, color, alpha):
    """柔边径向渐变圆（d 为直径像素），带量化缓存。"""
    alpha = int(alpha // 8 * 8)
    d = max(2, int(d // 2 * 2))
    key = (d, color, alpha)
    im = _DISC_CACHE.get(key)
    if im is not None:
        return im
    if len(_DISC_CACHE) > 1024:
        _DISC_CACHE.clear()
    yy, xx = np.mgrid[0:d, 0:d].astype(np.float32)
    c = (d - 1) / 2.0
    r = np.sqrt((xx - c) ** 2 + (yy - c) ** 2) / (d / 2.0)
    a = np.clip(1.0 - r, 0, 1) ** 1.5 * alpha
    arr = np.zeros((d, d, 4), np.uint8)
    arr[:, :, 0] = color[0]
    arr[:, :, 1] = color[1]
    arr[:, :, 2] = color[2]
    arr[:, :, 3] = np.clip(a, 0, 255).astype(np.uint8)
    im = Image.fromarray(arr)
    _DISC_CACHE[key] = im
    return im


def _alpha_paste(dst, src, x, y):
    """把 src 以 alpha_composite 叠到 dst 的 (x, y)，自动裁剪越界。"""
    W, H = dst.size
    sw, sh = src.size
    x0, y0 = int(round(x)), int(round(y))
    if x0 >= W or y0 >= H or x0 + sw <= 0 or y0 + sh <= 0:
        return
    sx0 = max(0, -x0)
    sy0 = max(0, -y0)
    sx1 = min(sw, W - x0)
    sy1 = min(sh, H - y0)
    if sx1 <= sx0 or sy1 <= sy0:
        return
    reg = dst.crop((x0 + sx0, y0 + sy0, x0 + sx1, y0 + sy1))
    piece = src.crop((sx0, sy0, sx1, sy1))
    dst.paste(Image.alpha_composite(reg, piece), (x0 + sx0, y0 + sy0))


class Sheet:
    """超采样特效层：glow（柔光模糊层）+ sharp（清晰形状层）。"""
    SS = 2

    def __init__(self, W, H):
        self.W, self.H = W, H
        self.s = self.SS
        self.glow = Image.new('RGBA', (W * self.s, H * self.s), (0, 0, 0, 0))
        self.gd = ImageDraw.Draw(self.glow)
        self.sharp = Image.new('RGBA', (W * self.s, H * self.s), (0, 0, 0, 0))
        self.sd = ImageDraw.Draw(self.sharp)
        self.used = False

    def disc(self, x, y, r, color, alpha):
        a = int(max(0.0, min(255.0, alpha)))
        if a < 6 or r < 0.6:
            return
        self.used = True
        d = max(2, int(round(r * 2 * self.s)))
        im = soft_disc(d, tuple(color), a)
        _alpha_paste(self.glow, im, (x - r) * self.s, (y - r) * self.s)

    def soft_ellipse(self, x, y, rx, ry, color, alpha):
        a = int(max(0.0, min(255.0, alpha)))
        if a < 4:
            return
        self.used = True
        s = self.s
        self.gd.ellipse([(x - rx) * s, (y - ry) * s, (x + rx) * s, (y + ry) * s],
                        fill=tuple(color) + (a,))

    def raw_ellipse(self, x0, y0, x1, y1, color, alpha):
        a = int(max(0.0, min(255.0, alpha)))
        if a < 4:
            return
        self.used = True
        s = self.s
        self.sd.ellipse([x0 * s, y0 * s, x1 * s, y1 * s], fill=tuple(color) + (a,))

    def circle(self, x, y, r, color, alpha):
        a = int(max(0.0, min(255.0, alpha)))
        if a < 4 or r <= 0.3:
            return
        self.used = True
        s = self.s
        self.sd.ellipse([(x - r) * s, (y - r) * s, (x + r) * s, (y + r) * s],
                        fill=tuple(color) + (a,))

    def poly(self, pts, color, alpha):
        a = int(max(0.0, min(255.0, alpha)))
        if a < 4:
            return
        self.used = True
        s = self.s
        self.sd.polygon([(p[0] * s, p[1] * s) for p in pts], fill=tuple(color) + (a,))

    def ring(self, x, y, rx, ry, color, alpha, width):
        a = int(max(0.0, min(255.0, alpha)))
        if a < 4 or rx <= 0.5 or ry <= 0.5:
            return
        self.used = True
        s = self.s
        w = max(1, int(round(width * s)))
        self.sd.ellipse([(x - rx) * s, (y - ry) * s, (x + rx) * s, (y + ry) * s],
                        outline=tuple(color) + (a,), width=w)

    def render(self):
        gl = self.glow.filter(ImageFilter.GaussianBlur(self.s * 1.4))
        gl = gl.resize((self.W, self.H), Image.Resampling.LANCZOS)
        sh = self.sharp.resize((self.W, self.H), Image.Resampling.LANCZOS)
        return Image.alpha_composite(gl, sh)


def star_pts(x, y, r, rot):
    pts = []
    for k in range(8):
        ang = rot + math.pi * k / 4.0
        rr = r if k % 2 == 0 else r * 0.36
        pts.append((x + rr * math.cos(ang), y + rr * math.sin(ang)))
    return pts


def build_fx(cn, act, W0, H0, ox, oy):
    """确定性生成该史莱姆该动作的特效事件表。"""
    theme = THEME[cn]
    rng = random.Random(0x51A3 + sum(map(ord, cn)) * 17 + sum(map(ord, act)) * 131)
    E = []

    def add(**kw):
        E.append(kw)

    def clod(lo, hi, t0, life, xoff, vy_lo, vy_hi):
        side = rng.choice((-1, 1))
        add(kind='clod', t0=t0, life=life,
            x0=ox + side * xoff * W0, y0=oy - 0.01 * H0,
            vx=side * rng.uniform(lo, hi) * W0, vy=-rng.uniform(vy_lo, vy_hi) * H0,
            g=2.4 * H0, r=rng.uniform(0.016, 0.028) * W0,
            rot0=rng.uniform(0, 360), vrot=rng.uniform(-420, 420),
            color=rng.choice((EARTH, EARTH_LT, EARTH_DK)),
            shape=[(rng.uniform(0.72, 1.0), 2 * math.pi * k / 5 + rng.uniform(-0.25, 0.25))
                   for k in range(5)])

    if act == 'spawn':
        # 破土飞溅的土粒
        for _ in range(12):
            side = rng.choice((-1, 1))
            add(kind='clod', t0=rng.uniform(0.03, 0.20), life=rng.uniform(0.30, 0.44),
                x0=ox + rng.uniform(-0.12, 0.12) * W0, y0=oy - rng.uniform(0.0, 0.02) * H0,
                vx=side * rng.uniform(0.20, 0.80) * W0, vy=-rng.uniform(0.42, 0.95) * H0,
                g=2.4 * H0, r=rng.uniform(0.016, 0.030) * W0,
                rot0=rng.uniform(0, 360), vrot=rng.uniform(-420, 420),
                color=rng.choice((EARTH, EARTH_LT, EARTH_DK)),
                shape=[(rng.uniform(0.72, 1.0), 2 * math.pi * k / 5 + rng.uniform(-0.25, 0.25))
                       for k in range(5)])
        # 破土/挤出时的尘土（身体两侧）
        for _ in range(5):
            side = rng.choice((-1, 1))
            add(kind='dust', t0=rng.uniform(0.06, 0.20), life=rng.uniform(0.26, 0.34),
                x0=ox + side * rng.uniform(0.40, 0.50) * W0, y0=oy - rng.uniform(0.0, 0.06) * H0,
                vx=side * rng.uniform(0.25, 0.55) * W0, vy=-rng.uniform(0.10, 0.28) * H0,
                r0=0.07 * W0, r1=0.22 * W0, alpha=190)
        # 冲出时向上拖的光点
        for k in range(4):
            add(kind='dot', t0=0.23 + k * 0.032, life=0.24,
                x0=ox + (k - 1.5) * 0.13 * W0 + rng.uniform(-0.02, 0.02) * W0,
                y0=oy - rng.uniform(0.15, 0.38) * H0,
                vx=rng.uniform(-0.05, 0.05) * W0, vy=-rng.uniform(0.30, 0.52) * H0,
                r=0.022 * W0, color=theme['light'])
        # 落地尘土环
        add(kind='ring', t0=0.64, life=0.26,
            x0=ox, y0=oy, r0=0.18 * W0, r1=0.66 * W0, ry_ratio=0.44,
            width=0.026 * W0, color=(255, 252, 240), alpha=225)
        # 落地两侧尘土
        for side in (-1, 1):
            for k in range(3):
                add(kind='dust', t0=0.64 + k * 0.02, life=rng.uniform(0.24, 0.30),
                    x0=ox + side * (0.40 + 0.06 * k) * W0, y0=oy - rng.uniform(0.02, 0.08) * H0,
                    vx=side * rng.uniform(0.38, 0.72) * W0, vy=-rng.uniform(0.08, 0.22) * H0,
                    r0=0.075 * W0, r1=0.24 * W0, alpha=200)
        # 落地迸出的星芒
        for _ in range(6):
            ang = rng.uniform(-2.55, -0.60)
            sp = rng.uniform(0.55, 1.05)
            add(kind='star', t0=0.64 + rng.uniform(0, 0.03), life=rng.uniform(0.24, 0.31),
                x0=ox + rng.uniform(-0.14, 0.14) * W0, y0=oy - rng.uniform(0.06, 0.14) * H0,
                vx=math.cos(ang) * sp * 0.62 * W0, vy=math.sin(ang) * sp * 0.95 * H0,
                g=1.6 * H0, r0=rng.uniform(0.050, 0.075) * W0,
                rot0=rng.uniform(0, 45), vrot=rng.uniform(-160, 160),
                color=theme['main'], light=theme['light'])
        # 站稳后的闪星
        for k, tt in enumerate((0.79, 0.84)):
            side = 1 if k == 0 else -1
            add(kind='star', t0=tt, life=0.14,
                x0=ox + side * rng.uniform(0.26, 0.34) * W0,
                y0=oy - rng.uniform(0.50, 0.82) * H0,
                vx=0.0, vy=-0.12 * H0, g=0.0,
                r0=0.045 * W0, rot0=0.0, vrot=60.0,
                color=theme['main'], light=theme['light'])

    elif act == 'idle':
        for t0, side, hy, rr in ((0.24, 1, 0.82, 0.048), (0.58, -1, 0.66, 0.038)):
            add(kind='star', t0=t0, life=0.32,
                x0=ox + side * 0.27 * W0, y0=oy - hy * H0,
                vx=side * 0.07 * W0, vy=-0.20 * H0, g=0.0,
                r0=rr * W0, rot0=20.0, vrot=side * 55.0,
                color=theme['main'], light=theme['light'])

    elif act == 'walk':
        for step in (0.0, 0.5):
            tl = 0.30 + step
            life_d = 0.24 if step == 0.0 else 0.17
            for side in (-1, 1):
                for k in range(2):
                    add(kind='dust', t0=tl + k * 0.02, life=life_d - k * 0.03,
                        x0=ox + side * (0.36 + 0.06 * k) * W0,
                        y0=oy - rng.uniform(0.01, 0.05) * H0,
                        vx=side * rng.uniform(0.30, 0.52) * W0,
                        vy=-rng.uniform(0.06, 0.16) * H0,
                        r0=0.06 * W0, r1=0.18 * W0, alpha=180)
            for _ in range(3):
                clod(0.15, 0.38, tl + rng.uniform(0, 0.02),
                     (0.20 if step == 0.0 else 0.14), 0.26, 0.28, 0.50)
        add(kind='star', t0=0.41, life=0.20,
            x0=ox + 0.30 * W0, y0=oy - 0.66 * H0,
            vx=0.04 * W0, vy=-0.16 * H0, g=0.0,
            r0=0.040 * W0, rot0=10.0, vrot=60.0,
            color=theme['main'], light=theme['light'])

    elif act == 'squash':
        # 冲击环（品质色 + 白）
        add(kind='ring', t0=0.155, life=0.34,
            x0=ox, y0=oy - 0.06 * H0, r0=0.24 * W0, r1=0.80 * W0, ry_ratio=0.48,
            width=0.030 * W0, color=theme['light'], alpha=235)
        add(kind='ring', t0=0.18, life=0.26,
            x0=ox, y0=oy, r0=0.16 * W0, r1=0.62 * W0, ry_ratio=0.42,
            width=0.026 * W0, color=(255, 252, 240), alpha=225)
        # 品质色液滴喷溅（从上方/两侧迸出，落在压扁身体之上可见）
        for _ in range(9):
            side = rng.choice((-1, 1))
            add(kind='drop', t0=0.13 + rng.uniform(0, 0.04), life=rng.uniform(0.34, 0.48),
                x0=ox + side * rng.uniform(0.10, 0.30) * W0,
                y0=oy - rng.uniform(0.16, 0.26) * H0,
                vx=side * rng.uniform(0.40, 0.82) * W0,
                vy=-rng.uniform(0.55, 0.95) * H0,
                g=2.0 * H0, r=rng.uniform(0.034, 0.050) * W0,
                color=theme['main'], light=theme['light'])
        # 星芒迸出
        for _ in range(5):
            side = rng.choice((-1, 1))
            add(kind='star', t0=0.14 + rng.uniform(0, 0.04), life=rng.uniform(0.30, 0.42),
                x0=ox + side * rng.uniform(0.12, 0.38) * W0,
                y0=oy - rng.uniform(0.16, 0.30) * H0,
                vx=side * rng.uniform(0.28, 0.58) * W0,
                vy=-rng.uniform(0.50, 0.90) * H0,
                g=1.5 * H0, r0=rng.uniform(0.055, 0.080) * W0,
                rot0=rng.uniform(0, 45), vrot=rng.uniform(-150, 150),
                color=theme['main'], light=theme['light'])
        # 两侧尘土
        for side in (-1, 1):
            for k in range(3):
                add(kind='dust', t0=0.16 + k * 0.03, life=0.28,
                    x0=ox + side * (0.42 + 0.07 * k) * W0,
                    y0=oy - rng.uniform(0.02, 0.06) * H0,
                    vx=side * rng.uniform(0.42, 0.72) * W0,
                    vy=-rng.uniform(0.06, 0.18) * H0,
                    r0=0.07 * W0, r1=0.22 * W0, alpha=200)
        # 被压飞的土粒
        for _ in range(3):
            clod(0.45, 0.80, 0.16 + rng.uniform(0, 0.03), rng.uniform(0.30, 0.40),
                 0.30, 0.35, 0.75)
        # 消散时的残余光点
        for _ in range(3):
            side = rng.choice((-1, 1))
            add(kind='dot', t0=rng.uniform(0.40, 0.54), life=0.26,
                x0=ox + side * rng.uniform(0.18, 0.34) * W0,
                y0=oy - rng.uniform(0.15, 0.40) * H0,
                vx=side * 0.04 * W0, vy=-rng.uniform(0.12, 0.22) * H0,
                r=0.020 * W0, color=theme['light'])
    return E


def render_events(back, front, events, t):
    for ev in events:
        age = t - ev['t0']
        if age < 0 or age >= ev['life']:
            continue
        u = age / ev['life']
        kind = ev['kind']
        if kind == 'dust':
            x = ev['x0'] + ev['vx'] * age
            y = ev['y0'] + ev['vy'] * age
            r = ev['r0'] + (ev['r1'] - ev['r0']) * (u ** 0.55)
            a = ev['alpha'] * (1 - u) ** 1.4
            front.disc(x, y, r, DUST_COLOR, a)
            front.disc(x - r * 0.10, y - r * 0.14, r * 0.55, (255, 253, 244), a * 0.7)
        elif kind == 'clod':
            x = ev['x0'] + ev['vx'] * age
            y = ev['y0'] + ev['vy'] * age + 0.5 * ev['g'] * age * age
            a = 255.0 if u < 0.75 else 255.0 * (1 - (u - 0.75) / 0.25)
            rot = math.radians(ev['rot0'] + ev['vrot'] * age)
            r = ev['r']
            pts = [(x + r * rr * math.cos(rot + ang), y + r * rr * math.sin(rot + ang))
                   for rr, ang in ev['shape']]
            front.poly(pts, ev['color'], a)
        elif kind == 'dot':
            x = ev['x0'] + ev['vx'] * age
            y = ev['y0'] + ev['vy'] * age
            fade = min(1.0, age / 0.03) * (1 - u) ** 1.2
            if fade <= 0.01:
                continue
            front.disc(x, y, ev['r'] * 2.4, ev['color'], 150 * fade)
            front.circle(x, y, ev['r'], ev['color'], 235 * fade)
            front.circle(x, y, ev['r'] * 0.45, (255, 255, 255), 250 * fade)
        elif kind == 'star':
            x = ev['x0'] + ev['vx'] * age
            y = ev['y0'] + ev['vy'] * age + 0.5 * ev['g'] * age * age
            fade = min(1.0, age / 0.035) * (1 - u) ** 1.15
            if fade <= 0.02:
                continue
            pulse = 0.78 + 0.32 * math.sin(math.pi * min(1.0, u * 1.15))
            r = ev['r0'] * pulse
            rot = math.radians(ev['rot0'] + ev['vrot'] * age)
            front.disc(x, y, r * 1.8, ev['light'], 160 * fade)
            front.poly(star_pts(x, y, r, rot), ev['color'], 255 * fade)
            front.poly(star_pts(x, y, r * 0.68, rot), (255, 255, 255), 255 * fade)
        elif kind == 'ring':
            k = 1 - (1 - u) ** 1.9
            r = ev['r0'] + (ev['r1'] - ev['r0']) * k
            a = ev['alpha'] * (1 - u) ** 1.3
            w = ev['width'] * (1 - 0.55 * u)
            front.ring(ev['x0'], ev['y0'], r, r * ev['ry_ratio'], ev['color'], a * 0.28, w * 2.8)
            front.ring(ev['x0'], ev['y0'], r, r * ev['ry_ratio'], ev['color'], a, w)
        elif kind == 'drop':
            x = ev['x0'] + ev['vx'] * age
            y = ev['y0'] + ev['vy'] * age + 0.5 * ev['g'] * age * age
            fade = min(1.0, age / 0.03) * (1 - u) ** 1.1
            if fade <= 0.02:
                continue
            r = ev['r'] * (1 - 0.22 * u)
            front.disc(x, y, r * 2.0, ev['light'], 115 * fade)
            front.circle(x, y, r, ev['color'], 250 * fade)
            front.circle(x - r * 0.26, y - r * 0.30, r * 0.30, (255, 255, 255), 235 * fade)


def draw_shadow(back, ox, oy, W0, H0, lift):
    """腾空时的落地阴影（lift 单位 H0）。"""
    k = min(1.0, lift / 0.30)
    rx = 0.36 * W0 * (1 - 0.28 * k)
    ry = 0.075 * H0 * (1 - 0.30 * k)
    a = 145 * (1 - 0.5 * k)
    back.soft_ellipse(ox, oy + 0.015 * H0, rx, ry, (24, 44, 20), a)


def draw_mound(front, t, ox, oy, W0, H0):
    """破土土包：隆起 → 顶破出洞 → 崩塌淡出（front 层，遮住地下切口）。"""
    if t > 0.34:
        return
    grow = min(1.0, 0.45 + 0.55 * min(1.0, t / 0.09))
    grow = 1 - (1 - grow) ** 2
    w = (0.05 + 0.27 * grow) * W0
    h = (0.012 + 0.075 * grow) * H0
    a = 255.0
    if t > 0.24:
        k = (t - 0.24) / 0.10
        a = 255 * max(0.0, 1 - k)
        w *= (1 - 0.25 * k)
    # 轮廓（深棕）
    front.raw_ellipse(ox - w - 1.6, oy - h - 1.6, ox + w + 1.6, oy + h * 0.75 + 1.6,
                      EARTH_DK, a)
    # 土堆主体
    front.raw_ellipse(ox - w, oy - h, ox + w, oy + h * 0.75, EARTH, a)
    # 顶部亮面
    front.raw_ellipse(ox - w * 0.86, oy - h * 0.92, ox + w * 0.86, oy + h * 0.14,
                      EARTH_LT, a * 0.92)
    # 土面小石子（增质感）
    if a > 100 and w > 0.12 * W0:
        for fx, fy, fr in ((-0.58, 0.35, 0.040), (0.48, 0.55, 0.032), (0.20, 0.15, 0.026)):
            front.circle(ox + fx * w, oy - h * 0.95 + (fy + 0.35) * h, fr * w, EARTH_DK, a * 0.6)
    # 被顶开的洞口
    if 0.08 < t <= 0.30:
        hk = min(1.0, (t - 0.08) / 0.08)
        hw = w * 0.38 * hk
        hh = h * 0.55 * hk
        front.raw_ellipse(ox - hw, oy - hh * 0.7, ox + hw, oy + hh * 0.95,
                          EARTH_DK, a)


# ---------------- 导出交付 ----------------

META_TMPL = """fileFormatVersion: 2
guid: {guid}
labels:
- TuanjieAI
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 14
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
  isReadable: 0
  webStreaming: 0
  priorityLevel: 0
  uploadedMode: 2
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 0
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 0
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 8
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    maxPlaceholderSize: 32
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  - serializedVersion: 3
    buildTarget: WeixinMiniGame
    maxTextureSize: 2048
    maxPlaceholderSize: 32
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: {sprite_id}
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
"""


def write_meta(png_path):
    meta = png_path + '.meta'
    if os.path.exists(meta):
        return
    with open(meta, 'w', encoding='utf-8', newline='\n') as f:
        f.write(META_TMPL.format(guid=uuid.uuid4().hex, sprite_id=uuid.uuid4().hex))


def checker_bg(size, cell=12, c1=(238, 238, 238), c2=(214, 214, 214)):
    W, H = size
    yy, xx = np.mgrid[0:H, 0:W]
    m = ((xx // cell + yy // cell) % 2).astype(bool)
    arr = np.empty((H, W, 3), np.uint8)
    arr[:] = c1
    arr[m] = c2
    return Image.fromarray(arr)


def main():
    os.makedirs(OUT_ROOT, exist_ok=True)
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    overview_rows = []
    total = 0

    for cn, fname, en in SLIMES:
        src = Image.open(os.path.join(SRC_DIR, fname)).convert('RGBA')
        cx, cy = bottom_anchor(src)
        top, bottom = content_span(src)
        W0, H0 = src.size
        W = int(round(W0 * 1.90))
        H = int(round(H0 * 1.95))
        ox = int(round(W / 2.0))
        oy = int(round(H - 0.22 * H0))
        print(f'[{cn}] src={src.size} anchor=({cx:.0f},{cy:.0f}) canvas=({W},{H}) '
              f'ox={ox} oy={oy} top={top} bottom={bottom}')

        variants = {}
        for act, cfg in ACTIONS.items():
            adir = os.path.join(OUT_ROOT, cn, act)
            os.makedirs(adir, exist_ok=True)
            n = cfg['frames']
            # 清掉超出帧数的旧帧
            for fn in os.listdir(adir):
                m = re.match(r'^(\d+)\.png(\.meta)?$', fn)
                if m and int(m.group(1)) > n:
                    os.remove(os.path.join(adir, fn))
            events = build_fx(cn, act, W0, H0, ox, oy)
            frames = []
            for i in range(n):
                t = i / n if cfg['loop'] else i / (n - 1)
                sx, sy, rot, dxf, dyf, alpha = interp(cfg['keys'], t)
                e = expr_at(cfg, t)
                if e not in variants:
                    variants[e] = face_variant(src, cn, e)
                amp, phase, cycles = wobble_params(act, t, W0)
                wimg, pad = wobble_rows(variants[e], amp, phase, cycles, top, bottom)
                fr = warp(wimg, sx, sy, rot, dxf * H0, dyf * H0, W, H,
                          cx + pad, cy, ox, oy)
                if alpha < 0.999:
                    a = np.array(fr)
                    a[:, :, 3] = (a[:, :, 3].astype(np.float32) * alpha).astype(np.uint8)
                    fr = Image.fromarray(a)
                # 沉入地面以下的部分被裁掉（出现时从地下钻出 / 压扁贴地）
                if dyf * H0 > 0.4:
                    a = np.array(fr)
                    a[int(round(oy)) + 1:, :, 3] = 0
                    fr = Image.fromarray(a)

                back = Sheet(W, H)
                front = Sheet(W, H)
                lift = max(0.0, -dyf)
                if lift > 0.015:
                    draw_shadow(back, ox, oy, W0, H0, lift)
                render_events(back, front, events, t)
                if act == 'spawn':
                    draw_mound(front, t, ox, oy, W0, H0)

                out_im = Image.new('RGBA', (W, H), (0, 0, 0, 0))
                if back.used:
                    out_im = Image.alpha_composite(out_im, back.render())
                out_im = Image.alpha_composite(out_im, fr)
                if front.used:
                    out_im = Image.alpha_composite(out_im, front.render())

                out = os.path.join(adir, f'{i + 1:04d}.png')
                out_im.save(out)
                write_meta(out)
                frames.append(out_im)
            total += n
            # 预览 GIF
            cw = 220
            rh = int(round(H * cw / W))
            gif = []
            for fr in frames:
                base = checker_bg((cw, rh), cell=10)
                small = fr.resize((cw, rh), Image.Resampling.LANCZOS)
                base.paste(small, (0, 0), small)
                gif.append(base.convert('P', palette=Image.Palette.ADAPTIVE))
            gif[0].save(os.path.join(PREVIEW_DIR, f'{en}_{act}.gif'),
                        save_all=True, append_images=gif[1:],
                        duration=int(round(1000 / FPS)), loop=0)
            # 总览关键帧
            tw = 96
            th = int(round(H * tw / W))
            row = []
            for idx in cfg['picks']:
                p = frames[min(n - 1, idx)]
                base = checker_bg((tw, th), cell=8)
                sm = p.resize((tw, th), Image.Resampling.LANCZOS)
                base.paste(sm, (0, 0), sm)
                row.append(base)
            overview_rows.append((cn, act, row))

    # 总览拼图
    cell_w, cell_h = 96, overview_rows[0][2][0].height
    label_w, label_h = 56, 24
    group_w = label_w + cell_w * 4
    OW = 10 + 4 * group_w + 20
    OH = len(SLIMES) * (cell_h + label_h + 16) + 30
    sheet = Image.new('RGB', (OW, OH), (250, 250, 250))
    dr = ImageDraw.Draw(sheet)
    y = 12
    for cn, _, _ in SLIMES:
        x = 10
        dr.text((x, y + cell_h // 2), cn, fill=(30, 30, 30))
        x += label_w
        for act in ACTIONS:
            hit = next(r for r in overview_rows if r[0] == cn and r[1] == act)
            for k, tile in enumerate(hit[2]):
                sheet.paste(tile, (x + k * cell_w, y))
            dr.text((x + 4, y + cell_h + 3), ACTION_CN[act], fill=(60, 60, 60))
            x += group_w
        y += cell_h + label_h + 16
    sheet.save(os.path.join(PREVIEW_DIR, '总览_关键帧.png'))

    # 表情对照图
    exp_names = ['normal', 'blink', 'happy', 'squint']
    exp_cn = {'normal': '原表情', 'blink': '眨眼', 'happy': '张嘴笑', 'squint': '><眼'}
    rows = []
    for cn, fname, en in SLIMES:
        s2 = Image.open(os.path.join(SRC_DIR, fname)).convert('RGBA')
        rows.append((cn, [face_variant(s2, cn, e) for e in exp_names]))
    sw = max(r[1][0].width for r in rows)
    sh = max(r[1][0].height for r in rows)
    ES = Image.new('RGB', (sw * 4 + 20, (sh + 22) * 3 + 20), (250, 250, 250))
    edr = ImageDraw.Draw(ES)
    for ri, (cn, row) in enumerate(rows):
        for ci, (e, im) in enumerate(zip(exp_names, row)):
            bg = checker_bg(im.size, cell=8)
            bg.paste(im, (0, 0), im)
            ES.paste(bg.convert('RGB'), (10 + ci * sw, 10 + ri * (sh + 22)))
            edr.text((10 + ci * sw + 4, 10 + ri * (sh + 22) + sh + 3), exp_cn[e],
                     fill=(50, 50, 50))
    ES.save(os.path.join(PREVIEW_DIR, '表情对照.png'))

    # 打包
    zip_path = os.path.join(PREVIEW_DIR, '史莱姆序列帧_12fps.zip')
    if os.path.exists(zip_path):
        os.remove(zip_path)
    with zipfile.ZipFile(zip_path, 'w', zipfile.ZIP_DEFLATED) as z:
        for root, _, files in os.walk(OUT_ROOT):
            for fn in sorted(files):
                if fn.endswith('.png') or fn.endswith('.png.meta'):
                    full = os.path.join(root, fn)
                    z.write(full, os.path.relpath(full, OUT_ROOT))

    print('\n完成：', OUT_ROOT)
    for cn, _, _ in SLIMES:
        for act, cfg in ACTIONS.items():
            print(f'  {cn}/{ACTION_CN[act]}: {cfg["frames"]} 帧 @ {FPS}fps')
    print('总帧数:', total)


if __name__ == '__main__':
    main()
