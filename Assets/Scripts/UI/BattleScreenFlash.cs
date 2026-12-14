using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>战斗全屏闪白/闪红，用于教程「下一波来袭」等提示。</summary>
public static class BattleScreenFlash
{
    static CanvasGroup _group;

    public static IEnumerator Play(Color color, float holdSeconds = 0.22f, float fadeSeconds = 0.35f)
    {
        EnsureFlashCanvas();
        if (_group == null) yield break;

        var img = _group.GetComponent<Image>();
        if (img != null) img.color = color;

        _group.alpha = 0f;
        _group.gameObject.SetActive(true);

        // 2026-09-27 主人反馈「全屏红色闪屏效果不对」：
        // 根因是**浓度被乘了两次** —— img.color 里已经带了 alpha（如 0.55），
        // CanvasGroup.alpha 又乘一遍同样的值 → 实际只有 0.55×0.55≈0.30，比配置淡得多。
        // 现在浓度**只由 img.color.a 表达**，CanvasGroup 只做 0→1→0 的开关，不再重复缩放。
        float t = 0f;
        while (t < holdSeconds)
        {
            t += Time.unscaledDeltaTime;
            _group.alpha = Mathf.Lerp(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.05f, holdSeconds * 0.5f)));
            yield return null;
        }
        _group.alpha = 1f;

        t = 0f;
        while (t < fadeSeconds)
        {
            t += Time.unscaledDeltaTime;
            _group.alpha = 1f - Mathf.Clamp01(t / fadeSeconds);
            yield return null;
        }
        _group.alpha = 0f;
        _group.gameObject.SetActive(false);
    }

    static void EnsureFlashCanvas()
    {
        if (_group != null) return;

        var go = new GameObject("BattleScreenFlash");
        Object.DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.FullscreenFx);

        var scaler = go.GetComponent<CanvasScaler>();
        if (scaler != null)
            // fit-exempt: 全屏盖板恒按宽（铺满整屏，故意不走 ResolveUiMatch）
            scaler.matchWidthOrHeight = 0f;

        _group = go.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        var bg = new GameObject("Flash");
        bg.transform.SetParent(go.transform, false);
        var img = bg.AddComponent<Image>();
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        img.color = new Color(1f, 0.35f, 0.25f, 0.55f);
        go.SetActive(false);
    }
}
