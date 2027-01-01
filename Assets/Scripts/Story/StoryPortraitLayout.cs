using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剧情对话立绘：原尺寸 × 屏幕系数（720×1280 基准，只放大不缩小）+ 上方高度比例裁切；单/双仅水平槽位不同。
/// 2026-09-28 主人推翻旧规「禁止按屏幕比例缩放」：大分辨率机型立绘等比放大，标准屏效果不变。
/// </summary>
public static class StoryPortraitLayout
{
    public enum Mode
    {
        SoloCentered,
        DualSplit
    }

    public struct Profile
    {
        /// <summary>
        /// 底部锚定布局的调参基准：0.72 时代审定效果时的可见高度比例。
        /// 实际裁切窗走 <see cref="StoryPortraitLayout.GetClipHeightFrac"/>（坐姿=1 整图，其余=0.72 原位）；
        /// 仅坐姿（窗=整图）由 Presenter 按差值下移底边、保住审定过的可见顶边（见 StoryPortraitPresenter.ResolveBottomY）。
        /// </summary>
        public float clipHeightFrac;
        /// <summary>已废弃：立绘不再按屏幕比例缩放，保留字段避免旧引用报错。</summary>
        public float screenHeightFrac;
        /// <summary>已废弃：裁切宽=原图宽。</summary>
        public float slotClipWidthFrac;
        /// <summary>已废弃：裁切宽=原图宽。</summary>
        public float centerClipWidthFrac;
        public float bottomScreenFrac;
        public float bottomOffsetPx;
        public float dialogueTopGapPx;
    }

    /// <summary>引导期主要 NPC（全身立绘）。</summary>
    public static readonly string[] TutorialCastIds =
    {
        StoryPortraits.GuildMasterSitting,
        StoryPortraits.ReceptionistSitting,
        StoryPortraits.Player,
        StoryPortraits.LaoDun,
    };

    /// <summary>剧情立绘标准：原图像素 + 上方裁切，不缩放。</summary>
    public static Profile Unified => new Profile
    {
        clipHeightFrac = 0.72f,
        screenHeightFrac = 0.92f,
        slotClipWidthFrac = 0.52f,
        centerClipWidthFrac = 0.92f,
        bottomScreenFrac = 0.17f,
        bottomOffsetPx = -48f,   // 【2026-11-04 主人报「全身立绘剧情时人物偏下」】-88→-48，全体立绘基准上移 40 设计像素；坐姿 +100 修正表未动，坐姿净位置同步上移 40
        dialogueTopGapPx = 2f
    };

    /// <summary>
    /// 坐姿桌面场景立绘专属附加位移（设计画布像素；负 = 更靠下，正 = 往上回抬）。
    /// 2026-10-15 主人拍板：会长/前台小姐换坐姿图后，整张图底边要贴在对话框顶
    /// （图整体在对话框上方，不内藏进框）；其他角色不在此表（偏移 0，照旧）。
    /// 微调位置只改这一个字典的数值。现值 +100 = 抵消标准公式自带的 -88 内藏与 +2 间隙后，
    /// 底边落在对话框顶上方约 14px（留小缝），框变高时自动跟随。
    /// 2026-10-15 补记：裁切窗开到整图后，Presenter 已按 (1-0.72)×图高把真底边下移（「遮罩往下还原」），
    /// 新露出的坐姿下半身垂到对话框后面由框遮挡；本表 +100 仍按 0.72 时代审定过的「可见底边」口径调参。
    /// </summary>
    public static readonly Dictionary<string, float> DeskPortraitBottomOffsetPx = new Dictionary<string, float>
    {
        { StoryPortraits.GuildMasterSitting, 100f },
        { StoryPortraits.ReceptionistSitting, 100f },
    };

