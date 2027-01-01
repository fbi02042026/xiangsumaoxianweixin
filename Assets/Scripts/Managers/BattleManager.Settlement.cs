using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-10-17 由 BattleManager.cs 纯位移拆出（手法 B，无逻辑改动）
public partial class BattleManager
{
    #region 通关结算
    public void OnStageClear()
    {
        // 兼容旧调用：直接走完整结算选关（无宝箱时）
        Planner?.ClearStageEventState(); // 事件层：清场，避免移速/金币倍率泄漏到下一关
        FinishStageAfterPortalReached();
    }

    void EnsureRewardDirector()
    {
        if (StageClearRewardDirector.Instance != null) return;
        var go = new GameObject("StageClearRewardDirector");
        DontDestroyOnLoad(go);
        go.AddComponent<StageClearRewardDirector>();
    }

    void TryGrantStageQuestGoldIfQuestComplete()
    {
        if (_stageQuestGoldGranted || StageQuestClearGold <= 0) return;
        int goal = GetStageMonsterGoal();
        int defeated = Mathf.Clamp(_defeatedMonsterKills, 0, goal);
        if (defeated >= goal)
            TryGrantStageQuestGold();
    }

    /// <summary>
    /// 【2026-11-15】无限裂隙本层宝箱链已入账的金币（关卡金 + 装备折金）。
    /// 由 StageClearRewardDirector 在续层前写入，SettleEndlessStageClear 合并进
    /// 「获得奖励金币 +N」这一条提示 / 获得弹窗的金币格后清零 —— 只显示总额，不拆条目。
    /// </summary>
    public int EndlessChestChainGold;

    /// <summary>
    /// 「本局获得金币」进账唯一出口（只加不减，抽奖花不到它）：
    /// 任务金 / 宝箱 / 装备折金 / 按关结算金……全部记进 <see cref="BattleRunStats.GoldEarned"/>，
    /// 顶部 HUD 显示的就是它，死亡 / 撤离 / 通关经 <see cref="PersistBattleGold"/> 按增量写回城镇
    /// —— 顶部看到多少，落袋就是多少。
    /// 【2026-10-18 主人拍板「顶部的是玩家本局获得的金币」】不再进 <c>currentGold</c>：
    /// 那是抽奖币池（启动金 / 通关补贴 / 抽中金币，见 <see cref="AddRunGold"/>），带不出本局。
    /// </summary>
    public void GrantRunGold(long amount)
    {
        if (amount <= 0) return;
        RunStats.GoldEarned += amount;
        BattleUI.Instance?.UpdateGold(RunEarnedGold);
    }

    // 【2026-11-09 主人拍板「金币按文案设定来发 + 资源条累计与总额一致」】
    /// <summary>
    /// 金币本逐怪分摊唯一发放口（OnMonsterDead 调）：每死一只按权重（普通1/精英2/Boss5，
    /// 真源 <see cref="ActivityDungeonDefs"/>）累计占比取整发放，最后一只把零头补齐，
    /// 保证「顶栏金币条累计 = 结果界面总额 = 冒险页详情文案」（GetGoldDungeonClearGold 三档）。
    /// 总权重未就绪（≤0，WavePlanner 没算出来）直接 LogError 拒发——不静默、不发错数。
    /// </summary>
    void GrantGoldDungeonKillGold(Monster m)
    {
        int total = _goldDungeonWeightTotal;
        if (total <= 0)
        {
            Debug.LogError("[BattleManager] 金币本逐怪分摊：总权重未就绪（WavePlanner 未算出），本只金币拒发（不静默）");
            return;
        }
        // Boss 优先、不与精英叠加（Boss 波可能同时带精英标记，与 MonsterDeath 佣兵币同口径）
        int weight = m != null && m.IsBossUnit ? ActivityDungeonDefs.GoldWeightBoss
                   : m != null && m.IsEliteWave ? ActivityDungeonDefs.GoldWeightElite
                   : ActivityDungeonDefs.GoldWeightNormal;
        _goldDungeonWeightSoFar += weight;
        int clearGold = GameConfig.GetGoldDungeonClearGold(CurrentChapter, BattleDifficulty);
        int cumTarget = Mathf.RoundToInt(clearGold * (float)_goldDungeonWeightSoFar / total);
        int grant = cumTarget - _goldDungeonGoldPaid;
        if (grant <= 0) return;   // 取整抖动（个别怪占 0），零头留给后面的怪 / 最后一只补齐
        _goldDungeonGoldPaid += grant;
        GrantRunGold(grant);      // 「本局获得金币」唯一出口：进 GoldEarned + 顶栏金币条
        if (m != null)
        {
            DamageTextSystem.Instance?.SpawnGoldText(m.transform.position, grant);
            // 【2027-01-01】金币本逐怪金币补地面掉落演出（发奖口径不变，只补表现）；
            // 【2027-01-02 主人「不要满屏掉那个金币 偶尔掉就行」】改为偶尔掉（精英 / Boss 必出），见 TrySpawnGoldDungeonDropFx
            TrySpawnGoldDungeonDropFx(m, grant);
        }
    }

    void TryGrantStageQuestGold()
    {
        if (_stageQuestGoldGranted || StageQuestClearGold <= 0) return;
        int grant = Mathf.RoundToInt(StageQuestClearGold * GoldGainMul);
        if (grant <= 0) return;
        _stageQuestGoldGranted = true;
        GrantRunGold(grant);   // 2026-10-19 主人拍板：现在没有任务功能，「获得任务奖励」toast 不弹（钱照进「本局获得金币」账）
        // #region agent log
        DebugAgentLog.Log("H9", "BattleManager.TryGrantStageQuestGold", "quest_gold_granted",
            $"{{\"grant\":{grant},\"currentGold\":{currentGold}}}");
        // #endregion
    }

