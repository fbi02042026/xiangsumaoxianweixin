using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 竞技场规则 · 换位制（2026-10-29 主人拍板改版，替代早上 v1 的「随机抽 5 个对手」口径）：
/// · 弹窗直接展示完整排行榜（100 机器人 + 玩家 = 101 名，可滚动），不再随机抽对手；
/// · 只能挑战排名上方的 <see cref="ChallengeableCount"/> 名（行右侧有挑战按钮），离得越远积分越多、也越难；
/// · 名次按积分（2026-10-30 20:00 主人拍板）：积分落账即按分重排，胜局升 / 败局 -10 掉名（换位制退役）；
/// · 【2026-10-31 主人拍板「只有积分有变动的时候排名才会变」】每日随机换位已删，名次只随积分落账/漂移/刷新重排；
/// · 节奏阀门：连输 2~4 次（随机）必赢一把；连赢 3~5 次（随机）必输一把（防升太快）；
/// · 积分 = 吃分差：赢一场你的积分 ≈ 被打者档位的分 + 距离奖励，身边永远有同分的人；
///   机器人积分走分布曲线——底部小分密集（同分多）、越往前同分越少，垫底保底 10 分、不再有 0 分群（2026-10-31 拍板「0 分太多」）。
///
/// 榜单数据结构（真源 SaveData）：
/// · <see cref="SaveData.arenaBots"/> 列表顺序就是榜单顺序（不含玩家）；
///   列表下标 i &lt; arenaPlayerPos 的机器人排名 = i+1（在玩家上方）；
///   列表下标 i ≥ arenaPlayerPos 的机器人排名 = i+2（在玩家下方）；
///   玩家排名 = arenaPlayerPos + 1。
/// · 跨天：机器人积分漂移（数值味道）+ 机器人之间随机相邻换位（排名会动，不跨玩家位）；
/// · 跨周（自然周赛季，2026-11-03 测试用改）：按最终排名发结算邮件 → 积分清零 → 机器人重新生成。
/// · 每天 5 次免费挑战 + 每天最多 2 次广告、每次 +3 次（2026-10-31 主人拍板：10→5、+2→+3）。
///
/// 纯静态 Rules 类（照 EndlessRiftRules 口径：只操作 SaveData + Toast，不碰战斗核心）。
/// </summary>
public static partial class ArenaRules
{
    // ───────────────────────── 可调参数（改这里就够） ─────────────────────────
    /// <summary>排行榜机器人数量（加上玩家共 101 名）。2026-10-29 主人拍板 30→100：怕几天就登顶。</summary>
    public const int BotCount = 100;
    /// <summary>每天免费挑战次数。【2026-10-31 主人拍板】10 → 5（配广告位；2026-11-11 广告改 +2/次、每天 5 次）。</summary>
    public const int DailyTries = 5;
    /// <summary>每看 1 次激励视频加的挑战次数。【2026-11-11 主人拍板「看一次加2次」】3 → 2。</summary>
    public const int AdBonusTries = 2;
    /// <summary>每天最多看几次激励视频。【2026-11-11 主人拍板「每天可以看5次」】2 → 5。</summary>
    public const int AdViewCapPerDay = 5;
    /// <summary>只能挑战排名上方的 N 名（2026-10-31 主人拍板「能挑战的数量改成上面3个」：1 → 3，上方换位赛窗口）。</summary>
    public const int ChallengeableCount = 3;
    /// <summary>排名下方可挑战的 N 名（积分赛窗口）。2026-10-31 主人拍板「能挑战的数量改成上面3个」：
    /// 原「上下各 1」的下方窗口收掉（= 0），可挑战只剩上面 3 个。</summary>
    public const int ChallengeableBelowCount = 0;

    // ── 战力换算（2026-10-29 17:28 主人拍板：机器人按战力分布 + 玩家战力随输赢自适应 + 档案可视）──
    /// <summary>胜率 = 战力比驱动：0.5 + (我战力-对手战力) / (2 × Span × 对手战力)。
    /// 战力差 ±35% → 胜率 0%/100%；取代旧的固定三档胜率表（越远的对手战力越高，天然「越远越难」）。</summary>
    public const float PowerWinRateSpan = 0.35f;
    /// <summary>胜率下限（贴底也有保底阀门兜着，不至于绝望）。</summary>
    public const float WinRateFloor = 0.15f;
    /// <summary>胜率上限（留 10% 翻车空间，防止稳赢无聊）。</summary>
    public const float WinRateCeil = 0.90f;
    /// <summary>赢一把 → 我的战力估计 +5%（复利：100 把 ≈ ×131，与榜位曲线 ×133 量级匹配）。</summary>
    public const float PowerGainOnWin = 0.05f;
    /// <summary>输一把 → 我的战力估计 -4%（自适应回落，下次更容易赢）。</summary>
    public const float PowerDropOnLose = 0.04f;
    /// <summary>我的战力估计初始化领先榜位 N 名（开局比同段位机器人强一点 → 前期赢得多）。</summary>
    public const int PlayerPowerInitLead = 3;
    /// <summary>垫底（rank 101）机器人战力 ≈ 开局玩家水平（POWER_BASE+前期装备量级）。</summary>
    public const float PowerBottom = 450f;
    /// <summary>榜首机器人战力天花板。</summary>
    /// <summary>【2026-11-25 曲线校准】60000 → 24000：旧值下满配玩家（估 ≈16000）只能打到第 46 名，
    /// 前 45 名的对手战力 2 倍于玩家上限，属于「数学上不可达区域」（体检脚本：.workbuddy/backup/2026-11-25_竞技场提前/_arena_curve_check.py）。
    /// 新值 = 满配上限 ×1.5，既留挑战空间又不封死榜首；同批 DistVersion 升版，老档整榜重建（积分保留、重新插位）。</summary>
    public const float PowerTop = 24000f;
    /// <summary>战力榜位曲线凸度（与积分曲线同款 t^2.2：底部平缓、顶部陡峭）。</summary>
    public const float PowerCurveExp = 2.2f;
    /// <summary>
    /// 胜利积分 = 与对手的积分差（吃分差）+ 距离奖励。
    /// 主人口径「每次打都应该有同样积分的」：打完你的积分 ≈ 被打者那个档位的分，
    /// 身边永远有同分的人；「越远越多」由分差（曲线越陡越大）+ 距离奖励双保险。
    /// </summary>
    // 【2026-10-30 拍板作废】原「吃分差 + 距离奖励 5/10/15」积分口径随积分版商店改版退役
    //（计分口径见 WinBasePoints / LosePointsDelta 常量区；胜利得分与连胜场次无关，2026-11-11 主人拍板）。
    // public static readonly int[] ChallengeBonusPoints = { 5, 10, 15 };

