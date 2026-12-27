using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 怪物小队战术 AI（2026-12-25「AI 进化」）—— 把参考视频的 10 招落到本作横版车道战斗：
///   01 分离排斥：外围怪按 X/Y 邻域互相推开，站成扇形不叠肉球（Monster.Tactics.RunSquadHover）
///   02 攻击令牌：原为「同一时刻只放 2 只近战 + 2 只远程贴身输出，其余外围徘徊」；
///      2026-12-27 晚主人「不要只剩1-2个也在那来回晃，可以上前打然后分散点也行」→ 令牌不再限制出手（CanEngage 恒放行），
///      全员上前打；近战按槽位在出手车道闸内散开、远程按槽位分车道（令牌名单仅留喊话/选人用）
///   03 装瞎延迟：近战普攻不再贴脸秒结算，先冒头顶预警再落刀（Monster.Tactics.TickBasicAttackWindup）
///   04 职责站位：近战令牌怪顶正面并道，远程/无令牌怪保持站距、被推离目标正后方走侧翼
///   05 战术喊话：绕侧翼 / 残血催促 / 同伴阵亡 / 外围让位 / 重刀 / 放水，纯演出不改行为
///   06 快慢刀：每第 3 刀为重刀（长前摇 + 红光「!!」+ 高伤害），快刀短前摇；读招走位可让重刀落空
///   07 情绪反应：同伴阵亡 → 附近小怪惊慌后撤；自身残血 → 后撤一次（带冷却）
///   08 暗中放水：主角残血时本场第一次普攻故意打偏（不结算伤害），只一次
///   09 记忆盲区：本作无墙体/遮挡；远程弹已锁「发射瞬间落点」、走位可躲（PROJECTILE_IMPACT_MISS_DIST），口径已有
///   10 Boss 二阶段：已有（75% 阶段切换红圈 + 40% 狂暴），本次不动
///
/// 作用范围：只影响「正式战斗里的普通怪物」；引导局（IsTutorialRun）、精英、Boss 全部走原逻辑。
/// 协调器为静态类，每关由 BattleManager 进关统一调 ResetForBattle() 重置（普通/精英/Boss/竞技场全覆盖）；
/// 主角状态（放水武装/喊话）由 BattleManager.Update 每帧调 TickHeroState()，不依赖场上有普通怪；
/// 总开关 GameConfig.MONSTER_SQUAD_AI_ENABLED，数值全部在 GameConfig.MONSTER_SQUAD_*。
/// </summary>
public static class MonsterSquadAI
{
    /// <summary>场次代号：每次 ResetForBattle +1，怪物用 TacticsGen 懒判自己是否换场次（防池化复用串状态）。</summary>
    public static int Generation { get; private set; }

    static float _lastTickTime = -999f;
    const float TickInterval = 0.12f;

    // 令牌持有者（只记普通怪；精英/Boss 免令牌）
    static readonly List<Monster> _meleeHolders = new List<Monster>(4);
    static readonly List<Monster> _rangedHolders = new List<Monster>(4);
    static readonly List<Monster> _candidates = new List<Monster>(16);

    // 08 暗中放水
    static float _mercyArmedAt;
    static bool _mercyUsed;
    const float MercyArmWindowSec = 8f;
    const float MercyLineGapSec = 2f;

    // 05 战术喊话：全局冷却 + 每类一次
    static float _nextCalloutTime;
    static bool _saidHeroLow;
    static bool _saidFlank;
    static bool _saidWait;

    /// <summary>每场战斗开始（铺波时）重置：清令牌、清喊话去重、清放水状态。</summary>
    public static void ResetForBattle()
    {
        for (int i = 0; i < _meleeHolders.Count; i++)
            if (_meleeHolders[i] != null) _meleeHolders[i].SquadSetToken(false);
        for (int i = 0; i < _rangedHolders.Count; i++)
            if (_rangedHolders[i] != null) _rangedHolders[i].SquadSetToken(false);
        _meleeHolders.Clear();
        _rangedHolders.Clear();
        _candidates.Clear();
        Generation++;
        _lastTickTime = -999f;
        _nextCalloutTime = 0f;
        _mercyArmedAt = 0f;
        _mercyUsed = false;
        _saidHeroLow = false;
        _saidFlank = false;
        _saidWait = false;
    }

