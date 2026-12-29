using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 通用「获得奖励」弹窗（2026-09-23 新增，2026-09-25 重写排版）。
///
/// 用法：
///   RewardPopupUI.Show(iconSprite, "钻石 ×100");                       // 单个
///   RewardPopupUI.Show(new List<RewardPopupUI.Entry> { ... });         // 多个（面板自动变高）
///   RewardPopupUI.Show(new List<RewardPopupUI.Entry> {
///       RewardPopupUI.Entry.Fragment(MercRosterDefs.MercRarity.Rare, "H001", "碎片 ×10") });  // 碎片走主人碎片预制体
///
/// 结构：预制体 Resources/Prefabs/UI/RewardPopup（主人手摆，自带画布），
///       面板底图九宫格**只上下拉伸**（宽度永远是预制体的 720）；
///       ≤4 个奖励整体保持原样，>4 个分成多行并把框体上下拉伸。
///       找不到预制体时用纯色块兜底，兜底层级与预制体一致，排版代码两条路通用。
/// 字体：Open 时 GameFonts.ApplyToHierarchy 统一刷（中文 fusion-pixel / 数字 PixelFont）。
/// 层级：画布 sortingOrder 用 <see cref="GameConfig.UiSort.RewardPopup"/>(905)——高于 TownPopup(900)，
///       免得与每日登录界面同为 900 时排序不定被盖住；低于 BattlePopup(920) 与 Toast(11000)。
///
/// 铁律：**以主人预制体里的效果为准** —— 尺寸/位置/美术图一律从「首次打开时捕获的预制体原始几何」
/// （见 <see cref="Geo"/> / <see cref="BaseGeo"/>）出发重算，不允许用代码常量覆盖主人调好的值。
/// </summary>
public partial class RewardPopupUI : MonoBehaviour
{
    public static RewardPopupUI Instance { get; private set; }

    /// <summary>
    /// 【2026-11-23】画面此刻是否在屏上。其它弹窗（恭喜升级 LevelUpPopup / 每日登录 DailyLoginUI）
    /// 据此让位，避免几层模态弹窗同时叠在屏幕上。Instance 是常驻 DDOL 单例，
    /// 未打开时 gameObject 是关的（BuildFromPrefab / BuildFallback 末尾 SetActive(false)）。
    /// </summary>
    public static bool IsShowing => Instance != null && Instance.gameObject.activeSelf;

    const string PrefabPath = "Prefabs/UI/RewardPopup";

    /// <summary>一条奖励 = 图标 + 文案（文案自带数量，如「钻石 ×100」）。</summary>
    public struct Entry
    {
        public Sprite icon;
        public string label;
        /// <summary>true = 佣兵碎片：用主人碎片预制体（MercFragmentCardUI）渲染，不走 icon。</summary>
        public bool isFragment;
        public MercRosterDefs.MercRarity fragRarity;
        public string fragHireId;
        /// <summary>2026-11-11 主人报「装备图标框换金的」：名字稀有度色（邮件装备附件传奇=金字+黑描边）；null=不动，老调用零变化。</summary>
        public Color? nameColor;
        /// <summary>【2026-11-11 主人拍板「以后装备必走稀有度框体 统一下」】装备条目框体换装备框三档图（唯一出口 EquipRarityFrame）；null=框不动。</summary>
        public Sprite frameSprite;
        /// <summary>【2026-12-24 十连专属】品质档：0 普通 / 1 稀有 / 2 史诗 / 3 传说；-1 = 非十连（或普通流程，不启用史诗演出）。</summary>
        public int drawTier;
        /// <summary>【2026-12-24 十连专属】特殊演出描边/光效颜色；null 时按 drawTier 从 RarityPalette 取。</summary>
        public Color? fxColor;

        public Entry(Sprite icon, string label)
        {
            this.icon = icon;
            this.label = label;
            isFragment = false;
            fragRarity = MercRosterDefs.MercRarity.Common;
            fragHireId = null;
            nameColor = null;
            frameSprite = null;
            drawTier = -1;
            fxColor = null;
        }

        /// <summary>碎片条目：rarity 决定底框，hireId（或 assetId）决定头像。</summary>
        public static Entry Fragment(MercRosterDefs.MercRarity rarity, string hireId, string label)
        {
            var e = new Entry(null, label);
            e.isFragment = true;
            e.fragRarity = rarity;
            e.fragHireId = hireId;
            return e;
        }
    }

