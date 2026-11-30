using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 天赋界面（参考 Art/UI/Talent/talent_reference.png）。
/// 左侧属性天赋（金币）+ 右侧辅助/专精（天赋石）；底部属性汇总与重置按钮。
/// 数据来自 TalentDefs；解锁逻辑预留事件，后续对接存档。
/// </summary>
public partial class TalentUI : MonoBehaviour
{
    public static TalentUI Instance { get; private set; }

    // 设计真值（TalentUI.prefab，2026-10-16 实测）：Panel 700×1100 → Columns 宽 628（stretch -72），
    // 左右列各 -4，左列视口约 302。节点宽取模板自身设计宽，不跟着列宽被拉/压。
    // 🔴 2026-10-16 主人拍板「以预制体的表现为准」：删掉旧 FitColumnsScale——它按 648 设计宽
    //    把 628 的列永久缩到 96.9%，运行时从来没和预制体一致过；现在一律按预制体原尺寸渲染，不缩放。
    // 【2026-11-19 三列网格】左列节点格子尺寸：三列排在一行，格子取 ~96 宽 / 112 高，留图标+角标。
    // 【2026-11-19 间距微调·以视觉为主】格子正方形 + 图标居中，左右图标间隔一致(约 8px 净距)。
    // 【第15轮】行距 8→24；【2026-11-19 主人拍板】每行间隔再大 50%：36→54（竖线随间隙自动变长）。
    const float LeftNodeH = 116f;     // 左列格子高（三列网格 cell 高，=宽，正方形）
    const float RightRowH = 126f;     // 兜底行高：同上（当前右模板 150）
    const float LeftNodeW = 116f;     // 左列格子宽（三列网格 cell 宽）；原单列 258.6
    const float RightRowW = 269.2f;
    // 【2026-11-21 主人拍板】右列天赋图标再放大 10%：0.77 → 0.847（连线/卡顶计算读 localScale 自动跟随）
    // 【2026-11-23 主人拍板】右列图标框换紫色六边形（天赋_0002_图层-2）并再放大 20%：0.847 × 1.2 = 1.0164
    // 【2026-11-23 主人拍板】右列天赋图标再放大 50%：1.0164 × 1.5 = 1.5246
    const float RightIconScale = 1.5246f;
    const int LeftGridColumns = 3;    // 左列网格列数（与 TalentDefs.LeftPerRow 一致）
    // 【2026-11-19 自适应】网格间距提成常量：左列竖线长度要按「格高+行距」算，间距只能有一处真源。
    const float LeftGapX = 8f;
    const float LeftGapY = 54f;
    // 【2026-11-19 主人拍板】滚动内容上下内边距：滑到顶/底时首末行不再被视口边界压住。
    // 左右列共用（右列铺满公式要扣掉上下这两段），只能有这一处真源。
    const int ContentPadY = 24;

    [Header("壳")]
    public Image panelImage;
    public Button closeButton;
    public Text titleText;
    public Text goldText;
    public Text stoneText;
    public Button stonePlusButton;

    [Header("美术（Inspector 里直接替换 Sprite）")]
    public Sprite sprPanelBg;
    public Sprite sprClose;
    public Sprite sprLeftCard;
    public Sprite sprRightCard;
    public Sprite sprFooter;
    public Sprite sprReset;
    public Sprite sprGoldBar;
    public Sprite sprStoneBar;
    public Sprite sprLeftHexOff;
    public Sprite sprLeftHexOn;
    public Sprite sprCheckOff;
    public Sprite sprCheckOn;
    public Sprite sprLeftLinkOff;
    public Sprite sprLeftLinkOn;
    public Sprite sprRightHex;
    public Sprite sprRightHexAlt;
    public Sprite sprDiamondOff;
    public Sprite sprDiamondOn;
    public Sprite sprRightLinkOff;
    public Sprite sprRightLinkOn;
    public Sprite sprLock;
    public Sprite sprArrow;

    [Header("左栏")]
    public ScrollRect leftScroll;
    public RectTransform leftContent;
    public Text leftTipText;
    public Text leftCostText;
    public GameObject leftNodeTemplate;

