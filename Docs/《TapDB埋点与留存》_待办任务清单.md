# TapDB 埋点与留存 待办任务清单

> **2026-11-30 10:35 主人拍板改道**：后台手工登记 10 事件 + 29 属性太繁琐，不做自定义事件了。改用 **TapDB 预置事件**（后台零登记、SDK 开箱即收），代码侧已落地，见第 1 节。
> 下方第 2 节起是原「自定义事件全登记」方案，作为历史留档，**不再施工**。

---

## 1. 已落地：预置事件方案（2026-11-30，待编译验收）

| 文件 | 改动 |
|---|---|
| `Assets/Scripts/Core/GameAnalytics.cs` | 新增两个预置事件常量与方法：`ReportPresetDungeonComplete(isWin, stageId, isMainQuest)` 走 `#dungeon_complete`；`ReportPresetGacha(poolType, rarity, itemId)` 走 `#gacha`。预置事件名与属性名按官方字典原样带 `#`（这是「预置」标识，与自定义事件字母开头两套体系，互不冲突）。 |
| `Assets/Scripts/Managers/BattleManager.Death.cs:554` | 结算快照里挂 `ReportPresetDungeonComplete`，胜负都报，`is_main_quest` 取 `!IsSideIsland`。 |
> 注（2026-11-30 行号校正）：`BattleManager.Settlement.cs` 已拆成 6 个 partial，本文旧行号失效；按**方法名**查 [BattleManager_方法位置索引.md](BattleManager_方法位置索引.md)。

| `Assets/Scripts/Managers/BattleManager.DraftLive.cs` `CoInstantPick()` | 抽奖生效后挂 `ReportPresetGacha`，`pool_type`=0随机/1定向，`rarity`=`(int)card.Rarity`，`item_id`=`card.Id`。 |

**后台要做的**：**什么都不用填**。`#dungeon_complete` 和 `#gacha` 是 TapDB 预置事件，属性 `#is_win` / `#dungeon_id` / `#is_main_quest` / `#pool_id` / `#rarity` / `#item_id` 都是预置属性，系统内置。

**验收**：跑一局（含抽奖）→ TapDB「事件管理」里这两个事件的「曾否上报」变「是」→ 分析页能按事件查到数据；再拼关卡漏斗（进关→胜负）与抽奖漏斗。

**覆盖缺口**（预置事件的固有限制，非 bug）：没有 `app_launch` 的游客启动点（用预置 `dau_device` 顶）、没有精确 D1 塔克领取（用 `#resource_income` 或后续再决定）。核心漏斗先跑起来。

**2026-11-30 10:57 补**：主人已在 TapDB 后台通过「导入未登记事件」把带 # 的自定义事件名补登记（#run_end / #app_launch / #platform / #game_version / #is_tap_account / #total_runs / #total_deaths 等）。为与后台对齐，GameAnalytics.cs 已把自定义事件名与属性名全部恢复带 #（保留本轮新增的预置事件方法）。新代码上报名字与后台登记完全一致。

⚠️ 本机无引擎，仅静态核对：三文件 `#if`/花括号配平、变量在作用域内。**编译请主人跑**。

---

## 2. 历史方案（自定义事件全登记，已作废，仅留档）

## 1. 现状（已核对代码与后台，均为事实）

### 1.1 代码侧

`Assets/Scripts/Core/GameAnalytics.cs` 已有完整封装（唯一出口，业务层不直接碰 TapSDK）：

- 9 个业务事件常量：`app_launch` / `run_start` / `run_end` / `stage_enter` / `chapter_clear` / `draft_pull` / `equip_replace` / `talent_pick` / `guide_step`
- 7 个分享事件常量（`share_*` / `taptap_*`），本次不在范围内
- 通用属性：`platform`、`game_version`
- 用户属性：`total_runs`、`total_deaths`、`total_login_days`、`highest_chapter`
- 所有上报包在 `if TAPSDK_ENABLED` 内，失败 `Debug.LogError`（符合项目纪律）

### 1.2 实际调用点（只有 2 个）

| 方法 | 位置 | 问题 |
|---|---|---|
| `ReportAppLaunch` | `Assets/Scripts/UI/LoginUI.cs:233` | **只在 TapTap 登录成功后调用**；游客不登录永远不上报 |
| `ReportRunEnd` | `Assets/Scripts/Managers/BattleManager.Death.cs:560`（经 `FillSettlementSnapshot` :522） | 死亡/胜利/撤离都覆盖，正常 |

### 1.3 零调用点（方法写了但没人调）

