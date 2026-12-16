using UnityEngine;

/// <summary>
/// 【2026-12-16 主人拍板「局内取消抽奖、改杀怪掉装备」】击杀掉落数值<b>唯一真源</b>。
///
/// <para>口径（2026-12-16 主人拍板，见 <c>Docs/局内杀怪掉落_待办任务清单_2026-12-16.md</c> §三）：
/// 小怪 6% 掉 1 件（普通 70% / 优秀 30%，只保留比当前同槽更好的，否则折强化石）；
/// 精英 100% 掉 1 件（稀有 85% / 传说 15%，bonusStar=1）；
/// 小 Boss（关 5）100% 掉 1 件（稀有 85% / 传说 15%，bonusStar=2）；
/// 大 Boss（关 10）100% 掉 2 件（稀有 70% / 传说 30%，bonusStar=2）。</para>
///
/// <para><b>模式门（主人 12-16 拍板「引导特殊处理 掉落，竞技场和裂隙不掉」）：</b>
/// · 正式主线（<see cref="BattleManager.IsFormalMainRun"/>）→ 击杀掉落（<see cref="IsKillDropAllowed"/>）；
/// · 引导局（<see cref="BattleManager.IsTutorialRun"/>）→ <b>特殊处理</b>：击杀不随机掉（保证「每次引导战力一样」），
///   改为「打第 2 个怪必掉 1 件」（<see cref="TUTORIAL_KILL_DROP_INDEX"/> / <see cref="IsTutorialKillDrop"/>），
///   第二、三拍脚本掉落（TutorialDirector 的 <c>CoMidBattleDraft</c> → <c>CoTutorialDropBeat</c>）照旧各掉一件
///   （<see cref="IsDropModeAllowed"/> 放行、<see cref="IsKillDropAllowed"/> 拦截随机击杀掉落）；
/// · 竞技场 / 无限裂隙 / 资源副本 / 羁绊本 / 支线岛 / 终章 / 执照考核 → 一律不掉（沿用各自既有产出口径）。</para>
///
/// <para>改数值只改本文件；掉落生成与生效链在 <c>BattleManager.EquipDrop.cs</c>。</para>
/// </summary>
public static class EquipDropDefs
{
    /// <summary>掉落档位（按怪物类型分四档，决定掉率 / 件数 / 品质 / bonusStar）。</summary>
    public enum Tier
    {
        None = 0,
        /// <summary>普通小怪。</summary>
        NormalMob = 1,
        /// <summary>精英（波内精英，含精英关）。</summary>
        Elite = 2,
        /// <summary>小 Boss（章内第 5 关，stageIdx0 = 4，BossKindOfStage == 1）。</summary>
        MiniBoss = 3,
        /// <summary>大 Boss（章末第 10 关，stageIdx0 = 9，BossKindOfStage == 2）。</summary>
        BigBoss = 4,
    }

    // ============================================================
    // 一、小怪（低概率掉普通 / 优秀，只保留严格变强件，否则折强化石）
    // ============================================================
    /// <summary>小怪掉率（6%）。</summary>
    public const float NORMAL_DROP_CHANCE = 0.06f;
    /// <summary>小怪掉件数（1 件）。</summary>
    public const int NORMAL_DROP_COUNT = 1;
    /// <summary>小怪掉出的装备里「优秀（绿）」占比（30%），其余 70% 为普通（白）。</summary>
    public const float NORMAL_UNCOMMON_RATE = 0.30f;

    // ============================================================
    // 二、精英（必掉 1 件，至少稀有，15% 传说，bonusStar = 1）
    // ============================================================
    public const float ELITE_DROP_CHANCE = 1f;
    public const int ELITE_DROP_COUNT = 1;
    /// <summary>精英掉出传说占比（15%），其余 85% 为稀有。</summary>
    public const float ELITE_LEGEND_RATE = 0.15f;
    public const int ELITE_BONUS_STAR = 1;

    // ============================================================
    // 三、小 Boss（关 5；必掉 1 件，至少稀有，15% 传说，bonusStar = 2）
    // ============================================================
    public const float MINI_BOSS_DROP_CHANCE = 1f;
    public const int MINI_BOSS_DROP_COUNT = 1;
    public const float MINI_BOSS_LEGEND_RATE = 0.15f;
    public const int MINI_BOSS_BONUS_STAR = 2;

