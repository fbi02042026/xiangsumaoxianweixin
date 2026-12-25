using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 引导提示。软引导不挡点击；硬引导四周遮罩挖空目标，手指滑向按钮。
/// </summary>
public class TutorialHintUI : MonoBehaviour
{
    public static TutorialHintUI Instance { get; private set; }

    CanvasGroup _group;
    Text _label;
    RectTransform _bannerRt;
    Image _bannerImage;   // 【2026-10-31】横幅底框 Image（自定义底框切换 / 还原都要动它）
    RectTransform _follow;
    RectTransform _holeRt;
    Button _holeButton;
    Image _pointerHand;
    RectTransform _pointerRt;
    RectTransform[] _dims;
    /// <summary>遮罩原色缓存：软遮罩(0.55)/硬遮罩(原色)切换时还原用，避免动到硬引导观感。</summary>
    Color[] _dimOriginalColors;
    /// <summary>【2026-12-22】本次 Show 是否启用「框外压暗、不吞点击」软遮罩（带目标+非硬+非气泡）。</summary>
    bool _softDim;
    GraphicRaycaster _raycaster;
    Vector2 _pointerTarget;
    Vector2 _swipeFrom;
    float _swipeT = 1f;
    bool _pointerActive;
    bool _hasPointerPos;
    /// <summary>true=手在按钮上方朝下指（默认），false=按钮上方放不下，退回下方朝上指。</summary>
    bool _pointerAbove = true;
    float _hideAt = -1f;
    float _bgLostAt = -1f;   // 切后台/失焦时刻（unscaledTime）；>0 表示自动隐藏计时已冻结
    bool _hard;
    /// <summary>上一次成功量到的目标矩形（引导条自身本地坐标）。</summary>
    bool _hasLastFollowRect;
    float _lastMinX, _lastMaxX, _lastMinY, _lastMaxY;
    const float SwipeDur = 0.45f;
    const float HandSize = 96f;
    /// <summary>
    /// 【2026-12-22 主人拍板】带目标软引导的压暗透明度：框外压到 0.55，字/手指/目标保持亮；
    /// 硬引导沿用遮罩原色（0.38）观感不动。项目铁律：全屏遮罩最多半透，不许盖死，故不上到 0.7+。
    /// </summary>
    const float SoftDimAlpha = 0.55f;
    /// <summary>引导条「打开」动画时长（秒）：短促展开 + 轻微回弹。</summary>
    const float OpenDur = 0.26f;
    /// <summary>展开进度：0=刚触发，1=完全展开。</summary>
    float _openT = 1f;
    const int DefaultSortOrder = GameConfig.UiSort.TutorialHint;
    // 2026-12-13 战斗 UI 整段下移到 130~375 后，软引导 240 已天然压过击败字(135)/血条(130)，
    // 故删除原战斗抬层特判（原 BattleGuideSortOrder = BattleHud+6 = 956）。
    const string PrefabResourcesPath = "Prefabs/UI/TutorialHintUI";
    /// <summary>
    /// 引导横幅底框（Resources 副本，与 TutorialPointerArt 同款口径）。
    /// 2026-10-10：底框原来只在编辑器按 Art 源目录加载，真机打包出来没有图、只剩一块纯色板，
    /// 这里补一份 Resources 副本，运行时按路径加载 —— 不是兜底补图，是补齐真机本来就缺的资源。
    /// </summary>
    const string BannerPlateResourcesPath = "UI/Tutorial/引导底框";
    /// <summary>
    /// 引导条文字字号。2026-10-10 主人要求「引导的字可以大点」：26 → 34。
    /// 红线：不改预制体/场景，字号一律由代码统一指定 ——
    /// Build()（代码搭 UI）与 TryBindFromHierarchy()（走预制体）两条路径都必须用这个值。
    /// </summary>
    const int HintFontSize = 32;
    /// <summary>
    /// 通用引导默认字色（浅黄 #FCFDBE）。Build() / TryBindFromHierarchy() /
    /// ApplyDefaultTextStyle() 三处共用这一个真值 —— 样式还原不许在别处再抄一份色值。
    /// </summary>
    static readonly Color HintTextColor = new Color(0xFC / 255f, 0xFD / 255f, 0xBE / 255f, 1f);
    /// <summary>
    /// 横幅内边距（文字四周留白）。2026-10-10 主人反馈「横幅要尽量大点，比字大，不要跟字一样大，看着不舒服」
    /// +「字都超出了」：左右 28→56、上下 18/10→40，横幅比文字大一圈，多行也不再顶出框外。
    /// 2026-11-07 主人当场「上下缩小 边框缩小点」：左右 56→40、上下 40→24 ——
    /// 框宽同步收窄 32 后文字可用宽度不变、行数不会变多，只是上下留白收掉一大截。
    /// 红线：Build() 与 TryBindFromHierarchy() 两条路径、以及 MeasureBannerHeight() 必须同值。
    /// </summary>
    const float BannerPadX = 40f;
    const float BannerPadY = 24f;
    /// <summary>气泡底框带底部尖角，文字整体上抬这么多（只平移，不改文字区高度）。</summary>
    const float BubbleTextLift = 20f;
    /// <summary>
    /// 引导横幅多行文案的行距（2026-10-10 主人：「多行字的时候字的上下间距拉开一点」）。
    /// Unity 默认 1.0；要再松/再紧改这一个常量。Build() 与 TryBindFromHierarchy() 两条路径都必须设。
    /// 2026-11-07 主人当场「还有这么多的空隙」：1.3→1.2 小幅收紧，不回退到 1.0。
    /// </summary>
    const float HintLineSpacing = 1.2f;
    /// <summary>
    /// 箭头气泡框固定尺寸（【2026-11-09 主人拍板】4 处气泡统一：框固定 400×192、颜色固定）。
    /// 来源 = 底图「像素风空白对话框指针.png」200×96 等比放大 2 倍；固定常量，不再按图宽实时推导
    /// （PlaceBanner 气泡分支直接用这两个值）。字号 / 字色以 BattleHeadTalkUI.BubbleFontSize /
    /// BubbleTextColor 为唯一真源，此处不另抄数值。
    /// </summary>
    const float BubbleBannerWidth = 400f;
    const float BubbleBannerHeight = 192f;

    // 【2026-11-24 主人「把箭头旋转90对着图标」】贴屏幕边引导专用：整框旋转 ±90°、尖角转到侧边正对目标。
    /// <summary>尖角尖端到目标中心的水平留白（逻辑像素）。</summary>
    const float SideTipGap = 8f;

    // ── 一次性自定义底框（【2026-10-31 主人拍板】抽奖引导用「像素风空白对话框指针」当底框）──
    /// <summary>下一次 Show 用的自定义底框；null = 用默认引导底框。Hide 时自动清空，其余引导不受影响。</summary>
    Sprite _bannerSpriteOverride;
    /// <summary>横幅 Image 当前挂的是不是 override（还原默认底框用）。</summary>
    bool _bannerSpriteApplied;
    /// <summary>
    /// 【2026-11-16 主人需求】一次性抬层：非 0 时下一次 Show 把画布层级抬到不低于该值
    /// （气泡要指 TownPopup 900 及以上的弹窗内控件时用 —— 软引导默认 240，会被弹窗整个盖住看不见）。
    /// Hide 时与 SetBannerSpriteOnce 同款一次性清空；0 = 不抬层，其余引导零影响。
    /// </summary>
    int _sortBoostOnce;
    /// <summary>
    /// 【2026-11-21 主人拍板】一次性无目标横幅高度比例：仅下一次 Show 的 PlaceBanner(null) 用，
    /// 默认 0（= 现有 0.32f 观感零变化）；Hide 自动还原。只调「选职业介绍」这一条，其余引导零影响。
    /// </summary>
    float _bannerNoTargetYRatioOnce;
    /// <summary>
    /// 【2026-11-16】一次性「气泡尖角朝上」：整条 banner 用 localScale.y=-1 镜像（尖角从底部挪到顶部），
    /// 气泡摆到目标下方、尖角朝上指上方按钮；文字节点再 localScale.y=-1 反向补翻保正立。Hide 自动还原。
    /// 0/false = 尖角朝下（现有全部引导的默认，观感零变化）。
    /// </summary>
    bool _bubblePointUpOnce;
    /// <summary>
    /// 【2026-11-25 主人需求】一次性「手指横着指 + 左右循环」：手指放到目标侧边水平指向，
    /// 到位后沿 X 轴来回摆动；只作用于带此标志的一条 Show，Hide 自动还原，其余引导零影响。
    /// </summary>
    bool _horizontalPointerOnce;
    /// <summary>
    /// 【2026-12-24 主人拍板「引导第一步用手在摇杆区域滑动」】一次性「摇杆区滑动」手势：
    /// 手指指尖落在目标区域（摇杆底部触控带）内、手身朝上（不占屏幕底边），沿 X 轴在目标矩形内左右来回滑。
    /// 只作用于带此标志的一条 Show，Hide 自动还原，其余引导零影响。
    /// </summary>
    bool _joystickSwipeOnce;
    float _joystickSwipeLeftX;
    float _joystickSwipeRightX;
    float _joystickSwipePhase;
    bool _joystickSwipeLoopStarted;
    /// <summary>
    /// 【2026-12-25 主人拍板「显示滑杆，手指画圈移动」】一次性「引导手指贴演示摇杆球画圈」：
    /// 手指落点每帧取 BattleJoystick.DemoFingerScreenPos，与摇杆球严格同源；只作用于带此标志的一条 Show，Hide 自动还原。
    /// </summary>
    bool _joystickCircleOnce;
    /// <summary>
    /// 【2026-12-24 主人拍板「这个时候不要只能操作摇杆」】一次性「不画软遮罩黑带」：
    /// 教摇杆那一步只出气泡 + 手指，四周不压暗、不挖空，玩家可正常点技能/按钮/背包（软引导本就不挡射线，
    /// 关掉纯视觉黑带免得看着像"只能操作摇杆"）。只作用于带此标志的一条 Show，Hide 自动还原。
    /// </summary>
    bool _noSoftDimOnce;
    /// <summary>
    /// 【2026-11-16 主人需求】一次性「点击任意处立即收掉」：收尾对话小提示 / 技能排序软引导用。
    /// Hide 时清空，其余引导零影响；短时武装门限防弹窗关闭那一下的残余点击误关。
    /// </summary>
    bool _tapToHideOnce;
    float _tapHideArmAt;

