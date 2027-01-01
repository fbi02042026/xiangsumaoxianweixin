using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 杀怪掉落的起点快照：击杀当场从怪身上取值，不等串行泵排到再读尸体（可能已被回池）。
/// </summary>
public struct EquipDropOrigin
{
    public Vector3 Center;
    public float FootY;
    public bool IsValid;

    public static EquipDropOrigin From(UnitBase unit)
        => unit == null ? default
                        : new EquipDropOrigin { Center = unit.GetBodyCenterWorld(), FootY = unit.FootY, IsValid = true };
}

/// <summary>
/// 【2026-12-12 主人拍板】战斗实时抽奖「抽中装备」的地图掉落演出。
///
/// 主人原话：「战斗抽奖加一个抽中后在地图上出现抽中的装备，可以是从天上掉的，
/// 要那种掉到地上弹一下的感觉，还要有品质的光，白色和绿色品质的没有，只有图标和框」，
/// 随后补参考图（暗黑式掉落）：<b>天降竖直光柱 + 地上一圈品质光池，装备落在光柱正中</b>。
/// 当天追加确认：落地停一会儿后<b>吸进英雄身上</b>；覆盖范围只做<b>战斗实时抽奖</b>
/// （引导局 / 免费老虎机 / 宝箱开箱都不接）。
///
/// 演出节拍：
///   ① 装备从空中加速下落（轻微拉长）；
///   ② 落地挤压 + 光柱从上方砸到地面 + 地面光池展开 + <b>整组白光爆闪一下</b> + 开始上飘光点；
///      <b>外发光也是这一刻才出现</b>（下落全程不亮，涨满时长与光柱砸下来一致 —— 主人口径「和光柱一起出现」）；
///   ③ 递减弹跳 3 次（光柱 / 光池留着不动，装备在里面跳）；
///   ④ 贴地停稳（光柱与光池呼吸闪烁；图标<b>底边贴地</b>、不再架空或上下轻浮 —— 2027-01-01 主人报「在天上飘着」）；
///   ⑤ 飞进英雄胸口（<b>起飞瞬间整组地面光一起收掉</b>，只留图标 + 贴身外发光，装备缩小淡出）→ 归还对象池。
///
/// ⑤ 的口径（2026-12-12 追加）：<b>吸的时候不要光柱</b>——地面上那套光柱 / 光池只属于「停在地上」那段，
/// 一旦离开地面就撤干净，飞行途中画面里只剩图标和它自己的外发光；
/// 落到装备栏后也一样只有图标 + 品质框（<see cref="CharacterEquipBar"/> 本就不加光，见其 ApplyRarityFrame）。
///
/// <b>外观三条口径（别处不许再实现一份）：</b>
/// ① 图标 = 装备自己的美术图（<see cref="EquipInstance.icon"/>），不描边、不改色
///    （见 <see cref="EquipRarityMaterials"/>：世界空间装备一律 Sprites/Default）；
/// ② 框 = <see cref="EquipRarityFrame"/>（白 / 绿 / 蓝 / 金的装备格子框 = 唯一真源），垫在图标<b>之下</b>
///    （该框中心是实心深底，压上去会盖图）；
/// ③ 光 = 只有 稀有（蓝）/ 史诗（紫）/ 传奇（橙金）有；<b>普通（白）与优秀（绿）无光</b>（主人拍板）。
///    颜色一律取 <see cref="RarityPalette"/>（色值唯一来源）；贴图见 <c>EquipGroundDropFx.Textures.cs</c>。
///
/// <b>对象池（2026-12-12 主人「改成对象池 保持效果 最好以后不要出问题」）：</b>
/// 一次掉落原本要 new 四十来个 GameObject / SpriteRenderer，抽奖那一帧有尖峰。
/// 现在节点结构<b>在第一次创建时一次建满、之后永不销毁</b>，每次掉落只改 sprite / 颜色 / 文本 / 开关，
/// 演完归还池里。骨架、Rent / Recycle / Prewarm 全在 <c>EquipGroundDropFx.Pool.cs</c>。
/// <para>池化最容易埋的坑这里都写死了：① 归还前必须 <see cref="MonoBehaviour.StopAllCoroutines"/>
/// （逐帧换图的协程是死循环，不掐断复用后会「两个协程一起推帧」）；② 所有倍率 / 帧号 / 文本状态在
/// <see cref="Recycle"/> 里逐条复位，绝不指望下一场自己覆盖；③ 每场 Build 都 <c>_entries.Clear()</c> 重填，
/// 不存在「上一场残留条目」。</para>
///
/// 分片：本文件＝编排与节拍 / <c>.Textures.cs</c>＝素材加载、切帧与加色材质（素材为现成 64 帧图集，不程序生成） /
/// <c>.Name.cs</c>＝装备名（品质色 + 四向描边、落地淡入、每帧跟随） / <c>.Pool.cs</c>＝对象池与固定骨架。
///
/// <b>唯一触发点</b>：<c>BattleManager.CoInstantPick</c> 的实时抽分支（由 CoLiveDraw 传 showGroundDrop）。
/// 时间轴一律走 unscaledDeltaTime（与 CoTutorialEquipPopAndBounce 同口径），战斗慢动作不影响演出。
/// </summary>
public partial class EquipGroundDropFx : MonoBehaviour
{
    #region 节奏 / 尺寸参数（要调节奏只改这一段，别在流程里散落数字）
    /// <summary>起落高度：从落点往上多少世界单位开始掉。</summary>
    const float DROP_START_HEIGHT = 5.4f;
    /// <summary>自由落体时长（秒）。</summary>
    const float FALL_SEC = 0.40f;
    /// <summary>杀怪掉落：从怪身体中心蹦出时的抛高与横向外甩（同一段时长内落到脚下）。</summary>
    const float BURST_ARC_HEIGHT = 0.55f;
    const float BURST_SIDE_KICK = 0.38f;
    /// <summary>下落时的纵向拉伸 / 横向收缩（速度感）。</summary>
    const float FALL_STRETCH_Y = 1.10f;
    const float FALL_STRETCH_X = 0.94f;
    /// <summary>落地挤压：先压到 SQUASH_Y、张到 SQUASH_X，再恢复。</summary>
    const float SQUASH_SEC = 0.11f;
    const float SQUASH_Y = 0.70f;
    const float SQUASH_X = 1.24f;
    /// <summary>递减弹跳：每次的弹起高度（世界单位），时长按 BOUNCE_DECAY 逐次缩短。</summary>
    static readonly float[] BOUNCE_HEIGHTS = { 0.50f, 0.19f, 0.06f };
    const float BOUNCE_SEC = 0.26f;
    const float BOUNCE_DECAY = 0.82f;
    /// <summary>贴地停留时长（「停一会儿」再吸走）。</summary>
    const float REST_SEC = 1.0f;
    // 【2027-01-01 主人报「装备是在天上飘着的」】原来停稳时图标还上下轻浮（REST_BOB_AMP），
    // 叠加架空的落点高度更像漂在半空。现在落地贴地后不再轻浮，停稳阶段只留品质光呼吸。
    /// <summary>吸进英雄的时长 / 上抛弧高 / 落点相对地面的高度 / 终点缩放。</summary>
    const float ABSORB_SEC = 0.42f;
    const float ABSORB_ARC = 0.55f;
    const float ABSORB_TARGET_Y = 0.85f;
    const float ABSORB_END_SCALE = 0.12f;
    /// <summary>
    /// 吸入瞬间「收光」时长：光柱淡出 + 光池缩没（起飞同一帧开始，不额外拖节奏）。
    /// 主人口径：吸的时候不要光柱，只有图标和外发光。
    /// </summary>
    const float LIGHT_CUT_SEC = 0.10f;
    /// <summary>收光时光柱额外上提的世界距离（散开感，避免整根柱子原地硬淡）。</summary>
    const float LIGHT_CUT_RISE = 0.35f;

