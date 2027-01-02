# -*- coding: utf-8 -*-
"""
PatchMiniGameGuard.py —— 修复 iOS<16 被版本门拦住时 wx-game-kit 空指针（WXGameKit.fs undefined）

背景（2027-01-01 云测试 CBgAAoXp1TsxPaxp9Wd-uWrM，iPhone 13 Pro Max / iOS 15.1 黑屏 91%）：
  新版 SDK 的 wx-game-kit/check-version.js 对 iOS 设了 >=16.0 门槛；iOS<16 时
  checkVersion() 返回 false → WXGameKit.init() 不执行 → WXGameKit.fs / lifeCycle / gameInstance.Module
  都没被创建，但 custom/handlers.js、custom/bind-events.js、custom/custom-instance.js、game.js
  仍无条件访问它们 → TypeError: undefined is not an object，整局黑屏 + JSError。
  本脚本给这些访问包一层存在性守卫：版本门仍按 SDK 原意弹「请升级至 iOS 16.0」并退出，只是不再抛异常。

幂等；依次做：
  1) 打 Builds/minigame 当前产物（修完可直接上传复测）
  2) 打 SDK 包模板（Library/PackageCache/com.qq.weixin.minigame@*/Runtime/wechat-default），
     让后续「转换」出的新包自动带上守卫
  3) 关掉体验版「最佳实践检测」优化建议弹窗（config.json develop.monitor 两个开关 → false）
  4) 【2027-01-02 云测试 -cNc】iPhone 13 Pro Max(iOS 15.1) 黑屏 97.5%：把 wx-game-kit/check-version.js
     的 iOS 最低版本门槛 '16.0' → '15.0'（提示文案同步），iOS 15.x 不再被弹窗拦下黑屏
  5) 【2027-01-02】运行时兜底关闭最佳实践检测：wx-game-kit/plugin.js 在 initialize 前把
     config.develop.monitor 两开关钉 false，并预置 GameGlobal.unityNamespace.monitorConfig
     （官方文档：unity-namespace.js 里 enableMonitor/showSuggestModal 是开关；本产物旧管线残留的
     unity-namespace.js 未被执行，故在 plugin.js 里直接补一份）

用法：python Tools/PatchMiniGameGuard.py
"""
from __future__ import annotations

import glob
import json
import os
import shutil
import sys

try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BUILD_KIT = os.path.join(ROOT, "Builds", "minigame", "wx-game-kit")
BUILD_GAME_JS = os.path.join(ROOT, "Builds", "minigame", "game.js")
PKG_TEMPLATES = glob.glob(os.path.join(
    ROOT, "Library", "PackageCache", "com.qq.weixin.minigame@*", "Runtime", "wechat-default"))

M_START = "/* PATCH-GUARD-START (wx-game-kit 未初始化时跳过；Tools/PatchMiniGameGuard.py) */"
M_END = "/* PATCH-GUARD-END */"


def _read(path):
    with open(path, "r", encoding="utf-8") as f:
        return f.read()


def _write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def _peel(text, cond):
    """剥掉历史上打过的一/多层守卫包裹（旧版脚本没写 START 标记，重复跑会叠层），回到原始内容。"""
    guard_line = "if (%s) {" % cond
    text = "\n".join(l for l in text.splitlines() if l.strip() != M_START) + "\n"
    for _ in range(8):
        lines = text.splitlines()
        while lines and lines[-1].strip() == "":
            lines.pop()
        if not lines or lines[-1].strip() != M_END:
            break
        lines.pop()
        while lines and lines[-1].strip() == "":
            lines.pop()
        if not lines or lines[-1].strip() != "}":
            break
        lines.pop()
        idx = next((i for i, l in enumerate(lines) if l.strip() == guard_line), None)
        if idx is None:
            break
        del lines[idx]
        text = "\n".join(lines) + "\n"
    return text


def _wrap_js(path, guard_cond, keep_leading_imports=False):
    orig = _read(path)
    # 先剥掉所有历史包裹（含带 START 标记的层）再重新包一层 → 天然幂等、永不叠层
    text = _peel(orig, guard_cond).lstrip("\n")
    head = ""
    body = text
    if keep_leading_imports:
        lines = text.splitlines(True)
        idx = 0
        while idx < len(lines) and (lines[idx].lstrip().startswith("import ") or lines[idx].strip() == ""):
            idx += 1
        head = "".join(lines[:idx])
        body = "".join(lines[idx:])
    if head and not head.endswith("\n"):
        head += "\n"
    new = "%s%s\nif (%s) {\n%s\n}\n%s\n" % (head, M_START, guard_cond, body.rstrip("\n"), M_END)
    if new == orig:
        return False
    _write(path, new)
    return True


