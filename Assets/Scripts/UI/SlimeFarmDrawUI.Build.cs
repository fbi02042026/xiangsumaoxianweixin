using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆农场界面 · 运行时建树（不落预制体、不动美术排版）。
/// 2026-12-20 主人拍板改版：整界面做成弹窗（通用金紫面板 + 圆形×关闭），
/// 底图改用已抠图的「农场奖励背景」（不再用带棋盘格的「示例」），
/// 顶部介绍文字去掉；抽奖 / 10连抽 / 农田升级 / 放置诱饵四个按钮全部单独叠图。
/// </summary>
public partial class SlimeFarmDrawUI
{
    /// <summary>弹窗面板（农场底图 / 按钮 / 关闭钮都挂在它下面，统一随面板缩放）。</summary>
    Transform _panel;
    /// <summary>十连抽按钮正下方累计保底进度「保底 x/100」（单抽 +1 / 十连 +10 / 免费抽 +1 统一口径）。</summary>
    Text _pityProgressText;
    /// <summary>【2026-12-27】史莱姆王在场提示（按钮上方一行；没有王时隐藏）。</summary>
    Text _kingHintText;

    // ── 史莱姆活动区（相对效果图容器中心；2026-12-31 按新背景 500×596 草地范围 px 105..415 × 235..460 换算）──
    const float FieldMinX = -160f;
    const float FieldMaxX = 185f;
    const float FieldMinY = -190f;
    const float FieldMaxY = 50f;

    // ── 走动 ──
    const float MinWalkSpeed = 28f;
    const float MaxWalkSpeed = 58f;

    // ── 十连排布与自动压扁节奏 ──
    // 十连场上 12 只普通 + 1~2 只特殊（共 13~14 只，见 TownDrawDefs.TenNormalCount）：5 列 × 3 行铺在草地活动区里。
    const float TenSlotW = 76f;
    const float TenSlotH = 88f;
    // spawn 24 帧 @16fps ≈ 1.5s：等它基本落稳再开始自动压扁（第一只 1.0s，之后每 0.2s 一只）
    const float TenAutoStartDelay = 1.0f;
    const float TenAutoStep = 0.2f;

    // 弹窗面板（通用金紫装饰面板，Sliced 拉伸）
    const float PanelW = 700f;
    const float PanelH = 1060f;
    // 农场底图 500×596（2026-12-31 换纯背景无UI版）→ 等比 680×811
    const float ArtW = 680f;
    const float ArtH = 811f;
    const float ArtY = 94f;

    void BuildTree()
    {
        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        // 【AGENTS.md §4.6】新界面实例化后统一走摄像机模式出口。
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownPopup);

        var rootGo = new GameObject("Root", typeof(RectTransform));
        rootGo.transform.SetParent(transform, false);
        _root = rootGo;
        Stretch(rootGo.GetComponent<RectTransform>());

