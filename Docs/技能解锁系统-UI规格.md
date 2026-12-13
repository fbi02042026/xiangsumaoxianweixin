# 技能解锁系统 · UI 规格（v1，交施工）

> 版本 v1 · 2026-12-13 · 银橙AI 出规格 · 目标引擎 Unity UGUI（团结 2022.3.62t16）· 平台仅微信小游戏
> 本文档只给**规格 + 落地清单**，运行时代码交施工。价格数值标【待设计验证】，上线后只改常量。

---

## 0. 结论先行

1. **两层界面**：① 技能选择面板（`SkillSelectUI`，已存在，运行时建树不改预制体几何）；② 购买确认弹窗（复用默认弹窗 `Resources/Prefabs/Battle/EvacuateConfirmPopup`，**不新建皮**）。
2. **按钮逻辑（主人 2026-12-13 定）**：已解锁格 = 只有「上阵 / 下阵」按钮；未解锁格 = 只有「购买」按钮，点击弹购买确认框。一格一态一行为，不混。
3. **皮的排版已优化，无需重做**：默认弹窗 10-24 统一排版（标题报喜金 / 正文居中行距 1.2 / 底框九宫格自适应）+ 11-29 价格行现成。本规格只做**场景化落位**，不重造排版。
4. **货币图标零新增**：金币 `CommonIconSprites/icon_gold`、钻石 `CommonIconSprites/icon_diamond_blue`，全项目唯一出口，缺图由它报缺。
5. **差额提示走 toast**（现成 `UIManager.ShowToast`），不在弹窗内另起文本行。
6. **未解锁锁图标叠独立节点**（主人 2026-12-13 拍板）：图标位压灰 **+ 格中心叠一张独立锁图**，两者并存、锁图不替换图标；资源走 `RuntimeLockSprite.Get()` 唯一出口，**零新增美术**。

---

## 1. 界面结构与层级

| 层 | 节点 | 职责 | 遮罩 / 拦截 |
|---|---|---|---|
| L1 技能面板 | `CharacterUI` → `Panel/Skills`（`SkillSelectUI`） | 9 格技能 + 详情 + 上阵/购买 | Dim 黑 `0,0,0,0.55`，点 Dim 关窗 |
| L2 购买确认 | `StaminaConfirmPopup`（默认弹窗实例，DDOL） | 花金/钻解锁的二次确认 | 自身 Dim 全屏拦截；`UiSort.TownConfirm=910` 高于 L1 |

**层级铁律**：L2 必须 `SetAsLastSibling()` + Canvas `RefreshPopup(910)`，否则被 L1 的 Dim 吃掉点击（项目既有事故：清除数据确认框点不动）。

---

## 2. 版式四件套（技能选择面板）

### 2.1 栅格
- 9 格 `GridLayoutGroup`，模板 `Skill_0`，`localScale = 0.8`（主人手摆，施工不许改）。
- 格子视觉尺寸 **80×80 设计像素** ×0.8 = 实际 64×64；间距、padding、constraint 全部沿用预制体真值，**禁止写死 sizeDelta/anchoredPosition**（`SkillSelectUI.EnsureSlots` 只对瘦屏缩 cellSize，只缩不涨）。

### 2.2 字号阶梯（唯一真源 = `GameFonts.GetChinese()`）

| 档 | 字号 | 用途 | 色 |
|---|---|---|---|
| 标题 | 28 | `Panel/Title`「技能」 | 白（面板内，不走报喜金） |
| 详情正文 | 24 | `DescText` 技能效果 + 状态 | `1,0.95,0.85` 米白 |
| 技能名 | 14 | 每格 `Label` | 按品质色（见 §5） |
| 角标 | 14 | `CarryChip` 上沿条 | 金 `1,0.84,0.38` / 白 `1,1,1,0.92` / 锁定灰 |