    // ── 机器人积分分布（2026-10-29 主人拍板：开局一大群 0 分，越往前同分的人越少）──
    /// <summary>分数曲线归一化基准，不是天花板。</summary>
    public const int CurveScoreReference = 1500;
    /// <summary>分布曲线顶端值（rank 2 处，量化后 1400）。</summary>
    public const float CurveTopScore = 1450f;
    /// <summary>曲线凸度 &gt;1：底部平缓（同分多）、顶部陡（同分少）。</summary>
    public const float CurveExponent = 2.2f;
    /// <summary>机器人垫底保底分（2026-10-31 主人拍板「0 分太多」：曲线尾部量化到 0 的由保底接住，机器人不再有 0 分）。</summary>
    public const int BotMinScore = 10;
    /// <summary>机器人分布版本：调分布时 +1，老档自动整榜重建（玩家按当前积分重新插位，进度不丢）；
    /// 只改积分/名次规则而不动分布初值时无需升版（受控升名只依赖积分序）。
    /// v4（2026-10-29 17:28）：机器人加战力+阵容种子，老档重生成（战力按新曲线、估计值重新起步）。</summary>
    public const int DistVersion = 8;   // v8（2026-11-25）：战力曲线 PowerTop 60000→24000（原值下满配只到第 46 名，前 45 名数学上不可达），机器人战力变了必须整榜重建；玩家积分保留、按分重新插位。
    // 历史：v7 删零分区 + 垫底保底 10 分 + 删每日随机换位；v6 天花板随累计场次；v5 首进垫底到第 101 名。
    /// <summary>输了掉的积分（0 分保护：积分不足只扣到 0，垫底 0 分群不会被扣成负数）。
    /// 2026-10-29 晚主人拍板「积分可以扣的再多点」：2 → 5。</summary>
    // 【2026-10-30 拍板作废】原「输一场 -5」退役：新口径输一场也 +10（安慰奖，鼓励天天来打卡）。
    // public const int LosePoints = 5;

    // ── 积分新口径（2026-10-30 主人拍板「竞技场积分版商店」：积分 = 排名数字 + 商店消费货币）──
    /// <summary>赢一场基础积分（每场固定，与连胜场次无关——2026-11-11 主人拍板「连胜不应该有积分加成」）。</summary>
    public const int WinBasePoints = 20;
    /// <summary>胜局单场最多升名位数（等于可挑战窗口上方人数）。</summary>
    public const int RankGainMax = ChallengeableCount;
    /// <summary>前 10 名内胜局固定升 1 名的名次阈值。</summary>
    public const int TopTenRank = 10;
    /// <summary>输一场的积分变化（负=扣分；扣到 0 为止的守卫在落账处 Mathf.Max(0,…)）。
    /// 演变：-5 → +10 安慰奖（2026-10-30 拍板作废 -5）→ -10（2026-10-30 20:00 主人拍板
    /// 「失败减10、败局掉名、名次按积分」：+10 按积分排不可能掉名，扣分才掉名；低分保底兜底）。</summary>
    public const int LosePointsDelta = -10;

    // ── 情绪价值保底（2026-10-29 晚主人拍板：新手必赢 + 低积分止损必赢）──
    /// <summary>新赛季/首进竞技场：开局前 N 场必赢（「刚进来的玩家可以赢几次增强情绪价值」）。
    /// 每个赛季开始重置；老档升级到本版本时不动（只有新赛季才享）。</summary>
    public const int NewbieWinsPerSeason = 3;
    /// <summary>低积分保底线：积分 ≤ 此值时，接下来 N 场必赢（「当积分到多少的时候让玩家赢几次」）。
    /// 每场结算前检查 armed；保底打完仍 ≤ 此值会再次触发（橡皮筋，直到爬出低分区）。</summary>
    public const int LowScorePityAt = 30;
    /// <summary>低积分保底连续必赢场数。</summary>
    public const int LowScorePityWins = 3;

    // ── 保底 & 熔断（主人 2026-10-29 拍板：输了也掉分但别绝望；赢了别一路平推升太快）──
    /// <summary>连输保底场次：连输 3 场后，第 4 场起敌方战力放水（2026-11-25 主人拍板「输最多 3 场要赢一场」，
    /// 由原来的 2~4 随机固定为 3；放水期间一直生效，直到赢一把为止——所以最坏也只连输 3 场）。</summary>
    public const int PityMin = 3;
    /// <summary>连输保底上限（与 <see cref="PityMin"/> 同值：2026-11-25 起不再随机）。</summary>
    public const int PityMax = 3;
    /// <summary>连赢熔断场次：连赢 5 场后，第 6 场起敌方战力加压（2026-11-25 主人拍板「赢最多不超过 5 场」，
    /// 由原来的 3~5 随机固定为 5；加压期间一直生效，直到输一把为止）。</summary>
    public const int WinCapMin = 5;
    /// <summary>连赢熔断上限（与 <see cref="WinCapMin"/> 同值：2026-11-25 起不再随机）。</summary>
    public const int WinCapMax = 5;

