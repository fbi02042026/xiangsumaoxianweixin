# 项目长期记忆（本地 · 跨会话）

## UI 施工审美与资源复用铁律（2026-12-24 主人拍板）
- **复用优先**：所有 UI / 功能施工优先复用项目已有资源（预制体、图标、弹窗、排版、调用入口），不另起炉灶自建同类纯代码壳；确实无现成资源时须说明后再做。
- **注意排版**：间距、层级、自适应，不重叠不裁切；公示数字与真实掷奖同源（直接引用 `TownDrawDefs` 权重常量），杜绝「公示与实抽不一致」。
- **每关 / 每处展示要有层次、有重点**：主次分明、重点突出，不堆砌平铺。
- 此条为用户长期施工规范，后续所有改动默认遵守。
- 🔴 **对象澄清（12-24 主人纠正）**：「复用资源 / 注意排版 / 有层次有重点」当时指向的是**抽奖概率面板本身**（`SlimeFarmDrawUI.Odds.cs` → 复用 `Prefabs/Battle/DraftOddsPopup` + `DraftOddsPopupUI`，`ToggleWith` 可传 sortOrder，城镇层级用 `TownOddsPopup=925`），**不是**标题旁感叹号图标那一块；别再把图标当这条规范的例子或精力焦点。

## UI 适配与 GUID / 贴图铁律
- **UI 适配（2026-10-31）**：所有界面/弹窗 Canvas 一律 Screen Space - Camera；新界面实例化必调 `UICanvasSetup.ApplyPopup(canvas, sortOrder)`（全屏页 `Apply`）；DDOL 弹窗每次 Show/Open 先 `RefreshPopup`。禁 Overlay/写死 Match；刘海避让走 SafeAreaFitter（禁裸 AddComponent）；瘦屏重锚定/黑底归 UiLayoutStretch。铁律见 AGENTS.md §4.6。
- **56 字符 GUID（2026-12-15 收口）**：团结原生合法标识，不扫描告警/不修/不换发/不互转；运行时图走 `Resources.Load` 路径加载，不依赖 prefab sprite guid。仅防「已引用 hex32 被改写成 56」→ `Tools/Guid56Guard.py`；提交前必跑 `EnsureMeta.py` + `Guardrails.py` + `GuardLocalSettings.py`，**不跑 CheckDanglingRefs**。
- **贴图压缩（2026-12-21）**：禁止 ASTC 8x8；微信小游戏最低 ASTC_6x6(format 50)，品质敏感 4x4/6x6。

## 仓库、本机设置与打包纪律
- **主仓库＝微信端** `git@github.com:fbi02042026/xiangsumaoxianweixin.git`（远程名 `weixin`），`main` 跟踪 `weixin/main`；`gitee`/`origin` 仅历史备份。无内购、无后端、TapTap 已放弃。
- `activeSubplatform=1` 入库；`weixinMiniGameTemplate`、`m_BuildProfiles`、Gvh/McpUnity 本机配置、MiniGameConfig 本地凭据等本机字段不入库。提交前先 `GuardLocalSettings.py`。
- 不主动提交推送（主人说「提交」＝提交+推送）；**绝不主动打包/重出包**（只有主人明确说打包才做）。
- **打新包前必须先列配套改动提醒主人**：对照 `Docs/UOS_CDN上传操作_待办任务清单_2026-12-23.md`（MiniGameConfig CDN/dataFileSubPrefix=CUS/useWasmCodeSplit/subVersion、keep_first_pack 白名单、首包 data 上传（MCP DoExport 须补 `UploadWeChatDataFile`）+ .abas 传 UOS 并固化 Badge/Release + 公网 200 抽查、4 段抽奖 mp4 传 `CUS/video/`、微信后台 UOS 域名白名单、清 5 凭据字段、本机设置不入库）。
- 干到一半收工须写 `Docs/《主题》_待办任务清单.md`；`git stash pop` 前必先 `git stash show --name-status`；不删了重建，最小增量；不私自改未确认问题。

