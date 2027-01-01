using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 战斗编排器 partial —— 2026-12-16 主人拍板「局内取消抽奖、改杀怪掉装备」：
// 击杀掉落触发（TryDropEquipOnKill）/ 按档位生成（RollDropEquips）/ 地面掉落演出 + 生效链（CoDropAndApplyEquip）。
//
// 唯一出口约定：
//   · 数值真源 = EquipDropDefs（掉率 / 件数 / 品质档 / bonusStar / 模式门）；
//   · 生成出口 = ConfigManager.GetRandomEquipInstances（透传 forcedRarityId）；
//   · 表现出口 = EquipGroundDropFx.SpawnForDraftReward（复用抽奖掉落演出，不另造一套）；
//   · 生效出口 = RunDraftDirector.CoApplyEquipCard（空槽自动穿、有旧件弹替换确认，与抽奖同一出口）；
//   · 战力反馈 = PlayerPowerHud.NotifyGain（头顶飘字，仅战力数字+称赞）；属性净增另走 GlobalToastUI.Show(force:true)；
//     2026-12-18 主人拍板：掉落不再自动弹开奖卡，看详细属性改为点装备弹 EquipStatTipUI（再点关闭）。
public partial class BattleManager
{
    /// <summary>
    /// 主角与地面掉落装备的横向拾取半径（世界单位）：主角 X 与掉落 X 差值小于它就视为碰到、弹替换窗。
    /// 【2026-12-29 主人反馈「拾取范围太小、装备就在眼前掉的，要近到几乎重叠才能拾取」】0.85 仅约等于
    /// 装备图标半宽，且杀怪掉落还往背离主角方向外甩 0.38（EquipGroundDropFx.BURST_SIDE_KICK），
    /// 加上近战交战距离后落点常在主角前 1.6~1.9，必须贴到装备正上方才触发。
    /// 调为 2.0（约地面光环半宽 0.81 + 主角半宽 + 一段靠近余量）：走到光池附近即拾取，
    /// 仍小于半屏宽（约 3.04），不会变成全屏自动吸。
    /// </summary>
    const float PICKUP_RADIUS = 2.0f;
    /// <summary>
    /// 纵向（车道）对齐容差（世界单位）：装备现在贴地落在它的车道上，主角得走到同一排才算「碰到」。
    /// 2027-01-01 主人报「玩家走进或者上下移动的时候装备像在天上 碰了没反应」：原来只比横向 X，
    /// 装备又架空悬着，观感和碰撞对不上；现在装备贴地 + 横向 / 纵向都对上才拾取（上下走位·对齐车道才碰到）。
    /// 取 0.8（约 2.5 个最小车道间距），同排即中、差一整排不误触。
    /// </summary>
    const float PICKUP_LANE_TOLERANCE = 0.8f;
    /// <summary>
    /// 落地停稳后「玩家一直没走过去」的兜底秒数：到点自动吸附（装备飞进身上 + 必弹 toast）。
    /// 走近仍立即拾取；未走近则自动结束等待，走既有生效出口 → 装备飞入身上 → 弹出获得 toast。
    /// 引导局不走此值（见 <see cref="TUTORIAL_PICKUP_WAIT"/>）。
    /// 【2026-12-29 主人拍板】原设 3 秒；【2026-12-30 主人拍板「把兜底时间改成 1 秒」】改为 1 秒，
    /// 装备落地停稳后最多躺 1 秒就自动获取，不再让玩家等。
    /// 计时口径：scaled 时间且玩家不能操作（冻场/暂停/升级三选一）时停表，不把兜底烧在弹窗上。
    /// </summary>
    const float PICKUP_POP_TIMEOUT = 1f;
    /// <summary>引导局落地后固定等待秒数：引导关玩家常站桩输出，不走走近碰撞，2 秒后直接弹替换窗。</summary>
    const float TUTORIAL_PICKUP_WAIT = 2f;

    /// <summary>待处理的掉落卡（队列只串行「拾取 → 替换确认 → 生效吸收」；地面出场在入队那一刻就发生）。</summary>
    struct PendingDrop
    {
        public DraftCard Card;
        public bool ShowCard;
        /// <summary>击杀瞬间的怪身起点快照；脚本补掉时取最近一次击杀的快照。</summary>
        public EquipDropOrigin Origin;
        /// <summary>入队时立即出场的掉落演出实例（2027-01-01：同波多件一起出现，替换仍按队列一件一件来）。</summary>
        public EquipGroundDropFx Fx;
    }

    /// <summary>最近一次击杀的怪身快照（脚本掉落拍用，避免补掉时又走天降）。</summary>
    EquipDropOrigin _lastKillOrigin;

