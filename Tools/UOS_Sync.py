# -*- coding: utf-8 -*-
"""
UOS_Sync.py —— UOS CDN 同步上传工具（先拉后传 · 本机/公司机通用）

背景（2026-12-27 主人拍板）：
    团结引擎编辑器里「Upload to UOS CDN」是**双向同步**（云端有、本地没有的条目会被删掉）。
    本机/公司机任一台的 AB 缓存（Library/AutoStreamingCache）或 CustomCloudAssets 不完整时，
    点那个按钮就会误删云端条目。所以以后上传 UOS 一律走本脚本，规则固定为「先拉后传」：

        python Tools/UOS_Sync.py status            # 只看差异，不动任何东西
        python Tools/UOS_Sync.py pull              # 云端 → 本地补齐（缺的下载；AS 以云端为准覆盖）
        python Tools/UOS_Sync.py pull --with-ab    # 只补 CUS 缺失，不动本地 AS
        python Tools/UOS_Sync.py push              # 先自动 pull 再上传 CUS 变更（默认模式）
        python Tools/UOS_Sync.py push --with-ab    # AB 发版：AS 全量对齐（含删旧 AS）+ CUS 增量
        python Tools/UOS_Sync.py push --dry-run    # 只打印将做什么，不真传

规则（写进 AGENTS.md §4.8）：
    1. 任何机器要传 UOS，先跑本脚本，不要点编辑器「Upload to UOS CDN」。
    2. **顺序：先构建，后上传。** 改了会进 AB 的资源（贴图/预制体/场景/音频/数据表）→
       先在编辑器构建（微信小游戏 → 转换小游戏 → 生成并转换；或 Window → Auto Streaming），
       把新 AB 生成到 Library/AutoStreamingCache，再 `push --with-ab` 上传。只传新视频等 CUS 文件才不需要构建。
    3. 默认模式（只传 CUS）：先 pull（云端→本地）把 AS 拉齐、把缺失的 CUS 补齐；
       然后只上传本地新增/内容变化的 CUS 文件；**不删云端任何条目**。
    4. AS（AB 包）日常不动：pull 会把本地旧缓存对齐成云端版（避免旧缓存被误当发版）。
    5. 只有本机真的跑过构建、要发新 AB 时才用 --with-ab（AS 全量对齐，会删云端旧 AS）。
    6. 凭据只从本机 ProjectSettings/AutoStreamingSettings.asset 读（不入库、不打印）。
    7. 脚本会打印「AB 构建检查」：自上次 AB 构建以来 Assets 有改动时会醒目提醒先构建。

本脚本复刻的就是 com.unity.instantgame@1.1.5 Editor 的上传协议：
    content_hash = Unity Hash128.Compute（SpookyHash128，h1/h2 小端 hex 拼接）
    GET  {API}/api/v1/buckets/{bucket}/uploadtoken/{hash}/   → uploadToken
    POST https://unitycdn.up27.v1.wcsapi.com/file/upload     → multipart: token/key/mimeType/file
    POST {API}/api/v1/buckets/{bucket}/entries/              → 新建条目（PUT .../entries/{id}/ 更新）
    POST {API}/api/v1/buckets/{bucket}/releases/             → 新 Release
    PUT  {API}/api/v1/buckets/{bucket}/badges/               → Badge 指向新 Release
"""
from __future__ import annotations

import argparse
import base64
import json
import os
import re
import sys
import time
import uuid
import urllib.error
import urllib.request

try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CACHE_DIR = os.path.join(ROOT, "Library", "AutoStreamingCache")
CUS_DIR = os.path.join(ROOT, "CustomCloudAssets")
SETTINGS = os.path.join(ROOT, "ProjectSettings", "AutoStreamingSettings.asset")

