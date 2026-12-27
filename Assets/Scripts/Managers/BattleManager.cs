using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 战斗编排器：本局状态、胜负/结算、能量与开场过场。
/// 波次规划/出怪 → <see cref="WavePlanner"/>；技能施放 → <see cref="SkillCastService"/>。
/// </summary>
public partial class BattleManager : Singleton<BattleManager>, ICombatBoundSingleton
{
    #region 场景引用与单位
    [Header("场景引用")]
    public Hero hero;
    public Transform spawnPoint;
    public Transform endPoint;
    public Transform[] monsterSpawnPoints;
    /// <summary>用户摆好的 unit 节点：所有人物/怪物挂在其下，位置即草地站立线</summary>
    public Transform unitRoot;

    public List<UnitBase> allyUnits = new List<UnitBase>();
    public List<UnitBase> monsters = new List<UnitBase>();
    public StageData currentStage;
    #endregion
    #region 生命周期与开局
    protected override void Awake()
    {
        base.Awake();
    }

    public void StartNewRun()
    {
        // 【2026-11-12 主人拍板「不要续局这个功能，中途退出一律按失败；战斗一律全新开局」】
        // 开战唯一入口先把「上一局」在盘上和内存里的东西全作废：
        // · 先补跑一次中断结算（城镇启动时 TownSceneBootstrap 已跑过则无档、幂等空转）——
        //   直接 Play 战斗场景/冷启动自动开战也能按「撤离失败」静默结算，不会把上局金币接回来；
        // · 清掉可续构筑档（技能/佣兵/势能/抽数 drawCount）与中断快照，保证 OnRunStart 必然 BeginNew、
        //   下面 parked 判定读不到 savedRun（不跳关）；
        // · 清掉 DDOL 单例里还活着的佣兵对象（同一进程回城再进本时可能没走过收尾）。
        // ⚠ 无限裂隙「每 10 层记录点」是独立玩法：它的快照由 StartNewRunInternal 里
        //   EndlessRiftCheckpoint.RestoreToPrefs 在本调用之后重新写盘，不受这里影响。
        BattleStateSaver.SettleInterruptedRun();
        RunLoadout.EndMemoryMode();   // 引导/竞技场内存模式先退出，否则 Clear 只退模式不删盘上档
        RunLoadout.Clear();
        BattleStateSaver.ClearInterruptedSave();
        MercenaryManager.Instance?.ClearAllMercs();
        StartNewRunInternal();
    }

    /// <summary>
    /// 定本局的玩法模式。<b>这是全项目唯一决定「这是哪一种玩法」的地方。</b>
    /// 以后加无限关卡 / 世界BOSS / PVP，只在这里多加一条返回，其余代码一行不动。
    /// </summary>
    IBattleMode ResolveMode()
    {
        // 执照考核（2026-12-11 主人拍板「执照改为挑战考官考出来」）：角色页「考核」进本，意图最明确，判在最前。
        if (AdventureUI.PendingLicenceExam >= 0) return BattleModes.LicenceExam;

        // 竞技场挑战（2026-10-30 主人拍板「竞技场真战斗」）：竞技场弹窗「对战」进本，判在最前（意图最明确）。
        if (AdventureUI.PendingArenaRowIdx >= 0) return BattleModes.Arena;

        // 引导优先：它由剧情触发，跟玩家在冒险界面选哪个按钮无关。
        // 注意要在 StoryProgress.ConsumeTutorialBattleFlag() 之前判。
        if (StoryProgress.ShouldStartTutorialBattle()) return BattleModes.Tutorial;

        // 支线岛（2026-10-23 合并方案）：冒险页支线岛点击进本，判在徽记/金币本之前（意图明确优先）。
        if (AdventureUI.PendingSideIsland > 0) return BattleModes.SideIsland;

        // 终章追查关（2026-10-23 主人拍板「最后一关后剧情二选一」）：冒险页追查入口进本，判在活动副本之前。
        if (AdventureUI.PendingFinaleStage > 0) return BattleModes.Finale;

        // 徽记副本（2026-10-23 拍板「活动副本一拆二」）：入口 = AdventureUI.EnterBadgeDungeon()（本期无按钮）。
        // 判在金币本之前：两标志理论上同真时，后置的徽记副本意图优先。
        if (AdventureUI.PendingBadgeDungeon) return BattleModes.BadgeDungeon;

        // 卷轴副本（2026-10-24 主人拍板「第三章通关开启 · 每周五 · 15体力 · 2次」）：
        // 入口 = 冒险页活动列表「卷轴」横条，判在金币本之前（同徽记口径）。
        if (AdventureUI.PendingScrollDungeon) return BattleModes.ScrollDungeon;

        // 礼物副本（2026-10-26 主人拍板「掉落礼物的活动副本周六开启」）：
        // 入口 = 冒险页活动列表「礼物」横条，判在金币本之前（同徽记/卷轴口径）。
        if (AdventureUI.PendingGiftDungeon) return BattleModes.GiftDungeon;

        // 羁绊副本（2026-10-27 主人拍板「照礼物副本框架」）：入口 = 好感界面「羁绊地图」按钮，判在金币本之前。
        if (AdventureUI.PendingBondDungeon) return BattleModes.BondDungeon;

        // 活动副本（冒险界面下标 4）。这是一个「类」，不是一种玩法：
        // 现在只开了金币本；以后佣兵副本 / 武器副本 / 技能副本上了，
        // 在这里按「当前开放的是哪一个活动」返回对应模式即可。
        if (AdventureUI.PendingGoldDungeon) return BattleModes.GoldDungeon;

        // 无限裂隙（冒险界面下标 2）
        if (AdventureUI.PendingEndlessRift) return BattleModes.Endless;

        // 【2026-11-08 玩法隔离】走到这里＝没有任何已登记玩法分支命中。
        // 若本局带着非主线进本意图，说明新玩法漏登记（或旧标记残留）→ 绝不静默按主线开局，
        // 否则副本会拿 Normal 身份写主线进度/播主线剧情（历史上多次发生）。
        if (AdventureUI.HasNonMainlineIntent)
        {
            Debug.LogError("[BattleManager] 进本意图未匹配任何玩法，拒绝按主线开局（检查 ResolveMode 是否漏登记新玩法）");
            return BattleModes.Placeholder;
        }
        return BattleModes.Normal;
    }

