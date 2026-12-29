using System;
using System.Collections.Generic;
using UnityEngine;

// 竞技场规则 partial —— 挑战上下文 / 结算 / 积分与记录（纯位移拆出，无逻辑改动）
public static partial class ArenaRules
{
    // ───────────────────────── 挑战上下文（真战斗进本快照，2026-10-30） ─────────────────────────

    /// <summary>一次竞技场挑战的对手快照（进本前由 <see cref="PrepareChallenge"/> 存，战斗侧 ArenaEnemySpawner 读）。</summary>
    public struct ChallengeContext
    {
        public bool Valid;      // 是否有进行中的挑战上下文
        public int LadderIdx;   // 榜单行号（= 机器人列表下标，与 BattleManager.ArenaChallengeRowIdx 同值）
        public string BotName;  // 对手名字（敌方佣兵名字牌用）
        public int Avatar;      // 对手头像编号（H001~H024 的数字段）
        public int Power;       // 对手战力
        public int Seed;        // 对手阵容种子（确定性）
    }

    static ChallengeContext _challenge;

    /// <summary>中途退出判负标记的 PlayerPrefs 键（值 = ladderIdx+1；0 = 无标记）。写入口 = PrepareChallenge，消费口 = ApplyBattleOutcome / SettlePendingQuitLoss。</summary>
    const string PendingLossKey = "ArenaPendingLossIdx";

    /// <summary>当前挑战上下文（战斗侧只读）。Valid=false = 没有进行中的挑战。</summary>
    public static ChallengeContext CurrentChallenge => _challenge;

