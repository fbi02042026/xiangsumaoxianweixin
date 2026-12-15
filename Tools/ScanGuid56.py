# -*- coding: utf-8 -*-
"""
团结 56 字符 GUID 只读诊断器（2026-12-15 口径收口）

口径：
  - 56 字符 Base64（末尾带 `=`，解码 41 字节）是**团结引擎原生 `.meta` 合法标识**，
    不是非法 / 脏数据 / 损坏。团结给新导入、原本没有 `.meta` 的资源自动签发；
    从 Unity 带 `.meta` 进来的资源保留 hex32，两种格式并存属正常。
  - 本脚本只做**只读诊断**：统计 hex32 / 56 字符 / 其它形态，并列出 56 字符里
    被 prefab/scene/asset 引用的情况（真正要关注的是引用，不是形态本身）。
  - 不扫描告警、不修、不写回、不换发 hex32；`--apply` 批量换发已停用。
  - 唯一要防的是「原本 hex32 且被引用的资源被改写成 56」→ 用 Tools/Guid56Guard.py。

历史说明：2026-09-28 性能修复保留（全量只读一遍再按字符段比对）。
"""
import os, re, sys, io, time, shutil, random
sys.stdout.reconfigure(encoding='utf-8')

# 仓库根：优先按脚本自身位置推导（换机 / 换盘符也能跑），推导不出来再退回本机硬编码路径。
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
if not os.path.isdir(os.path.join(ROOT, 'Assets')):
    ROOT = r'Y:\PixelAdventureTown'
if '--apply' in sys.argv:
    print('已停用 --apply：按 2026-12-15 口径收口，56 字符是团结原生合法格式，不再批量换发 hex32。')
    print('本脚本现在只做只读诊断；提交前不再需要跑它。')
    sys.exit(2)
APPLY = False

HEX32 = re.compile(r'^[0-9a-f]{32}$')
# 连续 56 个以上“GUID/Base64 字符”，用来把引用扫描从「每个 guid 全量重扫一遍」压成「全量只读一遍」。
GUID_RUN = re.compile(r'[0-9A-Za-z+/=]{56,}')
ASSET_EXT = ('.prefab', '.unity', '.asset')

def read_guid(meta_path):
    try:
        for line in io.open(meta_path, encoding='utf-8', errors='replace'):
            m = re.match(r'^\s*guid:\s*(\S+)', line)
            if m:
                return m.group(1)
    except Exception:
        return None
    return None

def _list_asset_files():
    """全部可能持有资源引用的文件（prefab / scene / asset），只枚举一次。"""
    out = []
    for dp, dn, fn in os.walk(os.path.join(ROOT, 'Assets')):
        for f in fn:
            if f.endswith(ASSET_EXT):
                out.append(os.path.join(dp, f))
    return out

def count_refs(guids):
    """一次性读完 prefab/scene/asset，返回 {guid: 被多少个文件引用}。

    与原实现（对每个 guid 重新 os.walk + 全量读盘）**判定结果等价**：
    任何一次「子串命中」必然落在某个长度 ≥56 的同类字符连续段里，所以先切段再比对，
    不会漏报；也不会因为共用一次读盘而多报。
    """
    hits = dict((g, 0) for g in guids)
    gset = set(guids)
    for fp in _list_asset_files():
        try:
            t = io.open(fp, encoding='utf-8', errors='replace').read()
        except Exception:
            continue
        runs = set(GUID_RUN.findall(t))
        if not runs:
            continue
        matched = set(runs & gset)          # 整段就是一个 guid 的情况（绝大多数）
        for r in runs:
            if len(r) == 56:
                continue
            for g in guids:                 # 更长段里再找子串，保证不漏
                if g in r:
                    matched.add(g)
        for g in matched:
            hits[g] += 1
    return hits

# 1) 扫全工程 .meta
t0 = time.time()
b56, hexn, other = {}, 0, []
for dp, dn, fn in os.walk(os.path.join(ROOT, 'Assets')):
    for f in fn:
        if not f.endswith('.meta'):
            continue
        p = os.path.join(dp, f)
        g = read_guid(p)
        if g is None:
            continue
        if HEX32.match(g):
            hexn += 1
        elif len(g) == 56:
            b56[g] = p[:-5]
        else:
            other.append((len(g), p[:-5]))

print('=' * 68)
print('团结 GUID 只读诊断   模式: REPORT（只读，不写盘）')
print('=' * 68)
print('hex32 合法: %d    56字符(团结原生格式，合法): %d    其它形态: %d' % (hexn, len(b56), len(other)))
print('meta 扫描耗时: %.2fs' % (time.time() - t0))

if not b56:
    print('\n没有 56 字符的 .meta guid。')
    sys.exit(0)

# 2) 列出 56 字符里被引擎引用的情况（引用才是风险，不是形态）
print('\n=== 56 字符 Base64（团结原生 .meta 合法标识，不转换、不换发）===')
print('[扫描] 正在统计引用（prefab/scene/asset 只读一遍）...')
_t_ref = time.time()
_refs = count_refs(list(b56.keys()))
print('[扫描] 引用统计完成，耗时 %.2fs' % (time.time() - _t_ref))
by_dir = {}
safe, risky = [], []
for g, rel in b56.items():
    d = os.path.dirname(rel.replace(ROOT + '\\', '')) or '(根)'
    by_dir[d] = by_dir.get(d, 0) + 1
    hits = _refs.get(g, 0)
    (safe if hits == 0 else risky).append((rel, g, hits))

print('按目录分布:')
for d in sorted(by_dir):
    print('   %-52s %d' % (d, by_dir[d]))
print('\n被 prefab/scene/asset 引用: %d（脚本引用由团结自己读写，通常正常）' % len(risky))
for rel, g, h in risky[:10]:
    print('   ℹ️ %s  (x%d)' % (rel.replace(ROOT + '\\', ''), h))
print('未被引擎引用: %d（走路径加载 / 无需处理）' % len(safe))
for rel, g, h in safe[:10]:
    print('   · %s' % rel.replace(ROOT + '\\', ''))

print('\n口径（2026-12-15）：56 字符 = 团结原生合法格式，解码 41 字节；不扫描告警、不修、不换发。')
print('          真正要防的是「已引用的 hex32 被改写成 56」→ 用 Tools/Guid56Guard.py 看蜕变。')

print('\n[REPORT] 只读诊断，未做任何改动。批量换发已停用（2026-12-15 口径收口）。')
sys.exit(0)
