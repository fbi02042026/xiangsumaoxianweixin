using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 翅膀飘落粒子（2027-01-01 移植预览轮 4）：星屑多、小羽毛少；每只主角同屏上限 wingParticleMax 个。
/// 出生点＝翅膀轮廓内随机一处（<c>Resources/UI/LicenceAppearance/wing_points.txt</c>，由
/// <c>Tools/gen_wing_points.py</c> 读贴图 alpha 采样，覆盖整翼含中下部），按当前扇动角换算到主角本地后向下飘落。
/// 贴图为运行时生成的白色径向柔光点 / 叶形羽片（不新增美术资源），颜色按款式 glowColor 与白混。
/// </summary>
public partial class HeroAppearanceFx
{
    [Header("翅膀飘落粒子（星屑多 + 小羽毛少；0 = 关闭）")]
    public int wingParticleMax = 9;

    // 与预览页同口径：预览 1px ≈ 0.011 世界单位（主角可见高 118px ≈ 1.3 世界单位）
    const float PxToWorld = 0.011f;

    struct WingParticle
    {
        public Transform node;
        public SpriteRenderer sr;
        public Vector2 pos;
        public float vy, g, sway, sf, ph, rot0, rv, life, age, alpha, size;
        public bool active, feather;
    }

    WingParticle[] _parts;
    Transform _partRoot;
    float _starTimer, _featherTimer;
    static Sprite _starSpr, _featherSpr;
    static bool _contourTried, _contourWarned;
    static readonly Dictionary<string, Vector2[]> ContourByName = new Dictionary<string, Vector2[]>();

    void UpdateWingParticles(float dt)
    {
        bool on = _wings != null && _wings.root != null && _wings.root.gameObject.activeSelf && wingParticleMax > 0;
        if (on)
        {
            EnsureParticleRoot();
            if (_parts != null)
            {
                int wing = _wings.appliedTag;
                _starTimer -= dt;
                if (_starTimer <= 0f) { _starTimer = 0.42f + Random.value * 0.28f; SpawnWingParticle(false, wing); }
                _featherTimer -= dt;
                if (_featherTimer <= 0f) { _featherTimer = 1.15f + Random.value * 0.85f; SpawnWingParticle(true, wing); }
            }
        }
        if (_parts == null) return;
        for (int i = 0; i < _parts.Length; i++)
        {
            if (!_parts[i].active) continue;
            var p = _parts[i];
            p.age += dt;
            if (p.age >= p.life)
            {
                p.active = false;
                p.node.gameObject.SetActive(false);
                _parts[i] = p;
                continue;
            }
            float f = p.age / p.life;
            float a = Mathf.Min(1f, f / 0.12f) * Mathf.Min(1f, (1f - f) / 0.38f) * p.alpha;
            float x = p.pos.x + Mathf.Sin(p.age * p.sf + p.ph) * p.sway;
            float y = p.pos.y - (p.vy * p.age + 0.5f * p.g * p.age * p.age);
            p.node.localPosition = new Vector3(x, y, 0f);
            float sc = p.size;
            if (p.feather)
            {
                float tilt = p.rot0 + p.rv * p.age + Mathf.Cos(p.age * p.sf + p.ph) * 25f;
                p.node.localRotation = Quaternion.Euler(0f, 0f, tilt);
            }
            else
            {
                sc *= 0.75f + 0.35f * Mathf.Sin(f * Mathf.PI);
            }
            p.node.localScale = new Vector3(sc, sc, 1f);
            var c = p.sr.color;
            c.a = a;
            p.sr.color = c;
            _parts[i] = p;
        }
    }

