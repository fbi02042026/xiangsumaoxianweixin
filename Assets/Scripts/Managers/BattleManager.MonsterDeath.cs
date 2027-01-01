using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-10-17 由 BattleManager.cs 纯位移拆出（手法 B，无逻辑改动）
public partial class BattleManager
{
    #region 怪物死亡与技能施放
    internal void OnMonsterDead(UnitBase monster)
    {
        InvalidateAliveMonsterCache();

        // ===== 【悬赏狂潮】客串悬赏怪死亡：只发赏金 + 通知导演，然后直接 return =====
        // 必须在 KillCount / 精英 Boss 播报 / CountKill / 天赋石 / 掉装 / 金币本掉金 /
        // 图鉴成就 / 佣兵经验 / 连杀 / 任务 UpdateQuest / NotifyWaveClearAfterKill 之前分流：
        // 它不占波次、不计击败数、不掉装备、不触发清波推进（CountAliveMonsters 也已排除它）。
        if (monster is Monster bountyMonster && bountyMonster.IsBountyExtra)
        {
            BountyNotifyExtraKilled(bountyMonster);
            return;
        }

        // ===== 修点②（2026-11-20 二次拍板⑤）：机器人死亡奖励分支 =====
        // Mercenary 不走下面的 Monster 分支（m==null 直接 return，只有缓存清理生效）：
        // 友方机器人（救场/入场救援生成）零奖励零计数，只走上面的缓存清理；
        // 敌方机器人（敌对乱入生成）当怪处理：击杀计数 + 击杀任务 + 掉卷轴（按难度分档）。
        if (monster is Mercenary)
        {
            Mercenary mc = (Mercenary)monster;
            if (mc.isAlly) return;   // 友方：什么都不发，直接 return（缓存清理已在开头做过）
            RunStats.KillCount++;
            SaveSystem.Instance?.Data?.CountKill(false);   // 机器人非 Boss，照下方 :29 Monster 分支口径传 false
            GrantIntruderScrollReward(mc);
            // 【2026-11-30 修·阿刃死后不结算】敌方佣兵（敌对乱入/竞技场）也占 wave.aliveCount 与 monsters 列表，
            // 最后一杀若是它，旧代码在这里直接 return，跳过下方「本波清完 → 推下一波 / 进通关链」的唯一判定
            // → 场上已无活怪却既不刷下一波也不结算，英雄无目标只能继续推图。与 Monster 分支同一个出口。
            NotifyWaveClearAfterKill();
            return;
        }

        Monster m = monster as Monster;
        if (m == null) return;

        // 【2026-12-29】层级击杀反馈：精英 / 首领击杀追加震屏（普通档表值 0 = 保持现状）；
        // 受 THREAT_FX_ENABLED 总开关 + COMBAT_JUICE_CAMERA_SHAKE 约束；顿帧仍走既有 OnKillFinisher，不叠加。
        if (GameConfig.COMBAT_JUICE_CAMERA_SHAKE && CombatTuningTable.GetBool("THREAT_FX_ENABLED", true))
        {
            var tierRow = MonsterTierVisualTable.Get(m.TierValue);
            if (tierRow.killShakeAmp > 0f)
                CombatJuice.Shake(tierRow.killShakeAmp, tierRow.killShakeDur);
        }

        RunStats.KillCount++;
        if (m.IsEliteWave)
        {
            RunStats.EliteKillCount++;
            // 【2026-11-24】Boss 死时有专属播报，不再重弹「精英击破！」（Boss 波可能同时带精英标记）
            if (!_eliteToastShownThisStage && !m.IsBossUnit)
            {
                _eliteToastShownThisStage = true;
                GlobalToastUI.ShowFlythrough("精英击破！");
            }
        }
        if (m.IsBossUnit)
        {
            RunStats.BossKillCount++;
            // 【2026-11-24 主人拍板】Boss 击杀专属播报，给足击杀激动感（复用精英飞字，不碰 timeScale/镜头/压暗）
            GlobalToastUI.ShowFlythrough(GameConfig.BOSS_KILL_FLYTEXT, 3);   // 【2026-12-29】首领档飞字加大加亮
        }

        // 【2026-10-29】每日任务击杀计数（除害/清剿 = 非 Boss，精英算小怪；弑君 = Boss）
        SaveSystem.Instance?.Data?.CountKill(m.IsBossUnit);

        // 佣兵币产出（2026-10-07 主人拍板：「击杀精英1个 击杀Boss两个」）。
        // Boss 优先、不与精英叠加（Boss 波可能同时带精英标记，叠加会变成 3）。
        // 发放只走 ResourceWallet.GrantMercGold 这一个出口（铁律 15）。
        // 【2026-10-11 主人拍板】「现在暂时先不用给佣兵币 等以后再说」→ 发放整条停掉。
        // 开关在 GameConfig.MERC_GOLD_GRANT_ENABLED，改回 true 即恢复，下面两行的数值不用动。
        if (GameConfig.MERC_GOLD_GRANT_ENABLED)
        {
            if (m.IsBossUnit)
                ResourceWallet.GrantMercGold(GameConfig.MERC_GOLD_PER_BOSS, "击杀Boss");
            else if (m.IsEliteWave)
                ResourceWallet.GrantMercGold(GameConfig.MERC_GOLD_PER_ELITE, "击杀精英");
        }
        // 【2026-11-24 主人拍板】天赋石改必掉：精英 2 颗、Boss 5 颗（Boss 优先、不与精英叠加，与佣兵币同口径）。
        // 【2026-12-27 口径·单一真源】主线正式关查 stage_drop_rule.csv（Elite/Boss 行，第 1 章无行 → 整章不掉）；
        // 支线岛查 activity_drop.csv（mode=SideIsland, key=Elite/Boss, dropType=TalentStone）。
        // 其它模式（活动副本 / 羁绊 / 竞技场 / 终章 / 裂隙 / 引导）一律不掉
        //（无限裂隙层首通宝箱另走 SettleEndlessStageClear）。Boss 优先、不与精英叠加。
        float talentRate = 0f;
        StageDropRuleTable.Rule talentRule = null;
        ActivityDropTable.Rule islandTalentRule = null;
        if (IsSideIsland && (m.IsBossUnit || m.IsEliteWave))
        {
            islandTalentRule = ActivityDropTable.Find(ActivityDropTable.ModeSideIsland,
                m.IsBossUnit ? "Boss" : "Elite", ActivityDropTable.DropKind.TalentStone);
            if (islandTalentRule != null) talentRate = islandTalentRule.rate;
        }
        else if (IsFormalMainRun && (m.IsBossUnit || m.IsEliteWave))
        {
            talentRule = StageDropRuleTable.Find(CurrentChapter, m.IsBossUnit ? "Boss" : "Elite",
                StageDropRuleTable.DropKind.TalentStone);
            if (talentRule != null) talentRate = talentRule.rate;
        }
        if (talentRate > 0f && Random.value < talentRate)
        {
            int talentAmount = talentRule != null ? StageDropRuleTable.RollCount(talentRule)
                             : islandTalentRule != null ? ActivityDropTable.RollCount(islandTalentRule)
                             : 0;
            if (talentAmount > 0)
            {
                ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, talentAmount, save: false, notify: true);
                // 【2027-01-01】胜利界面出现的天赋石也给地面掉落演出（发奖口径不变，只补掉落表现）
                SpawnLootDropFx(LootDropTable.DropKind.TalentStone, talentAmount, EquipDropOrigin.From(m));
            }
        }
        // 【2026-10-21 主人拍板】击杀发局内抽奖币：普通 10 / 精英 25 / Boss 50（Boss 优先、不与精英叠加，
        // 与上面佣兵币同款判定结构）。发放唯一出口 = AddRunGold(countsAsEarned:false) → 局内抽奖币池
        // currentGold（带不出本局，与 SlotMachineSystem 同口径）；HUD 抽奖币数字由
        // AddRunGold → NotifyPoolGoldChanged 自动刷新，这里不手动刷。
        // 金币副本有自己的击杀掉金经济（killGoldMul=1 旧路径原样），不发防双发；引导局照发保持一致。
        // 徽记副本（2026-10-23 主人拍板「徽记副本不给金币」）：局内抽奖币同样不发，只发徽记。
        // 卷轴副本（2026-10-24）：照徽记口径，局内抽奖币不发，只发招募卷轴。
        // 礼物副本（2026-10-26）：照徽记/卷轴口径，局内抽奖币不发，只发好感礼物。
        // 无限裂隙（2026-10-23 主人拍板「活动副本和无限…这里不掉抽奖币」）：击杀同样不发，
        // 只有每层免费抽 3 次（2026-11-15 口径，唯一出口 SlotMachineDefs.EndlessFreeDrawsForRun）；
        // 通关补贴抽奖币已按同日口径对裂隙停发。
        // 【2026-11-29 主人拍板】表现不再用 DamageTextSystem.SpawnGoldText（怪头顶飘像加血），
        // 改到顶栏 DraftDisplay 抽奖券条上弹「+N」。数字本身仍走 AddRunGold → NotifyPoolGoldChanged。
        // ⛔【2026-12-16 主人拍板「局内取消抽奖、改杀怪掉装备」】「击杀发局内抽奖币」整段下线（下线≠删除，
        // 代码原样注释保留便于回退；GameConfig.KillGoldNormal/Elite/Boss 常量保留不删）：
        // 局内不再有抽奖币这个单位，击杀改为按档位掉装备（唯一入口 TryDropEquipOnKill → EquipDropDefs）。
        // 原口径备查：ch1/ch2 普通 10 / 精英 25 / Boss 50，ch3 起 5/12/25，右列天赋「敛财」+10%/级。
        //if (!IsGoldDungeon && !IsBadgeDungeon && !IsScrollDungeon && !IsGiftDungeon && !IsEndlessRift)
        //{
        //    int killGold = m.IsBossUnit ? GameConfig.KillGoldBoss(CurrentChapter)
        //                 : m.IsEliteWave ? GameConfig.KillGoldElite(CurrentChapter)
        //                 : GameConfig.KillGoldNormal(CurrentChapter);
        //    float goldBonus = SlotMachineSystem.KillGoldBonus();
        //    if (goldBonus > 0f)
        //        killGold = Mathf.Max(1, Mathf.RoundToInt(killGold * (1f + goldBonus)));
        //    AddRunGold(killGold, countsAsEarned: false);
        //    BattleUI.Instance?.ShowDraftCoinGain(killGold);
        //}
        // 【2026-12-16】杀怪掉装备：模式门 / 档位 / 掉率 / 严格变强过滤全在 EquipDropDefs + EquipDrop 分部。
        // 小怪只落地不弹窗；精英 / Boss 当场演出 + 开奖卡。引导局不走随机掉落：
        // 在 TryDropEquipOnKill 里转 TryDropTutorialOnKill，只打第 2 个怪必掉 1 件（其余击杀不掉）。
        TryDropEquipOnKill(m);
        // 【2027-01-01 主人拍板「金币也可以掉落 其他道具也可以掉落 只要是最后战斗胜利界面出现的都可以掉落」】
        // 主线击杀按 loot_drop.csv 额外掉金币 / 洗练石 / 强化材料 / 钻石 / 招募卷（引导 / 竞技场 / 裂隙 / 资源副本不走）。
        TryDropLootOnKill(m);
        // 【2026-11-09 主人拍板「金币按文案设定来发」】金币本金币改按文案总额逐怪分摊
        //（普通 500 / 困难 800 / 噩梦 1200，= 冒险页详情文案同一真源 GetGoldDungeonClearGold）：
        // 权重 普通1/精英2/Boss5（真源 ActivityDungeonDefs），按累计权重占比发放、末只补齐零头
        // → 顶栏金币条累计 = 结果界面总额 = 详情文案。旧的关卡固定金那笔对金币本已跳过
        //（BeginRewardSequence），不会双发。
        if (IsGoldDungeon)
            GrantGoldDungeonKillGold(m);
        // 2026-09-26 主人拍板：累计本关物理/魔法击杀数，用于掉落按类型分池（主导类型 = 数量多者）。
        if (m.IsMagicType) _magicKills++;
        else _physicalKills++;
        if (m.LastDamageSource != null && m.LastDamageSource.isAlly)
            RecordAllyKill(m.LastDamageSource);
        // 【2026-11-05 难度隔离】冒险日志属普通主线收集内容，难度局不写（唯一出口 NormalOnlyContentAllowed）
        if (NormalOnlyContentAllowed(BattleDifficulty))
            AdventureLogAchievements.OnMonsterKilled(m, CurrentChapter);
        // 隐藏经验照旧只管裂缝掉落稀有度；【2026-10-25 主人拍板「玩家升级按完成的一次关卡给一次经验」】
        // 击杀不再喂玩家可见等级（经验唯一入口 = LevelSystem.AddStageClearExp，主线/支线完成关卡才给）
        HiddenLevelSystem.AddKillExp(m);

