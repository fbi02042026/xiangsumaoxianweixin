using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 装备洗练配置：消耗 / 词条档位判定 / 概率公示文案 / 拆解掉石。
/// <para>【2026-12-27 主人拍板】核心词条 = 传奇词条（原独立 2% 抽签并入词条品质，见 affix_quality_rules.csv）；消耗洗练石（界面蓝宝石带锤 icon_weapon_enhance）+ 金币（按次数累加，首次 100）
/// ——【2026-12-27 按安卓端补齐】界面消耗图标与钱包扣费同源 ResourceType.EnchantStone（对外「洗练石」）。</para>
/// <para>【2026-12-27 主人拍板「不是按天，按单个装备；品质不同需求数量不同；数量根据次数累加，第一次1个第二次2个；
/// 锁单独另加一定的数量：锁 1 条 +1、锁 2 条 +5、锁 3 条 +10」】消耗按<b>单件装备自己的洗练次数</b>累加（不按天、不重置）：
/// 第 n 次 = 品质基数 × n + 锁定另加（锁 1 条 +1 / 锁 2 条 +5 / 锁 3 条 +10，单独另加、不随次数翻倍），
/// 品质基数 普通1/优秀2/稀有3/史诗5/传奇8；金币同样按单件装备次数累加（第 1 次 100、第 2 次 300、第 3 次 500，每次 +200）；
/// 每件装备都能洗（无随机词条段的装备洗练时新增 1 条随机词条）；锁定的词条本次不重随。</para>
/// <para>数值集中在本文件，UI 只调这里，不许在界面脚本里抄第二份。词条档位真源在下面静态表，改档位只改这里。</para>
/// <para>🔴 词条"稀有"档的判定 = 特定高价值属性；"核心"档 = 传奇词条（isCore 打标，数值即传奇词条区间，不再另加系数）。
/// 词条品质（普通/优秀/稀有/史诗/传奇）决定词条能出哪些属性与数值区间，真源 affix_pool.csv / affix_value_band.csv，
/// 抽取唯一出口 <see cref="EquipAffixRoller"/>，不引入任何新战斗属性（避免新增 AttrType 消费链）。</para>
/// </summary>
public static class EquipReforgeDefs
{
    // === 消耗（界面写死值集中此处，改一处全生效）===
    /// <summary>单件装备最多可洗练次数（2026-12-27 主人拍板「一个装备可以最多洗5次 先定这个值」）；次数记在装备 reforgeCount。</summary>
    public const int MAX_REFORGE_COUNT = 5;
    /// <summary>洗练石首次消耗基数（普通品质 = 1；其余品质见 <see cref="StoneBaseCost"/>）。</summary>
    public const int COST_STONE_BASE = 1;
    /// <summary>
    /// 锁定词条单独另加的洗练石数量（下标 = 本次锁定条数；2026-12-27 主人拍板「锁单独另加一定的数量，
    /// 比如第一个锁加一个、锁两个加5个、锁三个加10个」）。固定加数，不随洗练次数翻倍。
    /// </summary>
    static readonly int[] LockExtraTable = { 0, 1, 5, 10 };

    /// <summary>
    /// 锁定 lockedCount 条词条本次额外加的洗练石数量：0→0 / 1→1 / 2→5 / 3→10；
    /// 超过 3 条（只有「超出 MAX_ROWS 未显示词条被自动锁定」才会出现）按每多 1 条 +5 线性外推。
    /// </summary>
    public static int LockExtraCost(int lockedCount)
    {
        int locks = Mathf.Max(0, lockedCount);
        if (locks < LockExtraTable.Length) return LockExtraTable[locks];
        int last = LockExtraTable.Length - 1;
        return LockExtraTable[last] + (locks - last) * 5;
    }

    /// <summary>每次洗练消耗金币的首次基数（2026-12-27 主人拍板「第一次100 第二次300 第三次500，洗炼是消耗扣不要太便宜」）。</summary>
    public const int COST_GOLD_BASE = 100;
    /// <summary>金币每次洗练的递增步长（第 1 次 100、第 2 次 300、第 3 次 500 → 每次 +200）。</summary>
    public const int COST_GOLD_STEP = 200;

    /// <summary>
    /// 单件装备本次洗练的金币消耗（与洗练石同口径：按该装备已洗练次数累加）：
    /// 第 1 次 100、第 2 次 300、第 3 次 500、第 4 次 700…（= 100 + 已洗练次数 × 200）；不受锁定条数影响（锁定只另加洗练石）。
    /// </summary>
    public static int GoldCost(int usedCount)
    {
        return COST_GOLD_BASE + Mathf.Max(0, usedCount) * COST_GOLD_STEP;
    }

    /// <summary>
    /// 洗练石首次消耗基数（按装备品质，2026-12-27 主人拍板「按品质需求的道具数量不一致」）：
    /// 普通 1 / 优秀 2 / 稀有 3 / 史诗 5 / 传奇 8。
    /// </summary>
    public static int StoneBaseCost(Rarity rarity)
    {
        switch (rarity)
        {
            case Rarity.Uncommon: return 2;
            case Rarity.Rare: return 3;
            case Rarity.Epic: return 5;
            case Rarity.Legendary: return 8;
            default: return COST_STONE_BASE;   // Common
        }
    }