    /// <summary>
    /// 以主人预制体几何为准（2026-09-25 主人原话：「弹窗的字和碎片还有按钮没有自适应位置和大小，
    /// 那个确定按钮也没有按我的预制体来」）。
    /// 关掉 = 回到改动前的老排版（格子挂回 Grid、面板缩成 540），只用于 A/B 对比。
    /// </summary>
    public static bool RespectPrefabGeometry = true;

    /// <summary>整屏点击关闭：给预制体已有的全屏 Mask 节点挂 Button（不新建节点）。关掉则只能点确定按钮。</summary>
    public static bool EnableTapAnywhereToClose = true;

    /// <summary>
    /// B12 冲击力开关（2026-09-25 主人要求：领取弹窗出现的时候要有冲击力）。
    /// 一键关掉：在任意地方写 <c>RewardPopupUI.EnableImpactAnim = false;</c> 即完全回到改动前的行为——
    /// 面板 localScale 恒 1、alpha 恒 1，不再跑任何协程（动画本身也只动 scale / alpha）。
    /// </summary>
    public static bool EnableImpactAnim = true;

    /// <summary>
    /// 【2026-12-24 主人拍板】多个奖励逐个出现：间隔 0.5s 一个，第一个在中间，
    /// 每新增一个，已出现的格子平滑让位、整体重新居中排布（2 个偏左右、3 个左中右、以此类推）。
    /// 关掉即回到一次性全部出现（与改动前完全一致）。
    /// </summary>
    public static bool EnableSequentialReveal = true;
    /// 【2026-12-27 主人要求「奖励弹出的间隔减少30%」→ 追加「都改成0.3秒吧」】0.5s → 0.30s。
    const float REVEAL_INTERVAL = 0.30f;  // 每个奖励间隔（秒，真实时间，不受 timeScale 影响）
    const float REVEAL_MOVE_TIME = 0.25f; // 已有格子让位 / 新格子弹入的过渡时长
    const float REVEAL_POP_FROM = 0.55f;  // 新格子弹入起始缩放
    Coroutine _revealCo;


    /// <summary>整体缩放系数（2026-09-26 缩小 30% → 0.7；2026-10-24 放大到 0.85；
    /// 2026-12-25 主人「获得奖励界面有点小，整体再放大一些」→ 1.15；
    /// 【2026-12-27 主人报「这个弹窗有点大 整体缩小一点」】收回到预制体原生 1.0，
    /// 保留瘦屏 FitScale 适配；十连排版里的 screenLimitW 会自动按本系数收窄面板宽度保证不超屏）。
    /// 关掉开关即回到预制体原始大小。</summary>
    public const float OverallScale = 1.0f;
    /// <summary>一键回退开关：置 false 完全还原预制体尺寸。</summary>
    public static bool EnableOverallScale = true;

    /// <summary>
    /// 【2026-10-23 主人报「弹窗太小，是不是没适配」】瘦屏适配：
    /// 逻辑高超过设计高 1280 时（更瘦屏，逻辑高 = 720÷宽高比，铁律 19 上限 1600），
    /// 面板整体系数按「逻辑高 ÷ 1280」等比放大，封顶 1600/1280 = 1.25。
    /// 720×1280 设计屏 k=1，预制体效果只乘 OverallScale（瘦屏额外等比放大）；
    /// 1240×2772 这类超瘦屏 k=1.25，面板 350→437 逻辑宽，高度占比恢复设计值。
    /// 口径与 DailyLoginUI.Fit.IsThinnerScreen 同源（ResolveUiMatch &lt; 0.5 = 瘦屏按宽匹配）。
    /// </summary>
    const float FitMaxK = 1600f / GameConfig.DESIGN_HEIGHT;

    static float FitScale()
    {
        float match = DesignAspectLetterbox.ResolveUiMatch();
        float logicalH = match < 0.5f
            ? GameConfig.DESIGN_WIDTH / Mathf.Max(1e-3f, Screen.width / (float)Screen.height)
            : GameConfig.DESIGN_HEIGHT;
        if (logicalH <= GameConfig.DESIGN_HEIGHT + 1f) return 1f;
        return Mathf.Min(logicalH / GameConfig.DESIGN_HEIGHT, FitMaxK);
    }

    // B12 入场动画参数（只动 scale 与 alpha，**不改面板尺寸 / 位置 / 九宫格**，主人铁律）
    const float IMPACT_TIME = 0.24f;    // 总时长（秒）
    const float IMPACT_FROM = 0.72f;    // 起始缩放（小 → 弹出来）
    const float IMPACT_OVER = 1.06f;    // 过冲峰值（轻微超出，制造冲击感）