    /// <summary>查某个立绘 ID 的专属下移量；不在表内返回 0（其他角色照旧）。</summary>
    public static float GetBottomOffsetPx(string portraitId)
    {
        if (string.IsNullOrEmpty(portraitId)) return 0f;
        return DeskPortraitBottomOffsetPx.TryGetValue(portraitId, out var off) ? off : 0f;
    }

    /// <summary>
    /// 引导局坐姿立绘额外上抬（2026-10-15 主人拍板：只有引导时会长/前台小姐的 RightPortrait
    /// 往上移 80，其他人物剧情照旧）。门槛＝引导档案位未完成（StoryProgress.TutorialDone=false）
    /// 且 id 在坐姿名单 DeskPortraitBottomOffsetPx 内；引导结束后（含主线会长对话）一律 0。
    /// RightPortrait 节点在「单人居中」（Slot.Center 复用右槽图）与「双人右槽」（Slot.Right）两种摆法都会命中。
    /// 【2026-11-07 主人当场「引导时会长和前台小姐的坐姿立绘往下20」】上抬 80 → 60，
    /// 即引导期这两张坐姿立绘净下移 20 设计像素；其他人物、引导结束后的剧情一律不受影响。
    /// 【2026-12-12 主人「引导前台小姐和会长下移10」】60 → 50，再净下移 10 设计像素。
    /// </summary>
    public const float TutorialDeskLiftPx = 50f;

    public static float GetTutorialDeskLiftPx(string portraitId)
    {
        if (StoryProgress.TutorialDone) return 0f;
        if (string.IsNullOrEmpty(portraitId)) return 0f;
        return DeskPortraitBottomOffsetPx.ContainsKey(portraitId) ? TutorialDeskLiftPx : 0f;
    }

    /// <summary>
    /// 【仅剧情对话立绘（DialogueUI → StoryPortraitPresenter 链路）适用；别处遮罩不受本条约束、照旧不要动】
    /// 立绘「扩窗前基准窗高」比例：坐姿（DeskPortraitBottomOffsetPx 名单内）=1 整图，其余（站立全身）=0.72。
    /// 0.72 是 2026-10-15 主人审定的可见高度基准，仍决定图片顶边初始位置、ResolveBottomY 的顶部封顶
    /// 和坐姿下移补偿（Presenter 里几处都按这个值算），别随便改。
    /// 【2026-11-09 主人拍板「上和左右都不要有裁边，只有下面有裁边」，只覆盖剧情立绘这块的 10-15 旧规】
    /// StoryPortraitPresenter.ExpandClipEdges 会把裁切窗的上 / 左 / 右三边推到画布外，只留底边一条切线；
    /// 底边 y 由 ResolveBottomY 定（与 11-04 定稿一致），一律不要挪。
    /// 所以这里返回的不再是「实际可见裁切比例」，只是扩窗前的基准窗高。
    /// 调人物上下只动图片自己的 anchoredPosition.y：站立 GetStandingLiftPx(+50)，
    /// 坐姿 DeskPortraitBottomOffsetPx / TutorialDeskLiftPx；不要挪遮罩底边、也不要另开遮罩尺寸旋钮凑位置。
    /// 其它界面（角色看板 / 酒馆 / 主界面等）的遮罩与立绘排版不在此列，一律没动也不要动。
    /// </summary>
    public static float GetClipHeightFrac(string portraitId)
    {
        if (string.IsNullOrEmpty(portraitId)) return 0.72f;
        return DeskPortraitBottomOffsetPx.ContainsKey(portraitId) ? 1f : 0.72f;
    }

    /// <summary>
    /// 站立（全身）立绘在剧情里往上挪的量（设计画布像素）。
    /// 2026-11-09 主人「让所有站立的立绘在剧情的时候往上 50」：只加在立绘图片自己的 anchoredPosition.y 上，
    /// 遮罩底边不动；裁切窗的上 / 左 / 右三边由 StoryPortraitPresenter.ExpandClipEdges 推到画布外。
    /// 引导期两张坐姿（DeskPortraitBottomOffsetPx 名单）返回 0，位置保持原位不动。
    /// 判定与 GetClipHeightFrac / GetTutorialDeskLiftPx 同源（同一张坐姿名单）。
    /// </summary>
    public const float StandingPortraitLiftPx = 50f;