    readonly List<PendingDrop> _pendingDrops = new List<PendingDrop>();
    bool _dropPumpRunning;
    bool _stageClearWaitingDrops;
    /// <summary>道具掉落演出等待是否已超时放行（见 <see cref="CoWaitDropsThenStageClear"/>；新局复位）。</summary>
    bool _dropFxWaitTimedOut;
    /// <summary>【2026-12-16 检查补】局代号：每次新局 <see cref="ResetEquipDropStateForNewRun"/> 时 +1，
    /// 上一局残留的掉落泵 / 等掉落协程据此自行退场，不串新局、不覆盖新局状态。</summary>
    int _dropGen;

    // 引导局掉落计数（新一局在 ResetEquipDropStateForNewRun 里清零）
    /// <summary>引导局已击杀的怪数（1-based 计到第几个怪；只在 TryDropTutorialOnKill 里累加）。</summary>
    int _tutorialKillCount;
    /// <summary>引导局脚本掉落拍序号（TutorialDirector 的 CoMidBattleDraft 每调一次 +1；第 1 拍只等打怪掉落）。</summary>
    int _tutorialDropBeatIndex;
    /// <summary>引导局「打第 2 个怪掉落」是否已触发（防重复掉；第 1 拍据此判断是等掉落还是兜底补掉）。</summary>
    bool _tutorialFirstDropTriggered;

    /// <summary>
    /// 新一局开始（<c>BattleManager.StartNewRunInternal</c>）：清掉上一局残留的掉落队列、运行标志与引导击杀/掉落拍计数，
    /// 保证同一进程连打多局时引导口径不串、旧局残留协程不串新局。
    /// </summary>
    void ResetEquipDropStateForNewRun()
    {
        // 局代号 +1：上一局若还有残留的 CoDropPump / CoWaitDropsThenStageClear 协程，看到代号变了就自行退场，
        // 其 finally 也按代号判断，不覆盖新局的队列与标志。
        _dropGen++;
        // 上一局还躺在地上 / 挂在队列里的掉落物先收掉（防换局后残留演出）；再清队列
        for (int i = 0; i < _pendingDrops.Count; i++)
        {
            var fx = _pendingDrops[i].Fx;
            if (fx != null) fx.Dismiss();
        }
        _pendingDrops.Clear();
        _dropPumpRunning = false;
        _stageClearWaitingDrops = false;
        _dropFxWaitTimedOut = false;
        _tutorialKillCount = 0;
        _tutorialDropBeatIndex = 0;
        _tutorialFirstDropTriggered = false;
        _lastKillOrigin = default;
    }

    // ============================================================
    // T2：击杀掉落触发（由 BattleManager.MonsterDeath.OnMonsterDead 调）
    // ============================================================

    /// <summary>
    /// 击杀怪掉装备：按 <see cref="EquipDropDefs"/> 档位掷掉率 → 生成 → 严格变强过滤 → 排队走掉落演出 + 生效。
    /// <para>模式门：只正式主线（<see cref="EquipDropDefs.IsKillDropAllowed"/>）；引导局特殊处理为
    /// 「打第 2 个怪必掉 1 件」（<see cref="TryDropTutorialOnKill"/>）；竞技场 / 裂隙 / 资源副本等一律不掉。</para>
    /// </summary>
    void TryDropEquipOnKill(Monster m)
    {
        if (m == null) return;
        // 击杀当场取身体中心快照（怪随后会被回池，演出泵排到时不能再读尸体坐标）。
        _lastKillOrigin = EquipDropOrigin.From(m);
        // 【2026-12-16 主人拍板「引导装备改成打第二个怪掉落」】引导局不走随机掉落：
        // 数击杀，打第 2 个怪必掉 1 件（其余击杀不掉）；后面第二/三拍仍走 CoTutorialDropBeat 照旧各掉一件。
        if (IsTutorialRun)
        {
            TryDropTutorialOnKill(m);
            return;
        }
        if (!EquipDropDefs.IsKillDropAllowed(this)) return;

        // 关位必须取章内 0..9（CurrentSubIndex0）：currentStageIndex 只是大关内 0..4，
        // 拿它判 BossKindOfStage 会把「第 2 大关的关 5」误判成普通关、关 10 永远判不到大 Boss。
        int stageIdx0 = ChapterManager.Instance != null ? ChapterManager.Instance.CurrentSubIndex0 : 0;
        var tier = EquipDropDefs.TierOf(m, stageIdx0);
        if (tier == EquipDropDefs.Tier.None) return;

        float chance = EquipDropDefs.DropChanceOf(tier);
        if (chance < 1f && Random.value >= chance) return;

        int count = EquipDropDefs.DropCountOf(tier);
        var equips = RollDropEquips(tier, count);
        if (equips == null || equips.Count == 0) return;

        bool showCard = !EquipDropDefs.IsSmallMob(tier);
        for (int i = 0; i < equips.Count; i++)
        {
            var eq = equips[i];
            if (eq == null) continue;
            // T3 严格变强过滤：换装净差 <= 0（不如身上同槽）→ 不掉落，按 EquipScrapGold 折强化石。
            // 与 DraftPool.CollectEquipCards 的 strictlyBetter 同一真值（PowerCalc.EquipSwapPowerDelta）。
            if (PowerCalc.EquipSwapPowerDelta(eq) <= 0)
            {
                ConvertDropToEnhanceStone(eq);
                continue;
            }
            EnqueueDrop(BuildDropCard(eq), showCard, _lastKillOrigin);
        }
    }

