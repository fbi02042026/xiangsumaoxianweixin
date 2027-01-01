using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// 怪物单位 partial —— 2026-10-17 由 Monster.cs 纯位移拆出（无逻辑改动）
// 职责：入场走位（BeginMapEnter/AIUpdate 入场段）、索敌策略、交战循环
public partial class Monster
{
    // 【2026-10-14 主人拍板】索敌多策略：近战按距离 / 远程先打脆皮职业 / 部分怪挑血少的打。
    // 策略在 Init 里 style 定稿后抽一次；评分与选择在 MonsterTargeting.Pick。
    MonsterTargetingPolicy _targetingPolicy = MonsterTargetingPolicy.Distance;
    public MonsterTargetingPolicy TargetingPolicy => _targetingPolicy;

    // 【2026-11-20 主人拍板】词条怪吐槽改「进屏后再说」：刷怪时 Arm，AIUpdate 检测进屏消费一次。
    bool _affixBanterArmed;
    public void ArmAffixBanter() => _affixBanterArmed = true;

    // 【2026-11-20 主人拍板】小怪开打站定后稍微分散：复用 Hero 的车道容错偏移（换目标抽一次固定 ±Y，
    // 幅度 LANE_ALIGN_TOLERANCE=0.10 < 近战出手闸 MELEE_LANE_ALIGN_TOL=0.22，不影响普攻）。
    // 只给普通小怪开；精英/Boss 走原样，不碰其演出。
    protected override bool UseLaneAlignTolerance => !_isBossUnit && !_eliteWave;

    // 【2026-10-14 主人拍板】Boss 多段切换索敌策略：每隔 BOSS_TARGET_SHIFT_INTERVAL 按
    // Distance→SquishyJob→LowHp 轮换；目标真变了就在新目标头顶弹红色「锁」（BossTargetMark）。
    float _bossTargetShiftCd;
    UnitBase _lastBossMarkTarget;
    private bool _isEnteringMap;
    /// <summary>
    /// 剧情前置暂停（UnitsCanAct=false 且 AllowMonsterMapEnter=true）时，怪只走到屏幕边缘就停，
    /// 此时 _isEnteringMap 仍为 true（要等「！」之后才继续推进到交战点）。
    /// 引导流程要「最后一只怪站定就弹对白」，靠这个标志判断，不能只等 _isEnteringMap 变 false。
    /// </summary>
    private bool _enterAtPauseStop;
    private Vector3 _enterTargetPos;
    private float _enterSpeed = 1.6f;

    /// <summary>是否仍在从屏外走进交战点。</summary>
    public bool IsEnteringMap => _isEnteringMap;

    /// <summary>已走到「剧情暂停位」（屏幕边缘）并站定；对引导来说等于「这只怪已入场完毕」。</summary>
    public bool EnterAtPauseStop => _enterAtPauseStop;

    /// <summary>从地图边缘缓步走向交战点；faceDir 为入场朝向（左进场朝右=1，右进场朝左=-1）</summary>
    public void BeginMapEnter(Vector3 engagePos, int faceDir = -1)
    {
        // 【2026-10-11 主人拍板】入场不再飞：速度挂钩自身 MoveSpeed（旧常量 MONSTER_ENTER_SPEED=1.0 是正常移速的 2.9 倍）。
        float moveSpeed = attr.GetAttr(AttrType.MoveSpeed);
        if (moveSpeed <= 0f)
        {
            Debug.LogError($"[Monster] {gameObject.name} MoveSpeed={moveSpeed}，入场无法推进。");
            return;
        }
        float enterMul = _isBossUnit ? 1f : Random.Range(0.9f, 1.15f);
        _enterTargetPos = engagePos;
        _enterSpeed = moveSpeed * GameConfig.MONSTER_ENTER_SPEED_MUL * enterMul;
        _isEnteringMap = true;
        if (_isBossUnit)
        {
            BattleBossHpBar.PlayBossIntro(this); // BOSS 出场：血条入场演出，与走进场同时进行
            BattleThreatJuice.OnBossIntro();     // 【2026-12-18】登场重击：震屏 + 极短顿帧（THREAT_FX_ENABLED 可关）
        }
        else if (_eliteWave)
        {
            BattleBossHpBar.RefreshFromField();  // 【2026-10-14 主人拍板】精英出场也弹屏幕血条
                                                 //（原来要等第一次受击才刷新出来，引导宿敌战一直没血条）
            BattleThreatJuice.OnEliteIntro();    // 【2026-12-18】精英登场只轻震，不顿帧（每波可能多只，防卡）
        }
        _enterAtPauseStop = false;
        facingDir = faceDir > 0 ? 1 : -1;
        ApplyFacing(facingDir);
        if (rb != null) rb.velocity = Vector2.zero;
    }

