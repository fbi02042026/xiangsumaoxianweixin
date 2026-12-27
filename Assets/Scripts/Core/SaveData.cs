using System;
using System.Collections.Generic;

/// <summary>JsonUtility 可序列化的 string→int 条目。</summary>
[Serializable]
public class StringIntEntry
{
    public string id;
    public int value;
}

/// <summary>JsonUtility 可序列化的 string id 条目。</summary>
[Serializable]
public class StringIdEntry
{
    public string id;
}

/// <summary>JsonUtility 可序列化的宠物喂养随机属性加成条目（键 = 本体 id）。</summary>
[Serializable]
public class PetAttrBonusEntry
{
    public string id;
    public int hp;
    public int atk;
    public int def;
}

/// <summary>JsonUtility 可序列化的动态难度橡皮筋阶段条目（键 = 玩法 mode，2026-11-22）。</summary>
[Serializable]
public class AdaptiveRubberEntry
{
    public string mode;
    /// <summary>0 无 / 1 过关后缓坡 / 2 陡坡反超。</summary>
    public int phase;
    /// <summary>当前阶段剩余关数。</summary>
    public int left;
}

/// <summary>JsonUtility 可序列化的 int id 条目。</summary>
[Serializable]
public class IntIdEntry
{
    public int id;
}

/// <summary>
/// 佣兵升阶（局外养成等级）存档条目（2026-10-23 施工单 T3）。
/// 按 hireId 键控（与 mercOutStars 同口径：已拥有真源是 unlockedMercIds，多数佣兵没有 MercenaryData 实例）。
/// 没有记录 = 该佣兵 Lv1 无加成（旧存档兼容，零报错）。
/// </summary>
[Serializable]
public class MercGrowEntry
{
    public string hireId;
    /// <summary>局外养成等级（默认 1；与局内属性基底 MercenaryData.level 完全无关）。</summary>
    public int level = 1;
    /// <summary>上一轮额外掷骰命中的属性项（0=攻 1=防 2=血；-1 = 还没掷过），保底轨道防 SL 刷。</summary>
    public int lastRolled = -1;
    /// <summary>已累计的资质加成（0.06f = +6%，掷定即存，升级时累加）。</summary>
    public float aptAtk = 0f;
    public float aptDef = 0f;
    public float aptHp = 0f;
    /// <summary>已过的升阶节点数（Lv10/20/30/40/50 各 +1，防重复领节点加码）。</summary>
    public int ascended = 0;
}

/// <summary>
/// 竞技场机器人存档条目（2026-10-29）：排行榜上的机器人（纯本机假人，名字/头像/积分都持久化，
/// 每天漂移一次积分，每月赛季重置时整批重新生成）。规则见 ArenaRules。
/// </summary>
[Serializable]
public class ArenaBotEntry
{
    /// <summary>机器人昵称（PlayerNameGen 生成）。</summary>
    public string name;
    /// <summary>头像编号 1~24 → 佣兵头像 H001~H024（MercPortraitSprites.GetHead）。</summary>
    public int avatar;
    /// <summary>当前积分（赛季战绩；榜单行显示的是战力，积分在详情里看）。</summary>
    public int points;
    /// <summary>机器人战力（按榜位曲线 PowerForRank 生成；0 = 老档未迁移，读取时懒补）。</summary>
    public int power;
    /// <summary>阵容档案种子：详情弹窗用它确定性生成佣兵/技能/装备（同一机器人每次打开看到的阵容一致）。</summary>
    public int seed;
}

/// <summary>
/// 竞技场对战记录一条（2026-10-29 晚主人拍板：只记 对手头像/名字/胜败/分值/时间，不记职业等其它）。
/// 新纪录插在最前（列表顺序 = 新→旧），写入见 ArenaRules.AddBattleRecord。
/// </summary>
[Serializable]
public class ArenaBattleRecord
{
    /// <summary>对手机器人昵称。</summary>
    public string name;
    /// <summary>对手头像编号 1~24 → 佣兵头像 H001~H024。</summary>
    public int avatar;
    /// <summary>true=我赢（胜）/ false=我输（败）。</summary>
    public bool won;
    /// <summary>我的积分变化（赢 +N / 输 -N，直接用结算时的 pointsGain）。</summary>
    public int points;
    /// <summary>对战时间（Unix 秒，UTC；显示时转本地）。</summary>
    public long time;
    /// <summary>true=防守战（离线期间被机器人挑战，2026-11-11 拍板「防守有输有赢」）；false=我主动发起的挑战。旧档缺省 false。</summary>
    public bool isDefense;
}

/// <summary>
/// 城镇入口 · 大地图行军单（2026-11-22 升级：真实计时 + 广告加速）。
/// 一支派出去的队伍 = 一条；胜负按战力比先算好存进 Rewards，到达后 UI 只做血条演出。
/// JsonUtility 可序列化；旧存档没有 slgMarches → 空列表，兼容。
/// </summary>
[Serializable]
public class SlgMarchEntry
{
    public string pointId;
    /// <summary>队伍 hireId（3 名闲置佣兵）。</summary>
    public List<string> squad = new List<string>();
    /// <summary>出发 Unix 秒。</summary>
    public int departUnix;
    /// <summary>到达 Unix 秒（= depart + 行军时长；广告加速会改这个）。</summary>
    public int arriveUnix;
    /// <summary>true=通商（安全半额），false=攻打/占矿/打怪。</summary>
    public bool peaceful;
    /// <summary>是否已结算入账（到达且占领倒计时完成后置 true，防重复领奖）。</summary>
    public bool settled;
    // ── 出发时按战力比算好的结算快照（演出只可视化，不改数值）──
    public float powerRate;
    public int merit, ore, stones, food;
    /// <summary>出发时按 slg_drop.csv 掷定的道具掉落快照（id=item_defs id，value=数量）。结算时经 ItemGrantSystem 入随身仓库；JsonUtility 可序列化。</summary>
    public List<StringIntEntry> dropItems = new List<StringIntEntry>();
    /// <summary>战斗胜负演出用：我方最终血量系数 0~1（胜高败低）。</summary>
    public float myHpFinal = 1f;
    /// <summary>敌方最终血量系数 0~1。</summary>
    public float enemyHpFinal = 0f;
}

[Serializable]
public class SaveData
{
    // === 货币 / 资源（统一上限见 ResourceWallet，体力有特殊上限）===
    /// <summary>
    /// 初始金币：2026-10-05 主人要求「初始给的金币数量也设计一下」。
    /// 定 500 —— 进城就能点几次天赋（天赋第一次消费门槛远低于此），不至于开局一分钱干瞪眼；
    /// 又不至于多到跳过前期积累。要改只改这一处（新档唯一真源），老档从磁盘读不受影响。
    /// </summary>
    public long totalGold = 500;
    /// <summary>【2026-12-16 二次改版停用】旧「30 抽保底传说」计数：口径改为十连保底（见 townDrawTenPity），字段保留不删防旧档丢字段。</summary>
    public int townDrawPity = 0;
    /// <summary>【2026-12-16 二次改版停用】旧「连续 10 抽无技能保底」计数：新口径只保留十连稀有 / 史诗保底，字段保留不删。</summary>
    public int townDrawNoSkill = 0;
    /// <summary>【2026-12-16 局外史莱姆农场】旧「连续 10 次十连保底」计数：口径改为按抽数（见 townDrawPityPulls），字段保留不删防旧档丢字段。</summary>
    public int townDrawTenPity = 0;
    /// <summary>【2026-12-24 主人拍板】史莱姆农场保底抽数：单抽 +1 / 十连 +10，满 100 抽必出史诗（出史诗清零）。</summary>
    public int townDrawPityPulls = 0;
    /// <summary>【2026-12-24 主人拍板】史莱姆农场历史累计抽数（单抽 +1 / 十连 +10，永不清零）：满 100 抽解锁「跳过视频」勾选框。</summary>
    public int townDrawTotalPulls = 0;
    /// <summary>【2026-12-24 主人拍板】是否勾选「跳过抽奖视频，直接出结果」（累计抽满 100 抽后出现并持久化）。</summary>
    public bool townDrawSkipVideo = false;
    /// <summary>【2026-12-27 主人拍板】史诗史莱姆王是否在场：抽奖收尾很小概率置 true，十连（享加成）后置 false；关窗重开仍在场。</summary>
    public bool townDrawKingActive = false;
    /// <summary>【2026-12-20 史莱姆农场诱饵经营】农场当前攒着的史莱姆数（点史莱姆抽奖消耗；上限见 FarmBaitDefs.FarmCap）。</summary>
    public int farmSlimeCount = 0;
    /// <summary>【2026-12-20】下次可放诱饵的时刻（Unix 秒；0 = 随时可放）。冷却真源 = FarmBaitDefs.CooldownMin。</summary>
    public long farmCooldownUnix = 0;
    /// <summary>【2026-12-20】鸡腿冷却升级等级（0~6，最快 1h）。</summary>
    public int farmUpCooldown = 0;
    /// <summary>【2026-12-20】出现概率升级等级（0~8，50%→90%）。</summary>
    public int farmUpChance = 0;
    /// <summary>【2026-12-20】农场扩容升级等级（0~10，10→30 只）。</summary>
    public int farmUpCap = 0;
    /// <summary>【2026-12-20】发放失败时暂存的诱饵（defId 列表；持久背包无容量上限，仅存档未就绪等异常时兜底，由 FarmBaitDrop.TryGrantPending 补入，绝不吞）。</summary>
    public List<string> farmBaitPending = new List<string>();
    /// <summary>
    /// 抽奖币（2026-09-29 新增）：只用于进关抽奖，与 totalGold 完全分开。
    /// 战斗通关产出，抽奖消耗；城镇升级 / 商店 / 天赋仍旧只花 totalGold。
    /// </summary>
    public int slotCoins = 0;
    /// <summary>
    /// 佣兵币（2026-10-07 主人拍板新增）：只用于「佣兵」这一类**定向抽奖**的支付币种。
    /// 主人原话「定向招募改用特殊的金币 也可以叫佣兵币」，与 totalGold / slotCoins 三边不通用。
    /// 图标：<c>Assets/Art/UI/Icons/Common/icon_yongbinggold.png</c>
    /// （Resources 副本 <c>Resources/UI/Icons/Common/icon_yongbinggold.png</c>，按铁律 4 同名复制）。
    /// 币种归属的唯一出口 = <c>SlotMachineSystem.FocusCurrency</c>。
    /// </summary>
    public int mercGold = 0;
    public int talentPoints = 0;
    /// <summary>
    /// 天赋入口红点「已看到的人物等级」：打开天赋页时记为当时人物等级。
    /// 【2026-11-11 主人拍板「打开界面后红点就可以消失了」】红点只对**门槛等级高于此值**的
    /// 新开通批次点亮（人物升级跨过新门槛才重新亮）；判定唯一口径 = TalentDefs.EntryDotShouldLight。
    /// </summary>
    public int talentNewSeenLevel = 0;
    /// <summary>
    /// 【2026-11-14 主人拍板「能升级天赋时角色入口和天赋图标亮红点，打开天赋页后不再在按钮上显示」】
    /// 已读的可升级节点 id（逗号分隔，如 "R_F1,R_F2"）：打开天赋页时记下当时**全部可升级**节点。
    /// 红点只对「可升级但 id 不在本表」的节点亮（新攒够天赋石 / 新到等级上限的节点才再亮）。
    /// 判定唯一口径 = TalentSystem.HasUnseenUpgradeableRight，写入口 = TalentUI.Show。
    /// </summary>
    public string talentUpgradeSeenIds = "";
    public bool worldTabSeen = false; // 2026-11-12 世界页红点：打开即记已看，红点灭
    public int diamond = 0;
    /// <summary>洗练石（2026-12-27 按安卓端补齐洗炼功能恢复；28bfdd7c 曾随附魔石一并清除）。旧档缺省 0。</summary>
    public int enchantStones = 0;
    public int decomposeMats = 0;   // 分解材料
    /// <summary>体力（特殊上限 GameConfig.STAMINA_MAX，2026-11-29 新档默认 100 → 80）</summary>
    public int stamina = 80;
    /// <summary>体力上次结算 Unix 秒（用于回复）</summary>
    public long lastStaminaUtc = 0;
    /// <summary>体力日结算日键 yyyyMMdd（本地日，DayKeyUtil.TodayKey 口径）：StaminaSystem.Tick 跨天补满用
    /// 【2026-11-03 主人拍板「体力每天 0 点补满，秒回保持 600 不变」】。旧档缺省空串 → 首次 Tick 视同跨天补满一次，属预期。</summary>
    public string staminaDayKey = "";
    /// <summary>广告奖励日键 yyyyMMdd（本地日，2026-10-28 由 UTC 改本地，0 点刷新与每日登录同口径）</summary>
    public string adRewardDayKey = "";
    /// <summary>当日已领体力广告次数</summary>
    public int adStaminaClaimCount = 0;
    /// <summary>当日已领金币广告次数</summary>
    public int adGoldClaimCount = 0;
    /// <summary>当日已领钻石广告次数（2026-10-29 主人拍板：每日 2 次看广告领钻，第 1 次 50、第 2 次 100；日键复用 adRewardDayKey）</summary>
    public int adDiamondClaimCount = 0;
    /// <summary>复活档位日键 yyyyMMdd（本地日，0 点刷新；2026-10-28 由 UTC 改本地），跨天清零 reviveClaimCount（2026-10-25 主人拍板：每日复活阶梯）</summary>
    public string reviveDayKey = "";
    /// <summary>当日已用复活次数（每日 2 广告 + 50 钻 + 100 钻，之后只能返回；ADS_ENABLED=false 期间不参与判定）</summary>
    public int reviveClaimCount = 0;
    /// <summary>分享奖励日键 yyyyMMdd（本地日，2026-10-28 由 UTC 改本地，0 点刷新），跨天可再领（2026-10-25 主人拍板：每日一次分享得 100 钻）</summary>
    public string shareRewardDayKey = "";
    /// <summary>好评引导已弹日键 yyyyMMdd（本地日，2026-10-28 由 UTC 切本地），跨天可再弹（2026-10-25 主人拍板：每日最多弹一次）</summary>
    public string taptapRateDayKey = "";
    /// <summary>结算双倍日键 yyyyMMdd（本地日，0 点刷新；2026-10-31 主人拍板新增结算双倍广告位）</summary>
    public string settleDoubleDayKey = "";
    /// <summary>当日已看结算双倍次数（每日 3 次，见 Systems/SettleDoubleAd.cs）</summary>
    public int settleDoubleCount = 0;

    // === 看广告送佣兵活动（2026-10-31 立项，艾拉 H015，Systems/AdMercEventSystem.cs）===
    /// <summary>活动「今日计数」日键 yyyyMMdd（本地日口径与其它广告位一致；跨天自动失效重计）</summary>
    public string adMercEventDayKey = "";
    /// <summary>今日已看成功的活动广告次数（0..当天所需；2026-11-09 拍板：3 起步每天 +2，按累计已计天数；跨天随 dayKey 失效归零）</summary>
    public int adMercEventTodayAds = 0;
    /// <summary>今日计 1 天所需的成功广告次数（跨天时按累计已计天数锁定并写入，当天所有判断与 UI 分母都读它；老档为 0 时跨天自然重算）</summary>
    public int adMercEventTodayNeed = 0;
    /// <summary>活动累计看广告成功天数（只增不减、断签不清零——2026-10-31 主人拍板；达到 10 天后停止累计）</summary>
    public int adMercEventDays = 0;
    /// <summary>里程碑领取位标记 bit0..bit3（0=未领 1=已发邮件；领取入口 AdMercEventSystem.Claim）</summary>
    public int adMercEventClaimedMask = 0;

    // === 无限裂隙（2026-10-17 主人拍板）===
    /// <summary>无限裂隙每日次数日键 yyyyMMdd（本地日，2026-10-28 由 UTC 切本地 0 点刷新；升级兼容见 DayKeyUtil.LegacyUtcDayKeyStillToday），跨天清零 triesToday</summary>
    public string endlessRiftDayKey = "";
    /// <summary>今日已用进入次数（每天 3 次，2026-10-29 主人拍板）</summary>
    public int endlessRiftTriesToday = 0;
    /// <summary>已首通的最高层（首通奖励一次性真源；记录点 = 本值 / 5 * 5，只进不退）</summary>
    public int endlessRiftClearedStage = 0;
    /// <summary>
    /// 【2026-11-02 主人拍板】**历史最高层**（只增不减，重置进度**不清**它）。
    /// 与 <see cref="endlessRiftClearedStage"/> 的分工：
    /// · clearedStage = 当前这一轮的进度（重置归零 → 可以重新吃首通奖励）；
    /// · bestStage = 生涯最高（排行榜领先百分比 / 冒险日志「最高层数」展示 / 判断复刷还是首通）。
    /// 老档迁移：载入时若 bestStage &lt; clearedStage 就抬到 clearedStage（见 SaveSystem）。
    /// </summary>
    public int endlessRiftBestStage = 0;
    /// <summary>
    /// 【2026-11-02 主人拍板】上一次主动重置进度的**周键**（yyyyWww，周一 0 点刷新）。
    /// 与本周键不同 = 本周还没重置过 → 可点重置钮。每周 1 次。
    /// </summary>
    public string endlessRiftResetWeekKey = "";
    /// <summary>
    /// 最近一次**真实进入**无限裂隙的日键 yyyyMMdd（UTC；只在 TryConsumeEnter 成功时写）。
    /// 虚拟排行榜的闲置衰减用它——不能拿 endlessRiftDayKey 顶替：那个每次存档都会被 EnsureDay
    /// 刷成今天，永远表现成「今天刚玩过」，排名就永远不会因几天没玩而回落。
    /// </summary>
    public string endlessRiftLastPlayDayKey = "";

    // === 跑酷（2026-11-09 拍板）===
    /// <summary>跑酷每日次数日键 yyyyMMdd（本地日 DayKeyUtil 口径），跨天清零 triesToday</summary>
    public string runDayKey = "";
    /// <summary>跑酷今日已用次数（进入扣 1，中途退出不退）</summary>
    public int runTriesToday = 0;
    /// <summary>跑酷今日广告加次（0/1，做进去但不开放）</summary>
    public int runAdBonusToday = 0;

    // === 活动副本（2026-10-23 拍板「活动副本一拆二」+ 2026-10-24 主人拍板：
    //     金币周一/三/六、徽记周二/四/日开放，每日各 2 次，每次 10 体力；规则见 ActivityDungeonRules）===
    /// <summary>金币副本每日次数日键 yyyyMMdd（本地日，2026-10-28 由 UTC 切本地），跨天清零 triesToday（照 endlessRift 口径）</summary>
    public string goldDungeonDayKey = "";
    /// <summary>金币副本今日已用进入次数（每天 2 次，见 ActivityDungeonRules.DAILY_TRIES）</summary>
    public int goldDungeonTriesToday = 0;
    /// <summary>徽记副本每日次数日键 yyyyMMdd（本地日，2026-10-28 由 UTC 切本地），跨天清零 triesToday（照 endlessRift 口径）</summary>
    public string badgeDungeonDayKey = "";
    /// <summary>徽记副本今日已用进入次数（每天 2 次，见 ActivityDungeonRules.DAILY_TRIES）</summary>
    public int badgeDungeonTriesToday = 0;
    /// <summary>卷轴副本每日次数日键 yyyyMMdd（本地日，2026-10-28 由 UTC 切本地），跨天清零 triesToday（2026-10-24 主人拍板：周五开放，照 endlessRift 口径）</summary>
    public string scrollDungeonDayKey = "";
    /// <summary>卷轴副本今日已用进入次数（每天 2 次，见 ActivityDungeonRules.DAILY_TRIES）</summary>
    public int scrollDungeonTriesToday = 0;
    /// <summary>礼物副本每日次数日键 yyyyMMdd（本地日，2026-10-28 由 UTC 切本地），跨天清零 triesToday（2026-10-26 主人拍板：周六开放，掉好感礼物）</summary>
    public string giftDungeonDayKey = "";
    /// <summary>礼物副本今日已用进入次数（每天 2 次，见 ActivityDungeonRules.DAILY_TRIES）</summary>
    public int giftDungeonTriesToday = 0;
    /// <summary>
    /// 活动副本已通关最高难度（2026-10-23 主人拍板「打通前一难度才开下一难度」）：
    /// -1 = 尚未通关任何难度（初级恒开放）；金币/徽记两本共用同一活动标签进度。
    /// </summary>
    public int activityDungeonClearedDiff = -1;