    /// <summary>
    /// 引导局：数击杀，打第 <see cref="EquipDropDefs.TUTORIAL_KILL_DROP_INDEX"/> 个怪必掉 1 件
    /// （2026-12-16 主人拍板「装备改成打第二个怪掉落」）。
    /// <para>只触发一次；生成口径与脚本掉落拍 <see cref="CoTutorialDropBeat"/> 同一出口
    /// （<see cref="DraftPool.PickOne"/>，首件确定性 tutorialFixed 由 DraftPool 已抽模板计数维护）。
    /// 取不到卡时不置 <c>_tutorialFirstDropTriggered</c>，让第一拍脚本走兜底补掉，别让引导断档。</para>
    /// </summary>
    void TryDropTutorialOnKill(Monster m)
    {
        if (!EquipDropDefs.IsDropModeAllowed(this)) return;
        _tutorialKillCount++;
        if (!EquipDropDefs.IsTutorialKillDrop(this, _tutorialKillCount)) return;
        if (_tutorialFirstDropTriggered) return;

        var card = DraftPool.PickOne(DraftCategory.Equip, false);
        if (!card.IsValid || card.Kind != DraftCardKind.Equip || card.Equip == null)
        {
            Debug.LogWarning($"[BattleManager.EquipDrop] 引导第 {_tutorialKillCount} 个怪掉落：装备卡取不到，本件跳过（第一拍走兜底）");
            return;
        }
        _tutorialFirstDropTriggered = true;
        Debug.Log($"[BattleManager.EquipDrop] 引导局第 {_tutorialKillCount} 个怪击杀 → 掉落 1 件装备（{card.Title}）");
        EnqueueDrop(card, showCard: true, _lastKillOrigin);
    }

    // ============================================================
    // T3：掉落生成
    // ============================================================

    /// <summary>
    /// 按档位生成 <paramref name="count"/> 件掉落装备：逐件掷品质（<see cref="EquipDropDefs.RollRarityId"/>）
    /// → <c>GetRandomEquipInstances(..., bonusStar, ..., capToMilestone:true, forcedRarityId)</c>。
    /// 生成失败只 LogWarning 不静默吞（该件跳过，其余照常）。
    /// </summary>
    List<EquipInstance> RollDropEquips(EquipDropDefs.Tier tier, int count)
    {
        if (ConfigManager.Instance == null)
        {
            Debug.LogWarning("[BattleManager.EquipDrop] ConfigManager 缺失，本次掉落跳过");
            return null;
        }
        int ch = CurrentChapter;
        int blacksmithLevel = TownSystem.Instance != null ? TownSystem.Instance.GetBuildingLevel(BuildingType.Blacksmith) : 1;
        int bonusStar = EquipDropDefs.BonusStarOf(tier);
        StageType stageType = currentStage != null ? currentStage.type : StageType.Normal;
        var list = new List<EquipInstance>(count);
        for (int i = 0; i < count; i++)
        {
            string rarityId = EquipDropDefs.RollRarityId(tier, ch);
            var one = ConfigManager.Instance.GetRandomEquipInstances(
                1, blacksmithLevel, bonusStar, stageType, GameConfig.RIFT_DROP_ATTR_BONUS,
                false, ch, false, false, BattleDifficulty, capToMilestone: true, forcedRarityId: rarityId);
            if (one == null || one.Count == 0 || one[0] == null)
            {
                Debug.LogWarning($"[BattleManager.EquipDrop] 掉落生成失败（tier={tier} 品质={rarityId} 章={ch}），本件跳过");
                continue;
            }
            list.Add(one[0]);
        }
        return list;
    }

