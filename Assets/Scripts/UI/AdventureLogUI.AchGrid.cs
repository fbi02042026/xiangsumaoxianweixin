using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-29 主人拍板】冒险日志「成就」页签新视图：分类标签栏 + 成就卡片列表（替换旧纯文字行）。
/// 参考短视频第二款成就页：目标清晰（名称/达成条件/当前值÷目标值/奖励）、分类明确（各分类 x/y）、
/// 状态直观（可领取置顶带右侧「领取」按钮、进行中带分类色进度条、已领取变灰沉底）。
///
/// <para>数据真源 = <see cref="AdventureLogCatalog.Achievements"/> + <see cref="AdventureLogAchievements"/>，
/// 与旧行列表同一套数据（A001–A015），只是换了渲染方式，不动存档、不动达成/领取逻辑。</para>
///
/// <para>资源口径（2026-12-29 主人定）：不画徽章、不用新图，图标位 = 文字色块（取分类首字），
/// 卡片底图/文字色全部运行时设置，**不改预制体文件**；分类色只落标签文字与进度条填充（灰调淡彩），
/// 卡片本身保持中性纸色，避免与日志页整体羊皮纸风打架。</para>
/// </summary>
public partial class AdventureLogUI
{
    // ===== 几何 =====
    // 【2026-12-29 自检修正】日志列表实际可用宽约 428（Content≈439.8 − 左右内边距 6×2），
    // 不能按 720 全屏写死。左右元素（奖励/领取按钮）走右锚点，名称/条件走拉伸锚点，
    // 宽度自适应；进度条等固定尺寸按 428 收窄后摆放。
    const float AchCardH = 100f;
    const float AchCardGap = 10f;
    const float AchTagBarH = 64f;
    const float AchTagH = 44f;
    const float AchTagGap = 6f;
    const float AchBarW = 176f;

    // 分类色：用于标签文字与进度条填充。
    // 【2026-12-29 主人拍板「不同类型底条颜色不要做出区分，怎么感觉都差不多」】
    // 灰调淡彩太接近分不出来 → 拉开为明显纯色：击杀=红、副本=蓝、收集=绿、其他=灰，一眼分清。
    static readonly Dictionary<string, Color> AchCategoryColors = new Dictionary<string, Color>
    {
        { "击杀", new Color32(0xD0, 0x4A, 0x3A, 255) },     // 红
        { "副本", new Color32(0x3A, 0x6E, 0xC8, 255) },     // 蓝
        { "收集", new Color32(0x3E, 0x9A, 0x4A, 255) },     // 绿
        { "其他", new Color32(0x8A, 0x8A, 0x92, 255) },    // 灰
    };

    // 标签固定顺序（「全部」打头，其后按 4 类顺序）。
    static readonly string[] AchCategoryOrder = { "全部", "击杀", "副本", "收集", "其他" };

    static readonly Color AchCardBg = new Color(0.96f, 0.92f, 0.82f, 1f);      // 羊皮纸浅米
    static readonly Color AchCardEdge = new Color(0.55f, 0.42f, 0.25f, 1f);
    // 已领取灰阶（2026-12-29 主人拍板「完成并领取的变灰」）：整卡去色压灰
    static readonly Color AchCardClaimedBg = new Color(0.82f, 0.80f, 0.76f, 1f);
    static readonly Color AchCardClaimedEdge = new Color(0.55f, 0.55f, 0.55f, 1f);
    static readonly Color AchCardClaimedText = new Color(0.42f, 0.42f, 0.42f, 1f);
    static readonly Color AchNameColor = new Color(0.20f, 0.13f, 0.06f, 1f);
    static readonly Color AchDescColor = new Color(0.35f, 0.26f, 0.15f, 1f);
    static readonly Color AchRewardColor = new Color(0.45f, 0.32f, 0.12f, 1f);
    static readonly Color AchBarTrack = new Color(0.80f, 0.74f, 0.62f, 1f);
    static readonly Color AchBadgeBg = new Color(0.95f, 0.72f, 0.20f, 1f);
    static readonly Color AchBadgeText = new Color(0.28f, 0.16f, 0.04f, 1f);

    GameObject _achTagBar;
    GameObject _achCardHost;
    string _achFilter = "全部";
    readonly List<GameObject> _achTagBtns = new List<GameObject>();
    readonly List<GameObject> _achRows = new List<GameObject>();