    /// <summary>查某个立绘的站立上抬量；坐姿 0，其余（含 id 为空的默认站立）50。</summary>
    public static float GetStandingLiftPx(string portraitId)
    {
        if (string.IsNullOrEmpty(portraitId)) return StandingPortraitLiftPx;
        return DeskPortraitBottomOffsetPx.ContainsKey(portraitId) ? 0f : StandingPortraitLiftPx;
    }

    /// <summary>
    /// 情报对话立绘归一化：角色「内容包围盒」相对整图的比例（PNG 像素实测，非估算）。
    /// 立绘显示尺寸原本 = 整张 sprite 像素 × 屏幕系数，但各图透明留白量差很多 ——
    /// 留白多的图角色实际就看着偏小、偏下。这就是「人物大小不一致 / 玩家偏小偏下」的根因。
    /// 实测：
    ///   独眼 C004   687×1035，角色 y[25..993]  → 角色高 968，脚下留白 42
    ///   玩家 player 1171×1345，角色 y[213..1277] → 角色高 1064，脚下留白 68，头顶留白 213
    ///   酒吧老板娘  440×1143，整张不透明（无留白，角色即全图）
    /// 2026-10-15 主人报「人物现在大小不一致」「玩家的形象偏小偏下」。
    /// </summary>
    public struct PortraitContentFit
    {
        /// <summary>角色内容高 / 整图高。</summary>
        public float charHeightFrac;
        /// <summary>角色脚底以下的留白 / 整图高（用于脚底对齐）。</summary>
        public float belowFrac;
    }

    /// <summary>归一化后角色统一像素高（设计基准 1280 屏）。11-04 取独眼实测 968；【2026-11-16 主人拍板「剧情立绘统一放大 10%」】968 → 1064.8。</summary>
    public const float PortraitTargetCharHeightPx = 1064.8f;

    /// <summary>
    /// 【2026-11-16 主人「除了引导的前台小姐和会长」】引导坐姿两图（guildmaster_sitting / receptionist_sitting）
    /// 保持放大前的 968 审定值不放大；其余剧情立绘走放大后的 <see cref="PortraitTargetCharHeightPx"/>（1064.8）。
    /// 判定与 GetClipHeightFrac / GetStandingLiftPx 同源：DeskPortraitBottomOffsetPx 名单。
    /// </summary>
    public const float DeskPortraitTargetCharHeightPx = 968f;

    /// <summary>查某个立绘的归一化目标高：坐姿两图 968，其余 1064.8。</summary>
    public static float GetTargetCharHeightPx(string portraitId)
    {
        if (!string.IsNullOrEmpty(portraitId) && DeskPortraitBottomOffsetPx.ContainsKey(portraitId))
            return DeskPortraitTargetCharHeightPx;
        return PortraitTargetCharHeightPx;
    }

    /// <summary>脚底对齐基准：角色脚底距图底的统一像素 = 独眼实测 42px。</summary>
    public const float PortraitFootBaselinePx = 42f;

    /// <summary>
    /// 【2026-12-17 主人拍板「剧情立绘对齐脚底」】表内站立立绘统一脚底基准 = 对话框顶 + 此间隙（设计像素，应用时 ×ResolvePortraitScale）。
    /// 仅对 PortraitContentFits 表内、非坐姿的站立立绘生效；标准屏实际会被顶部安全线
    /// （canvasH - 24×scale - 归一化身高）钳住。要微调整体上下只改这一个数，别动 GetTargetCharHeightPx。
    /// </summary>
    public const float FootBaselineGapPx = 0f;

