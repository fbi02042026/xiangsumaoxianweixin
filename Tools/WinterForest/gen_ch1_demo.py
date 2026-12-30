# -*- coding: utf-8 -*-
"""第一章·森林 三张地图：同素材库、不同布局与林相，证明章内不重样。

4 个形状各异的房间（圆/直/三角/月牙/不规则）+ 房间边缘之间的短通道，
树群围合成密林；地面无圆形印记，密林深、房间亮，路上与房间都有怪与成组点缀。

三阶段生成：
  1. build_layout：多变形状房间 + 短通道，最大 4-连通块收敛断言；
  2. decorate：水印黑名单 + 去邻图残片清洗；树只作外围阻挡，
     岩石/蘑菇/灌木/草叶成组点缀；SPUM 玩家与森林怪物按设计比例入场；
  3. draw_ground：纯色草地 + 密林深底 + 林荫暗斑（仅林底）+ 房间提亮 + 短通道土路。

所有元素统一脚底 y，按 (by, bx) 升序逐实例「阴影→精灵」绘制，严格近遮远。

用法： python Tools/WinterForest/gen_ch1_demo.py
输出： Temp/FreeAssetsPreview/out_ch1_demo/chapter1_{main,variantA,variantB}.png
      Assets/Resources/Map/Forest/chapter1_{main,variantA,variantB}.json（引擎关卡数据，
      格式同 WinterForest/forest_v2.json；编辑器菜单「测试/预览第一章森林地图」可看效果）
"""
import json
import math
import os
import random
from collections import deque
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
KIT = os.path.join(ROOT, "Assets", "Art", "Map", "ForestKit")
PLAYER = os.path.join(os.path.dirname(__file__), "spum_player.png")
MONSTER_DIR = os.path.join(ROOT, "Assets", "Resources", "Config", "MonsterSpriteRegistry", "1 Forest")
OUT = os.path.join(ROOT, "Temp", "FreeAssetsPreview", "out_ch1_demo")
os.makedirs(OUT, exist_ok=True)

T = 48
MARGIN = 6
W, H = 56 + MARGIN * 2, 44 + MARGIN * 2

# 水印黑名单：logo、拆字「戏/素/店」、浅色文字水印、星标，一律不入图
WM_BLACKLIST = {
    'i3_00', 'i3_01', 'i3_02', 'i3_09', 'i3_10', 'i3_11', 'i3_13', 'i3_14',
    'i2_05', 'i2_09', 'i1_04', 'i0_08', 'i0_26', 'i0_28', 'i0_29',
}

# 树（阻挡/林墙）
TREE_GREEN = ['i1_01', 'i1_03', 'i1_13', 'i0_00', 'i0_01']
TREE_PINE = ['i1_11', 'i1_16', 'i1_23', 'i0_16']
TREE_ORANGE = ['i1_06', 'i1_09', 'i1_17', 'i0_37', 'i0_38']
TREE_PINK = ['i1_14', 'i1_22', 'i0_75', 'i0_80']
TREE_DEAD = ['i1_12', 'i0_10']
MID_TREE = ['i0_03', 'i0_06', 'i0_07', 'i0_17', 'i0_18', 'i0_19', 'i0_23', 'i0_24', 'i0_25']

# 装饰点缀（非树，不阻挡）
ROCK_GREY = ['i2_00', 'i2_01', 'i2_02', 'i2_03', 'i2_06', 'i2_19', 'i2_45']
ROCK_BROWN = ['i2_10', 'i2_11', 'i2_12', 'i2_18', 'i2_20', 'i2_21', 'i2_35', 'i2_38', 'i2_39', 'i2_40', 'i2_41']
ROCK_RED = ['i2_44', 'i2_46', 'i2_47', 'i2_48', 'i2_49']
SHRUB_GREEN = ['i3_03', 'i3_12', 'i3_04', 'i3_05', 'i3_15', 'i3_16']
SHRUB_EARTH = ['i3_20', 'i3_21', 'i3_22', 'i3_25', 'i3_26']
MUSH_WHITE = ['i3_06', 'i3_07', 'i3_08']
MUSH_ORANGE = ['i3_17', 'i3_18', 'i3_19']
MUSH_PINK = ['i3_23', 'i3_24', 'i3_27']
GRASS = ['i3_04', 'i3_05', 'i3_15', 'i3_16', 'i3_25', 'i3_26']

DECOR_BY_BIAS = {
    'green': (ROCK_GREY + ROCK_BROWN, SHRUB_GREEN, MUSH_WHITE + MUSH_ORANGE),
    'orange': (ROCK_BROWN, SHRUB_EARTH + SHRUB_GREEN, MUSH_ORANGE),
    'pink': (ROCK_RED + ROCK_GREY, SHRUB_GREEN, MUSH_PINK + MUSH_WHITE),
}