    /// <summary>清怪后：宝箱 → 掉落 → 三选一 → chuansongmen</summary>
    void StartStageClearRewardSequence()
    {
        if (_rewardSequenceStarted || _stageCleared) return;
        if (CountAliveMonsters() > 0) return;
        // 【2026-12-16 杀怪掉落 / 12-29 修穿透】末只怪（最常见就是 Boss / 精英）的掉落还在走生效链时先等它收尾：
        // 否则下一帧就进通关链 → EndRunAndReturnToTown 清装备并回城，Boss 必掉装备直接被吞，
        // 或换装确认窗盖在战斗结果上。等待协程超时兜底，不会卡死（见 CoWaitDropsThenStageClear）。
        // 12-29 修：旧写法把 !_stageClearWaitingDrops 放在等待分支里，等待启动后的下一帧
        // Update/看门狗再调本方法就穿透进结算 → 弹结果界面、CloseIfOpen 作废替换窗、装备永久丢失。
        if (_stageClearWaitingDrops) return;
        // 【2027-01-02 主人拍板「都掉完了按照以前的规则替换或者出战斗结果」】道具掉落（金币 / 材料 / 卷轴）没进掉落队列，
        // 也要等它们演完再进通关链——否则末只怪只掉道具、不掉装备时，结果界面立刻弹出把还在飞的道具抹掉。
        if (_dropPumpRunning || _pendingDrops.Count > 0 || (!_dropFxWaitTimedOut && EquipGroundDropFx.AliveCount > 0))
        {
            StartCoroutine(CoWaitDropsThenStageClear());
            return;
        }
        // 【2026-10-31 主人报「竞技场打完怎么出现宝箱和传送门，这个不是都取消了吗，直接出战斗结果」】
        // 竞技场（单场挑战）没有通关奖励链：不走宝箱/三选一/传送门/剧情，清场即直接进统一结算门
        // （与正式关 v4.1 同一口径，见 BeginRewardSequence 的 IsFormalMainRun 分支）。
        // 顺带把这条链上的关卡掉落（GrantStageGrowDrops）/主线线索页（GrantStageClues）/抽奖币
        // （BeginRewardSequence）一并挡在门外——竞技场产出只有积分 + 金币 WinGold，全在
        // SettleArenaVictoryCells / ApplyBattleOutcome 里发。
        if (IsArena)
        {
            _rewardSequenceStarted = true;
            // 【2026-11-14 主人拍板「不收走 只是不能抽就行了」】与正式关清场同一口径：就地锁抽、按钮留着。
            // 原 Hide() 会把常显抽卡面板整组收走，打完这一场按钮就凭空消失。
            BattleEntryDraftPanel.LockDrawKeepVisible();
            Debug.Log("[BattleManager] 竞技场清场：跳过宝箱/传送门，直接进战斗结果");
            FinishStageAfterPortalReached();
            return;
        }
        // 执照考核（2026-12-11 主人拍板「执照改为挑战考官考出来」）：单场考官战，产出只有定稿表
        //（钻/金币/卷/武器/佣兵，全在 SettleLicenceExam 发）——常规掉落链（stage_drop 徽记/碎片）、
        // 宝箱/三选一/传送门/剧情一律跳过，与竞技场同口径；清场直接进战斗结果。
        if (IsLicenceExam)
        {
            _rewardSequenceStarted = true;
            BattleEntryDraftPanel.LockDrawKeepVisible();
            Debug.Log("[BattleManager] 执照考核清场：跳过宝箱/掉落/传送门，直接进战斗结果（奖励走 SettleLicenceExam）");
            FinishStageAfterPortalReached();
            return;
        }
        // 🔴【2026-10-29 实时抽改版】通关链开始 → 收常显抽卡按钮（Hide 幂等；普通关无剧情路径
        // 原来没有任何 Hide 调用，按钮会一直亮到宝箱/三选一阶段误导玩家；TryLiveDraw 侧守卫同帧拦截）。
        // 【2026-11-14 主人拍板「不收走 只是不能抽就行了」】改为就地锁抽、按钮保持显示：
        // 四按钮统一置灰（_drawLocked 单一出口）、面板不动显隐与高度；DraftRoot 临时抬到战斗结果界面之上，
        // 避免全屏 Dim 压暗按钮、以及点按钮被 Dim 抢成「跳过结算」。剧情入口仍走 Hide（防卡死口径不变）。
        BattleEntryDraftPanel.LockDrawKeepVisible();
        Planner?.GrantStageEventRewards(); // 事件层：发放精英小队累计的强化石
        TryGrantStageQuestGold();
        GrantStageClues();
        GrantStageGrowDrops();
        if (ShouldPlayChapter1Ending())
        {
            _rewardSequenceStarted = true;
            StartCoroutine(CoChapter1EndingThenRewards());
            return;
        }
        // 【2026-10-31】支线岛：Boss 倒下后先播一句收尾，再走奖励链（岛一次性，不重播）
        if (IsSideIsland)
        {
            _rewardSequenceStarted = true;
            StartCoroutine(CoIslandStoryThenRewards());
            return;
        }
        if (ShouldPlayChapterStory())
        {
            _rewardSequenceStarted = true;
            StartCoroutine(CoChapterStoryThenRewards());
            return;
        }
        BeginRewardSequence();
    }

    /// <summary>叙事 V2.0：按关卡进度发放冒险日志线索页（幂等，重复发放无副作用）。</summary>
    void GrantStageClues()
    {
        if (currentStage == null) return;
        // 【2026-11-08 不留隐患】主线线索页只属于主线正式关（Mode=Normal）。
        // 原写法只挡支线岛 + 难度，靠「OnStageCleared 各 case 带 stageIndex>=1 门槛」巧合没漏；
        // 但 OnEliteFirstKill(chapter) 没有门槛（StoryClue.cs:231），徽记本(ch2)/卷轴·礼物本(ch6)/
        // 羁绊本(ch7) 单场 Elite 通关会白送 C04/C15/C19。改按模式身份单一出口，不靠关型巧合。
        if (!IsFormalMainRun) return;
        // 【2026-11-05 难度隔离·必修】困难/噩梦局不发主线线索页：该局的 currentChapter 只是「打哪篇」的玩法参数，
        // 不是普通主线进度。线索页属于普通主线内容，难度局一律不写（唯一出口见 NormalOnlyContentAllowed）。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return;
        int idx = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : 0;
        StoryClue.OnStageCleared(CurrentChapter, idx);
        if (currentStage.type == StageType.Elite)
            StoryClue.OnEliteFirstKill(CurrentChapter);
    }

