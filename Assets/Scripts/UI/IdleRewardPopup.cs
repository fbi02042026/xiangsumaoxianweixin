using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机奖励弹窗（2026-12-19 建，2026-12-25 按参考图重拼独立界面）。
/// <para>【美术】8 张紧裁图走 Resources.Load 路径加载（UI/Art/挂机奖励/），不依赖 prefab 里的 sprite guid；
/// 底框 panel_frame 与时长条 time_bar 走九宫格（spriteBorder 在 meta 里），面板拉高到容纳 2 行道具格。</para>
/// <para>【统一品质框】所有道具格底框走 <see cref="EquipRarityFrame.SpriteOf"/> 唯一出口，不另造第二套道具框。</para>
/// <para>【滑动预留】RewardScroll → Viewport(RectMask2D) → Content 节点已在 prefab 补齐，
/// 超过 2 行时 BuildGrid 直接拉高 Content，上下滑动即刻生效。</para>
/// <para>【领取与刷新】只要攒满半小时有奖励即可免费领取（不限次数、不收钻石/看广告）；
/// 领取后重新攒半小时。数值按 <see cref="IdleConfig.DisplayRefreshInterval"/> 间隔刷新。</para>
/// <para>缺节点/缺资源只 LogError 不兜底（项目口径）。</para>
/// </summary>
public partial class IdleRewardPopup : MonoBehaviour
{
    const string PrefabPath = "Prefabs/UI/挂机奖励Popup";
    const string ArtDir = "UI/Art/挂机奖励/";
    const string PanelNode = "Panel";
    const string CellNode = "RewardScroll/Viewport/Content/CellTemplate";
    const string ConfirmNode = "BtnRow/ConfirmBtn";
    const string DoubleNode = "BtnRow/DoubleBtn";
    const string TileNode = "Tile";
    const string ScrollNode = "RewardScroll";
    const string ContentNode = "RewardScroll/Viewport/Content";
    const string HintNode = "HintText";
    const string IconNode = "Icon";
    const string LabelNode = "Label";

    const int Cols = 4;                 // 每行 4 个（对齐参考图）
    const float CellW = 112f;
    const float CellH = 112f;
    const float GapX = 14f;
    const float GapY = 18f;
    const float ViewportH = 300f;
    const float PanelW = 640f;          // 面板基准宽（中心锚）
    const float PanelH = 860f;          // 面板基准高（拉高容纳 2 行）
    const float VisualTop = 629f;       // 宝箱顶相对面板中心（FitPanel 避让用）
    const float VisualBottom = 430f;    // 面板底相对面板中心
    const float PanelMaxWidthRatio = 0.94f;
    const float PanelMaxHeightRatio = 0.90f;
    const float PanelMaxScale = 1.25f;

    RectTransform _rootRt;
    RectTransform _panel;
    Transform _cellTemplate;
    RectTransform _content;
    ScrollRect _scroll;
    Button _confirmBtn;
    Button _doubleBtn;
    Text _confirmLabel;
    Text _timeText;
    Text _hintText;
    Image _confirmImg;
    float _lastScreenW = -1f;
    float _lastScreenH = -1f;
    float _refreshTimer;

