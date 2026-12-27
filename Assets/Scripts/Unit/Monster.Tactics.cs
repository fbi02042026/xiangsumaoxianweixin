using UnityEngine;

// 怪物单位 partial —— 2026-12-25 新增
// 职责：怪物小队战术 AI 的「单位侧」实现（协调器见 Combat/MonsterSquadAI.cs）：
//   01/02/04 外围徘徊 + 分离排斥 + 站距/侧翼；03/06 普攻前摇（快刀/重刀）与头顶预警；
//   07 情绪后撤（惊慌 / 残血）；05 喊话钩子；令牌/场次状态懒重置。
// 只对「正式战斗里的普通怪物」生效；引导局 / 精英 / Boss 全走原逻辑（CanEngage / IsSquadBattle 兜底）。
public partial class Monster
{
    // ===== 令牌 / 场次状态 =====
    internal bool SquadHasToken { get; private set; }
    internal int TacticsGen { get; private set; }

    internal void SquadSetToken(bool on) => SquadHasToken = on;

    // ===== 情绪后撤（07）=====
    float _panicUntil;
    float _selfRetreatUntil;
    float _selfRetreatCd;

    internal bool IsRetreating => Time.time < _panicUntil || Time.time < _selfRetreatUntil;

    // ===== 04 被普攻还手（临时还手窗口，不吃令牌位）=====
    float _revengeUntil;

    /// <summary>被普攻命中后的短时还手窗口内：CanEngage 放行，可正常走位/读条/出刀。</summary>
    internal bool SquadRevengeActive => Time.time < _revengeUntil;

    /// <summary>开启/刷新还手窗口（不缩短已有窗口）。</summary>
    internal void SquadGrantRevenge(float seconds)
    {
        float until = Time.time + seconds;
        if (_revengeUntil < until) _revengeUntil = until;
    }

    /// <summary>同伴阵亡惊慌：后撤一小段（不叠加刷新成超长）。</summary>
    internal void SquadBeginPanic(float seconds)
    {
        float until = Time.time + seconds;
        if (_panicUntil < until) _panicUntil = until;
        // 【2026-12-25】惊慌后撤即作废未结算的普攻前摇（否则会带着「!!」后撤、撤完凭空结算）
        CancelBasicAttackWindup();
    }

    // ===== 普攻前摇（03 装瞎延迟 / 06 快慢刀）=====
    float _windupUntil;
    UnitBase _windupTarget;
    float _windupHitMul = 1f;
    int _attackCounter;

    // 外围徘徊（05 喊话去重）
    float _hoverSince;
    bool _squadWaitSaid;
    // 近战外围前进迟滞（2026-12-27 晚）：true = 正在压上，压到环位才停；false = 站定，被推开 0.15 以上才再迈步
    bool _squadHoverAdvancing;

    /// <summary>换场次懒重置：池化怪跨场次复用时把前摇/令牌/情绪/喊话状态清干净（不依赖 Init 改动）。</summary>
    internal void EnsureTacticsGen()
    {
        if (TacticsGen != MonsterSquadAI.Generation) ResetTacticsState();
    }

    /// <summary>重置全部战术状态（回池 ResetForReuse 与换场次共用）。</summary>
    void ResetTacticsState()
    {
        CancelBasicAttackWindup();
        SquadHasToken = false;
        _attackCounter = 0;
        _panicUntil = 0f;
        _selfRetreatUntil = 0f;
        _selfRetreatCd = 0f;
        _revengeUntil = 0f;
        _hoverSince = 0f;
        _squadWaitSaid = false;
        _squadHoverAdvancing = false;
        TacticsGen = MonsterSquadAI.Generation;
    }

