using UnityEngine;

/// <summary>
/// 主角外观 · 翅膀分件（2027-01-01）：三款翅膀的挂载、外发光叠盘、左右半片绕翅根扇动、羽根→羽尖流光。
/// <para>款式/贴图真源 <see cref="LicenceAppearanceSystem.Wings"/>；流光 shader 见 <c>Resources/Shaders/SpriteWingSweep</c>。</para>
/// <para>外发光：复用 EquipGroundDropFx 的「外形染色叠盘」结论 —— 单层乘倍率抬不动亮度，
/// 用两层染色副本叠加（近层 0.22α、远层 0.10α），颜色按款式（羽翼金 / 圣白 / 焰橙），随呼吸脉冲。</para>
/// <para>扇动：贴图沿中缝切左右半片、各绕翅根（贴背内缘点）镜像旋转，三正弦（主摆 5.5° + 滞后跟随 2.5° + 微颤 1.0°，ω=2.1）。</para>
/// </summary>
public partial class HeroAppearanceFx
{
    [Header("翅膀尺寸/落点（默认按主角约 1.3 世界单位身高估；美术可在编辑器直接调）")]
    public Vector2 wingsLocalPos = new Vector2(0f, 0.68f);
    public float wingsScale = 0.62f;
    [Header("走路颠簸（主角走动时翅膀跟着一上一下；2027-01-02 主人加）")]
    public float wingWalkBobAmp = 0.05f;          // 上下振幅（主角本地世界单位）
    public float wingWalkBobHz = 2.4f;            // 步频（次/秒）
    public float wingWalkSpeedThreshold = 0.15f;  // 判定在移动的速度阈值（世界单位/秒）

    class WingHalf
    {
        public Transform node;                        // 翅根枢轴（origin = 翅根点），绕它旋转
        public SpriteRenderer glow2, glow1, baseSr, sweep;
    }

    class WingRig
    {
        public Transform root;
        public WingHalf left, right;
        public int appliedTag = int.MinValue;
    }

    // 流光节奏：1.62s 循环 / 1.0s 扫完（原 2.1/1.3 提速 30%），sin 淡入淡出
    const float SweepCycleSec = 1.62f;
    const float SweepDurSec = 1.0f;
    // 扇动：三正弦 = 主摆 5.5° + 滞后跟随 2.5°(相位 -1.0) + 高频微颤 1.0°(2ω, 相位 -0.6)
    const float FlapSpeed = 2.1f;
    const float FlapMain = 5.5f, FlapLag = 2.5f, FlapLagPhase = 1.0f, FlapJit = 1.0f, FlapJitPhase = 0.6f;
    // 翅根（贴背内缘点）在 256 贴图里的归一化高度（从底向上），按三款 alpha 内缘实测：
    // wing_0 内缘中心 y=109（图顶向下）→ 0.574；wing_1 y=170 → 0.336；wing_2 y=160 → 0.375
    static readonly float[] WingRootNormY = { 0.574f, 0.336f, 0.375f };
    // 组内排序（相对主角 SortingGroup 内其它部件）：主角 wanjia 预制体部件最低 -100 → 翅膀取更低，
    // 永远画在主角身体后面；同组共享主角 Y 排序，前后遮挡与主角本体一致。
    const int WingOrderGlow2 = -123;
    const int WingOrderGlow1 = -122;
    const int WingOrderBase = -121;
    const int WingOrderSweep = -120;

    WingRig _wings;
    Material _sweepMatL, _sweepMatR;   // 左右半各一份（_TipMode 1/2 → d=1-u / u）
    float _sweepClock;
    float _wingFlapAngle;              // 当前扇动角（度；左半 + / 右半 -），粒子出生点换算用
    float _wingPxToLocal = 0.01f;      // 翅膀贴图 1px → 翅根本地单位
    float _wingBoundsH = 2.56f;        // 翅膀整图 Sprite 高（本地单位）
    // 走路颠簸：测主角每帧位移得速度（手动改坐标/刚体/换道都算），走起来 blend→1、停下缓回 0
    float _wingWalkPhase, _wingWalkBlend, _wingWalkBobY;
    Vector3 _wingLastHeroPos;
    bool _wingLastHeroPosValid;