    /// <summary>
    /// 2026-09-18：关卡掉落徽记（stage_drop.csv，见 StageDropTable / MercGrowInventory）。
    /// 大 Boss（章末关 10）且「该章该难度首次通关」额外给 §7.4 的保底（+2 徽记）；
    /// 【2026-12-27 修保底】关 5 小 Boss 不吃保底（只算普通 Boss 掉落），普通难度首通判 chapterClearCounts == 0。
    /// 第 1 章整章只掉金币、经验：表里无第 1 章徽记行、卷轴改第 2 章起（见下方），天赋石在 MonsterDeath 按章关停。
    /// 【2026-11-05】首通口径按难度独立：困难/噩梦读该难度自己的 <see cref="SaveData.HasClearedChapterAtDiff"/>。
    /// </summary>
    void GrantStageGrowDrops()
    {
        if (currentStage == null) return;
        // —— 徽记副本（2026-10-23 拍板「活动副本一拆二」）：通关只发随机职业徽记，走自己的发放链 ——
        // 顺序口径：徽记副本发徽记 → 卷轴副本发卷轴 → 金币本禁掉落 → 正常主线掉落，各写一行不合并。
        if (IsBadgeDungeon)
        {
            MercGrowInventory.GrantBadgeDungeonDrops(BattleDifficulty);   // 返回 0（存档未就绪）时函数内已不弹 Toast
            return;
        }
        // —— 卷轴副本（2026-10-24 主人拍板「第三章通关开启 · 每周五 · 15体力 · 2次」）：
        //    通关只发招募卷轴（按难度：普通3-5普通/困难3-5普通+0-1高级/噩梦1-3高级），走自己的发放链；
        //    不给金币/碎片/道具/装备 ——
        if (IsScrollDungeon)
        {
            MercGrowInventory.GrantScrollDungeonDrops(BattleDifficulty);
            return;
        }
        // —— 礼物副本（2026-10-26 主人拍板「掉落礼物的活动副本周六开启」）：
        //    通关只发好感礼物（难度越高掉越多），走自己的发放链；
        //    不给金币/碎片/道具/装备 ——
        if (IsGiftDungeon)
        {
            MercGrowInventory.GrantGiftDungeonDrops(BattleDifficulty);
            return;
        }
        // —— 金币本禁掉落（2026-10-23 拍板「金币本只掉金币」）：stage_drop 徽记/碎片/道具/Boss 卷轴
        //    全在同一方法里，一个 early return 全禁；金币走 GetGoldDungeonClearGold 固定金币，与此无关 ——
        if (IsGoldDungeon) return;
        // —— 支线岛（2026-10-23 合并方案）：不发 stage_drop 徽记/碎片/卷轴 ——
        //    岛产出 = 固定金币 + 天赋石（岛结算链 SideIslandBattleMode.SettleIslandRewards）
        //    + 装备（宝箱链 DropsEquipment=true），三路各走各的
        if (IsSideIsland) return;
        // —— 羁绊副本（2026-10-27）：专属单人关，不发任何掉落（钻石 + 永久属性乘区在 SettleStageClear 内发）——
        if (IsBondDungeon) return;
        string stageType = currentStage.type == StageType.Boss ? "Boss"
                         : currentStage.type == StageType.Elite ? "Elite" : "Normal";
        // 【2026-12-27 修保底】「本章首次通关 +2 徽记」只在**大 Boss（章末关 10，BossKindOfStage==2）**且该章该难度
        // 此前没通关过时给：
        // · 旧写法只判 currentStage.type == Boss → 关 5 小 Boss 也是 Boss，会误吃一次保底；
        // · 普通难度旧判 `clearCount <= 1` 在 GrantStageGrowDrops 早于 OnStageComplete 的时序下
        //   （进本前计数：首通 0 / 第二遍 1）会把第二次通关也算首通 → 改严格 `== 0`（只有第 1 次整章通关给）。
        // 困难/噩梦仍读该难度自己的 <see cref="SaveData.HasClearedChapterAtDiff"/>（同一时序下首通为 false → 给）。
        bool isChapterFinalBoss = currentStage.type == StageType.Boss
                                  && ActProgressionDefs.BossKindOfStage(currentStage.stageIndex) == 2;
        bool firstClear;
        if (!isChapterFinalBoss)
        {
            firstClear = false;
        }
        else if (BattleDifficulty > 0)
        {
            var diffData = SaveSystem.Instance?.Data;
            firstClear = diffData == null || !diffData.HasClearedChapterAtDiff(CurrentChapter, BattleDifficulty);
        }
        else
        {
            firstClear = ChapterManager.Instance == null
                        || ChapterManager.Instance.GetChapterClearCount(CurrentChapter) == 0;
        }
        // 2026-09-26 主人拍板：按本关物理/魔法击杀占比推导主导类型，透传给掉落分池（平局=不限制）。
        string dropBias = null;
        if (_magicKills > _physicalKills) dropBias = "magic";
        else if (_physicalKills > _magicKills) dropBias = "physical";
        int got = MercGrowInventory.GrantStageDrops(CurrentChapter, stageType, firstClear, dropBias);
        if (got > 0)
            GlobalToastUI.Show("获得养成掉落 ×" + got, true);   // 2026-10-06 主人拍板：物品/掉落获得，force 弹出

        // —— Boss 掉落招募卷轴（2026-10-17 主人拍板；2026-12-27 起单一真源＝stage_drop_rule.csv 的 Boss 行）——
        // 概率 / 数量全查表（第 1 章无行 → 不掉；第 2 章起普通 10% / 高级 2%），改表即生效，不再写死章节门槛。
        if (currentStage.type == StageType.Boss)
        {
            var data = SaveSystem.Instance?.Data;
            var commonRule = StageDropRuleTable.Find(CurrentChapter, "Boss", StageDropRuleTable.DropKind.ScrollCommon);
            var advRule = StageDropRuleTable.Find(CurrentChapter, "Boss", StageDropRuleTable.DropKind.ScrollLegendary);
            bool rollCommon = commonRule != null && commonRule.rate > 0f;
            bool rollAdv = advRule != null && advRule.rate > 0f;
            if (data != null && (rollCommon || rollAdv))
            {
                string scrollMsg = null;
                if (rollCommon && Random.value < commonRule.rate)
                {
                    int n = StageDropRuleTable.RollCount(commonRule);
                    if (n > 0)
                    {
                        data.mercScrollCommon += n;
                        scrollMsg = "普通卷轴×" + n;
                    }
                }
                if (rollAdv && Random.value < advRule.rate)
                {
                    int n = StageDropRuleTable.RollCount(advRule);
                    if (n > 0)
                    {
                        data.mercScrollLegendary += n;
                        scrollMsg = scrollMsg == null ? "高级招募卷轴×" + n : scrollMsg + "、高级招募卷轴×" + n;
                    }
                }
                if (scrollMsg != null)
                {
                    GlobalToastUI.Show("Boss 掉落 " + scrollMsg, true);
                    SaveSystem.Instance?.Save();
                }
            }
        }
    }

