using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 进关抽奖面板（2026-09-30 主人改版，替代原 SlotOfferUI 居中面板）。
///
/// <b>放哪</b>：战斗 HUD 底部的 <c>BackpackPanel</c> 里，不再单独弹居中遮罩面板。
/// <b>怎么出来</b>：整套展开/收起是<b>一张两态真值表</b>（2026-12-13 主人拍板「以预制体为准」），
/// 展开态 = 预制体现值（一个数都不改），收起态 = 预制体现值 + 三个负增量（PanelDeltaCollapsed 等）。
/// 每个节点的两个值都由主人在团结里量过给死，代码只做线性插值，<b>不做任何推算</b>。
/// <remarks>
/// ⚠ 上一版是「从预制体读藏身位 + 按屏幕坐标反算展示位」，主人改完预制体后读到的已是<b>展开态的值</b>，
/// 算出来的展示位反而比当前位置更靠下，抽奖按钮永远冒不出来 —— 这就是主人报的那个 bug。
/// 现在两个值都写死在这里，与预制体当前摆的是哪一态无关。
/// </remarks>
///
/// <b>节拍</b>：
/// · 抽奖阶段自动展开到 750，露出 4 个抽奖按钮（普通/佣兵/装备/技能）+「继续」；
/// · 点「继续」→ 收回 600，隐藏抽奖按钮与「继续」，开战；
/// · 战斗中「背包」按钮保留，玩家点它可以再展开看装备（此时没有抽奖按钮）。
///
/// <b>职责边界</b>：本类只管这一块的展开/收起与按钮交互；
/// 抽奖业务与流程编排仍在 <c>BattleManager.CoStageEntryDraft</c>（与旧 SlotOfferUI 的回调契约一致）。
///
/// <b>预制体</b>：主人已摆好节点骨架、icon 图、name/金额 的位置与字体。
/// 代码只做三件事：给节点补 Button 让它能点、改 name/金额 的 text、控 600↔750 的高度。
/// 项目约定「UI 运行时补节点，别改预制体」—— 不往 .prefab 里落任何东西。
/// </summary>
public partial class BattleEntryDraftPanel : MonoBehaviour
{
    public static BattleEntryDraftPanel Instance { get; private set; }

    // ============================================================
    // 【2026-12-13 主人拍板「以预制体为准」】两态不再写死绝对值，改成「预制体现值 + 收起增量」。
    // 展开态增量恒 0 → 运行时与预制体逐像素一致（面板高 / zhuangshi / DraftRoot 一个数都不改）；
    // 收起态由下面三个负增量从预制体推出来，主人以后在预制体里怎么摆，两态都跟着走。
    // 基准在 Build 里抓一次（CaptureBase），此后不许再覆盖。
    // ⚠ 面板整体还有一层「按宽度等比缩放、以底边中心为轴」的适配：
    //   BattleViewportFit.FitBattleBottomPanel 用 localScale 做整体缩放（pivot 已是 (0.5,0)），
    //   所以这里的 sizeDelta / 本地坐标都写在面板自有空间里，不用管屏幕宽。
    // ============================================================
    /// <summary>收起态面板比预制体矮多少（预制体 700 → 收起 550）。</summary>
    const float PanelDeltaCollapsed = -150f;
    /// <summary>收起态内容组（zhuangshi）比预制体低多少（预制体本地 423 → 收起 290）。</summary>
    const float ContentDeltaCollapsed = -133f;
    /// <summary>收起态抽奖容器比预制体沉多少（预制体本地 -99 → 收起 -192，整组落到面板下方）。</summary>
    const float DraftDeltaCollapsed = -93f;

