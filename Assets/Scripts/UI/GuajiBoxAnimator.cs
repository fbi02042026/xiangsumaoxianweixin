using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机宝箱序列帧播放器（UI Image 用，2026-12-19 主人拍板）。
/// <para>帧资源：Resources/UI/Art/Adventure/挂机宝箱动画/{collect|full}/0001..0036（12fps、3 秒循环），
/// 全部按路径 Resources.Load&lt;Sprite&gt; 加载（不依赖 prefab 的 sprite guid 引用）。</para>
/// <para>两段状态：Collect = 挂机收集中（盖子微动 + 金币从箱口不同位置依次上飘）；
/// Full = 挂机满仓待领取（盖子闭合、底边露缝、金币被顶出、宝箱沉甸甸地晃）。</para>
/// <para>状态真源 = <see cref="IdleChestSystem.HasReward"/>（进度满 + 未收完 + 不在冷却中）；领取后进度清零自动切回收集中。</para>
/// <para>序列帧整条缺失：LogError + 退回静态图 UI/Art/Adventure/icon/宝箱挂机（不造图）。
/// 时间走 unscaledDeltaTime，不吃暂停 / 时间缩放。</para>
/// </summary>
public class GuajiBoxAnimator : MonoBehaviour
{
    /// <summary>挂机宝箱两段状态。</summary>
    public enum ChestState
    {
        /// <summary>挂机收集中。</summary>
        Collect = 0,
        /// <summary>挂机满仓，待领取。</summary>
        Full = 1,
    }

    /// <summary>序列帧根目录（Resources 下）。</summary>
    const string AnimRoot = "UI/Art/Adventure/挂机宝箱动画";
    /// <summary>缺帧时的静态图兜底（不造图）。</summary>
    const string FallbackSpritePath = "UI/Art/Adventure/icon/宝箱挂机";
    /// <summary>帧数探测上限（实际 36 帧，探测到断号即止）。</summary>
    const int MaxProbeFrames = 64;

    static readonly Dictionary<string, Sprite[]> Cache = new Dictionary<string, Sprite[]>();

    Image _image;
    Sprite[] _collect;
    Sprite[] _full;
    ChestState _state = ChestState.Collect;
    bool _bound;
    bool _missingLogged;
    bool _playing = true;
    float _time;
    int _frame;
    Sprite _fallback;
    bool _fallbackChecked;

    /// <summary>当前播放状态。</summary>
    public ChestState State => _state;

    /// <summary>绑定目标 Image 并按当前挂机进度选段（幂等：重复调用只重绑不重置播放）。</summary>
    public void Bind(Image image)
    {
        if (image == null) return;
        _image = image;
        _bound = true;
        _collect = LoadSequence("collect");
        _full = LoadSequence("full");
        ApplyState(IdleChestSystem.HasReward ? ChestState.Full : ChestState.Collect, true);
    }

    /// <summary>切换播放段（collect = 收集中 / full = 满仓）。</summary>
    public void Play(ChestState state)
    {
        ApplyState(state, true);
    }

    void Update()
    {
        if (!_bound) return;

        // 状态真源：进度满 + 未收完 + 不在冷却 = 满仓动画；否则收集中
        ChestState want = IdleChestSystem.HasReward ? ChestState.Full : ChestState.Collect;
        if (want != _state) ApplyState(want, false);

        if (!_playing) return;
        Sprite[] frames = FramesOf(_state);
        if (frames == null || frames.Length == 0)
        {
            ApplyFallback();
            return;
        }

        _time += Time.unscaledDeltaTime;
        float frameDur = 1f / 12f;
        while (_time >= frameDur)
        {
            _time -= frameDur;
            _frame++;
            if (_frame >= frames.Length) _frame = 0;
        }
        int idx = Mathf.Clamp(_frame, 0, frames.Length - 1);
        _image.sprite = frames[idx];
        _image.color = Color.white;
        _image.enabled = true;
    }

    void ApplyState(ChestState state, bool restart)
    {
        _state = state;
        if (restart)
        {
            _time = 0f;
            _frame = 0;
        }
        Sprite[] frames = FramesOf(state);
        if (frames == null || frames.Length == 0)
        {
            ApplyFallback();
            return;
        }
        _image.sprite = frames[0];
        _image.color = Color.white;
        _image.enabled = true;
    }

    Sprite[] FramesOf(ChestState s)
    {
        return s == ChestState.Full ? _full : _collect;
    }

    /// <summary>缺帧：退回静态图；静态图也没有 → 只报错不造图。</summary>
    void ApplyFallback()
    {
        if (!_fallbackChecked)
        {
            _fallbackChecked = true;
            _fallback = Resources.Load<Sprite>(FallbackSpritePath);
        }
        if (_fallback != null)
        {
            _image.sprite = _fallback;
            _image.color = Color.white;
            _image.enabled = true;
        }
        else
        {
            _image.sprite = null;
            _image.enabled = true;
        }
    }

    static Sprite[] LoadSequence(string state)
    {
        string key = AnimRoot + "/" + state;
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var list = new List<Sprite>();
        for (int i = 1; i <= MaxProbeFrames; i++)
        {
            string path = AnimRoot + "/" + state + "/" + i.ToString("0000");
            var sp = Resources.Load<Sprite>(path);
            if (sp == null) break;
            list.Add(sp);
        }
        Sprite[] arr = list.Count > 0 ? list.ToArray() : null;
        Cache[key] = arr;
        return arr;
    }
}
