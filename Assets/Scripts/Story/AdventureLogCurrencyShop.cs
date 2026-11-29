using System;
using UnityEngine;

/// <summary>
/// 金币 / 钻石商店：与里程商店（AdventureLogMileageShop）平级的两个分区。
/// 【2026-11-29 主人拍板】商品为常驻复购品，**全部不限购**——本类没有任何购买计数字典，
/// 不碰 shopPurchases / mileageShopBought / arenaShopWeekBuyEntries，从根上杜绝跨店数据串账。
/// 【数据隔离】商品 id 一律带店前缀（gold_ / gem_），禁止复用里程商品 id；同一商品跨店上架用不同 id。
/// 【扣费】金币店 = ResourceWallet.TrySpend(Gold)；钻石店 = TrySpendDiamond（须先过 DiamondSpendGate 二次确认，见 Phase3Panel）。
/// 【发货】卷轴进存档 mercScrollCommon/mercScrollLegendary；礼物进 SaveData.AddFavorGift——
///         与里程店/竞技场共用同一养成仓（卷轴/礼物仓全局唯一、三店买到都进同一个仓是设计如此；
///         "串账"指的是限购计数/价格互相干扰，本类无任何计数，不存在该问题）。
/// </summary>
public static class AdventureLogCurrencyShop
{
    public enum Currency { Gold, Diamond }
    /// <summary>发货类型。Fragment/Badge 为 2026-11-29 第十三轮新增（本命碎片 / 职业徽记）。</summary>
    public enum RewardKind { ScrollCommon, ScrollLegendary, Gift, Fragment, Badge }

    public class ShopItem
    {
        public string Id;             // 全局唯一，带 gold_ / gem_ 前缀
        public string Name;
        public long Price;
        public Currency CurrencyType;
        public RewardKind Kind;
        public int Amount;
        /// <summary>
        /// 发货目标 id，按 Kind 解释：
        /// Gift = MercFavorDefs 的 gift id；Fragment = 佣兵 HireId（如 H001）；
        /// Badge = 职业 key（如 狂战）；Scroll 类留空。
        /// </summary>
        public string DefId;
        /// <summary>徽记档位（"普通"/"稀有"/"传奇"＝低/中/高，真源 MercStarDefs.BadgeTierOf）；非徽记留空。</summary>
        public string Tier;
    }

    static ShopItem Item(string id, string name, long price, Currency cur, RewardKind kind, int amount, string defId = "", string tier = "")
        => new ShopItem { Id = id, Name = name, Price = price, CurrencyType = cur, Kind = kind, Amount = amount, DefId = defId, Tier = tier };

    /// <summary>
    /// 金币店货架（复购向：抽卡 + 好感度 + 升星材料，全部不限购）。
    /// 【2026-11-29 第十二轮】3 → 7：礼物多铺几种、稀有档跨店重叠。
    /// 【第十三轮】7 → 11：补本命碎片（马库斯/米娅）+ 狂战/重武低级徽记（6 职业里唯一空档）。
    /// </summary>
    public static readonly ShopItem[] GoldItems =
    {
        Item("gold_scroll_c",  "普通招募卷轴", 600, Currency.Gold, RewardKind.ScrollCommon, 1),   // 重叠：里程 300 点
        // 【2026-11-29 主人「把是礼物的商品加上礼物两个字」】礼物类商品名统一「礼物·」前缀，玩家一眼分辨类型
        Item("gold_banana_3",  "礼物·香蕉×3", 150, Currency.Gold, RewardKind.Gift, 3, "gift_303"),
        Item("gold_grape_3",   "礼物·葡萄×3", 150, Currency.Gold, RewardKind.Gift, 3, "gift_304"),
        Item("gold_straw_3",   "礼物·草莓×3", 150, Currency.Gold, RewardKind.Gift, 3, "gift_305"),
        Item("gold_fan",       "礼物·折扇",   400, Currency.Gold, RewardKind.Gift, 1, "gift_370"),   // 重叠：钻石店 30 钻
        Item("gold_ham",       "礼物·火腿",   400, Currency.Gold, RewardKind.Gift, 1, "gift_295"),   // 重叠：钻石店 30 钻
        Item("gold_steak",     "礼物·烤肉排", 400, Currency.Gold, RewardKind.Gift, 1, "gift_298"),   // 重叠：钻石店 30 钻
        // 【第十三轮】本命碎片：抽一次普通约 500~800 金、重复转化 10 片 → 商店 50 金/片略便宜，合理。
        Item("gold_frag_h001", "马库斯碎片×5", 250, Currency.Gold, RewardKind.Fragment, 5, "H001"),
        Item("gold_frag_h005", "米娅碎片×5",   250, Currency.Gold, RewardKind.Fragment, 5, "H005"),
        // 【第十三轮】狂战/重武徽记：6 职业里唯一两个"任何商店都没卖过"的空档。
        Item("gold_badge_berserk_low", "狂战徽记·低×20", 600, Currency.Gold, RewardKind.Badge, 20, "狂战", "普通"),
        Item("gold_badge_heavy_low",   "重武徽记·低×20", 600, Currency.Gold, RewardKind.Badge, 20, "重武", "普通"),
    };