    /// <summary>
    /// 【2026-12-16 主人拍板「引导把抽奖按钮和左右两个装饰去掉 把下面的空隙收掉」】抽奖总开关关闭
    /// （面板不再有抽奖入口）时，把面板底部原本给抽奖按钮 / 左右装饰留的空带整条收掉：
    /// 收起态面板 605.1 里，装备栏（zhuangbei 底图）底边在本地 78.5，以下整段都是空的 →
    /// 面板再矮 70、内容跟着下移 70（与面板顶边的相对位置不变），底部只留 ~8.5 边距。
    /// 改回 RUN_DRAFT_ENABLED=true 时本值为 0，两态数值与预制体逐像素一致（下线≠删除）。
    /// </summary>
    const float NoDraftBottomCut = 70f;

    /// <summary>【2026-12-16】无抽奖入口时的底部收带量（Build 定一次；0 = 不收，原两态数值）。</summary>
    float _noDraftBottomCut;

    // ── 预制体基准（Build 时抓一次，展开态原样用，绝不覆盖）──────────────────
    /// <summary>面板在预制体里的高（当前 700）。展开态就写这个数。</summary>
    float _basePanelH;
    /// <summary>内容组 zhuangshi 在预制体里的 pivot 本地 Y（离面板底边，当前 423）。</summary>
    float _baseContentY;
    /// <summary>抽奖容器 DraftRoot 在预制体里的 pivot 本地 Y（离面板底边，当前 -99）。</summary>
    float _baseDraftY;
    /// <summary>基准是否已抓过 —— 只抓一次，后续 Apply 一律不许改写它。</summary>
    bool _baseCaptured;

    /// <summary>
    /// 抽奖容器的锚点 Y 语义说明（数值本身已不参与计算，只留作读 log 时的换算参考）：
    /// DraftRoot 在预制体里锚点/pivot 均为 <c>(0.5, 0.5)</c>，父级 BackpackPanel 是 <c>(0.5, 0)</c>，
    /// 所以 Inspector 里的「Pos Y」与「离面板底边多少」的关系恒为
    /// <c>本地Y = 0.5 × 面板高 + PosY</c>。
    /// <para>⚠ 2026-10-05 踩过坑：把 PosY 直接当本地坐标用，按钮被按到面板外面。
    /// 现在代码只用本地 Y（<see cref="_baseDraftY"/> + 增量），且 <c>SetPivotLocalY</c>
    /// 会按当时的真实锚点反算，竖屏适配把锚点从 0.5 改成 0 也不会错。</para>
    /// </summary>
    const float DraftAnchorY = 0.5f;
    // 【2026-12-13 主人拍板「以预制体为准」】原 -467（收起）/ -261（展开）两个绝对 Pos Y 已删除：
    // 现在展开态直接把 DraftRoot 留在预制体原位（_baseDraftY），收起态从它推 -93。
    // 主人想挪抽奖按钮位置，直接在预制体里拖 DraftRoot / BtnEquip，运行时不再覆盖。

