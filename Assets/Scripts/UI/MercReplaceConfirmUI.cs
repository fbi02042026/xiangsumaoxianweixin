using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 满员替换佣兵弹窗（2026-11-24 主人拍板）。
///
/// <para><b>为什么复用装备替换弹窗</b>：主人明确「类似替换装备的弹窗」→ 直接加载
/// <c>Resources/Prefabs/Battle/EquipReplaceConfirmPopup</c> 当底（面板 / 两栏 / 按钮全是现成美术），
/// 不新建预制体、不重跑生成器。预制体根上的 <see cref="EquipReplaceConfirmUI"/> 实例化后 Destroy 掉，
/// 与本项目 <c>MercObtainPopupUI.Ensure</c> 处理 stale 组件的既有手法一致。</para>
///
/// <para><b>栏位从哪来</b>：原预制体只有 ColumnNew / ColumnOld 两栏，主人要「新佣兵 + 现有几位」多栏。
/// 现 prefab（MercReplaceArtPopup）静态做全新 + 2 三栏；2026-11-30 局内佣兵上限 2→3 后，
/// 满三人时第四栏由 <see cref="EnsureBuilt"/> 从 ColumnOld2 克隆一份（「新 + 3」四栏），
/// 并按面板宽压到 <see cref="FourColScale"/> 重排 —— 三栏时仍以 prefab authored 位置为准，代码不动。</para>
///
/// <para>⚠ 排版不是预制体 authored 的，是下面几个常量摆的（改位置只改常量，别动预制体）。
/// 编辑器里看着不对就把 <see cref="ColScale"/> / <see cref="ColX"/> / <see cref="BtnY"/> 调一调。</para>
/// </summary>
public class MercReplaceConfirmUI : MonoBehaviour
{
    /// <summary>
    /// 换人窗 prefab（2026-11-26 起）。新 prefab = 美术稿 MercReplaceArtPopup：
    /// 三栏三钮已静态做全、缩放置好，运行时不再克隆；素材 guid 已在 prefab 内挂好。
    /// 旧 EquipReplaceConfirmPopup 仅留作 EquipReplaceConfirmUI（装备替换）使用，本窗不再借它。
    /// </summary>
    public const string PrefabPath = "Prefabs/Battle/MercReplaceArtPopup";

    /// <summary>与获得佣兵弹窗同一层（925）：波间三选一 920 之上，抽奖 920 之上。</summary>
    const int SortOrder = 925;

    /// <summary>没人点就自动换下较弱的那位（不吞奖励，跟装备替换的「超时按战力选」同精神）。</summary>
    const float TimeoutSec = 15f;

    // —— 三栏布局常量（640×800 面板）——
    /// <summary>单栏缩放：原栏 254 宽，三栏 ×0.72 ≈ 183，含间隙刚好排满 640。</summary>
    const float ColScale = 0.72f;
    /// <summary>左右两栏的 x 偏移（中栏恒 0）：±218 = 183 栏宽 + 35 间隙。</summary>
    const float ColX = 218f;
    /// <summary>栏的 y（沿用预制体 ColumnNew/ColumnOld authored 的 -358，顶对齐）。</summary>
    const float ColY = -358f;
    /// <summary>三颗按钮同一行的 y（沿用预制体按钮行的 -691）。</summary>
    const float BtnY = -691f;
    /// <summary>按钮缩放（跟栏同比例，200×62 → 144×45，三颗间距 218 不打架）。</summary>
    const float BtnScale = 0.72f;

    static MercReplaceConfirmUI _inst;

    /// <summary>弹窗是否开着（波次推进要等它收场，唯一判据）。</summary>
    public static bool IsOpen => _inst != null && _inst._root != null && _inst._root.activeSelf;

    /// <summary>
    /// 局已收尾（下一关直进 / 回城）时作废本次替换并收窗。
    /// 与 <see cref="EquipReplaceConfirmUI.CloseIfOpen"/> 同口径：没开着就空操作，不新建实例。
    /// 只 Hide 不够 —— 15 秒超时会 AutoPickWeaker → ReplaceRunMercAt，把旧局这次抽奖换进新一局，
    /// 所以必须置 <c>_answered</c> 断掉 Update，并清掉 <c>_onPick</c> 不让回调发出。
    /// </summary>
    public static void CloseIfOpen()
    {
        var ui = _inst;
        if (ui == null || ui._root == null || !ui._root.activeSelf) return;
        ui._answered = true;
        ui._onPick = null;
        ui._root.SetActive(false);
    }

