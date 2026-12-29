using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// BattleManager 开战序列与开场站位/镜头（2026-12-29 从 BattleManager.Waves.cs 纯位移拆出，内容原样未改）。
/// 首波刷怪 / BattleStartSequenceCoroutine / 队伍入场 / 镜头定位。
/// </summary>
public partial class BattleManager
{
    /// <summary>首波刷怪（含兜底）；成功才标记 _firstWaveSpawned</summary>
    void TrySpawnFirstWaveOnce()
    {
        if (BattleLootMode.Active) return;
        if (!isInBattle || _stageCleared) return;
        if (!Rules.SkipFirstWaveAuto && !_battleIntroFinished) return;
        // 教程关禁止自动首波/紧急刷怪（否则会从玩家身上穿出来）
        if (Rules.SkipFirstWaveAuto) return;

        // 竞技场（2026-10-30「真战斗」）：首波刷怪口改生成敌方佣兵小队（替代常规怪波，一次性幂等）；
        // 失败时返回 false 不置 _firstWaveSpawned，硬刷协程会按原节奏重试
        if (Mode != null && Mode.Id == BattleModeId.Arena)
        {
            if (ArenaEnemySpawner.SpawnSquad(this))
                _firstWaveSpawned = true;
            return;
        }

        // 执照考核（2026-12-11「执照改为挑战考官考出来」）：人形考官由 LicenceExamSpawner 首波口直接生成
        // （替代常规怪波，一次性幂等）；怪物考官（KindBoss）Spawner 返回 false → 走下方常规 Boss 波表生成。
        if (Mode != null && Mode.Id == BattleModeId.LicenceExam)
        {
            if (LicenceExamSpawner.TrySpawnHumanExaminer(this))
                _firstWaveSpawned = true;
            else
            {
                ForceSpawnFirstWaveNow();
                if (CountAliveMonsters() > 0) _firstWaveSpawned = true;
                else
                {
                    Debug.LogError("[BattleManager] 执照考核考官刷怪失败 → EmergencySpawnVisibleMonsters");
                    EmergencySpawnVisibleMonsters(Mathf.Min(3, GameConfig.WAVE_MONSTER_MAX));
                    if (CountAliveMonsters() > 0) _firstWaveSpawned = true;
                }
            }
            return;
        }

        if (CountAliveMonsters() > 0)
        {
            _firstWaveSpawned = true;
            return;
        }

        ForceSpawnFirstWaveNow();
        if (CountAliveMonsters() > 0)
            _firstWaveSpawned = true;
        else
        {
            // 常规全失败 → 紧急造怪，保证玩家一定能看到怪
            Debug.LogError("[BattleManager] 首波常规刷怪失败 → EmergencySpawnVisibleMonsters");
            EmergencySpawnVisibleMonsters(Mathf.Min(3, GameConfig.WAVE_MONSTER_MAX));
            if (CountAliveMonsters() > 0)
                _firstWaveSpawned = true;
        }
    }

    /// <summary>硬性保险：过场/协程被停也能刷出第一波（独立协程，不被 StopCoroutine(string) 误伤）</summary>
    IEnumerator CoFirstWaveHardFallback()
    {
        while (!_battleIntroFinished || _preBattleStoryPlaying)
            yield return null;
        yield return new WaitForSecondsRealtime(2.2f);
        if (!isInBattle || _stageCleared || _firstWaveSpawned) yield break;
        if (CountAliveMonsters() > 0)
        {
            _firstWaveSpawned = true;
            yield break;
        }

        Debug.LogError("[BattleManager] 硬性保险触发：2.2s 仍无怪 → EmergencySpawnVisibleMonsters");
        TrySpawnFirstWaveOnce();
        if (CountAliveMonsters() == 0)
            EmergencySpawnVisibleMonsters(Mathf.Min(3, GameConfig.WAVE_MONSTER_MAX));
        if (CountAliveMonsters() > 0)
            _firstWaveSpawned = true;
    }

