/// <summary>
/// 【2026-11-30 主人拍板】除引导关外，正式主线关每关**多一波**（连这一波的怪一起出），
/// 出场照常播「下一波来袭」：路线 B 下每回合 1 波，多开一个回合就天然是跨大波边界，
/// 播报由 <see cref="BattleManager.BeginNextWaveCountdown"/> 的 crossRound 判定自动触发，不需要另开播报点。
/// 判据单一真源 = <see cref="ExtraFormalWaveCount"/>；波数 / 怪量 / Boss 关小怪波三处共用，不写第二份判定。
/// 资源副本、羁绊本、无限裂隙不在本口径内（波数一行不动）。
/// </summary>
public partial class WavePlanner
{
    /// <summary>正式主线关每关追加的波数。</summary>
    public const int FORMAL_EXTRA_WAVE = 1;

    /// <summary>
    /// 是否命中「多一波」：正式主线关 + 非引导局 + 非关 3 狗营救剧本关。
    /// 关 3 那关波序是分镜剧本（狗陪打 → 狗被打跑 → 首领来袭 + 精英出场），多一波会把新怪接在精英之后，故整关不加。
    /// 排除按**关位**（PetRescueStoryBeats.IsDogRescueStageSlot），不用 IsPetRescueStageUncleared ——
    /// 后者含「未通关」，会让同一关的波数随通关状态漂移（通关后重进就多一波）。
    /// </summary>
    static bool ExtraFormalWaveActive()
    {
        var mgr = BattleManager.Instance;
        if (mgr == null || !mgr.IsFormalMainRun || mgr.IsTutorialRun) return false;
        if (PetRescueStoryBeats.IsDogRescueStageSlot()) return false;
        return true;
    }

    /// <summary>本次铺波应追加的波数（0 = 不加）。</summary>
    static int ExtraFormalWaveCount()
    {
        return ExtraFormalWaveActive() ? FORMAL_EXTRA_WAVE : 0;
    }
}