    /// <summary>框的世界宽度（150px 方图，ppu 由 sprite.bounds 自适应，不写死单位换算）。</summary>
    const float FRAME_WORLD_WIDTH = 0.78f;
    /// <summary>图标宽度相对框宽的比例（框内留一圈边）。</summary>
    const float ICON_WIDTH_RATIO = 0.74f;
    /// <summary>
    /// 无框时图标占框宽的比例（放大到 0.92，否则单摆在战场上显小、显空）。
    /// </summary>
    const float ICON_WIDTH_RATIO_NOFRAME = 0.92f;
    /// <summary>
    /// 掉落演出里要不要出品质框（2026-12-12 主人「去掉图标框试试」→ 默认不出）。
    /// <para>取舍：<b>出框</b>时品质一眼可辨、且与装备栏格子同源（落地会被吸进那个格子）；
    /// <b>不出框</b>时更像「物品本体」，但白 / 绿两档本来就没光，只靠名字颜色区分会偏弱。</para>
    /// <para>这里保留一个常量开关而不是删掉框的逻辑：框的真源在 <see cref="EquipRarityFrame"/>，
    /// 本类只是决定这一场演出示不显示，不至于做不可逆的删改。</para>
    /// </summary>
    const bool SHOW_EQUIP_FRAME = false;
    // 外发光的参数（形状开关 / 采样份数 / 亮度）跟着实现走，见 EquipGroundDropFx.Halo.cs

    /// <summary>
    /// 装备名（2026-12-12 主人追加「再加个名字，名字也按品质变色」）：
    /// 字高基准取佣兵头顶名牌同一个值（<c>NameCharSizeBase</c>），长名字按字数等比缩；
    /// 颜色走 <see cref="RarityPalette"/>，描边走全项目统一的 <see cref="RarityPalette.Outline"/>。
    /// </summary>
    const float NAME_CHAR_SIZE = 0.1008f;
    /// <summary>
    /// 名字中心比装备中心高多少。<b>放框上方</b>而不是下方 —— 框底本来就贴着地，
    /// 下方那点空间正好压在地面光环上，字会被加色光糊掉（2026-12-12 对照预览改的）。
    /// </summary>
    const float NAME_GAP = 0.62f;
    /// <summary>超过这个字数开始等比缩字，避免长名压到旁边单位。</summary>
    const int NAME_MAX_CHARS = 7;
    /// <summary>落地后淡入时长。</summary>
    const float NAME_FADE_SEC = 0.16f;

    /// <summary>
    /// 天降光柱用的是一套现成素材（Loot Beam Loop，见 <c>Resources/VFX/EquipDrop/loot_beam_meta.json</c>）：
    /// 64 帧 30fps 无缝循环，自带亮芯、地面光环和上升光点。
    /// 柱与环是<b>两张 sheet 同帧号播放</b>——环单独放，是为了不被柱的纵向拉伸带变形。
    /// <para>【2027-01-02 主人拍板「竖光也可以根据稀有度变粗变大什么 可以分下级」】
    /// 光柱 / 地面光环的尺寸与亮度按稀有度分三档（<see cref="GroundLightTier"/> / <see cref="LightTierOf"/>，
    /// 在 <c>EquipGroundDropFx.Alpha.cs</c>）：稀有最细最小最暗 → 史诗当前标准 → 传奇最粗最大最亮。</para>
    /// <para>柱底比环心高多少（素材里环心在柱裁切底边下方 5px，按比例换算）。</para>
    /// </summary>
    const float BEAM_BASE_LIFT = 0.17f;
    /// <summary>光柱出现的时长 / 起始高度（自上方落到地面）。</summary>
    const float BEAM_DROP_SEC = 0.22f;
    const float BEAM_DROP_FROM = 1.20f;
    /// <summary>出现时的弹开过冲倍率（0 → 1.06 → 1）。</summary>
    const float BEAM_POP_OVERSHOOT = 1.06f;
    /// <summary>素材帧率（64 帧 → 约 2.13 秒一轮）。</summary>
    const float BEAM_FPS = 30f;

    /// <summary>排序：闪光副本 &lt; 地面光环 &lt; 光柱 &lt; 外层散光 &lt; 贴身外发光 &lt; 框 &lt; 图标；与地面掉落同层。</summary>
    const int ORDER_FLASH = GameConfig.SORT_VFX - 9;
    const int ORDER_RING = GameConfig.SORT_VFX - 8;
    const int ORDER_BEAM = GameConfig.SORT_VFX - 7;
    const int ORDER_HALO_FAR = GameConfig.SORT_VFX - 3;
    const int ORDER_HALO = GameConfig.SORT_VFX - 2;
    const int ORDER_FRAME = GameConfig.SORT_VFX;
    const int ORDER_ICON = GameConfig.SORT_VFX + 1;
    const int ORDER_NAME = GameConfig.SORT_VFX + 6;
    /// <summary>
    /// 贴地阴影排序：单位层之下（15-1）、map 背景（10）之上（2026-12-15 主人追加）。
    /// <b>不能放进 VFX 层</b>（50 档）：那会盖住从掉落点经过的单位，黑影不该压在角色身上；
    /// 品质光（42/41）是加色光，在阴影之上不受影响。
    /// </summary>
    const int ORDER_SHADOW = GameConfig.SORT_UNIT - 1;
    /// <summary>阴影椭圆尺寸 / 最大黑度 / 落地淡入时长。贴图用径向柔光 glow（软边；SPUM/Shadow 是硬边实心圆，已弃用）。</summary>
    const float SHADOW_WORLD_WIDTH = 0.95f;
    const float SHADOW_WORLD_HEIGHT = 0.34f;
    const float SHADOW_ALPHA = 0.38f;
    const float SHADOW_APPEAR_SEC = 0.10f;

    /// <summary>
    /// 亮芯往白提多少（0 = 纯品质色，1 = 纯白）；shader 按 alpha 三次方插值，只有最亮的芯会泛白。
    /// 光效亮度（加色混合下 alpha 就是亮度倍率，不是"半透明程度"）按稀有度分档，见 <see cref="GroundLightTier"/>。
    /// </summary>
    const float BEAM_CORE_WHITENESS = 0.85f;
    /// <summary>呼吸：透明度幅度 / 频率（0.9 = 约 1.1 秒一个来回）。</summary>
    const float BREATH_ALPHA = 0.28f;
    const float BREATH_HZ = 0.9f;

