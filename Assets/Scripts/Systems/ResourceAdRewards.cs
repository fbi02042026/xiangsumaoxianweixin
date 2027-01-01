using System;
using UnityEngine;

/// <summary>
/// 顶栏金币/体力加号：每日补给位。
/// 【2026-10-25 14:47 主人拍板：商业广告版阶梯】ADS_ENABLED=true 时每日 6 档 =
/// 前 2 次免费 → 第 3、4 次看广告（RewardedAdBridge，placement gold_plus / stamina_plus）
/// → 第 5 次 50 钻、第 6 次 100 钻；之后封顶。
/// 【过渡期】GameConfig.ADS_ENABLED=false（TapADN SDK 真机验收前）广告档折叠，
/// 维持 2026-10-25 13:5x 口径 = 前 2 次免费 + 50/100 钻、每日 4 次封顶，与线上包行为一致。
/// 聚光灯（2026-09-21 广告停用铁律）已随计划结束作废（2026-10-25 主人拍板），广告路径恢复。
/// </summary>
public static class ResourceAdRewards
{
    /// <summary>体力补给一次的数量（2026-10-17 主人拍板：30→20）。</summary>
    public const int StaminaPerAd = 20;
    /// <summary>每日免费体力补给次数。</summary>
    public const int StaminaFreePerDay = 2;
    /// <summary>金币补给一次的数量（2026-10-17 主人拍板：40→60）。</summary>
    public const int GoldPerAd = 60;
    /// <summary>每日免费金币补给次数。</summary>
    public const int GoldFreePerDay = 2;

    /// <summary>广告版每日广告档次数（金币/体力同规则，2026-10-25 主人拍板）。</summary>
    public const int AdTiersPerDay = 2;
    /// <summary>广告版第 5 次补给的钻石价（原第 3 次价沿用，2026-10-25 主人拍板「一次50 一个100」）。</summary>
    public const int Tier3DiamondPrice = 50;
    /// <summary>广告版第 6 次及以后补给的钻石价（原第 4 次价沿用）。</summary>
    public const int Tier4DiamondPrice = 100;

    /// <summary>补给档位（唯一出口 ResolveClaimKind 返回）。</summary>
    public enum ClaimKind { Free, Ad, Diamond, Capped }

    /// <summary>
    /// 按当日已领次数解析下一档（唯一出口，金币/体力共用）。
    /// ADS_ENABLED=true：2 免费 → 2 广告 → 50 钻 → 100 钻 → 封顶（每日 6 次）；
    /// ADS_ENABLED=false：2 免费 → 50 钻 → 100 钻 → 封顶（每日 4 次，过渡期口径）。
    /// </summary>
    public static ClaimKind ResolveClaimKind(int claimedToday, int freePerDay, out int diamondPrice)
    {
        diamondPrice = 0;
        if (GameConfig.ADS_ENABLED)
        {
            switch (claimedToday)
            {
                case 0:
                case 1:
                    return ClaimKind.Free;
                case 2:
                case 3:
                    return ClaimKind.Ad;
                case 4:
                    diamondPrice = Tier3DiamondPrice;
                    return ClaimKind.Diamond;
                case 5:
                    diamondPrice = Tier4DiamondPrice;
                    return ClaimKind.Diamond;
                default:
                    return ClaimKind.Capped;
            }
        }
        // 过渡期（广告未接入）：现状 4 档
        if (claimedToday < freePerDay)
            return ClaimKind.Free;
        if (claimedToday == freePerDay)
        {
            diamondPrice = Tier3DiamondPrice;
            return ClaimKind.Diamond;
        }
        if (claimedToday == freePerDay + 1)
        {
            diamondPrice = Tier4DiamondPrice;
            return ClaimKind.Diamond;
        }
        return ClaimKind.Capped;
    }

    /// <summary>每日封顶次数（toast 文案用，随总开关切口径）。</summary>
    public static int DailyClaimCap(int freePerDay)
        => GameConfig.ADS_ENABLED ? freePerDay + AdTiersPerDay * 2 : freePerDay + 2;

    /// <summary>日键（本地日历日 yyyyMMdd，0 点刷新）。【2026-10-28 改】原 UTC 键在国内=早 8 点才刷新，
    /// 与每日登录/商店（DayKeyUtil.TodayKey 本地日）口径不一致 → 统一本地日。</summary>
    static string TodayKey() => DateTime.Now.ToString("yyyyMMdd");

