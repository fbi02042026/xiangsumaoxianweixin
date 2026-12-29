using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险日志三期运行时面板：里程商店（碎片合成 2026-11-13 整体下线，代码保留便于回退）。
/// 2026-10-19 正式化：木质描边弹窗 + 全屏遮罩 + 右上角关闭，
/// 修复旧版行数溢出面板、关闭按钮落在面板外的问题。
/// 2026-10-19 预制体化：运行时只实例化预制体并按节点名绑定，缺预制体直接报错
/// （不做代码兜底，出错要能看见）。
/// 2026-10-20 主人手工改版商品行：Row_i 下 = Icon（物品图标）/ 兑换（点击兑换的按钮）/
/// 兑换/次数（可领次数/总次数，领完或点数不足置灰），Label 只写名称+点数。
/// 2026-10-20 主人拍板：8 个 UI 预制体一键生成脚本全部删除，本预制体以磁盘手工版为唯一真源，
/// 改版直接改 Assets/Resources/Prefabs/Town/AdventureLogPhase3Panel.prefab。
/// 2026-10-21 主人拍板：里程商店上架遗忘药水后条目超预制体 6 行 → 行池化（超出克隆 Row_0 模板，
/// 行池 _rowPool + 平行 List 下标对齐）；打开商店/合成滚回顶部，ScrollRect 开惯性滚动（Clamped 不变）。
/// 2026-10-24 主人拍板：三期面板竖屏适配（ApplyPanelFit）——更瘦屏窗体整体等比放大并夹在屏内不触边，
/// renwu 随屏幕拉伸左移/右移；Inner 内节点随窗体整体缩放，行滑动列表除外（RowScroll 反缩放，
/// 行/文字保持设计尺寸，视口高度随面板比例向下撑满多露几行）；商品名按稀有度变色（ShopItemLabelColor）。
/// 2026-10-26 主人拍板：物品行随边框一起放大缩小（删 RowScroll 反缩放）；左侧人物改锚面板左沿适配
/// （面板夹屏左移时人物同步跟移，不再被弹窗盖住）；放大上限锁 ~10%；暮火之杖行保留、只去掉
/// 「Lv2里程奖励」那句字；商店列表新增盾/弓武器里程奖励（AdventureLogMileage.WeaponMilestones，
/// 攒够累计点数领一次、直接穿上，名字带稀有前缀）。
/// </summary>
public partial class AdventureLogPhase3Panel : MonoBehaviour
{
    // Craft：2026-11-13 碎片合成整体下线后停用，枚举值保留便于回退。
    enum Mode { None, Craft, Shop }

    public const string PrefabResPath = "Prefabs/Town/AdventureLogPhase3Panel";

    // ===== 节点名（预制体与代码按名字对齐；改 prefab 节点名会断绑定，Console 会报缺哪个） =====
    public const string RootName = "Phase3Root";
    public const string BarName = "Phase3Bar";
    public const string DimName = "bg";   // 2026-10-20 主人手工改版：原 Phase3Dim 改名 bg
    public const string PanelName = "Phase3Panel";
    public const string InnerName = "Inner";
    public const string TitleName = "Title";
    public const string BodyName = "Body";
    public const string CraftBtnName = "Btn_Craft";
    public const string ShopBtnName = "Btn_Shop";
    public const string CloseXName = "CloseX";
    public const string IconName = "Icon";
    public const string ExchangeName = "ExchangeBtn";
    public const string CountName = "CountText";
    public const string RenwuName = "renwu";
    public static string RowName(int i) => "Row_" + i;

    AdventureLogUI _host;
    GameObject _bar;
    GameObject _dim;
    GameObject _panel;
    GameObject _renwu;   // 预制体根下的装饰人物，跟着面板一起显隐（不接管就会常驻盖住日志标签）
    Text _title;
    Text _body;
    Image _shopMileageIcon;   // 【2026-11-29】顶部点数后的里程图标（运行时挂 Body 下，不改 prefab）
    Mode _mode;
    readonly GameObject[] _rows = new GameObject[6];   // 预制体手工排版的 6 行（Row_0 兼行池化克隆模板）
    readonly List<GameObject> _rowPool = new List<GameObject>(); // 2026-10-21 行池化：行池（含克隆行），下标与各平行 List 对齐
    readonly List<Button> _exchangeBtns = new List<Button>();   // 兑换按钮（挂在兑换节点上，点击才兑换）
    readonly List<Text> _actionLabels = new List<Text>();       // Label：只写名称 + 消耗点数
    readonly List<Text> _countTexts = new List<Text>();         // 次数：本周可领次数/总次数
    readonly List<Image> _icons = new List<Image>();            // Icon：物品图标
    /// <summary>每行当前展示的条目（2026-11-07 图标信息框用；与 _rowPool 下标一一对应，重排后由 FillShopRow 刷新）。</summary>
    readonly List<ShopEntry> _rowEntries = new List<ShopEntry>();
    readonly List<Color> _countBaseColors = new List<Color>();  // 次数文字原色（置灰后恢复用）
    readonly List<Image> _exchangeImgs = new List<Image>();     // 兑换钮底图（2026-10-20 主人拍板：点数不足/限购完显式置灰用）
    readonly List<Color> _exchangeBaseColors = new List<Color>(); // 兑换钮底图原色（置灰后恢复用）
    RectTransform _listContent;                        // 行滑动列表的 Content（运行时动态套 ScrollRect，不动预制体）
    Transform _inner;                                  // 2026-10-21 行池化：Inner 引用（BuildRowScroll 前克隆行的挂靠点）
    ScrollRect _rowScroll;                             // 2026-10-21 行池化：行列表 ScrollRect（每次打开滚回顶部用）
    bool _missingLogged;

