using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// 冒险日志 partial —— 预制体绑定/边栏与按钮接线（纯位移拆出，无逻辑改动）
public partial class AdventureLogUI
{
    /// <summary>成就页底部「领取」按钮底图：游戏通用确定按钮（100×33，与 ClaimAch 原尺寸一致）。</summary>
    const string ClaimButtonSpritePath = "UI/Art/Common/确定按钮";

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
        EnsureOngoingHeaderLayout();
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
            // 【2026-12-29 二轮主人拍板「按钮还是临时的图，换成确定按钮」】底图改走资源路径加载
            // （预制体旧 sprite 引用已断链）：Common/确定按钮.png 是 100×33，与 ClaimAch 的 Rect 完全一致，
            // 文字「领取」保留。模板在上面已克隆，行内「可领取」按钮仍沿用原模板图不受影响。
            var handImg = hand.GetComponent<Image>();
            if (handImg != null)
            {
                var okSprite = Resources.Load<Sprite>(ClaimButtonSpritePath);
                if (okSprite != null)
                {
                    handImg.sprite = okSprite;
                    handImg.color = Color.white;
                    handImg.type = Image.Type.Simple;
                }
                else
                    Debug.LogError("[AdventureLogUI] 缺成就领取按钮底图：" + ClaimButtonSpritePath);
            }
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

    /// <summary>【2026-12-30 主人拍板】主线/支线/世界三页右侧内容底图换成成就卡片底条（底条.png）。</summary>
    /// 只换右侧「当前目标」框与任务行底色；左侧标签 / 文字 / 图标 / 图鉴两页一律不动。
    const string LogContentBgPath = "UI/Art/冒险日志/底条";
    // 【2026-12-30 主人报「有点跳」】底条原浅米色太亮，乘暖棕并降透明度融入 Paper 底色
    static readonly Color LogContentBgColor = new Color(0.92f, 0.84f, 0.74f, 0.78f);

    void ApplyLogContentBg(bool useAchCardBar)
    {
        var bar = Resources.Load<Sprite>(LogContentBgPath);
        if (bar == null)
        {
            Debug.LogError("[AdventureLogUI] 缺右侧内容底图：" + LogContentBgPath);
            return;
        }
        if (!_logBgOrigCached)
        {
            _rowBgImage = _rowTemplate != null ? _rowTemplate.GetComponent<Image>() : null;
            if (_rowBgImage != null)
            {
                _origRowBg = _rowBgImage.sprite;
                _origRowType = _rowBgImage.type;
                _origRowColor = _rowBgImage.color;
            }
            var art = FindTransform("Art");
            _artBgImage = art != null ? art.GetComponent<Image>() : null;
            if (_artBgImage != null)
            {
                _origArtBg = _artBgImage.sprite;
                _origArtType = _artBgImage.type;
                _origArtColor = _artBgImage.color;
            }
            _logBgOrigCached = true;
        }
        var rowColor = useAchCardBar ? LogContentBgColor : _origRowColor;
        SetLogBg(_rowBgImage, useAchCardBar ? bar : _origRowBg, useAchCardBar ? Image.Type.Sliced : _origRowType, rowColor);
        for (int i = 0; i < _spawnedRows.Count; i++)
        {
            var row = _spawnedRows[i];
            if (row != null)
                SetLogBg(row.GetComponent<Image>(), useAchCardBar ? bar : _origRowBg, useAchCardBar ? Image.Type.Sliced : _origRowType, rowColor);
        }
        SetLogBg(_artBgImage, useAchCardBar ? bar : _origArtBg, useAchCardBar ? Image.Type.Sliced : _origArtType,
            useAchCardBar ? LogContentBgColor : _origArtColor);
    }

