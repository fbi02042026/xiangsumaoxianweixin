# -*- coding: utf-8 -*-
"""
GuardLocalSettings.py —— 提交前「本机设置防误提交」闸门。

背景（2026-12-14 事故）：
    另一台机器把本机设置随「两端同步」提交上来，导致这边突然满屏
    WeChatWASM CS0246、微信构建输出路径也被改成对方机器的 E:/...。
    这些设置一机一值，跨机提交必然把问题原样倒给另一台机器。

本脚本只检查「暂存区（即将提交的内容）」里这些字段是否被改动：
    1. ProjectSettings/ProjectSettings.asset         -> expectedBundleIdentifier
    2. ProjectSettings/EditorBuildSettings.asset     -> m_BuildProfiles 整段
    3. Assets/WX-WASM-SDK-V2 与 V3/Editor/MiniGameConfig.asset -> DST / relativeDST
    4. ProjectSettings/AutoStreamingSettings.asset   -> UOS 凭据 5 字段
       (uosSecret / uosAppid / bucketUuid / bucketName / badgeName)

注：ProjectSettings.asset 的 activeSubplatform 原为本机禁区，2026-12-17 主人拍板改为入库
    （微信端项目固定跑微信小游戏子平台，值=1），故从 PROTECTED 移除，不再拦截。
注：AutoStreamingSettings.asset 的 5 个 UOS 凭据字段于 2026-12-23 加入拦截
    （走 UOS 路线后填过凭据会写进该入库文件，Secret 一旦进 git 即泄露，故必须拦）；
    V3 路径于同日补入（当前工程实际用 V3，原只有 V2 路径等于没保护）。
注：expectedBundleIdentifier 于 2026-12-29 升级为「自动还原」：团结编辑器保存 ProjectSettings 时会
    把它重算成占位值 com.PixelAdventure.---------------------------（历史已复发 2 次：5d8c420b 写坏、
    e3d73002 修回，12-28 08:23:32 引擎再次保存时又写坏），工具链里没有任何脚本写这个字段。
    正确值固定 = com.PixelAdventure.RiftBlade（与 applicationIdentifier.Android/Standalone 一致）。
    → 平时可跑 `--fix` 还原工作区；pre-commit 钩子（`--hook`）会先自动还原（工作区 + 暂存区 blob）再放行。
注：autoStreamingId / instantGameAppId 于 2026-12-29 主人拍板「不要动这几个字段」，
    与 expectedBundleIdentifier 同一套自动还原（入库值 = 两个 id 为空）；
    开启 AutoStreaming 时编辑器/微信构建工具会把桶地址与 AppId 写进这几个字段（同批还会改 MiniGameConfig 的 CDN）。
注：autoStreaming 于 2026-12-29 23:52 主人拍板改为「仅暂存区还原为 0」（方案 A）：
    工作区保留本机开关（UOS 出包依赖 PlayerSettings.autoStreaming=true；工作区被还原成 0 会让
    config.json 写 usedAutoStreaming:false 且不触发 UploadWeChatDataFile，首包 404），
    入库值仍固定为 0，本机开关不入库（pre-commit 钩子只改暂存区 blob，不动工作区）。
注：weixinMiniGameTemplate 同日纳入，但只做「仅暂存区还原为 HEAD 原值」（工作区保留本机模板路径，不坏打包）。

不碰功能代码；非敏感字段（场景列表、AppID、CDN 等）照常可以提交。
退出码：0 = 通过；1 = 命中本机设置（阻断提交）；2 = 脚本自身出错。

用法：
    python Tools/GuardLocalSettings.py              # 体检暂存区 + 工作区
    python Tools/GuardLocalSettings.py --fix        # 把工作区 expectedBundleIdentifier 还原为正确值
    python Tools/GuardLocalSettings.py --install-hook   # 装本机 pre-commit 钩子（不入库）
    python Tools/GuardLocalSettings.py --uninstall-hook # 卸载钩子
"""