    /// <summary>
    /// 场景 map 的两态参数：
    /// 默认（面板收起）在 <b>220</b>；面板展开后在 <b>320</b>。
    /// 缩放两态恒为 <b>1.4</b>（2026-10-27 主人拍板「改成放大到1.4倍」：
    /// map 不再按 1.13→1 两态缩放，收起/展开都按 1.4 倍显示，只动位置不动缩放）。
    ///
    /// <remarks>
    /// <b>220 / 255 是「中心 Y」这一把尺子</b>（父级本地坐标，原点在父级中心），也就是
    /// Inspector 里的 <b>Pos Y</b>（点锚点）与 <c>anchoredPosition.y</c>（拉伸锚点）——
    /// 两种锚点下 <c>anchoredPosition.y</c> 的含义<b>完全一致</b>：
    /// <para>· 点锚点（预制体里就是这样：<c>anchor (0.5,0.5) / pivot (0.5,0.5) / Pos Y 361</c>）：
    ///   Pos Y = pivot 相对「父级中心」的偏移；</para>
    /// <para>· 竖向拉伸锚点（<c>UiLayoutStretch.ApplyBattleMapWidth</c> 第 286-290 行运行时把它改成
    ///   <c>(0,0)~(1,1)</c> 加上下 inset）：<c>anchoredPosition.y = (offsetMin.y + offsetMax.y) / 2</c>，
    ///   同样是中心相对父级中心的偏移。</para>
    /// 所以两态就按这一个数写，<b>不换算、不补偿</b>。
    ///
    /// ⚠⚠ <b>为什么不能再「抓当前值当收起态基准 + 抬 100」</b>（2026-10-05 主人报「怎么一开始就上去了」的根因）：
    /// 适配是在 <c>BattleUI.Start</c> 里跑的，那一刻 <c>BackpackPanel</c> 还是<b>预制体的展开态 750</b>
    /// （主人手调过，见 <c>Build()</c> 注释），于是适配算出来的 map 落点是「贴着 750 的面板顶」——
    /// <b>它本身就是展开态的值</b>。旧代码把这个值当成收起态基准，k=0 原样写回 → 一开局 map 就顶在上面，
    /// 再展开还多抬 100，就更离谱。
    /// 现在两态都写<b>主人给的绝对值</b>，与「适配当时面板是 600 还是 750」彻底无关。
    ///
    /// ⚠ 上一次踩的坑（别再犯）：把 250 当成「离父级底边多少」去换算成 <c>0.5×父高 + 250 ≈ 890</c>，
    /// 那把尺子完全不同，会把 map 顶飞。这里的数<b>就是</b> Pos Y / 中心 Y，直接写。
    /// </remarks>
    /// </summary>
    const float MapCollapsedPosY = 220f;
    const float MapExpandedPosY = 255f;
    // 【2026-11-11 主人拍板】缩放不再写死绝对值：以预制体 map 的原始 localScale 为基准 × 倍率。
    // 预制体里 map 本来就是 1.4（与旧写死值一致），所以两态倍率都取 1；
    // 主人以后在预制体里调大调小，运行时两态会跟着一起变（位置 Y 仍按主人给的绝对值写）。
    const float MapScaleMulCollapsed = 1f;
    const float MapScaleMulExpanded = 1f;

    const float AnimSec = 0.25f;

    // BackpackPanel 下的节点名（2026-09-30 主人授权：节点名统一英文，方便 grep 与脚本批量处理）
    const string NodePanel = "BackpackPanel";
    /// <summary>背包内容容器（头像/技能/装备都在它下面），展开时整体上移。</summary>
    const string NodeContent = "zhuangshi";
    /// <summary>网格背包。与 zhuangshi 平级（同挂 BackpackPanel），必须跟着一起上移。</summary>
    const string NodeGrid = "GridContainer";
    /// <summary>场景。不在 BackpackPanel 下，是它的兄弟节点。</summary>
    const string NodeMap = "map";
    const string NodeDraftRoot = "DraftRoot";
    const string NodeContinue = "BtnContinue";
    const string NodeBackpack = "BtnBackpack";
    /// <summary>按钮下的价格 Text 节点。</summary>
    const string NodeCost = "Cost";

    // ── 5 秒无操作软引导（2026-10-18 主人拍板）────────────────────────────
    // 正式战斗中：面板弹出后玩家 5 秒没任何动作 → 手指指抽奖按钮；
    // 【2026-10-18 二次拍板】抽完后又间隔 5 秒无操作 → 再指引点「继续」（每次抽奖都重走 5 秒）。
    // 引导局（IsTutorialRun）不走这套，新手引导还是原来的脚本化硬引导。
    const float IdleGuideSec = 5f;
    Coroutine _idleGuideCo;
    bool _hasDrawnThisPanel;    // 本次抽奖环节玩家有没有抽过（决定手指指抽奖按钮还是指「继续」）
    bool _idleGuideShown;       // 引导手指当前是否已亮出

