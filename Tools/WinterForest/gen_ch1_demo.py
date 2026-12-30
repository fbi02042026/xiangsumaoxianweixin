# -*- coding: utf-8 -*-
"""第一章·森林 地图生成器 v2（房间优先设计）

设计原则（俯视角地图设计通则）：
1. 先定房间 blockout，再铺装饰；走廊必须真正连通（BFS 断言）。
2. 房间翻倍（~24x20 格），留足移动空间；掩体聚堆不撒匀。
3. 装饰多样化：路径带 / 岩石群 / 灌木丛 / 花簇，按房间主题分配，杜绝满屏只有树。
4. 死胡同尽头放兴趣点；主路 4 格宽。

用法： python Tools/WinterForest/gen_ch1_demo.py
输出： Temp/FreeAssetsPreview/out_ch1_demo/chapter1_{main,variantA,variantB}.png
"""
import os, math, random, json
from collections import deque
from PIL import Image, ImageDraw

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
KIT = os.path.join(ROOT, "Assets", "Art", "Map", "ForestKit")
OUT = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "out_ch1_demo")
os.makedirs(OUT, exist_ok=True)

T = 48
MARGIN = 6
W, H = 128 + MARGIN * 2, 92 + MARGIN * 2   # 可玩区 128x92

TREE_GREEN = ['i1_00', 'i1_01', 'i1_03', 'i1_13', 'i1_11', 'i1_16', 'i1_23']
TREE_PINE = ['i1_11', 'i1_16', 'i1_23']
TREE_ORANGE = ['i1_06', 'i1_09', 'i1_17']
TREE_PINK = ['i1_14', 'i1_22']
TREE_DEAD = ['i1_12']
SMALL_TREE = ['i0_%02d' % k for k in range(124)]
ROCK = ['i2_%02d' % k for k in range(52)]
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

# ---------- 房间 blockout（~24x20，翻倍） ----------
VARIANTS = {
    'main': {
        'seed': 410101, 'label': '第一章·主图（青翠林）',
        'ground': (120, 168, 84), 'ground2': (104, 152, 74), 'bias': 'green',
        'rooms': {'A': (6, 60, 29, 79), 'B': (40, 6, 63, 25), 'C': (88, 30, 111, 49), 'D': (96, 62, 119, 81)},
        'corridors': [(14, 26, 17, 60), (14, 22, 40, 25), (58, 22, 61, 40),
                      (58, 36, 88, 39), (100, 40, 103, 62)],
    },
    'variantA': {
        'seed': 410202, 'label': '第一章·变体A（秋色林）',
        'ground': (150, 130, 74), 'ground2': (134, 116, 64), 'bias': 'orange',
        'rooms': {'A': (4, 52, 27, 71), 'B': (56, 8, 79, 27), 'C': (86, 44, 109, 63), 'D': (98, 66, 121, 85)},
        'corridors': [(12, 26, 15, 52), (12, 22, 56, 25), (74, 24, 77, 48),
                      (74, 44, 86, 47), (100, 48, 103, 66)],
    },
    'variantB': {
        'seed': 410303, 'label': '第一章·变体B（樱粉林）',
        'ground': (168, 150, 120), 'ground2': (150, 134, 104), 'bias': 'pink',
        'rooms': {'A': (10, 58, 33, 77), 'B': (52, 10, 75, 29), 'C': (82, 36, 105, 55), 'D': (90, 64, 113, 83)},
        'corridors': [(19, 30, 22, 58), (22, 26, 52, 29), (70, 30, 73, 44),
                      (70, 40, 82, 43), (96, 44, 99, 64)],
    },
}

def L(x): return x + MARGIN

