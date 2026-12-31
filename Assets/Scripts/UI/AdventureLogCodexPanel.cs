using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险日志图鉴（Paper1）：复用用户手做节点。
/// 怪物格模板：Paper1/怪物（iconbg/普通边框|boss边框/icon、name、boss）
/// 详情：Paper1/ActiveCard + ClaimAch
/// 佣兵按 普通/稀有/传奇 分页；怪物按场景章节分页。
/// </summary>
public partial class AdventureLogCodexPanel
{
    const int Cols = 4;
    const float CellGapX = 10f;
    const float CellGapY = 14f;
    // 【2026-12-06 主人需求】佣兵图鉴按「组合推荐」形式：每张卡下方一行职业名。
    // 文字取花名册现成的 Role（剑盾卫士/游侠/狂战士/牧师…），不新增文案；只加这一行，卡内一律不碰。
    const float RoleLabelH = 26f;       // 卡下职业名行高
    const int RoleLabelFontSize = 20;   // 卡下职业名字号
    const float RoleGapFromName = 4f;   // 卡下职业名与卡内真名的纵向间距
    // 2026-10-23 主人拍板：图鉴运行时元素放大一档，预制体节点不碰（以下均为代码 new 出来的元素）
    const float HeaderH = 64f;              // 章节头横条高（原 36）
    // 2026-10-31 主人报「怪物图鉴/暮影森林两个标题大小反了」：章节头（暮影森林等章节名）
    // 从 32 收小到 24；页签（怪物图鉴/佣兵图鉴）在 Ensure 里从预制体 25 提到 40，
    // 恢复「页面名 > 章节名」的层级（覆盖 2026-10-23 的 20→32 放大一档拍板）。
    const int SectionHeaderFontSize = 24;   // 章节头字号（原 20 → 32 → 24）
    static readonly Vector2 PageLabelSize = new Vector2(130f, 44f); // 页码标签框（原 90×32）
    const int PageLabelFontSize = 28;       // 页码标签字号（原 20）
    static readonly Vector2 TinyBtnSize = new Vector2(56f, 44f);    // 翻页小按钮（原 40×32）
    const int TinyBtnFontSize = 28;         // 翻页小按钮字号（原 20）
    const float PageBtnOffsetX = 100f;      // 翻页按钮距中心（原 90，给加宽的页码标签让位）
    const float PagePad = 8f;
    const float SectionGap = 16f;      // 章与章（区与区）之间的间距
    const float BottomBarReserve = 64f; // 底部翻页条留白，避免最后一行被箭头挡住
    // 2026-10-24 主人报「每个标签的页面上面都空了一截」：页签已改挂纸顶（见 PrepareCodexScrollArea），
    // 滚动区顶收到 0.92、章节头只让 PagePad，不再对横幅做二次让位（旧 BannerTopOffset 已删）

    private static readonly Color NormalMonsterNameColor = new Color(0.78f, 0.12f, 0.12f, 1f);
    private static readonly Color BossMonsterNameColor = new Color(0.55f, 0.20f, 0.78f, 1f);
    // 【2026-12-30 主人「增加的属性按品质换颜色」】段头下羁绊被动属性字按小队最高佣兵稀有度着色；
    // 色相取 RarityPalette 三档（灰白/亮青蓝/橙金），压暗到本页米黄纸底上可读（对比度 ≥4:1）。
    private static readonly Color BondCommonColor = new Color(0.30f, 0.26f, 0.22f, 1f);
    private static readonly Color BondRareColor = new Color(0.06f, 0.30f, 0.42f, 1f);
    private static readonly Color BondLegendaryColor = new Color(0.50f, 0.28f, 0.04f, 1f);

    readonly Transform _frame;
    GameObject _root;
    GameObject _paperTask;
    ScrollRect _scroll;
    RectTransform _content;
    GameObject _cellTemplate;
    Text _pageTitle;
    Button _prevBtn;
    Button _nextBtn;
    Text _pageLabel;

    // 详情弹层（复用 Paper1/ActiveCard）
    GameObject _detailRoot;
    Text _detailTitle;
    Text _detailDesc;
    Text _detailObj;
    Text _detailProg;
    Button _claimBtn;
    Text _claimLabel;
    Image _detailMaskImg;

    readonly List<GameObject> _spawned = new List<GameObject>();
    int _page;
    bool _mercMode;
    string _selectedId;
    bool _selectedIsMerc;
    bool _selectedBossOrLegend;


    public GameObject Root => _root;

    public AdventureLogCodexPanel(Transform frame)
    {
        _frame = frame;
        _paperTask = frame != null ? frame.Find("Paper")?.gameObject : null;
    }

