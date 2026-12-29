using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// BattleManager 波次流转（2026-12-29 从 BattleManager.Waves.cs 纯位移拆出，内容原样未改）。
/// 下一波倒计时/流式出怪/播报/跳波/活怪计数/关卡进度/背景切换。
/// </summary>
public partial class BattleManager
{
    /// <summary>
    /// 立即刷下一波未刷出的波次（定时/加速共用）。怪刷在玩家前方并朝玩家移动。
    /// </summary>
    void SpawnNextPendingWave() => Planner.SpawnNextPendingWave();


    /// <summary>
    /// 【2026-11-23 主人拍板·狗营救分镜】整数制关 3 精英关的精英末波要不要当「首领来袭」播：
    /// 狗被打跑后先弹首领大图、再出精英。只认剧情已激活（_petRescueStageActive）的那一关的末波，
    /// 其它精英关 / 其它波恒 false，别处不用另写判定。
    /// </summary>
    internal bool IsPetRescueEliteWaveAnnounce(int waveIdx)
    {
        if (!_petRescueStageActive) return false;
        if (_waves == null || waveIdx < 0 || waveIdx >= _waves.Count) return false;
        if (waveIdx != _waves.Count - 1) return false;      // 只末波（精英关末波 = 精英波）
        var w = _waves[waveIdx];
        if (w == null || w.isBossWave) return false;
        // 【2026-11-26 二修】强盗波已按 Boss 打标（WavePlanner.Plan 写 isBossWave=true），
        // 上方 `w.isBossWave` 已早退，「首领来袭」由 Boss 主链播；本行退役保留（不删）。
        if (!string.IsNullOrEmpty(w.intruderEventId)) return false;
        return true;
    }

