# -*- coding: utf-8 -*-
"""
Guardrails.py —— 防复发闸门（对应 Docs/模块化与防复发方案_2026-09-26.md 规则 R4「修复即断言」）。

背景：项目里有些 bug 修好过几天又回来，根因是「修过的东西被改回去时没人报错」。
最硬的证据是提交 e3f176f7：
    fix(core): Singleton 构造期访问 isPlaying 抛 UnityException —— 重新应用 9-15 的修复
同一个修复被应用了两次，说明中间有提交把它冲掉了，而当时没有任何东西拦住。

本脚本把「已经复发过的点」写成断言：谁再改回去，提交前就会当场叫。

用法：
    python Tools/Guardrails.py          # 体检，有问题列出来
    python Tools/Guardrails.py --strict # 有 ERROR 项时退出码 1（可接进提交流程）

退出码：0 = 通过；1 = 存在 ERROR（或 --strict 下存在 WARN）；2 = 脚本自身跑不起来。

新增断言的约定：
    每修一个「复发过」的 bug，就在 CHECKS 里加一条，注释写清：哪天修的、被冲掉过几次、
    正确的样子是什么。别写模糊断言，要写能一眼看出「对/错」的那种。
"""

import os
import re
import sys
import subprocess

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
SCRIPTS = os.path.join(ROOT, "Assets", "Scripts")

ERRORS = []
WARNS = []


def err(check, msg):
    ERRORS.append("[%s] %s" % (check, msg))


def warn(check, msg):
    WARNS.append("[%s] %s" % (check, msg))


def read(rel):
    p = os.path.join(ROOT, rel)
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8-sig") as f:
        return f.read()


def iter_cs():
    for dirpath, _, filenames in os.walk(SCRIPTS):
        for fn in filenames:
            if fn.endswith(".cs"):
                yield os.path.join(dirpath, fn)


# ---------------------------------------------------------------------------
# G1 职业图标单一入口（2026-09-26 收口）
#     同一个「职业图标」曾有三套资源 + 四个加载函数，主人两次反馈「总和玩家职业icon搞混」。
#     现在唯一入口是 Data/JobIconResolver.cs，其余一律 [Obsolete] 转调。
#     谁再直接调旧名、或新拼一条路径，旧图就会回来 —— 这里拦住。
# ---------------------------------------------------------------------------
def check_g1_job_icon():
    name = "G1 职业图标单一入口"
    resolver = os.path.join(SCRIPTS, "Data", "JobIconResolver.cs")
    if not os.path.exists(resolver):
        err(name, "找不到 Assets/Scripts/Data/JobIconResolver.cs —— 唯一入口没了，旧入口会复活")
        return

    obsolete_call = re.compile(r'(?:MercHireSession\s*\.\s*(?:LoadJobIcon|JobIconFile)\s*\()')
    for path in iter_cs():
        with open(path, encoding="utf-8-sig") as f:
            for i, line in enumerate(f, 1):
                if obsolete_call.search(line):
                    err(name, "已废弃的旧入口被调用：%s:%d  %s"
                        % (os.path.relpath(path, ROOT), i, line.strip()[:100]))

    # 新拼第四套路径：只允许 JobIconResolver.cs 里出现
    hardcode = re.compile(r'"Icons/(?:职业icon|Job)"')
    for path in iter_cs():
        if os.path.abspath(path) == os.path.abspath(resolver):
            continue
        with open(path, encoding="utf-8-sig") as f:
            for i, line in enumerate(f, 1):
                if hardcode.search(line):
                    warn(name, "出现硬编码图标目录（应统一走 JobIconResolver.CombatBadge）：%s:%d  %s"
                         % (os.path.relpath(path, ROOT), i, line.strip()[:100]))


# ---------------------------------------------------------------------------
# G2 Singleton 构造期保护（9-15 首次修复 → 被冲掉 → 9-26 重新应用，防第三次）
#     Application.isPlaying 在 MonoBehaviour 构造期访问会抛 UnityException。
#     正确样子：每一处读 Application.isPlaying 的前面都必须有 try 包住。
# ---------------------------------------------------------------------------
def check_g2_singleton():
    name = "G2 Singleton 构造期保护"
    txt = read(os.path.join("Assets", "Scripts", "Core", "Singleton.cs"))
    if txt is None:
        err(name, "找不到 Core/Singleton.cs")
        return

    hits = list(re.finditer(r"Application\.isPlaying", txt))
    if not hits:
        err(name, "Singleton.cs 里读不到 Application.isPlaying —— 9-15/9-26 的修复被改没了")
        return

    for m in hits:
        # 注释里提到 Application.isPlaying 不算真实调用，跳过
        line_start = txt.rfind("\n", 0, m.start()) + 1
        line_end = txt.find("\n", m.start())
        line_txt = txt[line_start:line_end if line_end != -1 else len(txt)].strip()
        if line_txt.startswith("//") or line_txt.startswith("*") or line_txt.startswith("/*"):
            continue

        head = txt[max(0, m.start() - 400):m.start()]
        line_no = txt.count("\n", 0, m.start()) + 1
        if "try" not in head:
            err(name, "第 %d 行读 Application.isPlaying 没有 try 包住 —— 构造期会抛 UnityException"
                "（这个修复在 9-15 做过、被冲掉、9-26 重新应用过一次，别让它第三次发生）" % line_no)