API = "https://a-dev.unity.cn/"
DL = "https://a.unity.cn/"
WCS_UPLOAD = "https://unitycdn.up27.v1.wcsapi.com/file/upload"
BUILD_TARGET = "WeixinMiniGame"          # BuildPipeline.GetBuildTargetName(activeBuildTarget)
AS_SUFFIX_DIRS = ["TextureRes", "TextureABs", "SceneABs", "FontRes", "AudioRes"]  # 云端名带 _<hash>
AS_PLAIN_DIRS = ["MeshRes", "AnimRes"]                                            # 云端名不带后缀
CUS_SPECIAL_DIRS = ("StreamingAssets", "Assets", "Code")                          # SDK: 这仨不加 CUS/ 前缀

# 「最近一次 AB 构建/发版」时间戳（只在 push --with-ab 成功后更新；用于提醒「有改动还没构建」）
STATE_FILE = os.path.join(ROOT, "Library", "uos_sync_state.json")
DEFAULT_AB_STAMP = "2026-12-22 21:45:00"   # 云端现版 AS 对应的本机构建时间（12-23 上传到 UOS）


def _load_state():
    try:
        return json.load(open(STATE_FILE, "r", encoding="utf-8"))
    except Exception:
        return {}


def _save_state(**kw):
    st = _load_state()
    st.update(kw)
    try:
        os.makedirs(os.path.dirname(STATE_FILE), exist_ok=True)
        json.dump(st, open(STATE_FILE, "w", encoding="utf-8"), ensure_ascii=False, indent=2)
    except Exception as e:
        print("[warn] 写状态文件失败:", e)


def pending_asset_changes():
    """Assets/ 下晚于「最近一次 AB 构建」的改动资源（只统计，不动任何东西）。"""
    stamp_s = _load_state().get("ab_stamp") or DEFAULT_AB_STAMP
    try:
        t0 = time.mktime(time.strptime(stamp_s, "%Y-%m-%d %H:%M:%S"))
    except Exception:
        t0 = 0.0
    n, latest, kinds = 0, 0.0, {}
    for dp, _dn, fn in os.walk(os.path.join(ROOT, "Assets")):
        for f in fn:
            if f.endswith(".meta"):
                continue
            p = os.path.join(dp, f)
            try:
                m = os.path.getmtime(p)
            except OSError:
                continue
            if m > t0:
                n += 1
                latest = max(latest, m)
                e = os.path.splitext(f)[1].lower()
                kinds[e] = kinds.get(e, 0) + 1
    return stamp_s, n, latest, kinds


def print_build_check():
    """先构建后上传：有改动晚于上次 AB 构建时给出醒目提醒（不阻断 CUS 上传）。"""
    stamp_s, n, latest, kinds = pending_asset_changes()
    if n == 0:
        print("AB 构建检查：自上次 AB 构建(%s)以来 Assets 无改动。" % stamp_s)
        return
    top = "、".join("%s×%d" % (k, v) for k, v in sorted(kinds.items(), key=lambda x: -x[1])[:6])
    print("⚠️ AB 构建检查：自上次 AB 构建(%s)以来有 %d 个 Assets 文件改动（最新 %s；%s）"
          % (stamp_s, n, time.strftime("%m-%d %H:%M", time.localtime(latest)), top))
    print("   → 会进 AB 的资源（贴图/预制体/场景/音频/数据表）改动必须先构建，再上传：")
    print("     编辑器 微信小游戏 → 转换小游戏 → 生成并转换（或 Window → Auto Streaming）→ 然后 python Tools/UOS_Sync.py push --with-ab")

# ── spookyhash（Unity Hash128.Compute 的等价实现）─────────────────────────────
try:
    import spookyhash  # type: ignore
except Exception:
    import subprocess
    subprocess.check_call([sys.executable, "-m", "pip", "install", "-q", "spookyhash"])
    import spookyhash  # type: ignore


def hash128_file(path: str) -> str:
    data = open(path, "rb").read()
    h1, h2 = spookyhash.hash128_pair(data)
    return h1.to_bytes(8, "little").hex() + h2.to_bytes(8, "little").hex()


