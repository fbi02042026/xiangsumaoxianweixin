using System;
using System.Collections.Generic;

/// <summary>
/// SaveData 每日/周常任务（2026-12-29 从 SaveData.cs 纯位移拆出，内容原样未改）。
/// 通关计数发经验、周键、跨天跨周归零、各类计数入口、任务奖励领取记录。
/// </summary>
public partial class SaveData
{
    /// <summary>每日任务「通关 3 关」：当日累计通关达阈值且未领过则发经验（不再发天赋石，天赋石只随关卡出）。返回发放经验数。</summary>
    public int TryDailyClearTaskExp()
    {
        string today = DayKeyUtil.TodayKey();
        if (string.IsNullOrEmpty(today)) return 0;
        // 【2026-12-15 主人拍板「引导结束后开放任务」】未开启不累计、不产生待发经验，
        // 避免玩家在引导期攒下「今日通关」进度，一解锁就白拿一条奖励。
        if (!DailyTasksUnlocked) return 0;
        if (dailyStageClearDayKey != today)
        {
            dailyStageClearDayKey = today;
            dailyStageClearCount = 0;
            dailyClearExpPending = 0;   // 【2026-12-30】跨天清掉昨日没领的待发经验（日常日清，改手动领取后才有「过夜未领」）
        }
        dailyStageClearCount++;
        // 【2026-12-30 主人拍板「每日任务改手动领取」】达标不再当场记「已领取」（原写 dailyClearTaskClaimDayKey），
        // 只返回待发经验数交给 ChapterManager 累加 dailyClearExpPending；真正落「已领取」在任务条点击领取
        // （DailyTaskSystem.ClaimDaily）。条件改 == ：不写 claimDayKey 后原 >= 会在第 4、5 关重复入账。
        if (dailyStageClearCount == DAILY_CLEAR_TASK_NEED && dailyClearTaskClaimDayKey != today)
            return DAILY_CLEAR_TASK_EXP;
        return 0;
    }

    // === 每日/周常任务计数（2026-10-29 扩编；写入侧挂钩见 DailyTaskSystem 头注释）===

    /// <summary>本周周一的 yyyyMMdd（周任务刷新键；周一 0 点跨周）。</summary>
    public static int WeekMondayKey()
    {
        System.DateTime d = System.DateTime.Now.Date;
        int dow = (int)d.DayOfWeek;
        if (dow == 0) dow = 7;   // DayOfWeek 周日=0，换算成周一开头
        d = d.AddDays(-(dow - 1));
        return int.Parse(d.ToString("yyyyMMdd"));
    }

    /// <summary>
    /// 【2026-12-15 主人拍板「引导结束后开放任务」】每日 / 周常任务真源 = 新手引导完成（tutorialDone）。
    /// 与佣兵队列（FeatureUnlock.MercQueueOpen）同批开放，早于宠物（通关第 3 关）/ 每日登录（第 4 关）。
    /// 未开启：任务栏日常行只显示「完成新手引导后开启」、面板日常页只给解锁提示、计数器不累加、Settle 不发放。
    /// 🔴 不要再改回 HasStageCleared(1,4)：那是旧的第 5 关门槛，与本口径冲突。
    /// </summary>
    public bool DailyTasksUnlocked => tutorialDone;

    /// <summary>跨天/跨周归零（幂等；所有计数入口与读进度前都先调）。</summary>
    public void EnsureDailyTaskKeys()
    {
        string today = DayKeyUtil.TodayKey();
        if (dailyTaskDayKey != today)
        {
            dailyTaskDayKey = today;
            dailyGoldGained = 0;
            dailyKillNormal = 0;
            dailyKillBoss = 0;
            dailyRecruitMerc = 0;
            dailyArenaBattle = 0;
            dailyPetFeed = 0;
            dailyTalentClick = 0;
            dailyMercStarUp = 0;
            dailyActivityClear = 0;
            dailyRiftClear = 0;
            dailyMercTalk = 0;
        }
        int wk = WeekMondayKey();
        if (weeklyTaskWeekKey != wk)
        {
            weeklyTaskWeekKey = wk;
            weeklyMercStarUp = 0;
        }
    }

    /// <summary>今日获取金币（实到账 add；溢出进邮件的部分不计入任务进度）。</summary>
    public void CountGoldGain(long added)
    {
        if (added <= 0) return;
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加，解锁当天从 0 开始
        EnsureDailyTaskKeys();
        dailyGoldGained += (int)System.Math.Min(added, (long)int.MaxValue);
    }