    /// <summary>设置一次性自定义底框：下一次 Show 生效，Hide 后还原默认引导底框。</summary>
    public void SetBannerSpriteOnce(Sprite sp)
    {
        _bannerSpriteOverride = sp;
    }

    /// <summary>一次性抬层：下一次 Show 生效（0 = 取消），Hide 后自动清空，其余引导不受影响。</summary>
    public void SetSortOrderOnce(int sortingOrder)
    {
        _sortBoostOnce = sortingOrder;
    }

    /// <summary>【2026-11-21】一次性无目标横幅高度比例：下一次 Show 生效，Hide 还原；0 = 用默认 0.32f。</summary>
    public void SetBannerNoTargetYRatioOnce(float ratio)
    {
        _bannerNoTargetYRatioOnce = ratio;
    }

    /// <summary>【2026-11-16】一次性尖角朝上：下一次气泡底图上下翻转、尖角指上方目标；Hide 后自动还原。</summary>
    public void SetBubblePointUpOnce(bool on = true)
    {
        _bubblePointUpOnce = on;
    }

    /// <summary>【2026-11-25】一次性横指 + 左右循环：下一次 Show 生效，Hide 后自动还原。</summary>
    public void SetHorizontalPointerOnce(bool on = true)
    {
        _horizontalPointerOnce = on;
    }

    /// <summary>【2026-12-24】一次性「摇杆区滑动」手势：下一次 Show 生效，Hide 后自动还原。</summary>
    public void SetJoystickSwipeOnce(bool on = true)
    {
        _joystickSwipeOnce = on;
    }

    /// <summary>【2026-12-25】一次性「手指贴演示摇杆球画圈」：下一次 Show 生效，Hide 后自动还原。</summary>
    public void SetJoystickCircleOnce(bool on = true)
    {
        _joystickCircleOnce = on;
    }

    /// <summary>【2026-12-24】一次性「不画软遮罩」：下一次 Show 生效，Hide 后自动还原。</summary>
    public void SetNoSoftDimOnce(bool on = true)
    {
        _noSoftDimOnce = on;
    }

    /// <summary>一次性「点击任意处立即收掉」：下一次 Show 生效，Hide 后自动清空。on=false = 取消。</summary>
    public void SetTapToHideOnce(bool on = true)
    {
        _tapToHideOnce = on;
        _tapHideArmAt = Time.unscaledTime + 0.25f;   // 武装门限：防弹窗关闭那一下的残余点击把刚弹出的提示秒关
    }

    // ── 单次排版覆盖（【2026-11-11 主人拍板】只调「拖动改顺序」这一条引导，全局常量一字不动）──
    /// <summary>一次 Show 的排版值。只经 Show 的可选参数传入，Hide 即清空；其余引导全走全局常量。</summary>
    public struct HintLayout
    {
        public int FontSize;
        public float PadX;
        public float PadY;
        public float LineSpacing;
        /// <summary>【2026-11-16】本条气泡底框宽（0 = 用全局 BubbleBannerWidth 400）。
        /// 只放宽「气泡要指屏幕边上的控件」这种场景：400 宽居中尖角必然被夹进屏内、指偏。</summary>
        public float BubbleWidth;
        /// <summary>【2026-11-16】本条气泡底框高（0 = 用全局 BubbleBannerHeight 192）。</summary>
        public float BubbleHeight;
        /// <summary>【2026-11-24 主人「把箭头旋转90对着图标」】一次性「气泡侧放」：
        /// 整框旋转 ±90°（与「尖角朝上」的 scale 镜像同源，这里改 rotation），尖角从底边转到左/右侧；
        /// 目标在屏幕左半 → 气泡落其右侧、尖角朝左，右半反之。贴边目标不再因出屏夹取把尖角推偏。
        /// 只作用于带此标志的一条 Show，Hide 随 layout 清空，其余引导零影响。</summary>
        public bool SideTipToTarget;
        /// <summary>【2026-11-25】一次性「气泡本体允许出屏、文字留在屏内」：
        /// 目标贴屏幕边时不再把气泡中心夹进屏内（尖角才能正对目标），文字用独立 x 偏移补偿回屏内。
        /// 只作用于带此标志的一条 Show，Hide 随 layout 清空，其余引导零影响。</summary>
        public bool BubbleAllowOffscreenKeepTextIn;
        /// <summary>【2026-11-25】一次性气泡水平偏移（正右负左，逻辑像素，默认 0 = 原样）：
        /// 只作用于 keepTextIn 分支，用来让气泡整体相对目标偏一点（尖角会跟着偏）。
        /// 只作用于带此值的一条 Show，Hide 随 layout 清空，其余引导零影响。</summary>
        public float BubbleOffsetX;
    }

    HintLayout? _activeLayout;
    /// <summary>本框覆盖行距前的原值；Hide / 下一条引导 Show 时原样还原，绝不外泄。</summary>
    float _lineSpacingBeforeOverride;
    bool _lineSpacingOverrideApplied;

    /// <summary>气泡引导有自己一套版式（400×192 + 26 号深灰），不吃这套排版覆盖。</summary>
    bool UseLayoutOverride => _activeLayout.HasValue && _bannerSpriteOverride == null;
    int CurFontSize => UseLayoutOverride ? _activeLayout.Value.FontSize : HintFontSize;
    float CurPadX => UseLayoutOverride ? _activeLayout.Value.PadX : BannerPadX;
    float CurPadY => UseLayoutOverride ? _activeLayout.Value.PadY : BannerPadY;
    float CurLineSpacing => UseLayoutOverride ? _activeLayout.Value.LineSpacing : HintLineSpacing;
    /// <summary>本条气泡底框尺寸：没传 override 就是全局 400×192（主人 2026-11-09 统一口径，一字不动）。</summary>
    float CurBubbleWidth => _activeLayout.HasValue && _activeLayout.Value.BubbleWidth > 0f
        ? _activeLayout.Value.BubbleWidth : BubbleBannerWidth;
    float CurBubbleHeight => _activeLayout.HasValue && _activeLayout.Value.BubbleHeight > 0f
        ? _activeLayout.Value.BubbleHeight : BubbleBannerHeight;

    /// <summary>本条是否侧放：带 SideTipToTarget 的气泡、且不与「尖角朝上」叠加（两者互斥）。</summary>
    bool SideTip => _bannerSpriteOverride != null && _activeLayout.HasValue
        && _activeLayout.Value.SideTipToTarget && !_bubblePointUpOnce;
    /// <summary>目标在屏幕左半 → 气泡放右侧、尖角朝左；右半反之。</summary>
    static bool SideBubbleOnRight(float targetX) => targetX <= 0f;

    /// <summary>Show 时按 override 换底框；没有 override 但上次挂过 override → 还原默认底框。</summary>
    void ApplyBannerSpriteForShow()
    {
        if (_bannerImage == null) return;
        if (_bannerSpriteOverride != null)
        {
            _bannerImage.sprite = _bannerSpriteOverride;
            // 【2026-10-31】自定义底框（「像素风空白对话框指针」这类**带尖角的气泡**）一律 Simple：
            // 九宫格拉宽会把底部尖角横向拉成宽扁三角，「指向按钮」就废了 —— 气泡按原图比例等比放大，
            // 尺寸由 PlaceBanner 的气泡分支给（宽=原宽×2，高按原比例）。
            _bannerImage.type = Image.Type.Simple;
            // 【2026-11-24 主人「旋转对了但要拉伸，高窄点宽度拉长」】侧放时气泡局部 rect 是竖的
            //（宽 130 × 高 270），旋转 90° 后在屏幕上横过来变 270 宽 × 130 高 —— 图片必须非等比
            // 铺满 rect，否则 preserveAspect 会把横图缩成竖 rect 中一条细横带。普通气泡照旧等比。
            // 【2026-11-25】气泡出屏 / 文字留屏：180×160 rect 必须非等比铺满，
            // 否则 200×96 底图等比塞进去只有 180×86 —— 文字溢出、尖角上移指不准开关。
            bool keepTextIn = _activeLayout.HasValue && _activeLayout.Value.BubbleAllowOffscreenKeepTextIn;
            _bannerImage.preserveAspect = !SideTip && !keepTextIn;
            _bannerImage.color = Color.white;
            // 【2026-11-16】尖角朝上：整条 banner localScale.y=-1 镜像（底图尖角从底挪到顶）；
            // 文字是 banner 子节点会被一起镜像，故文字自己再 localScale.y=-1 反向补翻，保持正立。
            float bannerFlipY = _bubblePointUpOnce ? -1f : 1f;
            if (_bannerRt != null) _bannerRt.localScale = new Vector3(1f, bannerFlipY, 1f);
            if (_label != null) _label.rectTransform.localScale = new Vector3(1f, bannerFlipY, 1f);
            _bannerSpriteApplied = true;
        }
        else if (_bannerSpriteApplied)
        {
            _bannerSpriteApplied = false;
            if (_bannerImage != null) _bannerImage.preserveAspect = false;
            TryApplyBannerPlate(_bannerImage);
        }
    }