    // ============================================================
    // 07 情绪反应：惊慌 / 残血后撤（远离目标、保持面向目标，不转身）
    // ============================================================
    bool TryRunEmotionalRetreat(UnitBase tgt)
    {
        if (tgt == null || _isBossUnit || _eliteWave) return false;
        if (!MonsterSquadAI.IsSquadBattle()) return false;
        // 【2026-12-27 晚】只剩 ≤2 只普通怪时不再残血后撤/惊慌后撤：末段直接站住打完，不来回晃。
        if (MonsterSquadAI.CountAliveOrdinaryMonsters() <= 2) return false;

        if (IsRetreating)
        {
            DriveRetreat(tgt);
            return true;
        }
        // 自身残血：后撤一次（带冷却），让玩家看到「怪也怕死」
        if (Time.time >= _selfRetreatCd && attr != null)
        {
            float maxHp = attr.GetAttr(AttrType.MaxHp);
            if (maxHp > 0f && currentHp / maxHp <= GameConfig.MONSTER_SQUAD_SELF_RETREAT_HP_RATIO)
            {
                // 【2026-12-25】残血后撤即作废未结算的普攻前摇（与惊慌同口径）
                CancelBasicAttackWindup();
                _selfRetreatUntil = Time.time + GameConfig.MONSTER_SQUAD_SELF_RETREAT_SEC;
                _selfRetreatCd = Time.time + GameConfig.MONSTER_SQUAD_SELF_RETREAT_CD;
                DriveRetreat(tgt);
                return true;
            }
        }
        return false;
    }

    void DriveRetreat(UnitBase tgt)
    {
        float away = GetCombatX(this) >= GetCombatX(tgt) ? 1f : -1f;
        // 【2026-12-25】逃跑移速加快 20%（0.9 × FLEE_SPEED_MUL = 1.08 × MoveSpeed）
        float spd = attr.GetAttr(AttrType.MoveSpeed) * 0.9f * GameConfig.MONSTER_SQUAD_FLEE_SPEED_MUL;
        if (rb != null) rb.velocity = new Vector2(away * spd, rb.velocity.y);
        FaceToward(tgt);
        if (unitAnim != null) unitAnim.SetMove(true, facingDir);
        ApplyLaneY(Time.deltaTime);
        // 【2026-12-25】撤退出屏即消失（防被一路推出战场/拖出镜头）
        TryVanishIfRetreatOffScreen();
    }

    /// <summary>
    /// 【2026-12-25】撤退/后退出屏 → 静默退场（不算击杀、不掉落、不触发喊话与惊慌）。
    /// 只对正式战斗（非引导）的普通怪生效；撤退路径只有 DriveRetreat（07 情绪后撤）与 RunSquadHover 的后退分支。
    /// 判定用实际相机可视半宽（cam.orthographicSize × aspect）+ 屏外余量：整只完全出屏才判，贴边/跟镜滞后不误杀。
    /// </summary>
    bool TryVanishIfRetreatOffScreen()
    {
        if (isDead || _isBossUnit || _eliteWave) return false;
        if (!MonsterSquadAI.IsSquadBattle()) return false;
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return false;
        float halfW = cam.orthographicSize * Mathf.Max(0.2f, cam.aspect);
        float cx = cam.transform.position.x;
        float margin = GameConfig.MONSTER_SQUAD_RETREAT_OFFSCREEN_MARGIN;
        float x = GetCombatX(this);
        if (x >= cx - halfW - margin && x <= cx + halfW + margin) return false;
        var bm = BattleManager.Instance;
        if (bm == null) return false;
        bm.DespawnMonsterSilently(this);
        return true;
    }

    // ============================================================
    // 01/02/04 外围待命：近战上前包围（分翼分排）、远程保持距离并上下分散
    //   2026-12-27 主人：「敌人的移动怎么都是一致的 往前都往前往后都往后没有包围 上前什么的
    //   近战应该上前包围 远程应该分散」。旧版不分兵种全部一路压到 0.6 同一站距 → 全叠成一坨。
    //   现在按兵种分开：近战围到目标身前环位（上下两翼 + 后排，只前进不后退，守 12-26「怪要往前进」红线）；
    //   远程吊在自身射程外一点并按槽位铺开到不同车道/后排，主角逼近才后撤；行进速度按 InstanceID 抖动不再齐步。
    // ============================================================
    void RunSquadHover(UnitBase tgt)
    {
        if (tgt == null) return;
        if (IsRangedStyle) RunSquadRangedHover(tgt);
        else RunSquadMeleeHover(tgt);

        // 05 假装交流：刚被挤到外围待命的怪偶尔喊一句（纯演出，不改任何走位/出手逻辑）
        if (!_squadWaitSaid)
        {
            if (_hoverSince <= 0f) _hoverSince = Time.time;
            else if (Time.time - _hoverSince > 1.1f)
            {
                if (MonsterSquadAI.TrySayWait(this))
                    _squadWaitSaid = true;
                else if (MonsterSquadAI.WaitSaid)
                    _squadWaitSaid = true;          // 别的怪已经喊过，本怪不再试
                else
                    _hoverSince = Time.time;        // 气泡忙/冷却中：隔 1.1s 再试
            }
        }
    }

