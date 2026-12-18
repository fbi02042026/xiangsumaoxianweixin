using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主线「悬赏狂潮」战斗 HUD（2026-12-18，M1）。
/// 运行时在现有 BattleUI 下代码构建：右上悬赏条（标题 / k/N / 倒计时 / 赏金行，末段红色脉冲）
/// + 客串悬赏怪头顶金币标记（世界坐标跟随）。
/// 铁律：不新建独立 Canvas 体系（作为 BattleUI 子节点随其摄像机模式适配）、不改任何 prefab/现有节点位置、
/// 不依赖 Inspector 拖引用；非悬赏关 Instance 不会被创建（Push 不可见快照直接返回）。
/// </summary>
public class BattleBountyHud : MonoBehaviour
{
    public static BattleBountyHud Instance { get; private set; }

    const int MarkerPoolSize = 4;
    // 悬赏条相对画布右上角的位置（720×1280 设计口径；位于右上「下一波」条 y=-160 下方，不移动旧节点）
    const float PanelRightInset = 24f;
    const float PanelTopOffset = -238f;
    static readonly Vector2 PanelSize = new Vector2(330f, 128f);
    // 金币标记相对怪原点（脚底）的头顶高度（世界单位；Play 后若有偏差只调这一个常量）
    const float MarkerHeadHeight = 1.85f;
    const float TerminalHoldSeconds = 1.4f;

    static readonly Color GoldColor = new Color(1f, 0.83f, 0.38f, 1f);
    static readonly Color GoldGreenColor = new Color(0.62f, 0.92f, 0.42f, 1f);
    static readonly Color DimColor = new Color(0.72f, 0.74f, 0.8f, 1f);
    static readonly Color DangerColor = new Color(1f, 0.30f, 0.24f, 1f);
    static readonly Color PanelBgColor = new Color(0.08f, 0.10f, 0.16f, 0.82f);

    RectTransform _panel;
    Text _titleText;
    Text _countText;
    Text _timerText;
    Text _goldText;

    RectTransform _markerLayer;
    readonly List<RectTransform> _markers = new List<RectTransform>(MarkerPoolSize);
    Sprite _goldIcon;
    bool _iconMissingLogged;

    BountyPhase _phase = BountyPhase.Off;
    int _remainSeconds;
    float _pulseSeconds = 10f;

    float _terminalHideAt = -1f;
    bool _terminalHidden;
    bool _built;

    // ---------------------------------------------------------------- 门面

    /// <summary>director 每帧推快照；Instance 尚不存在时，只有可见快照才懒创建（非悬赏关零 UI）。</summary>
    public static void Push(BountyHudSnapshot snap)
    {
        var hud = Instance;
        if (hud == null)
        {
            if (!snap.Visible) return;
            hud = EnsureOn(BattleUI.Instance != null ? BattleUI.Instance.transform : null);
            if (hud == null) return;
        }
        hud.Apply(snap);
    }

    /// <summary>run 结束/回城时强制隐藏（节点保留复用，与 BattleSideHud 同策略）。</summary>
    public static void Dismiss()
    {
        if (Instance != null)
            Instance.HideImmediate();
    }

    public static BattleBountyHud EnsureOn(Transform battleUiRoot)
    {
        if (battleUiRoot == null) return Instance;

        var existing = Instance != null ? Instance : battleUiRoot.GetComponentInChildren<BattleBountyHud>(true);
        if (existing != null)
        {
            Instance = existing;
            if (!existing._built) existing.Build();
            return existing;
        }

        var go = new GameObject("BattleBountyHud", typeof(RectTransform));
        go.transform.SetParent(battleUiRoot, false);
        go.transform.SetAsLastSibling();
        var hud = go.AddComponent<BattleBountyHud>();
        hud.Build();
        return hud;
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

        BuildPanel(root);
        BuildMarkerLayer(root);

        // 与 BattleSideHud 同 sorting 层、略高 2 档：盖在战斗 HUD 之上，仍低于抽奖/结算弹窗
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = GameConfig.UiSort.BattleSideHudOrder + 2;
        // 不挂 GraphicRaycaster、所有 Graphic raycastTarget=false：悬赏 HUD 纯展示，绝不挡战斗输入。

        GameFonts.ApplyToHierarchy(gameObject);
        HideImmediate();
    }

