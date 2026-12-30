using System.Collections;
using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-30】滑动列表入场错峰：前若干可见项逐个延迟淡入 + 轻微上滑（纵向列表）/右滑（横向列表）。
/// 挂在 ScrollRect.Content 节点上运行（运行时添加，不改预制体）；只动 CanvasGroup.alpha 与 anchoredPosition，
/// 结束时还原；后面的长列表项保持原样不动。列表重建/弹窗关闭时 StopAndRestore 防止残留透明或偏移。
/// </summary>
public sealed class UiListStagger : MonoBehaviour
{
    const int MaxStaggerItems = 12;
    const float DefaultStep = 0.028f;
    const float DefaultDuration = 0.22f;
    const float DefaultOffsetPx = 16f;
    // 单帧步进封顶：打开界面那一帧常因建卡/加载立绘/铺字体耗时几百毫秒，
    // 若把那一帧的 unscaledDeltaTime 整段计进动画进度，整段动效会被一帧直接跳完（表现为「没有动效」）。
    const float MaxFrameStep = 0.05f;

    sealed class ItemState
    {
        public RectTransform rt;
        public CanvasGroup cg;
        public Vector2 basePos;
        public Vector2 delta;
        public float delay;
        public float targetAlpha;
    }

    readonly List<ItemState> _items = new List<ItemState>();
    Coroutine _co;
    Func<Transform, bool> _filter;

    /// <summary>
    /// 播放入场错峰。<paramref name="filter"/> 可选：返回 false 的 child 跳过不动（用于只动卡、不动段头）。
    /// </summary>
    public static void Play(MonoBehaviour host, RectTransform content,
        float step = DefaultStep, float duration = DefaultDuration, float offsetPx = DefaultOffsetPx,
        Func<Transform, bool> filter = null)
    {
        if (content == null) return;
        if (host == null || !host.isActiveAndEnabled) return;
        var runner = content.GetComponent<UiListStagger>();
        if (runner == null) runner = content.gameObject.AddComponent<UiListStagger>();
        runner._filter = filter;
        runner.StartPlay(step, duration, offsetPx);
    }

    void StartPlay(float step, float duration, float offsetPx)
    {
        StopAndRestore();
        bool horizontal = GetComponent<HorizontalLayoutGroup>() != null;

        int index = 0;
        for (int i = 0; i < transform.childCount && index < MaxStaggerItems; i++)
        {
            Transform t = transform.GetChild(i);
            if (t == null || !t.gameObject.activeSelf) continue;
            if (t.name.Contains("Template")) continue;
            if (_filter != null && !_filter(t)) continue;   // 调用方指定只动哪些 child（如只动卡）
            var rt = t as RectTransform;
            if (rt == null) continue;

            CanvasGroup cg = t.GetComponent<CanvasGroup>();
            float targetAlpha = 1f;
            if (cg == null) cg = t.gameObject.AddComponent<CanvasGroup>();
            else targetAlpha = cg.alpha;

            var st = new ItemState
            {
                rt = rt,
                cg = cg,
                basePos = rt.anchoredPosition,
                delta = horizontal ? new Vector2(offsetPx, 0f) : new Vector2(0f, -offsetPx),
                delay = index * step,
                targetAlpha = targetAlpha,
            };
            cg.alpha = 0f;
            rt.anchoredPosition = st.basePos + st.delta;
            _items.Add(st);
            index++;
        }

        _filter = null;
        if (_items.Count == 0) return;
        _co = StartCoroutine(CoPlay(duration));
    }

    IEnumerator CoPlay(float duration)
    {
        float total = 0f;
        for (int i = 0; i < _items.Count; i++)
            if (_items[i].delay > total) total = _items[i].delay;
        total += Mathf.Max(0.01f, duration);

        float t = 0f;
        while (t < total)
        {
            // 对单帧步进封顶：打开界面那一帧很重，不能让它把整段动画一步跳完
            t += Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.rt == null || it.cg == null) continue;
                float u = Mathf.Clamp01((t - it.delay) / Mathf.Max(0.01f, duration));
                float e = 1f - (1f - u) * (1f - u) * (1f - u);
                it.cg.alpha = it.targetAlpha * e;
                it.rt.anchoredPosition = it.basePos + it.delta * (1f - e);
            }
            yield return null;
        }

        RestoreAll();
        _items.Clear();
        _co = null;
    }

    void RestoreAll()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it.rt != null) it.rt.anchoredPosition = it.basePos;
            if (it.cg != null) it.cg.alpha = it.targetAlpha;
        }
    }

    void StopAndRestore()
    {
        if (_co != null)
        {
            StopCoroutine(_co);
            _co = null;
        }
        RestoreAll();
        _items.Clear();
    }

    void OnDisable()
    {
        StopAndRestore();
    }
}
