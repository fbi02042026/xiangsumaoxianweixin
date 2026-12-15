using System.Collections;
using UnityEngine;

/// <summary>
/// 场景流程（三场景）：
/// · Boot — 持久化系统、登录界面，登录后进 Town
/// · Town — 公会/酒馆/角色/日志等全部在此，切页不 LoadScene
/// · Battle — 仅战斗；异步加载 + Loading 遮罩（含进场景后初始化，100% 再关）
/// </summary>
public class GameSceneManager : Singleton<GameSceneManager>
{
    public const string BOOT_SCENE = "Boot";
    public const string TOWN_SCENE = "Town";
    public const string BATTLE_SCENE = "Battle";

    const float PostLoadWaitTimeout = 20f;

    bool _loadingBattle;
    bool _loadingTown;

    protected override void Awake()
    {
        base.Awake();
    }

    /// <summary>
    /// 切后台 / 回到前台。微信小游戏侧 wx.onHide→pause=true，wx.onShow→pause=false。
    /// 切后台即结束本会话（计时 + flush）；回前台重新开一个会话。
    /// </summary>
    void OnApplicationPause(bool pause)
    {
        if (pause) Analytics.SessionEnd();
        else Analytics.SessionStart();
    }

    /// <summary>进程退出：结束会话并 flush，避免丢失尾数据。</summary>
    protected override void OnApplicationQuit()
    {
        base.OnApplicationQuit();
        Analytics.SessionEnd();
    }

    public void LoadTownScene() => LoadTownSceneAsync();

    public void GoMainHub() => LoadTownSceneAsync();

    /// <summary>清档后回登录界面（Boot 场景）：玩家从「开始冒险」重新开始游戏。
    /// Boot 重入安全（BootManager 幂等），持久系统挂在 DontDestroyOnLoad 不受影响。</summary>
    public void GoLogin()
    {
        StoryDirector.Instance?.NotifySceneChanged();
        UnityEngine.SceneManagement.SceneManager.LoadScene(BOOT_SCENE);
    }

    /// <summary>Battle → Town，异步避免主线程假死</summary>
    public void ReturnToTown()
    {
        LoadTownSceneAsync();
    }

