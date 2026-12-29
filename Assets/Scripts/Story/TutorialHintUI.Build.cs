using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// TutorialHintUI 运行时建树与节点绑定（2026-12-29 从 TutorialHintUI.cs 纯位移拆出，内容原样未改）。
/// 底框切换、Ensure/Awake、TryBindFromHierarchy/Build/CreateImage/CreateText。
/// </summary>
public partial class TutorialHintUI
{
    /// <summary>Show 时按 override 换底框；没有 override 但上次挂过 override → 还原默认底框。</summary>
    void ApplyBannerSpriteForShow()
    {
        if (_bannerImage == null) return;
        if (_bannerSpriteOverride != null)
        {
            _bannerImage.sprite = _bannerSpriteOverride;
            // 【2026-10-31】自定义底框（「像素风空白对话框指针」这类**带尖角的气泡**）一律 Simple：
            // 九宫格拉宽会把底部尖角横向拉成宽扁三角，「指向按钮」就废了 —— 气泡按原图比例等比放大，
            // 尺寸由 PlaceBanner 的气泡分支给（宽=原宽×2，高按原比例）。
            _bannerImage.type = Image.Type.Simple;
            // 【2026-11-24 主人「旋转对了但要拉伸，高窄点宽度拉长」】侧放时气泡局部 rect 是竖的
            //（宽 130 × 高 270），旋转 90° 后在屏幕上横过来变 270 宽 × 130 高 —— 图片必须非等比
            // 铺满 rect，否则 preserveAspect 会把横图缩成竖 rect 中一条细横带。普通气泡照旧等比。
            // 【2026-11-25】气泡出屏 / 文字留屏：180×160 rect 必须非等比铺满，
            // 否则 200×96 底图等比塞进去只有 180×86 —— 文字溢出、尖角上移指不准开关。
            bool keepTextIn = _activeLayout.HasValue && _activeLayout.Value.BubbleAllowOffscreenKeepTextIn;
            _bannerImage.preserveAspect = !SideTip && !keepTextIn;
            _bannerImage.color = Color.white;
            // 【2026-11-16】尖角朝上：整条 banner localScale.y=-1 镜像（底图尖角从底挪到顶）；
            // 文字是 banner 子节点会被一起镜像，故文字自己再 localScale.y=-1 反向补翻，保持正立。
            float bannerFlipY = _bubblePointUpOnce ? -1f : 1f;
            if (_bannerRt != null) _bannerRt.localScale = new Vector3(1f, bannerFlipY, 1f);
            if (_label != null) _label.rectTransform.localScale = new Vector3(1f, bannerFlipY, 1f);
            _bannerSpriteApplied = true;
        }
        else if (_bannerSpriteApplied)
        {
            _bannerSpriteApplied = false;
            if (_bannerImage != null) _bannerImage.preserveAspect = false;
            TryApplyBannerPlate(_bannerImage);
        }
    }

    public static TutorialHintUI Ensure()
    {
        if (Instance != null) return Instance;

        GameObject go = null;
        var prefab = Resources.Load<GameObject>(PrefabResourcesPath);
        if (prefab != null)
        {
            go = Object.Instantiate(prefab);
            go.name = "TutorialHintUI";
        }
        if (go == null)
            go = new GameObject("TutorialHintUI");

        DontDestroyOnLoad(go);
        var ui = go.GetComponent<TutorialHintUI>();
        if (ui == null) ui = go.AddComponent<TutorialHintUI>();
        ui.EnsureBuilt();
        return ui;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureBuilt();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void EnsureBuilt()
    {
        if (_group != null && _label != null && _bannerRt != null) return;
        if (TryBindFromHierarchy()) return;
        Build();
    }

    bool TryBindFromHierarchy()
    {
        if (transform.Find("Banner") == null) return false;

        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, DefaultSortOrder);
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();
        _raycaster = GetComponent<GraphicRaycaster>();

        _group = gameObject.GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        if (_group.alpha > 0.99f) _group.alpha = 0f;
        if (_raycaster != null) _raycaster.enabled = false;

        _dims = new RectTransform[4];
        string[] names = { "DimTop", "DimBottom", "DimLeft", "DimRight" };
        for (int i = 0; i < 4; i++)
        {
            var t = transform.Find(names[i]) as RectTransform;
            _dims[i] = t;
            if (t != null) t.gameObject.SetActive(false);
        }

        var hole = transform.Find("Hole");
        if (hole != null)
        {
            _holeRt = hole as RectTransform;
            _holeButton = hole.GetComponent<Button>();
            if (_holeButton != null)
            {
                _holeButton.onClick.RemoveListener(OnHoleClicked);
                _holeButton.onClick.AddListener(OnHoleClicked);
            }
            hole.gameObject.SetActive(false);
        }

        var banner = transform.Find("Banner") as RectTransform;
        _bannerRt = banner;
        _bannerImage = banner != null ? banner.GetComponent<Image>() : null;
        if (banner != null)
        {
            var hint = banner.Find("HintText");
            if (hint != null) _label = hint.GetComponent<Text>();
            if (_label != null)
            {
                // 红线：不改预制体，字号在代码里统一指定。走预制体路径时不会执行 Build()，
                // 这里必须强制设一次，否则文字仍是预制体里的旧字号（改 Build() 对此路径无效）。
                _label.fontSize = HintFontSize;
                // 长的文案自动分两行：与 Build() 保持一致（预制体本身也是 Wrap/Overflow）
                _label.horizontalOverflow = HorizontalWrapMode.Wrap;
                _label.verticalOverflow = VerticalWrapMode.Overflow;
                _label.lineSpacing = HintLineSpacing;   // 2026-10-10 主人：多行时上下间距拉开一点
                if (_label.font == null)
                    _label.font = GameFonts.GetChinese();
                _label.color = HintTextColor;
                // 拉伸锚点：Top=10 / Bottom=18 / Left=Right=28（仅改 sizeDelta 且 pos=0 会变成上下各 14）
                var lrt = _label.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.offsetMin = new Vector2(BannerPadX, BannerPadY);
                lrt.offsetMax = new Vector2(-BannerPadX, -BannerPadY);
            }
        }

        var pointer = transform.Find("PointerHand");
        if (pointer != null)
        {
            _pointerRt = pointer as RectTransform;
            _pointerHand = pointer.GetComponent<Image>();
            pointer.gameObject.SetActive(false);
        }

        PlaceBanner(null);
        return _label != null && _bannerRt != null && _group != null;
    }

