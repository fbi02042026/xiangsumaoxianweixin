using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 剧情对话窗：左右立绘 + 名牌 + 正文；可选 0~3 个选项；右上「跳过」。
/// AdvanceClick = 全屏近透明点击层：无选项时点任意处推进；有选项时禁用。
/// 立绘按 Sprite 自身像素大小显示，仅水平翻转面对面；对话框随界面宽度拉伸；
/// 我方/对方名牌挂在对话框上沿固定。资源在预制体里替换 Sprite。
/// </summary>
public partial class DialogueUI : MonoBehaviour
{
    public const int MaxChoices = 3;

    public static DialogueUI Instance { get; private set; }

    public bool IsVisible => gameObject.activeSelf;
    /// <summary>当前完整台词（供探针/文案匹配用）。排版插入的换行符会被剥掉，保证 Contains 关键词匹配不受影响。</summary>
    public string CurrentLine => dialogueText != null
        ? dialogueText.text.Replace("\n", string.Empty)
        : "";
    public bool HasChoicesVisible => _choicesVisible;
    /// <summary>打字机是否已播完当前句（情报问答等要等结束后再出选项）。</summary>
    public bool IsTypeComplete => _typeComplete;

    [Header("可替换贴图")]
    public Image sceneBackgroundImage;
    public Image dialogueBoxImage;
    public Image leftPortraitImage;
    public Image rightPortraitImage;
    public Image leftNamePlateImage;
    public Image rightNamePlateImage;
    public Image leftNameIcon;
    public Image rightNameIcon;
    public Image nextArrowImage;
    public Image storyPropImage;
    public Image[] choiceButtonImages = new Image[MaxChoices];

    [Header("文本")]
    public Text dialogueText;
    public Text leftNameText;
    public Text rightNameText;
    public Text[] choiceTexts = new Text[MaxChoices];

    [Header("交互")]
    public Button advanceButton;
    public Button skipButton;
    public Button[] choiceButtons = new Button[MaxChoices];
    public UnityEvent onAdvance;
    public UnityEvent onSkip;
    public ChoiceEvent onChoiceSelected;

    // —— 自动播放（AUTO）按钮：代码建，预制体里没有（2026-10-19 主人拍板加剧情自动播放）——
    Button _autoButton;
    Image _autoImage;
    Text _autoLabel;

    [Serializable]
    public class ChoiceEvent : UnityEvent<int> { }

    [Header("立绘朝向")]
    [Tooltip("立绘原图默认是否面朝右；若原图朝左则关掉，翻转逻辑会取反")]
    public bool portraitArtFacesRight = true;

    [Header("打字机")]
    public float typeCharsPerSecond = 24f;

    Action _onAdvance;
    Action _onSkip;
    Action<int> _onChoice;
    bool _wired;
    bool _choicesVisible;
    bool _soloMode;
    StoryPortraitLayout.Profile _portraitProfile;
    bool _layoutCached;
    bool _revealing;
    bool _skipReveal;
    bool _typing;
    bool _typeComplete;
    bool _arrowBounce;
    Coroutine _typeCo;
    Coroutine _propFadeCo;
    string _fullLineText;
    Vector2 _arrowBasePos;
    Image _bgDim;
    Image _revealBlack;
    Text _locationCaption;
    RectTransform _textClip;
    /// <summary>对话正文手动回看用的滚动容器（打字播完且文本溢出时才启用）。</summary>
    ScrollRect _dialogueScrollRect;
    string _initiatorName;
    string _otherName;
    StoryPortraitPresenter.LayoutSnapshot _leftPortraitLayout;
    StoryPortraitPresenter.LayoutSnapshot _rightPortraitLayout;
    RtLayout _leftPlateLayout;
    RtLayout _rightPlateLayout;
    /// <summary>对话框体原始尺寸（预制体口径），放大 5% 时以此为基准，避免每句台词重复累乘。</summary>
    Vector2 _dialogueBoxBaseSize;
    /// <summary>选项遮罩【2027-01-02 主人拍板】：出选项时不挪立绘，叠半透黑遮罩挡住人物（ShowChoices 显 / HideChoices 隐）。</summary>
    Image _choiceMask;

    struct RtLayout
    {
        public Vector2 amin, amax, pivot, pos;
        public Vector3 scale;
    }

