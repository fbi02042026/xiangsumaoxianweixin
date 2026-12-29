using UnityEngine;

/// <summary>
/// 洗练石获取来源唯一出口（2026-12-27 主人拍板三条来源）：
/// ① 高品质装备拆解几率掉（<see cref="OnDecompose"/>：城镇/仓库分解、局内分解、战斗换装分解、掉落折算）；
/// ② 主线关卡通关几率掉（<see cref="OnStageClear"/>：读 stage_drop_rule.csv 的 EnchantStone 行，单一真源）；
/// ③ 史莱姆农场抽奖几率掉（走 TownDrawSystem 道具池 → PrizeKind.EnchantStone，不在此类）。
/// <para>发放统一走 ResourceWallet.Add(ResourceType.EnchantStone)（满额溢出转邮件由钱包负责）。</para>
/// </summary>
public static class EnchantStoneSource
{
    /// <summary>【2026-12-29 主人拍板「按功能开放才会掉落」】洗炼功能（通关第 10 关，<see cref="FeatureUnlock.RefineOpen"/>）
    /// 未开放前，主线通关 / 拆解都不掉洗练石；存档缺失按未开放（fail-closed）。</summary>
    static bool RefineUnlocked()
    {
        var sys = SaveSystem.Instance;
        return sys != null && FeatureUnlock.RefineOpen(sys.Data);
    }

    /// <summary>拆解一件装备：按品质概率掉洗练石并入钱包；返回实发数量（0 = 未掉）。</summary>
    public static int OnDecompose(Rarity rarity, bool save = false, bool notify = true)
    {
        if (!RefineUnlocked()) return 0;
        int n = EquipReforgeDefs.RollDecomposeStones(rarity);
        if (n <= 0) return 0;
        ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, n, save: save, notify: notify);
        Debug.Log("[EnchantStone] 拆解 " + rarity + " 装备掉落洗练石 ×" + n);
        return n;
    }

    /// <summary>拆解一件装备（实例重载）：空实例直接返回 0。</summary>
    public static int OnDecompose(EquipInstance equip, bool save = false, bool notify = true)
    {
        if (equip == null) return 0;
        return OnDecompose(equip.rarity, save, notify);
    }

    /// <summary>
    /// 主线关卡通关：按 stage_drop_rule.csv 的 EnchantStone 行掷概率与数量并入钱包；
    /// 表里无行 / rate≤0 直接返回 0（不写死任何章节门槛，改表即生效）。
    /// </summary>
    public static int OnStageClear(int chapter, string stageType, bool save = false, bool notify = true)
    {
        if (!RefineUnlocked()) return 0;
        var rule = StageDropRuleTable.Find(chapter, stageType, StageDropRuleTable.DropKind.EnchantStone);
        if (rule == null || rule.rate <= 0f) return 0;
        if (Random.value >= rule.rate) return 0;
        int n = StageDropRuleTable.RollCount(rule);
        if (n <= 0) return 0;
        ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, n, save: save, notify: notify);
        Debug.Log("[EnchantStone] 主线通关掉落洗练石 ×" + n + "（ch" + chapter + " " + stageType + "）");
        return n;
    }
}