    // ── 【2026-10-31 主人拍板】战斗内实时抽「币够了没抽」引导 ──────────────────
    // 关卡战斗中（LiveMode 常显按钮）开打后连续 5 秒「可抽但一场没抽过」→ 用主人给的
    // 「像素风空白对话框指针」指随机抽奖按钮；5 秒自动消失、点抽奖立刻消失、一场只一次。
    // 与旧面板的 5 秒软引导（CoIdleGuide）互不干扰：那条只认 _draftActive（裂隙/引导局）。
    const float LiveDrawHintDelaySec = 5f;
    /// <summary>本场战斗玩家点过抽奖按钮（点过就不再提示，与进关那条 drawHintShown 同口径）。</summary>
    bool _liveDrawnThisStage;
    /// <summary>本场这条引导是否已经弹过（一场一次）。</summary>
    bool _liveDrawHintShown;
    /// <summary>「可抽但没抽」的连续计时（unscaled，战斗暂停也照走）。</summary>
    float _liveDrawHintTimer;

    // 按钮底色与文字颜色一律不动：icon 的图、name/金额 的字体和颜色都是主人在预制体里调好的，
    // 代码只负责改 text 和 interactable（置灰由 Button 的 disabledColor 作用在 icon 上）。

    /// <summary>
    /// 一个抽奖按钮：占位节点（主人摆好的 RectTransform）+ 运行时补的 Button。
    /// 名字与金额的两个 Text 是<b>主人在预制体里调好位置和字体的</b>，这里只改它们的 text，
    /// 绝不重建、绝不改字体颜色 —— 否则会把美术调好的东西冲掉。
    /// </summary>
    class DraftSlot
    {
        public RectTransform Root;
        public Button Btn;
        /// <summary>预制体里 btn/name 上的 Text：显示「普通 / 佣兵 / 装备 / 技能」。</summary>
        public Text NameText;
        /// <summary>预制体里 btn/name/金额 上的 Text：显示价格数字。</summary>
        public Text CostText;
        /// <summary>null = 普通（随机抽奖）；有值 = 该类型的定向抽奖。</summary>
        public DraftCategory? Cat;
        /// <summary>按钮左侧的货币图标（运行时建在 Cost 左外侧，见 BuildCoinIcon）。</summary>
        public Image CoinIcon;
        /// <summary>【2026-12-16】引导局常驻灰时名称文字随按钮一起变灰，缓存主人调好的原色，恢复时原样还回（不永久覆盖美术）。</summary>
        public Color? NameColorDefault;
        /// <summary>【2026-10-13 #7】币不够时价格数字变红，缓存主人调好的原色，够了再恢复（不永久覆盖美术）。</summary>
        public Color? CostColorDefault;
        /// <summary>【2026-10-18 主人拍板】「免费」两字要居中：缓存预制体原对齐，非免费时恢复，不永久覆盖美术。</summary>
        public TextAnchor? CostAlignDefault;
        /// <summary>【2026-10-13 #7】价格下方的「还差 N」红字（仅币不够时显示）。</summary>
        public Text ShortfallText;
        /// <summary>【2026-10-29 实时抽 CD】按钮 CD 遮罩（Filled Vertical，从上往下消退）——主人拍板「转圈或从上到下的过渡」取后者。</summary>
        public Image CdMask;
        /// <summary>【2026-10-29 实时抽 CD】遮罩中央的剩余秒数。</summary>
        public Text CdText;
    }

    /// <summary>币种图标缓存：别每次 Refresh 都 Resources.Load。</summary>
    static readonly Dictionary<ResourceWallet.ResourceType, Sprite> _currencyIcons =
        new Dictionary<ResourceWallet.ResourceType, Sprite>();

    /// <summary>
    /// 抽奖按钮上显示哪种币的图标 —— <b>单一出口</b>。
    /// 主人原话：「在抽奖的按钮左侧加个货币的图标 金币就加金币的 佣兵就加佣兵的，
    /// 目前只有佣兵是佣兵币 其他的都是金币 等其他三个抽奖按钮开放了再说」。
    /// 哪天其余按钮要换币，只改这一个函数，别在调用处各写一遍。
    /// <para>【2026-10-10 主人拍板】抽奖统一花金币：随机 / 装备 / 技能 / **佣兵定向**都显示<b>金币</b>图标，
    /// 因为真扣的就是局内金币 <c>BattleManager.currentGold</c>（不再有佣兵币 / 抽奖币）。
    /// 与 <c>SlotMachineSystem.FocusCurrency</c> 必须同值 —— 显示与扣费不许是两套。</para>
    /// </summary>
    static ResourceWallet.ResourceType CurrencyOf(DraftCategory? cat)
    {
        // 【2026-10-10 主人拍板】抽奖统一花金币（佣兵定向也不再花佣兵币）——
        // 与 `SlotMachineSystem.FocusCurrency` 必须同值，否则玩家看着金币图标、扣的却是别的币。
        return ResourceWallet.ResourceType.Gold;
    }

