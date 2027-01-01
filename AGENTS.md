# 项目协作约定（AI 开工必读 · 跨机一致）

> 本文件随仓库走，**任何一台机器 `git pull` 之后都生效**，用来保证不同机器上执行同一套规范。
> 本地会话记忆在 `.workbuddy/memory/`（被 `.gitignore` 排除，**不跨机同步**），所以跨机规矩一律以本文件为准。
> **本地记忆若与本文件冲突，以本文件为准。**

---

## 1. GUID / 资源编码规范（最高优先）

**权威文档：`Docs/团结引擎资源GUID编码规范_v2.md`（全文必读，尤其第 5、8 节）**
**补充口径：`Docs/56字符Base64处置口径_2026-09-24.md`**（2026-12-15 口径收口：56 字符是团结原生合法格式，见该文顶部）

### 1.1 总则（一句话）

**我方代码 / 资源清单 / 新写 meta 以 hex32 为准；引擎自己写进 `.meta` 的 56 字符 Base64 是团结原生合法标识（2026-12-15 口径收口，不再算「非法」）；Editor 取 GUID 只用 `UnityEngine.GUID.ToString()`；任何字节级转换必须走 `GuidHelper`；改完必须跑第 7 节自测。**

### 1.2 格式定义

| 名称 | 定义 | 示例 |
|---|---|---|
| hex32 | 32 个 `0-9a-f`，无横杠、全小写。Unity 兼容格式；我方代码 / 资源清单 / 新建 hex32 meta 使用 | `4b4f6b7e9a2c48d1b3f5a6e78c9d0e1f` |
| 团结 56 字符 Base64 | 56 个 Base64 字符（末尾带 `=`，解码 41 字节）。**团结原生 `.meta` 合法引擎标识**（新导入资源由引擎自动签发）；与 hex32 无换算关系，禁止互转 | `DX0ctC37Anm/T9f2Y+Jm7IT6iEXn3eZhP2MDZyhrDGnJmX2VwZckI7g=` |
| raw16 | 引擎 GUID 的 16 字节原始布局 | — |
| 业务 Base64 | raw16 的标准 Base64（16 字节 → 24 字符，带 `==`） | `S09rXpssSNGz9abnjJ0OHw==` |

**字节序（必读）**：`UnityEngine.GUID.ToByteArray()` 返回的 16 字节 = **4 个 uint32 小端**布局；hex32 与 raw16 每 8 个 hex 字符为一组，按 uint32 解析后小端写入。
⚠️ 因此 raw16 **不能**直接逐字节 hex 编码当 hex32 用（两者每 4 字节组相差反序），raw16 ↔ hex32 的一切转换必须走 `GuidHelper`。

**合法性校验**：hex32 用 `^[0-9a-f]{32}$`；团结 56 字符用 `^[0-9A-Za-z+/]{55}=$` 且 Base64 解码 = 41 字节（**不转换、只认形态**）。

### 1.3 三条铁律

1. 我方代码 / 导出清单 / 新写 meta 里进入资源引用链路的 GUID 字符串一律用 hex32（禁止 24/22 字符业务 Base64、Base32、带横杠格式）；**例外**：团结引擎自己写入 `.meta` 的 56 字符 Base64 原生标识合法，不得当异常、不得解码转换、不得批量换发（2026-12-15 口径收口）。
2. 业务 Base64（16 字节 → 24/22 字符）仅允许出现在业务层（网络请求 / 数据库存储）；进入引擎加载链路前**必须**解码转回 hex32。引擎 `.meta` 里的 56 字符原生标识不属业务 Base64，不走这条。
3. 【引擎资源 GUID】与【业务自定义 ID】是两套独立体系：禁止互转、禁止复用同一字段、禁止混用命名。

### 1.4 类型区分

**`UnityEngine.GUID`（团结引擎原生，推荐）**
- ✅ `guid.ToString()` → 直接输出 meta 标准 hex32。**Editor 取 GUID 的唯一推荐方式，不要做手动 byte 转换**。
- ⚠️ `guid.ToByteArray()` → raw16（4×uint32 小端）。**禁止**直接 `BitConverter.ToString()` 后当 hex32 用（结果每 4 字节组是反的）。

**`System.Guid`（.NET，仅限业务层）**
- ✅ `guid.ToString("N")` → hex32，字符串路径安全，可用于业务层。
- ❌ `guid.ToByteArray()`：前 8 字节按 **4/2/2 分组反序**、后 8 字节不变，与 raw16 布局不同。**禁止**把其结果送入 `GuidHelper` 或任何引擎 GUID 字节转换函数，否则 hex 错乱、资源无法寻址。
- .NET 8+ 的 `guid.ToByteArray(bigEndian: true)` 在团结项目默认不启用，一律按上面的禁用规则执行。

