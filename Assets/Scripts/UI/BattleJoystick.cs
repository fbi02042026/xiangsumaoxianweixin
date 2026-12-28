using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 战斗虚拟摇杆（<b>2026-12-24 晚 主人新口径</b>：「点击下面的面板时 只要是滑动操作应该都是摇杆，
/// 单次点击是使用技能或者弹出对话框」）。
///
/// <para>交互口径：
/// <list type="bullet">
///   <item>摇杆视觉挂在 <c>BackpackPanel</c>（下面板）下，<b>不再自己接射线</b>（Image raycastTarget=false，
///     不挂 GraphicRaycaster）：触摸判定统一交给下面板根上的 <see cref="BattleJoystickPanelDrag"/>。</item>
///   <item>面板内任意位置<b>滑动</b>（超过 Unity 拖拽阈值）= 摇杆：按下点出现底座 + 摇杆，拖动改方向，松手消失。
///     拖拽事件走 UGUI 原生冒泡（从命中的子控件沿父链找 IDragHandler）→ 下面板根收到；
///     2026-12-24 起技槽不再挂调序用的 SkillOrderChip，技能槽上滑动同样直接冒泡到这里。</item>
///   <item>面板内<b>单次点击</b>（未超过拖拽阈值）= 原控件照常生效：点技能槽施放/弹技能详情、点装备槽弹属性框、
///     点「自动」/「背包」按钮等，全部走原生 Button/点击链路，本组件不拦截 PointerDown/Click。</item>
///   <item>滑动开始瞬间 Unity 会向被按下的 Button 发 PointerUp 并取消 click（原生行为），所以滑动不会误触技能。</item>
///   <item>多指：一根手指推摇杆（<c>_activePointerId</c> 锁定）时，另一根手指单击技能/按钮照常生效；
///     第二根手指滑动不会抢摇杆。</item>
///   <item>嵌套 Canvas 固定 order=<see cref="JoystickSortOrder"/>(32760，全项目最上层)：高于下面板(100)/zhuangshi(110)/SkillBar(301)/
///     BattlePopup(300)/TutorialHint(302)/Toast(11000)/全屏特效(12000)/剧情(13000)/老虎机banner(32000)，
///     摇杆图片永远压在其它 UI 之上可见（只做视觉，不接射线；被弹窗/剧情屏蔽时整组 alpha=0，不会盖弹窗）。</item>
///   <item>屏蔽时机（<see cref="IsBlockedByOverlay"/>）：非战斗中 / 冻场（UnitsCanAct=false）/ 抽奖整理 /
///     timeScale=0（设置弹窗、剧情暂停、三选一）/ 对话窗 / 头顶台词 / 硬引导 / 技能手动教学 / 点头像教学 /
///     各种战斗弹窗 / 背包抽屉打开 —— 一律先隐藏并释放手动移动；教学摇杆那一步是软引导，不受硬引导屏蔽。</item>
/// </list></para>
///
/// <para>行为口径：方向输入走 <c>Hero.SetManualMove</c> → 手动移动期间主角仍会打射程内怪（自动普攻）；
/// 松手走 <c>ClearManualMove</c> + <c>BeginAutoAcquireOnRelease</c>：勾了「自动」时短停顿后恢复自动追怪/推图；
/// 没勾「自动」（或未通关第 5 关、引导局）时继续原地站定 + 自动普攻，不自动走。佣兵始终自动打怪，与本摇杆无关。</para>
/// </summary>
public class BattleJoystick : MonoBehaviour
{
    public static BattleJoystick Instance { get; private set; }

    const string ArtRoot = "Assets/Art/UI/摇杆/";
    const string ResourcesPath = "UI/Joystick/";

    RectTransform _pad;
    RectTransform _stickBase;
    RectTransform _knob;
    /// <summary>引导「手指滑动」演示区（与下面板同矩形，只给引导用；实际摇杆触控区也是整个下面板）。</summary>
    RectTransform _swipeHintArea;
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
    /// <summary>按下点在触控区内的本地坐标：方向增量相对它算（贴边时底座视觉内收，方向零点仍是按下点不白送方向）。</summary>
    Vector2 _pressLocal;
    public bool IsHeld => _held;

    /// <summary>引导手指滑动演示区（与下面板同矩形；玩家实际摇杆出现/拖动范围也是整个下面板）。</summary>
    public RectTransform PadArea => _swipeHintArea != null ? _swipeHintArea : _pad;