### 2.3 点击区
- 技能格点击区 = 整格 **64×64 实际像素**（≥ 触屏 88×88 建议值的 0.73——受限于 9 格同屏，沿用现成，不放大）；按钮 `transition = None`。
- 关闭按钮 `CloseButton` **44×44 设计像素**（：`Set(..., -12,-12, 44,44)`）。

### 2.4 具名边界值（九宫格）

| 资源 | 左 | 下 | 右 | 上 | 引擎设置 |
|---|---|---|---|---|---|
| 默认弹窗底框 `EvacuateConfirmPopup/Panel` | 沿用预制体 Sprite Border（贴图自带） | 同 | 同 | 同 | `Image.type = Sliced`，不改 type；PPU 用预制体真值 |
| 技能格底图 | 无九宫格（Simple 拉伸 106×106→110 不变形） | — | — | — | `preserveAspect = true` |
| `CarryChip` 上沿条 | 无（纯色 Image） | — | — | — | 黑 `0,0,0,0.55`，贴格顶高 18px |

> ⚠️ Unity Border 顺序 = **左 下 右 上**；其余引擎（Godot/UE 左上右下、Cocos 左右上下）需按具名值重排，不可抄序列。

---

## 3. 技能格状态矩阵（核心交互，按主人定稿）

一格只呈现三态之一，按钮语义互斥：

| 状态 | 判定 | 按钮文案 | 点击行为 | 图标 / 名字 | 上沿角标 `CarryChip` |
|---|---|---|---|---|---|
| **A 未解锁** | `!IsUnlocked(def, data)` | **购买** | 弹 §4 购买确认框 | 图标 `LockedTint=0.42,0.42,0.42,1` 压暗；名字同灰；**格中心叠独立锁图**（见 §3.1） | 不显示（或「未解锁」灰字，施工二选一，见 §8 待确认） |
| **B 已解锁·未上阵** | `IsUnlocked && !IsCarried` | **上阵** | `CarriedSkills.TryToggle` → 上阵；满 2 则 toast「先取消一个」 | 原色图标 + 品质色名字 | 白 `1,1,1,0.92`，字「上阵」 |
| **C 已上阵** | `IsUnlocked && IsCarried` | **下阵** | `TryToggle` → 取消上阵 | 原色 + 品质色 + 选中高亮节点「选中/Selected」亮 | 金 `1,0.84,0.38`，字「下阵」（原「取消」统一改「下阵」） |

- **最多 2 个**：`CarriedSkills.MaxCarried = 2`，满员时 B 态点击只 toast 不切换。
- **三态按钮互斥实现**：现 `OnSlotClicked` 无条件 `TryToggle`，施工需加前置——未解锁分支改走 `SkillUnlockPopup.Show(def)`（§4），已解锁才 `TryToggle`。**不新增第四态**。
- **角标文案**：现「取消」按主人口径统一改「下阵」（文案变更，行为不变）。

### 3.1 锁图标（主人 2026-12-13 拍板：图标变灰 + 格中心独立锁图）

**一句话**：未解锁 = 图标照旧压灰 + 在技能图上**叠一张独立锁图**；锁图不替换图标、不遮半透明黑罩，只是中间一个锁。