    /// <summary>币种 → 图标资源路径（单一出口，别处不许再抄一遍路径）。</summary>
    static string CurrencyIconPath(ResourceWallet.ResourceType t)
    {
        switch (t)
        {
            case ResourceWallet.ResourceType.MercGold: return "UI/Icons/Common/icon_yongbinggold";
            // 主人 2026-10-17 放入的抽奖货币新图（Resources/Art/ 下，路径与 Art 源不同）
            case ResourceWallet.ResourceType.Gold: return "UI/Art/Icons/Common/icon_draft_coin";
            default: return null;
        }
    }

    /// <summary>
    /// 取币种图标。缺图 → LogError + 返回 null（铁律 14：兜底 fail closed，
    /// 绝不静默拿别的图顶上，免得玩家看着金币图标其实扣的是佣兵币）。
    /// </summary>
    static Sprite GetCurrencyIcon(ResourceWallet.ResourceType t)
    {
        Sprite s;
        if (_currencyIcons.TryGetValue(t, out s)) return s;

        string path = CurrencyIconPath(t);
        if (string.IsNullOrEmpty(path))
        {
            Debug.LogError("[BattleEntryDraftPanel] 币种没配图标路径: " + t);
            _currencyIcons[t] = null;
            return null;
        }
        s = Resources.Load<Sprite>(path);
        if (s == null)
            Debug.LogError("[BattleEntryDraftPanel] 缺货币图标 Resources/" + path + ".png（把 Art 下同名图复制进 Resources）");
        _currencyIcons[t] = s;
        return s;
    }

