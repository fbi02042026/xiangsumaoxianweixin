using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// 通关宝箱流程 partial —— 引导宝箱/装备掉落演出（纯位移拆出，无逻辑改动）
public partial class StageClearRewardDirector
{
    /// <summary>
    /// 引导：在玩家前方放置并显示宝箱，等走近（超时则轻推）。
    /// </summary>
    public IEnumerator CoTutorialPlaceChest(float aheadDist = 4f, bool waitForHeroApproach = true)
    {
        CacheSceneRefs();
        if (_boxRoot == null)
        {
            Debug.LogWarning("[StageClearReward] 教程宝箱：场景无 box 节点");
            yield break;
        }

        var hero = Hero.Instance;
        float hx = hero != null ? UnitBase.GetCombatX(hero) : 0f;
        float z = _boxRoot.position.z;
        BattleManager.GetBattleVisibleX(out float visMin, out float visMax);
        float boxX = Mathf.Clamp(hx + aheadDist, visMin + 0.8f, visMax - 0.35f);
        _boxRoot.gameObject.SetActive(true);
        ApplyBoxVisual(ClearBoxTier.Mu);
        PlaceBoxAt(boxX, z);
        ForceBoxRenderersVisible();
        // #region agent log
        DebugAgentLog.Log("H10", "StageClearReward.CoTutorialPlaceChest", "box placed",
            $"{{\"boxX\":{boxX:F2},\"boxActive\":{IsBoxVisible.ToString().ToLower()},\"closeSr\":{(_closeSr != null).ToString().ToLower()}}}");
        // #endregion
        StopBoxEffect();
        EnsureBoxController();
        HoldBoxClosedPose();
        if (_closeSr != null) { _closeSr.enabled = true; _closeSr.gameObject.SetActive(true); }
        if (_openSr != null) { _openSr.enabled = false; _openSr.gameObject.SetActive(true); }
        // 摆放时按当前箱皮底边贴「可行走区域中心」（与正式关 CoReward 同一入口）。
        // 场景里 box 节点的 y 是美术手摆的，落点一律由 SnapBoxRootToGround 统一算，
        // 只改 x/z 的地方不再各自决定高度（2026-09-27：单一真源，避免又飘回半空）。
        SnapBoxRootToGround();

        float wait = 0f;
        const float maxWalkWait = 5f;
        if (waitForHeroApproach)
        while (wait < maxWalkWait)
        {
            wait += Time.unscaledDeltaTime;
            if (hero != null)
            {
                float dist = Mathf.Abs(UnitBase.GetCombatX(hero) - boxX);
                if (dist <= 2.6f) break;
                if (wait > 0.8f && dist > 3f)
                {
                    float step = Mathf.Sign(boxX - UnitBase.GetCombatX(hero))
                        * Mathf.Min(14f * Time.unscaledDeltaTime, dist - 2.2f);
                    if (Mathf.Abs(step) > 0.001f)
                    {
                        var p = hero.transform.position;
                        p.x += step;
                        GameConfig.SetWorldPosition(hero.gameObject, p);
                    }
                }
                if (wait >= maxWalkWait - 0.05f) break;
            }
            yield return null;
        }
    }

