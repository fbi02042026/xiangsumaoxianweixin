using UnityEngine;
using System.Collections.Generic;
using System.Collections;

// 战斗单位基类 partial —— 2026-10-18 由 UnitBase.cs 纯位移拆出（无逻辑改动）
// 职责：承伤与死亡（无敌帧、TakeDamage 全流程、死亡动画与回收、ResetForReuse、事件）
public partial class UnitBase
{
    /// <summary>子类可重写：当前是否处于无敌（如 Hero 闪避无敌帧）。默认走技能型无敌计时。</summary>
    // 技能型无敌（SK010 神圣庇佑「全体无敌 1.5 秒」）：到期前免疫敌方伤害（source 为敌方才拦，
    // 与闪避无敌帧同口径——关卡机制伤害不免疫）。仅免疫敌方伤害，与子类无敌叠加时各算各的。
    float _skillInvulnUntil = -1f;

    /// <summary>授予一段技能型无敌（重复授予取更晚到期时间）。</summary>
    public void ApplyInvulnerability(float duration)
        => _skillInvulnUntil = Mathf.Max(_skillInvulnUntil, Time.time + Mathf.Max(0f, duration));

    protected virtual bool IsInvincibleNow() => Time.time < _skillInvulnUntil;

    /// <summary>【引导演出专用】血量被打到底时先不判死（血钳到 1 点，站着把遗言说完），
    /// 剧情侧（TutorialDirector）说完后解除再手动判死。默认 false，正式关完全不经过该分支。</summary>
    public bool holdAtDeathDoor;