    // ============================================================
    // 四、大 Boss（关 10；必掉 2 件，至少稀有，30% 传说，bonusStar = 2）
    // ============================================================
    public const float BIG_BOSS_DROP_CHANCE = 1f;
    public const int BIG_BOSS_DROP_COUNT = 2;
    public const float BIG_BOSS_LEGEND_RATE = 0.30f;
    public const int BIG_BOSS_BONUS_STAR = 2;

    // ============================================================
    // 五、品质封顶 / 过滤口径
    // ============================================================
    /// <summary>
    /// 传说最低章节（第 2 章起才出传说）：与 <c>RiftEquipGenerator.RollRarity</c> 的「第 1 章传奇恒 0」
    /// 同一口径；第一章的传说档位在这里降为稀有（配合 <c>capToMilestone:true</c> 保证第一章不出超里程武器）。
    /// </summary>
    public const int LEGEND_MIN_CHAPTER = 2;

    /// <summary>品质 ID 常量（与 <c>RiftEquipGenerator</c> 的 rarity.Id 同一套字面量）。</summary>
    public const string RARITY_NORMAL = "NORMAL";
    public const string RARITY_UNCOMMON = "UNCOMMON";
    public const string RARITY_RARE = "RARE";
    public const string RARITY_LEGEND = "LEGEND";

    // ============================================================
    // 六、引导局特殊处理（2026-12-16 主人拍板「装备改成打第二个怪掉落 第二波照常可以再掉一个」）
    // ============================================================
    /// <summary>引导局：打第几个怪必掉 1 件（1-based，当前第 2 个）。</summary>
    public const int TUTORIAL_KILL_DROP_INDEX = 2;

    /// <summary>
    /// 引导局击杀掉落门：打第 <paramref name="killIndex"/> 个怪（1-based）是否必掉 1 件。
    /// 只引导局生效（竞技场 / 裂隙一律不掉）；引导局其余击杀不随机掉（保证引导每次战力一致），
    /// 第二、三拍照旧走脚本掉落拍（<c>CoTutorialDropBeat</c>）。
    /// </summary>
    public static bool IsTutorialKillDrop(BattleManager bm, int killIndex)
    {
        if (bm == null || !bm.IsTutorialRun) return false;
        if (bm.IsArena || bm.IsEndlessRift) return false;
        return killIndex == TUTORIAL_KILL_DROP_INDEX;
    }

    // ============================================================
    // 模式门
    // ============================================================

    /// <summary>
    /// 本局是否允许<b>击杀随机掉落</b>：只正式主线（Normal 模式）。
    /// 引导局走「打第 2 个怪必掉 + 脚本掉落拍」（不随机），竞技场 / 裂隙 / 资源副本 / 羁绊 / 支线岛 / 终章 / 考核一律不掉。
    /// </summary>
    public static bool IsKillDropAllowed(BattleManager bm)
    {
        if (bm == null) return false;
        if (bm.IsTutorialRun || bm.IsArena || bm.IsEndlessRift) return false;
        return bm.IsFormalMainRun;
    }

    /// <summary>
    /// 本局是否属于「新掉落口径」模式（正式主线 + 引导局）。
    /// 引导局用它放行脚本掉落拍（<c>CoMidBattleDraft</c> 的掉落分支），不代表允许击杀随机掉落。
    /// </summary>
    public static bool IsDropModeAllowed(BattleManager bm)
    {
        if (bm == null) return false;
        if (bm.IsArena || bm.IsEndlessRift) return false;
        return bm.IsFormalMainRun || bm.IsTutorialRun;
    }

    // ============================================================
    // 档位判定与数值查询
    // ============================================================

    /// <summary>
    /// 按怪物类型 + 当前关位（0-based，<see cref="ActProgressionDefs.BossKindOfStage"/> 同一口径）判档位。
    /// Boss 优先于精英（Boss 波可能同时带精英标记，与佣兵币 / 天赋石同款判定结构）。
    /// </summary>
    public static Tier TierOf(Monster m, int stageIdx0)
    {
        if (m == null) return Tier.None;
        if (m.IsBossUnit)
            return ActProgressionDefs.BossKindOfStage(stageIdx0) == 2 ? Tier.BigBoss : Tier.MiniBoss;
        if (m.IsEliteWave) return Tier.Elite;
        return Tier.NormalMob;
    }