**混用禁令**
- 引擎资源链路中禁止出现 `System.Guid`。
- 禁止 `new Guid(byte[])` / `new Guid(raw16)` 出现在任何资源导出 / 加载代码中。

### 1.5 写代码硬性约束（规范第 5 节）

1. Editor 扫描资源、导出资源清单：必须 `AssetDatabase.GUIDFromAssetPath` → `.ToString()`；禁止手动 byte 转换。
2. 仅解析外部二进制 / Base64 数据时才允许调用 `GuidHelper`。
3. 禁止在资源导出逻辑内出现 `Convert.ToBase64String(...)` 处理引擎 GUID。
4. 输出 JSON 资源清单：资源引用字段名统一为 `guid`（hex32）；Base64 只允许出现在单独的业务字段（如 `biz_uid_base64`），且注释标明 `【业务专用，不可用于引擎加载】`。同一字段禁止既存过 hex32 又存过 Base64 / 业务 ID。
5. 禁止新增自定义 ID 并混入 GUID 字段；两套 ID 体系命名必须可区分（如 `guid` vs `biz_uid`）。
6. 禁止 `System.Guid` 与 `UnityEngine.GUID` 混用；禁止 `System.Guid.ToByteArray()` / `new Guid(byte[])` 送入 `GuidHelper`。
7. 所有进入资源链路的 GUID 字符串必须先经 `GuidHelper.NormalizeEngineHex32` 规范化 + 正则校验，不通过则报错中断，**不允许静默跳过**。
8. 生成 / 修改相关代码时，必须附带第 7 节自测中的对应断言。

### 1.6 56 字符标识（2026-12-15 口径收口，详见 `Docs/56字符Base64处置口径_2026-09-24.md` 顶部）

- **定性**：56 字符 Base64（解码 41 字节）是**团结引擎原生 `.meta` 标识**——团结给新导入、原本没有 `.meta` 的资源自动签发；从 Unity 带 `.meta` 进来的资源保留 hex32。**它是合法引擎标识，不是非法 / 脏数据 / 损坏。**
- **实测（2026-12-15）**：全库 12123 个 `.meta` = 6754 hex32 + 5369 团结 56 字符 + 0 其它畸形；全量扫 prefab/scene/asset/mat/controller/anim 等，56 字符被引用的只有 1 处（`CharacterUI.prefab` 里的 `IdleRefineEntryBinder.cs`）。
- **不做什么**：不扫描告警、不修、不写回、不换发 hex32、不尝试解码 / 互转（与 hex32 无换算关系；`BusinessBase64ToEngineHex32` 只认 16 字节，别为 56 字符改它）。新导入资源继续出现 56 字符是**正常现象**。
- **唯一要防的**：原本 hex32 且被 prefab/scene/asset 引用的资源，`.meta` 被引擎改写成 56 → 旧 hex32 引用断链。守卫工具 `Tools/Guid56Guard.py` 只看这种「蜕变」，不把新增的 56 当问题。
- **运行时口径不变**：要用的图 / 资源走 `Resources.Load` 路径加载，不依赖 prefab 里的 sprite guid 引用。

### 1.7 自测与回归（规范第 7 节，强制）

每次修改 `GuidHelper` 或资源导出 / 加载相关逻辑后，必须在 Editor 执行 **`Tools → GUID → 编码自测`**，全部断言通过方可提交。

断言 ①（raw16 ↔ hex32 往返，验证 4×uint32 小端字节序假设）若失败 → **立即上报并冻结相关导出逻辑**，禁止带病上线。

### 1.8 输出前自检清单（规范第 8 节）

- [ ] 代码中所有资源 GUID 均来自 `UnityEngine.GUID.ToString()`（而非 byte 转换）？
- [ ] 是否出现 `System.Guid.ToByteArray()` / `new Guid(byte[])`？→ 出现即必须删除
- [ ] 资源清单的 GUID 字段是否全部通过 `^[0-9a-f]{32}$` 校验？
- [ ] Base64 是否只存在于业务字段，并带 `【业务专用，不可用于引擎加载】` 注释？
- [ ] 两套 ID 体系字段命名是否可区分、无混用？
- [ ] 是否附带了第 7 节对应的断言 / 自测代码？

---

## 2. 开工 / 提交前（每台机器都要做）

1. 提交前必跑 `Tools/EnsureMeta.py`。
   提交前必跑 `Tools/Guardrails.py`（防复发闸门 G1–G9，共 9 条）；有 ERROR 必须修掉才能提交。
   **断链检测脚本已废弃删除**（2026-12-24 清理；原 `CheckDanglingRefs.py` 误报多，2026-10-14 起禁用），任何机器都不要再找回跑。
