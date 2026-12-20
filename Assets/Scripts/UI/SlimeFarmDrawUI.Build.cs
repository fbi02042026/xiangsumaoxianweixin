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

    // ── 史莱姆活动区（相对效果图容器中心，坐标已按效果图草地范围量过）──
    const float FieldMinX = -190f;
    const float FieldMaxX = 195f;
    const float FieldMinY = -115f;
    const float FieldMaxY = 130f;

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
    // 农场底图 1199×1312 → 等比 640×700（已抠图，无棋盘格、无自带按钮）
    const float ArtW = 640f;
    const float ArtH = 700f;
    const float ArtY = 60f;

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

        // 底色 + 暗底：任何分辨率 / 缺图时都不开天窗（与其它城镇弹窗同款模态底）。
        var baseGo = new GameObject("BaseColor", typeof(RectTransform), typeof(Image));
        baseGo.transform.SetParent(_root.transform, false);
        Stretch(baseGo.GetComponent<RectTransform>());
        var baseImg = baseGo.GetComponent<Image>();
        baseImg.color = new Color(0.07f, 0.13f, 0.08f, 1f);
        baseImg.raycastTarget = false;

        var dimGo = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dimGo.transform.SetParent(_root.transform, false);
        Stretch(dimGo.GetComponent<RectTransform>());
        var dim = dimGo.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = false;

        // 弹窗面板：主人口径「这个应该是个弹窗样子」——通用金紫装饰面板 Sliced 铺出框体
        var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(_root.transform, false);
        _panel = panelGo.transform;
        var prt = (RectTransform)panelGo.transform;
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(PanelW, PanelH);
        prt.anchoredPosition = Vector2.zero;
        var pimg = panelGo.GetComponent<Image>();
        pimg.sprite = Resources.Load<Sprite>("UI/Art/Common/奇幻金紫水晶装饰面板");
        if (pimg.sprite == null) Debug.LogError("[SlimeFarmDrawUI] 弹窗面板底图缺失：UI/Art/Common/奇幻金紫水晶装饰面板");
        pimg.type = Image.Type.Sliced;
        pimg.raycastTarget = true;

        // 标题 + 圆形×关闭（不要文字关闭钮）
        var title = MakeText(_panel, "Title", "史莱姆农场", 34, TextAnchor.MiddleCenter,
            new Vector2(0f, 472f), new Vector2(520f, 52f));
        title.color = RarityPalette.Get(Rarity.Legendary);
        MakeCloseButton(_panel, new Vector2(PanelW * 0.5f - 52f, PanelH * 0.5f - 52f), Close);

        // 农场底图：已抠图的「农场奖励背景」，史莱姆挂在这张图的容器里走动
        var art = MakeArt(_panel, "FarmArt", TownDrawDefs.ArtFarmMain);
        _field = art as RectTransform;

        // 四个按钮全部单独叠图（底图已不带按钮）：抽奖 / 10连抽 / 农田升级 / 放置诱饵
        _btnSingle = MakeArtButton(_panel, "BtnSingle", TownDrawDefs.ArtSingleButton,
            new Vector2(-158f, -292f), new Vector2(240f, 128f), OnSingleClick);
        _btnTen = MakeArtButton(_panel, "BtnTen", TownDrawDefs.ArtTenButton,
            new Vector2(170f, -292f), new Vector2(280f, 156f), OnTenClick);

        // 「抽奖完成」金色庆典横幅层（全部压扁后先弹它、再出获得弹窗；建在最后 → 天然盖在农场之上）
        BuildCompleteBanner();

        // 【2026-12-20 诱饵经营】农场底部两个图标按钮（农田升级 / 放置诱饵）
        BuildFarmButtons();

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
        rt.sizeDelta = new Vector2(72f, 72f);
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
        if (rt == null) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