    /// <summary>实例化弹窗到 parent（页面根），展开根 RT，返回控制器；失败返回 null（已报错）。</summary>
    public static IdleRewardPopup Create(Transform parent)
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[IdleRewardPopup] 找不到 prefab：" + PrefabPath + "（Resources/Prefabs/UI/）");
            return null;
        }

        var go = Instantiate(prefab, parent, false);
        go.name = "IdleRewardPopup";
        var rt = go.transform as RectTransform;
        if (rt == null)
        {
            Debug.LogError("[IdleRewardPopup] prefab 根节点不是 RectTransform，弹窗无效");
            Destroy(go);
            return null;
        }
        rt.localScale = Vector3.one;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;

        var popup = go.GetComponent<IdleRewardPopup>();
        if (popup == null) popup = go.AddComponent<IdleRewardPopup>();
        popup.Build();
        return popup;
    }

    void Build()
    {
        _rootRt = transform as RectTransform;
        _panel = transform.Find(PanelNode) as RectTransform;
        _cellTemplate = transform.Find(CellNode);
        var confirmTf = transform.Find(ConfirmNode);
        var doubleTf = transform.Find(DoubleNode);
        var tileTf = transform.Find(TileNode);
        var scrollTf = transform.Find(ScrollNode);
        _content = transform.Find(ContentNode) as RectTransform;
        var hintTf = transform.Find(HintNode);

        if (_panel == null || _cellTemplate == null || confirmTf == null || doubleTf == null ||
            tileTf == null || scrollTf == null || _content == null || hintTf == null)
        {
            Debug.LogError("[IdleRewardPopup] 缺节点：Panel/CellTemplate/BtnRow/Tile/RewardScroll/Content/HintText 未找到（prefab=" +
                           PrefabPath + " 弹窗关闭，不兜底）");
            Destroy(gameObject);
            return;
        }

        _scroll = scrollTf.GetComponent<ScrollRect>();
        _hintText = hintTf.GetComponent<Text>();
        _timeText = tileTf.Find("TimeText")?.GetComponent<Text>();
        if (_scroll == null || _hintText == null || _timeText == null)
        {
            Debug.LogError("[IdleRewardPopup] 缺组件：ScrollRect/HintText/TimeText（弹窗关闭，不兜底）");
            Destroy(gameObject);
            return;
        }

        LoadArt();

        _confirmBtn = confirmTf.GetComponent<Button>() ?? confirmTf.gameObject.AddComponent<Button>();
        _confirmBtn.onClick.RemoveAllListeners();
        _confirmBtn.onClick.AddListener(OnConfirm);
        _confirmLabel = confirmTf.GetComponentInChildren<Text>(true);
        _confirmImg = confirmTf.GetComponent<Image>();
        if (_confirmImg != null)
        {
            var colors = _confirmBtn.colors;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.95f);
            _confirmBtn.colors = colors;
            _confirmBtn.targetGraphic = _confirmImg;
        }

        // 双倍领取按钮：UI 已按参考图就位，业务逻辑尚未接入，保持无点击监听
        _doubleBtn = doubleTf.GetComponent<Button>() ?? doubleTf.gameObject.AddComponent<Button>();
        var doubleImg = doubleTf.GetComponent<Image>();
        if (doubleImg != null)
        {
            var colors = _doubleBtn.colors;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.95f);
            _doubleBtn.colors = colors;
            _doubleBtn.targetGraphic = doubleImg;
        }

        RenderCells();
        FitPanel(true);
    }

    /// <summary>按路径加载 8 张裁切图（运行时资源一律走 Resources.Load，不依赖 prefab sprite guid）。</summary>
    void LoadArt()
    {
        BindSprite("Panel", "panel_frame", Image.Type.Sliced);
        BindSprite("ChestArt", "chest_top", Image.Type.Simple);
        BindSprite("TitleBanner", "title_banner", Image.Type.Simple);
        BindSprite("TitleArt", "title_text", Image.Type.Simple);
        BindSprite("Tile", "time_bar", Image.Type.Sliced);
        BindSprite("Tile/ClockIcon", "clock_icon", Image.Type.Simple);
        BindSprite("BtnRow/ConfirmBtn", "btn_claim", Image.Type.Simple);
        BindSprite("BtnRow/DoubleBtn", "btn_double", Image.Type.Simple);
    }

    void BindSprite(string nodePath, string fileName, Image.Type type)
    {
        var tf = _panel.Find(nodePath);
        var img = tf != null ? tf.GetComponent<Image>() : null;
        var sp = Resources.Load<Sprite>(ArtDir + fileName);
        if (sp == null)
        {
            Debug.LogError("[IdleRewardPopup] 找不到美术资源：" + ArtDir + fileName);
            return;
        }
        if (img == null)
        {
            Debug.LogError("[IdleRewardPopup] 节点缺 Image：" + nodePath);
            return;
        }
        img.sprite = sp;
        img.type = type;
        img.color = Color.white;
    }

    void Update()
    {
        FitPanel(false);
        // 面板数值不总是涨：每隔 DisplayRefreshInterval 才重刷一次（开面板时已渲染一次）
        _refreshTimer += Time.unscaledDeltaTime;
        if (_refreshTimer >= IdleConfig.DisplayRefreshInterval)
        {
            _refreshTimer = 0f;
            RenderCells();
            FitPanel(true);
        }
    }

    /// <summary>面板按屏幕尺寸等比自适应，含顶部宝箱美术避让，不裁切不越屏。</summary>
    void FitPanel(bool force)
    {
        if (_panel == null || _rootRt == null) return;
        float screenW = _rootRt.rect.width > 10f ? _rootRt.rect.width : GameConfig.DESIGN_WIDTH;
        float screenH = _rootRt.rect.height > 10f ? _rootRt.rect.height : GameConfig.DESIGN_HEIGHT;
        if (!force && Mathf.Abs(screenW - _lastScreenW) < 0.5f && Mathf.Abs(screenH - _lastScreenH) < 0.5f)
            return;
        _lastScreenW = screenW;
        _lastScreenH = screenH;

        float visualH = VisualTop + VisualBottom;
        float k = Mathf.Min(PanelMaxScale,
            (screenW * PanelMaxWidthRatio) / PanelW,
            (screenH * PanelMaxHeightRatio) / visualH);
        _panel.localScale = new Vector3(k, k, 1f);
        // 宝箱顶不越上沿；面板底不越下沿
        float maxOffsetY = screenH * 0.5f - 24f - VisualTop * k;
        float minOffsetY = -screenH * 0.5f + 24f + VisualBottom * k;
        float offsetY = Mathf.Clamp(Mathf.Min(0f, maxOffsetY), minOffsetY, maxOffsetY);
        _panel.anchoredPosition = new Vector2(0f, offsetY);
    }

    void OnConfirm()
    {
        // 【2026-12-25 主人拍板】只要攒满半小时有奖励就可以免费领取；领取后重新攒半小时。
        // 不限制次数、不收钻石、不看广告（旧三段收费口径停用，常量保留不删）。
        var result = IdleChestSystem.Claim();
        if (result != null)
        {
            Destroy(gameObject);
            return;
        }
        RenderCells();
    }

    /// <summary>奖励条目（图标 + 文案 + 统一品质框档位），供 RenderCells / BuildGrid 共用。</summary>
    class RewardItem
    {
        public Sprite icon;
        public string label;
        public Rarity frame;
        public RewardItem(Sprite icon, string label, Rarity frame = Rarity.Common)
        {
            this.icon = icon;
            this.label = label;
            this.frame = frame;
        }
    }
}
