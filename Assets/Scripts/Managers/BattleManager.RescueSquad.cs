using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// BattleManager 友军救场 + 入场救援（2026-12-29 从 BattleManager.Waves.cs 纯位移拆出，内容原样未改）。
/// T4 濒死救场 / T6 入场救援 / 波末撤场。
/// </summary>
public partial class BattleManager
{
    // ============================================================
    // 批次4（2026-11-20 T4/T5/T6/T9）：友军救场 + 入场救援
    // ============================================================
    // T4 触发链：UnitBase.Damage.cs 实际扣血后 → TryTriggerRescueOnWounded（门禁+Boss波+阈值+一次旗）
    //   → CoRescueArrival：先 SpawnRescueSquad(满血 1f) 落人，再 CoRescueBattleScene 头顶气泡演（2026-11-23 起不再走全屏立绘）。
    // T6 入场救援：BattleStartSequenceCoroutine 的 FinishBattleIntro 之后 → CoEntryRescueBeforeFirstWave
    //   → 先 SpawnRescueSquad(0.4 低血起步) 落人 → CoEntryRescueBattleScene 气泡 + 刀光 → 首波照常刷。
    // 波末：Update 通关检测点 TickRescueSquadWaveEnd —— T5 直接撤场；T6 先谢幕剧情再撤场（不拦结算）。
    // 撤场兜底：StopBattleSpawnCoroutines（换关/撤离/收尾）→ DespawnRescueSquad，不带到结算/下一关。
    // 🔴 不调 UnlockMerc（临时入队不算已拥有，照 RunDraftDirector.cs:583 引导分支口径）。
    // 🔴 友方机器人死亡零奖励口径在 MonsterDeath 已处理，本批不碰。

    /// <summary>T4 濒死阈值（主人 2026-11-18 拍板 40%；实测过频再单独拍板调，不私自改）。</summary>
    internal const float RescueHpRatio = 0.4f;
    /// <summary>固定救场小队（2026-11-20 拍板①；2026-11-23 主人拍板治疗位换牧师）：加百列 H023 剑盾 / 艾拉 H015 游侠 / 莉娜 H017 牧师，squadId="SQ_MAIN"。</summary>
    static readonly string[] RescueSquadHireIds = { "H023", "H015", "H017" };
    /// <summary>
    /// 救场小队生成点的玩家前方基线（2026-11-23 由 2.2 收窄到 1.0）：救场/入场救援都改战场演出，
    /// 三个说话人必须同框。窄屏（720×1280）画面右边界 ≈ 开战位 +3.89，旧基线 2.2 + 1.1×2
    /// 会把第三人推到屏外（气泡被钳在屏幕边缘、脱离本人）→ 现为 1.0 / 2.1 / 3.2。
    /// </summary>
    const float RescueSpawnAheadBase = 1.0f;
    const float RescueSpawnAheadStep = 1.1f;   // 队内成员错位间距

    /// <summary>
    /// 救场小队屏外生成点（2026-11-23 主人「佣兵那些剧情是不是也有这些问题」）：
    /// 画面左缘再往外这么多 —— 生成那一刻玩家看不到 pop 出现，随后由 <see cref="Mercenary.BeginMapEnter"/>
    /// 走到编队位，观感是「援军从左侧走进来」。与狗剧情 <c>DOG_RUN_IN_SPAWN_MARGIN</c> 同口径。
    /// </summary>
    const float RescueWalkInMargin = 0.9f;

    /// <summary>T4 本关已触发旗：命中即置 true 不再查；换关在 ResetWaveProgress 清（T8 关卡级口径）。</summary>
    bool _rescueShownThisStage;
    /// <summary>当前在场的是不是 T6 入场救援（true=波末判成败后撤场；false=T5 救场，波末直接撤场）。</summary>
    bool _rescueEntryMode;
    /// <summary>波末成败/撤场只走一次的闸（Update 通关检测点可能多帧命中）。</summary>
    bool _rescueWaveEndHandled;
    /// <summary>在场救场小队（T5/T6 共用生成撤场链）。</summary>
    readonly List<Mercenary> _rescueSquad = new List<Mercenary>();
    /// <summary>救场/谢幕剧情协程句柄；换关/撤离随 StopBattleSpawnCoroutines 停。</summary>
    Coroutine _rescueStoryCo;
    /// <summary>T5 救场对话是否正冻着场（只解自己冻的场，防误解冻死亡/结算的冻场）。</summary>
    bool _rescueFrozeUnits;

    /// <summary>Boss 波进行中（读现有 WaveData.isBossWave 标记，不新造判据）。</summary>
    bool IsBossWaveActive => _activeWaveIndex >= 0 && _waves != null && _activeWaveIndex < _waves.Count
        && _waves[_activeWaveIndex] != null && _waves[_activeWaveIndex].isBossWave;