    /// <summary>
    /// 【2026-12-17 主人报 1080×1920 下「人物太往上了，头顶都快出屏了」】表内站立立绘顶部安全边距（设计像素，应用时 ×scale）。
    /// 旧口径只有 24px，人物顶到屏幕顶；改为 112px 后脚底回落到 103 左右（≈10-15 审定过的赛琳站位），
    /// 头顶距屏顶约 8.7%。要整体上下微调只改这一个数。
    /// </summary>
    public const float StandingPortraitTopMarginPx = 112f;

    // ──────────────────────────────────────────────────────────────────────────
    // 【2026-12-17 主人「立绘能不能再小点、再往下点、改成半身像那种」】
    // 站立剧情立绘「半身构图」一组旋钮，只作用于 PortraitContentFits 表内、非坐姿的站立立绘
    // （Presenter.ApplySlot 里 hasFit && clipFrac<0.99 的分支）。坐姿两图走原路径，不受影响。
    // 几何口径（720×1280 设计像素，运行时 ×ResolvePortraitScale）：
    //   裁切线（PortraitClip 底边，ExpandClipEdges 只向上扩窗、底边不动）对齐「对话框顶 + CutVsBoxTopPx」；
    //   图片在裁切窗内的 y 由 CropBodyFrac 反解，让角色身上该比例位置落在裁切线上
    //   （0=脚底，0.55≈腰，0.65≈胸），视觉上就是角色从对话框后面探出半身。
    // 微调顺序建议：大小改 StandingBustScale → 裁切高低改 CropBodyFrac → 整体上下改 VerticalNudgePx。
    // ──────────────────────────────────────────────────────────────────────────

    /// <summary>半身构图总开关：false = 回到 2026-12-17 早些时候的全身脚底对齐口径（仅留档回退用）。</summary>
    public const bool StandingBustFramingEnabled = true;

    /// <summary>
    /// 半身模式立绘额外缩放（在归一化统一身高 PortraitTargetCharHeightPx=1064.8 之上再乘一次）。
    /// 1=不额外缩。2026-12-17 第二轮：0.85 太小，取旧全身(1.0)与半身首版(0.85)中间值 0.92。
    /// 【2026-12-20 主人「立绘再往上 40 再放大 10%」】0.92 × 1.1 = 1.012；
    /// 【2026-12-20 主人「再放大 10%」】1.012 × 1.1 = 1.1132（全屏统一，累计 ×1.21）。
    /// 主人说「再小/再大一点」优先改这一个（建议步进 0.03）。
    /// </summary>
    public const float StandingBustScale = 1.1132f;

    /// <summary>
    /// 裁切线落在角色身高的比例（从脚底量）：腰≈0.55、胸≈0.65。
    /// 值越大＝人物越往下沉；值越小＝裁切位下移到胯、人物整体上移。
    /// 2026-12-17 第二轮：0.55 太下，取中间值 0.42（还想上移就继续调小）。
    /// </summary>
    public const float StandingBustCropBodyFrac = 0.42f;

    /// <summary>
    /// 裁切线相对对话框顶的位置（设计像素，应用时 ×scale）：裁切Y = 框顶 + 此值。
    /// 2026-12-17 第二轮：-8 太浅、mask 悬在面板上方导致立绘与面板之间露缝，
    /// 改为 -50 把硬裁切线压进对话框不透明区域；还露缝就继续往负调（-70/-90）。
    /// </summary>
    public const float StandingBustCutVsBoxTopPx = -50f;

    /// <summary>
    /// 半身构图整体垂直微调（设计像素，应用时 ×scale），只加在「图片自己」的 anchoredPosition.y 上。
    /// 🔴 严禁把这个值加到遮罩底边 bottomY（2026-12-20 踩坑）：bottomY = 对话框顶的硬裁切线，
    /// 一挪遮罩就与对话框脱开露缝。上移人物只能改图片的 y，遮罩底边恒定 cutY 不动。
    /// 负值＝整体再往下；正值＝上移（建议步进 20）。
    /// 【2026-12-20「立绘再往上 40 再放大 10%」】0 → 40；【同日「再往上 20」】40 → 60；
    /// 【同日「上移改成 100」】60 → 100。
    /// </summary>
    public const float StandingBustVerticalNudgePx = 100f;

