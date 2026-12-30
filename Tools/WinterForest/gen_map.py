# -*- coding: utf-8 -*-
"""雪地迷宫章节关卡 · 生成器（入库版）

用法： python Tools/WinterForest/gen_map.py
输入： Assets/Art/Map/WinterForest/*.png（57 种 CC0 风格雪林精灵，最长边已压到 256px）
输出：
  Assets/Resources/Map/WinterForest/forest_v2.json   —— 关卡数据（房间/走廊/可走网格/
                                                        环境精灵实例/角色比例/相机参数）
  Temp/FreeAssetsPreview/out_winter_v2_spum/         —— 预览图（不入库存档）

结构（68x56 格，1 格 = 48px = 1 世界单位）：
  4 个大房间 A/B/C/D（12x11 ~ 13x11）+ 3 条 4 格宽走廊（零阻挡）
  四周 6 格（288px > 相机半高 259.2px）外扩森林，玩家贴边不露白
角色比例（设计口径，px @ 48px/格）：
  小怪 46-62 < 玩家 wanjia 64 ≈ 精英 64 < Boss 160 < 主林墙树 170-205
加载口径：环境散件 SpriteRenderer + sortingOrder 按脚底 y；碰撞查 floor_rows 网格表，
  不建物理碰撞体；精灵走 Resources.Load<Sprite> 路径加载（56 字符 guid 进不了 prefab）。
"""
import os, json, random, sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
KIT = os.path.join(ROOT, "Assets", "Art", "Map", "WinterForest")
OUT_JSON = os.path.join(ROOT, "Assets", "Resources", "Map", "WinterForest", "forest_v2.json")
OUT_PREVIEW = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "out_winter_v2_spum")
os.makedirs(os.path.dirname(OUT_JSON), exist_ok=True)
os.makedirs(OUT_PREVIEW, exist_ok=True)

T = 48
MARGIN = 6
PW, PH = 56, 44
W, H = PW + MARGIN * 2, PH + MARGIN * 2
BG = (232, 253, 254, 255)

rooms_local = {
    'A': (4, 27, 15, 37),
    'B': (7, 5, 19, 15),
    'C': (30, 11, 42, 21),
    'D': (36, 29, 48, 39),
}
corridor_rects = [
    (6, 18, 9, 27), (6, 18, 15, 21), (12, 13, 15, 21),
    (18, 8, 28, 11), (25, 8, 28, 17), (25, 14, 33, 17),
    (33, 19, 36, 27), (33, 24, 43, 27), (40, 24, 43, 32),
]

def L(x): return x + MARGIN

room_cells = set()
for k, (x0, y0, x1, y1) in rooms_local.items():
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            room_cells.add((L(x), L(y)))

corridor_cells = set()
for x0, y0, x1, y1 in corridor_rects:
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            corridor_cells.add((L(x), L(y)))

floor = room_cells | corridor_cells

SNOW_PINE = ['w5_00', 'w5_01', 'w5_02', 'w5_03', 'w5_04', 'w5_05', 'w5_06']
GREEN_PINE = ['w6_00', 'w6_01', 'w6_02', 'w6_03', 'w6_04', 'w6_06', 'w6_07']
TEAL_PINE = ['w6_08', 'w6_09']
PINE_CLUSTER = ['w0_01', 'w0_02', 'w0_03', 'w0_04', 'w0_05']
DEAD_TREE = ['w0_00', 'w0_24', 'w0_26', 'w0_29', 'w0_30', 'w0_31', 'w0_32']
TWIG = ['w0_09', 'w0_10']
STUMP = ['w0_06', 'w0_08']
ICE_ROCK_BIG = ['w0_22', 'w0_33', 'w0_35', 'w1_00', 'w1_01', 'w1_02', 'w1_04']
ICE_ROCK_MID = ['w0_34', 'w1_12', 'w1_13', 'w1_14', 'w1_15', 'w0_27', 'w1_08']
CRYSTAL = ['w1_10', 'w1_11']
SNOW_MOUND = ['w1_29', 'w1_32', 'w1_33', 'w0_25', 'w1_30', 'w1_31']
SNOWMAN = ['w1_07', 'w0_21']
SKELETON = ['w1_26']

cache_src, cache_scaled = {}, {}
def load_src(path):
    if path not in cache_src:
        im = Image.open(path).convert('RGBA')
        bb = im.split()[3].getbbox()
        if bb: im = im.crop(bb)
        cache_src[path] = im
    return cache_src[path]