    /// <summary>
    /// T4 触发判定（唯一调用点：UnitBase.Damage.cs RecordDamageTaken 之后，玩家/友军每次受伤查一次，不每帧轮询）。
    /// 全部满足才触发：Boss 波进行中 + 该单位血量 ≤40% 且未死 + 本关未触发过 + 门禁全过 + 表里有 Rescue 事件。
    /// </summary>
    public void TryTriggerRescueOnWounded(UnitBase unit)
    {
        if (_rescueShownThisStage) return;              // 本关一次旗：命中过就不再查（最廉价的先查）
        if (!isInBattle || _stageCleared || _runClosed) return;
        // 门禁（复用 Settlement.cs:267-380 现成出口）：主线正式关 / 支线岛才可能触发；
        // 显式排除 引导 / 羁绊 / 竞技场 / 活动副本 / 裂隙。
        if (!(IsFormalMainRun || IsSideIsland)) return;
        if (IsTutorialRun || IsBondDungeon || IsArena || IsActivityDungeon || IsEndlessRift) return;
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return;   // 剧情只普通难度：困难/噩梦不播（与主线剧情统一口径）
        if (!IsBossWaveActive) return;                  // 只在 Boss 波进行中触发
        // 【2026-11-28 主人「只有最终boss来助阵 按剧情来」】同一支 SQ_MAIN 只在章末大 Boss 出场，
        // 关5 中 Boss 濒死也不再空降三人（支线岛豁免，它本身就是单 Boss 战）。
        if (!IsSideIsland)
        {
            int stageIdx0 = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : -1;
            if (ActProgressionDefs.BossKindOfStage(stageIdx0) != 2) return;
        }
        if (unit == null || unit.attr == null) return;
        if (unit.currentHp <= 0f) return;               // 已到致死一击的不算（死亡走各自流程，不和复活链叠加）
        float maxHp = Mathf.Max(1f, unit.attr.GetAttr(AttrType.MaxHp));
        if (unit.currentHp / maxHp > RescueHpRatio) return;
        // 事件匹配：主线按章（EV01=Rescue/preBattle:1 → chapter=1）；支线岛按岛（EV04=Rescue/island:2 → islandId=2）
        IntruderEventTable.Row row;
        bool has = IsSideIsland
            ? IntruderEventDirector.TryGetRescueForIsland(SideIslandId.ToString(), out row)
            : IntruderEventDirector.TryGetRescueForChapter(CurrentChapter, out row);
        if (!has) return;
        // 批次5 修1：存档级一次性（§一.8「全篇 3-5 次」拍板）——该救场剧情已看过 → 不再演，但人照来。
        // 【2026-11-28 主人「boss 之前还是没有佣兵」·同一病根收口】旧写法 `HasIntruderStorySeen → return`
        // 把剧情一次性旗当成了兵力开关（看过一次 → 这章以后濒死也没人来）。与 CoPreBossRescueArrival /
        // CoEntryRescueBeforeFirstWave 统一口径：**兵力每次都来，台词只首播一次**。
        // eventId 天然隔离主线 EV01 / 支线岛 EV04；data 为空视为未看（老档兼容）。
        var rescueData = SaveSystem.Instance?.Data;
        bool rescueStorySeen = rescueData != null && rescueData.HasIntruderStorySeen(row.eventId);
        if (!rescueStorySeen) rescueData?.MarkIntruderStorySeen(row.eventId);   // 开播即 Mark（照 Entry :775 口径：跳过也算看过）
        _rescueShownThisStage = true;   // 命中即置"本关已触发"，不再查
        _rescueStoryCo = StartCoroutine(CoRescueArrival(rescueStorySeen));
    }

    /// <summary>
    /// T5 救场（2026-11-23 改战场内演出）：三名满血友军直接入场开打，台词走战斗头顶气泡。
    /// 不再开全屏立绘窗、不再靠 StoryDirector 的 timeScale=0 定格 —— 这段发生在玩家 40% 血、
    /// Boss 波进行中，弹立绘等于「战斗中弹剧情 + 回来又变像素小人」（主人 11-23 拍板）。
    /// 先落人再演也让救场当场生效：莉娜的治疗与加百列的盾立刻接上，比「演完才落地」更救命。
    /// </summary>
    /// <param name="storySeen">该救场剧情是否已看过（存档一次性旗）：true → 三人照常满血入场参战，只不演气泡台词。
    /// 【2026-11-28】与 Boss 前助阵同口径：旗只管台词，不是兵力开关。</param>
    IEnumerator CoRescueArrival(bool storySeen = false)
    {
        SpawnRescueSquad(1f, entryMode: false);   // 救场友军满血入场
        if (_rescueSquad.Count == 0)
        {
            // 一个都没生成：不静默兜底造人，报错后照常打（流程不能卡）
            Debug.LogError("[BattleManager] 救场小队一个都没生成，救场演出跳过（战斗照常）");
            _rescueStoryCo = null;
            yield break;
        }
        if (storySeen)
        {
            // 剧情已看过：人照来（满血参战），只是不再演一遍「让让！盾立住了」
            Debug.Log("[BattleManager] 濒死救场：剧情已看过，只落人不演");
            _rescueStoryCo = null;
            yield break;
        }
        yield return CoRescueBattleScene();
        _rescueStoryCo = null;
    }

