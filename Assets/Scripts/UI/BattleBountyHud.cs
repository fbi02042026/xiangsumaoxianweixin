using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主线「悬赏狂潮」战斗 HUD（2026-12-19，未完成①：左侧悬赏 icon + 倒计时 + 头顶金币 marker）。
/// 运行时在现有 BattleUI 下代码构建：左侧悬赏 icon（可点击重开入场弹窗，只读）+ 剩余秒数（末段红色脉冲）
/// + 客串悬赏怪头顶金币标记（世界坐标跟随）。
/// 入场告知弹窗由 <see cref="BattleBountyBriefPanel"/> 独立承担（Armed 时拉起）。
/// 铁律：不新建独立 Canvas 体系（作为 BattleUI 子节点随其摄像机模式适配）、不改任何 prefab/现有节点位置、
/// 不依赖 Inspector 拖引用；非悬赏关 Instance 不会被创建（Push 不可见快照直接返回）。
/// </summary>
public class BattleBountyHud : MonoBehaviour
{
    public static BattleBountyHud Instance { get; private set; }

    const int MarkerPoolSize = 4;
    // 左侧悬赏 icon 位置（720×1280 设计口径）。
    // 【2026-12-30 主人报「悬赏图标和怪的介绍重叠了」】AffixMonsterNoticeUI 左缘槽占 x 10~98，
    // 原 IconPosX=24（icon 24~120）与词条怪头像/黄感叹号叠在一起；该场景下右移至 112 留出 14px 间隔。
    // 【2026-12-31 主人报「悬赏图标没有靠边」】无词条怪介绍槽时贴左缘（24），有槽时才让位到 112；
    // 倒计时随 icon 根节点平移（相对偏移固定，左沿恒与 icon 对齐）。
    const float IconPosXEdge = 24f;
    const float IconPosXShifted = 112f;
    const float IconTimerOffsetX = 80f;   // 宽 160 的 Text 以顶中为轴，左沿 = icon 左沿
    const float IconPosY = -300f;
    const float IconSize = 96f;
    const float IconTimerPosY = -404f;   // 相对 icon 根节点的纵向偏移
    // 金币标记相对怪原点（脚底）的头顶高度（世界单位；Play 后若有偏差只调这一个常量）
    const float MarkerHeadHeight = 1.85f;
    const float TerminalHoldSeconds = 1.4f;

    static readonly Color GoldColor = new Color(1f, 0.83f, 0.38f, 1f);
    static readonly Color GoldGreenColor = new Color(0.62f, 0.92f, 0.42f, 1f);
    static readonly Color DimColor = new Color(0.72f, 0.74f, 0.8f, 1f);
    static readonly Color DangerColor = new Color(1f, 0.30f, 0.24f, 1f);

    RectTransform _markerLayer;
    readonly List<RectTransform> _markers = new List<RectTransform>(MarkerPoolSize);
    Sprite _goldIcon;
    bool _iconMissingLogged;

    // 左侧 icon 子树（icon Button + 秒数 Text 同一父节点，便于整树显隐）
    RectTransform _iconRoot;
    Button _iconBtn;
    Text _iconTimerText;
    static Sprite _bountyIcon;   // 悬赏icon.png（LoadSprite 兜底，static 缓存）
    static bool _bountyIconMissingLogged;

    BountyHudSnapshot _lastSnap;   // icon 点击重开弹窗用（只读回顾）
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

        BuildMarkerLayer(root);
        BuildLeftIcon(root);

        // 与 BattleSideHud 同 sorting 层、略高 2 档：盖在战斗 HUD 之上，仍低于抽奖/结算弹窗
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = GameConfig.UiSort.BattleSideHudOrder + 2;
        // icon Button 的 Image raycastTarget=true（点击重开弹窗），其余 Graphic 全部 false：
        // 纯展示不挡战斗输入，仅左侧 icon 一处吃点击。
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        GameFonts.ApplyToHierarchy(gameObject.transform);
        HideImmediate();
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
            Debug.LogWarning("[BattleBountyHud] icon_gold 加载失败，悬赏怪头顶标记不显示（悬赏 icon 与功能不受影响）。");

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