    // ===== 商店三分区页签（2026-11-29 主人拍板）=====
    // 0=里程 / 1=金币 / 2=钻石；金币/钻石分区商品数据未定义，先给空态提示，页签可切、框架成立。
    enum ShopTab { Mile = 0, Gold = 1, Diamond = 2 }
    ShopTab _shopTab = ShopTab.Mile;
    readonly Image[] _tabImgs = new Image[3];
    readonly Text[] _tabLabels = new Text[3];
    Sprite _tabOn;                                     // QuestTabOn（56 字符 guid → 走 Resources 路径加载）
    Sprite _tabOff;                                    // QuestTabOff
    GameObject _emptyHint;                             // 金币/钻石分区空态提示（运行时建，不改预制体）

    // ===== 配色（RefreshPanel 运行时用；构建用常量已随一键生成脚本删除） =====
    static readonly Color CreamColor = new Color(0.93f, 0.87f, 0.72f, 1f);      // 正文米白
    static readonly Color PriceColorHex = new Color32(232, 200, 134, 255);      // 价格亮金
    static readonly Color DisabledColor = new Color(0.55f, 0.50f, 0.44f, 1f);   // 置灰

    // ===== 手工预制体行几何（与磁盘预制体实测对齐，勿按旧构建常量猜） =====
    // 行宽 414 / 行高 83 / 步距 70；Row_0 顶边 Inner 本地 y=-7.5（2026-10-20 主人拍板：商品行累计上移 30）。
    // 2026-11-01 主人报「滑动列表超出框体」：视口底边 -460 实测压在面板底框边饰上沿，
    // 行滚到底会顶进金色边框 → 上收到 -430（行区裁切线留出与底框的间距）。
    const float HandRowH = 83f;
    const float HandRowStep = 70f;
    // 【2026-11-29 主人拍板「里程商店分成里程/金币/钻石三个分区」】视口顶由 -7.5 下移到 -55：
    // 腾出 y=-5~-45 放三个页签（预制体 Tab_Mile/Tab_Gold/Tab_Diamond，中心 y=-25、高 40）；
    // 行位置仍由 BuildRowScroll 相对 Content 顶排布，自动跟着下移，不动任何行 prefab 坐标。
    const float ListViewportTopY = -55f;
    const float ListViewportBottomY = -430f;
    const float ListViewportW = 424f;

    /// <summary>行内文字统一字号（2026-11-01 主人要求「购买按钮的字小一号，字的大小不一样 统一下」）：
    /// 预制体里按钮字 22、Label 多数 20、Row_5 Label 15，三档不齐 → 行内 Label 与按钮字一律 20。
    /// 代码侧统一（ prefab 由主人自己改，这里运行时归一，克隆行走同一绑定出口自动生效）。</summary>
    const int RowTextFontSize = 20;

    // ===== 竖屏整体放大（2026-10-24 主人拍板；预制体设计几何实测值，勿改） =====
    // Phase3Panel 464×932.6 @(121,0)；renwu 496×1024 @(-182,0)（设计稿 720×1280 坐标）。
    // 2026-10-24 晚主人拍板：面板整体缩窄 500→464（只比商品行区宽一点，多露出左侧装饰人物），
    // 右缘保持设计 353 不动（x=353-464/2=121），hengtiao/Title/CloseX/6 行兑换钮随边框同步内收。
    const float PanelDesignW = 464f;
    const float PanelDesignH = 932.6f;
    const float PanelDesignX = 121f;
    const float RenwuDesignX = -182f;
    /// <summary>设计稿里人物中心相对面板左沿的距离（-182-(121-232)=-71，负=在左沿左侧）。
    /// 2026-10-26 主人拍板：人物锚定弹窗左沿适配，面板夹屏左移时人物同步跟移。</summary>
    const float RenwuOffsetFromPanelLeft = RenwuDesignX - (PanelDesignX - PanelDesignW * 0.5f);
    const float FitEdgeMargin = 8f;   // 放大后面板距屏幕边缘最小间距（不触屏；标准屏保持设计原距 7px 不动）
    // 2026-10-26 主人拍板：放大上限锁 ~10%（原 1.25 太大，弹窗过大把左侧人物挤出屏幕太多）
    const float MaxFitScale = 1.10f;

    public static AdventureLogPhase3Panel Ensure(AdventureLogUI host)
    {
        if (host == null) return null;
        var existing = host.GetComponent<AdventureLogPhase3Panel>();
        if (existing != null)
        {
            existing._host = host;
            existing.EnsureUi();
            return existing;
        }
        var p = host.gameObject.AddComponent<AdventureLogPhase3Panel>();
        p._host = host;
        p.EnsureUi();
        return p;
    }

