using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 怪物世界空间血条（预制体模式）
/// 优先从 Assets/Resources/Prefabs/Monster/MonsterHealthBar.prefab 加载
/// 找不到时自动动态创建（兜底）
/// 在Unity编辑器中可通过 Tools → 生成怪物血条预制体 创建
/// </summary>
public class MonsterHealthBar : MonoBehaviour
{
    [Header("血条样式")]
    [Tooltip("血条宽度（世界单位）")]
    public float barWidth = 0.55f;
    [Tooltip("血条高度（世界单位）")]
    public float barHeight = GameConfig.MONSTER_HP_BAR_HEIGHT;
    [Tooltip("相对 Body 脚底再下沉（世界单位，负值=更低）")]
    public float footDropWorld = GameConfig.MONSTER_HP_BAR_FOOT_DROP;
    [Tooltip("血条背景色")]
    public Color bgColor = new Color(0.15f, 0f, 0f, 0.8f);
    [Tooltip("血条填充色（红色）")]
    public Color fillColor = new Color(0.9f, 0.15f, 0.15f, 1f);
    [Tooltip("受到伤害时闪烁色")]
    public Color damageFlashColor = new Color(1f, 0.5f, 0f, 1f);
    [Tooltip("描边色（层级规格，borderWidth=0 时不用）")]
    public Color borderColor = new Color(0.9f, 0.15f, 0.15f, 1f);
    [Tooltip("描边单边宽度（世界单位，0=无描边）")]
    public float borderWidth = 0f;

    /// <summary>关联的单位</summary>
    [SerializeField] private UnitBase _unit;
    /// <summary>填充Image（在预制体Inspector中拖入）</summary>
    [SerializeField] private Image _fillImage;
    /// <summary>血条RectTransform</summary>
    [SerializeField] private RectTransform _barRect;
    /// <summary>上一次血量比例（用于检测变化）</summary>
    private float _lastRatio = 1f;
    /// <summary>闪烁计时</summary>
    private float _flashTimer = 0f;

    // 缓存的预制体引用
    private static GameObject _cachedPrefab;
    private static bool _prefabChecked = false;
    /// <summary>击杀拉镜期间隐藏全部世界血条（ortho 拉近会一起放大）。</summary>
    static bool _killCamHidden;
    static readonly System.Collections.Generic.List<MonsterHealthBar> _live = new System.Collections.Generic.List<MonsterHealthBar>(32);

    public static void SetKillCamHidden(bool hidden)
    {
        _killCamHidden = hidden;
        for (int i = _live.Count - 1; i >= 0; i--)
        {
            var b = _live[i];
            if (b == null)
            {
                _live.RemoveAt(i);
                continue;
            }
            b.ApplyKillCamVisibility();
        }
    }

    void OnEnable()
    {
        if (!_live.Contains(this))
            _live.Add(this);
        ApplyKillCamVisibility();
    }

    void OnDestroy()
    {
        _live.Remove(this);
    }