    public virtual void TakeDamage(float damage, bool isCrit, bool ignoreDefense = false, bool showHitVfx = true, int hitVfxFacing = 0, UnitBase source = null, bool suppressDamageText = false, float knockbackDistanceOverride = -1f)
    {
        if (_isDying) return;
        // 闪避无敌帧：仅免疫敌方伤害，关卡机制（source 为 null 或友方）仍生效
        if (IsInvincibleNow() && source != null && !source.isAlly)
            return;

        // 2026-09-26 主人口径：先归类本次伤害 —— 法师/牧师（法球怪）算魔法，走魔法防御
        bool magicHit = source != null && source.IsMagicDamageDealer();

        // SK017「魔法伤害 +15%」：佣兵被动 MercPassiveRunner.OnDealMagicDamage 的消费点
        // （之前没有任何调用点，等于白放）。只吃魔法伤害那一档。
        if (magicHit && source is Mercenary hitMerc && hitMerc.PassiveRunner != null)
            hitMerc.PassiveRunner.OnDealMagicDamage(ref damage);

        // 2026-10-24 主人拍板「类型克制·双向」：补传目标类型（本单位的伤害类型），
        // 攻击方与目标类型不同 → FinalHit 内伤害 ×1.1
        // 【2026-12-02 · 小队羁绊】两个乘区都从这里进：出伤（菜刀队 +15%）与目标防御（破甲 / 防御 +20%），
        // 野队与其它配方恒 1，旧行为逐字不变。乘区只在 SquadBondRuntime 里算，别处不许再乘。
        damage *= SquadBondRuntime.DamageDealtMul(source);
        float finalDamage = DamageFormula.FinalHit(damage, attr, ignoreDefense, magicHit, IsMagicDamageDealer(),
            SquadBondRuntime.DefenseMul(source, this));

        // 【2026-10-26 词缀怪】「暴击」词缀：怪物攻击概率暴击（×1.6）。翻转 isCrit 让飘字/受击表现/暴击击杀全链路一致。
        if (!isCrit && source is Monster critSrc)
        {
            var critAffix = MonsterAffix.Get(critSrc);
            if (critAffix != null && critAffix.CritChance > 0f && Random.value < critAffix.CritChance)
            {
                finalDamage *= critAffix.CritDamageMul;
                isCrit = true;
            }
        }

        if (isAlly)
        {
            if (PlayerPassiveCombat.Instance != null)
                finalDamage *= PlayerPassiveCombat.Instance.GetAllyIncomingDamageMul(this);
            // 【2026-11-11 第一章三选一 C「先活下去」】我方承伤 ×0.95（存档选边持久生效，默认 1 无感）
            if (BattleManager.Instance != null)
                finalDamage *= BattleManager.Instance.runAllyDamageTakenMul;
            // 【2026-12-02 · 小队羁绊】全队受伤乘区（只有万金油队 < 1；野队恒 1）
            finalDamage *= SquadBondRuntime.IncomingMul(this);
        }
        // 【2026-11-12 主人拍板】玩家身上两层抵扣盾互不覆盖，先自身盾再团队盾，都先吸收再扣血：
        // ① 圣盾壁垒（玩家技能，仅自己，每次受伤抵 75%）；② 圣光庇护（佣兵 SK008，全队，100%）。
        if (this is Hero && PlayerPassiveCombat.Instance != null)
        {
            finalDamage = PlayerPassiveCombat.Instance.AbsorbSelfShield(finalDamage);
            finalDamage = PlayerPassiveCombat.Instance.AbsorbTeamShield(finalDamage);
        }

        // 火/冰附加伤害（装备词缀 FireDamage / IceDamage）：2026-09-26 改百分比 = 最终伤害 × 词缀值 × PER_POINT，
        // 加在扣防之后的最终伤害上，保证穿了就能在飘字上看见（详见 ResolveElementalBonus 注释）。
        DamageTextSystem.DamageElement element = ResolveElementalBonus(source, ref finalDamage);

        if (source != null && finalDamage > 0f)
            LastDamageSource = source;

        // 2026-09-27 主人拍板：引导局我方不死人。自动战斗也会掉血到 0，一旦死掉整套引导流程就崩
        // （死亡 → 回城 → 直接跳到引导后续剧情）。只在这一个入口钳血：最低留 1 点，别处不再改。
        // 玩家和引导佣兵（现为 H003 塔克，非牧师）都算「我方」，他中途死了同样会走进队失败的分支。
        var tutBm = BattleManager.Instance;
        if (isAlly && tutBm != null && tutBm.IsTutorialRun && finalDamage >= currentHp - 1f)
            finalDamage = Mathf.Max(0f, currentHp - 1f);

        // 2026-10-09 主人拍板：结算「总伤害」只记实际打掉的量，不含溢出 —— 引导关塔克天降那一击
        // 对每只 20 血小怪写死 999999 伤害（演出用），旧口径按 999999 全记，12 只就是千万级，
        // 正是主人报的「总伤害不可能那么高」。钳到扣血前的剩余血量即可（hpBefore 为扣血前值）。
        float hpBefore = currentHp;
        currentHp -= finalDamage;
        float effectiveDamage = Mathf.Clamp(finalDamage, 0f, Mathf.Max(0f, hpBefore));

        // 【2026-12-29】怪物世界血条按层级显隐（monster_tier_visual.reveal_on_hit）：普通档受击才显，只在真的掉血后弹
        if (effectiveDamage > 0f && this is Monster hitMonster)
            hitMonster.RevealHealthBarOnHit();

        // 【2026-12-02 · 小队羁绊】防反队：我方受击按实际扣血反弹给攻击者（内部自带开关/队伍判定/防递归）
        SquadBondRuntime.TryReflect(this, source, effectiveDamage);
        // 【2026-12-13】羁绊主动改纯 CD 制，蓄能入口 OnAllyHit 已整体废弃（删除，不再接命中）。

        // 【2026-10-16 主人确认「受击掉血要过一会才显示」】根因 = HUD 血条走 0.1s 节流刷新
        //（BattleUI.Update 的 LiveBarInterval），观感就是「打中了血条半天不动」。
        // 我方受击当场推一次刷新，不等节拍；RefreshLiveBars 自带变化检测，没变化时是空转，推着刷不亏。
        if (isAlly)
            BattleUI.Instance?.ForceRefreshLiveBars();

        // V6 词缀「吸血」：造成伤害的一方（精英/Boss）按比回血
        if (source is Monster && finalDamage > 0f)
        {
            var srcAffix = MonsterAffix.Get((Monster)source);
            if (srcAffix != null) srcAffix.OnDealtDamage(finalDamage);
        }

        // 吸血（主人 2026-09-26）：造成伤害的一方（我方）按 10%（+ 装备词缀「吸血」）回血
        if (source != null && source.isAlly && finalDamage > 0f)
            ApplyLifesteal(source, finalDamage);

        // 怪物受击飘字：传受害者面向，由 DamageTextSystem 固定往其后方滑
        int textFacing = isAlly ? hitVfxFacing : GetVfxFacingDir();
        // 【2026-10-13 主人拍板】suppressDamageText：引导演出的判死不飘字
        // （999999 演出伤害会炸出一大片紫色暴击大字，主人原话「那一大块看的不舒服」；正式关照常飘）。
        if (!suppressDamageText)
            DamageTextSystem.Instance?.SpawnDamageText(GetHitPosition(), Mathf.RoundToInt(finalDamage), isCrit, isAlly, textFacing, element);

        if (showHitVfx && finalDamage > 0f && BattleVFXSystem.Instance != null
            && Time.time - _lastHitVfxTime >= HitVfxCooldown)
        {
            AttackVfxKit srcKit = source != null ? source.GetBasicAttackVfxKit() : AttackVfxKit.MeleeSlash;
            // 远程弹道落地已播 Bow/Orb hit；再套刀光会让法师/弓手看起来在砍
            if (!SkillNaming.IsRangedKit(srcKit))
            {
                _lastHitVfxTime = Time.time;
                int dir = hitVfxFacing != 0 ? hitVfxFacing : -GetVfxFacingDir();
                // 【2026-12-29 主人拍板「受击点应该是敌人中心点偏前面一点」+「跟随怪」】
                // 受击特效不再钉在世界原地：生成时朝攻击来向（source 方向 = 怪身前）前移 0.15，
                // 并交给 BattleVFXSystem 每帧贴着受害者 GetHitPosition() 走（CoFollowVictim）。
                // 怪同帧被击退 0.35 / 边打边退时火花跟着怪留在中心偏前，不会掉到身后或悬在半空。
                // 飘字/弹道追踪仍走 GetHitPosition() 不动。
                Vector3 vfxPos = GetHitPosition();
                float frontOffsetX = 0f;
                float approach = source != null
                    ? Mathf.Sign(source.transform.position.x - vfxPos.x) : 0f;
                if (Mathf.Abs(approach) > 0.001f)
                {
                    frontOffsetX = approach * 0.15f;
                    vfxPos = new Vector3(vfxPos.x + frontOffsetX, vfxPos.y, vfxPos.z);
                }
                // 【2026-11-19 主人「敌人受冲锋的受击不要用刀光，换一个」】破阵冲锋撞击用弓箭命中特效，
                // 不套刀光。判定必须精确到「冲锋中 + 伤害来自英雄」——冲锋期间英雄不普攻（Hero.AIUpdate 全停），
                // 唯一伤害源就是撞击；EndCharging 立刻清标记，冲锋后的普攻不会误伤。其余受击一律走原刀光。
                if (CareerSkillExecutor.IsCharging && source is Hero)
                {
                    var bowHit = BattleVFXSystem.Instance.LoadSharedKit(
                        AttackVfxKit.Bow, VfxFaction.Ally, "hit");
                    BattleVFXSystem.Instance.PlaySlash(vfxPos, dir, VfxFaction.Ally, bowHit,
                        followVictim: this, followOffsetX: frontOffsetX);
                }
                else
                    BattleVFXSystem.Instance.PlayVictimHit(vfxPos, isAlly, dir, magicHit,
                        followVictim: this, followOffsetX: frontOffsetX,
                        vfxScale: !isAlly && this is Monster victimMon
                            ? MonsterTierVisualTable.Get(victimMon.TierValue).victimVfxScale : 1f);
            }
        }

        CombatJuice.Instance?.OnHit(this, finalDamage, isCrit, showHitVfx);

        if (isCrit && source is Hero && !isAlly)
            PlayerPassiveCombat.Instance?.OnHeroCritHit(this);

        var bm = BattleManager.Instance;
        if (bm != null && finalDamage > 0f)
        {
            if (this is Monster mon)
            {
                // 统计用 effectiveDamage（实际扣血），不用未钳制的 finalDamage
                bm.RecordDamageDealt(effectiveDamage, mon.IsBossUnit);
                if (isCrit) bm.RecordCrit();
                if (source != null && source.isAlly)
                {
                    bm.RecordAllyDamage(source, effectiveDamage);
                    // 技能能量不再靠出手/时间，只按下方法在受击时按伤害占比回充
                }
            }
            else
            {
                bm.RecordDamageTaken(finalDamage);
                // 【批次4 T4 友军救场】实际扣血之后查一次濒死阈值（玩家/友军 ≤40%），
                // 命中与否由 BattleManager 内部门禁 + 本关一次旗判定（不每帧轮询，每次受伤查一次）。
                if (isAlly)
                    bm.TryTriggerRescueOnWounded(this);
                // 【2027-01-01】低好感佣兵受伤过半时可能临阵逃跑（BattleManager.Favor.cs，内部自含门禁）
                if (isAlly)
                    bm.TryRollMercFleeOnWounded(this);
                if (isAlly)
                {
                    float maxHp = attr != null ? Mathf.Max(1f, attr.GetAttr(AttrType.MaxHp)) : 1f;
                    bm.AddCombatSkillEnergy(this, finalDamage / maxHp);
                }
            }
        }

        if (unitAnim != null)
            PlayHitReaction();

        ApplyHitKnockback(source, knockbackDistanceOverride);

        if (currentHp <= 0)
        {
            // 【引导演出专用】死亡门：血条到底先拦住不判死（血钳到 1 点），
            // 遗言由剧情侧接管，说完解除后手动判死。默认 false 走原判死。
            if (holdAtDeathDoor)
                currentHp = 1f;
            else
                Die(isCrit && finalDamage > 0f);
        }
    }

