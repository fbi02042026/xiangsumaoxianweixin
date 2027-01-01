using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// RewardPopupUI 十连抽专属结果演出（2026-12-29 从 RewardPopupUI.cs 纯位移拆出，内容原样未改）。
/// 常量 / 特效贴图缓存 / 十连槽位排版 / 史诗漩涡·光柱·冲击环·火花协程 / 常驻描边。
/// </summary>
public partial class RewardPopupUI
{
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
    const float TEN_ICON_SCALE = 0.82f;       // 2026-12-31 用户「图标可以适当缩小」：十连格内图标缩到 82%，只缩图标不动格框/文字
    const float TEN_PANEL_W = 712f;           // 十连目标面板底框宽度（原宽 500 → 10 个物品放大底框容纳 5 列原尺寸格；下次普通弹窗自动还原 500）
    const float TEN_COL_PITCH = 146f;         // 理想列距：格宽 109 + 37 间隙（2026-12-31 用户报排版挤，136 → 146 放大列间隙）
    const float TEN_SIDE_MARGIN = 10f;        // 十连最外列距放大后底框内沿的安全边距（2026-12-31 26 → 10：把屏幕可用宽让给 5 列间距，受 screenLimitW 封顶）
    const float TEN_ROW_EXTRA = 18f;          // 2026-12-31 两行额外行距：长名折两行不再贴下一行边框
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
        var ctx = BuildLayoutContext(n, TEN_COLS, TEN_ROW_EXTRA);
        ApplyPanelGeometry(ctx);
        ApplyPanelScale();

        // 【2026-12-24 主人拍板】1 个物品时底框原大小（500 宽）；10 个物品把底框放大装下 5 列原尺寸格，物品不许超出底框。
        // 只改运行时实例 Panel.sizeDelta.x（九宫格边框不变形），下次普通弹窗走 ApplyPanelGeometry/RestoreBase 从 _base 自动还原。
        float basePanelW = _base.Panel.Has ? _base.Panel.SizeDelta.x : FB_PANEL_W;
        float scaledCellW = ctx.cellW * TEN_CELL_SCALE;
        // 【2027-01-01 主人报「间隔大小不一致」】原逻辑先按 screenLimitW 封顶 panelW、再反算 colPitch，
        // 瘦屏下 colPitch≈110~115 与格宽 109 几乎相等，缝隙只剩 1~2px，取整后忽宽忽窄。
        // 改为先按可用宽直接求均匀（取整到逻辑像素）列距，再反推底框宽；格子尺寸与文字一律不动。
        float availW = Mathf.Max(basePanelW, GameConfig.DESIGN_WIDTH / Mathf.Max(0.05f, PanelTargetScale().x));
        float colPitch = perRow > 1
            ? Mathf.Round(Mathf.Max(scaledCellW + 1f, (availW - TEN_SIDE_MARGIN * 2f - scaledCellW) / (perRow - 1)))
            : 0f;
        float panelW = Mathf.Max(basePanelW, (perRow - 1) * colPitch + scaledCellW + TEN_SIDE_MARGIN * 2f);
        var prt = _panel != null ? _panel.transform as RectTransform : null;
        // 底框实际宽度做全屏出血（左右边框出屏，与普通排版同一观感）
        if (prt != null) prt.sizeDelta = new Vector2(BleedPanelWidth(panelW), prt.sizeDelta.y);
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
        // 2026-12-31 用户「图标可以适当缩小」：只缩十连格内 Icon（普通弹窗仍走 IconScale=1.0 不变）
        var tenIconRt = FindChild(cell.transform, "Icon") as RectTransform;
        if (tenIconRt != null) tenIconRt.localScale = Vector3.one * TEN_ICON_SCALE;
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
}