    void EnsureParticleRoot()
    {
        if (_partRoot != null || wingParticleMax <= 0) return;
        EnsureParticleSprites();
        if (_starSpr == null || _featherSpr == null) return;
        _partRoot = new GameObject("Appearance_WingParticles").transform;
        _partRoot.SetParent(transform, false);
        _parts = new WingParticle[wingParticleMax];
        int order = ResolveRelOrder() + 2;   // 浮在主角身体之上（预览页 .fx 在舞台最上）
        for (int i = 0; i < _parts.Length; i++)
        {
            var go = new GameObject("WingParticle_" + i);
            go.transform.SetParent(_partRoot, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = order;
            go.SetActive(false);
            _parts[i].node = go.transform;
            _parts[i].sr = sr;
        }
        _starTimer = 0.25f;
        _featherTimer = 0.9f;
    }

    void SpawnWingParticle(bool feather, int wing)
    {
        if (_parts == null) return;
        int slot = -1;
        for (int i = 0; i < _parts.Length; i++)
            if (!_parts[i].active) { slot = i; break; }
        if (slot < 0) return;
        var sp = feather ? _featherSpr : _starSpr;
        if (sp == null) return;

        wing = Mathf.Clamp(wing, 0, LicenceAppearanceSystem.Wings.Length - 1);
        var def = LicenceAppearanceSystem.Wings[wing];
        float ryNorm = WingRootNormY[Mathf.Clamp(wing, 0, WingRootNormY.Length - 1)];
        Vector2 px = SampleWingPoint(wing);

        // 贴图坐标（图顶向下）→ 相对翅根 → 按当前扇动角旋转（左半 +ang / 右半 -ang）→ 主角本地
        float k = _wingPxToLocal;
        float angRad = _wingFlapAngle * Mathf.Deg2Rad * (px.x < 128f ? 1f : -1f);
        float cs = Mathf.Cos(angRad), sn = Mathf.Sin(angRad);
        float dx = (px.x - 128f) * k;
        float dy = ((1f - ryNorm) * 256f - px.y) * k;
        float rx = dx * cs - dy * sn;
        float ry = dx * sn + dy * cs;
        float rootOffY = (ryNorm - 0.5f) * _wingBoundsH;
        var heroPos = new Vector2(
            wingsLocalPos.x + _riderOffset.x + rx * wingsScale,
            wingsLocalPos.y + _riderOffset.y + _wingWalkBobY + (ry + rootOffY) * wingsScale);

        var p = new WingParticle();
        p.node = _parts[slot].node;
        p.sr = _parts[slot].sr;
        p.feather = feather;
        p.pos = heroPos;
        if (feather)
        {
            p.size = (4f + Random.value * 3f) * PxToWorld / 0.6f;   // 羽片贴图宽 0.6 世界单位
            p.vy = (20f + Random.value * 12f) * PxToWorld;
            p.g = 8f * PxToWorld;
            p.sway = (8f + Random.value * 6f) * PxToWorld;
            p.sf = 1.8f + Random.value * 1.2f;
            p.life = 2.2f + Random.value * 1.0f;
            p.alpha = 0.9f - Random.value * 0.25f;
            p.rot0 = Random.value * 360f;
            p.rv = (Random.value < 0.5f ? -1f : 1f) * (35f + Random.value * 35f);
        }
        else
        {
            p.size = (2f + Random.value * 2.2f) * PxToWorld;        // 星屑贴图 1 世界单位见方
            p.vy = (16f + Random.value * 14f) * PxToWorld;
            p.g = 9f * PxToWorld;
            p.sway = (2.5f + Random.value * 4f) * PxToWorld;
            p.sf = 1.2f + Random.value * 1.4f;
            p.life = 1.4f + Random.value * 0.9f;
            p.alpha = 0.6f + Random.value * 0.35f;
        }
        p.ph = Random.value * 6.28f;
        p.age = 0f;
        p.active = true;

        var tint = Color.Lerp(Color.white, def.glowColor, feather ? 0.35f : 0.55f);
        tint.a = 0f;
        p.sr.sprite = sp;
        p.sr.color = tint;
        p.node.localPosition = new Vector3(heroPos.x, heroPos.y, 0f);
        p.node.localRotation = feather ? Quaternion.Euler(0f, 0f, p.rot0) : Quaternion.identity;
        p.node.localScale = new Vector3(p.size, p.size, 1f);
        p.node.gameObject.SetActive(true);
        _parts[slot] = p;
    }

    static Vector2 SampleWingPoint(int wing)
    {
        EnsureContours();
        Vector2[] pts;
        string item = LicenceAppearanceSystem.Wings[wing].item;
        if (ContourByName.TryGetValue(item, out pts) && pts != null && pts.Length > 0)
            return pts[Random.Range(0, pts.Length)];
        if (!_contourWarned)
        {
            _contourWarned = true;
            Debug.LogWarning("[HeroAppearanceFx] 缺 Resources/UI/LicenceAppearance/wing_points.txt 或该款无点，粒子出生点退化为翼面矩形随机");
        }
        return new Vector2(Random.Range(34f, 222f), Random.Range(48f, 208f));
    }

    static void EnsureContours()
    {
        if (_contourTried) return;
        _contourTried = true;
        var ta = Resources.Load<TextAsset>("UI/LicenceAppearance/wing_points");
        if (ta == null) return;
        var lines = ta.text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int bar = line.IndexOf('|');
            if (bar <= 0) continue;
            string key = line.Substring(0, bar);
            var raw = line.Substring(bar + 1).Split(';');
            var list = new List<Vector2>(raw.Length);
            for (int j = 0; j < raw.Length; j++)
            {
                var xy = raw[j].Split(',');
                if (xy.Length != 2) continue;
                float x, y;
                if (float.TryParse(xy[0], out x) && float.TryParse(xy[1], out y))
                    list.Add(new Vector2(x, y));
            }
            if (list.Count > 0) ContourByName[key] = list.ToArray();
        }
    }

