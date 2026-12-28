using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险日志：以 Resources/Prefabs/Town/AdventureLogUI 预制体为准。
/// 只绑定节点、改显隐/文本；不重建层级、不覆盖预制体资源。
/// </summary>
public class AdventureLogUI : MonoBehaviour, ITownPage
{
    public static AdventureLogUI Instance { get; private set; }
    public MainNavTab Tab => MainNavTab.Log;

    public bool IsPageVisible =>
        gameObject.activeInHierarchy && _root != null && _root.activeSelf;

    public string CurrentTabName =>
        (int)_tab >= 0 && (int)_tab < TabNames.Length ? TabNames[(int)_tab] : "";

    public string BodyText => _probeBody ?? "";

    /// <summary>
    /// 【2026-11-29 主人报「第一次点商店先闪一下冒险日志界面再自动进商店」】
    /// 从城镇直接开商店时，日志页必须先 ShowPage（商店面板是它的子节点），
    /// 以前靠协程等 2 帧 → 玩家看见日志页闪一下。改为「挂一个待办标记，ShowPage 末尾同帧直接弹商店」，
    /// 页面显示与商店弹出在同一帧完成，肉眼看不到中间态。
    /// </summary>
    bool _shopAfterShow;
    int _shopAfterShowFrame;   // 请求时的帧号：超过若干帧还没 ShowPage 就作废，防切页被取消后「下次开日志莫名弹商店」

    /// <summary>
    /// 【2026-12-19 主人拍板「商店关闭回到来源界面」；2026-12-28 显式化】本次商店是不是从主界面入口「借道」本页打开的：
    /// true = 关闭商店后连本页一起收掉、回到主界面；false（日志页侧栏 Emblem 直开 / 引导路径已在日志页）= 关了商店留在日志页。
    /// 由 <see cref="OpenMileageShop(bool)"/> 按入口显式设置，HidePage 一并清掉防残留。
    /// </summary>
    public bool ShopReturnToMain { get; internal set; }

    /// <summary>请求：本页下次 ShowPage 末尾直接把里程商店弹出来（城镇商店入口用）。</summary>
    public void RequestShopOnNextShow()
    {
        _shopAfterShow = true;
        _shopAfterShowFrame = Time.frameCount;
    }

    enum LogTab
    {
        MainStory = 0,
        SideStory = 1,
        Monster = 2,
        Merc = 3,
        Achievement = 4,
        World = 5
    }

    struct LogRow
    {
        public string Title;
        public string Progress;
        public string Detail;
        // 2026-10-31 主人报「点任务条后当前目标只显示进行中，没写怎么做什么的」：
        // 行新增「点击后当前目标槽该显示什么」，点击卡片时不再拿进度字凑数。
        public string Objective;
        public bool Locked;
        public string AchId;
        /// <summary>世界页条目在 AdventureLogCatalog.World 的下标；-1 = 非世界行（2026-11-01 主人拍板：世界页点行改走怪物信息弹窗）。</summary>
        public int WorldIndex;
        /// <summary>主线/支线任务行：主线=任务表 id（quest.csv），支线=岛 id 数字串；null = 非任务行。2026-11-01 主人拍板「不能有两套主线支线」：与主界面任务栏同源，点行弹详情。</summary>
        public string QuestId;
        /// <summary>QuestId 非空时生效：true = 主线任务，false = 支线岛。</summary>
        public bool QuestMain;
        /// <summary>【2026-11-07 主人拍板】成就行：已领取 → 整条压暗并沉到列表底部。</summary>
        public bool Claimed;
        /// <summary>【2026-11-07 主人拍板】成就行：可领取 → 右上角挂红点。</summary>
        public bool Claimable;
    }

    static readonly string[] TabNames =
    {
        "主线", "支线", "怪物", "佣兵", "成就", "世界"
    };

    GameObject _root;
    Text _activeTitle;
    Text _activeDesc;
    Text _activeObj;
    Text _activeProg;
    // 2026-10-22 主人拍板：Paper 顶部的「进行中」小标头改为显示当前页签名（主线/支线/成就…）
    Text _ongoingHeader;
    // 【2026-11-25 主人手加 biaotou/dianshu 节点】首页顶部常驻的当前收集里程；节点样式全由预制体定，代码只写文案。
    Text _mileageText;
    // 【2026-11-29】dianshu 数字后的里程点数图标（运行时建，不改 prefab；挂在文字下按实际渲染宽度定位）
    Image _mileageIcon;
    Transform _listContent;
    GameObject _claim;
    // 【2026-11-12 主人拍板】主线/支线行内「可领取」按钮不再代码画色块，
    // 统一克隆成就页手做的 ClaimAch 按钮（同一张图/同一套字），Bind 时挂一份不显示的模板。
    GameObject _claimButtonTemplate;
    // 领取按钮置灰（2026-10-20 主人要求）：无可领成就时按钮变灰不可点。
    // 缓存「领取」文字原色，禁用时乘灰、恢复时原样还原；红点子节点不在此列（只处理 Text）。
    readonly Dictionary<int, Color> _claimTextBaseColors = new Dictionary<int, Color>();
    static readonly Color ClaimGrayMultiplier = new Color(0.45f, 0.45f, 0.45f, 0.9f);
    GameObject _rowTemplate;
    string _probeBody;
    readonly List<GameObject> _tabSelectGems = new List<GameObject>();
    readonly List<GameObject> _spawnedRows = new List<GameObject>();
    /// <summary>【2026-11-22】当前已渲染行的原始快照（下标与 _spawnedRows 一一对应）。
    /// 给 QuestClaimButtonRect() 按任务 id 精确定位用；ApplyRowState 里对 Claimable 的置 false 是值拷贝，不污染这里。</summary>
    readonly List<LogRow> _rowData = new List<LogRow>();
    LogTab _tab = LogTab.MainStory;
    bool _preloaded;
    bool _bound;
    ScrollRect _scroll;
    Image _tabIllustration;
    GameObject _paper;
    GameObject _activeCard;
    AdventureLogCodexPanel _codex;
    AdventureLogPhase3Panel _phase3;
    bool _logChromeOpen;

    const float FrameTopReserveWithBar = 120f;
    // 2026-10-22 主人拍板：日志全屏打开也按状态栏/刘海预留 100px（原 8px 会把标题横幅怼进状态栏）
    const float FrameTopReserveLogOpen = 100f;
    const float FrameBottomReserve = 150f;
    const float FrameSidePad = 16f;
    // 列表首行章节头向上溢出约 52px，Content 顶部至少留这么多，否则被 Viewport 裁
    const int ListTopPadding = 56;

    public void PreloadOnce()
    {
        if (_preloaded) return;
        BindPrefab();
        HidePage();
        _preloaded = true;
    }

    public void ShowPage()
    {
        BindPrefab();
        TownSaveAlign.AlignAll();
        AdventureLogAchievements.EvaluateAll();
        AdventureLogMileageShop.EnsureWeek();
        if (_root != null) _root.SetActive(true);
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        var hall = GetComponentInParent<GuildHallUI>();
        if (hall != null)
            TownSharedChrome.RaiseSharedChrome(hall.transform);
        SetLogChrome(true);
        TownPageDim.Ensure(transform);
        // 只在编辑器失效：运行时清缓存会让底栏下次点击重新 Resources.Load 图集，造成一次卡顿
#if UNITY_EDITOR
        MainBottomNav.InvalidateNavBgCache();
#endif
        MainBottomNav.Instance?.SetSelected(MainNavTab.Log, notify: false);
        EnsureFrameClearsChrome();
        EnsureCloseButtonPosition();
        EnsureSidebarLayout();
        _phase3 = AdventureLogPhase3Panel.Ensure(this);
        RedDot.RefreshCommon();
        BindSidebarTabIcons();
        SelectTab(LogTab.MainStory, force: true);
        // 末尾同帧弹商店（城镇商店入口挂的待办）：ShowPage 内的 SelectTab 已把面板收起，这里再弹才不会被收掉。
        if (_shopAfterShow)
        {
            // 只在「刚请求的这一次显示」生效：切页被取消/延迟太久时作废，免得下次开日志莫名弹商店。
            bool fresh = Time.frameCount - _shopAfterShowFrame <= ShopAfterShowFrameLimit;
            _shopAfterShow = false;
            if (fresh)
                OpenMileageShop(returnToMainOnClose: true);   // 主界面借道进来：关商店连本页收掉回主界面
        }
    }

    /// <summary>商店待办的有效帧窗口（切页罩子 1~2 帧 + 首次整页构建，给到 15 帧仍算同一次点击）。</summary>
    const int ShopAfterShowFrameLimit = 15;

    /// <summary>【2026-11-23】首次引导领奖步专用：只重建主线页行表。
    /// 不跑 ShowPage 那一整套（存档对齐/成就结算/抬层级/刷红点），避免引导遮罩期间的无谓副作用。
    /// 已停主线页 → 直接 RefreshBody；停在别的页 → 走 SelectTab 让页签高亮同步。
    /// </summary>
    public void RefreshMainForGuide()
    {
        if (_tab == LogTab.MainStory) RefreshBody();
        else SelectTab(LogTab.MainStory, force: true);
    }

    /// <summary>碎片/商店操作后刷新列表（不关弹层）。</summary>
    public void RefreshAfterPhase3()
    {
        if (!IsCodexTab(_tab))
            RefreshBody();
        RedDot.RefreshCommon();
    }

    public void HidePage()
    {
        _shopAfterShow = false;   // 页面收起：作废「下次显示直接弹商店」，防跑到别的页再回来莫名弹商店
        ShopReturnToMain = false; // 回源标记随页一起清，防残留误回主界面
        AchievementMilestoneUI.Hide();
        if (_root != null) _root.SetActive(false);
        gameObject.SetActive(false);
        SetLogChrome(false);
        EnsureFrameClearsChrome();
        EnsureCloseButtonPosition();
    }