        // 【2026-12-31】去掉原来的不透明深绿底 BaseColor（叠上 Dim 后整屏近乎纯黑），
        // 改为与其它城镇弹窗同款：只留半透明 Dim，背后大厅透出来。
        var dimGo = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dimGo.transform.SetParent(_root.transform, false);
        Stretch(dimGo.GetComponent<RectTransform>());
        var dim = dimGo.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);   // 2026-12-31 与其它界面黑色半透遮挡一致（0.55）
        // 【2026-12-23】去掉金紫装饰面板（原靠它 raycastTarget 挡点击）后，改用全屏暗底拦截，
        // 防止点农场空白处穿透误触背后大厅按钮；纯视觉不变。
        dim.raycastTarget = true;

        // 弹窗面板容器（2026-12-23 主人「农场不用要后面的底框」：去掉通用金紫装饰面板底图，
        // 只留容器挂标题 / 关闭 / 农场图 / 按钮；农场奖励背景自带完整边框，全屏模态暗底 Dim 保留）。
        var panelGo = new GameObject("Panel", typeof(RectTransform));
        panelGo.transform.SetParent(_root.transform, false);
        _panel = panelGo.transform;
        var prt = (RectTransform)panelGo.transform;
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(PanelW, PanelH);
        prt.anchoredPosition = Vector2.zero;

        // 农场底图（2026-12-31 换纯背景无UI版）：先建底图，标题/按钮都压在它上面
        var art = MakeArt(_panel, "FarmArt", TownDrawDefs.ArtFarmMain);
        _field = art as RectTransform;

        // 顶部木牌标题栏（参考图：木牌居中压在农场顶部云朵上）
        MakeTitleBanner(_panel, new Vector2(0f, 462f), new Vector2(332f, 60f));
        var title = MakeText(_panel, "Title", "史莱姆农场", 32, TextAnchor.MiddleCenter,
            new Vector2(0f, 462f), new Vector2(300f, 50f));
        title.color = RarityPalette.ParchmentTitle;
        var titleOl = title.GetComponent<Outline>();
        if (titleOl != null)
        {
            titleOl.effectColor = RarityPalette.ParchmentOutline;
            titleOl.effectDistance = new Vector2(1.5f, -1.5f);
        }
        // 【2026-12-24 主人拍板】标题旁「!」图标：点开显示抽奖概率公示（留足与标题/关闭钮间距）
        MakeInfoButton(_panel, new Vector2(202f, 462f), OnOddsInfoClicked);
        // 【2026-12-31】关闭钮从面板右上角（x=298）往标题/感叹号方向收近，不再离标题太远
        MakeCloseButton(_panel, new Vector2(267f, 461f), Close);

        // 四个按钮全部单独叠图（底图已不带按钮）：抽奖 / 10连抽 / 农田升级 / 放置诱饵
        _btnSingle = MakeArtButton(_panel, "BtnSingle", TownDrawDefs.ArtSingleButton,
            new Vector2(-160f, -306f), new Vector2(260f, 139f), OnSingleClick);
        _btnTen = MakeArtButton(_panel, "BtnTen", TownDrawDefs.ArtTenButton,
            new Vector2(171f, -306f), new Vector2(267f, 151f), OnTenClick);

        // 【2026-12-31】单抽按钮状态字（免费 / 看广告 / 50钻抽奖）+ 十连钻石价（450钻）
        BuildSingleLabel();
        var tenPrice = MakeText(_panel, "TenPrice", TownDrawDefs.TenCostDiamond + "钻", 24, TextAnchor.MiddleCenter,
            new Vector2(171f, -398f), new Vector2(220f, 30f));
        tenPrice.color = new Color(0.70f, 0.90f, 1f, 1f);

        // 【2026-12-31 主人拍板】农场左上角诱饵图标（点击确认后按每日阶梯付费，30 分钟刷新加速）
        BuildBaitBuffButton();
        // 【2026-12-31 主人拍板】幸运条 / 压扁积分（压扁上瘾向玩法；连击倍率已删）
        BuildSquashMeters();

        // 「抽奖完成」金色庆典横幅层（无视频回退时先弹它、再出获得弹窗；建在最后 → 天然盖在农场之上）
        BuildCompleteBanner();

        // 【2026-12-20 诱饵经营】农场底部两个图标按钮（农田升级 / 放置诱饵）
        // 【2026-12-27 主人拍板「不要诱饵和升级，只有单抽和 10连」】停用（TownDrawDefs.BaitEnabled=false），不再建这两个入口
        if (TownDrawDefs.BaitEnabled) BuildFarmButtons();

        // 【2026-12-24】抽奖按钮下方「跳过抽奖视频」勾选框（累计抽满 100 抽才出现）
        BuildSkipVideoRow();

        // 【2026-12-24 主人拍板】累计保底进度「保底 x/100」（2026-12-31 挪到 10 连抽按钮正下方）
        BuildPityProgress();

        // 【2026-12-27】史莱姆王在场提示行（默认隐藏）
        BuildKingHint();

        _root.SetActive(false);
    }

    /// <summary>效果图容器：等比缩放居中（preserveAspect 防拉伸），缺图只报错不造图。</summary>
    Transform MakeArt(Transform parent, string name, string resPath)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(ArtW, ArtH);
        rt.anchoredPosition = new Vector2(0f, ArtY);
        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null)
            Debug.LogError("[SlimeFarmDrawUI] 效果图缺失：Resources/" + resPath + "（不造图；用空容器占位）");
        else
            img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = false;
        return go.transform;
    }

    /// <summary>标题栏木牌（参考图：横幅素材居中压在农场顶部云朵上；preserveAspect 不拉伸）。</summary>
    Transform MakeTitleBanner(Transform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject("TitleBanner", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(TownDrawDefs.ArtTitleBanner);
        if (sp == null) Debug.LogError("[SlimeFarmDrawUI] 标题栏缺失：Resources/" + TownDrawDefs.ArtTitleBanner);
        else img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = false;
        return go.transform;
    }

    static Vector2 SlimeSize(TownDrawDefs.SlimeColor c)
    {
        if (c == TownDrawDefs.SlimeColor.Legend) return new Vector2(116f, 100f);
        if (c == TownDrawDefs.SlimeColor.Rare) return new Vector2(102f, 87f);
        return new Vector2(90f, 75f);
    }

    // ── 白模控件（只建树，不动预制体；字体统一走 GameFonts）──

    Text MakeText(Transform parent, string name, string content, int size, TextAnchor align,
                  Vector2 anchoredPos, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        var t = go.GetComponent<Text>();
        t.text = content;
        t.font = GameFonts.GetChinese();
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = 1.2f;
        var ol = go.GetComponent<Outline>();
        ol.effectColor = new Color(0f, 0f, 0f, 0.9f);
        ol.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    Button MakeButton(Transform parent, string name, string label, Vector2 pos, Vector2 size,
                      UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = new Color(0.20f, 0.16f, 0.26f, 0.96f);
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
        var txt = MakeText(go.transform, "Label", label, 22, TextAnchor.MiddleCenter,
            Vector2.zero, Vector2.zero);
        txt.color = new Color(1f, 0.94f, 0.72f, 1f);
        Stretch(txt.rectTransform);
        return btn;
    }

    /// <summary>圆形×关闭钮（全项目同款：UI/Art/小游戏/关闭.png，不要文字）。</summary>
    Button MakeCloseButton(Transform parent, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("BtnClose", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(68f, 68f);
        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>("UI/Art/小游戏/关闭");
        if (sp == null) Debug.LogError("[SlimeFarmDrawUI] 圆形关闭钮缺失：Resources/UI/Art/小游戏/关闭");
        else img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
        return btn;
    }

    /// <summary>标题旁的「!」概率说明按钮（复用项目现成感叹号徽章图）。</summary>
    Button MakeInfoButton(Transform parent, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        const string path = ExclaimPath;
        var go = new GameObject("BtnOddsInfo", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(46f, 46f);
        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(path);
        if (sp == null) Debug.LogError("[SlimeFarmDrawUI] 感叹号徽章缺失：Resources/" + path);
        else img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
        return btn;
    }

    /// <summary>按钮美术单独叠图（底图已抠图且不带按钮）；preserveAspect 不拉伸。</summary>
    Button MakeArtButton(Transform parent, string name, string resPath, Vector2 pos, Vector2 size,
                         UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null) Debug.LogError("[SlimeFarmDrawUI] 按钮图缺失：Resources/" + resPath);
        else img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
        return btn;
    }

    /// <summary>十连抽按钮正下方累计保底进度「保底 x/100」（单抽 +1 / 十连 +10 / 免费抽 +1，出史诗清零）。</summary>
    void BuildPityProgress()
    {
        // 【2026-12-31】按参考图挪到 10 连抽按钮正下方居中：字号 22→28、改亮金色；下方留十连钻石价行（-398）顺次下移
        _pityProgressText = MakeText(_panel, "PityProgress", "", 28, TextAnchor.MiddleCenter,
            new Vector2(171f, -436f), new Vector2(280f, 40f));
        _pityProgressText.color = new Color(1f, 0.90f, 0.45f, 1f);
        RefreshPityProgress();
    }

    void RefreshPityProgress()
    {
        if (_pityProgressText == null) return;
        var data = SaveSystem.Instance?.Data;
        int pity = data != null ? data.townDrawPityPulls : 0;
        _pityProgressText.text = "保底 " + pity + "/" + TownDrawDefs.PityLegendPulls;
    }

    /// <summary>【2026-12-27】史莱姆王在场提示行（按钮下方、跳过视频行上方；无王时隐藏）。</summary>
    void BuildKingHint()
    {
        // 【2026-12-31】王 = 好货预告（出现后 10 抽内高概率出史诗，抽到史诗后消失）
        _kingHintText = MakeText(_panel, "KingHint", "史诗史莱姆王现身！接下来 " + TownDrawDefs.KingGoodWindowPulls + " 抽内大概率出史诗", 20, TextAnchor.MiddleCenter,
            new Vector2(0f, -472f), new Vector2(560f, 32f));
        _kingHintText.color = new Color(1f, 0.86f, 0.30f, 1f);
        _kingHintText.gameObject.SetActive(false);
    }

    void RefreshKingHint()
    {
        if (_kingHintText == null) return;
        var data = SaveSystem.Instance?.Data;
        bool on = data != null && data.townDrawKingActive;
        if (_kingHintText.gameObject.activeSelf != on) _kingHintText.gameObject.SetActive(on);
    }

    /// <summary>透明命中区（保留给后续需要精确盖图的场景；当前主界面按钮已改为单独叠图）。</summary>
    Button MakeHitZone(Transform parent, string name, Vector2 pos, Vector2 size,
                       UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = new Color(1f, 1f, 1f, 0f);
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
        return btn;
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt, resetPivot: true);
    }
}