    /// <summary>
    /// 进本前快照对手（2026-10-30「竞技场真战斗」新链）：把 ladderIdx + 对手（名字/头像/战力/种子）
    /// 存进静态 <see cref="_challenge"/> 供战斗侧（ArenaEnemySpawner）读，替代原「OnJobPicked 内当场掷骰」。
    /// 快照只读不改档——胜负结算（换位/积分）推迟到战斗结束由 <see cref="ApplyBattleOutcome"/> 落账。
    /// </summary>
    public static void PrepareChallenge(SaveData data, int rowIdx)
    {
        if (data == null || data.arenaBots == null || rowIdx < 0 || rowIdx >= data.arenaBots.Count)
        {
            Debug.LogError($"[Arena] PrepareChallenge 被拦：data={(data == null ? "空" : "有")} rowIdx={rowIdx}");
            _challenge = default;
            return;
        }
        var bot = data.arenaBots[rowIdx];
        if (bot == null)
        {
            Debug.LogError($"[Arena] PrepareChallenge 被拦：rowIdx={rowIdx} 机器人条目为空");
            _challenge = default;
            return;
        }
        _challenge = new ChallengeContext
        {
            Valid = true,
            LadderIdx = rowIdx,
            BotName = bot.name,
            Avatar = bot.avatar,
            Power = GetBotPower(data, rowIdx),
            Seed = bot.seed,
        };
        // 中途退出判负标记（2026-10-31 主人拍板「直接算输」）：进本即记下挑战目标，
        // 战斗正常落账（ApplyBattleOutcome 胜/负双口）时消费；没落账（中途退游戏/退战斗）→
        // 下次开竞技场弹窗 SettlePendingQuitLoss 补判负。存 PlayerPrefs 跨进程有效；+1 存储（0 行也能表达，0 = 无标记）。
        PlayerPrefs.SetInt(PendingLossKey, rowIdx + 1);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// 真战斗结算（2026-10-30 主人拍板「竞技场真战斗」，替代原掷骰制 <c>ResolveChallenge</c>——已删）：
    /// 【2026-10-30 晚积分版商店拍板】积分口径：赢 = WinBasePoints（每场固定，与连胜无关，
    ///     2026-11-11 主人拍板「连胜不应该有积分加成」）；
    /// 【2026-10-30 20:00 主人拍板】输 = -10（扣分掉名；原「输 +10 不掉名」口径随「名次按积分」一并作废）；
    /// 【2026-10-30 16:45 主人拍板】金币照发 +200（WinGold，走 ResourceWallet 入账；
    ///     胜局结算面板金币格在 BattleManager.SettleArenaVictoryCells）。
    /// 【2026-10-30 晚拍板「真战斗版阀门」】阀门字段全部恢复驱动：arenaWinStreak/arenaLossStreak/
    ///     arenaFreshWinsLeft/arenaLowPityLeft/arenaWinCapTarget/arenaPityTarget——
    ///     不掷骰判胜负，门状态改由 <see cref="GetValvePowerMultiplier"/> 在组队路径给敌方战力乘系数
    ///     （🔴 严禁进 IsChallengeable/CanEnter 等查询函数）；胜负仍由真实战斗产出。
    /// 换位制退役：胜/输积分落账后统一走 <see cref="RepositionByPoints"/>，按目标位次驱动重排——
    ///     胜局机器人同步加本场积分、升名 1~RankGainMax（前 TopTenRank 固定 1 名、第 1 名 0），败局掉名 1~RankGainMax；
    ///     重排后机器人降序、玩家位次与积分序一致，位移写 LastBattleAnim 动效标记。
    /// 公共：AddBattleRecord / CountArenaBattle / Save / FireChanged。
    /// </summary>
    public static void ApplyBattleOutcome(SaveData data, int ladderIdx, bool won, out int pts, out int powerDelta)
    {
        pts = 0;
        powerDelta = 0;
        LastBattleAnim = 0;   // 名次动效标记每场重写（非法目标提前 return 时保持 0 = 不播）
        // 中途退出判负标记消费（2026-10-31 主人拍板「直接算输」）：胜负任一口落账 = 这场战斗已正常打完，
        // 标记就地销毁（哪怕下方目标校验失败——败了不该反复补扣）。
        if (PlayerPrefs.HasKey(PendingLossKey)) PlayerPrefs.DeleteKey(PendingLossKey);
        if (data == null || data.arenaBots == null) return;
        EnsureDay(data);
        EnsureValveTargets(data);   // 老档/新档阀门目标懒初始化（幂等）

        int pos = Mathf.Clamp(data.arenaPlayerPos, 0, data.arenaBots.Count);
        int d = pos - ladderIdx;
        bool fromBelow = ladderIdx > pos;   // 下方目标 = 积分赛（IsChallengeable 同窗口：ChallengeableBelowCount）
        if (ladderIdx < 0 || ladderIdx >= data.arenaBots.Count
            || !(d >= 1 && d <= ChallengeableCount)
               && !(fromBelow && ChallengeableBelowCount > 0 && ladderIdx - pos <= ChallengeableBelowCount))
        {
            Debug.LogError($"[Arena] ApplyBattleOutcome 非法挑战目标 ladderIdx={ladderIdx}，playerPos={pos}");
            return;
        }

        var opponent = data.arenaBots[ladderIdx];   // 对手引用（记录用；赢的换位分支里另有局部 bot，同一对象）
        int myPower = GetPlayerPower(data);

        if (won)
        {
            // 上一把若是踩着保底线赢的（来时连输已达标）→ 保底消费完毕，重掷目标（只掷「场次」，不定胜负）
            bool pityConsumed = data.arenaLossStreak >= data.arenaPityTarget;

            // 胜利得分 = WinBasePoints 固定值（2026-11-11 主人拍板「连胜不应该有积分加成」：
            // 原「连赢数 × StreakBonusStep 封顶 StreakBonusCap」叠加已删，连胜计数只留熔断门用）。
            pts = WinBasePoints;

            // 【2026-11-16 主人拍板】商店分单独发放：赢一场 +WinBasePoints，跨赛季累计不清零；输不扣（只扣赛季分）。
            data.arenaShopPoints += WinBasePoints;

            // 换位制退役（2026-10-30 20:00 主人拍板「名次按积分」）：不再 RemoveAt/Insert 换位，
            // 名次统一由积分落账后的 RepositionByPoints 按分重排（上下方目标同口径）。

            // 金币照发 +200（2026-10-30 16:45 主人拍板恢复）：走 ResourceWallet 入账（save 随函数末尾统一落盘，
            // notify:false 防与结算面板金币格双提示）。败局不发金，败局 toast 现状不动。
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, WinGold, save: false, notify: false);

            powerDelta = Mathf.RoundToInt(myPower * PowerGainOnWin);
            data.arenaPlayerPower = Mathf.Max(100, myPower + powerDelta);
            data.arenaWinStreak++;                                        // 连赢计数（熔断门用；不参与积分，2026-11-11 拍板）
            data.arenaLossStreak = 0;                                     // 赢即断连输链
            if (data.arenaFreshWinsLeft > 0) data.arenaFreshWinsLeft--;   // 新手必赢消耗
            if (data.arenaLowPityLeft > 0) data.arenaLowPityLeft--;       // 低分保底消耗
            if (pityConsumed)
                data.arenaPityTarget = UnityEngine.Random.Range(PityMin, PityMax + 1);   // 保底打完重掷（橡皮筋同款节奏）
        }
        else
        {
            pts = LosePointsDelta;   // 输一场 -10（2026-10-30 20:00 主人拍板「失败减10」：扣分后按受控位数掉名；低分保底兜底）
            powerDelta = -Mathf.RoundToInt(myPower * PowerDropOnLose);
            data.arenaPlayerPower = Mathf.Max(100, myPower + powerDelta);
            data.arenaWinStreak = 0;    // 连赢清零（输一把断连）
            data.arenaLossStreak++;     // 连输计数（保底门用）
            data.arenaWinCapTarget = UnityEngine.Random.Range(WinCapMin, WinCapMax + 1);   // 连赢链断 → 重掷熔断目标
        }
        // 低分保底（armed 口径）：积分落账后仍 ≤ LowScorePityAt 且无进行中保底 → 再送 N 场必赢（橡皮筋，直到爬出低分区）
        data.arenaPoints = Mathf.Max(0, data.arenaPoints + pts);   // 守卫：积分永不扣成负数
        // 目标位次驱动重排：胜局升名 1~RankGainMax（前 TopTenRank 固定 1、第 1 名 0），败局掉名 1~RankGainMax；
        // 已垫底时目标位次钳到机器人总数、位移为 0。位移写 LastBattleAnim 动效标记（正=升 / 负=降 / 0=没动）。
        int step = (pos + 1) <= TopTenRank ? 1 : UnityEngine.Random.Range(1, RankGainMax + 1);
        int desiredGain = won ? Mathf.Min(step, pos) : -UnityEngine.Random.Range(1, RankGainMax + 1);
        LastBattleAnim = RepositionByPoints(data, desiredGain);
        data.arenaBattlesTotal++;                    // 累计场次（机器人分数天花板驱动，2026-10-30 20:10 主人拍板「根据玩家玩的次数改变」）
        if (data.arenaPoints <= LowScorePityAt && data.arenaLowPityLeft <= 0)
            data.arenaLowPityLeft = LowScorePityWins;
        AddBattleRecord(data, opponent, won, pts);   // 对战记录（对手/胜败/分值/时间；败局也记 +10）
        data.CountArenaBattle();   // 每日任务「对战 N 场」计数：一场一计，不论胜负
        SaveSystem.Instance?.Save();
        FireChanged();
    }