import difflib
import os
import re
import subprocess
import sys

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

HOOK_MARKER = "GuardLocalSettings pre-commit hook"

# (路径, 字段名, 字段类型, 表达式)
PROTECTED = [
    (
        "ProjectSettings/ProjectSettings.asset",
        "expectedBundleIdentifier",
        "regex",
        r"^\s*expectedBundleIdentifier:.*$",
    ),
    (
        "ProjectSettings/ProjectSettings.asset",
        "autoStreaming / autoStreamingId / instantGameAppId",
        "regex",
        r"^\s*(?:autoStreaming|autoStreamingId|instantGameAppId):.*$",
    ),
    (
        "ProjectSettings/ProjectSettings.asset",
        "weixinMiniGameTemplate（本机模板路径，钩子仅还原暂存区为 HEAD 原值）",
        "regex",
        r"^\s*weixinMiniGameTemplate:.*$",
    ),
    (
        "ProjectSettings/EditorBuildSettings.asset",
        "m_BuildProfiles",
        "block",
        r"^  m_BuildProfiles:\s*$",
    ),
    (
        "Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset",
        "DST / relativeDST",
        "regex",
        r"^\s*(?:DST|relativeDST):.*$",
    ),
    (
        "Assets/WX-WASM-SDK-V3/Editor/MiniGameConfig.asset",
        "DST / relativeDST",
        "regex",
        r"^\s*(?:DST|relativeDST):.*$",
    ),
    (
        "ProjectSettings/AutoStreamingSettings.asset",
        "UOS 凭据 5 字段 (uosSecret/uosAppid/bucketUuid/bucketName/badgeName)",
        "regex",
        r"^\s*(?:uosSecret|uosAppid|bucketUuid|bucketName|badgeName):.*$",
    ),
]


def git(*args):
    """在仓库根执行 git，返回输出文本；失败返回 None。"""
    proc = subprocess.run(
        ["git"] + list(args),
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        cwd=REPO,
    )
    if proc.returncode != 0:
        return None
    return proc.stdout.decode("utf-8", errors="replace")


# ---------------------------------------------------------------------------
# ProjectSettings.asset 本机字段自动还原（2026-12-29）
#   团结编辑器 / 微信构建工具保存 ProjectSettings 时会把这些字段写回本机值：
#   · expectedBundleIdentifier → 占位值 "com.PixelAdventure.---------------------------"
#     （12-28 08:23:32 实测同批写了 MiniGameConfig；正确值 = com.PixelAdventure.RiftBlade）
#   · autoStreamingId / instantGameAppId → 开 AutoStreaming 时写入的桶地址与 AppId
#     （2026-12-29 主人拍板「不要动这几个字段」，一律还原为入库值：两个 id 为空）
#   · autoStreaming → 同日 23:52 主人拍板 A：只做「仅暂存区还原为 0」，工作区保留本机开关 1
#     （UOS 出包依赖 PlayerSettings.autoStreaming=true，工作区还原成 0 会打回 COS 且不上传首包）
# ---------------------------------------------------------------------------
PS_SETTINGS = "ProjectSettings/ProjectSettings.asset"

# (字段名, 匹配整行的正则（第 1 组捕获原行尾 \r，替换时原样带回，保持文件 CRLF 不被改混）, 入库标准行)
PS_RESTORE_LINES = [
    (
        "expectedBundleIdentifier",
        re.compile(r"^  expectedBundleIdentifier:[^\r\n]*(\r?)", re.M),
        "  expectedBundleIdentifier: com.PixelAdventure.RiftBlade",
    ),
    (
        "autoStreamingId",
        re.compile(r"^  autoStreamingId:[^\r\n]*(\r?)", re.M),
        "  autoStreamingId: ",
    ),
    (
        "instantGameAppId",
        re.compile(r"^  instantGameAppId:[^\r\n]*(\r?)", re.M),
        "  instantGameAppId: ",
    ),
]