    public static TutorialHintUI Ensure()
    {
        if (Instance != null) return Instance;

        GameObject go = null;
        var prefab = Resources.Load<GameObject>(PrefabResourcesPath);
        if (prefab != null)
        {
            go = Object.Instantiate(prefab);
            go.name = "TutorialHintUI";
        }
        if (go == null)
            go = new GameObject("TutorialHintUI");

        DontDestroyOnLoad(go);
        var ui = go.GetComponent<TutorialHintUI>();
        if (ui == null) ui = go.AddComponent<TutorialHintUI>();
        ui.EnsureBuilt();
        return ui;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureBuilt();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void EnsureBuilt()
    {
        if (_group != null && _label != null && _bannerRt != null) return;
        if (TryBindFromHierarchy()) return;
        Build();
    }

    bool TryBindFromHierarchy()
    {
        if (transform.Find("Banner") == null) return false;

        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, DefaultSortOrder);
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();
        _raycaster = GetComponent<GraphicRaycaster>();

        _group = gameObject.GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        if (_group.alpha > 0.99f) _group.alpha = 0f;
        if (_raycaster != null) _raycaster.enabled = false;

        _dims = new RectTransform[4];
        string[] names = { "DimTop", "DimBottom", "DimLeft", "DimRight" };
        for (int i = 0; i < 4; i++)
        {
            var t = transform.Find(names[i]) as RectTransform;
            _dims[i] = t;
            if (t != null) t.gameObject.SetActive(false);
        }

        var hole = transform.Find("Hole");
        if (hole != null)
        {
            _holeRt = hole as RectTransform;
            _holeButton = hole.GetComponent<Button>();
            if (_holeButton != null)
            {
                _holeButton.onClick.RemoveListener(OnHoleClicked);
                _holeButton.onClick.AddListener(OnHoleClicked);
            }
            hole.gameObject.SetActive(false);
        }

        var banner = transform.Find("Banner") as RectTransform;
        _bannerRt = banner;
        _bannerImage = banner != null ? banner.GetComponent<Image>() : null;
        if (banner != null)
        {
            var hint = banner.Find("HintText");
            if (hint != null) _label = hint.GetComponent<Text>();
            if (_label != null)
            {
                // 红线：不改预制体，字号在代码里统一指定。走预制体路径时不会执行 Build()，
                // 这里必须强制设一次，否则文字仍是预制体里的旧字号（改 Build() 对此路径无效）。
                _label.fontSize = HintFontSize;
                // 长的文案自动分两行：与 Build() 保持一致（预制体本身也是 Wrap/Overflow）
                _label.horizontalOverflow = HorizontalWrapMode.Wrap;
                _label.verticalOverflow = VerticalWrapMode.Overflow;
                _label.lineSpacing = HintLineSpacing;   // 2026-10-10 主人：多行时上下间距拉开一点
                if (_label.font == null)
                    _label.font = GameFonts.GetChinese();
                _label.color = HintTextColor;
                // 拉伸锚点：Top=10 / Bottom=18 / Left=Right=28（仅改 sizeDelta 且 pos=0 会变成上下各 14）
                var lrt = _label.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.offsetMin = new Vector2(BannerPadX, BannerPadY);
                lrt.offsetMax = new Vector2(-BannerPadX, -BannerPadY);
            }
        }

        var pointer = transform.Find("PointerHand");
        if (pointer != null)
        {
            _pointerRt = pointer as RectTransform;
            _pointerHand = pointer.GetComponent<Image>();
            pointer.gameObject.SetActive(false);
        }

        PlaceBanner(null);
        return _label != null && _bannerRt != null && _group != null;
    }

    void Build()
    {
        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, DefaultSortOrder);
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();
        _raycaster = GetComponent<GraphicRaycaster>();

        _group = gameObject.GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        _group.alpha = 0f;
        if (_raycaster != null) _raycaster.enabled = false;

        _dims = new RectTransform[4];
        string[] names = { "DimTop", "DimBottom", "DimLeft", "DimRight" };
        for (int i = 0; i < 4; i++)
        {
            var img = CreateImage(transform, names[i], new Color(0f, 0f, 0f, 0.38f));
            img.raycastTarget = true;
            _dims[i] = img.rectTransform;
            img.gameObject.SetActive(false);
        }

        var holeGo = new GameObject("Hole", typeof(RectTransform), typeof(Image), typeof(Button));
        holeGo.transform.SetParent(transform, false);
        _holeRt = holeGo.GetComponent<RectTransform>();
        var holeImg = holeGo.GetComponent<Image>();
        holeImg.color = new Color(1f, 1f, 1f, 0f);
        holeImg.raycastTarget = true;
        _holeButton = holeGo.GetComponent<Button>();
        _holeButton.transition = Selectable.Transition.None;
        _holeButton.onClick.AddListener(OnHoleClicked);
        holeGo.SetActive(false);

        var banner = CreateImage(transform, "Banner", Color.white);
        TryApplyBannerPlate(banner);
        _bannerImage = banner;   // 【2026-10-31】留引用：自定义底框切换 / 还原用
        _bannerRt = banner.rectTransform;
        _bannerRt.anchorMin = new Vector2(0.02f, 0.58f);
        _bannerRt.anchorMax = new Vector2(0.98f, 0.58f);
        _bannerRt.pivot = new Vector2(0.5f, 0.5f);
        _bannerRt.anchoredPosition = Vector2.zero;
        _bannerRt.sizeDelta = new Vector2(0f, 150f);

        // 红线：不改预制体，字号在代码里统一指定（与 TryBindFromHierarchy() 共用 HintFontSize）
        _label = CreateText(banner.transform, "HintText", "", HintFontSize, TextAnchor.MiddleCenter);
        _label.font = GameFonts.GetChinese();
        _label.color = HintTextColor;
        var lrt = _label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.offsetMin = new Vector2(BannerPadX, BannerPadY);
        lrt.offsetMax = new Vector2(-BannerPadX, -BannerPadY);
        _label.horizontalOverflow = HorizontalWrapMode.Wrap;
        _label.verticalOverflow = VerticalWrapMode.Overflow;
        _label.lineSpacing = HintLineSpacing;   // 2026-10-10 主人：多行时上下间距拉开一点
        var pointerGo = new GameObject("PointerHand", typeof(RectTransform), typeof(Image));
        pointerGo.transform.SetParent(transform, false);
        _pointerRt = pointerGo.GetComponent<RectTransform>();
        _pointerHand = pointerGo.GetComponent<Image>();
        _pointerHand.raycastTarget = false;
        _pointerHand.preserveAspect = true;
        _pointerRt.pivot = new Vector2(0.5f, 1f);
        _pointerRt.anchorMin = _pointerRt.anchorMax = new Vector2(0.5f, 0.5f);
        _pointerRt.sizeDelta = new Vector2(HandSize, HandSize);
        pointerGo.SetActive(false);

        GameFonts.ApplyToHierarchy(transform);
        if (_label != null && _label.font == null)
            _label.font = GameFonts.GetDefault();
        PlaceBanner(null);
    }

    static void TryApplyBannerPlate(Image banner)
    {
        if (banner == null) return;
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            var sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/引导/引导底框.png");
            if (sp != null)
            {
                banner.sprite = sp;
                // 2026-10-10：底框换暗黑奇幻框（四角星饰），横幅高度按字数自适应，
                // 九宫格有效时走 Sliced 只拉中段，避免整张连星饰一起变形。
                Vector4 bd = sp.border;
                banner.type = (bd.x + bd.y + bd.z + bd.w) > 0.01f
                    ? Image.Type.Sliced
                    : Image.Type.Simple;
                banner.color = Color.white;
                return;
            }
        }