    /// <summary>
    /// 按目标位次重排机器人积分序（唯一重排口）：desiredGain &gt; 0 升名、&lt; 0 降名、= 0 名次完全不变。
    /// 先按分降序排好，再把夹在旧位次与目标位次之间的机器人分数压到玩家分之下（升名）或抬到玩家分之上（降名），
    /// 最后降序重排。结束后数组按分降序，且分数 ≥ 玩家分的机器人个数恰等于 arenaPlayerPos。
    /// 返回名次位移（正=上升 / 负=下降 / 0=没动）：战斗结算按胜负给出升/降位数并写 LastBattleAnim 动效；
    /// 跨天漂移、游玩中刷新、商店消费传 0，只把积分序对齐回原位次、玩家名次不变。
    /// </summary>
    public static int RepositionByPoints(SaveData data, int desiredGain)
    {
        int oldPos = Mathf.Clamp(data.arenaPlayerPos, 0, data.arenaBots.Count);
        data.arenaBots.Sort((a, b) => (b == null ? 0 : b.points).CompareTo(a == null ? 0 : a.points));
        int count = data.arenaBots.Count;
        int targetPos = Mathf.Clamp(oldPos - desiredGain, 0, count);
        int rawPos = 0;
        for (int i = 0; i < count; i++)
        {
            var b = data.arenaBots[i];
            if ((b == null ? 0 : b.points) >= data.arenaPoints) rawPos++;
            else break;
        }
        if (targetPos < rawPos)
        {
            if (data.arenaPoints <= 0)
            {
                // 玩家 0 分：机器人分非负，不可能压到玩家分之下；按积分序落位（fail closed，纠正失序存档）
                Debug.LogError("[Arena] 玩家 0 分却要求升名，按积分序落位（失序存档）");
                targetPos = Mathf.Clamp(rawPos, 0, count);
            }
            else
            {
                for (int j = targetPos; j < rawPos; j++)
                    if (data.arenaBots[j] != null)
                        data.arenaBots[j].points = Mathf.Max(0, data.arenaPoints - 1 - (j - targetPos));
            }
        }
        else if (targetPos > rawPos)
            for (int j = rawPos; j < targetPos; j++)
                if (data.arenaBots[j] != null)
                    data.arenaBots[j].points = Mathf.Max(data.arenaBots[j].points, data.arenaPoints + 1 + (targetPos - 1 - j));
        data.arenaBots.Sort((a, b) => (b == null ? 0 : b.points).CompareTo(a == null ? 0 : a.points));
        data.arenaPlayerPos = targetPos;
        return oldPos - targetPos;
    }

