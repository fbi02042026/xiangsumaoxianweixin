using UnityEngine;
using System.Collections.Generic;
using System.Collections;

/// <summary>
/// 战斗特效：共用套装（刀光/暴击/弓箭/法球/治疗）+ 我方/敌方阵营色。
/// 弓箭与法球必须从 FirePoint 飞到 HitPoint，禁止瞬移命中。
/// </summary>
public partial class BattleVFXSystem : Singleton<BattleVFXSystem>, ICombatBoundSingleton
{
    [Header("特效预制体引用（在Inspector中拖入）")]
    public GameObject vfxSlash;
    public GameObject vfxMagicImpact;
    public GameObject vfxCritical;
    public GameObject vfxHeal;
    public GameObject vfxShield;
    public GameObject vfxFireball;
    public GameObject vfxFireImpact;
    public GameObject vfxIceImpact;
    public GameObject vfxLightning;
    public GameObject vfxExplosionBig;
    public GameObject vfxExplosionSmall;
    public GameObject vfxDust;
    public GameObject vfxLevelUp;

    [Header("设置")]
    public float defaultDuration = 2f;
    /// <summary>已废弃：特效一律用预制体自身缩放，请直接改 prefab</summary>
    public float defaultScale = 1f;
    /// <summary>已废弃：特效一律用预制体自身缩放</summary>
    public float sharedKitScale = 1f;

    [Header("阵营染色（暂无独立敌方资源时靠颜色区分谁放的）")]
    public Color allyTint = new Color(1f, 0.95f, 0.75f, 1f);
    public Color enemyTint = new Color(1f, 0.45f, 0.45f, 1f);

    [Header("法球/弓箭飞行")]
    public float projectileSpeed = 24f;
    /// <summary>飞行贴图默认朝向修正：贴图尖端朝右=0，朝左=180，朝上=-90</summary>
    public float projectileAngleOffset = 0f;
    public float minFlightTime = 0.1f;
    /// <summary>
    /// 已废弃：不再用于截断飞行时间。截断会让慢速弹道（怪物 speedMul 0.196/0.138）顶格，
    /// 速度参数失真、降速对它无效，造成敌我不对称。飞行时间现在恒等于 距离/速度。
    /// 字段保留仅为兼容已序列化的 prefab 值。
    /// </summary>
    public float maxFlightTime = 1.2f;
    /// <summary>弓箭发射点相对 GetFirePosition 的 Y 偏移（世界单位，正值向上）</summary>
    public float bowFireYOffset = 0.07f;
    /// <summary>放箭/出球时机见 GameConfig.RANGED_FIRE_RELEASE_DELAY（由 UnitBase/SkillSystem 在调用本系统前等待）。</summary>

    private Dictionary<string, Queue<GameObject>> _pool = new Dictionary<string, Queue<GameObject>>();
    private readonly Dictionary<string, GameObject> _sharedKitCache = new Dictionary<string, GameObject>();
    protected override void Awake()
    {
        base.Awake();
        AutoLoadPrefabs();
    }

    #region 统一入口

    /// <summary>按套装+阵营播放。弓/球走飞行，刀光打在命中点。暴击只用飘字，不播暴击特效。</summary>
    public void PlayAttackKit(AttackVfxKit kit, VfxFaction faction,
        Vector3 fromPos, Vector3 toPos, int facingDir = 1, Transform hitTarget = null, bool isCrit = false,
        UnitBase attacker = null)
    {
        switch (kit)
        {
            case AttackVfxKit.MeleeSlash:
                {
                    // 2026-10-24 主人拍板：近战刀光按武器档位分级（刀光1/2/3），档位解析唯一出口 WeaponVfxVariant.Resolve
                    int slashVariant = attacker != null ? WeaponVfxVariant.Resolve(attacker) : WeaponVfxVariant.Base;
                    GameObject hit = LoadSharedKit(kit, faction, "hit", slashVariant);
                    // 高档位（刀光2/3）缺文件：不闪回低档，LogError 露白（铁律 15：不兜底）
                    if (hit == null && slashVariant > WeaponVfxVariant.Base)
                    {
                        Debug.LogError($"[BattleVFXSystem] 缺少刀光{slashVariant}: Resources/VFX/Shared/Ally/MeleeSlash/刀光{slashVariant}");
                        return;
                    }
                    if (hit == null && faction == VfxFaction.Ally)
                        hit = vfxSlash;
                    if (hit == null)
                    {
                        Debug.LogWarning($"[VFX] 缺少刀光: {faction}/{kit}/hit → 请放 Resources/VFX/Shared/Ally/MeleeSlash/刀光1");
                        return;
                    }
                    PlaySlash(toPos, facingDir, faction, hit, attacker);
                }
                break;
            case AttackVfxKit.Bow:
                {
                    // 2026-10-24 主人拍板：敌人远程物理（弓）飞行体按档位 fly1/2（普通怪=1，精英/Boss=2）；Ally 未换素材固定 Base
                    int flyVariant = (faction == VfxFaction.Enemy && attacker != null)
                        ? WeaponVfxVariant.Resolve(attacker) : WeaponVfxVariant.Base;
                    GameObject fly = LoadSharedKit(kit, faction, "fly", flyVariant);
                    GameObject hit = LoadSharedKit(kit, faction, "hit");
                    if (fly == null)
                    {
                        // 高档位缺文件：不闪回 fly1，LogError 露白（铁律 15：不兜底）
                        if (flyVariant > WeaponVfxVariant.Base)
                        {
                            Debug.LogError($"[BattleVFXSystem] 缺少敌人远程飞行体: Resources/VFX/Shared/Enemy/Bow/vfx_enemy_bow_fly{flyVariant}");
                            return;
                        }
                        // 禁止回退我方箭；无飞行体则只播命中（近距）或告警
                        Debug.LogWarning($"[VFX] 缺少飞行体: {faction}/{kit}/fly，不回退 Ally");
                        if (hit != null)
                            ApplyFactionLook(SpawnVFX(hit, toPos, defaultDuration, null), faction);
                        return;
                    }
                    Vector3 bowFrom = fromPos;
                    bowFrom.y += bowFireYOffset;
                    PlayBowProjectile(bowFrom, toPos, facingDir, hitTarget, faction, fly, hit);
                }
                break;
            case AttackVfxKit.Orb:
                {
                    // 2026-10-24 主人拍板：敌人远程魔法（法球）飞行体按档位 fly1/2（普通怪=1，精英/Boss=2）
                    // 2026-11-03 主人拍板：我方法球按佣兵换专属弹/命中（H014 伊芙=orb1、H013 莫娜=orb2，其余走旧名 Base）
                    bool enemyFaction = faction == VfxFaction.Enemy;
                    int flyVariant = (enemyFaction && attacker != null)
                        ? WeaponVfxVariant.Resolve(attacker) : WeaponVfxVariant.Base;
                    int allyOrbFileNo = (!enemyFaction && attacker != null)
                        ? WeaponVfxVariant.ResolveAllyOrb(attacker) : 0;
                    GameObject fly = enemyFaction
                        ? LoadSharedKit(kit, faction, "fly", flyVariant)
                        : LoadAllyOrbKit("fly", allyOrbFileNo);
                    GameObject hit = enemyFaction
                        ? LoadSharedKit(kit, faction, "hit")
                        : LoadAllyOrbKit("hit", allyOrbFileNo);
                    if (fly == null)
                    {
                        if (enemyFaction && flyVariant > WeaponVfxVariant.Base)
                        {
                            Debug.LogError($"[BattleVFXSystem] 缺少敌人远程飞行体: Resources/VFX/Shared/Enemy/Orb/vfx_enemy_orb_fly{flyVariant}");
                            return;
                        }
                        Debug.LogWarning($"[VFX] 缺少飞行体: {faction}/{kit}/fly，不回退 Ally");
                        if (hit != null)
                            ApplyFactionLook(SpawnVFX(hit, toPos, defaultDuration, null), faction);
                        return;
                    }
                    PlayOrbProjectile(fromPos, toPos, facingDir, hitTarget, faction, fly, hit);
                }
                break;
            case AttackVfxKit.Heal:
                {
                    GameObject hit = LoadSharedKit(kit, faction, "hit");
                    if (hit == null)
                    {
                        Debug.LogWarning($"[VFX] 缺少共享特效: {faction}/{kit}/hit");
                        return;
                    }
                    PlayHeal(toPos, faction, hit);
                }
                break;
        }
    }