    /// <summary>
    /// 落地冲亮的时长（秒）。<b>2026-12-12 主人「加」——现在是真闪，不是数学上的假闪。</b>
    /// <para>为什么必须另开一层副本：加色混合下单层亮度上限就是 1，而光柱 base alpha 已经 0.92，
    /// 给倍率乘 2 会被 <c>Clamp01</c> 钳回 1.0 —— 老的 <c>LAND_FLASH_MUL = 2</c> 真实可见幅度只有 8%，
    /// 等于没闪（自检时发现的，已删）。真正能变亮的是<b>两层叠加</b>：0.92 + 0.80 = 1.72，
    /// 中心像素直接饱和到白，才是参考图里那一下白爆。</para>
    /// <para>这一层副本只在落地后 <see cref="LAND_FLASH_SEC"/> 内活着，之后 alpha 归 0、不参与画面。
    /// 两份副本的亮度随稀有度分档，见 <see cref="GroundLightTier"/> 的 flashBeamAlpha / flashRingAlpha。</para>
    /// </summary>
    const float LAND_FLASH_SEC = 0.26f;
    /// <summary>闪光副本的缩放：起手略大于本体，边闪边涨（爆开感），不是原地亮一下。</summary>
    const float FLASH_SCALE_FROM = 1.02f;
    const float FLASH_SCALE_TO = 1.16f;

    /// <summary>
    /// 外发光出现的时长（秒）。<b>2026-12-12 主人：「我要装备掉到地上的时候再出现外发光，和光柱一起出现」。</b>
    /// <para>所以下落那段外发光<b>完全不亮</b>（<see cref="_haloMul"/> 从 0 起），
    /// 落地那一帧才开始涨，涨满的时长与光柱砸下来的 <see cref="BEAM_DROP_SEC"/> 对齐 ——
    /// 观感是「光柱和装备自己的光一起从无到有」，落定正好接上爆闪。</para>
    /// <para>白 / 绿没有光柱，但同样在落地这一刻淡入（它们只是峰值很低，见 <see cref="HALO_SHAPE_PEAK_UNLIT"/>），
    /// 不然「白绿无光」会变成「白绿落地后凭空冒光」。</para>
    /// </summary>
    const float HALO_APPEAR_SEC = BEAM_DROP_SEC;

    /// <summary>落点相对英雄的前方距离（沿朝向）。</summary>
    const float LAND_AHEAD = 1.6f;
    /// <summary>
    /// 落地后图标<b>底边</b>与地面线之间只留这一丝间隙（世界单位）；中心高度按图标真实半高算（见 Apply）。
    /// 【2027-01-01 主人报「感觉装备是在天上飘着的 … 装备像在天上」】原来写死把装备中心抬到地面上方 0.50，
    /// 图标本身半高约 0.35，结果整件悬在主角胸口高度、和脚下阴影脱节，看着就是飘在天上。
    /// 现在改为「底边贴地」，与地面光环 / 贴地阴影落在同一条地面线上。
    /// </summary>
    const float DROP_GROUND_GAP = 0.02f;
    #endregion

    // ============================================================
    // 运行时状态（每场 Apply 重设，Recycle 复位；不跨场残留）
    // ============================================================

    Vector3 _land;          // 落点（装备中心贴地位置）
    Vector3 _groundPoint;   // 真正的地面点（光柱 / 光环的根）
    /// <summary>落点处真正的地面高度；外部（拾取判定）读它做纵向对齐。</summary>
    public float GroundY => _groundPoint.y;
    /// <summary>true = 杀怪掉落：从怪身体中心蹦出（不走天降光柱）；false = 抽奖天降。</summary>
    bool _burstFromMonster;
    Vector3 _burstCenter;   // 怪身体中心（世界坐标，击杀当场快照）
    float _burstFootY;      // 怪的脚底 Y（落点地面高度）
    float _burstDir;        // 横向外甩方向（背离英雄）
    Color _rarityColor;
    /// <summary>本场品质（地面光按它分档，见 <see cref="LightTierOf"/>；每场 Apply 重设，Recycle 不需要复位）。</summary>
    Rarity _rarity;
    float _globalAlpha = 1f;
    bool _lit;
    /// <summary>本场有没有地面那套光（有光品质 + 素材齐 + 加色材质齐）。池化后光节点常驻，靠它判「这场要不要演」。</summary>
    bool _hasGroundLight;

    /// <summary>
    /// 停稳完成（④结束）—— <b>外部可轮询的信号</b>：掉落已落地弹完、停在地上呼吸。
    /// 【2026-12-13 主人拍板】抽奖装备统一「掉落 → 停稳 → 飞进装备栏」，替换确认弹窗要在停稳后才弹，
    /// 所以 `CoInstantPick` 靠这个标志决定何时去弹窗（而不是脆弱地写死等几秒）。
    /// </summary>
    public bool Rested { get; private set; }

    /// <summary>
    /// <b>落地弹跳结束、开始贴地停留</b>（④开始，比 <see cref="Rested"/> 早一个 <see cref="REST_SEC"/>）—— 外部可轮询。
    /// 【2027-01-01 主人拍板「只要出现就可以碰撞 不要等停稳」】杀怪掉落的<b>碰撞从出场第一帧就生效</b>，
    /// 这个标记只用来起算「没碰到时 1s 兜底自动吸附」的计时：不把落地演出时间烧进兜底。
    /// </summary>
    public bool Settled { get; private set; }

    /// <summary>
    /// 整场演出结束（飞进装备栏 / 原地收回都算）—— 外部可轮询的信号。
    /// 【2026-12-15 主人拍板「等装上装备后再弹出开始战斗按钮」】CoInstantPick 放行 ReleaseAbsorb / Dismiss 后
    /// 等这个标志为 true 才返回，保证「开始战斗」按钮在装备真正飞进槽位之后才弹回来。
    /// </summary>
    public bool Finished { get; private set; }

    /// <summary>
    /// true = 停稳后<b>挂在吸收前</b>，等外部 <see cref="ReleaseAbsorb"/> 放行才飞向终点。
    /// 抽奖装备走 true：停稳 → 弹替换窗 → 玩家确认 → 才飞进槽位（用户口径「最后跑到装备栏」）。
    /// </summary>
    bool _gateBeforeAbsorb;
    bool _absorbReleased;
    /// <summary>true = 放行时原地淡出（玩家选「留着旧的、新件折币」），不飞进槽位。</summary>
    bool _dismissed;
    /// <summary>外部指定的吸收终点（装备栏槽位世界坐标）；无值 = 默认飞向英雄胸口（旧行为）。</summary>
    Vector3? _absorbTargetOverride;

    // 本场亮度条目（_entries + RendererEntry）在 EquipGroundDropFx.Alpha.cs

