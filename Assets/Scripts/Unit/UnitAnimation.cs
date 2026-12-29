using System;
using UnityEngine;

/// <summary>
/// 统一单位动画控制器
/// 自动桥接三种动画模式：
///
/// 1. SPUM模式  → 角色有 SPUM_Prefabs 组件（玩家、佣兵）
/// 2. Animator模式 → 角色有 Animator 但无SPUM
/// 3. 程序化模式 → 都没有（怪物），纯代码实现 idle/move/attack/death
///
/// 动画状态：
/// - IDLE  站立（轻微呼吸缩放，底部固定）
/// - MOVE  移动（上下弹跳+轻微倾斜）
/// - ATTACK 攻击（X轴拉伸前冲感）
/// - DEATH  死亡（旋转倒下+Alpha淡出）
///
/// SPUM Animator参数对照：
/// - Bool "1_Move"   → 移动状态
/// - Bool "isDeath"  → 死亡状态
/// - Trigger "2_Attack"/"ATTACK" → 攻击触发
/// </summary>
[DefaultExecutionOrder(1000)]
public partial class UnitAnimation : MonoBehaviour
{
    private SPUM_Prefabs _spum;
    private Animator _animator;
    private SpriteRenderer _sr;
    private HeroCostumeManager _costume;

    // 当前状态
    private bool _isMoving;
    private bool _isDead;
    private int _lastFacingDir = 1;

    // 攻击动画锁（防止动画重叠）
    private float _attackAnimLock = 0f;
    private float _attackAnimDuration = 0.5f;
    /// <summary>普攻动作时长；放技能会临时拉长，普攻时要还原</summary>
    private float _baseAttackDuration = 0.5f;
    /// <summary>攻击动画倍速（>1 时动画锁已同步压短）；攻击锁结束复位为 1，不影响常规攻击。</summary>
    private float _attackSpeedMul = 1f;

    // 受击动画锁（DAMAGED）：播放期间禁止 SetMove 切走动画；自然播完恢复 IDLE/MOVE；
    // 轮到攻击时 PlayAttack/PlaySkillCast → InterruptDamaged 立即清锁并切 ATTACK。
    private float _hitAnimLock;
    private float _hitAnimDuration = HitAnimFallbackDuration;
    private const float HitAnimFallbackDuration = 0.34f;

    // ===== 程序化动画（怪物用）=====
    [Header("程序化动画参数（怪物自动启用）")]
    [Tooltip("站立呼吸速度")]
    public float procIdleSpeed = 2f;
    [Tooltip("站立呼吸幅度")]
    public float procIdleAmount = 0.03f;
    [Tooltip("移动弹跳速度")]
    public float procMoveSpeed = 3.5f;
    [Tooltip("SPUM/Animator 移动动画速度倍率（1=原速）")]
    public float moveAnimSpeedScale = 0.4853f;
    [Tooltip("移动弹跳幅度")]
    public float procMoveAmount = 0.08f;
    [Tooltip("移动倾斜角度")]
    public float procMoveTilt = 5f;
    // clip 模式（怪物 run.anim）走路的上下起伏：run.anim 只烘焙了 x 位移+z 倾斜，没有 y 弹跳，
    // 纯靠它走路看着像平移。这里在 LateUpdate 给 Monsters 子节点叠一条 y bob（世界单位，按根缩放换算），
    // 只影响怪物 clip 模式，不碰 run.anim / idle.anim、不碰 AI 位移。幅度/速度与程序化模式观感对齐。
    [Tooltip("clip 模式走路上下起伏幅度（世界单位）")]
    public float clipWalkBobAmount = 0.06f;
    [Tooltip("clip 模式走路上下起伏速度")]
    public float clipWalkBobSpeed = 6f;
    [Tooltip("攻击拉伸幅度")]
    public float procAttackStretch = 0.2f;
    [Tooltip("死亡淡出时间")]
    public float procDeathDuration = 0.8f;

