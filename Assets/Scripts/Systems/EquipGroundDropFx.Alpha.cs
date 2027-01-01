using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <see cref="EquipGroundDropFx"/> 的亮度分档分片：本场渲染器清单 + 五条互相独立的倍率 + 统一刷新。
///
/// <b>为什么要把倍率拆成五条而不是一条：</b>它们要表达的是完全不同的事，混在一起就会互相打架。
/// <list type="bullet">
/// <item><see cref="_lightMul"/> —— <b>呼吸</b>：停稳那段的匀速明暗起伏（地面光与贴身外发光一起吃）。</item>
/// <item><see cref="_groundMul"/> —— <b>地面光的出现</b>：光柱还没砸到地面前是 0。</item>
/// <item><see cref="_beamPoolMul"/> —— <b>收光</b>：吸入起飞那把地面光压掉（外发光不吃）。</item>
/// <item><see cref="_haloMul"/> —— <b>外发光的出现</b>：下落阶段 0，落地那一帧才涨（主人口径：
///       「掉到地上的时候再出现外发光，和光柱一起出现」）。</item>
/// <item><see cref="_flashMul"/> —— <b>落地爆闪</b>：只给闪光副本用的独立曲线，平时 0。</item>
/// <item><see cref="_shadowMul"/> —— <b>贴地阴影的出现 / 收起</b>：下落阶段 0，落地才淡入；
///       起飞时随收光一起归零。不吃呼吸 / 爆闪，黑影不跟着品质光闪。</item>
/// </list>
/// <para>历史教训（2026-12-12 自检修掉的真 bug）：早期「地面光出现」和「呼吸」共用一条倍率，
/// 光柱从 0 亮起那一档把<b>外发光</b>一起压到 0，于是落地那一帧外发光闪灭一下再淡回来。
/// 拆开之后，任何一条倍率出错都只影响它自己那组渲染器。</para>
///
/// <b>刷新原则：</b>永远按「基础 alpha × 所属倍率 × 全局倍率」重算，<b>绝不逐帧连乘</b>
/// （连乘会变成指数衰减，几帧就黑掉，而且不可逆）。
/// </summary>
public partial class EquipGroundDropFx
{
    /// <summary>
    /// 【2027-01-02 主人拍板「竖光也可以根据稀有度变粗变大什么 可以分下级」】
    /// 地面那套光（光柱 / 地面光环 / 落地爆闪副本）的尺寸与亮度按稀有度分三档：
    /// <see cref="Rarity.Rare"/> 最细最小最暗 → <see cref="Rarity.Epic"/> 当前标准 → <see cref="Rarity.Legendary"/> 最粗最大最亮。
    /// 普通 / 优秀整组不出光（<see cref="HasQualityGlow"/>），不进这张表。
    /// 尺寸是世界单位；alpha 是加色混合下的基础亮度（0~1）。
    /// </summary>
    struct GroundLightTier
    {
        public float beamWidth;       // 光柱世界宽
        public float beamHeight;      // 光柱世界高
        public float ringWidth;       // 地面光环世界宽
        public float ringHeight;      // 地面光环世界高
        public float beamAlpha;       // 光柱基础亮度
        public float ringAlpha;       // 地面光环基础亮度
        public float flashBeamAlpha;  // 落地爆闪副本（光柱）亮度
        public float flashRingAlpha;  // 落地爆闪副本（光环）亮度
    }

    /// <summary>稀有→最细 / 史诗→标准 / 传奇→最粗（普通、优秀不出光，走不到这里）。</summary>
    static GroundLightTier LightTierOf(Rarity r)
    {
        switch (r)
        {
            case Rarity.Legendary:
                return new GroundLightTier
                {
                    beamWidth = 1.36f, beamHeight = 7.20f, ringWidth = 2.06f, ringHeight = 0.76f,
                    beamAlpha = 0.98f, ringAlpha = 1.00f, flashBeamAlpha = 0.92f, flashRingAlpha = 1.00f,
                };
            case Rarity.Epic:
                return new GroundLightTier
                {
                    beamWidth = 1.05f, beamHeight = 6.40f, ringWidth = 1.62f, ringHeight = 0.60f,
                    beamAlpha = 0.92f, ringAlpha = 0.95f, flashBeamAlpha = 0.80f, flashRingAlpha = 0.90f,
                };
            default:   // Rarity.Rare
                return new GroundLightTier
                {
                    beamWidth = 0.80f, beamHeight = 5.60f, ringWidth = 1.28f, ringHeight = 0.48f,
                    beamAlpha = 0.78f, ringAlpha = 0.82f, flashBeamAlpha = 0.60f, flashRingAlpha = 0.70f,
                };
        }
    }

    /// <summary>
    /// 本场参与亮度计算的渲染器（<b>每次 Apply 清空重填</b>）。
    /// 2026-12-12 自检遗留项：原来是 <c>_all</c> / <c>_baseAlpha</c> / <c>_alphaGroup</c> 三条平行 List，
    /// 靠 <c>NewRenderer</c> 保证同步，谁绕过它就索引错位。现在合成一条记录，索引天然对齐。
    /// </summary>
    readonly List<RendererEntry> _entries = new List<RendererEntry>();

    struct RendererEntry
    {
        public SpriteRenderer sr;
        /// <summary>基础 alpha（加色混合下就是亮度份额），每场按品质重算。</summary>
        public float baseAlpha;
        /// <summary>吃哪一档倍率。</summary>
        public AlphaGroup group;
    }