## 会话习惯与故障经验
- 「继续/重试」＝接上次中断的活：先核代码现状，改完核对落盘、补日志 `.workbuddy-ai/memory/YYYY-MM-DD.md`（append-only）。
- **家里机 shader/编译灵异问题先查火绒**：HipsDaemon 掐 `TuanjieShaderCompiler.exe`（log 见 `Not connected`）。处置：①火绒关防护/信任 `E:\Program Files\Tuanjie\Hub\Editor` → ②删整个 Library → ③重开编辑器全量重导。
- **并行会话风险**：本工作区常有另一会话同时改文件（如 `BattleJoystick.cs`、`BattleUI.prefab`）和追加日志；改前重读、局部 Edit（同一文件勿并行 Edit），不回滚他人改动。MCP `recompile_scripts` 常超时，用 `execute_menu_item("Assets/Refresh")` + 查 `Editor.log` 的 `Tundra build success`/`Reloading assemblies` 与 `get_console_logs(error)` 验证。

## 战斗开局与模式口径
- **全新开局、不要续局（2026-11-12）**：中途退出按撤离失败静默结算（原净赚 delta 仍入账、体力不退、不弹面板）。`BattleManager.StartNewRun()` 统一 SettleInterruptedRun → EndMemoryMode → RunLoadout.Clear → ClearInterruptedSave → ClearAllMercs；非裂隙 `OnRunStart` 必 `BeginNew`（resumed=false）。**例外**：无限裂隙「每 10 层记录点」靠 `EndlessRiftCheckpoint.RestoreToPrefs` + `ResumeOrBegin` 恢复，别误删。勿在 StartNewRun 调 `ClearRunEquipment()`（会把局内装备搬进城镇包）。
- 石墩关卡图+老虎机+恢复关三件套停用不删除（旧 `BattleStageMapUI.CoFlagSlamAnim` 代码动画不用管，关间走 `GoChapterGate`）。集结落点旗子动画只播 Animator `jijie`（`BattleRally.cs` 不写逐帧位移缩放），找不到只报错不造资源；点地集结已停用（`BattleRally.FeatureEnabled=false`）。

## 战前/剧情背景底与 toast（2026-11-13）
- Boss 关战前三选一只用 50% 半透黑 `BattleAmbienceBanner.PersistentDimAlpha`，传 `StoryDirector.Play(hideFullDim: true)` 关 DialogueUI 自带 Dim(0.7)；三个选项背后不加黑色半透底（ChoiceDim 只关不建）。
- 其他剧情 `PlayRoutine` 开头 `ui.ShowFullDim()` 兜底（有背景图时 `SetSceneBackground` 自动关）；Dim 显隐唯一出口 `DialogueUI.ShowFullDim()/HideFullDim()`。
- `GlobalToastUI.FlushHeldToast` 延迟冲刷：1.2s 缓冲 → 等章节卡(12000)演完 → 再缓 0.8s（Toast 11000 不调高）。

## 敌方生成、强盗与佣兵助阵
- 🔴 `SpawnEnemyMercenary` 首参**必须 assetId**（如 zhongzhan201）非 hireId(H022)，否则 Resources.Load 失败不生成；且不自动挂技能，须按 hireId `MercRosterDefs.TryGetByHireId` 取 Active/Passive 调 `merc.SetupBattleSkills(...)`（勿用 `GetSkillIds(assetId)`）。敌方 MP 不拦技能（`HasMercMp` 对 `!isAlly` 恒 true）。
- 强盗常驻每章关3/关7（0-based 2/6，`IntruderEventDirector.IsBanditFlavorStage`），替换末波；关3狗剧情优先只刷怪。三人：zhongzhan201=老雷/H022/SK003，fashi202=夜薇/H013/SK022+SK017，kuangzhan201=阿刃/H009/SK001。专属行为全在 `Mercenary.Bandit.cs`（`ConfigureBandit` 打标），数值走 `GameConfig.BANDIT_*`。
- 佣兵助阵**只按剧情**（T5 濒死救场 EV01/EV04、T6 入场救援 EV02/EV05），🔴 不得绑到强盗波。

