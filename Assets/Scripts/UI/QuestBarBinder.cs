using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面任务栏绑定器（2026-10-26 主人拍板：任务统一走主界面任务栏，旧 QuestHudBar 保持停用）。
///
/// 把美术搭的「任务栏」（GuildHallUI → LeftBar → 任务栏）接到 QuestBarData 上：
///   · 三行按名字找：主线 / 支线 / 日常 —— 找不到正文 Text 或缺行就 LogError + dump 子节点，不静默；
///   · 【2026-10-29 主人拍板「等引导完了后再出现任务栏」】引导未完成整条任务栏隐藏（三行+黑底+折叠按钮），
///     完成那一刻整栏点亮 + 补播逐行弹入；老号进场景时引导已完成，不受影响；
///   · 没有支线 → 隐藏支线行、日常行【真位移】补位到支线原位 + 黑底缩一截（2026-10-29 主人需求
///     「日常任务没有补位」；三行绝对定位，SetSiblingIndex 挪不动）；支线回来 → 还原位置与高度；
///   · 【2026-12-19 主人拍板两行制】支线行不再单列：Bind 时整体挪到主线行正下方（支线岛也算
///     主线任务里，追加显示），点主线段跳主线、点支线段跳支线岛（两段点击路由各自照旧）；
///     日常行补位/黑底逻辑不变——支线行隐藏时日常仍上移到支线原位。
///   · 行点击走 QuestJumpRouter（绝不让点击没反应；跳转失败回退展开 QuestPanelUI）；
///   · 折叠按钮（2026-10-26 主人提醒）：点一下把整栏收起来，再点展开还原；折叠态纯会话内，不写存档；
///     支线显隐联动与折叠态互不干扰；
///     【2026-10-29 二轮主人拍板】收起后整个任务栏视觉上只剩折叠按钮：三行全收 + 黑底整个藏掉 +
///     按钮世界坐标实测贴屏左（旧静态公式没算按钮锚点在 panl 中心与 LeftBar 偏移，收起后离屏边有空隙）；
///     按钮运行时整体等比缩小到 0.4（50% 再缩 20%，预制体不动）；纵向跟随可见行中心（2 行补位时上移半行距）。
///   · 0.5s 轮询刷新文案（与 MainQuestSystem.Tick 同频，纯读不结算）。
///
/// ⚠ 行结构（2026-10-26 主人发的层级图定稿）：任务栏 = pan / Dim / 折叠 / Tile / 主线 / 支线 / 日常，
///   每行 = Icon / Name（行名标签）/ Info（正文，绑这个刷文案）/ 前往（点击跳转，绑这个）。
///   「Info」「前往」找不到时退回按名字/首个 Text 的老判法兜美术改版，兜不上会 LogError dump。
/// </summary>
public class QuestBarBinder : MonoBehaviour
{
    const string BarNode = "任务栏";
    const string RowMain = "主线";
    const string RowSide = "支线";
    const string RowDaily = "日常";
    const float RefreshInterval = 0.5f;

    /// <summary>折叠按钮的候选节点名（美术叫哪个都能接上；全对不上会 LogError dump 让人看见）。</summary>
    static readonly string[] FoldNodeNames = { "折叠", "收起", "Fold", "Collapse", "箭头", "Arrow" };

    Transform _rowMain, _rowSide, _rowDaily;
    Text _mainText, _sideText, _dailyText;
    /// <summary>当前任务栏实例（回主界面闲置引导定位主线行用，2026-11-25）。</summary>
    public static QuestBarBinder Instance { get; private set; }
    /// <summary>主线行 RectTransform（回主界面闲置引导横指用，2026-11-25）。</summary>
    public RectTransform MainRowRect => _rowMain as RectTransform;
    RectTransform _dimRt;            // 黑底真身 = panl/Dim（2026-10-27 修复折叠不收缩：原改「任务栏」节点无效）
    Vector2 _dimBaseSize, _dimBasePos;   // Dim 的预制体基准（从 base 重算，不累加）
    RectTransform _foldRt;           // 折叠按钮（黑底收缩后的依附目标）
    Transform _barRoot;              // 任务栏根节点（引导期整栏隐藏用，2026-10-29）
    float _sideBaseY, _dailyBaseY;   // 支线/日常行预制体基准 y（日常补位真位移用，2026-10-29）
    bool _popPlayed;                 // 逐行弹入是否已启动（引导完成后只补播一次）
    float _foldY;                    // 折叠按钮纵向基准（panl 空间，prefab 原值）
    float _foldX = -1f;              // 折叠按钮展开态基准 x（panl 空间）；<0 = 未捕获
    float _foldEdgeX;               // 收起态贴屏左 x（收起那一刻 SnapFoldEdgeX 用世界坐标实测反推）
    /// <summary>折叠按钮收起后贴屏左的留白（按钮视觉左缘离屏幕左缘的设计像素）。</summary>
    const float FoldEdgeLeftInset = 8f;
    /// <summary>折叠按钮整体缩放（2026-11-01 主人拍板「再缩小20%」→ 0.72×0.8=0.576；预制体不动）。</summary>
    const float FoldButtonScale = 0.576f;
    /// <summary>
    /// 折叠按钮热区外扩（2026-11-01 修「任务栏收起后不好打开、点偏误碰前台小姐」）：
    /// 按钮 0.576 缩放后热区只剩 ~50×28 设计像素，收起位贴屏左又整块落在看板立绘 show
    /// （1171×1345×0.7 ≈ 820×961，锚点画布中心偏上）的射线矩形里——点偏一点射线就穿到
    /// show（show 运行时挂了 Button，点它＝戳前台小姐说话），既打不开任务栏又误触看板。
    /// 负值 Image.raycastPadding 把热区向四周各扩 FoldHitPad 像素，视觉与预制体不动；
    /// 扩展区若压到任务行，行在 panl 里晚于折叠节点（层级更高），行点击不受影响。
    /// </summary>
    const float FoldHitPad = 30f;
    bool _collapsed;                 // 折叠态（会话内，不写存档）
    bool _appliedCollapsed, _appliedSideVisible = true;   // 上次实际套到 UI 的状态（变了才动 UI）
    bool _lastSideVisible = true;    // 最近一次刷新算出的支线可见性（折叠按钮切换时用）
    bool _warnedNoSideRow;
    float _timer;

    // ── 完成态表现（2026-12-30 主人拍板）：主线/日常行「已完成未领取」时 行变暗 + 任务条中间显示「任务完成」图标 ──
    /// <summary>完成态变暗系数：行内图元原色 × 该系数（只压 RGB，alpha 不动；从原色算，不累乘）。</summary>
    const float DoneDimFactor = 0.55f;
    /// <summary>「任务完成」图标资源（Resources 路径，与任务栏其它图同目录）。</summary>
    const string ArtTaskDonePath = "UI/Art/Main/任务栏/任务完成";
    /// <summary>图标在行内的位置（行中心锚点系）与尺寸：落在「正文右缘 ~ 前往箭头左缘」的空位。
    /// 【2026-12-30 二轮】主人「图标可再大点 再往左点」：42→54，x 215→190（想再调只改这两个值）。</summary>
    static readonly Vector2 DoneMarkPos = new Vector2(190f, -13f);
    const float DoneMarkSize = 54f;

    // ── 盖章动效（2026-12-30 主人「任务完成时要有个盖章的动效：先变暗，然后这个图标从大瞬间变小回弹一下」）──
    /// <summary>盖章起手图标倍数（行先变暗，图标以大姿态悬一下再砸下）。</summary>
    const float StampStartScale = 2.6f;
    /// <summary>大图标悬停一拍（秒）：先把变暗和图标亮相看清，再瞬间缩小。</summary>
    const float StampHoldSec = 0.07f;
    /// <summary>大图标瞬间缩小（秒）：从大缩到略小于基准（压过一点像盖章落印）。</summary>
    const float StampDropSec = 0.10f;
    /// <summary>缩到底后的回弹归位（秒）：OutBack 带过冲回一下再精确回 1。</summary>
    const float StampBounceSec = 0.16f;
    /// <summary>瞬间缩小的落点（相对基准 1 略小，回弹的起点）。</summary>
    const float StampSqueezeScale = 0.86f;

