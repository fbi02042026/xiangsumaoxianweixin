using System;
using UnityEngine;

/// <summary>
/// 体力恢复：不满时按秒回复（600 秒/点），主界面显示回满倒计时；
/// 每天 0 点（本地日，DayKeyUtil.TodayKey 口径）跨天补满到上限【2026-11-03 主人拍板「0 点补满、秒回按原来的时间」】，见 Tick()。
/// </summary>
public static class StaminaSystem
{
    /// <summary>回复 1 点所需秒数（可调）。
    /// 2026-10-17 主人拍板：60 → 300（5 分钟 1 点）；
    /// 【2026-10-29 主人拍板】300 → 600（10 分钟 1 点，纯广告模式收紧自然恢复、抬补给位价值），
    /// 全局生效，上限 80（2026-11-29 主人拍板 100 → 80）攒满一管要约 13.3 小时。</summary>
    public const int REGEN_SECONDS_PER_POINT = 600;
    /// <summary>主线冒险进本消耗。【2026-10-22 主人拍板「打一关回一次」】10 → 5：现在打一个**小关**就回城再进，进本次数变多，单次降价对冲。</summary>
    public const int ADVENTURE_COST = 5;
    /// <summary>无限裂隙单次进入消耗（2026-10-17 拍 20 → 10-22 降 10 → 10-29 拍 20 → 同日再调 **15**，配套每日 2 次机会）</summary>
    public const int ENDLESS_RIFT_COST = 15;
    /// <summary>支线岛单次进入消耗（2026-10-23 主人拍板：10；与裂隙同价）。真源定义在 SideIslandDefs.SIDE_ISLAND_STAMINA_COST，此处别名转发。</summary>
    public const int SIDE_ISLAND_COST = SideIslandDefs.SIDE_ISLAND_STAMINA_COST;

    public static int Current
    {
        get
        {
            Tick();
            return SaveSystem.Instance?.Data?.stamina ?? 0;
        }
    }

    /// <summary>
    /// 体力上限（唯一口径）。【2026-10-31】原来直接返回 GameConfig.STAMINA_MAX，
    /// 与 ResourceWallet.GetMax(Stamina)（= 基础 + staminaBonusMax）是两套上限：
    /// 药水/邮件按带加成的上限能顶到 101，Tick 这里按 100 截断 → 静默吞 1 点。
    /// 现在统一走 ResourceWallet.GetMax，两处永远是同一个数。
    /// </summary>
    public static int Max => (int)ResourceWallet.GetMax(ResourceWallet.ResourceType.Stamina);

    public static bool IsFull
    {
        get
        {
            Tick();
            return Current >= Max;
        }
    }

    /// <summary>回满还需秒数；已满为 0</summary>
    public static int SecondsToFull
    {
        get
        {
            Tick();
            var data = SaveSystem.Instance?.Data;
            if (data == null) return 0;
            int missing = Max - data.stamina;
            if (missing <= 0) return 0;
            long now = Now();
            long elapsed = Math.Max(0, now - data.lastStaminaUtc);
            int into = (int)(elapsed % REGEN_SECONDS_PER_POINT);
            int remainCurrent = REGEN_SECONDS_PER_POINT - into;
            if (remainCurrent >= REGEN_SECONDS_PER_POINT) remainCurrent = REGEN_SECONDS_PER_POINT;
            return (missing - 1) * REGEN_SECONDS_PER_POINT + remainCurrent;
        }
    }

    /// <summary>距下一次回复 1 点的秒数；已满为 0（与 Tick 同一恢复时钟）</summary>
    public static int SecondsToNextPoint
    {
        get
        {
            Tick();
            var data = SaveSystem.Instance?.Data;
            if (data == null) return 0;
            if (data.stamina >= Max) return 0;
            long now = Now();
            long elapsed = Math.Max(0, now - data.lastStaminaUtc);
            int into = (int)(elapsed % REGEN_SECONDS_PER_POINT);
            int remain = REGEN_SECONDS_PER_POINT - into;
            if (remain >= REGEN_SECONDS_PER_POINT) remain = REGEN_SECONDS_PER_POINT;
            return remain;
        }
    }