    void BuildLeftIcon(RectTransform root)
    {
        var iconRootGo = new GameObject("BountyIconRoot", typeof(RectTransform));
        iconRootGo.transform.SetParent(root, false);
        _iconRoot = (RectTransform)iconRootGo.transform;
        _iconRoot.anchorMin = new Vector2(0f, 1f);
        _iconRoot.anchorMax = new Vector2(0f, 1f);
        _iconRoot.pivot = new Vector2(0f, 1f);
        _iconRoot.anchoredPosition = new Vector2(IconPosXEdge, IconPosY);
        SyncIconEdge();

        // icon Button：悬赏icon.png（LoadSprite 兜底，static 缓存）；点击以只读口径重开入场弹窗
        var btnGo = new GameObject("BountyIconBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(_iconRoot, false);
        var btnRt = (RectTransform)btnGo.transform;
        btnRt.anchorMin = new Vector2(0f, 0f);
        btnRt.anchorMax = new Vector2(0f, 0f);
        btnRt.pivot = new Vector2(0f, 0f);
        btnRt.anchoredPosition = Vector2.zero;
        btnRt.sizeDelta = new Vector2(IconSize, IconSize);

        var img = btnGo.GetComponent<Image>();
        img.sprite = LoadBountyIcon();
        img.preserveAspect = true;
        img.raycastTarget = true;

        _iconBtn = btnGo.GetComponent<Button>();
        _iconBtn.onClick.AddListener(() =>
        {
            // Active 期间重开只读回顾：倒计时不受影响（BattleBountyBriefPanel.Show readOnly=true）
            BattleBountyBriefPanel.Show(_lastSnap, true);
        });

        // icon 下方秒数 Text（白色 36 粗体 + 黑描边，显示剩余整数秒；末 _pulseSeconds 秒内红色脉冲）
        _iconTimerText = CreateText(_iconRoot, "BountyIconTimer", "", 36, TextAnchor.MiddleLeft,
            new Vector2(IconTimerOffsetX, IconTimerPosY - IconPosY), new Vector2(160f, 48f));
        _iconTimerText.fontStyle = FontStyle.Bold;
        _iconTimerText.color = Color.white;
        var timerOutline = _iconTimerText.gameObject.AddComponent<Outline>();
        timerOutline.effectColor = Color.black;
        timerOutline.effectDistance = new Vector2(2f, -2f);
    }

    static Sprite LoadBountyIcon()
    {
        if (_bountyIcon != null) return _bountyIcon;
        _bountyIcon = Resources.Load<Sprite>("UI/Battle/Bounty/悬赏icon");
        if (_bountyIcon == null)
        {
            var tex = Resources.Load<Texture2D>("UI/Battle/Bounty/悬赏icon");
            if (tex != null)
                _bountyIcon = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        if (_bountyIcon == null && !_bountyIconMissingLogged)
        {
            _bountyIconMissingLogged = true;
            Debug.LogWarning("[BattleBountyHud] 悬赏icon.png 加载失败，左侧悬赏 icon 不显示（头顶标记与功能不受影响）。");
        }
        return _bountyIcon;
    }

    /// <summary>无词条怪介绍槽时贴左缘，有槽时右移让位（倒计时随根节点一起平移）。</summary>
    void SyncIconEdge()
    {
        if (_iconRoot == null) return;
        float x = AffixMonsterNoticeUI.HasActiveNotice ? IconPosXShifted : IconPosXEdge;
        var pos = _iconRoot.anchoredPosition;
        if (Mathf.Abs(pos.x - x) > 0.01f)
            _iconRoot.anchoredPosition = new Vector2(x, pos.y);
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

        _lastSnap = snap;

        if (!snap.Visible)
        {
            HideImmediate();
            return;
        }

        // 终态自动隐藏后，director 每帧仍推同一终态快照：不要把已隐藏的 icon 重新点亮
        if (IsTerminal(snap.Phase) && _terminalHidden)
            return;

        gameObject.SetActive(true);
        SyncIconEdge();
        _phase = snap.Phase;
        _remainSeconds = snap.RemainingSeconds;
        _pulseSeconds = snap.LastPulseSeconds > 0f ? snap.LastPulseSeconds : 10f;

        switch (snap.Phase)
        {
            case BountyPhase.Armed:
                // 左侧 icon 保持可见（主人拍板：弹窗从左侧 icon 弹出/弹回，icon 必须一直在）；
                // 倒计时数字此时不显示（钟还没走）
                _terminalHidden = false;
                _terminalHideAt = -1f;
                if (_iconRoot != null) _iconRoot.gameObject.SetActive(true);
                if (_iconTimerText != null) _iconTimerText.text = "";
                break;

            case BountyPhase.Active:
                _terminalHidden = false;
                _terminalHideAt = -1f;
                if (_iconRoot != null) _iconRoot.gameObject.SetActive(true);
                if (_iconTimerText != null)
                    _iconTimerText.text = $"{Mathf.Max(0, snap.RemainingSeconds)}s";
                break;

            case BountyPhase.Completed:
            case BountyPhase.Expired:
                // 【2026-12-29 主人拍板】终态 icon 永不消失：玩家可随时点开回顾（整体变暗 + 完成/结束字），
                // 不再 1.4s 自动收起；倒计时数字清掉（钟已停），只留 icon 本体。
                _terminalHidden = false;
                _terminalHideAt = -1f;
                if (_iconRoot != null) _iconRoot.gameObject.SetActive(true);
                if (_iconTimerText != null) _iconTimerText.text = "";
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
        if (_iconRoot != null) _iconRoot.gameObject.SetActive(false);
        for (int i = 0; i < _markers.Count; i++)
        {
            if (_markers[i] != null) _markers[i].gameObject.SetActive(false);
        }
        // 收起可能还开着的入场/回顾弹窗
        BattleBountyBriefPanel.Hide();
    }

    void Update()
    {
        // 终态停留约 1.4s 后自动收起（unscaled：顿帧/暂停也能完成收尾）
        if (_terminalHideAt > 0f && Time.unscaledTime >= _terminalHideAt)
        {
            _terminalHideAt = -1f;
            _terminalHidden = true;
            if (_iconRoot != null) _iconRoot.gameObject.SetActive(false);
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null) _markers[i].gameObject.SetActive(false);
            }
            return;
        }

        SyncIconEdge();

        // 末段倒计时红色脉冲（仅 Active；用 unscaled 时间做动画，暂停时脉冲停在当前相位也无妨）
        if (_phase == BountyPhase.Active && _iconTimerText != null)
        {
            bool danger = _remainSeconds <= _pulseSeconds && _remainSeconds > 0;
            if (danger)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f);
                _iconTimerText.color = Color.Lerp(Color.white, DangerColor, 0.35f + 0.65f * pulse);
                _iconTimerText.rectTransform.localScale = Vector3.one * (1f + 0.12f * pulse);
            }
            else
            {
                _iconTimerText.color = Color.white;
                _iconTimerText.rectTransform.localScale = Vector3.one;
            }
        }
    }

    // ---------------------------------------------------------------- 头顶金币标记跟随

    void LateUpdate()
    {
        if (_markerLayer == null) return;

        // 金币图标加载失败时不激活 marker（Image 无 sprite 会渲染成白块），悬赏 icon 本身不受影响
        if (_goldIcon == null)
        {
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null && _markers[i].gameObject.activeSelf)
                    _markers[i].gameObject.SetActive(false);
            }
            return;
        }

        // 只在 Active 时显示标记；终态/隐藏态全部收起
        bool show = _phase == BountyPhase.Active;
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