    void BuildPanel(RectTransform root)
    {
        var panelGo = new GameObject("BountyPanel", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(root, false);
        _panel = panelGo.GetComponent<RectTransform>();
        _panel.anchorMin = new Vector2(1f, 1f);
        _panel.anchorMax = new Vector2(1f, 1f);
        _panel.pivot = new Vector2(1f, 1f);
        _panel.anchoredPosition = new Vector2(-PanelRightInset, PanelTopOffset);
        _panel.sizeDelta = PanelSize;

        var bg = panelGo.GetComponent<Image>();
        bg.color = PanelBgColor;
        bg.raycastTarget = false;

        // 顶部金色细线（纯代码 Image，不依赖额外贴图）
        var lineGo = new GameObject("GoldLine", typeof(RectTransform), typeof(Image));
        lineGo.transform.SetParent(_panel, false);
        var lineRt = (RectTransform)lineGo.transform;
        lineRt.anchorMin = new Vector2(0f, 1f);
        lineRt.anchorMax = new Vector2(1f, 1f);
        lineRt.pivot = new Vector2(0.5f, 1f);
        lineRt.anchoredPosition = new Vector2(0f, -8f);
        lineRt.sizeDelta = new Vector2(-28f, 3f);
        var lineImg = lineGo.GetComponent<Image>();
        lineImg.color = GoldColor;
        lineImg.raycastTarget = false;

        _titleText = CreateText(_panel, "BountyTitle", "悬赏", 24, TextAnchor.MiddleCenter,
            new Vector2(0f, -24f), new Vector2(310f, 28f));
        _titleText.color = GoldColor;
        _titleText.fontStyle = FontStyle.Bold;

        _countText = CreateText(_panel, "BountyCount", "0/3", 36, TextAnchor.MiddleLeft,
            new Vector2(-145f, -66f), new Vector2(120f, 46f));
        _countText.color = Color.white;

        _timerText = CreateText(_panel, "BountyTimer", "75s", 36, TextAnchor.MiddleRight,
            new Vector2(140f, -66f), new Vector2(150f, 46f));
        _timerText.color = Color.white;

        _goldText = CreateText(_panel, "BountyGold", "", 22, TextAnchor.MiddleCenter,
            new Vector2(0f, -112f), new Vector2(312f, 26f));
        _goldText.color = GoldColor;
    }

    void BuildMarkerLayer(RectTransform root)
    {
        var layerGo = new GameObject("BountyMarkerLayer", typeof(RectTransform));
        layerGo.transform.SetParent(root, false);
        _markerLayer = (RectTransform)layerGo.transform;
        _markerLayer.anchorMin = Vector2.zero;
        _markerLayer.anchorMax = Vector2.one;
        _markerLayer.offsetMin = Vector2.zero;
        _markerLayer.offsetMax = Vector2.zero;

        _goldIcon = CommonIconSprites.Load("icon_gold");
        if (_goldIcon == null)
            Debug.LogWarning("[BattleBountyHud] icon_gold 加载失败，悬赏怪头顶标记不显示（悬赏条与功能不受影响）。");

        for (int i = 0; i < MarkerPoolSize; i++)
        {
            var markerGo = new GameObject("GoldMarker_" + i, typeof(RectTransform), typeof(Image));
            markerGo.transform.SetParent(_markerLayer, false);
            var rt = (RectTransform)markerGo.transform;
            rt.sizeDelta = new Vector2(30f, 30f);
            var img = markerGo.GetComponent<Image>();
            img.sprite = _goldIcon;
            img.preserveAspect = true;
            img.raycastTarget = false;
            markerGo.SetActive(false);
            _markers.Add(rt);
        }
    }

    static Text CreateText(Transform parent, string name, string content, int size,
        TextAnchor align, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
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

    // ---------------------------------------------------------------- 数据刷新

    void Apply(BountyHudSnapshot snap)
    {
        if (!_built) Build();

        if (!snap.Visible)
        {
            HideImmediate();
            return;
        }

        // 终态自动隐藏后，director 每帧仍推同一终态快照：不要把已隐藏的条重新点亮
        if (IsTerminal(snap.Phase) && _terminalHidden)
            return;

        gameObject.SetActive(true);
        _panel.gameObject.SetActive(true);
        _phase = snap.Phase;
        _remainSeconds = snap.RemainingSeconds;
        _pulseSeconds = snap.LastPulseSeconds > 0f ? snap.LastPulseSeconds : 10f;

        switch (snap.Phase)
        {
            case BountyPhase.Active:
                _terminalHidden = false;
                _terminalHideAt = -1f;
                _titleText.text = snap.Title;
                _titleText.color = GoldColor;
                _countText.text = snap.Total > 1 ? $"{snap.Killed}/{snap.Total}" : "悬赏目标";
                _countText.color = Color.white;
                _timerText.text = $"{Mathf.Max(0, snap.RemainingSeconds)}s";
                _timerText.color = Color.white;
                _timerText.rectTransform.localScale = Vector3.one;
                _goldText.text = snap.GoldEach > 0
                    ? $"每只 {snap.GoldEach} 金 · 已得 {snap.GoldEarned}"
                    : $"已得 {snap.GoldEarned} 金";
                _goldText.color = GoldColor;
                break;

            case BountyPhase.Completed:
                _titleText.text = snap.Title;
                _titleText.color = snap.Fast ? GoldGreenColor : GoldColor;
                _countText.text = $"{snap.Killed}/{snap.Total}";
                _countText.color = GoldGreenColor;
                _timerText.text = "完成";
                _timerText.color = GoldGreenColor;
                _timerText.rectTransform.localScale = Vector3.one;
                _goldText.text = $"悬赏赏金 +{snap.GoldEarned}";
                _goldText.color = GoldGreenColor;
                ScheduleTerminalHide();
                break;

            case BountyPhase.Expired:
                _titleText.text = snap.Title;
                _titleText.color = DimColor;
                _countText.text = $"{snap.Killed}/{snap.Total}";
                _countText.color = DimColor;
                _timerText.text = "结束";
                _timerText.color = DimColor;
                _timerText.rectTransform.localScale = Vector3.one;
                _goldText.text = snap.GoldEarned > 0 ? $"已得 {snap.GoldEarned} 金" : "猎物逃走了";
                _goldText.color = DimColor;
                ScheduleTerminalHide();
                break;
        }
    }

    static bool IsTerminal(BountyPhase p)
    {
        return p == BountyPhase.Completed || p == BountyPhase.Expired;
    }

    void ScheduleTerminalHide()
    {
        // 同一终态只排一次隐藏计时；重复推送不续命
        if (_terminalHideAt < 0f && !_terminalHidden)
            _terminalHideAt = Time.unscaledTime + TerminalHoldSeconds;
    }

    void HideImmediate()
    {
        _terminalHideAt = -1f;
        _terminalHidden = false;
        _phase = BountyPhase.Off;
        if (_panel != null) _panel.gameObject.SetActive(false);
        for (int i = 0; i < _markers.Count; i++)
        {
            if (_markers[i] != null) _markers[i].gameObject.SetActive(false);
        }
    }

    void Update()
    {
        // 终态停留约 1.4s 后自动收起（unscaled：顿帧/暂停也能完成收尾）
        if (_terminalHideAt > 0f && Time.unscaledTime >= _terminalHideAt)
        {
            _terminalHideAt = -1f;
            _terminalHidden = true;
            if (_panel != null) _panel.gameObject.SetActive(false);
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null) _markers[i].gameObject.SetActive(false);
            }
            return;
        }

        // 末段倒计时红色脉冲（仅 Active；用 unscaled 时间做动画，暂停时脉冲停在当前相位也无妨）
        if (_phase == BountyPhase.Active && _timerText != null)
        {
            bool danger = _remainSeconds <= _pulseSeconds && _remainSeconds > 0;
            if (danger)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f);
                _timerText.color = Color.Lerp(Color.white, DangerColor, 0.35f + 0.65f * pulse);
                _timerText.rectTransform.localScale = Vector3.one * (1f + 0.12f * pulse);
            }
            else
            {
                _timerText.color = Color.white;
                _timerText.rectTransform.localScale = Vector3.one;
            }
        }
    }

    // ---------------------------------------------------------------- 头顶金币标记跟随

    void LateUpdate()
    {
        if (_markerLayer == null) return;

        // 金币图标加载失败时不激活 marker（Image 无 sprite 会渲染成白块），悬赏条本身不受影响
        if (_goldIcon == null)
        {
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null && _markers[i].gameObject.activeSelf)
                    _markers[i].gameObject.SetActive(false);
            }
            return;
        }

        // 只在 Active 悬赏条可见时显示标记；终态/隐藏态全部收起
        bool show = _phase == BountyPhase.Active && _panel != null && _panel.gameObject.activeSelf;
        if (!show)
        {
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null && _markers[i].gameObject.activeSelf)
                    _markers[i].gameObject.SetActive(false);
            }
            return;
        }

        Canvas rootCanvas = GetComponentInParent<Canvas>();
        if (rootCanvas != null && rootCanvas.rootCanvas != null)
            rootCanvas = rootCanvas.rootCanvas;
        Camera cam = null;
        if (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            cam = rootCanvas.worldCamera;
        if (cam == null)
            cam = Camera.main;

        var bm = BattleManager.Instance;
        int markerIdx = 0;

        if (bm != null)
        {
            var list = bm.monsters;
            for (int i = 0; i < list.Count && markerIdx < MarkerPoolSize; i++)
            {
                if (!(list[i] is Monster m)) continue;
                if (!m.IsBountyExtra || m.isDead) continue;

                RectTransform marker = _markers[markerIdx];
                marker.gameObject.SetActive(true);

                Vector3 world = m.transform.position + Vector3.up * MarkerHeadHeight;
                Vector3 screen = cam != null ? cam.WorldToScreenPoint(world) : RectTransformUtility.WorldToScreenPoint(null, world);

                // 相机背后（z<0）不显示
                if (cam != null && screen.z < 0f)
                {
                    marker.gameObject.SetActive(false);
                    markerIdx++;
                    continue;
                }

                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _markerLayer, screen, cam, out Vector2 localPos);

                // 轻微上下浮动，金币标更像「挂」在头上
                float bob = Mathf.Sin(Time.unscaledTime * 5f + markerIdx * 1.7f) * 4f;
                marker.anchoredPosition = localPos + new Vector2(0f, bob);
                markerIdx++;
            }
        }

        for (int i = markerIdx; i < _markers.Count; i++)
        {
            if (_markers[i] != null && _markers[i].gameObject.activeSelf)
                _markers[i].gameObject.SetActive(false);
        }
    }
}
