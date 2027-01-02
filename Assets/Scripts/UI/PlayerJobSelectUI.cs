using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 进裂隙前职业三选一：优先加载 Prefabs/UI/PlayerJobSelect；缺则运行时白模。
/// </summary>
public partial class PlayerJobSelectUI : MonoBehaviour
{
    public const string PrefabResourcePath = "Prefabs/UI/PlayerJobSelect";

    /// <summary>选职提示：一行短句 + 放大字号（预制体原为两行 22 号字塞在 600×48 框里，挤压发糊）。
    /// 运行时与白模两条路径共用同一组值，避免同语义出现两个出口。</summary>
    const string HintText = "请选择职业，踏入裂隙";
    const int HintFontSize = 30;

    /// <summary>卡片属性行小字统一字号（预制体烤死 18，运行时改这里一处即可同时覆盖预制体与白模两条路径）。
    /// 只管血量/攻击/操控三行；技能信息（名字 / 描述）字号见下方两个常量。</summary>
    const int CardTextFontSize = 22;

    /// <summary>【2026-12-24 主人拍板】职业卡自带技能：技能名按品质色且比技能说明更大，说明本身也放大。
    /// 【2026-12-25 主人拍板】技能名拆成独立节点（下移 + 加描边），说明只放描述并再往下挪一点；
    /// 名字 / 说明各自定位，描边只作用于技能名（合在一个 Text 里会把说明一起描糊）。</summary>
    const int SkillNameFontSize = 26;
    const int SkillDescFontSize = 22;

    /// <summary>【2026-12-25】技能区两段共用框宽与 X：卡片中心锚局部坐标，x=34 正好落在左侧 skillicon 右边。</summary>
    const float SkillBoxX = 34f;
    const float SkillBoxWidth = 114f;
    /// <summary>技能名框中心 Y（原整块 Desc 中心 -166、首行顶 -108；下移到中心 -134，避开上方属性行）。</summary>
    const float SkillNameY = -134f;
    const float SkillNameBoxHeight = 34f;
    /// <summary>技能说明框中心 Y（框顶 -156，比原来跟着名字的下移约 26 单位；两行 22 号字，底边不压星级行）。</summary>
    const float SkillDescY = -186f;
    const float SkillDescBoxHeight = 60f;
    /// <summary>技能名描边粗细（颜色走 RarityPalette.Outline，与名牌描边同一真源）。</summary>
    const float SkillNameOutlineSize = 2f;

    public static PlayerJobSelectUI Instance { get; private set; }

    /// <summary>选职界面当前是否开着（FirstRunGuide 复弹气泡的闸门：弹窗开着时不许把气泡弹回屏上）。</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>【2026-11-20 主人拍板】职业弹窗双模式。默认 EnterBattle = 旧进本选职业（进本已改为不再弹，保留兼容不删）。
    /// FirstFree = 起名后首次免费定职业；ChangeJob = 角色页钻石换职业（走 DiamondSpendGate + TryChangeJob）。</summary>
    public enum PickMode { EnterBattle, FirstFree, ChangeJob }

    public struct Options
    {
        /// <summary>模式，默认 EnterBattle（旧路径全兼容）。</summary>
        public PickMode Mode;
        public bool TutorialForceSwordFirst;
        public bool RequireSwordShield;
        /// <summary>进入按钮文案；空 = 默认「进入裂隙」（冒险）。对战入口传「挑战」。
        /// 每次 Open 都重设按钮 Label 文本（DDOL 实例可能被不同调用方复用），只改 text 不动字体字号。</summary>
        public string EnterLabel;
        /// <summary>true = 免体力入口（对战走「对战次数」）：跳过体力检查与体力飘字，选完直接回调。</summary>
        public bool StaminaFree;
        /// <summary>【2026-11-15】本次进本体力真实消耗（冒险页按玩法传：主线 5 / 活动副本 10 或 15）。
        /// 非 0 时点按钮当帧就真扣体力，顶条数字跟着真源立刻变；进本由 StaminaSystem 的扣费出口
        /// 消费预扣标志跳过二次扣费，取消 / 中断由 RefundEnterPrecharge 幂等退还。0 = 不预扣。</summary>
        public int EnterStaminaCost;
    }

    struct CardBind
    {
        public Button Button;
        public Image Frame;
        public Image Icon;
        /// <summary>【2026-12-24】卡片内新加的技能图标（skillicon），按职业 CareerSkillId 加载对应图标。</summary>
        public Image SkillIcon;
        public Text Name;
        public Text Desc;
        /// <summary>【2026-12-25】技能名独立节点（带描边，与说明 Desc 分开定位；无自带技能的职业隐藏）。</summary>
        public Text SkillName;
        public Text HpStat;
        public Text AtkStat;
        public Text ControlStat;
        public Transform RatingRoot;
        public CanvasGroup DimGroup;
        public Outline SelectOutline;
        /// <summary>预制体里这张卡的原始 localScale（2026-11-11 起，选中/置灰缩放都以它为基准）。</summary>
        public Vector3 BaseScale;
    }

    Action _onEnterRift;
    /// <summary>【2026-11-20】非进本模式（首次定职 / 换职业）选中后的回调，参数是选中的职业。</summary>
    Action<PlayerJobId> _onPicked;
    /// <summary>【2026-11-20 拍板 / 11-21 修正】首次定职：每个职业首次被选中时各回调一次（弹该职业介绍），
    /// 同一职业重复点不再弹；换选没弹过的职业照样弹。仅 FirstFree 模式触发。</summary>
    Action<PlayerJobId> _onFirstSelect;
    /// <summary>【2026-11-21 主人拍板】已弹过介绍的职业集合：每个职业各一次，Open 时清空。</summary>
    readonly HashSet<PlayerJobId> _introShownJobs = new HashSet<PlayerJobId>();
    Options _opts;
    GameObject _root;
    Button _refreshBtn;
    Button _enterBtn;
    Button _closeBtn;
    Text _hint;
    Text _refreshLabel;
    Text _title;
    readonly List<CardBind> _cards = new List<CardBind>();
    readonly List<PlayerJobId> _offer = new List<PlayerJobId>();
    PlayerJobId? _selected;
    PlayerJobId? _lastPick;   // 【2026-10-18 主人拍板】上次出战的职业（「上次选择」角标用，不随本次点选变化）
    bool _refreshUsed;
    bool _built;
    bool _fromPrefab;
    bool _entering;   // 「进入裂隙」飘字期间防连点（协程 finally 归还）

    public static void Show(Action onEnterRift, Options opts = default)
    {
        Ensure().Open(onEnterRift, opts);
    }

    /// <summary>
    /// 【2026-11-20 主人拍板】起名后首次免费定职业：选中即 SetSelected（唯一职业真源），不扣钻石、不进本。
    /// 用于引导剧情起名之后，让玩家自己选职业（不再强制剑盾），并告知后期可换。
    /// </summary>
    public static void ShowFirstPick(Action<PlayerJobId> onPicked, Action<PlayerJobId> onFirstSelect = null)
    {
        Ensure().Open(null, new Options
        {
            Mode = PickMode.FirstFree,
            EnterLabel = "确定职业",
        }, onPicked, onFirstSelect);
    }