    void SetLogChrome(bool logOpen)
    {
        bool changed = _logChromeOpen != logOpen;
        _logChromeOpen = logOpen;

        var hall = GuildHallUI.Instance;
        if (hall == null) return;

        if (changed)
            TavernUI.SetGuildHallOverlayMode(logOpen);

        // 【2026-12-25 主人拍板「冒险日志界面不要资源条」】
        // 旧写法 FindDeep("TopBar") 会命中 AdventureUI 内层同名节点，且 _logChromeOpen 幂等早退
        // 会让 ShowPage 前面的 RaiseSharedChrome 把大厅真顶条重新点亮 → 金币/钻石/体力又冒出来。
        // 改用与 RaiseSharedChrome 同一缓存（大厅根直系 TopBar）的 SetTopBarVisible：
        // 开日志每次都强制收整条顶条（连同 ResourceStrip 归还顶条），关日志只在真实开→关切换时还原（防预热 HidePage 误点亮别页顶条）。
        if (logOpen)
            ResourceStrip.Release();
        if (logOpen || changed)
            TownSharedChrome.SetTopBarVisible(hall.transform, !logOpen);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void BindPrefab()
    {
        if (_bound && _root != null) return;

        _root = transform.Find("Root")?.gameObject;
        if (_root == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到预制体 Root，请使用 Resources/Prefabs/Town/AdventureLogUI");
            return;
        }

        ConfigureHostCanvasOnce();

        _activeTitle = FindText("ActiveTitle");
        _activeDesc = FindText("ActiveDesc");
        var art = FindTransform("Art");
        _activeObj = art != null
            ? art.Find("Objective")?.GetComponent<Text>()
            : FindText("Objective");
        _activeProg = art != null
            ? art.Find("Progress")?.GetComponent<Text>()
            : FindText("Progress");

        _scroll = FindTransform("Scroll")?.GetComponent<ScrollRect>();
        _listContent = transform.Find("Root/Frame/Paper/Scroll/Viewport/Content");
        if (_listContent == null && _scroll != null)
            _listContent = _scroll.content;

        _paper = transform.Find("Root/Frame/Paper")?.gameObject;
        // 2026-10-31 实锤：OngoingHeader 实际挂在 Paper/bg 下，旧路径 Paper/OngoingHeader
        // 一直 Find 落空，顶部木牌永远显示预制体默认「进行中」、不随页签变。先查 bg/ 再兜旧路径。
        _ongoingHeader = _paper != null
            ? (_paper.transform.Find("bg/OngoingHeader")?.GetComponent<Text>()
               ?? _paper.transform.Find("OngoingHeader")?.GetComponent<Text>())
            : null;
        // 【2026-11-25】主人手加的 dianshu 节点：常驻显示当前收集里程。路径写死，找不到就报错，不静默。
        _mileageText = transform.Find("Root/Frame/biaotou/dianshu")?.GetComponent<Text>();
        if (_mileageText == null)
            Debug.LogError("[AdventureLogUI] 找不到 Root/Frame/biaotou/dianshu，顶部里程不显示");
        else
            EnsureMileageIcon();
        BindAchievementClaimButton();
        _activeCard = FindTransform("ActiveCard")?.gameObject;
        var frame = transform.Find("Root/Frame");
        if (frame != null)
            _codex = new AdventureLogCodexPanel(frame);
        HidePaper1Template();
        PrepareDoneTemplate();
        ApplyReadableFontSizes();
        EnsureLogChromeUsable();
        WireTabs();
        BindSidebarTabIcons();
        WireButtons();
        BindRewardRedDots();
        BindTabIllustration();
        // 2026-11-07 主人拍板：冒险日志其它页面用到同款「标签底」横条底的也一起 70% 不透明
        UiKeyedBackgrounds.ApplyLogBarAlphaToTree(transform);
        RedDot.RefreshCommon();
        _bound = true;
    }

    /// <summary>
    /// 成就领取：用用户手做的 Paper1/ClaimAch（小按钮「领取」）。
    /// Paper/ClaimAch 是旧大按钮，成就页隐藏，避免跟预制体不一致。
    /// </summary>
    void BindAchievementClaimButton()
    {
        var paper = transform.Find("Root/Frame/Paper");
        var legacy = paper != null ? paper.Find("ClaimAch") : null;
        var hand = transform.Find("Root/Frame/Paper1/ClaimAch");

        if (hand != null && paper != null)
        {
            if (legacy != null)
                legacy.gameObject.SetActive(false);
            // 在挪父 / 挂红点之前先克隆一份当模板，供每行 Progress 下复用同一颗手做按钮
            _claimButtonTemplate = Instantiate(hand.gameObject, transform, false);
            _claimButtonTemplate.name = "ClaimButtonTemplate";
            _claimButtonTemplate.SetActive(false);
            // 挂到 Paper 下，成就页关掉 Paper1 时按钮仍在；布局保持手做 Rect
            if (hand.parent != paper)
                hand.SetParent(paper, false);
            _claim = hand.gameObject;
            _claim.SetActive(false);
            return;
        }

        _claim = legacy != null ? legacy.gameObject : FindTransform("ClaimAch")?.gameObject;
        if (_claim != null)
            _claim.SetActive(false);
    }

    /// <summary>
    /// 右上插图：ActiveCard/mask/Image。统一走 UiKeyedBackgrounds。
    /// </summary>
    void BindTabIllustration()
    {
        var t = transform.Find("Root/Frame/Paper/ActiveCard/mask/Image");
        if (t == null) t = FindTransform("mask")?.Find("Image");
        _tabIllustration = t != null ? t.GetComponent<Image>() : null;
    }

    void ApplyTabIllustration()
    {
        if (_tabIllustration == null)
            BindTabIllustration();
        if (_tabIllustration == null) return;
        if (!IsCodexTab(_tab) && _activeCard != null && !_activeCard.activeSelf)
            _activeCard.SetActive(true);
        string key = CurrentTabName;
        if (string.IsNullOrEmpty(key)) return;
        if (UiKeyedBackgrounds.ApplyLogTabIllust(_tabIllustration, key))
        {
            _tabIllustration.enabled = true;
            _tabIllustration.color = Color.white;
            // 2026-10-31 晚 主人重摆预制体并拍板「一切以预制体为准」：这里只负责按页签换图，
            // 不再动插图 RectTransform（旧版按 mask 等比缩放/拉满卡宽的适配已删），
            // 尺寸、锚点、preserveAspect 全按主人在预制体里摆的来。
        }
        else
            Debug.LogWarning($"[AdventureLogUI] 缺少标签插图 {key}");
    }

    // 2026-10-31 晚：插图宽度适配整套（LayoutTabIllustration/LayoutIllustCaption/补算协程/
    // OnRectTransformDimensionsChange）已删 —— 主人重摆预制体后拍板「以预制体为准」，
    // 运行时不再重算插图与字幕几何，见 ApplyTabIllustration 内注释。

    bool IsCodexTab(LogTab tab) => tab == LogTab.Monster || tab == LogTab.Merc;

    // 2026-10-31 晚：以下两套运行时几何修正已删（主人在预制体里重摆了版面并拍板
    // 「一切以预制体为准」，运行时不得再覆盖）：
    // ① EnsureCaptionFollowsArt/ReparentCaptionUnderMask（10-22 字随图走的改挂）——
    //    ActiveTitle/ActiveDesc 留在预制体原挂点，主人已按比例锚好；
    // ② EnsurePaperTopLayout（10-24 页签/插图贴顶）——bg、mask 位置全按预制体。
    // ✅ 同晚主人授权已把预制体里 Paper/bg 与 ActiveCard/mask 的 y 锚点改成 1（锚纸顶，
    // 位置按 1280 高画布视觉等价换算：bg y=-49.876、mask y=+27.947），瘦屏机不再下坠，
    // 本文件运行时不再做任何几何补偿。

    void ApplyModeVisibility()
    {
        bool codex = IsCodexTab(_tab);
        if (_paper != null)
        {
            // 任务形态：Paper 列表；图鉴形态：隐藏列表区，保留 Paper 也可整隐
            var scroll = _paper.transform.Find("Scroll");
            // 同一实锤：隐藏也要走 bg/ 路径，否则图鉴页顶牌藏不掉。
            var ongoing = _paper.transform.Find("bg/OngoingHeader")
                          ?? _paper.transform.Find("OngoingHeader");
            if (scroll != null) scroll.gameObject.SetActive(!codex);
            if (ongoing != null) ongoing.gameObject.SetActive(!codex);
            if (_activeCard != null) _activeCard.SetActive(!codex);
        }
        if (codex)
        {
            _codex?.Ensure();
            if (_tab == LogTab.Monster)
                _codex?.ShowMonsters();
            else
                _codex?.ShowMercs();
        }
        else
        {
            _codex?.Hide();
            HidePaper1Template();
            if (_paper != null) _paper.SetActive(true);
        }
    }

    /// <summary>预制体 Paper1/怪物模板默认激活，非图鉴 Tab 必须整页关掉。</summary>
    void HidePaper1Template()
    {
        var paper1 = transform.Find("Root/Frame/Paper1");
        if (paper1 != null)
            paper1.gameObject.SetActive(false);
        var cell = paper1 != null
            ? paper1.Find("怪物") ?? paper1.Find("MonsterCell")
            : null;
        if (cell != null)
            cell.gameObject.SetActive(false);
    }

    void OnCodexSelect(string id, string title, string detail)
    {
        _probeBody = title + "\n" + detail;
    }

    void ConfigureHostCanvasOnce()
    {
        // 与角色/冒险/酒馆一致：嵌在大厅下走父 Canvas，避免独立 Canvas(sorting40)
        // 盖住底栏后底部留黑边，看起来整页「偏下」。不是摄像机问题。
        EnsureHostRect();
        TownPageCanvas.Configure(gameObject, 5, stripCanvasWhenNested: true);
        EnsureFrameClearsChrome();
    }

    /// <summary>预制体根曾存成 scale0 / 锚点 0,0 零尺寸，运行时先拉满父节点。</summary>
    void EnsureHostRect()
    {
        var rt = transform as RectTransform;
        if (rt == null) return;
        if (rt.localScale.sqrMagnitude < 0.0001f)
            rt.localScale = Vector3.one;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// Frame 按顶栏/底栏像素预留上移，与 CharacterUI(120/150) 对齐。
    /// 不改手做预制体资源，仅运行时纠正。
    /// </summary>
    void EnsureFrameClearsChrome()
    {
        float topReserve = _logChromeOpen ? FrameTopReserveLogOpen : FrameTopReserveWithBar;
        var frame = transform.Find("Root/Frame") as RectTransform;
        if (frame == null) return;
        frame.anchorMin = Vector2.zero;
        frame.anchorMax = Vector2.one;
        frame.pivot = new Vector2(0.5f, 0.5f);
        frame.anchoredPosition = Vector2.zero;
        frame.sizeDelta = Vector2.zero;
        frame.offsetMin = new Vector2(FrameSidePad, FrameBottomReserve);
        frame.offsetMax = new Vector2(-FrameSidePad, -topReserve);
    }

    /// <summary>
    /// 关闭钮在预制体里按顶栏留 120px 定位；日志全屏打开时顶距改为 100px（2026-10-22 安全区
    /// 预留，原 8px 会与状态栏/微信胶囊重叠），需把钮拉回外框右上角并避开胶囊。
    /// </summary>
    void EnsureCloseButtonPosition()
    {
        var close = transform.Find("Root/CloseButton") as RectTransform;
        if (close == null) return;
        close.anchorMin = new Vector2(1f, 1f);
        close.anchorMax = new Vector2(1f, 1f);
        close.pivot = new Vector2(1f, 1f);
        float topInset = _logChromeOpen ? FrameTopReserveLogOpen + 10f : 81f;
        close.anchoredPosition = new Vector2(-14f, -topInset);
        close.SetAsLastSibling();
    }

    void PrepareDoneTemplate()
    {
        if (_rowTemplate != null) return;
        var done = FindTransform("已完成");
        if (done == null) return;

        if (_listContent != null && done.parent != _listContent)
            done.SetParent(_listContent, false);

        var le = done.GetComponent<LayoutElement>();
        if (le == null) le = done.gameObject.AddComponent<LayoutElement>();
        float h = Mathf.Max(72f, ((RectTransform)done).rect.height);
        if (h < 8f) h = 88f;
        le.minHeight = h;
        le.preferredHeight = h;
        le.flexibleWidth = 1f;

        // 首行章节头（di 牌 + DoneHeader 文案，scale 1.5）挂在行顶并向上溢出约 52px，
        // 而 Content 顶部 padding 只有 6：列表归顶时章节头上半截被 Viewport Mask 裁掉。
        // 运行时给 Content 补足表头留白，不改预制体文件。
        if (_listContent != null)
        {
            var vlg = _listContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null && vlg.padding.top < ListTopPadding)
                vlg.padding = new RectOffset(
                    vlg.padding.left, vlg.padding.right, ListTopPadding, vlg.padding.bottom);
        }

        _rowTemplate = done.gameObject;
        _rowTemplate.SetActive(false);

        // 2026-10-20 主人拍板：标题 Objective 的运行时改写已删，行内排版以预制体为准。
        // 仅保留 Progress 状态字兜底：预制体状态框按"0/1"这类短字设计，
        // 支线/成就页右侧放的是长解锁条件（十几个字），窄框放不下会换行挤成一团，
        // 这里把框收进行内右端加宽到 264 并开 BestFit，只动这一项。
        var prog = done.Find("Progress");
        if (prog != null)
        {
            var prt = (RectTransform)prog;
            prt.anchorMin = new Vector2(1f, 0.5f);
            prt.anchorMax = new Vector2(1f, 0.5f);
            prt.pivot = new Vector2(1f, 0.5f);
            prt.anchoredPosition = new Vector2(-16f, -10f);
            prt.sizeDelta = new Vector2(264f, 44f);
            var pt = prog.GetComponent<Text>();
            if (pt != null)
            {
                pt.alignment = TextAnchor.MiddleRight;
                pt.horizontalOverflow = HorizontalWrapMode.Wrap;
                pt.resizeTextForBestFit = true;
                pt.resizeTextMinSize = 16;
                int baseSize = Mathf.RoundToInt(pt.fontSize);
                pt.resizeTextMaxSize = Mathf.Clamp(baseSize, 20, 64);
            }
        }
    }

    /// <summary>
    /// 冒险日志可点性修复（不改预制体）：
    /// Paper / Paper1 是全屏拉伸容器，自身 Image 参与射线且渲染序压在 Sidebar 之上，
    /// 点击命中后沿父链找不到 Button 就被吞掉 —— 左侧标签永远点不到。关掉容器自身
    /// 的 raycast（子级滚动区/按钮/格子都是后代，不受影响）；横幅 bg 与标题 Text 同理。
    /// // 2026-10-23 主人拍板：标题字号/框以预制体为准，删除运行时 BestFit 与定框改写
    /// </summary>
    void EnsureLogChromeUsable()
    {
        DisableOwnRaycast(_paper);
        DisableOwnRaycast(transform.Find("Root/Frame/Paper1")?.gameObject);

        var biaotou = transform.Find("Root/Frame/biaotou");
        if (biaotou == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到 Root/Frame/biaotou，横幅射线修复跳过");
            return;
        }

        var bgTr = biaotou.Find("bg");
        var bgImg = bgTr != null ? bgTr.GetComponent<Image>() : null;
        if (bgImg != null) bgImg.raycastTarget = false;

        var t = FindBannerTitle(biaotou);
        if (t == null)
        {
            Debug.LogError("[AdventureLogUI] Root/Frame/biaotou 下找不到 Title (1) 或任何 Text，标题射线修复跳过");
            return;
        }
        t.raycastTarget = false;
    }

    // 2026-10-23 主人拍板：横幅标题查找统一出口（优先 Title (1)，退化取 biaotou 下第一个 Text），射线修复与文案切换共用
    static Text FindBannerTitle(Transform biaotou)
    {
        var titleTr = biaotou.Find("Title (1)");
        if (titleTr == null)
        {
            // 名字对不上时退化为取 biaotou 下的第一个 Text
            for (int i = 0; i < biaotou.childCount && titleTr == null; i++)
            {
                var c = biaotou.GetChild(i);
                if (c.GetComponent<Text>() != null) titleTr = c;
            }
        }
        return titleTr != null ? titleTr.GetComponent<Text>() : null;
    }

    static void DisableOwnRaycast(GameObject go)
    {
        if (go == null) return;
        var img = go.GetComponent<Image>();
        if (img != null) img.raycastTarget = false;
    }

    /// <summary>
    /// 仅纠正标题横幅(biaotou)：Frame 被运行时拉满后，预制体按旧 Frame 尺寸摆的横幅
    /// 会跟着 Frame 中心上漂，这里按 2026-10-25 主人拍板钉成预制体观感——骑跨 Frame 左上角。
    /// 2026-10-16 主人拍板：左侧标签按预制体排版走 —— Tabs 容器与 Tab0~5 的
    /// 锚点/位置/尺寸一律不再被代码改写（9-19 引入、10-15 调整的运行时重排已整段移除）。
    /// </summary>
    void EnsureSidebarLayout()
    {
        var frame = transform.Find("Root/Frame") as RectTransform;
        if (frame == null) return;

        // 标题横幅：恢复预制体观感——骑跨 Frame 左上角（2026-10-25 主人拍板）。
        // 10-16 旧钉位取「框内左上内缩 10px」，运行时横幅整个挪进框内挂在边框下沿，
        // 与预制体骑跨框角（上探约 49 / 垂下约 54）不符，且该差异与分辨率无关。
        // 几何从预制体实测值反推：bg 中心 y = headerH/2 − 54（垂下 54，其余上探框顶）。
        // 2026-10-25 二次拍板：左侧绶带贴齐屏幕左边缘——Frame 左缘被 FrameSidePad 内缩，
        // x 取 bg半宽 − FrameSidePad，任何分辨率下绶带左端都顶到画布 x=0（原框左内缩 30 已废）。
        const float HeaderInsideDrop = 54f; // 横幅垂进框顶以内的部分（2026-12-28 主人报「冒险日志标头偏上」：34→54，横幅整体下移 20px，回到 11-13 之前的钉位）
        var biaotou = frame.Find("biaotou") as RectTransform;
        if (biaotou == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到 Root/Frame/biaotou，横幅钉位跳过");
            return;
        }
        var bgTr = biaotou.Find("bg") as RectTransform;
        if (bgTr == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到 Root/Frame/biaotou/bg，横幅高度无法实测，钉位跳过");
            return;
        }
        float headerH = bgTr.rect.height;
        biaotou.anchorMin = biaotou.anchorMax = new Vector2(0f, 1f);
        biaotou.pivot = new Vector2(0.5f, 0.5f);
        biaotou.anchoredPosition = new Vector2(bgTr.rect.width * 0.5f - FrameSidePad, headerH * 0.5f - HeaderInsideDrop);
        biaotou.SetAsLastSibling(); // 横幅最上，但已不与标签重叠
    }

    /// <summary>
    /// 2026-10-23 主人拍板：标头常显、文案随页切换（替代 2026-10-16 图鉴页隐藏横幅的旧案）。
    /// 怪物/佣兵图鉴页顶部也要有横幅标头，所以 biaotou 不再因页隐藏；
    /// 只改标题 Text.text（怪物图鉴/佣兵图鉴/冒险日志），字号/颜色/RectTransform 一律不碰。
    /// </summary>
    void ApplyBannerVisibility()
    {
        var frame = transform.Find("Root/Frame");
        var biaotou = frame != null ? frame.Find("biaotou") : null;
        if (biaotou == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到 Root/Frame/biaotou，横幅文案切换跳过");
            return;
        }
        biaotou.gameObject.SetActive(true); // 常显：所有页（含怪物/佣兵图鉴）都保留标头

        var t = FindBannerTitle(biaotou);
        if (t == null)
        {
            Debug.LogError("[AdventureLogUI] Root/Frame/biaotou 下找不到 Title (1) 或任何 Text，横幅文案无法切换");
            return;
        }
        switch (_tab)
        {
            case LogTab.Monster: t.text = "怪物图鉴"; break;
            case LogTab.Merc: t.text = "佣兵图鉴"; break;
            default: t.text = "冒险日志"; break;
        }
    }

    void WireTabs()
    {
        _tabSelectGems.Clear();
        var tabs = transform.Find("Root/Frame/Sidebar/Tabs");
        if (tabs == null) return;

        for (int i = 0; i < TabNames.Length; i++)
        {
            var tab = tabs.Find("Tab" + i);
            if (tab == null) continue;
            var gem = tab.Find("Gem");
            _tabSelectGems.Add(gem != null ? gem.gameObject : null);
            var btn = tab.GetComponent<Button>();
            if (btn == null) btn = tab.gameObject.AddComponent<Button>();
            int idx = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => SelectTab((LogTab)idx));
        }
    }