2. **新拖的图必须连同 `.meta` 一起提交**——图不入库，guid 引用就是空中楼阁，换机或重启必空。
3. **56 字符 guid：口径收口为「团结原生合法格式」，一律不管、走路径加载**（2026-12-15 主人拍板，承接 2026-10-23「一律不管」）：
   团结签发的 56 字符 meta guid 是**合法引擎标识**，**不扫描、不报非法、不修、不写回、不换发**（原 `ScanGuid56.py` / `FixGuid56.py` 已删除）；
   新拖的图继续生成 56 字符属正常，不再当成问题上报；拖图落不了盘也改用路径加载解决。
   凡运行时要用的图/资源一律 `Resources.Load` 按路径加载（`LoadChestSprite` / `IslandPaths` 模式），
   **代码不得依赖 prefab 里的 sprite guid 引用**。只有「已引用的 hex32 资源被改写成 56」才需处理（跑 `Tools/Guid56Guard.py` 查蜕变）。

4. 🔴 **活干到一半就收工，必须把「没做完的部分」写成任务文档一起提交**（2026-10-09 主人拍板，
   起因：10-08 只提交了代码没交任务文档，换到家里那台 pull 下来看不到任何待办）。
   - 文档放 `Docs/`，命名 `《主题》_待办任务清单.md`；内容＝现状（已完成 + 提交号）/ 目标 /
     任务清单（文件 + 行号 + 做法 + 验收 + 依赖 + 风险）/ 待确认项 / 施工红线。
   - **只给改造点和验收标准，不写完整代码**；代码交给子模型落地。
   - 涉及「资源 / 动画有没有」这种拿不准的，写成**待确认**报主人，不要自己造资源兜底。

5. 🔴 **`git stash pop` 之前必须先 `git stash show --name-status stash@{N}` 看内容**（2026-10-09 事故）。
   本机 `.git` 里可能躺着**别人 / 旧会话留下的 stash**（实测有一条含 149 个 `Docs/**` 删除），
   盲 pop 会把成片文件真的删掉。真删了别慌：这些文件都在 HEAD 里，
   `git restore --source=HEAD --staged --worktree -- Docs/` 一条命令全量恢复（已验证有效）。

## 3. 换机 / 拉取之后

1. `git pull`（本地有改动先提交或 stash）。
2. **必须重启团结引擎**——Library 缓存还按旧 guid 索引，不重启会看到一堆 Missing / 空图。
3. **不再扫 56 字符 guid、不再把它当非法**（2026-12-15 口径收口，见 §1.6 / §2.3）。
4. **TapSDK 依赖位置（2026-11-06 起，项目仅安卓端）**：`Packages/manifest.json` 里 `com.taptap.sdk.core/login` 4.10.9 走 npmmirror 国内源（github 直连拉不动，勿改回 git URL）；EDM 是**内嵌包** `Packages/com.google.external-dependency-manager@1.2.179`（`file:` 路径相对 `Packages/` 目录解析，不是项目根——踩过一次坑）。`TAPSDK_ENABLED` 由 `CliAndroidBuild` 出包时自动加，恒开不回滚。
   **SDK 包与微信小游戏配置不入库**（2026-11-06 主人拍板：提交时排除 `LocalPackages/`、`Packages/com.google.external-dependency-manager@1.2.179/`、
   TapTap 依赖改动（manifest / packages-lock / PackageManagerSettings）、微信小游戏配置（MiniGameConfig / WeixinMiniGame 贴图 meta）。
   （`activeSubplatform` 已于 2026-12-17 改为入库，见 §3.5。）
   同理 `minigame/`（微信构建产物，约 280MB）与 `TextToolDatas/`（约 83MB 数据）也不入库。
5. 🔴 **`activeSubplatform` 现统一入库＝1（2026-12-17 主人拍板，覆盖 11-26「两端都不提交」旧规）**：
   项目已定死微信小游戏（`Docs/微信小游戏移植方案_2026-11-01.md`），`ProjectSettings/ProjectSettings.asset`
   里的 `activeSubplatform` 固定为 `1`（微信小游戏子平台），**随微信端仓库正常提交/拉取**。
   原因：不入库时每次 `git pull` 都会被远程的 `0` 覆盖，导致每次开编辑器都要重新点激活。入库后一劳永逸。
   `Tools/GuardLocalSettings.py` 已从 PROTECTED 移除该字段，pre-commit 不再拦截此行。
   只在微信端 `origin` 提交；若将来需要临时切安卓主平台调试，本地改 `0` 后**提交前还原为 `1`**，不要提交 `0`。
