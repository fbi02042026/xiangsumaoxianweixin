using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-10-17 由 BattleManager.cs 纯位移拆出（手法 B，无逻辑改动）
public partial class BattleManager
{
    #region 波次系统
    // === 波次系统（规划/出怪在 WavePlanner；此处只留本局状态） ===
    WavePlanner _wavePlanner;
    internal WavePlanner Planner => _wavePlanner ?? (_wavePlanner = new WavePlanner(this));
    /// <summary>本关抽到的关卡模式名；空 = 没走模式逻辑（仍是旧均分波次）。UI 播报用。</summary>
    public string StageModeName => _wavePlanner != null ? _wavePlanner.StageModeName : "";
    /// <summary>本关模式的播报文案（如「两侧都有敌人」），给玩家 3 秒读条时间。</summary>
    public string StageModeTelegraph => _wavePlanner != null ? _wavePlanner.StageModeTelegraph : "";

    internal List<WaveData> _waves = new List<WaveData>();
    internal int _totalWaves = 0;
    internal bool _allWavesSpawned = false;
    private bool _stageCleared = false;
    internal int _totalMonstersSpawnedThisStage = 0;
    // 2026-09-26 主人拍板：按本关击杀的物理/魔法怪数量推导「主导怪物类型」，用于掉落按类型分池。
    int _physicalKills, _magicKills;
    /// <summary>当前进行中的波次下标；-1=尚未开刷</summary>
    internal int _activeWaveIndex = -1;
    private bool _waveAnnounceRunning;
    Coroutine _waveAnnounceCo;
    // 【2026-11-14 撤除】_waveGatePlayed「全关只播一次 Gate」的闸门已由「跨大波才播」取代，
    // 字段本身没有读取方了，按不留死字段的口径整段删掉（播报条件见波清链 crossRound）。
    // 【2026-10-17 主人报「切屏回来战斗卡住，人物站着不动」】波次闸门看门狗计时（真实时间）
    float _waveGateStuckSec;
    // 【2026-11-30 主人「什么时候都不要卡住关卡」】关卡流转看门狗计时（真实时间，见 TickStageFlowWatchdog）
    float _stageSettleStuckSec;
    float _cutsceneReleaseStuckSec;
    /// <summary>场清波尽却没人结算，连续多少秒判定为流程卡死（只兜卡死，不兜挂机：场上必须有怪才不累计）。</summary>
    const float STAGE_SETTLE_STUCK_SEC = 3f;
    /// <summary>演出占用战场却迟迟不释放的容忍秒数（正常狗营救全程 10s 内，30s 说明协程被切/异常）。</summary>
    const float CUTSCENE_RELEASE_STUCK_SEC = 30f;
    /// <summary>连杀计数</summary>
    private int _killCombo;
    private float _lastKillTime;
    /// <summary>
    /// 【2026-11-13 主人拍板】波流式衔接协程句柄：上一波出完后隔 WAVE_STREAM_GAP_SEC 秒
    /// 直接刷下一波（不等清场）。收口点：StopBattleSpawnCoroutines / ResetWaveProgress / StopWaveStream。
    /// </summary>
    Coroutine _waveStreamCo;
    /// <summary>友军连杀加速倍率（1~1.5）。</summary>
    public float KillComboSpeedMul { get; private set; } = 1f;

    void SyncKillComboHaste()
    {
        KillComboSpeedMul = GameConfig.GetKillComboSpeedMul(_killCombo);
    }

    // === 技能能量 ===
    /// <summary>
    /// 玩家技能能量 0~1，<b>每个技能槽各一条</b>（V6）。索引 = RunLoadout 的技能槽序。
    /// 只在盟友受击时按「伤害/最大生命」回充（见 AddCombatSkillEnergy），<b>冷却中的槽不充能</b> —— 这条是天然错峰的关键。
    /// 【2026-12-24 主人拍板「不要可调整顺序的设定了」】槽序不再代表释放优先级，技能满足自身条件（冷却/触发/蓝）即可释放。
    /// </summary>
    #endregion
    #region 关卡加载与波次执行

