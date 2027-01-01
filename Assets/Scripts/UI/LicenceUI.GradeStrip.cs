using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 考核执照弹窗 — 顶部档位条（LicenceUI 的 partial，单一职责：等宽槽位 + 选中态边框 + 箭头）。
/// <para>预制体：GradeRow(ScrollRect) → Viewport(Mask) → Content 横排 GradeD..GradeS（原摆位 120 宽、间距 120）。
/// 本文件不改 prefab 文件，只在运行时把现存的 5 个档位重排进 VisibleSlots 个等宽槽位（槽宽 = 视口宽 / VisibleSlots），
/// 窗口外的档位 SetActive(false) 收起。</para>
/// <para>【2027-01-01 三格窗口 → 2027-01-02 改五格】主人 2027-01-02 反馈「没有展示全」：五档徽章必须一屏全显，
/// VisibleSlots = 5（= DisplayOrder.Length）→ 窗口起档恒为 0、不再左移，D~S 全显；槽宽 660/5=132、徽章 120 恰好放下。
/// 窗口逻辑保留：若以后档位变多（> VisibleSlots）自动回落到「打过一档左移一格」的旧行为。</para>
/// <para>缺节点 / 缺材质球一律 LogError，不兜底（AGENTS.md §4）。</para>
/// </summary>
public partial class LicenceUI
{
    const string GradeContentPath = "Panel/GradeRow/Viewport/Content";

    /// <summary>一屏可见档位数（2027-01-02 主人「没有展示全」：五档 D C B A S 全显，不再三格窗口）。</summary>
    const int VisibleSlots = 5;

    ScrollRect _strip;
    RectTransform _stripContent;
    RectTransform _stripPointer;
    Material _borderMat;
    bool _stripLaidOut;
    float _slotWidth;

    /// <summary>绑滑动列表节点；从当前档 Grade 上取边框材质球（主人摆的，代码不造）。</summary>
    bool BindGradeStrip()
    {
        var row = Find<ScrollRect>("Panel/GradeRow");
        _stripContent = Find<RectTransform>(GradeContentPath);
        _stripPointer = Find<RectTransform>(GradeContentPath + "/Pointer");
        if (row == null || _stripContent == null || _stripPointer == null) return false;

        _strip = row;
        var first = Find<Image>(GradeContentPath + "/Grade" + DisplayOrder[0]);
        if (first == null) return false;
        _borderMat = first.material;   // 预制体已挂「btn11_外描边」，取其真值
        if (_borderMat == null)
            Debug.LogError("[Licence] 当前档徽章没有边框材质球（外描边），选中态不显示（不兜底）");
        return true;
    }

    /// <summary>视口宽度（prefab 里 Viewport 左右拉伸，rect.width 即 GradeRow 宽）。</summary>
    float StripViewportWidth()
    {
        float w = _strip.viewport != null ? _strip.viewport.rect.width : 0f;
        if (w <= 0f && _strip.transform is RectTransform rt) w = rt.rect.width;
        return w;
    }

    /// <summary>
    /// 一次性排版：按视口宽切 3 个等宽槽位；档位位置完全由窗口起档决定，
    /// 关掉 ScrollRect 横纵向滚动（防手拖把档位移离槽位），Content 拉回原点。
    /// </summary>
    void EnsureStripLayout()
    {
        if (_stripLaidOut || _gradeIcons == null || _gradeIcons.Length == 0) return;
        float viewportW = StripViewportWidth();
        if (viewportW <= 0f)
        {
            Debug.LogError("[Licence] GradeRow 视口宽度为 0，档位条无法排版（不兜底）");
            return;
        }
        _slotWidth = viewportW / VisibleSlots;
        _strip.horizontal = false;
        _strip.vertical = false;
        _strip.velocity = Vector2.zero;
        _stripContent.anchoredPosition = new Vector2(0f, _stripContent.anchoredPosition.y);
        _stripLaidOut = true;
    }

    /// <summary>槽位中心 X（Content 左缘为 0，槽 0 最左、槽 VisibleSlots-1 最右）。</summary>
    float SlotCenterX(int slot) => _slotWidth * (slot + 0.5f);

    /// <summary>
    /// 窗口起始档（展示序列下标）：当前拥有档占最左格；封顶后窗口停在末三档不再左移。
    /// 未取得执照（-1）按 D 档算，第一档始终在最左边。
    /// </summary>
    int StripWindowStart()
    {
        int cur = LicenceSystem.Current;
        int curDisplay = cur < 0 ? 0 : FindGradeIndex(LicenceDefs.Of(cur).Id);
        int maxStart = Mathf.Max(0, DisplayOrder.Length - VisibleSlots);
        return Mathf.Clamp(curDisplay, 0, maxStart);
    }

    /// <summary>选中档：边框材质只挂该档，其余清空；按进度排窗口、高亮档位与箭头跟随。</summary>
    /// <param name="tableIdx">LicenceDefs 表下标（0=D … 4=S），非展示序列索引。</param>
    void SelectGrade(int tableIdx)
    {
        if (_strip == null || _stripContent == null) return;
        tableIdx = Mathf.Clamp(tableIdx, 0, LicenceDefs.Count - 1);
        int displayIdx = FindGradeIndex(LicenceDefs.Of(tableIdx).Id);
        int start = StripWindowStart();

        for (int i = 0; i < DisplayOrder.Length; i++)
        {
            var img = _gradeIcons[i];
            if (img == null) continue;
            bool isCur = i == displayIdx;
            img.material = isCur ? _borderMat : null;
            img.color = isCur ? Color.white : new Color(0.72f, 0.72f, 0.72f, 1f);
        }

        EnsureStripLayout();
        if (!_stripLaidOut) return;

        for (int i = 0; i < DisplayOrder.Length; i++)
        {
            var img = _gradeIcons[i];
            if (img == null) continue;
            int slot = i - start;
            bool inWindow = slot >= 0 && slot < VisibleSlots;
            if (img.gameObject.activeSelf != inWindow) img.gameObject.SetActive(inWindow);
            if (!inWindow) continue;
            var p = img.rectTransform.anchoredPosition;
            p.x = SlotCenterX(slot);
            img.rectTransform.anchoredPosition = p;
        }

        // 箭头：指向选中档；选中档不在窗口内（预览到已移出左侧的旧档）时指最左格，不乱飘
        int selSlot = displayIdx - start;
        if (selSlot < 0 || selSlot >= VisibleSlots) selSlot = 0;
        float baseY = _gradeIcons[start] != null ? _gradeIcons[start].rectTransform.anchoredPosition.y : 0f;
        _stripPointer.anchoredPosition = new Vector2(SlotCenterX(selSlot) - 2f, baseY - 48f);
    }
}