    GameObject _panel;
    RectTransform _grid;
    RectTransform _cellTemplate;
    Button _confirmBtn;
    RectTransform _titleRt;
    RectTransform _decorRt;
    RectTransform _confirmRt;
    Button _maskBtn;
    // 本次生成的格子（挂在 Panel 下；Panel 还挂着 Title/ConfirmBtn/Grid，所以只能按名单删，不能清空子节点）
    readonly List<GameObject> _cells = new List<GameObject>();

    BaseGeo _base;
    bool _baseCaptured;

    // B12: 入场动画协程句柄（同一时刻只允许一个动画在跑）；面板上的 CanvasGroup（没有就运行时补）
    Coroutine _impactCo;
    CanvasGroup _panelGroup;
    // B12: 面板在预制体里的原始 localScale（首次动画前记一次）——动画以它为基准，绝不写死 1
    Vector3 _panelBaseScale = Vector3.one;
    bool _panelScaleCaptured;

    // ============================================================
    // 对外入口
    // ============================================================

    public static void Show(Sprite icon, string label)
        => Show(new List<Entry> { new Entry(icon, label) });

    public static void Show(List<Entry> items)
    {
        if (items == null || items.Count == 0) return;
        Ensure().Open(items, null, null);
    }

    /// <summary>
    /// 【2026-12-28 主人拍板】单条纯资源领奖（如「金币 ×100」）不再弹「获得奖励」窗，
    /// 只弹一条 toast（与 ResourceWallet「获得 金币 +100」同款）；多条资源或含装备 / 称号 / 道具
    /// 这类非纯资源奖励时仍弹「获得奖励」窗。置 false 即回退 11-12「一律弹窗」旧口径。
    /// </summary>
    public static bool EnableSingleResourceToastOnly = true;

    /// <summary>
    /// 【2026-11-12 主人拍板】领奖统一出口：任务 / 成就 / 里程领奖展示（2026-12-28 加单条纯资源只弹 toast 判断）。
    /// 图标沿用邮件领取 / 每日登录同款 Common 图标（缺图由 CommonIconSprites 报错）。
    /// extras 放称号、装备名这类没有资源图标的奖励，每条一格；清单为空时不弹窗。
    /// </summary>
    public static void ShowClaimRewards(long gold, long mats, long talent, long diamond, string[] extras = null, System.Action onClosed = null, Sprite extrasIcon = null)
    {
        var items = new List<Entry>();
        if (gold > 0) items.Add(new Entry(CommonIconSprites.Load("icon_gold"), "金币 ×" + gold));
        if (diamond > 0) items.Add(new Entry(CommonIconSprites.Load("icon_diamond_blue"), "钻石 ×" + diamond));
        if (mats > 0) items.Add(new Entry(CommonIconSprites.Load("icon_decompose_mat"), "分解材料 ×" + mats));
        if (talent > 0) items.Add(new Entry(CommonIconSprites.Load("icon_talent_stone"), "天赋石 ×" + talent));
        bool hasExtra = false;
        if (extras != null)
        {
            for (int i = 0; i < extras.Length; i++)
                if (!string.IsNullOrEmpty(extras[i]))
                {
                    hasExtra = true;
                    items.Add(new Entry(extrasIcon, extras[i]));
                }
        }
        if (EnableSingleResourceToastOnly && !hasExtra && items.Count == 1)
        {
            string toast = null;
            if (gold > 0) toast = $"获得 {ResourceWallet.DisplayName(ResourceWallet.ResourceType.Gold)} +{gold}";
            else if (diamond > 0) toast = $"获得 {ResourceWallet.DisplayName(ResourceWallet.ResourceType.Diamond)} +{diamond}";
            else if (mats > 0) toast = $"获得 {ResourceWallet.DisplayName(ResourceWallet.ResourceType.DecomposeMat)} +{mats}";
            else if (talent > 0) toast = $"获得 {ResourceWallet.DisplayName(ResourceWallet.ResourceType.TalentPoint)} +{talent}";
            if (!string.IsNullOrEmpty(toast)) UIManager.Instance?.ShowToast(toast, true);
            onClosed?.Invoke();   // 不弹窗时关窗回调照常触发（如主线领奖后放行升级窗）
            return;
        }
        Show(items, onClosed);
    }