    /// <summary>受击表现：默认播受击动画+闪白；玩家/佣兵可覆盖。</summary>
    protected virtual void PlayHitReaction()
    {
        if (unitAnim != null)
            unitAnim.PlayDamaged(playHitAnim: true);
    }

    /// <summary>
    /// 原地复活（2026-10-24 主人拍板「战斗内复活，扣钻石」）：回血、清死亡态、复位动画、
    /// 若死亡回收已把本体隐藏则重新显示。当前只有主角会走（BattleManager.DoReviveHero），
    /// 怪物/佣兵不许调（怪物回池复用走 ResetForReuse，佣兵阵亡走各自清场）。
    /// </summary>
    /// <returns>true = 复活成功；false = 本来就没死，不重复处理。</returns>
    public bool Revive(float hpRatio)
    {
        if (!_isDying && currentHp > 0f) return false;
        _isDying = false;
        float maxHp = attr != null ? Mathf.Max(1f, attr.GetAttr(AttrType.MaxHp)) : 1f;
        currentHp = Mathf.Max(1f, maxHp * Mathf.Clamp01(hpRatio));
        if (unitAnim != null)
            unitAnim.ResetToIdle();
        if (rb != null)
            rb.velocity = Vector2.zero;
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);   // 死亡动画播完已隐藏（Hero.OnDeathRelease）→ 重新上屏
        return true;
    }

    protected virtual void Die(bool isCritKill = false)
    {
        if (_isDying) return;
        _isDying = true;

        // 停止移动
        if (rb != null) rb.velocity = Vector2.zero;

        // 立即触发死亡事件（给奖励、UI更新等游戏逻辑）
        OnDead?.Invoke(this);

        // 播放死亡动画
        if (unitAnim != null)
            unitAnim.PlayDeath(GetVfxFacingDir(), isCritKill);

        // 延迟回收（等死亡动画播完）
        StartCoroutine(DeathReleaseCoroutine());
    }

    /// <summary>
    /// 死亡动画播完后的回收逻辑，子类可重写
    /// 默认：回对象池
    /// Hero：隐藏自身（不回池）
    /// Mercenary：Destroy
    /// </summary>
    protected virtual void OnDeathRelease()
    {
        PoolManager.Instance?.Release(gameObject);
    }

    private IEnumerator DeathReleaseCoroutine()
    {
        if (deathAnimDuration > 0f)
            yield return new WaitForSeconds(deathAnimDuration);
        OnDeathRelease();
    }

    /// <summary>
    /// 重置单位状态（从对象池复用时调用）
    /// 子类的 Init 方法中应调用 base.ResetForReuse()
    /// </summary>
    public virtual void ResetForReuse()
    {
        _isDying = false;
        holdAtDeathDoor = false;
        _knockbackBusy = false;   // 【2026-11-06】击退协程可能被回收（SetActive(false)）中途打断，标志卡死 → 回池复用后永不击退，必须复位
        _pushHoldUntil = 0f;      // 【2026-11-16】顶推锁同理：回池复用不能带着上一局的到期时刻
        _deathKnockbackGen++;     // 【2026-11-16】作废旧死亡击退协程：回池复用后不得再写本体位置（连续劈死多只防串位）
        attackCd = 0;
        target = null;
        OnDead = null;
        if (unitAnim != null)
            unitAnim.ResetToIdle();
        // 【2026-11-28】回池复用：上一只的头顶眩晕星星不许带到新单位。
        ClearStunStars();
        _stunVisualActive = false;
        _stunUntil = 0f;
        if (rb != null)
            rb.velocity = Vector2.zero;
    }


    // ============================================================
    // 受击后退（2026-11-05 主人拍板三层规则，Docs/《战斗趣味升级_pixelfx特效与打击反馈》）：
    // ① 普通怪 / 精英受击（我方打的）→ 小退；② 真 Boss 受击→ 纹丝不动（体型重量感）（2026-11-16 主人把精英从免退名单里摘出）；
    // ③ 精英/Boss 命中玩家/俇兵→ 明显击退。普通怪打玩家/俇兵不退（主人未授权）。
    // 位移走 transform + rb.position 短促补间（只写 transform 会被物理回写吃掉，见 KnockbackCo 内注释）：不碰 rb.velocity（不打断移动 AI）、不碰攻击动画锁；同一单位 KNOCKBACK_RETRIGGER_INTERVAL(0.8s) 内不重复击退——留出走回来继续攻击的时间（2026-11-06 主人反馈「被击退后原地不动」）；死亡单位不退。
    // ============================================================
    protected bool _knockbackBusy;   // 【2026-11-06】改 protected：Monster 是 UnitBase 子类，Monster.AI 击退窗口要读它判不写速度
    float _lastKnockbackAt;
    float _pushHoldUntil;            // 【2026-11-16】顶推锁到期时刻（PushAlongX 续期，到期在 UnitBase.Update 里交还 AI）
    int _deathKnockbackGen;          // 【2026-11-16】死亡击退协程代次；ResetForReuse 递增 → 旧协程自动退出，防回池复用串位

    /// <summary>
    /// 【2026-11-16 主人「玩家能推着精英往后退一段距离」】冲锋顶推：本帧沿 X 平移 deltaX，
    /// 并在 holdSeconds 内锁住 AI 写速度/追击（复用 <see cref="_knockbackBusy"/> 同一条通道，AI 侧一行不改）。
    /// 只做位移，不结算伤害；「谁能被推」（小怪击飞 / 精英顶退 / 真 Boss 推不动）由调用方 CareerSkillExecutor 判。
    /// deltaX=0 时只续锁不移动 —— 用来在结算伤害前先占住锁，避免同一帧被击退协程弹飞。
    /// </summary>
    public void PushAlongX(float deltaX, float holdSeconds = 0.15f)
    {
        if (isDead) return;
        _pushHoldUntil = Mathf.Max(_pushHoldUntil, Time.time + Mathf.Max(0.02f, holdSeconds));
        _knockbackBusy = true;
        // 清掉 AI 上一步留下的水平速度：不清的话物理每步还在按旧速度积分，会和顶推互相抵消。
        if (rb != null) rb.velocity = new Vector2(0f, rb.velocity.y);
        if (Mathf.Abs(deltaX) < 0.0001f) return;
        if (rb != null)
            rb.position = rb.position + new Vector2(deltaX, 0f);
        else
            transform.position = transform.position + new Vector3(deltaX, 0f, 0f);
    }

    void ApplyHitKnockback(UnitBase source, float distOverride = -1f)
    {
        if (source == null || _isDying) return;

        float dist;
        if (this is Monster victim)
        {
            // 【2026-11-16 主人拍板「精英和boss不会被普攻击退」】免退范围从「真 Boss」扩到「Boss + 精英」：
            // IsBossUnit || IsEliteWave（含贴图编号 ≥ BOSS_SPRITE_START 被误判成 _isBossUnit 的精英）。
            // 精英仍可被职业技冲锋顶退 —— 那条走 PushAlongX 位移，不经过这里。
            // 只影响位移：TakeDamage 已在前面扣完血，这里早退从不拦伤害。
            if (victim.IsBossUnit || victim.IsEliteWave) return;   // ② Boss / 精英 免普攻击退
            if (!source.isAlly) return;                            // 怪只吃我方的击退
            dist = GameConfig.KNOCKBACK_MONSTER;
        }
        else
        {
            // ③ 只有精英/Boss 怪打人才退（普通怪/敌方俇兵不退）
            if (!(source is Monster atk) || !(atk.IsBossUnit || atk.IsEliteWave)) return;
            dist = GameConfig.KNOCKBACK_ALLY;
        }

        // 2026-11-13 职业自带技能：只放大「普通怪被我方打」这一档的距离，
        // 精英/Boss 免退、节流、AI 避让与刚体同步全部沿用上面既有规则。
        if (distOverride > 0f) dist = distOverride;
        if (Time.time - _lastKnockbackAt < GameConfig.KNOCKBACK_RETRIGGER_INTERVAL) return;
        _lastKnockbackAt = Time.time;

        float dir = Mathf.Sign(transform.position.x - source.transform.position.x);
        if (Mathf.Abs(dir) < 0.5f) dir = -source.GetVfxFacingDir();
        if (Mathf.Abs(dir) < 0.5f) dir = 1f;
        // 受击 juice 的推挤协程会在结束时把逻辑体瞬移回受击前位置并清零速度，与真实击退互踩 → 先停掉
        if (_knockbackCo != null)
        {
            StopCoroutine(_knockbackCo);
            _knockbackCo = null;
        }
        StartCoroutine(KnockbackCo(dir, dist));
    }

    System.Collections.IEnumerator KnockbackCo(float dir, float dist)
    {
        if (_knockbackBusy) yield break;
        _knockbackBusy = true;
        // 【2026-11-06 二修「击退后僵住/玩家原地打中被击退的怪」】怪走速度通道，我方保持瞬移：
        // 怪是两级结构——逻辑体在 MonsterBody 父节点（Rigidbody2D 在这），可视/动画是它的子节点。
        // 直接写 transform（=可视子节点）物理永远不会回写，位移以「永久本地偏移」留在贴图上：
        // 人被推走了、逻辑体还在原地 → 玩家原地打中被击退的怪 / 怪自以为够得着不再往前追。
        // 写 rb.position 瞬移又与受击 juice 的回位瞬移（CoKnockback 末尾 root.position=start）互踩。
        // 改走与移动 AI 完全相同的通道：击退窗口内只写 rb.velocity 物理积分，逻辑=可视永远一致；
        // AI 侧用 _knockbackBusy 跳过追击/停步赋速（见 Monster.AI.RunForcedCombat / AdvanceTowardEnemies
        // / UnitBase.AI.TryHoldDuringAttack）。开打前把可视子节点一次性钉回逻辑体，清掉历史偏移。
        // 我方（transform 与 rb 同一节点）瞬移自洽，维持 2026-11-06 修「击退看不见」的原路径。
        if (this is Monster mon)
        {
            Transform bodyTf = mon.GetBodyTransform();
            if (bodyTf == null || rb == null)
            {
                _knockbackBusy = false;
                yield break;
            }
            transform.position = new Vector3(bodyTf.position.x, transform.position.y, transform.position.z);
            const float dur = GameConfig.KNOCKBACK_DURATION;
            float vx = dir * dist / dur;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                rb.velocity = new Vector2(vx, rb.velocity.y);
                yield return null;
            }
            rb.velocity = new Vector2(0f, rb.velocity.y);
            _knockbackBusy = false;
            yield break;
        }
        Vector3 start = transform.position;
        Vector3 end = start + new Vector3(dir * dist, 0f, 0f);
        const float dur2 = GameConfig.KNOCKBACK_DURATION;
        float t2 = 0f;
        while (t2 < 1f)
        {
            t2 += Time.deltaTime / dur2;
            Vector3 p = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t2)));
            transform.position = p;
            // 【2026-11-06 修「击退看不见」】所有战斗单位位移都由 Rigidbody2D 驱动（AI 每帧写 rb.velocity，
            // 物理每步用刚体位姿回写 transform），只写 transform 的击退位移一帧内就被物理打回原位。
            // 前科：CoKnockback 早就踩过同一坑、专门补了 SyncKnockbackRigidbody（UnitBase.Combat.cs）。
            // 这里必须把位移同步进刚体位姿才落得住；不碰 velocity，不打断移动 AI。
            if (rb != null)
                rb.position = new Vector2(p.x, rb.position.y);
            yield return null;
        }
        _knockbackBusy = false;
    }

    /// <summary>
    /// 【2026-11-16 主人「被重斩劈死的怪要有击退效果」】致死击退（仅重斩调用）。
    /// 现有 ApplyHitKnockback 在 TakeDamage 内先于 Die 起，但 Die() 会 rb.velocity=0 抹掉击退，
    /// juice 的推挤又是"推出去再弹回"→ 死怪几乎看不到位移。这里单开一条"位置直推"通道：
    /// 只推普通怪的 body（逻辑体，rb 在此），在死亡动画期间推完，不碰 rb.velocity/AI 锁；
    /// 精英/Boss 免退沿用全局规则；用 generation 计数防止回池复用后旧协程串位。
    /// </summary>
    public void ApplyDeathKnockback(float dir, float dist)
    {
        Monster mon = this as Monster;
        if (mon == null || mon.IsBossUnit || mon.IsEliteWave) return;
        Transform body = mon.GetBodyTransform();
        if (body == null || Mathf.Abs(dir) < 0.001f || dist <= 0f) return;
        int gen = ++_deathKnockbackGen;
        StartCoroutine(DeathKnockbackCo(gen, body, dir, dist));
    }

    System.Collections.IEnumerator DeathKnockbackCo(int gen, Transform body, float dir, float dist)
    {
        float dur = GameConfig.KNOCKBACK_DURATION;
        Vector3 start = body.position;
        Vector3 end = start + Vector3.right * (dir * dist);
        float t = 0f;
        while (t < dur)
        {
            if (gen != _deathKnockbackGen) yield break;   // 已回池复用 → 旧协程立即退出，绝不写新怪的位置
            t += Time.deltaTime;
            Vector3 p = Vector3.Lerp(start, end, Mathf.Clamp01(t / dur));
            body.position = p;
            if (rb != null) { rb.position = new Vector2(p.x, rb.position.y); rb.velocity = Vector2.zero; }
            yield return null;
        }
        if (gen == _deathKnockbackGen)
        {
            body.position = end;
            if (rb != null) { rb.position = new Vector2(end.x, rb.position.y); rb.velocity = Vector2.zero; }
        }
    }

    public System.Action<UnitBase, float, bool> OnAttack;
    public System.Action<UnitBase> OnDead;
}