#endif
        // 2026-10-10：真机走 Resources 副本拿底框（编辑器若没开 EditorFallback 也走这条）
        var rt = Resources.Load<Sprite>(BannerPlateResourcesPath);
        if (rt != null)
        {
            banner.sprite = rt;
            // 2026-10-10：底框换暗黑奇幻框（629×195，四角星饰），横幅高度 100~420 按字数自适应，
            // Simple 会把整张图连星饰一起拉变形 → 九宫格有效时走 Sliced，只拉中段。
            Vector4 bd = rt.border;
            banner.type = (bd.x + bd.y + bd.z + bd.w) > 0.01f
                ? Image.Type.Sliced
                : Image.Type.Simple;
            banner.color = Color.white;
            return;
        }
        banner.color = new Color(0.08f, 0.1f, 0.16f, 0.88f);
    }

    static Image CreateImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        return t;
    }

    public void ShowHard(string text, RectTransform highlight)
    {
        Show(text, highlight, -1f, hard: true);
    }

    public void Show(string text, RectTransform highlight = null, float autoHideSeconds = 8f)
    {
        Show(text, highlight, autoHideSeconds, hard: false);
    }

    public bool IsVisible => _group != null && _group.alpha > 0.05f && _label != null && !string.IsNullOrEmpty(_label.text);
    /// <summary>
    /// 【2026-12-24 主人拍板「有弹窗或者引导什么的时候摇杆要先屏蔽掉」】当前是否处于硬引导（带遮罩/接射线）。
    /// 只认 <c>_hard</c>：软引导（Show + 目标高亮，不挡射线）不屏蔽摇杆——教摇杆那一步本身就是软引导，不能自锁。
    /// </summary>
    public bool IsHardGuideActive => _hard;
    public string CurrentHint => _label != null ? _label.text : "";

    /// <summary>
    /// 按「当前是否气泡」应用字样式（【2026-11-09 主人拍板】4 处气泡统一口径的唯一判据）。
    /// <para>判据 = _bannerSpriteOverride != null：气泡走 BattleHeadTalkUI.BubbleFontSize /
    /// BubbleTextColor（26 号深灰，唯一真源，不在本类另抄数值）；普通引导走 HintFontSize /
    /// HintTextColor（34 号浅黄，保持不变）。字体为空时补 GameFonts.GetChinese()。</para>
    /// <para>【2026-11-08 样式泄漏根治】Show() 与 Hide() 都经 ApplyDefaultTextStyle 落到这里，
    /// 单例 _label 的样式永远由当前 override 决定，不会串到下一次引导。</para>
    /// </summary>
    void ApplyTextStyleForCurrentMode()
    {
        if (_label == null) return;
        bool bubble = _bannerSpriteOverride != null;
        _label.fontSize = bubble ? BattleHeadTalkUI.BubbleFontSize : CurFontSize;
        // 【2026-11-11】只在本框覆盖态写行距，并记住原值；退出覆盖态立刻还原，
        // 既不碰其它引导的既有行距，也不把本框的 1.15 留在单例上串给下一条。
        if (UseLayoutOverride)
        {
            if (!_lineSpacingOverrideApplied)
            {
                _lineSpacingBeforeOverride = _label.lineSpacing;
                _lineSpacingOverrideApplied = true;
            }
            _label.lineSpacing = CurLineSpacing;
        }
        else if (_lineSpacingOverrideApplied)
        {
            _label.lineSpacing = _lineSpacingBeforeOverride;
            _lineSpacingOverrideApplied = false;
        }
        _label.color = bubble ? BattleHeadTalkUI.BubbleTextColor : HintTextColor;
        if (_label.font == null) _label.font = GameFonts.GetChinese();
    }

    /// <summary>按当前模式还原字样式（Show 起步 / Hide 收尾共用；内部复用同一判据与真源）。</summary>
    void ApplyDefaultTextStyle()
    {
        ApplyTextStyleForCurrentMode();
    }

    /// <summary>
    /// 【2026-11-09 新口径】保留公开签名与 3 个调用点：Show() 已按判据自动应用气泡样式，
    /// 这里幂等地再应用同一套气泡样式并 RefreshLayout()，不写死任何字号 / 色值。
    /// Hide() 里 ApplyDefaultTextStyle() 先于清 override 执行，判据仍为气泡 → 还原成气泡样式；
    /// 下一次 Show 再由 ApplyTextStyleForCurrentMode 按新 override 重设，逻辑自洽。
    /// </summary>
    public void ApplyBattleTalkTextStyle()
    {
        ApplyTextStyleForCurrentMode();
        RefreshLayout();
    }

    public void Show(string text, RectTransform highlight, float autoHideSeconds, bool hard,
        HintLayout? layout = null, bool ignoreHeadTalkGuard = false)
    {
        // 【2026-11-25】结算指路气泡专用单次放行：结算界面已出完，头顶台词残留不该再吞框；
        // 默认 false，既有调用一律保持原守卫，台词演出零影响。
        if (!ignoreHeadTalkGuard && BattleHeadTalkUI.Instance != null && BattleHeadTalkUI.Instance.IsShowing)
            return;

        _activeLayout = layout;   // 【2026-11-11】本次 Show 的排版；null = 走全局常量，其余引导零影响
        EnsureBuilt();
        ApplyDefaultTextStyle();      // 【2026-11-08 方案 A】本次 Show 从默认字起步，杜绝上次抽奖气泡的深灰小字泄漏
        ApplyBannerSpriteForShow();   // 【2026-10-31】有 override 换自定义底框，没有且上次换过 → 还原默认
        ApplyTextStyleForCurrentMode();   // 【2026-11-09】按「是否气泡」定字样式：气泡 26/深灰，普通 34/浅黄
        bool targetChanged = highlight != _follow;
        string prevHint = _label != null ? _label.text : "";
        if (_label != null) _label.text = text ?? "";
        // 只在「换了说法」或「从隐藏变为显示」时重播展开动画，避免同一句被反复 Show 时抖动
        bool wasHidden = string.IsNullOrEmpty(prevHint) || _group == null || _group.alpha < 0.05f;
        if (wasHidden || !string.Equals(prevHint, _label != null ? _label.text : ""))
            // 【2026-11-16】方案 b：尖角朝上气泡不播展开动画 —— UpdateOpenMotion 会覆写 localScale，
            // 会把镜像用的 -1 冲掉；_openT 直接置 1 跳过动画。
            _openT = (_bannerSpriteOverride != null && (_bubblePointUpOnce || SideTip)) ? 1f : 0f;
        _follow = highlight;
        // 换了目标就丢掉旧矩形：避免新目标还没量到时，横幅短暂停在旧目标的位置上
        if (targetChanged) _hasLastFollowRect = false;
        // 【2026-12-22 主人拍板】带目标软引导也压暗：只有字/手指/目标亮，其余暗掉。
        // 判据 = 软引导(非 hard) + 有目标 + 非气泡底框（气泡自带尖角指路，不叠遮罩）。
        // 软遮罩只画视觉、不开射线（见下方 raycaster 仍 = hard），点哪都照常穿透，绝不影响操作。
        // 【2026-12-24】教摇杆那一步关掉软遮罩黑带：只出气泡 + 手指，不压暗四周、不挖空，
        // 玩家照常点技能/按钮/背包（软引导本就不挡射线，纯视觉黑带会让人误以为"只能操作摇杆"）。
        _softDim = !hard && highlight != null && _bannerSpriteOverride == null && !_noSoftDimOnce;
        // 没有目标就不能上硬引导：否则全屏挡住点击又没有挖空，直接卡死
        _hard = hard && highlight != null;
        hard = _hard;
        ApplySortForHighlight(highlight, hard);
        // 【2026-11-16】一次性抬层：气泡要指 900 层弹窗里的控件时，默认 240 会被整个盖住。
        if (_sortBoostOnce > 0)
        {
            var boostCanvas = GetComponent<Canvas>();
            if (boostCanvas != null)
                boostCanvas.sortingOrder = Mathf.Max(boostCanvas.sortingOrder, _sortBoostOnce);
        }
        // 2026-12-13 战斗 UI 整段下移到 130~375 后，软引导 240 已天然压过击败字(135)/血条(130)，
        // 故删除原战斗抬层特判（原 956）；抬层只保留上面 ApplySortForHighlight 的硬引导与 _sortBoostOnce。
        _group.alpha = 1f;
        _group.blocksRaycasts = hard;
        _group.interactable = hard;
        // 软引导绝不能挡点击：Raycaster 只认硬引导，软遮罩(_softDim)也让关掉——遮罩纯视觉不吞点击。
        if (_raycaster == null) _raycaster = GetComponent<GraphicRaycaster>();
        if (_raycaster != null) _raycaster.enabled = hard;
        _hideAt = autoHideSeconds < 0f ? -1f : Time.unscaledTime + autoHideSeconds;
        _bgLostAt = -1f;   // 重新展示：解冻计时（2026-10-27 切后台冻结用）
        // 【2026-12-22】软遮罩：视觉上照常画四周黑带挖空，但不设 Hole、不接射线。
        // 软引导时 dims 必须在下面 RefreshLayout 摆位后仍是 active，故这里就打开；
        // 颜色由 ApplyDimColors 统一压到 SoftDimAlpha（硬引导维持原色）。
        ApplyDimColors(_softDim);
        SetDimsActive(hard || _softDim);
        if (_holeRt != null)
            _holeRt.gameObject.SetActive(hard && highlight != null);
        if (!hard && !_softDim)
            ForceClearBlockers();
        RefreshLayout();
        // 【2026-10-31】气泡底框自带尖角指向目标，再叠一只手就是两个指针 → 气泡模式不显示手指。
        if (_bannerSpriteOverride != null)
            HidePointer();
        else if (highlight != null && (targetChanged || !_pointerActive))
            BeginSwipeToTarget();
        else if (highlight == null)
            HidePointer();
    }

    /// <summary>硬引导盖过目标所在 Canvas（如 TownPopup 选职页）。</summary>
    void ApplySortForHighlight(RectTransform highlight, bool hard)
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) return;
        int order = DefaultSortOrder;
        if (hard && highlight != null)
        {
            var followCanvas = highlight.GetComponentInParent<Canvas>();
            if (followCanvas != null)
                order = Mathf.Max(order, followCanvas.sortingOrder + 10);
            else
                order = Mathf.Max(order, GameConfig.UiSort.TownPopup + 10);
        }
        canvas.sortingOrder = order;
    }

    void RestoreDefaultSort()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            canvas.sortingOrder = DefaultSortOrder;
    }

    /// <summary>确保软引导/隐藏后不留遮罩挡底栏。</summary>
    void ForceClearBlockers()
    {
        SetDimsActive(false);
        if (_holeRt != null) _holeRt.gameObject.SetActive(false);
        if (_group != null)
        {
            _group.blocksRaycasts = false;
            _group.interactable = false;
        }
        if (_raycaster == null) _raycaster = GetComponent<GraphicRaycaster>();
        if (_raycaster != null) _raycaster.enabled = false;
    }

    public void Hide()
    {
        _hard = false;
        // 【2026-12-22】软遮罩状态复位 + 遮罩色还原原色，防 0.55 串到下一条硬引导
        _softDim = false;
        ApplyDimColors(false);
        _activeLayout = null;           // 【2026-11-11】先清覆盖：ApplyDefaultTextStyle 按无覆盖态还原行距
        ApplyDefaultTextStyle();        // 【2026-11-08 方案 A】一次性字样式到此为止（自动隐藏也走这里）
        _bannerSpriteOverride = null;   // 【2026-10-31】一次性自定义底框到此为止（自动隐藏也走这里）
        _sortBoostOnce = 0;             // 【2026-11-16】一次性抬层同上：Hide 即还原默认层级
        _bannerNoTargetYRatioOnce = 0f; // 【2026-11-21】一次性无目标横幅高度比例：Hide 还原默认 0.32f
        _bubblePointUpOnce = false;     // 【2026-11-16】一次性尖角朝上同上
        _horizontalPointerOnce = false; // 【2026-11-25】一次性横指 + 左右循环同上
        _joystickSwipeOnce = false;     // 【2026-12-24】一次性摇杆区滑动手势同上
        _joystickSwipeLoopStarted = false;
        _joystickSwipePhase = 0f;
        _joystickCircleOnce = false;    // 【2026-12-25】一次性画圈手势同上
        _noSoftDimOnce = false;         // 【2026-12-24】一次性不画软遮罩同上
        // 【2026-11-16】banner 的 localScale 由下方 636 行还原；文字补翻节点须在此显式还原，防串到下一条引导。
        if (_label != null) _label.rectTransform.localScale = Vector3.one;
        _tapToHideOnce = false;         // 【2026-11-16】一次性点击收掉同上：Hide 即失效
        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;
        }
        _hideAt = -1f;
        _bgLostAt = -1f;
        _follow = null;
        _hasLastFollowRect = false;
        _openT = 1f;
        if (_bannerRt != null) _bannerRt.localScale = Vector3.one;
        // 【2026-11-24】侧放旋转 / 中心锚点复位：不还原会串到下一条引导（含普通横幅）
        if (_bannerRt != null) _bannerRt.localRotation = Quaternion.identity;
        if (_label != null)
        {
            var lrt = _label.rectTransform;
            lrt.localRotation = Quaternion.identity;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.pivot = new Vector2(0.5f, 0.5f);
        }
        ForceClearBlockers();
        HidePointer();
        RestoreDefaultSort();
    }

    // ── 切后台/失焦冻结自动隐藏计时（2026-10-27 主人「切出去打字一会回来引导消失了」）──
    // 根因：_hideAt 用 Time.unscaledTime 定值，回前台时 unscaledTime 已累加后台时长 → Update 判定到点即 Hide。
    // 修法：失焦/暂停记录时刻并冻结，回前台把后台时长补回 _hideAt（计时从离开处继续，不吞进度）。幂等：重复失焦不重复记。
    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) FreezeHideTimer();
        else ResumeHideTimer();
    }

    void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus) FreezeHideTimer();
        else ResumeHideTimer();
    }

    void FreezeHideTimer()
    {
        if (_hideAt > 0f && _bgLostAt < 0f) _bgLostAt = Time.unscaledTime;
    }

    void ResumeHideTimer()
    {
        if (_bgLostAt > 0f)
        {
            if (_hideAt > 0f) _hideAt += (Time.unscaledTime - _bgLostAt);
            _bgLostAt = -1f;
        }
    }

    /// <summary>
    /// 设置弹窗等高层弹窗打开时收掉软引导（2026-11-01 主人：点设置弹出的时候不要出现抽奖提示）。
    /// 硬引导不收 —— 那是引导流程自己的事，收了引导局会卡死。
    /// </summary>
    public void HideSoft()
    {
        if (_hard) return;
        Hide();
    }

    /// <summary>设置弹窗等更高层 UI 打开时，暂时关掉硬遮罩挡点击。</summary>
    public void SetHardBlocking(bool on)
    {
        _hard = on && _follow != null;
        if (_group != null)
        {
            _group.blocksRaycasts = _hard;
            _group.interactable = _hard;
        }
        if (_raycaster == null) _raycaster = GetComponent<GraphicRaycaster>();
        if (_raycaster != null) _raycaster.enabled = _hard;
        SetDimsActive(_hard);
        if (_holeRt != null)
            _holeRt.gameObject.SetActive(_hard && _follow != null);
        if (!_hard)
            ForceClearBlockers();
    }

    void OnHoleClicked()
    {
        if (!_hard || _follow == null) return;
        var btn = _follow.GetComponent<Button>();
        if (btn == null) btn = _follow.GetComponentInParent<Button>();
        if (btn != null && btn.interactable)
            btn.onClick.Invoke();
    }

    /// <summary>
    /// 【2026-11-25】本次点击是否落在界面按钮上（含按钮子节点）。
    /// 用 EventSystem 现有射线结果，不新开射线、不改射线层；命中任何 Button/可点控件即算「点出了别的界面」。
    /// </summary>
    static bool TapHitUiButton()
    {
        var es = EventSystem.current;
        if (es == null) return false;
        var data = new PointerEventData(es);
        data.position = Input.mousePosition;
        if (Input.touchCount > 0) data.position = Input.GetTouch(0).position;
        var hits = new List<RaycastResult>();
        es.RaycastAll(data, hits);
        for (int i = 0; i < hits.Count; i++)
        {
            var go = hits[i].gameObject;
            if (go == null) continue;
            if (go.GetComponentInParent<Button>() != null) return true;
        }
        return false;
    }

    /// <summary>点任意处（鼠标左键 / 首指触摸按下），与 FirstRunGuide.ScreenTapped 同款裸输入。</summary>
    static bool ScreenTapped()
    {
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
        return false;
    }

    void Update()
    {
        if (_group == null || _group.alpha < 0.01f) return;
        // 【2026-12-22】软遮罩(_softDim)虽非硬引导，也要放行 dims/挖空，否则每帧被清掉画不出来。
        if (!_hard && !_softDim)
            ForceClearBlockers();
        if (_hideAt > 0f && Time.unscaledTime >= _hideAt)
        {
            Hide();
            return;
        }
        // 【2026-11-16】一次性点击收掉：收尾对话提示 / 技能排序软引导；武装门限内不响应，防残余误触
        if (_tapToHideOnce && Time.unscaledTime >= _tapHideArmAt && ScreenTapped())
        {
            Hide();
            return;
        }

        // 【2026-11-25 主人拍板】软引导：玩家点出别的界面按钮就立刻收掉，别压在新界面上。
        // 硬引导（引导关流程）与故意抬到弹窗之上的引导（SetSortOrderOnce）照旧不动。
        if (!_hard && _sortBoostOnce <= 0 && Time.unscaledTime >= _tapHideArmAt
            && ScreenTapped() && TapHitUiButton())
        {
            Hide();
            return;
        }
        RefreshLayout();
        UpdateOpenMotion();
        UpdatePointerMotion();
    }

    /// <summary>
    /// 【2026-12-22】首次使用时缓存四条遮罩的原色（预制体 / Build 两路径都覆盖）。
    /// 之后软遮罩把 alpha 压到 SoftDimAlpha，硬引导与纯软引导还原此原色，互不串味。
    /// </summary>
    void CacheDimColors()
    {
        if (_dimOriginalColors != null) return;
        Color[] colors = new Color[_dims != null ? _dims.Length : 4];
        for (int i = 0; i < colors.Length; i++)
        {
            Image img = _dims != null && i < _dims.Length && _dims[i] != null
                ? _dims[i].GetComponent<Image>() : null;
            colors[i] = img != null ? img.color : new Color(0f, 0f, 0f, 0.38f);
        }
        _dimOriginalColors = colors;
    }

    /// <summary>
    /// 【2026-12-22】按本次引导是否软遮罩设置遮罩颜色：软=0.55 压暗，硬/普通=原色。
    /// 只改 alpha，RGB 沿用原色（保持黑带色调一致）；_dims 为空时静默跳过。
    /// </summary>
    void ApplyDimColors(bool soft)
    {
        if (_dims == null) return;
        CacheDimColors();
        for (int i = 0; i < _dims.Length; i++)
        {
            if (_dims[i] == null) continue;
            var img = _dims[i].GetComponent<Image>();
            if (img == null) continue;
            Color c = i < _dimOriginalColors.Length ? _dimOriginalColors[i] : img.color;
            img.color = soft ? new Color(c.r, c.g, c.b, SoftDimAlpha) : c;
        }
    }

    void SetDimsActive(bool on)
    {
        if (_dims == null) return;
        for (int i = 0; i < _dims.Length; i++)
        {
            if (_dims[i] != null)
                _dims[i].gameObject.SetActive(on);
        }
    }

    void RefreshLayout()
    {
        if (!HasUsableFollow())
        {
            // 目标没了（换场景 / 节点被隐藏或重建）：必须收掉遮罩与挖空，
            // 否则四条黑带会盖在新界面上、并且全屏挡点击。
            // 但**横幅要沿用上一次的位置** —— 原来这里直接 PlaceBanner(null)，
            // 会把引导条甩到「无目标」的默认位置（root 高度 +32%，屏幕偏上），
            // 表现就是「拖动技能顺序的引导跑到场景上面去了」（G）。
            SetDimsActive(false);
            if (_holeRt != null) _holeRt.gameObject.SetActive(false);
            HidePointer();
            if (_hasLastFollowRect)
                PlaceForRect(_lastMinX, _lastMaxX, _lastMinY, _lastMaxY, ghost: true);
            else
                PlaceBanner(null);
            return;
        }

        if (!TryGetFollowLocalRect(out float minX, out float maxX, out float minY, out float maxY))
            return;   // 这一帧量不到就保持上一帧画面，不要乱跳

        _hasLastFollowRect = true;
        _lastMinX = minX;
        _lastMaxX = maxX;
        _lastMinY = minY;
        _lastMaxY = maxY;
        PlaceForRect(minX, maxX, minY, maxY, ghost: false);
    }

    /// <summary>
    /// 目标是否还可用。注意必须用 Unity 的 null 比较：
    /// 目标 RectTransform 被 Destroy 后，引用本身不为 null，但 == null 成立。
    /// </summary>
    bool HasUsableFollow()
    {
        if (_follow == null) return false;
        var go = _follow.gameObject;
        return go != null && go.activeInHierarchy;
    }

    /// <summary>
    /// 按目标矩形摆放遮罩 / 挖空 / 手指 / 横幅。
    /// ghost=true 表示目标已失效，只沿用位置，**不画任何遮挡**（避免挡住点击）。
    /// </summary>
    void PlaceForRect(float rawMinX, float rawMaxX, float rawMinY, float rawMaxY, bool ghost)
    {
        float pad = 8f;
        float minX = rawMinX - pad;
        float maxX = rawMaxX + pad;
        float minY = rawMinY - pad;
        float maxY = rawMaxY + pad;

        var root = transform as RectTransform;
        if (root == null) return;
        float left = root.rect.xMin;
        float right = root.rect.xMax;
        float bot = root.rect.yMin;
        float top = root.rect.yMax;

        // 【2026-12-22】软遮罩也要挖空：软引导(_softDim)同样画四周黑带、给目标留亮洞。
        bool punch = (_hard || _softDim) && !ghost;

        if (punch && _dims != null && _dims.Length == 4)
        {
            PlaceStrip(_dims[0], left, right, maxY, top);
            PlaceStrip(_dims[1], left, right, bot, minY);
            PlaceStrip(_dims[2], left, minX, minY, maxY);
            PlaceStrip(_dims[3], maxX, right, minY, maxY);
            SetDimsActive(true);
        }
        else
        {
            SetDimsActive(false);
        }

        if (_holeRt != null)
        {
            // 【2026-12-22】Hole 是转发点击的按钮，只允许硬引导设；软遮罩只要视觉挖空，
            // 不设 Hole，否则透明按钮会吞掉目标点击。软遮罩下目标本来就点得到（射线未开）。
            bool showHole = _hard && !ghost;
            _holeRt.gameObject.SetActive(showHole);
            if (showHole) PlaceStrip(_holeRt, minX, maxX, minY, maxY);
        }

        if (ghost)
        {
            HidePointer();
            PlaceBannerGhost(rawMinX, rawMaxX, rawMinY, rawMaxY);
            return;
        }

        float centerX = (minX + maxX) * 0.5f;

        // 指尖始终落在 anchoredPosition 上（pivot 顶部）：
        // 上方模式旋转 180°，手身往上伸，不会盖住按钮；上方塞不下才退回下方朝上指。
        float handH = _pointerRt != null ? _pointerRt.sizeDelta.y : HandSize;
        const float gap = 10f;
        if (_joystickCircleOnce)
        {
            // 【2026-12-25】画圈演示：手身朝上（旋转 180°，指尖落在 anchoredPosition），
            // 落点由 UpdatePointerMotion 每帧贴住演示摇杆球，这里先给目标区域中心作初始位。
            _pointerAbove = true;
            _pointerTarget = ClampPointerTarget(root, new Vector2(centerX, (minY + maxY) * 0.5f));
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }
        else if (_joystickSwipeOnce)
        {
            // 【2026-12-24】摇杆区滑动：指尖落在目标矩形内（触控带中线），手身朝上（旋转 180°，不占屏幕底边），
            // 左右界取目标矩形内缩 12%（再夹进屏内），UpdatePointerMotion 在两点之间平滑往返。
            _pointerAbove = true;
            float cy = Mathf.Clamp((minY + maxY) * 0.5f, bot + 12f, top - handH - 8f);
            _pointerTarget = ClampPointerTarget(root, new Vector2(centerX, cy));
            float halfHandW = (_pointerRt != null ? _pointerRt.sizeDelta.x : HandSize) * 0.5f;
            float minBound = root.rect.xMin + halfHandW + 6f;
            float maxBound = root.rect.xMax - halfHandW - 6f;
            float inset = (maxX - minX) * 0.12f;
            _joystickSwipeLeftX = Mathf.Clamp(minX + inset, minBound, maxBound);
            _joystickSwipeRightX = Mathf.Clamp(maxX - inset, minBound, maxBound);
            if (_joystickSwipeRightX < _joystickSwipeLeftX)
                _joystickSwipeRightX = _joystickSwipeLeftX;
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }
        else if (_horizontalPointerOnce)
        {
            // 【2026-11-25】横指：手放到目标侧边（贴屏幕左的任务栏 → 手在右侧朝左指），
            // 指尖（pivot 在顶部）落在 anchoredPosition，旋转 ±90° 改指向。
            bool placeRight = centerX <= 0f;
            _pointerAbove = false;   // 手在侧边，不占上方空间，横幅不预留手部让位
            _pointerTarget = new Vector2(placeRight ? maxX + gap : minX - gap, (minY + maxY) * 0.5f);
            _pointerTarget = ClampPointerTarget(root, _pointerTarget);
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, placeRight ? 90f : -90f);
        }
        else
        {
            _pointerAbove = (maxY + gap + handH) <= (top - 8f);
            if (_pointerAbove)
                _pointerTarget = new Vector2(centerX, maxY + gap);
            else
                _pointerTarget = new Vector2(centerX, minY - gap);
            _pointerTarget = ClampPointerTarget(root, _pointerTarget);
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, _pointerAbove ? 180f : 0f);
        }

        // 气泡模式没有手，横幅不需要给手让位（让位会把气泡推离按钮，尖角就指不上了）
        // 【2026-11-16】尖角朝上：气泡摆到目标下方、尖角指上方按钮 → 目标传上沿 maxY
        bool pointUp = _bannerSpriteOverride != null && _bubblePointUpOnce;
        PlaceBanner(new Vector2(centerX, pointUp ? maxY : minY), maxY, top, bot,
            _bannerSpriteOverride != null ? 0f : (_pointerAbove ? handH + gap : 0f));
    }

    /// <summary>目标失效时的横幅落位：贴着上一次目标的下沿，不再用「无目标」的屏幕偏上默认值。</summary>
    void PlaceBannerGhost(float minX, float maxX, float minY, float maxY)
    {
        var root = transform as RectTransform;
        if (root == null || _bannerRt == null) return;
        PlaceBanner(new Vector2((minX + maxX) * 0.5f, minY), maxY,
                    root.rect.yMax, root.rect.yMin, 0f);
    }

    /// <summary>文字横幅：高度随文字行数自适应（下限 100 不改变原观感，上限 340 防刷屏）。</summary>
    void PlaceBanner(Vector2? target, float targetTop = 0f, float top = 0f, float bot = 0f,
        float extraTopClearance = 0f)
    {
        if (_bannerRt == null) return;
        var root = transform as RectTransform;
        if (root == null) return;

        // 【2026-11-25】一次性「气泡出屏 / 文字留屏」：只对本条 Show 生效，Hide 随 layout 清空。
        bool keepTextIn = _bannerSpriteOverride != null && !SideTip
            && _activeLayout.HasValue && _activeLayout.Value.BubbleAllowOffscreenKeepTextIn;

        // 左右各留 8px（2026-10-10 主人要横幅尽量大：原各 12px）
        // 2026-11-07 主人当场「边框缩小点」：左右各留 24px，720 逻辑宽下框宽 704→672；
        // BannerPadX 同步 56→40，文字可用宽度仍是 592，行数不会被挤多。
        float width = Mathf.Max(280f, root.rect.width - 48f);
        // 2026-09-28 主人反馈：字多时溢出底框 —— 高度改为按文字实测行高自适应（原写死 100）。
        float bannerH = MeasureBannerHeight(width);
        // 【2026-10-31】气泡模式（自定义底框 = 带尖角的气泡）：按原图比例等比放大到 2 倍宽
        //（正常 720 宽屏 → 400×192），高度跟着比例走、不按文字自适应 —— 像素气泡拉伸会变形；
        // 水平对准目标中心，让底部尖角正好指在目标上（原来 x 恒为 0，只能指屏幕中线）。
        float x = 0f;
        if (_bannerSpriteOverride != null)
        {
            width = CurBubbleWidth;
            bannerH = CurBubbleHeight;
            if (target.HasValue)
            {
                if (SideTip)
                {
                    // 侧放：整框旋 90°，屏幕显示宽 = 原高度；尖角在侧边正中，
                    // 气泡中心按「显示宽/2 + 留白」推开，尖角即落在目标中心旁 SideTipGap。
                    float displayW = bannerH;
                    x = target.Value.x + (SideBubbleOnRight(target.Value.x) ? 1f : -1f)
                        * (displayW * 0.5f + SideTipGap);
                    x = Mathf.Clamp(x, root.rect.xMin + displayW * 0.5f + 4f,
                                       root.rect.xMax - displayW * 0.5f - 4f);
                }
                else if (keepTextIn)
                {
                    // 【2026-11-25】气泡本体允许出屏：中心直接对齐目标，尖角严丝合缝；
                    // 文字靠下面的 offset 补偿留在屏内，不跟着气泡出屏。
                    // 【2026-11-25 追加】一次性水平偏移：只按本条 layout 给的值挪，默认 0 = 原样。
                    x = target.Value.x + (_activeLayout.HasValue ? _activeLayout.Value.BubbleOffsetX : 0f);
                }
                else
                    x = Mathf.Clamp(target.Value.x,
                                    root.rect.xMin + width * 0.5f + 8f,
                                    root.rect.xMax - width * 0.5f - 8f);
            }
        }
        _bannerRt.anchorMin = _bannerRt.anchorMax = new Vector2(0.5f, 0.5f);
        _bannerRt.pivot = new Vector2(0.5f, 0.5f);
        _bannerRt.sizeDelta = new Vector2(width, bannerH);

        // 【2026-11-07 主人当场「直接让字往上点就行」】气泡底框下方有尖角，文字整体上抬一点；
        // 上下 offset 同加一个值 = 纯平移，文字区高度不变、两行字不会被挤压。普通引导不上抬。
        // 放在 PlaceBanner：每次 Show 都经过，Hide 清掉 override 后下一次普通引导自动还原。
        if (_label != null)
        {
            var lrt = _label.rectTransform;
            // 【2026-11-16】窄气泡（单条覆盖 250×120）里 20px 会顶到上边框 → 按气泡高度等比缩放；
            // 默认 192 高时系数正好 1，四条 400×192 气泡的观感一个像素不动。
            // 【2026-11-16】局部镜像修正：文字节点被 localScale.y=-1 反向补翻后，其 offset 的 y 方向
            // 也跟着镜像（+offsetMin.y 变成屏幕下方），故尖角朝上时 lift 取 +BubbleTextLift 才是原来的屏幕位移。
            float lift = _bannerSpriteOverride != null
                ? (_bubblePointUpOnce ? BubbleTextLift : BubbleTextLift) * (bannerH / BubbleBannerHeight) : 0f;
            // 【2026-11-24】侧放时整框旋 90°，文字节点反向补翻后其局部轴 = 屏幕轴：
            // 中心锚点 + 屏幕尺寸（旋转后屏幕上 = 270 宽 × 130 高的横向气泡）。
            // 文字整体沿屏幕水平方向让出 CurPadX 给侧边尖角；父旋转 ∓90° 时屏幕水平 = 父局部 ±y，
            // 两种选边方向都恰是父局部 y 增大，故 anchoredPosition.y 统一取 +CurPadX。
            if (SideTip && target.HasValue)
            {
                float screenW = bannerH - CurPadX * 2f;
                float screenH = width - CurPadY * 2f;
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.sizeDelta = new Vector2(screenW, screenH);
                lrt.anchoredPosition = new Vector2(0f, CurPadX);
            }
            else
            {
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
                // 【2026-11-25】气泡出屏时文字单独补偿回屏内：气泡中心 x 可能贴边或出屏，
                // 文字中心夹到 [屏左+半宽+8, 屏右-半宽-8]，差值就是文字区整体平移量。
                float textShiftX = 0f;
                if (keepTextIn && target.HasValue)
                {
                    float textHalf = (width - CurPadX * 2f) * 0.5f;
                    float safeCenter = Mathf.Clamp(x,
                        root.rect.xMin + textHalf + 8f,
                        root.rect.xMax - textHalf - 8f);
                    textShiftX = safeCenter - x;
                }
                lrt.offsetMin = new Vector2(CurPadX + textShiftX, CurPadY + lift);
                lrt.offsetMax = new Vector2(-CurPadX + textShiftX, -CurPadY + lift);
            }
        }

        bool hasText = _label != null && !string.IsNullOrEmpty(_label.text);
        _bannerRt.gameObject.SetActive(hasText);

        if (!target.HasValue)
        {
            // 【2026-11-21 主人拍板】选职业介绍要把横幅上移一点，用一次性比例出口，只此一条生效；
            // 0 = 走原默认 0.32f，其余引导观感零变化。
            float yRatio = _bannerNoTargetYRatioOnce > 0f ? _bannerNoTargetYRatioOnce : 0.32f;
            _bannerRt.anchoredPosition = new Vector2(x, root.rect.height * yRatio);
            // 【2026-11-24】侧放是有目标的一次性形态；无目标一律回正，防旋转/锚点串到别的引导
            _bannerRt.localRotation = Quaternion.identity;
            if (_label != null)
            {
                var lrt = _label.rectTransform;
                lrt.localRotation = Quaternion.identity;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
            }
            return;
        }

        float half = bannerH * 0.5f;
        float y;
        if (SideTip)
        {
            // 侧放：旋转后屏幕高 = 原宽度(130)，横向宽扁 → 整框可以留在屏内，尖角在侧边中央对准目标中心。
            float displayHalf = width * 0.5f;
            y = (target.Value.y + targetTop) * 0.5f;
            y = Mathf.Clamp(y, bot + displayHalf + 12f, top - displayHalf - 12f);
            float angle = SideBubbleOnRight(target.Value.x) ? -90f : 90f;
            _bannerRt.localRotation = Quaternion.Euler(0f, 0f, angle);
            if (_label != null) _label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
        }
        else
        {
            _bannerRt.localRotation = Quaternion.identity;
            if (_label != null) _label.rectTransform.localRotation = Quaternion.identity;
            // 手在按钮上方时，横幅要让开整只手，否则字压在手背上
            // 【2026-11-16】尖角朝上：气泡摆到目标下方（target.Value.y 此刻是目标上沿），尖角指上方按钮
            if (_bubblePointUpOnce)
                y = target.Value.y - 24f - half;
            else
            {
                y = targetTop + 24f + extraTopClearance + half;
                if (y + half > top - 12f)
                    y = target.Value.y - 24f - half;
            }
            y = Mathf.Clamp(y, bot + half + 12f, top - half - 12f);
        }
        _bannerRt.anchoredPosition = new Vector2(x, y);
    }

    /// <summary>
    /// 【2026-11-23 主人「这类都给我统一，上下要有正常空隙」】横幅上下留白唯一真源。
    /// 取「通用留白 BannerPadY」与「底框九宫格上下边框」的较大者：底框上下边框是贴图上的装饰边（引导底框 55/45），
    /// 留白小于它，字就压在金边和星角上 —— 这也是「有的框看着没空隙」的原因。
    /// 所有普通引导（三职业介绍 / 战斗提示 / 抽奖提示…）都走这一个数，行数多少都只有一个观感。
    /// 气泡模式（自定义底框）高度固定 400×192，不读这里。
    /// </summary>
    float BannerPadYByArt()
    {
        float pad = CurPadY;
        if (_bannerImage == null) return pad;
        var sp = _bannerImage.sprite;
        if (sp == null) return pad;
        float k = _bannerImage.pixelsPerUnit;   // = canvas.referencePPU / sprite.ppu，边框换成本地单位就是这个系数
        if (k <= 0.001f) return pad;
        var bd = sp.border;                     // x=左 y=下 z=右 w=上（贴图像素）
        return Mathf.Max(pad, Mathf.Max(bd.y, bd.w) / k);
    }

    /// <summary>按当前文案与横幅宽度量文字实际高度 + 上下留白（留白见 BannerPadYByArt）。</summary>
    float MeasureBannerHeight(float bannerWidth)
    {
        // 2026-10-10 主人反馈：横幅要尽量大、字不能顶出框外 ——
        // 下限 100→150（单行时框也够大，不贴着字），上限 420→460（长文案照样塞得下）。
        // 2026-11-07 主人当场「上下缩小」：下限 150→120（短文案不再空一大截），上限不动。
        const float minH = 120f;
        const float maxH = 460f;
        if (_label == null || string.IsNullOrEmpty(_label.text)) return minH;
        float textW = Mathf.Max(40f, bannerWidth - CurPadX * 2f); // 与 HintText 左右边距对应
        var settings = _label.GetGenerationSettings(new Vector2(textW, 9999f));
        float pref = _label.cachedTextGeneratorForLayout.GetPreferredHeight(_label.text, settings);
        if (pref <= 0f) return minH;
        // 【2026-11-23 主人「上下要有正常空隙 / 每个都一样」·真根因】
        // pref 是「屏幕像素」高度：动态字体下 TextGenerator 的 scaleFactor = Text.pixelsPerUnit = canvas.scaleFactor，
        // 而这里要写进 sizeDelta（逻辑单位）。不换算回来，同一条文案在 720×1280 上是 154、在 1240×2772 上算成 334，
        // 上下白出一大截；行数越多白得越多 —— 所以同一批框里每个都不一样高。
        float ppu = _label.pixelsPerUnit;
        if (ppu > 0.01f) pref /= ppu;
        // 上下各留 padY，再多给 8 抵消行距取整误差
        float padY = BannerPadYByArt();
        return Mathf.Clamp(Mathf.CeilToInt(pref) + padY * 2f + 8f, minH, maxH);
    }

    void BeginSwipeToTarget()
    {
        if (_pointerRt == null) return;
        var sprite = TutorialPointerArt.Get();
        if (sprite == null) return;

        _pointerHand.sprite = sprite;
        _pointerHand.SetNativeSize();
        var native = _pointerRt.sizeDelta;
        float scale = HandSize / Mathf.Max(native.x, native.y, 1f);
        _pointerRt.sizeDelta = native * scale;
        _pointerRt.gameObject.SetActive(true);
        _pointerActive = true;

        var root = transform as RectTransform;
        if (_joystickCircleOnce)
        {
            // 【2026-12-25】画圈演示：跳过入场缓动，直接进逐帧贴合摇杆球
            _pointerRt.anchoredPosition = _pointerTarget;
            _swipeT = 1f;
            _hasPointerPos = true;
            return;
        }
        if (_joystickSwipeOnce)
        {
            // 【2026-12-24】摇杆区滑动：从目标区域左端入场，先滑到右端，再在左右界之间往返循环。
            _swipeFrom = new Vector2(_joystickSwipeLeftX, _pointerTarget.y);
            _joystickSwipeLoopStarted = false;
            _joystickSwipePhase = 0f;
        }
        else
        {
            _swipeFrom = _hasPointerPos
                ? _pointerRt.anchoredPosition
                : new Vector2(root.rect.xMin + 80f, root.rect.center.y);
        }
        _swipeT = 0f;
        _hasPointerPos = true;
    }

    void UpdatePointerMotion()
    {
        if (!_pointerActive || _pointerRt == null) return;

        if (_joystickCircleOnce)
        {
            // 【2026-12-25】手指贴着演示摇杆球画圈：球心屏幕坐标 → 引导画布本地坐标，两处严格同源
            var hintRoot = transform as RectTransform;
            var joy = BattleJoystick.Instance;
            if (joy != null && joy.DemoActive)
            {
                var canvas = GetComponent<Canvas>();
                Camera cam = canvas != null ? canvas.worldCamera : UICanvasSetup.ResolveUiCamera();
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        hintRoot, joy.DemoFingerScreenPos, cam, out var local))
                {
                    _pointerRt.anchoredPosition = ClampPointerTarget(hintRoot, local);
                    return;
                }
            }
            // 演示已收（玩家开始自己推摇杆）就原地轻微浮动，不再乱追
            _pointerRt.anchoredPosition = ClampPointerTarget(hintRoot, _pointerTarget);
            return;
        }

        Vector2 pos;
        if (_swipeT < 1f)
        {
            _swipeT = Mathf.Clamp01(_swipeT + Time.unscaledDeltaTime / SwipeDur);
            float e = 1f - Mathf.Pow(1f - _swipeT, 3f);
            Vector2 dst = _joystickSwipeOnce
                ? new Vector2(_joystickSwipeRightX, _pointerTarget.y)
                : _pointerTarget;
            pos = Vector2.Lerp(_swipeFrom, dst, e);
        }
        else if (_joystickSwipeOnce)
        {
            // 【2026-12-24】摇杆区滑动：滑到右端后接续往返（相位从 1 起 → 先滑回左端再折返）
            if (!_joystickSwipeLoopStarted)
            {
                _joystickSwipeLoopStarted = true;
                _joystickSwipePhase = 1f;
            }
            _joystickSwipePhase += Time.unscaledDeltaTime * 0.9f;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(_joystickSwipePhase, 1f));
            pos = new Vector2(Mathf.Lerp(_joystickSwipeLeftX, _joystickSwipeRightX, t), _pointerTarget.y);
        }
        else if (_horizontalPointerOnce)
        {
            // 【2026-11-25】横指到位后左右循环：沿 X 轴来回摆动（默认引导仍是上下浮动，零影响）
            float x = Mathf.Sin(Time.unscaledTime * 6f) * 12f;
            pos = _pointerTarget + new Vector2(x, 0f);
        }
        else
        {
            float y = Mathf.Sin(Time.unscaledTime * 6f) * 10f;
            pos = _pointerTarget + new Vector2(0f, y);
        }

        var root = transform as RectTransform;
        _pointerRt.anchoredPosition = ClampPointerTarget(root, pos);
    }

    /// <summary>引导条「打开」动画：纵向展开 + 轻微回弹，结束后恢复原始缩放。</summary>
    void UpdateOpenMotion()
    {
        if (_bannerRt == null) return;
        if (_openT >= 1f)
        {
            // 【2026-11-16】方案 b：尖角朝上时静止态 localScale.y 须保持 -1，不能被动画复位冲成 +1。
            Vector3 restScale = _bubblePointUpOnce ? new Vector3(1f, -1f, 1f) : Vector3.one;
            if (_bannerRt.localScale != restScale) _bannerRt.localScale = restScale;
            return;
        }
        _openT = Mathf.Clamp01(_openT + Time.unscaledDeltaTime / OpenDur);
        // 起点给一点高度，避免第一帧完全塌陷看不见
        float e = Mathf.Max(0.08f, EaseOutBack(_openT));
        _bannerRt.localScale = new Vector3(1f, e, 1f);
        if (_openT >= 1f) _bannerRt.localScale = Vector3.one;
    }

    /// <summary>EaseOutBack：末尾轻微过冲后回弹，让展开有「打开」的手感。</summary>
    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float p = t - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    void HidePointer()
    {
        _pointerActive = false;
        _swipeT = 1f;
        if (_pointerRt != null) _pointerRt.gameObject.SetActive(false);
    }

    /// <summary>
    /// 量目标矩形，量不到时强制回流一次再量。
    /// 目标节点经常被整体重建（ClearChildren + 重新摆 chip），那一帧 LayoutGroup 还没回流，
    /// 直接判定「量不到」会让引导条保持旧位置甚至跳回默认值。
    /// </summary>
    bool TryGetFollowLocalRect(out float minX, out float maxX, out float minY, out float maxY)
    {
        if (MeasureFollowLocalRect(out minX, out maxX, out minY, out maxY))
            return true;
        if (_follow != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_follow);
            return MeasureFollowLocalRect(out minX, out maxX, out minY, out maxY);
        }
        return false;
    }

    bool MeasureFollowLocalRect(out float minX, out float maxX, out float minY, out float maxY)
    {
        minX = maxX = minY = maxY = 0f;
        var root = transform as RectTransform;
        if (root == null || _follow == null) return false;

        var followCanvas = _follow.GetComponentInParent<Canvas>();
        var hintCanvas = GetComponent<Canvas>();
        Camera hintCam = hintCanvas != null ? hintCanvas.worldCamera : UICanvasSetup.ResolveUiCamera();
        Camera followCam = followCanvas != null ? followCanvas.worldCamera : hintCam;
        if (followCam == null) followCam = hintCam;

        var corners = new Vector3[4];
        _follow.GetWorldCorners(corners);
        minX = minY = float.MaxValue;
        maxX = maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(followCam, corners[i]);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, hintCam, out var local);
            minX = Mathf.Min(minX, local.x);
            maxX = Mathf.Max(maxX, local.x);
            minY = Mathf.Min(minY, local.y);
            maxY = Mathf.Max(maxY, local.y);
        }
        return maxX > minX && maxY > minY;
    }

    Vector2 ClampPointerTarget(RectTransform root, Vector2 p)
    {
        if (root == null) return p;
        float halfW = (_pointerRt != null ? _pointerRt.sizeDelta.x : HandSize) * 0.5f;
        float handH = _pointerRt != null ? _pointerRt.sizeDelta.y : HandSize;
        float minX = root.rect.xMin + halfW + 6f;
        float maxX = root.rect.xMax - halfW - 6f;
        float minY, maxY;
        if (_pointerAbove)
        {
            // 旋转 180°：指尖在锚点，手身往上伸，顶部要留出整只手
            minY = root.rect.yMin + 8f;
            maxY = root.rect.yMax - handH - 8f;
        }
        else
        {
            // pivot 在顶部：锚点往下才是手掌，底部要留出整只手的高度
            minY = root.rect.yMin + handH + 8f;
            maxY = root.rect.yMax - 16f;
        }
        return new Vector2(Mathf.Clamp(p.x, minX, maxX), Mathf.Clamp(p.y, Mathf.Min(minY, maxY), maxY));
    }

    static void PlaceStrip(RectTransform rt, float xmin, float xmax, float ymin, float ymax)
    {
        if (rt == null) return;
        float w = Mathf.Max(0f, xmax - xmin);
        float h = Mathf.Max(0f, ymax - ymin);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2((xmin + xmax) * 0.5f, (ymin + ymax) * 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.localScale = Vector3.one;
        rt.gameObject.SetActive(w > 0.5f && h > 0.5f);
    }
}