    // ── 阀门战力系数（2026-10-30 晚拍板「真战斗版阀门」：不掷骰判胜负，改对手战力压制/放水）──
    /// <summary>必赢/保底放水系数：新手必赢 / 连输保底 / 低分保底时敌方战力 × 此值（校准到 ≈95% 赢，可调）。
    /// 【2026-10-31 重校准】0.6 是旧换算公式（敌人只有标称 3 折）时代校准的；DeriveUnitLevelStar 修正 +
    /// 低分段人数 1→2 后，0.6 的「放水」实测是势均力敌（Editor.log 三连败实锤），按新公式重校到 0.35：
    /// 玩家战力 1150 锚 → 2 单位各 ≈200 预算 = 2×Lv1★1（星级 1 不触发等效等级加成），真放水。</summary>
    public const float ValveEasePowerMul = 0.35f;
    /// <summary>熔断加压系数：连赢到熔断目标时敌方战力 × 此值（校准到 ≈95% 输，防升太快，可调）。</summary>
    public const float ValveHardPowerMul = 1.9f;
    /// <summary>【2026-11-25】连输保底后的放水衰减：每再输一场，放水幅度再乘这个系数
    /// （0.35 → 0.245 → 0.17 → …），让「输最多 3 场要赢一场」靠数学收敛而不是赌 95% 概率。</summary>
    public const float ValveEasePowerDecay = 0.7f;
    /// <summary>【2026-11-25】放水地板：再怎么递进也不低于此值，防止战力被乘成 0/负数。</summary>
    public const float ValveEasePowerFloor = 0.12f;
    /// <summary>赢一场的金币（2026-10-30 16:45 主人拍板恢复照发；走 ResourceWallet 入账，胜局结算面板有金币格）。
    /// 【2026-12-27 起真源 = activity_drop.csv】（mode=Arena, key=*, dropType=Gold）；改数值只改表。</summary>
    public static int WinGold => ActivityDropTable.GetFixed(ActivityDropTable.ModeArena, "*", ActivityDropTable.DropKind.Gold);
    /// <summary>对战记录条数上限（新→旧存，超出裁尾；弹窗展示用，2026-10-29 晚主人拍板新增）。</summary>
    public const int BattleRecordMax = 30;

    // ── 赛季结算奖励（2026-10-29 晚主人拍板「每月奖励给的有点少」+「第 1 名给月轮换限定传奇武器」）──
    // 【2026-10-29 深夜主人再拍板】档位按主预制体里手摆的「排行奖励」面板来——5 档：1 / 2 / 3 / 4~10 / 11~50。
    // 两处改动：① 原「第 2~3 名」合并档拆成第 2 名、第 3 名两档（第 3 名 1200 金 + 80 钻）；
    //          ② 原「第 11 名及以后」收成「第 11~50 名」，<see cref="SeasonRewardTopRank"/> 名开外不发奖。
    // 面板展示文案已烤在预制体里（档位两边必须同值，改档位要一起动）。【2026-11-11 周赛季调档】赛季改 1 周（ArenaSeasonClock），第 1 名主人定 1000 金 + 100 钻（传奇武器照发），其余按月档同比例取整：2 名 500/30、3 名 400/20、4~10 名 300/10、11~50 名 200/0；prefab 文案与测试锚已同步。
    /// <summary>第 1 名金币。</summary>
    public const int SeasonGoldRank1 = 1000;
    /// <summary>第 1 名钻石。</summary>
    public const int SeasonDiamondRank1 = 100;
    /// <summary>第 2 名金币（只有金币+钻石，不给武器）。</summary>
    public const int SeasonGoldRank2 = 500;
    /// <summary>第 2 名钻石。</summary>
    public const int SeasonDiamondRank2 = 30;
    /// <summary>第 3 名金币。</summary>
    public const int SeasonGoldRank3 = 400;
    /// <summary>第 3 名钻石。</summary>
    public const int SeasonDiamondRank3 = 20;
    /// <summary>第 4~10 名金币。</summary>
    public const int SeasonGoldRank4_10 = 300;
    /// <summary>第 4~10 名钻石。</summary>
    public const int SeasonDiamondRank4_10 = 10;
    /// <summary>第 11~50 名金币。</summary>
    public const int SeasonGoldRank11_50 = 200;
    /// <summary>第 11~50 名钻石。</summary>
    public const int SeasonDiamondRank11_50 = 0;
    /// <summary>发奖名次上限：第 11~50 名有奖，此名次开外不发（与预制体「11-50」档同值）。</summary>
    public const int SeasonRewardTopRank = 50;
    /// <summary>机器人每日积分漂移下限（有涨有跌，纯数值味道，不影响换位链；2026-11-11 主人拍板：积分一律 10 倍数，-3 → -10）。</summary>
    public const int BotDriftMin = -10;
    /// <summary>机器人每日积分漂移上限（涨多跌少；2026-11-11 主人拍板：12 → 30 保持 10 倍数，+30 让机器人涨得更明显）。</summary>
    public const int BotDriftMax = 30;
    // 【2026-10-31 主人拍板「只有积分有变动的时候排名才会变」】BotSwapsPerDay / ShuffleBots（每日随机换位）已删。

    // ── 机器人分数随游玩进度水涨船高（2026-10-30 20:10 主人拍板：开局分差别太大、游玩中分数定期刷）──
    /// <summary>游玩中机器人分数刷新间隔（秒）：Open/结算时到点就刷，同一次游玩里榜单也是活的。</summary>
    public const int BotRefreshSeconds = 180;
    /// <summary>开局榜首分数（0 场时的天花板；榜单贴近玩家，避免开局被 1500 分吓退）。</summary>
    public const int StartTopPoints = 200;
    /// <summary>每打一场（累计）榜首天花板涨的分（≈87 场到顶 1500）。</summary>
    public const int TopPerBattle = 15;
    /// <summary>每次刷新机器人分数向目标曲线收敛的比例（0~1）。</summary>
    public const float BotRefreshLerp = 0.25f;

