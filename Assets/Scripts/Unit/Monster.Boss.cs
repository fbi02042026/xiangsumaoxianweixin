using System.Collections;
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
}