    /// <summary>
    /// 唯一入口：抽中装备后在地图上掉一件下来。
    /// <para>落点 = 英雄前方 <see cref="LAND_AHEAD"/>（按朝向），钳在可视范围内；
    /// 取不到图标按铁律报错跳过（<b>不兜底造图</b>）。</para>
    ///
    /// <para><b>【2026-12-13 主人拍板】抽奖装备统一「掉落 → 停稳 → 飞进装备栏」</b>（引导 / 正式战斗一致）：
    /// <paramref name="absorbTarget"/> = 装备栏槽位世界坐标时，停稳后直接飞向该槽位；
    /// <paramref name="gateBeforeAbsorb"/> = true 时停稳后挂起，等外部 <see cref="ReleaseAbsorb"/>
    /// 放行再飞 —— 用于「先弹替换确认窗，玩家选了要不要换，再飞进槽位」。</para>
    /// <para><paramref name="burstFrom"/> 给了起点快照（杀怪掉落）：装备从怪身体中心蹦出、落在怪脚下，
    /// 不走天降光柱；不给则保持抽奖天降口径。</para>
    /// </summary>
    /// <returns>本次演出实例（供外部轮询 <see cref="Rested"/> / 放行）；建失败返回 null。</returns>
    public static EquipGroundDropFx SpawnForDraftReward(
        EquipInstance eq, Vector3? absorbTarget = null, bool gateBeforeAbsorb = false,
        EquipDropOrigin? burstFrom = null)
    {
        if (eq == null)
        {
            Debug.LogError("[EquipGroundDrop] 抽中装备但 EquipInstance 为空，掉落演出跳过");
            return null;
        }

        Sprite iconSprite = ResolveIcon(eq);
        Debug.Log($"[EquipGroundDropFx诊断] ResolveIcon({eq.templateId}) => {(iconSprite != null ? iconSprite.name : "null")}");
        if (iconSprite == null)
        {
            Debug.LogError($"[EquipGroundDrop] 找不到装备图标（templateId={eq.templateId}），掉落演出跳过（不兜底造图）");
            return null;
        }

        return SpawnCore(iconSprite, eq.equipName, eq.rarity, absorbTarget, gateBeforeAbsorb, burstFrom,
            1f, "EquipGroundDrop_" + (string.IsNullOrEmpty(eq.templateId) ? "equip" : eq.templateId));
    }

    /// <summary>
    /// 非装备道具掉落（金币 / 洗练石 / 强化材料 / 钻石 / 招募卷轴；2027-01-01 主人拍板「金币也可以掉落 其他道具也可以掉落」）。
    /// 走与装备掉落完全相同的一套演出（怪身蹦出 / 落地光 / 名字 / 自动飞向英雄），只是没有「替换确认」——
    /// 停稳后自动吸入英雄（<c>gateBeforeAbsorb = false</c>），不需要外部放行。
    /// </summary>
    public static EquipGroundDropFx SpawnForLootItem(
        Sprite iconSprite, string label, Rarity rarity, EquipDropOrigin? burstFrom = null)
    {
        if (iconSprite == null)
        {
            Debug.LogError($"[EquipGroundDrop] 道具掉落缺图标（label={label}），掉落演出跳过（不兜底造图）");
            return null;
        }
        return SpawnCore(iconSprite, label, rarity, null, false, burstFrom,
            LOOT_ITEM_SCALE, "LootDrop_" + (string.IsNullOrEmpty(label) ? "item" : label));
    }

    /// <summary>装备 / 道具共用的创建入口：取池实例 → 填参数 → Apply → 登记存活 → 开演。</summary>
    static EquipGroundDropFx SpawnCore(
        Sprite iconSprite, string displayName, Rarity rarity,
        Vector3? absorbTarget, bool gateBeforeAbsorb, EquipDropOrigin? burstFrom, float itemScale, string goName)
    {
        var fx = Rent();
        fx.gameObject.name = goName;
        fx._burstFromMonster = burstFrom.HasValue && burstFrom.Value.IsValid;
        fx._burstCenter = fx._burstFromMonster ? burstFrom.Value.Center : Vector3.zero;
        fx._burstFootY = fx._burstFromMonster ? burstFrom.Value.FootY : 0f;
        fx._itemScale = itemScale;
        fx.Apply(iconSprite, displayName, rarity);
        fx.Rested = false;
        fx.Settled = false;
        fx.Finished = false;
        fx._absorbTargetOverride = absorbTarget;
        fx._gateBeforeAbsorb = gateBeforeAbsorb;
        fx._absorbReleased = false;
        fx._dismissed = false;
        _alive.Add(fx);
        fx.StartCoroutine(fx.CoPlay());
        return fx;
    }

    /// <summary>
    /// 放行挂起的吸收（<see cref="SpawnForDraftReward"/> 传 gateBeforeAbsorb=true 时用）。
    /// 可在任意时机重复调用，只在第一次生效；<paramref name="target"/> 给了就覆盖终点。
    /// </summary>
    public void ReleaseAbsorb(Vector3? target = null)
    {
        if (target.HasValue) _absorbTargetOverride = target;
        _absorbReleased = true;
    }

    /// <summary>
    /// 放行但<b>不飞槽位</b>：玩家选「留着旧的 / 新件折币」，停在地上的那件原地淡出收回。
    /// 与 <see cref="ReleaseAbsorb"/> 二选一，同样只在挂起被放行后生效。
    /// </summary>
    public void Dismiss()
    {
        _dismissed = true;
        _absorbReleased = true;
    }

    // ============================================================
    // 构建（只填内容 + 开关；节点结构由 EquipGroundDropFx.Pool.cs 的骨架一次性建满）
    // ============================================================

    void Apply(Sprite iconSprite, string displayName, Rarity rarity)
    {
        // 图标在世界里的宽度：无框时放大（框内只占 0.74，单放会显小显空）；道具按 _itemScale 缩（见 ItemScale 分片）；外发光的扩散半径也按它算
        float iconWorldWidth = IconWorldWidth;
        // 落地抬多高：按<b>这张图标自己的半高</b>算，底边贴地（不再固定架空 0.5，见 DROP_GROUND_GAP 注释）
        float landLift = IconWorldHalfHeight(iconSprite, iconWorldWidth) + DROP_GROUND_GAP;

        if (_burstFromMonster)
        {
            // 杀怪掉落：落点就是怪脚下（不是英雄前方）；起点用击杀瞬间的身体中心。
            _land = new Vector3(_burstCenter.x, _burstFootY + landLift, 0f);
            _groundPoint = new Vector3(_land.x, _burstFootY, 0f);
            var hero = Hero.Instance;
            _burstDir = hero != null && UnitBase.GetCombatX(hero) < _land.x ? 1f : -1f;
        }
        else
        {
            _land = ResolveLandPoint(landLift);
            _groundPoint = new Vector3(_land.x, UnitBase.GROUND_Y + (Hero.Instance != null ? Hero.Instance.LaneY : 0f), 0f);
        }
        // 同一波清场时多件掉落同帧落地：横向依次错开，避免全部叠在同一个点上（只错掉落点，蹦出起点不动）
        ApplyStackAvoidOffset();
        _rarityColor = RarityPalette.Get(rarity);
        _rarity = rarity;
        _lit = HasQualityGlow(rarity);

        // 根节点钉在落点上不动（光柱 / 光池挂在它下面）：物品自己的下落、弹跳、吸入都只动 Item 子节点，
        // 否则光柱会跟着一起飞、一起抖。
        transform.SetPositionAndRotation(_land, Quaternion.identity);
        transform.localScale = Vector3.one;
        _itemRoot.localPosition = Vector3.zero;
        _itemRoot.localScale = Vector3.one;

        // 池复用的第一原则：上一场的倍率 / 帧号 / 文本状态一律先复位，绝不指望下一场覆盖干净
        _globalAlpha = 1f;
        _lightMul = 1f;
        _groundMul = 1f;
        _beamPoolMul = 1f;
        _flashMul = 0f;
        _haloMul = 0f;          // 下落那段不出外发光，落地才涨（主人口径，见 HALO_APPEAR_SEC）
        _shadowMul = 0f;        // 下落阶段没有阴影，落地那一帧才淡入
        _frameIndex = 0;
        _frameTimer = 0f;
        _nameAlphaMul = 0f;
        _entries.Clear();

        var glowSprite = ResolveGlowSprite();

        // ① 图标外发光：所有品质都有一圈（2026-12-12 主人追加「图标加一个外发光」）。
        //    形状默认<b>跟随装备图标自己的外形</b>；必须走加色混合 —— 普通混合只会糊一层灰，不会「发光」。
        if (UseIconShapeHalo)
        {
            ApplyIconShapeHalo(iconSprite, iconWorldWidth);
            _haloRound.gameObject.SetActive(false);
        }
        else
        {
            for (int i = 0; i < _haloShape.Length; i++) _haloShape[i].gameObject.SetActive(false);
            ApplyRoundHalo(glowSprite);
        }
        // 外层弥散雾：大而淡，负责「照亮周围」（glow 缺失时 Config 会自动把它关掉）
        Config(_haloFar, glowSprite, _rarityColor, _lit ? HALO_FAR_ALPHA : HALO_FAR_ALPHA_UNLIT, AlphaGroup.Halo);
        FitSize(_haloFar, HALO_FAR_WORLD_WIDTH * _itemScale, HALO_FAR_WORLD_WIDTH * _itemScale);

        // ② 天降光柱 + 地面光环 + 爆闪副本：白（Common）/ 绿（Uncommon）不出，主人拍板
        ApplyGroundLight();

        // ②-b 贴地阴影：所有品质都有（不挂 _lightRoot，白/绿关掉整组光也不受影响）
        ApplyDropShadow();

        // ③ 框：垫在图标之下（框中心是实心深底）
        //    2026-12-12 主人「去掉图标框试试」→ 默认不出框，只留「图标 + 外形发光 + 名字」。
        //    框本身没删（EquipRarityFrame 仍是唯一真源），改回 true 即恢复。
        if (SHOW_EQUIP_FRAME)
        {
            Config(_frame, EquipRarityFrame.SpriteOf(rarity), Color.white, 1f, AlphaGroup.None);
            FitWidth(_frame, FRAME_WORLD_WIDTH);
        }
        else
        {
            _frame.gameObject.SetActive(false);   // 池复用：上一场若开过框，这里必须关掉
        }

        // ④ 图标：装备自己的美术图。无框时放大（框内只占 0.74，单放会显小显空）
        Config(_icon, iconSprite, Color.white, 1f, AlphaGroup.None);
        FitWidth(_icon, iconWorldWidth);

        // ⑤ 装备名（品质色 + 描边）：落地后淡入，吸走时先退干净
        ApplyNameLabel(displayName);

        ApplyAlpha();
    }