for vname, cfg in VARIANTS.items():
    rng = random.Random(cfg['seed'])
    rooms, corridors = cfg['rooms'], cfg['corridors']
    floor = set()
    for (x0, y0, x1, y1) in rooms.values():
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                floor.add((L(x), L(y)))
    corr = set()
    for (x0, y0, x1, y1) in corridors:
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                corr.add((L(x), L(y)))
    floor |= corr

    # ---- 连通性断言：走廊必须真的把房间连起来 ----
    seen = {next(iter(floor))}; q = deque(seen)
    while q:
        x, y = q.popleft()
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if (nx, ny) in floor and (nx, ny) not in seen:
                seen.add((nx, ny)); q.append((nx, ny))
    assert seen == floor, f'{vname} 断连 {len(floor - seen)} 格'

    # ---- 1. 地面：林下加深 vs 房间空地亮色，拉开对比 ----
    forest_col = tuple(int(c * 0.5) for c in cfg['ground'])          # 林下地面（深）
    img = Image.new('RGBA', (W * T, H * T), forest_col + (255,))
    gd = ImageDraw.Draw(img)
    for (x0, y0, x1, y1) in rooms.values():                        # 房间空地（亮）
        gd.rectangle([L(x0) * T, L(y0) * T, L(x1) * T + T, L(y1) * T + T],
                     fill=cfg['ground'] + (255,))
    path_col = tuple(max(0, c - 22) for c in cfg['ground']) + (255,)  # 走廊路径带（中间调）
    for (x0, y0, x1, y1) in corridors:
        gd.rectangle([L(x0) * T, L(y0) * T, L(x1) * T + T, L(y1) * T + T], fill=path_col)
    gcol2 = cfg['ground2']
    fcol_d = tuple(max(0, c - 14) for c in forest_col) + (255,)     # 林下暗斑
    fcol_l = tuple(min(255, c + 14) for c in forest_col) + (255,)    # 林下亮斑
    grng = random.Random(cfg['seed'] + 99)
    for _ in range(1600):                                            # 林下斑驳质感（只画林下）
        gx, gy = grng.randint(0, W * T), grng.randint(0, H * T)
        if (gx // T, gy // T) in floor:
            continue
        rw, rh = grng.randint(40, 150), grng.randint(24, 80)
        gd.ellipse([gx - rw, gy - rh, gx + rw, gy + rh],
                   fill=fcol_d if grng.random() < 0.6 else fcol_l)
    for _ in range(220):                                            # 房间空地草斑（亮调）
        gx, gy = grng.randint(0, W * T), grng.randint(0, H * T)
        if (gx // T, gy // T) not in floor:
            continue
        rw, rh = grng.randint(30, 90), grng.randint(18, 50)
        gd.ellipse([gx - rw, gy - rh, gx + rw, gy + rh],
                   fill=tuple(min(255, c + 12) for c in cfg['ground']) + (255,))

    # ---- 2. 装饰（林墙 + 房间主题聚堆） ----
    bias = cfg['bias']
    def tree_pool(r):
        if bias == 'green':
            return TREE_GREEN if r < 0.66 else (TREE_PINE if r < 0.85 else TREE_DEAD)
        if bias == 'orange':
            return TREE_ORANGE if r < 0.5 else (TREE_GREEN if r < 0.8 else (TREE_PINE if r < 0.92 else TREE_DEAD))
        return TREE_PINK if r < 0.4 else (TREE_GREEN if r < 0.75 else (TREE_ORANGE if r < 0.9 else TREE_DEAD))

    items = []
    def add(sid, bx, by, th, tag):
        items.append((by, sid, bx, th, tag))

    trunk_pts = []
    for y in range(H):
        for x in range(W):
            if (x, y) in floor:
                continue
            outer = x < 5 or y < 5 or x >= W - 5 or y >= H - 5
            cx = x * T + T // 2 + rng.randint(-8, 8)
            below = (x, y - 1) in floor
            near_corr = any((x + dx, y + dy) in corr for dx in range(-1, 2) for dy in range(-1, 2))
            if below and near_corr:
                if rng.random() < 0.6:
                    add(rng.choice(TREE_PINE if bias == 'green' else SMALL_TREE), cx, y * T + T - 10,
                        rng.randint(64, 88), 'corr_pine')
                continue
            if below:
                r = rng.random()
                if r < 0.5:
                    continue
                if r < 0.82:
                    add(rng.choice(TREE_GREEN if bias != 'orange' else TREE_ORANGE), cx, y * T + T - 6,
                        rng.randint(56, 82), 'edge_tree')
                else:
                    add(rng.choice(BUSH), cx, y * T + T - 10, rng.randint(26, 36), 'edge_bush')
                continue
            if rng.random() > (0.84 if outer else 0.5):
                continue
            by = y * T + T - 4 + rng.randint(-5, 3)   # 抖动夹紧，脚底不越出本格（防落进邻格走廊）
            if any((cx - tx) ** 2 + (by - ty) ** 2 < 40 * 40 for (tx, ty) in trunk_pts[-300:]):
                continue
            trunk_pts.append((cx, by))
            add(rng.choice(tree_pool(rng.random())), cx, by, rng.randint(88, 132), 'wall_tree')

    def cluster(ccx, ccy, pool, n, th_range, tag, spread=3.2):
        """ccx/ccy 为格坐标；聚堆在像素空间运算，落点折算回格排除走廊。"""
        px0, py0 = ccx * T, ccy * T
        for _ in range(n):
            ang = rng.random() * 6.283
            d = rng.randint(0, 60) * spread          # 像素偏移，半径 ~4 格
            bx = int(px0 + d * math.cos(ang))
            by = int(py0 + d * math.sin(ang))
            if not (0 <= bx < W * T and 0 <= by < H * T):
                continue
            if (bx // T, by // T) in corr:            # 走廊零阻挡
                continue
            add(rng.choice(pool), bx, by, rng.randint(*th_range), tag)

    room_rects = {k: (L(v[0]), L(v[1]), L(v[2]), L(v[3])) for k, v in rooms.items()}
    for k, (x0, y0, x1, y1) in room_rects.items():
        rcx, rcy = (x0 + x1) // 2, (y0 + y1) // 2
        if k == 'A':   # 营地：岩石群 + 灌木丛 + 树列
            cluster(rcx - 5, rcy, ROCK, 7, (30, 46), 'rock_cluster')
            cluster(rcx + 5, rcy - 3, BUSH, 6, (26, 38), 'bush_cluster')
            for i in range(5):
                add(rng.choice(SMALL_TREE), (rcx - 6 + i * 3) * T, (rcy + 5) * T,
                    rng.randint(60, 84), 'camp_tree')
        elif k == 'B':  # 果林：树丛 + 花灌木
            for cx, cy in [(rcx - 6, rcy - 3), (rcx + 5, rcy + 2), (rcx, rcy + 4)]:
                cluster(cx, cy, TREE_GREEN, 4, (70, 100), 'grove_cluster')
            cluster(rcx + 2, rcy - 4, BUSH, 5, (24, 34), 'flower_bush')
        elif k == 'C':  # 岩园：石阵 + 石堆
            for ang_i in range(6):
                a = ang_i * 1.047
                cluster(int(rcx + 4 * math.cos(a)), int(rcy + 3 * math.sin(a)), ROCK, 3, (34, 52), 'stone_ring')
            cluster(rcx - 2, rcy + 3, ROCK, 5, (28, 42), 'rock_cluster')
        else:           # 竞技场：中央空地 + 石圈 + 枯树门
            for ang_i in range(8):
                a = ang_i * 0.785
                cluster(int(rcx + 5 * math.cos(a)), int(rcy + 4 * math.sin(a)), ROCK, 2, (40, 58), 'arena_stone')
            add(rng.choice(TREE_DEAD), (rcx - 8) * T, rcy * T, 92, 'arena_gate')

    # ---- 3. 渲染 ----
    items.sort(key=lambda t: t[0])
    sh = Image.new('RGBA', img.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(sh)
    for by, sid, bx, th, tag in items:
        sd.ellipse([bx - th * 0.28, by - 5, bx + th * 0.28, by + 5], fill=(40, 80, 40, 55))
    img.alpha_composite(sh)
    for by, sid, bx, th, tag in items:
        sp = scaled(sid, int(th))
        img.alpha_composite(sp, (int(bx - sp.width / 2), int(by - th)))

    # ---- 4. 角色 ----
    ROOT2 = os.path.join(ROOT, "Assets", "Resources", "Config", "MonsterSpriteRegistry", "1 Forest")
    SPUM = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "sprites_spum")
    rA = rooms['A']
    spawn = (L((rA[0] + rA[2]) // 2), L((rA[1] + rA[3]) // 2))
    assert spawn in floor
    actors = [('hero', spawn, os.path.join(SPUM, 'wanjia.png'), 64)]
    plan = [('B', [('forest_101', 46), ('forest_102', 54)]),
            ('C', [('forest_104', 56), ('forest_106', 62), ('forest_108', 48)]),
            ('D', [('forest_109', 64), ('forest_110', 64), ('forest_112', 160)])]
    for k, monsters in plan:
        x0, y0, x1, y1 = room_rects[k]
        cells = [(x0 + 4, y0 + 4), (x1 - 4, y0 + 4), (x1 - 5, y1 - 4)]
        for (f, h), (cx, cy) in zip(monsters, cells):
            if (cx, cy) in floor and (cx, cy) != spawn:
                actors.append((k, (cx, cy), os.path.join(ROOT2, f + '.png'), h))
    act = sorted([(gy * T + T - 4, path, gx * T + T // 2, th) for _, (gx, gy), path, th in actors])
    ash = Image.new('RGBA', img.size, (0, 0, 0, 0))
    ad = ImageDraw.Draw(ash)
    for by, path, bx, th in act:
        ad.ellipse([bx - th * 0.18, by - 4, bx + th * 0.18, by + 5], fill=(30, 60, 30, 70))
    img.alpha_composite(ash)
    for by, path, bx, th in act:
        im = Image.open(path).convert('RGBA')
        bb = im.split()[3].getbbox()
        if bb: im = im.crop(bb)
        sc = th / im.height
        sp = im.resize((max(2, int(round(im.width * sc))), int(th)), Image.NEAREST)
        img.alpha_composite(sp, (int(bx - sp.width / 2), int(by - th)))

    # ---- 5. JSON 导出（先落 Temp，布局确认后再入库 Assets/Resources/Map/Forest/） ----
    floor_rows = [''.join('#' if (x, y) in floor else '.' for x in range(W)) for y in range(H)]
    goal = ((room_rects['D'][0] + room_rects['D'][2]) // 2,
            (room_rects['D'][1] + room_rects['D'][3]) // 2)
    data = {
        'name': f'chapter1-{vname}-v2',
        'grid': [W, H],
        'tile_px': T,
        'tile_world_unit': 1.0,
        'rooms': {k: [L(v[0]), L(v[1]), L(v[2]), L(v[3])] for k, v in rooms.items()},
        'corridors': [[L(c[0]), L(c[1]), L(c[2]), L(c[3])] for c in corridors],
        'floor_rows': floor_rows,
        'cover_cells': [[bx // T, by // T] for by, sid, bx, th, tag in items
                        if (bx // T, by // T) in floor],
        'spawn': list(spawn),
        'goal': list(goal),
        'environment': [{'sprite': sid, 'x': bx // T, 'y': by // T, 'height': th, 'tag': tag}
                        for by, sid, bx, th, tag in items],
        'scale_table': {
            '小怪_px': [46, 54, 56, 62, 48], '玩家_wanjia_px': 64, '精英_px': 64,
            'Boss_px': 160, '主林墙树_px': [88, 132], '走廊边沿矮树_px': [64, 88],
            '说明': '层级：小怪 < 玩家 ≈ 精英 < Boss(2.5x) < 主林墙树；第二章起墙树可加大到 170-205',
        },
        'camera': {'ortho_size': 5.4, 'design_resolution': [720, 1280],
                   'view_tiles': [6.08, 10.8], 'margin_tiles': 6, 'margin_px': 288,
                   'cam_half_height_px': 259.2, 'no_blank_at_edges': True},
        'sprite_root': 'Art/Map/ForestKit',
        'loader_notes': '环境散件 SpriteRenderer + sortingOrder 按脚底 y；碰撞查 floor_rows；不建物理碰撞体；精灵 Resources.Load<Sprite> 路径加载',
    }
    # actors 列表（角色部分在渲染时已算好 act，这里重建结构化数据）
    actors_json = [{'name': '我方 wanjia', 'grid': list(spawn), 'kind': 'prefab',
                    'path': 'Units/wanjia', 'height_px': 64}]
    for k, monsters in plan:
        x0, y0, x1, y1 = room_rects[k]
        cells = [(x0 + 4, y0 + 4), (x1 - 4, y0 + 4), (x1 - 5, y1 - 4)]
        for (f, h), (cx, cy) in zip(monsters, cells):
            if (cx, cy) in floor and (cx, cy) != spawn:
                actors_json.append({'name': k, 'grid': [cx, cy], 'kind': 'sprite',
                                    'sprite': f, 'height_px': h})
    data['actors'] = actors_json
    with open(os.path.join(OUT, f'chapter1_{vname}.json'), 'w', encoding='utf-8') as fp:
        json.dump(data, fp, ensure_ascii=False, separators=(',', ':'))
    print(vname, 'floor', len(floor), 'env', len(items), 'actors', len(act), 'json OK')