    public static string FormatCountdown(int totalSeconds)
    {
        if (totalSeconds <= 0) return "";
        int h = totalSeconds / 3600;
        int m = (totalSeconds % 3600) / 60;
        int s = totalSeconds % 60;
        if (h > 0) return $"{h:D2}:{m:D2}:{s:D2}";
        return $"{m:D2}:{s:D2}";
    }

    public static void Tick(bool save = false)
    {
        var sys = SaveSystem.Instance;
        var data = sys?.Data;
        if (data == null) return;

        if (data.lastStaminaUtc <= 0)
            data.lastStaminaUtc = Now();

        // 【2026-11-03 主人拍板「体力每天 0 点补满，秒回保持 600 不变」】跨天补满结算：
        // 日键 ≠ 本地今日（DayKeyUtil.TodayKey 口径）→ 补满到上限（不足则补、已满/超满不动）+ 重置恢复时钟 + 强制存一次盘。
        // 写键后当日短路，后续高频 Tick（Current/IsFull/SecondsTo* 全走这里）不再重复落盘；禁止另写轮询/协程。
        // 补满用 Max(当前, 上限)，不压回超上限部分；结算必须放在按秒恢复之前——跨天瞬间读 Current 就应是满管。
        if (data.staminaDayKey != DayKeyUtil.TodayKey())
        {
            data.stamina = Mathf.Max(data.stamina, Max);
            data.staminaDayKey = DayKeyUtil.TodayKey();
            data.lastStaminaUtc = Now();
            sys.Save();
            return;   // 补满即满管（时钟已重置），与下方满管分支同口径，直接返回
        }

        if (data.stamina >= Max)
        {
            data.stamina = Max;
            data.lastStaminaUtc = Now();
            return;
        }

        long now = Now();
        long elapsed = now - data.lastStaminaUtc;
        if (elapsed < REGEN_SECONDS_PER_POINT) return;

        int gain = (int)(elapsed / REGEN_SECONDS_PER_POINT);
        if (gain <= 0) return;

        int before = data.stamina;
        data.stamina = Mathf.Min(Max, data.stamina + gain);
        data.lastStaminaUtc += (long)gain * REGEN_SECONDS_PER_POINT;
        if (data.stamina >= Max)
            data.lastStaminaUtc = now;

        if (save && data.stamina != before)
            sys.Save();
    }

    // ── 进本体力预扣（2026-11-15 主人拍板「冒险界面点进战斗那帧，顶条数字当场减」）──
    // 只服务冒险页经 PlayerJobSelectUI 进本的主线 / 活动副本；裂隙仍走 EndlessRiftRules 自己那套
    //（含每日次数与保存点确认的退还），两套标志互斥，互不读写。
    // 预扣 = 点按钮当帧就把真源扣掉（ResourceWallet 顺带刷新顶条数字并落盘）；
    // 成功进本由对应 TrySpendFor* 消费标志跳过二次扣费；取消 / 中断由 RefundEnterPrecharge 幂等退回。
    static bool _enterPrecharged;
    static int _enterPrechargeCost;
    static long _enterPrechargeLastUtc;

    /// <summary>点进战斗按钮当帧预扣本次进本体力（幂等）。金额由调用方按玩法真实消耗传入。</summary>
    public static bool PrechargeForEnter(int cost)
    {
        if (_enterPrecharged) return true;
        var data = SaveSystem.Instance?.Data;
        if (data == null || cost <= 0) return false;
        _enterPrechargeLastUtc = data.lastStaminaUtc;
        if (!TrySpend(cost)) return false;
        _enterPrechargeCost = cost;
        _enterPrecharged = true;
        return true;
    }

    /// <summary>本次进本被放弃 / 中断：原样退回预扣体力与恢复时钟（幂等、静默）。</summary>
    public static void RefundEnterPrecharge()
    {
        if (!_enterPrecharged) return;
        int cost = _enterPrechargeCost;
        long lastUtc = _enterPrechargeLastUtc;
        _enterPrecharged = false;
        _enterPrechargeCost = 0;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        // Add 内部已刷 HUD；notify/overflowToMail 全关 → 退还静默，不弹「获得体力」、不发邮件
        ResourceWallet.Add(ResourceWallet.ResourceType.Stamina, cost,
            save: false, notify: false, overflowToMail: false);
        data.lastStaminaUtc = lastUtc;
        SaveSystem.Instance?.Save();
    }

