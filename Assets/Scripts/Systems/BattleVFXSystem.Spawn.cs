using UnityEngine;
using System.Collections.Generic;
using System.Collections;

// 战斗特效 partial —— 世界特效生成与排序（纯位移拆出，无逻辑改动）
public partial class BattleVFXSystem
{
    #region 生成与排序

    HashSet<string> _vfxPoolWarmed = new HashSet<string>();

    /// <summary>技能等世界特效：统一安全播放（先摆位/朝向/修粒子，再 Play）。</summary>
    public GameObject PlayWorldPrefab(GameObject prefab, Vector3 position, float lifetime = 2.5f)
    {
        return PlayWorldPrefab(prefab, position, lifetime, 1);
    }

    public GameObject PlayWorldPrefab(GameObject prefab, Vector3 position, float lifetime, int facingDir)
    {
        return PlayPreparedVfx(prefab, position, facingDir, lifetime, 1f, prepareParticles: true);
    }

    /// <summary>
    /// 技能专属预制体：保留原色/粒子，不走刀光 PrepareSlash；可挂单位跟随。
    /// 【2026-11-01】技能护盾用：scaleMul 整体缩放（0.8 = 缩小 20%），loopParticles=true 时
    /// 把粒子临时改循环——护盾预制体粒子 lengthInSec=1 且不循环，不 loop 只会闪一下就消失，
    /// 实例寿命由调用方按护盾真实时长给定，到期随 ScheduleRelease 回收。
    /// </summary>
    public GameObject PlaySkillPrefab(GameObject prefab, Vector3 position, int facingDir, float lifetime,
        Transform attach = null, float scaleMul = 1f, bool loopParticles = false)
    {
        if (!_prefabsLoaded) AutoLoadPrefabs();
        GameObject go = AcquireVfxInstance(prefab, position, resetTint: false);
        if (go == null) return null;

        go.transform.rotation = prefab.transform.rotation;
        Vector3 baseScale = prefab.transform.localScale;
        float mul = Mathf.Max(0.01f, scaleMul);
        go.transform.localScale = new Vector3(
            Mathf.Abs(baseScale.x) * mul * (facingDir < 0 ? -1f : 1f),
            baseScale.y * mul,
            baseScale.z * mul);

        SetVFXSortingLayer(go.transform);
        if (loopParticles) SetParticlesLooping(go);

        if (attach != null)
        {
            Vector3 worldPos = position;
            go.transform.SetParent(attach, true);
            go.transform.position = worldPos;
        }

        PlayAllParticles(go);
        ScheduleRelease(go, lifetime);
        return go;
    }

    /// <summary>
    /// 所有世界特效唯一生成入口：取池 → 世界坐标 → 2D 朝向 →（可选）修粒子 → 染色复位 → Play → 回收。
    /// 禁止在调用方再手搓 Instantiate + Rotate Y。
    /// </summary>
    public GameObject PlayPreparedVfx(GameObject prefab, Vector3 position, int facingDir, float lifetime,
        float scaleMul = 1f, bool prepareParticles = true)
    {
        if (!_prefabsLoaded) AutoLoadPrefabs();
        GameObject go = AcquireVfxInstance(prefab, position, resetTint: true);
        if (go == null) return null;

        // 池化实例会带走上一次的旋转：每次播放按预制体根旋转复位，否则改预制体 X/Y/Z 旋转不生效
        go.transform.rotation = prefab.transform.rotation;
        Vector3 baseScale = prefab.transform.localScale;
        float mul = Mathf.Max(0.01f, scaleMul);
        go.transform.localScale = new Vector3(
            Mathf.Abs(baseScale.x) * mul * (facingDir < 0 ? -1f : 1f),
            baseScale.y * mul,
            baseScale.z * mul);

        if (prepareParticles)
        {
            PrepareSlashParticles(go);
            ApplySlashLocalFacing(go);
        }
        else
            SetVFXSortingLayer(go.transform);

        ResetTintableColors(go);
        PlayAllParticles(go);
        ScheduleRelease(go, lifetime);
        return go;
    }

    GameObject SpawnVFX(GameObject prefab, Vector3 position, float lifetime, Transform parentTarget = null)
    {
        // 兼容旧调用：统一走安全播放；parentTarget 仅在非空时重挂
        GameObject go = PlayPreparedVfx(prefab, position, 1, lifetime, 1f, prepareParticles: true);
        if (go != null && parentTarget != null)
            go.transform.SetParent(parentTarget, true);
        return go;
    }

    IEnumerator CoReleaseVfx(GameObject go, float lifetime)
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0.05f, lifetime));
        if (go == null) yield break;
        go.transform.SetParent(transform, true);
        if (PoolManager.Instance != null)
            PoolManager.Instance.Release(go);
        else
            Destroy(go);
    }

    static void PlayAllParticles(GameObject go)
    {
        if (go == null) return;
        var pss = go.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            pss[i].Clear(true);
            pss[i].Play(true);
        }
    }

    /// <summary>2D 侧视：用 scale.x 翻转，禁止 Rotate Y（会把 Billboard 侧对镜头）。</summary>
    static void ApplyVfxFacing(GameObject go, int facingDir)
    {
        if (go == null) return;
        Vector3 ls = go.transform.localScale;
        float absX = Mathf.Abs(ls.x);
        ls.x = absX * (facingDir < 0 ? -1f : 1f);
        go.transform.localScale = ls;
    }

    void SetVFXSortingLayer(Transform t)
    {
        var sr = t.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = GameConfig.SORT_VFX;
        }
        var psr = t.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            psr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            psr.sortingOrder = GameConfig.SORT_VFX;
        }
        foreach (Transform child in t)
            SetVFXSortingLayer(child);
    }

    #endregion
}
