using UnityEngine;

/// <summary>
/// 【全局唯一稀有度配色表】2026-09-17 收敛。
///
/// 收敛前项目里散着 5 份各自硬编码的稀有度色值：
///   MercRarityColors / TavernUnlockUI.RarityColor / GridCellUI.GetRarityColor /
///   EquipDropPopupUI.RarityColor / StageClearEquipUI.RarityColor
/// 结果是同一个佣兵在酒馆显示橙色、在图鉴显示金色；同一件紫装在不同弹窗里紫色不一样。
/// 现在**所有稀有度颜色只能从这里取**，别再往新文件里抄色值。
///
/// 三套枚举的对应关系（定死，不要额外加分支）：
///   装备 Rarity      ：Common 白 / Uncommon 绿 / Rare 蓝 / Epic 紫 / Legendary 橙
///   技能 SkillRarity ：Common 普通 / Rare 稀有 / Epic 史诗 / Legendary 传说
///   佣兵 MercRarity  ：Common 普通 / Rare 稀有 / Legendary 传说
///
/// ⚠️ 佣兵只有 3 档，**不使用「史诗（紫）」**。佣兵稀有度的权威判定是
/// <see cref="MercSkillMapping.StarToRarity"/>（★≥5 传说 / ★≥3 稀有 / 其余普通），
/// 转成技能稀有度请走 <see cref="SkillRarityUtil.FromMerc"/> / <see cref="SkillRarityUtil.FromMercStar"/>，
/// 别在各处自己写三目。
///
/// 明度两档：
///   Get()     — 亮档，用于文字 / 图标 / 边框描线（深色底上可读）
///   GetDeep() — 暗档 = 亮档 ×0.55，用于「被选中的卡片底 / 填充块」这类大色块，
///               直接铺亮档会刺眼。0.55 不是拍的：它正好还原了改版前弹窗卡片的暗色值
///               （紫 0.4/0.25/0.55、蓝 0.2/0.35/0.55、绿 0.2/0.45/0.25 都吻合）。
///
/// 已收敛的调用点（改色只动这一个文件）：
///   战斗佣兵名牌 / 描边   Unit/Mercenary.cs
///   冒险日志图鉴          UI/AdventureLogCodexPanel.cs
///   酒馆解锁              UI/TavernUnlockUI.cs
///   背包 / 装备格边框     UI/GridCellUI.cs
///   装备三选一弹窗卡片底  UI/EquipDropPopupUI.cs
///   技能稀有度（转发）    Config/SkillEnums.cs → SkillRarityUtil.Tint
///   商店 / 三选一 / 技槽  走 SkillRarityUtil.Tint，无需再改
/// </summary>
public static class RarityPalette
{
    // ===== 基准色（亮档）=====
    // 【2026-12-24 主人拍板「装备名字色与新框完全一致」】五档亮档色精确对齐最终落地装备框
    // Assets/Resources/UI/Battle/zhaungbeitihuan/ 的「边框标签色」（RGB/255，无舍入）：
    //   传奇(255,204,96) / 史诗(176,104,224) / 稀有(48,200,248) / 优秀(48,204,90) / 普通(224,228,236)。
    // 稀有亮青蓝与史诗暗梅紫靠明暗+色相拉开（色盲友好）；GetDeep() 仍按 DeepMul 压暗做卡片底。
    /// <summary>传说 / 橙金（255,204,96；佣兵与技能共用）。</summary>
    public static readonly Color Legendary = new Color(255f / 255f, 204f / 255f, 96f / 255f, 1f);
    /// <summary>史诗 / 紫（176,104,224；仅技能与装备使用，佣兵不出现）。</summary>
    public static readonly Color Epic = new Color(176f / 255f, 104f / 255f, 224f / 255f, 1f);
    /// <summary>稀有 / 亮青蓝（48,200,248）。</summary>
    public static readonly Color Rare = new Color(48f / 255f, 200f / 255f, 248f / 255f, 1f);
    /// <summary>优秀 / 绿（48,204,90；仅装备使用；2026-11-23 叫法统一为「优秀」，原写「精良」）。</summary>
    public static readonly Color Uncommon = new Color(48f / 255f, 204f / 255f, 90f / 255f, 1f);
    /// <summary>普通 / 灰白（224,228,236；不再用纯白，纯白在浅底卡片上会糊成一片）。</summary>
    public static readonly Color Common = new Color(224f / 255f, 228f / 255f, 236f / 255f, 1f);
    /// <summary>名牌 / 文字描边色（所有稀有度共用，保证对比度一致）。</summary>
    public static readonly Color Outline = new Color(0.10f, 0.10f, 0.10f, 1f);