| 项 | 落位 | 真源 / 依据 |
|---|---|---|
| 资源 | `Resources/UI/Common/锁`（原图 **36×55**），**唯一出口 `RuntimeLockSprite.Get()`** | `RuntimeLockSprite.cs`；BossTargetMark / 天赋页 / 冒险页章节条 / 背包格同款，**零新增美术** |
| 节点 | 每格下独立子节点 `LockIcon`，运行时建（prefab 不改，铁律 3），复用不重复建 | 抄 `AdventureUI.NewStageLock.EnsureNewStageLockIcon` 幂等模式 |
| 几何 | 锚点 **0.28~0.72**（占格 44%）居中，pivot (0.5,0.5)，offset 全 0，`preserveAspect=true` | `BackpackGridVisual.EnsureLockIcon` L758-776；用锚点而非 sizeDelta，GridLayout 未重建也不缩成点 |
| 显示尺寸 | 按格高自适应：格 64×64 实际 → 锁图高约 **28px**（44%），非拉伸 | 原图 36×55 竖版，`preserveAspect` 保比例 |
| 颜色 | `Color.white`，不二次压暗（图标位已 `LockedTint=0.42` 灰底，锁图须清晰可辨） | 背包格同款（`BackpackGridVisual` L774） |
| 射线 | **`raycastTarget=false`** —— 点锁图 = 点格子 = 弹购买框（与背包格相反：背包锁格不可点故遮罩吃点击；技能格必须可点购买） | `AdventureUI.NewStageLock` L58 同口径 |
| 显隐 | 幂等：已有就复用，`SetActive(locked)`；解锁即隐藏（节点保留不删） | `ApplyNewStageLock` L23-29 |
| 挂载时机 | `RefreshSlots()` 每格算 `unlocked` 后同步调 `ApplyLockIcon(i, unlocked)`；与 `ApplySlotTint` 并列 | 显隐单一出口，避免解锁后锁图残留 |

> ⚠️ **与背包锁格的关键差异**：背包 `EnsureLockOverlay` 有半透明黑遮罩 + `raycastTarget=true`（未解锁不可点）；**技能格不能有黑遮罩、锁图不能吃点击**——未解锁格要能点出购买框。只叠锁图，不叠遮罩。

---

## 4. 购买确认弹窗（复用默认皮，不新建）

### 4.1 调用契约
`SkillUnlockPopup.Show(def, onUnlocked)` → 内部 `StaminaConfirmPopup.ShowChoice(...)`：
- `title` = `def.displayName`，`titleColor` = 该技能品质色（§5）
- `body` = `PlayerSkillDefs.FormatUnlockHint(def)` 现成文案（「可在技能页花 X 金币/钻石解锁」）
- `okLabel` = 「购买」，`cancelLabel` = 「取消」
- `priceLabel` = `需 {unlockPrice}`，`priceIcon` = 对应货币图标
- `onOk` = 扣费落账后回调刷新网格（见 §6 经济链）

### 4.2 几何落位（具名值，来自现成 `ApplyPriceRow` / `ShowChoice`）

| 元素 | 锚点 | 尺寸 | 位置 | 依据 |
|---|---|---|---|---|
| 面板 `Panel` | 中心 (0.5,0.5) | 宽 **520**，高 `FitPanelToBody` 自适应 | — | 只缩不涨，钳预制体 440 |
| 标题 `Title` | 顶锚 (0.5,1) | 沿用预制体 | y = 预制体真值（`titleDrop=0`） | `ApplyTitleDrop` |
| 正文 `Body` | 顶锚 | 沿用预制体 | 起点 y = **-100**（面板顶→正文） | `FitPanelToBody.topOffset` |
| 价格行文本 | 底锚 (0.5,0) | **300×44**，字号 **25** | 按钮顶 + **8** 呼吸 + 22 | `ApplyPriceRow` L351/380 |
| 价格行图标 | 底锚 (0.5,0) | **40×40** | 文本右 + 间距 **6** | `ApplyPriceRow` L363/385 |
| 双按钮 | 底锚 x `0.28`/`0.72` | rect 33×1.7≈**56** 实高 | y = **28** | `Bind`/`ApplyButtonLayout` |

- 价格行整行中心与「购买」按钮同锚点 x（`rowCenterX = (_okRt.anchorMin.x - 0.5) * panelW`），**不写死面板中轴**。
- 正文与按钮顶缘留 **36px** 呼吸（`FitPanelToBody`）。

### 4.3 状态矩阵（确认框按钮）

| 状态 | 确认键「购买」 | 触发 | 反馈 |
|---|---|---|---|
| 余额足 | 常态 | 点购买 | 扣费 → `PlayerSkillDefs.Unlock` → 存档 → toast「解锁成功」→ 回调刷新（该格转 B 态并置顶） |
| 余额不足 | **置灰**（`SetOkGray(true)`，变灰但仍可点） | 点购买 | `TrySpend` 内部 fail closed → toast 差额「还差 X 金币/钻石」→ 不扣、不解锁、窗保持 |
| 取消 / 点暗底 | — | 点取消或暗底 | 关窗，零副作用 |

