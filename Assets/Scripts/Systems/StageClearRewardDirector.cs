using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 通关宝箱流程：按关卡换箱皮 → open1→open2 → 金币飞入 → 三选一 → chuansongmen。
/// 箱皮：普通 mubox（小概率 yinbox）；精英 yinbox（小概率 jinbox）；Boss jinbox。
/// 尺寸：yin=mu×1.2，jin=yin×1.2；粒子跟缩放变大，动画曲线/本地坐标不变。
/// </summary>
public class StageClearRewardDirector : MonoBehaviour
{
    public static StageClearRewardDirector Instance { get; private set; }

    const float BoxUpgradeChance = 0.12f;
    const float YinScaleMul = 1.2f;
    const float JinScaleMul = 1.2f * 1.2f; // 相对木箱

    /// <summary>Boss 宝箱额外钻石（2026-10-23 主人拍板：每个 Boss 宝箱 +10 钻）。
    /// 【2026-10-31】除无限裂隙外全部去宝箱后，Boss 钻由
    /// <see cref="BattleManager"/> 的「跳过宝箱」分支直接入账，本常量即那笔的唯一数值出口
    ///（public 供 BattleManager 读，不另写魔数）。</summary>
    public const int BossChestDiamond = 10;

    Transform _boxRoot;
    Transform _boxAnimHost;
    Transform _effectRoot;
    Transform _fxMu;   // 开箱特效：普通木箱（effect 下节点 "1"）
    Transform _fxYin;  // 开箱特效：稀有银箱（effect 下节点 "2"）
    Transform _fxJin;  // 开箱特效：传奇金箱（effect 下节点 "3"）
    SpriteRenderer _closeSr;
    SpriteRenderer _openSr;
    /// <summary>箱底投影（box 下 "shadow"）。2026-09-28 主人反馈「阴影都不见了」—— 以前没人管它的排序。</summary>
    SpriteRenderer _shadowSr;
    Animator _boxAnim;
    Transform _chuansongmen;
    Vector3 _boxBaseScale = Vector3.one;
    Vector3 _effectBaseScale = Vector3.one;
    Vector3 _boxScenePos;
    bool _boxSnapErrorLogged;
    bool _running;

    public bool IsRunning => _running;
    public Transform ChuanSongMen => _chuansongmen;

    /// <summary>教程宝箱世界 X（未放置时退回玩家前方）。</summary>
    public float ChestWorldX
    {
        get
        {
            if (_boxRoot != null && _boxRoot.gameObject.activeInHierarchy)
                return _boxRoot.position.x;
            var hero = Hero.Instance;
            return hero != null ? UnitBase.GetCombatX(hero) + 4f : 0f;
        }
    }

    public bool IsBoxVisible =>
        _boxRoot != null && _boxRoot.gameObject.activeInHierarchy
        && _closeSr != null && _closeSr.enabled;

    /// <summary>清场后把玩家拉回宝箱前，面向宝箱。</summary>
    public void SnapHeroBeforeChest(float standOffset = 2.35f)
    {
        var hero = Hero.Instance;
        if (hero == null || _boxRoot == null) return;
        float boxX = _boxRoot.position.x;
        float targetX = boxX - standOffset;
        float hx = UnitBase.GetCombatX(hero);
        if (Mathf.Abs(hx - targetX) > 1.5f)
        {
            var p = hero.transform.position;
            p.x = targetX;
            GameConfig.SetWorldPosition(hero.gameObject, p);
        }
        hero.Face(1);
        if (hero.rb != null) hero.rb.velocity = Vector2.zero;
    }

