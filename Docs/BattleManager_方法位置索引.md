# BattleManager 方法位置索引（2026-11-30）

> **用法**：查方法请按**方法名**搜本表，不要信旧文档里的 `:行号`。

> 2026-11-30 原 `BattleManager.Settlement.cs`（3439 行）按职责纯位移拆为 6 个 partial，
> 逻辑零改动，但所有旧行号失效。此表是唯一权威落点。

> 行号会随后续改动漂移，**方法名与文件名是稳定锚点**。


## 文件分工

| 文件 | 职责 |
|---|---|
| `BattleManager.Settlement.cs` | 通关结算发奖 / 奖励序列 / Arena·普通·裂隙结算 |
| `BattleManager.StageStory.cs` | 章末结局 / 章节故事 / 支线岛 / 战前剧情 |
| `BattleManager.StageShop.cs` | 关卡商店（停用态，代码保留） |
| `BattleManager.DraftPanel.cs` | 进关抽奖面板 / 等继续辅助 / 引导底框 |
| `BattleManager.DraftLive.cs` | 战斗内实时抽奖 / 直抽 / 开奖卡 / 波间抽奖 / 免费老虎机 |
| `BattleManager.StagePortal.cs` | 传送门进门链 / 检查点 / 续层 / 关卡推进 / 金币池 |

## 方法落点（63 个）

