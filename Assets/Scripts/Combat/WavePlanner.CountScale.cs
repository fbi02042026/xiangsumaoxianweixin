using UnityEngine;

/// <summary>
/// 【2026-11-30 主人拍板】首波外怪物数量加倍（引导关除外）。
/// 唯一收口 = WavePlanner.ApplyNonFirstWaveCountScale()：在铺波完成、词条配额/金币权重/任务目标累加之前调用。
/// Boss 本体波与敌对乱入波不参与；引导关整关跳过（含其中的剧情埋伏波）。
/// 【2026-12-20】第一章正式关例外：×2 已折进 BuildCombatWaves 的分配权重（Ch1FinalWaveWeight），本方法跳过防二次翻倍。
/// </summary>
public partial class WavePlanner
{
    public const float NON_FIRST_WAVE_COUNT_MUL = 2f;

    /// <summary>
    /// 【2026-12-20】第一章最终波权重（唯一分配口用）：首波 <c>CH1_FIRST_WAVE_WEIGHT</c>(1.5) / 中间波
    /// <see cref="NON_FIRST_WAVE_COUNT_MUL"/>(2) / 末波再加成 <c>FORMAL_WAVE_PEAK_WEIGHT</c>(1.5)。
    /// 第一章的 ×2 与尖峰都在这套权重里一次算完，不再走 <see cref="ApplyNonFirstWaveCountScale"/> 二次翻倍。
    /// 【2026-12-31 前期怪量提爽感】首波 1→1.5、末波 2.2→1.5：占比 13.5/27/59.5 → 23.1/30.8/46.2，
    /// 递进 1 : 1.33 : 2（三波逐波更厚，末波不再贴死 32 封顶）。
    /// </summary>
    internal static float Ch1FinalWaveWeight(int waveIndex, int waveCount)
    {
        float w = waveIndex == 0 ? GameConfig.CH1_FIRST_WAVE_WEIGHT : NON_FIRST_WAVE_COUNT_MUL;
        if (waveIndex == waveCount - 1) w *= GameConfig.FORMAL_WAVE_PEAK_WEIGHT;
        return w;
    }

    /// <summary>对已铺好的波次统一放大非首波怪数；调用点共 4 处，全部在 Plan.cs 的铺波出口。</summary>
    internal void ApplyNonFirstWaveCountScale()
    {
        if (bm == null || bm.IsTutorialRun || _waves == null) return;   // bm 先判：_waves 是 bm._waves 的属性转发
        // 【2026-12-20】第一章正式关：×2 已在 BuildCombatWaves 权重里折进（Ch1FinalWaveWeight），统一出口跳过防二次翻倍。
        // 非正式关（ch1 金币本 / 羁绊本 / 支线岛等 IsFormalMainRun=false）仍照旧 ×2。
        if (CurrentChapter <= 1 && bm.IsFormalMainRun) return;
        for (int i = 1; i < _waves.Count; i++)
        {
            var w = _waves[i];
            if (w == null || w.isBossWave) continue;
            if (!string.IsNullOrEmpty(w.intruderEventId)) continue;   // 整波只出强盗，翻倍会混入普通怪
            w.monsterCount = Mathf.Max(1, Mathf.RoundToInt(w.monsterCount * NON_FIRST_WAVE_COUNT_MUL));
        }
    }
}
