using UnityEngine;
using System.Collections.Generic;
using System.Collections;

// 战斗特效 partial —— 其它技能/通用播放入口（纯位移拆出，无逻辑改动）
public partial class BattleVFXSystem
{
    #region 其它技能/通用

    public void PlaySkillVFX(SkillEffectType effectType, Vector3 position, int facingDir = 1, VfxFaction faction = VfxFaction.Ally)
    {
        switch (effectType)
        {
            case SkillEffectType.Slash: PlaySlash(position, facingDir, faction); break;
            case SkillEffectType.MagicImpact: PlayMagicImpact(position, null, faction); break;
            case SkillEffectType.Fireball: PlayFireball(position, facingDir, faction); break;
            case SkillEffectType.IceImpact: PlayIceImpact(position, faction); break;
            case SkillEffectType.Lightning: PlayLightning(position, faction); break;
            case SkillEffectType.Heal: PlayHeal(position, faction); break;
            case SkillEffectType.Shield: PlayShield(position, faction); break;
            case SkillEffectType.ExplosionBig: PlayExplosionBig(position, faction); break;
            case SkillEffectType.ExplosionSmall: PlayExplosionSmall(position, faction); break;
            case SkillEffectType.Critical: PlayCritical(position, null, faction); break;
            case SkillEffectType.LevelUp: PlayLevelUp(position); break;
        }
    }

