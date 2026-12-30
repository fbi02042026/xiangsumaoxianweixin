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
/// <para>资源口径（2026-12-30 主人给参考图 + 新素材）：卡片底=冒险日志/底条（九宫格）、
/// 分类标签=冒险日志/选中 1（当前筛选）与 默认 1（其余）、进度条=进度条底 + 进度条1/2、
/// 条内按钮=Common/确定按钮；全部运行时换图，**不改预制体文件**。
/// 文字大小：名称 24 / 条件 18 / 进度 18 / 奖励 17 / 按钮 18 / 标签 22+16。
/// 【2026-12-30 13:20 主人反馈「字有点看不清 感觉挤在一起了」】卡片加高到 108、行距与上下间距拉开、
/// 条件/奖励/进度文字加深一档（原 17/16/14 号 + 灰褐字 + 默认 1.0 行距，名/条件/标签两行都贴在一起）。
/// 【2026-12-30 13:26 主人反馈】标签再加大拉高（64 高、22+16、行距 1.3）；三类进度条分色（战斗红/收集绿/生涯蓝）；
/// 填充条比底条小一圈 → 填充图固定 17 高居中（AchFillH）。
/// 【2026-12-30 13:35 主人澄清「我说的换色是横条不是进度条」】卡片横条（底条）按分类换色：
/// 战斗=底条_红 / 收集=底条_绿 / 生涯=底条_蓝（均由底条.png 色相偏移派生，九宫格沿用）；已领取压回中性底条 + 乘灰。
/// 【2026-12-30 13:37 主人三处微调】奖励文字下移（上边距 5→11）；领取按钮字 22→18；标签文字整块上移 6 居中。
/// 【2026-12-30 13:50 主人反馈】标签两行字快顶出边框 → 标签 64→76 高（栏 82→94）、行距 1.3→1.15，上下留约 8；
/// 条件（任务信息）改为在「名称墨迹底 ~ 进度条顶」带内上下居中（MiddleLeft），名称与信息拉开；卡片 108→118。</para>
/// </summary>
public partial class AdventureLogUI
{
    // ===== 几何 =====
    // 【2026-12-29 自检修正】日志列表实际可用宽约 428（Content≈439.8 − 左右内边距 6×2），
    // 不能按 720 全屏写死。左右元素（奖励/领取按钮）走右锚点，名称/条件走拉伸锚点，
    // 宽度自适应；进度条等固定尺寸按 428 收窄后摆放。
    // 【2026-12-30 参考图定版】卡片 428×108、卡片间距 4；标签 64 高、标签栏 82、标签间距 4；
    // 进度条 176×20。所有像素按参考图（卡片宽 325px ↔ 428 单位，×1.317）换算。
    // 【2026-12-30 13:50】标签 64→76（栏 82→94）：内区约 58 高、两行字块约 42 高 → 上下各留约 8（原 64 时满内区贴框）；
    // 卡片 108→118：条件区（名墨迹底 31 ~ 进度条顶 88）57 高，两行字块 34 → 居中后上下各约 12。
    const float AchCardH = 118f;
    const float AchCardGap = 4f;
    const float AchTagBarH = 94f;
    const float AchTagH = 76f;
    const float AchTagGap = 4f;
    const float AchBarW = 176f;
    const float AchBarH = 20f;
    // 【2026-12-30 13:26 主人报「进度条1 比进度条底大一点」】填充图按自身可见高度（约 19–21/25）画比底条
    // （可见 26/37）发大；居中缩到 17 高后，红(21/25×17≈14.3) / 蓝(19/25×17≈12.9) 与底条可见高（26/37×20≈14）齐平。
    const float AchFillH = 17f;

    // ===== 素材路径（Resources/ 下；九宫格已在各 .meta 的 spriteBorder 里做好）=====
    const string AchSprCard = "UI/Art/冒险日志/底条";        // 九宫格 L88 B39 R63 T43（中性底 / 已领取灰底）
    // 【2026-12-30 13:35 主人澄清「我说的换色是横条不是进度条」】卡片横条按分类换彩色底条（由底条.png 色相偏移派生，同九宫格）
    const string AchSprCardRed = "UI/Art/冒险日志/底条_红";   // 战斗
    const string AchSprCardGreen = "UI/Art/冒险日志/底条_绿"; // 收集
    const string AchSprCardBlue = "UI/Art/冒险日志/底条_蓝";  // 生涯
    const string AchSprTabOn = "UI/Art/冒险日志/选中 1";     // 九宫格 L52 B24 R53 T25
    const string AchSprTabOff = "UI/Art/冒险日志/默认 1";    // 九宫格 L52 B24 R53 T25
    const string AchSprBarTrack = "UI/Art/冒险日志/进度条底";
    const string AchSprBarRed = "UI/Art/冒险日志/进度条2";   // 红条：战斗
    const string AchSprBarBlue = "UI/Art/冒险日志/进度条1";  // 蓝条：生涯
    const string AchSprBarGreen = "UI/Art/冒险日志/进度条3"; // 绿条：收集（由进度条2 红→绿通道互换派生，同款描边/高光）
    const string AchSprOkBtn = "UI/Art/Common/确定按钮";     // 条内「领取」按钮底图（100×33）