    /// <summary>
    /// 【2026-12-20 用户反馈「高分辨率下人物有点低、有点小」】瘦屏额外放大：
    /// 在 StandingBustScale 之上按 (k-1) 线性叠加，k = canvasH / DESIGN_HEIGHT（逻辑画布高/设计高）。
    /// 标准屏 k=1 恒乘 1，效果完全不变；20:9 屏（k≈1.25）额外放大约 15%。
    /// 想再大调大此数（建议步进 0.2），想小调小；只作用于半身构图分支。
    /// 【2026-12-20 主人「剧情人物立绘在瘦屏显得过小，按中间值定」】0.6 → 0.9（0.6 与 1.2 的中点）：
    /// k≈1.16 的瘦屏放大约 14.4%（原 0.6 只有 9.7% 看不出，1.2 的 19% 又偏大），折中到看得清又不夸张。
    /// </summary>
    public const float TallScreenBustScaleBoost = 0.9f;

    /// <summary>
    /// 【2026-12-20 同上】瘦屏半身裁切位下移量，按 (k-1) 线性：cropBody -= (k-1) × 此值。
    /// 裁切位越靠脚＝露出越多＝头顶越高（视觉上「上移」），且不挪裁切线、不露脚、不与对话框露缝。
    /// 标准屏 k=1 恒 0；20:9 屏（k≈1.25）把 cropBody 从 0.42 降到约 0.32。
    /// 想再往上（露更多）调大此数，想收回调小。
    /// 【2026-12-20 主人「按中间值定」】0.4 → 0.55（0.4 与 0.7 的中点）：配合放大让头顶适度抬一截，
    /// k≈1.16 的瘦屏头顶约上移 55px（0.7 的 70px 偏高），折中更稳。
    /// </summary>
    public const float TallScreenBustCropReduce = 0.55f;

    /// <summary>没有对话框引用时的裁切线兜底高度（占逻辑画布高比例，0.33≈标准屏的对话框顶位置）。</summary>
    public const float StandingBustNoBoxCutScreenFrac = 0.33f;

    /// <summary>
    /// 瘦屏立绘自适应放大（2026-10-19 主人：大分辨率手机立绘偏下，放大+上移试试水）。
    /// 只对逻辑高 &gt; 1280 的瘦屏生效（matchWidthOrHeight=0 按宽匹配后逻辑高被拉长）：
    /// 实际 scale = k × (1 + (k-1) × 此值)，k = 逻辑高/1280。
    /// 0.5 → 20:9 屏（k=1.25）额外放大 12.5%；标准 9:16 屏 k=1 恒乘 1，效果与现在完全一致。
    /// 调参只改这一个数。
    /// </summary>
    public const float TallScreenScaleBoost = 0.5f;

    /// <summary>
    /// 【2026-12-25 主人「可以再把立绘放大一点」】剧情立绘统一放大系数（标准屏与瘦屏同乘，
    /// 作用于 StoryPortraitPresenter.ResolvePortraitScale 的最终返回）。
    /// 1.1 = 在「按整图分辨率」口径上整体再放大 10%；想再大/再小只改这一个数（建议步进 0.05）。
    /// </summary>
    public const float PortraitGlobalScale = 1.1f;

    /// <summary>
    /// 【2026-12-25 主人「连脚底的位置都没对齐」】按整图分辨率显示时的脚底对齐基准：
    /// 底部透明留白占整图高的比例（前台站姿实测 26/1345）。
    /// 只用于纯位置补偿（不缩放尺寸），抵消各图底部留白差异，让脚底与对话框裁切位对齐。
    /// </summary>
    public const float FootBaselineBelowFrac = 26f / 1345f;

