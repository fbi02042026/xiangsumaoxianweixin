# -*- coding: utf-8 -*-
"""
WasmSplit.py —— 微信小游戏 Wasm 代码分包 V2（通用适配线）CLI 封装

【2027-01-01 定】本项目固定不分包（整包 wasm），常规流程不要 init/split；仅保留 status/disable 排障用。

背景（2026-12-28 主人拍板）：
    本项目 `Builds/minigame/game.json` 的 plugins 为 `WXGameKit`，属通用适配线，
    走 Wasm 代码分包 V2（官方 CI 工具 `wasmsplit-v2-ci`，npm 全局包）。
    分包是**打包转换完之后**对 `Builds/minigame` 做的，不是打包前的开关：
        init（上传/预处理/首次分包 → Collecting）
        → 真机「预览」收集函数（Android / iOS 分别跑，**必须人工**，CI 做不了）
        → getinfo 看新增函数是否稳定
        → dosplit --release 生成 Release 包（默认 Profile 只用于收集，严禁上线）
        → check 校验 config.json 回写与 wasmcode1/ 子包

用法：
    python Tools/WasmSplit.py status                 # 只读体检（不依赖私钥）
    python Tools/WasmSplit.py check                  # 校验分包回写是否完整（退出码 0/1）
    python Tools/WasmSplit.py init --desc "v1"       # 开启分包/推进到收集态（幂等）
    python Tools/WasmSplit.py info                   # 导出并打印 gameinfo.txt 关键指标
    python Tools/WasmSplit.py split [--release]      # 生成分包（默认 Profile；--release 才是上线用）
    python Tools/WasmSplit.py disable                # 还原未分包状态（重出包前必须先做）
    python Tools/WasmSplit.py full [--i-collected]   # init → 人工真机收集 → getinfo → release → check

私钥（RSA PEM，MP 后台「开发管理 → 研发工具箱 → 密钥管理 → Wasm 分包 CI 鉴权配置」生成）：
    优先级：--key > 环境变量 WASM_SPLIT_PRIVATE_KEY_PATH > ~/.wasmsplit_v2/ci_private_key.pem
    私钥**不能放项目目录下**（会被打进代码包/上传），脚本检测到会拒绝。
    脚本只校验存在性，不读取、不打印私钥内容。

红线：
    1. Profile 包严禁上线；提审必须是 Release 包。
    2. 重出包（md5 变）前先 `disable`；`webgl.wasm.symbols.unityweb` 不要删（增量分包需要）。
    3. 真机收集必须人工在微信开发者工具点「预览」（不是真机调试）跑场景。
    4. 本脚本不负责 UOS/AB 上传，仍走 `Tools/UOS_Sync.py`。
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import time

try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MINIGAME_DIR = os.path.join(ROOT, "Builds", "minigame")
CONFIG_JSON = os.path.join(MINIGAME_DIR, "wx-game-kit", "config.json")
WASMCODE_DIR = os.path.join(MINIGAME_DIR, "wasmcode")
WASMCODE1_DIR = os.path.join(MINIGAME_DIR, "wasmcode1")
WASMCODE2_DIR = os.path.join(MINIGAME_DIR, "wasmcode2")
SYMBOLS_FILE = os.path.join(MINIGAME_DIR, "webgl.wasm.symbols.unityweb")
PLUGIN_CACHE = os.path.join(MINIGAME_DIR, ".plugincache", "codesplitv2")
GAMEINFO_FILE = os.path.join(PLUGIN_CACHE, "gameinfo.txt")
DEFAULT_KEY = os.path.join(os.path.expanduser("~"), ".wasmsplit_v2", "ci_private_key.pem")
NPM_PKG = "wasmsplit-v2-ci"


# ── 基础工具 ──────────────────────────────────────────────────────────────────
def _load_config():
    if not os.path.isfile(CONFIG_JSON):
        raise SystemExit("[WasmSplit] 找不到 %s（是否还没转换出包？）" % CONFIG_JSON)
    with open(CONFIG_JSON, "r", encoding="utf-8") as f:
        return json.load(f)


def _fmt_size(n):
    if n >= 1024 * 1024:
        return "%.2fMB" % (n / 1024.0 / 1024.0)
    if n >= 1024:
        return "%.1fKB" % (n / 1024.0)
    return "%dB" % n


def _dir_wasm_files(d):
    if not os.path.isdir(d):
        return []
    out = []
    for name in sorted(os.listdir(d)):
        p = os.path.join(d, name)
        if os.path.isfile(p) and name.lower().endswith((".wasm.br", ".wasm", ".br")):
            out.append((name, os.path.getsize(p)))
    return out


def _state():
    cfg = _load_config()
    launch = cfg.get("launch") or {}
    code = launch.get("code") or {}
    ws = cfg.get("wasmSplit") or {}
    md5 = str(code.get("fileMD5") or "")
    use_split = bool(code.get("useWasmCodeSplit"))
    try:
        sub_version = int(ws.get("subVersion") or 0)
    except Exception:
        sub_version = 0
    wasm_files = _dir_wasm_files(WASMCODE_DIR)
    w1 = _dir_wasm_files(WASMCODE1_DIR)
    w2 = _dir_wasm_files(WASMCODE2_DIR)
    info = None
    if os.path.isfile(GAMEINFO_FILE):
        try:
            with open(GAMEINFO_FILE, "r", encoding="utf-8") as f:
                info = json.load(f)
        except Exception:
            info = None
    split_on = bool(w1) or bool(w2) or sub_version > 0 or use_split
    return {
        "cfg": cfg,
        "md5": md5,
        "use_split": use_split,
        "wasmSplit": ws,
        "subVersion": sub_version,
        "wasm_files": wasm_files,
        "w1": w1,
        "w2": w2,
        "symbols": os.path.isfile(SYMBOLS_FILE),
        "symbols_br": os.path.isfile(SYMBOLS_FILE + ".br"),
        "split_on": split_on,
        "info": info,
    }


def _deep_get(d, keys):
    """在嵌套 dict 里按候选 key 递归找第一个命中的值。"""
    if isinstance(d, dict):
        for k in keys:
            if k in d and not isinstance(d[k], (dict, list)):
                return d[k]
        for v in d.values():
            got = _deep_get(v, keys)
            if got is not None:
                return got
    elif isinstance(d, list):
        for v in d:
            got = _deep_get(v, keys)
            if got is not None:
                return got
    return None


# ── wasmsplit-v2-ci 调用 ──────────────────────────────────────────────────────
def _cli_base():
    """返回调用 wasmsplit-v2-ci 的命令前缀；找不到时给出安装指引。"""
    exe = shutil.which(NPM_PKG)
    if not exe:
        npm = shutil.which("npm")
        if npm:
            try:
                root = subprocess.run([npm, "root", "-g"], capture_output=True, text=True,
                                      encoding="utf-8", errors="replace", timeout=20)
                cand = os.path.join(root.stdout.strip(), NPM_PKG, "bin", "cli.js")
                node = shutil.which("node")
                if os.path.isfile(cand) and node:
                    return [node, cand]
            except Exception:
                pass
        raise SystemExit("[WasmSplit] 未找到 %s，请先执行：npm install -g %s" % (NPM_PKG, NPM_PKG))
    if exe.lower().endswith((".cmd", ".bat")):
        return ["cmd", "/c", exe]
    return [exe]


def _run_cli(args, capture=False):
    cmd = _cli_base() + list(args)
    printable = " ".join(cmd)
    print("[WasmSplit] > %s" % printable)
    if capture:
        r = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True,
                           encoding="utf-8", errors="replace")
        out = (r.stdout or "") + (r.stderr or "")
        if out.strip():
            print(out.rstrip())
        return r.returncode, out
    r = subprocess.run(cmd, cwd=ROOT)
    return r.returncode, ""


def _resolve_key(args):
    key = getattr(args, "key", None) or os.environ.get("WASM_SPLIT_PRIVATE_KEY_PATH") or DEFAULT_KEY
    key = os.path.abspath(os.path.expanduser(key))
    if not os.path.isfile(key):
        raise SystemExit(
            "[WasmSplit] 找不到 CI 私钥：%s\n"
            "  配置方式（三选一）：\n"
            "    1) --key <PEM 路径>\n"
            "    2) 环境变量 WASM_SPLIT_PRIVATE_KEY_PATH\n"
            "    3) 放到默认位置 %s\n"
            "  私钥来源：MP 后台 → 开发管理 → 研发工具箱 → 密钥管理 → Wasm 分包 CI 鉴权配置（RSA PEM）。\n"
            "  注意：私钥不能放项目目录内。" % (key, DEFAULT_KEY))
    try:
        if os.path.commonpath([os.path.abspath(key), ROOT]) == ROOT:
            raise SystemExit("[WasmSplit] 拒绝：私钥位于项目目录内（%s），会被打进代码包/上传，请移到仓库外。" % key)
    except ValueError:
        pass  # 不同盘符，肯定不在项目内
    return key


# ── 状态展示 ──────────────────────────────────────────────────────────────────
def _print_state(st):
    ws = st["wasmSplit"]
    print("── Wasm 代码分包 V2 状态 ──────────────────────────────")
    print("  项目目录      : %s" % MINIGAME_DIR)
    print("  Code MD5      : %s" % (st["md5"] or "(空)"))
    print("  useWasmCodeSplit: %s" % st["use_split"])
    print("  wasmSplit     : subVersion=%s pluginVersion=%r apiVersion=%s"
          % (ws.get("subVersion"), ws.get("pluginVersion"), ws.get("apiVersion")))
    print("  wasmcode/     : %s" % (", ".join("%s (%s)" % (n, _fmt_size(s)) for n, s in st["wasm_files"]) or "(空)"))
    print("  wasmcode1/    : %s" % (", ".join("%s (%s)" % (n, _fmt_size(s)) for n, s in st["w1"]) or "(无)"))
    print("  wasmcode2/    : %s" % (", ".join("%s (%s)" % (n, _fmt_size(s)) for n, s in st["w2"]) or "(无)"))
    print("  symbols       : %s" % ("有" if st["symbols"] else "缺"))
    print("  判定          : %s" % ("已分包" if st["split_on"] else "未分包（整包 wasm）"))
    info = st["info"]
    if info:
        print("── gameinfo.txt ──────────────────────────────────────")
        _print_info(info)


def _print_info(info):
    is_profile = _deep_get(info, ["isProfile"])
    sub = _deep_get(info, ["subVersion"])
    src = _deep_get(info, ["sourceFuncNum"])
    cur = _deep_get(info, ["profileFuncNum", "currentNum", "primaryFuncNum"])
    inc = _deep_get(info, ["profileIncrementFuncNum", "increaseNum", "incrementFuncNum"])
    ratio = ""
    try:
        if src and cur:
            ratio = "（首包占比 %.1f%%）" % (100.0 * float(cur) / float(src))
    except Exception:
        pass
    print("  AppId         : %s" % (_deep_get(info, ["appid", "appId"]) or "-"))
    print("  md5           : %s" % (_deep_get(info, ["md5", "codeMd5"]) or "-"))
    print("  分包类型      : %s" % ("Release" if is_profile is False else ("Profile（仅收集，严禁上线）" if is_profile else "-")))
    print("  分包 version  : %s" % (sub if sub is not None else "-"))
    print("  原始函数总数  : %s" % (src if src is not None else "-"))
    print("  首包函数数    : %s%s" % (cur if cur is not None else "-", ratio))
    print("  新增收集函数  : %s" % (inc if inc is not None else "-"))


# ── 子命令 ────────────────────────────────────────────────────────────────────
def cmd_status(args):
    st = _state()
    _print_state(st)
    key_ok = os.path.isfile(os.path.abspath(os.path.expanduser(
        args.key or os.environ.get("WASM_SPLIT_PRIVATE_KEY_PATH") or DEFAULT_KEY)))
    print("  CI 私钥       : %s" % ("已配置" if key_ok else "未配置（见 --help / 默认 %s）" % DEFAULT_KEY))
    return 0


def cmd_check(args):
    st = _state()
    ws = st["wasmSplit"]
    ok = True

    def _item(name, cond, detail=""):
        nonlocal ok
        if not cond:
            ok = False
        print("  [%s] %s%s" % ("OK" if cond else "FAIL", name, (" — " + detail) if detail else ""))

    print("── 分包回写校验 ──────────────────────────────────────")
    _item("config.json useWasmCodeSplit == true", st["use_split"], "实际=%s" % st["use_split"])
    _item("wasmSplit.subVersion > 0", st["subVersion"] > 0, "实际=%s" % ws.get("subVersion"))
    _item("wasmcode1/ 子包存在", bool(st["w1"]), "文件数=%d" % len(st["w1"]))
    if st["w2"]:
        print("  [INFO] wasmcode2/ 存在（iOS 子包）：%d 个文件" % len(st["w2"]))
    _item("symbols 文件存在", st["symbols"], "webgl.wasm.symbols.unityweb")
    # wasmcode/ 文件名与 fileMD5 一致
    md5_ok = False
    if st["md5"]:
        for n, _ in st["wasm_files"]:
            if n.startswith(st["md5"]):
                md5_ok = True
                break
    _item("wasmcode 文件名与 launch.code.fileMD5 一致", md5_ok, "md5=%s" % (st["md5"] or "(空)"))
    # 首包大小提示（原包 9.17MB 的 1/3~1/2 经验值，只提示不判失败）
    total = sum(s for _, s in st["wasm_files"])
    if total:
        print("  [INFO] wasmcode 首包大小 %s" % _fmt_size(total))
    info = st["info"]
    if info:
        is_profile = _deep_get(info, ["isProfile"])
        if is_profile:
            print("  [WARN] 当前是 Profile 包（仅收集用），上线前必须 dosplit --release")
    print("── 结论：%s" % ("通过" if ok else "未通过（见上面 FAIL）"))
    return 0 if ok else 1


def cmd_init(args):
    key = _resolve_key(args)
    st = _state()
    desc = args.desc or ("auto-%s" % time.strftime("%Y%m%d-%H%M"))
    cmd = ["init", "-p", os.path.abspath(MINIGAME_DIR), "-k", key, "-d", desc]
    if args.refer_md5:
        cmd += ["--refer-md5", args.refer_md5]
    rc, _ = _run_cli(cmd)
    if rc != 0:
        print("[WasmSplit] init 失败（退出码 %d）。查看 .plugincache/codesplitv2/log 下日志。" % rc)
        return rc
    _print_state(_state())
    print("[WasmSplit] init 完成，项目已推进到收集态。下一步：微信开发者工具打开 Builds/minigame → 预览（真机）跑场景收集 → python Tools/WasmSplit.py info")
    return 0


def cmd_info(args):
    key = _resolve_key(args)
    cmd = ["getinfo", "-p", os.path.abspath(MINIGAME_DIR), "-k", key]
    rc, _ = _run_cli(cmd, capture=True)
    if rc != 0:
        return rc
    st = _state()
    if st["info"]:
        print("── gameinfo.txt ──────────────────────────────────────")
        _print_info(st["info"])
    else:
        print("[WasmSplit] 未读到 %s（是否还未 init 到收集态？）" % GAMEINFO_FILE)
    return 0


def cmd_split(args):
    key = _resolve_key(args)
    cmd = ["dosplit", "-p", os.path.abspath(MINIGAME_DIR), "-k", key]
    if args.release:
        cmd.append("--release")
    if args.opt_profile:
        cmd.append("--opt-profile")
    if args.opt_func:
        cmd.append("--opt-func")
    if args.refer_md5:
        cmd += ["--refer-md5", args.refer_md5]
    rc, _ = _run_cli(cmd)
    if rc != 0:
        print("[WasmSplit] dosplit 失败（退出码 %d）。" % rc)
        return rc
    print("[WasmSplit] dosplit 完成（%s）。" % ("Release" if args.release else "Profile（仅收集，严禁上线）"))
    _print_state(_state())
    return cmd_check(args)


def cmd_disable(args):
    rc, _ = _run_cli(["disable", "-p", os.path.abspath(MINIGAME_DIR)])
    if rc != 0:
        return rc
    _print_state(_state())
    print("[WasmSplit] 已还原到未分包状态。重新转换出包后再 init。")
    return 0


def cmd_full(args):
    key = _resolve_key(args)
    rc = cmd_init(args)
    if rc != 0:
        return rc
    if not args.i_collected:
        print()
        print("=" * 60)
        print("现在需要人工真机收集（CI 做不了）：")
        print("  1) 微信开发者工具（stable 版）打开 %s" % MINIGAME_DIR)
        print("  2) 点「预览」生成二维码（不是真机调试）")
        print("  3) Android 真机跑一轮：启动/登录/城镇/新手引导/前几关/战斗/抽奖/背包/商店")
        print("  4) iOS 真机再跑一轮同样场景")
        print("  5) 跑完后回到这里按回车继续")
        print("=" * 60)
        try:
            input("收集完成后按回车继续...")
        except EOFError:
            print("[WasmSplit] 非交互环境：请加 --i-collected 表示已收集。")
            return 2
    rc = cmd_info(args)
    if rc != 0:
        return rc
    if not args.yes:
        try:
            ans = input("确认生成 Release 包？（y/N）").strip().lower()
        except EOFError:
            ans = "n"
        if ans not in ("y", "yes"):
            print("[WasmSplit] 已取消（可稍后单独跑 split --release）。")
            return 1
    args.release = True
    args.opt_profile = getattr(args, "opt_profile", False)
    args.opt_func = getattr(args, "opt_func", False)
    return cmd_split(args)


# ── 入口 ──────────────────────────────────────────────────────────────────────
def _add_common_key(p):
    p.add_argument("-k", "--key", help="CI 私钥 PEM 路径（默认取 WASM_SPLIT_PRIVATE_KEY_PATH 或 %s）" % DEFAULT_KEY)


def main(argv=None):
    ap = argparse.ArgumentParser(
        prog="WasmSplit.py",
        description="微信小游戏 Wasm 代码分包 V2（通用适配线）CLI 封装",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog=__doc__,
    )
    sub = ap.add_subparsers(dest="cmd")

    p = sub.add_parser("status", help="只读体检：config.json 回写、wasmcode/wasmcode1/symbols 状态")
    _add_common_key(p)
    p.set_defaults(func=cmd_status)

    p = sub.add_parser("check", help="校验分包回写是否完整（退出码 0/1）")
    p.set_defaults(func=cmd_check)

    p = sub.add_parser("init", help="开启分包 / 推进到收集态（幂等）")
    _add_common_key(p)
    p.add_argument("-d", "--desc", help="版本描述（默认 auto-YYYYMMDD-HHMM）")
    p.add_argument("--refer-md5", default="", help="增量分包参考的历史版本 md5")
    p.set_defaults(func=cmd_init)

    p = sub.add_parser("info", help="导出 gameinfo.txt 并打印关键指标")
    _add_common_key(p)
    p.set_defaults(func=cmd_info)

    p = sub.add_parser("split", help="生成分包并应用（默认 Profile；--release 才是上线用）")
    _add_common_key(p)
    p.add_argument("--release", action="store_true", help="生成 Release 包（上线/提审必须）")
    p.add_argument("--opt-profile", action="store_true", help="Profile 包性能优化")
    p.add_argument("--opt-func", action="store_true", help="函数量优化（Beta）")
    p.add_argument("--refer-md5", default="", help="增量分包参考的历史版本 md5")
    p.set_defaults(func=cmd_split)

    p = sub.add_parser("disable", help="还原到未分包状态（重出包前必须先做）")
    p.set_defaults(func=cmd_disable)

    p = sub.add_parser("full", help="init → 人工真机收集 → info → release → check")
    _add_common_key(p)
    p.add_argument("-d", "--desc", help="版本描述")
    p.add_argument("--refer-md5", default="", help="增量分包参考的历史版本 md5")
    p.add_argument("--i-collected", action="store_true", help="表示已完成真机收集，跳过交互等待")
    p.add_argument("--yes", action="store_true", help="跳过 Release 确认")
    p.set_defaults(func=cmd_full)

    args = ap.parse_args(argv)
    if not getattr(args, "func", None):
        ap.print_help()
        return 0
    return args.func(args) or 0


if __name__ == "__main__":
    sys.exit(main())