EXPECTED_BUNDLE_LINE = PS_RESTORE_LINES[0][2]

# autoStreaming：仅暂存区还原为入库值 0（工作区保留本机开关 1，UOS 出包需要）
AUTOSTREAMING_RE = re.compile(r"^  autoStreaming:[^\r\n]*(\r?)", re.M)
AUTOSTREAMING_LINE = "  autoStreaming: 0"


def fix_ps_settings_text(text):
    """把文本里的本机字段行还原成入库标准行，返回 (新文本, 被改字段名列表)。"""
    new_text = text
    changed = []
    for name, pattern, canonical in PS_RESTORE_LINES:
        before = new_text
        new_text = pattern.sub(lambda m, c=canonical: c + m.group(1), new_text)
        if new_text != before:
            changed.append(name)
    return new_text, changed


def fix_ps_settings_worktree():
    """还原工作区 ProjectSettings.asset 的本机字段；只改这些行，保留换行符与其它改动。"""
    path = os.path.join(REPO, PS_SETTINGS)
    if not os.path.isfile(path):
        return []
    with open(path, "r", encoding="utf-8", newline="") as handle:
        text = handle.read()
    new_text, changed = fix_ps_settings_text(text)
    if not changed:
        return []
    with open(path, "w", encoding="utf-8", newline="") as handle:
        handle.write(new_text)
    return changed


def update_index_blob(path, text):
    """把 text 写成 path 的新暂存区 blob（不动工作区、不把工作区其它改动带进暂存区）。"""
    proc = subprocess.run(
        ["git", "hash-object", "-w", "--stdin"],
        input=text.encode("utf-8"),
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        cwd=REPO,
    )
    if proc.returncode != 0:
        return False
    blob = proc.stdout.decode("utf-8", errors="replace").strip()
    ls = git("ls-files", "-s", "--", path) or ""
    mode = ls.split()[0] if ls.strip() else "100644"
    return git("update-index", "--cacheinfo", "%s,%s,%s" % (mode, blob, path)) is not None


def fix_ps_settings_index():
    """只改暂存区 blob（不动工作区、不把工作区其它改动带进暂存区），供 pre-commit 钩子用。"""
    staged = git("show", ":" + PS_SETTINGS)
    if staged is None:
        return []
    new_text, changed = fix_ps_settings_text(staged)
    if not changed:
        return []
    return changed if update_index_blob(PS_SETTINGS, new_text) else []


def fix_autostreaming_index():
    """暂存区 blob 的 autoStreaming 还原成入库值 0；工作区不动（本机开关 1 供 UOS 出包）。"""
    staged = git("show", ":" + PS_SETTINGS)
    if staged is None:
        return False
    new_text = AUTOSTREAMING_RE.sub(lambda m: AUTOSTREAMING_LINE + m.group(1), staged)
    if new_text == staged:
        return False
    return update_index_blob(PS_SETTINGS, new_text)


# ---------------------------------------------------------------------------
# weixinMiniGameTemplate：仅暂存区还原为 HEAD 原值（2026-12-29 主人拍板「不要动 ProjectSettings」）
#   该字段一机一值（本机 E:\...、HEAD 存的是另一台机器的 Y:\...），两边都是本机路径：
#   · 不能像 autoStreaming 那样连工作区一起还原成 HEAD 值（会把本机模板路径改回不存在的 Y:\，坏掉微信打包）；
#   · 也不适合放进「工作区提醒」，否则编辑器一保存该行就永远提醒。
#   → 只改暂存区 blob：提交里这一行永远等于 HEAD 原值，工作区保留本机路径照常打包。
# ---------------------------------------------------------------------------
TEMPLATE_FIELD = "weixinMiniGameTemplate"
TEMPLATE_RE = re.compile(r"^  weixinMiniGameTemplate:[^\r\n]*(\r?)", re.M)