    /// <summary>按当前穿戴翅膀刷新（未穿 / 无存档 → 隐藏）。</summary>
    void RefreshWings()
    {
        int wing = LicenceAppearanceSystem.EquippedWingIdx;
        if (wing >= 0 && wing < LicenceAppearanceSystem.Wings.Length) EnsureWings(wing);
        else HideWings();
    }

    /// <summary>
    /// 翅膀：贴图按中缝切成左右半片 Sprite，每半 pivot 落在翅根（内缘点）、挂在同一位置的两个枢轴节点上 ——
    /// 两半拼回原图；扇动时各自绕翅根镜像旋转，不再整图 Y 轴拉伸。
    /// </summary>
    void EnsureWings(int wing)
    {
        var def = LicenceAppearanceSystem.Wings[wing];
        if (_wings == null) _wings = new WingRig();

        if (_wings.root == null)
        {
            // 【2027-01-02 二改】主人报「翅膀跑到玩家前面了」：上一版挂场景世界根 + 独立 SortingGroup(250)
            // 虽不再被别的单位挡住，却连主角本体也压过去了。现在挂回主角 ApplyUnitSorting 管辖的
            // SortingGroup 下（wanjia 的 UnitRoot），组内 order 取在全部身体部件之下 → 随主角 Y 排序、
            // 且恒在主角背后（旧版挂 Hero 根外、order=最低-1 掉出组外被全场遮挡的根因一并消除）。
            _wings.root = new GameObject("Appearance_Wings").transform;
            _wings.root.SetParent(ResolveSortingGroupHost(), false);
            EnsureSweepMats();
            _wings.left = BuildWingHalf(_wings.root, "Wings_L", true);
            _wings.right = BuildWingHalf(_wings.root, "Wings_R", false);
        }
        if (!_wings.root.gameObject.activeSelf) _wings.root.gameObject.SetActive(true);

        if (wing != _wings.appliedTag)
        {
            var sp = Resources.Load<Sprite>(def.spritePath);
            if (sp == null)
            {
                Debug.LogError("[HeroAppearanceFx] 外观贴图缺失 Resources/" + def.spritePath + "（不兜底）");
                _wings.root.gameObject.SetActive(false);
                return;
            }
            float ry = WingRootNormY[Mathf.Clamp(wing, 0, WingRootNormY.Length - 1)];
            BindHalfSprite(_wings.left, sp, true, ry);
            BindHalfSprite(_wings.right, sp, false, ry);
            _wingPxToLocal = sp.bounds.size.x / 256f;
            _wingBoundsH = sp.bounds.size.y;
            // 两半 pivot 都在翅根 → 枢轴节点放在「翅根相对整图中心的偏移」处即可拼回原图
            var off = new Vector3(0f, (ry - 0.5f) * sp.bounds.size.y, 0f);
            _wings.left.node.localPosition = off;
            _wings.right.node.localPosition = off;
            _wings.appliedTag = wing;
            // 流光色跟款式走（shader 默认暖金会把蓝白翅染黄）
            if (_sweepMatL != null) _sweepMatL.SetColor("_Color", def.glowColor);
            if (_sweepMatR != null) _sweepMatR.SetColor("_Color", def.glowColor);
        }

        SyncWingWorldTransform();
        ApplyWingColors(_wings.left, def.glowColor);
        ApplyWingColors(_wings.right, def.glowColor);
    }

    /// <summary>翅膀挂载宿主：主角层级里的 SortingGroup（ApplyUnitSorting 维护的 Y 排序组，wanjia 在 UnitRoot）；
    /// 没有则退回 Hero 根。</summary>
    Transform ResolveSortingGroupHost()
    {
        var sg = GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (sg == null) sg = GetComponentInChildren<UnityEngine.Rendering.SortingGroup>(true);
        return sg != null ? sg.transform : transform;
    }

