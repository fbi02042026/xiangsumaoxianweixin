using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-11-30 由 BattleManager.Settlement.cs 纯位移拆出（手法 B，无逻辑改动）：Boss 钻石补发 / 传送门进门链 / 检查点金光 / 续层 / 关卡推进 / 金币池
public partial class BattleManager
{
    #region 关卡推进与传送门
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
        if (currentStage == null || currentStage.type != StageType.Boss) return;
        // 【2026-12-27 口径·单一真源】主线正式关 Boss 钻查 stage_drop_rule.csv 的 Boss/Diamond 行
        //（第 1 章无行 → 不发；第 2 章起必掉 10 钻，概率/数量都按表）；其它模式沿用 BossChestDiamond 常量不变。
        int diamond = StageClearRewardDirector.BossChestDiamond;
        if (IsFormalMainRun)
        {
            var rule = StageDropRuleTable.Find(CurrentChapter, "Boss", StageDropRuleTable.DropKind.Diamond);
            diamond = (rule != null && rule.rate > 0f && Random.value < rule.rate)
                ? StageDropRuleTable.RollCount(rule)
                : 0;
        }
        if (diamond <= 0) return;
        ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, diamond, save: false, notify: false);
        // 【2026-11-29 主人「结算界面显示了钻石就不要单独再加 toast 获得钻石」】
        // 删掉原来的 GlobalToastUI.Show($"Boss 关 钻石 +N")：同一笔钻石已在结算奖励格显示，
        // 再弹 toast 重复。入账与奖励格照旧，只去掉这条独立播报。
        // 【2026-11-24 主人拍板「Boss 钻石也按奖励发放」】跳过宝箱链也要进胜利奖励格
        RunStats?.AddActivityReward("钻石", diamond,
            CommonIconSprites.Load("icon_diamond_blue"));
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

        // 【悬赏狂潮】通关收敛：悬赏钟若仍在跑则静默结束，残余客串怪撤走、已得赏金落结算格。
        // 必须在 PersistBattleGold 之前：AddActivityReward 的金额要先于钱包快照落账。
        BountyNotifyStageFinishing();

        // 【2026-11-25 主人拍板「抽奖币要清空，下回进的时候重新发」】每关通关即清空抽奖币池：
        // 本关打完 = 本关资源到此为止，下一关（或回城后再进）由 GrantRunStarterGold 重新发启动金。
        // ⚠【2026-11-25 主人拍板「无限关卡不要清空」】唯一例外 = 无限裂隙：整次进本算一局，
        //   层与层之间按现值结转（resetPool:false），撤离/死亡出本才清（EndRunLoadout 那条）。
        PersistBattleGold(resetPool: !IsEndlessRift);
        // 【2026-12-27 主人拍板「装备和道具只有通关后掉落，在获得奖励界面显示」】主线章节战通关即掷关卡洗练石
        // （stage_drop_rule.csv 的 EnchantStone 行，单一真源；从 SettleNormalStageClear 前移到这里：
        // ① 获得奖励记录在下面紧接着推，必须先入账差值才含洗练石；② 通关瞬间即落盘，不再依赖后续 Save）。
        if (Mode != null && Mode.Id == BattleModeId.Normal)
        {
            int stoneChapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
            EnchantStoneSource.OnStageClear(stoneChapter, "*", save: true, notify: true);
        }
        // 【2026-11-24 主人报「弹胜利界面时没有显示天赋石道具」】胜利结果界面读 RunStats.TalentGained，
        // 该字段原本只在局末 FillSettlementSnapshot（Death.cs:538）赋值 → 通关先播的胜利界面恒 0 不出格。
        // 与金币同口径，此处提前按钱包快照差补一次；局末 FillSettlementSnapshot 会重算同值，幂等无副作用。
        var victorySaveData = SaveSystem.Instance?.Data;
        if (victorySaveData != null)
        {
            RunStats.TalentGained = Mathf.Max(0, victorySaveData.talentPoints - _talentAtRunStart);
            // 【2026-12-27】洗练石同口径：胜利界面 / 获得奖励弹窗读 EnchantStoneGained
            RunStats.EnchantStoneGained = Mathf.Max(0, victorySaveData.enchantStones - _enchantAtRunStart);
            // 【2027-01-01】强化材料同口径：击杀掉落的强化材料（loot_drop）要在胜利界面「强化材料」格显示
            RunStats.DecomposeMatDelta = Mathf.Max(0, victorySaveData.decomposeMats - _matsAtRunStart);
        }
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
        // 【2026-12-15 主人拍板】首通开启酒馆三选一 → 欠玩家一次免费抽取（不可跳过）。
        // 【2027-01-01】招募门槛挪到第 7 关，关号与 FeatureUnlock.MERC_RECRUIT_* 同源，不许再写死数字。
        // 必须在 OnStageComplete() 之前判首通：之后 clearedStages 已写入，判据会失效。
        if (IsFormalMainRun && NormalOnlyContentAllowed(BattleDifficulty)
            && Mode != null && Mode.Id == BattleModeId.Normal)
        {
            var recruitCm = ChapterManager.Instance;
            var recruitData = SaveSystem.Instance?.Data;
            if (recruitCm != null && recruitData != null
                && recruitCm.currentChapter == FeatureUnlock.MERC_RECRUIT_CHAPTER
                && recruitCm.CurrentSubIndex0 == FeatureUnlock.MERC_RECRUIT_SUB0
                && !recruitData.HasStageCleared(FeatureUnlock.MERC_RECRUIT_CHAPTER, FeatureUnlock.MERC_RECRUIT_SUB0))
            {
                recruitData.pendingFreeMercRecruit = true;
                SaveSystem.Instance.Save();
                Debug.Log("[BattleManager] 第 " + FeatureUnlock.GlobalStageOf(FeatureUnlock.MERC_RECRUIT_CHAPTER, FeatureUnlock.MERC_RECRUIT_SUB0)
                    + " 关首通：欠一次免费酒馆三选一");
            }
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
        else if (Mode.Id == BattleModeId.LicenceExam)
        {
            // 执照考核（2026-12-11）：胜利面板展示定稿表奖励格；点继续 → Mode.SettleStageClear 调 SettleLicenceExam 升档发奖。
            BattleResultScreen.Show(true, RunStats, () => Mode.SettleStageClear(this), true, SettleLicenceExamCells());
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
            // 【2026-12-29 主人拍板「打了一次新功能开启的关卡 就不要出现继续下一关的按钮 强制返回主界面
            // 否则新功能开启多了玩家会乱」】有新功能开启时强制隐藏「下一关」按钮：
            // 只留确定 → 回主界面，让玩家去看新解锁的功能，避免连续闯关把多个新功能糊在一起。
            if (!string.IsNullOrEmpty(unlockText)) canNext = false;
            // 【2026-12-22 主人拍板】胜利界面「下一关 / 第几关解锁什么功能」预告：与 unlockText 同源同门，
            // 只在主线 Normal 算；难度局后面没有解锁 → null。
            string nextUnlockText = Mode.Id == BattleModeId.Normal && ChapterManager.Instance != null
                ? FeatureUnlock.NextUnlockedPreviewText(RunStats.Chapter,
                    ChapterManager.Instance.currentStageIndex, BattleDifficulty)
                : null;
            if (canNext)
                BattleResultScreen.Show(true, RunStats, () => Mode.SettleStageClear(this),
                    true, null, false,
                    ContinueToNextStageInPlace,
                    TrySpendStaminaForNextStage,
                    () => { LevelUpPopup.FlushPending(); },
                    unlockText, nextUnlockText);
            else
                BattleResultScreen.Show(true, RunStats, () => Mode.SettleStageClear(this),
                    true, null, false, null, null,
                    () => { LevelUpPopup.FlushPending(); },
                    unlockText, nextUnlockText);
        }
        else
            Mode.SettleStageClear(this);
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
        _matsAtRunStart = runData != null ? runData.decomposeMats : 0;
        _talentAtRunStart = runData != null ? runData.talentPoints : 0;
        _enchantAtRunStart = runData != null ? runData.enchantStones : 0;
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
        // 【悬赏狂潮】回城 / 死亡结算出口：撤走残余客串怪并关 HUD（赏金已在击杀时即时入账，不清钱）
        BountyClearOnRunEnd();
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
