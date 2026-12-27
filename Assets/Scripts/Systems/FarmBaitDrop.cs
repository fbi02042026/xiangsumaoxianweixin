using UnityEngine;

/// <summary>
/// 史莱姆农场诱饵掉落（2026-12-20）：每回主线战斗结算后掷一支该章诱饵入背包。
/// <para>掉落时机 = BattleManager.Settlement.cs 的 SettleNormalStageClear（章节战唯一结算出口）；</para>
/// <para>【2026-12-21 口径统一】诱饵直接进持久背包 SaveData.townBagItems（角色页同源）；
/// 仅在存档未就绪等发放失败时暂存 farmBaitPending，下次开窗补入（不丢）。</para>
/// </summary>
public static class FarmBaitDrop
{
    /// <summary>结算后掉落一支诱饵（chapter = ChapterManager.currentChapter）。返回掉落名；无池返回 null。</summary>
    public static string RollAndGrant(int chapter)
    {
        // 【2026-12-27 主人拍板「不要诱饵和升级，只有单抽和 10连」】诱饵经营停用（TownDrawDefs.BaitEnabled=false）→ 不再掉诱饵
        if (!TownDrawDefs.BaitEnabled) return null;
        // 【2026-12-27 主人拍板「没有这个功能可以暂时不要出现这种奖励」】
        // 史莱姆农场未开放（通关全局第 5 关前）不投诱饵，避免背包里出现看不懂用法的奖励；
        // 与入口显隐 SlimeFarmEntryUI / SlimeFarmDrawUI 同源 FeatureUnlock.SlimeFarmOpen。
        if (!FeatureUnlock.SlimeFarmOpen(SaveSystem.Instance?.Data)) return null;
        var def = FarmBaitDefs.RollForChapter(chapter);
        if (def.id == null) return null;
        if (!GrantOne(def.id))
        {
            // 发放失败（存档未就绪等）：暂存 pending 绝不吞（主人口径「不丢」）
            var data = SaveSystem.Instance?.Data;
            if (data != null && !data.farmBaitPending.Contains(def.id))
                data.farmBaitPending.Add(def.id);
            SaveSystem.Instance?.Save();
            Debug.Log("[FarmBait] 发放失败，「" + def.name + "」暂存待补入");
        }
        return def.name;
    }

    /// <summary>入包一支诱饵；成功返回 true。
    /// 【2026-12-21 口径统一】诱饵是持久道具，唯一发放出口 = ItemGrantSystem → SaveData.townBagItems
    ///（角色页随身仓库同源）。不再借道局内 BattleBagSystem——它出局即清空，农场侧会读不到。</summary>
    public static bool GrantOne(string baitId)
    {
        return ItemGrantSystem.GrantItem(baitId, 1);
    }

    /// <summary>把旧存档遗留的 pending 诱饵补入持久背包（农场开窗时调一次即可；
    /// 新发放已直接走 ItemGrantSystem，不再产生 pending）。不再依赖局内背包实例。</summary>
    public static void TryGrantPending()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.farmBaitPending == null || data.farmBaitPending.Count == 0) return;
        for (int i = data.farmBaitPending.Count - 1; i >= 0; i--)
        {
            if (GrantOne(data.farmBaitPending[i]))
                data.farmBaitPending.RemoveAt(i);
        }
        if (data.farmBaitPending.Count == 0) SaveSystem.Instance?.Save();
    }
}
