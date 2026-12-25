using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 切场景 Loading（Resources/Prefabs/Loading/LoadingUI）。
/// 布局以用户手改预制体为准；运行时只设 Canvas/字体、写百分比文案，另做两处合规/排版调整（2026-12-25 主人拍板）：
/// ① 底部补「健康游戏忠告 + 12+ 适龄提示图」（微信端跳过登录页后由 Loading 承接，位置与登录页一致；
///   忠告字号 21 比登录页 16 大一点——2026-12-25 主人「可以大一点」，登录页不受影响）；
/// ②「加载中 + 百分比」由右下角挪到右上角（避让安全区顶部与微信胶囊）。
/// 跨场景时绑定持久 UI 相机，避免 Camera 随场景销毁导致黑屏。
/// </summary>
public class LoadingUI : MonoBehaviour
{
    public const string ResourcePath = "Prefabs/Loading/LoadingUI";

    [Header("绑定")]
    public Image backgroundImage;
    public Text tipText;
    public Text labelText;
    public Text percentText;

    // ===== 合规角标：健康游戏忠告 + 适龄提示（2026-12-25 主人拍板）=====
    // 微信小游戏端已跳过厂标/健康忠告页/登录页，这两样改挂 Loading 底部，位置沿用登录页
    // （底距 20 + 安全区、右距 18、图标 70×89）；忠告字号加大到 21、文字区 606×112（2 行忠告 + 可选第 3 行备案号）。
    const string HealthNoticeText =
        "抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。\n" +
        "适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。";
    /// <summary>适龄提示图（12+）：与登录页同一张，按 Resources 路径加载（不走 prefab guid）。</summary>
    const string AgeRatingResourcePath = "UI/Art/Login/登录界面_0003_12适龄";

    // 【2026-12-25 主人「可以大一点」】Loading 忠告字号 21（登录页仍 16，互不影响）。
    // 每行 28 字 × 21 ≈ 588，文字区同步加宽到 606（左距 12、与适龄图间距 12）保证两行不折行。
    const int HealthNoticeFontSize = 21;
    const float HealthNoticeLineSpacing = 1.5f;
    /// <summary>
    /// 备案编号（微信端小程序备案号，MP 后台「小程序备案」下发）。
    /// 非空时作为忠告第三行「备案号：xxx」居中显示；留空则不显示该行。
    /// 【2026-12-25 主人提供】冀ICP备2026055876号。
    /// </summary>
    const string FilingNumber = "冀ICP备2026055876号";

    /// <summary>右上角「加载中 + 百分比」距右 / 距顶（距顶还要叠加安全区与微信胶囊预留）。</summary>
    const float CornerSidePad = 24f;
    const float CornerTopPad = 16f;

    RectTransform _healthNoticeRt;
    RectTransform _ageRatingRt;
    RectTransform _progressCornerRt;

    public void PrepareCanvas()
    {
        if (backgroundImage == null || tipText == null)
            AutoBind();

        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        canvas.enabled = true;
        UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.Loading);

        if (backgroundImage != null)
            UiLayoutStretch.ApplyBgStretch(backgroundImage.rectTransform, backgroundImage);

        if (transform.localScale.sqrMagnitude < 0.0001f)
            transform.localScale = Vector3.one;

        GameFonts.ApplyToHierarchy(transform);
        if (labelText != null)
            labelText.font = GameFonts.GetChinese();
        if (percentText != null)
            percentText.font = GameFonts.GetNumber();
        if (tipText != null)
            tipText.font = GameFonts.GetChinese();

        // 【2026-12-25】底部合规角标（忠告 + 适龄图）+ 进度角标挪右上角
        EnsureComplianceFooter();
        ApplyComplianceLayout();
        ApplyProgressCornerLayout();