    /// <summary>不合格掉落折强化石：数量取 <see cref="GameConfig.EquipScrapGold"/>（与结算折金同一公式）。</summary>
    void ConvertDropToEnhanceStone(EquipInstance eq)
    {
        if (eq == null) return;
        int stones = GameConfig.EquipScrapGold(eq.rarity, eq.star);
        if (stones <= 0) return;
        // 【2026-12-27 主人拍板「高品质装备拆解后有几率掉」】被折算掉的掉落件视同拆解，同走拆解掉洗练石
        EnchantStoneSource.OnDecompose(eq.rarity, save: false, notify: true);
        Debug.Log($"[BattleManager.EquipDrop] 掉落不如当前同槽，折强化石 ×{stones}（{eq.equipName} {eq.rarity}）");
    }

    /// <summary>
    /// 主角是否走到了地面掉落装备旁边（横向距离 &lt; <see cref="PICKUP_RADIUS"/>，且车道上下对齐在
    /// <see cref="PICKUP_LANE_TOLERANCE"/> 内）。
    /// 演出 fx 根节点就钉在落点上（<see cref="EquipGroundDropFx.Apply"/> 里 transform.SetPositionAndRotation(_land)），
    /// 横向直接读它的世界 x；纵向读它贴地的那条地面线 <see cref="EquipGroundDropFx.GroundY"/> 与主角脚底比。
    /// 取不到 fx 时视为"已碰到"（走兜底放行，别把流程卡死）。
    /// </summary>
    static bool IsHeroTouchingDrop(EquipGroundDropFx fx)
    {
        var hero = Hero.Instance;
        if (hero == null) return true;
        if (fx == null) return true;
        if (Mathf.Abs(UnitBase.GetCombatX(hero) - fx.transform.position.x) >= PICKUP_RADIUS) return false;
        return Mathf.Abs(hero.FootY - fx.GroundY) < PICKUP_LANE_TOLERANCE;
    }

    /// <summary>把掉落装备包成 <see cref="DraftCard"/>（复用 CoApplyEquipCard / 开奖卡的装备卡口径）。</summary>
    static DraftCard BuildDropCard(EquipInstance eq)
    {
        return new DraftCard
        {
            Kind = DraftCardKind.Equip,
            Id = "drop_" + (string.IsNullOrEmpty(eq.templateId) ? "equip" : eq.templateId),
            Title = string.IsNullOrEmpty(eq.equipName) ? eq.templateId : eq.equipName,
            Desc = DraftPool.FormatEquipDesc(eq),
            Rarity = DraftPool.MapRarity(eq.rarity),
            Tag = SynergyTag.None,
            Star = eq.star < 1 ? 1 : eq.star,
            PowerDelta = PowerCalc.EquipSwapPowerDelta(eq),
            Equip = eq,
        };
    }

    // ============================================================
    // T4：拾取与生效链（串行泵 + 单件流程）
    // ============================================================

    void EnqueueDrop(DraftCard card, bool showCard, EquipDropOrigin origin = default)
    {
        if (!card.IsValid) return;
        // 【2027-01-01 主人报「瞬间清完一波怪 装备一件一件掉落 替换了一件才出下一件 很怪」】
        // 入队那一刻就出场（同一帧多杀 → 多件同时落地，EquipGroundDropFx 自动横向错开）；
        // 队列只决定「拾取 → 替换确认 → 吸收」一件一件来，不再挡着下一件出场。
        var p = new PendingDrop { Card = card, ShowCard = showCard, Origin = origin };
        if (card.Equip != null)
            p.Fx = EquipGroundDropFx.SpawnForDraftReward(card.Equip, ResolveEquipSlotWorld(card.Equip.slotType),
                gateBeforeAbsorb: true, burstFrom: origin);
        _pendingDrops.Add(p);
        if (!_dropPumpRunning) StartCoroutine(CoDropPump());
    }

    /// <summary>串行处理队列：只串行「拾取 → 替换确认 → 吸收」，防止替换确认窗并发打架；出场早已在 EnqueueDrop 完成。</summary>
    IEnumerator CoDropPump()
    {
        int gen = _dropGen;
        _dropPumpRunning = true;
        try
        {
            while (_pendingDrops.Count > 0 && !_runClosed && gen == _dropGen)
            {
                var p = _pendingDrops[0];
                _pendingDrops.RemoveAt(0);
                yield return CoResolveDrop(p);
            }
        }
        finally
        {
            // 旧局残留泵（代号已变）不许清 / 改新局的队列与运行标志。
            if (gen == _dropGen)
            {
                _dropPumpRunning = false;
                // 局收尾 / 异常提前退出：已出场在地面上的剩余掉落物一并收掉，别留在结算画面上
                for (int i = 0; i < _pendingDrops.Count; i++)
                {
                    var fx = _pendingDrops[i].Fx;
                    if (fx != null) fx.Dismiss();
                }
                _pendingDrops.Clear();
            }
        }
    }

