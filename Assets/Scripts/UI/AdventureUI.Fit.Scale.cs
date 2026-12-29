using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

// 冒险界面 partial —— 竖屏适配：左列/详情面板缩放、挂机宝箱避让、无限页关卡列重排（纯位移拆出，无逻辑改动）
public partial class AdventureUI
{
    // ────────────────────────────────────────────────────
    // 左列标签随手机宽度等比缩放（2026-10-24 主人拍板）：
    // 宽屏（比 9:16 更方）走高度匹配 → 逻辑宽 = 1280×宽高比 > 720，标签保持预制体尺寸
    // 占屏宽比例就变小（主人「宽的手机上看的就太小了」）→ 按可见逻辑宽/720 等比放大，
    // 标签占屏宽比例与 9:16 恒一致；瘦屏/标准屏/极端黑边机型逻辑宽恒 720 → s=1 零改动。
    // 幂等：s 每次现算乘预制体基准缩放，s=1 即自然还原，不走 _adventureUiBase（那是锚点/偏移账本）。
    // ────────────────────────────────────────────────────

    /// <summary>LeftSidebar 预制体基准缩放（首次触碰记录；0 向量 = 未记录）。</summary>
    Vector3 _sidebarBaseScale;

    void FitSidebarWidthScale()
    {
        var sidebar = transform.Find("LeftSidebar") as RectTransform;
        if (sidebar == null) return;
        float s = Mathf.Clamp(UiLayoutStretch.ResolveUiLogicalWidth() / GameConfig.DESIGN_WIDTH, 1f, 1.25f);
        if (_sidebarBaseScale.x <= 0f && _sidebarBaseScale.y <= 0f && _sidebarBaseScale.z <= 0f)
            _sidebarBaseScale = sidebar.localScale;   // 首次记预制体基准（含主人手摆的缩放，如果有）
        var target = new Vector3(_sidebarBaseScale.x * s, _sidebarBaseScale.y * s, _sidebarBaseScale.z);
        if (sidebar.localScale != target)
            sidebar.localScale = target;
    }