    // ── 横条刷新特效（2026-12-30 主人「点了后加一个横条的刷新特效，项目里应该有类似的」）──
    //   参照物 = 项目现成的横条展开动效 GlobalToastUI（「从中间向两边展开」：横向 localScale.x 0.12→1 + 淡入，
    //   0.22s，unscaled，见 GlobalToastUI.CoPlayStack / CoPlay）。任务行 pivot 在 (0.5,0.5)，但视觉横条（Icon 底图）
    //   中心相对行 pivot 偏右，所以用 anchoredPosition 做等量补偿，让行真的绕「横条视觉中心」向两边展开，
    //   不动 anchor / pivot / sizeDelta，播完精确还原基准值。
    /// <summary>横向展开起始缩放（与 GlobalToastUI.ToastOpenScaleX 同值）。</summary>
    const float RefreshFxScaleX = 0.12f;
    /// <summary>横向展开时长（秒，与 GlobalToastUI.ToastOpenSec 同值）。</summary>
    const float RefreshFxSec = 0.22f;

    /// <summary>一行的完成态表现（变暗 + 中间 ✓ 图标）：原色只在 Bind 记一次，变暗/还原都从原色算。</summary>
    class RowDoneFx
    {
        public Graphic[] graphics;
        public Color[] baseColors;
        public GameObject mark;
        public bool applied;
        public Coroutine stampCo;
    }
    RowDoneFx _mainDoneFx, _dailyDoneFx;

    /// <summary>一行的横条刷新展开动画记录（用于重入先还原、OnDisable 中断也还原，不留缩放/位置/透明残留）。</summary>
    class RowRefreshAnim
    {
        public Vector2 basePos;
        public Vector3 baseScale;
        public float baseAlpha;
        public Coroutine co;
    }
    readonly Dictionary<Transform, RowRefreshAnim> _rowRefreshAnims = new Dictionary<Transform, RowRefreshAnim>();

    // ── 左侧任务逐行弹入（2026-10-28 主人需求「像冒险界面的标签动效一样 一个一个出来」）──
    //   参照物 = 冒险页左侧章节标签的逐颗滑入（AdventureUI.Anim.cs：滑入 + 前 40% 淡入 + 行间错峰）。
    //   只动临时量：行节点的 anchoredPosition + CanvasGroup.alpha，播完精确写回基准值；
    //   不动 anchor / pivot / sizeDelta，不写预制体（铁律 20）。
    /// <summary>单行滑入时长（秒）：与冒险页左侧标签同值（AdventureUI.Anim.TabSlideDur）。</summary>
    const float RowPopDur = 0.114f;
    /// <summary>行间错峰间隔（秒）：与冒险页左侧标签同值（TabPopStagger）。</summary>
    const float RowPopStagger = 0.10f;
    /// <summary>起始位在屏幕左外侧的位移（行宽 100 + 余量 40）。任务栏贴在屏幕左缘，整行左移即滑出屏外。</summary>
    const float RowSlideOut = 140f;
    /// <summary>等主界面入场动效的上限（秒）：超过就不再等（防静态标志卡死）。</summary>
    const float RowWaitEntranceMax = 3f;
    /// <summary>等主界面可见的上限（秒）：片头/开场剧情可能盖很久，最多等这么久（超时照弹，不卡流程）。</summary>
    const float RowWaitVisibleMax = 60f;

    readonly List<Coroutine> _rowPopCos = new List<Coroutine>();
    readonly Dictionary<Transform, Vector2> _rowPopBasePos = new Dictionary<Transform, Vector2>();
    readonly Dictionary<Transform, CanvasGroup> _rowPopGroups = new Dictionary<Transform, CanvasGroup>();

    /// <summary>
    /// 进镇挂载入口（TownSceneManager 实例化 GuildHallUI 后调）。
    /// 找不到「任务栏」节点只报错不建树 —— 排版以美术预制体为准（铁律 9），缺了让美术补。
    /// </summary>
    public static void Attach(GameObject hall)
    {
        if (hall == null || hall.GetComponent<QuestBarBinder>() != null) return;
        var bar = FindDeep(hall.transform, BarNode);
        if (bar == null)
        {
            DumpChildren(hall.transform, 0);
            Debug.LogError($"[QuestBarBinder] GuildHallUI 下没找到「{BarNode}」节点（子节点见上），任务栏不挂");
            return;
        }
        var binder = hall.AddComponent<QuestBarBinder>();
        binder.Bind(bar);
    }

    void Bind(Transform bar)
    {
        Instance = this;   // 【2026-11-25】静态实例供闲置引导定位主线行
        _barRoot = bar;   // 整栏显隐用（引导期隐藏，2026-10-29）

        // 【2026-10-26 主人问「任务栏窗口做了适配没有」→ 之前没做，这里补上】
        // 挂在整条 LeftBar（任务栏的父级，公告/活动/任务栏同列）上：Offset 模式只挪 anchoredPosition，
        // 与顶部资源条（TownSharedChrome）同一套 EnsureTopOffset——安全区 + 微信胶囊预留 + 固定下移 20，
        // 两边同量下移、相对排版不动；编辑器/Android 无胶囊时只避刘海。不碰预制体（项目口径）。
        var columnRt = bar.parent as RectTransform;
        if (columnRt != null)
            SafeAreaFitter.EnsureTopOffset(columnRt);

        _rowMain = FindDeep(bar, RowMain);
        _rowSide = FindDeep(bar, RowSide);
        _rowDaily = FindDeep(bar, RowDaily);

        if (_rowMain == null || _rowDaily == null)
        {
            DumpChildren(bar, 0);
            Debug.LogError($"[QuestBarBinder] 任务栏下找不到「{RowMain}」/「{RowDaily}」行（子节点见上），绑定失败");
            enabled = false;
            return;
        }
        if (_rowSide == null)
            Debug.Log("[QuestBarBinder] 任务栏下没有「支线」行，按常隐处理（数据有支线时会告警一次）");

        _mainText = ContentText(_rowMain, RowMain);
        if (_rowSide != null) _sideText = ContentText(_rowSide, RowSide);
        _dailyText = ContentText(_rowDaily, RowDaily);

        // 【2026-12-19 主人拍板两行制】主线行标签「主线」→「任务」（只改 Name 子节点文字，节点名不动）。
        // 必须在 ContentText 之后：正文兜底判法按「text == 行名」跳过标签，改字前先抓好正文引用。
        SetRowLabel(_rowMain, RowMain, "任务");

        // 【2026-10-27 主人反馈「任务栏正文字太小、第一行字看不清」】
        // prefab 三行 Info 都是 fontSize 15，小到难辨认。这里抬高基础字号并统一框高
        //（铁律 20：字体可改；纵向高度属必要介入）：Info 框纵向 40→52，x 与位置一律不动。
        // 字号统一走 FitInfoFont（原统一 18 号 + 保留超长截断；2026-12-20 起主线行单独 20 号），见 Refresh。
        ApplyInfoStyle(_mainText);
        ApplyInfoStyle(_sideText);
        ApplyInfoStyle(_dailyText);

        // 【2026-10-29 日常补位】三行在 panl 里是绝对定位，支线隐藏时日常要真位移到支线原位；
        // 这里先记预制体基准 y（必须在任何 ApplyLayout 动位置之前量）。
        if (_rowSide != null) _sideBaseY = ((RectTransform)_rowSide).anchoredPosition.y;
        if (_rowDaily != null) _dailyBaseY = ((RectTransform)_rowDaily).anchoredPosition.y;

        // 【2026-12-19 主人拍板两行制】支线行并进主线行下方：支线岛也算主线任务里，追加显示。
        // 节点名/预制体结构不动，只换父级与位置——支线段点击路由（OnClickSide）与美术照旧。
        // 顺序硬约束：必须在上面捕获 _sideBaseY 之后（那是 panl 空间坐标，日常补位还要用它）。
        if (_rowSide != null && _rowMain != null)
        {
            var sideRt = (RectTransform)_rowSide;
            var mainRt = (RectTransform)_rowMain;
            _rowSide.SetParent(_rowMain);
            // 支线段中心 = 主线行底边再留 6px 间隙（两行同尺寸 100、pivot 居中，按尺寸算不写死）
            sideRt.anchoredPosition = new Vector2(0f,
                -(mainRt.sizeDelta.y + sideRt.sizeDelta.y) * 0.5f - 6f);
        }

        // 【2026-10-29 主人拍板「等引导完了后再出现任务栏」】引导未完成首帧就把整栏藏了，
        // 别等 Update——不然进镇第一帧会闪一下 prefab 默认的三行占位。
        if (!StoryProgress.TutorialDone)
            _barRoot.gameObject.SetActive(false);

        BindClick(_rowMain, OnClickMain);
        if (_rowSide != null) BindClick(_rowSide, OnClickSide);
        BindClick(_rowDaily, OnClickDaily);

        // 折叠按钮：候选名挨个找，找到就接切换；找不到报错 dump（主人说栏上有这个按钮，对不上就是名字不匹配）
        var fold = FindFoldButton(bar);
        if (fold == null)
        {
            DumpChildren(bar, 0);
            Debug.LogError($"[QuestBarBinder] 任务栏下没找到折叠按钮（候选名：{string.Join("/", FoldNodeNames)}，子节点见上），折叠功能不生效");
        }

        // 黑底真身：panl/Dim（记基准供展开还原；【2026-10-29 二轮】收起=整个藏掉，不再收缩尺寸）。
        var dimT = FindDeep(bar, "Dim");
        _dimRt = dimT as RectTransform;
        if (_dimRt != null)
        {
            _dimBaseSize = _dimRt.sizeDelta;
            _dimBasePos = _dimRt.anchoredPosition;
        }
        else
            Debug.LogError("[QuestBarBinder] 任务栏下没找到黑底节点 panl/Dim，折叠时黑底藏不掉、展开也还原不了");

        // 【2026-10-27 主人拍板「修」】任务栏 8 张悬空 sprite 按路径接回（AGENTS.md §2.3 口径），见 EnsureBarArt
        EnsureBarArt(_rowMain, _rowSide, _rowDaily, fold, dimT);

        // 【2026-12-30 主人拍板】完成态表现：主线/日常行各建一份（行变暗 + 中间 ✓ 图标），有完成待领时由 Refresh 打开；
        // 必须在 EnsureBarArt 之后建：变暗基准色要取挂完图之后的原色（EnsureBarArt 只换 sprite 不动颜色，放前后都一样，防以后改）。
        _mainDoneFx = BuildRowDoneFx(_rowMain);
        _dailyDoneFx = BuildRowDoneFx(_rowDaily);

        // 显隐联动基线：以预制体当前实际状态为准（支线行若预制体里就是隐藏的，首刷数据来了会正确展开）
        _appliedSideVisible = _rowSide == null || _rowSide.gameObject.activeSelf;
        _lastSideVisible = _appliedSideVisible;

        _timer = RefreshInterval;   // 首刷延半拍：等存档与任务系统就绪
        Debug.Log($"[QuestBarBinder] 任务栏绑定完成（正文 Text：主线={(_mainText != null)} 支线={(_sideText != null)} 日常={(_dailyText != null)}；折叠按钮={fold != null}）");
    }