    public void Ensure()
    {
        if (_root != null) return;
        if (_frame == null) return;

        var paper1 = _frame.Find("Paper1");
        if (paper1 == null)
        {
            Debug.LogError("[AdventureLogCodex] 找不到 Paper1，请在预制体 Frame 下保留手做 Paper1");
            return;
        }
        _root = paper1.gameObject;

        // 2026-10-24 主人报「页面上方空一截」：页签 bg（内含 OngoingHeader 页签名）在预制体里
        // 按 1280 设计稿的绝对偏移(+420)中心锚定，纸拉高后从纸顶下坠约 160px 且被内容盖住。
        // 改挂纸顶（距顶 58，与任务页 AdventureLogUI.EnsurePaperTopLayout 同节奏），只动 y 不动尺寸。
        var labelBg = paper1.Find("bg") as RectTransform;
        if (labelBg != null)
        {
            labelBg.anchorMin = new Vector2(0.5f, 1f);
            labelBg.anchorMax = new Vector2(0.5f, 1f);
            labelBg.pivot = new Vector2(0.5f, 1f);
            // 【2026-12-31 主人「标题还是偏下」】原挂顶偏移 -58 偏低，新米色横幅更扁，上挪到 -24 贴顶。
            labelBg.anchoredPosition = new Vector2(labelBg.anchoredPosition.x, -24f);

            // 【2026-12-31 主人需求】图鉴标题底框（怪物图鉴 / 佣兵图鉴共用 Paper1/bg 这一个节点）
            // 换成新米色金边横条「界面横幅」（UI/AdventureLog/Frames/界面横幅.png，500×100）。
            // 只换图不改尺寸/位置/文字；两个标题页共用同一份，切页只改文字，底框同步生效。
            var bgImg = labelBg.GetComponent<Image>();
            var titleSp = UiKeyedBackgrounds.LogFrame("界面横幅");
            if (bgImg != null && titleSp != null)
            {
                bgImg.sprite = titleSp;
                bgImg.type = Image.Type.Sliced;
                bgImg.preserveAspect = false;
                bgImg.color = Color.white;
            }
            else
            {
                Debug.LogError("[AdventureLogCodex] 图鉴标题底框「界面横幅」缺失或节点无 Image："
                    + "UI/AdventureLog/Frames/界面横幅.png（" + (bgImg == null ? "bg无Image" : "sprite为空") + "）");
            }
        }
        else
            Debug.LogError("[AdventureLogCodex] 找不到 Paper1/bg，页签贴顶修复跳过");

        // 模板：怪物
        var cell = FindChildByNames(paper1, "怪物", "MonsterCell");
        if (cell != null)
        {
            if (cell.name != "MonsterCell")
                cell.name = "MonsterCell"; // 便于后续绑定，不改 prefab 文件
            _cellTemplate = cell.gameObject;
            _cellTemplate.SetActive(false);
            if (_cellTemplate.transform.parent != null
                && _cellTemplate.transform.parent.name != "Content")
            {
                // 模板放在 Paper1 下即可，克隆时挂到 Content
            }
        }

        _scroll = paper1.Find("Scroll")?.GetComponent<ScrollRect>();
        _content = _scroll != null ? _scroll.content : paper1.Find("Scroll/Viewport/Content") as RectTransform;
        if (_content == null)
            _content = FindDeep(paper1, "Content") as RectTransform;

        // 页标题：bg/OngoingHeader 或 OngoingHeader
        var header = paper1.Find("bg/OngoingHeader") ?? FindDeep(paper1, "OngoingHeader");
        if (header != null)
            _pageTitle = header.GetComponent<Text>() ?? header.GetComponentInChildren<Text>(true);

        // 2026-10-31 主人报「两个标题大小反了」：页签（怪物图鉴/佣兵图鉴）预制体字号 25，
        // 且节点 scale 0.667（视觉仅约 17），比章节头还小 —— 提到 40（视觉约 26），
        // 并放开横向 Overflow 防 4 字换行；只动字号与溢出模式，不动框/颜色/位置。
        if (_pageTitle != null)
        {
            _pageTitle.fontSize = 40;
            _pageTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            _pageTitle.verticalOverflow = VerticalWrapMode.Overflow;
            // 【2026-12-31 主人需求】标题底框已换成新米色横幅（浅底），原米黄字色（近白）在浅底上看不见。
            // 按参考图改成深棕褐色字 + 加粗，保证浅底横幅上的对比度。
            _pageTitle.color = new Color(0.29f, 0.16f, 0.06f, 1f);
            _pageTitle.fontStyle = FontStyle.Bold;
        }

        EnsurePageButtons(paper1);
        BindDetail(paper1);

        if (_cellTemplate == null)
            Debug.LogError("[AdventureLogCodex] 找不到怪物格子模板（节点名「怪物」）");
        if (_content == null)
            Debug.LogError("[AdventureLogCodex] 找不到 Paper1/Scroll/.../Content");

        LayoutPageButtons(paper1);
        HideDetail();
        PrepareCodexScrollArea();
        _root.SetActive(false);
    }

    void PrepareCodexScrollArea()
    {
        if (_scroll == null) return;
        _scroll.gameObject.SetActive(true);
        _scroll.enabled = true;
        _scroll.horizontal = false;
        _scroll.vertical = true;

        var scrollRt = _scroll.transform as RectTransform;
        if (scrollRt != null)
        {
            // 【2026-10-24 修「页面上方空一截」】页签 bg 已改挂纸顶（距顶 58），滚动区顶从
            // 0.88 收到 0.92（顶边留白 155→约 104），首行章节头只让 PagePad，紧贴页签下方；
            // 横幅(biaotou)底沿在纸顶下约 86，与章节头顶(约 112)不相交，无需再让位。
            scrollRt.anchorMin = new Vector2(0.04f, 0.10f);
            scrollRt.anchorMax = new Vector2(0.96f, 0.92f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            scrollRt.anchoredPosition = Vector2.zero;
        }

        if (_scroll.viewport != null)
        {
            var vp = _scroll.viewport;
            vp.anchorMin = Vector2.zero;
            vp.anchorMax = Vector2.one;
            vp.offsetMin = Vector2.zero;
            vp.offsetMax = Vector2.zero;
        }

        if (_content != null)
        {
            var vlg = _content.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) vlg.enabled = false;
            var csf = _content.GetComponent<ContentSizeFitter>();
            if (csf != null) csf.enabled = false;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
        }
    }

    void EnsurePageButtons(Transform paper1)
    {
        var prev = FindChildByNames(paper1, "PrevPage", "上一页");
        var next = FindChildByNames(paper1, "NextPage", "下一页");

        // 翻页条统一挂到 Paper1 根下，确保能锚定到页面最下方并浮在 Scroll 之上
        var bar = paper1.Find("PageBar") ?? FindDeep(paper1, "PageBar");
        if (bar == null)
        {
            var go = new GameObject("PageBar", typeof(RectTransform));
            go.transform.SetParent(paper1, false);
            bar = go.transform;
        }
        else if (bar.parent != paper1)
        {
            bar.SetParent(paper1, false);
        }
        bar.SetAsLastSibling();

        if (prev == null) prev = CreateTinyBtn(bar, "PrevPage", "<", new Vector2(-PageBtnOffsetX, 0f));
        else if (prev.parent != bar) prev.SetParent(bar, false);
        if (next == null) next = CreateTinyBtn(bar, "NextPage", ">", new Vector2(PageBtnOffsetX, 0f));
        else if (next.parent != bar) next.SetParent(bar, false);

        // 中间页码
        var labelTr = bar.Find("PageLabel");
        if (labelTr == null)
        {
            var lgo = new GameObject("PageLabel", typeof(RectTransform));
            lgo.transform.SetParent(bar, false);
            var lrt = (RectTransform)lgo.transform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = Vector2.zero;
            lrt.sizeDelta = PageLabelSize; // 2026-10-23 主人拍板：90×32 → 130×44
            var lt = lgo.AddComponent<Text>();
            lt.font = GameFonts.GetChinese();
            lt.fontSize = PageLabelFontSize;
            lt.alignment = TextAnchor.MiddleCenter;
            lt.color = new Color(0.28f, 0.18f, 0.1f, 1f);
            _pageLabel = lt;
        }
        else
        {
            _pageLabel = labelTr.GetComponent<Text>();
        }

        _prevBtn = prev.GetComponent<Button>() ?? prev.gameObject.AddComponent<Button>();
        _nextBtn = next.GetComponent<Button>() ?? next.gameObject.AddComponent<Button>();
        _prevBtn.transition = Selectable.Transition.None;
        _nextBtn.transition = Selectable.Transition.None;
        _prevBtn.onClick.RemoveAllListeners();
        _nextBtn.onClick.RemoveAllListeners();
        _prevBtn.onClick.AddListener(() => ShiftPage(-1));
        _nextBtn.onClick.AddListener(() => ShiftPage(1));

        LayoutPageButtons(paper1);
    }

