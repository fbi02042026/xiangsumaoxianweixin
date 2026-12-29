using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// 怪物单位 partial —— 远程精英/Boss 专属双弹幕（扇形/追踪）（纯位移拆出，无逻辑改动）
public partial class Monster
{
    // ==================== 远程精英/Boss 专属双弹幕技（2026-10-20 主人拍板） ====================
    // ① 扇形弹幕：一次朝目标方向扇形齐射多条弹道，单发伤害 = 普攻 × 80%，飞满距离在终点爆开，
    //    命中按爆点小圆判定（走位可躲）。
    // ② 追踪弹幕：连续发射 3~5 发追踪弹（随机），每发随机锁定一名存活玩家/佣兵，单发伤害 = 普攻 × 80%，
    //    弹体实时跟人、命中才结算。
    // 精英两技各 20s 冷却（GameConfig 可调）；Boss 扇形另走 BOSS_FAN_VOLLEY_COOLDOWN(40s)，2026-11-13 拍板。
    // 仅远程风格精英/Boss 携带，与主动技能/瞬移/跳跃互斥。
    // 携带与解锁进程（2026-10-20 主人拍板，2026-11-13 拉长 Boss 散射间隔，2026-11-14 精英恒带散射）：
    // 远程精英恒带扇形散射、追踪弹幕五五开，整场不变（保证至少放出一次散射，长 CD 防连放）；
    // 远程 Boss 两种全带（恒带扇形散射，首发延到 BOSS_FAN_VOLLEY_FIRST_DELAY、
    // 之后每 BOSS_FAN_VOLLEY_COOLDOWN 一次），
    // 追踪弹幕要血量降到二阶段线（BOSS_PHASE2_HP_RATIO = 70%，触发时伴随 Boss 变身演出）才解锁。

    /// <summary>弹幕单发伤害 = 普攻 raw × 80%（主人定）；暴击在命中时逐目标掷（与 ApplySkillDamage 同口径）。</summary>
    float VolleyBasicDamage()
    {
        float raw = DamageFormula.BuildAttackRaw(attr, out _, GetLowHpCritRateBonus(), IsMagicDamageDealer());
        return raw * GameConfig.MONSTER_VOLLEY_DAMAGE_MUL;
    }

    /// <summary>
    /// 双弹幕技触发把关：远程 + 精英/Boss、有活目标、已进射击站位（射程内）、能行动、
    /// 不在任何演出/出手锁中。两技同时转好先放扇形（Init 里首发已错开 2.5s，之后永远错峰）。
    /// 返回 true = 本帧已起手某技，调用方直接返回。
    /// </summary>
    bool TryCastRangedVolleySkill(UnitBase target)
    {
        if (!MonsterAttackStyleTable.IsRanged(_attackStyle)) return false;
        if (!_isBossUnit && !_eliteWave) return false;
        // 【2026-11-16 主人拍板「精英BOSS应该攒槽完了再放技能」】弹幕技与主动技能共用头顶同一条槽：
        // 槽没满一律不放。此前只判 CD，远程精英进射程 1.2s 就先甩散射，头顶槽才三分之一。
        if (_skillEnergy < 0.99f) return false;
        if (target == null || target.isDead) return false;
        if (!IsInBasicAttackRange(target)) return false;
        if (_teleporting || _skillTelegraphing || _leaping || _bossPhaseShiftBusy) return false;
        if (unitAnim != null && unitAnim.InAttackLock) return false;
        if (BattleManager.Instance != null
            && (!BattleManager.Instance.UnitsCanAct || BattleManager.Instance.AllowMonsterMapEnter)) return false;
        if (!GameConfig.IsInCombatViewport(target)) return false;

        // 携带判定：远程精英恒带扇形散射、追踪五五开（2026-11-14 改），Boss 两种全带按进程解锁——
        // Boss 扇形恒带、但 2026-11-13 起首发 8s、之后每 BOSS_FAN_VOLLEY_COOLDOWN(40s) 一次；
        // Boss 追踪要血量降到二阶段线（≤ BOSS_PHASE2_HP_RATIO = 70%）才开启；
        // 精英带追踪不受阶段限制（含被贴图编号误判成 _isBossUnit 的精英）。没带/没转好的不出手。
        bool fanReady = _fanVolleyOwned && _fanVolleyCd <= 0f;
        bool homingReady = _homingBarrageOwned && _homingBarrageCd <= 0f
            && (!_isBossUnit || _eliteWave || GetBossPhase() >= 2);
        if (!fanReady && !homingReady) return false;
        // 【2026-11-16 主人拍板】放出去就吃槽：与 UseActiveSkill 同口径清零，头顶条随之收起重攒。
        _skillEnergy = 0f;
        _hpSkillCharging = false;   // 弹幕也算大招：放完同样结束本次攒槽，等下一次掉血

        if (fanReady)
        {
            // 【2026-11-13 主人拍板】Boss 单独一档更长的 CD（20s→BOSS_FAN_VOLLEY_COOLDOWN），
            // 否则长时间 Boss 战里扇形散射显得一直在放；精英仍走 20s 不动。
            // 【2026-11-14】只对「真 Boss」吃长 CD；精英即便被判成 _isBossUnit 也走 20s，
            // 保证短精英战里至少能放出一次散射。
            _fanVolleyCd = (_isBossUnit && !_eliteWave)
                ? GameConfig.BOSS_FAN_VOLLEY_COOLDOWN
                : GameConfig.MONSTER_FAN_VOLLEY_COOLDOWN;
            Debug.Log($"[Monster.Skills] 扇形散射起手 elite={_eliteWave} boss={_isBossUnit} 下次CD={_fanVolleyCd:0.0}s");
            StartCoroutine(CoFanVolley(target));
            return true;
        }
        _homingBarrageCd = GameConfig.MONSTER_HOMING_BARRAGE_COOLDOWN;
        StartCoroutine(CoHomingBarrage(target));
        return true;
    }

