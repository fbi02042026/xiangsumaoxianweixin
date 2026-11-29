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
            DamageTextSystem.Instance?.SpawnGoldText(m.transform.position, grant);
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
    /// Boss 关且「本章首次通关」额外给 §7.4 的保底（+2 自选徽记）。
    /// 【2026-11-05】首通口径按难度独立：普通读 chapterClearCounts（≤1 防 IncrementChapterClearCount 时序），
    /// 困难/噩梦读该难度自己的 <see cref="SaveData.HasClearedChapterAtDiff"/>，绝不读普通次数。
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
        // 【2026-11-05 难度隔离·建议修】Boss 首通保底按**难度独立**判定：
        // · 普通：沿用 chapterClearCounts（那是普通口径，≤1 防 IncrementChapterClearCount 时序）；
        // · 困难/噩梦：绝不读普通 chapterClearCounts —— 改读该难度自己的真源
        //   HasClearedChapterAtDiff（整篇该难度首次通关才为 false → 首通）。
        //   该难度重复通关时 clearedChapterDiffKeys 已有本条 → 不再给保底。
        bool firstClear;
        if (currentStage.type != StageType.Boss)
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
                        || ChapterManager.Instance.GetChapterClearCount(CurrentChapter) <= 1;
        }
        // 2026-09-26 主人拍板：按本关物理/魔法击杀占比推导主导类型，透传给掉落分池（平局=不限制）。
        string dropBias = null;
        if (_magicKills > _physicalKills) dropBias = "magic";
        else if (_physicalKills > _magicKills) dropBias = "physical";
        int got = MercGrowInventory.GrantStageDrops(CurrentChapter, stageType, firstClear, dropBias);
        if (got > 0)
            GlobalToastUI.Show("获得养成掉落 ×" + got, true);   // 2026-10-06 主人拍板：物品/掉落获得，force 弹出

        // —— Boss 掉落卷轴（2026-10-17 主人拍板）：普通卷轴几率掉，高级招募卷轴几率很低 ——
        if (currentStage.type == StageType.Boss)
        {
            var data = SaveSystem.Instance?.Data;
            if (data != null)
            {
                string scrollMsg = null;
                if (Random.value < GameConfig.BOSS_SCROLL_DROP_RATE)
                {
                    data.mercScrollCommon++;
                    scrollMsg = "普通卷轴×1";
                }
                if (Random.value < GameConfig.BOSS_ADV_SCROLL_DROP_RATE)
                {
                    data.mercScrollLegendary++;
                    scrollMsg = scrollMsg == null ? "高级招募卷轴×1" : scrollMsg + "、高级招募卷轴×1";
                }
                if (scrollMsg != null)
                {
                    GlobalToastUI.Show("Boss 掉落 " + scrollMsg, true);
                    SaveSystem.Instance?.Save();
                }
            }
        }
    }

    bool ShouldPlayChapter1Ending()
    {
        // 【2026-11-08 玩法隔离】只放行主线正式关与引导局（引导局第 1 章结局是设计内，故不能用 !IsFormalMainRun）。
        if (Mode == null || (Mode.Id != BattleModeId.Normal && Mode.Id != BattleModeId.Tutorial)) return false;
        if (IsEndlessRift) return false;   // 无限裂隙不播剧情（2026-10-18 主人拍板）：Boss 记录点层直接发奖励
        // 【2026-11-08 不留隐患】竞技场/活动本（含羁绊本）不接第 1 章结局剧情。
        // 原来靠「副本关都是 Elite、本判定要求 Boss」巧合挡住；不能用 !IsFormalMainRun ——
        // 引导局（Tutorial）是设计内要播第 1 章结局的，只能按副本模式显式挡。
        if (IsArena || IsActivityDungeon) return false;
        // 【2026-11-05 难度隔离·必修】困难/噩梦局不播主线剧情：难度只改变怪物强度与奖励，
        // 不是主线进度。剧情状态（TutorialDone/Chapter1ChoiceDone/endingChoice/PreStorySeen）只允许普通局写。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false;
        // 【2026-11-08 口径统一】与 ShouldPlayChapterStory 的 IsFinale 门对齐：终章两关 act=8+Boss，
        // 原判据靠 Chapter1ChoiceDone / CurrentChapter>1 天然挡住；补显式门不再依赖章号巧合，零行为变化。
        if (IsFinale) return false;
        // 【2026-10-31 修】支线岛 1 的 currentChapter 也是 1 + Boss 关，条件里只看「第 1 章选边做完没」——
        // 一旦哪天派岛早于选边，打岛 1 就会把第 1 章结局整段演出来。支线岛一律不接主线节点。
        if (IsSideIsland) return false;
        if (Rules.SkipChapter1Ending) return false;
        if (!StoryProgress.TutorialDone || StoryProgress.Chapter1ChoiceDone) return false;
        if (CurrentChapter > 1) return false;
        // 【2026-11-26 主人拍板】章节三选一只能在每 10 关剧情出现：关 5 小 Boss 不许提前选掉，
        // 否则第 10 关因 Chapter1ChoiceDone 已为真而不播。节号真源 CurrentSubIndex0。
        var cm = ChapterManager.Instance;
        if (cm == null)
        {
            Debug.LogError("[BattleManager] 第 1 章结局判定取不到 ChapterManager，跳过");
            return false;
        }
        if (ActProgressionDefs.BossKindOfStage(cm.CurrentSubIndex0) != 2) return false;
        return currentStage != null && currentStage.type == StageType.Boss;
    }

    IEnumerator CoChapter1EndingThenRewards()
    {
        bool done = false;
        // 【2026-10-19 防卡死】播剧情前把抽奖面板强制收起（幂等）：协程被中途杀掉时面板会停留展开态，
        // 4 个按钮正好压在剧情文本上把点击全吃掉（timeScale=0 → 全场定格）。三处剧情入口同理。
        BattleEntryDraftPanel.Hide();
        // 【2026-10-19 防卡死】与战前/战后剧情入口同款：剧情启动若有异常，绝不能让本协程死掉——
        // 下面 300 秒保险和 BeginRewardSequence 都在这条协程里，协程一死奖励流程永远不来。
        bool playing = false;
        try
        {
            Chapter1Story.PlayEnding(() => done = true);
            playing = true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 第 1 章结局剧情播放异常，直接放行奖励流程: " + e.Message);
            // 剧情可能已开播（timeScale 已被压 0、对话窗停在半句）：先强制收掉播放态再放行，
            // 否则奖励流程虽然跑了，全场仍定格在 timeScale=0。
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (!playing)
        {
            _rewardSequenceStarted = false;
            BeginRewardSequence();
            yield break;
        }
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 第 1 章结局剧情回调 5 分钟未完成，强制放行奖励流程");
                break;
            }
            yield return null;
        }
        _rewardSequenceStarted = false;
        BeginRewardSequence();
    }

    /// <summary>叙事 V2.0：第 2–8 章 Boss 后的关键对话节点（含第 7 章转折点与第 8 章结局）。</summary>
    bool ShouldPlayChapterStory()
    {
        // 【2026-11-08 玩法隔离·单一出口】主线战后剧情只属于主线正式关（Mode=Normal）。
        // 非主线玩法一律走自己的链（支线岛 IslandStoryBeats / 终章 FinaleBattleMode），下方旧 if 保留为纵深。
        if (!IsFormalMainRun) return false;
        if (IsEndlessRift) return false;   // 无限裂隙不播剧情（2026-10-18 主人拍板）：记录点层只弹「撤离/继续」双选
        // 【2026-11-08 不留隐患】竞技场/活动本（含羁绊本）不接主线战后剧情。
        // 原来只靠「非主线关都是 Elite、本判定要求 Boss」巧合挡住；哪天某副本改 Boss 型就会串 N6/N8，
        // 甚至触发第 7 章不可逆的 endingChoice。按模式身份显式挡（与 ShouldPlayChapter1Ending 同口径）。
        if (IsArena || IsActivityDungeon) return false;
        // 【2026-11-05 难度隔离·必修】难度局不播 ChapterStoryBeats（其中包括第 7 章 N7 三选一）——
        // endingChoice 是不可逆字段，绝不能被困难/噩梦写掉。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false;
        if (IsFinale) return false;        // 终章追查关不播战后章节剧情（2026-10-23）：act=8+Boss 型会误触 N8 重播，关后剧情走 FinaleBattleMode 自己的链
        // 【2026-10-31 修】支线岛的 currentChapter = 岛所属篇（1..8）+ 单 Boss 关，原判据会全部命中：
        // 岛 6 打完会播 N6（沉座/密令）、岛 8 打完会播 N8 结局演出（还会 MarkAchieved 结局）。
        // 支线岛一律走 IslandStoryBeats，不许串到主线节点。
        if (IsSideIsland) return false;
        if (Rules.SkipChapter1Ending) return false;
        if (CurrentChapter < 2) return false;
        if (!StoryProgress.TutorialDone || !StoryProgress.Chapter1ChoiceDone) return false;
        if (currentStage == null || currentStage.type != StageType.Boss) return false;
        // 【2026-11-15】章节节点只在每章最后一座大关的 Boss 节播。
        // 原判据只认 Boss 关型；每座大关末节都是 Boss（ChapterManager.AssignStageTypes），
        // 同章 10 座大关会把 N2~N8 连播 10 次。本判定在 StartStageClearRewardSequence 清怪后执行，
        // OnStageComplete 的 currentGrand++ 要等传送门到达才跑，此处读到的仍是本次大关。
        // 大关号与总数一律走 ChapterManager + ActProgressionDefs 真源，不写死 10；缺真值 LogError 不静默。
        var cm = ChapterManager.Instance;
        if (cm == null)
        {
            Debug.LogError("[BattleManager] 战后章节剧情判定取不到 ChapterManager，跳过本章节点");
            return false;
        }
        int grandTotal = ActProgressionDefs.GrandCountOf(CurrentChapter);
        if (cm.currentGrand < 1 || cm.currentGrand > grandTotal)
        {
            Debug.LogError($"[BattleManager] 战后章节剧情判定大关号越界：chapter={CurrentChapter} grand={cm.currentGrand} total={grandTotal}");
            return false;
        }
        if (cm.currentGrand != grandTotal) return false;
        // 【2026-11-26 主人拍板】GRANDS_PER_ACT=1 时上面的大关门恒真，必须再用节号真源挡住关 5 小 Boss：
        // 三选一只允许每 10 关剧情，尤其第 7 章不可逆选择不能在关 5 被提前消耗。
        if (ActProgressionDefs.BossKindOfStage(cm.CurrentSubIndex0) != 2) return false;
        // 第 7 章的转折点是不可逆的：做过了就不再重播
        if (CurrentChapter == 7 && ChapterStoryBeats.EndingChoiceDone) return false;
        return true;
    }

    IEnumerator CoChapterStoryThenRewards()
    {
        bool done = false;
        // 【2026-10-19 防卡死】播剧情前把抽奖面板强制收起（幂等）：这是第 2 章「剧情被 4 个抽奖按钮
        // 盖住点不动 → 全场定格」的治本补丁之一（层级 1500 是另一条腿）。协程被杀时面板会停留展开态。
        BattleEntryDraftPanel.Hide();
        // 【2026-10-19 防卡死】与战前剧情入口同款：剧情启动若有异常，绝不能让本协程死掉——
        // 下面 300 秒保险和 BeginRewardSequence 都在这条协程里，协程一死奖励流程永远不来，
        // 玩家看到的就是「打死 Boss 出完剧情回到战斗场景，没宝箱没传送门卡死」。
        bool playing = false;
        try
        {
            playing = ChapterStoryBeats.TryPlayPostBoss(CurrentChapter, () => done = true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 战后剧情播放异常，直接放行奖励流程: " + e.Message);
            // 剧情可能已开播（timeScale 已被压 0、对话窗停在半句）：先强制收掉播放态再放行，
            // 否则奖励流程虽然跑了，全场仍定格在 timeScale=0。
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (!playing)
        {
            _rewardSequenceStarted = false;
            BeginRewardSequence();
            yield break;
        }
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 战后剧情回调 5 分钟未完成，强制放行奖励流程");
                break;
            }
            yield return null;
        }
        _rewardSequenceStarted = false;
        BeginRewardSequence();
    }

    /// <summary>
    /// 【2026-10-31】支线岛战后收尾：Boss 倒下 → 你一句 → 奖励链。
    /// 结构与 CoChapterStoryThenRewards 完全一致（同一套防卡死约定），只是剧情源换成 IslandStoryBeats。
    /// 岛是一次性关：不记「看过」，也不判断是否重播（打一次就没了）。
    /// </summary>
    IEnumerator CoIslandStoryThenRewards()
    {
        bool done = false;
        // 与主线同款：播剧情前先收抽奖面板（幂等），否则展开态会盖住对话窗、点击全被吃
        BattleEntryDraftPanel.Hide();
        bool playing = false;
        try
        {
            playing = IslandStoryBeats.TryPlayPostClear(SideIslandId, () => done = true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 支线岛战后剧情播放异常，直接放行奖励流程: " + e.Message);
            // 异常时剧情可能已开播（timeScale 已压 0、对话窗停在半句）：强制收掉播放态再放行
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (!playing)
        {
            _rewardSequenceStarted = false;
            BeginRewardSequence();
            yield break;
        }
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 支线岛战后剧情回调 5 分钟未完成，强制放行奖励流程");
                break;
            }
            yield return null;
        }
        _rewardSequenceStarted = false;
        BeginRewardSequence();
    }

    /// <summary>
    /// 两段式（2026-09-19 定调）：进关后、首波怪物出现前播战前剧情，与战后 TryPlayPostBoss 对称。
    /// 只在每章第一关（currentStageIndex == 0）播；玩家点「跳过」时 StoryDirector 直接走 onDone 放行。
    /// </summary>
    bool ShouldPlayPreBattleStory()
    {
        // 【2026-11-08 玩法隔离·单一出口】主线战前剧情只属于主线正式关（Mode=Normal）。
        // 副本/裂隙/竞技场/支线岛/终章/未登记新玩法一律不播，也不写 MarkPreStorySeen；
        // 下方逐模式旧 if 保留为防御纵深，行为不变。
        if (!IsFormalMainRun) return false;
        if (IsEndlessRift) return false;   // 无限裂隙不播剧情（2026-10-18 主人拍板）：进层直接开抽奖
        if (IsActivityDungeon) return false;   // 活动副本不播主线战前剧情，也不写 MarkPreStorySeen 污染主线进度
        // 【2026-11-08】竞技场场景章由 StartArena 随机 1~8 且 currentStageIndex=0，
        // 不挡会误命中主线战前剧情（随机到 8 就是「永霜雪境」剧透，还会写 MarkPreStorySeen 污染主线进度）。
        // 与无限裂隙 / 活动副本 / 支线岛同属「非主线章节进本归零」口径。
        if (IsArena) return false;
        // 【2026-11-05 难度隔离·必修】难度局不播战前主线剧情 —— 连带 MarkPreStorySeen 也不会被写
        // （标记只在 ShouldPlayPreBattleStory 通过且实际开播后写，见 CoPreBattleStoryThenFirstWave :417）。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false;
        if (IsFinale) return false;        // 终章追查关不播战前章节剧情（2026-10-23）：act=8+首关会误触第 8 章战前剧情重播
        // 【2026-10-31 修】支线岛 currentChapter = 岛所属篇 + stageIndex 0，会误命中主线战前剧情
        // （如刚过第 1 章就派到岛 6，会提前播第 6 章战前「再往下诸神留下的东西就压在底下」→ 剧透）。
        // 支线岛一律走 IslandStoryBeats.TryPlayPreBattle。
        if (IsSideIsland) return false;
        if (Rules.SkipChapter1Ending) return false;
        if (Rules.UseTutorialSplash) return false;   // 新手教学关有自己的引导节奏
        if (Rules.SkipFirstWaveAuto) return false;   // 教程关刷怪归 TutorialDirector
        if (CurrentChapter < 1 || CurrentChapter > 8) return false;
        if (!StoryProgress.TutorialDone || !StoryProgress.Chapter1ChoiceDone) return false;
        // 【2026-10-19 主人拍板】战前剧情看过即不重播：每章播过一次（开播即记）后进关直接开打，
        // 治「每次进都卡剧情、玩不了只能退出重来、体力白扣」。
        if (StoryProgress.PreStorySeen(CurrentChapter)) return false;
        var cm = ChapterManager.Instance;
        if (cm == null || cm.currentStageIndex != 0) return false;
        return true;
    }

    IEnumerator CoPreBattleStoryThenFirstWave()
    {
        bool done = false;
        bool playing = false;
        // 【2026-10-19 防卡死】进关先把本章剧情立绘/背景同步读进缓存（几张图，毫秒级）：
        // 播到一半才首次加载会卡一下；缺图时 StoryPortraits/StoryBackgrounds 自带占位图降级 + 告警，不会黑屏中断。
        // 【2026-10-31】支线岛预热的是岛自己的背景（island01..08）+ 玩家立绘，别去预热主线本章资源。
        if (IsSideIsland) IslandStoryBeats.Warmup(SideIslandId);
        else ChapterStoryBeats.WarmupChapterAssets(CurrentChapter);
        // 【2026-10-19 防卡死】剧情开播前把抽奖面板强制收起（幂等）：Prewarm 失败时面板会停在
        // 预制体展开态（4 个黑金按钮），剧情一播就被盖住、点击全被吃 → 全场定格（第 2 章事故根因）。
        // 【2026-11-11 主人拍板「主线关卡和支线要一开始就出现抽奖按钮」】常显实时抽面板的
        // 开出时点已挪到 BattleStartSequenceCoroutine（Loading 收起后、队伍走进场前，见该文件），
        // 本协程不再二次 BeginLive —— 二次 Begin 会重置抽奖 CD / 引导 /「开始战斗」回调。
        // 剧情窗 order=13000（UiSort.StoryDialogue）高于面板嵌套 Canvas（100），播放时序不变；
        // 裂隙 / 资源副本仍走旧面板（先收，剧情播完再 Begin 展开）；引导局 / 羁绊本无抽奖，照旧收。
        bool liveStartEarly = !IsTutorialRun && !IsBondDungeon && !IsEndlessRift && !IsResourceDungeon;
        if (liveStartEarly)
        {
            // 幂等压制（与 Waves.cs 提前置位同源）：解除唯一由 DoStartFight（点开始战斗）触发。
            _preBattleStoryPlaying = true;
        }
        else BattleEntryDraftPanel.Hide();
        // 剧情播放定义在别处，任何异常都不能把战斗卡在“无首波”状态：捕住异常并直接放行。
        // 【2026-11-11 主人拍板「一进战斗就出现的半透剧情」】会播战前剧情的关，进战斗先闪半透氛围横幅
        // （本章铺垫/吐槽一句，不暂停、免点击、约 3.6s 自动淡出，不挡操作），播完再弹正式战前剧情窗——
        // 让玩家知道这关不一样。支线岛/羁绊副本有自己的开场仪式，不叠横幅；重打关（剧情看过）不播。
        // 【2026-11-15】进关文字横幅已去掉，不再播放。
        try
        {
            if (IsBondDungeon)
            {
                // 【T10】羁绊副本专属开场剧情：不播主线章节剧情、不写 MarkPreStorySeen（玩法隔离口径不变）
                playing = BondDungeonStoryBeats.PlayIntro(BondMercHireId, () => done = true);
            }
            else if (IsSideIsland)
            {
                // 【2026-10-31】支线岛自己的开场：岛名·副标黑幕 + 岛背景 + 独眼字条。
                // 岛是一次性关，不记「看过」，中途退出重进会重播（文案短，可接受）。
                playing = IslandStoryBeats.TryPlayPreBattle(SideIslandId, () => done = true);
            }
            else if (ShouldPlayPreBattleStory())
            {
                playing = ChapterStoryBeats.TryPlayPreBattle(CurrentChapter, () => done = true);
                // 开播即标记「看过」（不是播完）：中途退出也算，之后进关不再重播同一段开场
                if (playing) StoryProgress.MarkPreStorySeen(CurrentChapter);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 战前剧情播放异常，直接放行首波: " + e.Message);
            playing = false;
        }

        if (!playing)
        {
            // 没有剧情：直接进抽奖。抽奖期间保持 _preBattleStoryPlaying=true，
            // 否则 CoFirstWaveHardFallback 会在 2.2s 后硬刷怪，玩家还在选卡就被打。
            //
            // 【2026-10-08 主人拍板】引导局**开局不抽奖** —— 先让玩家用初始武器打完第一波，
            // 清场后由 TutorialDirector 弹第一抽（BattleRoutine 里 1c 那一拍）。
            // 这样「抽到装备换上 → 下一波明显变强」才看得出来；正式关照常进关抽奖。
            _preBattleStoryPlaying = true;
            // 🔴【2026-10-29 主人拍板·实时抽改版】进关抽奖按模式分流：
            // 引导局 = 开局不抽直接开打（拍板不变）；
            // 无限裂隙 = 旧面板照旧（裂隙保持原设定）；
            // 正式关/金币本 = 常显按钮 + 「开始战斗」手动开打（EnterLiveStartPhase 非阻塞，
            // _preBattleStoryPlaying 保持 true 压住硬刷，首波由回调触发）。
            if (IsTutorialRun)
            {
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (IsBondDungeon)
            {
                // 【T8】羁绊副本全程无抽奖：判据 Mode.Id == BondDungeon，不塞回 IsResourceDungeon
                //（与「羁绊本不算活动副本」的口径一致）。不进 CoStageEntryDraft、不进 EnterLiveStartPhase。
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (IsEndlessRift)
            {
                yield return CoStageEntryDraft();
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (IsResourceDungeon)
            {
                // 【2026-11-09 主人拍板「不弹抽奖只有战斗开始前抽」】资源副本（金币/徽记/卷轴/礼物）
                // 走裂隙同款战斗前旧面板，开打后面板收起、战斗中无任何抽奖入口；
                // 不再进 LiveMode 常显实时抽。免费限额（普通共用 5 次 / 定向各 1 次 / 全免费）
                // 见 CoStageEntryDraft 成本段与 SlotMachineSystem 活动限额区。
                yield return CoStageEntryDraft();
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (!liveStartEarly)
            {
                // 【2026-11-11】剧情开播前已提前 BeginLive 的模式不再重复开（二次 Begin 会重置
                // 抽奖 CD / 引导 / 「开始战斗」回调状态）；只有旧面板模式才在这里开。
                EnterLiveStartPhase();
            }
            yield break;
        }

        _preBattleStoryPlaying = true;
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 战前剧情回调 5 分钟未完成，强制放行首波流程");
                break;
            }
            yield return null;
        }
        // 剧情结束（含跳过）后进抽奖，期间继续压住硬刷兜底
        // 🔴【2026-10-29 主人拍板·实时抽改版】分流口径与上方「无剧情」分支一致：
        // 引导局直接开打；裂隙旧面板照旧；正式关/金币本常显按钮 +「开始战斗」（非阻塞，回调触发首波）。
        if (IsTutorialRun)
        {
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (IsBondDungeon)
        {
            // 【T8/T10】开场剧情播完直接刷首波，不弹任何抽奖面板（与上方无剧情分支同口径）
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (IsEndlessRift)
        {
            yield return CoStageEntryDraft();
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (IsResourceDungeon)
        {
            // 【2026-11-09 主人拍板「不弹抽奖只有战斗开始前抽」】资源副本（金币/徽记/卷轴/礼物）
            // 走战斗前旧面板，与上方无剧情分支同口径；不再进 LiveMode 常显实时抽。
            yield return CoStageEntryDraft();
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (!liveStartEarly)
            EnterLiveStartPhase();   // 【2026-11-11】提前开过的不再重复 Begin（同上）
        yield break;
    }

    /// <summary>
    /// 进关抽奖（2026-09-29 第二版）：面板在开战前**常驻**，四个按钮（随机 / 佣兵 / 装备 / 技能）。
    ///
    /// · 点四个按钮之一 = **买**：扣抽奖币，立刻出 1 张结果并生效、弹提示，**不弹三选一**。
    ///   玩家买的是「结果」不是「选择」，所以一秒都不等（抽奖就图个快）。
    /// · 「再来一次」触发 = **送**：免费老虎机走个形式 → 弹该类型的三选一，玩家在这里才做选择。
    /// · 只要抽奖币够就能一直抽；点「开始战斗」或超时才关面板开打。
    ///
    /// 🔴 战斗一开始必须完全隐藏抽奖面板 —— 战斗画面里只留战斗，不留任何抽奖入口。
    /// 这里在循环结束后统一调 <see cref="BattleEntryDraftPanel.Hide"/> 兜底，不管从哪条路退出。
    ///
    /// 引导关（Rules.GuideEntryDraft）开局会圈住「随机抽奖」按钮强制引导一次，抽完收起提示，
    /// 之后按 TutorialDirector 的既有节拍一步一步走。
    /// 由 <see cref="CoPreBattleStoryThenFirstWave"/> 在「剧情播完之后、首波之前」调用。
    /// </summary>

    /// <summary>
    /// 最近一抽「到底获得了什么」的文案（<see cref="CoInstantPick"/> 发奖成功后写入）。
    ///
    /// <para>为什么要单独存一份：<c>CoInstantPick</c> 是协程、拿不到返回值，
    /// 而 <see cref="WaitForContinue"/> 的硬引导文案必须<b>带上这件东西的名字</b> ——
    /// 只弹一句「奖励到手了」玩家根本不知道自己拿到了啥（2026-10-06 主人反馈）。</para>
    /// <para>为什么不能只靠 Toast：Toast 会被硬引导遮罩盖住 / 一闪而过，等于没提示。</para>
    /// </summary>
    string _lastDrawRewardMsg;

    /// <summary>
    /// 【2026-10-06 主人拍板】抽完奖励<b>不许自动继续</b> —— 引导局 / 正式关一律等玩家点「继续」。
    ///
    /// <para>· <paramref name="lockDraw"/> = true：这一拍不能再抽（引导局一次一抽、中途抽一次一抽）。<br/>
    /// · <paramref name="guideText"/> = null：不弹硬引导（正式关玩家自己知道点「继续」）。<br/>
    /// · 面板上跑 <c>BattleEntryDraftPanel.ContinueCountdownSec</c> 秒倒计时，
    ///   归零自动当作玩家点了继续 —— 只做「挂着不动」的兜底，不是第二条流程。</para>
    /// </summary>
    /// <summary>
    /// 「等玩家点继续」那句引导的<b>前半段</b> —— 必须是「这一抽拿到了什么」，
    /// 不能只是「奖励到手了」（2026-10-06 主人反馈）。
    /// <para>拿不到记录说明发奖链路没走到，按铁律 14 打 Error 报出来，不静默糊一句。</para>
    /// </summary>
    string RewardTip()
    {
        if (string.IsNullOrEmpty(_lastDrawRewardMsg))
        {
            Debug.LogError("[BattleManager] 要弹「奖励到手」却没记下获得了什么 —— 玩家看不到奖励内容");
            return "奖励到手了";
        }
        return _lastDrawRewardMsg;
    }

    IEnumerator WaitForContinue(bool lockDraw, string guideText, System.Func<bool> isDone)
    {
        var panel = BattleEntryDraftPanel.Instance;
        if (panel == null) yield break;      // 面板都没了就没得等，直接放玩家走（绝不卡死）

        if (lockDraw) panel.SetDrawLocked(true);
        if (!string.IsNullOrEmpty(guideText))
        {
            // 【2026-10-13 修「引导三拍中途抽，点继续卡死」】
            // 引导局倒计时被冻住、只靠玩家点「继续」推进；若硬遮罩与「继续」按钮存在坐标偏移，
            // 按钮会被暗带盖住、点击被吞 → 永久卡（只能干等 300s 兜底）。
            // 引导局的「继续」引导改用<b>软引导</b>（不挡点击）：手指照常指向「继续」，
            // 但按钮始终可直接点，杜绝卡死。正式关仍走硬遮罩 + 倒计时自动继续（不受影响）。
            if (IsTutorialRun)
                TutorialHintUI.Ensure().Show(guideText, panel.ContinueButtonRect, -1f);
            else
                TutorialHintUI.Ensure().ShowHard(guideText, panel.ContinueButtonRect);
        }
        // 【2026-10-06 主人二次拍板】这里<b>不再起表</b> —— 倒计时早在面板弹出（Begin）那一刻就开走了，
        // 抽奖/结算期间被冻住，到这里只是<b>解冻接着走剩下的秒数</b>。
        // 原写法在这里 StartContinueCountdown() = 抽完又把 30s 补满，玩家看到的正是
        // 「怎么还是抽完才开始计时」。
        //
        // 【2026-10-08 主人拍板】引导局**全程不催**：倒计时保持冻住，玩家想看多久看多久，
        // 只有他自己点「继续」才往下走。正式关照常解冻、接着走剩下的秒数（30s 总预算是正式关的玩法）。
        if (!IsTutorialRun)
            panel.SetCountdownPaused(false);

        // 300s 只是异常兜底（倒计时本身会先归零走 DoContinue）
        // 【2026-10-18】局已收尾（撤离/死亡）→ 当场退场，不再等（面板收起后 choice 永远不会变）
        float guard = 0f;
        while (!isDone() && guard < 300f && !_runClosed)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }
        TutorialHintUI.Instance?.Hide();
    }

    // ===== 关卡商店（2026-10-21 主人需求：临时界面，后续正式化再出美术/预制体）=====
    // 时机 = 每关进关抽奖之前（引导关不弹）。商品：随机武器/装备 3 件。
    // 货币 = 战斗内抽奖币池 currentGold（玩家口中的「抽奖卷」，扣款走 SpendBattleGold 唯一出口）。
    // 【2026-11-13 主人拍板「没有重生护符这个道具了」】原「重生护符 50% 占一格」整段删除；
    // 关卡商店本身仍处于停用态（CoStageShop 调用已注释），若以后重启，只上装备、勿再上架护符。
    const int StageShopEquipPrice = 80;

    static readonly EquipSlotType[] AllEquipSlots =
    {
        EquipSlotType.Head, EquipSlotType.Chest, EquipSlotType.Hands, EquipSlotType.Feet,
        EquipSlotType.Cape, EquipSlotType.MainHand, EquipSlotType.OffHand
    };

    IEnumerator CoStageShop()
    {
        if (IsTutorialRun) yield break;   // 引导关不打扰（与进关抽奖同口径）
        var items = BuildStageShopItems();
        if (items == null || items.Count == 0) yield break;

        bool closed = false;
        StageShopPopupUI.Show(items, (int)currentGold, () => closed = true);   // currentGold 是 long（BattleManager.State.cs:10），币池规模远小于 int 上限，此处显式收窄

        // 防卡死口径与进关抽奖一致：300s 上限；撤离/局收尾（_runClosed）随时放行
        float guard = 0f;
        while (!closed && guard < 300f && !_runClosed)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!closed) StageShopPopupUI.Hide();   // 超时/退场强收（Close 内会触发 closed 回调）
    }

    List<StageShopPopupUI.ShopItem> BuildStageShopItems()
    {
        var list = new List<StageShopPopupUI.ShopItem>();

        // 随机武器/装备 3 件：稀有度保底 ≥ 玩家当前已穿最高一档（「比玩家当前的装备好」）
        int wantCount = 3;
        var equips = RollStageShopEquips(wantCount);
        foreach (var eq in equips)
        {
            var captured = eq;
            list.Add(new StageShopPopupUI.ShopItem
            {
                title = EquipUiText.EquipTitleWithHand(captured) ?? "装备",
                info = "买下立即穿上，替换下来的旧件自动折成强化石。",
                icon = ResolveStageShopEquipIcon(captured),
                price = StageShopEquipPrice,
                rarity = captured.rarity,
                onBuy = () =>
                {
                    var bag = BattleBagSystem.Instance;
                    if (bag == null) return false;
                    if (!SpendBattleGold(StageShopEquipPrice)) return false;
                    if (!bag.TryEquipDirect(captured))
                    {
                        // 穿不上退币，不能白扣
                        currentGold += StageShopEquipPrice;
                        BattleEntryDraftPanel.NotifyPoolGoldChanged(currentGold);
                        UIManager.Instance?.ShowToast("这件穿不上，已退款。");
                        return false;
                    }
                    return true;
                }
            });
        }
        return list;
    }

    /// <summary>
    /// 生成商店装备：多 roll 几件候选，优先稀有度<b>高于玩家当前已穿最高档</b>的，
    /// 部位尽量不重复；凑不齐才放宽同槽补位。
    /// </summary>
    List<EquipInstance> RollStageShopEquips(int count)
    {
        var result = new List<EquipInstance>();
        if (count <= 0) return result;

        Rarity bestWorn = Rarity.Common;
        var bag = BattleBagSystem.Instance;
        if (bag != null)
        {
            for (int i = 0; i < AllEquipSlots.Length; i++)
            {
                var w = bag.GetEquippedInSlot(AllEquipSlots[i]);
                if (w != null && w.rarity > bestWorn) bestWorn = w.rarity;
            }
        }

        PlayerJobId job = PlayerJobDefs.GetSelected();
        int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        var candidates = new List<EquipInstance>();
        for (int i = 0; i < 10 && candidates.Count < count + 4; i++)
        {
            var eq = RiftEquipGenerator.GenerateOne(StageType.Normal, job, chapter: chapter);
            if (eq != null) candidates.Add(eq);
        }

        // 稀有度降序，先挑「比当前好」的、部位不重复的
        candidates.Sort((a, b) => b.rarity.CompareTo(a.rarity));
        var usedSlots = new HashSet<EquipSlotType>();
        foreach (var c in candidates)
        {
            if (result.Count >= count) break;
            if (usedSlots.Contains(c.slotType)) continue;
            usedSlots.Add(c.slotType);
            result.Add(c);
        }
        foreach (var c in candidates)   // 不够就放宽同槽补齐
        {
            if (result.Count >= count) break;
            if (!result.Contains(c)) result.Add(c);
        }
        return result;
    }

    static Sprite ResolveStageShopEquipIcon(EquipInstance eq)
    {
        if (eq == null) return null;
        EquipIcons.Resolve(eq);
        return eq.icon;
    }

    /// <summary>抽奖引导底框（主人给的「像素风空白对话框指针」，Resources/UI/Art/Common/）。
    /// 静态缓存一次，重复 Show 不重复 Load。导入类型不是 Sprite 时回退 Texture2D 建 Sprite
    /// （同 BattleWaveAnnounceUI.SpriteFromTexture 先例），真机不至于空底框。</summary>
    static Sprite _draftHintBubble;

    /// <summary>抽奖引导底框（「像素风空白对话框指针」）。<c>public</c>：LiveMode 战斗内那条
    /// 「币够了没抽」引导（<c>BattleEntryDraftPanel.TickLiveDrawHint</c>）也要用同一张图，
    /// 图片加载仍只在这里一份，不另开第二条加载路径。</summary>
    public static Sprite DraftHintBubble
    {
        get
        {
            if (_draftHintBubble != null) return _draftHintBubble;
            _draftHintBubble = Resources.Load<Sprite>("UI/Art/Common/像素风空白对话框指针");
            if (_draftHintBubble == null)
            {
                var tex = Resources.Load<Texture2D>("UI/Art/Common/像素风空白对话框指针");
                if (tex != null)
                    _draftHintBubble = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f), 100f);
            }
            return _draftHintBubble;
        }
    }

    IEnumerator CoStageEntryDraft()
    {
        // 【2026-10-31 主人拍板「一场战斗只出现一次」】引导是否已弹过的标记走**本协程局部变量**：
        // CoStageEntryDraft 每场战斗只跑一次（裂隙每层各跑一次但免费抽不弹引导），
        // 局部变量天然每场从 false 开始 —— BattleManager 是 DontDestroyOnLoad 常驻单例，
        // 实例字段不会随战斗重置，static 又会跨战斗残留，都不如局部变量干净。
        bool drawHintShown = false;

        // 【2026-10-21 主人拍板：关卡商店暂时注释，等想好再开。】
        // 重新开启时口径已改：**不是每关都弹，是随机出现**（掷概率，概率主人定）——
        // 实现（CoStageShop / BuildStageShopItems / RollStageShopEquips / StageShopPopupUI）都在，取消下面注释即可接入。
        //yield return CoStageShop();

        // ⚠ 启动抽奖币**不在这里补**（2026-10-05 主人拍板：「开始金币是每局的，不是每关的」）。
        // 原来挂在这里 = 每关进关都补一次，成了「每关地板」，通关产出的取舍就失效了。
        // 现在挪到 RunDraftDirector.OnRunStart，只有开新局（resumed=false）那一关才补。

        // 【2026-10-29 主人拍板·裂隙每层三抽】免费额度**每层重置**（每层开始都抽 3 次），
        // 真源仍 = RunDraftDirector.OnRunStart 那次整局清 + 这里每层清。抽奖**价格**不走层
        // —— 按本局已抽数递增（DrawIndex 跨层累计，每抽 +10，见 SlotMachineSystem.DrawPrice）。
        if (IsEndlessRift) SlotMachineSystem.ResetStageFreeDraws();

        // 【2026-11-02 主人拍板·解卡层死锁】记录点装备恢复：技能/佣兵已由 RunLoadout 续局自动带回，
        // 装备在这里补穿（BattleBagSystem 此时必然就绪）。内部有"每次进本只做一次"的闸门，每层调安全。
        if (IsEndlessRift) EndlessRiftCheckpoint.RestoreEquipsOnce();

        var cats = SlotMachineSystem.AvailableCategories();
        if (cats.Count == 0)
        {
            // 2026-09-30：不静默跳过 —— 池子全空就等于面板压根不出现，控制台必须能看到原因
            Debug.LogError("[BattleManager] 抽奖池全空（技能 / 佣兵 / 装备都取不到内容），进关抽奖不弹出");
            yield break;
        }

        // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
        // BattleJoystick.Instance?.SetVisible(false);   // 抽奖期间收起摇杆
        // 【2026-10-10 主人拍板】价跟**本局已抽数**走（2026-10-23 起 40 起、每抽 +10），不再跟关卡走 ——
        // 与 CoMidBattleDraft 同一出口（SlotMachineSystem.DrawPrice），别再写第二套算法。
        // ⚠ 价必须**每轮重算**，见循环内（2026-10-11 修「连抽价格不涨」）。

        // 2026-10-05 主人拍板：金币本开局免费抽 N 次（额度写在模式上）。进关清零，一关一算。
        // ⚠ 这行已于 2026-10-07 上移到 CoStartBattle 的「引导 / 正式」分叉之前（唯一入口，见那里）；
        //    引导关不再进 CoStageEntryDraft，额度仍要清，别在这里再加一次。

        // 引导局：这一拍只抽一次就开打（唯一判定见 OneDrawPerBeat）
        bool onceOnly = OneDrawPerBeat;
        // 引导局这一拍「抽了但没生效」的重试次数（见下方 break 处说明）
        int beatRetry = 0;
        // 引导硬提示只弹一次（重试那一圈不再重复弹遮罩）
        bool guideHintShown = false;

        // 【2026-11-02 主人拍板·裂隙每层三抽】提示每层都弹（每层都送 3 次免费抽）；
        // 定向抽裂隙不开启（面板已隐藏三定向按钮，见 BattleEntryDraftPanel.AddSlot）。
        // 旧字段 _endlessEntryHintShown（每局只提示一次）已随之删除。
        // 【2026-11-02 晚·一键直达】跳层补偿的注入必须在这里（L771 的 ResetStageFreeDraws 每层清零，
        // 注入必须在它后面才不会被清）；提示 toast 也**合并成一条** —— GlobalToastUI 后条顶前条，
        // 同帧弹两条只有最后一条被看见，而且「本层免费抽 N 次」的 N 不含补偿，直达场景下数字是错的。
        int autoDrawLeft = 0;
        int catchUpGranted = 0;
        if (IsEndlessRift)
        {
            catchUpGranted = EndlessRiftRules.TakeCatchUpDraws();
            if (catchUpGranted > 0)
            {
                SlotMachineSystem.GrantBonusFreeDraw(catchUpGranted);
                autoDrawLeft = catchUpGranted;
                Debug.Log($"[BattleManager] 裂隙跳层补偿：本次进本注入 {catchUpGranted} 次免费抽并自动连抽");
            }
        }
        // 额度为 0 时的兜底（2026-11-15 口径每层恒 3 抽，正常不会命中）：直接开打，不空等抽奖面板。
        // 上面已跑过 ResetStageFreeDraws / RestoreEquipsOnce，装备与额度状态不丢。
        if (IsEndlessRift && catchUpGranted <= 0 && SlotMachineSystem.TotalFreeDraws() <= 0)
        {
            BattleEntryDraftPanel.EnterLiveStart(null);
            TutorialHintUI.Instance?.Hide();
            yield break;
        }
        if (IsEndlessRift)
        {
            int freeTotal = SlotMachineSystem.TotalFreeDraws();
            if (freeTotal > 0)
            {
                // 【2026-11-02 晚·主人拍板「都可以」】直达进本的过场加一行激励：
                // 目标层 = 生涯最高出生点 + 1，正是「重返巅峰战场」—— 一条 toast 两行，不互顶。
                GlobalToastUI.Show(catchUpGranted > 0
                    ? $"跳层补偿 {catchUpGranted} 次 + 本层免费抽 {freeTotal} 次\n重返巅峰战场，继续冲刺！"
                    : $"本层免费抽 {freeTotal} 次，抽完开打！", true);
            }
            else if (catchUpGranted > 0)
                GlobalToastUI.Show($"跳层补偿：额外 {catchUpGranted} 次免费抽，正在自动抽取…", true);
        }

        // 【2026-10-29 主人拍板·裂隙每层三抽改版】本层已抽到手的卡数（**只数出货**）：
        // 「再来一次」没出货、抽了但没生效（landed=false）都不占名额，回面板重抽 ——
        // 名额 = 玩家实际拿到的卡数，不跟点击走。抽满 TotalFreeDraws()（=3）收面板开打。
        int layerDraws = 0;

        // 自动抽节奏（每张间隔，给玩家看清卡面的时间）
        const float AutoDrawIntervalSec = 0.22f;
        float autoDrawTimer = 0f;
        // 这一抽是不是跳层补偿的自动抽（决定：摘掉装备方向、跳过「再来一次」）
        bool autoRound = false;

        while (true)
        {
            DraftCategory? picked = null;
            int choice = 0;
            // 【2026-10-11 修】价必须**每轮重算**：每抽一次本局抽数 +1，下一抽贵 10（2026-10-23 拍板；
            // 原 10-10 口径是 +10% 复利，主人原话「每抽一次奖增加下一次抽奖花费的金币 每次+10%」）。
            // 旧写法把 price / focusPrice 算在 while 外面，面板连抽 N 次都还是同一个价 ——
            // 主人反馈「抽了一次奖后 花费没有增长」就是这个。
            int price = SlotMachineSystem.DrawPrice();
            int focusPrice = SlotMachineSystem.DrawFocusPrice();
            // 还有免费额度 → 随机抽 0 币；【2026-10-19 主人拍板】定向不吃免费，面板永远显示原价
            int freeLeft = SlotMachineSystem.FreeDrawsLeft();
            int showPrice = freeLeft > 0 ? 0 : price;
            int showFocus = focusPrice;
            // 2026-09-30 主人改版：抽奖按钮长在战斗 HUD 底部的 BackpackPanel 里
            //（BackpackPanel 收起 600 / 展开 750），不再弹居中面板 SlotOfferUI。
            BattleEntryDraftPanel.Show(showPrice, showFocus, cats, currentGold,
                c => { picked = c; choice = 1; },
                () => choice = 2, freeLeft);

            // 【防卡死兜底】面板构建失败（缺节点 / 缺图）时不会展开 —— 玩家看到的就是
            // 「画面冻住、卡牌没加载出来」，只能退游戏白扣体力（2026-10-18 玩家反馈）。
            // Begin 内 SetExpanded 是同步置位，健康路径当帧就开；3 秒还没开就不再冻场干等 300 秒，
            // 报错 + 提示后直接开战（与 Show 自身「拿不到面板就直接开战」同一口径）。
            float openGuard = 0f;
            while (!BattleEntryDraftPanel.IsLotteryOpen && openGuard < 3f)
            {
                openGuard += Time.unscaledDeltaTime;
                yield return null;
            }
            if (!BattleEntryDraftPanel.IsLotteryOpen)
            {
                Debug.LogError("[BattleManager] 进关抽奖面板 3 秒内没弹出来（构建失败），跳过抽奖直接开战，不再冻场");
                UIManager.Instance?.ShowToast("抽奖面板没加载出来，已跳过这次抽奖");
                break;
            }

            // 同上（CoMidBattleDraft 那份）：引导局不催，面板一弹出就冻住倒计时。
            // 现在引导局已跳过进关抽奖，这行是给「以后引导又走这条路」兜的同一道保险。
            if (IsTutorialRun)
                BattleEntryDraftPanel.Instance?.SetCountdownPaused(true);

            // 引导关：开局先教玩家抽奖，圈住「随机抽奖」按钮
            if (onceOnly && !guideHintShown)
            {
                guideHintShown = true;
                var rect = BattleEntryDraftPanel.Instance != null
                    ? BattleEntryDraftPanel.Instance.NormalButtonRect : null;
                // 【2026-10-08 主人拍板】原文案「先抽一次奖，开局白拿一个强化。」作废 ——
                //   主人原话「引导文字不要说开局白拿一个抽奖」：引导现在也不再从开局白送，
                //   第一抽是**打完第一波才给**的（见 TutorialDirector 1c 那一拍）。
                //   文案只说「抽一次」，不提白拿、不剧透类别。
                TutorialHintUI.Ensure().ShowHard("先抽一次奖，看看能开出什么。", rect);
            }

            // 【2026-10-31 主人拍板「抽奖币够了但是没有抽的话 给一个引导框告诉玩家可以抽」】
            // 触发条件（四个都满足才弹，宁缺勿滥）：
            // ① 非引导局（引导有自己那份 ShowHard 硬引导）；
            // ② 没有免费额度（裂隙每层免费抽已有 toast 提示，不叠加）；
            // ③ 本场战斗一次都没抽过（SlotMachineSystem.DrawIndex == 0）；
            // ④ 余额够随机抽一抽（currentGold >= price）。
            // → 圈住「随机抽奖」按钮弹引导框（Show 非 hard：不遮罩不挡点，玩家照常可直接点「继续」开打）。
            // 【2026-10-31 二次拍板】出现 5 秒后自动消失；点抽奖按钮立刻消失；
            // 一场战斗只出现一次（drawHintShown 局部标记）；底框用主人给的「像素风空白对话框指针」。
            // 【2026-11-09】资源副本抽奖全免费、顶栏无币条，「币够没抽」的币引导不适用，整段排除。
            if (!onceOnly && freeLeft <= 0 && !IsResourceDungeon && SlotMachineSystem.DrawIndex == 0
                && currentGold >= price && !drawHintShown
                && BattleEntryDraftPanel.IsDrawHintStageAllowed()   // 【2026-11-14】前 3 关只弹一次，之后（裂隙等）不再弹
                && !SettingsPopupUI.IsBlockingSoftGuide)   // 设置弹窗开着不弹（2026-11-01 主人）
            {
                drawHintShown = true;
                var coinHintRect = BattleEntryDraftPanel.Instance != null
                    ? BattleEntryDraftPanel.Instance.NormalButtonRect : null;
                var hint = TutorialHintUI.Ensure();
                hint.SetBannerSpriteOnce(DraftHintBubble);   // 一次性：Hide 后还原默认底框
                hint.Show(BattleEntryDraftPanel.DrawHintText(false), coinHintRect, 5f);
                hint.ApplyBattleTalkTextStyle();
                if (hint.IsVisible) BattleEntryDraftPanel.MarkDrawHintShownOnce();
            }

            // 面板常驻，给足看构筑的时间；不点就一直不开战（上限 5 分钟防卡死）
            // 【2026-10-18 主人报「撤离结算下面还能点抽奖」】面板常驻期间玩家可从暂停菜单撤离，
            // isInBattle 此时还是 false（首波没刷，不能当退场判据）—— 用 _runClosed 当场退场：
            // 不再等满 300s，也不再走后面的扣币/出货/开战流程。
        float offerGuard = 0f;
        while (choice == 0 && offerGuard < 300f && !_runClosed)
        {
            offerGuard += Time.unscaledDeltaTime;
            // 【2026-11-02 主人拍板「中间的抽奖全部自动抽」】跳层补偿自动连抽：
            // 面板展开后按固定节奏自动点「随机抽」，玩家看到的是正常的抽卡演出，只是不用自己点。
            // 抽满 autoDrawLeft 就停手，剩下的免费抽/付费抽仍由玩家自己决定。
            if (autoDrawLeft > 0 && BattleEntryDraftPanel.IsLotteryOpen)
            {
                autoDrawTimer += Time.unscaledDeltaTime;
                if (autoDrawTimer >= AutoDrawIntervalSec)
                {
                    autoDrawTimer = 0f;
                    autoDrawLeft--;
                    autoRound = true;
                    picked = null;   // 走随机抽（0 币，吃刚注入的免费额度）
                    choice = 1;
                }
            }
            yield return null;
        }
        if (choice != 1) break;

        // 【2026-10-31 主人拍板「玩家点击抽奖按钮后也消失」】点了抽奖按钮引导框立刻收掉（不等出货结果；
        // 就算这一抽没生效回面板重来，本场也不再出现 —— drawHintShown 已置位）
        TutorialHintUI.Instance?.Hide();

        // 【2026-10-06 主人二次拍板】玩家一按抽奖就<b>冻结</b>倒计时：接下来是扣币 / 老虎机 /
        // 三选一 / 换装备弹窗这一串结算，这段时间不该催玩家点「继续」。
        // ⚠ 冻的是<b>剩余秒数</b>，不重新起表 —— 结算完接着走剩下的，绝不给它偷偷补满。
        if (BattleEntryDraftPanel.Instance != null)
            BattleEntryDraftPanel.Instance.SetCountdownPaused(true);

        // 每一轮都重算一次可抽类型：上一抽可能把技能槽 / 佣兵位占满，
        // 用旧列表会随机到一个已经发不出去的类型（2026-10-05）。
        cats = SlotMachineSystem.AvailableCategories();

            // 【2026-11-02】跳层补偿的自动抽**摘掉装备方向**：装备卡会弹「要不要替换」的确认窗
            // （CoApplyEquipCard 是异步的），那会把整条自动连抽打断成「点几十次弹窗」。
            // 技能 / 佣兵 / 金币三个方向都是同步生效，自动抽零打扰。
            // ⚠ 摘完只剩装备（技能槽/佣兵位全满的极端局）→ 自动抽停手，换不换装备留给玩家自己决定，
            //   剩余补偿额度保留在面板里（免费字样还在），玩家处理完弹窗后照常手动抽。
            if (autoRound && cats.Contains(DraftCategory.Equip))
            {
                var autoFiltered = new List<DraftCategory>(cats);
                autoFiltered.Remove(DraftCategory.Equip);
                if (autoFiltered.Count > 0)
                    cats = autoFiltered;
                else
                    autoDrawLeft = 0;
            }

            // null = 点的是随机；有值 = 点的是定向
            var target = picked.HasValue ? picked.Value : SlotMachineSystem.ResolveCategory(cats);
            // 定向价按类型各自的币种算（佣兵 = 佣兵币价，装备 / 技能 = 抽奖币价）。
            // 【2026-10-19 主人拍板】正式关：免费次数只惠及随机抽（null）；定向永远按价扣币，
            // 也不消耗免费额度（cost>0 走 SpendBattleGold，免费额度只在 cost==0 时才被吃）。
            // ⚠ 资源副本不适用上一句：本副本所有抽奖都免费，且都占 5 次总名额（见紧邻的下段注释）。
            // 2026-11-09 口径调整：资源副本（金币/徽记/卷轴/礼物）全免费，
            // 所有抽奖共用 5 次总名额，定向另受每类 1 次限制（真源 SlotMachineSystem.ActivityFocusLeft），
            // 都不扣币；额度用完由面板置灰挡在前面，这里再拦一道（回面板重选，不静默吞点击）。
            int cost;
            if (IsResourceDungeon)
            {
                bool allowed = SlotMachineSystem.FreeDrawsLeft() > 0
                    && (!picked.HasValue || SlotMachineSystem.ActivityFocusLeft(picked.Value) > 0);
                if (!allowed)
                {
                    UIManager.Instance?.ShowToast(SlotMachineSystem.FreeDrawsLeft() <= 0
                        ? "免费抽奖次数已用完" : "该方向本场只能抽一次");
                    continue;
                }
                cost = 0;
            }
            else
            {
                cost = !picked.HasValue && freeLeft > 0 ? 0
                     : (picked.HasValue ? SlotMachineSystem.FocusPrice(picked.Value) : price);
            }
            // 只在这里「查余额」；真正的扣款挪进 CoInstantPick，等结果确认能生效了才扣
            // （2026-10-05：原来先扣后出结果，槽位/背包满时会白扣钱）
            // 免费抽 cost = 0，余额检查自然通过，也不会扣币。币种口径见 CanAffordDraw。
            if (!CanAffordDraw(picked, cost, out string shortBy))
            {
                UIManager.Instance?.ShowToast(shortBy + "不足");
                // 【2026-10-20 修·主人报「抽奖金币不足 直接就开始了 不让选择了」】
                // 旧写法这里 break = 没收面板直接开战，玩家连「继续」都点不着。
                // 改成回面板重来一轮：按钮按真实余额置灰（红字「还差 N」），
                // 玩家自己点「继续」才开打。这不是成功抽取的那条 10-12 固定预算链路
                //（没扣币、定序没动），面板重开补一次倒计时是失败重试，不算违反「不补满」。
                continue;
            }


            // 买了就直接给结果，不走三选一。
            // 「这一抽到底生效没有」唯一真源 = 保底定序有没有往前走（生效才 NoteDraw）。
            int drawsBefore = SlotMachineSystem.DrawIndex;
            bool wasAutoRound = autoRound;
            // 【2026-11-09 主人拍板「活动副本抽奖统一」】资源副本这里玩家点定向 = 认账该方向
            //（定向「本场限 1 次」按玩家点的方向查/扣，真源 ActivityFocusLeft）；
            // 【2026-11-10】实时抽已改为按玩家点的方向传值（见 CoLiveDraw）；引导/自动抽仍 false，零行为变化。
            yield return CoInstantPick(target, cost, picked.HasValue);
            autoRound = false;   // 自动抽只影响这一轮（下一轮由等待循环重新置位）
            bool landed = SlotMachineSystem.DrawIndex > drawsBefore;
            // 【2026-10-29 主人拍板·裂隙每层三抽改版】只有真出货才占每层名额（reroll / 没生效不占）
            if (landed) layerDraws++;
            // 【2026-11-09 主人拍板】「再来一次」= 抽中东西后再白送一抽，一次拿到两次抽奖。
            // 出货成功（landed）后才掷，命中在奖品之外额外送一次免费抽（不扣币、不涨下一抽价格）；
            // 沿用既有排除口径：引导局、跳层补偿自动抽、定向抽不参与。
            if (landed && !onceOnly && !wasAutoRound && !picked.HasValue && SlotMachineSystem.RollReroll())
            {
                SlotMachineSystem.GrantBonusFreeDraw();
                var rerollPanel = BattleEntryDraftPanel.Instance;
                if (rerollPanel != null)
                {
                    rerollPanel.SetCountdownPaused(true);
                    rerollPanel.RefreshFreeLeft(currentGold, SlotMachineSystem.FreeDrawsLeft());
                }
                UIManager.Instance?.ShowToast("再来一次！这一抽免费");
                SlotMachineAgainBanner.Show();
                yield return new WaitForSecondsRealtime(1.55f);
                if (rerollPanel != null) rerollPanel.SetCountdownPaused(false);
            }

            // 引导局：这一拍**只抽一次**就开打 —— 不进「再来一次」、也不再回到面板。
            // 面板常驻连抽是正式关的玩法；引导这里若让玩家一口气把三次抽完，
            // 后面「打完两波抽佣兵 / 再两波抽技能」两拍就吃不到保底定序了（序号是本局累计的）。
            //
            // ⚠ 唯一例外：这一抽**没生效**（池空 / 技能槽满 / 佣兵位满 / 玩家不肯换装备）时定序不推进，
            //   放它过去 = 引导三拍会缺一件（缺的往往是最后那件本命技能，引导直接断在半路）。
            //   → 让它再点一次；最多重试 1 次，池子真出不了卡时不把玩家卡在面板里。
            // ⚠ 「只抽一次」的判定只用 OneDrawPerBeat 一处，别在别处加第二个。
            // 【2026-10-06 主人拍板】引导局：只有「这一抽没生效」才放它再点一次（最多重试 1 次，
            // 否则引导三拍会缺一件）；抽到了就往下走，进「等玩家点继续」。
            if (onceOnly && !landed && ++beatRetry <= 1)
                continue;

            if (onceOnly)
            {
                // 引导局 = 一次一抽：锁住抽奖按钮（只剩「继续」能点），引导指向「继续」，
                // 等玩家点继续 / 倒计时归零。
                yield return WaitForContinue(true, $"{RewardTip()}　点「继续」开打。", () => choice == 2);
                break;
            }

            // 正式关：**连抽仍然是玩法** —— 抽完回到面板，玩家想再抽就再抽；
            // 不想抽、或者币不够（按钮会自动置灰）时，点「继续」就继续战斗。
            // ⚠ 不是「每抽一次就得点一次继续」：这里不锁按钮、不 break。
            //
            // ⚠【2026-10-12 纠正一处「记反了」的归因，主人当天又报了一次】
            // 旧注释写的是「2026-10-11 主人拍板：抽一次重置一次计时」，但它**自己引用的主人原话**
            // 是「时间是固定的 不是抽一次重置一次计时」—— 引文和结论正好相反，是当时的误记，
            // 而且主人 2026-10-12 明确又强调了一遍（原话「不是说过倒计时不要抽一次重置一次吗」）。
            // 按归因纪律纠正：主人从头到尾要的都是 **总预算固定 = 面板弹出时那 30s**。
            // → 这一抽结算完只**解冻**（接着走剩下的秒数），**绝不补满重来**。
            //   与 2026-10-06 那份口径一致，不存在「以 10-11 为准」这回事，别再改回 StartContinueCountdown。
            var entryPanel = BattleEntryDraftPanel.Instance;
            if (entryPanel != null) entryPanel.SetCountdownPaused(false);

            // 【2026-10-29 主人拍板·裂隙每层三抽改版】无限裂隙抽满本层名额 → 收面板直接开打，
            // 这一层中间不再有任何抽奖入口（战斗中实时抽本就被 TryLiveDraw 的裂隙守卫拦着）；
            // 打通黑屏进下一层（AdvanceEndlessRiftStage）再弹新一层的三抽。
            // 【2026-11-02】判定从「layerDraws ≥ TotalFreeDraws」换成「免费额度真的用完」
            // （FreeDrawsLeft ≤ 0）—— 跳层补偿注进的是 bonus 额度，不计入 TotalFreeDraws，
            // 用旧口径会在补偿抽完的那一刻立刻收面板，把模式给的免费抽一起吞掉。
            // 另加 autoDrawLeft ≤ 0：自动连抽还没跑完时绝不收面板。
            if (IsEndlessRift && autoDrawLeft <= 0 && SlotMachineSystem.FreeDrawsLeft() <= 0)
            {
                Debug.Log($"[BattleManager] 无限裂隙第 {EndlessRiftStage} 层免费抽已用完（layerDraws={layerDraws}），收面板开打");
                break;
            }

            // 【2026-11-09 主人拍板】「再来一次」判定已挪到出货之后（见本循环上方 landed 处）：
            //   命中 = 在类型奖品之外额外白送一次免费抽，可与类型奖品叠加；不再提前掷、不顶掉这一抽。
            //   引导局 / 跳层补偿自动抽 / 定向抽沿用既有排除口径，不参与。
        }

        // 退出循环 = 要开战了。【2026-11-12 主人拍板「全部常显」】不再 Hide 收掉抽奖面板，
        // 改为就地切 LiveMode 常显：抽奖按钮战斗中继续可点（走 TryLiveDraw，免费额度同源）；
        // onFight 传 null = 已开打，BeginLive 会自动藏掉「继续/开始战斗」按钮。引导局不走本协程。
        BattleEntryDraftPanel.EnterLiveStart(null);
        TutorialHintUI.Instance?.Hide();
    }

    /// <summary>
    /// 抽奖「查余额」的<b>唯一出口</b>（只看不扣；真扣款在 <see cref="CoInstantPick"/> 里、
    /// 确认结果能生效之后才做）。【2026-10-18 双钱包拆分】抽奖只扣<b>抽奖币池</b> currentGold
    ///（启动金 / 通关补贴 / 抽中金币），花不到「本局获得金币」那本账。
    /// </summary>
    /// <param name="shortBy">不够时回传币种显示名（「抽奖币」），给 toast 用。</param>
    bool CanAffordDraw(DraftCategory? picked, int cost, out string shortBy)
    {
        shortBy = "抽奖币";
        return cost <= 0 || currentGold >= cost;
    }

    /// <summary>
    /// 抽奖扣抽奖币的<b>唯一出口</b>：直接扣战斗内抽奖币池 <c>currentGold</c>
    ///（启动金 / 通关补贴 / 抽中金币，带不出本局；【2026-10-18 双钱包拆分】花不到「本局获得金币」）。
    /// 扣完立刻刷抽奖面板旁的池子计数；余额不足返回 false（调用方已先用 <see cref="CanAffordDraw"/> 拦过，这里是保险）。
    /// </summary>
    public bool SpendBattleGold(int cost)
    {
        if (cost <= 0) return true;
        if (currentGold < cost)
        {
            Debug.LogError($"[BattleManager] 抽奖扣金币失败：需 {cost}，现有 {currentGold}（不应走到这里，前置 CanAffordDraw 漏拦）");
            return false;
        }
        currentGold -= cost;
        BattleEntryDraftPanel.NotifyPoolGoldChanged(currentGold);
        return true;
    }

    // ============================================================
    // 🔴【2026-10-29 主人拍板·实时抽改版】战斗内实时抽奖（LiveMode）
    // 正式关/金币本：抽奖按钮常显（展开态布局），点抽即抽、不冻结、立即生效；
    // 裂隙与引导局保持旧面板流程，不进这里（TryLiveDraw 守卫拦截）。
    // ============================================================

    /// <summary>实时抽 CD 秒数（主人 2026-10-29 定 5 秒防连点 → 2026-10-31 拍板改 3 秒 → 2026-11-11 主人拍板改 1 秒；要调只改这一个数）。</summary>
    public const float LIVE_DRAW_CD_SEC = 1f;

    /// <summary>实时抽 CD 剩余秒数（面板遮罩每帧读；0 = 可抽）。</summary>
    public float LiveDrawCdRemaining => Mathf.Max(0f, _liveDrawCdUntil - Time.unscaledTime);
    /// <summary>CD 截止时刻（unscaledTime）。每次点击（含 reroll / 出卡失败）都重置，口径简单可预期。</summary>
    float _liveDrawCdUntil;
    /// <summary>【2026-11-10】竞技场定向抽「在途」标志：出货可能停在装备替换确认弹窗上，
    /// 那期间额度还没记账，必须挡住连点绕过「每场 1 次」。由 CoLiveDraw 的 finally 清。</summary>
    bool _arenaFocusDrawPending;

    /// <summary>
    /// 实时抽入口（<c>BattleEntryDraftPanel</c> LiveMode 四按钮直连）。
    /// <para>流程：守卫 → 现算价格（唯一出口，与常显按钮的显示判定自动同源）→ 查余额 →
    /// 出货成功后再掷「再来一次」（只对随机抽）→ <see cref="CoInstantPick"/> 直抽。
    /// 保底佣兵 / 保底稀有 / 金币方向限制 / 抽数计数全部走既有链路，零分叉。</para>
    /// <para>CD 从<b>点击时刻</b>起算（主人原话「每次点完抽奖可以加个5-10秒的cd时间 防止连点」）——
    /// reroll / 出卡失败（未扣币）也照起，简单可预期。</para>
    /// <returns>true = 这一抽已受理（成功或 reroll）。</returns>
    /// </summary>
    public bool TryLiveDraw(DraftCategory? picked)
    {
        // —— 守卫（每个都报原因，不静默，铁律 12）——
        // 【2026-11-12 主人拍板「全部常显」】裂隙也进 LiveMode 常显，从守卫里放开；
        // 引导局 / 羁绊副本仍全程无抽奖，照旧拦截。
        if (IsTutorialRun || IsBondDungeon)
        {
            Debug.LogError($"[BattleManager] 实时抽在引导局/羁绊副本不应出现（按钮应隐藏），已拦截 picked={picked}");
            return false;
        }
        if (_runClosed || _stageCleared || _rewardSequenceStarted)
        {
            Debug.Log($"[BattleManager] 实时抽拦截：局已收尾/通关链已启动" +
                      $"（_runClosed={_runClosed} _stageCleared={_stageCleared} reward={_rewardSequenceStarted}）");
            return false;
        }
        if (LiveDrawCdRemaining > 0f) return false;   // UI 已置灰，这里兜底静默拦
        if (BattleEntryDraftPanel.IsLotteryOpen)
        {
            Debug.LogError("[BattleManager] 实时抽拦截：旧抽奖面板展开中（裂隙/引导路径），不应同时出现");
            return false;
        }

        var cats = SlotMachineSystem.AvailableCategories();
        if (cats.Count == 0)
        {
            Debug.LogError("[BattleManager] 实时抽：抽奖池全空（技能/佣兵/装备都取不到内容）");
            UIManager.Instance?.ShowToast("这一抽没能出结果，未扣币");
            return false;
        }
        if (picked.HasValue && !cats.Contains(picked.Value))
        {
            Debug.Log($"[BattleManager] 实时抽拦截：定向 {picked.Value} 暂无可给内容（上一抽可能占满槽位）");
            UIManager.Instance?.ShowToast("该方向暂时抽不了，换个方向试试");
            BattleEntryDraftPanel.Instance?.RefreshLive();
            return false;
        }

        // 🔴【2026-10-31 主人拍板】竞技场抽奖经济独立，不走下面的金币定价链：
        // · 一场 **5 次抽奖额度**（ArenaBattleMode.FreeEntryDraws = GOLD_DUNGEON_FREE_DRAWS，进局清零），
        //   **四类按钮通用**（普通/佣兵/装备/技能，各扣 1 次），与金币本「免费只惠及随机」口径不同；
        // · **没有「再来一次」**（reroll 只对随机抽、走金币定价链，竞技场直接整段跳过）；
        // · 不扣任何币，cost = 0（CoInstantPick 对 cost=0 走 ConsumeFreeDraw，佣兵定向也不会失败）。
        // · 额度用完 → toast 拦截；按钮置灰与「剩余N次」文案由面板 RefreshLive 同源刷新。
        if (IsArena)
        {
            if (_arenaFocusDrawPending) return false;   // 上一抽还在出货（可能等确认弹窗），防连点绕过每场 1 次
            if (SlotMachineSystem.FreeDrawsLeft() <= 0)
            {
                Debug.Log("[BattleManager] 竞技场抽奖拦截：5 次额度已用完");
                UIManager.Instance?.ShowToast("抽奖次数已用完");
                BattleEntryDraftPanel.Instance?.RefreshLive();
                return false;
            }
            // 【2026-11-10 主人拍板】竞技场三个定向（佣兵/装备/技能）每场各限 1 次，
            // 与资源副本同口径；额度真源 = SlotMachineSystem.ActivityFocusLeft。
            if (picked.HasValue && SlotMachineSystem.ActivityFocusLeft(picked.Value) <= 0)
            {
                Debug.Log($"[BattleManager] 竞技场抽奖拦截：定向 {picked.Value} 本场已抽过");
                UIManager.Instance?.ShowToast("该方向本场只能抽一次");
                BattleEntryDraftPanel.Instance?.RefreshLive();
                return false;
            }
            StartCoroutine(CoLiveDraw(picked, 0, cats));
            BattleEntryDraftPanel.Instance?.RefreshLive();
            return true;
        }

        // 价格每点现算（唯一出口）；免费额度只惠及随机抽（2026-10-19 拍板口径不变）
        int price = SlotMachineSystem.DrawPrice();
        int freeLeft = SlotMachineSystem.FreeDrawsLeft();
        int cost = !picked.HasValue && freeLeft > 0 ? 0
                 : (picked.HasValue ? SlotMachineSystem.FocusPrice(picked.Value) : price);
        if (!CanAffordDraw(picked, cost, out string shortBy))
        {
            UIManager.Instance?.ShowToast(shortBy + "不足");
            BattleEntryDraftPanel.Instance?.RefreshLive();
            return false;
        }

        // 【2026-11-09 主人拍板】「再来一次」改为出货之后再掷（见 CoLiveDraw）：
        //   命中 = 奖品之外额外白送一次免费抽；这里无条件起出货协程，掷点放进 CoLiveDraw 里。
        StartCoroutine(CoLiveDraw(picked, cost, cats));

        // 【2026-10-30 主人拍板「竞技场抽奖不用有CD」】竞技场在上方分支已提前返回，走不到这里；
        // 正式关/金币本照旧走 LIVE_DRAW_CD_SEC 防连点。UI 遮罩/置灰真源 = LiveDrawCdRemaining。
        _liveDrawCdUntil = Time.unscaledTime + LIVE_DRAW_CD_SEC;
        BattleEntryDraftPanel.Instance?.RefreshLive();   // 价格/免费额度可能已变
        return true;
    }

    /// <summary>实时抽的出货协程：复用 <see cref="CoInstantPick"/> 全链路，结束后刷一次常显按钮（价格/余额/可抽类别）。</summary>
    IEnumerator CoLiveDraw(DraftCategory? picked, int cost, List<DraftCategory> cats)
    {
        if (IsArena && picked.HasValue) _arenaFocusDrawPending = true;
        try
        {
            var target = picked.HasValue ? picked.Value : SlotMachineSystem.ResolveCategory(cats);
            int drawsBefore = SlotMachineSystem.DrawIndex;
            // 【2026-11-10】玩家点的是定向按钮 → 传 isTargetedPick，免费额度模式才会记「本方向已抽 1 次」；
            // 付费模式 CoInstantPick 内判据为 false，行为零变化。
            yield return CoInstantPick(target, cost, picked.HasValue);
            bool landed = SlotMachineSystem.DrawIndex > drawsBefore;
            // bonusFree 那一抽不推进 DrawIndex，故这类白送抽不会再触发 reroll，与既有 11-02 口径一致
            if (landed && !picked.HasValue && SlotMachineSystem.RollReroll())
            {
                SlotMachineSystem.GrantBonusFreeDraw();
                UIManager.Instance?.ShowToast("再来一次！这一抽免费", true);
                SlotMachineAgainBanner.Show();
            }
            BattleEntryDraftPanel.Instance?.RefreshLive();
        }
        finally
        {
            _arenaFocusDrawPending = false;
        }
    }

    /// <summary>
    /// 🔴【2026-10-29 主人拍板·实时抽改版】正式关/金币本进关阶段：
    /// 不再弹进关抽奖大面板 —— 常显按钮（展开态布局、无动画）+「开始战斗」，玩家抽够了手动开打；
    /// 开打后按钮<b>保持常显</b>（战斗中实时抽），波清 5 秒倒计时自动出下一波（见 Waves 分流）。
    /// <b>非阻塞</b>：首波由「开始战斗」回调（<see cref="OnLiveStartFight"/>）触发；
    /// 本方法调用后 <c>_preBattleStoryPlaying</c> 保持 true，压住 CoFirstWaveHardFallback 直到玩家点继续。
    /// </summary>
    void EnterLiveStartPhase()
    {
        BattleEntryDraftPanel.EnterLiveStart(OnLiveStartFight);
    }

    /// <summary>玩家点了「开始战斗」：竞技场先播「对战」开场动画，等动画播完并藏回后才开打。
    /// 【2026-11-09 主人拍板「动画播完消失后再开始」】等待期间 _preBattleStoryPlaying /
    /// _liveStartAdvancePending 保持 true，压住 CoFirstWaveHardFallback；动画异常由 BattleVsIntro
    /// 打 LogError 并立刻回调 DoStartFight，绝不把玩家卡在进关阶段。</summary>
    void OnLiveStartFight()
    {
        if (Mode != null && Mode.Id == BattleModeId.Arena)
            BattleVsIntro.TryPlayForArena(DoStartFight);
        else
            DoStartFight();
    }

    /// <summary>真正开战：解除硬刷压制 → 刷首波 → 队伍出发。只由 OnLiveStartFight 触发
    ///（竞技场要等「对战」动画播完藏回后的回调）。旧流程「抽完才出发」语义保住。</summary>
    void DoStartFight()
    {
        // 【2026-11-14 修「1-5 点开始战斗无反应」】先记下「玩家已点」：
        // Boss 关三选一会阻塞到本协程末尾，玩家在那段点的这一下当场消费不到 _liveStartAdvancePending，
        // 由 BattleStartSequenceCoroutine 走到出发点时按本标记补消费（见那边的注释与日志实证）。
        _liveStartRequested = true;
        _preBattleStoryPlaying = false;
        // 【2026-11-14】玩家若在进关剧情播完前就点「开始战斗」，必须当场解除剧情冻结：
        // 提前播放的剧情协程此时还在等回调，不会走到解锁那一行，不补这下四个按钮会一直灰到开打后。
        // SetDrawLocked(false) 幂等，不播剧情的关本来就没锁，零影响。
        BattleEntryDraftPanel.Instance?.SetDrawLocked(false);
        // 【2026-11-12 主人拍板「关卡不管难度都是一样的·全部常显」】所有玩法开打后抽奖面板一律不收：
        // 原 11-10 竞技场专属「面板整体下移回收起态」下线（CollapseLive 方法保留不删，便于回退）；
        // 主线三档难度 / 竞技场 / 支线岛 / 终章走 LiveMode 常显，四本资源副本与裂隙由 CoStageEntryDraft 收尾切常显。
        // if (IsArena) BattleEntryDraftPanel.CollapseLive();
        ScheduleFirstWaveSpawn();
        // 【2026-10-29 实时抽改版】与旧流程同序（先刷首波再出发，见 BattleStartSequenceCoroutine 分流注释）
        if (_liveStartAdvancePending)
        {
            _liveStartAdvancePending = false;
            StartPartyAdvance(_liveStartFollow);
        }
    }

    /// <summary>
    /// 抽奖币池进钱的<b>唯一出口</b>（2026-10-10 主人拍板「进战斗只带启动金」配套）：
    /// 启动金 / 每关通关补贴 / 抽中的金币，三种都走这里进 <c>currentGold</c>。
    /// </summary>
    /// <param name="countsAsEarned">
    /// false = <b>局内循环资源</b>（启动金 / 通关补贴 / 抽中金币）：抬高 <c>_goldAtRunStart</c>，
    /// 带不出本局（跟「战斗内的都是局内的」同口径，也不会被白刷）；
    /// true = 本局赚的钱（目前无调用方）：记进 <see cref="BattleRunStats.GoldEarned"/>，结算写回。
    /// </param>
    public void AddRunGold(int n, bool countsAsEarned)
    {
        if (n <= 0) return;
        currentGold += n;
        if (!countsAsEarned) _goldAtRunStart += n;
        else { RunStats.GoldEarned += n; BattleUI.Instance?.UpdateGold(RunEarnedGold); }
        BattleEntryDraftPanel.NotifyPoolGoldChanged(currentGold);   // 【2026-10-18 双钱包拆分】池子计数：抽奖面板旁 + 顶栏 DraftDisplay 两处同步
    }

    /// <summary>
    /// 点了抽奖按钮：不弹三选一，直接从该类型里抽 1 张、立刻生效，并把结果提示给玩家。
    /// 玩家买的是结果，不是选择 —— 选择留给免费的老虎机三选一。
    ///
    /// <para><b>扣钱与发奖的顺序（2026-10-05 修的漏洞）</b>：原来是「外层先扣钱 → 这里出结果」，
    /// 于是「池子空 / 卡无效 / 技能槽满 / 佣兵位满 / 背包满」这些情况都会
    /// <b>钱扣了、东西没拿到</b>。现在改成：<b>先出结果并确认真的生效，生效了才扣钱</b>；
    /// 拿不到东西就一分不扣、保底定序也不推进（不算玩家抽过这一抽）。</para>
    ///
    /// <param name="cost">这一抽的价格（币）。由 <see cref="BattleManager"/> 的编排层算好传进来，
    /// 本方法不再自己算价，避免两处价格对不上。</param>
    /// </summary>
    // isTargetedPick（2026-11-09，2026-11-10 补竞技场）：玩家点的是不是定向按钮（免费额度模式「每类限 1 次」限额用）；
    // 只区分「玩家点的定向」与「随机摇出的类型」——随机摇出 Merc 也算随机抽那一次额度。
    IEnumerator CoInstantPick(DraftCategory cat, int cost, bool isTargetedPick = false)
    {
        var dir = RunDraftDirector.Instance ?? RunDraftDirector.Ensure(this);
        if (dir == null)
        {
            Debug.LogError("[BattleManager] RunDraftDirector 缺失，抽奖奖励无法生效（未扣币）");
            yield break;
        }

        // 【2026-10-07 主人拍板】佣兵定向「一次一枚币，有几率失败」：
        // 花一次钱开一次口，未必说得动对方 —— 失败 = 钱照花、人没来（设计好的赌，不是 bug）。
        // ⚠ 引导局的保底佣兵（塔克）绝不许失败，否则引导会断在半路 → 引导局整段跳过；
        // ⚠ 免费额度（金币本）那几次 cost = 0，也不参与失败判定。
        // 【2026-10-10 主人拍板】扣的币统一为战斗内金币（SpendBattleGold 唯一出口）。
        if (cat == DraftCategory.Merc && cost > 0 && !IsTutorialRun)
        {
            float rate = SlotMachineDefs.MERC_FOCUS_SUCCESS_RATE;
            if (Random.value >= rate)
            {
                SpendBattleGold(cost);                        // 失败也要把这笔钱花掉
                Debug.Log($"[BattleManager] 佣兵定向招募失败（成功率 {rate:P0}），扣 {cost} 金币");
                UIManager.Instance?.ShowToast("招募失败：这一回没能说动对方。", true);
                yield break;
            }
        }

        // ① 保底：引导三拍的保底内容**只有这一处**编排，不许散成两处。
        DraftCard card = default;
        // 【2026-10-11 主人拍板】技能类不再保底：原来的「本局第一次抽到技能 = 白送职业初始技能」
        // （SlotMachineSystem.BuildGuaranteedSkillCard）已整条删除，技能一律走下面的随机池。
        // 2026-10-07 主人拍板：引导第 2 抽（佣兵）= 直接招募塔克本人入队（H003 剑盾卫士，稀有），
        // 碎片那条口径已作废（TutorialRules.MercDraftGivesFragment 整条删除）。
        if (cat == DraftCategory.Merc)
            card = SlotMachineSystem.BuildGuaranteedMercCard();
        // 2026-10-06 主人澄清：第一抽是「随机拿到一件新装备」，不是保底木盾；
        // 木制圆盾（equip_shield_1）只是**起步装备**换成它（player_job_base_stats P001 副手），
        // 跟抽奖是两码事 —— 装备保底那条已撤回，装备类一律走随机池。

        // ② 其余走正常卡池随机：按权重从整池里抽 1 张（概率与公示弹窗一致）
            if (!card.IsValid)
            {
                // 这一抽出不出「抽奖币」方向唯一出口 = SlotMachineSystem.GoldAllowed()：
                // 【2026-10-19 主人拍板】金币升格为第 4 个方向（独立权重 5，不再随佣兵联动），不再混在三类池子里；
                // 引导定序窗口内不出（主人拍板引导三拍必须是 装备→佣兵→技能）；
                // 保底佣兵窗口内不出（保底必须真的给佣兵）；本局抽中满 3 次后不再出；正式关第 1 抽也不出。
                card = DraftPool.PickOne(cat, SlotMachineSystem.GoldAllowed());
            }

        if (!card.IsValid)
        {
            // fail closed：出不了卡就不许扣钱，报出来让主人看见
            Debug.LogError($"[BattleManager] 抽奖池出不了卡（{cat}），本次未扣币、未计入保底定序");
            UIManager.Instance?.ShowToast("这一抽没能出结果，未扣币");
            yield break;
        }

        // ③ 先确认这张卡现在真能生效（槽位 / 星级 / 背包位 / 玩家肯不肯换装备），生效了才扣钱
        // 【2026-10-11 主人拍板】抽了技能/佣兵要立刻涨战力：与免费老虎机同口径，
        // 发奖前后各取一次真值算差（见下方 CoPickFromCategory 的既有写法），别漏这一拍。
        int powerBefore = RunLoadout.TotalPower();
        bool ok;
        string msg;
        if (card.Kind == DraftCardKind.Equip)
        {
            // 装备要走「要不要替换」的确认弹窗（2026-10-05 主人拍板），是异步的
            ok = false;
            msg = null;
            yield return dir.CoApplyEquipCard(card, (o, m) => { ok = o; msg = m; });
            // 【2026-11-23】局已收尾（换关/回城/死亡/撤离）：换装弹窗那笔已作废、不回调 done，
            // 这里当场退场，不报「无法生效」也不扣币（同 WaitForContinue / CoStageShop 的 _runClosed 口径）。
            if (_runClosed) yield break;
        }
        else
        {
            ok = dir.TryApplyCard(card, out msg);
        }

        if (!ok)
        {
            Debug.LogError($"[BattleManager] 抽奖结果无法生效（{cat}）：{msg}　本次未扣币、未计入保底定序");
            UIManager.Instance?.ShowToast($"{msg}（未扣币）");
            yield break;
        }

        // 免费抽（金币本开局送的那几次 / 「再来一次」送的那次）：不扣币，只消耗免费额度。
        // ⚠ 抽数序号照常推进 —— 引导局靠它一格一格走「装备→佣兵→技能」，
        //   不推进的话引导三拍会全落在同一类上，等于白教（正式关是纯随机，序号只作统计）。
        // 【2026-10-10 主人拍板】付费抽统一扣战斗内金币（价格按抽数递增：2026-10-23 起 40 起、每抽 +10）。
        // 【2026-10-11 主人拍板】例外：「再来一次」那一抽**不推进抽数** ——
        //   主人原话「这次抽不用涨费用」，否则奖励反而把下一抽的价格顶上去，玩家点不动。
        bool bonusFree = false;
        if (cost > 0)
            SpendBattleGold(cost);
        // 2026-11-09 口径调整：资源副本定向抽走自己的「每类 1 次」限额
        //（SlotMachineSystem.ConsumeActivityFocusDraw），并同样占用本场 5 次免费总名额；
        // 【2026-11-10】竞技场同样是免费额度模式，定向也走这套限额（主人拍板「每局只能抽一回」）。
        // bonus 额度本就只发给随机抽，这里按 isTargetedPick 收口，定向永远不会误吃它。
        else if (isTargetedPick && (IsResourceDungeon || IsArena))
        {
            SlotMachineSystem.ConsumeActivityFocusDraw(cat);
            SlotMachineSystem.ConsumeFreeDraw();   // 定向抽同样占本场 5 次总名额
        }
        else if (!isTargetedPick && SlotMachineSystem.ConsumeBonusFreeDraw())
            bonusFree = true;
        else
            SlotMachineSystem.ConsumeFreeDraw();

        if (!bonusFree)
            SlotMachineSystem.NoteDraw();      // 本局抽数 +1（跨关不清零）
        // 【2026-10-24 主人拍板】保底稀有记账：生效才算（含金币本免费额度抽），取消替换（ok=false 分支）绝不计数 —— 防刷。
        if (cat == DraftCategory.Equip)
            SlotMachineSystem.NoteEquipDrawResult(card);
        RunLoadout.Save();
        RunDraftDirector.RefreshSkillPower();
        // 【2026-10-11 主人拍板】战力涨了 → 头顶飘「战力 +N」+ 三档称赞；没涨就只刷数字。
        // 与 CoPickFromCategory（免费老虎机）同一口径，别两边写法分叉。
        int powerDelta = RunLoadout.TotalPower() - powerBefore;
        if (powerDelta > 0) PlayerPowerHud.NotifyGain(powerDelta);
        else PlayerPowerHud.NotifyPowerChanged();
        // 2026-10-05：抽完必须重建技能栏，否则新技能不上 HUD（连带「拖动改顺序」的软引导也没机会弹）。
        RunSkillBarUI.Refresh();
        // 【2026-10-10 主人拍板】抽到技能要**立即**看到底部技槽图标（主人反馈「抽了技能后没有立即显示图标」）：
        // 左栏 Rebuild 不刷底部 4 槽，逐帧 tick 又要等下一帧比对 —— 这里主动刷一次，抽完当场亮出来。
        BattleUI.Instance?.UpdateRunSkillSlots();
        BattleUI.Instance?.UpdateMercSkillSlots();
        // 【2026-10-10 主人反馈】抽到佣兵/技能后**头像栏**也要立即亮（UpdateCharacterSlots 内部自带
        // ShowMercHud 推导，抽到第一个佣兵时整条头像栏都是靠它挂出来的）。
        BattleUI.Instance?.UpdateCharacterSlots();

        string got = !string.IsNullOrEmpty(msg) ? msg
                   : !string.IsNullOrEmpty(card.Title) ? card.Title
                   : "已生效";
        // 【2026-10-06 主人反馈「获得的东西怎么不弹出提示，只弹奖励到手了」】
        // 存一份给后面的「等玩家点继续」硬引导用 —— 引导文案里会带这份内容。
        // 【2026-10-06 主人二次拍板：物品变动都要弹，不管对话/遮罩在不在】→ Toast 走 force=true，
        // 不再被 AnyBubbleShowing 吞掉；引导文案那份保留，等于屏幕浮字 + 引导框双保险。
        // ⚠ 这行赋值不动：RewardTip()（「等玩家点继续」硬引导文案）还读它。
        _lastDrawRewardMsg = $"【{SlotMachineSystem.CategoryName(cat)}】{got}";
        // 【2026-10-13 抽奖优化 #1】Toast 与开奖卡顺序对调（修「文字先剧透」）：
        // 真东西（装备/技能/佣兵）先弹卡，Toast 延后到开奖卡演出结束的**唯一通知**再弹
        // （DraftPrizePopupUI 的 onFinished，与停留时长常量同源，不写死等待秒数）；
        // 金币安慰奖维持 Toast 先弹（卡的价值低，无所谓剧透）。
        if (card.Kind == DraftCardKind.Gold)
        {
            // 【2026-10-31 主人拍板「抽奖获取抽奖币用 toast 就行 现在有两个提示」】
            // 金币安慰奖只弹 Toast，不再叠加开奖卡（原 ShowDrawPrizeCard 调用删除；
            // 函数内 Gold 特判分支随之成为不可达守卫，按铁律 24 不动它）。
            UIManager.Instance?.ShowToast(_lastDrawRewardMsg, true);
        }
        else
        {
            // 【2026-10-14 主人拍板】佣兵/技能**不再弹开奖卡**（主人原话「最开始那个不要了 只要我做的这个」）
            //   —— 开奖卡只留给金币安慰奖。
            // 【2026-10-15 主人拍板】获得佣兵弹窗（huodeyongbing）**不再随抽中默认弹出** ——
            //   入口移到战斗头像栏：点佣兵头像才弹（BattleUI.OnMercAvatarClicked → ShowFromEntry），
            //   抽中当场只流入队横幅（MercJoinBannerUI 照旧报喜）+ Toast；引导局在二抽后教这一步。
            bool rewardPopupClosed = !(card.Kind == DraftCardKind.SkillNew || card.Kind == DraftCardKind.SkillUp);
            // 闭包捕获本地副本：别让下一抽改写了 _lastDrawRewardMsg 字段后 Toast 内容串台
            string toastMsg = _lastDrawRewardMsg;
            if (card.Kind == DraftCardKind.MercRecruit)
                UIManager.Instance?.ShowToast(toastMsg, true);
            else if (card.Kind == DraftCardKind.SkillNew || card.Kind == DraftCardKind.SkillUp)
            {
                // 🔴【2026-10-29 主人拍板·实时抽改版】正式关技能获得**不再弹模态窗**，直接 force Toast——
                //   实时抽不冻结战斗，模态窗会挡住进行中的战斗画面；引导局保留旧弹窗
                //   （引导第三抽的「获得技能」仪式感是引导脚本一部分，不动）。
                if (IsTutorialRun)
                    StartCoroutine(SkillObtainPopupUI.CoShow(card, () =>
                    {
                        UIManager.Instance?.ShowToast(toastMsg, true);
                        rewardPopupClosed = true;
                    }));
                else
                {
                    UIManager.Instance?.ShowToast(toastMsg, true);
                    rewardPopupClosed = true;   // 无模态等待，等弹窗关闭的循环当场放行
                }
            }
            else if (card.Kind != DraftCardKind.Equip && DraftRewardDetailUI.NeedsDetail(card))
            {
                // 佣兵升级/升星拍暂无新预制体：维持「开奖卡 → 详情弹窗」原样（主人没点名改）。
                ShowDrawPrizeCard(card, cat, powerDelta, () =>
                    StartCoroutine(DraftRewardDetailUI.CoShow(card, () => UIManager.Instance?.ShowToast(toastMsg, true))));
            }
            else
                UIManager.Instance?.ShowToast(toastMsg, true);

            // 等获得弹窗关闭（玩家点「确认」；CoShow 内部 while(!root.activeSelf) 等到关才结束，
            // 异常路径 Root 缺失也会当场回调 onClosed，不会死等）。超时只是异常兜底，放行不卡死。
            float popupGuard = 0f;
            while (!rewardPopupClosed && popupGuard < 300f)
            {
                popupGuard += Time.unscaledDeltaTime;
                yield return null;
            }
            if (popupGuard >= 300f)
                Debug.LogWarning("[BattleManager] 等获得弹窗关闭超时（300s），放行继续流程");
        }
    }

    /// <summary>
    /// 【2026-10-12 主人拍板】抽中生效后弹一张开奖卡（演出细节见 <see cref="DraftPrizePopupUI"/>）。
    /// 这是开奖演出的<b>唯一出口</b>：文案 / 配色 / 稀有度档次都在这里定，别在别处再弹一份。
    /// ⚠ 稀有度配色只能问 <see cref="RarityPalette"/>，不许在本文件里抄色值。
    /// </summary>
    /// <param name="powerDelta">【2026-10-13 #2·裁定1】发奖后<b>实际生效</b>的战力增量（L2947 那个差），
    /// 不用 <see cref="DraftCard.PowerDelta"/> 预估值 —— 与头顶飘字同源，两屏不打架。</param>
    /// <param name="onCardFinished">【2026-10-13 #1】开奖卡演出结束的唯一通知；非空 = Toast 等它再弹（真东西）。</param>
    void ShowDrawPrizeCard(DraftCard card, DraftCategory cat, int powerDelta, System.Action onCardFinished = null)
    {
        string title = card.Title;
        string kind = SlotMachineSystem.CategoryName(cat);
        Color tint = RarityPalette.Get(card.Rarity);
        int tier = SkillRarityTier(card.Rarity);
        Sprite icon = null;
        // 【2026-10-13 #2】第 3 行两件套：品质词（色 = 卡面 tint）+ 特例文案（note）
        string rarityLabel = null;
        string note = null;

        // 【2026-10-13 #4】金币安慰奖分支<b>提到最前</b>：安慰奖是按类别混进各类池子的，
        // card.Kind==Gold 时 cat 仍可能是技能/佣兵 —— 旧写法排在 cat 分支后面，
        // 定向技能/佣兵抽到金币会被错标成「获得技能 / 佣兵升级」。
        if (card.Kind == DraftCardKind.Gold)
        {
            // 「折扣」语义：金色卡 + 抽奖币图 + 第 1 行「获得抽奖币」+ 无光晕/无全屏闪/停 0.60s（tier=普通档）。
            // 2026-10-18 主人拍板：战斗内的钱统一叫「抽奖币」（icon_draft_coin），金币是城镇那笔，不混说。
            // 特判金色 tint 不变（RarityPalette.Gold），不走 RarityPalette.Get(card.Rarity)（否则白灰 = 视觉最差档）。
            kind = "获得抽奖币";
            title = "抽奖币 +" + card.Amount;
            tint = RarityPalette.Gold;
            icon = CommonIconSprites.Load("icon_draft_coin");
            // 第 3 行只显示「回血 N」—— 直接用卡池给的 Desc（CollectGoldCard 已改成这句，不另写一份）
            note = card.Desc;
        }
        else if (card.Kind == DraftCardKind.Equip && card.Equip != null)
        {
            // 装备的稀有度在实例上（Rarity 枚举），不用卡片的 SkillRarity
            tint = RarityPalette.Get(card.Equip.rarity);
            tier = EquipRarityTier(card.Equip.rarity);
            icon = card.Equip.icon ?? card.Equip.template?.icon;
            kind = "获得装备";
            // 品质词：直接读实例 Rarity（唯一出口 EquipUiText.RarityName）。
            // 【2026-11-23 统一】原来先过 DraftPool.MapRarity —— 绿档会被压成 SkillRarity.Common，
            // 卡面就成了「绿框 + 绿光 + 品质词写普通」，与三选一/详情弹窗的「优秀」对不上。
            rarityLabel = EquipUiText.RarityName(card.Equip.rarity);
            // 【2026-10-13 #2·裁定1】实际增量为 0 = 玩家留着旧的、新件已折成分解材料 → 不显示「战力 +0」
            if (powerDelta <= 0) note = "已折成分解材料";
        }
        else if (cat == DraftCategory.Skill)
        {
            icon = BattleUI.LoadRunSkillIcon(card.Id);
            // 槽位参照系（2026-10-13 #2）：槽没满 → 「获得技能 n/4」；槽满走「技能升星」分支，不显示 4/4
            kind = card.Kind == DraftCardKind.SkillUp || RunLoadout.IsSkillFull
                 ? "技能升星"
                 : $"获得技能 {RunLoadout.SkillIds().Count}/{RunLoadout.MaxSkillSlots}";
            rarityLabel = SkillRarityUtil.DisplayName(card.Rarity);
        }
        else if (cat == DraftCategory.Merc)
        {
            // 佣兵头像要按 AssetId 找，这里不另外加载 —— 没图就只显示名字（不兜底造图）
            // 槽位参照系（2026-10-13 #2）：「招募佣兵 n/2」，n = 入队后计数（与 CategoryHint 同一口径）
            kind = card.Kind == DraftCardKind.MercRecruit
                 ? $"招募佣兵 {RunLoadout.Mercs().Count}/{RunLoadout.MaxRunMercs}"
                 : (card.Kind == DraftCardKind.MercStarUp ? "佣兵升星" : "佣兵升级");
            rarityLabel = SkillRarityUtil.DisplayName(card.Rarity);
        }

        if (string.IsNullOrEmpty(title)) title = kind;
        DraftPrizePopupUI.Show(BattleUI.Instance != null ? BattleUI.Instance.transform : null,
                               title, kind, tint, icon, tier, powerDelta, rarityLabel, note, onCardFinished);
    }

    static int SkillRarityTier(SkillRarity r)
    {
        switch (r)
        {
            case SkillRarity.Legendary: return DraftPrizePopupUI.TierLegend;
            case SkillRarity.Epic: return DraftPrizePopupUI.TierEpic;
            case SkillRarity.Rare: return DraftPrizePopupUI.TierRare;
            default: return DraftPrizePopupUI.TierCommon;
        }
    }

    static int EquipRarityTier(Rarity r)
    {
        switch (r)
        {
            case Rarity.Legendary: return DraftPrizePopupUI.TierLegend;
            case Rarity.Epic: return DraftPrizePopupUI.TierEpic;
            case Rarity.Rare: return DraftPrizePopupUI.TierRare;
            // 【2026-11-23 统一】绿档按低档演出（与白框口径一致），不再借蓝档；
            // 否则 3 成产出的绿装开奖时放蓝光，玩家会以为出了蓝。
            case Rarity.Uncommon: return DraftPrizePopupUI.TierCommon;
            default: return DraftPrizePopupUI.TierCommon;
        }
    }

    /// <summary>
    /// 战斗中再开一次进关抽奖 —— **正式入口，不是引导特例**。
    /// <para>2026-10-05 主人拍板：抽奖是主玩法（正式关也抽），所以「打完两波抽一次」这种节拍
    /// 走这里，不要在 TutorialDirector 里另写一套弹面板的代码。</para>
    /// 行为：冻住单位 + 收摇杆 → 弹进关抽奖面板 → 抽奖 → 收面板 → 恢复原来能不能动。
    ///
    /// <para><b>一次一抽（multiDraw=false）</b>：抽一次 → 锁抽等「继续」→ 收面板。
    /// 引导的第 ②③ 拍走它，正好对上主人「引导每次只能抽一次」的要求，不需要再另加限制开关。</para>
    ///
    /// <para><b>连抽（multiDraw=true，2026-10-26 主人反馈「第二波抽奖只能抽一次」）</b>：
    /// 波清后的抽奖窗改成与进关抽奖（CoStageEntryDraft）同款 —— 抽完回面板可再抽
    ///（价格/免费额度/可抽类别每轮重算），点「继续」或倒计时走完才收面板开打。
    /// 倒计时只解冻接着走剩余秒数，绝不补满（2026-10-12 主人口径）。</para>
    /// </summary>
    /// <param name="guideText">给 null = 不强引导；给了就用硬遮罩圈住「随机抽奖」按钮。</param>
    /// <param name="multiDraw">true = 连抽循环（波间抽奖用）；false = 一次一抽（引导局，行为不变）。</param>
    public IEnumerator CoMidBattleDraft(string guideText = null, bool multiDraw = false)
    {
        var cats = SlotMachineSystem.AvailableCategories();
        if (cats.Count == 0)
        {
            // 与开局抽奖同口径：池子全空不静默跳过，控制台必须能看到原因
            Debug.LogError("[BattleManager] 抽奖池全空，中途抽奖不弹出");
            yield break;
        }

        bool canActBefore = UnitsCanAct;
        // ⚠ 冻住单位是「有借有还」：协程若在等待玩家时被外部 StopCoroutine（撤离 / 死亡 / 切场景），
        // finally 仍会执行 —— 否则 UnitsCanAct 会永远停在 false，整场战斗谁都动不了（2026-10-05）。
        try
        {
            UnitsCanAct = false;
            var hero = Hero.Instance;
            if (hero != null && hero.rb != null) hero.rb.velocity = Vector2.zero;
            // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
            // BattleJoystick.Instance?.SetVisible(false);

            // 【2026-10-26 multiDraw】波间连抽循环：每轮重弹面板；multiDraw=false（引导局）只跑一轮就出。
            while (true)
            {
                // 价格 / 免费额度 / 可抽类别**每轮重算**（与 CoStageEntryDraft 2026-10-11 修同款）：
                // 每抽一次本局抽数 +1、下一抽更贵；上一抽也可能占满技能槽 / 佣兵位，
                // 用旧 cats 会随机到一个已经发不出去的类型（2026-10-05）。
                int price = SlotMachineSystem.DrawPrice();
                int focusPrice = SlotMachineSystem.DrawFocusPrice();

                DraftCategory? picked = null;
                int choice = 0;
                int freeLeft = SlotMachineSystem.FreeDrawsLeft();
                // 【2026-10-10 主人拍板】面板余额显示战斗内金币（抽奖真扣的就是它，不再是另一套抽奖币）
                // 【2026-10-19 主人拍板】定向不吃免费：第二个参数永远传原价
                BattleEntryDraftPanel.Show(freeLeft > 0 ? 0 : price, focusPrice,
                    cats, currentGold,
                    c => { picked = c; choice = 1; },
                    () => choice = 2, freeLeft);

                // 【防卡死兜底】面板构建失败（缺节点 / 缺图）时不会展开 —— 玩家看到的就是
                // 「画面冻住、卡牌没加载出来」，只能退游戏白扣体力（2026-10-18 玩家反馈）。
                // 3 秒还没开就不再冻场干等 300 秒：报错 + 提示，跳过这一拍
                //（yield break 走 finally：收面板 + 还原 UnitsCanAct，战斗恢复）。
                float openGuard = 0f;
                while (!BattleEntryDraftPanel.IsLotteryOpen && openGuard < 3f)
                {
                    openGuard += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (!BattleEntryDraftPanel.IsLotteryOpen)
                {
                    Debug.LogError("[BattleManager] 中途抽奖面板 3 秒内没弹出来（构建失败），跳过本拍抽奖，不再冻场");
                    UIManager.Instance?.ShowToast("抽奖面板没加载出来，已跳过这次抽奖");
                    yield break;
                }

                // 【2026-10-08 主人拍板】引导局**不催**：面板一弹出就把倒计时冻住（引导三拍都走这里），
                // 玩家看清楚自己抽到了什么再点「继续」。正式关照常跑那 30s 总预算。
                // 后面 WaitForContinue 里也有同一道判定，保证整段引导都不解冻。
                if (IsTutorialRun)
                    BattleEntryDraftPanel.Instance?.SetCountdownPaused(true);

                if (!string.IsNullOrEmpty(guideText) && BattleEntryDraftPanel.Instance != null)
                    TutorialHintUI.Ensure().ShowHard(guideText, BattleEntryDraftPanel.Instance.NormalButtonRect);

                float guard = 0f;
                while (choice == 0 && guard < 300f)
                {
                    guard += Time.unscaledDeltaTime;
                    yield return null;
                }
                TutorialHintUI.Instance?.Hide();

                // 【2026-10-06 主人拍板】引导三拍（装备→佣兵→技能）靠「本局累计抽数」定位序，
                // 玩家这一拍直接点「继续」（或倒计时走完）不抽 → 定序**不走格**，下一拍就重复出同一类
                //（主人报的正是「第二次没抽，第三次抽就抽出佣兵了」）。
                // → 引导局这一拍替他补抽一次，把定序推回正轨；**正式关一律不帮忙**
                //（主人原话「正式关就不要帮忙抽了」——正式关等权随机，本就没有定序可错）。
                if (choice == 2 && OneDrawPerBeat)
                {
                    var autoTarget = SlotMachineSystem.ResolveCategory(cats);
                    int autoCost = freeLeft > 0 ? 0 : price;
                    if (currentGold < autoCost)
                    {
                        // fail closed：不静默跳过，报出来让主人看见「引导三拍的钱不够了」
                        Debug.LogError($"[BattleManager] 引导补抽失败：局内金币不足" +
                                       $"（需 {autoCost}，现有 {currentGold}），本拍定序不会推进");
                    }
                    else
                    {
                        int autoBefore = SlotMachineSystem.DrawIndex;
                        yield return CoInstantPick(autoTarget, autoCost);
                        Debug.Log($"[BattleManager] 引导补抽：玩家这一拍没抽，已自动抽一次（{autoTarget}）" +
                                  $"　抽数 {autoBefore} → {SlotMachineSystem.DrawIndex}");
                    }
                }

                if (choice == 1)
                {
                    // 每轮重算可抽类型：上一抽可能把技能槽 / 佣兵位占满（与 CoStageEntryDraft 同款）
                    cats = SlotMachineSystem.AvailableCategories();
                    if (cats.Count == 0)
                    {
                        Debug.LogError("[BattleManager] 抽奖池被上一抽抽空，中途抽奖收面板开打");
                        break;
                    }

                    // null = 点的是随机；有值 = 点的是定向
                    var target = picked.HasValue ? picked.Value : SlotMachineSystem.ResolveCategory(cats);
                    // 【2026-10-19 主人拍板】免费次数只惠及随机抽（null）；定向永远按价扣币、不消耗免费额度
                    int cost = !picked.HasValue && freeLeft > 0 ? 0
                             : (picked.HasValue ? SlotMachineSystem.FocusPrice(picked.Value) : price);
                    // 与开局抽奖同口径：这里只查余额（按各自币种），真扣款等 CoInstantPick 确认结果能生效了再做
                    if (!CanAffordDraw(picked, cost, out string shortBy))
                    {
                        UIManager.Instance?.ShowToast(shortBy + "不足");
                        // 【2026-10-26 multiDraw】连抽口径与进关抽奖一致（CoStageEntryDraft 2026-10-20 修同分支）：
                        // 余额不够回面板重试 —— 按钮按真实余额置灰 + 红字「还差 N」，玩家点「继续」才开打；
                        // 一次一抽（引导局）维持旧路径：toast 后收面板、本拍结束。
                        if (multiDraw) continue;
                    }
                    else
                    {
                        yield return CoInstantPick(target, cost);

                        if (multiDraw)
                        {
                            // 【2026-10-26 主人反馈「第二波抽奖只能抽一次」】连抽：抽完回面板，
                            // 想再抽就再抽（价格已按新抽数重算）；点「继续」/倒计时归零才收面板开打。
                            // 倒计时只解冻（接着走剩余秒数），绝不补满 —— 与进关抽奖同一份口径。
                            var contPanel = BattleEntryDraftPanel.Instance;
                            if (contPanel != null) contPanel.SetCountdownPaused(false);
                            continue;
                        }

                        // 【2026-10-06 主人拍板】抽完奖励不许自动继续（引导 ②③ 拍 + 正式关中途抽都算）：
                        // 锁抽 + 面板倒计时，等玩家点「继续」才收面板、恢复战斗。
                        choice = 0;
                        yield return WaitForContinue(true,
                            !string.IsNullOrEmpty(guideText) ? $"{RewardTip()}　点「继续」继续战斗。" : null,
                            () => choice == 2);
                        // 【2026-11-24 主人拍板】删掉点「继续」后的「继续前进」引导框（2026-10-08 旧拍板作废）：
                        // 面板收起即恢复战斗，不再额外弹提示。
                    }
                }

                // 一次一抽（引导局 / 既有调用）到这里 = 本拍结束；连抽走 continue 回面板，不会落到这
                break;
            }
        }
        finally
        {
            BattleEntryDraftPanel.Hide();
            // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
            // BattleJoystick.Instance?.SetVisible(true);
            UnitsCanAct = canActBefore;
        }
    }

    /// <summary>
    /// 「再来一次」的免费奖励：随机一类 → 老虎机走个形式 → 弹**该类型的三选一**。
    /// 不扣钱；玩家在这里才做选择，所以演出可以慢一点（JACKPOT_REVEAL_SEC）。
    /// </summary>
    IEnumerator CoJackpot(List<DraftCategory> cats)
    {
        // 【2026-10-19 主人拍板】免费老虎机排除「抽奖币」方向 —— 白送的奖励还抽回币没有意义，
        // 与「第 1 抽不安慰」同一精神；allowGold=false 时 RollCategory 只在三类里掷。
        var cat = SlotMachineSystem.RollCategory(cats, false);

        bool rolled = false;
        SlotMachineUI.Show(cats, cat, 0, () => rolled = true);
        float rollGuard = 0f;
        while (!rolled && rollGuard < 20f)
        {
            rollGuard += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!rolled)
        {
            Debug.LogWarning("[BattleManager] 老虎机没有回调，跳过本次免费奖励");
            yield break;
        }

        yield return CoPickFromCategory(cat, 0);
    }

    /// <summary>老虎机停下那一类的三选一：复用现成的 LevelUpDraftUI.Show。</summary>
    /// <param name="retry">重选次数。选中的卡没生效时允许再选一次，但最多 <c>MaxFreeRetry</c> 次，防止死循环。</param>
    IEnumerator CoPickFromCategory(DraftCategory cat, int retry)
    {
        var cards = DraftPool.BuildCards(cat);
        // 免费奖励出不了卡就安静跳过（不扣钱，没什么可退的），但要报出来
        if (cards == null || cards.Count == 0)
        {
            Debug.LogWarning($"[BattleManager] 免费老虎机出不了卡（{cat}），本次奖励作废");
            yield break;
        }

        var dir = RunDraftDirector.Instance ?? RunDraftDirector.Ensure(this);
        if (dir == null)
        {
            Debug.LogError("[BattleManager] RunDraftDirector 缺失，抽奖奖励无法生效");
            yield break;
        }

        bool picked = false;
        bool landed = false;
        // 2026-10-05：装备卡要弹「换不换」确认窗，是异步的，不能在回调里直接结算 ——
        // 这里只记下玩家选了哪张，真正的生效挪到等待循环之后（那里才能 yield）。
        DraftCard chosen = default;
        LevelUpDraftUI.Show(cards, "抽奖结果 · 选一个", card =>
        {
            if (card.IsValid) chosen = card;
            picked = true;
        }, manageFreeze: false);

        float guard = 0f;
        while (!picked && guard < 180f)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }

        if (picked && chosen.IsValid)
        {
            string msg = null;
            // 【2026-10-06 主人拍板】战力涨幅：发奖前后各取一次真值，差多少就在玩家头顶飘多少。
            // 不用 RunLoadout.ConsumeLastDelta（那是「相对上次调用」的累计，会跨次叠加）。
            int powerBefore = RunLoadout.TotalPower();
            if (chosen.Kind == DraftCardKind.Equip)
                yield return dir.CoApplyEquipCard(chosen, (o, m) => { landed = o; msg = m; });
            else
                // 与「买了就出结果」同口径：分不清成功失败就会把「槽位已满」当成获奖弹给玩家
                landed = dir.TryApplyCard(chosen, out msg);

            // 【2026-11-23】局已收尾：换装弹窗那笔已作废、不回调 done —— 当场退场，
            // 不走下面的「未生效重选」也不会把旧局装备落到新一局（_runClosed 口径同上）。
            if (_runClosed) yield break;

            // 【2026-10-13 主人拍板】免费抽同口径：详情弹窗（点任意位置关）在前，Toast 延后，防剧透
            if (landed && DraftRewardDetailUI.NeedsDetail(chosen))
                yield return DraftRewardDetailUI.CoShow(chosen);
            if (!string.IsNullOrEmpty(msg)) UIManager.Instance?.ShowToast(msg);
            if (landed)
            {
                RunLoadout.Save();
                RunDraftDirector.RefreshSkillPower();
                // 2026-10-05：免费这一抽也可能给技能，技能栏必须重建，否则新技能不上 HUD
                RunSkillBarUI.Refresh();
                // 【2026-10-06 主人拍板】战力涨了 → 头顶飘「战力 +N」+ 三档称赞；没涨就只刷数字。
                int delta = RunLoadout.TotalPower() - powerBefore;
                if (delta > 0) PlayerPowerHud.NotifyGain(delta);
                else PlayerPowerHud.NotifyPowerChanged();
            }
        }

        // 选了但没生效（槽位/背包满）：让玩家能再选一张，别白白吞掉这次免费奖励。
        // 最多重选 MaxFreeRetry 次 —— 三张全发不出去时不能一直弹下去（会死循环）。
        if (picked && !landed)
        {
            if (retry >= MaxFreeRetry)
            {
                Debug.LogWarning($"[BattleManager] 免费老虎机（{cat}）连续 {retry} 次选中的卡都没生效，放弃本次奖励");
                yield break;
            }
            Debug.LogWarning($"[BattleManager] 免费老虎机选中的卡未生效（{cat}），重选第 {retry + 1} 次");
            yield return CoPickFromCategory(cat, retry + 1);
        }
    }

    /// <summary>免费老虎机「选中的卡没生效」时最多重选几次。0 = 不重选。</summary>
    const int MaxFreeRetry = 1;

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
            if (!IsFormalMainRun && !IsEndlessRift)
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
    /// 【2026-10-31 主人报「战斗胜利后没有获得奖励」】非无限裂隙模式跳过宝箱链后，
    /// 把原来<b>只有宝箱才发</b>的 Boss 关钻石补上（宝箱链 <see cref="StageClearRewardDirector"/> 的
    /// CoReward 被整条跳过，不补这一手就是「算完即扔」）：
    /// Boss 关钻石 <see cref="StageClearRewardDirector.BossChestDiamond"/> → ResourceWallet（跨局货币）。
    /// <para>【2026-10-31 主人拍板「没有任务通关金这个」】原来宝箱里的 bonusGold 不再补 ——
    /// 通关的金币产出只有 <see cref="StageGoldDefs"/> 那条关卡金（BeginRewardSequence 累进
    /// <c>_runStageGoldPending</c> → <see cref="GrantPendingStageGold"/> 发放）。
    /// 装备同样不发（「不给装备，奖励按数据走」）：调用方抽出来的 rewards 不折金、不进背包。</para>
    /// 入账时机必须早于 <see cref="FinishStageAfterPortalReached"/> 里的 PersistBattleGold —— 那一步才落盘。
    /// </summary>
    void GrantStageClearDiamondWithoutChest()
    {
        if (currentStage != null && currentStage.type == StageType.Boss
            && StageClearRewardDirector.BossChestDiamond > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond,
                StageClearRewardDirector.BossChestDiamond, save: false, notify: false);
            // 【2026-11-29 主人「结算界面显示了钻石就不要单独再加 toast 获得钻石」】
            // 删掉原来的 GlobalToastUI.Show($"Boss 关 钻石 +N")：同一笔钻石已在结算奖励格显示，
            // 再弹 toast 重复。入账与奖励格照旧，只去掉这条独立播报。
            // 【2026-11-24 主人拍板「Boss 钻石也按奖励发放」】跳过宝箱链也要进胜利奖励格
            RunStats?.AddActivityReward("钻石", StageClearRewardDirector.BossChestDiamond,
                CommonIconSprites.Load("icon_diamond_blue"));
        }
    }

    /// <summary>
    /// 【2026-10-22 主人拍板】正式关去宝箱后直接开门：与 StageClearRewardDirector 的开门段同款
    ///（PortalGate.Open + NotifyChuanSongMenOpened），门开不出来也不锁死玩家 —— 报错后直接走通关结算。
    /// 【2026-10-22 主人拍板 v4.1】退役：正式关不再开传送门（BeginRewardSequence 直调
    /// FinishStageAfterPortalReached）。本函数与宝箱链/传送门行走链保留不删（下线≠删除）。
    /// </summary>
    void OpenClearPortalDirect()
    {
        var gate = PortalGate.Open(BattleUI.Instance != null ? BattleUI.Instance.transform : null);
        if (gate != null)
        {
            NotifyChuanSongMenOpened(gate);
            return;
        }
        Debug.LogError("[BattleManager] 传送门没开出来（PortalGate.Open 返回空，详见其上一条报错），直接走通关结算");
        FinishStageAfterPortalReached();
    }

    /// <summary>
    /// 门开了（<see cref="PortalGate"/> 已挂到 BattleUI 下）：把要进门的队伍记下来，全员朝右走进门。
    /// <para>【2026-10-11 主人拍板】门是 UI 节点但代表世界位置：进门判定用 <c>PortalGate.WorldEnterX</c>，
    /// 玩家先走、佣兵隔一个身位跟着进，每人进门各播一次传送特效（见 <see cref="TickPortalWalkIn"/>）。</para>
    /// </summary>
    public void NotifyChuanSongMenOpened(PortalGate gate)
    {
        _portalGate = gate;
        _chuanSongMen = null;          // 场景旧门不再参与流程
        _portalActive = gate != null;
        _heroEnteredPortal = false;
        _heroEnteredAt = 0f;
        _portalOpenedAt = Time.unscaledTime;
        _portalEntered.Clear();
        _portalParty.Clear();

        if (_portalActive)
        {
            if (hero != null) _portalParty.Add(hero);
            var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
            if (mercs != null)
            {
                for (int i = 0; i < mercs.Count; i++)
                    if (mercs[i] != null) _portalParty.Add(mercs[i]);
            }
            float gateX = gate.WorldEnterX;
            if (!float.IsNaN(gateX)) ExtendCameraMaxX(gateX + 3f);
        }

        // 让英雄/佣兵继续向右走向传送门
        UnitsCanAct = true;
        isInBattle = true; // Update 里检测走近传送门需要跑
        // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
        // BattleJoystick.Instance?.SetVisible(true);
        if (hero != null)
        {
            hero.Face(1);
            if (hero.rb != null)
                hero.rb.velocity = new Vector2(Mathf.Max(0.4f, hero.attr != null ? hero.attr.GetAttr(AttrType.MoveSpeed) : 1.2f), 0f);
        }
    }

    /// <summary>
    /// 门开着的时候每帧看队伍走到哪了：谁跨过门中心 → 播一次传送特效 + 藏起来；
    /// 玩家进了之后再等佣兵（最多 <see cref="PortalMercWaitTimeout"/> 秒）→ 全员进完走通关结算（黑屏 → 关卡界面）。
    /// </summary>
    void TickPortalWalkIn()
    {
        float gateX = _portalGate.WorldEnterX;
        if (float.IsNaN(gateX))
        {
            // 门挂不到 Canvas / 拿不到世界坐标时不能把玩家锁在门口：3s 后报错并直接结算。
            if (Time.unscaledTime - _portalOpenedAt >= 3f)
            {
                Debug.LogError("[BattleManager] 传送门的世界坐标一直算不出来（门没挂上 Canvas？），3s 后直接走通关结算");
                FinishStageAfterPortalReached();
            }
            return;
        }

        for (int i = 0; i < _portalParty.Count; i++)
        {
            var u = _portalParty[i];
            if (u == null || u.isDead || _portalEntered.Contains(u)) continue;
            if (UnitBase.GetCombatX(u) < gateX - PortalGate.EnterTolerance) continue;

            _portalEntered.Add(u);
            _portalGate.PlayEnterEffect(u.transform.position);
            PortalGate.SetUnitVisible(u, false);
            if (u == hero)
            {
                _heroEnteredPortal = true;
                _heroEnteredAt = Time.unscaledTime;
            }
            Debug.Log($"[BattleManager] {u.name} 进门 x={UnitBase.GetCombatX(u):F2} 门X={gateX:F2}");
        }

        // 玩家阵亡 / 不在场时不可能进门 —— 别把流程卡死，按「已进」起算收尾计时。
        if (!_heroEnteredPortal && (hero == null || hero.isDead))
        {
            _heroEnteredPortal = true;
            _heroEnteredAt = Time.unscaledTime;
        }

        if (!_heroEnteredPortal) return;

        bool allIn = true;
        for (int i = 0; i < _portalParty.Count; i++)
        {
            var u = _portalParty[i];
            if (u == null || u.isDead || u == hero) continue;
            if (!_portalEntered.Contains(u)) { allIn = false; break; }
        }

        if (allIn || Time.unscaledTime - _heroEnteredAt >= PortalMercWaitTimeout)
            FinishStageAfterPortalReached();
    }

    /// <summary>
    /// 新一局 / 新一关 / 通关结算：把传送门整体收掉，并把进过门的单位**重新显示出来**
    /// （进门时只关了渲染，逻辑还在 —— 不还原的话下一关玩家和佣兵就是隐形的）。
    /// </summary>
    void ResetPortalGateState()
    {
        for (int i = 0; i < _portalParty.Count; i++)
        {
            var u = _portalParty[i];
            if (u != null) PortalGate.SetUnitVisible(u, true);
        }
        if (_portalGate != null)
        {
            _portalGate.Close();
            _portalGate = null;
        }
        _chuanSongMen = null;
        _portalParty.Clear();
        _portalEntered.Clear();
        _heroEnteredPortal = false;
        _heroEnteredAt = 0f;
        _portalOpenedAt = 0f;
    }

    // 【2026-10-11】旧 PlayPortalEnterVfxOnce 已删：进门特效的唯一出口是 PortalGate.PlayEnterEffect
    // （玩家 / 佣兵各播一次，原来那个「只播一次」的写法和主人「佣兵进也要播」的要求冲突）。

    /// <summary>走进 chuansongmen 后：写档 → 结算 → 选关/回城</summary>
    public void FinishStageAfterPortalReached()
    {
        if (_stageCleared) return;
        _stageCleared = true;
        // 【2026-10-15 主人拍板】引导局传送门出口：全员进门 → 引导撤离结算（BattleSettlement → 回城），
        // 不进下面的正常关清场链（不发关卡奖励 / 不推进章节 / 不演选关）。
        if (_tutorialPortalPending)
        {
            _tutorialPortalPending = false;
            ResetPortalGateState();
            isInBattle = false;
            UnitsCanAct = false;
            if (hero != null && hero.rb != null) hero.rb.velocity = Vector2.zero;
            ClearAllMonsters();
            TriggerTutorialEvacuateWithSettlement();
            return;
        }
        // 门收掉 + 进过门的单位重新显示（不还原的话下一关玩家/佣兵是隐形的）
        ResetPortalGateState();
        // 2026-10-06 主人拍板：真正通关一关 → 阵亡过的佣兵养回 30% 血（防 20% 血进场的死亡螺旋）。
        // 挂在「通关」而不是「加载下一关」上：反复重打同一关不会白刷恢复。
        RunLoadout.TickFallenMercsStagePassed();
        // V3.0 压力阀：把本关通关血量喂给下一关（连续轻松通关 → 下一关多一波）
        float clearMaxHp = hero != null && hero.attr != null ? hero.attr.GetAttr(AttrType.MaxHp) : 0f;
        Planner?.NotifyStageResult(false, clearMaxHp > 0f ? hero.currentHp / clearMaxHp : 1f);
        isInBattle = false;
        UnitsCanAct = false;

        if (hero != null && hero.rb != null) hero.rb.velocity = Vector2.zero;

        // 【2026-11-25 主人拍板「抽奖币要清空，下回进的时候重新发」】每关通关即清空抽奖币池：
        // 本关打完 = 本关资源到此为止，下一关（或回城后再进）由 GrantRunStarterGold 重新发启动金。
        // ⚠【2026-11-25 主人拍板「无限关卡不要清空」】唯一例外 = 无限裂隙：整次进本算一局，
        //   层与层之间按现值结转（resetPool:false），撤离/死亡出本才清（EndRunLoadout 那条）。
        PersistBattleGold(resetPool: !IsEndlessRift);
        // 【2026-11-24 主人报「弹胜利界面时没有显示天赋石道具」】胜利结果界面读 RunStats.TalentGained，
        // 该字段原本只在局末 FillSettlementSnapshot（Death.cs:538）赋值 → 通关先播的胜利界面恒 0 不出格。
        // 与金币同口径，此处提前按钱包快照差补一次；局末 FillSettlementSnapshot 会重算同值，幂等无副作用。
        var victorySaveData = SaveSystem.Instance?.Data;
        if (victorySaveData != null)
            RunStats.TalentGained = Mathf.Max(0, victorySaveData.talentPoints - _talentAtRunStart);
        // 冒险页「获得奖励」弹窗：主线小关首次通关记一条本关实际掉落。
        // 必须夹在 PersistBattleGold（关卡金先进 GoldEarned）与 OnStageComplete（写 clearedStages）之间，
        // 否则首通判定/金币差值都会少一笔（见 RecordStageRewardNoticeIfFirstClear）。
        RecordStageRewardNoticeIfFirstClear();
        // 【2026-11-22 宠物功能引导】整数制关 3（精英）正式主线首次通关 → 落一个 pending，回城消费：
        // 开冒险页 + 前台小姐告知「宠物功能已开启」+ 引导上阵/喂养。判定只认正式主线关 3，
        // 其它玩法（裂隙/竞技场/活动本）不触发；一次性标记写在存档，不重播。
        // ⚠ 必须早于 OnStageComplete()——那一步会把 currentStageIndex 推进到下一关，判据会失效。
        if (IsFormalMainRun && NormalOnlyContentAllowed(BattleDifficulty))
        {
            var guideCm = ChapterManager.Instance;
            if (guideCm != null && guideCm.currentChapter == 1 && guideCm.currentGrand == 1
                && guideCm.CurrentSubIndex0 == 2)
                PetFeatureGuide.MarkDogRescueCleared();
        }
        // 【2026-11-22 动态难度】过关推进橡皮筋：清本关失败数 + 判定缓坡/陡坡（真源 AdaptiveDifficulty）。
        // ⚠ 必须在 OnStageComplete() 之前——那一步会推进 currentStageIndex，key 会变成下一关。
        AdaptiveDifficulty.OnStageCleared();
        ChapterManager.Instance?.OnStageComplete();

        int ch = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : CurrentChapter;
        Analytics.StageEnd(ch, currentStage != null ? currentStage.stageIndex : 0, true,
            (double)(Time.unscaledTime - _battleStartTime)); // 埋点：关卡通关（胜利）
        // 【2026-11-13 主人拍板】冒险日志碎片合成整体下线：原先这里按章号概率投放
        // 森林残页 / 公会密函 / 裂隙碎片（AdventureLogFragments.TryDropOnStageClear），已整段移除，
        // 通关不再产出任何日志碎片。方法保留在 AdventureLogFragments 里便于回退，但不得再启用。

        // 通关结算交给模式：核心不需要知道一共有几种玩法、各自发什么、之后去哪。
        if (Mode == null)
        {
            Debug.LogError("[BattleManager] 通关结算失败：Mode 为空（本局不是从 StartNewRun 开始的？）");
            return;
        }
        // 【2026-10-24 主人拍板】正式关卡/支线岛/活动副本（金币/徽记）先播「战斗结果」界面再进各自结算；
        // 无限裂隙不播（每层通关即有累计奖励，直接走 SettleEndlessStageClear 续层链）。
        // 界面播完（或点击跳过）才走模式结算；引导局在进本函数前已分流，永远到不了这里。
        // 【2026-10-25 主人拍板】胜利结果界面改版：奖励区展示本局自动领取的宝箱奖励（RunStats 数据源），
        // 点【确定】/点任意处 → 走 Mode.SettleStageClear → 回冒险界面链照旧。
        // 【2026-10-29 主人报「没有获得奖励，应该有金币什么的」】结果界面奖励格数据源 = RunStats，
        // 但展示字段 GoldGained 只在局末 FillSettlementSnapshot（BattleManager.Death.cs）才从
        // GoldEarned 拷贝 —— 普通关通关走本链路（先播结果界面再 Mode.SettleStageClear），
        // 那之前从不填它 → 结果界面奖励区永远空格。此刻关卡金已入 GoldEarned（上面
        // PersistBattleGold → GrantPendingStageGold 先入账），这里提前拷一次给结果界面展示；
        // 局末 FillSettlementSnapshot 会重算同值，幂等无副作用。装备格走 EquipGains 实时记录，不受影响。
        RunStats.GoldGained = RunStats.GoldEarned;
        // 竞技场挑战（2026-10-30 主人拍板「竞技场真战斗」）：先落「赢」结算（ArenaRules.ApplyBattleOutcome：
        // 换位+积分+金币 WinGold 照发+200【2026-10-30 16:45 拍板恢复】+战力+5%），
        // 积分格+金币格随胜利面板（原面板）一并展示；
        // 结算必须先于播结果界面（积分格需要 pts），故从 ArenaBattleMode.SettleStageClear（只回城）前移到统一门。
        if (Mode.Id == BattleModeId.Arena)
        {
            ArenaBattleSkip.Restore();   // 跳过加速跑到结算即恢复（timeScale=1，防带进结果演出/回城）
            BattleResultScreen.Show(true, RunStats, () => Mode.SettleStageClear(this), true, SettleArenaVictoryCells());
        }
        else if (Mode.UsesBattleResultScreen)
        {
            // 【2026-11-12 主人拍板「战斗结果界面加下一关」】主线 Normal 同章有下一关 → 并排【下一关】钮：
            // · 守卫 TrySpendStaminaForNextStage：点下一关先扣体力（一关一扣，与冒险页进本同价同扣点）；
            //   不足弹 StaminaConfirmPopup（购买走顶条同链 ResourceAdRewards.TryClaimStamina，阶梯
            //   「每日 2 免费 → 2 广告 → 50 钻 → 100 钻 → 封顶」已含广告档 —— 主人拍板「以后接了广告
            //   先看广告」天然满足）；拦下时结果界面不销毁，买完再点。
            // · 放行后 ContinueToNextStageInPlace：不回城，黑底字幕过场直进下一关（全新一局、职业继承）。
            // · 章末（整篇打完）/ 其它模式不传 → 只有【确定】= 原回城链零改动；失败路径不受影响（只有返回）。
            // · onRewardsShown：主人拍板「奖励展示完再弹」升级窗（LevelUpPopup.FlushPending，996 盖 985）。
            // 【2026-11-19 主人拍板】通关「清」照做，但时机 = 关掉本关后（点确定回城 / 点下一关直进），
            // 由 EndRunLoadout() 完成（EndRunAndReturnToTown:3243 / ContinueToNextStageInPlace:3134 都会调）。
            // 胜利面板开着期间不清 RunLoadout：否则 BattleUI.UpdateRunSkillSlots 读 RunLoadout.IsActive=false
            // 把底部 4 个技能槽画成空槽，本局抽到的盾技能看着像丢了（主人 11-19 报）。
            // 续局功能已整体下线、StartNewRun 开战前统一清档，面板期间留档不会带进新局。
            // 中断快照仍在这里清（金币已 Persist 入账，留快照会被崩溃恢复重复入账，
            // 同 ContinueToNextStageInPlace ① 段口径）；NoteStageProgress 有 IsActive 守卫会 no-op 不重落盘。
            BattleStateSaver.Instance?.ClearBattleState();
            bool canNext = Mode.Id == BattleModeId.Normal && HasChapterNextStageForSettlement();
            // 【2026-11-27 主人拍板】结算界面下方的「新功能开启」清单：只在主线 Normal 算，
            // 支线岛/活动副本/竞技场不解锁任何功能，不占屏。文案与门槛同源（FeatureUnlock 唯一真源）。
            string unlockText = Mode.Id == BattleModeId.Normal && ChapterManager.Instance != null
                ? FeatureUnlock.NewlyUnlockedText(RunStats.Chapter,
                    ChapterManager.Instance.currentStageIndex, BattleDifficulty)
                : null;
            if (canNext)
                BattleResultScreen.Show(true, RunStats, () => Mode.SettleStageClear(this),
                    true, null, false,
                    ContinueToNextStageInPlace,
                    TrySpendStaminaForNextStage,
                    () => { LevelUpPopup.FlushPending(); PetFeatureGuide.ShowUnlockToastOnVictory(); },
                    unlockText);
            else
                BattleResultScreen.Show(true, RunStats, () => Mode.SettleStageClear(this),
                    true, null, false, null, null,
                    () => { LevelUpPopup.FlushPending(); PetFeatureGuide.ShowUnlockToastOnVictory(); },
                    unlockText);
        }
        else
            Mode.SettleStageClear(this);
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
            // 【2026-10-25 主人拍板「做分享和推广（好评引导）」】章末通关 → 回城后弹一次好评引导
            // （每日最多一次，判重/判链接在 TapTapRatePopup 内部；消费点 = TownHubController.Start）。
            TapTapRatePopup.PendingPrompt = true;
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
            enchant = (RunStats != null ? RunStats.EnchantStoneDelta : 0) - _stageEnchantAtStart,
            mats = (RunStats != null ? RunStats.DecomposeMatDelta : 0) - _stageMatsAtStart,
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

        // 【2026-11-02 主人拍板「每 10 层一个保存点」】存档点 = 大 BOSS 层（10 的倍数）；
        // 精英层（5 的倍数非 10，2026-11-14 固定排布）只当节奏爆点、不存。条件用 IsEndlessSaveStage，不是 isBoss。
        // 先存再播提示：提示说「已保存」就必须真的已经写盘。
        bool savedHere = GameConfig.IsEndlessSaveStage(stage);
        if (savedHere) EndlessRiftCheckpoint.Save(stage);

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

    /// <summary>
    /// 【2026-11-02 晚·主人拍板「都可以」】保存点通关的全屏金光（0.7s 半波：亮起 → 熄灭）。
    /// 纯代码建树（铁律 3，不改预制体）：临时一棵 Canvas + 全屏 Image，播完整棵销毁。
    /// 🔴 raycastTarget = false —— 全屏特效绝不挡点击；层级压在获得弹窗(905)之下，
    /// 弹窗弹出时金光正好在亮峰，两层叠出「金光里领奖」的里程碑感。
    /// </summary>
    IEnumerator CoCheckpointFlash()
    {
        var go = new GameObject("CheckpointFlash", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
        var canvas = go.GetComponent<Canvas>();
        // 统一出口绑相机 + 适配（AGENTS.md §4.6）；order = RewardPopup - 6 = 899，压不到弹窗
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.RewardPopup - 6);

        var imgGo = new GameObject("Flash", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        imgGo.transform.SetParent(go.transform, false);
        var img = imgGo.GetComponent<UnityEngine.UI.Image>();
        img.raycastTarget = false;                 // 🔴 特效层不接射线
        var rt = (RectTransform)imgGo.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        const float DurationSec = 0.7f;
        const float PeakAlpha = 0.5f;
        float t = 0f;
        while (t < DurationSec && img != null)
        {
            t += Time.unscaledDeltaTime;           // unscaled：结算链可能压 timeScale，演出不能被拖慢
            float k = Mathf.Clamp01(t / DurationSec);
            img.color = new Color(1f, 0.9f, 0.55f, Mathf.Sin(k * Mathf.PI) * PeakAlpha);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    /// <summary>
    /// 无限裂隙续层：过场（黑屏 + 本层映射章背景图，正好呈现换景）后重建下一层并进战。
    /// 不打关卡图（石墩）——无限裂隙的关间流程就是「打完一层 → 宝箱 → 下一层」。
    /// </summary>
    void AdvanceEndlessRiftStage()
    {
        // 【2026-11-14 主人拍板「一次进本死亡再出来算一次」】次数已在 TryConsumeEnter 进本时扣完，
        // 通关不再扣、也不再看次数；原来那道 TriesLeft<=0 保险闸会误杀「今天第 2 次进本」的续层，
        // 故整条撤掉。离本只认死亡 / 主动撤离两条路。
        EndlessRiftStage++;
        var cm = ChapterManager.Instance;
        if (cm == null)
        {
            Debug.LogError("[BattleManager] 无限裂隙续层失败：ChapterManager 为空，回城收尾");
            EndRunAndReturnToTown();
            return;
        }
        int nextStage = EndlessRiftStage;
        // 【2026-10-29 主人拍板·裂隙每层三抽改版】黑屏过场字幕显示「第 N 层」（旧版显示章名）
        StartCoroutine(CoChapterGateLoading(GameConfig.EndlessChapterForStage(nextStage), () =>
        {
            cm.StartEndlessRift(nextStage);
            if (cm.stageMap != null && cm.stageMap.Count > 0)
                cm.SelectStage(cm.stageMap[0]);
        }, $"第 {nextStage} 层"));
    }

    /// <summary>
    /// 关间：过场（黑屏 + 本章背景图，换景演出，保留）→ 直接进下一关。
    /// 【2026-10-21 主人拍板】关间流程极简化：打完一关 → 开宝箱 → 直接进下一关，全程 0 点击；
    /// 石墩关卡图（BattleStageMapUI）+ 老虎机（NextStageRouletteUI）+ 恢复关（RestStagePopupUI 流程）
    /// 三件套全部停用（停用不删除）：ShowStageSelectUI 本体、BattleManager.Stats.cs 四个死方法调用点、
    /// BattleStageMapUI / NextStageRouletteUI 代码一律原样保留，旧「关卡图 → 老虎机 → 点石墩」流程 dormant。
    /// 推进口径：availableNextStages 为单路线性恒单候选（FinishStageAfterPortalReached 里
    /// OnStageComplete 已先更新为下一关候选，时序有保证）→ 取第一个 SelectStage 进关
    /// （内部调 BattleManager.LoadStage，见 ChapterManager.SelectStage）；传参 stages 为空时也用它兜底。
    /// 候选空/null → 沿用 UIManager.ShowStageSelectUI 的既有守卫口径（UIManager.cs）：
    /// LogWarning + ClearAllMercs + ReturnToTown。
    /// </summary>
    void GoChapterGate(int chapter, System.Collections.Generic.List<StageData> stages)
    {
        StartCoroutine(CoChapterGateLoading(chapter, () =>
        {
            var cm = ChapterManager.Instance;
            var candidates = cm != null ? cm.availableNextStages : null;
            var next = (stages != null && stages.Count > 0) ? stages[0]
                     : (candidates != null && candidates.Count > 0) ? candidates[0]
                     : null;
            if (next != null)
            {
                // 【2026-10-21 主人拍板】直接进下一关（0 点击）：SelectStage 内部调 BattleManager.LoadStage
                cm.SelectStage(next);
            }
            else
            {
                // 沿用 UIManager.ShowStageSelectUI 的既有守卫口径
                Debug.LogWarning("[BattleManager] 没有下一关可选，回城");
                MercenaryManager.Instance?.ClearAllMercs();
                GameSceneManager.Instance?.ReturnToTown();
            }
        }));
    }

    /// <summary>进关卡选择界面前那次 loading 过场停留多久（秒）。要调快慢只改这一个数。</summary>
    public const float ChapterGateLoadingSeconds = 1.2f;

    /// <summary>
    /// 「黑屏 + 本章背景图」的 loading 过场（2026-10-11 主人拍板）。
    /// 关卡之间不切场景，本来不会有 loading；主人要这个过场，所以在这里显式插一次。
    /// 复用的就是切场景那套 <see cref="LoadingUI"/>（同源同款，不另造一套过场），
    /// 背景图走 `Resources/UI/loading/beijing0N`。
    /// </summary>
    /// <param name="tipOverride">
    /// 【2026-10-29 主人拍板·裂隙每层三抽改版】过场字幕覆盖文案：传了就用它（无限裂隙续层传「第 N 层」），
    /// 不传保持旧口径显示章名。背景图仍按 chapter 走 <see cref="BattleLoadingOverlay.SetChapterBackdrop"/>。
    /// </param>
    IEnumerator CoChapterGateLoading(int chapter, System.Action after, string tipOverride = null)
    {
        BattleLoadingOverlay.Show(string.IsNullOrEmpty(tipOverride)
            ? GameConfig.GetChapterMapName(chapter)
            : tipOverride);
        BattleLoadingOverlay.SetChapterBackdrop(chapter);
        BattleLoadingOverlay.SetProgress(1f);
        yield return new WaitForSecondsRealtime(ChapterGateLoadingSeconds);
        BattleLoadingOverlay.Hide();
        after?.Invoke();
    }

    /// <summary>
    /// 本局构筑收尾：死亡 / 撤离 / 回城统一走这里。
    /// 引导局走内存模式：整包丢掉，不动玩家真正的本局存档；
    /// 金币与天赋石已按阶段写回城镇存档，掉落装备本就不带出。
    ///
    /// ⚠ **局内构筑的作废出口在这里**；局内抽奖币池（currentGold）的清零出口在
    /// <see cref="PersistBattleGold"/> 的 resetPool=true 分支（2026-11-25 主人拍板
    /// 「只有装备能保留，其他的一切清空」）。
    ///   · 回城（章末选「回城」）／阵亡／撤离 → 都走本方法 → **局内构筑作废**（currentGold 里的
    ///     启动金 / 通关补贴 / 抽中金币都带不走，只有「本局真正赚到的」经 PersistBattleGold 写回）；
    ///   · 章末选「进下一章」→ <b>不走本方法</b>（`SettleNormalStageClear` 只切章，不收尾）→ **保留**。
    ///   别在别处再写第二份清零。下一局进关由 `SlotMachineSystem.GrantRunStarterGold` 重新补启动金。
    /// </summary>
    void EndRunLoadout()
    {
        // 存档残留的抽奖币字段（slotCoins）一并清空 —— 与 SlotMachineSystem.ClearRunCoins 的注释对齐；
        // 死亡 / 撤离 / 回城三条收尾都经这里（2026-11-25 主人拍板「其他的一切清空」）。
        SlotMachineSystem.ClearRunCoins();
        if (Rules.Active)
        {
            if (Rules.EnableRunDraft)
            {
                RunLoadout.EndMemoryMode();
                RunSkillBarUI.Refresh();
            }
            return;
        }
        RunLoadout.Clear();
        RunSkillBarUI.Refresh();
    }

    /// <summary>
    /// 【2026-11-12 主人拍板「战斗结果界面加下一关」】本关通关后同章还有没有下一关可直进：
    /// · 章末（整篇打完）→ false（主人拍板「章末打完回城」，判定口径 = <see cref="SettleNormalStageClear"/>
    ///   的 chapterDone：困难/噩梦判该难度自己的真通关，与 2515-2518 同款）；
    /// · ChapterManager 候选空 → false（不兜底，按钮不显示）。
    /// </summary>
    bool HasChapterNextStageForSettlement()
    {
        // 2026-11-23 主人拍板「打完章内第三关强制回城、不要下一关钮」：章内第 3 小关
        // （stageIndex==2，0 基）通关后不给下一关按钮，只留「确定」=回城。判据用 currentStage.stageIndex
        // （LoadStage 时赋值、通关过程不再变），不能用已被 OnStageComplete 推进的 currentStageIndex。
        // 仅正式主线普通难度生效（与宠物营救/引导同口径），困难/噩梦及各副本不受影响。
        if (Mode.Id == BattleModeId.Normal && IsFormalMainRun
            && NormalOnlyContentAllowed(BattleDifficulty)
            && currentStage != null && currentStage.stageIndex == 2)
            return false;

        var data = SaveSystem.Instance?.Data;
        bool chapterDone = data != null
            && (BattleDifficulty > 0
                ? data.HasTrulyClearedChapterAtDiff(CurrentChapter, BattleDifficulty)
                : data.HasTrulyClearedChapter(CurrentChapter));
        if (chapterDone) return false;
        var cm = ChapterManager.Instance;
        return cm != null && cm.availableNextStages != null && cm.availableNextStages.Count > 0;
    }

    /// <summary>
    /// 【2026-11-12 主人拍板「体力一关一关扣；不足提示是否钻石购买，以后接了广告先看广告」】
    /// 【下一关】点击守卫（BattleResultScreen 在本界面存活期调用）：体力够 → TrySpendForAdventure 扣
    /// （与冒险页进本同价同扣点 = StaminaSystem.ADVENTURE_COST）返回 true；不足 → 弹 StaminaConfirmPopup
    /// （口径照 AdventureUI.Interaction.ShowStaminaLackPopup：当前体力/持有钻石/档位现算，确认键 =
    /// ResourceAdRewards.TryClaimStamina 顶条同链 —— 阶梯「每日 2 免费 → 2 广告 → 50 钻 → 100 钻 → 封顶」
    /// 已含广告档，接广告后自然先看广告）返回 false 拦下（结果界面不销毁，领取成功后玩家再点一次下一关）。
    /// </summary>
    bool TrySpendStaminaForNextStage()
    {
        if (StaminaSystem.TrySpendForAdventure()) return true;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            GlobalToastUI.Show("体力不足");
            return false;
        }
        ResourceAdRewards.EnsureDay(data);
        var kind = ResourceAdRewards.ResolveClaimKind(
            data.adStaminaClaimCount, ResourceAdRewards.StaminaFreePerDay, out int price);
        string tier;
        if (kind == ResourceAdRewards.ClaimKind.Free)
            tier = "本次免费领 " + ResourceAdRewards.StaminaPerAd + " 体力";
        else if (kind == ResourceAdRewards.ClaimKind.Ad)
            tier = AdKillSwitch.AdsOff
                ? "广告维护中，请稍后再试"
                : "看广告领 " + ResourceAdRewards.StaminaPerAd + " 体力";
        else if (kind == ResourceAdRewards.ClaimKind.Diamond)
            tier = "花 " + price + " 钻领 " + ResourceAdRewards.StaminaPerAd + " 体力";
        else
            tier = "今日补给已达上限\n（可等体力自然回复）";

        string body = "进本需 " + StaminaSystem.ADVENTURE_COST + " 体力，当前 " + StaminaSystem.Current
                    + "/" + StaminaSystem.Max
                    + "\n持有钻石 " + ResourceWallet.Get(data, ResourceWallet.ResourceType.Diamond)
                    + "\n体力补给：" + tier;
        StaminaConfirmPopup.Show("体力不足", body, "购买体力", () => ResourceAdRewards.TryClaimStamina());
        return false;
    }

    /// <summary>
    /// 【2026-11-12 主人拍板「点了下一关后直接从黑底字幕开始 不用回城再进」】战斗结果界面【下一关】出口：
    /// 战斗场景内完成「整局清账 → 全新一局重置（职业继承）→ 黑底字幕过场 → LoadStage 下一关」，
    /// 全程不回城不切场景。
    ///
    /// · 清账段 = <see cref="EndRunAndReturnToTown"/> 前半段（装备/佣兵/构筑/中断快照全清，不调 ReturnToTown）；
    /// · 金币池 resetPool:true = 局末清账口径（2026-11-25 起本关通关那一刻 PersistBattleGold 已清 0，
    ///   这里再清一次是幂等兜底，防抽奖币池跨关结转刷钱，见 PersistBattleGold 注释）；
    /// · 重置段照抄 <see cref="StartNewRunInternal"/>（BattleManager.cs 92-153 / 176-191）可重入片段 ——
    ///   不整条调它：那条路会 BuildChapter 重建章图 + FirstUnclearedStageIndex0 重定位 + 读 AdventureUI
    ///   Pending 标志，正是 2026-10-24 停用 GoChapterGate 的反面坑；⚠ 改 StartNewRunInternal 的重置清单
    ///   时必须同步本方法（注释锚定）；
    /// · 职业继承 = 存档 selectedPlayerJobId（PlayerJobDefs.ApplyForBattle / RunLoadout.BeginNew(GetSelected)），
    ///   清账链不碰它 —— 「重新打不继承上一关数据，但选的职业继承」天然成立；
    /// · 体力已在守卫 TrySpendStaminaForNextStage 扣过（点击瞬间），这里不再扣；
    /// · 守卫失败（非主线/无候选）一律 LogError + 走回城收尾，不静默不兜底（AGENTS §4）。
    /// </summary>
    public void ContinueToNextStageInPlace()
    {
        if (Mode == null || Mode.Id != BattleModeId.Normal)
        {
            Debug.LogError("[BattleManager] 下一关直进：非主线模式误入（只服务主线 Normal），回城收尾");
            EndRunAndReturnToTown();
            return;
        }
        var cm = ChapterManager.Instance;
        StageData next = cm != null && cm.availableNextStages != null && cm.availableNextStages.Count > 0
            ? cm.availableNextStages[0]
            : null;
        if (next == null)
        {
            Debug.LogError("[BattleManager] 下一关直进：无下一关候选（章末不应显示按钮），回城收尾");
            TownHubController.PendingOpenAdventure = true;
            AdventureUI.PendingOpenAdventureDifficulty = BattleDifficulty;
            EndRunAndReturnToTown();
            return;
        }

        // ── ① 局末清账（EndRunAndReturnToTown 前半段，不回城）──
        _runClosed = true;
        // 【2026-11-23 主人报「上个战斗抽奖完了后出现替换界面，点下一关的时候能带到下一关替换上装备」】
        // 换装弹窗是 DDOL 独立 Canvas，原地换关不自关；与 EndRunAndReturnToTown 同一出口收掉，
        // 并把这笔抽奖作废（CloseIfOpen 语义见 EquipReplaceConfirmUI）—— 绝不把旧局装备落进新一局。
        EquipReplaceConfirmUI.CloseIfOpen();
        // 换人弹窗同为 DDOL 独立 Canvas：原地换关不自关，作废本次抽奖，别把旧局这次换人带进新一局。
        MercReplaceConfirmUI.CloseIfOpen();
        BattleBagSystem.Instance?.ClearRunEquipment();
        MercenaryManager.Instance?.ClearAllMercs();
        MercHireSession.ClearHired();
        EndRunLoadout();
        // 中断快照一并清（同 EndRunAndReturnToTown 2915-2917：金币已 Persist 落盘一次，快照不清
        // 会被崩溃恢复重复入账）
        BattleStateSaver.Instance?.ClearBattleState();

        // ── ② 局末金币清账：写回本局获得 + 抽奖币池清零（resetPool:true，2026-11-25 口径）──
        PersistBattleGold(resetPool: true);

        // ── ③ 新一局重置（照抄 StartNewRunInternal 92-153：去掉 Mode 重建 / parked 判定 / BuildChapter）──
        StopBattleSpawnCoroutines();
        // 原地换关不切场景，清掉上一关残留的进关文字横幅
        BattleAmbienceBanner.ClearForNewStage();
        StageModeTable.ResetRun();
        Planner?.ResetPressure();
        currentGold = 0;
        _goldAtRunStart = 0;
        _runStageGoldPending = 0;
        _runStagesCleared = 0;
        _earnedPaidGold = 0;
        var runData = SaveSystem.Instance?.Data;
        _enchantAtRunStart = runData != null ? runData.enchantStones : 0;
        _matsAtRunStart = runData != null ? runData.decomposeMats : 0;
        _talentAtRunStart = runData != null ? runData.talentPoints : 0;
        _stageQuestGoldGranted = false;
        _defeatedMonsterKills = 0;
        RunStats.Reset();
        BattleSideHud.Instance?.ResetKillTotal();
        RunStats.Chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        {
            var save = SaveSystem.Instance?.Data;
            string pn = save != null && !string.IsNullOrEmpty(save.playerDisplayName)
                ? save.playerDisplayName : "冒险者";
            RunStats.EnsureAlly(BattleRunStats.PlayerMvpKey, pn);
        }
        tempBuffs.Clear();
        _stageCleared = false;
        _portalActive = false;
        _rewardSequenceStarted = false;
        ResetPortalGateState();
        UnitsCanAct = false;
        AllowMonsterMapEnter = false;
        isAutoBattle = false;
        MonsterAttackStyleTable.Reload();
        ResetPlayerSkillGcd();
        PrimePlayerSkillOpeningCooldowns();
        Hero.Instance?.attr?.ClearTimedBuffs();
        ResetMpForNewStage();
        MercenaryManager.Instance?.ClearAllMercs();
        ClearBattlePets();
        allyUnits.RemoveAll(u => u == null || u is Mercenary);
        HidePortal();
        EnsureRewardDirector();
        StageClearRewardDirector.Instance?.CacheSceneRefs();
        StageClearRewardDirector.Instance?.HideClearProps();
        EnsurePortalAnimatorReady(endPoint);
        if (hero == null)
            hero = Hero.Instance != null ? Hero.Instance : FindObjectOfType<Hero>();
        if (hero == null)
        {
            Debug.LogError("[BattleManager] 下一关直进失败：找不到 Hero，回城收尾");
            EndRunAndReturnToTown();
            return;
        }
        if (!allyUnits.Contains(hero))
            allyUnits.Add(hero);
        try
        {
            hero.InitNewRun();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[BattleManager] 下一关直进 hero.InitNewRun 异常（继续开战）: {e}");
        }
        // 【2026-11-26 主人报「换关进战场狗没跟着」】StartNewRun 有 DeployDeployedPet，下一关直进漏了；
        // 清掉旧狗后按同一出口重新生成，狗跟队伍一起进场、InitPet 满血重开。
        DeployDeployedPet();

        // ── ④ 职业武器（存档职业=继承）+ 倍率归位 + 全新构筑/启动金（EndRunLoadout 已清 → BeginNew）──
        if (BattleBagSystem.Instance != null)
        {
            PlayerJobDefs.ApplyForBattle();
            if (!Rules.SkipStarterWeaponFallback
                && BattleBagSystem.Instance.GetEquippedInLogicalSlot(EquipSlotType.MainHand) == null)
            {
                if (BattleBagSystem.Instance.EnsureStarterWeapon())
                    hero.RecalcAttr();
            }
        }
        runGoldGainMul = 1f;
        runMonsterAtkSpeedMul = 1f;
        runAllyDamageTakenMul = 1f;
        ApplyChapter1RunModifiersFromSave();
        RunDraftDirector.Ensure(this).OnRunStart();
        // 【2026-11-12 修「点下一关后战斗力显示 0」】上面 EnsureStarterWeapon → EquipItem → NotifyCostumeChanged
        // 会顺手触发 PlayerPowerHud.RefreshPower，而那一刻 RunLoadout 已被 EndRunLoadout 清空（_data=null）
        // → TotalPower() 返回 0 并把「0」写进战力数字位。OnRunStart 里 BeginNew 已把新局建好，
        // 这里补一次刷新把真实战力补上（同一出口 NotifyPowerChanged，不另开一条绘制路径）。
        PlayerPowerHud.NotifyPowerChanged();

        // ── ⑤ 黑底字幕过场（复用 CoChapterGateLoading）→ SelectStage 内部调 LoadStage 直进下一关 ──
        StartCoroutine(CoChapterGateLoading(cm.currentChapter, () => cm.SelectStage(next)));
    }

    /// <summary>
    /// 【2026-10-24 主人拍板「只要打完就清」】旧 ReturnToTownKeepRun（打一关回一次保留构筑）已删：
    /// 普通关打完一律走 <see cref="EndRunAndReturnToTown"/> 整局清档，打完就清、不跨关保留。
    /// </summary>
    public void EndRunAndReturnToTown()
    {
        _runClosed = true;   // 记录点「撤离结算」也收尾（与 TriggerEvacuation 同口径）
        // 【2026-11-25 主人拍板「抽奖币要清空，下回进的时候重新发」】回城收尾再清一次局内抽奖币池。
        // 本关通关那一刻 PersistBattleGold 已清 0（见 FinishStageAfterPortalReached），这里是
        // 死亡 / 撤离 / 各玩法直接回城的幂等兜底 —— 同一口径，别再开第三条清零路径。
        currentGold = 0;
        _goldAtRunStart = 0;
        BattleEntryDraftPanel.NotifyPoolGoldChanged(0);
        BattleBagSystem.Instance?.ClearRunEquipment();
        MercenaryManager.Instance?.ClearAllMercs();
        MercHireSession.ClearHired();
        EndRunLoadout();
        // 2026-10-09 主人拍板：通关回城也要清掉中断快照，否则通关落盘的金币会在崩溃恢复时被重复入账
        // （金币已在 FinishStageAfterPortalReached → PersistBattleGold 落盘一次，快照不清 = 下次启动 SettleInterruptedRun 再追加一次）
        BattleStateSaver.Instance?.ClearBattleState();
        // 【2026-11-21 主人报「战斗结束后这个界面还带出到冒险界面」】换装确认弹窗是 DDOL 独立 Canvas，
        // 切场景不自关；收尾统一关掉它（Merc/Skill 两个获得弹窗另由抽奖面板入口关）。
        // 【2026-11-23】口径升级：本出口现在同时把这笔抽奖作废（不落装备/不折币），见 EquipReplaceConfirmUI.CloseIfOpen。
        EquipReplaceConfirmUI.CloseIfOpen();
        // 换人弹窗同为 DDOL 独立 Canvas：回城不自关，作废本次抽奖，别把旧局这次换人带出战斗。
        MercReplaceConfirmUI.CloseIfOpen();
        GameSceneManager.Instance?.ReturnToTown();
    }

    /// <summary>
    /// 把「本局已通关但还没发」的局外金币一次性发掉 —— <b>唯一的发放出口</b>。
    /// <para>2026-10-05 主人拍板「局外在结算界面才发」：通关时只累加 <see cref="_runStageGoldPending"/>，
    /// 到<b>结算这一刻</b>（死亡 / 撤离 / 通关回城三条收尾都要走 <see cref="PersistBattleGold"/>）才入账，
    /// 于是结算界面的「金币 +N」与 HUD 上真正多出来的钱是同一笔，不会出现「战斗中先涨、结算再涨一次」。</para>
    /// ⚠ 别在别处再写第二份发放 —— 多发一次就是刷金。
    /// </summary>
    public void GrantPendingStageGold()
    {
        if (_runStageGoldPending <= 0) return;
        long gold = _runStageGoldPending;
        _runStageGoldPending = 0;
        GrantRunGold(gold);   // 2026-10-18：走进账唯一出口（本局获得金币），结算「金币」栏同账
        Debug.Log($"[BattleManager] 结算发放通关奖励 金币 +{gold}（本局通过关卡累计）");
    }

    /// <summary>
    /// 【2026-10-24 主人拍板「只要打完就清」】续局（= 中断局弹窗点了继续）还原局内金币池
    /// （来源见 RunDraftDirector.RestoreRunGoldPool / RunLoadout.ConfirmResumeInterruptedRun）。
    /// _goldAtRunStart 一并抬到还原水位（续局期间抽奖基线）；局末清账（resetPool）仍按
    /// 2026-11-25 口径把池子清零 —— 续局只在「本关之内」有效，退出本关照样清空。
    /// </summary>
    public void RestoreRunGoldPool(long gold)
    {
        if (gold <= 0) return;
        currentGold = gold;
        _goldAtRunStart = gold;
        Debug.Log($"[BattleManager] 续局还原局内金币池 {gold}");
    }

    /// <summary>
    /// 【2026-11-25 主人报「一进战斗场景抽奖币不是 100」】发启动金前清池。
    /// 开局发装 PlayerJobDefs.ApplyForBattle 在 OnRunStart 之前跑，持久装备顶掉起步件的折币
    /// （ScrapEquip → GrantScrapGold → AddRunGold）先入了池，不清就叠成 100+40=140。
    /// 唯一调用点 = RunDraftDirector.OnRunStart 的 !resumed 分支（紧接着发启动金）。
    /// ⚠ 不复用 PersistBattleGold：那是局末写回出口，开局调会把本局金币重复入账。
    /// ⚠ 不刷 HUD：紧随其后的 GrantRunStarterGold → AddRunGold 会 NotifyPoolGoldChanged。
    /// 续局（resumed）不走这里——那笔由 RestoreRunGoldPool 还原，别清。
    /// </summary>
    public void ClearPoolGoldBeforeStageStart()
    {
        currentGold = 0;
        _goldAtRunStart = 0;
    }

    /// <summary>
    /// 「本局获得金币」写回城镇的<b>唯一出口</b>（每关通关 / 死亡 / 撤离 / 通关回城都会走）。
    /// <param name="resetPool"/>：是否把抽奖币池**清零**。【2026-11-25 主人拍板「只有装备能保留，
    /// 其他的一切清空」】旧口径「重置回基线 _goldAtRunStart」作废 —— 基线只加不减，退出后 HUD
    /// 抽奖币会停在启动金+补贴+击杀币的总数上，看起来像没清。
    /// 【2026-11-25】主线/副本等每关通关都传 true（本关剩余抽奖币不再结转）；
    /// <b>唯一传 false 的调用点 = 无限裂隙层间</b>（<see cref="FinishStageAfterPortalReached"/> 里
    /// <c>resetPool: !IsEndlessRift</c>，主人拍板「无限关卡不要清空」）—— 整次进本一局、逐层累积。
    /// 【2026-10-18 主人拍板「顶部的是玩家本局获得的金币」】双钱包拆分后的口径：
    ///   · 写回的是 <see cref="BattleRunStats.GoldEarned"/>（顶部 HUD 那个数）按 <c>_earnedPaidGold</c>
    ///     水位取增量 —— 逐关写回不重复入账，死亡结算时顶部看到多少城镇就多多少；
    ///   · <c>currentGold</c> 只是抽奖币池（启动金 / 通关补贴 / 抽中金币），**带不出本局**，
    ///     每次落账（resetPool=true）都清零并同步顶栏 —— 下一关由 GrantRunStarterGold 重发启动金。
    /// </summary>
    /// <summary>
    /// 【2026-11-02 改 public】支线岛等「通关结算里才发金币」的模式需要在 <see cref="EndRunAndReturnToTown"/>
    /// 之前补一次落账：统一门（<see cref="FinishStageAfterPortalReached"/>）的 PersistBattleGold 走在
    /// Mode.SettleStageClear <b>之前</b>，那之后 GrantRunGold 进 GoldEarned 的钱若不补写回，回城即丢。
    /// </summary>
    public void PersistBattleGold(bool resetPool = true)
    {
        var save = SaveSystem.Instance?.Data;
        if (save == null) return;
        // 结算才发的按关金币：必须先入账（进 GoldEarned），否则这一关的钱写不回存档
        GrantPendingStageGold();
        long owed = RunStats.GoldEarned - _earnedPaidGold;
        if (owed > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, owed, save: true, notify: false);
        else
            SaveSystem.Instance.Save();   // 与原实现同款：没有增量也落一次盘，别丢其它待存改动
        _earnedPaidGold = RunStats.GoldEarned;
        // 抽奖币池清零 —— resetPool=true 执行（主线/副本全走 true），「带不出本局」口径；
        // false = 按现值结转，只有无限裂隙层间用（「无限关卡不要清空」2026-11-25）。
        // 【2026-11-25 主人拍板「只有装备能保留，其他的一切清空」】退出本关后抽奖币归零，
        // 不再重置回 _goldAtRunStart（那会让 HUD 停在几百币，看起来像没清）。
        if (resetPool)
        {
            currentGold = 0;
            _goldAtRunStart = 0;
            BattleEntryDraftPanel.NotifyPoolGoldChanged(0);   // 顶栏抽奖币条当场归零，不留退出前数字
        }
    }

    #endregion
}