# 4 个房间（形状各异：round/rect/tri/lune/irregular），坐标为含 MARGIN 的画布格
VARIANTS = {
    'main': {
        'seed': 310101,
        'clearings': [
            {'k': 'A', 'cx': 16, 'cy': 38, 'rx': 6.2, 'ry': 5.0, 'shape': 'round', 'rot': 0.2},
            {'k': 'B', 'cx': 19, 'cy': 21, 'rx': 9.9, 'ry': 8.0, 'shape': 'rect', 'rot': -0.18},
            {'k': 'C', 'cx': 35, 'cy': 19, 'rx': 12.9, 'ry': 10.8, 'shape': 'lune', 'rot': 0.35},
            {'k': 'D', 'cx': 48, 'cy': 32, 'rx': 13.8, 'ry': 11.1, 'shape': 'irregular', 'rot': -0.3},
        ],
        'chain': ['A', 'B', 'C', 'D'],
        'ground': (120, 168, 84), 'ground2': (104, 152, 74), 'dirt': (154, 138, 94),
        'patch_bias': ('green', 0.62), 'label': '第一章·主图（青翠林）',
    },
    'variantA': {
        'seed': 310202,
        'clearings': [
            {'k': 'A', 'cx': 15, 'cy': 36, 'rx': 7.6, 'ry': 7.2, 'shape': 'tri', 'rot': -0.25},
            {'k': 'B', 'cx': 25, 'cy': 20, 'rx': 10.5, 'ry': 8.4, 'shape': 'lune', 'rot': 0.4},
            {'k': 'C', 'cx': 41, 'cy': 20, 'rx': 11.1, 'ry': 8.9, 'shape': 'rect', 'rot': 0.15},
            {'k': 'D', 'cx': 51, 'cy': 35, 'rx': 13.5, 'ry': 10.8, 'shape': 'round', 'rot': -0.2},
        ],
        'chain': ['A', 'B', 'C', 'D'],
        'ground': (88, 140, 70), 'ground2': (74, 126, 60), 'dirt': (132, 112, 78),
        'patch_bias': ('orange', 0.35), 'label': '第一章·变体A（秋色林）',
    },
    'variantB': {
        'seed': 310303,
        'clearings': [
            {'k': 'A', 'cx': 16, 'cy': 36, 'rx': 5.8, 'ry': 4.6, 'shape': 'rect', 'rot': -0.12},
            {'k': 'B', 'cx': 18, 'cy': 18, 'rx': 10.5, 'ry': 8.4, 'shape': 'round', 'rot': 0.5},
            {'k': 'C', 'cx': 34, 'cy': 22, 'rx': 12.9, 'ry': 10.5, 'shape': 'lune', 'rot': -0.35},
            {'k': 'D', 'cx': 47, 'cy': 33, 'rx': 13.8, 'ry': 11.1, 'shape': 'irregular', 'rot': 0.22},
        ],
        'chain': ['A', 'B', 'C', 'D'],
        'ground': (140, 180, 96), 'ground2': (124, 164, 84), 'dirt': (166, 146, 102),
        'patch_bias': ('pink', 0.30), 'label': '第一章·变体B（樱粉林）',
    },
}


# ---------- 阶段 1：多变形状房间 + 短通道 ----------
def room_shape(c, pad=0.0):
    """返回 (x,y) -> bool，支持 round/rect/tri/lune/irregular 五种空地形状。"""
    cx, cy, rx, ry = c['cx'], c['cy'], c['rx'] + pad, c['ry'] + pad
    shape, rot = c['shape'], c['rot']
    ca, sa = math.cos(rot), math.sin(rot)
    ph = (cx * 0.37 + cy * 0.19, cy * 0.41 - cx * 0.23, cx * 0.13 + cy * 0.31)

    def inside(x, y):
        dx, dy = x - cx, y - cy
        u = (ca * dx + sa * dy) / rx
        v = (-sa * dx + ca * dy) / ry
        if shape == 'rect':
            return abs(u) ** 4 + abs(v) ** 4 <= 1.0
        if shape == 'tri':
            return v >= -0.94 + 1.62 * abs(u) and v <= 0.48
        if shape == 'lune':
            return (u * u + v * v <= 1.0 and
                    (u - 0.56) ** 2 + v * v >= 0.70 ** 2)
        a = math.atan2(v, u)
        if shape == 'irregular':
            mod = (1.0 + 0.18 * math.sin(2 * a + ph[0])
                   + 0.11 * math.sin(4 * a + ph[1])
                   + 0.07 * math.sin(7 * a + ph[2]))
        else:
            mod = 1.0 + 0.10 * math.sin(3 * a + ph[0]) + 0.06 * math.sin(5 * a + ph[1])
        return u * u + v * v <= mod * mod
    return inside


def clearing_cells(c, pad=0.0):
    inside = room_shape(c, pad)
    r = max(c['rx'], c['ry']) + pad
    return {(x, y)
            for y in range(max(0, int(c['cy'] - r * 1.3)), min(H, int(c['cy'] + r * 1.3) + 1))
            for x in range(max(0, int(c['cx'] - r * 1.3)), min(W, int(c['cx'] + r * 1.3) + 1))
            if inside(x, y)}


def bezier_points(p0, p1, p2, p3, n=48):
    pts = []
    for i in range(n + 1):
        t = i / n
        u = 1 - t
        x = u ** 3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t ** 3 * p3[0]
        y = u ** 3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t ** 3 * p3[1]
        pts.append((x, y))
    return pts


