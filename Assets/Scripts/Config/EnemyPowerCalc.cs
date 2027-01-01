using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 敌方战力换算（2026-12-27 主人拍板「按关显示」；设计稿 Docs/敌人战力换算公式_设计方案_2026-12-27.md）。
/// <para><b>口径</b>：与玩家战力同一把尺子（复用 <see cref="PowerCalc.POWER_BASE"/>）：
/// <code>
/// 单怪：D_i = ATK × (1 + 暴击率 × (暴伤 - 1)) × 攻速；H_i = MaxHp
/// 一关：H_stage = Σ H_i（全部波次，含 Boss 波）；D_peak = 并发输出
///       （普通怪对齐 MonsterSquadAI 的 2 近 + 2 远攻击令牌；精英 / Boss 不吃令牌全额计入）
///       C_stage = √(H_stage × D_peak)
/// EnemyPower = POWER_BASE + ALPHA × C_stage × 难度倍率   （临界线：我方战力低于它即大概率打不过）
/// 推荐战力   = EnemyPower × REC_OVER_ENEMY(1.05)        （2027-01-01 主人拍板「和敌人战力持平稍微高点」）
/// </code>
/// </para>
/// <para><b>取数</b>：不手写死数值，全部读现行表 / <see cref="GameConfig"/> 唯一出口函数：
/// monster_stats、chapter_stat_scale、stage_stat_scale、combat_tuning（经 GameConfig 各属性）、
/// 与 <c>Monster.Init</c> 主线正式关（普通难度、无公会、静态基准 +10%）同一条乘链的近似复刻。
/// 近似项（误差可接受，设计稿标 ±30%）：波次波数 / 非首波翻倍取均值、精英取物理档 15 倍血（精英槽恒 1/2 号物理怪）、
/// 词条怪按期望配额摊入（非逐只模拟）、不含词条战斗效果、不含 Boss 技能倍率。</para>
/// <para><b>2026-12-27 自检修正（战力不与实战脱节）</b>：
/// ① <c>Monster.Init</c> 的 waveNum 实为「章内关序 stageIndex」（WavePlanner 传 currentStage.stageIndex），
///    一关内恒为 <c>1 + stageIdx0 × 0.05</c>；非主线各入口 stageIndex 恒 0 → waveMul 恒 1。
///    旧写法按「波序号」乘（主线后段低估 15%~26% / 非主线高估 5%~10%）已改。
/// ② 主线普通随机池按 WavePlanner 口径：<c>availableSprites(1..stageMax) ∩ 池</c> 再排除表定词条怪
///    （<c>_affixSpritePool</c>），词条怪按 <see cref="GameConfig.AffixQuotaRange"/> 期望配额 × 词条怪属性摊入；
///    旧写法把词条怪当普通随机怪加权平均（×2 血 / ×1.5 攻 × 高权重）→ 普通怪均值虚高。
/// ③ 主线普通怪补上后期加强（<c>lateHpMul</c> / <c>LateMobAtkMulForChapter</c>）与关型攻偏差（精英关 +10% / 关10 +8%）。
/// ④ Boss 造型定死：关10 = 12 号（style=Ranged 魔法型 → 12 倍血）、关5 = 10 号（Bow 物理 → 18 倍血）；
///    主线 Boss 补回静态自适应基准 ×1.10。非主线 Boss 走 10/11/12 等概率期望；精英 tank/glass 按 (关序+章) 奇偶取定值。
/// ⑤ 非主线随机选怪池按 SpawnWave 的 stageIdx=0 取（只有 1/2 号普通怪），不再按裂隙层号映射的 poolStage 取 1..6 号。</para>
/// <para><b>覆盖范围（2026-12-27 扩展）</b>：主线正式关 / 资源副本（金币·徽记·卷轴·礼物）/ 羁绊副本 /
/// 支线岛 / 终章追查 / 无限裂隙，统一走 <see cref="EnemyPowerContext"/> 上下文；主线旧签名保留兼容。
/// 非主线近似项：精英档按物理档 15 倍血 / 平均攻，波次按骨架期望值（随机摇号取均值），
/// 不含词条效果与 Boss 技能倍率；资源副本难度走 <see cref="GameConfig.GetResourceDungeonDifficultyStatScale"/>
/// 与精英 +0/+1/+2 平滑编成，羁绊副本走 <see cref="GameConfig.GetActivityDifficultyStatScale"/>，
/// 无限裂隙走 <see cref="GameConfig.EndlessDifficultyMul"/> / <see cref="GameConfig.EndlessAttackMul"/> 双线。
/// 关内第二波攻击倍率 <see cref="GameConfig.WAVE2_ATTACK_MUL"/>（waveIndex=1，只乘攻）已计入：
/// 主线乘在峰值 DPS 普通怪段，非主线乘在下标 1 整波（含下标 1 的 Boss 单发）。</para>
/// <para>🔴 本类只做换算，不改任何战斗数值；显示/门禁调用方见 AdventureUI.Detail / Interaction / BranchIslands。</para>
/// </summary>
public static class EnemyPowerCalc
{
    /// <summary>决斗容量 → 战力刻度系数（2026-12-27 建议值 1.00：宁可多红一次，不可说够却打不过）。</summary>
    public const float ALPHA = 1.00f;

    /// <summary>
    /// 推荐战力相对敌方战力的上浮系数（2027-01-01 主人拍板「和敌人战力持平稍微高点」，取代旧口径 enemy/0.75）。
    /// 真源 = combat_tuning 的 POWER_REC_OVER_ENEMY；本常量是缺表回退值（与表内值同源）。
    /// 只影响「推荐战力」显示数（冒险页 / 确认框 / 核对表），不动红字门禁 —— 门禁仍是我方战力 &lt; 敌方临界线
    /// （<see cref="EnemyPower"/> / <see cref="IsPowerInsufficient"/>），因此推荐值必须 ≥ 敌方临界线：
    /// <see cref="RoundNice"/> 向下取整跌破敌方战力时按敌方战力兜底，保证显示自洽。
    /// </summary>
    public const float REC_OVER_ENEMY = 1.05f;

    /// <summary>
    /// 【2026-12-27 主人「不要只是改数 把关卡按这个数的难度对齐」】是否启用关卡难度对齐：
    /// true = 怪物血/攻按 <see cref="StageAlignScale"/> 统一缩放，使本关真实战力 = 对外显示的整十整百 EnemyPower；
    /// 置 false 可一键退回「只显示取整、不改怪」。
    /// </summary>
    public const bool StageDifficultyAlignEnabled = true;

    /// <summary>一击闸阈值：Boss 单发伤害 ≥ 此比例 × 玩家有效血量 → 判「危险」（两刀能带走）。</summary>
    public const float BURST_HP_RATIO = 0.50f;

    // ============================================================
    // 多模式上下文（2026-12-27「不止主线 其他的支线还有活动 无限都要加」）
    // ============================================================

    /// <summary>敌方战力换算覆盖的玩法模式。</summary>
    public enum EnemyPowerMode
    {
        Main = 0,       // 主线正式关（1..8 章 × 10 关）
        Activity = 1,   // 资源副本：金币 / 徽记 / 卷轴 / 礼物
        Bond = 2,       // 羁绊副本（固定第 7 章、噩梦难度）
        SideIsland = 3, // 支线岛（单 Boss 特殊关，背景篇 = 岛的 act）
        Finale = 4,     // 终章追查关（单 Boss 特殊关）
        Endless = 5     // 无限裂隙（绝对层数曲线）
    }

    /// <summary>一次换算的关卡上下文；由各玩法入口用静态工厂构造，保证章/难度/层数口径唯一。</summary>
    public struct EnemyPowerContext
    {
        public EnemyPowerMode Mode;
        public int Chapter;             // 主线章 / 场景背景章
        public int StageIdx0;           // 主线关下标（0 起）；其余模式恒 0
        public int Difficulty;          // 0 普通 / 1 困难 / 2 噩梦
        public int EndlessStage;        // 无限裂隙绝对层（1 起）
        public ActivityDungeonKind ActivityKind;
        public int SideIslandId;        // 支线岛 id（1..8）
        public int FinaleStageId;       // 终章追查关号（1..2）

        public static EnemyPowerContext MainStage(int chapter, int stageIdx0, int difficulty = 0)
            => new EnemyPowerContext { Mode = EnemyPowerMode.Main, Chapter = chapter, StageIdx0 = stageIdx0, Difficulty = difficulty };

        public static EnemyPowerContext ActivityDungeon(ActivityDungeonKind kind, int difficulty = 0)
            => new EnemyPowerContext
            {
                Mode = EnemyPowerMode.Activity,
                Chapter = ActivityDungeonRules.SceneChapter(kind),
                Difficulty = difficulty,
                ActivityKind = kind
            };

        public static EnemyPowerContext BondDungeon()
            => new EnemyPowerContext
            {
                Mode = EnemyPowerMode.Bond,
                Chapter = MercFavorDefs.BondDungeonChapter,
                Difficulty = MercFavorDefs.BondDungeonDifficulty
            };

        public static EnemyPowerContext Island(int islandId)
            => new EnemyPowerContext
            {
                Mode = EnemyPowerMode.SideIsland,
                Chapter = SideIslandDefs.Get(islandId) != null ? SideIslandDefs.Get(islandId).act : 1,
                SideIslandId = islandId
            };