    void LoadTownSceneAsync()
    {
        // 【2026-10-31】全局 timeScale 兜底：结算面板 / 剧情 / 打击停顿任一路径异常中断时，
        // 会把 timeScale 留在 0，回城后全场定格（只能杀进程）。切场景一律先恢复。
        Time.timeScale = 1f;
        if (_loadingTown) return;
        _loadingBattle = false;
        // 【2026-10-10 主人拍板】回城后角色界面默认回到主角立绘（看板残留上次选的佣兵会顶掉主角）
        CharacterUI.ResetBoardToPlayer();
        if (!isActiveAndEnabled)
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(TOWN_SCENE);
            return;
        }
        StartCoroutine(LoadTownAsync());
    }

    IEnumerator LoadTownAsync()
    {
        _loadingTown = true;
        StoryDirector.Instance?.NotifySceneChanged();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool showOverlay = scene.name != TOWN_SCENE;
        if (showOverlay)
        {
            SceneLoadingCoordinator.Begin(SceneLoadingCoordinator.LoadTarget.Town);
            TownSceneBootstrap.ResetForSceneLoad();
        }

        yield return null;
        var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(TOWN_SCENE);
        if (op == null)
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(TOWN_SCENE);
            _loadingTown = false;
            if (showOverlay && !TownSceneBootstrap.IsLoadComplete)
                SceneLoadingCoordinator.Finish();
            yield break;
        }

        while (!op.isDone)
        {
            if (showOverlay) SceneLoadingCoordinator.ReportSceneAsync(op);
            yield return null;
        }

        if (showOverlay)
        {
            SceneLoadingCoordinator.ReportSceneLoaded();
            yield return WaitForTownBootstrapComplete();
            // 【2026-10-29 黑屏优化·方案B 主人拍板】首次进城镇片头：预热 Prepare 若还没跑完，
            // 用 KeepVisible 按住 Loading 多停一会（进度停在 100%），等就绪再收——
            // 换掉原「Loading 收起后 TownIntroVeil 纯黑干等几秒」的体感。
            // 超时 8s 兜底放行（超时后走原黑屏等待逻辑，最多到 Show 里的 10s 上限）。
            // 回城/老玩家路径片头早播过、Prewarm 没跑 → PrewarmReadyOrIdle 恒 true，整段跳过零开销。
            if (!OpeningIntroOverlay.PrewarmReadyOrIdle)
            {
                BattleLoadingOverlay.KeepVisible = true;
                float introT = 0f;
                while (!OpeningIntroOverlay.PrewarmReadyOrIdle && introT < 8f)
                {
                    introT += Time.unscaledDeltaTime;
                    yield return null;
                }
                BattleLoadingOverlay.KeepVisible = false;
                BattleLoadingOverlay.Hide();
            }
        }

        TutorialDirector.Instance?.NotifyTownReady();
        if (!StoryProgress.TutorialBattleCleared && !StoryProgress.TutorialDone)
            StoryProgress.ResetTutorialRunInventoryIfNeeded();
        _loadingTown = false;
    }

    /// <summary>仅 Town → Battle 切场景；Town 内底栏切页不走这里</summary>
    public void LoadBattleScene()
    {
        // 【2026-10-31】同 LoadTownSceneAsync：进战斗前把 timeScale 拉回 1，
        // 防止上一场结算/剧情没复位就带进新场景。
        Time.timeScale = 1f;
        if (_loadingBattle) return;
        // 【2026-10-20 主人拍板】进战斗必须先见 Loading：单例组件若未激活（异常场景兜底）就
        // 就地拉起，保证所有入口都走同一条异步链路（Loading → 场景+初始化就绪 → Loading 收 → 章节卡 → 开打），
        // 不再有无 Loading 的同步直切。
        if (!isActiveAndEnabled)
        {
            if (!gameObject.activeInHierarchy) gameObject.SetActive(true);
            if (!enabled) enabled = true;
        }
        if (!isActiveAndEnabled)
        {
            // 仍然拉不起来（理论不可达）：至少先把 Loading 盖上再同步切场景，
            // 进场景后 AutoGameInitializer 会自己上报 45~100% 并 Finish 收掉 Loading。
            int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
            SceneLoadingCoordinator.Begin(SceneLoadingCoordinator.LoadTarget.Battle);
            BattleLoadingOverlay.SetChapterBackdrop(chapter);
            UnityEngine.SceneManagement.SceneManager.LoadScene(BATTLE_SCENE);
            return;
        }
        StartCoroutine(LoadBattleAsync());
    }

    IEnumerator LoadBattleAsync()
    {
        GamePerf.Log("[BattleFlow] 进战斗：LoadBattleAsync 开始");   // 【2026-11-06】首帧卡顿定位打点（VerboseLog 开才输出）
        _loadingBattle = true;
        if (!StoryProgress.TutorialDone && !StoryProgress.TutorialBattleCleared)
            StoryProgress.ResetTutorialRunInventoryIfNeeded();
        StoryDirector.Instance?.NotifySceneChanged();
        AutoGameInitializer.ResetForSceneLoad();
        // 2026-10-11：本次进战斗的章号只算一次（唯一出口）—— loading 背景图与进战斗章节卡共用它。
        // 原来章节卡自己算一份，现在两处同值，别再各算各的。
        // 【2026-10-31 主人报「怎么竞技场对战还有这个第一章的字」】竞技场没有章节上下文（currentChapter 默认 1），
        // 章节卡/章节背景都归零：章节卡不演（下面两处跳过）、Loading 背景不套第一章图（传 0 = 保留预制体默认图）。
        bool arenaChallenge = AdventureUI.PendingArenaRowIdx >= 0;
        // 【2026-10-31】支线岛同理：currentChapter = 岛的「背景篇」，只是复用该篇的怪池/背景资产，
        // 跟玩家推到第几章毫无关系。原口径会把「第 N 章」章节卡（标题 + 该章开场旁白）演在进岛之前
        // → 提前剧透主线 + 和岛名黑幕（「迷雾屿 · 雾有面包味」）连播两套字幕。
        // 这里在切场景前先取值（PendingSideIsland 会被 BattleManager.Start 读后即清）。
        bool sideIslandRun = AdventureUI.PendingSideIsland > 0;
        // 裂隙标记同样要切场景前先取值：BattleManager 初始化对 PendingEndlessRift 读后即清
        //（StartNewRunInternal「读完即清」段），而下方章节卡判定在 WaitForBattleInitComplete 之后才跑，
        // 实时再读会拿到已被清掉的 false → 误演主线章节卡（复现：撤离第 3 章后进裂隙弹「第三章」黑底字）。
        // 与上方 arenaChallenge / sideIslandRun / activityRun 的快照口径对齐（2026-10-31 同类修法补齐裂隙）。
        bool endlessRun = AdventureUI.PendingEndlessRift;
        // 【2026-11-08 不留隐患】终章追查关同样没有「进本前的真实章节」：ChapterManager 还没重建，
        // 实时读 currentChapter 拿到的是上一局残留章号 → 会演「第 N 章」主线章节卡 + 加载不存在的 beijing0N。
        // 与 endlessRun 同口径在切场景前快照（PendingFinaleStage 会被 StartNewRunInternal 读后即清）。
        bool finaleRun = AdventureUI.PendingFinaleStage > 0;
        // 【2026-11-08 玩法隔离】主线/非主线的唯一判据，切场景前快照。
        // 必须快照：下方章节卡判定在 WaitForBattleInitComplete 之后，那时 Pending 已被 StartNewRunInternal 读后即清
        //（19:23 裂隙同类坑）。5 个玩法快照仍只用于 Loading 图，不再各自判「演不演章节卡」。
        bool mainlineRun = !AdventureUI.HasNonMainlineIntent;
        // 副本类玩法（四个活动副本 + 羁绊副本）不演主线章节卡；它们没有专属章节 Loading 图，
        // 固定用唯一那张占位章图，不再按题材章请求不存在的 beijing0N。
        // 战斗场景章节仍由 ChapterManager 按题材章决定，此处只管 Loading 图与章节卡。
        bool activityRun = AdventureUI.PendingGoldDungeon || AdventureUI.PendingBadgeDungeon
                        || AdventureUI.PendingScrollDungeon || AdventureUI.PendingGiftDungeon
                        || AdventureUI.PendingBondDungeon;
        // 执照考核（2026-12-11）：没有「进本前真实章节」，场景章 = 该档难度锚章；Loading 图走占位章（同竞技场/支线岛）。
        bool licenceExamRun = AdventureUI.PendingLicenceExam >= 0;
        int battleChapter = (arenaChallenge || sideIslandRun) ? 0
            : (activityRun || finaleRun || endlessRun || licenceExamRun) ? LoadingUI.FallbackChapter
            : ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        SceneLoadingCoordinator.Begin(SceneLoadingCoordinator.LoadTarget.Battle);
        // 2026-10-11 主人拍板：loading 背景图按章取（Resources/UI/loading/beijing0N）。
        BattleLoadingOverlay.SetChapterBackdrop(battleChapter);
        // 【2026-10-20 主人拍板】进战斗顺序改为「Loading 装载完 → 章节文字 → 开打」：
        // 章节卡挪到 Loading 关闭之后演（不再盖在 Loading 上面靠层级遮）。
        // 无限裂隙照旧不演正式关的章节剧情卡 —— 刷图玩法直接进战斗。
        // 竞技场挑战同样不演（2026-10-31 主人拍板，上面 arenaChallenge 归零口径）。
        // 支线岛同样不演（2026-10-31）：章节卡归零口径同上，岛自己的开场由 IslandStoryBeats 负责。
        // 【2026-11-08 玩法隔离】章节卡只属于主线正式关：非主线玩法（含漏登记的新玩法）一律不演。
        ChapterSplashOverlay.BattleSplashPending = mainlineRun;
        yield return null;

        // 战斗场景先在 Loading 底下静默加载（allowSceneActivation=false 时 progress 停在 0.9，到位即放行）。
        var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(BATTLE_SCENE);
        if (op != null)
        {
            op.allowSceneActivation = false;
            // 加载就绪等待；超时强放（放行后激活可能掉帧，但卡死等待更糟）
            float loadGuard = 0f;
            while (op.progress < 0.89f && loadGuard < 30f)
            {
                loadGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
                SceneLoadingCoordinator.ReportSceneAsync(op);
                yield return null;
            }
            op.allowSceneActivation = true;
            while (!op.isDone)
            {
                SceneLoadingCoordinator.ReportSceneAsync(op);
                yield return null;
            }
        }
        else
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(BATTLE_SCENE);
        }

        SceneLoadingCoordinator.ReportSceneLoaded();
        GamePerf.Log("[BattleFlow] 进战斗：场景已加载，等初始化");
        // 进场景后的初始化由 AutoGameInitializer 上报 45~100% 并 Finish
        yield return WaitForBattleInitComplete();
        GamePerf.Log("[BattleFlow] 进战斗：AutoGameInitializer 初始化完成");

        // 等 Loading 真正关掉（100% 停留 0.4s 后 Hide）再演章节文字 —— 顺序：Loading → 章节卡。
        // 万一 Coordinator 异常没收，超时兜底照样往下走：章节卡是不透明黑底，会盖住残留的 Loading。
        {
            float hideGuard = 0f;
            while ((SceneLoadingCoordinator.IsActive || BattleLoadingOverlay.IsShowing) && hideGuard < 5f)
            {
                hideGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
                yield return null;
            }
        }

        // Loading 关了才出章节文字；战斗侧 BattleStartSequenceCoroutine 会等它演完才让队伍进场开刷。
        ChapterSplashOverlay.BattleSplashPending = false;
        bool splashTutorial = StoryProgress.ShouldStartTutorialBattle();
        // isTutorial 同 BattleManager 原口径，但切场景那一刻 Rules 还没赋值，
        // 必须用 StoryProgress 自己判断，不要读 BattleManager.Rules。
        // 【2026-10-31 主人拍板】竞技场挑战不演章节卡（无限裂隙同口径）；支线岛同（理由见上 battleChapter 归零处）。
        // 【2026-11-25 修「黑幕显示第一关、实际进第二关」】关号必须在此刻（战斗初始化完成后）实取：
        // StartNewRunInternal 刚用 FirstUnclearedStageIndex0 把 currentStageIndex 落成本局起始关，
        // 而切场景前 ChapterManager.currentStageIndex 还是上一局残留值（多为 0 → 黑幕误报第一关）。
        // 只走唯一出口 CurrentSubIndex0；章节卡只在 mainlineRun 演，此时 ChapterManager 必已初始化。
        int battleSub0 = ChapterManager.Instance != null ? ChapterManager.Instance.CurrentSubIndex0 : 0;
        var splash = !mainlineRun
            ? null
            : ChapterSplashOverlay.ShowBattleChapter(battleChapter, battleSub0, splashTutorial);

        // 等章节卡演完（点击可跳过）。超时强杀兜底，别把玩家闷死在黑卡里。
        if (splash != null)
        {
            float waitGuard = 0f;
            const float splashTimeout = 12f;
            while (splash != null && !splash.IsFinished && waitGuard < splashTimeout)
            {
                waitGuard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
                yield return null;
            }
            if (splash != null && !splash.IsFinished)
            {
                Debug.LogWarning("[GameSceneManager] 章节过场超时，强制关闭后继续进战斗");
                Object.Destroy(splash.gameObject);
            }
        }

        _loadingBattle = false;
    }

    static IEnumerator WaitForTownBootstrapComplete()
    {
        float t = 0f;
        while (!TownSceneBootstrap.IsLoadComplete && t < PostLoadWaitTimeout)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!TownSceneBootstrap.IsLoadComplete && SceneLoadingCoordinator.IsActive)
            SceneLoadingCoordinator.Finish();
    }

    static IEnumerator WaitForBattleInitComplete()
    {
        float t = 0f;
        while (!AutoGameInitializer.IsBattleLoadComplete && t < PostLoadWaitTimeout)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!AutoGameInitializer.IsBattleLoadComplete && SceneLoadingCoordinator.IsActive)
            SceneLoadingCoordinator.Finish();
    }

    public void EnterAdventure() => LoadBattleScene();

    public void ReloadCurrentScene()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }
}