    void LayoutPageButtons(Transform paper1)
    {
        if (paper1 == null) return;
        var bar = paper1.Find("PageBar") as RectTransform;
        if (bar == null) return;

        // 页面最下方居中
        bar.anchorMin = new Vector2(0.5f, 0f);
        bar.anchorMax = new Vector2(0.5f, 0f);
        bar.pivot = new Vector2(0.5f, 0f);
        bar.anchoredPosition = new Vector2(0f, 28f);
        bar.sizeDelta = new Vector2(260f, 44f);
        bar.SetAsLastSibling();

        var prev = bar.Find("PrevPage") as RectTransform;
        var next = bar.Find("NextPage") as RectTransform;
        if (prev != null) prev.anchoredPosition = new Vector2(-PageBtnOffsetX, 0f);
        if (next != null) next.anchoredPosition = new Vector2(PageBtnOffsetX, 0f);
    }

    void BindDetail(Transform paper1)
    {
        _detailRoot = paper1.Find("ActiveCard")?.gameObject;
        if (_detailRoot == null) return;
        _detailTitle = FindDeep(_detailRoot.transform, "ActiveTitle")?.GetComponent<Text>();
        _detailDesc = FindDeep(_detailRoot.transform, "ActiveDesc")?.GetComponent<Text>();
        var art = FindDeep(_detailRoot.transform, "Art");
        if (art != null)
        {
            _detailObj = art.Find("Objective")?.GetComponent<Text>();
            _detailProg = art.Find("Progress")?.GetComponent<Text>();
        }
        _detailMaskImg = FindDeep(_detailRoot.transform, "mask")?.Find("Image")?.GetComponent<Image>();

        var claim = paper1.Find("ClaimAch");
        if (claim != null)
        {
            _claimBtn = claim.GetComponent<Button>() ?? claim.gameObject.AddComponent<Button>();
            _claimLabel = FindDeep(claim, "T")?.GetComponent<Text>()
                          ?? claim.GetComponentInChildren<Text>(true);
            _claimBtn.transition = Selectable.Transition.None;
            _claimBtn.onClick.RemoveAllListeners();
            _claimBtn.onClick.AddListener(OnClaimReward);
        }
    }

    public void ShowMonsters()
    {
        Ensure();
        _mercMode = false;
        _page = Mathf.Clamp(_page, 1, MonsterSpreadCount());
        if (_paperTask != null) _paperTask.SetActive(false);
        if (_root != null) _root.SetActive(true);
        PrepareCodexScrollArea();
        HideDetail();
        Rebuild();
    }

    public void ShowMercs()
    {
        Ensure();
        _mercMode = true;
        if (_paperTask != null) _paperTask.SetActive(false);
        if (_root != null) _root.SetActive(true);
        PrepareCodexScrollArea();
        Rebuild();
    }

    public void Hide()
    {
        ClearSpawned();
        HideDetail();
        CodexInfoPopupUI.HideActive();
        var paper1 = ResolvePaper1();
        if (paper1 != null)
            paper1.gameObject.SetActive(false);
        if (_paperTask != null)
            _paperTask.SetActive(true);
    }

    Transform ResolvePaper1()
    {
        if (_root != null) return _root.transform;
        return _frame != null ? _frame.Find("Paper1") : null;
    }

    // 一页放两章 → 页数 = ceil(章数 / 2)
    static int MonsterSpreadCount()
    {
        return Mathf.Max(1, Mathf.CeilToInt(AdventureCodex.MaxMonsterChapter() / 2f));
    }

    void ShiftPage(int delta)
    {
        if (_mercMode) return; // 佣兵单页展示三区域，不翻页
        _page = Mathf.Clamp(_page + delta, 1, MonsterSpreadCount());
        HideDetail();
        Rebuild();
    }

    void Rebuild()
    {
        ClearSpawned();
        if (_content == null || _cellTemplate == null) return;

        // 佣兵单页三区域 → 隐藏翻页箭头/页码；怪物 → 显示
        if (_prevBtn != null) _prevBtn.gameObject.SetActive(!_mercMode);
        if (_nextBtn != null) _nextBtn.gameObject.SetActive(!_mercMode);
        if (_pageLabel != null) _pageLabel.gameObject.SetActive(!_mercMode);

        if (_mercMode) RebuildMerc();
        else RebuildMonster();

        if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        GameFonts.ApplyToHierarchy(_content);
    }

    void RebuildMonster()
    {
        int spreads = MonsterSpreadCount();
        int spread = Mathf.Clamp(_page, 1, spreads);
        _page = spread;
        int totalCh = AdventureCodex.MaxMonsterChapter();
        int c1 = spread * 2 - 1;
        int c2 = c1 + 1;

        SetPageTitle("怪物图鉴");
        SetPageLabel($"{spread}/{spreads}");

        // 2026-10-24 主人拍板：页签贴顶后章节头直接跟在页签下方，不再对横幅二次让位
        float y = -PagePad;
        y = SpawnChapterSection(c1, y);
        if (c2 <= totalCh) y = SpawnChapterSection(c2, y);
        y -= BottomBarReserve;
        SetContentHeight(-y + PagePad);
    }

    float SpawnChapterSection(int chapter, float y)
    {
        bool unlocked = AdventureCodex.ChapterUnlocked(chapter);
        string title = GameConfig.GetChapterMapName(chapter);
        float cellW, cellH;
        GetCellSize(out cellW, out cellH);
        float gridW = Cols * cellW + (Cols - 1) * CellGapX;
        y = SpawnSectionBanner(unlocked ? title : $"{title}（未解锁）", y, gridW);

        var list = AdventureCodex.MonstersForChapter(chapter);
        int col = 0;
        float rowTop = y;
        float originX = -gridW * 0.5f;

        for (int i = 0; i < list.Count; i++)
        {
            if (col == 0) rowTop = y;
            float x = originX + col * (cellW + CellGapX) + cellW * 0.5f;
            SpawnMonsterCell(list[i], unlocked, new Vector2(x, rowTop - cellH * 0.5f), cellW, cellH);
            col++;
            if (col >= Cols)
            {
                col = 0;
                y -= cellH + CellGapY;
            }
        }
        if (col != 0) y -= cellH + CellGapY;
        return y - SectionGap;
    }