    /// <summary>近战普通怪并道：在出手车道闸（MELEE_LANE_ALIGN_TOL=0.22）内按槽位上下错开，
    /// 全员上前打时散成小扇形、不叠成一坨。偏移量 ≤0.18 保证错开后仍满足 IsMeleeLaneAligned 能出手；
    /// 精英/Boss/引导局仍走原 AdjustLaneTowardTarget。
    /// 【2026-12-27 晚 主人「不要来回晃，可以上前打然后分散点也行」】</summary>
    internal void AdjustSquadMeleeLane(UnitBase tgt, float dt)
    {
        if (tgt == null || attr == null) return;
        if (_isBossUnit || _eliteWave || !MonsterSquadAI.IsSquadBattle())
        {
            AdjustLaneTowardTarget(tgt, dt);
            return;
        }
        float moveSpd = attr.GetAttr(AttrType.MoveSpeed);
        float laneSpeed = moveSpd * 0.85f;
        // 锚在目标实际站位车道（不是扣掉目标容错偏移的基准线）：出手闸比的是两者实际车道差，
        // 扣掉目标自身的 LaneAlignBiasY 会让偏移叠出 0.22 闸门，出现「散开后打不到」。
        float tgtLane = tgt.GetWorldLaneOffset();
        int rank = SquadRankOnSide(tgt, false);
        float off = SquadMeleeAttackLaneOffsets[rank % SquadMeleeAttackLaneOffsets.Length];
        float want = BattleLaneBounds.ClampLaneOffset(tgtLane + off);
        SetLaneY(Mathf.MoveTowards(LaneY, want, laneSpeed * GameConfig.LANE_ALIGN_SPEED_MUL * dt));
    }

    // 近战出手槽位（相对目标车道）：正中 / 下翼 / 上翼 / 内下 / 内上，最大 ±0.18 < 出手闸 0.22
    static readonly float[] SquadMeleeAttackLaneOffsets = { 0f, -0.18f, 0.18f, -0.09f, 0.09f };

    /// <summary>近战无令牌：压到目标身前的环位（上下两翼 + 后排）。只前进不后退（12-26「怪要往前进」红线）。
    /// 【2026-12-27 晚】去掉了每帧叠加的分离推力（槽位本身已把同排怪分开，推力叠在槽位上会让怪在目标车道上下抖），
    /// 并给「前进/站定」加迟滞（走就走到环位、离环位 0.15 以上才再迈步），不再在阈值上反复切走路/站立。
    /// 【2026-12-27 晚二改】CanEngage 已恒放行（不再用令牌把怪挡在外围待命），本方法保留作回滚/备选，正常战斗不会走到。</summary>
    void RunSquadMeleeHover(UnitBase tgt)
    {
        FaceToward(tgt);
        float tx = GetCombatX(tgt);
        float myX = GetCombatX(this);
        float dist = Mathf.Abs(myX - tx);
        float side = myX >= tx ? 1f : -1f;

        int rank = SquadRankOnSide(tgt, false);
        // 每 3 只排满一排（下翼 / 上翼 / 正面），每往后一排再退 RANK_GAP
        float laneDelta = SquadMeleeLaneSlot[rank % SquadMeleeLaneSlot.Length] * GameConfig.MONSTER_SQUAD_MELEE_FLANK_LANE;
        float extraGap = ((rank + 1) / 3) * GameConfig.MONSTER_SQUAD_SLOT_RANK_GAP;
        float standoff = GetEffectiveAttackRange() + GameConfig.MONSTER_SQUAD_MELEE_RING_PAD + extraGap;
        float spd = attr.GetAttr(AttrType.MoveSpeed) * GameConfig.MONSTER_SQUAD_HOVER_SPEED_MUL * SquadSpeedJitter;

        // 迟滞：一旦开始压上就走到环位再停，被推开超过 0.15 才重新迈步 —— 防站在阈值上抖走路动画
        if (_squadHoverAdvancing)
        {
            if (dist <= standoff) _squadHoverAdvancing = false;
        }
        else if (dist > standoff + 0.15f)
        {
            _squadHoverAdvancing = true;
        }
        float vx = _squadHoverAdvancing ? -side * spd : 0f;
        // 主角贴上来把环位顶穿：原地站定，不后退不遛狗（还手/令牌由 CanEngage 与 04 还手窗口处理）
        if (rb != null) rb.velocity = new Vector2(vx, rb.velocity.y);

        float laneWant = BattleLaneBounds.ClampLaneOffset(tgt.GetWorldLaneOffset() + laneDelta);
        SetLaneY(Mathf.MoveTowards(LaneY, laneWant, spd * 0.9f * GameConfig.LANE_ALIGN_SPEED_MUL * Time.deltaTime));

        if (unitAnim != null) unitAnim.SetMove(_squadHoverAdvancing, facingDir);
        ApplyLaneY(Time.deltaTime);
    }

