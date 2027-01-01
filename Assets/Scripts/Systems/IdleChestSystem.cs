using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统（2026-12-19 建，小游戏端）。
/// <para>职责只有一件：累积挂机时长 → 攒满 30 分钟可领（领取后重新攒半小时）→ 领取发六类资源。</para>
/// <para>纯静态逻辑类：不碰 MonoBehaviour、不碰 BattleManager、不进战斗场景。
/// 累积速率由当前主线章节决定（k = 1 + 0.3×(chapter−1)，金币/经验随 k 缩放）。</para>
/// <para>数值全部读 IdleConfig（唯一真源），本文件不写死任何数值。</para>
/// </summary>
public static partial class IdleChestSystem
{
    /// <summary>宝箱进度 0~100（攒满 ChestReadyMin 30 分钟满，满即可领；领取后归零重计）。</summary>
    public static float Progress { get; private set; }

    /// <summary>宝箱累积的经验池（领取时按人头平分，12-09 口径）。</summary>
    public static int PendingExp { get; private set; }

    // 【2026-12-31】经验小数累加器：每秒 0.12 点攒够 1 点才进 PendingExp（不丢小数、不钳成 1/秒）
    static float _expCarry;

    // 【2026-12-19 主人口径】概率项（钻石/装备/徽记）按挂机时间累积进宝箱：
    // 点开宝箱弹窗时已累积的都要出现，领取时一次性发放（不在领取时重 roll）。
    /// <summary>待领取钻石（按挂机时间概率累积）。</summary>
    public static int PendingDiamond { get; private set; }
    /// <summary>待领取装备实例（按挂机时间概率累积，品质封顶稀有）。</summary>
    public static readonly List<EquipInstance> PendingEquips = new List<EquipInstance>();
    /// <summary>待领取徽记（id=badge:职业:档位 → 数量）。</summary>
    public static readonly Dictionary<string, int> PendingBadges = new Dictionary<string, int>();

    /// <summary>累计已领取次数（仅统计/任务用，不再限制领取次数）。</summary>
    public static int ClaimCount { get; private set; }

    /// <summary>上次收取时间（Unix 秒），冷却判定用。</summary>
    public static long LastClaimTimeUtc { get; private set; }

    /// <summary>【2026-12-25】本轮挂机已累计秒数（0~OfflineCapSeconds 最大挂机 8 小时，领取成功后归零重计）。</summary>
    public static long AccumulatedSeconds { get; private set; }

    /// <summary>是否已达最大挂机时长（8 小时），到顶后在线/离线都不再累积。</summary>
    public static bool IsMaxIdleReached => AccumulatedSeconds >= IdleConfig.OfflineCapSeconds;

    /// <summary>【2026-12-25 主人拍板】是否还在攒奖励（收取后需重新攒满 ChestReadyMin 半小时）。</summary>
    public static bool IsCoolingDown => !HasReward;

    /// <summary>距离下次可领还剩多少秒（未就绪时有意义，就绪为 0）。</summary>
    public static long CoolingDownRemainSec => HasReward ? 0 : RewardReadyRemainSec;

    /// <summary>距离攒满半小时还剩多少秒。</summary>
    public static long RewardReadyRemainSec
    {
        get
        {
            float ratioLeft = Mathf.Clamp01(1f - Progress / IdleConfig.ChestProgressMax);
            return Mathf.CeilToInt(ratioLeft * IdleConfig.ChestReadySeconds);
        }
    }

    /// <summary>【2027-01-01 主人「史莱姆农场往后开启」】挂机宝箱随史莱姆农场开放：**通关第 1 章第 5 关**才开
    /// （判定唯一出口 = <see cref="FeatureUnlock.SlimeFarmOpen"/>，与史莱姆农场 / 自动战斗同门槛）。
    /// 未解锁前不累积、不读旧档进度、不可领 —— 否则 D1 玩满 30 分钟领一箱（第 1 章 216 经验）就从 5 级 99/109 冲到 8 级，
    /// D1「差一点」钩子作废；解锁瞬间从 0 开始攒，正好接「明天登录领挂机补满升 6 级」。</summary>
    public static bool Unlocked
    {
        get
        {
            var data = SaveSystem.Instance?.Data;
            return data != null && FeatureUnlock.SlimeFarmOpen(data);
        }
    }

    /// <summary>【2026-12-25 主人拍板】只要有攒满的奖励就可以领（不限次数、不收钻石、无独立冷却）；
    /// 领取后 Progress 归零，需重新攒满 30 分钟才有下一份奖励。未解锁（未通关第 5 关）恒 false。</summary>
    public static bool HasReward => Unlocked && Progress >= IdleConfig.ChestProgressMax;

    /// <summary>上次累积时间（Unix 秒），离线补算用。</summary>
    public static long LastTickUtc { get; private set; }

    /// <summary>上次装备掉落时间（Unix 秒，产能窗口约束用）。</summary>
    public static long LastEquipTick { get; private set; }

    /// <summary>当前主线章节（ChapterManager 唯一真源；取不到按第 1 章）。</summary>
    public static int Chapter => ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;

    /// <summary>章节进度系数 k = 1 + α×(chapter−1)（金币/经验产出缩放）。</summary>
    public static float K => IdleConfig.ChapterK(Chapter);

    /// <summary>每秒进度增量（0~100 标尺 / 满箱秒数 ChestReadySeconds）。</summary>
    static float PerSecond => IdleConfig.ChestProgressMax / IdleConfig.ChestReadySeconds;