    // === 竞技场（2026-10-29）：机器人排行榜对战，规则见 ArenaRules ===
    /// <summary>竞技场每日次数日键 yyyyMMdd（本地日，照 endlessRift 口径），跨天清零次数并掷机器人积分漂移</summary>
    public string arenaDayKey = "";
    /// <summary>竞技场赛季键（2026-11-03 测试用改自然周：存本周周一 yyyyMMdd，周一 0 点跨周结算；字段名沿用旧月键名，旧档存过 yyyyMM 升级后首进按当前排名结一次奖重开）</summary>
    public string arenaMonthKey = "";
    /// <summary>今日已用挑战次数（每天 10 次 + 广告 2 次×每次 +2）</summary>
    public int arenaTriesToday = 0;
    /// <summary>今日已看广告次数（2026-11-11 主人拍板：每天最多 5 次，每次 +2 挑战次数）</summary>
    public int arenaAdViewsToday = 0;
    /// <summary>我的竞技场积分（战绩数值；换位制下排名由换位链决定，积分是累计战绩；输了会掉，0 分保护）</summary>
    public int arenaPoints = 0;
    /// <summary>当前连输次数（连输到保底目标后下一把必赢，见 ArenaRules.PityMin/Max）</summary>
    public int arenaLossStreak = 0;
    /// <summary>本轮保底目标（连输几次必赢，每次触发后重掷；≤0 = 未初始化，首次挑战时随机）</summary>
    public int arenaPityTarget = 0;
    /// <summary>当前连赢次数（连赢到熔断目标后下一把必输，防升太快，见 ArenaRules.WinCapMin/Max）</summary>
    public int arenaWinStreak = 0;
    /// <summary>本轮熔断目标（连赢几次必输，每次触发后重掷；≤0 = 未初始化，首次挑战时随机）</summary>
    public int arenaWinCapTarget = 0;
    /// <summary>
    /// 我的战力估计值（2026-10-29 主人拍板「玩家大概什么样的战力可以根据输赢情况进行调整」）：
    /// 开局按榜位曲线领先 3 名起步，赢 +5% / 输 -4% 自适应——打赢比自己战力高的对手胜率就往上走。
    /// ≤0 = 未初始化，首次挑战时按当前排名生成。
    /// </summary>
    public int arenaPlayerPower = 0;
    /// <summary>
    /// 换位链里玩家的位置（0=榜首 … 30=末位，2026-10-29 主人拍板改换位制）：
    /// arenaBots 列表顺序 = 榜单顺序，下标 &lt; arenaPlayerPos 的机器人在玩家上方。
    /// -1 = 尚未初始化（老档/新档第一次进竞技场时按积分插位，见 ArenaRules.EnsureLadder）。
    /// </summary>
    public int arenaPlayerPos = -1;
    /// <summary>竞技场积分分布/规则版本（对照 ArenaRules.DistVersion）：低于当前值时整榜重建、按积分重新插位（v2=曲线分布+吃分差，2026-10-29）。</summary>
    public int arenaDistVersion = 0;
    /// <summary>竞技场累计对战场次（不论胜负；驱动机器人分数天花板随游玩进度水涨船高，2026-10-30 20:10 主人拍板）。</summary>
    public int arenaBattlesTotal = 0;
    /// <summary>机器人分数上次「游玩中刷新」的 Unix 时间戳（0=未刷过，下次检查立即刷；间隔见 ArenaRules.BotRefreshSeconds）。</summary>
    public long arenaBotRefreshAt = 0;
    /// <summary>
    /// 竞技场「离线漂移」上次结算时间（Unix 秒；0/非法值回落到 lastSaveTime = 上次在线）。
    /// 只服务离线结算（ArenaLadderDrift），不参与赛季判定（赛季键仍是 arenaMonthKey）。
    /// </summary>
    public long arenaLadderSettleAt = 0;
    /// <summary>「赛季结算倒计时」信息框最近弹出键（5 分钟测试周期按赛季起始秒去重，月周期按 yyyyMMdd 去重；见 ArenaSeasonClock.ShouldPrompt）</summary>
    public string arenaSeasonHintDayKey = "";
    /// <summary>赛季结算横幅（跨月后第一次打开竞技场时展示一次后清空）</summary>
    public string arenaSeasonNotice = "";
    /// <summary>新赛季新手必赢剩余场次（赛季开始/首进竞技场置为 NewbieWinsPerSeason，每打一场 -1；2026-10-29 晚主人拍板「刚进来的玩家可以赢几次」）</summary>
    public int arenaFreshWinsLeft = 0;
    /// <summary>低积分保底剩余必赢场次（积分掉到 LowScorePityAt 及以下时置为 LowScorePityWins，赢一场 -1；2026-10-29 晚主人拍板「积分到多少让玩家赢几次」）</summary>
    public int arenaLowPityLeft = 0;
    /// <summary>【2026-11-16】竞技场「次数用完时指向看广告加号」引导是否已弹过（账号一次，清档归零）。</summary>
    public bool arenaAdHintShown = false;
    /// <summary>对战记录（新→旧，条数上限 ArenaRules.BattleRecordMax，超出裁尾；2026-10-29 晚主人拍板新增）</summary>
    public List<ArenaBattleRecord> arenaBattleRecords = new List<ArenaBattleRecord>();
    /// <summary>排行榜机器人名单（BotCount 个，JsonUtility 直接序列化，无需 HashSet 双写）</summary>
    public List<ArenaBotEntry> arenaBots = new List<ArenaBotEntry>();

    // === 竞技场商店（2026-11-16 主人拍板拆双积分：赛季分 arenaPoints 只管排名、每赛季清零；商店分 arenaShopPoints 跨赛季累计、不清零，商店只认后者）===
    /// <summary>竞技场商店点（2026-11-16 拆双积分新增）：跨赛季累计、不随赛季清零，商店唯一货币；赢一场 +WinBasePoints，输不扣；老档从 0 起步。</summary>
    public int arenaShopPoints = 0;
    /// <summary>弓购买记录：已购 = 模板 id（ArenaShopGoods.BowId，买断制一次性）；"" = 未购。
    /// 发放本体进 legacyEquipPool（冠军武器邮件口径），这里只记「买过」供货架变灰与出战换装判定。</summary>
    public string arenaShopBowId = "";
    /// <summary>商店周限计数周键（ArenaShopGoods.CurrentWeekKey，ISO 周一为起点），跨周自动清零恢复次数。</summary>
    public string arenaShopWeekKey = "";
    /// <summary>商品 id → 本周已购次数（金币包/徽记包周限用；JsonUtility 序列化，运行时按表扫读）</summary>
    public List<StringIntEntry> arenaShopWeekBuyEntries = new List<StringIntEntry>();

    /// <summary>邮件箱（资源溢出等）</summary>
    public List<MailEntry> mailInbox = new List<MailEntry>();
    /// <summary>【2026-11-25】欢迎信发放标记：存档级持久——领取并删除后也不再重发。
    /// 老档箱里已有欢迎信时由 MailSystem.EnsureWelcomeMail 补标记，不重复发放。</summary>
    public bool welcomeMailIssued;

    // === 天赋（List 持久化；运行时用 Dictionary）===
    public List<StringIntEntry> talentEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> talents = new Dictionary<string, int>();

    // === 传说武器 ===
    public List<StringIdEntry> unlockedLegendaryWeaponEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> unlockedLegendaryWeapons = new HashSet<string>();

    // === 玩家技能解锁（2026-09-15）===
    // 只记录「非章节途径」解锁的技能 id：天赋树 / 商店购买 / 成就奖励。
    // 章节解锁是动态判定（读 clearedChapterIds），不写进来，避免通关回退后状态不一致。
    public List<StringIdEntry> unlockedSkillEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> unlockedSkills = new HashSet<string>();

    // === 玩家上阵技能（2026-12-13 主人拍板）===
    // 角色页技能弹窗「上阵 / 取消」，最多 2 个，开新局时同步进战斗技能栏。
    // List 保序：[0] = 第一槽。唯一读写出口 = CarriedSkills（禁止别处直读本列表）。
    // carriedSkillsInited = 玩家动手过（上阵/取消过一次）；false 且列表空 = 从没配过，
    // 读的时候回填默认 heal_spring（治愈之泉，主人「默认带上加血技能」）。
    public List<StringIdEntry> carriedSkillEntries = new List<StringIdEntry>();
    [NonSerialized] public List<string> carriedSkills = new List<string>();
    public bool carriedSkillsInited = false;

    // === 商店每日限购（2026-09-15）===
    // 记「商品 id → 当天已买次数」，配合 shopPurchaseDay 跨天清零。
    // 没有限购的话，体力药水和金币袋会被无限搬空，通胀只是时间问题。
    public List<StringIntEntry> shopPurchaseEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> shopPurchases = new Dictionary<string, int>();
    /// <summary>yyyyMMdd，与今天不同则清空 shopPurchases。</summary>
    public string shopPurchaseDay = "";

    // === 技能碎片（2026-09-15）===
    // 「技能 id → 该技能碎片数」。史诗/传说技能靠攒碎片合成；
    // 抽卡抽到「已解锁」的技能也转成这里的碎片，让抽卡在后期仍有意义。
    public List<StringIntEntry> skillFragmentEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> skillFragments = new Dictionary<string, int>();

    // === 登录奖励（2026-09-15）===
    // 用一张 StringInt 表存所有标记，避免为几个 int 反复加字段：
    //   "days"   = 累计登录自然日数
    //   "cycle"  = 每日循环已领到第几个
    //   "s{N}"   = 新手第 N 天已领（1）
    public List<StringIntEntry> loginFlagEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> loginFlags = new Dictionary<string, int>();
    /// <summary>上次登录的 yyyyMMdd。</summary>
    public string loginLastDay = "";
    /// <summary>上次领取每日循环奖励的 yyyyMMdd。</summary>
    public string loginCycleDay = "";
    /// <summary>上次自动弹出每日登录面板的 yyyyMMdd；用于「一天最多自动弹一次」，避免回主界面反复弹。</summary>
    public string loginPopupShownDay = "";
    /// <summary>上次自动弹出「看广告领艾拉」面板的 yyyyMMdd；用于「关闭每日登录后当天首次弹一次」，避免反复弹。</summary>
    public string ellaPanelShownDay = "";

    // === 遗产装备 ===
    public List<EquipmentData> legacyEquipPool = new List<EquipmentData>();

    /// <summary>
    /// 【2026-12-16 主人拍板「引导走完剧情出师才算过」】引导战打赢时穿戴的装备先暂存这里，
    /// 不直接进 legacyEquipPool（随身仓库 / 进战注入的唯一数据源）。只有走到
    /// <c>StoryProgress.MarkTutorialDone()</c>（回城剧情 + 起名 + 职业三选一全部完成）才转入正池。
    /// 没出师就强退 → 装备停在暂存，角色页看不到、下局也不会注入 = 「引导没过不保留装备」。
    /// </summary>
    public List<EquipmentData> pendingTutorialEquip = new List<EquipmentData>();

    // === 城镇等级 ===
    public TownLevel townLevel = new TownLevel();

    /// <summary>公会等级（影响高级佣兵解锁等）</summary>
    public int guildLevel = 1;

    // === 佣兵 ===
    /// <summary>历史兼容 / 教程写入；出战以 hiredMercs 为准。图鉴走 seenMerc。</summary>
    public List<MercenaryData> permanentMercs = new List<MercenaryData>();
    /// <summary>本局临时雇佣（下本结束清空）</summary>
    public List<MercenaryData> hiredMercs = new List<MercenaryData>();
    /// <summary>上一趟出战佣兵 hireId（酒馆刷出互动句）。</summary>
    public List<string> lastRunMercHireIds = new List<string>();
    /// <summary>今日已招募次数（按日刷新键见 dailyMercRecruitDayKey）</summary>
    public int dailyMercRecruitUsed = 0;
    public string dailyMercRecruitDayKey = "";
    /// <summary>酒馆三选一候选日键（本地日历日，0 点刷新）</summary>
    public string mercOfferDayKey = "";
    /// <summary>上次真实刷新（手动免费/钻石）Unix 秒（UTC）；0 点自动重掷不写此字段（2026-11-03 起，避免日切重置 3 小时免费冷却）</summary>
    public long mercOfferRefreshUtc = 0;
    /// <summary>日切后需重抽候选</summary>
    public bool mercOfferDirty = true;
    /// <summary>
    /// 酒馆三选一当前批次（2026-10-19 主人拍板：招募候选只认 0 点和手动刷新，App 重启也不许换批）。
    /// 首掷/重掷后写回，冷启动弹窗先读这里恢复同一批。
    /// </summary>
    public List<MercenaryData> mercOffers = new List<MercenaryData>();
    // === 酒馆三选一「同一佣兵每次招募 +500」（2026-10-31 主人拍板）===
    /// <summary>
    /// 每个佣兵累计被招募（购买）的次数：hireId → 次数。
    /// 普通佣兵招募价 = 1000 + 500 × 此值（<see cref="MercHireSession.GoldCost"/>）。
    /// 旧存档没有该列表 = 全员 0 次，天然兼容；跨天/跨局都不清零（涨价是长期的）。
    /// </summary>
    public List<StringIntEntry> mercRecruitCountEntries = new List<StringIntEntry>();
    // === 酒馆三选一「钻石刷新」（2026-10-23 主人拍板：冷却中可花钻立即刷，每天 2 次，第 1 次 50 钻、第 2 次 100 钻）===
    /// <summary>当日钻石刷新次数（跨天清零，日键见 mercDiamondRefreshDayKey）</summary>
    public int mercDiamondRefreshUsed = 0;
    /// <summary>钻石刷新日键（本地日历日，0 点清零）</summary>
    public string mercDiamondRefreshDayKey = "";

    // === 玩家基础属性 ===
    /// <summary>玩家冒险者显示名（引导签名后设定）</summary>
    public string playerDisplayName = "";
    public bool playerNameChosen;
    /// <summary>玩家选择的头像号（2026-11-03 佣兵头像模式：1=玩家(player)，2~25=佣兵头像 H001~H024，
    /// 真源唯一出口 = <see cref="AvatarDefs.CurrentSlot"/>，默认玩家、随意切换不按佣兵解锁）。</summary>
    public int playerAvatar = 1;
    /// <summary>【2026-11-03 旧档迁移标记】false = playerAvatar 还是旧槽位语义（1~9，1=玩家图 2=H004…），
    /// AvatarDefs.CurrentSlot 读取时按 LegacySlotToAvatar 一次性换算并置 true。</summary>
    public bool avatarMercModeV2 = false;

    // === 玩家永久等级账本（2026-10-25 矫正：等级跨关卡/跨章累计，真源在存档）===
    // 【矫正原因】账本原挂 RunLoadout（局内），但 10-24 拍板「只要打完就清」后每关都是新局，
    // 等级每关归 1 → 永远升不了级。现迁存档；经验仍按主人拍板「完成一次关卡给一次」结算。
    /// <summary>玩家冒险者等级（1 起）。经验来源 = 完成关卡（LevelSystem.AddStageClearExp，主线/支线才给）</summary>
    public int playerLevel = 1;
    /// <summary>当前级已攒经验（攒满升级后扣掉本级门槛、余量结转）</summary>
    public int playerExp = 0;

    /// <summary>【2026-12-11 主人拍板「执照靠考，不靠等级」】冒险执照下标（0=F … 6=S）。
    /// 唯一写入点 = LicenceSystem.Pass（考核通过）；与 playerLevel 彻底解耦，旧档缺字段自然回落 0=F。</summary>
    public int playerLicence = 0;
    /// <summary>【2026-12-11】累计消耗钻石（执照考核进度条件统计真源；唯一累加点 = ResourceWallet.TrySpendDiamond）。</summary>
    public int licenceDiamondSpent = 0;
    /// <summary>【2026-12-11】累计观看激励视频成功条数（执照考核进度条件统计真源；唯一累加点 = AdGateway.TryWatch 成功回调）。</summary>
    public int licenceAdsWatched = 0;
    /// <summary>【2026-12-11】累计获得佣兵数（执照考核进度条件统计真源；唯一累加点 = UnlockMerc 新解锁时）。</summary>
    public int licenceMercsOwned = 0;

    public int playerStrength = 0;     // 额外力量（天赋/遗产加成）
    public int playerIntelligence = 0; // 额外智力
    public int playerAgility = 0;      // 额外敏捷
    public int playerVitality = 0;     // 额外体质

    // === 成就系统 ===
    public List<StringIntEntry> achievementProgressEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> achievementProgress = new Dictionary<string, int>();
    public List<StringIdEntry> completedAchievementEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> completedAchievements = new HashSet<string>();
    public int totalAchievementPoints = 0;
    public List<IntIdEntry> claimedMilestoneEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> claimedMilestoneIds = new HashSet<int>();

    /// <summary>战前选择的玩家技能 id（PlayerSkillDefs）</summary>
    public string selectedPlayerSkillId = "heal_spring";

    /// <summary>进战所选玩家职业（PlayerJobId）</summary>
    public int selectedPlayerJobId = 0;
    /// <summary>【2026-11-20 主人拍板】是否在起名后已亲手定过职业。
    /// false → 引导剧情起名后弹首次免费选职业；老档名字已选过的视为已定（见 TutorialDirector 的迁移兜底），
    /// 避免老玩家重进被弹。换职业不改这个标志（只写 selectedPlayerJobId）。</summary>
    public bool playerJobChosen = false;

    /// <summary>隐藏经验等级（不对玩家展示；驱动掉落权重）</summary>
    public int hiddenLevel = 1;
    /// <summary>当前隐藏等级内已积累经验</summary>
    public int hiddenExp = 0;

    /// <summary>佣兵主动技释放：0=手动，1=自动（强制自动，UI 已隐藏）</summary>
    public int mercSkillCastMode = 1;

    /// <summary>佣兵技能 ID 规范版本。&lt; 202609 为旧号：SK004=狂怒 / SK011=治愈 / SK012=自愈。</summary>
    public int mercSkillCanonVersion = 0;

    public bool openingIntroPlayed;
    public bool tutorialIntroDone;
    public bool tutorialBattleCleared;
    public bool tutorialOutroPending;
    public bool tutorialDone;
    public bool chapter1IntroDone;
    public bool chapter1ChoiceDone;
    public List<NpcBondEntry> npcBonds = new List<NpcBondEntry>();
    public List<StoryChoiceEntry> storyChoices = new List<StoryChoiceEntry>();

    // —— 叙事 V2.0 ——
    /// <summary>第 7 章转折点：0=未选，1=A，2=B，3=C。同一周目不可更改。</summary>
    public int endingChoice = 0;

    // —— 终章追查线（2026-10-23 主人拍板「最后一关后剧情二选一，选完再出几关进完整剧情」）——
    /// <summary>主线最后一关通关后的分支选择：0=未选，1=回家（本周目收束，不出追查关），2=追查真相（冒险页解锁 2 个追查关）。
    /// 记一次就不改（幂等只记首次），NG+ 重打终关不重播选择。</summary>
    public int postFinalChoice = 0;
    /// <summary>追查关通关集合（关号 1..2，见 FinaleDefs；一次性打完锁，照支线岛口径）。</summary>
    public List<IntIdEntry> finaleClearedEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> finaleClearedIds = new HashSet<int>();
    /// <summary>完整揭底剧情已播（追查第 2 关打完播一次，防重播）。</summary>
    public bool finaleStoryPlayed = false;
    /// <summary>【2026-11-02 主人拍板】试炼场解锁提示已弹：显示关卡 2-5 通关后第一次进冒险页 toast 一次，记档防重弹。</summary>
    public bool arenaUnlockToastShown = false;
    /// <summary>【2026-12-27】功能解锁试用包已发位（位定义见 <see cref="FeatureTrialDefs.Bit*"/>）。
    /// JsonUtility 老档缺省 0 → 载入时按「已解锁但未领」一次性补发，幂等不重复。</summary>
    public int featureTrialMask = 0;
    /// <summary>【2026-11-09】首次「可升星」箭头气泡已弹（酒馆图标上方，账号全局一次，记档防重弹）。</summary>
    public bool mercStarReadyHintShown = false;
    /// <summary>
    /// 【2026-12-13 主人拍板】待玩家**手动上阵**的佣兵 hireId（空 = 无）。
    /// 每日登录 D1 塔克首次领取只落这个标记、**不自动进队列**（EnsurePoolFilled 会跳过它），
    /// 玩家在佣兵队列里点「上阵」（AddToDrawPool / SwapInDrawPool 成功）才清空。
    /// 老档新字段默认空串，等价「无待上阵」，零兼容分支。
    /// </summary>
    public string pendingEnlistHireId = "";
    /// <summary>
    /// 【2026-12-15 主人拍板】通关第 8 关开启酒馆三选一时，欠玩家一次「免费三选一」。
    /// 唯一写入点 = 通关第 8 关首通（BattleManager.StagePortal）；唯一消费点 = MercenaryRecruitPopupUI
    /// 免费抽取成功后清标记。老档新字段默认 false，等价「没有待抽」，零兼容分支。
    /// </summary>
    public bool pendingFreeMercRecruit = false;
    /// <summary>【2026-11-16 主人需求】「可以去酒馆换佣兵上阵」箭头气泡已弹（账号全局一次，记档防重弹）。</summary>
    public bool mercSwapHintTavernShown = false;
    /// <summary>【2026-11-16 主人需求】佣兵队列里「点击替换可以把谁换下来」箭头气泡已弹（账号全局一次，记档防重弹）。</summary>
    public bool mercSwapHintCardShown = false;
    /// <summary>【2026-11-16 主人需求】酒馆页「点这里进佣兵队列／换人上阵」箭头气泡已弹（账号全局一次，记档防重弹）。</summary>
    public bool mercSwapHintQueueShown = false;
    /// <summary>【2026-11-16 主人需求】佣兵详情弹窗「点这里替换上阵」箭头气泡已弹（账号全局一次，记档防重弹）。</summary>
    public bool mercSwapHintReplaceShown = false;
    /// <summary>【2026-11-09】首次点进无限裂隙的玩法说明已弹（账号全局一次，记档防重弹）。</summary>
    public bool endlessRiftIntroShown = false;
    /// <summary>
    /// 战前剧情「看过即不重播」位标记（2026-10-19 主人拍板）：bit0=第1章 … bit7=第8章。
    /// 每章战前剧情开播过一次就置位，之后进关不再重播（治「每次进都卡剧情」）。
    /// </summary>
    public int preStorySeenMask = 0;
    public List<StringIdEntry> seenClueEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> seenClueIds = new HashSet<string>();
    public List<StringIdEntry> seenEndingEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> seenEndingIds = new HashSet<string>();
    /// <summary>乱入/救场类剧情已看集合（2026-11-20 批次4 T8 存档级一次性）：key = 事件 id（EV01…）。</summary>
    public List<StringIdEntry> intruderStorySeenEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> intruderStorySeenKeys = new HashSet<string>();