    /// <summary>
    /// 【2026-12-25 主人「还是小，我要视觉上跟以前一样大」】站立立绘在「按整图分辨率」口径上的额外放大系数。
    /// 只作用于站立立绘的半身构图定位（StoryPortraitPresenter.standingBust），坐姿两图不乘，保持原大小。
    /// 1.48 × PortraitGlobalScale(1.1) ≈ 1.63，把 1024 上限压缩后的站姿人物放大回旧半身构图的视觉体量；
    /// 尺寸仍严格按整图分辨率等比缩放，不做内容包围盒归一化。想再大/再小只改这一个数（步进 0.05）。
    /// </summary>
    public const float StandingResolutionBustScale = 1.48f;

    /// <summary>
    /// 瘦屏立绘自适应上移（设计 1280 基准像素）：bottomY += (k-1) × 此值。
    /// 440 → 20:9 屏（k=1.25）上移 110px。标准屏 k=1 恒 0。调参只改这一个数。
    /// </summary>
    public const float TallScreenLiftPx = 440f;

    /// <summary>
    /// 瘦屏顶部封顶线放宽上限（防裁头，2026-10-19）：立绘顶边最多出屏 24px。
    /// 瘦屏上立绘顶边基本都贴着封顶线，「再往上移」实际由封顶线放宽量决定；
    /// 但独眼这类头顶透明留白小的图（原始留白约 25px）放宽过大必裁发梢，故封顶。
    /// 48 → 顶边最多到 canvasH - 24 + 48，即出屏 24px &lt; 独眼放大后留白约 35px，头发不裁伤。
    /// </summary>
    public const float TallScreenTopMaxLiftPx = 48f;

    /// <summary>
    /// 各立绘「头顶透明留白」实测像素（PNG 原图像素，数据来源同 PortraitContentFits 注释的实测值）。
    /// 2026-10-23 主人拍板：瘦屏立绘再上抬 —— 顶部封顶按各图头顶留白个体化：
    /// 留白大的图（玩家 213px）可以吃满上移量，留白小的图（独眼 25px）维持原封顶防裁发梢。
    /// 不在表内的立绘一律按 <see cref="TallScreenTopMaxLiftPx"/> 兜底；标准屏（k=1）行为不变。
    /// </summary>
    public static readonly Dictionary<string, float> PortraitHeadWhitespacePx = new Dictionary<string, float>
    {
        { "npc_duyan", 25f },
        { "player", 213f },
        { "landlady", 0f },
        // 【2026-11-04】随内容表补齐的头顶留白实测（原始像素）；hunter/guildmaster_sitting/receptionist_sitting top=0 与兜底 48 等效不列
        { "laodun", 147f },
        { "xiaomei", 241f },
        { "npc_xiaomei", 241f },
        { "altor", 147f },
        { "grey", 107f },
        { "npc_grey", 107f },
        { "melissa", 143f },
        { "guildmaster_hidden", 45f },
        { "guildmaster", 74f },       // 【2026-11-04 站姿改造】站姿图 top=74（原 guildmaster_open）
        { "receptionist", 170f },     // 【2026-11-04 站姿改造】站姿图 top=170
    };

    /// <summary>
    /// 瘦屏顶部封顶个体化查询：头顶留白 × 屏幕系数 − 8px 安全边，与 <see cref="TallScreenTopMaxLiftPx"/> 取大者。
    /// scale 必须与 ApplySlot 定尺寸用的 <see cref="StoryPortraitPresenter.ResolvePortraitScale"/> 同源同值。
    /// </summary>
    public static float GetTopMaxLiftPx(string portraitId, float scale)
    {
        if (string.IsNullOrEmpty(portraitId)) return TallScreenTopMaxLiftPx;
        if (!PortraitHeadWhitespacePx.TryGetValue(portraitId, out var headPx)) return TallScreenTopMaxLiftPx;
        return Mathf.Max(TallScreenTopMaxLiftPx, headPx * Mathf.Max(1f, scale) - 8f);
    }