6. 🔴 **本机设置类文件一律不入库（2026-12-14 补记，与上条同一性质）**：
   `ProjectSettings/ProjectSettings.asset` 里除 `bundleVersion` 外的**本机字段**——`weixinMiniGameTemplate`
   （机器绝对路径 / `APPLICATION:Default`）——**不得提交**；
   `activeSubplatform` 已例外入库（见 §3.5）。
   `ProjectSettings/EditorBuildSettings.asset` 的 `m_BuildProfiles` 段（本机 WeChat Build Profile 指认）、
   `ProjectSettings/GvhProjectSettings.xml`（显卡/画质本机档）、`ProjectSettings/McpUnitySettings.json`（MCP 桥接本机配置）、
   `Docs/Monstersmoban_运行尺寸.txt`（运行时只读快照，数值随分辨率变化）同样不入库。
   业务字段（`bundleVersion` 等）照常入库，不受此限。
   **提交前先跑 `python Tools/GuardLocalSettings.py`** 体检暂存区（已装 pre-commit 钩子，自动拦
   m_BuildProfiles / MiniGameConfig DST；activeSubplatform 已放行）；被拦下时按行还原，不要图省事整文件跳过功能改动。
   🔴 **UOS 相关设置入库（2027-01-01 主人拍板「UOS 相关设置也要提交，不要换机后又被重置」，覆盖 12-29 方案 A）**：
   `ProjectSettings.asset` 的 `autoStreaming=1` / `autoStreamingId`（UOS 桶地址）/ `instantGameAppId`、
   `AutoStreamingSettings.asset` 的 UOS 凭据 5 字段（uosSecret/uosAppid/bucketUuid/bucketName/badgeName）
   全部随仓库正常提交；换机 `git pull` 后 UOS 出包配置即生效，不再手工重填。
   `Tools/GuardLocalSettings.py` 已同步放行（不再拦这几项）；`expectedBundleIdentifier` 仍自动还原
   （引擎会把它写坏成占位值，正确值固定 `com.PixelAdventure.RiftBlade`）；`weixinMiniGameTemplate`
   仍只还原暂存区（本机绝对路径一机一值，入库另一台机器也用不了）。

## 4. 工作纪律

- 出错**只报位置不私自改**（路径 + 行号 + 原文 + 判断），等确认后再动手。
- **禁止删掉重建**，只做最小增量；不顺手优化当前没问题的地方。
- 不动美术排版，改前先问；没明确指令不动文件。
- 资源 / 代码 / .meta 全部入库。
- 🚫 不主动提交推送；用户说「提交」= 提交 + 推送，一次做完不再回头问。
- 🔴 **主推送目标 = 微信端 `xiangsumaoxianweixin.git`（2026-12-14 主人拍板，覆盖 2026-11-06「只推 -game.git」）**：
  本项目**主要提交微信端仓库，除非主人明确要求别的**。说「提交」= 提交 + `git push origin main`，一次做完，不再回头问。
  当前实际配置：**只有一个远程** `origin` = GitHub `fbi02042026/xiangsumaoxianweixin.git`，
  本地 `main` 跟踪 `origin/main`；`gitee` / `weixin` 两个远程已不存在。
  安卓端 `fbi02042026/-game.git` **仅在主人明确点名时才推**。⚠️ 它与本库**是两条不连通的历史**
  （其 main 头 `2c34f136` 在本地不存在、非祖先，`merge-base` 无交集），直接 push 会覆盖对面，
  必须先对齐历史再推。2026-11-06「只推 -game.git、微信端已停」的旧口径作废。
- 汇报讲人话，不堆术语。
- 🔴 **改完代码自动编译验证，不等主人提醒**（2026-12-27 主人「我说过要自动去编译」）：每次改完 `.cs` / `.meta` 后自己立即触发 `refresh_unity(mode=force, scope=scripts, compile=request)`（新贴图另须 `AssetDatabase.ImportAsset`），再查 `read_console(error)=0` 与 `Editor.log` 的 `Tundra build success`；有错当场修干净再回报。编辑器离线才如实说明未编译，绝不把「待编译」当交付。
- 🔴 **不许为救断链而兜底**（2026-10-08 主人拍板）：
  断链就**修 guid** 或**在预制体里重新拖好**，**禁止**这两件事 ——
  ① 把资源**复制一份**到 `Resources/` 让代码 `Resources.Load` 补图；
  ② 写「图丢了才补」这类**运行时兜底**（本项目口径：不要兜底，出错要让我看见）。
  **前车之鉴**：2026-09-27 为救 4 张断链图（天赋 / 技能 / 立绘 / 背包）这么干过
  → 同一张图存了两份、MD5 相同 → 团结对**重复内容**签发 56 字符 guid 覆盖 meta，**每次重导复发**，
  直到 2026-10-08 才靠「去重 + 换发 hex32 + 改预制体引用」根治。
  **分界线（2026-10-08 主人定性）**：
  - ✅ **正常**：代码按玩法需求**主动**设图（如 `CharacterUI.FixWrongArtBindings()` 换头像 / 换背包底框）
    —— 这是需求本身，不算兜底，**不要误删**。
  - ❌ **不行**：预制体里**本来就有图**，却再开一条加载路径（复制资源到 `Resources/` + 运行时补），
    属于"同一件事两条路"，必出事。