    [Header("右栏")]
    public ScrollRect rightScroll;
    public RectTransform rightContent;
    public Text rightTipText;
    public Text rightCostValueText;
    public GameObject rightRowTemplate;
    [Tooltip("右列首行（两选项，如物理/魔法专精）；默认识别 RightRowTemplate (1)")]
    public GameObject rightExtraRowTemplate;

    [Header("底栏")]
    public Text sumAttackText;
    public Text sumMagicText;
    public Text sumHpText;
    public Text sumDefText;
    public Text sumMagicDefText;   // 【2026-10-26】魔防（主人全文字版新增节点 SumDef1，运行时按名补绑）
    public Text sumCritText;
    public Text sumAtkSpdText;
    public Button resetButton;
    public Button resetButtonGray;
    /// <summary>【2026-10-27 主人新增节点】Footer/Icon/数量：遗忘药水持有数显示（×N），RefreshResetButton 写值。</summary>
    public Text resetPotionCountText;

    [Header("选择弹层")]
    public GameObject choicePopup;
    public Text choiceTitleText;
    public Text choiceDescText;
    public Button[] choiceButtons = new Button[3];
    public Text[] choiceLabels = new Text[3];
    public Image[] choiceIcons = new Image[3];
    public Button choiceConfirmButton;
    public Button choiceCancelButton;
    public GameObject choiceOptionTemplate;

    [Header("事件（对接用）")]
    public UnityEvent onClosed;
    public UnityEvent<int> onLeftUnlockRequested;   // L index 1..80
    public UnityEvent<int, int> onRightChoiceRequested; // R index, option index
    public UnityEvent onResetRequested;

    readonly List<LeftNodeView> _leftViews = new List<LeftNodeView>();
    readonly List<RightNodeView> _rightViews = new List<RightNodeView>();
    int _pendingRowIndex = -1;
    int _pendingSelectedOpt = -1;
    TalentDefs.TalentRightNode _pendingNode;
    bool _wired;
    bool _listsBuilt;
    /// <summary>
    /// 【2026-11-23】上一次建列表时的职业。右列行是按职业取视图（TalentDefs.RightNodes）一次性建好缓存的，
    /// 职业一变（钻石换职业）必须整列重建 —— 否则界面写着旧职业的节点名，点击却按共享 id
    ///（R_C1 / R_C2 / R_DUAL 三职业共用）落到新职业的节点上，效果与显示对不上。
    /// -1 = 还没建过。
    /// </summary>
    int _listsBuiltJobId = -1;

    // 右列「开通演出」（2026-10-13 主人拍板；【2026-11-05】触发源改人物升级：右列门槛改挂人物等级、
    // 门槛为 1~13 逐级）——人物等级跨过门槛时对应那批右列节点「暗→亮 + 放大缩小」提示玩家。
    // ⚠ 打开界面 / 重复刷新都不重播（RefreshRight 不碰这两个字段）。
    Coroutine _rightUnlockFx;
    readonly List<RightNodeView> _fxBatch = new List<RightNodeView>();

    // 【2026-10-18 主人拍板】二选一弹窗（物理/魔法专精解锁入口，带软引导）。
    // 注：解锁/升级「费用确认」弹窗 2026-10-21 起已改走通用弹出 StaminaConfirmPopup（见 Popups.cs），不再运行时建树。
    GameObject _mutexChoicePopup;
    Text _mutexChoiceCost;
    GameObject[] _mutexOptCards;
    Text[] _mutexOptLabels;
    Image[] _mutexOptIcons;
    TalentDefs.TalentRightNode _pendingMutexA;
    TalentDefs.TalentRightNode _pendingMutexB;
    int _pendingMutexSelected = -1;

    // 【2026-10-20 修·玩家报「职业专精点不了」】R_JOB 6选1 职业弹窗改运行时建树：
    // 手工版预制体的 ChoicePopup 只有 1 张选项卡且没有「确定」按钮，旧克隆布局
    //（x=-120+i×120）还会让卡两两重叠、飞出 Box——玩家点了弹不出能用的弹窗。
    // 口径：TownPopup(900) 运行时建树，不碰 prefab（6 卡 2 列×3 行，通用确认弹窗塞不下可选卡）。
    GameObject _jobChoicePopup;
    GameObject[] _jobOptCards;
    Text[] _jobOptLabels;
    Image[] _jobOptIcons;
    Text _jobChoiceCost;