    public void SetVisibleForTab(bool worldOrAch)
    {
        EnsureUi();
        // 2026-10-20 主人拍板：底部入口条整条撤掉，里程商店唯一入口 = 侧栏左下角 Emblem。
        // 手工改版预制体已物理删除该节点，代码仅在节点存在时兜底隐藏（兼容旧版预制体）。
        if (_bar != null) _bar.SetActive(false);
        if (!worldOrAch && _panel != null)
        {
            _mode = Mode.None;
            _panel.SetActive(false);
            if (_dim != null) _dim.SetActive(false);
            if (_renwu != null) _renwu.SetActive(false);
        }
    }

    /// <summary>运行时：只从预制体实例化，不代码构建（唯一路径）。</summary>
    void EnsureUi()
    {
        if (_panel != null) return;   // 已实例化过（Phase3Bar 可选可空，不能用它做构建标记）
        var prefab = Resources.Load<GameObject>(PrefabResPath);
        if (prefab == null)
        {
            if (!_missingLogged)
            {
                _missingLogged = true;
                Debug.LogError($"[Phase3Panel] 缺少预制体 Assets/Resources/{PrefabResPath}.prefab —— 请执行 Tools → UI → 生成三期面板预制体");
            }
            return;
        }
        var canvas = _host != null ? _host.transform : transform;
        var root = Instantiate(prefab, canvas, false);
        root.name = RootName;
        // 统一画布设置：Screen Space - Camera + UI 相机 + 720×1280 缩放 + GraphicRaycaster，
        // 嵌套 Canvas overrideSorting 抬到城镇弹窗档（与商店/酒馆弹窗同层）
        var rootCanvas = root.GetComponent<Canvas>();
        if (rootCanvas != null)
            UICanvasSetup.ApplyPopup(rootCanvas, GameConfig.UiSort.TownPopup);
        else
            Debug.LogError("[Phase3Panel] 预制体根缺 Canvas 组件，请重新生成预制体");
        WireRefs(root.transform);
        if (_bar != null) _bar.SetActive(false);
        _dim.SetActive(false);
        _panel.SetActive(false);
        if (_renwu != null) _renwu.SetActive(false);
    }

    void WireRefs(Transform root)
    {
        // 2026-10-20 手工改版预制体已把底部入口条 Phase3Bar（含 Btn_Craft/Btn_Shop）整条删掉，
        // 里程商店唯一入口 = 侧栏左下角 Emblem。这里改为可选查找，缺节点不再报错。
        _bar = root.Find(BarName)?.gameObject;
        _dim = FindReq(root, DimName);
        _panel = FindReq(root, PanelName);
        _renwu = root.Find(RenwuName)?.gameObject;   // 装饰人物，可选节点
        if (_dim == null || _panel == null) return;

        if (_bar != null)
        {
            BindButton(_bar.transform, CraftBtnName, OpenCraft);
            BindButton(_bar.transform, ShopBtnName, OpenShop);
            // 2026-10-20 主人拍板：碎片合成入口先撤，只留里程商店（Emblem 徽记另接商店入口）。
            var craftBtn = _bar.transform.Find(CraftBtnName);
            if (craftBtn != null)
                craftBtn.gameObject.SetActive(false);
        }

        var dimBtn = _dim.GetComponent<Button>();
        if (dimBtn != null)
        {
            // 【2026-11-13 主人拍板】点四周（暗幕）不再关闭本面板，只点 CloseX 关闭。
            // RemoveAllListeners 保留：连预制体里可能自带的持久监听一起清掉，保证点暗幕零反应。
            dimBtn.onClick.RemoveAllListeners();
            // dimBtn.onClick.AddListener(ClosePanel);
        }

        var inner = _panel.transform.Find(InnerName);
        _inner = inner;   // 2026-10-21 行池化：BuildRowScroll 还没跑时，克隆行先挂 Inner
        _title = inner != null ? inner.Find(TitleName)?.GetComponent<Text>() : null;
        _body = inner != null ? inner.Find(BodyName)?.GetComponent<Text>() : null;
        if (_title == null) Debug.LogError($"[Phase3Panel] 预制体缺节点 {PanelName}/{InnerName}/{TitleName}（Text）");
        if (_body == null) Debug.LogError($"[Phase3Panel] 预制体缺节点 {PanelName}/{InnerName}/{BodyName}（Text）");

        for (int i = 0; i < 6; i++)
        {
            var row = inner != null ? inner.Find(RowName(i)) : null;
            if (row == null)
            {
                Debug.LogError($"[Phase3Panel] 预制体缺节点 {PanelName}/{InnerName}/{RowName(i)}");
                continue;
            }
            _rows[i] = row.gameObject;
            _rowPool.Add(row.gameObject);   // 2026-10-21 行池化：预制体 6 行进池，之后统一走 _rowPool
            BindRowNodes(i, _rows[i]);
        }

        BindButton(inner, CloseXName, ClosePanel);
        BindShopTabs(inner);
        BuildRowScroll(inner);
        GameFonts.ApplyToHierarchy(root);
        ForcePanelOpaque();   // 2026-10-20 主人拍板：打开必须全不透明，实例化时先拉一遍
        ApplyPanelFit();      // 2026-10-24 主人拍板：实例化即套竖屏放大适配
    }