    /// <summary>装备类领奖条目：名字上稀有度色 + 框体走 EquipRarityFrame 唯一出口（2026-11-11 主人拍板）。</summary>
    public static void ShowClaimEquip(string label, Sprite icon, Rarity rarity)
    {
        var e = new Entry(icon, label);
        e.nameColor = RarityPalette.Get(rarity);
        e.frameSprite = EquipRarityFrame.SpriteOf(rarity);
        Show(new List<Entry> { e });
    }

    /// <summary>
    /// 【2026-11-12 主人拍板】商店购买成功也走「获得奖励」窗：单件商品 = 图标 + 名称×数量。
    /// 装备类商品由调用方传 nameColor / frameSprite（框体唯一出口 EquipRarityFrame）。
    /// </summary>
    public static void ShowClaimGoods(Sprite icon, string label, Color? nameColor = null, Sprite frameSprite = null)
    {
        var e = new Entry(icon, label);
        e.nameColor = nameColor;
        e.frameSprite = frameSprite;
        Show(new List<Entry> { e });
    }

    /// <summary>
    /// 【2026-11-02 主人拍板「弹完获得窗再弹出生点已保存」】带**关窗回调**的版本：
    /// 玩家点「确定」/ 点任意处关掉本窗后触发一次（幂等，只触发一次）。
    /// 用于「宝箱获得 → 出生点已保存 → 继续下一层」这种必须按顺序弹的链。
    /// </summary>
    public static void Show(List<Entry> items, Action onClosed)
    {
        if (items == null || items.Count == 0)
        {
            onClosed?.Invoke();   // 没有奖励可展示也不能把后续弹窗链卡死
            return;
        }
        Ensure().Open(items, null, onClosed);
    }

    /// <summary>
    /// 【2026-12-24 主人拍板】十连抽专用结果入口（史莱姆十连走这里）：一排固定槽位逐个揭示 + 史诗长演出 + 稀有度色旋转描边。
    /// 与 <see cref="Show(List{Entry}, Action)"/> 共用同一弹窗、同一关闭回调；关 <see cref="EnableTenDrawReveal"/> 即退回普通逐个出现。
    /// </summary>
    public static void ShowTenDraw(List<Entry> items, Action onClosed)
    {
        if (items == null || items.Count == 0)
        {
            onClosed?.Invoke();   // 与 Show(items, onClosed) 同口径：空清单也不能卡死上游流程
            return;
        }
        _pendingTenDrawMode = true;
        Ensure().Open(items, null, onClosed);
    }

    /// <summary>
    /// 【2026-10-31 主人拍板「结算双倍可以加」】带广告加倍按钮的版本：
    /// onAdDouble 非空时在「确定」上方补一颗「看广告 · 金币×2」按钮（运行时克隆确定钮，不改预制体）。
    /// 其它调用方走上面那个重载 → 界面与现在完全一致（零行为变化）。
    /// </summary>
    public static void Show(List<Entry> items, Action<Action<bool>> onAdDouble)
    {
        if (items == null || items.Count == 0) return;
        Ensure().Open(items, onAdDouble, null);
    }

    static RewardPopupUI Ensure()
    {
        if (Instance != null) return Instance;

        // 完整弹窗预制体优先（自带画布）
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab != null && prefab.GetComponent<Canvas>() != null)
        {
            var go = UnityEngine.Object.Instantiate(prefab);
            go.name = "RewardPopup";
            DontDestroyOnLoad(go);
            var ui = go.GetComponent<RewardPopupUI>();
            if (ui == null) ui = go.AddComponent<RewardPopupUI>();
            ui.BuildFromPrefab();
            return ui;
        }

