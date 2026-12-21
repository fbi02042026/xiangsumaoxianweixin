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