    /// <summary>
    /// 引导：开箱 → 武器从小变大弹出 → 落地并上下晃动 → 返回地面图标（弹窗在此之前不要开）。
    /// </summary>
    public IEnumerator CoTutorialOpenChestAndDropEquip(EquipInstance drop, System.Action<GameObject> onGroundIcon)
    {
        CacheSceneRefs();
        if (_boxRoot == null)
        {
            onGroundIcon?.Invoke(null);
            yield break;
        }

        _boxRoot.gameObject.SetActive(true);
        EnsureBoxController();
        // 先对齐开箱姿态地面，再播特效，避免 World 粒子留在旧高度显得偏下
        if (_closeSr != null) _closeSr.enabled = false;
        if (_openSr != null) _openSr.enabled = true;
        SnapBoxRootToGround();

        if (_boxAnim != null)
        {
            _boxAnim.enabled = true;
            PlayBoxOpenEffect();
            ShowTierEffect(ClearBoxTier.Mu); // 教程固定木箱 → 普通开箱特效 1
            _boxAnim.Play("open1", 0, 0f);
            yield return WaitAnimOrSeconds(_boxAnim, "open1", 0.9f);
        }
        else
            yield return new WaitForSecondsRealtime(0.4f);

        SnapBoxRootToGround();

        GameObject ground = null;
        if (drop != null)
        {
            Vector3 popStart = _boxRoot.position + new Vector3(0.25f, 1.05f, 0f);
            popStart.y = UnitBase.GROUND_Y + 1.05f;
            ground = CreateGroundDrop(popStart, drop);
            if (ground != null)
            {
                Vector3 land = _boxRoot.position + new Vector3(0.85f, 0f, 0f);
                land.y = UnitBase.GROUND_Y;
                var sr = ground.GetComponent<SpriteRenderer>();
                if (sr != null && sr.sprite != null)
                    land.y += sr.bounds.extents.y;
                yield return CoTutorialEquipPopAndBounce(ground.transform, popStart, land);
            }
        }

        onGroundIcon?.Invoke(ground);
        yield return new WaitForSecondsRealtime(0.25f);
        if (_boxAnim != null) _boxAnim.Play("open2", 0, 0f);
        SnapBoxRootToGround();
        // 2026-09-28 主人反馈「特效也没有看到」：原来 open2 一 Play 立刻就跟一句 HideBoxVisual，
        // 整个 box（连同 effect 下 1/2/3 的 SparkleWhite / PowerupGlow 粒子）同帧被 SetActive(false)，
        // 粒子刚冒头就被掐灭。这里等 open2 播完，再留 0.6 秒给粒子飘一下，最后才收箱。
        if (_boxAnim != null)
            yield return WaitAnimOrSeconds(_boxAnim, "open2", 0.9f);
        yield return new WaitForSecondsRealtime(0.6f);
        HideBoxVisual();
    }

    static IEnumerator CoTutorialEquipPopAndBounce(Transform icon, Vector3 start, Vector3 land)
    {
        if (icon == null) yield break;

        const float popDur = 0.38f;
        const float dropDur = 0.34f;
        const float bounceDur = 1.05f;
        Vector3 mid = start + new Vector3(0.15f, 0.45f, 0f);

        float t = 0f;
        while (t < popDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / popDur));
            icon.position = Vector3.Lerp(start, mid, u);
            float s = Mathf.Lerp(0.08f, 0.52f, u);
            icon.localScale = Vector3.one * s;
            yield return null;
        }

        t = 0f;
        while (t < dropDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dropDur);
            float arc = Mathf.Sin(u * Mathf.PI) * 0.35f;
            icon.position = Vector3.Lerp(mid, land, u) + new Vector3(0f, arc, 0f);
            yield return null;
        }

        t = 0f;
        float baseY = land.y;
        while (t < bounceDur)
        {
            t += Time.unscaledDeltaTime;
            float u = t / bounceDur;
            float amp = 0.18f * (1f - u);
            icon.position = new Vector3(land.x, baseY + Mathf.Abs(Mathf.Sin(u * Mathf.PI * 5f)) * amp, land.z);
            yield return null;
        }
        icon.position = land;
        icon.localScale = Vector3.one * 0.48f;
    }

    [System.Obsolete("Use CoTutorialPlaceChest + CoTutorialOpenChestAndDropEquip")]
    public IEnumerator CoTutorialChestDrop(EquipInstance drop, float aheadDist = 6.5f)
    {
        yield return CoTutorialPlaceChest(aheadDist);
    }

    [System.Obsolete("Use CoTutorialOpenChestAndDropEquip")]
    public IEnumerator CoTutorialOpenChest(EquipInstance drop, System.Action<GameObject> onGroundIcon)
    {
        yield return CoTutorialOpenChestAndDropEquip(drop, onGroundIcon);
    }
}