    public void PlayAttackVFX(WeaponAttackType attackType, Vector3 position, int facingDir = 1, Transform target = null)
    {
        AttackVfxKit kit = SkillNaming.KitFromAttackType(attackType);
        if (kit == AttackVfxKit.MeleeSlash)
            PlaySlash(position, facingDir, VfxFaction.Ally);
        else
            PlayMagicImpact(position, target, VfxFaction.Ally);
    }

    /// <summary>受击方身上播命中特效：我方挨打用 Enemy 套，敌方挨打用 Ally 套。</summary>
    /// 【2026-12-13 特效接入】优先播新星芒——物理命中用 Hit1、法术命中用 Hit5（按 isMagic 选）；
    /// 一次性爆点：关循环 + 短寿命回收。取不到新资源时**逐字回退**旧刀光命中，保证不空。
    /// 【2026-12-29 主人拍板「受击点应该是敌人中心点偏前面一点」+「跟随怪」】
    /// followVictim 非空时特效每帧贴到受害者 GetHitPosition() + followOffsetX（朝攻击来向的前移量），
    /// 怪被击退/移动时火花跟着怪留在中心偏前，不钉在世界原地。传 null 保持旧的原地爆点行为。</summary>
    /// 【2026-12-29】vfxScale：按怪物层级缩放受击特效（0 普通 → 3 首领，读 monster_tier_visual）；默认 1 = 原行为。
    /// 每次 Acquire 后显式重置 localScale = prefab 缩放 × vfxScale，防对象池复用残留上次的放大值。
    public void PlayVictimHit(Vector3 position, bool victimIsAlly, int facingDir = 1, bool isMagic = false,
        UnitBase followVictim = null, float followOffsetX = 0f, float vfxScale = 1f)
    {
        // 新星芒（可选）：取到就走新路径
        GameObject bondHit = LoadBondHitFx(isMagic);
        if (bondHit != null)
        {
            VfxFaction bondFaction = victimIsAlly ? VfxFaction.Enemy : VfxFaction.Ally;
            GameObject go = AcquireVfxInstance(bondHit, position, resetTint: true);
            if (go != null)
            {
                go.transform.rotation = bondHit.transform.rotation;
                go.transform.localScale = bondHit.transform.localScale * (vfxScale > 0f ? vfxScale : 1f);
                // 这包粒子默认全 Loop，受击须一次性：逐个子系统关循环
                var pss = go.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < pss.Length; i++)
                {
                    if (pss[i] == null) continue;
                    var main = pss[i].main;
                    main.loop = false;
                    // 【2026-12-30 主人「一定要挂到身上」】星芒 prefab 粒子是 World 模拟空间：
                    // 只挪根节点，已经喷出的粒子仍钉在旧世界坐标 → 怪往前走/被击退时星芒掉在身后（偏后）。
                    // 改 Local + Hierarchy，配合 CoFollowVictim 每帧贴住敌人受击点，粒子才真正随怪走。
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                }
                ApplyFactionLook(go, bondFaction);
                PlayAllParticles(go);
                ScheduleRelease(go, 0.6f);
                if (followVictim != null)
                    StartCoroutine(CoFollowVictim(go, followVictim, followOffsetX, 0.6f));
                return;
            }
        }

