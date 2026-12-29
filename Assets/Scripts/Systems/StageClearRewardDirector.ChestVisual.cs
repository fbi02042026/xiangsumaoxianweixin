using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// 通关宝箱流程 partial —— 宝箱视觉/层级/特效（纯位移拆出，无逻辑改动）
public partial class StageClearRewardDirector
{
    /// <summary>
    /// 宝箱层级：**与单位同一套规则** —— SortingGroup 的 order 随脚下 Y 变化（越靠下越靠前），
    /// 这样箱子会按它在场上的位置参与前后遮挡，而不是永远压在所有东西前面。
    /// （2026-09-18 修：之前写死 SORT_MAPROOT+5=15，与单位同档且恒定，导致宝箱永远在最前。）
    /// close/open 精灵的 1/2 只是**组内相对**次序（与怪的 身体1/血条2 同口径），不再当作绝对 order 用。
    /// </summary>
    /// <remarks>
    /// 相对次序常量放在类级：<c>EnsureBoxVisualFallback</c> 补建箱皮时用同一组值，避免两处各写一份。
    /// </remarks>
    private const int BoxShadowRel = 0;
    private const int BoxCloseRel = 1;
    private const int BoxOpenRel = 2;

    void ApplyBoxSorting()
    {
        if (_boxRoot == null) return;

        // 用脚底 Y：有地面精灵就取地面精灵，否则取 boxRoot 自身
        float footY = _boxRoot.position.y;
        var groundSr = GetBoxGroundSprite();
        if (groundSr != null) footY = groundSr.transform.position.y;

        var sg = _boxRoot.GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (sg == null) sg = _boxRoot.GetComponentInChildren<UnityEngine.Rendering.SortingGroup>();
        if (sg == null) sg = _boxRoot.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
        sg.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        // 2026-09-27 主人反馈「宝箱还是看不见」：这一行原来会算出**低于地图**的 order。
        // 公式 15 - footY*40 在 footY 为正（地面/箱子在原点上方）时会掉到 10 以下，
        // 而地图根是 SORT_MAPROOT=10 → 箱子被地图整块盖掉，等于隐形。
        // 加下限：至少压在地图之上（SORT_MAPROOT + 5 = 15，与单位同档起点），
        // 同时保留按 Y 参与前后遮挡的原意。要再往上只调这个下限。
        // 【2026-10-06 主人拍板「宝箱改改 order」】原来箱子与单位用**同一条公式** →
        // 同一个 Y 上两者 order 完全相同，谁后渲染谁盖谁，结果箱子把敌人挡住了。
        // 现在整箱压到「同 Y 的角色之下 5 档」：箱子仍按前后 Y 参与遮挡，但永远不挡角色。
        // 下限只要求压在地图之上（SORT_MAPROOT + 1），不再抬到与单位同档。
        const int BoxBelowUnit = 5;
        int minBoxOrder = GameConfig.SORT_MAPROOT + 1;
        // 2026-10-06：改走 GameConfig.ComputeUnitSortOrder（与怪同一个出口），不再自己抄一条公式。
        sg.sortingOrder = Mathf.Max(minBoxOrder,
            GameConfig.ComputeUnitSortOrder(footY) - BoxBelowUnit);

        // 【2026-10-06 修 · 主人原话「宝箱还是遮挡住怪了，这个 order 怎么总有问题」】
        // 根因：这三个值原来写的是**绝对口径** 11/12/13（贴合「地图根 10」那套老常数），
        // 但它们身在箱子自己的 SortingGroup 里 —— 引擎会把 group 的 order **叠加**上去，
        // 于是箱子实际成了 11+11=22 ~ 11+13=24，而怪是「group + 0/1/2」→ 箱子永远压在怪前面。
        // 现在改成与怪**同一套相对口径**：影子 0 / 箱皮 1 / 开箱 2（怪是 影子0/身体1/血条2）。
        // 组内顺序不变（影子仍在箱皮之下），但整箱回到与怪同一量级，按脚下 Y 正常参与遮挡。
        if (_closeSr != null)
        {
            _closeSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _closeSr.sortingOrder = BoxCloseRel;
        }
        if (_openSr != null)
        {
            _openSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _openSr.sortingOrder = BoxOpenRel;
        }
        // 影子仍在箱皮之下（0 < 1），整箱 group 至少压在地图之上（SORT_MAPROOT + 1）。
        // 只在这里统一铺排层级，别再靠 ForceBoxRenderersVisible 顺手把它打成 order 0。
        if (_shadowSr != null)
        {
            _shadowSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _shadowSr.sortingOrder = BoxShadowRel;
        }
    }