    /// <summary>
    /// 【2026-12-20 主人拍板「冒险面板宽度还是没有自适应」】详情面板整块等比适配 —— 宽度自适应铺满父宽。
    /// 只写 DetailPanel 自己的 localScale：s = 父级可视宽 / 预制体宽（≥1 下限）——瘦屏整块等比放大填满父宽，
    /// 高度按同一倍率跟走，里面所有节点、文字、图标跟着同一个面板框走，绝不单独改宽度或某一块文字。
    /// 子节点一个不碰 —— 缩放中心就是面板自身，内部相对位置天然不偏。
    /// 标准 9:16 / 关开关 s=1 回到预制体基准，零变化；只对「点锚 + 固定宽」底板生效，
    /// 旧 stretch 底板保持 FitAdventureDetailPanel 原逻辑不缩放。节点缺失按本文件惯例 no-op。
    /// </summary>
    void FitDetailPanelScale(bool fitActive)
    {
        var detail = transform.Find("DetailPanel") as RectTransform;
        if (detail == null)
        {
            var right = transform.Find("RightContent") as RectTransform;
            if (right != null) detail = right.Find("DetailPanel") as RectTransform;
        }
        if (detail == null) return;
        if (!Mathf.Approximately(detail.anchorMin.x, detail.anchorMax.x)) return;

        if (_detailPanelBaseScale == Vector3.zero) _detailPanelBaseScale = detail.localScale;
        float s = 1f;
        // 【2026-12-20】宽度自适应：父级可视宽 / 预制体宽，≥1 下限（只放大不缩小，标准屏恰好 1 零变化）。
        // 父宽取根 720 设计宽 → s≈720/573≈1.256，面板整块等比铺满；高度同倍率跟走，内部节点不错位。
        var parent = detail.parent as RectTransform;
        float baseW = detail.offsetMax.x - detail.offsetMin.x;
        if (fitActive && parent != null && parent.rect.width > 0f && baseW > 0f)
            s = Mathf.Max(1f, parent.rect.width / baseW);
        var target = new Vector3(_detailPanelBaseScale.x * s, _detailPanelBaseScale.y * s, _detailPanelBaseScale.z);
        if (detail.localScale != target) detail.localScale = target;
    }
    /// <summary>
    /// 【2026-12-20 主人「挂机宝箱还是没有显示 和面板也重叠了」】挂机宝箱上移避让详情面板。
    /// 病根：guaji 节点锚 (0,0.5)、pivot (0.5,0)、ap.y=-159.3、高 170 → 底边贴面板顶边，
    /// 面板等比放大后顶边上抬，宝箱下半压进面板（截图里露出的歪斜小图标就是被挤住的 box）。
    /// 治法：用世界坐标量「面板视觉顶边 − 宝箱底边」，收敛式把 guaji 上抬到面板顶 + 间隙；
    /// 只写 guaji.anchoredPosition.y，x / 尺寸 / box 子节点 / 预制体数值一律不动。
    /// 幂等：收敛式（每帧按当前差值补一次，到位即 0）；标准屏 / 关开关还原到 prefab 基准 ap。
    /// 依赖：必须在 FitDetailPanelScale + FitAdventureDetailPanel 之后调用（要拿面板最终顶边）。
    /// </summary>
    void FitIdleChestAbovePanel(RectTransform detail)
    {
        // 【2026-12-25】guaji 已由主人挪进 DetailPanel/guaji 并改顶边锚 (0,1) 手摆贴合面板顶框，
        // 不再走根下上抬避让（此处根下 Find 查不到即返回，不覆盖手摆位置）。
        var guaji = transform.Find("guaji") as RectTransform;
        if (guaji == null) return;
        if (!_idleChestBaseCaptured)
        {
            _idleChestBaseAp = guaji.anchoredPosition;
            _idleChestBaseScale = guaji.localScale;
            _idleChestBaseCaptured = true;
        }

        // 还原分支：标准 9:16 / 关开关 → 回预制体基准（主人手摆的 ap.y=-159.3 / localScale=1）。
        // 【12-20「再往下10」】基准位再下移 IDLE_CHEST_DOWN_SHIFT，标准屏同样生效。
        if (!EnableAdventureUiFit || !UiLayoutStretch.IsThinnerScreen())
        {
            Vector2 restoredAp = new Vector2(_idleChestBaseAp.x, _idleChestBaseAp.y - IDLE_CHEST_DOWN_SHIFT);
            if (guaji.anchoredPosition != restoredAp)
                guaji.anchoredPosition = restoredAp;
            if (guaji.localScale != _idleChestBaseScale)
                guaji.localScale = _idleChestBaseScale;
            return;
        }
        if (detail == null) return;

        // 【2026-12-20「宝箱太小了」】瘦屏放大：直接乘基准 scale，幂等（每次从基准重算，不累积）。
        // 放大改变底边世界 y（pivot.y=0，向上长），所以下面必须重新量世界角点再定位。
        var targetScale = _idleChestBaseScale * IDLE_CHEST_TALL_SCALE;
        if (guaji.localScale != targetScale)
            guaji.localScale = targetScale;

        Canvas.ForceUpdateCanvases();
        var gc = new Vector3[4];
        guaji.GetWorldCorners(gc);
        float chestBottomY = gc[0].y;              // 左下角 y = 宝箱底边（pivot.y=0）
        var dc = new Vector3[4];
        detail.GetWorldCorners(dc);
        float panelTopY = dc[1].y;                 // 左上角 y = 面板视觉顶边
        float parentScaleY = guaji.parent != null ? guaji.parent.lossyScale.y : 1f;
        if (Mathf.Abs(parentScaleY) < 0.0001f) return;

        // 【2026-12-20「位置也可以再往下」】由单向收敛改为双向：目标位 = 面板顶 + 间隙 − 下移量。
        // 向上抬或向下落都收敛到这条线，到位即 0（幂等）；【「再往下10」】间隙 8px 再减 10px 下移。
        float gapWorld = (IDLE_CHEST_PANEL_GAP - IDLE_CHEST_DOWN_SHIFT) * parentScaleY;
        float deltaWorld = (panelTopY + gapWorld) - chestBottomY;
        if (Mathf.Abs(deltaWorld) < 0.01f) return;
        float deltaLocal = deltaWorld / parentScaleY;
        guaji.anchoredPosition = new Vector2(guaji.anchoredPosition.x, guaji.anchoredPosition.y + deltaLocal);
    }