- 🔴 **新代码不许往大文件里堆（2026-11-30 主人拍板，覆盖以往「先写着以后再拆」）**：
  - **先拆后写**：预判本次改动会让文件越过阈值时，**先建分片再写新代码**，不要「先堆进去、回头再拆」。
  - 🔴 **模块先行（主人 2026-11-30 拍板「写之前就应该先分析，以几个模块构造」）**：接到需求**不许直接打开现有文件往里加**，先花三分钟做职责拆解：
    1. **数几件事**：用一句话写清这次要动几件互不相干的职责（例：「抽奖面板 + 金币池 + 传送门」= 3 件，不能塞进一个文件）。
    2. **一件事一个落点**：每件职责指定一个文件 / partial，名称直接写职责，禁止 `Utils` / `Helper` / `Misc` / `Common` 这类说不清的兜底名。
    3. **落点体检（2026-12-29 主人拍板收口：软 1000 / 硬 1200）**：目标文件已 > 1000 行 → 新开 partial；已 > 1200 行 → 先拆再写；职责在现有 partial 里已有归属 → 进那个文件的对应 region。
    4. **然后才动笔**。
  - **判断模块划对了没**：只看**文件名能否独立说清里面装什么**。说不清 = 没划对，重划。样板 = 本次 `Settlement.cs` 拆出的 `StageStory`（叙事）/ `StageShop`（商店）/ `DraftPanel`（进关抽奖面板）/ `DraftLive`（战斗中实时抽奖）/ `StagePortal`（传送门与关卡推进）。
  - **新功能落点优先级**：新文件 > 新 partial > 已有 partial 的对应 region。**永远不是**「顺手加到当前打开的那个文件」。
  - **落点先看清单**：动手前先列同域已有 partial 文件，按职责选落点；禁止默认写进当前最大的那个文件。
  - **硬阈值（2026-12-29 主人拍板收口：软 1000 / 硬 1200，覆盖原 800/1200）**：任一 `.cs` 文件 **> 1000 行**，本次新增内容必须开新 partial 分片；**> 1200 行**视为技术债，本轮收尾前必须拆掉，不许留到下次。
    - 配置表 / 常量表 / 文案表（如 `GameConfig.*`、`DraftPool`、`ChapterStoryBeats` 的文本表）数据密度高、逻辑少，**1000~1500 行可接受**，不为凑阈值硬拆碎。
    - 判断「该不该拆」先看三件事：① 文件名能否一句话说清职责（说不清就拆）② 单个方法是否 > 60~80 行、嵌套 > 3 层（先拆方法）③ 改 A 功能总顺手改到 B 功能（职责混杂，拆）。行数只是辅助信号，不是唯一标准。
    - 当前基线（2026-12-29）：`Assets/Scripts` 下 861 个 `.cs`，最大 1163 行、>1200 已清零；>1000 约 16 个文件，按新阈值**不再继续拆**。
  - **手法 B（纯位移）**：按完整方法 / 字段块整块搬，保留原 `using` 与原注释，不重排、不改写；搬完必须验：① 每块括号自平 ② 成员声明前后数量一致且无重复 ③ 拼回原文非空行逐行相同 ④ CRLF / BOM 不变。
  - **拆完同步文档**：凡文档硬引了该文件的 `:行号`，同批改成「按方法名查索引」或新建方法位置索引（`Docs/BattleManager_方法位置索引.md` 是样板）。行号是快照，方法名才是锚点。
  - **字段就近**：字段 / 常量跟着主要使用者走；跨文件共用留在主文件，partial 内天然可见。
- 🔴 **写代码默认开启 Ponytail（马尾辫）精简模式（2026-12-29 主人拍板）**：凡写代码 / 改代码 / 重构 / review 任务，自动按 `~/.workbuddy/skills/ponytail*` 的 `full` 档执行（最小完整改动 + 结尾说明省略项与风险），不必点名；`/ponytail lite|ultra` 调档，`stop ponytail` / `normal mode` 关闭。**本文件所有条款优先于 Ponytail**：冲突时以本文件为准，不得借「最小改动」跳过模块先行、先拆后写、自测 / 自动编译验证与 GUID 规范。