    /// <summary>每秒经验增量（基准 ChestExp / 满箱秒数，随 k 缩放 × 前期衰减 IdleExpEarlyDampen）。
    /// 【2026-12-29】前期（第1~5章）经验按章节压低，防挂机把前期升级冲太快；第6章起衰减=1 与原设计持平。
    /// 【2026-12-31】改浮点速率 + 小数累加：原 Mathf.Max(1, RoundToInt(...)) 把第1章 0.12/秒 钳成 1/秒（放大 8.3 倍）。</summary>
    static float ExpPerSecond => IdleConfig.ChestExp / IdleConfig.ChestReadySeconds * K * IdleConfig.IdleExpEarlyDampen(Chapter);

    /// <summary>当前 Unix 秒（离线补算与产能窗口共用时钟源）。</summary>
    public static long NowUtc => System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>
    /// 累积宝箱进度与经验（由 IdleDriver 每秒调用）。
    /// 经验只进池，不直接发角色——领取时才按人头平分。
    /// </summary>
    public static void AddProgress(float progressDelta, float expDelta)
    {
        if (progressDelta <= 0f && expDelta <= 0f) return;
        if (progressDelta > 0f)
            Progress = Mathf.Min(Progress + progressDelta, IdleConfig.ChestProgressMax);
        if (expDelta > 0f) AddExp(expDelta);
        LastTickUtc = NowUtc;
    }

    static void AddExp(float amount)
    {
        _expCarry += amount;
        int whole = (int)_expCarry;
        if (whole <= 0) return;
        _expCarry -= whole;
        PendingExp += whole;
    }

    /// <summary>金币每小时产出（GoldPerMin×60×k）。</summary>
    public static int GoldPerHour => Mathf.RoundToInt(IdleConfig.GoldPerMin * 60f * K);

    /// <summary>【2026-12-26 主人口径】每 5 分钟一份的金币产出（面板公示与 ClaimCore 发放同源）。</summary>
    public static int GoldPerClaim => Mathf.RoundToInt(IdleConfig.GoldPerMin * IdleConfig.ChestReadyMin * K);

    /// <summary>经验池每小时产出（与实际每秒 tick 的 ExpPerSecond×3600 完全同源，不虚标）。</summary>
    public static int ExpPerHour => Mathf.RoundToInt(ExpPerSecond * 3600f);

    /// <summary>
    /// 在线一秒 tick（IdleDriver 调用）：进度 + 经验 + 概率项累积。
    /// 装备累积单独走 AccumulateEquip（受产能窗口约束，间隔 ≥ EquipSpacingSec）。
    /// 【2026-12-25】累计满最大挂机时长（8 小时）后停止累积，并刷新 LastTickUtc 防离线重复补算。
    /// </summary>
    public static void TickOnline()
    {
        if (!Unlocked)   // 【2027-01-01】未通关第 5 关不累积；推进时间戳，解锁瞬间不从旧时间戳补算
        {
            LastTickUtc = NowUtc;
            return;
        }
        if (IsMaxIdleReached)
        {
            LastTickUtc = NowUtc;
            return;
        }
        AddProgress(PerSecond, ExpPerSecond);
        AccumulateProbabilistic();
        AccumulatedSeconds = System.Math.Min(IdleConfig.OfflineCapSeconds, AccumulatedSeconds + 1);
    }

    /// <summary>
    /// 离线补算：按离线秒数累积进度与经验（本轮累计封顶 8 小时，含离线前已累计的部分）。
    /// 由 IdleDriver 进场景时调用（微信小游戏切后台/杀进程的兜底真源 = LastTickUtc）。
    /// </summary>
    public static void CatchUpOffline(long offlineSeconds)
    {
        if (!Unlocked)   // 【2027-01-01】未通关第 5 关不补算离线挂机（解锁时从 0 起攒）
        {
            LastTickUtc = NowUtc;
            return;
        }
        if (offlineSeconds <= 0) return;
        long room = System.Math.Max(0L, IdleConfig.OfflineCapSeconds - AccumulatedSeconds);
        long capped = System.Math.Min(offlineSeconds, room);
        AccumulatedSeconds += capped;
        AddProgress(PerSecond * capped, ExpPerSecond * capped);
        LastTickUtc = NowUtc;   // capped=0（已满8h）时也要推进时间戳，避免重进反复补算同一批离线秒数
    }

    /// <summary>
    /// 【2026-12-19 主人口径】概率项按挂机时间累积进宝箱：
    /// 每秒按「单次领取概率 ÷ 满箱秒数」捧点，期望口径 = 每满箱一次 roll。
    /// 由 IdleDriver 每秒调用（含在线 tick）。
    /// </summary>
    public static void AccumulateProbabilistic()
    {
        float perSec = 1f / IdleConfig.ChestReadySeconds;

        // 钻石（概率公示：DiamondChance÷900 每秒，命中 1~DiamondMax）
        if (Random.value < IdleConfig.DiamondChance * perSec)
            PendingDiamond += Random.Range(1, IdleConfig.DiamondMax + 1);

        // 徽记（概率公示：BadgeChance÷900 每秒，命中 1~3，6 职业等权）
        if (Random.value < IdleConfig.BadgeChance * perSec)
        {
            string jobKey = MercGrowInventory.BadgeJobKeys[Random.Range(0, MercGrowInventory.BadgeJobKeys.Length)];
            string tier = Random.value < 0.9f ? "普通" : "稀有";
            int n = tier == "稀有" ? Random.Range(1, 3) : Random.Range(1, 4);
            string id = MercGrowInventory.BadgeId(jobKey, tier);
            PendingBadges[id] = PendingBadges.TryGetValue(id, out int cur) ? cur + n : n;
        }
    }
}