def boundary_point(cells, c, tx, ty):
    """取房间内朝目标方向最外侧的格中心，作为短通道端点（兼容月牙/三角等非凸形状）。"""
    dx, dy = tx - c['cx'], ty - c['cy']
    length = math.hypot(dx, dy)
    ux, uy = dx / length, dy / length

    def key(p):
        px, py = p[0] - c['cx'], p[1] - c['cy']
        fwd = px * ux + py * uy
        side = abs(px * (-uy) + py * ux)
        return (-round(fwd, 3), side)
    return min(cells, key=key)


def separate_rooms(cmap, clearings, iterations=60, overlap_ratio=0.04, push=0.7):
    """房间放大后自动推离：两房重叠超过小房 4% 就沿连线反向推开（并夹在画布内）。"""
    keys = list(cmap)
    for _ in range(iterations):
        moved = False
        for i in range(len(keys)):
            for j in range(i + 1, len(keys)):
                a, b = keys[i], keys[j]
                inter = clearings[a] & clearings[b]
                if not inter:
                    continue
                small = min(len(clearings[a]), len(clearings[b]))
                if len(inter) <= small * overlap_ratio:
                    continue
                ca, cb = cmap[a], cmap[b]
                dx, dy = cb['cx'] - ca['cx'], cb['cy'] - ca['cy']
                d = math.hypot(dx, dy) or 1.0
                ux, uy = dx / d, dy / d
                ca['cx'] -= ux * push
                ca['cy'] -= uy * push
                cb['cx'] += ux * push
                cb['cy'] += uy * push
                moved = True
        if not moved:
            break
        for k, c in cmap.items():
            c['cx'] = max(c['rx'] + 1, min(W - c['rx'] - 1, c['cx']))
            c['cy'] = max(c['ry'] + 1, min(H - c['ry'] - 1, c['cy']))
        clearings = {k: clearing_cells(c) for k, c in cmap.items()}
    return clearings


def build_layout(cfg):
    """4 个异形房间 + 房间边缘之间的短通道，BFS 全连通断言。"""
    rng = random.Random(cfg['seed'])
    cmap = {c['k']: c for c in cfg['clearings']}
    clearings = separate_rooms(cmap, {k: clearing_cells(c) for k, c in cmap.items()})

    paths = []
    path_cells = set()
    for ka, kb in zip(cfg['chain'], cfg['chain'][1:]):
        a, b = cmap[ka], cmap[kb]
        pa = boundary_point(clearings[ka], a, b['cx'], b['cy'])
        pb = boundary_point(clearings[kb], b, a['cx'], a['cy'])
        # 两端各向房间内延伸 1 格保证接缝连通，中间只走边界间距（短通道）
        vx, vy = pb[0] - pa[0], pb[1] - pa[1]
        ux, uy = vx / max(1.0, math.hypot(vx, vy)), vy / max(1.0, math.hypot(vx, vy))
        p0 = (pa[0] - ux * 1.0, pa[1] - uy * 1.0)
        p3 = (pb[0] + ux * 1.0, pb[1] + uy * 1.0)
        nx, ny = -uy, ux
        bend = rng.choice((-1, 0, 1)) * rng.uniform(0.3, 1.2)
        p1 = (p0[0] + (p3[0] - p0[0]) * 0.33 + nx * bend,
              p0[1] + (p3[1] - p0[1]) * 0.33 + ny * bend)
        p2 = (p0[0] + (p3[0] - p0[0]) * 0.67 + nx * bend * 0.6,
              p0[1] + (p3[1] - p0[1]) * 0.67 + ny * bend * 0.6)
        pts = bezier_points(p0, p1, p2, p3)
        paths.append(pts)
        rad = 1.65 + 0.12 * math.sin(rng.random() * 6.28)
        for i, (px, py) in enumerate(pts):
            for y in range(int(py - rad - 1), int(py + rad + 2)):
                for x in range(int(px - rad - 1), int(px + rad + 2)):
                    if 0 <= x < W and 0 <= y < H and (x - px) ** 2 + (y - py) ** 2 <= rad * rad:
                        path_cells.add((x, y))

    floor = set().union(*clearings.values()) | path_cells
    # 收敛到最大 4-连通块（剔除异形房间边缘偶发的单格孤点）
    seen = set()
    comps = []
    for s in floor:
        if s in seen:
            continue
        stack = [s]
        seen.add(s)
        comp = []
        while stack:
            x, y = stack.pop()
            comp.append((x, y))
            for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if (nx, ny) in floor and (nx, ny) not in seen:
                    seen.add((nx, ny))
                    stack.append((nx, ny))
        comps.append(comp)
    floor = set(max(comps, key=len))
    path_cells &= floor
    for k, cells in clearings.items():
        assert cells & floor, f"房间 {k} 未连通"
    return clearings, paths, path_cells, floor


# ---------- 素材清洗：去水印、去相邻图残片、保完整主体 ----------
cache_clean = {}


def _erode(mask, w, h, n):
    m = mask[:]
    for _ in range(n):
        nm = [0] * (w * h)
        for y in range(h):
            for x in range(w):
                if m[y * w + x] and all(
                    m[yy * w + xx]
                    for xx, yy in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))
                    if 0 <= xx < w and 0 <= yy < h
                ):
                    nm[y * w + x] = 1
        m = nm
    return m