## 4.5 版本号与出包（2026-10-17 主人拍板）

工程：`E:/xiangsumaoxian`（产品名「像素冒险：裂隙之刃」，上架平台 TapTap）。

**改版本号的触发条件：只有「正式打包上传商店」才改；测试包 / 自测包一律不改。**

| 项 | 字段位置 | 正式出包时怎么改 |
|---|---|---|
| 对外版本号 | `ProjectSettings/ProjectSettings.asset` → `bundleVersion` | 按语义递增（1.0.1 → 1.0.2…），AI 按主人给的目标号直接改 |
| 商店内部号 | 同文件 → `AndroidBundleVersionCode` | 🔴 **必须 +1**（2 → 3 → 4…），商店靠它判新旧，不变会被判"版本未变"拒审 |

- 两者**不联动**，引擎不会自动同步，改一个不会带动另一个。
- 主人说「我要打包上传 / 正式出包」→ 直接改这两个字段并汇报，**不再回头问**；主人说「打个包测一下 / 测试包」→ 一个字都不动。
- 参考：`Docs/TapTap上架信息填写表_2026-10-04.md` §5（铁律 23）；历史版本流水见 `VERSION.md`。
- 签名 keystore 必须与上一包一致，否则覆盖安装失败。

## 4.6 UI 一律走摄像机模式 + 自动适配（2026-10-31 主人拍板）

**以后所有界面/弹窗的 Canvas 全部是 Screen Space - Camera 模式，适配自动做，不许再用 Overlay / 写死 Match 参数。**

1. 新建界面（弹窗、浮层、全屏页）：实例化后**一律调 `UICanvasSetup.ApplyPopup(canvas, sortOrder)`** 接管
   （ScreenSpaceCamera + 绑 `ResolveUiCamera()` + 720×1280 参考分辨率 + match 走
   `DesignAspectLetterbox.ResolveUiMatch()` 瘦屏自动按宽匹配 + 根铺满）；全屏页走 `UICanvasSetup.Apply`。
2. DDOL 常驻弹窗：每次 `Show/Open` 先调 `UICanvasSetup.RefreshPopup(canvas, sortOrder)` 重绑相机 + 重算适配（幂等）。
3. 预制体里 Canvas 自带的 Overlay / Match Width Or Height 只是初始值，运行时会被统一出口覆盖——
   **不要在预制体里手调这些参数来"做适配"**，也不要新写一套缩放/裁边逻辑。
4. 刘海/底部手势条避让走 `SafeAreaFitter`（顶/底栏 Offset 模式，统一入口 `EnsureTopOffset/EnsureBottomOffset/AddConfigured`，
   **禁止直接 AddComponent\<SafeAreaFitter\>**）；瘦屏布局重锚定/垫黑底由 `UiLayoutStretch` 统一管，
   已单独适配的界面登记在 `UiLayoutStretch.IndividuallyFitted`，通用规则整块跳过。
5. 前车之鉴（2026-10-31）：广告送佣兵面板预制体 Overlay + 写死 Match Height，瘦屏上逻辑宽 < 720、
   680 宽面板被左右裁掉——凡新界面不接统一出口，一律视为 bug 当场修。
6. 🔴 **手摆固定尺寸面板必须自己核对「四边完整可见」（2026-12-27 主人拍板，别再等主人截图反馈）**：
   凡预制体里写死 `sizeDelta` 的面板/弹窗/底框（尤其九宫格底图），改完尺寸或换完新图后必须按当前
   逻辑屏宽高自检一遍，任何一边超出可视区或被底栏/顶栏压住都算未完成：
   - **横向**：9:16 / 瘦屏逻辑宽恒 **720**（`ResolveUiLogicalWidth()`）。面板宽 > 父级宽 − 左右安全边距
     （各 ≥ 10）就会居中后左右被裁；超出时把 `sizeDelta.x` 收到可视宽内（不放大），九宫格底图优先收成
     原图宽（如 `_0005_图层-1.png` 700 宽）避免拉伸；宽屏能放下原尺寸才保持不动。
   - **纵向**：角色页底部有 `BottomReserve = 150` 的底栏预留区（`CharacterUI.BottomReserve`），面板底边
     必须 ≥ 父级底 + 150 + 留白（10），否则底框下沿被底部导航栏盖住；顶边同样不得越出父级。
   - **落地方式**：参照 `CharacterUI.ApplyBackpackPanelFit()` 的「首次 capture 原始值 → 越界才钳/收窄 →
     关开关还原」幂等模式（按四角世界坐标换算到父级本地空间判断，不猜锚点），**不要改预制体手摆值**；
     已有自适应函数里新增/调整面板时顺手把横、纵、底栏三条都补齐。
   - 自检口径：`BackpackPanel` 在 720 宽屏应为宽 700（10px 边距）、底边 y=160（底栏 150 + 10），
     四边全部在父级 rect 内。

