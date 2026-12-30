# -*- coding: utf-8 -*-
"""第一章·森林 三张地图演示：同素材库、不同布局与配色，证明章内不重样。
用法： python Tools/WinterForest/gen_ch1_demo.py
输出： Temp/FreeAssetsPreview/out_ch1_demo/chapter1_{main,variantA,variantB}.png
"""
import os, json, random
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
KIT = os.path.join(ROOT, "Assets", "Art", "Map", "ForestKit")
OUT = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "out_ch1_demo")
os.makedirs(OUT, exist_ok=True)

T = 48
MARGIN = 6
W, H = 56 + MARGIN * 2, 44 + MARGIN * 2

# ForestKit 精灵（绿底套件抠图，i1 大树/松树/橙树/粉树/枯树，i2 岩石，i0 小树，i3 灌木蘑菇）
TREE_GREEN = ['i1_00', 'i1_01', 'i1_03', 'i1_13', 'i1_11', 'i1_16', 'i1_23']
TREE_PINE = ['i1_11', 'i1_16', 'i1_23']
TREE_ORANGE = ['i1_06', 'i1_09', 'i1_17']
TREE_PINK = ['i1_14', 'i1_22']
TREE_DEAD = ['i1_12']
SMALL_TREE = ['i0_00', 'i0_01', 'i0_03', 'i0_04', 'i0_06', 'i0_07', 'i0_09', 'i0_10',
              'i0_12', 'i0_13', 'i0_14', 'i0_15', 'i0_16', 'i0_17', 'i0_19', 'i0_20',
              'i0_21', 'i0_22', 'i0_23', 'i0_25', 'i0_26', 'i0_27', 'i0_28', 'i0_29',
              'i0_30', 'i0_31', 'i0_32', 'i0_33', 'i0_34', 'i0_35', 'i0_36', 'i0_37',
              'i0_38', 'i0_39', 'i0_40', 'i0_41', 'i0_42', 'i0_43', 'i0_44', 'i0_45',
              'i0_46', 'i0_47', 'i0_48', 'i0_49', 'i0_50', 'i0_51', 'i0_52', 'i0_53']
ROCK = ['i2_00', 'i2_01', 'i2_02', 'i2_03', 'i2_04', 'i2_05', 'i2_06']
BUSH = ['i3_%02d' % k for k in range(29)]

cache_src, cache_scaled = {}, {}
def load_src(path):
    if path not in cache_src:
        im = Image.open(path).convert('RGBA')
        bb = im.split()[3].getbbox()
        if bb: im = im.crop(bb)
        cache_src[path] = im
    return cache_src[path]

def scaled(sid, th):
    key = (sid, th)
    if key not in cache_scaled:
        im = load_src(os.path.join(KIT, sid + '.png'))
        sc = th / im.height
        cache_scaled[key] = im.resize((max(4, int(round(im.width * sc))), int(th)), Image.LANCZOS)
    return cache_scaled[key]

VARIANTS = {
    'main': {
        'seed': 310101, 'rooms': [{'k': 'A', 'r': (4, 27, 15, 37)},
                                  {'k': 'B', 'r': (7, 5, 19, 15)},
                                  {'k': 'C', 'r': (30, 11, 42, 21)},
                                  {'k': 'D', 'r': (36, 29, 48, 39)}],
        'corridors': [(6, 18, 9, 27), (6, 18, 15, 21), (12, 13, 15, 21),
                      (18, 8, 28, 11), (25, 8, 28, 17), (25, 14, 33, 17),
                      (33, 19, 36, 27), (33, 24, 43, 27), (40, 24, 43, 32)],
        'ground': (120, 168, 84), 'ground2': (104, 152, 74),
        'patch_bias': ('green', 0.62), 'label': '第一章·主图（青翠林）',
    },
    'variantA': {
        'seed': 310202, 'rooms': [{'k': 'A', 'r': (2, 24, 14, 35)},
                                  {'k': 'B', 'r': (20, 4, 33, 14)},
                                  {'k': 'C', 'r': (28, 16, 47, 26)},
                                  {'k': 'D', 'r': (38, 30, 53, 41)}],
        'corridors': [(4, 18, 7, 24), (4, 18, 12, 21), (9, 12, 12, 21),
                      (22, 6, 31, 9), (28, 6, 31, 14), (28, 11, 36, 14),
                      (35, 22, 38, 30), (35, 26, 46, 30), (42, 26, 46, 35)],
        'ground': (88, 140, 70), 'ground2': (74, 126, 60),
        'patch_bias': ('orange', 0.35), 'label': '第一章·变体A（秋色林）',
    },
    'variantB': {
        'seed': 310303, 'rooms': [{'k': 'A', 'r': (6, 26, 17, 36)},
                                  {'k': 'B', 'r': (24, 6, 36, 16)},
                                  {'k': 'C', 'r': (10, 8, 22, 18)},
                                  {'k': 'D', 'r': (40, 28, 52, 38)}],
        'corridors': [(8, 18, 11, 26), (8, 18, 15, 21), (12, 13, 15, 21),
                      (26, 8, 35, 11), (32, 8, 35, 15), (32, 12, 39, 15),
                      (22, 18, 25, 28), (22, 22, 32, 28), (28, 22, 32, 33)],
        'ground': (140, 180, 96), 'ground2': (124, 164, 84),
        'patch_bias': ('pink', 0.30), 'label': '第一章·变体B（樱粉林）',
    },
}