## 战斗地图、摇杆、技能栏与自动（2026-12-24 拍板口径）
- **map 变换归预制体**：`map` 顶锚点/scale 1.15 由主人在 `BattleUI.prefab` 手摆，代码禁写（`ApplyBattleMapWidth`/`ApplyMapState`/`WriteMapTransform` 均 no-op）；缩放交 `ParallaxBackground`；`ApplyVerticalSplitByMap` 分界取 `walk` 中心 Y。
- **虚拟摇杆＝下面板（BackpackPanel）内任意位置滑动；单击＝原控件**（技能/详情、装备属性、自动/背包）。`BattleJoystickPanelDrag` 挂面板根冒泡 IBegin/IDrag/IEndDrag → `BattleJoystick.BeginPanelDrag/DragPanel/EndPanelDrag`（超阈值取消 Button click；`_activePointerId` 单指锁定可多指边推边点）。`BattleJoystick` 纯视觉：`_pad` 铺满、raycastTarget=false、无 GraphicRaycaster、嵌套 Canvas `JoystickSortOrder=32760`（被屏蔽时 `_group.alpha=0`）；`PlaceStickAt` 底座在按下点出现（视觉贴边夹在面板内防裁，🔴 `_pressLocal` 恒取**未夹的实际按下点 local**，否则贴边按下白送方向）。尺寸：`StickSize=300`、`KnobSize=144`、`MaxRadius=120`、`DeadZone=12`。`JoystickSwipeArea` 只作引导演示区（`PadArea`，非触控区，与下面板同矩形），气泡按 `PlaceBanner` 落面板顶边之上。`IsBlockedByOverlay` 屏蔽硬引导/剧情/对话/战斗弹窗/背包抽屉/timeScale≤0，软引导不屏蔽；🔴 `TickAutoVisibility` 瞬态屏蔽不 `ForceRelease`（清 `_held` 会让按住手势永久失效），改 0.4s 宽限 `_blockGraceUntil`：收视觉保 `_held`，宽限内恢复即续上，超时才真正收。
- **技能调序设定已全面取消**：`LevelUpDraftUI` 顺序条/确认顺序/`ForceSkillToFront`（no-op）、技槽 `SkillOrderChip`（文件留档不挂载）与顺序角标、`RefreshSkillSlotDragState`/`OnSkillSlotReordered`、`SkillOrderGuide`（`NotifySkillsChanged` 直接 return）、`RunLoadout.MoveSkill`（无调用点）全停用。自动释放走 `SkillCastService.TryUsePlayerSkill` 按固定槽序逐个试 `IsPlayerSkillSlotReady(i)` 直到放出一个（无槽序优先级概念，满足自身冷却/触发条件即放）。
- **底部 4 技能槽构成（12-24 拍板「第一个是职业技能，剩下三个是玩家手动上阵的」）**：唯一出口 `RunLoadout.SkillBarIds()`：槽0=职业技能 `PlayerJobDefs.CareerSkillId`（`CareerSkillExecutor.Cast`+`RegisterCooldown`+`ArmPlayerSkillGcd`）；槽1~3=局外 `CarriedSkills.Ids()`（`MaxCarried=3`，非职业/`ResolveRealSkillId`/`hasCombat`/已解锁/去重，局内抽卡不顶上阵位）。
  - **职业技能纯手动释放（12-24 14:10）**：`CareerSkillAccumulator.AutoCastEnabled=false`，自动链 `TryUsePlayerSkill()` 与 `FindReadySkillSlot()` 跳过 `IsCareerSkillId`；`OnSkillSlotClick` 点槽0无论自动勾选都先试 `TryUsePlayerSkillAt`（失败退详情），放行引导局；CD/GCD 照常。`PlayerSkillPassive.TriggerText` 与 CSV `useHint` 均写「手动点击释放」。
  - 星级：`CarriedSkills.SeedIntoRun()` 灌入 `RunLoadout.skills`（上限 `MaxCarriedSkillSlots=3`），`StarOf(id)` 供 `BuildRunSkill`；`PlayerHasMp/PlayerMpStar` 取 `SkillBarIds()` 非职业；技能栏/点击/冷却遮罩/引导均按下标对齐 `SkillSystem._playerSkills`。
