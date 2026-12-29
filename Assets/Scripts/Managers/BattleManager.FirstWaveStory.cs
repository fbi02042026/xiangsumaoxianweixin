using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// BattleManager 首波敌对乱入剧情（2026-12-29 从 BattleManager.Waves.cs 纯位移拆出，内容原样未改）。
/// </summary>
public partial class BattleManager
{
    // ===== 修点①（2026-11-20 二次拍板④）：首波敌对乱入剧情（EV03 triggerNode=wave1）=====
    // 首波由 ScheduleFirstWaveSpawn → TrySpawnFirstWaveOnce 同步刷出，不经 CoAnnounceThenSpawnNextWave；
    // 在首波刷怪点前同步阻塞播剧情，三件套（try/catch + StopPlaying + 300s unscaled 看门狗）照
    // CoAnnounceThenSpawnNextWave 的 T3 分支（:1180-1206）同款。
    /// <summary>本关已播过首波乱入剧情（开播即记，含跳过/异常）；换关在 ResetWaveProgress 清（T8 关卡级口径）。</summary>
    bool _intruderStoryShownThisStage;
    /// <summary>首波乱入剧情协程句柄：进行中 ScheduleFirstWaveSpawn 幂等让路；换关/撤离随 StopBattleSpawnCoroutines 停。</summary>
    Coroutine _intruderStoryCo;

    /// <summary>
    /// 【2026-11-26 停用】首波前强盗剧情钩子。
    /// <para>原因：强盗已从「每章固定第6关」改为「每章关3/关7 替换末波」，剧情统一由
    /// <see cref="CoAnnounceThenSpawnNextWave"/> 的末波前分支播（关7播、关3让给狗营救剧情）。
    /// 原实现只在调味关让路 → 第1章等<b>普通关</b>反而会凭空弹「提着大剑的家伙堵路」旁白
    /// （画面里根本没有强盗，主人截图报障「怎么第一关就有了」）。</para>
    /// <para>方法保留便于回退，恒返回 false；恢复时从 git 历史取原实现，别只把 return 删掉。</para>
    /// </summary>
    bool TryStartIntruderStoryBeforeFirstWave()
    {
        return false;
    }

    /// <summary>播完（或跳过/异常/超时）后才刷首波；刷怪失败沿用 FirstWaveSpawnRetry 原节奏，不改时序。</summary>
    IEnumerator CoPlayIntruderStoryBeforeFirstWave(string intruderEventId)
    {
        _intruderStoryShownThisStage = true;   // 开播即记（与战前剧情 MarkPreStorySeen 同口径）：跳过/异常也不重播
        // 压住 CoFirstWaveHardFallback：其闸门在等 _preBattleStoryPlaying（CoFirstWaveHardFallback 开头 while），
        // 不置 true 的话点「开始战斗」后 2.2s 硬刷会在剧情播到一半时抢跑首波。播完按原值归还。
        bool preBattleStoryWasPlaying = _preBattleStoryPlaying;
        _preBattleStoryPlaying = true;
        try
        {
            bool done = false;
            BattleEntryDraftPanel.Hide();   // 幂等：防抽奖按钮盖住对话窗（CoAnnounce 分支同款）
            bool playing = false;
            try
            {
                // storyKey 传节点名（与 Plan 阶段查表节点一致）；本批剧情只有一种，按章节分派台词
                playing = IntruderStoryBeats.TryPlayIntruder(CurrentChapter, "preBattle:" + CurrentChapter, () => done = true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BattleManager] 首波敌对乱入剧情播放异常，放行首波: " + e.Message);
                // 剧情可能已开播（timeScale 被压 0 / 对话窗停在半句）：强制收掉再放行，绝不卡 timeScale=0
                StoryDirector.Ensure().StopPlaying();
                var dlg = DialogueUI.Instance;
                if (dlg != null) dlg.Hide();
                playing = false;
            }
            if (playing)
            {
                // 批次5 修2：开播即 Mark（防同关重进重播；多周目由 Plan 不打标 + 首波链自查存档兜底）
                SaveSystem.Instance?.Data?.MarkIntruderStorySeen(intruderEventId);
                float watchdog = 0f;
                while (!done && watchdog < 300f)
                {
                    watchdog += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (!done) Debug.LogWarning("[BattleManager] 首波敌对乱入剧情 5 分钟未完成，强制放行首波");
            }
        }
        finally
        {
            _preBattleStoryPlaying = preBattleStoryWasPlaying;
            _intruderStoryCo = null;
            TrySpawnFirstWaveOnce();
            if (!_firstWaveSpawned && _firstWaveSpawnCo == null)
                _firstWaveSpawnCo = StartCoroutine(FirstWaveSpawnRetry());
        }
    }
}