def L(x): return x + MARGIN

for vname, cfg in VARIANTS.items():
    rng = random.Random(cfg['seed'])
    rooms = cfg['rooms']; corridors = cfg['corridors']
    floor = set()
    for rm in rooms:
        x0, y0, x1, y1 = rm['r']
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                floor.add((L(x), L(y)))
    corr = set()
    for x0, y0, x1, y1 in corridors:
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                corr.add((L(x), L(y)))
    floor |= corr

    bg1, bg2 = cfg['ground'], cfg['ground2']
    img = Image.new('RGBA', (W * T, H * T), bg1 + (255,))
    gd = ImageDraw.Draw(img)
    grng = random.Random(cfg['seed'] + 99)
    for _ in range(900):
        gx, gy = grng.randint(0, W * T), grng.randint(0, H * T)
        rw, rh = grng.randint(40, 150), grng.randint(24, 80)
        gd.ellipse([gx - rw, gy - rh, gx + rw, gy + rh],
                   fill=bg2 + (255,) if grng.random() < 0.6 else tuple(min(255, c + 18) for c in bg2) + (255,))

    bias = cfg['patch_bias'][0]
    items = []
    trunk_pts = []
    for y in range(H):
        for x in range(W):
            if (x, y) in floor:
                continue
            outer = x < 4 or y < 4 or x >= W - 4 or y >= H - 4
            cx = x * T + T // 2 + rng.randint(-8, 8)
            below = (x, y - 1) in floor
            near_corr = any((x + dx, y + dy) in corr
                           for dx in range(-1, 2) for dy in range(-1, 2))
            if below and near_corr:
                if rng.random() < 0.6:
                    sid = rng.choice(TREE_PINE if bias == 'green' else SMALL_TREE)
                    items.append((y * T + T - 10, sid, cx, rng.randint(60, 84)))
                continue
            if below:
                r = rng.random()
                if r < 0.45:
                    continue
                if r < 0.8:
                    sid = rng.choice(TREE_GREEN if bias != 'orange' else TREE_ORANGE)
                    items.append((y * T + T - 6, sid, cx, rng.randint(54, 78)))
                else:
                    sid = rng.choice(BUSH)
                    items.append((y * T + T - 10, sid, cx, rng.randint(24, 34)))
                continue
            prob = 0.84 if outer else 0.5
            if rng.random() > prob:
                continue
            by = y * T + T - 4 + rng.randint(-5, 5)
            if any((cx - tx) ** 2 + (by - ty) ** 2 < 36 * 36 for (tx, ty) in trunk_pts[-260:]):
                continue
            trunk_pts.append((cx, by))
            r = rng.random()
            if bias == 'green':
                pool = TREE_GREEN if r < 0.66 else (TREE_PINE if r < 0.85 else TREE_DEAD)
            elif bias == 'orange':
                pool = TREE_ORANGE if r < 0.5 else (TREE_GREEN if r < 0.8 else (TREE_PINE if r < 0.92 else TREE_DEAD))
            else:
                pool = TREE_PINK if r < 0.4 else (TREE_GREEN if r < 0.75 else (TREE_ORANGE if r < 0.9 else TREE_DEAD))
            th = rng.randint(84, 128) if bias != 'pink' else rng.randint(80, 120)
            items.append((by, rng.choice(pool), cx, th))
    items.sort(key=lambda t: t[0])
    sh = Image.new('RGBA', img.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(sh)
    for by, sid, bx, th in items:
        sd.ellipse([bx - th * 0.3, by - 5, bx + th * 0.3, by + 5], fill=(40, 80, 40, 55))
    img.alpha_composite(sh)
    for by, sid, bx, th in items:
        sp = scaled(sid, int(th))
        img.alpha_composite(sp, (int(bx - sp.width / 2), int(by - th)))
    img.convert('RGB').save(os.path.join(OUT, f'chapter1_{vname}.png'), optimize=True)
    print(vname, 'env', len(items), 'floor', len(floor))