def hash128_hex(data: bytes) -> str:
    h1, h2 = spookyhash.hash128_pair(data)
    return h1.to_bytes(8, "little").hex() + h2.to_bytes(8, "little").hex()


# ── 凭据（从本机 asset 读，绝不打印 secret）────────────────────────────────────
def load_config():
    txt = open(SETTINGS, "r", encoding="utf-8").read()
    i = txt.find("mConfigCCD")
    seg = txt[i:] if i >= 0 else txt

    def g(k):
        m = re.search(r"^\s*%s:\s*(\S+)\s*$" % re.escape(k), seg, re.M)
        if not m:
            raise SystemExit("AutoStreamingSettings.asset 缺字段: " + k)
        return m.group(1)

    cfg = {
        "appid": g("uosAppid"),
        "secret": g("uosSecret"),
        "bucket": g("bucketUuid"),
        "bucket_name": g("bucketName"),
        "badge": g("badgeName"),
    }
    if len(cfg["secret"]) != 32:
        raise SystemExit("uosSecret 长度异常(%d)，应为 32 位；请核对 AutoStreamingSettings.asset" % len(cfg["secret"]))
    cfg["token"] = base64.b64encode(("%s:%s" % (cfg["appid"], cfg["secret"])).encode()).decode()
    return cfg


# ── HTTP（绕过系统代理，与 SDK `request.Proxy = null` 一致）───────────────────
_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def api(method, path, cfg, body=None):
    url = API + "api/v1/buckets/%s/%s" % (cfg["bucket"], path.lstrip("/"))
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(url, data=data, method=method)
    req.add_header("Authorization", "Basic " + cfg["token"])
    req.add_header("Content-Type", "application/json")
    try:
        with _OPENER.open(req, timeout=120) as r:
            raw = r.read().decode("utf-8", "replace")
            return r.status, raw
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", "replace")


def fetch_entries(cfg):
    st, txt = api("GET", "entries/?page=1&per_page=100000", cfg)
    if st != 200:
        raise SystemExit("列 entries 失败 HTTP %s: %s" % (st, txt[:200]))
    return json.loads(txt)


def cdn_url(cfg, path):
    return DL + "client_api/v1/buckets/%s/release_by_badge/%s/content/%s" % (
        cfg["bucket"], cfg["badge"], path)


def download(cfg, path, want_hash):
    for attempt in range(3):
        with _OPENER.open(cdn_url(cfg, path), timeout=180) as r:
            data = r.read()
        got = hash128_hex(data)
        if got == want_hash:
            return data
    raise RuntimeError("下载校验失败 %s got=%s want=%s" % (path, got, want_hash))


# ── 本地条目计算（复刻 SDK：Entry.GetLocalFileEntries）─────────────────────────
def local_as_entries():
    """云端 AS/<name> → 本地文件绝对路径。"""
    out = {}
    for d in AS_SUFFIX_DIRS:
        for root in (os.path.join(CACHE_DIR, d, BUILD_TARGET), os.path.join(CACHE_DIR, d)):
            if not os.path.isdir(root):
                continue
            for f in os.listdir(root):
                if not f.lower().endswith(".abas"):
                    continue
                p = os.path.join(root, f)
                h = hash128_file(p)
                out["AS/" + os.path.splitext(f)[0] + "_" + h + ".abas"] = p
    for d in AS_PLAIN_DIRS:
        root = os.path.join(CACHE_DIR, d)
        if not os.path.isdir(root):
            continue
        for f in os.listdir(root):
            if f.lower().endswith(".abas"):
                out["AS/" + f] = os.path.join(root, f)
    return out


def cus_entry_path(rel):
    parts = rel.replace("\\", "/").split("/")
    if parts[0] in CUS_SPECIAL_DIRS:
        return rel.replace("\\", "/")
    return "CUS/" + rel.replace("\\", "/")