    void Build()
    {
        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, DefaultSortOrder);
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();
        _raycaster = GetComponent<GraphicRaycaster>();

        _group = gameObject.GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        _group.alpha = 0f;
        if (_raycaster != null) _raycaster.enabled = false;

        _dims = new RectTransform[4];
        string[] names = { "DimTop", "DimBottom", "DimLeft", "DimRight" };
        for (int i = 0; i < 4; i++)
        {
            var img = CreateImage(transform, names[i], new Color(0f, 0f, 0f, 0.38f));
            img.raycastTarget = true;
            _dims[i] = img.rectTransform;
            img.gameObject.SetActive(false);
        }

        var holeGo = new GameObject("Hole", typeof(RectTransform), typeof(Image), typeof(Button));
        holeGo.transform.SetParent(transform, false);
        _holeRt = holeGo.GetComponent<RectTransform>();
        var holeImg = holeGo.GetComponent<Image>();
        holeImg.color = new Color(1f, 1f, 1f, 0f);
        holeImg.raycastTarget = true;
        _holeButton = holeGo.GetComponent<Button>();
        _holeButton.transition = Selectable.Transition.None;
        _holeButton.onClick.AddListener(OnHoleClicked);
        holeGo.SetActive(false);

        var banner = CreateImage(transform, "Banner", Color.white);
        TryApplyBannerPlate(banner);
        _bannerImage = banner;   // 【2026-10-31】留引用：自定义底框切换 / 还原用
        _bannerRt = banner.rectTransform;
        _bannerRt.anchorMin = new Vector2(0.02f, 0.58f);
        _bannerRt.anchorMax = new Vector2(0.98f, 0.58f);
        _bannerRt.pivot = new Vector2(0.5f, 0.5f);
        _bannerRt.anchoredPosition = Vector2.zero;
        _bannerRt.sizeDelta = new Vector2(0f, 150f);

        // 红线：不改预制体，字号在代码里统一指定（与 TryBindFromHierarchy() 共用 HintFontSize）
        _label = CreateText(banner.transform, "HintText", "", HintFontSize, TextAnchor.MiddleCenter);
        _label.font = GameFonts.GetChinese();
        _label.color = HintTextColor;
        var lrt = _label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.offsetMin = new Vector2(BannerPadX, BannerPadY);
        lrt.offsetMax = new Vector2(-BannerPadX, -BannerPadY);
        _label.horizontalOverflow = HorizontalWrapMode.Wrap;
        _label.verticalOverflow = VerticalWrapMode.Overflow;
        _label.lineSpacing = HintLineSpacing;   // 2026-10-10 主人：多行时上下间距拉开一点
        var pointerGo = new GameObject("PointerHand", typeof(RectTransform), typeof(Image));
        pointerGo.transform.SetParent(transform, false);
        _pointerRt = pointerGo.GetComponent<RectTransform>();
        _pointerHand = pointerGo.GetComponent<Image>();
        _pointerHand.raycastTarget = false;
        _pointerHand.preserveAspect = true;
        _pointerRt.pivot = new Vector2(0.5f, 1f);
        _pointerRt.anchorMin = _pointerRt.anchorMax = new Vector2(0.5f, 0.5f);
        _pointerRt.sizeDelta = new Vector2(HandSize, HandSize);
        pointerGo.SetActive(false);

        GameFonts.ApplyToHierarchy(transform);
        if (_label != null && _label.font == null)
            _label.font = GameFonts.GetDefault();
        PlaceBanner(null);
    }

    static void TryApplyBannerPlate(Image banner)
    {
        if (banner == null) return;
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            var sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/引导/引导底框.png");
            if (sp != null)
            {
                banner.sprite = sp;
                // 2026-10-10：底框换暗黑奇幻框（四角星饰），横幅高度按字数自适应，
                // 九宫格有效时走 Sliced 只拉中段，避免整张连星饰一起变形。
                Vector4 bd = sp.border;
                banner.type = (bd.x + bd.y + bd.z + bd.w) > 0.01f
                    ? Image.Type.Sliced
                    : Image.Type.Simple;
                banner.color = Color.white;
                return;
            }
        }
#endif
        // 2026-10-10：真机走 Resources 副本拿底框（编辑器若没开 EditorFallback 也走这条）
        var rt = Resources.Load<Sprite>(BannerPlateResourcesPath);
        if (rt != null)
        {
            banner.sprite = rt;
            // 2026-10-10：底框换暗黑奇幻框（629×195，四角星饰），横幅高度 100~420 按字数自适应，
            // Simple 会把整张图连星饰一起拉变形 → 九宫格有效时走 Sliced，只拉中段。
            Vector4 bd = rt.border;
            banner.type = (bd.x + bd.y + bd.z + bd.w) > 0.01f
                ? Image.Type.Sliced
                : Image.Type.Simple;
            banner.color = Color.white;
            return;
        }
        banner.color = new Color(0.08f, 0.1f, 0.16f, 0.88f);
    }

    static Image CreateImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        return t;
    }
}