- **羁绊与佣兵技能**：羁绊技能**不显示在技能栏**（`BindBottomQuickSlots` 不调 `BondSkillBarUI.Ensure()`，`HideBondHudChrome` 隐藏 `bg_bond`/`label_bond`/`BondSkillBar`；`BondSkillBarUI.cs` 留档停用），羁绊主动由 `SquadBondActive.TickAutoRelease()` 每帧判闸门选存活佣兵自动放。佣兵技能走各自角色卡 `MercSlot*/skill`，`UpdateMercSkillSlots`/`TickMercSkillSlots`/`TickCooldownMasks` 用 `AlignedActiveMercsForSlots`（`BuildMercSlotLists`+`AlignActiveMercsToSlots`）按槽位对齐防阵亡压缩错位。
- **佣兵归队约束**：拴绳（>4.2 或偏远交战 >2.8s）判定在攻击/受击硬直早退之前；`RefreshAcquireTarget` 记 `_lastEngagedTarget`，目标死亡/丢失且距玩家 >3.0 → `BeginRecallToHero()`（收队不索敌，回到 2.5 内再出发）；`IgnoresHeroLeash` 豁免。
- **引导第一步（12-25「下面板遮罩 + 摇杆画圈」）**：`CoTeachControls` 开 `BattleUI.GuidePanelMaskOn`（复用 `BackpackPanel/zhezhao`，`TickBattleMask` 独家管，只压暗不关射线）+ `BattleJoystick.ShowDemoStick()`（面板中央摇杆球按 `MaxRadius*0.9` 顺时针画圈，纯视觉）+ `TutorialHintUI.SetJoystickCircleOnce(true)`（手指贴 `DemoFingerScreenPos`）+ `SetSortOrderOnce(32762)`（手指压过球）；`SetNoSoftDimOnce(true)` 关全屏软遮罩，气泡在面板顶边之上。真按 `BeginPanelDrag` 或弹窗屏蔽即收演示，try/finally 兜底。旧 `SetJoystickSwipeOnce` 保留不动（本步不锁点击）。🔴 结尾严禁 `UnitsCanAct=false`/`HaltUnit`；保持 `UnitsCanAct=true`，按住提前收尾或 5s 超时放行。
- **「移动一下不自动打身边的怪」**：推摇杆杀第 2 只怪当场掉装备 → `CoDropAndApplyEquip` 的 `EquipDropHold`（定身）原在 `Hero.AIUpdate` 直接 return 连出手一起停，玩家站着挨打；现改为定身只禁移动、仍做射程内站立普攻判定（`FindNearestEnemyInDetectRange`+`IsInBasicAttackRange`+`Attack`），不追击不改坐标。
- **「自动」总开关**：不勾=手动走+自动普攻+手动技能；勾=自动打怪/放技能/行走，摇杆可随时干预松手恢复。通关第 5 关（`FeatureUnlock.AutoBattleOpen`=`HasStageCleared(1,4)`）解锁可勾，引导局恒不自动；出口 `PlayerSkillCastMode.IsAutoEnabled(bm)`。**手动模式没操作就原地等（12-25 主人拍板，覆盖 12-24 主动补位）**：`Hero.cs` `if (!autoWalk && !portalWalk)` 只清速度 + 射程内 `FaceToward`/`Attack`，不自动走向屏幕内的怪、不自动并道（怪自己走过来）。
- **战斗 CanvasScaler 按宽匹配 + 前景瓦片补缝（12-24 15:25 定稿）**：战斗画布 `matchWidthOrHeight` 与 `FitBattleBottomPanel`/`ResolveUiLogicalWidth` 同口径走 `DesignAspectLetterbox.ResolveUiMatch()`（瘦屏按宽 0、逻辑宽恒 720）。`BattleViewportFit.Apply` 与 `UICanvasSetup.Apply` 均还原之（14:42 钉 1 曾致左右各裁 118px）。缝隙由 `ParallaxBackground.ApplyVerticalCoverToBand` 只向下延伸前景瓦片 `sizeDelta.y`（顶边不动、不动 walk/map）；`FitParallaxVerticalCover` 传 `BackpackPanel` 的 RectTransform 引用（非一次性死数值）；`ApplyFrontVerticalCover` 先 `Canvas.ForceUpdateCanvases()` 再实时量世界 Y，`LateUpdate` 每 10 帧复量，`_coverAppliedH` 幂等，overlap 取世界量 `0.15f`。🔴 两坑：`map/1/1` 镜像子图是中心锚+pivot.y=1，`InitLayer` 克隆前先 `NormalizeFrontMirrorChildrenToTopAnchor`；`walk` 是地面真源，前景纵向拉伸 k=864/768=1.125 会下移地面线，故 `CaptureWalkBaseline`+按 k 从基准重算 walk 的 posY/sizeDelta.y（实锤 `-497→-565.6, h 140→157.6`，幂等可逆），全项目无其它代码写 walk 变换。`map` 本身锚点/位置/缩放禁代码写。
- **正式关开场黑幕字号（12-25）**：`ChapterSplashOverlay.Build` 三段层次 标题 65 / 正文 `Body` 36（原 28）/ 引言 `Quote` 34（原 26），引导关只有标题不受影响；正文区高 307 逻辑、引言区 179，最长 20 字折行后不越界。
- **微信小游戏端「点开即玩」（12-25 拍板）**：`BootManager.Start()` 在 `UNITY_WECHATMINIGAME && !UNITY_EDITOR` 早走：`AdKillSwitch.EnsureStarted()` + `HideBootVeil()` + `EnterTown()`，**不播厂标 / 健康忠告 / 登录视频 / 登录界面**；新档 → Loading → 引导关黑幕「暮影森林/试炼场」→ 引导战，老档 → Loading → 城镇；清档回 Boot 后同样直接进游戏；公告自动弹/协议勾选/设置入口随登录页一并跳过。编辑器/其它平台保留完整启动链可测。
  - 合规承接（12-25）：`LoadingUI.cs` 运行时补底部健康忠告（字号 21，登录页仍 16）+ 12+ 适龄图（70×89 位置同登录页）+ 第三行「备案号：冀ICP备2026055876号」（`FilingNumber` 常量，微信端小程序备案号，主人 12-25 提供）；「加载中+%」挪右上角避让安全区/胶囊；`SettingsPopupUI` 底部补「用户协议和隐私政策」（同登录页色）→ `AgreementPopupUI`（层级 TownConfirm=910 高于设置 900）。