        public static EnemyPowerContext FinaleStage(int stageId)
            => new EnemyPowerContext
            {
                Mode = EnemyPowerMode.Finale,
                Chapter = FinaleDefs.Get(stageId) != null ? FinaleDefs.Get(stageId).act : 8,
                FinaleStageId = stageId
            };

        public static EnemyPowerContext EndlessRift(int riftStage)
            => new EnemyPowerContext
            {
                Mode = EnemyPowerMode.Endless,
                Chapter = GameConfig.EndlessChapterForStage(riftStage),
                EndlessStage = Mathf.Max(1, riftStage)
            };

        /// <summary>确认框 / 核对表用的模式名（唯一出口）。</summary>
        public string DisplayName
        {
            get
            {
                switch (Mode)
                {
                    case EnemyPowerMode.Main:       return $"第 {StageIdx0 + 1} 关";
                    case EnemyPowerMode.Activity:   return ActivityDungeonRules.DungeonName(ActivityKind);
                    case EnemyPowerMode.Bond:       return "羁绊副本";
                    case EnemyPowerMode.SideIsland:
                    {
                        var isl = SideIslandDefs.Get(SideIslandId);
                        return isl != null ? "支线岛·" + isl.name : "支线岛";
                    }
                    case EnemyPowerMode.Finale:
                    {
                        var st = FinaleDefs.Get(FinaleStageId);
                        return st != null ? "终章追查·" + st.name : "终章追查";
                    }
                    case EnemyPowerMode.Endless:    return $"无限裂隙第 {EndlessStage} 层";
                    default: return "未知玩法";
                }
            }
        }
    }

    /// <summary>该上下文是否在换算支持范围。</summary>
    public static bool IsSupportedContext(EnemyPowerContext ctx)
    {
        switch (ctx.Mode)
        {
            case EnemyPowerMode.Main:       return IsSupported(ctx.Chapter, ctx.StageIdx0);
            case EnemyPowerMode.Activity:   return ctx.ActivityKind >= ActivityDungeonKind.Gold
                                                   && ctx.ActivityKind <= ActivityDungeonKind.Gift;
            case EnemyPowerMode.Bond:       return ctx.Chapter >= MinChapter && ctx.Chapter <= MaxChapter;
            case EnemyPowerMode.SideIsland: return SideIslandDefs.Get(ctx.SideIslandId) != null;
            case EnemyPowerMode.Finale:     return FinaleDefs.Get(ctx.FinaleStageId) != null;
            case EnemyPowerMode.Endless:    return ctx.EndlessStage >= 1;
            default: return false;
        }
    }

    /// <summary>上下文难度倍率（与 <see cref="BattleManager.DifficultyStatScale"/> 同源）：
    /// 主线 / 支线岛 / 终章走 <see cref="GameConfig.GetDifficultyStatScale"/>；
    /// 资源副本走 <see cref="GameConfig.GetResourceDungeonDifficultyStatScale"/>（1.0/1.1/1.2）；
    /// 羁绊副本走 <see cref="GameConfig.GetActivityDifficultyStatScale"/>（固定噩梦 ×2.25）；
    /// 无限裂隙不选难度（层数曲线已在单怪属性里）恒 1。</summary>
    public static float ContextDifficultyScale(EnemyPowerContext ctx)
    {
        int diff = Mathf.Max(0, ctx.Difficulty);
        switch (ctx.Mode)
        {
            case EnemyPowerMode.Main:
            case EnemyPowerMode.SideIsland:
            case EnemyPowerMode.Finale:
                return Mathf.Max(0.01f, GameConfig.GetDifficultyStatScale(diff, Mathf.Clamp(ctx.Chapter, 1, 8)));
            case EnemyPowerMode.Activity:
                return Mathf.Max(0.01f, GameConfig.GetResourceDungeonDifficultyStatScale(diff));
            case EnemyPowerMode.Bond:
                return Mathf.Max(0.01f, GameConfig.GetActivityDifficultyStatScale(diff));
            default: return 1f;
        }
    }

    /// <summary>任意玩法上下文的敌方战力（临界线）；不支持返回 0（调用方据此隐藏）。</summary>
    public static int EnemyPower(EnemyPowerContext ctx)
    {
        float raw = RawEnemyPower(ctx);
        if (raw <= 0f) return 0;
        return RoundNice(Mathf.RoundToInt(raw));
    }

    /// <summary>取整前的原始敌方战力（浮点，仅内部/对齐系数用）；不支持返回 0。</summary>
    static float RawEnemyPower(EnemyPowerContext ctx)
    {
        if (!IsSupportedContext(ctx)) return 0f;
        float capacity = ctx.Mode == EnemyPowerMode.Main
            ? Mathf.Max(0f, ComputeBaseEnemyPower(ctx.Chapter, ctx.StageIdx0) - PowerCalc.POWER_BASE)
            : NonMainCapacity(ctx, out _);
        if (capacity <= 0f) return 0f;
        return PowerCalc.POWER_BASE + capacity * ContextDifficultyScale(ctx);
    }

    /// <summary>
    /// 任意玩法上下文的推荐战力 = 敌方战力 × 上浮系数（<see cref="RecommendedOverEnemy"/>，默认 1.05 持平稍高；
    /// 2027-01-01 主人拍板，取代旧口径 enemy/0.75）。取整后跌破敌方战力时按敌方战力兜底。
    /// </summary>
    public static int RecommendedPower(EnemyPowerContext ctx)
    {
        int enemy = EnemyPower(ctx);
        if (enemy <= 0) return 0;
        int rec = RoundNice(Mathf.RoundToInt(enemy * RecommendedOverEnemy()));
        return Mathf.Max(rec, enemy);
    }

    /// <summary>推荐战力上浮系数（combat_tuning 的 POWER_REC_OVER_ENEMY，缺表回退 <see cref="REC_OVER_ENEMY"/>）。</summary>
    public static float RecommendedOverEnemy()
        => CombatTuningTable.Get("POWER_REC_OVER_ENEMY", REC_OVER_ENEMY);

    /// <summary>
    /// 【2026-12-27 主人「不要有小数 都按整数 尽量是整的大数 比如200 450 1400 这种的」】
    /// 对外战力统一取整出口：按量级取步长四舍五入（&lt;1000 取 50 的倍数；1000~9999 取 100 的倍数；≥10000 取 500 的倍数），
    /// 保证 UI 显示 / 红字门禁 / 核对表全部是整十整百的大数，且同源同值。≤0 返回 0。
    /// </summary>
    public static int RoundNice(int value)
    {
        if (value <= 0) return 0;
        int step = value < 1000 ? 50 : (value < 10000 ? 100 : 500);
        return Mathf.Max(step, (value + step / 2) / step * step);
    }

    /// <summary>
    /// 【2026-12-27 主人「不要只是改数 把关卡按这个数的难度对齐」】关卡难度对齐系数：
    /// 对外显示的是取整后的整十整百 EnemyPower；若只取整不改怪，显示数就和真实难度差最多半个步长。
    /// s = (取整战力 − BASE) / (原始战力 − BASE)；把本关全部怪物血与攻统一 ×s 后，
    /// 真实战力 = BASE + s×(原始战力−BASE) = 取整战力（同一套模型内严格对齐）。
    /// 不支持 / 无有效容量恒 1；只缩放血与攻，不动防御 / 攻速 / 其它乘区。
    /// </summary>
    public static float StageAlignScale(EnemyPowerContext ctx)
    {
        float raw = RawEnemyPower(ctx);
        float rawCap = raw - PowerCalc.POWER_BASE;
        if (rawCap <= 0.01f) return 1f;
        int target = RoundNice(Mathf.RoundToInt(raw));
        float targetCap = target - PowerCalc.POWER_BASE;
        if (targetCap <= 0f) return 1f;
        return Mathf.Clamp(targetCap / rawCap, 0.5f, 2f);
    }

    /// <summary>
    /// 当前战斗局 → 换算上下文（唯一映射，Monster.Init 关卡难度对齐用）：
    /// 无限裂隙 / 羁绊 / 资源副本四本 / 支线岛 / 终章 / 主线正式关；引导与竞技场等未覆盖模式返回 false。
    /// </summary>
    public static bool TryGetBattleContext(BattleManager bm, int stageIdx0, out EnemyPowerContext ctx)
    {
        ctx = default;
        if (bm == null || bm.IsTutorialRun) return false;
        if (bm.IsEndlessRift) { ctx = EnemyPowerContext.EndlessRift(bm.EndlessRiftStage); return true; }
        if (bm.IsBondDungeon) { ctx = EnemyPowerContext.BondDungeon(); return true; }
        if (bm.IsGoldDungeon) { ctx = EnemyPowerContext.ActivityDungeon(ActivityDungeonKind.Gold, bm.BattleDifficulty); return true; }
        if (bm.IsBadgeDungeon) { ctx = EnemyPowerContext.ActivityDungeon(ActivityDungeonKind.Badge, bm.BattleDifficulty); return true; }
        if (bm.IsScrollDungeon) { ctx = EnemyPowerContext.ActivityDungeon(ActivityDungeonKind.Scroll, bm.BattleDifficulty); return true; }
        if (bm.IsGiftDungeon) { ctx = EnemyPowerContext.ActivityDungeon(ActivityDungeonKind.Gift, bm.BattleDifficulty); return true; }
        if (bm.IsSideIsland) { ctx = EnemyPowerContext.Island(bm.SideIslandId); return true; }
        if (bm.IsFinale) { ctx = EnemyPowerContext.FinaleStage(bm.FinaleStageId); return true; }
        if (bm.IsFormalMainRun) { ctx = EnemyPowerContext.MainStage(bm.CurrentChapter, stageIdx0, bm.BattleDifficulty); return true; }
        return false;
    }