    // —— 本关掉落快照基线（冒险页获得奖励弹窗用，见 AdventureRewardNotice）——
    long _stageGoldEarnedAtStart;
    int _stageTalentAtStart;
    int _stageMatsAtStart;
    int _stageEquipCountAtStart;
    /// <summary>本关开始时 RunStats.EnchantStoneGained（2026-12-27：获得奖励弹窗展示本关洗练石差值）。</summary>
    int _stageEnchantAtStart;

    /// <summary>进关时记一次 RunStats 基线；关末差值 = 本关实际掉落（唯一口径，别处不要再算一遍）。</summary>
    void SnapshotStageRewardBaseline()
    {
        _stageGoldEarnedAtStart = RunStats != null ? RunStats.GoldEarned : 0;
        _stageTalentAtStart = RunStats != null ? RunStats.TalentGained : 0;
        _stageMatsAtStart = RunStats != null ? RunStats.DecomposeMatDelta : 0;
        _stageEquipCountAtStart = RunStats != null && RunStats.EquipGains != null ? RunStats.EquipGains.Count : 0;
        _stageEnchantAtStart = RunStats != null ? RunStats.EnchantStoneGained : 0;
    }

    public void LoadStage(StageData stage)
    {
        MonsterStatsTable.Reload();
        StageDropTable.Reload();
        StageSpawnTable.Reload();
        TutorialBattleTable.Reload();
        MonsterAttackStyleTable.Reload();
        BattleQuestTable.Reload();
        SpritePickWeightTable.Reload();
        WaveSlotTable.Reload();
        ChapterStatScaleTable.Reload();
        ChapterRouteTable.Reload();
        StageEventTable.Reload(); // 事件层 V1.0：每关重载（缺表/关闭时 Draw 返回 null，回退无事件）
        BossStageVariantTable.Reload(); // Boss 关变体 V1.0：每关重载（缺表/关闭时回退「只有 Boss 本体」）

        currentStage = stage;
        // 【2026-10-22 新增】本关掉落快照基线：关末用「现值 − 基线」算本关实际掉落，
        // 供冒险页「获得奖励」弹窗（AdventureRewardNotice，与结算同账不新造数值）。
        SnapshotStageRewardBaseline();
        ClearAllMonsters();
        // 【2026-11-14 主人报「怪物信息也带到了下一关」】进关唯一出口统一清零：
        // 词条怪图标栈 / 本场去重表 / 还开着的怪物信息弹窗（原地换关不切场景，不在这里清就会跟过去）。
        AffixMonsterNoticeUI.ResetForNewStage();
        _waves.Clear();
        _totalWaves = 0;
        _allWavesSpawned = false;
        _stageCleared = false;
        _portalActive = false;
        _rewardSequenceStarted = false;
        ResetPortalGateState();
        _totalMonstersSpawnedThisStage = 0;
        // 【2026-10-05 波次排查】一局内连打多关时，任务金币只发第一关：
        // _stageQuestGoldGranted 原先只在 StartNewRun 复位，LoadStage 没复位，
        // 第 1 关领过之后永久为 true → 第 2 关起 TryGrantStageQuestGold 直接 return。
        _stageQuestGoldGranted = false;
        _physicalKills = 0;
        _magicKills = 0;
        _eliteToastShownThisStage = false;
        AllowMonsterMapEnter = false;
        // 纯冷却制：清能量换成「解除间隔 + 按槽位错峰上初始 CD」
        ResetPlayerSkillGcd();
        PrimePlayerSkillOpeningCooldowns();
        // 上一局/上一关残留的攻击/防御/暴击增益（定时增益层）必须清掉，否则会跨关带着走
        Hero.Instance?.attr?.ClearTimedBuffs();
        // 🔴【2026-11-12 主人拍板「必须是单关的」】上一关 Boss 三选一的战意在开场撤销：
        // run 三件套回第一章存档基线、tempBuffs 只按引用摘掉本关那一条（石像赐福等整局 buff 不动）。
        // 必须放在下面读取 heroMaxHp 之前，否则进关回血还会按上一关加过属性的上限算。
        RevertBossStageBlessing();
        // 【战斗白夜天气 T5】本关天气 debuff 挂摘（BattleManager.WeatherBuff.cs，独立引用字段）：
        // 订阅 BattleAtmosphere.OnChanged，与下方 T2 的 ApplyForStage 同步；同时装配 T3/T6 表现控制器（懒创建，随场景销毁）。
        BindWeatherBuffToAtmosphere();
        ResetMpForNewStage();
        HeroThunderUltimate.Instance?.ResetForBattle();
        // 2026-11-13 职业自带技能：每关重新送 30% 起步槽，攒槽不跨关继承。
        // 2026-11-13：ApplyForBattle 不是每关都走，这里兜住组件与事件订阅（幂等）。
        PlayerPassiveCombat.EnsureCareerAttached(Hero.Instance);
        PlayerPassiveCombat.Instance?.ResetCareerChargeForStage();

        float startX = GetStageStartX();
        float z = unitRoot != null ? unitRoot.position.z : 0f;
        // 只摆玩家/佣兵，不要改写用户的 SpawnPoint 坐标
        GameConfig.SetWorldPosition(hero.gameObject, new Vector3(startX, UnitBase.GROUND_Y, z));
        // 【2026-10-20 主人拍板·方案C】进关不再满血：血量跨关延续 + 基础回复 30%（STAGE_ENTRY_HEAL_PCT），
        // 恢复关回血 / 抽奖「回血N」卡 / 老虎机回血才有意义。开局满血由 Hero.InitNewRun 保证，此处对满血无副作用。
        float heroMaxHp = hero.attr.GetAttr(AttrType.MaxHp);
        hero.currentHp = Mathf.Min(heroMaxHp, hero.currentHp + heroMaxHp * GameConfig.STAGE_ENTRY_HEAL_PCT);
        GameConfig.AttachToUnitRoot(hero.transform);
        Vector3 mercBasePos = new Vector3(startX, UnitBase.GROUND_Y, z);
        MercenaryManager.Instance?.ResetMercenaries(mercBasePos);
        // 【2026-10-17】阵亡佣兵下一关复活（兑现 2026-10-06 拍板；只在新一关生效，反复重打同一关不白刷
        // —— fallenStages 由「通关」TickFallenMercsStagePassed 推进）
        ReviveFallenMercsForStage();
        // 镜头先对齐；偏左显示
        var follow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (follow != null)
        {
            follow.offset = new Vector2(GameConfig.CAMERA_FOLLOW_OFFSET_X, 0f);
            follow.SetTarget(hero.transform);
        }
        isInBattle = true;
        Time.timeScale = 1f;
        FocusMarkSystem.Ensure()?.ResetForBattle();
        BattleUI.Instance?.EnsureBattleControls();
        // 【2026-10-11 主人拍板】**点装备弹出来的那几层同样要自动关掉** ——
        // 主人原话「点击装备出来的弹窗 开始战斗要自动关闭 跟背包一样」。
        // BackpackItemActionUI = 点装备后浮出的「装备 / 分解 / 丢弃」操作层；
        // EquipStatTipUI = 装备属性浮字。开打了还糊在屏幕上会挡住战斗 UI。
        BackpackItemActionUI.Instance?.Hide();
        EquipStatTipUI.Instance?.Hide();
        BattleUI.Instance?.EnsureRunSkillSlotsRepaired();
        // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
        // BattleJoystick.Instance?.SetVisible(true);

        // 触发章节背景切换
        SwitchBattleBackground(CurrentChapter);

        // 【2026-11-19 战斗昼夜天气 T2】按章节解析一次相位/天气，引导局强制白日晴（不受表影响）。
        {
            DayPhase phase = DayPhase.Day;
            WeatherType weather = WeatherType.Clear;
            if (Mode == null || Mode.Id != BattleModeId.Tutorial)
            {
                phase = ChapterThemeMapTable.GetAmbience(CurrentChapter);
                weather = ChapterThemeMapTable.GetWeather(CurrentChapter);
            }
            if (BattleAtmosphere.Instance != null)
                BattleAtmosphere.Instance.ApplyForStage(phase, weather);
        }

        // 按关卡类型切 BGM（Loading 中会记 pending，结束后再播）。
        // 【2026-10-31 主人拍板】竞技场对战与首领/精英同用 bgm_boss（新曲「boss战」）；普通关维持 bgm_battle。
        // 【2026-11-14 主人报「背景音乐还是重叠了」】胜负 jingle 原本只在 sceneLoaded 停，
        // 「点下一关」是原地换关不切场景 → 胜利曲还在响、新关 BGM 又起 = 两首叠在一起。
        // 进关是唯一出口，这里统一停一次（幂等，没在播时什么都不做），再切 BGM。
        GameSting.Stop();
        // 【2026-11-15 主人拍板「只在精英或者 boss 出现的波次里才换 boss 背景音乐」】
        // 进关先把波级选曲状态清零，必须放在下面所有切曲分支之前：
        // 不清会带着上一关的残留，让新关第一波小怪就响 boss 曲。
        GameBgm.SetBattleStrongWave(false);
        // 【2026-11-14 主人拍板「只有 BOSS 响 boss 曲」】裂隙精英层不再共用 bgm_boss：
        // 全局 TrackForStage(Elite) = Boss 的口径给主线/活动本留着，这里只给裂隙单独分流，
        // 于是第 2 层（现为普通层）与第 5/15 层（精英）都播 bgm_battle，只有 10/20/30 层播 boss 曲。
        if (IsEndlessRift)
        {
            // 【保留 11-14「只有 BOSS 层整层响 boss 曲」】裂隙曲目在进关一次性定死，不参与波级切曲；
            // 状态同步置位，保证静音/场景恢复（GuessTrackFromScene → TrackForStage）也按整层曲走，
            // 否则会把整层 boss 曲换成普通曲。裂隙 OffersRevive=false（11-02「死亡只能返回」），
            // 没有复活恢复这条路径，别按复活去理解这里。
            bool bossLayer = stage.type == StageType.Boss;
            GameBgm.SetBattleStrongWave(bossLayer);
            GameBgm.Play(bossLayer ? GameBgm.Track.Boss : GameBgm.Track.Battle);
        }
        else if (IsArena)
            GameBgm.Play(GameBgm.Track.Boss);
        else
            GameBgm.PlayForStage(stage.type);

        // 进关即写一次中断存档（后续由 BattleStateSaver 心跳续写退出时刻）
        BattleStateSaver.Instance?.SaveBattleState();

        // 【2026-12-25】小队战术 AI：每关一次统一重置（令牌/喊话去重/放水状态）。
        // 放这里覆盖全部关卡类型（普通/精英/Boss/支线岛/裂隙/竞技场/执照）；原先只在 BuildCombatWaves 里，
        // SetupBossWave 不走 BuildCombatWaves → Boss 关不重置，上一关的放水/喊话去重与旧令牌名单会串场。
        MonsterSquadAI.ResetForBattle();

        if (Mode != null && Mode.Id == BattleModeId.Arena)
        {
            // 竞技场（2026-10-30 主人拍板「竞技场真战斗」）：不规划常规怪波——
            // 敌方 = 机器人佣兵镜像小队，开战过场结束后由 TrySpawnFirstWaveOnce 的 Arena 分支
            // 一次性生成（ArenaEnemySpawner.SpawnSquad），清场判定走 Update 的 Arena 分支。
            ArenaEnemySpawner.ResetForStage();
            Debug.Log($"[BattleManager] 竞技场建关：第{CurrentChapter}章地图（无常规怪波，敌=佣兵镜像小队）");
        }
        else if (Mode != null && Mode.Id == BattleModeId.LicenceExam)
        {
            // 执照考核（2026-12-11）：人形考官生成器复位；波表由 SetupEliteWaves → BuildCombatWaves 的 IsLicenceExam 分支规划。
            LicenceExamSpawner.ResetForStage();
            Debug.Log($"[BattleManager] 执照考核建关：第{CurrentChapter}章地图（1 波考官，{LicenceDefs.ExamTitleOf(LicenceExamIdx)}）");
            Planner.SetupEliteWaves(stage.stageIndex);
        }
        else switch (stage.type)
        {
            case StageType.Normal:
                Planner.SetupNormalWaves(stage.stageIndex);
                break;
            case StageType.Elite:
                Planner.SetupEliteWaves(stage.stageIndex);
                break;
            case StageType.Boss:
                Planner.SetupBossWave(stage.stageIndex);
                break;
            case StageType.Rest:
                isInBattle = false;
                LoadRestStage();
                break;
            default:
                // 商人/诅咒/锻造/附魔等：静默当普通战斗关
                stage.type = StageType.Normal;
                Planner.SetupNormalWaves(stage.stageIndex);
                break;
        }

        ResetWaveProgress();

        BattleUI.Instance?.UpdateCharacterSlots();
        BattleUI.Instance?.UpdateSkillEnergy(0, 0f);
        BattleUI.Instance?.RefreshBattleHud();
        // 进关把进度条归零：【2026-10-21 主人拍板】顶部进度条改按当前关波次推进，进关 = 0 进度
        if (currentStage != null)
            BattleUI.Instance?.UpdateWaveProgress(0, _waves?.Count ?? 0);
        int monsterGoal = GetStageMonsterGoal();
        var stageQuest = BattleQuestConfig.GetStageQuest(CurrentChapter, stage.type, IsGoldDungeon, BattleDifficulty);
        // 【2026-10-31 主人拍板「没有任务通关金这个」】任务不再承诺金币：StageQuestClearGold 恒 0。
        // 连带效果（都是想要的）：TryGrantStageQuestGold 因 grant<=0 自然早退（:85 / 撤离 / 引导三条路都不发）、
        // BeginRewardSequence 的 bonusGold 回落到 GetClearGold 只给无限裂隙宝箱用、HUD 任务奖励区
        // 由 BattleUI.RefreshQuestReward 按 0 隐藏（不再显示「×N」）。
        // 任务文案（stageQuest.objective）照旧，只有奖励金没了。
        StageQuestClearGold = 0;
        // 下面三行（徽记/卷轴/礼物、支线岛、竞技场 清零）在上面恒 0 后已成冗余，
        // 按「下线≠删除」保留，将来要恢复任务通关金时它们仍是各自模式的豁免口径。
        // 徽记副本（2026-10-23 主人拍板「徽记副本不给金币」）：通关金清零，产出只有徽记
        // （BattleManager.Settlement → MercGrowInventory.GrantBadgeDungeonDrops）。
        // 不清会走普通 Elite 分支拿几十块通关金，HUD 也会显示 +N 金。
        // 卷轴副本（2026-10-24）：照徽记口径，通关金清零，产出只有招募卷轴。
        if (IsBadgeDungeon || IsScrollDungeon || IsGiftDungeon) StageQuestClearGold = 0;
        // 支线岛（2026-10-23 合并方案）：不发关卡任务金，HUD 不显示 +N 金（岛金=goldReward，走岛结算链）
        if (IsSideIsland) StageQuestClearGold = 0;
        // 竞技场挑战（2026-10-30 主人拍板「打赢不发金币，只获得积分和更高的排名」）：任务通关金一并清零
        if (IsArena) StageQuestClearGold = 0;
        _stageQuestObjective = stageQuest.objective;
        BattleUI.Instance?.UpdateQuest(_stageQuestObjective, 0, monsterGoal, StageQuestClearGold);

        // 【悬赏狂潮】每关 setup 后复位悬赏状态机并按坑位/模式/教学门控布防；
        // 非悬赏关直接进 Off，不刷怪、不创建 HUD（BattleBountyHud 首帧不可见即不建物体）。
        BountyStageStarted();

        if (isInBattle)
        {
            if (Rules.DirectorOwnsWaves)
                Planner.PrepareTutorialWaves();
            PlacePartyAt(startX, z);
            TryRollMercFleeBeforeBoss();   // 【2027-01-01】Boss 关开场：低好感佣兵看到 Boss 前可能先跑（受伤过半也跑，见 Favor.cs）
            UnitsCanAct = false;
            _battleIntroFinished = false;
            _battleStartTime = Time.unscaledTime;
            _reviveUsedThisStage = false;   // 【2026-10-24】复活每关一次，关卡开始重置
            _revivedThisStage = false;      // 【2026-11-15】二次失败界面标记，同样随关卡开始重置
            EnsureMonsterPrefabReady();
            Analytics.StageStart(CurrentChapter, stage.stageIndex); // 埋点：关卡开始

            Debug.Log($"[BattleManager] LoadStage 战斗关 type={stage.type} waves={_waves?.Count ?? 0} heroX={UnitBase.GetCombatX(hero):F2}");

            if (Instance != this)
                Debug.LogError("[BattleManager] 当前实例不是单例实例！说明存在重复 BattleManager，Update/协程不会在本实例上运行");
            if (!gameObject.activeInHierarchy)
                Debug.LogError($"[BattleManager] 宿主 {gameObject.name} 未激活，协程与 Update 不会执行");

            StopBattleSpawnCoroutines();
            _battleStartCo = StartCoroutine(BattleStartSequenceCoroutine());
            MercBattleBanter.EnsureOn(this);
            // 教程关由 TutorialDirector 控刷怪，禁止硬性首波/紧急刷怪抢跑
            if (!Rules.SkipFirstWaveAuto)
                _firstWaveHardFallbackCo = StartCoroutine(CoFirstWaveHardFallback());
        }
        else
        {
            UnitsCanAct = true;
            Debug.LogWarning($"[BattleManager] 非战斗关 type={stage.type}，不刷怪");
        }
    }