    /// <summary>① 扇形弹幕：以目标方向为基准，一次齐射多条弹道（Boss 5 发/精英 3 发），等角扇形展开。</summary>
    IEnumerator CoFanVolley(UnitBase target)
    {
        FaceToward(target);
        AttackVfxKit kit = MonsterAttackStyleTable.GetVfxKit(_attackStyle);
        if (unitAnim != null) unitAnim.PlaySkillCast(kit, 1.15f);
        SkillCastNotifyController.PushEnemySkill("fan_volley", SkillNotifyName(), sr != null ? sr.sprite : null);

        float delay = GameConfig.RANGED_FIRE_RELEASE_DELAY;
        if (delay > 0.001f) yield return new WaitForSeconds(delay);
        if (this == null || isDead) yield break;

        Vector3 firePos = GetFirePosition();
        int facing = GetVfxFacingDir();
        Vector3 aim = target != null && !target.isDead
            ? target.GetHitPosition()
            : firePos + Vector3.right * facing * 8f;
        Vector2 baseDir = new Vector2(aim.x - firePos.x, aim.y - firePos.y);
        if (baseDir.sqrMagnitude < 1e-6f) baseDir = new Vector2(facing, 0f);
        float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;

        // 【2026-10-22 主人拍板】弹道数分流：Boss 5 发、精英 3 发
        int count = _isBossUnit
            ? GameConfig.MONSTER_FAN_VOLLEY_COUNT
            : GameConfig.MONSTER_FAN_VOLLEY_COUNT_ELITE;
        float step = GameConfig.MONSTER_FAN_VOLLEY_ANGLE_STEP;
        float damage = VolleyBasicDamage();
        float hitRadius = GameConfig.MONSTER_FAN_VOLLEY_HIT_RADIUS;
        // 【2026-10-22 修「弹幕爆点必然出屏」】竖屏战场可视宽仅 ~6.7 单位，旧版飞满 RANGE(11) 才爆，
        // 爆点/命中圈永远在屏幕外、技能永远打不中人。改为：每条弹道沿各自扇形角度飞到
        // 「发射瞬间目标所在距离」（上限仍钳 RANGE），爆点必在屏内贴着目标站位，走位可躲成立。
        float flyDist = target != null && !target.isDead
            ? Mathf.Min(
                new Vector2(aim.x - firePos.x, aim.y - firePos.y).magnitude,
                GameConfig.MONSTER_FAN_VOLLEY_RANGE)
            : GameConfig.MONSTER_FAN_VOLLEY_RANGE;
        for (int i = 0; i < count; i++)
        {
            float ang = (baseAngle + (i - (count - 1) * 0.5f) * step) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector3 end = firePos + (Vector3)(dir * flyDist);
            if (BattleVFXSystem.Instance != null)
            {
                BattleVFXSystem.Instance.PlaySkillProjectile(
                    VfxFaction.Enemy, firePos, end, facing, null, kit, null,
                    FanProjectileScale, SkillProjectileSpeedMul,
                    () => ApplySkillDamage(damage, hitRadius, null, end),
                    caster: this);
            }
            else
                ApplySkillDamage(damage, hitRadius, null, end);
        }
    }