    /// <summary>该乱入/救场剧情是否已看过（key=eventId；老档无记录 = 未看，兼容）。</summary>
    public bool HasIntruderStorySeen(string key)
        => !string.IsNullOrEmpty(key) && intruderStorySeenKeys != null && intruderStorySeenKeys.Contains(key);

    /// <summary>标记该乱入/救场剧情已看过（开播即记，跳过也算看过；防多周目重播同一段）。</summary>
    public void MarkIntruderStorySeen(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        intruderStorySeenKeys ??= new HashSet<string>();
        intruderStorySeenKeys.Add(key);
    }
    /// <summary>酒馆靠窗座位的累计查看次数，第 5 次发放线索页 C26。</summary>
    public int tavernSeatViewCount = 0;

    // === 章节进度 ===
    public int maxUnlockedChapter = 1; // 最大解锁章节（兼容字段；权威来源是 ChapterRouteTable.AvailableChapters）

    /// <summary>
    /// 【2026-10-31 B2 落地】每篇已通关的大关数（下标 = 篇号-1，值 = 已通关大关数 0..GrandCountOf(篇)）。
    /// 真源是这里 + clearedStages（关级），<see cref="CurrentGrand"/> 由两者推出。
    /// 【2026-11-05】**纯显示缓存**（行为判据一律不读，见 <see cref="GrandClearedCount"/>）：
    /// 启动时按真源 clearedStages 整体重算后落值（见 MigrateGrandProgress），不做任何老档补记。
    /// JsonUtility 不能序列化 Dictionary，故用 List&lt;int&gt; 定长 8。
    /// </summary>
    public List<int> grandProgress = new List<int>();

    /// <summary>该篇已通关大关数（钳到 0..GrandCountOf）。</summary>
    public int GrandClearedCount(int chapter)
    {
        if (chapter <= 0) return 0;
        // 【2026-11-05 主人拍板】grandProgress 降级为**纯显示缓存**：每次读都从真源 clearedStages 重算，
        // 绝不把 grandProgress 里的旧值当行为判据（旧迁移/跳关/历史 bug 都可能把它写脏）。
        return DerivedGrandProgressFromClearedStages(chapter);
    }

    /// <summary>该篇当前应打第几座大关（1 起；整篇已通关 → 回 1，重打从第一座开始）。</summary>
    public int CurrentGrand(int chapter)
    {
        int total = ActProgressionDefs.GrandCountOf(chapter);
        int cleared = GrandClearedCount(chapter);
        if (total > 0 && cleared >= total) return 1;   // 整篇通关 → 重打从第 1 座（与旧「整章通关重打从 1-1」同口径）
        return ClampInt(cleared + 1, 1, total < 1 ? 1 : total);
    }

    /// <summary>标记该篇某座大关已通关（幂等，取最大值，不回退）。</summary>
    public void MarkGrandCleared(int chapter, int grand)
    {
        if (chapter <= 0 || grand <= 0) return;
        EnsureGrandProgress();
        int i = chapter - 1;
        if (i < 0 || i >= grandProgress.Count) return;
        int total = ActProgressionDefs.GrandCountOf(chapter);
        int v = ClampInt(grand, 0, total);
        if (v <= grandProgress[i]) return;
        grandProgress[i] = v;
    }

    /// <summary>该篇小关总数（= ActProgressionDefs.StageCountOf，进度/UI 共用）。</summary>
    public int ChapterSubTotal(int chapter) => ActProgressionDefs.StageCountOf(ClampInt(chapter, 1, ActProgressionDefs.ActCount));

    /// <summary>本文件不引 UnityEngine，整数钳制自带一个（避免为一个 Mathf 拉整包依赖）。</summary>
    static int ClampInt(int v, int min, int max)
    {
        if (v < min) return min;
        if (v > max) return max;
        return v;
    }

    /// <summary>补齐 grandProgress 到 8 项（老档/新档统一入口，幂等）。</summary>
    public void EnsureGrandProgress()
    {
        grandProgress ??= new List<int>();
        while (grandProgress.Count < ActProgressionDefs.ActCount) grandProgress.Add(0);
    }

    // === 词条怪首次登场提示已读（2026-11-03 主人拍板，读写只走这两个出口）===
    /// <summary>该表定词条怪的左缘提示弹窗是否已看过并确认（看过 → 永久不再提示）。</summary>
    public bool HasSeenAffixMonster(string monsterId)
    {
        if (string.IsNullOrEmpty(monsterId)) return false;
        seenAffixMonsterIds ??= new HashSet<string>();
        return seenAffixMonsterIds.Contains(monsterId);
    }

    /// <summary>标记该词条怪提示已读（幂等；落盘由调用方随后 SaveSystem.Instance.Save() 负责）。</summary>
    public void MarkAffixMonsterSeen(string monsterId)
    {
        if (string.IsNullOrEmpty(monsterId)) return;
        seenAffixMonsterIds ??= new HashSet<string>();
        if (!seenAffixMonsterIds.Add(monsterId)) return;
        seenAffixMonsterEntries ??= new List<StringIdEntry>();
        seenAffixMonsterEntries.Add(new StringIdEntry { id = monsterId });
    }

    // === 词条种类首次登场提示已读（2026-11-12 主人拍板：已读粒度从怪物 id 改为词条种类；旧字段保留不删、旧存档已读记录不迁移）===
    /// <summary>该词条种类的左缘提示弹窗是否已看过（看过 -> 所有带该词条的怪都不再提示）。</summary>
    public bool HasSeenAffixKind(MonsterAffixId id)
    {
        seenAffixKinds ??= new HashSet<string>();
        return seenAffixKinds.Contains(id.ToString());
    }

    /// <summary>标记该词条种类提示已读（幂等；落盘由调用方随后 SaveSystem.Instance.Save() 负责）。</summary>
    public void MarkAffixKindSeen(MonsterAffixId id)
    {
        string key = id.ToString();
        seenAffixKinds ??= new HashSet<string>();
        if (!seenAffixKinds.Add(key)) return;
        seenAffixKindEntries ??= new List<StringIdEntry>();
        seenAffixKindEntries.Add(new StringIdEntry { id = key });
    }

    /// <summary>章节通关次数列表（用于渐进式怪物解锁）。
    /// ⚠️【2026-11-05】B2 起语义是「大关通关次数」（每通一座大关 Boss +1），**不等于整篇通关**，
    /// 任何解锁 / 进度判定禁止再读本字段（误标来源已彻底删除）。</summary>
    public List<ChapterClearCountEntry> chapterClearCounts = new List<ChapterClearCountEntry>();

    /// <summary>【12-05】格子地图探索度条目（小游戏端无格子地图，本字段仅随存档结构保留，恒空）。</summary>
    public List<ChapterGridExploreEntry> chapterGridExplore = new List<ChapterGridExploreEntry>();

    // ============================================================
    // 【2026-11-05 主人拍板「两套集合彻底拆分」】章节进度双集合
    //   ① 已解锁章节（unlocked）：准入 / 展示唯一判据；一旦写入**永久保留、绝不回退**。
    //   ② 真通关章节（truly cleared）：进度推进唯一判据；**整篇小关全部通关才算**，真源 = clearedStages。
    // 字段名沿用 clearedChapterEntries（历史命名，不随语义改名）。
    // 读写入口只允许：IsChapterUnlocked / HasTrulyClearedChapter / MarkChapterCleared，
    // 禁止业务代码裸碰集合或自行判「通关」。
    // 【2026-11-05】老档不再兼容：启动只按落盘镜像重建集合，不补写、不重算（存档可弃）。
    // ============================================================

    /// <summary>① 已解锁章节（准入 / 展示用；一旦写入永久保留）。
    /// 读写只走 <see cref="IsChapterUnlocked"/> / <see cref="MarkChapterCleared"/>。</summary>
    public List<IntIdEntry> clearedChapterEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> clearedChapterIds = new HashSet<int>();

    /// <summary>② 真通关章节（进度推进用；整篇小关全清才算，只增不减）。</summary>
    public List<IntIdEntry> trulyClearedChapterEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> trulyClearedChapterIds = new HashSet<int>();
    /// <summary>
    /// 【2026-10-24 主人拍板「上一章该难度没通，下一章该难度灰锁」】按难度记章节通关。
    /// key 格式 "章_难度"（如 "3_1" = 第 3 章在困难难度下通关）；读写只走
    /// <see cref="MarkChapterClearedAtDiff"/> / <see cref="HasClearedChapterAtDiff"/>，不裸碰集合。
    /// 普通(0)难度不记——普通推进沿用 clearedChapterIds / ChapterRouteTable 旧口径。
    /// </summary>
    public List<StringIdEntry> clearedChapterDiffEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> clearedChapterDiffKeys = new HashSet<string>();
    /// <summary>
    /// 【2026-11-05 难度定位收窄为纯关卡玩法】困难/噩梦的**关卡真源**：键 "难度_篇_篇内小关0基"（如 "1_2_0" = 困难 11-1）。
    /// 普通难度仍用 <see cref="clearedStages"/>，两套**互不写入**——难度只改自身进度，普通一行不变。
    /// </summary>
    public List<StringIdEntry> clearedStageDiffEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> clearedStageDiffKeys = new HashSet<string>();
    /// <summary>
    /// 是否在困难（或更高）难度下通关过第 8 章。2026-09-17：**噩梦难度的唯一解锁条件**。
    /// 由 <see cref="MarkChapterClearedAtDiff(int, int)"/> 在困难/噩梦通关第 8 章时置 true。
    /// 旧存档默认 false —— 已通关的玩家重打一次困难第 8 章即可开启噩梦。
    /// </summary>
    public bool hardCleared = false;
    /// <summary>
    /// 本周目支线：0 = 未派定。【2026-10-26 曾拍板「第一章可以出现支线」】当时口径为引导完成后随机派定第一条；
    /// 【2026-10-29 改回】派定门槛改回「通关第 1 章（第一大关）后」（见 ChapterRouteTable.EnsureForkRoll），洗牌袋只掷未通关过的。
    /// 通关第 8 章后归零，下一周目第 1 章通关后再派。
    /// </summary>
    public int chosenBranch = 0;
    /// <summary>本周目第一次派定的支线岛 id（1..8，0=未派；冒险页支线岛1 显示它）。
    /// 【2026-10-23 合并方案】语义从「支线章号 2/3/4」改为「支线岛 id」，掷点见 ChapterRouteTable.EnsureForkRoll。</summary>
    public int branchRoll1 = 0;
    /// <summary>本周目第二次派定的支线岛 id（0=未派；非 0 = 岛1 已通关、岛2 亮起）。</summary>
    public int branchRoll2 = 0;
    /// <summary>已通关支线岛集合（权威，跨周目持久 = 「一次性打完锁」；岛 id 见 SideIslandDefs）。
    /// 【2026-10-23 合并方案】8 岛全通后由 EnsureForkRoll 洗牌袋重置，开启新一轮。</summary>
    public List<IntIdEntry> clearedSideIslandEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> clearedSideIslandIds = new HashSet<int>();
    /// <summary>是否曾经 8 岛全通过（N3/N4 叙事周目分流判据，2026-10-23 主人拍板「8岛全通」）。
    /// 跨洗牌轮持久：ResetSideIslandClears 清通关记录但**不清**这个标志——「曾经全通」是事实，不随新一轮消失。</summary>
    public bool hasClearedAllSideIslands = false;
    /// <summary>已播过「支线岛情报指引」对话的岛集合（2026-10-26 主人拍板「第一章可以出现支线并弹佣兵信息指引」）。
    /// 每岛每次洗牌轮只播一次：ResetSideIslandClears 清空，新一轮重新播。</summary>
    public List<IntIdEntry> sideIslandGuideEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> sideIslandGuideIds = new HashSet<int>();

    // === 冒险日志图鉴 ===
    public List<StringIdEntry> seenMonsterEntries = new List<StringIdEntry>();
    public List<StringIdEntry> viewedMonsterEntries = new List<StringIdEntry>();
    public List<StringIdEntry> seenMercEntries = new List<StringIdEntry>();
    public List<StringIdEntry> viewedMercEntries = new List<StringIdEntry>();
    /// <summary>已在酒馆解锁的佣兵（HireId）—— 只有解锁的才会进战斗内「佣兵三选一」随机池</summary>
    public List<StringIdEntry> unlockedMercEntries = new List<StringIdEntry>();
    /// <summary>
    /// 【2026-10-20 主人拍板】佣兵获得顺序（HireId，只追加不删）：列表下标即获得先后（越早越靠前），
    /// 给酒馆雇佣队列 / 已拥有列表的「稀有度 → 获得时间」双重排序当第二排序键。
    /// 旧档没有记录的佣兵查不到键，排序时按花名册表序垫底，不影响老档。
    /// </summary>
    public List<StringIdEntry> mercUnlockOrder = new List<StringIdEntry>();
    /// <summary>【2026-10-13 主人拍板】佣兵抽奖池（HireId）：战斗内招募只从池子里的出。格子制，见 <see cref="DrawPoolMaxSlots"/>。</summary>
    public List<StringIdEntry> mercDrawPoolEntries = new List<StringIdEntry>();
    // === 佣兵信任（2026-10-26 主人拍板「信任交流」，设计文档见 Docs/信任交流系统_玩法设计与工作量评估_2026-10-26.md）===
    /// <summary>佣兵信任（hireId → 值）：每日对话/酒馆闲话图标积累；满级解锁专属双人关（二期施工）。</summary>
    public List<StringIntEntry> mercTrustEntries = new List<StringIntEntry>();
    /// <summary>酒馆闲话图标：上次使用日期（yyyyMMdd）与今日已用次数（每日 3 次，跨天重置）。</summary>
    public int tavernGossipDay = 0;
    public int tavernGossipUsed = 0;
    /// <summary>【2026-10-31 主人拍板「闲聊文案按情节/次数变，不要总是两句」】闲话累计回数（跨天不清零）：
    /// 老板娘招呼/正句按它轮换，见 TavernLore.InnkeeperGreeting / InnkeeperLine。</summary>
    public int tavernGossipCount = 0;
    /// <summary>初期开放的抽奖池格数（总容量 3，见 <see cref="DrawPoolMaxSlots"/>；开放进度见 <see cref="DrawPoolSlots"/>）。</summary>
    public const int DrawPoolDefaultSlots = 3;
    /// <summary>抽奖池总容量（2026-12-12 主人拍板「砍到 3 固定」：第 4/5 格解锁作废，恒 3 格）。</summary>
    public const int DrawPoolMaxSlots = 3;
    [NonSerialized] public HashSet<string> seenMonsterIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> viewedMonsterIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> seenMercIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> viewedMercIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> unlockedMercIds = new HashSet<string>();
    /// <summary>【2026-10-20 主人拍板】雇佣队列改为保序 List：玩家上架顺序即存储顺序，不再按稀有度重排。</summary>
    [NonSerialized] public List<string> mercDrawPool = new List<string>();
    /// <summary>【2026-10-26 主人拍板「信任交流」】信任运行时字典（mercTrustEntries 的内存态，旧档无记录 = 全员 0）。</summary>
    [NonSerialized] public Dictionary<string, int> mercTrust = new Dictionary<string, int>();

    // === 佣兵好感（2026-10-26 主人拍板「佣兵好感界面」，预制体 Resources/Prefabs/Town/佣兵好感.prefab）===
    // 好感值本体复用 mercTrust（与酒馆闲话 +1 同一套好感成长，单一出口 AddMercTrust）；
    // 本节只存好感界面自己的三样状态：每日对话槽、好感礼物仓、羁绊地图通关名单。
    /// <summary>对话槽位日键 yyyyMMdd，跨天清空 favorTalkedToday（本地日历日，0 点刷新）。</summary>
    public string favorTalkDayKey = "";
    /// <summary>今日已用对话槽，id = "H001:0"（hireId:槽位下标 0..2；每佣兵每槽每天 1 次，跨天清空）。</summary>
    public List<StringIdEntry> favorTalkedEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> favorTalkedToday = new HashSet<string>();
    /// <summary>
    /// 好感礼物仓：gift_id → 持有数（礼物表见 MercFavorDefs.Gifts）。
    /// 获取来源（2026-10-26 主人拍板，两处，发放都走 AddFavorGift）：
    /// ① 每日对话聊完回礼（MercFavorSystem.GrantRandomGift，每名佣兵 3 次聊完随机 1 个）；
    /// ② 礼物副本通关掉落（MercGrowInventory.GrantGiftDungeonDrops，普通 ×2 / 困难 ×3 / 噩梦 ×4）。
    /// </summary>
    public List<StringIntEntry> favorGiftEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> favorGifts = new Dictionary<string, int>();
    /// <summary>已通关羁绊地图的佣兵（hireId 集合，一次性；二期接专属双人关后写入）。</summary>
    public List<StringIdEntry> favorBondClearedEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> favorBondClearedIds = new HashSet<string>();

    public List<StringIdEntry> claimedCodexRewardEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> claimedCodexRewardIds = new HashSet<string>();

    /// <summary>已击败过的怪物图鉴 id（完整描述档）</summary>
    public List<StringIdEntry> defeatedMonsterEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> defeatedMonsterIds = new HashSet<string>();

    // === 冒险日志里程（收集驱动，与战斗成就点数分离）===
    public int logMileagePoints = 0;
    /// <summary>【2026-10-20 主人拍板】累计获得点数（等级唯一依据）。
    /// logMileagePoints 是可消费钱包，商店花钱只扣它不扣这里，消费不掉级。
    /// 老存档迁移：加载时取 Max(旧值, 当前钱包) 兜底。</summary>
    public int logMileageTotalEarned = 0;
    /// <summary>
    /// 里程商店「暮火之杖」当前升阶档位：0=未购买，1=白(普通)，2=绿(优秀)，3=蓝(稀有)，4=橙(传奇)。
    /// 2026-11-29 主人拍板改为「购买同一把武器逐档升阶」，档位是本字段唯一真源；
    /// 老存档迁移就在本类 SyncRuntimeFromLists（已领稀有杖 → 档位 3，不倒退）。
    /// </summary>
    public int staffUpgradeTier = 0;
    /// <summary>里程商店「钢骨盾」当前进化档位，口径同 staffUpgradeTier（0 未买 / 1 白 / 2 绿 / 3 蓝 / 4 橙）。</summary>
    public int shieldUpgradeTier = 0;
    /// <summary>里程商店「猎手长弓」当前进化档位，口径同 staffUpgradeTier。</summary>
    public int bowUpgradeTier = 0;
    public List<IntIdEntry> claimedLogMileageLevelEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<int> claimedLogMileageLevels = new HashSet<int>();
    public List<StringIdEntry> logMileageGrantEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> logMileageGrantedKeys = new HashSet<string>();
    /// <summary>里程称号等占位（Lv6）</summary>
    public string logMileageTitleId = "";

    /// <summary>
    /// 【2026-10-31 主人拍板「称号自动上头顶」】当前展示的称号 id（空 = 没称号）。
    /// <para>唯一写入方 = <see cref="TitleSystem"/>：规则「稀有度最高优先，同级取最新」，
    /// 战斗形象头顶由 <see cref="PlayerTitleHud"/> 按稀有度上色显示这一个。
    /// 解锁集合仍是 <see cref="unlockedTitleIds"/>（含老档里 A012 已发过的称号）。</para>
    /// </summary>
    public string activeTitleId = "";

    /// <summary>【2026-10-26 主人拍板「记忆上次替换的人物」】主界面看板当前人物：
    /// "player" 或佣兵 HireId；空 = 默认前台小姐。进主界面时按它恢复看板与气泡台词池。</summary>
    public string lastBoardCharacterId = "";

    public List<StringIdEntry> unlockedWorldEntries = new List<StringIdEntry>();
    public List<StringIdEntry> completedMainEntries = new List<StringIdEntry>();
    public List<StringIdEntry> completedSideEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> unlockedWorldIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> completedMainIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> completedSideIds = new HashSet<string>();

    /// <summary>日志碎片数量（二期合成）</summary>
    public List<StringIntEntry> logFragmentEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> logFragments = new Dictionary<string, int>();

    // === 天赋石里程碑发放（2026-09-19）===
    // 已首次通关的关卡 key（格式 chapter_stageIndex，如 3_7）。重复通关不再发石。
    // 用 List<StringIdEntry> 做可序列化镜像（JsonUtility 不支持 HashSet）。
    [NonSerialized] public HashSet<string> clearedStages = new HashSet<string>();
    public List<StringIdEntry> clearedStageEntries = new List<StringIdEntry>();

    // === 主线宝箱领取记录（2026-10-23 主人拍板：首通钻改到宝箱点击领取，结算不再自动发）===
    // 已领取宝箱奖励的关卡 key（格式同 clearedStages：chapter_stageIndex）。JsonUtility 镜像同款。
    [NonSerialized] public HashSet<string> chestClaimedStages = new HashSet<string>();
    public List<StringIdEntry> chestClaimedStageEntries = new List<StringIdEntry>();