    /// <summary>进本扣费出口消费预扣标志：金额对得上就跳过二次扣费，返回 true。</summary>
    static bool ConsumeEnterPrecharge(int cost)
    {
        if (!_enterPrecharged || _enterPrechargeCost != cost) return false;
        _enterPrecharged = false;
        _enterPrechargeCost = 0;
        return true;
    }

    public static bool TrySpendForAdventure()
    {
        if (ConsumeEnterPrecharge(ADVENTURE_COST)) return true;   // 按钮当帧已预扣，跳过二次扣费
        return TrySpend(ADVENTURE_COST);
    }

    /// <summary>进支线岛扣体力（2026-10-23 主人拍板：10/次）。批 S1 新增，批 S3 战斗接入时调用。</summary>
    public static bool TrySpendForSideIsland()
    {
        return TrySpend(SideIslandDefs.SIDE_ISLAND_STAMINA_COST);
    }

    /// <summary>进活动副本（金币/徽记/卷轴）扣体力（2026-10-24 主人拍板：金币/徽记 10/次、卷轴 15/次）。</summary>
    public static bool TrySpendForActivityDungeon(ActivityDungeonKind kind)
    {
        int cost = ActivityDungeonRules.EntryStaminaCost(kind);
        if (ConsumeEnterPrecharge(cost)) return true;   // 按钮当帧已预扣，跳过二次扣费
        return TrySpend(cost);
    }

    // ── 体力药水（2026-10-18 主人拍板：药水改道具入背包，使用时才恢复；超出上限先确认、多余作废）──

    /// <summary>单瓶恢复量（2026-10-18 主人拍板：30 → 20；商店 shop_stamina_30 同口径）。</summary>
    public const int POTION_RESTORE = 20;

    /// <summary>背包里的体力药水数量。</summary>
    public static int PotionCount => SaveSystem.Instance?.Data?.staminaPotions ?? 0;

    /// <summary>使用一瓶药水会浪费多少点（不真正消耗）；不超上限返回 0。给确认弹窗预检用。</summary>
    public static int GetPotionWaste()
    {
        long max = ResourceWallet.GetMax(ResourceWallet.ResourceType.Stamina);
        long cur = Current;   // 先 Tick 回复再算
        long waste = cur + POTION_RESTORE - max;
        return waste > 0 ? (int)waste : 0;
    }

    /// <summary>从背包消耗一瓶体力药水：恢复量按上限截断，超出部分作废（调用方负责先弹确认）。</summary>
    public static bool UsePotion(out string msg)
    {
        msg = null;
        var data = SaveSystem.Instance?.Data;
        if (data == null) { msg = "存档未就绪"; return false; }
        if (data.staminaPotions <= 0) { msg = "没有体力药水"; return false; }

        Tick(save: true);
        long max = ResourceWallet.GetMax(ResourceWallet.ResourceType.Stamina);
        long cur = data.stamina;
        long add = Math.Min(POTION_RESTORE, Math.Max(0L, max - cur));
        data.stamina = (int)Math.Min(int.MaxValue, cur + add);
        data.staminaPotions -= 1;
        if (data.stamina >= Max)
            data.lastStaminaUtc = Now();   // 回满即重置恢复时钟（与 Tick 同一口径）
        SaveSystem.Instance.Save();
        GuildHallUI.RefreshAllHudStatic();
        msg = add >= POTION_RESTORE ? $"体力 +{add}" : $"体力 +{add}，{POTION_RESTORE - add} 点超出上限浪费";
        return true;
    }

    /// <summary>无限裂隙进本扣体力（15 体力；每日 2 次机会也在此同时扣，见 EndlessRiftRules.TryConsumeEnter）</summary>
    public static bool TrySpendForEndlessRift()
    {
        return TrySpend(ENDLESS_RIFT_COST);
    }

    /// <summary>按指定数额扣体力（主线 10 / 无限裂隙 20 共用一条链路）。</summary>
    static bool TrySpend(int cost)
    {
        Tick(save: true);
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Stamina, cost, save: true, notify: true))
            return false;
        // 开始不满回复计时
        var data = SaveSystem.Instance?.Data;
        if (data != null && data.stamina < Max && data.lastStaminaUtc <= 0)
            data.lastStaminaUtc = Now();
        SaveSystem.Instance?.Save();
        GuildHallUI.RefreshAllHudStatic();
        return true;
    }

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}