    void BindSidebarTabIcons()
    {
        ApplySidebarTabIcon(2, "怪物");
        ApplySidebarTabIcon(3, "佣兵");
    }

    void ApplySidebarTabIcon(int tabIndex, string tabKey)
    {
        var tab = transform.Find($"Root/Frame/Sidebar/Tabs/Tab{tabIndex}");
        if (tab == null) return;
        var icon = tab.Find("icon")?.GetComponent<Image>()
                   ?? tab.Find("Icon")?.GetComponent<Image>();
        if (icon == null)
        {
            for (int i = 0; i < tab.childCount; i++)
            {
                var img = tab.GetChild(i).GetComponent<Image>();
                if (img != null && img.gameObject.name.IndexOf("icon", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    icon = img;
                    break;
                }
            }
        }
        if (icon == null) return;
        var sp = UiKeyedBackgrounds.LogTabSidebarIcon(tabKey);
        if (sp == null)
            sp = UiKeyedBackgrounds.LogTabIllust(tabKey);
        if (sp == null) return;
        icon.sprite = sp;
        icon.enabled = true;
        icon.color = Color.white;
        icon.preserveAspect = true;
        var rt = icon.rectTransform;
        if (rt != null)
            rt.sizeDelta = new Vector2(44f, 45f);
    }

    void WireButtons()
    {
        var claim = _claim != null ? _claim.GetComponent<Button>() : null;
        if (claim != null)
        {
            claim.onClick.RemoveAllListeners();
            claim.onClick.AddListener(() =>
            {
                // 【2026-11-12】领到的东西统一由 ClaimAll 弹「获得奖励」窗，这里只在没领到时给提示
                int n = AdventureLogAchievements.ClaimAll(out _);
                if (n <= 0)
                {
                    if (AdventureLogMileage.HasUnclaimedLevel())
                        UIManager.Instance?.ShowToast("成就已领完，日志里程奖励请在世界/成就页查看");
                    else
                        UIManager.Instance?.ShowToast("暂无可领成就奖励");
                }
                RefreshBody();
                RedDot.RefreshCommon();
            });
            // 按钮图与文案以预制体为准，禁止改 Text / 放大
        }

        var close = transform.Find("Root/CloseButton")?.GetComponent<Button>();
        if (close != null)
        {
            close.onClick.RemoveAllListeners();
            close.onClick.AddListener(() =>
            {
                HidePage();
                TownHubController.Instance?.OpenGuild();
            });
        }

        // 侧栏 Emblem 徽记 → 里程商店入口（2026-10-20 主人拍板，图/排版以预制体为准）
        var emblem = transform.Find("Root/Frame/Sidebar/Emblem");
        if (emblem != null)
        {
            var ebtn = emblem.GetComponent<Button>();
            if (ebtn == null) ebtn = emblem.gameObject.AddComponent<Button>();
            ebtn.transition = Selectable.Transition.None;
            ebtn.onClick.RemoveAllListeners();
            ebtn.onClick.AddListener(OpenMileageShop);
            // 【2026-12-22 主人拍板】引导期商店可用，只是显示暗 → 强制亮 + 可点
            //
            // 【2026-12-25 取证说明 · 供手动验证参考（以下仅注释，未改运行逻辑）】
            // 1) 为什么 12-22 这次调整没根治「图标发暗」：
            //    - 本方法 WireButtons() 只被 BindPrefab() 调一次（受 `_bound` 守卫），
            //      下面这行 `emblemImg.color = Color.white` 也只在首次绑定那一刻写一次；
            //      之后运行时若有别的逻辑改颜色，没有任何代码把它拉回来。
            //    - `ebtn.transition = Selectable.Transition.None` 只保证 Button 状态色不再染色，
            //      管不到 `Image.color` 被别处赋值、父/自身 `CanvasGroup.alpha`、材质或上层盖图。
            // 2) 已排查排除的项（离线实例化 + Play 模式实测）：
            //    - 预制体本体：Emblem Image.color=(1,1,1,1)、材质=Default UI Material(UI/Default)、
            //      无子物体、无自定义 BaseMeshEffect、父链无 CanvasGroup；
            //    - 兜底环境下实机渲染图标是亮的（Play 抓屏图标亮部均值 RGB≈221,210,107）。
            //    - 用户暗图截图与亮图精确配准（NCC≈0.96）：图标四周木底 RGB 误差≤0.05（完全没变），
            //      说明不是全屏/侧栏黑遮罩或引导四条黑带压暗；只有图标矩形内被暖色调暗（B 掉得比 R 多）。
            // 3) 手动验证时若图标仍暗，请在 Play 中选中节点
            //    `Root/Frame/Sidebar/Emblem` 现场看 Inspector（对比它是怎么变的）：
            //    ① `Image → Color` 是否变成非白（注意 RGB 和 A 是否小于 1）；
            //    ② `CanvasRenderer` 实际色 / 是否新冒出 `CanvasGroup`（看 alpha）或子物体 Image；
            //    ③ `Button` 是否被别的通用脚本改回 ColorTint（transition != None）或被按压反馈残留颜色；
            //    ④ 若 Inspector 全白但仍暗 → 在 Frame Debugger / 层级里找盖在图标上方的透明 Image 或材质。
            // 4) 位置口径：主人 12-24 已在预制体手调 Emblem 为
            //    anchor y=0、anchoredPosition=(9,39)、pivot=(0.5,0)、scale=1.3。
            //    【2026-12-28 主人报「商店位置偏上」】旧代码每次首绑把它覆盖回 anchor y=0.15 / pos(9,0)，
            //    比预制体高约 129px；现已移除该覆盖，一律以预制体手调位置为准（代码不再动位置）。
            ebtn.interactable = true;
            var emblemImg = emblem.GetComponent<Image>();
            if (emblemImg != null) emblemImg.color = Color.white;
        }
        else
            Debug.LogError("[AdventureLogUI] 预制体缺 Root/Frame/Sidebar/Emblem，里程商店入口接不上");
    }

    /// <summary>从冒险日志页内打开里程商店（侧栏 Emblem / 引导）：关商店留在本页。</summary>
    public void OpenMileageShop() => OpenMileageShop(returnToMainOnClose: false);

    /// <summary>
    /// 里程商店唯一打开出口：returnToMainOnClose=true = 从主界面借道进来，关商店回主界面；
    /// false = 已在冒险日志页内打开，关商店回冒险日志页。
    /// </summary>
    public void OpenMileageShop(bool returnToMainOnClose)
    {
        ShopReturnToMain = returnToMainOnClose;
        _phase3 = AdventureLogPhase3Panel.Ensure(this);
        _phase3?.OpenShopPanel();
    }

    /// <summary>
    /// 领取按钮置灰：没有可领成就时 Button.interactable=false（走预制体自带
    /// ColorTint 的 DisabledColor 半透明灰），「领取」文字同步乘灰；
    /// 有可领时恢复 interactable 并还原文字原色。只动颜色，不改图/文案/字号。
    /// </summary>
    void UpdateClaimButtonState()
    {
        if (_claim == null) return;
        bool has = AdventureLogAchievements.HasUnclaimed();
        // 按钮红点与置灰同口径同出口：只看成就可领，不再被里程/碎片宽口径撑亮（2026-10-20 主人报）
        // 【2026-11-13 主人拍板】领取按钮不挂红点（截图反馈），Set 一并停用，键常量保留在 RedDot。
        // RedDot.Set(RedDot.AchClaim, has);
        var btn = _claim.GetComponent<Button>();
        if (btn != null) btn.interactable = has;
        for (int i = 0; i < _claim.transform.childCount; i++)
        {
            var txt = _claim.transform.GetChild(i).GetComponent<Text>();
            if (txt == null) continue;   // 红点等 Image 子节点不动
            int id = txt.GetInstanceID();
            if (!_claimTextBaseColors.TryGetValue(id, out var baseColor))
            {
                baseColor = txt.color;   // 首次见到时记原色（此时必为预制体原样）
                _claimTextBaseColors[id] = baseColor;
            }
            txt.color = has ? baseColor : baseColor * ClaimGrayMultiplier;
        }
    }

    void BindRewardRedDots()
    {
        var achTab = transform.Find("Root/Frame/Sidebar/Tabs/Tab4");
        if (achTab != null)
            RedDot.Bind(achTab, RedDot.Achievement);
        var monTab = transform.Find("Root/Frame/Sidebar/Tabs/Tab2");
        if (monTab != null)
            RedDot.Bind(monTab, RedDot.LogMonster);
        var mercTab = transform.Find("Root/Frame/Sidebar/Tabs/Tab3");
        if (mercTab != null)
            RedDot.Bind(mercTab, RedDot.LogMerc);
        // 【2026-11-14 主人报「世界标签没有提示为什么要加红点」】世界页只列世界记录，
        // 页内没有可领/新内容提示；这个红点原本代表的里程等级奖励在「里程商店」面板（侧栏 Emblem 入口）。
        // 世界 Tab 不再挂红点；其它 Tab / 日志入口红点口径照旧，LogWorld 键只报告不清理（铁律 18）。
        // 【2026-11-13 主人拍板】领取按钮不挂红点（截图反馈），Bind 停用；成就行的 ClaimRedDot 不受影响。
        // if (_claim != null)
        //     RedDot.Bind(_claim.transform, RedDot.AchClaim, new Vector2(-16f, -11f));
    }

    void SelectTab(LogTab tab, bool force = false)
    {
        if (!force && _tab == tab)
        {
            if (IsCodexTab(_tab)) ApplyModeVisibility();
            else RefreshBody();
            return;
        }

        _tab = tab;
        if (tab == LogTab.World)
        {
            // 2026-11-12 主人拍板「世界页点开后红点就灭」：记已看并即时刷新灭点。
            var sd = SaveSystem.Instance?.Data;
            if (sd != null && !sd.worldTabSeen)
            {
                sd.worldTabSeen = true;
                SaveSystem.Instance.Save();
            }
            RedDot.RefreshCommon();
        }
        for (int i = 0; i < _tabSelectGems.Count; i++)
        {
            if (_tabSelectGems[i] != null)
                _tabSelectGems[i].SetActive(i == (int)_tab);
        }

        if (_claim != null)
            _claim.SetActive(_tab == LogTab.Achievement);

        ApplyTabIllustration();
        ApplyModeVisibility();
        ApplyBannerVisibility();
        _phase3 = AdventureLogPhase3Panel.Ensure(this);
        _phase3?.SetVisibleForTab(_tab == LogTab.World || _tab == LogTab.Achievement);
        if (!IsCodexTab(_tab))
            RefreshBody();
        else
            _probeBody = CurrentTabName;
    }

    void RefreshBody()
    {
        string title, desc, objective, progress;
        var rows = new List<LogRow>();
        switch (_tab)
        {
            case LogTab.MainStory: FillMain(out title, out desc, out objective, out progress, rows); break;
            case LogTab.SideStory: FillSide(out title, out desc, out objective, out progress, rows); break;
            case LogTab.Monster: FillMonsters(out title, out desc, out objective, out progress, rows); break;
            case LogTab.Merc: FillMerc(out title, out desc, out objective, out progress, rows); break;
            case LogTab.Achievement: FillAchievement(out title, out desc, out objective, out progress, rows); break;
            default: FillWorld(out title, out desc, out objective, out progress, rows); break;
        }

        // 顶部插图只做装饰，不写任务名与简介；非图鉴页标题/描述置空，条目详情走弹窗。
        bool deco = !IsCodexTab(_tab);
        if (_activeTitle != null) _activeTitle.text = deco ? "" : title;
        if (_activeDesc != null) _activeDesc.text = deco ? "" : desc;
        if (_activeObj != null) _activeObj.text = objective;
        if (_activeProg != null) _activeProg.text = progress;

        // 2026-10-22 主人拍板：Paper 顶部小标头（预制体写死「进行中」）改为显示当前页签名；
        // 图鉴页(怪物/佣兵)此节点已被 ApplyModeVisibility 隐藏，不受影响。
        if (_ongoingHeader != null) _ongoingHeader.text = CurrentTabName;

        // 【2026-11-25】顶部 dianshu 节点：主人指定文案格式「里程点数XXX」。数值取里程钱包 Points
        //（与里程商店扣点、进账 toast 同一口径）；字号/颜色/几何全用预制体主人手摆值，代码不覆盖。
        if (_mileageText != null)
        {
            _mileageText.text = "里程点数" + AdventureLogMileage.Points;
            UpdateMileageIconPos();   // 数字位数变化后图标跟着数字走
        }

        RebuildRows(rows);

        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine(desc);
        sb.AppendLine(objective);
        sb.AppendLine(progress);
        for (int i = 0; i < rows.Count; i++)
            sb.AppendLine(rows[i].Title + " " + rows[i].Progress);
        _probeBody = sb.ToString();

        if (_scroll != null)
            _scroll.verticalNormalizedPosition = 1f;

        // 成就领取按钮灰/亮随可领状态走（按钮只在成就页显示，其他页顺手刷新无害）
        UpdateClaimButtonState();
    }

    /// <summary>顶部 dianshu 数字后的里程点数图标：挂文字下按 preferredWidth 定位；不改 prefab。</summary>
    void EnsureMileageIcon()
    {
        if (_mileageIcon != null) return;
        var icon = CommonIconSprites.Mileage();
        if (icon == null || _mileageText == null) return;
        _mileageIcon = UiFactory.NewImage(_mileageText.transform, "MileagePointIcon", Color.white);
        var rt = _mileageIcon.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);   // 文字 rect 中心，避开外层拉伸锚点
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(36f, 36f);   // 【2026-11-29 主人「很小」】原 20 → 36（可见内容小于贴图框，给足尺寸）
        _mileageIcon.sprite = icon;
        _mileageIcon.preserveAspect = true;
        _mileageIcon.raycastTarget = false;
        // 【2026-11-29 主人反馈「图标挡住数字」】初始就放文字右侧之外：
        // 万一 UpdateMileageIconPos 首帧量不到宽度早退，也不能停在 (0,0) 文字中心压住数字。
        rt.anchoredPosition = new Vector2(_mileageText.rectTransform.rect.width * 0.5f + 24f, 0f);
        UpdateMileageIconPos();
    }