    // === 词条怪首次登场提示已读记录（2026-11-03 主人拍板）===
    // key = monster_stats 表怪物 id（如 m2_03）。看过左缘提示弹窗并点「确认」后永久消失；
    // 没看过则每次进战斗该怪第一次出现时再提示（不强制观看）。
    [NonSerialized] public HashSet<string> seenAffixMonsterIds = new HashSet<string>();
    public List<StringIdEntry> seenAffixMonsterEntries = new List<StringIdEntry>();
    // === 词条种类首次登场提示已读记录（2026-11-12 主人拍板：已读粒度从怪物 id 改为词条种类）===
    // key = MonsterAffixId 枚举名字符串（如 "Bulwark"），与上面的怪物 id 集合完全隔离、互不影响。
    // 某种词条的弹窗看过一次后，所有带该词条的怪都不再弹图标（共 7 种词条）。
    // 旧字段 seenAffixMonsterIds / seenAffixMonsterEntries 保留不删、旧存档已读记录不迁移。
    [NonSerialized] public HashSet<string> seenAffixKinds = new HashSet<string>();
    public List<StringIdEntry> seenAffixKindEntries = new List<StringIdEntry>();

    // === 主线任务进度（2026-09-20 迁移：从 PlayerPrefs mq_v1_* 迁入云存档）===
    // 已完成集合：id = questId（如 C1_Q2）
    public List<StringIdEntry> mainQuestDoneEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> mainQuestDone = new HashSet<string>();
    // 计数：TalkNpc/WatchStory 完成时记 = need（一次性达成）
    public List<StringIntEntry> mainQuestCntEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mainQuestCnt = new Dictionary<string, int>();
    // 基线：RecruitMerc/UpgradeTalent 接任务时的快照（雇佣数 / 天赋石），progress = 当前 - 基线
    public List<StringIntEntry> mainQuestBaseEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mainQuestBase = new Dictionary<string, int>();

    // === 装备洗练（2026-12-11）===
    /// <summary>【已停用·2026-12-27 改按单件装备累加】旧「当日已洗练次数」字段，保留仅为老档兼容（不再读写）；
    /// 现行洗练次数记在装备自己的 EquipmentData.reforgeCount。</summary>
    public int reforgeUsedToday = 0;
    /// <summary>【已停用·2026-12-27】旧洗练次数日键，保留仅为老档兼容（不再读写）。</summary>
    public string reforgeDayKey = "";

    /// <summary>洗点次数（天赋系统只读，本文件只负责加字段）。</summary>
    public int respecCount = 0;
    /// <summary>背包已解锁行数，默认 3（与 GameConfig 默认值保持一致）。</summary>
    public int backpackRows = 3;

    /// <summary>
    /// 【2026-10-23 主人拍板】背包锁格钻石解锁：已用钻石单独解锁的格子索引集合。
    /// index = gridY * 该网格逻辑列数 + gridX（角色页 8 列网格 = gridY*8 + gridX），
    /// 判定唯一出口见 GameConfig.IsBackpackCellUnlocked。
    /// List&lt;int&gt; 是 JsonUtility 原生支持类型，不需要 entry 桥接；旧档为 null 视为空集。
    /// 独立于天赋：洗点不回收（格子解锁 = 行解锁 R_BAG OR 单格钻石解锁）。
    /// </summary>
    public List<int> backpackUnlockedCells;

    /// <summary>
    /// 【2026-12-24 主人拍板】角色页随身仓库「3 页 × 21 格严格逐格解锁」已解锁格数（连续前缀 N）。
    /// 全局序号 0..N-1 解锁，N..62 锁定；默认 14 = 第 1 页上 2 行免费。
    /// 判定 / 价格唯一出口见 GameConfig.GetHeroVaultUnlockedSlots / TryGetHeroVaultUnlockPrice。
    /// JsonUtility 老档缺字段默认 0 → 出口回退为 14；与背包行天赋 R_BAG、战斗背包完全解耦。
    /// </summary>
    public int heroVaultUnlockedSlots = 0;

    // === 新手引导进度（2026-09-21 从 PlayerPrefs 迁入云存档）===
    /// <summary>首次软引导游标：下一个要跑的步骤下标（= 已完成步骤数）；7 = FirstRunGuide.GuideStep.Done，已走完。</summary>
    public int guideStep = 0;
    /// <summary>首次引导是否已全部完成（旧版本只写这个标记，用于老存档补齐游标）。</summary>
    public bool guideDone = false;

    // === 每日任务「通关 3 关」保底天赋石（2026-09-19）===
    /// <summary>当日累计通关计数所绑定的日期键（yyyyMMdd）。</summary>
    public string dailyStageClearDayKey = "";
    public int dailyStageClearCount = 0;
    /// <summary>已领取「通关 3 关」5 石奖励的日期键（跨天后可再领）。</summary>
    public string dailyClearTaskClaimDayKey = "";
    // 2026-11-12 主人拍板：每日通关任务经验通关时只记待发、回城由 DailyTaskSystem.Settle 发放，避免与关卡经验在同一结算连算
    public int dailyClearExpPending = 0;
    // 2026-11-12 主人拍板：前期每关最多升 1 级；本次通关允许的最高等级 = 通关前等级+1，回城补发每日经验也要受它约束，下一关自动重设
    public int stageLevelUpCapLevel = 0;
    /// <summary>每日任务阈值：当日通关 3 关。</summary>
    public const int DAILY_CLEAR_TASK_NEED = 3;
    /// <summary>每日任务奖励：5 天赋石。</summary>
    public const int DAILY_CLEAR_TASK_EXP = 70;  // 2026-11-25 主人拍板「经验整体降一档」：120→70（档位 190→120、120→70、70→50、50→30；2026-11-05 曾按 6:2:2 预算从 50 抬到 120）

    // === 每日/周常任务计数（2026-10-29 扩编，主人拍板：金币/击杀/Boss/佣兵/升星）===
    public string dailyTaskDayKey = "";      // 日计数日期键（yyyyMMdd）
    public int dailyGoldGained = 0;          // 今日获取金币（ResourceWallet 金币收入，实到账）
    public int dailyKillNormal = 0;          // 今日击败小怪（非 Boss；精英也算小怪）
    public int dailyKillBoss = 0;            // 今日击杀 Boss
    public int dailyRecruitMerc = 0;         // 今日获取佣兵（新解锁，任何来源）
    public int dailyArenaBattle = 0;         // 今日竞技场对战场次（2026-10-30 新增；写入=ArenaRules.ResolveChallenge，打一场算一场不论胜负）
    public int dailyPetFeed = 0;             // 今日喂养宠物次数（2026-11-25 新增；写入=PetUI.Actions.TryFeed 成功扣费后）
    public int dailyTalentClick = 0;         // 今日点亮/升级天赋次数（2026-11-25 新增；写入=TalentSystem 两个成功入口，与 talentClickTotal 同步 +1）
    public int dailyMercStarUp = 0;          // 今日佣兵升星次数（2026-11-25 新增；原周常改日常限定日，写入=MercStarSystem.TryStarUp）
    public int dailyActivityClear = 0;       // 今日活动副本通关次数（2026-11-25 新增；写入=ActivityDungeonRules.MarkCleared 四本共同出口）
    public int dailyRiftClear = 0;           // 今日无限裂隙通关层数（2026-11-25 新增；写入=BattleManager.SettleEndlessStageClear）
    public int dailyMercTalk = 0;            // 今日佣兵闲聊次数（2026-11-25 新增；写入=MercFavorSystem.Talk 成功）
    public int weeklyTaskWeekKey = 0;        // 周计数键（本周周一 yyyyMMdd，周一刷新）【2026-10-29 修】原 string 与 WeekMondayKey() 的 int 返回对不上（CS0019/CS0029）；字段新增、尚无存档写过它，改类型零兼容风险
    public int weeklyMercStarUp = 0;         // 本周升星佣兵次数
    /// <summary>任务奖励已发放记录（键 = 任务id，值 = 领取日/周键 int；DailyTaskSystem 自动发奖防重复）。</summary>
    public List<StringIntEntry> taskRewardClaimEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> taskRewardClaimDay = new Dictionary<string, int>();

    // === 日志成就 A001–A015 ===
    public List<StringIdEntry> completedLogAchEntries = new List<StringIdEntry>();
    public List<StringIdEntry> claimedLogAchEntries = new List<StringIdEntry>();
    public List<StringIntEntry> logAchProgressEntries = new List<StringIntEntry>();
    [NonSerialized] public HashSet<string> completedLogAchIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> claimedLogAchIds = new HashSet<string>();
    [NonSerialized] public Dictionary<string, int> logAchProgress = new Dictionary<string, int>();
    public List<StringIdEntry> unlockedTitleEntries = new List<StringIdEntry>();
    public List<StringIdEntry> unlockedFrameEntries = new List<StringIdEntry>();
    public List<StringIdEntry> unlockedSkinEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> unlockedTitleIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> unlockedFrameIds = new HashSet<string>();
    [NonSerialized] public HashSet<string> unlockedSkinIds = new HashSet<string>();

    // === 任务奖励统一领取（完成后不自动发，在冒险日志点「可领取」才发）===
    // entries 为序列化真源、Ids 为运行时镜像；老档迁移时把已完成任务一律视为已领取防重复发奖。
    public List<StringIdEntry> claimedMainQuestEntries = new List<StringIdEntry>();
    public List<IntIdEntry> claimedSideIslandEntries = new List<IntIdEntry>();
    [NonSerialized] public HashSet<string> claimedMainQuestIds = new HashSet<string>();
    [NonSerialized] public HashSet<int> claimedSideIslandIds = new HashSet<int>();
    public bool questClaimMigrated = false;

    public int backpackExtraSlots = 0;
    public int staminaBonusMax = 0;
    /// <summary>第一章已通关最高难度：-1 未通关，0 普通，1 困难，2 噩梦</summary>
    public int ch1BestClearDifficulty = -1;

    // === 里程商店（三期）+ 旧档日志碎片合成记录（2026-11-13 下线，字段保留兼容旧档）===
    public List<StringIdEntry> craftedFragmentRecipeEntries = new List<StringIdEntry>();
    [NonSerialized] public HashSet<string> craftedFragmentRecipes = new HashSet<string>();
    public string mileageShopWeekKey = "";
    public List<StringIntEntry> mileageShopBuyEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mileageShopBought = new Dictionary<string, int>();
    /// <summary>每日传奇礼物（里程商店）：本地日键（yyyyMMdd）。跨天由 AdventureLogMileageShop.EnsureDayDaily 重置 bought。</summary>
    public string mileageDailyGiftDayKey = "";
    /// <summary>每日传奇礼物（里程商店）：今日是否已兑换（0/1，每日限量 1）。跨天清零。</summary>
    public int mileageDailyGiftBought = 0;
    public int mercScrollCommon = 0;
    public int mercScrollRare = 0;
    public int mercScrollLegendary = 0;

    // === 体力药水（2026-10-18 主人拍板：药水改道具入背包，背包里手动使用，使用时超出上限会提示浪费）===
    public int staminaPotions = 0;

    // === 佣兵养成道具（2026-09-18 新增：徽记 + 本命碎片）===
    // id 口径：徽记 "badge:{职业key}:{档位}"（如 badge:剑盾:传奇）；本命碎片 "frag:{hireId}"（如 frag:H001）
    // 【2026-10-22】本命碎片已改道背包道具（item_frag_{hireId}）；frag: 只剩旧存档存量，进城镇一次性迁移
    //（见 MercGrowInventory.MigrateLegacyFragmentsToBag，标记 = mercFragMigrated），徽记 badge: 照旧存这里。
    public List<StringIntEntry> mercGrowItemEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mercGrowItems = new Dictionary<string, int>();

    /// <summary>
    /// 【2026-10-22 施工单 T6】旧存档 frag:{hireId} 存量迁移标记：false = 还没迁过（首次进城镇执行一次），
    /// true = 已迁（防重复执行）。新档默认 false，首次进城镇跑一遍（无存量也置位）。
    /// </summary>
    public bool mercFragMigrated = false;

    /// <summary>【2026-11-30 主人拍板】局外星级 0~3 → 1~4 一次性迁移标记：false=老档待整体 +1，true=已迁。
    /// 新档 JsonUtility 缺字段默认 false → CreateFreshSave/FinalizeLoadedData 都走 SyncRuntimeFromLists，
    /// 空表迁完即置位，不会二次 +1。</summary>
    public bool mercOutStarV2Migrated = false;

    // === 佣兵局外升星（2026-10-22 施工单 T7）===
    // key = 花名册 HireId（H001…），value = 局外星 outStar（1~MaxOutStar=4，首次获得 1 星）。
    // 为什么按 hireId 存：已拥有的真源是 unlockedMercIds（hireId 集合），多数佣兵没有 MercenaryData
    // 实例可挂 outStar —— 键控字典才兜得住。局内 star（1~5）与 RunLoadout.MaxMercStar 一概不动。
    public List<StringIntEntry> mercOutStarEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mercOutStars = new Dictionary<string, int>();

    // === 城镇入口 · 大地图 V1（2026-11-22）===
    // 独立资源，不与主线货币互通（SLG 不产钻石、战功/石材/矿不换主线货币，见设计案红线）。
    public int slgMerit = 0;            // 战功
    public int slgOre = 0;              // 矿
    public int slgStones = 0;           // 石材
    public int slgFood = 0;             // 粮草
    /// <summary>初始粮草只发一次（老档缺字段=false → 首次进入补 SlgDefs.InitialFoodGrant，之后不再补）。</summary>
    public bool slgFoodGranted = false;
    // key = SlgDefs.PointDef.Id，value = 冷却到期 Unix 秒（<= 当前时间 = 可再派）
    public List<StringIntEntry> slgPointCdEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> slgPointCd = new Dictionary<string, int>();
    /// <summary>在途/待结算行军单（真实计时 + 广告加速；到达未结算的会持续保留，跨Session）。旧档兼容。</summary>
    public List<SlgMarchEntry> slgMarches = new List<SlgMarchEntry>();

    /// <summary>查佣兵局外星（hireId；没有记录 = 1 星 = 首次获得档）。【2026-11-30 主人拍板】</summary>
    public int GetMercOutStar(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 1;
        return mercOutStars != null && mercOutStars.TryGetValue(hireId, out int v) ? Math.Max(1, v) : 1;
    }

