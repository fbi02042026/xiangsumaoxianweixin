using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 竞技场弹窗 · 换位制（2026-10-29 主人拍板改版）。
/// 展示层走预制体 Assets/Resources/Prefabs/Town/ArenaPopupUI.prefab
///（菜单 Tools/竞技场/生成竞技场弹窗预制体 一次性生成；主人手改后【禁止重跑生成器】）。
/// 运行时只按节点名绑定（UiFind.Deep）+ 克隆榜单行 + 填数据/接事件；
/// 主人改排版/图标/按钮色都会保留。条的图/色/九宫格一律以预制体为准
///（2026-11-01 主人拍板「直接用预制体里做好的九宫格选中条，不要改里面条的数值」）：
/// 玩家行只把 sprite 引用换成 MyBar 上主人摆的选中条（同为 Sliced，随框拉伸不变形），
/// 其余行用模板原条；Image 的颜色/类型/几何代码一概不碰，适配靠整窗缩放（Canvas 统一管）。
/// 节点名以预制体 ArenaPopupUI.prefab 现状为准（旧生成器已删），改名前先对齐两边。
/// 字号 24/48（fusion-pixel 12px 点阵整倍数）；数据与规则全部在 ArenaRules（真源 SaveData.arena*）。
/// </summary>
public partial class ArenaPopupUI : MonoBehaviour
{
    public static ArenaPopupUI Instance;

    public const string PrefabPath = "Prefabs/Town/ArenaPopupUI";

    // ── 2026-10-29 深夜主人手摆进预制体的三个节点（节点名契约，改名要两边对齐）──
    /// <summary>「对战记录」入口按钮（中文节点名；不再运行时克隆 RewardBtn，克隆会和主人手摆的那颗撞成两颗）。</summary>
    const string RecordBtnName = "对战记录Btn";
    /// <summary>排行奖励面板（沿用通用弹窗皮名；自带 Root/Dim 黑底 + 5 档奖励行 + 确定钮）。</summary>
    const string RewardPanelName = "EvacuateConfirmPopup";
    /// <summary>对战记录面板（主人已整块搭进主预制体，不再 Resources.Load 独立预制体）。</summary>
    const string RecordsNodeName = "ArenaBattleRecords";

    const int RowTotal = ArenaRules.BotCount + 1;   // 100 机器人 + 玩家 = 101 行
    /// <summary>视口实际高（= 预制体 List 高，2026-10-30 框体 1000→1080 时 550→630；ScrollToPlayer 居中用）。</summary>
    const float ViewportH = 630f;
    // 行高/步进 2026-10-30 起运行时从预制体 RowTemplate 实测（主人拍板「运行时以预制体几何为准」）：
    // 原 RowH=56/RowStep=64 写死，把主人 prefab 里调的行几何压扁——即「预制体看的效果运行时不是这样」。
    // 步进 = 行高 + 8（沿用原 56/64 的 8px 行间距节奏）；字段默认值仅作模板缺失时的兜底。
    float _rowH = 56f;
    float _rowStep = 64f;
    float _contentH;

    // ── 榜单行控件（行号 0=榜首 … 100=末位；玩家行下标=arenaPlayerPos）──
    readonly GameObject[] _rowRoots = new GameObject[RowTotal];
    // 行条缩放基准（2026-11-11）：克隆时缓存预制体行模板的原始 localScale，
    // 换位动效/复位全部写「基准 × 倍率」，主人改模板行大小后动效区间跟着整体缩放。
    readonly Vector3[] _rowBaseScale = new Vector3[RowTotal];
    readonly Text[] _rowRank = new Text[RowTotal];
    readonly Image[] _rowHead = new Image[RowTotal];
    readonly Text[] _rowName = new Text[RowTotal];
    readonly Text[] _rowPts = new Text[RowTotal];
    readonly GameObject[] _rowFight = new GameObject[RowTotal];   // 「对战」按钮（可挑战行显示）
    readonly GameObject[] _rowDash = new GameObject[RowTotal];    // 「—」（不可挑战行显示）
    Sprite _rowBarSprite;   // 普通行条（_0009_条1，无外框；按路径加载）
    Sprite _rowSelSprite;   // 玩家行选中条（_0009_条1选中，金色外框；按路径加载）