    GameObject _root;
    Transform _panel;
    Transform _colNew;
    Transform _colOldA;
    Transform _colOldB;
    /// <summary>第三位现有佣兵的栏 / 替换钮（2026-11-30 局内佣兵上限 2→3）：
    /// prefab 只有新+2 三栏，这一栏运行时从 ColumnOld2 克隆一份，默认隐藏，满 3 人才亮。</summary>
    Transform _colOldC;
    Button _btnA;
    Button _btnB;
    Button _btnC;
    Button _cancelBtn;
    Button _dimBtn;
    Text _title;
    Text _verdict;
    bool _built;
    /// <summary>true = prefab 静态已做全三栏三钮（新 MercReplaceArtPopup），位置以 prefab 为准不重摆。</summary>
    bool _staticTriad;
    /// <summary>true = 当前按「四栏」摆过位；切回三栏时要复位成 prefab authored 位置。</summary>
    bool _fourColApplied;

    RunMercEntry _newEntry;
    /// <summary>结果回调：0/1/2 = 换下第几位；-1 = 不要了 / 没得选。</summary>
    System.Action<int> _onPick;
    bool _answered;
    float _timer;

    // ============================================================
    // 对外入口
    // ============================================================

    /// <summary>
    /// 弹「换下谁」。回调只发一次：0/1/2 = 换下第几位；-1 = 玩家点「不要了」或弹窗建不起来。
    /// 调用方（<see cref="RunDraftDirector"/>）在此回调里做账本替换 + 场上撤离。
    /// </summary>
    public static void Show(RunMercEntry newEntry, System.Action<int> onPick)
    {
        var ui = Ensure();
        if (ui == null)
        {
            Debug.LogError("[MercReplace] 弹窗建不起来，本次佣兵按「不要了」处理");
            onPick?.Invoke(-1);
            return;
        }

        ui._newEntry = newEntry;
        ui._onPick = onPick;
        ui._answered = false;
        ui._timer = 0f;
        ui._lastLeft = -1;
        ui.EnsureBuilt();
        if (!ui._built)
        {
            // 建不起来（缺 Panel/Column/按钮）就别开空窗：按「不要了」放行，绝不卡住波次
            Debug.LogError("[MercReplace] 三栏没建起来（预制体节点缺失），本次佣兵按「不要了」处理");
            ui._onPick = null;
            onPick?.Invoke(-1);
            return;
        }
        ui.Fill();
        ui.OpenRoot();
    }

    static MercReplaceConfirmUI Ensure()
    {
        if (_inst != null) return _inst;

        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[MercReplace] 找不到预制体 Resources/" + PrefabPath + "（装备替换弹窗的底）");
            return null;
        }

        // 【2026-11-30】本 prefab 根上还挂着 EquipReplaceConfirmUI：其 Awake 见 _inst 非空会
        // Destroy(gameObject)，把借壳的整窗一起毁掉。借壳期间压住它，本组件随后由下面的
        // Destroy(stale) 单独清掉，真的装备替换弹窗单例不受影响。
        EquipReplaceConfirmUI.BorrowShellInstantiating = true;
        GameObject go = null;
        try { go = Instantiate(prefab); }
        finally { EquipReplaceConfirmUI.BorrowShellInstantiating = false; }
        go.name = "MercReplaceConfirmPopup";
        // 借底不借逻辑：装备替换的控制器必须干掉，否则它也在同一个 Root 上抢按钮/刷内容
        var stale = go.GetComponent<EquipReplaceConfirmUI>();
        if (stale != null) Destroy(stale);
        // 美术落地脚本已完成任务（素材 guid 已静态挂进 prefab），运行时留着会在 Awake 里
        // 按老路径重贴、覆盖主人在编辑器里替换好的图 —— 直接禁用（组件保留，方便回退）。
        var artApply = go.GetComponent<MercReplaceArtApply>();
        if (artApply != null) artApply.enabled = false;