> 余额判定：开窗后按当次余额调 `SetOkGray`，每次开窗自动还原（`Show` 里 `_okGray=false`）。

---

## 5. 品质色表（唯一真源 `RarityPalette`，禁止另抄）

| 品质档 | 枚举 | 色值 RGB | 本批技能 |
|---|---|---|---|
| 普通（白） | `Common` | `0.80, 0.82, 0.86` | `heal_spring`、`holy_barrier` |
| 优秀（绿） | `Uncommon` | `0.35, 0.78, 0.40` | `battle_surge`、`deadly_focus` |
| 稀有（蓝） | `Rare` | `0.35, 0.68, 0.98` | `gale_stance`、`heavy_cleave` |
| 传说（橙） | `Legendary` | `1.00, 0.72, 0.20` | `thunder_verdict`、`starfall`、`whirlwind` |

- `Epic` 紫 `0.72,0.42,0.95` 为旧档保留值，**新代码不产出、不设价、不出现在弹窗**。
- 技能名色走 `SkillSelectUI.NameColorOf` → `SkillRarityUtil.Tint(SkillDraftMeta.Rarity(id))`，单一出口，三处共用（面板 / 战斗技槽 / 获得弹窗）。
- 确认框标题色 = 同一品质色，经 `ShowChoice(titleColor:)` 传入；**白阶标题就是白，不许一律金**。

---

## 6. 图标与命名清单（零新增资源）

| 用途 | 命名 / 路径 | 加载出口 | 缺失处理 |
|---|---|---|---|
| 金币 | `icon_gold` → `Resources/UI/Icons/Common/icon_gold` | `CommonIconSprites.Load("icon_gold")` | 由 CommonIconSprites 报缺，不自造 |
| 钻石 | `icon_diamond_blue` → `Resources/UI/Icons/Common/icon_diamond_blue` | `CommonIconSprites.Load("icon_diamond_blue")` | 同上 |
| 技能图标 | `UI/Icons/SkillIcon/{skillId}`（106×106） | `SkillSelectUI.LoadSkillIcon` | `LogError` 露白框，不兜底 |
| 锁图标 | `Resources/UI/Common/锁`（原图 36×55） | **`RuntimeLockSprite.Get()`** | 内部已做有图用图；编辑器另有 `Assets/Art/UI/Common/锁.png` 兜底 |
| 上阵高亮 | 预制体「选中/Selected」节点（106×106 发光） | `GetOrBindSelectedMark` | 缺则 null，不新建 |

**不新增任何图标**。锁图标走 `RuntimeLockSprite.Get()` 唯一出口，禁止在 `SkillSelectUI` 里另写一份 `Resources.Load("UI/Common/锁")`。

---

## 7. 排序规则（已解锁在前）

`RebuildSlotOrder` 改排序口径：

```
已解锁在前 → 品质升序（白→绿→蓝→橙）→ 同品质按获得顺序
未解锁在后 → 品质升序
```

- **获得顺序来源**（不新增字段）：自带 `heal_spring` 固定最前 → 章节解锁按章号 → 购买技按 `SaveData.unlockedSkills` List 插入序。
- 现 `_slotToAll` 用 `idx.Sort` 稳定排序（品质升序 + 同品质保留 `All` 原序）；施工需在比较器首键加「解锁状态」，其余不动。
- 槽位与 `PlayerSkillDefs.All` 下标解耦（`_slotToAll` 映射），存档仍按 id，排序变化不影响持久化。

### 解锁表 v1（9 技全落位）