    /// <summary>远程无令牌：吊在自身射程外一点 + 按槽位铺开到不同车道/后排；主角逼近时后撤保距。</summary>
    void RunSquadRangedHover(UnitBase tgt)
    {
        FaceToward(tgt);
        float tx = GetCombatX(tgt);
        float myX = GetCombatX(this);
        float dist = Mathf.Abs(myX - tx);
        float side = myX >= tx ? 1f : -1f;

        int rank = SquadRankOnSide(tgt, true);
        float extraGap = (rank / 4) * GameConfig.MONSTER_SQUAD_RANGED_RANK_GAP;
        float standoff = GetEffectiveAttackRange() + GameConfig.MONSTER_SQUAD_RANGED_HOVER_PAD + extraGap;
        float spd = attr.GetAttr(AttrType.MoveSpeed) * GameConfig.MONSTER_SQUAD_HOVER_SPEED_MUL * SquadSpeedJitter;

        float vx = 0f;
        bool moving = false;
        // 太近：后撤回站距（保持面向目标倒退，逃跑同样加快 20%）；但只退到屏内为止，贴边就原地站住，
        // 不往屏外退（避免 12-26 前那样被玩家一路推出屏、整只消失）。
        if (dist < standoff - 0.10f && GameConfig.IsInCombatViewport(this, 0f))
        {
            vx = side * spd * GameConfig.MONSTER_SQUAD_FLEE_SPEED_MUL;
            moving = true;
        }
        else if (dist > standoff + 0.35f)
        {
            vx = -side * spd;   // 太远：靠近到远程站距（停在射程外一点，不出手）
            moving = true;
        }
        if (rb != null) rb.velocity = new Vector2(vx, rb.velocity.y);

        float laneWant = SquadRangedLane(rank);
        SetLaneY(Mathf.MoveTowards(LaneY, laneWant, spd * 0.9f * GameConfig.LANE_ALIGN_SPEED_MUL * Time.deltaTime));

        if (unitAnim != null) unitAnim.SetMove(moving, facingDir);
        ApplyLaneY(Time.deltaTime);
    }

    // 近战包围槽位：同一侧每 3 只一排（下翼 / 上翼 / 正面）
    static readonly float[] SquadMeleeLaneSlot = { -1f, 1f, 0f };
    // 远程分散槽位：占可行走区 0~1 的铺开比例（先占上下两头，再补中间）
    static readonly float[] SquadRangedLaneFrac = { 0.85f, 0.15f, 0.50f, 0.98f, 0.02f, 0.67f, 0.33f };

    /// <summary>同侧（相对目标）同兵种（近战/远程）存活普通怪里的槽位序号（按 InstanceID 升序，稳定不抖）。</summary>
    int SquadRankOnSide(UnitBase tgt, bool ranged)
    {
        var bm = BattleManager.Instance;
        if (bm == null || bm.monsters == null || tgt == null) return 0;
        int myId = GetInstanceID();
        float tx = GetCombatX(tgt);
        float mySide = GetCombatX(this) >= tx ? 1f : -1f;
        int rank = 0;
        var list = bm.monsters;
        for (int i = 0; i < list.Count; i++)
        {
            if (!(list[i] is Monster o) || o == this || o.isDead || o.IsEnteringMap) continue;
            if (o.IsBossUnit || o.IsEliteWave) continue;
            if (o.IsRangedStyle != ranged) continue;
            float oSide = GetCombatX(o) >= tx ? 1f : -1f;
            if (oSide != mySide) continue;
            if (o.GetInstanceID() >= myId) continue;
            rank++;
        }
        return rank;
    }