def local_cus_entries():
    """云端 CUS/<rel> → 本地文件绝对路径（递归）。"""
    out = {}
    if not os.path.isdir(CUS_DIR):
        return out
    for root, _dirs, files in os.walk(CUS_DIR):
        for f in files:
            p = os.path.join(root, f)
            rel = os.path.relpath(p, CUS_DIR)
            out[cus_entry_path(rel)] = p
    return out


def cus_local_path(entry_path):
    if entry_path.startswith("CUS/"):
        rel = entry_path[4:]
    else:
        rel = entry_path
    return os.path.join(CUS_DIR, rel.replace("/", os.sep))


def as_local_path_for_remote(entry):
    """远端 AS 条目 → 本地落盘路径（与 local_as_entries 能对上的位置）。"""
    path = entry["path"]
    name = path[3:]
    m = re.match(r"^(.+)_([0-9a-f]{32})\.abas$", name)
    if m and m.group(2) == entry["content_hash"]:
        return os.path.join(CACHE_DIR, "TextureRes", BUILD_TARGET, m.group(1) + ".abas")
    return os.path.join(CACHE_DIR, "MeshRes", name)


def map_remote(cfg):
    remote = {}
    unknown = []
    for e in fetch_entries(cfg):
        p = e["path"]
        if p.startswith("AS/") or p.startswith("CUS/") or p.split("/", 1)[0] in CUS_SPECIAL_DIRS:
            remote[p] = e
        else:
            unknown.append(p)
    return remote, unknown


# ── pull：云端 → 本地 ────────────────────────────────────────────────────────
def do_pull(cfg, with_ab=False, dry_run=False, verbose=True):
    remote, unknown = map_remote(cfg)
    stats = {"as_dl": 0, "as_fix": 0, "cus_dl": 0, "as_bytes": 0, "cus_bytes": 0}

    for p, e in sorted(remote.items()):
        if p.startswith("AS/"):
            if with_ab:
                continue  # AB 发版模式：本地 AS 为主，不回拉
            dst = as_local_path_for_remote(e)
            exists = os.path.exists(dst)
            if exists and hash128_file(dst) == e["content_hash"]:
                continue
            if dry_run:
                stats["as_fix" if exists else "as_dl"] += 1
                stats["as_bytes"] += int(e.get("content_size", 0))
                continue
            data = download(cfg, p, e["content_hash"])
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            tmp = dst + ".tmp_uos"
            open(tmp, "wb").write(data)
            os.replace(tmp, dst)
            stats["as_fix" if exists else "as_dl"] += 1
            stats["as_bytes"] += len(data)
        else:
            dst = cus_local_path(p)
            exists = os.path.exists(dst)
            if exists:
                # CUS 本地优先：差异视为「本地改动待上传」，pull 不覆盖
                continue
            if dry_run:
                stats["cus_dl"] += 1
                stats["cus_bytes"] += int(e.get("content_size", 0))
                continue
            data = download(cfg, p, e["content_hash"])
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            tmp = dst + ".tmp_uos"
            open(tmp, "wb").write(data)
            os.replace(tmp, dst)
            stats["cus_dl"] += 1
            stats["cus_bytes"] += len(data)

    if verbose:
        tag = "[pull]" + ("(dry-run)" if dry_run else "") + (" --with-ab" if with_ab else "")
        print("%s 云端 AS 补齐/对齐 %d 个(%.1f MB)；云端 CUS 补缺失 %d 个(%.1f MB)" % (
            tag, stats["as_dl"] + stats["as_fix"], stats["as_bytes"] / 1048576.0,
            stats["cus_dl"], stats["cus_bytes"] / 1048576.0))
    if unknown:
        print("[warn] 云端有 %d 条未知前缀条目未处理，例如 %s" % (len(unknown), unknown[:3]))
    return stats, remote, unknown


