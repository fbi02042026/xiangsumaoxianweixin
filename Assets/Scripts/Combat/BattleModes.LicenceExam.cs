using UnityEngine;

/// <summary>
/// 冒险执照考核战斗模式（2026-12-11 主人拍板「执照改为挑战考官考出来」）。
/// 身份定义：掉落/抽奖/结算全继承默认（不掉装备、不送免费抽），差异只在建关与结算：
/// · BuildChapter → ChapterManager.StartLicenceExam（单场 Elite 关，场景章 = 该档难度锚 Chapter）；
/// · SettleStageClear → BattleManager.SettleLicenceExam（升档 + 按定稿表发奖 + 回城）。
/// 考官生成（人形走首波口 / 怪物走波表模板）见 LicenceExamSpawner 与 WavePlanner.BuildLicenceExamWaves。
/// </summary>
public sealed class LicenceExamBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.LicenceExam;
    public override string DisplayName => "执照考核";

    /// <summary>考核战不掉装备（产出只有定稿表的钻/金币/卷/武器/佣兵）。</summary>
    public override bool DropsEquipment => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 执照考核 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        // 入参 chapter = 考核档下标（0..6），不是章号：场景/怪池章 = LicenceDefs 该档的 Chapter（难度锚）。
        cm.StartLicenceExam(chapter);
    }

    /// <summary>考核结算：升档 + 发奖 + 回城（核心只调这一条，细节在 BattleManager.SettleLicenceExam）。</summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 执照考核 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        bm.SettleLicenceExam();
    }
}
