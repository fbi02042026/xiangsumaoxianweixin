using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-24 十连抽专属】奖励常驻旋转描边 / 星芒公转 / 光晕呼吸的驱动组件。
/// <para>挂在特效根节点上，随节点销毁自动停止，不占协程、不写任何坐标常量到预制体。</para>
/// <para>全部使用 Time.unscaledDeltaTime（弹窗在暂停 / timeScale=0 下也照常转）。</para>
/// </summary>
public class TenDrawFxLoop : MonoBehaviour
{
    class SpinItem
    {
        public RectTransform rt;
        public float degPerSec;
        public float angle;
    }

    class OrbitItem
    {
        public RectTransform rt;
        public float radius;
        public float angleDeg;
        public float degPerSec;
        public Vector3 baseScale;
        public float pulseAmp;
        public float pulseFreq;
        public float phase;
    }

    class BreathItem
    {
        public Graphic img;
        public Color baseColor;
        public float baseAlpha;
        public float amp;
        public float freq;
        public float phase;
    }

    class SheetItem
    {
        public RawImage img;
        public int cols, rows, count;
        public float fps, phase;
    }

    readonly List<SpinItem> _spins = new List<SpinItem>();
    readonly List<OrbitItem> _orbits = new List<OrbitItem>();
    readonly List<BreathItem> _breaths = new List<BreathItem>();
    readonly List<SheetItem> _sheets = new List<SheetItem>();

    /// <summary>持续自转的节点（正数逆时针，负数顺时针，Unity Z 轴正向为逆时针）。</summary>
    public void AddSpin(RectTransform rt, float degPerSec)
    {
        if (rt == null) return;
        _spins.Add(new SpinItem { rt = rt, degPerSec = degPerSec, angle = rt.localEulerAngles.z });
    }

    /// <summary>绕本组件中心公转的星芒 / 光点（同时带一点缩放呼吸）。</summary>
    public void AddOrbit(RectTransform rt, float radius, float startAngleDeg, float degPerSec, float pulseAmp = 0.25f)
    {
        if (rt == null) return;
        _orbits.Add(new OrbitItem
        {
            rt = rt, radius = radius, angleDeg = startAngleDeg, degPerSec = degPerSec,
            baseScale = rt.localScale, pulseAmp = pulseAmp, pulseFreq = 3.2f,
            phase = startAngleDeg * Mathf.Deg2Rad,
        });
    }

    /// <summary>光晕透明度呼吸。</summary>
    public void AddBreath(Graphic img, float baseAlpha, float amp, float freq)
    {
        if (img == null) return;
        _breaths.Add(new BreathItem
        {
            img = img, baseColor = img.color, baseAlpha = baseAlpha, amp = amp, freq = freq,
            phase = _breaths.Count * 1.3f,
        });
    }

    /// <summary>
    /// 序列帧流光框 UV 动画（美术序列帧图集按 cols×rows 等分，RawImage 只切 uvRect 不建新 Sprite）。
    /// phaseSec 为时间相位偏移（秒），让多个好货框火苗跳动错开不同步。
    /// </summary>
    public void AddSheetAnim(RawImage img, int cols, int rows, int count, float fps, float phaseSec = 0f)
    {
        if (img == null) return;
        _sheets.Add(new SheetItem { img = img, cols = cols, rows = rows, count = count, fps = fps, phase = phaseSec });
        SetSheetTime(img, cols, rows, count, fps, phaseSec);
    }

    /// <summary>按给定时间（秒）把序列帧 RawImage 的 uvRect 切到对应帧（EditMode 快照也可直接调）。</summary>
    public static void SetSheetTime(RawImage img, int cols, int rows, int count, float fps, float timeSec)
    {
        if (img == null || cols <= 0 || rows <= 0 || count <= 0) return;
        int f = Mathf.FloorToInt(timeSec * Mathf.Max(0.01f, fps)) % count;
        if (f < 0) f += count;
        int r = f / cols, c = f - r * cols;
        img.uvRect = new Rect(c / (float)cols, 1f - (r + 1) / (float)rows, 1f / (float)cols, 1f / (float)rows);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        for (int i = 0; i < _sheets.Count; i++)
        {
            var s = _sheets[i];
            if (s.img == null) continue;
            SetSheetTime(s.img, s.cols, s.rows, s.count, s.fps, Time.unscaledTime + s.phase);
        }

        for (int i = 0; i < _spins.Count; i++)
        {
            var s = _spins[i];
            if (s.rt == null) continue;
            s.angle += s.degPerSec * dt;
            s.rt.localRotation = Quaternion.Euler(0f, 0f, s.angle);
        }

        for (int i = 0; i < _orbits.Count; i++)
        {
            var o = _orbits[i];
            if (o.rt == null) continue;
            o.angleDeg += o.degPerSec * dt;
            float rad = o.angleDeg * Mathf.Deg2Rad;
            o.rt.localPosition = new Vector3(Mathf.Cos(rad) * o.radius, Mathf.Sin(rad) * o.radius, 0f);
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * o.pulseFreq + o.phase) * o.pulseAmp;
            o.rt.localScale = o.baseScale * pulse;
        }

        float t = Time.unscaledTime;
        for (int i = 0; i < _breaths.Count; i++)
        {
            var b = _breaths[i];
            if (b.img == null) continue;
            var c = b.baseColor;
            c.a = Mathf.Clamp01(b.baseAlpha + Mathf.Sin(t * b.freq + b.phase) * b.amp);
            b.img.color = c;
        }
    }
}