    /// <summary>远程分散车道：把可行走区按槽位比例铺开（不再围着目标车道挤在一起）。</summary>
    static float SquadRangedLane(int rank)
    {
        BattleLaneBounds.GetLaneOffsetRange(out float min, out float max);
        float frac = SquadRangedLaneFrac[rank % SquadRangedLaneFrac.Length];
        return BattleLaneBounds.ClampLaneOffset(Mathf.Lerp(min, max, frac));
    }

    /// <summary>远程令牌怪走位时也按槽位散开到不同车道（近战令牌怪仍用并道追目标）。</summary>
    internal void AdjustSquadRangedLane(float dt)
    {
        if (_isBossUnit || _eliteWave || !MonsterSquadAI.IsSquadBattle()) return;
        EnsureTacticsGen();
        int rank = SquadRankOnSide(target, true);
        float spd = attr.GetAttr(AttrType.MoveSpeed);
        SetLaneY(Mathf.MoveTowards(LaneY, SquadRangedLane(rank), spd * 0.85f * GameConfig.LANE_ALIGN_SPEED_MUL * dt));
    }

    // 个体移速抖动（按 InstanceID 固定，只算一次）
    float _squadSpeedMul;

    /// <summary>行进速度个体系数（1±MONSTER_SQUAD_SPEED_JITTER）：同批怪不再齐步同速，也不碰数值表。</summary>
    float SquadSpeedJitter
    {
        get
        {
            if (_squadSpeedMul > 0f) return _squadSpeedMul;
            unchecked
            {
                uint h = (uint)GetInstanceID();
                h ^= h >> 13;
                h *= 0x9E3779B1u;
                h ^= h >> 16;
                float t = (h % 1000u) / 999f;
                _squadSpeedMul = 1f - GameConfig.MONSTER_SQUAD_SPEED_JITTER
                    + t * 2f * GameConfig.MONSTER_SQUAD_SPEED_JITTER;
            }
            return _squadSpeedMul;
        }
    }

    /// <summary>普通怪行进速度：正式战斗里叠个体抖动（精英/Boss/引导局/总开关关 = 原速）。</summary>
    internal float GetSquadMoveSpeed()
    {
        float spd = attr.GetAttr(AttrType.MoveSpeed);
        if (_isBossUnit || _eliteWave || !MonsterSquadAI.IsSquadBattle()) return spd;
        return spd * SquadSpeedJitter;
    }

    // 【2026-12-27 晚】原 01 分离排斥 ComputeSquadSeparationLanePush 已删：近战外围车道由
    // SquadMeleeLaneSlot 槽位固定分翼分排，再叠逐帧邻居推力会让怪在目标车道上下抖（主人报「来回晃」）。
    // 常量 MONSTER_SQUAD_SEP_DX / SEP_DY 保留未用，便于需要时恢复。

