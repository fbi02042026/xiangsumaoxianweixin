using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆序列帧播放器（UI Image 用，2026-12-16 主人提供 动画序列/ 后新增）。
/// <para>帧资源：Resources/UI/史莱姆农场/动画序列/{普通|史诗}/{idle|spawn|walk|squash}/0001..NNNN（稀有复用普通序列），
/// 全部按路径 Resources.Load&lt;Sprite&gt; 加载（不依赖 prefab 的 sprite guid 引用）。</para>
/// <para>张数不写死：按目录内连续编号探测（最多 <see cref="TownDrawDefs.MaxProbeFrames"/> 帧），
/// 结果静态缓存，多只史莱姆共用同一份 Sprite 数组。</para>
/// <para>序列帧整条缺失时：LogError + 退回静态图 <see cref="TownDrawDefs.SlimeSprite"/>（缺静态图再退回色块，
/// 只报错不造图）。时间走 unscaledDeltaTime，不吃暂停 / 时间缩放。</para>
/// </summary>
public class SlimeFrameAnimator : MonoBehaviour
{
    static readonly Dictionary<string, Sprite[]> Cache = new Dictionary<string, Sprite[]>();

    Image _image;
    TownDrawDefs.SlimeColor _color;
    bool _bound;
    bool _loaded;
    readonly Sprite[][] _seq = new Sprite[4][];   // 按 (int)FrameState 索引
    bool _missingLogged;
    Sprite _fallbackSprite;
    bool _fallbackChecked;

    TownDrawDefs.FrameState _state;
    float _fps = 12f;
    bool _loop = true;
    bool _playing;
    float _time;
    int _frame;
    Action _onDone;
    Color _tint = Color.white;

    public bool IsPlaying => _playing;

    /// <summary>【2026-12-31】染色（闪光史莱姆用金色；序列帧每帧会重设 Image.color，必须走这里）。</summary>
    public void SetTint(Color c)
    {
        _tint = c;
        if (_image != null) _image.color = c;
    }

    /// <summary>绑定目标 Image 与史莱姆品质；立即显示该品质 idle 第 1 帧（无帧则走静态图兜底）。</summary>
    public void Bind(Image image, TownDrawDefs.SlimeColor color)
    {
        _image = image;
        _color = color;
        _bound = true;
        _loaded = false;
        for (int i = 0; i < _seq.Length; i++) _seq[i] = null;
        _missingLogged = false;
        _fallbackSprite = null;
        _fallbackChecked = false;
        _tint = Color.white;
        EnsureLoaded();
        Play(TownDrawDefs.FrameState.Idle, TownDrawDefs.FpsIdle, true);
    }

    /// <summary>循环播放某状态。</summary>
    public void Play(TownDrawDefs.FrameState state, float fps, bool loop = true)
    {
        if (!_bound) return;
        EnsureLoaded();
        _state = state;
        _fps = fps > 0f ? fps : 12f;
        _loop = loop;
        _playing = true;
        _time = 0f;
        _frame = 0;
        _onDone = null;
        ApplyFrame();
    }

    /// <summary>一次性播放某状态（如 spawn / squash），播完停在最后一帧并回调一次。</summary>
    public void PlayOnce(TownDrawDefs.FrameState state, float fps, Action onDone = null)
    {
        if (!_bound) { onDone?.Invoke(); return; }
        EnsureLoaded();
        _state = state;
        _fps = fps > 0f ? fps : 12f;
        _loop = false;
        _playing = true;
        _time = 0f;
        _frame = 0;
        _onDone = onDone;
        ApplyFrame();
        // 该状态没有帧（缺资源）：立刻当作播完，不让调用方流程卡死
        if (FramesOf(state) == null) Finish();
    }

    public void Stop()
    {
        _playing = false;
        _onDone = null;
    }

    void Update()
    {
        if (!_playing) return;
        var frames = FramesOf(_state);
        if (frames == null || frames.Length == 0) { Finish(); return; }

        _time += Time.unscaledDeltaTime;
        float frameDur = 1f / _fps;
        while (_time >= frameDur)
        {
            _time -= frameDur;
            _frame++;
            if (_frame >= frames.Length)
            {
                if (_loop)
                {
                    _frame = 0;
                }
                else
                {
                    _frame = frames.Length - 1;
                    ApplyFrame();
                    Finish();
                    return;
                }
            }
        }
        ApplyFrame();
    }

    void Finish()
    {
        _playing = false;
        var cb = _onDone;
        _onDone = null;
        cb?.Invoke();
    }

    Sprite[] FramesOf(TownDrawDefs.FrameState s)
    {
        int i = (int)s;
        return i >= 0 && i < _seq.Length ? _seq[i] : null;
    }

    void EnsureLoaded()
    {
        if (_loaded || !_bound) return;
        _loaded = true;
        for (int i = 0; i < _seq.Length; i++)
        {
            var st = (TownDrawDefs.FrameState)i;
            _seq[i] = LoadSequence(_color, st);
            if (_seq[i] == null && !_missingLogged)
            {
                _missingLogged = true;
                Debug.LogError("[SlimeFrameAnimator] 序列帧缺失：Resources/" + TownDrawDefs.AnimFolder(_color)
                    + "/" + TownDrawDefs.StateFolder(st) + "/0001（先退回静态图，不造图）");
            }
        }
    }

    static Sprite[] LoadSequence(TownDrawDefs.SlimeColor c, TownDrawDefs.FrameState s)
    {
        string key = TownDrawDefs.AnimFolder(c) + "/" + TownDrawDefs.StateFolder(s);
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var list = new List<Sprite>();
        for (int i = 1; i <= TownDrawDefs.MaxProbeFrames; i++)
        {
            string path = TownDrawDefs.FramePath(c, s, i);
            var sp = Resources.Load<Sprite>(path);
            if (sp == null) break;
            list.Add(sp);
        }
        Sprite[] arr = list.Count > 0 ? list.ToArray() : null;
        Cache[key] = arr;
        return arr;
    }

    void ApplyFrame()
    {
        if (_image == null) return;
        var frames = FramesOf(_state);
        if (frames != null && frames.Length > 0)
        {
            int idx = Mathf.Clamp(_frame, 0, frames.Length - 1);
            _image.sprite = frames[idx];
            _image.color = _tint;
            _image.enabled = true;
            return;
        }
        // 序列帧缺失：退回静态图；静态图也没有 → 色块（可见失败，不造图）
        if (!_fallbackChecked)
        {
            _fallbackChecked = true;
            _fallbackSprite = TownDrawDefs.SlimeSprite(_color);   // 缺图时该出口自己 LogError 一次
        }
        var sp = _fallbackSprite;
        if (sp != null)
        {
            _image.sprite = sp;
            _image.color = _tint;
            _image.enabled = true;
        }
        else
        {
            _image.sprite = null;
            _image.color = FallbackColor(_color);
            _image.enabled = true;
        }
    }

    /// <summary>缺图时的占位色（仅可见失败用，不是美术兜底）。</summary>
    public static Color FallbackColor(TownDrawDefs.SlimeColor c)
    {
        if (c == TownDrawDefs.SlimeColor.Legend) return new Color(1f, 0.82f, 0.28f, 1f);
        if (c == TownDrawDefs.SlimeColor.Rare) return new Color(0.62f, 0.36f, 0.92f, 1f);
        return new Color(0.32f, 0.70f, 1f, 1f);
    }
}