    void BeginRewardSequence()
    {
        if (_rewardSequenceStarted || _stageCleared) return;
        _rewardSequenceStarted = true;
        isInBattle = false;
        UnitsCanAct = false;

        FocusMarkSystem.Ensure()?.ResetForBattle();
        BattleUI.Instance?.EnsureBattleControls();
        BattleUI.Instance?.EnsureRunSkillSlotsRepaired();
        // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
        // BattleJoystick.Instance?.SetVisible(false);

        if (currentStage == null)
        {
            Debug.LogError("[BattleManager] 结算时 currentStage 为空");
            FinishStageAfterPortalReached();
            return;
        }

        // 2026-09-29：通关发抽奖币（与金币奖励完全分开，只用于下关进关抽奖）
        // 2026-10-05：发不发由**模式**说了算（IBattleMode.GrantsRunCoins）。
        //   金币本打完就结算回城、币随局清零，再发一笔就是条「+100 然后归零」的假收益 → 不发。
        if (Mode == null)
            Debug.LogError("[BattleManager] BeginRewardSequence：Mode 为空，无法判断本模式发不发抽奖币（本次未发）");
        else if (Mode.GrantsRunCoins)
            // 【2026-10-22 主人拍板：通关补贴停发，抽奖币只来自击杀（10/25/50）+ 启动金】
            // 主线正式关不再发通关补贴；GrantStageCoins 函数体保留不删（下线≠删除）。
            // 启动金（RunDraftDirector.OnRunStart）不动。
            // 【2026-11-15 主人口径「每次给200抽奖币但是不能抽感觉很别扭」「没有抽奖卷的事」】
            // 裂隙停发通关补贴抽奖币：改成每层固定 3 次免费抽（唯一出口 EndlessFreeDrawsForRun），
            // 不再出现「通关奖励：抽奖币 +200」却没额度可花的假收益。其余模式原样保留。
            // 【2026-12-16 主人拍板「局内取消抽奖、去掉抽奖币这个单位」】总开关关闭时通关补贴一律不发
            //（目前 GrantsRunCoins 为真的只有正式主线 / 无限裂隙，上面已排除；这里再兜一道防以后新增模式漏网）。
            if (SlotMachineDefs.RUN_DRAFT_ENABLED && !IsFormalMainRun && !IsEndlessRift)
                SlotMachineSystem.GrantStageCoins(currentStage.type);

        // 2026-10-05 主人拍板「局外在结算界面才发」：这里**不再**即时加金币、不再飘字。
        // 只把本关额度记进待发池，等结算（PersistBattleGold → GrantPendingStageGold）一次性发。
        // 口径不变：打完一章拿满，中途撤离 / 阵亡只拿已通关那几关的部分（结算侧就是这个算法）。
        // 【2026-11-09 主人拍板「金币按文案设定来发」】金币本金币改走逐怪分摊
        //（OnMonsterDead → GrantGoldDungeonKillGold，总额 = GetGoldDungeonClearGold 文案三档），
        // 关卡固定金那笔对金币本跳过，防双发；其余模式口径一字不动。
        // 【2026-11-10 修·活动副本不发主线关卡金】上面只挡了金币本，徽记/卷轴/礼物/羁绊本照样领
        // StageGoldDefs.CurrentStageGold() → PersistBattleGold 进 GoldEarned → 结果界面显示「金币 ×N」，
        // 看起来像打徽记本只给金币（徽记其实只在 GrantStageGrowDrops 里走 Toast，不进奖励格）。
        // 活动副本产出各自有发放链（金币本走逐怪分摊），一律不吃主线关卡金。
        int stageGold = IsActivityDungeon ? 0 : StageGoldDefs.CurrentStageGold();
        // 【2026-11-21】右列 R_STGOLD「结算金币」：通关关卡金 ×(1 + 加成%)，三职业通用。
        // 与 R_GOLD「敛财」（局内击杀掉币）维度错开——这里只放大局外结算的关卡金。
        // kind=Custom 按 id 直读等级；数值真源 = talent_right.csv 的 R_STGOLD optValues（10/20/30 百分点）。
        {
            var sgNode = TalentDefs.GetRightNodeById("R_STGOLD");
            var sgData = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            if (sgNode != null && sgData != null && sgData.talents != null
                && sgData.talents.TryGetValue("R_STGOLD", out int sgLv) && sgLv > 0)
                stageGold = Mathf.RoundToInt(stageGold * (1f + Mathf.Clamp01(sgNode.EffectValue(sgLv, 0) / 100f)));
        }
        if (stageGold > 0 && !IsSideIsland && !IsArena)   // 支线岛不发主线关卡金——岛金=goldReward，走岛结算链；
                                                          // 竞技场（2026-10-30 拍板）打赢不发金币，按关结算金一并停发
            _runStageGoldPending += stageGold;
        _runStagesCleared++; // 撤离补偿计数：本局已通关关数（2026-10-17）

        bool isBoss = currentStage.type == StageType.Boss;
        if (isBoss)
            BattleUI.Instance?.UpdateStageProgress(currentStage.stageIndex, atEndFlag: true);
        else
            // 【2026-10-21 主人拍板】进度条改按当前关波次推进：本关已清完全部波 → 满进度
            //（Boss 关保留原 atEndFlag:true，marker 停最右旗子，语义兼容）
            BattleUI.Instance?.UpdateWaveProgress(_waves != null ? _waves.Count : 0, _waves != null ? _waves.Count : 0);

        int bonusStar = 0;
        int equipCount = GameConfig.EQUIP_CHOOSE_COUNT;
        int ch = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        HiddenLevelSystem.AddStageClearExp(ch);
        // 【2026-10-25 矫正后口径】玩家等级 = 存档永久账（SaveData.playerLevel/playerExp），
        // 经验 = 完成关卡才给一次，白名单（主线 Normal/支线 SideIsland/终章 Finale）在 LevelSystem.StageFeedsExp 内部把关；
        // 升级反馈走 LevelUpPopup（挂起到回冒险界面才弹）。
        // 结算「获得经验 +N」直接取本次发放返回值（唯一出口），不重算公式。
        RunStats.ExpGained = LevelSystem.AddStageClearExp(ch);
        int bonusGold = 0;
        // 支线岛（2026-10-23 合并方案）不发关卡任务金——岛产出走自己的结算链，宝箱演出只呈现装备与折金
        if (!_stageQuestGoldGranted && !IsSideIsland)
        {
            bonusGold = StageQuestClearGold > 0
                ? StageQuestClearGold
                : BattleQuestConfig.GetClearGold(ch, currentStage.type, BattleDifficulty);
            bonusGold = Mathf.RoundToInt(bonusGold * GoldGainMul);
        }

        // 问「这个模式掉不掉装备」，不再问「是不是金币本」——
        // 以后「武器副本」这类活动就算走活动入口，只要声明 DropsEquipment = true 就会掉装。
        // 【2026-11-14 主人拍板「boss层不给金币」】裂隙 BOSS 层不再 +1 件装备折金（折金=金币），
        // 装备维持 3 件三选一；bonusStar=2 品质加成保留。非裂隙模式不消费宝箱链（2206 早退），只影响裂隙。
        if (!DropsEquipment)
            equipCount = 0;
        else if (isBoss)
        {
            bonusStar = 2;
            if (!IsEndlessRift) equipCount += 1;
        }
        else if (currentStage.type == StageType.Elite)
            bonusStar = 1;

        // 【2026-12-16 主人拍板「关末三选一不保留」】正式主线关末装备三选一关停（T5）：
        // 装备产出全部改为击杀掉落（EquipDropDefs + BattleManager.EquipDrop），结算不再另发装备，
        // 避免与击杀掉落双份。裂隙（层结算宝箱三选一）/ 引导（无结算）保持原样不动。
        if (IsFormalMainRun)
            equipCount = 0;

        // 多出的奖励件直接折金，三选一只展示 3 张
        int blacksmithLevel = TownSystem.Instance != null ? TownSystem.Instance.GetBuildingLevel(BuildingType.Blacksmith) : 1;
        List<EquipInstance> rewards = (DropsEquipment && ConfigManager.Instance != null)
            // 【2026-11-22 主人拍板「降数值 / 第一章不要有高过里程武器的」】唯一开启点：关卡结算掉落三选一。
            // 抽奖（DraftPool）/ 引导宝箱 / 裂隙宝箱 / 局内商店都走同一出口但不传此参数，产出零影响。
            ? ConfigManager.Instance.GetRandomEquipInstances(equipCount, blacksmithLevel, bonusStar, currentStage.type, GameConfig.RIFT_DROP_ATTR_BONUS, false, ch, difficulty: BattleDifficulty, capToMilestone: true)
            : new List<EquipInstance>();

        if (rewards != null && rewards.Count > 3)
        {
            for (int i = 3; i < rewards.Count; i++)
                bonusGold += GameConfig.EquipScrapGold(rewards[i].rarity, rewards[i].star);
            rewards.RemoveRange(3, rewards.Count - 3);
        }

        // 【2026-11-14 主人拍板「boss层不给金币」】裂隙 BOSS 层金币一律不发：宝箱关卡金与装备折金全归零，
        // BOSS 层产出只剩 钻石 + 天赋石 + 招募卷（抽奖卷）+ 装备三选一（见 SettleEndlessStageClear）。
        if (IsEndlessRift && isBoss)
            bonusGold = 0;

        EnsureRewardDirector();
        // 【2026-10-22 主人拍板】正式关（主线）去宝箱：宝箱演出链（StageClearRewardDirector.Begin →
        // 开箱/飞金币/折金 → 开门）对主线正式关停用，代码保留不删（下线≠删除）。
        // 直接开传送门 → 保留「传送门 → FinishStageAfterPortalReached」全链：PersistBattleGold（金币写回）、
        // ChapterManager.OnStageComplete（章节推进/首通记录）都挂在链上，进传送门后由
        // SettleNormalStageClear 弹结算（双钮：下一关/返回）。
        // 金币本 / 无限裂隙自己的结算链不动：照旧走宝箱 → 传送门 → 各自 SettleStageClear。
        //
        // 【2026-10-22 主人拍板 v4.1】再进一步：去传送门。末波清完**不开传送门**，直接调
        // FinishStageAfterPortalReached()。该函数的账务链完整可复用（已逐行确认，无门直调安全）：
        //   ResetPortalGateState（无门时 _portalGate=null、_portalParty 空 → 循环/Close 全空转，安全）
        //   → TickFallenMercsStagePassed（阵亡佣兵养血）→ Planner.NotifyStageResult（压力阀）
        //   → PersistBattleGold（金币写回）→ ChapterManager.OnStageComplete（章节推进）
        //   → Analytics.StageEnd → Mode.SettleStageClear
        //   （原 AdventureLogFragments 碎片投放已于 2026-11-13 随整套玩法下线移除）
        //   → SettleNormalStageClear 弹双钮结算（下一关/返回）。
        //   _tutorialPortalPending 分支不适用正式关：该标志只在引导局 BeginTutorialPortalExit
        //   （BattleManager.Death.cs 引导链）置位，正式关恒 false，不会误入引导撤离分支。
        //   无「走入门」演出前置可卡：进门行走检测 TickPortalWalkIn 只在 _portalActive=true 时跑，
        //   不开门 → _portalActive=false → 不触发、不卡、不空指针。
        // OpenClearPortalDirect / 宝箱链 / 传送门行走链全部保留退役不删（下线≠删除）。
        //
        // 【2026-10-31 主人拍板「只有无限裂隙是宝箱，其他战斗都是直接出战斗结果」】口径从「正式关」放宽到
        // **所有模式**：金币本/徽记本/卷轴本/礼物本/羁绊本/支线岛/终章/竞技场/正式关一律不走宝箱链，
        // 清场直接进统一结算门（宝箱 → 传送门 → 进门 的演出全部跳过）。只有无限裂隙保留宝箱
        //（它每层都有宝箱三选一 + 层间续战，是玩法的一部分）。
        if (!IsEndlessRift)
        {
            Debug.Log($"[BattleManager] 去宝箱去传送门（2026-10-31 全模式口径）：直接进通关结算 mode={Mode?.Id}");
            // 【2026-10-31 主人报「战斗胜利后没有获得奖励」】宝箱链是 Boss 钻的唯一发放点，跳过它就得在这里补。
            // 通关金（bonusGold）按主人拍板「没有任务通关金这个」不再补；装备「不给装备，奖励按数据走」也不发。
            GrantStageClearDiamondWithoutChest();
            FinishStageAfterPortalReached();
            return;
        }
        StageClearRewardDirector.Instance.Begin(rewards, bonusGold, currentStage.type);
        Debug.Log($"[BattleManager] 开始宝箱结算 type={currentStage.type} bonusGold={bonusGold} equips={rewards?.Count ?? 0}");
    }

