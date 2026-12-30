using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主线「悬赏狂潮」入场悬赏弹窗（2026-12-19，未完成①）。
/// 静态单例，运行时代码构建（不建 prefab），挂在 BattleUI 下：
/// 全屏 Dim 遮罩 + 悬赏界面.png 面板 + 任务/时限/奖励行 + 「确定」按钮。
///
/// 拉开口径：
/// · 仅 BountyPhase.Armed 且 readOnly=false 时拉起（入场告知，点「确定」才解锁入场延迟与钟）；
/// · Active 期间左侧悬赏 icon 点击以 readOnly=true 重开（只读回顾，倒计时不受影响，直接关闭）。
///
/// 铁律：不新建 prefab / .meta / 资源文件；贴图走 Resources.Load &lt;Sprite&gt; + Texture2D 兜底
/// （悬赏界面.png / 悬赏icon.png 的 meta textureType=0，Resources.Load&lt;Sprite&gt; 会 null）。
/// </summary>
public class BattleBountyBriefPanel : MonoBehaviour
{
    public static BattleBountyBriefPanel Instance { get; private set; }

    const string ResourcePanel = "UI/Battle/Bounty/悬赏界面";
    const string ResourceIcon = "UI/Battle/Bounty/悬赏icon";

    // 悬赏界面.png 原图 500×450，等比放大 1.16 倍；瘦屏防裁，整体上移
    static readonly Vector2 PanelSize = new Vector2(580f, 522f);
    const float PanelYOffset = 60f;   // Play 微调：瘦屏防裁

    static readonly Color DimColor = new Color(0f, 0f, 0f, 0.55f);
    static readonly Color GoldColor = new Color(1f, 0.83f, 0.38f, 1f);
    static readonly Color WhiteColor = Color.white;
    static readonly Color ButtonBgColor = new Color(0.15f, 0.11f, 0.06f, 0.9f);
    // 【2026-12-30 主人二次定调「太粗了 太黑了 奖励换个颜色 不用加粗了」】
    // 撤掉加粗与深黑描边：任务用暖棕常规体；奖励单独换暖橙棕与任务拉开；
    // 木梁标题用浅米字+1px 细棕描边（木底上仍要看得清）；灰槽时限保留细棕描边不用纯黑。
    static readonly Color TaskBrown = new Color(0.46f, 0.29f, 0.13f, 1f);
    static readonly Color RewardAmber = new Color(0.72f, 0.36f, 0.10f, 1f);
    static readonly Color TitleCream = new Color(1f, 0.92f, 0.74f, 1f);
    static readonly Color SoftOutline = new Color(0.34f, 0.19f, 0.07f, 1f);

    static Sprite _panelSprite;
    static Sprite _iconSprite;
    static bool _iconMissingLogged;

    RectTransform _panel;
    Text _titleText;
    Text _taskText;
    Text _timeText;
    Text _rewardText;
    Text _confirmText;
    bool _readOnly;   // 最近一次 Show 的口径：true=只读回顾（只关闭），false=入场确认（解锁钟）
    bool _built;

    /// <summary>入场告知弹窗是否仍开着（开战协程等它关闭/自动关后才放行首波）。</summary>
    public static bool IsBriefingOpen => Instance != null && Instance.gameObject.activeInHierarchy && !Instance._readOnly;

    const float AutoCloseSeconds = 5f;   // 入场告知 5 秒不操作自动关（主人拍板：等关闭或 5 秒）
    float _autoCloseAt = -1f;
    Vector2 _panelBaseAnchored;         // 面板原始锚点（弹出/弹回动效的落点）
    CanvasGroup _panelCanvasGroup;     // 面板淡入淡出（弹出/弹回动效用）
    bool _pendingReveal;   // 入场告知拉起时队伍还没走到起始位：等开战协程到闸门再弹出+起自动关计时
    bool _closing;         // 正在播「弹回左侧图标」收场动效（幂等防重入）
    GameObject _dimGo;     // 全屏遮罩：待揭示期间保持隐藏（否则会提前压暗画面、挡住抽奖面板点击）

    // ---------------------------------------------------------------- 门面