    ScrollRect _scroll;
    RectTransform _content;
    GameObject _rowTemplate;
    Text _triesText;      // 顶部「对战次数 N/M」
    Text _adBtnText;
    RectTransform _adBtnRt;   // 【2026-11-16】看广告加号按钮矩形（没次数时箭头引导用）
    Text _noticeText;
    bool _bindFailed;

    // ── 前三领奖台（Podium1/2/3 卡内同名节点，绑定从各自卡根搜）──
    readonly Image[] _podRoot = new Image[3];    // 卡根（换名次色 tint）
    readonly Text[] _podRank = new Text[3];
    readonly Image[] _podHead = new Image[3];
    readonly Text[] _podName = new Text[3];
    readonly Text[] _podPts = new Text[3];

    // ── 我的排名条 ──
    Text _myRankText;
    Image _myHead;
    Text _myName;
    Text _myPtsText;

    // 【2026-10-29 主人拍板】选职业/结果子面板节点已从预制体删除——
    // 选职业改调独立界面 PlayerJobSelectUI，结算改调战斗结果界面 BattleResultScreen（对齐现役三场景 UI）。
    // （2026-10-30「竞技场真战斗」：结果界面由战斗结算链播，本类不再自己弹；_chosenJob 字段随掷骰链一并删除。）

    int _pendingRowIdx = -1;

    // ── 机器人档案详情弹窗已整条删除（2026-10-31 主人拍板：点榜单行 / 点领奖台卡都不弹信息）──
    // 原 _detailRoot/_dTitle/_dPower/_dPoints 字段与 ShowDetailForRow/ShowDetailForRank/
    // ShowBotDetail/BuildBotDetail/FillLoadout/ClearDetailRows/SectionName 全部移除。

    // ── 对战记录（2026-10-29 晚主人拍板新增；深夜起面板节点已搭进主预制体，代码只绑定+填行）──
    GameObject _recordsRoot;
    RectTransform _recordContent;

    // ── 排行奖励面板（2026-10-29 深夜主人拍板：节点已搭进主预制体，自带 Dim 黑底；代码只管开关）──
    GameObject _rewardRoot;

    // ── 竞技商店（2026-10-30 积分版；2026-10-31 主人拍板改版：「把所有商品按这个模式加上 做成上下滑动列表
    // 注意商品图框按稀有度换 点击图标弹出信息框」）──
    // 页内 RecordsBox(689×739) + 人/底框/RTitle/积分icon(余额)/RCloseBtn + 商品（主人手摆的行卡模板）。
    // 商品单元 = 行卡版式（横条行底 + 商品图框>icon + 商品名 + 商品名 (1)价格 + 购买钮），排版全以预制体为准，
    // 代码只设图/填字/接线，不摆位（铁律 3）。货架 = 运行时搭的纵向 ScrollRect（ShopList>ShopViewport>ShopContent），
    // 8 件 = ArenaShopGoods.AllGoods 单列往下排，首行位置/行高以模板实测几何为准；模板恒隐藏（同 RowTemplate 口径）。
    // 图框一律按稀有度设（MercHireSession.LoadTavernCardFrame 酒馆池格三档框，Sliced；
    // ⚠️ 首版误用 LoadRarityFrame——那是三选一高卡插画底 219×789，preserveAspect 塞进 70×70 方框
    // 被压成 19×70 细条（2026-10-31 主人报「图标框不对 比例也不对」，照佣兵池列表卡同款修法换框））；
    // 点图标（图框）或点「购买」钮
    // → ArenaShopInfoPopupUI 商品信息弹窗（按「获得技能」弹窗同款皮，带价格+现有积分）。
    // （2026-10-31 主人拍板：赛季末清零横幅撤掉，不再挂「速花」文案。）──
    const string ShopBtnName = "竞技商店Btn";
    const string ShopPageName = "竞技商店";
    GameObject _shopRoot;
    RectTransform _shopBox;          // 页内 RecordsBox（货架格子容器）
    ScrollRect _shopScroll;          // 货架纵向滚动（每次打开回顶部）
    GameObject _shopUnitTemplate;    // 「商品」示例单元（克隆源，恒隐藏）
    Text _shopBalanceText;           // 积分icon 下的余额数字
    readonly List<GameObject> _shopUnits = new List<GameObject>();   // 克隆单元（显示顺序，与 _shopGoods 同下标）
    readonly List<ArenaShopGoods.Good> _shopGoods = new List<ArenaShopGoods.Good>();   // 显示顺序的商品（=AllGoods 顺序，2026-10-31 起纵向列表）