    void StartNewRunInternal()
    {
        Debug.Log("[BattleManager] ===== StartNewRun 开始 =====");
        // 【2026-11-22 动态难度】消耗一局强武器送暖额度（真源 AdaptiveDifficulty）。
        // 放在进本最前：获得当局不消耗，下一局起算「接下来两局」，放水在 GetScale 里生效。
        AdaptiveDifficulty.OnRunStarted();
        StopBattleSpawnCoroutines();
        // 新一局：清空「章内不重复」的关卡模式记录，重新洗牌（V3.0 起模式允许重复，此处仅清压力阀）
        StageModeTable.ResetRun();
        Planner?.ResetPressure();
        // 【2026-10-10 主人拍板】战斗钱包局内化：**城镇金币不带进战斗**，开局只有本局启动金。
        // 启动金由 RunDraftDirector.OnRunStart（非续关）走 SlotMachineSystem.GrantRunStarterGold 补 ——
        // 那里才读得到「初始资金」天赋等级。这里先归零，_goldAtRunStart 会随那笔一起抬起来，
        // 于是结算差额 = 本局净赚（抽奖花掉的钱也扣在里面），启动金既不会被白刷也不会被重复写回。
        currentGold = 0;
        _goldAtRunStart = 0;
        _runStageGoldPending = 0;
        _runStagesCleared = 0;
        _earnedPaidGold = 0;   // 【2026-10-18 双钱包拆分】已付水位同步归零
        var data = SaveSystem.Instance?.Data;
        _matsAtRunStart = data != null ? data.decomposeMats : 0;
        _talentAtRunStart = data != null ? data.talentPoints : 0;
        _enchantAtRunStart = data != null ? data.enchantStones : 0;
        _stageQuestGoldGranted = false;
        _defeatedMonsterKills = 0;
        RunStats.Reset();
        // 【悬赏狂潮】新一局：清掉上局悬赏导演状态 / 残余客串怪 / 悬赏 HUD（幂等，没进过悬赏关也零副作用）
        BountyClearOnRunEnd();
        // 「击败」计数新一局清零归位（右上角常驻计数隐藏）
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
        // 纯冷却制：清能量换成「解除间隔 + 按槽位错峰上初始 CD」
        ResetPlayerSkillGcd();
        PrimePlayerSkillOpeningCooldowns();
        // 上一局/上一关残留的攻击/防御/暴击增益（定时增益层）必须清掉，否则会跨关带着走
        Hero.Instance?.attr?.ClearTimedBuffs();
        ResetMpForNewStage();
        MercenaryManager.Instance?.ClearAllMercs();
        ClearBattlePets();
        allyUnits.RemoveAll(u => u == null || u is Mercenary);

        HidePortal();
        EnsureRewardDirector();
        StageClearRewardDirector.Instance?.CacheSceneRefs();
        StageClearRewardDirector.Instance?.HideClearProps();
        // 【2026-12-12】开新局 / 换关：上一局还在演的装备掉落物统一清掉，别带进新关。
        EquipGroundDropFx.CleanupAll();
        // 【2026-12-16】上一局残留的掉落队列 + 引导击杀/掉落拍计数一并清零（同进程连打多局不串口径）。
        ResetEquipDropStateForNewRun();
        // 【2026-12-12】顺手预热对象池：掉落演出的节点（40+ 个）在这里一次建好，
        // 抽中装备那一帧就只剩「改 sprite / 颜色 / 文本」，不会在玩家盯着看的时候卡一下。
        EquipGroundDropFx.Prewarm();
        // 【2026-12-13 特效接入】羁绊小队脚下符阵：开新局创建宿主（它自己在战斗内自更新挂/清）。
        BondGroundFx.Ensure();
        EnsurePortalAnimatorReady(endPoint);

        if (hero == null)
            hero = Hero.Instance != null ? Hero.Instance : FindObjectOfType<Hero>();
        if (hero == null)
        {
            Debug.LogError("[BattleManager] StartNewRun 失败：找不到 Hero，无法开战/刷怪");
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
            Debug.LogError($"[BattleManager] hero.InitNewRun 异常（继续开战）: {e}");
        }

        // 玩法身份只在这里定一次；规则包由模式自带，不再单独判一次 IsTutorial。
        Mode = ResolveMode();
        Rules = Mode.Rules;
        TutorialPowerFantasy = false;
        _tutorialHpFromTable = false;
        if (Rules.Active)
        {
            StoryProgress.ResetTutorialRunInventoryIfNeeded();
            TutorialDirector.Instance?.ResetBattleTutorialRuntime();
            StoryProgress.ConsumeTutorialBattleFlag();
        }
        // 选职后一律发职业武器（含教程）；木剑兜底仅非教程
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
        // 【2026-10-05】SuppressStageClear / SkipLegacyOnEvacuate 已改成只读直通规则包，
        // 这里不再赋值（原先只在这一处设，换关只走 LoadStage 时会残留上一关的值）。
        runGoldGainMul = 1f;
        runMonsterAtkSpeedMul = 1f;
        runAllyDamageTakenMul = 1f;
        ApplyChapter1RunModifiersFromSave();
        if (Rules.Active)
            Debug.Log("[BattleManager] 新手引导战斗：短关+强制撤离（规则包 TutorialRules）");

        // 【2026-10-22 主人拍板「打一关回一次」】parked 局续/弃判定（必须在清 Pending* 标志之前）：
        // · 同章再进 → 续局：起始关 = RunLoadout.stageIndex（最后通关的小关）+ 1（见下方 BuildChapter 后跳关）
        // · 换章 / 进无限裂隙 / 进金币本 → parked 局作废（裂隙与金币本是独立进本，现状口径的延伸）
        // ⛔【2026-11-12 主人拍板「不要续局这个功能」】StartNewRun 入口已把盘上可续档清空，
        //   正常路径下 savedRun 恒 null、resumeRun 恒 false —— 下面两块保留不删（最小增量、便于回退），
        //   但不再有任何续局来源；裂隙的记录点快照由 232-236 行重新写盘，不走这里。
        // 🔴【2026-10-30 修竞技场「技能槽已满」根因】本块必须放在下方 OnRunStart 之前：
        // 原顺序 OnRunStart 先跑（ResumeOrBegin→BeginNew→Save 落盘），这里 PeekResumable 读到的
        // 永远是刚落盘的活跃局 → 独立进本（竞技场/金币本/徽记本…）分支必然 Clear →
        // 整场战斗 RunLoadout._data == null → 抽中技能 TryAddSkill 失败弹「技能槽已满」
        //（佣兵同「佣兵位已满」），与实际槽位无关。RunLoadout.PeekResumable 的注释契约
        // 本来就写明「此时 RunDraftDirector 还没跑 ResumeOrBegin」—— 现在只是恢复契约顺序。
        var savedRun = RunLoadout.PeekResumable();
        bool resumeRun = false;
        if (savedRun != null && !StoryProgress.ShouldStartTutorialBattle())
        {
            if (AdventureUI.PendingEndlessRift
                || AdventureUI.PendingGoldDungeon
                || AdventureUI.PendingBadgeDungeon   // 徽记副本（2026-10-23）：独立进本，同金币本作废 parked 局
                || AdventureUI.PendingScrollDungeon  // 卷轴副本（2026-10-24）：独立进本，同金币本作废 parked 局
                || AdventureUI.PendingGiftDungeon    // 礼物副本（2026-10-22 活动副本第 4 种）：独立进本，同卷轴本作废 parked 局
                || AdventureUI.PendingSideIsland > 0 // 支线岛（2026-10-23 合并方案）：独立进本，同金币本作废 parked 局
                || AdventureUI.PendingFinaleStage > 0 // 终章追查关（2026-10-23）：独立进本，同金币本作废 parked 局
                || AdventureUI.PendingBondDungeon    // 羁绊副本（2026-10-27）：独立进本，同金币本作废 parked 局
                || AdventureUI.PendingArenaRowIdx >= 0 // 竞技场挑战（2026-10-30）：独立进本，同金币本作废 parked 局
                || AdventureUI.PendingBattleChapter <= 0
                || AdventureUI.PendingBattleChapter != savedRun.chapter
                // 【2026-11-05 难度隔离·建议修】续关必须**同难度**才能接：
                // RunLoadoutData 无 difficulty 的老档读出 0（按普通处理），因此普通局完全不受影响；
                // 困难/噩梦局若换了难度再进本 → 作废重开，绝不把普通局的构筑接到难度局上。
                || AdventureUI.PendingBattleDifficulty != savedRun.difficulty)
            {
                RunLoadout.Clear();
                savedRun = null;
                Debug.Log("[BattleManager] parked 局与本次进本不一致，已作废（打一关回一次口径）");
            }
            else
                resumeRun = true;
        }

        // 【2026-11-02 主人拍板·解「卡层死锁」】无限裂隙：把「记录点构筑快照」顶回可续局档。
        // 必须夹在上面 parked 作废之后、下面 OnRunStart 之前 —— 这样 ResumeOrBegin 会把它当续局读回来，
        // 技能/佣兵/势能自动生效（装备在进层抽卡前单独恢复，见 EndlessRiftCheckpoint.RestoreEquipsOnce）。
        if (AdventureUI.PendingEndlessRift)
            _endlessCheckpointRestored = EndlessRiftCheckpoint.RestoreToPrefs(EndlessRiftRules.StartStage());

        // === 局内构筑（肉鸽影子）：技能 + 佣兵全部走本局 loadout，不读城镇酒馆存档 ===
        // 新手引导局：V6 起也开构筑（走内存模式），让玩家在引导里就学会三选一与技能顺序
        // （放在 parked 判定之后：独立进本先弃旧局，这里 ResumeOrBegin 才开得出全新构筑）
        if (!Rules.Active || Rules.EnableRunDraft)
            RunDraftDirector.Ensure(this).OnRunStart();

        // 【2026-11-02 主人拍板·记录点快照】快照按「续局」接回 → OnRunStart 走 resumed 分支不发启动金，
        // 这里补回一份（口径与开新局一致），否则「回到记录点却一分抽奖币都没有」只能靠免费抽。
        // 只补一次：_endlessCheckpointRestored 每次进本由 RestoreToPrefs 重算。
        if (IsEndlessRift && _endlessCheckpointRestored)
        {
            // ⛔【2026-12-16 T6】抽奖币 / 启动金下线：裂隙记录点不再补发启动金（下线≠删除，保留开关）。
            if (SlotMachineDefs.RUN_DRAFT_ENABLED)
                SlotMachineSystem.GrantRunStarterGold(Rules.Active);
            Debug.Log("[BattleManager] 裂隙记录点续局：补发启动金（续局口径不自动发）");
        }

        // loadout 生效时不再走城镇酒馆雇佣；否则保留旧路径（异常/特殊规则兜底）
        if (!RunLoadout.IsActive && !GameConfig.SOLO_PLAYER_BATTLE && !Rules.SkipMercPrecall)
        {
            EnsureTestMercenaries();
            SpawnMercenaries();
        }

        // 【2026-12-27 战力口径统一】开局发装 + 等级回填 + 技能/佣兵播种全部完成后，强制刷一次战力 HUD：
        // 保证进本第一帧 PlayerPowerHud 显示的就是与冒险页「我方战力」同一口径的 RunLoadout.TotalPower()
        // （避免 AttachToPowerNode 早于 OnRunStart 时先显示 1 级/空佣兵的旧值）。
        PlayerPowerHud.NotifyPowerChanged();

        // 【2026-11-21 宠物战斗】上阵宠物出场（内部限正式主线+非引导；竞技场/裂隙/活动本不触发）。
        DeployDeployedPet();

        // 【2026-11-05 难度隔离·必修】续局兜底章号必须读真源，不再读 maxUnlockedChapter 兼容缓存：
        // 那是「最远可达章」，误标/缓存脏了会把玩家摆回前面的篇（正是「打完 11-1 回城变 5-4」的成因链路）。
        // 难度局按该难度自己的真源落位（CurrentChapterToAdvanceAtDiff），普通局按普通真源。
        int pendingDiff = Mathf.Clamp(AdventureUI.PendingBattleDifficulty, 0, 2);
        int targetChapter = AdventureUI.PendingBattleChapter;
        if (targetChapter < 1)
        {
            var saveData = SaveSystem.Instance?.Data;
            targetChapter = pendingDiff > 0
                ? ChapterRouteTable.CurrentChapterToAdvanceAtDiff(pendingDiff, saveData)
                : ChapterRouteTable.CurrentChapterToAdvance(saveData);
        }
        if (targetChapter < 1) targetChapter = 1;
        BattleDifficulty = pendingDiff;
        // IsGoldDungeon 不再在这里写入：它由 Mode 派生（见属性定义）。
        // PendingGoldDungeon 只保留「读完即清」，避免下一局被上一局的静态标志污染。
        // （parked 局续/弃判定已整体上移到 OnRunStart 之前 —— 2026-10-30 修竞技场「技能槽已满」，
        //   见上方同注释块；原位置在 OnRunStart 之后会把刚建好的局又 Clear 掉。）
        AdventureUI.PendingBattleChapter = 0;
        AdventureUI.PendingBattleDifficulty = 0;
        AdventureUI.PendingGoldDungeon = false;
        AdventureUI.PendingBadgeDungeon = false;   // 徽记副本（2026-10-23）：读完即清，照金币本口径
        AdventureUI.PendingScrollDungeon = false;  // 卷轴副本（2026-10-24）：读完即清，照徽记本口径
        AdventureUI.PendingGiftDungeon = false;    // 礼物副本（活动副本第 4 种）：读完即清，照卷轴本口径——漏清会让旧标记污染后续进本（如羁绊本被误判为礼物本）
        // 支线岛（2026-10-23 合并方案）：捕获岛 id 供结算读（SideIslandId），Pending 读后即清（照金币本口径）
        SideIslandId = Mathf.Max(0, AdventureUI.PendingSideIsland);
        AdventureUI.PendingSideIsland = 0;
        // 终章追查关（2026-10-23）：捕获关号供结算读（FinaleStageId），Pending 读后即清（照支线岛口径）
        FinaleStageId = Mathf.Max(0, AdventureUI.PendingFinaleStage);
        AdventureUI.PendingFinaleStage = 0;
        // 羁绊副本（2026-10-27）：捕获佣兵 hireId 供结算标记 + 组队强制进队读（照支线岛「进本捕获」口径）
        BondMercHireId = AdventureUI.PendingBondHireId ?? "";
        AdventureUI.PendingBondDungeon = false;
        AdventureUI.PendingBondHireId = null;
        // 竞技场挑战（2026-10-30）：捕获榜单行号供胜负结算读（ArenaChallengeRowIdx），Pending 读后即清（照支线岛口径）
        ArenaChallengeRowIdx = AdventureUI.PendingArenaRowIdx;
        AdventureUI.PendingArenaRowIdx = -1;
        // 执照考核（2026-12-11）：捕获考核档下标供结算读（LicenceExamIdx），Pending 读后即清（照竞技场口径）
        LicenceExamIdx = Mathf.Clamp(AdventureUI.PendingLicenceExam, -1, LicenceDefs.Count - 1);
        AdventureUI.PendingLicenceExam = -1;

        // 无限裂隙：起始层 = 保存点 + 1（普通章号参数对它无意义）
        if (AdventureUI.PendingEndlessRift)
        {
            EndlessRiftStage = EndlessRiftRules.StartStage();
            // 【2026-11-02 主人拍板】记录本次进入的起始层：每层免费抽按「本次推进了几层」递减，
            // 下次进本重新捕获 = 额度回满（不是按绝对层数永久降）。
            EndlessRiftEntryStage = EndlessRiftStage;
            AdventureUI.PendingEndlessRift = false;
            targetChapter = GameConfig.EndlessChapterForStage(EndlessRiftStage);
        }

        if (ChapterManager.Instance == null)
        {
            Debug.LogError("[BattleManager] ChapterManager 为空，用临时 Normal 关强行 LoadStage");
            LoadStage(new StageData { stageIndex = 0, type = StageType.Normal, nextStages = new List<int>() });
            return;
        }

        // 建关交给模式自己：核心不需要知道一共有几种玩法。
        Mode.BuildChapter(ChapterManager.Instance, targetChapter);

        // 【2026-10-24 主人拍板「只要打完就清」】续局跳关原只剩「中断局弹窗点了继续」一种来源。
        // 【2026-11-12 主人拍板「不要续局」】弹窗与中断恢复已下线，本块恒不进入（死代码保留便于回退）。
        // 普通关打完整局清档，不再存在 parked 局。
        if (resumeRun && savedRun != null
            && ChapterManager.Instance.stageMap != null && ChapterManager.Instance.stageMap.Count > 0)
        {
            int nextIdx = Mathf.Clamp(savedRun.stageIndex + 1, 0, ChapterManager.Instance.stageMap.Count - 1);
            var next = ChapterManager.Instance.stageMap[nextIdx];
            if (next != null)
            {
                // 类型走唯一出口（按位置定死：末节 Boss、第 3 节精英），与正常推进同口径
                next.type = StageRoller.RollByPosition(next.stageIndex, targetChapter);
                ChapterManager.Instance.currentStageIndex = next.stageIndex;
                ChapterManager.Instance.availableNextStages.Clear();
                ChapterManager.Instance.availableNextStages.Add(next);
                Debug.Log($"[BattleManager] 中断局续打：从第 {nextIdx + 1} 关继续（第 {targetChapter} 章，类型 {next.type}）");
            }
        }
        // 【2026-10-24 主人拍板「只要打完就清」】无可续局的主线章：起始关改由存档通关进度决定 ——
        // 从「本章已通关最大关 + 1」打起（1-1 通了进本直接开 1-2）；整章已通关重打 → 从第 1 关。
        // 与冒险页「已前往 X-N」提示同口径，真源都是 clearedStages。只挂主线 Normal 章，
        // 支线岛 / 终章 / 活动副本 / 裂隙各有自己的建图与起始层，不掺和。
        else if (Mode != null && Mode.Id == BattleModeId.Normal
                 && ChapterManager.Instance.stageMap != null && ChapterManager.Instance.stageMap.Count > 0)
        {
            int stageCount = ChapterManager.Instance.stageMap.Count;
            // 【2026-10-29 修「1-1 未通 1-2 已标领取后」】起始关改精确判单关：第一个未通关的关（0 起），
            // 整章已通关重打 → 从第 1 关（原口径不变）。不再用最大通关号推断——中断续局跳关会留下
            // 「后关已通、前关未通」的记录（clearedStages 只有 1_1 没有 1_0），max 口径会跳到更后面的关、永久漏关。
            int startIdx = FirstUnclearedStageIndex0(targetChapter, ChapterManager.Instance.currentGrand, stageCount, BattleDifficulty);
            if (startIdx >= stageCount) startIdx = 0;   // 整章通关 → 重打从第 1 关
            var next = ChapterManager.Instance.stageMap[startIdx];
            if (next != null)
            {
                next.type = StageRoller.RollByPosition(next.stageIndex, targetChapter);
                ChapterManager.Instance.currentStageIndex = next.stageIndex;
                ChapterManager.Instance.availableNextStages.Clear();
                ChapterManager.Instance.availableNextStages.Add(next);
                Debug.Log($"[BattleManager] 打完即清：第 {targetChapter} 章从第 {startIdx + 1} 关开打（第一个未通关 = 第 {startIdx + 1} 关）");
            }
        }

        StageData first = null;
        if (ChapterManager.Instance.availableNextStages != null && ChapterManager.Instance.availableNextStages.Count > 0)
            first = ChapterManager.Instance.availableNextStages[0];
        else if (ChapterManager.Instance.stageMap != null && ChapterManager.Instance.stageMap.Count > 0)
            first = ChapterManager.Instance.stageMap[0];

        if (first == null)
        {
            Debug.LogError("[BattleManager] 关卡图为空，创建临时 Normal 关");
            first = new StageData { stageIndex = 0, type = StageType.Normal, nextStages = new List<int>() };
        }

        Debug.Log($"[BattleManager] StartNewRun → LoadStage type={first.type} idx={first.stageIndex}");
        if (!Rules.SkipRiftEnteredAchievement)
            AdventureLogAchievements.OnRiftEntered();
        LoadStage(first);
    }

