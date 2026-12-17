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

    static bool IsMonsterClipController(RuntimeAnimatorController ctrl)
    {
        if (ctrl == null) return false;
        if (ctrl.name == "Monster") return true;
        if (ctrl is AnimatorOverrideController over)
        {
            var baseCtrl = over.runtimeAnimatorController;
            return baseCtrl != null && baseCtrl.name == "Monster";
        }
        return false;
    }

    static RuntimeAnimatorController LoadMonsterClipController()
    {
        if (_monsterClipController == null)
            _monsterClipController = Resources.Load<RuntimeAnimatorController>("Prefabs/Monster/ani/Monster");
        return _monsterClipController;
    }

    /// <summary>拷贝 ani 片段并去掉空事件；z 钳制由 .anim 内烘焙的常 0 曲线 + LateUpdate 的 StabilizeMonsterBodyTransform 兜底。</summary>
    static RuntimeAnimatorController LoadSanitizedMonsterClipController()
    {
        if (_sanitizedMonsterClipController != null && _monsterSanitizeVersionApplied == MonsterSanitizeVersion)
            return _sanitizedMonsterClipController;

        _sanitizedMonsterClipController = null;
        var baseCtrl = LoadMonsterClipController();
        if (baseCtrl == null) return null;

        var over = new AnimatorOverrideController(baseCtrl);
        var clips = over.animationClips;
        for (int i = 0; i < clips.Length; i++)
        {
            var src = clips[i];
            if (src == null) continue;
            over[src.name] = SanitizeMonsterTransformClip(src);
        }
        _sanitizedMonsterClipController = over;
        _monsterSanitizeVersionApplied = MonsterSanitizeVersion;
        return _sanitizedMonsterClipController;
    }

    static AnimationClip SanitizeMonsterTransformClip(AnimationClip source)
    {
        if (source == null) return null;

        // 运行时 SetCurve 对非 Legacy 片段无效（只会刷报错）；z=0 已由 .anim 内烘焙曲线保证
        var clip = UnityEngine.Object.Instantiate(source);
        clip.name = source.name;
        StripEmptyAnimationEvents(clip);
        return clip;
    }

    void ConfigureMonsterClipAnimator(Animator animator)
    {
        if (animator == null) return;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var ctrl = LoadSanitizedMonsterClipController();
        if (ctrl != null)
            animator.runtimeAnimatorController = ctrl;
        SanitizeMonsterClipEvents(animator.runtimeAnimatorController);
        PlayMonsterClip("idle");
        StabilizeMonsterBodyTransform();
    }

    /// <summary>ani 片段里若留了空 AnimationEvent，Unity 会刷报错。</summary>
    static void SanitizeMonsterClipEvents(RuntimeAnimatorController ctrl)
    {
        if (ctrl == null) return;
        var clips = ctrl.animationClips;
        if (clips == null) return;
        for (int i = 0; i < clips.Length; i++)
            StripEmptyAnimationEvents(clips[i]);
    }

    static void StripEmptyAnimationEvents(AnimationClip clip)
    {
        if (clip == null) return;
        var evts = clip.events;
        if (evts == null || evts.Length == 0) return;
        int keep = 0;
        for (int i = 0; i < evts.Length; i++)
        {
            if (!string.IsNullOrEmpty(evts[i].functionName))
                keep++;
        }
        if (keep == evts.Length) return;
        if (keep == 0)
        {
            clip.events = System.Array.Empty<AnimationEvent>();
            return;
        }
        var filtered = new AnimationEvent[keep];
        int w = 0;
        for (int i = 0; i < evts.Length; i++)
        {
            if (!string.IsNullOrEmpty(evts[i].functionName))
                filtered[w++] = evts[i];
        }
        clip.events = filtered;
    }

    Transform GetMonsterBodyTransform()
    {
        if (_monsterBody != null) return _monsterBody;
        if (_sr != null)
        {
            _monsterBody = _sr.transform;
            return _monsterBody;
        }
        _monsterBody = transform.Find("Monsters");
        return _monsterBody;
    }

    /// <summary>
    /// ani 片段已按 scale=1 录制；仅修正 Visual 内 Monsters 贴图节点 z=0。
    /// 战斗位移在 MonsterBody 父级，互不干扰。
    /// </summary>
    public void StabilizeMonsterBodyTransform()
    {
        if (!_monsterClipMode) return;
        Transform body = GetMonsterBodyTransform();
        if (body == null) return;

        // 只钉 z，不覆盖 Animator 驱动的 scale/xy/rotation
        Vector3 lp = body.localPosition;
        if (Mathf.Abs(lp.z) > 0.0001f)
            body.localPosition = new Vector3(lp.x, lp.y, 0f);
    }

    void PlayMonsterClip(string stateName)
    {
        if (!_monsterClipMode || _animator == null || string.IsNullOrEmpty(stateName)) return;
        _animator.Play(stateName, 0, 0f);
    }

    float GetMonsterClipLength(string stateName, float fallback)
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return fallback;
        var clips = _animator.runtimeAnimatorController.animationClips;
        if (clips == null) return fallback;
        for (int i = 0; i < clips.Length; i++)
        {
            var c = clips[i];
            if (c != null && c.name == stateName)
                return Mathf.Max(0.05f, c.length);
        }
        return fallback;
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

    /// <summary>攻击出手时打断受击白闪、recovery 与 DAMAGED 动画（轮到攻击立即切攻击动作）。</summary>
    public void InterruptDamaged()
    {
        _damagedRecoveryUntil = 0f;
        // 直接清 0：攻击动画立刻接管，不触发 Update 里「受击锁自然结束 → 回 IDLE」的恢复
        _hitAnimLock = 0f;
        _spumFlashGen++;
        _hitFlashRunning = false;
        RestoreSpumFlashColors();
        FlushPendingSpumRecache();   // 白闪被攻击打断 = 已回基准色，补采换装挂起的基准（2026-11-05）
        if (!_isMoving)
            ApplyAnimatorSpeed(1f);
    }

    /// <summary>
    /// 播放攻击动画。传入武器套装可选中 SPUM 里的弓/法术专用挥击。
    /// speedMul>1 时加速播放并把动画锁同步压短（2026-10-10 引导演出用；默认 1 不改变任何现有行为）；
    /// forceRestart 允许在攻击锁内打断重播（SPUM 同状态重触发需先从其它态过一遍）。
    /// </summary>
    public void PlayAttack(AttackVfxKit kit = AttackVfxKit.MeleeSlash, bool isCritAmp = false, float lockCap = -1f,
        float speedMul = 1f, bool forceRestart = false)
    {
        if (_isDead) return;
        InterruptDamaged();
        if (_attackAnimLock > 0 && !forceRestart) return; // 动画锁定中
        _attackSpeedMul = Mathf.Max(1f, speedMul);
        float lockDur = _baseAttackDuration;
        // 攻速表间隔短于默认 0.5s 锁时，钳锁时长，否则游侠 0.5s 间隔会被动画锁吃掉
        if (lockCap > 0.05f)
            lockDur = Mathf.Clamp(Mathf.Min(_baseAttackDuration, lockCap), 0.18f, _baseAttackDuration);
        // 加速播放时锁同步压短：动画播完即解锁，不占后续节奏
        lockDur /= _attackSpeedMul;
        _attackAnimDuration = lockDur;
        _attackAnimLock = lockDur;
        _procAttackKit = kit;
        _procAmp = isCritAmp ? GameConfig.ALLY_MELEE_CRIT_AMP : 1f;
        _procLunge = 0f;

        // SPUM模式
        if (_spum != null && _spum.OverrideController != null)
        {
            ResyncWeaponBeforeSpumAttack();
            int atkIdx = ResolveSpumAttackIndex(kit);
            try
            {
                if (forceRestart)
                    ForcePlaySpum(PlayerState.ATTACK, atkIdx); // 锁内重播：先从其它态过一遍，强触发 ATTACK
                else
                    _spum.PlayAnimation(PlayerState.ATTACK, atkIdx);
            }
            catch { }
            ResyncWeaponBeforeSpumAttack();
            // 弓/法 clip 常长于默认 0.5s；锁对齐片段，避免末帧定格歪身
            float clipLen = GetSpumAttackClipLength(atkIdx, _baseAttackDuration);
            if (kit == AttackVfxKit.Bow || kit == AttackVfxKit.Orb)
                clipLen = Mathf.Max(clipLen, _baseAttackDuration * 1.35f);
            // 加速播放：锁跟片段一起压短
            clipLen /= _attackSpeedMul;
            _attackAnimDuration = clipLen;
            _attackAnimLock = clipLen;
        }
        // 原生Animator模式
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                PlayMonsterClip("attack");
                _attackAnimDuration = GetMonsterClipLength("attack", _baseAttackDuration) / _attackSpeedMul;
                _attackAnimLock = _attackAnimDuration;
            }
            else
            {
                SetTriggerSafe("2_Attack");
                SetTriggerSafe("Attack");
                SetTriggerSafe("attack");
            }
        }
        // 程序化模式：Update自动处理攻击拉伸
    }

    float GetSpumAttackClipLength(int attackIndex, float fallback)
    {
        var list = _spum != null ? _spum.ATTACK_List : null;
        if (list == null || attackIndex < 0 || attackIndex >= list.Count || list[attackIndex] == null)
            return Mathf.Max(0.2f, fallback);
        float len = list[attackIndex].length;
        return len > 0.05f ? len : Mathf.Max(0.2f, fallback);
    }

    [Header("技能动作（怪物放技能时的夸张程度）")]
    [Tooltip("放技能时的幅度倍率：1=和普攻一样")]
    public float procSkillAmp = 2.2f;
    [Tooltip("放技能时向前扑的距离（世界单位）")]
    public float procSkillLunge = 0.22f;
    [Tooltip("放技能的动作时长")]
    public float procSkillDuration = 0.6f;

    /// <summary>
    /// 释放技能的动作：比普攻幅度大一截，外加一个向前扑的位移。
    /// 位移只作用在精灵子节点上，不动根节点，免得和 AI 寻路打架。
    /// 技能必须能打断普攻动画锁，否则刚普攻完放技能会看不到动作。
    /// </summary>
    public void PlaySkillCast(AttackVfxKit kit = AttackVfxKit.MeleeSlash, float ampMul = 1f)
    {
        if (_isDead) return;

        // 技能出手同样要立即打断 DAMAGED（与普攻 PlayAttack 同口径）
        InterruptDamaged();

        _attackAnimDuration = Mathf.Max(0.2f, procSkillDuration);
        _attackAnimLock = _attackAnimDuration;
        _procAttackKit = kit;
        _procAmp = Mathf.Max(1f, procSkillAmp * Mathf.Max(0.1f, ampMul));
        // 远程施法原地不动更合理，近战才往前扑
        _procLunge = kit == AttackVfxKit.MeleeSlash ? procSkillLunge : procSkillLunge * 0.35f;

        if (_spum != null && _spum.OverrideController != null)
        {
            ResyncWeaponBeforeSpumAttack();
            try { _spum.PlayAnimation(PlayerState.ATTACK, ResolveSpumAttackIndex(kit)); }
            catch { }
            ResyncWeaponBeforeSpumAttack();
        }
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                PlayMonsterClip("attack");
                _attackAnimDuration = GetMonsterClipLength("attack", procSkillDuration);
                _attackAnimLock = _attackAnimDuration;
            }
            else
            {
                SetTriggerSafe("3_Skill");
                SetTriggerSafe("2_Attack");
                SetTriggerSafe("Attack");
            }
        }
    }

    // 套装 → ATTACK_List 下标，首次解析后缓存
    readonly System.Collections.Generic.Dictionary<AttackVfxKit, int> _spumAttackIndex
        = new System.Collections.Generic.Dictionary<AttackVfxKit, int>();

    /// <summary>
    /// 在 SPUM 的 ATTACK 片段里按名字挑对应武器的挥击。
    /// SPUM 命名形如 0_Attack_Bow / 1_Skill_Bow / 0_Attack_Magic / 0_Attack_Normal。
    /// </summary>
    int ResolveSpumAttackIndex(AttackVfxKit kit)
    {
        if (_spumAttackIndex.TryGetValue(kit, out int cached)) return cached;

        int index = 0;
        var list = _spum != null ? _spum.ATTACK_List : null;
        if (list != null && list.Count > 1)
        {
            string[] keys = KeywordsFor(kit);
            int fallback = -1;
            for (int i = 0; i < list.Count && index == 0; i++)
            {
                if (list[i] == null) continue;
                string n = list[i].name.ToLowerInvariant();
                for (int k = 0; k < keys.Length; k++)
                {
                    if (n.IndexOf(keys[k], System.StringComparison.Ordinal) < 0) continue;
                    // 优先普攻片段（Attack_），技能片段（Skill_）只作备选
                    if (n.IndexOf("skill", System.StringComparison.Ordinal) >= 0)
                    {
                        if (fallback < 0) fallback = i;
                    }
                    else
                    {
                        index = i;
                    }
                    break;
                }
            }
            if (index == 0 && fallback >= 0) index = fallback;
        }

        _spumAttackIndex[kit] = index;
        return index;
    }

    static string[] KeywordsFor(AttackVfxKit kit)
    {
        switch (kit)
        {
            case AttackVfxKit.Bow: return new[] { "bow", "arrow", "range" };
            case AttackVfxKit.Orb: return new[] { "magic", "staff", "wand", "cast" };
            default: return new[] { "normal", "sword", "melee" };
        }
    }

    /// <summary>
    /// 播放死亡动画（facingDir 用于程序化后倒方向）
    /// </summary>
    public void PlayDeath(int facingDir = 0, bool isCritKill = false)
    {
        _isDead = true;
        _isMoving = false;
        _hitAnimLock = 0f;
        _damagedRecoveryUntil = 0f;
        _procDeathTime = 0f;
        _procDeathCritKill = isCritKill;
        if (facingDir != 0) _lastFacingDir = facingDir;

        if (_spum != null && _spum.OverrideController != null)
        {
            try
            {
                _spum.PlayAnimation(PlayerState.DEATH, 0);
            }
            catch { }
        }
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                PrepareMonsterClipDeathFacing(facingDir);
                PlayMonsterClip("dead");
            }
            else
            {
                _animator.SetBool("isDeath", true);
                _animator.SetBool("IsDead", true);
                SetTriggerSafe("Death");
                SetTriggerSafe("3_Death");
            }
        }
    }

    void PrepareMonsterClipDeathFacing(int facingDir)
    {
        if (_sr == null) return;
        _sr.flipX = false;
        Transform body = GetMonsterBodyTransform();
        if (body == null) return;
        // 朝向已在 Monster Visual 根节点镜像，此处保持 Monsters 子节点 scale 为正，避免死亡动画双重翻转
        float absX = Mathf.Max(0.001f, Mathf.Abs(body.localScale.x));
        body.localScale = new Vector3(absX, body.localScale.y, body.localScale.z);
    }

    public void SetFlipXFacing(bool on) => _flipXFacing = on;

    /// <summary>
    /// 播放眩晕/Debuff 动画（SPUM 的 DEBUFF）。
    /// </summary>
    public void PlayDebuff()
    {
        if (_isDead) return;
        if (_spum != null && _spum.OverrideController != null)
        {
            try
            {
                _spum.PlayAnimation(PlayerState.DEBUFF, 0);
            }
            catch { }
            if (_animator != null)
                _animator.SetBool("5_Debuff", true);
        }
        else if (_animator != null)
        {
            _animator.SetBool("5_Debuff", true);
            SetTriggerSafe("Debuff");
            SetTriggerSafe("5_Debuff");
        }
    }

    public void ClearDebuff()
    {
        if (_animator != null)
            _animator.SetBool("5_Debuff", false);
        if (_spum != null && _spum.OverrideController != null)
        {
            try { _spum.PlayAnimation(PlayerState.IDLE, 0); }
            catch { }
        }
    }

    /// <summary>
    /// 播放受伤。playHitAnim=false 时只闪白不播 DAMAGED 动画。
    /// DAMAGED 播放期间轮到攻击：PlayAttack/PlaySkillCast 会立即打断它改播攻击动画。
    /// </summary>
    public void PlayDamaged(bool playHitAnim = true)
    {
        if (_isDead) return;

        // 正在出手（攻击动画锁内）受击：只闪白，绝不反向打断攻击动画
        if (playHitAnim && _attackAnimLock > 0f)
            playHitAnim = false;

        // 播受击动画、或站立仅闪白：短硬直防滑步；走路仅闪白不锁移动
        bool lockRecovery = playHitAnim || !_isMoving;
        if (lockRecovery)
        {
            float recovery = DamagedFlashFadeSeconds / Mathf.Max(0.01f, GameConfig.DAMAGED_ANIM_SPEED);
            _damagedRecoveryUntil = Time.unscaledTime + recovery;
        }
        else
            _damagedRecoveryUntil = 0f;

        if (playHitAnim)
        {
            bool clipPlayed = false;
            float hitLen = HitAnimFallbackDuration;
            // SPUM模式（玩家、佣兵）
            if (_spum != null && _spum.OverrideController != null)
            {
                var damagedList = _spum.DAMAGED_List;
                try
                {
                    _spum.PlayAnimation(PlayerState.DAMAGED, 0);
                    clipPlayed = damagedList != null && damagedList.Count > 0 && damagedList[0] != null;
                    if (clipPlayed && damagedList[0].length > 0.05f)
                        hitLen = damagedList[0].length;
                }
                catch { clipPlayed = false; }
            }
            // 原生Animator模式（触发器对怪物片段控制器是安全空操作，保持旧行为照刷）
            else if (_animator != null)
            {
                SetTriggerSafe("Damaged");
                SetTriggerSafe("4_Damaged");
                SetTriggerSafe("Hit");
                // 怪物片段控制器没有 DAMAGED 状态：不武装受击动画锁，只保留旧的提速/闪白
                clipPlayed = !_monsterClipMode;
            }

            if (clipPlayed)
            {
                // 动画锁与受击速率（1.2 倍速）对齐：播完前不许 SetMove 切走，自然播完自动接回 IDLE/MOVE
                _hitAnimDuration = hitLen / Mathf.Max(0.01f, GameConfig.DAMAGED_ANIM_SPEED);
                _hitAnimLock = _hitAnimDuration;
            }
            ApplyAnimatorSpeed(GameConfig.DAMAGED_ANIM_SPEED);
        }

        // 程序化模式：受伤时短暂闪烁
        if (_procMode && _sr != null)
        {
            StartCoroutine(ProcDamagedFlash());
        }
        // SPUM/Hero：身体贴图白闪
        else if (_spum != null)
        {
            StartCoroutine(SpumDamagedFlash());
        }
    }

    public void RestoreSpumFlashColors()
    {
        if (_spum == null) return;
        // 禁止在此重采 baseline：白闪/脏色会被当成永久发色
        RestoreSpumFlashFromBaseline();
    }

    /// <summary>换装完成后重新采集 SPUM 基准色。</summary>
    public void RecacheSpumFlashBaseline()
    {
        if (_spum == null) return;
        // 【2026-11-05 主人报「头部闪白不退」】白闪进行中部件全是闪白色，此刻重采会把白写成
        // 永久基准（还原永远停在白）。挂起到白闪协程收尾 / 攻击打断 / 复用重置时再采。
        if (_hitFlashRunning) { _recachePending = true; return; }
        _recachePending = false;
        CacheSpumFlashRenderers();
    }

    /// <summary>白闪彻底收尾（gen 未被接管）后消费挂起的基准重采。</summary>
    void FlushPendingSpumRecache()
    {
        if (!_recachePending) return;
        _recachePending = false;
        CacheSpumFlashRenderers();
    }

    System.Collections.IEnumerator SpumDamagedFlash()
    {
        int gen = ++_spumFlashGen;
        _hitFlashRunning = true;
        // 闪白期间禁止把白闪采成基准，否则还原会永远停在白色
        if (_spumFlashBaseline == null || _spumFlashSrs == null || _spumFlashSrs.Length == 0)
            CacheSpumFlashRenderers();
        var srs = _spumFlashSrs;
        if (srs == null || srs.Length == 0 || _spumFlashBaseline == null)
        {
            if (gen == _spumFlashGen) _hitFlashRunning = false;
            yield break;
        }

        // 叠击：先回到基准再瞬间拉白，避免从半白继续错基准
        RestoreSpumFlashFromBaseline();

        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            if (IsShadowRenderer(srs[i])) continue;
            var c = _spumFlashBaseline[i];
            srs[i].color = new Color(1f, 1f, 1f, c.a);
        }

        float dur = DamagedFlashFadeSeconds;
        float t = 0f;
        while (t < dur)
        {
            if (gen != _spumFlashGen || _isDead)
            {
                if (gen == _spumFlashGen) _hitFlashRunning = false;
                yield break;
            }
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] == null) continue;
                if (IsShadowRenderer(srs[i])) continue;
                var baseC = _spumFlashBaseline[i];
                var white = new Color(1f, 1f, 1f, baseC.a);
                srs[i].color = Color.Lerp(white, baseC, u);
            }
            yield return null;
        }

        if (gen != _spumFlashGen || _isDead)
        {
            if (gen == _spumFlashGen) _hitFlashRunning = false;
            yield break;
        }
        RestoreSpumFlashFromBaseline();
        _hitFlashRunning = false;
        FlushPendingSpumRecache();
    }

    static bool IsShadowRenderer(SpriteRenderer sr)
    {
        if (sr == null || sr.gameObject == null) return false;
        if (HeroWeaponRig.IsShieldRenderer(sr)) return false;
        string n = sr.gameObject.name;
        return n.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    System.Collections.IEnumerator ProcDamagedFlash()
    {
        int gen = ++_spumFlashGen;
        _hitFlashRunning = true;
        if (_sr == null)
        {
            if (gen == _spumFlashGen) _hitFlashRunning = false;
            yield break;
        }
        Color baseColor;
        if (_procBaseValid) baseColor = _procBaseColor;
        else { EnsureProcBase(); baseColor = _procBaseColor; }
        Color hitColor = new Color(1f, 0.3f, 0.3f, baseColor.a);
        _sr.color = hitColor;
        float dur = DamagedFlashFadeSeconds;
        float t = 0f;
        while (t < dur)
        {
            if (gen != _spumFlashGen || _isDead || _sr == null)
            {
                if (gen == _spumFlashGen) _hitFlashRunning = false;
                yield break;
            }
            t += Time.unscaledDeltaTime;
            _sr.color = Color.Lerp(hitColor, baseColor, Mathf.Clamp01(t / dur));
            yield return null;
        }
        if (gen == _spumFlashGen && _sr != null && !_isDead)
            _sr.color = baseColor;
        if (gen == _spumFlashGen) _hitFlashRunning = false;
    }

    /// <summary>
    /// 程序化单位的原始色基准：只在「非闪红」状态下采集一次，之后永远以它为还原目标。
    /// 若以当前色为基准，连续受击会把脏红采成基准 → 全身卡红不还原。
    /// </summary>
    void EnsureProcBase()
    {
        if (_procBaseValid || _sr == null) return;
        _procBaseColor = _sr.color;
        _procBaseValid = true;
    }

    /// <summary>
    /// 【2026-10-26 词缀怪】显式设置程序化闪白的还原基准色。
    /// 词缀怪染色后调这一口，防止受击闪白结束后按旧基准（白）还原、把染色洗掉。
    /// </summary>
    public void SetProcBaseColor(Color c)
    {
        _procBaseColor = c;
        _procBaseValid = true;
    }

    /// <summary>
    /// 强制清掉低血红 / 受击闪的残留染色。
    /// 剧情结算（牧师入队疗伤）等场合用：血量已回满，但染色可能因协程中断卡住。
    /// </summary>
    public void ForceClearTint()
    {
        _lowHpFlashOn = false;
        _spumFlashGen++;          // 让还在跑的闪白/闪红协程下次判断即退出
        _hitFlashRunning = false;
        RestoreSpumFlashFromBaseline();
        if (_sr != null)
        {
            EnsureProcBase();
            _sr.color = _procBaseColor;
        }
    }

    /// <summary>
    /// 关闭低血闪红并还原染色（2026-09-28 主人拍板：玩家不再身上闪红，改屏幕边缘闪红）。
    /// 不动受击白闪：HitFlashRunning / 协程一概不碰，白闪每帧重写颜色，这里还原不会打断它。
    /// </summary>
    public void CancelLowHpFlash()
    {
        if (!_lowHpFlashOn) return;
        _lowHpFlashOn = false;
        RestoreSpumFlashFromBaseline();
        if (_sr != null) { EnsureProcBase(); _sr.color = _procBaseColor; }
    }

    /// <summary>
    /// 低血脉冲红。受击白闪进行中让路；脱离低血时还原。
    /// </summary>
    public void TickLowHpFlash(float hpRatio, bool dead)
    {
        // 主人定死（2026-09-26）：只有血量 <= 20% 才闪红。任何改动前必须经主人确认。
        // 这里是“引导佣兵低血红闪”第 3 次复发的染色修复入口；以后改染色还原逻辑时不要顺手改这个数。
        bool want = !dead && hpRatio <= GameConfig.LOW_HP_WARN_RATIO + 0.0001f;
        if (!want)
        {
            if (_lowHpFlashOn)
            {
                _lowHpFlashOn = false;
                // 原先这里被 `!_hitFlashRunning` 挡住：一旦 _hitFlashRunning 因场景切换/
                // 协程被中断而卡在 true，低血红就永远退不掉（剧情打完引导佣兵一身红）。
                // 受击闪的协程每帧都会重写颜色，这里无条件还原不会打断它。
                RestoreSpumFlashFromBaseline();
                // 程序化单位：上面那句对无 SPUM 的单位是空操作，必须自己还原，否则低血红不退
                if (_sr != null) { EnsureProcBase(); _sr.color = _procBaseColor; }
            }
            return;
        }

        if (_hitFlashRunning || InDamagedRecovery())
            return;

        if (_spum != null)
        {
            if (_spumFlashBaseline == null || _spumFlashSrs == null || _spumFlashSrs.Length == 0)
                CacheSpumFlashRenderers();
            var srs = _spumFlashSrs;
            if (srs == null || _spumFlashBaseline == null) return;
            _lowHpFlashOn = true;
            float pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f));
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] == null || IsShadowRenderer(srs[i])) continue;
                var baseC = _spumFlashBaseline[i];
                var red = new Color(1f, 0.35f, 0.35f, baseC.a);
                srs[i].color = Color.Lerp(baseC, red, pulse);
            }
        }
        else if (_sr != null)
        {
            _lowHpFlashOn = true;
            EnsureProcBase();
            float pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f));
            var baseC = _procBaseColor;
            var red = new Color(1f, 0.35f, 0.35f, baseC.a);
            _sr.color = Color.Lerp(baseC, red, pulse);
        }
    }

    /// <summary>
    /// 重置到站立状态（复活/重置时调用）
    /// </summary>
    public void ResetToIdle()
    {
        _isDead = false;
        _isMoving = false;
        _attackAnimLock = 0;
        _hitAnimLock = 0f;
        _damagedRecoveryUntil = 0f;
        _procDeathTime = 0f;
        _procDeathCritKill = false;

        // 【2026-11-05 主人报「头部闪白不退」】复活/池化复用重置：上一世可能死在白闪里（协程随
        // 失活中断、部件停在白色），这里按基准拉回，并推进 gen 让任何残存白闪协程立刻退场。
        _spumFlashGen++;
        _hitFlashRunning = false;
        RestoreSpumFlashFromBaseline();

        // 程序化模式：恢复缩放、旋转、颜色
        if (_procMode && _sr != null)
        {
            _squashUntil = 0f;
            _sr.transform.localScale = _procBaseScale;
            _sr.transform.localRotation = Quaternion.identity;
            _sr.color = Color.white;
        }

        if (_spum != null && _spum.OverrideController != null)
        {
            try
            {
                _spum.PlayAnimation(PlayerState.IDLE, 0);
            }
            catch { }
        }
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                _animator.speed = 1f;
                PlayMonsterClip("idle");
            }
            else
            {
                _animator.SetBool("isDeath", false);
                _animator.SetBool("1_Move", false);
            }
        }
    }

    /// <summary>
    /// 安全设置Trigger（参数不存在时静默跳过）
    /// </summary>
    void SetTriggerSafe(string paramName)
    {
        if (_animator == null) return;
        foreach (var param in _animator.parameters)
        {
            if (param.name == paramName && param.type == AnimatorControllerParameterType.Trigger)
            {
                _animator.SetTrigger(paramName);
                return;
            }
        }
    }

    /// <summary>
    /// 设置攻击动画持续时间
    /// </summary>
    public void SetAttackDuration(float duration)
    {
        _attackAnimDuration = duration;
        _baseAttackDuration = duration;
    }

    public bool IsDead => _isDead;
    public bool IsMoving => _isMoving;
    public bool IsProcMode => _procMode || _monsterClipMode;
    public bool IsProceduralAnim => _procMode;
    public bool UsesFlipXFacing => _flipXFacing;
}