    /// <summary>
    /// 救场·战场演出（2026-11-23）：三人轮流喊话 + 玩家回一句，气泡贴本人头上（跟着单位走）。
    /// 【2026-11-23 主人「冻场」】对话期间冻住全场（UnitsCanAct=false），与引导 TalkBlock / 狗营救对话同源。
    /// 默认（T5 濒死救场）：三人先不冻场地走到编队位（冻着会僵在屏外），全员到位后才冻场开口，说完 finally 解冻继续打。
    /// 【2026-11-28 主人「助战佣兵来助战的时候要先冻场说个台词再开始」】<paramref name="freezeFromStart"/>=true
    /// 用于 Boss 波前的助阵：入场那一刻就冻场（玩家不会再走开、三人稳稳站进画面），说完再解冻放 Boss 波。
    /// 走入靠 <see cref="Mercenary.BeginMapEnter"/> 的 walkWhileFrozen，冻着照样走得进来，不会僵在屏外。
    /// 台词取 IntruderStoryBeats.RescueBattleLines（支线岛版/揭底版/首遇版），取不到人跳过该句。
    /// 【2026-11-28】<paramref name="storyLines"/> 非空则用它替换默认台词：Boss 波前助阵走剧情版
    /// （<see cref="IntruderStoryBeats.RescueArriveStoryLines"/>），濒死救场仍走默认的战中短句。
    /// </summary>
    IEnumerator CoRescueBattleScene(bool freezeFromStart = false,
        List<IntruderStoryBeats.EntryBattleLine> storyLines = null)
    {
        var talk = BattleHeadTalkUI.Ensure();
        if (talk == null)
        {
            Debug.LogError("[BattleManager] BattleHeadTalkUI 取不到，救场演出跳过（友军已入场，战斗照常）");
            yield break;
        }
        var lines = storyLines ?? IntruderStoryBeats.RescueBattleLines(
            IsSideIsland ? 0 : CurrentChapter,
            IsSideIsland ? SideIslandId.ToString() : null);

        // 整段（走入 + 台词）都在 try 里：冻场与解冻必须成对，任何一步异常都不能把 UnitsCanAct 卡在 false
        try
        {
            // 助阵口径：入场即冻，玩家不跑、三人站定再开口
            if (freezeFromStart && UnitsCanAct) { UnitsCanAct = false; _rescueFrozeUnits = true; }

            // 走入期默认不冻场：冻着走不动会僵在屏外（T5 此刻 UnitsCanAct 为 true，走入照常）
            for (int i = 0; i < lines.Count; i++)
            {
                if (_runClosed || _stageCleared) yield break;
                var walker = ResolveSquadSpeaker(lines[i].Speaker);
                if (walker == null) continue;   // 该位已阵亡/未生成：跳过这句，不兜底换人
                yield return CoWaitRescueSpeakerInPlace(walker);   // 走到位再开口，气泡不落在屏外
            }

            // 全员到位后整段冻场播台词：进来前谁能动才由谁冻，finally 只解自己冻的那次
            if (!_rescueFrozeUnits && UnitsCanAct) { UnitsCanAct = false; _rescueFrozeUnits = true; }
            for (int i = 0; i < lines.Count; i++)
            {
                if (_runClosed || _stageCleared) break;   // 玩家死了/已通关：立刻收掉气泡，别压在结算上
                var unit = ResolveSquadSpeaker(lines[i].Speaker);
                if (unit == null) continue;   // 该位已阵亡/未生成：跳过这句，不兜底换人
                yield return talk.CoPlayLine(unit, lines[i].Text, lines[i].Hold);
            }
        }
        finally
        {
            // 死亡冻场/结算已接管时不动 UnitsCanAct，只解自己冻的那次
            if (_rescueFrozeUnits && !_runClosed && !_stageCleared) UnitsCanAct = true;
            _rescueFrozeUnits = false;
        }
    }