    /// <summary>清完当前波后出下一波：第 1 波清场播全关唯一一次「下一波来袭」Gate，其余普通波清完直接出兵，Boss 波仍走 CoAnnounceThenSpawnNextWave 播「首领来袭」再出兵（2026-11-13 v5 口径）</summary>
    void BeginNextWaveCountdown()
    {
        if (Rules.SkipWaveAnnounce) return;
        // 【2026-11-23 主人「狗剧情在前一波播完、处理完再出首领来袭」】剧情播放期间不推进下一波。
        // 旧版这里没闸：Update 的 Emergency 每帧调本方法，狗插叙把 _preBattleStoryPlaying 置 true
        // 后，下一帧 hook 已 fired 返回 false → 直接排 CoAnnounceThenSpawnNextWave（首领来袭+刷 Boss），
        // 与狗剧情并行。剧情收窗后标志还原，下一帧从这里自然推进，狗已 DeployRescuedPet 归队助战。
        if (_preBattleStoryPlaying) return;
        // 【2026-11-23 统一编排器】演出占用战场期间一律不推进波次（唯一真源 = IsOccupyingBattlefield）。
        // 旧版散落的 phase=1/3 判断已随 4 个并发协程一起删除；演出结束由 finally 释放标志，
        // 下一帧 Update Emergency 自然补上首领来袭，无自锁、无抢跑。
        if (CutsceneOccupyingBattlefield) return;
        if (_allWavesSpawned || _portalActive || _stageCleared) return;
        int nextIdx = FindNextUnspawnedWaveIndex();
        if (nextIdx < 0)
        {
            _allWavesSpawned = true;
            StopWaveCountdown();
            return;
        }
        if (CountAliveMonsters() > 0) return;
        if (_waveAnnounceCo != null) return;

        // 【2026-11-23 统一编排器】第一波清完只"激活"判定（不插叙、照常刷第二波）；
        // 第二波刷出时由 Update → TryPlayDogRescueCutscene 启动单协程演出，占用标志自动拦本方法。
        TryPetRescueActivate();

        // 【2026-10-21 主人拍板】恢复关下线后血线口子消失 → 普通战斗波清完时全队回血（WaveClearHealRatio）。
        // 本方法是权威波清点：MonsterDeath.CoCheckWaveClearNextFrame 与 Update 清波检测两路都汇聚到这里，
        // _waveAnnounceCo 闸门保证每波只回一次；末波/Boss 波清完走 StartStageClearRewardSequence 通关链，
        // 不进本方法，不与通关链上的 TickFallenMercsStagePassed 回血叠加。死亡单位不复活、满血无操作。
        // 引导局波次由 TutorialDirector 直刷、不走本方法（按拍板不做特判）。
        // 【2026-10-22 主人拍板 v4.1】波清不回血：治疗出口只剩石像恢复事件（BattleStatueEventUI）、
        // 佣兵复活（护符/石像/下一关 fallen 养血）、通关链原有恢复（进关基础回复 STAGE_ENTRY_HEAL_PCT 等）。
        // HealPartyOnWaveCleared() 调用停用（注释保留）；函数与 WaveClearHealRatio 常量保留不删（下线≠删除）。
        // HealPartyOnWaveCleared();

        // 【2026-10-21 主人拍板】顶部进度条改按当前关波次推进：已清波数 = 下一个未刷波索引
        //（FindNextUnspawnedWaveIndex 返回第一个未刷波的下标 = 已刷完的波数，见 WavePlanner.Advance.cs:216）
        BattleUI.Instance?.UpdateWaveProgress(Mathf.Max(0, nextIdx), _waves != null ? _waves.Count : 0);
        // 【2026-11-23 主人拍板】黄昏关（以 Phase==Dusk 判定）清完第 1 波后渐变到夜晚；末波/白天关/夜关/引导局由方法内部判定自然不推进。
        BattleAtmosphere.Instance?.OnWaveCleared(Mathf.Max(0, nextIdx), _waves != null ? _waves.Count : 0);

        // 【2026-12-28 主人拍板「去掉朝右的手势」】波清后「右侧屏幕边朝右晃动的手」已停用（原 PlayForwardHintAfterWave 调用移除）。

        // 【2026-11-01 主人拍板】抽奖只在每层开始（CoStageEntryDraft），波清一律不弹抽奖窗：
        // 无限裂隙与正式关/金币本同款 —— 旧口径：5 秒倒计时（不冻结）→「下一波来袭」预告出兵（2026-11-12 起停用）。
        // 旧「裂隙每波清完弹连抽窗」（2026-10-21/26 口径）作废。整段在 _waveAnnounceCo 里，
        // :671 `if (_waveAnnounceCo != null) return;` 的防重入语义不变。
        // 【2026-11-13 v5 覆盖 11-12 口径】普通波仅第 1 波清场播一次「下一波来袭」Gate（复用现成播报链），
        // 其余普通波清完仍直接 SpawnNextPendingWave() 出兵；5 秒倒计时与「下一波来袭」旧链保持停用（只恢复一次 Gate 播报，不恢复倒计时）。
        // 旧 5 秒倒计时 + 下一波来袭预告整段停用，函数保留不删（下线≠删除）；
        // Boss 波仍走 CoAnnounceThenSpawnNextWave 播「首领来袭」，羁绊本 Boss 前剧情保留。
        bool boss = _waves != null && nextIdx < _waves.Count && _waves[nextIdx] != null && _waves[nextIdx].isBossWave;
        // 【2026-11-23 主人拍板·狗营救分镜】关 3 精英末波也走「首领来袭」大图：狗被打跑后先弹大图再出精英。
        if (!boss && IsPetRescueEliteWaveAnnounce(nextIdx))
        {
            _waveAnnounceCo = StartCoroutine(CoAnnounceThenSpawnNextWave());
            return;
        }
        // 【2026-12-20 主人「半天没有反馈」】同大波内小波清完也补一次飞字（跨大波已有「下一波来袭」横幅，
        // 【2026-12-22 主人拍板】删掉正式关「第 X 波 清场」toast（主人不想看到这个提示）。
        // if (!boss && nextIdx > 0 && IsFormalMainRun && !IsTutorialRun)
        //     GlobalToastUI.ShowFlythrough($"第 {nextIdx} 波 清场！");
        // 【2026-11-14 主人拍板·覆盖 2026-11-13 v5「全关唯一一次 Gate」】
        // 「下一波来袭」只在**跨大波**那一拍播：下一个待刷波是另一个回合（大波）的首波时才播，
        // 同一大波里的小波之间一律直刷（配合 WAVE_STREAM_GAP_SEC=1 秒流式压上）——
        // 就是植物大战僵尸那种「一波跟一波涌上来，只有新的一大波才亮旗」的节奏。
        // 大波边界真源 = 上一波的 WaveData.isRoundEnd（FormalRoundEndFlags 铺的回合末标记）。
        if (!boss)
        {
            bool crossRound = nextIdx > 0
                && _waves != null && nextIdx - 1 < _waves.Count
                && _waves[nextIdx - 1] != null && _waves[nextIdx - 1].isRoundEnd;
            if (crossRound)
            {
                _waveAnnounceCo = StartCoroutine(CoAnnounceThenSpawnNextWave());
                return;
            }
            SpawnNextPendingWave();
            return;
        }
        _waveAnnounceCo = StartCoroutine(CoAnnounceThenSpawnNextWave());
    }