# ---------------------------------------------------------------------------
# G3 铁律：不许私自改 prefab / meta / asset / unity
#     只提示不拦（主人自己改 prefab 是正常操作），但要让改动在提交前被看见。
# ---------------------------------------------------------------------------
def check_g3_prefab():
    name = "G3 预制体改动提醒"
    try:
        r = subprocess.run(["git", "status", "--porcelain"], cwd=ROOT,
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
    except Exception:
        return
    if r.returncode != 0:
        return
    for line in r.stdout.splitlines():
        if len(line) < 4:
            continue
        # 只看「已跟踪文件被改动」(M/A/D/R/C)，跳过 ?? 未跟踪 —— 新增脚本自带的 .meta 是正常的
        if line[0] not in "MADRC":
            continue
        path = line[3:].strip().strip('"')
        if path.endswith((".prefab", ".meta", ".asset", ".unity")):
            warn(name, "工作区改动了引擎文件：%s（确认是本人改的再提交）" % path)


# ---------------------------------------------------------------------------
# G4 跨资源回退清单（2026-09-26 建，信息级）
#     模式：`A ?? B`，其中 B 是另一套取图 / 取数据的调用 —— 取不到 A 就悄悄换成 B。
#     这正是「职业 icon 搞混」的同款机制（取不到四分类就换成职业立绘头像）。
#     全项目目前 35 处，过半是 GetComponent??GetComponentInChildren 的组件查找容错（正常），
#     其余多数也是有意的兼容设计（如 SkillRegistry:76 一个技能两个 id，注释里写明了）。
#     所以这里**不报错**，只每次列出来：你改动相关文件时，知道旁边还埋着一条回退路径。
# ---------------------------------------------------------------------------
def check_g4_fallback_inventory():
    name = "G4 跨资源回退清单"
    # 排除组件查找容错（GetComponent* 系列）
    pat = re.compile(r"\?\?(?![:=])\s*((?:Resources\.Load\w*\s*[<(\w]"
                     r"|[\w\.]+\.(?:Load|TryLoad|Get|TryGet|GetHead|GetIcon|GetSprite|GetPortrait|Resolve)\w*\s*[(<]))")
    hits = []
    for path in iter_cs():
        with open(path, encoding="utf-8-sig") as f:
            for i, line in enumerate(f, 1):
                s = line.strip()
                if s.startswith("//"):
                    continue
                if not pat.search(line):
                    continue
                if "GetComponent" in line:
                    continue
                hits.append("%s:%d  %s" % (os.path.relpath(path, ROOT), i, s[:96]))
    if hits:
        print("    （信息）跨资源回退 %d 处，改这些文件时留意旁边还埋着回退路径：" % len(hits))
        for h in hits:
            print("      " + h)


# ---------------------------------------------------------------------------
# G5 堵增量：本次改动里不许新增 public static Xxx Instance（2026-09-26 建）
#     现有 59 个单例**不动**（它们正在工作），但新的全局状态不许再造 —— 那是不受控的
#     跨场景残留来源（59 单例 + 51 文件 DontDestroyOnLoad + 204 静态字段已经够多了）。
#     新系统请走 Core/ServiceRegistry.cs 登记。
#     判定范围是「本次改动新增的行」+「新增的未跟踪 .cs」，所以不会误报存量。
# ---------------------------------------------------------------------------
def check_g5_new_singleton():
    name = "G5 新增单例堵增量"
    pat = re.compile(r"public\s+static\s+[\w<>\[\]?\.]+\s+Instance\b")
    try:
        r = subprocess.run(["git", "diff", "HEAD", "-U0", "--", "*.cs"], cwd=ROOT,
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
        added = [l[1:] for l in r.stdout.splitlines()
                 if l.startswith("+") and not l.startswith("+++")]
    except Exception:
        added = []

    new_files = []
    try:
        r2 = subprocess.run(["git", "ls-files", "--others", "--exclude-standard"], cwd=ROOT,
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
        new_files = [f.strip() for f in r2.stdout.splitlines() if f.strip().endswith(".cs")]
    except Exception:
        pass

    for fn in new_files:
        p = os.path.join(ROOT, fn)
        if os.path.exists(p):
            with open(p, encoding="utf-8-sig") as f:
                added.extend(f.read().splitlines())

    for l in added:
        s = l.strip()
        # 注释里提到 "public static Xxx Instance" 不算真实声明（G2 也踩过同样的坑）
        if s.startswith("//") or s.startswith("*") or s.startswith("/*"):
            continue
        if pat.search(l):
            warn(name, "本次改动新增了单例：%s —— 新系统请改用 ServiceRegistry.Register/Get"
                 % s[:100])


# ---------------------------------------------------------------------------
# G6 堵增量：本次改动里不许新增 PlayerPrefs 直接调用（2026-09-26 建）
#     存档规范层是 Core/SaveSystem.cs（写 player.dat 文件），而不是 PlayerPrefs。
#     但全项目仍有 13 个文件直接散调 PlayerPrefs（GameAudio / MainQuestSystem /
#     BattleStateSaver / CharacterUI / SettingsPopupUI / QuestHudBar / ...），
#     属 8.3「存档入口收口」要治理的对象。
#     这里不碰既有 13 个文件（只扫「本次新增行 + 新增 .cs」），但**新的持久化
#     状态必须走 SaveSystem / SaveData**，不允许再散一个 PlayerPrefs 进去 ——
#     否则以后收口时又要翻一遍这些文件。
# ---------------------------------------------------------------------------
def check_g6_new_playerprefs():
    name = "G6 新增 PlayerPrefs 堵增量"
    pat = re.compile(r"\bPlayerPrefs\.")
    try:
        r = subprocess.run(["git", "diff", "HEAD", "-U0", "--", "*.cs"], cwd=ROOT,
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
        added = [l[1:] for l in r.stdout.splitlines()
                 if l.startswith("+") and not l.startswith("+++")]
    except Exception:
        added = []

    new_files = []
    try:
        r2 = subprocess.run(["git", "ls-files", "--others", "--exclude-standard"], cwd=ROOT,
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
        new_files = [f.strip() for f in r2.stdout.splitlines() if f.strip().endswith(".cs")]
    except Exception:
        pass

    for fn in new_files:
        p = os.path.join(ROOT, fn)
        if os.path.exists(p):
            with open(p, encoding="utf-8-sig") as f:
                added.extend(f.read().splitlines())

    for l in added:
        s = l.strip()
        # 注释里提到 PlayerPrefs 不算真实调用（G2/G5 都踩过注释误报的坑）
        if s.startswith("//") or s.startswith("*") or s.startswith("/*"):
            continue
        if pat.search(l):
            warn(name, "本次改动新增了 PlayerPrefs 直接调用：%s —— 新持久化状态请走 SaveSystem/SaveData，别再散一个 PlayerPrefs" % s[:100])


# ---------------------------------------------------------------------------
# G7 分辨率适配代码「各界面各自写」（2026-09-27 主人拍板，建此闸门）
#     主人原话：「注意不要写到所有适配的文件 每个界面单独一个文件 写到单独的界面代码里 以后也是」
#     背景：适配逻辑一进通用文件，就会同时作用到所有界面 —— 改了 A 界面连带弄坏 B 界面，
#     正是「改好又坏」的复发路径。所以：
#       - UiLayoutStretch.cs / UICanvasSetup.cs / DesignAspectLetterbox.cs / BattleViewportFit.cs
#         只允许放【判定工具】与【按名字/角色泛化的通用动作】，不许出现具体界面名 / 具体节点名。
#       - 每个界面的适配请写在自己文件里（如 AdventureUI.ApplyAdventureFit / DailyLoginUI.ApplyFit）。
#     判定范围：本次改动新增的行 + 新增的未跟踪 .cs（不翻存量，避免误报历史代码）。
# ---------------------------------------------------------------------------
UI_COMMON_FILES = (
    "Assets/Scripts/UI/UiLayoutStretch.cs",
    "Assets/Scripts/Core/UICanvasSetup.cs",
    "Assets/Scripts/Core/DesignAspectLetterbox.cs",
    "Assets/Scripts/Core/BattleViewportFit.cs",
)
# 具体界面名 / 具体节点名（出现即说明通用文件里混入了某个界面的专用逻辑）
UI_SPECIFIC_TOKENS = re.compile(
    r"\b(?:AdventureUI|DailyLoginUI|RewardPopup|CharacterUI|GuildHallUI|TavernUI|TalentUI"
    r"|SkillSelectUI|WorldMapPopup|BattleStageMapUI|QuestHudBar|MainBottomNav)"
    r"\b|RightContent|LeftSidebar|DetailPanel|MapRoot")


def check_g7_ui_fit_location():
    name = "G7 适配代码各界面各自写"
    try:
        r = subprocess.run(["git", "diff", "HEAD", "-U0", "--", "*.cs"], cwd=ROOT,
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
        diff = r.stdout
    except Exception:
        return

    cur_file = None
    for line in diff.splitlines():
        if line.startswith("+++ b/"):
            cur_file = line[6:].strip().replace("\\", "/")
            continue
        if not line.startswith("+") or line.startswith("+++"):
            continue
        if cur_file not in UI_COMMON_FILES:
            continue
        s = line[1:].strip()
        # 注释行不算（G2/G5/G6 都踩过注释误报的坑）
        if s.startswith("//") or s.startswith("*") or s.startswith("/*"):
            continue
        if UI_SPECIFIC_TOKENS.search(s):
            warn(name, "通用文件里出现具体界面/节点名，适配逻辑应写在该界面自己的脚本里："
                       "%s  %s" % (cur_file, s[:96]))

    # 新增的未跟踪 .cs 也一并看
    try:
        r2 = subprocess.run(["git", "ls-files", "--others", "--exclude-standard"], cwd=ROOT,
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
        news = [f.strip().replace("\\", "/") for f in r2.stdout.splitlines() if f.strip().endswith(".cs")]
    except Exception:
        news = []
    for f in news:
        if f in UI_COMMON_FILES:
            warn(name, "新增了通用适配文件 %s —— 适配请写在各界面自己的脚本里（第 0.1 节）" % f)



# ---------------------------------------------------------------------------
# G8 UI 单一写入者（2026-11-05 主人「彻底根治、不要反复打补丁」）
#     背景：邮件标题重叠 / 头像列表偏移 / 恭喜升级属性行不齐 / 任务弹窗排版，
#     历史上反复出现，根因都是「预制体摆一套几何/字体，运行时代码再覆盖一套」。
#     今天已把真源收敛到 prefab + BackpackGridVisual.IconScaleByKind 一张表，
#     并删掉所有运行时纠正层；这里钉住「纠正层不许回来」。
#     prefab 的几何/字体数值不变式由 Assets/Editor/UiLayoutInvariantSelfCheck.cs
#     （Tools/自检/UI 布局不变式）用引擎 API 校验，两边分工不重复。
# ---------------------------------------------------------------------------
def check_g8_ui_single_writer():
    name = "G8 UI 单一写入者"

    def read(rel):
        p = os.path.join(ROOT, rel.replace("/", os.sep))
        if not os.path.exists(p):
            return None
        try:
            return open(p, "rb").read().decode("utf-8", "ignore")
        except Exception:
            return None

    mail = read("Assets/Scripts/UI/MailListUI.cs")
    if mail and "GetWorldCorners" in mail and "sizeDelta" in mail:
        err(name, "MailListUI.cs 又出现「世界坐标算差写进 sizeDelta」的运行时几何纠正层"
                  "（不同分辨率必然复发）；标题几何真源只在 MailListWindow.prefab")

    level_up = read("Assets/Scripts/UI/LevelUpPopup.cs")
    if level_up and ("UnifyRowTextStyle" in level_up or "t.fontSize = 36" in level_up):
        err(name, "LevelUpPopup.cs 又出现运行时字体/字号纠正层；"
                  "第二行字体与字号真源只在 恭喜升级.prefab")

    avatar = read("Assets/Scripts/UI/AvatarSelectPopup.cs")
    if avatar and ("ViewLeftInset" in avatar or "ListShiftX" in avatar):
        err(name, "AvatarSelectPopup.cs 又出现左右偏移常量（11-03 / 11-05 反复三次）；"
                  "视口应恒等于 panl 全宽，每行居中")

    bgv = read("Assets/Scripts/UI/BackpackGridVisual.cs")
    if bgv and ("displayIconScaleDelta" in bgv or "static readonly float[] IconScaleByKind" not in bgv):
        err(name, "BackpackGridVisual.cs 的展示位图标缩放真源被拆散；"
                  "应只有 IconScaleByKind 一张表，收集层只传 DisplayIconKind")

    quest = read("Assets/Scripts/UI/AdventureLogUI.cs")
    if quest and quest.count("taskLayout: true") != 2:
        err(name, "主线/支线任务弹窗的 taskLayout: true 应恰好 2 处，实为 %d；"
                  "排版会被改回通用布局" % quest.count("taskLayout: true"))


# ---------------------------------------------------------------------------
# G9 金币/钻石单一写入者（2026-11-22 建）
#     唯一出口：Assets/Scripts/Systems/ResourceWallet.cs 的
#     ResourceWallet.Add(ResourceType, long, ...) / GrantMercGold；钻石扣费走
#     TrySpendDiamond。全项目 242 处调用都走它，不存在散落写入。
#     本闸门只堵增量：存量一律不扫（G6 同款口径，避免误报历史代码），新写的 C#
#     不许再出现「存档对象 . 金币/钻石字段 直接赋值/累加」——绕过钱包的发放会
#     丢掉上限/溢出转邮件/埋点/每日金币计数/统一 toast，是典型的「改好又坏」复发点。
#     正确写法：ResourceWallet.Add(ResourceType.Gold, amount, ...) /
#     ResourceWallet.GrantMercGold(...)（佣兵币）/ TrySpendDiamond(...)（扣钻石）。
#     局部变量 totalGold/bonusGold/currentGold/gotGold/needGold/costGold 的 += 是
#     纯计算、合法；mail/reward/r/v 等对象的 diamond 字段是奖励数据包而非玩家存档，
#     同样不报。
# ---------------------------------------------------------------------------
def check_g9_wallet_single_writer():
    name = "G9 金币/钻石单一写入者"
    # totalGold 是 SaveData 专属金币字段名，任意对象前缀都视为存档写入；
    # diamond 需配合明确的存档对象前缀，避免把 mail.diamond / r.diamond 这类
    # 奖励数据包字段误判成存档写入。=(?!=) 排除 == 比较。
    pat = re.compile(
        r"\.\s*totalGold\s*(?:\+=|-=|\*=|/=|=(?!=))"
        r"|\b(?:SaveSystem\s*\.\s*Instance\s*\.\s*Data|SaveData(?:\s*\.\s*Current)?"
        r"|playerData|saveData|save|data|sd|current|curData)"
        r"\s*\.\s*(?:diamond|gold)\s*(?:\+=|-=|\*=|/=|=(?!=))"
    )
    try:
        r = subprocess.run(["git", "diff", "HEAD", "-U0", "--", "*.cs"], cwd=ROOT,
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
        added = [l[1:] for l in r.stdout.splitlines()
                 if l.startswith("+") and not l.startswith("+++")]
    except Exception:
        added = []

    new_files = []
    try:
        r2 = subprocess.run(["git", "ls-files", "--others", "--exclude-standard"], cwd=ROOT,
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
        new_files = [f.strip() for f in r2.stdout.splitlines() if f.strip().endswith(".cs")]
    except Exception:
        pass

    for fn in new_files:
        p = os.path.join(ROOT, fn)
        if os.path.exists(p):
            with open(p, encoding="utf-8-sig") as f:
                added.extend(f.read().splitlines())

    for l in added:
        s = l.strip()
        # 注释里提到存档字段不算真实写入（G2/G5/G6 都踩过注释误报的坑）
        if s.startswith("//") or s.startswith("*") or s.startswith("/*"):
            continue
        if pat.search(l):
            warn(name, "本次改动新增了绕过 ResourceWallet 的存档金币/钻石写入：%s —— "
                       "发放请走 ResourceWallet.Add/GrantMercGold，扣钻石走 TrySpendDiamond" % s[:100])


# ---------------------------------------------------------------------------
# G10 UI 适配单一出口（2026-12-14 主人拍板：①只做架构治理 ②启动兜底统一到单一出口
#     ③文档要写 ④本闸门做 ERROR 级）
#
#     背景：matchWidthOrHeight 曾有四处真相源，谁后跑谁说了算 ——
#       ① UICanvasSetup.Apply / BattleViewportFit.Apply → DesignAspectLetterbox.ResolveUiMatch()
#       ② WeChatMiniGameConfig.EnsureDesignResolution() 全量扫 scaler 拍死 GameConfig.UI_MATCH(=1)
#       ③ 界面脚本里散落写死 0.5f / 0f
#       ④ Editor 预制体构造器写死 720x1280 与 match
#
#     2026-12-14 实测（诊断依据，勿再重复怀疑）：
#       - Boot.unity / Town.unity / Battle.unity 三个业务场景**零 CanvasScaler**，
#         全项目 UI 都是运行时从预制体实例化的；
#       - EnsureDesignResolution() 只有两个调用点：BootManager.Start()（Boot 场景无 Canvas
#         → FindObjectsOfType 空转）与 AutoGameInitializer.Initialize():81（**仅二次进战**）。
#         即该兜底 0 覆盖收益，唯一实际效果是把全量 scaler（含 DDOL 弹窗）强改回 1，
#         已造成 DailyLoginUI.Show.cs:19-23 记载的「二次进战后瘦屏弹窗被放大裁切」。
#
#     正确写法：一律 scaler.matchWidthOrHeight = DesignAspectLetterbox.ResolveUiMatch();
#     豁免：全屏盖板（黑底 / 闪屏）必须恒按宽铺满整屏，属故意特例 ——
#           在该行或上一行写注释 `// fit-exempt: <理由>` 显式放行，别用沉默绕过。
# ---------------------------------------------------------------------------
FIT_EXEMPT_MARK = "fit-exempt"
MATCH_ASSIGN = re.compile(r"matchWidthOrHeight\s*=\s*([^;]+);")
MATCH_OK = "ResolveUiMatch()"


def check_g10_ui_match_single_source():
    name = "G10 UI 适配单一出口"

    # ① 运行时脚本：match 只许来自 ResolveUiMatch()（或显式 fit-exempt）
    for path in iter_cs():
        rel = os.path.relpath(path, ROOT).replace("\\", "/")
        # 该文件由下面第 ② 条专门盯，避免同一行重复报两次
        if rel.endswith("Platform/WeChatMiniGameConfig.cs"):
            continue
        with open(path, encoding="utf-8-sig") as f:
            lines = f.read().splitlines()
        for i, line in enumerate(lines):
            s = line.strip()
            # 注释行不算（G2/G5/G6/G7 都踩过注释误报的坑）
            if s.startswith("//") or s.startswith("*") or s.startswith("/*"):
                continue
            m = MATCH_ASSIGN.search(line)
            if not m:
                continue
            rhs = m.group(1).strip()
            if MATCH_OK in rhs:
                continue
            prev = lines[i - 1] if i > 0 else ""
            if FIT_EXEMPT_MARK in line or FIT_EXEMPT_MARK in prev:
                continue
            err(name, "match 有第二出口（应统一走 DesignAspectLetterbox.ResolveUiMatch()；"
                      "确是故意特例请加 // fit-exempt: 理由）：%s:%d  %s"
                      % (rel, i + 1, s[:96]))

    # ② 启动兜底：EnsureDesignResolution 不许再碰 match（它一跑就把全量 scaler 拍回 1）
    cfg = read("Assets/Scripts/Platform/WeChatMiniGameConfig.cs")
    if cfg is None:
        err(name, "找不到 Assets/Scripts/Platform/WeChatMiniGameConfig.cs")
    else:
        body = cfg
        idx = cfg.find("EnsureDesignResolution")
        if idx >= 0:
            # 粗取方法体：从签名后第一个 '{' 到配对的 '}'
            b = cfg.find("{", idx)
            if b >= 0:
                depth, end = 0, len(cfg)
                for j in range(b, len(cfg)):
                    if cfg[j] == "{":
                        depth += 1
                    elif cfg[j] == "}":
                        depth -= 1
                        if depth == 0:
                            end = j + 1
                            break
                body = cfg[b:end]
        for i, line in enumerate(body.splitlines(), 1):
            if "matchWidthOrHeight" in line and not line.strip().startswith("//"):
                err(name, "EnsureDesignResolution 又写回 match（会把全量 CanvasScaler 拍回 1，"
                          "瘦屏弹窗必被放大裁切）：WeChatMiniGameConfig.cs EnsureDesignResolution 内 %s"
                          % line.strip()[:96])

    # ③ Editor 构造器：0.5f 是「半匹配」凭感觉调参的典型气味（1f/0f 属出厂默认，不报）
    ed = os.path.join(ROOT, "Assets", "Editor")
    if os.path.isdir(ed):
        for dirpath, _, filenames in os.walk(ed):
            for fn in filenames:
                if not fn.endswith(".cs"):
                    continue
                p = os.path.join(dirpath, fn)
                rel = os.path.relpath(p, ROOT).replace("\\", "/")
                with open(p, encoding="utf-8-sig") as f:
                    for i, line in enumerate(f, 1):
                        s = line.strip()
                        if s.startswith("//"):
                            continue
                        m = MATCH_ASSIGN.search(line)
                        if m and m.group(1).strip() in ("0.5f", "0.5F"):
                            warn(name, "预制体构造器写死 match=0.5f（半匹配＝凭感觉调参，"
                                       "改用 ResolveUiMatch 或 GameConfig 常量）：%s:%d  %s"
                                       % (rel, i, s[:96]))


# ---------------------------------------------------------------------------
# G11 主线掉落单一真源（2026-12-27）
#     历史：「第 1 章整章只掉金币经验 / 第 2 章起 Boss 掉钻石·卷轴·天赋石」这类规则曾写死在 5 个 .cs 里，
#     预览与真掉落各写一套 → 反复对不上（主人原话「不要写死到代码里 要不总是改错了」）。
#     现在真源 = Assets/Data/Source/Tables/stage_drop_rule.csv，实际发放（Settlement / MonsterDeath /
#     StagePortal）与冒险页「可能掉落」预览都只读 StageDropRuleTable。
#     本断言拦三类复发：
#       ① 掉落代码里又出现写死的章节门槛（CurrentChapter / _selectedChapter / farmChapter 与 1 比较）
#       ② 规则表 csv / bytes 缺失或不同步（改了 csv 忘了同步 bytes）
#       ③ 预览不再走 StageDropRuleTable（又自己写一套掉落清单）
# ---------------------------------------------------------------------------
def check_g11_stage_drop_rule():
    name = "G11 主线掉落单一真源"
    csv_rel = "Assets/Data/Source/Tables/stage_drop_rule.csv"
    bytes_rel = "Assets/Resources/Data/Tables/stage_drop_rule.bytes"
    csv_p = os.path.join(ROOT, csv_rel)
    bytes_p = os.path.join(ROOT, bytes_rel)
    if not os.path.exists(csv_p):
        err(name, "规则表缺失：%s（主线掉落真源，缺了主线除金币/经验外全不掉）" % csv_rel)
    if not os.path.exists(bytes_p):
        err(name, "规则表 bytes 缺失：%s（跑 Tools/sync_table_bytes.py stage_drop_rule）" % bytes_rel)
    if os.path.exists(csv_p) and os.path.exists(bytes_p):
        with open(csv_p, "rb") as f:
            cb = f.read()
        with open(bytes_p, "rb") as f:
            bb = f.read()
        if cb[:3] == b"\xef\xbb\xbf":
            cb = cb[3:]
        if cb != bb:
            err(name, "规则表 csv 与 bytes 不一致（改了 csv 没跑 Tools/sync_table_bytes.py stage_drop_rule）：%s"
                % csv_rel)

    gate = re.compile(r"(?:CurrentChapter|_selectedChapter|farmChapter)\s*(?:>=|<=|==|!=|>|<)\s*1\b")
    watch = [
        "Assets/Scripts/Managers/BattleManager.Settlement.cs",
        "Assets/Scripts/Managers/BattleManager.MonsterDeath.cs",
        "Assets/Scripts/Managers/BattleManager.StagePortal.cs",
        "Assets/Scripts/UI/AdventureUI.Drops.cs",
    ]
    for rel in watch:
        txt = read(rel)
        if txt is None:
            continue
        for i, line in enumerate(txt.splitlines(), 1):
            code = line.split("//", 1)[0]
            if gate.search(code):
                err(name, "掉落代码又写死章节门槛（应改 stage_drop_rule.csv，不要写死 chapter>1）：%s:%d  %s"
                    % (rel, i, line.strip()[:96]))

    drops = read("Assets/Scripts/UI/AdventureUI.Drops.cs")
    if drops is not None and "StageDropRuleTable.GetPreviewRules(" not in drops:
        err(name, "AdventureUI.Drops.cs 没走 StageDropRuleTable.GetPreviewRules"
                  "（预览自己写一套掉落清单会再次和真掉落对不上）")
    if not os.path.exists(os.path.join(SCRIPTS, "Config", "StageDropRuleTable.cs")):
        err(name, "缺少 Assets/Scripts/Config/StageDropRuleTable.cs（规则表加载器）")


def check_g12_activity_drop_rule():
    """活动副本 / 羁绊 / 支线岛 / 竞技场 掉落单一真源（2026-12-27 新增）。

    背景：这些数值原先写死在 MercGrowInventory / GameConfig / ActivityDungeonDefs / MercFavorDefs /
    SideIslandDefs / ArenaRules / MonsterDeath 七个文件里，主人反复说「整理到数据表里 不要写死到代码里」。
    正确样子：数值只在 Assets/Data/Source/Tables/activity_drop.csv，代码一律查 ActivityDropTable。
    谁再写死这个检查会叫。
    """
    name = "G12 活动/支线/竞技场掉落单一真源"
    csv_rel = "Assets/Data/Source/Tables/activity_drop.csv"
    bytes_rel = "Assets/Resources/Data/Tables/activity_drop.bytes"
    csv_p = os.path.join(ROOT, csv_rel)
    bytes_p = os.path.join(ROOT, bytes_rel)
    if not os.path.exists(csv_p):
        err(name, "规则表缺失：%s（活动/支线/竞技场掉落真源）" % csv_rel)
    if not os.path.exists(bytes_p):
        err(name, "规则表 bytes 缺失：%s（跑 Tools/sync_table_bytes.py activity_drop）" % bytes_rel)
    if os.path.exists(csv_p) and os.path.exists(bytes_p):
        with open(csv_p, "rb") as f:
            cb = f.read()
        with open(bytes_p, "rb") as f:
            bb = f.read()
        if cb[:3] == b"\xef\xbb\xbf":
            cb = cb[3:]
        if cb != bb:
            err(name, "规则表 csv 与 bytes 不一致（改了 csv 没跑 Tools/sync_table_bytes.py activity_drop）")

    for rel in [
        "Assets/Scripts/Systems/MercGrowInventory.cs",
        "Assets/Scripts/Core/GameConfig.Combat.cs",
        "Assets/Scripts/Config/ActivityDungeonDefs.cs",
        "Assets/Scripts/Config/MercFavorDefs.cs",
        "Assets/Scripts/Config/SideIslandDefs.cs",
        "Assets/Scripts/Managers/BattleManager.MonsterDeath.cs",
        "Assets/Scripts/Combat/ArenaRules.cs",
        "Assets/Scripts/UI/AdventureUI.Drops.cs",
    ]:
        txt = read(rel)
        if txt is not None and "ActivityDropTable" not in txt:
            err(name, "%s 没走 ActivityDropTable（活动/支线/竞技场掉落数值应读 activity_drop.csv，不要写死）" % rel)

    bans = [
        ("Assets/Scripts/Systems/MercGrowInventory.cs", re.compile(r"difficulty\s*==\s*[12]\b"),
         "副本掉落又按 difficulty 写死概率/数量"),
        ("Assets/Scripts/Core/GameConfig.Combat.cs", re.compile(r"case\s+1:\s*return\s+800"),
         "金币本三档通关金又写死"),
        ("Assets/Scripts/Config/ActivityDungeonDefs.cs", re.compile(r"GoldWeight(Normal|Elite|Boss)\s*=\s*\d"),
         "金币本逐怪分摊权重又写死"),
        ("Assets/Scripts/Config/MercFavorDefs.cs", re.compile(r"BondClearDiamond(Common|Rare|Legendary)\s*=\s*\d"),
         "羁绊首通钻石又写死"),
        ("Assets/Scripts/Config/SideIslandDefs.cs", re.compile(r"goldReward\s*=\s*\d"),
         "支线岛通关奖励又写死"),
        ("Assets/Scripts/Combat/ArenaRules.cs", re.compile(r"WinGold\s*=\s*\d"),
         "竞技场胜利金币又写死"),
        ("Assets/Scripts/UI/AdventureUI.Drops.cs", re.compile(r"BadgePreviewTiersByDropRate"),
         "活动副本预览又写死档位表（应读 ActivityDropTable）"),
    ]
    for rel, pat, msg in bans:
        txt = read(rel)
        if txt is None:
            continue
        for i, line in enumerate(txt.splitlines(), 1):
            code = line.split("//", 1)[0]
            if pat.search(code):
                err(name, "%s（应改 activity_drop.csv）：%s:%d  %s" % (msg, rel, i, line.strip()[:96]))


def check_g13_table_bytes_consistency():
    """所有数据表：源表 CSV 与运行时 bytes 的「数据行」必须一致（2027-01-01 新增，D7 防复发）。

    背景：`stage_event` 源表 CSV 里 E02 是启用行，而 `stage_event.bytes` 里 E02 被注释停用 ——
    运行时按 bytes 走，但只要有人重跑表同步就会把 E02 重新激活（行为级不一致）。
    口径：注释行（# 开头）与空行不参与比对（历史注释漂移不算）；数据行集合/内容有任何差异即 ERROR，
    提示跑 `python Tools/sync_table_bytes.py <表名>`。
    """
    name = "G13 数据表 CSV↔bytes 一致性"
    src_dir = os.path.join(ROOT, "Assets", "Data", "Source", "Tables")
    dst_dir = os.path.join(ROOT, "Assets", "Resources", "Data", "Tables")
    if not os.path.isdir(src_dir) or not os.path.isdir(dst_dir):
        return

    def data_lines(raw):
        txt = raw.decode("utf-8", "ignore")
        if txt.startswith("\ufeff"):
            txt = txt[1:]
        out = []
        for l in txt.replace("\r\n", "\n").replace("\r", "\n").split("\n"):
            s = l.strip()
            if not s or s.startswith("#"):
                continue
            out.append(s)
        return out

    for fn in sorted(os.listdir(src_dir)):
        if not fn.lower().endswith(".csv"):
            continue
        table = os.path.splitext(fn)[0]
        bp = os.path.join(dst_dir, table + ".bytes")
        if not os.path.exists(bp):
            continue   # 没 bytes 的表（如 player_jobs 仅编辑器用）不在本闸门范围
        with open(os.path.join(src_dir, fn), "rb") as f:
            cl = data_lines(f.read())
        with open(bp, "rb") as f:
            bl = data_lines(f.read())
        if cl != bl:
            err(name, "数据表 %s：csv 与 bytes 数据行不一致（改表后请跑 python Tools/sync_table_bytes.py %s）"
                % (table, table))


CHECKS = [check_g1_job_icon, check_g2_singleton, check_g3_prefab,
          check_g4_fallback_inventory, check_g5_new_singleton, check_g6_new_playerprefs,
          check_g7_ui_fit_location, check_g8_ui_single_writer, check_g9_wallet_single_writer,
          check_g10_ui_match_single_source, check_g11_stage_drop_rule, check_g12_activity_drop_rule,
          check_g13_table_bytes_consistency]


def main():
    strict = "--strict" in sys.argv
    print("=== Guardrails 防复发闸门 ===")
    for fn in CHECKS:
        try:
            fn()
        except Exception as e:  # 单项脚本出错不该拖垮其它检查
            err(fn.__name__, "检查自身异常：%r" % (e,))

    if ERRORS:
        print("\n--- ERROR（必须修掉才能提交）---")
        for x in ERRORS:
            print("  " + x)
    if WARNS:
        print("\n--- WARN（确认过再提交）---")
        for x in WARNS:
            print("  " + x)
    if not ERRORS and not WARNS:
        print("\n全部通过：%d 项检查" % len(CHECKS))
    else:
        print("\n合计：ERROR %d / WARN %d" % (len(ERRORS), len(WARNS)))

    if ERRORS or (strict and WARNS):
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