# ── 差异计算 ─────────────────────────────────────────────────────────────────
def compute_diff(cfg, remote):
    las = local_as_entries()
    lcus = local_cus_entries()
    diff = {"cus_add": [], "cus_upd": [], "as_add": [], "as_upd": [], "as_del": [], "remote_only": []}
    for p, e in remote.items():
        if p.startswith("AS/"):
            if p not in las:
                diff["remote_only"].append(p)
            elif hash128_file(las[p]) != e["content_hash"]:
                diff["as_upd"].append(p)
        else:
            dst = lcus.get(p)
            if dst is None:
                diff["remote_only"].append(p)
            elif hash128_file(dst) != e["content_hash"]:
                diff["cus_upd"].append(p)
    local_paths = dict(las)
    local_paths.update(lcus)
    for p, f in local_paths.items():
        if p not in remote:
            (diff["as_add"] if p.startswith("AS/") else diff["cus_add"]).append(p)
    if not any(diff[k] for k in ("cus_add", "cus_upd", "as_add", "as_upd", "as_del", "remote_only")):
        pass
    for k in diff:
        diff[k].sort()
    return diff, local_paths


def describe_diff(diff):
    names = [("cus_add", "CUS 新增"), ("cus_upd", "CUS 变更"), ("as_add", "AS 新增"),
             ("as_upd", "AS 变更"), ("as_del", "AS 待删(仅 --with-ab)"), ("remote_only", "云端有本地无")]
    return "；".join("%s %d" % (n, len(diff[k])) for k, n in names)


# ── 上传（复刻 SDK 网宿上传 + 条目接口）───────────────────────────────────────
MIME = {".mp4": "video/mp4", ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg",
        ".json": "application/json", ".txt": "text/plain", ".webp": "image/webp",
        ".ogg": "audio/ogg", ".mp3": "audio/mpeg", ".wav": "audio/wav", ".abas": "application/octet-stream"}


def mime_of(path):
    return MIME.get(os.path.splitext(path)[1].lower(), "application/octet-stream")


def wcs_upload(cfg, entry_path, fpath, h):
    st, txt = api("GET", "uploadtoken/%s/" % h, cfg)
    if st != 200:
        raise RuntimeError("取 uploadtoken 失败 %s: %s" % (st, txt[:200]))
    token = json.loads(txt)["uploadToken"]
    key = "%s/%s" % (cfg["appid"], h)
    data = open(fpath, "rb").read()
    b = "----uosync" + uuid.uuid4().hex
    parts = []

    def field(k, v):
        parts.append(("--%s\r\nContent-Disposition: form-data; name=\"%s\"\r\n\r\n%s\r\n" % (b, k, v)).encode())

    field("token", token)
    field("key", key)
    field("mimeType", mime_of(fpath))
    parts.append(("--%s\r\nContent-Disposition: form-data; name=\"file\"; filename=\"%s\"\r\n"
                  "Content-Type: application/octet-stream\r\n\r\n" % (b, key)).encode())
    parts.append(data)
    parts.append(("\r\n--%s--\r\n" % b).encode())
    payload = b"".join(parts)
    req = urllib.request.Request(WCS_UPLOAD, data=payload, method="POST")
    req.add_header("Content-Type", "multipart/form-data; boundary=" + b)
    req.add_header("Content-Length", str(len(payload)))
    try:
        with _OPENER.open(req, timeout=600) as r:
            return r.status in (200, 201, 204)
    except urllib.error.HTTPError as e:
        msg = e.read().decode("utf-8", "replace")
        if e.code == 406:  # 对象已存在（按哈希键）
            return True
        raise RuntimeError("WCS 上传失败 %s %s: %s" % (fpath, e.code, msg[:200]))


def create_or_update_entry(cfg, entry_path, fpath, h, remote):
    body = {"path": entry_path, "content_size": os.path.getsize(fpath),
            "content_type": mime_of(fpath), "content_hash": h}
    if entry_path in remote:
        eid = remote[entry_path]["entryid"]
        return api("PUT", "entries/%s/" % eid, cfg, body)
    return api("POST", "entries/", cfg, body)