    /// <summary>
    /// 本章第一个未通关的 0 起关号（全通返回 stageCount，调用方决定钳回 0）。
    /// 【2026-10-29 修「1-1 未通 1-2 已标领取后」】起始关不用最大通关号推断
    /// （<see cref="MaxClearedStageOneBased"/> 保留备用不再调用：跳关记录会把没打的关跳过去）。
    /// 与 AdventureUI.FirstUnclearedStage 同口径（那边 1 起 UI 用，这边 0 起索引用）。
    /// 【2026-11-05 难度隔离】difficulty &gt; 0 查该难度自己的真源 clearedStageDiffKeys——
    /// 否则困难/噩梦进本会按普通进度落位（甚至直接插到普通已打过的关）。
    /// </summary>
    static int FirstUnclearedStageIndex0(int chapter, int grand, int stageCount, int difficulty)
    {
        var data = SaveSystem.Instance?.Data;
        // 【2026-11-01 批 B3】存档 key 是「章内节下标」，本关的起点 = (关卡-1)×每关节数（节 5/8/10 按章取）
        int baseSub = ActProgressionDefs.Sub0Of(chapter, grand, 0);
        for (int s0 = 0; s0 < stageCount; s0++)
            if (data == null || !data.HasStageClearedAtDiff(chapter, baseSub + s0, difficulty)) return s0;
        return stageCount;
    }

