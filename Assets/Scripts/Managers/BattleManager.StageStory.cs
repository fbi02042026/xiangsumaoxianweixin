using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-11-30 由 BattleManager.Settlement.cs 纯位移拆出（手法 B，无逻辑改动）：章末结局 / 章节故事 / 支线岛 / 战前剧情五条叙事协程
public partial class BattleManager
{
    #region 关卡叙事
    bool ShouldPlayChapter1Ending()
    {
        // 【2026-11-08 玩法隔离】只放行主线正式关与引导局（引导局第 1 章结局是设计内，故不能用 !IsFormalMainRun）。
        if (Mode == null || (Mode.Id != BattleModeId.Normal && Mode.Id != BattleModeId.Tutorial)) return false;
        if (IsEndlessRift) return false;   // 无限裂隙不播剧情（2026-10-18 主人拍板）：Boss 记录点层直接发奖励
        // 【2026-11-08 不留隐患】竞技场/活动本（含羁绊本）不接第 1 章结局剧情。
        // 原来靠「副本关都是 Elite、本判定要求 Boss」巧合挡住；不能用 !IsFormalMainRun ——
        // 引导局（Tutorial）是设计内要播第 1 章结局的，只能按副本模式显式挡。
        if (IsArena || IsActivityDungeon) return false;
        // 【2026-11-05 难度隔离·必修】困难/噩梦局不播主线剧情：难度只改变怪物强度与奖励，
        // 不是主线进度。剧情状态（TutorialDone/Chapter1ChoiceDone/endingChoice/PreStorySeen）只允许普通局写。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false;
        // 【2026-11-08 口径统一】与 ShouldPlayChapterStory 的 IsFinale 门对齐：终章两关 act=8+Boss，
        // 原判据靠 Chapter1ChoiceDone / CurrentChapter>1 天然挡住；补显式门不再依赖章号巧合，零行为变化。
        if (IsFinale) return false;
        // 【2026-10-31 修】支线岛 1 的 currentChapter 也是 1 + Boss 关，条件里只看「第 1 章选边做完没」——
        // 一旦哪天派岛早于选边，打岛 1 就会把第 1 章结局整段演出来。支线岛一律不接主线节点。
        if (IsSideIsland) return false;
        if (Rules.SkipChapter1Ending) return false;
        if (!StoryProgress.TutorialDone || StoryProgress.Chapter1ChoiceDone) return false;
        if (CurrentChapter > 1) return false;
        // 【2026-11-26 主人拍板】章节三选一只能在每 10 关剧情出现：关 5 小 Boss 不许提前选掉，
        // 否则第 10 关因 Chapter1ChoiceDone 已为真而不播。节号真源 CurrentSubIndex0。
        var cm = ChapterManager.Instance;
        if (cm == null)
        {
            Debug.LogError("[BattleManager] 第 1 章结局判定取不到 ChapterManager，跳过");
            return false;
        }
        if (ActProgressionDefs.BossKindOfStage(cm.CurrentSubIndex0) != 2) return false;
        return currentStage != null && currentStage.type == StageType.Boss;
    }

