using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 登录奖励系统（2026-09-18 第二版：改走佣兵线）。
///
/// 三条线并行：
///   · 新手 8 日：按**累计**登录自然日解锁，断签不重置（惩罚断签只会劝退休闲玩家）
///   · 每日循环：每天领 1 个，7 天一轮，无限循环
///   · 连击加成：按**连续**登录天数解锁，断签清零（唯一制造回归压力的机制，
///               但已领过的档位不回退——清零的是天数不是领奖记录）
///   · X2 双倍日：DailyLoginDefs.StarterDoubleDays（2026-09-22 参考全屏版新增，实发翻倍）
///
/// 只管发奖与状态，不管 UI。UI 调 <see cref="HasClaimable"/> 决定要不要弹。
/// </summary>
public static class DailyLoginSystem
{
    const string KEY_DAYS = "days";
    const string KEY_CYCLE = "cycle";
    const string KEY_STREAK = "streak";
    const string StarterKeyPrefix = "s";
    const string StreakKeyPrefix = "k";
    const string KEY_ACCUM = "acc";
    // 【2026-10-29 修·主人报「日常任务领了每日登录后还在提示」】领取日期标记（int yyyyMMdd）：
    // 只记「每天登录领的签到格」（TryClaimStarter）——主人口径「每日登录只有每天登录领的」：
    // 循环/连击条 2026-09-23 起已从弹窗删除（死路径），累计大奖是满 8 天一次性奖（不是「今日登录奖励」），都不算。
    // 复用 loginFlags（Dictionary<string,int> 双写 loginFlagEntries），不加存档字段。
    const string KEY_CLAIM_DAY = "claim_day";

    static SaveData Data => SaveSystem.Instance?.Data;

    static int Flag(string key)
    {
        var d = Data;
        if (d == null || d.loginFlags == null) return 0;
        d.loginFlags.TryGetValue(key, out int v);
        return v;
    }

    static void SetFlag(string key, int v)
    {
        var d = Data;
        if (d == null) return;
        d.loginFlags ??= new Dictionary<string, int>();
        d.loginFlags[key] = v;
    }

    /// <summary>累计登录自然日数（1 起）。</summary>
    public static int LoginDays => Mathf.Max(0, Flag(KEY_DAYS));

    /// <summary>
    /// 每日登录功能是否已开启。
    /// 【2026-12-13 主人拍板】第 4 关开启（= 通关第 3 关）：第 5 关起是数值墙，D1 塔克是新手唯一硬前排，
    /// 没领大概率打不过，所以登录入口必须卡在第 4 关前放出来。
    /// 判定唯一出口 = <see cref="FeatureUnlock.DailyLoginOpen"/>；老档已领过（或有累计天数）永不回收——
    /// 防止升级后老玩家入口突然消失。
    /// </summary>
    public static bool IsUnlocked
    {
        get
        {
            var d = Data;
            if (d == null) return false;
            if (IsStarterClaimed(1) || LoginDays > 1) return true;   // 已开启过 / 老档：只增不减
            return FeatureUnlock.DailyLoginOpen(d);
        }
    }

    /// <summary>每日循环已领到第几个（0 起，0 = 下一个领第 1 个）。</summary>
    public static int CycleIndex => Mathf.Clamp(Flag(KEY_CYCLE), 0, DailyLoginDefs.CycleLength - 1);

    public static bool IsStarterClaimed(int day) => Flag(StarterKeyPrefix + day) > 0;

    /// <summary>
    /// 新手 8 日的限定佣兵（塔克）是否已经拿到过。
    /// 2026-09-23：轮回后每轮的佣兵日都还是「塔克」，但只可能解锁一次——
    /// UI 用它把底部那条压暗并显示「已领」（主人要求：领完佣兵后就一直暗着）。
    /// </summary>
    public static bool IsStarterMercOwned()
    {
        var d = Data;
        var id = DailyLoginDefs.STARTER_MERC_ID;
        return d != null && !string.IsNullOrEmpty(id) && d.IsMercUnlocked(id);
    }
    public static bool CycleClaimedToday => Data != null && Data.loginCycleDay == DayKeyUtil.TodayKey();