    /// <summary>生成救场小队（T5 满血 1f / T6 低血 startHpRatio=0.4）。固定三人同一支队伍，不随机。</summary>
    void SpawnRescueSquad(float hpRatio, bool entryMode)
    {
        var mm = MercenaryManager.Instance;
        if (mm == null) { Debug.LogError("[BattleManager] 救场小队生成失败：MercenaryManager.Instance 为空"); return; }
        if (hero == null) { Debug.LogError("[BattleManager] 救场小队生成失败：hero 为空"); return; }
        _rescueEntryMode = entryMode;
        float heroX = UnitBase.GetCombatX(hero);
        float z = unitRoot != null ? unitRoot.position.z : hero.transform.position.z;
        // 【2026-11-23 主人「佣兵那些剧情是不是也有这些问题」】旧写法把三人直接 Instantiate 在队伍前方
        //（heroX+1.0/2.1/3.2）—— 冻场中凭空出现、连走路都没有，和狗剧情「突然出现」是同一个病根。
        // 改走现存唯一屏外走入机制（Mercenary.BeginMapEnter，与抽卡入场同款）：
        // 屏外左缘生成 → 走到编队位 → 到点自动交还普通 AI。朝向由 StepMapEnter 每帧按位移方向翻，不会倒着跑。
        GetBattleVisibleX(out float visMin, out float visMax, 0.35f);
        float enterX0 = visMin - RescueWalkInMargin;
        int spawned = 0;
        for (int i = 0; i < RescueSquadHireIds.Length; i++)
        {
            float targetX = heroX + RescueSpawnAheadBase + i * RescueSpawnAheadStep;
            // 起点与终点同间距错开 → 三人保持队形一起走进来，不会叠在同一处出生
            float enterX = enterX0 - i * RescueSpawnAheadStep;
            var merc = SpawnRescueSquadMember(mm, RescueSquadHireIds[i],
                new Vector3(enterX, UnitBase.GROUND_Y, z), targetX,
                hpRatio);
            if (merc != null)
            {
                // T6 入场救援挂在 FinishBattleIntro 之后（战前 UnitsCanAct=false），不传 walkWhileFrozen
                // 就会被冻在屏外看不见 —— 这正是「突然出现/看不到人」的成因；
                // T5 走入期不冻场（三人走到位后才冻场念台词），同一口径照走。
                merc.BeginMapEnter(targetX, 1, walkWhileFrozen: true);
                _rescueSquad.Add(merc);
                spawned++;
            }
        }
        Debug.Log($"[BattleManager] 救场小队屏外入场 hpRatio={hpRatio:0.##} entryMode={entryMode} spawned={spawned}/3 enterX={enterX0:0.##}");
    }

    /// <summary>
    /// 单个救场友军生成链（照 SpawnTutorialMercAt 的步骤，身份改用花名册真值）：
    /// SpawnMercenary(AssetId) → 挂技能/真名/真 hireId → 进 allyUnits → 挂死亡 → 计贡献 → 按比例起步血量。
    /// 🔴 不调 UnlockMerc —— 临时入队不算已拥有（RunDraftDirector.cs:583 引导分支同口径）。
    /// </summary>
    Mercenary SpawnRescueSquadMember(MercenaryManager mm, string hireId, Vector3 pos, float cameraExtendX, float hpRatio)
    {
        if (!MercRosterDefs.TryGetByHireId(hireId, out var def) || string.IsNullOrEmpty(def.AssetId))
        {
            Debug.LogError($"[BattleManager] 救场友军花名册查不到 hireId={hireId}（fail-closed 不生成，不兜底造人）");
            return null;
        }
        // SpawnMercenary 只认 AssetId（mercId 口径）；hireId 由下方 SetHireId 补挂并按需重建基底（共用 asset 的行，如 H015/H005 共用 gongshou101）
        var merc = mm.SpawnMercenary(def.AssetId, pos, 1);
        if (merc == null)
        {
            Debug.LogError($"[BattleManager] 救场友军生成失败 hireId={hireId} assetId={def.AssetId}");
            return null;
        }
        merc.SetupBattleSkills(def.ActiveSkillId, def.PassiveSkillId);
        // 【2026-11-28 主人「换个名」】助战三人战场头顶名走昵称（赤壁/风羽/圣光），与我方同脸佣兵区分开；
        // 花名册真名/招募池/图鉴一个字不动 —— Mercenary.SetDisplayName 的「一律用真名」口径对普通佣兵照旧，
        // 这里只对救场小队开口子（唯一映射表在 IntruderStoryBeats.RescueSquadDisplayName，与剧情台词同源）。
        merc.SetDisplayName(IntruderStoryBeats.RescueSquadDisplayName(hireId) ?? def.Name);
        merc.SetHireId(hireId);
        if (!allyUnits.Contains(merc))
            allyUnits.Add(merc);
        merc.OnDead += OnMercenaryDead;
        RunStats.EnsureAlly(GetAllyMvpKey(merc), GetAllyMvpDisplayName(merc));
        float maxHp = merc.attr != null ? merc.attr.GetAttr(AttrType.MaxHp) : 100f;
        merc.currentHp = Mathf.Max(1f, maxHp * Mathf.Clamp01(hpRatio));
        // 注意 pos 现在是屏外走入起点，镜头扩展必须按【编队落点】算（cameraExtendX），
        // 按起点算会把 maxX 顶错位置（旧实现按 pos.x+6f，pos 原来就是落点，同口径）。
        ExtendCameraMaxX(cameraExtendX + 6f);
        return merc;
    }