    // 行条图/色全以预制体为准（2026-11-01 主人拍板），代码不再持有行底色
    readonly Color _txtSub = new Color(0.75f, 0.75f, 0.80f, 1f);
    readonly Color _txtGold = new Color(1f, 0.80f, 0.35f, 1f);

    // ───────────────────────── 打开 / 生命周期 ─────────────────────────

    public static void Show()
    {
        var ui = Ensure();
        if (ui != null) ui.Open();
    }

    /// <summary>【2026-10-31 主人拍板「从竞技场返回的时候回到竞技场界面 不要一下回到主界面」】
    /// 竞技场战斗（胜/负两条结算路都置位）回城后自动重开本弹窗。
    /// 置位点 = BattleModes.ArenaBattleMode.SettleStageClear（胜）/ BattleManager.Death 竞技场失败分支（负）；
    /// 消费点 = TownHubController.Start（先例 = TownHubController.PendingOpenAdventure / TapTapRatePopup.ConsumePendingPrompt）。</summary>
    public static bool PendingOpenAfterBattle;

    /// <summary>回城消费口：置位则重开竞技场弹窗（只消费一次）。</summary>
    public static void ConsumePendingOpen()
    {
        if (!PendingOpenAfterBattle) return;
        PendingOpenAfterBattle = false;
        Show();
    }