    /// <summary>
    /// 跨天清零。<c>adStaminaClaimCount</c> / <c>adGoldClaimCount</c> 统计「当日补给已领次数」
    /// （免费/广告/钻石三档共用计数，字段名沿用不改，避免旧存档失效）。
    /// </summary>
    public static void EnsureDay(SaveData data)
    {
        if (data == null) return;
        string today = TodayKey();
        if (data.adRewardDayKey == today) return;
        // 【2026-10-28 升级兼容】旧 UTC 日键在本地 0~8 点 == 本地今天：平移保留计数，不清零加次数。
        // 平移必须立即落盘：Load() 正常路径不写盘，若玩家平移后不触发任何存档动作就退出、
        // 下次打开已过 8 点（迁移条件失效）→ 平移丢失 → 计数被清零多领一轮（主人拍板不留隐患）。
        if (DayKeyUtil.LegacyUtcDayKeyStillToday(data.adRewardDayKey))
        {
            data.adRewardDayKey = today;
            SaveSystem.Instance?.Save();
            return;
        }
        data.adRewardDayKey = today;
        data.adStaminaClaimCount = 0;
        data.adGoldClaimCount = 0;
        data.adDiamondClaimCount = 0;
    }

    // 【2026-10-28 主人规则重申「只要扣钻石的地方都要有二次确认」】
    // 原 TryPayDiamond（静默扣钻、无确认弹窗）已整条删除：金币/体力加号的钻石档
    // 一律先过 DiamondSpendGate.Request 通用确认门（余额不足 Toast 缺口不弹窗；
    // 充足弹双按钮确认框，正文自动带「花费钻石 ×N」），
    // 玩家点「确认」后才扣钻发奖。以后新加扣钻路径同样必须走确认门，别再写静默扣。