    /// <summary>
    /// 本章已通关的最大小关号（1 起；一关没通返回 0）。真源 clearedStages（"章_关0基"）。
    /// 与 AdventureUI.GetMaxClearedStage 同一口径（那边是 UI 私有，战斗侧自取一份，别为此动 UI）。
    /// 【2026-10-29 起「起始关/是否已通」判定一律走 FirstUnclearedStageIndex0 / HasStageCleared 精确查单关，
    /// 本方法仅保留用于日志/统计类场景，禁止再用于推断「前面的关都通了」】。
    /// </summary>
    static int MaxClearedStageOneBased(int chapter)
    {
        var cleared = SaveSystem.Instance?.Data?.clearedStages;
        if (cleared == null || cleared.Count == 0) return 0;
        int max = 0;
        string prefix = chapter + "_";
        int chapterTotal = SaveSystem.Instance?.Data != null
            ? SaveSystem.Instance.Data.ChapterSubTotal(chapter)
            : ActProgressionDefs.StageCountOf(Mathf.Clamp(chapter, 1, ActProgressionDefs.ActCount));
        foreach (var key in cleared)
        {
            if (string.IsNullOrEmpty(key) || !key.StartsWith(prefix, System.StringComparison.Ordinal)) continue;
            if (int.TryParse(key.Substring(prefix.Length), out int stage0)
                && stage0 >= 0 && stage0 < chapterTotal)
                max = Mathf.Max(max, stage0 + 1);
        }
        return max;
    }