        // 【2026-10-22 诊断】真机 loading「整体放大」排查（编辑器 1240x2772 正常、真机放大）。
        // 只打日志不改任何行为，定位后删除。对照四个嫌疑点：
        // ① Screen 尺寸瞬态（真机冷启动宽高颠倒）→ match 判定错；
        // ② matchWidthOrHeight 判定（瘦屏应=0，逻辑宽恒 720）；
        // ③ canvas.scaleFactor / canvas 实际 rect（ScreenSpaceCamera 下由相机 frustum 决定）；
        // ④ 所绑相机是否 null / rect 是否被 letterbox 裁过。
        var fitScaler = canvas.GetComponent<CanvasScaler>();
        var fitCam = canvas.worldCamera;
        var fitRt = transform as RectTransform;
        Debug.Log($"[LoadingFit] screen={Screen.width}x{Screen.height} " +
                  $"match={(fitScaler != null ? fitScaler.matchWidthOrHeight.ToString("0.00") : "noScaler")} " +
                  $"scaleFactor={canvas.scaleFactor.ToString("0.00")} " +
                  $"canvasRect={fitRt.rect} " +
                  $"cam={(fitCam != null ? fitCam.name : "null")} " +
                  $"camRect={(fitCam != null ? fitCam.rect.ToString() : "-")} " +
                  $"camAspect={(fitCam != null ? fitCam.aspect.ToString("0.000") : "-")}");
    }

    /// <summary>兼容旧调用。</summary>
    public void PrepareOverlay() => PrepareCanvas();

    void OnRectTransformDimensionsChange()
    {
        // 画布尺寸变化（首帧量好 / 分辨率变化）时重算：底部角标与右上角进度（幂等，未建节点时早退）
        if (_healthNoticeRt == null && _ageRatingRt == null && _progressCornerRt == null) return;
        ApplyComplianceLayout();
        ApplyProgressCornerLayout();
    }

    /// <summary>运行时补底部合规角标：健康忠告文本 + 12+ 适龄图（幂等；预制体没有就建）。</summary>
    void EnsureComplianceFooter()
    {
        if (_healthNoticeRt == null)
            _healthNoticeRt = transform.Find("HealthNotice") as RectTransform;
        if (_healthNoticeRt == null)
        {
            var go = new GameObject("HealthNotice", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(transform, false);
            var t = go.GetComponent<Text>();
            t.font = GameFonts.GetChinese();
            t.color = Color.white;           // 与登录页忠告一致
            t.alignment = TextAnchor.LowerCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            _healthNoticeRt = go.GetComponent<RectTransform>();
        }
        var noticeText = _healthNoticeRt.GetComponent<Text>();
        if (noticeText != null)
        {
            noticeText.fontSize = HealthNoticeFontSize;
            noticeText.lineSpacing = HealthNoticeLineSpacing;
            noticeText.text = BuildComplianceText();
        }

        if (_ageRatingRt == null)
            _ageRatingRt = transform.Find("AgeRating") as RectTransform;
        if (_ageRatingRt == null)
        {
            var go = new GameObject("AgeRating", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(transform, false);
            var img = go.GetComponent<Image>();
            img.sprite = Resources.Load<Sprite>(AgeRatingResourcePath);
            if (img.sprite == null)
                Debug.LogError("[LoadingUI] 缺少适龄提示图 Resources/" + AgeRatingResourcePath);
            img.preserveAspect = true;
            img.raycastTarget = false;
            _ageRatingRt = go.GetComponent<RectTransform>();
        }
    }

    /// <summary>忠告全文 +（填了备案编号时）第三行「备案号：xxx」。</summary>
    static string BuildComplianceText()
    {
        return string.IsNullOrEmpty(FilingNumber)
            ? HealthNoticeText
            : HealthNoticeText + "\n备案号：" + FilingNumber;
    }

    /// <summary>底部忠告 + 适龄图排版：适龄图位置与登录页一致（右下角）；忠告字号加大后文字区略加宽、可容纳第三行备案号。</summary>
    void ApplyComplianceLayout()
    {
        var rootRt = transform as RectTransform;
        float bottomPad = 20f + SafeAreaFitter.BottomInsetUnits(rootRt);
        const float sidePad = 18f;
        const float leftPad = 12f;
        const float gap = 12f;
        const float ageW = 70f;
        const float ageH = 89f;
        const float noticeHeight = 112f;   // 2 行忠告（字号 21）约 74；加备案号第三行约 110，向上溢出也不碰 zibg（底边约 179）
        const float maxNoticeWidth = 606f;

        float canvasW = rootRt != null && rootRt.rect.width > 1f ? rootRt.rect.width : 720f;
        float textW = Mathf.Min(maxNoticeWidth, canvasW - leftPad - sidePad - ageW - gap);

        if (_ageRatingRt != null)
        {
            _ageRatingRt.anchorMin = new Vector2(1f, 0f);
            _ageRatingRt.anchorMax = new Vector2(1f, 0f);
            _ageRatingRt.pivot = new Vector2(1f, 0f);
            _ageRatingRt.sizeDelta = new Vector2(ageW, ageH);
            _ageRatingRt.anchoredPosition = new Vector2(-sidePad, bottomPad);
        }

        // 文案居中，整体略向左偏半个图标宽，与右侧 12+ 形成视觉平衡且不重叠（同登录页）
        if (_healthNoticeRt != null)
        {
            _healthNoticeRt.anchorMin = new Vector2(0.5f, 0f);
            _healthNoticeRt.anchorMax = new Vector2(0.5f, 0f);
            _healthNoticeRt.pivot = new Vector2(0.5f, 0f);
            _healthNoticeRt.sizeDelta = new Vector2(textW, noticeHeight);
            // 在「左距 12 ~ 适龄图左侧再让 12」的区间内水平居中（720 宽下中心 x=316，即屏中心 -44）
            _healthNoticeRt.anchoredPosition = new Vector2((leftPad - sidePad - ageW - gap) * 0.5f, bottomPad);
        }
    }

    /// <summary>「加载中 + 百分比」挪到右上角（2026-12-25）；避让安全区顶部与微信胶囊，非微信端只算安全区。</summary>
    void ApplyProgressCornerLayout()
    {
        if (_progressCornerRt == null)
            _progressCornerRt = transform.Find("ProgressCorner") as RectTransform;
        if (_progressCornerRt == null) return;

        var rootRt = transform as RectTransform;
        float topPad = CornerTopPad + SafeAreaFitter.TopInsetUnits(rootRt) + SafeAreaFitter.CapsuleReserveUnits(rootRt);
        _progressCornerRt.anchorMin = new Vector2(1f, 1f);
        _progressCornerRt.anchorMax = new Vector2(1f, 1f);
        _progressCornerRt.pivot = new Vector2(1f, 1f);
        _progressCornerRt.anchoredPosition = new Vector2(-CornerSidePad, -topPad);
    }

    public void SetProgress(float progress01)
    {
        float p = Mathf.Clamp01(progress01);
        if (percentText != null)
            percentText.text = Mathf.RoundToInt(p * 100f) + "%";
    }

    // —— 提示换字限速（2026-10-16 主人反馈：Loading 提示换太快、条数太多）——
    // 进镇预热（TownHubController.CoWarmupPages + StartupPreloader.Run）每步一帧就报一条文案，
    // 一次 Loading 连闪十几条、一秒内闪完。主人拍板「一次出现2-3条就行」：
    // 首条必显，之后两条之间至少隔 MinTipIntervalSeconds 秒，单个实例最多显示 MaxTipLines 条，
    // 超额的换字请求直接忽略。场景切换 Loading 每次都是新实例、只设一条，不受影响。
    const float MinTipIntervalSeconds = 1.5f;
    const int MaxTipLines = 3;
    float _lastTipShownAt;
    int _tipShownCount;

    public void SetTip(string tip)
    {
        if (tipText == null || string.IsNullOrEmpty(tip)) return;
        if (_tipShownCount > 0)
        {
            if (_tipShownCount >= MaxTipLines) return;                        // 一次最多 3 条
            if (Time.unscaledTime - _lastTipShownAt < MinTipIntervalSeconds) return; // 换太快就忽略
        }
        _lastTipShownAt = Time.unscaledTime;
        _tipShownCount++;
        tipText.text = tip;
    }

    public string CurrentTip => tipText != null ? tipText.text : "";

    // =========================================================================
    // Loading 背景图（2026-12-18 主人拍板：统一换成 loading02 这一张）
    // 2026-11-20 起曾统一用 loading01；更早按章拼 beijing0N，但第三章等章节图一直没有。
    // loading02.jpg 原本只在安卓端仓库（格子地图进图 loading 专用），微信端缺这张，
    // 2026-12-18 从 fbi02042026/-game 原样取回（.jpg + .meta 一起，guid 保持引擎原生不动）。
    // 以后美术补齐各章图，只需在此恢复按章取名，别的地方不用动。
    // =========================================================================

    /// <summary>Loading 背景图所在目录（Resources 下，<b>不带扩展名按路径加载</b>，不吃 guid）。</summary>
    public const string ChapterBackdropDir = "UI/loading/";

    /// <summary>
    /// Loading 背景图资源名（唯一出口，别的文件别自己拼这个串）。
    /// 2026-12-18 主人拍板：<b>目前所有章统一用 loading02</b>（2026-11-20～12-18 曾统一 loading01）。
    /// </summary>
    public static string ChapterBackdropName(int chapter) => "loading02";

    /// <summary>
    /// 占位章号：无专属章节的玩法（副本/终章/裂隙等）由 GameSceneManager 传这个值。
    /// 2026-11-20 起所有章的 Loading 图统一一张，此常量只作流程占位，不再决定用哪张图。
    /// </summary>
    public const int FallbackChapter = 1;

    /// <summary>
    /// 换 Loading 背景图。2026-12-18 起统一用 loading02 这一张
    ///（chapter 参数只留给接口，不参与取名）。
    /// 取不到图 → <b>LogError 报错、沿用预制体默认图</b>（不静默兜底，铁律）。
    /// <para>换图后必须重跑 <see cref="UiLayoutStretch.ApplyBgStretch"/>：Envelope 是按
    /// <c>sprite.rect</c> 宽高比算的，图换了不重算就会按旧比例拉伸（铁律 5：整体等比缩放，绝不 stretch）。</para>
    /// </summary>
    public void SetChapterBackdrop(int chapter)
    {
        if (backgroundImage == null) AutoBind();
        if (backgroundImage == null) return;
        if (chapter < 1) return;

        string path = ChapterBackdropDir + ChapterBackdropName(chapter);
        var sp = Resources.Load<Sprite>(path);
        if (sp == null)
        {
            Debug.LogError($"[LoadingUI] 缺少 Loading 背景图 Resources/{path}（当前统一为 loading02.jpg，" +
                           "须为 Sprite 导入）—— 沿用预制体默认图");
            return;
        }
        if (backgroundImage.sprite == sp) return;

        backgroundImage.sprite = sp;
        UiLayoutStretch.ApplyBgStretch(backgroundImage.rectTransform, backgroundImage);
    }

    public void AutoBind()
    {
        if (backgroundImage == null)
            backgroundImage = transform.Find("Bg")?.GetComponent<Image>();
        if (tipText == null)
            tipText = transform.Find("StoryTip")?.GetComponent<Text>();
        if (labelText == null)
            labelText = transform.Find("ProgressCorner/Label")?.GetComponent<Text>();
        if (percentText == null)
            percentText = transform.Find("ProgressCorner/Percent")?.GetComponent<Text>();
    }

    /// <summary>编辑器首次建树；已换美术勿覆盖</summary>
    public void BuildHierarchyForPrefab()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(transform.GetChild(i).gameObject);

        var bg = CreateImg(transform, "Bg", Color.white);
        Stretch(bg.rectTransform);
        bg.preserveAspect = false;
        Sprite sp = Resources.Load<Sprite>(ChapterBackdropDir + ChapterBackdropName(FallbackChapter));
        if (sp != null) bg.sprite = sp;
        else bg.color = new Color(0.05f, 0.05f, 0.12f, 1f);

        var tip = CreateTxt(transform, "StoryTip", "加载中…", 26, new Color(1f, 0.96f, 0.88f, 0.95f),
            TextAnchor.MiddleCenter, GameFonts.GetChinese());
        tip.horizontalOverflow = HorizontalWrapMode.Wrap;
        tip.verticalOverflow = VerticalWrapMode.Overflow;
        var tipRt = tip.rectTransform;
        tipRt.anchorMin = new Vector2(0.5f, 0.19f);
        tipRt.anchorMax = new Vector2(0.5f, 0.19f);
        tipRt.pivot = new Vector2(0.5f, 0.5f);
        tipRt.anchoredPosition = Vector2.zero;
        tipRt.sizeDelta = new Vector2(640f, 120f);
        var tipOutline = tip.gameObject.AddComponent<Outline>();
        tipOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        tipOutline.effectDistance = new Vector2(1.5f, -1.5f);

        var corner = new GameObject("ProgressCorner", typeof(RectTransform));
        corner.transform.SetParent(transform, false);
        var cornerRt = corner.GetComponent<RectTransform>();
        // 【2026-12-25】进度角标默认建在右上角（实际位置由 ApplyProgressCornerLayout 叠加安全区/胶囊后写）
        cornerRt.anchorMin = new Vector2(1f, 1f);
        cornerRt.anchorMax = new Vector2(1f, 1f);
        cornerRt.pivot = new Vector2(1f, 1f);
        cornerRt.anchoredPosition = new Vector2(-CornerSidePad, -CornerTopPad);
        cornerRt.sizeDelta = new Vector2(160f, 40f);

        var label = CreateTxt(corner.transform, "Label", "加载中", 24, Color.white,
            TextAnchor.MiddleRight, GameFonts.GetChinese());
        var labelRt = label.rectTransform;
        labelRt.anchorMin = new Vector2(0f, 0f);
        labelRt.anchorMax = new Vector2(0f, 1f);
        labelRt.pivot = new Vector2(0f, 0.5f);
        labelRt.sizeDelta = new Vector2(72f, 0f);
        labelRt.anchoredPosition = Vector2.zero;

        var pct = CreateTxt(corner.transform, "Percent", "0%", 26, Color.white,
            TextAnchor.MiddleLeft, GameFonts.GetNumber());
        var pctRt = pct.rectTransform;
        pctRt.anchorMin = new Vector2(0f, 0f);
        pctRt.anchorMax = new Vector2(0f, 1f);
        pctRt.pivot = new Vector2(0f, 0.5f);
        pctRt.sizeDelta = new Vector2(64f, 0f);
        pctRt.anchoredPosition = new Vector2(80f, 0f);

        AutoBind();
        GameFonts.ApplyToHierarchy(transform);
        EnsureComplianceFooter();
        ApplyComplianceLayout();
        ApplyProgressCornerLayout();
    }

    static Image CreateImg(Transform p, string n, Color c)
    {
        var go = new GameObject(n, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(p, false);
        var img = go.GetComponent<Image>();
        img.color = c;
        return img;
    }

    static Text CreateTxt(Transform p, string n, string t, int size, Color c, TextAnchor align, Font font)
    {
        var go = new GameObject(n, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(p, false);
        var tx = go.GetComponent<Text>();
        tx.text = t;
        tx.fontSize = size;
        tx.color = c;
        tx.alignment = align;
        tx.raycastTarget = false;
        tx.horizontalOverflow = HorizontalWrapMode.Overflow;
        tx.verticalOverflow = VerticalWrapMode.Overflow;
        tx.font = font != null ? font : GameFonts.GetChinese();
        return tx;
    }

    static void Stretch(RectTransform rt) => UiLayoutStretch.ApplyFillScreen(rt);
}