        // 【2026-11-28 主人拍板·覆盖 11-26 口径】佣兵战斗等级改回打怪得经验、经验满升级：
        // 击杀者全额、其他存活佣兵半额；抽卡升级卡改为给经验（不再是抽一次直接 +1 级）。
        // 唯一涨级出口 = MercLevelSystem.AddExp，本处只负责按击杀归属派发经验值。
        GrantMercKillExp(m);

        // 连杀：累计击杀连击数（≥3 起会在下方兑现额外金币，见 COMBO_BONUS_GOLD）
        float now = Time.time;
        if (now - _lastKillTime <= GameConfig.COMBO_WINDOW)
            _killCombo++;
        else
            _killCombo = 1;
        _lastKillTime = now;
        SyncKillComboHaste();
        if (_killCombo > RunStats.MaxKillCombo)
            RunStats.MaxKillCombo = _killCombo;
        // 【2026-10-19 主人拍板】右上角「击败」改成常驻累计计数（总数、不消失、跨关卡累计），
        // 不再显示连杀数；连杀本身的速度加成/金币奖励逻辑不动（_killCombo 照旧）。
        BattleSideHud.Instance?.SetKillTotal(RunStats.KillCount);
        CombatJuice.Instance?.OnKillCombo(_killCombo);
        CombatJuice.Instance?.OnKillFinisher(m);
        // 2026-11-13 雷击奥义改独立 CD：击杀充能回调整条移除，保留击杀计数/连杀等其它逻辑。

