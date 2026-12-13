using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 装备洗练配置：消耗 / 每日次数 / 核心词条概率 / 词条档位判定 / 概率公示文案。
/// <para>【2026-12-11 主人拍板】每天 3 次；核心词条 2%；消耗附魔石(界面蓝宝石 icon_weapon_enhance)×1 + 金币×1000
/// ——界面消耗图标走 icon_weapon_enhance，但扣的是资源钱包 EnchantStone（对外「强化石」，当前零消耗出口，正好启用）。</para>
/// <para>数值集中在本文件，UI 只调这里，不许在界面脚本里抄第二份。词条档位真源在下面三张静态表，改档位只改这里。</para>
/// <para>🔴 词条"稀有"档的判定 = 特定高价值属性；"核心"档 = 抽中即自带数值加成并打标 isCore，
/// 走现有属性池与钳制口径，不引入任何新战斗属性（避免新增 AttrType 消费链）。</para>
/// </summary>
public static class EquipReforgeDefs
{
    // === 消耗 / 次数（界面写死值集中此处，改一处全生效）===
    /// <summary>洗练石（界面蓝宝石 icon_weapon_enhance）首次消耗基数。</summary>
    public const int COST_STONE_BASE = 1;
    /// <summary>洗练石每次递增系数：第 n 次（0 起）= ceil(基数 × 系数^n)；每日重置回基数。首次1、第2次2、第3次4。</summary>
    public const float COST_STONE_GROWTH = 2f;
    /// <summary>每次洗练消耗金币数量（固定，不随次数增长）。</summary>
    public const int COST_GOLD = 1000;
    /// <summary>每日洗练次数上限（跨天按 DayKeyUtil 重置，回到首次消耗）。</summary>
    public const int DAILY_LIMIT = 3;

    /// <summary>当日第 attempt 次（0 起）洗练石消耗；越界钳到上限次，杜绝负/溢出。</summary>
    public static int StoneCostAt(int attempt)
    {
        int n = Mathf.Clamp(attempt, 0, DAILY_LIMIT - 1);
        return Mathf.CeilToInt(COST_STONE_BASE * Mathf.Pow(COST_STONE_GROWTH, n));
    }

    // === 核心词条 ===
    /// <summary>核心词条触发概率：抽中即数值 ×CORE_VALUE_MUL 并打标 isCore（★金牌 + 呼吸放大由 UI 层呈现）。</summary>
    public const float CORE_CHANCE = 0.02f;
    /// <summary>核心词条数值倍率（在原有掷点结果上再乘；战力大涨的来源）。</summary>
    public const float CORE_VALUE_MUL = 1.6f;

    // === 词条三档归表 ===
    // 档位定义只用于「展示分色 + 核心加成资格」，不改变词条能否出现（可出现性仍由 WeaponAffixSystem/ArmorAffixSystem 池子决定）。
    static readonly HashSet<AttrType> RareAttrs = new HashSet<AttrType>
    {
        AttrType.CritRate, AttrType.CritDamage, AttrType.Dodge,
        AttrType.LifeSteal, AttrType.CooldownReduce, AttrType.AttackSpeed,
        AttrType.MagicAttack, AttrType.PhyPower, AttrType.MagicPower,
    };
    static readonly HashSet<AttrType> CoreEligibleAttrs = new HashSet<AttrType>
    {
        AttrType.LifeSteal, AttrType.CritDamage, AttrType.Poison, AttrType.EliteDamage,
    };

    /// <summary>词条档位：核心资格属性里抽中核心→Core；其余高价值→Rare；其余→Normal。</summary>
    public enum AffixTier { Normal, Rare, Core }

    public static AffixTier TierOf(AttrType attr, bool isCore)
    {
        if (isCore) return AffixTier.Core;
        return RareAttrs.Contains(attr) ? AffixTier.Rare : AffixTier.Normal;
    }

    /// <summary>该属性是否具备成为核心词条的资格（洗练掷点用，池子里没有的核心属性不会出现）。</summary>
    public static bool IsCoreEligible(AttrType attr) => CoreEligibleAttrs.Contains(attr);

    /// <summary>核心词条数值加成（非核心 1f）。洗练掷点唯一调用。</summary>
    public static float ValueMul(bool isCore) => isCore ? CORE_VALUE_MUL : 1f;

    /// <summary>概率公示文案（合规硬要求：文案与代码同源，UI 直接取，不许手写第二份）。</summary>
    public static string OddsText()
    {
        var costs = new System.Text.StringBuilder();
        for (int i = 0; i < DAILY_LIMIT; i++)
        {
            if (i > 0) costs.Append("/");
            costs.Append(StoneCostAt(i));
        }
        return string.Format(
            "洗练消耗 强化石（每日第1~{0}次：{1} 石）+ 金币×{2}；次日重置回首次消耗。" +
            "洗练只重随未锁定词条；核心词条概率 {3:P0}（命中数值×{4:0.0}）。",
            DAILY_LIMIT, costs, COST_GOLD, CORE_CHANCE, CORE_VALUE_MUL);
    }
}
