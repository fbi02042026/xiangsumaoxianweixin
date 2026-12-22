using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统 partial —— 领取发放 + 装备累积（Claim / AccumulateEquip / 经验平分）。
/// </summary>
public static partial class IdleChestSystem
{
    /// <summary>
    /// 领取宝箱：满箱一次性发放六类资源（金币=GoldPerMin×60×k、经验按人头平分、
    /// 装备/徽记/天赋石/钻石入账），清空进度与全部待领，返回摘要（UI 展示用）。
    /// 资源发放全部走 ResourceWallet / ItemGrantSystem / MercGrowInventory 唯一发放口。
    /// </summary>
    public static ClaimResult Claim()
    {
        if (!HasReward) return null;

        // 【2026-12-19 任务链】idle_chest 主线任务：领取成功即计数
        MainQuestSystem.NotifyIdleChestClaim();

        var result = new ClaimResult();

        // 1) 金币（每次领取 = GoldPerMin×60×k，随章节缩放）
        result.gold = Mathf.RoundToInt(IdleConfig.GoldPerMin * 60f * K);
        if (result.gold > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, result.gold, save: true, notify: false);

        // 2) 经验：按「玩家 + 队列佣兵」人头平分（余数归玩家，经验不丢）
        result.expEach = GrantExpSplit(PendingExp);

        // 3) 钻石（挂机时间累积的待领量）
        result.diamond = PendingDiamond;
        if (result.diamond > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, result.diamond, save: true, notify: false);

        // 4) 装备（待领实例逐个入随身仓库，走唯一发放口）
        for (int i = 0; i < PendingEquips.Count; i++)
        {
            var inst = PendingEquips[i];
            if (inst == null) continue;
            if (ItemGrantSystem.GrantEquipInstance(inst))
                result.equips.Add(!string.IsNullOrEmpty(inst.equipName) ? inst.equipName : inst.templateId);
        }

        // 5) 徽记（待领逐个入养成库存）
        foreach (var kv in PendingBadges)
        {
            MercGrowInventory.Add(kv.Key, kv.Value);
            result.badges.Add(kv.Key + "×" + kv.Value);
        }

        // 6) 天赋石（固定数量）
        result.talentStone = IdleConfig.TalentStonePerClaim;
        ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, result.talentStone, save: true, notify: false);

        // 统一一条 Toast（各资源 notify:false 避免刷屏）
        UIManager.Instance?.ShowToast(BuildToast(result), true);

        // 清空进度与全部待领
        Progress = 0f;
        PendingExp = 0;
        PendingDiamond = 0;
        PendingEquips.Clear();
        PendingBadges.Clear();
        LastTickUtc = NowUtc;
        ClaimCount++;
        LastClaimTimeUtc = NowUtc;
        SavePending();
        return result;
    }

    /// <summary>
    /// 装备累积（IdleDriver 每 tick 调用）：
    /// 按 EquipDropChance roll + 产能窗口约束（间隔 ≥ EquipSpacingSec，保证 1h ≤ 2 件）；
    /// 命中走 EquipInstance.GenerateFromTemplate 唯一生成口（品质封顶稀有，roll 出 Legend 降级 Rare，bonusStar=0）；
    /// 比当前同槽差（PowerCalc.EquipSwapPowerDelta ≤ 0，与 BattleManager.EquipDrop 同口径）→ 折金币
    /// （普通×100 / 优秀×200 / 稀有×400，走 ResourceWallet.Add Gold）。
    /// </summary>
    public static void AccumulateEquip()
    {
        if (LastEquipTick != 0 && NowUtc - LastEquipTick < (long)IdleConfig.EquipSpacingSec) return;
        if (Random.value >= IdleConfig.EquipDropChance) return;

        var inst = RollOneEquip();
        if (inst == null) return;
        LastEquipTick = NowUtc;

        // 严格变强过滤：不如身上同槽 → 折金币（口径对齐 BattleManager.EquipDrop）
        if (PowerCalc.EquipSwapPowerDelta(inst) <= 0)
        {
            FoldEquipToGold(inst);
            return;
        }
        PendingEquips.Add(inst);
    }

    /// <summary>
    /// 经验平分：人头 = 1（玩家）+ 队列佣兵数（本端「佣兵雇佣队列」= SaveData.mercDrawPool）。
    /// 玩家走 LevelSystem.AddDirectExp；佣兵走 MercLevelSystem.AddExp。返回每人分到的经验（余数归玩家）。
    /// </summary>
    static int GrantExpSplit(int totalExp)
    {
        if (totalExp <= 0) return 0;
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[IdleChest] 经验平分失败：SaveData 为空，经验不发（不兜底）");
            return 0;
        }
        int mercCount = data.mercDrawPool != null ? data.mercDrawPool.Count : 0;
        int heads = 1 + mercCount;
        int each = totalExp / heads;
        int playerExp = totalExp - each * mercCount;

        LevelSystem.AddDirectExp(playerExp);
        if (data.mercDrawPool != null)
            for (int i = 0; i < data.mercDrawPool.Count; i++)
            {
                if (string.IsNullOrEmpty(data.mercDrawPool[i])) continue;
                MercLevelSystem.AddExp(data.mercDrawPool[i], each);
            }
        return each;
    }
}