    /// <summary>
    /// DetailPanel 视觉顶边（父级坐标，bottom-origin）：整块等比缩放后 = 底距 + 未缩放高 × 面板倍率。
    /// 地图带 / 主列 / 滑动视口都要拿它当「面板上沿」，否则面板一整块缩放就会压到它们。
    /// </summary>
    static float DetailVisualTopInParent(RectTransform detail)
    {
        float sy = detail.localScale.y > 0f ? detail.localScale.y : 1f;
        return detail.offsetMin.y + (detail.offsetMax.y - detail.offsetMin.y) * sy;
    }
    // ────────────────────────────────────────────────────
    // 无限页关卡列重排（2026-10-24 主人「无限裂隙节点有点偏下了 要和主线一样的」）：
    // 槽位（名字「数字-数字」，与主线槽位识别同款口径）基准首触记录；Fit 每次从主线 ysRoot 现算；
    // 标准屏/关开关由 RestoreRiftColumnFit 还原。
    // ────────────────────────────────────────────────────

    /// <summary>无限/关卡 已重排过的槽位（还原用）。</summary>
    readonly List<RectTransform> _riftFitSlots = new List<RectTransform>();
    /// <summary>对应槽位的预制体基准 anchoredPosition。</summary>
    readonly List<Vector2> _riftSlotBasePos = new List<Vector2>();

    /// <summary>收集容器下名字形如「数字-数字」的槽位，按当前 y 升序（底→顶）。</summary>
    static List<RectTransform> CollectNumberedSlots(RectTransform container)
    {
        var list = new List<RectTransform>();
        for (int i = 0; i < container.childCount; i++)
        {
            if (container.GetChild(i) is RectTransform rt
                && System.Text.RegularExpressions.Regex.IsMatch(rt.name, @"^\d+-\d+$"))
                list.Add(rt);
        }
        list.Sort((a, b) => a.anchoredPosition.y.CompareTo(b.anchoredPosition.y));
        return list;
    }

    /// <summary>槽位基准首触记录（节点集变化才重记；正常一次记录后不再变）。</summary>
    void EnsureRiftSlotBase(List<RectTransform> slots)
    {
        if (_riftFitSlots.Count == slots.Count)
        {
            bool same = true;
            for (int i = 0; i < slots.Count; i++)
            {
                if (_riftFitSlots[i] != slots[i]) { same = false; break; }
            }
            if (same) return;
        }
        _riftFitSlots.Clear();
        _riftSlotBasePos.Clear();
        for (int i = 0; i < slots.Count; i++)
        {
            _riftFitSlots.Add(slots[i]);
            _riftSlotBasePos.Add(slots[i].anchoredPosition);
        }
    }

    /// <summary>无限页关卡列重排回退：槽位回预制体位（没处理过则 no-op）。</summary>
    void RestoreRiftColumnFit()
    {
        for (int i = 0; i < _riftFitSlots.Count; i++)
        {
            var s = _riftFitSlots[i];
            if (s != null) s.anchoredPosition = _riftSlotBasePos[i];
        }
        _riftFitSlots.Clear();
        _riftSlotBasePos.Clear();
    }
}
