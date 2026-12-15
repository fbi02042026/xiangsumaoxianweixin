using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 考核执照弹窗 — 横向等级列表（LicenceUI 的 partial，单一职责：滑动列表 + 选中态边框）。
/// <para>预制体：GradeRow 上挂 ScrollRect，Viewport(RectMask2D) → Content 横向排列 E F D C B A S 七个 Grade。
/// 本文件不改预制体尺寸/排版，只做：按 LicenceSystem.Current 把 Content 滑到当前档，
/// 给当前档 Image 挂外描边材质球（其余档清掉），把 Pointer 箭头移到当前档下方。</para>
/// <para>缺节点 / 缺材质球一律 LogError，不兜底（AGENTS.md §4）。</para>
/// </summary>
public partial class LicenceUI
{
    const string GradeContentPath = "Panel/GradeRow/Viewport/Content";

    ScrollRect _strip;
    RectTransform _stripContent;
    RectTransform _stripPointer;
    Material _borderMat;

    /// <summary>
    /// 【2026-12-15 修等级图标错位 / 重叠】预制体实测：Viewport 宽 660、Content 宽 840，
    /// 可滚动量只有 180px，而 7 个图标中心跨 60→780（720px）、间距 120px。
    /// 旧代码用 <c>tableIdx/(Count-1)</c> 当 normalized，每档只滑 30px（还用错表下标，F/E 对调），
    /// 目标档根本对不到位、图标挤在一起。这里运行时补足 Content 可滚动量并给左侧加半屏 padding，
    /// 让每档都能真正滑到视口正中。<b>只改运行时实例，不动 prefab 文件。</b>
    /// </summary>
    bool _stripPadded;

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

    /// <summary>一次性补足可滚动范围：左侧加半屏 padding，Content 宽度加到最右档也能居中。</summary>
    void EnsureStripRange()
    {
        if (_stripPadded || _gradeIcons == null || _gradeIcons.Length == 0) return;
        float viewportW = StripViewportWidth();
        if (viewportW <= 0f)
        {
            Debug.LogError("[Licence] GradeRow 视口宽度为 0，等级条无法定位（不兜底）");
            return;
        }

        float firstX = _gradeIcons[0].rectTransform.anchoredPosition.x;
        float lastX = _gradeIcons[_gradeIcons.Length - 1].rectTransform.anchoredPosition.x;
        float padLeft = viewportW * 0.5f - firstX;   // 首档中心 → 视口中心
        for (int i = 0; i < _gradeIcons.Length; i++)
        {
            var rt = _gradeIcons[i].rectTransform;
            var p = rt.anchoredPosition;
            p.x += padLeft;
            rt.anchoredPosition = p;
        }

        // 最右档居中需要 Content 左移 (lastX + padLeft - 视口半宽)；再加 1/4 屏余量
        float needW = viewportW + (lastX + padLeft - viewportW * 0.5f) + viewportW * 0.25f;
        var sd = _stripContent.sizeDelta;
        if (sd.x < needW) sd.x = needW;
        _stripContent.sizeDelta = sd;
        _stripPadded = true;
    }

    /// <summary>选中档：边框材质只挂该档，其余清空；Content 滑到该档正中；箭头跟随。</summary>
    /// <param name="tableIdx">LicenceDefs 表下标（0=F … 6=S），非展示序列索引。</param>
    void SelectGrade(int tableIdx)
    {
        if (_strip == null || _stripContent == null) return;
        tableIdx = Mathf.Clamp(tableIdx, 0, LicenceDefs.Count - 1);
        EnsureStripRange();

        int displayIdx = FindGradeIndex(LicenceDefs.Of(tableIdx).Id);
        for (int i = 0; i < DisplayOrder.Length; i++)
        {
            var img = _gradeIcons[i];
            if (img == null) continue;
            bool isCur = i == displayIdx;
            img.material = isCur ? _borderMat : null;
            img.color = isCur ? Color.white : new Color(0.72f, 0.72f, 0.72f, 1f);
        }

        var target = _gradeIcons[displayIdx];
        if (target != null)
        {
            var p = target.rectTransform.anchoredPosition;
            _stripPointer.anchoredPosition = new Vector2(p.x - 2f, p.y - 48f);

            // 先停惯性再定位：点击切档 / Refresh 重入不残留上次滑动速度
            _strip.velocity = Vector2.zero;
            float viewportW = StripViewportWidth();
            float range = Mathf.Max(1f, _stripContent.sizeDelta.x - viewportW);
            // 目标图标中心对准视口中心：Content 需左移 (centerX - viewportW/2)
            float shift = Mathf.Max(0f, p.x - viewportW * 0.5f);
            _strip.horizontalNormalizedPosition = Mathf.Clamp01(shift / range);
        }
    }
}