def fix_template_index():
    """暂存区 blob 的 weixinMiniGameTemplate 行还原成 HEAD 原值；工作区不动。返回是否改动。"""
    staged = git("show", ":" + PS_SETTINGS)
    head = git("show", "HEAD:" + PS_SETTINGS)
    if staged is None or head is None:
        return False
    head_match = TEMPLATE_RE.search(head)
    if head_match is None:
        return False
    head_line = head_match.group(0).rstrip("\r")
    staged_match = TEMPLATE_RE.search(staged)
    if staged_match is not None and staged_match.group(0).rstrip("\r") == head_line:
        return False
    if staged_match is None:
        return False
    new_text = TEMPLATE_RE.sub(lambda m: head_line + m.group(1), staged, count=1)
    if new_text == staged:
        return False
    return update_index_blob(PS_SETTINGS, new_text)


def worktree_ps_settings_bad():
    """工作区本机字段与入库标准行不一致时返回 [(字段名, 当前行, 标准行)]；正常返回 []；文件缺失返回 None。"""
    path = os.path.join(REPO, PS_SETTINGS)
    if not os.path.isfile(path):
        return None
    with open(path, "r", encoding="utf-8", newline="") as handle:
        text = handle.read()
    bad = []
    for name, pattern, canonical in PS_RESTORE_LINES:
        match = pattern.search(text)
        if match is not None and match.group(0).rstrip("\r") != canonical:
            bad.append((name, match.group(0).strip(), canonical.strip()))
    return bad


def extract(text, kind, pattern):
    """从文件内容中抽出敏感字段的文本，供 HEAD 与暂存区对比。"""
    lines = text.splitlines()

    if kind == "regex":
        return "\n".join(line for line in lines if re.match(pattern, line))

    # block: 从 m_BuildProfiles: 起，到下一个同级键（两个空格缩进）为止
    out = []
    inside = False
    for line in lines:
        if not inside:
            if re.match(pattern, line):
                inside = True
                out.append(line)
            continue
        # 同级键形如 "  m_configObjects:"；列表项形如 "  - enabled: 1"，不能当边界
        if len(line) > 2 and line.startswith("  ") and line[2].isalpha():
            break
        out.append(line)
    return "\n".join(out)


def check():
    violations = []

    for path, label, kind, pattern in PROTECTED:
        staged = git("show", ":" + path)
        if staged is None:  # 该文件没进暂存区（未改或只改了工作区）→ 不管
            continue

        head = git("show", "HEAD:" + path)
        if head is None:
            head = ""

        head_value = extract(head, kind, pattern)
        staged_value = extract(staged, kind, pattern)

        if head_value == staged_value:
            continue

        diff = list(
            difflib.unified_diff(
                head_value.splitlines(),
                staged_value.splitlines(),
                fromfile="HEAD:" + path,
                tofile="staged:" + path,
                lineterm="",
                n=1,
            )
        )
        violations.append((path, label, diff))

    return violations


def print_violations(violations):
    print("[GuardLocalSettings] 阻断提交：暂存区包含本机设置或 UOS 凭据改动")
    print()
    for path, label, diff in violations:
        print("  文件: " + path)
        print("  字段: " + label)
        for line in diff[:10]:
            print("    " + line)
        print("  处理: git restore --staged -- \"" + path + "\"")
        print("        （本机值只留工作区，不提交；另一台机器会被带歪）")
        print()
    print("  2026-12-14 本机设置、UOS Secret 均发生过跨机/入库风险，务必还原后再提交。")


def hook_path():
    return os.path.join(REPO, ".git", "hooks", "pre-commit")