    /// <summary>
    /// 竞技场胜利结算（2026-10-30「真战斗」）：ApplyBattleOutcome(won:true)（换位+积分+战力估计+5%；
    /// 金币 WinGold +200 已在 ApplyBattleOutcome 走 ResourceWallet 入账【2026-10-30 16:45 拍板恢复】）
    /// → 组装追加奖励格：积分格（icon=Resources/UI/Art/对战/积分，label=「+N」）+
    /// 金币格（icon=CommonIconSprites/icon_gold，label=「+200」），与积分格并列。
    /// 缺图 LogError 不静默（奖励格留灰块可见）。失败路不走这里（死亡链负责，toast 现状不动）。
    /// </summary>
    List<SettlementRewardCell> SettleArenaVictoryCells()
    {
        var data = SaveSystem.Instance?.Data;
        ArenaRules.ApplyBattleOutcome(data, ArenaChallengeRowIdx, true, out int pts, out _);
        var icon = Resources.Load<Sprite>("UI/Art/对战/积分");
        if (icon == null)
            Debug.LogError("[Arena] 积分图标缺失：Resources/UI/Art/对战/积分（积分格将留灰块，不静默不造图）");
        var goldIcon = CommonIconSprites.Load("icon_gold");
        if (goldIcon == null)
            Debug.LogError("[Arena] 金币图标缺失：CommonIconSprites/icon_gold（金币格将留灰块，不静默不造图）");
        return new List<SettlementRewardCell>
        {
            new SettlementRewardCell { label = "+" + pts, count = 1, icon = icon },
            new SettlementRewardCell { label = "+" + ArenaRules.WinGold, count = 1, icon = goldIcon },
        };
    }