    /// <summary>
    /// 【2026-12-02 主人需求】佣兵图鉴改成按羁绊小队排列：一支小队一段（段头 = 队名），
    /// 越厉害的小队越靠后 —— 顺序真源是 <see cref="MercSquadDefs.All"/>，本页不自己排序。
    /// 未编队的条目（剧情 NPC）收在最后的「其他人物」段；玩家不算佣兵，不在任何队里。
    /// </summary>
    void RebuildMerc()
    {
        SetPageTitle("佣兵图鉴");
        SetPageLabel("");

        // 2026-10-24 主人拍板：页签贴顶后章节头直接跟在页签下方，不再对横幅二次让位
        float y = -PagePad;
        var list = new List<AdventureLogCatalog.MercEntry>();
        var squads = MercSquadDefs.All;
        for (int s = 0; s < squads.Count; s++)
        {
            var squad = squads[s];
            list.Clear();
            if (squad?.Members != null)
            {
                for (int m = 0; m < squad.Members.Length; m++)
                {
                    if (AdventureLogCatalog.TryFindMerc(squad.Members[m], out var entry))
                        list.Add(entry);
                    else
                        Debug.LogError("[Codex] 小队「" + squad.Name + "」的成员 " + squad.Members[m]
                            + " 在图鉴花名册里查不到 —— 把 MercSquadDefs 的名单和 AdventureLogCatalog 对齐");
                }
            }
            if (list.Count == 0) continue;
            y = SpawnMercGrid(list, squad.Name, y, squad.Bond);
        }

        // 未编队条目（剧情 NPC 等）：不占小队位，单独一段收在最后
        list.Clear();
        var mercs = AdventureLogCatalog.Mercs;
        for (int i = 0; i < mercs.Length; i++)
        {
            if (mercs[i].HideInCodex) continue;                 // 酒馆 NPC（独眼）不是佣兵，不进图鉴
            if (MercSquadDefs.Of(mercs[i].Id) != null) continue; // 已经在上面某一队里
            list.Add(mercs[i]);
        }
        if (list.Count > 0) y = SpawnMercGrid(list, "其他人物", y, SquadBondId.None);

        y -= BottomBarReserve;
        SetContentHeight(-y + PagePad);
    }

    /// <summary>
    /// 按给定名单摊一段佣兵格子（段头 + 每行最多 <see cref="Cols"/> 个）。
    /// 【2026-12-02】一队只有 3 人，不满一行时整行居中（旧版按稀有度分段、段里人多，左对齐不明显）。
    /// </summary>
    float SpawnMercGrid(List<AdventureLogCatalog.MercEntry> list, string title, float y, SquadBondId bond)
    {
        float cellW, cellH;
        GetCellSize(out cellW, out cellH);

        // 一队只有 3 人：段头宽度跟这一行格子同宽（不再用 4 列满宽，否则横条比内容宽出一截）
        // 【2026-12-31 主人需求】小队段 3 个头像之间间隔放大；怪物页仍走 CellGapX。
        // 20 是上限校验过的值：底框宽 = 3×100 + 2×20 + 2×36 = 412 ≤ 滚动区宽 439.8（720 逻辑宽，两侧各留 13.9）
        float gapX = bond != SquadBondId.None ? 20f : CellGapX;
        int perRow = Mathf.Max(1, Mathf.Min(Cols, list.Count));
        float rowW = perRow * cellW + (perRow - 1) * gapX;
        float bannerW = Mathf.Max(rowW, 200f);

        // 【2026-12-06 主人需求】段头下加一行羁绊被动属性字（真源 = SquadBondDef.PassiveText；无羁绊的「其他人物」不显示）。
        // 只建纯文字、不铺底、不加框（铁律 31 角标口径同款）；文案取自真源，不在这里另写第二套数值。
        // 【2026-12-30 主人「按品质换颜色」】品质口径 = 队内三人最高佣兵稀有度（Common/Rare/Legendary），
        // 用于羁绊属性字着色；段头底图 12-30 起统一紫金石座横幅「小队段头横幅」（不分品质）。无羁绊的「其他人物」保持原标签底。
        var bondDef = SquadBondDefs.Get(bond);
        MercRosterDefs.MercRarity? topRarity = null;
        if (bondDef != null)
        {
            var maxRarity = MercRosterDefs.MercRarity.Common;
            for (int i = 0; i < list.Count; i++)
            {
                var r = AdventureCodex.GetMercRarity(list[i]);
                if (r > maxRarity) maxRarity = r;
            }
            topRarity = maxRarity;
        }
        y = SpawnSectionBanner(title, y, bannerW, topRarity);
        if (bondDef != null)
            y = SpawnBondLine(bondDef.PassiveText, y, bannerW, topRarity.Value);

        // 【2026-12-30 主人「这页排版中间的空隙太大」】参考本页手摆格子模板的真实内容边界
        // （iconbg 顶 +50、name 底 -84.7，共 134.7；GetCellSize 估出的 192.7 多出 58px 虚高，
        // 被平摊到头像上方与名字下方），并沿用同页横幅下留白 10 / 段间距 SectionGap 16 的节奏。
        const float BondToGridGap = 10f;   // 与 SpawnSectionBanner 下留白同值
        var tpl = _cellTemplate != null ? _cellTemplate.transform : null;
        var iconbgRt = tpl != null ? FindDeep(tpl, "iconbg") as RectTransform : null;
        var nameRt = tpl != null ? FindDeep(tpl, "name") as RectTransform : null;
        float contentTop = iconbgRt != null ? iconbgRt.anchoredPosition.y + iconbgRt.rect.height * 0.5f : 50f;
        float contentBottom = nameRt != null ? nameRt.anchoredPosition.y - nameRt.rect.height * 0.5f : -84.7f;
        float contentH = contentTop - contentBottom;
        float mercCellH = contentH + BondToGridGap;

        float originX = -rowW * 0.5f;

        // 【2026-12-31 主人需求】小队段在 3 个佣兵格子外面垫一张米色金边大底框「佣兵底框」
        // （UI/AdventureLog/Frames/佣兵底框.png，369×156，参考图版式：横幅下、整队格子的包裹底）。
        // 只在「小队」段铺（有羁绊的真队伍）；「其他人物」杂项段不铺（它不是一支队伍）。
        // 底框先建 = 在格子之下（同 _content 下后建的格子盖住它，天然垫底）。
        // gridStartY = 格子行顶（对齐到框内部）；tailReserve = 框底留白（段末要扣掉，让框包住格子）。
        float gridStartY = y;
        float tailReserve = 0f;
        if (bondDef != null)
        {
            SpawnSquadBacker(y, rowW, contentH, out gridStartY, out tailReserve);
            // 【2026-12-31 自检修正】格子落位还要再减 BondToGridGap，这里补回 10px 让内容在框内上下真正居中
            //（否则距框顶 36、距框底 16，整体偏下）。
            gridStartY += BondToGridGap;
        }

        int col = 0;
        float rowTop = gridStartY;
        for (int i = 0; i < list.Count; i++)
        {
            if (col == 0) rowTop = gridStartY;
            float x = originX + col * (cellW + gapX) + cellW * 0.5f;
            SpawnMercCell(list[i], new Vector2(x, rowTop - BondToGridGap - contentTop), cellW, cellH);
            col++;
            if (col >= Cols)
            {
                col = 0;
                gridStartY -= mercCellH + CellGapY;
            }
        }
        if (col != 0) gridStartY -= mercCellH + CellGapY;
        // 【2026-12-31 主人需求】队伍与队伍之间多留间隔；怪物页仍走 SectionGap=16
        float squadGap = bond != SquadBondId.None ? 40f : SectionGap;
        return gridStartY - tailReserve - squadGap + CellGapY;   // 段末扣框底留白，段间距 = squadGap
    }

