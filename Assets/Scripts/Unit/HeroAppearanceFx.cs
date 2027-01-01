using UnityEngine;

/// <summary>
/// 主角执照外观渲染（2027-01-01）：按 <see cref="LicenceAppearanceSystem"/> 的穿戴/解锁状态，
/// 在战斗场景把「翅膀（宝箱掉落可穿）/ 光环（执照过 A）/ 战马（执照过 S，SPUM 马单位）」挂到主角身上。
/// <para>【2027-01-01 拆分】本文件只做**总控**：公共字段、生命周期（Awake/OnEnable/Refresh）、每帧调度、
/// 共用小工具；分件各管各的文件：</para>
/// <list type="bullet">
/// <item><c>HeroAppearanceFx.Wings.cs</c>　翅膀（左右半片绕翅根扇动 + 外发光叠盘 + 羽根→羽尖流光）</item>
/// <item><c>HeroAppearanceFx.Halo.cs</c>　光环（佛光轮：辉光盘 + 旋转放射光焰 + 法轮 + 辉光叠盘 + 浮动；2027-01-01 改大）</item>
/// <item><c>HeroAppearanceFx.Particles.cs</c>　翅膀飘落星屑/小羽毛</item>
/// <item><c>HeroAppearanceFx.Mount.cs</c>　战马骑乘（SPUM HorseRoot 骨架 + SPUMHorseController + Horse1 分件）</item>
/// </list>
/// <para>层级：外观节点挂在 Hero 根下，随朝向翻转（ApplyFacing 的 ±scale.x 天然生效）；
/// 排序走项目单位口径（GameConfig.ApplyUnitSorting 的 SortingGroup 管 Y 排序、组内按各件 sortingOrder）。</para>
/// </summary>
public partial class HeroAppearanceFx : MonoBehaviour
{
    static HeroAppearanceFx _instance;

    float _phase;          // 公共相位（翅膀/光环呼吸、光环浮动用）
    Vector2 _riderOffset;  // 骑乘时主角视觉根相对原点的位移（Hero 本地）——翅膀/光环/粒子跟着骑手走；未骑乘为 0

    void Awake()
    {
        _instance = this;
        Refresh();
    }

    void OnEnable() => Refresh();

    void OnDisable() => HideWingWorld();

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
        DestroyWingWorld();
    }

    /// <summary>外观变化后重刷（穿戴/解锁时调用；战斗内当前局通常不变，留接口）。</summary>
    public static void RefreshAll() => _instance?.Refresh();

    /// <summary>按当前存档状态刷新三类外观件（翅膀 / 光环 / 战马）。</summary>
    void Refresh()
    {
        RefreshWings();
        RefreshHalo();
        RefreshMount();
        ApplyRiderOffsets();
    }

    void Update()
    {
        _phase += Time.deltaTime;
        UpdateWings(Time.deltaTime);
        UpdateWingParticles(Time.deltaTime);
        UpdateHalo(Time.deltaTime);
        UpdateMountRetry(Time.deltaTime);
        ApplyRiderOffsets();
    }

    // 骑手跟马：Animator 在 Update 阶段驱动骨架 → 挂点位置要等 LateUpdate 才拿到本帧结果
    void LateUpdate()
    {
        UpdateMountFollow();
        SyncWingWorldTransform();   // 翅膀在场景世界根，不随主角层级自动跟
    }

    /// <summary>翅膀/光环跟着骑手位移（未骑乘时 <c>_riderOffset=0</c>，等于原地基准位）。</summary>
    void ApplyRiderOffsets()
    {
        ApplyWingRiderOffset();
        ApplyHaloRiderOffset();
    }

    // ── 共用小工具（分件文件都用）──

    SpriteRenderer AddRenderer(GameObject parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent.transform, false);
        var sr = child.AddComponent<SpriteRenderer>();
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = ResolveRelOrder();
        return sr;
    }

    /// <summary>相对 order：宿主（主角根）有 SortingGroup → 组内 0（影子同档、身体之下）；无组 → 主角子渲染器最低 order - 1。</summary>
    int ResolveRelOrder()
    {
        var sg = GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (sg != null) return 0;
        int lowest = int.MaxValue;
        var srs = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
            lowest = Mathf.Min(lowest, srs[i].sortingOrder);
        return lowest == int.MaxValue ? 0 : lowest - 1;
    }

    static void SetGlow(SpriteRenderer sr, float alpha)
    {
        if (sr == null) return;
        var c = sr.color;
        c.a = alpha;
        sr.color = c;
    }
}
