using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// TutorialDirector.Town.cs partial —— 2026-10-17 由 TutorialDirector.cs 纯位移拆出（无逻辑改动）
// 职责：城镇流程 —— Notify 入口、开场对白/片头、回城收尾、城镇按钮/Loading 等待

public partial class TutorialDirector
{
    const string OpeningIntroRelativePath = "Art/Video/opening_intro.mp4";
    /// <summary>StreamingAssets 里的片头文件名（真机播放入口，见 ResolveOpeningIntroPath）。</summary>
    const string OpeningIntroStreamingName = "opening_intro.mp4";

    /// <summary>
    /// 2026-09-28 修复真机不播片头：原逻辑用 Application.dataPath + File.Exists，
    /// Android 上 dataPath 指向 base.apk，File.Exists 必失败 → 片头被静默跳过（编辑器正常，真机没了）。
    /// 真机改走 StreamingAssets（VideoPlayer 可直接播 jar:// URL）；编辑器仍回退工程内 Assets/Art/Video。
    /// 另注意：片头只在 StoryProgress.OpeningIntroPlayed==false 时播一次，老存档本就不会再播。
    /// </summary>
    static string ResolveOpeningIntroPath()
    {
        if (!Application.isEditor)
            return Path.Combine(Application.streamingAssetsPath, OpeningIntroStreamingName);
        return Path.Combine(Application.dataPath, OpeningIntroRelativePath);
    }

    /// <summary>
    /// 黑屏优化：进城镇 Loading 期间后台 Prepare 首次片头，消除片头前的纯黑等待。
    /// 只在片头还没播过时预热，老玩家零开销；BootManager.EnterTown 调用。
    /// </summary>
    public static void PrewarmOpeningIntro()
    {
#if UNITY_WECHATMINIGAME
        // 【2026-11-02 P3-A】微信小游戏跳过片头（OpeningIntroOverlay.Show 会返回 null）。
        return;
#endif
        if (StoryProgress.OpeningIntroPlayed) return;
        OpeningIntroOverlay.Prewarm(ResolveOpeningIntroPath());
    }

    float _townFlowBusySince = -1f;   // 兜底：_townFlowBusy 卡死自解锁计时起点（正常流程用完即清）