业务事件 7 个：`ReportRunStart`、`ReportStageEnter`、`ReportChapterClear`、`ReportDraftPull`、`ReportEquipReplace`、`ReportTalentPick`、`ReportGuideStep`
用户属性 2 个：`AddLoginDay`、`UpdateHighestChapter`

### 1.4 TapDB 后台侧（2026-11-30 09:36 截图核对）

- 「事件管理」只有 9 个预置派生事件（dau/mau/wau 系列 + device_charge/refund），**0 个自定义事件**
- 昨日接收：dau_device 26、dau_user 28、dvau_device 28 → SDK 初始化与上报链路是通的
- 所有事件最近更新时间 2026-10-06 06:25:37，之后再没加过

### 1.5 根因（TapDB 官方文档原文）

TapDB 采用元数据预注册模式：「events and attributes to be collected must be registered... the data that meet the conditions will be stored, and the data that do not meet the conditions will be rejected」。
即：**自定义事件与属性必须先在后天注册，未注册的上报会被直接拒收**，不会出现在任何报表里。
→ 代码里 11 个事件全被拒，所以后台一条都看不到。

---

## 2. 目标与验收指标

- 目标：打通「启动 → 引导 → 首关 → 抽奖 → 次日回访」全链路，能算出每一步的转化率
- 验收指标（TapDB 后台可见）：
  - 首日漏斗：`app_launch` → `guide_step` 最后一步 → `run_end`(is_victory=1) → `draft_pull`
  - 次日回访：`app_launch` 按安装日归队列，算 +1 日回访率
  - D1 塔克领取：`login_claim`(claim_type=starter, day=1)
- 不设数值目标（本轮只补数据，不改玩法）

---

## 3. 任务清单

### 任务 0｜TapDB 后台元数据注册（人工，必须先做，施工模型做不了）

**0.1 创建自定义事件**（TapDB 后台 → 配置 → 事件管理 → 创建事件）

| # | 事件名 | 显示名 | 说明（触发时机） | 绑定自定义属性 |
|---|---|---|---|---|
| 1 | `app_launch` | 应用启动 | 每次进程启动、SDK 初始化完成后一次 | 无 |
| 2 | `run_start` | 进入冒险 | 点击开始战斗、真正进战斗前 | `chapter` `stage_id` `run_index` `gold` |
| 3 | `run_end` | 一局结束 | 死亡/胜利/撤离结算时 | `is_death` `is_victory` `chapter` `stage_id` `gold_gained` `talent_gained` `equip_count` `stone_delta` `decompose_delta` `mvp` `duration_sec` |
| 4 | `stage_enter` | 进入关卡 | 进入关卡场景时 | `chapter` `stage_id` |
| 5 | `chapter_clear` | 章节通关 | 章节 BOSS 通关、推进下一章时 | `chapter` `run_count` `death_count` |
| 6 | `draft_pull` | 抽奖 | 每次抽奖生效（取消替换不报） | `pool_type` `rarity` `gold_cost` |
| 7 | `equip_replace` | 装备替换 | 确认替换装备时 | `power_delta` `same_attr_count` |
| 8 | `talent_pick` | 天赋选择 | 天赋解锁/升级成功时 | `talent_id` `talent_cost` |
| 9 | `guide_step` | 引导步骤 | 新手引导每推进一步 | `step` |
| 10 | `login_claim` | 登录奖励领取 | 每日登录弹窗领取成功（新增，见任务 3） | `claim_type` `day` `mercenary_id` |

**0.2 预登记事件属性**（配置 → 事件属性管理，共 29 条）

| 属性名 | 类型 | 说明 |
|---|---|---|
| `chapter` | 数值-integer | 章节号 1–8 |
| `stage_id` | 数值-integer | 关卡序号 |
| `run_index` | 数值-integer | 本局第几次冒险 |
| `gold` | 数值-integer | 开局金币 |
| `is_death` | 数值-integer | 0/1 |
| `is_victory` | 数值-integer | 0/1 |
| `gold_gained` | 数值-bigint | 本局金币毛收入 |
| `talent_gained` | 数值-integer | 本局天赋点 |
| `equip_count` | 数值-integer | 本局装备数 |
| `stone_delta` | 数值-integer | 附魔石增量 |
| `decompose_delta` | 数值-integer | 分解材料增量 |
| `mvp` | 文本 | MVP 佣兵 ID，无则 none |
| `duration_sec` | 数值-integer | 本局时长（秒） |
| `run_count` | 数值-integer | 章节内局数 |
| `death_count` | 数值-integer | 章节内死亡数 |
| `pool_type` | 数值-integer | 0=随机 1=定向 |
| `rarity` | 数值-integer | 稀有度 |
| `gold_cost` | 数值-integer | 本次抽奖花费 |
| `power_delta` | 数值-integer | 战力变化 |
| `same_attr_count` | 数值-integer | 同属性条数 |
| `talent_id` | 文本 | 天赋 ID |
| `talent_cost` | 数值-integer | 天赋花费 |
| `step` | 数值-integer | 引导步骤号 |
| `claim_type` | 文本 | starter / cycle / streak |
| `day` | 数值-integer | 登录天数 |
| `mercenary_id` | 文本 | 发放佣兵 ID（无则空串） |
| `platform` | 文本 | android |
| `game_version` | 文本 | 应用版本号 |
| `is_tap_account` | 数值-integer | 0=游客 1=TapTap 账号 |

