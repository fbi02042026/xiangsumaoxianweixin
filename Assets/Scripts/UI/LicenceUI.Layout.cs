using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 考核执照弹窗 — 可读性与自适应（LicenceUI 的 partial，单一职责：字号/关闭按钮放大 + 面板按屏幕缩放居中）。
/// <para>【2027-01-02 主人反馈】信息字太小、边框太大、关闭按钮太小、界面没有自适应：
/// 本文件只在运行时改实例的 fontSize / sizeDelta / anchoredPosition / localScale，不改 prefab 文件。</para>
/// <para>屏幕自适应口径：按视觉外包（外框 Frame 760 + 底部装饰 zhuangshi 806 → 取 806×720）与屏幕逻辑尺寸
/// 求等比缩放（宽留 4% 余量、高留 8%），并把外包视觉中心（原本偏下 77）挪回屏幕正中。</para>
/// </summary>
public partial class LicenceUI
{
    const float ArtBoundsWidth = 806f;
    const float ArtBoundsHeight = 720f;
    const float ArtBoundsCenterY = -77f;   // 外包视觉中心相对 Panel 中心（顶 +283 / 底 -437）

    /// <summary>打开时按屏幕逻辑尺寸等比缩放面板并居中（Show 在 Refresh 之后调用）。</summary>
    public void FitPopupToScreen()
    {
        if (_panel == null) return;
        var rootRt = transform as RectTransform;
        if (rootRt == null) return;
        Canvas.ForceUpdateCanvases();   // 保证 CanvasScaler 已算出根 rect 尺寸
        float sw = rootRt.rect.width;
        float sh = rootRt.rect.height;
        if (sw <= 0f || sh <= 0f)
        {
            Debug.LogError("[Licence] 根画布尺寸为 0，弹窗自适应跳过（不兜底）");
            return;
        }
        float scale = Mathf.Min(1f, Mathf.Min(sw * 0.96f / ArtBoundsWidth, sh * 0.92f / ArtBoundsHeight));
        _panel.localScale = new Vector3(scale, scale, 1f);
        _panel.anchoredPosition = new Vector2(0f, -ArtBoundsCenterY * scale);
    }

    /// <summary>打开弹窗时统一放大文字与关闭按钮（运行时改，不动 prefab）。</summary>
    void ApplyLayoutTweaks()
    {
        // 关闭按钮 80 → 108，位置略收进边框内
        if (_closeX != null && _closeX.transform is RectTransform closeRt)
        {
            closeRt.sizeDelta = new Vector2(108f, 108f);
            closeRt.anchoredPosition = new Vector2(320f, 236f);
        }

        // 卡片标题行 / 副标题
        StyleText(_gradeName, 46, new Vector2(300f, 56f), new Vector2(28f, 151f));
        // 副标题现在显示该档自身人设一句话（最长 16 字），字号 24、文本框加宽防溢出卡外
        StyleText(_gradeSub, 24, new Vector2(480f, 40f), new Vector2(28f, 106f));

        // 栏目标题
        var reqTitle = Find<Text>("Panel/Card/ReqTitle");
        var rewardTitle = Find<Text>("Panel/Card/RewardTitle");
        StyleText(reqTitle, 32, new Vector2(160f, 40f), new Vector2(-158f, 25f));
        StyleText(rewardTitle, 32, new Vector2(160f, 40f), new Vector2(192.4f, 25f));

        // 三行要求：Label 加宽左移（解锁等级 · 35 级 不再挤），Value 保持右侧小字
        for (int i = 0; i < 3; i++)
        {
            StyleText(_reqLabels[i], 30, new Vector2(270f, 40f), new Vector2(-15f, 0f));
            StyleText(_reqValues[i], 28, new Vector2(90f, 40f), new Vector2(122f, 0f));
        }

        // 考核按钮文字
        StyleText(_examLabel, 34, new Vector2(170f, 72f), Vector2.zero);
    }

    /// <summary>改字号 / 尺寸 / 位置（传 Vector2.zero 以外都生效；字号 ≤0 跳过）。</summary>
    static void StyleText(Text t, int fontSize, Vector2 size, Vector2 pos)
    {
        if (t == null) return;
        if (fontSize > 0) t.fontSize = fontSize;
        var rt = t.rectTransform;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
    }
}