    /// <summary>
    /// 主线冒险的通关结算：普通关/章末 Boss 都不再二次弹「战斗结算」
    ///（【2026-10-27 主人拍板】战斗结束 = 「战斗结果」界面，已在统一门播过；战斗结算只留给
    /// 不播战斗结果的模式：无限裂隙/终章。引导撤离 2026-10-28 主人拍板也改播战斗结果界面。）金币本这类模式有自己的结算，不进这里。
    /// </summary>
    public void SettleNormalStageClear()
    {
        // 【2026-11-05 主人拍板】章节战（普通/困难/噩梦，含章末 Boss）结束一律自动回冒险页，
        // 并带上本局难度：回城后冒险页是新建实例，由 ShowPage 按该难度真源落位（失败/撤离见 Death.cs 同口径）。
        // 本方法只被 NormalBattleMode.SettleStageClear 调用（BattleModes.cs:61），即章节战专属，不影响其它模式。
        TownHubController.PendingOpenAdventure = true;
        AdventureUI.PendingOpenAdventureDifficulty = BattleDifficulty;

        // 【2026-12-20 史莱姆农场诱饵经营】每回战斗结算后掉落一支该章诱饵（主线章节战唯一结算出口，
        // 掷点见 FarmBaitDefs.RollForChapter；背包满暂存 pending 不丢）。
        // 【2026-12-27 口径·单一真源】是否投诱饵查 stage_drop_rule.csv 的 FarmBait 行（第 1 章无行 → 不投）。
        {
            int farmChapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
            if (StageDropRuleTable.Has(farmChapter, "*", StageDropRuleTable.DropKind.FarmBait))
                FarmBaitDrop.RollAndGrant(farmChapter);
        }

        // 【2026-12-27 洗练石前移】关卡洗练石掉落已前移到 FinishStageAfterPortalReached（通关瞬间入账）：
        // ① 获得奖励记录（RecordStageRewardNoticeIfFirstClear）要含洗练石差值，必须已入账；
        // ② 原此处 save:false 依赖后续 Save，前移后直接 save:true 落盘。本处不再重复掷点/发放。

        // 【2026-12-27 主人拍板】功能解锁「一次体验」试用包：本关刚解锁的功能自动发一份一次量的包
        // （洗炼=洗练石+金币 / 招募=金币 / 农场=诱饵，真源 FeatureTrialDefs）。幂等（位记存档），
        // 老档在其他入口已补发过的不重复。静默入账，不弹任何提示（主人口径：开启后自动给，不单独发消息）。
        {
            if (FeatureTrialDefs.TryGrantAll() > 0) SaveSystem.Instance?.Save();
        }

        bool isBoss = currentStage != null && currentStage.type == StageType.Boss;
        // 【2026-10-31 B2 落地】B2 后每座大关都以 Boss 收尾，只有「整篇打完」才算章末：
        // 章末分支（开冒险页 + 好评引导）改为看存档里该篇是否已通关，不再只看这一关是不是 Boss。
        // 【2026-11-05 两套集合拆分】章末判定用「真通关」（整篇小关全清），不能用已解锁集合——
        // 历史误标（只通 4 座大关却标已通关）会让大关 Boss 一打完就误报章末。
        // 【2026-11-05 难度隔离】困难/噩梦必须判该难度自己的真通关，绝不读普通 clearedStages
        //（否则困难重打已通篇时，第一个大关 Boss 打完就被误判「整篇通关」→ 提前开下一章）。
        bool chapterDone = SaveSystem.Instance?.Data != null
                           && (BattleDifficulty > 0
                               ? SaveSystem.Instance.Data.HasTrulyClearedChapterAtDiff(CurrentChapter, BattleDifficulty)
                               : SaveSystem.Instance.Data.HasTrulyClearedChapter(CurrentChapter));
        if (isBoss && chapterDone)
        {
            // 章节解锁（MarkChapterCleared）已在 ChapterManager 关卡落账时完成，
            // 回城后世界地图传送门 / 冒险页第二章即开放。
            // 【2026-10-24 主人拍板「只要打完就清」】章末【下一关】也 = 本局到此为止（覆盖 10-22 双钮口径）：
            // 构筑/局内金币/局内装备/佣兵全清（EndRunAndReturnToTown）+ 回城后冒险页自动打开，
            // 下一章由玩家再点「开始冒险」—— 走完整开局链（重发启动金 + 重新抽构筑）。
            // 不能再像旧口径那样带着构筑 StartChapter + GoChapterGate 直进：那条路走 LoadStage 不重跑
            // 开局链，清了构筑这边抽奖/技能就全废了。下一章可用性以存档解锁章数为准。
            // 【2026-10-27 主人拍板「战斗结束应该出现战斗结果那个界面，只有无限裂隙才出现战斗结算」】
            // 战斗结果已在 FinishStageAfterPortalReached 统一门播过（UsesBattleResultScreen=true 的模式一次到位），
            // 这里不再二次弹「战斗结算」——直接收尾回城。原双钮（下一关/返回）行为本就都 = 回城，
            // 差别只在开不开冒险页，统一保留开冒险页（10-24「只要打完就清」口径不变，下一章由冒险页进）。
            // 【2026-11-05】PendingOpenAdventure / 难度已在方法开头统一置好，这里不再重复。
            EndRunAndReturnToTown();
            return;
        }

        // 【2026-10-11 主人拍板 · 三】普通关通关**不再弹「本局结算面板」**。
        // 主人原话：「怎么打完一关就结算了，我跟你说的打完一关进传送门，然后弹老虎机怎么没有了」。
        // （历史归因注释保留如上）
        //
        // 【2026-10-24 主人拍板「只要打完就清」】（覆盖 10-22「打一关回一次续局」口径）：
        // 普通关打完 = **本局到此为止**，构筑/局内金币池/局内装备/雇佣佣兵全部清掉，
        // 回城后下次进本重新发启动金、重新抽构筑（主人原话「1-1 打完把 1-1 里构筑的都清出，
        // 1-2 进去重新抽奖打」）；关卡进度不丢 —— 进本起始关由存档通关进度决定
        // （下一关接着打，见 BattleManager.StartNewRunInternal 的进度起始关逻辑）。
        // 收尾唯一出口 = EndRunAndReturnToTown（ReturnToTownKeepRun 已删，不再留第二出口）。
        // 【2026-10-24 主人拍板】胜利结果界面已上移到 FinishStageAfterPortalReached 统一门
        // （所有适用模式一次到位：正式关含 Boss / 支线岛 / 活动副本；无限裂隙不播），这里直接回冒险页。
        EndRunAndReturnToTown();
    }

    /// <summary>
    /// 【2026-10-22 新增】主线小关**首次**通关 → 往 AdventureRewardNotice 记一条本关实际掉落
    /// （玩家回到城镇打开冒险页时自动弹「获得奖励」，AdventureUI.ShowPage 消费）。
    /// 金币本 / 无限裂隙 / 引导局不进队列（各有自己的结算链）。
    /// </summary>
    void RecordStageRewardNoticeIfFirstClear()
    {
        if (Mode == null || Mode.Id != BattleModeId.Normal) return;
        // 【2026-11-05 难度隔离】「获得奖励」通知是普通主线进度的展示队列（key = "篇_小节"，与普通
        // clearedStages 同键空间）。困难/噩梦不往这里塞：难度局本来就不写普通 clearedStages，
        // 若仍按普通 key 判首通，每次打难度关都会被当成「首通」重复弹同一关的奖励通知。
        if (BattleDifficulty > 0) return;
        if (currentStage == null || ChapterManager.Instance == null) return;
        var data = SaveSystem.Instance?.Data;
        // 【2026-10-31 B2 落地】key 用「篇内小关下标」（currentGrand × 5 + 大关内小关），
        // 不能再直接用 stageIndex（0~4）——否则第二座大关的 1-1 会撞第一座大关的 key。
        int sub0 = ChapterManager.Instance.CurrentSubIndex0;
        string key = ChapterManager.Instance.currentChapter + "_" + sub0;
        bool firstClear = data?.clearedStages == null || !data.clearedStages.Contains(key);
        if (!firstClear) return;

        var notice = new AdventureRewardNotice.StageClear
        {
            chapter = ChapterManager.Instance.currentChapter,
            stageIndex = sub0,
            gold = (RunStats != null ? RunStats.GoldEarned : 0) - _stageGoldEarnedAtStart,
            talent = (RunStats != null ? RunStats.TalentGained : 0) - _stageTalentAtStart,
            mats = (RunStats != null ? RunStats.DecomposeMatDelta : 0) - _stageMatsAtStart,
            // 【2026-12-27】本关获得的洗练石（通关掉落 + 拆解掉落，RunStats 差值同源）→ 获得奖励弹窗显示
            enchantStones = (RunStats != null ? RunStats.EnchantStoneGained : 0) - _stageEnchantAtStart,
        };
        if (RunStats != null && RunStats.EquipGains != null)
            for (int i = _stageEquipCountAtStart; i < RunStats.EquipGains.Count; i++)
                if (RunStats.EquipGains[i] != null)
                    notice.equips.Add(RunStats.EquipGains[i]);
        AdventureRewardNotice.Push(notice);
    }