**0.2.1 界面字段怎么填**（新建事件属性弹窗）

| 弹窗字段 | 填什么 | 例子（第一条 chapter） |
|---|---|---|
| 属性名 | 清单表格「属性名」列，不带 #，字母开头 |  |
| 显示名 | 自己起中文名，给自己看的 | 章节号 |
| 数据类型 | 数值列按下面三选一：整数选「数值-integer」，gold_gained 选「数值-bigint」，string 选「文本」 | 数值-integer |
| 单位 | 留空 | 空 |
| 状态 | 正常（默认） | 正常 |
| 备注 | 清单表格「说明」列，可留空 | 当前章节号 1–8 |

⚠️ 属性名红字「字母开头的字母数字下划线组合」是**规则说明不是报错**；属性名和数据类型**保存后不可修改**，且自定义属性**不能删除**，填前核对拼写。

**0.3 预登记用户属性**（配置 → 用户属性管理，4 条，均为 number）
`total_runs`、`total_deaths`、`total_login_days`、`highest_chapter`

**0.4 注册后自检**
「事件管理」确认 10 条事件状态=正常、是否上报=否（等客户端上报）。

---

### 任务 1｜修 `app_launch` 时机（代码）

- 文件：`Assets/Scripts/UI/LoginUI.cs:233`
- 现状：`GameAnalytics.ReportAppLaunch()` 写在 `OnClickTapLogin` 成功回调里 → 游客不登录就永远不报
- 做法：
  1. 删除 `LoginUI.cs:233` 这一行；
  2. 在 `Assets/Scripts/Core/TapTapBootstrap.cs` 的 `HandleInitResult(true, ...)` 成功分支里、`_onInitCompleted?.Invoke(true, ...)` 之前调用一次 `GameAnalytics.ReportAppLaunch()`；
  3. 每进程只报一次（`Init()` 已有 `Initialized` 守卫，天然只执行一次）。
- 验收：冷启动不点 TapTap 登录，TapDB 分析页能查到 `app_launch`。

### 任务 2｜补齐 7 个零调用业务事件（代码）

| 事件 | 挂点（文件:行） | 做法 | 验收 |
|---|---|---|---|
| `run_start` | `Assets/Scripts/UI/AdventureUI.Interaction.cs:680` `OnStartBattle()` | 校验通过、真正进战斗前调 `ReportRunStart(chapter, stageId, runIndex, gold)` | 每次开战后台 +1 条 |
| `stage_enter` | 同 `OnStartBattle()`，紧挨 `run_start` 之后 | 调 `ReportStageEnter(chapter, stageId)`；若确认与 `run_start` 一一对应则只保留一条（见待确认 3） | 每次进关 +1 条 |
| `chapter_clear` | `Assets/Scripts/Managers/ChapterManager.cs:455` `OnStageComplete()` | 章节通关分支调 `ReportChapterClear(chapter, runCount, deathCount)` | 通关章节时出现 |
| `draft_pull` | `Assets/Scripts/Managers/BattleManager.DraftLive.cs` `CoInstantPick()` `NoteDraw()` 之后 | 调 `ReportDraftPull((int)cat, rarity, cost)`；**取消替换（ok=false）不报** | 每次生效抽奖 +1 条 |
| `talent_pick` | `Assets/Scripts/Systems/TalentSystem.cs` 的 `TryUnlock` / `TryUpgradeRightNode` 成功分支 | 调 `ReportTalentPick(talentId, cost)` | 点亮/升级天赋各 +1 条 |
| `guide_step` | `Assets/Scripts/Story/FirstRunGuide.cs:860` `Advance(step, note)` | 调 `ReportGuideStep((int)step)` | 引导每推进一步 +1 条 |
| `equip_replace` | 装备替换确认 UI（位置待定位，见待确认 1） | 调 `ReportEquipReplace(powerDelta, sameAttrCount)` | 替换确认 +1 条 |

### 任务 3｜新增 `login_claim`（代码 + 后台）