    void GetCellSize(out float w, out float h)
    {
        w = 100f;
        h = 140f;
        if (_cellTemplate == null) return;
        var rt = _cellTemplate.GetComponent<RectTransform>();
        if (rt != null)
        {
            // 模板可能是零尺寸锚点，取 iconbg + name 估算
            var iconbg = FindDeep(_cellTemplate.transform, "iconbg") as RectTransform;
            var name = FindDeep(_cellTemplate.transform, "name") as RectTransform;
            if (iconbg != null && iconbg.rect.width > 1f) w = iconbg.rect.width;
            float nameH = name != null ? Mathf.Abs(name.anchoredPosition.y) + name.rect.height * 0.5f : 30f;
            h = (iconbg != null ? iconbg.rect.height : 100f) + nameH + 8f;
            if (rt.rect.width > 1f) w = Mathf.Max(w, rt.rect.width);
            if (rt.rect.height > 1f) h = Mathf.Max(h, rt.rect.height);
        }
    }

    void SetContentHeight(float h)
    {
        if (_content == null) return;
        var sd = _content.sizeDelta;
        sd.y = Mathf.Max(180f, h);
        sd.x = 0f;
        _content.sizeDelta = sd;
    }

    void SetPageTitle(string text)
    {
        if (_pageTitle != null) _pageTitle.text = text ?? "";
    }

    void SetPageLabel(string text)
    {
        if (_pageLabel != null) _pageLabel.text = text ?? "";
    }

    float SpawnSectionBanner(string text, float y, float gridW = 0f, MercRosterDefs.MercRarity? rarity = null)
    {
        // 复用格子名条风格：简单 Text 横条
        var go = new GameObject("SectionHeader", typeof(RectTransform));
        go.transform.SetParent(_content, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        // 与格子网格同宽，避免标题条随屏幕宽忽长忽短；窄屏再收窄防溢出
        float width = gridW > 1f ? gridW : 420f;
        if (_content != null && _content.rect.width > 1f)
            width = Mathf.Min(width, _content.rect.width - 20f);
        float bannerH = HeaderH;
        var img = go.AddComponent<Image>();
        float labelLift = 0f;          // 小队段头文字上移量（紫区偏上，见下）
        int bannerFontSize = SectionHeaderFontSize;
        bool bannerBold = false;
        if (rarity.HasValue)
        {
            // 【2026-12-30 主人「你直接生成一个这个图不行吗」】AI 按原「图层 1」紫金石座造型绘制的高清原画
            // 「小队段头横幅」（936×293，原生透明底已清理 alpha=1~2 隐形噪点，零毛边、无内嵌文字）。
            // 实测紫面内框 y=18~227（中心在整图高 41.8% 处），名字按 labelLift 上移对准；白字 28 加粗。
            // 宽 260 居中（高按原比例自动算 ≈ 81.4），零拉伸；品质区分留给下方属性字颜色。
            float bw = Mathf.Min(260f, width);
            var plate = UiKeyedBackgrounds.LogFrame("小队段头横幅");
            if (plate != null)
            {
                width = bw;
                bannerH = bw * plate.rect.height / Mathf.Max(1f, plate.rect.width);
                img.sprite = plate;
                img.type = Image.Type.Simple;
                img.preserveAspect = true;
                img.color = Color.white;
                labelLift = bannerH * 0.082f; // 紫面视觉中心 41.8% vs 几何中心 50%
                bannerFontSize = 28;
                bannerBold = true;
            }
            else
            {
                Debug.LogError("[Codex] 小队段头横幅底图缺失：UI/AdventureLog/Frames/小队段头横幅（" + text + "）");
                UiKeyedBackgrounds.ApplyLogBar(img);
                if (img.sprite == null) img.color = new Color(0.35f, 0.22f, 0.14f, UiKeyedBackgrounds.LogBarAlpha);
            }
        }
        else
        {
            // 2026-11-07 主人拍板：横条底 70% 不透明（单一出口 UiKeyedBackgrounds.LogBarAlpha）
            UiKeyedBackgrounds.ApplyLogBar(img);
            if (img.sprite == null) img.color = new Color(0.35f, 0.22f, 0.14f, UiKeyedBackgrounds.LogBarAlpha);
        }
        rt.sizeDelta = new Vector2(width, bannerH);
        rt.anchoredPosition = new Vector2(0f, y);

        var tGo = new GameObject("Label", typeof(RectTransform));
        tGo.transform.SetParent(go.transform, false);
        var tr = (RectTransform)tGo.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(0f, labelLift);
        tr.offsetMax = new Vector2(0f, labelLift);
        var tx = tGo.AddComponent<Text>();
        tx.font = GameFonts.GetChinese();
        tx.fontSize = bannerFontSize; // 小队段头 28 加粗；怪物/其他人物段沿用 SectionHeaderFontSize(24)
        if (bannerBold) tx.fontStyle = FontStyle.Bold;
        tx.alignment = TextAnchor.MiddleCenter;
        tx.color = Color.white;
        tx.text = text ?? "";

        _spawned.Add(go);
        return y - bannerH - 10f;
    }

    /// <summary>
    /// 【2026-12-06 主人需求】小队段头下方一行羁绊被动属性字：与段头同宽、居中、纯文字不铺底。
    /// 文案真源 = <see cref="SquadBondDef.PassiveText"/>，本方法只负责摆一行字，不另写数值。
    /// 返回扣掉本行高度后的 y（纵向排版，符合铁律 20 允许的 y 排版）。
    /// </summary>
    float SpawnBondLine(string text, float y, float gridW, MercRosterDefs.MercRarity rarity)
    {
        const float lineH = 34f;   // 属性字 26 号加粗，行高跟着加
        if (string.IsNullOrEmpty(text)) return y;
        var go = new GameObject("BondLine", typeof(RectTransform));
        go.transform.SetParent(_content, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        float width = gridW > 1f ? gridW : 420f;
        if (_content != null && _content.rect.width > 1f)
            width = Mathf.Min(width, _content.rect.width - 20f);
        rt.sizeDelta = new Vector2(width, lineH);
        rt.anchoredPosition = new Vector2(0f, y);

        var t = go.AddComponent<Text>();
        t.font = GameFonts.GetChinese();
        // 【2026-12-31 主人「队伍属性要在大点 加粗」】20 → 26 + Bold
        // 26 是实测上限：最长文案「全队攻击 +8%、防御 +8%、受伤 -8%」按 fusion-pixel 宽 416 ≤ 滚动区 439.8（28 号会到 448 被裁）
        t.fontSize = 26;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = BondRarityColor(rarity); // 按小队最高佣兵稀有度（普通/稀有/传说）
        t.text = text ?? "";
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        _spawned.Add(go);
        return y - lineH - 2f;
    }

    static Color BondRarityColor(MercRosterDefs.MercRarity rarity)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary: return BondLegendaryColor;
            case MercRosterDefs.MercRarity.Rare: return BondRareColor;
            default: return BondCommonColor;
        }
    }

