using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 怪物单位 partial —— 2026-10-17 由 Monster.cs 纯位移拆出（无逻辑改动）
// 职责：Boss 二阶段切换、狂暴（Enrage）
public partial class Monster
{
    bool _bossPhase2Started;
    bool _bossPhaseShiftBusy;
    bool _enraged;
    Vector3 _enrageBaseScale;       // 【2026-11-24】狂暴体型放大前的原始 MoveRoot 缩放
    bool _enrageScaleApplied;       // 是否已施加狂暴放大（恢复判空用）
    bool _enrageTintApplied;        // 【2026-12-18】是否已施加狂暴染红（回池恢复判空用）

    public int GetBossPhase()
    {
        if (!_isBossUnit || attr == null) return 0;
        float maxHp = attr.GetAttr(AttrType.MaxHp);
        if (maxHp < 1f) return 1;
        return (currentHp / maxHp) <= GameConfig.BOSS_PHASE2_HP_RATIO ? 2 : 1;
    }

    void TryBeginBossPhase2()
    {
        if (!_isBossUnit || _bossPhase2Started || isDead) return;
        if (GetBossPhase() < 2) return;
        // 【2026-10-20 修复「Boss 打到一半僵直」】旧版先置 _bossPhase2Started 再判断能不能起手：
        // 血量跨过 70% 那一刻若正在放技能预警（_skillTelegraphing=true），标志已被置 true
        // 但协程没启动 → 二阶段切换永久丢失。改为：本轮起不了手就不置位，
        // 由 Monster.Update 每帧重查（与 TryBeginEnrage 同口径），预警结束的下一帧补起手。
        // 【2026-11-16】只拦「地上已经铺着攒槽红圈」的攒槽（近战 Boss）：这时插狂暴砸地会两套圈叠在一起。
        // 远程 Boss / 没技能的 Boss 不建圈（_hpChargeDisc 恒 null），阶段切换逐字不变，不会被攒槽拖住。
        // 【2026-11-28】石灵冲撞攒槽/冲刺中与二阶段红圈互斥，避免两套预警叠在地上。
        if (_skillTelegraphing || _bossPhaseShiftBusy || _hpChargeDisc != null || _chargeLaneFill != null || _bossCharging) return;
        _bossPhase2Started = true;
        StartCoroutine(CoBossPhaseShift());
    }

