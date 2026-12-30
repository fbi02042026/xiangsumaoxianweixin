using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ????Monstersmoban ???????? + ??????????MonsterBody ??????????
/// ????
///   MonsterBody????Rigidbody2D??????
///   ??? Visual / Monstersmoban?Animator?HPBar?Monsters ???beattack/fire??
/// 拆分（2026-10-17 纯位移、无逻辑改动）：
///   Monster.AI.cs（入场走位/索敌/交战）、Monster.Init.cs（出生/贴图/锚点/光环）、
///   Monster.Skills.cs（主动技能/攻击风格）、Monster.Boss.cs（二阶段/狂暴）、
///   Monster.Visual.cs（血条/排序/足印/阴影）、Monster.StackLabel.cs（叠怪标签）
/// </summary>
public partial class Monster : UnitBase
{
    public float goldDrop;
    public int expDrop;
    public MonsterConfig config;
    private int _chapter;

    Transform _bodyRoot;
    /// <summary>
    /// 【2026-11-10 空中单位浮空】脚下阴影的「贴地基线」（本地 y）。
    /// 首次 ApplyAirHoverOffset 时记录（NaN = 未记录），之后每次按
    /// 基线 − 本体上抬的世界位移 ÷ 阴影父链缩放 补偿（2026-11-15 修正口径），
    /// 保证池化复用多次 Init 不累积偏移。NaN 判定用 float.IsNaN。
    /// </summary>
    float _airShadowBaseY = float.NaN;
    /// <summary>
    /// 【2026-11-20 漂浮缓动】空中怪 Visual 根的 hover 基线（local y，NaN=陆地怪不飘）。
    /// 每帧在 LateUpdate 写 基线 + sin*幅度；影子用基线反补偿、判定走 _bodyRoot，都不跟浮动。
    /// </summary>
    float _airHoverBobBaseY = float.NaN;
    /// <summary>漂浮振幅（local 单位，由世界振幅÷根缩放得到，各体型视觉一致）。</summary>
    float _airHoverBobAmpLocal;
    /// <summary>漂浮相位（按实例 id 错开，避免全场同步起伏）。</summary>
    float _airHoverBobPhase;
    Transform _visualRoot;

    /// <summary>???????? Body????Body ?????????/summary>
    public Transform GetBodyTransform() => _bodyRoot != null ? _bodyRoot : transform;
    Transform MoveRoot => GetBodyTransform();
    protected override Transform LaneMoveTransform => GetBodyTransform();

    protected override void Awake()
    {
        // ????????????? ?4+????0.5 ??????????????????
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
        hitPointOffset = new Vector3(0f, 0.55f / rootAbs, 0f);
        firePointOffset = new Vector3(-0.08f / rootAbs, 0.55f / rootAbs, 0f);

        base.Awake();
        isAlly = false;
        // 2D Pixel RPG Monster Pack ??????
        spriteDefaultFacesRight = false;

        // ????????Rigidbody2D??????
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0;
            rb.freezeRotation = true;
        }

        // SpriteRenderer ??"Monsters" ????
        if (sr == null)
        {
            Transform monstersChild = transform.Find("Monsters");
            if (monstersChild != null)
                sr = monstersChild.GetComponent<SpriteRenderer>();
        }