    /// <summary>
    /// 中途退出判负补账（2026-10-31 主人拍板「是不是应该算跳过战斗或者直接算输」→ 直接算输）：
    /// 有未落账的挑战标记（PrepareChallenge 写、战斗正常落账消费）→ 按 ApplyBattleOutcome 败局口径
    /// 结算（-10 分掉名 / 连赢断链 / 战力回落，唯一出口不另写第二套败局账）+ toast 告知。
    /// 调用口 = ArenaPopupUI.Open（进弹窗先补账再刷榜）。返回是否实际结算。
    /// 注意：跨天漂移后目标可能不在可挑战窗口内 → ApplyBattleOutcome 自校验 LogError 拒绝，
    /// 此时标记已消费不再补扣（fail closed，不软锁）。
    /// </summary>
    public static bool SettlePendingQuitLoss()
    {
        if (!PlayerPrefs.HasKey(PendingLossKey)) return false;
        int idx = PlayerPrefs.GetInt(PendingLossKey) - 1;
        PlayerPrefs.DeleteKey(PendingLossKey);
        var data = D;
        if (data == null || data.arenaBots == null || idx < 0 || idx >= data.arenaBots.Count)
        {
            Debug.LogError($"[Arena] 中途退出判负补账被拦：data={(data == null ? "空" : "有")} idx={idx}");
            return false;
        }
        ApplyBattleOutcome(data, idx, false, out int pts, out _);
        GlobalToastUI.Show($"上次挑战中途退出，判负 {pts} 分", true);
        return true;
    }

    /// <summary>
    /// 竞技场商店扣积分（积分版商店唯一扣费出口）：
    /// 余额不足返回 false（调用方弹「积分不足」），守卫禁负数；扣积分后按原名次对齐积分序、排名不变
    /// （扣分后会有更多机器人达到玩家分，需把它们压回玩家分之下，避免后续刷新时莫名掉名）。
    /// </summary>
    public static bool TrySpendPoints(SaveData data, int amount)
    {
        if (data == null || amount <= 0) return false;
        if (data.arenaPoints < amount) return false;   // 守卫：不足不扣，禁负数
        data.arenaPoints -= amount;
        RepositionByPoints(data, 0);
        SaveSystem.Instance?.Save();
        FireChanged();
        return true;
    }