    /// <summary>
    /// 【2026-11-07 主人拍板】图鉴详情里的「出现的位置」只写地点名：
    /// 去掉「·普通关 / ·精英关 / ·首领关 / ·教学关」等后缀，只留「暮影森林」。
    /// 怪物 / 佣兵两个详情弹窗共用这一个出口；数据里 Place 原值不动。
    /// </summary>
    static string CodexPlaceName(string place)
    {
        if (string.IsNullOrEmpty(place)) return "";
        int i = place.IndexOf('\u00B7');
        return i > 0 ? place.Substring(0, i) : place;
    }

    void SpawnMonsterCell(AdventureLogCatalog.MonsterEntry e, bool chapterUnlocked, Vector2 pos, float cellW, float cellH)
    {
        var go = Object.Instantiate(_cellTemplate, _content, false);
        go.SetActive(true);
        go.name = "Cell_" + e.Id;
        PlaceCell(go, pos, cellW, cellH);

        bool isBoss = e.Kind == "首领";
        bool seen = chapterUnlocked && AdventureCodex.IsSeenMonster(e.Id);
        bool viewed = AdventureCodex.IsViewedMonster(e.Id);
        ApplyMonsterFrame(go.transform, isBoss);
        ApplyPortrait(go.transform, AdventureCodex.LoadMonsterSprite(e), seen && chapterUnlocked);
        ApplyName(go.transform, (!chapterUnlocked || !seen) ? "？？？" : e.Name);
        ApplyBossTag(go.transform, isBoss && chapterUnlocked);
        ApplyRedDot(go.transform, seen && !viewed);

        WireClick(go, () =>
        {
            if (!chapterUnlocked)
            {
                UIManager.Instance?.ShowToast("该章节尚未解锁");
                return;
            }
            if (!seen)
            {
                // 【2026-11-11 主人拍板】没遇到的怪也点得开看预告：形象黑影，只给「在哪能遇到」+传闻，
                // 怪名/外号/介绍一律「未知」。
                // ⚠ 这里绝对不能调 MarkMonsterViewed —— 它内部会 seenMonsterIds.Add()，
                // 看过一眼就算「已遇到」，存档会脏。
                ShowMonsterCodex(e, isBoss, seen: false, defeated: false);
                return;
            }
            AdventureCodex.MarkMonsterViewed(e.Id);
            ApplyRedDot(go.transform, false);

            // 2026-09-18 用户拍板：图鉴首次记录发钻石（普通 10 / 首领 30），带文字提示
            // 【2026-10-20 主人拍板】钻石停发停提示，整段注释保留
            // if (AdventureCodex.TryClaimCodexReward(e.Id, isBoss, out int dia) && dia > 0)
            // {
            //     string tag = isBoss ? "（首领）" : "";
            //     UIManager.Instance?.ShowToast($"图鉴首次记录：{e.Name}{tag}　钻石 +{dia}");
            // }
            AdventureCodex.TryClaimCodexReward(e.Id, isBoss, out _);   // 只记领取标记，不再发钻

            ShowMonsterCodex(e, isBoss, seen: true, defeated: AdventureCodex.IsDefeatedMonster(e.Id));
        });
        _spawned.Add(go);
    }

