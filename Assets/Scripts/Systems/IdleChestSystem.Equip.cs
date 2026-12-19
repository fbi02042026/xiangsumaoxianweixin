using UnityEngine;

/// <summary>
/// 挂机宝箱系统 partial —— 装备累积（RollOneEquip / FoldEquipToGold）。
/// </summary>
public static partial class IdleChestSystem
{
    /// <summary>掷一件挂机装备：品质分布按章节档位（IdleConfig.EquipRareRate*），硬封顶稀有。</summary>
    static EquipInstance RollOneEquip()
    {
        var cfg = ConfigManager.Instance;
        if (cfg == null)
        {
            Debug.LogError("[IdleChest] ConfigManager 缺失，装备掉落跳过（不兜底）");
            return null;
        }
        int blacksmith = TownSystem.Instance != null ? TownSystem.Instance.GetBuildingLevel(BuildingType.Blacksmith) : 1;
        int ch = Chapter;

        // 品质分布（IdleConfig 唯一真源）：稀有占比按章节档位；优秀占比与稀有同口径；其余普通。
        // 【口径假设】IdleConfig 只给了 EquipRareRate*，未给「优秀」占比 → 取与稀有同值（文档口径「普通/优秀/稀有」三档）。
        float rareRate = ch <= 2 ? IdleConfig.EquipRareRateEarly
                       : ch <= 5 ? IdleConfig.EquipRareRateMid
                                 : IdleConfig.EquipRareRateLate;
        Rarity rolled = Random.value < rareRate ? Rarity.Rare
                      : Random.value < rareRate * 2f ? Rarity.Uncommon
                      : Rarity.Common;

        // 【红线】品质封顶稀有：roll 出 Legend 一律降级 Rare（代码硬降级）
        if (rolled > Rarity.Rare) rolled = Rarity.Rare;

        var one = cfg.GetRandomEquipInstances(1, blacksmith, IdleConfig.EquipBonusStar,
            StageType.Normal, 0f, false, ch, false, false, 0, false, RarityIdOf(rolled));
        if (one == null || one.Count == 0 || one[0] == null)
        {
            Debug.LogWarning("[IdleChest] 装备生成失败（品质=" + rolled + " 章=" + ch + "），本件跳过");
            return null;
        }
        var inst = one[0];
        if (inst.rarity > Rarity.Rare)
        {
            // 双保险：生成口若仍出超封顶品质，强制重造一次（forcedRarityId 已封顶时不会走到这里）
            Debug.LogError("[IdleChest] 装备品质超封顶（" + inst.rarity + "），强制降级重造：" + inst.templateId);
            var retry = cfg.GetRandomEquipInstances(1, blacksmith, IdleConfig.EquipBonusStar,
                StageType.Normal, 0f, false, ch, false, false, 0, false, RarityIdOf(Rarity.Rare));
            if (retry == null || retry.Count == 0 || retry[0] == null
                || retry[0].rarity > Rarity.Rare)
            {
                Debug.LogError("[IdleChest] 装备重造仍超封顶，本件丢弃（不发放）");
                return null;
            }
            inst = retry[0];
        }
        return inst;
    }

    /// <summary>品质枚举 → forcedRarityId（与 EquipDropDefs.RARITY_* 同一套字面量）。</summary>
    static string RarityIdOf(Rarity rarity)
    {
        switch (rarity)
        {
            case Rarity.Uncommon: return EquipDropDefs.RARITY_UNCOMMON;
            case Rarity.Rare: return EquipDropDefs.RARITY_RARE;
            default: return EquipDropDefs.RARITY_NORMAL;
        }
    }

    /// <summary>不要的装备折金币：普通×100 / 优秀×200 / 稀有×400（IdleConfig.EquipCoinBaseN 基数）。</summary>
    static void FoldEquipToGold(EquipInstance eq)
    {
        if (eq == null) return;
        int mul = eq.rarity == Rarity.Rare ? 4 : eq.rarity == Rarity.Uncommon ? 2 : 1;
        int coins = IdleConfig.EquipCoinBaseN * mul;
        if (coins <= 0) return;
        ResourceWallet.Add(ResourceWallet.ResourceType.Gold, coins, save: true, notify: false);
        Debug.Log("[IdleChest] 装备不如当前同槽，折金币 ×" + coins + "（" + eq.equipName + " " + eq.rarity + "）");
    }
}