    /// <summary>任务栏正文基础样式：只定框高（x/位置不碰），字号由 FitInfoFont 设（主线 20 / 其余 18）。</summary>
    static void ApplyInfoStyle(Text t)
    {
        if (t == null) return;
        var rt = t.rectTransform;
        if (rt != null)
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 52f);
    }

    /// <summary>
    /// 任务栏正文统一字号（2026-11-11 主人拍板「现在不是已经规定最长字的吗，所以可以统一字体大小了」）：
    /// 文案长度已有真源上限——主线 AutoDesc 统一 ≤7 字、日常表文案最长 10 字（含 {0}/{1}）、
    /// 展示层还有 InfoMaxChars=20 截断，所以不再需要按字数分档（原 20/18/16/15 会让三行看起来不一致）。
    /// 统一取 18 号 = 原档位之一：现有文案在 160 宽框里都能单行放下；
    /// 极端 9~10 字纯中文会换两行，行距 1.4 下 2 × 18 × 1.4 = 50.4 ≤ 框高 52，不会被裁。
    /// 20 号两行 56 > 52 会裁字、16 号比原短文案小 4 号，故都不取。
    /// ⚠ 边界（2026-11-11 静态实测）：InfoMaxChars=20 截出的 20 字全中文在 18 号下要 3 行（75.6 > 52）会裁字；
    ///   但真源上限只到 10 字（主线 AutoDesc ≤7 / 日常表 ≤10 / 支线 5~6），当前触发不了，不为脏数据单开兜底。
    /// </summary>
    const int InfoFontSize = 18;
    /// <summary>主线正文单独放大：2026-12-20 反馈「通关 1-1 那行字有点小」，日常/支线行仍用 18。</summary>
    const int InfoFontSizeMain = 20;
    const int InfoMaxChars = 20;   // 每条任务最多展示字数（含省略号），超出截断

    /// <summary>超长截断 + 指定字号；主线行传 20，其余行默认 18。</summary>
    static void FitInfoFont(Text t, int fontSize = InfoFontSize)
    {
        if (t == null) return;
        string s = t.text ?? "";
        if (s.Length > InfoMaxChars)
        {
            s = s.Substring(0, InfoMaxChars - 1) + "…";
            t.text = s;
        }
        t.fontSize = fontSize;
    }

    /// <summary>
    /// 【2026-12-30 主人拍板】建一行的完成态表现：行变暗 + 任务条中间显示「任务完成」图标。
    /// 只收【行的直接子节点】上的图元（Icon 底图 / Name 行名 / Info 正文 / 前往 箭头）——
    /// 不能递归收：两行制下支线行挂在主线行里面，递归会把支线行一起变暗。
    /// 图标运行时新建（不改预制体），层级排在行内最后（盖在底图/正文之上），raycastTarget=false（点击仍由行按钮接）。
    /// </summary>
    RowDoneFx BuildRowDoneFx(Transform row)
    {
        if (row == null) return null;
        var fx = new RowDoneFx();
        var list = new List<Graphic>();
        for (int i = 0; i < row.childCount; i++)
        {
            var g = row.GetChild(i).GetComponent<Graphic>();
            if (g != null) list.Add(g);
        }
        fx.graphics = list.ToArray();
        fx.baseColors = new Color[fx.graphics.Length];
        for (int i = 0; i < fx.graphics.Length; i++) fx.baseColors[i] = fx.graphics[i].color;

        var go = new GameObject("DoneMark", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(row, false);
        var img = go.GetComponent<Image>();
        img.sprite = LoadArt(ArtTaskDonePath, "任务完成图标");
        img.color = Color.white;
        img.preserveAspect = true;
        img.raycastTarget = false;
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = DoneMarkPos;
        rt.sizeDelta = new Vector2(DoneMarkSize, DoneMarkSize);
        rt.localScale = Vector3.one;
        go.SetActive(false);
        fx.mark = go;
        return fx;
    }

    /// <summary>
    /// 套/撤完成态：变暗 = 行内图元颜色 ×DoneDimFactor（从原色算，不累乘）+ 显示/隐藏中间 ✓ 图标。
    /// 【2026-12-30 二轮】行进入完成态（含每次进主界面首次刷到可领取、以及游戏中任务刚完成）时，
    /// 先立即变暗并亮出大图标，再播「盖章」协程（大图标瞬间缩小 → 回弹归位）；
    /// 已在完成态的后续 0.5s 轮询 Refresh 因 applied==done 直接返回，不重播、不闪。
    /// </summary>
    void ApplyRowDone(RowDoneFx fx, bool done)
    {
        if (fx == null || fx.applied == done) return;
        bool playStamp = done;
        fx.applied = done;

        // 切状态前先收尾上一段可能还在跑的盖章，避免旧协程继续写新状态图标
        if (fx.stampCo != null)
        {
            StopCoroutine(fx.stampCo);
            fx.stampCo = null;
        }

        for (int i = 0; i < fx.graphics.Length; i++)
        {
            var g = fx.graphics[i];
            if (g == null) continue;
            Color c = fx.baseColors[i];
            g.color = done ? new Color(c.r * DoneDimFactor, c.g * DoneDimFactor, c.b * DoneDimFactor, c.a) : c;
        }

        if (fx.mark == null) return;
        var mrt = fx.mark.transform as RectTransform;
        fx.mark.SetActive(done);
        if (mrt != null) mrt.localScale = Vector3.one;   // 先归零基准，盖章协程再从大起手

        if (playStamp && gameObject.activeInHierarchy && fx.mark.activeInHierarchy)
        {
            fx.mark.transform.SetAsLastSibling();   // 确保盖在行内文字之上
            fx.stampCo = StartCoroutine(CoStampMark(fx, mrt));
        }
    }

    /// <summary>
    /// 【2026-12-30】已处于完成态时重播盖章动效：有多个完成待领任务时点掉一条，下一条顶上仍是完成态
    /// （applied 不变，ApplyRowDone 直接返回不重播），由领取点击处显式调用本方法把盖章动效重播一遍。
    /// </summary>
    void ReplayRowStamp(RowDoneFx fx)
    {
        if (fx == null || !fx.applied || fx.mark == null) return;
        if (!gameObject.activeInHierarchy || !fx.mark.activeInHierarchy) return;
        if (fx.stampCo != null)
        {
            StopCoroutine(fx.stampCo);
            fx.stampCo = null;
        }
        var mrt = fx.mark.transform as RectTransform;
        if (mrt != null) mrt.localScale = Vector3.one;
        fx.mark.transform.SetAsLastSibling();
        fx.stampCo = StartCoroutine(CoStampMark(fx, mrt));
    }

    /// <summary>
    /// 盖章动效：行已变暗 → 大图标悬停一拍 → 瞬间缩小（略压过基准到 StampSqueezeScale）→ OutBack 回弹 → 精确回 1。
    /// 全程 unscaled（主界面 timeScale 可能被动过也不受影响）；图标 scale 基准恒为 1。
    /// </summary>
    System.Collections.IEnumerator CoStampMark(RowDoneFx fx, RectTransform markRt)
    {
        // ① 悬停一拍：先看到行变暗 + 大图标
        float t = 0f;
        while (t < StampHoldSec)
        {
            if (markRt == null) { if (fx != null) fx.stampCo = null; yield break; }
            t += Time.unscaledDeltaTime;
            markRt.localScale = Vector3.one * StampStartScale;
            yield return null;
        }

        // ② 瞬间缩小：ease-in 加速下落，落到 StampSqueezeScale（略压扁过冲）
        t = 0f;
        while (t < StampDropSec)
        {
            if (markRt == null) { if (fx != null) fx.stampCo = null; yield break; }
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / StampDropSec);
            float e = u * u;
            float s = Mathf.Lerp(StampStartScale, StampSqueezeScale, e);
            markRt.localScale = Vector3.one * s;
            yield return null;
        }

        // ③ 回弹归位：从略小弹回 1（OutBack 过冲到略大再落回，「回弹一下」）
        t = 0f;
        while (t < StampBounceSec)
        {
            if (markRt == null) { if (fx != null) fx.stampCo = null; yield break; }
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / StampBounceSec);
            float e = StampEaseOutBack(u, 1.7f);
            float s = Mathf.LerpUnclamped(StampSqueezeScale, 1f, e);
            markRt.localScale = Vector3.one * s;
            yield return null;
        }

        if (markRt != null) markRt.localScale = Vector3.one;
        if (fx != null) fx.stampCo = null;
    }

    static float StampEaseOutBack(float u, float c1)
    {
        float c3 = c1 + 1f;
        float p = u - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    /// <summary>停掉指定行的横条刷新协程并按记录还原（basePos/baseScale/baseAlpha 三者一起）。</summary>
    void StopRowRefresh(Transform row)
    {
        if (row == null || !_rowRefreshAnims.TryGetValue(row, out var rec) || rec == null) return;
        _rowRefreshAnims.Remove(row);
        if (rec.co != null) StopCoroutine(rec.co);
        var rt = row as RectTransform;
        if (rt != null)
        {
            rt.anchoredPosition = rec.basePos;
            rt.localScale = rec.baseScale;
        }
        var cg = row.GetComponent<CanvasGroup>();
        if (cg != null) cg.alpha = rec.baseAlpha;
    }

    void StopAllRowRefresh()
    {
        // 先拷 key 防遍历中删元素；逐个 StopRowRefresh 自会从字典移除并还原
        var keys = new List<Transform>(_rowRefreshAnims.Keys);
        for (int i = 0; i < keys.Count; i++) StopRowRefresh(keys[i]);
    }

    /// <summary>
    /// 【2026-12-30 二轮】点击领取后横条刷新特效：照 GlobalToastUI 的「从中间向两边展开」
    /// （横向 localScale.x 0.12→1 + alpha 0→1，0.22s），但把缩放中心补到行内视觉横条中心
    /// （Icon 底图中心相对行 pivot 的横向偏移），播完精确还原基准位置/缩放/透明度。
    /// </summary>
    void PlayRowRefreshFx(Transform row)
    {
        if (row == null || !row.gameObject.activeInHierarchy) return;
        StopRowRefresh(row);   // 上一次还没播完先还原，再从头播

        var rt = row as RectTransform;
        if (rt == null) return;
        var cg = GetRowPopGroup(rt);   // 没有 CanvasGroup 就建一个（仅借 alpha 做淡入，交互设置与原弹入一致）
        var rec = new RowRefreshAnim
        {
            basePos = rt.anchoredPosition,
            baseScale = rt.localScale,
            baseAlpha = cg != null ? cg.alpha : 1f
        };

        // 横条视觉中心相对行 pivot 的横向偏移：取 Icon（行底图）的实际中心（anchor 0.5 = 行中心）
        float centerOffsetX = 0f;
        var iconRt = row.Find("Icon") as RectTransform;
        if (iconRt != null)
            centerOffsetX = iconRt.anchoredPosition.x + (0.5f - iconRt.pivot.x) * iconRt.rect.width;

        rec.co = StartCoroutine(CoRowRefreshOpen(rt, rec, centerOffsetX));
        _rowRefreshAnims[row] = rec;
    }

    System.Collections.IEnumerator CoRowRefreshOpen(RectTransform rt, RowRefreshAnim rec, float centerOffsetX)
    {
        // 注意：Unity 的 StopCoroutine 不会执行协程 finally 块，中断还原靠 StopRowRefresh 用 rec 里的基准值写回
        float t = 0f;
        while (t < RefreshFxSec)
        {
            if (rt == null || rec == null) yield break;
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / RefreshFxSec);
            float sx = Mathf.Lerp(RefreshFxScaleX, 1f, u);
            rt.localScale = new Vector3(rec.baseScale.x * sx, rec.baseScale.y, rec.baseScale.z);
            // 视觉中心原在世界点 basePos.x + centerOffsetX：缩放后它偏移了 offset*(1-sx)，用位置补偿把它顶回原位
            rt.anchoredPosition = new Vector2(rec.basePos.x + centerOffsetX * rec.baseScale.x * (1f - sx), rec.basePos.y);
            var cg = rt.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = rec.baseAlpha * u;
            yield return null;
        }

        if (rt != null)
        {
            rt.localScale = rec.baseScale;
            rt.anchoredPosition = rec.basePos;
            var cg = rt.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = rec.baseAlpha;
        }
        if (rt != null && _rowRefreshAnims.TryGetValue(rt, out var cur) && cur == rec)
            _rowRefreshAnims.Remove(rt);
    }

    /// <summary>按候选名找折叠按钮；顺带检查它别挂在三行里面（挂行里 = 折叠时连按钮一起藏，展开不了）。</summary>
    Transform FindFoldButton(Transform bar)
    {
        foreach (var n in FoldNodeNames)
        {
            var t = FindDeep(bar, n);
            if (t == null) continue;
            if (_rowMain != null && t.IsChildOf(_rowMain) ||
                _rowSide != null && t.IsChildOf(_rowSide) ||
                _rowDaily != null && t.IsChildOf(_rowDaily))
            {
                Debug.LogWarning($"[QuestBarBinder] 折叠按钮「{n}」挂在任务行里面，折叠时会被一起藏掉——请把它挪到「{BarNode}」直子级（或行容器外）");
            }
            if (t.GetComponent<Button>() == null && t.GetComponent<Graphic>() == null)
            {
                Debug.LogWarning($"[QuestBarBinder] 节点「{n}」既没 Button 也没 Graphic，点不了——折叠按钮请用有底图/按钮的节点");
                continue;
            }
            BindClick(t, ToggleCollapse);
            _foldRt = t as RectTransform;   // 收起贴边/展开还原用（panl 空间）
            if (_foldRt != null)
            {
                // 【2026-11-01 主人拍板「再缩小20%」→ 0.576（0.72×0.8）；预制体不动，铁律 20。】
                var sc = _foldRt.localScale;
                _foldRt.localScale = new Vector3(sc.x * FoldButtonScale, sc.y * FoldButtonScale, sc.z);
                // 【2026-10-30 修「点一次变大一直大」】按压反馈组件在 GuildHallUI.Awake 的 AttachUnder 时
                // 已按 prefab 原值 1.0 捕获基准，晚于此处的缩放改不到它——首按跳 0.94、松手 Restore
                // 冲回 1.0（＝主人报的变大）。缩放定稿后同步它的基准，按下/松手都回到 FoldButtonScale。
                var fb = _foldRt.gameObject.GetComponent<UiButtonPressFeedback>();
                if (fb != null) fb.SyncBaseScale(_foldRt.localScale);

                // 【2026-11-01 修「收起后不好打开/误碰前台小姐」】热区外扩见 FoldHitPad 注释；只改射线区，视觉不动
                var foldImg = t.GetComponent<Image>();
                if (foldImg != null)
                    foldImg.raycastPadding = new Vector4(-FoldHitPad, -FoldHitPad, -FoldHitPad, -FoldHitPad);

                _foldY = _foldRt.anchoredPosition.y;
                _foldX = _foldRt.anchoredPosition.x;   // 展开态基准 x（panl 空间），收起时改、展开时还原
                // 收起贴屏左的目标 x 不在这里算：按钮锚点在 panl 中心（0.5,0.5），anchoredPosition 是
                // 相对锚点的量，再叠 LeftBar 横向偏移/画布缩放/安全区，「屏左」没法用静态公式表——
                // 旧公式按 panl 左缘起算，凭空差出半条栏宽，就是主人二轮报的「离屏边还有一段空隙」。
                // 收起那一刻用世界坐标实测反推，见 SnapFoldEdgeX。
            }
            return t;
        }
        return null;
    }

    /// <summary>折叠/展开切换：只翻状态，实际显隐与高度统一走 ApplyLayout（下一拍刷新或立即套一次）。</summary>
    void ToggleCollapse()
    {
        _collapsed = !_collapsed;
        ApplyLayout(_lastSideVisible);
        Debug.Log($"[QuestBarBinder] 任务栏{(_collapsed ? "折叠" : "展开")}");
    }

    void Update()
    {
        if (!GameSceneGate.IsTown) return;
        // 【2026-10-29 主人拍板「等引导完了后再出现任务栏」】引导未完成整条任务栏藏着；
        // 完成那一刻整栏点亮并补播逐行弹入。老号进场景时已是完成态，这段一个字都不动。
        bool barOn = StoryProgress.TutorialDone;
        if (_barRoot != null && _barRoot.gameObject.activeSelf != barOn)
        {
            _barRoot.gameObject.SetActive(barOn);
            if (barOn && !_popPlayed)
            {
                _popPlayed = true;
                StartCoroutine(CoPlayRowsPopInWhenVisible());
            }
        }
        if (!barOn) return;
        _timer -= Time.unscaledDeltaTime;
        if (_timer > 0f) return;
        _timer = RefreshInterval;
        // 【2026-12-30 主人拍板「每日任务改手动领取」】原先这里先调 DailyTaskSystem.Settle() 自动发日常奖，
        // 已停用：达标后日常行停在完成态等玩家点一下领取（OnClickDaily → DailyTaskSystem.ClaimDaily），
        // 这里只刷新文案/完成态。
        Refresh();
    }

    // ============================================================
    // 刷新
    // ============================================================

    void Refresh()
    {
        if (SaveSystem.Instance == null || SaveSystem.Instance.Data == null) return;
        // 【2026-11-05 主人重申「当有支线任务的时候支线任务条会出来」】派定补掷入口 +1：
        // EnsureForkRoll 自身幂等（门槛未开 / 已派满 / 岛1未通 直接 return，绝不重复掷），
        // 老档 / 错过「通关第 1 章战斗派定点」的存档，任务栏一刷即补派 —— 支线行当拍就能出来，
        // 不再只依赖「打开冒险页 / 世界地图」两个补掷入口（0.5s 轮询 + 幂等护栏，非每帧查询函数）。
        ChapterRouteTable.EnsureForkRoll(SaveSystem.Instance.Data);
        var snap = QuestBarData.Build();

        if (_mainText != null)
        {
            var m = snap.main;
            // 【2026-12-30 主人拍板】主线行：有「已完成未领取」的主线时优先显示它（任务名），
            // 行变暗 + 中间显示「任务完成」图标（完成态），点一下直接领取（OnClickMain），领完自动换下一条；
            // 没有可领取 → 当前章第一条未完成任务 / 「本章主线已完成」（常态，不变暗）。
            bool mainDone = TryFirstClaimableMain(out var claim);
            if (mainDone)
                _mainText.text = !string.IsNullOrEmpty(claim.title) ? claim.title : MainQuestDefs.AutoDesc(claim);
            else
                // 【2026-11-01 主人「不要括号里的，全部短点」】去掉（进度/总数）尾巴——主线文案本身不带实时数字也按主人口径砍掉
                _mainText.text = m != null ? m.Desc : "本章主线已完成";
            FitInfoFont(_mainText, InfoFontSizeMain);   // 超长截断 + 主线放大字号
            ApplyRowDone(_mainDoneFx, mainDone);
        }

        bool sideVisible = snap.side != null;
        _lastSideVisible = sideVisible;
        if (_rowSide != null)
        {
            if (_sideText != null)
            {
                _sideText.text = sideVisible ? snap.side.Value.desc : "";
                if (sideVisible) FitInfoFont(_sideText);
            }
        }
        else if (sideVisible)
        {
            WarnOnce(ref _warnedNoSideRow,
                $"[QuestBarBinder] 有待打支线（岛{snap.side.Value.islandId}「{snap.side.Value.name}」）但任务栏没有「支线」行，展示不了");
        }
        ApplyLayout(sideVisible);   // 状态没变时内部直接返回，不会每 0.5s 动 UI

        if (_dailyText != null)
        {
            var d = snap.daily;   // DailyQuestView? 可空结构体：判空用 HasValue，取值必须 .Value（CS1061 教训）
            // 【2026-12-15 主人拍板「引导结束后开放任务」】未开启时这一行不展示任务，
            // 只给一行解锁目标（与「今日已完成」同一处占位，不动排版/黑底高度）。
            // 已开启：「今日获取375/500金币」这类文案表里已带 {0}/{1}（DailyViews 里 string.Format 过），
            // 再补括号就是重复 → 只显示 desc（2026-11-01 主人口径）。
            // 【2026-12-30 主人拍板「每日任务改手动领取」】日常行与主线行同口径：可领取（已达标未领）的优先显示
            // （完成态：变暗 + ✓ 图标），点一下直接领取（OnClickDaily），领完换下一条；全领完「今日已完成」也算完成态。
            bool dailyDone = false;
            if (!SaveSystem.Instance.Data.DailyTasksUnlocked)
                _dailyText.text = "完成新手引导后开启";
            else if (d.HasValue)
            {
                _dailyText.text = d.Value.desc;
                dailyDone = d.Value.claimable;
            }
            else
            {
                _dailyText.text = "今日已完成";
                dailyDone = true;
            }
            FitInfoFont(_dailyText);   // 超长截断 + 统一字号
            ApplyRowDone(_dailyDoneFx, dailyDone);
        }
    }

    /// <summary>
    /// 把「折叠态 × 支线可见性」统一套到 UI 上（状态没变直接返回，绝不一拍一动）。
    ///   · 折叠 = 三行全收 + 黑底整个藏掉 + 按钮实测贴屏左（视觉上只剩按钮，2026-10-29 二轮）；展开 = 全部还原；
    ///   · 折叠按钮纵向跟随可见行中心（2 行补位时上移半行距，2026-10-29 二轮）；
    ///   · 支线隐藏（未派定/已通）= 藏支线行 + 日常行【真位移】补位到支线原位 + 黑底缩一截
    ///     （2026-10-29 主人需求「日常任务没有补位」落地；三行绝对定位，SetSiblingIndex 挪不动）；
    ///     支线回来还原位置与高度。
    /// </summary>
    void ApplyLayout(bool sideVisible)
    {
        if (_appliedCollapsed == _collapsed && _appliedSideVisible == sideVisible) return;
        _appliedCollapsed = _collapsed;
        _appliedSideVisible = sideVisible;

        _rowMain.gameObject.SetActive(!_collapsed);
        if (_rowDaily != null) _rowDaily.gameObject.SetActive(!_collapsed);
        // 【2026-12-19 两行制】支线行已挂在主线行下（Bind 时挪的），显隐仍按支线岛数据；
        // 它不再是日常的 panl 同级，日序/层级联动整段移除（日常永远排在主线之后，无需挪）。
        if (_rowSide != null) _rowSide.gameObject.SetActive(!_collapsed && sideVisible);

        // 【2026-12-19 两行制】原「支线隐藏时日常 SetSiblingIndex 上移」整段移除：支线行已不是
        // 日常的 panl 同级（挪到主线行下了），日常 z 序本就排在主线之后，绝对定位不受影响。

        // 【2026-10-29 二轮主人拍板】折叠语义 = 整个任务栏视觉上移出屏幕，只剩折叠按钮：
        //   三行全收（上面）+ 黑底整个藏掉（不再「缩到只剩按钮那截」，黑条残留就是主人报的问题）+
        //   按钮世界坐标实测贴屏左；按钮纵向跟可见行中心（2 行补位时上移半行距）。
        bool fill = !sideVisible && _rowDaily != null && _rowSide != null;
        float moveUp = fill ? _dailyBaseY - _sideBaseY : 0f;   // 负值=上移量（prefab 实测 -83→10 即 -93）

        // 日常行位置始终维护（折叠时行虽藏着，展开瞬间就要是对的）
        if (fill) SetDailyY(_sideBaseY);
        else SetDailyY(_dailyBaseY);

        // 折叠按钮：纵向跟可见行中心；横向收起=贴屏左（实测反推）、展开=prefab 基准。
        // 注：改按钮 anchoredPosition 属铁律20「布局尺寸代码禁写」的显式必要介入例外（主人拍板）。
        if (_foldRt != null && _foldX >= 0f)
        {
            if (_collapsed) SnapFoldEdgeX();
            _foldRt.anchoredPosition = new Vector2(_collapsed ? _foldEdgeX : _foldX, _foldY - moveUp * 0.5f);
        }

        // 黑底：收起=整个藏掉（只剩按钮）；展开=还原（补位时黑底同步矮一截、中心上移一半）
        if (_dimRt == null) return;
        if (_collapsed)
        {
            _dimRt.gameObject.SetActive(false);
            return;
        }
        _dimRt.gameObject.SetActive(true);
        if (fill)
        {
            _dimRt.sizeDelta = new Vector2(_dimBaseSize.x + moveUp, _dimBaseSize.y);
            _dimRt.anchoredPosition = new Vector2(_dimBasePos.x, _dimBasePos.y - moveUp * 0.5f);
        }
        else
        {
            _dimRt.sizeDelta = _dimBaseSize;
            _dimRt.anchoredPosition = _dimBasePos;
        }
    }

    /// <summary>
    /// 收起态按钮贴屏左（2026-10-29 二轮主人需求「距离屏幕边还有一段空隙」）：
    /// 用世界坐标实测「按钮视觉左缘 − 画布左缘」的距离，反推本地还要往左挪多少——
    /// 自动吃掉 LeftBar 横向偏移、panl 偏移、按钮锚点在 panl 中心、画布缩放、安全区等全部链路差，
    /// 换机型/换分辨率都成立。FoldEdgeLeftInset 是贴边后留的设计像素余量。
    /// </summary>
    void SnapFoldEdgeX()
    {
        var canvas = _foldRt != null ? _foldRt.GetComponentInParent<Canvas>() : null;
        if (canvas == null) return;
        canvas = canvas.rootCanvas;

        var bc = new Vector3[4];
        _foldRt.GetWorldCorners(bc);   // 按钮旋了 -90°，四角取最小 x = 旋转后视觉左缘（含 0.4 缩放）
        float btnLeft = Mathf.Min(Mathf.Min(bc[0].x, bc[1].x), Mathf.Min(bc[2].x, bc[3].x));
        var cc = new Vector3[4];
        ((RectTransform)canvas.transform).GetWorldCorners(cc);
        float cvsLeft = Mathf.Min(Mathf.Min(cc[0].x, cc[1].x), Mathf.Min(cc[2].x, cc[3].x));

        float parScale = _foldRt.parent != null ? _foldRt.parent.lossyScale.x : 0f;   // panl 链综合缩放
        if (parScale <= 0f) return;
        // 【2026-10-30 修「收起后按钮消失」】insetWorld 的世界换算系数不能用 canvas.scaleFactor——
        // 摄像机模式下它是「屏幕像素÷设计像素」（~0.84），不是「1 设计像素=多少世界单位」（~0.0084），
        // 差约百倍 → shiftLocal 变成大负数 → 按钮被推出屏幕右缘（x≈910 > 720）→ 收起后“消失”。
        // 改用画布实测（与上面 GetWorldCorners 同源）：世界宽 ÷ rect.width = 每设计像素的世界长。
        float cvsRight = Mathf.Max(cc[0].x, Mathf.Max(cc[1].x, Mathf.Max(cc[2].x, cc[3].x)));
        float pxWorld = (cvsRight - cvsLeft) / Mathf.Max(1f, ((RectTransform)canvas.transform).rect.width);
        float insetWorld = FoldEdgeLeftInset * pxWorld;
        float shiftLocal = ((btnLeft - cvsLeft) - insetWorld) / parScale;   // 还差的本地位移
        _foldEdgeX = _foldRt.anchoredPosition.x - shiftLocal;
    }

    /// <summary>
    /// 日常行纵位统一入口（2026-10-29 日常补位）：挪的同时同步逐行弹入动画的基准位，
    /// 防止弹入协程按旧基准把行拽回去。
    /// </summary>
    void SetDailyY(float y)
    {
        var rt = _rowDaily as RectTransform;
        if (rt == null) return;
        Vector2 p = rt.anchoredPosition;
        if (Mathf.Approximately(p.y, y)) return;
        rt.anchoredPosition = new Vector2(p.x, y);
        if (_rowPopBasePos.TryGetValue(_rowDaily, out var b) && !Mathf.Approximately(b.y, y))
            _rowPopBasePos[_rowDaily] = new Vector2(b.x, y);
    }

    // ============================================================
    // 左侧任务逐行弹入（2026-10-28 主人需求）
    // ============================================================

    void Start()
    {
        if (_rowMain == null) return;
        // 引导未完成：任务栏整条还藏着（Bind 里已 SetActive(false)），不在这里弹；
        // 等 Update 里 TutorialDone 翻转后再整栏点亮 + 补播（2026-10-29）。
        // 【2026-10-30 主人拍板方案 A】老号进场景不再自动逐行弹入：LeftBar 整列入场动效
        // 已带着任务栏从左滑入一次，紧接着三行又弹一次 = 主人报的「任务栏播了两次动画」。
        // 逐行弹入只保留引导完成那一刻的补播（Update 里 TutorialDone 翻转路径，一处入口）。
        //   · 进场景时引导已完成 → 吃掉 _popPlayed 标志，绝不再弹（含后续可能的翻转）；
        //   · 引导未完成 → _popPlayed 保持 false，等 Update 翻转补播（原逻辑不动）。
        if (StoryProgress.TutorialDone) _popPlayed = true;
    }

    void OnDisable()
    {
        // 场景切换/撤离时把行归位，别把半程位移留在预制体实例上
        RestoreRowPopAnims();
        StopAllRowRefresh();   // 二轮：横条刷新展开中断时也还原缩放/位置/alpha（StopCoroutine 不走 finally）
        // 盖章协程同属本组件，OnDisable 后停止；图标 scale 显式归 1，防下次激活残留大图标
        if (_mainDoneFx != null) { if (_mainDoneFx.stampCo != null) { StopCoroutine(_mainDoneFx.stampCo); _mainDoneFx.stampCo = null; } if (_mainDoneFx.mark != null) _mainDoneFx.mark.transform.localScale = Vector3.one; }
        if (_dailyDoneFx != null) { if (_dailyDoneFx.stampCo != null) { StopCoroutine(_dailyDoneFx.stampCo); _dailyDoneFx.stampCo = null; } if (_dailyDoneFx.mark != null) _dailyDoneFx.mark.transform.localScale = Vector3.one; }
        if (Instance == this) Instance = null;   // 【2026-11-25】避免跨场景留下旧实例
    }

    /// <summary>
    /// 等主界面真的露出来再逐行弹（顺序即「看得见」的三道闸）：
    ///   ① 片头遮罩揭开（GuildHallUI.IsChromeVisible）——遮罩期间弹了玩家看不见；
    ///   ② Loading 全屏收掉（BattleLoadingOverlay.IsShowing）——盖着时弹等于没弹；
    ///   ③ 主界面入场动效播完（TownEntranceMotion.IsRunning）——整列从左滑入与逐行弹入同时跑会打架。
    /// 任一闸最多等 RowWaitEntranceMax 秒，超时照弹（不卡流程）。
    /// </summary>
    System.Collections.IEnumerator CoPlayRowsPopInWhenVisible()
    {
        float waited = 0f;
        while (!GuildHallUI.IsChromeVisible && waited < RowWaitVisibleMax)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        waited = 0f;
        while (BattleLoadingOverlay.IsShowing && waited < RowWaitEntranceMax)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        waited = 0f;
        while (TownEntranceMotion.IsRunning && waited < RowWaitEntranceMax)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        if (_rowMain == null) yield break;
        // 弹之前先刷一次：正文/支线显隐按当前存档算准，别让支线行先弹后消失
        // （引导未完成时与 Update 同一口径不刷——那时任务数据还没起）
        if (StoryProgress.TutorialDone) Refresh();
        PlayRowsPopIn();
    }

    /// <summary>三行任务逐个弹入（主线 → 支线 → 日常；支线行隐藏时跳过，不占错峰位）。</summary>
    void PlayRowsPopIn()
    {
        if (!gameObject.activeInHierarchy) return;
        RestoreRowPopAnims();
        int slot = 0;
        var rows = new[] { _rowMain, _rowSide, _rowDaily };
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row == null) continue;
            if (!row.gameObject.activeSelf) continue;
            var rt = row as RectTransform;
            if (rt == null) continue;
            _rowPopCos.Add(StartCoroutine(CoRowPopIn(rt, slot * RowPopStagger)));
            slot++;
        }
        Debug.Log($"[QuestBarBinder] 任务栏逐行弹入：{slot} 行");
    }

    /// <summary>
    /// 单行滑入：起始摆在屏幕左外侧（透明），滑到基准位（ease-out-cubic），前 40% 进度淡入。
    /// 与冒险页左侧标签同一套手感（AdventureUI.Anim.CoPopOnce）。
    /// </summary>
    System.Collections.IEnumerator CoRowPopIn(RectTransform rt, float delay)
    {
        Vector2 basePos = GetRowPopBasePos(rt);
        CanvasGroup cg = GetRowPopGroup(rt);
        Vector2 fromPos = new Vector2(basePos.x - RowSlideOut, basePos.y);
        rt.anchoredPosition = fromPos;
        cg.alpha = 0f;
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        float time = 0f;
        while (time < RowPopDur)
        {
            time += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(time / RowPopDur);
            float ease = 1f - (1f - u) * (1f - u) * (1f - u);   // ease-out-cubic
            rt.anchoredPosition = new Vector2(Mathf.Lerp(fromPos.x, basePos.x, ease), basePos.y);
            cg.alpha = Mathf.Clamp01(u / 0.4f);
            yield return null;
        }
        rt.anchoredPosition = basePos;
        cg.alpha = 1f;
    }

    /// <summary>行滑入的基准位置（每次播现抓，防缓存钉死旧值）。</summary>
    Vector2 GetRowPopBasePos(Transform t)
    {
        if (!_rowPopBasePos.TryGetValue(t, out var basePos))
        {
            basePos = ((RectTransform)t).anchoredPosition;
            _rowPopBasePos[t] = basePos;
        }
        return basePos;
    }

    CanvasGroup GetRowPopGroup(Transform t)
    {
        if (!_rowPopGroups.TryGetValue(t, out var cg) || cg == null)
        {
            cg = t.GetComponent<CanvasGroup>();
            if (cg == null) cg = t.gameObject.AddComponent<CanvasGroup>();
            cg.interactable = true;      // 只借 alpha，不动交互（行根有 Button，点击照常）
            cg.blocksRaycasts = true;
            _rowPopGroups[t] = cg;
        }
        return cg;
    }

    /// <summary>停协程并把行归位（动画开头与 OnDisable 都走这里）。</summary>
    void RestoreRowPopAnims()
    {
        for (int i = 0; i < _rowPopCos.Count; i++)
        {
            if (_rowPopCos[i] != null) StopCoroutine(_rowPopCos[i]);
        }
        _rowPopCos.Clear();
        foreach (var kv in _rowPopBasePos)
        {
            if (kv.Key == null) continue;
            if (kv.Key is RectTransform rt) rt.anchoredPosition = kv.Value;
        }
        foreach (var kv in _rowPopGroups)
        {
            if (kv.Value == null) continue;
            kv.Value.alpha = 1f;
        }
    }

    // ============================================================
    // 点击路由（跳转失败回退展开任务面板，绝不让点击没反应）
    // ============================================================

    /// <summary>
    /// 第一条「已完成未领取」的主线任务（遍历顺序 = MainQuestDefs.All，与冒险日志主线页可领取置顶的先后一致）。
    /// 【2026-12-30】主行显示（Refresh）与点击路由（OnClickMain）共用这一个出口，避免显示的和点开的不是同一条。
    /// </summary>
    static bool TryFirstClaimableMain(out MainQuestDef valid)
    {
        var all = MainQuestDefs.All;
        for (int i = 0; i < all.Length; i++)
        {
            if (!QuestRewardClaim.CanClaimMain(all[i].id)) continue;
            valid = all[i];
            return true;
        }
        valid = default(MainQuestDef);
        return false;
    }

    void OnClickMain()
    {
        // 【2026-11-25】玩家点主线行 = 已看过这条闲置引导，永久不再弹（气泡立即收掉）
        TownIdleNudge.NotifyMainQuestClicked();

        // 【2026-12-30 主人拍板】主线行显示的是「已完成未领取」的那条（完成态：变暗 + ✓ 图标）时：
        // 点一下直接领取（ClaimMain 内弹汇总 toast：获得 金币 / 天赋石），领完 Refresh 自动换下一条
        // （还有可领取的继续显示下一条，没有则回到当前未完成任务）。此前「点任务条跳冒险日志」的方案 A 已取消。
        if (TryFirstClaimableMain(out var claim))
        {
            if (QuestRewardClaim.ClaimMain(claim.id))
            {
                Refresh();
                // 【2026-12-30 二轮】点了之后给一个「横条刷新」展开动效（照 GlobalToastUI 横条展开）
                PlayRowRefreshFx(_rowMain);
                ReplayRowStamp(_mainDoneFx);   // 还有下一条完成待领：盖章动效重播
                RedDot.RefreshCommon();
                MainQuestSystem.NotifyChanged();
            }
            return;
        }

        var m = QuestBarData.Build().main;
        // 【2026-11-01 主人拍板「任务完成时不要弹这个界面」】主线已完成/本章走完（m == null）
        // 点任务栏不再回退弹全屏任务面板，忽略即可；有进行中任务时跳转失败仍回退面板（原口径不动）。
        if (m == null) return;
        if (!QuestJumpRouter.GoMain(m.def))
            QuestPanelUI.Show(true);
    }

    void OnClickSide()
    {
        // 支线岛槽在冒险页主线窗口旁：切过去定位当前章即可
        if (!QuestJumpRouter.GoChapter(0))
            QuestPanelUI.Show(false);
    }

    void OnClickDaily()
    {
        // 【2026-12-15 重排】日常未开启（引导未完成）：这一行是解锁目标，点了给一句提示，不跳转。
        if (SaveSystem.Instance != null && SaveSystem.Instance.Data != null
            && !SaveSystem.Instance.Data.DailyTasksUnlocked)
        {
            GlobalToastUI.Show("每日任务要完成新手引导后开启");
            return;
        }
        var d = QuestBarData.Build().daily;
        // 【2026-12-30 主人拍板「每日任务改手动领取」】日常行显示的是「已达标未领取」的那条（完成态：变暗 + ✓ 图标）时：
        // 点一下直接领取（DailyTaskSystem.ClaimDaily 发奖 + 弹汇总 toast），领完 Refresh 自动换下一条日常。
        if (d.HasValue && d.Value.claimable)
        {
            if (DailyTaskSystem.ClaimDaily(d.Value.id))
            {
                Refresh();
                // 【2026-12-30 二轮】点了之后给一个「横条刷新」展开动效（与主线行同款）
                PlayRowRefreshFx(_rowDaily);
                ReplayRowStamp(_dailyDoneFx);   // 还有下一条完成待领：盖章动效重播
                RedDot.RefreshCommon();
                MainQuestSystem.NotifyChanged();
            }
            return;
        }
        // 【2026-11-01 主人拍板「任务完成时不要弹这个界面」】日常已完成（d == null，行文案「今日已完成」）
        // 点任务栏不再回退弹全屏任务面板，忽略即可；有进行中任务时跳转失败仍回退面板（原口径不动）。
        if (d == null) return;
        if (!QuestJumpRouter.GoDaily(d.Value))
            QuestPanelUI.Show(false);
    }

    // ============================================================
    // 绑定工具
    // ============================================================

    /// <summary>
    /// 改行名标签显示文字【2026-12-19 主人拍板两行制】：主线行标签「主线」→「任务」。
    /// 只改 Name 子节点 Text 的字，节点名不动（FindDeep 按名查，改名即断链）。
    /// Name 节点缺失时退回「text == 旧标签」的第一个 Text（兜美术改版），都找不到才告警。
    /// </summary>
    static void SetRowLabel(Transform row, string oldText, string newText)
    {
        Text label = null;
        var nameNode = row.Find("Name");
        if (nameNode != null) label = nameNode.GetComponent<Text>();
        if (label == null)
        {
            var texts = row.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
                if (texts[i] != null && texts[i].text == oldText) { label = texts[i]; break; }
        }
        if (label != null) label.text = newText;
        else Debug.LogWarning($"[QuestBarBinder] 「{row.name}」行没找到行名 Text（{oldText}），标签没改成「{newText}」");
    }

    /// <summary>
    /// 行内正文 Text：【2026-10-26 主人发的层级图定稿】每行结构 = Icon / Name（行名标签）/ Info（正文）/ 前往。
    /// 优先取名为「Info」的子节点；没有再退回老判法（文本 ≠ 行名的第一个 Text，兜美术改版）。
    /// </summary>
    static Text ContentText(Transform row, string rowName)
    {
        var info = row.Find("Info");
        if (info != null)
        {
            var t = info.GetComponent<Text>();
            if (t != null) return t;
        }
        var texts = row.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] == null) continue;
            if (texts[i].text == rowName) continue;   // 行名标签（Name），不动
            return texts[i];
        }
        DumpChildren(row, 0);
        Debug.LogError($"[QuestBarBinder] 「{rowName}」行下没找到正文 Text（应叫 Info，子节点见上）");
        return null;
    }

    /// <summary>
    /// 行点击绑定【2026-10-27 主人拍板「整个任务横条都可点击前往」】：
    ///   · 行内「前往」按钮照旧绑（点按钮本尊走它，它是最高层命中、只触发一次）；
    ///   · 行根补挂 Button：点在行内任何子件（正文/图标/底图）上的点击会沿层级冒泡到行根，
    ///     同样触发前往 —— 整条横条任意位置可点。Button 不需要 Graphic 也能收到冒泡上来的点击。
    /// 「前往」缺失时行为不变（全靠行根 Button 接住），「绝不让点击没反应」。
    /// </summary>
    static void BindClick(Transform row, System.Action onClick)
    {
        var go = row.Find("前往");
        if (go != null)
        {
            var goBtn = go.GetComponent<Button>();
            if (goBtn == null && go.GetComponent<Graphic>() != null)
            {
                // 【2026-10-27】预制体三行都摆了「前往」节点（有 Image 但漏挂 Button），
                // 按铁律 2「预制体空→代码兜底」给「前往」补挂 Button；美术之后在 prefab 补了
                // Button 的话这里 GetComponent 直接命中，不冲突。
                goBtn = go.gameObject.AddComponent<Button>();
            }
            if (goBtn != null)
            {
                goBtn.onClick.RemoveListener(onClick.Invoke);
                goBtn.onClick.AddListener(onClick.Invoke);
            }
        }

        // 行根 Button：整条横条的点击落点（点在子件上的点击沿层级冒泡上来触发）
        var rowBtn = row.GetComponent<Button>() ?? row.gameObject.AddComponent<Button>();
        rowBtn.onClick.RemoveListener(onClick.Invoke);
        rowBtn.onClick.AddListener(onClick.Invoke);

        // 行根没图就用行内最大背景图兜命中载体：底图若关了 raycast，空白区点击会穿过去没反应
        var host = row.GetComponent<Graphic>() ?? FindBestClickGraphic(row);
        if (host != null)
            host.raycastTarget = true;
        else
            Debug.LogWarning($"[QuestBarBinder] 「{row.name}」行内没有任何 Graphic，行根 Button 只能靠子件冒泡接点击");
    }

    /// <summary>行内兜底点击载体：取面积最大的非文本 Graphic（背景图优先），没有再退任意 Graphic。</summary>
    static Graphic FindBestClickGraphic(Transform row)
    {
        var candidates = row.GetComponentsInChildren<Graphic>(true);
        Graphic best = null;
        float bestArea = -1f;
        for (int i = 0; i < candidates.Length; i++)
        {
            var g = candidates[i];
            if (g is Text) continue;   // 优先背景 Image，Text 只作兜底
            var rt = g.rectTransform;
            float area = rt != null ? rt.rect.width * rt.rect.height : 0f;
            if (area > bestArea) { bestArea = area; best = g; }
        }
        if (best != null) return best;
        bestArea = -1f;
        for (int i = 0; i < candidates.Length; i++)
        {
            var g = candidates[i];
            var rt = g.rectTransform;
            float area = rt != null ? rt.rect.width * rt.rect.height : 0f;
            if (area > bestArea) { bestArea = area; best = g; }
        }
        return best;
    }

    // ============================================================
    // 悬空美术补链（2026-10-27 主人拍板「修」）
    // ============================================================
    // 团结引擎 56 字符 guid 重签后，任务栏 prefab 里 8 张 sprite 的 hex32 引用全部悬空
    // （prefab 引用的 guid 在库里已不存在；图本体一直在 Assets/Resources/UI/Art/ 下没丢过）。
    // 按 AGENTS.md §2.3 口径（2026-10-23 主人拍板「56 字符 guid 一律不管，全部走路径加载，
    // 代码不得依赖 prefab 里的 sprite guid 引用」），这里按节点 + 路径主动设图——
    // 与 LoadChestSprite / 名牌 Icon 同款口径，不是「图丢了才补」的运行时兜底。
    // 加载失败 LogError 不静默（铁律 10）；只换 sprite，颜色/尺寸/raycast 一律不碰（铁律 20）。

    const string ArtTaskDir = "UI/Art/Main/任务栏/";
    const string ArtFoldPath = "UI/Battle/折叠箭头";     // 88×49 与折叠节点同尺寸
    const string ArtDimPath = "UI/Art/Battle/任务底框";  // 234×99 半透明深色面板，Dim 原图

    /// <summary>悬空节点 → 补图路径对照（guid 已废，路径是唯一真源）。</summary>
    static readonly Dictionary<string, Sprite> _artCache = new Dictionary<string, Sprite>();

    static Sprite LoadArt(string path, string label)
    {
        if (_artCache.TryGetValue(path, out var s) && s != null) return s;
        s = Resources.Load<Sprite>(path);
        if (s == null)
            Debug.LogError($"[QuestBarBinder] 路径加载失败：Resources/{path}（{label}）——图不在 Resources 下或未按 Sprite 导入，任务栏该图会空");
        else
            _artCache[path] = s;
        return s;
    }

    static void SetArt(Transform node, string path, string label)
    {
        if (node == null) return;   // 节点缺失 Bind 里已各自 LogError，这里不重复报
        var img = node.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError($"[QuestBarBinder] 节点「{node.name}」上没有 Image（{label}），路径图挂不上");
            return;
        }
        var s = LoadArt(path, label);
        if (s != null) img.sprite = s;
    }

    static Transform ChildOrWarn(Transform row, string child, string label)
    {
        var t = row.Find(child);
        if (t == null)
            Debug.LogError($"[QuestBarBinder] 「{row.name}」行下没找到「{child}」子节点（{label}），该图挂不上");
        return t;
    }

    /// <summary>
    /// 把 8 张悬空图按路径接回（节点/映射均为 2026-10-27 对 prefab 与素材逐张核对的结果）：
    ///   三行行底（美术放在各行 Icon 节点上）：主线←素材表1（金）、支线←素材表2（蓝）、日常←素材表3（金，与1同图）；
    ///   三行「前往」箭头：主线前往 / 支线前往 / 日常前往（120×171 三色）；
    ///   折叠按钮箭头：UI/Battle/折叠箭头；黑底：panl/Dim ← UI/Art/Battle/任务底框。
    /// </summary>
    static void EnsureBarArt(Transform rowMain, Transform rowSide, Transform rowDaily, Transform fold, Transform dim)
    {
        SetArt(ChildOrWarn(rowMain, "Icon", "主线行底"), ArtTaskDir + "奇幻游戏三色任务界面素材表1", "主线行底");
        if (rowSide != null) SetArt(ChildOrWarn(rowSide, "Icon", "支线行底"), ArtTaskDir + "奇幻游戏三色任务界面素材表2", "支线行底");
        SetArt(ChildOrWarn(rowDaily, "Icon", "日常行底"), ArtTaskDir + "奇幻游戏三色任务界面素材表3", "日常行底");

        SetArt(ChildOrWarn(rowMain, "前往", "主线前往"), ArtTaskDir + "主线前往", "主线前往");
        if (rowSide != null) SetArt(ChildOrWarn(rowSide, "前往", "支线前往"), ArtTaskDir + "支线前往", "支线前往");
        SetArt(ChildOrWarn(rowDaily, "前往", "日常前往"), ArtTaskDir + "日常前往", "日常前往");

        SetArt(fold, ArtFoldPath, "折叠箭头");
        SetArt(dim, ArtDimPath, "黑底 Dim");
    }

    // ============================================================
    // 自诊断（找不到东西时 dump 层级，一次看清缺什么）
    // ============================================================

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var r = FindDeep(root.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    static void DumpChildren(Transform t, int depth)
    {
        if (depth > 4) return;
        var indent = new string(' ', depth * 2);
        Debug.Log($"[QuestBarBinder] {indent}└ {t.name}（{t.childCount} 子）");
        for (int i = 0; i < t.childCount; i++)
            DumpChildren(t.GetChild(i), depth + 1);
    }

    static void WarnOnce(ref bool flag, string msg)
    {
        if (flag) return;
        flag = true;
        Debug.LogWarning(msg);
    }
}