    /// <summary>剧情对白正文字号。2026-10-10 主人拍板：字太小看费劲，28→32；
    /// 【2026-10-16 主人「剧情对话框里的字小1号」】32→31。
    /// 【2026-10-29 主人拍板「方案A·全对齐」】31→24：fusion-pixel 是 12px 点阵字体，
    /// 字号取 12 的倍数才能整像素对齐（24 在 720p/1080p/2K/3K 屏全部锐利），31 等非整倍发虚。
    /// 名牌/选项/跳过（预制体 m_FontSize）同日一并 26/32/28→24。要再调改这一个常量。
    /// 【2026-11-01 主人拍板「再大两号」】24→36（下一个 12 的整倍，两档 6px 步进）。
    /// 【2026-11-08】36→30。注意：30 不是 12 的整倍，点阵字体锐利度不如 24/36。
    /// 【2026-11-20 主人拍板「放大2号」】30→32。</summary>
    const int DialogueBodyFontSize = 32;

    // —— 中文断行【2026-11-29 根治：改真实换行，弃用零宽空格】——
    // 根因：UGUI 旧版 Text 只在空白处断词，中文整句被视为一个「词」，塞不下就整段推下一行，
    // 留下大片空白（截图「击败 Boss」独占一行、后句挤在下一行）。
    // 11-14 曾在汉字后插 U+200B 试图制造断点：fusion-pixel.ttf 里虽有该字形，UGUI 的
    // TextGenerator 却不认它是断行点，机制一直没真正生效 —— 逐句硬换行只是治标。
    // 现在改为在文字唯一入口按 label 实际字形宽度累加，超宽直接插真实 '\n'：
    // 不依赖字体/TextGenerator 断词，任何句子（含中英混排）都逐字填满，短句外观零变化。
    /// <summary>收尾禁则标点：不能落在行首，超宽时跟着前一个字留在当前行。</summary>
    const string CjkClosePunct = "，。！？；：、）】」』》〉”’…—%~％·";
    const float WrapEdgePad = 2f; // 右侧留 2px，防止边缘裁字