    // ===== 语义色（非稀有度，但同样只此一处，别在业务文件里抄 hex）=====
    /// <summary>
    /// 【2026-10-13 抽奖优化 #4】金币安慰奖专属金（#FFD959）—— 概率弹窗 QualityColor 与开奖卡金币分支都转发到它。
    /// 与 <see cref="Legendary"/>（传说橙金）故意接近：靠文字「获得金币」+ icon_gold + 无光晕三通道区分。
    /// </summary>
    public static readonly Color Gold = new Color(1f, 0.85f, 0.35f, 1f);
    /// <summary>【2026-10-13 #2/#5】战力增量固定绿（#7CE07C）：开奖卡第 3 行「战力 +N」与替换弹窗「战力 +N」同色。</summary>
    public static readonly Color PowerGain = new Color(124f / 255f, 224f / 255f, 124f / 255f, 1f);
    /// <summary>【2026-10-13 #5】战力减量固定红（#FF6B6B）：替换弹窗「战力 -N」。</summary>
    public static readonly Color PowerLoss = new Color(1f, 107f / 255f, 107f / 255f, 1f);

    /// <summary>【2026-12-27 道具告知窗浅米羊皮纸底框】标题深棕（#4A290F，对比度约 10:1）。</summary>
    public static readonly Color ParchmentTitle = new Color(74f / 255f, 41f / 255f, 15f / 255f, 1f);
    /// <summary>【2026-12-27】正文棕（#5C381A，比标题略柔，对比度约 8:1）。</summary>
    public static readonly Color ParchmentBody = new Color(92f / 255f, 56f / 255f, 26f / 255f, 1f);
    /// <summary>【2026-12-27】数量行深琥珀（#8F450D，亮于正文但仍深到可读，替代浅金）。</summary>
    public static readonly Color ParchmentAccent = new Color(143f / 255f, 69f / 255f, 13f / 255f, 1f);
    /// <summary>【2026-12-27】浅米底框标题描边色（奶油白，1px 提亮笔画边缘）。</summary>
    public static readonly Color ParchmentOutline = new Color(1f, 0.96f, 0.86f, 0.9f);

    /// <summary>暗档系数。见类注释：这个值是还原既有弹窗配色反推出来的，不要随意改。</summary>
    public const float DeepMul = 0.55f;

    // ===== 亮档取值 =====

    public static Color Get(MercRosterDefs.MercRarity rarity)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary: return Legendary;
            case MercRosterDefs.MercRarity.Rare: return Rare;
            default: return Common;
        }
    }

    public static Color Get(SkillRarity rarity)
    {
        switch (rarity)
        {
            case SkillRarity.Legendary: return Legendary;
            case SkillRarity.Epic: return Epic;
            case SkillRarity.Rare: return Rare;
            case SkillRarity.Uncommon: return Uncommon;   // 2026-11-25 技能加优秀（绿）档
            default: return Common;
        }
    }

    public static Color Get(Rarity rarity)
    {
        switch (rarity)
        {
            case Rarity.Legendary: return Legendary;
            case Rarity.Epic: return Epic;
            case Rarity.Rare: return Rare;
            case Rarity.Uncommon: return Uncommon;
            default: return Common;
        }
    }

    // ===== 暗档取值（大色块用）=====

    public static Color GetDeep(MercRosterDefs.MercRarity rarity) => Deepen(Get(rarity));

    public static Color GetDeep(SkillRarity rarity) => Deepen(Get(rarity));

    public static Color GetDeep(Rarity rarity) => Deepen(Get(rarity));

    /// <summary>把亮档压暗成可做大面积填充的暗档（保持 alpha）。</summary>
    public static Color Deepen(Color c) => new Color(c.r * DeepMul, c.g * DeepMul, c.b * DeepMul, c.a);

    // ===== 佣兵判定 =====

    /// <summary>按 AssetId 或 HireId 解析佣兵稀有度；查不到按普通处理。</summary>
    public static MercRosterDefs.MercRarity ResolveMercRarity(string mercIdOrAssetId)
    {
        if (MercRosterDefs.TryGetByAssetId(mercIdOrAssetId, out var def))
            return def.Rarity;
        if (MercRosterDefs.TryGetByHireId(mercIdOrAssetId, out def))
            return def.Rarity;
        return MercRosterDefs.MercRarity.Common;
    }
}