    public static void TryClaimStamina()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            UIManager.Instance?.ShowToast("存档未就绪");
            return;
        }
        EnsureDay(data);
        if (StaminaSystem.IsFull)
        {
            UIManager.Instance?.ShowToast("体力已满");
            return;
        }
        int cap = DailyClaimCap(StaminaFreePerDay);
        var kind = ResolveClaimKind(data.adStaminaClaimCount, StaminaFreePerDay, out int price);
        switch (kind)
        {
            case ClaimKind.Capped:
                UIManager.Instance?.ShowToast($"今日体力补给已达上限（{cap}次）");
                return;

            case ClaimKind.Ad:
                // 广告档（2026-10-25 主人拍板）：看广告领体力，走 RewardedAdBridge 单一出口；
                // 异步回调 —— 窗口期可能跨天/达上限，回调内重新 EnsureDay + 上限校验，绝不超发。
                // 【2026-10-28】先给「加载中」反馈（拉起到展示最长可达数十秒，无提示会被当成没反应而狂点；
                // 重复点击由 RewardedAdBridge busy 守卫静默忽略）。
                // 【2026-10-28 远程急停】维护中直接提示，不弹加载中、不消耗档位。
                if (RewardedAdBridge.PlatformClosed)
                {
                    UIManager.Instance?.ShowToast("暂未开放");   // 【2026-11-01】转微信小游戏过渡期
                    return;
                }
                if (AdKillSwitch.AdsOff)
                {
                    UIManager.Instance?.ShowToast("广告维护中，请稍后再试");
                    return;
                }
                UIManager.Instance?.ShowToast("广告加载中…");
                RewardedAdBridge.ShowRewarded("stamina_plus", ok =>
                {
                    if (!ok)
                    {
                        UIManager.Instance?.ShowToast("激励未完成，体力未发放");
                        return;
                    }
                    EnsureDay(data);
                    if (data.adStaminaClaimCount >= DailyClaimCap(StaminaFreePerDay)) return;
                    data.adStaminaClaimCount++;
                    Analytics.AdSlotClick("stamina", true); // 埋点：广告档发奖成功（原先被 case 提前 return 挡住，从未上报）
                    GrantStamina(data, $"体力 +{StaminaPerAd}（激励 · 今日 {data.adStaminaClaimCount}/{cap}）");
                });
                return;

            case ClaimKind.Free:
                data.adStaminaClaimCount++;
                GrantStamina(data, $"今日免费体力补给 {data.adStaminaClaimCount}/{StaminaFreePerDay}（体力 +{{added}}）", floatGain: false);   // 【2026-11-15 主人】免费档只弹 toast，不加号上方飘字
                break;

            case ClaimKind.Diamond:
                // 【2026-10-28 主人规则重申】同金币：钻石档先过 DiamondSpendGate 二次确认
                DiamondSpendGate.Request("体力补给", $"钻石开启体力补给（体力 +{StaminaPerAd}）。", price, () =>
                {
                    EnsureDay(data);
                    if (data.adStaminaClaimCount >= DailyClaimCap(StaminaFreePerDay)) return;
                    if (!ResourceWallet.TrySpendDiamond(price, "体力补给", save: true, notify: false))
                    {
                        UIManager.Instance?.ShowToast("钻石不足，体力补给未发放");
                        return;
                    }
                    data.adStaminaClaimCount++;
                    GrantStamina(data, $"钻石开启：体力 +{{added}}（今日 {data.adStaminaClaimCount}/{cap}）");
                    Analytics.AdSlotClick("stamina", true); // 埋点：钻石档发奖成功
                });
                return;
        }
        Analytics.AdSlotClick("stamina", true); // 埋点：体力补给位点击（成功发奖）
    }

    /// <summary>体力入账唯一出口（added>0 弹飘字，免费档 floatGain:false 只弹 toast；文案里 {added} 占位替换实际数量）。【2026-11-15 主人口径】</summary>
    static void GrantStamina(SaveData data, string toastTemplate, bool floatGain = true)
    {
        var r = ResourceWallet.Add(ResourceWallet.ResourceType.Stamina, StaminaPerAd, save: true, notify: false);
        if (floatGain && r.added > 0)
            GuildHallUI.FloatStaminaGain((int)r.added);   // 体力加号上方弹「体力+XX」飘字（2026-10-20 主人要求）
        UIManager.Instance?.ShowToast(r.added > 0
            ? toastTemplate.Replace("{added}", r.added.ToString())
            : "体力已满，溢出已进邮件");
    }

    public static void TryClaimGold()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            UIManager.Instance?.ShowToast("存档未就绪");
            return;
        }
        EnsureDay(data);
        int cap = DailyClaimCap(GoldFreePerDay);
        var kind = ResolveClaimKind(data.adGoldClaimCount, GoldFreePerDay, out int price);
        switch (kind)
        {
            case ClaimKind.Capped:
                UIManager.Instance?.ShowToast($"今日金币补给已达上限（{cap}次）");
                return;

            case ClaimKind.Ad:
                // 【2026-10-28】同体力：先给「加载中」反馈，防狂点；远程急停时直接提示维护中
                if (RewardedAdBridge.PlatformClosed)
                {
                    UIManager.Instance?.ShowToast("暂未开放");   // 【2026-11-01】转微信小游戏过渡期
                    return;
                }
                if (AdKillSwitch.AdsOff)
                {
                    UIManager.Instance?.ShowToast("广告维护中，请稍后再试");
                    return;
                }
                UIManager.Instance?.ShowToast("广告加载中…");
                RewardedAdBridge.ShowRewarded("gold_plus", ok =>
                {
                    if (!ok)
                    {
                        UIManager.Instance?.ShowToast("激励未完成，金币未发放");
                        return;
                    }
                    EnsureDay(data);
                    if (data.adGoldClaimCount >= DailyClaimCap(GoldFreePerDay)) return;
                    data.adGoldClaimCount++;
                    Analytics.AdSlotClick("gold", true); // 埋点：广告档发奖成功（原先被 case 提前 return 挡住，从未上报）
                    GrantGold(data, $"金币 +{GoldPerAd}（激励 · 今日 {data.adGoldClaimCount}/{cap}）");
                });
                return;

            case ClaimKind.Free:
                data.adGoldClaimCount++;
                GrantGold(data, $"今日免费金币补给 {data.adGoldClaimCount}/{GoldFreePerDay}（金币 +{{added}}）");
                break;

            case ClaimKind.Diamond:
                // 【2026-10-28 主人规则重申】扣钻石必须二次确认：先过 DiamondSpendGate 确认门，
                // 点「确认」才扣钻发奖；确认期间可能跨天/已领满，回调内重对当日计数，绝不超发。
                DiamondSpendGate.Request("金币补给", $"钻石开启金币补给（金币 +{GoldPerAd}）。", price, () =>
                {
                    EnsureDay(data);
                    if (data.adGoldClaimCount >= DailyClaimCap(GoldFreePerDay)) return;
                    if (!ResourceWallet.TrySpendDiamond(price, "金币补给", save: true, notify: false))
                    {
                        UIManager.Instance?.ShowToast("钻石不足，金币补给未发放");
                        return;
                    }
                    data.adGoldClaimCount++;
                    GrantGold(data, $"钻石开启：金币 +{{added}}（今日 {data.adGoldClaimCount}/{cap}）");
                    Analytics.AdSlotClick("gold", true); // 埋点：钻石档发奖成功
                });
                return;
        }
        Analytics.AdSlotClick("gold", true); // 埋点：金币补给位点击（成功发奖）
    }

    /// <summary>金币入账唯一出口（added>0 弹 toast；文案里 {added} 占位替换实际数量）。</summary>
    static void GrantGold(SaveData data, string toastTemplate)
    {
        var r = ResourceWallet.Add(ResourceWallet.ResourceType.Gold, GoldPerAd, save: true, notify: false);
        UIManager.Instance?.ShowToast(r.added > 0
            ? toastTemplate.Replace("{added}", r.added.ToString())
            : "金币已达上限，溢出已进邮件");
    }

    // ============================================================
    // 【2026-10-29 主人拍板·纯广告扩位】钻石补给位（顶栏钻石加号）
    // 每日 2 次**纯广告**档：第 1 次 +50、第 2 次 +100，之后封顶（无免费/钻石档）。
    // 日键复用 adRewardDayKey（EnsureDay 已一并清 adDiamondClaimCount）。
    // ============================================================

    /// <summary>看广告领钻第 1 次的数量（2026-10-29 主人拍板：50）。</summary>
    public const int DiamondAdTier1 = 50;
    /// <summary>看广告领钻第 2 次的数量（2026-10-29 主人拍板：100）。</summary>
    public const int DiamondAdTier2 = 100;
    /// <summary>每日看广告领钻总次数。</summary>
    public const int DiamondAdPerDay = 2;

    /// <summary>当日剩余看广告领钻次数（UI 文案用；0 = 封顶）。</summary>
    public static int DiamondAdsLeft(SaveData data)
        => Mathf.Max(0, DiamondAdPerDay - (data?.adDiamondClaimCount ?? 0));

    /// <summary>本次看广告领多少钻（唯一出口；0 = 已封顶不应弹出）。</summary>
    public static int DiamondAdRewardOf(int claimedToday)
        => claimedToday <= 0 ? DiamondAdTier1
         : claimedToday == 1 ? DiamondAdTier2
         : 0;

    /// <summary>
    /// 钻石加号点击（唯一入口 = ResourceStrip 钻石列 PlusButton）：每日 2 次看广告领钻，
    /// 50 → 100 递进。远程急停时直接提示，不消耗档位。
    /// </summary>
    public static void TryClaimDiamond()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            UIManager.Instance?.ShowToast("存档未就绪");
            return;
        }
        EnsureDay(data);
        if (data.adDiamondClaimCount >= DiamondAdPerDay)
        {
            UIManager.Instance?.ShowToast($"今日钻石补给已达上限（{DiamondAdPerDay}次）");
            return;
        }
            if (RewardedAdBridge.PlatformClosed)
            {
                UIManager.Instance?.ShowToast("暂未开放");   // 【2026-11-01】转微信小游戏过渡期
                return;
            }
            if (AdKillSwitch.AdsOff)
            {
                UIManager.Instance?.ShowToast("广告维护中，请稍后再试");
                return;
            }
            int reward = DiamondAdRewardOf(data.adDiamondClaimCount);
        if (reward <= 0) return;   // fail-closed：不该到这
        UIManager.Instance?.ShowToast("广告加载中…");
        RewardedAdBridge.ShowRewarded("diamond_plus", ok =>
        {
            if (!ok)
            {
                UIManager.Instance?.ShowToast("激励未完成，钻石未发放");
                return;
            }
            EnsureDay(data);   // 窗口期可能跨天，回调内重对当日计数，绝不超发
            if (data.adDiamondClaimCount >= DiamondAdPerDay) return;
            int r2 = DiamondAdRewardOf(data.adDiamondClaimCount);   // 跨天重算这一档
            data.adDiamondClaimCount++;
            // 【2026-10-29 自检修】原来这里先 Save() 再 Add(save:false) —— 钻石只进内存没落盘，
            // 领完立刻杀进程 = 钻丢失但档位已吃。改 save:true 由 Add 内部统一落盘（计数+钻石一笔存）；
            // notify:false 对齐体力/金币版（Grant* 同口径），防「获得钻石+50」+「看广告奖励」双 toast。
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, r2, save: true, notify: false);
            UIManager.Instance?.ShowToast($"看广告奖励：钻石 +{r2}（今日 {data.adDiamondClaimCount}/{DiamondAdPerDay}）", true);
            Analytics.AdSlotClick("diamond", true);
        });
    }
}