    static void SetLogBg(Image img, Sprite sp, Image.Type type, Color color)
    {
        if (img == null || sp == null) return;
        img.sprite = sp;
        img.type = type;
        img.color = color;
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

        // 【2026-12-30 主人报「滑动列表下面有空隙，下限再往下一点」】
        // Paper/Scroll 预制体锚点下限 0.08 留白偏多，下移到 0.02；
        // 各页签共用这一个 Scroll，故一次设置对所有页生效（成就页只改上限，不冲突）。
        // 【2026-12-31 主人报「滑动列表的下限跑出边框了」】0.02 过头：
        // Scroll 高 = Paper 高×0.055 区间 − sizeDelta.y 45（pivot 0.5 → 底边再下探 22.5），
        // 0.02 时底边 = 0.02×972.8 − 22.5 ≈ −3px，压到 Paper 底边之外；回调到 0.055
        // （底边 ≈ 31px，与底部「领取」按钮下沿齐平，整条列表留在纸面边框内）。
        const float ScrollBottomAnchor = 0.055f;
        var scrollRt = _paper != null ? _paper.transform.Find("Scroll") as RectTransform : null;
        if (scrollRt != null && scrollRt.anchorMin.y > ScrollBottomAnchor)
            scrollRt.anchorMin = new Vector2(scrollRt.anchorMin.x, ScrollBottomAnchor);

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
    /// 【2026-12-30 14:09 主人拍板「冒险这几个右侧的标题都居中并放大一点」】
    /// 右侧标头 = Paper/bg（棕色绶带图）+ 其子节点 OngoingHeader（文字，随页签写 主线/支线/成就/世界）。
    /// 预制体里绶带锚在 Paper 顶中但 x 偏 -58（不在面板正中），文字又锚在绶带左半（0.04..0.5）→ 字牌整体偏左、字也不在牌心。
    /// 这里只动几何与字号：绶带 x 归 0 对中 Paper（y 保持原值）、文字框改成以绶带中心为中心（MiddleCenter）、字号 25→32。
    /// </summary>
    const int OngoingHeaderFontSize = 32;
    // 【2026-12-30 主人报「这个标题可以再往上一点」】绶带从 Paper 顶下 49.88 上移 14px 到约 36px
    const float OngoingHeaderLift = 14f;

    void EnsureOngoingHeaderLayout()
    {
        if (_paper == null) return;
        var bgTr = _paper.transform.Find("bg") as RectTransform;
        if (bgTr == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到 Paper/bg，右侧标头居中跳过");
            return;
        }
        bgTr.anchoredPosition = new Vector2(0f, bgTr.anchoredPosition.y + OngoingHeaderLift);

        var head = bgTr.Find("OngoingHeader") as RectTransform;
        if (head == null)
        {
            Debug.LogError("[AdventureLogUI] 找不到 Paper/bg/OngoingHeader，右侧标头居中跳过");
            return;
        }
        head.anchorMin = head.anchorMax = new Vector2(0.5f, 0.5f);
        head.pivot = new Vector2(0.5f, 0.5f);
        head.anchoredPosition = Vector2.zero;
        var t = head.GetComponent<Text>();
        if (t != null)
        {
            t.alignment = TextAnchor.MiddleCenter;
            t.fontSize = OngoingHeaderFontSize;
        }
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
                // 【2026-12-29 主人拍板】冒险日志内领取一律只弹 toast：ClaimAll 已汇总成一条 toast，这里只在没领到时给提示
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
            //
            // 【2026-12-29 主人报「只有引导时商店按钮是暗的，之后打开是亮的；位置偏下，固定到左下角」】
            // 根因①（暗）：预制体 Emblem 的 Image.sprite 引用 guid 15e2bbbbaa4dd49409ab8152f7bfc699
            //   全仓无对应 .meta（自 10-20 引入起就断链）；上面这行 color=white 只在首次绑定写一次，
            //   之后无人复位；而 UiButtonPressFeedback 按下会把 Image.color ×0.72、靠 Restore 还原，
            //   引导期（洞点击走 onClick.Invoke，不经过指针事件）状态残留时不会自己亮回来，重新打开页面
            //   OnEnable→Restore 才拉回亮色。→ 统一由 EnsureEmblemEntry() 每次 ShowPage 纠偏：
            //   按路径补图（Resources/UI/Art/冒险日志/商店/里程商店，100×60 与预制体同尺寸）+ 强制白/不透明/可点
            //   + 关掉按压反馈（Suppress，不再被 ×0.72 压暗）。
            // 根因②（位置）：预制体手摆 anchor(0.5,0)、pos(9,39) 挂在侧栏底部偏中，观感偏下；
            //   EnsureEmblemEntry() 把它钉到侧栏底部居中（anchor/pivot=(0.5,0)+底部内缩 10px），尺寸/缩放沿用预制体，不改预制体文件。
            //   【2026-12-30 主人「商店可以再往右点 居中位置」】由左下角改为水平居中。
            EnsureEmblemEntry();
        }
        else
            Debug.LogError("[AdventureLogUI] 预制体缺 Root/Frame/Sidebar/Emblem，里程商店入口接不上");
    }

    /// <summary>里程商店图标（Emblem）运行时纠偏：补断链 sprite、强制亮色可点、钉到侧栏底部居中。见 WireButtons 内 12-29 注释。</summary>
    void EnsureEmblemEntry()
    {
        var emblem = transform.Find("Root/Frame/Sidebar/Emblem") as RectTransform;
        if (emblem == null)
        {
            Debug.LogError("[AdventureLogUI] 预制体缺 Root/Frame/Sidebar/Emblem，里程商店入口无法纠偏");
            return;
        }

        var img = emblem.GetComponent<Image>();
        if (img == null) img = emblem.gameObject.AddComponent<Image>();
        if (img.sprite == null)
        {
            img.sprite = Resources.Load<Sprite>(EmblemSpritePath);
            if (img.sprite == null)
                Debug.LogError("[AdventureLogUI] 里程商店图标缺失：Resources/" + EmblemSpritePath);
        }
        // 关掉按压反馈（含已挂载的），避免按下 ×0.72 变暗残留；之后强制回亮色
        UiButtonPressFeedback.Suppress(emblem.gameObject);
        img.enabled = true;
        img.color = Color.white;
        var cr = emblem.GetComponent<CanvasRenderer>();
        if (cr != null) cr.SetAlpha(1f);
        var cg = emblem.GetComponent<CanvasGroup>();
        if (cg != null) cg.alpha = 1f;

        var btn = emblem.GetComponent<Button>();
        if (btn != null)
        {
            btn.transition = Selectable.Transition.None;
            btn.interactable = true;
        }

        // 固定到侧栏底部居中：anchor/pivot=(0.5,0) + 底部内缩；sizeDelta/localScale 沿用预制体
        emblem.anchorMin = new Vector2(0.5f, 0f);
        emblem.anchorMax = new Vector2(0.5f, 0f);
        emblem.pivot = new Vector2(0.5f, 0f);
        emblem.anchoredPosition = new Vector2(0f, EmblemCornerY);
    }

    const string EmblemSpritePath = "UI/Art/冒险日志/商店/里程商店";
    const float EmblemCornerX = 10f;
    const float EmblemCornerY = 10f;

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
}