    static void EnsureParticleSprites()
    {
        if (_starSpr != null && _featherSpr != null) return;

        // 星屑：16×16 径向柔光圆点（ppu 16 → 1 世界单位见方）
        const int sw = 16;
        var st = new Texture2D(sw, sw, TextureFormat.RGBA32, false);
        st.name = "WingParticleStar";
        st.filterMode = FilterMode.Bilinear;
        st.wrapMode = TextureWrapMode.Clamp;
        var sp = new Color32[sw * sw];
        for (int y = 0; y < sw; y++)
        {
            for (int x = 0; x < sw; x++)
            {
                float ux = (x + 0.5f) / sw * 2f - 1f, uy = (y + 0.5f) / sw * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(ux * ux + uy * uy));
                sp[y * sw + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
            }
        }
        st.SetPixels32(sp);
        st.Apply();
        _starSpr = Sprite.Create(st, new Rect(0, 0, sw, sw), new Vector2(0.5f, 0.5f), 16f, 0, SpriteMeshType.FullRect);

        // 小羽毛：12×20 叶形（中段最宽、上端收尖），ppu 20 → 宽 0.6 × 高 1.0 世界单位
        const int fw = 12, fh = 20;
        var ft = new Texture2D(fw, fh, TextureFormat.RGBA32, false);
        ft.name = "WingParticleFeather";
        ft.filterMode = FilterMode.Bilinear;
        ft.wrapMode = TextureWrapMode.Clamp;
        var fp = new Color32[fw * fh];
        for (int y = 0; y < fh; y++)
        {
            for (int x = 0; x < fw; x++)
            {
                float u = (x + 0.5f) / fw * 2f - 1f;                 // -1..1
                float v = (y + 0.5f) / fh;                           // 0 底 → 1 顶
                float half = Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI) * (0.86f - 0.30f * v);
                float d = Mathf.Abs(u) / Mathf.Max(0.001f, half);
                float a = Mathf.Clamp01((1f - d) * 1.8f);
                fp[y * fw + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        ft.SetPixels32(fp);
        ft.Apply();
        _featherSpr = Sprite.Create(ft, new Rect(0, 0, fw, fh), new Vector2(0.5f, 0.5f), 20f, 0, SpriteMeshType.FullRect);
    }
}
