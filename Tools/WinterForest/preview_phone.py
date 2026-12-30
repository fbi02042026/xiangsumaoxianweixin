# -*- coding: utf-8 -*-
"""手机框预览：全图上标出手机屏幕视野框 + 手机屏内实际看到的画面

用法： python Tools/WinterForest/preview_phone.py
输出： Temp/FreeAssetsPreview/out_ch1_demo/chapter1_{v}_phone.png
"""
import os
from PIL import Image, ImageDraw

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "out_ch1_demo")
T = 48
# GameConfig.CAMERA_ORTHO_SIZE = 5.4, 设计分辨率 720x1280 -> 视野 6.08 x 10.8 格
VW_T, VH_T = 6.08, 10.8
VW_PX, VH_PX = VW_T * T, VH_T * T          # 291.8 x 518.4 px（9:16）

BEZEL = 26          # 手机边框粗
SCALE = 2           # 手机屏内放大倍数（清晰度）
OV_SCALE = 0.22     # 左侧全图缩比（6720px -> ~1478px）

for v in ['main', 'variantA', 'variantB']:
    src = Image.open(os.path.join(OUT, f'chapter1_{v}.png')).convert('RGB')
    W, H = src.size
    # 视野框中心：玩家出生点（房间A中央）
    cx, cy = {'main': (23, 75), 'variantA': (21, 67), 'variantB': (27, 73)}[v]
    vx0 = int(cx * T - VW_PX / 2)
    vy0 = int(cy * T - VH_PX / 2)

    # ---- 左：全图（缩比）+ 视野框 ----
    small = src.resize((int(W * OV_SCALE), int(H * OV_SCALE)), Image.LANCZOS)
    overview = small.copy()
    ov = ImageDraw.Draw(overview)
    s = OV_SCALE
    ov.rectangle([vx0 * s, vy0 * s, (vx0 + VW_PX) * s, (vy0 + VH_PX) * s],
                 outline=(255, 80, 80), width=3)
    ov.text((vx0 * s + 6, vy0 * s - 18), '手机视野 6.08x10.8 格',
            fill=(255, 80, 80))

    # ---- 右：手机屏内画面 ----
    screen = src.crop((vx0, vy0, vx0 + VW_PX, vy0 + VH_PX)).resize(
        (int(VW_PX * SCALE), int(VH_PX * SCALE)), Image.LANCZOS)
    sw, sh = screen.size
    phone = Image.new('RGB', (sw + BEZEL * 2, sh + BEZEL * 2 + 90), (28, 28, 32))
    pd = ImageDraw.Draw(phone)
    pd.rectangle([BEZEL, BEZEL, BEZEL + sw, BEZEL + sh], fill=(0, 0, 0))
    phone.paste(screen, (BEZEL, BEZEL))
    pd.rectangle([BEZEL, BEZEL, BEZEL + sw, BEZEL + sh], outline=(90, 90, 100), width=3)
    pd.rounded_rectangle([BEZEL + sw / 2 - 60, BEZEL + 8, BEZEL + sw / 2 + 60, BEZEL + 22],
                        radius=7, fill=(28, 28, 32))                       # 听筒
    pd.ellipse([BEZEL + sw - 46, BEZEL + 12, BEZEL + sw - 26, BEZEL + 32],
               outline=(90, 90, 100), width=2)                              # 摄像头
    pd.text((BEZEL + 10, BEZEL + sh + 18), f'第一章 {v}', fill=(200, 200, 210))
    pd.text((BEZEL + 10, BEZEL + sh + 44), '720x1280 竖屏 / ortho 5.4',
            fill=(140, 140, 150))

    # ---- 拼版 ----
    gap = 30
    canvas = Image.new('RGB', (overview.width + phone.width + gap,
                               max(overview.height, phone.height)), (245, 245, 248))
    canvas.paste(overview, (0, 0))
    canvas.paste(phone, (overview.width + gap, 0))
    canvas.save(os.path.join(OUT, f'chapter1_{v}_phone.png'), optimize=True)
    print(v, 'phone preview OK', canvas.size)