    IEnumerator CoPreLevelThenLoad(StageData first)
    {
        // 遗产战前三选一已取消；保留方法避免外部误调编译失败
        LoadStage(first);
        yield break;
    }

    void EnsureTestMercenaries()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        if (data.townLevel == null) data.townLevel = new TownLevel();

        if (data.permanentMercs == null)
            data.permanentMercs = new List<MercenaryData>();

        for (int i = data.permanentMercs.Count - 1; i >= 0; i--)
        {
            var m = data.permanentMercs[i];
            if (m == null || string.IsNullOrEmpty(m.mercId))
            {
                data.permanentMercs.RemoveAt(i);
                continue;
            }
            // 无效弓手预制体 id 纠正
            if (m.mercId.StartsWith("gongshou") && Resources.Load<GameObject>("Units/" + m.mercId) == null)
                m.mercId = "gongshou101";
            if (m.level < 1) m.level = 1;
            if (m.star < 1) m.star = 1;
            if (string.IsNullOrEmpty(m.displayName)) m.displayName = m.mercId;
            if (string.IsNullOrEmpty(m.uid)) m.uid = System.Guid.NewGuid().ToString("N");
            MercSkillMigrate.AlignMercenary(m);
        }

        // 软著版：佣兵由酒馆三选一反复招募，不再空档自动塞弓手。
        // 旧逻辑保留注释，便于日后调试：
        // if (data.permanentMercs.Count == 0)
        // {
        //     data.permanentMercs.Add(new MercenaryData {
        //         mercId = "gongshou101", displayName = "测试弓手",
        //         favorLevel = 1, level = 1, star = 1,
        //         skillId = SkillRegistry.DefaultMercRangedSkillId,
        //         uid = System.Guid.NewGuid().ToString("N")
        //     });
        // }

