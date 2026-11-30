using UnityEngine;

/// <summary>
/// 【2026-11-30 主人拍板】首波外怪物数量加倍（引导关除外）。
/// 唯一收口 = WavePlanner.ApplyNonFirstWaveCountScale()：在铺波完成、词条配额/金币权重/任务目标累加之前调用。
/// Boss 本体波与敌对乱入波不参与；引导关整关跳过（含其中的剧情埋伏波）。
/// </summary>
public partial class WavePlanner
{
    public const float NON_FIRST_WAVE_COUNT_MUL = 2f;

    /// <summary>对已铺好的波次统一放大非首波怪数；调用点共 4 处，全部在 Plan.cs 的铺波出口。</summary>
    internal void ApplyNonFirstWaveCountScale()
    {
        if (bm == null || bm.IsTutorialRun || _waves == null) return;   // bm 先判：_waves 是 bm._waves 的属性转发
        for (int i = 1; i < _waves.Count; i++)
        {
            var w = _waves[i];
            if (w == null || w.isBossWave) continue;
            if (!string.IsNullOrEmpty(w.intruderEventId)) continue;   // 整波只出强盗，翻倍会混入普通怪
            w.monsterCount = Mathf.Max(1, Mathf.RoundToInt(w.monsterCount * NON_FIRST_WAVE_COUNT_MUL));
        }
    }
}