    // 【2026-12-24 主人拍板「摇杆的尺寸再放大一倍」】底座 150→300、摇杆球 72→144、推动行程 60→120 同步翻倍。
    // 【2026-12-24 灵敏度回调主人反馈「不太灵敏/点不出来/滑一下就断」】死区 12→6。
    // 【2026-12-27 主人反馈「移动摇杆的时候会卡一下才移动 反应不灵敏」】死区 6→2（画布单位）：
    // 拖拽阈值保持场景原值 10 屏幕像素（720 设计下 10px ≈ 5~6.7 画布单位），旧死区 6 恰好在阈值边上，
    // 常常 OnBeginDrag 已发出但方向仍算 0、还要再滑一截才动；死区降到 2 后拖拽一生效就立刻满方向，轻推即走。
    // ⚠ 不改 EventSystem.pixelDragThreshold（保持 10px）：那是「点按」与「滑动」的分界线，
    // 调小会让点技能槽时手指的微小抖动被当成拖拽 → UGUI 取消 Button click、技能放不出去还被摇杆抢走。
    // MaxRadius/StickSize/KnobSize 不动。
    const float MaxRadius = 120f;
    const float DeadZone = 2f;
    const float StickSize = 300f;
    const float KnobSize = 144f;
    const float ActiveAlpha = 0.88f;
    /// <summary>【2026-12-24 主人拍板「摇杆层级在最上」】全项目最高层（现有最高为 SlotMachineAgainBanner 32000），
    /// 摇杆图片永远压在所有 UI 之上可见；被弹窗/剧情/引导屏蔽时整组 alpha=0 不显示，不会盖住弹窗。</summary>
    const int JoystickSortOrder = 32760;
    /// <summary>引导演示期把引导画布抬到摇杆之上（手指盖在摇杆球上）；仅引导那一步用，Hide 自动还原。</summary>
    public const int HintOverlaySortOrder = JoystickSortOrder + 2;

    bool _padRectApplied;
    /// <summary>
    /// 【2026-12-25 主人拍板「引导滑杆时…显示滑杆，用手指画圈移动」】
    /// 引导演示态：下面板遮罩由 BattleUI.GuidePanelMaskOn 复用 zhezhao 负责，
    /// 这里只在面板中央显示摇杆并让球画圈（纯视觉，不驱动主角）；玩家一按就收掉让位。
    /// </summary>
    bool _demoActive;
    float _demoAngle;
    float _demoRadius;
    /// <summary>本次演示剩余圈数：&lt;=0 = 无限循环（引导第一步旧口径）；&gt;0 = 转满即自动收起。</summary>
    float _demoTurnsRemaining;
    Vector2 _demoFingerScreen;
    /// <summary>演示球角速度（弧度/秒）与转一圈耗时，圈数停止与提示计时共用真源。</summary>
    const float DemoAngularSpeed = 2.4f;
    public const float DemoSecondsPerTurn = Mathf.PI * 2f / DemoAngularSpeed;
    /// <summary>摇杆演示提示文案（引导第一步与每关开战提醒唯一真源）。</summary>
    public const string DemoHintText = "来，让我们来操作摇杆前进吧！在下方区域按住滑动，靠近怪自动普攻，松手就停～";
    /// <summary>【2026-12-28】闲置复现提醒：战斗中玩家无操作达到 <see cref="IdleDemoDelaySeconds"/> 后再演一次摇杆画圈（含「前进」手势）。</summary>
    const float IdleDemoDelaySeconds = 5f;
    const float IdleDemoTurns = 2f;
    float _idleNoInputSeconds;
    bool _idleDemoRunning;
    /// <summary>「朝右晃动的手 + 带描边『前进』大字」提示：与摇杆演示同显同收，挂在摇杆嵌套 Canvas 下（不接射线）。</summary>
    RectTransform _forwardHintRoot;
    RectTransform _forwardHand;
    float _forwardHandBaseX;
    /// <summary>手 + 字组合相对下面板顶边上移量（避开引导横幅，落在战斗画面中部偏上）。</summary>
    const float ForwardHintAbovePadY = 330f;
    const float ForwardHandSize = 110f;
    const float ForwardSwingAmplitude = 22f;
    const float ForwardSwingSpeed = 5f;
    const int ForwardFontSize = 72;
    /// <summary>演示态是否正在播放（引导手指据此贴合摇杆球）。</summary>
    public bool DemoActive => _demoActive;
    /// <summary>演示态下摇杆球当前屏幕坐标。</summary>
    public Vector2 DemoFingerScreenPos => _demoFingerScreen;
    /// <summary>屏蔽宽限截止时刻（unscaledTime）：瞬态屏蔽期间保住当前按住手势，不立刻 ForceRelease。</summary>
    float _blockGraceUntil;
    /// <summary>瞬态屏蔽宽限时长：比原 0.4s 放宽，减少掉落弹窗/头顶台词等一闪而过的打断。</summary>
    const float BlockGraceSeconds = 1.0f;
    /// <summary>最近一次指针屏幕坐标/相机：屏蔽解除或手指停住不动时据此重算方向（不依赖 OnDrag 每帧派发）。</summary>
    Vector2 _lastPointerScreen;
    Camera _lastPointerCam;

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
        pad.anchorMax = Vector2.one;
        pad.pivot = Vector2.zero;
        pad.offsetMin = Vector2.zero;
        pad.offsetMax = Vector2.zero;

