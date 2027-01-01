using UnityEngine;

/// <summary>
/// <see cref="EquipGroundDropFx"/> 的图标外发光分片（2026-12-12 主人「外发光用装备的外形 不要固定成方的，
/// 或者你改成圆的试试」→ 确认「跟随外形这个挺好」）。
///
/// <b>两种形状，一个常量切换</b>（<see cref="HALO_STYLE"/>）：
/// ① <see cref="HALO_ICON_SHAPE"/>（默认、已定稿）：<b>光的形状 = 装备图标自己的外形</b>。
///    把「染成品质色的图标」按圆盘螺旋偏移叠 <see cref="HALO_SAMPLES"/> 份——数学上就是拿图标轮廓
///    做一次圆形核模糊：轮廓处采样重叠最多（最亮），越往外重叠越少（自然衰减），
///    所以盔甲的肩、弓的弧、矛的细杆都会跟着亮，而不是套一个几何形状。
/// ② <see cref="HALO_ROUND"/>：一层圆形径向柔光（老方案，留着给主人对比，改常量即可切）。
///
/// <b>为什么内层之外还有一层「外层弥散雾」</b>：近距离那层负责读形状，远场光本来就是圆的，
/// 补一层很大很淡的圆形雾才有「照亮周围」的体积感；只留方形 / 只留圆形都会被主人一眼看出来。
///
/// <b>为什么必须加色混合</b>：普通混合只会糊一层灰，亮度上限就是 1，抬 alpha 抬不上去 ——
/// 所以叠副本（数量换亮度）而不是给单份加 alpha，这也是 <see cref="HALO_SHAPE_GAIN"/> 存在的原因。
/// </summary>
public partial class EquipGroundDropFx
{
    /// <summary>
    /// 图标外发光的形状。
    /// <para>方形（圆角矩形 SDF）那套已经按主人口径<b>撤掉</b>（贴图生成函数也删了），
    /// 不要再在别处实现一份。</para>
    /// </summary>
    const int HALO_ICON_SHAPE = 0;
    const int HALO_ROUND = 1;
    const int HALO_STYLE = HALO_ICON_SHAPE;

    /// <summary>
    /// 用属性读常量再判断，而不是直接 <c>if (HALO_STYLE == HALO_ICON_SHAPE)</c>：
    /// 后者的条件在编译期就恒定，另一个分支会报 CS0162「不可达代码」。
    /// </summary>
    static bool UseIconShapeHalo => HALO_STYLE == HALO_ICON_SHAPE;

    /// <summary>外扩半径（世界单位）：图标宽 0.72，扩 0.20 ≈ 图标宽的四分之一，贴着轮廓又不糊成一团。</summary>
    const float HALO_SHAPE_SPREAD = 0.20f;
    /// <summary>贴边峰值亮度（加色混合下 alpha 就是亮度）：蓝 / 紫 / 金给足，白 / 绿只留一点点。</summary>
    const float HALO_SHAPE_PEAK = 0.90f;
    const float HALO_SHAPE_PEAK_UNLIT = 0.24f;
    /// <summary>
    /// 偏移采样份数（圆盘螺旋均布）。32 份在手机上已经看不出重复副本；
    /// 再多只是白烧渲染批次（同一 sprite + 同一材质，SpriteRenderer 会自己合批）。
    /// </summary>
    const int HALO_SAMPLES = 32;
    /// <summary>单份的 alpha 要乘这个「覆盖补偿」：贴边处大概有一半采样叠在一起，乘 2 才到峰值。</summary>
    const float HALO_SHAPE_GAIN = 2f;

    /// <summary>圆形方案：光晕直径 / 亮度（<see cref="HALO_ROUND"/> 时才用）。</summary>
    const float HALO_ROUND_WORLD_WIDTH = 1.10f;
    const float HALO_ROUND_PEAK = 0.62f;
    const float HALO_ROUND_PEAK_UNLIT = 0.18f;

    /// <summary>外层圆形雾的直径（比物件大不少，才会明显铺出去；两种形状方案都保留这层）。</summary>
    const float HALO_FAR_WORLD_WIDTH = 2.90f;
    /// <summary>
    /// 外层圆形雾的亮度：压得很低，只当弥散背景光（近距离那层才是读形状的）。
    /// 0.20 / 0.07 是与预览页对齐后的值——原来 0.26 / 0.08，加上跟随外形的紧贴光之后整体偏亮，压回来了。
    /// </summary>
    const float HALO_FAR_ALPHA = 0.20f;
    const float HALO_FAR_ALPHA_UNLIT = 0.07f;