    static ArenaPopupUI Ensure()
    {
        if (Instance != null) return Instance;
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[Arena] 竞技场弹窗预制体缺失：Resources/{PrefabPath}（菜单 Tools/竞技场/生成竞技场弹窗预制体 生成）");
            return null;
        }
        var go = Object.Instantiate(prefab);
        DontDestroyOnLoad(go);
        go.SetActive(false);
        var ui = go.GetComponent<ArenaPopupUI>();
        if (ui == null)
        {
            Debug.LogError($"[Arena] 预制体根上没有 ArenaPopupUI 组件：{PrefabPath}");
            Object.Destroy(go);
            return null;
        }
        ui.Bind();
        return ui;
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ArenaRules.Changed -= Refresh;
    }

    void Open()
    {
        if (_bindFailed) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        ArenaRules.EnsurePeriods(data);   // 跨天清次数+机器人漂移换位；跨周赛季结算（懒触发；2026-11-03 测试用改一周一结）
        ArenaRules.SettlePendingQuitLoss();   // 中途退出判负补账（2026-10-31 主人拍板「直接算输」）：有未落账挑战先补 -10 再刷榜
        ArenaLadderDrift.SettleIfDue(data);   // 离线漂移（2026-11-11）：离线期间被机器人挑战扣分 + 机器人积分只涨不跌（幂等，不足 1 天不结）
        // 结算冻结期：机器人分不再「游玩中刷新」，榜单保持结算时的最终名次
        bool frozen = ArenaSeasonClock.IsFrozen();
        string notice = ArenaRules.TakeSeasonNotice(data);
        if (frozen) notice = $"赛季结算中：排行榜已冻结。{ArenaSeasonClock.RuleLine}";

        var canvas = GetComponent<Canvas>();
        if (canvas != null) UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownPopup);

        gameObject.SetActive(true);
        FitBackdrop();   // 背景等比铺满：父级实际矩形此刻才算得出（2026-10-30 主人拍板）
        Refresh();
        ScrollToPlayer();
        ResetRowTransient();    // 清换位动效残留（见方法注释，2026-11-01 主人报「滑动看到一条机器人的条显示有问题」）
        GlobalToastUI.Hide();   // 战败「积分 -10」toast 会活着飘进榜单压住一行（2026-11-01 主人截图）：开榜即收，掉分由名次动效表达
        TryPlayShiftAnim();   // 战斗结算名次动效（2026-10-30 主人拍板：胜=放大上移砸落 / 败=隐藏下移出现）
        TryShowSeasonHint(data);   // 距结算 ≤5 天自动弹一次倒计时信息框（每天最多一次，2026-11-11 主人拍板）
        ArenaAdHint.TryShow(data, _adBtnRt);   // 【2026-11-16】次数用完时指向看广告加号（一次性，尖角朝上气泡）
        if (_noticeText != null)
        {
            _noticeText.gameObject.SetActive(!string.IsNullOrEmpty(notice));
            if (!string.IsNullOrEmpty(notice)) _noticeText.text = notice;
        }
    }

    void Close()
    {
        if (_recordsRoot != null) _recordsRoot.SetActive(false);
        if (_rewardRoot != null) _rewardRoot.SetActive(false);
        if (_shopRoot != null) _shopRoot.SetActive(false);   // 商店页一并收起（关弹窗不留残页）
        ArenaShopInfoPopupUI.CloseIfOpen();   // 商品信息弹窗是 DDOL 独立实例，主弹窗关了顺带收掉
        ArenaSeasonHintPopup.CloseIfOpen();   // 赛季倒计时信息框同口径（防 DDOL 残页）
        _pendingRowIdx = -1;
        // 【2026-12-03 主人拍板】机器人积分只在玩家离线期间变化；
        // 关闭竞技场弹窗仍属于在线，不再刷新机器人分（原 RefreshBotScoresIfDue 调用停用）。
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 赛季结算倒计时提示（距结算 ≤CountdownPromptSeconds 时弹，短周期每赛季一次、长周期每天一次）。
    /// 文案与判定统一走 ArenaSeasonClock；弹完即记账。
    /// </summary>
    void TryShowSeasonHint(SaveData data)
    {
        if (!ArenaSeasonClock.ShouldPrompt(data)) return;
        long secsLeft = ArenaSeasonClock.SecondsUntilSettle();
        ArenaSeasonClock.MarkPrompted(data);
        string headline = ArenaSeasonClock.CountdownHeadline(secsLeft);
        ArenaSeasonHintPopup.Show("赛季结算提醒", headline, ArenaSeasonClock.CountdownText(secsLeft));
    }

    // ── 顶部一排（2026-10-30 主人拍板「对战次数/对战记录/排行奖励移出弹窗放到顶部一排」）──
    // 五个节点（TriesText 是 Panel 下的独立兄弟节点，必须跟胶囊一起挪）从 Panel reparent 到 Root
    //（Root 全屏 stretch 且与 Panel 同中心 → x 保持原值即保持主人原横排），纵位统一 TopBarY：
    // Panel 顶边 +570、标题横幅底 +516 → 一排按钮顶 +508，整排悬在金框外、标题之下，互不重叠。
    // ⚠ 预制体不动（先例：BuildRewardPanel 的 ApplyFillScreen 运行时改锚）——主人改 prefab 里这几颗的
    // 图/字号照常生效，位置与父级以这里的运行时摆位为准；要固进 prefab 等验收后再说。
    // 已把 "ArenaPopupUI" 加进 UiLayoutStretch.IndividuallyFitted（2026-10-30 主人反馈小分辨率
    // 金框挡住顶部一排）：ApplyVerticalSplit/EnsureFitBackdrop 整块跳过本弹窗，五节点恒为中心锚
    // y=450，与居中的 Panel/标题相对位置任何分辨率恒定（逻辑高恒 >=1280，金框顶 570 永在按钮顶
    // 508 之上 62px，挡不住）。
    /// <summary>顶部一排纵位（Root 本地、中心锚；Panel 顶 570 / 标题底 516 → 450 不撞任何元素）。</summary>
    const float TopBarY = 450f;

    /// <summary>移到顶部一排的节点（x 顺序即主人原横排：次数胶囊、次数数字、广告+2、对战记录、排行奖励）。</summary>
    static readonly string[] TopBarNodes = { "TriesCapsule", "TriesText", "AdBonusBtn", RecordBtnName, "RewardBtn" };

    void MoveTopBar()
    {
        // 【2026-10-30 主人已在预制体手摆 Top 节点：五节点归入其下（Top 贴顶锚 0.5,1 / pivot 顶中、
        // 位置主人自调），金框改高 1140→1000】代码完全让位——有 Top 就一个节点都不碰
        //（位置/父级/层级全以预制体为准，铁律 9）。自适应已实测闭环：Top 距屏顶恒定，金框顶距顶
        // 最矮情形（逻辑高 1280）=140 > 按钮底 133，任何分辨率都不遮挡。
        // 下面的运行时挪只剩「预制体还没有 Top」的兜底职责（正常永远走不到）。
        var topT = UiFind.Deep(transform, "Top");
        if (topT != null)
        {
            // 2026-11-01 主人拍板「跟主界面一样避开刘海」：主人手摆的 Top 排挂主界面同款
            // SafeAreaFitter.EnsureTopOffset（Offset 模式只下移 anchoredPosition、不碰锚点/布局；
            // 幂等可重复调，DDOL 常驻弹窗组件自己跟随安全区变化）。
            SafeAreaFitter.EnsureTopOffset(topT as RectTransform);
            return;   // 有 Top 就一个节点都不碰（位置/父级/层级全以预制体为准，铁律 9）
        }
        var root = UiFind.Deep(transform, "Root");
        if (root == null)
        {
            Debug.LogError("[Arena] 预制体缺节点：Root（顶部一排挪不动，留在弹窗内）");
            return;
        }
        var panel = UiFind.Deep(root, "Panel");   // 主面板（Root 子树内第一个 Panel；奖励面板的 Panel 在根下另一子树）
        // 插入点 = Panel 之后，且不低于主 Dim（背景必须在顶部一排之下）；记录/奖励面板在更后，打开时照常盖住顶部
        int insert = panel != null ? panel.GetSiblingIndex() + 1 : root.childCount;
        var dimT = UiFind.Deep(root, "Dim");
        if (dimT != null) insert = Mathf.Max(insert, dimT.GetSiblingIndex() + 1);
        for (int i = 0; i < TopBarNodes.Length; i++)
        {
            var t = UiFind.Deep(root, TopBarNodes[i]);
            if (t == null)
            {
                Debug.LogError($"[Arena] 预制体缺节点：{TopBarNodes[i]}（顶部一排少一件，留在原位）");
                continue;
            }
            t.SetParent(root, false);   // 保持本地值（Panel 与 Root 同中心，x 语义不变）
            var rt = (RectTransform)t;
            var p = rt.anchoredPosition;
            rt.anchoredPosition = new Vector2(p.x, TopBarY);   // 只改 y；x 保持主人原横排
            t.SetSiblingIndex(insert++);
        }
    }

    // ───────────────────────── 绑定（按节点名，契约以 ArenaPopupUI.prefab 为准） ─────────────────────────

    T Bind<T>(string name) where T : Component => Bind<T>(transform, name);

    /// <summary>searchRoot 从指定节点往下搜（Result/JobSelect 内部绑定用它，避开榜单行模板里的同名节点）。</summary>
    T Bind<T>(Transform searchRoot, string name) where T : Component
    {
        var t = UiFind.Deep(searchRoot, name);
        if (t == null)
        {
            Debug.LogError($"[Arena] 预制体缺节点：{name}（节点契约见 ArenaPopupUI.prefab，改名要两边对齐）");
            _bindFailed = true;
            return null;
        }
        return t.GetComponent<T>();
    }

    void Bind()
    {
        _scroll = Bind<ScrollRect>("List");
        if (_scroll == null) return;
        var viewport = UiFind.Deep(_scroll.transform, "Viewport");
        _content = UiFind.Deep(_scroll.transform, "Content") as RectTransform;
        _rowTemplate = UiFind.Deep(_scroll.transform, "RowTemplate")?.gameObject;
        if (viewport == null || _content == null || _rowTemplate == null)
        {
            Debug.LogError("[Arena] 预制体缺 List/Viewport/Content/RowTemplate（契约见 ArenaPopupUI.prefab）");
            _bindFailed = true;
            return;
        }
        // 滚动参数运行时兜一遍（幂等；主人手滑清了引用也不至于滚不动）
        _scroll.horizontal = false;
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = 15f;
        _scroll.viewport = viewport as RectTransform;
        _scroll.content = _content;

        _triesText = Bind<Text>("TriesText");
        _noticeText = Bind<Text>("NoticeText");
        if (_noticeText != null) _noticeText.gameObject.SetActive(false);

        // 顶部：看广告 +2 按钮
        // 【2026-11-01】广告过渡期（ADS_ENABLED=false）按钮折叠不显示（与结算双倍/佣兵活动同口径）；
        // 微信激励视频接入后自动恢复显示
        var adBtn = UiFind.Deep(transform, "AdBonusBtn");
        if (adBtn != null)
        {
            _adBtnRt = adBtn as RectTransform;
            if (!GameConfig.ADS_ENABLED)
            {
                adBtn.gameObject.SetActive(false);
            }
            else
            {
                var lt = UiFind.Deep(adBtn, "Label");
                if (lt != null) _adBtnText = lt.GetComponent<Text>();
                var btn = adBtn.GetComponent<Button>();
                if (btn == null) btn = adBtn.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(ArenaRules.RequestAdBonus);
            }
        }
        else { _bindFailed = true; Debug.LogError("[Arena] 预制体缺节点：AdBonusBtn"); }

        // 顶部：排行榜奖励（2026-10-29 深夜主人拍板：改开预制体里手摆的「排行奖励」面板，
        // 不再走通用 ShowNotice——5 档奖励行已烤在预制体里，面板自带 Dim 黑底）
        var rewardBtn = UiFind.Deep(transform, "RewardBtn");
        if (rewardBtn != null)
        {
            var btn = rewardBtn.GetComponent<Button>();
            if (btn == null) btn = rewardBtn.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(ShowRewardInfo);
        }
        else { _bindFailed = true; Debug.LogError("[Arena] 预制体缺节点：RewardBtn"); }

        // 顶部：「对战记录」按钮（主人已手摆，中文节点名）——只补 Button 与监听，
        // 排版/图一律以预制体为准（不再运行时克隆 RewardBtn：克隆会和主人手摆的那颗撞成两颗）
        var recordBtn = UiFind.Deep(transform, RecordBtnName);
        if (recordBtn != null)
        {
            var btn = recordBtn.GetComponent<Button>();
            if (btn == null) btn = recordBtn.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(ShowRecords);
        }
        else { _bindFailed = true; Debug.LogError("[Arena] 预制体缺节点：" + RecordBtnName + "（对战记录按钮）"); }

        // 竞技商店入口（2026-10-30 主人手摆 Top/竞技商店Btn）：开关「竞技商店」页
        var shopBtnT = UiFind.Deep(transform, ShopBtnName);
        if (shopBtnT != null)
        {
            var shopBtn = shopBtnT.GetComponent<Button>();
            if (shopBtn == null) shopBtn = shopBtnT.gameObject.AddComponent<Button>();
            shopBtn.onClick.AddListener(ShowShop);
        }
        else { _bindFailed = true; Debug.LogError("[Arena] 预制体缺节点：" + ShopBtnName + "（竞技商店按钮）"); }

        // 主弹窗右上 ×（预制体 CloseBtn）→ Close()。2026-10-30 主人报「点击关闭弹窗无反应」：
        // Close() 一直都在（收子面板 + 藏整弹窗），但这颗钮从来没绑过事件——补上（缺节点按铁律报错）。
        var mainCloseT = UiFind.Deep(transform, "CloseBtn");
        if (mainCloseT != null)
        {
            var mainCloseBtn = mainCloseT.GetComponent<Button>();
            if (mainCloseBtn == null) mainCloseBtn = mainCloseT.gameObject.AddComponent<Button>();
            mainCloseBtn.onClick.AddListener(Close);
        }
        else { _bindFailed = true; Debug.LogError("[Arena] 预制体缺节点：CloseBtn（主弹窗关闭钮）"); }

        // 前三领奖台（卡内同名子节点从各自卡根搜；点卡 → 详情）
        for (int r = 0; r < 3; r++)
        {
            var cardT = UiFind.Deep(transform, "Podium" + (r + 1));
            if (cardT == null)
            {
                Debug.LogError($"[Arena] 预制体缺节点：Podium{r + 1}");
                _bindFailed = true;
                continue;
            }
            _podRoot[r] = cardT.GetComponent<Image>();
            _podRank[r] = UiFind.Deep(cardT, "RankNum")?.GetComponent<Text>();
            _podHead[r] = UiFind.Deep(cardT, "HeadImg")?.GetComponent<Image>();
            _podName[r] = UiFind.Deep(cardT, "NameText")?.GetComponent<Text>();
            _podPts[r] = UiFind.Deep(cardT, "PtsText")?.GetComponent<Text>();
            // 2026-10-31 主人拍板「点前三名的卡也不用弹信息」：领奖台点卡弹档案已收掉（原 cardBtn+ShowDetailForRank 整块删除）。
            // 领奖台卡点击零反应；机器人档案弹窗整条链（ShowBotDetail/BuildBotDetail/FillLoadout）同批删除。
        }

        // 我的排名条
        _myRankText = Bind<Text>("MyRankText");
        _myHead = Bind<Image>("MyHead");
        _myName = Bind<Text>("MyName");
        _myPtsText = Bind<Text>("MyPtsText");

        // 2026-10-29 主人已把对战美术换进预制体；ApplyArt 保留作同值保险（路径加载图 = 预制体同款，
        // 防换机/prefab 引用悬空时运行时没图），须在 BuildRows 前设好行模板图
        ApplyArt();
        BuildRows();
        BuildRecords();       // 对战记录弹窗：绑定主预制体里已有的 ArenaBattleRecords 节点
        BuildRewardPanel();   // 排行奖励面板：绑定主预制体里已有的 EvacuateConfirmPopup 节点（自带 Dim 黑底）
        BuildShop();          // 竞技商店页：绑定主人手摆的「竞技商店」节点 + 克隆商品单元排格（不进 prefab）
        MoveTopBar();         // 顶部一排：对战次数/对战记录/排行奖励移出弹窗（2026-10-30 主人拍板）

        ArenaRules.Changed += Refresh;
    }



    // ───────────────────────── 建树小工具（详情弹窗运行时建树用） ─────────────────────────

    static Vector2 V2(float x, float y) => new Vector2(x, y);

    static void SetRT(RectTransform rt, Vector2 amin, Vector2 amax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = amin;
        rt.anchorMax = amax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }
}