    /// <summary>
    /// 【2026-11-20 主人拍板】角色页「切换职业」：选中后走钻石二次确认门 → TryChangeJob
    /// （扣 500 钻 + 清右列退 80% + 切真源）。取消/失败弹窗不关，成功由 TryChangeJob 内部刷新。
    /// </summary>
    public static void ShowChangeJob(Action<PlayerJobId> onPicked)
    {
        Ensure().Open(null, new Options
        {
            Mode = PickMode.ChangeJob,
            EnterLabel = "确认转职",
        }, onPicked);
    }

    static PlayerJobSelectUI Ensure()
    {
        if (Instance != null) return Instance;

        var prefab = Resources.Load<GameObject>(PrefabResourcePath);
        if (prefab != null)
        {
            var inst = Instantiate(prefab);
            inst.name = "PlayerJobSelectUI";
            DontDestroyOnLoad(inst);
            // Missing Script 时 GetComponent 为 null，补挂即可按节点名绑定
            var ui = inst.GetComponent<PlayerJobSelectUI>();
            if (ui == null) ui = inst.AddComponent<PlayerJobSelectUI>();
            ui._fromPrefab = HasJobSelectHierarchy(inst.transform);
            return ui;
        }

        var go = new GameObject("PlayerJobSelectUI");
        DontDestroyOnLoad(go);
        return go.AddComponent<PlayerJobSelectUI>();
    }

    static bool HasJobSelectHierarchy(Transform root)
    {
        if (root == null) return false;
        return FindDeep(root, "Panel") != null && FindDeep(root, "JobCard0") != null;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        IsOpen = false;
    }

    /// <summary>Editor 白模生成器用：搭建完整层级（含本组件挂在根上）。</summary>
    public void BuildHierarchyForPrefab()
    {
        _fromPrefab = true;
        BuildRuntimeWhitebox(isPrefabBuild: true);
        BindFromHierarchy();
        GameFonts.ApplyToHierarchy(transform);
    }

    void Open(Action onEnterRift, Options opts, Action<PlayerJobId> onPicked = null, Action<PlayerJobId> onFirstSelect = null)
    {
        // 【2026-11-15】上次进本流程若中断（没走到消费标志），预扣的体力在这里对账退还，幂等。
        EndlessRiftRules.RefundPrechargedStamina();
        StaminaSystem.RefundEnterPrecharge();
        _onEnterRift = onEnterRift;
        _onPicked = onPicked;
        _onFirstSelect = onFirstSelect;
        _introShownJobs.Clear();   // 【2026-11-21】每次开界面重置「每职业各弹一次」记录
        _opts = opts;
        _selected = null;
        _refreshUsed = false;
        _entering = false;
        BuildIfNeeded();
        // 【2026-10-30 主人拍板】进入按钮文案随调用方变：对战=「挑战」，冒险=「进入裂隙」（空=默认）。
        // DDOL 实例两次 Open 可能来自不同调用方，每次都重设；只改 .text，不动字体/字号（预制体烤字当默认值）。
        if (_enterBtn != null)
        {
            var enterLabel = FindText(_enterBtn.transform, "Label");
            if (enterLabel != null)
                enterLabel.text = string.IsNullOrEmpty(_opts.EnterLabel) ? "进入裂隙" : _opts.EnterLabel;
        }
        // 【2026-10-17 主人报「弹窗有几率变大」】画布参数（绑定相机 + CanvasScaler）只在创建时套过一次，
        // 场景切换的 RefreshDdolCanvases 只换 worldCamera 不重套缩放，城镇/战斗相机来回切后
        // 弹窗会带着烙死的旧映射渲染整块变大。按 UICanvasSetup.RefreshPopup 的既有口径
        // （「DDOL 弹窗每次 Show/Open 时调用」）每次开界面重套一遍，与 BattleSettlementUI 等一致。
        var popupCanvas = GetComponent<Canvas>();
        // 【2026-10-30】挂 TownConfirm(910) 不挂 TownPopup(900)：本界面会从对战排行榜弹窗（900）里打开，
        // 同层排序不定 → 点击射线被弹窗全屏 Dim 吃掉（RewardPopup=905 / TownConfirm=910 同一口径的既有坑）。
        // 引导提示 TutorialHintUI 会动态跟到目标画布 +10（其 :394-398），压得住本界面，引导不受影响。
        if (popupCanvas != null)
            UICanvasSetup.RefreshPopup(popupCanvas, GameConfig.UiSort.TownConfirm);
        // 2026-10-15 主人拍板 每次开界面都补一次右上角关闭按钮 —— 机理：预制体路径和运行时白模路径都在 BuildIfNeeded 之后汇合到这一行，
        // 所以无论走哪条构建路线都一定有关闭按钮。
        EnsureCloseButton(FindDeep(transform, "Panel") ?? transform);
        // 【2027-01-02 云测 4 台选职业卡满 180s 根因】FirstFree 是必经定职步骤：点关闭只 Hide 不回调 onPicked，
        // 主协程会空等 jobPicked（真人也无处重新打开）。此模式隐藏关闭按钮；DDOL 复用，其它模式恢复显示。
        if (_closeBtn != null)
            _closeBtn.gameObject.SetActive(_opts.Mode != PickMode.FirstFree);
        RollOffers(forceSwordFirst: opts.TutorialForceSwordFirst);

        // 【2026-10-18 主人拍板】默认勾选上次职业：每次出战都重新三选一再点「进入裂隙」太重复，
        // 非引导局自动选中存档里的上次职业，玩家直接点「进入裂隙」就行；引导局不动（必须亲手选剑盾）。
        // 【2026-11-20】首次定职 / 换职业两种新模式不自动勾选：换职业选中当前职业没有意义，必须玩家自己挑。
        if (!opts.TutorialForceSwordFirst && opts.Mode == PickMode.EnterBattle)
        {
            var last = PlayerJobDefs.GetSelected();
            if ((!_opts.RequireSwordShield || last == PlayerJobId.SwordShield)
                && _offer.Contains(last))
            {
                _selected = last;
                _lastPick = last;
            }
        }
        RefreshCardsVisual();
        UpdateEnterInteractable();

        bool tut = opts.TutorialForceSwordFirst;   // 下面 ShowTutorialPickSword 还要用，别删

        // 【2026-10-11 主人拍板】职业池收到 3 个（剑盾/法师/游侠）后，刷新只能换顺序、刷不出新东西
        // → 刷新按钮**整颗隐藏**（主人原话「把那个刷新按钮隐藏」）。旧口径是引导局才隐藏。
        if (_refreshBtn != null)
        {
            _refreshBtn.gameObject.SetActive(false);
            _refreshBtn.interactable = false;
        }

        // 提示字缩短成一行并放大：预制体 Hint 是两行 22 号字塞在 600×48 的框（Wrap+Truncate），
        // 两行挤压发糊。文案/字号在这里统一设，预制体文件不动；只作用于 Hint 这一个节点。
        if (_hint != null)
        {
            // 【2026-11-20 主人拍板】首次定职 / 换职业两种非进本模式：告知玩家职业可后期更换。
            if (_opts.Mode == PickMode.FirstFree)
                _hint.text = "选择职业，后期可更换职业";
            else if (_opts.Mode == PickMode.ChangeJob)
                _hint.text = "选择要转成的职业（消耗钻石）";
            else
                _hint.text = HintText;
            _hint.fontSize = HintFontSize;
        }
        // 【2026-11-23】标题跟着模式走：换职业模式写「切换职业」。
        //（原来只有白模路径才改标题，预制体里烤死的「选择职业」在换职业模式下一直没改。）
        if (_title != null)
            _title.text = _opts.Mode == PickMode.ChangeJob ? "切换职业" : "选择职业";

        if (_root != null)
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }
        gameObject.SetActive(true);
        IsOpen = true;
        transform.SetAsLastSibling();
        if (!_fromPrefab)
            GameFonts.ApplyToHierarchy(transform);
        // 【2026-10-27】不再挂 TownPageDim：预制体/运行时白模两条路径各自都有 Dim（黑 0.72），
        // 再叠一层 TownPageDim(0.5) 会变成 0.86 有效黑度，屏底黑成一坨（主人报「底太黑了」）。