        // 连杀续杯（R2）：连杀≥阈值时回少量血，高连击回得更多，让"连"成为资源
        // 2026-10-09 主人拍板：连杀不再回血，总开关关掉（不是删逻辑，想恢复改开关即可）
        if (GameConfig.COMBO_HEAL_ENABLED && _killCombo >= GameConfig.COMBO_HEAL_MIN_COMBO && Hero.Instance != null)
        {
            var hero = Hero.Instance;
            float maxHp = hero.attr != null ? hero.attr.GetAttr(AttrType.MaxHp) : 0f;
            if (maxHp > 0f)
            {
                int heal = GameConfig.COMBO_HEAL_PER_KILL
                           + Mathf.FloorToInt(_killCombo / 5f) * GameConfig.COMBO_HEAL_STEP;
                hero.currentHp = Mathf.Min(maxHp, hero.currentHp + heal);
                DamageTextSystem.Instance?.SpawnHealText(hero.transform.position, heal);
            }
        }


        _defeatedMonsterKills++;
        int goal = GetStageMonsterGoal();
        int defeated = Mathf.Clamp(_defeatedMonsterKills, 0, goal);
        BattleUI.Instance?.UpdateQuest(_stageQuestObjective, defeated, goal, StageQuestClearGold);

        // 技能蓝条改由受击/攻击涨，击杀不再加能量
        // 【2026-11-05 难度隔离】击杀成就属普通成就，难度局不写；图鉴同属普通主线收集（唯一出口 NormalOnlyContentAllowed）
        if (NormalOnlyContentAllowed(BattleDifficulty))
        {
            AchievementSystem.Instance?.OnKillMonster(CurrentChapter, m.config != null && m.config.isBoss);

            // 图鉴：击败解锁完整描述；未见过则顺带记遭遇并发里程
            if (m.config != null)
                AdventureCodex.MarkMonsterDefeated(m.config.id);
        }

