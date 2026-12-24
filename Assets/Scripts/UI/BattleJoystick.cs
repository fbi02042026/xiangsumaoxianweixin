using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 战斗虚拟摇杆（<b>2026-12-24 主人拍板</b>：「放到下面面板」「当玩家操作的时候出现摇杆 松手摇杆消失」
/// 「可以点击技能 操作摇杆时不能误点技能」「有弹窗或者引导什么的时候摇杆要先屏蔽掉」）。
///
/// <para>布局口径：
/// <list type="bullet">
///   <item>挂在 <c>BackpackPanel</c>（下面板）下，触控区 = 面板<b>最底部空白带</b>（装备槽下沿以下，全宽 × 约 66 本地 px），
///     用面板内所有「可接射线」的子节点矩形实时量出，绝不压住技能槽 / 「自动」勾选 / 装备槽 / 佣兵头像 / 背包按钮。</item>
///   <item>浮现式：平时<b>整个摇杆视觉隐藏</b>（只留透明触控带）；手指在底部带按下才出现底座 + 摇杆，松手立刻消失。
///     触控带与技能栏/装备槽不相交，加上单指锁定（<c>_activePointerId</c>），操作摇杆时不会误点技能，点技能时不会误触摇杆。</item>
///   <item>嵌套 Canvas 固定 order=120：高于 BackpackPanel(100)/zhuangshi(110) 保证底座可见，
///     低于 BattlePopup(300)/SkillBar(301)/TutorialHint(302)，绝不压住技能与弹窗。</item>
///   <item>屏蔽时机（<see cref="IsBlockedByOverlay"/>）：非战斗中 / 冻场（UnitsCanAct=false）/ 抽奖整理 /
///     timeScale=0（设置弹窗、剧情暂停、三选一）/ 对话窗 / 头顶台词 / 硬引导 / 技能手动教学 / 点头像教学 /
///     各种战斗弹窗 / 背包抽屉打开 —— 一律先隐藏并释放手动移动；教学摇杆那一步是软引导，不受硬引导屏蔽。</item>
/// </list></para>
///
/// <para>行为口径：方向输入走 <c>Hero.SetManualMove</c> → 手动移动期间主角仍会打射程内怪（自动普攻）；
/// 松手走 <c>ClearManualMove</c> + <c>BeginAutoAcquireOnRelease</c>：勾了「自动」时短停顿后恢复自动追怪/推图；
/// 没勾「自动」（或未通关第 5 关、引导局）时继续原地站定 + 自动普攻，不自动走。佣兵始终自动打怪，与本摇杆无关。</para>
/// </summary>
public class BattleJoystick : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    public static BattleJoystick Instance { get; private set; }

    const string ArtRoot = "Assets/Art/UI/摇杆/";
    const string ResourcesPath = "UI/Joystick/";

    RectTransform _pad;
    RectTransform _stickBase;
    RectTransform _knob;
    CanvasGroup _group;
    CanvasGroup _stickGroup;
    Transform _gridContainer;
    bool _held;
    /// <summary>正在驱动摇杆的那根手指的 pointerId（与点击技能栏的另一根手指完全隔离）。</summary>
    int _activePointerId = int.MinValue;
    /// <summary>这一次的「按住」是手指给的（键盘让位，避免两边抢方向）。</summary>
    bool _pointerHeld;
    /// <summary>键盘（仅编辑器 WASD）是否正在驱动摇杆。字段不带 #if：ForceRelease 也要清它。</summary>
    bool _keyDriving;
    /// <summary>按下点在触控带内的本地坐标：方向增量相对它算（底座视觉会被上移避开屏幕底边，不拿底座中心当零点）。</summary>
    Vector2 _pressLocal;
    public bool IsHeld => _held;

    /// <summary>摇杆触控区（引导手指滑动的手势区域）。</summary>
    public RectTransform PadArea => _pad;

    const float MaxRadius = 60f;
    const float DeadZone = 6f;
    const float StickSize = 150f;
    const float KnobSize = 72f;
    const float ActiveAlpha = 0.88f;
    const int JoystickSortOrder = 120;   // > BackpackPanel(100)/zhuangshi(110)，< BattlePopup(300)/SkillBar(301)

    // 触控区缓存：尺寸/位置变化才写 transform，避免每帧把 Canvas 标脏。
    Vector2 _appliedPadPos;
    Vector2 _appliedPadSize;
    bool _padRectApplied;
    // 底部空白带高度缓存（每 2 秒或面板尺寸变化时重算，避免每帧扫子节点 Graphic）
    float _bandH;
    float _bandParentW;
    float _bandParentH;
    float _bandCacheAt;

    /// <summary>进场预览（保留接口兼容旧调用）：平时隐藏，这里只保证不露出来。</summary>
    public void BeginIntroPreview()
    {
        if (!_held) HideStickVisual();
    }

    Vector2 ResolveIdlePos()
    {
        float baseY = MaxRadius + KnobSize * 0.5f + 4f;
        if (_pad == null) return new Vector2(StickSize * 0.5f, baseY);
        return new Vector2(_pad.rect.width * 0.5f, baseY);
    }

    public static BattleJoystick EnsureOn(Transform battleUiRoot)
    {
        if (Instance != null)
        {
            Instance.ReattachIfNeeded(battleUiRoot);
            Instance.SyncPadRect(true);
            Instance.RaiseAbovePanel();
            Instance.EnsureOverlayCanvas();
            return Instance;
        }
        if (battleUiRoot == null) return null;

        // 【2026-12-24】挂在下面板 BackpackPanel 内（找不到才回退到传入根节点）。
        Transform parent = ResolvePanelParent(battleUiRoot);

        var go = new GameObject("BattleJoystick", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        go.transform.SetParent(parent, false);
        var pad = go.GetComponent<RectTransform>();
        pad.anchorMin = Vector2.zero;
        pad.anchorMax = Vector2.zero;
        pad.pivot = Vector2.zero;
        pad.anchoredPosition = Vector2.zero;
        pad.sizeDelta = new Vector2(200f, 60f);

        var img = go.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f);   // 全透明纯接射线，不压暗面板
        img.raycastTarget = true;

        var joy = go.AddComponent<BattleJoystick>();
        joy._pad = pad;
        joy._group = go.GetComponent<CanvasGroup>();
        joy._gridContainer = FindDeep(parent, "GridContainer");
        joy.BuildKnob(go.transform);
        joy.EnsureOverlayCanvas();
        joy.RaiseAbovePanel();
        joy.SyncPadRect(true);
        joy.ResetStickIdle();
        joy.SetGroupVisible(false);
        return joy;
    }

    /// <summary>摇杆宿主 = 下面板 BackpackPanel；没有则退回传入根节点。</summary>
    static Transform ResolvePanelParent(Transform battleUiRoot)
    {
        var panel = FindDeep(battleUiRoot, "BackpackPanel");
        return panel != null ? panel : battleUiRoot;
    }

    /// <summary>若面板被重建/换父，把摇杆重新挂回下面板并重新找背包抽屉。</summary>
    void ReattachIfNeeded(Transform battleUiRoot)
    {
        var parent = ResolvePanelParent(battleUiRoot);
        if (parent == null || _pad == null) return;
        if (_pad.parent != parent)
        {
            _pad.SetParent(parent, false);
            _gridContainer = FindDeep(parent, "GridContainer");
            SyncPadRect(true);
        }
        else if (_gridContainer == null)
        {
            _gridContainer = FindDeep(parent, "GridContainer");
        }
    }

    /// <summary>
    /// 摇杆嵌套 Canvas：order 固定 <see cref="JoystickSortOrder"/>(120)，自带 GraphicRaycaster。
    /// 高于下面板(100)/zhuangshi(110) 让底座压在装备槽之上可见；低于 SkillBar(301)/TutorialHint(302) 绝不挡技能与引导。
    /// </summary>
    void EnsureOverlayCanvas()
    {
        // 团结引擎：未激活对象上 AddComponent<Canvas> 原生侧未建好，set_overrideSorting 会抛
        // MissingComponentException（见 MercJoinBannerUI / BattleBossHpBar 实录）→ 等激活后 TickAutoVisibility 再补。
        if (!gameObject.activeInHierarchy) return;

        Canvas parentCanvas = null;
        for (var p = transform.parent; p != null; p = p.parent)
        {
            var c = p.GetComponent<Canvas>();
            if (c != null) { parentCanvas = c; break; }
        }

        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        canvas.overrideSorting = true;
        if (parentCanvas != null) canvas.sortingLayerName = parentCanvas.sortingLayerName;
        // 【2026-12-24】嵌套 overrideSorting Canvas 必须显式带 worldCamera（与 BattleEntryDraftPanel.Flow /
        // BattleResultScreen 同口径）：全 UI 走 Screen Space - Camera，worldCamera 为空时 GraphicRaycaster
        // 会按 Overlay 口径算屏幕坐标 → 底部带点不中 / 点偏。
        var uiCam = parentCanvas != null && parentCanvas.worldCamera != null
            ? parentCanvas.worldCamera
            : UICanvasSetup.ResolveUiCamera();
        if (uiCam != null && canvas.worldCamera != uiCam) canvas.worldCamera = uiCam;
        if (canvas.sortingOrder != JoystickSortOrder)
            canvas.sortingOrder = JoystickSortOrder;
    }

    /// <summary>坐标换算用的相机：优先指针事件自带的相机，退回嵌套 Canvas 相机 / 全局 UI 相机。</summary>
    Camera ResolveEventCamera(PointerEventData eventData)
    {
        if (eventData != null && eventData.pressEventCamera != null) return eventData.pressEventCamera;
        var c = GetComponent<Canvas>();
        if (c != null && c.worldCamera != null) return c.worldCamera;
        return UICanvasSetup.ResolveUiCamera();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (_group == null) _group = GetComponent<CanvasGroup>();
        if (_pad == null) _pad = GetComponent<RectTransform>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Hero.Instance?.ClearManualMove();
    }

    void OnDisable()
    {
        if (_held || _keyDriving)
            ForceRelease(false);
    }

    void BuildKnob(Transform parent)
    {
        var baseGo = new GameObject("StickBase", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        baseGo.transform.SetParent(parent, false);
        _stickBase = baseGo.GetComponent<RectTransform>();
        // 以 pad 左下角为锚（pad pivot=(0,0)），anchoredPosition 即底座中心相对 pad 左下角的本地坐标
        _stickBase.anchorMin = Vector2.zero;
        _stickBase.anchorMax = Vector2.zero;
        _stickBase.pivot = new Vector2(0.5f, 0.5f);
        _stickBase.sizeDelta = new Vector2(StickSize, StickSize);
        _stickBase.anchoredPosition = ResolveIdlePos();
        var baseImg = baseGo.GetComponent<Image>();
        baseImg.raycastTarget = false;
        ApplyJoystickSprite(baseImg, "di", new Color(0.1f, 0.12f, 0.16f, 0.45f));
        _stickGroup = baseGo.GetComponent<CanvasGroup>();
        _stickGroup.blocksRaycasts = false;
        _stickGroup.interactable = false;
        _stickGroup.alpha = 0f;   // 浮现式：平时隐藏，按下才出现

        var knobGo = new GameObject("StickKnob", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        knobGo.transform.SetParent(baseGo.transform, false);
        _knob = knobGo.GetComponent<RectTransform>();
        _knob.anchorMin = new Vector2(0.5f, 0.5f);
        _knob.anchorMax = new Vector2(0.5f, 0.5f);
        _knob.pivot = new Vector2(0.5f, 0.5f);
        _knob.sizeDelta = new Vector2(KnobSize, KnobSize);
        _knob.anchoredPosition = Vector2.zero;
        var knobImg = knobGo.GetComponent<Image>();
        knobImg.raycastTarget = false;
        ApplyJoystickSprite(knobImg, "gan", new Color(0.95f, 0.85f, 0.35f, 0.8f));
    }

    static void ApplyJoystickSprite(Image img, string fileStem, Color fallbackTint)
    {
        if (img == null) return;
        var sp = LoadJoystickSprite(fileStem);
        if (sp != null)
        {
            img.sprite = sp;
            img.color = Color.white;
            img.preserveAspect = true;
        }
        else
            img.color = fallbackTint;
    }

    static Sprite LoadJoystickSprite(string fileStem)
    {
        if (string.IsNullOrEmpty(fileStem)) return null;
        string resPath = ResourcesPath + fileStem;
        var sp = Resources.Load<Sprite>(resPath);
        if (sp != null) return sp;
        var tex = Resources.Load<Texture2D>(resPath);
        if (tex != null)
        {
            var made = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            made.name = fileStem;
            return made;
        }
#if UNITY_EDITOR
        if (DeviceParity.EditorFallbackEnabled)
        {
            string assetPath = ArtRoot + fileStem + ".png";
            var ed = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (ed != null) return ed;
            var edTex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (edTex != null)
            {
                var made = Sprite.Create(edTex, new Rect(0f, 0f, edTex.width, edTex.height), new Vector2(0.5f, 0.5f), 100f);
                made.name = fileStem;
                return made;
            }
        }
#endif
        return null;
    }

    /// <summary>
    /// 触控区 = 下面板最底部空白带（面板本地坐标 (0,0) 起，宽 = 面板宽，高 = 最底部可点内容下沿 - 6，夹 40~140）。
    /// 面板内所有可接射线子节点（装备槽 / 技能槽 / 自动勾选 / 佣兵头像 / 背包按钮…）的矩形实时量出来取最低下沿，
    /// 所以永远不会和技能/装备/勾选抢点击。
    /// </summary>
    void SyncPadRect(bool force = false)
    {
        if (_pad == null) return;
        var parent = _pad.parent as RectTransform;
        if (parent == null) return;

        float pw = parent.rect.width;
        float ph = parent.rect.height;
        if (pw <= 1f || ph <= 1f) return;

        // 底部空白带高度：面板尺寸变化或每 2 秒重算一次（子节点显隐变化不会每帧扫全树）
        if (force || _bandH <= 0f
            || Mathf.Abs(pw - _bandParentW) > 0.5f || Mathf.Abs(ph - _bandParentH) > 0.5f
            || Time.unscaledTime - _bandCacheAt > 2f)
        {
            _bandH = ResolveBottomBandHeight(parent, ph);
            _bandParentW = pw;
            _bandParentH = ph;
            _bandCacheAt = Time.unscaledTime;
        }

        Vector2 pos = Vector2.zero;   // pad 锚/pivot=(0,0) → (0,0) 即面板左下角
        Vector2 size = new Vector2(pw, _bandH);
        if (!force && _padRectApplied
            && (pos - _appliedPadPos).sqrMagnitude < 0.25f
            && (size - _appliedPadSize).sqrMagnitude < 0.25f)
            return;

        _pad.anchorMin = Vector2.zero;
        _pad.anchorMax = Vector2.zero;
        _pad.pivot = Vector2.zero;
        _pad.anchoredPosition = pos;
        _pad.sizeDelta = size;
        _appliedPadPos = pos;
        _appliedPadSize = size;
        _padRectApplied = true;

        if (!_held) ResetStickToIdlePos();
    }

    static readonly Vector3[] _cornerBuf = new Vector3[4];

    float ResolveBottomBandHeight(RectTransform parent, float panelH)
    {
        float minBottom = panelH;   // 没有任何可点内容时用整面板高（夹到 140）
        var graphics = parent.GetComponentsInChildren<Graphic>(false);
        for (int i = 0; i < graphics.Length; i++)
        {
            var g = graphics[i];
            if (g == null || !g.raycastTarget || !g.gameObject.activeInHierarchy) continue;
            if (g.transform.IsChildOf(transform)) continue;      // 排除摇杆自己
            var rt = g.rectTransform;
            if (rt == null) continue;
            rt.GetWorldCorners(_cornerBuf);
            float bottom = float.MaxValue;
            for (int k = 0; k < 4; k++)
            {
                float ly = parent.InverseTransformPoint(_cornerBuf[k]).y;
                if (ly < bottom) bottom = ly;
            }
            if (bottom < minBottom) minBottom = bottom;
        }
        float band = minBottom - 6f;   // 与上方可点内容留 6 本地 px 间隙
        return Mathf.Clamp(band, 40f, 140f);
    }

    void PlaceStickAtPointer(PointerEventData eventData)
    {
        if (_pad == null || _stickBase == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _pad, eventData.position, ResolveEventCamera(eventData), out Vector2 local))
            return;

        // _pad pivot=(0,0) → local 范围就是 [0..w]×[0..h]
        _pressLocal = local;
        float padW = _pad.rect.width;
        float half = StickSize * 0.5f;
        float x = Mathf.Clamp(local.x, Mathf.Min(half, padW * 0.5f), Mathf.Max(padW - half, padW * 0.5f));
        // 底座整体上移到面板底部带上方（半透明盖在装备槽上），保证摇杆圈不被屏幕底边裁掉
        float y = MaxRadius + KnobSize * 0.5f + 4f;
        _stickBase.anchoredPosition = new Vector2(x, y);
        if (_knob != null) _knob.anchoredPosition = Vector2.zero;
        ShowStickVisual();
    }

    void ShowStickVisual()
    {
        if (_stickGroup != null) _stickGroup.alpha = ActiveAlpha;
    }

    void ResetStickToIdlePos()
    {
        if (_knob != null) _knob.anchoredPosition = Vector2.zero;
        if (_stickBase != null)
            _stickBase.anchoredPosition = ResolveIdlePos();
    }

    /// <summary>松手隐藏整个摇杆视觉（2026-12-24 主人拍板「松手摇杆消失」）。</summary>
    void HideStickVisual()
    {
        if (_stickGroup != null) _stickGroup.alpha = 0f;
    }

    void Update()
    {
        TickAutoVisibility();
#if UNITY_EDITOR
        TickKeyboardJoystick();
#endif
    }

#if UNITY_EDITOR
    /// <summary>
    /// 编辑器里 WASD 代替手指推摇杆（打包后不含本段），走同一条 Hero.SetManualMove / ForceRelease 链。
    /// </summary>
    void TickKeyboardJoystick()
    {
        if (_pointerHeld) return;
        if (BattleLootMode.Active) return;
        var bm = BattleManager.InstanceQuiet;
        if (bm == null || !bm.UnitsCanAct) return;
        if (_group == null || _group.alpha <= 0.01f) return;

        float x = 0f, y = 0f;
        if (Input.GetKey(KeyCode.D)) x += 1f;
        if (Input.GetKey(KeyCode.A)) x -= 1f;
        if (Input.GetKey(KeyCode.W)) y += 1f;
        if (Input.GetKey(KeyCode.S)) y -= 1f;

        var axis = new Vector2(x, y);
        if (axis.sqrMagnitude > 0.0001f)
        {
            axis.Normalize();
            if (!_keyDriving)
            {
                _keyDriving = true;
                _held = true;
                // 键盘驱动同样「按下出现、松手消失」：底座摆到底部带中央
                if (_stickBase != null && _pad != null)
                {
                    _stickBase.anchoredPosition = ResolveIdlePos();
                    _pressLocal = ResolveIdlePos();
                }
                ShowStickVisual();
            }
            if (_knob != null)
                _knob.anchoredPosition = axis * MaxRadius;
            Hero.Instance?.SetManualMove(axis);
        }
        else if (_keyDriving)
        {
            _keyDriving = false;
            ForceRelease(true);
        }
    }
#endif

    void TickAutoVisibility()
    {
        SyncPadRect();
        var bm = BattleManager.InstanceQuiet;
        if (bm == null) return;

        bool show = bm.isInBattle && !BattleLootMode.Active && bm.UnitsCanAct && !IsBlockedByOverlay(bm);
        if (_group == null) return;

        if (show) EnsureOverlayCanvas();

        if (_group.alpha == (show ? 1f : 0f)
            && _group.blocksRaycasts == show
            && _group.interactable == show)
            return;

        if (!show && _held)
            ForceRelease(false);

        SetGroupVisible(show);
        if (show)
        {
            ResetStickToIdlePos();
            HideStickVisual();
        }
    }

    /// <summary>
    /// 【2026-12-24 主人拍板】有弹窗 / 剧情 / 硬引导 / 技能教学 / 背包抽屉时先把摇杆屏蔽掉。
    /// 全部判据集中在这一处；新增弹窗记得往这里补一行（只认各 UI 自己的 IsOpen/IsShowing 出口）。
    /// </summary>
    bool IsBlockedByOverlay(BattleManager bm)
    {
        if (bm == null) return true;
        if (Time.timeScale <= 0.01f) return true;                       // 暂停 / 剧情 / 三选一 / 设置弹窗
        // 对话窗 / 剧情播放 / 头顶台词
        var dlg = DialogueUI.Instance;
        if (dlg != null && dlg.IsVisible) return true;
        var sd = StoryDirector.Instance;
        if (sd != null && sd.IsPlaying) return true;
        var talk = BattleHeadTalkUI.Instance;
        if (talk != null && talk.IsShowing) return true;
        // 引导：硬引导遮罩 / 点技能教学 / 点头像教学 / 开场章节卡
        var hint = TutorialHintUI.Instance;
        if (hint != null && hint.IsHardGuideActive) return true;
        if (TutorialDirector.ManualHealTutorialOpen) return true;
        var td = TutorialDirector.Instance;
        if (td != null && td.WaitingMercAvatarTap) return true;
        if (ChapterSplashOverlay.Current != null && !ChapterSplashOverlay.Current.IsFinished) return true;
        // 升级 / 奖励 / 解锁 / 过场 / 加载
        if (LevelUpDraftUI.IsShowing || LevelUpPopup.IsShowing || RewardPopupUI.IsShowing
            || FeatureUnlockPopupUI.IsShowing || MercGainCinematicUI.IsShowing || BattleLoadingOverlay.IsShowing)
            return true;
        // 战斗内弹窗（全部走各自实例的 IsOpen）
        if (SettingsPopupUI.IsBlockingSoftGuide) return true;
        if (EquipReplaceConfirmUI.IsOpen || MercReplaceConfirmUI.IsOpen) return true;
        if (BondInfoPopupUI.IsOpen || BondAchievePopupUI.IsOpen || LoginNoticePopupUI.IsOpen || StaminaConfirmPopup.IsOpen) return true;
        if (PlayerJobSelectUI.IsOpen || MercFavorUI.IsOpen || PetUI.IsOpen) return true;
        if (EquipDropPopupUI.Instance != null && EquipDropPopupUI.Instance.IsOpen) return true;
        if (EvacuateConfirmPopupUI.Instance != null && EvacuateConfirmPopupUI.Instance.IsOpen) return true;
        if (MercenaryRecruitPopupUI.Instance != null && MercenaryRecruitPopupUI.Instance.IsOpen) return true;
        if (MercObtainPopupUI.Instance != null && MercObtainPopupUI.Instance.IsOpen) return true;
        if (MercDrawPoolUI.Instance != null && MercDrawPoolUI.Instance.IsOpen) return true;
        if (RestStagePopupUI.Instance != null && RestStagePopupUI.Instance.IsOpen) return true;
        if (CodexInfoPopupUI.Instance != null && CodexInfoPopupUI.Instance.IsOpen) return true;
        if (SkillObtainPopupUI.Instance != null && SkillObtainPopupUI.Instance.IsOpen) return true;
        if (PlayerNamingUI.Instance != null && PlayerNamingUI.Instance.IsOpen) return true;
        // 背包抽屉打开（GridContainer 显形）：底部带会被格子占住，先收摇杆
        if (_gridContainer != null && _gridContainer.gameObject.activeInHierarchy) return true;
        return false;
    }

    void SetGroupVisible(bool show)
    {
        if (_group == null) return;
        _group.alpha = show ? 1f : 0f;
        _group.blocksRaycasts = show;
        _group.interactable = show;
    }

    /// <summary>提到下面板最后面（sibling 兜底；真正绘制层级由嵌套 Canvas order=120 决定）。</summary>
    public void RaiseAbovePanel()
    {
        if (transform.parent != null)
            transform.SetAsLastSibling();
    }

    /// <summary>兼容旧调用名（组织阶段抬层已并入 RaiseAbovePanel）。</summary>
    public void RaiseOrganizeAbove() => RaiseAbovePanel();

    /// <summary>兼容旧调用：引导若需要摇杆位置，直接给触控区（底座平时隐藏，不再为了指路强行显示）。</summary>
    public RectTransform StickHighlight => _pad != null ? _pad : (_stickBase != null ? _stickBase : null);

    public void ResetStickIdle() => ResetStickToIdlePos();

    public void SetVisible(bool on)
    {
        bool show = on && !BattleLootMode.Active;
        if (!show && _held)
            ForceRelease(false);
        SetGroupVisible(show);
        if (show)
        {
            ResetStickToIdlePos();
            HideStickVisual();
            RaiseAbovePanel();
            EnsureOverlayCanvas();
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        // 已在推摇杆时忽略第二根手指：防止误触摇杆区把底座瞬移走或抢方向
        if (_held) return;
        if (BattleLootMode.Active) return;
        var bm = BattleManager.InstanceQuiet;
        if (bm == null || !bm.UnitsCanAct) return;
        if (IsBlockedByOverlay(bm)) return;
        _held = true;
        _pointerHeld = true;
        _activePointerId = eventData.pointerId;
        PlaceStickAtPointer(eventData);
        UpdateStick(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!_held || eventData.pointerId != _activePointerId) return;
        UpdateStick(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!_held || eventData.pointerId != _activePointerId) return;
        ForceRelease(true);
    }

    void ForceRelease(bool acquire)
    {
        _held = false;
        _pointerHeld = false;
        _keyDriving = false;
        _activePointerId = int.MinValue;
        ResetStickToIdlePos();
        HideStickVisual();
        Hero.Instance?.ClearManualMove();
        if (acquire)
            Hero.Instance?.BeginAutoAcquireOnRelease();
    }

    void UpdateStick(PointerEventData eventData)
    {
        if (_pad == null || _stickBase == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            _pad, eventData.position, ResolveEventCamera(eventData), out Vector2 local);

        // 方向增量相对「按下点」算（底座视觉被上移避开屏幕底边，不拿底座中心当零点，按下瞬间不会误判方向）
        Vector2 delta = local - _pressLocal;
        if (delta.magnitude > MaxRadius)
            delta = delta.normalized * MaxRadius;
        if (_knob != null)
            _knob.anchoredPosition = delta;

        Vector2 dir = delta.magnitude > DeadZone ? delta.normalized : Vector2.zero;
        Hero.Instance?.SetManualMove(dir);
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (string.Equals(root.name, name, System.StringComparison.OrdinalIgnoreCase))
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var f = FindDeep(root.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }
}
