using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆农场界面 · 压扁奖励演出（partial，2026-12-16 17:26 三次改版 · 主人最新口径）。
/// <para>口径：压扁一只带宝箱的史莱姆时，玩家**看不到具体奖励**，只看到「宝箱 +1」从被压扁的史莱姆头顶
/// 向上飘起并淡出（十连：稀有 / 史诗史莱姆必有宝箱，普通史莱姆有几率带宝箱，总数恒为 10 个；
/// 单抽不涉及宝箱，不飘字）。飘字只是演出，不参与结算；真正发奖在全部压扁后统一结算。</para>
/// </summary>
public partial class SlimeFarmDrawUI
{
    readonly List<RectTransform> _chestFloats = new List<RectTransform>();

    /// <summary>「宝箱 +1」上飘距离（像素）。</summary>
    const float ChestFloatRise = 86f;
    /// <summary>「宝箱 +1」上飘总时长（秒，unscaled）。</summary>
    const float ChestFloatTime = 0.95f;

    /// <summary>在史莱姆头顶生成一条「宝箱 +1」上飘飘字（挂在与史莱姆同一个效果图容器里，坐标同系）。</summary>
    void SpawnChestFloat(Vector2 slimePos, float slimeHeight)
    {
        if (_field == null) return;
        Vector2 start = slimePos + new Vector2(0f, slimeHeight * 0.42f + 14f);
        var txt = MakeText(_field, "ChestFloat", "宝箱 +1", 26, TextAnchor.MiddleCenter,
            start, new Vector2(180f, 40f));
        txt.color = new Color(1f, 0.86f, 0.28f, 1f);
        var ol = txt.GetComponent<Outline>();
        if (ol != null)
        {
            ol.effectColor = new Color(0.28f, 0.13f, 0f, 0.95f);
            ol.effectDistance = new Vector2(2f, -2f);
        }
        var cg = txt.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 1f;
        cg.blocksRaycasts = false;
        cg.interactable = false;
        var rt = txt.rectTransform;
        _chestFloats.Add(rt);
        StartCoroutine(CoChestFloat(rt, cg, start));
    }

    /// <summary>点击史莱姆压扁后的奖励飘字（复用上飘淡出动画）。</summary>
    void SpawnSquashFloat(Vector2 slimePos, string text, Color color, int fontSize = 24)
    {
        if (_field == null) return;
        Vector2 start = slimePos + new Vector2(0f, 52f);
        var txt = MakeText(_field, "SquashFloat", text, fontSize, TextAnchor.MiddleCenter,
            start, new Vector2(260f, 40f));
        txt.color = color;
        var ol = txt.GetComponent<Outline>();
        if (ol != null)
        {
            ol.effectColor = new Color(0.20f, 0.10f, 0.02f, 0.95f);
            ol.effectDistance = new Vector2(2f, -2f);
        }
        var cg = txt.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 1f;
        cg.blocksRaycasts = false;
        cg.interactable = false;
        var rt = txt.rectTransform;
        _chestFloats.Add(rt);
        StartCoroutine(CoChestFloat(rt, cg, start));
    }

    IEnumerator CoChestFloat(RectTransform rt, CanvasGroup cg, Vector2 start)
    {
        float t = 0f;
        while (t < ChestFloatTime)
        {
            if (rt == null) yield break;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / ChestFloatTime);
            // 上飘：先快后慢（ease-out）
            float rise = 1f - (1f - k) * (1f - k);
            rt.anchoredPosition = start + new Vector2(0f, ChestFloatRise * rise);
            // 前 18% 弹出放大（0.6 → 1.15），随后回落 1.0；末段 38% 淡出
            float pop = k < 0.18f
                ? Mathf.Lerp(0.6f, 1.15f, k / 0.18f)
                : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((k - 0.18f) / 0.22f));
            rt.localScale = Vector3.one * pop;
            if (cg != null) cg.alpha = k < 0.62f ? 1f : Mathf.Clamp01(1f - (k - 0.62f) / 0.38f);
            yield return null;
        }
        if (rt != null)
        {
            _chestFloats.Remove(rt);
            Destroy(rt.gameObject);
        }
    }

    void ClearChestFloats()
    {
        for (int i = 0; i < _chestFloats.Count; i++)
        {
            if (_chestFloats[i] != null) Destroy(_chestFloats[i].gameObject);
        }
        _chestFloats.Clear();
    }
}
