using UnityEngine;

/// <summary>
/// 主角外观 · 光环分件（执照过 A 自动解锁，<see cref="LicenceAppearanceSystem.HaloUnlocked"/>）。
/// <para>【2027-01-01 佛光轮】主人：光环大点、闪着辉光、像如来后面那种；光束要「一道一道地转起来」。
/// 层次（从后往前）：辉光盘 <c>halo_glow</c>（呼吸）→ 14 道放射光束（单图 <c>halo_ray</c> 各自旋转/长短不一，
/// 整组慢转 + 追光一道一道亮起）→ 法轮外/内辉光叠盘 → 法轮本体 <c>halo_1</c>。</para>
/// <para>光束不再用 32 道等距对称的整图（转起来看不出在动）：14 根独立 SpriteRenderer，
/// 角度均分但长度/亮度各不相同（无旋转对称），追光波沿圆周扫过 → 肉眼可见「一道一道」地转。</para>
/// <para>【2027-01-01 主人纠正：要的是辉光，不是加粗加大】光束本体 scale 回原值（长 0.97 / 宽 0.85）；
/// 每道光束挂「辉光」+「远晕」两层加色子层（同 sprite、<c>Shaders/SpriteAdditive</c>、暖金，随追光同步亮灭）
/// → 光束外圈泛光、探出法轮环沿，本体尺寸不变。</para>
/// <para>【2027-01-01 主人：太显眼了，淡化一些，就以前能细的一道一道的加上辉光试试】贴图 <c>halo_ray.png</c>
/// 回 32×128 细尖束（旧版形）并整体压淡（峰值 alpha 0.72）；光束亮度系数下调（0.12+0.40·bump），
/// 辉光/远晕两层系数回到 2.4/4.0、亮度系数同步压低 → 细、淡、带泛光。</para>
/// </summary>
public partial class HeroAppearanceFx
{
    [Header("光环尺寸/落点（美术可在编辑器直接调）")]
    public Vector2 haloLocalPos = new Vector2(0f, 1.02f);
    public float haloScale = 0.72f;     // 原 0.46（小环）→ 0.72 佛光轮整幅 1.84 世界宽
    public float haloRaySpin = 14f;     // 光束整组慢转 °/s
    public float haloRayChase = 0.55f;  // 追光沿圆周绕一圈的频率（Hz，≈1.8s 一圈）

    const int HaloRayCount = 14;
    const float HaloRayRamp = 0.6f;     // 起步阶梯加速（s）
    const float HaloRayBaseLen = 0.97f; // 光束本体基准长度（回原值；加长是上一轮误读，主人要的是辉光）
    const float HaloRayBaseWid = 0.85f; // 光束本体基准宽度（回原值）
    const float HaloRayGlowWid = 2.40f; // 辉光层相对本体的放大（宽，按细尖束定；贴图回细束后放大回 2.4）
    const float HaloRayGlowLen = 1.30f; // 辉光层相对本体的放大（长）——淡金辉光略微溢出法轮环外
    const float HaloRayHazeWid = 4.00f; // 远晕层（更宽更淡的泛光，把边缘化柔）
    const float HaloRayHazeLen = 1.50f;
    // 14 道光束长度系数：全部不同（打散旋转对称，转起来/追光才看得出来一道道）
    static readonly float[] HaloRayLen = { 1.00f, 0.80f, 0.92f, 0.74f, 0.97f, 0.84f, 0.90f, 0.76f, 0.95f, 0.82f, 0.99f, 0.78f, 0.88f, 0.86f };

    class Part
    {
        public Transform node;
        public SpriteRenderer glow, glow2, glow1, baseSr;   // 辉光盘 / 远辉光 / 近辉光 / 法轮
        public Transform raysRoot;                          // 光束组（整组慢转）
        public SpriteRenderer[] rays;
        public SpriteRenderer[] rayGlows;                   // 每道光束的加色辉光子层（null＝缺 shader 不启用）
        public SpriteRenderer[] rayHazes;                   // 每道光束的远晕子层（更宽更淡，把尖角化柔）
        public float rayAngle;
    }

    static Material _haloAddMat;
    static bool _haloAddWarned;

    Part _halo;