| 方法 | 文件 | 行号 |
|---|---|---|
| `OnStageClear()` | `BattleManager.Settlement.cs` | 10 |
| `EnsureRewardDirector()` | `BattleManager.Settlement.cs` | 17 |
| `TryGrantStageQuestGoldIfQuestComplete()` | `BattleManager.Settlement.cs` | 25 |
| `GrantRunGold()` | `BattleManager.Settlement.cs` | 49 |
| `GrantGoldDungeonKillGold()` | `BattleManager.Settlement.cs` | 63 |
| `TryGrantStageQuestGold()` | `BattleManager.Settlement.cs` | 86 |
| `StartStageClearRewardSequence()` | `BattleManager.Settlement.cs` | 100 |
| `GrantStageClues()` | `BattleManager.Settlement.cs` | 153 |
| `GrantStageGrowDrops()` | `BattleManager.Settlement.cs` | 176 |
| `BeginRewardSequence()` | `BattleManager.Settlement.cs` | 267 |
| `SettleArenaVictoryCells()` | `BattleManager.Settlement.cs` | 435 |
| `SettleNormalStageClear()` | `BattleManager.Settlement.cs` | 457 |
| `RecordStageRewardNoticeIfFirstClear()` | `BattleManager.Settlement.cs` | 517 |
| `SettleEndlessStageClear()` | `BattleManager.Settlement.cs` | 558 |
| `GrantEndlessScroll()` | `BattleManager.Settlement.cs` | 761 |
| `ShouldPlayChapter1Ending()` | `BattleManager.StageStory.cs` | 10 |
| `CoChapter1EndingThenRewards()` | `BattleManager.StageStory.cs` | 43 |
| `ShouldPlayChapterStory()` | `BattleManager.StageStory.cs` | 89 |
| `CoChapterStoryThenRewards()` | `BattleManager.StageStory.cs` | 137 |
| `CoIslandStoryThenRewards()` | `BattleManager.StageStory.cs` | 187 |
| `ShouldPlayPreBattleStory()` | `BattleManager.StageStory.cs` | 231 |
| `CoPreBattleStoryThenFirstWave()` | `BattleManager.StageStory.cs` | 264 |
| `CoStageShop()` | `BattleManager.StageShop.cs` | 23 |
| `BuildStageShopItems()` | `BattleManager.StageShop.cs` | 42 |
| `RollStageShopEquips()` | `BattleManager.StageShop.cs` | 83 |
| `ResolveStageShopEquipIcon()` | `BattleManager.StageShop.cs` | 126 |
| `RewardTip()` | `BattleManager.DraftPanel.cs` | 49 |
| `WaitForContinue()` | `BattleManager.DraftPanel.cs` | 59 |
| `CoStageEntryDraft()` | `BattleManager.DraftPanel.cs` | 123 |
| `CanAffordDraw()` | `BattleManager.DraftLive.cs` | 16 |
| `SpendBattleGold()` | `BattleManager.DraftLive.cs` | 27 |
| `TryLiveDraw()` | `BattleManager.DraftLive.cs` | 66 |
| `CoLiveDraw()` | `BattleManager.DraftLive.cs` | 158 |
| `EnterLiveStartPhase()` | `BattleManager.DraftLive.cs` | 191 |
| `OnLiveStartFight()` | `BattleManager.DraftLive.cs` | 200 |
| `DoStartFight()` | `BattleManager.DraftLive.cs` | 210 |
| `AddRunGold()` | `BattleManager.DraftLive.cs` | 243 |
| `CoInstantPick()` | `BattleManager.DraftLive.cs` | 266 |
| `ShowDrawPrizeCard()` | `BattleManager.DraftLive.cs` | 476 |
| `SkillRarityTier()` | `BattleManager.DraftLive.cs` | 540 |
| `EquipRarityTier()` | `BattleManager.DraftLive.cs` | 551 |
| `CoMidBattleDraft()` | `BattleManager.DraftLive.cs` | 581 |
| `CoJackpot()` | `BattleManager.DraftLive.cs` | 745 |
| `CoPickFromCategory()` | `BattleManager.DraftLive.cs` | 770 |
| `GrantStageClearDiamondWithoutChest()` | `BattleManager.StagePortal.cs` | 21 |
| `OpenClearPortalDirect()` | `BattleManager.StagePortal.cs` | 43 |
| `NotifyChuanSongMenOpened()` | `BattleManager.StagePortal.cs` | 60 |
| `TickPortalWalkIn()` | `BattleManager.StagePortal.cs` | 101 |
| `ResetPortalGateState()` | `BattleManager.StagePortal.cs` | 157 |
| `FinishStageAfterPortalReached()` | `BattleManager.StagePortal.cs` | 181 |
| `CoCheckpointFlash()` | `BattleManager.StagePortal.cs` | 324 |
| `AdvanceEndlessRiftStage()` | `BattleManager.StagePortal.cs` | 357 |
| `GoChapterGate()` | `BattleManager.StagePortal.cs` | 392 |
| `CoChapterGateLoading()` | `BattleManager.StagePortal.cs` | 429 |
| `EndRunLoadout()` | `BattleManager.StagePortal.cs` | 454 |
| `HasChapterNextStageForSettlement()` | `BattleManager.StagePortal.cs` | 478 |
| `TrySpendStaminaForNextStage()` | `BattleManager.StagePortal.cs` | 507 |
| `ContinueToNextStageInPlace()` | `BattleManager.StagePortal.cs` | 556 |
| `EndRunAndReturnToTown()` | `BattleManager.StagePortal.cs` | 695 |
| `GrantPendingStageGold()` | `BattleManager.StagePortal.cs` | 727 |
| `RestoreRunGoldPool()` | `BattleManager.StagePortal.cs` | 742 |
| `ClearPoolGoldBeforeStageStart()` | `BattleManager.StagePortal.cs` | 759 |
| `PersistBattleGold()` | `BattleManager.StagePortal.cs` | 784 |

## 字段 / 常量落点

| 成员 | 文件 | 行号 |
|---|---|---|
| `EndlessChestChainGold` | `BattleManager.Settlement.cs` | 39 |
| `StageShopEquipPrice` | `BattleManager.StageShop.cs` | 15 |
| `AllEquipSlots` | `BattleManager.StageShop.cs` | 17 |
| `_draftHintBubble` | `BattleManager.DraftPanel.cs` | 101 |
| `LIVE_DRAW_CD_SEC` | `BattleManager.DraftLive.cs` | 47 |
| `LiveDrawCdRemaining` | `BattleManager.DraftLive.cs` | 50 |
| `MaxFreeRetry` | `BattleManager.DraftLive.cs` | 853 |
| `ChapterGateLoadingSeconds` | `BattleManager.StagePortal.cs` | 417 |

## 旧文档引用怎么换算

- 看到 `BattleManager.Settlement.cs:NNN` / `Settlement.cs:NNN`：先找该行旁边写的**方法名**，在上表查落点。
- 找不到方法名：说明这条引用本来就是历史快照（很多在拆分前就已漂移），按上下文语义在本表搜关键词。
- 禁止按旧行号做算术换算 —— 原文行号与新文件行号没有固定偏移。