    UnitBase _forcedTarget;

    /// <summary>?????????????????????/summary>
    public void SetForcedTarget(UnitBase t) => _forcedTarget = t;

    protected override void AIUpdate()
    {
        // 【2026-11-20 主人拍板】词条怪吐槽等进屏再说：刷出瞬间怪还在屏外，立刻说会「说完半天没看见怪」。
        // 每帧检测：已武装且身体进入可视区（pad=0，贴边即算）→ 说一次并卸下武装，之后不再触发。
        if (_affixBanterArmed)
        {
            BattleManager.GetBattleVisibleX(out float affixVMin, out float affixVMax, 0f);
            float ax = MoveRoot != null ? MoveRoot.position.x : transform.position.x;
            if (ax <= affixVMax && ax >= affixVMin)
            {
                _affixBanterArmed = false;
                MonsterAffixBanter.OnAffixMonsterEnterScreen(this);
            }
        }

        // 【2026-10-20 主人拍板】瞬移遁走冷却倒计时：放最开头，入场/冻场/演出各分支都照常流动
        if (_blinkCd > 0f)
            _blinkCd = Mathf.Max(0f, _blinkCd - Time.deltaTime);

        // 【2026-10-20 主人拍板】远程精英/Boss 双弹幕技（扇形/追踪）冷却倒计时：与瞬移同口径
        if (_fanVolleyCd > 0f)
            _fanVolleyCd = Mathf.Max(0f, _fanVolleyCd - Time.deltaTime);
        if (_homingBarrageCd > 0f)
            _homingBarrageCd = Mathf.Max(0f, _homingBarrageCd - Time.deltaTime);

        // 入场：默认剧情冻结时暂停；仅 AllowMonsterMapEnter 窗口可继续走进
        var bmEnter = BattleManager.Instance;
        bool preFightPause = bmEnter != null && bmEnter.AllowMonsterMapEnter && !bmEnter.UnitsCanAct;
        if (_isEnteringMap)
        {
            bool canEnter = bmEnter == null
                || bmEnter.UnitsCanAct
                || bmEnter.AllowMonsterMapEnter;
            if (!canEnter)
            {
                if (rb != null) rb.velocity = Vector2.zero;
                if (unitAnim != null) unitAnim.SetMove(false, facingDir);
                ApplyLaneY(Time.deltaTime);
                return;
            }

            float dx = _enterTargetPos.x - MoveRoot.position.x;
            // 进场途中若已贴近英雄，提前结束进场并开打，避免穿身跑到对面
            // 2026-09-28：距离改二维（X+Y），别在别的车道就提前停步「站原地开打」
            if (Hero.Instance != null && !Hero.Instance.isDead
                && bmEnter != null && bmEnter.UnitsCanAct && !bmEnter.AllowMonsterMapEnter)
            {
                float distHero = GetCombatDist(this, Hero.Instance);
                if (distHero <= GetEffectiveAttackRange() + 0.4f)
                {
                    _isEnteringMap = false;
                    _enterAtPauseStop = false;
                    SyncLaneYFromWorld();
                    target = Hero.Instance;
                    FaceToward(Hero.Instance);
                }
            }
            if (_isEnteringMap && Mathf.Abs(dx) <= 0.08f)
            {
                GameConfig.SetWorldPosition(MoveRoot, new Vector3(_enterTargetPos.x, FootY, MoveRoot.position.z));
                _isEnteringMap = false;
                _enterAtPauseStop = false;
                SyncLaneYFromWorld();
                UnitBase enterFoe = FindNearestEnemyOnField();
                if (enterFoe == null && Hero.Instance != null && !Hero.Instance.isDead)
                    enterFoe = Hero.Instance;
                if (enterFoe != null)
                {
                    target = enterFoe;
                    FaceToward(enterFoe);
                }
                // 进场结束若仍在剧情窗：站住等「！」再开打
                if (bmEnter != null && (!bmEnter.UnitsCanAct || bmEnter.AllowMonsterMapEnter))
                {
                    if (rb != null) rb.velocity = Vector2.zero;
                    if (unitAnim != null) unitAnim.SetMove(false, facingDir);
                    ApplyLaneY(Time.deltaTime);
                    return;
                }
            }
            else if (_isEnteringMap)
            {
                int enterFace = _enterTargetPos.x >= MoveRoot.position.x ? 1 : -1;
                facingDir = enterFace;
                ApplyFacing(facingDir);
                // 剧情前置暂停：只走到屏幕边缘即停，不深入；等「！」后 _isEnteringMap 仍未结束，继续推进到交战点
                float effTargetX = _enterTargetPos.x;
                if (preFightPause)
                {
                    BattleManager.GetBattleVisibleX(out float vMin, out float vMax);
                    effTargetX = enterFace > 0 ? vMin + GameConfig.MONSTER_PAUSE_STOP_MARGIN
                                              : vMax - GameConfig.MONSTER_PAUSE_STOP_MARGIN;
                }
                float step = _enterSpeed * Time.deltaTime;
                float nx = Mathf.MoveTowards(MoveRoot.position.x, effTargetX, step);
                GameConfig.SetWorldPosition(MoveRoot, new Vector3(nx, FootY, MoveRoot.position.z));
                bool stillWalking = Mathf.Abs(effTargetX - nx) > 0.02f;
                // 剧情暂停窗内走到屏幕边缘即算「入场完毕」，供引导立即接管（否则要等到超时）
                _enterAtPauseStop = preFightPause && !stillWalking;
                if (unitAnim != null) unitAnim.SetMove(stillWalking, facingDir);
                ApplyLaneY(Time.deltaTime);
                return;
            }
        }

        // 剧情前置暂停：所有怪（含强制目标）原地等待玩家「！」，杜绝某怪绕过暂停直接冲向英雄
        if (preFightPause)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }

        // 【2026-10-14 主人拍板】Boss 多段切换索敌策略：定时轮换（Distance→SquishyJob→LowHp）。
        // 换完不在这里直接选人——下一帧 FindNearestEnemyOnField 按新策略重选，
        // 目标真的变了由下面「换目标弹锁」检测统一提示。入场/剧情暂停/技能预警期间不计时。
        if (_isBossUnit)
        {
            _bossTargetShiftCd -= Time.deltaTime;
            if (_bossTargetShiftCd <= 0f)
            {
                _bossTargetShiftCd = GameConfig.BOSS_TARGET_SHIFT_INTERVAL;
                _targetingPolicy = NextBossPolicy(_targetingPolicy);
            }
        }

        // 【2026-11-18 看门狗】演出标志超时自愈：协程被强停（切场景/SetActive(false)/StopAllCoroutines）时 finally 不执行，
        // 标志残留 true 会让下面这道闸门永久 SetMove(false)+return（石灵红圈完发呆 / Boss 不动）。
        // 沿用 CareerSkillExecutor._chargeBusyUntil、UnitBase._pushHoldUntil 的过期自愈范式，不靠 finally。
        if (_skillBusySince > 0f
            && Time.time - _skillBusySince > SKILL_BUSY_WATCHDOG_SEC)
        {
            Debug.LogWarning($"[Monster.Skills] {gameObject.name} 演出标志超时自愈（协程疑似被强停）：telegraph={_skillTelegraphing} leap={_leaping} blink={_teleporting} phase2={_bossPhaseShiftBusy} charge={_bossCharging}");
            _skillTelegraphing = false;
            _leaping = false;
            _teleporting = false;
            _bossPhaseShiftBusy = false;
            _bossCharging = false;   // 【2026-11-28】冲撞协程被强停时一并自愈，防永久站桩
            _skillBusySince = 0f;
            ClearHpChargeTelegraph();   // 收掉可能残留的攒槽预铺圈 / 冲撞长条
        }
        if (_skillTelegraphing || _bossPhaseShiftBusy || _leaping || _teleporting || _bossCharging)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            // 【2026-10-17】精英蓄力跳滞空期间不走归道：ApplyLaneY 每帧把 Y 拉回 FootY，跳不起来。
            // 【2026-10-20】瞬移遁走演出期间同样跳过归道（Y 保持 FootY 原样，不被拉扯）。
            if (!_leaping && !_teleporting)
                ApplyLaneY(Time.deltaTime);
            return;
        }

        if (_forcedTarget != null)
        {
            if (_forcedTarget.isDead)
                _forcedTarget = null;
            else
            {
                target = _forcedTarget;
                if (TryHoldDuringAttack())
                    return;
                RunForcedCombat();
                return;
            }
        }

        // 攻击中不换目标、不滑步
        if (TryHoldDuringAttack())
            return;

        // 场上最近友军（交战寻敌）
        target = FindNearestEnemyOnField();
        if (target != null && target.isAlly == isAlly)
            target = null;
        if (target == null)
        {
            AdvanceTowardEnemies();
            return;
        }

        // 【2026-10-14 主人拍板】Boss 换目标提示：目标变更（策略轮换 / 原目标死亡）→ 头顶弹「锁」
        if (_isBossUnit && target != _lastBossMarkTarget)
        {
            _lastBossMarkTarget = target;
            BossTargetMark.Show(target, this);
        }

        RunForcedCombat();
    }

    /// <summary>场上最近友军（交战寻敌）。距离用二维（X+Y），与 UnitBase 索敌同尺（2026-09-28）。
    /// 【2026-10-14 主人拍板】改为按本单位策略选目标（近战距离/远程脆皮/部分怪挑血少的）；
    /// Distance 策略与旧「取最近」逐字节等价（同过滤、同 GetCombatDist）。</summary>
    public override UnitBase FindNearestEnemyOnField()
    {
        if (BattleManager.Instance == null) return null;
        var allies = BattleManager.Instance.allyUnits;
        if (allies == null) return null;
        return MonsterTargeting.Pick(this, allies);
    }

    protected override bool UsesMeleeBasicAttack()
    {
        return !MonsterAttackStyleTable.IsRanged(_attackStyle);
    }

    /// <summary>Boss 策略轮换顺序：按距离 → 打脆皮 → 收割残血 → 回到按距离，循环可被玩家学习。</summary>
    MonsterTargetingPolicy NextBossPolicy(MonsterTargetingPolicy cur)
    {
        switch (cur)
        {
            case MonsterTargetingPolicy.SquishyJob: return MonsterTargetingPolicy.LowHp;
            case MonsterTargetingPolicy.LowHp: return MonsterTargetingPolicy.Distance;
            default: return MonsterTargetingPolicy.SquishyJob;
        }
    }

    /// <summary>攻击风格是否为远程（弓/法球）。教程关按「近战厚 / 远程脆」分档配血用。</summary>
    public bool IsRangedStyle => MonsterAttackStyleTable.IsRanged(_attackStyle);

    void RunForcedCombat()
    {
        if (_isEnteringMap) return;
        EnsureTacticsGen();   // 【2026-12-25】小队战术：换场次懒重置前摇/令牌/情绪/喊话状态
        if (_skillTelegraphing)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }
        if (BattleManager.Instance != null
            && (!BattleManager.Instance.UnitsCanAct || BattleManager.Instance.AllowMonsterMapEnter))
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }
        if (target == null || target.isDead)
        {
            ApplyLaneY(Time.deltaTime);
            return;
        }

        // 【2026-11-06 二修】击退推进窗口内：AI 一律不写速度（追击/停步都会覆盖击退速度），
        // 动画按移动播（被打得踉跄后退的观感），窗口结束由下方逻辑自然接管走回继续打。
        if (_knockbackBusy)
        {
            if (unitAnim != null) unitAnim.SetMove(true, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }

        // 攻击动画中先站定收招（避免后撤/惊慌把挥刀动画带着滑步）
        if (TryHoldDuringAttack())
            return;

        // 【2026-12-25】07 情绪反应：同伴阵亡惊慌 / 自身残血后撤（触发时会取消未结算的普攻前摇）
        if (TryRunEmotionalRetreat(target))
            return;

        // 【2026-12-25】03/06 普攻前摇：快刀/重刀读条中站定等结算（落空由走位躲开）
        if (TickBasicAttackWindup())
            return;

        // 【2026-10-20 主人拍板】远程专属反应技「瞬移遁走」：被玩家/佣兵贴脸时压扁消失、
        // 远处复原（仅远程精英/Boss 携带，冷却控频；近战怪与远程小怪均无此技）。判定与演出在 Monster.Skills.cs。
        if (TryBlinkAwayIfCrowded())
            return;

        // 【2026-10-20 主人拍板】远程精英/Boss 双弹幕技：扇形弹幕 / 追踪弹幕（各 20s 冷却，进射程才放）
        if (TryCastRangedVolleySkill(target))
            return;

        // 【2026-12-25】01/02/04 小队战术：没拿到攻击令牌的普通怪不贴脸，在外围散开徘徊助威
        if (!MonsterSquadAI.CanEngage(this))
        {
            RunSquadHover(target);
            return;
        }

        float distance = Mathf.Abs(GetCombatX(this) - GetCombatX(target));
        float attackRange = GetEffectiveAttackRange();
        bool melee = UsesMeleeBasicAttack();
        // 【2026-10-16 主人拍板】停走只认一条线：够得着（IsInBasicAttackRange = range+0.12）才站定，
        // 够不着就一直走进去打 —— 任何情况都不允许「停下来却出不了手」的站桩死区。
        // 旧版远程把站定线画在 range+0.4、出手线却只有 range+0.12（UnitBase.Attack 的进距闸），
        // 从远处走来的怪停在 2.7 永远够不着 2.42，只能干站着（引导大波最后两只远程即此）。
        // 代价：玩家微移时远程会跟着小幅挪步 —— 主人拍板「会去找着打」优先于「防滑步」。
        bool inHoldRange = IsInBasicAttackRange(target);
        // 【2027-01-01 主人「玩家走的时候不要拖着其他单位走，允许其他单位出屏」】玩家摇杆手动走位期间
        // 怪物不追着玩家平移：够不着就原地站着，够得着照常站在原地打。
        if (target == Hero.Instance && Hero.Instance != null && Hero.Instance.IsManualMove && !inHoldRange)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }
        var affix = MonsterAffix.Get(this);

        // 【2026-11-12 主人拍板】迅捷表定词缀怪：打一下拉开距离，再走回来打（打带跑）。
        // 保持面向目标倒退，不转身；窗口结束由下方常规追击自然接管，不新增一套位移系统。
        if (affix != null && affix.IsKiting)
        {
            float away = GetCombatX(target) >= GetCombatX(this) ? -1f : 1f;
            // 【2026-12-30 主人报「有的时候往回走的时候会速度加速」】1.5 → 1.0：迅捷怪本身移速已是 2 倍，
            // 后撤不再额外乘 1.5（原 1.5× 会让它一回头就比追击还快一大截）；仍按自身常速拉开距离。
            float kiteSpd = attr.GetAttr(AttrType.MoveSpeed);
            if (rb != null) rb.velocity = new Vector2(away * kiteSpd, rb.velocity.y);
            if (unitAnim != null) unitAnim.SetMove(true, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }

        if (melee)
        {
            // 【2026-10-14 修复】上面的怪不下来找玩家：未贴脸时恢复并道——追击阶段一边沿 X 追
            // 一边沉到目标车道，并到同排后站桩开打。敌方仍受 MONSTER_LANE_CHASE_MAX 上限约束。
            // 2026-10-11 拍板的「站定后继续下沉/上浮」不会复发：inHoldRange（已能开打）时跳过并道，
            // 站桩期间 Y 一动不动。
            // 【2026-12-27 晚】小队战术里的近战普通怪改走 AdjustSquadMeleeLane：在出手车道闸内按槽位散开，
            // 全员上前打时形成小扇形、不叠成一坨（精英/Boss/引导局仍走原 AdjustLaneTowardTarget）。
            FaceToward(target);
            if (!inHoldRange)
                AdjustSquadMeleeLane(target, Time.deltaTime);
        }

        bool isMoving = false;
        if (inHoldRange)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (!melee)
                FaceToward(target);
            if (attackCd <= 0 && (unitAnim == null || !unitAnim.InAttackLock))
            {
                // 【2026-12-25】03/06 近战普通怪先起前摇（头顶预警），到点才落刀；其余走原立刻出手
                if (TryStartBasicAttackWindup(target, melee))
                    return;
                Attack(target);
                attackCd = GetAttackCooldown();
                if (affix != null) affix.NotifyAttackForKite();
            }
        }
        else if (melee && distance <= attackRange)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            isMoving = true;
        }
        else
        {
            FaceToward(target);
            // 【2026-12-27】远程令牌怪走位时也按槽位散开到不同车道；行进速度叠个体抖动，不再齐步同速
            if (!melee) AdjustSquadRangedLane(Time.deltaTime);
            float spd = GetSquadMoveSpeed();
            if (rb != null) rb.velocity = new Vector2(facingDir * spd, rb.velocity.y);
            isMoving = true;
        }

        if (unitAnim != null) unitAnim.SetMove(isMoving, facingDir);
        ApplyLaneY(Time.deltaTime);
    }

    void AdvanceTowardEnemies()
    {
        if (BattleManager.Instance != null
            && (!BattleManager.Instance.UnitsCanAct || BattleManager.Instance.AllowMonsterMapEnter))
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }

        UnitBase foe = FindNearestEnemyOnField();
        if (foe == null && Hero.Instance != null && !Hero.Instance.isDead)
            foe = Hero.Instance;

        if (foe == null)
        {
            // 无目标：停步，勿写死往左冲
            if (rb != null && !_knockbackBusy) rb.velocity = Vector2.zero;   // 击退推进中不清速度
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }

        // 【2026-11-06 二修】击退推进窗口内不写速度，逻辑=可视（与 RunForcedCombat 同口径）
        if (_knockbackBusy)
        {
            if (unitAnim != null) unitAnim.SetMove(true, facingDir);
            ApplyLaneY(Time.deltaTime);
            return;
        }

        target = foe;
        float dist = Mathf.Abs(GetCombatX(foe) - GetCombatX(this));
        float attackRange = GetEffectiveAttackRange();
        // 与 RunForcedCombat 一致：远程用离开迟滞，避免边界抖步
        float hold = UsesMeleeBasicAttack() ? attackRange : attackRange + 0.4f;
        if (dist <= hold)
        {
            RunForcedCombat();
            return;
        }

        float dir = GetCombatX(foe) > GetCombatX(this) ? 1f : -1f;
        facingDir = (int)dir;
        ApplyFacing(facingDir);

        float spd = GetSquadMoveSpeed();
        if (rb != null) rb.velocity = new Vector2(dir * spd, rb.velocity.y);
        if (unitAnim != null) unitAnim.SetMove(true, facingDir);
        ApplyLaneY(Time.deltaTime);
    }

    // ============================================================
    // 走路脚频跟实际位移联动（2026-12-30）
    // 【主人报「往回走的时候我和怪都一边加速一边滑步」】与 Hero.TickMoveAnimSpeed / Mercenary.TickMoveAnimSpeed 同口径。
    // 怪物 run 片段速率此前恒为基准常量 MOVE_ANIM_SPEED_SCALE(0.4853，按 0.96 世界速度标定)，
    // 但怪物真实移速随「入场 2.5× / 小队个体抖动 ±12% / 后撤 0.9× / 远程后退 0.85× / 被击退」大幅变化，
    // 身体走了多少脚频都不变 → 走得快时脚频追不上（滑步）、走得慢时原地碎步。
    // 这里每帧按实际水平速度 / 基准移速 写 moveAnimSpeedScale，借 UnitAnimation 现成通道生效；
    // 入场段走 SetWorldPosition（rb.velocity 恒 0），单独取 _enterSpeed；受击恢复交给 DAMAGED 专用速率。
    // 只在 Monster.Update 的 base.Update() 之后调用（此时 AI 本帧速度已写入），与 Hero/Mercenary 同序。
    // ============================================================
    const float MONSTER_MOVE_ANIM_SPEED_MIN = 0.6f;
    const float MONSTER_MOVE_ANIM_SPEED_MAX = 3f;

    void TickMoveAnimSpeed()
    {
        if (isDead || unitAnim == null) return;
        if (unitAnim.InDamagedRecovery()) return;
        float vx;
        if (_isEnteringMap)
            vx = Mathf.Abs(_enterSpeed);
        else if (_isTeleportingOrLeapingForAnim())
            vx = 0f;
        else
            vx = rb != null ? Mathf.Abs(rb.velocity.x) : 0f;
        float refSpeed = Mathf.Max(0.01f, GameConfig.BASE_MOVE_SPEED);
        bool moving = vx >= refSpeed * 0.05f;
        float ratio = Mathf.Clamp(vx / refSpeed, MONSTER_MOVE_ANIM_SPEED_MIN, MONSTER_MOVE_ANIM_SPEED_MAX);
        unitAnim.moveAnimSpeedScale = moving
            ? GameConfig.MOVE_ANIM_SPEED_SCALE * ratio
            : GameConfig.MOVE_ANIM_SPEED_SCALE;
    }

    /// <summary>瞬移/跳跃演出期间不算走路（它们本就 SetMove(false)，这里只防 rb 残留速度把脚频拉高）。</summary>
    bool _isTeleportingOrLeapingForAnim()
    {
        return _leaping || _teleporting;
    }
}