    public void HideBoxVisual()
    {
        StopBoxEffect();
        if (_boxRoot != null) _boxRoot.gameObject.SetActive(false);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void CacheSceneRefs()
    {
        // 每次进战必须按当前场景重采，避免 DDOL 导演沿用上一局坐标/缩放
        InvalidateSceneCache();

        var wr = GameObject.Find("WorldRoot");
        Transform root = wr != null ? wr.transform : null;
        // 外层 WorldRoot/box（缩放挂这里，不动动画本地曲线）
        _boxRoot = null;
        string[] boxNames = { "box", "chest", "treasure", "宝箱", "rewardbox", "clearbox", "chestbox" };
        if (root != null)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                foreach (var bn in boxNames)
                {
                    if (string.Equals(c.name, bn, System.StringComparison.OrdinalIgnoreCase))
                    {
                        _boxRoot = c;
                        break;
                    }
                }
                if (_boxRoot != null) break;
            }
        }
        if (_boxRoot == null)
        {
            foreach (var bn in boxNames)
            {
                _boxRoot = FindChildIgnoreCase(null, bn);
                if (_boxRoot != null) break;
            }
        }
        if (_boxRoot == null)
        {
            string childNames = root != null ? "" : "(无 WorldRoot)";
            if (root != null)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < root.childCount; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append(root.GetChild(i).name);
                }
                childNames = sb.ToString();
            }
            Debug.LogError($"[StageClearReward] 未找到宝箱节点（候选名: {string.Join("/", boxNames)}）。WorldRoot 子节点: {childNames}。请在该场景 WorldRoot 下放置名为 box 的宝箱节点（含 close/open 子精灵）。");
        }

        _chuansongmen = FindChildIgnoreCase(root, "chuansongmen") ?? FindChildIgnoreCase(null, "chuansongmen");

        if (_boxRoot != null)
        {
            _boxAnim = _boxRoot.GetComponentInChildren<Animator>(true);
            _boxAnimHost = _boxAnim != null ? _boxAnim.transform : _boxRoot;
            // 箱皮兜底：_boxRoot 在但 close/open 精灵整体缺失（预制体丢失）时，运行时补建渲染节点。
            // 必须在 _closeSr/_openSr/_effectRoot 赋值之前调用，使后面的查找与贴地采样能拿到刚建好的节点。
            EnsureBoxVisualFallback();
            var closeT = FindChildIgnoreCase(_boxAnimHost, "close");
            var openT = FindChildIgnoreCase(_boxAnimHost, "open");
            _closeSr = closeT != null ? closeT.GetComponent<SpriteRenderer>() : null;
            _openSr = openT != null ? openT.GetComponent<SpriteRenderer>() : null;
            // 2026-09-28 主人反馈「阴影都不见了」：root 下还有个 "shadow" 从来没被采样过，
            // 于是它一直留在预制体的默认分层/order 上，被地图整块盖掉。这里补缓存。
            var shadowT = FindChildIgnoreCase(_boxAnimHost, "shadow")
                          ?? FindChildIgnoreCase(_boxRoot, "shadow");
            _shadowSr = shadowT != null ? shadowT.GetComponent<SpriteRenderer>() : null;
            if (_shadowSr == null && shadowT != null)
                _shadowSr = shadowT.GetComponentInChildren<SpriteRenderer>(true);
            // 【2026-10-06 诊断】主人报「宝箱没有 shadow 节点了」—— 只报不改：
            // 拿到就报它现在的数值（ApplyBoxSorting 之后才是最终 order），拿不到就报错说清没找到。
            // 代码从来没删过 box 下的任何节点，这里也不新建、不兜底。
            if (_shadowSr != null)
                Debug.Log($"[StageClearReward] 宝箱阴影：节点={_shadowSr.name} 路径={_shadowSr.transform.parent?.name}/{_shadowSr.name}" +
                          $" alpha={_shadowSr.color.a:F2} 预制体order={_shadowSr.sortingOrder}" +
                          $" 激活={_shadowSr.gameObject.activeInHierarchy} 可见={_shadowSr.enabled}");
            else
                Debug.LogError("[StageClearReward] 宝箱阴影：box 下找不到 shadow 节点（代码不新建、不删节点）。" +
                               "请确认 Resources/Prefabs/Battle/box.prefab 里的 shadow 子节点还在不在。");
            _effectRoot = FindChildIgnoreCase(_boxAnimHost, "effect");
            // 开箱特效按稀有度分节点（effect 下 "1"/"2"/"3"）：缓存并默认全关，
            // 由 ShowTierEffect 按 tier 在播 open1 时只开对应编号节点。
            _fxMu = _fxYin = _fxJin = null;
            if (_effectRoot != null)
            {
                _fxMu = FindChildIgnoreCase(_effectRoot, "1");
                _fxYin = FindChildIgnoreCase(_effectRoot, "2");
                _fxJin = FindChildIgnoreCase(_effectRoot, "3");
                if (_fxMu != null) _fxMu.gameObject.SetActive(false);
                if (_fxYin != null) _fxYin.gameObject.SetActive(false);
                if (_fxJin != null) _fxJin.gameObject.SetActive(false);
            }
            _boxBaseScale = _boxRoot.localScale;
            if (_boxBaseScale == Vector3.zero) _boxBaseScale = Vector3.one;
            _effectBaseScale = _effectRoot != null ? _effectRoot.localScale : Vector3.one;
            if (_effectBaseScale == Vector3.zero) _effectBaseScale = Vector3.one;
            _boxScenePos = _boxRoot.position;
            EnsureBoxController();
            _boxRoot.gameObject.SetActive(false);
        }
        if (_chuansongmen != null)
            _chuansongmen.gameObject.SetActive(false);
    }

    /// <summary>切场景 / 重开战后调用，强制下次 CacheSceneRefs 重新采样。</summary>
    public void InvalidateSceneCache()
    {
        _boxRoot = null;
        _boxAnimHost = null;
        _effectRoot = null;
        _fxMu = null;
        _fxYin = null;
        _fxJin = null;
        _closeSr = null;
        _openSr = null;
        _shadowSr = null;
        _boxAnim = null;
        _chuansongmen = null;
        StopAllCoroutines();
        _running = false;
    }

    /// <summary>宝箱在 map 之上、与角色同层，避免被背景挡住。</summary>
    void EnsureBoxPhysicsDisabled()
    {
        if (_boxRoot == null) return;
        var cols = _boxRoot.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
            if (cols[i] != null) cols[i].enabled = false;
        var rbs = _boxRoot.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rbs.Length; i++)
        {
            if (rbs[i] == null) continue;
            rbs[i].isKinematic = true;
            rbs[i].velocity = Vector3.zero;
        }
    }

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

    public void Begin(List<EquipInstance> rewards, int bonusGold, StageType stageType = StageType.Normal)
    {
        if (_running) return;
        CacheSceneRefs();
        StartCoroutine(CoReward(rewards, bonusGold, stageType));
    }

    IEnumerator CoReward(List<EquipInstance> rewards, int bonusGold, StageType stageType)
    {
        _running = true;
        var bm = BattleManager.Instance;

        // 【2026-11-15 主人口径「不是每一层都开宝箱 只有每5和每10是开宝箱」
        //   +「打完直接开 然后弹 toast 然后接着就下一层 不要耽误过多时间」】
        // 无限裂隙唯一结算出口：开箱动画 / 逐枚飞币 / 飞钻 / 0.35s 等待全部跳过，
        // 入账从演出里原样搬到此处（一分不丢），直接进结算 → 一条 toast → 续层。
        // 【2026-11-14 主人拍板「打完获得宝箱后不用进传送门了 进下层」】不开门、不等玩家走进去。
        // 只有 5 的倍数层（精英 5/15/25… + BOSS 10/20/30…）把宝箱直接呈打开态；普通层连箱子都不出现。
        if (bm != null && bm.IsEndlessRift)
        {
            // ⚠ 局部变量名不能与下面演出段里的 goldDrop / bossDiamond 同名：
            // C# 局部声明空间覆盖整个方法块，前后重名会报 CS0136（快速通道是内层块，同样受约束）。
            int fastGold = Mathf.Max(0, bonusGold);
            if (fastGold > 0) bm.GrantRunGold(fastGold);           // 原 CoFlyCoin 逐枚入账之和
            int scrapGold = ScrapRewardEquips(rewards);            // 原宝箱装备折金，内部走 GrantRunGold
            int fastDiamond = GameConfig.EndlessBossDiamond(bm.EndlessRiftStage);
            if (stageType == StageType.Boss && fastDiamond > 0)
            {
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, fastDiamond, save: false, notify: false);
                SaveSystem.Instance?.Save();
                UIManager.Instance?.ShowToast($"Boss宝箱 钻石 +{fastDiamond}", true);   // 原 CoFlyDiamond 末尾那条，跨局货币不并进金币
            }
            bm.EndlessChestChainGold = fastGold + scrapGold;       // 结算只出一条「获得奖励金币 +N」
            if (GameConfig.IsEndlessChestStage(bm.EndlessRiftStage) && _boxRoot != null)
            {
                ApplyBoxVisual(ResolveBoxTier(stageType));
                _boxRoot.gameObject.SetActive(true);
                _boxRoot.position = _boxScenePos;
                SnapBoxRootToGround();
                if (_boxAnim != null) _boxAnim.enabled = false;     // 不播 open1/open2，直接呈打开态
                if (_closeSr != null) _closeSr.enabled = false;
                if (_openSr != null) _openSr.enabled = true;
            }
            else
                HideBoxVisual();                                    // 普通层不出现宝箱，也不残留上层的箱体
            RunDraftDirector.Instance?.NoteStageProgress();         // 原演出段末尾的局内构筑落档，跳过演出也不能跳
            bm.FinishStageAfterPortalReached();
            _running = false;
            yield break;
        }

        if (bm != null) bm.UnitsCanAct = false;

        ClearBoxTier tier = ResolveBoxTier(stageType);
        ApplyBoxVisual(tier);
        Debug.Log($"[StageClearReward] 宝箱品质={tier} stage={stageType}");

        // —— 宝箱：用场景脚底高度，不再额外抬高 ——
        if (_boxRoot != null)
        {
            _boxRoot.gameObject.SetActive(true);
            var p = _boxScenePos;
            _boxRoot.position = p;
            SnapBoxRootToGround();
            EnsureBoxController();
            if (_boxAnim != null)
            {
                _boxAnim.enabled = true;
                PlayBoxOpenEffect();
                ShowTierEffect(tier); // 按稀有度开对应开箱特效节点（1/2/3）
                _boxAnim.Play("open1", 0, 0f);
                yield return WaitAnimOrSeconds(_boxAnim, "open1", 1.15f);
                if (_closeSr != null) _closeSr.enabled = false;
                if (_openSr != null) _openSr.enabled = true;
                SnapBoxRootToGround();
                // open2 已在控制器里设为循环；播完 open1 后强制切入并保持循环
                _boxAnim.Play("open2", 0, 0f);
                SnapBoxRootToGround();
                float open2Snap = 0f;
                while (open2Snap < 2.5f)
                {
                    SnapBoxRootToGround();
                    open2Snap += Time.unscaledDeltaTime;
                    yield return null;
                }
                HideBoxVisual();
            }
            else
            {
                // 无 Animator（箱皮丢失兜底补建路径）：手动切到 open 显示并贴地，让玩家看到箱子开了
                if (_closeSr != null) _closeSr.enabled = false;
                if (_openSr != null) _openSr.enabled = true;
                SnapBoxRootToGround();
                PlayBoxOpenEffect();
                yield return new WaitForSecondsRealtime(0.8f);
            }
        }
        else
        {
            Debug.LogWarning("[StageClearReward] 场景缺少 box 节点，跳过开箱动画");
            yield return new WaitForSecondsRealtime(0.35f);
        }

        // —— 掉落金币飞入资源条 ——
        int goldDrop = Mathf.Max(0, bonusGold);
        if (goldDrop > 0)
        {
            int coinCount = Mathf.Clamp(goldDrop / 5, 6, 18);
            int goldPerCoin = Mathf.Max(1, goldDrop / coinCount);
            int goldRemain = goldDrop;
            Vector3 spawnGold = _boxRoot != null ? _boxRoot.position : Vector3.zero;
            spawnGold.y = UnitBase.GROUND_Y;

            for (int i = 0; i < coinCount; i++)
            {
                int add = (i == coinCount - 1) ? goldRemain : goldPerCoin;
                goldRemain -= add;
                Vector3 land = spawnGold + new Vector3(Random.Range(-0.6f, 0.6f), 0f, 0f);
                yield return StartCoroutine(CoFlyCoin(land, add));
                yield return new WaitForSecondsRealtime(0.04f);
            }
        }

        // —— 宝箱装备折金：装备已并入「类型三选一」的装备方向，不再单独挑 ——
        Vector3 spawn = _boxRoot != null ? _boxRoot.position : Vector3.zero;
        spawn.y = UnitBase.GROUND_Y;
        ScrapRewardEquips(rewards);

        // —— Boss 宝箱钻石（2026-10-23 主人拍板 +10 钻）：蓝色钻石从箱口弹出向上飘，直接入钱包 ——
        // 【2026-11-14 主人拍板「每隔10层奖励有个提升」】裂隙按档递增：10 层 10、20 层 15、30 层 20…；
        // 主线 / 活动本 Boss 关维持固定 10（EndlessBossDiamond 只对裂隙 10 的倍数层有意义）。
        int bossDiamond = BossChestDiamond;
        if (bm != null && bm.IsEndlessRift)
            bossDiamond = GameConfig.EndlessBossDiamond(bm.EndlessRiftStage);
        if (stageType == StageType.Boss && bossDiamond > 0)
        {
            yield return StartCoroutine(CoFlyDiamond(spawn, bossDiamond));
            // 【2026-11-24 主人拍板「Boss 钻石也按奖励发放」】宝箱链同样记一格（与跳过宝箱分支同口径）
            if (bm != null)
                bm.RunStats?.AddActivityReward("钻石", bossDiamond, CommonIconSprites.Load("icon_diamond_blue"));
        }

        yield return new WaitForSecondsRealtime(0.35f);

        // —— 局内构筑进度落档（供「继续上一局」）。升级抽卡统一在升级时发生，这里不再额外出三选一 ——
        RunDraftDirector.Instance?.NoteStageProgress();

        // 【2026-10-11 主人拍板】**取消「整理装备 → 点确定」这一拍，宝箱结算完直接出传送门。**
        // 主人原话：「还是没有传送门和继续按钮，我说过了直接出传送门」。
        // 旧流程在这里 `BattleLootMode.Enter` 等玩家点「确定 · 继续」，而那个按钮一度掉到屏幕外
        // （按背包面板底边下方 60 算，面板被竖屏适配贴底后 y≈-60）→ 玩家点不到 →
        // `while (!lootDone)` 一直空转 → 表现为「没有继续按钮、也永远不出传送门」。
        // 现在这一拍整个去掉：金币飞完、装备折金完，直接开门。
        //
        // ⚠ 连带：`BattleLootMode` 全库**已没有 Enter 调用点**，那条链路现在是无源死链
        // （RefreshLootModeChrome 的确认按钮、SkillOrderChip 的拖拽开关等条件恒为 false）。
        // 是否整条删除待主人拍板，奴家先不动别的（铁律 9：改过没问题的不许再私自改）。

        // —— 传送门 ——
        // 无限裂隙已在 CoReward 开头的快速通道结算完毕（零演出、直接续层），不会走到这里。
        // 【2026-10-11 主人拍板】门改用主人新加的预制体 Resources/VFX/other/world/chuansongmen，
        // 挂 BattleUI 下（门是 UI 节点，但 PortalGate 会把它钉在世界坐标上）。
        // 播放顺序：先「传送」节点 → 0.3s 后 door + SpinPortalBlue 一起出来。
        // 场景里那个旧的 chuansongmen 节点不再参与通关流程（不删，保留）。
        var gate = PortalGate.Open(BattleUI.Instance != null ? BattleUI.Instance.transform : null);
        if (gate != null)
        {
            bm?.NotifyChuanSongMenOpened(gate);
        }
        else
        {
            // 门开不出来也不能把玩家锁死在这一屏：报错之后直接走通关结算。
            Debug.LogError("[StageClearReward] 传送门没开出来（详见上面 PortalGate 的报错），直接走通关结算");
            bm?.FinishStageAfterPortalReached();
        }

        if (bm != null) bm.UnitsCanAct = true;
        _running = false;
    }

    /// <summary>宝箱掉落装备直接折金：装备已并入「类型三选一」的装备方向，不再单独挑。
    /// 【2026-11-15】返回折金总额，供裂隙并入「获得奖励金币 +N」一条提示；折金不再单独弹 toast。
    /// 宝箱链现仅无限裂隙在走（其它模式 2026-10-31 已整体下线），改动不波及其它玩法。</summary>
    int ScrapRewardEquips(List<EquipInstance> rewards)
    {
        if (rewards == null || rewards.Count == 0) return 0;
        var bm = BattleManager.Instance;
        if (bm == null) return 0;

        int total = 0;
        for (int i = 0; i < rewards.Count; i++)
            total += ScrapGold(rewards[i]);
        if (total <= 0) return 0;

        bm.GrantRunGold(total);   // 2026-10-18：走进账唯一出口（结算「金币」栏同账）
        return total;
    }

    /// <summary>给 chuansongmen 挂脉动动画（与旧 EndPoint PortalAnimator 同款）。</summary>
    static void EnsurePortalFx(Transform portal)
    {
        if (portal == null) return;
        var anim = portal.GetComponent<PortalAnimator>();
        if (anim == null) anim = portal.GetComponentInChildren<PortalAnimator>(true);
        if (anim == null) anim = portal.gameObject.AddComponent<PortalAnimator>();
        anim.enabled = true;
        anim.Warm();
        // 确保子节点可见
        for (int i = 0; i < portal.childCount; i++)
        {
            var c = portal.GetChild(i);
            if (c != null && !c.gameObject.activeSelf)
                c.gameObject.SetActive(true);
        }
    }

    void ApplyEquipChoice(List<EquipInstance> show, EquipInstance picked, bool doEquip)
    {
        var bm = BattleManager.Instance;
        if (bm == null) return;

        if (picked != null && doEquip)
        {
            if (BattleBagSystem.Instance != null && BattleBagSystem.Instance.TryEquipDirect(picked))
            {
                // 【2026-10-06 主人拍板】统计<b>不在这里调</b>：TryEquipDirect 内部已统一调
                // AchievementSystem.OnObtainEquip + AdventureLogAchievements.OnEquipPicked
                // （见 BattleBagSystem.cs:617-618）。外面再调一次会让成就 / 冒险日志翻倍 ——
                // 铁律 15「同一语义只留一个出口」，这条统计的出口就是 TryEquipDirect 那两行。
                UIManager.Instance?.ShowToast($"已装备：{picked.equipName ?? picked.templateId}", true);   // 2026-10-06 主人拍板：装备获得 force 弹；改走 TryEquipDirect 后「已装备」才名副其实（真的穿进槽里了）
            }
            else
            {
                int g = ScrapGold(picked);
                bm.GrantRunGold(g);
                UIManager.Instance?.ShowToast($"穿装失败，折合金币 +{g}", true);   // 2026-10-06 主人拍板：装备折金 force 弹；【2026-10-18 双钱包拆分】折金进「本局获得金币」
            }
        }
        else if (picked != null)
        {
            int g = ScrapGold(picked);
            bm.GrantRunGold(g);
            UIManager.Instance?.ShowToast($"已丢弃，折合金币 +{g}", true);   // 2026-10-06 主人拍板：装备丢弃（消失）force 弹；【2026-10-18 双钱包拆分】折金进「本局获得金币」
        }

        if (show != null)
        {
            int scrapTotal = 0;
            for (int i = 0; i < show.Count; i++)
            {
                var e = show[i];
                if (e == null || e == picked) continue;
                scrapTotal += ScrapGold(e);
            }
            if (scrapTotal > 0)
            {
                bm.GrantRunGold(scrapTotal);
                UIManager.Instance?.ShowToast($"其余折合金币 +{scrapTotal}", true);   // 2026-10-06 主人拍板：装备折金 force 弹；【2026-10-18 双钱包拆分】折金进「本局获得金币」
            }
        }
    }

    static int ScrapGold(EquipInstance e)
    {
        if (e == null) return 0;
        // 统一走 GameConfig.EquipScrapGold，避免多处各写一份折金公式。
        return GameConfig.EquipScrapGold(e.rarity, e.star);
    }

    IEnumerator CoFlyCoin(Vector3 from, int goldAdd)
    {
        var coin = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        coin.name = "DropCoin";
        coin.transform.position = from;
        coin.transform.localScale = Vector3.one * 0.18f;
        var col = coin.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = coin.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? rend.material.shader);
            rend.material.color = new Color(1f, 0.85f, 0.2f, 1f);
        }

        Vector3 to = from + new Vector3(0f, 2.5f, 0f);
        var goldText = BattleUI.Instance != null ? BattleUI.Instance.goldText : null;
        if (goldText != null)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                RectTransform rt = goldText.rectTransform;
                Vector3 screen = RectTransformUtility.WorldToScreenPoint(null, rt.position);
                // Canvas overlay: use screen point as approximate world ahead of camera
                to = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, Mathf.Abs(cam.transform.position.z)));
                to.z = from.z;
            }
        }

        float t = 0f;
        float dur = 0.45f;
        Vector3 start = from;
        while (t < dur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            float ease = u * u * (3f - 2f * u);
            Vector3 p = Vector3.Lerp(start, to, ease);
            p.y += Mathf.Sin(u * Mathf.PI) * 0.4f;
            coin.transform.position = p;
            yield return null;
        }

        Destroy(coin);
        if (BattleManager.Instance != null)
        {
            BattleManager.Instance.GrantRunGold(goldAdd);
        }
    }

    /// <summary>
    /// Boss 宝箱钻石飞行（2026-10-23 主人拍板）：蓝钻从箱口弹出向上飘散后入钱包。
    /// 战斗场景顶栏没有钻石文本（只有金币），飞行终点退化为向上飘（与金币无目标时同款），
    /// 入账走 ResourceWallet（钻石是跨局货币，不走局内 GrantRunGold）。
    /// </summary>
    IEnumerator CoFlyDiamond(Vector3 from, int diamondAdd)
    {
        const int gemCount = 3;   // 3 颗小钻依次弹出，视觉上比一颗大钻更有「宝箱出货」感
        int per = Mathf.Max(1, diamondAdd / gemCount);
        int remain = diamondAdd;
        for (int i = 0; i < gemCount; i++)
        {
            int add = (i == gemCount - 1) ? remain : per;
            remain -= add;
            if (add <= 0) continue;

            var gem = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            gem.name = "DropDiamond";
            gem.transform.position = from + new Vector3(0f, 0.6f, 0f);
            gem.transform.localScale = Vector3.one * 0.14f;
            var col = gem.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var rend = gem.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? rend.material.shader);
                rend.material.color = new Color(0.45f, 0.8f, 1f, 1f);   // 亮蓝 = 钻石配色（icon_diamond_blue 同调）
            }

            Vector3 start = gem.transform.position;
            Vector3 to = start + new Vector3(Random.Range(-0.4f, 0.4f), 2.2f, 0f);
            float t = 0f;
            float dur = 0.5f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float ease = u * u * (3f - 2f * u);
                Vector3 p = Vector3.Lerp(start, to, ease);
                p.y += Mathf.Sin(u * Mathf.PI) * 0.35f;
                gem.transform.position = p;
                yield return null;
            }
            Destroy(gem);
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, add, save: false, notify: false);
            if (i < gemCount - 1)
                yield return new WaitForSecondsRealtime(0.12f);
        }
        SaveSystem.Instance?.Save();
        UIManager.Instance?.ShowToast($"Boss宝箱 钻石 +{diamondAdd}", true);
    }

    GameObject CreateGroundDrop(Vector3 pos, EquipInstance eq)
    {
        var go = new GameObject("EquipDrop");
        go.transform.position = pos;
        var sr = go.AddComponent<SpriteRenderer>();
        if (eq != null)
        {
            eq.template?.ResolveIcon();
            if (eq.icon == null && eq.template != null)
                eq.icon = eq.template.icon;
            if (eq.icon == null && eq.template != null)
                eq.icon = EquipIcons.Get(eq.template.iconFileName);
            if (eq.icon != null) sr.sprite = eq.icon;
        }
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_VFX;
        go.transform.localScale = Vector3.one * 0.45f;
        return go;
    }

    static IEnumerator WaitAnimOrSeconds(Animator anim, string state, float fallback)
    {
        float t = 0f;
        while (t < fallback)
        {
            t += Time.unscaledDeltaTime;
            if (anim != null)
            {
                var info = anim.GetCurrentAnimatorStateInfo(0);
                if (info.IsName(state) && info.normalizedTime >= 0.98f)
                    yield break;
            }
            yield return null;
        }
    }

    // 【2026-10-16 已删除】PlayPortalOpenVfx：开门时「另播一次世界特效」的旧 workaround。
    // 它是 10-12 误诊（以为门预制体粒子画到视野外）的补丁——Editor.log 体检行实测粒子位置一直是对的，
    // 看不见的真因是粒子 sortingOrder=1 被地图 Canvas 压住（已在 PortalGate.Bind 统一抬层根治）。
    // 旧补丁留着会跟门自带特效叠播两遍（铁律 15：同一语义只留一个出口），随调用点一起删除。

    static Transform FindChildIgnoreCase(Transform root, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (root == null)
        {
            var all = Object.FindObjectsOfType<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, name, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            return null;
        }
        if (string.Equals(root.name, name, System.StringComparison.OrdinalIgnoreCase))
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var f = FindChildIgnoreCase(root.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }
}