    void SpawnMercCell(AdventureLogCatalog.MercEntry e, Vector2 pos, float cellW, float cellH)
    {
        var go = Object.Instantiate(_cellTemplate, _content, false);
        go.SetActive(true);
        go.name = "Cell_" + e.Id;
        PlaceCell(go, pos, cellW, cellH);

        var rarity = AdventureCodex.GetMercRarity(e);
        bool revealed = AdventureCodex.IsMercRevealed(e);
        bool legendary = rarity == MercRosterDefs.MercRarity.Legendary;

        if (legendary)
        {
            ApplyMonsterFrame(go.transform, true);
            var bossFr = FindChildByNames(go.transform, "boss边框");
            var img = bossFr?.GetComponent<Image>();
            if (img != null) img.color = MercRarityColor(rarity);
        }
        else
        {
            ApplyMonsterFrame(go.transform, false);
            ApplyMercFrameTint(go.transform, rarity);
        }
        ApplyPortrait(go.transform, AdventureCodex.LoadMercHead(e), revealed);
        // 【2026-10-11 主人拍板「佣兵名字要统一」】图鉴格子只写**真名**（塔克），不再「有昵称就用昵称」
        // （旧写法：图鉴写「小红」、头顶名签写「塔克」，两处对不上）。真名缺失才退回昵称，并报出来让主人看见。
        string display = e.Name;
        if (string.IsNullOrEmpty(display))
        {
            display = e.Nickname;
            if (string.IsNullOrEmpty(display)) display = e.Id;
            else Debug.LogError($"[Codex] 佣兵 {e.Id} 在花名册里没有真名 Name，图鉴退回昵称「{display}」 —— 去 merc_roster.csv 补真名");
        }
        ApplyName(go.transform, revealed ? display : "？？？", revealed ? (MercRosterDefs.MercRarity?)rarity : null);
        ApplyBossTag(go.transform, legendary && revealed);
        var bossLabel = FindDeep(go.transform, "boss")?.GetComponentInChildren<Text>(true);
        if (bossLabel != null && legendary)
            bossLabel.text = "传奇";
        ApplyRedDot(go.transform, revealed && !AdventureCodex.IsViewedMerc(e.Id));

        WireClick(go, () =>
        {
            if (!revealed)
            {
                UIManager.Instance?.ShowToast("尚未结识该角色");
                return;
            }
            AdventureCodex.MarkMercViewed(e.Id);
            ApplyRedDot(go.transform, false);
            // 【2026-11-07 主人拍板】头部=真名；大字位置=职业（弹窗里比原名字放大两号）；
            // 副行=地点名（去掉「·教学关」等后缀）。与怪物详情共用 CodexPlaceName 单一出口。
            // 【2026-11-11 主人拍板】职业前加「职业」两字 —— 光写「剑盾卫士」会被当成佣兵名字。
            if (string.IsNullOrEmpty(e.Role))
                Debug.LogError($"[Codex] 佣兵 {e.Id} 缺 Role（职业），图鉴大字会空 —— 去 AdventureLogCatalog 补");
            string roleLine = string.IsNullOrEmpty(e.Role) ? "" : "职业：" + e.Role;
            // 佣兵弹窗显示头像；点头像可放大看全身立绘（2026-10-20 用户拍板）
            // 【2026-11-01 主人拍板「点头像出现立绘的功能先注释掉」】不再传立绘大图，头像不可点；
            // 想恢复时把下面注释的三行换回去即可（CodexInfoPopupUI 内部放大层逻辑保留未动）。
            // CodexInfoPopupUI.Show(e.Role, CodexPlaceName(e.Place), e.Desc, e.Lore,
            //     AdventureCodex.LoadMercHead(e), AdventureCodex.LoadMercStand(e), codexKind: true,
            //     topTitleOverride: display, nameColor: RarityPalette.Get(rarity));
            // 【2026-11-07 主人拍板】头部名字按稀有度颜色（RarityPalette 全局唯一出口）。
            CodexInfoPopupUI.Show(roleLine, CodexPlaceName(e.Place), e.Desc, e.Lore,
                AdventureCodex.LoadMercHead(e), zoomSprite: null, codexKind: true,
                topTitleOverride: display, nameColor: RarityPalette.Get(rarity));
        });
        // 【2026-12-30 主人「隐藏职业 只显示名字 没有获得时显示？？？」】卡下职业名行隐藏，只留卡内名字（已结识=真名，未结识=？？？）。
        // SpawnRoleLabel(go.transform, e);
        _spawned.Add(go);
    }

    /// <summary>
    /// 【2026-12-06】佣兵格子下方一行职业名：挂在格子节点下、真名 name 之下。
    /// 与详情弹窗的「职业：xxx」同源（e.Role），缺职业 LogError 不兜底。
    /// 只建纯文字，不铺底、不加框（铁律 31 状态角标口径同款）。
    /// </summary>
    void SpawnRoleLabel(Transform cell, AdventureLogCatalog.MercEntry e)
    {
        if (string.IsNullOrEmpty(e.Role))
        {
            Debug.LogError($"[Codex] 佣兵 {e.Id} 缺 Role（职业），卡下职业名会空 —— 去 AdventureLogCatalog 补");
            return;
        }
        var go = new GameObject("RoleLabel", typeof(RectTransform));
        go.transform.SetParent(cell, false);
        var rt = go.GetComponent<RectTransform>();
        var baseRt = FindDeep(cell, "name") as RectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        // 贴在真名 name 正下方：name 中心 y=-69.7、半高 15，再留间距与半行高。
        float nameY = baseRt != null ? baseRt.anchoredPosition.y : -69.7f;
        float nameHalfH = baseRt != null ? baseRt.rect.height * 0.5f : 15f;
        rt.anchoredPosition = new Vector2(0f, nameY - nameHalfH - RoleGapFromName - RoleLabelH * 0.5f);
        rt.sizeDelta = new Vector2(100f, RoleLabelH);
        var t = go.AddComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = RoleLabelFontSize;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = new Color(0.16f, 0.28f, 0.58f, 1f); // 截图「群体控制」那种深蓝粗体
        t.text = e.Role;
        t.raycastTarget = false; // 不挡格子点击
    }

    void PlaceCell(GameObject go, Vector2 pos, float cellW, float cellH)
    {
        var rt = go.GetComponent<RectTransform>();
        if (rt == null) return;
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        if (rt.sizeDelta.x < 1f || rt.sizeDelta.y < 1f)
            rt.sizeDelta = new Vector2(cellW, cellH);
        rt.anchoredPosition = pos;
    }

    void ApplyMonsterFrame(Transform cell, bool boss)
    {
        var normal = FindChildByNames(cell, "普通边框");
        var bossFr = FindChildByNames(cell, "boss边框");
        if (normal != null) normal.gameObject.SetActive(!boss);
        if (bossFr != null) bossFr.gameObject.SetActive(boss);
        // 复原染色
        var img = (boss ? bossFr : normal)?.GetComponent<Image>();
        if (img != null) img.color = Color.white;
    }

    void ApplyMercFrameTint(Transform cell, MercRosterDefs.MercRarity rarity)
    {
        var normal = FindChildByNames(cell, "普通边框");
        var bossFr = FindChildByNames(cell, "boss边框");
        if (bossFr != null) bossFr.gameObject.SetActive(false);
        if (normal != null)
        {
            normal.gameObject.SetActive(true);
            var img = normal.GetComponent<Image>();
            if (img != null) img.color = MercRarityColor(rarity);
        }
    }

    static Color MercRarityColor(MercRosterDefs.MercRarity rarity) => RarityPalette.Get(rarity);