    /// <summary>
    /// 钻石店货架（长线：传奇佣兵卷 + 礼物全档 + 稀有/传奇碎片 + 中档徽记，全部不限购）。
    /// 【第十二轮】3 → 7；【第十三轮】7 → 11。
    /// </summary>
    public static readonly ShopItem[] DiamondItems =
    {
        Item("gem_scroll_l",   "高级招募卷轴", 300, Currency.Diamond, RewardKind.ScrollLegendary, 1),   // 重叠：里程 2000 点
        Item("gem_amethyst",   "礼物·紫水晶",  60, Currency.Diamond, RewardKind.Gift, 1, "gift_208"),
        Item("gem_goldbar",    "礼物·金块",    60, Currency.Diamond, RewardKind.Gift, 1, "gift_207"),
        Item("gem_orb",        "礼物·水晶球",  60, Currency.Diamond, RewardKind.Gift, 1, "gift_209"),
        Item("gem_fan",        "礼物·折扇",    30, Currency.Diamond, RewardKind.Gift, 1, "gift_370"),   // 重叠：金币店 400 金
        Item("gem_ham",        "礼物·火腿",    30, Currency.Diamond, RewardKind.Gift, 1, "gift_295"),   // 重叠：金币店 400 金
        Item("gem_steak",      "礼物·烤肉排",  30, Currency.Diamond, RewardKind.Gift, 1, "gift_298"),   // 重叠：金币店 400 金
        // 【第十三轮】稀有碎片：抽一次稀有约 1500~2200 金、重复给 5 片 → 80 钻≈1040 金，5 片略便宜但钻石稀缺，合理。
        Item("gem_frag_h002",  "洛恩碎片×5",    80, Currency.Diamond, RewardKind.Fragment, 5, "H002"),
        Item("gem_frag_h006",  "希尔碎片×5",    80, Currency.Diamond, RewardKind.Fragment, 5, "H006"),
        // 【第十三轮】传奇碎片：抽一次传奇 5000~8000 金、重复只给 1 片 → 单价必须高，
        // 200 钻≈2600 金，满星 5 片=1000 钻，不会比抽卡便宜、不破坏抽卡体系。
        Item("gem_frag_h004",  "维克碎片×1",   200, Currency.Diamond, RewardKind.Fragment, 1, "H004"),
        // 【第十三轮】狂战徽记中级，补空档中档。
        Item("gem_badge_berserk_mid", "狂战徽记·中×10", 80, Currency.Diamond, RewardKind.Badge, 10, "狂战", "稀有"),
    };

    public static ShopItem[] ItemsOf(bool isGold) => isGold ? GoldItems : DiamondItems;

    public static long BalanceOf(bool isGold)
        => ResourceWallet.Get(SaveSystem.Instance?.Data,
            isGold ? ResourceWallet.ResourceType.Gold : ResourceWallet.ResourceType.Diamond);

    /// <summary>可否购买（只查余额；无限购）。钻石余额不足的缺口文案由 DiamondSpendGate 统一弹，这里给金币店用。</summary>
    public static bool CanBuy(ShopItem item, out string reason)
    {
        reason = null;
        if (item == null) { reason = "商品无效"; return false; }
        if (BalanceOf(item.CurrencyType == Currency.Gold) < item.Price)
        {
            reason = item.CurrencyType == Currency.Gold ? "金币不足" : "钻石不足";
            return false;
        }
        return true;
    }