    /// <summary>
    /// 通关链等掉落收尾（由 <see cref="StartStageClearRewardSequence"/> 在末只怪还有掉落演出时挂起）：
    /// ① 先等装备掉落队列（拾取 / 替换确认 / 生效吸收）走完，保证 Boss / 精英的必掉装备能随
    /// <c>ClearRunEquipment → SnapshotEquippedToPersistent</c> 带出；超时兜底 120s（覆盖走近 / 1 秒自动吸附 + 替换确认 60s 自动选 + 落地 / 吸收演出）。
    /// ② 【2027-01-02 主人拍板「都掉完了按照以前的规则替换或者出战斗结果」】再等道具掉落演出（金币 / 材料 /
    /// 钻石 / 卷轴）全部吸完：否则结果界面一弹、清场会把还在场上飞的掉落物直接抹掉。超时兜底 <see cref="DROP_FX_WAIT_TIMEOUT"/>。
    /// </summary>
    IEnumerator CoWaitDropsThenStageClear()
    {
        int gen = _dropGen;
        _stageClearWaitingDrops = true;
        yield return CoWaitDropPumpIdle(120f);
        float fxGuard = 0f;
        while (gen == _dropGen && !_runClosed && EquipGroundDropFx.AliveCount > 0 && fxGuard < DROP_FX_WAIT_TIMEOUT)
        {
            fxGuard += Time.unscaledDeltaTime;
            yield return null;
        }
        // 等满超时仍有残留演出：记下来，后续重入通关链时不再被它挡住（防卡死，和 120s 兜底同思路）
        if (gen == _dropGen && EquipGroundDropFx.AliveCount > 0)
        {
            _dropFxWaitTimedOut = true;
            Debug.LogWarning($"[BattleManager.EquipDrop] 道具掉落演出等待超时（{DROP_FX_WAIT_TIMEOUT}s），仍有 {EquipGroundDropFx.AliveCount} 个未演完，放行通关链");
        }
        // 等待期间已换新局（Reset 已把标志清零）：不再碰标志，也不对新局误触发通关链。
        if (gen != _dropGen) yield break;
        _stageClearWaitingDrops = false;
        if (_runClosed || _stageCleared || _rewardSequenceStarted) yield break;
        if (CountAliveMonsters() > 0) yield break;
        StartStageClearRewardSequence();
    }

    /// <summary>道具掉落演出等收尾的兜底秒数（一次道具掉落约 2.7s 吸完，留足余量不卡流程）。</summary>
    const float DROP_FX_WAIT_TIMEOUT = 8f;