    /// <summary>光束辉光层的共享加色材质（全场一份，缺 shader 只报一次错、不兜底）。</summary>
    static Material ResolveHaloAddMat()
    {
        if (_haloAddMat != null) return _haloAddMat;
        var sh = Resources.Load<Shader>("Shaders/SpriteAdditive");
        if (sh == null)
        {
            if (!_haloAddWarned)
            {
                _haloAddWarned = true;
                Debug.LogError("[HeroAppearanceFx] 缺少 Resources/Shaders/SpriteAdditive.shader，光环光束辉光不启用");
            }
            return null;
        }
        _haloAddMat = new Material(sh) { name = "HeroAppearanceHaloRayGlow" };
        return _haloAddMat;
    }

    /// <summary>按执照档位刷新光环（未解锁 → 隐藏）。</summary>
    void RefreshHalo()
    {
        if (LicenceAppearanceSystem.HaloUnlocked) _halo = EnsureHalo(_halo);
        else HidePart(_halo);
    }

    /// <summary>补建/更新佛光轮（只建一次，之后只切显隐/同步落点缩放）。</summary>
    Part EnsureHalo(Part part)
    {
        if (part == null) part = new Part();
        if (part.node == null)
        {
            part.node = new GameObject("Appearance_Halo").transform;
            part.node.SetParent(transform, false);
            // 挂载顺序 = 渲染顺序（同 order 按兄弟序）：辉光盘 → 光束组 → 远辉光 → 近辉光 → 法轮
            part.glow = AddRenderer(part.node.gameObject, "Appearance_Halo_Glow");
            part.raysRoot = new GameObject("Appearance_Halo_Rays").transform;
            part.raysRoot.SetParent(part.node, false);
            part.glow2 = AddRenderer(part.node.gameObject, "Appearance_Halo_Glow2");
            part.glow1 = AddRenderer(part.node.gameObject, "Appearance_Halo_Glow1");
            part.baseSr = AddRenderer(part.node.gameObject, "Appearance_Halo_Base");

            var ring = Resources.Load<Sprite>(LicenceAppearanceSystem.HaloSpritePath);
            var glowSp = Resources.Load<Sprite>(LicenceAppearanceSystem.HaloGlowPath);
            var raySp = Resources.Load<Sprite>(LicenceAppearanceSystem.HaloRayPath);
            if (ring == null || glowSp == null || raySp == null)
            {
                Debug.LogError("[HeroAppearanceFx] 光环贴图缺失 UI/LicenceAppearance/{halo_1, halo_glow, halo_ray}（不兜底）");
                part.node.gameObject.SetActive(false);
                return part;
            }
            part.glow.sprite = glowSp;
            part.glow2.sprite = ring;
            part.glow1.sprite = ring;
            part.baseSr.sprite = ring;

            part.rays = new SpriteRenderer[HaloRayCount];
            part.rayGlows = new SpriteRenderer[HaloRayCount];
            part.rayHazes = new SpriteRenderer[HaloRayCount];
            var addMat = ResolveHaloAddMat();
            for (int i = 0; i < HaloRayCount; i++)
            {
                var sr = AddRenderer(part.raysRoot.gameObject, "Ray" + i);
                sr.sprite = raySp;                          // pivot 在底中：绕根部旋出 → 光束从中心向外放射
                var t = sr.transform;
                t.localRotation = Quaternion.Euler(0f, 0f, 360f * i / HaloRayCount + 10f);
                t.localScale = new Vector3(HaloRayBaseWid, HaloRayBaseLen * HaloRayLen[i], 1f);
                part.rays[i] = sr;
                if (addMat == null) continue;
                // 辉光层/远晕层：同 sprite 加色叠在本体外圈（本体尺寸不变，泛光由这两层出）
                part.rayHazes[i] = AddAdditiveLayer(sr.gameObject, "Haze", raySp, addMat, HaloRayHazeWid, HaloRayHazeLen);
                part.rayGlows[i] = AddAdditiveLayer(sr.gameObject, "Glow", raySp, addMat, HaloRayGlowWid, HaloRayGlowLen);
            }
        }
        if (!part.node.gameObject.activeSelf) part.node.gameObject.SetActive(true);
        part.node.localPosition = haloLocalPos;
        part.node.localScale = Vector3.one * Mathf.Max(0.01f, haloScale);
        part.baseSr.color = Color.white;
        return part;
    }

    static void HidePart(Part part)
    {
        if (part?.node != null && part.node.gameObject.activeSelf)
            part.node.gameObject.SetActive(false);
    }