    IEnumerator CoChapter1EndingThenRewards()
    {
        bool done = false;
        // 【2026-10-19 防卡死】播剧情前把抽奖面板强制收起（幂等）：协程被中途杀掉时面板会停留展开态，
        // 4 个按钮正好压在剧情文本上把点击全吃掉（timeScale=0 → 全场定格）。三处剧情入口同理。
        BattleEntryDraftPanel.Hide();
        // 【2026-10-19 防卡死】与战前/战后剧情入口同款：剧情启动若有异常，绝不能让本协程死掉——
        // 下面 300 秒保险和 BeginRewardSequence 都在这条协程里，协程一死奖励流程永远不来。
        bool playing = false;
        try
        {
            Chapter1Story.PlayEnding(() => done = true);
            playing = true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 第 1 章结局剧情播放异常，直接放行奖励流程: " + e.Message);
            // 剧情可能已开播（timeScale 已被压 0、对话窗停在半句）：先强制收掉播放态再放行，
            // 否则奖励流程虽然跑了，全场仍定格在 timeScale=0。
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (!playing)
        {
            _rewardSequenceStarted = false;
            BeginRewardSequence();
            yield break;
        }
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 第 1 章结局剧情回调 5 分钟未完成，强制放行奖励流程");
                break;
            }
            yield return null;
        }
        _rewardSequenceStarted = false;
        BeginRewardSequence();
    }

    /// <summary>叙事 V2.0：第 2–8 章 Boss 后的关键对话节点（含第 7 章转折点与第 8 章结局）。</summary>
    bool ShouldPlayChapterStory()
    {
        // 【2026-11-08 玩法隔离·单一出口】主线战后剧情只属于主线正式关（Mode=Normal）。
        // 非主线玩法一律走自己的链（支线岛 IslandStoryBeats / 终章 FinaleBattleMode），下方旧 if 保留为纵深。
        if (!IsFormalMainRun) return false;
        if (IsEndlessRift) return false;   // 无限裂隙不播剧情（2026-10-18 主人拍板）：记录点层只弹「撤离/继续」双选
        // 【2026-11-08 不留隐患】竞技场/活动本（含羁绊本）不接主线战后剧情。
        // 原来只靠「非主线关都是 Elite、本判定要求 Boss」巧合挡住；哪天某副本改 Boss 型就会串 N6/N8，
        // 甚至触发第 7 章不可逆的 endingChoice。按模式身份显式挡（与 ShouldPlayChapter1Ending 同口径）。
        if (IsArena || IsActivityDungeon) return false;
        // 【2026-11-05 难度隔离·必修】难度局不播 ChapterStoryBeats（其中包括第 7 章 N7 三选一）——
        // endingChoice 是不可逆字段，绝不能被困难/噩梦写掉。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false;
        if (IsFinale) return false;        // 终章追查关不播战后章节剧情（2026-10-23）：act=8+Boss 型会误触 N8 重播，关后剧情走 FinaleBattleMode 自己的链
        // 【2026-10-31 修】支线岛的 currentChapter = 岛所属篇（1..8）+ 单 Boss 关，原判据会全部命中：
        // 岛 6 打完会播 N6（沉座/密令）、岛 8 打完会播 N8 结局演出（还会 MarkAchieved 结局）。
        // 支线岛一律走 IslandStoryBeats，不许串到主线节点。
        if (IsSideIsland) return false;
        if (Rules.SkipChapter1Ending) return false;
        if (CurrentChapter < 2) return false;
        if (!StoryProgress.TutorialDone || !StoryProgress.Chapter1ChoiceDone) return false;
        if (currentStage == null || currentStage.type != StageType.Boss) return false;
        // 【2026-11-15】章节节点只在每章最后一座大关的 Boss 节播。
        // 原判据只认 Boss 关型；每座大关末节都是 Boss（ChapterManager.AssignStageTypes），
        // 同章 10 座大关会把 N2~N8 连播 10 次。本判定在 StartStageClearRewardSequence 清怪后执行，
        // OnStageComplete 的 currentGrand++ 要等传送门到达才跑，此处读到的仍是本次大关。
        // 大关号与总数一律走 ChapterManager + ActProgressionDefs 真源，不写死 10；缺真值 LogError 不静默。
        var cm = ChapterManager.Instance;
        if (cm == null)
        {
            Debug.LogError("[BattleManager] 战后章节剧情判定取不到 ChapterManager，跳过本章节点");
            return false;
        }
        int grandTotal = ActProgressionDefs.GrandCountOf(CurrentChapter);
        if (cm.currentGrand < 1 || cm.currentGrand > grandTotal)
        {
            Debug.LogError($"[BattleManager] 战后章节剧情判定大关号越界：chapter={CurrentChapter} grand={cm.currentGrand} total={grandTotal}");
            return false;
        }
        if (cm.currentGrand != grandTotal) return false;
        // 【2026-11-26 主人拍板】GRANDS_PER_ACT=1 时上面的大关门恒真，必须再用节号真源挡住关 5 小 Boss：
        // 三选一只允许每 10 关剧情，尤其第 7 章不可逆选择不能在关 5 被提前消耗。
        if (ActProgressionDefs.BossKindOfStage(cm.CurrentSubIndex0) != 2) return false;
        // 第 7 章的转折点是不可逆的：做过了就不再重播
        if (CurrentChapter == 7 && ChapterStoryBeats.EndingChoiceDone) return false;
        return true;
    }

    IEnumerator CoChapterStoryThenRewards()
    {
        bool done = false;
        // 【2026-10-19 防卡死】播剧情前把抽奖面板强制收起（幂等）：这是第 2 章「剧情被 4 个抽奖按钮
        // 盖住点不动 → 全场定格」的治本补丁之一（层级 1500 是另一条腿）。协程被杀时面板会停留展开态。
        BattleEntryDraftPanel.Hide();
        // 【2026-10-19 防卡死】与战前剧情入口同款：剧情启动若有异常，绝不能让本协程死掉——
        // 下面 300 秒保险和 BeginRewardSequence 都在这条协程里，协程一死奖励流程永远不来，
        // 玩家看到的就是「打死 Boss 出完剧情回到战斗场景，没宝箱没传送门卡死」。
        bool playing = false;
        try
        {
            playing = ChapterStoryBeats.TryPlayPostBoss(CurrentChapter, () => done = true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 战后剧情播放异常，直接放行奖励流程: " + e.Message);
            // 剧情可能已开播（timeScale 已被压 0、对话窗停在半句）：先强制收掉播放态再放行，
            // 否则奖励流程虽然跑了，全场仍定格在 timeScale=0。
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (!playing)
        {
            _rewardSequenceStarted = false;
            BeginRewardSequence();
            yield break;
        }
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 战后剧情回调 5 分钟未完成，强制放行奖励流程");
                break;
            }
            yield return null;
        }
        _rewardSequenceStarted = false;
        BeginRewardSequence();
    }

    /// <summary>
    /// 【2026-10-31】支线岛战后收尾：Boss 倒下 → 你一句 → 奖励链。
    /// 结构与 CoChapterStoryThenRewards 完全一致（同一套防卡死约定），只是剧情源换成 IslandStoryBeats。
    /// 岛是一次性关：不记「看过」，也不判断是否重播（打一次就没了）。
    /// </summary>
    IEnumerator CoIslandStoryThenRewards()
    {
        bool done = false;
        // 与主线同款：播剧情前先收抽奖面板（幂等），否则展开态会盖住对话窗、点击全被吃
        BattleEntryDraftPanel.Hide();
        bool playing = false;
        try
        {
            playing = IslandStoryBeats.TryPlayPostClear(SideIslandId, () => done = true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 支线岛战后剧情播放异常，直接放行奖励流程: " + e.Message);
            // 异常时剧情可能已开播（timeScale 已压 0、对话窗停在半句）：强制收掉播放态再放行
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
            playing = false;
        }
        if (!playing)
        {
            _rewardSequenceStarted = false;
            BeginRewardSequence();
            yield break;
        }
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 支线岛战后剧情回调 5 分钟未完成，强制放行奖励流程");
                break;
            }
            yield return null;
        }
        _rewardSequenceStarted = false;
        BeginRewardSequence();
    }

    /// <summary>
    /// 两段式（2026-09-19 定调）：进关后、首波怪物出现前播战前剧情，与战后 TryPlayPostBoss 对称。
    /// 只在每章第一关（currentStageIndex == 0）播；玩家点「跳过」时 StoryDirector 直接走 onDone 放行。
    /// </summary>
    bool ShouldPlayPreBattleStory()
    {
        // 【2026-11-08 玩法隔离·单一出口】主线战前剧情只属于主线正式关（Mode=Normal）。
        // 副本/裂隙/竞技场/支线岛/终章/未登记新玩法一律不播，也不写 MarkPreStorySeen；
        // 下方逐模式旧 if 保留为防御纵深，行为不变。
        if (!IsFormalMainRun) return false;
        if (IsEndlessRift) return false;   // 无限裂隙不播剧情（2026-10-18 主人拍板）：进层直接开抽奖
        if (IsActivityDungeon) return false;   // 活动副本不播主线战前剧情，也不写 MarkPreStorySeen 污染主线进度
        // 【2026-11-08】竞技场场景章由 StartArena 随机 1~8 且 currentStageIndex=0，
        // 不挡会误命中主线战前剧情（随机到 8 就是「永霜雪境」剧透，还会写 MarkPreStorySeen 污染主线进度）。
        // 与无限裂隙 / 活动副本 / 支线岛同属「非主线章节进本归零」口径。
        if (IsArena) return false;
        // 【2026-11-05 难度隔离·必修】难度局不播战前主线剧情 —— 连带 MarkPreStorySeen 也不会被写
        // （标记只在 ShouldPlayPreBattleStory 通过且实际开播后写，见 CoPreBattleStoryThenFirstWave :417）。
        if (!NormalOnlyContentAllowed(BattleDifficulty)) return false;
        if (IsFinale) return false;        // 终章追查关不播战前章节剧情（2026-10-23）：act=8+首关会误触第 8 章战前剧情重播
        // 【2026-10-31 修】支线岛 currentChapter = 岛所属篇 + stageIndex 0，会误命中主线战前剧情
        // （如刚过第 1 章就派到岛 6，会提前播第 6 章战前「再往下诸神留下的东西就压在底下」→ 剧透）。
        // 支线岛一律走 IslandStoryBeats.TryPlayPreBattle。
        if (IsSideIsland) return false;
        if (Rules.SkipChapter1Ending) return false;
        if (Rules.UseTutorialSplash) return false;   // 新手教学关有自己的引导节奏
        if (Rules.SkipFirstWaveAuto) return false;   // 教程关刷怪归 TutorialDirector
        if (CurrentChapter < 1 || CurrentChapter > 8) return false;
        if (!StoryProgress.TutorialDone || !StoryProgress.Chapter1ChoiceDone) return false;
        // 【2026-10-19 主人拍板】战前剧情看过即不重播：每章播过一次（开播即记）后进关直接开打，
        // 治「每次进都卡剧情、玩不了只能退出重来、体力白扣」。
        if (StoryProgress.PreStorySeen(CurrentChapter)) return false;
        var cm = ChapterManager.Instance;
        if (cm == null || cm.currentStageIndex != 0) return false;
        return true;
    }

    IEnumerator CoPreBattleStoryThenFirstWave()
    {
        bool done = false;
        bool playing = false;
        // 【2026-10-19 防卡死】进关先把本章剧情立绘/背景同步读进缓存（几张图，毫秒级）：
        // 播到一半才首次加载会卡一下；缺图时 StoryPortraits/StoryBackgrounds 自带占位图降级 + 告警，不会黑屏中断。
        // 【2026-10-31】支线岛预热的是岛自己的背景（island01..08）+ 玩家立绘，别去预热主线本章资源。
        if (IsSideIsland) IslandStoryBeats.Warmup(SideIslandId);
        else ChapterStoryBeats.WarmupChapterAssets(CurrentChapter);
        // 【2026-10-19 防卡死】剧情开播前把抽奖面板强制收起（幂等）：Prewarm 失败时面板会停在
        // 预制体展开态（4 个黑金按钮），剧情一播就被盖住、点击全被吃 → 全场定格（第 2 章事故根因）。
        // 【2026-11-11 主人拍板「主线关卡和支线要一开始就出现抽奖按钮」】常显实时抽面板的
        // 开出时点已挪到 BattleStartSequenceCoroutine（Loading 收起后、队伍走进场前，见该文件），
        // 本协程不再二次 BeginLive —— 二次 Begin 会重置抽奖 CD / 引导 /「开始战斗」回调。
        // 剧情窗 order=13000（UiSort.StoryDialogue）高于面板嵌套 Canvas（100），播放时序不变；
        // 裂隙 / 资源副本仍走旧面板（先收，剧情播完再 Begin 展开）；引导局 / 羁绊本无抽奖，照旧收。
        bool liveStartEarly = !IsTutorialRun && !IsBondDungeon && !IsEndlessRift && !IsResourceDungeon;
        if (liveStartEarly)
        {
            // 幂等压制（与 Waves.cs 提前置位同源）：解除唯一由 DoStartFight（点开始战斗）触发。
            _preBattleStoryPlaying = true;
        }
        else BattleEntryDraftPanel.Hide();
        // 剧情播放定义在别处，任何异常都不能把战斗卡在“无首波”状态：捕住异常并直接放行。
        // 【2026-11-11 主人拍板「一进战斗就出现的半透剧情」】会播战前剧情的关，进战斗先闪半透氛围横幅
        // （本章铺垫/吐槽一句，不暂停、免点击、约 3.6s 自动淡出，不挡操作），播完再弹正式战前剧情窗——
        // 让玩家知道这关不一样。支线岛/羁绊副本有自己的开场仪式，不叠横幅；重打关（剧情看过）不播。
        // 【2026-11-15】进关文字横幅已去掉，不再播放。
        try
        {
            if (IsBondDungeon)
            {
                // 【T10】羁绊副本专属开场剧情：不播主线章节剧情、不写 MarkPreStorySeen（玩法隔离口径不变）
                playing = BondDungeonStoryBeats.PlayIntro(BondMercHireId, () => done = true);
            }
            else if (IsSideIsland)
            {
                // 【2026-10-31】支线岛自己的开场：岛名·副标黑幕 + 岛背景 + 独眼字条。
                // 岛是一次性关，不记「看过」，中途退出重进会重播（文案短，可接受）。
                playing = IslandStoryBeats.TryPlayPreBattle(SideIslandId, () => done = true);
            }
            // 【2026-12-15 主人拍板】第 5 关小白入队剧情：先于章节战前剧情判定（该关本来也不会命中
            // ChapterStoryBeats 的「每章首关」分支），播完才刷首波，小白当场进本局队伍。
            else if (XiaobaiStoryBeats.TryPlayPreBattle(() => done = true))
            {
                playing = true;
            }
            else if (ShouldPlayPreBattleStory())
            {
                playing = ChapterStoryBeats.TryPlayPreBattle(CurrentChapter, () => done = true);
                // 开播即标记「看过」（不是播完）：中途退出也算，之后进关不再重播同一段开场
                if (playing) StoryProgress.MarkPreStorySeen(CurrentChapter);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[BattleManager] 战前剧情播放异常，直接放行首波: " + e.Message);
            playing = false;
        }

        if (!playing)
        {
            // 没有剧情：直接进抽奖。抽奖期间保持 _preBattleStoryPlaying=true，
            // 否则 CoFirstWaveHardFallback 会在 2.2s 后硬刷怪，玩家还在选卡就被打。
            //
            // 【2026-10-08 主人拍板】引导局**开局不抽奖** —— 先让玩家用初始武器打完第一波，
            // 清场后由 TutorialDirector 弹第一抽（BattleRoutine 里 1c 那一拍）。
            // 这样「抽到装备换上 → 下一波明显变强」才看得出来；正式关照常进关抽奖。
            _preBattleStoryPlaying = true;
            // 🔴【2026-10-29 主人拍板·实时抽改版】进关抽奖按模式分流：
            // 引导局 = 开局不抽直接开打（拍板不变）；
            // 无限裂隙 = 旧面板照旧（裂隙保持原设定）；
            // 正式关/金币本 = 常显按钮 + 「开始战斗」手动开打（EnterLiveStartPhase 非阻塞，
            // _preBattleStoryPlaying 保持 true 压住硬刷，首波由回调触发）。
            if (IsTutorialRun)
            {
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (IsBondDungeon)
            {
                // 【T8】羁绊副本全程无抽奖：判据 Mode.Id == BondDungeon，不塞回 IsResourceDungeon
                //（与「羁绊本不算活动副本」的口径一致）。不进 CoStageEntryDraft、不进 EnterLiveStartPhase。
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (IsEndlessRift)
            {
                yield return CoStageEntryDraft();
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (IsResourceDungeon)
            {
                // 【2026-11-09 主人拍板「不弹抽奖只有战斗开始前抽」】资源副本（金币/徽记/卷轴/礼物）
                // 走裂隙同款战斗前旧面板，开打后面板收起、战斗中无任何抽奖入口；
                // 不再进 LiveMode 常显实时抽。免费限额（普通共用 5 次 / 定向各 1 次 / 全免费）
                // 见 CoStageEntryDraft 成本段与 SlotMachineSystem 活动限额区。
                yield return CoStageEntryDraft();
                _preBattleStoryPlaying = false;
                ScheduleFirstWaveSpawn();
            }
            else if (!liveStartEarly)
            {
                // 【2026-11-11】剧情开播前已提前 BeginLive 的模式不再重复开（二次 Begin 会重置
                // 抽奖 CD / 引导 / 「开始战斗」回调状态）；只有旧面板模式才在这里开。
                EnterLiveStartPhase();
            }
            yield break;
        }

        _preBattleStoryPlaying = true;
        float storyWatchdog = 0f;
        while (!done)
        {
            storyWatchdog += Time.unscaledDeltaTime;
            if (storyWatchdog >= 300f)
            {
                Debug.LogWarning("[BattleManager] 战前剧情回调 5 分钟未完成，强制放行首波流程");
                break;
            }
            yield return null;
        }
        // 剧情结束（含跳过）后进抽奖，期间继续压住硬刷兜底
        // 🔴【2026-10-29 主人拍板·实时抽改版】分流口径与上方「无剧情」分支一致：
        // 引导局直接开打；裂隙旧面板照旧；正式关/金币本常显按钮 +「开始战斗」（非阻塞，回调触发首波）。
        if (IsTutorialRun)
        {
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (IsBondDungeon)
        {
            // 【T8/T10】开场剧情播完直接刷首波，不弹任何抽奖面板（与上方无剧情分支同口径）
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (IsEndlessRift)
        {
            yield return CoStageEntryDraft();
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (IsResourceDungeon)
        {
            // 【2026-11-09 主人拍板「不弹抽奖只有战斗开始前抽」】资源副本（金币/徽记/卷轴/礼物）
            // 走战斗前旧面板，与上方无剧情分支同口径；不再进 LiveMode 常显实时抽。
            yield return CoStageEntryDraft();
            _preBattleStoryPlaying = false;
            ScheduleFirstWaveSpawn();
            yield break;
        }
        if (!liveStartEarly)
            EnterLiveStartPhase();   // 【2026-11-11】提前开过的不再重复 Begin（同上）
        yield break;
    }
    #endregion
}