    // ── 形状方案的两张静态表（圆盘螺旋偏移 + 归一份额），全场只算一次 ──
    static Vector2[] _haloSampleDir;
    static float[] _haloSampleWeight;

    /// <summary>
    /// 生成圆盘螺旋均布的采样（Vogel spiral）：半径按面积开方、角度按黄金角递增，
    /// 得到的是<b>等面积的圆盘核</b>——不会像 8 / 16 个固定方向那样留下「八角星」条纹。
    /// </summary>
    static void EnsureHaloSamples()
    {
        if (_haloSampleDir != null) return;

        const float GOLDEN_ANGLE = 2.39996323f;   // 黄金角（弧度）
        var dir = new Vector2[HALO_SAMPLES];
        var weight = new float[HALO_SAMPLES];
        float sum = 0f;
        for (int i = 0; i < HALO_SAMPLES; i++)
        {
            float t = Mathf.Sqrt((i + 0.5f) / HALO_SAMPLES);       // 0..1
            float ang = i * GOLDEN_ANGLE;
            dir[i] = new Vector2(Mathf.Cos(ang) * t, Mathf.Sin(ang) * t);
            float w = Mathf.Pow(1f - t, 0.7f) * 0.9f + 0.14f;      // 越靠外贡献越小（外圈留一点尾巴）
            weight[i] = w;
            sum += w;
        }
        for (int i = 0; i < HALO_SAMPLES; i++) weight[i] /= sum;    // 归一到「份额之和 = 1」

        _haloSampleDir = dir;
        _haloSampleWeight = weight;
    }

    /// <summary>
    /// 外形方案（默认）：<b>光的形状＝装备图标自己的外形</b>。
    ///
    /// 做法是把「染成品品质色的图标」按圆盘螺旋偏移叠 <see cref="HALO_SAMPLES"/> 份。
    /// 数学上等于拿图标轮廓做一次<b>圆形核模糊</b>：轮廓处采样重叠最多（最亮），越往外重叠越少（自然衰减），
    /// 所以肩甲、弓身、剑柄这些形状都会跟着亮，而不是套一个几何形状（方形那套已经按主人口径撤掉）。
    ///
    /// 排序全部压在图标之下（<see cref="ORDER_HALO"/>）：图标本体不透明，内部那层叠加被自己盖住，
    /// 能看到的只有「透光的缝」，反倒像光从物件里漏出来。
    /// <para>这 32 份是本场<b>唯一</b>的 sprite 变化量：同一节点复用，只换 sprite / 缩放 / alpha。</para>
    /// </summary>
    void ApplyIconShapeHalo(Sprite iconSprite, float iconWorldWidth)
    {
        EnsureHaloSamples();
        float peak = _lit ? HALO_SHAPE_PEAK : HALO_SHAPE_PEAK_UNLIT;
        for (int i = 0; i < _haloShape.Length; i++)
        {
            float a = peak * _haloSampleWeight[i] * HALO_SHAPE_GAIN;
            Config(_haloShape[i], iconSprite, _rarityColor, a, AlphaGroup.Halo);
            FitWidth(_haloShape[i], iconWorldWidth);
            // 外扩半径跟图标缩放走（道具缩小时光晕不该比物件还大一圈；装备 _itemScale=1 与骨架同值）
            var d = _haloSampleDir[i];
            _haloShape[i].transform.localPosition =
                new Vector3(d.x * HALO_SHAPE_SPREAD * _itemScale, d.y * HALO_SHAPE_SPREAD * _itemScale, 0f);
        }
    }

    /// <summary>圆形方案（<see cref="HALO_ROUND"/>）：一层径向柔光，不透形状。留着给主人对比用。</summary>
    void ApplyRoundHalo(Sprite glowSprite)
    {
        float peak = _lit ? HALO_ROUND_PEAK : HALO_ROUND_PEAK_UNLIT;
        Config(_haloRound, glowSprite, _rarityColor, peak, AlphaGroup.Halo);
        FitSize(_haloRound, HALO_ROUND_WORLD_WIDTH, HALO_ROUND_WORLD_WIDTH);
    }
}