    static readonly Dictionary<string, Sprite> AchSprCache = new Dictionary<string, Sprite>();

    /// <summary>加载成就页素材（带缓存）；取不到直接 LogError 报出缺失路径，不静默。</summary>
    static Sprite AchSprite(string resPath, string what)
    {
        Sprite sp;
        if (AchSprCache.TryGetValue(resPath, out sp) && sp != null) return sp;
        sp = Resources.Load<Sprite>(resPath);
        if (sp == null)
        {
            Debug.LogError("[AdventureLogUI] 成就页缺素材：" + resPath + "（" + what + "）");
            return null;
        }
        AchSprCache[resPath] = sp;
        return sp;
    }

    // 分类色：用于标签文字与进度条填充（素材缺失时的兜底纯色也走这里）。
    // 【2026-12-30 成就系统扩展】分类收口为 3 类：战斗=红、收集=绿、生涯=蓝（旧 击杀/副本/其他 键删除）。
    static readonly Dictionary<string, Color> AchCategoryColors = new Dictionary<string, Color>
    {
        { "战斗", new Color32(0xD0, 0x4A, 0x3A, 255) },     // 红
        { "收集", new Color32(0x3E, 0x9A, 0x4A, 255) },     // 绿
        { "生涯", new Color32(0x3A, 0x6E, 0xC8, 255) },     // 蓝
    };

    // 标签固定顺序（「全部」打头，其后按 3 类顺序）。
    static readonly string[] AchCategoryOrder = { "全部", "战斗", "收集", "生涯" };