    /// <summary>等掉落队列（串行泵）全部跑完再返回；超时 / 局收尾即放行（不抛错、不卡流程）。</summary>
    IEnumerator CoWaitDropPumpIdle(float timeoutSec)
    {
        float guard = 0f;
        while ((_dropPumpRunning || _pendingDrops.Count > 0) && guard < timeoutSec && !_runClosed)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    /// <summary>
    /// 单件掉落外壳：蹦出 → 落地停稳 → 走近拾取（或超时自动吸附）→ 替换确认 → 生效吸收。
    /// 【2026-12-20 主人报「打怪掉武器后玩家不动、替换窗不弹」】定身范围收窄到「替换确认 → 生效吸收」一段
    /// （计数式定身，在 <see cref="CoResolveDrop"/> 里 Push、finally 里 Pop）。
    /// 【2026-12-30 主人报「装备就在眼前却不弹界面、绕几圈捡不起来，非得等时间到了才自动获取」】
    /// 去掉「落地停稳」那一段定身：12-29 改成「主角走过去碰到才弹」后，落地演出（约 2.2s）期间必须让玩家
    /// 立刻能走位 —— 否则玩家看着装备掉在眼前、推着摇杆却走不过去，兜底一到就被自动吸附。
    /// 落点钉在击杀位置（<see cref="EquipGroundDropFx.Apply"/> 的 _land），不再依赖主角站住不动。
    /// </summary>
    IEnumerator CoDropAndApplyEquip(DraftCard card, bool showCard, EquipDropOrigin origin = default)
    {
        var eq = card.Equip;
        if (eq == null || _runClosed) yield break;
        // 直接调用方（引导脚本掉落拍）没有经过 EnqueueDrop 的提前出场，这里补出场再走同一条生效链。
        var fx = EquipGroundDropFx.SpawnForDraftReward(eq, ResolveEquipSlotWorld(eq.slotType),
            gateBeforeAbsorb: true, burstFrom: origin);
        yield return CoResolveDrop(new PendingDrop { Card = card, ShowCard = showCard, Origin = origin, Fx = fx });
    }

    /// <summary>
    /// 单件掉落生效流程（由 <see cref="CoDropPump"/> / <see cref="CoDropAndApplyEquip"/> 调用）：
    /// 演出早已由 <see cref="EnqueueDrop"/> 出场（<see cref="PendingDrop.Fx"/>）→ 等落地停稳 → 走近拾取 / 超时自动吸附
    /// → 生效（空槽自动穿 / 有旧件弹替换确认）→ 放行飞进槽位或原地收回 → 战力反馈（数字滚动 + 飘字 + 属性 toast）。
    /// 与 <c>CoInstantPick</c> 的装备分支同一套节拍；定身只在「替换确认 → 生效吸收」这一段（见下方 Push/finally Pop）。
    /// </summary>
    IEnumerator CoResolveDrop(PendingDrop pending)
    {
        var card = pending.Card;
        var eq = card.Equip;
        var fx = pending.Fx;
        if (eq == null || _runClosed)
        {
            if (fx != null) fx.Dismiss();
            yield break;
        }
        var hero = Hero.Instance;

        var dir = RunDraftDirector.Instance ?? RunDraftDirector.Ensure(this);
        if (dir == null)
        {
            Debug.LogError("[BattleManager.EquipDrop] RunDraftDirector 缺失，掉落装备无法生效");
            if (fx != null) fx.Dismiss();
            yield break;
        }

        int powerBefore = RunLoadout.TotalPower();
        // 【2026-12-17 主人拍板】换装前快照主角关键属性，换装后算净增并入战力飘字第二行。
        float[] attrBefore = SnapshotHeroAttrs(Hero.Instance);
        Vector3? slotTarget = ResolveEquipSlotWorld(eq.slotType);
        Debug.Log($"[BattleManager.EquipDrop诊断] 处理掉落装备={eq.templateId} fx={(fx != null ? "有" : "null")} originValid={pending.Origin.IsValid}");
        // 局在演出途中收尾（死亡 / 撤离 / 换关）：当场收掉残影退场，绝不再弹替换窗（防盖在结算 / 带回城）。
        if (_runClosed)
        {
            if (fx != null) fx.Dismiss();
            yield break;
        }

        // 【2026-12-29 主人拍板「掉落装备到弹出替换界面的间隔太长 → 改成主角走过去碰撞后弹出」】
        // 【2027-01-01 主人拍板「只要出现就可以碰撞 不要等停稳」】碰撞判定从出场第一帧就生效——
        // 不再等落地 / 弹跳 / 停稳（原先前 1~2 秒里主角走过去碰到装备毫无反应，被当成「碰了没反应」）。
        // 兜底 1s（【2026-12-30 主人拍板】）仍从「落地停稳（Settled）」起算：没碰到时装备在地上躺 1s 再自动吸附，
        // 不把落地演出（蹦出 + 弹跳）吃掉。
        // 这期间玩家自由走位打怪（外壳没有整链定身）。
        // 【2026-12-29 P1】引导局不走走近碰撞：引导关玩家常站桩输出，固定 2 秒后直接弹替换窗；
        // 普通局维持「走近碰撞才弹 + 1 秒自动吸附」。
        // 【2026-12-30 修「就在眼前却不弹界面、绕几圈捡不起来、非得等时间到」】
        // 计时改 scaled 时间且「玩家不能操作（冻场/暂停）」时整窗停表 —— 不再把兜底烧在玩家动不了的时候。
        string pickupReason = "超时自动吸附";
        {
            bool tutorial = IsTutorialRun;
            float pickupGuard = 0f;
            float pickupLimit = tutorial ? TUTORIAL_PICKUP_WAIT : PICKUP_POP_TIMEOUT;
            bool landed = fx == null;
            while (!_runClosed && !_stageCleared)
            {
                // 【2027-01-01 D1 修】先判「玩家能不能操作」，再判「碰没碰到」：
                // 原顺序是碰撞在前 → 主角阵亡（复活选择窗 UnitsCanAct=false）或剧情/弹窗冻场时，
                // 只要尸体还压在掉落物上就会跳出拾取、把换装弹窗盖到失败结算界面上去（问题②冻结入口）。
                // 不能操作 = 整个拾取窗口冻结（含碰撞与兜底计时），等能动了再接着算。
                if (!UnitsCanAct)
                {
                    yield return null;
                    continue;
                }
                // 出现即可碰（不等停稳）
                if (!tutorial && IsHeroTouchingDrop(fx))
                {
                    pickupReason = "走近拾取";
                    break;
                }
                if (!landed && fx.Settled) landed = true;
                // 兜底计时：装备落地停稳后才开始算（碰撞本身从出场第一帧就生效）
                if (landed)
                {
                    pickupGuard += Time.deltaTime;
                    if (pickupGuard >= pickupLimit)
                    {
                        pickupReason = tutorial ? "引导固定等待" : "超时自动吸附";
                        break;
                    }
                }
                yield return null;
            }
            if (fx != null && hero != null)
            {
                float dist = Mathf.Abs(UnitBase.GetCombatX(hero) - fx.transform.position.x);
                Debug.Log($"[BattleManager.EquipDrop诊断] 拾取窗口结束：{pickupReason} 横向距离={dist:0.00} 耗时={pickupGuard:0.00}s");
            }
        }
        if (_runClosed)
        {
            if (fx != null) fx.Dismiss();
            yield break;
        }

        // 替换确认 → 生效吸收这一段定身（计数式，finally 保证任何提前退场都平衡）。
        if (hero != null) hero.PushEquipDropHold();
        bool ok = false;
        string msg = null;
        try
        {
            yield return dir.CoApplyEquipCard(card, (o, m) => { ok = o; msg = m; });

            if (fx != null)
            {
                if (ok && !_runClosed) fx.ReleaseAbsorb(slotTarget);
                else fx.Dismiss();
                float fxDoneGuard = 0f;
                while (fx != null && !fx.Finished && fxDoneGuard < 2f && !_runClosed)
                {
                    fxDoneGuard += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            if (_runClosed) yield break;

            if (!ok)
            {
                Debug.LogWarning($"[BattleManager.EquipDrop] 掉落装备未能生效：{msg}");
                yield break;
            }
        }
        finally
        {
            if (hero != null) hero.PopEquipDropHold();
        }

        RunLoadout.Save();
        RunDraftDirector.RefreshSkillPower();
        int powerDelta = RunLoadout.TotalPower() - powerBefore;
        // 【2026-12-18 主人拍板】属性净增改走屏幕中间 toast（物品变动 force=true）；战力滚动/三档称赞仍留 PlayerPowerHud。
        string attrGain = BuildAttrGainText(attrBefore, Hero.Instance);
        if (powerDelta > 0) PlayerPowerHud.NotifyGain(powerDelta);
        else PlayerPowerHud.NotifyPowerChanged();
        {
            // 【2026-12-20 主人报「获得 普通·伐木斧 这行字要按稀有度颜色变，普通应是白色」】
            // 稀有度词+装备名按稀有度着色（色值唯一出口 RarityPalette.Get，普通档 = Common 灰白近白）；
            //「获得 」与属性增量仍走 toast 默认报喜金。GlobalToastUI 的 Text 默认吃 <color> 富文本。
            // 【2026-12-29】自动吸附也要弹 toast：属性增量偶发为空时只显示装备名，保证必弹。
            string rarityHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Get(eq.rarity));
            string namePart = "<color=#" + rarityHex + ">" + EquipUiText.RarityName(eq.rarity) + "·" + card.Title + "</color>";
            string gainToast = string.IsNullOrEmpty(attrGain)
                ? "获得 " + namePart
                : "获得 " + namePart + "\u3000" + attrGain;
            GlobalToastUI.Show(gainToast, true);
        }
        RunSkillBarUI.Refresh();
        BattleUI.Instance?.UpdateRunSkillSlots();
        BattleUI.Instance?.UpdateMercSkillSlots();
        BattleUI.Instance?.UpdateCharacterSlots();
        BattleUI.Instance?.UpdateEquipQuickSlots();

        // 【2026-12-17 主人拍板】装备信息框改为「点装备才弹、再点一下就消失」：
        // 掉落不再自动弹开奖卡 —— EquipStatTipUI.Toggle 已在装备快捷槽/背包格接好（点开、再点同一件关闭）。
        // 玩家靠地面掉落 + 战力飘字 + 属性净增 toast 感知；想看详细属性自己点装备。
        // ShowDrawPrizeCard 方法保留，抽奖链路（DraftLive）仍在用，别删；showCard 参数保留兼容调用方。
    }

    // ============================================================
    // 引导局特殊处理（主人 12-16 拍板「引导特殊处理 掉落」）
    // ============================================================

    /// <summary>
    /// 引导局脚本掉落拍（TutorialDirector 的 <c>CoMidBattleDraft</c> 在抽奖关闭后的替代）：
    /// <para>【2026-12-16 主人拍板「装备改成打第二个怪掉落 第二波照常可以再掉一个 后面跟以前引导一样」】
    /// 第一拍：装备已在打第 <see cref="EquipDropDefs.TUTORIAL_KILL_DROP_INDEX"/> 个怪时当场掉落
    /// （<see cref="TryDropTutorialOnKill"/>），这里不重复掉，只等那件掉落链走完（怪身蹦出 → 替换确认 → 生效）
    /// 再放行后面的引导波；若击杀没触发（波次改动等异常）才补掉一件，别让引导断档。</para>
    /// <para>第二、三拍照旧：直接按 <see cref="DraftPool.PickOne"/>（装备类）取一件（首件仍是确定性
    /// tutorialFixed，由 DraftPool 已抽模板计数维护），走同一条「怪身蹦出 → 停稳 → 替换确认 → 生效」掉落链。</para>
    /// </summary>
    IEnumerator CoTutorialDropBeat()
    {
        if (!EquipDropDefs.IsDropModeAllowed(this)) yield break;
        _tutorialDropBeatIndex++;

        if (_tutorialDropBeatIndex == 1)
        {
            if (_tutorialFirstDropTriggered)
            {
                // 打第 2 个怪已当场掉落首件（斧子）：这一拍只等该掉落链收尾，不重复补掉。
                // 2026-12-18 曾删掉这里的 break 想让精英段那拍掉落，但第一拍 = 第一波清场后，
                // 穿透到下方会多掉一件（主人 12-19 报「装备斧子后又掉一件」）；现恢复只等不掉。
                // 精英后那拍是 index==2，不进本分支，仍走下方照常掉 1 件。
                yield return CoWaitDropPumpIdle(70f);
                yield break;
            }
            else
            {
                // 兜底：第 2 个怪的击杀没触发掉落（例如波次被改）→ 这一拍补掉一件
                _tutorialFirstDropTriggered = true;
                Debug.LogWarning("[BattleManager.EquipDrop] 引导第一拍：打第 2 个怪没触发掉落，改由脚本拍补掉一件");
                yield return CoSpawnTutorialDropCard("引导第一拍");
                yield break;
            }
        }

        yield return CoSpawnTutorialDropCard($"引导第 {_tutorialDropBeatIndex} 拍");
    }

    // ============================================================
    // 换装属性净增（2026-12-17 主人拍板：「盾墙换防…折成强化石」toast 取消，属性净增并进战力飘字）
    // ============================================================

    /// <summary>属性净增 toast 的属性顺序：主人点名的攻击/魔攻/防御/魔防/生命排最前，与 EquipStatTipUI 同口径。</summary>
    static readonly AttrType[] GainAttrOrder =
    {
        AttrType.Attack, AttrType.MagicAttack, AttrType.Defense, AttrType.MagicDefense,
        AttrType.MaxHp, AttrType.CritRate, AttrType.AttackSpeed,
        AttrType.Strength, AttrType.Intelligence, AttrType.Agility, AttrType.Vitality,
    };

    /// <summary>取主角当前关键属性的快照（换装前调用）。</summary>
    static float[] SnapshotHeroAttrs(Hero hero)
    {
        var vals = new float[GainAttrOrder.Length];
        if (hero == null || hero.attr == null) return vals;
        for (int i = 0; i < GainAttrOrder.Length; i++)
            vals[i] = hero.attr.GetAttr(GainAttrOrder[i]);
        return vals;
    }

    /// <summary>
    /// 换装前后属性差 → 屏幕中间 toast 文本（如「攻击+3 防御+1」）。
    /// 只列实际变化的属性；数值格式化走 EquipUiText.Value 唯一口径，不另写一份。
    /// </summary>
    static string BuildAttrGainText(float[] before, Hero hero)
    {
        if (before == null || hero == null || hero.attr == null) return null;
        var parts = new List<string>();
        for (int i = 0; i < GainAttrOrder.Length; i++)
        {
            var t = GainAttrOrder[i];
            float diff = hero.attr.GetAttr(t) - before[i];
            if (Mathf.Abs(diff) < 0.005f) continue;
            string sign = diff > 0f ? "+" : "";
            parts.Add(EquipUiText.Attr(t) + sign + EquipUiText.Value(t, diff, false));
        }
        return parts.Count > 0 ? string.Join(" ", parts.ToArray()) : null;
    }

    /// <summary>脚本掉落拍取一件装备并走掉落链（取不到卡只告警跳过）。</summary>
    IEnumerator CoSpawnTutorialDropCard(string tag)
    {
        var card = DraftPool.PickOne(DraftCategory.Equip, false);
        if (!card.IsValid || card.Kind != DraftCardKind.Equip || card.Equip == null)
        {
            Debug.LogWarning($"[BattleManager.EquipDrop] {tag}掉落：装备卡取不到，本拍跳过");
            yield break;
        }
        yield return CoDropAndApplyEquip(card, showCard: true, _lastKillOrigin);
    }
}