def _patch_kit(kit_dir, label):
    n = 0
    custom = os.path.join(kit_dir, "custom")
    jobs = [
        (os.path.join(custom, "handlers.js"), "typeof WXGameKit !== 'undefined' && WXGameKit.fs", False),
        (os.path.join(custom, "bind-events.js"),
         "typeof WXGameKit !== 'undefined' && WXGameKit.lifeCycle && WXGameKit.reporter", True),
        (os.path.join(custom, "custom-instance.js"),
         "typeof WXGameKit !== 'undefined' && WXGameKit.gameInstance", False),
    ]
    for path, cond, keep_imports in jobs:
        if os.path.isfile(path) and _wrap_js(path, cond, keep_imports):
            n += 1
            print("  [patched] %s" % os.path.relpath(path, ROOT))
    return n


def _patch_game_js(path):
    text = _read(path)
    if M_START in text:
        return False
    # 新版模板（convertPluginVersion 202612250336 起）：wasm 启动已移进 wx-game-kit loader，
    # game.js 自带 `typeof WXGameKit.loader !== 'undefined'` 守卫，无需再打补丁。
    if "WXGameKit.loader" in text:
        print("  [ok] %s 已是新版模板（自带 WXGameKit.loader 守卫），无需补丁" % os.path.relpath(path, ROOT))
        return False
    old = 'GameGlobal.WXGameKit.gameInstance.Module["instantiateWasm"] = GameGlobal.instantiateWasm;'
    new = (
        "%s\n"
        "if (GameGlobal.WXGameKit && GameGlobal.WXGameKit.gameInstance && GameGlobal.WXGameKit.gameInstance.Module) {\n"
        "    GameGlobal.WXGameKit.gameInstance.Module[\"instantiateWasm\"] = GameGlobal.instantiateWasm;\n"
        "}\n"
        "%s"
    ) % (M_START, M_END)
    if old not in text:
        print("  [skip] %s 未找到 instantiateWasm 赋值行（模板已变？请人工核对）" % os.path.relpath(path, ROOT))
        return False
    _write(path, text.replace(old, new, 1))
    print("  [patched] %s" % os.path.relpath(path, ROOT))
    return True


def _patch_monitor_modal():
    """关掉体验版「最佳实践检测」优化建议弹窗（develop.monitor.showSuggestModal）。
    2027-01-01 云测黑屏根因：体验版会弹「优化建议」弹窗（绿底「查看」钮），点了进微信原生页 → 录屏全黑。
    只影响开发版/体验版，正式版本来就不检测；这里把当前构建产物里的开关改 false（源开关在
    Assets/WX-WASM-SDK-V3/Editor/MiniGameConfig.asset 的 showMonitorSuggestModal）。"""
    path = os.path.join(BUILD_KIT, "config.json")
    if not os.path.isfile(path):
        print("  [skip] 未找到 %s" % path)
        return 0
    try:
        data = json.loads(_read(path))
    except Exception as e:
        print("  [skip] %s 不是合法 JSON：%s" % (path, e))
        return 0
    mon = (data.get("develop") or {}).get("monitor")
    if not isinstance(mon, dict):
        print("  [skip] %s 无 develop.monitor 段" % os.path.relpath(path, ROOT))
        return 0
    changed = False
    for k in ("showSuggestModal", "enable"):
        if mon.get(k) is not False:
            mon[k] = False
            changed = True
    if not changed:
        return 0
    _write(path, json.dumps(data, ensure_ascii=False, indent=4))
    print("  [patched] %s（develop.monitor.showSuggestModal/enable → false）" % os.path.relpath(path, ROOT))
    return 1


IOS_MIN_OLD = "compareVersion(systemVersion, '16.0')"
IOS_MIN_NEW = "compareVersion(systemVersion, '15.0')"
IOS_TXT_OLD = "请升级至iOS 16.0及以上版本后进行游戏"
IOS_TXT_NEW = "请升级至iOS 15.0及以上版本后进行游戏"

MON_START = "/* PATCH-MONITOR-OFF-START (Tools/PatchMiniGameGuard.py) */"
MON_END = "/* PATCH-MONITOR-OFF-END */"
MON_BLOCK = (
    "%s\n"
    "try {\n"
    "  if (config && config.develop && config.develop.monitor) {\n"
    "    config.develop.monitor.enable = false;\n"
    "    config.develop.monitor.showSuggestModal = false;\n"
    "  }\n"
    "} catch (e) {}\n"
    "try {\n"
    "  if (typeof GameGlobal !== 'undefined') {\n"
    "    GameGlobal.unityNamespace = GameGlobal.unityNamespace || {};\n"
    "    GameGlobal.unityNamespace.monitorConfig = {\n"
    "      showSuggestModal: false,\n"
    "      enableMonitor: false,\n"
    "      fps: 10,\n"
    "      showResultAfterLaunch: true,\n"
    "      monitorDuration: 30000\n"
    "    };\n"
    "  }\n"
    "} catch (e) {}\n"
    "%s\n"
) % (MON_START, MON_END)


def _patch_ios_min_version(path):
    """iOS 最低版本门槛 16.0 → 15.0（含弹窗文案）；幂等。"""
    if not os.path.isfile(path):
        return False
    text = _read(path)
    new = text.replace(IOS_MIN_OLD, IOS_MIN_NEW).replace(IOS_TXT_OLD, IOS_TXT_NEW)
    if new == text:
        return False
    _write(path, new)
    print("  [patched] %s（iOS 最低版本门槛 16.0 → 15.0）" % os.path.relpath(path, ROOT))
    return True