    /// <summary>
    /// <b>呼吸</b>倍率：地面那套光与贴身外发光都吃（停稳那段一起明暗起伏）。
    /// 「出现」不走这里，见 <see cref="_groundMul"/> 与 <see cref="_haloMul"/>。
    /// </summary>
    float _lightMul = 1f;

    /// <summary>
    /// <b>只作用于地面那套光</b>的出现倍率（0 → 1 是「还没砸到地上」）。
    /// 与外发光分开的原因：外发光有自己的出现曲线（<see cref="_haloMul"/>），两者起点相同但互不牵连。
    /// </summary>
    float _groundMul = 1f;

    /// <summary>
    /// 收光倍率（只作用于光柱与光池，1 → 0）。吸入起飞时由 <see cref="CoLightCut"/> 逐帧压到 0，
    /// 贴身外发光<b>不</b>吃这一档，所以飞行途中还剩「图标 + 外发光」。
    /// </summary>
    float _beamPoolMul = 1f;

    /// <summary>
    /// 落地爆闪倍率（只作用于 <see cref="AlphaGroup.Flash"/> 那两份副本）。峰值 1 = 满亮叠加，
    /// 平时 0（不可见）。不吃呼吸 / 不吃收光：它只在落地后 0.26 秒里存在。
    /// </summary>
    float _flashMul;

    /// <summary>
    /// 外发光的出现倍率（<b>下落阶段为 0</b>，落地那一帧起在 <see cref="HALO_APPEAR_SEC"/> 内涨到 1）。
    /// 2026-12-12 主人口径：「装备掉到地上的时候再出现外发光，和光柱一起出现」。
    /// 与呼吸（<see cref="_lightMul"/>）相乘：呼吸是「停稳后匀速明暗」，出现是「从无到有」，不是一回事。
    /// </summary>
    float _haloMul;

    /// <summary>
    /// 贴地阴影出现倍率（<b>下落阶段为 0</b>，落地那一帧起在 <see cref="SHADOW_APPEAR_SEC"/> 内淡入）。
    /// 与品质光完全独立：白 / 绿品质没有光柱，阴影照样出现；起飞时由 <c>CoLightCut</c> 一起压回 0。
    /// </summary>
    float _shadowMul;

    /// <summary>
    /// 外发光出现：0 → 1 的 <b>smoothstep</b>，时长与光柱砸下来的 <see cref="BEAM_DROP_SEC"/> 一致，
    /// 落定那一刻正好接上爆闪。
    /// <para>为什么用 smoothstep 而不是 ease-out：主人要的是「<b>和光柱一起</b>出现」。
    /// 光柱的 alpha 是线性 0→1，smoothstep 在中点正好也是 0.5、两端又不会硬切，
    /// 两套曲线肉眼上就是「同一根光在长出来」；用 ease-out（中点 0.75）会看出外发光抢在光柱前面亮。</para>
    /// <para>白 / 绿没有光柱，也走这条（它们只是峰值很低），否则会变成「白绿落地后凭空冒光」。</para>
    /// </summary>
    IEnumerator CoHaloAppear()
    {
        float t = 0f;
        while (t < HALO_APPEAR_SEC)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / HALO_APPEAR_SEC);
            _haloMul = u * u * (3f - 2f * u);   // smoothstep：中点 0.5，与光柱的线性 alpha 同步
            ApplyAlpha();
            yield return null;
        }
        _haloMul = 1f;
        ApplyAlpha();
    }

    /// <summary>
    /// 阴影出现：0 → 1 的线性淡入，与外发光同帧起（见 <see cref="CoHaloAppear"/>），
    /// 但只花 <see cref="SHADOW_APPEAR_SEC"/>，比光来得快一点——黑影是"接触地面"的即时反馈。
    /// </summary>
    IEnumerator CoShadowAppear()
    {
        float t = 0f;
        while (t < SHADOW_APPEAR_SEC)
        {
            t += Time.unscaledDeltaTime;
            _shadowMul = Mathf.Clamp01(t / SHADOW_APPEAR_SEC);
            ApplyAlpha();
            yield return null;
        }
        _shadowMul = 1f;
        ApplyAlpha();
    }

    void SetGroundLightAlphaMul(float mul)
    {
        _groundMul = mul;
        ApplyAlpha();
    }

    void SetLightAlphaMul(float mul)
    {
        _lightMul = mul;
        ApplyAlpha();
    }

    void SetFlashMul(float mul)
    {
        _flashMul = mul;
        ApplyAlpha();
    }

    /// <summary>按「基础 alpha × 所属倍率 × 全局倍率」统一刷新，绝不逐帧连乘。</summary>
    void ApplyAlpha()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var sr = e.sr;
            if (sr == null) continue;

            float mul;
            switch (e.group)
            {
                case AlphaGroup.GroundLight:
                    mul = _lightMul * _groundMul * _beamPoolMul;   // 呼吸 + 出现 + 收光
                    break;
                case AlphaGroup.Halo:
                    mul = _lightMul * _haloMul;                    // 呼吸 + 落地才出现的淡入
                    break;
                case AlphaGroup.Flash:
                    mul = _flashMul;                               // 落地爆闪：独立曲线
                    break;
                case AlphaGroup.Shadow:
                    mul = _shadowMul;                              // 贴地阴影：只吃自己的出现/收起，不呼吸不爆闪
                    break;
                default:
                    mul = 1f;                                      // 图标 / 框 / 名字以外：只吃全局淡出
                    break;
            }

            var c = sr.color;
            c.a = Mathf.Clamp01(e.baseAlpha * mul * _globalAlpha);
            sr.color = c;
        }
    }
}