    /// <summary>
    /// 地面那套光（光柱 / 光池 / 爆闪副本）。白 / 绿整组关掉；
    /// 素材或加色材质缺失时也关掉并已报错（没有加色混合的光只会是「灰糊一层」，不如不出）。
    /// 尺寸 / 亮度按稀有度分档（<see cref="LightTierOf"/>，2027-01-02 主人拍板）：稀有最细、史诗标准、传奇最粗最大最亮。
    /// </summary>
    void ApplyGroundLight()
    {
        _hasGroundLight = false;
        _lightRoot.gameObject.SetActive(false);
        if (!_lit) return;

        ResolveLootBeamFrames(out _beamFrames, out _ringFrames);
        if (_additiveMat == null || _beamFrames == null || _beamFrames.Length == 0
            || _ringFrames == null || _ringFrames.Length == 0)
            return;

        var tier = LightTierOf(_rarity);
        float groundLocalY = _groundPoint.y - _land.y;

        // 地面光环：摆在真正的地面上，尺寸算好留给出现时弹性放大
        Config(_ring, _ringFrames[0], _rarityColor, tier.ringAlpha, AlphaGroup.GroundLight);
        FitSize(_ring, tier.ringWidth, tier.ringHeight);
        _ringTargetScale = _ring.transform.localScale;
        _ring.transform.localPosition = new Vector3(0f, groundLocalY, 0f);
        _ring.transform.localScale = Vector3.zero;

        // 光柱：pivot 在底边，底边略高于环心（素材里环心在柱底下方一点点）
        Config(_beam, _beamFrames[0], _rarityColor, tier.beamAlpha, AlphaGroup.GroundLight);
        FitSize(_beam, tier.beamWidth, tier.beamHeight);
        _beamTargetScale = _beam.transform.localScale;
        _beam.transform.localPosition = new Vector3(0f, groundLocalY + BEAM_BASE_LIFT, 0f);
        _beam.transform.localScale = Vector3.zero;

        // 爆闪副本：与本体同图同位置，靠叠加把中心推到纯白（单层抬 alpha 抬不上去，见 LAND_FLASH_SEC 注释）
        Config(_beamFlash, _beamFrames[0], _rarityColor, tier.flashBeamAlpha, AlphaGroup.Flash);
        FitSize(_beamFlash, tier.beamWidth, tier.beamHeight);
        _beamFlash.transform.localPosition = new Vector3(0f, groundLocalY + BEAM_BASE_LIFT, 0f);
        _beamFlash.transform.localScale = Vector3.zero;

        Config(_ringFlash, _ringFrames[0], _rarityColor, tier.flashRingAlpha, AlphaGroup.Flash);
        FitSize(_ringFlash, tier.ringWidth, tier.ringHeight);
        _ringFlash.transform.localPosition = new Vector3(0f, groundLocalY, 0f);
        _ringFlash.transform.localScale = Vector3.zero;

        _lightRoot.gameObject.SetActive(true);
        _hasGroundLight = true;
    }

    /// <summary>
    /// 贴地阴影（2026-12-15 主人「掉落的道具能不能落地的时候加个阴影」）：
    /// 摆在真正的地面点（与地面光环同一 y），椭圆压扁；贴图用径向柔光 glow（软边，不再用硬边实心圆 SPUM/Shadow），缺失就报错不出。
    /// <para>登记为 <see cref="AlphaGroup.Shadow"/>：只吃自己的出现倍率与全局淡出，
    /// <b>不吃</b>品质光呼吸 / 落地爆闪 / 收光倍率（否则会跟着光一起明暗闪烁，黑影不该闪）。</para>
    /// 节点挂在根节点下而不是 <c>_lightRoot</c> —— 白 / 绿品质整组光是关的，但阴影照出。
    /// </summary>
    void ApplyDropShadow()
    {
        var sp = ResolveDropShadowSprite();
        Config(_shadow, sp, Color.black, SHADOW_ALPHA, AlphaGroup.Shadow);
        if (_shadow == null || sp == null) return;
        FitSize(_shadow, SHADOW_WORLD_WIDTH * _itemScale, SHADOW_WORLD_HEIGHT * _itemScale);
        _shadow.transform.localPosition = new Vector3(0f, _groundPoint.y - _land.y, 0f);
    }

    /// <summary>
    /// 配置一个常驻渲染器并登记进本场的亮度表。<b>不 new 节点、不换材质</b>
    /// （节点与材质由骨架按角色定死）。sprite 为空时自动关节点 —— 素材缺失也不会有空渲染器。
    /// </summary>
    void Config(SpriteRenderer sr, Sprite sp, Color color, float alpha, AlphaGroup group)
    {
        if (sr == null) return;
        if (sp == null)
        {
            sr.gameObject.SetActive(false);
            return;
        }
        if (!sr.gameObject.activeSelf) sr.gameObject.SetActive(true);
        sr.sprite = sp;
        var c = color;
        c.a = alpha;
        sr.color = c;
        _entries.Add(new RendererEntry { sr = sr, baseAlpha = alpha, group = group });
    }