    /// <summary>黑屏章节名 → 揭幕 → 队伍从左侧屏外走入开战位 → 再前进/刷怪</summary>
    IEnumerator BattleStartSequenceCoroutine()
    {
        UnitsCanAct = false;
        _battleIntroFinished = false;
        PartyIntroWalking = false;
        _runClosed = false;   // 新一局开始：清掉上一局的收尾标志（撤离/死亡置位，见字段注释）

        float startX = GetStageStartX();
        float z = hero != null ? hero.transform.position.z
            : (unitRoot != null ? unitRoot.position.z : 0f);
        float enterX = GetPartyEnterX(startX);

        var follow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (follow != null)
            follow.offset = new Vector2(GameConfig.CAMERA_FOLLOW_OFFSET_X, 0f);

        // 黑屏期间：镜头对准开战位，队伍在左屏外待命（揭幕后再走进来）
        // 【2026-11-12 主人报「黑幕结束玩家已站在地图上，卡一下才往前走一段」】
        // 走进场免罪窗提前到摆屏外之前：覆盖「摆屏外→走进场→FinishBattleIntro」整段，
        // 防 ClampToScreen 在 UnitsCanAct 短暂为 true 的窗口把队伍钳回屏内。
        PartyIntroWalking = true;
        PlacePartyAt(enterX, z);
        SnapCameraToBattleView(startX);
        if (follow != null) follow.PauseFollowX();

        ExtendCameraMaxX(startX + 80f);

        var parallax = FindObjectOfType<ParallaxBackground>();
        if (parallax != null) parallax.ResetHeroOrigin();

        // 【2026-11-13 修「抽奖面板一上来不是打开状态」】常显实时抽面板必须在等章节卡之前落位。
        // 根因：本块原放在下面「等章节卡演完」的两个 while 之后，而 GameSceneManager 从 10-20 起
        // 把章节卡挪到 Loading 关闭之后才 Show（LoadBattleAsync :247-266），卡片不透明 + Hold 2.5s/Fade 1.5s。
        // 结果 BeginLive 实际发生在揭幕 + 4s 之后：章节卡淡出过程中底下仍是 Build() 拍的收起态
        //（600 / DraftRoot -400），淡完那一帧突然展开 →「一上来没打开 / 按钮窜一下」。
        // 现在提前到本协程开头（场景激活帧，章节卡还没 Show）：面板 600→750 一步落位、DraftPool
        // 首次装载全藏在不透明黑卡底下；卡片淡出时底下已经是展开态，揭幕第一帧按钮就在屏上。
        // 覆盖：主线正式关 / 金币本 / 竞技场 / 支线岛（裂隙与资源副本仍走各自旧面板流程，不动）。
        // 引导局走脚本化硬引导、羁绊本 T8 拍板全程无抽奖，两者排除。
        // 剧情窗(13000) / 半透横幅(928) 的播放顺序与层级一律不动：面板先开出，剧情照播仍盖在其上。
        // ⚠ 必须同时提前压住硬刷：CoFirstWaveHardFallback 的等待闸门是一次性的，
        //   从现在起直到 DoStartFight（点「开始战斗」）才解除，中途不得再有置 false 的窗口。
        // ⚠ 只此一处 BeginLive：CoPreBattleStoryThenFirstWave 的 liveStartEarly 分支只补压制位，
        //   二次 Begin 会重置抽奖 CD / 引导 /「开始战斗」回调（口径不变）。
        bool liveStartEarly = !IsTutorialRun && !IsBondDungeon && !IsEndlessRift && !IsResourceDungeon;
        if (liveStartEarly)
        {
            _preBattleStoryPlaying = true;
            // 【2026-11-14 修「手机端一进战斗自动开战 / 抽奖与开始战斗按钮点不动」】
            // 本协程由 AutoGameInitializer.Awake 同步 StartNewRun 启动，第 0 帧可能抢在 BattleUI.Awake 之前；
            // 真机脚本执行顺序与编辑器不同，此时 EnterLiveStart → Ensure() 拿不到宿主返回 null，
            // 防卡死分支会直接 onFight() 开打（首波自动刷出），且面板组件没建出来 → Build() 没跑，
            // 预制体里的四个抽奖按钮 /「开始战斗」都没有 onClick，看得见却点不动。
            // 等宿主就绪再开面板；章节卡要等 Loading 关闭才 Show，多等一两帧不影响揭幕时序。
            // 超时不吞：打 Error 后仍走原路径，保留既有防卡死口径。
            float uiGuard = 0f;
            while ((BattleUI.Instance == null || !BattleUI.Instance.gameObject.activeInHierarchy)
                   && uiGuard < 3f)
            {
                uiGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
                yield return null;
            }
            if (BattleUI.Instance == null)
                Debug.LogError("[BattleManager] 进关面板宿主 3 秒未就绪，抽奖面板可能挂载失败");
            EnterLiveStartPhase();
        }

        // 【2026-11-14 主人「一进战斗就开始」】会播进关剧情的关（章节战前剧情 / Boss 线引子+三选一）：
        // 从 BeginLive 这一帧起先把四个抽奖按钮置灰，剧情在章节卡淡出第一帧就播，播完才解冻。
        // 判据与下方提前播放共用同一个 bool（不多入口）；不播剧情的关一律不冻结、不提前，行为零变化。
        // 置灰走 BattleEntryDraftPanel.SetDrawLocked 唯一出口（_drawLocked → Refresh.cs:73），
        // 不新增遮罩 / 输入锁 / 字段；LockDrawKeepVisible 会强隐「开始战斗」+ 抬层，进关阶段不能用。
        bool entryStoryEarly = ShouldPlayPreBattleStory() || ShouldOfferBossBlessing();
        if (entryStoryEarly)
            BattleEntryDraftPanel.Instance?.SetDrawLocked(true);

        // 【2026-10-20 主人拍板】进战斗顺序 = Loading 装载完 → 章节卡演完 → 队伍进场开打。
        // 本协程在场景激活帧就启动（AutoGameInitializer.Awake 同步 StartNewRun），
        // 而章节卡要等 Loading 关闭后才 Show（见 GameSceneManager.LoadBattleAsync）——
        // 必须在这里等它结束，否则走场 / 战前剧情 / 抽奖 / 首波全会在黑卡底下抢跑。
        // 超时兜底（15s）防卡死：章节卡正常 hold+fade ≈ 4s，宽裕够用。
        float splashGuard = 0f;
        while (ChapterSplashOverlay.BattleSplashPending && splashGuard < 15f)
        {
            splashGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }
        var battleSplash = ChapterSplashOverlay.Current;
        splashGuard = 0f;
        while (battleSplash != null && !battleSplash.IsFinished && splashGuard < 15f)
        {
            splashGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }

        // 抽奖面板已在本协程开头开出（11-13），章节卡演完后不再二次 BeginLive。

        // 【2026-11-14 主人「一进战斗就开始」】章节卡淡出那一帧（玩家看到战斗画面的第一帧）就播
        // 进关剧情，不再等队伍走进场 / FinishBattleIntro；抽奖按钮此时仍置灰，玩家抽不了。
        // 剧情窗 StoryDialogue(13000) > 章节卡 FullscreenFx(12000)，但章节卡此时已 Destroy，
        // 两层不会叠；Loading 也已被 GameSceneManager 等关掉，剧情窗不会压在加载遮罩上。
        // 只对 entryStoryEarly 的关提前：其余关 CoPreBattleStoryThenFirstWave 的后半段
        //（抽奖分流 / ScheduleFirstWaveSpawn）仍留在走进场之后，时序一字不动。
        if (entryStoryEarly)
        {
            yield return CoPreBattleStoryThenFirstWave();
            yield return CoBossStageBlessingChoice();
            BattleEntryDraftPanel.Instance?.SetDrawLocked(false);   // 剧情播完才恢复可抽
        }

        // 【2026-11-09】走进场必须等 Loading 遮罩真正收起再播：开场定位与相机跳位仍留在遮罩底下执行，
        // 遮罩收起后画面是「空战斗场景 + 队伍在屏外」，再连续走进来 —— 位置变更全程不可见。
        // 非主线玩法没有章节卡（GameSceneManager 里 splash=null），原先这里没有任何人等 Loading，
        // 走进场在黑罩底下就走完了，揭幕瞬间直接切到已就位的画面，表现为「闪一下 + 位置被重置」。
        yield return CoWaitForLoadingOverlayGone();

        // 【2026-12-22 主人拍板·覆盖 12-17「别等玩家走进场站定才出剧情」】
        // 引导开场剧情不再在队伍进场前并行播，改到下方 FinishBattleIntro 之后（玩家走到开战位停下）再弹。
        yield return CoPartyWalkInFromLeft(startX, z);

        // 【2026-11-29】裂隙一进就报「硬性保险触发」根因：FinishBattleIntro 置 _battleIntroFinished=true
        // 后硬刷闸门立即脱离，而裂隙的 _preBattleStoryPlaying=true 要到 CoPreBattleStoryThenFirstWave
        // 才置（抽奖阻塞期），闸门在 2.2s 倒计时里不再复查 → 抽奖期间误报并抢跑刷怪。
        // 裂隙在置 _battleIntroFinished 前先压住闸门；归还仍在原流程（CoPreBattleStoryThenFirstWave :604）。
        if (IsEndlessRift) _preBattleStoryPlaying = true;
        FinishBattleIntro(follow);

        // 【2026-12-22 主人拍板】等玩家走到前面（开战位）停下、队伍与镜头都就位后，再出引导开场剧情。
        // 剧情走独立协程播，本协程不等待；BattleRoutine 会等这次播完再开打（不重复播）。非引导局不受影响。
        if (IsTutorialRun)
            TutorialDirector.Instance?.PlayOpeningStoryEarly();

        // 【2026-11-23 主人拍板】入场救援（T6）改「战场内演出」，挂点从提前槽挪到这里：
        // 旧槽位（章节卡淡出那一帧）队伍还在屏外，像素小人说话玩家根本看不见；
        // 现在队伍已在开战位站定、UnitsCanAct=false，三个说话人不会跑，镜头也已就位。
        // 门禁/存档一次性/生成低血友军仍在 CoEntryRescueBeforeFirstWave 内部，这里只管时序。
        yield return CoEntryRescueBeforeFirstWave();

        if (Rules.DirectorOwnsWaves)
        {
            // 【2026-10-08 主人拍板】引导局开局不抽奖 —— 先打完第一波，再抽装备，
            // 玩家才看得到「换了家伙之后变强」的对比。第一抽改由 TutorialDirector.BattleRoutine
            // 在第一波清场后弹（CoMidBattleDraft）。
            // 旧口径（2026-09-29「引导关也走金币抽奖，在 Director 接管波次之前抽」）已作废。
            // NotifyBattleSplashFinished 只是启动引导协程，晚一点调用不会打断它。
            if (!IsTutorialRun)
                yield return CoStageEntryDraft();
            TutorialDirector.Instance?.NotifyBattleSplashFinished();
        }
        else if (!entryStoryEarly)
            // 时序：过场卡→队伍进场→战前剧情→抽奖→首波。
            // 协程内部已包含“剧情不可用则直接放行首波”的兜底逻辑。
            // 【2026-11-14】会播进关剧情的关已在章节卡淡出后提前播完，这里不再重播。
            yield return CoPreBattleStoryThenFirstWave();

        // 【2026-11-11 主人拍板「三选一就是战前剧情之后出现的」】Boss 关的 boss 线引子 + 三选一
        // 统一挂在章节线战前剧情之后：剧情窗收干净了才弹，不再压在剧情前面。
        // 门槛与防卡死仍收口在 CoBossStageBlessingChoice（非主线正式关/难度局/引导局直接 yield break）；
        // 正式关此时抽奖面板已开出但首波未刷（_preBattleStoryPlaying 压着），选完仍由「开始战斗」放行。
        // 【2026-11-14】entryStoryEarly 的关已在提前块里播过，这里不再重播（提前块内顺序仍是先章节线后 Boss 线）。
        if (!entryStoryEarly)
            yield return CoBossStageBlessingChoice();

        // 【2026-10-18 主人报「撤离结算下面还能点抽奖」】抽奖等待期间撤离/死亡 → 上游协程当场退场：
        // 不再 StartPartyAdvance（结算界面后面队伍乱跑），也不再走开战日志分支。
        if (_runClosed) yield break;

        // 【2026-12-29 主人拍板】悬赏狂潮入场告知弹窗：等队伍走到起始（开战）位站定后再弹出；
        // 弹窗没关/没自动关之前不开打（点「确定」或 5 秒自动关后才放行 OnLiveStartFight）。
        // PlayBriefingReveal：此处章节卡/Loading 都已退场、队伍也已站定，才播弹出动效 + 起 5 秒计时。
        // 非悬赏关（弹窗没拉起）IsBriefingOpen=false，零等待直接放行，行为不变。
        BattleBountyBriefPanel.PlayBriefingReveal();
        float bountyBriefGuard = 0f;
        while (BattleBountyBriefPanel.IsBriefingOpen && bountyBriefGuard < 12f)
        {
            bountyBriefGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }

        // 2026-09-30：抽完奖才出发 —— 抽奖期间队伍在开战位原地静止（见 FinishBattleIntro）
        // 🔴【2026-10-29 实时抽改版】正式关/金币本进关阶段非阻塞（CoPreBattleStoryThenFirstWave
        // 在 EnterLiveStartPhase 后即返回，不等玩家点「开始战斗」）→ 队伍出发挪到 OnLiveStartFight，
        // follow 暂存下面两个字段；无限裂隙（旧面板阻塞等玩家）与引导局照旧这里直接出发。
        // 2026-11-09 口径调整：资源副本走旧面板、不进 LiveMode 回调，因此必须在这里直接出发。
        if (!IsEndlessRift && !IsTutorialRun && !IsResourceDungeon)
        {
            _liveStartFollow = follow;
            _liveStartAdvancePending = true;
            // 【2026-12-20】去掉「开始战斗」按钮：进关演出（章节卡 / 战前剧情 / Boss 三选一）到此已全部结束，
            // 自动开打，不再等玩家点击。竞技场分支 OnLiveStartFight 会先播「对战」动画、播完回调 DoStartFight；
            // DoStartFight 内部解除 _preBattleStoryPlaying 压制、刷首波并消费 pending 让队伍出发，故此处不直接出发。
            // 幂等：_liveStartRequested 已置位（DoStartFight 开头）说明这一场已开打，不重复触发。
            if (!_liveStartRequested)
                OnLiveStartFight();
        }
        else
            StartPartyAdvance(follow);

        // 【2026-12-27】每关开战后的摇杆操作提醒：同引导第一步（压暗下面板 + 摇杆画圈 + 手指贴球），
        // 转满 2 圈自动消失，防玩家忘记操作；自动开启 / 引导局不出现，不阻塞进关流程。
        StartCoroutine(CoBattleStartJoystickReminder());

        // 【2026-10-07 主人拍板】去掉「开始游戏」大字横幅。
        // 这里原本会在抽完奖点「继续」后先甩出大字、再正式开打（2026-09-30 加入）。
        // 现在不要了，直接移除调用（不留开关，符合「加保险·不多入口·不兜底」）。
        // StageStartBannerUI 类随之停用。
        // ⚠ 注：此处原注释写着「主人要求」，但主人 2026-10-07 明确说并未要求过加这个字 ——
        //    那是当时的误记。**凡涉及「主人要求 / 主人拍板」的归因，没听清就必须当场问，不许替主人脑补。**

        if (hero != null && monsters.Count > 0)
        {
            var m0 = monsters[0];
            float hx = UnitBase.GetCombatX(hero);
            float mx = UnitBase.GetCombatX(m0);
            Debug.Log($"[BattleManager] 开战完成 monsters={monsters.Count} heroX={hx:F2} mon0={m0?.name} monX={mx:F2} dist={Mathf.Abs(hx - mx):F2} monHp={m0?.currentHp:F0} scale={m0?.transform.localScale}");
        }
        // 【2026-12-20】去掉「开始战斗」按钮后改为自动开打：OnLiveStartFight 由本协程在演出结束后直接触发，
        // 竞技场分支要等「对战」动画播完才回调 DoStartFight，走到这里时首波可能还没刷，属正常时序。
        // 旧判定把「此时无怪」当故障报 LogError，属误报；这里按阶段分流，不改刷怪逻辑、不新增入口。
        else if (_liveStartAdvancePending)
            Debug.Log("[BattleManager] 开战完成，首波待自动开打回调（OnLiveStartFight）触发");
        else if (!Rules.DirectorOwnsWaves)
            Debug.LogError($"[BattleManager] 开战完成仍无怪 monsters={monsters.Count} waves={_waves?.Count ?? 0}");
        else
            Debug.Log("[BattleManager] 教程开战完成，引导已在入场结束后启动");
    }

