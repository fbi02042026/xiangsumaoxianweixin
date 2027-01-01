using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <see cref="EquipGroundDropFx"/> 的对象池与固定骨架分片（2026-12-12 主人「改成对象池 保持效果
/// 最好以后不要出问题 能一次做好就不要留隐患」）。
///
/// <b>为什么要池：</b>原来每次掉落都 <c>new GameObject</c> + 四十来个子节点 / SpriteRenderer，
/// 实时抽中那一刻（玩家正盯着屏幕看演出）同步创建，真机上就是一次尖峰。
///
/// <b>做法（一次建满、永不销毁）：</b>
/// 第一次创建实例时把<b>所有可能用到的节点</b>一次建齐 —— 1 个外层弥散雾 + <see cref="HALO_SAMPLES"/> 份
/// 跟随外形的副本 + 1 份圆形备选 + 框 + 图标 + 光柱 / 光环 / 两份爆闪副本 + 名字的 5 个 TextMesh。
/// 之后每场掉落只改 sprite / 颜色 / 文本 / 开关，一个 GameObject 都不 new。
/// 白 / 绿品质用不到地面光时，那组节点只是 <c>SetActive(false)</c>（不渲染、零开销），不销毁也不重建。
///
/// <b>池化四个必守点（这里都写死了，改的时候别破）：</b>
/// ① 归还前 <see cref="MonoBehaviour.StopAllCoroutines"/>：<see cref="CoFlipbook"/> 是 <c>while(true)</c>，
///    不掐断的话下次复用会有两个协程同时推帧号，动画直接乱跳。
/// ② <see cref="Recycle"/> 逐条复位倍率 / 帧号 / 名字状态 / 名单，绝不指望下一场覆盖干净。
/// ③ 每场 <c>Apply</c> 都 <c>_entries.Clear()</c> 重填，不存在上一场残留的亮度条目。
/// ④ 池根被换场景销毁时，<see cref="Rent"/> 遇到 null 直接跳过，不炸也不复用已销毁实例。
/// </summary>
public partial class EquipGroundDropFx
{
    // ── 池 ──
    /// <summary>
    /// 池上限：超出的直接销毁。正常一局同屏最多十几件（一波清场：多件装备 + 金币/道具同帧落地，
    /// 2027-01-01 起同波掉落一起出现），留到 24 个避免同屏掉落超过上限时反复销毁重建。
    /// </summary>
    const int POOL_MAX = 24;
    /// <summary>开战预热数量：覆盖「一波怪同时掉多件装备 + 道具」的同屏峰值。</summary>
    const int PREWARM_COUNT = 6;

    static readonly List<EquipGroundDropFx> _alive = new List<EquipGroundDropFx>();
    static readonly Stack<EquipGroundDropFx> _pool = new Stack<EquipGroundDropFx>();
    static Transform _poolRoot;

    /// <summary>
    /// 场上还没演完的掉落演出数量（装备 + 道具）。
    /// 【2027-01-02 主人拍板「都掉完了按照以前的规则替换或者出战斗结果」】通关链靠它等道具掉落演出收尾。
    /// </summary>
    public static int AliveCount => _alive.Count;

    // ── 骨架节点（一次建满，之后只换内容；字段引用恒定，不做 Find）──
    /// <summary>参与挤压 / 摆动 / 吸入缩放的节点（框 + 图标 + 外圈柔光）；光柱与光池固定在地面不跟着抖。</summary>
    Transform _itemRoot;
    /// <summary>地面那套光的父节点（光柱 / 光池 / 爆闪副本）；收光时整组关掉（不销毁）。</summary>
    Transform _lightRoot;

    /// <summary>外层圆形弥散雾（大而淡，照亮周围）。</summary>
    SpriteRenderer _haloFar;
    /// <summary>跟随装备外形的 <see cref="HALO_SAMPLES"/> 份图标副本（螺旋偏移在骨架里一次算好）。</summary>
    SpriteRenderer[] _haloShape;
    /// <summary>圆形方案的单份柔光（<see cref="HALO_ROUND"/> 用，默认关着）。</summary>
    SpriteRenderer _haloRound;
    SpriteRenderer _frame;
    SpriteRenderer _icon;

    SpriteRenderer _beam;
    SpriteRenderer _ring;
    /// <summary>落地爆闪副本（光柱 / 光环各一份，平时 alpha 为 0）。</summary>
    SpriteRenderer _beamFlash;
    SpriteRenderer _ringFlash;
    Vector3 _beamTargetScale;
    Vector3 _ringTargetScale;

    /// <summary>
    /// 落地贴地阴影（2026-12-15 主人「掉落的道具落地的时候加个阴影」）。
    /// <b>挂在根节点而不是 _lightRoot</b>：白 / 绿品质没有品质光、整组光节点是关的，但阴影要有。
    /// 常驻节点一次建满，每场只换 sprite / 缩放 / alpha 倍率。
    /// </summary>
    SpriteRenderer _shadow;