        // 回退：旧刀光命中（原逻辑逐字不动）
        VfxFaction faction = victimIsAlly ? VfxFaction.Enemy : VfxFaction.Ally;
        GameObject hit = LoadSharedKit(AttackVfxKit.MeleeSlash, faction, "hit");
        if (hit == null)
        {
            Debug.LogWarning($"[VFX] 缺少受击特效: {faction}/MeleeSlash/hit");
            return;
        }
        PlaySlash(position, facingDir, faction, hit, followVictim: followVictim, followOffsetX: followOffsetX);
    }

    /// <summary>
    /// 受击特效跟随受害者（2026-12-29 主人「跟随怪」）：每帧把特效摆到 victim.GetHitPosition()
    /// + 水平前移偏移（朝攻击来向），z 固定用生成时的战斗深度（AcquireVfxInstance 写好的 battleZ）。
    /// 受害者回池/隐藏或特效实例失效即停，火花留在最后位置自然消散。
    /// </summary>
    IEnumerator CoFollowVictim(GameObject go, UnitBase victim, float offsetX, float lifetime)
    {
        float z = go.transform.position.z;
        float t = 0f;
        while (t < lifetime)
        {
            // 实例回池（SetActive(false)）或受害者离场即停，防止池化复用后把别的特效搬走
            if (go == null || !go.activeInHierarchy || victim == null || !victim.gameObject.activeInHierarchy) yield break;
            Vector3 hp = victim.GetHitPosition();
            go.transform.position = new Vector3(hp.x + offsetX, hp.y, z);
            // 与 ScheduleRelease 的 WaitForSecondsRealtime 同一时钟：顿帧(Time.timeScale 变慢)期间不会超时错位
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    // 【2026-12-13 特效接入】新受击星芒缓存：Resources 路径见《特效接入》待办清单 §0
    GameObject _bondHitPhysical;
    GameObject _bondHitMagic;

    /// <summary>加载新受击星芒：物理=Hit1 四角锐星、法术=Hit5 三角柔光。缺资源返回 null（由调用方回退旧刀光）。</summary>
    GameObject LoadBondHitFx(bool isMagic)
    {
        if (isMagic)
        {
            if (_bondHitMagic == null)
            {
                _bondHitMagic = Resources.Load<GameObject>("VFX/Bond/fx_bond_hit_magic");
                if (_bondHitMagic == null)
                    Debug.LogWarning("[VFX] 缺法术受击 Resources/VFX/Bond/fx_bond_hit_magic（回退旧刀光）");
            }
            return _bondHitMagic;
        }
        if (_bondHitPhysical == null)
        {
            _bondHitPhysical = Resources.Load<GameObject>("VFX/Bond/fx_bond_hit_physical");
            if (_bondHitPhysical == null)
                Debug.LogWarning("[VFX] 缺物理受击 Resources/VFX/Bond/fx_bond_hit_physical（回退旧刀光）");
        }
        return _bondHitPhysical;
    }

    #endregion

    #region 普攻套装

    public void PlaySlash(Vector3 position, int facingDir = 1, VfxFaction faction = VfxFaction.Ally,
        GameObject prefabOverride = null, UnitBase attacker = null,
        UnitBase followVictim = null, float followOffsetX = 0f)
    {
        if (!_prefabsLoaded) AutoLoadPrefabs();

        GameObject prefab = prefabOverride;
        if (prefab == null)
            prefab = LoadSharedKit(AttackVfxKit.MeleeSlash, faction, "hit");
        if (prefab == null)
            prefab = vfxSlash;
        if (prefab == null)
        {
            // 2026-10-24 主人拍板：缺失提示指到档位文件名 刀光1
            Debug.LogWarning($"[VFX] PlaySlash 无预制体 faction={faction}，期望 Resources/VFX/Shared/Ally/MeleeSlash/刀光1");
            return;
        }

        GameObject go = AcquireVfxInstance(prefab, position);
        if (go == null) return;

        // 大小跟预制体；玩家刀光额外 +30%（仅 Ally）
        Vector3 baseScale = prefab.transform.localScale;
        float mul = Mathf.Max(0.01f, sharedKitScale);
        if (faction == VfxFaction.Ally) mul *= 1.3f;
        // 【2026-11-14 主人再报「朝左攻击还是没有特效」→ 真根因 = 负缩放本身】
        // 11-12 只拆了 10-10 的「挂攻击者翻转父级 + SortingGroup」，负 scale.x 镜像这条路留着，
        // 所以症状没变。负 x 缩放的行列式为负 → ParticleSystemRenderer 的包围盒被算反
        //（粒子在视锥剔除阶段整条被丢掉）；本刀光用的 Vefects shader 还带 Hull 细分，
        // 三角形绕序同样被翻，patch 也会被判掉。朝右 scale.x 为正，所以只有朝左看不见。
        // 现口径：缩放<b>恒为正</b>，朝左改用绕 Y 轴 180° 旋转做镜像 —— 旋转不产生负行列式，
        // 绕序与包围盒都正常；粒子已是 Local 模拟空间（见 ApplySlashLocalFacing），位置随旋转镜像。
        float sx = Mathf.Abs(baseScale.x) * mul;
        go.transform.localScale = new Vector3(sx, baseScale.y * mul, baseScale.z * mul);
        // 复位成预制体自身旋转（池化实例会带走上一次的旋转，旧代码这里写死过 Z=180）
        go.transform.rotation = facingDir < 0
            ? Quaternion.Euler(0f, 180f, 0f) * prefab.transform.rotation
            : prefab.transform.rotation;

        PrepareSlashParticles(go);
        // 【2026-11-14 主人报「朝左特效有了但是是反的」】绕 Y 轴 180° 只镜像了粒子位置，
        // 纹理 UV 不随旋转翻 → 刀光弧线看着还是朝右的（位置对、图形反）。
        // 补 ParticleSystemRenderer.flip.x 把 UV 一起翻，才是完整镜像；仍然全程不产生负缩放。
        // 每次都要设（含 facingDir>0 的复位）：池化实例会带上一次的方向。
        var flipTargets = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < flipTargets.Length; i++)
        {
            if (flipTargets[i] == null) continue;
            flipTargets[i].flip = facingDir < 0 ? new Vector3(1f, 0f, 0f) : Vector3.zero;
        }
        ApplySlashLocalFacing(go);
        // 2026-10-10 主人拍板：刀光用材质默认颜色，不做运行时改色，此处请勿再加着色/换材质逻辑。

        StretchSlashLifetime(go, 0.5f);
        ResetTintableColors(go);
        ApplyFactionLook(go, faction);
        PlayAllParticles(go);
        ScheduleRelease(go, defaultDuration);
        if (followVictim != null)
            StartCoroutine(CoFollowVictim(go, followVictim, followOffsetX, defaultDuration));
    }

    /// <summary>从池取出实例并摆到世界坐标，不提前 Play（刀光须先改缩放/材质）。</summary>
    GameObject AcquireVfxInstance(GameObject prefab, Vector3 position, bool resetTint = true)
    {
        if (prefab == null) return null;
        GameObject go = null;
        if (PoolManager.Instance != null)
        {
            string poolKey = "vfx:" + prefab.name;
            if (!_vfxPoolWarmed.Contains(poolKey))
            {
                PoolManager.Instance.Preload(poolKey, prefab, 3);
                _vfxPoolWarmed.Add(poolKey);
            }
            go = PoolManager.Instance.Get(poolKey, position, prefab.transform.rotation);
        }
        if (go == null)
            go = Instantiate(prefab, position, prefab.transform.rotation);

        float z = position.z;
        if (BattleManager.Instance != null && BattleManager.Instance.unitRoot != null)
            z = BattleManager.Instance.unitRoot.position.z - 0.15f;
        GameConfig.SetWorldPosition(go, new Vector3(position.x, position.y, z));
        go.transform.SetParent(transform, true);
        go.SetActive(true);
        SetVFXSortingLayer(go.transform);
        // 刀光/共享特效需要复位；技能专属预制体保留原色，否则会整片变白
        if (resetTint)
            ResetTintableColors(go);
        StopAllParticles(go);
        return go;
    }

    void ScheduleRelease(GameObject go, float lifetime)
    {
        if (go == null) return;
        if (PoolManager.Instance != null && _vfxPoolWarmed.Count > 0)
            StartCoroutine(CoReleaseVfx(go, lifetime));
        else
            Destroy(go, lifetime);
    }

    static void StopAllParticles(GameObject go)
    {
        if (go == null) return;
        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
            pss[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    static void PrepareSlashParticles(GameObject go)
    {
        if (go == null) return;
        Material sharedMat = null;
        var renderers = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].sharedMaterial != null)
            {
                sharedMat = renderers[i].sharedMaterial;
                break;
            }
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            if (r.sharedMaterial == null && sharedMat != null)
                r.sharedMaterial = sharedMat;
            if (r.renderMode == ParticleSystemRenderMode.None && r.sharedMaterial != null)
                r.renderMode = ParticleSystemRenderMode.Billboard;
            if (r.maxParticleSize < 2f)
                r.maxParticleSize = 100f;
            r.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            r.sortingOrder = GameConfig.SORT_VFX + 5;
            r.enabled = true;
        }

        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            var ps = pss[i];
            if (ps == null) continue;
            var main = ps.main;
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null && pr.renderMode == ParticleSystemRenderMode.None && pr.sharedMaterial == null)
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    /// <summary>刀光跟角色左右翻：必须用本地模拟 + Hierarchy 缩放，世界空间会无视父节点 scale.x。</summary>
    static void ApplySlashLocalFacing(GameObject go)
    {
        if (go == null) return;
        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            var ps = pss[i];
            if (ps == null) continue;
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
    }

    static void StretchSlashLifetime(GameObject go, float minLife)
    {
        if (go == null) return;
        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            var main = pss[i].main;
            if (main.startLifetime.mode == ParticleSystemCurveMode.Constant
                && main.startLifetime.constant < minLife)
                main.startLifetime = minLife;
        }
    }

    public void PlayMagicImpact(Vector3 position, Transform target = null, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxMagicImpact == null) return;
        ApplyFactionLook(SpawnVFX(vfxMagicImpact, position, defaultDuration, null), faction);
    }

    public void PlayOrbProjectile(Vector3 fromPos, Vector3 toPos, int facingDir = 1,
        Transform target = null, VfxFaction faction = VfxFaction.Ally,
        GameObject flyOverride = null, GameObject impactOverride = null)
    {
        // 仅使用调用方传入的阵营资源；禁止静默回退 Ally 球
        GameObject fly = flyOverride;
        GameObject impact = impactOverride;
        if (fly == null)
        {
            Debug.LogWarning($"[VFX] PlayOrbProjectile 无飞行体 faction={faction}");
            return;
        }
        StartCoroutine(ProjectileFlightCoroutine(fly, impact, fromPos, toPos, facingDir, target, faction));
    }

    public void PlayBowProjectile(Vector3 fromPos, Vector3 toPos, int facingDir = 1,
        Transform target = null, VfxFaction faction = VfxFaction.Ally,
        GameObject flyOverride = null, GameObject impactOverride = null)
    {
        GameObject fly = flyOverride;
        GameObject impact = impactOverride;
        if (fly == null)
        {
            Debug.LogWarning($"[VFX] PlayBowProjectile 无飞行体 faction={faction}");
            return;
        }
        StartCoroutine(ProjectileFlightCoroutine(fly, impact, fromPos, toPos, facingDir, target, faction));
    }

    public void PlayProjectile(Vector3 fromPos, Vector3 toPos, int facingDir = 1, Transform target = null)
    {
        PlayOrbProjectile(fromPos, toPos, facingDir, target, VfxFaction.Ally);
    }

    /// <summary>
    /// 技能子弹：从施法者飞到目标，飞到了才结算（onImpact）。
    /// 远程怪放技能必须走这里，否则伤害瞬发、玩家看不到子弹。
    /// 飞行体缺失时不能把伤害吞掉，直接立刻回调。
    /// <para>【2026-10-24 主人拍板】Enemy 阵营且传了 caster：飞行体按档位 fly1/2（精英/Boss=fly2）；
    /// 高档缺失 LogError 且伤害照常结算（不闪回 fly1）；Ally 弓恒 Base。
    /// 【2026-11-03 主人拍板】Ally 法球且传了 caster：按佣兵换专属弹/命中
    /// （H014 伊芙=orb1、H013 莫娜=orb2，其余走旧名 Base），出口 WeaponVfxVariant.ResolveAllyOrb。</para>
    /// </summary>
    public void PlaySkillProjectile(VfxFaction faction, Vector3 fromPos, Vector3 toPos,
        int facingDir, Transform target, AttackVfxKit kit = AttackVfxKit.Orb,
        GameObject impactOverride = null, float scaleMul = 1f, float speedMul = 1f,
        System.Action onImpact = null, UnitBase caster = null, float impactScaleMul = 1f,
        string skillId = null)
    {
        if (kit != AttackVfxKit.Bow && kit != AttackVfxKit.Orb)
            kit = AttackVfxKit.Orb;

        // 2026-10-24 主人拍板：敌人远程飞行体分档（普攻/技能弹同口径）
        // 2026-11-03 主人拍板：我方法球按佣兵分专属弹/命中（H014=orb1、H013=orb2，其余走旧名 Base）
        bool allyOrb = faction == VfxFaction.Ally && kit == AttackVfxKit.Orb;
        // skillId 仅职业技能弹透传（默认 null）：普攻法球与其余技能不传，ResolveAllyOrb 走原佣兵分套逻辑。
        int allyOrbFileNo = (allyOrb && caster != null) ? WeaponVfxVariant.ResolveAllyOrb(caster, skillId) : 0;
        int flyVariant = (faction == VfxFaction.Enemy && caster != null)
            ? WeaponVfxVariant.Resolve(caster) : WeaponVfxVariant.Base;
        GameObject fly = allyOrb
            ? LoadAllyOrbKit("fly", allyOrbFileNo)
            : LoadSharedKit(kit, faction, "fly", flyVariant);
        GameObject impact = impactOverride != null
            ? impactOverride
            : allyOrb ? LoadAllyOrbKit("hit", allyOrbFileNo) : LoadSharedKit(kit, faction, "hit");

        if (fly == null)
        {
            if (flyVariant > WeaponVfxVariant.Base)
                Debug.LogError($"[BattleVFXSystem] 缺少敌人远程飞行体: Resources/VFX/Shared/Enemy/{(kit == AttackVfxKit.Bow ? "Bow" : "Orb")}/vfx_enemy_{(kit == AttackVfxKit.Bow ? "bow" : "orb")}_fly{flyVariant}");
            else
                Debug.LogError($"[VFX] 技能子弹缺少飞行体: {faction}/{kit}/fly，伤害直接结算");
            onImpact?.Invoke();
            return;
        }

        Vector3 from = fromPos;
        if (kit == AttackVfxKit.Bow) from.y += bowFireYOffset;
        StartCoroutine(ProjectileFlightCoroutine(fly, impact, from, toPos, facingDir, target, faction,
            scaleMul, speedMul, onImpact, impactScaleMul));
    }

    /// <summary>
    /// 追踪弹：每帧朝目标当前受击点飞（实时跟人），飞到即结算（onImpact）。
    /// 目标中途死亡则飞向其最后已知位置落地消散（onImpact 内部自行判目标存亡）。
    /// 【2026-10-20 主人拍板】远程精英/Boss「追踪弹幕」专用飞行链路。
    /// 【2026-10-24 主人拍板】Enemy 阵营且传了 caster：飞行体按档位 fly1/2（精英/Boss=fly2）；
    /// 高档缺失 LogError 且伤害照常结算（不闪回 fly1）；Ally 弓恒 Base。
    /// 【2026-11-03 主人拍板】Ally 法球且传了 caster：按佣兵换专属弹/命中
    /// （H014 伊芙=orb1、H013 莫娜=orb2，其余走旧名 Base），出口 WeaponVfxVariant.ResolveAllyOrb。
    /// </summary>
    public void PlayHomingProjectile(VfxFaction faction, Vector3 fromPos, UnitBase target, AttackVfxKit kit,
        float scaleMul = 1f, float speedMul = 1f, System.Action onImpact = null, UnitBase caster = null)
    {
        if (kit != AttackVfxKit.Bow && kit != AttackVfxKit.Orb)
            kit = AttackVfxKit.Orb;

        // 2026-10-24 主人拍板：敌人远程飞行体分档（普攻/技能弹同口径）
        // 2026-11-03 主人拍板：我方法球按佣兵分专属弹/命中（H014=orb1、H013=orb2，其余走旧名 Base）
        bool allyOrb = faction == VfxFaction.Ally && kit == AttackVfxKit.Orb;
        int allyOrbFileNo = (allyOrb && caster != null) ? WeaponVfxVariant.ResolveAllyOrb(caster) : 0;
        int flyVariant = (faction == VfxFaction.Enemy && caster != null)
            ? WeaponVfxVariant.Resolve(caster) : WeaponVfxVariant.Base;
        GameObject fly = allyOrb
            ? LoadAllyOrbKit("fly", allyOrbFileNo)
            : LoadSharedKit(kit, faction, "fly", flyVariant);
        GameObject impact = allyOrb
            ? LoadAllyOrbKit("hit", allyOrbFileNo)
            : LoadSharedKit(kit, faction, "hit");
        if (fly == null)
        {
            if (flyVariant > WeaponVfxVariant.Base)
                Debug.LogError($"[BattleVFXSystem] 缺少敌人远程飞行体: Resources/VFX/Shared/Enemy/{(kit == AttackVfxKit.Bow ? "Bow" : "Orb")}/vfx_enemy_{(kit == AttackVfxKit.Bow ? "bow" : "orb")}_fly{flyVariant}");
            else
                Debug.LogError($"[VFX] 追踪弹缺少飞行体: {faction}/{kit}/fly，伤害直接结算");
            onImpact?.Invoke();
            return;
        }
        StartCoroutine(HomingProjectileCoroutine(fly, impact, fromPos, target, faction, scaleMul, speedMul, onImpact));
    }

    IEnumerator HomingProjectileCoroutine(GameObject projectilePrefab, GameObject impactPrefab,
        Vector3 fromPos, UnitBase target, VfxFaction faction, float scaleMul, float speedMul, System.Action onImpact)
    {
        float battleZ = fromPos.z;
        if (BattleManager.Instance != null && BattleManager.Instance.unitRoot != null)
            battleZ = BattleManager.Instance.unitRoot.position.z + 0.02f;
        fromPos.z = battleZ;
        float speed = Mathf.Max(0.1f, projectileSpeed * Mathf.Max(0.05f, speedMul)
                                      * GameConfig.PROJECTILE_SPEED_GLOBAL_MUL
                                      * (faction == VfxFaction.Ally ? GameConfig.ALLY_PROJECTILE_SPEED_MUL : 1f));

        GameObject projectile = Instantiate(projectilePrefab, fromPos, Quaternion.identity);
        projectile.transform.SetParent(null, true);
        projectile.transform.position = fromPos;
        projectile.transform.localScale = projectilePrefab.transform.lossyScale
            * Mathf.Max(0.05f, scaleMul);

        ResetTintableColors(projectile);
        PrepareSlashParticles(projectile);
        ApplySlashLocalFacing(projectile);
        int initialFacing = target != null && target.transform.position.x >= fromPos.x ? 1 : -1;
        // 【2026-11-15】与 ProjectileFlightCoroutine 同口径：缩放恒正 + 按方向显式翻粒子 UV；
        // initialFacing 仍只给命中特效用，弹体方向以每帧真实 to 为准。
        Vector3 projScale = projectile.transform.localScale;
        projScale.x = Mathf.Abs(projScale.x);
        projectile.transform.localScale = projScale;
        Vector3 homingDir = Vector3.right * initialFacing;
        ApplyProjectileUvFlip(projectile, homingDir);
        SetVFXSortingLayer(projectile.transform);
        EnsureSlashParticleVisible(projectile);
        EnsureProjectileSpriteVisible(projectile);
        PlayAllParticles(projectile);

        // 贴地阴影（独立节点，不跟弹体旋转）；起点地面线固定，避免追踪换目标时影子跳动
        float startGroundY = fromPos.y - PROJECTILE_FLIGHT_HEIGHT;
        Sprite shadowSp = ResolveProjectileShadowSprite();
        float bodyW = MeasureProjectileBodyWidth(projectile);
        ProjectileGroundShadow shadow = shadowSp != null
            ? new ProjectileGroundShadow(shadowSp, startGroundY, battleZ, scaleMul, bodyW)
            : null;
        shadow?.Follow(fromPos, startGroundY);

        var sr = projectile.GetComponentInChildren<SpriteRenderer>();
        if (sr != null) sr.flipX = false;

        // 追踪：每帧重取目标受击点（目标死亡则飞向其最后已知位置）；兜底寿命 10s 防极端泄漏
        Vector3 lastAim = fromPos;
        float life = 10f;
        while (life > 0f)
        {
            if (projectile == null)
            {
                shadow?.Destroy();
                yield break;   // 中途被销毁（场景切走/战斗结束）→ 直接出协程，防 MissingReferenceException
            }
            life -= Time.deltaTime;
            shadow?.Follow(projectile.transform.position, startGroundY);
            Vector3 pos = projectile.transform.position;
            Vector3 aim = target != null && !target.isDead ? target.GetHitPosition() : lastAim;
            aim.z = battleZ;
            lastAim = aim;
            Vector3 to = aim - pos;
            float step = speed * Time.deltaTime;
            if (to.magnitude <= step + 0.08f)
            {
                projectile.transform.position = aim;
                shadow?.Follow(aim, startGroundY);
                break;
            }
            projectile.transform.position = pos + to.normalized * step;
            AlignProjectileToward(projectile.transform, to);
            if ((to.x < 0f) != (homingDir.x < 0f))
            {
                homingDir = to;
                ApplyProjectileUvFlip(projectile, homingDir);
            }
            yield return null;
        }

        Vector3 endPos = projectile.transform.position;
        if (impactPrefab != null)
        {
            GameObject hitFx = PlayPreparedVfx(impactPrefab, endPos, initialFacing, defaultDuration, 1f, prepareParticles: true);
            if (hitFx != null)
                ApplyFactionLook(hitFx, faction);
        }
        Destroy(projectile);
        shadow?.Destroy();

        // 命中结算；受击特效由 TakeDamage → PlayVictimHit 统一播放
        onImpact?.Invoke();
    }

    IEnumerator ProjectileFlightCoroutine(GameObject projectilePrefab, GameObject impactPrefab,
        Vector3 fromPos, Vector3 toPos, int facingDir, Transform target, VfxFaction faction,
        float scaleMul = 1f, float speedMul = 1f, System.Action onImpact = null, float impactScaleMul = 1f)
    {
        // 飞向受击点（躯干中心），不要压成水平贴地
        Vector3 end = toPos;
        float battleZ = fromPos.z;
        if (BattleManager.Instance != null && BattleManager.Instance.unitRoot != null)
            battleZ = BattleManager.Instance.unitRoot.position.z + 0.02f;
        fromPos.z = battleZ;
        end.z = battleZ;
        Vector3 flightDir = end - fromPos;
        float distance = flightDir.magnitude;
        if (distance < 0.05f) distance = 0.05f;
        Vector3 dirN = flightDir.sqrMagnitude > 1e-8f
            ? flightDir.normalized
            : Vector3.right * (facingDir >= 0 ? 1f : -1f);
        // 全局降速 20%（GameConfig.PROJECTILE_SPEED_GLOBAL_MUL）；六种弹道共用本协程，一处生效。
        float speed = Mathf.Max(0.1f, projectileSpeed * Mathf.Max(0.05f, speedMul)
                                      * GameConfig.PROJECTILE_SPEED_GLOBAL_MUL
                                      * (faction == VfxFaction.Ally ? GameConfig.ALLY_PROJECTILE_SPEED_MUL : 1f));
        // 飞行时间 = 距离 / 速度，即真实的「每秒移动 N 个单位」。
        // 不再用 maxFlightTime 截断（原因见该字段注释）；只保留极近距离的 minFlightTime 下限。
        float duration = Mathf.Max(minFlightTime, distance / speed);
        speed = distance / Mathf.Max(0.0001f, duration);

        GameObject projectile = Instantiate(projectilePrefab, fromPos, Quaternion.identity);
        projectile.transform.SetParent(null, true);
        projectile.transform.position = fromPos;
        projectile.transform.localScale = projectilePrefab.transform.lossyScale
            * Mathf.Max(0.05f, scaleMul);

        ResetTintableColors(projectile);
        PrepareSlashParticles(projectile);
        ApplySlashLocalFacing(projectile);
        // 【2026-11-15 敌我弹道统一朝向口径】粒子 Billboard 的 UV 不随根节点旋转
        // （11-14 09:4x 在 PlaySlash 已实证：只旋转＝方向对、图形反），必须显式翻 UV。
        // 旧的按阵营写死 scale.x 符号（Enemy 恒负）会与下方 AlignProjectileToward 的旋转叠加成
        // 双重翻转，且负缩放会把粒子在视锥剔除阶段丢掉。现改为缩放恒正 + 按真实方向翻 UV，
        // 与 PlaySlash 同一口径；SpriteRenderer 的贴图本来就跟着旋转走，不额外写 flipX。
        Vector3 projScale = projectile.transform.localScale;
        projScale.x = Mathf.Abs(projScale.x);
        projectile.transform.localScale = projScale;
        ApplyProjectileUvFlip(projectile, dirN);
        SetVFXSortingLayer(projectile.transform);
        EnsureSlashParticleVisible(projectile);
        EnsureProjectileSpriteVisible(projectile);
        PlayAllParticles(projectile);

        // 贴地阴影（独立节点，不跟弹体旋转）；起点/终点地面线按躯干高度折回脚底，贴合前后排
        float fromGroundY = fromPos.y - PROJECTILE_FLIGHT_HEIGHT;
        float endGroundY = end.y - PROJECTILE_FLIGHT_HEIGHT;
        Sprite shadowSp = ResolveProjectileShadowSprite();
        float bodyW = MeasureProjectileBodyWidth(projectile);
        ProjectileGroundShadow shadow = shadowSp != null
            ? new ProjectileGroundShadow(shadowSp, fromGroundY, battleZ, scaleMul, bodyW)
            : null;
        shadow?.Follow(fromPos, fromGroundY);

        var sr = projectile.GetComponentInChildren<SpriteRenderer>();
        if (sr != null) sr.flipX = false;

        AlignProjectileToward(projectile.transform, dirN);

        float traveled = 0f;
        while (traveled < distance)
        {
            if (projectile == null)
            {
                shadow?.Destroy();
                yield break;   // 中途被销毁（场景切走/战斗结束）→ 直接出协程，防 MissingReferenceException
            }
            float step = speed * Time.deltaTime;
            traveled += step;
            float t = Mathf.Clamp01(traveled / distance);
            Vector3 pos = Vector3.Lerp(fromPos, end, t);
            projectile.transform.position = pos;
            shadow?.Follow(pos, Mathf.Lerp(fromGroundY, endGroundY, t));
            yield return null;
        }

        projectile.transform.position = end;
        shadow?.Follow(end, endGroundY);
        if (impactPrefab != null)
        {
            GameObject hitFx = PlayPreparedVfx(impactPrefab, end, facingDir, defaultDuration, impactScaleMul, prepareParticles: true);
            if (hitFx != null)
                ApplyFactionLook(hitFx, faction);
        }
        Destroy(projectile);
        shadow?.Destroy();

        // 命中结算；受击特效由 TakeDamage → PlayVictimHit 统一播放
        onImpact?.Invoke();
    }

    /// <summary>让飞行物尖端冲向飞行方向（贴图默认朝向用 projectileAngleOffset 校正）</summary>
    void AlignProjectileToward(Transform t, Vector3 dir)
    {
        if (t == null || dir.sqrMagnitude < 1e-8f) return;
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + projectileAngleOffset;
        t.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    /// <summary>粒子 Billboard 的 UV 不随根节点旋转（PlaySlash 11-14 实证），按真实飞行方向显式翻。
    /// 两个方向都写，实例复用时不会带上一次的值；SpriteRenderer 由旋转负责，不在这里处理。</summary>
    static void ApplyProjectileUvFlip(GameObject go, Vector3 dir)
    {
        if (go == null) return;
        Vector3 flip = dir.x < 0f ? new Vector3(1f, 0f, 0f) : Vector3.zero;
        var rs = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < rs.Length; i++)
        {
            if (rs[i] == null) continue;
            rs[i].flip = flip;
        }
    }

    #endregion

    #region 弹道贴地阴影（2026-12-27 主人「给箭/发球也加个阴影」）

    // 与 12-23 落地装备阴影同源 glow 软边贴图（EquipGroundDropFx.ResolveDropShadowSprite），不新增美术资源。
    const float PROJECTILE_SHADOW_W = 0.58f;
    const float PROJECTILE_SHADOW_H = 0.20f;
    const float PROJECTILE_SHADOW_ALPHA = 0.36f;
    /// <summary>弹体常规飞行高度（对应 UnitBase.hitPointOffset.y=0.8），用于把躯干高度折回脚底地面线。</summary>
    const float PROJECTILE_FLIGHT_HEIGHT = 0.8f;

    static Sprite _projectileShadowSprite;
    static bool _projectileShadowMissingLogged;
    static bool _projectileShadowBodyWidthWarned;

    static Sprite ResolveProjectileShadowSprite()
    {
        if (_projectileShadowSprite != null) return _projectileShadowSprite;
        var tex = Resources.Load<Texture2D>("VFX/Skills/_Deps/Textures/glow");
        if (tex == null)
        {
            if (!_projectileShadowMissingLogged)
            {
                _projectileShadowMissingLogged = true;
                Debug.LogError("[BattleVFXSystem] 弹道阴影贴图缺失：Resources/VFX/Skills/_Deps/Textures/glow.png");
            }
            return null;
        }
        _projectileShadowSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), 100f);
        _projectileShadowSprite.name = "ProjectileGroundShadow";
        return _projectileShadowSprite;
    }

    /// <summary>阴影软边贴图在 PPU=100 下的世界单位宽度（glow.png 512px / 100 = 5.12）。
    /// 阴影的 localScale 是「贴图倍数」而非世界单位，实测弹体宽度（世界单位）必须先除以本值再当 scale，
    /// 否则会把 5.12 倍的误差直接乘进阴影尺寸 —— 2026-12-28「阴影怎么更大了」的根因。</summary>
    const float PROJECTILE_SHADOW_SPRITE_WORLD_W = 5.12f;
    /// <summary>自适应阴影宽度的 scale 上下限（换算到贴图倍数后 clamp），仅防测量异常失控；
    /// 常态范围足够宽，让阴影真正跟着弹体大小走。对应世界宽 1.28~4.10。</summary>
    const float PROJECTILE_SHADOW_SCALE_MIN = 0.25f;
    const float PROJECTILE_SHADOW_SCALE_MAX = 0.80f;
    /// <summary>自适应阴影高度/宽度比，压成贴地扁椭圆（略低于旧固定值 0.20/0.58 ≈ 0.345）。</summary>
    const float PROJECTILE_SHADOW_ASPECT = 0.25f;

    /// <summary>实测弹体本体宽度（世界单位）：优先只合并可用 SpriteRenderer（enabled 且 sprite != null），
    /// 此时完全忽略 ParticleSystemRenderer（PlayAllParticles 同帧粒子 bounds 不稳定，拖尾旋转后还会把 world x 撑大）；
    /// 仅在没有任何可用 SpriteRenderer 时才合并 ParticleSystemRenderer 的 bounds。
    /// 【2026-12-28 口径】用 sprite.bounds.size.x × |lossyScale.x|（本地尺寸 × 自身缩放）而非 sr.bounds
    /// 的世界轴对齐包围盒：弹体根节点会被 AlignProjectileToward 按飞行方向旋转，世界 AABB 的 x 会被旋转撑大，
    /// 那样测出来的宽度跟着飞行角度变，阴影就会忽大忽小。取本地宽度则与朝向无关、稳定可复现。
    /// 仍无可用 renderer 返回 0，由阴影退回固定尺寸兜底。需在实例缩放设定与 PlayAllParticles 之后调用。</summary>
    static float MeasureProjectileBodyWidth(GameObject projectile)
    {
        if (projectile == null) return 0f;
        var renderers = projectile.GetComponentsInChildren<Renderer>(true);
        float spriteW = 0f;
        Bounds particleMerged = default;
        bool hasSprite = false;
        bool hasParticle = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null || !r.enabled) continue;
            if (r is SpriteRenderer sr)
            {
                if (sr.sprite == null) continue;
                float w = sr.sprite.bounds.size.x * Mathf.Abs(r.transform.lossyScale.x);
                spriteW = Mathf.Max(spriteW, w);
                hasSprite = true;
            }
            else if (r is ParticleSystemRenderer)
            {
                if (!hasParticle)
                {
                    particleMerged = r.bounds;
                    hasParticle = true;
                }
                else
                    particleMerged.Encapsulate(r.bounds);
            }
        }
        if (hasSprite) return spriteW;
        return hasParticle ? particleMerged.size.x : 0f;
    }

    /// <summary>
    /// 单发弹的贴地阴影：独立节点，<b>不挂弹体</b>（弹体会按飞行方向旋转，挂子节点会让椭圆竖起来）。
    /// 每帧只跟弹体 X，Y 钉在地面；按离地高度轻微缩小、变淡；弹体销毁时一起销毁。
    /// 尺寸严格按实测弹体宽度定（换算成贴图倍数 ÷PROJECTILE_SHADOW_SPRITE_WORLD_W 后 clamp 兜异常），
    /// 敌我统一、大弹道阴影大、小弹道阴影小；测不到宽度才按 scaleMul 退回固定常量。压扁比走 PROJECTILE_SHADOW_ASPECT。
    /// </summary>
    sealed class ProjectileGroundShadow
    {
        readonly SpriteRenderer _sr;
        readonly float _battleZ;
        readonly float _w;
        readonly float _h;

        public ProjectileGroundShadow(Sprite sp, float groundY, float battleZ, float scaleMul, float bodyWidth)
        {
            _battleZ = battleZ;
            if (bodyWidth > 0f)
            {
                // 阴影世界宽 = 弹体世界宽：localScale 是「贴图倍数」，阴影 sprite 自身宽 5.12 世界单位，
                // 故直接 bodyWidth / 5.12 即得到与弹体等宽的 scale。
                // bodyWidth 取自已应用 scaleMul 的弹体实例（见 ProjectileFlightCoroutine:666 / Homing:558），
                // 已含缩放，此处不可再乘 scaleMul，否则会把缩放平方、大弹道阴影额外偏大。
                // clamp 只兜异常测量值（拖尾/多 Sprite 合并），常态区间足够宽，尺寸完全跟弹体大小走。
                float s = bodyWidth / PROJECTILE_SHADOW_SPRITE_WORLD_W;
                _w = Mathf.Clamp(s, PROJECTILE_SHADOW_SCALE_MIN, PROJECTILE_SHADOW_SCALE_MAX);
                _h = _w * PROJECTILE_SHADOW_ASPECT;
            }
            else
            {
                if (!_projectileShadowBodyWidthWarned)
                {
                    _projectileShadowBodyWidthWarned = true;
                    Debug.LogWarning("[BattleVFXSystem] 弹道阴影：弹体包围盒宽度为 0，退回固定尺寸");
                }
                float fallbackScale = Mathf.Clamp(scaleMul, 0.5f, 2f);
                _w = PROJECTILE_SHADOW_W * fallbackScale;
                _h = PROJECTILE_SHADOW_H * fallbackScale;
            }
            // 地图之上、单位与特效之下：黑影压在地面，绝不盖到角色/怪物/弹体身上
            int order = Mathf.Clamp(
                Mathf.Min(GameConfig.ComputeUnitSortOrder(groundY) - 1, GameConfig.SORT_VFX - 1),
                GameConfig.SORT_MAPROOT + 1, GameConfig.SORT_VFX - 1);

            var go = new GameObject("ProjectileGroundShadow");
            go.transform.SetParent(null, true);
            _sr = go.AddComponent<SpriteRenderer>();
            _sr.sprite = sp;
            _sr.color = new Color(0f, 0f, 0f, PROJECTILE_SHADOW_ALPHA);
            _sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _sr.sortingOrder = order;
            go.transform.rotation = Quaternion.identity;
            go.transform.position = new Vector3(0f, groundY, battleZ);
            go.transform.localScale = new Vector3(_w, _h, 1f);
        }

        public void Follow(Vector3 projectilePos, float groundY)
        {
            if (_sr == null) return;
            float height = Mathf.Max(0f, projectilePos.y - groundY);
            float h = height / PROJECTILE_FLIGHT_HEIGHT;
            float shrink = Mathf.Clamp(1.12f - 0.16f * h, 0.7f, 1.12f);
            float fade = Mathf.Clamp(1.12f - 0.22f * h, 0.55f, 1f);
            var tr = _sr.transform;
            tr.position = new Vector3(projectilePos.x, groundY, _battleZ);
            tr.localScale = new Vector3(_w, _h, 1f) * shrink;
            var c = _sr.color;
            c.a = PROJECTILE_SHADOW_ALPHA * fade;
            _sr.color = c;
        }

        public void Destroy()
        {
            if (_sr != null) UnityEngine.Object.Destroy(_sr.gameObject);
        }
    }

    #endregion



}