    /// <summary>今日击败小怪 / 击杀 Boss（精英按小怪算）。</summary>
    public void CountKill(bool isBoss)
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        if (isBoss) dailyKillBoss++;
        else dailyKillNormal++;
    }

    /// <summary>今日获取佣兵（UnlockMerc 新解锁时内调）。</summary>
    public void CountRecruit()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyRecruitMerc++;
    }

    /// <summary>今日竞技场对战一场（ResolveChallenge 结算完调；不论胜负都算场次）。</summary>
    public void CountArenaBattle()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyArenaBattle++;
    }

    /// <summary>今日喂养宠物一次（2026-11-25 新增；PetUI.Actions.TryFeed 扣费成功、属性已落盘后调）。</summary>
    public void CountPetFeed()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyPetFeed++;
    }

    /// <summary>今日点亮/升级天赋一次（2026-11-25 新增；TalentSystem 两个成功入口各调一次，与 talentClickTotal 同点）。</summary>
    public void CountTalentClick()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyTalentClick++;
    }

    /// <summary>今日活动副本通关一次（2026-11-25 新增；ActivityDungeonRules.MarkCleared 是四本共同出口，只在这一处挂）。</summary>
    public void CountActivityClear()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyActivityClear++;
    }

    /// <summary>今日无限裂隙通关一层（2026-11-25 新增；BattleManager.SettleEndlessStageClear 每层调一次）。</summary>
    public void CountRiftClear()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyRiftClear++;
    }

    /// <summary>今日与佣兵闲聊一次（2026-11-25 新增；MercFavorSystem.Talk 成功后调）。</summary>
    public void CountMercTalk()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        dailyMercTalk++;
    }

    /// <summary>
    /// 天赋点击累计数（2026-11-04 主人拍板「可以独立计数」）：每次成功花费天赋石点亮/升级右列 +1，
    /// 累计不清零。主线 upgrade_talent 任务改按此计数（旧口径=天赋石消耗量，一次点击花多石会
    /// 一次完成任务，与文案「点 N 次」不符）。左列是金币购买，不计。
    /// </summary>
    public long talentClickTotal = 0;

    /// <summary>本周升星佣兵（TryStarUp 成功时调）。2026-11-25 起周常分类取消，同点再累一份日计数
    /// （daily_starup 走日常限定日，周四五六出现）；weekly 字段保留仅为存档兼容，不再有任务读它。</summary>
    public void CountMercStarUp()
    {
        if (!DailyTasksUnlocked) return;   // 日常未开启（引导未完成）不累加
        EnsureDailyTaskKeys();
        weeklyMercStarUp++;
        dailyMercStarUp++;
    }

    /// <summary>按任务表 targetType 读当前进度（未知类型返回 0）。</summary>
    public int GetTaskCounter(string targetType)
    {
        EnsureDailyTaskKeys();
        switch (targetType)
        {
            case "daily_gain_gold": return dailyGoldGained;
            case "daily_kill_normal": return dailyKillNormal;
            case "daily_kill_boss": return dailyKillBoss;
            case "daily_recruit_merc": return dailyRecruitMerc;
            case "daily_arena_battle": return dailyArenaBattle;
            case "daily_pet_feed": return dailyPetFeed;   // 2026-11-25 新增（喂养一次宠物）
            case "daily_talent_click": return dailyTalentClick;   // 2026-11-25 新增（点亮一次天赋）
            case "daily_merc_starup": return dailyMercStarUp;     // 2026-11-25 由周常改日常限定日
            case "daily_activity_clear": return dailyActivityClear;   // 2026-11-25 新增（活动副本通关）
            case "daily_rift_clear": return dailyRiftClear;       // 2026-11-25 新增（裂隙通关）
            case "daily_merc_talk": return dailyMercTalk;         // 2026-11-25 新增（佣兵闲话）
            case "weekly_merc_starup": return weeklyMercStarUp;
            case "talent_click_total": return (int)Math.Min(talentClickTotal, int.MaxValue);   // 主线 upgrade_talent 独立点击计数（累计）
            case "daily_login": return loginLastDay == DayKeyUtil.TodayKey() ? 1 : 0;   // 打开游戏即完成（DailyLoginSystem.OnEnterGame 落 loginLastDay；2026-10-29 主人拍板「不要强制玩家点击领取」）
            default: return 0;
        }
    }

    /// <summary>任务奖励是否已按该日/周键发放过（防重复发放）。</summary>
    public bool IsTaskRewardClaimed(string taskId, int keyInt)
        => taskRewardClaimDay != null && taskRewardClaimDay.TryGetValue(taskId, out int v) && v == keyInt;

    /// <summary>标记任务奖励已发放（Dictionary 双写 entries，随存档走）。</summary>
    public void MarkTaskRewardClaimed(string taskId, int keyInt)
    {
        if (IsTaskRewardClaimed(taskId, keyInt)) return;
        taskRewardClaimDay ??= new Dictionary<string, int>();
        taskRewardClaimDay[taskId] = keyInt;
        taskRewardClaimEntries = new List<StringIntEntry>(taskRewardClaimDay.Count);
        foreach (var kv in taskRewardClaimDay)
            taskRewardClaimEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
    }
}