    /// <summary>拉起弹窗。Instance 为 null 时先构建；已激活时重复调用只刷新文本（幂等，不叠两层）。</summary>
    public static void Show(BountyHudSnapshot snap, bool readOnly)
    {
        var panel = Instance;
        if (panel == null)
        {
            Transform root = BattleUI.Instance != null ? BattleUI.Instance.transform : null;
            panel = EnsurePanel(root);
            if (panel == null) return;
        }

        if (!panel._built) panel.Build();

        panel.RefreshTexts(snap);
        panel._readOnly = readOnly;
        panel._confirmText.text = readOnly ? "知 道 了" : "确 定";
        panel.gameObject.SetActive(true);
        panel._closing = false;
        panel.StopAllCoroutines();

        if (readOnly)
        {
            // Active 期间点左侧 icon 重开回顾：屏幕已可见，直接弹出，不自动关
            panel._pendingReveal = false;
            panel._autoCloseAt = -1f;
            if (panel._dimGo != null) panel._dimGo.SetActive(true);
            panel.PlayPopIn();
        }
        else
        {
            // 入场告知在 LoadStage 时拉起，此时队伍还没走到起始位（遮罩/章节卡也还在）：
            // 先整块藏起来（含 Dim，避免提前压暗画面/挡点击），等开战协程到闸门（队伍站定后）
            // 再 PlayBriefingReveal 播弹出 + 起 5 秒计时
            panel._pendingReveal = true;
            panel._autoCloseAt = -1f;
            if (panel._dimGo != null) panel._dimGo.SetActive(false);
            if (panel._panel != null) panel._panel.anchoredPosition = PanelFromPos;
            if (panel._panelCanvasGroup != null) panel._panelCanvasGroup.alpha = 0f;
        }
    }

    /// <summary>
    /// 开战协程走到入场闸门（队伍走到起始位站定）时调用：播放从左侧图标弹出的动效并起 5 秒自动关计时。
    /// 幂等：未处于待揭示状态/已关闭/只读回顾直接返回。
    /// </summary>
    public static void PlayBriefingReveal()
    {
        var panel = Instance;
        if (panel == null || !panel.gameObject.activeInHierarchy) return;
        if (panel._readOnly || panel._closing || !panel._pendingReveal) return;
        panel._pendingReveal = false;
        panel._autoCloseAt = Time.unscaledTime + AutoCloseSeconds;
        if (panel._dimGo != null) panel._dimGo.SetActive(true);
        panel.PlayPopIn();
    }

    /// <summary>隐藏弹窗（节点保留复用，与 BattleBountyHud 同策略）：播「弹回左侧图标」收场动效后收起。</summary>
    public static void Hide()
    {
        if (Instance != null)
            Instance.CloseWithAnim();
    }

    void CloseWithAnim()
    {
        _autoCloseAt = -1f;
        _pendingReveal = false;
        if (!gameObject.activeInHierarchy) { _closing = false; return; }
        if (_closing) return;
        _closing = true;
        StopAllCoroutines();
        StartCoroutine(CoPopOut());
    }