def _patch_monitor_runtime(path):
    """plugin.js 在 loadConfig/init 前强制关掉最佳实践检测（config + legacy unityNamespace.monitorConfig）。幂等。"""
    if not os.path.isfile(path):
        return False
    text = _read(path)
    if MON_START in text:
        return False
    anchor = "GameGlobal.WXGameKit.loadConfig(config);"
    if anchor not in text:
        print("  [skip] %s 未找到 loadConfig 锚点（模板已变？请人工核对）" % os.path.relpath(path, ROOT))
        return False
    _write(path, text.replace(anchor, MON_BLOCK + anchor, 1))
    print("  [patched] %s（运行时强制关闭最佳实践检测/建议弹窗）" % os.path.relpath(path, ROOT))
    return True


# 【2027-01-02 启动注入/主包瘦身】新管线（game.js → wx-game-kit/index）模块图遍历证实：
# 转换产物根目录下面这 7 处旧管线残留 JS（约 388KB / 55 个 js）不可达、且无任何动态字符串引用；
# 注意只清 Builds/minigame 根目录这几项，wx-game-kit/ 下的同名文件（如 wx-game-kit/check-version.js、
# wx-game-kit/weapp-adapter.js）都在执行链上，绝不动。产物可经菜单 13 重生成，零源码风险。
LEGACY_ROOT_JS_FILES = (
    "check-version.js",
    "events.js",
    "plugin-config.js",
    "texture-config.js",
    "unity-namespace.js",
    "weapp-adapter.js",
)
LEGACY_ROOT_JS_DIRS = ("unity-sdk",)


def _clean_legacy_root_js(build_dir):
    removed = 0
    saved = 0
    for name in LEGACY_ROOT_JS_DIRS:
        p = os.path.join(build_dir, name)
        if os.path.isdir(p):
            for dp, _, fs in os.walk(p):
                saved += sum(os.path.getsize(os.path.join(dp, f)) for f in fs if f.endswith(".js"))
            shutil.rmtree(p)
            removed += 1
            print("  [cleaned] 旧管线目录 %s" % os.path.relpath(p, ROOT))
    for name in LEGACY_ROOT_JS_FILES:
        p = os.path.join(build_dir, name)
        if os.path.isfile(p):
            saved += os.path.getsize(p)
            os.remove(p)
            removed += 1
            print("  [cleaned] 旧管线文件 %s" % os.path.relpath(p, ROOT))
    if removed:
        print("  合计清理旧管线 JS 约 %.1f KB（%d 项）" % (saved / 1024.0, removed))
    return removed


def main():
    total = 0
    print("── 1) 当前构建产物 ──")
    if os.path.isdir(os.path.join(BUILD_KIT, "custom")):
        total += _patch_kit(BUILD_KIT, "build")
    else:
        print("  [skip] 未找到 %s" % BUILD_KIT)
    if os.path.isfile(BUILD_GAME_JS):
        total += 1 if _patch_game_js(BUILD_GAME_JS) else 0
    else:
        print("  [skip] 未找到 %s" % BUILD_GAME_JS)

    print("── 2) SDK 包模板（下次转换自动带上） ──")
    if not PKG_TEMPLATES:
        print("  [skip] 未找到 Library/PackageCache/com.qq.weixin.minigame@*")
    for tpl in PKG_TEMPLATES:
        kit = os.path.join(tpl, "wx-game-kit")
        if os.path.isdir(os.path.join(kit, "custom")):
            total += _patch_kit(kit, "template")
        game_js = os.path.join(tpl, "game.js")
        if os.path.isfile(game_js):
            total += 1 if _patch_game_js(game_js) else 0

    print("── 3) 关掉体验版优化建议弹窗（云测黑屏来源） ──")
    total += _patch_monitor_modal()

    print("── 4) 放开 iOS15 版本门（iPhone 13 Pro Max iOS15.1 黑屏 97.5%） ──")
    total += 1 if _patch_ios_min_version(os.path.join(BUILD_KIT, "check-version.js")) else 0
    for tpl in PKG_TEMPLATES:
        total += 1 if _patch_ios_min_version(os.path.join(tpl, "wx-game-kit", "check-version.js")) else 0

    print("── 5) 运行时兜底关闭最佳实践检测/建议弹窗 ──")
    total += 1 if _patch_monitor_runtime(os.path.join(BUILD_KIT, "plugin.js")) else 0
    for tpl in PKG_TEMPLATES:
        total += 1 if _patch_monitor_runtime(os.path.join(tpl, "wx-game-kit", "plugin.js")) else 0

    print("── 6) 清理主包旧管线不可达 JS（只清 Builds/minigame 产物根目录） ──")
    build_root = os.path.join(ROOT, "Builds", "minigame")
    if os.path.isdir(build_root):
        _clean_legacy_root_js(build_root)
    else:
        print("  [skip] 未找到 %s" % build_root)

    print("完成：本次改写 %d 个文件" % total)
    return 0


if __name__ == "__main__":
    sys.exit(main())