## 4.7 道具告知窗统一模板（2026-12-27 主人拍板「以后都按这个来」）

**所有道具图标点开的告知窗一律走这套，不再另起炉灶。**

1. **唯一入口**：`BackpackGridVisual.cs` 展示位点击 → `StaminaConfirmPopup.ShowItemNotice`（城镇仓库/战斗背包同源）；
   文案统一经 `ItemNoticeText.Build`，尽量简化为「用途 + 来源」两短行 + 空行 + 数量行（`持有 ×N` / `本局 ×N`）；
   天赋石唯一出口 `ItemNoticeText.TalentStoneDesc`＝「用于升级天赋右侧节点。 / Boss 关卡掉落。」。
2. **底框**：`Resources/UI/Art/Common/道具信息框.png`（512×768，`spriteBorder 88/80/88/80`，
   微信端 `maxTextureSize 512` + `textureFormat 50` ASTC 6×6，禁 8×8）；运行时换实例图，**不改预制体**。
3. **配色**：语义色只取 `RarityPalette.Parchment*`，不复用深底弹窗的浅金/白字——
   标题 `#4A290F` Bold 34 + 1px 奶油描边、正文 `#5C381A` 26/行距 1.3、数量行 `ParchmentAccent #8F450D` 加粗。
4. **版式**：按九宫格米色内框（左右 88 / 上下 80）收内容、不压金边：标题 y=-94、正文 y=-150 宽 316、
   单按钮 y=96、呼吸 24、面板高度上限 +60。切回体力/撤离/里程等通用弹窗必须精确还原预制体真值
   （`ApplyUnifiedTextStyle` + `ApplyNoticeIcon(null)` 出口负责，改完要实测零污染）。
5. 🔴 外部拷入的新图必须 `AssetDatabase.ImportAsset` 后 `Resources.Load` 才取得到；只刷脚本不导入贴图。

## 4.8 UOS CDN 上传规范（2026-12-27 主人拍板：先构建后上传 · 先拉后传 · 任一机子改完就能传）

**以后上传 UOS 一律走 `Tools/UOS_Sync.py`，不再点编辑器「Upload to UOS CDN」。**
🔴 **顺序：先构建，后上传（2026-12-27 主人纠正）**——`push` 只负责把「已经构建出来」的 AB / CUS 传上去，不会替你重新打包。
🔴 **2026-12-28 主人拍板：说「打包 / 出包 / 打小游戏包」= AI 自动执行全套 W1–W5（打 AB → 转换传首包 → status → `push --with-ab` → 公网抽查），不再逐步问；逐步验收锚点见 `Docs/打包与UOS上传工作流_2026-12-28.md`。**

1. **先构建，后上传（铁律）**：
   - 改了**会进 AB 的资源**（贴图 / 预制体 / 场景 / 音频 / 数据表等，凡 `Assets/` 下改动）→ 必须**先打 AB**：
     `Tools/分包测试/09_生成流式数据与占位`（等价 `Window → Auto Streaming → TextureStreaming → Generate AssetBundles`），
     让新 `.abas` 写进 `Library/AutoStreamingCache`；**再**跑 `Tools/分包测试/13_构建并上传首包`（等价面板 `微信小游戏 → 转换小游戏 → 生成并转换`）把首包 data 上传 UOS；
     **两步都完成后**才 `python Tools/UOS_Sync.py status` → `python Tools/UOS_Sync.py push --with-ab`。
   - 只有**纯 CUS 资源**（`CustomCloudAssets/` 下的视频/外部资源，不经过 AB）变动的，才可以直接 `push`（默认模式，不碰 AS）。
   - 判断依据：`status`/`push` 第一行会打印「AB 构建检查」——自上次 AB 构建以来 `Assets/` 有改动就醒目提醒（`.png/.prefab/.bytes/...` 计数）；
     有提醒 = 还没构建，先构建再 `push --with-ab`，别拿旧 AB 冒充上传。
   - 未构建就 `push` 结果会是「差异 0 / 只传 CUS」——那不代表上传了你的改动，只代表本机 AB 还是云端那一套旧包。
   - 🔴 **转换后必跑 W2.5 转换后守卫（2027-01-01 加，必做）**：`13_构建并上传首包` / `生成并转换` 重写 `Builds/minigame` 的 `game.js` 与 `wx-game-kit/` 后，**立即**跑 `python Tools/PatchMiniGameGuard.py`（给 wx-game-kit 加 `WXGameKit` 存在性守卫，防 iOS<16 空指针黑屏，并关闭「最佳实践检测」建议弹窗，幂等）。**Wasm 分包 2027-01-01 定死不分包（整包 wasm）**：转换出的产物默认就是整包，不要跑 `WasmSplit.py init/split` / `wasmsplit-v2-ci`；`Builds/minigame/.plugincache/codesplitv2` 已清空。以后真要做分包，须走 `Docs/Wasm代码分包V2_待办任务清单_2026-12-28.md` 全流程（真机收集首包占比≥33%、新增函数清零 + 生成 Release）并得到主人明确批准（2026-12-31 教训：0 收集分包使包体涨到 17.2MB、注入耗时 +80ms）。