    // ===== 成就页专属版面（2026-12-29 二轮反馈：去掉「当前目标」框 + 5 个分类标签上移）=====
    // 「当前目标」框挂在 Paper/ActiveCard/Art（di 木牌 + Objective + Progress），成就页整块隐藏；
    // Scroll 列表区顶部抬到顶部插图裁剪框（Paper/ActiveCard/mask）下沿再留 8px，
    // 并去掉 Content 顶部给首行章节头预留的 56px，让分类标签栏贴到插图下方。
    const float AchScrollTopGap = 8f;
    const int AchListTopPad = 8;
    // 量不到尺寸（首帧 rect 未就绪）时的兜底：720×1280 设计高度下贴插图下沿的实测锚点。
    const float AchScrollTopAnchorFallback = 0.61f;

    RectTransform _achScrollRt;
    float _achScrollAnchorMaxY = -1f;
    int _achListPadTop = -1;

    /// <summary>
    /// 成就页版面切换（幂等，切页时反复调用）：on=true 隐藏当前目标框并上移列表区，
    /// on=false 还原成预制体原版面（当前目标框显示、Scroll 回原锚点、Content 顶 padding 回 56）。
    /// </summary>
    void ApplyAchievementChrome(bool on)
    {
        if (_paper == null) return;

        var art = _paper.transform.Find("ActiveCard/Art");
        if (art != null) art.gameObject.SetActive(!on);

        if (_achScrollRt == null)
            _achScrollRt = _paper.transform.Find("Scroll") as RectTransform;
        if (_achScrollRt != null)
        {
            if (_achScrollAnchorMaxY < 0f) _achScrollAnchorMaxY = _achScrollRt.anchorMax.y;
            var aMax = _achScrollRt.anchorMax;
            aMax.y = on ? CalcAchScrollTopAnchor() : _achScrollAnchorMaxY;
            _achScrollRt.anchorMax = aMax;
        }

        if (_listContent != null)
        {
            var vlg = _listContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                if (_achListPadTop < 0) _achListPadTop = vlg.padding.top;
                var pad = vlg.padding;
                pad.top = on ? AchListTopPad : _achListPadTop;
                vlg.padding = pad;
            }
        }
    }

    /// <summary>
    /// 反解成就页 Scroll 的 anchorMax.y：让 Scroll 顶边落在顶部插图裁剪框底边下 8px
    /// （换任何屏高都刚好贴在插图下方，不压插图也不留大缝）。公式：顶 = H*anchorMax.y + pos.y + (1-pivot)*size.y。
    /// </summary>
    float CalcAchScrollTopAnchor()
    {
        if (_paper == null || _achScrollRt == null) return AchScrollTopAnchorFallback;
        var paperRt = (RectTransform)_paper.transform;
        var maskRt = _paper.transform.Find("ActiveCard/mask") as RectTransform;
        float h = paperRt.rect.height;
        if (maskRt == null || h < 10f) return AchScrollTopAnchorFallback;

        Vector3 maskBottomWorld = maskRt.TransformPoint(new Vector3(0f, maskRt.rect.yMin, 0f));
        float maskBottom = paperRt.InverseTransformPoint(maskBottomWorld).y - paperRt.rect.yMin; // 距 Paper 底边
        float top = maskBottom - AchScrollTopGap;
        float p = _achScrollRt.pivot.y;
        float aMaxY = (top - _achScrollRt.anchoredPosition.y - (1f - p) * _achScrollRt.sizeDelta.y) / h;
        return Mathf.Clamp(aMaxY, 0.1f, 0.95f);
    }

    /// <summary>
    /// 成就页签专用渲染：分类标签栏 + 卡片列表。由 RefreshBody 在成就页调用，
    /// 替代旧 RebuildRows 的纯文字行（旧行模板保留给主线/支线/怪物/佣兵/世界页）。
    /// </summary>
    void RenderAchievementGrid(string objectiveLine)
    {
        EnsureAchTagBar();
        EnsureAchCardHost();
        // 【2026-12-29 自检修正】切走再切回成就页时，标签栏/卡片宿主之前被 HideAchievementGrid 关掉了，
        // 这里必须重新激活，否则标签栏只在第一次进页时出现。
        if (_achTagBar != null) _achTagBar.SetActive(true);
        if (_achCardHost != null) _achCardHost.SetActive(true);
        RefreshAchTagBar();
        RefreshAchCards(objectiveLine);
    }

    /// <summary>切走成就页时把卡片列表与标签栏藏掉，别压住别的页签。</summary>
    void HideAchievementGrid()
    {
        if (_achCardHost != null) _achCardHost.SetActive(false);
        if (_achTagBar != null) _achTagBar.SetActive(false);
    }

    void EnsureAchTagBar()
    {
        if (_achTagBar != null) return;
        if (_listContent == null) return;

        _achTagBar = new GameObject("AchTagBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        _achTagBar.transform.SetParent(_listContent, false);
        var rt = (RectTransform)_achTagBar.transform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(0f, AchTagBarH);
        // 【2026-12-29 自检修正】标签宽改用 HorizontalLayoutGroup 按实际列表宽均分，
        // 不再按 660 写死坐标（真实列表宽 ≈428，写死会整排溢出被 Viewport 裁掉）。
        var hlg = _achTagBar.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = AchTagGap;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = false;
        var le = _achTagBar.AddComponent<LayoutElement>();
        le.minHeight = AchTagBarH;
        le.preferredHeight = AchTagBarH;
        le.flexibleWidth = 1f;
    }

    void EnsureAchCardHost()
    {
        if (_achCardHost != null) return;
        if (_listContent == null) return;

        _achCardHost = new GameObject("AchCardHost", typeof(RectTransform), typeof(VerticalLayoutGroup));
        _achCardHost.transform.SetParent(_listContent, false);
        var vlg = _achCardHost.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = AchCardGap;
        vlg.padding = new RectOffset(0, 0, 0, 8);
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        // 【2026-12-29 自检修正】childControlHeight 必须为 true，否则卡片 LayoutElement.preferredHeight
        // 被忽略、高度按默认矩形算（可能 0/100）。高度由宿主 VLG 按卡片 preferredHeight 驱动，
        // 宿主自身 preferredHeight 再由父 Content 的 VLG 读取，无需 ContentSizeFitter。
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
    }

    /// <summary>
    /// 重排分类标签栏：固定「全部 / 击杀 / 副本 / 收集 / 其他」顺序（2026-12-29 主人拍板收口 4 类）。
    /// 每个标签 = 色块底 + 「分类名」+「x/y」。点标签切换 _achFilter 并刷新卡片。
    /// </summary>
    void RefreshAchTagBar()
    {
        if (_achTagBar == null) return;

        int total = AdventureLogCatalog.Achievements.Length;
        int doneTotal = CountAchDone(AdventureLogCatalog.Achievements);

        var slots = new List<string>(AchCategoryOrder);

        // 清空旧标签子节点（先 SetActive(false) 再 Destroy：Destroy 是帧末延迟销毁，
        // 不先关掉会在本帧布局里和新建标签叠在一起）
        for (int i = _achTagBar.transform.childCount - 1; i >= 0; i--)
        {
            var old = _achTagBar.transform.GetChild(i).gameObject;
            old.SetActive(false);
            Destroy(old);
        }
        _achTagBtns.Clear();

        for (int i = 0; i < slots.Count; i++)
        {
            string cat = slots[i];
            var btn = MakeAchTag(cat);
            btn.transform.SetParent(_achTagBar.transform, false);

            int done, all;
            if (cat == "全部") { done = doneTotal; all = total; }
            else { CountByCategory(cat, out done, out all); }
            var txt = btn.GetComponentInChildren<Text>(true);
            txt.text = cat + "\n" + done + "/" + all;

            TintAchTag(btn, cat);

            string catCopy = cat;
            btn.GetComponent<Button>().onClick.RemoveAllListeners();
            btn.GetComponent<Button>().onClick.AddListener(() =>
            {
                // 【2026-12-29 自检修正】无选中态，点标签只需切换过滤并重排卡片，
                // 不必重建标签栏（旧写法会在按钮自己的点击回调里 Destroy 自己）。
                _achFilter = catCopy;
                RefreshAchCards(null);
            });
            _achTagBtns.Add(btn);
        }
    }

    GameObject MakeAchTag(string cat)
    {
        var go = new GameObject("Tag_" + cat, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        var img = go.GetComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        // 宽由 HorizontalLayoutGroup 均分（flexibleWidth），高固定 44 居中
        var le = go.GetComponent<LayoutElement>();
        le.minWidth = 0f;
        le.flexibleWidth = 1f;
        le.minHeight = AchTagH;
        le.preferredHeight = AchTagH;
        le.flexibleHeight = 0f;

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        txtGo.transform.SetParent(go.transform, false);
        var trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(4f, 2f);
        trt.offsetMax = new Vector2(-4f, -2f);
        var txt = txtGo.GetComponent<Text>();
        txt.font = GameFonts.GetChinese();
        txt.alignment = TextAnchor.MiddleCenter;
        txt.fontSize = 18;
        txt.lineSpacing = 1.0f;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return go;
    }

    void TintAchTag(GameObject btn, string cat)
    {
        // 【2026-12-29 主人拍板「不用选中状态」】标签平排统一深棕底 + 分类色字（一眼区分是哪类），
        // 点标签只过滤列表，不再做高亮切换。
        var img = btn.GetComponent<Image>();
        var txt = btn.GetComponentInChildren<Text>(true);

        Color catColor;
        if (cat == "全部") catColor = new Color32(0xE8, 0xC0, 0x60, 0xFF); // 全部 = 金
        else if (!AchCategoryColors.TryGetValue(cat, out catColor)) catColor = new Color32(0xA0, 0xA0, 0xA0, 0xFF);

        img.color = new Color32(0x3A, 0x2E, 0x1E, 0xFF);   // 深棕底（统一）
        txt.color = Color.Lerp(catColor, Color.white, 0.35f); // 分类色调亮一档
    }

    /// <summary>重排卡片列表：按 _achFilter 过滤 → 三档排序（可领顶、进行中、已领取沉底）→ 逐卡填充。</summary>
    void RefreshAchCards(string objectiveLine)
    {
        if (_achCardHost == null) return;
        _achCardHost.SetActive(true);

        var list = AdventureLogCatalog.Achievements;
        var claimedRows = new List<AdventureLogCatalog.AchEntry>();
        var claimableRows = new List<AdventureLogCatalog.AchEntry>();
        var doingRows = new List<AdventureLogCatalog.AchEntry>();

        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            if (_achFilter != "全部" && e.Category != _achFilter) continue;

            bool done = AdventureLogAchievements.IsCompleted(e.Id) || AdventureLogCatalog.AchUnlocked(e);
            bool claimed = AdventureLogAchievements.IsClaimed(e.Id);
            bool canClaim = AdventureLogAchievements.CanClaim(e.Id);

            if (claimed) claimedRows.Add(e);
            else if (canClaim) claimableRows.Add(e);
            else doingRows.Add(e);
        }

        // 旧行列表在成就页要藏掉（主线/支线等页签仍用）。_spawnedRows 是通用池，
        // 成就页改走卡片后这里直接把它整批隐掉，避免两套列表叠在一起。
        for (int i = 0; i < _spawnedRows.Count; i++)
            if (_spawnedRows[i] != null && _spawnedRows[i].activeSelf)
                _spawnedRows[i].SetActive(false);

        // 清旧卡片（先隐藏再 Destroy，避免本帧布局把新旧卡片一起算进去）
        for (int i = _achCardHost.transform.childCount - 1; i >= 0; i--)
        {
            var old = _achCardHost.transform.GetChild(i).gameObject;
            old.SetActive(false);
            Destroy(old);
        }
        _achRows.Clear();

        AppendAchCards(claimableRows);
        AppendAchCards(doingRows);
        AppendAchCards(claimedRows);
    }

    void AppendAchCards(List<AdventureLogCatalog.AchEntry> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            var card = MakeAchCard();
            FillAchCard(card, rows[i]);
            card.transform.SetParent(_achCardHost.transform, false);
            _achRows.Add(card);
        }
    }

    GameObject MakeAchCard()
    {
        // 卡片宽 = 列表内容宽（≈428，自适应），高 96；内部按 428 宽排版：
        //   [图标 10..62] [名称/条件 72..(右-122)] [奖励 右上宽110]
        //   [进度条 72..248] [进度数字 254..318] [领取按钮 右下 72×34，距右 10]
        var go = new GameObject("AchCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var le = go.GetComponent<LayoutElement>();
        le.minHeight = AchCardH;
        le.preferredHeight = AchCardH;
        le.flexibleWidth = 1f;
        le.flexibleHeight = 0f;

        var bg = go.GetComponent<Image>();
        bg.color = AchCardBg;
        bg.raycastTarget = true;

        // 【2026-12-29 主人拍板「把图标也先去掉」】左侧色块图标位整个取消，
        // 名称/条件/进度条从卡片左边沿直接开始排（原 Ico 占 10..62，现左锚 12）。

        // 名称（拉伸锚点，右侧预留 122 给奖励区，避免长名压到奖励）
        var nameGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
        nameGo.transform.SetParent(go.transform, false);
        var nrt = (RectTransform)nameGo.transform;
        nrt.anchorMin = new Vector2(0f, 1f);
        nrt.anchorMax = new Vector2(1f, 1f);
        nrt.pivot = new Vector2(0f, 1f);
        nrt.anchoredPosition = new Vector2(12f, -8f);
        nrt.sizeDelta = new Vector2(-194f, 28f);
        var ntxt = nameGo.GetComponent<Text>();
        ntxt.font = GameFonts.GetChinese();
        ntxt.alignment = TextAnchor.MiddleLeft;
        ntxt.fontSize = 22;
        ntxt.color = AchNameColor;
        ntxt.fontStyle = FontStyle.Bold;

        // 条件描述（达成条件 e.Unlock，不是风味文案 e.Desc）
        // 宽与名称一致（右留 122 给奖励区），长条件走 BestFit 缩到单行，不折行压到进度条/奖励
        var descGo = new GameObject("Desc", typeof(RectTransform), typeof(Text));
        descGo.transform.SetParent(go.transform, false);
        var drt = (RectTransform)descGo.transform;
        drt.anchorMin = new Vector2(0f, 1f);
        drt.anchorMax = new Vector2(1f, 1f);
        drt.pivot = new Vector2(0f, 1f);
        drt.anchoredPosition = new Vector2(12f, -38f);
        drt.sizeDelta = new Vector2(-194f, 24f);
        var dtxt = descGo.GetComponent<Text>();
        dtxt.font = GameFonts.GetChinese();
        dtxt.alignment = TextAnchor.MiddleLeft;
        dtxt.fontSize = 18;
        dtxt.color = AchDescColor;
        dtxt.horizontalOverflow = HorizontalWrapMode.Wrap;
        dtxt.verticalOverflow = VerticalWrapMode.Overflow;
        dtxt.resizeTextForBestFit = true;
        dtxt.resizeTextMinSize = 13;
        dtxt.resizeTextMaxSize = 18;

        // 进度条（宽 176，按 428 列表宽收窄，避免与奖励/按钮重叠）
        var barGo = new GameObject("Bar", typeof(RectTransform), typeof(Image));
        barGo.transform.SetParent(go.transform, false);
        var brt = (RectTransform)barGo.transform;
        brt.anchorMin = new Vector2(0f, 0f);
        brt.anchorMax = new Vector2(0f, 0f);
        brt.pivot = new Vector2(0f, 0f);
        brt.anchoredPosition = new Vector2(12f, 16f);
        brt.sizeDelta = new Vector2(AchBarW, 10f);
        barGo.GetComponent<Image>().color = AchBarTrack;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(barGo.transform, false);
        var frt = (RectTransform)fillGo.transform;
        frt.anchorMin = new Vector2(0f, 0f);
        frt.anchorMax = new Vector2(0f, 1f);
        frt.pivot = new Vector2(0f, 0.5f);
        frt.anchoredPosition = Vector2.zero;
        frt.sizeDelta = new Vector2(0f, 10f);
        fillGo.GetComponent<Image>().color = AchBarTrack;   // 真实颜色由 FillAchCard 按分类写

        // 进度数字
        var progGo = new GameObject("Prog", typeof(RectTransform), typeof(Text));
        progGo.transform.SetParent(go.transform, false);
        var prt = (RectTransform)progGo.transform;
        prt.anchorMin = new Vector2(0f, 0f);
        prt.anchorMax = new Vector2(0f, 0f);
        prt.pivot = new Vector2(0f, 0f);
        prt.anchoredPosition = new Vector2(194f, 13f);
        prt.sizeDelta = new Vector2(64f, 22f);
        var ptxt = progGo.GetComponent<Text>();
        ptxt.font = GameFonts.GetChinese();
        ptxt.alignment = TextAnchor.MiddleLeft;
        ptxt.fontSize = 16;
        ptxt.color = AchDescColor;

        // 右侧奖励（右上角，宽 110 可折两行）
        var rwGo = new GameObject("Reward", typeof(RectTransform), typeof(Text));
        rwGo.transform.SetParent(go.transform, false);
        var rrt = (RectTransform)rwGo.transform;
        rrt.anchorMin = new Vector2(1f, 1f);
        rrt.anchorMax = new Vector2(1f, 1f);
        rrt.pivot = new Vector2(1f, 1f);
        rrt.anchoredPosition = new Vector2(-10f, -8f);
        rrt.sizeDelta = new Vector2(110f, 44f);
        var rtxt = rwGo.GetComponent<Text>();
        rtxt.font = GameFonts.GetChinese();
        rtxt.alignment = TextAnchor.UpperRight;
        rtxt.fontSize = 16;
        rtxt.color = AchRewardColor;
        rtxt.horizontalOverflow = HorizontalWrapMode.Wrap;
        rtxt.verticalOverflow = VerticalWrapMode.Overflow;
        // 加一行「里程点数+N」后长奖励（称号）会到三行：开 BestFit 自动缩字，避免溢出压到领取按钮
        rtxt.resizeTextForBestFit = true;
        rtxt.resizeTextMinSize = 10;
        rtxt.resizeTextMaxSize = 16;

        // 【2026-12-29 主人拍板「可领取是底条右侧的按钮」】参考图形式：卡片右下角一个「领取」小按钮，
        // 不再用角标文字。Image/Text 拆两个 GameObject（Graphic 同体冲突）。
        var btnGo = new GameObject("ClaimBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(go.transform, false);
        var brt2 = (RectTransform)btnGo.transform;
        brt2.anchorMin = new Vector2(1f, 0f);
        brt2.anchorMax = new Vector2(1f, 0f);
        brt2.pivot = new Vector2(1f, 0f);
        brt2.anchoredPosition = new Vector2(-10f, 10f);
        brt2.sizeDelta = new Vector2(72f, 34f);
        btnGo.GetComponent<Image>().color = AchBadgeBg;
        btnGo.GetComponent<Button>().transition = Selectable.Transition.None;

        var btnTxtGo = new GameObject("ClaimBtnTxt", typeof(RectTransform), typeof(Text));
        btnTxtGo.transform.SetParent(btnGo.transform, false);
        var bttd = (RectTransform)btnTxtGo.transform;
        bttd.anchorMin = Vector2.zero;
        bttd.anchorMax = Vector2.one;
        bttd.offsetMin = Vector2.zero;
        bttd.offsetMax = Vector2.zero;
        var btxt = btnTxtGo.GetComponent<Text>();
        btxt.font = GameFonts.GetChinese();
        btxt.alignment = TextAnchor.MiddleCenter;
        btxt.fontSize = 18;
        btxt.color = AchBadgeText;
        btxt.text = "领取";
        btnGo.SetActive(false);   // 默认隐藏，可领取时才显示

        return go;
    }

    void FillAchCard(GameObject card, AdventureLogCatalog.AchEntry e)
    {
        bool done = AdventureLogAchievements.IsCompleted(e.Id) || AdventureLogCatalog.AchUnlocked(e);
        bool claimed = AdventureLogAchievements.IsClaimed(e.Id);
        bool canClaim = AdventureLogAchievements.CanClaim(e.Id);

        // 【2026-12-29 主人拍板「完成并领取的变灰」】已领取 = 整卡去色压灰（不再金高亮）；
        // 进行中 = 羊皮纸米底 + 分类色图标/进度条（每种成就一个颜色）；可领取 = 中性米底突出角标。
        Color catColor;
        if (!AchCategoryColors.TryGetValue(e.Category, out catColor)) catColor = AchCardEdge;

        var bg = card.GetComponent<Image>();
        bg.color = claimed ? AchCardClaimedBg : AchCardBg;

        var nameTxt = card.transform.Find("Name").GetComponent<Text>();
        nameTxt.text = e.Name;
        nameTxt.color = claimed ? AchCardClaimedText : AchNameColor;

        // 【2026-12-29 自检修正】这里要显示的是「达成条件」e.Unlock（如「完成新手引导」），
        // 旧写法误用了 e.Desc（风味文案「你拿到了见习徽章…」），玩家看不出怎么达成。
        var descTxt = card.transform.Find("Desc").GetComponent<Text>();
        descTxt.text = e.Unlock;
        descTxt.color = claimed ? AchCardClaimedText : AchDescColor;

        // 进度条
        string prog = AdventureLogAchievements.FormatProgress(e.Id);
        // 【2026-12-29 自检修正】已领取统一显示「已领取」（FormatProgress 对已领取单次成就仍返回「已完成」）
        if (claimed) prog = "已领取";
        var progTxt = card.transform.Find("Prog").GetComponent<Text>();
        progTxt.text = prog;
        progTxt.color = claimed ? AchCardClaimedText : AchDescColor;
        float frac = ParseAchFraction(prog, done);
        var fill = card.transform.Find("Bar/Fill");
        var frt = (RectTransform)fill;
        frt.sizeDelta = new Vector2(AchBarW * Mathf.Clamp01(frac), 10f);
        fill.GetComponent<Image>().color = claimed ? AchCardClaimedEdge : catColor;

        // 奖励文案（优先发放表 Label，退回目录的奖励列 e.Reward）
        // 【2026-12-29 主人拍板「改成按成就」】卡片必须把里程点数写出来，否则玩家不知道成就会给里程点数。
        string rewardLabel = AdventureLogAchievements.GetReward(e.Id).Label;
        if (string.IsNullOrEmpty(rewardLabel) || rewardLabel == AdventureLogAchievements.NoRewardLabel)
            rewardLabel = "";
        if (string.IsNullOrEmpty(rewardLabel)) rewardLabel = e.Reward;
        if (rewardLabel == AdventureLogAchievements.NoRewardLabel) rewardLabel = "";
        int achMileage = AdventureLogAchievements.GetMileagePoints(e.Id);
        if (achMileage > 0)
        {
            string mileLine = "里程点数+" + achMileage;
            rewardLabel = string.IsNullOrEmpty(rewardLabel) ? mileLine : rewardLabel + "\n" + mileLine;
        }
        var rewardTxt = card.transform.Find("Reward").GetComponent<Text>();
        rewardTxt.text = rewardLabel;
        rewardTxt.color = claimed ? AchCardClaimedText : AchRewardColor;

        // 领取按钮：可领取才显示，点一下调 AdventureLogAchievements.Claim(id) 领取本卡
        var claimBtn = card.transform.Find("ClaimBtn");
        var btn = claimBtn.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        if (canClaim)
        {
            claimBtn.gameObject.SetActive(true);
            string idCopy = e.Id;
            btn.onClick.AddListener(() =>
            {
                if (AdventureLogAchievements.Claim(idCopy))
                {
                    // 领取成功后整页刷新（卡片状态变灰沉底）
                    RefreshBody();
                }
            });
        }
        else
        {
            claimBtn.gameObject.SetActive(false);
        }

        // 已领取再压一层透明，进一步弱化
        var cg = card.GetComponent<CanvasGroup>();
        if (cg == null) cg = card.AddComponent<CanvasGroup>();
        cg.alpha = claimed ? 0.85f : 1f;
    }

    // ===== 工具 =====

    int CountAchDone(AdventureLogCatalog.AchEntry[] list)
    {
        int n = 0;
        for (int i = 0; i < list.Length; i++)
            if (AdventureLogAchievements.IsCompleted(list[i].Id) || AdventureLogCatalog.AchUnlocked(list[i])) n++;
        return n;
    }

    void CountByCategory(string cat, out int done, out int all)
    {
        done = 0; all = 0;
        var list = AdventureLogCatalog.Achievements;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Category != cat) continue;
            all++;
            if (AdventureLogAchievements.IsCompleted(list[i].Id) || AdventureLogCatalog.AchUnlocked(list[i])) done++;
        }
    }

    /// <summary>把「73/100」「2/5」「已完成」「已领取」解析成 0~1 的条填充比例。</summary>
    static float ParseAchFraction(string prog, bool done)
    {
        if (done) return 1f;
        if (string.IsNullOrEmpty(prog)) return 0f;
        int slash = prog.IndexOf('/');
        if (slash <= 0 || slash >= prog.Length - 1) return 0f;
        int cur, target;
        if (!int.TryParse(prog.Substring(0, slash), out cur)) return 0f;
        if (!int.TryParse(prog.Substring(slash + 1), out target) || target <= 0) return 0f;
        return Mathf.Clamp01((float)cur / target);
    }
}
