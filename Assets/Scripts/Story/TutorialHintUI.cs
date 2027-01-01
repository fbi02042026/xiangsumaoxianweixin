using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 引导提示。软引导不挡点击；硬引导四周遮罩挖空目标，手指滑向按钮。
/// </summary>
public partial class TutorialHintUI : MonoBehaviour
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

    /// <summary>
    /// 【2026-12-31 主人拍板】一次性「软引导期间点 UI 按钮不秒收」：
    /// 用于「通关第 5 关引导勾选自动」气泡——它就浮在底部技能栏上方，玩家手还在面板附近乱点，
    /// 原「软引导点出任何按钮即收」会把它秒关（体感不到 1 秒）。开启后本条气泡在读满/点空前不被按钮点击收掉。
    /// 只作用于带此标志的一条 Show，Hide 自动还原；其余引导零影响。
    /// </summary>
    bool _noTapToHideOnButtonOnce;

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

    /// <summary>【2026-12-31】一次性「软引导期间点 UI 按钮不秒收」：下一次 Show 生效，Hide 后自动还原。</summary>
    public void SetNoTapToHideOnButtonOnce(bool on = true)
    {
        _noTapToHideOnButtonOnce = on;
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
        /// <summary>【2026-12-31】一次性气泡垂直偏移（正上负下，逻辑像素，默认 0 = 原样）：
        /// 只作用于气泡模式（带自定义底框、非侧放）的定位，与 anchoredPosition.y 同向。
        /// 只作用于带此值的一条 Show，Hide 随 layout 清空，其余引导零影响。</summary>
        public float BubbleOffsetY;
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
    /// <summary>【2026-12-31】当前这条软引导是否带「不秒收」粘性（通关第 5 关自动气泡）：头顶台词等旁路收引导时让位。</summary>
    public bool IsStickySoftHint => _noTapToHideOnButtonOnce;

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
        {
            // 【2026-12-31 自检修正】Show 没生效时清掉本次一次性标志，防残留给正在显示的另一条引导。
            _noTapToHideOnButtonOnce = false;
            return;
        }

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
        _noTapToHideOnButtonOnce = false; // 【2026-12-31】一次性点按钮不秒收同上：Hide 即失效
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
        // 【2026-12-31】带 _noTapToHideOnButtonOnce 的本条气泡（通关第 5 关引导勾选自动）除外：
        // 它正浮在底部技能栏上方，玩家手在附近乱点不该被秒收，读满/点空才收。
        if (!_hard && !_noTapToHideOnButtonOnce && _sortBoostOnce <= 0 && Time.unscaledTime >= _tapHideArmAt
            && ScreenTapped() && TapHitUiButton())
        {
            Hide();
            return;
        }
        RefreshLayout();
        UpdateOpenMotion();
        UpdatePointerMotion();
    }

}