    /// <summary>等待条件成立，带真实时间超时护栏（秒）；超时打现场状态并放行，防外部打断导致回调不触发而永久死等。</summary>
    System.Collections.IEnumerator WaitGuarded(System.Func<bool> cond, float timeoutSec, string label)
    {
        float t = 0f;
        while (!cond() && t < timeoutSec)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!cond())
        {
            bool playing = StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying;
            bool dlg = DialogueUI.Instance != null && DialogueUI.Instance.IsVisible;
            Debug.LogWarning($"[TownFlow] {label} 等待超过 {timeoutSec:F0}s 未完成，护栏放行"
                             + $"（StoryDirector.IsPlaying={playing} DialogueUI.Visible={dlg} ShouldHideVeil={GuildHallUI.ShouldHideTownForIntro}）");
            // 超时说明该段剧情回调丢了或协程死了，必须走 StopPlaying 归还 timeScale / BGM 计数并关掉全屏 Dim，
            // 否则带着 timeScale=0 或残留剧情层进入下一段/起名/选职业，后续清理会因 IsPlaying=true 而不生效。
            if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
                StoryDirector.Instance.StopPlaying();
        }
    }

    public void NotifyTownReady()
    {
        // 【2027-01-02 修云测 P0 黑屏】_townFlowBusy 若因剧情被打断回调不触发而永久卡死，会挡住下面的
        // ClearTownBlockers（清黑幕/剧情窗/提示），令第二次回城后顶层剧情层残留盖满全屏。busy 超 240s 判定卡死强制放行。
        if (_townFlowBusy)
        {
            float busySec = _townFlowBusySince >= 0f ? Time.realtimeSinceStartup - _townFlowBusySince : 0f;
            if (busySec < 240f) return;
            Debug.LogWarning($"[TownFlow] _townFlowBusy 持续 {busySec:F0}s 未释放（疑似收尾链卡死），强制解锁并执行回城清理");
            _townFlowBusy = false;
            _townFlowBusySince = -1f;
        }

        // 首次启动的「分步强制软引导」起嗓子：城镇一就绪就从上次落盘的那一步继续
        //（自身负责高亮圈 + 半透明遮罩 + 气泡；已完成 / 已跳过则什么也不做）
        FirstRunGuide.NotifyTownReady();

        // 【2026-10-15 主人拍板】主界面闲置软引导起嗓子：玩家在大厅停留超过阈值 →
        // 弹一条「没点过的底栏入口」软引导，真实点过一次该入口就永久关闭（TownIdleNudge 文档）。
        // 强引导没走完时它整条让位，不会和上面这层打架。
        TownIdleNudge.Ensure();

        if (StoryProgress.TutorialOutroPending && StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
            StoryDirector.Instance.StopPlaying();
        else if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
            return;

        if (!GuildHallUI.ShouldHideTownForIntro)
            ClearTownBlockers();

        Debug.Log($"[Tutorial] TownReady tutorialDone={StoryProgress.TutorialDone} intro={StoryProgress.TutorialIntroDone} battle={StoryProgress.TutorialBattleCleared} outro={StoryProgress.TutorialOutroPending}");

        if (!StoryProgress.TutorialDone && StoryProgress.TutorialOutroPending)
        {
            _townFlowBusy = true;
            _townFlowBusySince = Time.realtimeSinceStartup;
            _flow = StartCoroutine(TownAfterBattleRoutine());
            return;
        }

        // 【2026-12-13 主人拍板·下线】新档已在 Boot 直接进引导战（BootManager.EnterTown → 方案A），
        // 不再从城镇触发 TownFirstEntryRoutine —— 此分支停用；方法体保留不删（确认稳定后再议删除）。
        // if (!StoryProgress.TutorialDone && !StoryProgress.TutorialIntroDone
        //     && !StoryProgress.TutorialBattleCleared)
        // {
        //     _townFlowBusy = true;
        //     _flow = StartCoroutine(TownFirstEntryRoutine());
        //     return;
        // }

        // intro 已写入存档但教学战未打（上次半路退出/重复 Notify）：补「点冒险」并清遮挡
        if (!StoryProgress.TutorialDone && StoryProgress.TutorialIntroDone && !StoryProgress.TutorialBattleCleared)
        {
            _townFlowBusy = true;
            _townFlowBusySince = Time.realtimeSinceStartup;
            _flow = StartCoroutine(TownResumeAdventureHintRoutine());
            return;
        }

        if (StoryProgress.ConsumeChapter1TownReturn())
        {
            Chapter1Story.PlayReturnTown(null);
        }
    }

    /// <summary>撤掉进城镇后可能残留的遮挡（黑幕 / 对话窗 / 引导遮罩）。</summary>
    public static void ClearTownBlockers()
    {
        TownIntroVeil.ForceDestroy();
        GuildHallUI.SetTownChromeVisible(true);
        if (StoryDirector.Instance == null || !StoryDirector.Instance.IsPlaying)
            DialogueUI.Instance?.Hide();
        TutorialHintUI.Ensure().Hide();
    }

    public void NotifyTownTab(MainNavTab tab)
    {
        // 任意非冒险 Tab：先收引导（战后 MarkTutorialDone 后 guard 会挡住下面的 Hide）
        if (tab != MainNavTab.Adventure)
            TutorialHintUI.Ensure().Hide();

        if (StoryProgress.TutorialDone || StoryProgress.TutorialBattleCleared) return;
        if (tab != MainNavTab.Tavern && tab != MainNavTab.Character) return;
        if (_extraHintShown) return;
        _extraHintShown = true;
        var beat = StoryDirector.Solo("赛琳",
            "仗打完了，先去会长那儿把名字登了。",
            StoryPortraits.Receptionist)
            .Bg(StoryBackgrounds.GuildHall);
        StoryDirector.Ensure().PlayOne(beat, null);
    }

    public void NotifyAdventureOpened()
    {
        if (StoryProgress.TutorialDone || StoryProgress.TutorialBattleCleared) return;
        if (!StoryProgress.TutorialIntroDone) return;

        var adv = AdventureUI.Instance;
        if (adv == null) return;

        // 引导：锁定第一章普通难度，提示点开战
        adv.ForceSelectChapterForTutorial(1, 0);

        RectTransform highlight = null;
        if (adv.startBtn != null)
            highlight = adv.startBtn.GetComponent<RectTransform>();
        // 「开始冒险」交给首次强制软引导（FirstRunGuide.FirstBattle）统一呈现；
        // 那一步已经走过/跳过时才退回原来的硬提示，避免两层指引同时出现打架。
        if (!GuideCovers(FirstRunGuide.GuideStep.FirstBattle))
            // 【2026-11-21 主人拍板】进本不再弹职业窗（11-20 下线），"选好职业"是残留，去掉。
            // 2026-12-13 字数统一：压到 11 字，气泡一行放下，不再折出孤字。
            TutorialHintUI.Ensure().ShowHard("点「开始冒险」，走吧～", highlight);
    }

    /// <summary>
    /// 【2026-11-23 主人「任意一步中断再进都要避免」】所有"指路"类硬提示的唯一出口：
    /// 城镇会把上次打开的页面还原，所以先看当前停在哪一页，再决定指底栏还是交给页内引导——
    /// 绝不再出现「人已经站在冒险页上，还让他点底栏「冒险」」这种错方向。
    /// 页内更细的指引由 FirstRunGuide 各步自己接手（它每步都按当前页面判断），这里只负责不重复指。
    /// </summary>
    void HintByCurrentPage(Button advNav)
    {
        // 冒险页已开：只提示页内的「开始冒险」（首次引导 FirstBattle 步覆盖时它会自动让位）
        if (AdventureUI.Instance != null) { NotifyAdventureOpened(); return; }
        // 天赋页已开：FirstRunGuide.Talent 步会自己指下一个节点，不再指回底栏
        if (TalentUI.Instance != null && TalentUI.Instance.IsOpen) return;
        // 日志页已开：FirstRunGuide.LogReward 步会自己指领取按钮
        if (AdventureLogUI.Instance != null && AdventureLogUI.Instance.IsPageVisible) return;

        if (!GuideCovers(FirstRunGuide.GuideStep.Adventure))
            TutorialHintUI.Ensure().ShowHard("点「冒险」，出发吧～",
                advNav != null ? advNav.GetComponent<RectTransform>() : null);
    }

    IEnumerator TownFirstEntryRoutine()
    {
        // 【2026-12-12 顺序改版】首屏直接进引导战：不再播开场序幕、不再弹会长剧情 / 起名 / 职业。
        // 那些内容整体挪到战后（TownAfterBattleRoutine → PlayTownIntroDialogue）。
        // 【2026-12-13 修黑屏】新档 ShouldHideTownForIntro=true 会建 TownIntroVeil 黑幕，
        // 旧流程靠片头+剧情收幕，新流程跳过剧情 → 黑幕没人收，玩家卡在纯黑屏等 AdventureUI。
        // 这里先收幕让玩家看到城镇，再切战斗。
        TownIntroVeil.ForceDestroy();
        GuildHallUI.SetTownChromeVisible(true);
        yield return WaitNotLoading();
        float bind = 0f;
        while (AdventureUI.Instance == null && bind < 8f)
        {
            bind += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }
        var adv = AdventureUI.Instance;
        if (adv == null)
        {
            Debug.LogError("[Tutorial] 新档直接进引导战失败：AdventureUI 未就绪，流程已放行避免卡死");
            _townFlowBusy = false;
            _flow = null;
            yield break;
        }
        adv.ForceSelectChapterForTutorial(1, 0);
        adv.StartFirstTutorialBattle();
        _townFlowBusy = false;
        _flow = null;
    }

    static IEnumerator DismissIntroVeil(float fadeSeconds)
    {
        if (TownIntroVeil.Instance == null) yield break;
        yield return TownIntroVeil.FadeOutRoutine(fadeSeconds);
        TownIntroVeil.ForceDestroy();
    }

    IEnumerator TownResumeAdventureHintRoutine()
    {
        yield return WaitNotLoading();
        ClearTownBlockers();

        Button adv = null;
        float bind = 0f;
        while (bind < 3f)
        {
            adv = ResolveAdventureButton();
            if (adv != null) break;
            bind += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
            yield return null;
        }

        // 【2026-11-23 主人「任意一步中断再进都要避免」】统一出口：先看当前停在哪一页再指路，
        // 冒险页已开就直接指页内「开始冒险」，不再让人重复点底栏「冒险」。
        HintByCurrentPage(adv);
        _townFlowBusy = false;
        _flow = null;
    }

    IEnumerator PlayTownIntroDialogue()
    {
        StoryDirector.Instance?.NotifySceneChanged();
        GameBgm.Play(GameBgm.Track.Intro);

        StoryAssetLoader.Warmup(StoryAssetLoader.Props, StoryProps.QuestPaper);
        StoryPortraits.Warmup(
            StoryPortraits.GuildMasterSitting, StoryPortraits.Receptionist, StoryPortraits.Player);
        StoryAssetLoader.Warmup(StoryAssetLoader.Backgrounds,
            StoryBackgrounds.GuildOffice, StoryBackgrounds.GuildHall);
        DialogueUI.Instance?.PrepareForStoryBeat();

        // 【2026-12-17 主人拍板·倒叙】一天前 = 入会登记，只有会长戏（今天无会长）。
        // 【2026-12-18 主人拍板】会长只交代近况（最近忙 / 裂隙不稳 / 多支小队去了没消息 / 公会缺人）
        //   → 审批会比较长，制造悬念、不承诺「明天就批」——玩家开场那句「昨天刚申请今天就通过了，
        //   这也太顺利了吧」才有落差；送客句由「算你申请了，可以出去了」改「填完了？回去等着就行」
        //   （申请还没通过）。原首句「没等登记就下去了？…活着回来了」是「今天」口吻、一天前不成立，已删；
        //   原「既然回来了，把名字签上」同步删（此时申请还没通过）。
        var beats = new List<StoryBeat>
        {
            // 【2026-12-18 主人拍板】审批说慢 = 留悬念；不提第七支小队，只泛说「很多小队去了没消息」。
            // 【2026-12-18 主人拍板·语气口语化】原「审批流程会比较长」太书面、像念通知，改口语说法。
            StoryDirector.Solo("会长",
                "入会申请？……最近事多，顾不过来。\n裂隙那边不太平，好几支小队下去都没消息，公会又缺人手。\n你这申请，批下来怕是得等上一阵。",
                StoryPortraits.GuildMasterSitting)
                .Bg(StoryBackgrounds.GuildOffice),
            // 【2026-12-18 主人拍板】原「随便签个申请表，就算你报过名了」删——此时申请还没通过。
            StoryDirector.Solo("会长",
                "表在桌上。填完先回去等着，有消息再叫你。",
                StoryPortraits.GuildMasterSitting)
                .Bg(StoryBackgrounds.GuildOffice),
            // 【2026-10-16 主人拍板】旁白去重复、去拗口（原句与会长台词撞内容）
            StoryDirector.Narration("桌上的入册表还空着名字，会长不耐烦地敲着桌子。")
                .Prop(StoryProps.QuestPaper),
        };
        bool done = false;
        // 【2026-12-17 主人拍板·合黑幕】「一天前」不再单独播 BlackLine，改由首拍换背景（会长办公室）
        // 的地点揭示黑幕一并显示两行：时间「一天前」+ 地点「会长办公室」（introCaption 优先于背景 DisplayName，
        // 见 StoryDirector.PlayRoutine）。只过一道黑幕，不再「一天前」→「会长办公室」连出两次。
        // 【2026-12-18 主人拍板】这两行不要一起出：两行都留在黑幕里，先出「一天前」，
        // 停留后再出「会长办公室」（第一行保留、两行同屏），最后一起淡出
        //（见 DialogueUI.Reveal.cs PlayCaptionLines 多行分支）。
        StoryDirector.Ensure().Play(beats, () => done = true, keepSceneArt: true, introCaption: "一天前\n会长办公室");
        // 【2026-12-19 修「会长引导先闪主界面」】回城黑幕（上一处重新盖的）要等剧情自带
        // 地点揭示黑幕压满（LocBlackInDur=0.55s，unscaled）再拆，否则主界面会从黑幕缝隙露出。
        // 与黑幕动画同用钳制时钟累加，卡顿帧两边同幅拉伸，不会提前拆。
        float veilWait = 0f;
        while (veilWait < 0.7f)
        {
            veilWait += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            yield return null;
        }
        TownIntroVeil.ForceDestroy();
        // Loading 此刻才在剧情黑幕（Effects/13000 高于 Loading/Default 10000）底下收掉，
        // 避免 Loading 早收后与地点揭示铺满之间露出 TownIntroVeil 纯黑空窗（云测瞬态黑帧来源）。
        BattleLoadingOverlay.Hide();
        yield return WaitGuarded(() => done, 150f, "会长复盘剧情");

        // 【2026-11-21 主人拍板】中途退出恢复：起过名但没定职业、且引导对话没走完（tutorialIntroDone=false）
        // 时退出再进，名字已写盘会让 justNamed=false → 误命中下方「老档补标记」直接跳过选职业。
        // 这里把这类「半途而废的新号」的名字清掉，让它和全新玩家完全一样：会长剧情→起名→选职业整段重走。
        // 真老档（intro 已走完）不命中；已定职业/已打引导也不命中；全新玩家本来就无名字、不命中。
        {
            var abortData = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            if (abortData != null && StoryProgress.HasPlayerName()
                && !abortData.playerJobChosen && !StoryProgress.TutorialIntroDone
                && !StoryProgress.TutorialDone)
            {
                abortData.playerDisplayName = "";
                abortData.playerNameChosen = false;
                SaveSystem.Instance.Save();
                Debug.Log("[Tutorial] 检测到起名后未定职业即退出，已清空名字重走起名+选职业流程");
            }
        }

        // 【2026-11-20】justNamed 记录「是否本次新起名」，供后面首次定职业区分新玩家/老档。
        bool justNamed = !StoryProgress.HasPlayerName();
        if (justNamed)
        {
            bool named = false;
            PlayerNamingUI.Show(() => named = true);
            yield return WaitGuarded(() => named, 180f, "起名界面");
            if (!named) PlayerNamingUI.HideIfOpen();   // 超时兜底：收掉可能残留的命名窗，防高层级 Dim 挡后续弹窗
        }

        // 【2026-11-20 主人拍板】首次定职业从「起名后直接弹」挪到下方赛琳报备段：
        // 由前台先用剧情问「想报备什么职业去裂隙」，玩家再选，有引导有代入感。
        // justNamed 留给赛琳段区分新号（弹选职）/ 老档（补标记不弹）。
        // 2026-09-28 主人要求：起名后会长补一句送客台词
        // 【2026-12-18 主人拍板】送客句几经改版：原「算你申请了，可以出去了」→「填完了？回去等着就行」
        // → 现定稿「{名字}……这个名字是……你先回去等着吧。」（会长看到名字顿了一下 = 留悬念）。
        //（原「名字入册了。往后的路，自己当心。」2026-12-17 已作废——入册＝已通过，一天前时间线不符）。
        {
            string playerName = StoryProgress.GetPlayerName();
            var sendOff = new List<StoryBeat>
            {
                StoryDirector.Solo("会长",
                    $"{playerName}……这个名字是……你先回去等着吧。",
                    StoryPortraits.GuildMasterSitting)
                    .Bg(StoryBackgrounds.GuildOffice)
                    // 【2026-10-24 主人拍板「起完名不用再显示会长办公室」】背景没换，
                    // 不再走开播黑幕字幕（否则「会长办公室」大字会再弹一次）。
                    .SkipReveal(),
            };
            done = false;
            StoryDirector.Ensure().Play(sendOff, () => done = true, keepSceneArt: true);
            yield return WaitGuarded(() => done, 150f, "会长送客剧情");
        }

        // ===== 今天（回城当下）· 只有站姿赛琳（Receptionist）戏，无会长 =====
        // 【2026-12-17 主人拍板·定稿】「一天前」入会段（会长 → 起名 → 送客）结束 → 黑幕「今天」→
        // 站姿赛琳开场（试炼遇怪 / 佣兵救场，接战内塔克救场戏）→ 报备职业 → 选职业 → 收尾句；
        // 今天段不出现会长。黑幕用现成 BlackLine + SkipReveal，单独一次 Play 播完自动收幕。
        {
            // 【2026-12-19 主人报「今天的黑幕不会自动消失了」】传 2.5s 自动收幕：
            // BlackLine 默认只能点击或等 30s 看门狗，玩家会卡在纯黑屏；转场黑幕播满即放行。
            bool todayDone = false;
            StoryDirector.Ensure().PlayOne(StoryDirector.BlackLine("今天", 2.5f).SkipReveal(), () => todayDone = true);
            yield return WaitGuarded(() => todayDone, 60f, "黑幕「今天」");
        }

        // 赛琳（站姿）开场：听说试炼遇怪 + 佣兵救场 → 这事得好好查查（战内塔克救场戏的钩子）
        // SkipReveal：紧跟黑幕「今天」，直接进对话，不再叠一道地点名黑幕。
        done = false;
        var todayOpen = new List<StoryBeat>
        {
            StoryDirector.Solo("赛琳",
                "听说你试炼的时候遇到很多怪，还有个佣兵救了你？这事得好好查查。",
                StoryPortraits.Receptionist)
                .Bg(StoryBackgrounds.GuildHall)
                .SkipReveal(),
        };
        StoryDirector.Ensure().Play(todayOpen, () => done = true, keepSceneArt: true);
        yield return WaitGuarded(() => done, 150f, "赛琳今天开场");

        // 【2026-11-20 主人拍板】首次定职业挪到前台赛琳段：先由赛琳用剧情问「想报备什么职业去裂隙」，
        // 玩家再在职业界面三选一（免费、不强制剑盾），选完接着播下面的收尾句，有引导有代入感。
        // 老档迁移：名字早就选过、但没 playerJobChosen 标志 → 视为已定职业，默默补标记、不插这段。
        {
            var jobData = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            bool needFirstPick = jobData != null && !jobData.playerJobChosen && justNamed;
            if (jobData != null && !jobData.playerJobChosen && !justNamed)
            {
                jobData.playerJobChosen = true;
                SaveSystem.Instance.Save();
            }

            if (needFirstPick)
            {
                // 赛琳开场引导：公事公办的报备口吻（她的人设=前台，慢燃线 Tier-1 投放口）
                bool askDone = false;
                var askBeats = new List<StoryBeat>
                {
                    // 【2026-12-17 主人拍板】「下去」改「去」；立绘整段换站姿 Receptionist（今天段）。
                    // SkipReveal：前面 todayOpen 已把背景落到大厅，别再叠一道开播黑幕。
                    StoryDirector.Solo("赛琳",
                        $"{StoryProgress.GetPlayerName()}，先别急着走。\n往后下裂隙得报备职业——你想以什么身份去？",
                        StoryPortraits.Receptionist)
                        .Bg(StoryBackgrounds.GuildHall)
                        .SkipReveal(),
                    // 【2026-11-20 主人拍板】职业介绍挪到「选中某职业后」再弹一拍（见下方 ShowFirstPick 的第二回调），
                    // 选前不再连念三个职业（剧情框小、连着念玩家看着累）。选前只留问话 + 建议 + 日后可换三拍。
                    // 建议那拍保留：玩家还没选时给建议才有意义；口吻=前台公事公办带傲娇（人设真源 GlobalToastUI.Persona）。
                    StoryDirector.Solo("赛琳",
                        "剑盾稳当，我建议你报这个。\n当然，选哪个职业由你定，你自己选。",
                        StoryPortraits.Receptionist)
                        .Bg(StoryBackgrounds.GuildHall)
                        .SkipReveal(),
                    // 【2026-11-20 主人拍板】「日后可换职业、要花钻石」改由前台小姐（赛琳）说：
                    // 放在报备问句之后、三选一之前，正好安抚玩家「放心选」。文案只说「花点钻石」，
                    // 不写死 500，避免调价时和 CHANGE_JOB_DIAMOND_COST 两处漂移。SkipReveal 同场景续说。
                    StoryDirector.Solo("赛琳",
                        "职业若不称心，日后也能换——\n到角色界面花点钻石，自己办。",
                        StoryPortraits.Receptionist)
                        .Bg(StoryBackgrounds.GuildHall)
                        .SkipReveal(),
                };
                StoryDirector.Ensure().Play(askBeats, () => askDone = true, keepSceneArt: true);
                yield return WaitGuarded(() => askDone, 150f, "赛琳报备问话");

                // 【2026-11-20 修「前台说完不弹选职业界面」】报备段用 keepSceneArt:true 播完只收对话框/立绘，
                // 剧情窗仍留在 Effects 顶层(13000)且全屏 Dim + 大厅背景还在，会把 Default 层(910) 的职业弹窗整块盖住
                // 并吃掉点击。命名界面早就这么收（PlayerNamingUI.DisableDialogueRaycasts），首次定职这步漏了。
                // 这里 Hide 掉剧情窗；紧接着的 todayWrap 剧情开播时 PrepareCanvas 会 SetActive(true) 自动恢复，不影响后续。
                DialogueUI.Instance?.Hide();
                // 【2027-01-02 云测 R5】射线已证实选职卡与确定键均在最顶层未被遮挡，撤掉对 LevelUpPopup 的 hold，恢复正常弹窗时机。

                // 【2026-11-20 主人拍板】首次定职流程分两段：
                // ① 选前（上面 askBeats）：问话 + 建议 + 日后可换；
                // ② 选后：玩家首次点选某职业时，回调只「记录」该职业；介绍剧情交给主协程阻塞播放完再放行。
                bool jobPicked = false;
                PlayerJobId? introPicked = null;
                System.Action openFirstPick = () => PlayerJobSelectUI.ShowFirstPick(_ =>
                {
                    var d = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
                    if (d != null) d.playerJobChosen = true;
                    jobPicked = true;
                }, picked => introPicked = picked);   // 记录选中职业，不在回调里直接 Play
                openFirstPick();

                // 介绍框必须在主协程里消费 introPicked 触发（Show 战斗引导框，非阻塞、不切场景）：
                // 回调侧只置 introPicked，不直接 Show，「哪个职业弹」的去重集中在 PlayerJobSelectUI._introShownJobs。
                // 【11-21 修正】每个职业各弹一次：回调侧按职业去重，这里逐次消费 introPicked（不再全局只弹一次）。
                // 条件带 introPicked：即便玩家同帧点了确定，也要先消费掉已触发的这次介绍再放行。
                float jobGuard = 0f;
                float jobReopenCd = 2f;
                float jobRayDiagTimer = 10f;   // 【2027-01-02 A3】每 10s 打一次选职卡/确定按钮的射线命中，抓遮挡真凶
                const float firstJobAutoPickSec = 45f;   // 【2027-01-02 云测 R5】45s 未选自动代选（原生路径），告别 180s 空转
                while ((!jobPicked || introPicked.HasValue) && jobGuard < 180f)
                {
                    jobGuard += Time.unscaledDeltaTime;
                    if (introPicked.HasValue)
                    {
                        var picked = introPicked.Value;
                        introPicked = null;   // 消费一次；同职业是否再弹由回调侧 _introShownJobs 判
                        yield return PlayFirstPickIntroAndWait(picked);
                    }
                    else
                    {
                        // 云测探索机器人不点该窗（射线已证无遮挡）：45s 仍未选则自动代选默认卡0并走确定回调。
                        // 代选成功后 jobPicked 立即变 true、本条件自然不再命中；若同时触发介绍则下一轮先播完介绍再退出。
                        if (!jobPicked && jobGuard >= firstJobAutoPickSec
                            && PlayerJobSelectUI.Instance != null && PlayerJobSelectUI.IsOpen)
                        {
                            PlayerJobSelectUI.Instance.TryAutoPickFirstJobForTimeout();
                        }
                        // 【2027-01-02 修云测 180s 选职业空转】若弹窗被外部 Hide 关掉（IsOpen=false 且 jobPicked 仍 false），
                        // 定时重开等玩家选，不让猴子/玩家误关后在城镇乱逛 180s（真人误关也有机会继续选）。
                        if (!jobPicked && (PlayerJobSelectUI.Instance == null || !PlayerJobSelectUI.IsOpen))
                        {
                            jobReopenCd -= Time.unscaledDeltaTime;
                            if (jobReopenCd <= 0f)
                            {
                                jobReopenCd = 2f;
                                openFirstPick();
                            }
                        }
                        jobRayDiagTimer -= Time.unscaledDeltaTime;
                        if (jobRayDiagTimer <= 0f)
                        {
                            jobRayDiagTimer = 10f;
                            if (PlayerJobSelectUI.Instance != null && PlayerJobSelectUI.IsOpen)
                                PlayerJobSelectUI.Instance.DebugLogFirstPickRaycast(jobGuard);
                            else
                                Debug.LogWarning($"[JobSelectRay] 等待 {jobGuard:F0}s：选职窗未打开（Instance={(PlayerJobSelectUI.Instance != null ? "有" : "无")}, IsOpen={PlayerJobSelectUI.IsOpen}, jobPicked={jobPicked}）");
                        }
                        yield return null;
                    }
                }
                if (!jobPicked)
                {
                    Debug.LogWarning($"[TownFlow] 选职业等待超过 180s，护栏放行（jobPicked={jobPicked}）");
                    if (PlayerJobSelectUI.Instance != null) PlayerJobSelectUI.Instance.Hide();
                }
            }
        }

        // 今天收尾句（原「今天」黑幕之后那段收尾对话并入今天段）：查看属性 / 酒馆招募 / 第七支小队钩子
        // 【2026-12-17 主人拍板】立绘改站姿 Receptionist、去掉开头「回来了？」（同段对话不重复）；
        // 原「记住三件事…」与「对了……你是艾丽娅介绍来的吧？…祝你别用上第三条」两拍已删。
        done = false;
        var todayWrap = new List<StoryBeat>
        {
            StoryDirector.Solo("赛琳",
                // 【2026-10-24 主人拍板「开工」】T1 动机第三句：
                // 教学收尾钉下「第七支小队」＝艾丽娅那支（三个月前失踪）；玩家是接任的第八支。
                // 性格口径：赛琳打听小队下不咋明说，「就说赛琳问的」= 她自己有牵挂。
                "人物界面可以查看属性，酒馆能招募佣兵。\n先熟悉下公会大厅，之后再慢慢变强。\n还有——听见有人聊起『第七支小队』，回来跟我说一声。就说……赛琳问的。",
                StoryPortraits.Receptionist)
                .Bg(StoryBackgrounds.GuildHall)
                .SkipReveal()
        };
        StoryDirector.Ensure().Play(todayWrap, () => done = true);
        yield return WaitGuarded(() => done, 150f, "赛琳收尾句");
    }

    /// <summary>
    /// 【2026-11-20 主人拍板】首次定职：玩家选某职业后弹一拍该职业介绍，只弹一次。
    /// 介绍改用战斗引导框（TutorialHintUI 软引导）：抬层压住选职业弹窗、浮在界面上不切剧情场景，
    /// 5 秒自动收；不阻塞主协程——玩家看完可直接点「确定职业」。选前三拍赛琳剧情不动。
    /// 技能名对齐 CareerSkillId：剑盾=破阵冲锋 / 游侠=散射 / 法师=火球；只报定位+技能，数值真源在 GameConfig.CAREER_*。
    /// </summary>
    IEnumerator PlayFirstPickIntroAndWait(PlayerJobId picked)
    {
        string line;
        switch (picked)
        {
            case PlayerJobId.SwordShield:
                line = "你报剑盾？血厚能扛，自带「破阵冲锋」\n——新人报这个，我省心。";
                break;
            case PlayerJobId.Ranger:
                // 【2026-11-23 修】原句「别光顾着射——我可不捞人哦」两处问题：①「捞人」是方言，引导框 5 秒一闪看不懂；
                // ②「别光顾着射」和后半句（别冲太前、没人救）逻辑不搭。改成直说：站远点、别贴脸。
                line = "你报游侠？远程「散射」一次三箭。\n站远点打，别贴脸——我可不会冲进去救你。";
                break;
            case PlayerJobId.Mage:
                line = "你报法师？「火球」范围轰、身板脆\n——新手我可不推荐。";
                break;
            default:
                yield break;   // 其余职业当前不开放，不弹
        }
        // 【2026-11-20 主人拍板】选职业的介绍改用战斗引导框，不再是赛琳剧情对白：
        // 软引导不挡点击，抬层到选职业弹窗(910)之上，浮在界面上、5 秒自动收。
        // 不 yield 等它收——玩家可立即点「确定职业」往下走，引导框自行消失，不阻塞主协程。
        var hint = TutorialHintUI.Ensure();
        hint.SetSortOrderOnce(GameConfig.UiSort.TownConfirm + 10);
        hint.SetBannerNoTargetYRatioOnce(0.37f);   // 【2026-11-21 主人拍板】框中心 82%→87%，上移露出「选择职业」标题
        hint.Show(line, null, 5f);   // 【2026-11-21 主人拍板】8→5 秒：选完职业后引导框更快消失
        yield break;
    }

    IEnumerator PlayOpeningIntroIfNeeded()
    {
        // 【2026-11-22 片头黑屏根因修复】进镇预热 CoWarmupPages（AdventureUI.ShowPage→ApplyAdventureFit）
        // 是与本协程并发的独立协程，重活占满主线程 1.78s，VideoPlayer 时钟在 Play 后停在 frame=0/time=0，
        // 表现就是「黑屏几秒才出画面」。旧逻辑只等 2 帧拦不住预热。改成等预热收起后再起播，
        // 让预热落在 TownIntroVeil 纯黑下，不撞进片头。8s 超时兜底：预热协程缺位时不永久饿死片头。
        float warmupWait = 0f;
        while (!TownHubController.WarmupDone && warmupWait < 8f)
        {
            warmupWait += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return null;

        string fullPath = ResolveOpeningIntroPath();
        var overlay = OpeningIntroOverlay.Show(fullPath);
        if (overlay == null)
        {
            GameBgm.UnmuteAfterCutscene();
            yield break;
        }
        while (overlay != null && !overlay.IsFinished)
            yield return null;
    }

    IEnumerator TownAfterBattleRoutine()
    {
        _townFlowBusy = true;
        _townFlowBusySince = Time.realtimeSinceStartup;
        // 【2026-10-16 主人拍板「回城后直接出 不要出现主界面」】按住回城 Loading 不放：
        // 场景就绪、公会页打开、立绘预热的全过程都被 Loading 盖住，等塔克剧情真正弹出再收。
        BattleLoadingOverlay.KeepVisible = true;
        yield return null;
        yield return WaitNotLoading();

        ClearTownBlockers();
        GuildHallUI.SetTownChromeVisible(true);

        // 收尾对话必须在公会主界面，不要叠在冒险页上
        TownHubController.PendingOpenAdventure = false;
        TownHubController.Instance?.OpenGuild();

        // 收尾对话要用的立绘/背景先读进缓存，否则开场会卡一下才出画面
        // 【2026-12-17】塔克回城剧情删除（预热去掉 TutorialMercHireId）；今天段赛琳用站姿 Receptionist。
        StoryAssetLoader.Warmup(StoryAssetLoader.Backgrounds, StoryBackgrounds.GuildHall);
        yield return null;
        StoryPortraits.Warmup(StoryPortraits.Player, StoryPortraits.Receptionist);
        yield return null;
        // 【2026-12-19 修「有了 loading 还是卡」】会长戏三张图（道具/坐姿立绘/办公室背景）
        // 原在 PlayTownIntroDialogue 开头、loading 收掉后才同步加载 → 主线程卡顿露在黑幕上。
        // 趁 loading 还按住时先读进缓存；PlayTownIntroDialogue 里同款 Warmup 命中缓存即 no-op。
        StoryAssetLoader.Warmup(StoryAssetLoader.Props, StoryProps.QuestPaper);
        StoryPortraits.Warmup(StoryPortraits.GuildMasterSitting);
        StoryAssetLoader.Warmup(StoryAssetLoader.Backgrounds, StoryBackgrounds.GuildOffice);
        yield return null;

        // 【2026-12-12 主人拍板·顺序改版】仗打完了才接开场序幕 + 会长复盘剧情 → 起名 → 赛琳报职业。
        // 原「首次进城播这段」的调用点已挪走（TownFirstEntryRoutine 现在直接开打）。
        // 【2026-12-19 修「会长引导先闪主界面」】回城时 intro 未完，主界面不该先于剧情黑幕露出：
        // 场景加载时 Awake 盖的黑幕被上面 ClearTownBlockers 拆了，loading 收掉前重新盖上
        //（老档 intro 已完成 → ShouldHideTownForIntro=false → 不盖，零影响）。
        if (GuildHallUI.ShouldHideTownForIntro)
            TownIntroVeil.EnsureShown();
        // Loading 的 Hide 挪进 PlayTownIntroDialogue 的 veilWait 结束（剧情揭示黑幕已铺满）之后，消除纯黑空窗。
        BattleLoadingOverlay.KeepVisible = false;
        if (!StoryProgress.OpeningIntroPlayed)
        {
            yield return PlayOpeningIntroIfNeeded();
            StoryProgress.MarkOpeningIntroPlayed();
            // 【2026-12-28 修「引导战斗回主界面还是会闪一下主界面」】微信端跳过片头视频，
            // 原来这里 ClearTownBlockers() 把上面刚盖的回城黑幕拆了；紧接的剧情地点揭示黑幕
            // 是从透明淡入（LocBlackInDur=0.55s），中间就会闪出明亮的主界面。
            // 引导剧情未走完时只揭大厅控件/收提示，黑幕留到 PlayTownIntroDialogue 里等
            // 剧情自带黑幕压满（0.55s）再拆（同 :268 的 veilWait 0.7s），实现先纯黑再出剧情。
            if (GuildHallUI.ShouldHideTownForIntro)
            {
                GuildHallUI.SetTownChromeVisible(true);
                if (StoryDirector.Instance == null || !StoryDirector.Instance.IsPlaying)
                    DialogueUI.Instance?.Hide();
                TutorialHintUI.Ensure().Hide();
            }
            else
                ClearTownBlockers();
        }
        // 【2026-12-17 主人拍板·倒叙】开场战斗是「今天」，打完回城倒回「一天前」讲申请入会（会长 → 起名，只有会长戏）。
        // 【2026-12-17 主人拍板·合黑幕】原「一天前」单独播一道 BlackLine 黑幕、紧接着会长戏首拍换背景
        // 又播一道「会长办公室」地点揭示黑幕 → 连出两次黑幕。现改为不再单独播「一天前」，
        // 由 PlayTownIntroDialogue 首拍 Play 传 introCaption（「一天前」+「会长办公室」）在
        // 同一道地点揭示黑幕里一起显示，只过一道黑幕。黑幕「今天」与今天段（站姿赛琳）仍在
        // PlayTownIntroDialogue 末尾。
        // 【2027-01-02 云测 R5】城镇引导连播剧情临时开启 AUTO（打字完停 1.5s 自动翻页；玩家点屏仍立即翻页），
        // 治「无人点击时每句干等 30s 看门狗、6 段连播吃掉约 120s」。台词/立绘/顺序/音乐全不变，不动 StoryDirector 的 30s 安全网；
        // 用 try/finally 保证协程正常结束或被外部 StopCoroutine 时都把 AutoPlay 还原成进入前的值。
        bool prevTownAutoPlay = StoryDirector.AutoPlay;
        StoryDirector.AutoPlay = true;
        try
        {
            yield return PlayTownIntroDialogue();
        }
        finally
        {
            StoryDirector.AutoPlay = prevTownAutoPlay;
        }
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
            StoryDirector.Instance.StopPlaying();   // 尾段剧情若超时残留：先归 timeScale/BGM/剧情窗，再往下走引导与收尾
        GameBgm.Play(GameBgm.Track.Town);
        StoryProgress.MarkTutorialIntroDone();
        DialogueUI.Instance?.Hide();
        // 【2026-12-17 主人拍板「引导完回到主界面不要先显示主界面再出现引导」】
        // 对话窗收掉露出主界面的同一帧，把首次引导当前步气泡立刻弹回（FirstRunGuide 内部
        // 自行判断此刻是否正让位剧情，不是让位态就什么都不做）→ 主界面与引导同帧出现。
        FirstRunGuide.Instance?.ReshowNow();
        ClearTownBlockers();

        // 【2026-12-17 主人拍板·倒叙收尾】黑幕「今天」+ 站姿赛琳今天段（试炼/佣兵开场、报备职业、收尾句）
        // 已并入 PlayTownIntroDialogue 末尾，这里不再另播；接着走天赋引导 → 每日登录 → 主界面。
        // 原塔克回城剧情（「去酒馆找我」「后会有期」）已删；ClearTutorialMerc、每日登录等功能逻辑保留不动。

        // 【2026-10-17 主人拍板】「局内装备带不出裂隙」提示不再紧跟剧情弹出——
        // 此时首次引导（FirstRunGuide.Talent）正指着底栏角色按钮，提示横幅停在屏幕上方，
        // 两层同时抢屏玩家不知道看哪个。挪到引导收完之后再弹（见下方 MarkTutorialDone 之后）。

        // —— V6 P4：回城引导点一次天赋（金币不够会自己跳过）——
        yield return CoGuideTalentUpgrade();

        // 【2026-11-02 主人拍板】软引导「可以去角色界面看看自己的属性哟～」删除：
        // 酒馆步自 2026-10-16 起自动跳过 → 引导从天赋一步就到 Done，走到这里基本已经收尾，
        // 那句横幅只会压在紧跟着弹的每日登录上（横幅画布层级高于 TownPopup 900）。
        // 「收天赋面板」这一步必须保留：面板开着时 DailyLoginUI.CoShowWhenMainUiIdle 会一直等
        // 「回到主界面」，收尾链就卡在这里；但引导正管着天赋步时不能收（那一步靠玩家点节点），判据不变。
        if (!GuideCovers(FirstRunGuide.GuideStep.Talent))
        {
            var talentUi = TalentUI.Instance;
            if (talentUi != null && talentUi.IsOpen) talentUi.Hide();
        }

        StoryProgress.MarkTutorialDone();
        // 2026-09-29 主人拍板：引导一结束就把塔克清掉，不让他跟到正式关卡。
        // 引导关撤离走的是 SkipMercHireClearOnEvacuate=true（不清雇佣），所以必须在这里主动清。
        ClearTutorialMerc();

        // 【2026-10-07 主人拍板】引导收尾 → 弹每日登录，把「刚才救场的塔克」和
        //「签到才能领到塔克」串成一条线（主人原话：回城剧情完了后出现每日登录弹窗，这样能连起来）。
        // 入口只有一个 TownSceneBootstrap.TryDailyLoginOnce：进 Town 本来也走它，
        // 只是那时 StoryProgress.TutorialDone 还是 false 会跳过，这里 MarkTutorialDone 之后补一次。
        // 【2026-10-16 主人拍板】流程串行：先等首次引导真正收完（玩家点完「关闭引导」收尾气泡、
        // 游标到 Done）再弹登录；玩家关掉登录后才提示「您有新的邮件」（DailyLoginUI.Hide 冲刷）。
        // 收尾气泡自带 60s 超时放行，这里不会死等。
        // 【2026-10-22 修】加 600s 护栏：引导各步超时本就会放行（全流程合法上限约 370s），
        // 唯一可能永远不到 Done 的情形是 Drive 协程中途异常死亡——撞护栏报错放行，
        // 别让每日登录/收尾链跟着永等（当时口径：点哪都没反应类卡死的兜底防线）。
        float guideGuard = 0f;
        while (FirstRunGuide.Instance != null && !FirstRunGuide.Instance.IsFinished)
        {
            guideGuard += 0.25f;
            if (guideGuard > 600f)
            {
                Debug.LogError("[TownFlow] 等首次引导收尾超过 600s（引导协程疑似已死），放行走每日登录。"
                               + $" guideStep={SaveSystem.Instance?.Data?.guideStep}");
                break;
            }
            yield return new WaitForSeconds(0.25f);
        }

        // 【2026-11-02 修】收尾第一件事：把还挂在屏上的软引导横幅收掉（横幅层级高于 TownPopup，
        // 留着就会压在每日登录面板上）。用 HideSoft 而不是 Hide —— 硬引导是引导流程自己的，
        // 收了会把引导局卡死。
        TutorialHintUI.Instance?.HideSoft();

        // 【2026-11-02 修·主人报「最后没有回到主界面引导就结束了」】收尾必须先回公会主页：
        // 玩家可能顺着引导进了角色页/酒馆/日志页，气泡和弹窗都会在那上面收尾。
        // 与 :323 回城同款调用。
        TownHubController.Instance?.OpenGuild();
        // 切页是下一帧才生效（SwitchTab → CoSwitchNextFrame），等它真正落到公会页再往下走；
        // 最多等 1s，玩家此刻乱点别的页也不至于把收尾链卡死。
        float homeGuard = 0f;
        while (homeGuard < 1f)
        {
            var navNow = MainBottomNav.Instance;
            if (navNow == null || navNow.Current == MainNavTab.Guild) break;
            homeGuard += Time.unscaledDeltaTime;
            yield return null;
        }

        // 【2026-11-26 主人拍板】原「教完了，表现……勉强合格」收尾气泡整段撤掉：
        // 结束引导的话已挪进 CoLogReward（里程商店关店后弹），这里再弹＝同一件事说两遍。
        // 下方等待循环留着兜底（正常到此气泡已收，秒过），每日登录时序不变。

        // 等气泡被点掉（120s 宽限）——引导气泡到此全部收完，屏幕上才轮到每日登录。
        // 老玩家 / 没弹气泡时这里直接过。
        float outroGuard = 0f;
        while (FirstRunGuide.Instance != null && FirstRunGuide.Instance.IsOverlayVisible && outroGuard < 120f)
        {
            outroGuard += Time.unscaledDeltaTime;
            yield return null;
        }

        // 【2026-11-02 主人拍板】每日登录挪到「回到公会主页 + 引导气泡全部点掉」之后才弹。
        // 以前是引导一收尾就弹：玩家还停在角色页/天赋页，弹窗和气泡交叉抢屏
        // （主人原话「每日登录出来的时机不对 还在引导中呢」）。
        TownSceneBootstrap.TryDailyLoginOnce();

        // 等登录弹窗真正弹出：弹窗是异步登记、等主界面空闲才开（CoShowWhenMainUiIdle 0.25s 一查），
        // 引导已收完、天赋页已关，正常 1s 内弹出，给 3s 富余；没弹＝今天无可领/已领过，不卡直接过。
        float appearGuard = 0f;
        // 【2026-12-13 主人拍板】每日登录第 4 关才开启：没开启就直接跳过等待（不白等 3 秒）。
        while (DailyLoginSystem.IsUnlocked && !DailyLoginUI.PopupVisible && appearGuard < 3f)
        {
            appearGuard += Time.unscaledDeltaTime;
            yield return null;
        }
        // 等玩家关掉登录弹窗（600s 宽限，挂着不点也不影响别的）
        float closeGuard = 0f;
        while (DailyLoginUI.PopupVisible && closeGuard < 600f)
        {
            closeGuard += Time.unscaledDeltaTime;
            yield return null;
        }

        // 【2026-11-26 主人拍板】原「引导完成！祝你好运，接下来的冒险就交给你啦～」这句整段撤掉：
        // 结束引导的话已在 CoLogReward（里程商店关店后）弹过，每日登录关掉后再补一句
        // 「引导完成」等于同一件事说两遍（主人原话「本来说是引导完成了 但是每日登录关闭后 又说了一句引导结束了」）。
        // 原先为这句服务的「收掉别的箭头气泡 + 回滚已读标记」逻辑一并撤掉——留着会白收一次气泡。
        _townFlowBusy = false;
        _flow = null;
    }

    // 【2026-10-06 已删除】EnsureTutorialMercPermanent：它是第 4 拍「救援入队」的配套
    //   （把引导佣兵写进本局 hiredMercs + 图鉴 MarkMercSeen）。入队戏整段删掉后已无任何调用点，
    //   引导佣兵现在由正式招募链路 RunDraftDirector.RecruitMerc 入队 → 整方法删除，不留死代码。
    //   【2026-10-08 补记】当时的引导佣兵是 H011 路加（牧师）；2026-10-07 起那位已换成 H003 塔克。

    /// <summary>
    /// 2026-09-29 主人拍板：引导佣兵（现为塔克）是**引导期佣兵**，引导结束就清空，不跟到正式关卡。
    /// 同时清 hiredMercs（本局雇佣）与 permanentMercs（旧存档可能残留的那一条）。
    /// 之后想在正式关卡里带佣兵，只能靠进关抽奖。
    /// </summary>
    static void ClearTutorialMerc()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        string id = StoryProgress.TutorialMercId;
        if (string.IsNullOrEmpty(id)) return;

        RemoveMercFrom(data.hiredMercs, id);
        RemoveMercFrom(data.permanentMercs, id);
        SaveSystem.Instance.Save();
        Debug.Log($"[Tutorial] 引导期佣兵已清空 id={id}");
    }

    static void RemoveMercFrom(System.Collections.Generic.List<MercenaryData> list, string mercId)
    {
        if (list == null) return;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (list[i] != null && list[i].mercId == mercId)
                list.RemoveAt(i);
        }
    }

    static Button ResolveAdventureButton()
    {
        if (MainBottomNav.Instance != null && MainBottomNav.Instance.adventureButton != null)
            return MainBottomNav.Instance.adventureButton;
        var hall = GuildHallUI.Instance;
        if (hall != null && hall.navAdventureButton != null)
            return hall.navAdventureButton;
        if (hall != null && hall.bottomNav != null && hall.bottomNav.adventureButton != null)
            return hall.bottomNav.adventureButton;
        return null;
    }

    IEnumerator WaitNotLoading()
    {
        float t = 0f;
        while (SceneLoadingCoordinator.IsActive && t < 8f)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
    }
}