2. **触发口径**：主人说「上传 UOS / 传 CDN / 改完传上去」= AI **按上面顺序直接自动执行**（先判断要不要构建；需要构建就跑/提示构建），
   不必再问在哪台机、不必再点编辑器上传按钮。本机与公司机同一套流程，`Library/AutoStreamingCache` 和 `CustomCloudAssets/` 由脚本自己拉齐。
3. **为什么废弃编辑器按钮**：该按钮是**双向同步**（云端有、本地没有的条目会被删）。任一台机子的
   `Library/AutoStreamingCache`（AB 缓存，换机/清 Library/旧构建都会缺）或 `CustomCloudAssets` 不完整时，点它就会误删云端 AS/CUS。
4. **脚本规则（固定）**：
   - `status`：只看差异 + AB 构建检查，不改任何东西。
   - `pull`：云端→本地：AS 补齐/以云端为准对齐、CUS 只补缺失（本地已有不覆盖）。
   - `push`（默认，日常用）：先自动 pull，再**只上传本地新增/变更的 CUS**（视频/外部资源）；**不删云端条目**；已一致则不动、不建 Release。
   - `push --with-ab`（AB 发版）：**本机已构建新 AB** 后才用；AS 以本地为准全量对齐（含删云端旧 AS）；成功后记录这次构建时间戳。
   - **视频 MIME 自动校正（2026-12-28 补）**：`push` / `push --with-ab` 会把 `CUS/**/*.mp4` 条目 `content_type` 校回 `video/mp4`（SDK `UploadToUOS` 会写成 `application/octet-stream`）；有修正即自动重建 Release 重绑 Badge（约 1 分钟 CDN 翻新），无文件变更也建 Release。
   - `push --dry-run`：只打印将做什么。
5. **凭据**：脚本只读本机 `ProjectSettings/AutoStreamingSettings.asset` 的 `mConfigCCD` 五字段（不入库、不打印）；
   `uosSecret` 必须 32 位 hex（曾因抄成 30 位导致 401）。若报 401 先查该字段是否完整。
6. **脚本做的事**：SpookyHash128 复刻 Unity `Hash128.Compute` → `uploadtoken` → 网宿
   `unitycdn.up27.v1.wcsapi.com/file/upload` → `POST/PUT /entries/` → `POST /releases/` → `PUT /badges/`，最后回列条目校验哈希。
7. **基本要求**：`pip install spookyhash`（缺了脚本自动装）；上传成功后把返回的 Release id 报给主人。

## 5. 常用工具

| 工具 | 用途 |
|---|---|
| `Tools/EnsureMeta.py` | 检查资源是否都带 `.meta`（提交前必跑） |
| `Tools/Guardrails.py` | 防复发闸门 G1–G9，提交前必跑，ERROR 必须清零 |
| `Tools/GuardLocalSettings.py` | 提交前体检本机设置类改动（pre-commit 用） |
| `Tools/Guid56Guard.py` | 只查「已引用 hex32 被改写成 56」的蜕变（不看新增 56） |
| `Tools/SetWeChatCDN.py` | 微信小游戏 CDN 地址配置 / 体检 |
| `Tools/UOS_Sync.py` | UOS CDN 先拉后传同步（`status` / `pull` / `push`），上传 UOS 一律走它（见 §4.8） |
| `Tools/PatchMiniGameGuard.py` | 转换后必跑（W2.5）：给 `wx-game-kit` 加 `WXGameKit` 存在性守卫防 iOS<16 黑屏；幂等，同时打 `Builds/minigame` 与 SDK 模板 |
| `Tools/WasmSplit.py` | wasm 代码分包 V2 CLI 封装（`status` / `check` / `init` / `split` / `disable`）；管控开/关与回写校验 |