    /// <summary>
    /// 今天领过「每天登录领的签到格」吗（2026-10-29 新增；同日二次收窄 + 补自愈）。
    /// 【为什么不用 CycleClaimedToday 判任务完成】2026-09-23 拍板后登录弹窗预制体没有 CycleBar/ClaimBtn
    /// （领取入口就是 8 日格，见 DailyLoginUI.Show.cs），TryClaimCycle 实际永远不触发，
    /// loginCycleDay 永远空 → 旧判定恒 false → 任务栏 daily_login 领了奖励也一直提示「每日登录」。
    /// 【只认签到格】循环/连击条已删（prefab 无节点），累计大奖（底部 InfoBar）是一次性满星奖
    /// 不属于「今日登录奖励」——按主人口径「每日登录只有每天登录领的」，只由 TryClaimStarter 记 claim_day。
    /// 【自愈】claim_day 从 2026-10-29 这个口径上线才开始记：上线当天/老档「今天已经领过格子」的存档
    /// 没有这条记录，格子又已「已领」点不动，会卡到第二天才恢复（主人实测踩到）。补一条兜底判定：
    /// 「今天进过游戏（loginLastDay=今天）且已无可领格子」⟹ 当天格子必是今天领的——
    /// OnEnterGame 每个自然日才 +1 天，今天的格子昨天还锁着（LoginDays &lt; day 领不了），只有今天领得到。
    /// </summary>
    public static bool ClaimedToday
    {
        get
        {
            int today = int.Parse(DayKeyUtil.TodayKey());
            if (Flag(KEY_CLAIM_DAY) == today) return true;

            // 自愈分支：只对「claim_day 没记上、但今天确实领过」的老存档生效（纯读，不写存档）
            var d = Data;
            if (d == null || d.loginLastDay != DayKeyUtil.TodayKey()) return false;
            if (LoginDays < 1) return false;
            return !HasUnclaimedStarterCell();
        }
    }

    /// <summary>当前轮回里还有没有「今天领得到」的未领格子（day ≤ 累计天数；HasClaimable / ClaimedToday 共用）。</summary>
    static bool HasUnclaimedStarterCell()    {
        // 2026-09-23 轮回：按当前轮次里的累计天数判定（第 9 天起是 9~16，第 17 天起是 17~24…）
        int len = DailyLoginDefs.Starter.Length;
        int round = len > 0 ? (Mathf.Max(1, LoginDays) - 1) / len : 0;
        for (int i = 0; i < len; i++)
        {
            int day = round * len + i + 1;
            if (LoginDays >= day && !IsStarterClaimed(day)) return true;
        }
        return false;
    }

    /// <summary>签到格领取成功后记当天日期（见 ClaimedToday；调用方随后自行 Save）。</summary>
    static void MarkClaimedToday() => SetFlag(KEY_CLAIM_DAY, int.Parse(DayKeyUtil.TodayKey()));

    /// <summary>
    /// 连续登录天数（断签清零）。这是唯一制造"今天必须来"压力的机制——
    /// 新手 7 日与每日循环都刻意不惩罚断签，压力全压在这里。
    /// </summary>
    public static int StreakDays => Mathf.Max(0, Flag(KEY_STREAK));

    public static bool IsStreakClaimed(int days) => Flag(StreakKeyPrefix + days) > 0;

    /// <summary>累计登录限定佣兵是否已领取（flag acc=1）。</summary>
    public static bool IsAccumClaimed() => Flag(KEY_ACCUM) > 0;

    /// <summary>是否已累计登录达到领取限定佣兵的天数（默认 8 天，由 DailyLoginDefs.AccumTargetDays 决定）。</summary>
    public static bool IsAccumReached() => LoginDays >= DailyLoginDefs.AccumTargetDays;