    // =====================================================================
    // 商店三分区页签（2026-11-29 主人拍板「里程商店分成里程/金币/钻石三个分区」）
    // 预制体只放 Image + Label（56 字符 guid 贴图不写进 prefab），Button 运行时补，
    // 贴图按工程既定口径走 Resources 路径加载，选中/未选中切 QuestTabOn/Off。
    // =====================================================================

    void BindShopTabs(Transform inner)
    {
        if (inner == null) return;
        _tabOn = Resources.Load<Sprite>("UI/Quest/QuestTabOn");
        _tabOff = Resources.Load<Sprite>("UI/Quest/QuestTabOff");
        if (_tabOn == null || _tabOff == null)
            Debug.LogError("[Phase3Panel] 页签贴图缺失：UI/Quest/QuestTabOn / QuestTabOff");

        string[] names = { "Tab_Mile", "Tab_Gold", "Tab_Diamond" };
        // 【2026-11-29 主人拍板】三页签各挂红点：里程=有可买；金币/钻石=仅「还能看广告领补给」。
        // 键与判定见 RedDot.ShopTabMile/Gold/Diamond 与 RefreshShopTabRedDots（唯一出口）。
        string[] redDotKeys = { RedDot.ShopTabMile, RedDot.ShopTabGold, RedDot.ShopTabDiamond };
        for (int i = 0; i < names.Length; i++)
        {
            var t = inner.Find(names[i]);
            if (t == null)
            {
                Debug.LogError($"[Phase3Panel] 预制体缺页签节点 Inner/{names[i]}");
                continue;
            }
            _tabImgs[i] = t.GetComponent<Image>();
            _tabLabels[i] = t.Find("Label")?.GetComponent<Text>();
            var btn = t.GetComponent<Button>() ?? t.gameObject.AddComponent<Button>();
            btn.targetGraphic = _tabImgs[i];
            btn.transition = Selectable.Transition.None;   // 选中态由 RefreshTabVisuals 换图控制，不用 Button 默认 tint
            int idx = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnShopTab(idx));
            RedDot.Bind(t, redDotKeys[i]);   // 页签右上角红点（运行时建，不改预制体）
        }
        // 🔴 必须在这里就刷一次选中/未选中贴图：prefab 里不存 56 字符 guid 的图，
        // 不刷则首次打开三页签是空白，点一下才出图（2026-11-29 主人报「一开始三个标签图片不见」）。
        RefreshTabVisuals();
        RefreshShopTabRedDots();
    }

    /// <summary>
    /// 【2026-11-29 主人拍板 · 唯一出口】三页签红点刷新：
    /// · 里程页签 = 里程店有任意商品现在买得起且本周有余量（含每日礼物 / 三把武器可进化）
    /// · 金币页签 = 还能**看广告**领金币（免费档不算；广告未接入不亮）
    /// · 钻石页签 = 还能**看广告**领钻石（广告未接入不亮）
    /// 打开商店、切页签、购买后都调本函数；RedDot.RefreshCommon 也转调这里，保证入口红点同步。
    /// </summary>
    public static void RefreshShopTabRedDots()
    {
        RedDot.Set(RedDot.ShopTabMile, AdventureLogMileageShop.HasAnyPurchasable());
        RedDot.Set(RedDot.ShopTabGold, AdventureLogCurrencyShop.CanClaimGoldAd());
        RedDot.Set(RedDot.ShopTabDiamond, AdventureLogCurrencyShop.CanClaimDiamondAd());
    }

    /// <summary>
    /// 【2026-11-29 主人「里面的物品也加上红点」】商品行红点唯一出口。
    /// 键按行号固定（shop.row.N）——行池复用、切分区会重填，所以每次填行都重算该行开关，
    /// 不用「每店每件一个键」，避免键无限膨胀与切店残留。
    /// 🔴 行池扩容用 Instantiate(Row_0) 克隆，会把 Row_0 的红点连 key 一起拷过来——
    /// 这里必须「改键复用」而不是再 Bind 一个，否则同一行出现两个红点、还跟着别人的开关亮。
    /// </summary>
    void SetRowRedDot(int rowIdx, bool on)
    {
        if (rowIdx < 0 || rowIdx >= _icons.Count || _icons[rowIdx] == null) return;
        string key = RowRedDotKey(rowIdx);
        var icon = _icons[rowIdx].transform;
        var dot = icon.GetComponentInChildren<UIRedDot>(true);
        if (dot == null)
        {
            RedDot.Bind(icon, key, new Vector2(-6f, -6f));
        }
        else if (dot.key != key)
        {
            RedDot.Unregister(dot);   // 先退掉旧键（克隆带来的源行键），再按本行键登记
            dot.key = key;
            RedDot.Register(dot);
        }
        RedDot.Set(key, on);
    }

    static string RowRedDotKey(int rowIdx) => RedDot.ShopRowPrefix + rowIdx;

    /// <summary>切分区：只换状态 + 整面板重刷；里程页原逻辑一行不动。</summary>
    void OnShopTab(int index)
    {
        if (index < 0 || index > 2) return;
        _shopTab = (ShopTab)index;
        RefreshTabVisuals();
        RefreshPanel(true);
        _host?.RefreshAfterPhase3();
    }

    /// <summary>页签选中态：选中=QuestTabOn + 亮金字；未选中=QuestTabOff + 米白字。</summary>
    void RefreshTabVisuals()
    {
        int cur = (int)_shopTab;
        for (int i = 0; i < _tabImgs.Length; i++)
        {
            if (_tabImgs[i] != null && _tabOn != null && _tabOff != null)
                _tabImgs[i].sprite = i == cur ? _tabOn : _tabOff;
            if (_tabLabels[i] != null)
                _tabLabels[i].color = i == cur ? PriceColorHex : CreamColor;
        }
    }

    /// <summary>金币/钻石分区尚未上架商品的空态提示（运行时建一次，位置跟随视口）。</summary>
    void EnsureEmptyHint()
    {
        if (_emptyHint != null || _inner == null) return;
        var go = new GameObject("ShopEmptyHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(_inner, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, (ListViewportTopY + ListViewportBottomY) * 0.5f);
        rt.sizeDelta = new Vector2(ListViewportW, 90f);
        var txt = go.GetComponent<Text>();
        // 空态在 WireRefs 的 GameFonts.ApplyToHierarchy 之后才建，这里从 Body 继承已就绪的工程字体
        txt.font = _body != null ? _body.font : null;
        txt.fontSize = 22;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = CreamColor;
        txt.raycastTarget = false;
        _emptyHint = go;
    }

    /// <summary>
    /// 行内绑定（2026-10-21 行池化重构：从 WireRefs 原样抽出，逻辑一行未改；
    /// 预制体 6 行与 EnsureRowCount 克隆行共用同一绑定路径）。
    /// </summary>
    void BindRowNodes(int i, GameObject row)
    {
        // 平行 List 先补齐到下标 i：缺节点的行（提前 return）也要占位，
        // 保证 _rowPool[i] ↔ _actionLabels[i] ↔ _exchangeBtns[i] … 始终一一对应
        PadRowList(_actionLabels, i);
        PadRowList(_icons, i);
        PadRowList(_exchangeImgs, i);
        PadRowList(_exchangeBaseColors, i);
        PadRowList(_exchangeBtns, i);
        PadRowList(_countTexts, i);
        PadRowList(_countBaseColors, i);

        _actionLabels[i] = row.transform.Find("Label")?.GetComponent<Text>();
        _icons[i] = row.transform.Find(IconName)?.GetComponent<Image>();
        if (_actionLabels[i] == null)
            Debug.LogError($"[Phase3Panel] 节点 {RowName(i)} 缺子节点 Label（Text）");
        else
            _actionLabels[i].fontSize = RowTextFontSize;   // 2026-11-01 主人要求：行文字统一 20（Row_5 原是 15）

        // 兑换节点：点击兑换的按钮（预制体若没挂 Button，运行时补一个并指向自身底图）
        var ex = row.transform.Find(ExchangeName);
        if (ex == null)
        {
            Debug.LogError($"[Phase3Panel] 节点 {RowName(i)} 缺子节点 {ExchangeName}");
            return;
        }
        var exImg = ex.GetComponent<Image>();
        if (exImg != null) exImg.raycastTarget = true;
        var exBtn = ex.GetComponent<Button>();
        if (exBtn == null)
        {
            exBtn = ex.gameObject.AddComponent<Button>();
            exBtn.targetGraphic = exImg;
        }
        // 2026-10-20 主人拍板：兑换钮不可用时要「明确变灰」——Unity 默认禁用色是半透明变淡，
        // 不够直观。改为：禁用态不叠 tint（disabledColor 白），由代码给底图上实心灰（SetExchangeState）。
        var exColors = exBtn.colors;
        exColors.disabledColor = Color.white;
        exBtn.colors = exColors;
        if (exImg != null)
        {
            _exchangeImgs[i] = exImg;
            _exchangeBaseColors[i] = exImg.color;
        }
        exBtn.onClick.RemoveAllListeners();
        _exchangeBtns[i] = exBtn;

        var cnt = ex.Find(CountName);
        _countTexts[i] = cnt != null ? cnt.GetComponent<Text>() : null;
        if (_countTexts[i] != null)
        {
            _countBaseColors[i] = _countTexts[i].color;
            // 2026-11-01 主人要求「购买按钮的字小一号」：22 → 20，与行内 Label 同号
            _countTexts[i].fontSize = RowTextFontSize;
            // 「已领取/已兑完」3 字在 60 宽文本框正好顶满，防换行被竖向裁掉（居中对齐不会偏位）
            _countTexts[i].horizontalOverflow = HorizontalWrapMode.Overflow;
        }
        else
            Debug.LogError($"[Phase3Panel] 节点 {RowName(i)}/{ExchangeName} 缺子节点 {CountName}（Text）");

        // 2026-10-20 主人报里程商店点击无反应 · 修 Label 遮挡吃掉兑换点击。
        // 成因：Label 宽 470 大于行宽 414，把 70×35 的兑换钮几乎整块盖住；Label 又是行内 sibling
        // 最靠后的 Graphic（depth 最大），GraphicRaycaster 先命中它 → 冒泡到行根 Button（无监听）→
        // 只整行变色、兑换永不触发。修法：行内除「行底图」与「兑换钮子树」外的 Graphic 一律不吃射线
        // （Icon / Label），命中唯一落在 ExchangeBtn 上。
        // ⚠ 行底图必须继续吃射线：它没有点击处理器，正好把点击挡在行内，
        //   否则点商品名/图标会穿透到全屏遮罩 bg → 误关面板。
        var rowGraphics = row.GetComponentsInChildren<Graphic>(true);
        for (int g = 0; g < rowGraphics.Length; g++)
        {
            var rg = rowGraphics[g];
            if (rg == null) continue;
            if (rg.transform == row) continue;   // 行底图：保留，挡穿透
            if (rg.transform != ex && !rg.transform.IsChildOf(ex))
                rg.raycastTarget = false;   // Icon / Label 等：不吃射线
        }
        if (cnt != null)
        {
            var cntGraphics = cnt.GetComponentsInChildren<Graphic>(true);
            for (int g = 0; g < cntGraphics.Length; g++)
            {
                if (cntGraphics[g] != null)
                    cntGraphics[g].raycastTarget = false;   // 次数文字（Text/Outline/Shadow）：不吃射线
            }
        }

        // 行根旧 Button 不再承担兑换：兑换唯一入口 = ExchangeBtn（2026-10-20 主人拍板）。
        // 直接禁用组件：点击不再被它吃掉，也不会再有整行变色的假反馈。
        var rowBtn = row.GetComponent<Button>();
        if (rowBtn != null) rowBtn.enabled = false;

        PadRowList(_rowEntries, i);

        // 2026-11-07 主人「点击图标的时候弹出个信息框介绍一下东西内容 用通用的格式」：
        // 上面那段把行内非兑换钮的 Graphic 射线全关了（防 Label 盖住购买钮），这里单独把 Icon 放回来。
        // Icon 在行左侧、与右侧兑换钮不重叠，不会抢购买点击；挂 Button 后全局点击音效也认得它。
        // 不动预制体、不动排版，只补一个点击处理器。
        var iconImg = _icons[i];
        if (iconImg != null)
        {
            iconImg.raycastTarget = true;
            var iconBtn = iconImg.GetComponent<Button>() ?? iconImg.gameObject.AddComponent<Button>();
            iconBtn.targetGraphic = iconImg;
            iconBtn.transition = Selectable.Transition.None;   // 不改美术观感
            int rowIdx = i;                                    // 局部拷贝，防闭包捕获循环变量
            iconBtn.onClick.RemoveAllListeners();
            iconBtn.onClick.AddListener(() => OnClickRowIcon(rowIdx));
        }
    }

    /// <summary>行池化配套：把平行 List 补齐到可写下标 i（缺节点提前 return 的行也要占位，防错位）。</summary>
    static void PadRowList<T>(List<T> list, int i)
    {
        while (list.Count <= i) list.Add(default);
    }


    /// <summary>
    /// 兑换钮统一出口（2026-10-20 主人拍板「点数不足就变灰」）：
    /// 可用 = 恢复底图原色；不可用（点数不足 / 本周限购完 / 未达领取条件）= 底图实心灰 DisabledColor。
    /// 状态标记只走这一个函数，合成 / 暮火之杖 / 商店三处共用，不许各自另写。
    /// </summary>
    void SetExchangeState(int i, bool on)
    {
        if (i < 0 || i >= _exchangeBtns.Count) return;
        if (_exchangeBtns[i] != null) _exchangeBtns[i].interactable = on;
        if (_exchangeImgs[i] != null)
            _exchangeImgs[i].color = on ? _exchangeBaseColors[i] : DisabledColor;
    }

    static void BindButton(Transform parent, string name, UnityEngine.Events.UnityAction onClick)
    {
        if (parent == null) return;
        var t = parent.Find(name);
        if (t == null)
        {
            Debug.LogError($"[Phase3Panel] 预制体缺按钮 {parent.name}/{name}");
            return;
        }
        var btn = t.GetComponent<Button>();
        if (btn == null)
        {
            Debug.LogError($"[Phase3Panel] 节点 {name} 缺 Button 组件");
            return;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
    }

    void OpenCraft()
    {
        // 2026-11-13 主人拍板：碎片合成整体下线，入口不再开放（方法保留便于回退）。
        Debug.LogWarning("[Phase3Panel] 碎片合成已下线，入口不再开放");
    }

    void OpenShop()
    {
        OpenShopPanel();
    }

    /// <summary>外部入口（侧栏 Emblem 徽记）直接打开里程商店。</summary>
    public void OpenShopPanel()
    {
        _mode = Mode.Shop;
        AdventureLogMileageShop.EnsureWeek();
        RefreshPanel();
    }

    void ClosePanel()
    {
        _mode = Mode.None;
        CodexInfoPopupUI.HideActive();   // 2026-11-07：图标信息框是 DDOL 单例，关商店时顺手收掉防残页
        if (_panel != null) _panel.SetActive(false);
        if (_dim != null) _dim.SetActive(false);
        if (_renwu != null) _renwu.SetActive(false);
        // 【2026-12-19 主人拍板「商店关闭回到来源界面」；2026-12-28 覆盖全部入口】
        // 从主界面借道进来的：连日志页一起收掉、回主界面；
        // 日志页侧栏 Emblem 直开 / 引导路径（已在日志页）直开的：只关商店，留在日志页（冒险界面）。
        var log = AdventureLogUI.Instance;
        bool returnToMain = log != null && log.ShopReturnToMain;
        if (log != null) log.ShopReturnToMain = false;   // 先清标记，防重入二次切页
        if (returnToMain)
        {
            Debug.Log("[Phase3Panel] 商店关闭回主界面");
            log.HidePage();
            TownHubController.Instance?.OpenGuild();
        }
    }

    void RefreshPanel(bool resetScroll = true)
    {
        EnsureUi();
        if (_panel == null) return;
        ApplyPanelFit();   // 2026-10-24 主人拍板：每次打开重算适配（分辨率可能变过），幂等
        if (_mode == Mode.None)
        {
            _panel.SetActive(false);
            _dim.SetActive(false);
            return;
        }
        if (_dim != null)
        {
            _dim.SetActive(true);
            // 层级以预制体为准，不再把 bg 提到最末（否则会压到 renwu 装饰人物之上）；
            // 整个 Phase3Root 在下方已 SetAsLastSibling 置顶，遮罩效果不受影响
        }
        _panel.SetActive(true);
        if (_renwu != null) _renwu.SetActive(true);
        _panel.transform.SetAsLastSibling();
        // 2026-10-20 主人拍板：每次打开都强制全不透明 + 弹窗根提到日志内容之上
        ForcePanelOpaque();
        (_panel.transform.parent as RectTransform)?.SetAsLastSibling();
        // 2026-10-21 行池化：打开时从第一行看起；【2026-11-12】购买后刷新不回顶，
        // 否则刚兑完的商品沉到列表最下面却被滚回顶部盖住，看起来像「被隐藏」。
        if (resetScroll && _rowScroll != null) _rowScroll.verticalNormalizedPosition = 1f;

        if (_mode == Mode.Craft)
        {
            // 2026-11-13 主人拍板：碎片合成整体下线，配方表已清空。
            // 原「碎片合成」标题 / 清单 / 配方行 / 兑换按钮整段移除，这里只收掉面板。
            // 三期面板此后唯一用途 = 里程商店。
            ClosePanel();
            return;
        }
        else
        {
            if (_title != null) _title.text = _shopTab == ShopTab.Mile ? "里程商店"
                                            : _shopTab == ShopTab.Gold ? "金币商店" : "钻石商店";
            if (_body != null)
            {
                string gold = ColorUtility.ToHtmlStringRGB(PriceColorHex);
                if (_shopTab == ShopTab.Mile)
                {
                    // 【2026-10-20 主人拍板】去掉「本周：周key」行；数字统一用面板已有的价格亮金（PriceColorHex）做颜色。
                    // 【2026-11-12 主人拍板】等级称号前补 Lv 数字；点数数字亮金加粗（里程数变色）。
                    // 【2026-11-13 主人改版预制体顶部：body 字号 24、等级行拆「日志里程等级：」+「Lv 称号 累计/门槛」两行】
                    // → 字号一律跟预制体（去掉 <size=36>），正文只留 点数 + 等级；卷轴/药水行随主人新版式撤下。
                    int pts = AdventureLogMileage.Points;           // 可消费钱包（点数行展示）
                    int earned = AdventureLogMileage.TotalEarned;   // 累计获得 = 等级进度（2026-10-20 主人拍板：消费不掉级）
                    int lv = AdventureLogMileage.GetLevel();
                    string titleName = AdventureLogMileage.LevelRewards[lv - 1].Label;
                    // 【2026-11-29 主人反馈「Lv1 放到等级那一行，见习跟上面左对齐」】
                    // Lv 从第三行挪到第二行行尾；第三行只留称号 + 进度，顶格即与上行左对齐。
                    string levelDetail = lv >= AdventureLogMileage.MaxLevel
                        ? $"{titleName} <color=#{gold}>{earned}点（满级）</color>"
                        : $"{titleName} <color=#{gold}>{earned}/{AdventureLogMileage.NextThreshold()}</color>";
                    // 【2026-11-13 主人拍板】点数恢复 11-12 的大金字（size=36 加粗亮金）：改版式后回正文字号
                    // 被主人报「颜色没变化」，显眼度优先。等级行字号仍跟预制体 24。
                    string pointsLine = $"日志里程点数：<size=36><b><color=#{gold}>{pts}</color></b></size>";
                    _body.text = pointsLine
                                 + $"\n日志里程等级：<color=#{gold}>Lv{lv}</color>"
                                 + $"\n{levelDetail}";
                    EnsureShopMileageIcon(pts);   // 图标跟随数字（数字位数变了会重定位）
                    if (_shopMileageIcon != null) _shopMileageIcon.gameObject.SetActive(true);
                }
                else
                {
                    // 金币/钻石分区：顶部显示对应钱包余额；里程图标隐藏（它是里程点数专属）
                    var rt = _shopTab == ShopTab.Gold ? ResourceWallet.ResourceType.Gold : ResourceWallet.ResourceType.Diamond;
                    long bal = ResourceWallet.Get(SaveSystem.Instance?.Data, rt);
                    string label = _shopTab == ShopTab.Gold ? "持有金币" : "持有钻石";
                    _body.text = $"{label}：<size=36><b><color=#{gold}>{bal}</color></b></size>";
                    if (_shopMileageIcon != null) _shopMileageIcon.gameObject.SetActive(false);
                }
            }

            // 2026-11-29 三分区：里程页 = 原有全部商品逻辑；金币/钻石页填 AdventureLogCurrencyShop 商品（见下方 else 分支）。
            // 【2026-12-20 勘误】本条旧注释曾写「金币/钻石页暂无商品数据 → 空态提示」，实际 11-29 已同步安卓版上架，注释过时。
            if (_shopTab == ShopTab.Mile)
            {
                if (_emptyHint != null) _emptyHint.SetActive(false);   // 切回里程页收起空态
                // 2026-11-29：三把里程武器统一逐档进化，满阶(4)才沉底；已买白/绿/蓝仍留在上面供继续进化。
                var normal = new List<ShopEntry>();
                var sunk = new List<ShopEntry>();
                var staff = new ShopEntry { IsStaff = true };
                // 【2026-12-19 主人拍板】只上架当前职业的武器（杖=法师 / 盾=剑盾 / 弓=游侠），
                // 切换职业后商店随之切换；非当前职业整行不上架（不再「显示但置灰」）。
                if (AdventureLogMileage.IsCurrentJobWeapon(SpecialWeapons.GrantKey))
                    (SpecialWeapons.GetStaffTier() >= SpecialWeapons.StaffTierMax ? sunk : normal).Add(staff);
                for (int m = 0; m < AdventureLogMileage.WeaponMilestones.Length; m++)
                {
                    var e = new ShopEntry { IsWeapon = true, WeaponIndex = m };
                    var mile = AdventureLogMileage.WeaponMilestones[m];
                    if (!AdventureLogMileage.IsCurrentJobWeapon(mile.GrantKey)) continue;   // 非当前职业武器不上架
                    bool maxed = AdventureLogMileage.GetMilestoneTier(mile.GrantKey) >= SpecialWeapons.StaffTierMax;
                    (maxed ? sunk : normal).Add(e);
                }
                for (int i = 0; i < AdventureLogMileageShop.Items.Length; i++)
                {
                    var e = new ShopEntry { ItemIndex = i };
                    bool done = AdventureLogMileageShop.RemainThisWeek(AdventureLogMileageShop.Items[i]) <= 0;
                    (done ? sunk : normal).Add(e);
                }

                // 2026-10-27 主人拍板：里程商店每日随机 1 件传奇礼物，限量 1（与周限购商品完全独立）
                var dailyGift = AdventureLogMileageShop.GetDailyLegendaryGift();
                if (dailyGift != null)
                    (AdventureLogMileageShop.IsDailyLegendaryBoughtToday() ? sunk : normal).Add(new ShopEntry { IsDailyGift = true });

                // 2026-10-21 行池化：先按实际条目数扩容/缩池（多余行由 EnsureRowCount 隐藏），再逐行填
                int shopRows = normal.Count + sunk.Count;
                EnsureRowCount(shopRows);
                int row = 0;
                foreach (var e in normal) { FillShopRow(row, e); row++; }
                // 【2026-11-12 主人拍板】已兑完 / 已领取的条目一律沉到最下面，照样 FillShopRow
                // 显示「已兑完 / 已领取」并置灰，绝不 SetActive(false)，也不移出列表。
                foreach (var e in sunk) { FillShopRow(row, e); row++; }
                UpdateContentHeight(row);
            }
            else
            {
                // 2026-11-29 上架：金币/钻石分区填 AdventureLogCurrencyShop 的商品（全部不限购、无计数）。
                // 与里程页共用行池 / FillShopRow，只是条目来源不同 —— 三店数据各走各的数组，互不读写。
                if (_emptyHint != null) _emptyHint.SetActive(false);
                bool isGold = _shopTab == ShopTab.Gold;
                var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
                EnsureRowCount(goods.Length);
                for (int i = 0; i < goods.Length; i++)
                    FillShopRow(i, new ShopEntry { IsCurrencyItem = true, CurrencyItemIndex = i });
                UpdateContentHeight(goods.Length);
            }

            // 2026-11-29 主人拍板：每次刷新面板都重算三页签红点（买完 / 领完 / 点数变了立刻反映）
            RefreshShopTabRedDots();
        }
    }


    // =====================================================================
    // 2026-10-20 主人拍板：8 个 UI 预制体一键生成脚本全部删除（含本面板的
    // Phase3PanelPrefabBuilder 与 BuildHierarchy 构建段），预制体以磁盘手工版为唯一真源。
    // =====================================================================
}