    /// <summary>
    /// 贴地阴影贴图（2026-12-23 主人「掉落的装备被包裹了一个不透明的圈」）：
    /// 原来复用 <c>SPUM/Shadow</c>，但那张图是<b>硬边满 alpha 实心圆</b>（圆内 alpha 全 255、圆外直接 0），
    /// 染黑 0.38 后就是一块边缘生硬的不透明暗椭圆，看起来像把装备包了一圈。
    /// 改用与外发光同一张径向柔光贴图（glow，中心亮、向外高斯衰减），染黑即软边投影。
    /// 缺图由 <see cref="ResolveGlowSprite"/> 报错并返回 null（不兜底造图）。
    /// </summary>
    static Sprite ResolveDropShadowSprite() => ResolveGlowSprite();

    Sprite[] _beamFrames;
    Sprite[] _ringFrames;
    int _frameIndex;
    float _frameTimer;

    // 加色混合材质用 EquipGroundDropFx.Textures.cs 里的静态 _additiveMat（全场共用一个实例，可合批）。
    // 这里不要再声明一份 —— 骨架里那次 ResolveAdditiveMaterial() 就是给它赋值。

    /// <summary>池节点统一挂这里，Hierarchy 里只有一个灰掉的组，不会满场景散落。</summary>
    static Transform PoolRoot
    {
        get
        {
            if (_poolRoot == null)
            {
                var go = new GameObject("[EquipGroundDropFxPool]");
                _poolRoot = go.transform;
            }
            return _poolRoot;
        }
    }

    /// <summary>
    /// 开战预热：把池里补到 <see cref="PREWARM_COUNT"/> 个。在 <c>BattleManager.StartNewRun</c> 里跟着
    /// <see cref="CleanupAll"/> 一起调 —— 那时有加载遮挡，比在抽奖那一帧建节点安全得多。
    /// 有界循环（<paramref name="guard"/>）防「Stash 因池满而销毁 → 数量永远补不满」时死循环。
    /// </summary>
    public static void Prewarm()
    {
        for (int guard = 0; guard < PREWARM_COUNT + 2 && _pool.Count < PREWARM_COUNT; guard++)
        {
            var fx = Rent();
            if (fx == null) break;
            fx.Recycle();
        }
    }

    /// <summary>取一个实例（池里有就复用，没有就新建并建满骨架）。池里的已销毁引用会被顺手弹掉。</summary>
    static EquipGroundDropFx Rent()
    {
        while (_pool.Count > 0)
        {
            var p = _pool.Pop();
            if (p == null) continue;                 // 换场景被连带销毁的，丢掉
            p.transform.SetParent(null, false);      // 演出期间回场景根，与原行为一致
            p.gameObject.SetActive(true);
            return p;
        }

        var go = new GameObject("EquipGroundDropFx");
        var fx = go.AddComponent<EquipGroundDropFx>();
        fx.EnsureSkeleton();
        return fx;
    }

    /// <summary>
    /// 归还池（演完 / 换关 / 死亡收尾都走这里）。
    /// <b>顺序不能变</b>：先停协程 → 再复位状态 → 再挂池根 → 最后 SetActive(false)。
    /// 池满则直接销毁（<see cref="OnDestroy"/> 会把自己从存活名单里摘掉）。
    /// </summary>
    void Recycle()
    {
        StopAllCoroutines();

        _entries.Clear();
        _globalAlpha = 1f;
        _lightMul = 1f;
        _groundMul = 1f;
        _beamPoolMul = 1f;
        _flashMul = 0f;
        _haloMul = 0f;          // 外发光回落成「还没出场」，否则下次复用会在下落阶段就亮着
        _shadowMul = 0f;        // 阴影同理：下次复用下落阶段不能先在地上留一块黑
        _frameIndex = 0;
        _frameTimer = 0f;
        _nameAlphaMul = 0f;
        _hasGroundLight = false;
        _hasName = false;
        _burstFromMonster = false;
        _burstCenter = Vector3.zero;
        _burstFootY = 0f;
        _burstDir = 0f;
        _itemScale = 1f;

        // 【2026-12-13】挂起 / 外部终点状态也一律复位：否则下次复用会「一落地就被上次的放行标志直接飞走」
        Rested = false;
        Settled = false;
        _gateBeforeAbsorb = false;
        _absorbReleased = false;
        _dismissed = false;
        _absorbTargetOverride = null;

        if (_itemRoot != null)
        {
            _itemRoot.localPosition = Vector3.zero;
            _itemRoot.localScale = Vector3.one;
        }
        if (_lightRoot != null) _lightRoot.gameObject.SetActive(false);
        if (_shadow != null) _shadow.gameObject.SetActive(false);
        if (_nameRoot != null) _nameRoot.gameObject.SetActive(false);

        _alive.Remove(this);

        if (_pool.Count >= POOL_MAX)
        {
            Destroy(gameObject);
            return;
        }

        _pool.Push(this);
        transform.SetParent(PoolRoot, false);
        gameObject.SetActive(false);
    }

