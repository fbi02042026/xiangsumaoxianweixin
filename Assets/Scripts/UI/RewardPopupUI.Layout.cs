using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// RewardPopupUI 通用排版与格子填充（2026-12-29 从 RewardPopupUI.cs 纯位移拆出，内容原样未改）。
/// 兜底几何常量 / Geo·BaseGeo / EnsureBase / Layout 与逐个现身 / 格子创建与填充 / 老布局回退。
/// </summary>
public partial class RewardPopupUI
{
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

    LayoutCtx BuildLayoutContext(int n, int perRowOverride = 0, float rowExtra = 0f)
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
        rowStep += rowExtra;   // 十连专用额外行距（默认 0，普通排版零变化）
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

        // 【2027-01-01 执照外观】可选属性副行：只在 Entry.note 非空时建（绿字），其它调用方零变化
        // 【2027-01-02 主人「属性展示到上面」】位置从「Label 正下方」移到「Icon 正上方」
        if (!string.IsNullOrEmpty(e.note) && lblT != null)
            BuildNoteLine(cell, iconRt, lblT as RectTransform, e.note, labelWrapWidth);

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
    /// 【2027-01-01 执照外观；2027-01-02 主人「属性展示到上面」】在图标正上方补一行属性说明（绿字 + 深色描边）。
    /// 几何相对 Icon 推算（锚/轴心与 Icon 一致，位置 = Icon 顶边 + NoteUpGap + 半行高，落在弹窗标题与图标之间）；
    /// 只有 Entry.note 非空才调用 → 老条目完全不受影响；宽度跟 Label 折行宽走，多行时向下溢出即可。
    /// </summary>
    void BuildNoteLine(Transform cell, RectTransform iconRt, RectTransform lblRt, string note, float labelWrapWidth)
    {
        const float NoteUpGap = 8f;    // 属性行底边到图标顶边的空隙
        const float NoteH = 24f;
        var go = new GameObject("Note", typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(cell, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = iconRt != null ? iconRt.anchorMin : new Vector2(0.5f, 0.5f);
        rt.anchorMax = iconRt != null ? iconRt.anchorMax : new Vector2(0.5f, 0.5f);
        rt.pivot = iconRt != null ? iconRt.pivot : new Vector2(0.5f, 0.5f);
        float w = labelWrapWidth > 0f ? labelWrapWidth : (lblRt != null ? lblRt.sizeDelta.x : 130f);
        rt.sizeDelta = new Vector2(w, NoteH);
        Vector2 iconPos = iconRt != null ? iconRt.anchoredPosition : Vector2.zero;
        float iconH = iconRt != null ? iconRt.sizeDelta.y : 84f;
        rt.anchoredPosition = iconPos + new Vector2(0f, iconH * 0.5f + NoteUpGap + NoteH * 0.5f);

        var t = go.GetComponent<Text>();
        t.font = GameFonts.GetChinese();
        var lblText = lblRt != null ? lblRt.GetComponent<Text>() : null;
        int baseSize = lblText != null && lblText.fontSize > 0 ? lblText.fontSize : 16;
        t.fontSize = Mathf.Max(12, Mathf.RoundToInt(baseSize * 0.82f));
        t.color = new Color(0.62f, 1f, 0.66f, 1f);
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = GameFonts.MinLineSpacing;
        t.text = note;
        t.raycastTarget = false;

        var ol = go.GetComponent<Outline>();
        ol.effectColor = RarityPalette.Outline;
        ol.effectDistance = new Vector2(1.5f, -1.5f);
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
}
