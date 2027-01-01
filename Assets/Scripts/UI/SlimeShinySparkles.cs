using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-31 主人拍板】闪光史莱姆动态特效：金色光环缓慢呼吸 + 周围金色光点（复用「满星」图）
/// 从身体边缘向外散发、闪烁淡出。挂在史莱姆根节点，随史莱姆移动 / 翻转 / 销毁；时间走 unscaledDeltaTime。
/// </summary>
public class SlimeShinySparkles : MonoBehaviour
{
    const int SparkleCount = 12;
    const string SparkleSpritePath = "UI/Art/Common/满星";
    const float HaloPulseSpeed = 2.6f;
    const float HaloAlphaPulseSpeed = 3.1f;
    const float SparkleBaseSize = 16f;

    class Sparkle
    {
        public RectTransform Rt;
        public Image Img;
        public float Angle;
        public float StartRadius;   // 相对身体半宽
        public float Drift;         // 向外散开的距离（相对身体半宽）
        public float Life;
        public float Time;
        public float Delay;
        public float Size;
        public float Phase;
    }

    RectTransform _halo;
    Image _haloImg;
    float _haloBaseAlpha = 0.9f;
    /// <summary>金边层（纯色轮廓副本）与身体层：金边每帧跟身体当前序列帧同步。</summary>
    Image _rimImg;
    Image _bodyImg;
    Sparkle[] _sparkles;
    float _clock;
    float _halfW;
    float _halfH;

    public void Init(RectTransform halo, Image bodyImg = null, Image rimImg = null)
    {
        _halo = halo;
        _bodyImg = bodyImg;
        _rimImg = rimImg;
        if (_halo != null)
        {
            _haloImg = _halo.GetComponent<Image>();
            if (_haloImg != null) _haloBaseAlpha = _haloImg.color.a;
        }
        var rootRt = (RectTransform)transform;
        _halfW = rootRt.sizeDelta.x * 0.5f;
        _halfH = rootRt.sizeDelta.y * 0.5f;

        var sp = Resources.Load<Sprite>(SparkleSpritePath);
        if (sp == null)
        {
            Debug.LogError("[SlimeShinySparkles] 闪光点图缺失：Resources/" + SparkleSpritePath);
            return;
        }
        _sparkles = new Sparkle[SparkleCount];
        for (int i = 0; i < SparkleCount; i++)
        {
            var go = new GameObject("Sparkle", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(SparkleBaseSize, SparkleBaseSize);
            var img = go.GetComponent<Image>();
            img.sprite = sp;
            img.raycastTarget = false;
            img.preserveAspect = true;
            // 【2026-12-31 主人反馈「粒子不闪」】提亮到接近白金色，闪烁才有对比
            img.color = new Color(1f, 0.96f, 0.62f, 0f);
            var s = new Sparkle { Rt = rt, Img = img };
            Respawn(s);
            s.Delay = Random.Range(0f, s.Life);   // 错峰起步，一开场就有光点在散
            _sparkles[i] = s;
        }
    }

    void Respawn(Sparkle s)
    {
        s.Angle = Random.Range(0f, Mathf.PI * 2f);
        s.StartRadius = Random.Range(0.58f, 0.92f);
        s.Drift = Random.Range(0.22f, 0.52f);
        s.Life = Random.Range(0.8f, 1.4f);
        s.Time = 0f;
        s.Delay = 0f;
        s.Size = Random.Range(14f, 24f);
        s.Phase = Random.Range(0f, Mathf.PI * 2f);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt > 0.1f) dt = 0.1f;
        _clock += dt;

        // 金边跟身体当前帧（序列帧会整帧换 sprite；无图走色块兜底时隐藏金边，避免画出纯色方块）
        if (_rimImg != null && _bodyImg != null)
        {
            bool show = _bodyImg.enabled && _bodyImg.sprite != null;
            if (_rimImg.enabled != show) _rimImg.enabled = show;
            if (show && _rimImg.sprite != _bodyImg.sprite) _rimImg.sprite = _bodyImg.sprite;
        }

        // 光环缓慢呼吸（大小 + 亮度）
        if (_halo != null && _haloImg != null)
        {
            float pulse = 1f + 0.06f * Mathf.Sin(_clock * HaloPulseSpeed);
            _halo.localScale = new Vector3(pulse, pulse, 1f);
            var hc = _haloImg.color;
            hc.a = _haloBaseAlpha * (0.78f + 0.22f * Mathf.Sin(_clock * HaloAlphaPulseSpeed));
            _haloImg.color = hc;
        }

        if (_sparkles == null) return;
        for (int i = 0; i < _sparkles.Length; i++)
        {
            var s = _sparkles[i];
            if (s.Rt == null) continue;
            if (s.Delay > 0f)
            {
                s.Delay -= dt;
                SetAlpha(s, 0f);
                continue;
            }
            s.Time += dt;
            if (s.Time >= s.Life)
            {
                Respawn(s);
                s.Delay = Random.Range(0.05f, 0.3f);
                SetAlpha(s, 0f);
                continue;
            }
            float k = s.Time / s.Life;
            float ease = 1f - (1f - k) * (1f - k);   // 先快后慢向外散
            float radius = _halfW * Mathf.Lerp(s.StartRadius, s.StartRadius + s.Drift, ease);
            float x = Mathf.Cos(s.Angle) * radius;
            float y = Mathf.Sin(s.Angle) * radius * (_halfH / _halfW) * 0.9f;
            s.Rt.anchoredPosition = new Vector2(x, y);
            float env = Mathf.Sin(Mathf.PI * k);     // 淡入淡出包络
            // 【2026-12-31 主人反馈「粒子不闪」】改成尖峰闪：大部分时间暗、一瞬间亮到满，同时大小跟着弹一下
            float wave = 0.5f + 0.5f * Mathf.Sin(_clock * 13f + s.Phase);
            float flash = wave * wave * wave;
            SetAlpha(s, Mathf.Clamp01(env * (0.16f + 0.84f * flash)));
            float scale = s.Size / SparkleBaseSize * env * (0.55f + 0.75f * flash);
            s.Rt.localScale = new Vector3(scale, scale, 1f);
            s.Rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(_clock * 4f + s.Phase) * 18f);
        }
    }

    void SetAlpha(Sparkle s, float a)
    {
        if (s.Img == null) return;
        var c = s.Img.color;
        c.a = a;
        s.Img.color = c;
    }
}