    /// <summary>【2026-11-29 主人反馈「图标还是压住数字」】按【真实渲染宽度】算，图标恒在数字右边。</summary>
    void UpdateMileageIconPos()
    {
        if (_mileageIcon == null || _mileageText == null) return;
        // 【2026-11-29 诊断出的真根因 —— 连改两版都压字的元凶】
        // 前两版用 Text.preferredWidth 量宽，但它走的是 cachedTextGeneratorForLayout +
        // GetGenerationSettings，后者不带 resizeTextForBestFit → 恒定按 prefab 的 m_FontSize=20 量。
        // 本节点 prefab 开了 BestFit（m_BestFit:1，20~38 号），真实渲染字号远大于 20，
        // 于是图标按 20 号的宽度摆，正好落进放大后的数字里；再怎么调 6/24 这些偏移都是治标。
        // 正解：不再"猜字号 + 量宽"，直接读文字【实际渲染出来的顶点】最右缘。
        // TextGenerator.verts 是像素坐标（Text.OnPopulateMesh 里乘 1/pixelsPerUnit 才转成 UI 局部坐标），
        // 所以 rightPx / pixelsPerUnit 就是文字右缘相对 rect 中心的局部 x —— 与肉眼所见同一口径。
        // 这样 BestFit 放大、富文本、字号改动全都自动跟随，也不用 TextGenerator 上不存在的 preferredWidth。
        Canvas.ForceUpdateCanvases();
        var gen = _mileageText.cachedTextGenerator;
        if (gen == null) return;   // 字体首帧真未就绪：保持创建时的右侧安全位，不回中心
        var verts = gen.verts;
        if (verts == null || verts.Count == 0) return;
        float rightPx = float.NegativeInfinity;
        for (int i = 0; i < verts.Count; i++)
        {
            float x = verts[i].position.x;
            if (x > rightPx) rightPx = x;
        }
        if (rightPx <= 0.01f) return;   // 顶点未就绪：保持创建时的右侧安全位，不回中心
        float textRight = rightPx / Mathf.Max(0.01f, _mileageText.pixelsPerUnit);
        float iconHalf = _mileageIcon.rectTransform.rect.width * 0.5f;
        _mileageIcon.rectTransform.anchoredPosition = new Vector2(textRight + 6f + iconHalf, 0f);
    }