    // ============================================================
    // 【2026-11-13 主人拍板】波流式衔接：两拨合成一波
    // ============================================================
    // 原节奏 = 清一波 → 才来下一波（普通波 2026-11-12 起已无「下一波来袭」过场，但两拨仍分开）。
    // 现改为：上一波**出完**（出海协程结束）后隔 WAVE_STREAM_GAP_SEC=1 秒，下一波直接压上来，
    // 不等清场、允许场上叠怪 —— 玩家面前始终有足够的怪，升级成长感与紧张感都在。
    // 怪量口径不变（每波仍按既有表摇 10-15 等，只是衔接更紧）；Boss 波不参与流式，
    // 仍等场上清空后走「首领来袭」过场（2026-11-12 拍板保留）。

    /// <summary>上一波出完后调用：排 1 秒后的下一波。重复调用会重排（顺延），不叠协程。</summary>
    internal void ScheduleWaveStreamNext()
    {
        StopWaveStream();
        _waveStreamCo = StartCoroutine(CoWaveStreamNext());
    }

    IEnumerator CoWaveStreamNext()
    {
        // 用缩放时间：抽奖面板 / 剧情冻结时计时跟着停，不会在冻结里偷跑出怪
        // 【2026-12-20 主人「整体战斗节奏加快 50%」】波间衔接 ÷BATTLE_PACE_MUL，节奏整体提速。
        yield return new WaitForSeconds(GameConfig.WAVE_STREAM_GAP_SEC / GameConfig.BATTLE_PACE_MUL);
        _waveStreamCo = null;
        TickWaveStreamSpawn();
    }

    /// <summary>流式衔接到点：能刷就刷（允许叠刷），不能刷就按原因顺延或放弃。</summary>
    void TickWaveStreamSpawn()
    {
        if (!isInBattle || _stageCleared || _runClosed || BattleLootMode.Active) return;
        if (_preBattleStoryPlaying) return;
        // 【2026-11-23 统一编排器】演出占用战场期间不流式刷怪，避免 WaitWaveCleared 永远清不完。
        if (CutsceneOccupyingBattlefield) return;
        // 【2026-12-28 主人「第三关宠物剧情没有了」】狗营救关已激活但演出尚未启动时，流式不叠刷：
        // 0.5 秒流式（WAVE_STREAM_GAP_SEC/BATTLE_PACE_MUL）会在玩家走近狗入镜前把波次压过 waveIdx=1，
        // TryPlayDogRescueCutscene 的 _activeWaveIndex==1 门禁随即封死 → 剧情静默跳过（Editor.log 实测零 [Cutscene]）。
        // 顺延而非放弃：演出启动后由 CutsceneOccupyingBattlefield 闸接管，演完下一拍自然补刷。
        if (_petRescueStageActive && !_cutsceneActive && _cutsceneCo == null)
        {
            ScheduleWaveStreamNext();
            return;
        }
        // 2026-11-23 主人「下一波和剧情不要同时出现」：任何剧情正在播（timeScale=0 的全屏对白，
        // 或战场内不冻结时间的插叙演出）都顺延流式刷怪，绝不放弃——剧情收窗后下一拍自然补上。
        // 旧版只看 _preBattleStoryPlaying，覆盖不到羁绊本 Boss 前剧情/敌对乱入等未置该位的剧情。
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
        {
            ScheduleWaveStreamNext();
            return;
        }
        int nextIdx = FindNextUnspawnedWaveIndex();
        if (nextIdx < 0) return;
        var next = _waves != null && nextIdx < _waves.Count ? _waves[nextIdx] : null;
        if (next == null || next.isBossWave) return;                    // Boss 波仍走清场 + 首领来袭
        if (_waveAnnounceCo != null || _waveAnnounceRunning) return;    // 「首领来袭」播报中不抢跑
        // 【2026-11-14 主人拍板「只有跨回合才播下一波来袭」】上一波是回合末（大波边界）时流式不抢跑：
        // 交给波清链 BeginNextWaveCountdown 的跨回合横幅（CoAnnounceThenSpawnNextWave）出兵。
        // 不加这道闸，1 秒流式会把 ch2 [2,2] / ch3+ [2,2,2] 的跨回合横幅全部吃掉（实测零横幅）。
        if (nextIdx > 0 && _waves != null && nextIdx - 1 < _waves.Count
            && _waves[nextIdx - 1] != null && _waves[nextIdx - 1].isRoundEnd)
            return;
        // 上一波还在出海（SpawnWave 会掐掉上一个出海协程，直接刷会截断上一波）→ 顺延再等 1 秒
        if (_spawnWaveCo != null) { ScheduleWaveStreamNext(); return; }
        Planner.SpawnNextPendingWave(allowStackWhileAlive: true);
    }