def delete_entry(cfg, entryid):
    return api("DELETE", "entries/%s/" % entryid, cfg)


def fix_cus_video_mime(cfg, remote, dry_run=False):
    """CUS 下 *.mp4 条目 content_type 统一为 video/mp4（SDK UploadToUOS 会写成 octet-stream）。"""
    fixed = []
    for p, e in sorted(remote.items()):
        if not p.startswith("CUS/") or not p.lower().endswith(".mp4"):
            continue
        if e.get("content_type") == "video/mp4":
            continue
        fixed.append(p)
        if dry_run:
            continue
        body = {"path": p, "content_size": e.get("content_size"),
                "content_type": "video/mp4", "content_hash": e.get("content_hash")}
        st, txt = api("PUT", "entries/%s/" % e["entryid"], cfg, body)
        if st != 200:
            raise RuntimeError("修正视频 content_type 失败 %s HTTP %s: %s" % (p, st, txt[:200]))
    if fixed:
        print("视频 MIME 修正 -> video/mp4：%d 个%s" % (len(fixed), "（dry-run 未执行）" if dry_run else ""))
    return fixed


def publish(cfg, notes):
    st, txt = api("POST", "releases/", cfg, {"notes": notes})
    if st != 200:
        raise RuntimeError("CreateRelease 失败 %s: %s" % (st, txt[:200]))
    rid = json.loads(txt).get("releaseid")
    st2, txt2 = api("PUT", "badges/", cfg, {"name": cfg["badge"], "releaseid": rid, "islocked": "false"})
    if st2 != 200:
        raise RuntimeError("绑定 Badge 失败 %s: %s" % (st2, txt2[:200]))
    return rid


# ── 命令 ─────────────────────────────────────────────────────────────────────
def cmd_status(cfg, args):
    remote, _ = map_remote(cfg)
    diff, _ = compute_diff(cfg, remote)
    as_n = sum(1 for p in remote if p.startswith("AS/"))
    cus_n = len(remote) - as_n
    local_as = len(local_as_entries())
    local_cus = len(local_cus_entries())
    print("云端条目：AS %d + CUS %d = %d；本地：AS %d，CUS %d" % (as_n, cus_n, len(remote), local_as, local_cus))
    print("差异：" + describe_diff(diff))
    if diff["remote_only"]:
        print("→ 这些云端条目本地缺失，先跑 pull 补齐：", diff["remote_only"][:5])
    if diff["as_add"] or diff["as_upd"]:
        print("→ 本地 AS 与云端不同（可能是本机过期缓存，或本机重新构建过 AB）：默认 push 会先以云端为准对齐；发版请用 --with-ab")
    print_build_check()
    return 0


def cmd_pull(cfg, args):
    do_pull(cfg, with_ab=args.with_ab, dry_run=args.dry_run)
    return 0