    /// <summary>写佣兵局外星（只落运行时字典；entries 由 SyncListsFromRuntime 在存档时镜像）。下限 1 星。</summary>
    public void SetMercOutStar(string hireId, int star)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercOutStars ??= new Dictionary<string, int>();
        mercOutStars[hireId] = Math.Max(1, star);
    }

    // === 佣兵等级（2026-11-26 主人拍板：<b>只在战斗内</b>，抽到同一个佣兵 +1 级）===
    // 涨级方式：局内三选一/抽奖再抽到「已在本局队伍」的佣兵 → 该佣兵等级 +1（MercLevelSystem）。
    // 为什么不走击杀经验：主人 11-26 拍板「打怪升级玩家会刷」；为什么不走局内升星：会与局外
    // MercStarSystem（★1~4）撞车。
    // 【彻底隔离】战斗外界面读 permanentMercs.level（招募随机 1~10 那套），两边互不读写：
    // 本字典<b>不镜像</b> permanentMercs，无记录也不回落它（无记录 = Lv1）。
    // key = 花名册 HireId（H001…），与 mercOutStars 同口径（已拥有真源 unlockedMercIds，多数佣兵没有实例）。
    // 旧存档无此列表 → 空字典 = 全员 Lv1，不需要迁移。
    public List<StringIntEntry> mercLevelEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mercLevels = new Dictionary<string, int>();

    /// <summary>查佣兵等级原值（hireId；无记录返回 0 = 从没写过，调用方按 Lv1 处理）。</summary>
    public int GetMercLevelRaw(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        return mercLevels != null && mercLevels.TryGetValue(hireId, out int v) ? v : 0;
    }

    /// <summary>写佣兵等级（只落运行时字典；entries 由 SyncListsFromRuntime 在存档时镜像）。</summary>
    public void SetMercLevel(string hireId, int level)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercLevels ??= new Dictionary<string, int>();
        mercLevels[hireId] = Math.Max(1, level);
    }

    // === 佣兵战斗经验（2026-11-28 主人拍板：打怪得经验、经验满升级，抽卡升级卡改为给经验）===
    // 与 mercLevels 同一套隔离口径：key = 花名册 HireId（H001…），战斗内涨、存本存档；
    // 战斗外界面一律不读（局外仍读 permanentMercs.level）。
    // 存的是「当前等级内已攒经验」：升级时由 MercLevelSystem.AddExp 扣掉所需值、余量滚存。
    // 旧存档无此列表 → 空字典 = 全员 0 经验，不需要迁移。
    public List<StringIntEntry> mercExpEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> mercExp = new Dictionary<string, int>();

    /// <summary>查佣兵当前级内经验（hireId；无记录返回 0）。</summary>
    public int GetMercExpRaw(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        return mercExp != null && mercExp.TryGetValue(hireId, out int v) ? v : 0;
    }

    /// <summary>写佣兵当前级内经验（只落运行时字典；entries 由 SyncListsFromRuntime 镜像）。</summary>
    public void SetMercExp(string hireId, int exp)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercExp ??= new Dictionary<string, int>();
        mercExp[hireId] = Math.Max(0, exp);
    }

    // === 佣兵升阶 / 局外养成等级（2026-10-23 施工单 T3，与升星 mercOutStars 两套并行系统互不干扰）===
    // key = 花名册 HireId（H001…）。没有记录 = Lv1 无加成（旧存档兼容）。
    // 养成消耗只有金币 + 职业徽记【2026-10-23 主人拍板 C1=A】，本条目不含任何碎片字段。
    public List<MercGrowEntry> mercGrowEntries = new List<MercGrowEntry>();
    [NonSerialized] public Dictionary<string, MercGrowEntry> mercGrow = new Dictionary<string, MercGrowEntry>();

    /// <summary>查佣兵养成记录（hireId；没有记录返回 null，调用方按 Lv1 无加成处理，旧存档兼容）。</summary>
    public MercGrowEntry GetMercGrow(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return null;
        return mercGrow != null && mercGrow.TryGetValue(hireId, out var e) ? e : null;
    }

    // === 城镇背包道具（2026-10-21 新增：战斗局内获得的道具，出战斗结算时从局内背包转入这里，角色页可见）===
    // key = item_defs.csv 的道具 id（如 item_potion_hp），value = 持有数量
    public List<StringIntEntry> townBagItemEntries = new List<StringIntEntry>();
    [NonSerialized] public Dictionary<string, int> townBagItems = new Dictionary<string, int>();

    // === 重生护符（2026-10-21 新增）：佣兵阵亡时点击其变灰头像消耗 1 枚原地复活 ===
    // 获取来源只有战斗内关卡商店（50% 概率上架）；治疗药水已随本需求移除，护符接替「战斗内救急资源」生态位。
    public int reviveCharms = 0;

    /// <summary>城镇背包道具持有数（townBagItems 统一读口，拿不到返回 0）。</summary>
    public int TownBagCount(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0;
        return townBagItems != null && townBagItems.TryGetValue(id, out int n) ? n : 0;
    }

    /// <summary>加城镇道具。不自动存档、不弹 toast——由各发放口自行决定（参照 MoveItemsToTownBag 的口径）。</summary>
    public void TownBagAdd(string id, int n)
    {
        if (string.IsNullOrEmpty(id) || n <= 0) return;
        townBagItems ??= new Dictionary<string, int>();
        townBagItems.TryGetValue(id, out int cur);
        townBagItems[id] = cur + n;
    }

    /// <summary>扣城镇道具；不够扣返回 false 且不动数据。</summary>
    public bool TownBagTryConsume(string id, int n)
    {
        if (string.IsNullOrEmpty(id) || n <= 0) return false;
        if (townBagItems == null || !townBagItems.TryGetValue(id, out int cur) || cur < n) return false;
        townBagItems[id] = cur - n;
        return true;
    }

    // === 时间戳 ===
    public long lastSaveTime = 0;

    /// <summary>JsonUtility 反序列化后调用：List → 运行时 Dictionary/HashSet。</summary>
    public void SyncRuntimeFromLists()
    {
        talentEntries ??= new List<StringIntEntry>();
        unlockedLegendaryWeaponEntries ??= new List<StringIdEntry>();
        unlockedSkillEntries ??= new List<StringIdEntry>();
        shopPurchaseEntries ??= new List<StringIntEntry>();
        skillFragmentEntries ??= new List<StringIntEntry>();
        loginFlagEntries ??= new List<StringIntEntry>();
        taskRewardClaimEntries ??= new List<StringIntEntry>();
        achievementProgressEntries ??= new List<StringIntEntry>();
        completedAchievementEntries ??= new List<StringIdEntry>();
        claimedMilestoneEntries ??= new List<IntIdEntry>();
        mailInbox ??= new List<MailEntry>();
        legacyEquipPool ??= new List<EquipmentData>();
        pendingTutorialEquip ??= new List<EquipmentData>();
        permanentMercs ??= new List<MercenaryData>();
        hiredMercs ??= new List<MercenaryData>();
        lastRunMercHireIds ??= new List<string>();
        npcBonds ??= new List<NpcBondEntry>();
        storyChoices ??= new List<StoryChoiceEntry>();
        chapterClearCounts ??= new List<ChapterClearCountEntry>();
        clearedChapterEntries ??= new List<IntIdEntry>();
        trulyClearedChapterEntries ??= new List<IntIdEntry>();   // 【2026-11-05】两套集合拆分：字段缺失 → 空集合，不补写
        clearedSideIslandEntries ??= new List<IntIdEntry>();   // 【2026-10-23 合并方案】旧存档没有 → 空，全岛未通关，兼容
        // 老语义迁移：branchRoll1/2 曾记支线章号(2/3/4)，现改记支线岛 id(1..8)。
        // 2/3/4 与岛 id 域重叠、语义无法区分 → 一律归零，让补掷入口（冒险页/世界地图）重新掷岛（幂等）。
        if (branchRoll1 >= 2 && branchRoll1 <= 4) branchRoll1 = 0;
        if (branchRoll2 >= 2 && branchRoll2 <= 4) branchRoll2 = 0;
        seenMonsterEntries ??= new List<StringIdEntry>();
        viewedMonsterEntries ??= new List<StringIdEntry>();
        seenMercEntries ??= new List<StringIdEntry>();
        viewedMercEntries ??= new List<StringIdEntry>();
        unlockedMercEntries ??= new List<StringIdEntry>();
        claimedCodexRewardEntries ??= new List<StringIdEntry>();
        defeatedMonsterEntries ??= new List<StringIdEntry>();
        claimedLogMileageLevelEntries ??= new List<IntIdEntry>();
        logMileageGrantEntries ??= new List<StringIdEntry>();
        // 老存档迁移：累计获得点数至少不低于当前钱包（历史玩家不因新字段掉级）
        if (logMileageTotalEarned < logMileagePoints)
            logMileageTotalEarned = logMileagePoints;
        unlockedWorldEntries ??= new List<StringIdEntry>();
        completedMainEntries ??= new List<StringIdEntry>();
        completedSideEntries ??= new List<StringIdEntry>();
        logFragmentEntries ??= new List<StringIntEntry>();
        completedLogAchEntries ??= new List<StringIdEntry>();
        claimedLogAchEntries ??= new List<StringIdEntry>();
        logAchProgressEntries ??= new List<StringIntEntry>();
        unlockedTitleEntries ??= new List<StringIdEntry>();
        unlockedFrameEntries ??= new List<StringIdEntry>();
        unlockedSkinEntries ??= new List<StringIdEntry>();
        craftedFragmentRecipeEntries ??= new List<StringIdEntry>();
        mileageShopBuyEntries ??= new List<StringIntEntry>();
        mercGrowItemEntries ??= new List<StringIntEntry>();
        mercOutStarEntries ??= new List<StringIntEntry>();
        mercTrustEntries ??= new List<StringIntEntry>();   // 【2026-10-26 信任交流】旧存档无列表 → 空，全员 0 信任，兼容
        mercRecruitCountEntries ??= new List<StringIntEntry>();   // 【2026-10-31】旧档无列表 → 空，全员 0 次招募（价格 1000 起）
        mercGrowEntries ??= new List<MercGrowEntry>();   // 【2026-10-23 施工单 T3】旧存档没有该列表 → 空，全员 Lv1 无加成
        clearedStageEntries ??= new List<StringIdEntry>();
        clearedStageDiffEntries ??= new List<StringIdEntry>();   // 【2026-11-05 难度隔离】旧档无此列表 → 空
        mainQuestDoneEntries ??= new List<StringIdEntry>();
        mainQuestCntEntries ??= new List<StringIntEntry>();
        mainQuestBaseEntries ??= new List<StringIntEntry>();
        townLevel ??= new TownLevel();
        if (hiddenLevel <= 0) hiddenLevel = 1;
        if (hiddenExp < 0) hiddenExp = 0;
        if (backpackRows < 1) backpackRows = 3;

        talents = new Dictionary<string, int>();
        for (int i = 0; i < talentEntries.Count; i++)
        {
            var e = talentEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            talents[e.id] = e.value;
        }

        unlockedLegendaryWeapons = new HashSet<string>();
        for (int i = 0; i < unlockedLegendaryWeaponEntries.Count; i++)
        {
            var e = unlockedLegendaryWeaponEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            unlockedLegendaryWeapons.Add(e.id);
        }

        unlockedSkills = new HashSet<string>();
        for (int i = 0; i < unlockedSkillEntries.Count; i++)
        {
            var e = unlockedSkillEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            unlockedSkills.Add(e.id);
        }

        // 【2026-12-13】上阵技能：保序去重、跳过空 id、超出上限截断（旧档无列表 → 空 + inited=false，读时默认加血）
        carriedSkillEntries ??= new List<StringIdEntry>();
        carriedSkills = new List<string>(CarriedSkills.MaxCarried);
        for (int i = 0; i < carriedSkillEntries.Count && carriedSkills.Count < CarriedSkills.MaxCarried; i++)
        {
            var e = carriedSkillEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            if (carriedSkills.Contains(e.id)) continue;
            carriedSkills.Add(e.id);
        }

        shopPurchases = new Dictionary<string, int>();
        string today = DayKeyUtil.TodayKey();
        if (!string.IsNullOrEmpty(shopPurchaseDay) && shopPurchaseDay != today)
        {
            // 跨天：限购清零（不写回 List，下次 SyncListsFromRuntime 会同步）
            shopPurchaseDay = today;
        }
        else
        {
            for (int i = 0; i < shopPurchaseEntries.Count; i++)
            {
                var e = shopPurchaseEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                shopPurchases[e.id] = e.value;
            }
        }
        if (string.IsNullOrEmpty(shopPurchaseDay)) shopPurchaseDay = today;

        skillFragments = new Dictionary<string, int>();
        for (int i = 0; i < skillFragmentEntries.Count; i++)
        {
            var e = skillFragmentEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            skillFragments[e.id] = e.value;
        }

        loginFlags = new Dictionary<string, int>();
        for (int i = 0; i < loginFlagEntries.Count; i++)
        {
            var e = loginFlagEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            loginFlags[e.id] = e.value;
        }

        taskRewardClaimDay = new Dictionary<string, int>();
        for (int i = 0; i < taskRewardClaimEntries.Count; i++)
        {
            var e = taskRewardClaimEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            taskRewardClaimDay[e.id] = e.value;
        }

        achievementProgress = new Dictionary<string, int>();
        for (int i = 0; i < achievementProgressEntries.Count; i++)
        {
            var e = achievementProgressEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            achievementProgress[e.id] = e.value;
        }

        completedAchievements = new HashSet<string>();
        for (int i = 0; i < completedAchievementEntries.Count; i++)
        {
            var e = completedAchievementEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            completedAchievements.Add(e.id);
        }

        claimedMilestoneIds = new HashSet<int>();
        for (int i = 0; i < claimedMilestoneEntries.Count; i++)
        {
            var e = claimedMilestoneEntries[i];
            if (e == null) continue;
            claimedMilestoneIds.Add(e.id);
        }

        seenMonsterIds = ToIdSet(seenMonsterEntries);
        viewedMonsterIds = ToIdSet(viewedMonsterEntries);
        seenMercIds = ToIdSet(seenMercEntries);
        viewedMercIds = ToIdSet(viewedMercEntries);
        unlockedMercIds = ToIdSet(unlockedMercEntries);
        mercDrawPool = ToIdList(mercDrawPoolEntries);
        claimedCodexRewardIds = ToIdSet(claimedCodexRewardEntries);
        defeatedMonsterIds = ToIdSet(defeatedMonsterEntries);
        unlockedWorldIds = ToIdSet(unlockedWorldEntries);
        completedMainIds = ToIdSet(completedMainEntries);
        completedSideIds = ToIdSet(completedSideEntries);
        seenClueIds = ToIdSet(seenClueEntries);
        seenEndingIds = ToIdSet(seenEndingEntries);
        intruderStorySeenKeys = ToIdSet(intruderStorySeenEntries);   // 【批次4 T8】乱入/救场剧情已看集合重建（ToIdSet 自带 null 兼容，旧档 Entries=null -> 空集）

        claimedLogMileageLevels = new HashSet<int>();
        for (int i = 0; i < claimedLogMileageLevelEntries.Count; i++)
        {
            var e = claimedLogMileageLevelEntries[i];
            if (e == null) continue;
            claimedLogMileageLevels.Add(e.id);
        }
        logMileageGrantedKeys = ToIdSet(logMileageGrantEntries);
        // 【2026-11-29 暮火之杖升阶】老档迁移：旧版「已领稀有杖」= GrantKey 在集合里，
        // 映射到蓝档(3)，既不倒退成白、也保留继续升橙的空间。新档(字段=0 且无 key)保持未购买。
        if (staffUpgradeTier <= 0 && logMileageGrantedKeys.Contains(SpecialWeapons.GrantKey))
            staffUpgradeTier = 3;
        // 【2026-11-29 盾/弓也逐档进化】旧「已领稀有盾 / 稀有弓」同样折成蓝档(3)，
        // 保留继续升橙空间；字段非 0 时以字段为真源，不倒退。
        if (shieldUpgradeTier <= 0 && logMileageGrantedKeys.Contains(AdventureLogMileage.ShieldGrantKey))
            shieldUpgradeTier = 3;
        if (bowUpgradeTier <= 0 && logMileageGrantedKeys.Contains(AdventureLogMileage.BowGrantKey))
            bowUpgradeTier = 3;

        logFragments = new Dictionary<string, int>();
        for (int i = 0; i < logFragmentEntries.Count; i++)
        {
            var e = logFragmentEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            logFragments[e.id] = e.value;
        }
        clearedStages = ToIdSet(clearedStageEntries);
        chestClaimedStages = ToIdSet(chestClaimedStageEntries);
        seenAffixMonsterIds = ToIdSet(seenAffixMonsterEntries);
        seenAffixKinds = ToIdSet(seenAffixKindEntries);   // 【2026-11-12】词条种类已读：反序列化后重建（ToIdSet 自带 null 兼容，旧档 Entries=null -> 空集）
        clearedChapterDiffKeys = ToIdSet(clearedChapterDiffEntries);
        clearedStageDiffKeys = ToIdSet(clearedStageDiffEntries);   // 【2026-11-05 难度隔离】困难/噩梦关卡真源

        mainQuestDone = ToIdSet(mainQuestDoneEntries);

        mainQuestCnt = new Dictionary<string, int>();
        for (int i = 0; i < mainQuestCntEntries.Count; i++)
        {
            var e = mainQuestCntEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            mainQuestCnt[e.id] = e.value;
        }

        mainQuestBase = new Dictionary<string, int>();
        for (int i = 0; i < mainQuestBaseEntries.Count; i++)
        {
            var e = mainQuestBaseEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            mainQuestBase[e.id] = e.value;
        }

        completedLogAchIds = ToIdSet(completedLogAchEntries);
        claimedLogAchIds = ToIdSet(claimedLogAchEntries);
        claimedMainQuestIds = ToIdSet(claimedMainQuestEntries);
        claimedSideIslandIds = new HashSet<int>();
        if (claimedSideIslandEntries != null)
        {
            for (int i = 0; i < claimedSideIslandEntries.Count; i++)
            {
                var e = claimedSideIslandEntries[i];
                if (e != null && e.id > 0) claimedSideIslandIds.Add(e.id);
            }
        }
        unlockedTitleIds = ToIdSet(unlockedTitleEntries);
        unlockedFrameIds = ToIdSet(unlockedFrameEntries);
        unlockedSkinIds = ToIdSet(unlockedSkinEntries);
        craftedFragmentRecipes = ToIdSet(craftedFragmentRecipeEntries);
        mileageShopBought = new Dictionary<string, int>();
        for (int i = 0; i < mileageShopBuyEntries.Count; i++)
        {
            var e = mileageShopBuyEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            mileageShopBought[e.id] = e.value;
        }
        mercGrowItems = new Dictionary<string, int>();
        if (mercGrowItemEntries != null)
        {
            for (int i = 0; i < mercGrowItemEntries.Count; i++)
            {
                var e = mercGrowItemEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercGrowItems[e.id] = e.value;
            }
        }

        // 【2026-11-22 城镇入口 V1】大地图冷却重建：旧存档没有这两个列表 → 空字典 = 全部可派，兼容
        slgPointCd = new Dictionary<string, int>();
        if (slgPointCdEntries != null)
            for (int i = 0; i < slgPointCdEntries.Count; i++)
            {
                var e = slgPointCdEntries[i];
                if (e != null && !string.IsNullOrEmpty(e.id)) slgPointCd[e.id] = e.value;
            }

        // 【2026-10-22 施工单 T7】局外星重建：旧存档没有 mercOutStarEntries → 空字典（下面统一给 1 星初始档）
        mercOutStars = new Dictionary<string, int>();
        if (mercOutStarEntries != null)
        {
            for (int i = 0; i < mercOutStarEntries.Count; i++)
            {
                var e = mercOutStarEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercOutStars[e.id] = Math.Max(0, e.value);
            }
        }
        // 【2026-11-30 主人拍板】老档 0~3 星整体 +1 平移到 1~4 星（升星次数不变，战力相应 +15% 一档）。
        // 一次性：标记随存档落盘，新档空表也置位，绝不二次 +1。
        if (!mercOutStarV2Migrated)
        {
            var starKeys = new List<string>(mercOutStars.Keys);
            for (int i = 0; i < starKeys.Count; i++)
                mercOutStars[starKeys[i]] = Math.Max(1, mercOutStars[starKeys[i]] + 1);
            mercOutStarV2Migrated = true;
        }

        // 【2026-11-26】佣兵等级重建：旧存档没有这个列表 → 空字典 = 等回落历史等级，兼容
        mercLevels = new Dictionary<string, int>();
        if (mercLevelEntries != null)
        {
            for (int i = 0; i < mercLevelEntries.Count; i++)
            {
                var e = mercLevelEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercLevels[e.id] = Math.Max(1, e.value);
            }
        }
        // 【2026-11-28】佣兵战斗经验重建：旧存档没有这个列表 → 空字典 = 全员 0 经验，兼容
        mercExp = new Dictionary<string, int>();
        if (mercExpEntries != null)
        {
            for (int i = 0; i < mercExpEntries.Count; i++)
            {
                var e = mercExpEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercExp[e.id] = Math.Max(0, e.value);
            }
        }
        // 【2026-10-26 信任交流】信任重建：从 entries 灌回字典（旧存档无列表 → 空字典 = 全员 0，兼容）
        mercTrust = new Dictionary<string, int>();
        if (mercTrustEntries != null)
        {
            for (int i = 0; i < mercTrustEntries.Count; i++)
            {
                var e = mercTrustEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercTrust[e.id] = Math.Max(0, e.value);
            }
        }

        // 【2026-10-26 佣兵好感】旧存档无列表 → 空集合/空字典 = 没聊过/没礼物/没通关，兼容
        favorTalkedEntries ??= new List<StringIdEntry>();
        favorGiftEntries ??= new List<StringIntEntry>();
        favorBondClearedEntries ??= new List<StringIdEntry>();
        favorTalkedToday = ToIdSet(favorTalkedEntries);
        if (favorTalkDayKey != TrustTodayKey().ToString()) favorTalkedToday.Clear();   // 跨天：已聊槽位清零（日键为 yyyyMMdd 字符串）
        favorGifts = new Dictionary<string, int>();
        for (int i = 0; i < favorGiftEntries.Count; i++)
        {
            var e = favorGiftEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            favorGifts[e.id] = Math.Max(0, e.value);
        }
        favorBondClearedIds = ToIdSet(favorBondClearedEntries);

        // 【2026-10-23 施工单 T3】局外养成等级重建：从 entries 灌回字典（旧存档无列表 → 空字典 = 全员 Lv1，兼容）
        mercGrow = new Dictionary<string, MercGrowEntry>();
        if (mercGrowEntries != null)
        {
            for (int i = 0; i < mercGrowEntries.Count; i++)
            {
                var e = mercGrowEntries[i];
                if (e == null || string.IsNullOrEmpty(e.hireId)) continue;
                if (e.level < 1) e.level = 1;               // 脏数据兜底：等级至少 1
                if (e.lastRolled < -1 || e.lastRolled > 2) e.lastRolled = -1;
                mercGrow[e.hireId] = e;
            }
        }

        // 【2026-10-23 合并方案】支线岛通关集合重建：从 entries 灌回 HashSet（旧存档无列表 → 空集合，兼容）
        clearedSideIslandIds = new HashSet<int>();
        if (clearedSideIslandEntries != null)
        {
            for (int i = 0; i < clearedSideIslandEntries.Count; i++)
            {
                var e = clearedSideIslandEntries[i];
                if (e != null && e.id > 0) clearedSideIslandIds.Add(e.id);
            }
        }
        // 【2026-10-23 主人拍板「8岛全通」】旧存档在 hasClearedAllSideIslands 字段出现前就已 8 岛全通 → 灌回时补判
        if (!hasClearedAllSideIslands && clearedSideIslandIds.Count >= SideIslandDefs.Count)
            hasClearedAllSideIslands = true;

        // 【2026-10-26】支线岛指引已播集合重建：从 entries 灌回 HashSet（旧存档无列表 → 空集合，兼容）
        sideIslandGuideIds = new HashSet<int>();
        if (sideIslandGuideEntries != null)
        {
            for (int i = 0; i < sideIslandGuideEntries.Count; i++)
            {
                var ge = sideIslandGuideEntries[i];
                if (ge != null && ge.id > 0) sideIslandGuideIds.Add(ge.id);
            }
        }

        // 【2026-10-23 终章追查线】追查关通关集合重建（旧存档无列表 → 空集合，兼容）
        finaleClearedIds = new HashSet<int>();
        if (finaleClearedEntries != null)
        {
            for (int i = 0; i < finaleClearedEntries.Count; i++)
            {
                var e = finaleClearedEntries[i];
                if (e != null && e.id > 0) finaleClearedIds.Add(e.id);
            }
        }

        townBagItems = new Dictionary<string, int>();
        if (townBagItemEntries != null)
        {
            for (int i = 0; i < townBagItemEntries.Count; i++)
            {
                var e = townBagItemEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                townBagItems[e.id] = e.value;
            }
        }

        logAchProgress = new Dictionary<string, int>();
        for (int i = 0; i < logAchProgressEntries.Count; i++)
        {
            var e = logAchProgressEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            logAchProgress[e.id] = e.value;
        }

        MigrateChapterSets();   // 【2026-11-05】集合启动初始化 = 只按落盘镜像重建，不重算、不补写、无老档兼容
        // 【2026-10-29 主人拍板】支线岛改为「通关门槛到了才开放」：若门槛未到却已派定支线岛
        // （旧档 / 2026-10-26「引导完成即派」口径遗留），清掉重派——避免一进游戏就显示支线；
        // 等门槛到了由 EnsureForkRoll 重新随机派定。（2026-11-27 起门槛 = 通关第 6 关）
        // 【2026-11-17 主人拍板「支线后挪」；2026-11-27 门槛重排】对齐 FeatureUnlock.SideIslandOpen（现= 通关第 6 关）。
        // 🔴 原写法 `DerivedGrandProgressFromClearedStages(1) < 10` 恒为真（该函数返回篇内「大关数」，路线 B 每章仅 1 座大关，
        //    最大值 1），会把 branchRoll 每次读档都清零、支线岛永远派不出来 —— 2026-11-27 一并修正为走唯一真源。
        if (!FeatureUnlock.SideIslandOpen(this)) { branchRoll1 = 0; branchRoll2 = 0; }
        MigrateMercScrolls();
        if (unlockedMercIds.Count == 0)
            SeedDefaultUnlockedMercs();
        // 【2026-10-13 主人拍板】塔克补发 + 抽奖池播种：老档第一次进新版也走（幂等，配过池子的不打扰）
        SeedDrawPoolIfEmpty();
    }

    /// <summary>
    /// 【2026-11-05 主人拍板「老档不再兼容」】章节集合启动初始化（幂等，无兼容分支）：
    /// 运行时集合（HashSet）是 [NonSerialized]，JsonUtility 载入后为空 —— 这里**只按落盘镜像重建**，
    /// 不重算、不补写、不告警。真通关的严格判定由 <see cref="HasTrulyClearedChapter"/> 实时从
    /// clearedStages 推导（<see cref="ChapterSubsAllCleared"/>），不依赖历史存档内容。
    /// </summary>
    public void MigrateChapterSets()
    {
        // 已解锁：只从落盘镜像重建（只增不减的语义由写入端 MarkChapterCleared 保证）
        clearedChapterIds ??= new HashSet<int>();
        clearedChapterIds.Clear();
        if (clearedChapterEntries != null)
            for (int i = 0; i < clearedChapterEntries.Count; i++)
            {
                var e = clearedChapterEntries[i];
                if (e != null && e.id > 0) clearedChapterIds.Add(e.id);
            }

        // 真通关：同样只从镜像重建（写入端只在整篇小关全清时写）
        trulyClearedChapterIds ??= new HashSet<int>();
        trulyClearedChapterIds.Clear();
        if (trulyClearedChapterEntries != null)
            for (int i = 0; i < trulyClearedChapterEntries.Count; i++)
            {
                var e = trulyClearedChapterEntries[i];
                if (e != null && e.id > 0) trulyClearedChapterIds.Add(e.id);
            }

        // 难度侧（单套通关记录）：只重建运行时集合
        MigrateChapterDiffSets();

        // 大关进度纯显示缓存：每次从真源重算（不参与任何行为判据，见 GrandClearedCount）
        MigrateGrandProgress();
    }

    /// <summary>
    /// 【2026-11-05 难度定位收窄为纯关卡玩法】难度侧只有**一套**集合：
    /// clearedChapterDiffKeys（键 "章_难度"）= 该难度已通关的章，由该难度真源
    /// clearedStageDiffKeys 严格推导后写入（整篇小关全清才算）。这里只重建运行时集合，不做兼容。
    /// </summary>
    public void MigrateChapterDiffSets()
    {
        clearedChapterDiffKeys ??= new HashSet<string>();
        clearedChapterDiffKeys.Clear();
        if (clearedChapterDiffEntries != null)
            for (int i = 0; i < clearedChapterDiffEntries.Count; i++)
            {
                var e = clearedChapterDiffEntries[i];
                if (e != null && !string.IsNullOrEmpty(e.id)) clearedChapterDiffKeys.Add(e.id);
            }

        clearedStageDiffKeys ??= new HashSet<string>();
        // 【2026-11-05 建议修】显式重建难度关真源，不再依赖 SyncRuntimeFromLists 的调用顺序：
        // 先清空再按落盘镜像重建，避免「先调本方法、后重建 keys」时拿到空集合/旧集合。
        clearedStageDiffKeys.Clear();
        if (clearedStageDiffEntries != null)
            for (int i = 0; i < clearedStageDiffEntries.Count; i++)
            {
                var e = clearedStageDiffEntries[i];
                if (e != null && !string.IsNullOrEmpty(e.id)) clearedStageDiffKeys.Add(e.id);
            }
    }

    /// <summary>
    /// 【2026-11-05】大关进度是**纯显示缓存**：启动时一律从真源 clearedStages 重算后落值，
    /// 运行时任何行为判据都不读它（见 GrandClearedCount 每次实时推导）。
    /// 老档不再做任何特殊处理（项目仍在测试期，存档可弃）。
    /// </summary>
    void MigrateGrandProgress()
    {
        EnsureGrandProgress();
        for (int ch = 1; ch <= ActProgressionDefs.ActCount; ch++)
        {
            int i = ch - 1;
            if (i < grandProgress.Count)
                grandProgress[i] = DerivedGrandProgressFromClearedStages(ch);
        }
    }

    /// <summary>
    /// 该章 clearedStages 是否覆盖全部小关 key（"章_0".."章_{StageCountOf-1}"）。
    /// 「整章真通关」的判据（2026-11-03 修坏标用）；空档/新档自然返回 false。
    /// </summary>
    public bool ChapterSubsAllCleared(int chapter)
    {
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return false;
        if (clearedStages == null || clearedStages.Count == 0) return false;
        int total = ActProgressionDefs.StageCountOf(chapter);
        for (int s0 = 0; s0 < total; s0++)
            if (!clearedStages.Contains(chapter + "_" + s0)) return false;
        return true;
    }

    /// <summary>
    /// 按 clearedStages 推导该篇「已连续通关的大关数」（0 起）：从第 1 座大关起逐座检查小关 key 是否齐全，
    /// 遇到第一座不齐的即停（与 UI/进本「第一个未通关」同口径，跳关留下的洞天然截断）。
    /// 旧 10 关制老档（key 0~9）在第 1 篇推导出 2（前两座大关），主人 2026-11-03 确认按此续打。
    /// </summary>
    public int DerivedGrandProgressFromClearedStages(int chapter)
    {
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return 0;
        if (clearedStages == null || clearedStages.Count == 0) return 0;
        int subs = ActProgressionDefs.SubsPerGrandOf(chapter);
        int grandTotal = ActProgressionDefs.GrandCountOf(chapter);
        int grans = 0;
        for (int g = 0; g < grandTotal; g++)
        {
            bool full = true;
            for (int s = 0; s < subs; s++)
            {
                if (!clearedStages.Contains(chapter + "_" + (g * subs + s))) { full = false; break; }
            }
            if (!full) break;
            grans++;
        }
        return grans;
    }

    // ──────────────────────────────────────────────────────────
    // 【2026-11-05 难度隔离】难度进度**唯一一组出口**（其他位置禁止直接读集合字段）
    //
    // 真源（可写，只增不减）：
    //   · clearedStageDiffKeys —— 键 "难度_篇_篇内小关0基"，由 GrantTalentForStageFirstClear(difficulty>0) 写
    //     （落盘镜像 clearedStageDiffEntries 由 SyncListsFromRuntime 镜像）。
    // 派生镜像（由真源推导，写入端可维护，**读取端一律走下面的出口，不得直查字段**）：
    //   · clearedChapterDiffKeys —— 键 "章_难度"，由 RefreshChapterTruthAtDiff 在整篇小关全清时补，只增不减。
    //
    // 四个出口（难度侧调用方只准用这四个）：
    //   ① 难度关       → HasStageClearedAtDiff(chapter, stage0, diff)
    //   ② 难度大关     → DerivedGrandProgressFromClearedStagesAtDiff(chapter, diff)
    //   ③ 难度真通关   → HasTrulyClearedChapterAtDiff(chapter, diff)
    //   ④ 难度可选篇   → ChapterRouteTable.AvailableChaptersAtDiff(diff, data)
    // 🔴 禁止在 UI / Manager 里写 clearedStageDiffKeys.Contains(...) 或 clearedChapterDiffKeys.Contains(...)；
    //    🔴 禁止读普通 clearedStages / clearedChapterIds / chapterClearCounts / maxUnlockedChapter 来推难度进度。
    // ──────────────────────────────────────────────────────────

    /// <summary>指定难度下该篇是否小关全清（difficulty ≤ 0 走普通真源）。</summary>
    public bool ChapterSubsAllClearedAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return ChapterSubsAllCleared(chapter);
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return false;
        if (clearedStageDiffKeys == null || clearedStageDiffKeys.Count == 0) return false;
        int total = ActProgressionDefs.StageCountOf(chapter);
        for (int s0 = 0; s0 < total; s0++)
            if (!HasStageClearedAtDiff(chapter, s0, difficulty)) return false;
        return true;
    }

    /// <summary>指定难度下该篇已连续通关的大关数（0 起；与普通口径同算法）。</summary>
    public int DerivedGrandProgressFromClearedStagesAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return DerivedGrandProgressFromClearedStages(chapter);
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return 0;
        if (clearedStageDiffKeys == null || clearedStageDiffKeys.Count == 0) return 0;
        int subs = ActProgressionDefs.SubsPerGrandOf(chapter);
        int grandTotal = ActProgressionDefs.GrandCountOf(chapter);
        int grans = 0;
        for (int g = 0; g < grandTotal; g++)
        {
            bool full = true;
            for (int s = 0; s < subs; s++)
            {
                if (!HasStageClearedAtDiff(chapter, g * subs + s, difficulty)) { full = false; break; }
            }
            if (!full) break;
            grans++;
        }
        return grans;
    }

    /// <summary>指定难度下该篇是否有任一通关记录（用于「已到达该篇」展示与提前保护）。</summary>
    public bool HasAnyStageInChapterAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return HasAnyStageInChapter(chapter);
        if (clearedStageDiffKeys == null || clearedStageDiffKeys.Count == 0) return false;
        int total = ActProgressionDefs.StageCountOf(chapter);
        for (int s0 = 0; s0 < total; s0++)
            if (HasStageClearedAtDiff(chapter, s0, difficulty)) return true;
        return false;
    }

    /// <summary>指定难度下已开打过的最高篇（1..ActCount；无记录返回 1）。</summary>
    public int FurthestProgressChapterAtDiff(int difficulty)
    {
        if (difficulty <= 0) return FurthestProgressChapter();
        for (int ch = ActProgressionDefs.ActCount; ch >= 1; ch--)
            if (HasAnyStageInChapterAtDiff(ch, difficulty)) return ch;
        return 1;
    }

    /// <summary>
    /// 【2026-11-05 难度隔离】指定难度下的**真通关**（进度推进判据）：
    /// · 该难度通关记录（整篇小关全清时由 RefreshChapterTruthAtDiff 写入，只增不减）
    /// · 或该难度小关全清（每次实时从真源 clearedStageDiffKeys 推导，集合脏了也不会判错）
    /// 🔴 绝不读普通难度数据 —— 困难通关不会让普通进度前进，反之亦然。
    /// </summary>
    public bool HasTrulyClearedChapterAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return HasTrulyClearedChapter(chapter);
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return false;
        if (clearedChapterDiffKeys != null && clearedChapterDiffKeys.Contains(chapter + "_" + difficulty))
            return true;
        return ChapterSubsAllClearedAtDiff(chapter, difficulty);
    }

    /// <summary>写入难度真源后重算该难度的已通关集合（幂等；只在真通关时补，绝不回退）。</summary>
    public void RefreshChapterTruthAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) { RefreshChapterTruth(chapter); return; }
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return;
        clearedChapterDiffKeys ??= new HashSet<string>();
        if (ChapterSubsAllClearedAtDiff(chapter, difficulty))
        {
            if (clearedChapterDiffKeys.Add(chapter + "_" + difficulty))
                clearedChapterDiffEntries = FromIdSet(clearedChapterDiffKeys);
        }
    }

    /// <summary>
    /// 卷轴体系改版迁移（2026-10-17 主人拍板）：稀有用「普通卷轴」、传奇用「高级招募卷轴」招募后，
    /// 旧「稀有招募卷」（mercScrollRare）失去用途——一次性折算进普通卷轴并清零（幂等：清零后不再触发）。
    /// </summary>
    void MigrateMercScrolls()
    {
        if (mercScrollRare > 0)
        {
            mercScrollCommon += mercScrollRare;
            mercScrollRare = 0;
        }
    }

    /// <summary>
    /// 【2026-12-15 主人拍板】新档不再默认送任何佣兵（「默认两白」整体取消）：
    /// 第一位来自第 5 关小白剧情（H011），第二位来自第 8 关酒馆三选一，另可第 4 关每日登录领塔克。
    /// 本方法保留为空名单的幂等播种口（老档已有解锁的不受影响），别再往里塞默认 H 编号。
    /// </summary>
    void SeedDefaultUnlockedMercs()
    {
        unlockedMercIds ??= new HashSet<string>();
        foreach (string id in DefaultUnlockedMercIds)
        {
            unlockedMercIds.Add(id);
            // 【2026-10-20 主人拍板】默认名单也记获得顺序（幂等），初始三白按名单序排最前
            RecordMercUnlockOrder(id);
        }
        unlockedMercEntries = FromIdSet(unlockedMercIds);
        // 【2026-10-13 主人拍板】抽奖池同步播种：默认名单进池
        // （2026-10-20 塔克移出默认名单后初期 3 白占 3 格，第 4 格由 D1 领塔克后 EnsurePoolFilled 补上）
        SeedDrawPoolIfEmpty();
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】抽奖池播种（幂等，新档 / 老档第一次进新版都走）：
    /// 池子不满开放格数就走 <see cref="EnsurePoolFilled"/> 自动补满
    /// （主人拍板「池子最少要补全 会自动补全」，玩家点开酒馆时池子已经是满的）。
    /// 【2026-10-20 二次拍板】塔克不再在此无条件补进解锁——改由每日登录 D1 真发本体，
    /// GrantOne 解锁佣兵后自动 EnsurePoolFilled 补进池子（照 MailSystem 先例）。
    /// </summary>
    void SeedDrawPoolIfEmpty()
    {
        mercDrawPool ??= new List<string>();
        EnsurePoolFilled();
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】池子自动补全：不足开放格数时，从未上架的已解锁佣兵按
    /// 稀有度（传说 → 稀有 → 普通）+ 花名册表序补满；候选耗尽（已获得全在池里）才留空格。
    /// 下架（<see cref="RemoveFromDrawPool"/>）后系统立即调它 —— 玩家点开酒馆看到的池子永远是满的。
    /// </summary>
    public bool EnsurePoolFilled()
    {
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        if (unlockedMercIds == null) return false;
        int slots = DrawPoolSlots;
        bool changed = false;
        // 【2026-12-12 主人拍板「砍到 3 固定」】老档若存了 4~5 条（旧 5 格口径攒的），裁到容量内：
        // 保序留前 slots 条，多出的不再显示/不可上阵，避免隐形残留
        if (mercDrawPool.Count > slots)
        {
            while (mercDrawPool.Count > slots) mercDrawPool.RemoveAt(mercDrawPool.Count - 1);
            changed = true;
        }
        IReadOnlyList<MercRosterDefs.Def> all = MercRosterDefs.All;
        // 稀有度从高到低三段扫（不猜枚举数值，显式按档位过）
        for (int pass = 0; pass < 3 && mercDrawPool.Count < slots; pass++)
        {
            var tier = pass == 0 ? MercRosterDefs.MercRarity.Legendary
                : pass == 1 ? MercRosterDefs.MercRarity.Rare
                : MercRosterDefs.MercRarity.Common;
            for (int i = 0; i < all.Count && mercDrawPool.Count < slots; i++)
            {
                var d = all[i];
                if (d.Rarity != tier) continue;
                if (!unlockedMercIds.Contains(d.HireId)) continue;
                // 【2026-12-13 主人拍板】「待玩家手动上阵」的佣兵不自动补进队列（每日登录 D1 塔克）：
                // 玩家领了但没点「上阵」时，队列必须保持空的那些格，引导才有意义。
                if (!string.IsNullOrEmpty(pendingEnlistHireId) && d.HireId == pendingEnlistHireId) continue;
                if (!mercDrawPool.Contains(d.HireId)) { mercDrawPool.Add(d.HireId); changed = true; }
            }
        }
        if (changed) mercDrawPoolEntries = FromIdList(mercDrawPool);
        return changed;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】上架进池（酒馆点已获得佣兵）。池满返回 false（UI 走替换弹窗流）。
    /// 返回是否变化。
    /// </summary>
    public bool AddToDrawPool(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (unlockedMercIds == null || !unlockedMercIds.Contains(hireId)) return false;
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        if (mercDrawPool.Contains(hireId)) return false;
        if (mercDrawPool.Count >= DrawPoolSlots) return false;
        mercDrawPool.Add(hireId);
        // 【2026-12-13】玩家亲手把它上阵了：清掉「待上阵」标记（此后补池不再跳过它）。
        if (pendingEnlistHireId == hireId) pendingEnlistHireId = "";
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】从池里移除并立即自动补全（池格右上角红「−」的下架流）。
    /// 候选耗尽（已获得全在池里）才留空格。返回是否变化。
    /// </summary>
    public bool RemoveFromDrawPool(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (mercDrawPool == null || !mercDrawPool.Remove(hireId)) return false;
        EnsurePoolFilled();
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】池满时点已获得佣兵 → 弹替换弹窗 → 换入换出（一次成对操作）。
    /// 两者都须已解锁、被换的须在池里。返回是否变化。
    /// 【2026-10-20 主人拍板】换上的原地顶替被换下的那个位置（按位置来，不追加队尾不排序）。
    /// </summary>
    public bool SwapInDrawPool(string inHireId, string outHireId)
    {
        if (string.IsNullOrEmpty(inHireId) || string.IsNullOrEmpty(outHireId)) return false;
        if (inHireId == outHireId) return false;
        if (unlockedMercIds == null || !unlockedMercIds.Contains(inHireId)) return false;
        if (mercDrawPool == null || !mercDrawPool.Contains(outHireId) || mercDrawPool.Contains(inHireId)) return false;
        int idx = mercDrawPool.IndexOf(outHireId);
        if (idx < 0) return false;
        mercDrawPool[idx] = inHireId;
        // 【2026-12-13】替换上阵也算玩家亲手操作：清掉「待上阵」标记。
        if (pendingEnlistHireId == inHireId) pendingEnlistHireId = "";
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 【2026-12-15 主人拍板「把默认的两白去掉」】新档**不默认解锁任何佣兵**。
    /// H011 小白改由第 5 关剧情入队并记为已获得；H003 塔克走第 4 关每日登录 D1；
    /// 第 8 关开放酒馆三选一时免费抽一位。老档已解锁的不回收。
    /// 保留空数组而非删字段，避免外部引用断链；任何恢复默认名单的写法都是口径回退。
    /// </summary>
    public static readonly string[] DefaultUnlockedMercIds = new string[0];

    // === 佣兵招募次数（2026-10-31 主人拍板「同样的佣兵每次抽加500」）===

    /// <summary>该佣兵累计被招募（购买）过几次；旧档 / 没买过 = 0。
    /// 普通佣兵招募价 = 1000 + 500 × 本值（唯一消费方 <see cref="MercHireSession.GoldCost"/>）。</summary>
    public int GetMercRecruitCount(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercRecruitCountEntries ??= new List<StringIntEntry>();
        for (int i = 0; i < mercRecruitCountEntries.Count; i++)
        {
            var e = mercRecruitCountEntries[i];
            if (e != null && e.id == hireId) return e.value;
        }
        return 0;
    }

    /// <summary>记一次招募：首次购买与「重复购买转本命碎片」都算一次 → 该佣兵下次价格 +500。
    /// 由 <see cref="MercHireSession.NoteRecruit"/> 统一调用（别在 UI 里直接改列表）。</summary>
    public void NoteMercRecruit(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercRecruitCountEntries ??= new List<StringIntEntry>();
        for (int i = 0; i < mercRecruitCountEntries.Count; i++)
        {
            var e = mercRecruitCountEntries[i];
            if (e != null && e.id == hireId) { e.value++; return; }
        }
        mercRecruitCountEntries.Add(new StringIntEntry { id = hireId, value = 1 });
    }

    /// <summary>该佣兵是否已在酒馆解锁（进战斗三选一池的必要条件）。</summary>
    public bool IsMercUnlocked(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (unlockedMercIds == null) unlockedMercIds = new HashSet<string>();
        return unlockedMercIds.Contains(hireId);
    }

    /// <summary>解锁佣兵；返回是否本次新解锁。</summary>
    public bool UnlockMerc(string hireId)    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (unlockedMercIds == null) unlockedMercIds = new HashSet<string>();
        if (!unlockedMercIds.Add(hireId)) return false;
        unlockedMercEntries = FromIdSet(unlockedMercIds);
        // 【2026-10-20 主人拍板】记获得顺序（只追加不删，下标即获得先后），供队列/列表双重排序
        RecordMercUnlockOrder(hireId);
        // 【2026-10-29】每日任务「招贤纳士」计数：任何来源的新解锁都算（酒馆/抽卡/登录/邮件）
        CountRecruit();
        // 【2026-12-11】执照考核进度条件统计：全项目唯一获得口，新解锁即累计（获得佣兵条件读它）。
        licenceMercsOwned++;
        return true;
    }

    /// <summary>获得顺序追加一条（幂等：同一佣兵只记首次；旧档/默认名单兜底播种共用）。</summary>
    void RecordMercUnlockOrder(string hireId)
    {
        mercUnlockOrder ??= new List<StringIdEntry>();
        for (int i = 0; i < mercUnlockOrder.Count; i++)
            if (mercUnlockOrder[i] != null && mercUnlockOrder[i].id == hireId) return;
        mercUnlockOrder.Add(new StringIdEntry { id = hireId });
    }

    // === 佣兵信任（2026-10-26 主人拍板「信任交流」）===

    /// <summary>酒馆闲话图标每日点击上限（「对话」按钮，见 TavernUI.OnGossipClicked）。</summary>
    public const int TavernGossipDailyLimit = 3;

    /// <summary>该佣兵当前信任值（无记录 = 0）。</summary>
    public int GetMercTrust(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercTrust ??= new Dictionary<string, int>();
        return mercTrust.TryGetValue(hireId, out int v) ? v : 0;
    }

    /// <summary>加信任并同步 entries；返回加完后的值（delta 可为负，但不会低于 0）。</summary>
    public int AddMercTrust(string hireId, int delta)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercTrust ??= new Dictionary<string, int>();
        mercTrust.TryGetValue(hireId, out int cur);
        int next = Math.Max(0, cur + delta);
        mercTrust[hireId] = next;
        SyncMercTrustEntries();
        return next;
    }

    void SyncMercTrustEntries()
    {
        mercTrustEntries = new List<StringIntEntry>(mercTrust.Count);
        foreach (var kv in mercTrust)
            mercTrustEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
    }

    /// <summary>闲话图标：今日剩余次数（跨天自动重置为满额）。</summary>
    public int TavernGossipLeft()
    {
        if (tavernGossipDay != TrustTodayKey()) return TavernGossipDailyLimit;
        return Math.Max(0, TavernGossipDailyLimit - tavernGossipUsed);
    }

    /// <summary>闲话图标：消耗一次；false = 今日已用完。</summary>
    public bool ConsumeTavernGossip()
    {
        int today = TrustTodayKey();
        if (tavernGossipDay != today)
        {
            tavernGossipDay = today;
            tavernGossipUsed = 0;
        }
        if (tavernGossipUsed >= TavernGossipDailyLimit) return false;
        tavernGossipUsed++;
        tavernGossipCount++;   // 【2026-10-31】累计回数（跨天不清零），老板娘文案轮换的驱动源；落盘由调用方 Save 负责
        return true;
    }

    static int TrustTodayKey() => int.Parse(DateTime.Now.ToString("yyyyMMdd"));

    // === 佣兵好感：礼物仓 / 羁绊通关名单（2026-10-26 佣兵好感界面；对话槽判定在 MercFavorSystem）===

    /// <summary>礼物持有数（无记录 = 0）。</summary>
    public int GetFavorGiftCount(string giftId)
    {
        if (string.IsNullOrEmpty(giftId)) return 0;
        favorGifts ??= new Dictionary<string, int>();
        return favorGifts.TryGetValue(giftId, out int n) ? n : 0;
    }

    /// <summary>加礼物（发放口唯一出口；不存档不弹提示，由调用方决定）。n ≤ 0 忽略。</summary>
    public void AddFavorGift(string giftId, int n)
    {
        if (string.IsNullOrEmpty(giftId) || n <= 0) return;
        favorGifts ??= new Dictionary<string, int>();
        favorGifts.TryGetValue(giftId, out int cur);
        favorGifts[giftId] = cur + n;
    }

    /// <summary>扣 1 个礼物（送礼用）；没有或不足返回 false 且不动数据。</summary>
    public bool ConsumeFavorGift(string giftId)
    {
        if (string.IsNullOrEmpty(giftId)) return false;
        favorGifts ??= new Dictionary<string, int>();
        if (!favorGifts.TryGetValue(giftId, out int cur) || cur <= 0) return false;
        favorGifts[giftId] = cur - 1;
        return true;
    }

    /// <summary>该佣兵的羁绊地图是否已通关（一次性）。</summary>
    public bool IsMercBondCleared(string hireId)
        => !string.IsNullOrEmpty(hireId) && favorBondClearedIds != null && favorBondClearedIds.Contains(hireId);

    /// <summary>标记羁绊地图通关（幂等双写）。返回 false = 之前已通。</summary>
    public bool MarkMercBondCleared(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        favorBondClearedIds ??= new HashSet<string>();
        if (!favorBondClearedIds.Add(hireId)) return false;
        favorBondClearedEntries = FromIdSet(favorBondClearedIds);
        return true;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】该佣兵是否在抽奖池里。池子是**格子制**（酒馆 6 格、初期开放 4 格）：
    /// 格子里有谁才抽谁；**空池 = 本局抽不到新佣兵**（升级 / 升星卡照常出，不会弹「没能出结果」）。
    /// </summary>
    public bool IsMercInDrawPool(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        return mercDrawPool.Contains(hireId);
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】整池替换抽奖池（酒馆「佣兵抽奖池」弹窗确定时调用）。
    /// 只保留已解锁的 hireId（下架的不该变成暗池）；超出开放格数按花名册表序截断（UI 层已拦，这里防御）；
    /// 返回是否真的变了（没变就不重写 entries）。
    /// </summary>
    public bool SetMercDrawPool(HashSet<string> ids)
    {
        var next = ids != null ? new HashSet<string>(ids) : new HashSet<string>();
        if (unlockedMercIds != null)
            next.RemoveWhere(id => !unlockedMercIds.Contains(id));
        int slots = DrawPoolSlots;
        if (next.Count > slots)
        {
            // HashSet 无序，截断必须走花名册表序，否则随机砍配置
            var keep = new HashSet<string>();
            IReadOnlyList<MercRosterDefs.Def> all = MercRosterDefs.All;
            for (int i = 0; i < all.Count && keep.Count < slots; i++)
                if (next.Contains(all[i].HireId)) keep.Add(all[i].HireId);
            next = keep;
        }
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        bool same = mercDrawPool.Count == next.Count;
        if (same)
        {
            foreach (string id in next)
            {
                if (!mercDrawPool.Contains(id)) { same = false; break; }
            }
        }
        if (same) return false;
        mercDrawPool = new List<string>(next);
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 抽奖池当前开放格数。【2026-12-12 主人拍板「砍到 3 固定」】容量恒 3 格——
    /// 第 4 格（通关第 16 关）与第 5 格（100 钻）解锁口径作废，抽奖也不再产出佣兵（只手动换人）。
    /// </summary>
    public int DrawPoolSlots
    {
        get { return DrawPoolMaxSlots; }
    }

    /// <summary>
    /// 【2026-11-05 两套集合拆分】仅普通难度调用：标记章节已解锁 + 若整篇真通关则记入「真通关」。
    /// 已解锁**只增不减、永久保留**；真通关严格按 clearedStages 判定（整篇小关全清）。
    /// 调用点必须已先把该关写进 clearedStages（本函数不负责写关卡记录）。
    /// 困难/噩梦走 <see cref="MarkChapterClearedAtDiff"/>（另一套真源，绝不写这里）。
    /// </summary>
    public void MarkChapterCleared(int chapter)
    {
        if (chapter <= 0) return;
        clearedChapterIds ??= new HashSet<int>();
        trulyClearedChapterIds ??= new HashSet<int>();
        bool changed = clearedChapterIds.Add(chapter);   // ① 准入：一旦解锁永不回退（clearedChapterIds = 已解锁集合）
        if (ChapterSubsAllCleared(chapter))
        {
            // ② 真通关：整篇小关全清才算（真源 clearedStages）
            if (trulyClearedChapterIds.Add(chapter)) changed = true;
        }
        if (changed)
        {
            clearedChapterEntries = FromIntIdSet(clearedChapterIds);
            trulyClearedChapterEntries = FromIntIdSet(trulyClearedChapterIds);
        }
        if (chapter >= 8)
        {
            chosenBranch = 0;
            // 【2026-10-23 主人拍板「支线 2 岛依次解锁」】NG+ 归零时两次派定记录一并清，重通第 1 章后重新派
            branchRoll1 = 0;
            branchRoll2 = 0;
        }
    }

    /// <summary>
    /// 【准入 / 展示唯一判据】该篇是否**已解锁**（一旦发生永久保留，绝不回退）。
    /// 章节能否进入、UI 是否显示已通关、天赋/裂隙/支线岛等门槛一律用本函数。
    /// 历史字段名 clearedChapterIds 沿用作已解锁集合（仅命名，不再做老档兼容）。
    /// </summary>
    public bool IsChapterUnlocked(int chapter)
        => clearedChapterIds != null && chapter > 0 && clearedChapterIds.Contains(chapter);

    /// <summary>
    /// 【兼容旧调用】== <see cref="IsChapterUnlocked"/>。全部现有调用点（准入 / 展示）语义保持不变，不会回退。
    /// 进度推进请用 <see cref="HasTrulyClearedChapter"/>。
    /// </summary>
    public bool HasClearedChapter(int chapter) => IsChapterUnlocked(chapter);

    /// <summary>
    /// 【进度推进唯一判据】该篇是否**真通关**：整篇小关全部通关（真源 clearedStages）。
    /// 不读任何缓存集合的旧值——集合里没有也会按真源实时判，脏数据不会让玩家前进/后退。
    /// </summary>
    public bool HasTrulyClearedChapter(int chapter)
    {
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return false;
        if (trulyClearedChapterIds != null && trulyClearedChapterIds.Contains(chapter)) return true;
        return ChapterSubsAllCleared(chapter);
    }

    /// <summary>已真通关的篇数（进度推进 / 统计用）。</summary>
    public int TrulyClearedChapterCount()
    {
        int n = 0;
        for (int ch = 1; ch <= ActProgressionDefs.ActCount; ch++)
            if (HasTrulyClearedChapter(ch)) n++;
        return n;
    }

    /// <summary>
    /// 【2026-11-05 真源】按 clearedStages 求玩家已开打过的最高篇（1..ActCount；一条记录都没有返回 1）。
    /// 冒险页 / 进本落位用它，彻底不依赖 UI 选中态与任何集合标签——误标也摆不回去。
    /// </summary>
    public int FurthestProgressChapter()
    {
        for (int ch = ActProgressionDefs.ActCount; ch >= 1; ch--)
            if (HasAnyStageInChapter(ch)) return ch;
        return 1;
    }

    /// <summary>clearedStages 里是否有该篇的任何通关记录（键格式 "篇_篇内小关下标"）。</summary>
    public bool HasAnyStageInChapter(int chapter)
    {
        if (clearedStages == null || clearedStages.Count == 0) return false;
        string prefix = chapter + "_";
        foreach (var key in clearedStages)
            if (key != null && key.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>从 clearedStages 重算某篇的「真通关 / 已解锁」并同步落盘镜像（幂等，只增不减）。</summary>
    public void RefreshChapterTruth(int chapter)
    {
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return;
        clearedChapterIds ??= new HashSet<int>();
        trulyClearedChapterIds ??= new HashSet<int>();
        bool changed = false;
        if (ChapterSubsAllCleared(chapter))
        {
            if (trulyClearedChapterIds.Add(chapter)) changed = true;
            if (clearedChapterIds.Add(chapter)) changed = true;   // 不变式：真通关 ⊂ 已解锁
        }
        if (changed)
        {
            clearedChapterEntries = FromIntIdSet(clearedChapterIds);
            trulyClearedChapterEntries = FromIntIdSet(trulyClearedChapterIds);
        }
    }

    /// <summary>
    /// 按难度记章节通关（2026-10-24 主人拍板「难度逐章解锁」）。difficulty 传 0（普通）直接忽略——
    /// 普通推进沿用 clearedChapterIds 旧口径，不双记账。
    /// </summary>
    public void MarkChapterClearedAtDiff(int chapter, int difficulty)
    {
        if (chapter <= 0 || difficulty <= 0) return;
        clearedChapterDiffKeys ??= new HashSet<string>();
        if (clearedChapterDiffKeys.Add(chapter + "_" + difficulty))
            clearedChapterDiffEntries = FromIdSet(clearedChapterDiffKeys);
        // 【2026-11-05 难度隔离】难度局不再走 MarkChapterCleared（那条会写普通集合），
        // 原先由它维护的 hardCleared 在这里保持同口径（语义：困难及以上通关第 8 章）。
        if (chapter >= 8 && difficulty >= 1) hardCleared = true;
    }

    /// <summary>该章是否在该难度下通关过（2026-10-24 难度逐章解锁用）。</summary>
    public bool HasClearedChapterAtDiff(int chapter, int difficulty)
    {
        if (chapter <= 0 || difficulty <= 0) return false;
        return clearedChapterDiffKeys != null && clearedChapterDiffKeys.Contains(chapter + "_" + difficulty);
    }

    // ── 支线岛存档（2026-10-23 合并方案，批 S1）──

    /// <summary>标记支线岛通关（岛 id 见 SideIslandDefs；幂等，重复标记无副作用）。双写 List + HashSet；
    /// 8 岛全通时置位 hasClearedAllSideIslands（跨洗牌轮持久，N3/N4 叙事分流判据）。</summary>
    public void MarkSideIslandCleared(int islandId)
    {
        if (islandId < 1 || islandId > SideIslandDefs.Count) return;
        if (clearedSideIslandIds == null) clearedSideIslandIds = new HashSet<int>();
        if (clearedSideIslandIds.Add(islandId))
        {
            clearedSideIslandEntries = FromIntIdSet(clearedSideIslandIds);
            if (clearedSideIslandIds.Count >= SideIslandDefs.Count)
                hasClearedAllSideIslands = true;
        }
    }

    /// <summary>该支线岛是否已通关（一次性打完锁；跨周目持久）。</summary>
    public bool HasClearedSideIsland(int islandId)
    {
        return clearedSideIslandIds != null && islandId > 0 && clearedSideIslandIds.Contains(islandId);
    }

    /// <summary>是否曾经 8 岛全通过（跨洗牌轮持久；N3/N4 叙事周目分流判据，2026-10-23 主人拍板「8岛全通」）。</summary>
    public bool HasClearedAllSideIslands()
    {
        return hasClearedAllSideIslands;
    }

    /// <summary>标记支线岛情报指引已播（2026-10-26；幂等，双写 List + HashSet）。</summary>
    public void MarkSideIslandGuideShown(int islandId)
    {
        if (islandId < 1 || islandId > SideIslandDefs.Count) return;
        if (sideIslandGuideIds == null) sideIslandGuideIds = new HashSet<int>();
        if (sideIslandGuideIds.Add(islandId))
            sideIslandGuideEntries = FromIntIdSet(sideIslandGuideIds);
    }

    /// <summary>该岛的情报指引是否已播过（每岛每次洗牌轮一次；ResetSideIslandClears 会清）。</summary>
    public bool HasShownSideIslandGuide(int islandId)
    {
        return sideIslandGuideIds != null && islandId > 0 && sideIslandGuideIds.Contains(islandId);
    }

    // ── 终章追查线（2026-10-23 主人拍板「最后一关后剧情二选一，选完再出几关进完整剧情」）──

    /// <summary>记录终关后分支选择（1=回家 2=追查真相）。幂等：只记第一次，之后不可改（同 endingChoice 口径）。</summary>
    public void MarkFinaleChoice(int choice)
    {
        if (choice < 1 || choice > 2) return;
        if (postFinalChoice == 0) postFinalChoice = choice;
    }

    /// <summary>标记追查关通关（关号 1..2 见 FinaleDefs；一次性打完锁，幂等双写）。</summary>
    public void MarkFinaleStageCleared(int stageId)
    {
        if (stageId < 1 || stageId > FinaleDefs.Count) return;
        if (finaleClearedIds == null) finaleClearedIds = new HashSet<int>();
        if (finaleClearedIds.Add(stageId))
            finaleClearedEntries = FromIntIdSet(finaleClearedIds);
    }

    /// <summary>该追查关是否已通关（一次性打完锁）。</summary>
    public bool HasClearedFinaleStage(int stageId)
    {
        return finaleClearedIds != null && stageId > 0 && finaleClearedIds.Contains(stageId);
    }

    /// <summary>追查关是否全部通关（2/2；完整揭底剧情的触发条件）。</summary>
    public bool HasClearedAllFinaleStages()
    {
        return finaleClearedIds != null && finaleClearedIds.Count >= FinaleDefs.Count;
    }

    /// <summary>
    /// 洗牌袋重置（8 岛全通后由 ChapterRouteTable.EnsureForkRoll 调用）：
    /// 清空岛通关记录，开启新一轮——所有岛回到「未通关」，可再次被派定挑战。
    /// 注意：hasClearedAllSideIslands **不清**（「曾经全通」是事实，N3/N4 叙事分流判据依赖它）。
    /// </summary>
    public void ResetSideIslandClears()
    {
        clearedSideIslandIds = new HashSet<int>();
        clearedSideIslandEntries = new List<IntIdEntry>();
        claimedMainQuestIds = new HashSet<string>();
        claimedSideIslandIds = new HashSet<int>();
        questClaimMigrated = false;
        // 【2026-10-26】指引已播记录一并清：新一轮的岛重新弹一次「佣兵信息」指引
        sideIslandGuideIds = new HashSet<int>();
        sideIslandGuideEntries = new List<IntIdEntry>();
    }

    /// <summary>已**解锁**章节数（只增不减的镜像；🔴 不是难度门槛判据，门槛用 <see cref="TrulyClearedChapterCount"/>）。
    /// 分叉后不能用 maxUnlockedChapter-1 推算。</summary>
    public int ClearedChapterCount()
    {
        return clearedChapterIds != null ? clearedChapterIds.Count : 0;
    }

    /// <summary>精确判单关是否已通关（键 "章_关0基"）。
    /// 【2026-10-29 修「1-1 未通 1-2 已标领取后」】不用最大通关号推断——中断续局跳关会留下
    /// 「后关已通、前关未通」的记录（clearedStages 只有 1_1 没有 1_0），max 口径会把没打的关误判已通。
    /// 凡「这一关打过没有」的判定一律走本方法。</summary>
    public bool HasStageCleared(int chapter, int stageIndex0)
        => clearedStages != null && clearedStages.Contains(chapter + "_" + stageIndex0);

    /// <summary>标记某关首次通关；返回本次应发的天赋石（按章首次通关石）。重复通关返回 0。
    /// 【2026-11-05 难度隔离】difficulty ≤ 0（普通）写普通真源 clearedStages；
    /// difficulty ≥ 1 写该难度的独立真源 clearedStageDiffKeys —— **绝不写普通集合**，杜绝跨难度污染。
    /// 天赋石按难度各自首通各发一次（重复通关返回 0）。</summary>
    public int GrantTalentForStageFirstClear(int chapter, int stageIndex, int difficulty = 0)
    {
        if (difficulty > 0)
        {
            clearedStageDiffKeys ??= new HashSet<string>();
            string dkey = DiffStageKey(difficulty, chapter, stageIndex);
            if (!clearedStageDiffKeys.Add(dkey)) return 0;     // 该难度重复通关不再发石
            clearedStageDiffEntries = FromIdSet(clearedStageDiffKeys);
            RefreshChapterTruthAtDiff(chapter, difficulty);
        }
        else
        {
            clearedStages ??= new HashSet<string>();
            string key = chapter + "_" + stageIndex;
            if (!clearedStages.Add(key)) return 0;     // 重复通关不再发石
            clearedStageEntries = FromIdSet(clearedStages);
            // 【2026-11-05 两套集合拆分】每次写入关卡真源后，立刻重算该篇的「真通关 / 已解锁」，
            // 保证 MarkChapterCleared / 章节解锁判定拿到的都是最新真值（不依赖缓存时点）。
            RefreshChapterTruth(chapter);
        }
        int ch = chapter < 1 ? 1 : (chapter > 8 ? 8 : chapter);
        return TalentDefs.TalentStoneRewards.FirstClearStone(ch);
    }

    /// <summary>难度关卡的键格式："难度_篇_篇内小关0基"。</summary>
    public static string DiffStageKey(int difficulty, int chapter, int stageIndex)
        => difficulty + "_" + chapter + "_" + stageIndex;

    /// <summary>该关在指定难度下是否已通关（difficulty ≤ 0 走普通真源）。</summary>
    public bool HasStageClearedAtDiff(int chapter, int stageIndex0, int difficulty)
    {
        if (difficulty <= 0) return HasStageCleared(chapter, stageIndex0);
        return clearedStageDiffKeys != null
            && clearedStageDiffKeys.Contains(DiffStageKey(difficulty, chapter, stageIndex0));
    }

    /// <summary>该关宝箱奖励是否已领取（主线宝箱点击领奖用，2026-10-23）。</summary>
    public bool IsChestClaimed(int chapter, int stageIndex)
        => chestClaimedStages != null && chestClaimedStages.Contains(chapter + "_" + stageIndex);

    /// <summary>标记该关宝箱奖励已领取。返回 false = 之前已领过（防重复发奖）。</summary>
    public bool MarkChestClaimed(int chapter, int stageIndex)
    {
        chestClaimedStages ??= new HashSet<string>();
        if (!chestClaimedStages.Add(chapter + "_" + stageIndex)) return false;
        chestClaimedStageEntries = FromIdSet(chestClaimedStages);
        return true;
    }

    /// <summary>某章已首次通关的关卡数（冒险日志里程碑进度用）。</summary>
    public int ClearedStageCountInChapter(int chapter)
    {
        if (clearedStages == null || clearedStages.Count == 0) return 0;
        string prefix = chapter + "_";
        int n = 0;
        foreach (var k in clearedStages)
            if (!string.IsNullOrEmpty(k) && k.StartsWith(prefix)) n++;
        return n;
    }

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
        }
        dailyStageClearCount++;
        if (dailyStageClearCount >= DAILY_CLEAR_TASK_NEED && dailyClearTaskClaimDayKey != today)
        {
            dailyClearTaskClaimDayKey = today;
            return DAILY_CLEAR_TASK_EXP;
        }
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

    static List<IntIdEntry> FromIntIdSet(HashSet<int> set)
    {
        var list = new List<IntIdEntry>(set != null ? set.Count : 0);
        if (set == null) return list;
        foreach (int id in set)
            list.Add(new IntIdEntry { id = id });
        return list;
    }

    static HashSet<string> ToIdSet(List<StringIdEntry> list)
    {
        var set = new HashSet<string>();
        if (list == null) return set;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            set.Add(e.id);
        }
        return set;
    }

    /// <summary>带序版 ToIdSet：雇佣队列专用（2026-10-20 主人拍板），按落盘顺序还原，去空去重。</summary>
    static List<string> ToIdList(List<StringIdEntry> list)
    {
        var l = new List<string>();
        if (list == null) return l;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || string.IsNullOrEmpty(e.id) || l.Contains(e.id)) continue;
            l.Add(e.id);
        }
        return l;
    }

    /// <summary>写入 JSON 前调用：运行时 Dictionary/HashSet → List。</summary>
    public void SyncListsFromRuntime()
    {
        talents ??= new Dictionary<string, int>();
        unlockedLegendaryWeapons ??= new HashSet<string>();
        unlockedSkills ??= new HashSet<string>();
        shopPurchases ??= new Dictionary<string, int>();
        achievementProgress ??= new Dictionary<string, int>();
        completedAchievements ??= new HashSet<string>();
        claimedMilestoneIds ??= new HashSet<int>();
        seenMonsterIds ??= new HashSet<string>();
        viewedMonsterIds ??= new HashSet<string>();
        seenMercIds ??= new HashSet<string>();
        viewedMercIds ??= new HashSet<string>();
        unlockedMercIds ??= new HashSet<string>();
        mercDrawPool ??= new List<string>();
        clearedChapterIds ??= new HashSet<int>();
        seenAffixMonsterIds ??= new HashSet<string>();
        seenAffixKinds ??= new HashSet<string>();
        claimedCodexRewardIds ??= new HashSet<string>();
        defeatedMonsterIds ??= new HashSet<string>();
        claimedLogMileageLevels ??= new HashSet<int>();
        logMileageGrantedKeys ??= new HashSet<string>();
        unlockedWorldIds ??= new HashSet<string>();
        completedMainIds ??= new HashSet<string>();
        completedSideIds ??= new HashSet<string>();
        logFragments ??= new Dictionary<string, int>();
        completedLogAchIds ??= new HashSet<string>();
        claimedLogAchIds ??= new HashSet<string>();
        logAchProgress ??= new Dictionary<string, int>();
        unlockedTitleIds ??= new HashSet<string>();
        unlockedFrameIds ??= new HashSet<string>();
        unlockedSkinIds ??= new HashSet<string>();
        craftedFragmentRecipes ??= new HashSet<string>();
        mileageShopBought ??= new Dictionary<string, int>();
        mainQuestDone ??= new HashSet<string>();
        mainQuestCnt ??= new Dictionary<string, int>();
        mainQuestBase ??= new Dictionary<string, int>();

        talentEntries = new List<StringIntEntry>(talents.Count);
        foreach (var kv in talents)
            talentEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        unlockedLegendaryWeaponEntries = new List<StringIdEntry>(unlockedLegendaryWeapons.Count);
        foreach (string id in unlockedLegendaryWeapons)
            unlockedLegendaryWeaponEntries.Add(new StringIdEntry { id = id });

        unlockedSkillEntries = new List<StringIdEntry>(unlockedSkills.Count);
        foreach (string id in unlockedSkills)
            unlockedSkillEntries.Add(new StringIdEntry { id = id });

        // 【2026-12-13】上阵技能镜像（保序 → 直接照运行时列表顺序写）
        carriedSkillEntries = new List<StringIdEntry>(carriedSkills != null ? carriedSkills.Count : 0);
        if (carriedSkills != null)
        {
            for (int i = 0; i < carriedSkills.Count; i++)
                if (!string.IsNullOrEmpty(carriedSkills[i]))
                    carriedSkillEntries.Add(new StringIdEntry { id = carriedSkills[i] });
        }

        shopPurchaseEntries = new List<StringIntEntry>(shopPurchases.Count);
        foreach (var kv in shopPurchases)
            shopPurchaseEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        skillFragmentEntries = new List<StringIntEntry>(skillFragments.Count);
        foreach (var kv in skillFragments)
            skillFragmentEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        loginFlagEntries = new List<StringIntEntry>(loginFlags.Count);
        foreach (var kv in loginFlags)
            loginFlagEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        taskRewardClaimEntries = new List<StringIntEntry>(taskRewardClaimDay != null ? taskRewardClaimDay.Count : 0);
        if (taskRewardClaimDay != null)
            foreach (var kv in taskRewardClaimDay)
                taskRewardClaimEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        achievementProgressEntries = new List<StringIntEntry>(achievementProgress.Count);
        foreach (var kv in achievementProgress)
            achievementProgressEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        completedAchievementEntries = new List<StringIdEntry>(completedAchievements.Count);
        foreach (string id in completedAchievements)
            completedAchievementEntries.Add(new StringIdEntry { id = id });

        claimedMilestoneEntries = new List<IntIdEntry>(claimedMilestoneIds.Count);
        foreach (int id in claimedMilestoneIds)
            claimedMilestoneEntries.Add(new IntIdEntry { id = id });

        seenMonsterEntries = FromIdSet(seenMonsterIds);
        viewedMonsterEntries = FromIdSet(viewedMonsterIds);
        seenAffixMonsterEntries = FromIdSet(seenAffixMonsterIds);   // 【2026-11-03】词条怪提示已读镜像
        seenAffixKindEntries = FromIdSet(seenAffixKinds);   // 【2026-11-12】词条种类提示已读镜像
        seenMercEntries = FromIdSet(seenMercIds);
        viewedMercEntries = FromIdSet(viewedMercIds);
        unlockedMercEntries = FromIdSet(unlockedMercIds);
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        clearedChapterEntries = FromIntIdSet(clearedChapterIds);            // ① 已解锁镜像
        trulyClearedChapterEntries = FromIntIdSet(trulyClearedChapterIds);  // ② 真通关镜像（2026-11-05 两套集合）
        clearedSideIslandEntries = FromIntIdSet(clearedSideIslandIds);   // 【2026-10-23 合并方案】岛存档双写
        sideIslandGuideEntries = FromIntIdSet(sideIslandGuideIds);       // 【2026-10-26】支线岛指引已播双写
        finaleClearedEntries = FromIntIdSet(finaleClearedIds);           // 【2026-10-23 终章追查线】双写
        claimedCodexRewardEntries = FromIdSet(claimedCodexRewardIds);
        defeatedMonsterEntries = FromIdSet(defeatedMonsterIds);
        unlockedWorldEntries = FromIdSet(unlockedWorldIds);
        completedMainEntries = FromIdSet(completedMainIds);
        completedSideEntries = FromIdSet(completedSideIds);
        seenClueEntries = FromIdSet(seenClueIds);
        seenEndingEntries = FromIdSet(seenEndingIds);
        intruderStorySeenEntries = FromIdSet(intruderStorySeenKeys);   // 【批次4 T8】乱入/救场剧情已读镜像（双写口径，同 seenClue/seenEnding）
        logMileageGrantEntries = FromIdSet(logMileageGrantedKeys);

        claimedLogMileageLevelEntries = new List<IntIdEntry>(claimedLogMileageLevels.Count);
        foreach (int id in claimedLogMileageLevels)
            claimedLogMileageLevelEntries.Add(new IntIdEntry { id = id });

        logFragmentEntries = new List<StringIntEntry>(logFragments.Count);
        foreach (var kv in logFragments)
            logFragmentEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        clearedStageEntries = FromIdSet(clearedStages);
        chestClaimedStageEntries = FromIdSet(chestClaimedStages);
        clearedChapterDiffEntries = FromIdSet(clearedChapterDiffKeys);
        // 【2026-11-05 难度进度落盘（评审必修）】难度关卡真源也必须镜像回序列化字段，否则
        // 难度通关只存在运行时 HashSet，存档 → 重启后难度进度会丢。
        clearedStageDiffEntries = FromIdSet(clearedStageDiffKeys);

        mainQuestDoneEntries = FromIdSet(mainQuestDone);

        mainQuestCntEntries = new List<StringIntEntry>(mainQuestCnt.Count);
        foreach (var kv in mainQuestCnt)
            mainQuestCntEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        mainQuestBaseEntries = new List<StringIntEntry>(mainQuestBase.Count);
        foreach (var kv in mainQuestBase)
            mainQuestBaseEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        completedLogAchEntries = FromIdSet(completedLogAchIds);
        claimedLogAchEntries = FromIdSet(claimedLogAchIds);
        claimedMainQuestEntries = FromIdSet(claimedMainQuestIds);
        claimedSideIslandEntries = FromIntIdSet(claimedSideIslandIds);
        unlockedTitleEntries = FromIdSet(unlockedTitleIds);
        unlockedFrameEntries = FromIdSet(unlockedFrameIds);
        unlockedSkinEntries = FromIdSet(unlockedSkinIds);
        craftedFragmentRecipeEntries = FromIdSet(craftedFragmentRecipes);
        mileageShopBuyEntries = new List<StringIntEntry>(mileageShopBought.Count);
        foreach (var kv in mileageShopBought)
            mileageShopBuyEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        logAchProgressEntries = new List<StringIntEntry>(logAchProgress.Count);
        foreach (var kv in logAchProgress)
            logAchProgressEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        mercGrowItemEntries = new List<StringIntEntry>(mercGrowItems.Count);
        foreach (var kv in mercGrowItems)
            mercGrowItemEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-11-22 城镇入口 V1】大地图冷却镜像落盘（字典 → entries）
        slgPointCd ??= new Dictionary<string, int>();
        slgPointCdEntries = new List<StringIntEntry>(slgPointCd.Count);
        foreach (var kv in slgPointCd)
            slgPointCdEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-10-22 施工单 T7】局外星镜像落盘
        mercOutStars ??= new Dictionary<string, int>();
        mercOutStarEntries = new List<StringIntEntry>(mercOutStars.Count);
        foreach (var kv in mercOutStars)
            mercOutStarEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-11-26】佣兵等级镜像落盘（字典 → entries）
        mercLevels ??= new Dictionary<string, int>();
        mercLevelEntries = new List<StringIntEntry>(mercLevels.Count);
        foreach (var kv in mercLevels)
            mercLevelEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        // 【2026-11-28】佣兵战斗经验镜像落盘（字典 → entries）
        mercExp ??= new Dictionary<string, int>();
        mercExpEntries = new List<StringIntEntry>(mercExp.Count);
        foreach (var kv in mercExp)
            mercExpEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        // 【2026-10-26 信任交流】信任镜像落盘（字典 → entries）
        mercTrust ??= new Dictionary<string, int>();
        mercTrustEntries = new List<StringIntEntry>(mercTrust.Count);
        foreach (var kv in mercTrust)
            mercTrustEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-10-26 佣兵好感】镜像落盘（HashSet/字典 → entries）
        favorTalkedToday ??= new HashSet<string>();
        favorTalkedEntries = FromIdSet(favorTalkedToday);
        favorGifts ??= new Dictionary<string, int>();
        favorGiftEntries = new List<StringIntEntry>(favorGifts.Count);
        foreach (var kv in favorGifts)
            favorGiftEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        favorBondClearedIds ??= new HashSet<string>();
        favorBondClearedEntries = FromIdSet(favorBondClearedIds);

        // 【2026-10-23 施工单 T3】局外养成等级镜像落盘（字典 → entries）
        mercGrow ??= new Dictionary<string, MercGrowEntry>();
        mercGrowEntries = new List<MercGrowEntry>(mercGrow.Count);
        foreach (var kv in mercGrow)
        {
            if (kv.Value == null) continue;
            mercGrowEntries.Add(kv.Value);
        }

        townBagItemEntries = new List<StringIntEntry>(townBagItems.Count);
        foreach (var kv in townBagItems)
            townBagItemEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
    }

    static List<StringIdEntry> FromIdSet(HashSet<string> set)
    {
        var list = new List<StringIdEntry>(set != null ? set.Count : 0);
        if (set == null) return list;
        foreach (string id in set)
            list.Add(new StringIdEntry { id = id });
        return list;
    }

    /// <summary>带序版 FromIdSet：雇佣队列专用（2026-10-20 主人拍板），直接按列表顺序落盘，玩家上架顺序不丢。</summary>
    static List<StringIdEntry> FromIdList(List<string> ids)
    {
        var list = new List<StringIdEntry>(ids != null ? ids.Count : 0);
        if (ids == null) return list;
        for (int i = 0; i < ids.Count; i++)
            list.Add(new StringIdEntry { id = ids[i] });
        return list;
    }

    // === 宠物系统存档（2026-11-21 新增，最小增量；与佣兵好感互不干扰）===
    /// <summary>已解锁/已购买条目 id 列表（含本体与皮肤；默认狗由代码视为恒解锁，不入列）。</summary>
    public List<StringIdEntry> petUnlocked = new List<StringIdEntry>();
    /// <summary>当前上阵条目 id（本体或皮肤 id；空 = 未上阵）。</summary>
    public string petDeployedId = "";
    /// <summary>每只宠物的喂养次数（5 次/亲密度星，15 次满）；键 = 本体 id。</summary>
    public List<StringIntEntry> petFeedCounts = new List<StringIntEntry>();
    /// <summary>
    /// 宠物喂养随机属性加成（2026-11-22 新增）：每次喂养给攻/血/防其中一项 +1~3，累计落盘。
    /// 键 = 本体 id（皮肤与本体共享，口径同 petFeedCounts）。JsonUtility 自动序列化，无需镜像。
    /// </summary>
    public List<PetAttrBonusEntry> petAttrBonuses = new List<PetAttrBonusEntry>();
    /// <summary>累计看广告次数（灰狼解锁计数，与现有 adXxx 计数互不干扰）。</summary>
    public int petAdWatchCount = 0;
    /// <summary>满星礼物盒：上次领取的日期 key（跨天刷新，本地日期）。</summary>
    public string petGiftDayKey = "";
    /// <summary>【2026-11-25 主人「1天只弹1次 只弹3天」】角色页宠物/天赋箭头气泡：
    /// 最后一次弹出的日期 key（yyyyMMdd）+ 累计弹过的天数（满 3 天永久不弹）。JsonUtility 自动序列化。</summary>
    public string petTalentHintDayKey = "";
    public int petTalentHintDays = 0;
    /// <summary>测试用一键全解锁开关（只由宠物界面的调试按钮/F8 切换，正式包不暴露入口）。
    /// 打开时 IsPetUnlocked 恒真，关掉即回到真实存档解锁状态（不往 petUnlocked 里写脏数据）。
    /// ⚠ 读取处（IsPetUnlocked）也在 UNITY_EDITOR || DEVELOPMENT_BUILD 条件编译内：
    /// Release 正式包不会编译这段逻辑，字段值再真也无效。字段本身保留只为存档结构稳定（铁律 18 死字段不清理）。</summary>
    public bool petDebugAllUnlocked = false;

    /// <summary>宠物是否已解锁（默认狗恒解锁）。</summary>
    public bool IsPetUnlocked(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (petDebugAllUnlocked) return true;   // 测试开关：全部视为已解锁（Release 包不编译此行）
#endif
        if (id == "dog") return true;
        if (petUnlocked == null) return false;
        for (int i = 0; i < petUnlocked.Count; i++)
            if (petUnlocked[i] != null && petUnlocked[i].id == id) return true;
        return false;
    }

    /// <summary>解锁一只宠物（幂等；不自动存档，由调用方统一存）。</summary>
    public void UnlockPet(string id)
    {
        if (string.IsNullOrEmpty(id) || IsPetUnlocked(id)) return;
        petUnlocked ??= new List<StringIdEntry>();
        petUnlocked.Add(new StringIdEntry { id = id });
    }

    /// <summary>某本体已喂养次数（皮肤与本体共享，键统一用本体 id）。</summary>
    public int GetPetFeedCount(string bodyId)
    {
        if (string.IsNullOrEmpty(bodyId) || petFeedCounts == null) return 0;
        for (int i = 0; i < petFeedCounts.Count; i++)
            if (petFeedCounts[i] != null && petFeedCounts[i].id == bodyId) return petFeedCounts[i].value;
        return 0;
    }

    public void SetPetFeedCount(string bodyId, int n)
    {
        if (string.IsNullOrEmpty(bodyId)) return;
        petFeedCounts ??= new List<StringIntEntry>();
        for (int i = 0; i < petFeedCounts.Count; i++)
            if (petFeedCounts[i] != null && petFeedCounts[i].id == bodyId) { petFeedCounts[i].value = n; return; }
        petFeedCounts.Add(new StringIntEntry { id = bodyId, value = n });
    }

    /// <summary>某本体的喂养随机属性加成（只读；无记录返回空条目，调用方不持有引用）。</summary>
    public PetAttrBonusEntry GetPetAttrBonus(string bodyId)
    {
        if (string.IsNullOrEmpty(bodyId) || petAttrBonuses == null) return null;
        for (int i = 0; i < petAttrBonuses.Count; i++)
            if (petAttrBonuses[i] != null && petAttrBonuses[i].id == bodyId) return petAttrBonuses[i];
        return null;
    }

    /// <summary>
    /// 累加某本体的喂养属性加成（2026-11-22）。hp/atk/def 传增量（可为 0），皮肤与本体共享键由调用方保证。
    /// </summary>
    public void AddPetAttrBonus(string bodyId, int hp, int atk, int def)
    {
        if (string.IsNullOrEmpty(bodyId)) return;
        petAttrBonuses ??= new List<PetAttrBonusEntry>();
        var e = GetPetAttrBonus(bodyId);
        if (e == null)
        {
            e = new PetAttrBonusEntry { id = bodyId };
            petAttrBonuses.Add(e);
        }
        e.hp += hp;
        e.atk += atk;
        e.def += def;
    }

    // === 动态难度状态（2026-11-22 新增；真源与唯一计算出口 = AdaptiveDifficulty）===
    /// <summary>按关卡 key 的连续失败次数（key 形如 Normal_0_1_2 / rift_35）。成功后清零。</summary>
    public List<StringIntEntry> adaptiveFailStreak = new List<StringIntEntry>();
    /// <summary>
    /// 橡皮筋阶段，<b>按玩法 mode 各存一份</b>（2026-11-22 主人拍板隔离）：
    /// 活动副本/裂隙通关只推进自己那份，不会污染主线后续难度。
    /// </summary>
    public List<AdaptiveRubberEntry> adaptiveRubber = new List<AdaptiveRubberEntry>();
    /// <summary>强武器送暖剩余局数（进本消耗 1）。</summary>
    public int adaptiveWeaponEaseRuns = 0;

    // === 挂机宝箱系统（2026-12-19 主人拍板，小游戏端）===
    // 旧档缺字段时 JsonUtility 反序列化留默认 0，不报错（口径同安卓端 idleChest*）。
    /// <summary>挂机宝箱进度 0~100（攒满 30 分钟可领，唯一标尺见 IdleConfig.ChestProgressMax）。</summary>
    public float idleChestProgress = 0f;
    /// <summary>挂机宝箱经验池（按挂机时间累积，领取时按人头平分，不直接发角色）。</summary>
    public int idleChestExp = 0;
    /// <summary>挂机宝箱待领取钻石（按挂机时间概率累积，领取时发放）。</summary>
    public int idleChestPendingDiamond = 0;
    /// <summary>挂机宝箱待领取装备（EquipInstance 实例，领取时走 ItemGrantSystem.GrantEquipInstance 入仓）。</summary>
    public List<EquipInstance> idleChestPendingEquips = new List<EquipInstance>();
    /// <summary>挂机宝箱待领取徽记（id=badge:职业:档位，领取时入 MercGrowInventory）。</summary>
    public List<StringIntEntry> idleChestPendingBadges = new List<StringIntEntry>();
    /// <summary>上次装备掉落时间（Unix 秒，装备产能窗口约束用）。</summary>
    public long idleChestLastEquipTick = 0;
    /// <summary>上次挂机 tick 时间（Unix 秒，离线补算兜底真源）。</summary>
    public long idleChestLastTickUtc = 0;
    /// <summary>挂机宝箱累计已领取次数（仅统计/任务用，不再限制领取次数）。</summary>
    public int idleChestClaimCount = 0;
    /// <summary>上次收取时间（Unix 秒，冷却判定用）。</summary>
    public long idleChestLastClaimUtc = 0;
    /// <summary>【2026-12-25】本轮挂机累计时长（秒，0~最大挂机8小时 OfflineCapSeconds，领取成功后重计）。</summary>
    public long idleChestAccumSeconds = 0;
}

[Serializable]
public class ChapterClearCountEntry
{
    public int chapter;
    public int clearCount;
}

[Serializable]
public class ChapterGridExploreEntry
{
    public int chapter;
    public int visitedCount;
    public int totalWalkable;
    public bool chestClaimed;
}

/// <summary>【12-05】取某章格子地图探索度条目（无记录返回 null）。小游戏端无格子地图，恒返回 null。</summary>
public static partial class SaveDataGridExplore
{
    public static ChapterGridExploreEntry GetGridExploreEntry(this SaveData data, int chapter)
    {
        return data.chapterGridExplore != null ? data.chapterGridExplore.Find(e => e.chapter == chapter) : null;
    }
}

[Serializable]
public class TownLevel
{
    public int blacksmith = 1;
    public int tavern = 1;
    public int altar = 1;
    public int farm = 1;
}

[Serializable]
public class EquipmentData
{
    public string equipId;
    public int rarity;
    public int star;
    public int requireLevel;
    public List<AttrBonusData> attrBonus = new List<AttrBonusData>();
    public List<string> tags = new List<string>();
    public bool isLegacy;

    // === 装备持久化（T1）：所有枚举字段存 int，字段初始化给默认值兼容老档 ===
    public int job = -1;
    public int qualityScore = 0;
    public int enhanceLevel = 0;
    public int baseAttrCount = 0;
    /// <summary>该装备已洗练次数（2026-12-27 按单件装备累加洗练石消耗；JsonUtility 旧档缺省 0）。</summary>
    public int reforgeCount = 0;
    /// <summary>掉落来源章节（1~8，2026-12-27 词条池统一：洗炼按它取池；JsonUtility 旧档缺省 0 → 回退玩家当前章）。</summary>
    public int sourceChapter = 0;
    public int gridWidth = 0;
    public int gridHeight = 0;
    public int slotType = 0;
    public int weaponType = 0;
    public int weaponHand = 0;
    public int weaponKindOverride = -1;
    public int weaponAttackType = 0;
    public int armorPrefix = 0;
    public string equipName = "";
    public string appearanceId = "";
    public string spumNameOverride = "";
    public string grantSkillId = "";
    public List<EnchantData> enchants = new List<EnchantData>();
    public List<AttrBonusData> skillPassives = new List<AttrBonusData>();
    public AttrBonusData globalBonus;
}

[Serializable]
public class AttrBonusData
{
    public AttrType attrType;
    public float value;
    public bool isPercent;
    /// <summary>核心词条打标（2026-12-11 洗练）：UI 据此上橙金★色 + 呼吸放大。JsonUtility 老档缺字段默认 false。
    /// 2026-12-27 起 = 该词条为传奇词条（见 affixQuality）。</summary>
    public bool isCore;
    /// <summary>词条品质（2026-12-27 词条池统一）：1 普通 / 2 优秀 / 3 稀有 / 4 史诗 / 5 传奇（与 Rarity 同号）；
    /// 0 = 老档词条或非随机词条（主属性 / 被动 / 全局加成）。</summary>
    public int affixQuality = 0;
}

[Serializable]
public class MercenaryData
{
    /// <summary>形象/预制体模板 ID（如 gongshou101），可重复招募同一模板</summary>
    public string mercId;
    /// <summary>展示姓名（同形象可不同名）</summary>
    public string displayName;
    /// <summary>外号 / 称号</summary>
    public string nickname;
    /// <summary>花名册 HireId（H001…）</summary>
    public string hireId;
    /// <summary>实例唯一 ID，名册可有多条同 mercId</summary>
    public string uid;
    public int favorLevel;
    public int level;
    /// <summary>星级 1～5</summary>
    public int star = 1;
    /// <summary>
    /// 局外升星（2026-10-22 施工单 T7）：1~MercStarDefs.MaxOutStar=4，默认 1（获得时 1 星，2026-11-30 拍板）。
    /// ⚠ 与局内 star（1~5，局内升星卡体系）是两套，绝不混用；权威存储 = SaveData.mercOutStars（hireId 键），
    /// 本字段供已有 MercenaryData 实例（hiredMercs 等）随单携带。
    /// </summary>
    public int outStar = 1;
    /// <summary>佩戴主动技能（SK 系列；普通佣兵可为空）</summary>
    public string skillId;
    /// <summary>佩戴被动技能（SK 系列；稀有佣兵可为空）</summary>
    public string passiveSkillId;
}
