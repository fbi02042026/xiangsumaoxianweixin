using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险日志：以 Resources/Prefabs/Town/AdventureLogUI 预制体为准。
/// 只绑定节点、改显隐/文本；不重建层级、不覆盖预制体资源。
/// </summary>
public partial class AdventureLogUI : MonoBehaviour, ITownPage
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
    // 【2026-12-30 主人拍板】主线/支线/世界三页右侧内容底图换成成就卡片底条；缓存预制体原值供图鉴页还原
    Image _rowBgImage, _artBgImage;
    Sprite _origRowBg, _origArtBg;
    Image.Type _origRowType, _origArtType;
    Color _origRowColor, _origArtColor;
    bool _logBgOrigCached;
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
        EnsureEmblemEntry();   // 2026-12-29 每次显示都补图/回亮/钉左下角，保证引导期与之后一致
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
