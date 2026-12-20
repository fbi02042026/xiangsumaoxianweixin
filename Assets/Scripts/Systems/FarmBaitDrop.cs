using UnityEngine;

/// <summary>
/// 史莱姆农场诱饵掉落（2026-12-20）：每回主线战斗结算后掷一支该章诱饵入背包。
/// <para>掉落时机 = BattleManager.Settlement.cs 的 SettleNormalStageClear（章节战唯一结算出口）；</para>
/// <para>背包满 → 存 SaveData.farmBaitPending，有空位时 TryGrantPending 补入（不丢）。</para>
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
            // 背包满：暂存 pending绝不吞（主人口径「不丢」）
            var data = SaveSystem.Instance?.Data;
            if (data != null && !data.farmBaitPending.Contains(def.id))
                data.farmBaitPending.Add(def.id);
            SaveSystem.Instance?.Save();
            Debug.Log("[FarmBait] 背包满，「" + def.name + "」暂存待补入");
        }
        return def.name;
    }

    /// <summary>入包一支诱饵；成功返回 true。</summary>
    public static bool GrantOne(string baitId)
    {
        var bag = BattleBagSystem.Instance;
        if (bag == null)
        {
            Debug.LogError("[FarmBait] BattleBagSystem 未就绪，诱饵未入包：" + baitId);
            return false;
        }
        return bag.TryAddItemStack(baitId, 1, out _, notify: true);
    }

    /// <summary>背包有空位时把 pending 诱饵补入（农场开窗 / 城镇加载时调一次即可）。</summary>
    public static void TryGrantPending()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.farmBaitPending == null || data.farmBaitPending.Count == 0) return;
        var bag = BattleBagSystem.Instance;
        if (bag == null) return;
        for (int i = data.farmBaitPending.Count - 1; i >= 0; i--)
        {
            if (GrantOne(data.farmBaitPending[i]))
                data.farmBaitPending.RemoveAt(i);
        }
        if (data.farmBaitPending.Count == 0) SaveSystem.Instance?.Save();
    }
}
