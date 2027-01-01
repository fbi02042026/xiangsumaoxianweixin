using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BattleManager partial —— Boss 关进场 boss 线（2026-11-11 主人拍板「章节线要加上 boss 线」）。
/// 主线正式关大 Boss 关（每 10 关）进场时播：章级旁白 + 守门 boss 引述 + 玩家一句居中单人立绘收口
/// （文本见 BossStoryBeats.AppendIntro），播完直接进开战。
/// 🔴【2027-01-02 主人「去掉那个三选一 buff，直接对完话开战就行」+「人物可以还是站到中间」】
/// 战前三选一「战意」整块撤掉：不抽 buff、不弹选项、不进 tempBuffs、buff 条不再有本关战意牌；
/// Boss 线保留为纯剧情，玩家立绘居中（StoryDirector.Solo）。
/// 复用 StoryDirector 播放链（与旧三选一同一条 UI），30 秒单行看门狗兜底，绝不把 Boss 关卡死在进场。
/// </summary>
public partial class BattleManager
{
    /// <summary>是否播 Boss 关战前 boss 线（门槛收口在这一处）。</summary>
    bool ShouldPlayBossStoryIntro()
    {
        if (!IsFormalMainRun) return false;                            // 副本/竞技场/裂隙/支线岛一律不播
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false; // 难度局不播
        if (Rules.Active || Rules.DirectorOwnsWaves) return false;     // 引导局有自己的节奏
        // 只留「每 10 关」大 Boss 关；关 5 小 Boss（BossKind=1）不播。关号真源 BossKindOfStage，不写死数字。
        var cm = ChapterManager.Instance;
        if (cm == null)
        {
            Debug.LogError("[BossStory] 取不到 ChapterManager，boss 线按不播处理");
            return false;
        }
        if (ActProgressionDefs.BossKindOfStage(cm.CurrentSubIndex0) != 2) return false;
        return currentStage != null && currentStage.type == StageType.Boss;
    }

    /// <summary>播 Boss 关进场 boss 线（纯对话，无选项）。任何异常都放行开打，绝不把 Boss 关卡在进场。</summary>
    IEnumerator CoBossStoryIntro()
    {
        if (!ShouldPlayBossStoryIntro()) yield break;

        // 实时抽改版后首波硬刷兜底等 _preBattleStoryPlaying 落 false 才刷：
        // 剧情期间置位压住；【2026-11-11】不在这里复位 —— 压制统一由 DoStartFight（自动开打）解除。
        // 常显抽奖面板不收：它在 Canvas(100)，剧情窗在 13000，压不到对话；收掉反而让 Boss 关整场没有抽奖按钮。
        _preBattleStoryPlaying = true;

        // boss 线整段没挂背景图，剧情窗会直接浮在战斗画面上 → 铺一层常驻黑色半透底，
        // 排序 12999（Default 层最高）在剧情窗 Effects 层 13000 之下、不挡点击；播完 / 异常 / 超时统一撤掉。
        // 这层是战前对话唯一的背景底（50%），对话窗自带的 Dim 由 hideFullDim 关掉。
        GameObject dimGo = BattleAmbienceBanner.ShowPersistent();

        bool done = false;
        try
        {
            var beats = new List<StoryBeat>();
            BossStoryBeats.AppendIntro(beats, CurrentChapter);
            // 首拍 SkipReveal：进本已由章节卡（ChapterSplashOverlay）出过黑幕，
            // 且本段走 hideFullDim + 50% 常驻底，首拍不再叠 PlayIntroVeil 空黑幕。
            if (beats.Count > 0) beats[0].skipLocationReveal = true;
            StoryDirector.Ensure().Play(beats, () =>
            {
                BattleAmbienceBanner.HidePersistent(dimGo);
                dimGo = null;
                done = true;
            }, hideFullDim: true);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[BattleManager] Boss 线对话异常，跳过直接开打: " + e.Message);
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            BattleAmbienceBanner.HidePersistent(dimGo);
            dimGo = null;
            done = true;
        }

        // 看门狗兜底（StoryDirector 自带 30s 单行 / 60s 选项看门狗，这里是双保险）。
        // 3 拍对话最坏 = 3×30s = 90s，外层必须比它宽，否则点击被吞时会先强制放行、对话窗还挂在屏上。
        float guard = 0f;
        while (!done && guard < 150f)
        {
            guard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }
        if (!done)
        {
            Debug.LogWarning("[BattleManager] Boss 线对话 150 秒无结果，强制放行");
            StoryDirector.Ensure().StopPlaying();
            var dlg2 = DialogueUI.Instance;
            if (dlg2 != null) dlg2.Hide();
            BattleAmbienceBanner.HidePersistent(dimGo);
            dimGo = null;
        }
        // 【2026-11-11】不在此复位 _preBattleStoryPlaying：与上方置位配对，统一由 DoStartFight 解除，
        // 避免进关抽奖面板已提前开出时，硬性保险在 2.2s 后抢刷首波（Editor.log 42151 实证）。
    }

    /// <summary>
    /// 【2026-11-12 主人拍板「必须是单关的」】换关开场复位 run 修饰：
    /// run 三件套按 StartNewRun 同款基线重套（1f + ApplyChapter1RunModifiersFromSave），
    /// 不抹玩家第一章存档选边。由 LoadStage（BattleManager.Waves.cs）调用，所有换关路径都走它，是唯一收口。
    /// 上一关结算在 LoadStage 之前已完成，撤销不会回追上一关的金币。
    /// </summary>
    void ResetStageRunModifiers()
    {
        runGoldGainMul = 1f;
        runMonsterAtkSpeedMul = 1f;
        runAllyDamageTakenMul = 1f;
        ApplyChapter1RunModifiersFromSave();
    }
}
