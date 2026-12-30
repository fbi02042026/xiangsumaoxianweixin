using System.Collections;
using UnityEngine;

/// <summary>
/// 【2026-12-30】非战斗弹窗统一入场动效：根 CanvasGroup 淡入（0.12s）+ 内容面板 0.94→1 轻弹（0.16s，unscaled）。
/// 只动 CanvasGroup.alpha 与内容面板 localScale，不缩放整个 Canvas 根（黑幕不会跟着缩露边），不改任何布局锚点。
/// 由各弹窗 Show/Open 显式调用 <see cref="Play"/>；未找到命名面板时自动降级为只淡入。
/// </summary>
public sealed class UiPopupIntro : MonoBehaviour
{
    const float FadeDur = 0.12f;
    const float ScaleDur = 0.16f;
    const float FromScale = 0.94f;

    CanvasGroup _group;
    Coroutine _co;
    Transform _scaled;
    Vector3 _baseScale = Vector3.one;

    public static void Play(GameObject root, Transform content = null)
    {
        if (root == null) return;
        var intro = root.GetComponent<UiPopupIntro>();
        if (intro == null) intro = root.AddComponent<UiPopupIntro>();
        intro.Run(content);
    }

    void Run(Transform content)
    {
        if (_co != null)
        {
            StopCoroutine(_co);
            _co = null;
        }
        RestoreScaled();

        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();

        Transform target = content != null ? content : FindContentPanel();
        if (target != null)
        {
            _scaled = target;
            _baseScale = target.localScale;
            target.localScale = _baseScale * FromScale;
        }

        _group.alpha = 0f;
        _co = StartCoroutine(CoPlay());
    }

    IEnumerator CoPlay()
    {
        float t = 0f;
        while (t < FadeDur)
        {
            t += Time.unscaledDeltaTime;
            if (_group != null) _group.alpha = Mathf.Clamp01(t / FadeDur);
            yield return null;
        }
        if (_group != null) _group.alpha = 1f;

        if (_scaled != null)
        {
            t = 0f;
            Vector3 from = _baseScale * FromScale;
            while (t < ScaleDur)
            {
                if (_scaled == null) break;
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / ScaleDur);
                float e = 1f - (1f - u) * (1f - u) * (1f - u);
                _scaled.localScale = Vector3.LerpUnclamped(from, _baseScale, e);
                yield return null;
            }
            if (_scaled != null) _scaled.localScale = _baseScale;
        }
        _scaled = null;
        _co = null;
    }

    void RestoreScaled()
    {
        if (_scaled != null) _scaled.localScale = _baseScale;
        _scaled = null;
    }

    /// <summary>优先取直接子节点里命名像内容面板、且不是铺满全屏的节点；找不到返回 null（只淡入）。</summary>
    Transform FindContentPanel()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform c = transform.GetChild(i);
            if (c == null || !c.gameObject.activeSelf) continue;
            string n = c.name.ToLowerInvariant();
            if (n.Contains("dim") || n.Contains("mask") || n.Contains("bg") || n.Contains("backdrop")) continue;
            if (!(n.Contains("panel") || n.Contains("content") || n.Contains("window")
                  || n.Contains("dialog") || n.Contains("box") || n.Contains("frame"))) continue;
            var rt = c as RectTransform;
            if (rt == null) continue;
            bool stretched = rt.anchorMin.x <= 0.01f && rt.anchorMax.x >= 0.99f
                             && rt.anchorMin.y <= 0.01f && rt.anchorMax.y >= 0.99f;
            if (!stretched) return c;
        }
        return null;
    }

    void OnDisable()
    {
        if (_co != null) { StopCoroutine(_co); _co = null; }
        RestoreScaled();
        if (_group != null) _group.alpha = 1f;
    }
}