    /// <summary>② 追踪弹幕：连续 3~5 发（随机），每发随机锁定一名存活玩家/佣兵，追踪弹飞行中实时跟人。</summary>
    IEnumerator CoHomingBarrage(UnitBase target)
    {
        FaceToward(target);
        AttackVfxKit kit = MonsterAttackStyleTable.GetVfxKit(_attackStyle);
        if (unitAnim != null) unitAnim.PlaySkillCast(kit, 1.15f);
        SkillCastNotifyController.PushEnemySkill("homing_barrage", SkillNotifyName(), sr != null ? sr.sprite : null);

        float delay = GameConfig.RANGED_FIRE_RELEASE_DELAY;
        if (delay > 0.001f) yield return new WaitForSeconds(delay);

        int count = Random.Range(GameConfig.MONSTER_HOMING_BARRAGE_MIN, GameConfig.MONSTER_HOMING_BARRAGE_MAX + 1);
        float damage = VolleyBasicDamage();
        for (int i = 0; i < count; i++)
        {
            // 连发间隔感知冻场：UnitsCanAct=false 时画面定住不推进（与瞬移/预警同口径）
            float t = 0f;
            while (t < GameConfig.MONSTER_HOMING_BARRAGE_GAP)
            {
                if (this == null || isDead) yield break;
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                    t += Time.deltaTime;
                yield return null;
            }
            if (this == null || isDead) yield break;

            UnitBase tgt = PickRandomAliveAlly();
            if (tgt == null) yield break;
            Vector3 firePos = GetFirePosition();
            int facing = GetVfxFacingDir();
            if (BattleVFXSystem.Instance != null)
            {
                BattleVFXSystem.Instance.PlayHomingProjectile(
                    VfxFaction.Enemy, firePos, tgt, kit,
                    SkillProjectileScale, GameConfig.MONSTER_HOMING_BARRAGE_SPEED_MUL,
                    () =>
                    {
                        if (this == null || isDead || tgt == null || tgt.isDead) return;
                        bool crit = Random.value < attr.GetAttr(AttrType.CritRate);
                        // 【2026-10-24 主人拍板】暴击倍率统一走 DamageFormula.CritMultiplier(attr)：
                        // 原硬编码 ×1.5 与普攻/弹幕（BuildAttackRaw→CritDamage=2.0）同怪不同倍率；
                        // 统一后怪物技能暴击伤害 ×2.0（较旧 +33%，Boss 技能更痛，真机验收关注）。
                        tgt.TakeDamage(crit ? damage * DamageFormula.CritMultiplier(attr) : damage, crit, false, true, facing, this);
                    }, caster: this);
            }
            else if (tgt != null && !tgt.isDead)
                tgt.TakeDamage(damage, false, false, true, facing, this);
        }
    }

    /// <summary>随机挑一名存活我方单位（玩家或佣兵），轮转起点随机；无存活返回 null。</summary>
    UnitBase PickRandomAliveAlly()
    {
        var allies = BattleManager.Instance != null ? BattleManager.Instance.allyUnits : null;
        if (allies == null || allies.Count == 0) return null;
        int n = allies.Count;
        int start = Random.Range(0, n);
        for (int k = 0; k < n; k++)
        {
            var u = allies[(start + k) % n];
            if (u != null && !u.isDead) return u;
        }
        return null;
    }
}
