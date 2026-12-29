using System;
using UnityEngine;

// 无限裂隙规则（纯位移自 BattleModes.cs 拆出，无逻辑改动）
/// <summary>
/// 无限裂隙规则：每日次数、进度读写、层数推导。纯静态，不碰战斗核心。
/// 进度真源 = SaveData.endlessRiftClearedStage（**本轮**已通关最高层）；记录点 = 本值 / 10 × 10（每 10 层存档）。
/// 生涯最高另存 SaveData.endlessRiftBestStage（重置进度不清它，排行榜/日志用）。
/// </summary>
public static class EndlessRiftRules
{
    /// <summary>跨天清零每日次数（照 ResourceAdRewards.EnsureDay 的 dayKey 模式）。
    /// 【2026-10-28 改】UTC→本地日（0 点刷新，与每日登录/商店同口径）；
    /// 升级兼容：旧 UTC 键在本地 0~8 点 == 本地今天 → 平移保留次数，不清零加次数（主人拍板）。
    /// 平移立即落盘（Load 正常路径不写盘，防平移丢失后清零多领，理由同 ResourceAdRewards.EnsureDay）。</summary>
    public static void EnsureDay(SaveData data)
    {
        if (data == null) return;
        string today = DayKeyUtil.TodayKey();
        if (data.endlessRiftDayKey == today) return;
        if (DayKeyUtil.LegacyUtcDayKeyStillToday(data.endlessRiftDayKey))
        {
            data.endlessRiftDayKey = today;
            SaveSystem.Instance?.Save();
            return;
        }
        data.endlessRiftDayKey = today;
        data.endlessRiftTriesToday = 0;
    }

    /// <summary>今日剩余进入次数</summary>
    public static int TriesLeft(SaveData data)
    {
        EnsureDay(data);
        return Mathf.Max(0, GameConfig.ENDLESS_DAILY_TRIES - (data?.endlessRiftTriesToday ?? 0));
    }

    // 【2026-11-15 主人拍板「顶条数字当场 -15，进战斗按钮也扣费」】裂隙体力扣费前移到职业弹窗
    // 「进入裂隙」按钮当帧：只预扣体力，每日次数仍在 TryConsumeEnter 真正进本时扣，取消不占次数。
    // 预扣后所有「不进本」出口（关职业窗 / 保存点确认点退出 / 点暗底）统一走 Refund 这一条退还出口；
    // 成功进本由 TryConsumeEnter 消费掉预扣标志，绝不重复扣。
    static bool _staminaPrecharged;
    static long _prechargeLastUtc;
    public static bool IsStaminaPrecharged => _staminaPrecharged;

