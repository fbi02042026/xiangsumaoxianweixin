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
public class AdventureLogPhase3Panel : MonoBehaviour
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
    /// 2026-10-20 主人拍板：里程商店打开必须全部实色显示，不要半透效果（以预制体效果为准）。
    /// 把 Phase3Panel 子树所有 Graphic（Image/Text）的 alpha 强制拉满；
    /// Phase3Dim 是背景遮罩、不在 _panel 子树内，不受影响（遮罩半透是设计）。
    /// 实例化和每次打开各拉一遍，防止任何环节把 alpha 压下去。
    /// </summary>
    void ForcePanelOpaque()
    {
        if (_panel == null) return;
        var graphics = _panel.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            var g = graphics[i];
            var c = g.color;
            if (c.a < 0.999f)
                g.color = new Color(c.r, c.g, c.b, 1f);
        }
    }

    /// <summary>
    /// 行滑动列表（2026-10-20 主人拍板）：运行时给商品行套 ScrollRect，不动手工预制体。
    /// 2026-10-21 行池化后行数不限预制体 6 行（reparent 走 _rowPool，克隆行此时已在池内）。
    /// Viewport 覆盖行区（Body 下沿到 Inner 底边），Content 顶对齐、行按预制体原步距 70 排布；
    /// 行从 Inner 直挂改挂 Content，屏幕位置与原手工布局完全一致。
    /// 滚动：Clamped（防滚过头）+ 惯性（松手继续滑），每次打开由 RefreshPanel 滚回顶部。
    /// </summary>
    void BuildRowScroll(Transform inner)
    {
        if (_listContent != null || inner == null) return;

        var scroll = new GameObject("RowScroll", typeof(RectTransform), typeof(ScrollRect));
        scroll.transform.SetParent(inner, false);
        var srt = scroll.GetComponent<RectTransform>();
        srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
        srt.anchoredPosition = new Vector2(0f, (ListViewportTopY + ListViewportBottomY) / 2f);
        srt.sizeDelta = new Vector2(ListViewportW, ListViewportTopY - ListViewportBottomY);

        var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        vp.transform.SetParent(srt, false);
        var vrt = vp.GetComponent<RectTransform>();
        vrt.anchorMin = Vector2.zero;
        vrt.anchorMax = Vector2.one;
        vrt.offsetMin = Vector2.zero;
        vrt.offsetMax = Vector2.zero;

        var content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(vrt, false);
        var crt = content.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(0f, srt.sizeDelta.y);

        // 【2026-11-13 修复「只有图标列能拖」】行内文字/底图 raycastTarget 多为关（2026-10-20 修
        // 「Label 遮挡吃兑换点击」的历史口径），行身大面积不可命中 → 拖拽穿透到窗体底图被丢弃。
        // 给 Content 垫一张铺满的全透明可命中底图：拖行身任意空白处命中它 → 冒泡进 ScrollRect；
        // 图标/按钮渲染在其上仍优先命中，兑换点击不受影响；全透明不改视觉。
        var dragPad = new GameObject("DragPad", typeof(RectTransform), typeof(Image));
        dragPad.transform.SetParent(crt, false);
        var dprt = dragPad.GetComponent<RectTransform>();
        dprt.anchorMin = Vector2.zero;
        dprt.anchorMax = Vector2.one;
        dprt.offsetMin = Vector2.zero;
        dprt.offsetMax = Vector2.zero;
        var dpImg = dragPad.GetComponent<Image>();
        dpImg.color = new Color(0f, 0f, 0f, 0f);
        dpImg.raycastTarget = true;
        dragPad.transform.SetAsFirstSibling();   // 垫底：行/按钮在其上，raycast 优先命中它们

        var sr = scroll.GetComponent<ScrollRect>();
        sr.content = crt;
        sr.viewport = vrt;
        sr.horizontal = false;
        sr.vertical = true;
        // 【2026-11-13 主人拍板】Elastic：货不足一屏也能拖拽回弹一小段；超一屏正常滚 + 边界回弹。
        sr.movementType = ScrollRect.MovementType.Elastic;
        sr.scrollSensitivity = 15f;
        sr.inertia = true;          // 2026-10-21 滚动优化：松手后继续滑一段（Clamped 保持不变，防滚过头）
        sr.decelerationRate = 0.135f;

        // 2026-10-21 行池化：遍历行池（含之后 EnsureRowCount 补的克隆行），不只预制体 6 行
        for (int i = 0; i < _rowPool.Count; i++)
        {
            if (_rowPool[i] == null) continue;
            var rt = _rowPool[i].GetComponent<RectTransform>();
            rt.SetParent(crt, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -(HandRowH / 2f + i * HandRowStep));
        }
        _listContent = crt;
        _rowScroll = sr;

        // RowScroll 成为 Inner 最后一个子节点后，行渲染在 CloseX 之上会盖住重叠角 → 关闭钮置顶
        var closeX = inner.Find(CloseXName);
        if (closeX != null) closeX.SetAsLastSibling();
    }

    // =====================================================================
    // 竖屏整体放大适配（2026-10-24 主人拍板，口径同 DailyLoginUI.ApplyFit：只放大不缩小）
    // =====================================================================

    /// <summary>屏幕逻辑高（宽恒 720；瘦屏 = 720 ÷ 宽高比，与 DailyLoginUI / UiLayoutStretch 同口径）。</summary>
    static float ResolveLogicalScreenHeight()
    {
        if (DesignAspectLetterbox.ResolveUiMatch() < 0.5f)
            return GameConfig.DESIGN_WIDTH / Mathf.Max(1e-3f, Screen.width / (float)Screen.height);
        return GameConfig.DESIGN_HEIGHT;
    }

    /// <summary>
    /// 三期面板竖屏适配（每次打开重算，幂等；标准 9:16 屏 s=1 与预制体分毫不差）：
    ///   - 窗体 Phase3Panel 整体等比放大 s = 逻辑高/1280（上限 1.25），放大后右沿夹进屏内
    ///     EdgeMargin（不触屏，向左让位），纵向居中并夹进上下边距；
    ///   - renwu 跟随缩放，且锚定面板左沿：x = 面板实际左沿 + 设计相对距离×s
    ///     （2026-10-26 主人拍板：面板夹屏左移时人物同步跟移，窄屏不再被弹窗盖住；左沿出血属设计）；
    ///   - Inner 内节点（含商品行）随 Panel 缩放整体改变（localScale 自动带全部子节点），
    ///     2026-10-26 主人拍板：物品行随边框一起放大缩小（原 RowScroll 反缩放已删）。
    /// </summary>
    void ApplyPanelFit()
    {
        if (_panel == null) return;
        float screenH = ResolveLogicalScreenHeight();
        float s = Mathf.Clamp(screenH / GameConfig.DESIGN_HEIGHT, 1f, MaxFitScale);

        // 窗体：整体缩放 + 夹屏（标准屏 s=1 保持设计位 (121,0)；放大后右沿夹到 EdgeMargin）
        float halfW = PanelDesignW * 0.5f * s;
        float halfH = PanelDesignH * 0.5f * s;
        float halfScreenW = GameConfig.DESIGN_WIDTH * 0.5f;
        float x = PanelDesignX * s;
        if (s > 1.001f)
        {
            float maxX = halfScreenW - FitEdgeMargin - halfW;
            if (x > maxX) x = maxX;
            float minX = -halfScreenW + FitEdgeMargin + halfW;
            if (x < minX) x = minX;
        }
        float y = Mathf.Clamp(0f, -screenH * 0.5f + FitEdgeMargin + halfH, screenH * 0.5f - FitEdgeMargin - halfH);
        var prt = (RectTransform)_panel.transform;
        prt.localScale = Vector3.one * s;
        prt.anchoredPosition = new Vector2(x, y);

        // renwu：跟随缩放，x 锚定面板实际左沿（设计相对距离×s），随夹屏一起左移/右移（y 保持预制体值不动）
        if (_renwu != null)
        {
            var rt = (RectTransform)_renwu.transform;
            rt.localScale = Vector3.one * s;
            rt.anchoredPosition = new Vector2(x - halfW + RenwuOffsetFromPanelLeft * s, rt.anchoredPosition.y);
        }
    }

    /// <summary>
    /// 2026-10-21 行池化：把行池扩/缩到 n 行。
    /// 超出当前池大小时克隆 Row_0（手工排版模板），按 BuildRowScroll 同款公式布位后绑定；
    /// 少于 n 的多余行隐藏（不销毁，下次扩容直接复用）。
    /// ⚠ 池与各平行 List 下标严格对齐：_rowPool[i] ↔ _actionLabels[i] ↔ _exchangeBtns[i] …
    /// </summary>
    void EnsureRowCount(int n)
    {
        for (int i = _rowPool.Count; i < n; i++)
        {
            if (_rows[0] == null)
            {
                Debug.LogError("[Phase3Panel] 行池化缺克隆模板 Row_0（预制体节点缺失，无法补行）");
                return;
            }
            var clone = Instantiate(_rows[0]);
            clone.name = "Row_" + i;
            clone.SetActive(true);
            var rt = clone.GetComponent<RectTransform>();
            // BuildRowScroll 还没跑（_listContent 为 null）时先挂 Inner，稍后统一 reparent 进 Content
            var parent = _listContent != null ? _listContent : _inner;
            if (parent != null) rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -(HandRowH / 2f + i * HandRowStep));
            _rowPool.Add(clone);
            BindRowNodes(i, clone);
        }
        for (int i = n; i < _rowPool.Count; i++)
            if (_rowPool[i] != null) _rowPool[i].SetActive(false);
    }

    /// <summary>Content 高度随显示行数伸缩：不足一屏不滚，超出一屏可滚。</summary>
    void UpdateContentHeight(int shownRows)
    {
        if (_listContent == null) return;
        float vpH = ListViewportTopY - ListViewportBottomY;
        float need = (Mathf.Max(1, shownRows) - 1) * HandRowStep + HandRowH;
        _listContent.sizeDelta = new Vector2(0f, Mathf.Max(vpH, need));
    }

    static GameObject FindReq(Transform root, string name)
    {
        var t = root.Find(name);
        if (t == null) Debug.LogError($"[Phase3Panel] 预制体缺节点 {name}");
        return t != null ? t.gameObject : null;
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

    /// <summary>商店条目：IsStaff=里程商店暮火之杖（重复购买逐档升阶）、IsWeapon=武器里程奖励（盾/弓），否则为商店商品（ItemIndex）。</summary>
    struct ShopEntry
    {
        public bool IsStaff;
        public bool IsWeapon;
        public int WeaponIndex;
        public int ItemIndex;
        /// <summary>里程商店每日随机传奇礼物（2026-10-27 主人拍板：每日 1 件、限量 1）。</summary>
        public bool IsDailyGift;
        /// <summary>金币/钻石店商品（2026-11-29 上架）：CurrencyItemIndex = 该店 ItemsOf 数组下标（按当前 _shopTab 取）。</summary>
        public bool IsCurrencyItem;
        public int CurrencyItemIndex;
    }

    /// <summary>
    /// 点行 icon：杖 / 盾 / 弓 → 购买 / 升阶通用确认弹窗（与行按钮同一出口）；
    /// 每日礼物 / 普通商品 → 纯介绍信息框（没有升阶语义，维持 11-07 口径不变）。
    /// </summary>
    void OnClickRowIcon(int rowIdx)
    {
        if (rowIdx < 0 || rowIdx >= _rowEntries.Count) return;
        var e = _rowEntries[rowIdx];
        // 【2026-11-29 主人反馈】截图里的「商品信息」介绍框不要了：三把里程武器点图标直接弹购买/升阶窗。
        if (e.IsStaff || e.IsWeapon)
        {
            OpenMileageUpgradePopup(e.IsStaff, e.WeaponIndex);
            return;
        }
        string name, meta, desc;

        if (e.IsCurrencyItem)
        {
            bool isGold = _shopTab == ShopTab.Gold;
            var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
            var ci = goods[e.CurrencyItemIndex];
            string unit = isGold ? "金" : "钻";
            name = ci.Name;
            meta = ci.Price + unit + " · 不限购";
            switch (ci.Kind)
            {
                case AdventureLogCurrencyShop.RewardKind.Gift:
                    desc = "好感礼物 ×" + ci.Amount + "，送给佣兵提升好感度，解锁羁绊地图。";
                    break;
                case AdventureLogCurrencyShop.RewardKind.ScrollLegendary:
                    desc = "高级招募卷轴 ×1，用于招募传奇品质佣兵。";
                    break;
                case AdventureLogCurrencyShop.RewardKind.ScrollCommon:
                    desc = "普通招募卷轴 ×1，在酒馆招募佣兵时消耗。";
                    break;
                case AdventureLogCurrencyShop.RewardKind.Fragment:
                    {
                        string who = MercRosterDefs.TryGetByHireId(ci.DefId, out var fd) ? fd.Name : ci.DefId;
                        desc = $"「{who}」的本命碎片 ×{ci.Amount}，在升星界面为该佣兵升星。";
                    }
                    break;
                case AdventureLogCurrencyShop.RewardKind.Badge:
                    desc = $"{ci.DefId}徽记（{MercStarSystem.BadgeTierDisplayName(ci.Tier)}）×{ci.Amount}，用于对应品质佣兵升星。";
                    break;
                default:
                    desc = "";
                    break;
            }
        }
        else if (e.IsDailyGift)
        {
            var gift = AdventureLogMileageShop.GetDailyLegendaryGift();
            name = gift != null ? gift.Name : "每日传奇礼物";
            meta = AdventureLogMileageShop.DailyLegendaryCost + " 点里程 · 每日限 1";
            desc = "每日刷新的传奇好感礼物，送给佣兵可大幅提升好感度。";
        }
        else
        {
            var item = AdventureLogMileageShop.Items[e.ItemIndex];
            name = item.Name;
            int remain = AdventureLogMileageShop.RemainThisWeek(item);
            meta = item.CostPoints + " 点里程 · 本周余 " + remain + "/" + item.WeeklyLimit;
            desc = ShopItemDesc(item.Id);
        }

        Sprite icon = rowIdx < _icons.Count && _icons[rowIdx] != null ? _icons[rowIdx].sprite : null;
        // topTitleOverride / topIconPath 走通用弹窗的自定义头部；不传解锁按钮，点暗带或关闭钮即收
        CodexInfoPopupUI.Show(name, meta, desc, "", icon,
            topTitleOverride: "商品信息", topIconPath: "");
    }

    /// <summary>里程商店商品说明（与 ShopIconFor 同范式，按 Id 单一出口；缺文案 LogError 不静默）。</summary>
    static string ShopItemDesc(string id)
    {
        switch (id)
        {
            case "gold_bag":       return "打开可获得 50 金币，用于招募佣兵、强化装备等日常开销。";
            case "mats_3":         return "天赋石 ×3，用于点亮或升级天赋节点。";
            case "stamina_1":      return "使用后恢复 10 点体力，够再进一次冒险。";
            case "scroll_c":       return "普通招募卷轴 ×1，在酒馆招募佣兵时消耗。";
            case "scroll_l":       return "高级招募卷轴 ×1，用于招募传奇品质佣兵。";
            // 2026-11-29 遗忘药水已从里程货架下架（洗点链路退场），本条保留仅为兼容老档/防误调，不再触发
            case "forget_potion":  return "洗点重置天赋时消耗的道具（已下架）。";
            default:
                // 2026-11-13 法系徽记三档（法师/牧师 × 低级20/中级10/高级2）：说明按 id 解析，数量从货架取回
                if (AdventureLogMileageShop.TryParseBadgeItemId(id, out var bJob, out var bRar))
                {
                    string tierName = MercStarSystem.BadgeTierDisplayName(MercStarDefs.BadgeTierOf(bRar));
                    int bAmt = 0;
                    var shop = AdventureLogMileageShop.Items;
                    for (int i = 0; i < shop.Length; i++)
                        if (shop[i].Id == id) { bAmt = shop[i].Amount; break; }
                    return bJob + "徽记（" + tierName + "）×" + bAmt
                        + "，用于" + MercStarDefs.BadgeTierOf(bRar) + "品质佣兵升星。每周补货一次，每周限购 1 次。";
                }
                Debug.LogError($"[Phase3Panel] 里程商店商品 {id} 缺说明文案（ShopItemDesc 未收录）");
                return "";
        }
    }

    /// <summary>填充第 rowIdx 行（杖 / 武器里程奖励 / 商品条目），行必激活。</summary>
    void FillShopRow(int rowIdx, ShopEntry e)
    {
        if (rowIdx < 0 || rowIdx >= _rowPool.Count || _rowPool[rowIdx] == null) return;
        _rowPool[rowIdx].SetActive(true);
        // 图标信息框按「当前这一行展示的条目」取内容；条目会按已兑/未兑重排，必须每次填行时刷新
        PadRowList(_rowEntries, rowIdx);
        _rowEntries[rowIdx] = e;

        if (e.IsStaff)
        {
            // 【2026-11-29 主人拍板】杖行改成「同一把武器重复购买逐档升阶」：白→绿→蓝→橙。
            // 取消原 Lv2 一次性领取口径；档位真源 = SpecialWeapons.GetStaffTier()，
            // 按钮可点判据与发货出口共用 SpecialWeapons.CanUpgradeStaff，不在面板另写一份。
            int tier = SpecialWeapons.GetStaffTier();
            int nextTier = tier + 1;
            bool maxed = tier >= SpecialWeapons.StaffTierMax;
            bool can = SpecialWeapons.CanUpgradeStaff(out _);
            Rarity shownRarity = SpecialWeapons.RarityForTier(Mathf.Max(1, tier));
            string rarityHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Get(shownRarity));
            string priceHex = ColorUtility.ToHtmlStringRGB(PriceColorHex);
            if (_actionLabels[rowIdx] != null)
                // 行内 Label 收窄（prefab 宽 230）：分隔空格用半角，防长行折行被裁
                _actionLabels[rowIdx].text = maxed
                    ? $"<color=#{rarityHex}>{SpecialWeapons.InstanceNameForTier(tier)}</color> <color=#{priceHex}>已满阶</color>"
                    : $"<color=#{rarityHex}>{SpecialWeapons.InstanceNameForTier(Mathf.Max(1, tier))}</color> <color=#{priceHex}>需{SpecialWeapons.CostForTier(nextTier)}点</color>";

            if (_countTexts[rowIdx] != null)
            {
                _countTexts[rowIdx].text = maxed ? "已满阶" : (tier > 0 ? "升阶" : "购买");
                _countTexts[rowIdx].color = can ? _countBaseColors[rowIdx] : DisabledColor;
            }

            if (_icons[rowIdx] != null)
            {
                var tpl = SpecialWeapons.EnsureTwilightTemplate();
                var sp = tpl != null ? tpl.icon : null;
                if (sp == null) Debug.LogError("[Phase3Panel] 暮火之杖图标缺失（iconFileName=New_Weapon_03）");
                _icons[rowIdx].sprite = sp;
            }

            if (_exchangeBtns[rowIdx] != null)
            {
                SetExchangeState(rowIdx, can);
                _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
                _exchangeBtns[rowIdx].onClick.AddListener(() => OpenMileageUpgradePopup(true, 0));
            }
            SetRowRedDot(rowIdx, can);   // 可兑换（点数够且未满阶）→ 行红点
            return;
        }

        if (e.IsWeapon)
        {
            // 2026-11-29 主人拍板：盾/弓与法杖同款逐档进化；门槛盾100/弓120 只作首购锚点，
            // 后续每档价格走三把武器共用表。累计里程决定等级，扣的是可消费钱包。
            var m = AdventureLogMileage.WeaponMilestones[e.WeaponIndex];
            int tier = AdventureLogMileage.GetMilestoneTier(m.GrantKey);
            int nextTier = tier + 1;
            bool maxed = tier >= SpecialWeapons.StaffTierMax;
            bool can = AdventureLogMileage.CanUpgradeMilestone(m, out _);

            Rarity shownRarity = SpecialWeapons.RarityForTier(Mathf.Max(SpecialWeapons.StaffTierWhite, tier));
            string shownHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Get(shownRarity));
            string priceHex = ColorUtility.ToHtmlStringRGB(PriceColorHex);
            string shownName = WeaponAffixSystem.RarityPrefix(shownRarity) + m.Label;
            if (_actionLabels[rowIdx] != null)
                // 行内 Label 收窄（prefab 宽 230）：分隔空格用半角，防长行折行被裁
                _actionLabels[rowIdx].text = maxed
                    ? $"<color=#{shownHex}>{shownName}</color> <color=#{priceHex}>已满阶</color>"
                    : $"<color=#{shownHex}>{shownName}</color> <color=#{priceHex}>需{SpecialWeapons.CostForTier(nextTier)}点</color>";

            if (_countTexts[rowIdx] != null)
            {
                _countTexts[rowIdx].text = maxed ? "已满阶" : (tier > 0 ? "升阶" : "购买");
                _countTexts[rowIdx].color = can ? _countBaseColors[rowIdx] : DisabledColor;
            }

            if (_icons[rowIdx] != null)
            {
                var tpl = ConfigManager.Instance != null ? ConfigManager.Instance.GetEquipTemplate(m.TemplateId) : null;
                if (tpl == null)
                    Debug.LogError($"[Phase3Panel] 武器里程奖励模板缺失：{m.TemplateId}");
                _icons[rowIdx].sprite = tpl != null ? tpl.icon : null;
            }

            if (_exchangeBtns[rowIdx] != null)
            {
                SetExchangeState(rowIdx, can);
                _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
                int weaponIdx = e.WeaponIndex;
                _exchangeBtns[rowIdx].onClick.AddListener(() => OpenMileageUpgradePopup(false, weaponIdx));
            }
            SetRowRedDot(rowIdx, can);   // 同杖行：可进化才亮
            return;
        }

        if (e.IsCurrencyItem)
        {
            FillCurrencyShopRow(rowIdx, e.CurrencyItemIndex);
            return;
        }

        int idx = e.ItemIndex;
        var item = AdventureLogMileageShop.Items[idx];

        if (e.IsDailyGift)
        {
            // 2026-10-27 主人拍板：每日随机传奇礼物行（限量 1，里程点数兑换，发好感礼物仓）
            var gift = AdventureLogMileageShop.GetDailyLegendaryGift();
            bool bought = AdventureLogMileageShop.IsDailyLegendaryBoughtToday();
            bool canBuyDaily = AdventureLogMileageShop.CanBuyDailyLegendaryGift(out _);
            string legHex = MercFavorDefs.QualityColorHex(MercFavorDefs.GiftQuality.Legendary);
            if (_actionLabels[rowIdx] != null && gift != null)
                // 2026-11-01 配合 Label 收窄（prefab 宽 470→230）：分隔空格　→ 半角
                // 【2026-11-29】礼物类商品名统一「礼物·」前缀（与金币/钻石店同口径）
                _actionLabels[rowIdx].text = $"<color=#{legHex}>礼物·{gift.Name}</color> <color=#{ColorUtility.ToHtmlStringRGB(PriceColorHex)}>{AdventureLogMileageShop.DailyLegendaryCost}点</color>";

            if (_countTexts[rowIdx] != null)
            {
                // 2026-11-01 主人拍板：按钮只放「购买」（价格已在左边条上），兑完显「已兑」
                _countTexts[rowIdx].text = bought ? "已兑" : "购买";
                _countTexts[rowIdx].color = canBuyDaily ? _countBaseColors[rowIdx] : DisabledColor;
            }

            if (_icons[rowIdx] != null && gift != null && MercFavorDefs.TryGetGift(gift.DefId, out var gdef))
                _icons[rowIdx].sprite = LoadResIcon(gdef.IconPath);

            if (_exchangeBtns[rowIdx] != null)
            {
                SetExchangeState(rowIdx, canBuyDaily);
                _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
                _exchangeBtns[rowIdx].onClick.AddListener(() =>
                {
                    if (!AdventureLogMileageShop.TryBuyDailyLegendaryGift(out string msg))
                    {
                        UIManager.Instance?.ShowToast(msg ?? "无法兑换");
                        return;
                    }
                    // 【2026-11-12】购买也走「获得奖励」窗；图标取本行已填好的那张
                    var icon = _icons[rowIdx] != null ? _icons[rowIdx].sprite : null;
                    RewardPopupUI.ShowClaimGoods(icon, "礼物·" + (gift != null ? gift.Name : "传奇礼物") + " ×1");
                    RefreshPanel(false);
                    _host?.RefreshAfterPhase3();   // 补上宿主刷新：里程点数 / 红点跟着变
                });
            }
            SetRowRedDot(rowIdx, canBuyDaily);   // 今天的传奇礼物买得起且未兑 → 行红点
            return;
        }

        bool canBuy = AdventureLogMileageShop.CanBuy(idx, out _);
        int remain = AdventureLogMileageShop.RemainThisWeek(item);

        // Label：只写名称 + 消耗点数 + 本周余量，不含在按钮上（2026-11-01 主人拍板：消耗的点放左边条，按钮只放「购买」）；
        // 名称按稀有度变色（2026-10-24 主人拍板），价格仍走价格亮金
        if (_actionLabels[rowIdx] != null)
        {
            string nameHex = ColorUtility.ToHtmlStringRGB(ShopItemLabelColor(item.Id));
            // 2026-11-01 配合 Label 收窄（prefab 宽 470→230）：分隔空格　→ 半角、「本周余」→「余」，防长行折行被裁
            _actionLabels[rowIdx].text = $"<color=#{nameHex}>{item.Name}</color> <color=#{ColorUtility.ToHtmlStringRGB(PriceColorHex)}>{item.CostPoints}点</color> 余{remain}/{item.WeeklyLimit}";
        }

        // 按钮文字：只放「购买」，兑完显「已兑完」；每周领完或点数不足 → 置灰
        if (_countTexts[rowIdx] != null)
        {
            _countTexts[rowIdx].text = remain <= 0 ? "已兑完" : "购买";
            _countTexts[rowIdx].color = canBuy ? _countBaseColors[rowIdx] : DisabledColor;
        }

        // Icon：物品图标
        if (_icons[rowIdx] != null) _icons[rowIdx].sprite = ShopIconFor(item.Id);

        // 兑换按钮：可领可付才可点，否则整钮置灰（点数不足 / 本周限购完都走同一出口）
        if (_exchangeBtns[rowIdx] != null)
        {
            SetExchangeState(rowIdx, canBuy);
            _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
            _exchangeBtns[rowIdx].onClick.AddListener(() =>
            {
                if (!AdventureLogMileageShop.TryBuy(idx, out string msg))
                {
                    UIManager.Instance?.ShowToast(msg ?? "无法兑换");
                    return;
                }
                // 【2026-11-12】购买也走「获得奖励」窗；图标取本行已填好的那张
                var icon = _icons[rowIdx] != null ? _icons[rowIdx].sprite : null;
                RewardPopupUI.ShowClaimGoods(icon, item.Name + " ×" + item.Amount);
                RefreshPanel(false);
                _host?.RefreshAfterPhase3();   // 补上宿主刷新：里程点数 / 红点跟着变
            });
        }
        SetRowRedDot(rowIdx, canBuy);   // 点数够 + 本周有余量 → 行红点
    }

    /// <summary>
    /// 填金币/钻石店商品行（2026-11-29 上架）。逻辑与里程商品行同构，但数据源=AdventureLogCurrencyShop、
    /// 无周限计数、货币=金币/钻石。钻石店扣费走二次确认门（DiamondSpendGate），金币店直接扣。
    /// </summary>
    void FillCurrencyShopRow(int rowIdx, int itemIndex)
    {
        bool isGold = _shopTab == ShopTab.Gold;
        var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
        if (itemIndex < 0 || itemIndex >= goods.Length) return;
        var item = goods[itemIndex];
        string unit = isGold ? "金" : "钻";

        // Label：名称按礼物稀有度变色（复用里程店色板口径）；价格用亮金
        if (_actionLabels[rowIdx] != null)
        {
            string nameHex = ColorUtility.ToHtmlStringRGB(CurrencyItemLabelColor(item));
            _actionLabels[rowIdx].text = $"<color=#{nameHex}>{item.Name}</color> "
                + $"<color=#{ColorUtility.ToHtmlStringRGB(PriceColorHex)}>{item.Price}{unit}</color>";
        }

        // 按钮：只放「购买」（无限购，不会「已兑完」）；余额不足才置灰
        bool can = AdventureLogCurrencyShop.CanBuy(item, out _);
        if (_countTexts[rowIdx] != null)
        {
            _countTexts[rowIdx].text = "购买";
            _countTexts[rowIdx].color = can ? _countBaseColors[rowIdx] : DisabledColor;
        }

        if (_icons[rowIdx] != null) _icons[rowIdx].sprite = CurrencyItemIcon(item);

        if (_exchangeBtns[rowIdx] != null)
        {
            SetExchangeState(rowIdx, can);
            _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
            int idx = itemIndex;   // lambda 捕获当前值，不随循环变
            _exchangeBtns[rowIdx].onClick.AddListener(() => BuyCurrencyItem(idx));
        }
        // 【2026-11-29】行红点：广告接入且还能看广告领该货币、且这件买得起 → 亮（=主人说的「后期可看广告的」）
        SetRowRedDot(rowIdx, AdventureLogCurrencyShop.RowDotAllowed(isGold, item));
    }

    /// <summary>货币店购买：金币直接扣；钻石先过二次确认门、确认回调里才扣费发货（fail-closed）。</summary>
    void BuyCurrencyItem(int itemIndex)
    {
        bool isGold = _shopTab == ShopTab.Gold;
        var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
        if (itemIndex < 0 || itemIndex >= goods.Length) return;
        var item = goods[itemIndex];
        // 商品名本身已含数量（礼物·香蕉×3 / 马库斯碎片×5 / 狂战徽记·低×20），这里不再拼「×N」防重复。
        string nameText = item.Name;

        if (isGold)
        {
            if (!AdventureLogCurrencyShop.TryBuyGold(item, out string goldMsg))
            {
                UIManager.Instance?.ShowToast(goldMsg ?? "购买失败");
                return;
            }
            ShowCurrencyReward(itemIndex, nameText);
            return;
        }

        // 钻石：二次确认门（余额不足直接 Toast 不弹窗；充足弹双按钮，确认后才执行回调）
        DiamondSpendGate.Request(item.Name, $"购买{nameText}。", item.Price, () =>
        {
            if (!AdventureLogCurrencyShop.TryBuyDiamondConfirmed(item, out string dgMsg))
            {
                UIManager.Instance?.ShowToast(dgMsg ?? "购买失败");
                return;
            }
            ShowCurrencyReward(itemIndex, nameText);
        });
    }

    /// <summary>货币店购买成功：弹奖励窗 + 刷新面板（不回顶）+ 宿主刷新余额/红点。</summary>
    void ShowCurrencyReward(int itemIndex, string nameText)
    {
        var goods = AdventureLogCurrencyShop.ItemsOf(_shopTab == ShopTab.Gold);
        var icon = itemIndex >= 0 && itemIndex < _icons.Count && _icons[itemIndex] != null
            ? _icons[itemIndex].sprite : null;
        RewardPopupUI.ShowClaimGoods(icon, nameText);
        RefreshPanel(false);
        _host?.RefreshAfterPhase3();
    }

    /// <summary>货币店商品名颜色：传奇礼物=传奇金、稀有礼物=稀有蓝、卷轴按档；碎片按佣兵稀有度、徽记按档位；其余奶油。</summary>
    static Color CurrencyItemLabelColor(AdventureLogCurrencyShop.ShopItem item)
    {
        switch (item.Kind)
        {
            case AdventureLogCurrencyShop.RewardKind.Gift:
                if (MercFavorDefs.TryGetGift(item.DefId, out var gdef))
                {
                    if (gdef.Quality == MercFavorDefs.GiftQuality.Legendary) return RarityPalette.Legendary;
                    if (gdef.Quality == MercFavorDefs.GiftQuality.Rare) return RarityPalette.Rare;
                }
                break;
            case AdventureLogCurrencyShop.RewardKind.Fragment:
                // 碎片按该佣兵稀有度上色（传奇金 / 稀有蓝 / 普通奶油），与背包碎片格观感一致
                if (MercRosterDefs.TryGetByHireId(item.DefId, out var mdef))
                {
                    if (mdef.Rarity == MercRosterDefs.MercRarity.Legendary) return RarityPalette.Legendary;
                    if (mdef.Rarity == MercRosterDefs.MercRarity.Rare) return RarityPalette.Rare;
                }
                break;
            case AdventureLogCurrencyShop.RewardKind.Badge:
                if (item.Tier == "传奇") return RarityPalette.Legendary;
                if (item.Tier == "稀有") return RarityPalette.Rare;
                break;
            case AdventureLogCurrencyShop.RewardKind.ScrollLegendary:
                return RarityPalette.Rare;   // 高级招募卷轴
            case AdventureLogCurrencyShop.RewardKind.ScrollCommon:
                break;                       // 普通卷轴保持奶油原色
        }
        return CreamColor;
    }

    /// <summary>货币店商品图标：卷轴走通用图；礼物走 MercFavorDefs.IconPath；碎片走碎片底版；徽记走 JobBadge。</summary>
    static Sprite CurrencyItemIcon(AdventureLogCurrencyShop.ShopItem item)
    {
        switch (item.Kind)
        {
            case AdventureLogCurrencyShop.RewardKind.ScrollCommon:
                return CommonIconSprites.Load("icon_hire_scroll");
            case AdventureLogCurrencyShop.RewardKind.ScrollLegendary:
                var adv = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
                return adv != null ? adv : CommonIconSprites.Load("icon_hire_scroll");
            case AdventureLogCurrencyShop.RewardKind.Gift:
                if (MercFavorDefs.TryGetGift(item.DefId, out var gdef))
                    return LoadResIcon(gdef.IconPath);
                break;
            case AdventureLogCurrencyShop.RewardKind.Fragment:
                // 【2026-11-29 主人「本命碎片商品没有佣兵的头像」】先取该佣兵头像（MercPortraitSprites 统一出口），
                // 让玩家一眼认出是谁的碎片；头像缺失才退回碎片底版（按稀有度取色）。
                {
                    var head = MercPortraitSprites.GetHead(item.DefId);
                    if (head != null) return head;
                    string pic = "普通";
                    if (MercRosterDefs.TryGetByHireId(item.DefId, out var mdef2))
                    {
                        if (mdef2.Rarity == MercRosterDefs.MercRarity.Legendary) pic = "传奇";
                        else if (mdef2.Rarity == MercRosterDefs.MercRarity.Rare) pic = "稀有";
                    }
                    return LoadResIcon("UI/Icons/MercFragmentBase/" + pic + "碎片");
                }
            case AdventureLogCurrencyShop.RewardKind.Badge:
                // 徽记图 = JobBadge/{职业}{档位}（普通/稀有/传奇），与里程店徽记同图
                return LoadResIcon(ContentPaths.Icons.JobBadge + "/" + item.DefId + item.Tier);
        }
        Debug.LogError($"[Phase3Panel] 货币店商品 {item.Id} 图标缺失");
        return null;
    }

    /// <summary>
    /// 【2026-11-29 主人反馈「里程商店的数后面加里程点数图标」】运行时在 Body 下挂图标，
    /// 按第一行数字末尾定位；不改 prefab。数字位数变化会随每次刷新重定位。
    /// </summary>
    void EnsureShopMileageIcon(int points)
    {
        var sp = CommonIconSprites.Mileage();
        if (sp == null || _body == null) return;
        if (_shopMileageIcon == null)
        {
            _shopMileageIcon = UiFactory.NewImage(_body.transform, "ShopMileagePointIcon", Color.white);
            var rt = _shopMileageIcon.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);   // Body 中心，与 MiddleLeft 正文同一坐标系
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(40f, 40f);   // 【2026-11-29 主人反馈「图标大点」】原 28
            _shopMileageIcon.preserveAspect = true;
            _shopMileageIcon.raycastTarget = false;
        }
        _shopMileageIcon.sprite = sp;
        _shopMileageIcon.gameObject.SetActive(true);

        // 【2026-11-29 主人反馈「图标被数字挡住，应在数字右边」】真根因：上一版量含 <size=36> 富文本的
        // 整行 preferredWidth，TextGenerator 对富文本标签的宽度口径偏小 → 图标落回数字里。
        // 修法：拆两段按各自字号量——前缀「日志里程点数：」用正文 24，数字用 size=36，相加即数字右缘。
        // 不读 TextGenerator 字符表（本引擎无 chars 属性）；只量宽，不写死任何坐标。
        var settings = _body.GetGenerationSettings(new Vector2(99999f, 99999f));
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        var gen = _body.cachedTextGeneratorForLayout;
        float ppu = _body.pixelsPerUnit > 0.01f ? _body.pixelsPerUnit : 1f;
        // 【2026-11-29 主人「图标太靠上」】总量三行文本高（在改 fontSize 前量，保留正文 24 基准），
        // 用于算第一行中心 Y；原代码把「第一行行高」当成「第一行中心」，图标被顶到面板顶。
        float bodyTextH = gen.GetPreferredHeight(_body.text, settings) / ppu;
        float prefixW = gen.GetPreferredWidth("日志里程点数：", settings) / ppu;
        settings.fontSize = 36;   // 与 pointsLine 的 <size=36> 同字号
        float numW = gen.GetPreferredWidth(points.ToString(), settings) / ppu;
        float lineW = prefixW + numW;
        if (lineW <= 0f) lineW = _body.rectTransform.rect.width * 0.77f;   // 字体首帧未就绪兜底
        // 【2026-11-29 主人「图标太靠上」】Body 是 MiddleLeft（垂直居中）：
        // 三行整体居中于 rect，第一行中心 = 总高/2 - 第一行行高/2（不是行高本身）。
        // 原写 firstLineH=36*lineSpacing=54 当 Y → 图标顶到第一行的上沿之上，看着「太靠上」。
        float firstLineH = 36f * Mathf.Max(1f, _body.lineSpacing);
        float firstLineCenterY = bodyTextH > firstLineH
            ? (bodyTextH - firstLineH) * 0.5f : firstLineH * 0.5f;
        float x = lineW - _body.rectTransform.rect.width * 0.5f + 20f + 6f;   // 图标半宽 20 + 6 呼吸
        _shopMileageIcon.rectTransform.anchoredPosition = new Vector2(x, firstLineCenterY);
    }

    /// <summary>
    /// 里程商店三把武器（杖/盾/弓）共用的进化确认弹窗（2026-11-29 主人拍板）。
    /// 内容四块：下一档名字 / 属性 / 「可升阶」 / 花费，按钮首次「购买」、之后「升阶」。
    /// 成功不关窗：图标播一次佣兵升级同款粒子 + 属性原地刷新为下一档，玩家可继续连点；
    /// toast 由发货出口统一弹，满阶或点数不足才关窗。
    /// </summary>
    void OpenMileageUpgradePopup(bool isStaff, int weaponIdx)
    {
        var mile = isStaff ? default(AdventureLogMileage.WeaponMilestone) : AdventureLogMileage.WeaponMilestones[weaponIdx];
        string grantKey = isStaff ? SpecialWeapons.GrantKey : mile.GrantKey;
        int cur = isStaff ? SpecialWeapons.GetStaffTier() : AdventureLogMileage.GetMilestoneTier(grantKey);
        bool can = isStaff ? SpecialWeapons.CanUpgradeStaff(out _)
                           : AdventureLogMileage.CanUpgradeMilestone(mile, out _);
        if (!can)
        {
            UIManager.Instance?.ShowToast(cur >= SpecialWeapons.StaffTierMax ? "已达最高品阶" : "暂不可进化");
            return;
        }

        int next = cur + 1;
        int cost = SpecialWeapons.CostForTier(next);
        Rarity nextRarity = SpecialWeapons.RarityForTier(next);
        // 【2026-11-29 主人反馈「重要字变色、排版别都混在一起」】属性行与花费数字走亮金，
        // 三块信息之间插空行分组（Body 字号 25、行距 1.2 → 4 行），不压到上移后的按钮区。
        // 【2026-11-29 主人反馈「标题已写兑换暮火之杖，图标下面别再写名字」】武器名整行删掉。
        // 富文本预制体已开 m_RichText: 1。
        string goldHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Gold);
        string priceHex = ColorUtility.ToHtmlStringRGB(PriceColorHex);
        // 【2026-11-29 主人反馈「文案有点少 / 把 50 点数放到购买按钮上面」】
        // 正文只留属性（主属性 + 模板副属性 + 下一阶变化）与「兑换后自动装备」；价格行改走 ShowChoice 的
        // priceLabel/priceIcon，挂按钮上方。值与发货实例同源（TierMainValue / 模板 baseAttr），不写死。
        string body = $"<color=#{goldHex}>{UpgradeAttrLine(isStaff, weaponIdx, cur, next)}</color>";

        // 【2026-11-29 主人拍板】里程商店三把武器的弹窗底框换成像素幻想宠物头像框（九宫格切片现成）。
        var frameSp = Resources.Load<Sprite>("UI/Pet/像素幻想宠物头像框");
        if (frameSp == null) Debug.LogError("[Phase3Panel] 里程商店弹窗底框缺图 UI/Pet/像素幻想宠物头像框");
        StaminaConfirmPopup.ShowChoice(
            isStaff ? "兑换暮火之杖" : "兑换里程武器",
            body,
            cur <= 0 ? "购买" : "升阶",
            "取消",
            () =>
            {
                bool ok;
                string msg;
                int newTier;
                if (isStaff) ok = SpecialWeapons.TryUpgradeStaff(out msg, out newTier);
                else ok = AdventureLogMileage.TryUpgradeMilestone(weaponIdx, out msg, out newTier, out _);
                if (!ok) { UIManager.Instance?.ShowToast(msg ?? "进化失败，请稍后重试"); return; }

                // 成功 toast 已在发货出口统一弹；粒子挂在弹窗图标节点上才有弹窗层级。
                var iconRoot = StaminaConfirmPopup.NoticeIconRoot;
                if (iconRoot != null) StartCoroutine(MileageUpgradeFx.PlayOnce(iconRoot));
                RefreshPanel(false);
                _host?.RefreshAfterPhase3();

                bool canNext = isStaff ? SpecialWeapons.CanUpgradeStaff(out _)
                                       : AdventureLogMileage.CanUpgradeMilestone(mile, out _);
                // 还能继续进化就原地刷新弹窗下一档；满阶 / 点数不足才收窗。
                if (newTier < SpecialWeapons.StaffTierMax && canNext)
                    OpenMileageUpgradePopup(isStaff, weaponIdx);
                else
                    StaminaConfirmPopup.Close();
            },
            null, null, keepOpenOnOk: true, icon: NextTierIcon(isStaff, weaponIdx), panelSprite: frameSp,
            // 【2026-11-29 主人「图标和下面正文往下移一行」】图标与正文同一参数整体下移：
            // 30 → 60（正文行高 25×1.2=30，正好一行）；bodyShift 只管正文额外微调，保持 12 不动。
            minPanelHeight: 560f, panelPpu: 0.41f, bodyExtraShift: 60f,
            iconFrame: EquipRarityFrame.SpriteOf(nextRarity), buttonLift: 40f, buttonCenter: 0.30f,
            titleDrop: 50f, priceIcon: CommonIconSprites.Mileage(), bodyShift: 12f,
            priceLabel: $"需 <color=#{priceHex}><b>{cost}</b></color>",
            titleColor: RarityPalette.Get(nextRarity));
    }

    /// <summary>弹窗图标：同一把武器各档位共用模板图标，走模板真源，不手写路径。</summary>
    Sprite NextTierIcon(bool isStaff, int weaponIdx)
    {
        var tpl = isStaff ? SpecialWeapons.EnsureTwilightTemplate()
                          : ConfigManager.Instance?.GetEquipTemplate(AdventureLogMileage.WeaponMilestones[weaponIdx].TemplateId);
        return tpl != null ? tpl.icon : null;
    }

    /// <summary>
    /// 弹窗属性行：直接读档位目标值（<see cref="SpecialWeapons.TierMainValue"/>），
    /// 与发货实例同一真源 —— 不能再用「模板值×稀有度系数」，那样弹窗显示 5→9、实际发 36→46，玩家一眼看出对不上。
    /// 只展示确定性主属性，不展开随机词条。
    /// </summary>
    string UpgradeAttrLine(bool isStaff, int weaponIdx, int cur, int next)
    {
        var tpl = isStaff ? SpecialWeapons.EnsureTwilightTemplate()
                          : ConfigManager.Instance?.GetEquipTemplate(AdventureLogMileage.WeaponMilestones[weaponIdx].TemplateId);
        if (tpl == null) return "属性随品阶提升";
        AttrType main = isStaff ? AttrType.MagicAttack
                      : (weaponIdx == 0 ? AttrType.Defense : AttrType.Attack);
        float newVal = SpecialWeapons.TierMainValue(next, main);
        // 【2026-11-29 主人「第一次购买只显示当前的攻击和属性；已经进阶时显示对比的属性」】
        // 首购 cur=0（还没武器）：只写新武器当前档属性，不写 0 → 36 这种凭空对比；
        // 已拥有后再升阶才写「当前档 → 下一档」的真实对比。
        // 副属性从模板 baseAttr 真源逐条列（暮火之杖 asset 有攻速 5%；盾/弓只有主属性一条，自动不显示）。
        float oldVal = cur <= 0 ? 0f : SpecialWeapons.TierMainValue(cur, main);
        // 【2026-11-29 主人选方案 B「文案太简单」】属性行加语义标签：「当前」指本档位数值，
        // 副属性用 + 表增益；末行「兑换后自动装备」与发货出口一致（两处发货都 TryEquipDirect）。
        string line = cur <= 0
            ? $"当前{EquipUiText.Attr(main)} {newVal:0}"
            : $"当前{EquipUiText.Attr(main)} {oldVal:0} → {newVal:0}";
        if (tpl.baseAttr != null)
        {
            foreach (var b in tpl.baseAttr)
            {
                if (b == null || b.attrType == main) continue;   // 主属性已按档位真源显示，不重复
                // 【2026-11-29 主人「副属性改成按档位显示，跟弹窗一致」】副属性也乘档位稀有度系数
                // （不含随机星级），与发货实例 OverrideTierSubAttrs 同一乘数，弹窗值 = 穿上值。
                float subVal = b.value * SpecialWeapons.TierSubAttrMul(next);
                string extra = $"{EquipUiText.Attr(b.attrType)} +{EquipUiText.Value(b.attrType, subVal, b.isPercent)}";
                // 【2026-11-29 主人「正文都挤到一起」】副属性前插空行分组，与主属性行拉开。
                if (!line.Contains(extra)) line += "\n\n" + extra;
            }
        }
        return line + "\n兑换后自动装备";
    }

    /// <summary>
    /// 里程商店商品名的稀有度文字色（2026-10-24 主人拍板：列表里的字按稀有度变）。
    /// 高级招募卷轴 / 天赋石（主人点名算稀有）与遗忘药水（同档周限 1 高稀有消耗品）= 稀有蓝；
    /// 其余商品保持预制体奶油原色（普通档不改观感）。色值只问 RarityPalette 唯一口径，不在这里抄 hex。
    /// </summary>
    static Color ShopItemLabelColor(string itemId)
    {
        // 【2026-11-13】法系徽记三档按稀有度变色（沿用 10-24 拍板「列表里的字按稀有度变」）：
        // 中级=稀有蓝、高级=传奇金，低级保持奶油原色。
        if (AdventureLogMileageShop.TryParseBadgeItemId(itemId, out _, out var bRar))
        {
            if (bRar == MercRosterDefs.MercRarity.Legendary) return RarityPalette.Legendary;
            if (bRar == MercRosterDefs.MercRarity.Rare) return RarityPalette.Rare;
            return CreamColor;
        }
        switch (itemId)
        {
            case "scroll_l":       // 高级招募卷轴（招募传奇佣兵）
            case "mats_3":         // 天赋石×3
            case "forget_potion":  // 遗忘药水（洗天赋，500 点/周限 1）
                return RarityPalette.Rare;
            default:
                return CreamColor;
        }
    }

    /// <summary>商品图标：按商品 Id 取项目通用图标（取不到报错，不兜底图）。</summary>
    static Sprite ShopIconFor(string id)
    {
        switch (id)
        {
            case "gold_bag": return CommonIconSprites.Load("icon_gold");
            case "mats_3": return CommonIconSprites.Load("icon_talent_stone");
            case "stamina_1": return LoadResIcon("UI/Art/Icons/Common/icon_stamina_potion");
            case "scroll_c": return CommonIconSprites.Load("icon_hire_scroll");
            // 高级招募卷轴：主人 2026-10-17 新图（与战斗掉落同图），缺了回退普通雇佣卷轴
            case "scroll_l":
                var adv = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
                return adv != null ? adv : CommonIconSprites.Load("icon_hire_scroll");
            // 遗忘药水（2026-10-21 主人拍板：洗天赋消耗道具，里程商店 500 点/周限 1）
            case "forget_potion": return LoadResIcon("UI/Art/Icons/Common/yiwangyaoshui");
            default:
                // 2026-11-13 法系徽记三档：图标文件「{职业}{档位}.png」（6 职业 × 3 档已齐），按 id 解析职业+档位
                if (AdventureLogMileageShop.TryParseBadgeItemId(id, out var iJob, out var iRar))
                    return LoadResIcon(ContentPaths.Icons.JobBadge + "/" + iJob + MercStarDefs.BadgeTierOf(iRar));
                Debug.LogError($"[Phase3Panel] 里程商店商品 {id} 缺图标配置（ShopIconFor 未收录）");
                return null;
        }
    }

    static Sprite LoadResIcon(string resPath)
    {
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null) Debug.LogError($"[Phase3Panel] 缺图标 Resources/{resPath}");
        return sp;
    }

    // =====================================================================
    // 2026-10-20 主人拍板：8 个 UI 预制体一键生成脚本全部删除（含本面板的
    // Phase3PanelPrefabBuilder 与 BuildHierarchy 构建段），预制体以磁盘手工版为唯一真源。
    // =====================================================================
}