    static bool _alignCacheValid;
    static EnemyPowerContext _alignCacheCtx;
    static float _alignCacheScale;

    static bool SameContext(EnemyPowerContext a, EnemyPowerContext b)
        => a.Mode == b.Mode && a.Chapter == b.Chapter && a.StageIdx0 == b.StageIdx0
           && a.Difficulty == b.Difficulty && a.EndlessStage == b.EndlessStage
           && a.ActivityKind == b.ActivityKind && a.SideIslandId == b.SideIslandId
           && a.FinaleStageId == b.FinaleStageId;

    /// <summary>
    /// Monster.Init 专用：按当前战斗局取本关对齐系数（同上下文缓存，避免每只怪重算整关期望）。
    /// 关闭 <see cref="StageDifficultyAlignEnabled"/> / 引导 / 未覆盖模式恒 1。
    /// </summary>
    public static float StageAlignScaleForBattle(BattleManager bm, int stageIdx0)
    {
        if (!StageDifficultyAlignEnabled) return 1f;
        if (!TryGetBattleContext(bm, stageIdx0, out var ctx)) return 1f;
        if (!IsSupportedContext(ctx)) return 1f;
        if (_alignCacheValid && SameContext(_alignCacheCtx, ctx)) return _alignCacheScale;
        float s = StageAlignScale(ctx);
        _alignCacheCtx = ctx;
        _alignCacheScale = s;
        _alignCacheValid = true;
        return s;
    }

    /// <summary>任意玩法上下文 Boss 单发最大伤害（无 Boss 返回 0）；供一击闸用。</summary>
    public static float BossMaxHit(EnemyPowerContext ctx)
    {
        if (!IsSupportedContext(ctx)) return 0f;
        if (ctx.Mode == EnemyPowerMode.Main)
            return StageBossMaxHit(ctx.Chapter, ctx.StageIdx0, ctx.Difficulty);
        float baseAtk = 0f;
        NonMainCapacity(ctx, out baseAtk);
        return baseAtk > 0f ? Mathf.Round(baseAtk * ContextDifficultyScale(ctx) * StageAlignScale(ctx)) : 0f;
    }