        var img = go.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f);   // 全透明纯视觉容器
        img.raycastTarget = false;               // 不接射线：滑动判定挂在下面板根（BattleJoystickPanelDrag）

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
        joy.EnsurePanelHooks(parent);
        return joy;
    }

    /// <summary>摇杆宿主 = 下面板 BackpackPanel；没有则退回传入根节点。</summary>
    static Transform ResolvePanelParent(Transform battleUiRoot)
    {
        var panel = FindDeep(battleUiRoot, "BackpackPanel");
        return panel != null ? panel : battleUiRoot;
    }

    /// <summary>
    /// 给下面板挂拖拽入口（滑动=摇杆）+ 建引导演示矩形。
    /// 拖拽事件由 UGUI 从命中的子控件沿父链冒泡到这里（技能槽/装备槽/按钮自身均无拖拽处理器）。
    /// </summary>
    void EnsurePanelHooks(Transform panel)
    {
        if (panel == null) return;
        if (panel.GetComponent<BattleJoystickPanelDrag>() == null)
            panel.gameObject.AddComponent<BattleJoystickPanelDrag>();
        EnsureSwipeHintArea(panel);
    }

    void EnsureSwipeHintArea(Transform panel)
    {
        if (panel == null) return;
        // 每次确保演示区为底部横带（幂等，不早退以免旧实例残留铺满或旧尺寸）。
        Transform existing = panel.Find("JoystickSwipeArea");
        if (existing == null)
        {
            var go = new GameObject("JoystickSwipeArea", typeof(RectTransform));
            go.transform.SetParent(panel, false);
            existing = go.transform;
        }
        _swipeHintArea = existing as RectTransform;
        if (_swipeHintArea == null) return;
        // 【2026-12-24 主人拍板「引导框在面板上方、手指向下面板中间区域、这个时候不要只能操作摇杆」】
        // 引导演示区与下面板同矩形（铺满整个 BackpackPanel）：手指中线落在下面板中间区域左右滑，
        // 气泡按 PlaceBanner 落在面板顶边之上（targetTop=面板上沿 + 让位），与手指错开不重叠。
        // 仅作引导目标，无 Graphic 不接射线；玩家实际按出摇杆的范围也是整个下面板。
        _swipeHintArea.anchorMin = Vector2.zero;
        _swipeHintArea.anchorMax = Vector2.one;
        _swipeHintArea.pivot = new Vector2(0.5f, 0.5f);
        _swipeHintArea.anchoredPosition = Vector2.zero;
        _swipeHintArea.sizeDelta = Vector2.zero;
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
        EnsurePanelHooks(parent);
    }

    /// <summary>
    /// 摇杆嵌套 Canvas：order 固定 <see cref="JoystickSortOrder"/>(32760，全项目最上层)，只做视觉不挂 GraphicRaycaster。
    /// 【2026-12-24 主人拍板「摇杆层级在最上」】摇杆图片压在所有 UI 之上（原 120 会被 SkillBar 301 等盖住）。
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

        canvas.overrideSorting = true;
        if (parentCanvas != null) canvas.sortingLayerName = parentCanvas.sortingLayerName;
        // 嵌套 overrideSorting Canvas 必须显式带 worldCamera（与 BattleEntryDraftPanel.Flow /
        // BattleResultScreen 同口径），否则 Screen Space - Camera 下渲染坐标会错位。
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
    /// 触控区 = 整个下面板（与 BackpackPanel 同 rect）：面板内任意位置滑动都能推摇杆。
    /// 只做坐标换算与视觉容器，不接射线。
    /// </summary>
    void SyncPadRect(bool force = false)
    {
        if (_pad == null) return;
        var parent = _pad.parent as RectTransform;
        if (parent == null) return;
        if (parent.rect.width <= 1f || parent.rect.height <= 1f) return;
        if (_padRectApplied && !force) return;

        _pad.anchorMin = Vector2.zero;
        _pad.anchorMax = Vector2.one;
        _pad.pivot = Vector2.zero;          // 本地坐标原点 = 面板左下角
        _pad.offsetMin = Vector2.zero;
        _pad.offsetMax = Vector2.zero;
        _padRectApplied = true;

        if (!_held) ResetStickToIdlePos();
    }

    void PlaceStickAt(Vector2 screenPos, Camera cam)
    {
        if (_pad == null || _stickBase == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _pad, screenPos, cam, out Vector2 local))
            return;

        // _pad pivot=(0,0) → local 范围就是 [0..w]×[0..h]
        // 方向零点 = 实际按下点（绝不能取夹完后的底座圆心，否则底座放大后在贴边按下会白送一大截方向）。
        _pressLocal = local;
        float padW = _pad.rect.width;
        float padH = _pad.rect.height;
        float half = StickSize * 0.5f;
        // 【2026-12-24 主人拍板】整个 BackpackPanel 内按在哪底座就在哪出现；仅贴四边时把底座圆心往里夹，
        // 避免放大一倍的底座在屏幕/面板边沿被裁掉太多。
        float x = Mathf.Clamp(local.x, Mathf.Min(half, padW * 0.5f), Mathf.Max(padW - half, padW * 0.5f));
        float y = Mathf.Clamp(local.y, Mathf.Min(half, padH * 0.5f), Mathf.Max(padH - half, padH * 0.5f));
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
        TickDemoStick();
        TickIdleDemoReminder();
        TickForwardHint();