    /// <summary>换关 / 开新局 / 收尾时把还在演的掉落物全部归还池（不清池：下一关直接复用）。</summary>
    public static void CleanupAll()
    {
        // 倒序：Recycle 里会 _alive.Remove(this)，倒序删除不影响尚未处理的低位索引
        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            var fx = _alive[i];
            if (fx != null) fx.Recycle();
        }
        _alive.Clear();
    }

    void OnDestroy()
    {
        _alive.Remove(this);
    }

    // ============================================================
    // 骨架：一次性建满（之后每场只换 sprite / 颜色 / 文本 / 开关）
    // ============================================================

    void EnsureSkeleton()
    {
        if (_itemRoot != null) return;   // 幂等：池返回的实例已经有骨架

        _additiveMat = ResolveAdditiveMaterial();
        if (_additiveMat == null)
            Debug.LogError("[EquipGroundDrop] 缺少 Resources/Shaders/SpriteAdditive.shader，"
                         + "品质光与外形光会退化成半透明灰层");

        // 两组节点：
        //   Item  —— 框 / 图标 / 贴身光晕，参与下落拉伸、落地挤压、吸入缩小；
        //   Light —— 天降光柱 / 地面光池 / 爆闪副本，钉在地面不动，不跟着挤压和缩小。
        var itemGo = new GameObject("Item");
        itemGo.transform.SetParent(transform, false);
        _itemRoot = itemGo.transform;

        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(transform, false);
        _lightRoot = lightGo.transform;

        // ① 外发光：外层弥散雾 + 跟随外形的 32 份 + 圆形备选 1 份。
        //    螺旋偏移是常量，骨架里一次算好；每场只需换 sprite（装备图不同）与缩放。
        _haloFar = NewNode(_itemRoot, "HaloFar", ORDER_HALO_FAR, _additiveMat);

        EnsureHaloSamples();
        _haloShape = new SpriteRenderer[HALO_SAMPLES];
        for (int i = 0; i < HALO_SAMPLES; i++)
        {
            var sr = NewNode(_itemRoot, "Halo" + i, ORDER_HALO, _additiveMat);
            var d = _haloSampleDir[i];
            sr.transform.localPosition = new Vector3(d.x * HALO_SHAPE_SPREAD, d.y * HALO_SHAPE_SPREAD, 0f);
            _haloShape[i] = sr;
        }

        _haloRound = NewNode(_itemRoot, "HaloRound", ORDER_HALO, _additiveMat);

        // ② 框与图标：世界空间装备一律 Sprites/Default（不描边、不挂特效材质）
        _frame = NewNode(_itemRoot, "Frame", ORDER_FRAME, null);
        _icon = NewNode(_itemRoot, "Icon", ORDER_ICON, null);

        // ③ 地面那套光（含落地爆闪的两份副本）
        _ring = NewNode(_lightRoot, "Ring", ORDER_RING, _additiveMat);
        _beam = NewNode(_lightRoot, "Beam", ORDER_BEAM, _additiveMat);
        _ringFlash = NewNode(_lightRoot, "RingFlash", ORDER_FLASH, _additiveMat);
        _beamFlash = NewNode(_lightRoot, "BeamFlash", ORDER_FLASH, _additiveMat);
        _lightRoot.gameObject.SetActive(false);

        // ④ 贴地阴影：与地面光分开挂（白/绿无品质光也要有阴影），排序压在所有特效之下
        _shadow = NewNode(transform, "Shadow", ORDER_SHADOW, null);

        // ⑤ 名字（4 描边 + 1 实心）
        EnsureNameSkeleton();
    }

    /// <summary>
    /// 建一个常驻渲染器节点，默认关着（每场由 <see cref="Config"/> 按需要开）。
    /// <b>材质与排序在这里一次定死</b>：节点角色不变，所以复用期间不需要再换材质
    /// （少一处每场都要记得设的东西 = 少一处会忘的隐患）。
    /// </summary>
    SpriteRenderer NewNode(Transform parent, string nodeName, int order, Material overrideMat)
    {
        var go = new GameObject(nodeName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = order;
        EquipRarityMaterials.Apply(sr);          // 默认 Sprites/Default
        if (overrideMat != null) sr.sharedMaterial = overrideMat;

        go.SetActive(false);
        return sr;
    }
}
