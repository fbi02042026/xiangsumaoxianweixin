using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-31 主人拍板】压扁上瘾向玩法的界面与状态（纯单机）：
/// 幸运条（连续未出暴击累积，满值下一只必出暴击）。
/// 【2026-12-31】连击倍率玩法已按主人要求删除。
/// </summary>
public partial class SlimeFarmDrawUI
{
    RectTransform _luckyFill;
    Text _luckyText;

    // 【2026-12-31】字号放大后条子跟着加高、整体下移避开诱饵标签
    const float LuckyBarW = 176f;
    const float LuckyBarH = 32f;

    void BuildSquashMeters()
    {
        // 幸运条（农场左上角诱饵文字下方）
        var bgGo = new GameObject("LuckyBar", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(_panel, false);
        var bgRt = (RectTransform)bgGo.transform;
        bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
        bgRt.pivot = new Vector2(0.5f, 0.5f);
        bgRt.sizeDelta = new Vector2(LuckyBarW, LuckyBarH);
        bgRt.anchoredPosition = new Vector2(-258f, 330f);
        var bgImg = bgGo.GetComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0.55f);
        bgImg.raycastTarget = false;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(bgGo.transform, false);
        _luckyFill = (RectTransform)fillGo.transform;
        _luckyFill.anchorMin = _luckyFill.anchorMax = new Vector2(0f, 0.5f);
        _luckyFill.pivot = new Vector2(0f, 0.5f);
        _luckyFill.sizeDelta = new Vector2(0f, LuckyBarH - 4f);
        _luckyFill.anchoredPosition = new Vector2(2f, 0f);
        var fillImg = fillGo.GetComponent<Image>();
        fillImg.color = new Color(1f, 0.78f, 0.25f, 1f);
        fillImg.raycastTarget = false;

        _luckyText = MakeText(bgGo.transform, "LuckyText", "幸运 0/" + TownDrawDefs.SquashLuckyMax, 20,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(LuckyBarW, LuckyBarH));
        _luckyText.color = new Color(1f, 0.96f, 0.82f, 1f);
        _luckyText.raycastTarget = false;
    }

    /// <summary>压扁出暴击 / 大奖重置幸运；普通奖励幸运 +1（封顶 SquashLuckyMax）。</summary>
    void AddSquashLuckyPoint(bool crit)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.farmLuckyPoints = crit
            ? 0
            : Mathf.Min(TownDrawDefs.SquashLuckyMax, Mathf.Max(0, data.farmLuckyPoints) + 1);
    }

    void RefreshSquashMeters()
    {
        var data = SaveSystem.Instance?.Data;
        int lucky = data != null ? Mathf.Clamp(data.farmLuckyPoints, 0, TownDrawDefs.SquashLuckyMax) : 0;
        bool full = lucky >= TownDrawDefs.SquashLuckyMax;

        if (_luckyFill != null)
        {
            float ratio = TownDrawDefs.SquashLuckyMax > 0 ? (float)lucky / TownDrawDefs.SquashLuckyMax : 0f;
            _luckyFill.sizeDelta = new Vector2((LuckyBarW - 4f) * ratio, LuckyBarH - 4f);
            var img = _luckyFill.GetComponent<Image>();
            if (img != null) img.color = full ? new Color(1f, 0.45f, 0.15f, 1f) : new Color(1f, 0.78f, 0.25f, 1f);
        }
        if (_luckyText != null)
            _luckyText.text = "幸运 " + lucky + "/" + TownDrawDefs.SquashLuckyMax + (full ? " 必出" : "");
    }
}