    void FillMain(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        // 2026-11-01 主人拍板「不能有两套主线」：主线页与主界面任务栏同一数据源 ——
        // 任务表 MainQuestDefs + MainQuestSystem 状态/进度，列出全部主线任务（含已完成）；
        // 原剧情摘要记录（AdventureLogCatalog.Main）不再混进任务页。
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        int curChapter = MainQuestSystem.CurrentChapter();
        var current = MainQuestSystem.CurrentView();

        var chapters = new List<int>();
        for (int i = 0; i < MainQuestDefs.All.Length; i++)
        {
            int ch = MainQuestDefs.All[i].chapter;
            if (!chapters.Contains(ch)) chapters.Add(ch);
        }
        chapters.Sort();

        int doneCount = 0, totalCount = 0;
        var doneRows = new List<LogRow>();        // 已领取 → 沉底
        var claimableRows = new List<LogRow>();   // 已完成未领取 → 置顶
        for (int c = 0; c < chapters.Count; c++)
        {
            int ch = chapters[c];
            var views = MainQuestSystem.ChapterViews(ch);
            for (int i = 0; i < views.Count; i++)
            {
                var v = views[i];
                totalCount++;
                if (v.done) doneCount++;
                bool reachable = ch <= curChapter;   // 未推到的章节行整体锁定（先做完前面的）
                string how = MainQuestDefs.AutoDesc(v.def);
                string name = string.IsNullOrEmpty(v.def.title) ? how : v.def.title;
                bool claimed = v.done && QuestRewardClaim.IsClaimedMain(v.def.id);
                bool claimable = v.done && !claimed;
                string status = claimed ? "已领取"
                    : v.done ? "已完成"
                    : !reachable ? "未开启"
                    : v.need > 1 ? v.progress + "/" + v.need
                    : "0/1";
                // 【2026-11-12 主人拍板】三档：已完成未领取置顶、未完成居中、已领取沉底。
                // 只改归属列表，行内容与状态词不变。
                AddRow(claimable ? claimableRows : (claimed ? doneRows : rows), name, status,
                    "第" + ch + "章 · " + how,
                    !reachable,
                    v.done ? "已完成：" + how : how,
                    questId: v.def.id, questMain: true,
                    claimed: claimed, claimable: claimable);
            }
        }
        rows.InsertRange(0, claimableRows);   // 已完成未领取置顶
        rows.AddRange(doneRows);              // 已领取沉底

        title = current != null
            ? (string.IsNullOrEmpty(current.def.title) ? MainQuestDefs.AutoDesc(current.def) : current.def.title)
            : "主线任务";
        // 2026-11-01 主人拍板：顶部副标题不要「第X章主线」，就一行「主线简介」，字少点
        desc = "主线简介";
        objective = current != null ? MainQuestDefs.AutoDesc(current.def) : "推进下一章后开启新任务";
        progress = current != null && current.need > 1 ? current.progress + "/" + current.need
            : doneCount + "/" + totalCount;
    }

    void FillSide(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        // 2026-11-01 主人拍板「不能有两套支线」：支线页与任务栏同源 —— 支线岛
        // （SideIslandDefs 岛表 + SaveData.branchRoll1/2 派定 + clearedSideIslandIds 通关态，
        // 当前岛直接走 QuestBarData.CurrentSideIsland 同一出口），不再列剧情目录。
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var currentSide = QuestBarData.CurrentSideIsland();
        int total = SideIslandDefs.Count;
        int clearedCount = 0;
        var doneRows = new List<LogRow>();        // 已领取 → 沉底
        var claimableRows = new List<LogRow>();   // 已通关未领取 → 置顶
        for (int id = 1; id <= total; id++)
        {
            var isl = SideIslandDefs.Get(id);
            if (isl == null)
            {
                Debug.LogError("[AdventureLogUI] SideIslandDefs 缺岛 id=" + id);
                continue;
            }
            bool cleared = SideIslandDefs.IsCleared(id, data);
            if (cleared) clearedCount++;
            bool current = currentSide != null && currentSide.Value.islandId == id;
            // 2026-11-01 主人报「待派定什么玩意」：状态词改直白——没轮到的岛就是「未开启」
            bool claimed = cleared && QuestRewardClaim.IsClaimedSide(id);
            bool claimable = cleared && !claimed;
            string status = claimed ? "已领取"
                : cleared ? "已通关"
                : current ? "可挑战"
                : "未开启";
            // 【2026-11-12 同主线页口径】三档：已通关未领取置顶、未通关居中、已领取沉底。
            AddRow(claimable ? claimableRows : (claimed ? doneRows : rows), isl.name, status,
                "奖励 金币\u00d7" + isl.goldReward + "＋天赋石\u00d7" + isl.talentReward,
                !cleared && !current,
                cleared ? "已通关「" + isl.name + "」" : "通关「" + isl.name + "」",
                questId: id.ToString(), questMain: false,
                claimed: claimed, claimable: claimable);
        }
        rows.InsertRange(0, claimableRows);   // 已通关未领取置顶
        rows.AddRange(doneRows);              // 已领取沉底

        title = currentSide != null ? currentSide.Value.name : "支线岛";
        // 2026-11-01 主人拍板：副标题一行短话，别写「暂无待打支线」这类绕口文案
        desc = "支线简介";
        objective = currentSide != null
            ? "通关「" + currentSide.Value.name + "」（体力" + SideIslandDefs.SIDE_ISLAND_STAMINA_COST + "）"
            : "通关对应篇章后开启";
        progress = clearedCount + "/" + total;
    }