    /// <summary>
    /// 无限裂隙每层通关结算（由 EndlessBattleMode.SettleStageClear 调，2026-10-17 主人拍板）：
    ///   · 宝箱金币每层都发（可重复小额）；
    ///   · 首通奖励（金币+天赋石）只在该层是本次首通时发，BOSS 层 ×3；
    ///   · 2026-10-19 主人拍板：不再弹「撤离结算 / 继续深入」双选 —— 每层打完都是
    ///     「宝箱 → 传送门 → 自动进下一层」，离开只认两条路：死了，或右上角设置里主动撤离。
    ///   · 2026-11-02 晚主人拍板：**保存点层（每 10 层）**走「获得弹窗 → 出生点已保存 → 继续下一层」
    ///     这条链，其余层保持一条 toast（每层都弹窗会把节奏打断）。两条路共用同一份奖励收集代码。
    /// </summary>
    public void SettleEndlessStageClear()
    {
        int stage = Mathf.Max(1, EndlessRiftStage);
        bool isElite = GameConfig.IsEndlessEliteStage(stage);

        // 【2026-11-25】日常「裂隙探底」计数：每层通关 +1（本方法是裂隙每层通关的唯一结算出口）。
        SaveSystem.Instance?.Data?.CountRiftClear();

        // —— 首通 / 复刷奖励分流（2026-11-02 主人拍板）——
        // firstEver = **生涯**首次打通这层（bestStage 判定）；重置进度后重打旧层 → false → 只发 30% 金币。
        // ⚠ 不能用 MarkCleared 的返回值：那个看的是「本轮进度」，重置后会重新变 true（等于又发一次全额）。
        bool firstEver = EndlessRiftRules.NoteBestStage(stage);
        EndlessRiftRules.MarkCleared(stage);   // 本轮进度照常推进（记录点/起始层靠它）
        // 【2026-11-14 主人拍板「一次进本死亡再出来算一次」】次数已在进本（TryConsumeEnter）扣完，
        // 这里恒续层；ConsumeStageClear 只保留作链路与回退闸门。
        bool canContinue = EndlessRiftRules.ConsumeStageClear();

        // 【2026-12-01 改版：每层都存】savedHere 只标记 10 层里程碑（金光 + 通关提示），不再是「存不存」的闸门；
        // 精英层（5 的倍数非 10，2026-11-14 固定排布）只当节奏爆点。条件用 IsEndlessSaveStage，不是 isBoss。
        // 先存再播提示：提示说「已保存」就必须真的已经写盘。
        bool savedHere = GameConfig.IsEndlessSaveStage(stage);
        EndlessRiftCheckpoint.Save(stage);   // 2026-12-01 改版：每层都存，savedHere 只标记 10 层里程碑

        // ===== 本层奖励收集（唯一真源）=====
        // 【2026-11-02 晚·主人原话】「每10层 的宝箱奖励获得弹获得弹窗 并把奖励都放到战斗背包里
        //   然后再弹出生点已保存」→ 保存点层用 entries 走获得弹窗，其余层用 lines 走一条 toast。
        //   【2026-11-14 主人拍板「每隔5关有大奖励」】精英层（5/15/25…）也走获得弹窗（只一层弹窗，
        //   不金光、不弹「出生点已保存」），强化大奖励档的仪式感；普通层维持一条 toast。
        //   两份都从这里同一处填，数值不会出现两套口径。
        //   顺带修掉老问题：GlobalToastUI.Play 会 StopCoroutine 上一条 → 同一帧多条只剩最后一条，
        //   所以非保存点层仍然必须**攒成一条**播。
        // ⚠ 金币先全部累加、最后统一出一格：宝箱金币和首通金币同一层都会发，
        //   弹窗里出现两个「金币」格玩家会以为是重复发。
        var entries = new List<RewardPopupUI.Entry>();
        var lines = new List<string> { $"第 {stage} 层通关" };
        // 【2026-11-15】宝箱链（关卡金 + 装备折金）已入账，合并进本层总金币，只出一条提示。
        int totalGold = EndlessChestChainGold;
        EndlessChestChainGold = 0;
        float decadeMul = GameConfig.EndlessGoldDecadeMul(stage);
        int totalTalent = 0;
        int gotScrollCount = 0;
        int gotAdvancedCount = 0;

        // ① 宝箱金币：每层都发（可重复小额）——表驱动（endless_reward.csv chestGold 列），
        //    BOSS 行配 0 = 不发（2026-11-14 主人拍板「boss层不给金币」）
        int chestGold = Mathf.RoundToInt(GameConfig.EndlessChestGold(stage) * GoldGainMul * decadeMul);
        if (chestGold > 0)
        {
            GrantRunGold(chestGold);
            totalGold += chestGold;
        }

        // ② 每 10 层（BOSS 存档层）固定宝箱发招募卷。【2026-11-15 主人口径「招募卷不要动 那是奖励
        //    招募卷越往后越高级 每10层掉2个 50层以后再加1个高级的」】普通卷恒 2 个，
        //    50 层起额外 1 个高级（传奇）卷；两笔都走同一出口 GrantEndlessScroll。
        //    【2026-11-02 晚】奖励都放战斗背包，回城/死亡由 MoveItemsToTownBag 折回存档计数字段
        //    （mercScrollCommon / mercScrollLegendary），两套账对齐；背包满则此处直接折进存档，绝不吞。
        if (stage % GameConfig.ENDLESS_CHEST_SCROLL_INTERVAL == 0)
        {
            var bag = BattleBagSystem.Instance;
            gotScrollCount = GrantEndlessScroll("item_scroll_merc_common", GameConfig.EndlessBossScrollCount(stage), bag);
            gotAdvancedCount = GrantEndlessScroll("item_scroll_merc_legendary", GameConfig.EndlessBossAdvancedScrollCount(stage), bag);
            if (gotScrollCount > 0) lines.Add($"固定宝箱：普通招募卷 ×{gotScrollCount}（已放入背包）");
            if (gotAdvancedCount > 0) lines.Add($"固定宝箱：高级招募卷 ×{gotAdvancedCount}（已放入背包）");
        }

        // ②′ 精英层（5/15/25…）加发职业徽记 ——【2026-11-14 主人拍板轮换制】
        //    「每隔10层换一个职业打一次给5个 轮换一遍后变成中级 最后是高级
        //      顺序是剑盾 弓手 法师 牧师 重武 狂战」
        //    → 每层 5 张、职业按 GameConfig.EndlessEliteBadge 轮换表（不再随机），
        //      6 个精英层轮完一遍升档：普通（5~55 层）→ 稀有（65~115 层）→ 传奇（125 层起封顶）。
        //    与徽记副本同仓同出口 MercGrowInventory.Add（跨局资源即时入账）；
        //    天赋石不进精英档（归 10 层档，见 GameConfig.EndlessRewardTalentMul）。
        if (isElite)
        {
            GameConfig.EndlessEliteBadge(stage, out string jobKey, out string badgeTier);
            int badgeN = GameConfig.EndlessEliteBadgeCount(stage);
            MercGrowInventory.Add(MercGrowInventory.BadgeId(jobKey, badgeTier), badgeN);
            SaveSystem.Instance?.Save();
            var badgeRarity = badgeTier == "传奇" ? MercRosterDefs.MercRarity.Legendary
                            : badgeTier == "稀有" ? MercRosterDefs.MercRarity.Rare
                            : MercRosterDefs.MercRarity.Common;
            var badgeIcon = MercGrowSprites.LoadJobBadge(jobKey, badgeRarity);
            if (badgeIcon != null)
                entries.Add(new RewardPopupUI.Entry(badgeIcon, $"{jobKey}徽记（{badgeTier}）×{badgeN}"));
            lines.Add($"{jobKey}徽记（{badgeTier}）×{badgeN}");
        }

        // ③ 首通 / 复刷奖励 —— 金币两档（2026-11-14 主人拍板）：普通 ×1 / 精英 ×2 / **BOSS 层不给金币**（0）；
        //    天赋石只归 10 层档（精英层 0 倍，见 EndlessRewardTalentMul）
        if (firstEver)
        {
            int mul = GameConfig.EndlessRewardMul(stage);
            int gold = Mathf.RoundToInt(GameConfig.EndlessFirstClearGold(stage) * mul * GoldGainMul * decadeMul);
            int talent = GameConfig.EndlessFirstClearTalent(stage) * GameConfig.EndlessRewardTalentMul(stage);
            if (gold > 0)
            {
                GrantRunGold(gold);
                totalGold += gold;
            }
            if (talent > 0)
            {
                ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, talent, save: false, notify: true);
                totalTalent += talent;
            }
            // 【2026-11-02 晚·主人拍板「都可以」】打破生涯纪录 → 回城后裂隙页亮「◆ 新纪录！」
            //（进本即清账，静态标记不落盘——角标是情绪反馈不是数据）
            EndlessRiftRules.NewRecordPendingShow = true;
            // 【2026-11-15】金币不拆条目，统一在末尾只出一条「获得奖励金币 +N」；
            // 这里只留非金币的特殊奖励描述（供获得弹窗的兜底路径使用）。
            if (talent > 0) lines.Add($"天赋石 +{talent}");
            SaveSystem.Instance?.Save();
        }
        else
        {
            // 复刷（生涯已通过）：发首通金币 × 表倍率（endless_reward.csv repeatMul 列：普通/精英 0.3、
            // BOSS 层 0 = 复刷同样不给金币），**天赋石不发**、首通金币倍率也不吃。
            // 主人原话「奖励是不是可以多少给点」—— 给反馈但不给第二条成长曲线。
            int gold = Mathf.RoundToInt(
                GameConfig.EndlessFirstClearGold(stage) * GameConfig.EndlessRepeatGoldMul(stage) * GoldGainMul * decadeMul);
            if (gold > 0)
            {
                GrantRunGold(gold);
                totalGold += gold;
            }
        }