        if (data.townLevel.tavern < 1 && data.permanentMercs.Count > 0)
            data.townLevel.tavern = 1;
    }

    void SpawnMercenaries()
    {
        var mm = MercenaryManager.Instance;
        if (mm == null) return;

        var data = SaveSystem.Instance?.Data;
        Vector3 basePos = spawnPoint != null ? spawnPoint.position : hero.transform.position;
        basePos.y = UnitBase.GROUND_Y;
        basePos.z = 0f;

        int max = mm.GetMaxMercSlots();
        int spawned = 0;
        bool countedLaodun = false;
        var party = mm.GetActiveMercData();
        for (int i = 0; i < party.Count && spawned < max; i++)
        {
            var md = party[i];
            if (md == null || string.IsNullOrEmpty(md.mercId)) continue;
            if (!GameConfig.IsMercAvailable(md.mercId, data)) continue;

            Vector3 pos = basePos;
            if (hero != null)
                pos.x = UnitCrowd.GetMercDesiredCombatX(hero, null, spawned);
            else
                pos.x = basePos.x + MERC_FRONT_SPACING * (spawned + 1);

            var merc = mm.SpawnMercenary(md.mercId, pos, Mathf.Max(1, md.level));
            if (merc != null)
            {
                MercSkillMigrate.AlignMercenary(md);
                string active = SkillRegistry.Instance != null
                    ? SkillRegistry.Instance.GetMercSkillId(md)
                    : md.skillId;
                string passive = SkillRegistry.Instance != null
                    ? SkillRegistry.Instance.GetMercPassiveSkillId(md)
                    : md.passiveSkillId;
                merc.SetupBattleSkills(active, passive);
                merc.SetPartyIndex(spawned);
                merc.SetDisplayName(md.displayName);
                if (!string.IsNullOrEmpty(md.hireId))
                    merc.SetHireId(md.hireId);
                else
                {
                    string resolved = MercRosterDefs.ResolveHireId(md.mercId);
                    if (!string.IsNullOrEmpty(resolved))
                        merc.SetHireId(resolved);
                }
                if (!string.IsNullOrEmpty(md.displayName))
                    merc.gameObject.name = "Merc_" + md.displayName;
                allyUnits.Add(merc);
                merc.OnDead += OnMercenaryDead;
                RunStats.EnsureAlly(GetAllyMvpKey(merc), GetAllyMvpDisplayName(merc));
                spawned++;
                if (!Rules.SkipLaodunAchievement && !countedLaodun && md.mercId.StartsWith("dunbing"))
                {
                    AdventureLogAchievements.OnLaodunBattled();
                    countedLaodun = true;
                }
                // 【2026-10-24 主人拍板「钩子肯定需要」】N-1 佣兵参战计数：城镇酒馆旧路径的入场点
                //（常规肉鸽局走 RunDraftDirector.RecruitMerc，另有同款调用）。出口唯一见 OnMercBattled。
                AdventureLogAchievements.OnMercBattled(
                    !string.IsNullOrEmpty(md.hireId) ? md.hireId : MercRosterDefs.ResolveHireId(md.mercId));
            }
        }
        Debug.Log($"[BattleManager] 已生成佣兵 {spawned} 个 (tavern槽={max})");
    }

    /// <summary>复活链复活血比例（2026-10-21 主人拍板「护符给 80 的血」；
    /// 2026-11-13 护符下线后，石像事件复活沿用同一比例，保证手感不变）。</summary>
    const float ReviveCharmHpRatio = 0.8f;

    /// <summary>
    /// 【2026-10-17】阵亡佣兵下一关复活 —— 兑现 2026-10-06 拍板「阵亡下一关按 20% 血复活（每过一关养回 30%）」。
    /// <para>旧实现只有开新一局才 <see cref="SpawnMercenaries"/>，同一局内阵亡的佣兵永远回不来
    /// （玩家报「佣兵打着打着就消失了」）。进下一关时扫 <see cref="RunLoadout"/>：
    /// fallen=true 且场上没有实例的，按 <see cref="RunLoadout.MercReviveHpRatio"/> 的血量重新生成
    /// （血量 = 20% + 30%×已过关数，封顶 100%）。</para>
    /// <para>生成参数与 <see cref="RunDraftDirector.RecruitMerc"/> 对齐：星级 / 技能 / 名字 / hireId /
    /// OnDead 订阅一个不少，保证它再阵亡时走同一条死亡链路。</para>
    /// </summary>
    void ReviveFallenMercsForStage()
    {
        var mm = MercenaryManager.Instance;
        if (mm == null || !RunLoadout.IsActive) return;

        var onField = mm.GetActiveMercs();
        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null || !e.fallen) continue;
            string key = !string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId;

            // 场上已有同 id 实例就不补（理论上 fallen=true 时实例已 Destroy，这里只防手抖双生成）
            bool alreadyOnField = false;
            for (int k = 0; k < onField.Count; k++)
            {
                var m = onField[k];
                if (m == null) continue;
                string mKey = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
                if (mKey == key) { alreadyOnField = true; break; }
            }
            if (alreadyOnField) continue;

            var heroRef = hero != null ? hero : Hero.Instance;
            int slot = mm.GetActiveMercs().Count;
            Vector3 pos;
            if (heroRef != null)
                pos = new Vector3(UnitCrowd.GetMercDesiredCombatX(heroRef, null, slot), UnitBase.GROUND_Y,
                    unitRoot != null ? unitRoot.position.z : 0f);
            else
                pos = new Vector3(transform.position.x + MERC_FRONT_SPACING * (slot + 1), UnitBase.GROUND_Y, 0f);

            var merc = mm.SpawnMercenary(e.mercId, pos, Mathf.Max(1, e.level));
            if (merc == null)
            {
                Debug.LogError($"[BattleManager] 阵亡佣兵复活失败：预制体缺失 mercId={e.mercId}");
                continue;
            }
            merc.mercStar = Mathf.Clamp(e.star, 1, 5);
            // SpawnMercenary → Init 会重置满血，惩罚必须在这里补砍回去（与 RunDraftDirector 同口径）
            float reviveRatio = RunLoadout.MercReviveHpRatio(e);
            if (reviveRatio < 1f && merc.attr != null)
            {
                float maxHp = merc.attr.GetAttr(AttrType.MaxHp);
                merc.currentHp = Mathf.Max(1f, maxHp * reviveRatio);
            }
            merc.SetupBattleSkills(e.skillId, e.passiveSkillId);
            merc.SetPartyIndex(slot);
            merc.SetDisplayName(e.displayName);
            if (!string.IsNullOrEmpty(e.hireId))
                merc.SetHireId(e.hireId);
            if (!string.IsNullOrEmpty(e.displayName))
                merc.gameObject.name = "Merc_" + e.displayName;
            if (!allyUnits.Contains(merc))
                allyUnits.Add(merc);
            merc.OnDead += OnMercenaryDead;
            merc.Face(1);
            Debug.Log($"[BattleManager] 阵亡佣兵复活：{e.displayName}({e.mercId}) 血量 {reviveRatio * 100f:0.}%（fallenStages={e.fallenStages}）");
        }
    }

    /// <summary>
    /// 【2026-10-21 主人需求】复活链（原「重生护符复活」）：战斗中佣兵阵亡时原地按 80% 血复活。
    /// <para>【2026-11-13 主人拍板「没有重生护符这个道具了」】玩家侧护符入口已下线，
    /// 本方法现在只服务石像事件（<c>BattleStatueEventUI</c>，<paramref name="consumeCharm"/>=false，不消耗任何道具）；
    /// 护符分支保留便于回退，但道具表行已删、reviveCharms 载入即清零，玩家侧不会再触发。</para>
    /// <para>与 <see cref="ReviveFallenMercsForStage"/>（下一关惩罚性 20% 起步复活）并存；
    /// spawn 参数照抄该方法（星级/技能/名字/OnDead 订阅一个不少），血量在满血生成后补砍到 80%。</para>
    /// </summary>
    public bool TryReviveMercWithCharm(int loadoutIndex, bool consumeCharm = true)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || !RunLoadout.IsActive) return false;
        var mercs = RunLoadout.Mercs();
        if (mercs == null || loadoutIndex < 0 || loadoutIndex >= mercs.Count) return false;
        var e = mercs[loadoutIndex];
        if (e == null || !e.fallen) return false;

        var mm = MercenaryManager.Instance;
        if (mm == null) return false;

        string key = !string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId;

        // 场上已有同 id 实例就不补（防连点双生成）
        var onField = mm.GetActiveMercs();
        for (int k = 0; k < onField.Count; k++)
        {
            var m = onField[k];
            if (m == null) continue;
            string mKey = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
            if (mKey == key) return false;
        }

        if (consumeCharm && data.reviveCharms <= 0)
        {
            UIManager.Instance?.ShowToast("道具不足：没有重生护符。");
            return false;
        }
        if (consumeCharm) data.reviveCharms--;
        e.fallen = false;
        e.fallenStages = 0;

        // ---- spawn 段与 ReviveFallenMercsForStage 同款；血量按护符口径补砍到 80% ----
        var heroRef = hero != null ? hero : Hero.Instance;
        int slot = mm.GetActiveMercs().Count;
        Vector3 pos;
        if (heroRef != null)
            pos = new Vector3(UnitCrowd.GetMercDesiredCombatX(heroRef, null, slot), UnitBase.GROUND_Y,
                unitRoot != null ? unitRoot.position.z : 0f);
        else
            pos = new Vector3(transform.position.x + MERC_FRONT_SPACING * (slot + 1), UnitBase.GROUND_Y, 0f);

        var merc = mm.SpawnMercenary(e.mercId, pos, Mathf.Max(1, e.level));
        if (merc == null)
        {
            // 复活失败要把护符与 fallen 记账退回去，不能白扣（不消耗道具的石像链无需退）
            if (consumeCharm) data.reviveCharms++;
            e.fallen = true;
            e.fallenStages = 0;
            Debug.LogError($"[BattleManager] 复活失败：预制体缺失 mercId={e.mercId}（{(consumeCharm ? "护符已退还" : "石像复活未生效")}）");
            UIManager.Instance?.ShowToast(consumeCharm ? "复活失败（佣兵预制体缺失），护符已退还。" : "复活失败（佣兵预制体缺失）。");
            return false;
        }
        merc.mercStar = Mathf.Clamp(e.star, 1, 5);
        // SpawnMercenary → Init 会重置满血，护符复活按主人拍板补砍到 80%
        if (merc.attr != null && ReviveCharmHpRatio < 1f)
        {
            float maxHp = merc.attr.GetAttr(AttrType.MaxHp);
            merc.currentHp = Mathf.Max(1f, maxHp * ReviveCharmHpRatio);
        }
        merc.SetupBattleSkills(e.skillId, e.passiveSkillId);
        merc.SetPartyIndex(slot);
        merc.SetDisplayName(e.displayName);
        if (!string.IsNullOrEmpty(e.hireId))
            merc.SetHireId(e.hireId);
        if (!string.IsNullOrEmpty(e.displayName))
            merc.gameObject.name = "Merc_" + e.displayName;
        if (!allyUnits.Contains(merc))
            allyUnits.Add(merc);
        merc.OnDead += OnMercenaryDead;
        merc.Face(1);

        if (consumeCharm) SaveSystem.Instance?.Save();   // 护符扣了就落盘，中途杀进程别白嫖
        UIManager.Instance?.ShowToast(consumeCharm
            ? $"重生护符发动，「{e.displayName}」原地复活！"
            : $"圣者之力：「{e.displayName}」原地复活！");
        BattleUI.Instance?.UpdateCharacterSlots();   // 槽亮回来
        Debug.Log($"[BattleManager] 复活：{e.displayName}({e.mercId}) 血量 {ReviveCharmHpRatio * 100f:0.}%（{(consumeCharm ? "护符" : "石像")}）");
        return true;
    }

    #endregion
}