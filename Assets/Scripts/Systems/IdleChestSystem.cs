using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统（2026-12-19 建，小游戏端）。
/// <para>职责只有一件：累积挂机时长 → 满 15 分钟可领 → 领取发六类资源。</para>
/// <para>纯静态逻辑类：不碰 MonoBehaviour、不碰 BattleManager、不进战斗场景。
/// 累积速率由当前主线章节决定（k = 1 + 0.3×(chapter−1)，金币/经验随 k 缩放）。</para>
/// <para>数值全部读 IdleConfig（唯一真源），本文件不写死任何数值。</para>
/// </summary>
public static partial class IdleChestSystem
{
    /// <summary>宝箱进度 0~100（15 分钟满，满即可领）。</summary>
    public static float Progress { get; private set; }

    /// <summary>宝箱累积的经验池（领取时按人头平分，12-09 口径）。</summary>
    public static int PendingExp { get; private set; }

    // 【2026-12-19 主人口径】概率项（钻石/装备/徽记）按挂机时间累积进宝箱：
    // 点开宝箱弹窗时已累积的都要出现，领取时一次性发放（不在领取时重 roll）。
    /// <summary>待领取钻石（按挂机时间概率累积）。</summary>
    public static int PendingDiamond { get; private set; }
    /// <summary>待领取装备实例（按挂机时间概率累积，品质封顶稀有）。</summary>
    public static readonly List<EquipInstance> PendingEquips = new List<EquipInstance>();
    /// <summary>待领取徽记（id=badge:职业:档位 → 数量）。</summary>
    public static readonly Dictionary<string, int> PendingBadges = new Dictionary<string, int>();

    /// <summary>已收取次数（0~3，3 次收完不再可收）。</summary>
    public static int ClaimCount { get; private set; }

    /// <summary>上次收取时间（Unix 秒），冷却判定用。</summary>
    public static long LastClaimTimeUtc { get; private set; }

    /// <summary>是否冷却中（收取后冷却未结束）。</summary>
    public static bool IsCoolingDown
    {
        get
        {
            if (ClaimCount == 0 || LastClaimTimeUtc == 0) return false;
            long cooldown = ClaimCount == 1 ? IdleConfig.QuickCooldownSec : IdleConfig.FullCooldownSec;
            return NowUtc < LastClaimTimeUtc + cooldown;
        }
    }

    /// <summary>冷却剩余秒数（仅 IsCoolingDown=true 时有意义）。</summary>
    public static long CoolingDownRemainSec
    {
        get
        {
            if (!IsCoolingDown) return 0;
            long cooldown = ClaimCount == 1 ? IdleConfig.QuickCooldownSec : IdleConfig.FullCooldownSec;
            return LastClaimTimeUtc + cooldown - NowUtc;
        }
    }

    /// <summary>是否有奖励可领（进度满 + 未收完 + 不在冷却中）。</summary>
    public static bool HasReward => Progress >= IdleConfig.ChestProgressMax && ClaimCount < IdleConfig.MaxClaimCount && !IsCoolingDown;

    /// <summary>上次累积时间（Unix 秒），离线补算用。</summary>
    public static long LastTickUtc { get; private set; }

    /// <summary>上次装备掉落时间（Unix 秒，产能窗口约束用）。</summary>
    public static long LastEquipTick { get; private set; }

    /// <summary>当前主线章节（ChapterManager 唯一真源；取不到按第 1 章）。</summary>
    public static int Chapter => ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;

    /// <summary>章节进度系数 k = 1 + α×(chapter−1)（金币/经验产出缩放）。</summary>
    public static float K => IdleConfig.ChapterK(Chapter);

    /// <summary>每秒进度增量（0~100 标尺 / 15 分钟）。</summary>
    static float PerSecond => IdleConfig.ChestProgressMax / IdleConfig.ChestReadySeconds;

    /// <summary>每秒经验增量（基准 ChestExp / 满箱秒数，随 k 缩放）。</summary>
    static int ExpPerSecond => Mathf.Max(1, Mathf.RoundToInt(IdleConfig.ChestExp / IdleConfig.ChestReadySeconds * K));

    /// <summary>当前 Unix 秒（离线补算与产能窗口共用时钟源）。</summary>
    public static long NowUtc => System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>
    /// 累积宝箱进度与经验（由 IdleDriver 每秒调用）。
    /// 经验只进池，不直接发角色——领取时才按人头平分。
    /// </summary>
    public static void AddProgress(float progressDelta, int expDelta)
    {
        if (progressDelta <= 0f && expDelta <= 0) return;
        if (progressDelta > 0f)
            Progress = Mathf.Min(Progress + progressDelta, IdleConfig.ChestProgressMax);
        if (expDelta > 0) PendingExp += expDelta;
        LastTickUtc = NowUtc;
    }

    /// <summary>
    /// 在线一秒 tick（IdleDriver 调用）：进度 + 经验 + 概率项累积。
    /// 装备累积单独走 AccumulateEquip（受产能窗口约束，间隔 ≥ EquipSpacingSec）。
    /// </summary>
    public static void TickOnline()
    {
        AddProgress(PerSecond, ExpPerSecond);
        AccumulateProbabilistic();
    }

    /// <summary>
    /// 离线补算：按离线秒数累积进度与经验（封顶 8 小时）。
    /// 由 IdleDriver 进场景时调用（微信小游戏切后台/杀进程的兜底真源 = LastTickUtc）。
    /// </summary>
    public static void CatchUpOffline(long offlineSeconds)
    {
        if (offlineSeconds <= 0) return;
        long capped = System.Math.Min(offlineSeconds, IdleConfig.OfflineCapSeconds);
        AddProgress(PerSecond * capped, ExpPerSecond * (int)capped);
    }

    /// <summary>
    /// 【2026-12-19 主人口径】概率项按挂机时间累积进宝箱：
    /// 每秒按「单次领取概率 ÷ 满箱秒数」捧点，期望口径 = 每 15 分钟一次 roll。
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
