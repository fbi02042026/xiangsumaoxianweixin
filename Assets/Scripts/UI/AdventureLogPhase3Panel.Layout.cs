using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// AdventureLogPhase3Panel 面板适配与行滚动列表（2026-12-29 从 AdventureLogPhase3Panel.cs 纯位移拆出，内容原样未改）。
/// 实色拉满、BuildRowScroll、ApplyPanelFit、行池计数、节点查找。
/// </summary>
public partial class AdventureLogPhase3Panel
{
    /// <summary>
    /// 2026-10-20 主人拍板：里程商店打开必须全部实色显示，不要半透效果（以预制体效果为准）。
    /// 把 Phase3Panel 子树所有 Graphic（Image/Text）的 alpha 强制拉满；
    /// Phase3Dim 是背景遮罩、不在 _panel 子树内，不受影响（遮罩半透是设计）。
    /// 实例化和每次打开各拉一遍，防止任何环节把 alpha 压下去。
    /// </summary>
    void ForcePanelOpaque()
    {
        if (_panel == null) return;
        var graphics = _panel.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            var g = graphics[i];
            var c = g.color;
            if (c.a < 0.999f)
                g.color = new Color(c.r, c.g, c.b, 1f);
        }
    }

    /// <summary>
    /// 行滑动列表（2026-10-20 主人拍板）：运行时给商品行套 ScrollRect，不动手工预制体。
    /// 2026-10-21 行池化后行数不限预制体 6 行（reparent 走 _rowPool，克隆行此时已在池内）。
    /// Viewport 覆盖行区（Body 下沿到 Inner 底边），Content 顶对齐、行按预制体原步距 70 排布；
    /// 行从 Inner 直挂改挂 Content，屏幕位置与原手工布局完全一致。
    /// 滚动：Clamped（防滚过头）+ 惯性（松手继续滑），每次打开由 RefreshPanel 滚回顶部。
    /// </summary>
    void BuildRowScroll(Transform inner)
    {
        if (_listContent != null || inner == null) return;

        var scroll = new GameObject("RowScroll", typeof(RectTransform), typeof(ScrollRect));
        scroll.transform.SetParent(inner, false);
        var srt = scroll.GetComponent<RectTransform>();
        srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
        srt.anchoredPosition = new Vector2(0f, (ListViewportTopY + ListViewportBottomY) / 2f);
        srt.sizeDelta = new Vector2(ListViewportW, ListViewportTopY - ListViewportBottomY);

        var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        vp.transform.SetParent(srt, false);
        var vrt = vp.GetComponent<RectTransform>();
        vrt.anchorMin = Vector2.zero;
        vrt.anchorMax = Vector2.one;
        vrt.offsetMin = Vector2.zero;
        vrt.offsetMax = Vector2.zero;

        var content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(vrt, false);
        var crt = content.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(0f, srt.sizeDelta.y);

        // 【2026-11-13 修复「只有图标列能拖」】行内文字/底图 raycastTarget 多为关（2026-10-20 修
        // 「Label 遮挡吃兑换点击」的历史口径），行身大面积不可命中 → 拖拽穿透到窗体底图被丢弃。
        // 给 Content 垫一张铺满的全透明可命中底图：拖行身任意空白处命中它 → 冒泡进 ScrollRect；
        // 图标/按钮渲染在其上仍优先命中，兑换点击不受影响；全透明不改视觉。
        var dragPad = new GameObject("DragPad", typeof(RectTransform), typeof(Image));
        dragPad.transform.SetParent(crt, false);
        var dprt = dragPad.GetComponent<RectTransform>();
        dprt.anchorMin = Vector2.zero;
        dprt.anchorMax = Vector2.one;
        dprt.offsetMin = Vector2.zero;
        dprt.offsetMax = Vector2.zero;
        var dpImg = dragPad.GetComponent<Image>();
        dpImg.color = new Color(0f, 0f, 0f, 0f);
        dpImg.raycastTarget = true;
        dragPad.transform.SetAsFirstSibling();   // 垫底：行/按钮在其上，raycast 优先命中它们

        var sr = scroll.GetComponent<ScrollRect>();
        sr.content = crt;
        sr.viewport = vrt;
        sr.horizontal = false;
        sr.vertical = true;
        // 【2026-11-13 主人拍板】Elastic：货不足一屏也能拖拽回弹一小段；超一屏正常滚 + 边界回弹。
        sr.movementType = ScrollRect.MovementType.Elastic;
        sr.scrollSensitivity = 15f;
        sr.inertia = true;          // 2026-10-21 滚动优化：松手后继续滑一段（Clamped 保持不变，防滚过头）
        sr.decelerationRate = 0.135f;

        // 2026-10-21 行池化：遍历行池（含之后 EnsureRowCount 补的克隆行），不只预制体 6 行
        for (int i = 0; i < _rowPool.Count; i++)
        {
            if (_rowPool[i] == null) continue;
            var rt = _rowPool[i].GetComponent<RectTransform>();
            rt.SetParent(crt, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -(HandRowH / 2f + i * HandRowStep));
        }
        _listContent = crt;
        _rowScroll = sr;

        // RowScroll 成为 Inner 最后一个子节点后，行渲染在 CloseX 之上会盖住重叠角 → 关闭钮置顶
        var closeX = inner.Find(CloseXName);
        if (closeX != null) closeX.SetAsLastSibling();
    }

    // =====================================================================
    // 竖屏整体放大适配（2026-10-24 主人拍板，口径同 DailyLoginUI.ApplyFit：只放大不缩小）
    // =====================================================================

    /// <summary>屏幕逻辑高（宽恒 720；瘦屏 = 720 ÷ 宽高比，与 DailyLoginUI / UiLayoutStretch 同口径）。</summary>
    static float ResolveLogicalScreenHeight()
    {
        if (DesignAspectLetterbox.ResolveUiMatch() < 0.5f)
            return GameConfig.DESIGN_WIDTH / Mathf.Max(1e-3f, Screen.width / (float)Screen.height);
        return GameConfig.DESIGN_HEIGHT;
    }

    /// <summary>
    /// 三期面板竖屏适配（每次打开重算，幂等；标准 9:16 屏 s=1 与预制体分毫不差）：
    ///   - 窗体 Phase3Panel 整体等比放大 s = 逻辑高/1280（上限 1.25），放大后右沿夹进屏内
    ///     EdgeMargin（不触屏，向左让位），纵向居中并夹进上下边距；
    ///   - renwu 跟随缩放，且锚定面板左沿：x = 面板实际左沿 + 设计相对距离×s
    ///     （2026-10-26 主人拍板：面板夹屏左移时人物同步跟移，窄屏不再被弹窗盖住；左沿出血属设计）；
    ///   - Inner 内节点（含商品行）随 Panel 缩放整体改变（localScale 自动带全部子节点），
    ///     2026-10-26 主人拍板：物品行随边框一起放大缩小（原 RowScroll 反缩放已删）。
    /// </summary>
    void ApplyPanelFit()
    {
        if (_panel == null) return;
        float screenH = ResolveLogicalScreenHeight();
        float s = Mathf.Clamp(screenH / GameConfig.DESIGN_HEIGHT, 1f, MaxFitScale);

        // 窗体：整体缩放 + 夹屏（标准屏 s=1 保持设计位 (121,0)；放大后右沿夹到 EdgeMargin）
        float halfW = PanelDesignW * 0.5f * s;
        float halfH = PanelDesignH * 0.5f * s;
        float halfScreenW = GameConfig.DESIGN_WIDTH * 0.5f;
        float x = PanelDesignX * s;
        if (s > 1.001f)
        {
            float maxX = halfScreenW - FitEdgeMargin - halfW;
            if (x > maxX) x = maxX;
            float minX = -halfScreenW + FitEdgeMargin + halfW;
            if (x < minX) x = minX;
        }
        float y = Mathf.Clamp(0f, -screenH * 0.5f + FitEdgeMargin + halfH, screenH * 0.5f - FitEdgeMargin - halfH);
        var prt = (RectTransform)_panel.transform;
        prt.localScale = Vector3.one * s;
        prt.anchoredPosition = new Vector2(x, y);

        // renwu：跟随缩放，x 锚定面板实际左沿（设计相对距离×s），随夹屏一起左移/右移（y 保持预制体值不动）
        if (_renwu != null)
        {
            var rt = (RectTransform)_renwu.transform;
            rt.localScale = Vector3.one * s;
            rt.anchoredPosition = new Vector2(x - halfW + RenwuOffsetFromPanelLeft * s, rt.anchoredPosition.y);
        }
    }

    /// <summary>
    /// 2026-10-21 行池化：把行池扩/缩到 n 行。
    /// 超出当前池大小时克隆 Row_0（手工排版模板），按 BuildRowScroll 同款公式布位后绑定；
    /// 少于 n 的多余行隐藏（不销毁，下次扩容直接复用）。
    /// ⚠ 池与各平行 List 下标严格对齐：_rowPool[i] ↔ _actionLabels[i] ↔ _exchangeBtns[i] …
    /// </summary>
    void EnsureRowCount(int n)
    {
        for (int i = _rowPool.Count; i < n; i++)
        {
            if (_rows[0] == null)
            {
                Debug.LogError("[Phase3Panel] 行池化缺克隆模板 Row_0（预制体节点缺失，无法补行）");
                return;
            }
            var clone = Instantiate(_rows[0]);
            clone.name = "Row_" + i;
            clone.SetActive(true);
            var rt = clone.GetComponent<RectTransform>();
            // BuildRowScroll 还没跑（_listContent 为 null）时先挂 Inner，稍后统一 reparent 进 Content
            var parent = _listContent != null ? _listContent : _inner;
            if (parent != null) rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -(HandRowH / 2f + i * HandRowStep));
            _rowPool.Add(clone);
            BindRowNodes(i, clone);
        }
        for (int i = n; i < _rowPool.Count; i++)
            if (_rowPool[i] != null) _rowPool[i].SetActive(false);
    }

    /// <summary>Content 高度随显示行数伸缩：不足一屏不滚，超出一屏可滚。</summary>
    void UpdateContentHeight(int shownRows)
    {
        if (_listContent == null) return;
        float vpH = ListViewportTopY - ListViewportBottomY;
        float need = (Mathf.Max(1, shownRows) - 1) * HandRowStep + HandRowH;
        _listContent.sizeDelta = new Vector2(0f, Mathf.Max(vpH, need));
    }

    static GameObject FindReq(Transform root, string name)
    {
        var t = root.Find(name);
        if (t == null) Debug.LogError($"[Phase3Panel] 预制体缺节点 {name}");
        return t != null ? t.gameObject : null;
    }
}