    /// <summary>
    /// 怪物图鉴详情弹窗（2026-11-11 抽成方法，三态共用）。
    /// seen=false —— 还没遇到：形象黑影剪影，只给「在哪能遇到」+传闻，怪名/外号/介绍一律「未知」。
    /// seen=true, defeated=false —— 遇到过没打赢：怪名+外号，正文=传闻，小字提示击败后解锁完整介绍。
    /// defeated=true —— 打赢过：正文=介绍，小字=传闻。
    /// </summary>
    void ShowMonsterCodex(AdventureLogCatalog.MonsterEntry e, bool isBoss, bool seen, bool defeated)
    {
        string body, tip, nickLine, topTitle;
        bool silhouette = false;
        if (!seen)
        {
            topTitle = "未知";
            nickLine = "未知";
            body = e.Lore;      // 传闻当正文
            tip = "未知";
            silhouette = true;  // 形象给黑影
        }
        else
        {
            topTitle = e.Name;
            // 外号是独立字段（v3 定稿 96 个）；外号就是本号的那两条不重复显示。
            nickLine = (!string.IsNullOrEmpty(e.Nickname) && e.Nickname != e.Name)
                ? "江湖人称「" + e.Nickname + "」"
                : "";
            body = defeated ? e.Desc : e.Lore;
            tip = defeated
                ? e.Lore
                : "（已遭遇：击败后解锁完整介绍）";
        }
        // 【2026-11-07 主人拍板】头部（原「怪物图鉴」）以后固定放怪物名字；大字位置改放出现地点；
        // 种类（普通/精英/首领）与「·XX关」一律不写。
        // 2026-11-07 图鉴怪物详情：头部怪名普通红/首领紫；大字地点名前加「出现：」前缀
        // 【2026-11-11】副行改放图鉴外号；未遇到的怪副行/头部/小字一律「未知」。
        CodexInfoPopupUI.Show(nickLine, "出现：" + CodexPlaceName(e.Place), body, tip,
            AdventureCodex.LoadMonsterSprite(e), zoomSprite: null, codexKind: false,
            topTitleOverride: topTitle,
            nameColor: seen ? (isBoss ? BossMonsterNameColor : NormalMonsterNameColor) : (Color?)null,
            silhouette: silhouette);
    }

    void ApplyPortrait(Transform cell, Sprite sp, bool lit)
    {
        var icon = FindDeep(cell, "icon")?.GetComponent<Image>();
        if (icon == null) return;
        icon.sprite = sp;
        icon.enabled = sp != null;
        icon.preserveAspect = true;
        icon.color = lit ? Color.white : new Color(0f, 0f, 0f, 0.92f);
    }

    void ApplyName(Transform cell, string text, MercRosterDefs.MercRarity? mercRarity = null)
    {
        var name = FindDeep(cell, "name")?.GetComponent<Text>();
        if (name == null) return;
        name.text = text ?? "";
        // 已结识：名字按稀有度着色；剪影「？？？」保持白，避免透稀有度
        name.color = mercRarity.HasValue ? MercRarityColor(mercRarity.Value) : Color.white;
    }

    void ApplyBossTag(Transform cell, bool on)
    {
        var boss = FindDeep(cell, "boss");
        if (boss != null) boss.gameObject.SetActive(on);
    }

    void ApplyRedDot(Transform cell, bool on)
    {
        var red = FindDeep(cell, "RedDot");
        if (red == null)
        {
            // 在 iconbg 右上角挂一个
            var iconbg = FindDeep(cell, "iconbg");
            if (iconbg == null || !on) return;
            var go = new GameObject("RedDot", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(iconbg, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            // 2026-11-09 主人「所有红点视觉上要统一」：尺寸统一走 RedDot.DefaultSize，贴角偏移保持本页原值
            rt.anchoredPosition = new Vector2(-8f, -10f);
            rt.sizeDelta = new Vector2(RedDot.DefaultSize, RedDot.DefaultSize);
            var img = go.GetComponent<Image>();
            img.sprite = RedDot.Sprite;
            img.color = Color.white;
            red = go.transform;
        }
        red.gameObject.SetActive(on);
    }

    void WireClick(GameObject go, UnityEngine.Events.UnityAction action)
    {
        var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
    }

    void OpenDetail(bool merc, string id, string title, string meta, string place,
        string desc, string lore, bool bossOrLegend, Sprite portrait)
    {
        _selectedId = id;
        _selectedIsMerc = merc;
        _selectedBossOrLegend = bossOrLegend;

        if (_detailRoot != null) _detailRoot.SetActive(true);
        if (_detailTitle != null) _detailTitle.text = title ?? "";
        if (_detailDesc != null) _detailDesc.text = desc ?? "";
        if (_detailObj != null) _detailObj.text = string.IsNullOrEmpty(meta) ? place : meta + "  ·  " + place;
        if (_detailProg != null) _detailProg.text = lore ?? "";
        if (_detailMaskImg != null && portrait != null)
        {
            _detailMaskImg.sprite = portrait;
            _detailMaskImg.preserveAspect = true;
            _detailMaskImg.color = Color.white;
        }

        // 资源奖走日志里程等级；图鉴详情只展示文案
        if (_claimBtn != null)
            _claimBtn.gameObject.SetActive(false);
    }

    void HideDetail()
    {
        _selectedId = null;
        if (_detailRoot != null) _detailRoot.SetActive(false);
        if (_claimBtn != null) _claimBtn.gameObject.SetActive(false);
    }

    void OnClaimReward()
    {
        // 兼容旧按钮：改领日志里程
        int lv = AdventureLogMileage.FirstClaimableLevel();
        if (lv <= 0)
        {
            UIManager.Instance?.ShowToast("暂无可领里程等级");
            return;
        }
        if (!AdventureLogMileage.ClaimLevel(lv))
        {
            UIManager.Instance?.ShowToast("领取失败");
            return;
        }
        // 2026-12-29：冒险日志内领取一律只弹 toast（ClaimLevel 已合并成一条「获得 …」toast）
        // ClaimAch 文案保持预制体，不改「已领取」
        if (_claimBtn != null) _claimBtn.interactable = false;
    }

    void ClearSpawned()
    {
        for (int i = 0; i < _spawned.Count; i++)
            if (_spawned[i] != null) Object.Destroy(_spawned[i]);
        _spawned.Clear();
    }

    static Transform CreateTinyBtn(Transform parent, string name, string label, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = TinyBtnSize; // 2026-10-23 主人拍板：40×32 → 56×44
        go.GetComponent<Image>().color = new Color(0.4f, 0.28f, 0.18f, 0.95f);
        var tGo = new GameObject("T", typeof(RectTransform));
        tGo.transform.SetParent(go.transform, false);
        var tr = (RectTransform)tGo.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        var tx = tGo.AddComponent<Text>();
        tx.font = GameFonts.GetChinese();
        tx.fontSize = TinyBtnFontSize; // 2026-10-23 主人拍板：20 → 28
        tx.alignment = TextAnchor.MiddleCenter;
        tx.color = Color.white;
        tx.text = label;
        return go.transform;
    }

    static Transform FindChildByNames(Transform root, params string[] names)
    {
        if (root == null) return null;
        for (int i = 0; i < names.Length; i++)
        {
            var t = FindDeep(root, names[i]);
            if (t != null) return t;
        }
        return null;
    }

    static Transform FindDeep(Transform root, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(root, name);
    }
}