        // ??????????SpriteRenderer ???
        FindHPBar();
    }

    private MonsterAttackStyle _attackStyle = MonsterAttackStyle.Melee;

    private bool _isBossUnit;
    private bool _eliteWave;
    // 2026-09-26 主人拍板：本怪物是魔法型(true)还是物理型(false)，攻击/防御二选一不混搭。
    // 该值在 Init 时按 monster_attack_style.csv 的 magicChance 掷骰一次后固定，终身不变。
    private bool _isMagicType;
    /// <summary>本怪物随机判定出的物理/魔法类型（Init 掷一次后固定）。供掉落按类型区分时读取。</summary>
    public bool IsMagicType => _isMagicType;
    bool _eliteGlass;

    public bool IsBossUnit => _isBossUnit;
    public bool IsEliteWave => _eliteWave;
    public bool IsEliteGlass => _eliteGlass;

    /// <summary>
    /// 是否魔法伤害单位（主人 2026-09-26 口径）：法球（MonsterAttackStyle.Ranged）打的是魔法伤害，
    /// 走目标的魔法防御；近战 / 弓走物理防御。小怪、精英、Boss 一视同仁 ——
    /// 主人明确「不止小怪，精英和 Boss 也是魔法伤害的单位」。
    /// </summary>
    // 2026-09-26 主人拍板：伤害类型随「随机判定出的物理/魔法类型」走（与属性路由一致），不再看 style。
    // 【2026-10-19 主人拍板「Boss 只许一种攻击方式」】贴脸挥砍兜底已删，_swingStyle 恒等于表 style，
    // 魔法型必然是远程，不存在「挥砍刀光配魔法型」的情况，原 修C 的 Boss 物理结算例外随之删除。
    public override bool IsMagicDamageDealer()
    {
        return _isMagicType;
    }

    /// <summary>2026-09-26 主人拍板：魔法型取魔攻、物理型取物攻（技能 / 阶段技结算用，避免魔法怪 Attack=0 导致技能打不出伤害）。</summary>
    float GetMainAttackStat()
    {
        return _isMagicType ? attr.GetAttr(AttrType.MagicAttack) : attr.GetAttr(AttrType.Attack);
    }

    public override void TakeDamage(float damage, bool isCrit, bool ignoreDefense = false, bool showHitVfx = true, int hitVfxFacing = 0, UnitBase source = null, bool suppressDamageText = false, float knockbackDistanceOverride = -1f)
    {
        // V6 词缀「铁壁」：减伤在扣血之前生效。
        // 【2026-12-22 主人拍板】铁壁改一次性「举盾 → 破盾 → 破防窗口」：窗口内减伤失效且受伤 ×VulnMul；
        // 盾在减伤之后、扣血之前吃伤害（盾量 = MaxHp × 50%，破盾飘「盾破！」+ 红警染色 3 秒）。
        var affix = MonsterAffix.Get(this);
        float inDamage = damage;
        // 【2026-12-22 物免】伤害类型分流：魔法伤害不吃物免（与 DamageFormula 的物魔分流同口径）
        bool magicHit = source != null && source.IsMagicDamageDealer();
        if (affix != null && affix.Has(MonsterAffixId.Bulwark))
        {
            if (affix.IsVulnerableWindow)
                inDamage = damage * affix.VulnDamageMul;
            else
            {
                if (affix.DamageTakenMul > 0f && !Mathf.Approximately(affix.DamageTakenMul, 1f))
                    inDamage = damage * affix.DamageTakenMul;
                // 【2026-12-27 主人「盾可抵抗伤害 无论法术还是物理」「打到护盾要有护盾两个字，要不怎么知道为什么是1」】
                // 铁壁护盾物法通吃：先由盾吸收；盾吃掉的部分飘「护盾 -X」（盾破当帧由 OnShieldBroken 飘「盾破！」）。
                // 盾把本次伤害全吃掉时不再走 base.TakeDamage —— 0 伤害会被 FinalHit 的 MinDamage 钳成 1，
                // 飘出「1」并白扣 1 血。
                if (affix.ShieldHp > 0f)
                {
                    float beforeAbsorb = inDamage;
                    inDamage = affix.AbsorbShield(inDamage);
                    float absorbed = beforeAbsorb - inDamage;
                    if (absorbed > 0f && affix.ShieldHp > 0f)
                        DamageTextSystem.Instance?.SpawnCustomText(GetHitPosition(), "护盾 -" + Mathf.RoundToInt(absorbed), victimIsAlly: false, forceUp: true);
                    if (inDamage <= 0f)
                        return;
                }
            }
        }
        else if (affix != null && affix.DamageTakenMul > 0f && !Mathf.Approximately(affix.DamageTakenMul, 1f))
            inDamage = damage * affix.DamageTakenMul;
        // 【2026-12-22 物免】物理伤害近乎免疫（魔法全额打；铁壁盾/减伤先走，上层已结算）
        if (affix != null && affix.Has(MonsterAffixId.ArmorPierce) && !magicHit)
            inDamage *= affix.ArmorPierceTakenMul;

        // 天赋「精英猎手」：玩家侧对精英 / Boss 的伤害加成
        if (source != null && !(source is Monster) && (_isBossUnit || _eliteWave))
        {
            float bonus = source.attr != null ? source.attr.GetAttr(AttrType.EliteDamage) : 0f;
            if (bonus > 0f) inDamage *= (1f + bonus);
        }

        base.TakeDamage(inDamage, isCrit, ignoreDefense, showHitVfx, hitVfxFacing, source, suppressDamageText, knockbackDistanceOverride);

        // V6 词缀「荆棘」：打我的人按比例吃回一点伤害。
        // 这里不区分攻击者是近战还是远程 —— 用一个「攻击者类型」判定既不可靠也会让词缀显得随机，
        // 统一反弹更好懂。source 传 null 是必须的：否则会弹回来源、形成互弹死循环。
        // 【2026-11-01 主人拍板】引导局跳过反弹：演出判死 999999 会被按比例弹回塔克、
        // 钳到 1 滴血（主人实机复现「打完 boss 塔克瞬间 1 血」），开关真源在 TutorialRules。
        if (affix != null && affix.ThornsRatio > 0f && source != null && !source.isDead
            && !TutorialRules.Current.SuppressThornsReflect)
        {
            float back = inDamage * affix.ThornsRatio;
            if (back >= 1f)
            {
                source.TakeDamage(back, false, true, true, 0, null);
                // 【2026-10-26 词缀怪】玩家侧挨了反伤 → 吐槽「为啥打他一下我疼一下」（每关一次）
                MonsterAffixBanter.OnThornsReflected(source);
            }
        }

        if (isDead)
        {
            // V6 词缀「分裂」：死亡时分裂出残血小怪
            if (affix != null) affix.NotifyDead();
            return;
        }

        BattleBossHpBar.RefreshFromField();
        // 【2026-10-20】二阶段触发挪到 Update 每帧重查（TryBeginEnrage 同口径）：
        // 血量跨线时若正在放技能预警，旧版当场置位却不起手会永久丢切换；现在预警结束的下一帧自动补起手
        TryBeginEnrage();
    }

    protected override void Update()
    {
        // 【2026-12-25】眩晕打断普攻前摇：读条中被控不再「醒来照砍」
        if (IsStunned && _windupUntil > 0f) CancelBasicAttackWindup();
        // 狂暴重判定：存档恢复后本帧按当前血量立即进入（不持久化，重建即重置）
        if (!isDead && _isBossUnit) TryBeginEnrage();
        // 【2026-10-20 修复「Boss 打到一半僵直」】二阶段切换每帧重查：预警中跨线不置位、解警后补起手
        if (!isDead && _isBossUnit) TryBeginBossPhase2();
        if (!isDead && _canUseActiveSkill)
        {
            _skillCooldown -= Time.deltaTime;
            // 【2026-11-24】眩晕打断读条：被眩晕时若正在攒槽（_hpSkillCharging 或时间充能 _skillEnergy>0），
            // 立刻清零作废并进冷却惩罚 —— 与 UnitBase.ApplyStun 停 AI 同口径，让现有眩晕（PS004 暴击等）也能断读条。
            // 必须放在 base.Update（基类 IsStunned 早返回）之前，否则眩晕帧进不到这里。
            if (IsStunned && (_hpSkillCharging || _skillEnergy > 0.001f))
                TryInterruptCast();
            // 【2026-11-16 主人拍板】精英/Boss 不再按时间攒槽：改由血量档位触发（UpdateHpTriggeredSkill）。
            // 满足「满血进场不放、掉 20% 放一次、放完走 CD、CD 后等下一次掉血」；
            // 普通小怪（含远程 0.88 起步槽）仍按时间攒，逐字不变。
            if (_isBossUnit || _eliteWave)
            {
                // 【2026-11-16 主人「血量触发 → 走 CD → 再等血量触发，攒槽期间停手、要有进度条」】
                // 没在攒槽就看血量档位（到点启动一次）；正在攒就把槽涨上去（头顶条在这一段可见）。
                if (_hpSkillCharging) AdvanceHpSkillCharge(Time.deltaTime);
                else UpdateHpTriggeredSkill();
            }
            else
            {
                // 【2026-11-15 全局口径】普通小怪：入场走位 / 剧情前置暂停 / 对白冻场期间不攒槽，
                // 走到交战位、UnitsCanAct 且不在入场放行窗后才开始攒。精英/Boss 已改走血量触发，不经过这里。
                bool holdSkillCharge = ShouldHoldSkillCharge(BattleManager.Instance, _eliteWave, _isBossUnit);
                if (_skillCooldown <= 0f && !holdSkillCharge)
                    _skillEnergy = Mathf.Min(1f, _skillEnergy + Time.deltaTime * (1f / 3f));   // 【2026-11-16 主人】与血量触发同节奏：3 秒攒满
            }
            // 【2026-11-16 主人「条和圈时间一致了，但 boss 还会卡一会才砸地」】
            // 槽/圈满当帧就砸：Attack 只在 AI 判定「够得着」时才被调用，玩家一直跑时
            // Boss 会先追人、圈满还悬着 —— 这里不等贴身，满即落。
            // 内部只认已铺圈的近战精英/Boss，远程与普通小怪（_hpChargeDisc 恒 null）原样走 Attack。
            if (_skillEnergy >= 0.999f) TryReleaseChargedSkill();
        }
        base.Update();
        TickMoveAnimSpeed();   // 【2026-12-30】走路脚频按实际速度联动（见 Monster.AI.cs），修「怪一边加速一边滑步」
    }

    protected override void Attack(UnitBase target)
    {
        if (_skillTelegraphing) return;
        if (BattleManager.Instance != null
            && (!BattleManager.Instance.UnitsCanAct || BattleManager.Instance.AllowMonsterMapEnter))
            return;

        // 【2026-11-16 主人拍板「攒槽期间还是停手」】精英/Boss 的血量触发攒槽窗口内不出手：
        // 从启动攒槽到槽满这一段，玩家能看头顶进度条、也能安心输出；槽满当帧就转去放招，不拖。
        // 只认 _hpSkillCharging（只有精英/Boss 会置位），普通小怪与普攻充能口径逐字不变。
        if ((_isBossUnit || _eliteWave) && _hpSkillCharging && _skillEnergy < 0.99f)
        {
            attackCd = 0.2f;   // 留一点重试间隔，避免每帧重新冲进 Attack
            return;
        }

        _swingStyle = ResolveSwingStyle(target);

        if (_canUseActiveSkill && _skillEnergy >= 0.99f && !string.IsNullOrEmpty(_skillId))
        {
            if (_skillTelegraphing) return;
            UseActiveSkill(target);
            attackCd = GetAttackCooldown();
            return;
        }

        base.Attack(target);
        // 【2026-12-22 扩充词条】毒雾/嘲讽攻击命中钩子（base.Attack 结算完伤害后触发）
        MonsterAffix.Get(this)?.OnAttackHit(target);
        // 技能冷却中不靠普攻充能，避免刚放完技能立刻叠满
        // 【2026-11-16 主人拍板】精英/Boss 只认血量触发，普攻不再充能 —— 否则打 7 下就自己攒满，
        // 又变回「按时间/按出手攒槽」的老口径。普通小怪逐字不变。
        if (_canUseActiveSkill && _skillCooldown <= 0f && !(_isBossUnit || _eliteWave))
            _skillEnergy = Mathf.Min(1f, _skillEnergy + 0.15f);
    }

    /// <summary>
    /// 怪物朝向：翻转 Visual 整棵预制体（fire/beattack 一起镜像），血条在 Body 平级不参与翻转。
    /// spriteDefaultFacesRight=false：朝右(dir&gt;0) 时 scale.x 取负。
    /// </summary>
    private int _lastAppliedDir = 0;

    public override Transform GetFlipRoot()
    {
        if (unitAnim != null && (unitAnim.IsProceduralAnim || unitAnim.UsesFlipXFacing)) return null;
        return _visualRoot != null ? _visualRoot : transform;
    }

    protected override void ApplyFacing(int dir)
    {
        if (dir == 0) return;

        Transform flipRoot = _visualRoot != null ? _visualRoot : transform;
        Vector3 scale = flipRoot.localScale;
        float absX = Mathf.Abs(scale.x);
        if (absX < 0.0001f) absX = 1f;

        if (spriteDefaultFacesRight)
            scale.x = dir > 0 ? absX : -absX;
        else
            scale.x = dir > 0 ? -absX : absX;

        flipRoot.localScale = scale;
        if (sr != null)
            sr.flipX = false;

        if (dir != _lastAppliedDir)
            _lastAppliedDir = dir;
    }

    /// <summary>???????</summary>
    public override Vector3 GetFirePosition()
    {
        Transform fire = firePoint != null ? firePoint : transform.Find("fire");
        if (fire != null)
        {
            // ????????????????????????????????
            Vector3 fw = fire.position;
            float centerX = transform.position.x;
            float absX = Mathf.Abs(fw.x - centerX);
            if (absX < 0.05f) absX = 0.35f;
            float y = hitPoint != null ? hitPoint.position.y : fw.y;
            return new Vector3(centerX + (facingDir < 0 ? -absX : absX), y, transform.position.z);
        }
        Vector3 off = firePointOffset;
        float fy = hitPoint != null ? hitPoint.position.y : transform.position.y + off.y;
        return new Vector3(transform.position.x + off.x * facingDir, fy, transform.position.z);
    }

    /// <summary>叠怪数字等仍用旧 Sprite 血条时才需要；现用 MonsterHealthBar 时可忽略。</summary>
    protected void LateUpdate()
    {
        // 【2026-11-20 主人「空中怪站立和行走加上下的缓动表示漂浮」】
        // 只动 Visual 根 y（基线 + 正弦），站立/行走/受击都自然带着飘；判定根 _bodyRoot 与影子不动。
        // 相位按实例 id 错开，避免整屏怪齐刷刷一起起伏。陆地怪基线 NaN，直接跳过。
        if (!float.IsNaN(_airHoverBobBaseY))
        {
            float bob = Mathf.Sin(Time.time * GameConfig.MONSTER_AIR_BOB_SPEED + _airHoverBobPhase)
                        * _airHoverBobAmpLocal;
            float y = _airHoverBobBaseY + bob;
            if (Mathf.Abs(transform.localPosition.y - y) > 0.0001f)
                transform.localPosition = new Vector3(transform.localPosition.x, y, transform.localPosition.z);
        }

        SyncSkillChargeBar();   // 【2026-11-14】头顶充能条：只给精英/Boss，普通小怪无节点
        if (_stackLabelRoot != null && _stackLabelRoot.gameObject.activeSelf)
            RefreshStackLabelLayout();

        if (_worldHpBar != null) return;
        if (_hpBarFill != null && _hpBarRoot != null && _hpBarRoot.gameObject.activeSelf)
        {
            float maxHp = attr.GetAttr(AttrType.MaxHp);
            float ratio = maxHp > 0 ? currentHp / maxHp : 0;
            float clamped = Mathf.Clamp01(ratio);
            var fillT = _hpBarFill.transform;
            float w = Mathf.Max(0.01f, _hpBarFillBaseWidth);
            fillT.localScale = new Vector3(clamped, 1f, 1f);
            // ??????????????
            fillT.localPosition = new Vector3(-w * 0.5f * (1f - clamped), 0f, 0f);
        }
    }

    protected override void Die(bool isCritKill = false)
    {
        // 【2026-11-24 修「跳跃中死亡飘在空中」】跳跃协程（CoEliteLeapArc）用 SetWorldPosition 手动把 MoveRoot
        // 移到抛物线高点，死亡时协程虽因 isDead 检查 yield break 退出，但位置还悬着没落地 → 拉回 FootY；
        // 同理瞬移遁走（_teleporting）也是空中位移。预警蓄力（_skillTelegraphing）期间 body 被压扁，scale 也要还原。
        if (_leaping || _teleporting)
        {
            var body = MoveRoot;
            if (body != null)
                GameConfig.SetWorldPosition(body, new Vector3(body.position.x, FootY, body.position.z));
        }
        if ((_skillTelegraphing || _bossPhaseShiftBusy) && MoveRoot != null)
            MoveRoot.localScale = Vector3.one;

        if (_hpBarRoot != null)
            _hpBarRoot.gameObject.SetActive(false);
        if (_worldHpBar != null)
            _worldHpBar.gameObject.SetActive(false);

        HideStackLabel();
        HideAffixHeadLabel();   // 【2026-11-05】死亡同步藏头顶词条（同叠怪标签口径）
        // 【2026-12-25】小队战术：收掉前摇预警 + 通知附近普通怪惊慌后撤（07）
        CancelBasicAttackWindup();
        MonsterSquadAI.NotifyMonsterDied(this);
        base.Die(isCritKill);
        BattleBossHpBar.RefreshFromField();
    }

    public override void ResetForReuse()
    {
        CollapseBodyRootForPool();
        base.ResetForReuse();
        // 【2026-10-26 词缀怪】回池重置词缀：池化怪复用，旧词缀（表定/掷骰）与染色
        // 不清会把「铁壁+40% 染色」带到下一只毫不相干的怪身上。
        // 只 ResetState 不 Destroy —— Destroy 延迟到帧末，同帧 Init 的挂词缀路径会误判「已挂」。
        var oldAffix = GetComponent<MonsterAffix>();
        if (oldAffix != null)
            oldAffix.ResetState();
        _lastAppliedDir = 0;
        _isEnteringMap = false;
        _enterAtPauseStop = false;
        _enraged = false;
        TierValue = MonsterTier.Normal;   // 【2026-12-29】回池清层级（视觉分档用），防下一只复用串档
        // 【2026-11-24】回池恢复狂暴体型放大：避免下一只复用的怪残留 1.3 倍
        if (_enrageScaleApplied && MoveRoot != null)
        {
            MoveRoot.localScale = _enrageBaseScale;
            _enrageScaleApplied = false;
        }
        // 【2026-12-18】回池清狂暴染红（与上面放大同一复位口）：统一回白，
        // 与词缀 ClearAffixTint 同终点，无论谁先执行都不会让下一只复用怪残留红皮
        if (_enrageTintApplied)
        {
            if (sr != null) sr.color = Color.white;
            if (unitAnim != null) unitAnim.SetProcBaseColor(Color.white);
            _enrageTintApplied = false;
        }
        _forcedTarget = null;
        HideHealthBarForReuse();
        _worldHpBar = null;
        HideStackLabel();
        HideAffixHeadLabel();   // 【2026-11-05】回池同步藏头顶词条（旧词缀不带到下一只）
        // 【2026-10-16】回池关掉精英光环：下一只从池里复用的可能是普通怪（显隐唯一出口见 ApplyEliteRingVisible）
        ApplyEliteRingVisible(false);
        // 【2026-12-18 悬赏狂潮】清客串悬赏身份/金币皮/赏金，防池化复用串到下一只普通怪
        ClearBountyRuntimeFields();
        // 【2026-12-25】小队战术：清前摇/令牌/情绪/喊话状态（池化复用不串场）
        ResetTacticsState();
    }

    /// <summary>
    /// 【2026-10-26 词缀怪】词缀染色：本体精灵着色 + 同步程序化闪白的还原基准。
    /// 不做的话第一下受击闪白结束后会还原成白色，染色当场被洗掉（基准色机制见 UnitAnimation.EnsureProcBase）。
    /// </summary>
    public void ApplyAffixTint(Color tint)
    {
        if (sr == null) return;
        Color c = Color.Lerp(Color.white, tint, 0.4f);
        sr.color = c;
        if (unitAnim != null) unitAnim.SetProcBaseColor(c);
    }

    /// <summary>【2026-10-26 词缀怪】回池清染色（与 ResetForReuse 的拆词缀配套）。</summary>
    public void ClearAffixTint()
    {
        if (sr == null) return;
        sr.color = Color.white;
        if (unitAnim != null) unitAnim.SetProcBaseColor(Color.white);
    }

    /// <summary>??MonsterBody ??????RB ??Body???? Visual ?????????/summary>
    void EnsureBodyRoot()
    {
        if (_bodyRoot != null) return;

        var parentBody = transform.parent != null ? transform.parent.GetComponent<MonsterBodyRoot>() : null;
        if (parentBody != null)
        {
            _bodyRoot = parentBody.transform;
            _visualRoot = transform;
            rb = _bodyRoot.GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = _bodyRoot.gameObject.AddComponent<Rigidbody2D>();
                rb.gravityScale = 0;
                rb.freezeRotation = true;
            }
            return;
        }

        _visualRoot = transform;
        Transform sceneParent = transform.parent;
        Vector3 worldPos = transform.position;

        var bodyGo = new GameObject("MonsterBody");
        bodyGo.transform.SetParent(sceneParent, false);
        bodyGo.transform.position = worldPos;
        bodyGo.transform.rotation = transform.rotation;
        bodyGo.transform.localScale = Vector3.one;
        bodyGo.AddComponent<MonsterBodyRoot>();

        var bodyRb = bodyGo.AddComponent<Rigidbody2D>();
        bodyRb.gravityScale = 0;
        bodyRb.freezeRotation = true;
        if (rb != null)
        {
            bodyRb.velocity = rb.velocity;
            Destroy(rb);
        }
        rb = bodyRb;

        transform.SetParent(bodyGo.transform, true);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
        ApplyMonsterVisualScaleRules();

        _bodyRoot = bodyGo.transform;
    }

    void CollapseBodyRootForPool()
    {
        if (_bodyRoot == null) return;
        Transform poolParent = PoolManager.Instance != null ? PoolManager.Instance.transform : null;
        transform.SetParent(poolParent, false);
        if (_bodyRoot != null)
            Destroy(_bodyRoot.gameObject);
        _bodyRoot = null;
        _visualRoot = null;
    }
}
