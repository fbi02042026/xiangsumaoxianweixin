using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// 每日任务领取器（2026-10-29 新增；2026-11-25 主人拍板「周常不要单独设置」→ 周常分类取消，改为限定星期出现）。
///
/// 【2026-12-30 主人拍板「每日任务改手动领取」】原「达标自动发（任务栏 0.5s 轮询 → Settle 自动结算）」
/// 已停用：达标后任务条日常行停在完成态（变暗 + ✓ 图标），点一下才发奖并弹汇总 toast，领完自动换下一条
/// （下一条达标未领 / 下一条未完成 / 今日已完成）。领取唯一出口 = QuestBarBinder.OnClickDaily →
/// <see cref="ClaimDaily"/>；不再随轮询自动发。
///
/// 数据口径不变：进度真源 = SaveData.GetTaskCounter(targetType)（daily_clear 专属 = dailyStageClearCount），
/// 防重键：通用日常 = SaveData.taskRewardClaimDay[id] == 今日 yyyyMMdd；daily_clear = dailyClearTaskClaimDayKey == 今日。
/// 奖励 = quest.csv 的 reward_stones（天赋石）+ reward_diamond（钻石）+ reward_exp（经验，
/// 走 LevelSystem.AddDirectExp）；完成另发里程点数（AdventureLogMileage.TryGrantOnce，防重键含日键）。
///
/// 计数挂钩（写入侧，散在各咽喉；计数器本体在 SaveData.Count*）：
///   金币收入 = ResourceWallet.Add(Gold)；击败小怪/击杀Boss = BattleManager.OnMonsterDead；
///   获取佣兵 = SaveData.UnlockMerc（新解锁）；升星佣兵 = MercStarSystem.TryStarUp（成功）；
///   竞技场对战场次 = ArenaRules.ResolveChallenge（一场一计，不论胜负，2026-10-30 新增）；
///   喂养宠物 = PetUI.Actions.TryFeed（扣费成功）；点亮/升级天赋 = TalentSystem.TryUnlock/TryUpgradeRightNode（成功）；
///   活动副本 = ActivityDungeonRules.MarkCleared（四本共同出口）；裂隙 = BattleManager.SettleEndlessStageClear；
///   佣兵闲话 = MercFavorSystem.Talk（成功）。后四项 2026-11-25 新增（配套限定日任务）。
/// 开启门槛（2026-12-15 主人拍板）：日常整体在新手引导结束后开启，
///   真源 = SaveData.DailyTasksUnlocked（= tutorialDone）；未开启时本类直接拒绝领取、计数器不累加、任务栏/面板只显示解锁提示。
/// daily_clear 的待发经验仍在通关时累进 SaveData.dailyClearExpPending（ChapterManager.OnStageComplete），
///   领取时由本类发放并写 dailyClearTaskClaimDayKey（跨天未领会清掉，见 SaveData.TryDailyClearTaskExp）。
/// </summary>
    public static class DailyTaskSystem
    {
        /// <summary>失败局（阵亡/撤离）标记：BattleManager.TriggerLegacyFlow 在失败回城时置 true。
        /// 【2026-12-30】改手动领取后原 Settle 的「失败局每日通关经验压 1/3」不再自动结算，本标记暂无人消费；
        /// 保留字段/赋值防断链，以后要做领取侧折算再接入。</summary>
        public static bool LastRunFailed { get; set; }

        /// <summary>
        /// 【2026-12-30 主人拍板「每日任务改手动领取」】领取一条已达标未领取的日常：
        /// 发奖（天赋石 / 钻石 / 经验 + 里程 + 埋点）→ 写已领取标记 → 弹一条汇总 toast → 落盘。
        /// 成功返回 true；未达标 / 已领 / 今日不出现 / 表没配奖励 → false。
        /// 缺表缺行照旧 LogError 不静默；缺表时返回 false 不崩。
        /// </summary>
        public static bool ClaimDaily(string rowId)
        {
            var saveSys = SaveSystem.Instance;
            SaveData data = saveSys != null ? saveSys.Data : null;
            if (data == null || string.IsNullOrEmpty(rowId)) return false;
            if (!QuestTable.HasData) return false;
            if (!data.DailyTasksUnlocked) return false;   // 引导未结束：日常整体未开启
            data.EnsureDailyTaskKeys();

            string today = DayKeyUtil.TodayKey();
            int keyInt = int.Parse(today);

            // ① 今日通关（专属链路：进度 = dailyStageClearCount，奖励 = 通关时累加的 dailyClearExpPending）
            if (rowId == "daily_clear")
            {
                if (data.dailyClearTaskClaimDayKey == today) return false;
                if (MainQuestSystem.TodayClearCount() < SaveData.DAILY_CLEAR_TASK_NEED) return false;
                int pending = data.dailyClearExpPending > 0 ? data.dailyClearExpPending : SaveData.DAILY_CLEAR_TASK_EXP;
                data.dailyClearTaskClaimDayKey = today;
                data.dailyClearExpPending = 0;
                saveSys.Save();   // 先落盘「已领取」，防重复发
                // 额度沿用原口径：本笔最多升 1 级（stageLevelUpCapLevel 是回城同一会话额度，0 时按 playerLevel+1）
                int cap = data.stageLevelUpCapLevel > 0 ? data.stageLevelUpCapLevel : data.playerLevel + 1;
                LevelSystem.AddDirectExp(pending, cap);
                RewardPopupUI.ShowClaimRewards(0, 0, 0, 0, new[] { "经验 +" + pending });
                Analytics.QuestComplete(rowId);
                MainQuestSystem.NotifyChanged();
                Debug.Log("[DailyTask] claim: daily_clear 补发经验 +" + pending);
                return true;
            }

            // ② 其余日常（通用计数：进度 = GetTaskCounter(targetType)，奖励 = 天赋石 / 钻石 / 经验）
            if (!QuestTable.TryDaily(rowId, out var row))
            {
                Debug.LogError("[DailyTask] ClaimDaily: quest.csv 找不到日常行 " + rowId);
                return false;
            }
            // 限定日（weekdays）+ 功能门槛：与展示层同一出口（MainQuestSystem.DailyRowActiveToday），今天不出现/功能未开不发。
            if (!MainQuestSystem.DailyRowActiveToday(row)) return false;
            if (row.rewardStones <= 0 && row.rewardExp <= 0 && row.rewardDiamond <= 0) return false;   // 表没配奖励就不发不吞
            if (data.IsTaskRewardClaimed(rowId, keyInt)) return false;
            int progress = data.GetTaskCounter(row.targetType);
            if (progress < row.targetCount) return false;

            data.MarkTaskRewardClaimed(rowId, keyInt);

            // 【2026-12-19 主人拍板】日常任务完成发里程点数 3 点/条（防重键含日键，跨天可再完成再发）。
            AdventureLogMileage.TryGrantOnce("dailyTask:" + row.id + ":" + keyInt,
                AdventureLogMileage.DailyMileagePerTask, save: false, silent: true);

            if (row.rewardStones > 0)
                ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, row.rewardStones, save: true, notify: false);
            if (row.rewardDiamond > 0)
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, row.rewardDiamond, save: true, notify: false);
            // 【2026-11-12 主人拍板】其它日常任务按当前等级重算额度（单个任务最多升 1 级），多个任务逐个领逐次弹升级窗。
            if (row.rewardExp > 0)
                LevelSystem.AddDirectExp(row.rewardExp, data.playerLevel + 1);

            // 【2026-12-30】领取提示走汇总 toast（与冒险日志领取同款，不弹「获得奖励」窗）；经验也并进 toast
            var extras = new List<string>();
            if (row.rewardExp > 0) extras.Add("经验 +" + row.rewardExp);
            RewardPopupUI.ShowClaimRewards(0, 0, row.rewardStones, row.rewardDiamond,
                extras.Count > 0 ? extras.ToArray() : null);

            Analytics.QuestComplete(row.id);
            MainQuestSystem.NotifyChanged();
            saveSys.Save();
            Debug.Log("[DailyTask] claim: " + row.id + " +" + row.rewardStones + " 石 +" + row.rewardDiamond
                + " 钻 +" + row.rewardExp + " exp");
            return true;
        }
}