        // ④ 获得弹窗的条目（顺序：金币 → 卷轴 → 徽记 → 天赋石）
        if (totalGold > 0)
            entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_gold"), $"金币 ×{totalGold}"));
        if (gotScrollCount > 0)
            entries.Add(new RewardPopupUI.Entry(ItemDefs.LoadIcon("item_scroll_merc_common"), $"普通招募卷 ×{gotScrollCount}"));
        if (gotAdvancedCount > 0)
            entries.Add(new RewardPopupUI.Entry(ItemDefs.LoadIcon("item_scroll_merc_legendary"), $"高级招募卷 ×{gotAdvancedCount}"));
        if (totalTalent > 0)
            entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_talent_stone"), $"天赋石 ×{totalTalent}"));

        // ===== 收尾：保存点层走弹窗链（金光 + 出生点已保存），精英层只弹获得弹窗，其余层走 toast =====
        // 【2026-11-14 主人拍板「每隔5关有大奖励」】精英层（5/15/25…）也走获得弹窗强化大奖励仪式感：
        // 不金光、不弹「出生点已保存」，点确定关掉直接续层。
        if (savedHere || isElite)
        {
            if (savedHere)
            {
                // 【2026-11-02 晚·主人拍板「都可以」】保存点里程碑金光：获得弹窗底下全屏亮一下（0.7s），
                // 强化「每 10 层存一次档」的节奏感。金光不挡点击、低于获得弹窗，弹窗弹出时正好是亮峰。
                StartCoroutine(CoCheckpointFlash());

                // 主人原话「每10层 的宝箱奖励获得弹获得弹窗 … 然后再弹出生点已保存」
                // → 顺序严格：① 获得弹窗（点确定关掉）② 出生点已保存（点继续）③ 续层。
                // 弹窗链全靠关窗回调往下走；RewardPopupUI / ShowNotice 在面板建不出来时都会兜底放行，
                // 不会把「继续下一层」卡死。
                int nextStage = stage + 1;
                System.Action afterChest = () =>
                {
                    StaminaConfirmPopup.ShowNotice(
                        title: "出生点已保存",
                        body: $"已记录第 {stage} 层\n下次进入无限裂隙可从第 {nextStage} 层继续"
                            + (canContinue ? "" : "\n今日挑战次数已用完"),
                        okLabel: canContinue ? "继续深入" : "返回城镇",
                        onClose: () => { if (canContinue) AdvanceEndlessRiftStage(); else TriggerEvacuation(); });
                };
                if (entries.Count > 0)
                    RewardPopupUI.Show(entries, afterChest);
                else
                    afterChest();   // 极端情况（宝箱金币为 0 且非首通）：直接弹保存点提示
            }
            else
            {
                // 精英层：获得弹窗关掉直接续层（不插「出生点已保存」那一拍）
                System.Action afterElite = () =>
                {
                    if (canContinue) AdvanceEndlessRiftStage();
                    else TriggerEvacuation();
                };
                if (entries.Count > 0)
                    RewardPopupUI.Show(entries, afterElite);
                else
                {
                    if (!canContinue) lines.Add("今日挑战次数已用完，返回城镇");
                    GlobalToastUI.Show(string.Join("\n", lines), true);
                    if (canContinue) AdvanceEndlessRiftStage();
                    else TriggerEvacuation();
                }
            }
            return;
        }

        // 【2026-11-15 主人口径】每层打通只播一条「获得奖励金币 +N」，
        // 不拆成宝箱金币 / 首通金币 / 复刷金币 / 装备折金。
        GlobalToastUI.Show($"获得奖励金币 +{totalGold}"
            + (canContinue ? "" : "\n今日挑战次数已用完，返回城镇"), true);

        // —— 直接续层（2026-10-19：BOSS 层也自动进下一层，无双选）——
        // 次数用尽 → 按撤离结算收局回城，不再续层
        if (canContinue) AdvanceEndlessRiftStage();
        else TriggerEvacuation();
    }

    /// <summary>
    /// 裂隙每 10 层宝箱招募卷的发放出口（普通卷 / 高级卷共用，避免两套入账）。
    /// 优先进战斗背包；背包满或系统未就绪时按道具 id 折进对应存档计数字段，奖励绝不吞。
    /// </summary>
    int GrantEndlessScroll(string defId, int count, BattleBagSystem bag)
    {
        if (count <= 0) return 0;
        bool toBag = bag != null && bag.TryAddItemStack(defId, count, out _, notify: false);
        if (!toBag)
        {
            var data = SaveSystem.Instance?.Data;
            if (data != null)
            {
                if (defId == "item_scroll_merc_legendary") data.mercScrollLegendary += count;
                else data.mercScrollCommon += count;
                SaveSystem.Instance?.Save();
            }
            Debug.LogWarning("[BattleManager] 裂隙宝箱卷轴没放进战斗背包（背包满/系统未就绪），已折进存档计数");
        }
        return count;
    }
    #endregion
}