    void StopWaveStream()
    {
        if (_waveStreamCo != null)
        {
            StopCoroutine(_waveStreamCo);
            _waveStreamCo = null;
        }
    }

    /// <summary>
    /// 波清 → 倒计时 → 预告+出兵链。
    /// 🔴【2026-11-01 主人拍板】波清**不弹抽奖窗**，无限裂隙与正式关/金币本统一口径：
    /// 5 秒倒计时（不冻结，玩家可趁机实时抽——裂隙实时抽仍被 TryLiveDraw 守卫拦着，
    /// 裂隙的抽奖只发生在每层开始的 CoStageEntryDraft）→「下一波来袭」预告出兵。
    /// 旧「裂隙每波清完弹连抽窗」（2026-10-21/26 口径）随本拍板整体作废。
    /// 末波/Boss 波清完走 StartStageClearRewardSequence 通关链，不进本方法 → 末波后无波间流程。
    /// </summary>
    IEnumerator CoWaveIntermissionDraftThenNextWave()
    {
        // 【2026-10-22 主人拍板】石像未点 → 一并收起，不结转（原裂隙波清口径保留；
        // 正式关石像挂在旧波间抽奖窗上，实时抽改版后本就不弹，此处对裂隙兜一把）
        if (IsEndlessRift)
            BattleStatueEventUI.ForceCollapse();

        yield return CoWaveCountdown(5f);
        // 防撤离/死亡/通关后旧协程串台：当场退场（协程被外部 StopWaveAnnounce 停时同样安全）
        if (_runClosed || !isInBattle || _stageCleared) yield break;
        yield return CoAnnounceThenSpawnNextWave();
    }

    /// <summary>
    /// 【2026-10-29 主人拍板·实时抽改版】波清后的 5 秒倒计时：
    /// 复用侧栏「下一波 N」倒计时 UI（<c>BattleSideHud.SetWaveCountdown</c>，原定时波专用、
    /// 当前闲置，canSkip=false 不可点加速，显示「下一波 N / 即将出兵…」）。
    /// 期间<b>不冻结</b>战斗 —— 玩家可趁机点常显按钮实时抽。走完由调用方播预告出兵。
    /// 撤离/死亡/通关随时收显示退场。
    /// </summary>
    IEnumerator CoWaveCountdown(float sec)
    {
        float left = sec;
        while (left > 0f)
        {
            if (_runClosed || !isInBattle || _stageCleared)
            {
                BattleSideHud.Instance?.SetWaveCountdown(false, 0f, false);
                yield break;
            }
            BattleSideHud.Instance?.SetWaveCountdown(true, left, false);
            left -= Time.unscaledDeltaTime;
            yield return null;
        }
        BattleSideHud.Instance?.SetWaveCountdown(false, 0f, false);
    }

