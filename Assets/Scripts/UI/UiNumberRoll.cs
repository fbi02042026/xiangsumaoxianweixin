using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 【2026-12-30】数字滚动：0→目标值（EaseOutCubic，unscaled 计时）。
/// host 为空/未激活/时长≤0 时直接写终值，不丢结果。
/// </summary>
public static class UiNumberRoll
{
    public static void Play(MonoBehaviour host, int target, Action<int> apply, float duration = 0.32f)
    {
        if (apply == null) return;
        if (host == null || !host.isActiveAndEnabled || duration <= 0f)
        {
            apply(target);
            return;
        }
        host.StartCoroutine(CoRoll(target, apply, duration));
    }

    static IEnumerator CoRoll(int target, Action<int> apply, float duration)
    {
        float t = 0f;
        int last = int.MinValue;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duration);
            float e = 1f - (1f - u) * (1f - u) * (1f - u);
            int v = Mathf.RoundToInt(Mathf.LerpUnclamped(0f, target, e));
            if (v != last)
            {
                last = v;
                apply(v);
            }
            yield return null;
        }
        apply(target);
    }
}
