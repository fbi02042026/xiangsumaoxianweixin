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
    }

    /// <summary>隐藏弹窗（节点保留复用，与 BattleBountyHud 同策略）。</summary>
    public static void Hide()
    {
        if (Instance != null)
            Instance.gameObject.SetActive(false);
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

        // 全屏 Dim：拦截点击（模态），防止弹窗背后误触战斗
        var dimGo = new GameObject("BriefDim", typeof(RectTransform), typeof(Image));
        dimGo.transform.SetParent(root, false);
        var dimRt = (RectTransform)dimGo.transform;
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = Vector2.zero;
        dimRt.offsetMax = Vector2.zero;
        var dimImg = dimGo.GetComponent<Image>();
        dimImg.color = DimColor;
        dimImg.raycastTarget = true;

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

        // 文本（自建 Text，与 BattleBountyHud.CreateText 同款）
        _titleText = CreateText(_panel, "BriefTitle", "悬赏狂潮", 30, TextAnchor.MiddleCenter,
            new Vector2(0f, -40f), new Vector2(560f, 40f));
        _titleText.color = GoldColor;
        _titleText.fontStyle = FontStyle.Bold;

        _taskText = CreateText(_panel, "BriefTask", "", 24, TextAnchor.MiddleCenter,
            new Vector2(0f, -120f), new Vector2(560f, 34f));
        _taskText.color = WhiteColor;

        _timeText = CreateText(_panel, "BriefTime", "", 24, TextAnchor.MiddleCenter,
            new Vector2(0f, -165f), new Vector2(560f, 34f));
        _timeText.color = WhiteColor;

        _rewardText = CreateText(_panel, "BriefReward", "", 20, TextAnchor.MiddleCenter,
            new Vector2(0f, -215f), new Vector2(560f, 30f));
        _rewardText.color = GoldColor;

        // 底部按钮：深色半透底 + 金字；构建时先建「确 定」，Show 时按 readOnly 改字
        var btnGo = new GameObject("BriefConfirmBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(_panel, false);
        var btnRt = (RectTransform)btnGo.transform;
        btnRt.anchorMin = new Vector2(0.5f, 0.5f);
        btnRt.anchorMax = new Vector2(0.5f, 0.5f);
        btnRt.pivot = new Vector2(0.5f, 0.5f);
        btnRt.anchoredPosition = new Vector2(0f, -235f);
        btnRt.sizeDelta = new Vector2(200f, 56f);
        var btnImg = btnGo.GetComponent<Image>();
        btnImg.color = ButtonBgColor;
        btnImg.raycastTarget = true;

        var btn = btnGo.GetComponent<Button>();
        btn.onClick.AddListener(() =>
        {
            if (_readOnly)
            {
                Hide();
            }
            else
            {
                if (BattleManager.Instance != null)
                    BattleManager.Instance.BountyConfirmBriefing();
                Hide();
            }
        });

        _confirmText = CreateText(btnRt, "BriefConfirmText", "确 定", 24, TextAnchor.MiddleCenter,
            Vector2.zero, new Vector2(200f, 56f));
        _confirmText.color = GoldColor;
        _confirmText.fontStyle = FontStyle.Bold;

        // 独立 Canvas：排序取战斗弹窗段 300~375 内的 340，无冲突——
        // 高于 HUD / 技槽 / 抽奖面板，低于结算（365）；overrideSorting 保证压住 BattleUI 根画布
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = 340;
        // 模态射线拦截必需：Dim + 按钮靠它收 EventSystem 命中
        gameObject.AddComponent<GraphicRaycaster>();

        GameFonts.ApplyToHierarchy(gameObject.transform);
        gameObject.SetActive(false);
    }

    void RefreshTexts(BountyHudSnapshot snap)
    {
        _titleText.text = "悬赏狂潮";
        _taskText.text = $"击杀 金币鼠群 ×{snap.ConfiguredCount}";
        _timeText.text = $"限时 {snap.ConfiguredTimeLimitSec} 秒";
        _rewardText.text = $"每只 {snap.ConfiguredGoldEach} 金币 · 神速额外 +50%";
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