    /// <summary>翅膀世界位姿跟主角：位置/旋转随主角，缩放含朝向镜像（主角根 scale.x ±1）。</summary>
    void SyncWingWorldTransform()
    {
        if (_wings?.root == null || !_wings.root.gameObject.activeSelf) return;
        var local = new Vector3(wingsLocalPos.x + _riderOffset.x, wingsLocalPos.y + _riderOffset.y + _wingWalkBobY, 0f);
        _wings.root.position = transform.TransformPoint(local);
        _wings.root.rotation = transform.rotation;
        Vector3 ls = transform.lossyScale;
        _wings.root.localScale = new Vector3(ls.x * wingsScale, ls.y * wingsScale, wingsScale);
    }

    /// <summary>主角 SetActive(false)（死亡/回收）→ 手动收起（挂回主角组后随层级也会自动收，双保险）。</summary>
    void HideWingWorld()
    {
        if (_wings?.root != null && _wings.root.gameObject.activeSelf)
            _wings.root.gameObject.SetActive(false);
    }

    void DestroyWingWorld()
    {
        if (_wings?.root != null) Destroy(_wings.root.gameObject);
        _wings = null;
    }

    void HideWings()
    {
        if (_wings?.root != null && _wings.root.gameObject.activeSelf)
            _wings.root.gameObject.SetActive(false);
    }

