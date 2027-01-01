using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统 partial —— 领取发放 + 装备累积（Claim / AccumulateEquip / 经验平分）。
/// </summary>
public static partial class IdleChestSystem
{
    /// <summary>
    /// 领取宝箱：满箱一次性发放六类资源（金币=GoldPerMin×60×k、经验全部直发玩家、
    /// 装备/徽记/天赋石/钻石入账），清空进度与全部待领，返回摘要（UI 展示用）。
    /// 资源发放全部走 ResourceWallet / ItemGrantSystem / MercGrowInventory 唯一发放口。
    /// </summary>
    public static ClaimResult Claim() => ClaimCore(1);

    /// <summary>
    /// 【2026-12-25 主人拍板】双倍领取（钻石通道）：先过 ResourceWallet.TrySpendDiamond 扣钻
    /// （调用方须先过 <see cref="DiamondSpendGate.Request"/> 二次确认），再按双倍倍率发放。
    /// 双倍只翻道具与货币（金币/经验/钻石/天赋石/徽记），装备不翻倍仍发 1 件；
    /// 主线任务计数与普通领取同口径只计 1 次。扣钻失败返回 null，不发奖。
    /// </summary>
    public static ClaimResult ClaimDouble()
    {
        if (!HasReward) return null;
        if (!ResourceWallet.TrySpendDiamond(IdleConfig.DoubleClaimDiamondCost, "挂机奖励双倍领取",
                save: false, notify: true))
            return null;
        var result = ClaimCore(IdleConfig.DoubleClaimMultiplier);
        // 【2026-12-27】兜底：万一 ClaimCore 没领成（满箱被别处领掉等），把已扣的钻石原样退回，不吞钻
        if (result == null)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, IdleConfig.DoubleClaimDiamondCost,
                save: true, notify: false);
            Debug.LogError("[IdleChest] 双倍领取扣钻后 ClaimCore 返回空，已退回 " + IdleConfig.DoubleClaimDiamondCost + " 钻石");
        }
        return result;
    }

    /// <summary>
    /// 【2026-12-25】双倍领取（广告通道，预留）：激励视频看完后调用，不扣钻石。
    /// 与 <see cref="ClaimDouble"/> 同发奖口径（装备不翻倍）。
    /// </summary>
    public static ClaimResult ClaimDoubleByAd()
    {
        if (!HasReward) return null;
        return ClaimCore(IdleConfig.DoubleClaimMultiplier);
    }

    /// <summary>
    /// 领取核心：multiplier=1 普通领取，=2 双倍领取。
    /// 倍率只作用于金币/经验/钻石/天赋石/徽记；装备按实例逐个入仓，不翻倍仍发 1 件。
    /// </summary>
    static ClaimResult ClaimCore(int multiplier)
    {
        if (!HasReward) return null;
        if (multiplier < 1) multiplier = 1;

        // 【2026-12-27 主人拍板「不要隐患」】先快照 → 立刻清零 + 落盘 → 再发奖/弹窗。
        // 原来先发奖、弹「获得奖励」窗，最后才清 Progress：发奖/升级/装备入仓/弹窗任一步抛异常或中途返回，
        // 清零就被跳过 → 宝箱仍满箱、待领不清，关掉弹窗再点又能领一次（领完又冒出更多奖励）。
        // 现在任何一步异常都只影响当次发奖，绝不会让宝箱回到可领状态；重复点击也因 HasReward=false 直接返回 null。
        int gold = GoldPerClaim * multiplier;
        int expPool = PendingExp * multiplier;
        int diamond = PendingDiamond * multiplier;
        int talentStone = IdleConfig.TalentStonePerClaim * multiplier;
        var equips = new List<EquipInstance>(PendingEquips);
        var badges = new List<KeyValuePair<string, int>>(PendingBadges);

        // 清零 + 落盘（先于一切发奖/UI 调用；MainQuest 计数在清零之后，保证重复调用不会重复计数）
        Progress = 0f;
        AccumulatedSeconds = 0;
        PendingExp = 0;
        PendingDiamond = 0;
        PendingEquips.Clear();
        PendingBadges.Clear();
        LastTickUtc = NowUtc;
        ClaimCount++;
        LastClaimTimeUtc = NowUtc;
        SavePending();

        // 【2026-12-19 任务链】idle_chest 主线任务：领取成功即计数（双倍也只计 1 次）
        MainQuestSystem.NotifyIdleChestClaim();

        var result = new ClaimResult
        {
            doubled = multiplier > 1,
            gold = gold,
            diamond = diamond,
            talentStone = talentStone,
        };
        // 【2026-12-26 主人拍板】点领取后弹「获得奖励」弹窗（RewardPopupUI），不再发 Toast；
        // 与邮件领奖同口径（2026-12-29 起冒险日志内领取已改 toast，挂机宝箱保留弹窗），条目图标与挂机面板同源。
        var entries = new List<RewardPopupUI.Entry>();

        // 发奖逐项容错：任一项抛异常只记错误日志，不中断其余资源发放，更不影响已清零的宝箱状态
        try
        {
            // 1) 金币（【2026-12-26】每 5 分钟一份 = GoldPerMin×ChestReadyMin×k，与面板公示同源；双倍×2）
            if (gold > 0)
            {
                ResourceWallet.Add(ResourceWallet.ResourceType.Gold, gold, save: true, notify: false);
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_gold"), "金币 ×" + gold));
            }

            // 2) 经验：【2026-12-27 主人拍板】玩家 60% / 上阵佣兵共 40%（只给 mercDrawPool 里的上阵佣兵，没上阵不给；
            // 未上阵佣兵为 0 时玩家拿全部）。弹窗只显示经验总数 expPool（不展示玩家/佣兵各多少）。
            // 【2026-12-29】经验发放挪到「获得奖励」弹窗弹出之后（见下）：先 Show 再 AddDirectExp(showLevelUpNow:true)，
            // 升级窗由关窗回调 FlushPending 弹出，与主线领奖（QuestRewardClaim.ClaimMain）同口径；
            // 原来在这里先发经验，AddDirectExp 默认走 DeferUntilBattle → 只弹天赋 toast、升级窗攒到下次通关才弹。
            if (expPool > 0)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("exp"), "经验 ×" + expPool));
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[IdleChest] 领取金币/经验发放异常：" + ex.Message + "\n" + ex.StackTrace);
        }

        try
        {
            // 3) 钻石（挂机时间累积的待领量；双倍×2）
            if (diamond > 0)
            {
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, diamond, save: true, notify: false);
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_diamond_blue"), "钻石 ×" + diamond));
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[IdleChest] 领取钻石发放异常：" + ex.Message + "\n" + ex.StackTrace);
        }

        // 4) 装备（待领实例逐个入随身仓库，走唯一发放口；【2026-12-25】双倍不翻装备，仍发 1 件）
        var cfg = ConfigManager.Instance;
        for (int i = 0; i < equips.Count; i++)
        {
            var inst = equips[i];
            if (inst == null) continue;
            try
            {
                if (!ItemGrantSystem.GrantEquipInstance(inst)) continue;
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[IdleChest] 领取装备入仓异常：" + ex.Message + "\n" + ex.StackTrace);
                continue;
            }
            string name = !string.IsNullOrEmpty(inst.equipName) ? inst.equipName : inst.templateId;
            result.equips.Add(name);
            Sprite sp = cfg != null ? cfg.GetEquipTemplate(inst.templateId)?.icon : null;
            if (sp == null) sp = EquipIcons.Resolve(inst);
            var e = new RewardPopupUI.Entry(sp, name);
            e.nameColor = RarityPalette.Get(inst.rarity);
            e.frameSprite = EquipRarityFrame.SpriteOf(inst.rarity);
            entries.Add(e);
        }

        // 5) 徽记（待领逐个入养成库存；双倍×2）
        for (int i = 0; i < badges.Count; i++)
        {
            string id = badges[i].Key;
            int n = badges[i].Value * multiplier;
            try
            {
                MercGrowInventory.Add(id, n);
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[IdleChest] 领取徽记入账异常（" + id + "）：" + ex.Message + "\n" + ex.StackTrace);
                continue;
            }
            result.badges.Add(id + "×" + n);
            string body = id.StartsWith(MercGrowInventory.BadgePrefix)
                ? id.Substring(MercGrowInventory.BadgePrefix.Length) : id;
            int colon = body.IndexOf(':');
            string job = colon > 0 ? body.Substring(0, colon) : body;
            string tier = colon > 0 ? body.Substring(colon + 1) : "";
            var frame = tier == "传奇" ? Rarity.Legendary : tier == "稀有" ? Rarity.Rare : Rarity.Common;
            var e = new RewardPopupUI.Entry(IdleRewardPopup.LoadBadgeIcon(id), job + "徽记 ×" + n);
            e.frameSprite = EquipRarityFrame.SpriteOf(frame);
            entries.Add(e);
        }

        // 6) 天赋石（固定数量；双倍×2）
        try
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, talentStone, save: true, notify: false);
            if (talentStone > 0)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_talent_stone"), "天赋石 ×" + talentStone));
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[IdleChest] 领取天赋石发放异常：" + ex.Message + "\n" + ex.StackTrace);
        }

        // 最终落盘：徽记库存（MercGrowInventory.Add 不自带存档）与以上各项入账一并固化；
        // 同时再次写入已清零的挂机状态，防中途任何一次保存把旧进度写回。
        SavePending();

        // 【2026-12-26】统一弹「获得奖励」弹窗，替代原 BuildToast 汇总 Toast（各资源 notify:false 避免刷屏）
        // 弹窗失败只报错，不影响已清零状态与已入账奖励
        // 【2026-12-29】关窗回调挂 LevelUpPopup.FlushPending：挂机经验升级的「恭喜升级」窗在奖励窗关掉后再弹
        // （奖励窗 905 < 升级窗 996，同帧弹会被升级窗整个盖住；口径对齐 QuestRewardClaim.ClaimMain）。
        if (entries.Count > 0)
        {
            try
            {
                RewardPopupUI.Show(entries, LevelUpPopup.FlushPending);
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[IdleChest] 获得奖励弹窗创建异常（奖励已入账）：" + ex.Message + "\n" + ex.StackTrace);
            }
        }

        // 7) 经验发放（【2026-12-29】放在奖励窗弹出之后）：AddDirectExp(showLevelUpNow:true) 把升级入待弹队列，
        // 此刻奖励窗在屏 → FlushPending 让位、不清队列；玩家关掉奖励窗 → onClosed → FlushPending 弹升级窗。
        // 奖励清单为空没弹窗时，FlushPending 当场弹升级窗，不会卡住。逐项容错，异常不影响已入账奖励。
        try
        {
            if (expPool > 0)
                result.expEach = GrantExpShare(expPool);
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[IdleChest] 领取经验发放异常：" + ex.Message + "\n" + ex.StackTrace);
        }
        Analytics.IdleChestClaim(result.expEach, LevelSystem.CurrentLevel, result.doubled);   // 留存钩子观测：领箱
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
        if (!Unlocked) return;   // 【2027-01-01】未通关第 5 关不攒装备（挂机宝箱随史莱姆农场开放）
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

    /// <summary>【2026-12-27 主人拍板】挂机经验分成：玩家 60%，上阵佣兵共分 40%（只给 mercDrawPool 里的上阵佣兵）。</summary>
    public const int PlayerExpPercent = 60;

    /// <summary>玩家实际所得经验（预览/发放同口径）：无上阵佣兵时全部归玩家，有佣兵时按 <see cref="PlayerExpPercent"/> 取整数份额。</summary>
    public static int PlayerExpPortion(int totalExp)
    {
        if (totalExp <= 0) return 0;
        var data = SaveSystem.Instance?.Data;
        int mercCount = data?.mercDrawPool != null ? data.mercDrawPool.Count : 0;
        if (mercCount <= 0) return totalExp;
        int playerExp = totalExp * PlayerExpPercent / 100;
        int mercPool = totalExp - playerExp;
        int each = mercPool / mercCount;
        return playerExp + (mercPool - each * mercCount);   // 含除不尽余数，与 GrantExpShare 完全一致
    }

    /// <summary>
    /// 经验分成发放：玩家 60% 走 LevelSystem.AddDirectExp；其余 40% 由上阵佣兵（SaveData.mercDrawPool）
    /// 均分，逐个走 MercLevelSystem.AddExp（没上阵的佣兵不给）；除不尽余数归玩家，经验不丢。
    /// 返回玩家实际所得经验。
    /// </summary>
    static int GrantExpShare(int totalExp)
    {
        if (totalExp <= 0) return 0;
        var data = SaveSystem.Instance?.Data;
        int mercCount = data?.mercDrawPool != null ? data.mercDrawPool.Count : 0;
        if (mercCount <= 0)
        {
            LevelSystem.AddDirectExp(totalExp, 0, showLevelUpNow: true);
            return totalExp;
        }
        int playerExp = totalExp * PlayerExpPercent / 100;
        int mercPool = totalExp - playerExp;
        int each = mercPool / mercCount;
        playerExp += mercPool - each * mercCount;   // 余数归玩家
        LevelSystem.AddDirectExp(playerExp, 0, showLevelUpNow: true);
        if (each > 0)
            for (int i = 0; i < data.mercDrawPool.Count; i++)
            {
                if (string.IsNullOrEmpty(data.mercDrawPool[i])) continue;
                MercLevelSystem.AddExp(data.mercDrawPool[i], each);
            }
        return playerExp;
    }
}
