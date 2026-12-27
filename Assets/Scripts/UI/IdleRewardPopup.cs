using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机奖励弹窗（2026-12-19 建，2026-12-25 按参考图重拼独立界面）。
/// <para>【美术】8 张紧裁图走 Resources.Load 路径加载（UI/Art/挂机奖励/），不依赖 prefab 里的 sprite guid；
/// 底框 panel_frame 与时长条 time_bar 走九宫格（spriteBorder 在 meta 里），面板拉高到容纳 2 行道具格。</para>
/// <para>【统一图标框】无品质道具 / 空白道具格走 <see cref="EquipRarityFrame.DefaultIconFrame"/>，
/// 装备 / 徽记等有品质道具走 <see cref="EquipRarityFrame.SpriteOf"/>；
/// 2026-12-27 主人口径：图标框里只放图标；名字排在图标框外下方，数量照邮件附件格格式压在图标框内右下角。</para>
/// <para>【滑动预留】RewardScroll → Viewport(RectMask2D) → Content 节点已在 prefab 补齐，
/// 超过 2 行时 BuildGrid 直接拉高 Content，上下滑动即刻生效。</para>
/// <para>【领取与刷新】只要攒满半小时有奖励即可免费领取（不限次数、不收钻石/看广告）；
/// 领取后重新攒半小时。数值按 <see cref="IdleConfig.DisplayRefreshInterval"/> 间隔刷新。</para>
/// <para>【2026-12-25 双倍领取】只有「领取」「双倍领取」两个按钮（加速领取/快速扫荡已移除）；
/// 双倍只翻道具与货币，装备不翻倍仍发 1 件；当前走钻石（DiamondSpendGate 二次确认），
/// 以后接广告由 AdGateway 双通道自动切换；点空白（DimBg）关闭弹窗。
/// 【2026-12-26】双倍按钮正下方运行时挂一行「钻石图标 ×花费」（数字同源 IdleConfig.DoubleClaimDiamondCost=10）。</para>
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
    const string FrameNode = "Frame";
    const string LabelNode = "Label";
    const string CountNode = "Count";
    const string DimNode = "DimBg";
    const string DoubleCostNode = "DoubleCost";

    const int Cols = 4;                 // 每行 4 个（对齐参考图）
    const float CellW = 112f;
    const float CellH = 124f;           // 图标框 + 框外名字一行，总高不超 ViewportH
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
    float _statusTimer;   // 【2026-12-26】挂机时长/倒计时每秒实时刷新
    float _lastContentH = -1f;   // 上次内容高度：定时刷新重建格子时只在高度变化才把滚动条置顶
    bool _renderedReady;         // 【2026-12-27】上次渲染时宝箱是否已攒满（冷却中清空格子，攒满瞬间自动补渲染）

    /// <summary>实例化弹窗到 parent（页面根），展开根 RT，返回控制器；失败返回 null（已报错）。</summary>
    public static IdleRewardPopup Create(Transform parent)
    {
        // 【2026-12-27】防连点叠窗：同父节点下已有挂机弹窗先销毁旧的再建（Destroy 当帧末生效，旧窗 Update 还会跑一帧，无副作用）
        var old = parent != null ? parent.Find("IdleRewardPopup") : null;
        if (old != null) Destroy(old.gameObject);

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
        _cellTemplate = _panel.Find(CellNode);
        var confirmTf = _panel.Find(ConfirmNode);
        var doubleTf = _panel.Find(DoubleNode);
        var tileTf = _panel.Find(TileNode);
        var scrollTf = _panel.Find(ScrollNode);
        _content = _panel.Find(ContentNode) as RectTransform;
        var hintTf = _panel.Find(HintNode);
        var dimTf = transform.Find(DimNode);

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

        // 【2026-12-27 主人要求「还需多长时间可领放到中间」】提示行原本在奖励区下方（y=-230），
        // 挪到奖励滚动区（RewardScroll）正中，纵向取同一 y（预制体 -55），不写死坐标、不动 prefab。
        var scrollRt = scrollTf as RectTransform;
        var hintRt = _hintText.rectTransform;
        if (scrollRt != null && hintRt != null)
            hintRt.anchoredPosition = new Vector2(hintRt.anchoredPosition.x, scrollRt.anchoredPosition.y);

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

        // 【2026-12-25 主人拍板】未攒满时点空白处关闭（满箱时也可点空白关闭，奖励保留不丢）
        if (dimTf != null)
        {
            var dimBtn = dimTf.GetComponent<Button>() ?? dimTf.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.RemoveAllListeners();
            dimBtn.onClick.AddListener(OnDimClick);
        }
        else
        {
            Debug.LogError("[IdleRewardPopup] 缺节点：DimBg 未找到（点空白关闭不可用，弹窗继续）");
        }

        // 【2026-12-25 主人拍板】双倍领取：当前走钻石（DiamondSpendGate 二次确认），
        // 以后接广告由 AdGateway.Ready 双通道自动切广告；只翻道具/货币，装备不翻倍
        _doubleBtn = doubleTf.GetComponent<Button>() ?? doubleTf.gameObject.AddComponent<Button>();
        _doubleBtn.onClick.RemoveAllListeners();
        _doubleBtn.onClick.AddListener(OnDouble);
        var doubleImg = doubleTf.GetComponent<Image>();
        if (doubleImg != null)
        {
            var colors = _doubleBtn.colors;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.95f);
            _doubleBtn.colors = colors;
            _doubleBtn.targetGraphic = doubleImg;
        }
        // 【2026-12-26 主人拍板】双倍按钮下方挂钻石图标 + ×花费（数字同源 IdleConfig.DoubleClaimDiamondCost）
        BuildDoubleCost(doubleTf.parent, doubleTf as RectTransform);

        RenderCells();
        FitPanel(true);
    }

    /// <summary>
    /// 双倍按钮正下方一行「钻石图标 ×花费」：建在 BtnRow 下与按钮同级（Button 的子级会随按钮置灰/被射线吃掉），
    /// 水平对齐双倍按钮，纵向贴按钮底边下方 26px（面板底边内，不裁切）。
    /// </summary>
    void BuildDoubleCost(Transform btnRow, RectTransform doubleRt)
    {
        if (btnRow == null || doubleRt == null) return;
        var old = btnRow.Find(DoubleCostNode);
        if (old != null) Destroy(old.gameObject);

        var diamond = CommonIconSprites.Load("icon_diamond_blue");
        if (diamond == null)
        {
            Debug.LogError("[IdleRewardPopup] 找不到钻石图标 icon_diamond_blue（双倍花费不显示）");
            return;
        }

        var rowGo = new GameObject(DoubleCostNode, typeof(RectTransform));
        var rowRt = rowGo.GetComponent<RectTransform>();
        rowRt.SetParent(btnRow, false);
        rowRt.anchorMin = rowRt.anchorMax = new Vector2(0.5f, 0.5f);
        rowRt.pivot = new Vector2(0.5f, 0.5f);
        rowRt.sizeDelta = new Vector2(140f, 32f);
        rowRt.anchoredPosition = new Vector2(doubleRt.anchoredPosition.x,
            doubleRt.anchoredPosition.y - doubleRt.sizeDelta.y * 0.5f - 26f);

        var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        var iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.SetParent(rowRt, false);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(28f, 28f);
        iconRt.anchoredPosition = new Vector2(-26f, 0f);
        var iconImg = iconGo.GetComponent<Image>();
        iconImg.sprite = diamond;
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.SetParent(rowRt, false);
        textRt.anchorMin = textRt.anchorMax = new Vector2(0.5f, 0.5f);
        textRt.pivot = new Vector2(0.5f, 0.5f);
        textRt.sizeDelta = new Vector2(80f, 32f);
        textRt.anchoredPosition = new Vector2(16f, 0f);
        var txt = textGo.GetComponent<Text>();
        txt.font = GameFonts.GetChinese();
        if (txt.font == null)
            Debug.LogError("[IdleRewardPopup] 中文字体未就绪（GameFonts.GetChinese() == null），双倍花费数字可能不显示");
        txt.fontSize = 24;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        txt.text = "×" + IdleConfig.DoubleClaimDiamondCost;
        txt.raycastTarget = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
    }

    /// <summary>按路径加载 8 张裁切图（运行时资源一律走 Resources.Load，不依赖 prefab sprite guid）。</summary>
    void LoadArt()
    {
        BindSprite("", "panel_frame", Image.Type.Sliced);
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
        var tf = string.IsNullOrEmpty(nodePath) ? _panel : _panel.Find(nodePath);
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
        // 【2026-12-26 主人口径】挂机时长与倒计时每秒实时走（不重建格子）
        // 【2026-12-27】冷却→攒满 / 攒满→已领 的状态翻转当秒就重渲染：攒满瞬间奖励格自动出现，不用等 10 秒刷新
        _statusTimer += Time.unscaledDeltaTime;
        if (_statusTimer >= 1f)
        {
            _statusTimer -= 1f;
            if (IdleChestSystem.HasReward != _renderedReady) RenderCells();
            else RefreshStatus();
        }
        // 道具列表仍每隔 DisplayRefreshInterval 才重刷一次（开面板时已渲染一次）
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
        // 【2026-12-27 主人要求「弹窗整体大点」】去掉 12-26 的 0.8 整体缩小系数，回到按屏幕等比自适应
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

    /// <summary>点空白处（DimBg）关闭弹窗，不领奖也不清进度。</summary>
    void OnDimClick()
    {
        Destroy(gameObject);
    }

    /// <summary>
    /// 【2026-12-25 主人拍板】双倍领取：只翻道具与货币（金币/经验/钻石/天赋石/徽记），
    /// 装备不翻倍仍发 1 件；主线任务计数只计 1 次。
    /// 双通道口径（2026-11-25）：AdGateway.Ready → 先走广告免费；否则走钻石确认门（当前口径）。
    /// </summary>
    void OnDouble()
    {
        if (!IdleChestSystem.HasReward)
        {
            RenderCells();
            return;
        }

        if (AdGateway.Ready)
        {
            AdGateway.TryWatch(AdGateway.PlacementIdleDouble, ok =>
            {
                if (!ok)
                {
                    if (this != null) UIManager.Instance?.ShowToast("激励未完成，未翻倍", true);
                    return;
                }
                FinishClaim(IdleChestSystem.ClaimDoubleByAd());
            });
            return;
        }

        // 所有花钻石的地方必须过二次确认门（余额不足门内直接 Toast，不弹窗）
        DiamondSpendGate.Request("双倍领取", "本次挂机奖励的道具与货币翻倍（装备不翻倍，仍发 1 件）。",
            IdleConfig.DoubleClaimDiamondCost,
            () => FinishClaim(IdleChestSystem.ClaimDouble()),
            "双倍领取");
    }

    /// <summary>双倍领取回调收尾：成功关弹窗，失败（满箱被别处领掉等）原地重刷。</summary>
    void FinishClaim(IdleChestSystem.ClaimResult result)
    {
        if (this == null) return;
        if (result != null)
        {
            Destroy(gameObject);
            return;
        }
        RenderCells();
    }

    /// <summary>
    /// 奖励条目（图标 + 名字 + 数量 + 图标框），供 RenderCells / BuildGrid 共用。
    /// 【2026-12-27 主人口径】图标框里只有图标；名字与数量分两行排在图标框外下方（不压在框里）。
    /// frameSprite=null 表示无品质道具 → 走 DefaultIconFrame()；有品质道具传 EquipRarityFrame.SpriteOf(rarity)。
    /// </summary>
    class RewardItem
    {
        public Sprite icon;
        public string name;
        public string count;
        public Sprite frameSprite;
        public RewardItem(Sprite icon, string name, string count = "", Sprite frameSprite = null)
        {
            this.icon = icon;
            this.name = name;
            this.count = count;
            this.frameSprite = frameSprite;
        }
    }
}