    Coroutine _firstWaveHardFallbackCo;
    Coroutine _battleStartCo;   // 开战序列协程句柄（原为字符串版 StartCoroutine/StopCoroutine，难维护且走反射找方法）
    /// <summary>
    /// 战前剧情（TryPlayPreBattle）或进关抽奖进行中：硬刷兜底须等它结束，防止剧透/选卡时刷怪抢跑。
    /// 2026-09-29 起进关抽奖也复用这个标志，见 <see cref="CoStageEntryDraft"/>。
    /// </summary>
    bool _preBattleStoryPlaying;

    // 【2026-10-29 实时抽改版】正式关/金币本进关阶段「开始战斗」待办的队伍出发参数：
    // BattleStartSequenceCoroutine 暂存（那时还不能出发，要等玩家点「开始战斗」），
    // OnLiveStartFight 消费；撤离/重载经 StopBattleSpawnCoroutines 清掉，不残留。
    bool _liveStartAdvancePending;
    CameraFollow _liveStartFollow;
    /// <summary>
    /// 【2026-11-14 修「1-5 点开始战斗无反应」】玩家**已经点过**「开始战斗」的持久标记。
    /// <para>根因：Boss 关的 <c>CoBossStageBlessingChoice</c>（三选一）阻塞在「置 _liveStartAdvancePending」
    /// 之前，玩家在那一段里点开战 → <see cref="DoStartFight"/> 当场消费不到 pending → 之后协程把 pending
    /// 置上却没人再点按钮 → 队伍永久停在开战位（Editor.log 实证：怪已刷 monsters=1，全程零「出发采样」）。</para>
    /// <para>本标记只做一件事：协程走到出发点（Waves.cs 置 pending 那处）时补消费一次。
    /// 正常流程（玩家等按钮亮着点）里它同样为 true，但那时 pending 已当场消费、这里无 pending 可消费，
    /// 行为与改动前一致，不会二次出发。</para>
    /// </summary>
    bool _liveStartRequested;