    void ApplyKillCamVisibility()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            canvas.enabled = !_killCamHidden;
        else if (_barRect != null)
            _barRect.localScale = _killCamHidden ? Vector3.zero : Vector3.one;
    }

    void Awake()
    {
        // 自动查找填充Image（如果Inspector未赋值）
        if (_fillImage == null)
        {
            Transform fill = transform.Find("HPBg/HPInner/HPFill");
            if (fill == null) fill = transform.Find("HPBg/HPFill");
            if (fill != null)
                _fillImage = fill.GetComponent<Image>();
        }
        if (_barRect == null)
            _barRect = GetComponent<RectTransform>();
        EnsureFillImage();
    }

    /// <summary>
    /// 为指定单位创建血条（静态工厂方法）
    /// 优先从预制体加载，找不到时动态创建。
    /// 怪物血条挂在 MonsterBody（与 Visual 平级），避免 Visual 镜像时血条一起翻转。
    /// </summary>
    public static MonsterHealthBar Create(UnitBase unit)
    {
        if (unit == null) return null;

        Transform barParent = ResolveBarParent(unit);

        MonsterHealthBar existing = barParent.GetComponentInChildren<MonsterHealthBar>(true);
        if (existing != null && existing.transform.parent == barParent)
        {
            existing._unit = unit;
            existing.gameObject.SetActive(true);
            existing.ResetBar();
            existing.ApplyBarMetricsFromUnit();
            existing.ApplyKillCamVisibility();
            return existing;
        }

        // 尝试从预制体加载
        GameObject prefab = GetHealthBarPrefab();
        if (prefab != null)
        {
            GameObject go = Instantiate(prefab, barParent, false);
            go.name = "MonsterHPBar";

            MonsterHealthBar bar = go.GetComponent<MonsterHealthBar>();
            if (bar != null)
            {
                bar._unit = unit;
                bar.ResetBar();
                bar.ApplyBarMetricsFromUnit();
                return bar;
            }
        }

        // 兜底：动态创建
        return CreateDynamic(unit, barParent);
    }

    static Transform ResolveBarParent(UnitBase unit)
    {
        if (unit is Monster m)
            return m.GetBodyTransform();
        return unit.transform;
    }

    public void BringToFront(int boost)
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) return;
        canvas.overrideSorting = true;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = GameConfig.SORT_VFX + 8 + boost;
    }

    /// <summary>
    /// 补偿父级缩放：使血条在世界空间保持预设大小
    /// 怪物MONSTER_SCALE=5，不补偿的话血条会变大5倍
    /// 幂等操作：始终设为 1/父级缩放，可安全重复调用
    /// </summary>
    public void ApplyCompensatedScale()
    {
        Vector3 parentLossy = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        if (Mathf.Abs(parentLossy.x) < 0.01f) parentLossy.x = 1f;
        if (Mathf.Abs(parentLossy.y) < 0.01f) parentLossy.y = 1f;
        if (Mathf.Abs(parentLossy.z) < 0.01f) parentLossy.z = 1f;

        transform.localScale = new Vector3(
            1f / Mathf.Abs(parentLossy.x),
            1f / Mathf.Abs(parentLossy.y),
            1f / Mathf.Abs(parentLossy.z)
        );
    }

    /// <summary>脚底对齐 + 宽度跟精灵；挂 MonsterBody 本地 (0,0,0)。</summary>
    public void ApplyBarMetricsFromUnit()
    {
        // 【2026-12-29】按怪物层级套血条规格（粗细 / 填充 / 底槽，读 monster_tier_visual）；
        // 幂等：Create / ResetBar / 受击显条都经此入口，池化复用不串档不串色。
        if (_unit is Monster tierMon)
        {
            var tierRow = MonsterTierVisualTable.Get(tierMon.TierValue);
            barHeight = Mathf.Max(0.01f, tierRow.barHeight);
            fillColor = tierRow.fill;
            bgColor = tierRow.bg;
            borderColor = tierRow.border;
            Transform bgNode = transform.Find("HPBg");
            Transform innerNode = transform.Find("HPBg/HPInner");
            // 【2026-12-30】描边：HPBg 当外框（borderWidth>0 时用 borderColor），HPInner 内缩后铺底色；
            // 没有 HPInner 的旧预制体回退无描边，避免整条被染成描边色。
            borderWidth = innerNode != null ? Mathf.Max(0f, tierRow.borderWidth) : 0f;
            if (bgNode != null)
            {
                var bgImg = bgNode.GetComponent<Image>();
                if (bgImg != null) bgImg.color = borderWidth > 0f ? borderColor : bgColor;
            }
            if (innerNode != null)
            {
                var innerImg = innerNode.GetComponent<Image>();
                if (innerImg != null) innerImg.color = bgColor;
                if (innerNode is RectTransform innerRt)
                {
                    innerRt.anchorMin = Vector2.zero;
                    innerRt.anchorMax = Vector2.one;
                    innerRt.offsetMin = new Vector2(borderWidth, borderWidth);
                    innerRt.offsetMax = new Vector2(-borderWidth, -borderWidth);
                }
            }
            EnsureFillImage();
            if (_fillImage != null && _flashTimer <= 0f)
                _fillImage.color = fillColor;
        }

        if (_unit != null)
            barWidth = _unit.GetHpBarWorldWidth();

        if (_barRect == null)
            _barRect = GetComponent<RectTransform>();

        if (_barRect != null)
        {
            SetFeetAnchor(_barRect);
            _barRect.sizeDelta = new Vector2(barWidth, barHeight);
        }

        Transform bg = transform.Find("HPBg");
        if (bg is RectTransform bgRt)
        {
            SetFeetAnchor(bgRt);
            bgRt.sizeDelta = new Vector2(barWidth, barHeight);
        }

        ApplyCompensatedScale();
        Vector3 parentLossy = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        if (Mathf.Abs(parentLossy.y) < 0.01f) parentLossy.y = 1f;
        transform.localPosition = new Vector3(0f, footDropWorld / parentLossy.y, 0f);

        var canvas = GetComponent<Canvas>();
        if (canvas != null)
        {
            canvas.overrideSorting = true;
            canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            canvas.sortingOrder = GameConfig.SORT_VFX + 8;
        }
    }

    static void SetFeetAnchor(RectTransform rt)
    {
        if (rt == null) return;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.anchoredPosition = Vector2.zero;
    }

    /// <summary>
    /// 补偿父级缩放后的位置（仅排序；位置见 ApplyBarMetricsFromUnit）。
    /// </summary>
    public void ApplyCompensatedPosition()
    {
        ApplyBarMetricsFromUnit();
    }

    void EnsureFillImage()
    {
        if (_fillImage != null) return;
        Transform fill = transform.Find("HPBg/HPInner/HPFill");
        if (fill == null) fill = transform.Find("HPBg/HPFill");
        if (fill == null) return;
        _fillImage = fill.GetComponent<Image>();
        if (_fillImage == null) return;
        _fillImage.type = Image.Type.Simple;
        _fillImage.raycastTarget = false;
        var rt = _fillImage.rectTransform;
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void ApplyFillRatio(float ratio)
    {
        EnsureFillImage();
        if (_fillImage == null) return;
        ratio = Mathf.Clamp01(ratio);
        var rt = _fillImage.rectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(ratio, 1f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// <summary>同步血量显示；受伤时 flash 闪一下。</summary>
    public void SyncHpVisual(bool flash = false)
    {
        if (_unit == null || _unit.attr == null) return;
        EnsureFillImage();
        float maxHp = _unit.attr.GetAttr(AttrType.MaxHp);
        float ratio = maxHp > 0f ? _unit.currentHp / maxHp : 0f;
        ApplyFillRatio(ratio);
        if (flash && ratio < _lastRatio - 0.001f)
            _flashTimer = 0.2f;
        _lastRatio = ratio;
        if (_flashTimer <= 0f && _fillImage != null)
            _fillImage.color = fillColor;
    }

    /// <summary>重置血条状态（怪物从对象池复用时调用）</summary>
    public void ResetBar()
    {
        _lastRatio = 1f;
        _flashTimer = 0f;
        ApplyFillRatio(1f);
        if (_fillImage != null)
            _fillImage.color = fillColor;
    }

    /// <summary>
    /// 获取血条预制体（缓存）
    /// </summary>
    static GameObject GetHealthBarPrefab()
    {
        if (!_prefabChecked)
        {
            _prefabChecked = true;
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
                _cachedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Monster/MonsterHealthBar.prefab");
        }
#endif
            if (_cachedPrefab == null)
                _cachedPrefab = Resources.Load<GameObject>("Prefabs/Monster/MonsterHealthBar");
        }
        return _cachedPrefab;
    }

    static float ResolveBarWidth(UnitBase unit)
    {
        if (unit == null) return 0.55f;
        return unit.GetHpBarWorldWidth();
    }

    /// <summary>
    /// 兜底动态创建血条（无预制体时使用）
    /// </summary>
    static MonsterHealthBar CreateDynamic(UnitBase unit, Transform barParent)
    {
        GameObject canvasGo = new GameObject("MonsterHPBar");
        canvasGo.transform.SetParent(barParent, false);

        MonsterHealthBar bar = canvasGo.AddComponent<MonsterHealthBar>();
        bar._unit = unit;
        bar.barWidth = ResolveBarWidth(unit);
        bar.barHeight = GameConfig.MONSTER_HP_BAR_HEIGHT;

        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = GameConfig.SORT_VFX + 8;

        RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
        SetFeetAnchor(canvasRect);
        canvasRect.sizeDelta = new Vector2(bar.barWidth, bar.barHeight);
        canvasRect.localScale = Vector3.one;

        bar._barRect = canvasRect;

        float pixelWidth = bar.barWidth;
        float pixelHeight = bar.barHeight;

        // 背景
        GameObject bgGo = new GameObject("HPBg");
        bgGo.transform.SetParent(canvasGo.transform, false);
        RectTransform bgRect = bgGo.AddComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0.5f, 0f);
        bgRect.anchorMax = new Vector2(0.5f, 0f);
        bgRect.pivot = new Vector2(0.5f, 0f);
        bgRect.sizeDelta = new Vector2(pixelWidth, pixelHeight);
        bgRect.anchoredPosition = Vector2.zero;
        Image bgImg = bgGo.AddComponent<Image>();
        bgImg.color = bar.bgColor;
        bgImg.raycastTarget = false;

        // 内层底槽（【2026-12-30】描边用：HPBg 当外框，HPInner 按 borderWidth 内缩铺底色）
        GameObject innerGo = new GameObject("HPInner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        innerGo.transform.SetParent(bgGo.transform, false);
        RectTransform innerRect = innerGo.GetComponent<RectTransform>();
        innerRect.anchorMin = Vector2.zero;
        innerRect.anchorMax = Vector2.one;
        innerRect.offsetMin = Vector2.zero;
        innerRect.offsetMax = Vector2.zero;
        Image innerImg = innerGo.GetComponent<Image>();
        innerImg.color = bar.bgColor;
        innerImg.raycastTarget = false;

        // 填充
        GameObject fillGo = new GameObject("HPFill");
        fillGo.transform.SetParent(innerGo.transform, false);
        RectTransform fillRect = fillGo.AddComponent<RectTransform>();
        fillRect.anchorMin = new Vector2(0f, 0.5f);
        fillRect.anchorMax = new Vector2(1f, 0.5f);
        fillRect.pivot = new Vector2(0f, 0.5f);
        fillRect.sizeDelta = new Vector2(0, pixelHeight);
        fillRect.anchoredPosition = Vector2.zero;
        Image fillImg = fillGo.AddComponent<Image>();
        fillImg.color = bar.fillColor;
        fillImg.raycastTarget = false;
        fillImg.type = Image.Type.Simple;

        bar._fillImage = fillImg;

        bar.ApplyBarMetricsFromUnit();

        Debug.Log($"[MonsterHealthBar] 动态创建血条（无预制体），请在Unity中运行 Tools → 生成怪物血条预制体");

        return bar;
    }

    void LateUpdate()
    {
        if (_unit == null || _unit.isDead)
        {
            if (_barRect != null)
                _barRect.gameObject.SetActive(false);
            return;
        }

        if (_killCamHidden)
            return;

        SyncHpVisual(flash: false);

        if (_fillImage != null && _flashTimer > 0f)
        {
            _flashTimer -= Time.deltaTime;
            _fillImage.color = Color.Lerp(damageFlashColor, fillColor, 1f - (_flashTimer / 0.2f));
        }
    }

    public void DestroyBar()
    {
        if (_barRect != null)
            Destroy(_barRect.gameObject);
    }
}