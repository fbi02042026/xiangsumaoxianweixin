using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// BattleManager 波次相关帧更新（2026-12-29 从 BattleManager.Waves.cs 纯位移拆出，内容原样未改）。
/// Update / 关卡流转看门狗 / 佣兵 MP / 镜头钳制 / 引导关刷怪配置。
/// </summary>
public partial class BattleManager
{
    // ============================================================
    // Update
    // ============================================================

    void Update()
    {
        // 可行走区可视化标记跟着 walk 走（map 展开会改 map 的位置+缩放，
        // walk 是 map 的子节点所以真值变了；标记挂世界空间不会自己跟）。幂等、默认不可见。
        BattleLaneBounds.Tick();

        if (BattleLootMode.Active) return;
        if (!isInBattle || _stageCleared) return;

        if (UnitsCanAct)
            RunStats.BattleTimeSec += Time.deltaTime;

        // 【悬赏狂潮】悬赏钟只在可行动且 timeScale 正常时吃缩放 dt：
        // 暂停 / 剧情演出 / 升级三选一(timeScale=0) / 顿帧期间倒计时不走，切后台回来也不偷跑。
        if (UnitsCanAct && Time.timeScale > 0.01f)
            BountyTick(Time.deltaTime);

        PlayerSkillPassive.TickAutoCast();
        // 【2026-12-25】小队战术 AI：主角状态每帧轮询（放水武装 / 残血喊话 / 绕侧翼喊话）。
        // 不再挂在普通怪 CanEngage→EnsureTick 上：纯 Boss/精英波、普通怪全在攻击锁/前摇/后撤时也照常生效。
        MonsterSquadAI.TickHeroState();
        // 【2026-12-24 主人拍板】羁绊主动改佣兵自己释放：CD 好了由存活佣兵自动放（不再手点羁绊槽）。
        SquadBondActive.TickAutoRelease();
        // 【2026-12-24 主人拍板】点地集结先停用（BattleRally.FeatureEnabled=false，防与摇杆/技能多操作干扰），
        // Tick 内部只做空场清理并立即返回，不吃点击、不驱动走位。
        BattleRally.Tick();
        // 升级三选一：可行动时消费升级队列
        RunDraftDirector.Instance?.Tick();

        // 首波刷怪：主路径 ScheduleFirstWaveSpawn；兜底仅 CoFirstWaveHardFallback（勿在 Update 叠刷）

        // 【2026-11-23 统一编排器】第二波刷出时启动狗营救单协程演出（狗归队改由演出步骤驱动）
        TryPlayDogRescueCutscene();
        // 【2026-11-24 主人「让怪都来打玩家」】演出激活期间每帧把怪强制锁玩家（气泡解冻→首领来袭前）
        TickDogRescueForceTarget();

        // 清理死怪（不要在刷怪同一帧误清：只移真正死亡的）
        for (int i = monsters.Count - 1; i >= 0; i--)
        {
            var m = monsters[i];
            if (m == null)
            {
                monsters.RemoveAt(i);
                continue;
            }
            if (m.isDead)
            {
                m.OnDead -= OnMonsterDead;
                monsters.RemoveAt(i);
            }
        }

        // 清波后的下一波倒计时（可点击加速）
        if (UnitsCanAct)
            TickWaveAnnounceInterrupt();

        UnitCrowd.TickMonsterOverlapStacks();

        // 连杀超时清零（只清加成数值；【2026-10-19】「击败」常驻计数不再跟随隐藏）
        if (_killCombo > 0 && Time.time - _lastKillTime > GameConfig.COMBO_WINDOW)
        {
            _killCombo = 0;
            SyncKillComboHaste();
        }

        // 首波已刷完且场上清空：由「下一波来袭」推进下一波（不在此 Emergency）
        if (!Rules.SkipWaveAnnounce
            && UnitsCanAct && !_stageCleared && !_portalActive
            && _firstWaveSpawned
            && _waveAnnounceCo == null && !_waveAnnounceRunning
            && CountAliveMonsters() == 0 && _waves != null && _waves.Count > 0
            && FindNextUnspawnedWaveIndex() >= 0)
        {
            BeginNextWaveCountdown();
        }

        // 【2026-10-17 主人报「切屏回来战斗卡住，人物站着不动」】波次闸门看门狗：
        // 「可行动 + 没怪 + 还有波没刷 + 预告闸门挂着 + timeScale 正常」连续 5 秒（真实时间）
        // 即判定预告协程卡死（切后台 / 中断后标志没归还）。报错让主人看见，并按玩家
        // 「加速出兵」同一出口强制放行（StopWaveAnnounce + SpawnNextPendingWave），
        // 正常预告播完约 2~3 秒就会离开这个分支重新计时，不会误伤。
        if (UnitsCanAct && !_stageCleared && !_portalActive && Time.timeScale > 0.01f
            && CountAliveMonsters() == 0 && FindNextUnspawnedWaveIndex() >= 0
            && _waveAnnounceRunning)
        {
            _waveGateStuckSec += Time.unscaledDeltaTime;
            if (_waveGateStuckSec >= 5f)
            {
                _waveGateStuckSec = 0f;
                Debug.LogError("[BattleManager] 波次预告闸门卡死超过 5 秒（疑似切后台/协程中断后标志未归还），强制放行下一波");
                StopWaveAnnounce();
                StopWaveCountdown();
                SpawnNextPendingWave();
            }
        }
        else
        {
            _waveGateStuckSec = 0f;
        }

        // 竞技场（2026-10-30「真战斗」）：不规划常规怪波，敌方 = 开战时一次性生成的佣兵小队——
        // 直接视为「波次全部刷完」，清场判定走下面的存活数（_totalMonstersSpawnedThisStage 已由
        // ArenaEnemySpawner 抬起，>0 条件自然满足）
        bool arenaSquadStage = Mode != null && Mode.Id == BattleModeId.Arena;
        bool allSpawned = arenaSquadStage;
        if (!arenaSquadStage)
        {
            if (_waves != null)
            {
                for (int i = 0; i < _waves.Count; i++)
                {
                    if (_waves[i] == null || !_waves[i].spawned) { allSpawned = false; break; }
                }
            }
            else allSpawned = false;
        }
        _allWavesSpawned = allSpawned && (arenaSquadStage || (_waves != null && _waves.Count > 0));

        // 所有波次已刷完且场上无活怪 → 宝箱结算（用存活数，勿用 list.Count）
        // 【2026-11-28 主人「必须打完所有怪才算通关，看到 Boss 就中断退出也算通关」根因】
        // wave.spawned 在刷怪协程启动时就置 true（WavePlanner.Execute.cs:98，为防并发重复刷波），
        // 末波（强盗 Boss 波）刚打标、怪还没逐只刷出来时 _allWavesSpawned 已为真；此刻场上恰好无怪
        // 就会误判通关。补 _spawnWaveCo 闸：刷怪协程没跑完一律不算通关（与 CutsceneDirector.WaitWaveCleared 同口径）。
        if (_allWavesSpawned && _spawnWaveCo == null && CountAliveMonsters() == 0 && _totalMonstersSpawnedThisStage > 0
            && !_portalActive && !_stageCleared && !_rewardSequenceStarted
            && !SuppressStageClear)
        {
            // 批次4 波末收口：Boss 波结束 → T5 撤场 / T6 谢幕剧情+撤场（播在结算前，只播剧情不拦结算）
            TickRescueSquadWaveEnd();
            StartStageClearRewardSequence();
        }

        // 【2026-11-30 主人「什么时候都不要卡住关卡」】上面是正常通关判定；这里只兜「已经没事可做却没人结算」
        // 的卡死（含一怪未刷出的空关、演出占用标志没归还），全玩法单一出口，详见方法注释。
        TickStageFlowWatchdog();

        // 通关：门开了 → 玩家先走、佣兵隔一个身位跟着进（详见 TickPortalWalkIn）
        if (_portalActive && !_stageCleared && _portalGate != null)
            TickPortalWalkIn();

        // 跑图时镜头随英雄缓慢放宽
        if (hero != null)
            // 【2026-10-11 主人拍板「可见性选 B」】传送门一开，镜头右缘放宽到 hero+9（原 +6）。
            // 门的可视子物体 door01 挂在根节点右侧 2.26（场景里的偏移量），门根在 hero+3.2 →
            // 门实际落在 hero+5.46；+6 那档太贴边，玩家还没看清就踩到触发线了。
            ExtendCameraMaxX(UnitBase.GetCombatX(hero) + (_portalActive ? 9f : 12f));

        // 传送门开启后不再把英雄卡在镜头右缘，允许走向 chuansongmen
        if (!_portalActive)
            ClampHeroInCamera();

        if (hero != null && !hero.isDead)
        {
            if (BattleUI.Instance != null)
                BattleUI.Instance.UpdateSkillEnergy(0, PlayerSkillEnergyPeak);
        }

        // 2026-10-06：佣兵蓝条统一走 TickMercMp（自然回复 + 每关开局灌满 + 刷 UI），
        // 正式关 / 单人局 / 引导局三套分支合并成一个出口，不再有「自动模式就归零」的旧逻辑。
        TickMercMp(Time.deltaTime);
        TickPlayerMp(Time.deltaTime);
    }

