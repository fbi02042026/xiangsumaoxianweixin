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
public class RewardPopupUI : MonoBehaviour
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

    // ---- 排版常量：只用来算「相对预制体原始值的增量」，绝不覆盖预制体几何 ----
    // 2026-09-25 主人定版：≤4 个一行、整体保持原样；>4 个每行 4 个，框体上下拉伸。
    const int PER_ROW_MAX = 4;      // 一行最多 4 个
    const float ROW_GAP = 12f;      // 行间距下限；真实行距由 Label 向下溢出量 + 下一行图标顶算出（见 Layout）
    const float COL_GAP = 12f;      // 列间距下限
    // 【2026-12-16 主人报「1080×1920 获得弹窗两个图标下面的字重叠了」】
    // 根因：主人预制体 CellTemplate 宽 109、原列距 121，而 Label 宽 130 → 相邻两格 Label 框已互叠 9px，
    // 名字稍长（尤其带「稀有·」前缀的装备名）/ 带描边时字就贴/叠在一起。
    // 修法：列距按「Label 宽 + 左右空隙」撑开（面板 500 放不下时按面板可用宽封顶，并把该行 Label 折行宽同步收窄，
    // 长名折两行而不是溢出压到邻格）；2/3 个图标整行天然放得下，一字不用折。
    const float LABEL_COL_PADDING = 16f;
    /// <summary>上下两行之间的额外呼吸量：上一行字（含折第二行）与下一行图标顶之间至少留这么多。</summary>
    const float ROW_CLEARANCE = 12f;
    /// <summary>长名按 Label 宽折成两行时，文字块在竖直居中下比单行多向下溢出的量（22 号字半行约 18）。</summary>
    const float WRAPPED_LINE_EXTRA = 18f;

    /// <summary>
    /// 【2026-11-10 主人拍板「把弹窗升高30 特效不动」】Panel（底图 + 标题飘带 + 装饰 + 确定 + 奖励格）
    /// 整体上抬 30 逻辑像素；特效 ItemSparkleYellow / effect 挂在 root 下、与 Panel 平级，不跟着动。
    /// 只在 Layout 里从预制体 base 重算一次，不改 prefab、不累积。
    /// </summary>
    const float PanelRaiseY = 30f;

    /// <summary>
    /// 2026-10-15 主人拍板：获得弹窗内的「物品图标和字」放大 30%；仅作用于碎片卡整体缩放。
    /// 【2026-12-27 主人报「图标太大了」】缩回预制体原始尺寸 1.0（1.3 时 100×100 碎片卡超过 109×108 格、压住统一图标框）。
    /// </summary>
    const float CellContentScale = 1.0f;

    /// <summary>
    /// 【2026-10-24 主人拍板】图标/头像在放大 30% 的基础上再缩小 10%（1.3 × 0.9 = 1.17），
    /// 只动 Icon 本体 —— 文字、格子、面板一律不动。
    /// 【2026-12-27 主人报「图标太大了」】缩回预制体原始尺寸 1.0：84×84 图标配 100×100 统一图标框
    /// （109×108 格），1.17 时 98 超出框内沿会压边。
    /// </summary>
    const float IconScale = 1.0f;

    /// <summary>
    /// 兜底（无预制体）时用的几何值 —— 与主人预制体一一对应，保证兜底和预制体走同一套排版，
    /// 不出现「两套互相打架的常量」。
    /// </summary>
    const float FB_PANEL_W = 720f;
    const float FB_PANEL_H = 537f;
    const float FB_TITLE_W = 360f;
    const float FB_TITLE_H = 80f;
    const float FB_TITLE_Y = 123f;
    const float FB_BTN_W = 363f;
    const float FB_BTN_H = 123f;
    const float FB_BTN_Y = -225f;
    const float FB_CELL_W = 109f;
    const float FB_CELL_H = 108f;
    const float FB_CELL_Y = -55f;   // 主人 CellTemplate 的原始 y：面板中心下方 55
    const float FB_ICON = 84f;
    const float FB_ICON_X = 0.9f;
    const float FB_ICON_Y = 1.5f;
    const float FB_LABEL_W = 130f;
    const float FB_LABEL_H = 30f;
    const float FB_LABEL_Y = -22.6f;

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

    /// <summary>
    /// 【2026-12-24 主人拍板】十连抽结果专属演出（走 <see cref="ShowTenDraw"/> 入口才生效，普通 Show 不受影响）：
    /// 一排固定槽位、0.5s 一个依次出；好货（Tier≥2 史诗/传说）随机落位且不在第 1 个；
    /// 史诗走「漩涡出现→慢慢缩小（合计约 2s）→瞬间放大图标+光柱→砸地缩小颤动→常驻稀有度色旋转描边」，
    /// 演出期间后续奖励按同样 0.5s CD 继续出（不互相卡）。稀有只换道具框，普通不变。
    /// 置 false 即完全退回普通逐个出现。
    /// </summary>
    public static bool EnableTenDrawReveal = true;
    static bool _pendingTenDrawMode;
    bool _tenDrawMode;
    readonly List<GameObject> _tenSlots = new List<GameObject>();
    readonly List<Coroutine> _tenCos = new List<Coroutine>();

    /// 【2026-12-27 主人要求「十连抽的间隔也一起减少30%」→「都改成0.3秒吧」】0.5s → 0.30s
    const float TEN_CD = 0.30f;               // 十连出物间隔（秒）
    const float TEN_FIRST_DELAY = 0.2f;       // 面板入场站稳后再出第 1 个
    const float EPIC_SWIRL_GROW = 0.45f;      // 漩涡展开时长
    const float EPIC_SWIRL_SHRINK = 1.55f;    // 漩涡慢慢缩小时长（展开+缩小 = 2.0s）
    const float EPIC_SWIRL_SHRINK_TO = 0.24f; // 缩小到的比例
    const float EPIC_POP_SCALE = 2.35f;       // 2 秒时瞬间出现的放大倍数（相对缩放后槽内格子的倍数）
    const float EPIC_SLAM_DOWN = 0.07f;       // 瞬间砸地时长
    const float EPIC_SLAM_SHAKE = 0.40f;      // 砸地后颤动恢复时长
    const float EPIC_BEAM_TIME = 0.70f;       // 瞬间光柱淡出时长
    const int TEN_COLS = 5;                   // 十连每行 5 个（2 行 × 5 列方形格 + 序列帧流光框描边）
    const float TEN_CELL_SCALE = 1.0f;        // 格子保持主人原尺寸（主人拍板：1 个物品这么大，10 个把底框放大，不缩物品）
    const float TEN_PANEL_W = 712f;           // 十连目标面板底框宽度（原宽 500 → 10 个物品放大底框容纳 5 列原尺寸格；下次普通弹窗自动还原 500）
    const float TEN_COL_PITCH = 136f;         // 理想列距：格宽 109 + 27 间隙（Label 原宽 130 单行不折行、不压邻格）
    const float TEN_SIDE_MARGIN = 26f;        // 十连最外列距放大后底框内沿的安全边距
    const string FlameFrameSheetTex = "VFX/UITenDraw/FlameFrameSheet";  // 主人提供参考序列帧（火焰流光方框 10 帧图集，白 RGB 保留 alpha）
    const int SHEET_COLS = 5, SHEET_ROWS = 2, SHEET_FRAMES = 10;        // 序列帧图集排布：5 列 × 2 行共 10 帧
    const float SHEET_FPS = 14f;              // 流光框序列帧播放帧率
    const float SHEET_FRAME_MUL = 1.50f;      // 序列帧方框显示倍数：实测亮框中心半径=0.3476×显示宽，1.50 时约 56.8px 正好落在格框外沿(54.5)之外

    static readonly Dictionary<string, Sprite> _fxSpriteCache = new Dictionary<string, Sprite>();
    static readonly Dictionary<string, Texture2D> _fxTexCache = new Dictionary<string, Texture2D>();

    static Texture2D LoadFxTexture(string resPath)
    {
        if (_fxTexCache.TryGetValue(resPath, out var cached) && cached != null) return cached;
        var tex = Resources.Load<Texture2D>(resPath);
        if (tex == null)
        {
            Debug.LogError("[RewardPopup] 十连序列帧贴图缺失：Resources/" + resPath + "（不造图，关闭该光效）");
            return null;
        }
        tex.filterMode = FilterMode.Bilinear;
        _fxTexCache[resPath] = tex;
        return tex;
    }

    RawImage MakeFxRawImage(Transform parent, string name, string texPath, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        var raw = go.GetComponent<RawImage>();
        raw.raycastTarget = false;   // 纯特效：绝不挡确定按钮 / 遮罩点击
        raw.texture = LoadFxTexture(texPath);
        if (raw.texture == null) { raw.enabled = false; return raw; }
        raw.color = color;
        return raw;
    }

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

    /// <summary>一个 RectTransform 的原始几何快照：首次打开（或首次排版）时从预制体实例捕获。</summary>
    struct Geo
    {
        public bool Has;
        public Vector2 AnchorMin;
        public Vector2 AnchorMax;
        public Vector2 Pivot;
        public Vector2 AnchoredPos;
        public Vector2 SizeDelta;

        public static Geo Capture(RectTransform rt)
        {
            if (rt == null) return default;
            var g = new Geo { Has = true };
            g.AnchorMin = rt.anchorMin;
            g.AnchorMax = rt.anchorMax;
            g.Pivot = rt.pivot;
            g.AnchoredPos = rt.anchoredPosition;
            g.SizeDelta = rt.sizeDelta;
            return g;
        }

        /// <summary>原样还原（每次排版都先还原再算增量，杜绝偏移累积）。</summary>
        public void Apply(RectTransform rt)
        {
            if (!Has || rt == null) return;
            rt.anchorMin = AnchorMin;
            rt.anchorMax = AnchorMax;
            rt.pivot = Pivot;
            rt.anchoredPosition = AnchoredPos;
            rt.sizeDelta = SizeDelta;
        }
    }

    /// <summary>主人预制体里各节点的原始几何（Panel/Title/ConfirmBtn/Grid/CellTemplate/Icon/Label）。</summary>
    class BaseGeo
    {
        public Geo Panel;
        public Geo Title;
        public Geo Decor;
        public Geo Confirm;
        public Geo Grid;
        public Geo Cell;
        public Geo Icon;
        public Geo Label;
        public int LabelFont;   // 2026-10-15 主人拍板：CellTemplate/Label 的预制体原始字号，放大 30% 的基准
    }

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

    // ============================================================
    // 【2026-10-31 结算双倍】广告按钮（运行时克隆「确定」，不改预制体）
    // ============================================================

    RectTransform _adBtnRt;
    Button _adBtn;
    Text _adBtnText;
    Action<Action<bool>> _onAdDouble;
    /// <summary>【2026-11-02】关窗回调（弹完本窗要接着弹下一个窗时用；Hide 里只触发一次）。</summary>
    Action _onClosed;
    bool _adPending;
    /// <summary>本次是否要广告加倍按钮（Layout 先读它决定让位高度）。</summary>
    bool _adButtonWanted;
    /// <summary>广告按钮与「确定」的间距（像素）。</summary>
    const float AdButtonGap = 12f;

    /// <summary>按需显示/隐藏广告加倍按钮。onAdDouble 为空 → 按钮隐藏（其他调用方零影响）。</summary>
    void SetupAdDoubleButton(Action<Action<bool>> onAdDouble)
    {
        _onAdDouble = onAdDouble;
        _adPending = false;

        if (onAdDouble == null)
        {
            if (_adBtnRt != null) _adBtnRt.gameObject.SetActive(false);
            return;
        }

        if (_adBtnRt == null) BuildAdDoubleButton();
        if (_adBtnRt == null) return;   // 确定钮缺失（兜底面板异常）→ 不显示，绝不空引用

        _adBtnRt.gameObject.SetActive(true);
        _adBtnRt.SetAsLastSibling();
        RepositionAdDoubleButton();
        if (_adBtnText != null) _adBtnText.text = "看广告 · 金币×2";
        if (_adBtn != null)
        {
            _adBtn.interactable = true;
            _adBtn.onClick.RemoveAllListeners();
            _adBtn.onClick.AddListener(OnAdDoubleClicked);
        }
    }

    /// <summary>广告加倍按钮跟着「确定」走：每次 Show / 每次逐个出现重排几何后都调一次。</summary>
    void RepositionAdDoubleButton()
    {
        if (_adBtnRt == null || !_adBtnRt.gameObject.activeSelf || _confirmRt == null) return;
        float h = _confirmRt.rect.height > 0f ? _confirmRt.rect.height : 60f;
        _adBtnRt.anchoredPosition = _confirmRt.anchoredPosition + new Vector2(0f, h + AdButtonGap);
    }

    /// <summary>克隆预制体里的「确定」按钮，摆在它正上方一格（间距 = 按钮高 + 10）。</summary>
    void BuildAdDoubleButton()
    {
        if (_confirmRt == null) return;
        var parent = _confirmRt.parent;
        if (parent == null) return;

        var go = Instantiate(_confirmRt.gameObject, parent);
        go.name = "AdDoubleBtn";
        _adBtnRt = go.GetComponent<RectTransform>();
        // 落位：Layout 已把「确定」下移了 (按钮高+间距)，广告钮补回原位 → 正好在确定正上方一格
        float h = _confirmRt.rect.height > 0f ? _confirmRt.rect.height : 60f;
        _adBtnRt.anchoredPosition = _confirmRt.anchoredPosition + new Vector2(0f, h + AdButtonGap);

        _adBtn = go.GetComponent<Button>();
        if (_adBtn == null) _adBtn = go.AddComponent<Button>();
        _adBtn.transition = Selectable.Transition.None;
        var own = go.GetComponent<Graphic>();
        if (own != null) own.raycastTarget = true;
        SetRaycastOff(go.transform, false);

        _adBtnText = null;
        var texts = go.GetComponentsInChildren<Text>(true);
        if (texts != null && texts.Length > 0) _adBtnText = texts[0];
        if (_adBtnText != null)
        {
            _adBtnText.text = "看广告 · 金币×2";
            _adBtnText.raycastTarget = false;
        }
        else
        {
            // 不兜底：克隆源没有文字层说明预制体被改过，报出来让人看见
            Debug.LogError("[RewardPopup] 克隆的确定按钮没有 Text 子节点，广告加倍按钮无文字");
        }
    }

    void OnAdDoubleClicked()
    {
        if (_adPending || _onAdDouble == null) return;
        _adPending = true;
        if (_adBtn != null) _adBtn.interactable = false;
        if (_adBtnText != null) _adBtnText.text = "广告加载中…";

        var req = _onAdDouble;
        req(success =>
        {
            _adPending = false;
            if (success)
            {
                // 已发奖 → 按钮收起（同一笔奖励不给看第二次）
                if (_adBtnRt != null) _adBtnRt.gameObject.SetActive(false);
                return;
            }
            // 失败 / 放弃观看 → 恢复可点，让玩家重试
            if (_adBtnText != null) _adBtnText.text = "看广告 · 金币×2";
            if (_adBtn != null) _adBtn.interactable = true;
        });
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

    /// <summary>
    /// 首次打开时把主人预制体（或兜底层级）的原始几何记进 <see cref="_base"/>。
    /// 之后每次排版都从 base 重算，不硬编码坐标、不累积偏移。
    /// </summary>
    void EnsureBase()
    {
        if (_baseCaptured) return;
        var panelT = _panel != null ? _panel.transform : null;

        // T2：顺手把 Panel 的预制体原始 localScale 也登记一份（**不乘系数**，原始值绝不能被 0.7 污染）。
        // 这样即使 EnableImpactAnim=false、CoImpact 的捕获块没跑过，整体缩放也有正确基准。
        if (!_panelScaleCaptured && panelT != null)
        {
            _panelBaseScale = panelT.localScale;
            _panelScaleCaptured = true;
        }

        // 【2026-12-16】主人预制体改版后标题图节点名是 Tile（旧名 Title 是文字节点）：
        // 多行拉高时标题必须跟着上半程上移，否则会被顶到第一行图标上；两套名字都认，不碰 prefab。
        var titleT = FindChild(panelT, "Title");
        if (titleT == null) titleT = FindChild(panelT, "Tile");
        _titleRt = titleT as RectTransform;
        // 底部装饰条：面板拉高时跟下半程下移，保持与底边/确定钮的相对位置（单行时 half=0 不动）
        _decorRt = panelT != null ? FindChild(panelT, "装饰") as RectTransform : null;
        _confirmRt = _confirmBtn != null
            ? _confirmBtn.transform as RectTransform
            : FindChild(panelT, "ConfirmBtn") as RectTransform;

        var b = new BaseGeo
        {
            Panel = Geo.Capture(_panel != null ? _panel.transform as RectTransform : null),
            Title = Geo.Capture(_titleRt),
            Decor = Geo.Capture(_decorRt),
            Confirm = Geo.Capture(_confirmRt),
            Grid = Geo.Capture(_grid),
            Cell = Geo.Capture(_cellTemplate),
            Icon = Geo.Capture(_cellTemplate != null ? FindChild(_cellTemplate, "Icon") as RectTransform : null),
            Label = Geo.Capture(_cellTemplate != null ? FindChild(_cellTemplate, "Label") as RectTransform : null),
            LabelFont = GetLabelFont(_cellTemplate),
        };
        _base = b;
        _baseCaptured = true;
    }

    /// <summary>2026-10-15 主人拍板：取 CellTemplate/Label 的预制体原始字号（放大基准；取不到返回 0 表示不放大）。</summary>
    static int GetLabelFont(RectTransform cellTemplate)
    {
        var t = cellTemplate != null ? FindChild(cellTemplate, "Label")?.GetComponent<Text>() : null;
        return t != null ? t.fontSize : 0;
    }

    /// <summary>清空旧格子 → 按数量生成 → 面板九宫格拉伸到合适高度（全部相对 base 重算）。</summary>
    void Layout(List<Entry> items)
    {
        if (_panel == null) BuildFallback();
        if (_panel == null || _cellTemplate == null) return;

        EnsureBase();
        ClearCells();

        int n = items != null ? items.Count : 0;
        if (n <= 0) { RestoreBase(); return; }

        if (!RespectPrefabGeometry) { LayoutLegacy(items); return; }

        // 【2026-12-24】十连专属：一排固定槽位逐个揭示 + 史诗长演出（好货随机位置且不在第 1 个）
        if (_tenDrawMode && EnableTenDrawReveal && n > 1)
        {
            LayoutTenDraw(items);
            return;
        }

        // 面板几何按**最终** n 一次定好（逐个出现过程中面板/标题/按钮全程稳定，只有格子逐个弹出并让位）
        var ctx = BuildLayoutContext(n);
        ApplyPanelGeometry(ctx);

        // 整体缩放在几何算完后施加；随后 PlayImpact 会在同一基准上叠加缩放动画
        ApplyPanelScale();

        // 【2026-12-24 主人拍板】多个奖励逐个出现：每 0.5s 一个，先居中，再来一个就把已有格平滑让位重新居中
        if (EnableSequentialReveal && n > 1)
        {
            _revealCo = StartCoroutine(CoSequentialReveal(items, ctx));
            return;
        }
        BuildAllCells(items, ctx);
    }

    /// <summary>排版几何上下文：全部从 _base 与最终奖励数 n 推出，立即/逐个两条路径共用同一套坐标公式。</summary>
    struct LayoutCtx
    {
        public int perRow;
        public float cellW, cellH, panelW, labelW, rowStep, half, baseY;
        public Vector2 cellAnchor, cellPivot, cellSize;
    }

    LayoutCtx BuildLayoutContext(int n, int perRowOverride = 0)
    {
        int perRow = perRowOverride > 0 ? Mathf.Min(perRowOverride, n) : Mathf.Min(PER_ROW_MAX, n);
        int rows = Mathf.Max(1, Mathf.CeilToInt((float)n / (float)perRow));

        // B2：格子尺寸一律取自 base（主人定版 109×108）；行距/列距按「Label 实际几何」算，保证字不压邻格/邻行
        float cellW = _base.Cell.Has ? _base.Cell.SizeDelta.x : FB_CELL_W;
        float cellH = _base.Cell.Has ? _base.Cell.SizeDelta.y : FB_CELL_H;
        float panelW = _base.Panel.Has ? _base.Panel.SizeDelta.x : FB_PANEL_W;
        float labelW = _base.Label.Has ? _base.Label.SizeDelta.x : FB_LABEL_W;
        float rowStep = cellH + ROW_GAP;
        if (rows > 1)
        {
            // 【2026-12-16】主人预制体 Label 挂在格子底边下方（y=-31.7）、Icon 比格心高 50.64；
            // 原 ROW_GAP=4 让行心距只有 112 → 上一行字（单行都占 87.5，长名折两行更低）必然压到下一行图标。
            // 行心距下限 = 半格高 + Label 向下溢出 + 折行余量 + 下一行图标顶 + 呼吸量。
            float labelOverhang = _base.Label.Has ? Mathf.Max(0f, -_base.Label.AnchoredPos.y) : 32f;
            float iconTop = _base.Icon.Has
                ? _base.Icon.AnchoredPos.y + _base.Icon.SizeDelta.y * IconScale * 0.5f
                : 50.64f;
            float neededStep = cellH * 0.5f + labelOverhang + WRAPPED_LINE_EXTRA + iconTop + ROW_CLEARANCE;
            rowStep = Mathf.Max(rowStep, neededStep);
        }
        // 【2026-10-31 结算双倍】多一颗广告按钮时，面板上下各让出 extra，
        // 于是「确定」下移 extra、广告钮正好落在原「确定」的位置，几何完全自洽。
        float btnH = _base.Confirm.Has ? _base.Confirm.SizeDelta.y : 0f;
        if (btnH <= 0f && _confirmRt != null) btnH = _confirmRt.rect.height;
        float adExtra = (_adButtonWanted && RespectPrefabGeometry) ? (btnH + AdButtonGap) : 0f;
        float grow = (rows - 1) * rowStep + adExtra * 2f;   // >4 个才 >0：框体上下拉伸的总量
        return new LayoutCtx
        {
            perRow = perRow,
            cellW = cellW, cellH = cellH, panelW = panelW, labelW = labelW,
            rowStep = rowStep, half = grow * 0.5f,
            baseY = _base.Cell.Has ? _base.Cell.AnchoredPos.y : FB_CELL_Y,   // 主人原值 -55
            cellAnchor = _base.Cell.Has ? _base.Cell.AnchorMin : new Vector2(0.5f, 0.5f),
            cellPivot = _base.Cell.Has ? _base.Cell.Pivot : new Vector2(0.5f, 0.5f),
            cellSize = _base.Cell.Has ? _base.Cell.SizeDelta : new Vector2(FB_CELL_W, FB_CELL_H),
        };
    }

    /// <summary>
    /// 【2026-12-27 主人报「把下面的边框左右两边伸到屏幕外 看起来像无左右边框的感觉」】
    /// 面板左右各溢出屏幕边缘的出血量（逻辑像素）：Panel 宽度按「逻辑屏宽 + 两侧出血 ÷ 面板缩放」反算，
    /// 左右竖边框整体移到屏幕外，画面上只留上下边框。
    /// </summary>
    const float PanelSideBleed = 48f;

    /// <summary>画布逻辑屏宽（与 CanvasScaler 同口径）：瘦屏按宽匹配（恒 720）；宽屏按高匹配（1280×宽高比）。</summary>
    static float LogicalScreenWidth()
    {
        float match = DesignAspectLetterbox.ResolveUiMatch();
        float sw = Screen.width, sh = Mathf.Max(1, Screen.height);
        if (match < 0.5f) return GameConfig.DESIGN_WIDTH;
        return GameConfig.DESIGN_HEIGHT * sw / sh;
    }

    /// <summary>
    /// 面板在 local 单位下的目标宽度：不小于内容宽 minWidth，且左右边缘必须超出逻辑屏幕两侧 PanelSideBleed。
    /// 九宫格底框（Sliced）只拉横向中段、四角边框不变形；子节点居中锚点，位置不受加宽影响。
    /// </summary>
    float BleedPanelWidth(float minWidth)
    {
        float scaleX = Mathf.Max(0.05f, PanelTargetScale().x);
        var root = transform as RectTransform;
        float rootW = root != null ? root.rect.width : 0f;
        float screenW = Mathf.Max(rootW, LogicalScreenWidth());
        float need = (screenW + PanelSideBleed * 2f) / scaleX;
        return Mathf.Max(minWidth, need);
    }

    void ApplyPanelGeometry(LayoutCtx c)
    {
        // 面板：只改高度（九宫格 m_Type=1，中间被拉伸、边框不变形）；宽度 = 内容宽与全屏出血宽取大（见 BleedPanelWidth）
        var prt = _panel.transform as RectTransform;
        if (prt != null && _base.Panel.Has)
        {
            prt.sizeDelta = new Vector2(BleedPanelWidth(_base.Panel.SizeDelta.x), _base.Panel.SizeDelta.y + c.half * 2f);
            // 【2026-11-10 主人拍板「弹窗升高30 特效不动」】只抬 Panel：标题飘带/装饰/确定/奖励格都是它的子节点，
            // 一起上移；root 下平级的 ItemSparkleYellow / effect 两个特效节点不在子树里 → 原地不动。
            // 从 base 重算（每次 Show 都重来），不写死坐标、不累积、不碰 prefab。
            prt.anchoredPosition = _base.Panel.AnchoredPos + new Vector2(0f, PanelRaiseY);
        }

        // Title 上移半程、底部装饰与 ConfirmBtn 下移半程：先 Apply 回 base，再叠半程增量 —— 从 base 重算，不累积
        if (_titleRt != null)
        {
            _base.Title.Apply(_titleRt);
            _titleRt.anchoredPosition = _base.Title.AnchoredPos + new Vector2(0f, c.half);
        }
        if (_decorRt != null)
        {
            _base.Decor.Apply(_decorRt);
            _decorRt.anchoredPosition = _base.Decor.AnchoredPos - new Vector2(0f, c.half);
        }
        if (_confirmRt != null)
        {
            _base.Confirm.Apply(_confirmRt);
            _confirmRt.anchoredPosition = _base.Confirm.AnchoredPos - new Vector2(0f, c.half);
        }
        RepositionAdDoubleButton();
    }

    /// <summary>第 i 个格子在「当前可见 visibleCount 个」时的目标坐标：每一行按该行此刻可见数居中对称。</summary>
    static Vector2 CellTargetPos(int i, int visibleCount, LayoutCtx c)
    {
        int row = i / c.perRow;
        int col = i - row * c.perRow;
        int rowStart = row * c.perRow;
        int inRow = Mathf.Clamp(visibleCount - rowStart, 0, c.perRow);
        float rowPitch = RowPitch(inRow, c.panelW, c.cellW, c.labelW);
        float x = (col - (inRow - 1) * 0.5f) * (rowPitch > 0f ? rowPitch : (c.cellW + COL_GAP));
        float y = c.baseY + c.half - row * c.rowStep;
        return new Vector2(x, y);
    }

    static float CellWrapWidth(int i, int visibleCount, LayoutCtx c)
    {
        int row = i / c.perRow;
        int rowStart = row * c.perRow;
        int inRow = Mathf.Clamp(visibleCount - rowStart, 0, c.perRow);
        float rowPitch = RowPitch(inRow, c.panelW, c.cellW, c.labelW);
        return rowPitch > 0f ? Mathf.Min(c.labelW, rowPitch - 8f) : c.labelW;
    }

    /// <summary>一次性生成全部格子（单个奖励 / 关掉逐个出现开关时走这条，行为与改动前完全一致）。</summary>
    void BuildAllCells(List<Entry> items, LayoutCtx c)
    {
        int n = items.Count;
        for (int i = 0; i < n; i++)
        {
            var cell = CreateCell(i, CellTargetPos(i, n, c), c);
            FillCell(cell.transform, items[i], CellWrapWidth(i, n, c));
        }
    }

    GameObject CreateCell(int i, Vector2 pos, LayoutCtx c)
    {
        // B3：格子挂到 **Panel** 下（不再挂 Grid —— Grid 零高且贴在 Panel 顶边，
        // 挂过去 y 会从「面板中心−55」变成「面板顶边−55」，整整上飘约 268 像素压住标题）。
        // 因为 Panel 与 root 一样是居中的，锚点 (0.5,0.5) 下 y=−55 的屏幕位置与主人预制体完全一致。
        var cell = Instantiate(_cellTemplate.gameObject, _panel.transform, false);
        cell.name = "Cell_" + (i + 1);
        cell.SetActive(true);
        _cells.Add(cell);
        var crt = cell.transform as RectTransform;
        crt.anchorMin = c.cellAnchor;
        crt.anchorMax = c.cellAnchor;
        crt.pivot = c.cellPivot;
        crt.sizeDelta = c.cellSize;   // 主人定版 109×108，一个像素都不改
        crt.anchoredPosition = pos;
        return cell;
    }

    /// <summary>
    /// 【2026-12-24 主人拍板】逐个出现协程：每 REVEAL_INTERVAL 秒生成下一个格子。
    /// 第 1 个在正中；每来一个，已出现的格子在 REVEAL_MOVE_TIME 内平滑 Lerp 到「按当前可见数重新居中」的新坐标，
    /// 新格子本身在目标位置弹出（scale + alpha）。用真实时间，不吃 timeScale / 暂停。
    /// </summary>
    System.Collections.IEnumerator CoSequentialReveal(List<Entry> items, LayoutCtx c)
    {
        int n = items.Count;
        for (int k = 1; k <= n; k++)
        {
            int idx = k - 1;
            Vector2 target = CellTargetPos(idx, k, c);
            var cell = CreateCell(idx, target, c);
            FillCell(cell.transform, items[idx], CellWrapWidth(idx, k, c));
            // 协程里延迟创建的格子不在 Open 末尾那次 ApplyToHierarchy 覆盖范围内，各自刷一次字体
            GameFonts.ApplyToHierarchy(cell.transform);

            // 新格：目标位置弹出（scale + alpha），不参与横向平移；缩放基于模板原始值，不覆盖预制体
            var cellBaseScale = cell.transform.localScale;
            var grp = cell.GetComponent<CanvasGroup>();
            if (grp == null) grp = cell.AddComponent<CanvasGroup>();
            cell.transform.localScale = cellBaseScale * REVEAL_POP_FROM;
            grp.alpha = 0f;

            // 已有格：记录起点与新目标，平滑让位；同步刷新 Label 折行宽（4 格一行时列距变窄）
            int prev = k - 1;
            var starts = new Vector2[prev];
            var ends = new Vector2[prev];
            for (int i = 0; i < prev; i++)
            {
                var prt = _cells[i].transform as RectTransform;
                starts[i] = prt != null ? prt.anchoredPosition : Vector2.zero;
                ends[i] = CellTargetPos(i, k, c);
                SetCellLabelWrap(_cells[i].transform, CellWrapWidth(i, k, c));
            }

            float t = 0f;
            while (t < REVEAL_MOVE_TIME)
            {
                t += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(t / REVEAL_MOVE_TIME);
                float e = 1f - (1f - p) * (1f - p);   // easeOutQuad
                for (int i = 0; i < prev; i++)
                {
                    var prt = _cells[i].transform as RectTransform;
                    if (prt != null) prt.anchoredPosition = Vector2.Lerp(starts[i], ends[i], e);
                }
                cell.transform.localScale = cellBaseScale * Mathf.Lerp(REVEAL_POP_FROM, 1f, e);
                grp.alpha = p;
                yield return null;
            }
            for (int i = 0; i < prev; i++)
            {
                var prt = _cells[i].transform as RectTransform;
                if (prt != null) prt.anchoredPosition = ends[i];
            }
            cell.transform.localScale = cellBaseScale;
            grp.alpha = 1f;

            // 等满 REVEAL_INTERVAL（现 0.30s）再出下一个（最后一个不等，动画跑完即结束）
            if (k < n)
            {
                float rest = REVEAL_INTERVAL - REVEAL_MOVE_TIME;
                if (rest > 0f) yield return new WaitForSecondsRealtime(rest);
            }
        }
        _revealCo = null;
    }

    static void SetCellLabelWrap(Transform cell, float wrapW)
    {
        var lblT = FindChild(cell, "Label") as RectTransform;
        if (lblT != null && wrapW > 0f && Mathf.Abs(lblT.sizeDelta.x - wrapW) > 0.01f)
            lblT.sizeDelta = new Vector2(wrapW, lblT.sizeDelta.y);
    }

    // ============================================================
    // 【2026-12-24 主人拍板】十连抽专属结果演出（只由 ShowTenDraw 触发，普通 Show 不走这里）
    // ============================================================

    const string FxTexRoot = "VFX/Skills/_Deps/Textures/";   // 项目现有特效贴图（Default 纹理，运行时 Sprite.Create，不改 .meta）

    static bool IsEpicTenTier(int tier) => tier >= 2;   // 2 史诗 / 3 传说 走史诗长演出；1 稀有只换框；0 普通不变

    static Color FxCol(Color c, float a) => new Color(c.r, c.g, c.b, a);

    static Color TenFxColorOf(Entry item)
    {
        if (item.fxColor.HasValue) return item.fxColor.Value;
        return item.drawTier >= 3 ? RarityPalette.Legendary : RarityPalette.Epic;   // 色源唯一出口 RarityPalette
    }

    /// <summary>
    /// 十连排版（参考第二张图）：每行 5 个、2 行 × 5 列固定槽位（2 个/4 个等不足 5 的行各自居中），
    /// 格子保持主人原尺寸与原 Label 字号，面板高度/标题/确定钮沿用现有行数几何自动让位；位置固定不再让位。
    /// </summary>
    void LayoutTenDraw(List<Entry> items)
    {
        int n = items.Count;
        int perRow = Mathf.Min(TEN_COLS, n);
        int rows = Mathf.Max(1, Mathf.CeilToInt((float)n / perRow));
        var ctx = BuildLayoutContext(n, TEN_COLS);
        ApplyPanelGeometry(ctx);
        ApplyPanelScale();

        // 【2026-12-24 主人拍板】1 个物品时底框原大小（500 宽）；10 个物品把底框放大装下 5 列原尺寸格，物品不许超出底框。
        // 只改运行时实例 Panel.sizeDelta.x（九宫格边框不变形），下次普通弹窗走 ApplyPanelGeometry/RestoreBase 从 _base 自动还原。
        float basePanelW = _base.Panel.Has ? _base.Panel.SizeDelta.x : FB_PANEL_W;
        float scaledCellW = ctx.cellW * TEN_CELL_SCALE;
        float desiredW = (perRow > 1 ? (perRow - 1) * TEN_COL_PITCH : 0f) + scaledCellW + TEN_SIDE_MARGIN * 2f;
        float screenLimitW = GameConfig.DESIGN_WIDTH / Mathf.Max(0.05f, PanelTargetScale().x) - 12f;
        float panelW = Mathf.Max(basePanelW, Mathf.Min(Mathf.Max(TEN_PANEL_W, desiredW), Mathf.Max(basePanelW, screenLimitW)));
        var prt = _panel != null ? _panel.transform as RectTransform : null;
        // 列距仍按内容宽 panelW 算；底框实际宽度做全屏出血（左右边框出屏，与普通排版同一观感）
        if (prt != null) prt.sizeDelta = new Vector2(BleedPanelWidth(panelW), prt.sizeDelta.y);

        // 列距按放大后底框内宽均匀算：5 列恰好落在底框内、左右各留 TEN_SIDE_MARGIN
        float colPitch = perRow > 1
            ? Mathf.Max(1f, (panelW - TEN_SIDE_MARGIN * 2f - scaledCellW) / (perRow - 1))
            : 0f;
        int[] itemOfSlot = AssignTenSlots(items);
        var slotRts = new List<RectTransform>(n);
        var wrapWs = new float[n];
        for (int s = 0; s < n; s++)
        {
            int row = s / perRow;
            int col = s - row * perRow;
            int inRow = (row == rows - 1) ? (n - row * perRow) : perRow;
            float x = (col - (inRow - 1) * 0.5f) * (colPitch > 0f ? colPitch : scaledCellW);
            float y = ctx.baseY + ctx.half - row * ctx.rowStep;
            // Label 反向抵消格子缩放保持原视觉字号，因此这里直接传视觉折行宽
            wrapWs[s] = colPitch > 0f ? Mathf.Min(ctx.labelW, colPitch - 6f) : ctx.labelW;

            var go = new GameObject("TenSlot_" + (s + 1), typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_panel.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = ctx.cellSize;
            rt.localScale = Vector3.one;
            rt.anchoredPosition = new Vector2(x, y);
            _tenSlots.Add(go);
            slotRts.Add(rt);
        }

        _tenCos.Add(StartCoroutine(CoTenDrawSchedule(items, itemOfSlot, slotRts, ctx, wrapWs)));
    }

    /// <summary>
    /// 好货（Tier≥2）随机分到「非 0 号」槽位（用户：好的物品可以在随机位置出来，只要不是第一个），
    /// 其余普通/稀有按原顺序填剩余空槽（含 0 号）。返回 itemOfSlot[s] = 槽位 s 对应的 item 下标。
    /// </summary>
    static int[] AssignTenSlots(List<Entry> items)
    {
        int n = items.Count;
        int[] slotOfItem = new int[n];
        for (int i = 0; i < n; i++) slotOfItem[i] = -1;

        // 非 0 号槽位随机洗牌，依次分给好货
        var pool = new List<int>(n);
        for (int s = 1; s < n; s++) pool.Add(s);
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int tmp = pool[i]; pool[i] = pool[j]; pool[j] = tmp;
        }

        var goodIdx = new List<int>();
        for (int i = 0; i < n; i++) if (IsEpicTenTier(items[i].drawTier)) goodIdx.Add(i);
        int cursor = 0;
        foreach (int i in goodIdx)
        {
            if (cursor >= pool.Count) break;   // 理论上 n-1 ≥ 好货数不可能占满全部时兜底，下面统一处理
            slotOfItem[i] = pool[cursor++];
        }

        // 未分配到槽位的（含好货超额的兜底与普通/稀有）按原顺序填剩余空槽（升序，保证槽 0 优先给普通/稀有）
        bool[] used = new bool[n];
        for (int i = 0; i < n; i++) if (slotOfItem[i] >= 0) used[slotOfItem[i]] = true;
        var free = new List<int>(n);
        for (int s = 0; s < n; s++) if (!used[s]) free.Add(s);

        int f = 0;
        for (int i = 0; i < n; i++)
            if (slotOfItem[i] < 0 && f < free.Count) slotOfItem[i] = free[f++];

        int[] itemOfSlot = new int[n];
        for (int i = 0; i < n; i++)
            if (slotOfItem[i] >= 0 && slotOfItem[i] < n) itemOfSlot[slotOfItem[i]] = i;
        return itemOfSlot;
    }

    /// <summary>总调度协程：只负责按 0.5s CD 把每个槽位的演出「点着」，绝不等史诗演出跑完（后续照 CD 一直出）。</summary>
    System.Collections.IEnumerator CoTenDrawSchedule(
        List<Entry> items, int[] itemOfSlot, List<RectTransform> slotRts, LayoutCtx ctx, float[] wrapWs)
    {
        float d = TEN_FIRST_DELAY;
        while (d > 0f) { d -= Time.unscaledDeltaTime; yield return null; }

        int n = items.Count;
        for (int s = 0; s < n && s < itemOfSlot.Length; s++)
        {
            int idx = itemOfSlot[s];
            if (slotRts[s] != null)
                SpawnTenSlotItem(slotRts[s], items[idx], ctx, wrapWs[s]);

            float t = 0f;
            while (t < TEN_CD) { t += Time.unscaledDeltaTime; yield return null; }
        }
    }

    static RectTransform NewFxGroup(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        return rt;
    }

    void SpawnTenSlotItem(RectTransform slot, Entry item, LayoutCtx ctx, float wrapW)
    {
        bool isEpic = IsEpicTenTier(item.drawTier);
        Color col = TenFxColorOf(item);

        // ① 底特效层（在格子之下，光柱/漩涡从框后透出，不盖图标）；整体按 TEN_CELL_SCALE 与格子视觉尺寸对齐
        var fxUnder = NewFxGroup(slot, "FxUnder");
        fxUnder.sizeDelta = ctx.cellSize;
        fxUnder.localScale = Vector3.one * TEN_CELL_SCALE;

        // ② 奖励格子
        var cell = Instantiate(_cellTemplate.gameObject, slot, false);
        cell.name = "Cell_" + (_cells.Count + 1);
        cell.SetActive(true);
        _cells.Add(cell);
        var crt = cell.transform as RectTransform;
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
        crt.pivot = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = ctx.cellSize;
        crt.anchoredPosition = Vector2.zero;
        crt.localScale = Vector3.one * TEN_CELL_SCALE;

        // 稀有品质：不走特殊流程，只把道具框换成稀有框（唯一出口 EquipRarityFrame）
        if (item.drawTier == 1)
        {
            item.frameSprite = EquipRarityFrame.SpriteOf(Rarity.Rare);
            item.nameColor = item.nameColor ?? RarityPalette.Get(Rarity.Rare);
        }

        FillCell(cell.transform, item, wrapW);
        GameFonts.ApplyToHierarchy(cell.transform);   // Label 字号保持主人预制体原值（FillCell 已设）
        // Label 反向抵消格子缩放：视觉字号仍为预制体 22 号、折行宽=wrapW（避免字被缩成 0.72 倍太小）
        var lblRt = FindChild(cell.transform, "Label") as RectTransform;
        if (lblRt != null) lblRt.localScale = Vector3.one * (1f / TEN_CELL_SCALE);

        // 史诗/传说：图标现身时也换对应品质框（金框 / 装备自带框）
        if (isEpic)
        {
            var cellImg = cell.GetComponent<Image>();
            var rimSp = item.drawTier >= 3 ? EquipRarityFrame.SpriteOf(Rarity.Legendary)
                     : (item.frameSprite != null ? item.frameSprite : EquipRarityFrame.SpriteOf(Rarity.Epic));
            if (cellImg != null && rimSp != null)
            {
                cellImg.sprite = rimSp;
                cellImg.type = Image.Type.Simple;
                cellImg.preserveAspect = true;
            }
        }

        var cg = cell.GetComponent<CanvasGroup>();
        if (cg == null) cg = cell.gameObject.AddComponent<CanvasGroup>();

        // ③ 前景特效层（在格子之上：星芒/冲击波/旋涡星点）
        var fxOver = NewFxGroup(slot, "FxOver");
        fxOver.sizeDelta = ctx.cellSize;
        fxOver.localScale = Vector3.one * TEN_CELL_SCALE;

        if (isEpic) _tenCos.Add(StartCoroutine(CoEpicReveal(cell, crt, cg, fxUnder, fxOver, ctx, col)));
        else _tenCos.Add(StartCoroutine(CoSimplePop(crt, cg)));
    }

    /// <summary>普通 / 稀有：0.2s 轻弹入（稀有只多了框不一样）。</summary>
    System.Collections.IEnumerator CoSimplePop(RectTransform crt, CanvasGroup cg)
    {
        float t = 0f;
        const float dur = 0.20f;
        Vector3 baseScale = Vector3.one * TEN_CELL_SCALE;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / dur);
            float e = 1f - (1f - p) * (1f - p);
            crt.localScale = baseScale * Mathf.Lerp(0.65f, 1f, e);
            cg.alpha = Mathf.Clamp01(p * 1.4f);
            yield return null;
        }
        crt.localScale = baseScale;
        cg.alpha = 1f;
    }

    /// <summary>
    /// 史诗/传说长演出（独立协程并行跑，不卡总调度 CD）：
    /// 漩涡出现 0.45s → 慢慢缩小 1.55s（到第 2.0s）→ 瞬间出现放大的奖励图标 + 品质色竖光柱 + 星芒
    /// → 0.07s 砸地缩小 → 0.40s 阻尼颤动恢复 → 常驻稀有度色旋转描边光环。
    /// </summary>
    System.Collections.IEnumerator CoEpicReveal(
        GameObject cell, RectTransform crt, CanvasGroup cg, RectTransform fxUnder, RectTransform fxOver, LayoutCtx ctx, Color col)
    {
        Vector2 cellSize = ctx.cellSize;
        Vector3 restScale = Vector3.one * TEN_CELL_SCALE;
        cg.alpha = 0f;                       // 前 2s 先不露奖励本体，只放漩涡特效
        crt.localScale = restScale;
        crt.anchoredPosition = Vector2.zero;

        // 漩涡组（FxUnder 下）
        var swirlRoot = NewFxGroup(fxUnder, "SwirlRoot");
        swirlRoot.sizeDelta = cellSize;
        var glowBg = MakeFxImage(swirlRoot, "GlowBg", "glow", cellSize * 3.0f, FxCol(col, 0.55f));
        var ringOuter = MakeFxImage(swirlRoot, "RingOuter", "ring", cellSize * 2.2f, FxCol(col, 0.85f));
        var swirlA = MakeFxImage(swirlRoot, "SwirlA", "circlecurve", cellSize * 2.45f, FxCol(col, 1f));
        var swirlB = MakeFxImage(swirlRoot, "SwirlB", "circlecurve", cellSize * 1.85f, FxCol(Color.Lerp(col, Color.white, 0.35f), 0.9f));

        // 阶段 1：漩涡展开（0.45s）
        float t = 0f;
        while (t < EPIC_SWIRL_GROW)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            float p = Mathf.Clamp01(t / EPIC_SWIRL_GROW);
            float e = 1f - (1f - p) * (1f - p) * (1f - p);
            swirlRoot.localScale = Vector3.one * Mathf.Lerp(0.25f, 1.06f, e);
            swirlRoot.localRotation = Quaternion.Euler(0f, 0f, swirlRoot.localEulerAngles.z + (220f + 140f * p) * dt);
            swirlB.rectTransform.localRotation = Quaternion.Euler(0f, 0f, swirlB.rectTransform.localEulerAngles.z - 380f * dt);
            if (glowBg != null) glowBg.color = FxCol(col, Mathf.Lerp(0f, 0.55f, p));
            yield return null;
        }

        // 阶段 2：漩涡慢慢缩小蓄势（1.55s，合计到 2.0s），越缩转速越快
        t = 0f;
        while (t < EPIC_SWIRL_SHRINK)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            float p = Mathf.Clamp01(t / EPIC_SWIRL_SHRINK);
            float k = Mathf.SmoothStep(0f, 1f, p);
            swirlRoot.localScale = Vector3.one * Mathf.Lerp(1.06f, EPIC_SWIRL_SHRINK_TO, k);
            swirlRoot.localRotation = Quaternion.Euler(0f, 0f, swirlRoot.localEulerAngles.z + Mathf.Lerp(300f, 760f, p) * dt);
            swirlB.rectTransform.localRotation = Quaternion.Euler(0f, 0f, swirlB.rectTransform.localEulerAngles.z - Mathf.Lerp(420f, 900f, p) * dt);
            yield return null;
        }

        // 阶段 3：瞬间出现放大的奖励图标（同时漩涡炸开消散 + 品质色竖光柱 + 星芒外散）
        cg.alpha = 1f;
        crt.localScale = restScale * EPIC_POP_SCALE;
        crt.anchoredPosition = new Vector2(0f, 16f);   // 放大图标略悬高，准备往下砸
        _tenCos.Add(StartCoroutine(CoSwirlBurstOut(swirlRoot, glowBg, ringOuter, swirlA, swirlB)));

        var beam = MakeFxImage(fxUnder, "Beam", "lightray2", new Vector2(cellSize.y * 6.5f, cellSize.x * 1.15f), FxCol(col, 0.95f));
        if (beam != null) beam.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // 横光束转成竖光柱
        var beamCore = MakeFxImage(fxUnder, "BeamCore", "lightray2", new Vector2(cellSize.y * 6.5f, cellSize.x * 0.55f), FxCol(Color.Lerp(col, Color.white, 0.4f), 0.95f));
        if (beamCore != null) beamCore.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);

        _tenCos.Add(StartCoroutine(CoBeamFade(beam, cellSize.x * 1.15f)));
        _tenCos.Add(StartCoroutine(CoBeamFade(beamCore, cellSize.x * 0.55f)));
        _tenCos.Add(StartCoroutine(CoSparkleBurst(fxOver, cellSize, Color.Lerp(col, Color.white, 0.35f), 8)));

        // 阶段 4：瞬间砸地缩小（0.07s 从 2.15 砸到 0.88，位置落回格心）
        t = 0f;
        while (t < EPIC_SLAM_DOWN)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / EPIC_SLAM_DOWN);
            float s = Mathf.Lerp(EPIC_POP_SCALE, 0.88f, p * p);
            crt.localScale = restScale * s;
            crt.anchoredPosition = new Vector2(0f, Mathf.Lerp(16f, -4f, p));
            yield return null;
        }

        // 砸地冲击波环 + 阻尼颤动恢复（缩小颤一下）
        _tenCos.Add(StartCoroutine(CoShockRing(fxOver, cellSize, col)));
        t = 0f;
        while (t < EPIC_SLAM_SHAKE)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            float damp = Mathf.Exp(-t * 10.5f);
            float osc = Mathf.Sin(t * 48f);
            crt.localScale = restScale * (1f + 0.18f * damp * osc);
            crt.anchoredPosition = new Vector2(0f, -5f * damp * Mathf.Abs(osc));
            yield return null;
        }

        // 复位 + 常驻稀有度色流光框描边（不受后续格子出现影响，转到关窗）
        crt.localScale = restScale;
        crt.anchoredPosition = Vector2.zero;
        cg.alpha = 1f;
        BuildPersistentRim(cell.transform, cellSize, col);
    }

    /// <summary>
    /// 常驻好货表现（2026-12-24 主人拍板：去掉竖光柱，序列帧流光框放在边框的上一层）：
    /// ① 美术序列帧火焰流光方框（10 帧循环、随稀有度变色），位于格子边框 Image 与 Icon 之上；
    ///    插在 Label 之前 → 道具名字仍在最上层，不被流光边压住。
    /// ② 3 颗沿框外沿公转的品质色星点（半径收在格框与邻格之间，不扫邻格）。
    /// </summary>
    void BuildPersistentRim(Transform cellT, Vector2 cellSize, Color col)
    {
        var root = NewFxGroup(cellT, "PersistentRim");
        root.sizeDelta = cellSize;
        // cell 自身 Image（边框） → Icon → PersistentRim → Label：在边框上一层，同时不盖图标与文字
        var labelT = cellT.Find("Label");
        if (labelT != null) root.SetSiblingIndex(labelT.GetSiblingIndex());
        var loop = root.gameObject.AddComponent<TenDrawFxLoop>();

        // ① 美术序列帧流光方框描边（非程序画框）：10 帧循环火苗流光跑动，稀有度变色，随机相位不同步
        var sheetRaw = MakeFxRawImage(root, "FlameFrameSheet", FlameFrameSheetTex, cellSize * SHEET_FRAME_MUL, FxCol(Color.Lerp(col, Color.white, 0.25f), 0.95f));
        if (sheetRaw != null && sheetRaw.texture != null)
        {
            loop.AddSheetAnim(sheetRaw, SHEET_COLS, SHEET_ROWS, SHEET_FRAMES, SHEET_FPS, UnityEngine.Random.Range(0f, 1f));
            loop.AddBreath(sheetRaw, 0.94f, 0.06f, 4.2f);
        }

        // ② 沿发光框外沿公转的星点（美术贴图 sparkle；无竖光柱、不加大柔光盖住图标）
        Color starCol = Color.Lerp(col, Color.white, 0.45f);
        float radius = cellSize.x * 0.62f;
        for (int i = 0; i < 3; i++)
        {
            var sp = MakeFxImage(root, "OrbitStar_" + i, "sparkle", new Vector2(cellSize.x * 0.18f, cellSize.y * 0.18f), FxCol(starCol, 0.95f));
            if (sp != null) loop.AddOrbit(sp.rectTransform, radius, i * 120f, 95f, 0.28f);
        }
    }

    System.Collections.IEnumerator CoSwirlBurstOut(RectTransform root, params Image[] imgs)
    {
        if (root == null) yield break;
        Vector3 startS = root.localScale;
        float[] startA = new float[imgs != null ? imgs.Length : 0];
        for (int i = 0; i < startA.Length; i++) startA[i] = imgs[i] != null ? imgs[i].color.a : 0f;
        float t = 0f;
        const float dur = 0.34f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / dur);
            root.localScale = Vector3.Lerp(startS, startS * 5.5f, p);
            root.localRotation = Quaternion.Euler(0f, 0f, root.localEulerAngles.z + 600f * Time.unscaledDeltaTime);
            for (int i = 0; i < startA.Length; i++)
                if (imgs[i] != null) imgs[i].color = FxCol(imgs[i].color, startA[i] * (1f - p));
            yield return null;
        }
        if (root != null) Destroy(root.gameObject);
    }

    System.Collections.IEnumerator CoBeamFade(Image beam, float baseWidth)
    {
        if (beam == null) yield break;
        Color baseC = beam.color;
        RectTransform rt = beam.rectTransform;
        Vector2 baseSize = rt.sizeDelta;
        float t = 0f;
        while (t < EPIC_BEAM_TIME)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / EPIC_BEAM_TIME);
            float fade = (1f - p) * (1f - p);
            var c = baseC; c.a = baseC.a * fade; beam.color = c;
            // 先快速变宽一点再收窄，模拟光柱冲闪
            float wMul = p < 0.18f ? Mathf.Lerp(0.5f, 1.25f, p / 0.18f) : Mathf.Lerp(1.25f, 0.15f, (p - 0.18f) / 0.82f);
            rt.sizeDelta = new Vector2(baseSize.x, baseWidth * wMul);
            yield return null;
        }
        if (beam != null) Destroy(beam.gameObject);
    }

    System.Collections.IEnumerator CoShockRing(Transform parent, Vector2 cellSize, Color col)
    {
        var ring = MakeFxImage(parent, "ShockRing", "ring", cellSize * 1.6f, FxCol(col, 0.95f));
        if (ring == null) yield break;
        Color bc = ring.color;
        float t = 0f;
        const float dur = 0.38f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / dur);
            ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.8f, 2.7f, 1f - (1f - p) * (1f - p));
            ring.color = FxCol(bc, bc.a * (1f - p));
            yield return null;
        }
        if (ring != null) Destroy(ring.gameObject);
    }

    System.Collections.IEnumerator CoSparkleBurst(Transform parent, Vector2 cellSize, Color col, int count)
    {
        var stars = new List<RectTransform>();
        var dirs = new List<Vector2>();
        for (int i = 0; i < count; i++)
        {
            float ang = (360f / count) * i + UnityEngine.Random.Range(-12f, 12f);
            float rad = ang * Mathf.Deg2Rad;
            var img = MakeFxImage(parent, "BurstStar_" + i, "sparkle", cellSize * 0.34f, FxCol(col, 1f));
            if (img == null) continue;
            stars.Add(img.rectTransform);
            dirs.Add(new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)));
        }
        Color baseC = Color.Lerp(col, Color.white, 0.2f);
        float t = 0f;
        const float dur = 0.50f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / dur);
            float dist = cellSize.x * Mathf.Lerp(0.3f, 2.2f, 1f - (1f - p) * (1f - p));
            for (int i = 0; i < stars.Count; i++)
            {
                if (stars[i] == null) continue;
                stars[i].anchoredPosition = dirs[i] * dist;
                stars[i].localRotation = Quaternion.Euler(0f, 0f, p * 180f);
                stars[i].localScale = Vector3.one * Mathf.Lerp(1.1f, 0.4f, p);
                var im = stars[i].GetComponent<Image>();
                if (im != null) im.color = FxCol(baseC, 1f - p);
            }
            yield return null;
        }
        for (int i = 0; i < stars.Count; i++) if (stars[i] != null) Destroy(stars[i].gameObject);
    }

    Image MakeFxImage(Transform parent, string name, string texName, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;   // 纯特效：绝不挡确定按钮 / 遮罩点击
        var sp = LoadFxSprite(texName);
        if (sp == null) { img.enabled = false; return img; }   // 缺图只 LogError 并关图，不画白方块兜底
        img.sprite = sp;
        img.type = Image.Type.Simple;
        img.color = color;
        return img;
    }

    static Sprite LoadFxSprite(string texName)
    {
        string path = FxTexRoot + texName;
        if (_fxSpriteCache.TryGetValue(path, out var cached) && cached != null) return cached;
        var tex = Resources.Load<Texture2D>(path);
        if (tex == null)
        {
            Debug.LogError("[RewardPopup] 十连特效贴图缺失：Resources/" + path + "（不造图，关闭该光效）");
            return null;
        }
        tex.filterMode = FilterMode.Bilinear;   // 旋转柔光图用线性过滤，减少像素锯齿
        var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        _fxSpriteCache[path] = sp;
        return sp;
    }

    /// <summary>停掉十连所有协程并销毁全部槽位（格子挂在槽位下一起销毁；幂等，可重复调用）。</summary>
    void ClearTenDraw()
    {
        for (int i = 0; i < _tenCos.Count; i++)
            if (_tenCos[i] != null) StopCoroutine(_tenCos[i]);
        _tenCos.Clear();
        for (int i = 0; i < _tenSlots.Count; i++)
            if (_tenSlots[i] != null) Destroy(_tenSlots[i]);
        _tenSlots.Clear();
    }

    /// <summary>
    /// 一行 <paramref name="inRow"/> 个格子的列心距：先按「Label 宽 + LABEL_COL_PADDING」保证字不叠，
    /// 再用面板可用宽度（左右各留 6）封顶，避免整行超出预制体底框；单个格子无需列距返回 0。
    /// </summary>
    static float RowPitch(int inRow, float panelW, float cellW, float labelW)
    {
        if (inRow <= 1) return 0f;
        float fit = (panelW - 12f - cellW) / (inRow - 1);
        return Mathf.Min(labelW + LABEL_COL_PADDING, Mathf.Max(cellW + COL_GAP, fit));
    }

    /// <summary>把一个格子的图标 / 文案 / 碎片卡填好（几何一律不动；仅按需收窄 Label 折行宽防溢出压邻格）。</summary>
    /// <param name="labelWrapWidth">Layout 按本行列距算出的折行宽；≤0 表示沿用预制体原宽。</param>
    void FillCell(Transform cell, Entry e, float labelWrapWidth = -1f)
    {
        string countPart = null;   // 【2026-11-05 主人拍板「数量写到图标框里」】从 label 拆出的 ×N，末尾统一建角标
        var iconT = FindChild(cell, "Icon");
        var iconImg = iconT != null ? iconT.GetComponent<Image>() : null;
        var cellImg = cell.GetComponent<Image>();   // 2026-11-11 装备条目框体染色用（nameColor 非空才动）
        // 2026-10-15 主人拍板：获得弹窗「物品图标和字放大 30%」——只放 Icon 的 sizeDelta 与 Label 的 fontSize，
        // 位置/锚点/格子/面板几何一律不动（从预制体 base 重算，不累积偏移）。
        var iconRt = iconT as RectTransform;
        // 2026-10-24 主人拍板：图标/头像缩小 10%（IconScale），Label 字号仍走 CellContentScale
        if (iconRt != null && _base.Icon.Has)
            iconRt.sizeDelta = _base.Icon.SizeDelta * IconScale;

        var lblT = FindChild(cell, "Label");
        if (lblT != null)
        {
            // 【2026-12-16】4 格一行时列距被面板宽度封顶在 ~126，Label 原宽 130 会越过列距压到邻格：
            // 按 Layout 传入的 wrapW 收窄折行宽（只改 sizeDelta.x，字号/锚点/位置全不动）；2/3 格时 wrapW≥130 原样不动。
            var lblRt = lblT as RectTransform;
            if (lblRt != null && labelWrapWidth > 0f && Mathf.Abs(lblRt.sizeDelta.x - labelWrapWidth) > 0.01f)
                lblRt.sizeDelta = new Vector2(labelWrapWidth, lblRt.sizeDelta.y);
            var t = lblT.GetComponent<Text>();
            if (t != null)
            {
                // 【2026-11-05 主人拍板「获得奖励的名字字太大 数量写到图标框里」】
                // ① Label 只显示名字，字号回预制体原始值（覆盖 10-15「放大 30%」+ 10-18「再 +2」两道旧口径）；
                // ② 数量（×N）拆出来，FillCell 末尾统一叠到图标框右下角（EnsureCountBadge）。
                string namePart = e.label ?? "";
                if (!string.IsNullOrEmpty(namePart))
                {
                    int xi = namePart.LastIndexOf('×');
                    if (xi >= 0 && xi + 1 < namePart.Length)
                    {
                        countPart = namePart.Substring(xi).Trim();      // 「×100」
                        namePart = namePart.Substring(0, xi).Trim();    // 「钻石」
                    }
                }
                t.text = namePart;
                if (_base.LabelFont > 0) t.fontSize = _base.LabelFont;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;      // 长名自动折行，不溢出成一行把两格文字粘起来
                t.verticalOverflow = VerticalWrapMode.Overflow;       // 第二行画到框外，无需改任何 sizeDelta
                // 2026-11-08：碎片名按稀有度上色（色源唯一出口 RarityPalette）；徽记名保持预制体原色
                if (e.isFragment)
                {
                    t.color = RarityPalette.Get(e.fragRarity);
                    // 【2026-11-08 主人拍板「佣兵的名字加个黑色描边 现在看不清」】
                    // 预制体 Label 只挂了 RectTransform/CanvasRenderer/Text，没有描边 → 代码补一个；
                    // 色值走 RarityPalette.Outline（名牌/文字描边色的唯一出口），不另造第二份黑。
                    var ol = lblT.GetComponent<Outline>();
                    if (ol == null) ol = lblT.gameObject.AddComponent<Outline>();
                    ol.effectColor = RarityPalette.Outline;
                    ol.effectDistance = new Vector2(1.5f, -1.5f);
                }
                // 2026-11-11 主人报「装备图标框不能换成金的吗」：装备条目名字按传入稀有度色 + 黑描边（与碎片同款）；
                // 其余条目 nameColor=null 完全不动（零行为变化）。框体染色见下方 cellImg 分支。
                else if (e.nameColor.HasValue)
                {
                    t.color = e.nameColor.Value;
                    var ol = lblT.GetComponent<Outline>();
                    if (ol == null) ol = lblT.gameObject.AddComponent<Outline>();
                    ol.effectColor = RarityPalette.Outline;
                    ol.effectDistance = new Vector2(1.5f, -1.5f);
                }
            }
            // 文字只做展示：关掉射线，避免它压在确定按钮上方时把点击吃掉
            var lg = lblT.GetComponent<Graphic>();
            if (lg != null) lg.raycastTarget = false;
        }

        if (e.isFragment)
        {
            // B5：碎片走主人碎片预制体 —— 只关 Icon 自身的 Image（enabled=false，别留白框），
            // 不影响挂到它下面的子节点（碎片卡/数量角标）正常渲染。
            if (iconImg != null) { iconImg.enabled = false; iconImg.raycastTarget = false; }

            // 卡片改挂 Icon 节点下：与徽记共用 Icon 的 anchor/pivot/中心基准（不写任何坐标/尺寸常量覆盖预制体）；
            // Create 只换 sprite，卡片的 RectTransform（100×100）一个值都不改。
            var card = MercFragmentCardUI.Create(iconT, "FragmentCard", e.fragRarity, e.fragHireId);
            if (card != null)
            {
                // 卡片是纯展示层，关掉射线，保证确定按钮永远点得到
                SetRaycastOff(card.Root != null ? card.Root.transform : null, true);
                // 2026-10-15 主人拍板：弹窗内「物品图标和字放大 30%」——碎片卡同属物品图标，整体 localScale ×1.3。
                // （覆盖 2026-09-23「碎片卡大小不要再变」的旧口径，以主人本次要求为准；只缩放实例，不碰预制体。）
                if (card.Root != null) card.Root.transform.localScale = Vector3.one * CellContentScale;
            }
            else if (iconImg != null)
            {
                // 主人碎片预制体没加载到 / 开关关闭 → 退回老路（底版 sprite），不至于开天窗
                iconImg.enabled = true;
                ApplyIconSprite(iconImg, e.icon);
            }
        }
        else if (iconImg != null)
        {
            iconImg.enabled = true;
            ApplyIconSprite(iconImg, e.icon);
        }

        // 【2026-12-27 主人拍板「所有道具图标框用统一图标框，有品质再换品质框，空白都用这个框」】
        // 有品质道具（装备 / 徽记 / 稀有）走 e.frameSprite；无品质道具与空白格统一走 EquipRarityFrame.DefaultIconFrame()。
        // Simple + preserveAspect，图自带色不染 RarityPalette 防脏，名字色仍走 nameColor。
        if (cellImg != null)
        {
            cellImg.sprite = e.frameSprite != null ? e.frameSprite : EquipRarityFrame.DefaultIconFrame();
            cellImg.type = Image.Type.Simple;
            cellImg.preserveAspect = true;
        }

        // 数量角标最后建（与碎片卡同挂 Icon 下、且在其后 → 永远在最上层，碎片条目不被盖）。
        // 碎片分支原先直接 return，拆出的 ×N 到不了这里，截图上就只剩名字没有数量；
        // 现在碎片/非碎片两路共用这一处出口，单一出口不重复建角标。
        if (!string.IsNullOrEmpty(countPart)) EnsureCountBadge(cell.transform, countPart);
    }

    /// <summary>
    /// 【2026-11-05 主人拍板「数量写到图标框里」】图标框右下角数量角标（×N）。
    /// 【2026-11-08 改】挂到 Icon 节点下（与碎片卡同级且后建 → 永远在最上层），
    /// 锚定 Icon 右下角内缩 8px；不再用世界坐标定位 —— 挂在 Icon 下随 Panel/CoImpact 整体缩放一起动，
    /// 避免被 ApplyPanelScale / 入场动画二次缩放漂移。
    /// 字号 24（fusion-pixel 12px 点阵取 12 的倍数），白字黑描边保证压在任意图标上可读。
    /// 每次 Show 全量重建格子，无残留。
    /// </summary>
    void EnsureCountBadge(Transform cell, string countText)
    {
        var iconT = FindChild(cell, "Icon") as RectTransform;
        if (iconT == null)
        {
            Debug.LogError("[RewardPopup] 格子缺 Icon 节点，数量角标放不了");
            return;
        }
        // 挂到 Icon 节点下（与碎片卡同级且后建 → 永远在最上层），只修两处：
        // ① 运行时 new 的 Text 默认 font=null，不显式给字体整串不渲染；
        // ② 节点名不带「Count」，避免 Open 末尾 GameFonts.ApplyToHierarchy 按数字规则换成
        //    PixelFont（PixelFont 没有「×」字形，×N 会整串不显示）。
        var go = new GameObject("QtyBadge", typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(iconT, false);
        var t = go.GetComponent<Text>();
        t.text = countText;
        t.font = GameFonts.GetChinese();
        t.fontSize = 24;
        t.alignment = TextAnchor.LowerRight;
        t.color = Color.white;
        t.raycastTarget = false;
        var ol = go.GetComponent<Outline>();
        // 【2026-12-27 主人要求「右下角的数字往下一点、加个描边」】黑描边加粗到 2px 不透明；位置 8→2（下移 6）
        ol.effectColor = new Color(0f, 0f, 0f, 1f);
        ol.effectDistance = new Vector2(2f, -2f);
        var rt = (RectTransform)go.transform;
        // 右下角锚定 Icon 右下角内缩 8px（运行时新建节点的初值，不覆盖任何预制体几何）；
        // 挂在 Icon 下随整体缩放一起动，彻底弃用旧的世界坐标（世界四角 + 硬设 z）定位。
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-8f, 2f);
        rt.sizeDelta = new Vector2(120f, 30f);
    }


    static void ApplyIconSprite(Image img, Sprite sp)
    {
        if (img == null) return;
        img.sprite = sp;
        img.preserveAspect = true;
        img.color = sp != null ? Color.white : new Color(1f, 1f, 1f, 0.12f);
    }

    /// <summary>把 base 里的面板 / 标题 / 按钮原样还原（n≤4 或没有奖励时「整体保持原样」）。</summary>
    void RestoreBase()
    {
        var prt = _panel != null ? _panel.transform as RectTransform : null;
        if (prt != null) _base.Panel.Apply(prt);
        if (_titleRt != null) _base.Title.Apply(_titleRt);
        if (_decorRt != null) _base.Decor.Apply(_decorRt);
        if (_confirmRt != null) _base.Confirm.Apply(_confirmRt);
    }

    void ClearCells()
    {
        if (_revealCo != null) { StopCoroutine(_revealCo); _revealCo = null; }
        ClearTenDraw();
        for (int i = 0; i < _cells.Count; i++)
            if (_cells[i] != null) Destroy(_cells[i]);
        _cells.Clear();
        // 老布局（RespectPrefabGeometry=false）把格子挂在 Grid 下，这里顺手清干净
        if (_grid != null)
        {
            for (int i = _grid.childCount - 1; i >= 0; i--)
            {
                var c = _grid.GetChild(i);
                if (c != null && c.name.StartsWith("Cell_")) Destroy(c.gameObject);
            }
        }
    }

    /// <summary>
    /// 回退路径（仅供 A/B 对比）：<c>RespectPrefabGeometry=false</c> 时走改动前的老排版——
    /// 面板缩成 540、格子挂回 Grid。常量全部写在这一个方法里，不污染 base 模式。
    /// </summary>
    void LayoutLegacy(List<Entry> items)
    {
        const float artScale = 0.55f;
        const float panelW = 540f;
        const float titleH = 160f;
        const float cellW = 96f;
        const float cellH = 88f;
        const float labelH = 34f;
        const float rowGap = 16f;
        const float colGap = 10f;
        const int maxPerRow = 5;
        const float topPad = 150f;
        const float bottomPad = 96f;

        int n = items.Count;
        int perRow = Mathf.Min(maxPerRow, n);
        int rows = Mathf.Max(1, Mathf.CeilToInt((float)n / (float)perRow));
        float rowH = cellH + labelH + rowGap;
        float panelH = topPad + rows * rowH + bottomPad;

        var prt = _panel.transform as RectTransform;
        prt.sizeDelta = new Vector2(panelW, panelH);

        if (_titleRt != null)
        {
            _titleRt.sizeDelta = new Vector2(835f * artScale, titleH);
            _titleRt.anchoredPosition = new Vector2(0f, panelH / 2f - 52f);
        }
        if (_confirmRt != null)
        {
            _confirmRt.anchorMin = _confirmRt.anchorMax = new Vector2(0.5f, 0.5f);
            _confirmRt.pivot = new Vector2(0.5f, 0.5f);
            _confirmRt.anchoredPosition = new Vector2(0f, -panelH / 2f + 52f);
            _confirmRt.sizeDelta = new Vector2(404f * artScale, 84f * artScale);
        }

        for (int i = 0; i < n; i++)
        {
            int row = i / perRow;
            int col = i % perRow;
            int inRow = (row == rows - 1) ? (n - row * perRow) : perRow;

            var cell = Instantiate(_cellTemplate.gameObject, _grid != null ? _grid : _panel.transform, false);
            cell.name = "Cell_" + (i + 1);
            cell.SetActive(true);
            _cells.Add(cell);
            var crt = cell.transform as RectTransform;
            float x = (col - (inRow - 1) * 0.5f) * (cellW + colGap);
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = new Vector2(x, -topPad - row * rowH);
            crt.sizeDelta = new Vector2(cellW, cellH);
            FillCell(cell.transform, items[i]);
        }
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
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }
}