    static BattleBountyBriefPanel EnsurePanel(Transform battleUiRoot)
    {
        if (battleUiRoot == null) return Instance;

        var existing = Instance != null ? Instance : battleUiRoot.GetComponentInChildren<BattleBountyBriefPanel>(true);
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("BattleBountyBriefPanel", typeof(RectTransform));
        go.transform.SetParent(battleUiRoot, false);
        go.transform.SetAsLastSibling();
        var panel = go.AddComponent<BattleBountyBriefPanel>();
        return panel;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------------------------------------------------------------- 构建

    void Build()
    {
        if (_built) return;
        _built = true;

        var root = GetComponent<RectTransform>();
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;

        // 全屏 Dim：拦截点击（模态）+ 点击任意空白处关闭（2026-12-29 主人拍板「按钮和任意地方都可关」）
        var dimGo = new GameObject("BriefDim", typeof(RectTransform), typeof(Image), typeof(Button));
        dimGo.transform.SetParent(root, false);
        _dimGo = dimGo;
        var dimRt = (RectTransform)dimGo.transform;
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = Vector2.zero;
        dimRt.offsetMax = Vector2.zero;
        var dimImg = dimGo.GetComponent<Image>();
        dimImg.color = DimColor;
        dimImg.raycastTarget = true;
        // 点 Dim 空白处 = 关闭（与「确定/知道了」按钮同口径：入场告知顺带解锁钟）
        var dimBtn = dimGo.GetComponent<Button>();
        dimBtn.onClick.AddListener(() => CloseFromOutside());

        // 弹窗面板：悬赏界面.png（LoadSprite 兜底），preserveAspect 防拉伸
        var panelGo = new GameObject("BriefPanel", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(root, false);
        _panel = (RectTransform)panelGo.transform;
        _panel.anchorMin = new Vector2(0.5f, 0.5f);
        _panel.anchorMax = new Vector2(0.5f, 0.5f);
        _panel.pivot = new Vector2(0.5f, 0.5f);
        _panel.anchoredPosition = new Vector2(0f, PanelYOffset);   // Play 微调：瘦屏防裁
        _panel.sizeDelta = PanelSize;

        var panelImg = panelGo.GetComponent<Image>();
        panelImg.sprite = LoadPanelSprite();
        panelImg.preserveAspect = true;
        panelImg.raycastTarget = true;
        _panelCanvasGroup = panelGo.AddComponent<CanvasGroup>();   // 弹出/弹回淡入淡出用

        // 文本（自建 Text，与 BattleBountyHud.CreateText 同款）。
        // 排版基准：底图 500×450 等比放大 1.16 倍 → 面板 580×522，本地 y=(225-原图y)×1.16：
        // 木梁 ≈ y +93~+145（左上卷轴/封蜡占 x<-45），米色空白区 ≈ y +93~-58，
        // 沙漏灰条槽 ≈ y -58~-116（沙漏占原图 x 150~190 → 本地 x -116~-70），底部黄按钮 ≈ y -139~-220。
        // 【2026-12-30 主人拍板】标题挪到木梁右侧避开卷轴；任务/奖励下移进米色区、奖励拆两行；
        // 倒计时上移进灰槽并加细棕描边；「确定」回到黄按钮中心（原 y -295 掉出面板外）。
        // 二次定调：全部取消 Bold，去掉深黑描边，奖励换暖橙棕。
        _titleText = CreateText(_panel, "BriefTitle", "悬赏狂潮", 28, TextAnchor.MiddleCenter,
            new Vector2(50f, 118f), new Vector2(240f, 44f));
        _titleText.color = TitleCream;
        AddOutline(_titleText, SoftOutline, new Vector2(1f, -1f));

        _taskText = CreateText(_panel, "BriefTask", "", 26, TextAnchor.MiddleCenter,
            new Vector2(0f, 42f), new Vector2(460f, 44f));
        _taskText.color = TaskBrown;

        // 奖励行：任务下方、灰槽上方两行显示，一行字不要太多；单独换暖橙棕且不加粗
        _rewardText = CreateText(_panel, "BriefReward", "", 24, TextAnchor.MiddleCenter,
            new Vector2(0f, -16f), new Vector2(420f, 62f));
        _rewardText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _rewardText.color = RewardAmber;

        // 「限时 X 秒」上移到灰条槽正中（避开左端沙漏），白字加细棕描边压深棕底
        _timeText = CreateText(_panel, "BriefTime", "", 28, TextAnchor.MiddleCenter,
            new Vector2(45f, -87f), new Vector2(220f, 52f));
        _timeText.color = Color.white;
        AddOutline(_timeText, SoftOutline, new Vector2(1.5f, -1.5f));

        // 底部「确定」直接写在底图自带的黄色按钮槽上（本地 y -180 = 原图 y 380 按钮正中）
        var btnGo = new GameObject("BriefConfirmBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(_panel, false);
        var btnRt = (RectTransform)btnGo.transform;
        btnRt.anchorMin = new Vector2(0.5f, 0.5f);
        btnRt.anchorMax = new Vector2(0.5f, 0.5f);
        btnRt.pivot = new Vector2(0.5f, 0.5f);
        btnRt.anchoredPosition = new Vector2(0f, -180f);
        btnRt.sizeDelta = new Vector2(260f, 80f);   // 与底图黄按钮区域对齐（纯点击热区，无底图色）
        var btnImg = btnGo.GetComponent<Image>();
        btnImg.color = new Color(0f, 0f, 0f, 0.01f);   // 近透明：只吃点击不遮底图黄按钮（a>0 保证 UGUI 命中）
        btnImg.raycastTarget = true;

        var btn = btnGo.GetComponent<Button>();
        btn.onClick.AddListener(CloseFromOutside);

        /// <summary>统一关闭出口（确定按钮 / Dim 空白处 / 自动关共用）：readOnly 直接关；入场告知顺带解锁钟。</summary>
        void CloseFromOutside()
        {
            if (!_readOnly && BattleManager.Instance != null)
                BattleManager.Instance.BountyConfirmBriefing();
            Hide();
        }

        _confirmText = CreateText(btnRt, "BriefConfirmText", "确 定", 30, TextAnchor.MiddleCenter,
            Vector2.zero, new Vector2(260f, 80f));
        _confirmText.color = TaskBrown;   // 暖棕字压黄按钮，比金字更可读

        // 独立 Canvas：排序取战斗弹窗段 300~375 内的 340，无冲突——
        // 高于 HUD / 技槽 / 抽奖面板，低于结算（365）；overrideSorting 保证压住 BattleUI 根画布
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = 340;
        // 模态射线拦截必需：Dim + 按钮靠它收 EventSystem 命中
        gameObject.AddComponent<GraphicRaycaster>();

        GameFonts.ApplyToHierarchy(gameObject.transform);
        _panelBaseAnchored = _panel.anchoredPosition;   // 抓面板锚点基准：弹出/弹回动效的落点
        gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------- 动效 / 自动关

    // 弹出/弹回的起落点：面板本地坐标（与 _panelBaseAnchored 同空间），朝左侧悬赏 icon 方向（左外 + 略上）
    static readonly Vector2 PanelFromPos = new Vector2(-420f, 80f);

    /// <summary>从左侧悬赏 icon 方向滑入（x 从左外滑到基准位 + 透明度淡入）。</summary>
    void PlayPopIn()
    {
        if (_panel == null) return;
        StopAllCoroutines();
        StartCoroutine(CoPopIn());
    }

    System.Collections.IEnumerator CoPopIn()
    {
        const float dur = 0.22f;
        Vector2 to = _panelBaseAnchored;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = 1f - (1f - k) * (1f - k);   // EaseOut
            _panel.anchoredPosition = Vector2.Lerp(PanelFromPos, to, e);
            if (_panelCanvasGroup != null) _panelCanvasGroup.alpha = k;
            yield return null;
        }
        _panel.anchoredPosition = to;
        if (_panelCanvasGroup != null) _panelCanvasGroup.alpha = 1f;
    }

    /// <summary>关闭收场：面板朝左侧悬赏 icon 方向缩回 + 淡出，再隐藏节点（主人拍板「关闭又回到图标的动效」）。</summary>
    System.Collections.IEnumerator CoPopOut()
    {
        const float dur = 0.16f;
        Vector2 from = _panel != null ? _panel.anchoredPosition : _panelBaseAnchored;
        float a0 = _panelCanvasGroup != null ? _panelCanvasGroup.alpha : 1f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = k * k;   // EaseIn：起步慢、越收越快（朝图标加速收回）
            if (_panel != null) _panel.anchoredPosition = Vector2.Lerp(from, PanelFromPos, e);
            if (_panelCanvasGroup != null) _panelCanvasGroup.alpha = Mathf.Lerp(a0, 0f, k);
            yield return null;
        }
        _closing = false;
        if (_panel != null) _panel.anchoredPosition = _panelBaseAnchored;
        if (_panelCanvasGroup != null) _panelCanvasGroup.alpha = 1f;
        gameObject.SetActive(false);
    }

    void Update()
    {
        // 入场告知 5 秒不操作自动关（只读回顾不自动关）
        if (_autoCloseAt > 0f && Time.unscaledTime >= _autoCloseAt)
        {
            _autoCloseAt = -1f;
            if (!_readOnly && BattleManager.Instance != null)
                BattleManager.Instance.BountyConfirmBriefing();
            Hide();
        }
    }

    void RefreshTexts(BountyHudSnapshot snap)
    {
        // 【2026-12-29 主人拍板】终态（Completed/Expired）点开回顾：整体已被 Dim 压暗，
        // 标题直接换成「完成/结束」字，不再显示入场的「悬赏狂潮」。
        switch (snap.Phase)
        {
            case BountyPhase.Completed:
                _titleText.text = snap.Fast ? "神速悬赏完成！" : "悬赏完成！";
                break;
            case BountyPhase.Expired:
                _titleText.text = "悬赏结束";
                break;
            default:
                _titleText.text = "悬赏狂潮";
                break;
        }

        _taskText.text = $"击杀 金币鼠群 ×{snap.ConfiguredCount}";
        _timeText.text = $"限时 {snap.ConfiguredTimeLimitSec} 秒";
        _rewardText.text = $"每只 {snap.ConfiguredGoldEach} 金币\n神速额外 +50%";
    }

    static void AddOutline(Text t, Color color, Vector2 distance)
    {
        var outline = t.gameObject.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = distance;
    }

    static Text CreateText(Transform parent, string name, string content, int size,
        TextAnchor align, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;

        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.font = GameFonts.GetChinese();
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.supportRichText = true;
        return t;
    }

    // ---------------------------------------------------------------- 贴图（meta textureType=0 兜底）

    static Sprite LoadPanelSprite()
    {
        if (_panelSprite != null) return _panelSprite;
        _panelSprite = Resources.Load<Sprite>(ResourcePanel);
        if (_panelSprite == null) _panelSprite = SpriteFromTexture(ResourcePanel);
        if (_panelSprite == null)
            Debug.LogWarning("[BattleBountyBriefPanel] 悬赏界面.png 加载失败，弹窗面板将无底图（文本与按钮不受影响）。");
        return _panelSprite;
    }

    static Sprite LoadIconSprite()
    {
        if (_iconSprite != null) return _iconSprite;
        _iconSprite = Resources.Load<Sprite>(ResourceIcon);
        if (_iconSprite == null) _iconSprite = SpriteFromTexture(ResourceIcon);
        if (_iconSprite == null && !_iconMissingLogged)
        {
            _iconMissingLogged = true;
            Debug.LogWarning("[BattleBountyBriefPanel] 悬赏icon.png 加载失败，悬赏 icon 不显示（弹窗与功能不受影响）。");
        }
        return _iconSprite;
    }

    static Sprite SpriteFromTexture(string resourcePath)
    {
        var tex = Resources.Load<Texture2D>(resourcePath);
        if (tex == null) return null;
        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }
}