    /// <summary>给光束挂一层加色泛光子层（同 sprite、放大到 wid/len 倍；光束本体尺寸不变）。</summary>
    SpriteRenderer AddAdditiveLayer(GameObject parent, string name, Sprite sprite, Material mat, float wid, float len)
    {
        var g = AddRenderer(parent, name);
        g.sprite = sprite;
        g.sharedMaterial = mat;
        g.color = new Color(1f, 0.96f, 0.86f, 0f);
        g.transform.localPosition = Vector3.zero;
        g.transform.localRotation = Quaternion.identity;
        g.transform.localScale = new Vector3(wid, len, 1f);
        return g;
    }

    /// <summary>每帧：光束整组慢转 + 追光一道一道亮起并拉长、辉光盘呼吸、法轮辉光/亮度闪动。</summary>
    void UpdateHalo(float dt)
    {
        if (_halo?.node == null || !_halo.node.gameObject.activeSelf) return;
        var h = _halo;

        // 整组慢转（前 0.6s 阶梯加速，起步不生硬）
        h.rayAngle += haloRaySpin * Mathf.Min(1f, Time.time / HaloRayRamp) * dt;
        if (h.raysRoot != null) h.raysRoot.localRotation = Quaternion.Euler(0f, 0f, h.rayAngle);

        // 三档节拍：呼吸（慢）+ 闪辉（中）+ 星芒微颤（快）
        float breath = 0.5f + 0.5f * Mathf.Sin(_phase * 2.3f);
        float shine = 0.5f + 0.5f * Mathf.Sin(_phase * 6.1f + 0.8f);
        float twinkle = 0.5f + 0.5f * Mathf.Sin(_phase * 11.3f);

        // 辉光盘：整体呼吸 + 微胀缩（只缩这层，不动法轮）
        if (h.glow != null)
        {
            SetGlow(h.glow, 0.34f + 0.22f * breath + 0.06f * shine);
            float gs = 1.04f + 0.035f * Mathf.Sin(_phase * 2.0f);
            h.glow.transform.localScale = new Vector3(gs, gs, 1f);
        }

        // 光束追光：相位绕圆周逐个扫过 → 一道一道亮起、拉长，其余保持底亮
        if (h.rays != null)
        {
            for (int i = 0; i < h.rays.Length; i++)
            {
                var sr = h.rays[i];
                if (sr == null) continue;
                float ph = Mathf.Repeat(_phase * haloRayChase - (float)i / HaloRayCount, 1f);
                float s = Mathf.Sin(Mathf.PI * ph);
                float bump = s * s * s;                                  // 0..1 单峰
                float a = 0.12f + 0.40f * bump + 0.07f * breath + 0.03f * twinkle;   // 2027-01-01 压淡（原 0.20+0.64+0.10+0.05）
                SetGlow(sr, Mathf.Min(1f, a));
                float len = HaloRayBaseLen * HaloRayLen[i] * (0.90f + 0.12f * bump);
                var sc = sr.transform.localScale;
                sc.y = len;
                sr.transform.localScale = sc;
                // 辉光层/远晕层（加色）：随同一道追光一起亮灭 → 光束外圈跟着泛起光晕
                var g = h.rayGlows != null ? h.rayGlows[i] : null;
                if (g != null) SetGlow(g, Mathf.Min(1f, 0.06f + 0.42f * a));
                var z = h.rayHazes != null ? h.rayHazes[i] : null;
                if (z != null) SetGlow(z, Mathf.Min(1f, 0.03f + 0.15f * a));
            }
        }

        // 法轮外/内辉光叠盘
        SetGlow(h.glow1, 0.34f * (0.45f + 0.55f * breath));
        SetGlow(h.glow2, 0.16f * (0.45f + 0.55f * breath));
        if (h.baseSr != null)
        {
            float v = 0.90f + 0.10f * breath + 0.06f * twinkle;
            var c = h.baseSr.color;
            c.r = Mathf.Min(1f, v);
            c.g = Mathf.Min(1f, v * (0.97f + 0.03f * shine));
            c.b = Mathf.Min(1f, v * (0.86f + 0.14f * shine));
            c.a = 1f;
            h.baseSr.color = c;
        }
    }

    /// <summary>光环落点：基准位 + 骑手位移 + 轻微浮动。</summary>
    void ApplyHaloRiderOffset()
    {
        if (_halo?.node == null || !_halo.node.gameObject.activeSelf) return;
        _halo.node.localPosition = new Vector3(
            haloLocalPos.x + _riderOffset.x,
            haloLocalPos.y + _riderOffset.y + 0.03f * Mathf.Sin(_phase * 2.0f),
            0f);
    }
}