    public void PlayFireball(Vector3 position, int facingDir = 1, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxFireball == null) return;
        GameObject go = SpawnVFX(vfxFireball, position, 3f);
        ApplyVfxFacing(go, facingDir);
        ApplyFactionLook(go, faction);
    }

    public void PlayFireImpact(Vector3 position, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxFireImpact == null) vfxFireImpact = LoadVFX("Projectile Fire Impact");
        if (vfxFireImpact == null) return;
        ApplyFactionLook(SpawnVFX(vfxFireImpact, position, defaultDuration), faction);
    }

    public void PlayIceImpact(Vector3 position, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxIceImpact == null) vfxIceImpact = LoadVFX("Projectile Ice Impact");
        if (vfxIceImpact == null) return;
        ApplyFactionLook(SpawnVFX(vfxIceImpact, position, defaultDuration), faction);
    }

    public void PlayLightning(Vector3 position, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxLightning == null) vfxLightning = LoadVFX("Lightning");
        if (vfxLightning == null) return;
        ApplyFactionLook(SpawnVFX(vfxLightning, position, defaultDuration), faction);
    }

    /// <summary>玩家雷击奥义：受击点播 Skills/Player/leiji。</summary>
    public void PlayLeiji(Vector3 hitPos)
    {
        if (_vfxLeiji == null)
            _vfxLeiji = Resources.Load<GameObject>("VFX/Skills/Player/leiji");
        if (_vfxLeiji == null)
        {
            Debug.LogWarning("[VFX] 缺少 leiji：Resources/VFX/Skills/Player/leiji");
            PlayLightning(hitPos, VfxFaction.Ally);
            return;
        }
        SpawnVFX(_vfxLeiji, hitPos, defaultDuration);
    }

    GameObject _vfxLeiji;

    public void PlayHeal(Vector3 position, VfxFaction faction = VfxFaction.Ally, GameObject prefabOverride = null)
    {
        if (!_prefabsLoaded) AutoLoadPrefabs();
        GameObject prefab = prefabOverride != null ? prefabOverride : (vfxHeal != null ? vfxHeal : LoadSharedKit(AttackVfxKit.Heal, faction, "hit"));
        if (prefab == null) return;
        GameObject go = PlayPreparedVfx(prefab, position, 1, 1.5f, 1f, prepareParticles: true);
        ApplyFactionLook(go, faction);
    }

    public void PlayShield(Vector3 position, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxShield == null) vfxShield = LoadVFX("Shield");
        if (vfxShield == null) return;
        ApplyFactionLook(SpawnVFX(vfxShield, position, 3f), faction);
    }

    public void PlayCritical(Vector3 position, Transform target = null, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxCritical == null) vfxCritical = LoadVFX("Critical Attack");
        if (vfxCritical == null) return;
        ApplyFactionLook(SpawnVFX(vfxCritical, position, 1f, target), faction);
    }

    public void PlayExplosionBig(Vector3 position, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxExplosionBig == null) return;
        ApplyFactionLook(SpawnVFX(vfxExplosionBig, position, 2f), faction);
    }

    public void PlayExplosionSmall(Vector3 position, VfxFaction faction = VfxFaction.Ally)
    {
        if (vfxExplosionSmall == null) return;
        ApplyFactionLook(SpawnVFX(vfxExplosionSmall, position, 1.5f), faction);
    }

    /// <summary>
    /// 【2027-01-01 修 N4】玩家升级特效：`VFX/Level Up` 从未入库（见 <see cref="PlayMercLevelUp"/> 注释），
    /// 旧实现每次升级 LoadVFX 失败 → 只打一条「未找到VFX: Level Up」且什么都不播（日志缺资源刷屏）。
    /// 现：首次找不到就记位不再重试，并复用包里现成的 `VFX/Skills/Ally/ally_atk_up`（与佣兵升级同一支），
    /// 玩家升级终于有可见特效；若日后美术把 `Level Up` 入库，会自动优先用它，本兜底自然不再走。
    /// </summary>
    public void PlayLevelUp(Vector3 position)
    {
        if (vfxLevelUp == null && !_vfxLevelUpMissing)
        {
            vfxLevelUp = LoadVFX("Level Up");
            if (vfxLevelUp == null) _vfxLevelUpMissing = true;
        }
        if (vfxLevelUp == null)
        {
            PlayMercLevelUp(position);
            return;
        }
        SpawnVFX(vfxLevelUp, position, 2f);
    }

    bool _vfxLevelUpMissing;

    GameObject _vfxMercLevelUp;

    /// <summary>
    /// 【2026-11-28 主人「佣兵升级没有看到升级特效」】佣兵升级：在本人脚下放一次现成的「增益」爆发。
    /// <para>为什么不用 <see cref="PlayLevelUp"/>：它要的 `Resources/VFX/Level Up/Particles/VFX_Level_Up_01_Color`
    /// 从来没入过库（源文件叫 `..._Color_Static`，且不在 Resources 下），LoadVFX 只会打一条 Warning 返回 null ——
    /// 也就是说玩家升级那支其实一直没播。本方法改用包里已有的 `VFX/Skills/Ally/ally_atk_up`（技能增伤那支），
    /// 不新增任何美术资源、不改包体。</para>
    /// 寿命 1.2s、原位播一次即回收（走 PlayPreparedVfx 的池化回收，不常驻）。
    /// </summary>
    public void PlayMercLevelUp(Vector3 position)
    {
        if (_vfxMercLevelUp == null)
            _vfxMercLevelUp = Resources.Load<GameObject>("VFX/Skills/Ally/ally_atk_up");
        if (_vfxMercLevelUp == null)
        {
            Debug.LogWarning("[BattleVFXSystem] 缺佣兵升级特效 Resources/VFX/Skills/Ally/ally_atk_up");
            return;
        }
        // 【2026-11-29】特效位置以美术 prefab 为准（主人已手工调整）：直接按传入坐标播，代码不再叠加位移。
        var go = PlayPreparedVfx(_vfxMercLevelUp, position, 1, 1.2f, 1f, prepareParticles: false);
        if (go != null) ApplyFactionLook(go, VfxFaction.Ally);
    }

    public void PlayDust(Vector3 position)
    {
        if (vfxDust == null) vfxDust = LoadVFX("Dust");
        if (vfxDust == null) return;
        SpawnVFX(vfxDust, position, 0.5f);
    }

    void ApplyFactionLook(GameObject go, VfxFaction faction)
    {
        if (go == null) return;
        Color tint = faction == VfxFaction.Ally ? allyTint : enemyTint;

        var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
            srs[i].color = Mul(srs[i].color, tint);

        var imgs = go.GetComponentsInChildren<UnityEngine.UI.Image>(true);
        for (int i = 0; i < imgs.Length; i++)
            imgs[i].color = Mul(imgs[i].color, tint);

        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            var main = pss[i].main;
            // 池化复用前须 ResetTintableColors；这里只乘一次阵营色，禁止反复累乘变透明
            main.startColor = Mul(main.startColor.color, tint);
        }
    }

    static void ResetTintableColors(GameObject go)
    {
        if (go == null) return;
        var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
            srs[i].color = Color.white;

        var imgs = go.GetComponentsInChildren<UnityEngine.UI.Image>(true);
        for (int i = 0; i < imgs.Length; i++)
            imgs[i].color = Color.white;

        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            var main = pss[i].main;
            main.startColor = Color.white;
        }
    }

    /// <summary>
    /// Ally 刀光根 PS 常为 RenderMode=None（只给子 Slash 当容器）；
    /// 有材质却被设成 None / MaxParticleSize 过小的子项，强制 Billboard 并放开尺寸上限。
    /// </summary>
    static void EnsureSlashParticleVisible(GameObject go)
    {
        if (go == null) return;
        var renderers = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            bool hasMat = r.sharedMaterial != null;
            if (hasMat && r.renderMode == ParticleSystemRenderMode.None)
                r.renderMode = ParticleSystemRenderMode.Billboard;
            if (r.maxParticleSize < 2f)
                r.maxParticleSize = 100f;
            r.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            r.sortingOrder = GameConfig.SORT_VFX + 12;
            r.enabled = true;
        }
    }

    static void EnsureProjectileSpriteVisible(GameObject go)
    {
        if (go == null) return;
        var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            var sr = srs[i];
            if (sr == null) continue;
            sr.enabled = true;
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = GameConfig.SORT_VFX + 12;
        }
    }

    static Color Mul(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);

    /// <summary>把实例上全部粒子临时改成循环播放（运行时改实例，不碰预制体）。</summary>
    static void SetParticlesLooping(GameObject go)
    {
        var systems = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] == null) continue;
            var main = systems[i].main;
            // 团结引擎 2022.3.62t16：MainModule.looping 改名为 MainModule.loop（反射引擎 DLL 确认）
            main.loop = true;
        }
    }

    #endregion
}