    // 外发光的形状方案 / 螺旋采样 / 两种构建函数都在 EquipGroundDropFx.Halo.cs

    /// <summary>渲染器吃哪一档 alpha 倍率：地面那套光 / 落地爆闪 / 贴身外发光 / 贴地阴影 / 都不吃。</summary>
    enum AlphaGroup { None, Halo, GroundLight, Flash, Shadow }

    /// <summary>按目标世界宽度定等比缩放（sprite 的 ppu 各家不同，一律从 bounds 反算）。</summary>
    static void FitWidth(SpriteRenderer sr, float targetWorldWidth)
    {
        if (sr == null || sr.sprite == null) return;
        float natural = sr.sprite.bounds.size.x;
        float s = natural > 0.0001f ? targetWorldWidth / natural : 1f;
        sr.transform.localScale = Vector3.one * s;
    }

    /// <summary>按目标世界宽高定缩放（光池要把圆形压成椭圆）。</summary>
    static void FitSize(SpriteRenderer sr, float worldWidth, float worldHeight)
    {
        if (sr == null || sr.sprite == null) return;
        var b = sr.sprite.bounds.size;
        float sx = b.x > 0.0001f ? worldWidth / b.x : 1f;
        float sy = b.y > 0.0001f ? worldHeight / b.y : 1f;
        sr.transform.localScale = new Vector3(sx, sy, 1f);
    }

    // ============================================================
    // 演出
    // ============================================================

