using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 成就达成左侧滑入横幅（2027-01-01 主人需求：达成成就提示改成左侧滑出来的横幅，
/// 文案固定一行「有新的成就」，不写成就名字等细节）。
/// 仿 QuestDoneToast / NewMailToast 同款模式：从屏幕左外滑入到左侧停靠位，停留后向左滑出。
/// 停靠位在任务横幅（QuestDoneToast，YPos=320）下方，两者同时触发不重叠。
/// 纯代码插值（无 DOTween），用 Time.unscaledDeltaTime，不受暂停/时间缩放影响。
///
/// ⚠ Canvas 初始化不走 UICanvasSetup.ApplyPopup（原因同 QuestDoneToast.cs 类注释：
/// Apply 会跑 UiLayoutStretch.ApplyVerticalSplit，毁掉滑入动画）。手动套摄像机模式必要部分。
/// </summary>
public class AchievementDoneToast : MonoBehaviour
{
    const float SlideInTime = 0.30f;    // 快速滑入
    const float HoldTime = 4.0f;        // 停留 4 秒（与任务横幅一致）
    const float SlideOutTime = 0.35f;   // 向左滑出
    const float PadX = 18f;             // 左右内边距
    const float PadY = 10f;             // 上下内边距
    const int FontSize = 24;            // 与任务/邮件横幅同款字号
    const float YPos = 240f;            // 距顶基准：比任务横幅（320）更靠下，避开同帧双触发重叠
    const int SortOrder = 950;
    const float ToastScale = 1.0f;

    /// <summary>底框颜色：深褐色 + 半透明（与任务/邮件横幅同款，视觉统一）。</summary>
    static readonly Color PanelBgColor = new Color(0.20f, 0.13f, 0.07f, 0.6f);

    /// <summary>固定文案：只提示「有新的成就」，不展示成就名（主人 2027-01-01 口径）。</summary>
    const string Message = "有新的成就";

    enum Phase { In, Hold, Out, Done }

    static AchievementDoneToast _inst;

    Canvas _canvas;
    RectTransform _panel;
    Text _label;
    Phase _phase = Phase.Done;
    float _timer;
    float _xFinal;
    float _xOff;
    float _yFinal;

    /// <summary>弹一条「有新的成就」横幅。正在显示时重置停留计时（不排队，文案固定无意义排队）。</summary>
    public static void Show()
    {
        if (_inst == null) EnsureInstance();
        if (_inst == null) return;             // 相机未就绪等场景下静默跳过，不崩
        if (_inst._phase != Phase.Done)
        {
            _inst._phase = Phase.Hold;         // 已在播：续住停留时长
            _inst._timer = 0f;
            return;
        }
        _inst.PlayNext();
    }

    static void EnsureInstance()
    {
        if (_inst != null) return;
        var go = new GameObject("AchievementDoneToastRoot", typeof(Canvas), typeof(GraphicRaycaster));
        go.AddComponent<AchievementDoneToast>();
        DontDestroyOnLoad(go);
    }

    void Awake()
    {
        if (_inst != null && _inst != this) { Destroy(gameObject); return; }
        _inst = this;
        BuildCanvas();
        gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (_inst == this) _inst = null;
    }

    /// <summary>手动套摄像机模式必要项（不走 ApplyPopup，原因见类注释）。同 QuestDoneToast.BuildCanvas。</summary>
    void BuildCanvas()
    {
        _canvas = GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceCamera;
        _canvas.worldCamera = UICanvasSetup.ResolveUiCamera();
        _canvas.planeDistance = GameConfig.UI_PLANE_DISTANCE;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = SortOrder;

        var rt = (RectTransform)transform;
        rt.localScale = Vector3.one;
        rt.localPosition = Vector3.zero;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);

        var scaler = GetComponent<CanvasScaler>();
        if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.referenceResolution = new Vector2(GameConfig.DESIGN_WIDTH, GameConfig.DESIGN_HEIGHT);
        scaler.matchWidthOrHeight = DesignAspectLetterbox.ResolveUiMatch();

        BuildPanel();
    }

    void BuildPanel()
    {
        var panel = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(transform, false);
        _panel = panel.transform as RectTransform;
        // 锚画布左上角（pivot 左上）：与任务横幅同款停靠逻辑
        _panel.anchorMin = _panel.anchorMax = new Vector2(0f, 1f);
        _panel.pivot = new Vector2(0f, 1f);
        var img = panel.GetComponent<Image>();
        img.color = PanelBgColor;
        img.raycastTarget = false;

        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelGo.transform.SetParent(_panel, false);
        var lrt = labelGo.transform as RectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        _label = labelGo.GetComponent<Text>();
        _label.font = GameFonts.GetChinese();
        _label.text = "";
        _label.fontSize = FontSize;
        _label.alignment = TextAnchor.MiddleCenter;
        _label.color = Color.white;
        _label.supportRichText = false;
        _label.raycastTarget = false;
        _label.horizontalOverflow = HorizontalWrapMode.Overflow;
        _label.verticalOverflow = VerticalWrapMode.Overflow;
    }

    /// <summary>重设面板尺寸（底框按文字自适应），从屏外左侧起播。</summary>
    void PlayNext()
    {
        _label.text = Message;
        float wRaw = _label.preferredWidth + PadX * 2f;
        float hRaw = _label.preferredHeight + PadY * 2f;
        _panel.sizeDelta = new Vector2(wRaw, hRaw);
        _panel.localScale = Vector3.one * ToastScale;
        _xFinal = 0f;
        _xOff = -(wRaw * ToastScale);   // pivot 左缘对齐：向左挪放大后的总宽 = 完全出屏左
        // 与任务横幅同款换算：面板顶边距屏幕顶边 = H/2 − YPos − 2.5h（参考画布 720×1280 口径）
        _yFinal = -(GameConfig.DESIGN_HEIGHT * 0.5f - YPos - hRaw * 2f - hRaw * 0.5f);

        if (_canvas != null)
            _canvas.worldCamera = UICanvasSetup.ResolveUiCamera() ?? _canvas.worldCamera;

        _phase = Phase.In;
        _timer = 0f;
        gameObject.SetActive(true);
        _panel.anchoredPosition = new Vector2(_xOff, _yFinal);
    }

    void Update()
    {
        if (_phase == Phase.Done) return;
        float dt = Time.unscaledDeltaTime;
        _timer += dt;

        if (_phase == Phase.In)
        {
            float k = Mathf.Clamp01(_timer / SlideInTime);
            float e = 1f - (1f - k) * (1f - k);   // EaseOutQuad：快进慢出
            _panel.anchoredPosition = new Vector2(Mathf.Lerp(_xOff, _xFinal, e), _yFinal);
            if (_timer >= SlideInTime)
            {
                _phase = Phase.Hold;
                _timer = 0f;
                _panel.anchoredPosition = new Vector2(_xFinal, _yFinal);
            }
        }
        else if (_phase == Phase.Hold)
        {
            if (_timer >= HoldTime)
            {
                _phase = Phase.Out;
                _timer = 0f;
            }
        }
        else if (_phase == Phase.Out)
        {
            float k = Mathf.Clamp01(_timer / SlideOutTime);
            float e = k * k;                       // EaseInQuad：慢起快出，向左滑走
            _panel.anchoredPosition = new Vector2(Mathf.Lerp(_xFinal, _xOff, e), _yFinal);
            if (_timer >= SlideOutTime)
            {
                _phase = Phase.Done;
                gameObject.SetActive(false);
            }
        }
    }
}
