using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-11-30 由 BattleManager.Settlement.cs 纯位移拆出（手法 B，无逻辑改动）：关卡商店（停用态，代码保留；重启只上装备、勿再上架护符）
public partial class BattleManager
{
    #region 关卡商店
    // ===== 关卡商店（2026-10-21 主人需求：临时界面，后续正式化再出美术/预制体）=====
    // 时机 = 每关进关抽奖之前（引导关不弹）。商品：随机武器/装备 3 件。
    // 货币 = 战斗内抽奖币池 currentGold（玩家口中的「抽奖卷」，扣款走 SpendBattleGold 唯一出口）。
    // 【2026-11-13 主人拍板「没有重生护符这个道具了」】原「重生护符 50% 占一格」整段删除；
    // 关卡商店本身仍处于停用态（CoStageShop 调用已注释），若以后重启，只上装备、勿再上架护符。
    const int StageShopEquipPrice = 80;

    static readonly EquipSlotType[] AllEquipSlots =
    {
        EquipSlotType.Head, EquipSlotType.Chest, EquipSlotType.Hands, EquipSlotType.Feet,
        EquipSlotType.Cape, EquipSlotType.MainHand, EquipSlotType.OffHand
    };

    IEnumerator CoStageShop()
    {
        if (IsTutorialRun) yield break;   // 引导关不打扰（与进关抽奖同口径）
        var items = BuildStageShopItems();
        if (items == null || items.Count == 0) yield break;

        bool closed = false;
        StageShopPopupUI.Show(items, (int)currentGold, () => closed = true);   // currentGold 是 long（BattleManager.State.cs:10），币池规模远小于 int 上限，此处显式收窄

        // 防卡死口径与进关抽奖一致：300s 上限；撤离/局收尾（_runClosed）随时放行
        float guard = 0f;
        while (!closed && guard < 300f && !_runClosed)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!closed) StageShopPopupUI.Hide();   // 超时/退场强收（Close 内会触发 closed 回调）
    }

    List<StageShopPopupUI.ShopItem> BuildStageShopItems()
    {
        var list = new List<StageShopPopupUI.ShopItem>();

        // 随机武器/装备 3 件：稀有度保底 ≥ 玩家当前已穿最高一档（「比玩家当前的装备好」）
        int wantCount = 3;
        var equips = RollStageShopEquips(wantCount);
        foreach (var eq in equips)
        {
            var captured = eq;
            list.Add(new StageShopPopupUI.ShopItem
            {
                title = EquipUiText.EquipTitleWithHand(captured) ?? "装备",
                info = "买下立即穿上，替换下来的旧件自动折成强化石。",
                icon = ResolveStageShopEquipIcon(captured),
                price = StageShopEquipPrice,
                rarity = captured.rarity,
                onBuy = () =>
                {
                    var bag = BattleBagSystem.Instance;
                    if (bag == null) return false;
                    if (!SpendBattleGold(StageShopEquipPrice)) return false;
                    if (!bag.TryEquipDirect(captured))
                    {
                        // 穿不上退币，不能白扣
                        currentGold += StageShopEquipPrice;
                        BattleEntryDraftPanel.NotifyPoolGoldChanged(currentGold);
                        UIManager.Instance?.ShowToast("这件穿不上，已退款。");
                        return false;
                    }
                    return true;
                }
            });
        }
        return list;
    }

    /// <summary>
    /// 生成商店装备：多 roll 几件候选，优先稀有度<b>高于玩家当前已穿最高档</b>的，
    /// 部位尽量不重复；凑不齐才放宽同槽补位。
    /// </summary>
    List<EquipInstance> RollStageShopEquips(int count)
    {
        var result = new List<EquipInstance>();
        if (count <= 0) return result;

        Rarity bestWorn = Rarity.Common;
        var bag = BattleBagSystem.Instance;
        if (bag != null)
        {
            for (int i = 0; i < AllEquipSlots.Length; i++)
            {
                var w = bag.GetEquippedInSlot(AllEquipSlots[i]);
                if (w != null && w.rarity > bestWorn) bestWorn = w.rarity;
            }
        }

        PlayerJobId job = PlayerJobDefs.GetSelected();
        int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        var candidates = new List<EquipInstance>();
        for (int i = 0; i < 10 && candidates.Count < count + 4; i++)
        {
            var eq = RiftEquipGenerator.GenerateOne(StageType.Normal, job, chapter: chapter);
            if (eq != null) candidates.Add(eq);
        }

        // 稀有度降序，先挑「比当前好」的、部位不重复的
        candidates.Sort((a, b) => b.rarity.CompareTo(a.rarity));
        var usedSlots = new HashSet<EquipSlotType>();
        foreach (var c in candidates)
        {
            if (result.Count >= count) break;
            if (usedSlots.Contains(c.slotType)) continue;
            usedSlots.Add(c.slotType);
            result.Add(c);
        }
        foreach (var c in candidates)   // 不够就放宽同槽补齐
        {
            if (result.Count >= count) break;
            if (!result.Contains(c)) result.Add(c);
        }
        return result;
    }

    static Sprite ResolveStageShopEquipIcon(EquipInstance eq)
    {
        if (eq == null) return null;
        EquipIcons.Resolve(eq);
        return eq.icon;
    }
    #endregion
}