    class LeftNodeView
    {
        public int index;
        public GameObject root;
        public Button button;
        public Image icon;
        public Text nameText;
        public Text effectText;
        public Image check;
        public Image line;      // 横向连线（同行节点之间）
        public Image lineV;     // 竖向连线（主人预制体 lineshu 节点，代码只绑不改）2026-11-19
        public Text levelTag;   // 左侧层级标记「LvN」（每行第一列显示一次）2026-11-19
        public GameObject redDot;
        public GameObject upgradeButton;
        public Text upgradeCostText;
        /// <summary>【2026-10-13 主人拍板】左列序号 L1…L40（贴在卡片左端，Iconbg 左边那块空位）。</summary>
        public Text orderText;
        /// <summary>【2026-11-20】模板内的解锁粒子 shengjieffect，绑定时取一次并 Stop；单点解锁才 Play。</summary>
        public ParticleSystem unlockFx;
    }

    class RightNodeView
    {
        public TalentDefs.TalentRightNode node;
        /// <summary>【2026-10-18 主人拍板】合并行的第二个节点（流派·物理专精 + 流派·魔法专精 二选一合一行）。
        /// null = 普通单节点行。数据/存档仍是两个节点，只合 UI。</summary>
        public TalentDefs.TalentRightNode node2;
        /// <summary>合并行专用：两个选项槽（Opt_0/Opt_1）的图标与名字，普通行为 null。</summary>
        public Image[] pairIcons;
        public Text[] pairLabels;
        public int visualIndex;
        public GameObject root;
        public Text titleText;
        public Text costText;
        public Image lockIcon;
        public Image diamond;
        /// <summary>菱形**上方**那段连线（预制体 Line）——最上一行没得连，隐藏。</summary>
        public Image lineUp;
        /// <summary>【2026-10-13 主人拍板】菱形**下方**那段连线（预制体 Line (1)，主人手工复制）——最下一行隐藏。</summary>
        public Image lineDown;
        public GameObject redDot;
        public Button button;
        /// <summary>2026-09-29：右上角红色「新」字（节点刚开通、还没点过才显示，点了就消失）。</summary>
        public Text newTag;
        /// <summary>【2026-11-20】模板内的解锁粒子 shengjieffect，绑定时取一次并 Stop；单点解锁才 Play。</summary>
        public ParticleSystem unlockFx;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        LoadArtSprites();
        if (panelImage == null)
            AutoBindFromHierarchy();
        EnsureFooterBindings();
        EnsureCurrencyBindings();
        EnsureChoicePopupBindings();
        CloseChoicePopup();
        EnsureVisibleTransform();
        WireClicks();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// 预热（T1，治「首次点击天赋卡顿」）：
    /// 进城镇空闲 / Loading 遮罩期间提前 Instantiate 并隐藏常驻，把同步重活
    /// （LoadArtSprites 22 个精灵 + EnsureLists 实例化全部节点 + 强制布局重建 +
    /// RefreshAll 首帧全量刷新，含红点 / 新标签 / 锁精灵的创建与加载）从「点击瞬间」
    /// 挪到「进城镇时」。点击时 Instance 已非 null，Show 仅走轻量刷新路径。
    /// </summary>
    public static void Prewarm()
    {
        if (Instance != null) return;
        var prefab = Resources.Load<GameObject>("Prefabs/Talent/TalentUI");
        if (prefab == null) return;
        var go = Instantiate(prefab);
        go.name = "TalentUI";
        // Instantiate 后物体 active：先跑重活（active 态下布局重建才正确），再隐藏常驻。
        Instance.EnsureLists();
        Instance.RefreshAll();
        Instance.ApplyFit(); // 2026-10-24 主人拍板：预热时也套瘦屏适配（见 TalentUI.Fit.cs）
        go.SetActive(false);
    }