| 技能 | 品质 | 渠道 | 价格 v1 | unlockSource / Chapter / Currency |
|---|---|---|---|---|
| `heal_spring` | 白 | 开局自带（默认上阵） | 免费 | `None` / 0 / — |
| `holy_barrier` | 白 | 通关第 1 章 | 免费 | `Chapter` / 1 / — |
| `battle_surge` | 绿 | 金币 | **1500 金**【待设计验证】 | `Shop` / 0 / 0=金币 |
| `deadly_focus` | 绿 | 金币 | **900 金**【待设计验证】 | `Shop` / 0 / 0=金币 |
| `gale_stance` | 蓝 | 钻石 | **100 钻**【待设计验证】 | `Shop` / 0 / 2=钻石 |
| `heavy_cleave` | 蓝 | 钻石 | **70 钻**【待设计验证】 | `Shop` / 0 / 2=钻石 |
| `thunder_verdict` | 橙 | 钻石 | **180 钻**【待设计验证】 | `Shop` / 0 / 2=钻石 |
| `starfall` | 橙 | 钻石 | **260 钻**【待设计验证】 | `Shop` / 0 / 2=钻石 |
| `whirlwind` | 橙 | 钻石 | **300 钻**【待设计验证】 | `Shop` / 0 / 2=钻石 |

- 差异化定价对应真实效果差（`battle_surge` +30% 攻 > `deadly_focus` 暴击；`thunder_verdict` 已削封顶 3 目标最便宜），不是价格陷阱。
- 绿/蓝/橙**互不前置**：全走 `UnlockSource.Shop`，资源够即可买任意，`Unlock` 现无前置校验，天然成立。
- 前 6 个填 `PlayerSkillDefs.Fallback[]`；`heavy_cleave/whirlwind/starfall` 填 `player_skills.csv`，并确认 `PlayerSkillTable.Overlay` 不覆盖这几列（否则表覆盖 Fallback，白改）。

> ⚠️ **落地时纠正（2026-12-13）**：上面这条行不通，已改为独立表。原因：① `PlayerSkillTable.Row` **没有** `unlockSource/unlockPrice/unlockCurrency` 三列，CSV 填不了；② `Fallback` 只有 6 条，`heavy_cleave/whirlwind/starfall` 仅存在于 CSV，`EnsureLoaded` 的 `Append` 分支 `new Def` 时 `unlockSource` 默认 `None`（= 开局自带），写不进 Fallback。现真源 = `PlayerSkillDefs.UnlockPolicy`（9 条全量），`EnsureLoaded` 末尾 `ApplyUnlockPolicy()` 在 CSV overlay 之后覆盖一次。

---

## 8. 多分辨率适配（沿用现成，不改主人几何）

- 判据 `UiLayoutStretch.IsThinnerScreen()`：非瘦屏**完整还原**预制体几何（主人手摆一寸不改）；瘦屏只做两件兜底：
  1. Dim 遮罩按 `k = max(rootW/800, rootH/1400)` 等比放大（只放大不缩小）；
  2. `GridLayoutGroup.cellSize` 防溢出，只缩小不放大；`cellSize` 之外的 sizeDelta/anchor/pos 一律不写。
- `Skill_N` 的 `localScale 0.8` **绝不改**（每格上阵/购买按钮跟着格子走，无需单独适配）。
- 购买确认弹窗：`Panel` 宽固定 520，高自适应；价格行随按钮锚点定位，横竖屏无需额外分支。

---

## 9. 落地清单（交施工，按依赖序）