    /// <summary>数据/次数变化事件（挑战结算、广告加次）。ArenaPopupUI 订阅刷新。</summary>
    public static event Action Changed;
    static void FireChanged() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogError("[Arena] Changed 回调异常：" + e.Message); } }

    /// <summary>
    /// 战斗结算名次动效标记（2026-10-30 主人拍板「结算回来播条动效」；唯一消费口 = ArenaPopupUI.Open，读后即清零）：
    /// &gt;0 = 胜局升名位数（玩家条放大1.5倍从旧位上移砸落）；&lt;0 = 败局掉名位数（条隐藏下移到新位后出现）；0 = 没动不播。
    /// 静态字段：同进程内有效，跨进程重启自然清零（正好不播）。
    /// </summary>
    public static int LastBattleAnim;

    static SaveData D => SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;

    // ───────────────────────── 周期结算（每日 + 赛季） ─────────────────────────

    /// <summary>每日 + 赛季 + 换位链自检（读档收口 / 弹窗打开 / 入口点击都会调，幂等）。
    /// 【2026-11-11 主人拍板】赛季键统一走 <see cref="ArenaSeasonClock.SeasonKey"/>（5 分钟测试周期 / 月周期 / 周周期都由那边集中控制）。</summary>
    public static void EnsurePeriods(SaveData data)
    {
        ArenaSeasonWeapons.EnsureRegistered();   // 冠军武器模板注册（幂等；邮件领取/出战选装都依赖查表）
        ArenaShopGoods.EnsureRegistered();   // 竞技场商店限定武器（逐风长弓）运行时注册（幂等；Resources 掉落池扫不到）
        EnsureWeek(data);
        EnsureDay(data);
        EnsureLadder(data);
    }

    /// <summary>
    /// 跨天：清零今日次数与广告计数，机器人积分漂移（积分变 → 按分重排）。
    /// 【2026-10-31 主人拍板「只有积分有变动的时候排名才会变」】原「机器人之间随机相邻换位 ShuffleBots」删除——
    /// 换位不动积分只动名次，正是「我没打排名就变了」的元凶；现在名次只会随积分落账/漂移/刷新重排。
    /// 首次初始化（机器人列表为空）在这里顺手生成。
    /// </summary>
    public static void EnsureDay(SaveData data)
    {
        if (data == null) return;
        string today = DayKeyUtil.TodayKey();
        if (data.arenaDayKey == today) return;
        data.arenaDayKey = today;
        data.arenaTriesToday = 0;
        data.arenaAdViewsToday = 0;
        if (data.arenaBots == null || data.arenaBots.Count == 0)
        {
            RegenerateBots(data);
            InitLadder(data);
            // 首进竞技场 = 「刚进来的玩家」：开局送 N 场必赢（情绪价值，2026-10-29 晚主人拍板）
            data.arenaFreshWinsLeft = NewbieWinsPerSeason;
            data.arenaLowPityLeft = 0;
            EnsureValveTargets(data);   // 保底/熔断目标开局各掷一次（真战斗版阀门，2026-10-30 晚）
        }
        else if (!ArenaSeasonClock.IsFrozen())   // 结算冻结期：榜单一动不动，连每日漂移也跳过（2026-11-11 主人拍板）
        {
            DriftBots(data);
        }
    }

    /// <summary>
    /// 赛季结算（2026-11-11 主人拍板：周期从"自然周"改成 ArenaSeasonClock 通用 N 秒周期，默认 5 分钟测试）：
    /// 结算上赛季 → 发奖励邮件 → 积分清零 → 机器人重新生成 → 换位链重建。
    /// 赛季键 = ArenaSeasonClock.SeasonKey()（= 当前赛季起始 Unix 秒的 string，赛季周期对齐）。
    /// 首次（无机器人）只做初始化，不发结算。
    /// </summary>
    public static void EnsureWeek(SaveData data)
    {
        if (data == null) return;
        string sk = ArenaSeasonClock.SeasonKey();
        if (data.arenaMonthKey == sk) return;

        bool hadSeason = data.arenaBots != null && data.arenaBots.Count > 0;
        if (hadSeason)
        {
            int finalRank = PlayerRank(data);
            var rw = RewardFor(finalRank);
            var mail = new MailEntry
            {
                title = $"竞技场·上赛季结算",
                body = $"上赛季战绩出炉，你最终排在第{finalRank}名！奖励已随信附上，签收开冲～\n\n" +
                       "新赛季榜单已重开，这回冲个更猛的！",
                sender = "竞技场·王座议会",   // 2026-11-11 主人拍板：「组委会」不够霸气官方，换有排面的名号
                createTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),   // 2026-11-11 主人报「邮件排到最下面」：原来漏写时间戳（默认 0 = 时间倒序恒排最底、时间列空白）
                type = MailType.Reward,
                gold = rw.gold,
                diamond = rw.diamond,
            };
            // 冠军限定武器：第 1 名随邮件发当赛季轮换传奇武器（赛季周期同步改由 ArenaSeasonClock 控制）。
            if (finalRank <= 1)
            {
                string weaponId = ArenaSeasonWeapons.CurrentSeasonWeaponId();
                string wname = ArenaSeasonWeapons.WeaponName(weaponId);
                mail.title = $"竞技场·冠军是你？！";
                mail.body = $"上赛季最终排名：第{finalRank}名！我勒个豆，冠军真被你拿下了！！全场起立鼓掌——王座上从今天起刻的就是你的名字，这就是实力的含金量！\n\n" +
                            $"限定传奇武器「{wname}」已随信附上（赛季冠军限定，每赛季换一把），出战对应职业会自动替换初始武器。新赛季挑战者已在排队，继续守擂，传奇未完待续！";   // 2026-11-11 主人拍板：文案改满祝贺情绪价值；「第{finalRank}名」去空格防折行甩字
                mail.attachments = new List<MailAttachment>
                {
                    new MailAttachment
                    {
                        type = "equip",
                        amount = 1,
                        defId = weaponId,
                        // 【2026-11-23 统一】附件 rarity 存的就是 Rarity 枚举值（1白/2绿/3蓝/4紫/5金），
                        // 不是 0~4 索引。旧值 4 = Epic（紫），领到背包是紫装，而邮件详情按模板显示金框 —— 两头不一样。
                        rarity = (int)Rarity.Legendary,
                        iconOverride = ArenaSeasonWeapons.MailIconPath(weaponId),
                    },
                };
            }
            if (rw.gold > 0 || rw.diamond > 0 || mail.attachments != null)
                MailSystem.Enqueue(mail, notifyToast: false);   // 读档期不发提示，进竞技场时看结算横幅
            data.arenaSeasonNotice = $"上赛季结算：第 {finalRank} 名" +
                (rw.gold > 0 || rw.diamond > 0 ? "，奖励已发到邮箱。" : "。");
        }
        data.arenaMonthKey = sk;
        data.arenaPoints = 0;
        // 新赛季开局：新手必赢重置（「刚进来的玩家可以赢几次」），低分保底清零
        data.arenaFreshWinsLeft = NewbieWinsPerSeason;
        data.arenaLowPityLeft = 0;
        EnsureValveTargets(data);   // 新赛季重掷保底/熔断目标（真战斗版阀门，2026-10-30 晚）
        RegenerateBots(data);
        InitLadder(data);
    }

    struct SeasonReward { public int from; public long gold; public int diamond; }

    /// <summary>赛季结算奖励档（按最终排名）：第 1 / 2 / 3 / 4~10 / 11~50 名，50 名开外不发奖。
    /// 数值 2026-10-29 晚上调（主人拍板「每月奖励给的有点少」）、深夜按预制体面板档位细分；
    /// 第 1 名另有月轮换限定传奇武器（见 EnsureWeek）。</summary>
    static SeasonReward RewardFor(int rank)
    {
        if (rank <= 1) return new SeasonReward { from = 1, gold = SeasonGoldRank1, diamond = SeasonDiamondRank1 };
        if (rank <= 2) return new SeasonReward { from = 2, gold = SeasonGoldRank2, diamond = SeasonDiamondRank2 };
        if (rank <= 3) return new SeasonReward { from = 3, gold = SeasonGoldRank3, diamond = SeasonDiamondRank3 };
        if (rank <= 10) return new SeasonReward { from = 4, gold = SeasonGoldRank4_10, diamond = SeasonDiamondRank4_10 };
        if (rank <= SeasonRewardTopRank)
            return new SeasonReward { from = 11, gold = SeasonGoldRank11_50, diamond = SeasonDiamondRank11_50 };
        return new SeasonReward { from = SeasonRewardTopRank + 1, gold = 0, diamond = 0 };   // 50 名开外不发
    }

    /// <summary>排行榜奖励说明文案（数值侧唯一出口，与预制体「排行奖励」面板 5 档同值，改档位只动常量区）。
    /// 2026-10-29 深夜主人拍板：面板展示改走预制体里手摆的档位行（文案已烤在预制体里），
    /// 本函数保留作数值侧文案出口（发奖文案/两边同值校验用）。
    /// 武器图标与基础属性由 <see cref="ArenaSeasonWeapons.CurrentWeaponInfoText"/>/
    /// <see cref="ArenaSeasonWeapons.CurrentWeaponIcon"/> 提供。</summary>
    public static string SeasonRewardInfoText()
    {
        return $"{ArenaSeasonClock.RuleLine} 按最终排名发奖并清零积分重开：\n" +
               $"第 1 名　金币×{SeasonGoldRank1} + 钻石×{SeasonDiamondRank1} + 冠军限定武器\n" +
               $"第 2 名　金币×{SeasonGoldRank2} + 钻石×{SeasonDiamondRank2}\n" +
               $"第 3 名　金币×{SeasonGoldRank3} + 钻石×{SeasonDiamondRank3}\n" +
               $"第 4~10 名　金币×{SeasonGoldRank4_10} + 钻石×{SeasonDiamondRank4_10}\n" +
               $"第 11~50 名　金币×{SeasonGoldRank11_50}";
    }

    /// <summary>
    /// 机器人每日积分漂移：涨多跌少。2026-11-11 主人拍板：积分一律 10 倍数 →
    /// 漂移档位改为 -10/0/10/20/30（随机 -1 到 +3 乘 10），并量化落位；
    /// 玩家名次保持不变（RepositionByPoints(data, 0) 对齐积分序）。
    /// </summary>
    static void DriftBots(SaveData data)
    {
        if (data?.arenaBots == null) return;
        for (int i = 0; i < data.arenaBots.Count; i++)
        {
            var b = data.arenaBots[i];
            if (b == null || b.points <= 0) continue;
            // 随机 -1/0/1/2/3 → 乘 10 得到 -10/0/+10/+20/+30；净增钳 ≥0（积分整体只会更高）
            int drift = UnityEngine.Random.Range(-1, 4) * 10;
            b.points = ((b.points + Mathf.Max(0, drift)) / 10) * 10;   // 量化到 10 倍数
        }
        RepositionByPoints(data, 0);   // 只把积分序对齐回原位次，玩家名次不变（唯一重排口复用）
    }

    /// <summary>
    /// 机器人分数天花板：开局 StartTopPoints，每打一场（累计）+TopPerBattle，随累计场次线性增长，不设硬封顶。
    /// 场次只增不减 → 天花板单调不减；开局榜单贴近玩家分数，避免「一进来榜首 1500」的失落感
    /// （2026-10-30 20:10 主人拍板「一开始分差别太大…根据玩家玩的次数改变」）。
    /// </summary>
    public static int TopTargetFor(SaveData data)
    {
        int battles = data != null ? data.arenaBattlesTotal : 0;
        return StartTopPoints + battles * TopPerBattle;
    }

    /// <summary>
    /// 关界面时机器人分数模拟结算（2026-11-17 主人拍板改版：取代原「游玩中/胜局即时刷分」，
    /// 解决「打一回再回来机器人就涨分、分数都是整百、前三固定」的作弊感）。
    /// 唯一调用口 = ArenaPopupUI.Close。冻结期不动榜；闸门复用 arenaBotRefreshAt + BotRefreshSeconds
    /// （防短时间反复开关刷分）。确定性随机走 ArenaLadderDrift.StableHash(seed, 时间bucket)，
    /// 同一闸门周期内重复开关结果稳定（幂等）。约 40% 机器人参与变动，增量一律 ±10×N
    /// （N 1~5、前三 1~8），分数恒为 10 倍数；涨多跌少（58% 涨 / 42% 跌，期望温和通胀），
    /// 跌时钳到 BotMinScore=10。前三放大 N 让分差可被单次波动覆盖、频繁易位。
    /// 重排：关界面结算走 ArenaLadderDrift.ReorderByPoints 按分数自然落位（玩家名次随涨跌自然变化、
    /// 机器人分数零改写→恒 10 倍数）；战斗胜/败结算仍走 RepositionByPoints 原样不动。
    /// </summary>
    public static void RefreshBotScoresIfDue(SaveData data)
    {
        if (data?.arenaBots == null || data.arenaBots.Count == 0) return;
        if (ArenaSeasonClock.IsFrozen()) return;   // 结算冻结期：榜单一动不动

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (data.arenaBotRefreshAt > 0 && now - data.arenaBotRefreshAt < BotRefreshSeconds) return;   // 闸门：未到期不结
        data.arenaBotRefreshAt = now;

        long bucket = now / BotRefreshSeconds;   // 时间 bucket：同一闸门周期内重复开关结果稳定（幂等、防刷）
        for (int i = 0; i < data.arenaBots.Count; i++)
        {
            var b = data.arenaBots[i];
            if (b == null) continue;
            int seed = b.seed != 0 ? b.seed : i;   // 老档 seed=0 时用下标兜底，不跨文件新写哈希
            int h = ArenaLadderDrift.StableHash(seed, bucket);
            if (h % 100 >= 40) continue;   // 约 60% 机器人本次不动，分数原样

            bool rise = (h / 100) % 100 < 58;              // 58% 涨 / 42% 跌，期望温和通胀（整体不通缩）
            int maxN = i <= 2 ? 8 : 5;                      // 前三（列表已按积分降序）放大 N 上限，分差可被单次波动覆盖
            int n = (h / 10000) % maxN + 1;                 // N = 1~maxN
            int delta = (rise ? 1 : -1) * 10 * n;           // 增量恒为 ±10 的整数倍，分数恒满足 points % 10 == 0
            b.points = rise ? b.points + delta : Mathf.Max(b.points + delta, BotMinScore);   // 跌时守 10 分下限
        }
        ArenaLadderDrift.ReorderByPoints(data);   // 按分数自然落位：玩家名次随涨跌变化，机器人分数零改写（恒 10 倍数）
        SaveSystem.Instance?.Save();
        FireChanged();
    }

    /// <summary>
    /// 重新生成整批机器人（新赛季 / 首次初始化 / 分布版本升级）。
    /// 积分按排名走分布曲线：列表下标 i = 排名 i+1（榜首在前）——
    /// 底部小分密集（同分多）→ 越往前分越高越稀（2026-10-31 主人拍板「0 分太多」后垫底最低 10 分，不再有 0 分群）。
    /// 战力同榜位曲线（PowerForRank）；名字整批不重复（主人 2026-10-29 拍板）；
    /// 头像 22 个洗牌袋循环取样——任意连续 22 行内不重复，同屏（约 8 行）必然不重复。</summary>
    public static void RegenerateBots(SaveData data)
    {
        if (data == null) return;
        if (data.arenaBots == null) data.arenaBots = new List<ArenaBotEntry>();
        data.arenaBots.Clear();
        var bag = ShuffledAvatarBag();
        var usedNames = new HashSet<string>();
        int top = TopTargetFor(data);   // 天花板随玩家累计场次（2026-10-30 20:10 主人拍板：开局贴近玩家，别一进来 1500）
        for (int i = 0; i < BotCount; i++)
            data.arenaBots.Add(MakeBot(bag, i, ScoreForRankScaled(i + 1, top), PowerForRank(i + 1), usedNames));
    }

    /// <summary>
    /// 老档扩容：BotCount 常量调大后（30→100，2026-10-29 主人拍板），已有存档机器人不够时自动补齐。
    /// 新机器人**追加到榜单末位**（玩家下方），积分按其排名走分布曲线（垫底=保底 10 分），玩家名次不变。
    /// 名字避开已有机器人的（不与现有重复）。
    /// </summary>
    static void TopUpBots(SaveData data)
    {
        var bag = ShuffledAvatarBag();
        var usedNames = new HashSet<string>();
        for (int i = 0; i < data.arenaBots.Count; i++)
            if (data.arenaBots[i] != null) usedNames.Add(data.arenaBots[i].name);
        int seq = 0;
        while (data.arenaBots.Count < BotCount)
        {
            int rank = data.arenaBots.Count + 1;
            data.arenaBots.Add(MakeBot(bag, seq++, ScoreForRankScaled(rank, TopTargetFor(data)), PowerForRank(rank), usedNames));
        }
        Debug.Log($"[Arena] 榜单扩容：补到 {BotCount} 个机器人（新增的排在末位）");
    }

    /// <summary>
    /// 榜单第 rank 名在给定天花板 top 下的标准积分。曲线：score = top×(CurveTopScore/CurveScoreReference) × t^CurveExponent，
    /// t = 离榜首的归一化距离（全榜铺满 rank2~BotCount）——底部平缓（同分多）、顶部陡（同分少）。
    /// 【2026-10-31 主人拍板「0 分太多」】原「rank ≥ ZeroZoneStartRank 强制 0 分」的零分区删除，
    /// 曲线改铺满全榜 + 垫底保底 <see cref="BotMinScore"/> 分（量化到 0 的尾巴由保底接住），机器人不再有 0 分。
    /// 整榜生成（RegenerateBots/TopUpBots）与游玩中刷新（RefreshBotScoresIfDue）都用它，天花板随玩家累计场次（TopTargetFor）。
    /// （原 ScoreForRank 满天花板版零引用已删，2026-10-30 20:10 主人拍板天花板参数化。）
    /// </summary>
    static int ScoreForRankScaled(int rank, int top)
    {
        if (rank <= 1) return top;
        float t = Mathf.Clamp01((BotCount + 1 - rank) / (float)(BotCount - 1));   // rank2≈0.99 → rankBotCount=0
        float raw = top * (CurveTopScore / CurveScoreReference) * Mathf.Pow(t, CurveExponent);
        return Mathf.Max(BotMinScore, QuantizeScore(raw));
    }

    /// <summary>按分数段取整制造同分（2026-11-11 主人拍板：积分一律 10 倍数，step 改成 10/20/50/100，
    /// 删掉原 v&lt;50 时的 step=5（会造 5 结尾假数），<500 段从 25 改 20（25 也会造 5 结尾））。</summary>
    static int QuantizeScore(float v)
    {
        int step = v < 200f ? 10 : v < 500f ? 20 : v < 1000f ? 50 : 100;
        return Mathf.RoundToInt(v / step) * step;
    }

    /// <summary>头像袋：H001~H024 洗牌，循环取避免相邻重图（2026-11-03 主人拍板扩容，加入 H023/H024）。</summary>
    static List<int> ShuffledAvatarBag()
    {
        var bag = new List<int>();
        for (int i = 1; i <= 24; i++) bag.Add(i);
        for (int i = bag.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int t = bag[i]; bag[i] = bag[j]; bag[j] = t;
        }
        return bag;
    }

    /// <summary>造一个机器人：名字重掷避开 usedNames（名字池 ~1855 组合，100 个必够）；
    /// 头像按袋序循环取样；战力按榜位曲线；阵容种子给详情弹窗做确定性生成。</summary>
    static ArenaBotEntry MakeBot(List<int> avatarBag, int seq, int score, int power, HashSet<string> usedNames)
    {
        string name = PlayerNameGen.Roll();
        for (int tries = 0; tries < 40 && !usedNames.Add(name); tries++)
            name = PlayerNameGen.Roll();   // 撞名重掷（40 次全撞的概率可忽略）
        return new ArenaBotEntry
        {
            name = name,
            avatar = avatarBag[seq % avatarBag.Count],
            points = score,
            power = power,
            seed = UnityEngine.Random.Range(1, int.MaxValue),
        };
    }

    // ───────────────────────── 战力曲线（2026-10-29 17:28 主人拍板：机器人数据按战力换算） ─────────────────────────

    /// <summary>
    /// 榜单第 rank 名的标准战力：rank 1 = 榜首天花板，rank BotCount+1 = 垫底。
    /// 曲线与积分同款（t^凸度）：底部平缓（开局上方对手差距小 → 前期赢得多）、顶部陡峭（登顶冲刺难）。
    /// </summary>
    public static int PowerForRank(int rank)
    {
        if (rank <= 1) return Mathf.RoundToInt(PowerTop);
        if (rank >= BotCount + 1) return Mathf.RoundToInt(PowerBottom);
        float t = Mathf.Clamp01((BotCount + 1 - rank) / (float)BotCount);
        float raw = PowerBottom + (PowerTop - PowerBottom) * Mathf.Pow(t, PowerCurveExp);
        return QuantizePower(raw);
    }

    /// <summary>战力量化取整：低段步子小（相邻差距小，前期赢得多）、高段步子大。</summary>
    static int QuantizePower(float v)
    {
        int step = v < 1000f ? 10 : v < 5000f ? 50 : v < 20000f ? 100 : 500;
        return Mathf.RoundToInt(v / step) * step;
    }

    /// <summary>
    /// 我的战力估计（懒初始化：按当前排名领先 PlayerPowerInitLead 名起步——
    /// 主人口径「玩家大概什么样的战力可以根据输赢情况进行调整」，之后每次赢/输按百分比浮动）。
    /// </summary>
    public static int GetPlayerPower(SaveData data)
    {
        if (data == null) return 0;
        if (data.arenaPlayerPower <= 0)
            data.arenaPlayerPower = PowerForRank(Mathf.Max(1, PlayerRank(data) - PlayerPowerInitLead));
        return data.arenaPlayerPower;
    }

    /// <summary>机器人战力（老档 power≤0 时懒补榜位曲线值 + 补阵容种子；DistVersion 4 重建后一般走不到）。</summary>
    public static int GetBotPower(SaveData data, int ladderIdx)
    {
        if (data?.arenaBots == null || ladderIdx < 0 || ladderIdx >= data.arenaBots.Count) return 0;
        var b = data.arenaBots[ladderIdx];
        if (b == null) return 0;
        if (b.power <= 0) b.power = PowerForRank(RankOfIndex(data, ladderIdx));
        if (b.seed == 0) b.seed = UnityEngine.Random.Range(1, int.MaxValue);
        return b.power;
    }


    // ───────────────────────── 阀门战力系数（2026-10-30 晚「真战斗版」） ─────────────────────────

    /// <summary>保底/熔断目标（2026-11-25 主人拍板固定节奏：连输 3 场后必赢、连赢 5 场后必输）。
    /// 幂等写死，不再随机——老档里遗留的旧随机值（连输 2/4、连赢 3/5）下一次检查就被纠正。</summary>
    static void EnsureValveTargets(SaveData data)
    {
        if (data == null) return;
        data.arenaPityTarget = PityMin;
        data.arenaWinCapTarget = WinCapMin;
    }

    /// <summary>
    /// 阀门战力系数（消费口 = <see cref="GetBotBattlePower"/>，间接只服务 ArenaEnemySpawner 组队；🔴 严禁进 IsChallengeable/CanEnter 等查询函数）：
    /// 按门状态给敌方战力乘系数——新手必赢 / 连输保底 / 低分保底 → 放水（<see cref="ValveEasePowerMul"/>）；
    /// 连赢到熔断目标 → 加压（<see cref="ValveHardPowerMul"/>）。胜负仍由真实战斗产出，系数只调敌我难度
    /// （主人 2026-10-30 16:45 拍板「不要掷骰的，就是真实战斗」）。
    /// </summary>
    public static float GetValvePowerMultiplier(SaveData data)
    {
        if (data == null) return 1f;
        EnsureValveTargets(data);
        if (data.arenaFreshWinsLeft > 0) return ValveEasePowerMul;                        // 新手必赢（前 N 场）
        // 连输保底（2026-11-25 固定 3 场，且保底后仍输要**递进加深**）：
        // 第 4 场 ×0.35 → 再输 ×0.245 → 再输 ×0.17 → 地板 ×0.12，指数收敛，实际不会出现长期连败。
        if (data.arenaLossStreak >= data.arenaPityTarget)
        {
            int over = data.arenaLossStreak - data.arenaPityTarget;
            if (over > 6) over = 6;   // 防 Mathf.Pow 在极端脏档下算出 Inf/0
            return Mathf.Max(ValveEasePowerFloor, ValveEasePowerMul * Mathf.Pow(ValveEasePowerDecay, over));
        }
        if (data.arenaLowPityLeft > 0) return ValveEasePowerMul;                          // 低分保底（LowScorePityAt 口径）
        // 连赢熔断（2026-11-25 固定 5 场：连赢 5 场后第 6 场起加压 ×1.9，直到输一把为止）
        if (data.arenaWinStreak >= data.arenaWinCapTarget) return ValveHardPowerMul;
        return 1f;
    }

    /// <summary>
    /// 机器人的「战斗战力」（唯一消费口 = ArenaEnemySpawner 组队，喂 <see cref="BuildBotBattleSquad"/>）：
    /// 【2026-10-31 主人拍板「根据玩家的抽奖战力抽取可赢或可输的模板」】阀门生效时（放水/加压），
    /// 锚点从机器人榜位战力改成<b>玩家本局抽奖战力</b>（RunLoadout.TotalPower，抽卡构筑的真实战力）——
    /// · 可赢门（新手必赢/连输保底/低分保底）：战斗战力 = 玩家抽奖战力 × <see cref="ValveEasePowerMul"/>（现 0.35，必低于玩家构筑）；
    /// · 可输门（连赢熔断）：战斗战力 = 玩家抽奖战力 × <see cref="ValveHardPowerMul"/>（现 1.9，必高于玩家构筑）；
    /// · 无阀门：机器人榜位战力原样（势均力敌，照榜位曲线走）。
    /// 玩家战力取不到（≤0，异常局）→ 退回机器人榜位战力 × 系数（旧口径，不静默造数）。
    /// </summary>
    public static int GetBotBattlePower(SaveData data, ArenaBotEntry bot)
    {
        if (bot == null) return 0;
        int botPower = bot.power > 0 ? bot.power : (int)PowerBottom;
        float mul = GetValvePowerMultiplier(data);
        if (mul == 1f) return botPower;
        // 唯一消费口在战斗内（RunLoadout 已装配）；城镇等局外不该走到阀门分支——
        // TotalPower 自带「取不到按 0 + LogError」的纪律分支，这里直接认它的返回值。
        int playerPower = RunLoadout.TotalPower();
        int anchor = playerPower > 0 ? playerPower : botPower;
        return Mathf.Max(1, Mathf.RoundToInt(anchor * mul));
    }

    // ───────────────────────── 换位链（榜单顺序） ─────────────────────────

    /// <summary>
    /// 换位链初始化/迁移：arenaPlayerPos 非法（&lt;0 或 &gt;机器人总数）时，
    /// 按积分从高到低排机器人、玩家按当前积分插到对应位（0 分垫底）。
    /// 早上 v1 只存过积分的老档读进来也走这里，进度不丢。
    /// </summary>
    static void EnsureLadder(SaveData data)
    {
        if (data == null) return;
        if (data.arenaBots == null) data.arenaBots = new List<ArenaBotEntry>();

        // 分布/规则版本升级（v2：曲线分布 + 吃分差）→ 整榜重建，玩家按当前积分重新插位（进度不丢）
        if (data.arenaDistVersion < DistVersion)
        {
            RegenerateBots(data);
            InitLadder(data);
            data.arenaDistVersion = DistVersion;
            SaveSystem.Instance?.Save();
            return;
        }

        int count = data.arenaBots.Count;
        if (count > 0 && count < BotCount) TopUpBots(data);   // 改 BotCount 后老档自动补齐（同版本内）
        count = data.arenaBots.Count;
        if (data.arenaPlayerPos >= 0 && data.arenaPlayerPos <= count) return;
        InitLadder(data);
    }

    static void InitLadder(SaveData data)
    {
        if (data?.arenaBots == null) return;
        data.arenaBots.Sort((a, b) => b.points.CompareTo(a.points));
        int pos = 0;
        for (int i = 0; i < data.arenaBots.Count; i++)
            if (data.arenaBots[i] != null && data.arenaBots[i].points >= data.arenaPoints) pos++;   // 2026-10-30 主人拍板：同分也算——首进 0 分垫底到第 101 名（最后一名），不再插到 0 分群上面
        data.arenaPlayerPos = Mathf.Clamp(pos, 0, data.arenaBots.Count);
    }

    /// <summary>我的当前排名 = 换位链位置 + 1。</summary>
    public static int PlayerRank(SaveData data)
    {
        if (data == null) return 1;
        int count = data.arenaBots != null ? data.arenaBots.Count : 0;
        int pos = Mathf.Clamp(data.arenaPlayerPos, 0, count);
        return pos + 1;
    }

    /// <summary>列表下标 ladderIdx 的机器人当前排名（1 = 榜首；下标跨过玩家位后差一位）。</summary>
    public static int RankOfIndex(SaveData data, int ladderIdx)
    {
        if (data == null) return BotCount;
        return ladderIdx < data.arenaPlayerPos ? ladderIdx + 1 : ladderIdx + 2;
    }

    /// <summary>
    /// 榜单第 rowIdx 名（0 基行号）能不能挑战：
    /// · 上方相隔 ≤ <see cref="ChallengeableCount"/> 名（2026-10-31 拍板改 3 个）= 换位赛（赢 = 换位）；
    /// · 下方相邻 ≤ <see cref="ChallengeableBelowCount"/> 名 = 积分赛（2026-10-31 拍板「能挑战的改成上面3个」
    ///   后窗口收为 0，下方一律不可挑战）。
    /// </summary>
    public static bool IsChallengeable(SaveData data, int rowIdx)
    {
        if (data == null) return false;
        int pos = Mathf.Clamp(data.arenaPlayerPos, 0, BotCount);
        if (rowIdx == pos) return false;
        int d = pos - rowIdx;
        if (d >= 1 && d <= ChallengeableCount) return true;    // 上方：换位赛
        return ChallengeableBelowCount > 0
            && rowIdx - pos >= 1 && rowIdx - pos <= ChallengeableBelowCount;   // 下方：积分赛（现窗口 0 = 关）
    }

    // ───────────────────────── 挑战 / 次数 / 广告 ─────────────────────────

    /// <summary>今日总次数 = 免费 + 广告加成；剩余 = 总 - 已用。</summary>
    public static int TriesLeft(SaveData data)
    {
        if (data == null) return 0;
        EnsureDay(data);
        int total = DailyTries + data.arenaAdViewsToday * AdBonusTries;
        return Mathf.Max(0, total - data.arenaTriesToday);
    }

    /// <summary>进本扣次数（选完职业确认出战时调用）。次数不足弹提示返回 false。</summary>
    public static bool TryConsumeChallenge()
    {
        var data = D;
        if (data == null) return false;
        EnsureDay(data);
        if (TriesLeft(data) <= 0)
        {
            GlobalToastUI.Show($"今天的挑战次数用完了（每天 {DailyTries} 次，看广告还能加）", true);
            return false;
        }
        data.arenaTriesToday++;
        SaveSystem.Instance?.Save();
        return true;
    }

}