    /// <summary>
    /// 【2026-11-23】换职业后调用：职业变了就先重建列表再刷新。
    /// ⚠ 页面没开（预热后一直 SetActive(false)）时**绝不在这里重建** —— 布局/尺寸在 inactive 画布上算歪，
    /// 与 Prewarm 的「先 active 跑重活再隐藏」同理。此时啥也不做，留给下次 Show()：
    /// Show 里先 SetActive(true) 再 EnsureLists()，那时按 _listsBuiltJobId 比对职业一次性重建。
    /// </summary>
    public void RefreshForJobChange()
    {
        if (!gameObject.activeInHierarchy) return;
        EnsureLists();   // 内部比对 _listsBuiltJobId，职业变了会整体重建
        RefreshAll();
    }

    public void Show()
    {
        EnsureVisibleTransform();
        EnsureCurrencyBindings();
        EnsureChoicePopupBindings();
        CloseChoicePopup(); // 预制体 ChoicePopup 默认可能为 active，打开时强制关
        CloseResetConfirm(); // 顺手关掉可能残留的洗点确认框（通用弹出 StaminaConfirmPopup）
        CloseMutexChoice();  // 顺手关掉可能残留的二选一弹窗
        CloseCostConfirm();  // 费用确认也走通用弹出，与上面两行同归一个 Close
        LoadArtSprites();
        if (!_wired) WireClicks();
        else WireChoiceConfirmIfNeeded();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        var canvas = UICanvasSetup.ApplyOn(gameObject, UICanvasSetup.ResolveUiCamera());
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownVeil, UICanvasSetup.ResolveUiCamera());
        // 已有自带 Dim 则不再叠 TownPageDim，避免过黑
        if (transform.Find("Dim") == null)
            TownPageDim.Ensure(transform);
        TavernUI.SetGuildHallOverlayMode(true);
        ApplyFit(); // 2026-10-24 主人拍板：每次打开现算瘦屏适配（9:16 零变化，见 TalentUI.Fit.cs）
        EnsureLists();
        // 【2026-11-11 主人拍板「打开界面后红点就可以消失了」】打开天赋页 = 本批新天赋已看过：
        // 记下当时人物等级（持久化），入口红点灭；以后升级跨过**更高**门槛才重新亮。
        // 必须在 RefreshAll 之前写，RefreshRight 按同一口径算红点；行内红色「新」字不受影响（仍走 IsNewlyOpen）。
        var sd = SaveSystem.Instance?.Data;
        if (sd != null)
        {
            bool seenChanged = false;
            if (sd.talentNewSeenLevel < LevelSystem.CurrentLevel)
            {
                sd.talentNewSeenLevel = LevelSystem.CurrentLevel;
                seenChanged = true;
            }
            // 【2026-11-14 主人拍板「打开天赋界面后不用在按钮上再显示红点」】把当前全部可升级节点记为已读，
            // 红点只对之后新出现的可升级节点亮（判定见 TalentSystem.HasUnseenUpgradeableRight）。
            string nowUpgradeable = TalentSystem.CollectUpgradeableRightIds(sd);
            if (!string.Equals(sd.talentUpgradeSeenIds, nowUpgradeable))
            {
                sd.talentUpgradeSeenIds = nowUpgradeable;
                seenChanged = true;
            }
            if (seenChanged) SaveSystem.Instance.Save();
        }
        // 【2026-11-19 拍板 / 2026-11-30 主人 A 案】仅当打开时确实有可买 / 可升天赋才算消费红点，钱不够时打开不算
        //（下次登录进程重启静态清零后重新判定；置位收口见 TalentSystem.ConsumeTalentEntryRedDot）。
        TalentSystem.ConsumeTalentEntryRedDot();
        RefreshAll();
    }

    public void Hide()
    {
        CloseChoicePopup();
        CloseMutexChoice();
        CloseCostConfirm();
        StopRightUnlockFx(); // 演出中途关界面：别把半截缩放/半截灰度留在节点上
        gameObject.SetActive(false);
        TavernUI.SetGuildHallOverlayMode(false);
        onClosed?.Invoke();
    }

    /// <summary>停掉右列开通演出并把缩放还原（下一次 RefreshRight 会把灰度/锁按真值重刷）。</summary>
    void StopRightUnlockFx()
    {
        if (_rightUnlockFx != null)
        {
            StopCoroutine(_rightUnlockFx);
            _rightUnlockFx = null;
        }
        for (int i = 0; i < _rightViews.Count; i++)
            if (_rightViews[i].root != null) _rightViews[i].root.transform.localScale = Vector3.one;
    }
}