- 文件：`Assets/Scripts/UI/DailyLoginUI.Clicks.cs`
- 挂点：`OnClickStarter`（:16）、`OnClickCycle`（:44）、`OnClickStreak`（:66）的 `if (ok)` 分支
- 做法：
  1. `GameAnalytics.cs` 加常量 `EvLoginClaim = "login_claim"` 与方法 `ReportLoginClaim(string claimType, int day, string mercId)`；
  2. 三个领取点各调一次，`claimType` 分别传 `"starter"` / `"cycle"` / `"streak"`；
  3. `mercId` 取 `DailyLoginSystem.LastGrantedMercHireId`，空则传 `""`；
  4. 后台按任务 0.1 第 10 条创建事件、按 0.2 登记属性。
- 验收：领 D1 塔克后，`login_claim` 带 `claim_type=starter`、`day=1`、`mercenary_id=H003`。

### 任务 4｜用户属性挂点（代码）

| 属性 | 挂点 | 做法 |
|---|---|---|
| `total_login_days` | 每日登录弹窗展示/刷新时 | `GameAnalytics.AddLoginDay()`，每自然日一次（用现有跨天 dayKey 守卫） |
| `highest_chapter` | `ChapterManager.OnStageComplete()` 章节推进分支 | `GameAnalytics.UpdateHighestChapter(chapter)` |
| `total_runs` / `total_deaths` | 已有（`BattleManager.Death.cs:572-573`） | 不动 |

### 任务 5｜验收（施工后）

1. 编辑器编译零 CS 报错。
2. 跑一局：启动 → 引导 → 首关 → 抽奖 → 结算，**TapDB「事件管理」的"是否上报"应逐条变为"是"**。
3. 分析页按事件名查，每条至少 1 条数据。
4. 首日漏斗可算：`app_launch` → `guide_step`(最后一步) → `run_end`(is_victory=1) → `draft_pull`。
5. 某条仍无数据：按「后台是否注册成功 → init 是否执行 → Client ID/Token → 包体是否带 TapDB 模块 → 抓包」倒查。

---

## 4. 待确认项

1. **装备替换确认的代码位置**：`ReportEquipReplace` 没有现成调用点，需施工模型先搜"替换/确认"UI（可能在 `BattleBagUI` 或装备对比弹窗），找到后按任务 2 接；**找不到就跳过这条**，不新增 UI。
2. **# 前缀口径（2026-11-30 10:57 最终）**：TapDB「新建事件」页拒绝 # 开头，但「导入未登记事件」通道**接受带 #**（主人已实测导入成功）。故自定义事件名/属性名**一律带 #**，与后台登记对齐。GameAnalytics.cs 已恢复带 #。
3. **`stage_enter` 与 `run_start` 是否重复**：主线"一关一次"结构下两者可能一一对应；若确认重复，保留 `run_start`，`stage_enter` 不接（省一条事件）。
4. **分享 7 个事件**：本次不建、不接，等分享导流上线再说。

---

## 5. 施工红线

- **只加调用，不改现有逻辑**：`GameAnalytics.cs` 现有方法签名不动（除新增 `ReportLoginClaim`）；`run_end` 的调用链（`FillSettlementSnapshot`）不动。
- **事件名/属性名一字不改**：必须与后台注册完全一致，大小写、前缀（一律无 #）、下划线都不能变；否则上报被拒。
- **不新增 UI、不改预制体、不动美术排版**。
- **不主动提交**：改完只留工作区，等主人验证后说"提交"再 commit + push。
- **上报失败必须 `Debug.LogError`**：沿用 `GameAnalytics.Log` 现有口径，不静默、不兜底。
- 本机无团结编辑器，编译验证必须由主人在编辑器跑一次；施工模型只能静态核对括号与 `if` 配平，**不得把"静态核对通过"说成"编译通过"**。

---

## 6. 施工顺序

1. 人工：任务 0（后台注册 10 事件 + 29 属性 + 4 用户属性）
2. 施工：任务 1 → 任务 2 → 任务 3 → 任务 4
3. 主人：编辑器编译 + 跑一局
4. 验收：任务 5
5. 通过后：等 12/07 完整 7 日留存数据，再决定 P1 回访钩子（关底预告 D1 塔克 + 未解锁内容）怎么做

---

## 7. 本轮明确不做

- 不改关卡难度、波数、经验曲线、掉落（数值侧零改动）
- 不做 7 日签到/目标系统（等埋点数据确认流失点后再拍）
- 不做支线随机化（涉及机制，单独拍板）
- 不接广告、不做买量、不做离线挂机收益
- 不改引导节奏、不动剧情触发规则