| # | 改动 | 文件 | 依赖 / 验收 |
|---|---|---|---|
| S1 | 填解锁表：**`PlayerSkillDefs.UnlockPolicy` 独立静态表（9 条全量）**，`EnsureLoaded` 末尾 `ApplyUnlockPolicy()` 覆盖一次 | `PlayerSkillDefs.cs` | 9 技渠道/价格/品质色与 §7 表一致 |
| S2 | 三态按钮：未解锁→`SkillUnlockPopup.Show(def)`；已解锁→`TryToggle`；角标「取消」改「下阵」 | `SkillSelectUI.cs` `OnSlotClicked` / `RefreshCarryChips` | A/B/C 三态行为互斥；满 2 提示；不新增第四态 |
| S2b | 锁图：每格建独立 `LockIcon`（`RuntimeLockSprite.Get()`，锚点 0.28~0.72 居中，`raycastTarget=false`），`RefreshSlots` 按 `unlocked` 幂等显隐 | `SkillSelectUI.cs` 新增 `ApplyLockIcon(i, unlocked)`，与 `ApplySlotTint` 并列调用 | 未解锁=图标灰+中心锁图；解锁后锁图隐藏不残留；**点锁图仍能弹购买框**（射线穿透）；无黑遮罩 |
| S3 | 新增 `SkillUnlockPopup`（照 `BackpackCellUnlockPopup` 骨架，复用 `StaminaConfirmPopup.ShowChoice` 皮） | 新增 `SkillUnlockPopup.cs` | 确认框标题=品质色 + 货币图标 + 价格行；不新建弹窗 host |
| S4 | 购买落账：金币走 Gold 出口 / 钻走 `ResourceWallet.TrySpendDiamond`，`PlayerSkillDefs.Unlock` → 存档 → 刷新置顶 | `SkillUnlockPopup.cs` | fail closed：余额不足不扣不解锁、toast 差额；成功解锁转 B 态并置顶 |
| S5 | `SetOkGray` 按当次余额置灰确认键 | `SkillUnlockPopup.cs`（开窗后调） | 不足时灰但可点，点后 toast 差额 |
| S6 | `RebuildSlotOrder` 首键加解锁状态 | `SkillSelectUI.cs` | 已解锁在前 → 品质升序 → 获得序；未解锁在后按品质 |
| S7 | 差额 toast「还差 X 金币/钻石」 | `SkillUnlockPopup.cs` | 走 `UIManager.ShowToast`，不在弹窗内加文本行 |

**架构校验点**：
- S3 **不新建弹窗 host**（硬规则，复用 `StaminaConfirmPopup` 同一实例），否则层级/DDOL/刷新重绑全要重来。
- S4 扣费走唯一出口（钻=`TrySpendDiamond`），禁止第二套扣费路径；`save:false` 合并扣费+落账一次存档。
- S6 排序键与 `NameColorOf` 的稀有度真源必须同为 `SkillDraftMeta.Rarity`，否则颜色与排序错位。
- 全部改动不动任何预制体几何（`铁律 3`）；缺资源报缺，不兜底、不造图。

---

## 10. 验收标准

- 新档开局：仅 `heal_spring` 解锁可上阵；`holy_barrier` 显示「通关第 1 章解锁」；其余 7 格显示「购买」。
- **锁图**：8 个未解锁格图标压灰 + 格中心独立锁图；点锁图位置正常弹购买框（射线穿透）；买成功后该格锁图消失、图标恢复彩色。
- 三态：未解锁格点出购买框（不切换上阵）；已解锁格点上阵/下阵；满 2 个提示先取消。
- 购买框：标题按品质色（白阶白、橙阶橙），价格行货币图标正确，确认键余额不足置灰。
- 余额不足：toast「还差 X 金币/钻石」，不扣、不解锁（fail closed）。
- 买成功：扣对货币 → 该技转「上阵」态并置顶 → 存档重进还在。
- 排序：已解锁在前，同品质按获得先后，未解锁在后按品质。
- 全程无玩家名 / 职业名（与引导改版约束一致）。

---

## 11. 待确认项（不猜，等拍板）

1. ~~锁图标~~ **已定（2026-12-13 主人）**：图标压灰 + 格中心独立锁图，`RuntimeLockSprite.Get()`，见 §3.1 / S2b。
2. **未解锁格角标文案**：`CarryChip` 显示「未解锁」灰字，还是完全隐藏？（§3 A 态写「二选一」）
3. **价格数值**：1500/900/100/70/180/260/300 均【待设计验证】，先上线跑，后期只改常量。

> 施工红线：以上 3 项未拍板前，S1–S7 的几何与数值按本 v1 执行；后续调整只改常量 / 文案，不重构结构。