        BattleUI.Instance?.UpdateSkillEnergy(0, PlayerSkillEnergyPeak);
        // 佣兵蓝条按槽循环（长度 = RunLoadout.MaxRunMercs，别再写死第 1/第 2 位）
        for (int i = 0; i < mercMp.Length; i++)
            BattleUI.Instance?.UpdateSkillEnergy(i + 1, GetMercMp(i));

        // 本波清完 → 播「下一波来袭」（唯一出口：Monster 与敌方佣兵两条击杀路径都走 NotifyWaveClearAfterKill）
        NotifyWaveClearAfterKill();
    }

    /// <summary>
    /// 【2026-12-25 小队战术 AI】撤退出屏的普通怪静默退场（口径照 <see cref="DespawnBountyExtra"/>）：
    /// 不算击杀（不触发 OnMonsterDead：无击杀数/掉落/经验/连杀/清波广播），
    /// 直接移出 monsters、失效存活缓存、退订死亡事件、回池隐藏。
    /// 清波/通关由 Update 每帧按 CountAliveMonsters()==0 轮询自然推进（BattleManager.Waves.cs:2283/2336），
    /// 非引导局不依赖击杀通知（引导局 SkipWaveAnnounce 且小队 AI 不介入）。
    /// </summary>
    internal void DespawnMonsterSilently(Monster m)
    {
        if (m == null) return;
        monsters.Remove(m);
        InvalidateAliveMonsterCache();
        m.OnDead -= OnMonsterDead;
        if (!m.isDead && m.gameObject != null && m.gameObject.activeSelf)
            PoolManager.Instance?.Release(m.gameObject);
    }

    /// <summary>
    /// 【2026-11-30】击杀后的清波判定（原 Monster 分支末尾那段，抽成单一出口）：
    /// 延迟到本帧列表清理后判断，用协程下一帧。
    /// <para>必须两条击杀路径都调：<see cref="UnitBase.OnDead"/> 来自 <see cref="Monster"/> 时是常规怪；
    /// 来自敌方 <see cref="Mercenary"/>（敌对乱入 / 竞技场）时也是本波的一员（生成时已 wave.aliveCount++）。</para>
    /// </summary>
    void NotifyWaveClearAfterKill()
    {
        if (CountAliveMonsters() <= 1) // 含即将移除的自己，下一帧会清；用 <=1 更稳
        {
            if (!Rules.SkipWaveAnnounce && _waveAnnounceCo == null && !_allWavesSpawned)
                StartCoroutine(CoCheckWaveClearNextFrame());
        }
    }

    /// <summary>
    /// 【2026-11-28 主人拍板】打怪给佣兵发战斗经验：击杀者全额、其他存活佣兵半额。
    /// <para>击杀归属取 <see cref="UnitBase.LastDamageSource"/>（UnitBase.Damage.cs:74 赋值），
    /// 与上方 RecordAllyKill 同一口径；玩家补刀时无全额得主，全员拿半额。</para>
    /// <para>经验值复用隐藏经验的击杀三档常量（GameConfig.Progression.cs 的 HIDDEN_EXP_KILL_*；
    /// 12-31 降一档后 = 6/15/38），不另造一份数值；满级与连升多级由 MercLevelSystem.AddExp 统一处理。</para>
    /// </summary>
    void GrantMercKillExp(Monster m)
    {
        var mm = MercenaryManager.Instance;
        if (mm == null) return;
        var alive = mm.GetActiveMercs();
        if (alive == null || alive.Count == 0) return;

        int exp = m.IsBossUnit ? GameConfig.HIDDEN_EXP_KILL_BOSS
                : m.IsEliteWave ? GameConfig.HIDDEN_EXP_KILL_ELITE
                : GameConfig.HIDDEN_EXP_KILL_NORMAL;

        Mercenary killer = m.LastDamageSource as Mercenary;
        if (killer != null && !killer.isAlly) killer = null;   // 敌方佣兵补刀不算我方得主

        for (int i = 0; i < alive.Count; i++)
        {
            var merc = alive[i];
            if (merc == null) continue;
            string key = !string.IsNullOrEmpty(merc.hireId) ? merc.hireId : merc.mercId;
            if (string.IsNullOrEmpty(key)) continue;
            // 【2026-12-16 主人拍板】引导阶段塔克不要升级：引导局里塔克（含救场剧情转正后、天降替身）
            // 一律不吃击杀经验，不出现「塔克 升至 LvN」引导期升级播报；转正进队后也不开算。
            // 正式局无此闸（塔克正式获取后照常吃经验升级）。
            if (IsTutorialRun && (key == StoryProgress.TutorialMercHireId || RunLoadout.FindMerc(key) == null)) continue;

            int gain = merc == killer ? exp : Mathf.Max(1, exp / 2);
            MercLevelSystem.AddExp(key, gain, out int levelsGained);
            // 【2026-11-28 主人拍板】每次得经验都在对应头像经验条上飘绿色 "+gain"（含未满级/未升级）
            BattleUI.Instance?.PlayMercExpGainEffect(key, gain);
            if (levelsGained <= 0) continue;   // 没升级只攒经验，不落盘/不刷场（UI 每 0.1s 自己读）

            SaveSystem.Instance?.Save();
            RunDraftDirector.Instance?.RefreshMercUnit(key);
            // 【2026-12-31 主人拍板】佣兵升级不再出飞字通知（黑横条）：
            // 只保留头像槽升级粒子特效 + 头像升级气泡台词（下方两处）。
            // GlobalToastUI.ShowFlythrough($"{merc.DisplayName} 升至 Lv{MercLevelSystem.LevelOf(key)}");
            // 升级特效 = 头像槽上美术摆的 effect（MagicDust）。之前「看不到」是两个原因，
            // 已在 BattleUI.TuneLevelUpFx 里修：粒子速度按世界尺度给的（400~1400px/s，0.1s 飞出屏幕）
            // + 渲染 sortingOrder 21 被根画布 950 压住。这里只管调用，参数矫正归 CharacterBar。
            BattleUI.Instance?.PlayMercLevelUpEffect(key);
            // 【2026-11-28】战场上再放一次（佣兵本人脚下，复用包里现成的 ally_atk_up）：
            // 打怪升级时玩家盯的是战场，头像栏在最上面，只修头像那支还是容易「什么都没看见」。
            if (merc != null)
                BattleVFXSystem.Instance?.PlayMercLevelUp(merc.transform.position);
        }
    }

    // ===== 修点②（2026-11-20 二次拍板⑤）：敌对乱入机器人掉卷轴 =====
    /// <summary>掉卷轴数量按难度分档（0 普通 / 1 困难 / 2 噩梦），三档同类型（普通招募卷）数量递增；实测可调。</summary>
    static readonly int[] IntruderScrollCount = { 1, 2, 3 };

    /// <summary>
    /// 敌对乱入机器人死亡掉「普通招募卷」：不进金币、不新开奖励系统。
    /// 库存唯一出口 = SaveData.mercScrollCommon（SaveData.cs:876，与 Boss 掉卷 Settlement.cs:250 同字段；
    /// mercScrollRare 已折算废弃，mercScrollLegendary 是高级档不适用「同类型」口径）。
    /// 提示照现有掉落 toast 风格（Boss 掉卷 Settlement.cs:260 / 精英击破 MonsterDeath.cs:23）简短一行。
    /// </summary>
    void GrantIntruderScrollReward(Mercenary victim)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            Debug.LogError("[BattleManager.MonsterDeath] 敌对乱入卷轴奖励：SaveSystem.Instance/Data 为空，未发放（BattleManager.MonsterDeath.cs GrantIntruderScrollReward）");
            return;
        }
        // 【2026-12-27 口径·单一真源】主线是否掉乱入卷轴查 stage_drop_rule.csv 的 IntruderScroll 行
        //（第 1 章无行 → 不掉；第 2 章起才掉；其它模式不变）。
        if (IsFormalMainRun && !StageDropRuleTable.Has(CurrentChapter, "*", StageDropRuleTable.DropKind.IntruderScroll)) return;
        int diff = BattleDifficulty;
        if (diff < 0 || diff >= IntruderScrollCount.Length)
        {
            Debug.LogError($"[BattleManager.MonsterDeath] 敌对乱入卷轴奖励：未知难度 {diff}，未发放（BattleManager.MonsterDeath.cs GrantIntruderScrollReward）");
            return;
        }
        int count = IntruderScrollCount[diff];
        data.mercScrollCommon += count;
        GlobalToastUI.ShowFlythrough($"敌对乱入掉落 普通招募卷×{count}");
        // 【2027-01-01】胜利界面 / 地面掉落表现：卷轴进结算奖励格 + 在死者身上出掉落演出（发奖口径不变）
        RunStats?.AddActivityReward("普通招募卷轴", count,
            CommonIconSprites.Load(LootDropTable.IconKey(LootDropTable.DropKind.ScrollCommon)));
        SpawnLootDropFx(LootDropTable.DropKind.ScrollCommon, count, EquipDropOrigin.From(victim));
    }

    IEnumerator CoCheckWaveClearNextFrame()
    {
        yield return null;
        if (!isInBattle || _stageCleared || _portalActive) yield break;
        // 【2026-11-23 狗营救分镜】演出占用战场期间不判清场/不推下一波：
        // 末波清空时狗还在被打跑 / 播点评，先让演出播完；演出 finally 会补一次通关判定
        // （TryStartStageClearAfterCutscene），不会因此漏结算。
        if (CutsceneOccupyingBattlefield) yield break;
        if (CountAliveMonsters() > 0) yield break;
        if (FindNextUnspawnedWaveIndex() < 0)
        {
            _allWavesSpawned = true;
            StopWaveCountdown();
            // 正式关：末波清完立刻进宝箱，不空等下一帧 Update
            if (!SuppressStageClear && !_rewardSequenceStarted && !_stageCleared && !_portalActive
                && _totalMonstersSpawnedThisStage > 0 && CountAliveMonsters() == 0)
                StartStageClearRewardSequence();
            yield break;
        }
        BeginNextWaveCountdown();
    }

    // ============================================================
    // 玩家技能释放（由头像点击触发）
    // ============================================================

    /// <summary>释放玩家技能（需要能量满）— 头像点击。执行在 SkillCastService。</summary>
    public bool TryUsePlayerSkill() => SkillCast.TryUsePlayerSkill();

    /// <summary>
    /// 手动模式：释放<b>指定</b>技能槽（技能栏点第 slot 格）。
    ///
    /// <para>【2026-11-24 主人拍板】与自动链共用 <c>SkillCastService.TryUsePlayerSkillSlot</c> ——
    /// 那里已经统一过 GCD / 蓝量 / 场上目标 / 治疗读条 / 残血闸。这里只补自动链在
    /// <c>PlayerSkillPassive.TickAutoCast</c> 里做过、而释放函数本身不查的三道「调用方上下文」闸。</para>
    ///
    /// <para>【2026-12-28 主人拍板】引导局不再拦非教学拍的携带技能（能放就放）；
    /// 返回 false 时由 <paramref name="failReason"/> 回传具体原因，调用方（技能栏）给明确提示，
    /// 不再一律退回「弹技能详情」。</para>
    /// </summary>
    public bool TryUsePlayerSkillAt(int slot) => TryUsePlayerSkillAt(slot, out _);

    public bool TryUsePlayerSkillAt(int slot, out string failReason)
    {
        failReason = null;
        if (slot < 0) { failReason = "技能槽无效"; return false; }
        if (!UnitsCanAct) { failReason = "战斗暂不可行动"; return false; }        // 开战演出 / 结算 / 冻结
        if (BattleLootMode.Active) { failReason = "领奖中暂不能释放"; return false; } // 领奖模式
        if (CareerSkillExecutor.IsCharging) { failReason = "冲锋中暂不能释放"; return false; }

        return SkillCast.TryUsePlayerSkillSlot(slot, true, out failReason);
    }

    /// <summary>释放佣兵技能（槽位 index 0/1）— 手动模式</summary>
    public bool TryUseMercSkill(int mercIndex)
    {
        if (MercSkillMigrate.IsMercSkillAutoCast()) return false;
        if (mercIndex < 0 || mercIndex >= mercMp.Length) return false;

        // 【2026-11-11】与蓝条 / 扣蓝同源于槽位解析：场上列表阵亡后会压缩前移，按 index 取会点错人。
        Mercenary merc = MercAt(mercIndex);
        if (merc == null || merc.isDead) return false;
        if (merc.SkillCaster == null || !merc.SkillCaster.HasActiveSkill) return false;

        // 2026-10-06：手动模式的「能量满」判定换成 MP 闸门，扣蓝统一走 MercSkillCaster.TryCast
        // → BattleManager.TrySpendMercMp，这里不再自己清零（UI 由扣蓝出口负责刷）。
        return merc.SkillCaster.TryCast(manual: true);
    }

    /// <summary>佣兵主动技施放入口（自动/手动共用）。执行在 SkillCastService。</summary>
    public bool TryCastMercActiveSkill(Mercenary merc, string skillId, bool manual)
        => SkillCast.TryCastMercActiveSkill(merc, skillId, manual);

    /// <summary>读条前预判：这一发治疗有没有人需要（与 TryCastMercActiveSkill 的满血闸同源，唯一出口）。</summary>
    public bool MercHealHasPatient(Mercenary merc) => SkillCast.MercHealHasPatient(merc);

    SkillSystem.ActiveSkill ResolveSkill(string skillId) => SkillCast.ResolveSkill(skillId);


    // ============================================================
    // 关卡通关
    // ============================================================

    #endregion
}