    /// <summary>
    /// 【2026-10-21 主人拍板】每个战斗波清完时的全队回血比例（占各自最大生命，可调）。
    /// 恢复关（RestStagePopupUI 流程）下线后补上的血线口子（P1-3 方案②）。
    /// </summary>
    internal const float WaveClearHealRatio = 0.10f;

    /// <summary>
    /// 【2026-10-21 主人拍板】波清回血：主角 + 全体存活佣兵各回 最大生命 × WaveClearHealRatio。
    /// 复用佣兵治疗技同款回血原语 SkillCastService.ApplyHealToUnit（钳上限 + 治疗飘字 + 治疗量统计），
    /// 不新建第二份回血、不额外加 UI。
    /// 【2026-10-22 主人拍板 v4.1】停用：唯一调用点（BeginNextWaveCountdown）已注释；函数与常量保留不删（下线≠删除）。
    /// </summary>
    void HealPartyOnWaveCleared()
    {
        HealUnitOnWaveCleared(hero);
        var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count; i++)
                HealUnitOnWaveCleared(mercs[i]);
        }
        // 【2026-11-28 主人拍板「让加血也给宠物加」】宠物不在 GetActiveMercs，波清回血也带到
        ForEachAlivePet(p => HealUnitOnWaveCleared(p));
    }

    void HealUnitOnWaveCleared(UnitBase unit)
    {
        // 死亡单位不复活；满血时 ApplyHealToUnit 内 gained≤0 自然无操作、无飘字
        if (unit == null || unit.isDead || unit.attr == null) return;
        SkillCast.ApplyHealToUnit(unit, unit.attr.GetAttr(AttrType.MaxHp) * WaveClearHealRatio);
    }

    void StopWaveAnnounce()
    {
        if (_waveAnnounceCo != null)
        {
            StopCoroutine(_waveAnnounceCo);
            _waveAnnounceCo = null;
        }
        BattleWaveAnnounceUI.Cancel();
        _waveAnnounceRunning = false;
    }

    internal void StopWaveCountdown()
    {
        BattleSideHud.Instance?.SetWaveCountdown(false, 0f, false);
    }

    void TickWaveAnnounceInterrupt()
    {
        if (!_waveAnnounceRunning || !UnitsCanAct || _stageCleared || _portalActive)
            return;

        if (CountAliveMonsters() > 0)
        {
            StopWaveAnnounce();
            StopWaveCountdown();
        }
    }

    IEnumerator CoAnnounceThenSpawnNextWave()
    {
        if (_waveAnnounceRunning || _stageCleared || _portalActive) yield break;
        if (FindNextUnspawnedWaveIndex() < 0) yield break;

        // 【2026-10-17 主人报「切屏回来战斗卡住，人物站着不动」】_waveAnnounceRunning / _waveAnnounceCo
        // 是「有借有还」闸门：预告协程若在播放中被中断（协程被停 / 播放链抛异常 / 切后台恢复首帧异常），
        // 标志没人清 → Update 里 `if (_waveAnnounceCo != null) return` 永远进不去，
        // 下一波永远不刷，英雄干站着没怪可打。与 2026-10-05 中途抽奖 UnitsCanAct 卡死同形态，
        // 同样用 try/finally 兜住归还。
        try
        {
            _waveAnnounceRunning = true;
            int nextIdx = FindNextUnspawnedWaveIndex();
            bool boss = nextIdx >= 0 && _waves != null && nextIdx < _waves.Count
                        && _waves[nextIdx] != null && _waves[nextIdx].isBossWave;
            // 【2026-11-23 主人拍板·狗营救分镜】关 3 精英末波按 Boss 播报（「首领来袭」大图 + 不叠下面那行字）
            bool bossLook = boss || IsPetRescueEliteWaveAnnounce(nextIdx);
            var kind = bossLook ? BattleWaveAnnounceUI.Kind.Boss : BattleWaveAnnounceUI.Kind.NextWave;
            // 带上本波原型播报（箭雨 / 夹击 / 围杀…），让玩家知道这波跟上一波不一样。
            // 【2026-10-07 主人拍板】Boss 波已经有「首领来袭」大图，下面不再叠一行字。
            string announce = (bossLook || Planner == null) ? "" : Planner.WaveAnnounceText(nextIdx);

            // 【T10】羁绊副本 Boss 前剧情：Boss 波刷出前播，播完再走「首领来袭」大图 + 刷怪。
            // 本协程期间 _waveAnnounceRunning=true，SpawnNextPendingWave 不会被提前触发（沿用既有闸门）。
            if (boss && IsBondDungeon)
            {
                bool bondDone = false;
                BondDungeonStoryBeats.PlayBeforeBoss(() => bondDone = true);
                float watchdog = 0f;
                while (!bondDone && watchdog < 300f)
                {
                    watchdog += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (!bondDone) Debug.LogWarning("[BattleManager] 羁绊副本 Boss 前剧情 5 分钟未完成，强制放行 Boss 波");
            }

            // 【2026-11-26 主人拍板】友军助阵改到 Boss 战斗前就位，不再等 Boss 波打到 40% 血中途乱入。
            // 放在「首领来袭」播报前：三人先走进场说完话，播报后 Boss 立刻刷出，时序干净。
            if (boss)
                yield return CoPreBossRescueArrival();

            // ===== T3 敌对乱入：目标波开打前播剧情，播完才刷怪 =====
            // 门禁复用现成出口：只在线性正式主线放行；引导 / 羁绊 / 竞技场 / 活动副本 / 裂隙 零触发。
            bool intruderWave = nextIdx >= 0 && _waves != null && nextIdx < _waves.Count
                                && _waves[nextIdx] != null
                                && !string.IsNullOrEmpty(_waves[nextIdx].intruderEventId)
                                && _waves[nextIdx].intruderSlotCount > 0;
            bool intruderGate = IsFormalMainRun && !IsTutorialRun && !IsBondDungeon
                                && !IsArena && !IsActivityDungeon && !IsEndlessRift
                                && NormalOnlyContentAllowed(BattleDifficulty);   // 剧情只普通难度：困难/噩梦不播（与主线剧情统一口径）
            // 【2026-11-26 主人拍板】强盗原挪到关3/关7、替换末波；同日改回：关3 恢复本章怪物末波，只留关7。
            // 门禁仍读多关位真源（Plan 打标同款双保险）；关3 狗营救剧情照旧，不再有强盗抢时序。
            int curIntruderStageIdx = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : -1;
            // 【2026-11-26】剧情一次性下沉到这里：强盗怪每关必刷（Plan 不再用旗挡打标），
            // 但对话仍按 eventId 全篇只播一次；老档在旧第6关播过 → 关7 照样刷强盗、只跳过台词。
            var intruderSave = SaveSystem.Instance?.Data;
            bool intruderStorySeen = false;
            if (intruderWave && intruderSave != null)
                intruderStorySeen = intruderSave.HasIntruderStorySeen(_waves[nextIdx].intruderEventId);
            if (intruderWave && intruderGate
                && IntruderEventDirector.IsBanditFlavorStage(curIntruderStageIdx)
                && !IntruderEventDirector.IsDogRescueBanditStage(curIntruderStageIdx)
                && !intruderStorySeen)
            {
                bool done = false;
                BattleEntryDraftPanel.Hide();   // 幂等：防抽奖按钮盖住对话窗（Settlement.cs:387 同款）
                bool playing = false;
                try
                {
                    // eventId 仅作 storyKey 传入（本批剧情只有一种，按章节分派台词）
                    playing = IntruderStoryBeats.TryPlayIntruder(CurrentChapter, _waves[nextIdx].intruderEventId, () => done = true);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[BattleManager] 敌对乱入剧情播放异常，放行本波: " + e.Message);
                    // 剧情可能已开播（timeScale 被压 0 / 对话窗停在半句）：强制收掉再放行，绝不卡 timeScale=0
                    StoryDirector.Ensure().StopPlaying();
                    var dlg = DialogueUI.Instance;
                    if (dlg != null) dlg.Hide();
                    playing = false;
                }
                if (playing)
                {
                    // 批次5 修2：开播即 Mark（防同关重进重播；多周目由 Plan 不打标兜底）
                    SaveSystem.Instance?.Data?.MarkIntruderStorySeen(_waves[nextIdx].intruderEventId);
                    float intruderWatchdog = 0f;
                    while (!done && intruderWatchdog < 300f)
                    {
                        intruderWatchdog += Time.unscaledDeltaTime;
                        yield return null;
                    }
                    if (!done) Debug.LogWarning("[BattleManager] 敌对乱入剧情 5 分钟未完成，强制放行本波");
                }
                // 【2026-11-30 修·强盗波一开打抽奖按钮整组消失】上面那次 Hide() 走的是 Finish()：
                // 它把 _liveMode 置 false + SetDraftVisible(false) 整组收掉（语义只是「别压住剧情窗」），
                // 而剧情播完这里原本没有任何还原 → 这一波从开打一路到结算都没有抽奖入口（1-7 实机反馈）。
                // 【2026-12-16】抽奖下线后没有常显抽奖面板要还原，剧情播完保持收起态
                if (SlotMachineDefs.RUN_DRAFT_ENABLED)
                    BattleEntryDraftPanel.EnterLiveStart(null);
            }

            yield return BattleWaveAnnounceUI.CoPlay(kind, announce);
        }
        finally
        {
            _waveAnnounceRunning = false;
            _waveAnnounceCo = null;
            StopWaveCountdown();
        }

        // 【2026-11-23 统一编排器】演出占用战场期间不补刷下一波（本条出口是唯一没走
        // BeginNextWaveCountdown 闸的路径）：直接跳过，下一帧 Update Emergency 在演出释放后自然补上。
        if (!_stageCleared && !_portalActive && CountAliveMonsters() <= 0 && !CutsceneOccupyingBattlefield)
            SpawnNextPendingWave();
    }

    IEnumerator CoPlayWaveAnnounceOnly()
    {
        if (_waveAnnounceRunning || _stageCleared || _portalActive) yield break;
        if (FindNextUnspawnedWaveIndex() < 0) yield break;

        _waveAnnounceRunning = true;
        int nextIdx = FindNextUnspawnedWaveIndex();
        bool boss = nextIdx >= 0 && _waves != null && nextIdx < _waves.Count
                    && _waves[nextIdx] != null && _waves[nextIdx].isBossWave;
        var kind = (boss || IsPetRescueEliteWaveAnnounce(nextIdx)) ? BattleWaveAnnounceUI.Kind.Boss : BattleWaveAnnounceUI.Kind.NextWave;
        // 带上本波原型播报（箭雨 / 夹击 / 围杀…），让玩家知道这波跟上一波不一样。
        // 【2026-10-07 主人拍板】Boss 波已经有「首领来袭」大图，下面不再叠一行字。
        string announce = (kind == BattleWaveAnnounceUI.Kind.Boss || Planner == null) ? "" : Planner.WaveAnnounceText(nextIdx);
        yield return BattleWaveAnnounceUI.CoPlay(kind, announce);
        _waveAnnounceRunning = false;
    }

    [System.Obsolete("Countdown end spawns directly; announce runs at countdown start.")]
    IEnumerator CoAnnounceAndSpawnNextWave()
    {
        yield return CoPlayWaveAnnounceOnly();
        if (!_stageCleared && !_portalActive && CountAliveMonsters() <= 0)
            SpawnNextPendingWave();
    }

    /// <summary>预告播放中点击加速：立刻出兵</summary>
    public bool TrySkipToNextWave()
    {
        if (!isInBattle || _stageCleared || _portalActive) return false;
        if (!_waveAnnounceRunning) return false;
        if (CountAliveMonsters() > 0) return false;
        if (FindNextUnspawnedWaveIndex() < 0) return false;

        UIManager.Instance?.ShowToast("加速出兵");
        GamePerf.Log("[BattleManager] 加速下一波");

        StopWaveAnnounce();
        StopWaveCountdown();
        SpawnNextPendingWave();
        return true;
    }

    /// <summary>兼容旧调用名</summary>
    void TrySpawnWaveByProgress() => SpawnNextPendingWave();
    void TrySpawnWavesApproachingScreen() => SpawnNextPendingWave();
    int FindNextUnspawnedWaveIndex() => Planner.FindNextUnspawnedWaveIndex();


    int _aliveMonsterCache = -1;
    int _aliveMonsterCacheFrame = -1;

    internal int CountAliveMonsters()
    {
        int frame = Time.frameCount;
        if (_aliveMonsterCacheFrame == frame && _aliveMonsterCache >= 0)
            return _aliveMonsterCache;

        int n = 0;
        for (int i = 0; i < monsters.Count; i++)
        {
            // 【悬赏狂潮】悬赏客串怪是额外奖励目标，不计入清波计数（纯奖励钟，到点自己撤，不卡通关/开门）。
            if (monsters[i] is Monster bountyMb && bountyMb.IsBountyExtra) continue;
            if (monsters[i] != null && !monsters[i].isDead) n++;
        }
        _aliveMonsterCache = n;
        _aliveMonsterCacheFrame = frame;
        return n;
    }

    /// <summary>
    /// 生成/移除怪物后必须调用：CountAliveMonsters 的缓存只按帧失效，
    /// 同一帧内刷完怪立刻再读会拿到刷怪前的旧值（曾导致引导关误判"没刷出来"而补刷一整波）。
    /// </summary>
    internal void InvalidateAliveMonsterCache()
    {
        _aliveMonsterCacheFrame = -1;
        _aliveMonsterCache = -1;
    }

    int GetStageMonsterGoal()
    {
        int goal = 0;
        if (_waves != null)
        {
            for (int i = 0; i < _waves.Count; i++)
            {
                var w = _waves[i];
                if (w == null) continue;
                if (Rules.QuestCountsOnlySpawnedWaves && !w.spawned) continue;
                goal += w.monsterCount;
            }
        }
        return Mathf.Max(1, goal);
    }

    public void RefreshStageQuestProgress()
    {
        int goal = GetStageMonsterGoal();
        int defeated = Mathf.Clamp(_defeatedMonsterKills, 0, goal);
        BattleUI.Instance?.UpdateQuest(_stageQuestObjective, defeated, goal, StageQuestClearGold);
    }

    public static void GetBattleVisibleX(out float minX, out float maxX, float pad = 0.7f)
    {
        var cam = Camera.main;
        if (cam == null || !cam.orthographic)
        {
            minX = -6f;
            maxX = 6f;
            return;
        }
        // 【2026-11-24】判定锁现状：读不随动态视野缩放变化的基准，点击落点 / 刷怪点不漂移。
        float halfW = GameConfig.CombatJudgeOrthoSize() * cam.aspect;
        float cx = cam.transform.position.x;
        minX = cx - halfW + pad;
        maxX = cx + halfW - pad;
        if (maxX - minX < 1.5f)
        {
            minX = cx - 2f;
            maxX = cx + 2f;
        }
    }

    internal void EnsureMonsterPrefabReady()
    {
        // 【2026-10-05 主人拍板「资源层 fail fast」】原先 PoolManager 为空是静默 return，
        // 怪刷不出来后波次层只会无限重播「下一波来袭」。这里必须报出来。
        if (PoolManager.Instance == null)
        {
            Debug.LogError("[BattleManager] PoolManager 未就绪，怪物预制体无从加载");
            return;
        }
        if (PoolManager.Instance._monsterPrefab != null) return;
        var prefab = Resources.Load<GameObject>("Prefabs/Monster/Monstersmoban")
                  ?? Resources.Load<GameObject>("Prefabs/Monster/Monster");
        if (prefab != null)
        {
            PoolManager.Instance.Preload("Monster", prefab, 8);
            PoolManager.Instance._monsterPrefab = prefab;
            Debug.Log("[BattleManager] 补载怪物预制体: " + prefab.name);
        }
        else
            Debug.LogError("[BattleManager] 找不到怪物预制体 Prefabs/Monster/Monstersmoban");
    }

    /// <summary>
    /// 切换战斗背景：根据章节加载对应的视差背景
    /// </summary>
    void SwitchBattleBackground(int chapter)
    {
        ParallaxBackground parallax = FindObjectOfType<ParallaxBackground>();
        if (parallax != null)
        {
            parallax.SwitchBackground(chapter);
            parallax.ResetHeroOrigin();
        }
        else
        {
            Debug.LogWarning("[BattleManager] ParallaxBackground未找到，跳过背景切换");
        }
    }
}
