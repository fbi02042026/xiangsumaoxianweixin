using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-11-30 由 BattleManager.Settlement.cs 纯位移拆出（手法 B，无逻辑改动）：战斗内实时抽奖 + 直抽 + 开奖卡 + 波间抽奖 + 免费老虎机
public partial class BattleManager
{
    #region 实时抽奖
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
        // 【2026-12-16 主人拍板「局内取消抽奖」】总开关关闭：实时抽入口一律拦截（按钮已隐藏，这里兜底）
        if (!SlotMachineDefs.RUN_DRAFT_ENABLED)
        {
            Debug.Log("[BattleManager] 实时抽拦截：局内抽奖已下线（SlotMachineDefs.RUN_DRAFT_ENABLED=false）");
            return false;
        }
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
        // 【2026-12-15 主人拍板】抽奖时先藏「开始战斗」，等装备装上（掉落→替换确认→飞进装备栏）再弹回来
        BattleEntryDraftPanel.BeginLiveDraw();
        try
        {
            var target = picked.HasValue ? picked.Value : SlotMachineSystem.ResolveCategory(cats);
            int drawsBefore = SlotMachineSystem.DrawIndex;
            // 【2026-11-10】玩家点的是定向按钮 → 传 isTargetedPick，免费额度模式才会记「本方向已抽 1 次」；
            // 付费模式 CoInstantPick 内判据为 false，行为零变化。
            // 【2026-12-13 主人拍板】掉落演出改为 CoInstantPick 内统一处理，这里不再传开关。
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
            // 【2026-12-15】与 BeginLiveDraw 成对：出货结束（装备已装上 / 失败退场）才把「开始战斗」弹回来
            BattleEntryDraftPanel.EndLiveDraw();
        }
    }

    /// <summary>
    /// 正式关/金币本/竞技场/支线岛进关阶段：面板按展开态常驻（无动画），但不再显示「开始战斗」按钮。
    /// 进关演出（章节卡 / 战前剧情 / Boss 三选一）结束后由 BattleStartSequenceCoroutine 自动调
    /// <see cref="OnLiveStartFight"/> 开打（见 Waves.cs 的 _liveStartAdvancePending 分支）。
    /// <c>_preBattleStoryPlaying</c> 保持 true 压住硬刷兜底，直到自动开打时 DoStartFight 解除。
    /// 【2026-12-20】去掉「开始战斗」按钮、进关直接开打。
    /// </summary>
    void EnterLiveStartPhase()
    {
        // 传 null = BeginLive 隐藏「继续/开始战斗」按钮（Flow.cs:315）；开打改由 Waves.cs 进关演出后自动触发。
        BattleEntryDraftPanel.EnterLiveStart(null);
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
    /// 【2026-12-13 主人拍板】抽中装备后「飞进装备栏」的终点 = 对应部位快捷槽的世界坐标。
    /// <para>装备栏是 <c>ScreenSpaceCamera</c> 的 UI，槽位 <c>RectTransform.position</c> 本身就是世界坐标
    /// （相机前方 <c>UI_PLANE_DISTANCE</c> 处），无需手算投影；掉落 sprite 直接飞到该点、命中槽位。</para>
    /// <para>部位匹配：按 <see cref="EquipSlotType"/> 找同类型的 <see cref="EquipQuickSlotUI"/>；
    /// 找不到（该部位槽未开 / UI 未就绪）返回 null → 演出回落「飞向英雄胸口」旧行为，不阻断抽奖。</para>
    /// </summary>
    Vector3? ResolveEquipSlotWorld(EquipSlotType slot)
    {
        var ui = BattleUI.Instance;
        if (ui == null || ui.equipQuickSlots == null) return null;
        for (int i = 0; i < ui.equipQuickSlots.Count; i++)
        {
            var s = ui.equipQuickSlots[i];
            if (s == null || s.root == null) continue;
            if (s.slotType != slot) continue;
            return s.root.transform.position;
        }
        return null;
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
    // 【2026-12-13 主人拍板】原 showGroundDrop 开关已删：只要是抽奖出装备（引导 / 正式战斗一律），
    // 都走「掉落 → 停稳 → 飞进装备栏」（见 EquipGroundDropFx），不再分叉。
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
                // 引导定序窗口内不出（主人拍板引导四拍必须是 装备→装备→技能→装备）；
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
            // 【2026-12-13 主人拍板】抽奖装备统一「从天上掉到地图 → 停稳 → 飞进装备栏」，
            // 引导局与正式战斗同一条路径。顺序：先起掉落演出（停稳后挂起）→ 停稳再弹替换窗
            // → 玩家确认后放行飞进槽位（留着旧的则原地收回）。不再有 showGroundDrop 分叉。
            // 演出入口/失败（无图标）返回 null 时不阻塞，直接走替换窗。
            Vector3? slotTarget = ResolveEquipSlotWorld(card.Equip.slotType);
            var fx = EquipGroundDropFx.SpawnForDraftReward(card.Equip, slotTarget, gateBeforeAbsorb: true);

            // 【2026-12-13】等落地停稳再弹窗（主人口径「掉了1-2秒后再出现替换弹窗」）。
            // 演出失败(无图标) 或 实例被提前回收 → 不等待，直接进弹窗。守卫 5 秒防卡死。
            if (fx != null)
            {
                float waitGuard = 0f;
                while (!fx.Rested && waitGuard < 5f && !_runClosed)
                {
                    waitGuard += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            // 装备要走「要不要替换」的确认弹窗（2026-10-05 主人拍板），是异步的
            ok = false;
            msg = null;
            yield return dir.CoApplyEquipCard(card, (o, m) => { ok = o; msg = m; });

            // 【2026-12-13】窗关后放行演出：生效 → 飞进槽位；玩家留着旧的 / 失败 → 原地收回。
            // （局已收尾时也收回，避免残影；实例回收后设标志无副作用，字段复位见 Recycle。）
            if (fx != null)
            {
                if (ok && !_runClosed) fx.ReleaseAbsorb(slotTarget);
                else fx.Dismiss();

                // 【2026-12-15 主人拍板「等装上装备后再弹出开始战斗按钮」】等飞进装备栏 / 原地收回演完
                // 再返回，LiveMode 的 EndLiveDraw 才把「开始战斗」弹回来。守卫 2 秒防演出被回收卡死。
                float fxDoneGuard = 0f;
                while (fx != null && !fx.Finished && fxDoneGuard < 2f && !_runClosed)
                {
                    fxDoneGuard += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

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
        // 【2026-11-30】预置事件抽奖漏斗（后台零登记）：只统计生效抽，bonus 抽照常计入
        GameAnalytics.ReportPresetGacha(isTargetedPick ? 1 : 0, (int)card.Rarity, card.Id);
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
        // 【2026-11-30 主人「抽中的装备要一行写装备名、第二行写已自动装备」】装备卡不再加【装备】前缀，
        // 否则第一行变成「【装备】名字」，两行文案挤在同一行语义里；其余类别维持原前缀。
        _lastDrawRewardMsg = card.Kind == DraftCardKind.Equip
            ? got
            : $"【{SlotMachineSystem.CategoryName(cat)}】{got}";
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
        // 【2026-12-16 P2】第 4 行属性来源：只有「装备且战力真涨了」才填，
        // 直接复用 DraftPool.FormatEquipDesc（替换确认弹窗同一份真源），不另写一份属性文案。
        string detail = null;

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
            // 【2026-12-16 P2】战力真涨了才在卡面第 4 行写清「强在哪」；留旧件时不写，免得和 note 打架。
            // 逐条文本仍取自 FormatEquipDescLines 这唯一真源，只取前两条属性、丢掉部位/强化/被动，
            // 免得 460×156 的卡面第 4 行折行压到第 3 行。
            else
            {
                var lines = DraftPool.FormatEquipDescLines(card.Equip);
                var parts = new List<string>();
                for (int i = 1; i < lines.Count && parts.Count < 2; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line) || line == "无附加属性") continue;
                    if (line.StartsWith("【被动】") || line.StartsWith("+")) continue;
                    parts.Add(line);
                }
                if (parts.Count > 0) detail = string.Join("　", parts.ToArray());
            }
        }
        else if (cat == DraftCategory.Skill)
        {
            icon = BattleUI.LoadRunSkillIcon(card.Id);
            // 槽位参照系（2026-10-13 #2）：槽没满 → 「获得技能 n/3」（2026-12-24 起携带槽 3 个，槽 0 是职业技能）；
            // 槽满走「技能升星」分支，不显示 3/3
            kind = card.Kind == DraftCardKind.SkillUp || RunLoadout.IsSkillFull
                 ? "技能升星"
                 : $"获得技能 {RunLoadout.SkillIds().Count}/{RunLoadout.MaxCarriedSkillSlots}";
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
                               title, kind, tint, icon, tier, powerDelta, rarityLabel, note, onCardFinished, detail);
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
        // 【2026-12-16 主人拍板「局内取消抽奖；引导特殊处理 掉落」】抽奖总开关关闭时：
        // 引导局三拍（TutorialDirector 调）走 CoTutorialDropBeat：第一拍等「打第 2 个怪当场掉落」的掉落链收尾
        // （不重复掉），第二、三拍照旧各掉一件；其余模式不该走到这里，直接退场。
        if (!SlotMachineDefs.RUN_DRAFT_ENABLED)
        {
            if (IsTutorialRun)
                yield return CoTutorialDropBeat();
            yield break;
        }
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
                // 【2026-12-13 主人拍板「玩家抽不抽都不要影响引导抽出来的技能」】choice==0 = 玩家
                // 300 秒什么都没点（守卫超时出口）：原来这一拍被**静默跳过**、定序不走格，整拍会错位
                //（下一拍出上一拍的类别，最后一件装备丢掉）。引导局一律替他补抽，保证定序不论玩家抽不抽都严丝合缝。
                // 【2026-12-13 二次拍板】引导局抽奖只出装备（技能默认出战自带），定序三拍全装备，本条逻辑不变。
                if ((choice == 2 || choice == 0) && OneDrawPerBeat)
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
                            // 2026-12-13 排版优化：奖励名与操作提示拆成两行，装备名独占上行不再和
                            // 「点继续」挤在同一行；两行仍是同一条引导文案，不改发奖 / 锁抽链路。
                            !string.IsNullOrEmpty(guideText) ? $"{RewardTip()}\n点「继续」继续战斗。" : null,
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
            // 【2026-12-13 主人拍板「引导局抽奖按钮全程显示」】引导局本拍结束后按钮留在画面上
            //（保持展开、四按钮置灰、「继续」收回），不再整组收起；其余玩法照旧一次全收。
            if (IsTutorialRun) BattleEntryDraftPanel.KeepVisibleGrayed();
            else BattleEntryDraftPanel.Hide();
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
    #endregion
}