    /// <summary>
    /// 【2026-11-30 主人「再检查一下所有关卡，加一个兜底，什么时候都不要卡住关卡」】
    /// 关卡流转看门狗 —— <b>关卡结算卡死的唯一兜底出口</b>，所有玩法（主线/活动副本/裂隙/支线岛/竞技场）共用。
    ///
    /// <para>只兜一种卡死：<b>本关已经没有任何可推进的事，却没进结算</b>。两种情况：</para>
    /// <para>① 场清波尽：无活怪、无未刷波、没在刷怪/预告/流式/三选一/剧情/替换弹窗，3 秒仍没结算 ——
    /// 典型成因是「本关一只怪都没刷出来」（totalSpawned==0，主结算闸要求 &gt;0 会把它挡在门外）
    /// 或某条结算链被漏调。这里补一次 <see cref="StartStageClearRewardSequence"/>（自带幂等双闸）。</para>
    /// <para>② 演出占用：清场已成立，<see cref="CutsceneOccupyingBattlefield"/> 却 30 秒不释放（协程被切/异常没走 finally）——
    /// 先 <see cref="ResetBattleCutscene"/> 收演出（含解冻/还血条），下一帧自然落进①结算。</para>
    ///
    /// <para>🔴 边界（都不碰）：引导局 <see cref="SuppressStageClear"/> 全程不介入；开战演出未结束不判；
    /// 场上还有活怪不累计（挂机/打不动不算卡死，绝不自动判胜）；不刷怪、不改数值、不写存档。</para>
    /// </summary>
    void TickStageFlowWatchdog()
    {
        // —— 已经不在「等结算」的合法状态：清计时 ——
        // _runClosed：撤离/阵亡收尾已开始，别再补结算（死亡链自己走结算门）。
        if (!isInBattle || _runClosed || _stageCleared || _portalActive || _rewardSequenceStarted || SuppressStageClear)
        {
            _stageSettleStuckSec = 0f;
            _cutsceneReleaseStuckSec = 0f;
            return;
        }
        // —— 本关还没打完：有活怪 / 还有波没刷 / 正在刷怪 —— 一律不算静止（挂机永远走不到这里，不会自动判胜）——
        if (_spawnWaveCo != null || FindNextUnspawnedWaveIndex() >= 0 || CountAliveMonsters() > 0)
        {
            _stageSettleStuckSec = 0f;
            _cutsceneReleaseStuckSec = 0f;
            return;
        }

        float dt = Time.unscaledDeltaTime;
        // —— ② 演出占用卡死（此时可能正冻着场，UnitsCanAct=false，所以本档不能要求可行动）——
        if (CutsceneOccupyingBattlefield)
        {
            _stageSettleStuckSec = 0f;
            _cutsceneReleaseStuckSec += dt;
            if (_cutsceneReleaseStuckSec >= CUTSCENE_RELEASE_STUCK_SEC)
            {
                _cutsceneReleaseStuckSec = 0f;
                Debug.LogError($"[BattleManager] 关卡看门狗：演出占用战场超过 {CUTSCENE_RELEASE_STUCK_SEC:0}s 未释放（协程被切/异常），强制收演出并放行结算");
                ResetBattleCutscene();
            }
            return;   // 本帧只收演出，结算交给下一帧的①
        }
        _cutsceneReleaseStuckSec = 0f;

        // —— ① 场清波尽的静止卡死：排除一切「正在等某件正常事件」的状态 ——
        if (!_battleIntroFinished || !UnitsCanAct || Time.timeScale <= 0.01f
            || _waveAnnounceRunning || _waveAnnounceCo != null || _waveStreamCo != null
            || _preBattleStoryPlaying
            || (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
            || MercReplaceConfirmUI.IsOpen
            || EquipReplaceConfirmUI.IsOpen
            || _stageClearWaitingDrops)
        {
            _stageSettleStuckSec = 0f;
            return;
        }

        _stageSettleStuckSec += dt;
        if (_stageSettleStuckSec < STAGE_SETTLE_STUCK_SEC) return;
        _stageSettleStuckSec = 0f;

        // 【身份异常兜底】Mode / currentStage 是本局身份的两根支柱：Mode 只在 StartNewRunInternal
        // 赋值、currentStage 只在 LoadStage 赋值，二者任一为空 = 本局没走正常开局（编辑器热重载丢
        // 实例状态 / 异常入口绕过开局）。清场奖励链处处依赖它们（BeginRewardSequence 读 currentStage、
        // FinishStageAfterPortalReached 读 Mode），强行进去只会在置位 _rewardSequenceStarted /
        // _stageCleared 后中途 return —— 结算没发生、看门狗又被这两个闸位挡在门外，玩家永久卡死
        //（实测 2440 → 301 → 271 三连报错）。这类残局统一走安全回城收尾：EndRunAndReturnToTown
        // 不依赖 Mode/currentStage 且幂等，保证「任何时候都不卡关」。
        if (Mode == null || currentStage == null)
        {
            string modeTag = Mode == null ? "空" : Mode.Id.ToString();
            string stageTag = currentStage == null ? "空" : "有";
            Debug.LogError($"[BattleManager] 关卡看门狗：本局身份异常（Mode={modeTag} currentStage={stageTag}，累计刷怪 {_totalMonstersSpawnedThisStage} 只），清场链无法完成，强制安全回城");
            EndRunAndReturnToTown();
            return;
        }

        _allWavesSpawned = true;
        StopWaveCountdown();
        Debug.LogError($"[BattleManager] 关卡看门狗：场清波尽 {STAGE_SETTLE_STUCK_SEC:0}s 仍未进结算（本关累计刷怪 {_totalMonstersSpawnedThisStage} 只，模式={StageModeName}），强制进清场奖励链");
        StartStageClearRewardSequence();
    }

    /// <summary>
    /// 每关开局：佣兵与玩家的蓝条清零并重新灌满一次
    /// （佣兵换人不回满 —— 只有新的一关才回满；玩家同理）。
    /// </summary>
    void ResetMpForNewStage()
    {
        for (int i = 0; i < mercMp.Length; i++)
        {
            mercMp[i] = 0f;
            _mercMpFilled[i] = false;
        }
        _playerMp = 0f;
        _playerMpFilled = false;
    }

    /// <summary>
    /// 佣兵蓝条每帧：本关首次见到有效佣兵 → 灌满；之后按 MpProfile 的自然回复回蓝；最后刷 UI。
    /// 抽卡 / 面板冻结时 Time.deltaTime = 0，天然不回蓝。
    /// 槽未解锁 / 无佣兵 / 无主动技 / 该技能无蓝 → 归零（蓝条由 UI 隐藏）。
    /// </summary>
    void TickMercMp(float dt)
    {
        bool solo = GameConfig.SOLO_PLAYER_BATTLE;
        bool tutorialMerc = TutorialDirector.Instance != null && TutorialDirector.Instance.ShowMercHud;
        int unlocked = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetMaxMercSlots() : 0;

        for (int i = 0; i < mercMp.Length; i++)
        {
            var m = MercAt(i);
            bool live = m != null && !m.isDead;
            bool hasActive = live && m.SkillCaster != null && m.SkillCaster.HasActiveSkill;
            // 单人局只认引导佣兵那一条（槽 0，H003 塔克）；正式关按已解锁槽数
            bool slotUsable = solo ? (tutorialMerc && i == 0) : (i < unlocked);
            float pool = MercMpPool(i);

            if (!slotUsable || !live || !hasActive || pool <= 0f)
            {
                if (mercMp[i] > 0f)
                {
                    mercMp[i] = 0f;
                    BattleUI.Instance?.UpdateSkillEnergy(i + 1, 0f);
                }
                // 【2026-11-11 根因修复】槽位暂时失效（阵亡 / 取不到人 / 技能未就绪）时把
                // 「本关已灌满」标志一并复位，单位回来后按每关开局口径重新灌满。
                // 否则按 MpProfile 的 1.2~1.3/秒 从 0 爬，池 150 要近两分钟才回得来 —— 主人报的
                // 「蓝条一下变成 0% 且一直不回」就是这里。换佣兵（同槽、名单不变）不进这分支，
                // 「换人不回满防刷蓝」的口径不受影响（只有 ResetMpForNewStage 才该整关重置）。
                _mercMpFilled[i] = false;
                continue;
            }

            if (!_mercMpFilled[i])
            {
                // 每关开局回满。换佣兵（同槽位）时 _mercMpFilled 仍为 true → 沿用当前蓝量，不回满。
                mercMp[i] = pool;
                _mercMpFilled[i] = true;
            }
            else
            {
                mercMp[i] = Mathf.Min(pool, mercMp[i] + MercMpRegen(i) * dt);
            }
            BattleUI.Instance?.UpdateSkillEnergy(i + 1, GetMercMp(i));
        }
    }

    void ClampHeroInCamera()
    {
        if (hero == null) return;
        // 【2026-11-12 主人报「一进来就在屏幕边走」实锤根因】走进场期间队伍是**故意**摆在左屏外的，
        // 这里每帧把英雄钳回屏内，会把 -6.03 拖到左屏缘 -5.38（= camX - halfW + margin），
        // 揭幕第一帧就贴在屏边、只能看见最后 2.7 单位走位。免罪窗与 ClampToScreen 同口径：
        // 整段入场（摆屏外 → 走到开战位）不钳。
        if (PartyIntroWalking) return;
        Camera cam = Camera.main;
        if (cam == null || !cam.orthographic) return;
        float halfW = cam.orthographicSize * Mathf.Max(0.2f, cam.aspect);
        float camX = cam.transform.position.x;
        float margin = 0.35f;
        float minHeroX = camX - halfW + margin;
        float maxHeroX = camX + halfW - margin;
        float hx = hero.transform.position.x;
        if (hx < minHeroX || hx > maxHeroX)
        {
            Vector3 p = hero.transform.position;
            p.x = Mathf.Clamp(hx, minHeroX, maxHeroX);
            GameConfig.SetWorldPosition(hero.gameObject, p);
            if (hero.rb != null)
            {
                float vx = hero.rb.velocity.x;
                if (p.x <= minHeroX) vx = Mathf.Max(vx, 0f);
                if (p.x >= maxHeroX) vx = Mathf.Min(vx, 0f);
                hero.rb.velocity = new Vector2(vx, hero.rb.velocity.y);
            }
        }
    }
    /// <summary>引导关刷怪前：从 tutorial_battle 表读取近战/远程精灵编号与 HP 档。</summary>
    public void ApplyTutorialBattleStep(int order) => Planner.ApplyTutorialBattleStep(order);
}