    private bool _procMode;
    private bool _monsterClipMode;
    private bool _flipXFacing;
    static RuntimeAnimatorController _monsterClipController;
    static RuntimeAnimatorController _sanitizedMonsterClipController;
    const int MonsterSanitizeVersion = 3;
    static int _monsterSanitizeVersionApplied;
    Transform _monsterBody;
    private AttackVfxKit _procAttackKit = AttackVfxKit.MeleeSlash;
    private Vector3 _procBaseScale;
    private Vector3 _procBasePos;
    private float _procTime;
    private float _procDeathTime;
    private bool _procDeathCritKill;
    /// <summary>本次攻击的幅度倍率：普攻 1，放技能时放大。</summary>
    private float _procAmp = 1f;
    /// <summary>放技能时向前扑的距离（世界单位，作用在精灵子节点上，不影响 AI 移动）。</summary>
    private float _procLunge;

    SpriteRenderer[] _spumFlashSrs;
    Color[] _spumFlashBaseline;
    int _spumFlashGen;
    bool _hitFlashRunning;
    /// <summary>白闪中挂起的基准重采（换装 Recache 请求；白闪收尾/攻击打断/复用重置后消费）。
    /// 【2026-11-05 主人报「头部闪白不退」】防把闪白采成永久基准。</summary>
    bool _recachePending;
    bool _lowHpFlashOn;
    float _damagedRecoveryUntil;
    const float DamagedFlashFadeSeconds = 0.28f;

    // —— 受击挤压回弹（squash & stretch）：只压程序化 / Monster 片段动画的怪物，SPUM（玩家、佣兵）不压 ——
    /// <summary>挤压强度：命中瞬间 X 压扁比例（体积守恒感，Y 同步拉长）。</summary>
    const float HitSquashX = 0.22f;
    const float HitSquashY = 0.16f;
    /// <summary>回弹时长（秒，unscaled）。略长于顿帧 0.05s：顿帧期间压住，结束后迅速弹回。</summary>
    const float HitSquashDur = 0.13f;
    float _squashUntil;

    // 程序化模式（无 SPUM 的单位）的「原始色」基准。
    // 闪红若以「当前色」为基准，叠击/多次受击会把脏红采成基准 → 永远卡在全红。
    Color _procBaseColor = Color.white;
    bool _procBaseValid;

    void Awake()
    {
        // 强制用配置值，避免预制体里序列化成 1 导致「看起来没减速」
        moveAnimSpeedScale = GameConfig.MOVE_ANIM_SPEED_SCALE;
        procMoveSpeed = 1.75f;

        _spum = GetComponent<SPUM_Prefabs>();
        _animator = GetComponent<Animator>();
        _costume = GetComponent<HeroCostumeManager>();
        if (_costume == null)
            _costume = GetComponentInChildren<HeroCostumeManager>(true);
        _sr = GetComponent<SpriteRenderer>();
        if (_sr == null)
            _sr = FindMonsterBodySprite() ?? GetComponentInChildren<SpriteRenderer>();

        // SPUM初始化
        if (_spum != null && _spum._anim == null)
        {
            _spum._anim = _animator;
        }
        if (_spum != null && _spum.OverrideController == null && _spum._anim != null)
        {
            // 【2026-12-06 修复】预制体序列化的动画列表可能为空（未跑 PopulateAnimationLists），
            // 照 SPUM 示例 PlayerObj.cs：先检查 allListsHaveItemsExist，空则 PopulateAnimationLists 加载 clips，
            // 再 OverrideControllerInit（它把 IDLE_List/MOVE_List 等填进 StateAnimationPairs）。
            if (!_spum.allListsHaveItemsExist()) _spum.PopulateAnimationLists();
            _spum.OverrideControllerInit();
        }

        // 程序化模式检测：无SPUM且无Animator且有SpriteRenderer → 怪物
        if (_spum == null && _animator == null && _sr != null)
        {
            _procMode = true;
            CacheBaseScale();
        }
        else if (_spum == null && _animator != null && IsMonsterClipController(_animator.runtimeAnimatorController))
        {
            _monsterClipMode = true;
            _procMode = false;
            ConfigureMonsterClipAnimator(_animator);
        }

        if (_spum != null)
            CacheSpumFlashRenderers();
    }