    void ApplyWingColors(WingHalf half, Color glowColor)
    {
        if (half == null) return;
        half.glow1.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0.22f);
        half.glow2.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0.10f);
        half.baseSr.color = Color.white;
        if (half.sweep != null) half.sweep.color = new Color(glowColor.r, glowColor.g, glowColor.b, 1f);
    }

    WingHalf BuildWingHalf(Transform root, string name, bool left)
    {
        var half = new WingHalf();
        half.node = new GameObject(name).transform;
        half.node.SetParent(root, false);
        half.glow2 = AddRenderer(half.node.gameObject, name + "_Glow2");
        half.glow2.sortingOrder = WingOrderGlow2;
        half.glow1 = AddRenderer(half.node.gameObject, name + "_Glow1");
        half.glow1.sortingOrder = WingOrderGlow1;
        half.baseSr = AddRenderer(half.node.gameObject, name + "_Base");
        half.baseSr.sortingOrder = WingOrderBase;
        var mat = left ? _sweepMatL : _sweepMatR;
        if (mat != null)
        {
            var child = new GameObject(name + "_Sweep");
            child.transform.SetParent(half.node, false);
            var sr = child.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = WingOrderSweep;
            sr.sharedMaterial = mat;
            half.sweep = sr;
        }
        return half;
    }

    void BindHalfSprite(WingHalf half, Sprite full, bool left, float rootNormY)
    {
        var hs = MakeHalfSprite(full, left, rootNormY);
        half.baseSr.sprite = hs;
        half.glow1.sprite = hs;
        half.glow2.sprite = hs;
        if (half.sweep != null) half.sweep.sprite = hs;
    }

    /// <summary>把整图 Sprite 沿中缝切成左 / 右半片，pivot 落在翅根（左半 pivot.x=1、右半 pivot.x=0）。</summary>
    static Sprite MakeHalfSprite(Sprite src, bool left, float rootNormY)
    {
        Rect r = src.textureRect;
        float hw = Mathf.Floor(r.width * 0.5f);
        var rect = left ? new Rect(r.x, r.y, hw, r.height) : new Rect(r.x + hw, r.y, hw, r.height);
        var pivot = new Vector2(left ? 1f : 0f, rootNormY);
        return Sprite.Create(src.texture, rect, pivot, src.pixelsPerUnit, 0, SpriteMeshType.FullRect);
    }

    /// <summary>
    /// 流光层材质：底图之上加色混合（Shaders/SpriteWingSweep）。左右半各一份，
    /// _TipMode 1/2 让 shader 的 d（0＝翅根 → 1＝羽尖）在各自半片里成立。缺 shader 只报错、不启流光。
    /// </summary>
    void EnsureSweepMats()
    {
        if (_sweepMatL != null) return;
        var sh = Resources.Load<Shader>("Shaders/SpriteWingSweep");
        if (sh == null)
        {
            Debug.LogError("[HeroAppearanceFx] 缺少 Resources/Shaders/SpriteWingSweep.shader，翅膀流光不启用");
            return;
        }
        _sweepMatL = new Material(sh) { name = "HeroAppearanceWingSweep_L" };
        _sweepMatL.SetFloat("_TipMode", 1f);
        _sweepMatR = new Material(sh) { name = "HeroAppearanceWingSweep_R" };
        _sweepMatR.SetFloat("_TipMode", 2f);
    }

    /// <summary>每帧：左右半绕翅根镜像扇动 + 外发光呼吸 + 流光驱动。</summary>
    void UpdateWings(float dt)
    {
        if (_wings?.root == null || !_wings.root.gameObject.activeSelf)
        {
            _wingLastHeroPosValid = false;
            _wingWalkBlend = 0f;
            _wingWalkBobY = 0f;
            return;
        }
        UpdateWingWalkBob(dt);
        _sweepClock += dt;

        float w = _phase * FlapSpeed;
        float ang = FlapMain * Mathf.Sin(w)
                  + FlapLag * Mathf.Sin(w - FlapLagPhase)
                  + FlapJit * Mathf.Sin(2f * w - FlapJitPhase);
        _wingFlapAngle = ang;
        if (_wings.left != null) _wings.left.node.localRotation = Quaternion.Euler(0f, 0f, ang);
        if (_wings.right != null) _wings.right.node.localRotation = Quaternion.Euler(0f, 0f, -ang);

        float glow = 0.5f + 0.5f * Mathf.Sin(_phase * 2.5f);
        if (_wings.left != null)
        {
            SetGlow(_wings.left.glow1, 0.14f + 0.12f * glow);
            SetGlow(_wings.left.glow2, 0.06f + 0.06f * glow);
        }
        if (_wings.right != null)
        {
            SetGlow(_wings.right.glow1, 0.14f + 0.12f * glow);
            SetGlow(_wings.right.glow2, 0.06f + 0.06f * glow);
        }
        UpdateSweep();
    }

    /// <summary>走路颠簸：主角在动 → 翅膀按步频上下 sin 摆动（0.12s 缓入缓出，停下不硬切）。</summary>
    void UpdateWingWalkBob(float dt)
    {
        Vector3 p = transform.position;
        float speed = 0f;
        if (_wingLastHeroPosValid && dt > 0.0001f) speed = (p - _wingLastHeroPos).magnitude / dt;
        _wingLastHeroPos = p;
        _wingLastHeroPosValid = true;

        bool walking = speed > wingWalkSpeedThreshold;
        _wingWalkBlend = Mathf.MoveTowards(_wingWalkBlend, walking ? 1f : 0f, dt / 0.12f);
        if (_wingWalkBlend > 0f) _wingWalkPhase += dt * wingWalkBobHz;
        _wingWalkBobY = Mathf.Sin(_wingWalkPhase * Mathf.PI * 2f) * wingWalkBobAmp * _wingWalkBlend;
    }

    /// <summary>按预览页曲线驱动流光：1.62s 循环、1.0s 内 _SweepPos 0→1（翅根→羽尖），亮度 sin 淡入淡出。</summary>
    void UpdateSweep()
    {
        if (_sweepMatL == null) return;
        float pos = 1.2f, width = 0.34f, glow = 0f;
        float t = _sweepClock % SweepCycleSec;
        if (t < SweepDurSec)
        {
            float k = t / SweepDurSec;
            float s = Mathf.Sin(k * Mathf.PI);
            pos = k;
            width = 0.30f + 0.20f * s;   // 预览页：16+10·sin% 带幅 → 中段最宽
            glow = 1.15f * s;
        }
        _sweepMatL.SetFloat("_SweepPos", pos);
        _sweepMatL.SetFloat("_SweepWidth", width);
        _sweepMatL.SetFloat("_Glow", glow);
        _sweepMatR.SetFloat("_SweepPos", pos);
        _sweepMatR.SetFloat("_SweepWidth", width);
        _sweepMatR.SetFloat("_Glow", glow);
    }

    /// <summary>骑乘/移动后同步翅膀世界根（LateUpdate 每帧调；世界根不随主角层级自动跟）。</summary>
    void ApplyWingRiderOffset()
    {
        SyncWingWorldTransform();
    }
}