    public static readonly Dictionary<string, PortraitContentFit> PortraitContentFits = new Dictionary<string, PortraitContentFit>
    {
        { "npc_duyan", new PortraitContentFit { charHeightFrac = 1f, belowFrac = 0f } },   // 【2026-11-04 校正】C004 现图已裁成整图无留白（旧实测 y[25..993] 过期），与 hunter 同图同值
        { "landlady", new PortraitContentFit { charHeightFrac = 1f, belowFrac = 0f } },
        { "player", new PortraitContentFit { charHeightFrac = 1064f / 1345f, belowFrac = 68f / 1345f } },
        // 【2026-11-04 主人拍板「剧情立绘统一 968 + 主线也归一化」】以下按 PIL 实测 alpha 包围盒补齐：
        // laodun=H001、xiaomei=C001、altor=C002、grey=C003、hunter=C004（现图 687×1035 整图无留白）、
        // melissa、guildmaster_hidden 均为 1171×1345 标准图；guildmaster/receptionist 为 2026-11-04 站姿改造后的
        // 站姿图（同 1171×1345 规格），guildmaster_sitting 579×522 / receptionist_sitting 496×456 为引导期坐姿整图
        // 整图即内容（bbox 无留白）——两图此前不在表内且主线不走归一化，是「会长前台剧情偏小且互不一致」的根因。
        { "laodun", new PortraitContentFit { charHeightFrac = 1149f / 1345f, belowFrac = 49f / 1345f } },
        { "xiaomei", new PortraitContentFit { charHeightFrac = 1031f / 1345f, belowFrac = 73f / 1345f } },
        { "npc_xiaomei", new PortraitContentFit { charHeightFrac = 1031f / 1345f, belowFrac = 73f / 1345f } },
        { "altor", new PortraitContentFit { charHeightFrac = 1154f / 1345f, belowFrac = 44f / 1345f } },
        { "grey", new PortraitContentFit { charHeightFrac = 1191f / 1345f, belowFrac = 47f / 1345f } },
        { "npc_grey", new PortraitContentFit { charHeightFrac = 1191f / 1345f, belowFrac = 47f / 1345f } },
        { "hunter", new PortraitContentFit { charHeightFrac = 1f, belowFrac = 0f } },
        { "melissa", new PortraitContentFit { charHeightFrac = 1176f / 1345f, belowFrac = 26f / 1345f } },
        { "guildmaster_hidden", new PortraitContentFit { charHeightFrac = 1262f / 1345f, belowFrac = 38f / 1345f } },
        { "guildmaster", new PortraitContentFit { charHeightFrac = 1233f / 1345f, belowFrac = 38f / 1345f } },   // 站姿实测 y[74..1307]（原 guildmaster_open）
        { "receptionist", new PortraitContentFit { charHeightFrac = 1149f / 1345f, belowFrac = 26f / 1345f } },  // 站姿实测 y[170..1319]（Art portrait_receptionist）
        { "guildmaster_sitting", new PortraitContentFit { charHeightFrac = 1f, belowFrac = 0f } },   // 579×522 坐姿整图（引导期）
        { "receptionist_sitting", new PortraitContentFit { charHeightFrac = 1f, belowFrac = 0f } },  // 496×456 坐姿整图（引导期）
        { "H003", new PortraitContentFit { charHeightFrac = 1131f / 1345f, belowFrac = 47f / 1345f } },   // 2026-11-16 Tuck H003: normalized from MercStand 1131/47; was skipped -> +17% size
        // 【2026-12-31】第 5 关小白（H011）此前漏在表外，掉进旧全路径（不放大、位置偏低、裁切线不随对话框顶），
        // 与玩家等表内角色不是一套构图。实测 MercStand/H011.png 1172×1348 的 alpha 包围盒 y[193..1289]：
        // 角色高 1096、脚下留白 59，补进表内统一走半身构图分支。
        { StoryPortraits.Xiaobai, new PortraitContentFit { charHeightFrac = 1096f / 1348f, belowFrac = 59f / 1348f } },
        // 【2026-12-31】乱入事件反派三人组（MercStand 实测 alpha 包围盒）。此前不在表内、掉进旧全路径，
        // 与玩家等表内站立立绘不是同一套构图；现补入走统一半身构图分支。
        { StoryPortraits.BanditBoss, new PortraitContentFit { charHeightFrac = 1292f / 1348f, belowFrac = 34f / 1348f } },   // y[22..1314]
        { StoryPortraits.BanditWitch, new PortraitContentFit { charHeightFrac = 1176f / 1348f, belowFrac = 34f / 1348f } }, // y[138..1314]
        { StoryPortraits.BanditBlade, new PortraitContentFit { charHeightFrac = 939f / 1348f, belowFrac = 60f / 1348f } },  // y[349..1288]
    };