    /// <summary>停掉开战/硬刷协程，避免连续 LoadStage 叠多个兜底。</summary>
    public void StopBattleSpawnCoroutines()
    {
        if (_battleStartCo != null)
        {
            StopCoroutine(_battleStartCo);
            _battleStartCo = null;
        }
        StopWaveAnnounce();
        // 【2026-11-13】波流式衔接协程一并停掉（换关/撤离/重载不残留，防旧计时串台刷怪）
        StopWaveStream();
        // 战前剧情若在播放中被打断，标志位必须复位，否则 CoFirstWaveHardFallback 会永久卡在等待里
        _preBattleStoryPlaying = false;
        // 【2026-10-29 实时抽改版】待出发的「开始战斗」一并作废（撤离/重载不残留）
        _liveStartAdvancePending = false;
        // 【2026-11-14】玩家已点标记同源作废：换关/撤离/重载后不该沿用上一关的点击意图
        _liveStartRequested = false;
        if (_firstWaveSpawnCo != null)
        {
            StopCoroutine(_firstWaveSpawnCo);
            _firstWaveSpawnCo = null;
        }
        if (_firstWaveHardFallbackCo != null)
        {
            StopCoroutine(_firstWaveHardFallbackCo);
            _firstWaveHardFallbackCo = null;
        }
        // 修点①：首波乱入剧情协程一并停（换关/撤离不残留）；_preBattleStoryPlaying 上面已复位，
        // _intruderStoryShownThisStage 由 ResetWaveProgress 清（StopCoroutine 不跑 finally，此处必须手动置空句柄）
        if (_intruderStoryCo != null)
        {
            StopCoroutine(_intruderStoryCo);
            _intruderStoryCo = null;
        }
        // 批次4（T5/T6 撤场兜底）：救场小队随换关/撤离/收尾撤场——🔴 不带到结算/下一关。
        // 正常路径已在波末收口（TickRescueSquadWaveEnd）撤过，这里幂等兜住中断路径。
        DespawnRescueSquad();
    }
    /// <summary>无视走路门槛，立刻刷下一波；失败则紧急造怪（不依赖配置/图集）</summary>
    void ForceSpawnFirstWaveNow() => Planner.ForceSpawnFirstWaveNow();