    void EnsureBoxController()
    {
        EnsureBoxPhysicsDisabled();
        ApplyBoxSorting();
        if (_boxAnim == null) return;
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            if (_boxAnim.runtimeAnimatorController == null)
            {
                var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                    "Assets/Art/Effects/Ani/box/box.controller");
                if (ctrl != null) _boxAnim.runtimeAnimatorController = ctrl;
            }
        }
#endif
    }

    /// <summary>
    /// 运行时兜底补建箱皮：当 _boxRoot 存在但 close/open 精灵整体缺失（箱皮预制体丢失）时，
    /// 在 _boxRoot（或动画宿主）下补建 close/open 的 SpriteRenderer 与 effect 占位根，
    /// 使宝箱可见、可被换皮、可被开关。不补 Animator、不加载 box.controller ——
    /// 原动画绑定路径随预制体丢失，强行挂 controller 反而会把 close 的 alpha 驱动成透明。
    /// 仅在箱皮整体缺失（close/open 都没有）时动手；已有箱皮一律不动。
    /// </summary>
    void EnsureBoxVisualFallback()
    {
        if (_boxRoot == null) return;
        // 已有箱皮（close/open 任一存在）则不动
        if (_closeSr != null || _openSr != null) return;

        var host = _boxAnimHost != null ? _boxAnimHost : _boxRoot;
        // 防止运行时重复补建：host 下已有 close/open 子节点则跳过（重进 CacheSceneRefs 时场景里已存在）
        if (FindChildIgnoreCase(host, "close") != null || FindChildIgnoreCase(host, "open") != null)
            return;

        // close：空 GameObject + SpriteRenderer，sprite 留空由 ApplyBoxVisual 按稀有度填充
        var closeGo = new GameObject("close");
        closeGo.transform.SetParent(host, false); // 保持默认位置/缩放（零/一），不手动设置
        var closeSr = closeGo.AddComponent<SpriteRenderer>();
        closeSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        closeSr.sortingOrder = BoxCloseRel; // 与 ApplyBoxSorting 同一个类级常量，不另写一份

        // open：同上，排序 +1
        var openGo = new GameObject("open");
        openGo.transform.SetParent(host, false);
        var openSr = openGo.AddComponent<SpriteRenderer>();
        openSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        openSr.sortingOrder = BoxOpenRel; // 与 ApplyBoxSorting 同一个类级常量，不另写一份

        // effect：仅作粒子根占位，无组件
        var effectGo = new GameObject("effect");
        effectGo.transform.SetParent(host, false);

        // 赋回字段，供后续 CacheSceneRefs 的查找赋值与贴地采样使用
        _closeSr = closeSr;
        _openSr = openSr;
        _effectRoot = effectGo.transform;
    }

    public static ClearBoxTier ResolveBoxTier(StageType stageType)
    {
        float roll = Random.value;
        switch (stageType)
        {
            case StageType.Boss:
                return ClearBoxTier.Jin;
            case StageType.Elite:
                return roll < BoxUpgradeChance ? ClearBoxTier.Jin : ClearBoxTier.Yin;
            default:
                // 普通及其它功能关：木箱，小概率银箱
                return roll < BoxUpgradeChance ? ClearBoxTier.Yin : ClearBoxTier.Mu;
        }
    }

    static float TierScale(ClearBoxTier tier)
    {
        switch (tier)
        {
            case ClearBoxTier.Yin: return YinScaleMul;
            case ClearBoxTier.Jin: return JinScaleMul;
            default: return 1f;
        }
    }

    static string TierPrefix(ClearBoxTier tier)
    {
        switch (tier)
        {
            case ClearBoxTier.Yin: return "yinbox";
            case ClearBoxTier.Jin: return "jinbox";
            default: return "mubox";
        }
    }

    void ApplyBoxVisual(ClearBoxTier tier)
    {
        if (_boxRoot == null) return;

        float s = TierScale(tier);
        // 缩放挂在外层 box：动画曲线/close·open 本地坐标不变，粒子跟着变大
        _boxRoot.localScale = _boxBaseScale * s;
        if (_effectRoot != null)
            _effectRoot.localScale = _effectBaseScale;

        Sprite closeSp = LoadBoxSprite(TierPrefix(tier) + "_close");
        Sprite openSp = LoadBoxSprite(TierPrefix(tier) + "_open");
        if (_closeSr != null && closeSp != null) _closeSr.sprite = closeSp;
        if (_openSr != null && openSp != null) _openSr.sprite = openSp;
        // 换皮后箱皮尺寸可能变（木/银/金），影子与特效按新箱皮重新对齐一次
        AlignShadowAndEffectToSkin();
        StopBoxEffect();
    }

    /// <summary>
    /// 关箱待机：先手动复位 close/open 显隐（兜底，万一动画绑定失效图还在），
    /// 再保持 Animator 启用并播 close。close.anim 是主人做的"从天上掉下来落稳"动画
    /// （0.5s 非循环，播完停末帧）。不再禁用 Animator（旧 prefab 无 close 动画时的兜底已不需要）。
    /// </summary>
    void HoldBoxClosedPose()
    {
        StopBoxEffect();
        if (_closeSr != null)
        {
            _closeSr.gameObject.SetActive(true);
            _closeSr.enabled = true;
            var c = _closeSr.color;
            c.a = 1f;
            _closeSr.color = c;
            // 2026-09-24：不再手动挪 close 的 localPosition（旧兜底的 (0,1,0) 已删）——
            // close 的位置/下落完全由主人做的 close.anim 驱动，prefab 里的摆放就是初始位。
        }
        if (_openSr != null)
        {
            _openSr.enabled = false;
            _openSr.gameObject.SetActive(true);
        }
        ApplyBoxSorting();
        // Animator 保持启用，播下落落稳动画
        if (_boxAnim != null)
        {
            _boxAnim.enabled = true;
            _boxAnim.Play("close", 0, 0f);
        }
        // 下落动画只驱动 close —— 影子 / 特效按箱皮当前位置补一次，别被落在原地
        AlignShadowAndEffectToSkin();
    }

    /// <summary>当前显示在场上的那张箱皮（用于取底边贴地）。</summary>
    SpriteRenderer GetBoxGroundSprite()
    {
        if (_openSr != null && _openSr.enabled && _openSr.sprite != null) return _openSr;
        if (_closeSr != null && _closeSr.sprite != null) return _closeSr;
        if (_openSr != null && _openSr.sprite != null) return _openSr;
        return null;
    }

    /// <summary>
    /// 宝箱贴地：把当前箱皮的**底边**对齐到「可行走区域中心」的地面高度。
    /// 2026-09-27 主人拍板：宝箱悬在半空（偏上、没落地），应落在可行走区域中心。
    /// 旧的 2026-09-24「位置锁死、以美术手摆 y 为准」实现（连同 useOpenVisual 开关、+0.12 魔数）
    /// 已整段删除，不留回退分支 —— 落点真源只有一个：BattleLaneBounds 的车道中心。
    /// </summary>
    void SnapBoxRootToGround()
    {
        if (_boxRoot == null) return;

        var sr = GetBoxGroundSprite();
        if (sr == null)
        {
            // fail closed：没有箱皮就量不出底边，宁可不动位置也要把问题报出来。
            // 开箱那段会每帧调用本方法，只报一次，避免刷屏淹没别的错。
            if (!_boxSnapErrorLogged)
            {
                _boxSnapErrorLogged = true;
                Debug.LogError("[StageClearReward] 宝箱贴地失败：box 下没有可用箱皮 SpriteRenderer，位置保持不动");
            }
            return;
        }

        BattleLaneBounds.GetLaneOffsetRange(out float laneMin, out float laneMax);
        float groundY = UnitBase.GROUND_Y + (laneMin + laneMax) * 0.5f;

        float dy = groundY - sr.bounds.min.y;
        var p = _boxRoot.position;
        float beforeY = p.y;
        p.y += dy;
        _boxRoot.position = p;
        // 贴完地，影子 / 特效再按箱皮自己的底边对齐一次（见 AlignShadowAndEffectToSkin）
        AlignShadowAndEffectToSkin();
        // #region agent log（只在真的挪动了才打，避免开箱那段每帧刷屏）
        if (Mathf.Abs(dy) >= 0.0005f)
            DebugAgentLog.Log("H6", "StageClearRewardDirector.SnapBoxRootToGround", "box_snap",
                $"{{\"beforeY\":{beforeY:F3},\"afterY\":{p.y:F3},\"groundY\":{groundY:F3},\"boundsMinY\":{sr.bounds.min.y:F3}}}");
        // #endregion
    }

    /// <summary>
    /// 【2026-10-07 主人拍板】影子 / 特效**跟着箱皮整体走**，不再各飘各的。
    ///
    /// <para>主人原话：「我说的是 PosY —— 阴影在 box 的头顶位置，没有用我的预制体里的位置；
    /// 还有那个特效也是有偏移了。」</para>
    ///
    /// <para><b>根因</b>：<c>close.anim</c>（主人做的「从天上掉下来落稳」）里只有
    /// <c>path: close</c> 的 <c>m_LocalPosition.y</c> 曲线；<c>shadow</c> 和 <c>effect</c>
    /// <b>不在这条动画里</b>。于是箱皮被动画挪动时，影子与特效纹丝不动，
    /// 预制体里摆好的相对位置当场散架 —— 这不是代码在调 box 里的位置，是动画只驱动了其中一层。</para>
    ///
    /// <para><b>做法</b>：不改预制体、不写任何偏移魔数。偏移量<b>从箱皮自己的 bounds 量出来</b>：
    /// 影子中心对齐箱皮底边，特效根对齐箱皮中心。箱皮怎么动（动画 / 换皮换尺寸）它们就怎么跟。</para>
    /// </summary>
    void AlignShadowAndEffectToSkin()
    {
        var sr = GetBoxGroundSprite();
        if (sr == null || _boxRoot == null) return;
        Bounds b = sr.bounds;

        if (_shadowSr != null)
        {
            var sp = _shadowSr.transform.position;
            float before = sp.y;
            sp.y = b.min.y;              // 影子中心压在箱皮底边：箱皮在哪，影子就在哪
            if (Mathf.Abs(sp.y - before) > 0.0005f)
                _shadowSr.transform.position = sp;
        }
        if (_effectRoot != null)
        {
            var ep = _effectRoot.position;
            float before = ep.y;
            ep.y = b.center.y;           // 特效根对齐箱皮中心（换皮尺寸变了也不会偏）
            if (Mathf.Abs(ep.y - before) > 0.0005f)
                _effectRoot.position = ep;
        }
    }

    void PlaceBoxAt(float worldX, float worldZ)
    {
        if (_boxRoot == null) return;
        var p = _boxRoot.position;
        p.x = worldX;
        p.z = worldZ;
        _boxRoot.position = p;
        ApplyBoxSorting();
    }

    void ForceBoxRenderersVisible()
    {
        if (_boxRoot == null) return;
        _boxRoot.gameObject.SetActive(true);
        var srs = _boxRoot.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            srs[i].gameObject.SetActive(true);
            srs[i].enabled = true;
            srs[i].sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            // 2026-09-28 主人反馈「阴影都不见了」：影子以前落在这一行里被 Reset 成 order 0，
            // 结果被地图根（SORT_MAPROOT=10）整块盖掉。影子归 ApplyBoxSorting 管，这里跳过。
            if (srs[i] != _closeSr && srs[i] != _openSr && srs[i] != _shadowSr &&
                (_effectRoot == null || !srs[i].transform.IsChildOf(_effectRoot)))
                srs[i].sortingOrder = 0;
        }
        ApplyBoxSorting();
        if (_closeSr != null)
        {
            _closeSr.enabled = true;
            _closeSr.gameObject.SetActive(true);
        }
    }

    /// <summary>关箱/待机：不播烟花。</summary>
    void StopBoxEffect()
    {
        if (_effectRoot == null)
            _effectRoot = FindChildIgnoreCase(_boxAnimHost != null ? _boxAnimHost : _boxRoot, "effect");
        if (_effectRoot == null) return;
        var particles = _effectRoot.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            if (particles[i] == null) continue;
            particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    /// <summary>
    /// 按稀有度只开对应编号的开箱特效节点，关掉另外两个（1=普通木箱、2=稀有银箱、3=传奇金箱）。
    /// 在播 open1 的同时调用；节点为 null 时静默跳过。
    /// </summary>
    void ShowTierEffect(ClearBoxTier tier)
    {
        if (_fxMu != null) _fxMu.gameObject.SetActive(tier == ClearBoxTier.Mu);
        if (_fxYin != null) _fxYin.gameObject.SetActive(tier == ClearBoxTier.Yin);
        if (_fxJin != null) _fxJin.gameObject.SetActive(tier == ClearBoxTier.Jin);
        if (tier == ClearBoxTier.Mu) ActivateAndPlayNode(_fxMu);
        else if (tier == ClearBoxTier.Yin) ActivateAndPlayNode(_fxYin);
        else ActivateAndPlayNode(_fxJin);
    }

    /// <summary>激活并播放某个开箱特效节点（含其下 SpriteRenderer 与 ParticleSystem），并设好 VFX 排序。</summary>
    void ActivateAndPlayNode(Transform node)
    {
        if (node == null) return;
        node.gameObject.SetActive(true);
        var srs = node.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            srs[i].gameObject.SetActive(true);
            srs[i].enabled = true;
            srs[i].sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            srs[i].sortingOrder = GameConfig.SORT_VFX;
        }
        var ps = node.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < ps.Length; i++)
        {
            if (ps[i] == null) continue;
            ps[i].gameObject.SetActive(true);
            ps[i].Clear(true);
            ps[i].Play(true);
            var pr = ps[i].GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                pr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                pr.sortingOrder = GameConfig.SORT_VFX;
            }
        }
    }

    /// <summary>t 是否为 node 自身或其后裔。</summary>
    static bool IsWithin(Transform t, Transform node)
    {
        if (node == null) return false;
        while (t != null)
        {
            if (t == node) return true;
            t = t.parent;
        }
        return false;
    }

    /// <summary>粒子/精灵是否属于按稀有度分开关的 1/2/3 节点（这些由 ShowTierEffect 负责）。</summary>
    bool IsTierEffectNode(Transform t)
    {
        return IsWithin(t, _fxMu) || IsWithin(t, _fxYin) || IsWithin(t, _fxJin);
    }

    /// <summary>开箱瞬间：撒烟花/粒子（仅 open 时调用）。</summary>
    void PlayBoxOpenEffect()
    {
        if (_boxRoot == null) return;
        if (_effectRoot == null)
            _effectRoot = FindChildIgnoreCase(_boxAnimHost != null ? _boxAnimHost : _boxRoot, "effect");
        if (_effectRoot == null) return;
        if (!_effectRoot.gameObject.activeSelf)
            _effectRoot.gameObject.SetActive(true);
        var particles = _effectRoot.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            if (particles[i] == null) continue;
            // 1/2/3 按稀有度分开关的节点交由 ShowTierEffect 处理，这里跳过
            if (IsTierEffectNode(particles[i].transform)) continue;
            if (!particles[i].gameObject.activeSelf)
                particles[i].gameObject.SetActive(true);
            particles[i].Clear(true);
            particles[i].Play(true);
            var pr = particles[i].GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                pr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                pr.sortingOrder = GameConfig.SORT_VFX;
            }
        }
        var srs = _effectRoot.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            // 1/2/3 按稀有度分开关的节点交由 ShowTierEffect 处理，这里跳过
            if (IsTierEffectNode(srs[i].transform)) continue;
            srs[i].sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            srs[i].sortingOrder = GameConfig.SORT_VFX;
        }
        ApplyBoxSorting();
    }

    static Sprite LoadBoxSprite(string fileNameNoExt)
    {
        Sprite sp = Resources.Load<Sprite>("UI/box/" + fileNameNoExt);
        if (sp != null) return sp;
        Texture2D tex = Resources.Load<Texture2D>("UI/box/" + fileNameNoExt);
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            if (sp == null)
                sp = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Art/UI/box/{fileNameNoExt}.png");
            if (tex == null)
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Art/UI/box/{fileNameNoExt}.png");
            if (sp != null) return sp;
        }
#endif
        if (tex == null) return null;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    public void HideClearProps()
    {
        if (_boxRoot != null) _boxRoot.gameObject.SetActive(false);
        if (_chuansongmen != null) _chuansongmen.gameObject.SetActive(false);
        _running = false;
    }
}
