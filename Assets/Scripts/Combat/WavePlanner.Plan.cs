using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 波次规划 partial —— 2026-10-18 由 WavePlanner.cs 纯位移拆出（无逻辑改动）
// 职责：铺波与关卡事件（普通/精英/Boss 关铺波、压力阀、事件层 V1.0 及结算/清理）
public partial class WavePlanner
{

    // ---- extracted from BattleManager L1805-L1975 ----
    internal void SetupNormalWaves(int stageIdx)
    {
        BuildCombatWaves(stageIdx, elite: false);
    }

    /// <summary>
    /// 精英关：同随机总量；属性倍率在 SpawnWave 里乘 ELITE_SCALE。
    /// 【2026-10-22 主人拍板 v4.1】正式关精英关在 <see cref="BuildCombatWaves"/> 里按波分流：
    /// 除末波外用普通关编成，只有末波（随 v4.2 按章总波数自然后移）用精英编成。
    /// </summary>
    internal void SetupEliteWaves(int stageIdx)
    {
        BuildCombatWaves(stageIdx, elite: true);
    }

    /// <summary>
    /// 【2026-10-25 主人拍板】正式关每回合波数：全章**定表**（不随机摇）——
    /// ch1=1/2/3、ch2=2/3/4、ch3 起=2/3/4（与 ch2 同表；GameConfig.FormalRoundWaveFixedCounts，公式 = 基数 + 回合下标）。
    /// 返回每回合波数（下标=回合），Σ 即该关小怪总波数；v4.2「按章区间随机摇」口径作废（Min/Max 已删）；
    /// 【2026-11-05】Σ 还要减去 GameConfig.FormalRoundWaveCut(chapter)（Ch2=3、其余=2；末回合扣，见函数内）；Ch3+ 双段爆发补 1 波口径不变。
    /// v4.0「FORMAL_STAGE_WAVE_COUNT 定死 9」更早作废（常量保留退役）。
    /// <para>【路线 B · 合波】上方定表 / 削减全部退出生效（保留不删，下线≠删除）：
    /// 每回合波数改由 <c>r &lt; StageWaveCap(章) ? FormalRoundSubWaves(章) : 0</c> 决定 ——
    /// StageWaveCap 按章定总波数 2/3/4，FormalRoundSubWaves 恒 1（每回合 1 小波合波）。
    /// 故本关总波数 = ch1 2 / ch2 3 / ch3+ 4；下方循环「前 cap 个回合各 1 波、其余 0 波」，Σ=cap，逻辑一行未改。</para>
    /// </summary>
    static int[] RollFormalRoundWaveCounts(int chapter, int grandIndex1Based)
    {
        int rounds = GameConfig.FORMAL_STAGE_ROUND_COUNT;
        int[] counts = GameConfig.FormalRoundWaveFixedCounts(chapter);
        if (counts.Length != rounds)
            Debug.LogError($"[WavePlanner] 回合波数定表长度 {counts.Length} ≠ 回合数 {rounds}（ch{chapter}），请核对 FormalRoundWaveFixedCounts");
        // 【2026-11-05 / 2026-11-11 主人拍板】Ch1 减 2（6→4 波）、Ch2 减 3（9→6 波）、Ch3+ 减 2（9→7 波 + 爆发 = 8 波）：从最后一回合扣（保底 1 波），前两回合不动
        // → 3 回合结构与回合末标记 isRoundEnd 不变；正式主线关普通 / 精英 / Boss 共用本出口。
        // Ch3+ 的「双段爆发」会在第 3 波后补插 1 波；【2026-11-11 主人拍板】Ch1 减 2（6→4 波）、Ch2 减 3（9→6 波）、Ch3+ 减 2（9→7 波 + 爆发 = 8 波）。
        if (counts.Length > 0)
        {
            int cut = Mathf.Clamp(GameConfig.FormalRoundWaveCut(chapter), 0, Mathf.Max(0, counts[counts.Length - 1] - 1));
            counts[counts.Length - 1] -= cut;
        }
        // 【路线 B · 合波】总波数按章 ch1=2 / ch2=3 / ch3+=4（StageWaveCap）。
        // 回合数 FORMAL_STAGE_ROUND_COUNT 仍为 3、数组长度不变，用「前 cap 个回合各 1 波、其余 0 波」表达，Σ=cap；
        // FormalRoundEndFlags 遇到 0 波回合不会越界（acc 已 >= 1）。上方定表/削减保留不删（下线≠删除）。
        int cap = GameConfig.StageWaveCap(chapter);
        // 【历史座数爬坡残留，保留不删】第 1 篇第 5 座起放宽到 3 回合；路线 B 下 grand 恒 1，本分支不触发，
        // ch1 维持 cap=2。StageWaveCap 的其他消费方（非正式关钳制 / Boss 小怪波 / 活动副本）一律不动。
        if (chapter <= 1 && Mathf.Max(1, grandIndex1Based) >= 5 && cap < 3) cap = 3;
        // 【2026-11-30 主人拍板】除引导关外正式关每关多一波：多开一个回合槽、cap 同步 +1。
        // 每回合 1 波 → 波数 +1，且新波天然是跨大波边界（「下一波来袭」由波清链的 crossRound 自动播）。
        // 真源 = ExtraFormalWaveCount()（WavePlanner.ExtraWave.cs），副本 / 羁绊 / 裂隙不吃。
        int extraWaves = ExtraFormalWaveCount();
        if (extraWaves > 0)
        {
            var ext = new int[counts.Length + extraWaves];
            System.Array.Copy(counts, 0, ext, 0, counts.Length);
            counts = ext;
            cap += extraWaves;
        }
        for (int r = 0; r < counts.Length; r++)
        {
            // 【路线 B · 合波】每回合 1 小波（FormalRoundSubWaves 恒 1），前 cap 个回合有波、其后为 0。
            // 小波之间 1 秒流式压上、跨回合才播「下一波来袭」。
            counts[r] = r < cap ? GameConfig.FormalRoundSubWaves(chapter, grandIndex1Based, r) : 0;
        }
        return counts;
    }

    /// <summary>
    /// 【2026-10-22 主人拍板 v4.2】按每回合波数表铺出回合末标记数组：
    /// 每回合的最后一波（累计下标压线处）置 true，供 WaveData.isRoundEnd 落位；总长 = Σ 波数。
    /// </summary>
    static bool[] FormalRoundEndFlags(int[] roundWaveCounts)
    {
        var flags = new bool[roundWaveCounts.Sum()];
        int acc = 0;
        for (int r = 0; r < roundWaveCounts.Length; r++)
        {
            acc += roundWaveCounts[r];
            flags[acc - 1] = true;
        }
        return flags;
    }