    /// <summary>总开关 + 正式战斗（非引导）才生效。引导局整条小队 AI 不介入。</summary>
    public static bool IsSquadBattle()
    {
        if (!GameConfig.MONSTER_SQUAD_AI_ENABLED) return false;
        var bm = BattleManager.Instance;
        return bm != null && bm.isInBattle && !bm.IsTutorialRun;
    }

    /// <summary>【2026-12-27 晚】场上存活普通怪数量（不含精英/Boss/入场中/已死）。
    /// 给「情绪后撤/惊慌」做末段闸门：只剩 1~2 只时不再后撤再回来，避免主人说的「只剩1-2个也在那来回晃」。</summary>
    public static int CountAliveOrdinaryMonsters()
    {
        var bm = BattleManager.Instance;
        if (bm == null || bm.monsters == null) return 0;
        int n = 0;
        for (int i = 0; i < bm.monsters.Count; i++)
        {
            if (bm.monsters[i] is Monster m && !m.isDead && m.gameObject.activeInHierarchy && !m.IsEnteringMap
                && !m.IsBossUnit && !m.IsEliteWave)
                n++;
        }
        return n;
    }

    /// <summary>该怪此刻是否允许贴身交战。精英/Boss/非正式战斗恒 true。
    /// 【2026-12-27 晚】主人「不要来回晃……可以上前打然后分散点也行，但是不要只剩1-2个也在那来回晃」：
    /// 不再用令牌把普通怪挡在外围待命 —— 恒放行，全员上前打（令牌列表仅保留给喊话/惊慌选人用）；
    /// 近战按槽位在出手车道闸内散开（Monster.Tactics.AdjustSquadMeleeLane），远程沿用 AdjustSquadRangedLane。</summary>
    public static bool CanEngage(Monster m)
    {
        if (m == null) return true;
        if (!GameConfig.MONSTER_SQUAD_AI_ENABLED) return true;
        if (m.IsBossUnit || m.IsEliteWave) return true;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun) return true;
        EnsureTick();
        return true;
    }

    /// <summary>
    /// 【2026-12-25】04 还手：我方普攻命中正在外围待命的普通怪 → 给它一个短时还手窗口（SquadRevengeActive）。
    /// 窗口内 CanEngage 放行（正常走位/读条/出刀，不吃额外令牌位），窗口结束自动退回外围 hover。
    /// 只认我方普攻（由 UnitBase.ResolveBasicAttackHit 调）；已有令牌/正在后撤/引导局不处理。
    /// </summary>
    public static void NotifyBasicAttackHitOnMonster(UnitBase victim, UnitBase attacker)
    {
        if (!GameConfig.MONSTER_SQUAD_AI_ENABLED) return;
        if (attacker == null || !attacker.isAlly) return;
        if (!(victim is Monster m) || m.isDead) return;
        if (m.IsBossUnit || m.IsEliteWave) return;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun) return;
        m.EnsureTacticsGen();
        if (m.SquadHasToken || m.SquadRevengeActive || m.IsRetreating) return;
        m.SquadGrantRevenge(GameConfig.MONSTER_SQUAD_REVENGE_SEC);
    }

    /// <summary>节流协调：补发/回收令牌（主角状态改由 TickHeroState 每帧轮询，不再挂在这里）。</summary>
    public static void EnsureTick()
    {
        if (Time.time - _lastTickTime < TickInterval) return;
        _lastTickTime = Time.time;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun) return;
        if (!bm.UnitsCanAct) return;   // 抽卡 / 剧情冻场期间令牌保持不变
        UpdateTokens(bm, false, _meleeHolders, GameConfig.MONSTER_SQUAD_MELEE_TOKENS);
        UpdateTokens(bm, true, _rangedHolders, GameConfig.MONSTER_SQUAD_RANGED_TOKENS);
    }

    /// <summary>
    /// 【2026-12-25】主角状态轮询（08 放水武装 / 05 残血催攻、绕侧翼喊话）：每帧由 BattleManager.Update 调。
    /// 不依赖「场上有普通怪走到 CanEngage」——纯 Boss/精英波、普通怪全在攻击锁/前摇/后撤时也照常生效。
    /// </summary>
    public static void TickHeroState()
    {
        if (!GameConfig.MONSTER_SQUAD_AI_ENABLED) return;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun || !bm.UnitsCanAct) return;
        UpdateHeroState(bm);
    }

    static void UpdateTokens(BattleManager bm, bool ranged, List<Monster> holders, int cap)
    {
        for (int i = holders.Count - 1; i >= 0; i--)
        {
            var h = holders[i];
            if (IsValidHolder(h, ranged)) continue;
            if (h != null) h.SquadSetToken(false);
            holders.RemoveAt(i);
        }
        if (cap <= 0 || holders.Count >= cap) return;

        _candidates.Clear();
        var list = bm.monsters;
        if (list == null) return;
        for (int i = 0; i < list.Count; i++)
        {
            if (!(list[i] is Monster m)) continue;
            if (m.isDead || !m.gameObject.activeInHierarchy || m.IsEnteringMap) continue;
            if (m.IsBossUnit || m.IsEliteWave) continue;
            if (m.IsRangedStyle != ranged) continue;
            if (m.SquadHasToken) continue;
            m.EnsureTacticsGen();
            if (m.IsRetreating) continue;
            _candidates.Add(m);
        }
        if (_candidates.Count == 0) return;

        // 按「离目标（或主角）的距离」升序，小表插入排序（零分配）
        for (int a = 1; a < _candidates.Count; a++)
        {
            var key = _candidates[a];
            float kd = CandidateKey(key);
            int b = a - 1;
            while (b >= 0 && CandidateKey(_candidates[b]) > kd)
            {
                _candidates[b + 1] = _candidates[b];
                b--;
            }
            _candidates[b + 1] = key;
        }
        for (int i = 0; i < _candidates.Count && holders.Count < cap; i++)
        {
            var m = _candidates[i];
            m.SquadSetToken(true);
            holders.Add(m);
        }
    }

    static float CandidateKey(Monster m)
    {
        var t = m.CurrentTarget;
        if (t != null && !t.isDead) return UnitBase.GetCombatDist(m, t);
        var hero = Hero.Instance;
        return hero != null && !hero.isDead ? UnitBase.GetCombatDist(m, hero) : 0f;
    }

    static bool IsValidHolder(Monster h, bool ranged)
    {
        if (h == null || h.isDead || !h.gameObject.activeInHierarchy) return false;
        // 【2026-12-25】名单里但没有令牌（静默退场/池化复用残留）→ 立刻清掉，别占着令牌位不出手
        if (!h.SquadHasToken) return false;
        if (h.TacticsGen != Generation) return false;
        if (h.IsEnteringMap || h.IsRetreating) return false;
        if (h.IsRangedStyle != ranged) return false;
        var t = h.CurrentTarget;
        if (t == null || t.isDead) return false;
        if (UnitBase.GetCombatDist(h, t) > 6f) return false;   // 被击飞/目标瞬移过远：令牌让给近处的
        return true;
    }

    static void UpdateHeroState(BattleManager bm)
    {
        var hero = bm.hero != null ? bm.hero : Hero.Instance;
        if (hero == null || hero.isDead || hero.attr == null) return;
        float maxHp = hero.attr.GetAttr(AttrType.MaxHp);
        if (maxHp <= 0f) return;
        float ratio = hero.currentHp / maxHp;

        // 08 暗中放水：主角残血 → 武装「打偏」。本场只放一次：
        // 只要主角仍 ≤12% 就持续武装（每帧刷新时间戳，8s 过期只兜底陈旧武装）；回血超滞回线解除武装。
        if (!_mercyUsed)
        {
            if (ratio <= GameConfig.MONSTER_SQUAD_MERCY_HP_RATIO)
                _mercyArmedAt = Time.time;
            else if (ratio > GameConfig.MONSTER_SQUAD_MERCY_HP_RATIO + 0.05f)
                _mercyArmedAt = 0f;
        }

        // 05 喊话：主角残血催攻（每场一次）
        if (!_saidHeroLow && ratio <= 0.30f)
        {
            var speaker = PickSpeaker(bm, false);
            if (speaker != null && TryCallout(speaker, "他快没血了，上啊！", GameConfig.MONSTER_SQUAD_CALLOUT_GAP))
                _saidHeroLow = true;
        }
        // 05 喊话：远程拿到令牌绕侧翼（每场一次）
        if (!_saidFlank)
        {
            Monster flank = null;
            for (int i = 0; i < _rangedHolders.Count; i++)
            {
                var h = _rangedHolders[i];
                if (h != null && !h.isDead) { flank = h; break; }
            }
            if (flank != null && TryCallout(flank, "绕他侧翼！", GameConfig.MONSTER_SQUAD_CALLOUT_GAP))
                _saidFlank = true;
        }
    }

    static UnitBase PickSpeaker(BattleManager bm, bool ranged)
    {
        var holders = ranged ? _rangedHolders : _meleeHolders;
        for (int i = 0; i < holders.Count; i++)
        {
            var h = holders[i];
            if (h != null && !h.isDead && h.gameObject.activeInHierarchy) return h;
        }
        var list = bm.monsters;
        if (list == null) return null;
        for (int i = 0; i < list.Count; i++)
        {
            if (!(list[i] is Monster m) || m.isDead || !m.gameObject.activeInHierarchy) continue;
            if (m.IsBossUnit || m.IsEliteWave || m.IsEnteringMap) continue;
            return m;
        }
        return null;
    }

    // ===== 08 暗中放水 =====

    /// <summary>
    /// 主角残血后的本场第一次敌方怪物普攻命中判定：返回 true = 故意打偏（调用方不结算伤害，只飘闪避字）。
    /// 只放一次，只对 Hero 生效；只认怪物（Monster，含精英/Boss），强盗/竞技场/考官等敌方佣兵不触发不消耗；
    /// 引导局/非正式战斗不生效。
    /// </summary>
    public static bool TryConsumeMercyMiss(UnitBase attacker, UnitBase victim)
    {
        if (!GameConfig.MONSTER_SQUAD_AI_ENABLED) return false;
        if (_mercyUsed || _mercyArmedAt <= 0f) return false;
        if (attacker == null || attacker.isAlly) return false;
        // 【2026-12-25】只认怪物普攻：强盗/竞技场/考官等敌方佣兵（Mercenary，isAlly=false）不触发、不消耗放水
        if (!(attacker is Monster)) return false;
        if (!(victim is Hero)) return false;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun) return false;
        if (Time.time - _mercyArmedAt > MercyArmWindowSec)
        {
            _mercyArmedAt = 0f;
            return false;
        }
        _mercyUsed = true;
        _mercyArmedAt = 0f;
        return true;
    }

    /// <summary>放水触发后：攻击者吐槽一句（纯演出）。</summary>
    public static void NotifyMercyMiss(UnitBase attacker)
    {
        if (attacker is Monster m && !m.IsBossUnit && !m.IsEliteWave)
            TryCallout(attacker, "咦，打偏了？", MercyLineGapSec);
    }

    // ===== 07 情绪反应 =====

    /// <summary>
    /// 由 Monster.Die 调。
    /// 【2026-12-26 主人拍板「都是普通怪怎么还说大哥倒了」】
    /// 普通怪阵亡：只让附近普通怪惊慌后撤一小步（07 情绪反应），不喊「大哥倒了」；
    /// 精英 / Boss 阵亡：由场上任一可见普通怪喊「大哥倒了！退后！」（不必局限在波及半径内）。
    /// </summary>
    public static void NotifyMonsterDied(Monster dead)
    {
        if (!GameConfig.MONSTER_SQUAD_AI_ENABLED) return;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun) return;
        if (dead == null) return;
        var list = bm.monsters;
        if (list == null) return;

        // 「大哥」= 精英 / Boss，普通小怪不再是「大哥」
        if (dead.IsBossUnit || dead.IsEliteWave)
        {
            var bossSpeaker = PickSpeaker(bm, false);
            if (bossSpeaker != null)
                TryCallout(bossSpeaker, "大哥倒了！退后！", GameConfig.MONSTER_SQUAD_CALLOUT_GAP);
            return;
        }

        // 【2026-12-27 晚】只剩 ≤2 只普通怪时不再惊慌后撤：避免末段最后 1~2 只来回晃（主人「看着挺傻」）。
        if (CountAliveOrdinaryMonsters() <= 2) return;

        // 【2026-12-27 主人「往后都往后」】惊慌不再半径内整片同帧一起后退：
        // 只挑离阵亡最近的最多 MONSTER_SQUAD_PANIC_MAX 只「非令牌」外围怪（前排令牌怪继续打），
        // 第二只后退时长按 0.65 缩短，阵仗上只看到后排零星吓退一步。
        float radius = GameConfig.MONSTER_SQUAD_PANIC_RADIUS;
        float deadX = UnitBase.GetCombatX(dead);
        float deadY = UnitBase.GetCombatY(dead);
        Monster p0 = null, p1 = null;
        float d0 = float.MaxValue, d1 = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            if (!(list[i] is Monster m) || m == dead || m.isDead) continue;
            if (m.IsBossUnit || m.IsEliteWave || m.IsEnteringMap) continue;
            m.EnsureTacticsGen();
            // 【2026-12-27 晚】不再跳过令牌持有者（CanEngage 恒放行后全员都有令牌）：惊慌照旧只挑最近 1~2 只。
            if (m.IsRetreating) continue;
            float dx = Mathf.Abs(UnitBase.GetCombatX(m) - deadX);
            float dy = Mathf.Abs(UnitBase.GetCombatY(m) - deadY);
            if (dx > radius || dy > 1.2f) continue;
            float d = dx + dy;
            if (d < d0) { d1 = d0; p1 = p0; d0 = d; p0 = m; }
            else if (d < d1) { d1 = d; p1 = m; }
        }
        if (p0 != null) p0.SquadBeginPanic(GameConfig.MONSTER_SQUAD_PANIC_SEC);
        if (GameConfig.MONSTER_SQUAD_PANIC_MAX >= 2 && p1 != null)
            p1.SquadBeginPanic(GameConfig.MONSTER_SQUAD_PANIC_SEC * 0.65f);
    }

    // ===== 05 战术喊话 =====

    /// <summary>外围待命怪喊一句「先让你上！」（每场一次）。返回 true = 本次已成功播出。</summary>
    public static bool TrySayWait(Monster m)
    {
        if (_saidWait) return false;
        if (!TryCallout(m, "先让你上！", GameConfig.MONSTER_SQUAD_CALLOUT_GAP)) return false;
        _saidWait = true;
        return true;
    }

    /// <summary>「先让你上！」本场是否已经喊过（供外围怪判断不必再试）。</summary>
    public static bool WaitSaid => _saidWait;

    /// <summary>
    /// 统一喊话出口：正式战斗 + 非引导 + 非裂隙 + 非冻场 + 气泡空闲 + 全局冷却。
    /// 与剧情/佣兵/词缀吐槽共用 BattleHeadTalkUI，正在显示时一律不抢（返回 false，调用方保留「未说」可下次再试）。
    /// </summary>
    public static bool TryCallout(UnitBase speaker, string line, float minGap)
    {
        if (!GameConfig.MONSTER_SQUAD_CALLOUT_ENABLED) return false;
        if (string.IsNullOrEmpty(line)) return false;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || bm.IsTutorialRun || bm.IsEndlessRift || !bm.UnitsCanAct) return false;
        if (speaker == null || speaker.isDead || !speaker.gameObject.activeInHierarchy) return false;
        // 【2026-12-26 主人「对话框有时从左边出现却没看到怪」】屏外怪不喊话：
        // 否则气泡被出画闸藏掉、却白占 5s 全局冷却，屏内想喊的怪反而喊不出；margin 0 与气泡 ±0.02 口径对齐。
        if (!GameConfig.IsInCombatViewport(speaker, 0f)) return false;
        if (Time.unscaledTime < _nextCalloutTime) return false;
        if (BattleHeadTalkUI.Instance != null && BattleHeadTalkUI.Instance.IsShowing) return false;
        if (EquipReplaceConfirmUI.IsOpen) return false;
        _nextCalloutTime = Time.unscaledTime + Mathf.Max(1f, minGap);
        BattleHeadTalkUI.Ensure().PlayLine(speaker, line, 1.5f);
        return true;
    }
}