    /// <summary>
    /// 【2026-11-16 主人拍板】竞技场商店分扣费（商店唯一扣费出口）：
    /// 余额不足返回 false（调用方弹「商店分不足」），守卫禁负数；只扣 arenaShopPoints，
    /// 🔴 不碰 arenaPoints、不调 RepositionByPoints —— 买东西绝不影响排名。
    /// </summary>
    public static bool TrySpendShopPoints(SaveData data, int amount)
    {
        if (data == null || amount <= 0) return false;
        if (data.arenaShopPoints < amount) return false;   // 守卫：不足不扣，禁负数
        data.arenaShopPoints -= amount;
        SaveSystem.Instance?.Save();
        FireChanged();
        return true;
    }

    /// <summary>记一条对战记录（新→旧，超出 BattleRecordMax 裁尾）。只记 对手头像/名字/胜败/分值/时间。
    /// 【2026-10-30 20:00 拍板】points = 当场积分变化（胜 = WinBasePoints 固定值，与连胜无关 / 败 = LosePointsDelta 为负），显示侧统一带符号。</summary>
    static void AddBattleRecord(SaveData data, ArenaBotEntry bot, bool won, int points)
    {
        if (bot == null) return;
        data.arenaBattleRecords ??= new List<ArenaBattleRecord>();
        data.arenaBattleRecords.Insert(0, new ArenaBattleRecord
        {
            name = bot.name,
            avatar = bot.avatar,
            won = won,
            points = points,   // 当场积分变化（胜局为正、败局为 LosePointsDelta），显示侧带符号
            time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });
        if (data.arenaBattleRecords.Count > BattleRecordMax)
            data.arenaBattleRecords.RemoveRange(BattleRecordMax, data.arenaBattleRecords.Count - BattleRecordMax);
    }

    /// <summary>
    /// 看激励视频加挑战次数（每天最多 AdViewCapPerDay 次，每次 +AdBonusTries）。
    /// 回调内重新对日 + 重验上限，防跨天/连点超发（照 ResourceAdRewards 口径）。
    /// </summary>
    public static void RequestAdBonus()
    {
        var data = D;
        if (data == null) return;
        EnsureDay(data);
        if (data.arenaAdViewsToday >= AdViewCapPerDay)
        {
            GlobalToastUI.Show("今天的广告次数已经看完啦", true);
            return;
        }
        if (RewardedAdBridge.PlatformClosed)
        {
            GlobalToastUI.Show("暂未开放", true);   // 【2026-11-01】转微信小游戏过渡期
            return;
        }
        if (AdKillSwitch.AdsOff)
        {
            GlobalToastUI.Show("广告维护中，请稍后再试", true);
            return;
        }
        GlobalToastUI.Show("广告加载中…");
        RewardedAdBridge.ShowRewarded("arena_tries", ok =>
        {
            if (!ok)
            {
                GlobalToastUI.Show("激励未完成，次数未发放", true);
                return;
            }
            EnsureDay(data);   // 广告窗口期可能跨天，回调内重对
            if (data.arenaAdViewsToday >= AdViewCapPerDay) return;
            data.arenaAdViewsToday++;
            SaveSystem.Instance?.Save();
            GlobalToastUI.Show($"挑战次数 +{AdBonusTries}！", false);
            FireChanged();
        });
    }

    /// <summary>取走并清空赛季结算横幅（打开弹窗时消费一次）。</summary>
    public static string TakeSeasonNotice(SaveData data)
    {
        if (data == null || string.IsNullOrEmpty(data.arenaSeasonNotice)) return "";
        string s = data.arenaSeasonNotice;
        data.arenaSeasonNotice = "";
        SaveSystem.Instance?.Save();
        return s;
    }
}