def cmd_push(cfg, args):
    print_build_check()
    print("== 第 1 步：先拉后传（pull）==")
    _stats, _remote, _unknown = do_pull(cfg, with_ab=args.with_ab, dry_run=False)

    print("== 第 2 步：重算差异 ==")
    remote, _ = map_remote(cfg)
    diff, local_paths = compute_diff(cfg, remote)
    print("差异：" + describe_diff(diff))
    if diff["remote_only"]:
        print("[错误] pull 之后仍有云端条目本地没有：%s" % diff["remote_only"][:5])
        return 3

    as_changes = diff["as_add"] + diff["as_upd"] + diff["as_del"]
    if as_changes and not args.with_ab:
        print("[阻断] 检测到 AS(AB 包) 变更 %d 项，默认模式不传 AB（避免旧缓存/误构建覆盖线上）。" % len(as_changes))
        print("       若确实是本机刚构建的新 AB 发版，请改跑：python Tools/UOS_Sync.py push --with-ab")
        return 2

    mime_fixed = fix_cus_video_mime(cfg, remote, dry_run=args.dry_run)

    to_upload = diff["cus_add"] + diff["cus_upd"] + diff["as_add"] + diff["as_upd"]
    if not to_upload and not diff["as_del"] and not mime_fixed:
        print("已与云端完全一致，无变更（未创建 Release）。")
        return 0

    if args.dry_run:
        for p in to_upload:
            print("  将上传", p, "←", local_paths[p])
        for p in diff["as_del"]:
            print("  将删除云端旧 AS", p)
        for p in mime_fixed:
            print("  将把 content_type 改为 video/mp4", p)
        print("（dry-run：未实际执行）")
        return 0

    print("== 第 3 步：上传 %d 个文件 ==" % len(to_upload))
    ok = 0
    for p in to_upload:
        fpath = local_paths[p]
        h = hash128_file(fpath)
        wcs_upload(cfg, p, fpath, h)
        st, txt = create_or_update_entry(cfg, p, fpath, h, remote)
        if st != 200:
            raise RuntimeError("写条目失败 %s HTTP %s: %s" % (p, st, txt[:200]))
        ok += 1
        print("  [%d/%d] %s" % (ok, len(to_upload), p))

    for p in diff["as_del"]:
        st, txt = delete_entry(cfg, remote[p]["entryid"])
        if st not in (200, 204):
            raise RuntimeError("删除旧 AS 失败 %s HTTP %s" % (p, st))
        print("  删除旧 AS", p)

    print("== 第 4 步：创建 Release 并绑定 Badge %s ==" % cfg["badge"])
    notes = args.notes
    if mime_fixed and not to_upload and not diff["as_del"] and notes == "Upload":
        notes = "fix CUS video content_type=video/mp4"
    rid = publish(cfg, notes)
    print("新 Release：%s（Badge %s 已指向它）" % (rid, cfg["badge"]))
    if args.with_ab:
        _save_state(ab_stamp=time.strftime("%Y-%m-%d %H:%M:%S"), last_release=rid,
                    badge=cfg["badge"], ab_mode=True)
    else:
        _save_state(last_release=rid, badge=cfg["badge"])

    # 验收：重列条目确认哈希已落库
    remote2, _ = map_remote(cfg)
    bad = [p for p in to_upload if p not in remote2 or remote2[p]["content_hash"] != hash128_file(local_paths[p])]
    if bad:
        print("[错误] 上传后校验不一致：%s" % bad[:5])
        return 4
    if mime_fixed:
        bad_mime = [p for p in mime_fixed if p not in remote2 or remote2[p].get("content_type") != "video/mp4"]
        if bad_mime:
            print("[错误] 视频 MIME 修正未生效：%s" % bad_mime[:5])
            return 5
    print("验收通过：%d 条条目云端哈希与本地一致；公网基址 %s" % (len(to_upload), cdn_url(cfg, "")))
    return 0


def main():
    ap = argparse.ArgumentParser(description="UOS CDN 先拉后传同步工具")
    ap.add_argument("command", choices=["status", "pull", "push"])
    ap.add_argument("--with-ab", action="store_true", help="AB 发版模式：AS 以本地为准全量对齐（含删旧 AS）")
    ap.add_argument("--dry-run", action="store_true", help="只打印将做什么，不实际写/传")
    ap.add_argument("--notes", default="Upload", help="Release 备注（默认 Upload）")
    args = ap.parse_args()
    cfg = load_config()
    print("[UOS_Sync] bucket=%s badge=%s appid=%s" % (cfg["bucket_name"], cfg["badge"], cfg["appid"]))
    if args.command == "status":
        rc = cmd_status(cfg, args)
    elif args.command == "pull":
        rc = cmd_pull(cfg, args)
    else:
        rc = cmd_push(cfg, args)
    sys.exit(rc)


if __name__ == "__main__":
    main()