    /// <summary>
    /// 从界面底部信息条领取“累计登录限定佣兵”。
    /// 佣兵类在 GrantOne 内部已处理“已解锁就不重复写”，重复点安全；达到天数但没点之前 HasClaimable 会亮起。
    /// </summary>
    public static bool TryClaimAccum(out string msg)
    {
        msg = "";
        var d = Data;
        if (d == null) { msg = "存档未就绪"; return false; }
        if (IsAccumClaimed()) { msg = "已领取"; return false; }
        if (LoginDays < DailyLoginDefs.AccumTargetDays)
        {
            int remain = DailyLoginDefs.AccumTargetDays - LoginDays;
            msg = $"累计登录 {LoginDays} 天，还需 {remain} 天";
            return false;
        }
        var r = DailyLoginDefs.AccumReward;
        Grant(r);
        SetFlag(KEY_ACCUM, 1);
        SaveSystem.Instance.Save();
        msg = GrantedMercHireId != null ? CongratsMsg(GrantedMercHireId)
            : "已领取：" + r.DisplayName.Replace("\n", "、");
        Analytics.DailyLoginClaim("accum", LoginDays);   // 留存钩子观测：每日登录领取
        return true;
    }

    /// <summary>
    /// 每次进游戏（城镇就绪后）调用一次：累加登录天数。
    /// 同一天重复调用不会重复累加。
    /// </summary>
    public static void OnEnterGame()
    {
        var d = Data;
        if (d == null) return;

        string today = DayKeyUtil.TodayKey();
        if (d.loginLastDay == today)
        {
            // 【2026-10-27 修·主人报「每日登录不能领取」】自愈死锁：
            // 实测存档出现「loginLastDay=今天 但 loginFlagEntries 全空」的脏状态
            //（清档+引导重测后出现，成因未定案）——OnEnterGame 在这里永远早退，
            // LoginDays 恒 0 → 8 日格连第 1 天都不可领，玩家永远领不了。
            // 天数标记比 loginLastDay 更真：标记空了就补回当天基数并留痕，绝不吞已有累计。
            if (LoginDays < 1)
            {
                SetFlag(KEY_DAYS, 1);
                if (StreakDays < 1) SetFlag(KEY_STREAK, 1);
                SaveSystem.Instance.Save();
                Debug.LogWarning("[DailyLogin] 检测到登录天数标记丢失（loginLastDay=今天但 loginFlags 为空），已自愈为第 1 天");
            }
            return;
        }

        // 连击：昨天登录过就 +1，否则重新计数。**只清"连续天数"，不动已领记录**。
        SetFlag(KEY_STREAK, IsYesterday(d.loginLastDay) ? StreakDays + 1 : 1);

        d.loginLastDay = today;
        SetFlag(KEY_DAYS, LoginDays + 1);
        SaveSystem.Instance.Save();
    }