    /// <summary>该档位掉率（0~1）。</summary>
    public static float DropChanceOf(Tier tier)
    {
        switch (tier)
        {
            case Tier.NormalMob: return NORMAL_DROP_CHANCE;
            case Tier.Elite: return ELITE_DROP_CHANCE;
            case Tier.MiniBoss: return MINI_BOSS_DROP_CHANCE;
            case Tier.BigBoss: return BIG_BOSS_DROP_CHANCE;
            default: return 0f;
        }
    }

    /// <summary>该档位掉件数。</summary>
    public static int DropCountOf(Tier tier)
    {
        switch (tier)
        {
            case Tier.NormalMob: return NORMAL_DROP_COUNT;
            case Tier.Elite: return ELITE_DROP_COUNT;
            case Tier.MiniBoss: return MINI_BOSS_DROP_COUNT;
            case Tier.BigBoss: return BIG_BOSS_DROP_COUNT;
            default: return 0;
        }
    }

    /// <summary>该档位的强化星级加成（透传 <c>bonusStar</c>，与关卡结算掉落同一口径）。</summary>
    public static int BonusStarOf(Tier tier)
    {
        switch (tier)
        {
            case Tier.Elite: return ELITE_BONUS_STAR;
            case Tier.MiniBoss: return MINI_BOSS_BONUS_STAR;
            case Tier.BigBoss: return BIG_BOSS_BONUS_STAR;
            default: return 0;
        }
    }

    /// <summary>
    /// 按档位掷本次掉落的品质 ID（<c>NORMAL/UNCOMMON/RARE/LEGEND</c>）。
    /// 第一章不出传说（<see cref="LEGEND_MIN_CHAPTER"/>）：传说档位降为稀有。
    /// </summary>
    public static string RollRarityId(Tier tier, int chapter)
    {
        string id;
        switch (tier)
        {
            case Tier.NormalMob:
                id = Random.value < NORMAL_UNCOMMON_RATE ? RARITY_UNCOMMON : RARITY_NORMAL;
                break;
            case Tier.Elite:
                id = Random.value < ELITE_LEGEND_RATE ? RARITY_LEGEND : RARITY_RARE;
                break;
            case Tier.MiniBoss:
                id = Random.value < MINI_BOSS_LEGEND_RATE ? RARITY_LEGEND : RARITY_RARE;
                break;
            case Tier.BigBoss:
                id = Random.value < BIG_BOSS_LEGEND_RATE ? RARITY_LEGEND : RARITY_RARE;
                break;
            default:
                id = RARITY_NORMAL;
                break;
        }
        if (id == RARITY_LEGEND && Mathf.Max(1, chapter) < LEGEND_MIN_CHAPTER)
            id = RARITY_RARE;
        return id;
    }

    /// <summary>该档位是否是「小怪」：小怪只落地不弹开奖卡、只保留严格变强件。</summary>
    public static bool IsSmallMob(Tier tier) => tier == Tier.NormalMob;

    /// <summary>
    /// 诊断（只读）：把四档数值打成一行，供 <c>T7'</c> 配平对账用。
    /// </summary>
    public static void LogDiagnostics()
    {
        Debug.Log("[EquipDropDefs] 击杀掉落真源：" +
                  $"小怪 {NORMAL_DROP_CHANCE:P0}×{NORMAL_DROP_COUNT}件（优秀 {NORMAL_UNCOMMON_RATE:P0} / 其余普通，严格变强过滤）｜" +
                  $"精英 {ELITE_DROP_CHANCE:P0}×{ELITE_DROP_COUNT}件（传说 {ELITE_LEGEND_RATE:P0} / 其余稀有，bonusStar={ELITE_BONUS_STAR}）｜" +
                  $"小Boss {MINI_BOSS_DROP_CHANCE:P0}×{MINI_BOSS_DROP_COUNT}件（传说 {MINI_BOSS_LEGEND_RATE:P0}，bonusStar={MINI_BOSS_BONUS_STAR}）｜" +
                  $"大Boss {BIG_BOSS_DROP_CHANCE:P0}×{BIG_BOSS_DROP_COUNT}件（传说 {BIG_BOSS_LEGEND_RATE:P0}，bonusStar={BIG_BOSS_BONUS_STAR}）｜" +
                  $"传说最低第 {LEGEND_MIN_CHAPTER} 章｜" +
                  $"引导局：打第 {TUTORIAL_KILL_DROP_INDEX} 个怪必掉 1 件 + 第二/三拍照旧各掉 1 件");
    }
}