    void EmergencySpawnVisibleMonsters(int count) => Planner.EmergencySpawnVisibleMonsters(count);


    void ResetWaveProgress()
    {
        _activeWaveIndex = -1;
        _allWavesSpawned = false;
        // 【2026-11-13】换关重置波次时把流式衔接计时一并清掉，防上一关的协程串台
        StopWaveStream();
        _killCombo = 0;
        _lastKillTime = 0f;
        SyncKillComboHaste();
        CombatJuice.ResetComboToast();
        _firstWaveSpawned = false;
        _intruderStoryShownThisStage = false;   // 修点①（T8 关卡级口径）：换关允许下一关的首波乱入剧情再播
        _rescueShownThisStage = false;          // 批次4 T8（关卡级）：换关允许下一关再触发友军救场
        _rescueWaveEndHandled = false;          // 批次4 T8（关卡级）：波末成败/撤场闸随换关复位
        ResetMercFleeStage();                   // 【2027-01-01】换关：清低好感逃跑骰标记 + 作废上一关残留的逃跑协程
        _petRescueStageActive = false;          // 【2026-11-23】换关允许关 3 未通关时再演狗剧情
        ResetBattleCutscene();                  // 【2026-11-23 统一编排器】停演出协程 + 清占用标志，防串台
        // 【2026-11-30】关卡流转看门狗计时随换关清零，防上一关的静止秒数带进新一关
        _stageSettleStuckSec = 0f;
        _cutsceneReleaseStuckSec = 0f;
        _battleIntroFinished = false;
        _battleStartTime = Time.unscaledTime;
        _reviveUsedThisStage = false;   // 【2026-10-24】复活每关一次，关卡开始重置
        _revivedThisStage = false;      // 【2026-11-15】二次失败界面标记，同样随关卡开始重置
        // 【2026-10-19 主人拍板】「击败」累计计数跨关卡不重置（原 ResetCombo 已删），新一局才在 StartNewRun 归零
        BattleSideHud.Instance?.SetWaveCountdown(false, 0f, false);
    }
    /// <summary>波次为空时强制补一波（兜底）</summary>
    void EnsureAtLeastOneWave() => Planner.EnsureAtLeastOneWave();


    void ScheduleFirstWaveSpawn()
    {
        if (_firstWaveSpawned) return;
        // ===== 修点①（2026-11-20 二次拍板④）首波链剧情钩子 =====
        // 首波（triggerNode=wave1 的 EV03）走本链同步刷出，不经 CoAnnounceThenSpawnNextWave
        //（那只管第 2 波起，:1134）——在此插同类三件套剧情，播完才刷首波。
        // 命中时协程接管本次调度（含失败重试），这里直接让路；_intruderStoryCo 进行中也幂等让路。
        if (_intruderStoryCo != null) return;
        if (TryStartIntruderStoryBeforeFirstWave()) return;
        TrySpawnFirstWaveOnce();
        if (_firstWaveSpawned || _firstWaveSpawnCo != null) return;
        _firstWaveSpawnCo = StartCoroutine(FirstWaveSpawnRetry());
    }

    IEnumerator FirstWaveSpawnRetry()
    {
        yield return new WaitForSecondsRealtime(0.35f);
        _firstWaveSpawnCo = null;
        TrySpawnFirstWaveOnce();
    }





    // ============================================================
    // 怪物死亡
    // ============================================================

    #endregion
}