    /// <summary>点「进入裂隙」当帧预扣 15 体力（次数不动）。幂等；次数用完 / 体力不足返回 false。</summary>
    public static bool PrechargeStamina()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (_staminaPrecharged) return true;
        EnsureDay(data);
        if (data.endlessRiftTriesToday >= GameConfig.ENDLESS_DAILY_TRIES)
        {
            GlobalToastUI.Show($"今天的裂隙挑战次数已用完（{GameConfig.ENDLESS_DAILY_TRIES}/{GameConfig.ENDLESS_DAILY_TRIES}）", true);
            return false;
        }
        _prechargeLastUtc = data.lastStaminaUtc;
        if (!StaminaSystem.TrySpendForEndlessRift()) return false;   // 真源扣了，ResourceWallet 顺带刷新顶条数字
        _staminaPrecharged = true;
        return true;
    }

    /// <summary>本次进本流程被放弃：把预扣的 15 点原样退还（体力与恢复时钟都还原）。幂等。</summary>
    public static void RefundPrechargedStamina()
    {
        if (!_staminaPrecharged) return;
        _staminaPrecharged = false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        // Add 内部已刷 HUD；notify/overflowToMail 全关 → 退还静默，不弹「获得体力」、不发邮件
        ResourceWallet.Add(ResourceWallet.ResourceType.Stamina,
            StaminaSystem.ENDLESS_RIFT_COST, save: false, notify: false, overflowToMail: false);
        data.lastStaminaUtc = _prechargeLastUtc;
        SaveSystem.Instance?.Save();
    }

    /// <summary>
    /// 进本：扣 1 次每日机会 + 15 体力，然后落盘标记。
    /// 【2026-11-14 主人拍板「一次进本死亡再出来算一次」】次数改在**进本**时扣（原来每打通一层扣 1 次，
    /// 一次进本最多连打 2 层就被强制回城，根本摸不到第 10 层记录点）。通关不再扣，一直续层到死。
    /// 次数为 0 或体力不足都返回 false 并弹对应提示（体力不足时次数不扣，避免白扣一次）。
    /// 【2026-11-15】按钮当帧已预扣体力时这里只消费标志、不再二次扣费；次数照扣。
    /// </summary>
    public static bool TryConsumeEnter()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        EnsureDay(data);
        if (data.endlessRiftTriesToday >= GameConfig.ENDLESS_DAILY_TRIES)
        {
            RefundPrechargedStamina();   // 预扣落空：退回去，别让玩家白扣 15 点
            GlobalToastUI.Show($"今天的裂隙挑战次数已用完（{GameConfig.ENDLESS_DAILY_TRIES}/{GameConfig.ENDLESS_DAILY_TRIES}）", true);
            return false;
        }
        // 按钮当帧已预扣 → 这里只消费标志、跳过二次扣费；次数照扣
        if (_staminaPrecharged)
            _staminaPrecharged = false;
        else if (!StaminaSystem.TrySpendForEndlessRift())
            return false;   // 体力不足：ResourceWallet.TrySpend 内已弹「体力不足」
        data.endlessRiftTriesToday++;
        // 虚拟排行榜的闲置衰减锚点（2026-10-24）：只有真实进本才写，隔了几天没玩排名会回落
        data.endlessRiftLastPlayDayKey = DateTime.UtcNow.ToString("yyyyMMdd");
        // 【2026-11-02 晚】「新纪录」角标的清账点：进本即视为玩家已看到（回城那波展示结束）
        NewRecordPendingShow = false;
        SaveSystem.Instance?.Save();
        return true;
    }

    /// <summary>
    /// 【2026-11-14 主人拍板「一次进本死亡再出来算一次」】打通一层**不再扣次数**，恒返回 true = 一直续层。
    /// 每日机会只在 <see cref="TryConsumeEnter"/> 进本时扣 1 次；死亡 / 主动撤离出本即算用完这一次。
    /// 方法保留不删（SettleEndlessStageClear 的 canContinue 仍走这里，便于回退旧口径）。
    /// </summary>
    public static bool ConsumeStageClear()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[EndlessRift] 打通一层时存档为空，本局收尾");
            return false;
        }
        return true;   // 次数已在进本扣，通关不扣、恒续层
    }

    /// <summary>
    /// 本次进本的起始层 = 保存点 + 1（主人拍板：不重打保存层）。
    /// 进度真源是 <see cref="SaveData.endlessRiftClearedStage"/>（**本轮**已通关最高层）；
    /// 进本入口的「从头开始」直接把本轮进度归零（<see cref="TryResetProgress"/>），所以这里不用再看额外标记。
    /// <para>【2026-11-02 一键直达】<see cref="SetStartStageOverride"/> 有值时优先用它
    /// （玩家在进本确认里选了「直达最高出生点」）。覆盖值由进本确认写入，
    /// 玩家改选「继续保存点」时当场清掉（见 AdventureUI.AskEndlessStartChoice 的 onOk）。</para>
    /// </summary>
    public static int StartStage()
    {
        if (_startStageOverride > 0) return _startStageOverride;
        var data = SaveSystem.Instance?.Data;
        return CheckpointOf(data?.endlessRiftClearedStage ?? 0) + 1;
    }

    // ============================================================
    // 【2026-11-02 主人拍板】「一键到历史最高出生点，中间的抽奖全部自动抽」
    //
    // 痛点：本轮只推到 12 层、生涯最高 47 层时，每次进本都要从 11 层逐层爬回 47 层，几十层重复劳动。
    // 解法：进本确认里多给一个「直达第 N 层」选项 ——
    //   ① 起始层覆盖成「生涯最高出生点 + 1」（不重打保存层）；
    //   ② 被跳过的层本该给的免费抽累加成一次性补偿（CatchUpDraws → GrantCatchUpDraws），
    //      进本第一层自动连抽掉（见 BattleManager.CoStageEntryDraft 的自动抽段）。
    // 两者都必须是**一次性**的：覆盖值只在这一次进本生效，补偿抽只在本次进本第一层注入。
    // ============================================================

    /// <summary>起始层覆盖（0 = 不覆盖）。只在进本确认里写，一次性。</summary>
    static int _startStageOverride;

    /// <summary>写入本次进本的起始层覆盖（一键直达最高出生点用）。</summary>
    public static void SetStartStageOverride(int stage) => _startStageOverride = Mathf.Max(0, stage);

    /// <summary>清掉起始层覆盖（进本确认开头调，幂等：没点直达时就是空转）。</summary>
    public static void ClearStartStageOverride() => _startStageOverride = 0;

    /// <summary>生涯最高层对应的出生点（向下取整到保存点间隔）。0 = 还没打过。</summary>
    public static int BestCheckpoint(SaveData data) => CheckpointOf(BestStage(data));

    /// <summary>待注入的跳层补偿抽数（进本第一层读一次后清零）。</summary>
    static int _catchUpDraws;

    /// <summary>
    /// 被跳过的层本该给的免费抽累加（口径与「本次进入内递减」同源，不另立一套公式）。
    /// 封顶 <see cref="GameConfig.ENDLESS_CATCHUP_DRAW_CAP"/>。
    /// </summary>
    /// <param name="fromStage">本次原本会从这一层开始打（保存点 + 1）。</param>
    /// <param name="toStage">要直达的那一层（不含）。</param>
    public static int CatchUpDraws(int fromStage, int toStage)
    {
        int from = Mathf.Max(1, fromStage);
        int to = Mathf.Max(from, toStage);
        int cap = GameConfig.ENDLESS_CATCHUP_DRAW_CAP;
        int total = 0;
        // 到封顶就提前收手：深层跳层时 to - from 可能上百，没必要白算完
        // 【2026-11-15】每层固定 3 抽后，直达跳过的层按「本该每层 3 抽」补回；
        // 从 from+1 起算（第一层额度由模式本身发，不算「被跳过的层」），总额封顶 ENDLESS_CATCHUP_DRAW_CAP。
        for (int s = from + 1; s < to && total < cap; s++)
            total += SlotMachineDefs.EndlessFreeDrawsForRun(s - from, from);
        return Mathf.Min(total, cap);
    }

    /// <summary>登记跳层补偿抽数（进本确认里写）。</summary>
    public static void GrantCatchUpDraws(int count) => _catchUpDraws = Mathf.Max(0, count);

    /// <summary>取走并清零跳层补偿抽数（唯一出口 = 无限裂隙本次进本的第一层抽卡）。</summary>
    public static int TakeCatchUpDraws()
    {
        int v = _catchUpDraws;
        _catchUpDraws = 0;
        return v;
    }

    // ============================================================
    // 【2026-11-02 晚主人拍板「都可以」】裂隙页情绪反馈的两个一次性标记（静态、不落盘）：
    // 都是「发生 → 下次裂隙页刷新时消费」的会话内信号，跨重启丢失无害（情绪反馈不是数据）。
    // ============================================================

    /// <summary>
    /// 本会话打破了生涯纪录、还没在裂隙页亮过「★ 新纪录」。
    /// 置位 = 结算链 <c>SettleEndlessStageClear</c> 的 firstEver 分支；清账 = <see cref="TryConsumeEnter"/>
    /// 成功（进本即视为玩家已看到）。重置进度不清它（bestStage 只增不减，重打旧层 firstEver=false）。
    /// </summary>
    public static bool NewRecordPendingShow;

    /// <summary>
    /// 裂隙死亡已回城：下次裂隙页刷新时箭头脉冲两下，把视线引到「你从这里继续」。
    /// 置位 = <c>BattleManager.FinalizeHeroDeath</c>（仅死亡，主动撤离不置）；消费 = RefreshRiftPage 读后即清。
    /// </summary>
    public static bool PulseMarkerOnDeathReturn;

    /// <summary>
    /// 记录点 = 已通关层向下取整到**存档点间隔**（10）的倍数，只进不退。
    /// 【2026-11-02 主人拍板「每 10 层一个保存点」】由 5 改 10（真源 <see cref="GameConfig.ENDLESS_SAVE_INTERVAL"/>）。
    /// </summary>
    public static int CheckpointOf(int clearedStage)
        => Mathf.Max(0, clearedStage) / GameConfig.ENDLESS_SAVE_INTERVAL * GameConfig.ENDLESS_SAVE_INTERVAL;

    /// <summary>标记该层通关并落盘；返回是否真的推进了**本轮**进度（重置后重新爬会再次返回 true）</summary>
    public static bool MarkCleared(int riftStage)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (riftStage <= data.endlessRiftClearedStage) return false;
        data.endlessRiftClearedStage = riftStage;
        SaveSystem.Instance?.Save();
        return true;
    }

    /// <summary>生涯最高层（重置进度不清它；排行榜/日志展示用这个）</summary>
    public static int BestStage(SaveData data) => Mathf.Max(0, data?.endlessRiftBestStage ?? 0);

    /// <summary>
    /// 刷新生涯最高层；返回 true = 这次是**历史首次**打通这层（→ 发全额首通奖励）。
    /// <para>【2026-11-02 主人拍板】重置后重打旧层时本方法返回 false → 只发 30% 金币、不发天赋石。
    /// 这条判定不能用 <see cref="MarkCleared"/> 的返回值代替：那个看的是"本轮进度"，重置后会重新变 true。</para>
    /// </summary>
    public static bool NoteBestStage(int riftStage)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (riftStage <= data.endlessRiftBestStage) return false;
        data.endlessRiftBestStage = riftStage;
        SaveSystem.Instance?.Save();
        return true;
    }

    // ============================================================
    // 【2026-11-02 主人拍板】每周可主动重置进度 1 次
    //
    // 主人的三个要求：「还可以加一个重置按钮 让玩家可以从头来」「奖励是不是可以多少给点」
    //   「每个星期可重置一次是不是好点」→ 结论：每周 1 次、重打旧层发 30% 金币（天赋石不发）。
    // 重置语义：**当前这一轮**归零（clearedStage=0 + 清快照 + 清「从第 1 层」标记），
    //   生涯最高 bestStage 不动 —— 排行榜和冒险日志不会因为重置而掉档。
    // ============================================================

    /// <summary>本周还能不能重置（每周 1 次，周一 0 点刷新）。</summary>
    public static bool CanResetThisWeek(SaveData data)
    {
        if (data == null) return false;
        return data.endlessRiftResetWeekKey != DayKeyUtil.WeekKey();
    }

    /// <summary>距离下次可重置还有几天（0 = 现在就能重置）。UI 文案用。</summary>
    public static int DaysUntilReset(SaveData data)
    {
        if (CanResetThisWeek(data)) return 0;
        var now = DateTime.Now;
        int dowFromMonday = ((int)now.DayOfWeek + 6) % 7;   // 周一=0 … 周日=6
        return 7 - dowFromMonday;
    }

    /// <summary>
    /// 执行重置：本轮进度归零 + 清记录点快照 + 清「从第 1 层」标记，写本周键。
    /// 生涯最高 <see cref="SaveData.endlessRiftBestStage"/> 与每日次数**不动**。
    /// 返回 false = 本周已重置过（<paramref name="silent"/> = false 时已弹提示）。
    /// </summary>
    /// <param name="silent">
    /// true = 不弹「本周已重置过」提示（调用方自己给更贴合上下文的文案，
    /// 见 AdventureUI.AskEndlessStartChoice 的「从头开始」分支）。
    /// </param>
    public static bool TryResetProgress(bool silent = false)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (!CanResetThisWeek(data))
        {
            if (!silent) GlobalToastUI.Show($"本周已重置过，{DaysUntilReset(data)} 天后再来", true);
            return false;
        }
        data.endlessRiftClearedStage = 0;
        data.endlessRiftResetWeekKey = DayKeyUtil.WeekKey();
        EndlessRiftCheckpoint.Clear();              // 旧构筑不该带进新一轮
        SaveSystem.Instance?.Save();
        Debug.Log($"[EndlessRiftRules] 进度已重置：本轮归零、从第 1 层起；生涯最高 {data.endlessRiftBestStage} 层保留");
        return true;
    }

    // ── 虚拟排行榜（2026-10-24 主人拍板「简单点」，无真实服务器，纯本机公式）──
    // 领先百分比 = 100 × (1 − e^(−有效层 / 8))；有效层 = 已首通最高层 − 2 × 闲置天数（下限 1）。
    // 参考曲线（刚打完，闲置 0 天）：
    //   1 层≈12%、5 层≈47%、10 层≈63%、15 层≈77%、20 层≈86%、30 层≈92%（越高越难涨，自然封手）
    // 闲置衰减（−2 层/天）：15 层打完隔 4 天 ≈58%、隔 7 天 ≈12% —— 「隔了几天排名就靠后了」。
    // 要调手感只动下面两个常量；参数 meanings 见常量注释。
    /// <summary>每闲置一天，有效层数扣多少（主人口径「隔了几天排名就靠后了」的衰减速度）</summary>
    const int RankIdleFloorLossPerDay = 2;
    /// <summary>曲线尺度：有效层 = 8 时领先约 63%；越大 → 同层数百分比越低、涨得越慢</summary>
    const float RankCurveScale = 8f;

    /// <summary>距上次真实进入无限裂隙过了几个自然日（UTC；从没玩过=0 不衰减）</summary>
    public static int IdleDaysOf(SaveData data)
    {
        string key = data?.endlessRiftLastPlayDayKey;
        if (string.IsNullOrEmpty(key)) return 0;
        if (!DateTime.TryParseExact(key, "yyyyMMdd", null,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                out DateTime last))
            return 0;   // 日键解析失败按没衰减算（不惩罚玩家）
        return Mathf.Max(0, (DateTime.UtcNow.Date - last).Days);
    }

    /// <summary>
    /// 虚拟排行榜：当前进度层数领先的玩家百分比（1~99 整数）。
    /// 只显示「领先了多少」不给具体名次（主人拍板）；从没玩过的玩家由 UI 侧另行给引导文案。
    /// </summary>
    public static int RankPercentOf(SaveData data)
    {
        // 【2026-11-02】用生涯最高（bestStage），不是本轮进度 —— 否则重置进度会把排名打回新手档
        int best = BestStage(data);
        int eff = Mathf.Max(1, best - RankIdleFloorLossPerDay * IdleDaysOf(data));
        int pct = Mathf.RoundToInt((1f - Mathf.Exp(-eff / RankCurveScale)) * 100f);
        return Mathf.Clamp(pct, 1, 99);
    }
}