    /// <summary>
    /// 在价格文本的<b>左外侧</b>建一个货币图标 —— 主人原话「在抽奖的按钮左侧加个货币的图标」。
    /// 做成 Cost 的子节点：Cost 的位置/字体是主人在预制体里调好的，这里一个字都不改，
    /// 图标挂上去跟着它走，也不会盖到 icon / name。
    /// </summary>
    void BuildCoinIcon(DraftSlot slot, Transform costNode)
    {
        var costRt = costNode as RectTransform;
        if (costRt == null) return;

        var go = new GameObject("CoinIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(costNode, false);

        var rt = go.GetComponent<RectTransform>();
        // 锚在 Cost 的左中，pivot 取右中 → 整个图标落在 Cost 左边外面。
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        float size = Mathf.Max(24f, costRt.rect.height * 0.9f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = new Vector2(-6f, 0f);

        var img = go.GetComponent<Image>();
        img.raycastTarget = false;                 // 别挡按钮点击
        img.preserveAspect = true;                 // 背景/底图绝不拉伸
        img.sprite = GetCurrencyIcon(CurrencyOf(slot.Cat));
        // 显隐的统一出口在 Refresh（免费抽要隐）；这里只按「有没有图」先定一次初始态。
        go.SetActive(img.sprite != null);
        slot.CoinIcon = img;
    }

    readonly List<DraftSlot> _slots = new List<DraftSlot>();
    /// <summary>跟着内容一起上移的节点（zhuangshi 之外的同伴，如网格背包 GridContainer）。</summary>
    readonly List<ContentFollower> _followers = new List<ContentFollower>();

    /// <summary>内容同伴：记下它没被动过时的 y，展开时按同一位移量一起走。</summary>
    class ContentFollower
    {
        public RectTransform Rt;
        public float BaseY;
    }

    RectTransform _panel;
    Transform _draftRoot;
    /// <summary>
    /// 【2026-11-14】清场保留抽奖按钮期间临时挂在 DraftRoot 上的嵌套 Canvas
    /// （overrideSorting 抬到战斗结果界面之上，见 <c>SetDraftAboveResultScreen</c>）。
    /// null = 未抬层，按钮跟父级 965 走。
    /// </summary>
    Canvas _draftKeepCanvas;
    /// <summary>抽奖容器的 RectTransform —— 展示/收起时单独挪它。</summary>
    RectTransform _draftRt;
    /// <summary>背包内容容器 zhuangshi，展开时整体上移（真源）。</summary>
    RectTransform _contentRt;
    /// <summary>场景（BackpackPanel 的兄弟层），展开时按面板本地坐标上移并把缩放放大。</summary>
    RectTransform _mapRt;
    bool _mapBaseLogged;
    Coroutine _animCo;
    /// <summary>
    /// 【2026-10-06 主人拍板】入场归位协程：把适配摆在展开位（实测 361 / scale 1.0）的 map
    /// 平滑滑回收起位（250 / scale 1.13），避免「一进战斗 map 啪地跳一下」。
    /// 它在跑的时候 <c>LateUpdate</c> 让路，绝不与两态钳制同时写 map。
    /// </summary>
    Coroutine _settleCo;
    /// <summary>0 = 收起，1 = 展开。整套两态只有这一个状态出口。</summary>
    float _animK;
    Button _continueBtn;
    Button _backpackBtn;
    /// <summary>【2026-10-13 #9】连抽计数（每次开面板清零，每点一次抽奖 +1）。</summary>
    int _comboCount;
    /// <summary>【2026-10-13 #9】「已连抽 ×N」提示（≥2 显示），挂在抽奖容器上方。</summary>
    Text _comboText;
    Coroutine _comboFlashCo;
    // 【2026-10-21 主人拍板「抽奖数都在顶部」】原 _poolChipText（按钮上方抽奖币计数）已随
    // BuildPoolChip 整段拆除，余额只走顶栏 DraftDisplay 抽奖币条（BattleUI.UpdateDraftCoin）。

    // ===== 抽完后「等玩家点继续」的两件套（2026-10-06 主人拍板）=====

    /// <summary>
    /// 抽完之后「本拍不能再抽」的锁 —— 只影响按钮可用性（置灰），不动显隐、不动美术。
    /// 引导局抽完要锁（一次一抽）；正式关连抽是玩法，<b>不锁</b>。
    /// </summary>
    bool _drawLocked;

    /// <summary>上一次 <see cref="Refresh"/> 的参数：锁抽时要按同一组参数重刷按钮，不能另算一套。</summary>
    int _lastRandomPrice;
    int _lastFocusPrice;
    int _lastFreeLeft;
    long _lastCoins;
    List<DraftCategory> _lastCats;

    /// <summary>
    /// 【2026-10-06 二次拍板】「继续」倒计时总时长（秒）。
    /// 起表点<b>只有 <see cref="Begin"/> 一处</b> —— 面板一露头就开始走，
    /// 抽奖全程连续递减；<b>抽完不重置</b>（主人：「不是说过抽奖的时候就开始计时吗」）。
    /// 【2026-10-18 主人拍板】30 → 60：自动开始前的倒计时放宽到 1 分钟，
    /// 给玩家足够的看构筑 / 考虑时间，到点才自动开打。
    /// </summary>
    public const float ContinueCountdownSec = 60f;

    /// <summary>
    /// 倒计时数字字号。【2026-10-13 #7】120 → 56：不再压屏幕正中，把视觉焦点还给抽奖区。
    /// 要大小只改这一个数。
    /// </summary>
    const int CountdownFontSize = 56;

    /// <summary>倒计时剩余秒数。&gt;0 表示在跑；0 表示没在跑。</summary>
    float _countdownLeft;
    /// <summary>
    /// 冻结开关：抽奖结算（老虎机 / 三选一 / 装备替换弹窗）期间为 true。
    /// <b>只冻结、不清零</b> —— 结算完接着走剩下的秒数，绝不给它偷偷补满。
    /// </summary>
    bool _countdownPaused;
    Text _countdownText;

    Action<DraftCategory?> _onPick;
    Action _onFight;
    bool _expanded;
    bool _built;
    /// <summary>抽奖阶段（此时抽奖按钮可用）；开战后为 false。</summary>
    bool _draftActive;
    /// <summary>
    /// 【2026-10-29 主人拍板·实时抽改版】LiveMode（常显实时抽）：
    /// 正式关/金币本战斗内抽奖的新形态 —— DraftRoot 用展开态布局**常驻**（无展开动画），
    /// 四按钮直连 <c>BattleManager.TryLiveDraw</c>（点抽即抽、不冻结、立即生效，CD 5 秒防连点）。
    /// 裂隙/引导局保持旧面板流程（Begin/Finish 那条），LiveMode 恒 false，两条路互斥。
    /// </summary>
    bool _liveMode;
    /// <summary>【2026-10-29 实时抽 CD】CD 是否在进行中（真源 = BattleManager.LiveDrawCdRemaining，
    /// 本地这份只做沿检测触发 Refresh，避免每帧整表重刷）。CD 中所有抽奖按钮强制置灰。</summary>
    bool _cdActive;
    /// <summary>
    /// 上一帧的 <c>BattleManager.UnitsCanAct</c> —— 开打自动收起背包做<b>边缘检测</b>要用，
    /// 只有 false→true 那一跳才触发，绝不每帧强制收起（2026-10-09 主人拍板）。
    /// </summary>
    bool _prevUnitsCanAct;

    /// <summary>「普通」（随机）按钮的 RectTransform —— 引导关要圈住它做高亮。</summary>
    public RectTransform NormalButtonRect =>
        _slots.Count > 0 && _slots[0].Root != null ? _slots[0].Root : null;

    /// <summary>
    /// 「继续」按钮的 RectTransform —— 抽完奖励后引导要圈住它（2026-10-06 主人拍板：
    /// 抽完不许自动继续，必须玩家点「继续」）。
    /// </summary>
    public RectTransform ContinueButtonRect =>
        _continueBtn != null ? _continueBtn.transform as RectTransform : null;

    /// <summary>
    /// 抽奖面板是否处于<b>展开</b>态 —— 遮罩 <c>zhezhao</c> 该不该压暗底部 HUD 的<b>唯一判据</b>。
    /// <c>BattleUI.TickBattleMask()</c> 每帧来问这一个值；本类自己一行都不碰 zhezhao，
    /// 不许再出现第二个地方改它的显隐（2026-10-05 主人拍板）。
    /// <para>收回动画跑完前（<c>_animK</c> 还没归 0）也算「开着」，
    /// 否则遮罩会在面板还在往下收的时候提前压回来，末帧闪一下。</para>
    /// <para>【2026-10-29 实时抽改版】LiveMode（常显实时抽）虽恒为展开态，但它是<b>常驻 HUD</b>
    /// 不是模态面板 —— 排除在判据外，否则旧面板路径（裂隙/引导）与实时抽守卫会把它误判成「面板开着」。</para>
    /// </summary>
    public static bool IsLotteryOpen =>
        Instance != null && !Instance._liveMode && (Instance._expanded || Instance._animK > 0.001f);

    /// <summary>
    /// 【2026-11-15 修「战前 buff 挡住开始战斗」】进关阶段＝「开始战斗」按钮还亮着、玩家没点。
    /// 真源就是 BeginLive 传入、DoContinue 点一次即清空的 _onFight，不新增状态、不另开出口；
    /// 限 _liveMode 是只覆盖「开始战斗」这条（裂隙/引导局旧面板的「继续」判据恒 false，行为不变）。
    /// </summary>
    public static bool IsAwaitingStartFight =>
        Instance != null && Instance._liveMode && Instance._onFight != null;
}