        // 【2026-10-17 主人拍板】引导局强制选剑盾的硬提示必须弹出——
        // 先把 FirstRunGuide 还盖着的「开始冒险」气泡暂收（FirstBattle 步骤未完成，
        // 协程继续等进战斗，之后 CoTalent 会重新弹气泡），否则让位逻辑会把硬提示吞掉
        if (tut && FirstRunGuide.Instance != null && !FirstRunGuide.Instance.IsFinished)
            FirstRunGuide.Instance.Hide();

        if (tut)
            ShowTutorialPickSword();
    }

    public void Hide()
    {
        // 【2026-11-15】取消路径（回调还没交出去）把按钮当帧预扣的体力退回去；
        // 成功路径 CoFloatStaminaThenEnter 已先摘 _onEnterRift 再 Hide，不会误退。
        if (_onEnterRift != null)
        {
            EndlessRiftRules.RefundPrechargedStamina();
            StaminaSystem.RefundEnterPrecharge();
        }
        IsOpen = false;
        if (_opts.TutorialForceSwordFirst)
        {
            TutorialHintUI.Instance?.Hide();
            // 【2026-10-17】取消路径（没进裂隙就关掉界面）把 FirstRunGuide 气泡请回来：
            // Open 时暂收的是「点开始冒险」气泡，FirstBattle 步骤还在等进战斗，
            // 不请回的话玩家关掉界面就失去指引。进裂隙路径 OnEnterRift 已先摘回调，不会走到这。
            if (_onEnterRift != null && FirstRunGuide.Instance != null
                && !FirstRunGuide.Instance.IsFinished)
                FirstRunGuide.Instance.NudgeReshow();
        }
        if (_root != null) _root.SetActive(false);
        else gameObject.SetActive(false);
    }

    void ShowTutorialPickSword()
    {
        // 【2026-10-15 主人报「上面一个引导 下面一个引导」】首次强制软引导（FirstRunGuide.FirstBattle）
        // 的气泡实际显示在屏上时，这条旧硬提示让位——同一个位置只准一层指引。
        // 【2026-10-17 主人拍板】判断从「步骤未完成」改成「气泡实际可见」：职业选择弹出时
        // Open() 已把气泡暂收，步骤虽然没完成，但屏上没有别的指引了，硬提示必须弹出来。
        if (FirstRunGuide.Instance != null && FirstRunGuide.Instance.IsOverlayVisible) return;
        RectTransform target = null;
        if (_cards.Count > 0 && _cards[0].Button != null)
            target = _cards[0].Button.transform as RectTransform;
        if (target == null) return;
        TutorialHintUI.Ensure().ShowHard("请选择剑盾卫士。", target);
    }

    void ShowTutorialEnterRift()
    {
        // 同上（2026-10-17 口径）：FirstRunGuide 气泡实际显示在屏上时才让位，
        // 只判「步骤未完成」会把引导局的硬提示整个吞掉（FirstBattle 到进战斗才算完成）。
        if (FirstRunGuide.Instance != null && FirstRunGuide.Instance.IsOverlayVisible) return;
        if (_enterBtn == null) return;
        var target = _enterBtn.transform as RectTransform;
        if (target == null) return;
        TutorialHintUI.Ensure().ShowHard("再点「进入裂隙」。", target);
    }

    /// <summary>
    /// 右上角关闭按钮：点一下等于 <see cref="Hide"/>，整个选择职业界面收掉。
    /// </summary>
    void EnsureCloseButton(Transform panel)
    {
        // 2026-10-15 主人拍板 预制体/层级里已经有 CloseBtn 就复用那颗，没有才由代码现场建 ——
        // 机理：美术摆好的节点优先，跑的是「缺了就自己生一个」，不是拿 null 兜底一条链。
        // 【2026-10-17】主人已在预制体里亲手摆好 CloseBtn（自带图标 / 缩放 0.3 / 自定位置）——
        // 手摆的只绑点击 + 引导局显隐，位置 / 尺寸 / 颜色 / 「×」字一概不碰；
        // 旧逻辑会把美术资源改坏：挪回右上角缩成 72×72（再乘手摆的 0.3 缩放只剩 ~22 像素）、
        // Image 染成紫褐底、图标上再叠印一个「×」。样式只由代码白模路径负责。
        var closeGo = FindDeep(panel, "CloseBtn");
        bool handPlaced = closeGo != null;
        if (closeGo == null)
        {
            closeGo = CreateUi("CloseBtn", panel.transform, typeof(Image), typeof(Button)).transform;

            // 2026-10-15 主人拍板 右上角定位：锚点和轴心都钉在右上，sizeDelta 定死 72×72，再往左下各缩 16 ——
            // 机理：锚在角上，面板怎么拉伸它都死死贴住右上角，不会被职业卡挤走。
            var rt = closeGo.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(72f, 72f);
            rt.anchoredPosition = new Vector2(-16f, -16f);

            // 2026-10-15 主人拍板 底图跟 RefreshBtn 同一套紫褐色 —— 机理：同色系读起来是一组界面控件，不抢中间职业卡的视觉重心。
            closeGo.GetComponent<Image>().color = new Color(0.35f, 0.28f, 0.42f, 1f);

            // 2026-10-15 主人拍板 复用节点底下已经有 Label 就不再建 —— 机理：重复建会是两个「×」叠印糊成一坨黑。
            if (FindText(closeGo, "Label") == null)
            {
                var label = CreateText(closeGo, "Label", "×", 34, TextAnchor.MiddleCenter);
                Stretch(label.rectTransform);
            }
        }

        // 2026-10-15 主人拍板 先把旧监听清干净再挂 —— 机理：每次 Open 都会走到这里，不去重就会一次点击触发多次 Hide。
        _closeBtn = closeGo.GetComponent<Button>() ?? closeGo.gameObject.AddComponent<Button>();
        _closeBtn.onClick.RemoveAllListeners();
        _closeBtn.onClick.AddListener(Hide);

        // 2026-10-15 主人拍板 排到最后画 —— 机理：挂在面板最上层，遮不住也点得到（不会被职业卡盖在下面失效）。
        // 【2026-10-17】只对代码现建的生效；手摆的尊重预制体里的顺序，不乱动层级。
        if (!handPlaced)
            closeGo.SetAsLastSibling();

        // 2026-10-15 主人拍板 引导局（强制先选剑盾那次）不显示这颗按钮 ——
        // 机理：引导局必须选了职业才能往下走，此时关掉界面会把引导卡死在中途，所以引导局直接不让它出现。
        if (_opts.TutorialForceSwordFirst)
            closeGo.gameObject.SetActive(false);
        else
            closeGo.gameObject.SetActive(true);
    }

    void BuildIfNeeded()
    {
        if (_built) return;
        _built = true;

        if (_fromPrefab || transform.Find("Dim") != null || transform.Find("Panel") != null)
        {
            BindFromHierarchy();
            EnsureCanvas();
            return;
        }

        BuildRuntimeWhitebox(isPrefabBuild: false);
        BindFromHierarchy();
    }

    void EnsureCanvas()
    {
        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null)
        {
            canvas = gameObject.AddComponent<Canvas>();
            if (gameObject.GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();
        }
        if (gameObject.GetComponent<CanvasScaler>() == null)
            gameObject.AddComponent<CanvasScaler>();
        // 【2026-10-30】同 Open()：TownConfirm(910)，避免与打开自己的 900 层弹窗同层竞价（射线被 Dim 吃掉）。
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownConfirm);
    }

    void BindFromHierarchy()
    {
        _cards.Clear();
        EnsureCanvas();

        _root = gameObject;
        var panel = FindDeep(transform, "Panel") ?? transform;
        _title = FindText(panel, "Title");
        _hint = FindText(panel, "Hint");

        var refreshGo = FindDeep(panel, "RefreshBtn");
        if (refreshGo != null)
        {
            _refreshBtn = refreshGo.GetComponent<Button>() ?? refreshGo.gameObject.AddComponent<Button>();
            _refreshBtn.onClick.RemoveAllListeners();
            _refreshBtn.onClick.AddListener(OnRefresh);
            _refreshLabel = FindText(refreshGo, "Label");
        }

        var enterGo = FindDeep(panel, "EnterRiftBtn");
        if (enterGo != null)
        {
            _enterBtn = enterGo.GetComponent<Button>() ?? enterGo.gameObject.AddComponent<Button>();
            _enterBtn.onClick.RemoveAllListeners();
            _enterBtn.onClick.AddListener(OnEnterRift);
        }

        for (int i = 0; i < 3; i++)
        {
            var cardTf = FindDeep(panel, "JobCard" + i);
            if (cardTf == null) continue;
            var bind = new CardBind
            {
                Button = cardTf.GetComponent<Button>() ?? cardTf.gameObject.AddComponent<Button>(),
                Frame = FindImage(cardTf, "Frame") ?? cardTf.GetComponent<Image>(),
                Icon = FindImage(cardTf, "Icon"),
                SkillIcon = FindImage(cardTf, "skillicon"),
                Name = FindText(cardTf, "Name"),
                Desc = FindText(cardTf, "Desc"),
                SkillName = FindText(cardTf, "SkillName"),
                HpStat = FindStatLineText(cardTf, "血量"),
                AtkStat = FindStatLineText(cardTf, "攻击"),
                ControlStat = FindStatLineText(cardTf, "操控"),
                RatingRoot = FindDeep(cardTf, "Rating")
            };
            // 兼容旧运行时白模 Label / 整块 Stats
            if (bind.Name == null) bind.Name = FindText(cardTf, "Label");
            if (bind.HpStat == null && bind.AtkStat == null && bind.ControlStat == null)
            {
                var legacy = FindText(cardTf, "Stats");
                if (legacy != null) bind.HpStat = legacy;
            }
            EnsureCardSelectFx(ref bind, cardTf);
            // 【2026-12-25】技能名独立节点（带描边）：预制体里没有，缺了就建一个，之后每次刷新只改文字/位置。
            if (bind.SkillName == null)
                bind.SkillName = CreateSkillNameNode(cardTf);
            // 基准 = 预制体里 JobCard 的原始缩放；后续选中/置灰只写「基准 × 倍率」，
            // 主人改预制体卡片大小后，选中放大/置灰缩小都跟着整体变。
            var bs = cardTf.localScale;
            bind.BaseScale = (bs.x <= 0.0001f || bs.y <= 0.0001f || bs.z <= 0.0001f) ? Vector3.one : bs;
            int idx = i;
            bind.Button.onClick.RemoveAllListeners();
            bind.Button.onClick.AddListener(() => OnCardClicked(idx));
            _cards.Add(bind);
        }
    }

    /// <summary>
    /// 手做卡的一行属性：行节点（名字=「血量 / 攻击 / 操控」）下面的 Text。
    ///
    /// <para>⚠ 2026-10-05 根因：预制体里这三个行节点是<b>图标大小</b>（26×24 / 28×29 / 31×31），
    /// 而它们下面的 <c>Stats</c> Text 是 <c>sizeDelta 0×0 + anchor 0~1 拉伸</c> →
    /// 文字被压进图标框里，配上 <c>Wrap + Truncate</c>，「血量 高」这种 4 个字被折行截断，
    /// 看着就像「没绑定数据 / 显示不对」。</para>
    ///
    /// <para>数据其实<b>一直在绑</b>。真正的病是那个畸形的小框。本方法只做一件兜底：
    /// 把 Text 的横向溢出改成 <see cref="HorizontalWrapMode.Overflow"/>，
    /// 让文字按原样完整画出来 —— <b>不动任何位置 / 尺寸 / 字体 / 颜色</b>（那些是美术的），
    /// 也不改预制体。要根治请主人在团结里把三个行节点的框拉宽（见汇报）。</para>
    /// </summary>
    static Text FindStatLineText(Transform card, string rowName)
    {
        var row = FindDeep(card, rowName);
        if (row == null) return null;
        var nested = FindText(row, "Stats");
        if (nested != null) return RelaxTextClipping(nested);
        var label = FindText(row, "Label");
        if (label != null) return RelaxTextClipping(label);
        return RelaxTextClipping(row.GetComponent<Text>());
    }

    /// <summary>
    /// 文字被塞进过小的框时，允许它溢出绘制（只放宽 overflow，不改 sizeDelta / 位置）。
    /// 用于属性行那种「框只有图标大小」的预制体结构。
    /// </summary>
    static Text RelaxTextClipping(Text t)
    {
        if (t == null) return null;
        var rt = t.rectTransform;
        if (rt == null) return t;
        // 只在框确实装不下时才放宽；框够大就完全不碰（保持美术的换行设置）
        float needW = t.fontSize * (t.text != null ? t.text.Length : 0) + 8f;   // 粗略：一个全角字 ≈ 一个 fontSize
        if (rt.rect.width >= needW) return t;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }


    /// <summary>【2026-11-22 主人拍板】三张职业卡位置固定：剑盾 → 游侠 → 法师，不再随机切换位置。
    /// 开/关职业的单一真源仍是 PlayerJobDefs.Playable（只定「有哪些职业」，这里只定「什么顺序」）：
    /// 按固定顺序逐个取开放职业，未开放的跳过 —— 不写死三张卡的下标，也不另造第二份职业池。</summary>
    static readonly PlayerJobId[] CardOrder =
    {
        PlayerJobId.SwordShield,
        PlayerJobId.Ranger,
        PlayerJobId.Mage
    };

    void RollOffers(bool forceSwordFirst)
    {
        _offer.Clear();
        // 【2026-11-22 主人拍板】固定顺序出牌，不再 Shuffle 随机换位。
        // 引导局（forceSwordFirst）剑盾本就排在首位；「只能选剑盾」的拦截在 OnCardClicked / OnEnterRift
        // 走 RequireSwordShield，与排位无关，故两种模式统一走同一套固定顺序。
        for (int i = 0; i < CardOrder.Length; i++)
            if (PlayerJobDefs.IsPlayable(CardOrder[i]))
                _offer.Add(CardOrder[i]);
        _selected = null;
    }

    void OnRefresh()
    {
        if (_refreshUsed || _opts.TutorialForceSwordFirst)
        {
            UIManager.Instance?.ShowToast("本局不能再刷新");
            return;
        }
        _refreshUsed = true;
        RollOffers(forceSwordFirst: false);
        RefreshCardsVisual();
        UpdateEnterInteractable();
        if (_refreshBtn != null) _refreshBtn.interactable = false;
        if (_refreshLabel != null) _refreshLabel.text = "已刷新";
    }

    void OnCardClicked(int index)
    {
        if (index < 0 || index >= _offer.Count) return;
        var job = _offer[index];
        // 【2026-11-23】换职业模式点当前职业：卡片已压暗并挂「当前」角标，这里直接挡掉不选中
        //（原来要一路点到「确认转职」才 toast 拒绝，白点两次）。
        if (_opts.Mode == PickMode.ChangeJob && job == PlayerJobDefs.GetSelected())
        {
            UIManager.Instance?.ShowToast("这已经是当前职业");
            return;
        }
        if (_opts.RequireSwordShield && job != PlayerJobId.SwordShield)
        {
            UIManager.Instance?.ShowToast("请先选择剑盾卫士");
            return;
        }
        _selected = job;
        // 【2026-11-20 拍板 / 11-21 主人修正】首次定职：每个职业首次被选中时各弹一拍该职业介绍，
        // 同一职业重复点不再弹；换选没弹过的职业照样弹。回调不置空，改由 _introShownJobs 去重。只作用 FirstFree 模式。
        if (_opts.Mode == PickMode.FirstFree && _onFirstSelect != null && !_introShownJobs.Contains(job))
        {
            _introShownJobs.Add(job);
            _onFirstSelect(job);
        }
        RefreshCardsVisual();
        UpdateEnterInteractable();
        if (_opts.TutorialForceSwordFirst && job == PlayerJobId.SwordShield)
            ShowTutorialEnterRift();
    }

    void RefreshCardsVisual()
    {
        bool hasSel = _selected.HasValue;
        // 2026-09-28 主人要求：推荐角标（tuijian）只给本次三张里星数最高的卡，并列最高则都给。
        int maxStars = 0;
        for (int i = 0; i < _offer.Count && i < _cards.Count; i++)
            maxStars = Mathf.Max(maxStars, PlayerJobDefs.Get(_offer[i]).RecommendStars);
        for (int i = 0; i < _cards.Count; i++)
        {
            if (i >= _offer.Count) continue;
            var def = PlayerJobDefs.Get(_offer[i]);
            var c = _cards[i];
            if (c.Name != null) c.Name.text = def.DisplayName;
            if (c.HpStat != null && c.AtkStat == null && c.ControlStat == null)
            {
                // 旧白模：单块 Stats
                c.HpStat.text = $"血量 {def.HpLabel}\n攻击 {def.AtkLabel}\n操控 {def.DiffLabel}";
                c.HpStat.fontSize = CardTextFontSize;
            }
            else
            {
                if (c.HpStat != null) { c.HpStat.text = $"血量 {def.HpLabel}"; c.HpStat.fontSize = CardTextFontSize; }
                if (c.AtkStat != null) { c.AtkStat.text = $"攻击 {def.AtkLabel}"; c.AtkStat.fontSize = CardTextFontSize; }
                if (c.ControlStat != null) { c.ControlStat.text = $"操控 {def.DiffLabel}"; c.ControlStat.fontSize = CardTextFontSize; }
            }
            // 【2026-12-24 主人拍板】Desc 由「职业描述」改为「自带技能的名字 + 描述」，
            // 与左侧 skillicon 组成「技能图标 + 技能介绍」。真源 = player_skills 表按 CareerSkillId，
            // 6 职业中当前只开放剑盾/游侠/法师，三者都有 CareerSkillId；无自带技能的职业回退原描述。
            // 【2026-12-25 主人拍板】名字拆到独立 SkillName 节点（往下 + 描边），Desc 只放说明并再往下挪一点。
            string careerSkillId = def.CareerSkillId;
            PlayerSkillTable.Row skillRow = default;
            bool hasCareerSkill = !string.IsNullOrEmpty(careerSkillId)
                                  && PlayerSkillTable.TryGet(careerSkillId, out skillRow);
            if (c.Desc != null)
            {
                // 预制体 Desc 是 94.38×96.57、18 号字，放「技能名 + 描述」太挤；
                // 运行时扩到 skillicon 右侧至卡边的空档（不动预制体），字号/颜色/位置在此统一设。
                var drt = c.Desc.rectTransform;
                drt.anchorMin = drt.anchorMax = new Vector2(0.5f, 0.5f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                c.Desc.supportRichText = true;
                c.Desc.horizontalOverflow = HorizontalWrapMode.Wrap;
                c.Desc.verticalOverflow = VerticalWrapMode.Truncate;
                c.Desc.fontSize = SkillDescFontSize;
                if (hasCareerSkill)
                {
                    // 说明：只放技能描述纯文本（名字已拆走），整块比原位置再往下挪一点。
                    drt.anchoredPosition = new Vector2(SkillBoxX, SkillDescY);
                    drt.sizeDelta = new Vector2(SkillBoxWidth, SkillDescBoxHeight);
                    c.Desc.text = string.IsNullOrEmpty(skillRow.Desc) ? "" : skillRow.Desc;
                    // 技能名：独立节点，下移到说明上方，品质色 + 描边（只描名字，不描说明）。
                    if (c.SkillName != null)
                    {
                        c.SkillName.gameObject.SetActive(true);
                        var nrt = c.SkillName.rectTransform;
                        nrt.anchorMin = nrt.anchorMax = new Vector2(0.5f, 0.5f);
                        nrt.pivot = new Vector2(0.5f, 0.5f);
                        nrt.anchoredPosition = new Vector2(SkillBoxX, SkillNameY);
                        nrt.sizeDelta = new Vector2(SkillBoxWidth, SkillNameBoxHeight);
                        c.SkillName.fontSize = SkillNameFontSize;
                        c.SkillName.alignment = TextAnchor.MiddleCenter;
                        c.SkillName.horizontalOverflow = HorizontalWrapMode.Overflow;
                        c.SkillName.verticalOverflow = VerticalWrapMode.Overflow;
                        c.SkillName.supportRichText = false;
                        // 技能名色值唯一出口：SkillDraftMeta.Rarity → SkillRarityUtil.Tint → RarityPalette。
                        c.SkillName.color = SkillRarityUtil.Tint(SkillDraftMeta.Rarity(careerSkillId));
                        c.SkillName.text = string.IsNullOrEmpty(skillRow.DisplayName) ? "自带技能" : skillRow.DisplayName;
                        var ol = c.SkillName.GetComponent<Outline>();
                        if (ol == null) ol = c.SkillName.gameObject.AddComponent<Outline>();
                        ol.effectColor = RarityPalette.Outline;
                        ol.effectDistance = new Vector2(SkillNameOutlineSize, -SkillNameOutlineSize);
                        ol.useGraphicAlpha = true;
                        ol.enabled = true;
                    }
                }
                else
                {
                    // 无自带技能：回退旧行为（整块 Desc 放职业描述），隐藏技能名节点。
                    if (c.SkillName != null) c.SkillName.gameObject.SetActive(false);
                    drt.anchoredPosition = new Vector2(SkillBoxX, -166f);
                    drt.sizeDelta = new Vector2(SkillBoxWidth, 116f);
                    c.Desc.text = string.IsNullOrEmpty(def.LongDesc) ? def.Blurb : def.LongDesc;
                }
            }
            ApplyRecommendStars(c.RatingRoot, def.RecommendStars);
            // 推荐角标：预制体每张卡有一颗 tuijian（三颗星左边），默认常开 —— 这里按「星数是否并列最高」控制显隐。
            if (c.Button != null)
            {
                var badge = FindDeep(c.Button.transform, "tuijian");
                if (badge != null)
                    badge.gameObject.SetActive(maxStars > 0 && def.RecommendStars >= maxStars);
            }
            if (c.Icon != null)
            {
                var sp = PlayerJobDefs.TryLoadJobIcon(_offer[i]);
                if (sp != null)
                {
                    c.Icon.sprite = sp;
                    c.Icon.color = Color.white;
                }
                // 无 Resources 图时保留 prefab 已拖 Sprite，不刷色块
            }
            // 【2026-12-24】skillicon 按 CareerSkillId 走 Resources 路径加载（不依赖 prefab 里写死的 sprite guid，
            // 三张卡预制体里目前暂挂同一张 career_charge 占位图，这里按职业覆盖成自己的技能图标）。
            if (c.SkillIcon != null && hasCareerSkill)
            {
                string iconPath = "UI/Icons/SkillIcon/" + careerSkillId;
                var sp = Resources.Load<Sprite>(iconPath);
                if (sp != null)
                    c.SkillIcon.sprite = sp;
                else
                    Debug.LogWarning("[PlayerJobSelectUI] 自带技能图标取不到：" + iconPath);
            }
            bool sel = hasSel && _selected.Value == _offer[i];
            // 【2026-11-23】换职业模式：当前职业那张卡不是候选（选它没意义），单独压暗 + 挂「当前」角标。
            bool isCurrent = _opts.Mode == PickMode.ChangeJob && _offer[i] == PlayerJobDefs.GetSelected();
            ApplyCardSelectVisual(c, sel, hasSel, isCurrent);
        }
        UpdateLastPickBadges();
        UpdateSuggestBadges();
        UpdateCurrentJobBadges();
    }


    void UpdateEnterInteractable()
    {
        if (_enterBtn != null)
            _enterBtn.interactable = _selected.HasValue;
    }

    /// <summary>【2027-01-02 A3 云测选职 180s 零点击诊断】对职业卡与「确定职业」按钮中心做射线检测，
    /// 打印排在最上面的命中对象及其 Canvas 排序，定位遮挡物（只打日志，不改任何状态/视觉参数）。</summary>
    public void DebugLogFirstPickRaycast(float waitedSec)
    {
        // 自检加固：纯诊断代码任何异常都不许打断外部选职协程
        try { DebugLogFirstPickRaycastInner(waitedSec); }
        catch (Exception e) { Debug.LogWarning("[JobSelectRay] 诊断异常（已吞，不影响流程）：" + e.Message); }
    }

    void DebugLogFirstPickRaycastInner(float waitedSec)
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null)
        {
            Debug.LogWarning($"[JobSelectRay] 等待 {waitedSec:F0}s：EventSystem.current 为 null，无法做射线");
            return;
        }
        var canvas = GetComponentInParent<Canvas>();
        var cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
        DebugLogRayTarget(es, cam, "职业卡0", _cards.Count > 0 && _cards[0].Button != null ? _cards[0].Button.gameObject : null, waitedSec);
        DebugLogRayTarget(es, cam, "确定按钮", _enterBtn != null ? _enterBtn.gameObject : null, waitedSec);
    }

    static void DebugLogRayTarget(UnityEngine.EventSystems.EventSystem es, Camera cam, string label, GameObject target, float waitedSec)
    {
        if (target == null || !target.activeInHierarchy)
        {
            Debug.LogWarning($"[JobSelectRay] 等待 {waitedSec:F0}s｜{label}：目标不存在或 inactive（target={(target != null ? "inactive" : "null")}）");
            return;
        }
        var rt = target.transform as RectTransform;
        Vector3 worldCenter = rt != null ? rt.TransformPoint(rt.rect.center) : target.transform.position;
        Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(cam, worldCenter);
        var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = screenPos };
        var results = new List<UnityEngine.EventSystems.RaycastResult>();
        es.RaycastAll(ped, results);

        int selfIdx = -1;
        for (int i = 0; i < results.Count; i++)
        {
            var go = results[i].gameObject;
            if (go == target || (go != null && go.transform.IsChildOf(target.transform))) { selfIdx = i; break; }
        }

        var sb = new System.Text.StringBuilder();
        sb.Append($"[JobSelectRay] 等待 {waitedSec:F0}s｜{label}({target.name}) active={target.activeInHierarchy} canvas=[{DescribeCanvas(target.transform)}] 屏坐标={screenPos} 命中数={results.Count} 自身首个命中序号={selfIdx}｜前5命中：");
        for (int i = 0; i < results.Count && i < 5; i++)
        {
            var go = results[i].gameObject;
            if (go == null) continue;
            string parentName = go.transform.parent != null ? go.transform.parent.name : "-";
            sb.Append($" {i + 1}){parentName}/{go.name}(canvas:[{DescribeCanvas(go.transform)}])");
        }
        Debug.Log(sb.ToString());
    }

    static string DescribeCanvas(Transform t)
    {
        var c = t != null ? t.GetComponentInParent<Canvas>() : null;
        if (c == null) return "none";
        var root = c.rootCanvas != null ? c.rootCanvas : c;
        return $"rootSort={root.sortingOrder},ownOrder={c.sortingOrder},override={c.overrideSorting},enabled={c.enabled},active={c.gameObject.activeInHierarchy}";
    }

    bool _autoPicking;

    /// <summary>
    /// 【2027-01-02 云测 R5】首次定职超时自动代选（仅 FirstFree）：
    /// 完整模拟玩家正常「点职业卡 → 点确定」路径（先 OnCardClicked 触发选卡与首次介绍回调，再 OnEnterRift 走原生确定），
    /// 不跳步骤、不改存档/奖励字段，后续介绍剧情与回调由主协程按原流程消费。
    /// 返回 true 表示本次已触发代选。
    /// </summary>
    public bool TryAutoPickFirstJobForTimeout()
    {
        if (_autoPicking || _opts.Mode != PickMode.FirstFree || _onPicked == null) return false;
        if (!gameObject.activeInHierarchy || _offer.Count == 0) return false;
        _autoPicking = true;
        try
        {
            if (!_selected.HasValue)
                OnCardClicked(0);
            if (!_selected.HasValue) return false;
            Debug.LogWarning($"[JobSelect] 首次定职超时未手动选择，自动代选={_selected.Value}（走原生确定回调）");
            OnEnterRift();
            return true;
        }
        finally
        {
            _autoPicking = false;
        }
    }

    void OnEnterRift()
    {
        // 【2026-10-30 排查日志】确认按钮点击确实到达（无这条=点击被吃，有这条=往下看 [Arena] 日志）
        Debug.Log($"[JobSelect] 进入按钮点击：selected={(_selected.HasValue ? _selected.Value.ToString() : "无")} StaminaFree={_opts.StaminaFree} label={(string.IsNullOrEmpty(_opts.EnterLabel) ? "进入裂隙" : _opts.EnterLabel)}");
        if (!_selected.HasValue)
        {
            UIManager.Instance?.ShowToast("请先选择职业");
            return;
        }
        if (_opts.RequireSwordShield && _selected.Value != PlayerJobId.SwordShield)
        {
            UIManager.Instance?.ShowToast("请先选择剑盾卫士");
            return;
        }

        // 【2026-11-20 主人拍板】双模式：非进本的两条路径在这里分流，绝不走下面的体力/进本逻辑。
        // ① 首次免费定职业：选中即 SetSelected（唯一真源），不扣钻石、不进本。
        // ② 换职业：先走 DiamondSpendGate 二次确认，确认回调里调 TryChangeJob
        //   （扣 500 钻 + 清右列退 80% + SetSelected，全在那一处事务里，本类绝不重复扣费/切职业）。
        if (_opts.Mode == PickMode.FirstFree)
        {
            var picked = _selected.Value;
            PlayerJobDefs.SetSelected(picked);
            var cb = _onPicked;
            _onPicked = null;
            // 【2026-11-23 主人报「这个框还延迟到了下个界面」】职业介绍框是 5 秒自动收的软引导，
            // 点「确定职业」马上就离开本界面，不停留 → 在这里立刻收掉，别把框带到下一个界面。
            TutorialHintUI.Instance?.Hide();
            Hide();
            cb?.Invoke(picked);
            return;
        }
        if (_opts.Mode == PickMode.ChangeJob)
        {
            PlayerJobId target = _selected.Value;
            var current = PlayerJobDefs.GetSelected();
            if (target == current)
            {
                UIManager.Instance?.ShowToast("当前已是该职业");
                return;
            }
            string fromName = PlayerJobDefs.Get(current).DisplayName;
            string toName = PlayerJobDefs.Get(target).DisplayName;
            // 【2026-11-23】把「到底退多少」算出来写进确认文案 —— 走 TalentSystem 的只读预览出口，
            // UI 这边不另算一份 0.8（口径含「背包扩容保留、不退」）。
            int refundPreview = TalentSystem.PreviewChangeJobRefund();
            string refundLine = refundPreview > 0
                ? $"右列天赋将清空，返还天赋石 {refundPreview}（已投的 80%，向下取整）。"
                : "右列暂无可返还的天赋石（还没往右列投过）。";
            DiamondSpendGate.Request(
                "更换职业",
                $"确定从「{fromName}」转为「{toName}」？\n{refundLine}\n左列金币天赋与背包扩容保留。",
                TalentSystem.CHANGE_JOB_DIAMOND_COST,
                () =>
                {
                    if (TalentSystem.TryChangeJob(target, out string reason))
                    {
                        var cb = _onPicked;
                        _onPicked = null;
                        Hide();
                        cb?.Invoke(target);
                    }
                    else if (!string.IsNullOrEmpty(reason))
                    {
                        UIManager.Instance?.ShowToast(reason);
                    }
                },
                okLabel: "确认转职",
                // 【2026-11-23】确认窗必须严格压在职业弹窗(910)之上：同层 910 排序不定，
                // 确认窗的全屏 Dim 会把职业弹窗的点击射线吃掉（项目里记过同款坑）。
                sortingOrder: GameConfig.UiSort.TownJobConfirm);
            return;
        }

        // 【2026-10-30 主人拍板】对战入口（StaminaFree）不查体力、不飘体力字：
        // 竞技场消耗的是「对战次数」，冒险的体力闸门会把对战误拦成「点按钮没反应」（体力不足只弹条 toast）。
        if (_opts.StaminaFree)
        {
            PlayerJobDefs.SetSelected(_selected.Value);
            var freeCb = _onEnterRift;
            _onEnterRift = null;   // 先摘回调再收界面：Hide 的气泡回弹只服务取消路径
            Hide();
            freeCb?.Invoke();
            return;
        }

        // 【2026-10-17 主人拍板】不再弹体力确认弹窗：体力够 → 按钮上方飘「体力图标-消耗数」
        // 上浮渐隐后直接走原「定职业 → 收界面 → 回调里扣体力进裂隙」；
        // 体力不足 → 不进，只出提示字（含回复倒计时）。
        int cost = AdventureUI.PendingEndlessRift
            ? StaminaSystem.ENDLESS_RIFT_COST
            : StaminaSystem.ADVENTURE_COST;
        if (StaminaSystem.Current < cost)
        {
            UIManager.Instance?.ShowToast(
                "体力不足，" + StaminaSystem.FormatCountdown(StaminaSystem.SecondsToNextPoint) + " 后回复 1 点");
            return;
        }

        // 【2026-11-15 主人拍板「顶条数字当场 -15，进战斗按钮也扣费」】只作用无限裂隙：
        // 点按钮这一帧就真扣 15 体力（真源写盘 + 顶条数字跟着变），每日次数仍在真正进本时扣；
        // 之后保存点确认选退出 / 点暗底 / 中途关窗，统一由 EndlessRiftRules.RefundPrechargedStamina 退还。
        // 主线 / 活动副本 / 引导局 / 竞技场（StaminaFree 已提前 return）一律不走裂隙这条。
        if (AdventureUI.PendingEndlessRift && !EndlessRiftRules.PrechargeStamina())
            return;

        // 【2026-11-15 主人拍板「冒险界面点进战斗那帧，顶条数字当场减」】主线 / 活动副本同口径：
        // 按钮当帧按本次真实消耗真扣体力（不再等 0.8 秒飘字跑完才在回调里扣，那时冒险页已经收走）。
        // 成功进本由 TrySpendForAdventure / TrySpendForActivityDungeon 消费标志、绝不重复扣；取消退还。
        // 裂隙走上面 EndlessRiftRules 那条（含每日次数与保存点确认退还），两者互斥。
        if (!AdventureUI.PendingEndlessRift && _opts.EnterStaminaCost > 0
            && !StaminaSystem.PrechargeForEnter(_opts.EnterStaminaCost))
            return;

        PlayerJobId job = _selected.Value;
        if (_opts.TutorialForceSwordFirst)
            TutorialHintUI.Instance?.Hide();   // 马上就进了，旧硬提示先收
        StartCoroutine(CoFloatStaminaThenEnter(job, cost));
    }

    /// <summary>
    /// 「进入裂隙」按钮上方飘一下「体力图标 -消耗数」（上浮渐隐约 0.8 秒），飘完走原进本流程。
    /// 飘字期间 _entering 防连点；中途界面被关掉时协程被打断，finally 归还标志位且不进裂隙（等同取消）。
    /// </summary>
    System.Collections.IEnumerator CoFloatStaminaThenEnter(PlayerJobId job, int cost)
    {
        if (_entering) yield break;
        _entering = true;
        try
        {
            GameObject floatGo = BuildStaminaCostFloat(cost);
            var group = floatGo != null ? floatGo.GetComponent<CanvasGroup>() : null;
            var rt = floatGo != null ? (RectTransform)floatGo.transform : null;
            const float Life = 0.8f;   // 飘字时长（秒）
            const float Rise = 30f;    // 上浮距离（像素）
            float baseY = rt != null ? rt.anchoredPosition.y : 0f;
            // 【2026-11-15 主人拍板】扣费时机不前移、真源不动，但点按钮当帧要在顶条体力条上「看到有扣除」：
            // 复用同一款飘字，挂到共享顶条的 体力Panel 上方（该模板 anchor(0.5,1)+pivot(0.5,0) 天然落在体力条顶边）。
            // 只作用无限裂隙；顶条取不到时静默跳过，不建节点、不兜底、不报错。
            GameObject barFloat = null;
            if (AdventureUI.PendingEndlessRift)
            {
                var top = TownSharedChrome.CachedTopBar;
                var bar = top != null ? FindDeep(top, "体力Panel") : null;
                if (bar != null) barFloat = BuildStaminaCostFloat(cost, bar);
            }
            var barGroup = barFloat != null ? barFloat.GetComponent<CanvasGroup>() : null;
            var barRt = barFloat != null ? (RectTransform)barFloat.transform : null;
            float barBaseY = barRt != null ? barRt.anchoredPosition.y : 0f;
            for (float t = 0f; t < Life; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(t / Life);
                if (rt != null) rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, baseY + Rise * k);
                if (group != null) group.alpha = 1f - k;
                if (barRt != null) barRt.anchoredPosition = new Vector2(barRt.anchoredPosition.x, barBaseY + Rise * k);
                if (barGroup != null) barGroup.alpha = 1f - k;
                yield return null;
            }
            if (floatGo != null) Destroy(floatGo);
            if (barFloat != null) Destroy(barFloat);
        }
        finally
        {
            _entering = false;
        }

        PlayerJobDefs.SetSelected(job);
        var cb = _onEnterRift;
        _onEnterRift = null;   // 先摘回调再收界面：Hide 的气泡回弹只服务取消路径
        Hide();
        cb?.Invoke();
    }

    /// <summary>
    /// 在「进入裂隙」按钮顶边上方挂一个临时飘字（体力图标 + "-N"），纯运行时白模、用完即毁。
    /// 挂在按钮自身下面锚顶边，预制体 / 白模两种按钮布局都不用改坐标。
    /// parent 非空时把同款飘字挂到共享顶条的「体力Panel」列；默认仍挂「进入裂隙」按钮。
    /// </summary>
    GameObject BuildStaminaCostFloat(int cost, Transform parent = null)
    {
        if (_enterBtn == null) return null;
        var btnRt = (parent != null ? parent : _enterBtn.transform) as RectTransform;
        if (btnRt == null) return null;

        // 上次协程被打断可能留了残影，先清掉再建新的
        var old = btnRt.Find("StaminaCostFloat");
        if (old != null) Destroy(old.gameObject);

        var go = new GameObject("StaminaCostFloat", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(btnRt, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 10f);
        rt.sizeDelta = new Vector2(170f, 58f);

        // 深色半透明底板（同 GlobalToastUI 口径），浅色按钮上也看得清
        var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(go.transform, false);
        var brt = (RectTransform)bg.transform;
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        var bimg = bg.GetComponent<Image>();
        bimg.color = new Color(0.08f, 0.07f, 0.1f, 0.62f);
        bimg.raycastTarget = false;

        var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(go.transform, false);
        var irt = (RectTransform)icon.transform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.pivot = new Vector2(0.5f, 0.5f);
        irt.sizeDelta = new Vector2(44f, 44f);
        irt.anchoredPosition = new Vector2(-40f, 0f);
        var img = icon.GetComponent<Image>();
        // 主人 2026-10-17 放入的体力新图（与资源条同一图标；邮件/每日登录体力格用的是药水图）
        img.sprite = Resources.Load<Sprite>("UI/Art/Icons/Common/icon_stamina");
        img.raycastTarget = false;
        bool hasIcon = img.sprite != null;
        icon.SetActive(hasIcon);

        var labelGo = new GameObject("Num", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        var lrt = (RectTransform)labelGo.transform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
        lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.sizeDelta = new Vector2(92f, 58f);
        lrt.anchoredPosition = new Vector2(hasIcon ? 28f : 0f, 0f);
        var t = labelGo.AddComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = 40;
        t.fontStyle = FontStyle.Bold;
        t.color = new Color(1f, 0.9f, 0.45f, 1f);
        t.alignment = hasIcon ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
        t.text = "-" + cost;
        t.raycastTarget = false;
        return go;
    }

}
