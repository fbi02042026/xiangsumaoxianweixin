using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机宝箱序列帧播放器（UI Image 用，2026-12-19 主人拍板；2026-12-25 改视频抠帧 + 单状态版）。
/// <para>帧资源：Resources/UI/Art/Adventure/挂机宝箱动画/collect/0001..0047（12fps、约 3.9 秒循环），
/// 全部按路径 Resources.Load&lt;Sprite&gt; 加载（不依赖 prefab 的 sprite guid 引用）。</para>
/// <para>【2026-12-25 主人拍板：只有这一个状态】不再按满仓/收集中切段，永远循环播放
/// icon/宝箱挂机 这只箱子的盖子一张一合（全开 ↔ 正着合上盖住金币，2 个循环/圈）；
/// full 目录保留不再播放。</para>
/// <para>序列帧整条缺失：退回静态图 UI/Art/Adventure/icon/宝箱挂机（不造图）。
/// 时间走 unscaledDeltaTime，不吃暂停 / 时间缩放。</para>
/// </summary>
public class GuajiBoxAnimator : MonoBehaviour
{
    /// <summary>序列帧目录（Resources 下，单状态 collect）。</summary>
    const string CollectDir = "UI/Art/Adventure/挂机宝箱动画/collect";
    /// <summary>缺帧时的静态图兜底（不造图）。</summary>
    const string FallbackSpritePath = "UI/Art/Adventure/icon/宝箱挂机";
    /// <summary>帧数探测上限（实际 47 帧，探测到断号即止）。</summary>
    const int MaxProbeFrames = 64;

    static readonly Dictionary<string, Sprite[]> Cache = new Dictionary<string, Sprite[]>();

    Image _image;
    Sprite[] _frames;
    bool _bound;
    bool _playing = true;
    float _time;
    int _frame;
    Sprite _fallback;
    bool _fallbackChecked;

    /// <summary>绑定目标 Image 并开始循环播放（幂等：重复调用只重绑不重置播放进度）。</summary>
    public void Bind(Image image)
    {
        if (image == null) return;
        _image = image;
        _bound = true;
        if (_frames == null)
        {
            _frames = LoadSequence();
            _time = 0f;
            _frame = 0;
        }
        ApplyCurrentFrame();
    }

    void Update()
    {
        if (!_bound || !_playing) return;

        if (_frames == null || _frames.Length == 0)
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
            if (_frame >= _frames.Length) _frame = 0;
        }
        ApplyCurrentFrame();
    }

    void ApplyCurrentFrame()
    {
        if (_image == null) return;
        if (_frames == null || _frames.Length == 0)
        {
            ApplyFallback();
            return;
        }
        int idx = Mathf.Clamp(_frame, 0, _frames.Length - 1);
        _image.sprite = _frames[idx];
        _image.color = Color.white;
        _image.enabled = true;
    }

    /// <summary>缺帧：退回静态图；静态图也没有 → 只清空不造图。</summary>
    void ApplyFallback()
    {
        if (!_fallbackChecked)
        {
            _fallbackChecked = true;
            _fallback = Resources.Load<Sprite>(FallbackSpritePath);
        }
        if (_image == null) return;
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

    static Sprite[] LoadSequence()
    {
        if (Cache.TryGetValue(CollectDir, out var cached)) return cached;

        var list = new List<Sprite>();
        for (int i = 1; i <= MaxProbeFrames; i++)
        {
            string path = CollectDir + "/" + i.ToString("0000");
            var sp = Resources.Load<Sprite>(path);
            if (sp == null) break;
            list.Add(sp);
        }
        Sprite[] arr = list.Count > 0 ? list.ToArray() : null;
        Cache[CollectDir] = arr;
        return arr;
    }
}