    IEnumerator CoBossPhaseShift()
    {
        _bossPhaseShiftBusy = true;
        _skillBusySince = Time.time;
        GameObject disc = null;
        GameObject progressDisc = null;
        Vector3 baseScale = Vector3.one;
        try
        {
            if (rb != null) rb.velocity = Vector2.zero;
            UIManager.Instance?.ShowToast("Boss 进入狂暴阶段！");
            // 【2026-12-30】二阶段切换轻演出：橙红闪 + 轻震 + 极短顿帧（走 combat_tuning THREAT_PHASE_*，纯视觉）
            BattleThreatJuice.OnBossPhaseShift();
            Vector3 center = new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
            // 【2026-11-18 主人拍板】半径口径与正式释放一致；二阶段切换圈用深血红
            baseScale = CreateTelegraphPair(center, ResolveSkillRadius(SkillRegistry.Instance?.GetActiveSkill(_skillId)),
                out disc, out progressDisc, GameConfig.TELEGRAPH_ENRAGED_COLOR);
            float t = 0f;
            float frozenReal = 0f;   // 【2026-10-20 保险】连续冻场真实时间累计
            // 冻场感知与技能预警同口径（2026-10-16）：UnitsCanAct=false 期间不倒数，
            // 红圈原地等，解冻才继续 —— 也修掉「对白冻场中照样倒数、到点隔着对白砸人」。
            while (t < GameConfig.TELEGRAPH_BOSS_SEC
                   || (BattleManager.Instance != null && !BattleManager.Instance.UnitsCanAct))
            {
                if (isDead || this == null) yield break;   // 收尾统一走 finally
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    // 【2026-11-09】深色进度圈：从 0 放大到满范围，用时＝预警时长
                    if (progressDisc != null)
                    {
                        float grow = Mathf.Clamp01(t / GameConfig.TELEGRAPH_BOSS_SEC);
                        progressDisc.transform.localScale = new Vector3(baseScale.x * grow, baseScale.y * grow, 1f);
                    }
                    frozenReal = 0f;
                }
                else
                {
                    // 【保险】冻场超上限：放弃本次阶段切换（走 finally 清标志+销毁红圈），不砸地
                    frozenReal += Time.unscaledDeltaTime;
                    if (frozenReal >= SkillFrozenBailoutSec)
                    {
                        Debug.LogWarning($"[Monster.Boss] 阶段切换冻场超 {SkillFrozenBailoutSec}s，保险中断（放弃本次砸地）");
                        yield break;
                    }
                }
                yield return null;
            }
            if (disc != null) { Destroy(disc); disc = null; }
            if (progressDisc != null) { Destroy(progressDisc); progressDisc = null; }
            // 【2026-10-19 圆心锁定】伤害圆心 = 红圈位置（预警开始时锁定），不取砸下瞬间 Boss 当前位置
            if (!isDead)
                ApplySkillDamage(GetMainAttackStat() * 0.85f,
                    ResolveSkillRadius(SkillRegistry.Instance?.GetActiveSkill(_skillId)), null, center);
        }
        finally
        {
            // 【2026-10-20 保险】协程任何路径退出（冻场中被杀/被停协程/正常收尾）都清标志+销毁红圈，
            // 绝不让 _bossPhaseShiftBusy 卡死成永久站桩（参照 2026-10-17 波次闸门 try/finally 教训）
            if (disc != null) Destroy(disc);
            if (progressDisc != null) Destroy(progressDisc);
            _bossPhaseShiftBusy = false;
            if (!_skillTelegraphing && !_leaping && !_teleporting && !_bossPhaseShiftBusy)
                _skillBusySince = 0f;
        }
    }

    /// <summary>?????????????????????????/summary>
    // ===== Boss 狂暴机制：总开关控制；只改攻击间隔（2026-11-18 去掉章节门槛）=====
    /// <summary>
    /// 运行期标志，不持久化。条件满足即进入狂暴一次：
    /// 是 Boss、未死、总开关开、当前/最大血量≤阈值。
    /// 恢复存档后本标志随怪物重建而重置，下一帧 Update 会按当前血量重新判定。
    /// </summary>
    void TryBeginEnrage()
    {
        if (!_isBossUnit || _enraged || isDead) return;
        if (!GameConfig.BOSS_ENRAGE_ENABLED) return;
        // 【2026-11-18 主人拍板】去掉章节门槛：前 4 章 Boss 二阶段同样 ×1.3
        float maxHp = attr != null ? attr.GetAttr(AttrType.MaxHp) : 0f;
        if (maxHp < 1f) return;
        if (currentHp / maxHp > GameConfig.BOSS_ENRAGE_HP_RATIO) return;
        _enraged = true;
        // 【2026-11-24 主人拍板】狂暴体型放大1.3倍：纯视觉，只改 MoveRoot
        // （血条 _hpBarRoot 挂在根 transform 下、不在 MoveRoot 下，所以不会被放大；朝向翻转改的是 _visualRoot，也不冲突）
        if (MoveRoot != null && !_enrageScaleApplied)
        {
            _enrageBaseScale = MoveRoot.localScale;
            MoveRoot.localScale = _enrageBaseScale * 1.3f;
            _enrageScaleApplied = true;
        }
        // 【2026-12-18 主人拍板「狂暴后变红变大」】变大沿用上面 1.3 倍；变红走词缀染色同款通道（见 ApplyEnrageTint）
        ApplyEnrageTint();
        UIManager.Instance?.ShowToast("Boss 进入狂暴！");
        // 视觉反馈：直接复用现有「受击」特效（PlayVictimHit），不新造特效系统
        if (BattleVFXSystem.Instance != null)
            BattleVFXSystem.Instance.PlayVictimHit(GetHitPosition(), false, GetVfxFacingDir());
        // 【2026-12-18】狂暴瞬间氛围全套：全屏红闪 + 强震屏 + 极短顿帧（THREAT_FX_ENABLED=0 可整体关）
        BattleThreatJuice.OnBossEnraged();
    }

    /// <summary>
    /// 【2026-12-18 主人拍板「狂暴后变红变大」】狂暴后本体持续染红（变大 2026-11-24 已有）。
    /// 走 <see cref="Monster.ApplyAffixTint"/> 同款基准色机制：同步 unitAnim 的闪白还原色，
    /// 否则第一次受击闪白结束就把红色洗回白（机制详见 Monster.cs ApplyAffixTint 注释）。
    /// 回池统一在 ResetForReuse 回白色，不在这里记原色 —— 回池语义是全清，下一只 Init 会重挂词缀染色。
    /// </summary>
    void ApplyEnrageTint()
    {
        if (sr == null || _enrageTintApplied) return;
        float mix = Mathf.Clamp01(CombatTuningTable.Get("THREAT_ENRAGE_TINT_MIX", 0.72f));
        // 目标深红：高红、压低绿蓝；按 mix 与当前色混合，保留精灵明暗层次而不是糊成纯红块
        Color target = new Color(1f, 0.10f, 0.06f, 1f);
        Color c = Color.Lerp(sr.color, target, mix);
        sr.color = c;
        if (unitAnim != null) unitAnim.SetProcBaseColor(c);
        _enrageTintApplied = true;
    }

    /// <summary>
    /// 【2026-11-18 主人拍板】所有 Boss 狂暴后固定 ×BOSS_ENRAGE_ATK_SPEED_MUL。
    /// 只改这一个攻速乘数出口，不动伤害/血量/攻击范围；BOSS_ENRAGE_ENABLED 保留作总安全阀。
    /// 【2026-11-25 主人拍板「狂暴 = 暴击 + 攻速，攻击不加」】判据由 GetBossPhase()&gt;=2（75%）
    /// 改为 <see cref="_enraged"/>（BOSS_ENRAGE_HP_RATIO，40%）：与「狂暴」的喊话/体型放大同一时刻生效，
    /// 75% 的二阶段只负责技能范围升级，不再偷偷加攻速。
    /// </summary>
    float HpScaledAttackSpeedMul()
    {
        if (!_isBossUnit) return 1f;
        if (!GameConfig.BOSS_ENRAGE_ENABLED) return 1f;
        return _enraged ? GameConfig.BOSS_ENRAGE_ATK_SPEED_MUL : 1f;
    }

    /// <summary>
    /// 【2026-11-25 主人拍板「狂暴 = 暴击 + 攻速，攻击不加」】狂暴后把暴击率补到
    /// <see cref="GameConfig.BOSS_ENRAGE_CRIT_RATE"/>，返回的是「差值」——接现有
    /// <c>GetLowHpCritRateBonus</c> 出口（普攻 UnitBase.Attack:200 与 Boss 技能 Monster.Skills:904 都吃）。
    /// 不写 attr：RecalcAllAttr（buff / 词缀刷新 / 阶段切换）会把绝对值冲回基础 0.05，写进差值才稳。
    /// </summary>
    protected override float GetLowHpCritRateBonus()
    {
        if (!_isBossUnit || !_enraged || attr == null) return 0f;
        return Mathf.Max(0f, GameConfig.BOSS_ENRAGE_CRIT_RATE - attr.GetAttr(AttrType.CritRate));
    }

    /// <summary>【2026-11-18】狂暴：Boss 攻速 ×BOSS_ENRAGE_ATK_SPEED_MUL（见 HpScaledAttackSpeedMul）。</summary>
    protected override float GetAttackCooldown()
    {
        float cd = base.GetAttackCooldown();
        float mul = HpScaledAttackSpeedMul();
        if (mul > 1.0001f) cd /= mul;
        return cd;
    }

    // ============================================================
    // 执照考核 Boss 机制（2026-12-20 主人拍板；2027-01-02 五档化后现存两档）
    // B 档（idx2 深潮之主 Mechanic=4 潮汐节拍）/ S 档（idx4 冰霜守望者 Mechanic=6 三阶段）
    // （原 D 档 idx2 秘境花王 Mechanic=3 限时回血已随五档化撤出考核表，StartTimedHeal 分支保留备用）
    // 入口：OnEnable 自查 BattleManager.Instance.LicenceExamIdx + LicenceDefs.Of(idx).Mechanic，
    //       按 Mechanic 值调 StartTimedHeal / StartTideRhythm / StartThreePhase。
    // 三机制各自独立字段+协程，互不引用；非考核关（idx<0）整段不启动，零开销。
    // ============================================================

    // ---- 考核入口 ----
    bool _licenceMechStarted;

    void OnEnable()
    {
        // OnEnable 先于 Init（池激活→OnEnable 同步触发，Init 在 SpawnMonster 里随后跑），
        // 故延迟一帧再自查，等 attr/config 就绪（同 TryBeginEnrage 每帧重查的兜底口径）。
        StartCoroutine(CoBootLicenceMechanic());
    }

    System.Collections.IEnumerator CoBootLicenceMechanic()
    {
        yield return null;
        if (_licenceMechStarted || isDead) yield break;
        TryStartLicenceMechanic();
    }

    void TryStartLicenceMechanic()
    {
        if (_licenceMechStarted) return;
        if (!_isBossUnit || isDead || attr == null || config == null) return;
        var bm = BattleManager.Instance;
        if (bm == null) return;
        int idx = bm.LicenceExamIdx;
        if (idx < 0) return;   // 非考核关：不启动
        int mechanic = LicenceDefs.Of(idx).Mechanic;
        if (mechanic == 3) StartTimedHeal();        // D 档 限时回血
        else if (mechanic == 4) StartTideRhythm(); // B 档 潮汐节拍
        else if (mechanic == 6) StartThreePhase(); // S 档 三阶段
        _licenceMechStarted = true;
    }

    // ---- 共用：机制数值口径（考核专用常量，不动 GameConfig 全局值） ----
    const float TimedHealDelaySec = 15f;             // D 档：Boss 战开始 15 秒后才开始回血
    const float TimedHealIntervalSec = 5f;           // D 档：每 5 秒回一次
    const float TimedHealRatio = 0.15f;              // D 档：每次回最大生命 15%
    // 【2026-12-20】藤蔓召唤相关常量/方法已随战波拆分退役：杂兵改由波1提前刷（Boss 战内不再召唤）。
    const float TideIdleSec = 2.5f;                 // B 档：6s 周期 = 2.5 蓄势 + 1.5 预警 + 砸 + 2 安全窗
    const float TideTelegraphSec = 1.5f;            // B 档：AOE 前预警秒数
    const float TideSafeWindowSec = 2f;             // B 档：波间安全输出窗
    const float TideAoeRadius = 14f;                // B 档：全屏量级半径
    const float TideAoeDamageRatio = 0.9f;          // B 档：AOE 伤害 = 主属性 ×0.9
    const float ThreePhase2HpRatio = 0.60f;         // S 档：阶段1→2 血量阈值 60%
    const float ThreePhase3HpRatio = 0.30f;         // S 档：阶段2→3 血量阈值 30%
    const float IceArmorDamageReduce = 0.9f;        // S 档：冰甲减伤（总减伤封顶 0.85 → 实际×0.15，见 StartThreePhase 注释）
    const float IceSpikesTelegraphSec = 1.5f;       // S 档：冰刺预警秒数
    const float IceSpikesCycleSec = 7f;             // S 档：冰刺阵循环周期
    const float IceSpikesRadius = 4.5f;             // S 档：冰刺阵半径（走位可躲）
    const float IceSpikesDamageRatio = 0.8f;        // S 档：冰刺伤害 = 主属性 ×0.8
    const float Phase3AoeIntervalSec = 5f;          // S 档：狂暴全屏冰冻间隔
    const float Phase3AoeRadius = 14f;              // S 档：全屏量级
    const float Phase3AoeDamageRatio = 0.85f;       // S 档：狂暴 AOE 伤害 = 主属性 ×0.85
    const int IceShatterCount = 10;                 // S 档：冰晶碎裂碎片数（ice_801~812）
    static readonly Color IceBlue = new Color(0.45f, 0.8f, 1f, 1f);

    // ============================================================
    // 原 D 档：限时回血（秘境花王，Mechanic=3；五档化后已撤出考核表，分支保留备用）
    // 【2026-12-20 主人拍板】战波拆分：藤蔓杂兵改由波1提前刷（走普通杂兵波/章节杂兵池，
    // 见 WavePlanner.BuildLicenceExamWaves），Boss 战（波2）内不再召唤杂兵，只启动限时回血协程。
    // Boss 出生 15 秒后开始：每 5 秒回最大生命 15%（红色回涨光柱）。
    // 克制口径：范围输出快速清完杂兵、Boss 回血前击杀；单体物理磨不动。
    // ============================================================
    bool _timedHealActive;

    public void StartTimedHeal()
    {
        if (_timedHealActive) return;
        _timedHealActive = true;
        SpawnMechanicHint("限时回血", new Color(1f, 0.28f, 0.22f, 1f));   // 红字
        StartCoroutine(CoTimedHealLoop());
    }

    IEnumerator CoTimedHealLoop()
    {
        yield return new WaitForSeconds(TimedHealDelaySec);   // Boss 战开始 15 秒后才开始回血
        float healCd = 0f;
        while (!isDead && this != null)
        {
            if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
            {
                healCd -= Time.deltaTime;
                if (healCd <= 0f)
                {
                    healCd = TimedHealIntervalSec;
                    TimedHealHealOnce();
                }
            }
            yield return null;
        }
    }

    void TimedHealHealOnce()
    {
        if (attr == null) return;
        float maxHp = attr.GetAttr(AttrType.MaxHp);
        if (maxHp <= 0f || currentHp >= maxHp) return;
        float heal = maxHp * TimedHealRatio;
        currentHp = Mathf.Min(maxHp, currentHp + heal);
        DamageTextSystem.Instance?.SpawnHealText(GetHitPosition(), Mathf.RoundToInt(heal));
        PulseHpBarRed();   // 红色回涨光柱（复用 MonsterHealthBar 填充色+受击闪）
    }

    /// <summary>D 档回涨光柱：填充色临时提亮成亮红 + 受击闪，0.6s 后还原 MonsterHealthBar 默认红。</summary>
    void PulseHpBarRed()
    {
        var bar = _worldHpBar;
        if (bar == null) return;
        bar.fillColor = new Color(1f, 0.32f, 0.22f, 1f);
        bar.SyncHpVisual(true);
        StartCoroutine(CoRestoreHpFillColor(bar));
    }

    System.Collections.IEnumerator CoRestoreHpFillColor(MonsterHealthBar bar)
    {
        yield return new WaitForSeconds(0.6f);
        // 【2026-12-29】还原到本档填充色（monster_tier_visual），不再写死默认红
        if (bar != null) bar.fillColor = MonsterTierVisualTable.Get(TierValue).fill;
    }

    // ============================================================
    // B 档：潮汐节拍（深潮之主，Mechanic=4）
    // 每 6 秒一次全屏 AOE（水柱）：AOE 前 1.5 秒白色收缩预警圈，波间 2 秒安全输出窗。
    // 水柱复用 mon_magic_burst 水色改；克制口径：爆发型在安全窗输出，持续磨被 AOE 磨死。
    // ============================================================
    bool _tideActive;

    public void StartTideRhythm()
    {
        if (_tideActive) return;
        _tideActive = true;
        StartCoroutine(CoTideCycle());
    }

    IEnumerator CoTideCycle()
    {
        while (!isDead && this != null)
        {
            // ① 蓄势段（6s 周期 − 预警 1.5s − 安全窗 2s = 2.5s 静场）
            yield return new WaitForSeconds(TideIdleSec);
            if (isDead || this == null) yield break;
            // ② 1.5 秒白色收缩预警圈（圆心锁定 Boss 脚下）
            Vector3 center = new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
            GameObject rangeDisc = null, progressDisc = null;
            Vector3 baseScale = CreateTelegraphPair(center, TideAoeRadius, out rangeDisc, out progressDisc, Color.white);
            SpawnMechanicHint("潮汐", new Color(0.35f, 0.72f, 1f, 1f));   // 蓝字
            float t = 0f;
            while (t < TideTelegraphSec)
            {
                if (isDead || this == null)
                {
                    if (rangeDisc != null) Destroy(rangeDisc);
                    if (progressDisc != null) Destroy(progressDisc);
                    yield break;
                }
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    // 收缩：范围圈从满尺寸缩到 35%（潮水收拢观感），进度圈从 0 放大到满范围
                    if (rangeDisc != null)
                    {
                        float k = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(t / TideTelegraphSec));
                        rangeDisc.transform.localScale = new Vector3(baseScale.x * k, baseScale.y * k, 1f);
                    }
                    if (progressDisc != null)
                    {
                        float k = Mathf.Clamp01(t / TideTelegraphSec);
                        progressDisc.transform.localScale = new Vector3(baseScale.x * k, baseScale.y * k, 1f);
                    }
                }
                yield return null;
            }
            if (rangeDisc != null) { Destroy(rangeDisc); rangeDisc = null; }
            if (progressDisc != null) { Destroy(progressDisc); progressDisc = null; }
            // ③ 砸下：水柱（mon_magic_burst 水色改）+ 全屏 AOE 结算
            SpawnTintedVfx("VFX/Skills/Monster/mon_magic_burst", center,
                new Color(0.25f, 0.55f, 1f, 1f), 1.4f);
            ApplySkillDamage(GetMainAttackStat() * TideAoeDamageRatio, TideAoeRadius, null, center);
            // ④ 波间 2 秒安全输出窗
            yield return new WaitForSeconds(TideSafeWindowSec);
        }
    }

    // ============================================================
    // S 档：三阶段（冰霜守望者，Mechanic=6）
    // 阶段1（100%~60%）：冰甲免伤（伤害×0.1）+ 冰晶碎裂视觉（ice_801~812 sprite）
    // 阶段2（60%~30%）：冰刺阵（地面冰刺预警圈，走位躲避，ice_801~812 sprite）
    // 阶段3（30%~0%）：狂暴全屏冰冻（AOE + 攻速提升）+ 红幕+冰雾视觉
    // 克制口径：破甲+范围+生存全能队。
    // ============================================================
    bool _threePhaseActive;
    int _threePhaseStage;      // 0未启动 / 1冰甲 / 2冰刺 / 3狂暴
    bool _iceSpikesActive;

    public void StartThreePhase()
    {
        if (_threePhaseActive) return;
        _threePhaseActive = true;
        _threePhaseStage = 1;
        SpawnMechanicHint("冰甲", IceBlue);
        // 冰甲免伤：DamageReduce=0.9。注意 DamageFormula 总减伤封顶 MaxTotalReductionRatio=0.85，
        // 实际承伤 ×0.15 —— 精确 ×0.1 需改 Monster.cs TakeDamage 钩子（受「只改本文件」约束未动），
        // 0.85 封顶即「冰甲几乎免伤、仍可磨破」的设计意图。
        if (attr != null) attr.SetAttr(AttrType.DamageReduce, IceArmorDamageReduce);
        StartCoroutine(CoThreePhaseWatch());
    }

    IEnumerator CoThreePhaseWatch()
    {
        while (!isDead && this != null)
        {
            if (attr != null)
            {
                float maxHp = attr.GetAttr(AttrType.MaxHp);
                if (maxHp > 0f)
                {
                    float ratio = currentHp / maxHp;
                    if (_threePhaseStage == 1 && ratio <= ThreePhase2HpRatio) ShiftThreePhase(2);
                    else if (_threePhaseStage == 2 && ratio <= ThreePhase3HpRatio) ShiftThreePhase(3);
                }
            }
            yield return null;
        }
    }

    void ShiftThreePhase(int stage)
    {
        _threePhaseStage = stage;
        if (stage == 2)
        {
            // 破甲：冰甲碎裂 —— 清减伤 + 冰晶碎裂视觉 + 冰蓝提示字，进入冰刺阵
            if (attr != null) attr.SetAttr(AttrType.DamageReduce, 0f);
            SpawnIceShatter();
            SpawnMechanicHint("冰甲碎裂", IceBlue);
            StartCoroutine(CoIceSpikesLoop());
        }
        else if (stage == 3)
        {
            // 狂暴：30% ≤ 既有 BOSS_ENRAGE_HP_RATIO(40%)，直接走 TryBeginEnrage 既有出口
            //（体型×1.3 + 染红 + 攻速×BOSS_ENRAGE_ATK_SPEED_MUL + 暴击补满 + 红闪震屏全套）
            TryBeginEnrage();
            SpawnMechanicHint("狂暴", IceBlue);
            SpawnPhase3Ambience();   // 红幕（狂暴红闪）+ 冰雾（mon_slam_multi 改冰蓝白）
            StartCoroutine(CoPhase3RageLoop());
        }
    }

    /// <summary>阶段2 冰刺阵：周期预警圈（白/冰蓝收缩）→ 冰刺炸开 + AOE 结算（命中眩晕，走位躲开即安全）。</summary>
    IEnumerator CoIceSpikesLoop()
    {
        _iceSpikesActive = true;
        while (_iceSpikesActive && !isDead && this != null)
        {
            yield return new WaitForSeconds(IceSpikesCycleSec);
            if (!_iceSpikesActive || isDead || this == null) yield break;
            Vector3 center = new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
            GameObject rangeDisc = null, progressDisc = null;
            Vector3 baseScale = CreateTelegraphPair(center, IceSpikesRadius, out rangeDisc, out progressDisc, Color.white);
            SpawnMechanicHint("冰刺阵", IceBlue);
            float t = 0f;
            while (t < IceSpikesTelegraphSec)
            {
                if (isDead || this == null || !_iceSpikesActive)
                {
                    if (rangeDisc != null) Destroy(rangeDisc);
                    if (progressDisc != null) Destroy(progressDisc);
                    yield break;
                }
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    if (rangeDisc != null)
                    {
                        float k = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(t / IceSpikesTelegraphSec));
                        rangeDisc.transform.localScale = new Vector3(baseScale.x * k, baseScale.y * k, 1f);
                    }
                    if (progressDisc != null)
                    {
                        float k = Mathf.Clamp01(t / IceSpikesTelegraphSec);
                        progressDisc.transform.localScale = new Vector3(baseScale.x * k, baseScale.y * k, 1f);
                    }
                }
                yield return null;
            }
            if (rangeDisc != null) { Destroy(rangeDisc); rangeDisc = null; }
            if (progressDisc != null) { Destroy(progressDisc); progressDisc = null; }
            SpawnIceSpikes(center);
            ApplySkillDamage(GetMainAttackStat() * IceSpikesDamageRatio, IceSpikesRadius, null, center, true);
        }
        _iceSpikesActive = false;
    }

    /// <summary>阶段3 狂暴全屏冰冻：周期全屏 AOE（命中眩晕=冰冻）+ 冰雾粒子。</summary>
    IEnumerator CoPhase3RageLoop()
    {
        while (_threePhaseStage == 3 && !isDead && this != null)
        {
            yield return new WaitForSeconds(Phase3AoeIntervalSec);
            if (_threePhaseStage != 3 || isDead || this == null) yield break;
            Vector3 center = new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
            SpawnTintedVfx("VFX/Skills/Monster/mon_magic_burst", center,
                new Color(0.45f, 0.85f, 1f, 1f), 1.2f);
            ApplySkillDamage(GetMainAttackStat() * Phase3AoeDamageRatio, Phase3AoeRadius, null, center, true);
        }
    }

    void SpawnPhase3Ambience()
    {
        // 冰雾：mon_slam_multi 改冰蓝白环绕本体（红幕由 TryBeginEnrage 的全屏红闪承担）
        for (int i = 0; i < 3; i++)
            SpawnTintedVfx("VFX/Skills/Monster/mon_slam_multi",
                transform.position + new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(0.2f, 1.2f), 0f),
                new Color(0.75f, 0.9f, 1f, 1f), 2.5f);
    }

    /// <summary>冰晶碎裂（阶段1→2 切换）：ice_801~812 sprite 四面抛物线炸开（复用章节冰系贴图）。</summary>
    void SpawnIceShatter()
    {
        for (int i = 0; i < IceShatterCount; i++)
        {
            var sp = Resources.Load<Sprite>("Config/MonsterSpriteRegistry/8 Ice/ice_80" + (1 + i % 12));
            if (sp == null) continue;
            var go = new GameObject("IceShard");
            go.transform.position = transform.position
                + new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(0.4f, 1.6f), 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = GameConfig.SORT_VFX + 20;
            sr.color = new Color(0.7f, 0.9f, 1f, 0.95f);
            StartCoroutine(CoFlyIceShard(go, 0.9f));
        }
    }

    System.Collections.IEnumerator CoFlyIceShard(GameObject go, float life)
    {
        if (go == null) yield break;
        Vector3 start = go.transform.position;
        Vector3 vel = new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(2f, 4f), 0f);
        float t = 0f;
        while (t < life)
        {
            if (this == null || isDead || go == null) { if (go != null) Destroy(go); yield break; }
            t += Time.deltaTime;
            go.transform.position = start + vel * t + Vector3.up * (-4.9f * t * t);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    /// <summary>冰刺阵炸开瞬间：地面环形冰刺 sprite（ice_801~812），短暂立起后随 AOE 结算淡出。</summary>
    void SpawnIceSpikes(Vector3 center)
    {
        var sp = Resources.Load<Sprite>("Config/MonsterSpriteRegistry/8 Ice/ice_808");
        if (sp == null) return;
        int n = 8;
        for (int i = 0; i < n; i++)
        {
            float ang = i / (float)n * Mathf.PI * 2f;
            var go = new GameObject("IceSpike");
            go.transform.position = center + new Vector3(Mathf.Cos(ang) * IceSpikesRadius * 0.8f, 0f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = GameConfig.SORT_MAPROOT + 3;
            sr.color = new Color(0.75f, 0.92f, 1f, 0.9f);
            sr.transform.localScale = Vector3.one * 0.5f;
            StartCoroutine(CoIceSpikeGrow(go, 0.8f));
        }
    }

    System.Collections.IEnumerator CoIceSpikeGrow(GameObject go, float life)
    {
        if (go == null) yield break;
        float t = 0f;
        while (t < life)
        {
            if (this == null || isDead || go == null) { if (go != null) Destroy(go); yield break; }
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / life);
            go.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.1f, k);
            var s = go.GetComponent<SpriteRenderer>();
            if (s != null) { Color c = s.color; c.a = Mathf.Lerp(0.9f, 0f, k); s.color = c; }
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    /// <summary>S 档冰甲：受击出口每次命中重挂减伤 —— RecalcAllAttr（buff/词缀刷新/阶段切换）会抹掉运行期 SetAttr。</summary>
    protected override void PlayHitReaction()
    {
        if (_threePhaseStage == 1 && attr != null)
            attr.SetAttr(AttrType.DamageReduce, IceArmorDamageReduce);
        base.PlayHitReaction();
    }

    // ============================================================
    // 共用：VFX 实例化改色（复用现有特效 prefab，不新建美术）
    // ============================================================
    void SpawnTintedVfx(string resourcesPath, Vector3 pos, Color tint, float life)
    {
        var prefab = Resources.Load<GameObject>(resourcesPath);
        if (prefab == null) return;
        var go = Instantiate(prefab, pos, Quaternion.identity);
        TintVfxRecursively(go, tint);
        Destroy(go, Mathf.Max(0.5f, life));
    }

    void TintVfxRecursively(GameObject go, Color tint)
    {
        if (go == null) return;
        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            var main = pss[i].main;
            main.startColor = tint;
        }
        var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
            srs[i].color = tint;
    }

    // ============================================================
    // 共用：机制提示字（头顶飘字）
    // DamageTextSystem 无任意文本公共 API（SpawnDirectional 为 private，仅数字/+N/闪避/金币），
    // 故按 Monster.AffixLabel.cs 同款手法自建 TextMesh 飘字：挂 Body 防镜像反字 +
    // GameFonts.GetChinese() 点阵字 + RequestCharactersInTexture 动态扩字符集 + 四向黑描边，
    // 上飘+渐隐协程收尾。节点常驻（池化复用安全），每次触发重置文字与位置。
    // ============================================================
    Transform _mechHintRoot;
    TextMesh _mechHintFill;
    MeshRenderer _mechHintFillRenderer;
    TextMesh[] _mechHintOutlines;
    MeshRenderer[] _mechHintOutlineRenderers;
    Coroutine _mechHintFloatCo;

    const float MechHintCharSize = 0.12f;
    const float MechHintTopPad = 0.34f;
    const int MechHintFontSize = 24;
    const float MechHintFloatSec = 1.6f;
    const float MechHintRiseDist = 0.9f;

    static readonly Vector2[] MechHintOutlineDirs =
    {
        new Vector2(-1f, 0f), new Vector2(1f, 0f),
        new Vector2(0f, -1f), new Vector2(0f, 1f)
    };

    void SpawnMechanicHint(string text, Color color)
    {
        EnsureMechanicHintNodes();
        var font = GameFonts.GetChinese();
        if (font != null)
        {
            font.RequestCharactersInTexture(text, MechHintFontSize, FontStyle.Normal);
            _mechHintFill.font = font;
            if (_mechHintFillRenderer != null && font.material != null)
                _mechHintFillRenderer.sharedMaterial = font.material;
            for (int i = 0; i < _mechHintOutlines.Length; i++)
            {
                _mechHintOutlines[i].font = font;
                if (i < _mechHintOutlineRenderers.Length && _mechHintOutlineRenderers[i] != null
                    && font.material != null)
                    _mechHintOutlineRenderers[i].sharedMaterial = font.material;
            }
        }
        _mechHintFill.text = text;
        _mechHintFill.color = color;
        for (int i = 0; i < _mechHintOutlines.Length; i++)
            _mechHintOutlines[i].text = text;
        RefreshMechanicHintLayout();
        _mechHintRoot.gameObject.SetActive(true);
        if (_mechHintFloatCo != null) StopCoroutine(_mechHintFloatCo);
        _mechHintFloatCo = StartCoroutine(CoMechanicHintFloat());
    }

    void EnsureMechanicHintNodes()
    {
        if (_mechHintFill != null && _mechHintOutlines != null && _mechHintOutlines.Length > 0) return;
        if (_mechHintRoot != null) Destroy(_mechHintRoot.gameObject);
        _mechHintFill = null;
        _mechHintFillRenderer = null;
        _mechHintOutlines = null;
        _mechHintOutlineRenderers = null;

        _mechHintRoot = new GameObject("MechHintLabel").transform;
        Transform labelParent = GetBodyTransform() != null ? GetBodyTransform() : transform;
        _mechHintRoot.SetParent(labelParent, false);

        _mechHintOutlines = new TextMesh[MechHintOutlineDirs.Length];
        _mechHintOutlineRenderers = new MeshRenderer[MechHintOutlineDirs.Length];
        for (int i = 0; i < MechHintOutlineDirs.Length; i++)
        {
            var oGo = new GameObject("MechOutline" + i, typeof(TextMesh));
            oGo.transform.SetParent(_mechHintRoot, false);
            var o = oGo.GetComponent<TextMesh>();
            o.text = "冰甲";
            o.fontSize = MechHintFontSize;
            o.anchor = TextAnchor.MiddleCenter;
            o.alignment = TextAlignment.Center;
            o.color = new Color(0f, 0f, 0f, 0.9f);
            o.richText = false;
            _mechHintOutlines[i] = o;
            _mechHintOutlineRenderers[i] = oGo.GetComponent<MeshRenderer>();
        }

        var fillGo = new GameObject("MechFill", typeof(TextMesh));
        fillGo.transform.SetParent(_mechHintRoot, false);
        _mechHintFill = fillGo.GetComponent<TextMesh>();
        _mechHintFill.text = "冰甲";
        _mechHintFill.fontSize = MechHintFontSize;
        _mechHintFill.anchor = TextAnchor.MiddleCenter;
        _mechHintFill.alignment = TextAlignment.Center;
        _mechHintFill.color = Color.white;
        _mechHintFill.richText = false;
        _mechHintFillRenderer = fillGo.GetComponent<MeshRenderer>();
    }

    void RefreshMechanicHintLayout()
    {
        if (_mechHintRoot == null || _mechHintFill == null) return;
        Transform body = GetBodyTransform() != null ? GetBodyTransform() : transform;
        float labelY = 0.85f + MechHintTopPad;
        if (sr != null && sr.sprite != null)
        {
            var topLocal = body.InverseTransformPoint(sr.bounds.max);
            labelY = Mathf.Max(labelY, topLocal.y + 0.12f + MechHintTopPad);
        }
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(body.lossyScale.y));
        _mechHintRoot.localPosition = new Vector3(0f, labelY / rootAbs, 0f);
        float fixX = body.lossyScale.x < 0f ? -1f : 1f;
        _mechHintRoot.localScale = new Vector3(fixX, 1f, 1f);
        float charSize = MechHintCharSize / rootAbs;
        _mechHintFill.characterSize = charSize;

        if (_mechHintFillRenderer != null)
        {
            _mechHintFillRenderer.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _mechHintFillRenderer.sortingOrder = GameConfig.SORT_VFX + 32;
        }
        float outlineStep = charSize * 0.2f;
        for (int i = 0; i < _mechHintOutlines.Length; i++)
        {
            var o = _mechHintOutlines[i];
            o.characterSize = charSize;
            var dir = MechHintOutlineDirs[i];
            o.transform.localPosition = new Vector3(dir.x * outlineStep, dir.y * outlineStep, 0.002f);
            if (i < _mechHintOutlineRenderers.Length && _mechHintOutlineRenderers[i] != null)
            {
                _mechHintOutlineRenderers[i].sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                _mechHintOutlineRenderers[i].sortingOrder = GameConfig.SORT_VFX + 31;
            }
        }
    }

    System.Collections.IEnumerator CoMechanicHintFloat()
    {
        Transform body = GetBodyTransform() != null ? GetBodyTransform() : transform;
        Vector3 startLocal = _mechHintRoot.localPosition;
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(body.lossyScale.y));
        float t = 0f;
        while (t < MechHintFloatSec)
        {
            if (this == null || isDead || _mechHintRoot == null) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / MechHintFloatSec);
            _mechHintRoot.localPosition = startLocal + Vector3.up * (MechHintRiseDist * k / rootAbs);
            Color c = _mechHintFill.color;
            c.a = Mathf.Lerp(1f, 0f, k);
            _mechHintFill.color = c;
            yield return null;
        }
        if (_mechHintRoot != null) _mechHintRoot.gameObject.SetActive(false);
    }
}