    /// <summary>任意玩法门禁：我方战力低于敌方临界线，或 Boss 单发 ≥ 50% 玩家有效血量。</summary>
    public static bool IsPowerInsufficient(EnemyPowerContext ctx, int myPower, out bool burstDanger)
    {
        burstDanger = false;
        int enemy = EnemyPower(ctx);
        if (enemy <= 0) return false;
        if (myPower > 0 && myPower < enemy) return true;

        float bossHit = BossMaxHit(ctx);
        if (bossHit > 0f)
        {
            float effHp = PowerCalc.TownPlayerEffectiveHp();
            if (effHp > 0.01f && bossHit >= BURST_HP_RATIO * effHp)
            {
                burstDanger = true;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 【2026-12-27】战力门禁的<b>原因文案（唯一出口）</b>：给确认框 / 支线岛提示用，保证文案与真实触发原因一致。
    /// <para>① 战力闸：<c>我方战力 &lt; 敌方战力</c> → 「当前战力 X，低于{模式名}推荐战力 rec」；
    /// ② 一击闸：仅 Boss 单发 ≥ 50% 有效血量（战力闸未触发）→ 「Boss 单发约 X，占你有效血量 Y%，容易被一击带走」；
    /// 两者同时成立只报①（一击闸在战力闸已触发时不单独出，避免「我方高于推荐值却说低于」的矛盾文案）。</para>
    /// 不满足任何闸 / 上下文不支持 / 有效血量取不到 → 返回空串。
    /// </summary>
    public static string InsufficientHint(EnemyPowerContext ctx, int myPower)
    {
        int enemy = EnemyPower(ctx);
        if (enemy <= 0) return "";
        if (myPower > 0 && myPower < enemy)
            return $"当前战力 {myPower}，低于{ctx.DisplayName}推荐战力 {RecommendedPower(ctx)}";

        float hit = BossMaxHit(ctx);
        if (hit > 0f)
        {
            float effHp = PowerCalc.TownPlayerEffectiveHp();
            if (effHp > 0.01f && hit >= BURST_HP_RATIO * effHp)
            {
                int pct = Mathf.RoundToInt(hit / effHp * 100f);
                return $"Boss 单发约 {Mathf.RoundToInt(hit)}，占你有效血量 {pct}%，容易被一击带走";
            }
        }
        return "";
    }

    const int MinChapter = 1;
    const int MaxChapter = 8;
    const int MinStage = 0;
    const int MaxStage = 9;

    /// <summary>主线正式关：关型判定（与 ActProgressionDefs.TypeOfStage 同口径，避开其内部 Random）。</summary>
    static bool IsEliteStage(int s) => s == 2 || s == 7;
    static bool IsBossStage(int s) => s == 4 || s == 9;
    static bool IsFinalBossStage(int s) => s == 9;

    /// <summary>章节 / 关卡是否在本换算支持范围（1~8 章、章内 0~9 关）。</summary>
    public static bool IsSupported(int chapter, int stageIdx0)
        => chapter >= MinChapter && chapter <= MaxChapter && stageIdx0 >= MinStage && stageIdx0 <= MaxStage;

    /// <summary>
    /// 第 chapter 章第 stageIdx0 关（0 起）的<b>敌方战力（临界线）</b>；不支持的章/关返回 0（调用方据此隐藏）。
    /// difficulty：0 普通 / 1 困难 / 2 噩梦，按 <see cref="GameConfig.GetDifficultyStatScale"/> 线性缩放
    /// （难度倍率同时乘血与攻 → √(kH·kD)=k√(HD)）。
    /// </summary>
    public static int StageEnemyPower(int chapter, int stageIdx0, int difficulty = 0)
    {
        if (!IsSupported(chapter, stageIdx0)) return 0;
        float basePower = ComputeBaseEnemyPower(chapter, stageIdx0);
        if (basePower <= 0f) return 0;
        float diffScale = GameConfig.GetDifficultyStatScale(Mathf.Max(0, difficulty), chapter);
        float scaled = PowerCalc.POWER_BASE + (basePower - PowerCalc.POWER_BASE) * Mathf.Max(0.01f, diffScale);
        return RoundNice(Mathf.RoundToInt(scaled));
    }

    /// <summary>
    /// 第 chapter 章第 stageIdx0 关的<b>推荐战力</b> = 敌方战力 × 上浮系数（默认 1.05，持平稍高；
    /// 2027-01-01 主人拍板，取代旧口径 /0.75）。红字阈值不变 = 我方战力 &lt; <see cref="StageEnemyPower"/>。
    /// </summary>
    public static int StageRecommendedPower(int chapter, int stageIdx0, int difficulty = 0)
    {
        int enemy = StageEnemyPower(chapter, stageIdx0, difficulty);
        if (enemy <= 0) return 0;
        int rec = RoundNice(Mathf.RoundToInt(enemy * RecommendedOverEnemy()));
        return Mathf.Max(rec, enemy);
    }

    /// <summary>
    /// 第 chapter 章第 stageIdx0 关 Boss 的单发最大伤害（普通攻击口径，无 Boss 关返回 0）；
    /// 供「一击闸」判断：≥ <see cref="BURST_HP_RATIO"/> × 玩家有效血量即标危险。
    /// </summary>
    public static float StageBossMaxHit(int chapter, int stageIdx0, int difficulty = 0)
    {
        if (!IsSupported(chapter, stageIdx0) || !IsBossStage(stageIdx0)) return 0f;
        // waveMul 与实战同源：Monster.Init 收到的 waveNum = 章内关序 stageIdx0（一关内恒 1 + stageIdx0×0.05）
        var u = ComputeBossUnit(chapter, stageIdx0, WaveMul(stageIdx0), 1f, 1f, AdaptiveBaseline);
        float diffScale = GameConfig.GetDifficultyStatScale(Mathf.Max(0, difficulty), chapter);
        // 与 Monster.Init 同源：Boss 攻同样吃本关对齐系数，一击闸才和真实伤害一致
        float align = StageAlignScale(EnemyPowerContext.MainStage(chapter, stageIdx0, difficulty));
        return Mathf.Round(u.atk * Mathf.Max(0.01f, diffScale) * align);
    }

    /// <summary>
    /// 关卡门禁：我方战力低于本关敌方战力（= 估计胜率 &lt; 60%）<b>或</b> Boss 单发 ≥ 50% 玩家有效血量。
    /// 与 <see cref="PowerCalc.IsPowerInsufficientForChapter"/> 的旧章节口径并存，冒险页按关显示改走本函数。
    /// </summary>
    public static bool IsStagePowerInsufficient(int chapter, int stageIdx0, int difficulty, int myPower,
        out bool burstDanger)
    {
        burstDanger = false;
        if (!IsSupported(chapter, stageIdx0)) return false;
        int enemy = StageEnemyPower(chapter, stageIdx0, difficulty);
        if (enemy <= 0) return false;

        if (myPower > 0 && myPower < enemy) return true;

        float bossHit = StageBossMaxHit(chapter, stageIdx0, difficulty);
        if (bossHit > 0f)
        {
            float effHp = PowerCalc.TownPlayerEffectiveHp();
            if (effHp > 0.01f && bossHit >= BURST_HP_RATIO * effHp)
            {
                burstDanger = true;
                return true;
            }
        }
        return false;
    }

    // ============================================================
    // 内部：关卡聚合
    // ============================================================

    struct UnitStat
    {
        public float hp;
        public float atk;
        public float dps;
    }

    static float ComputeBaseEnemyPower(int chapter, int stageIdx0)
    {
        int mc = GameConfig.GetMonsterChapter(chapter);
        if (mc <= 0) return 0f;

        int total = GameConfig.FormalStageMonsterTotal(chapter, 1, stageIdx0);
        if (total <= 0) return 0f;
        int waveCount = GameConfig.StageWaveCap(chapter) + 1;   // 正式主线关每关多一波（WavePlanner.ExtraWave）
        // 【2026-12-27 自检修正】Monster.Init 的 waveNum 实为「章内关序 stageIndex」（WavePlanner.Execute.SpawnWave
        // 传 currentStage.stageIndex），一关内所有波同值 = 1 + stageIdx0 × 0.05。旧写法按「波序号」取均值
        // （avgWaveMul / WaveMul(minionWaves)），章内后段关（关 8~10）低估 15%~26%。
        float stageWaveMul = WaveMul(stageIdx0);

        float H, Dpeak;
        // 【2026-12-27 自检补齐】关内第二波（waveIndex = 1）攻击 ×WAVE2_ATTACK_MUL（1.12）：
        // 主线正式关波次按「波权重摊总量」铺（WavePlanner.Plan 正式关段），第 1 波（下标 1）是非首波里
        // 必 ≥4 只的一波（1-1 [6,7,11] 起、后续章节更大），且与末波同吃非首波×2 → 其 4×avgDps×1.12 恒高于
        // 其它普通波的 4×avgDps，故峰值 DPS 的「普通怪段」整体乘本系数；Boss 波在末位（下标 ≥3）、
        // 精英在末波，都不吃该加成，精英/Boss 段不乘。
        float wave2Atk = Wave2AtkMul();
        if (IsBossStage(stageIdx0))
        {
            int minionWaves = Mathf.Max(2, GameConfig.StageWaveCap(chapter) - 1) + 1;
            int minionTotal = Mathf.RoundToInt(total * 0.6f);
            if (chapter > 1 && minionWaves > 1)
                minionTotal = Mathf.RoundToInt(minionTotal * minionWaves / (float)(minionWaves - 1));

            AverageNormalUnit(chapter, mc, stageIdx0, stageWaveMul, minionTotal, minionWaves - 1,
                out float avgHp, out float avgDps);
            if (avgHp <= 0f) return 0f;

            // Boss 同样吃静态自适应基准 ×1.10（Monster.Init 三处 attr 写入统一乘 adaptiveScale；旧写法漏传按 1.0）
            var boss = ComputeBossUnit(chapter, stageIdx0, stageWaveMul, 1f, 1f, AdaptiveBaseline);
            H = minionTotal * avgHp + boss.hp;
            Dpeak = Mathf.Min(4, minionTotal) * avgDps * wave2Atk + boss.dps;
        }
        else if (IsEliteStage(stageIdx0))
        {
            int totalWithExtra = chapter <= 1
                ? total
                : Mathf.RoundToInt(total * waveCount / (float)(waveCount - 1));
            int eliteCount = chapter <= 1 ? 1 : 3;   // 第1章固定1只；第2章起 2~4 取期望3
            int normalCount = Mathf.Max(0, totalWithExtra - eliteCount);
            AverageNormalUnit(chapter, mc, stageIdx0, stageWaveMul, normalCount, waveCount - 1,
                out float avgHp, out float avgDps);
            if (avgHp <= 0f) return 0f;

            var elite = ComputeEliteUnit(chapter, stageIdx0, stageWaveMul);
            H = normalCount * avgHp + eliteCount * elite.hp;
            Dpeak = Mathf.Min(4, normalCount) * avgDps * wave2Atk + eliteCount * elite.dps;
        }
        else
        {
            int totalWithExtra = chapter <= 1
                ? total
                : Mathf.RoundToInt(total * waveCount / (float)(waveCount - 1));
            AverageNormalUnit(chapter, mc, stageIdx0, stageWaveMul, totalWithExtra, waveCount - 1,
                out float avgHp, out float avgDps);
            if (avgHp <= 0f) return 0f;
            H = totalWithExtra * avgHp;
            Dpeak = Mathf.Min(4, totalWithExtra) * avgDps * wave2Atk;
        }

        if (H <= 0f || Dpeak <= 0f) return 0f;
        float capacity = Mathf.Sqrt(H * Dpeak);
        return PowerCalc.POWER_BASE + ALPHA * capacity;
    }

    /// <summary>Monster.Init 的 waveMul = 1 + waveNum × 0.05；waveNum 实为章内关序（主线 0~9 / 非主线恒 0）。</summary>
    static float WaveMul(float stageIdx0) => 1f + Mathf.Max(0f, stageIdx0) * 0.05f;

    /// <summary>
    /// 【2026-12-27 自检补齐】关内第二波（waveIndex = 1）攻击倍率：真源 <see cref="GameConfig.WAVE2_ATTACK_MUL"/>，
    /// 唯一实战消费方 WavePlanner.Execute（生成后调 <c>Monster.ApplyWaveAttackBoost</c>，只乘攻击/魔攻、不动血量）。
    /// 换算侧同口径：主线峰值 DPS 的普通怪段、非主线下标 1 整波 dps、下标 1 波里 Boss 的单发都乘本系数；≤1 视为关闭。
    /// </summary>
    static float Wave2AtkMul() => GameConfig.WAVE2_ATTACK_MUL > 1f ? GameConfig.WAVE2_ATTACK_MUL : 1f;

    /// <summary>
    /// 普通怪加权权重（唯一出口）：与 ConfigManager.PickWeightedSpriteIndex 同源 ——
    /// 表 sprite_pick_weight 优先（<see cref="SpritePickWeightTable.GetWeight"/>），缺表回退同一公式。
    /// </summary>
    static float NormalPickWeight(int stageIndex, int spriteIndex)
    {
        SpritePickWeightTable.EnsureLoaded();
        if (SpritePickWeightTable.HasData)
        {
            float w = SpritePickWeightTable.GetWeight(stageIndex, spriteIndex);
            if (w >= 0f) return w;
        }
        if (stageIndex <= 0) return spriteIndex == 1 ? 5f : 1f;
        if (stageIndex <= 2) return spriteIndex == 1 ? 3f : (spriteIndex == 2 ? 2f : 1f);
        return Mathf.Max(1f, spriteIndex * 0.5f);
    }

    // ============================================================
    // 内部：单怪属性（复刻 Monster.Init 主线正式关普通难度、无公会、静态基准 +10%）
    // ============================================================

    /// <summary>
    /// 本关普通怪平均属性（含词条怪期望配额摊入）：
    /// ① 普通随机池 = availableSprites(1..stageMax) ∩ 池(minWave≤关序、未解锁清档) − 表定词条怪（与 WavePlanner 同口径）；
    /// ② 词条怪池 = 编号 ≤ AffixSpriteMaxForStage 的表定词条怪（配额槽只从它抽，不受 stageMax 限制）；
    /// ③ 词条怪期望只数 = AffixQuotaRange 中值，封顶 本关普通怪数×25% 且 可投放波数×每波上限（开场波不投放）。
    /// </summary>
    static void AverageNormalUnit(int chapter, int monsterChapter, int stageIdx0, float waveMul,
        float normalCountBasis, int spawnableWaves, out float avgHp, out float avgDps)
    {
        avgHp = 0f;
        avgDps = 0f;
        var list = MonsterStatsTable.GetAllForChapter(monsterChapter);
        if (list == null || list.Count == 0) return;

        int tierMax = MonsterUnlockTierTable.GetSpriteIndexMax(0);   // 新档首次通关口径（推荐战力面向当前进度）
        int stageMax = Mathf.Min(MonsterUnlockTierTable.GetStageIndexBonus() + stageIdx0 / 2, tierMax);
        int affixMax = GameConfig.AffixSpriteMaxForStage(stageIdx0);

        float plainHp = 0f, plainDps = 0f, plainW = 0f;
        float affixHp = 0f, affixDps = 0f, affixW = 0f;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || e.isBoss) continue;
            if (e.minWave > stageIdx0) continue;
            if (e.unlockClearCount > 0) continue;   // 新档 clearCount=0：未解锁清档的编号不入池

            // 表定词条怪：只走配额槽（随机选怪按 _affixSpritePool 排除），编号上限 AffixSpriteMaxForStage
            bool affixSprite = !string.IsNullOrWhiteSpace(e.tableAffix) && e.spriteIndex <= affixMax;
            if (affixSprite)
            {
                var ua = ComputeNormalUnit(chapter, monsterChapter, stageIdx0, e, waveMul);
                float wa = NormalPickWeight(stageIdx0, e.spriteIndex);
                affixHp += ua.hp * wa;
                affixDps += ua.dps * wa;
                affixW += wa;
                continue;
            }
            if (e.spriteIndex < 1 || e.spriteIndex > stageMax) continue;
            var u = ComputeNormalUnit(chapter, monsterChapter, stageIdx0, e, waveMul);
            float w = NormalPickWeight(stageIdx0, e.spriteIndex);
            plainHp += u.hp * w;
            plainDps += u.dps * w;
            plainW += w;
        }
        if (plainW <= 0f)
        {
            // 普通池空兜底：取本章第 1 只普通怪
            var first = MonsterStatsTable.Get(monsterChapter, 1);
            if (first == null) return;
            var u = ComputeNormalUnit(chapter, monsterChapter, stageIdx0, first, waveMul);
            plainHp = u.hp;
            plainDps = u.dps;
            plainW = 1f;
        }
        float pHp = plainHp / plainW, pDps = plainDps / plainW;

        // 词条怪期望配额（InitAffixQuota）：Random[qMin, qMax] → 封顶 普通怪数×AFFIX_QUOTA_RATIO → 封顶 可投放波数×每波上限
        float q = 0f;
        if (affixW > 0f && normalCountBasis > 0f)
        {
            GameConfig.AffixQuotaRange(stageIdx0, out int qMin, out int qMax);
            if (qMax > 0)
            {
                q = (qMin + qMax) * 0.5f;
                q = Mathf.Min(q, Mathf.Floor(normalCountBasis * GameConfig.AFFIX_QUOTA_RATIO));
                int capPerWave = GameConfig.AffixWaveCapForStage(stageIdx0, int.MaxValue);
                q = Mathf.Min(q, Mathf.Max(0, spawnableWaves) * capPerWave);
                q = Mathf.Min(q, normalCountBasis);
            }
        }
        if (q > 0.001f)
        {
            float aHp = affixHp / affixW, aDps = affixDps / affixW;
            float n = normalCountBasis;
            avgHp = ((n - q) * pHp + q * aHp) / n;
            avgDps = ((n - q) * pDps + q * aDps) / n;
        }
        else
        {
            avgHp = pHp;
            avgDps = pDps;
        }
    }

    static UnitStat ComputeNormalUnit(int chapter, int monsterChapter, int stageIdx0,
        MonsterStatsEntry e, float waveMul)
    {
        float statScale = chapter == 1
            ? GameConfig.Chapter1LegacyStatScale(stageIdx0)
            : GameConfig.GetStatScale(chapter, 1, stageIdx0);

        bool hasAffix = !string.IsNullOrWhiteSpace(e.tableAffix);
        bool ranged = MonsterAttackStyleTable.IsRanged(
            MonsterAttackStyleTable.Get(monsterChapter, e.spriteIndex));

        float devHp = GameConfig.GetStageStatDevHp(stageIdx0);
        // Monster.Init 的 devAtk 对该关所有单位统一生效（精英关 +10% / 关10 +8%），普通怪同样吃
        float devAtk = GameConfig.GetStageStatDevAtk(IsEliteStage(stageIdx0), IsFinalBossStage(stageIdx0));
        // 【2026-12-27 自检修正】主线普通怪同样吃后期加强（Monster.Init lateHpMul / lateAtkMul）：
        // 血 ×LATE_MOB_HP_MUL(1.3)、攻 ×LateMobAtkMulForChapter(章)（1.30~2.75）；ch1 关1~2 未激活。
        bool late = GameConfig.LateGameBuffActive(chapter, stageIdx0, false, false, true);
        float lateHp = late ? GameConfig.LATE_MOB_HP_MUL : 1f;
        float lateAtk = late ? GameConfig.LateMobAtkMulForChapter(chapter) : 1f;

        // 【2026-12-29】主线正式关无词缀普通怪的耐久档（真源 mob_durability.csv，与 Monster.Init 同式）：
        // 血基准 = 本章 1 号标准怪 baseHp × 精灵档位倍率；词缀怪不读（hasAffix 恒原式）。
        // 2026-12-29 兜底对齐 Monster.Init：1 号怪缺行时 Init 用 baseHp × 倍率，这里同样回退 e.baseHp × 倍率。
        float plainHpBase = e.baseHp;
        if (!hasAffix && MobDurabilityTable.TryGetRatio(e.spriteIndex, out float durabilityRatio))
        {
            var stdMob = MonsterStatsTable.Get(monsterChapter, 1);
            plainHpBase = (stdMob != null && stdMob.baseHp > 0.01f ? stdMob.baseHp : e.baseHp) * durabilityRatio;
        }

        // 【2026-12-31 主人拍板·第一章整体降血/降攻】与 Monster.Init 同源（GameConfig.ChapterHpMul / ChapterStatAtkMul）：
        // 本组方法只服务主线正式关（ComputeBaseEnemyPower），formalMainRun 恒 true。
        float hp = plainHpBase * statScale * waveMul
                   * GameConfig.MONSTER_HP_GLOBAL_MUL
                   * GameConfig.EarlyChapterHpCurveMul(chapter, stageIdx0)
                   * devHp * AdaptiveBaseline * lateHp
                   * (hasAffix ? GameConfig.AFFIX_ELITE_BOSS_HP_MUL : GameConfig.NON_TUTORIAL_PLAIN_MOB_HP_MUL)
                   * GameConfig.ChapterHpMul(chapter, true);

        float baseAtk = e.baseAttack;
        if (ranged) baseAtk *= GameConfig.MONSTER_RANGED_ATK_MUL;   // 魔法型同样吃（Monster.Init 在写 attr 前改 baseAtk）
        float atk = baseAtk * statScale * waveMul
                    * GameConfig.MONSTER_DAMAGE_MULTIPLIER
                    * GameConfig.ChapterAtkMul(chapter, false)
                    * devAtk * AdaptiveBaseline * lateAtk
                    * (hasAffix ? GameConfig.AFFIX_ELITE_BOSS_ATK_MUL : 1f)
                    * GameConfig.ChapterStatAtkMul(chapter, true);

        float atkSpeed = (1f / GameConfig.MONSTER_NORMAL_ATK_INTERVAL) * GameConfig.MONSTER_ATK_SPEED_MUL
                         * Mathf.Max(0.01f, e.baseAttackSpeed);
        if (ranged) atkSpeed /= 0.6f;

        float critMul = 1f + 0.05f * (GameConfig.DefaultCritMultiplier - 1f);
        return new UnitStat { hp = Mathf.Max(0f, hp), atk = Mathf.Max(0f, atk), dps = Mathf.Max(0f, atk) * critMul * atkSpeed };
    }

    static UnitStat ComputeEliteUnit(int chapter, int stageIdx0, float waveMul)
    {
        int mc = GameConfig.GetMonsterChapter(chapter);
        float firstHp = 0f;
        var first = MonsterStatsTable.Get(mc, 1);
        if (first != null) firstHp = first.baseHp;

        bool avgOk = MonsterStatsTable.TryGetChapterAverage(mc, out float avgHp, out float avgAtk);
        if (!avgOk || avgHp <= 0f)
        {
            avgHp = firstHp;
            avgAtk = first != null ? first.baseAttack : 5f;
        }

        // 精英血：chapterFirstHpRule = 本章第1只普通怪 baseHp × 15（精英槽在主线只会抽到 1/2 号物理怪，故物理档即真值）；
        // 攻 = 章均攻 × ELITE_ATK_FROM_CHAPTER_AVG × tank/glass 档攻倍率。
        // 【2026-12-27 自检修正】tank/glass 档按 Monster.Init 同式定死：_eliteGlass = ((waveNum + monsterChapter) & 1) == 1，
        // 主线 waveNum = stageIdx0；旧写法取两档均值（0.92+1.35)/2 与实战差 ±0.2 倍攻。
        float roleMul = 15f;
        float baseHp = firstHp > 0f ? firstHp * roleMul : avgHp * GameConfig.ELITE_HP_FROM_CHAPTER_AVG;
        bool glass = ((stageIdx0 + mc) & 1) == 1;
        float baseAtk = avgAtk * GameConfig.ELITE_ATK_FROM_CHAPTER_AVG
                        * (glass ? GameConfig.ELITE_GLASS_ATK_MUL : GameConfig.ELITE_TANK_ATK_MUL);

        float statScale = GameConfig.GetStatScale(chapter, 1, stageIdx0);
        float ttkMul = WeaponCombatTable.EliteBossHpMul(chapter, 1, false, stageIdx0);   // statScale × ELITE_TTK_HP_MUL
        bool late = GameConfig.LateGameBuffActive(chapter, stageIdx0, false, false, true);
        float lateHp = late ? GameConfig.LateEliteBossHpMulForChapter(chapter, false, stageIdx0) : 1f;
        float lateAtk = late ? GameConfig.LATE_ELITE_BOSS_ATK_MUL : 1f;

        float devHp = 1f;
        float devAtk = GameConfig.GetStageStatDevAtk(true, false);

        float hp = baseHp * ttkMul * waveMul
                   * GameConfig.MONSTER_HP_GLOBAL_MUL
                   * devHp * AdaptiveBaseline
                   * GameConfig.AFFIX_ELITE_BOSS_HP_MUL * lateHp
                   * GameConfig.ChapterHpMul(chapter, true);

        float atk = baseAtk * statScale * waveMul
                    * GameConfig.MONSTER_DAMAGE_MULTIPLIER
                    * GameConfig.ChapterAtkMul(chapter, true)
                    * devAtk * AdaptiveBaseline
                    * GameConfig.AFFIX_ELITE_BOSS_ATK_MUL * lateAtk
                    * GameConfig.ChapterStatAtkMul(chapter, true);

        float atkSpeed = (1f / GameConfig.MONSTER_ELITE_ATK_INTERVAL) * GameConfig.MONSTER_ATK_SPEED_MUL * 1.5f;
        float critMul = 1f + 0.05f * (GameConfig.DefaultCritMultiplier - 1f);
        return new UnitStat { hp = Mathf.Max(0f, hp), atk = Mathf.Max(0f, atk), dps = Mathf.Max(0f, atk) * critMul * atkSpeed };
    }

    static UnitStat ComputeBossUnit(int chapter, int stageIdx0, float waveMul,
        float diffScale, float guildScale, float adaptiveScale)
    {
        int mc = GameConfig.GetMonsterChapter(chapter);
        var first = MonsterStatsTable.Get(mc, 1);
        float firstHp = first != null ? first.baseHp : 0f;
        bool finalStage = IsFinalBossStage(stageIdx0);
        int bossSprite = finalStage ? 12 : 10;
        var boss = MonsterStatsTable.Get(mc, bossSprite) ?? MonsterStatsTable.Get(mc, 10);
        if (boss == null) return default;

        // 【2026-12-27 自检修正】Boss 造型定死：关10 = 本章 12 号（style=Ranged → 魔法型，roleMul 12 倍血）；
        // 关5 = 10 号（style=Bow → 物理，roleMul 18 倍血）。旧写法一律按物理 18 算，关10 Boss 血高估 1.5 倍。
        // 魔法型判据 = MonsterAttackTypeResolver（style == Ranged；Bow 属物理），与 Monster.Init 同源
        bool bossMagic = MonsterAttackTypeResolver.IsMagicMonster(mc, bossSprite);
        float roleMul = bossMagic ? 12f : 18f;
        float bossStatMul = finalStage ? GameConfig.BOSS_FINAL_STAT_MUL : 1f;
        float bossFinalHpMul = finalStage ? GameConfig.BOSS_FINAL_HP_MUL : 1f;
        float baseHp = firstHp * roleMul * bossStatMul * bossFinalHpMul;
        // 魔法型走 MagicAttack（表给 baseMagicAttack 就用它，缺省等比沿用 baseAttack —— Monster.Init 同式）
        float baseAtk = bossMagic && boss.baseMagicAttack > 0f ? boss.baseMagicAttack : boss.baseAttack;

        float statScale = GameConfig.GetStatScale(chapter, 1, stageIdx0);
        float ttkMul = WeaponCombatTable.EliteBossHpMul(chapter, 1, true, stageIdx0);   // statScale × BOSS_TTK_HP_MUL
        bool late = GameConfig.LateGameBuffActive(chapter, stageIdx0, false, false, true);
        float lateHp = late ? GameConfig.LateEliteBossHpMulForChapter(chapter, true, stageIdx0) : 1f;
        float lateAtk = late ? GameConfig.LATE_ELITE_BOSS_ATK_MUL : 1f;

        float devAtk = GameConfig.GetStageStatDevAtk(false, finalStage);
        if (finalStage && chapter == 1) devAtk *= GameConfig.CH1_FINAL_BOSS_ATK_DEV;
        float ch1FinalBossHpMul = (finalStage && chapter == 1) ? GameConfig.CH1_FINAL_BOSS_HP_MUL : 1f;

        float gs = Mathf.Max(0.01f, guildScale);
        float ds = Mathf.Max(0.01f, diffScale);
        float ads = Mathf.Max(0.01f, adaptiveScale);

        // 【2026-12-31 主人拍板·第一章整体降血/降攻】与 Monster.Init 同源；攻击仍吃 0.80；血量 2027-01-01 改 1.4，大 Boss 不再排除。
        float hp = baseHp * (gs * ds * ttkMul) * waveMul
                   * GameConfig.MONSTER_HP_GLOBAL_MUL * GameConfig.BOSS_HP_MUL
                   * devHpSafe(stageIdx0) * ch1FinalBossHpMul * lateHp
                   * ads * GameConfig.AFFIX_ELITE_BOSS_HP_MUL
                   * GameConfig.ChapterHpMul(chapter, true);

        float atk = baseAtk * (statScale * gs * ds) * waveMul
                    * GameConfig.MONSTER_DAMAGE_MULTIPLIER * GameConfig.BOSS_TTK_ATK_MUL
                    * GameConfig.ChapterAtkMul(chapter, true) * GameConfig.BOSS_ATTACK_MUL
                    * devAtk * lateAtk * ads * GameConfig.AFFIX_ELITE_BOSS_ATK_MUL
                    * GameConfig.ChapterStatAtkMul(chapter, true);

        float interval = (chapter == 1) ? GameConfig.CH1_BOSS_ATK_INTERVAL : GameConfig.MONSTER_BOSS_ATK_INTERVAL;
        float atkSpeed = (1f / Mathf.Max(0.2f, interval)) * GameConfig.MONSTER_ATK_SPEED_MUL
                         * Mathf.Max(0.01f, boss.baseAttackSpeed);
        float critMul = 1f + 0.05f * (GameConfig.DefaultCritMultiplier - 1f);
        return new UnitStat { hp = Mathf.Max(0f, hp), atk = Mathf.Max(0f, atk), dps = Mathf.Max(0f, atk) * critMul * atkSpeed };
    }

    static float devHpSafe(int stageIdx0) => 1f;   // 精英/Boss 血不吃 devHp（Monster.Init 只给普通怪）

    /// <summary>动态难度静态基准（+10%）；不读实时放水/橡皮筋，保证 UI 推荐值稳定。</summary>
    static float AdaptiveBaseline => AdaptiveDifficulty.BASE_MUL;

    // ============================================================
    // 内部：非主线玩法（活动 / 羁绊 / 支线岛 / 终章 / 无限裂隙）
    // 单怪属性复刻 Monster.Init 对应分支；波次骨架复刻 WavePlanner 各模式铺波出口。
    // ============================================================

    enum UnitRole { Normal = 0, Elite = 1, Boss = 2 }

    struct NonMainWave
    {
        public int normal;
        public int elite;
        public int boss;
        public int waveNum;
    }

    /// <summary>返回非主线关卡的决斗容量（已乘 ALPHA），并输出 Boss 基础单发伤害（未乘难度倍率）。</summary>
    static float NonMainCapacity(EnemyPowerContext ctx, out float bossBaseAtk)
    {
        bossBaseAtk = 0f;
        int chapter = Mathf.Clamp(ctx.Chapter, 1, 8);
        int mc = GameConfig.GetMonsterChapter(chapter);
        if (mc <= 0) return 0f;

        bool endless = ctx.Mode == EnemyPowerMode.Endless;
        float E = endless ? GameConfig.EndlessDifficultyMul(ctx.EndlessStage) : 1f;
        float A = endless ? GameConfig.EndlessAttackMul(ctx.EndlessStage) : 1f;
        float mobExtra = endless ? GameConfig.EndlessMobStatMul(ctx.EndlessStage) : 1f;
        bool bigBoss = endless && GameConfig.IsEndlessBigBossStage(ctx.EndlessStage);
        // Monster.Init.chapterFirstHpRule：活动副本（含羁绊，IsActivityDungeon）+ 主线正式关 + 支线岛；裂隙 / 终章不走
        bool chapterFirstHpRule = ctx.Mode == EnemyPowerMode.Activity
                                  || ctx.Mode == EnemyPowerMode.Bond
                                  || ctx.Mode == EnemyPowerMode.SideIsland;

        AverageNormalUnitNonMain(ctx, mc, E, A, mobExtra, chapterFirstHpRule, bigBoss,
            out float avgHp, out float avgDps);
        if (avgHp <= 0f || avgDps <= 0f) return 0f;

        var elite = ComputeNonMainUnit(ctx, mc, UnitRole.Elite, null, E, A, mobExtra, chapterFirstHpRule, bigBoss);
        var boss = ComputeNonMainUnit(ctx, mc, UnitRole.Boss, null, E, A, mobExtra, chapterFirstHpRule, bigBoss);

        var waves = BuildNonMainWaves(ctx, chapter);
        float H = 0f, Dpeak = 0f;
        float wave2Atk = Wave2AtkMul();
        for (int i = 0; i < waves.Count; i++)
        {
            var w = waves[i];
            // 【2026-12-27 自检修正】非主线所有入口（金币/徽记/卷轴/礼物/羁绊/支线岛/终章/裂隙）建关时
            // StageData.stageIndex 恒 0（ChapterManager.Start* 各方法）→ Monster.Init 的 waveMul 恒 1；
            // 旧写法按波序号乘 1.05~1.10 属高估。waveNum 字段保留仅作骨架记录，不参与乘区。
            const float wm = 1f;
            // 【2026-12-27 自检补齐】关内第二波（waveIndex = 1）攻击 ×WAVE2_ATTACK_MUL（真源同实战）：
            // 只抬攻击（dps 与 Boss 单发），血量不变；羁绊副本第 2 波是 Boss 波、支线岛/终章 ch1 小怪只有 1 波
            // → Boss 波下标恰为 1 时单发同样 ×1.12，与 Monster.ApplyWaveAttackBoost 一致。
            float atkMul = (i == 1) ? wave2Atk : 1f;
            float nuHp = avgHp * wm, nuDps = avgDps * wm * atkMul;
            float euHp = elite.hp * wm, euDps = elite.dps * wm * atkMul;
            float buHp = boss.hp * wm, buDps = boss.dps * wm * atkMul;
            if (w.boss > 0) bossBaseAtk = boss.atk * wm * atkMul;
            H += w.normal * nuHp + w.elite * euHp + w.boss * buHp;
            // 一波一波顺序压上：并发峰值取单波最大（普通怪对齐 2 近 + 2 远令牌，精英/Boss 全额计入）
            float d = Mathf.Min(4, w.normal) * nuDps + w.elite * euDps + w.boss * buDps;
            if (d > Dpeak) Dpeak = d;
        }
        if (H <= 0f || Dpeak <= 0f) return 0f;
        return ALPHA * Mathf.Sqrt(H * Dpeak);
    }

    static List<NonMainWave> BuildNonMainWaves(EnemyPowerContext ctx, int chapter)
    {
        switch (ctx.Mode)
        {
            case EnemyPowerMode.Activity:   return ActivityWaves(ctx, chapter);
            case EnemyPowerMode.Bond:       return BondWaves();
            case EnemyPowerMode.SideIsland:
            case EnemyPowerMode.Finale:     return SoloBossWaves(0, chapter);
            case EnemyPowerMode.Endless:    return EndlessWaves(ctx, chapter);
            default: return new List<NonMainWave>();
        }
    }

    /// <summary>资源副本（BuildActivityDungeonWaves）：StageWaveCap 波 × 8~10 只，非首波 ×2；
    /// 三档精英密度平滑递增 [0,1,2] + 0 / +1 / +2，无 Boss（2026-12-27 主人拍板收口初/中/高差距）。
    /// 属性倍率走 <see cref="GameConfig.GetResourceDungeonDifficultyStatScale"/>（1.0 / 1.1 / 1.2）。</summary>
    static List<NonMainWave> ActivityWaves(EnemyPowerContext ctx, int chapter)
    {
        int waveCount = GameConfig.StageWaveCap(chapter);
        int eliteStep = Mathf.Clamp(Mathf.Max(0, ctx.Difficulty), 0, 2);
        int[] baseElite = { 0, 1, 2 };
        var waves = new List<NonMainWave>(waveCount);
        for (int i = 0; i < waveCount; i++)
        {
            int perWave = 9;   // 8~10 均值
            int elite = Mathf.Min(baseElite[Mathf.Min(i, baseElite.Length - 1)] + eliteStep, perWave);
            if (i > 0) perWave = Mathf.RoundToInt(perWave * WavePlanner.NON_FIRST_WAVE_COUNT_MUL);
            elite = Mathf.Min(elite, perWave);   // 非首波 ×2 只放 monsterCount，不放精英额
            waves.Add(new NonMainWave
            {
                normal = Mathf.Max(0, perWave - elite),
                elite = elite,
                boss = 0,
                waveNum = i
            });
        }
        return waves;
    }

    /// <summary>羁绊副本（BuildBondDungeonWaves）：1 波 6 只小怪 + 1 波 Boss（Boss 波不吃非首波 ×2）。</summary>
    static List<NonMainWave> BondWaves()
    {
        return new List<NonMainWave>
        {
            new NonMainWave { normal = 6, elite = 0, boss = 0, waveNum = 0 },
            new NonMainWave { normal = 0, elite = 0, boss = GameConfig.GetBossStageMonsterTotal(), waveNum = 1 }
        };
    }

    /// <summary>支线岛 / 终章追查（SetupBossWave 的 isSoloBossStage 分支）：小怪 ×1.8 + 末尾 1 Boss。</summary>
    static List<NonMainWave> SoloBossWaves(int countStage, int chapter)
    {
        int minions = Mathf.RoundToInt(GameConfig.GetBossStageMinionTotal(countStage, chapter) * 1.8f);
        int minionWaves = Mathf.Clamp(GameConfig.GetSuggestedWaveCount(minions, 0), 3, 7);
        minionWaves = Mathf.Min(minionWaves, Mathf.Max(1, GameConfig.StageWaveCap(chapter) - 1));
        int[] perWave = GameConfig.DistributeMonstersToWaves(minions, minionWaves);
        var waves = new List<NonMainWave>(minionWaves + 1);
        for (int i = 0; i < minionWaves; i++)
        {
            int cnt = i > 0 ? Mathf.RoundToInt(perWave[i] * WavePlanner.NON_FIRST_WAVE_COUNT_MUL) : perWave[i];
            waves.Add(new NonMainWave { normal = cnt, elite = 0, boss = 0, waveNum = i });
        }
        waves.Add(new NonMainWave { normal = 0, elite = 0, boss = GameConfig.GetBossStageMonsterTotal(), waveNum = minionWaves });
        return waves;
    }

    /// <summary>无限裂隙（BuildCombatWaves / SetupBossWave）：怪量按 EndlessMonsterCountStageIdx 映射，
    /// 10 层 Boss / 5 层精英 / 其余普通，非首波 ×2，Boss 本体波不吃 ×2。</summary>
    static List<NonMainWave> EndlessWaves(EnemyPowerContext ctx, int chapter)
    {
        int countStage = GameConfig.EndlessMonsterCountStageIdx(ctx.EndlessStage);
        bool isBoss = GameConfig.IsEndlessBossStage(ctx.EndlessStage);
        bool isElite = GameConfig.IsEndlessEliteStage(ctx.EndlessStage);
        if (isBoss)
        {
            int minions = GameConfig.GetBossStageMinionTotal(countStage, chapter);
            int minionWaves = Mathf.Clamp(GameConfig.GetSuggestedWaveCount(minions, 0), 3, 7);
            minionWaves = Mathf.Min(minionWaves, Mathf.Max(1, GameConfig.StageWaveCap(chapter) - 1));
            int[] perWave = GameConfig.DistributeMonstersToWaves(minions, minionWaves);
            var waves = new List<NonMainWave>(minionWaves + 1);
            for (int i = 0; i < minionWaves; i++)
            {
                int cnt = i > 0 ? Mathf.RoundToInt(perWave[i] * WavePlanner.NON_FIRST_WAVE_COUNT_MUL) : perWave[i];
                waves.Add(new NonMainWave { normal = cnt, elite = 0, boss = 0, waveNum = i });
            }
            waves.Add(new NonMainWave { normal = 0, elite = 0, boss = GameConfig.GetBossStageMonsterTotal(), waveNum = minionWaves });
            return waves;
        }

        int total = isElite ? GameConfig.GetEliteStageMonsterTotal(countStage, chapter)
                            : GameConfig.GetNormalStageMonsterTotal(countStage, chapter);
        int waveCount = GameConfig.StageWaveCap(chapter);
        int[] basePer = GameConfig.DistributeMonstersToWaves(total, waveCount);
        int elitePerWave = isElite ? (chapter <= 1 ? 1 : 3) : 0;
        var list = new List<NonMainWave>(waveCount);
        for (int i = 0; i < waveCount; i++)
        {
            int cnt = basePer[i];
            if (i > 0) cnt = Mathf.RoundToInt(cnt * WavePlanner.NON_FIRST_WAVE_COUNT_MUL);
            int elite = Mathf.Min(elitePerWave, Mathf.Max(0, cnt - 1));
            list.Add(new NonMainWave { normal = cnt - elite, elite = elite, boss = 0, waveNum = i });
        }
        return list;
    }

    /// <summary>
    /// 非主线关卡普通怪平均属性。随机选怪池与实战同口径：WavePlanner.SpawnWave 的 stageIdx 恒取
    /// <c>currentStage.stageIndex</c>（非主线各 Start* 建关均为 0）→ availableSprites 只有 1~2 号普通怪，
    /// 且 waveMul 恒 1。旧写法按裂隙层号映射的 poolStage 取 1..6 号与权重，属高估。
    /// </summary>
    static void AverageNormalUnitNonMain(EnemyPowerContext ctx, int mc,
        float E, float A, float mobExtra, bool chapterFirstHpRule, bool bigBoss,
        out float avgHp, out float avgDps)
    {
        avgHp = 0f;
        avgDps = 0f;
        var list = MonsterStatsTable.GetAllForChapter(mc);
        if (list == null || list.Count == 0) return;

        const int pickStage = 0;
        int tierMax = MonsterUnlockTierTable.GetSpriteIndexMax(0);
        int stageMax = Mathf.Min(MonsterUnlockTierTable.GetStageIndexBonus() + pickStage / 2, tierMax);
        float sumHp = 0f, sumDps = 0f, sumW = 0f;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || e.isBoss) continue;
            if (e.spriteIndex < 1 || e.spriteIndex > stageMax) continue;
            if (e.minWave > pickStage) continue;
            if (e.unlockClearCount > 0) continue;
            var u = ComputeNonMainUnit(ctx, mc, UnitRole.Normal, e, E, A, mobExtra, chapterFirstHpRule, bigBoss);
            float w = NormalPickWeight(pickStage, e.spriteIndex);
            sumHp += u.hp * w;
            sumDps += u.dps * w;
            sumW += w;
        }
        if (sumW <= 0f)
        {
            var first = MonsterStatsTable.Get(mc, 1);
            if (first == null) return;
            var u = ComputeNonMainUnit(ctx, mc, UnitRole.Normal, first, E, A, mobExtra, chapterFirstHpRule, bigBoss);
            avgHp = u.hp;
            avgDps = u.dps;
            return;
        }
        avgHp = sumHp / sumW;
        avgDps = sumDps / sumW;
    }

    /// <summary>非主线单怪属性（waveMul=1）：严格按 Monster.Init 对应分支取乘区，不含公会 / 实时自适应。</summary>
    static UnitStat ComputeNonMainUnit(EnemyPowerContext ctx, int mc, UnitRole role, MonsterStatsEntry e,
        float E, float A, float mobExtra, bool chapterFirstHpRule, bool bigBoss)
    {
        int chapter = Mathf.Clamp(ctx.Chapter, 1, 8);
        bool endless = ctx.Mode == EnemyPowerMode.Endless;
        bool isBoss = role == UnitRole.Boss;
        bool isElite = role == UnitRole.Elite;
        bool eliteOrBoss = isBoss || isElite;

        float statScale = endless ? E : GameConfig.GetStatScale(chapter, 1, 0);
        float atkStatScale = endless ? A : statScale;
        float hpGlobal = endless ? 1f : GameConfig.MONSTER_HP_GLOBAL_MUL;
        bool late = GameConfig.LateGameBuffActive(chapter, 0, false, endless, false);
        float lateHp = late ? (eliteOrBoss ? GameConfig.LATE_ELITE_BOSS_HP_MUL : GameConfig.LATE_MOB_HP_MUL) : 1f;
        float lateAtk = late ? (eliteOrBoss ? GameConfig.LATE_ELITE_BOSS_ATK_MUL : GameConfig.LATE_MOB_ATK_MUL) : 1f;
        float earlyAtk = endless ? 1f : GameConfig.ChapterAtkMul(chapter, eliteOrBoss);
        float affixHp = eliteOrBoss ? GameConfig.AFFIX_ELITE_BOSS_HP_MUL : GameConfig.NON_TUTORIAL_PLAIN_MOB_HP_MUL;
        float affixAtk = eliteOrBoss ? GameConfig.AFFIX_ELITE_BOSS_ATK_MUL : 1f;

        float baseHp = 0f, baseAtk = 0f, baseAtkSpeed = 1f, atkInterval = GameConfig.MONSTER_NORMAL_ATK_INTERVAL;
        if (isBoss)
        {
            var first = MonsterStatsTable.Get(mc, 1);
            float firstHp = first != null ? first.baseHp : 0f;
            // 【2026-12-27 自检修正】非主线 Boss 造型走池内随机（TryPickWaveMonster 非正式主线：10/11/12 等概率）：
            // 10 号 Bow / 11 号 Melee = 物理（chapterFirstHpRule 下 18 倍血），12 号 Ranged = 魔法（12 倍血），
            // 按可用 Boss 行取期望；旧写法恒取 12 号数值 + 物理 18 倍血，与实战（2/3 物理）不一致。
            float hpSum = 0f, atkSum = 0f, spdSum = 0f;
            int cnt = 0;
            for (int sp = GameConfig.BOSS_SPRITE_START; sp <= GameConfig.MONSTERS_PER_CHAPTER; sp++)
            {
                var be = MonsterStatsTable.Get(mc, sp);
                if (be == null || !be.isBoss) continue;
                if (be.unlockClearCount > 0) continue;
                bool magic = MonsterAttackTypeResolver.IsMagicMonster(mc, sp);
                float h, a;
                if (chapterFirstHpRule)
                {
                    h = firstHp * (magic ? 12f : 18f);
                    a = be.baseAttack > 0f ? be.baseAttack : GameConfig.MONSTER_BOSS_ATK;
                }
                else
                {
                    h = be.baseHp >= GameConfig.MONSTER_BOSS_HP * 0.5f ? be.baseHp : GameConfig.MONSTER_BOSS_HP;
                    a = be.baseAttack >= GameConfig.MONSTER_BOSS_ATK * 0.5f ? be.baseAttack : GameConfig.MONSTER_BOSS_ATK;
                }
                hpSum += h;
                atkSum += a;
                spdSum += be.baseAttackSpeed > 0.01f ? be.baseAttackSpeed : 1f;
                cnt++;
            }
            if (cnt > 0)
            {
                baseHp = hpSum / cnt;
                baseAtk = atkSum / cnt;
                baseAtkSpeed = spdSum / cnt;
            }
            else
            {
                baseHp = chapterFirstHpRule ? firstHp * 18f : GameConfig.MONSTER_BOSS_HP;
                baseAtk = GameConfig.MONSTER_BOSS_ATK;
                baseAtkSpeed = 1f;
            }
            atkInterval = GameConfig.MONSTER_BOSS_ATK_INTERVAL;   // 非主线正式关恒全局 1.0
        }
        else if (isElite)
        {
            var first = MonsterStatsTable.Get(mc, 1);
            float firstHp = first != null ? first.baseHp : 0f;
            MonsterStatsTable.TryGetChapterAverage(mc, out float avgHp, out float avgAtk);
            // 精英档：非主线 waveNum=0 → _eliteGlass = ((0 + monsterChapter) & 1) == 1（Monster.Init 同式）
            bool glass = (mc & 1) == 1;
            baseHp = chapterFirstHpRule && firstHp > 0f
                ? firstHp * 15f
                : avgHp * GameConfig.ELITE_HP_FROM_CHAPTER_AVG
                  * (glass ? GameConfig.ELITE_GLASS_HP_MUL : GameConfig.ELITE_TANK_HP_MUL);
            baseAtk = avgAtk * GameConfig.ELITE_ATK_FROM_CHAPTER_AVG
                      * (glass ? GameConfig.ELITE_GLASS_ATK_MUL : GameConfig.ELITE_TANK_ATK_MUL);
            atkInterval = GameConfig.MONSTER_ELITE_ATK_INTERVAL;
            baseAtkSpeed = 1.5f;   // 与主线 ComputeEliteUnit 同档
        }
        else
        {
            baseHp = e != null ? e.baseHp : 0f;
            baseAtk = e != null ? e.baseAttack : 0f;
            baseAtkSpeed = e != null ? e.baseAttackSpeed : 1f;
        }

        bool ranged = !isBoss && e != null
                      && MonsterAttackStyleTable.IsRanged(MonsterAttackStyleTable.Get(mc, e.spriteIndex));
        if (ranged) baseAtk *= GameConfig.MONSTER_RANGED_ATK_MUL;

        float hpScale, endlessEliteHp = 1f, bigBossHp = 1f;
        if (endless)
        {
            hpScale = eliteOrBoss ? E : (E * mobExtra);
            endlessEliteHp = isElite ? GameConfig.ENDLESS_ELITE_HP_MUL : 1f;
            bigBossHp = isBoss && bigBoss ? GameConfig.ENDLESS_BIGBOSS_HP_MUL : 1f;
        }
        else if (eliteOrBoss)
            hpScale = WeaponCombatTable.EliteBossHpMul(chapter, 1, isBoss, 0);
        else
            hpScale = statScale;

        float hp = baseHp * hpScale * hpGlobal
                   * (isBoss ? GameConfig.BOSS_HP_MUL : 1f)
                   * endlessEliteHp * bigBossHp * lateHp * AdaptiveBaseline * affixHp;
        float atk = baseAtk * atkStatScale * GameConfig.MONSTER_DAMAGE_MULTIPLIER
                    * (isBoss ? GameConfig.BOSS_TTK_ATK_MUL : 1f)
                    * earlyAtk * (isBoss ? GameConfig.BOSS_ATTACK_MUL : 1f)
                    * lateAtk * AdaptiveBaseline * affixAtk;
        float atkSpeed = (1f / Mathf.Max(0.2f, atkInterval)) * GameConfig.MONSTER_ATK_SPEED_MUL
                         * Mathf.Max(0.01f, baseAtkSpeed);
        if (ranged) atkSpeed /= 0.6f;
        float critMul = 1f + 0.05f * (GameConfig.DefaultCritMultiplier - 1f);
        return new UnitStat { hp = Mathf.Max(0f, hp), atk = Mathf.Max(0f, atk), dps = Mathf.Max(0f, atk) * critMul * atkSpeed };
    }
}