    // 文字色（2026-12-30 参考图采样后按 13:20 反馈加深：条件/奖励/进度原灰褐太浅看不清）
    static readonly Color AchNameColor = new Color(0.20f, 0.13f, 0.13f, 1f);
    static readonly Color AchDescColor = new Color(0.30f, 0.23f, 0.19f, 1f);
    static readonly Color AchRewardColor = new Color(0.30f, 0.23f, 0.19f, 1f);
    static readonly Color AchBtnTextColor = new Color(0.16f, 0.10f, 0.03f, 1f);   // 绿底确定按钮上的深褐字（同图鉴「前往」口径）
    static readonly Color AchCardEdge = new Color(0.55f, 0.42f, 0.25f, 1f);
    // 已领取灰阶（2026-12-29 主人拍板「完成并领取的变灰」）：整卡去色压灰
    static readonly Color AchCardClaimedBg = new Color(0.82f, 0.80f, 0.76f, 1f);    // 无底图时兜底
    static readonly Color AchCardClaimedMul = new Color(0.72f, 0.72f, 0.72f, 1f);  // 叠在底条/进度条图上压灰
    static readonly Color AchCardClaimedText = new Color(0.42f, 0.42f, 0.42f, 1f);
    // 素材缺失时的兜底纯色（缺图会先 LogError，这里只保证还能看）
    static readonly Color AchCardBg = new Color(0.96f, 0.92f, 0.82f, 1f);
    static readonly Color AchBarTrack = new Color(0.80f, 0.74f, 0.62f, 1f);
    static readonly Color AchBadgeBg = new Color(0.95f, 0.72f, 0.20f, 1f);
    static readonly Color AchBadgeText = new Color(0.28f, 0.16f, 0.04f, 1f);
    static readonly Color AchTabSelectedText = new Color32(0xEB, 0xD4, 0x59, 0xFF);   // 选中标签：金色字
    // 未选中标签：分类名浅色 + 数量分类色（参考图采样）
    static readonly Color32 AchTabAllLabel = new Color32(0xE0, 0xD0, 0xA0, 0xFF);
    static readonly Color32 AchTabAllCount = new Color32(0xEB, 0xD4, 0x59, 0xFF);
    static readonly Color32 AchTabFightLabel = new Color32(0xC6, 0xB2, 0xB4, 0xFF);
    static readonly Color32 AchTabFightCount = new Color32(0xED, 0x4D, 0x41, 0xFF);
    static readonly Color32 AchTabCollectLabel = new Color32(0x8C, 0xD2, 0x7F, 0xFF);
    static readonly Color32 AchTabCollectCount = new Color32(0x7D, 0xCB, 0x6F, 0xFF);
    static readonly Color32 AchTabCareerLabel = new Color32(0x8F, 0xB7, 0xE5, 0xFF);
    static readonly Color32 AchTabCareerCount = new Color32(0x6B, 0x8B, 0xB5, 0xFF);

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
    /// 重排分类标签栏：固定「全部 / 战斗 / 收集 / 生涯」顺序（2026-12-30 成就系统扩展收口 3 类）。
    /// 每个标签 = 九宫格底图（选中 1 / 默认 1）+ 「分类名」+「x/y」。点标签切换 _achFilter 并刷新卡片。
    /// </summary>
    void RefreshAchTagBar()
    {
        if (_achTagBar == null) return;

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

            string catCopy = cat;
            btn.GetComponent<Button>().onClick.RemoveAllListeners();
            btn.GetComponent<Button>().onClick.AddListener(() =>
            {
                // 【2026-12-29 自检修正】点标签只切换过滤并重排卡片，不必重建标签栏
                // （旧写法会在按钮自己的点击回调里 Destroy 自己）；选中态由 RefreshAchTagPaint 换图。
                _achFilter = catCopy;
                RefreshAchTagPaint();
                RefreshAchCards(null);
            });
            _achTagBtns.Add(btn);
        }
        RefreshAchTagPaint();
    }

    /// <summary>按当前 _achFilter 给每个标签换底图（选中 1 / 默认 1）并写两行字（分类名 22 + 数量 16）。</summary>
    void RefreshAchTagPaint()
    {
        int total = AdventureLogCatalog.Achievements.Length;
        int doneTotal = CountAchDone(AdventureLogCatalog.Achievements);
        for (int i = 0; i < _achTagBtns.Count && i < AchCategoryOrder.Length; i++)
        {
            string cat = AchCategoryOrder[i];
            int done, all;
            if (cat == "全部") { done = doneTotal; all = total; }
            else { CountByCategory(cat, out done, out all); }
            PaintAchTag(_achTagBtns[i], cat, done, all);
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
        // 宽由 HorizontalLayoutGroup 均分（flexibleWidth），高固定 AchTagH 居中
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
        // 【13:37 主人报「字有点偏下了」】整块文字上移 6（矩形高不变，上下各抬 6）：
        // offsetMin.y 2→8 / offsetMax.y -2→+4 → 中心 +6，两行字在标签里垂直居中
        trt.offsetMin = new Vector2(4f, 8f);
        trt.offsetMax = new Vector2(-4f, 4f);
        var txt = txtGo.GetComponent<Text>();
        txt.font = GameFonts.GetChinese();
        txt.alignment = TextAnchor.MiddleCenter;
        txt.fontSize = 22;
        txt.supportRichText = true;
        txt.lineSpacing = 1.15f;   // 13:20 反馈两行贴在一起；13:50 顶出边框 → 标签加高 + 行距回收（留出上下白边）
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return go;
    }

    /// <summary>
    /// 给单个标签上色/换图（2026-12-30 参考图）：选中 = 选中 1 九宫格 + 金色字；
    /// 未选中 = 默认 1 九宫格 + 分类名浅色字 + 数量分类色字（全部=淡金+金）。
    /// </summary>
    void PaintAchTag(GameObject btn, string cat, int done, int all)
    {
        bool selected = (cat == _achFilter);
        var img = btn.GetComponent<Image>();
        var txt = btn.GetComponentInChildren<Text>(true);

        var sp = AchSprite(selected ? AchSprTabOn : AchSprTabOff, selected ? "标签选中底" : "标签默认底");
        if (sp != null)
        {
            img.sprite = sp;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
        }
        else
        {
            // 素材缺失兜底（AchSprite 已 LogError）：退回旧深棕/高亮色块
            img.sprite = null;
            img.type = Image.Type.Simple;
            img.color = selected ? new Color32(0x8A, 0x5A, 0x20, 0xFF) : new Color32(0x3A, 0x2E, 0x1E, 0xFF);
        }

        Color labelColor, countColor;
        if (selected)
        {
            labelColor = countColor = AchTabSelectedText;
        }
        else
        {
            switch (cat)
            {
                case "战斗": labelColor = AchTabFightLabel; countColor = AchTabFightCount; break;
                case "收集": labelColor = AchTabCollectLabel; countColor = AchTabCollectCount; break;
                case "生涯": labelColor = AchTabCareerLabel; countColor = AchTabCareerCount; break;
                default: labelColor = AchTabAllLabel; countColor = AchTabAllCount; break;   // 全部（未选中时）
            }
        }

        // 富文本 color 与 Text.color 相乘 → Text.color 必须留白，颜色全由富文本指定
        txt.color = Color.white;
        txt.fontSize = 22;
        txt.text = "<color=#" + ColorUtility.ToHtmlStringRGB(labelColor) + ">" + cat + "</color>\n"
                 + "<size=16><color=#" + ColorUtility.ToHtmlStringRGB(countColor) + ">" + done + "/" + all + "</color></size>";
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
        // 卡片宽 = 列表内容宽（≈428，自适应），高 108；内部按 428 宽排版（2026-12-30 参考图 + 13:20 反馈拉开间距）：
        //   [名称 左24 上4 宽216 字号24] [条件 左24 上36 宽216 高50 字号18 上下居中 可两行]
        //   [进度条 左24 底10 176×20] [进度数字 左212 底8 字号18]
        //   [奖励 右上 右14 上11 字号17 行距1.18] [领取按钮 右下 96×32 距右10 距底10 字号18]
        var go = new GameObject("AchCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var le = go.GetComponent<LayoutElement>();
        le.minHeight = AchCardH;
        le.preferredHeight = AchCardH;
        le.flexibleWidth = 1f;
        le.flexibleHeight = 0f;

        var bg = go.GetComponent<Image>();
        var cardSpr = AchSprite(AchSprCard, "成就卡片底条");
        if (cardSpr != null)
        {
            bg.sprite = cardSpr;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
        }
        else
        {
            // 素材缺失兜底（AchSprite 已 LogError）：退回旧羊皮纸纯色块
            bg.color = AchCardBg;
        }
        bg.raycastTarget = true;

        // 【2026-12-29 主人拍板「把图标也先去掉」】左侧色块图标位整个取消，
        // 名称/条件/进度条从卡片左边沿直接开始排（现左锚 24，让开底条左侧菱形装饰）。

        // 名称（拉伸锚点，右宽 216，与条件同宽，避开奖励区）
        var nameGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
        nameGo.transform.SetParent(go.transform, false);
        var nrt = (RectTransform)nameGo.transform;
        nrt.anchorMin = new Vector2(0f, 1f);
        nrt.anchorMax = new Vector2(1f, 1f);
        nrt.pivot = new Vector2(0f, 1f);
        nrt.anchoredPosition = new Vector2(24f, -4f);
        nrt.sizeDelta = new Vector2(-212f, 32f);
        var ntxt = nameGo.GetComponent<Text>();
        ntxt.font = GameFonts.GetChinese();
        ntxt.alignment = TextAnchor.MiddleLeft;
        ntxt.fontSize = 24;
        ntxt.color = AchNameColor;
        ntxt.fontStyle = FontStyle.Bold;

        // 条件描述（达成条件 e.Unlock，不是风味文案 e.Desc）
        // 【13:50 主人报「任务信息不能上下居中吗、任务名字和信息离得近」】
        // 条件区改为「名称墨迹底（31）~ 进度条顶（118-10-20=88）」之间整条带（57 高）：
        // 矩形 36..86（中心 61，扣掉字块墨迹上偏约 2.5），文字 MiddleLeft 垂直居中
        // → 两行时墨迹 41..76（上下各留约 12），单行时落在带中（离名称约 21、离进度条约 22）。
        var descGo = new GameObject("Desc", typeof(RectTransform), typeof(Text));
        descGo.transform.SetParent(go.transform, false);
        var drt = (RectTransform)descGo.transform;
        drt.anchorMin = new Vector2(0f, 1f);
        drt.anchorMax = new Vector2(1f, 1f);
        drt.pivot = new Vector2(0f, 1f);
        drt.anchoredPosition = new Vector2(24f, -36f);
        drt.sizeDelta = new Vector2(-212f, 50f);
        var dtxt = descGo.GetComponent<Text>();
        dtxt.font = GameFonts.GetChinese();
        dtxt.alignment = TextAnchor.MiddleLeft;
        dtxt.fontSize = 18;
        dtxt.lineSpacing = 1.05f;
        dtxt.color = AchDescColor;
        dtxt.horizontalOverflow = HorizontalWrapMode.Wrap;
        dtxt.verticalOverflow = VerticalWrapMode.Overflow;
        dtxt.resizeTextForBestFit = true;
        dtxt.resizeTextMinSize = 14;
        dtxt.resizeTextMaxSize = 18;

        // 进度条（2026-12-30 参考图：176×20，左 24、距底 10；底=进度条底，填充=进度条1/2 由 FillAchCard 按分类换图）
        var barGo = new GameObject("Bar", typeof(RectTransform), typeof(Image));
        barGo.transform.SetParent(go.transform, false);
        var brt = (RectTransform)barGo.transform;
        brt.anchorMin = new Vector2(0f, 0f);
        brt.anchorMax = new Vector2(0f, 0f);
        brt.pivot = new Vector2(0f, 0f);
        brt.anchoredPosition = new Vector2(24f, 10f);
        brt.sizeDelta = new Vector2(AchBarW, AchBarH);
        var barImg = barGo.GetComponent<Image>();
        var trackSpr = AchSprite(AchSprBarTrack, "进度条底");
        if (trackSpr != null)
        {
            barImg.sprite = trackSpr;
            barImg.type = Image.Type.Simple;
            barImg.color = Color.white;
        }
        else
        {
            barImg.color = AchBarTrack;
        }

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(barGo.transform, false);
        var frt = (RectTransform)fillGo.transform;
        // 【13:26】填充图不再撑满底条高度：锚在中线，固定 AchFillH 高（宽度在 FillAchCard 里按进度写）
        frt.anchorMin = new Vector2(0f, 0.5f);
        frt.anchorMax = new Vector2(0f, 0.5f);
        frt.pivot = new Vector2(0f, 0.5f);
        frt.anchoredPosition = Vector2.zero;
        frt.sizeDelta = new Vector2(0f, AchFillH);
        fillGo.GetComponent<Image>().color = AchBarTrack;   // 真实底图/颜色由 FillAchCard 按分类写

        // 进度数字（左对齐在进度条右侧：176+24=200 → 212）
        var progGo = new GameObject("Prog", typeof(RectTransform), typeof(Text));
        progGo.transform.SetParent(go.transform, false);
        var prt = (RectTransform)progGo.transform;
        prt.anchorMin = new Vector2(0f, 0f);
        prt.anchorMax = new Vector2(0f, 0f);
        prt.pivot = new Vector2(0f, 0f);
        prt.anchoredPosition = new Vector2(212f, 8f);
        prt.sizeDelta = new Vector2(80f, 24f);
        var ptxt = progGo.GetComponent<Text>();
        ptxt.font = GameFonts.GetChinese();
        ptxt.alignment = TextAnchor.MiddleLeft;
        ptxt.fontSize = 18;
        ptxt.color = AchDescColor;

        // 右侧奖励（右上角，字 17，行距 1.18 让两行奖励不粘在一起）
        var rwGo = new GameObject("Reward", typeof(RectTransform), typeof(Text));
        rwGo.transform.SetParent(go.transform, false);
        var rrt = (RectTransform)rwGo.transform;
        rrt.anchorMin = new Vector2(1f, 1f);
        rrt.anchorMax = new Vector2(1f, 1f);
        rrt.pivot = new Vector2(1f, 1f);
        // 【13:37 主人报「这个可以往下点」】奖励文字贴近卡片上边 → 上边距 5 → 11
        rrt.anchoredPosition = new Vector2(-14f, -11f);
        rrt.sizeDelta = new Vector2(128f, 54f);
        var rtxt = rwGo.GetComponent<Text>();
        rtxt.font = GameFonts.GetChinese();
        rtxt.alignment = TextAnchor.UpperRight;
        rtxt.fontSize = 17;
        rtxt.lineSpacing = 1.18f;
        rtxt.color = AchRewardColor;
        rtxt.horizontalOverflow = HorizontalWrapMode.Wrap;
        rtxt.verticalOverflow = VerticalWrapMode.Overflow;
        // 加一行「里程点数+N」后长奖励（称号）会到三行：开 BestFit 自动缩字，避免溢出压到领取按钮
        rtxt.resizeTextForBestFit = true;
        rtxt.resizeTextMinSize = 11;
        rtxt.resizeTextMaxSize = 17;

        // 【2026-12-29 主人拍板「可领取是底条右侧的按钮」】参考图形式：卡片右下角一个「领取」小按钮，
        // 不再用角标文字。Image/Text 拆两个 GameObject（Graphic 同体冲突）。
        // 【2026-12-30 主人再次明确「每个条里的按钮用确定按钮」】底图 = Common/确定按钮（100×33，3:1）→ 96×32。
        var btnGo = new GameObject("ClaimBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(go.transform, false);
        var brt2 = (RectTransform)btnGo.transform;
        brt2.anchorMin = new Vector2(1f, 0f);
        brt2.anchorMax = new Vector2(1f, 0f);
        brt2.pivot = new Vector2(1f, 0f);
        brt2.anchoredPosition = new Vector2(-10f, 10f);
        brt2.sizeDelta = new Vector2(96f, 32f);
        var bimg = btnGo.GetComponent<Image>();
        var okSpr = AchSprite(AchSprOkBtn, "条内领取按钮（确定按钮）");
        if (okSpr != null)
        {
            bimg.sprite = okSpr;
            bimg.type = Image.Type.Simple;
            bimg.color = Color.white;
        }
        else
        {
            // 素材缺失兜底（AchSprite 已 LogError）：退回旧金色块
            bimg.color = AchBadgeBg;
        }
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
        // 【13:37 主人报「领取的字小一点」】22 → 18（约占按钮高 50%，与参考图比例一致）
        btxt.fontSize = 18;
        // 绿底确定按钮上白字对比不足 → 深褐字（同图鉴「前往」按钮口径）
        btxt.color = okSpr != null ? AchBtnTextColor : AchBadgeText;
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
        // 进行中 = 底条九宫格 + 分类进度条（每种成就一个颜色）；可领取 = 底条九宫格 + 右下确定按钮。
        Color catColor;
        if (!AchCategoryColors.TryGetValue(e.Category, out catColor)) catColor = AchCardEdge;

        var bg = card.GetComponent<Image>();
        // 【2026-12-30 13:35 主人澄清「换色是横条不是进度条」】卡片横条按分类换彩色底条：
        // 战斗=红 / 收集=绿 / 生涯=蓝；已领取仍压回中性底条 + 乘色压灰（保持「已领取变灰沉底」）。
        string stripPath = AchSprCard;
        if (!claimed)
        {
            if (e.Category == "战斗") stripPath = AchSprCardRed;
            else if (e.Category == "收集") stripPath = AchSprCardGreen;
            else if (e.Category == "生涯") stripPath = AchSprCardBlue;
        }
        var stripSpr = AchSprite(stripPath, "成就卡片底条（" + (claimed ? "已领取" : e.Category) + "）");
        if (stripSpr != null)
        {
            bg.sprite = stripSpr;
            bg.type = Image.Type.Sliced;
            bg.color = claimed ? AchCardClaimedMul : Color.white;
        }
        else if (bg.sprite != null)
        {
            // 彩色底条缺失（AchSprite 已 LogError）→ 留用 MakeAchCard 时挂的中性底条
            bg.color = claimed ? AchCardClaimedMul : Color.white;
        }
        else
        {
            bg.color = claimed ? AchCardClaimedBg : AchCardBg;      // 无底图兜底
        }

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
        frt.sizeDelta = new Vector2(AchBarW * Mathf.Clamp01(frac), AchFillH);
        var fillImg = fill.GetComponent<Image>();
        // 2026-12-30 13:26 主人明确「不同标签下横条颜色要不一样」：战斗=红(进度条2)、收集=绿(进度条3)、生涯=蓝(进度条1)
        string barPath = AchSprBarBlue;
        if (e.Category == "战斗") barPath = AchSprBarRed;
        else if (e.Category == "收集") barPath = AchSprBarGreen;
        var barSpr = AchSprite(barPath, "进度条填充（" + e.Category + "）");
        if (barSpr != null)
        {
            fillImg.sprite = barSpr;
            fillImg.type = Image.Type.Simple;
            fillImg.color = claimed ? AchCardClaimedMul : Color.white;
        }
        else
        {
            // 素材缺失兜底（AchSprite 已 LogError）：退回分类纯色
            fillImg.sprite = null;
            fillImg.color = claimed ? new Color(0.55f, 0.55f, 0.55f, 1f) : catColor;
        }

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