    IEnumerator CoPlay()
    {
        // ① 入场：杀怪掉落从怪身体中心蹦出（无天降光柱）；抽奖掉落保持原天降口径
        if (_burstFromMonster) yield return CoBurstOut();
        else
        {
            SetItemScale(FALL_STRETCH_X, FALL_STRETCH_Y);
            float fallT = 0f;
            while (fallT < FALL_SEC)
            {
                fallT += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(fallT / FALL_SEC);
                SetItemOffset(Vector3.up * Mathf.Lerp(DROP_START_HEIGHT, 0f, u * u));
                yield return null;
            }
            SetItemOffset(Vector3.zero);
            SetItemScale(1f, 1f);
        }

        // ② 落地：外发光这时才亮起来（和光柱同一帧、同一时长涨满）——主人口径「掉到地上再出现外发光」。
        //    白 / 绿没有光柱，也走这一条，只是峰值很低，不会变成「凭空冒光」。
        StartCoroutine(CoHaloAppear());
        StartCoroutine(CoShadowAppear());   // 阴影与外发光同一帧起：落地才出现，下落全程地面干净

        // 光柱从天上砸下来并弹开 + 地面光环张开 + 整组白光爆闪 + 帧动画开始
        //（白 / 绿没有这一组，_hasGroundLight 为 false）
        if (_hasGroundLight)
        {
            // 怪身蹦出不走天降砸落：光柱 / 光环原地从零弹开（括号里传 false 不给上落下砸），但竖光照样要出。
            StartCoroutine(CoBeamAppear(fromSky: !_burstFromMonster));
            StartCoroutine(CoFlipbook());
        }
        yield return CoSquash();
        StartCoroutine(CoNameFadeIn());   // 名字与弹跳并行淡入，不额外拖节奏

        // ③ 递减弹跳
        for (int i = 0; i < BOUNCE_HEIGHTS.Length; i++)
        {
            float dur = BOUNCE_SEC * Mathf.Pow(BOUNCE_DECAY, i);
            yield return CoHop(BOUNCE_HEIGHTS[i], dur);
        }

        // ④ 贴地停留：不再上下轻浮（主人 2027-01-01「在天上飘着」），只留品质光呼吸
        //    Settled 在此置位：外部（杀怪掉落的走近拾取）从这一刻起就认「已经落在地上、能捡了」
        Settled = true;
        float t = 0f;
        while (t < REST_SEC)
        {
            t += Time.unscaledDeltaTime;
            if (_lit)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * BREATH_HZ);
                SetLightAlphaMul(1f + BREATH_ALPHA * k);
            }
            yield return null;
        }

        // 【2026-12-13】停稳完成 → 通知外部（CoInstantPick 靠它决定「可以弹替换窗了」）
        SetItemOffset(Vector3.zero);
        if (_lit) SetLightAlphaMul(1f);
        Rested = true;

        // 【2026-12-13 主人拍板】抽奖装备「停稳 → 弹替换窗 → 玩家确认 → 才飞进装备栏」：
        // 这里挂起，等 CoInstantPick 在替换确认后再放行（ReleaseAbsorb）。挂着的这段时间
        // 图标保持停稳呼吸、地面光常驻，就是「停在地上等你决定」的观感。
        if (_gateBeforeAbsorb)
        {
            while (!_absorbReleased) yield return null;
        }

        // 【2026-12-13】玩家选「留着旧的、新件折币」→ 不飞槽位，原地淡出收回（Dismiss 放行时置位）
        if (_dismissed)
        {
            StartCoroutine(CoLightCut());
            yield return CoDismissInPlace();
            Finished = true;
            Recycle();
            yield break;
        }

        // ⑤ 飞向终点（装备栏槽位 / 英雄胸口）：先撤地面那套光（光柱 / 光池），飞行途中只留图标 + 外发光
        StartCoroutine(CoLightCut());
        yield return CoAbsorb();
        Finished = true;

        // 收尾归还对象池。Recycle 里会 StopAllCoroutines（逐帧换图的 CoFlipbook 是死循环，
        // 不掐断的话下次复用会两个协程一起推帧）。这里是最后一帧，停自己无副作用。
        Recycle();
    }

    /// <summary>
    /// 杀怪掉落入场：装备从怪身体中心出发，走一条小抛物线落到怪脚下的落点。
    /// 与天降共用同一段时长，落地后的挤压 / 弹跳 / 停稳 / 吸收链完全不变。
    /// </summary>
    IEnumerator CoBurstOut()
    {
        Vector3 start = _burstCenter - _land;
        float t = 0f;
        while (t < FALL_SEC)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / FALL_SEC);
            float ease = 1f - (1f - u) * (1f - u);       // 出膛快、落点稳
            Vector3 p = Vector3.Lerp(start, Vector3.zero, ease);
            float arc = Mathf.Sin(u * Mathf.PI);
            p.y += arc * BURST_ARC_HEIGHT;
            p.x += _burstDir * arc * BURST_SIDE_KICK;
            SetItemOffset(p);
            yield return null;
        }
        SetItemOffset(Vector3.zero);
    }

    IEnumerator CoSquash()
    {
        float t = 0f;
        while (t < SQUASH_SEC)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / SQUASH_SEC);
            // 0→0.4 压到最扁，0.4→1 恢复原状
            float k = u < 0.4f ? u / 0.4f : 1f - (u - 0.4f) / 0.6f;
            SetItemScale(Mathf.Lerp(1f, SQUASH_X, k), Mathf.Lerp(1f, SQUASH_Y, k));
            yield return null;
        }
        SetItemScale(1f, 1f);
    }

    /// <summary>一次小跳：标准抛物线 4h·u(1-u)，落地收回零点。</summary>
    IEnumerator CoHop(float height, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            float y = 4f * height * u * (1f - u);
            SetItemOffset(Vector3.up * y);
            yield return null;
        }
        SetItemOffset(Vector3.zero);
    }

    /// <summary>出现弹开曲线：0 → 过冲到 <see cref="BEAM_POP_OVERSHOOT"/> → 1（0.65 处过冲最大）。</summary>
    static float BeamPop(float u)
    {
        if (u < 0.65f) return Mathf.Lerp(0f, BEAM_POP_OVERSHOOT, u / 0.65f);
        return Mathf.Lerp(BEAM_POP_OVERSHOOT, 1f, (u - 0.65f) / 0.35f);
    }

    /// <summary>
    /// 光柱出现：从 <see cref="BEAM_DROP_FROM"/> 高处砸到地面，同时整体弹开；落定后接一次白光爆闪。
    /// 地面光环同步张开（和柱共用同一条曲线，看起来像同一下砸出来的）。
    /// </summary>
    IEnumerator CoBeamAppear(bool fromSky = true)
    {
        if (_beam == null) yield break;

        Vector3 beamHome = _beam.transform.localPosition;

        float t = 0f;
        while (t < BEAM_DROP_SEC)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / BEAM_DROP_SEC);

            _beam.transform.localPosition = fromSky
                ? beamHome + Vector3.up * Mathf.Lerp(BEAM_DROP_FROM, 0f, u * u)
                : beamHome;
            _beam.transform.localScale = _beamTargetScale * BeamPop(u);
            if (_ring != null) _ring.transform.localScale = _ringTargetScale * BeamPop(u);

            // 只压地面那套光。外发光不走这条：它有自己的出现曲线（CoHaloAppear，落地才涨），
            // 早期两者共用一条倍率，结果落地那一帧外发光被一起压到 0、闪灭一下又淡回来（自检修掉的 bug）。
            SetGroundLightAlphaMul(Mathf.Lerp(0f, 1f, u));
            yield return null;
        }

        _beam.transform.localPosition = beamHome;
        _beam.transform.localScale = _beamTargetScale;
        if (_ring != null) _ring.transform.localScale = _ringTargetScale;
        SetGroundLightAlphaMul(1f);

        // 落地爆闪：叠一层同图副本，亮度从峰值按平方曲线快速回落（起手满亮 = 硬切的「啪」）。
        // 老实现是给 alpha 乘 2，被 Clamp01 钳成 8% 幅度，等于没闪 —— 见 LAND_FLASH_SEC 注释。
        float ft = 0f;
        while (ft < LAND_FLASH_SEC)
        {
            float step = Mathf.Clamp01(ft / LAND_FLASH_SEC);
            float k = (1f - step) * (1f - step);
            SetFlashMul(k);

            float grow = Mathf.Lerp(FLASH_SCALE_FROM, FLASH_SCALE_TO, step);
            if (_beamFlash != null) _beamFlash.transform.localScale = _beamTargetScale * grow;
            if (_ringFlash != null) _ringFlash.transform.localScale = _ringTargetScale * grow;

            ft += Time.unscaledDeltaTime;
            yield return null;
        }
        SetFlashMul(0f);
        if (_beamFlash != null) _beamFlash.transform.localScale = Vector3.zero;
        if (_ringFlash != null) _ringFlash.transform.localScale = Vector3.zero;
    }

    /// <summary>
    /// 逐帧播放光柱 / 光环（同一帧号）。素材是 64 帧 30fps 的无缝循环，一轮约 2.13 秒。
    /// 帧数据里光柱与光环是分开的两张 sheet，尺寸不同但帧数一致，切帧时按各自 cell 切。
    /// <para>爆闪副本跟着同帧换图，否则它停在落地那一帧、和本体错开。</para>
    /// </summary>
    IEnumerator CoFlipbook()
    {
        if (_beamFrames == null || _beamFrames.Length == 0) yield break;
        float step = 1f / Mathf.Max(1f, BEAM_FPS);

        while (true)
        {
            _frameTimer += Time.unscaledDeltaTime;
            if (_frameTimer >= step)
            {
                _frameTimer -= step;
                _frameIndex = (_frameIndex + 1) % _beamFrames.Length;
                var sp = _beamFrames[_frameIndex];
                if (_beam != null) _beam.sprite = sp;
                if (_beamFlash != null) _beamFlash.sprite = sp;
                if (_ringFrames != null && _frameIndex < _ringFrames.Length)
                {
                    var rsp = _ringFrames[_frameIndex];
                    if (_ring != null) _ring.sprite = rsp;
                    if (_ringFlash != null) _ringFlash.sprite = rsp;
                }
            }
            yield return null;
        }
    }

    /// <summary>
    /// 收光：地面那套品质光（光柱 + 地面光环 + 爆闪副本）在 <see cref="LIGHT_CUT_SEC"/> 内淡出并关闭，
    /// 与 <see cref="CoAbsorb"/> 同一帧开始并行。<b>贴身外发光（halo）不在此列</b>——它跟着图标一起飞（主人拍板）。
    /// <para>池化后这里改成「整组 SetActive(false)」而不是 Destroy：节点常驻，下次掉落直接复用。</para>
    /// </summary>
    IEnumerator CoLightCut()
    {
        // 【2026-12-15】阴影与地面光同一时刻收：白 / 绿品质没有光柱（原来这里直接 yield break），
        // 但地上的黑影也必须随起飞消失，不能留在地面等 Recycle。
        float shadowAtStart = _shadowMul;
        bool hasLight = _hasGroundLight && _beam != null;
        Vector3 beamBase = hasLight ? _beam.transform.localPosition : Vector3.zero;
        Vector3 ringScale = hasLight && _ring != null ? _ring.transform.localScale : Vector3.one;

        float t = 0f;
        while (t < LIGHT_CUT_SEC)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / LIGHT_CUT_SEC);
            _shadowMul = shadowAtStart * (1f - u);
            if (hasLight)
            {
                _beamPoolMul = 1f - u;
                if (_beam != null) _beam.transform.localPosition = beamBase + Vector3.up * (LIGHT_CUT_RISE * u);
                if (_ring != null) _ring.transform.localScale = ringScale * (1f - u);
            }

            ApplyAlpha();
            yield return null;
        }

        _shadowMul = 0f;
        if (hasLight) _beamPoolMul = 0f;
        ApplyAlpha();

        // 收干净就整组关掉（别留在地面，下一局 / 换关也不能有残影）；节点本身留着给下次复用
        if (hasLight && _lightRoot != null) _lightRoot.gameObject.SetActive(false);
        if (hasLight)
        {
            _beamPoolMul = 1f;
            _hasGroundLight = false;
        }
    }

    /// <summary>飞向英雄胸口：目标每帧实时取（英雄可能在走）；只动物品，地面光已由 <see cref="CoLightCut"/> 撤掉。</summary>
    IEnumerator CoAbsorb()
    {
        float lightMulAtStart = _lightMul;
        float t = 0f;
        while (t < ABSORB_SEC)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / ABSORB_SEC);

            Vector3 to = AbsorbTarget();
            Vector3 p = Vector3.Lerp(_land, to, u);
            p.y += Mathf.Sin(u * Mathf.PI) * ABSORB_ARC;
            // 根节点不动（地面），只把 Item 拖到英雄身上
            SetItemOffset(p - _land);

            float s = Mathf.Lerp(1f, ABSORB_END_SCALE, u);
            SetItemScale(s, s);

            // 呼吸倍率平滑回 1，避免起飞那一帧外发光亮度跳变
            SetLightAlphaMul(Mathf.Lerp(lightMulAtStart, 1f, Mathf.Clamp01(u / 0.25f)));

            // 名字比本体先退干净（本体缩到 0.12 会把字糊成一团，所以名字只淡出不缩小）
            _nameAlphaMul = 1f - Mathf.Clamp01(u / 0.6f);
            ApplyNameAlpha();

            _globalAlpha = 1f - u;
            ApplyAlpha();
            yield return null;
        }
    }

    /// <summary>
    /// 「留着旧的」收尾：就地把图标缩没 + 整体淡出，不产生位移（区别于 <see cref="CoAbsorb"/> 的飞行）。
    /// 时长沿用 <see cref="ABSORB_SEC"/> 的量级，观感是「那件在地上淡掉了」。
    /// </summary>
    IEnumerator CoDismissInPlace()
    {
        float t = 0f;
        const float dismissSec = 0.28f;
        while (t < dismissSec)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dismissSec);
            float s = Mathf.Lerp(1f, ABSORB_END_SCALE, u);
            SetItemScale(s, s);
            _nameAlphaMul = 1f - u;
            ApplyNameAlpha();
            _globalAlpha = 1f - u;
            ApplyAlpha();
            yield return null;
        }
    }

    Vector3 AbsorbTarget()
    {
        // 【2026-12-13 主人拍板】有外部终点（装备栏槽位世界坐标）就飞那里 —— 抽奖装备统一「飞进装备栏」；
        // 没给（兜底/旧调用）才维持飞向英雄胸口。
        // ⚠ 只取槽位的 x/y，z 压回落点平面（_land.z）：装备栏是 ScreenSpaceCamera（planeDistance=100），
        //   其世界坐标 z 在相机前约 90；正交相机下屏幕位置只由 x/y 决定，直接把 sprite 拖到那个 z
        //   会贴到相机平面附近（深度/裁剪风险）。压回战斗平面视觉一致且安全。
        if (_absorbTargetOverride.HasValue)
        {
            var t = _absorbTargetOverride.Value;
            return new Vector3(t.x, t.y, _land.z);
        }

        var hero = Hero.Instance;
        if (hero == null) return _land + Vector3.up * 1f;
        float y = UnitBase.GROUND_Y + hero.LaneY + ABSORB_TARGET_Y;
        return new Vector3(hero.transform.position.x, y, 0f);
    }

    // ============================================================
    // 小工具
    // ============================================================

    /// <summary>
    /// 落点横向错开的最小间距（世界单位）与候选偏移序列。
    /// 2027-01-01 主人报「瞬间清完一波怪 装备一件一件掉落很怪 要一起出现」：多件掉落同帧落地后，
    /// 如果都钉在同一个怪脚下会完全叠住看不出有几件，这里按「已有存活掉落物」的落点依次错开。
    /// </summary>
    const float DROP_MIN_SPACING_X = 0.88f;
    static readonly float[] DROP_STACK_OFFSETS = { 0f, 0.9f, -0.9f, 1.8f, -1.8f, 2.7f, -2.7f, 3.6f, -3.6f };

    /// <summary>
    /// 把本场落点挪到离同层其它存活掉落物最远的空位（只改落点 / 地面点，不改蹦出起点 _burstCenter）。
    /// 全部候选都被占时用最后一个候选；结果钳在战斗可视范围内（避免错开后被推出屏幕）。
    /// </summary>
    void ApplyStackAvoidOffset()
    {
        float baseX = _land.x;
        float groundY = _groundPoint.y;
        float chosen = baseX;
        for (int k = 0; k < DROP_STACK_OFFSETS.Length; k++)
        {
            float x = baseX + DROP_STACK_OFFSETS[k];
            chosen = x;
            if (IsDropSlotFree(x, groundY)) break;
        }
        BattleManager.GetBattleVisibleX(out float minX, out float maxX, 0.45f);
        if (maxX > minX) chosen = Mathf.Clamp(chosen, minX, maxX);
        float dx = chosen - baseX;
        if (Mathf.Abs(dx) < 0.0001f) return;
        _land.x += dx;
        _groundPoint.x += dx;
    }

    /// <summary>该横坐标是否还没被其它存活掉落物占着（同层 ±1.5 高度范围内比横向间距）。</summary>
    static bool IsDropSlotFree(float x, float groundY)
    {
        for (int i = 0; i < _alive.Count; i++)
        {
            var other = _alive[i];
            if (other == null) continue;
            if (Mathf.Abs(other._groundPoint.y - groundY) > 1.5f) continue;
            if (Mathf.Abs(other.transform.position.x - x) < DROP_MIN_SPACING_X) return false;
        }
        return true;
    }

    /// <summary>有品质光的档位：稀有 / 史诗 / 传奇。普通（白）与优秀（绿）没有 —— 主人拍板。</summary>
    static bool HasQualityGlow(Rarity r)
        => r == Rarity.Rare || r == Rarity.Epic || r == Rarity.Legendary;

    /// <summary>图标按目标世界宽度缩放后的半高（世界单位）：落点中心高度按它抬，保证底边贴地。</summary>
    static float IconWorldHalfHeight(Sprite sp, float worldWidth)
    {
        if (sp == null) return 0f;
        var b = sp.bounds.size;
        if (b.x <= 0.0001f) return 0f;
        return worldWidth * (b.y / b.x) * 0.5f;
    }

    /// <summary>落点：英雄前方（按朝向），钳在战斗可视范围内；中心按 <paramref name="landLift"/>（图标半高）落地，底边贴地。</summary>
    static Vector3 ResolveLandPoint(float landLift)
    {
        var hero = Hero.Instance;
        float hx = hero != null ? UnitBase.GetCombatX(hero) : 0f;
        float dir = hero != null && hero.facingDir < 0 ? -1f : 1f;
        BattleManager.GetBattleVisibleX(out float minX, out float maxX, 0.95f);
        float x = Mathf.Clamp(hx + dir * LAND_AHEAD, minX, maxX);
        float groundY = UnitBase.GROUND_Y + (hero != null ? hero.LaneY : 0f);
        return new Vector3(x, groundY + landLift, 0f);
    }

    /// <summary>
    /// 取装备图标：<b>直接走 <see cref="EquipIcons.Resolve"/></b>（全项目唯一出口）。
    /// 这里原本自己抄了一份「icon → 模板 icon → iconFileName」的兜底，少了两条（templateId 去 equip_ 前缀、
    /// 回写 eq.icon 缓存），于是同一件装备在背包里显示得出来、在掉落里却报「找不到图标」——
    /// 自检时合并回唯一出口，别再在别处抄第二份。
    /// </summary>
    static Sprite ResolveIcon(EquipInstance eq) => EquipIcons.Resolve(eq);

    // 素材加载 / 加色材质都在 EquipGroundDropFx.Textures.cs（贴图是现成素材，不程序生成）

    void SetItemScale(float sx, float sy)
    {
        if (_itemRoot != null) _itemRoot.localScale = new Vector3(sx, sy, 1f);
    }

    /// <summary>移动物品（相对落地点的世界偏移）；根节点与光柱 / 光池保持不动。</summary>
    void SetItemOffset(Vector3 worldOffset)
    {
        if (_itemRoot != null) _itemRoot.localPosition = worldOffset;
    }

    // 装备名（构建 / 淡入 / 每帧跟随）在 EquipGroundDropFx.Name.cs

    // 亮度分档 / 倍率 / ApplyAlpha 都在 EquipGroundDropFx.Alpha.cs
}