    void CacheSpumFlashRenderers()
    {
        if (_spum == null) return;
        _spumFlashSrs = GetComponentsInChildren<SpriteRenderer>(true);
        _spumFlashBaseline = new Color[_spumFlashSrs.Length];
        for (int i = 0; i < _spumFlashSrs.Length; i++)
        {
            if (_spumFlashSrs[i] != null && !IsShadowRenderer(_spumFlashSrs[i]))
                _spumFlashBaseline[i] = _spumFlashSrs[i].color;
        }
    }

    void RestoreSpumFlashFromBaseline()
    {
        var srs = _spumFlashSrs;
        if (srs == null || _spumFlashBaseline == null) return;
        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null || IsShadowRenderer(srs[i])) continue;
            if (i < _spumFlashBaseline.Length)
                srs[i].color = _spumFlashBaseline[i];
            // 【2026-11-05 主人报「头部闪白不退」】基准数组对不上的部件不再写死白色（那是一个
            // 闪白不退的口子），保持当前色 —— 换装新增部件由 RecacheSpumFlashBaseline 重采。
            else
                continue;
        }
    }


    void RestoreMonsterLocomotionClip()
    {
        if (!_monsterClipMode || _isDead || _attackAnimLock > 0f) return;
        PlayMonsterClip(_isMoving ? "run" : "idle");
    }

    void OnEnable()
    {
        if (_procMode)
            CacheBaseScale();
    }

    void CacheBaseScale()
    {
        if (_sr != null)
        {
            // 挤压回弹进行中必须先还原：否则会把「压扁后的缩放」采成新基准 → 怪物永久变扁
            if (_squashUntil > 0f)
            {
                _squashUntil = 0f;
                _sr.transform.localScale = _procBaseScale;
            }
            _procBaseScale = _sr.transform.localScale;
            _procBasePos = _sr.transform.localPosition;
        }
    }

    /// <summary>
    /// 公开方法：精灵加载后缩放已变化，重新缓存基础缩放
    /// 怪物从对象池取出并调用 LoadSprite 后需要调用此方法
    /// </summary>
    public void RecacheBaseScale()
    {
        CacheBaseScale();
    }

    void Update()
    {
        // 攻击动画锁递减
        if (_attackAnimLock > 0)
        {
            float prev = _attackAnimLock;
            _attackAnimLock -= Time.deltaTime;
            if (prev > 0f && _attackAnimLock <= 0f)
            {
                _attackSpeedMul = 1f; // 加速攻击的倍率随锁结束复位
                if (_monsterClipMode)
                    RestoreMonsterLocomotionClip();
                else if (!_isDead)
                {
                    ResetAttackPoseResiduals();
                    if (_isMoving) ForceResumeMoveAnim();
                    else ForceResumeIdleAnim();
                }
            }
        }

        // 受击动画锁递减：自然播完（没被攻击打断）后按当前移动状态接回 IDLE/MOVE
        if (_hitAnimLock > 0f)
        {
            float prevHit = _hitAnimLock;
            _hitAnimLock -= Time.deltaTime;
            if (prevHit > 0f && _hitAnimLock <= 0f && !_isDead)
            {
                if (_isMoving) ForceResumeMoveAnim();
                else ForceResumeIdleAnim();
            }
        }

        // 程序化动画更新
        if (_procMode)
            UpdateProcedural();

        if (_monsterClipMode)
            StabilizeMonsterBodyTransform();
    }

    /// <summary>
    /// 程序化动画：纯代码实现 idle/move/attack/death
    /// 只修改 scale 和 rotation，不碰 position（避免与AI移动冲突）
    /// </summary>
    void UpdateProcedural()
    {
        if (_sr == null) return;
        _procTime += Time.deltaTime;

        Transform t = _sr.transform;

        if (_isDead)
        {
            // 死亡演出不叠挤压：先把压扁的缩放还原，否则死相会一直保持扁的
            if (_squashUntil > 0f)
            {
                _squashUntil = 0f;
                t.localScale = _procBaseScale;
            }
            _procDeathTime += Time.deltaTime;
            float dt = Mathf.Clamp01(_procDeathTime / procDeathDuration);
            float targetAngle = _flipXFacing ? (-90f * _lastFacingDir) : (90f * _lastFacingDir);
            t.localRotation = Quaternion.Lerp(Quaternion.identity, Quaternion.Euler(0, 0, targetAngle), dt);
            float slideAmt = _procDeathCritKill
                ? GameConfig.CRIT_KILL_DEATH_SLIDE
                : GameConfig.DEATH_SLIDE_NORMAL;
            if (slideAmt > 0.001f)
            {
                float slide = slideAmt * (1f - dt) * -_lastFacingDir;
                t.localPosition = _procBasePos + new Vector3(slide, 0f, 0f);
            }
            Color c = _sr.color;
            c.a = 1f - dt;
            _sr.color = c;
            return;
        }

        if (_attackAnimLock > 0)
        {
            // 攻击动画。_procAmp>1 时是在放技能，整体幅度放大
            float atkProgress = 1f - (_attackAnimLock / _attackAnimDuration);
            float wave = Mathf.Sin(atkProgress * Mathf.PI);
            float amp = Mathf.Max(0.1f, _procAmp);

            if (_procAttackKit == AttackVfxKit.Bow)
            {
                // 弓箭：后拉再前送
                float pull = wave * 0.14f * amp;
                t.localScale = new Vector3(
                    _procBaseScale.x * (1f - pull * 0.6f),
                    _procBaseScale.y * (1f + pull * 0.25f),
                    _procBaseScale.z);
                float tilt = -wave * 8f * amp * _lastFacingDir;
                t.localRotation = Quaternion.Euler(0, 0, tilt);
            }
            else if (_procAttackKit == AttackVfxKit.Orb)
            {
                float pulse = wave * 0.16f * amp;
                t.localScale = new Vector3(
                    _procBaseScale.x * (1f + pulse * 0.3f),
                    _procBaseScale.y * (1f + pulse),
                    _procBaseScale.z);
                // 施法时加一点回摆，别只是干缩放
                t.localRotation = Quaternion.Euler(0, 0, -wave * 6f * (amp - 1f) * _lastFacingDir);
            }
            else
            {
                float stretch = wave * procAttackStretch * amp;
                t.localScale = new Vector3(
                    _procBaseScale.x * (1f + stretch),
                    _procBaseScale.y * (1f - stretch * 0.5f),
                    _procBaseScale.z);
                t.localRotation = Quaternion.Euler(0, 0, -wave * 10f * (amp - 1f) * _lastFacingDir);
            }

            // 前扑：只动精灵子节点，AI 的根节点位移不受影响
            if (_procLunge > 0.0001f)
            {
                float push = wave * _procLunge * _lastFacingDir;
                t.localPosition = _procBasePos + new Vector3(push, wave * _procLunge * 0.25f, 0f);
            }
            else if (t.localPosition != _procBasePos)
                t.localPosition = _procBasePos;
        }
        else if (_isMoving)
        {
            // 攻击结束后把前扑位移还回去，否则会永久偏一格
            if (t.localPosition != _procBasePos) t.localPosition = _procBasePos;
            // 移动：上下弹跳 + 轻微倾斜（底部固定，靠BottomCenter pivot）
            float bounce = Mathf.Abs(Mathf.Sin(_procTime * procMoveSpeed)) * procMoveAmount;
            float tilt = Mathf.Sin(_procTime * procMoveSpeed) * procMoveTilt * _lastFacingDir;
            t.localScale = new Vector3(
                _procBaseScale.x * (1f - bounce * 0.4f),
                _procBaseScale.y * (1f + bounce),
                _procBaseScale.z
            );
            t.localRotation = Quaternion.Euler(0, 0, tilt);
        }
        else
        {
            if (t.localPosition != _procBasePos) t.localPosition = _procBasePos;
            // 站立：呼吸（Y轴轻微缩放，底部固定）
            float breath = Mathf.Sin(_procTime * procIdleSpeed) * procIdleAmount;
            t.localScale = new Vector3(
                _procBaseScale.x * (1f + breath * 0.5f),
                _procBaseScale.y * (1f - breath),
                _procBaseScale.z
            );
            t.localRotation = Quaternion.identity;
        }
        // 注：受击挤压不在这里叠，统一放 LateUpdate
        // （Animator 在 Update 之后写 scale，只有 LateUpdate 才能压过 monsterClipMode 的片段动画）
    }

    /// <summary>
    /// 命中瞬间挤压（squash &amp; stretch）：X 压扁、Y 拉长，再弹回。
    /// 只对程序化 / Monster 片段动画的怪物生效——SPUM（玩家、佣兵）的缩放由动画系统驱动，不抢。
    /// 由 CombatJuice.OnHit 在敌人受击时调用。
    /// </summary>
    public void PunchHitSquash()
    {
        if (_isDead) return;
        // 只压程序化 / Monster 片段动画的怪物；SPUM（玩家、佣兵）的缩放由动画系统全权驱动，不抢
        if (!_procMode && !_monsterClipMode) return;
        _squashUntil = Time.unscaledTime + HitSquashDur;
    }

    /// <summary>
    /// clip 模式（怪物 run.anim）走路的上下起伏：run.anim 只烘焙了 x 位移 + z 倾斜，没有 y 弹跳，
    /// 单靠它走看着像平移。这里在 LateUpdate 把 body(Monsters 子节点) 的 localPosition.y 写成一条
    /// 正弦 bob，压过 Animator 每帧写回的 0。必须在 LateUpdate 写才不被 Animator 抹掉。
    /// 站定 / 攻击 / 受击 / 死亡时不写，交给 Animator 的 idle/attack/dead 片段，y 自然归零。
    /// 只碰 body 的 y，x 位移与 z 钳制仍归 run.anim / Stabilize，AI 位移在更高层不受影响。
    /// </summary>
    void ApplyMonsterWalkBob()
    {
        if (!_monsterClipMode || !_isMoving || _isDead
            || _attackAnimLock > 0f || _hitAnimLock > 0f)
            return;
        Transform body = GetMonsterBodyTransform();
        if (body == null) return;

        // 幅度是世界单位，换算成 body 的 local：body 的 localPosition 在父(Visual 根)坐标系下，
        // 父的 lossyScale 含 MoveRoot.rootScale（普通/精英差 1.3 倍），不换算会让精英弹得更高。
        Transform parent = body.parent;
        float lossy = parent != null ? Mathf.Max(0.001f, Mathf.Abs(parent.lossyScale.y)) : 1f;
        float ampLocal = clipWalkBobAmount / lossy;
        // 相位按实例 id 错开，避免一波怪齐刷刷一起起伏。
        float phase = Time.time * clipWalkBobSpeed + (GetInstanceID() & 0x7fff) * 0.001f;
        float bob = Mathf.Abs(Mathf.Sin(phase)) * ampLocal;
        Vector3 lp = body.localPosition;
        if (Mathf.Abs(lp.y - bob) > 0.0001f)
            body.localPosition = new Vector3(lp.x, bob, lp.z);
    }

    /// <summary>把挤压系数叠到本帧最终 localScale 上。由 LateUpdate 调用，才能压过 Animator。</summary>
    void ApplyHitSquash()
    {
        Transform t = _sr != null ? _sr.transform : transform;
        if (_squashUntil <= 0f || t == null) return;
        float left = _squashUntil - Time.unscaledTime;
        if (left <= 0f)
        {
            _squashUntil = 0f;
            return;
        }
        // k: 1 → 0。sin 曲线在 k=1 附近斜率≈0 → 顿帧期间压住最深，之后迅速弹回
        float k = Mathf.Clamp01(left / HitSquashDur);
        float amp = Mathf.Sin(k * Mathf.PI * 0.5f);
        t.localScale = new Vector3(
            t.localScale.x * (1f - HitSquashX * amp),
            t.localScale.y * (1f + HitSquashY * amp),
            t.localScale.z);
    }

    /// <summary>
    /// 设置移动状态（站立/移动切换）
    /// 注意：朝向翻转由 UnitBase.ApplyFacing() 统一处理，这里不再重复翻转
    /// </summary>
    public void SetMove(bool isMoving, int facingDir = 1)
    {
        if (_isDead) return;

        _lastFacingDir = facingDir;
        bool stateChanged = _isMoving != isMoving;
        _isMoving = isMoving;

        // 攻击锁期间不切 MOVE/IDLE，避免出手中途闪站立；锁结束后 ForceResumeMoveAnim
        if (_attackAnimLock > 0f)
        {
            // 2026-09-27 主人反馈：「打死敌人后前往下一个敌人时会切到站立动作，然后滑步过去」。
            // 原因：锁期间一律不切动画，攻击末帧/IDLE 会一直挂着，而位移（UnitBase 的 velocity）已经下发
            // → 身体在动、动画是站着的，看起来就是滑步。
            // 修法：锁期间**从静止转为移动**（= 这一击已经打完、要去赶下一个目标）时强制补播 MOVE；
            // 原地不动（isMoving=false）时保持原样，仍然不许中途闪站立。
            if (stateChanged && isMoving)
                ForceResumeMoveAnim();
            else
                ApplyMoveAnimSpeed(isMoving);
            return;
        }

        // 受击动画期间不切 MOVE/IDLE，避免 DAMAGED 被立刻盖掉；
        // 自然播完由 _hitAnimLock 结束逻辑接回，轮到攻击则被 ATTACK 打断
        if (_hitAnimLock > 0f)
        {
            ApplyMoveAnimSpeed(isMoving);
            return;
        }

        // SPUM模式
        if (_spum != null && _spum.OverrideController != null)
        {
            if (stateChanged)
            {
                try
                {
                    _spum.PlayAnimation(isMoving ? PlayerState.MOVE : PlayerState.IDLE, 0);
                }
                catch { /* SPUM列表为空时静默跳过 */ }
            }
            ApplyMoveAnimSpeed(isMoving);
        }
        // 原生Animator模式
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                if (stateChanged)
                    PlayMonsterClip(isMoving ? "run" : "idle");
            }
            else if (stateChanged)
            {
                _animator.SetBool("1_Move", isMoving);
                _animator.SetBool("IsMoving", isMoving);
            }
            ApplyMoveAnimSpeed(isMoving);
        }
    }

    /// <summary>清掉攻击残留倾斜/拉伸，避免弓/法定格歪身。</summary>
    void ResetAttackPoseResiduals()
    {
        if (_procMode && _sr != null)
        {
            _sr.transform.localRotation = Quaternion.identity;
            if (_procBaseScale.sqrMagnitude > 1e-8f)
                _sr.transform.localScale = _procBaseScale;
            if (_sr.transform.localPosition != _procBasePos)
                _sr.transform.localPosition = _procBasePos;
        }
    }

    /// <summary>强制回到 MOVE 态，跳过 stateChanged 守卫。供职业冲锋等需要硬切走路动画的场景。</summary>
    public void ForceWalkAnim()
    {
        if (_isDead) return;
        _attackAnimLock = 0f;
        _hitAnimLock = 0f;
        _isMoving = true;
        ResetAttackPoseResiduals();
        if (_spum != null && _spum.OverrideController != null)
        {
            ForcePlaySpum(PlayerState.MOVE, 0);
            ApplyMoveAnimSpeed(true);
            return;
        }
        if (_animator != null && !_monsterClipMode)
        {
            _animator.SetBool("1_Move", true);
            _animator.SetBool("IsMoving", true);
            ApplyMoveAnimSpeed(true);
        }
    }

    /// <summary>攻击锁结束后若仍在移动，强制回到 MOVE（否则 SPUM 停在 ATTACK 末帧）。</summary>
    void ForceResumeMoveAnim()
    {
        if (_isDead || !_isMoving) return;
        ResetAttackPoseResiduals();
        if (_spum != null && _spum.OverrideController != null)
        {
            ForcePlaySpum(PlayerState.MOVE, 0);
            ApplyMoveAnimSpeed(true);
            return;
        }
        if (_animator != null && !_monsterClipMode)
        {
            _animator.SetBool("1_Move", true);
            _animator.SetBool("IsMoving", true);
            ApplyMoveAnimSpeed(true);
        }
    }

    /// <summary>攻击锁结束后站桩：强制回 IDLE，避免弓/法攻击末帧定格歪身。</summary>
    void ForceResumeIdleAnim()
    {
        if (_isDead || _isMoving) return;
        ResetAttackPoseResiduals();
        if (_spum != null && _spum.OverrideController != null)
        {
            ForcePlaySpum(PlayerState.IDLE, 0);
            ApplyMoveAnimSpeed(false);
            return;
        }
        if (_animator != null && !_monsterClipMode)
        {
            _animator.SetBool("1_Move", false);
            _animator.SetBool("IsMoving", false);
            ApplyMoveAnimSpeed(false);
        }
    }

    void ForcePlaySpum(PlayerState state, int index)
    {
        if (_spum == null) return;
        try
        {
            // 先切一次其它态再切目标，迫使 SPUM 离开 ATTACK 末帧
            if (state == PlayerState.IDLE)
                _spum.PlayAnimation(PlayerState.MOVE, 0);
            else
                _spum.PlayAnimation(PlayerState.IDLE, 0);
            _spum.PlayAnimation(state, index);
        }
        catch { }
        if (_animator != null)
        {
            try
            {
                string stateName = state == PlayerState.MOVE ? "MOVE" : "IDLE";
                if (!_animator.HasState(0, Animator.StringToHash(stateName)))
                    stateName = state == PlayerState.MOVE ? "1_Move" : "0_Idle";
                if (_animator.HasState(0, Animator.StringToHash(stateName)))
                    _animator.Play(stateName, 0, 0f);
            }
            catch { }
        }
    }

    void ApplyMoveAnimSpeed(bool isMoving)
    {
        // 受击 recovery / DAMAGED 动画期间保持受击专用速率，不被移动倍率压慢
        if (InDamagedRecovery() || _hitAnimLock > 0f)
        {
            ApplyAnimatorSpeed(GameConfig.DAMAGED_ANIM_SPEED);
            return;
        }
        // 加速攻击演出期间（如引导塔克清场）：攻击锁内保持攻击倍率，不被站立/移动速率覆盖
        if (_attackAnimLock > 0f && _attackSpeedMul > 1f)
        {
            ApplyAnimatorSpeed(_attackSpeedMul);
            return;
        }
        float spd = isMoving ? moveAnimSpeedScale : 1f;
        ApplyAnimatorSpeed(spd);
    }

    void ApplyAnimatorSpeed(float spd)
    {
        if (_animator != null) _animator.speed = spd;
        if (_spum != null && _spum._anim != null && _spum._anim != _animator)
            _spum._anim.speed = spd;
    }

    void LateUpdate()
    {
        if (_monsterClipMode)
        {
            StabilizeMonsterBodyTransform();
            ApplyMonsterWalkBob();
        }

        // 受击挤压：必须在 LateUpdate 叠——Animator 会在 Update 之后重写 scale，早于此会被抹掉
        ApplyHitSquash();

        // 受击中每帧锁住 DAMAGED 速率；移动中锁移动倍率（SPUM PlayAnimation 可能把 speed 打回 1）
        if (!_isDead && (InDamagedRecovery() || _hitAnimLock > 0f))
            ApplyAnimatorSpeed(GameConfig.DAMAGED_ANIM_SPEED);
        else if (_isMoving && !_isDead)
            ApplyMoveAnimSpeed(true);

        // 攻击全程 SPUM 会改武器贴图/ItemPath，LateUpdate 脏检查回填（比协程只补 2 帧更稳）
        if (_attackAnimLock > 0f)
        {
            var costume = GetCostumeManager();
            if (costume != null)
            {
                costume.ReapplyWeaponVisuals();
                costume.SuppressUnequippedSecondaryHand();
            }
        }
    }

    HeroCostumeManager GetCostumeManager()
    {
        if (_costume == null)
            _costume = HeroCostumeManager.Instance;
        return _costume;
    }

    void ResyncWeaponBeforeSpumAttack()
    {
        var costume = GetCostumeManager();
        if (costume != null)
            costume.ReapplyWeaponVisuals();
    }

    /// <summary>绑定 Prefabs/Monster/ani 下的 idle/run/attack/dead 片段动画。</summary>
    public void EnableMonsterClipAnimator(SpriteRenderer bodySr = null)
    {
        _procMode = false;
        _monsterClipMode = true;
        _monsterBody = null;
        if (bodySr != null)
            _sr = bodySr;
        if (_sr == null)
            _sr = FindMonsterBodySprite() ?? GetComponentInChildren<SpriteRenderer>(true);

        if (_animator == null)
            _animator = GetComponent<Animator>();
        if (_animator == null)
            _animator = gameObject.AddComponent<Animator>();

        _animator.enabled = true;
        var ctrl = LoadSanitizedMonsterClipController();
        if (ctrl != null)
            _animator.runtimeAnimatorController = ctrl;

        if (!IsMonsterClipController(_animator.runtimeAnimatorController))
        {
            _monsterClipMode = false;
            ForceProceduralMode(_sr);
            return;
        }

        ConfigureMonsterClipAnimator(_animator);
    }

    /// <summary>强制程序化动画（无 Monster 控制器时的兜底）</summary>
    public void ForceProceduralMode(SpriteRenderer bodySr = null)
    {
        _monsterClipMode = false;
        if (_animator != null)
        {
            Destroy(_animator);
            _animator = null;
        }
        _spum = null;
        if (bodySr != null)
            _sr = bodySr;
        if (_sr == null)
            _sr = FindMonsterBodySprite() ?? GetComponentInChildren<SpriteRenderer>(true);
        _procMode = _sr != null;
        if (_procMode)
            CacheBaseScale();
    }

    /// <summary>优先用 Monsters 子节点，避免误绑到 HPBar 导致「怪不动」</summary>
    SpriteRenderer FindMonsterBodySprite()
    {
        Transform body = transform.Find("Monsters");
        if (body != null)
        {
            var s = body.GetComponent<SpriteRenderer>();
            if (s != null) return s;
        }
        var all = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            Transform p = all[i].transform;
            bool underHp = false;
            while (p != null && p != transform)
            {
                if (p.name == "HPBar") { underHp = true; break; }
                p = p.parent;
            }
            if (!underHp) return all[i];
        }
        return null;
    }

    /// <summary>我方近战命中延迟（unscaled 秒）。</summary>
    public float GetAllyMeleeHitDelay()
    {
        return _baseAttackDuration * GameConfig.ALLY_MELEE_HIT_NORM;
    }

    public bool InDamagedRecovery() => Time.unscaledTime < _damagedRecoveryUntil;
    /// <summary>受击白闪协程进行中（低血闪红需让路）。</summary>
    public bool HitFlashRunning => _hitFlashRunning;
    /// <summary>攻击动画锁定中（出手未结束，AI 不得换目标/滑步）。</summary>
    public bool InAttackLock => _attackAnimLock > 0f;


}