        var canvas = go.GetComponent<Canvas>();
        if (canvas == null) canvas = go.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, SortOrder);
        DontDestroyOnLoad(go);

        var ui = go.GetComponent<MercReplaceConfirmUI>();
        if (ui == null) ui = go.AddComponent<MercReplaceConfirmUI>();
        return ui;
    }

    void Awake()
    {
        if (_inst != null && _inst != this)
        {
            Destroy(gameObject);
            return;
        }
        _inst = this;
        Bind();
        if (_root != null) _root.SetActive(false);
    }

    void OnDestroy()
    {
        if (_inst == this) _inst = null;
    }

    // ============================================================
    // 绑定 / 建三栏
    // ============================================================

    void Bind()
    {
        _root = transform.Find("Root")?.gameObject ?? gameObject;
        _panel = UiFind.Deep(_root.transform, "Panel");
        _colNew = UiFind.Deep(_root.transform, "ColumnNew");
        _colOldA = UiFind.Deep(_root.transform, "ColumnOld");
        _title = GetText(UiFind.Deep(_root.transform, "Title"))
                 ?? GetText(UiFind.Deep(_root.transform, "biaoti"));
        _verdict = GetText(UiFind.Deep(_root.transform, "Verdict"));
        _cancelBtn = UiFind.Deep(_root.transform, "KeepButton")?.GetComponent<Button>();
        _dimBtn = UiFind.Deep(_root.transform, "Dim")?.GetComponent<Button>();

        if (_panel == null) Debug.LogError("[MercReplace] 预制体缺少 Panel，三栏摆不出来");
        if (_colNew == null) Debug.LogError("[MercReplace] 预制体缺少 ColumnNew");
        if (_colOldA == null) Debug.LogError("[MercReplace] 预制体缺少 ColumnOld");
        if (_cancelBtn == null) Debug.LogError("[MercReplace] 预制体缺少 KeepButton");
    }

    /// <summary>
    /// 只建一次：克隆第三栏 + 两颗「替换」钮，三栏/三钮统一摆位。
    /// 预制体本身一个字节不动（运行时克隆，Unity 自己生成 fileID）。
    /// </summary>
    void EnsureBuilt()
    {
        if (_built) return;
        if (_panel == null || _colOldA == null || _cancelBtn == null) return;

        // 新 prefab（MercReplaceArtPopup）：第三栏 / 第二颗替换钮已静态做全且摆位已定，
        // 直接绑定现成节点，绝不克隆、绝不重摆（旧 ColX/BtnY 常量是 640 面板年代的，套到
        // 现在 550 面板会把三栏挤出框）。静态节点缺失时才回退到旧的克隆分支。
        _colOldB = UiFind.Deep(_root.transform, "ColumnOld2");
        _btnA = UiFind.Deep(_root.transform, "ReplaceButton")?.GetComponent<Button>();
        _btnB = UiFind.Deep(_root.transform, "ReplaceButton2")?.GetComponent<Button>();
        bool staticReady = _colOldB != null && _btnA != null && _btnB != null;
        _staticTriad = staticReady;

        if (staticReady)
        {
            // 静态三栏三钮：位置/缩放全以 prefab 为准，代码一个 rect 都不动。
            if (_btnA != null) _btnA.onClick.RemoveAllListeners();
            if (_btnB != null) _btnB.onClick.RemoveAllListeners();
        }
        else
        {
            // 旧底回退（仅当 prefab 没做全三栏时才会走到）：克隆 + 按常量重摆。
            var srcBtn = UiFind.Deep(_root.transform, "ReplaceButton")?.GetComponent<Button>();
            if (srcBtn == null)
            {
                Debug.LogError("[MercReplace] 预制体缺少 ReplaceButton，无法克隆「替换」钮");
                _built = true;
                return;
            }
            _colOldB = Instantiate(_colOldA.gameObject, _panel).transform;
            _colOldB.name = "ColumnOld2";
            _btnA = CloneButton(srcBtn, "ReplaceBtnA");
            _btnB = CloneButton(srcBtn, "ReplaceBtnB");
            srcBtn.gameObject.SetActive(false);
            PlaceColumn(_colNew, -ColX);
            PlaceColumn(_colOldA, 0f);
            PlaceColumn(_colOldB, ColX);
            PlaceButton(_btnA, -ColX);
            PlaceButton(_btnB, 0f);
            PlaceButton(_cancelBtn, ColX);
        }
        SetLabel(_cancelBtn, "不要了");

        // 第三位现有佣兵的栏 + 替换钮：prefab 里没有第四栏，这里克隆 ColumnOld2 / ReplaceButton2
        // （运行时实例，不改预制体文件）。默认隐藏，Fill 时按队伍人数亮。
        // 只在静态三栏母版下克隆：旧底回退分支（640 面板只摆得下三栏）克隆了也无处可放，
        // 宁可少一栏并让 ApplyLayout 报错，也不要克隆个没摆位的栏叠在第二位身上。
        if (_staticTriad && _colOldB != null)
        {
            _colOldC = Instantiate(_colOldB.gameObject, _colOldB.parent).transform;
            _colOldC.name = "ColumnOld3";
        }
        if (_staticTriad && _btnB != null)
            _btnC = CloneButton(_btnB, "ReplaceBtnC");
        if (_colOldC != null) _colOldC.gameObject.SetActive(false);
        if (_btnC != null) _btnC.gameObject.SetActive(false);

        _btnA.onClick.AddListener(() => Answer(0));
        _btnB.onClick.AddListener(() => Answer(1));
        if (_btnC != null) _btnC.onClick.AddListener(() => Answer(2));
        _cancelBtn.onClick.RemoveAllListeners();
        _cancelBtn.onClick.AddListener(() => Answer(-1));
        // 点暗带也当「不要了」：玩家必须给个结果，但不要卡死；与装备替换「不许点空白关」不同，
        // 这里关掉等于放弃本次奖励，语义明确，不需要二次确认。
        if (_dimBtn != null)
        {
            _dimBtn.onClick.RemoveAllListeners();
            _dimBtn.onClick.AddListener(() => Answer(-1));
        }

        _built = true;
    }

    Button CloneButton(Button src, string name)
    {
        var go = Instantiate(src.gameObject, _panel);
        go.name = name;
        go.SetActive(true);
        var btn = go.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        return btn;
    }

    static void PlaceColumn(Transform col, float x)
    {
        var rt = col as RectTransform;
        if (rt == null) return;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, ColY);
        rt.localScale = new Vector3(ColScale, ColScale, 1f);
    }

    static void PlaceButton(Button btn, float x)
    {
        var rt = btn.transform as RectTransform;
        if (rt == null) return;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, BtnY);
        rt.localScale = new Vector3(BtnScale, BtnScale, 1f);
    }

    // ============================================================
    // 栏位摆放（2026-11-30 局内佣兵上限 2 → 3）
    // 三栏（新 + 2）是美术在 MercReplaceArtPopup 里逐像素摆的，代码一像素不动；
    // 满三人才是四栏，550 宽面板放不下 4 × 144，统一压到 FourColScale 后重排。
    // ============================================================

    /// <summary>四栏缩比：200 宽栏 ×0.62 = 124，四栏 + 三间隙 ≤ 550。</summary>
    const float FourColScale = 0.62f;
    /// <summary>四栏横向间距（124 栏宽 + 13 间隙；对称摆，两侧各留 ~27）。</summary>
    const float FourColStep = 137f;
    /// <summary>prefab authored 的三栏几何（ColumnNew/Old/Old2 与三颗钮的 y / 缩比 / 间距）。</summary>
    const float AuthoredColY = -259f;
    const float AuthoredBtnY = -410f;
    const float AuthoredColScale = 0.72f;
    const float AuthoredColStep = 150f;

    /// <summary>
    /// 栏位摆放的唯一出口：新 + 现有 <paramref name="oldCount"/> 位。
    /// ≤2 位 = prefab authored 三栏（从四栏切回来要复位）；3 位 = 四栏重排，否则第四栏挤出面板。
    /// 旧底回退分支（<c>_staticTriad == false</c>）不在这里管，它有自己的 640 面板常量。
    /// </summary>
    void ApplyLayout(int oldCount)
    {
        if (!_staticTriad)
        {
            // 旧底回退分支只管三栏（新 + 2）。真出现 3 位现有佣兵说明母版没做全，报出来别静默丢人。
            if (oldCount > 2)
                Debug.LogError("[MercReplace] 旧底矩阵摆不下「新 + 3」四栏（缺 MercReplaceArtPopup），第 3 位佣兵不可选");
            return;
        }

        if (oldCount < 3)
        {
            if (_fourColApplied) { RestoreAuthoredLayout(); _fourColApplied = false; }
            return;
        }

        var cols = new[] { _colNew, _colOldA, _colOldB, _colOldC };
        var btns = new[] { _cancelBtn, _btnA, _btnB, _btnC };
        for (int i = 0; i < cols.Length; i++)
        {
            float x = (i - 1.5f) * FourColStep;
            PlaceAt(cols[i], x, AuthoredColY, FourColScale);
            PlaceAt(btns[i] != null ? btns[i].transform : null, x, AuthoredBtnY, FourColScale);
        }
        _fourColApplied = true;
    }

    /// <summary>复位成 prefab authored 的三栏位置（四栏 → 三栏时才需要）。</summary>
    void RestoreAuthoredLayout()
    {
        var cols = new[] { _colNew, _colOldA, _colOldB };
        var btns = new[] { _cancelBtn, _btnA, _btnB };
        for (int i = 0; i < cols.Length; i++)
        {
            float x = (i - 1f) * AuthoredColStep;
            PlaceAt(cols[i], x, AuthoredColY, AuthoredColScale);
            PlaceAt(btns[i] != null ? btns[i].transform : null, x, AuthoredBtnY, AuthoredColScale);
        }
    }

    static void PlaceAt(Transform t, float x, float y, float scale)
    {
        var rt = t as RectTransform;
        if (rt == null) return;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.localScale = new Vector3(scale, scale, 1f);
    }

    static void SetLabel(Button btn, string text)
    {
        if (btn == null) return;
        var t = btn.transform.Find("Label");
        var label = t != null ? t.GetComponent<Text>() : btn.GetComponentInChildren<Text>(true);
        if (label != null) label.text = text;
    }

    // ============================================================
    // 填充
    // ============================================================

    void Fill()
    {
        if (_newEntry == null) return;
        var mercs = RunLoadout.Mercs();

        if (_title != null) _title.text = "换下谁？";
        if (_verdict != null) _verdict.text = "点哪位就换下哪位，新佣兵顶上";

        // 第一栏 = 新佣兵（只读，没有替换钮）
        FillColumn(_colNew, _newEntry, isNew: true);

        // 后 N 栏 = 现有每位佣兵各一栏（有替换钮）；人不够就把整栏和按钮藏掉
        int count = mercs != null ? mercs.Count : 0;
        FillColumn(_colOldA, count > 0 ? mercs[0] : null, isNew: false);
        bool hasB = count > 1;
        FillColumn(_colOldB, hasB ? mercs[1] : null, isNew: false);
        if (_colOldB != null) _colOldB.gameObject.SetActive(hasB);
        if (_btnB != null) _btnB.gameObject.SetActive(hasB);

        // 第三位（2026-11-30 局内佣兵上限 2→3）：栏与钮是克隆件，人不够就整组藏掉
        bool hasC = count > 2;
        FillColumn(_colOldC, hasC ? mercs[2] : null, isNew: false);
        if (_colOldC != null) _colOldC.gameObject.SetActive(hasC);
        if (_btnC != null) _btnC.gameObject.SetActive(hasC);

        // 摆位唯一出口：三栏沿用 prefab authored；满 3 人（四栏）按面板宽重排
        ApplyLayout(count);

        // 只有一位（理论不该发生：满员才弹）→ 旧底把左钮居中；静态三栏位置已定，不挪。
        if (!hasB && _btnA != null && !_staticTriad) PlaceButton(_btnA, 0f);

        if (_btnA != null) _btnA.gameObject.SetActive(count > 0);

        if (_root != null)
        {
            _root.SetActive(true);
            transform.SetAsLastSibling();
            GameFonts.ApplyToHierarchy(transform);
        }
    }

    void FillColumn(Transform col, RunMercEntry e, bool isNew)
    {
        if (col == null) return;

        if (e == null)
        {
            SetText(col, "Name", "无");
            SetText(col, "Info", "");
            SetText(col, "Desc", "");
            SetText(col, "Lv", "");
            SetText(col, "Head", "");
            SetRoleBadge(col, null);
            SetIconBg(col, MercRosterDefs.MercRarity.Common, false);
            SetIcon(col, null);
            return;
        }

        bool hasRoster = MercRosterDefs.TryGetByHireId(e.hireId, out var def);
        if (!hasRoster) hasRoster = MercRosterDefs.TryGetByAssetId(e.mercId, out def);
        var rarity = hasRoster ? def.Rarity : MercRosterDefs.MercRarity.Common;

        string name = !string.IsNullOrEmpty(e.displayName)
            ? e.displayName
            : (hasRoster && !string.IsNullOrEmpty(def.Name) ? def.Name : e.mercId);
        SetText(col, "Name", name);

        string rarityName = SkillRarityUtil.DisplayName(SkillRarityUtil.FromMerc(rarity));
        int star = Mathf.Clamp(e.star, 1, 5);
        SetText(col, "Info", rarityName + "　★" + star);

        int power = PowerCalc.MercPowerOf(
            string.IsNullOrEmpty(e.hireId) ? e.mercId : e.hireId, e.mercId, Mathf.Max(1, e.level));
        // Desc 只放战力一行：Lv 节点就在 Desc 下方（y=-269），
        // Desc 多拼一行状态会直接压在 Lv 上面。
        SetText(col, "Desc", "战力 " + power);

        // Head = 栏顶状态标签（原预制体自带节点）。
        // 不写就会一直显示 prefab 里的静态文案，换人后状态就错了。
        string state = isNew ? "新获得" : (e.fallen ? "已阵亡" : "在场");
        SetText(col, "Head", state);
        var headT = GetText(UiFind.Deep(col, "Head"));
        if (headT != null)
            headT.color = isNew ? RarityPalette.Gold
                : (e.fallen ? RarityPalette.PowerLoss : Color.white);

        // 名字/稀有度行跟稀有度同色（与头像栏、卡面同一张 RarityPalette）
        var nameT = GetText(UiFind.Deep(col, "Name"));
        if (nameT != null) nameT.color = RarityPalette.Get(rarity);
        var infoT = GetText(UiFind.Deep(col, "Info"));
        if (infoT != null) infoT.color = RarityPalette.Get(rarity);
        FitNameLine(col, "Name");
        FitNameLine(col, "Info");

        // Lv 节点：局内佣兵等级真源 = RunMercEntry.level（与战力计算同值）
        SetText(col, "Lv", "Lv " + Mathf.Max(1, e.level));

        // Role 节点：职业四分类徽标，唯一出口 JobIconResolver.CombatBadge（招募卡同款口径）。
        // 取不到就隐藏节点，不换图兜底（R2）。
        string job = hasRoster ? def.JobName
            : (MercenaryManager.Instance != null ? MercenaryManager.Instance.GetJobName(e.mercId) : null);
        SetRoleBadge(col, JobIconResolver.CombatBadge(job));

        SetIcon(col, MercPortraitSprites.GetHead(string.IsNullOrEmpty(e.hireId) ? e.mercId : e.hireId));
        SetIconBg(col, rarity, true);

        // 装备专用的「战力行 / 新角标」在本弹窗没有意义：显式关掉，避免克隆栏带着残留
        var zhanli = UiFind.Deep(col, "zhanli");
        if (zhanli != null) zhanli.gameObject.SetActive(false);
        var newMark = UiFind.Deep(col, "NewMark");
        if (newMark != null) newMark.gameObject.SetActive(false);
    }

    static void SetText(Transform col, string node, string text)
    {
        var t = GetText(UiFind.Deep(col, node));
        if (t != null) t.text = text;
    }

    static Text GetText(Transform t) => t != null ? t.GetComponent<Text>() : null;

    /// <summary>名字/稀有度行：长文本换行不溢出栏宽（字号保持 prefab 设定，不放大）。</summary>
    static void FitNameLine(Transform col, string node)
    {
        var t = GetText(UiFind.Deep(col, node));
        if (t == null) return;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = false;
    }

    /// <summary>Role 职业徽标：只换图片。
    /// ◆ 节点宽高 / preserveAspect / 颜色全以 prefab 作者设定为准，代码一律不碰。</summary>
    static void SetRoleBadge(Transform col, Sprite sp)
    {
        var img = UiFind.Deep(col, "Role")?.GetComponent<Image>();
        if (img == null) return;
        img.sprite = sp;
        // 空图时关掉组件避免露出纯色块；不改任何 RectTransform
        img.enabled = sp != null;
    }

    static void SetIcon(Transform col, Sprite sp)
    {
        var icon = UiFind.Deep(col, "Icon")?.GetComponent<Image>();
        if (icon == null) return;
        icon.sprite = sp;
        // 头像节点宽高 / preserveAspect 以 prefab 为准，不在这里重设
        icon.enabled = sp != null;
    }

    static void SetIconBg(Transform col, MercRosterDefs.MercRarity rarity, bool on)
    {
        var bg = UiFind.Deep(col, "Iconbg")?.GetComponent<Image>();
        if (bg == null) return;
        if (!on) { bg.sprite = null; bg.enabled = false; return; }
        // 头像框真源 = 主人定的酒馆竖版三档（204×248，与招募池/竞技场货架/佣兵获得弹窗同套）。
        // ◆ 不要回退成 LoadPortraitFrame：那是战斗 HUD 的 200×96 横条框，
        // 塞进 110×110 节点会被拉伸变形（2026-11-26 主人反复指出过）。
        var sp = MercHireSession.LoadTavernCardFrame(rarity);
        bg.sprite = sp;
        // 框节点宽高 / Image.Type / preserveAspect 全按 prefab 作者设定，只换图不改比例
        bg.enabled = sp != null;
    }

    // ============================================================
    // 收场
    // ============================================================

    void Update()
    {
        if (_root == null || !_root.activeSelf || _answered) return;
        _timer += Time.unscaledDeltaTime;
        int left = Mathf.Max(0, Mathf.CeilToInt(TimeoutSec - _timer));
        if (_verdict != null && left != _lastLeft)
        {
            _lastLeft = left;
            _verdict.text = "点哪位就换下哪位，新佣兵顶上\n<b>" + left + "</b> 秒后自动换下较弱的";
        }
        if (_timer >= TimeoutSec) Answer(AutoPickWeaker());
    }

    int _lastLeft = -1;

    /// <summary>超时兜底：有阵亡的换阵亡的，否则换战力低的（与装备替换「超时按战力选」同精神）。</summary>
    int AutoPickWeaker()
    {
        var mercs = RunLoadout.Mercs();
        if (mercs == null || mercs.Count == 0) return -1;
        if (mercs.Count == 1) return 0;

        // 优先换阵亡的；没有阵亡就换战力最低的（并列取靠前那位）。人数上限走 RunLoadout.MaxRunMercs，别写死两位。
        int best = -1;
        int bestPower = int.MaxValue;
        for (int i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            if (m != null && m.fallen) return i;
            int p = m == null ? 0 : PowerCalc.MercPowerOf(
                string.IsNullOrEmpty(m.hireId) ? m.mercId : m.hireId, m.mercId, Mathf.Max(1, m.level));
            if (p < bestPower) { bestPower = p; best = i; }
        }
        return best < 0 ? 0 : best;
    }

    void Answer(int index)
    {
        if (_answered) return;
        _answered = true;
        Debug.Log("[MercReplace] 玩家选择：" + (index < 0 ? "不要了" : "换下第 " + (index + 1) + " 位"));
        if (_root != null) _root.SetActive(false);
        var cb = _onPick;
        _onPick = null;
        cb?.Invoke(index);
    }

    void OpenRoot()
    {
        if (_root == null) return;
        _root.SetActive(true);
        transform.SetAsLastSibling();
        GameFonts.ApplyToHierarchy(transform);
        var c = GetComponent<Canvas>();
        if (c != null) UICanvasSetup.RefreshPopup(c, SortOrder);
    }
}
