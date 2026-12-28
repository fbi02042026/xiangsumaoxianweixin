using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 技能弹窗主面板布局（2026-12-28 主人拍板）：
///   ① 技能框加大（500×420 → 500×600），技能格固定 3 列 3 行（110×110 / 间距 10×40）整体下移，
///      第一行不再压标题条、最后一行不再溢出面板底边（旧版瘦屏还会被压成 5×2 小图标）；
///   ② 去掉底部技能介绍（DescText）与「确定」按钮（CloseButton），
///      点技能改为弹技能信息框（见 SkillSelectUI.InfoPopup.cs）；
///   ③ 点击空白（暗底 Dim / 面板空白处）关闭弹窗。
/// 只改运行时实例、幂等可重复调用，不改预制体手摆值（铁律 3）。
/// </summary>
public partial class SkillSelectUI
{
    const float PanelW = 500f;
    /// <summary>
    /// 【2026-12-28 主人「上下的高度可以再高点 下面没有空隙快出框了」】540 → 600，
    /// 只加高面板（九宫格底图自动延展），技能网格位置 / 间距 / 格子尺寸一律不动：
    /// 标题条按 PanelH*0.5 自动跟随上移，网格中心仍相对面板中心下移 12，
    /// 上下各多出约 30px 空隙，最后一排技能名不再贴底边金框。
    /// </summary>
    const float PanelH = 600f;
    /// <summary>标题条中心离面板顶边的偏移：保持旧版「顶出面板上沿 17.2」的视觉（旧 210-22.8=187.2）。</summary>
    const float BannerTopProtrude = 17.2f;
    const float BannerH = 80f;

    const float SkillsW = 450.7f;
    /// <summary>3 行 × 110 + 2 × 40 = 410，正好容下 9 格。</summary>
    const float SkillsH = 410f;
    /// <summary>技能区中心相对面板中心下移 12：上离标题条 25px、下离面板底 25px，九宫格金边不压字。</summary>
    const float SkillsY = -12f;
    const float GridCell = 110f;
    const float GridSpacingX = 10f;
    const float GridSpacingY = 40f;
    const int GridColumns = 3;

    void ApplyPanelLayout()
    {
        var panel = transform.Find("Panel") as RectTransform;
        if (panel == null) return;

        // ① 面板加大（九宫格底图自动延展），标题条跟着顶边位置重算。
        panel.sizeDelta = new Vector2(PanelW, PanelH);
        var banner = panel.Find("biaotou") as RectTransform;
        if (banner != null)
            banner.anchoredPosition = new Vector2(banner.anchoredPosition.x,
                PanelH * 0.5f - BannerH * 0.5f + BannerTopProtrude);

        // ② 去掉底部介绍与「确定」键（技能介绍/上阵下阵改在技能信息框里）。
        var desc = panel.Find("DescText");
        if (desc != null) desc.gameObject.SetActive(false);
        var close = panel.Find("CloseButton");
        if (close != null) close.gameObject.SetActive(false);

        // ③ 技能网格固定 3 列 × 3 行、整块下移。
        var skills = panel.Find("Skills") as RectTransform;
        if (skills != null)
        {
            skills.anchorMin = new Vector2(0.5f, 0.5f);
            skills.anchorMax = new Vector2(0.5f, 0.5f);
            skills.pivot = new Vector2(0.5f, 0.5f);
            skills.sizeDelta = new Vector2(SkillsW, SkillsH);
            skills.anchoredPosition = new Vector2(0f, SkillsY);
            var grid = skills.GetComponent<GridLayoutGroup>();
            if (grid != null)
            {
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = GridColumns;
                grid.cellSize = new Vector2(GridCell, GridCell);
                grid.spacing = new Vector2(GridSpacingX, GridSpacingY);
                grid.childAlignment = TextAnchor.UpperCenter;
                grid.padding = new RectOffset(0, 0, 0, 0);
            }
        }

        // ④ 点空白关闭。
        WireBlankDismiss(panel);
    }

    /// <summary>暗底 Dim 与面板空白处点击 = 关闭（「确定」键已去掉，唯一关闭方式是点空白）。</summary>
    void WireBlankDismiss(RectTransform panel)
    {
        var dim = transform.Find("Dim") as RectTransform;
        if (dim != null)
        {
            var img = dim.GetComponent<Image>();
            if (img == null) img = dim.gameObject.AddComponent<Image>();
            img.raycastTarget = true;
            var btn = dim.GetComponent<Button>();
            if (btn == null) btn = dim.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = img;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(Hide);
        }

        var pImg = panel.GetComponent<Image>();
        if (pImg != null) pImg.raycastTarget = true;   // 面板本身要挡住点击，不能穿到 Dim
        var pBtn = panel.GetComponent<Button>();
        if (pBtn == null) pBtn = panel.gameObject.AddComponent<Button>();
        pBtn.transition = Selectable.Transition.None;
        pBtn.targetGraphic = pImg;
        pBtn.onClick.RemoveAllListeners();
        pBtn.onClick.AddListener(Hide);
    }
}