    /// <summary>
    /// 波末收口（T5 战后台词 + 撤场 / T6 成败判定 + 撤场）。唯一调用点：Update 的通关检测块
    /// （所有波刷完 + 场上无活怪），即 Boss 波结束、StartStageClearRewardSequence 之前 ——
    /// 后续剧情播在撤场前，结算不被拦截。
    /// </summary>
    void TickRescueSquadWaveEnd()
    {
        if (_rescueWaveEndHandled || _rescueSquad.Count == 0) return;
        _rescueWaveEndHandled = true;
        if (!_rescueEntryMode)
        {
            _rescueStoryCo = StartCoroutine(CoRescueAfterBattleThenDespawn());   // T5：战后补几句再撤场
            return;
        }
        _rescueStoryCo = StartCoroutine(CoRescueOutcomeThenDespawn());   // T6：先成败剧情再撤场
    }

    /// <summary>
    /// T5 战后台词（2026-11-23 主人「其他的战斗完再继续说几句就行」）：战中只播 2 句最短救场说明，
    /// 「谁托的/为什么来」挪到这里——波末我方已赢、播在撤场前，与 T6 谢幕同一条 PlayRescueBeats 出口。
    /// </summary>
    IEnumerator CoRescueAfterBattleThenDespawn()
    {
        Debug.Log("[BattleManager] 救场波末：我方已赢 → 播救场战后台词");
        bool done = false;
        BattleEntryDraftPanel.Hide();   // 与 T6 同款：先收掉结算抽奖面板，别压住剧情
        bool playing = false;
        try
        {
            playing = IntruderStoryBeats.TryPlayRescueAfterBattle(
                IsSideIsland ? 0 : CurrentChapter,
                IsSideIsland ? SideIslandId.ToString() : null,
                () => done = true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 救场战后台词播放异常，直接撤场放行结算: " + e.Message);
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (playing)
        {
            float watchdog = 0f;
            while (!done && watchdog < 300f)
            {
                watchdog += Time.unscaledDeltaTime;
                yield return null;
            }
            if (!done) Debug.LogWarning("[BattleManager] 救场战后台词 5 分钟未完成，强制撤场放行结算");
        }
        DespawnRescueSquad();
        _rescueStoryCo = null;
    }

    /// <summary>T6 谢幕（2026-11-20 三次拍板）：播点在 Update 通关检测点（必然我方已赢）→ 统一「救援成功·受伤版」剧情（小队受伤没死，无死亡暗示）→ 撤场。不拦结算。</summary>
    IEnumerator CoRescueOutcomeThenDespawn()
    {
        Debug.Log("[BattleManager] 入场救援波末：我方已赢 → 播救援成功谢幕（受伤口径）");
        bool done = false;
        BattleEntryDraftPanel.Hide();   // T9 同款
        bool playing = false;
        try
        {
            playing = IntruderStoryBeats.TryPlayRescueOutcome(() => done = true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 入场救援谢幕剧情播放异常，直接撤场放行结算: " + e.Message);
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (playing)
        {
            float watchdog = 0f;
            while (!done && watchdog < 300f)
            {
                watchdog += Time.unscaledDeltaTime;
                yield return null;
            }
            if (!done) Debug.LogWarning("[BattleManager] 入场救援谢幕剧情 5 分钟未完成，强制撤场放行结算");
        }
        DespawnRescueSquad();
        _rescueStoryCo = null;
    }

    /// <summary>
    /// 撤场：逐个 DespawnMercenary（MercenaryManager.cs:539，同时清 _activeMercs 与 allyUnits 并销毁实体）。
    /// 阵亡成员的 GameObject 已随死亡动画 Destroy（Mercenary.OnDeathRelease），假 null 直接跳过。
    /// 调用点：波末收口 / StopBattleSpawnCoroutines（换关/撤离/收尾）—— 撤场后场上无残留、不带到结算/下一关。
    /// </summary>
    void DespawnRescueSquad()
    {
        if (_rescueStoryCo != null)
        {
            StopCoroutine(_rescueStoryCo);
            _rescueStoryCo = null;
        }
        // StopCoroutine 不触发协程 finally：若正冻在 T5 对话中撤场，这里补解冻（只解自己冻的场）
        if (_rescueFrozeUnits)
        {
            if (!_runClosed && !_stageCleared) UnitsCanAct = true;
            _rescueFrozeUnits = false;
        }
        if (_rescueSquad.Count == 0) return;
        var mm = MercenaryManager.Instance;
        for (int i = 0; i < _rescueSquad.Count; i++)
        {
            var m = _rescueSquad[i];
            if (m == null) continue;   // 阵亡已销毁（Unity 假 null）
            if (mm != null) mm.DespawnMercenary(m);
            else Destroy(m.gameObject);
        }
        _rescueSquad.Clear();
        Debug.Log("[BattleManager] 救场小队已撤场（无残留）");
    }

    /// <summary>
    /// T6 入场救援（2026-11-23 改战场内演出）：进 Boss 关先把 3 名低血友军（startHpRatio=0.4，表值优先）
    /// 落在队伍前方 → 在场上用战斗小人 + 头顶气泡演「被咬住、搭把手」 → 首波照常刷。
    /// 挂点 = BattleStartSequenceCoroutine 的 FinishBattleIntro 之后（队伍与镜头都已就位）。
    /// 一次性：存档级 intruderStorySeenKeys（key=eventId）只管**剧情**，多周目不重播；
    /// 【2026-11-28】友军生成不再被这个旗挡（旗只管台词），重复进关照样三人到场参战。
    /// </summary>
    IEnumerator CoEntryRescueBeforeFirstWave()
    {
        // 门禁：主线正式关专属；引导/羁绊/竞技场/活动副本/裂隙零触发；难度局不写存档级标记（NormalOnlyContentAllowed 口径）
        if (!IsFormalMainRun || IsTutorialRun || IsBondDungeon || IsArena || IsActivityDungeon || IsEndlessRift) yield break;
        if (!NormalOnlyContentAllowed(BattleDifficulty)) yield break;
        // 触发关：该章 Boss 关（关 10 / stageIdx0=9 大 Boss，走 ActProgressionDefs 单一出口，不自写判据）
        if (currentStage == null || currentStage.type != StageType.Boss) yield break;
        int stageIdx0 = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : -1;
        if (ActProgressionDefs.BossKindOfStage(stageIdx0) != 2) yield break;
        // 查表：Entry 一律挂 preBattle:章（2026-11-20 拍板⑥）
        IntruderEventTable.Row row;
        bool has = false;
        try { has = IntruderEventDirector.TryGetEntryForNode("preBattle:" + CurrentChapter, out row); }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 入场救援事件查询异常，跳过: " + e.Message);
            yield break;
        }
        if (!has) yield break;
        // 【2026-11-28 主人「boss 之前还是没有佣兵」】旧写法 `HasIntruderStorySeen → yield break`
        // 把「剧情看过」当成「不再来人」：存档级 intruderStorySeenKeys 按 eventId 一次性，
        // 看过一次之后这一章终 Boss 前就永远没有援军（主人实测就是这么「没有佣兵」的）。
        // 现在拆开：**兵力每次进 Boss 关都来**，只有台词/演出首播一次（多周目不重播，剧情不腻）。
        var data = SaveSystem.Instance?.Data;
        bool storySeen = data != null && data.HasIntruderStorySeen(row.eventId);
        if (!storySeen) data?.MarkIntruderStorySeen(row.eventId);   // 开演即记（跳过也算看过，同 MarkPreStorySeen 口径）

        // 先落人再演：旧流程是「全屏窗演完才生成友军」，画面里没有人、回来才是像素小人（割裂根因）。
        // 现在三人直接站在队伍前方（低血起步），气泡就贴在本人头上。
        float hp = row.startHpRatio > 0f ? row.startHpRatio : RescueHpRatio;   // 表值优先，缺省 0.4（拍板③）
        SpawnRescueSquad(hp, entryMode: true);
        if (_rescueSquad.Count == 0)
        {
            // 一个都没生成：不静默兜底造人，报错后照常放行首波（流程不能卡）
            Debug.LogError("[BattleManager] 入场救援三名友军一个都没生成，战场演出跳过（首波照常）");
            yield break;
        }
        if (storySeen)
        {
            // 剧情已看过：人照来（低血友军照常参战），只是不再演一遍「被咬住、搭把手」
            Debug.Log("[BattleManager] 入场救援：剧情已看过，只落人不演");
            yield break;
        }

        // 演出期间压住硬刷兜底（照 PetRescue 同款）；玩家若已点「开始战斗」则演出内部提前收场
        bool prevGate = _preBattleStoryPlaying;
        _preBattleStoryPlaying = true;
        yield return CoEntryRescueBattleScene();
        _preBattleStoryPlaying = prevGate;
    }

    /// <summary>
    /// 【2026-11-26 主人拍板】友军助阵改为 Boss 波刷出前就位（原 T5 等 Boss 波打到 40% 血才中途来，
    /// 主人嫌乱）。挂点 = CoAnnounceThenSpawnNextWave 的 Boss 播报前，先落人再说话，播报后 Boss 立刻刷。
    /// 门禁 / 查表全部复用 T5 现成出口；命中即置 _rescueShownThisStage，
    /// 老受伤触发链 TryTriggerRescueOnWounded 首行早退，绝不在同一关再来一次。
    /// 【2026-11-28】存档一次性旗只管台词：**兵力每次 Boss 波都来**，剧情只首播一次
    ///（否则本章关5 中Boss 看过一次就把 EV01 消耗掉，关10 终 Boss 前永远没有援军）。
    /// 不动表：triggerNode=hp40 列保留不删（口径变更只改时机，不改事件身份）。
    /// </summary>
    IEnumerator CoPreBossRescueArrival()
    {
        if (_rescueShownThisStage) yield break;
        if (!isInBattle || _stageCleared || _runClosed) yield break;
        if (!(IsFormalMainRun || IsSideIsland)) yield break;
        if (IsTutorialRun || IsBondDungeon || IsArena || IsActivityDungeon || IsEndlessRift) yield break;
        if (!NormalOnlyContentAllowed(BattleDifficulty)) yield break;
        // 【2026-11-28 主人「只有最终boss来助阵 按剧情来」】只在章末大 Boss（BossKind==2，stageIdx0=9）来人；
        // 关5 中 Boss 不再助阵。支线岛本身就是一场单 Boss 战（BossKind 按章号算不到 2），豁免。
        // 「按剧情来」= 章 2/3/4/6/8 没配 Rescue 行 → 仍无援军，不补表。
        int stageIdx0 = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : -1;
        if (!IsSideIsland)
        {
            if (ActProgressionDefs.BossKindOfStage(stageIdx0) != 2) yield break;
        }

        IntruderEventTable.Row row;
        bool has = IsSideIsland
            ? IntruderEventDirector.TryGetRescueForIsland(SideIslandId.ToString(), out row)
            : IntruderEventDirector.TryGetRescueForChapter(CurrentChapter, out row);
        if (!has) yield break;
        // 【2026-11-28 主人「boss 之前还是没有佣兵」·同一病根】
        // 旧写法 `HasIntruderStorySeen → yield break` 把剧情一次性旗当成兵力开关：
        // EV01（第1章救场）在本章关5 中Boss 播过一次就永久消耗 → 关10 终 Boss 前再没人来。
        // 现在拆开：**兵力每次 Boss 波都来**（满血三人照常参战），台词/冻场演出只首播一次。
        var data = SaveSystem.Instance?.Data;
        bool storySeen = data != null && data.HasIntruderStorySeen(row.eventId);
        // 【2026-11-29 主人「让第一次到第 10 关也播剧情版」】EV01 旗可能被前面关位的救场提前消耗，
        // 老档首次打终 Boss 就只剩「还是我们仨」。主线只要本关还没通关过（= 第一次来）就照常播
        // 4 句剧情版；通关后再进才走复访版。支线岛沿用原旗口径，不扩范围。
        if (!IsSideIsland && storySeen && data != null && !data.HasStageCleared(CurrentChapter, stageIdx0))
            storySeen = false;
        if (!storySeen) data?.MarkIntruderStorySeen(row.eventId);

        _rescueShownThisStage = true;
        SpawnRescueSquad(1f, entryMode: false);   // 满血入场，与旧救场同口径
        if (_rescueSquad.Count == 0)
        {
            Debug.LogError("[BattleManager] Boss 前助阵三人一个都没生成，跳过演出（Boss 波照常）");
            yield break;
        }
        if (storySeen)
        {
            // 剧情已看过：人照来，只留一句「还是我们仨」（不重播整段 4 句、不入场即冻场，
            // 冻场只发生在三人走到位之后那一句的 1.2s 里 —— 见 CoRescueBattleScene 的走入/冻场分段）
            yield return CoRescueBattleScene(storyLines: IntruderStoryBeats.RescueArriveRepeatLines());
            yield break;
        }
        // 【2026-11-28 主人「助战佣兵来助战的时候要先冻场说个台词再开始」】
        // 旧写法是 `if (!_liveStartRequested) yield return CoRescueBattleScene();` —— 这个闸在正式关恒为 true：
        // 正式关是实时抽/实时开打，玩家早在进关阶段就点过「开始战斗」（DoStartFight 置标记，Settlement.cs:1487），
        // 一路到 Boss 波前都不会复位 → 台词永远不播，只凭空落三个人，观感就是「助战兵突然出现、谁都不认识」。
        // 现在无条件演，且 freezeFromStart=true（入场即冻场，站定说完再解冻放 Boss 波）：
        // 本协程在「首领来袭」播报之前、_waveAnnounceRunning=true 期间跑，场上没有新怪要刷，冻场不挡任何开打。
        // 【2026-11-28 主人「佣兵进来后应该说的是剧情的对话 不是说的上阵的台词」】台词换成剧情版
        //（谁、为什么来），战中那两句「盾立住了 / 奶给你拉满」只留给濒死救场 T5。
        yield return CoRescueBattleScene(freezeFromStart: true,
            storyLines: IntruderStoryBeats.RescueArriveStoryLines());
    }

    /// <summary>
    /// 入场救援·战场演出（2026-11-23）：三名低血友军在队伍前方被咬住 → 头顶气泡轮流喊话 → 玩家回一句
    /// → 收尾三处刀光表示冲进围圈。纯视觉/零统计污染：不生成假怪、不结算伤害、不计数、
    /// 不动波数怪数（铁律 40/41）——台上这三人本来就是这一关要参战的真实友军。
    /// 全程 unscaled 时间，与 PetRescue / StoryDirector 同口径。
    /// </summary>
    IEnumerator CoEntryRescueBattleScene()
    {
        var talk = BattleHeadTalkUI.Ensure();
        if (talk == null)
        {
            Debug.LogError("[BattleManager] BattleHeadTalkUI 取不到，入场救援战场演出跳过（友军已入场，首波照常）");
            yield break;
        }
        var lines = IntruderStoryBeats.EntryBattleLines(CurrentChapter);
        for (int i = 0; i < lines.Count; i++)
        {
            // 玩家已点「开始战斗」：立刻收掉演出让路（剧情只是插播，不挡开打）
            if (_liveStartRequested) break;
            var unit = ResolveSquadSpeaker(lines[i].Speaker);
            if (unit == null) continue;   // 该位没生成/已阵亡：跳过这句，不兜底换人
            yield return CoWaitRescueSpeakerInPlace(unit, abortOnLiveStart: true);   // 走到位再开口，气泡不落在屏外
            yield return talk.CoPlayLine(unit, lines[i].Text, lines[i].Hold);
        }

        // 收尾刀光：玩家冲进围圈解围（纯特效，不结算伤害）
        var vfx = BattleVFXSystem.Instance;
        if (vfx != null)
        {
            float z = unitRoot != null ? unitRoot.position.z : 0f;
            var first = _rescueSquad[0];
            float cx = first != null ? UnitBase.GetCombatX(first)
                : (hero != null ? UnitBase.GetCombatX(hero) + 2f : 0f);
            vfx.PlaySlash(new Vector3(cx - 0.5f, UnitBase.GROUND_Y + 0.4f, z), 1, VfxFaction.Ally);
            vfx.PlaySlash(new Vector3(cx + 0.5f, UnitBase.GROUND_Y + 0.4f, z), -1, VfxFaction.Ally);
            yield return new WaitForSecondsRealtime(0.35f);
        }
    }

    /// <summary>
    /// 说话人槽位 → 场上单位（0/1/2 = 救场小队，3 = 玩家）；救场与入场救援两段演出共用。取不到返回 null。
    /// 认人用花名册 hireId（不认 _rescueSquad 下标）：三人里万一某个生成失败，下标会整体前移，
    /// 按顺序取会把加百列的台词安到艾拉头上。
    /// </summary>
    UnitBase ResolveSquadSpeaker(IntruderStoryBeats.EntrySpeaker who)
    {
        if (who == IntruderStoryBeats.EntrySpeaker.Player) return hero;
        int idx = (int)who;
        if (_rescueSquad == null || idx < 0 || idx >= RescueSquadHireIds.Length) return null;
        string hire = RescueSquadHireIds[idx];
        for (int i = 0; i < _rescueSquad.Count; i++)
        {
            var m = _rescueSquad[i];
            if (m != null && m.hireId == hire) return m;
        }
        return null;   // 该位没生成/已阵亡：调用方跳过这句，不兜底换人
    }

    /// <summary>
    /// 等说话人从屏外走到编队位再开口（2026-11-23）：走入途中头顶气泡的锚点还在屏幕外，
    /// 会被钳在画面边缘、脱离本人 —— 与狗剧情「气泡看不到」是同一个病根（锚点跑到屏外）。
    /// 5 秒看门狗：窄屏里队尾第三人从屏外走到编队位约 2.5~3 秒，留足余量；
    /// 真走不进来也照常说，绝不把演出卡死。非佣兵 / 已到位直接放行。
    /// abortOnLiveStart=true（T6 入场救援）：玩家一点「开始战斗」就不再等，立刻收掉演出让路。
    /// </summary>
    IEnumerator CoWaitRescueSpeakerInPlace(UnitBase unit, bool abortOnLiveStart = false)
    {
        var merc = unit as Mercenary;
        if (merc == null) yield break;
        float t = 0f;
        while (t < 5f && merc != null && merc.IsMapEntering && !_runClosed && !_stageCleared)
        {
            if (abortOnLiveStart && _liveStartRequested) yield break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }
}