    /// <summary>传入的 yyyyMMdd 是不是昨天（本地时间口径，与 DayKeyUtil.TodayKey 一致）。</summary>
    static bool IsYesterday(string yyyyMMdd)
    {
        if (string.IsNullOrEmpty(yyyyMMdd)) return false;
        System.DateTime prev;
        if (!System.DateTime.TryParseExact(yyyyMMdd, "yyyyMMdd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out prev))
            return false;
        return (System.DateTime.Now.Date - prev.Date).TotalDays == 1.0;
    }

    /// <summary>还有没领的东西吗（只算界面实际能领的：新手 8 日格。2026-10-29 起累计大奖入口已撤，不再计入）。</summary>
    public static bool HasClaimable()
    {
        if (Data == null) return false;
        // 【2026-12-13 主人拍板】功能未开启（未到第 4 关）不算可领——入口红点不许亮。
        if (!IsUnlocked) return false;
        if (HasUnclaimedStarterCell()) return true;
        // 【2026-10-20 修·主人报「领完红点不灭」】
        // 2026-09-23 主人拍板：每日循环条 / 连击加成条已从弹窗 UI 移除（连击改双倍日），
        // 完整预制体 DailyLoginFull 没有 CycleBar/StreakBar 节点，循环奖与连击档实际无从领取；
        // 这两项不能再计入「有可领」，否则主界面每日登录红点永远不灭（HasClaimable 恒真）。
        // 【2026-10-29 主人拍板 B】底部累计大奖条也改纯进度展示（领取入口撤了，见 DailyLoginUI.Build.BindBars），
        // 同样不再计入——满了也没东西可领，再算进去红点又会永不灭。
        return false;
    }

    /// <summary>
    /// 第 day 天（累计天数）的**实际奖励**：D1 恒为塔克本体（引导那位只是剧情临时入队、不算已拥有，
    /// 每日登录 D1 才是正式获取途径，不折算碎片）。
    /// UI 显示与 TryClaimStarter 发放都走这一个入口，保证「看到的 = 拿到的」。
    /// </summary>
    public static DailyLoginDefs.Reward EffectiveStarterReward(int day)
        => DailyLoginDefs.EffectiveStarterReward(day, IsStarterMercOwned());

    public static bool TryClaimStarter(int day, out string msg)
    {
        msg = "";
        var d = Data;
        if (d == null) { msg = "存档未就绪"; return false; }
        if (day < 1) { msg = "没有这一天的奖励"; return false; }
        if (LoginDays < day) { msg = $"第 {LoginDays} 天，还没到第 {day} 天"; return false; }
        if (IsStarterClaimed(day)) { msg = "已领取"; return false; }

        // 2026-09-23 轮回：day 是**累计天数**（可以 >8），奖励按 8 天一轮回取；
        // 佣兵已解锁的佣兵日自动换碎片（EffectiveStarterReward），不会再发空气。
        var r = EffectiveStarterReward(day);
        // 【2026-10-20】记下基础奖励（Doubled 前）：UI「获得奖励」弹窗要用它——
        // 若等 Grant 解锁塔克后再取 EffectiveStarterReward，会二次折算成碎片，与实发本体不符。
        LastStarterBaseReward = r;
        // 2026-09-22：X2 双倍日——角标之外**实发也翻倍**（佣兵类不翻，见 Doubled）
        bool dbl = DailyLoginDefs.IsStarterDouble(day);
        if (dbl) r = DailyLoginDefs.Doubled(r);
        Grant(r);
        SetFlag(StarterKeyPrefix + day, 1);
        MarkClaimedToday();
        SaveSystem.Instance.Save();
        // 2026-10-20 主人拍板：实发佣兵本体时统一报喜（与三选一抽中报喜同款）；佣兵类不参与 X2 翻倍
        msg = GrantedMercHireId != null
            ? CongratsMsg(GrantedMercHireId)
            : "已领取：" + r.DisplayName.Replace("\n", "、") + (dbl ? "（X2 双倍日，数量已翻倍）" : "");
        Analytics.DailyLoginClaim("starter", day);   // 留存钩子观测：每日登录领取
        return true;
    }

    public static bool TryClaimCycle(out string msg)
    {
        msg = "";
        var d = Data;
        if (d == null) { msg = "存档未就绪"; return false; }
        if (CycleClaimedToday) { msg = "今天已领取"; return false; }

        int idx = CycleIndex;
        var r = DailyLoginDefs.Cycle[idx];
        Grant(r);

        d.loginCycleDay = DayKeyUtil.TodayKey();
        SetFlag(KEY_CYCLE, (idx + 1) % DailyLoginDefs.CycleLength);
        SaveSystem.Instance.Save();
        msg = GrantedMercHireId != null ? CongratsMsg(GrantedMercHireId)
            : "已领取：" + r.DisplayName.Replace("\n", "、");
        Analytics.DailyLoginClaim("cycle", idx + 1);   // 留存钩子观测：每日登录领取
        return true;
    }

    public static bool TryClaimStreak(int days, out string msg)
    {
        msg = "";
        var d = Data;
        if (d == null) { msg = "存档未就绪"; return false; }

        var def = DailyLoginDefs.StreakFor(days);
        if (def == null) { msg = "没有这一档连击奖励"; return false; }
        if (StreakDays < days) { msg = $"连续登录 {StreakDays} 天，还没到 {days} 天"; return false; }
        if (IsStreakClaimed(days)) { msg = "已领取"; return false; }

        var r = def.Value.reward;
        Grant(r);
        SetFlag(StreakKeyPrefix + days, 1);
        SaveSystem.Instance.Save();
        msg = GrantedMercHireId != null ? CongratsMsg(GrantedMercHireId)
            : "已领取：" + r.DisplayName.Replace("\n", "、");
        Analytics.DailyLoginClaim("streak", days);   // 留存钩子观测：每日登录领取
        return true;
    }

    static void Grant(DailyLoginDefs.Reward r)
    {
        GrantedMercHireId = GrantOne(r.grant, r.type, r.amount, r.hireId);
        if (r.HasSecond)
        {
            string second = GrantOne(r.grant2, r.type2, r.amount2, r.hireId2);
            if (string.IsNullOrEmpty(GrantedMercHireId)) GrantedMercHireId = second;
        }
    }

    /// <summary>Grant() 每次实发佣兵 hireId 的暂存（非佣兵奖 = null），供 LastGrantedMercHireId 对外读。</summary>
    static string GrantedMercHireId;

    /// <summary>本次 Grant 实发**佣兵本体**（真解锁）时的 hireId；碎片 / 已拥有空发 / 非佣兵奖 = null。
    /// UI 读取它决定要不要播「获得佣兵」演出（MercGainCinematicUI）。</summary>
    public static string LastGrantedMercHireId => GrantedMercHireId;

    /// <summary>
    /// 该佣兵是否正等玩家**手动上阵**（2026-12-13 主人拍板：D1 塔克领取后不自动进队列）。
    /// 领取回调据此决定要不要在弹窗都关掉后自动进佣兵队列引导「上阵」。
    /// </summary>
    public static bool IsPendingEnlist(string hireId)
        => !string.IsNullOrEmpty(hireId) && Data != null && Data.pendingEnlistHireId == hireId;

    /// <summary>
    /// 最近一次 TryClaimStarter 的**基础奖励**（Doubled 前）。UI 弹「获得奖励」弹窗用这个，
    /// 不许再调 EffectiveStarterReward——领取动作本身可能解锁佣兵（D1 塔克），重取会二次折算失真。
    /// grant == None 表示本次进程还没领取过。
    /// </summary>
    public static DailyLoginDefs.Reward LastStarterBaseReward;

    /// <summary>
    /// 佣兵本体报喜文案（2026-10-20 主人拍板：登录领取佣兵要报喜，与三选一抽中报喜统一）。
    /// 结构与 RunDraftDirector 同款：稀有度名 + 真名（只写真名不带花名）+ 名字按稀有度上色（RarityPalette 真源）。
    /// </summary>
    static string CongratsMsg(string hireId)
    {
        bool hasRoster = MercRosterDefs.TryGetByHireId(hireId, out var rd);
        string fullName = hasRoster && !string.IsNullOrEmpty(rd.Name) ? rd.Name : hireId;
        string coloredName = "<color=#" + ColorUtility.ToHtmlStringRGB(
            RarityPalette.Get(hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common))
            + ">" + fullName + "</color>";
        string rarityName = hasRoster
            ? SkillRarityUtil.DisplayName(SkillRarityUtil.FromMerc(rd.Rarity))
            : "";
        return string.IsNullOrEmpty(rarityName)
            ? $"恭喜获得佣兵·{coloredName}，实力大增！"
            : $"恭喜获得{rarityName}佣兵·{coloredName}，实力大增！";
    }

    /// <summary>返回本次真解锁的佣兵 hireId（无则 null）。</summary>
    static string GrantOne(DailyLoginDefs.Grant grant, ResourceWallet.ResourceType type, int amount, string hireId)
    {
        switch (grant)
        {
            case DailyLoginDefs.Grant.Resource:
                ResourceWallet.Add(type, amount, save: false, notify: false);
                break;

            case DailyLoginDefs.Grant.Merc:
            {
                var d = Data;
                if (d == null || string.IsNullOrEmpty(hireId)) break;
                if (d.IsMercUnlocked(hireId)) break; // 已解锁就不重复写，避免刷日志
                d.UnlockMerc(hireId);
                // 【2026-12-13 主人拍板】D1 塔克首次领取**不自动上阵**：
                // 只落「待上阵」标记（SaveData.pendingEnlistHireId），由玩家在佣兵队列里亲手点「上阵」；
                // EnsurePoolFilled 会跳过待上阵 id，所以不会从别的入口被偷偷补进队列。
                // 其余佣兵（邮件 / 抽卡 / 剧情）照旧自动补池，口径不变。
                if (hireId == DailyLoginDefs.STARTER_MERC_ID)
                {
                    d.pendingEnlistHireId = hireId;
                    // 【2026-12-29 主人拍板】这次领取要完整体验「一步一步上阵引导」：
                    // 四个一次性气泡标记归零，保证 ①主界面指酒馆 → ③酒馆页指佣兵队列入口 → ②队列指卡 → ④详情指上阵
                    // 这一轮全部重新出现（旧档/上一次 bug 已消耗的标记不能把步骤截断）。
                    d.mercSwapHintTavernShown = false;
                    d.mercSwapHintQueueShown = false;
                    d.mercSwapHintCardShown = false;
                    d.mercSwapHintReplaceShown = false;
                    Debug.Log($"[DailyLogin] 解锁佣兵 {hireId}（待玩家手动上阵，不自动进队列；上阵引导标记已归零）");
                }
                else
                {
                    // 照 MailSystem 先例：解锁佣兵后自动补全抽奖池（主人拍板「池子最少要补全」）
                    d.EnsurePoolFilled();
                    Debug.Log($"[DailyLogin] 解锁佣兵 {hireId}");
                }
                return hireId;
            }

            case DailyLoginDefs.Grant.MercFragment:
                // 【2026-10-22 施工单 T5/T6】碎片改走统一发碎片入口（背包优先→邮件），不再进 mercGrowItems
                MercGrowInventory.GrantFragments(hireId, amount, "daily-login");
                break;

            case DailyLoginDefs.Grant.Badge:
            {
                // 【2026-10-23 主人拍板 D3】升星职业徽记：由 hireId 反查职业+档位（塔克=剑盾·稀有→中级徽记），
                // 走 MercGrowInventory.Add（badge: 口径，进 mercGrowItems，与关卡掉落同仓同读）。
                if (string.IsNullOrEmpty(hireId)) break;
                if (!MercRosterDefs.TryGetByHireId(hireId, out var bdef))
                {
                    Debug.LogError($"[DailyLogin] 发徽记失败：花名册查不到 {hireId}，本次徽记未发放");
                    break;
                }
                string bJob = MercGrowSprites.JobKey(bdef.JobName);
                if (string.IsNullOrEmpty(bJob))
                {
                    Debug.LogError($"[DailyLogin] 发徽记失败：{bdef.Name} 职业名「{bdef.JobName}」识别不出徽记大类，本次徽记未发放");
                    break;
                }
                string badgeId = MercGrowInventory.BadgeId(bJob, MercStarDefs.BadgeTierOf(bdef.Rarity));
                MercGrowInventory.Add(badgeId, amount);
                Debug.Log($"[DailyLogin] 发徽记 {badgeId} ×{amount}（{bdef.Name}）");
                break;
            }

            case DailyLoginDefs.Grant.LegendaryFragment:
                // 【2026-10-22 主人拍板】「通用传说碎片 legendfrag」取消 —— 没有这个道具。
                // 表里若仍配 legendfrag（不该发生，CSV 已改钻石）fail closed 报出来，不发不吞。
                Debug.LogError($"[DailyLogin] 登录奖励配了已取消的 legendfrag（amount={amount}）——请改 daily_login.csv，本格未发放任何碎片");
                break;
            case DailyLoginDefs.Grant.Item:
                // 【2026-11-18 主人拍板 D6】通用道具（遗忘药水）：hireId 承载 item_defs defId。
                // 唯一发放出口 ItemGrantSystem.GrantItem（进随身仓库 townBagItems），不另造背包写入口。
                if (string.IsNullOrEmpty(hireId))
                {
                    Debug.LogError("[DailyLogin] 道具类奖励缺 defId（item_defs id），本格未发放");
                    break;
                }
                ItemGrantSystem.GrantItem(hireId, amount);
                break;

            case DailyLoginDefs.Grant.Equip:
                // 【2026-11-29 主人拍板 D8】登录发装备：hireId 承载 login_equip.csv 的配置 id。
                // 按 id 查表 → 造完整实例（属性写死在表）→ 走 ItemGrantSystem 唯一出口整条入池（A 方案，随存档固化）。
                if (string.IsNullOrEmpty(hireId) || !LoginEquipTable.TryGetById(hireId, out var equipRow))
                {
                    Debug.LogError("[DailyLogin] 装备类奖励缺配置或配置不存在（login_equip id=" + hireId + "），本格未发放");
                    break;
                }
                int lv = Hero.Instance != null ? Hero.Instance.level : 1;
                var equipInst = LoginEquipTable.BuildInstance(equipRow, lv);
                if (!ItemGrantSystem.GrantEquipInstance(equipInst))
                    Debug.LogError("[DailyLogin] 装备入池失败（login_equip id=" + hireId + "）");
                break;

            case DailyLoginDefs.Grant.Skill:
                // 【2026-12-13 主人拍板】登录解锁技能：hireId 承载技能 id。
                // 唯一落账出口 = PlayerSkillDefs.Unlock（写 SaveData.unlockedSkills）；已解锁不重复写。
                if (string.IsNullOrEmpty(hireId) || PlayerSkillDefs.GetById(hireId) == null)
                {
                    Debug.LogError("[DailyLogin] 技能类奖励缺技能 id 或技能不存在（id=" + hireId + "），本格未发放");
                    break;
                }
                if (PlayerSkillDefs.IsUnlocked(PlayerSkillDefs.GetById(hireId), Data))
                {
                    Debug.Log($"[DailyLogin] 技能 {hireId} 已解锁，本格不重复发放");
                    break;
                }
                if (PlayerSkillDefs.Unlock(hireId, Data))
                    Debug.Log($"[DailyLogin] 解锁技能 {hireId}");
                break;
        }
        return null;
    }

    /// <summary>挑一个还没解锁的技能发碎片；全解锁了就随便挑一个（碎片仍有价值——攒着换下一轮）。
    /// ⚠ 2026-09-18：登录奖励改走佣兵线，不再发技能残卷，此方法暂无调用点。
    /// 保留备用——将来若加"技能类"登录奖励可直接复用，删了要重写一遍筛选逻辑。</summary>
    static string PickRandomSkill(SkillRarity? rarity)
    {
        var data = Data;
        var all = PlayerSkillDefs.All;
        if (data == null || all == null) return null;

        bool melee = PlayerJobDefs.IsSelectedMelee();
        var pool = new List<string>();
        var fallback = new List<string>();
        for (int i = 0; i < all.Length; i++)
        {
            var def = all[i];
            if (def == null || string.IsNullOrEmpty(def.id)) continue;
            if (!SkillDraftMeta.InDraftPool(def.id)) continue;
            if (def.meleeOnly && !melee) continue;
            if (rarity.HasValue && SkillDraftMeta.Rarity(def.id) != rarity.Value) continue;
            fallback.Add(def.id);
            if (!PlayerSkillDefs.IsUnlocked(def, data)) pool.Add(def.id);
        }
        var src = pool.Count > 0 ? pool : fallback;
        if (src.Count == 0) return null;
        return src[Random.Range(0, src.Count)];
    }
}