def scaled(path, th, nearest=False):
    key = (path, th, nearest)
    if key not in cache_scaled:
        im = load_src(path)
        sc = th / im.height
        cache_scaled[key] = im.resize((max(4, int(round(im.width * sc))), int(th)),
                                      Image.NEAREST if nearest else Image.LANCZOS)
    return cache_scaled[key]

def P(sid, th):
    return scaled(os.path.join(KIT, sid + '.png'), th, False)

def near_corridor(x, y, r=1):
    return any((x + dx, y + dy) in corridor_cells
               for dx in range(-r, r + 1) for dy in range(-r, r + 1))

rng = random.Random(20261230)
patch = {}
for cy in range(0, H // 6 + 2):
    for cx in range(0, W // 7 + 2):
        r = rng.random()
        patch[(cx, cy)] = 'snow' if r < 0.56 else ('green' if r < 0.76 else ('teal' if r < 0.88 else 'dead'))

items = []
def add(sid, bx, by, th, tag, shadow=True):
    items.append((by, sid, bx, th, tag, shadow))

trunk_pts = []
for y in range(H):
    for x in range(W):
        if (x, y) in floor:
            continue
        outer_band = x < 4 or y < 4 or x >= W - 4 or y >= H - 4
        cx = x * T + T // 2 + rng.randint(-8, 8)
        below_floor = (x, y - 1) in floor
        p = patch[(x // 7, y // 6)]

        if below_floor and near_corridor(x, y):
            if rng.random() < 0.62:
                add(rng.choice(SNOW_PINE), cx, y * T + T - 10, rng.randint(64, 86), 'corr_pine')
            continue

        if below_floor:
            r = rng.random()
            if r < 0.48:
                continue
            elif r < 0.80:
                add(rng.choice(SNOW_PINE if p != 'green' else GREEN_PINE), cx, y * T + T - 6,
                    rng.randint(58, 82), 'edge_pine')
            else:
                add(rng.choice(SNOW_MOUND), cx, y * T + T - 12, rng.randint(22, 30), 'edge_mound', shadow=False)
            continue

        prob = 0.86 if outer_band else 0.52
        if rng.random() > prob:
            continue
        by = y * T + T - 4 + rng.randint(-5, 5)
        if any((cx - tx) ** 2 + (by - ty) ** 2 < 36 * 36 for (tx, ty) in trunk_pts[-260:]):
            continue
        trunk_pts.append((cx, by))
        r = rng.random()
        if p == 'snow':
            sid, th = (rng.choice(SNOW_PINE), rng.randint(96, 134)) if r < 0.66 else \
                      ((rng.choice(GREEN_PINE), rng.randint(88, 118)) if r < 0.85 else (rng.choice(DEAD_TREE), rng.randint(88, 116)))
        elif p == 'green':
            sid, th = (rng.choice(GREEN_PINE), rng.randint(92, 126)) if r < 0.62 else \
                      ((rng.choice(SNOW_PINE), rng.randint(88, 118)) if r < 0.86 else (rng.choice(TEAL_PINE), rng.randint(90, 122)))
        elif p == 'teal':
            sid, th = (rng.choice(TEAL_PINE), rng.randint(94, 128)) if r < 0.58 else (rng.choice(SNOW_PINE), rng.randint(90, 122))
        else:
            sid, th = (rng.choice(DEAD_TREE), rng.randint(92, 124)) if r < 0.45 else (rng.choice(SNOW_PINE), rng.randint(94, 128))
        add(sid, cx, by, th, 'wall_tree')

for (x, y) in sorted(room_cells):
    if (x, y) in corridor_cells or near_corridor(x, y, 1):
        continue
    near_wall = any((x + dx, y + dy) not in floor
                    for dx in (-1, 0, 1) for dy in (-1, 0, 1) if (dx, dy) != (0, 0))
    if not near_wall:
        continue
    r = rng.random()
    cx = x * T + T // 2 + rng.randint(-8, 8)
    by = y * T + T - 8
    if r < 0.045:
        add(rng.choice(ICE_ROCK_MID), cx, by, rng.randint(22, 32), 'wall_rock')
    elif r < 0.09:
        add(rng.choice(SNOW_MOUND), cx, by, rng.randint(20, 28), 'wall_mound', shadow=False)
    elif r < 0.115:
        add(rng.choice(TWIG), cx, by, rng.randint(24, 32), 'wall_twig', shadow=False)

spawn = (L(8), L(30))
goal = (L(43), L(34))
cover_spots = [
    (L(7), L(35), 'w0_33', 42), (L(12), L(35), 'w1_01', 38), (L(13), L(33), 'w1_10', 28),
    (L(10), L(8), 'w1_00', 44), (L(16), L(12), 'w0_22', 42), (L(10), L(13), 'w1_11', 30),
    (L(36), L(14), 'w1_02', 46), (L(39), L(19), 'w0_35', 44), (L(34), L(20), 'w1_26', 40),
    (L(38), L(34), 'w0_22', 42), (L(45), L(37), 'w1_04', 40), (L(44), L(33), 'w1_07', 32),
]
cover_cells = set()
for (cx, cy, sid, th) in cover_spots:
    if (cx, cy) not in room_cells or (cx, cy) in corridor_cells or near_corridor(cx, cy, 1):
        continue
    if (cx, cy) in (spawn, goal) or (cx, cy) in cover_cells:
        continue
    cover_cells.add((cx, cy))
    add(sid, cx * T + T // 2, cy * T + T - 6, th, 'cover')

walkable = floor - cover_cells
assert not (corridor_cells & cover_cells)
for (x, y) in corridor_cells:
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            assert (x + dx, y + dy) not in cover_cells

seen = {spawn}
stack = [spawn]
while stack:
    x, y = stack.pop()
    for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
        if (nx, ny) in walkable and (nx, ny) not in seen:
            seen.add((nx, ny)); stack.append((nx, ny))
assert seen == walkable, f'不连通：{len(seen)}/{len(walkable)}'
assert goal in seen

ORTHO, ASPECT = 5.4, 720 / 1280
CAM_HALF_H_U, CAM_HALF_W_U = ORTHO, ORTHO * ASPECT
px_min = min(x for x, y in walkable) * T + T // 2
px_max = max(x for x, y in walkable) * T + T // 2
py_min = min(y for x, y in walkable) * T + T // 2
py_max = max(y for x, y in walkable) * T + T // 2
assert px_min - CAM_HALF_W_U * T >= 0 and px_max + CAM_HALF_W_U * T <= W * T
assert py_min - CAM_HALF_H_U * T >= 0 and py_max + CAM_HALF_H_U * T <= H * T

# 角色（wanjia 替换立绘 64px；敌人 forest_* 原比例；精英=玩家；Boss=2.5x）
ROOT2 = os.path.join(ROOT, "Assets", "Resources", "Config", "MonsterSpriteRegistry", "1 Forest")
SPUM = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "sprites_spum")
actors_spec = [
    {'name': '我方 wanjia', 'grid': [spawn[0], spawn[1]], 'kind': 'prefab', 'path': 'Units/wanjia', 'height_px': 64},
    {'name': '史莱姆', 'grid': [L(13), L(11)], 'kind': 'sprite', 'sprite': 'forest_101', 'height_px': 46},
    {'name': '蘑菇怪', 'grid': [L(10), L(14)], 'kind': 'sprite', 'sprite': 'forest_102', 'height_px': 54},
    {'name': '树桩怪', 'grid': [L(9), L(12)], 'kind': 'sprite', 'sprite': 'forest_104', 'height_px': 56},
    {'name': '鹰身怪', 'grid': [L(16), L(13)], 'kind': 'sprite', 'sprite': 'forest_106', 'height_px': 62},
    {'name': '冰晶怪', 'grid': [L(11), L(10)], 'kind': 'sprite', 'sprite': 'forest_108', 'height_px': 48},
    {'name': '树精(精英)', 'grid': [L(40), L(33)], 'kind': 'sprite', 'sprite': 'forest_109', 'height_px': 64},
    {'name': '石巨人(精英)', 'grid': [L(46), L(36)], 'kind': 'sprite', 'sprite': 'forest_110', 'height_px': 64},
    {'name': '赤红恶魔(Boss)', 'grid': [L(44), L(32)], 'kind': 'sprite', 'sprite': 'forest_112', 'height_px': 160},
]
for a in actors_spec:
    assert tuple(a['grid']) in walkable, f"{a['name']} 不在可走格 {a['grid']}"

data = {
    'name': 'winter-forest-v2',
    'grid': [W, H],
    'tile_px': T,
    'tile_world_unit': 1.0,
    'rooms': {k: [L(v[0]), L(v[1]), L(v[2]), L(v[3])] for k, v in rooms_local.items()},
    'corridors': [[L(a), L(b), L(c), L(d)] for a, b, c, d in corridor_rects],
    'floor_rows': [''.join('.' if (x, y) in walkable else '#' for x in range(W)) for y in range(H)],
    'cover_cells': sorted([list(c) for c in cover_cells]),
    'spawn': list(spawn),
    'goal': list(goal),
    'environment': [
        {'sprite': sid, 'x': bx, 'y': by, 'height': th, 'tag': tag}
        for (by, sid, bx, th, tag, _sh) in items
    ],
    'actors': actors_spec,
    'scale_table': {
        '小怪_px': [46, 54, 56, 62, 48],
        '玩家_wanjia_px': 64,
        '精英_px': 64,
        'Boss_px': 160,
        '主林墙树_px': [170, 205],
        '走廊边沿矮树_px': [84, 104],
        '说明': '层级：小怪 < 玩家 ≈ 精英 < Boss(2.5x) < 主林墙树',
    },
    'camera': {
        'ortho_size': ORTHO,
        'design_resolution': [720, 1280],
        'view_tiles': [round(CAM_HALF_W_U * 2, 2), round(CAM_HALF_H_U * 2, 2)],
        'margin_tiles': MARGIN,
        'margin_px': MARGIN * T,
        'cam_half_height_px': round(CAM_HALF_H_U * T, 1),
        'no_blank_at_edges': True,
    },
    'sprite_root': 'Art/Map/WinterForest',
    'loader_notes': '环境散件 SpriteRenderer + sortingOrder 按脚底 y；碰撞查 floor_rows；不建物理碰撞体；精灵 Resources.Load<Sprite> 路径加载',
}
with open(OUT_JSON, 'w', encoding='utf-8') as f:
    json.dump(data, f, ensure_ascii=False, separators=(',', ':'))
print('json ok', os.path.getsize(OUT_JSON) // 1024, 'KB; env', len(items), 'walkable', len(walkable))

# ---------- 预览渲染（不入库存档） ----------
ground_img = Image.new('RGBA', (W * T, H * T), BG)
gd = ImageDraw.Draw(ground_img)
grng = random.Random(777)
for _ in range(900):
    gx, gy = grng.randint(0, W * T), grng.randint(0, H * T)
    rw, rh = grng.randint(40, 150), grng.randint(24, 80)
    col = (220, 244, 248, 255) if grng.random() < 0.6 else (242, 254, 255, 255)
    gd.ellipse([gx - rw, gy - rh, gx + rw, gy + rh], fill=col)

img = ground_img.copy()
draw_list = [(by, sid, bx, th) for (by, sid, bx, th, tag, sh) in items]
for a in actors_spec:
    draw_list.append((a['grid'][1] * T + T - 4, 'spum:' + (a.get('sprite') or 'wanjia'), a['grid'][0] * T + T // 2, a['height_px']))
draw_list.sort(key=lambda t: t[0])
sh = Image.new('RGBA', img.size, (0, 0, 0, 0))
sd = ImageDraw.Draw(sh)
for by, key, bx, th in draw_list:
    if not key.startswith('spum:'):
        sd.ellipse([bx - th * 0.30, by - 5, bx + th * 0.30, by + 5], fill=(120, 160, 180, 50))
img.alpha_composite(sh)
for by, key, bx, th in draw_list:
    if key.startswith('spum:'):
        src = os.path.join(SPUM, key.split(':', 1)[1] + '.png') if key.split(':', 1)[1] != 'wanjia' else os.path.join(SPUM, 'wanjia.png')
        if not os.path.exists(src):
            src = os.path.join(ROOT2, key.split(':', 1)[1] + '.png')  # 敌人回退到项目原图
        sp = scaled(src, th, True)
    else:
        sp = P(key, int(round(th)))
    img.alpha_composite(sp, (int(round(bx - sp.width / 2)), int(round(by - th))))
img.convert('RGB').save(os.path.join(OUT_PREVIEW, 'winter_v2_preview.png'), optimize=True)
print('preview ok', img.size)