def _components(mask, w, h):
    visited = bytearray(w * h)
    comps = []
    for i, v in enumerate(mask):
        if not v or visited[i]:
            continue
        q = deque([i])
        visited[i] = 1
        cells = []
        x0 = y0 = 10 ** 9
        x1 = y1 = -1
        while q:
            p = q.popleft()
            cells.append(p)
            x, y = p % w, p // w
            x0, y0, x1, y1 = min(x0, x), min(y0, y), max(x1, x), max(y1, y)
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1),
                           (1, 1), (-1, -1), (1, -1), (-1, 1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h:
                    j = ny * w + nx
                    if mask[j] and not visited[j]:
                        visited[j] = 1
                        q.append(j)
        comps.append({'cells': cells, 'n': len(cells), 'bb': (x0, y0, x1, y1)})
    comps.sort(key=lambda c: c['n'], reverse=True)
    return comps


def clean_sprite(sid):
    """去图集相邻残片：树只留最大连通域；装饰保主体多部件，回扩原 alpha 补回自然轮廓。"""
    assert sid not in WM_BLACKLIST, f"禁止使用含水印素材 {sid}"
    if sid in cache_clean:
        return cache_clean[sid]
    im = Image.open(os.path.join(KIT, sid + '.png')).convert('RGBA')
    w, h = im.size
    op = im.load()
    ap = im.split()[3].load()
    orig = [1 if ap[x, y] > 40 else 0 for y in range(h) for x in range(w)]
    is_tree = sid.startswith(('i0_', 'i1_'))
    # 腐蚀断细颈：树 2px 彻底切断邻图树冠，装饰 1px 保住细柄
    core = _erode(orig, w, h, 2 if is_tree else 1)
    comps = _components(core, w, h)
    main = comps[0]
    mx0, my0, mx1, my1 = main['bb']

    keep = bytearray(w * h)
    for c in comps:
        if c is main:
            ok = True
        elif is_tree:
            ok = False  # 树是单一主体，其余一律邻图残片
        else:
            x0, y0, x1, y1 = c['bb']
            dx = max(mx0 - x1, x0 - mx1, 0)
            dy = max(my0 - y1, y0 - my1, 0)
            # 只保留紧贴主体（<=4px）的自身部件：灌木叶簇/双石/蘑菇伞柄
            ok = (dx * dx + dy * dy <= 16 and c['n'] >= max(10, main['n'] * 0.008))
        if ok:
            for p in c['cells']:
                keep[p] = 1

    # 半透明深灰文字水印（烤在透明区的字符块，铺到地面就是深色印记）：
    # 只剔除「大部分落在主体外」的字符形连通块，主体自身的软阴影不动
    opq = [1 if op[x, y][3] > 160 else 0 for y in range(h) for x in range(w)]
    body_vis = bytearray(w * h)
    body_best = None
    for i, v in enumerate(opq):
        if not v or body_vis[i]:
            continue
        q = deque([i])
        body_vis[i] = 1
        bcells = []
        while q:
            p = q.popleft()
            bcells.append(p)
            x, y = p % w, p // w
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h:
                    j = ny * w + nx
                    if opq[j] and not body_vis[j]:
                        body_vis[j] = 1
                        q.append(j)
        if body_best is None or len(bcells) > len(body_best):
            body_best = bcells
    body_set = set(body_best)
    drop = set()

    wm_mask = [0] * (w * h)
    for y in range(h):
        for x in range(w):
            r, gg, b, a = op[x, y]
            wm_mask[y * w + x] = 1 if (25 <= a <= 160
                                      and max(r, gg, b) - min(r, gg, b) <= 32
                                      and (r + gg + b) / 3 < 165) else 0
    wvis = bytearray(w * h)
    for i, v in enumerate(wm_mask):
        if not v or wvis[i]:
            continue
        q = deque([i])
        wvis[i] = 1
        wcells = []
        x0 = y0 = 10 ** 9
        x1 = y1 = -1
        while q:
            p = q.popleft()
            wcells.append(p)
            x, y = p % w, p // w
            x0, y0, x1, y1 = min(x0, x), min(y0, y), max(x1, x), max(y1, y)
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h:
                    j = ny * w + nx
                    if wm_mask[j] and not wvis[j]:
                        wvis[j] = 1
                        q.append(j)
        bh, bw = y1 - y0 + 1, x1 - x0 + 1
        if 5 <= bh <= 40 and bw <= bh * 2.6 and len(wcells) >= 4:
            inside = sum(1 for p in wcells if p in body_set)
            if inside < len(wcells) * 0.4:  # 大部分在主体外 = 水印字
                drop.update(wcells)

    # 回扩 2px 用原始 alpha 恢复全部保留主体的自然边缘（不删高光、不改 RGB）
    out_mask = bytearray(keep)
    for p in range(w * h):
        if not keep[p]:
            continue
        x, y = p % w, p // w
        for dy in range(-2, 3):
            for dx in range(-2, 3):
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h and orig[ny * w + nx]:
                    out_mask[ny * w + nx] = 1
    for p in drop:  # 水印字块不回扩复活
        out_mask[p] = 0

    out = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    oo = out.load()
    for y in range(h):
        for x in range(w):
            if out_mask[y * w + x]:
                r, g, b, al = op[x, y]
                if al > 40:
                    oo[x, y] = (r, g, b, al)
    bb = out.split()[3].getbbox()
    if bb:
        out = out.crop(bb)
    cache_clean[sid] = out
    return out


cache_scaled = {}


def scaled(sid, th, flip=False):
    key = (sid, th, flip)
    if key not in cache_scaled:
        im = clean_sprite(sid)
        sc = th / im.height
        im = im.resize((max(4, int(round(im.width * sc))), int(th)), Image.LANCZOS)
        if flip:
            im = im.transpose(Image.FLIP_LEFT_RIGHT)
        cache_scaled[key] = im
    return cache_scaled[key]


def actor_scaled(path, th, pixel=False):
    key = ('actor', path, th, pixel)
    if key not in cache_scaled:
        im = Image.open(path).convert('RGBA')
        bb = im.split()[3].getbbox()
        if bb:
            im = im.crop(bb)
        sc = th / im.height
        res = Image.Resampling.NEAREST if pixel else Image.LANCZOS
        cache_scaled[key] = im.resize((max(4, int(round(im.width * sc))), int(th)), res)
    return cache_scaled[key]


def pick_family(rng, patch_kind, weight):
    """林相成片：同区优先主族，再按权重配少量辅族。"""
    pool = {
        'green': TREE_GREEN, 'pine': TREE_PINE, 'orange': TREE_ORANGE,
        'pink': TREE_PINK, 'dead': TREE_DEAD,
    }[patch_kind]
    if rng.random() < 0.85:
        return rng.choice(pool)
    r = rng.random()
    if r < weight:
        return rng.choice(TREE_GREEN)
    elif r < weight + 0.20:
        return rng.choice(TREE_PINE)
    elif r < weight + 0.28:
        return rng.choice(TREE_DEAD)
    return rng.choice(pool)


# ---------- 阶段 2：树群围合 + 成组点缀 + 人物入场 ----------
def decorate(clearings, paths, path_cells, floor, cfg):
    rng = random.Random(cfg['seed'] + 7)
    bias, weight = cfg['patch_bias']
    rock_pool, shrub_pool, mush_pool = DECOR_BY_BIAS[bias]

    dist = {}
    for y in range(H):
        for x in range(W):
            if (x, y) in floor:
                continue
            d = 99
            for dy in range(-8, 9):
                for dx in range(-8, 9):
                    if (x + dx, y + dy) in floor:
                        d = min(d, max(abs(dx), abs(dy)))
            dist[(x, y)] = d

    patch = {}
    for py in range(0, H // 8 + 2):
        for px in range(0, W // 10 + 2):
            r = rng.random()
            if bias == 'green':
                patch[(px, py)] = 'green' if r < 0.60 else ('pine' if r < 0.86 else 'dead')
            elif bias == 'orange':
                patch[(px, py)] = 'orange' if r < 0.50 else ('green' if r < 0.78 else ('pine' if r < 0.92 else 'dead'))
            else:
                patch[(px, py)] = 'pink' if r < 0.42 else ('green' if r < 0.72 else ('orange' if r < 0.88 else 'pine'))

    items = []
    trunks = []

    def add(gx, gy, bx, by, th, kind, key, shadow=True, blocking=False, flip=False, pixel=False):
        if blocking:
            assert (gx, gy) not in floor, f'树落入可走区 {(gx, gy)}'
        items.append((by, bx, kind, key, th, shadow, flip, pixel))

    # 2a. 树 = 外围阻挡，成簇围合，d=1 矮灌软化边界，d>=3 高树墙铺满
    for y in range(H):
        for x in range(W):
            if (x, y) in floor:
                continue
            d = dist[(x, y)]
            outer = x < 5 or y < 5 or x >= W - 5 or y >= H - 5
            cluster = 0.82 + 0.18 * math.sin(x * 0.33 + cfg['seed']) * math.cos(y * 0.29 + cfg['seed'])
            # 林墙由近及远递进：d=1 矮灌软化边界 → d=2 中树 → d>=3 高树围合
            if outer:
                prob = 0.95
            elif d >= 3:
                prob = 0.88 * cluster
            elif d == 2:
                prob = 0.68 * cluster
            else:
                prob = 0.44 * cluster
            if rng.random() > prob:
                continue
            by = y * T + T - 4 + rng.randint(-7, 7)
            cx = x * T + T // 2 + rng.randint(-12, 12)
            kind = patch[(x // 10, y // 8)]
            if d == 1:
                sid, th, shadow = rng.choice(shrub_pool + GRASS), rng.randint(22, 36), 0.0
            elif d == 2:
                sid, th, shadow = rng.choice(MID_TREE if kind != 'dead' else TREE_DEAD), rng.randint(64, 92), 0.85
            else:
                sid, th, shadow = pick_family(rng, kind, weight), rng.randint(118, 168), 1.0
            gap = 22 if d == 1 else int(th * 0.36)
            if any((cx - tx) ** 2 + (by - ty) ** 2 < gap * gap for (tx, ty) in trunks[-800:]):
                continue
            trunks.append((cx, by))
            add(x, y, cx, by, th, 'sprite', sid, shadow, blocking=True, flip=rng.random() < 0.5)

    # 2b. 装饰成组贴地：同组同族紧凑聚拢，空地中心留战斗空间，边界靠树脚软化
    def drop_group(anchor, n_min, n_max, spread=13):
        gx, gy = anchor
        if (int(gx // T), int(gy // T)) not in floor:
            return
        n = rng.randint(n_min, n_max)
        main_pool = rng.choice([rock_pool, shrub_pool, mush_pool])
        for _ in range(n):
            bx = gx + rng.randint(-spread, spread)
            by = gy + rng.randint(-spread // 2, spread // 2)
            cell = (int(bx // T), int(by // T))
            if cell not in floor:
                bx = gx + rng.randint(-7, 7)
                by = gy + rng.randint(-4, 4)
                cell = (int(bx // T), int(by // T))
            if cell not in floor:
                continue
            pool = main_pool if rng.random() < 0.82 else rng.choice([rock_pool, shrub_pool, GRASS])
            sid = rng.choice(pool)
            th = rng.randint(20, 32) if pool is not rock_pool else rng.randint(18, 28)
            # 草叶给淡影；石头/灌木/蘑菇给明显接触影，贴地不飘
            sh = 0.28 if pool is GRASS else (0.55 if pool is rock_pool else 0.45)
            add(cell[0], cell[1], bx, by, th, 'sprite', sid, sh, flip=rng.random() < 0.5)

    for rk, cells in clearings.items():
        c = next(c for c in cfg['clearings'] if c['k'] == rk)
        cx, cy = c['cx'], c['cy']
        # 装饰组数随房间大小递进：大房点缀多、小房少
        for _ in range(max(7, min(15, len(cells) // 16))):
            cand = rng.choice(tuple(cells))
            if math.hypot(cand[0] - cx, cand[1] - cy) < 3.2:
                continue
            drop_group((cand[0] * T + T // 2 + rng.randint(-6, 6),
                        cand[1] * T + T - 6 + rng.randint(-4, 4)), 3, 5, spread=13)

    # 路边点缀：沿路径隔几步一簇，贴侧不堵路
    for pts in paths:
        for i in range(5, len(pts) - 5, 4):
            px, py = pts[i]
            side = rng.choice((-1, 1))
            off = rng.uniform(1.25, 1.85) * T
            bx = px * T + side * off
            by = py * T + T - 6
            cell = (int(bx // T), int(by // T))
            if cell in floor and cell not in path_cells:
                drop_group((bx, by), 2, 3, spread=10)

    # 2c. 人物入场：SPUM 玩家 + 森林怪物（空地与路上都有）
    def pt_in(rk, dx, dy):
        c = next(c for c in cfg['clearings'] if c['k'] == rk)
        gx, gy = int(round(c['cx'] + dx)), int(round(c['cy'] + dy))
        if (gx, gy) in clearings[rk]:
            return gx, gy
        return min(clearings[rk], key=lambda p: (p[0] - gx) ** 2 + (p[1] - gy) ** 2)

    # 2c. 人物入场：玩家出生在 A（最小房）中心；怪物聚群（B/C 各一组紧凑聚集），
    #     Boss 在 D（最大房）中心。
    gx, gy = pt_in('A', 0, 0)
    add(gx, gy, gx * T + T // 2, gy * T + T - 4, 64, 'actor', PLAYER, 0.7, pixel=True)

    MONSTER_POOL = ['forest_101.png', 'forest_102.png', 'forest_104.png',
                    'forest_106.png', 'forest_108.png', 'forest_109.png', 'forest_110.png']
    clusters = [
        ('B', 3, 4, 1.0, 48, 62),
        ('C', 3, 4, 1.0, 48, 62),
        ('D', 3, 4, 1.4, 56, 64),
    ]
    for rk, n_min, n_max, spread, th_lo, th_hi in clusters:
        anchor = pt_in(rk, 0, 0)
        n = rng.randint(n_min, n_max)
        # 从锚点由近及远取格，保证组内紧凑且互不重叠
        cand = sorted(clearings[rk],
                      key=lambda p: (p[0] - anchor[0]) ** 2 + (p[1] - anchor[1]) ** 2)
        step = max(1, len(cand) // (n * 3))
        for i in range(n):
            mx, my = cand[min(i * step, len(cand) - 1)]
            th = rng.randint(th_lo, th_hi)
            add(mx, my, mx * T + T // 2, my * T + T - 4, th, 'actor',
                os.path.join(MONSTER_DIR, rng.choice(MONSTER_POOL)), 0.7)

    bx, by = pt_in('D', 0, 0)
    add(bx, by, bx * T + T // 2, by * T + T - 4, 160, 'actor',
        os.path.join(MONSTER_DIR, 'forest_112.png'), 0.7)

    # 路上也放怪（每条路中段 1 只，不贴出生空地）
    road_monsters = ['forest_101.png', 'forest_104.png', 'forest_108.png']
    for pi, pts in enumerate(paths):
        px, py = pts[int(len(pts) * 0.52)]
        gx, gy = int(px), int(py)
        if (gx, gy) in floor:
            add(gx, gy, px * T, py * T + T - 6, 50, 'actor',
                os.path.join(MONSTER_DIR, road_monsters[pi % len(road_monsters)]), 0.7)

    return items


def draw_ground(cfg, clearings, paths, floor, items):
    """连续草地 + 轻度林底 + 树冠密度场连续压暗（无圆斑）+ 空地纹理 + 房间提亮 + 淡土路。"""
    g1, dirt = cfg['ground'], cfg['dirt']
    base = Image.new('RGBA', (W * T, H * T), g1 + (255,))

    # floor 蒙版（房间亮、林内暗），过渡半径加大，边缘更缓
    dm = Image.new('L', base.size, 255)
    dmd = ImageDraw.Draw(dm)
    for x, y in floor:
        dmd.rectangle([x * T, y * T, x * T + T, y * T + T], fill=0)
    dm = dm.filter(ImageFilter.GaussianBlur(52))

    # 林底轻度压暗：floor 外统一轻微变深（疏林也保持可读）
    mild = tuple(int(c * 0.90) for c in g1)
    dark0 = Image.new('RGBA', base.size, (0, 0, 0, 0))
    d0 = ImageDraw.Draw(dark0)
    for y in range(H):
        for x in range(W):
            if (x, y) not in floor:
                d0.rectangle([x * T, y * T, x * T + T, y * T + T], fill=mild + (24,))
    dark0.putalpha(Image.composite(dark0.split()[3], Image.new('L', base.size, 0), dm))
    base.alpha_composite(dark0)

    # 树冠密度场压暗：连续渐变、无「一圈圈」圆斑印记；密林深、疏林浅，房间保持亮
    dens = Image.new('L', base.size, 0)
    dd = ImageDraw.Draw(dens)
    for by, bx, kind, key, th, shadow, flip, pixel in items:
        if kind != 'sprite' or th < 58:
            continue
        rx, ry = th * 0.80, th * 0.50
        cy = by - th * 0.22
        dd.ellipse([bx - rx, cy - ry, bx + rx, cy + ry], fill=70)
    dens = dens.filter(ImageFilter.GaussianBlur(70))
    dark = Image.new('RGBA', base.size, (14, 34, 14, 255))
    dark.putalpha(dens.point(lambda a: min(255, int(a * 1.7))))
    # 用 floor 蒙版收边：密度压暗在房间内退掉，不留印记
    dark.putalpha(Image.composite(dark.split()[3], Image.new('L', base.size, 0), dm))
    base.alpha_composite(dark)

    # 房间柔和提亮：按房间实际形状逐格铺，无随机圆斑
    light = tuple(min(255, c + 14) for c in g1)
    cl = Image.new('RGBA', base.size, (0, 0, 0, 0))
    cld = ImageDraw.Draw(cl)
    for cells in clearings.values():
        for x, y in cells:
            cld.rectangle([x * T, y * T, x * T + T, y * T + T], fill=light + (30,))
    base.alpha_composite(cl.filter(ImageFilter.GaussianBlur(26)))

    # 空地纹理（加强版可见）：棋盘微差 + 稀疏噪点 + 落叶碎屑，只在 floor 内
    tex = Image.new('RGBA', base.size, (0, 0, 0, 0))
    tgd = ImageDraw.Draw(tex)
    trng = random.Random(cfg['seed'] + 77)
    for y in range(H):
        for x in range(W):
            if (x, y) not in floor:
                continue
            v = 8 if (x + y) % 2 == 0 else -8
            n = trng.randint(-7, 7) if (x * 7 + y * 13) % 5 == 0 else 0
            col = tuple(max(0, min(255, c + v + n)) for c in light)
            tgd.rectangle([x * T, y * T, x * T + T, y * T + T], fill=col + (58,))
    # 落叶碎屑：空地内细小的深色小点，读作草间落叶而不是印记
    dark_leaf = tuple(max(0, int(c * 0.72)) for c in light)
    for _ in range(len(floor) // 9):
        gx, gy = trng.randint(0, W - 1), trng.randint(0, H - 1)
        if (gx, gy) not in floor:
            continue
        w2 = trng.randint(3, 8)
        h2 = trng.randint(2, 5)
        ox = trng.randint(4, T - 8 - w2)
        oy = trng.randint(6, T - 8 - h2)
        tgd.rectangle([gx * T + ox, gy * T + oy, gx * T + ox + w2, gy * T + oy + h2],
                      fill=dark_leaf + (46,))
    tex = tex.filter(ImageFilter.GaussianBlur(2))
    inv_dm = Image.eval(dm, lambda a: 255 - a)
    tex.putalpha(Image.composite(tex.split()[3], Image.new('L', base.size, 0), inv_dm))
    base.alpha_composite(tex)

    # 短通道淡土路：只画在房间边界之间，不穿过房间内部
    road = Image.new('RGBA', base.size, (0, 0, 0, 0))
    rd = ImageDraw.Draw(road)
    soft_dirt = tuple((dirt[i] + g1[i]) // 2 for i in range(3))
    for pts in paths:
        pix = [(x * T, y * T) for x, y in pts]
        rd.line(pix, fill=soft_dirt + (42,), width=48, joint='curve')
    base.alpha_composite(road.filter(ImageFilter.GaussianBlur(10)))
    core = Image.new('RGBA', base.size, (0, 0, 0, 0))
    cd2 = ImageDraw.Draw(core)
    for pts in paths:
        pix = [(x * T, y * T) for x, y in pts]
        cd2.line(pix, fill=dirt + (28,), width=22, joint='curve')
    base.alpha_composite(core.filter(ImageFilter.GaussianBlur(8)))
    return base


def emit_json(cfg, clearings, paths, path_cells, floor, items, vname):
    """按 forest_v2.json 口径出引擎关卡数据（Assets/Resources/Map/Forest/）。"""
    MAP_DIR = os.path.join(ROOT, "Assets", "Resources", "Map", "Forest")
    os.makedirs(MAP_DIR, exist_ok=True)

    def bb(cells):
        xs = [p[0] for p in cells]
        ys = [p[1] for p in cells]
        return [min(xs), min(ys), max(xs), max(ys)]

    floor_rows = [''.join('#' if (x, y) in floor else '.' for x in range(W))
                  for y in range(H)]
    environment = []
    for by, bx, kind, key, th, shadow, flip, pixel in items:
        if kind == 'actor':
            continue
        sid = key[:-4] if key.endswith('.png') else key
        if sid.startswith(('i0_', 'i1_')):
            tag = 'wall_tree' if th >= 118 else ('mid_tree' if th >= 58 else 'edge_shrub')
        else:
            tag = 'decor'
        environment.append({'sprite': sid, 'x': int(bx), 'y': int(by),
                            'height': int(th), 'tag': tag})
    actors = []
    spawn = goal = None
    for by, bx, kind, key, th, shadow, flip, pixel in items:
        if kind != 'actor':
            continue
        gx, gy = int(bx // T), int(by // T)
        if pixel:
            spawn = [gx, gy]
            actors.append({'name': '玩家', 'grid': [gx, gy], 'kind': 'sprite',
                          'path': 'UI/Icons/MercStand/player', 'height_px': int(th)})
        else:
            stem = key[:-4] if key.endswith('.png') else key
            goal = goal or [gx, gy]
            actors.append({'name': stem, 'grid': [gx, gy], 'kind': 'sprite',
                          'path': 'Config/MonsterSpriteRegistry/1 Forest/' + stem,
                          'height_px': int(th)})
    data = {
        'name': f'chapter1-{vname}',
        'grid': [W, H],
        'tile_px': T,
        'ground': list(cfg['ground']),
        'tile_world_unit': 1.0,
        'rooms': {k: bb(v) for k, v in clearings.items()},
        'corridors': [bb({(int(px), int(py)) for px, py in pts}) for pts in paths],
        'floor_rows': floor_rows,
        'cover_cells': sorted(list(floor - set().union(*clearings.values()))[:12]),
        'spawn': spawn,
        'goal': goal,
        'environment': environment,
        'actors': actors,
        'scale_table': {
            '小怪_px': [46, 54, 56, 62, 48], '玩家_px': 64, '精英_px': 64, 'Boss_px': 160,
            '主林墙树_px': [118, 168], '走廊边沿矮树_px': [22, 36],
            '说明': '层级：小怪 < 玩家 ≈ 精英 < Boss(2.5x) < 主林墙树',
        },
        'camera': {'ortho_size': 5.4, 'design_resolution': [720, 1280],
                   'view_tiles': [6.08, 10.8], 'margin_tiles': 6, 'margin_px': 288,
                   'cam_half_height_px': 259.2, 'no_blank_at_edges': True},
        'sprite_root': 'Art/Map/ForestKit',
        'loader_notes': '环境散件 SpriteRenderer + sortingOrder 按脚底 y；碰撞查 floor_rows；'
                        '不建物理碰撞体；精灵路径加载',
    }
    out = os.path.join(MAP_DIR, f'chapter1_{vname}.json')
    with open(out, 'w', encoding='utf-8') as f:
        json.dump(data, f, ensure_ascii=False, separators=(',', ':'))
    print('json ->', out)


def main():
    for vname, cfg in VARIANTS.items():
        clearings, paths, path_cells, floor = build_layout(cfg)
        items = decorate(clearings, paths, path_cells, floor, cfg)
        img = draw_ground(cfg, clearings, paths, floor, items)
        emit_json(cfg, clearings, paths, path_cells, floor, items, vname)

        # 统一柔和接触阴影层：贴地、略偏下、收紧模糊，读作「落在地上」；草叶也给淡影
        shadows = Image.new('RGBA', img.size, (0, 0, 0, 0))
        sd = ImageDraw.Draw(shadows)
        for by, bx, kind, key, th, shadow, flip, pixel in items:
            if not shadow:
                continue
            rx = max(4.0, th * (0.26 if kind == 'actor' else 0.30))
            ry = max(2.0, th * 0.06)
            sd.ellipse([bx - rx, by + 2 - ry, bx + rx, by + 2 + ry],
                       fill=(22, 46, 22, int(95 * shadow)))
        img.alpha_composite(shadows.filter(ImageFilter.GaussianBlur(2.4)))

        for by, bx, kind, key, th, shadow, flip, pixel in items:
            if kind == 'actor':
                sp = actor_scaled(key, int(th), pixel=pixel)
            else:
                sp = scaled(key, int(th), flip=flip)
            img.alpha_composite(sp, (int(bx - sp.width / 2), int(by - th)))

        img.convert('RGB').save(os.path.join(OUT, f'chapter1_{vname}.png'), optimize=True)
        print(vname, 'items', len(items), 'floor', len(floor),
              'clearings', {k: len(v) for k, v in clearings.items()}, 'path', len(path_cells))


if __name__ == '__main__':
    main()