    void BuildCombatWaves(int stageIdx, bool elite)
    {
        // 无限裂隙：怪量随绝对层数涨（映射进主线怪量曲线输入域），关内序号恒 0 不能反映层数
        if (BattleManager.Instance != null && BattleManager.Instance.IsEndlessRift)
            stageIdx = GameConfig.EndlessMonsterCountStageIdx(BattleManager.Instance.EndlessRiftStage);

        _lastWaveSprites.Clear();
        // 【2026-10-26 词缀怪】每关重置吐槽去重：每关每种词缀介绍一次、荆棘吐槽一次
        MonsterAffixBanter.ResetForStage();
        // 【2026-12-25】小队战术 AI 的 ResetForBattle 已上移到 BattleManager 进关统一出口（覆盖 SetupBossWave），此处不再重复调
        float startX = GetStageStartX();
        var points = GetSpawnPointsSortedByX();
        var usable = new List<Transform>();
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i] != null && points[i].position.x >= startX - 2f)
                usable.Add(points[i]);
        }

        // 【2026-10-23 主人拍板；2026-12-27 收口三档差距】活动副本（金币/徽记/卷轴/礼物四本共用）定死波次骨架：
        // 初级(0) 精英 [0,1,2] 无 Boss；中级(1) 每波精英 +1；高级(2) 每波精英 +2，均无 Boss。
        // 属性倍率同步改走 GameConfig.GetResourceDungeonDifficultyStatScale（1.0 / 1.1 / 1.2），
        // 使中级落在初高正中；原「高级 80~90% 精英 + 末 2 波各 1 Boss」造成战力断档，已停用。
        // 【2026-11-09 主人拍板「羁绊本不算活动副本，算是关卡的复制品」】判据从 IsActivityDungeon
        // 收窄成 IsResourceDungeon（金币/徽记/卷轴/礼物四本）——羁绊本回到普通关卡的波次生成。
        if (bm != null && bm.IsResourceDungeon)
        {
            BuildActivityDungeonWaves(startX, usable);
            return;
        }
        // 【T10 2026-11-09】羁绊副本定死 2 波：1 波小怪 + 末波必出 Boss（章节池）。
        // 判据用 IsBondDungeon，不塞回 IsResourceDungeon；只动羁绊本自己的波表，别的模式一行不碰。
        if (bm != null && bm.IsBondDungeon)
        {
            BuildBondDungeonWaves(startX, usable);
            return;
        }

        // 【2026-12-11 执照改为挑战考官考出来】执照考核：1 波 = 考官本体。
        // 怪物考官（KindBoss）走该章 Boss 段（isBossWave=true，章节池取模板，同羁绊本 Boss）；
        // 人形考官（KindMerc）波留空，由首波口 LicenceExamSpawner 生成佣兵实体。判据 IsLicenceExam，别的模式一行不碰。
        if (bm != null && bm.IsLicenceExam)
        {
            BuildLicenceExamWaves(startX, usable);
            return;
        }

        StageType spawnType = elite ? StageType.Elite : StageType.Normal;

        bool formalMain = bm != null && bm.IsFormalMainRun;
        // 【2026-10-22 主人拍板】正式关（主线 Normal 模式）波数口径：
        // v4.0「定死 9 波」已作废（v4.2）——改按「3 回合 × 每回合按章取数」累加
        // （2026-10-25 主人拍板：全章定表 ch1=1/2/3=6 波、ch2=2/3/4=9 波、ch3 起=2/3/4=9 波（与 ch2 同表）；
        // Boss 关另加末位 1 Boss 波，见 SetupBossWave）。
        // 引导局（TutorialDirector 直刷）/金币本/无限裂隙不摇（IsFormalMainRun 过滤），口径一行不动。
        // 刷怪点 hardMax 钳制对正式关**不生效**（v4.0 同口径延续）：anchor 取 usable[Mathf.Min(i, count-1)]、
        // 无刷怪点走虚拟 X（VIRTUAL_WAVE_SPACING），波数与刷怪点数量解耦，不会出 0 波；
        // ch4+ 封顶 9 波 ≤ STAGE_WAVE_MAX，与 v4.0 定死 9 时同一钳制面，无需新钳制。
        int[] formalRoundWaves = null;
        bool[] formalRoundEnd = null;
        if (formalMain)
        {
            formalRoundWaves = RollFormalRoundWaveCounts(CurrentChapter, CurrentGrand);
            formalRoundEnd = FormalRoundEndFlags(formalRoundWaves);
            // 【2026-11-23 主人拍板·狗营救分镜】整数制关 3（精英）剧情关波数 +1（ch1 2→3）：
            // 把「狗陪打普通怪 / 狗被打跑 + 首领来袭 / 精英出场 + 狗归队」拆成三段戏。
            // 总怪量仍走 FormalStageMonsterTotal 按 3 波摊（总量不变，只是每波更少）；
            // 末波仍是精英波（下方 formalEliteSplit 天然生效）；回合末标记只留新末波一枚，
            // 清波链判定/抽奖窗次数与原来一致（仍 1 次）。
            // formalRoundWaves 不扩：它只被 ch3+ 双段爆发 RecomputeClimaxRoundEnd 消费，关 3（ch1）不触发。
            if (elite && bm != null && bm.IsPetRescueStageUncleared)
            {
                int extLen = formalRoundEnd.Length + 1;
                formalRoundEnd = new bool[extLen];
                formalRoundEnd[extLen - 1] = true;
                Debug.Log("[WavePlanner] 关 3 狗营救剧情关：波数 " + (extLen - 1) + " → " + extLen + "（末波精英，总怪量不变）");
            }
        }
        int formalTotalWaves = formalRoundEnd != null ? formalRoundEnd.Length : 0;
        // 【2026-10-22 主人拍板 v4.1】正式关精英关按波分流：只有末波（总波数第末波）用精英编成，
        // 其余波走普通关编成。原整关全精英编成路径（elite 对全部波生效：模式池 + 每波精英追加）保留退役不删 —— 非正式关精英关（金币本等）仍走原路径。
        bool formalEliteSplit = formalMain && elite;

        // —— V3.0：模式只给「原型池 / 波数范围 / 人数倍率」，每一波在池里现抽 ——
        // 关卡可以重复出现，但同一模式的两次进关，波次组成与波次种类都不一样。
        // 抽不到（没配表 / 该章没候选）就整段跳过，行为与 V3.0 之前完全一致。
        var mode = StageModeTable.Draw(CurrentChapter, stageIdx, spawnType);
        int total;
        int waveCount;
        int[] perWave;
        List<string> archIds = null;
        _stageModeName = "";
        _stageModeTelegraph = "";
        if (mode != null && WaveArchetypeTable.HasData && mode.HasPool)
        {
            // 波数上限 = 刷怪点数量（多出来的波会共用一个 anchor，触发 X 撞车）
            int hardMax = usable.Count > 0 ? Mathf.Clamp(usable.Count, 1, GameConfig.STAGE_WAVE_MAX) : 0;
            // 【2026-10-25 主人拍板】正式关波数 = 3 回合 × 每回合按章定表（见上方 formalRoundWaves）；
            // v4.2「按章区间随机摇」口径作废。hardMax 钳制只作用于非正式关抽签（RollWaveCount），正式关与 v4.0 同样不钳。
            waveCount = formalMain
                ? formalTotalWaves
                : StageModeTable.RollWaveCount(mode, ComputeWaveBonus(mode), hardMax);
            if (!formalMain) waveCount = Mathf.Min(waveCount, GameConfig.StageWaveCap(CurrentChapter));

            // 逐波摇原型（受 maxRun 软约束），同一个模式也摇不出一模一样的序列
            archIds = new List<string>(waveCount);
            for (int i = 0; i < waveCount; i++)
                archIds.Add(StageModeTable.RollArchetype(mode, archIds));

            // 每波人数独立摇，总怪量 = Σ，不再先定总量再切分（避免被 cap 截断）
            perWave = new int[waveCount];
            total = 0;
            for (int i = 0; i < waveCount; i++)
            {
                perWave[i] = RollWaveMonsterCount(archIds[i], mode, stageIdx);
                total += perWave[i];
            }
            _stageModeName = mode.name;
            _stageModeTelegraph = mode.telegraph;
        }
        else
        {
            total = elite
                ? GameConfig.GetEliteStageMonsterTotal(stageIdx, CurrentChapter)
                : GameConfig.GetNormalStageMonsterTotal(stageIdx, CurrentChapter);
            int waveCountMin = GameConfig.STAGE_WAVE_MIN;
            int waveCountMax = GameConfig.STAGE_WAVE_MAX;
            if (StageSpawnTable.TryResolve(CurrentChapter, stageIdx, spawnType, out var spawnRule))
            {
                if (!spawnRule.useFormulaForTotal && spawnRule.monsterTotal > 0)
                    total = spawnRule.monsterTotal;
                waveCountMin = Mathf.Max(1, spawnRule.waveCountMin);
                waveCountMax = Mathf.Max(waveCountMin, spawnRule.waveCountMax);
            }
            waveCount = GameConfig.GetSuggestedWaveCount(total, usable.Count);
            waveCount = Mathf.Clamp(waveCount, waveCountMin, waveCountMax);
            // 【2026-10-25 主人拍板】正式关波数 = 3 回合 × 每回合按章定表（模式池缺失时的兜底路径与主路径同口径）。
            // v4.0 原注释：不走 DistributeMonstersToWaves：它有「每波下限 2」的钳制，会把 10-15 抬到 ≥18 = 私自改总量。
            if (formalMain)
                waveCount = formalTotalWaves;
            if (!formalMain) waveCount = Mathf.Min(waveCount, GameConfig.StageWaveCap(CurrentChapter));
            // 【2026-10-22 主人拍板 v4.1】DistributeMonstersKeepTotal（v4.0 均摊口径）对正式关停用、函数保留不删：
            // 正式关每波怪数改为「每波独立摇 10-15」，见下方统一覆盖段。
            if (formalMain)
                perWave = DistributeMonstersKeepTotal(total, waveCount);
            else
                perWave = GameConfig.DistributeMonstersToWaves(total, waveCount);
        }

        // 【2026-10-22 主人拍板 v4.1】正式关每波怪数独立摇 10-15，不分摊：
        // 无论模式池路径还是公式兜底路径，正式关统一每波 Random.Range(10,16)（新常量
        // GameConfig.FORMAL_WAVE_MONSTERS_MIN/MAX），不再把关卡总怪数均摊到波（上午的 DistributeMonstersKeepTotal 停用保留）。
        // 【2026-10-25 主人拍板】波数改按章定表（formalTotalWaves），覆盖段照新波数循环即可，怪数口径不变。
        // 总怪量随总波数浮动（ch1 6 波 ~60-90 / ch2 9 波 ~90-135 / ch3+ 7 波 ×10~15）；精英末波同口径（编成为精英）。
        // ⚠ 性能口径不变：怪是分波刷的、前波不死光不刷后波，同屏峰值仍 ~15 只，与此前性能测试口径一致。
        // 引导局 / 金币本 / 无限裂隙不走本段，怪数口径一行不动。
        // 【2026-10-23 主人拍板】第 1 波减半、第 2 波减 1/4（折扣真源 = GameConfig.FORMAL_WAVE1/2_DISCOUNT），
        // 在摇号处直接落地（唯一入口），不影响精英追加额 / Boss 波编成。
        if (formalMain)
        {
            // 【2026-11-18 路线 B 拍板】数量口径：
            // ① 本关总量走定表 FormalStageMonsterTotal（严格随关卡序号递增、涨幅压小），不动；
            // ② 取消首波钉死 FORMAL_FIRST_WAVE_MIN（合波后不再单独保底；常量 / 函数保留不删，仅退役）；
            // ③ 总量按「波权重」递增摊到所有波（含首波），末波吃余数保证 Σ==wantTotal ——
            //    压平峰值，避免合波后单波爆到 30+（历史钉死首波导致 ch1 单波 45 的坑已废弃）。
            //    首波自然落在均摊值（ch1末≈26 / ch1初≈13 / ch2末≈19 / ch3末≈20 / ch3初≈12），击杀币够抽（经济口径不变）。
            int wantTotal = GameConfig.FormalStageMonsterTotal(CurrentChapter, CurrentGrand, stageIdx);
            // 【2026-11-30】多出来的那一波要带自己的怪：总量按「新波数/原波数」等比放大，
            // 每波密度与加波前一致（不是把原来的怪摊薄）。
            int extraWaves = ExtraFormalWaveCount();
            // 【2026-12-20 主人「第一关第一波怪太多、打半天打不完，重新调一版」】
            // 第一章不加波膨胀：总量仍按 FormalStageMonsterTotal 定表（1-1=24 / 1-2=29 / 1-3=34 …，12-31 上调后），
            // 多出来的那一波从原有总量里摊（1-1 曾 14→21→再被非首波×2 → [5,10,22]=37 只）。
            if (CurrentChapter > 1 && extraWaves > 0 && waveCount > extraWaves)
                wantTotal = Mathf.RoundToInt(wantTotal * waveCount / (float)(waveCount - extraWaves));
            total = 0;
            int waveMax = GameConfig.FormalWaveMaxOf(CurrentChapter);
            if (waveCount > 0)
            {
                if (CurrentChapter <= 1 && waveCount >= 2)
                {
                    // 【2026-12-20 主人「第一关第一波怪太多、打半天打不完，重新调一版」】
                    // 第一章尖峰节奏 + 非首波×2 合并成一套权重（唯一分配口，不再在统一出口二次翻倍）：
                    //   首波 CH1_FIRST_WAVE_WEIGHT(1.5) / 中间波 NON_FIRST_WAVE_COUNT_MUL(2) / 末波 2×FORMAL_WAVE_PEAK_WEIGHT(1.5)=3.0，
                    //   末波吃余数、Σ 恒等于 wantTotal；末波超 waveMax(32) 由下方峰值封顶守卫削峰填谷。
                    // 【2026-12-31 前期怪量提爽感】旧权重 1/2/4.4 占比 13.5/27/59.5 → 现 1.5/2/3 占比 23.1/30.8/46.2。
                    // 结果：1-1 [6,7,11]=24、1-2 [7,9,13]=29、1-3 [8,10,16]=34、1-9 [13,18,26]=57（全章峰值 26）。
                    float ch1WeightSum = 0f;
                    for (int k = 0; k < waveCount; k++)
                        ch1WeightSum += Ch1FinalWaveWeight(k, waveCount);
                    int ch1Allocated = 0;
                    for (int k = 0; k < waveCount; k++)
                    {
                        int v = k == waveCount - 1
                            ? Mathf.Max(1, wantTotal - ch1Allocated)
                            : Mathf.Max(1, Mathf.RoundToInt(wantTotal * Ch1FinalWaveWeight(k, waveCount) / ch1WeightSum));
                        ch1Allocated += v;
                        perWave[k] = v;
                    }
                }
                else
                {
                    float weightSum = 0f;
                    for (int k = 0; k < waveCount; k++) weightSum += 1f + k * GameConfig.FORMAL_WAVE_WEIGHT_STEP;
                    int allocated = 0;
                    for (int k = 0; k < waveCount; k++)
                    {
                        int v = (k == waveCount - 1)
                            ? Mathf.Max(1, wantTotal - allocated)     // 末波吃余数，Σ 恰等于 wantTotal
                            : Mathf.Max(1, Mathf.RoundToInt(wantTotal * (1f + k * GameConfig.FORMAL_WAVE_WEIGHT_STEP) / weightSum));
                        allocated += v;
                        perWave[k] = v;
                    }
                }
                // 峰值封顶守卫：全波均摊后峰值已 ≤ waveMax，本段自然不触发，保留不删（下线≠删除）
                int peak = waveMax;
                int actual = perWave[0];
                for (int k = 1; k < waveCount; k++)
                {
                    if (perWave[k] > peak) perWave[k] = peak;
                    actual += perWave[k];
                }
                int leftover = wantTotal - actual;
                for (int k = 1; k < waveCount && leftover > 0; k++)
                {
                    int room = peak - perWave[k];
                    if (room <= 0) continue;
                    int add = Mathf.Min(room, leftover);
                    perWave[k] += add;
                    leftover -= add;
                }
                for (int i = 0; i < waveCount; i++) total += perWave[i];
            }
            // 单波峰值守口径：表配错（波数太少 / 总量太大）时露白，不静默截断
            int peakWave = 0;
            for (int i = 0; i < waveCount; i++) if (perWave[i] > peakWave) peakWave = perWave[i];
            if (peakWave > waveMax)
            {
                Debug.LogError($"[WavePlanner] ch{CurrentChapter}-{stageIdx + 1} 单波 {peakWave} 只超出同屏峰值口径 " +
                               $"{waveMax}（总量 {wantTotal} / 波数 {waveCount}），" +
                               "请调整 FormalStageMonsterTotal 或 FormalRoundSubWaves");
            }
        }

        // 精英关本波精英追加额（2026-10-14 主人拍板口径，见下方 elite 段）
        int eliteWaveBonus = 0;
        for (int i = 0; i < waveCount; i++)
        {
            // 【2026-10-22 主人拍板 v4.1】正式关精英关按波分流：只有末波（总波数末波）是精英波，
            // 其余波走普通关编成；非正式关保持原口径（整关精英）。
            bool waveIsElite = formalEliteSplit ? (i == waveCount - 1) : elite;
            if (waveIsElite)
            {
                // 【2026-10-14 主人拍板】精英关每波 = 普通怪 + 2~4 只精英，不再是整波全精英：
                //   ① 每波下限抬到 3 只，保证「2 精英 + 1 普通」成立；
                //   ② 总精英数在 2~4 里摇（多点少点随缘，不固定），原型自带精英（A06/A07 的 elite=1）
                //      算在这个总盘子里，不叠加；
                //   ③ 真正「哪些槽位是精英」仍走 CoSpawnWaveMonsters 的 eliteQuota 一处真源。
                perWave[i] = Mathf.Max(3, perWave[i]);
                int archElite = 0;
                if (archIds != null && i < archIds.Count)
                {
                    var a0 = WaveArchetypeTable.Get(archIds[i]);
                    if (a0 != null) archElite = a0.elite;
                }
                // 【2026-11-11 主人拍板「前期精英波只有一个精英」】第 1 章精英波固定 1 只精英
                //   （1-3 试了 3 次、3 个职业都过不去，精英波来得太早战力跟不上）；
                //   第 2 章起维持 2~4 随缘口径不动。
                int wantElite = CurrentChapter <= 1
                    ? 1
                    : Mathf.Clamp(UnityEngine.Random.Range(2, 5), 1, perWave[i] - 1);
                eliteWaveBonus = Mathf.Max(0, wantElite - archElite);
            }
            Transform anchor = (usable.Count > 0) ? usable[Mathf.Min(i, usable.Count - 1)] : null;
            float triggerX;
            if (anchor != null)
                triggerX = anchor.position.x;
            else
                triggerX = startX + 3.5f + i * GameConfig.VIRTUAL_WAVE_SPACING;

            var wave = new WaveData
            {
                triggerX = triggerX,
                spawnAnchor = anchor,
                monsterCount = perWave[i],
                isBossWave = false,
                // 【2026-10-22 主人拍板 v4.2】每回合的最后一波标记回合末（波清链据此弹抽奖窗）；
                // 仅正式关铺波路径填写，其余路径默认 false
                isRoundEnd = formalRoundEnd != null && i < formalRoundEnd.Length && formalRoundEnd[i],
                spawned = false,
                aliveCount = 0
            };
            // ===== T2 敌对乱入·按剧情节点打标（唯一分派出口 = IntruderEventDirector）=====
            // Plan 阶段拿得到 CurrentChapter，但拿不到显式 storyNode 回调，故按 T0 口径拼 "preBattle:"+CurrentChapter
            // 作为节点键；triggerNode 的 waveN 与本波序号 i+1 对齐（wave1 = 第 1 波 = 索引 0）。
            // 后续若改成真正的剧情回调节点，这里换成回调传入的 storyNode 即可，勿在别处另写查表。
            if (formalMain && !bm.IsTutorialRun)
            {
                string intruderNode = "preBattle:" + CurrentChapter;
                if (IntruderEventDirector.TryGetIntruderForNode(intruderNode, out var intruderEv)
                    && intruderEv.chapter == CurrentChapter
                    && IntruderEventDirector.IsBanditFlavorStage(stageIdx))
                {
                    // 【2026-11-26 主人拍板】强盗当「调味剂」每关必出：打标不再受剧情「看过」旗抑制。
                    // 老档在第6关已看过强盗剧情 → 若继续拿该旗挡打标，关3/关7 会一只强盗都不刷。
                    // 一次性语义下沉到「剧情对话」层（CoAnnounce 分支查旗/写旗），战斗编成只认关位。
                    // 难度口径不变：强盗怪困难/噩梦照出，剧情对话只在普通难度播（播放层 NormalOnlyContentAllowed 隔离）。
                    string trig = intruderEv.triggerNode;
                    bool waveHit = !string.IsNullOrEmpty(trig)
                        && trig.StartsWith("wave", System.StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(trig.Substring(4), out int intruderWaveNo)
                        && intruderWaveNo == i + 1;
                    // 【2026-11-26 主人拍板】强盗只留关 7 当「调味剂」：替换该关末波
                    //（关 3 同日改回本章怪物末波 / 关 7 = 压轴普通波），不再用表里的 wave1。表 triggerNode 口径保留不删，
                    // 仅对调味关覆盖为目标末波；slot / assetIds / 记账全部沿用既有强盗链路，零外溢。
                    if (IntruderEventDirector.IsBanditFlavorStage(stageIdx))
                        waveHit = i == waveCount - 1;
                    if (waveHit)
                    {
                        wave.intruderEventId = intruderEv.eventId;
                        // 【2026-11-26 主人拍板】强盗三人组按 Boss 出场：波级打 Boss 标记 →
                        // 播「首领来袭」大图、切 Boss 曲、不再流式叠刷（强盗槽已占满本波名额）。
                        // 顶部血条另由 Mercenary.IsBandit 接入（见 BattleBossHpBar.PickTargets）。
                        wave.isBossWave = true;
                        wave.intruderSlotCount = Mathf.Min(intruderEv.replaceCount, wave.monsterCount);
                        // 【2026-11-22 主人拍板】强盗和普通怪是两类，禁止同波出现：乱入波整波只出强盗。
                        // monsterCount 压到强盗数 → Execute 循环只跑这几只、全部命中强盗分支，普通怪一个不刷；
                        // 任务目标 / 清场记账 / 车道分配自动跟着一致（强盗记账四件套见 Execute.cs:597-601）。
                        wave.monsterCount = wave.intruderSlotCount;
                        int intruderSeed = CurrentChapter * 1000 + stageIdx;
                        if (IntruderEventDirector.TryPickIntruderForNode(intruderNode, intruderSeed, out var pickedIds))
                            wave.intruderAssetIds = pickedIds;
                        GamePerf.Log($"[Intruder] Ch{CurrentChapter} 第{i + 1}波打标 event={intruderEv.eventId} slots={wave.intruderSlotCount} seed={intruderSeed}");
                    }
                }
            }
            // 原型接管进场方向 / 出怪间隔 / 人数上限 / 近远编成 / 精英额度
            // 【2026-10-22 主人拍板 v4.1】正式精英关的第 1-8 波不挂精英模式原型（普通关编成同款：无原型）；
            // 末波照常挂精英池原型。原「全波挂精英池原型」路径保留退役。
            bool splitOffArch = formalEliteSplit && i < waveCount - 1;
            ApplyArchetypeToWave(wave, splitOffArch ? "" : (archIds != null ? archIds[i] : ""));
            // 【2026-10-20 主人拍板】普通小怪波近远编成随机摇定（全近战/混合/全远程）；
            // 精英波不摇 —— 精英关编成由模式原型接管（箭雨全远程等），保持既有拍板。
            // v4.1：正式精英关的普通波（1-8 波）按普通关口径摇编成。
            if (!waveIsElite) wave.compositionStyle = RollWaveComposition();
            // 【2026-10-14 主人拍板】精英关每波 2~4 只精英（旧值固定 +1，且 SpawnWave 曾整波乘精英缩放）
            if (waveIsElite) wave.eliteBonus = eliteWaveBonus;
            _waves.Add(wave);
        }

        // 【2026-10-26 前期优化·机枢】三档难度曲线（仅正式主线关 formalMain 生效）：
        //  Ch1 简单 → 无特殊处理；
        //  Ch2 普通有变化 → 本关某波(非首波)塞 1 只「签名怪」(指定精灵+词缀的迷你精英)，给每关不同的长相；
        //  Ch3+ 靠运气 → 在 Ch2 基础上再加「第3波双段爆发」(紧接加重段，段上挂签名怪) + 事件层(见 PlanStageEvents)。
        // 全部不动 stage_spawn 公式、不加 Normal 模式行；插入爆发段后重算 isRoundEnd，保证抽奖窗链路不错位。
        if (formalMain && stageIdx >= GameConfig.CLIMAX_MIN_STAGE)
        {
            int tier = GameConfig.GetChapterSpiceTier(CurrentChapter);
            // 2026-11-12 波数压到上限后本段不再触发，Ch3+ 改走下面签名怪分支；代码保留不删
            if (tier >= GameConfig.SPICE_LUCK && _waves.Count > GameConfig.CLIMAX_WAVE_INDEX && _waves.Count < GameConfig.StageWaveCap(CurrentChapter))
            {
                // Ch3+「靠运气」：第3波后插一段紧接加重波，签名怪挂在这段上 = 本关那只特殊怪
                var w3 = _waves[GameConfig.CLIMAX_WAVE_INDEX];
                int burstCount = Mathf.Max(1, Mathf.CeilToInt(w3.monsterCount * GameConfig.CLIMAX_W2_MUL));
                var burst = new WaveData
                {
                    triggerX = w3.triggerX + GameConfig.CLIMAX_GAP,
                    spawnAnchor = w3.spawnAnchor,
                    monsterCount = burstCount,
                    isBossWave = false,
                    isRoundEnd = false,
                    spawned = false,
                    aliveCount = 0,
                    compositionStyle = w3.compositionStyle,
                };
                GameConfig.GetSignatureMonster(CurrentChapter, stageIdx, out int sigSprite, out string sigBias);
                burst.signatureSpriteIndex = sigSprite;
                burst.signatureAffixBias = sigBias;
                _waves.Insert(GameConfig.CLIMAX_WAVE_INDEX + 1, burst);
                RecomputeClimaxRoundEnd(formalRoundWaves, GameConfig.CLIMAX_WAVE_INDEX);
                _totalWaves = _waves.Count;
                GamePerf.Log($"[WavePlanner] Ch{CurrentChapter} 双段爆发：插入爆发段 count={burstCount} sprite={sigSprite} affix={sigBias} @x={burst.triggerX:F1}");
            }
            else if (tier >= GameConfig.SIGNATURE_CHAPTER_MIN)
            {
                // Ch2「普通有变化」：本关某波(非首波)塞 1 只签名怪，给每关不同的长相+词缀
                int idx = Mathf.Min(_waves.Count - 1, GameConfig.CLIMAX_WAVE_INDEX);
                if (idx > 0)
                {
                    GameConfig.GetSignatureMonster(CurrentChapter, stageIdx, out int sigSprite, out string sigBias);
                    _waves[idx].signatureSpriteIndex = sigSprite;
                    _waves[idx].signatureAffixBias = sigBias;
                    GamePerf.Log($"[WavePlanner] Ch{CurrentChapter} 签名怪：挂第{idx + 1}波 sprite={sigSprite} affix={sigBias}");
                }
            }
        }

        // 【2026-11-30】非首波怪数加倍：必须在词条配额之前，保证配额比例跟新怪数一致
        ApplyNonFirstWaveCountScale();
        // 【2026-11-05 主人拍板】词条怪每关配额：铺完波按曲线摊名额（先于事件层；事件改怪数只会让名额更宽松）
        InitAffixQuota(stageIdx);
        PlanStageEvents();
        _totalWaves = _waves.Count;
        string tag = elite ? "精英关" : "普通关";
        string modeTag = string.IsNullOrEmpty(_stageModeName) ? "无模式(旧逻辑)" : $"模式={_stageModeName}[{_stageModeTelegraph}]";
        if (elite)
        {
            // 每波下限抬到 3 只后重算总怪量，保持日志与实际刷怪一致
            int sum = 0;
            for (int i = 0; i < perWave.Length; i++) sum += perWave[i];
            total = sum;
        }
        GamePerf.Log($"[BattleManager] {tag} stage={stageIdx + 1} {modeTag} 总怪={total} → {_totalWaves}波 [{string.Join(",", perWave)}] 刷怪点={usable.Count} 起点={startX:F1}");
        for (int i = 0; i < _waves.Count; i++)
        {
            var w = _waves[i];
            string an = w.spawnAnchor != null ? w.spawnAnchor.name : "virtual";
            float ax = w.spawnAnchor != null ? w.spawnAnchor.position.x : w.triggerX;
            string archTag = "";
            if (!string.IsNullOrEmpty(w.archetypeId))
            {
                var a = w.Archetype;
                string enter = a != null ? a.enter.ToString() : "?";
                archTag = $" 原型={w.archetypeId}/{enter}/stagger={w.staggerOverride:F2}";
            }
            string eliteTag = w.eliteBonus > 0 ? $" 精英追加={w.eliteBonus}" : "";
            string compTag = CompositionTag(w.compositionStyle);
            GamePerf.Log($"[BattleManager]   第{i + 1}波 anchor={an} worldX={ax:F2} count={w.monsterCount}{archTag}{eliteTag}{compTag}");
        }
    }

    /// <summary>
    /// 【2026-10-26 前期优化】双段爆发插入后重算回合末标记：找到插入位置所属回合、该回合数 +1，
    /// 再按新回合波数表重铺 isRoundEnd，保证抽奖窗链路（BattleManager 波清链）不错位。
    /// roundCounts 即本方法执行时的 formalRoundWaves（每回合波数表），原地 +1 后长度 = 插入后总波数。
    /// </summary>
    void RecomputeClimaxRoundEnd(int[] roundCounts, int insertIndex)
    {
        if (roundCounts == null || _waves == null) return;
        int acc = 0, r = 0;
        for (; r < roundCounts.Length; r++)
        {
            if (insertIndex < acc + roundCounts[r]) break;
            acc += roundCounts[r];
        }
        if (r < roundCounts.Length) roundCounts[r] += 1;
        bool[] flags = FormalRoundEndFlags(roundCounts);
        for (int i = 0; i < _waves.Count && i < flags.Length; i++)
            _waves[i].isRoundEnd = flags[i];
    }

    /// <summary>
    /// 【2026-10-23 主人拍板】活动副本（金币/徽记共用）定死波次：3 波 × 每波 10 只，按难度分层：
    /// 初级(0)：精英 [0,1,2]、无 Boss（原「金币副本·初级」口径原样保留）；
    /// 中级(1)：每波数量不变，精英在初级基础上每波 +1~2（[1~2, 2~3, 3~4]）；
    /// 高级(2)：每波数量不变，精英每波 80~90%（8~9 只），最后 2 波各带 1 个 Boss（Boss 占波内最后名额，
    ///          精英/Boss 都算在 10 只里）。无限裂隙不选难度，不进本方法。
    /// 精英占波内最后名额（eliteBonus → CoSpawnWaveMonsters 的 eliteQuota 一处真源，精英体型/数值照常生效），
    /// Boss 槽走 bossCountInWave 尾槽口径（不吃精英额度）。
    /// 带精英/Boss 的波不摇近远编成（照既有精英波口径 compositionStyle=0）；纯小怪波按普通波口径摇。
    /// </summary>
    /// <summary>
    /// 【T10】羁绊副本波次骨架：1 波小怪 + 末波 Boss，共 2 波。
    /// Boss 图走章节池（ConfigManager.GetAvailableSpriteIndices(..., isBossWave=true)），不新增美术。
    /// 末波 isBossWave=true 让 TryPickWaveMonster 挑 Boss 模板；通关链靠「所有波刷完且无活怪」，与关卡类型无关。
    /// </summary>
    void BuildBondDungeonWaves(float startX, List<Transform> usable)
    {
        const int bondMinionCount = 6;
        for (int i = 0; i < 2; i++)
        {
            bool boss = i == 1;
            Transform anchor = (usable.Count > 0) ? usable[Mathf.Min(i, usable.Count - 1)] : null;
            float triggerX = anchor != null
                ? anchor.position.x
                : startX + 3.5f + i * GameConfig.VIRTUAL_WAVE_SPACING;
            if (boss && endPoint != null) triggerX = endPoint.position.x - 3f;
            var wave = new WaveData
            {
                triggerX = triggerX,
                spawnAnchor = anchor,
                monsterCount = boss ? GameConfig.GetBossStageMonsterTotal() : bondMinionCount,
                isBossWave = boss,
                isRoundEnd = false,
                spawned = false,
                aliveCount = 0,
                eliteBonus = 0,
                bossCountInWave = 0
            };
            if (!boss) wave.compositionStyle = RollWaveComposition();
            _waves.Add(wave);
        }
        // 【2026-11-30】羁绊本非首波加倍（末波 Boss 本体在统一出口里跳过）
        ApplyNonFirstWaveCountScale();
        PlanStageEvents();   // 候选波 = 非 Boss 且非首波，羁绊本 2 波天然无候选 → 不挂事件
        _totalWaves = _waves.Count;
        GamePerf.Log("[BattleManager] 羁绊副本定死波次：1 波小怪 + 1 波 Boss（章节池），共 " + _totalWaves + " 波");
    }

    /// <summary>
    /// 【2026-12-11 执照改为挑战考官考出来】执照考核波次骨架：1 波 = 考官本体。
    /// · 怪物考官（KindBoss）：isBossWave=true 走该章 Boss 段（章节池取模板，同羁绊本 Boss）；
    /// · 人形考官（KindMerc）：monsterCount=0，波不刷常规怪，考官由首波口 LicenceExamSpawner 生成佣兵实体；
    ///   该波仍占位以走清关链，人形考官死亡后 bm.monsters 清空即通关。判据 IsLicenceExam，别的模式一行不碰。
    /// 【2026-12-20 主人拍板，2027-01-02 起暂无档位使用】原 D 档（秘境花王 Mechanic=3 限时回血）拆 2 波：波1 藤蔓杂兵（提前触发，
    /// 走普通杂兵波/章节杂兵池，玩家先清场）→ 波2 Boss（后移到终点才开 Boss 战，限时回血随 Boss 出生启动），
    /// 避免 Boss+杂兵同场挤压。波1 杂兵不再由 Boss 战内召唤（见 Monster.Boss.StartTimedHeal）。
    /// 其余档（F/E/C/B/A/S）单波口径不变。
    /// 注：小游戏端无精英竞技场表（arena_elite_boss）/ GridArena，怪物考官走章节 Boss 池，不去依赖那套系统。
    /// </summary>
    void BuildLicenceExamWaves(float startX, List<Transform> usable)
    {
        var exam = LicenceDefs.Of(bm != null ? bm.LicenceExamIdx : -1);
        bool human = exam.Kind == LicenceDefs.KindMerc;

        Transform anchor = usable.Count > 0 ? usable[0] : null;
        float triggerX = anchor != null ? anchor.position.x : startX + 3.5f;
        if (endPoint != null) triggerX = endPoint.position.x - 3f;

        // 【2026-12-20】D 档拆波：波1 杂兵提前刷（triggerX 不后移到终点），波2 Boss 后移。
        if (exam.Mechanic == 3)
        {
            // 波1：藤蔓杂兵（普通杂兵波，章节杂兵池；triggerX 提前，玩家先清场）
            Transform minionAnchor = usable.Count > 0 ? usable[0] : null;
            float minionX = minionAnchor != null ? minionAnchor.position.x : startX + 3.5f;
            var minionWave = new WaveData
            {
                triggerX = minionX,
                spawnAnchor = minionAnchor,
                monsterCount = Random.Range(3, 5),   // 3~4 只藤蔓杂兵
                isBossWave = false,
                isRoundEnd = false,
                spawned = false,
                aliveCount = 0,
                eliteBonus = 0,
                bossCountInWave = 0
            };
            minionWave.compositionStyle = RollWaveComposition();
            _waves.Add(minionWave);

            // 波2：Boss 波（triggerX 后移到终点，限时回血机制随 Boss 出生启动）
            Transform bossAnchor = usable.Count > 1 ? usable[1] : anchor;
            float bossX = endPoint != null ? endPoint.position.x - 3f
                : (bossAnchor != null ? bossAnchor.position.x : startX + 3.5f + GameConfig.VIRTUAL_WAVE_SPACING);
            var wave = new WaveData
            {
                triggerX = bossX,
                spawnAnchor = bossAnchor,
                monsterCount = human ? 0 : GameConfig.GetBossStageMonsterTotal(),
                isBossWave = true,
                isRoundEnd = false,
                spawned = false,
                aliveCount = 0,
                eliteBonus = 0,
                bossCountInWave = 0
            };
            _waves.Add(wave);
        }
        else
        {
            var wave = new WaveData
            {
                triggerX = triggerX,
                spawnAnchor = anchor,
                monsterCount = human ? 0 : GameConfig.GetBossStageMonsterTotal(),
                isBossWave = true,
                isRoundEnd = false,
                spawned = false,
                aliveCount = 0,
                eliteBonus = 0,
                bossCountInWave = 0
            };
            _waves.Add(wave);
        }
        PlanStageEvents();
        _totalWaves = _waves.Count;
        GamePerf.Log("[BattleManager] 执照考核定死波次：" + (exam.Mechanic == 3 ? "2 波（波1 杂兵 + 波2 Boss）" : "1 波")
            + (human ? "人形考官（首波口生成）" : "怪物考官（章节 Boss 池）")
            + " · " + exam.Examiner);
    }

    void BuildActivityDungeonWaves(float startX, List<Transform> usable)
    {
        // 【2026-11-09 主人拍板「每波8-10只 固定1 2 3波」】每波只数 8~10 随机（含端点），
        // 波数仍固定 3；精英/Boss 占波内名额，下方向下钳制精英数防超波内总数
        //（高级难度 8~9 精英 + Boss 遇上 8 只的波会爆名额）。
        // 【2026-11-12 主人拍板】波数改按上限：前期 2 波 / 后期 3 波，每波 8~10 只不变（含端点）。
        const int perWaveMin = 8;
        const int perWaveMax = 10;
        int diff = bm != null ? bm.BattleDifficulty : 0;
        int waveCount = GameConfig.StageWaveCap(CurrentChapter);
        int[] baseElite = { 0, 1, 2 };
        int[] elitePerWave = new int[waveCount];
        int[] bossPerWave = new int[waveCount];
        int[] perWave = new int[waveCount];
        for (int i = 0; i < elitePerWave.Length; i++)
        {
            perWave[i] = UnityEngine.Random.Range(perWaveMin, perWaveMax + 1);
            // 【2026-12-27 主人「初中高差距有点大，中的应该在初和高之间的中间值」】
            // 三档只按精英密度平滑递增（+0 / +1 / +2），高级不再塞 8~9 精英 + 2 Boss；
            // 属性倍率走 GameConfig.GetResourceDungeonDifficultyStatScale（1.0 / 1.1 / 1.2）。
            int eliteStep = Mathf.Clamp(diff, 0, 2);
            elitePerWave[i] = baseElite[Mathf.Min(i, baseElite.Length - 1)] + eliteStep;
        }
        // 精英 + Boss 不得超波内总数（【2026-11-09】每波改 8~10 只后必须钳制）
        for (int i = 0; i < elitePerWave.Length; i++)
            elitePerWave[i] = Mathf.Min(elitePerWave[i], perWave[i] - bossPerWave[i]);
        for (int i = 0; i < elitePerWave.Length; i++)
        {
            Transform anchor = (usable.Count > 0) ? usable[Mathf.Min(i, usable.Count - 1)] : null;
            float triggerX = anchor != null
                ? anchor.position.x
                : startX + 3.5f + i * GameConfig.VIRTUAL_WAVE_SPACING;
            var wave = new WaveData
            {
                triggerX = triggerX,
                spawnAnchor = anchor,
                monsterCount = perWave[i],
                isBossWave = false,
                isRoundEnd = false,
                spawned = false,
                aliveCount = 0,
                eliteBonus = elitePerWave[i],
                bossCountInWave = bossPerWave[i]
            };
            if (elitePerWave[i] <= 0 && bossPerWave[i] <= 0) wave.compositionStyle = RollWaveComposition();
            _waves.Add(wave);
        }
        // 【2026-11-30】活动副本非首波加倍：早于金币权重，逐怪发放金额跟新怪数一致
        ApplyNonFirstWaveCountScale();
        // 【2026-11-09 主人拍板】金币本逐怪分摊：铺完波就算总权重（普通1/精英2/Boss5，真源 ActivityDungeonDefs），
        // 逐怪发放消费（BattleManager.GrantGoldDungeonKillGold）；三件套在此重置，续局重铺同样归零重算。
        if (bm != null && bm.IsGoldDungeon)
        {
            bm._goldDungeonWeightTotal = 0;
            for (int i = 0; i < _waves.Count; i++)
            {
                int normalCount = Mathf.Max(0, _waves[i].monsterCount - _waves[i].eliteBonus - _waves[i].bossCountInWave);
                bm._goldDungeonWeightTotal += normalCount * ActivityDungeonDefs.GoldWeightNormal
                                            + _waves[i].eliteBonus * ActivityDungeonDefs.GoldWeightElite
                                            + _waves[i].bossCountInWave * ActivityDungeonDefs.GoldWeightBoss;
            }
            bm._goldDungeonWeightSoFar = 0;
            bm._goldDungeonGoldPaid = 0;
        }
        PlanStageEvents();
        _totalWaves = _waves.Count;
        GamePerf.Log($"[BattleManager] 活动副本（{(bm != null && bm.IsBadgeDungeon ? "徽记" : bm.IsScrollDungeon ? "卷轴" : bm.IsGiftDungeon ? "礼物" : "金币")}）难度{diff} 定死波次：" +
                     $"{elitePerWave.Length}波×[{string.Join(",", perWave)}]只 精英=[{string.Join(",", elitePerWave)}] Boss=[{string.Join(",", bossPerWave)}]");
        for (int i = 0; i < _waves.Count; i++)
        {
            var w = _waves[i];
            string an = w.spawnAnchor != null ? w.spawnAnchor.name : "virtual";
            float ax = w.spawnAnchor != null ? w.spawnAnchor.position.x : w.triggerX;
            GamePerf.Log($"[BattleManager]   第{i + 1}波 anchor={an} worldX={ax:F2} count={w.monsterCount} 精英={w.eliteBonus} Boss={w.bossCountInWave}{CompositionTag(w.compositionStyle)}");
        }
    }

    /// <summary>
    /// 【2026-10-22 主人拍板】正式关固定波数摊总怪数：每波保底 1 只、余数给前几波，总量严格不变。
    /// （GameConfig.DistributeMonstersToWaves 有每波下限 2 的钳制，9 波会把 10-15 只抬到 ≥18。）
    /// 【2026-10-22 主人拍板 v4.1】对正式关**停用**（每波改独立摇 10-15，见 BuildCombatWaves 统一覆盖段）；
    /// 函数保留不删（下线≠删除），调用点仍留（其结果会被 v4.1 覆盖段整体替换）。
    /// </summary>
    static int[] DistributeMonstersKeepTotal(int total, int waveCount)
    {
        waveCount = Mathf.Max(1, waveCount);
        // 真怪量 < 波数时每波保底 1（最少补到波数，极边界，正常 10-15 ≥ 9 不触发）
        int remaining = Mathf.Max(total, waveCount);
        int baseCount = remaining / waveCount;
        int rem = remaining % waveCount;
        var counts = new int[waveCount];
        for (int i = 0; i < waveCount; i++)
            counts[i] = baseCount + (i < rem ? 1 : 0);
        return counts;
    }

    /// <summary>把模式的原型序列铺成 waveCount 长；序列比波数短则循环，长则截断。</summary>
    // ===== V3.0：随机波次（模式可重复，波次永不重复）=====

    int _pressureStreak;
    bool _lastStageDied;

    /// <summary>
    /// 战斗结果回报（压力阀输入）。died = 本关死过；hpRatio = 通关时剩余血量比例。
    /// 由 BattleManager 在通关结算时调用；未接线时压力阀恒为 0，行为与 V3.0 之前一致。
    /// </summary>
    internal void NotifyStageResult(bool died, float hpRatio)
    {
        _lastStageDied = died;
        if (died) { _pressureStreak = 0; return; }
        _pressureStreak = hpRatio > GameConfig.EnemyTuning.PressureHpRatio ? _pressureStreak + 1 : 0;
    }

    /// <summary>换章时清零压力阀。</summary>
    internal void ResetPressure()
    {
        _pressureStreak = 0;
        _lastStageDied = false;
    }

    // ============================================================
    // 关卡事件层 V1.0（A 部分）：波与波之间随机插入 1~2 个有取舍的事件
    // —— 完全「额外」：关闭 StageEventTable.EventsEnabled / 第 1~2 章 / 无候选 时一律不触发，
    //    行为与接入前完全一致（不碰战斗核心公式、不改默认人数/血量缩放）。
    // ============================================================
    int _pendingStones;            // 精英小队累计的强化石，通关时发放
    bool _hazardActive;
    float _hazardMoveBase;

    /// <summary>
    /// 本关波次铺好后调用：按章概率抽 0~2 个事件挂到「非首波、非 Boss 波」上。
    /// 第 1~2 章拦截（硬约束：事件只在 Ch3+「靠运气」档触发）。关掉事件层 / 缺表 时整段跳过。
    /// </summary>
    internal void PlanStageEvents()
    {
        // 每关重置事件层累计状态，保证「关掉即与改动前一致」
        _pendingStones = 0;
        _hazardActive = false;
        if (bm != null) bm.stageEventGoldMul = 1f;

        if (!StageEventTable.EventsEnabled) return;
        if (CurrentChapter < GameConfig.CLIMAX_EVENT_MIN_CHAPTER) return;   // 硬约束：事件只在 Ch3+「靠运气」档触发（StageEventTable.Draw 也按 startChapter 过滤）
        if (_waves == null || _waves.Count == 0) return;

        // 候选波：非 Boss、且不是第一波（事件插在波与波之间）
        var candidate = new List<int>();
        for (int i = 0; i < _waves.Count; i++)
        {
            if (_waves[i] == null || _waves[i].isBossWave || i == 0) continue;
            // 【2026-11-26 修正】强盗调味波整波只出强盗，不挂事件：
            // REINFORCE 会把 monsterCount ×1.3，而 intruderSlotCount 不变 → 强盗槽后面混进普通怪，
            // 破坏「乱入波整波只出强盗」口径（2026-11-22 拍板）。
            if (!string.IsNullOrEmpty(_waves[i].intruderEventId)) continue;
            candidate.Add(i);
        }
        if (candidate.Count == 0) return;

        int want = RollEventCount(CurrentChapter);
        if (want <= 0) return;

        // 洗牌候选，避免事件总挂在固定波
        for (int i = candidate.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int t = candidate[i]; candidate[i] = candidate[j]; candidate[j] = t;
        }

        int applied = 0;
        int stageIdx = currentStage != null ? currentStage.stageIndex : 0;
        foreach (int wi in candidate)
        {
            if (applied >= want) break;
            var ev = StageEventTable.Draw(CurrentChapter, stageIdx);
            if (ev == null) continue;
            ApplyStageEvent(ev, _waves[wi]);
            applied++;
        }
        if (applied > 0)
            GamePerf.Log($"[StageEvent] 本关插入 {applied} 个事件（章{CurrentChapter} 目标{want}）");
    }

    /// <summary>单关事件数：仅 Ch3+「靠运气」档触发（硬约束见 PlanStageEvents），概率随章上升，最多 2 个。</summary>
    int RollEventCount(int chapter)
    {
        if (chapter < GameConfig.CLIMAX_EVENT_MIN_CHAPTER) return 0;
        // 至少一个事件的概率随章上升：ch3≈20% → ch7+≈60%
        float p1 = Mathf.Clamp(0.20f + (chapter - 3) * 0.10f, 0.20f, 0.60f);
        // 第二个事件概率较低：ch3≈5% → ch7+≈35%
        float p2 = Mathf.Clamp(0.05f + (chapter - 3) * 0.075f, 0.05f, 0.35f);
        if (UnityEngine.Random.value > p1) return 0;
        return UnityEngine.Random.value < p2 ? 2 : 1;
    }

    /// <summary>把一个事件挂到目标波上，落实其「预效果」参数。</summary>
    void ApplyStageEvent(StageEventTable.EventDef ev, WaveData wave)
    {
        if (ev == null || wave == null) return;
        wave.stageEventId = ev.id;
        wave.stageEventTelegraph = ev.telegraph;

        switch (ev.effectType)
        {
            case StageEventTable.EffectType.REINFORCE:
                // 风险换收益：下一波怪数 +30%，本关金币 +20%
                wave.monsterCount = Mathf.Max(1, Mathf.CeilToInt(wave.monsterCount * ev.countMul));
                if (bm != null) bm.stageEventGoldMul *= ev.goldMul;
                break;
            case StageEventTable.EffectType.ELITE:
                // 难度换材料：下一波多 1 名精英，通关发强化石
                wave.eliteBonus += Mathf.Max(0, ev.eliteAdd);
                _pendingStones += Mathf.Max(0, ev.stone);
                break;
            case StageEventTable.EffectType.SUPPLY:
                // 纯喘息（稀有）：出兵前全队回血，参数记下、spawn 时结算
                wave.stageEventHealPct = ev.healPct;
                break;
            case StageEventTable.EffectType.HAZARD:
                // 纯压力：英雄移速惩罚，通关给高金币补偿
                wave.stageEventMovePenalty = Mathf.Clamp01(ev.movePenalty);
                if (bm != null) bm.stageEventGoldMul *= ev.goldMul;
                break;
        }
    }

    /// <summary>出兵前结算本波的「补给」回血（全队）。</summary>
    void HealTeamOnEvent(WaveData wave)
    {
        float pct = wave.stageEventHealPct;
        if (pct <= 0f) return;
        HealUnitPct(hero, pct);
        if (MercenaryManager.Instance != null)
        {
            var mercs = MercenaryManager.Instance.GetActiveMercs();
            if (mercs != null)
                for (int i = 0; i < mercs.Count; i++)
                    HealUnitPct(mercs[i], pct);
        }
        // 【2026-11-28 主人拍板「让加血也给宠物加」】宠物不在 GetActiveMercs，补给事件也要带到
        if (bm != null) bm.ForEachAlivePet(p => HealUnitPct(p, pct));
        if (!string.IsNullOrEmpty(wave.stageEventTelegraph))
            GlobalToastUI.Show(wave.stageEventTelegraph);
    }

    void HealUnitPct(UnitBase u, float pct)
    {
        if (u == null || u.attr == null) return;
        float maxHp = u.attr.GetAttr(AttrType.MaxHp);
        if (maxHp <= 0f) return;
        u.currentHp = Mathf.Min(maxHp, u.currentHp + maxHp * pct);
    }

    /// <summary>出兵时给英雄挂移速惩罚（环境灾害）。先清上一段残留。</summary>
    void ApplyHazardPenalty(WaveData wave)
    {
        RestoreHazardPenalty();
        if (wave.stageEventMovePenalty <= 0f) return;
        if (hero != null && hero.attr != null)
        {
            _hazardMoveBase = hero.attr.GetAttr(AttrType.MoveSpeed);
            hero.attr.SetAttr(AttrType.MoveSpeed, _hazardMoveBase * (1f - wave.stageEventMovePenalty));
            _hazardActive = true;
        }
        if (!string.IsNullOrEmpty(wave.stageEventTelegraph))
            GlobalToastUI.Show(wave.stageEventTelegraph);
    }

    /// <summary>恢复英雄移速（下一波出兵前 / 通关时调用）。</summary>
    void RestoreHazardPenalty()
    {
        if (_hazardActive && hero != null && hero.attr != null)
            hero.attr.SetAttr(AttrType.MoveSpeed, _hazardMoveBase);
        _hazardActive = false;
    }

    /// <summary>通关结算：发放精英小队累计的强化石。</summary>
    internal void GrantStageEventRewards()
    {
        if (_pendingStones > 0)
        {
            _pendingStones = 0;
        }
        RestoreHazardPenalty();
    }

    /// <summary>换关 / 通关 / 事件层关闭时清场，保证不泄漏状态到下一关。</summary>
    internal void ClearStageEventState()
    {
        _pendingStones = 0;
        RestoreHazardPenalty();
        // Boss 关变体的涌怪协程：换关 / 通关时一并停掉，避免泄漏到下一关
        StopCoroutine(_bossPressureCo);
        _bossPressureCo = null;
        if (bm != null) bm.stageEventGoldMul = 1f;
    }

    /// <summary>Boss关：若干波小怪 + 最后 1 波 Boss</summary>
    internal void SetupBossWave(int stageIdx)
    {
        StopCoroutine(_bossPressureCo);
        _bossPressureCo = null;

        float startX = GetStageStartX();
        int minions = GameConfig.GetBossStageMinionTotal(stageIdx, CurrentChapter);

        // 支线岛（IsSideIsland）本身就是场单 Boss 战，再加 9 只小怪显得空 → 翻 1.8 倍（16±2 只）
        // 终章追查关/竞技场/金币本同样加量（也是单人 Boss 战，正式关链不走这里）。
        bool isSoloBossStage = bm != null && (bm.IsSideIsland || bm.IsFinale || bm.IsGiftDungeon || bm.IsArena);
        if (isSoloBossStage)
            minions = Mathf.RoundToInt(minions * 1.8f);

        int bossCount = GameConfig.GetBossStageMonsterTotal();

        // Boss 关小怪波：按总数抬高波次上限，最多 7 波小怪 + 1 Boss
        int minionWaves = GameConfig.GetSuggestedWaveCount(minions, 0);
        minionWaves = Mathf.Clamp(minionWaves, 3, 7);
        // 【2026-11-12 主人拍板 / 路线B】Boss 波占 1 波，小怪波 = cap - 1；cap=2/3/4 → minionWaves=2/2/3（+末位 Boss 波）。
        minionWaves = Mathf.Min(minionWaves, Mathf.Max(1, GameConfig.StageWaveCap(CurrentChapter) - 1));
        int[] perWave;
        // 【路线 B】正式关 Boss 关小怪波数 = Max(2, StageWaveCap-1)：cap=2/3/4 → 2/2/3，+ 末位 1 Boss 波。
        // 历史「3 回合按章定表 ch1=6…ch3+=9 波、削减后 7 波」口径作废（定表/削减保留不删，下线≠删除）。
        // Boss 波放末位（原「小怪波 + 末尾 isBossWave」结构不动），且 Boss 波本身不算回合末（isRoundEnd 恒 false，走通关链）。
        // 【2026-10-22 主人拍板 v4.1】小怪波每波怪数独立摇 10-15（不再用 DistributeMonstersKeepTotal 均摊，
        // 函数保留退役）；Boss 波（末位）维持现有 Boss+杂兵编成与怪数口径不变。
        // 引导局/金币本/裂隙（EndlessBossStage 也走这里）口径不动。
        bool[] formalBossRoundEnd = null;
        if (bm != null && bm.IsFormalMainRun)
        {
            var formalRoundWaves = RollFormalRoundWaveCounts(CurrentChapter, CurrentGrand);
            formalBossRoundEnd = FormalRoundEndFlags(formalRoundWaves);
            // 【2026-11-13 主人拍板 v5】正式关 Boss 关小怪波下限 2（前期章节由 1 补到 2，给 Gate「下一波来袭」/ 词缀怪配额 / 击杀抽奖币留位置；后期章节仍 2 波不变）；此为 Boss 关例外，普通/精英关与资源副本波数上限仍由 StageWaveCap 管。
            int bossExtraWaves = ExtraFormalWaveCount();   // 【2026-11-30】Boss 关小怪波同步 +1
            minionWaves = Mathf.Max(2, GameConfig.StageWaveCap(CurrentChapter) - 1) + bossExtraWaves;
            perWave = new int[minionWaves];
            // 【2026-11-14 主人拍板「后面关卡的怪不能比前面少」】Boss 关小怪波也走定表，不再随机摇 10-15：
            // 取普通关总量的 60% 均摊（剩下 40% 的强度由 Boss 本体承担），单波由 FormalWaveMaxOf(chapter) 峰值封顶 ——
            // 否则 ch3+ 的 Boss 关只有 2 个小怪波，按总量均摊会摊出 39 只/波，直接爆同屏口径。
            int minionTotal = Mathf.RoundToInt(
                GameConfig.FormalStageMonsterTotal(CurrentChapter, CurrentGrand, stageIdx) * 0.6f);
            // 【2026-11-30】小怪波多一波：60% 总量等比放大，单波密度不变（仍受 FormalWaveMaxOf 封顶）
            // 【2026-12-20】第一章例外：不加波膨胀、也不在统一出口二次 ×2，按 minionWaves 均分 ——
            // 1-5：total 40 → 小怪 24 → [8,8,8]（原 24→36→[12,24,24]=60 只）。
            if (CurrentChapter > 1 && bossExtraWaves > 0 && minionWaves > bossExtraWaves)
                minionTotal = Mathf.RoundToInt(minionTotal * minionWaves / (float)(minionWaves - bossExtraWaves));
            int perMinion = Mathf.Clamp(minionTotal / Mathf.Max(1, minionWaves), 1,
                GameConfig.FormalWaveMaxOf(CurrentChapter));
            for (int i = 0; i < minionWaves; i++)
                perWave[i] = perMinion;
        }
        else
            perWave = GameConfig.DistributeMonstersToWaves(minions, minionWaves);

        // —— 2026-09-18：Boss 关的小怪波原来固定「右侧进场 + 均分」，每波长得一模一样。
        // 这里让小怪波也进模式池逐波摇原型（Boss 本体那波不动）。
        // 抽不到模式/原型时行为与改动前完全一致（ApplyArchetypeToWave 对空 id 直接返回）。
        var mode = StageModeTable.Draw(CurrentChapter, stageIdx, StageType.Normal);
        List<string> archIds = null;
        if (mode != null && WaveArchetypeTable.HasData && mode.HasPool)
        {
            archIds = new List<string>(minionWaves);
            for (int i = 0; i < minionWaves; i++)
                archIds.Add(StageModeTable.RollArchetype(mode, archIds));
            _stageModeName = mode.name;
            _stageModeTelegraph = mode.telegraph;
        }

        for (int i = 0; i < minionWaves; i++)
        {
            var wave = new WaveData
            {
                triggerX = startX + 3.5f + i * GameConfig.VIRTUAL_WAVE_SPACING,
                spawnAnchor = null,
                monsterCount = perWave[i],
                isBossWave = false,
                // 【2026-10-22 主人拍板 v4.2】每回合末波标记（仅正式关 Boss 关小怪波；非正式关为 null → 全 false）
                isRoundEnd = formalBossRoundEnd != null && i < formalBossRoundEnd.Length && formalBossRoundEnd[i],
                spawned = false,
                aliveCount = 0
            };
            if (archIds != null) ApplyArchetypeToWave(wave, archIds[i]);
            // 【2026-10-20 主人拍板】Boss 关小怪波同样随机摇编成（Boss 本体波不摇，保持 0）
            wave.compositionStyle = RollWaveComposition();
            _waves.Add(wave);
        }

        // —— Boss 关变体 V1.0：最后一波不再是「永远孤零零一个 Boss」。
        // 只加两类外挂参数：GUARD 亲卫（占本波最前 N 个名额）/ TIMED 软性限时涌怪（不判负，只加压）。
        // 缺表 / 关闭 / 抽不到时 variant = null → 与接入前完全一致。
        var variant = BossStageVariantTable.Draw(CurrentChapter);
        int guardCount = 0;
        float pressureDelay = 0f;
        float pressureInterval = 0f;
        int pressureCap = 0;
        string variantId = "";
        string variantTelegraph = "";
        if (variant != null)
        {
            variantId = variant.id;
            variantTelegraph = variant.telegraph;
            if (variant.effectType == BossStageVariantTable.EffectType.GUARD)
                guardCount = Mathf.Max(0, variant.guardCount);
            else if (variant.effectType == BossStageVariantTable.EffectType.TIMED)
            {
                pressureDelay = variant.delaySec;
                pressureInterval = variant.intervalSec;
                pressureCap = Mathf.Max(0, variant.cap);
            }
        }

        float bossX = endPoint != null ? endPoint.position.x - 2f : startX + 3.5f + minionWaves * GameConfig.VIRTUAL_WAVE_SPACING + 2f;
        _waves.Add(new WaveData
        {
            triggerX = bossX - 1f,
            monsterCount = bossCount + guardCount,
            isBossWave = true,
            // 【2026-10-22 主人拍板 v4.2】Boss 波不算回合末（走通关链，清完直接结算，不弹回合抽奖窗）
            isRoundEnd = false,
            spawned = false,
            aliveCount = 0,
            bossVariantId = variantId,
            bossVariantTelegraph = variantTelegraph,
            bossGuardCount = guardCount,
            bossPressureDelay = pressureDelay,
            bossPressureInterval = pressureInterval,
            bossPressureCap = pressureCap
        });
        // 【2026-11-30】Boss 关小怪波非首波加倍（Boss 本体波在统一出口里跳过）
        ApplyNonFirstWaveCountScale();
        // 【2026-11-05 主人拍板】Boss 关小怪波同样吃词条怪配额（Boss 本体波不插，见 InitAffixQuota）
        InitAffixQuota(stageIdx);
        PlanStageEvents();
        _totalWaves = _waves.Count;
        string bossModeTag = string.IsNullOrEmpty(_stageModeName) ? "无模式(旧逻辑)" : $"模式={_stageModeName}";
        string bossVariantTag = string.IsNullOrEmpty(variantId)
            ? "无变体(旧逻辑)"
            : $"变体={variantId}(亲卫{guardCount}/涌怪{pressureCap}@{pressureDelay:F0}s)";
        GamePerf.Log($"[BattleManager] Boss关 stage={stageIdx + 1} {bossModeTag} {bossVariantTag} " +
                     $"小怪={minions}×{minionWaves}波 + Boss={bossCount} X={bossX:F1}");
    }
}