    // ============================================================
    // 03 装瞎延迟 / 06 快慢刀：近战普攻先读条（头顶预警），到点才真正落刀
    // ============================================================
    /// <summary>是否由前摇接管本次普攻。false = 走旧逻辑立刻出手（远程 / 精英 / Boss / 引导局 / 总开关关）。</summary>
    bool TryStartBasicAttackWindup(UnitBase tgt, bool melee)
    {
        if (!melee || _isBossUnit || _eliteWave || tgt == null) return false;
        if (!MonsterSquadAI.IsSquadBattle()) return false;
        // 【2026-12-25】攒满槽的主动技能由 Monster.Attack 直接放：不进普攻前摇（否则头顶「!」提示普攻却放出技能）
        if (_canUseActiveSkill && _skillEnergy >= 0.99f && !string.IsNullOrEmpty(_skillId)) return false;

        _attackCounter++;
        int heavyEvery = GameConfig.MONSTER_SQUAD_HEAVY_EVERY;
        bool heavy = heavyEvery > 0 && (_attackCounter % heavyEvery) == 0;
        float dur = heavy ? GameConfig.MONSTER_SQUAD_HEAVY_WINDUP : GameConfig.MONSTER_SQUAD_FAST_WINDUP;
        _windupUntil = Time.time + dur;
        _windupTarget = tgt;
        _windupHitMul = heavy ? GameConfig.MONSTER_SQUAD_HEAVY_DAMAGE_MUL : 1f;

        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null) unitAnim.SetMove(false, facingDir);
        ShowWindupMark(heavy);
        if (heavy) MonsterSquadAI.TryCallout(this, "看刀！", 7f);
        return true;
    }

    /// <summary>前摇读条推进。返回 true = 本帧仍被前摇占用（站定不动）；到点结算后同样返回 true 接管本帧。</summary>
    bool TickBasicAttackWindup()
    {
        if (_windupUntil <= 0f) return false;
        if (isDead || IsStunned || _windupTarget == null || _windupTarget.isDead)
        {
            CancelBasicAttackWindup();
            return false;
        }
        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null) unitAnim.SetMove(false, facingDir);
        ApplyLaneY(Time.deltaTime);
        if (Time.time < _windupUntil) return true;

        UnitBase tgt = _windupTarget;
        _windupUntil = 0f;
        _windupTarget = null;
        HideWindupMark();
        // 到点仍在射程内且目标在战斗镜头内才落刀（与 UnitBase.Attack 的进距/视口双闸同口径，早退不会白扣冷却）
        if (tgt != null && !tgt.isDead && IsInBasicAttackRange(tgt) && GameConfig.IsInCombatViewport(tgt))
        {
            // 真正落刀（重刀伤害倍率经 GetBasicAttackDamageMul 传入 base.Attack）
            Attack(tgt);
            // 与 base.Attack 里 PlayAttack 的动画锁同源（GetAttackCooldown），不再额外 ×1.15 制造冷却/动画锁不一致
            attackCd = GetAttackCooldown();
            var affix = MonsterAffix.Get(this);
            if (affix != null) affix.NotifyAttackForKite();
        }
        else
        {
            // 落空：玩家读招走位躲开慢刀，给一个短收招硬直
            attackCd = 0.35f;
        }
        _windupHitMul = 1f;
        return true;
    }

    protected override float GetBasicAttackDamageMul()
    {
        return _windupHitMul > 0f ? _windupHitMul : 1f;
    }

    internal void CancelBasicAttackWindup()
    {
        _windupUntil = 0f;
        _windupTarget = null;
        _windupHitMul = 1f;
        HideWindupMark();
    }

    // ===== 头顶预警标记（复用词缀标签同款 TextMesh + 四向描边，挂 Body 防镜像反字）=====
    Transform _windupMarkRoot;
    TextMesh _windupMark;
    MeshRenderer _windupMarkRenderer;
    TextMesh[] _windupMarkOutlines;
    MeshRenderer[] _windupMarkOutlineRenderers;

    const int WindupMarkFontSize = 24;
    const float WindupMarkCharSize = 0.16f;
    const float WindupMarkTopPad = 0.78f;   // 压在词缀标签（+0.46）上方，互不遮挡

    void ShowWindupMark(bool heavy)
    {
        EnsureWindupMark();
        if (_windupMarkRoot == null) return;
        string text = heavy ? "!!" : "!";
        var font = GameFonts.GetChinese();
        if (font != null)
        {
            font.RequestCharactersInTexture(text, WindupMarkFontSize, FontStyle.Normal);
            _windupMark.font = font;
            if (_windupMarkRenderer != null && font.material != null)
                _windupMarkRenderer.sharedMaterial = font.material;
            if (_windupMarkOutlines != null)
            {
                for (int i = 0; i < _windupMarkOutlines.Length; i++)
                {
                    var o = _windupMarkOutlines[i];
                    if (o == null) continue;
                    o.font = font;
                    if (_windupMarkOutlineRenderers != null && i < _windupMarkOutlineRenderers.Length
                        && _windupMarkOutlineRenderers[i] != null && font.material != null)
                        _windupMarkOutlineRenderers[i].sharedMaterial = font.material;
                }
            }
        }
        _windupMark.text = text;
        _windupMark.color = heavy ? new Color(1f, 0.28f, 0.22f, 1f) : new Color(1f, 0.86f, 0.25f, 1f);
        if (_windupMarkOutlines != null)
        {
            for (int i = 0; i < _windupMarkOutlines.Length; i++)
                if (_windupMarkOutlines[i] != null) _windupMarkOutlines[i].text = text;
        }
        RefreshWindupMarkLayout();
        _windupMarkRoot.gameObject.SetActive(true);
    }

    void HideWindupMark()
    {
        if (_windupMarkRoot != null) _windupMarkRoot.gameObject.SetActive(false);
    }

    void EnsureWindupMark()
    {
        if (_windupMark != null && _windupMarkOutlines != null && _windupMarkOutlines.Length > 0) return;
        if (_windupMarkRoot != null) Destroy(_windupMarkRoot.gameObject);
        _windupMark = null;
        _windupMarkRenderer = null;
        _windupMarkOutlines = null;
        _windupMarkOutlineRenderers = null;

        _windupMarkRoot = new GameObject("WindupMark").transform;
        Transform labelParent = GetBodyTransform() != null ? GetBodyTransform() : transform;
        _windupMarkRoot.SetParent(labelParent, false);

        _windupMarkOutlines = new TextMesh[AffixOutlineDirs.Length];
        _windupMarkOutlineRenderers = new MeshRenderer[AffixOutlineDirs.Length];
        for (int i = 0; i < AffixOutlineDirs.Length; i++)
        {
            var oGo = new GameObject("Outline" + i, typeof(TextMesh));
            oGo.transform.SetParent(_windupMarkRoot, false);
            var o = oGo.GetComponent<TextMesh>();
            o.text = "!";
            o.fontSize = WindupMarkFontSize;
            o.anchor = TextAnchor.MiddleCenter;
            o.alignment = TextAlignment.Center;
            o.color = new Color(0f, 0f, 0f, 0.9f);
            o.richText = false;
            _windupMarkOutlines[i] = o;
            _windupMarkOutlineRenderers[i] = oGo.GetComponent<MeshRenderer>();
        }
        var fillGo = new GameObject("Fill", typeof(TextMesh));
        fillGo.transform.SetParent(_windupMarkRoot, false);
        _windupMark = fillGo.GetComponent<TextMesh>();
        _windupMark.text = "!";
        _windupMark.fontSize = WindupMarkFontSize;
        _windupMark.anchor = TextAnchor.MiddleCenter;
        _windupMark.alignment = TextAlignment.Center;
        _windupMark.color = Color.white;
        _windupMark.richText = false;
        _windupMarkRenderer = fillGo.GetComponent<MeshRenderer>();
    }

    void RefreshWindupMarkLayout()
    {
        if (_windupMarkRoot == null || _windupMark == null) return;
        Transform body = GetBodyTransform() != null ? GetBodyTransform() : transform;
        float labelY = 0.85f + WindupMarkTopPad;
        if (sr != null && sr.sprite != null)
        {
            var topLocal = body.InverseTransformPoint(sr.bounds.max);
            labelY = Mathf.Max(labelY, topLocal.y + 0.12f + WindupMarkTopPad);
        }
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(body.lossyScale.y));
        _windupMarkRoot.localPosition = new Vector3(0f, labelY / rootAbs, 0f);
        float fixX = body.lossyScale.x < 0f ? -1f : 1f;
        _windupMarkRoot.localScale = new Vector3(fixX, 1f, 1f);
        float charSize = WindupMarkCharSize / rootAbs;
        _windupMark.characterSize = charSize;
        if (_windupMarkRenderer != null)
        {
            _windupMarkRenderer.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _windupMarkRenderer.sortingOrder = GameConfig.SORT_VFX + 34;
        }
        float outlineStep = charSize * 0.2f;
        if (_windupMarkOutlines == null) return;
        for (int i = 0; i < _windupMarkOutlines.Length; i++)
        {
            var o = _windupMarkOutlines[i];
            if (o == null) continue;
            o.characterSize = charSize;
            var dir = AffixOutlineDirs[i];
            o.transform.localPosition = new Vector3(dir.x * outlineStep, dir.y * outlineStep, 0.002f);
            if (_windupMarkOutlineRenderers != null && i < _windupMarkOutlineRenderers.Length
                && _windupMarkOutlineRenderers[i] != null)
            {
                _windupMarkOutlineRenderers[i].sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                _windupMarkOutlineRenderers[i].sortingOrder = GameConfig.SORT_VFX + 33;
            }
        }
    }
}