        // 兜底：纯代码生成（预制体没生成过时也能用）
        var fb = new GameObject("RewardPopup", typeof(RectTransform));
        DontDestroyOnLoad(fb);
        var ui2 = fb.AddComponent<RewardPopupUI>();
        ui2.BuildFallback();
        return ui2;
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
    }

    // ============================================================
    // 构建
    // ============================================================

    void BuildFromPrefab()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) { BuildFallback(); return; }
        // 运行时补 GraphicRaycaster / 相机 / 缩放器（预制体里没有也不许加，铁律：不碰 .prefab）
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.RewardPopup);

        var panelT = FindChild(transform, "Panel");
        _panel = panelT != null ? panelT.gameObject : null;
        // 2026-10-22 主人拍板：一律用主人的预制体，不许再出现「临时界面」。
        // 格子本来就挂在 Panel 下（见 Layout 里 B3 的说明），Grid 只是历史结构、预制体里可以没有，
        // 所以不再把 Grid 当必需节点——之前缺 Grid 就整块回退纯色兜底，表现为预制体上面又压一个深蓝临时弹窗。
        var gridT = panelT != null ? FindChild(panelT, "Grid") : null;
        _grid = gridT as RectTransform;
        var tplT = FindChild(transform, "CellTemplate");
        _cellTemplate = tplT as RectTransform;
        var btnT = panelT != null ? FindChild(panelT, "ConfirmBtn") : null;

        if (_panel == null || _cellTemplate == null || btnT == null)
        {
            Debug.LogError("[RewardPopup] 预制体缺 Panel/CellTemplate/ConfirmBtn，回退纯色兜底");
            BuildFallback();
            return;
        }

        SetupConfirmButton(btnT);     // B4-1：修预制体自带的确定按钮
        SetupTapAnywhereToClose();    // B4-2：点屏幕任意地方关闭（用预制体已有的 Mask 节点）
        SetupFxLayering();            // 【2026-11-11 主人选 B】特效挂 canvas sorting，确定性显示（见方法注释）

        _cellTemplate.gameObject.SetActive(false);
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 【2026-11-11 主人选 B「特效挂 canvas sorting，任何场景稳定显示」】
    /// 根因：ItemSparkleYellow / effect 是 layer 0 的 3D 世界空间粒子（ParticleSystemRenderer，不走画布），
    /// 预制体原生 sortingOrder=0、useUnscaledTime=0，导致：
    ///   ① 画在弹窗画布(905)之下 → 被全屏 Mask(66%黑)/Panel 压暗，粒子飘出面板边缘才看得见 → 观感时有时无；
    ///   ② 结算/剧情链把 timeScale 压 0 时弹的窗（BattleManager.Settlement），粒子动画冻在静帧。
    /// 修法（只改运行时组件参数，绝不碰 .prefab）：
        ///   ① Renderer.sortingOrder = RewardPopup-1 → 与画布同走 ScreenSpaceCamera 的 sorting，且画在面板下方：
        ///      特效不再盖住标题/奖励格/文字/按钮；代价是被半透明 Panel 压暗，主要在面板边缘/透明区可见；
    ///   ② main.useUnscaledTime = true → timeScale=0 时也正常闪烁（正常时间下速度不变，零观感差异）。
    /// 注意：order 在「画布之下/之上」只有两档，没有中间档（画布内部元素排序不与粒子逐个比较）；
    ///       当前默认画布之下(-1)；若想特效清晰浮在界面上盖住内容，再改回 +1（RewardPopup+1），但会遮挡文字/按钮。
    /// </summary>
    void SetupFxLayering()
    {
        int fxOrder = GameConfig.UiSort.RewardPopup - 1;
        var renderers = GetComponentsInChildren<ParticleSystemRenderer>(true);
        if (renderers == null || renderers.Length == 0)
            Debug.LogError("[RewardPopup] 找不到特效粒子 Renderer（ItemSparkleYellow/effect），特效 sorting 挂接失效");
        foreach (var r in renderers)
        {
            if (r == null) continue;
            r.sortingOrder = fxOrder;
        }
        var systems = GetComponentsInChildren<ParticleSystem>(true);
        foreach (var ps in systems)
        {
            if (ps == null) continue;
            var main = ps.main;
            main.useUnscaledTime = true;
        }
    }

    /// <summary>
    /// B4-1：确定按钮。预制体里**已经带了 Button**（m_Interactable=1、m_TargetGraphic 已设），
    /// 所以只取不建（取不到才补），绝不 AddComponent 一个新的把主人的配置顶掉。
    /// 之前「点不了」的三个成因一并处理：①transition 显式设 None，避免颜色/精灵过渡把交互态改坏；
    /// ②onClick RemoveAllListeners 后再挂 Hide，避免重复 Show 挂上多份监听；
    /// ③子节点 Text (Legacy) 的 raycastTarget 关掉，避免文字层抢射线。
    /// </summary>
    void SetupConfirmButton(Transform btnT)
    {
        if (btnT == null) return;
        _confirmRt = btnT as RectTransform;
        _confirmBtn = btnT.GetComponent<Button>();
        if (_confirmBtn == null) _confirmBtn = btnT.gameObject.AddComponent<Button>();

        _confirmBtn.transition = Selectable.Transition.None;
        _confirmBtn.interactable = true;
        _confirmBtn.onClick.RemoveAllListeners();
        _confirmBtn.onClick.AddListener(Hide);

        // 按钮本体必须能吃到射线：GraphicRaycaster 只认 raycastTarget=1 的 Graphic
        var own = btnT.GetComponent<Graphic>();
        if (own != null) own.raycastTarget = true;
        if (_confirmBtn.targetGraphic != null) _confirmBtn.targetGraphic.raycastTarget = true;

        // 子节点（Text (Legacy) 等）只做展示，关掉射线
        SetRaycastOff(btnT, false);

        // 2026-11-08 主人拍板：确定字往上 3。本方法只在 BuildFromPrefab/BuildFallback 调一次，
        // 在预制体原值基础上 +3f 一次性生效，不会累积；不动按钮本体几何、不改 prefab。
        // 找不到文字节点直接 LogError，不静默跳过（fail closed）。
        var txtT = FindChild(btnT, "Text (Legacy)") as RectTransform;
        if (txtT != null) txtT.anchoredPosition += new Vector2(0f, 3f);
        else Debug.LogError("[RewardPopup] 确定按钮缺 Text (Legacy) 子节点，字没法上移 3");
    }

    /// <summary>
    /// B4-2：点屏幕任意地方关闭。用预制体已有的全屏 <c>Mask</c> 节点（不新建节点），
    /// 它的 Image raycastTarget=1 会吃掉空白处点击 —— 正是我们要的。
    /// 层级复核：Mask 是 root 的第一个子节点，Panel 在它之后（后画的在上），
    /// 所以 Mask 在最底层，**不会挡住 Panel 上的确定按钮**，只有点到面板外才触发关闭。
    /// </summary>
    void SetupTapAnywhereToClose()
    {
        if (!EnableTapAnywhereToClose) return;
        var maskT = FindChild(transform, "Mask");
        if (maskT == null) return;

        var img = maskT.GetComponent<Image>();
        if (img != null) img.raycastTarget = true;

        _maskBtn = maskT.GetComponent<Button>();
        if (_maskBtn == null) _maskBtn = maskT.gameObject.AddComponent<Button>();
        _maskBtn.transition = Selectable.Transition.None;
        _maskBtn.interactable = true;
        _maskBtn.onClick.RemoveAllListeners();
        _maskBtn.onClick.AddListener(Hide);
    }

    /// <summary>兜底：无预制体时用色块搭一个能用的（层级与预制体一致，排版逻辑与预制体版完全相同）。</summary>
    void BuildFallback()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.RewardPopup);

        var rt = (RectTransform)transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

        // 遮罩：全屏，同时兼作「点任意地方关闭」的按钮节点（与预制体同款）
        var mask = CreateImg(transform, "Mask", new Color(0f, 0f, 0f, 0.55f));
        Stretch(mask.rectTransform);

        _panel = CreateImg(transform, "Panel", new Color(0.10f, 0.10f, 0.18f, 1f)).gameObject;
        var prt = _panel.GetComponent<RectTransform>();
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        prt.anchoredPosition = Vector2.zero;
        prt.sizeDelta = new Vector2(FB_PANEL_W, FB_PANEL_H);

        // Grid：与预制体同款（贴 Panel 顶边、零高）；格子不再挂它下面，仅保留结构一致
        var gridGo = new GameObject("Grid", typeof(RectTransform));
        gridGo.transform.SetParent(_panel.transform, false);
        _grid = (RectTransform)gridGo.transform;
        _grid.anchorMin = _grid.anchorMax = new Vector2(0.5f, 1f);
        _grid.pivot = new Vector2(0.5f, 1f);
        _grid.anchoredPosition = Vector2.zero;
        _grid.sizeDelta = new Vector2(500f, 0f);

        var title = CreateTxt(_panel.transform, "Title", "获得奖励", 40, TextAnchor.MiddleCenter);
        var trt = title.rectTransform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
        trt.pivot = new Vector2(0.5f, 0.5f);
        trt.anchoredPosition = new Vector2(0f, FB_TITLE_Y);
        trt.sizeDelta = new Vector2(FB_TITLE_W, FB_TITLE_H);

        // 模板格子（色块版，几何与主人预制体一致）
        var tpl = CreateImg(transform, "CellTemplate", new Color(0.16f, 0.14f, 0.10f, 1f));
        tpl.raycastTarget = false;
        _cellTemplate = tpl.rectTransform;
        _cellTemplate.anchorMin = _cellTemplate.anchorMax = new Vector2(0.5f, 0.5f);
        _cellTemplate.pivot = new Vector2(0.5f, 0.5f);
        _cellTemplate.anchoredPosition = new Vector2(0f, FB_CELL_Y);
        _cellTemplate.sizeDelta = new Vector2(FB_CELL_W, FB_CELL_H);

        var icon = CreateImg(tpl.transform, "Icon", new Color(1f, 1f, 1f, 0.12f));
        icon.raycastTarget = false;
        var irt = icon.rectTransform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.pivot = new Vector2(0.5f, 0.5f);
        irt.anchoredPosition = new Vector2(FB_ICON_X, FB_ICON_Y);
        irt.sizeDelta = new Vector2(FB_ICON, FB_ICON);

        var lbl = CreateTxt(tpl.transform, "Label", "", 20, TextAnchor.MiddleCenter);
        lbl.color = new Color(0.95f, 0.93f, 0.88f, 1f);
        var lrt = lbl.rectTransform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0f);
        lrt.pivot = new Vector2(0.5f, 0f);
        lrt.anchoredPosition = new Vector2(0f, FB_LABEL_Y);
        lrt.sizeDelta = new Vector2(FB_LABEL_W, FB_LABEL_H);
        tpl.gameObject.SetActive(false);

        var btn = CreateImg(_panel.transform, "ConfirmBtn", new Color(0.72f, 0.50f, 0.14f, 1f));
        var brt = btn.rectTransform;
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
        brt.pivot = new Vector2(0.5f, 0.5f);
        brt.anchoredPosition = new Vector2(0f, FB_BTN_Y);
        brt.sizeDelta = new Vector2(FB_BTN_W, FB_BTN_H);
        var btxt = CreateTxt(btn.transform, "Text (Legacy)", "确 定", 55, TextAnchor.MiddleCenter);
        Stretch(btxt.rectTransform);
        btxt.color = new Color(0.16f, 0.06f, 0.04f, 1f);

        SetupConfirmButton(btn.transform);
        SetupTapAnywhereToClose();

        gameObject.SetActive(false);
    }

    // ============================================================
    // 打开 / 排版
    // ============================================================

    void Open(List<Entry> items, Action<Action<bool>> onAdDouble, Action onClosed)
    {
        if (_panel == null) BuildFallback();
        if (_panel == null)
        {
            // 弹窗彻底建不出来（预制体缺失 + 兜底失败）：**不能把调用方的后续流程卡死** ——
            // 「获得 → 出生点已保存 → 继续下一层」这种链全靠关窗回调往下走。
            Debug.LogError("[RewardPopup] 面板建不出来，跳过本次获得弹窗（后续流程继续）");
            onClosed?.Invoke();
            return;
        }
        _onClosed = onClosed;
        gameObject.SetActive(true);
        _tenDrawMode = _pendingTenDrawMode;
        _pendingTenDrawMode = false;
        // DDOL 弹窗每次 Show 重新绑一次相机（切场景后旧相机会失效）
        var cv = GetComponent<Canvas>();
        if (cv != null) UICanvasSetup.RefreshPopup(cv, GameConfig.UiSort.RewardPopup);
        _adButtonWanted = onAdDouble != null && RespectPrefabGeometry;   // 先定好，Layout 按它让位
        Layout(items);                              // 尺寸先自己定好，再交给字体/动画
        SetupAdDoubleButton(onAdDouble);            // 结算双倍位（null = 隐藏，界面与原来一致）
        transform.SetAsLastSibling();
        GameFonts.ApplyToHierarchy(transform);
        // B12: 入场冲击力放在最后——此时面板尺寸/位置已由 Layout 定好，动画只叠 scale 与 alpha
        PlayImpact();
    }


    public void Hide()
    {
        if (!gameObject.activeSelf) return;         // 幂等：同帧被确定按钮 / 整屏点击多处调用只生效一次
        ResetImpact();          // B12: 关掉前把动画状态清干净，避免下次打开带着旧进度
        if (_revealCo != null) { StopCoroutine(_revealCo); _revealCo = null; }
        ClearTenDraw();
        _onAdDouble = null;     // 【2026-10-31】关窗即解绑，防下次打开残留上一次的加倍回调
        _adPending = false;
        gameObject.SetActive(false);
        // 【2026-11-02】关窗回调放最后、并先置空：回调里通常要接着弹下一个窗，
        // 若在 SetActive 之前触发，玩家会看到两个窗叠着；置空则保证只触发一次。
        var onClosed = _onClosed;
        _onClosed = null;
        onClosed?.Invoke();
        // 【2026-12-27】奖励弹窗彻底关掉后，把弹窗期间攥住的 toast（如升级天赋提示）放出来
        GlobalToastUI.FlushAfterRewardPopup();
    }

    /// <summary>
    /// B12: 面板入场「弹一下」——localScale 由 0.72 冲到 1.06（轻微过冲）再回到 1，
    /// 同时 CanvasGroup.alpha 0 → 1，总时长 IMPACT_TIME 秒。
    /// CanvasGroup 优先用面板上已有的，没有才运行时 AddComponent（运行时加组件不算改预制体）。
    /// 重复 Show 时先 StopCoroutine，保证同一时刻只有一个动画协程在跑。
    /// 只动 localScale 与 alpha，绝不碰 Panel 的 sizeDelta / anchoredPosition（主人铁律）。
    /// </summary>
    void PlayImpact()
    {
        if (_panel == null) return;
        if (!EnableImpactAnim) { ResetImpact(); return; }
        if (_impactCo != null) StopCoroutine(_impactCo);
        _impactCo = StartCoroutine(CoImpact());
    }

    /// <summary>B12: 把面板还原成「无动画」状态（关开关 / 关闭弹窗时用）。</summary>
    void ResetImpact()
    {
        if (_impactCo != null) { StopCoroutine(_impactCo); _impactCo = null; }
        ApplyPanelScale();   // 统一走一处：关掉整体缩放开关也能正确还原
        if (_panelGroup != null) _panelGroup.alpha = 1f;
    }

    /// <summary>面板的目标缩放 = 预制体原始缩放 × 整体系数 × 瘦屏适配系数（未捕获原始值时用 Vector3.one 代替）。
    /// 只此一处产出缩放，避免与 B12 动画互相覆盖。</summary>
    Vector3 PanelTargetScale()
        => (_panelScaleCaptured ? _panelBaseScale : Vector3.one)
         * (EnableOverallScale ? OverallScale : 1f)
         * FitScale();

    /// <summary>把目标缩放写到 Panel 上（Panel 为空直接什么都不做）。只动 localScale，不碰任何尺寸 / 位置。</summary>
    void ApplyPanelScale()
    {
        if (_panel == null) return;
        _panel.transform.localScale = PanelTargetScale();
    }

    System.Collections.IEnumerator CoImpact()
    {
        if (_panelGroup == null)
        {
            _panelGroup = _panel.GetComponent<CanvasGroup>();
            if (_panelGroup == null) _panelGroup = _panel.AddComponent<CanvasGroup>();
        }
        var tr = _panel.transform;
        if (!_panelScaleCaptured)
        {
            _panelBaseScale = tr.localScale;   // 记下预制体缩放，动画从它出发、也回到它
            _panelScaleCaptured = true;
        }
        // 整体系数在这里一次性并入基准：动画前后都回到同一个「目标缩放」，不会把 0.7 打回 1
        var target = PanelTargetScale();
        float t = 0f;
        while (t < IMPACT_TIME)
        {
            t += Time.unscaledDeltaTime;      // 不吃游戏暂停 / 时间缩放，UI 动画永远跑完
            float p = Mathf.Clamp01(t / IMPACT_TIME);
            // 两段线性：前 70% 冲到过冲峰值，后 30% 回落到 1（比缓动曲线更好调、好回退）
            float s = p < 0.7f
                ? Mathf.Lerp(IMPACT_FROM, IMPACT_OVER, p / 0.7f)
                : Mathf.Lerp(IMPACT_OVER, 1f, (p - 0.7f) / 0.3f);
            tr.localScale = new Vector3(target.x * s, target.y * s, target.z);
            _panelGroup.alpha = Mathf.Clamp01(p * 1.6f);   // 透明度比缩放更快到位，避免"半透明软弹出"
            yield return null;
        }
        ApplyPanelScale();
        _panelGroup.alpha = 1f;
        _impactCo = null;
    }




    // ============================================================
    // 小工具（与 DailyLoginUI 同款）
    // ============================================================

    static Transform FindChild(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c != null && c.name == name) return c;
        }
        return null;
    }

    /// <summary>关掉子树里的射线（includeSelf=false 时保留根节点自己的 Graphic）。</summary>
    static void SetRaycastOff(Transform root, bool includeSelf)
    {
        if (root == null) return;
        var gs = root.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < gs.Length; i++)
        {
            var g = gs[i];
            if (g == null) continue;
            if (!includeSelf && g.transform == root) continue;
            g.raycastTarget = false;
        }
    }

    static Image CreateImg(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        return img;
    }

    static Text CreateTxt(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }
}