    /// <summary>按 label 实际可用宽度逐字累加排版，超宽插 '\n'；不动字号/颜色/对齐/prefab。</summary>
    static string WrapTextToWidth(string s, Text label)
    {
        if (string.IsNullOrEmpty(s)) return s ?? string.Empty;
        if (label == null || label.font == null) return s;

        float maxWidth = label.rectTransform.rect.width - WrapEdgePad;
        if (maxWidth <= 1f) return s; // rect 还没算出来（如刚激活的选项面板）：原样输出，不制造错断行

        // 【2026-11-30 修·1-7 强盗剧情首行只放「第 1」】本函数已经按真实字宽把每行排满了，
        // 这时 UGUI 自己的 Wrap 只会在「差 1~2 px」时再折一次：它把中文整句当成一个不可断的「词」，
        // 我们排满的那行（第 1 章的路口，一个提着大剑的家伙堵在道）它认为放不下 → 整个词连后面所有字
        // 一起推到下一行，只剩空格前的「第 1」留在首行（截图实锤）。
        // 行宽既然由本函数负责，显示就必须严格照插好的 '\n' 走 → 关掉二次折行。
        if (label.horizontalOverflow != HorizontalWrapMode.Overflow)
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

        int fontSize = label.fontSize;
        FontStyle style = label.fontStyle;
        // 动态字体：先把整段字请求进图集，否则 GetCharacterInfo 取不到字宽
        label.font.RequestCharactersInTexture(s, fontSize, style);

        var sb = new System.Text.StringBuilder(s.Length + 8);
        float lineWidth = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\n')
            {
                sb.Append(c);
                lineWidth = 0f;
                continue;
            }

            CharacterInfo info;
            float advance = label.font.GetCharacterInfo(c, out info, fontSize, style)
                ? info.advance
                : fontSize; // 取不到字形按全角估宽，断行策略不变

            if (lineWidth > 0f && lineWidth + advance > maxWidth && CjkClosePunct.IndexOf(c) < 0)
            {
                sb.Append('\n');
                lineWidth = 0f;
            }
            sb.Append(c);
            lineWidth += advance;
        }
        return sb.ToString();
    }
    const float LocBlackInDur = 0.55f;
    const float LocHoldDur = 2.0f;
    const float LocTextFadeDur = 1.1f;
    const float LocBgFadeDur = 1.15f;
    const float LocDimDur = 0.85f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (dialogueBoxImage == null)
            AutoBindFromHierarchy();
        if (leftPortraitImage != null) leftPortraitImage.preserveAspect = true;
        if (rightPortraitImage != null) rightPortraitImage.preserveAspect = true;
        if (dialogueText != null)
            dialogueText.fontSize = DialogueBodyFontSize;
        EnsureTextClip();
        if (nextArrowImage != null)
            _arrowBasePos = nextArrowImage.rectTransform.anchoredPosition;
        EnsureAutoButton();
        WireClicks();
        HideChoices();
    }

    void Update()
    {
        if (!_arrowBounce || nextArrowImage == null || !nextArrowImage.gameObject.activeSelf)
            return;
        float y = Mathf.Sin(Time.unscaledTime * 6f) * 8f;
        var rt = nextArrowImage.rectTransform;
        rt.anchoredPosition = _arrowBasePos + new Vector2(0f, y);
    }

    // —— 剧情震屏【2026-11-11 主人拍板「震惊时可以颤一下镜头」】——
    Coroutine _shakeCo;
    Vector2 _shakeBasePos;
    bool _shakeBaseCaptured;

    /// <summary>
    /// 剧情演出震屏：整窗小幅抖动后精确归位。unscaled 时间驱动（剧情期间 timeScale=0 也照抖）。
    /// 叠加触发先停旧抖并归位再重抖；藏窗（OnDisable）时协程被引擎停掉，位置同样手动归位，
    /// 否则下次 Show 会带着抖动中间值错位。
    /// </summary>
    public void PlayShake()
    {
        if (_shakeCo != null)
        {
            StopCoroutine(_shakeCo);
            _shakeCo = null;
        }
        RestoreShakeBase();
        var rt = transform as RectTransform;
        if (rt == null) return;
        _shakeBasePos = rt.anchoredPosition;
        _shakeBaseCaptured = true;
        _shakeCo = StartCoroutine(ShakeCo());
    }

    IEnumerator ShakeCo()
    {
        const float Dur = 0.45f;   // 单次时长（秒）
        const float Amp = 9f;      // 横向幅度（px，设计分辨率 720 宽下肉眼明显但不晕）
        var rt = transform as RectTransform;
        float t = 0f;
        while (t < Dur && rt != null && gameObject.activeInHierarchy)
        {
            float k = 1f - t / Dur;   // 线性衰减
            float dx = Mathf.Sin(t * 63f) * Amp * k;
            float dy = Mathf.Cos(t * 51f) * Amp * 0.4f * k;
            rt.anchoredPosition = _shakeBasePos + new Vector2(dx, dy);
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        RestoreShakeBase();
        _shakeCo = null;
    }

    void RestoreShakeBase()
    {
        if (!_shakeBaseCaptured) return;
        var rt = transform as RectTransform;
        if (rt != null) rt.anchoredPosition = _shakeBasePos;
        _shakeBaseCaptured = false;
    }

    void OnDisable()
    {
        // 协程随 SetActive(false) 被引擎停掉，位置必须手动归位。
        RestoreShakeBase();
        _shakeCo = null;
        // 【2026-12-22】入场协程同样被停掉：清 _entranceCo / 恢复立绘与对话框透明度，
        // 否则下一场对话的点击会被残留的 _entranceCo 一直吞掉。
        ResetEntranceState();
    }

    /// <summary>长段剧情开始前：刷新 Canvas/相机，避免回城后立绘不显示。</summary>
    public void PrepareForStoryBeat()
    {
        gameObject.SetActive(true);
        if (transform.localScale == Vector3.zero)
            transform.localScale = Vector3.one;
        transform.SetAsLastSibling();
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.StoryDialogue);
        Canvas.ForceUpdateCanvases();
        if (_layoutCached)
        {
            StoryPortraitPresenter.ResetHost(leftPortraitImage, _leftPortraitLayout);
            StoryPortraitPresenter.ResetHost(rightPortraitImage, _rightPortraitLayout);
        }
        else
            CacheLayoutsIfNeeded();
    }

    /// <summary>保留兼容；不再改对话框、正文区、名牌——这些以预制体为准。</summary>
    public void EnsureAdaptiveLayout()
    {
        if (leftPortraitImage != null) leftPortraitImage.preserveAspect = true;
        if (rightPortraitImage != null) rightPortraitImage.preserveAspect = true;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