    /// <summary>
    /// 单件装备本次洗练石消耗（2026-12-27 主人拍板「不是按天，按单个装备；数量根据次数累加；
    /// 锁单独另加一定的数量」）：
    /// usedCount = 该装备已洗练次数（0 起），本次是第 usedCount+1 次
    /// → 品质基数 × (usedCount+1) + LockExtraCost(lockedCount)。
    /// 例：普通 1/2/3/4…；优秀 2/4/6…；稀有 3/6/9…；史诗 5/10/15…；传奇 8/16/24…；
    /// 另加：锁 1 条 +1、锁 2 条 +5、锁 3 条 +10（如普通第 1 次锁 2 条 = 1+5 = 6）。
    /// </summary>
    public static int StoneCost(Rarity rarity, int usedCount, int lockedCount = 0)
    {
        int n = Mathf.Max(0, usedCount);
        int cost = StoneBaseCost(rarity) * (n + 1) + LockExtraCost(lockedCount);
        return Mathf.Max(1, cost);
    }

    /// <summary>兼容旧签名：attempt 从 0 起（= 该装备已洗练次数），rarity 默认普通，lockedCount 默认不锁。</summary>
    public static int StoneCostAt(int attempt, Rarity rarity = Rarity.Common, int lockedCount = 0)
        => StoneCost(rarity, attempt, lockedCount);

    // === 高品质装备拆解掉洗练石（2026-12-27 主人拍板「高品质装备拆解后有几率掉」）===
    /// <summary>拆解掉石门槛：稀有及以上才可能掉（普通/优秀不掉）。</summary>
    public const Rarity DECOMPOSE_STONE_MIN_RARITY = Rarity.Rare;
    public const float DECOMPOSE_STONE_RATE_RARE = 0.15f;
    public const float DECOMPOSE_STONE_RATE_EPIC = 0.35f;
    public const float DECOMPOSE_STONE_RATE_LEGENDARY = 0.70f;

    /// <summary>
    /// 拆解一件装备概率掉洗练石（唯一掷点出口，供 <see cref="EnchantStoneSource.OnDecompose"/> 调用）：
    /// 稀有 15%×1 颗 / 史诗 35%×1~2 颗 / 传奇 70%×1~2 颗；普通、优秀不掉（返回 0）。
    /// </summary>
    public static int RollDecomposeStones(Rarity rarity)
    {
        float rate;
        int min, max;
        switch (rarity)
        {
            case Rarity.Rare: rate = DECOMPOSE_STONE_RATE_RARE; min = 1; max = 1; break;
            case Rarity.Epic: rate = DECOMPOSE_STONE_RATE_EPIC; min = 1; max = 2; break;
            case Rarity.Legendary: rate = DECOMPOSE_STONE_RATE_LEGENDARY; min = 1; max = 2; break;
            default: return 0;
        }
        if (Random.value >= rate) return 0;
        return Random.Range(min, max + 1);
    }

    // === 核心词条 ===
    // 【2026-12-27 词条池统一（主人拍板）】原「独立 2% 核心词条抽签」已并入词条品质：
    //   **洗出传奇词条 = 核心词条**（打标 isCore，★金牌 + 呼吸放大由 UI 层呈现）。
    //   核心概率随章节 = 该章传奇词条权重（第 1 章 0%、第 3 章 2% … 第 8 章 24%），真源 affix_quality_rules.csv，
    //   概率公示走 OddsText()（读 EquipAffixRoller.LegendChanceText()，与代码同源，禁止再写死 2%）。

    // === 词条三档归表 ===
    // 档位定义只用于「展示分色」：核心→Core（= 传奇词条 isCore）/ 高价值→Rare / 其余→Normal；
    // 不改变词条能否出现（可出现性由 affix_pool.csv 的章节闸/品质闸决定，见 EquipAffixRoller）。
    static readonly HashSet<AttrType> RareAttrs = new HashSet<AttrType>
    {
        AttrType.CritRate, AttrType.CritDamage, AttrType.Dodge,
        AttrType.LifeSteal, AttrType.CooldownReduce, AttrType.AttackSpeed,
        AttrType.MagicAttack, AttrType.PhyPower, AttrType.MagicPower,
    };

    /// <summary>词条档位：核心（传奇词条）→Core；其余高价值→Rare；其余→Normal。</summary>
    public enum AffixTier { Normal, Rare, Core }

    public static AffixTier TierOf(AttrType attr, bool isCore)
    {
        if (isCore) return AffixTier.Core;
        return RareAttrs.Contains(attr) ? AffixTier.Rare : AffixTier.Normal;
    }

    /// <summary>概率公示文案（合规硬要求：文案与代码同源，UI 直接取，不许手写第二份）。</summary>
    public static string OddsText()
    {
        return $"洗练消耗 洗练石（按装备品质首次：普通{StoneBaseCost(Rarity.Common)}/优秀{StoneBaseCost(Rarity.Uncommon)}/稀有{StoneBaseCost(Rarity.Rare)}/史诗{StoneBaseCost(Rarity.Epic)}/传奇{StoneBaseCost(Rarity.Legendary)}；" +
               $"按单件装备洗练次数累加，第 n 次 = 基数×n，不按天重置；锁定词条单独另加：锁 1 条 +{LockExtraCost(1)}、锁 2 条 +{LockExtraCost(2)}、锁 3 条 +{LockExtraCost(3)}，不随次数翻倍）" +
               $"+ 金币（按单件装备洗练次数累加，第 1 次 {COST_GOLD_BASE}、第 2 次 {GoldCost(1)}、第 3 次 {GoldCost(2)}，每次 +{COST_GOLD_STEP}）。" +
               "每件装备均可洗练（无随机词条的装备洗练后新增 1 条随机词条）；洗练只重随未锁定词条。" +
               "洗练词条与同章节掉落共用同一词条池（同属性池、同词条品质概率、同数值区间）；词条品质分 普通/优秀/稀有/史诗/传奇 五档，按章节权重抽取，" +
               $"传奇词条即核心词条（核心概率：{EquipAffixRoller.LegendChanceText()}）。" +
               $"每件装备最多洗练 {MAX_REFORGE_COUNT} 次。";
    }
}