    /// <summary>
    /// 个别立绘整体额外缩放（乘在原图像素尺寸上）。2026-11-05 主人报「引导的这两个立绘太大」：
    /// 11-04「剧情立绘统一 968」归一化后，引导坐姿两图（charHeightFrac=1 整图）被放大到 968 高，
    /// 引导里显得过大 → 统一缩 20%。只缩显示尺寸，遮罩/位置旋钮（DeskPortraitBottomOffsetPx /
    /// TutorialDeskLiftPx）一律不动。表外立绘 1 = 不缩。
    /// 【2026-11-06 主人再要求小 10%】0.8 × 0.9 = 0.72；遮罩/位置旋钮仍一律不动。
    /// 【2026-12-12 主人「引导前台小姐和会长缩小10%」】0.72 × 0.9 = 0.648；遮罩/位置旋钮仍一律不动。
    /// 【2026-12-25 主人「这个会长这么小，最少要放大一倍」】会长坐姿单独提到 1.6（≈ 0.648 × 2.47，
    /// 按整图分辨率口径放大后可见高度约翻倍）；前台坐姿仍保持 0.648，互不影响。位置旋钮一律不动。
    /// 【2026-12-28 主人「会长立绘有点大了」】1.6 → 1.35（缩约 16%，仍为旧 0.648 的约 2.08 倍）；
    /// 只动这一个数，仍比前台坐姿大、不碰遮罩/位置旋钮。要再收一点建议步进 0.05。
    /// </summary>
    public static readonly Dictionary<string, float> PortraitExtraScale = new Dictionary<string, float>
    {
        { StoryPortraits.GuildMasterSitting, 1.35f },
        { StoryPortraits.ReceptionistSitting, 0.648f },
    };

    /// <summary>查某个立绘的额外缩放；不在表内返回 1（不缩）。</summary>
    public static float GetExtraScale(string portraitId)
    {
        if (string.IsNullOrEmpty(portraitId)) return 1f;
        return PortraitExtraScale.TryGetValue(portraitId, out var s) ? s : 1f;
    }

    /// <summary>查某个立绘 ID 的内容包围盒比例；不在表内返回 false（该立绘不做归一化）。</summary>
    public static bool TryGetContentFit(string portraitId, out PortraitContentFit fit)
    {
        fit = default;
        if (string.IsNullOrEmpty(portraitId)) return false;
        return PortraitContentFits.TryGetValue(portraitId, out fit);
    }

    /// <summary>兼容旧引用。</summary>
    public static Profile Standard => Unified;

    /// <summary>兼容旧引用。</summary>
    public static Profile Dual => Unified;

    public static Profile GetProfile(Mode mode) => Unified;

    public static Mode ModeFromSoloFlag(bool soloCentered) =>
        soloCentered ? Mode.SoloCentered : Mode.DualSplit;
}