    /// <summary>金币店购买：扣金币 → 发货 → 落盘（无二次确认，金币非硬通货）。</summary>
    public static bool TryBuyGold(ShopItem item, out string msg)
    {
        msg = null;
        if (item == null || item.CurrencyType != Currency.Gold) { msg = "商品无效"; return false; }
        var data = SaveSystem.Instance?.Data;
        if (data == null) { msg = "存档未就绪"; return false; }
        if (BalanceOf(true) < item.Price) { msg = "金币不足"; return false; }
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, item.Price, save: false, notify: false))
        { msg = "金币扣除失败"; return false; }
        Grant(data, item);
        SaveSystem.Instance.Save();
        RedDot.RefreshCommon();   // 与里程店同口径：买了卷轴/礼物要刷酒馆招募、佣兵好感等红点
        msg = "购买成功：" + item.Name;
        return true;
    }

    /// <summary>
    /// 钻石店购买（已过 DiamondSpendGate 二次确认后才调）：扣钻 → 发货 → 落盘。
    /// 回调内重查余额，防确认窗口期余额变化；失败返回 false，绝不先发货。
    /// </summary>
    public static bool TryBuyDiamondConfirmed(ShopItem item, out string msg)
    {
        msg = null;
        if (item == null || item.CurrencyType != Currency.Diamond) { msg = "商品无效"; return false; }
        var data = SaveSystem.Instance?.Data;
        if (data == null) { msg = "存档未就绪"; return false; }
        if (!ResourceWallet.TrySpendDiamond(item.Price, "钻石商店-" + item.Id, save: false, notify: false))
        { msg = "钻石扣除失败"; return false; }
        Grant(data, item);
        SaveSystem.Instance.Save();
        RedDot.RefreshCommon();   // 同金币店：刷新招募/好感等红点
        msg = "购买成功：" + item.Name;
        return true;
    }

    /// <summary>
    /// 发货唯一出口（扣费成功后调用）：只写全局养成仓，不写任何购买计数。
    /// 【第十三轮】新增：碎片 → 背包道具（TownBagAdd，与抽卡重复转化同一物品）；徽记 → 徽记仓（MercGrowInventory，与徽记副本/登录/竞技场同仓）。
    /// </summary>
    static void Grant(SaveData data, ShopItem item)
    {
        switch (item.Kind)
        {
            case RewardKind.ScrollCommon:    data.mercScrollCommon += item.Amount; break;
            case RewardKind.ScrollLegendary: data.mercScrollLegendary += item.Amount; break;
            case RewardKind.Gift:            data.AddFavorGift(item.DefId, item.Amount); break;
            case RewardKind.Fragment:
                // DefId 存 HireId（H001…）→ 碎片道具 id = item_frag_{hireId}，走背包（与抽卡重复获得同一件道具）
                string fragId = MercStarDefs.FragmentItemId(item.DefId);
                if (string.IsNullOrEmpty(fragId)) { Debug.LogError($"[CurrencyShop] 碎片商品 {item.Id} 缺 HireId"); break; }
                data.TownBagAdd(fragId, item.Amount);
                break;
            case RewardKind.Badge:
                // DefId 存职业 key、Tier 存档位（普通/稀有/传奇）→ 与徽记副本/登录/竞技场同一养成仓
                string badgeId = MercGrowInventory.BadgeId(item.DefId, item.Tier);
                if (string.IsNullOrEmpty(badgeId)) { Debug.LogError($"[CurrencyShop] 徽记商品 {item.Id} 配置错误"); break; }
                MercGrowInventory.Add(badgeId, item.Amount);
                break;
        }
    }

    // ==================== 红点判据（2026-11-29 主人拍板，本轮收窄）====================
    // 主人原话：「只有特定的才有红点」「金币和钻石只有看广告的亮红点」「里面的物品按我说的那几个也加上红点，
    // 比如可兑换的、后期可看广告的」。
    // → 页签红点：里程=可兑换；金币/钻石=**仅广告可领**（ADS_ENABLED=false 时一律不亮）。
    // → 商品行红点：里程=可兑换（买得起/可升阶）；金币/钻石=广告接入且「还能看广告领该货币」时，买得起的商品才亮。
    // 🔴 唯一判据出口就在本文件 + AdventureLogPhase3Panel.RefreshShopTabRedDots / SetRowRedDot，别处不许另判。

    /// <summary>
    /// 金币页签红点：今天还有**广告档**可领（免费档不算——免费档不是「看广告」，不能一进游戏就亮）。
    /// 广告未接入（ADS_ENABLED=false）时恒 false：与主人「后期可看广告的」口径一致。
    /// </summary>
    public static bool CanClaimGoldAd()
    {
        if (!GameConfig.ADS_ENABLED) return false;   // 广告未接入：没有「看广告领金币」这回事
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        ResourceAdRewards.EnsureDay(data);
        int cap = ResourceAdRewards.DailyClaimCap(ResourceAdRewards.GoldFreePerDay);
        if (data.adGoldClaimCount >= cap) return false;
        var kind = ResourceAdRewards.ResolveClaimKind(
            data.adGoldClaimCount, ResourceAdRewards.GoldFreePerDay, out _);
        return kind == ResourceAdRewards.ClaimKind.Ad;   // Free 档不算（那不是广告）
    }

    /// <summary>钻石页签红点：今天还有「看广告领钻」次数（纯广告档；广告未接入恒 false）。</summary>
    public static bool CanClaimDiamondAd()
    {
        if (!GameConfig.ADS_ENABLED) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        ResourceAdRewards.EnsureDay(data);
        return ResourceAdRewards.DiamondAdsLeft(data) > 0;
    }

    /// <summary>该店「还能看广告领本店货币」——页签红点与商品行红点共用这一个出口。</summary>
    public static bool AdRewardClaimable(bool isGold)
        => isGold ? CanClaimGoldAd() : CanClaimDiamondAd();

    /// <summary>商品行是否亮红点：本店还能看广告领货币 且 这件买得起（买不起的亮了也没用）。</summary>
    public static bool RowDotAllowed(bool isGold, ShopItem item)
        => AdRewardClaimable(isGold) && CanBuy(item, out _);
}