    void FillMonsters(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        var list = AdventureLogCatalog.Monsters;
        int unlocked = 0;
        AdventureLogCatalog.MonsterEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool on = AdventureLogCatalog.MonsterUnlocked(e);
            if (on)
            {
                unlocked++;
                if (!hasCurrent) { current = e; hasCurrent = true; }
            }
            string tag = e.Kind == "首领" ? "【Boss】" : e.Kind;
            string status = on ? tag : (e.LaterChapter ? "后续层" : e.Unlock);
            if (e.Kind == "首领" && !on)
                status = status + " 【Boss】";
            // 【2026-11-11】标签带图鉴外号（外号就是本号的那两条不重复显示）
            string label = on ? e.Name : "？？？";
            if (on && !string.IsNullOrEmpty(e.Nickname) && e.Nickname != e.Name)
                label = e.Name + " · " + e.Nickname;
            AddRow(rows, label,
                status,
                on ? e.Desc + "\n" + e.Lore : (e.LaterChapter ? "在后续裂隙层中可解锁。" : "解锁条件：" + e.Unlock),
                !on,
                on ? e.Place : "尚未解锁");
        }
        title = hasCurrent ? current.Name : "怪物图鉴";
        desc = hasCurrent ? current.Desc + "\n" + current.Lore : "本版描述偏传闻与实地记录，不代表公会官方立场。";
        objective = hasCurrent ? current.Place : "在裂隙中遭遇并记录";
        progress = unlocked + "/" + list.Length;
    }

    void FillMerc(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        var list = AdventureLogCatalog.Mercs;
        int unlocked = 0;
        AdventureLogCatalog.MercEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool on = AdventureLogCatalog.MercUnlocked(e);
            if (on)
            {
                unlocked++;
                if (!hasCurrent) { current = e; hasCurrent = true; }
            }
            string label = e.Name;
            if (!string.IsNullOrEmpty(e.Nickname))
                label = e.Name + " · " + e.Nickname;
            AddRow(rows, on ? label : "？？？",
                on ? e.Role : e.Unlock,
                on ? e.Desc + "\n" + e.Lore : "解锁条件：" + e.Unlock,
                !on,
                on ? e.Place : "尚未解锁");
        }
        string curTitle = "佣兵与角色";
        if (hasCurrent)
        {
            curTitle = current.Name;
            if (!string.IsNullOrEmpty(current.Nickname))
                curTitle = current.Name + " · " + current.Nickname;
        }
        title = curTitle;
        desc = hasCurrent ? current.Desc + "\n" + current.Lore : "剧情角色随主线解锁；酒馆招募后记入图鉴。";
        objective = hasCurrent ? current.Place : "在酒馆完成招募";
        progress = unlocked + "/" + list.Length;
    }

    void FillAchievement(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        AdventureLogAchievements.EvaluateAll();
        var list = AdventureLogCatalog.Achievements;
        // 【2026-11-07 主人拍板】已领取的条沉到列表最下面。
        // 【2026-11-13 修复】补「可领取置顶」一档，与主线/支线页三档口径一致：
        // 可领取 → 顶、其它（进行中/已完成未领）→ 中、已领取 → 底。先按原表顺序分三批，稳定合并。
        var claimedRows = new List<LogRow>();
        var claimableRows = new List<LogRow>();
        int unlocked = 0;
        int claimable = 0;
        AdventureLogCatalog.AchEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool done = AdventureLogAchievements.IsCompleted(e.Id) || AdventureLogCatalog.AchUnlocked(e);
            bool claimed = AdventureLogAchievements.IsClaimed(e.Id);
            bool canClaim = AdventureLogAchievements.CanClaim(e.Id);
            if (done) unlocked++;
            if (canClaim) claimable++;
            if (done && !claimed) { current = e; hasCurrent = true; }
            else if (done && !hasCurrent) { current = e; hasCurrent = true; }

            string prog;
            if (claimed) prog = "已领取";
            else if (canClaim) prog = "可领取";
            else if (done) prog = "已完成";
            else prog = AdventureLogAchievements.FormatProgress(e.Id);

            // 2026-10-31 主人报「成就没写是什么、怎么做什么的」：行标题不再用？？？遮蔽，
            // 未完成成就直接显示名字；点击卡片 = 描述(分类+描述) / 目标(达成条件) / 进度(含计数)。
            string detail = done
                ? e.Desc + "\n奖励：" + AdventureLogAchievements.GetReward(e.Id).Label
                : e.Category + "　" + e.Desc;
            // 【2026-11-07 主人拍板】可领取的条右上角挂红点；已领取的条整条压暗，并排到最后面。
            // 【2026-11-13 修复】可领取的条归到 claimableRows，统一在列表顶部（与主线/支线页同口径）。
            AddRow(claimed ? claimedRows : (canClaim ? claimableRows : rows), e.Name, prog, detail, !done, e.Unlock, e.Id,
                claimed: claimed, claimable: canClaim);
        }
        rows.InsertRange(0, claimableRows);   // 可领取置顶（与主线/支线页同口径）
        rows.AddRange(claimedRows);           // 已领取沉底
        title = hasCurrent ? current.Name : "成就";
        desc = hasCurrent
            ? current.Desc
            : "成长、战斗、收集、养成、探索。达成后请在此领取奖励。";
        // 2026-10-31 校对：原先这里显示 AdventureLogMileage.FormatStatusLine()（里程状态，
        // 属世界页口径，放成就页错位）。2026-11-07 起改为下方「成就达成 x/y」。
        // 2026-11-07 主人拍板：当前目标改「成就达成 x/y」，进度并到同一行，
        // 可领重复数字不再拼在进度槽；只动这一处，其它页签进度不变。
        objective = "成就达成 " + unlocked + "/" + list.Length;
        progress = "";
    }

    void FillWorld(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        var list = AdventureLogCatalog.World;
        int unlocked = 0;
        AdventureLogCatalog.WorldEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool on = AdventureLogCatalog.WorldUnlocked(e);
            if (on)
            {
                unlocked++;
                if (!hasCurrent) { current = e; hasCurrent = true; }
            }
            // 2026-11-01 主人报「点条后信息不对（组织/组织）」：行目标槽原先也放 Category，
            // 与右侧状态字同词重复。改为显示解锁/来源条件（如「通关第一章后解锁」），
            // 右侧状态字保持分类（世界观/组织/地点/物品）。
            AddRow(rows, on ? e.Name : "？？？",
                on ? e.Category : e.Unlock,
                on ? e.Desc + "\n" + e.Flavor : "解锁条件：" + e.Unlock,
                !on,
                on ? e.Unlock : "尚未解锁", null, i);
        }
        title = hasCurrent ? current.Name : "世界图鉴";
        desc = hasCurrent ? current.Desc + "\n" + current.Flavor : "世界观、地点、组织、物品与传说。";
        // 2026-11-01 主人报「信息还是不对」：
        // ① 「当前目标」原先放当前条目的分类（组织/世界观），与目标槽语义不符 ——
        //    改为第一个未解锁条目的达成条件（与主线/支线页同口径），集齐后「世界记录已集齐」。
        // ② 进度槽原先拼碎片清单换行文本（碎片0…），窄框装不下挤成一团 —— 只留 x/y；
        //    碎片/里程在世界页签的 Phase3 面板里已有展示。
        objective = NextGoal(list, AdventureLogCatalog.WorldUnlocked, e => e.Unlock)
                    ?? "世界记录已集齐";
        progress = unlocked + "/" + list.Length;
    }

    static void AddRow(List<LogRow> rows, string title, string progress, string detail, bool locked,
        string objective, string achId = null, int worldIndex = -1,
        string questId = null, bool questMain = false, bool claimed = false, bool claimable = false)
    {
        rows.Add(new LogRow { Title = title, Progress = progress, Detail = detail,
            Objective = objective, Locked = locked, AchId = achId, WorldIndex = worldIndex,
            QuestId = questId, QuestMain = questMain, Claimed = claimed, Claimable = claimable });
    }

    /// <summary>第一个未达成条目的目标文案；全部达成返回 null。</summary>
    static string NextGoal<T>(T[] list, Func<T, bool> reached, Func<T, string> goal)
    {
        for (int i = 0; i < list.Length; i++)
            if (!reached(list[i]))
                return goal(list[i]);
        return null;
    }

    // 2026-10-31 主人报「这些字有点小」：只调字号不动框（字号属允许项）。
    // 2026-11-01 主人再报「字还是有点小」：整体再上一档 —— 图上标题 22→26、
    // 图上描述 20→24、当前目标正文 22→24、当前目标小标 16→18、行任务名 22→24、
    // 行状态字 18→20（20 为「首次击败森林守护者」这类长条件折行的上限，不再加）。
    void ApplyReadableFontSizes()
    {
        var paperT = transform.Find("Root/Frame/Paper");
        if (paperT == null) return;
        SetFontSize(paperT.Find("ActiveCard/ActiveTitle"), 26);
        SetFontSize(paperT.Find("ActiveCard/ActiveDesc"), 24);
        SetFontSize(paperT.Find("ActiveCard/Art/Objective"), 24);

        // 「当前目标」小节标：节点名是 Text (Legacy) 且预制体文案写死，按文案找更稳。
        var card = paperT.Find("ActiveCard");
        if (card != null)
        {
            var texts = card.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
                if (texts[i] != null && texts[i].text == "当前目标")
                    texts[i].fontSize = 18;
        }

        // 行模板（已完成）：任务名。从列表 Content 下找，避免撞上
        // Paper1 里隐藏的同名模板（PrepareDoneTemplate 已把可见那份挂到 Content）。
        var done = _listContent != null ? _listContent.Find("已完成") : null;
        if (done != null)
        {
            SetFontSize(done.Find("Objective"), 24);
            var prog = done.Find("Progress")?.GetComponent<Text>();
            if (prog != null && !prog.resizeTextForBestFit) prog.fontSize = 20;
        }
    }

    static void SetFontSize(Transform t, int size)
    {
        if (t == null) return;
        var txt = t.GetComponent<Text>() ?? t.GetComponentInChildren<Text>(true);
        if (txt != null) txt.fontSize = size;
        else
            Debug.LogError("[AdventureLogUI] 调字号找不到 Text 节点：" + t.name);
    }

    void RebuildRows(List<LogRow> rows)
    {
        if (_rowTemplate == null || _listContent == null) return;

        // 【2026-11-22】行数据快照：下标与 _spawnedRows 严格一一对应。
        // QuestClaimButtonRect() 据此按 questId 精确命中目标行 —— 多个任务同时可领取时，
        // 绝不靠「第一个激活的 ClaimButton」猜（那样会指到别人的领奖按钮）。
        _rowData.Clear();
        _rowData.AddRange(rows);

        // 行数一致时复用已有行，只更新文本与点击回调。
        // 之前每次切页都整批 Destroy + Instantiate（几十行），是底栏切页卡顿的大头之一。
        if (_spawnedRows.Count == rows.Count && rows.Count > 0)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var exist = _spawnedRows[i];
                if (exist == null) continue;
                if (!exist.activeSelf) exist.SetActive(true);
                ApplyRow(exist.transform, rows[i]);
                WireRowClick(exist, rows[i]);
            }
            return;
        }

        for (int i = 0; i < _spawnedRows.Count; i++)
        {
            if (_spawnedRows[i] != null)
                Destroy(_spawnedRows[i]);
        }
        _spawnedRows.Clear();

        for (int i = 0; i < rows.Count; i++)
        {
            var go = Instantiate(_rowTemplate, _listContent, false);
            go.name = "DoneRow" + i;
            go.SetActive(true);
            ApplyRow(go.transform, rows[i]);
            WireRowClick(go, rows[i]);
            _spawnedRows.Add(go);
        }
    }

    /// <summary>【2026-11-22 加固】按任务 id 精确取主线页该行的「可领取」按钮。
    /// 真源是 RebuildRows 缓存的 _rowData + _spawnedRows（同下标），多个任务同时可领也只命中指定 id。
    /// 非主线页 / 任务不可领 / 行或按钮不可见 → 返回 null，调用方按既有口径跳过，不兜底。</summary>
    public static RectTransform QuestClaimButtonRect(string questId)
    {
        var self = Instance;
        if (self == null || self._tab != LogTab.MainStory || string.IsNullOrEmpty(questId)) return null;
        for (int i = 0; i < self._rowData.Count && i < self._spawnedRows.Count; i++)
        {
            var d = self._rowData[i];
            if (!d.QuestMain || d.QuestId != questId || !d.Claimable) continue;
            var row = self._spawnedRows[i];
            if (row == null || !row.activeInHierarchy) continue;
            var btn = row.transform.Find("Progress/ClaimButton") as RectTransform;
            if (btn != null && btn.gameObject.activeInHierarchy) return btn;
        }
        return null;
    }

    void WireRowClick(GameObject go, LogRow data)
    {
        var btn = go.GetComponent<Button>();
        if (btn == null) btn = go.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        LogRow copy = data;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() =>
        {
            // 2026-11-01 主人拍板：世界页点条目不再写顶部卡（顶部插图只做装饰），
            // 详情改走 CodexInfoPopupUI 怪物信息弹窗（分类/描述/传说/解锁条件写全）。
            if (copy.WorldIndex >= 0)
            {
                OpenWorldPopup(copy.WorldIndex);
                return;
            }
            // 2026-11-01 主人拍板：主线/支线任务行点击弹世界页同款详情弹窗，
            // 写清「达成方式」（怎么去完成）与进度；未解锁行补先推进前面进度的提示。
            if (!string.IsNullOrEmpty(copy.QuestId))
            {
                OpenQuestPopup(copy.QuestMain, copy.QuestId);
                return;
            }
            // 2026-10-31 主人报「点任务条后当前目标只显示进行中」：旧写法把进度字同时塞进
            // 目标槽和进度槽。改为行自带 Objective（是什么/怎么做的条件），进度槽照常显状态。
            // 【同日晚补充】主人报「长条件折行第二行只有一个字」：卡片进度槽是窄框（约 160px），
            // 未解锁行不能再把长解锁条件塞进去 —— 进度槽只放短状态，解锁条件留在描述字幕里。
            ApplyActiveCard(copy.Title, copy.Detail, copy.Objective,
                copy.Locked ? "" : copy.Progress);
            if (!string.IsNullOrEmpty(copy.AchId) && AdventureLogAchievements.CanClaim(copy.AchId))
            {
                if (AdventureLogAchievements.Claim(copy.AchId))
                    RefreshBody();
            }
        });

        var claimBtnTr = go.transform.Find("Progress/ClaimButton");
        if (claimBtnTr != null)
        {
            var claimBtn = claimBtnTr.GetComponent<Button>();
            if (claimBtn != null)
            {
                claimBtn.onClick.RemoveAllListeners();
                if (copy.Claimable && !string.IsNullOrEmpty(copy.QuestId))
                {
                    claimBtnTr.gameObject.SetActive(true);
                    claimBtn.onClick.AddListener(() =>
                    {
                        bool ok;
                        if (copy.QuestMain)
                        {
                            ok = QuestRewardClaim.ClaimMain(copy.QuestId);
                        }
                        else
                        {
                            if (!int.TryParse(copy.QuestId, out int islandId))
                            {
                                Debug.LogError("[AdventureLogUI] 支线任务 id 非数字，无法领奖：" + copy.QuestId);
                                return;
                            }
                            ok = QuestRewardClaim.ClaimSide(islandId);
                        }
                        if (ok)
                        {
                            RefreshBody();
                            RedDot.RefreshCommon();
                        }
                    });
                }
                else
                {
                    claimBtnTr.gameObject.SetActive(false);
                }
            }
        }
    }

    /// <summary>
    /// 2026-11-01 主人拍板：世界页点条目改弹 CodexInfoPopupUI（怪物信息弹窗同款），
    /// 分类进 meta，描述进 desc，传说 + 解锁条件进 lore；未解锁只给解锁条件。
    /// 【同日晚追加】主人拍板「不要图标」：topIconPath 传空串收起头部图标。
    /// </summary>
    void OpenWorldPopup(int index)
    {
        var list = AdventureLogCatalog.World;
        if (index < 0 || index >= list.Length) return;
        var e = list[index];
        bool on = AdventureLogCatalog.WorldUnlocked(e);
        string title = on ? e.Name : "？？？";
        string desc = on ? e.Desc : "尚未记录该条目。";
        string lore = on
            ? e.Flavor + "\n\n解锁条件：" + e.Unlock
            : "解锁条件：" + e.Unlock;
        CodexInfoPopupUI.Show(title, "分类：" + e.Category, desc, lore, null,
            codexKind: null, topTitleOverride: "世界图鉴", topIconPath: "");
    }

    /// <summary>奖励 icon 胶数据：金币/天赋石走 CommonIconSprites 统一出口；数值 ≤0 不出胶（2026-11-01 主人要求「奖励的字用图标代替」）。</summary>
    static CodexInfoPopupUI.RewardChip[] BuildRewardChips(int gold, int stones)
    {
        var list = new List<CodexInfoPopupUI.RewardChip>();
        if (gold > 0)
            list.Add(new CodexInfoPopupUI.RewardChip
            {
                Icon = CommonIconSprites.Load("icon_gold"),
                IconPath = "icon_gold",
                Label = "×" + gold
            });
        if (stones > 0)
            list.Add(new CodexInfoPopupUI.RewardChip
            {
                Icon = CommonIconSprites.Load("icon_talent_stone"),
                IconPath = "icon_talent_stone",
                Label = "×" + stones
            });
        return list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>
    /// 主线弹窗详情文案（2026-11-03 主人「详情太短不好看」）：
    /// 目标句沿用 <see cref="MainQuestDefs.AutoDesc"/>（任务表唯一真源，不复制机制判定），
    /// 后面补一句完成方式，让详情有 2 行、不再是孤零零 4 个字。
    /// </summary>
    static string QuestPopupDetail(MainQuestDef def, string objective)
    {
        string hint;
        switch (def.type)
        {
            case MainQuestType.ClearStage:
            case MainQuestType.ClearStages:
                hint = "击败关卡内全部敌人即可完成";
                break;
            case MainQuestType.TalkNpc:
                hint = "对话结束后自动完成";
                break;
            case MainQuestType.WatchStory:
                hint = "在剧情回顾中重看一遍即可完成";
                break;
            case MainQuestType.RecruitMerc:
                // 【2026-11-25 主人「把任意品质的佣兵都计入放到括号里」】只改这一句的文案。
                hint = "（任意品质的佣兵都计入）";
                break;
            case MainQuestType.UpgradeTalent:
                hint = "任意一次加点都计入";
                break;
            default:
                hint = "完成后在冒险日志领取奖励";
                break;
        }
        // 【2026-11-25 主人「招募1人大一些、说明放括号、排版再优化」】目标句放大到 30 做主标题层级
        //（任务名 32 > 目标句 30 > 说明 26，不与标题齐平），说明句（上方已带括号）保持正文字号，主次分明。
        // Desc 节点 m_RichText=1，套 <size> 标签只改字号，不造节点、不动预制体/尺寸/位置；
        // 任务详情各类目标句都短，不会触发 LayoutContent 的降档。
        string goal = string.IsNullOrEmpty(objective) ? "" : "<size=30>" + objective + "</size>";
        return string.IsNullOrEmpty(goal) ? hint : goal + "\n\n" + hint;
    }

    /// <summary>
    /// 2026-11-01 主人拍板「不能有两套主线支线」：主线/支线行数据已与任务栏同源，
    /// 点击弹 CodexInfoPopupUI（世界页同款）：达成方式/进度/奖励写全。
    /// 【同日晚主人要求】排版优化＋奖励的字用图标代替：奖励不再写「奖励：金币×N」文字行，
    /// 改弹窗内 icon×N 奖励条（desc 与说明之间）；lore 只留进度/入口/锁定提示。
    /// 未开启的主线补「先完成当前章节的任务」、未开启的支线补「通关对应篇章后开启」。
    /// </summary>
    void OpenQuestPopup(bool isMain, string questId)
    {
        if (isMain)
        {
            if (!MainQuestDefs.TryFind(questId, out var def)) return;
            bool done = MainQuestSystem.IsDone(def);
            string how = MainQuestDefs.AutoDesc(def);
            // 【2026-11-03 主人「详情太短不好看」】弹窗详情 = 目标句（AutoDesc 单一真源）+ 一句完成方式。
            // 只补弹窗文案，任务栏/日志行仍用 AutoDesc 原句，别处一个字不变。
            string detail = QuestPopupDetail(def, how);
            string name = string.IsNullOrEmpty(def.title) ? how : def.title;
            var views = MainQuestSystem.ChapterViews(def.chapter);
            MainQuestView v = null;
            for (int i = 0; i < views.Count; i++)
                if (views[i].def.id == questId) { v = views[i]; break; }
            // 【2026-12-28 主人「已完成就不用最下面那句了，直接复制领取按钮，点击后领取该任务奖励」】
            // 已完成且未领取：不再写「可在列表右侧领取奖励」，改在弹窗底部复用 goText/onGo 给「领取」按钮，
            // 点击后当场调 QuestRewardClaim 领取（与列表右侧 ClaimButton 同一出口），成功后关窗 + 刷列表/红点。
            bool canClaimMain = done && QuestRewardClaim.CanClaimMain(questId);
            string lore;
            if (done)
            {
                lore = QuestRewardClaim.IsClaimedMain(questId)
                    ? "已领取奖励"
                    : "";
            }
            else
            {
                // 奖励改图标条后，这里只留进度与未开启提示（有则各占一行）
                var lines = new List<string>();
                if (v != null && v.need > 1) lines.Add("进度 " + v.progress + "/" + v.need);
                if (def.chapter > MainQuestSystem.CurrentChapter()) lines.Add("先完成当前章节的任务");
                var curView = MainQuestSystem.CurrentView();
                if (curView == null || curView.def.id != questId) lines.Add("先完成前面的任务才能前往");
                // 【2026-11-29 主人「排版再优化」】进度与未开启提示之间空一行，两件事不再挤成一坨。
                lore = string.Join("\n\n", lines);
            }
            // 【2026-11-12 主人拍板】任务详情补「前往」：只给当前该做的那一条显示，
            // 否则 BumpCount 只扫当前章（MainQuestSystem:432），点别章任务会播完对话却不推进。
            // 【2026-12-28】已完成未领取时「前往」让位给「领取」，两者共用同一底部按钮位。
            var cur = MainQuestSystem.CurrentView();
            bool canGo = !done && cur != null && cur.def.id == questId;
            Action onGo = null;
            if (canClaimMain)
            {
                string claimId = questId;
                onGo = () =>
                {
                    CodexInfoPopupUI.HideActive();
                    if (!QuestRewardClaim.ClaimMain(claimId)) return;
                    RefreshBody();
                    RedDot.RefreshCommon();
                };
            }
            else if (canGo)
            {
                MainQuestDef goDef = def;
                onGo = () =>
                {
                    CodexInfoPopupUI.HideActive();
                    if (!QuestJumpRouter.GoMain(goDef))
                        GlobalToastUI.Show("暂时无法前往，稍后再试");
                };
            }
            CodexInfoPopupUI.Show(name, "", detail, lore, null,
                codexKind: null, topTitleOverride: "主线任务", topIconPath: "",
                rewards: BuildRewardChips(def.rewardGold, def.rewardStones), taskLayout: true,
                goText: canClaimMain ? "领取" : (canGo ? "前往" : null), onGo: onGo);
        }
        else
        {
            int id;
            if (!int.TryParse(questId, out id)) return;
            var isl = SideIslandDefs.Get(id);
            if (isl == null)
            {
                Debug.LogError("[AdventureLogUI] SideIslandDefs 缺岛 id=" + id);
                return;
            }
            var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            bool cleared = SideIslandDefs.IsCleared(id, data);
            var currentSide = QuestBarData.CurrentSideIsland();
            bool current = currentSide != null && currentSide.Value.islandId == id;
            // 【2026-12-28 主人拍板】已通关未领取同样不给「可在列表右侧领取奖励」那句，改底部「领取」按钮。
            bool canClaimSide = cleared && QuestRewardClaim.CanClaimSide(id);
            string lore;
            if (cleared)
            {
                lore = QuestRewardClaim.IsClaimedSide(id)
                    ? "已领取奖励"
                    : "";
            }
            else
            {
                // 2026-11-01 主人拍板：短行直白——入口/锁定提示各占一行；奖励改图标条
                lore = "进入：冒险页 · 支线岛槽（体力" + SideIslandDefs.SIDE_ISLAND_STAMINA_COST + "）";
                if (!current)
                    lore += "\n通关对应篇章后开启";
            }
            // 【2026-11-03 主人「详情太短不好看」】支线详情加长：补上所属篇章，再补一句完成方式
            string sideDesc = "通关第" + isl.act + "篇的支线岛「" + isl.name + "」\n进入岛内打通即可完成";
            // 【2026-11-12】支线「前往」复用任务栏支线行口径（QuestBarBinder.OnClickSide → GoChapter(0)）；
            // 未通关且已派定为当前支线岛才给按钮，未开启的岛没有槽位可跳。
            // 【2026-12-28】已通关未领取时「前往」让位给「领取」。
            bool canGoSide = !cleared && current;
            Action onGoSide = null;
            if (canClaimSide)
            {
                int claimIslandId = id;
                onGoSide = () =>
                {
                    CodexInfoPopupUI.HideActive();
                    if (!QuestRewardClaim.ClaimSide(claimIslandId)) return;
                    RefreshBody();
                    RedDot.RefreshCommon();
                };
            }
            else if (canGoSide)
            {
                onGoSide = () =>
                {
                    CodexInfoPopupUI.HideActive();
                    if (!QuestJumpRouter.GoChapter(0))
                        GlobalToastUI.Show("暂时无法前往，稍后再试");
                };
            }
            CodexInfoPopupUI.Show(isl.name, "", sideDesc, lore, null,
                codexKind: null, topTitleOverride: "支线任务", topIconPath: "",
                rewards: BuildRewardChips(isl.goldReward, isl.talentReward), taskLayout: true,
                goText: canClaimSide ? "领取" : (canGoSide ? "前往" : null), onGo: onGoSide);
        }
    }

    void ApplyActiveCard(string title, string desc, string objective, string progress)
    {
        bool deco = !IsCodexTab(_tab);
        if (_activeTitle != null) _activeTitle.text = deco ? "" : (title ?? "");
        if (_activeDesc != null) _activeDesc.text = deco ? "" : (desc ?? "");
        if (_activeObj != null) _activeObj.text = objective ?? "";
        if (_activeProg != null) _activeProg.text = progress ?? "";
    }

    void ApplyRow(Transform row, LogRow data)
    {
        var header = row.Find("di");
        // 2026-10-31 校对：Paper/bg/OngoingHeader 顶部木牌修好绑定后会正确显示页签名，
        // 行头这块小牌（预制体写死「已完成」残留）再显示页签名就重复出现两块「主线」；
        // 主人上午也报过它标错 —— 直接隐藏，页签名由顶部木牌统一承担。
        if (header != null) header.gameObject.SetActive(false);
        var obj = row.Find("Objective")?.GetComponent<Text>();
        if (obj != null)
            obj.text = data.Title;
        var prog = row.Find("Progress")?.GetComponent<Text>();
        if (prog != null)
            prog.text = data.Progress ?? "";
        ApplyRowState(row, data);
    }

    /// <summary>
    /// 【2026-11-07 主人拍板】成就行状态：可领取 → 右上角红点；已领取 → 整条压暗并排在列表最下面（排序在 FillAchievement）。
    /// 红点图走 RedDot.Sprite 唯一出口；压暗用 CanvasGroup（同 AdMercEventUI 口径，不改预制体底图 / 文字色）。
    /// 行是复用的（RebuildRows 行数一致时只刷数据），所以每次都按当前数据重设，切页 / 领取后不残留。
    /// </summary>
    void ApplyRowState(Transform row, LogRow data)
    {
        // 主线/支线任务行：可领取时右侧「可领取」按钮铺满 Progress 节点，状态字让位；
        // 成就行红点逻辑保持原样，仅处理成就行。
        bool questRow = !string.IsNullOrEmpty(data.QuestId);
        bool showClaim = data.Claimable && questRow;
        var prog = row.Find("Progress");
        var progText = prog != null ? prog.GetComponent<Text>() : null;
        if (showClaim && prog != null)
        {
            var claimBtn = prog.Find("ClaimButton");
            if (claimBtn == null && _claimButtonTemplate != null)
            {
                // 【2026-11-13 主人拍板】整颗照抄成就页那颗手做按钮：底图/尺寸/缩放/字体全用预制体原值，
                // 不改 Image 比例、不拉伸父节点；只把行内状态字换成「可领取」（字框仍是模板 Label）。
                var go = Instantiate(_claimButtonTemplate, prog, false);
                go.name = "ClaimButton";
                go.SetActive(true);
                var bimg = go.GetComponent<Image>();
                if (bimg != null) bimg.raycastTarget = true;
                var bbtn = go.GetComponent<Button>();
                if (bbtn != null) bbtn.transition = Selectable.Transition.None;
                var lt = go.GetComponentInChildren<Text>(true);
                if (lt != null) lt.text = "可领取";
                claimBtn = go.transform;
            }
            if (claimBtn == null)
                Debug.LogError("[AdventureLogUI] 缺 Paper1/ClaimAch 按钮模板，主线/支线可领取按钮建不出来");
            else
            {
                // 【2026-11-12 补】行复用 / 按压反馈 Restore 都会改 scale，每次显示都强制刷一遍，同页不再一大一小。
                ApplyClaimButtonLayout(claimBtn);
                claimBtn.gameObject.SetActive(true);
            }
            if (progText != null)
            {
                progText.enabled = false;
                progText.raycastTarget = false;
            }
        }
        else
        {
            var stale = prog != null ? prog.Find("ClaimButton") : null;
            if (stale != null) stale.gameObject.SetActive(false);
            if (progText != null)
            {
                progText.enabled = true;
                progText.raycastTarget = true;
            }
        }

        // 任务行的可领状态已由按钮消费，置 false 后下面原样的红点分支只作用于成就行，
        // 也不会给主线/支线行挂红点。
        if (questRow) data.Claimable = false;

        var red = row.Find("ClaimRedDot");
        if (red == null && data.Claimable)
        {
            var go = new GameObject("ClaimRedDot", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(row, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-16f, -18f);
            rt.sizeDelta = new Vector2(RedDot.DefaultSize, RedDot.DefaultSize);
            var img = go.GetComponent<Image>();
            img.sprite = RedDot.Sprite;
            img.color = Color.white;
            img.raycastTarget = false;
            img.preserveAspect = true;   // 与 UIRedDot 同款，不拉伸红点图
            red = go.transform;
        }
        if (red != null) red.gameObject.SetActive(data.Claimable);

        var cg = row.GetComponent<CanvasGroup>();
        if (cg == null) cg = row.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = data.Claimed ? 0.55f : 1f;
    }

    /// <summary>
    /// 【2026-11-13 主人拍板】行内「可领取」按钮整颗照抄成就页 ClaimAch 模板：
    /// 100×33 的 Rect、scale 1.26（模板 1.4×0.9，11-13 二轮再小 10%）、子 Label 铺满居中、底图比例全部保持预制体原值。
    /// 11-12 旧写法把父节点拉伸铺满 264×44 的 Progress（还改 pivot / 缩放 / preserveAspect），
    /// 子文字框被压成细长条，「可领取」挤在绿条左端叠字。这里只挪位置：点锚靠右、
    /// y +10 抵消 Progress 的 -10 下沉，不动尺寸与模板内任何节点。
    /// 同步按压反馈基准 scale，避免 OnEnable/Restore 把按钮冲回原值（11-12 后遗症）。
    /// </summary>
    static void ApplyClaimButtonLayout(Transform btn)
    {
        // 【2026-11-13 二轮拍板】按钮整体再小 10%：模板原 scale 1.4 × 0.9 = 1.26，
        // 100×33 的 Rect、底图、子 Label 全沿用模板，只整体等比缩，不拉伸。
        const float ClaimButtonScale = 1.26f;
        var brt = (RectTransform)btn;
        brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
        brt.pivot = new Vector2(0.5f, 0.5f);
        brt.sizeDelta = new Vector2(100f, 33f);          // 模板 ClaimAch 原尺寸
        brt.anchoredPosition = new Vector2(-100f * ClaimButtonScale * 0.5f, 10f); //  右边缘贴 Progress 右端；y +10 抵消 -10 下沉
        brt.localScale = Vector3.one * ClaimButtonScale;   // 等比缩 10%，不拉伸
        var press = btn.GetComponent<UiButtonPressFeedback>();
        if (press != null) press.SyncBaseScale(Vector3.one * ClaimButtonScale);
    }

    Transform FindTransform(string name)
    {
        if (_root == null) return null;
        var direct = _root.transform.Find(name);
        if (direct != null) return direct;
        var all = _root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].name == name)
                return all[i];
        return null;
    }

    Text FindText(string name)
    {
        return FindTransform(name)?.GetComponent<Text>();
    }
}