#if UNITY_EDITOR
        TickKeyboardJoystick();
#endif
    }

    /// <summary>
    /// 【2026-12-25】引导演示：下面板中央显示摇杆底座与球，球沿圆周循环移动（纯视觉，不调 Hero.SetManualMove）。
    /// 引导手指直接读 <see cref="DemoFingerScreenPos"/> 贴住球心，两处运动天然同源、不会错位。
    /// <param name="turns">&lt;=0 = 一直转（引导第一步由玩家操作/超时收尾）；&gt;0 = 转满指定圈数自动收起。</param>
    /// </summary>
    public void ShowDemoStick(float turns = -1f)
    {
        if (_pad == null) SyncPadRect(true);
        if (_pad == null || _stickBase == null) return;
        EnsureOverlayCanvas();
        _demoActive = true;
        _demoTurnsRemaining = turns;
        _demoAngle = -Mathf.PI * 0.5f;   // 从正上方起手，顺时针画圈
        float padW = _pad.rect.width;
        float padH = _pad.rect.height;
        // 行程取 MaxRadius 的 90%（不超过面板高的 30%），保证球和底座都完整留在下面板内
        _demoRadius = Mathf.Min(MaxRadius * 0.9f, padH * 0.3f);
        _stickBase.anchoredPosition = new Vector2(padW * 0.5f, padH * 0.5f);
        if (_knob != null) _knob.anchoredPosition = Vector2.zero;
        SetGroupVisible(true);
        ShowStickVisual();
        TickDemoStick();   // 首帧即给出手指落点，避免第一帧手指停在默认位
    }

    /// <summary>收掉引导演示摇杆（玩家真按下 / 转满圈数时自动调，由真实摇杆接管）。</summary>
    public void HideDemoStick()
    {
        if (!_demoActive) return;
        _demoActive = false;
        _demoTurnsRemaining = 0f;
        HideForwardHint();   // 演示球收掉时「前进」手势一并收，防弹窗/冻场屏蔽残留
        if (!_held)
        {
            HideStickVisual();
            ResetStickToIdlePos();
        }
    }

    void TickDemoStick()
    {
        if (!_demoActive) return;
        float step = Time.unscaledDeltaTime * DemoAngularSpeed;
        _demoAngle += step;
        if (_demoTurnsRemaining > 0f)
        {
            _demoTurnsRemaining -= step / (Mathf.PI * 2f);
            if (_demoTurnsRemaining <= 0f)
            {
                HideDemoStick();   // 转满指定圈数：自动收起演示摇杆
                return;
            }
        }
        Vector2 offset = new Vector2(Mathf.Cos(_demoAngle), Mathf.Sin(_demoAngle)) * _demoRadius;
        if (_knob != null) _knob.anchoredPosition = offset;
        var canvas = GetComponent<Canvas>();
        Camera cam = canvas != null && canvas.worldCamera != null
            ? canvas.worldCamera : UICanvasSetup.ResolveUiCamera();
        if (cam != null && _knob != null)
            _demoFingerScreen = RectTransformUtility.WorldToScreenPoint(cam, _knob.position);
    }

    /// <summary>
    /// 【2026-12-27】开启同款摇杆演示视觉（引导第一步 / 每关开战提醒共用唯一入口）：
    /// 下面板压暗 + 面板中央摇杆球画圈 + 手指贴球 + 提示文字。turns&lt;=0 表示无限循环，&gt;0 转满自动收起。
    /// </summary>
    public static BattleJoystick BeginDemoVisual(float turns = -1f, float autoHideSeconds = 5f)
    {
        var ui = BattleUI.Instance;
        var joy = EnsureOn(ui != null ? ui.transform : null);
        if (joy == null) return null;
        joy.SetVisible(true);
        BattleUI.GuidePanelMaskOn = true;
        joy.ShowDemoStick(turns);
        joy.ShowForwardHint();   // 【2026-12-28】朝右晃动的手 + 带描边「前进」大字，与摇杆演示同显
        var hint = TutorialHintUI.Ensure();
        hint.SetJoystickCircleOnce(true);
        hint.SetNoSoftDimOnce(true);
        hint.SetSortOrderOnce(HintOverlaySortOrder);   // 引导手指盖在摇杆球之上
        hint.Show(DemoHintText, joy.PadArea, autoHideSeconds);
        return joy;
    }

    /// <summary>收掉同款摇杆演示视觉（压暗 / 演示球 / 手指提示一起收，两处演示共用）。</summary>
    public static void EndDemoVisual()
    {
        BattleUI.GuidePanelMaskOn = false;
        if (Instance != null)
        {
            Instance.HideDemoStick();
            Instance.HideForwardHint();
        }
        TutorialHintUI.Instance?.Hide();
    }

    /// <summary>
    /// 【2026-12-28】战斗中玩家几秒无操作 → 再演一次 2 圈摇杆（与开战提醒同一套 BeginDemoVisual，
    /// 含朝右晃动的「前进」手势）。自动开启 / 引导局 / 弹窗剧情屏蔽期间不计时；玩家一操作即收。
    /// </summary>
    void TickIdleDemoReminder()
    {
        var bm = BattleManager.InstanceQuiet;
        bool eligible = bm != null && bm.isInBattle && !bm.IsTutorialRun
            && !PlayerSkillCastMode.IsAutoEnabled(bm) && CanDriveNow();
        // 任意指针按下 / 按住 / 键盘输入都算「有操作」； touchCount 覆盖摇杆拖动与点技能/按钮。
        bool inputActive = _held || _keyDriving || Input.touchCount > 0
            || Input.GetMouseButton(0) || Input.anyKey;
        if (!eligible || inputActive || _demoActive || _idleDemoRunning)
        {
            _idleNoInputSeconds = 0f;
            return;
        }
        _idleNoInputSeconds += Time.unscaledDeltaTime;
        if (_idleNoInputSeconds < IdleDemoDelaySeconds) return;
        _idleNoInputSeconds = 0f;
        StartCoroutine(CoIdleDemoReminder(bm));
    }

    IEnumerator CoIdleDemoReminder(BattleManager bm)
    {
        if (_idleDemoRunning) yield break;
        _idleDemoRunning = true;
        float autoHide = IdleDemoTurns * DemoSecondsPerTurn + 0.5f;
        var demo = BeginDemoVisual(IdleDemoTurns, autoHide);
        if (demo == null)
        {
            _idleDemoRunning = false;
            yield break;
        }
        try
        {
            float guard = 0f;
            while (demo.DemoActive && !demo.IsHeld && guard < autoHide + 1f
                && bm != null && bm.isInBattle && !bm.IsTutorialRun && !PlayerSkillCastMode.IsAutoEnabled(bm)
                && !Input.GetMouseButtonDown(0)
                && !(Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began))
            {
                guard += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        finally
        {
            EndDemoVisual();
            _idleDemoRunning = false;
            _idleNoInputSeconds = 0f;
        }
    }

    /// <summary>朝右晃动的手指 + 大号描边「前进」：挂摇杆嵌套 Canvas（32760，不接射线），与演示同显同收。</summary>
    void EnsureForwardHint()
    {
        if (_forwardHintRoot != null || _pad == null) return;

        var rootGo = new GameObject("ForwardHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        rootGo.transform.SetParent(_pad, false);
        _forwardHintRoot = rootGo.GetComponent<RectTransform>();
        _forwardHintRoot.anchorMin = _forwardHintRoot.anchorMax = new Vector2(0.5f, 1f);
        _forwardHintRoot.pivot = new Vector2(0.5f, 0.5f);
        _forwardHintRoot.anchoredPosition = new Vector2(0f, ForwardHintAbovePadY);
        _forwardHintRoot.sizeDelta = new Vector2(320f, 140f);
        var rootImg = rootGo.GetComponent<Image>();
        rootImg.color = Color.clear;
        rootImg.raycastTarget = false;

        var handGo = new GameObject("Hand", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handGo.transform.SetParent(_forwardHintRoot, false);
        _forwardHand = handGo.GetComponent<RectTransform>();
        _forwardHand.anchorMin = _forwardHand.anchorMax = new Vector2(0.5f, 0.5f);
        _forwardHand.pivot = new Vector2(0.5f, 0.5f);
        _forwardHandBaseX = -98f;
        _forwardHand.anchoredPosition = new Vector2(_forwardHandBaseX, 0f);
        _forwardHand.sizeDelta = new Vector2(ForwardHandSize, ForwardHandSize);
        // TutorialPointerArt 的手指 pivot 在指尖(0.5,1)：旋转 -90° 后指尖朝右，指向右侧「前进」
        _forwardHand.localRotation = Quaternion.Euler(0f, 0f, -90f);
        var handImg = handGo.GetComponent<Image>();
        handImg.raycastTarget = false;
        handImg.preserveAspect = true;
        var handSprite = TutorialPointerArt.Get();
        if (handSprite != null)
        {
            handImg.sprite = handSprite;
            handImg.SetNativeSize();
            float scale = ForwardHandSize / Mathf.Max(_forwardHand.sizeDelta.x, _forwardHand.sizeDelta.y, 1f);
            _forwardHand.sizeDelta *= scale;
        }
        else
            handImg.color = new Color(1f, 0.95f, 0.75f, 0.9f);

        var labelGo = new GameObject("ForwardLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelGo.transform.SetParent(_forwardHintRoot, false);
        var labelRt = labelGo.GetComponent<RectTransform>();
        labelRt.anchorMin = labelRt.anchorMax = new Vector2(0.5f, 0.5f);
        labelRt.pivot = new Vector2(0.5f, 0.5f);
        labelRt.anchoredPosition = new Vector2(42f, 0f);
        labelRt.sizeDelta = new Vector2(200f, 120f);
        var label = labelGo.GetComponent<Text>();
        label.text = "前进";
        label.fontSize = ForwardFontSize;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color(1f, 0.94f, 0.78f, 1f);
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.font = GameFonts.GetChinese();
        if (label.font == null) label.font = GameFonts.GetDefault();
        var ol = labelGo.AddComponent<Outline>();
        ol.effectColor = new Color(0.10f, 0.05f, 0.02f, 1f);
        ol.effectDistance = new Vector2(3f, -3f);

        _forwardHintRoot.gameObject.SetActive(false);
    }

    /// <summary>【2026-12-28】打完一波后「朝右晃动的手 + 前进」单独亮几秒的时长（不压暗、不画圈、不弹提示条）。</summary>
    const float WaveClearForwardHintSeconds = 3f;
    Coroutine _forwardHintCo;

    /// <summary>
    /// 【2026-12-28】打完一波后再亮几秒「朝右晃动的手 + 前进」：只用手与字，不触发压暗 / 摇杆画圈 / 引导横幅。
    /// 与摇杆演示共用视觉与屏蔽（弹窗/剧情期间父 CanvasGroup 自动隐去）；正在播演示或本提示时幂等跳过。
    /// </summary>
    public static void PlayForwardHintAfterWave(float seconds = WaveClearForwardHintSeconds)
    {
        var joy = Instance;
        if (joy == null || joy._demoActive || joy._idleDemoRunning || joy._forwardHintCo != null) return;
        joy._forwardHintCo = joy.StartCoroutine(joy.CoForwardHintTimed(seconds));
    }

    IEnumerator CoForwardHintTimed(float seconds)
    {
        ShowForwardHint();
        try
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                if (_demoActive) yield break;   // 摇杆演示接管，显隐交给 BeginDemoVisual/EndDemoVisual
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        finally
        {
            if (!_demoActive) HideForwardHint();
            _forwardHintCo = null;
        }
    }

    void ShowForwardHint()
    {
        EnsureForwardHint();
        if (_forwardHintRoot != null) _forwardHintRoot.gameObject.SetActive(true);
    }

    void HideForwardHint()
    {
        if (_forwardHintRoot != null) _forwardHintRoot.gameObject.SetActive(false);
    }

    void TickForwardHint()
    {
        if (_forwardHand == null || _forwardHintRoot == null || !_forwardHintRoot.gameObject.activeSelf) return;
        float x = _forwardHandBaseX + Mathf.Sin(Time.unscaledTime * ForwardSwingSpeed) * ForwardSwingAmplitude;
        _forwardHand.anchoredPosition = new Vector2(x, 0f);
    }

    /// <summary>当前是否处于可推摇杆状态（无弹窗 / 剧情 / 冻场屏蔽）：开战提醒据此等演出收干净再演。</summary>
    public bool CanBattleStartReminderNow()
    {
        return CanDriveNow();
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

        // 引导演示期间若突然被弹窗/冻场挡住，立刻收掉演示，别盖在弹窗上
        if (_demoActive && !show) HideDemoStick();

        if (show) EnsureOverlayCanvas();

        // 【2026-12-24 修「摇杆移动一下就消失」】按住期间若出现哪怕单帧的瞬态屏蔽（如某弹窗打开又立刻关、
        // UnitsCanAct 一闪、timeScale 抖动），绝不能立刻 ForceRelease：UGUI 一次按下只发一次 OnBeginDrag，
        // 清掉 _held 后这次按住手势就永久失效，玩家手指没抬却再也不会出摇杆 = "滑一下就消失"。
        // 改为给 BlockGraceSeconds 实时宽限：屏蔽期间先收视觉让位弹窗，但保住 _held / _activePointerId，
        // 宽限内恢复 show 就无缝续上；持续屏蔽超过宽限才真正 ForceRelease（真弹窗/剧情照常收）。
        if (show)
        {
            _blockGraceUntil = 0f;
            // 从瞬态屏蔽恢复时若手指仍按着，立刻用缓存的指针位置补一次方向 + 显示视觉，
            // 不必等下一次 OnDrag（手指停住不动时 UGUI 根本不派发 OnDrag，否则就「接不上」）。
            if (_held && _pointerHeld)
            {
                ShowStickVisual();
                UpdateStick(_lastPointerScreen, _lastPointerCam);
            }
        }
        else if (_held)
        {
            HideStickVisual();
            if (_blockGraceUntil <= 0f)
                _blockGraceUntil = Time.unscaledTime + BlockGraceSeconds;
            else if (Time.unscaledTime >= _blockGraceUntil)
                ForceRelease(false);
        }

        // 【2026-12-24 修「滑着滑着断」】不再用「OnDrag 超时」判失联 —— UGUI 的 ProcessDrag 有
        // `if (!pointerEvent.IsMoving()) return`，手指推到某方向后按住不动就不发 OnDrag，
        // 用时间戳会把「按住保持方向」误杀成断杆。改用保守的「屏幕上完全没有任何按下」兜底：
        // 只有真的所有手指都离开（且 OnEndDrag 丢失）才释放；多指 / 任一手指仍按着都不会误判。
        if (show && _held && _pointerHeld && Input.touchCount == 0 && !Input.GetMouseButton(0))
            ForceRelease(false);

        if (_group.alpha == (show ? 1f : 0f)
            && _group.blocksRaycasts == show
            && _group.interactable == show)
            return;

        SetGroupVisible(show);
        if (show && !_held && !_demoActive)
        {
            // 仅「未按着且非引导演示」时才复位到 idle 并隐藏；若瞬态屏蔽期间手指一直按着，
            // 恢复后要保持摇杆跟手，不能把底座藏掉（否则又是一次"滑一下消失"）。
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
        // 暂停 / 剧情 / 三选一 / 设置弹窗。 【2026-12-27】排除命中顿帧（CombatJuice 的 timeScale=0.01）：
        // 顿帧不是暂停，否则每次命中都把摇杆判成「被屏蔽」→ 收视觉 + 停更新，推着摇杆走位时每打一下就断一下（卡顿感）。
        if (Time.timeScale <= 0.01f && !CombatJuice.IsHitStopping) return true;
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
        // 背包抽屉打开（GridContainer 显形）：底部会被格子占住，先收摇杆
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

    /// <summary>提到下面板最后面（sibling 兜底；真正绘制层级由嵌套 Canvas order=<see cref="JoystickSortOrder"/> 决定）。</summary>
    public void RaiseAbovePanel()
    {
        if (transform.parent != null)
            transform.SetAsLastSibling();
    }

    /// <summary>兼容旧调用名（组织阶段抬层已并入 RaiseAbovePanel）。</summary>
    public void RaiseOrganizeAbove() => RaiseAbovePanel();

    /// <summary>兼容旧调用：引导若需要摇杆位置，给底部中央演示区（虚拟矩形，不接射线）。</summary>
    public RectTransform StickHighlight => PadArea;

    public void ResetStickIdle() => ResetStickToIdlePos();

    public void SetVisible(bool on)
    {
        bool show = on && !BattleLootMode.Active;
        if (!show && _held)
            ForceRelease(false);
        if (!show)
            HideDemoStick();
        SetGroupVisible(show);
        if (show)
        {
            ResetStickToIdlePos();
            HideStickVisual();
            RaiseAbovePanel();
            EnsureOverlayCanvas();
        }
    }

    // ============================================================
    // 下面板级滑动入口（由 BattleJoystickPanelDrag 调用；SkillOrderChip 停用后不再走它）
    // ============================================================

    /// <summary>该节点是否挂在摇杆宿主下面板（BackpackPanel）内。</summary>
    public bool OwnsPanel(Transform t)
    {
        return t != null && _pad != null && _pad.parent != null && t.IsChildOf(_pad.parent);
    }

    /// <summary>摇杆此刻是否可用（技能槽等自带拖拽的控件据此决定把滑动转交给摇杆）。</summary>
    public bool CanCapturePanelDrag
    {
        get
        {
            if (_group == null || _group.alpha < 0.5f) return false;
            return CanDriveNow();
        }
    }

    bool CanDriveNow()
    {
        if (BattleLootMode.Active) return false;
        var bm = BattleManager.InstanceQuiet;
        if (bm == null || !bm.isInBattle || !bm.UnitsCanAct) return false;
        if (IsBlockedByOverlay(bm)) return false;
        return true;
    }

    /// <summary>下面板内开始滑动（超过拖拽阈值）：在按下点浮现摇杆底座（夹在面板内）并立刻按当前手指位置给方向。</summary>
    public void BeginPanelDrag(PointerEventData eventData)
    {
        if (eventData == null) return;
        if (_held) return;                       // 已有一根手指在推摇杆，第二根手指不抢
        HideDemoStick();                         // 玩家真开始滑动 → 收掉演示，由真实按下点接管
        // 【2026-12-24 修「点不出来」】不再因 OnBeginDrag 那一帧恰好撞上瞬态屏蔽（掉落弹窗/头顶台词/
        // timeScale 抖动）就放弃接管：UGUI 一次按下只发一次 OnBeginDrag，放弃后这次手势永久作废，
        // 手指一直按着滑却再也不出摇杆。改为照常接管 _held/_activePointerId/_pressLocal 并缓存指针，
        // 只是方向/视觉由 CanDriveNow 与 TickAutoVisibility 的 show 统一把关（屏蔽期收视觉不驱动），
        // 屏蔽一解除立刻按缓存位置续上，不再「点不出来」。
        _held = true;
        _pointerHeld = true;
        _blockGraceUntil = 0f;
        _activePointerId = eventData.pointerId;
        var cam = ResolveEventCamera(eventData);
        _lastPointerScreen = eventData.position;
        _lastPointerCam = cam;
        PlaceStickAt(eventData.pressPosition, cam);
        if (CanDriveNow())
            UpdateStick(eventData.position, cam);
        else
            HideStickVisual();
    }

    /// <summary>下面板内滑动中：更新摇杆方向（只认开始拖动的那根手指）。</summary>
    public void DragPanel(PointerEventData eventData)
    {
        if (eventData == null) return;
        if (!_held)
        {
            // 兜底：若因任何原因还没接管，借 OnDrag 补一次（正常已被 BeginPanelDrag 接管）
            BeginPanelDrag(eventData);
            return;
        }
        if (eventData.pointerId != _activePointerId) return;
        var cam = ResolveEventCamera(eventData);
        _lastPointerScreen = eventData.position;
        _lastPointerCam = cam;
        if (CanDriveNow())
            UpdateStick(eventData.position, cam);
    }

    /// <summary>下面板内滑动结束：收起摇杆视觉、清手动移动、按自动开关恢复自动。</summary>
    public void EndPanelDrag(PointerEventData eventData)
    {
        if (!_held || eventData == null || eventData.pointerId != _activePointerId) return;
        ForceRelease(true);
    }

    void ForceRelease(bool acquire)
    {
        _held = false;
        _pointerHeld = false;
        _keyDriving = false;
        _blockGraceUntil = 0f;
        _activePointerId = int.MinValue;
        ResetStickToIdlePos();
        HideStickVisual();
        Hero.Instance?.ClearManualMove();
        if (acquire)
            Hero.Instance?.BeginAutoAcquireOnRelease();
    }

    void UpdateStick(Vector2 screenPos, Camera cam)
    {
        if (_pad == null || _stickBase == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            _pad, screenPos, cam, out Vector2 local);

        // 方向增量相对「按下点」算（不随底座贴边内收而偏移，按下瞬间不会误判方向）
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