## 怪物美术统一口径（2026-12-25 主人拍板「以后统一用这一套清楚的版本」）
- 怪物图一律用 `Resources/Config/MonsterSpriteRegistry/{章}/` 这套原版像素画（8章×12 + 金币3 + 徽记3 = 102 张），**不 AI 重绘、不换画风**；新增/改怪物图沿用同规格：64×64（原 32px 最近邻 ×2）、`spritePixelsToUnits 200`、pivot (0.5, 0)、Point 过滤、**不压缩**（`textureCompression 0` / `textureFormat -1`，禁 ASTC 6x6 压糊）。
- 兜底 `Sprite.Create` 的 PPU 写死 200f（`Monster.Init.cs`、`AdventureUI.Detail.cs`）。
- 待办（主人未拍板）：`MonsterSpriteRegistry.asset` 96 个 sprite 引用为旧 hex32 guid，与现 56 字符 meta 不匹配，运行时走路径兜底；是否重连待定。

## 怪物小队战术 AI（2026-12-25「AI 进化」，随 86cde0b2 入库）
- 架构：静态协调器 `Combat/MonsterSquadAI.cs`（近战/远程各 2 枚攻击令牌、5s 全局气泡喊话、放水/惊慌广播、`ResetForBattle` 由 `WavePlanner.BuildCombatWaves` 调）+ 单位侧 `Unit/Monster.Tactics.cs`（外围徘徊+Y 向分离、普攻前摇快慢刀、情绪后撤、头顶「! / !!」TextMesh）；开关与全部数值在 `GameConfig.MONSTER_SQUAD_*`。
- 🔴 边界：只对「正式战斗 `bm.isInBattle && !IsTutorialRun` 的普通怪」生效；引导局/精英/Boss/强盗佣兵/竞技场零变化。08 放水例外（精英/Boss 普攻也能触发一次）。
- 红线：分离只推 `LaneY` 不推 X、不改 `UnitCrowd` 重叠口径、不碰 `Monster.Init.cs` 的前摇逻辑（回池靠 `ResetForReuse`+`TacticsGen` 双清）；喊话唯一出口 `TryCallout` 不另建气泡 Canvas。待实机验收清单见 `Docs/怪物AI进化_小队战术10招_待办任务清单.md`。