def install_hook():
    target = hook_path()
    if os.path.exists(target):
        with open(target, "r", encoding="utf-8", errors="replace") as handle:
            if HOOK_MARKER in handle.read():
                print("[GuardLocalSettings] 钩子已安装，无需重复操作")
                return 0
        print(
            "[GuardLocalSettings] .git/hooks/pre-commit 已存在且不是本脚本管理的，"
            "为免覆盖你的钩子，未安装。请自行在现有钩子中调用："
            "python Tools/GuardLocalSettings.py"
        )
        return 2

    parent = os.path.dirname(target)
    if not os.path.isdir(parent):
        print("[GuardLocalSettings] 找不到 .git/hooks 目录，未安装")
        return 2

    python_exe = sys.executable.replace("\\", "/")
    body = (
        "#!/bin/sh\n"
        "# " + HOOK_MARKER + " (managed by Tools/GuardLocalSettings.py)\n"
        "exec \"" + python_exe + "\" \"Tools/GuardLocalSettings.py\" --hook\n"
    )
    with open(target, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(body)
    os.chmod(target, 0o755)
    print("[GuardLocalSettings] 已安装本机 pre-commit 钩子（不入库）: " + target)
    return 0


def uninstall_hook():
    target = hook_path()
    if not os.path.exists(target):
        print("[GuardLocalSettings] 没有 pre-commit 钩子，无需卸载")
        return 0
    with open(target, "r", encoding="utf-8", errors="replace") as handle:
        content = handle.read()
    if HOOK_MARKER not in content:
        print("[GuardLocalSettings] 现有钩子不是本脚本安装的，未删除")
        return 2
    os.remove(target)
    print("[GuardLocalSettings] 已卸载: " + target)
    return 0


REPO = subprocess.run(
    ["git", "rev-parse", "--show-toplevel"],
    stdout=subprocess.PIPE,
    stderr=subprocess.PIPE,
).stdout.decode("utf-8", errors="replace").strip()

if not REPO or not os.path.isdir(REPO):
    print("[GuardLocalSettings] 无法定位 git 仓库根目录")
    sys.exit(2)

if "--install-hook" in sys.argv:
    sys.exit(install_hook())
if "--uninstall-hook" in sys.argv:
    sys.exit(uninstall_hook())

try:
    if "--fix" in sys.argv:
        changed = fix_ps_settings_worktree()
        print("[GuardLocalSettings] " + (
            "已还原工作区 ProjectSettings.asset 本机字段: " + ", ".join(changed)
            if changed else "工作区 ProjectSettings.asset 本机字段均已是入库值"))
        sys.exit(0)
    if "--hook" in sys.argv:
        fixed_w = fix_ps_settings_worktree()
        fixed_i = fix_ps_settings_index()
        fixed = sorted(set(fixed_w) | set(fixed_i))
        if fixed:
            print("[GuardLocalSettings] 已自动还原 ProjectSettings.asset 本机字段: " + ", ".join(fixed)
                  + "（团结编辑器/微信构建工具保存时会写回本机值）")
        if fix_autostreaming_index():
            print("[GuardLocalSettings] 已把暂存区 autoStreaming 还原为入库值 0（工作区本机开关不动，UOS 出包用）")
        if fix_template_index():
            print("[GuardLocalSettings] 已把暂存区 weixinMiniGameTemplate 还原为 HEAD 原值（工作区本机路径不动）")
    found = check()
except Exception as error:  # 脚本自身出错不能静默放行
    print("[GuardLocalSettings] 检查失败: " + repr(error))
    sys.exit(2)

if found:
    print_violations(found)
    sys.exit(1)

bad = worktree_ps_settings_bad()
if bad:
    print("[GuardLocalSettings] 提醒：工作区 ProjectSettings.asset 的本机字段被改：")
    for name, cur, want in bad:
        print("  " + name + " 当前: " + cur)
        print("  " + name + " 正确: " + want)
    print("  跑 `python Tools/GuardLocalSettings.py --fix` 还原（通常是团结编辑器/微信构建工具保存时写的，提交会被自动还原）")
    sys.exit(1)

print("[GuardLocalSettings] PASS - 暂存区没有本机设置改动，工作区 ProjectSettings.asset 本机字段正确")
sys.exit(0)