    /// <summary>
    /// 【2026-12-27】每关进入战斗后的一次性摇杆操作提醒（转满 2 圈自动消失）：
    /// 与引导第一步同一套 <see cref="BattleJoystick.BeginDemoVisual"/> 视觉（压暗面板 + 摇杆球画圈 + 手指贴球 + 提示）。
    /// 开了「自动」（<see cref="PlayerSkillCastMode.IsAutoEnabled"/>）或引导局直接跳过；
    /// 开场剧情 / 对话 / 弹窗 / 冻场未清时先等，超时放弃，绝不盖在演出上；玩家真滑动摇杆提前收尾。
    /// </summary>
    IEnumerator CoBattleStartJoystickReminder()
    {
        if (IsTutorialRun || PlayerSkillCastMode.IsAutoEnabled(this)) yield break;
        const float WaitClearTimeout = 8f;
        float waited = 0f;
        while (waited < WaitClearTimeout)
        {
            if (!isInBattle || _runClosed) yield break;
            var joy = BattleJoystick.Instance;
            if (joy != null && joy.CanBattleStartReminderNow()) break;
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        // 等清期间玩家勾了自动，或已撤离/死亡 → 不再出现
        if (!isInBattle || _runClosed || PlayerSkillCastMode.IsAutoEnabled(this)) yield break;

        const float DemoTurns = 2f;
        float autoHide = DemoTurns * BattleJoystick.DemoSecondsPerTurn + 0.5f;
        var demo = BattleJoystick.BeginDemoVisual(DemoTurns, autoHide);
        if (demo == null) yield break;
        try
        {
            float guard = 0f;
            while (demo.DemoActive && !demo.IsHeld && isInBattle && !_runClosed && guard < autoHide + 1f)
            {
                guard += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        finally
        {
            BattleJoystick.EndDemoVisual();
        }
    }

    /// <summary>左屏外走进开战位；镜头固定在开战视角，不跟到屏外。</summary>
    IEnumerator CoPartyWalkInFromLeft(float targetHeroX, float z)
    {
        if (hero == null)
        {
            PlacePartyAt(targetHeroX, z);
            yield break;
        }

        float speed = Mathf.Max(0.5f, hero.attr.GetAttr(AttrType.MoveSpeed));
        float timeout = 12f;
        float elapsed = 0f;

        SnapCameraToBattleView(targetHeroX);
        if (Camera.main != null)
        {
            var follow = Camera.main.GetComponent<CameraFollow>();
            if (follow != null) follow.PauseFollowX();
        }
        SetPartyWalkAnim(true);
        // 【2026-12-17 滑步修复】位移走 unscaled，队伍 Animator 临时对齐 unscaled，
        // 防止 timeScale 被压住时只有平移没有走路动作。函数末尾配对恢复。
        SetPartyAnimatorUnscaled(true);

        while (elapsed < timeout)
        {
            elapsed += Time.unscaledDeltaTime;
            float hx = UnitBase.GetCombatX(hero);
            if (hx >= targetHeroX - 0.06f)
                break;

            float nx = Mathf.Min(targetHeroX, hx + speed * Time.unscaledDeltaTime);
            PlacePartyAt(nx, z);
            SnapCameraToBattleView(targetHeroX);
            yield return null;
        }

        PlacePartyAt(targetHeroX, z);
        SnapCameraToBattleView(targetHeroX);
        // 走场结束立刻恢复动画器更新模式：后续剧情冻结 / 暂停仍按原口径冻住动画，不留下 Unscaled 残留。
        SetPartyAnimatorUnscaled(false);
    }

    /// <summary>
    /// 走进场结束：队伍**停在开战位静止**，等玩家抽完奖再出发。
    /// 2026-09-30 主人要求：进关先站着不动，抽奖面板走完才前进。
    /// 出发动作见 <see cref="StartPartyAdvance"/>。
    /// </summary>
    void FinishBattleIntro(CameraFollow follow)
    {
        if (hero != null)
        {
            float z = hero.transform.position.z;
            PlacePartyAt(UnitBase.GetCombatX(hero), z);
            if (hero.rb != null) hero.rb.velocity = Vector2.zero;

            var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
            if (mercs != null)
            {
                for (int i = 0; i < mercs.Count; i++)
                {
                    var m = mercs[i];
                    if (m == null || m.rb == null) continue;
                    m.rb.velocity = Vector2.zero;
                }
            }
            SetPartyWalkAnim(false);
        }

        // 镜头保持暂停：抽奖期间画面固定在开战视角，不跟队伍跑
        PartyIntroWalking = false;
        _battleIntroFinished = true;
        UnitsCanAct = false;
        MercBattleBanter.EnsureOn(this);
    }

    /// <summary>
    /// 抽奖结束 → 队伍出发：给速度、开战斗 AI、恢复镜头跟随、放出摇杆。
    /// 与 <see cref="FinishBattleIntro"/> 配对使用，中间夹着进关抽奖。
    /// </summary>
    void StartPartyAdvance(CameraFollow follow)
    {
        if (hero != null)
        {
            float spd = Mathf.Max(0.5f, hero.attr.GetAttr(AttrType.MoveSpeed));
            if (hero.rb != null)
                hero.rb.velocity = new Vector2(spd, 0f);

            var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
            if (mercs != null)
            {
                for (int i = 0; i < mercs.Count; i++)
                {
                    var m = mercs[i];
                    if (m == null || m.rb == null) continue;
                    m.rb.velocity = new Vector2(Mathf.Max(0.5f, m.attr.GetAttr(AttrType.MoveSpeed)), 0f);
                }
            }
            SetPartyWalkAnim(true);
        }

        if (follow != null && hero != null)
            follow.ResumeFollowX(hero.transform);
        else if (follow != null)
            follow.ResumeFollowX();

        UnitsCanAct = true;
        // 【2026-10-11 排查】主人报「开始战斗后玩家没有往前走 还上下移动了一下」：
        // 出发后连采 6 次队伍状态（x / 速度 / 车道 / 最近怪距离），拿真值定位是「索敌不到」还是「进了射程就站桩」。
        StartCoroutine(CoLogPartyAdvance());
        // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
        // BattleJoystick.Instance?.SetVisible(true);
    }

    /// <summary>
    /// 【2026-10-11 排查用，定位后即删】出发后每 0.25s 采一次队伍状态。
    /// 主人报「开始战斗后玩家没有往前走 还上下移动了一下」，这里把 x / 速度 / 车道 / 最近怪距离打到日志，
    /// 好判断是「没索到敌」还是「一进射程就站桩」。
    /// </summary>
    IEnumerator CoLogPartyAdvance()
    {
        for (int i = 0; i < 6; i++)
        {
            yield return new WaitForSecondsRealtime(0.25f);
            var h = hero;
            if (h == null) yield break;
            float hx = UnitBase.GetCombatX(h);
            float best = float.MaxValue;
            string nm = "无";
            for (int k = 0; k < monsters.Count; k++)
            {
                var mo = monsters[k];
                if (mo == null || mo.isDead) continue;
                float d = Mathf.Abs(hx - UnitBase.GetCombatX(mo));
                if (d < best) { best = d; nm = mo.name; }
            }
            Debug.Log($"[BattleManager] 出发采样#{i + 1} heroX={hx:F2} velX={(h.rb != null ? h.rb.velocity.x : 0f):F2} "
                + $"laneY={h.LaneY:F2} 射程={h.GetEffectiveAttackRange():F2} 活怪={CountAliveMonsters()} "
                + $"最近怪={nm} 距离={(best < float.MaxValue ? best.ToString("F2") : "-")}");
        }
    }

    float GetPartyEnterX(float battleStartX)
    {
        Camera cam = Camera.main;
        float halfW = 4f;
        if (cam != null && cam.orthographic)
            halfW = cam.orthographicSize * cam.aspect;
        // 【2026-11-12 主人报「玩家一开始就在屏幕里，没有从外面走进来的过程」】
        // 摆屏外发生在 LoadStage（Awake 早期），此刻 BattleViewportFit 还没把瘦屏 orthoSize
        // 撑大：实测摆位时 halfW=2.39（5.4×瘦屏比例）、揭幕后变 3.04（锁定值 5.4×720/1280），
        // 差 0.65 → 队伍只摆到屏外 0.5，揭幕第一帧玩家半个身子已在屏内。
        // 战斗横向半宽被适配锁定为「设计比例 × CAMERA_ORTHO_SIZE」，取两者较大值兜住此时序差；
        // 宽屏 halfW 更大仍读相机，行为不变。
        float lockedHalfW = GameConfig.CAMERA_ORTHO_SIZE * GameConfig.DESIGN_WIDTH / GameConfig.DESIGN_HEIGHT;
        if (halfW < lockedHalfW)
            halfW = lockedHalfW;
        float camX = battleStartX + GameConfig.CAMERA_FOLLOW_OFFSET_X;
        return camX - halfW - PARTY_ENTER_FROM;
    }

    void SnapCameraToBattleView(float battleStartX)
    {
        if (Camera.main == null) return;
        Vector3 cp = Camera.main.transform.position;
        cp.x = battleStartX + GameConfig.CAMERA_FOLLOW_OFFSET_X;
        Camera.main.transform.position = cp;
    }

    void SetPartyWalkAnim(bool walking)
    {
        SetUnitWalkAnim(hero, walking);
        // 宠物跟队伍一起播进场走/停走（宠物动画走 PlayAnim 状态名，不用 UnitAnimation 参数）
        var pet = GetDeployedPet();
        if (pet != null) pet.SetPartyWalking(walking);
        var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        if (mercs == null) return;
        for (int i = 0; i < mercs.Count; i++)
            SetUnitWalkAnim(mercs[i], walking);
    }

    static void SetUnitWalkAnim(UnitBase unit, bool walking)
    {
        if (unit == null) return;
        var anim = unit.GetComponent<UnitAnimation>();
        if (anim != null)
            anim.SetMove(walking, 1);
    }

    /// <summary>等切场景 Loading 完全关掉，避免与章节黑屏叠在一起。</summary>
    static IEnumerator CoWaitForLoadingOverlayGone()
    {
        const float maxWait = 15f;
        float guard = 0f;
        while ((SceneLoadingCoordinator.IsActive || BattleLoadingOverlay.IsShowing) && guard < maxWait)
        {
            guard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }
        yield return null;
    }

    /// <summary>按间距摆玩家+佣兵（佣兵在身后，不再挤压到重叠）</summary>
    void PlacePartyAt(float heroX, float z)
    {
        Vector3 heroPos = new Vector3(heroX, UnitBase.GROUND_Y, z);
        if (hero != null)
        {
            if (hero.rb != null) hero.rb.velocity = Vector2.zero;
            GameConfig.AttachToUnitRoot(hero.transform);
            GameConfig.SetWorldPosition(hero.gameObject, heroPos);
            hero.facingDir = 1;
            EnsureSpritesEnabled(hero.transform);
        }

        // 宠物跟队伍一起摆位（2026-11-22）：进驻场时同 hero 从左侧一起走入，不再提前站在战场上。
        // 必须与 hero 同批摆，故放在 mercs==null 早退之前；偏移复用 DeployDeployedPet 的 PET_FOLLOW_OFFSET。
        var pet = GetDeployedPet();
        if (pet != null)
        {
            if (pet.rb != null) pet.rb.velocity = Vector2.zero;
            GameConfig.AttachToUnitRoot(pet.transform);
            GameConfig.SetWorldPosition(pet.gameObject, new Vector3(heroX - PET_FOLLOW_OFFSET, UnitBase.GROUND_Y, z));
            if (pet.facingDir != 1) pet.Face(1);
            EnsureSpritesEnabled(pet.transform);
        }

        var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        if (mercs == null) return;
        for (int i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            if (m == null) continue;
            if (m.rb != null) m.rb.velocity = Vector2.zero;
            GameConfig.AttachToUnitRoot(m.transform);
            float mx = hero != null
                ? UnitCrowd.GetMercDesiredCombatX(hero, m, i)
                : heroX + MERC_FRONT_SPACING * (i + 1);
            GameConfig.SetWorldPosition(m.gameObject, new Vector3(mx, UnitBase.GROUND_Y, z));
            m.SetPartyIndex(i);
            // 入场每帧 Face/ApplyFacing 会反复写 Visual scale，加重顿挫；朝向只在未正对时设一次
            if (m.facingDir != 1)
                m.Face(1);
            else
                m.facingDir = 1;
            EnsureSpritesEnabled(m.transform);
        }
    }

    /// <summary>只恢复此前误关的 Sprite</summary>
    static void EnsureSpritesEnabled(Transform root)
    {
        if (root == null) return;
        var srs = root.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] != null && !srs[i].enabled)
                srs[i].enabled = true;
        }
    }

    /// <summary>舞台起始站位 X：优先用场景 SpawnPoint（不要用镜头位置，否则会「跑到场景中间」）</summary>
    internal float GetStageStartX()
    {
        if (spawnPoint != null)
            return spawnPoint.position.x + GameConfig.SPAWN_X_LEFT_BIAS;

        Camera cam = Camera.main;
        if (cam != null && cam.orthographic)
            return cam.transform.position.x - 1.2f + GameConfig.SPAWN_X_LEFT_BIAS;
        return -7f + GameConfig.SPAWN_X_LEFT_BIAS;
    }
}
