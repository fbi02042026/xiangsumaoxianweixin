using System.Collections;
using UnityEngine;

/// <summary>
/// 场景 Loading 进度协调：真实进度只增不减；显示进度在等待时缓慢爬向 99%，Finish 后再到 100%。
///
/// 各场景加载内容（权重见 Begin）：
/// · Boot→Town：异步场景 0~55% → 字体/预制体/功能页预热 55~100%
/// · Town→Battle / 回 Town：同上对应目标场景
/// · Battle 进图后：AutoGameInitializer 8 步 + UI 绑定 → 45~100%
/// </summary>
public static class SceneLoadingCoordinator
{
    public enum LoadTarget
    {
        Town,
        Battle
    }

    const float SceneLoadEndTown = 0.55f;
    const float SceneLoadEndBattle = 0.45f;
    const float DisplayCap = 0.99f;
    const float HoldAt100Seconds = 0.4f;
    /// <summary>距 99% 越近爬得越慢，长时间等待也不会一直钉在同一数字</summary>
    const float CreepFactor = 0.32f;

    static LoadTarget _target;
    static float _realProgress;
    static float _displayProgress;
    static bool _active;
    static bool _finishRequested;
    static bool _tickRunning;
    static LoadingProgressRunner _runner;

    public static bool IsActive => _active;
    public static float Progress => _displayProgress;

    public static void Begin(string tip, LoadTarget target)
    {
        // 【2026-11-11 防重入守卫】上一次 Loading 还没结束时再 Begin → 拒绝并打日志，
        // 避免进度突然掉回 0、UI 被重建。诊断线索在上一次 LoadDiag 日志里找触发源。
        if (_active)
        {
            Debug.LogError($"[LoadDiag] Begin 被重入拒绝（上次 Loading 尚未结束）" +
                           $" target={target} display={_displayProgress:F3} real={_realProgress:F3} " +
                           $"finishRequested={_finishRequested} tickRunning={_tickRunning}");
            return;
        }
        _target = target;
        _realProgress = 0f;
        _displayProgress = 0f;
        _active = true;
        _finishRequested = false;
        string storyTip = string.IsNullOrEmpty(tip) ? LoadingTips.Pick(target) : tip;
        // Loading 期间关掉 BGM / 音效，切换完成后再淡入 BGM、恢复音效
        GameBgm.MuteForLoading();
        GameAudio.MuteForLoading();
        GameBgm.SetPending(target == LoadTarget.Town ? GameBgm.Track.Town : GameBgm.Track.Battle);
        BattleLoadingOverlay.Show(storyTip);
        BattleLoadingOverlay.SetProgress(0f);
        // 【2026-10-06 主人拍板】主人反馈「登录进主城 Loading 没走完就有城镇曲」→ 先只加诊断日志、不改行为。
        // [LoadDiag] 与 [BgmDiag] 对齐看：Begin(静音开始) → Finish(进度封顶) → Hide+Unmute(BGM 放行)。
        Debug.Log($"[LoadDiag] Begin target={target} tip={storyTip} " +
                  $"scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} " +
                  $"overlayShowing={BattleLoadingOverlay.IsShowing} bgmMuted={GameBgm.IsLoadingMuted}");
        StartDisplayTick();
    }

    public static void Begin(LoadTarget target) => Begin(null, target);

    /// <summary>绝对进度 0~1，只增不减（驱动显示下限）</summary>
    public static void Report(float progress01)
    {
        if (!_active) return;
        _realProgress = Mathf.Max(_realProgress, Mathf.Clamp01(progress01));
    }

    public static void ReportSceneAsync(AsyncOperation op)
    {
        if (!_active || op == null) return;
        float sceneEnd = _target == LoadTarget.Town ? SceneLoadEndTown : SceneLoadEndBattle;
        float p = Mathf.Clamp01(op.progress / 0.9f) * sceneEnd;
        Report(p);
    }

    public static void ReportSceneLoaded()
    {
        if (!_active) return;
        Report(_target == LoadTarget.Town ? SceneLoadEndTown : SceneLoadEndBattle);
    }

    public static void ReportPostLoadStep(int step, int total)
    {
        if (!_active || total <= 0) return;
        float start = _target == LoadTarget.Town ? SceneLoadEndTown : SceneLoadEndBattle;
        float span = 1f - start;
        float inner = Mathf.Clamp01((float)step / total);
        Report(start + span * inner);
    }

    /// <summary>后置步骤内进度：第 step 步（1 起）进行到 inner01(0~1) 时上报（T2d 流式资源组预下载用）。</summary>
    public static void ReportPostLoadStepProgress(int step, int total, float inner01)
    {
        if (!_active || total <= 0) return;
        float start = _target == LoadTarget.Town ? SceneLoadEndTown : SceneLoadEndBattle;
        float span = 1f - start;
        float inner = Mathf.Clamp01((step - 1 + Mathf.Clamp01(inner01)) / total);
        Report(start + span * inner);
    }

    public static void Finish()
    {
        if (!_active || _finishRequested) return;
        _finishRequested = true;
        _realProgress = 1f;
        // 【2026-10-06 主人拍板】诊断用：进度封顶时刻。这条之后还要 hold 0.4s + 走到 100% 才会放行 BGM。
        Debug.Log($"[LoadDiag] Finish requested display={_displayProgress:F3} real={_realProgress:F3} " +
                  $"overlayShowing={BattleLoadingOverlay.IsShowing} bgmMuted={GameBgm.IsLoadingMuted}");
    }

    static void StartDisplayTick()
    {
        if (_tickRunning) return;
        _tickRunning = true;
        EnsureRunner().StartCoroutine(CoDisplayTick());
    }

    static IEnumerator CoDisplayTick()
    {
        float holdT = 0f;
        bool holdingAt100 = false;

        while (_active)
        {
            float dt = Time.unscaledDeltaTime;

            if (!holdingAt100)
            {
                if (!_finishRequested)
                {
                    _displayProgress = Mathf.Max(_realProgress, _displayProgress);
                    if (_displayProgress < DisplayCap)
                    {
                        float room = DisplayCap - _displayProgress;
                        _displayProgress += room * CreepFactor * dt;
                        _displayProgress = Mathf.Min(DisplayCap, _displayProgress);
                    }
                }
                else
                {
                    _displayProgress = Mathf.MoveTowards(_displayProgress, 1f, dt * 1.8f);
                    if (_displayProgress >= 0.999f)
                    {
                        _displayProgress = 1f;
                        holdingAt100 = true;
                        holdT = 0f;
                    }
                }

                BattleLoadingOverlay.SetProgress(_displayProgress);
            }
            else
            {
                holdT += dt;
                if (holdT >= HoldAt100Seconds)
                {
                    // 【2026-10-06 主人拍板】诊断用：真正放行 BGM 的时刻。
                    // 若这里是 1.000 且 Hide 后 overlayShowing=false，说明 BGM 放行时机是对的，声音另有来源。
                    Debug.Log($"[LoadDiag] Hide+Unmute display={_displayProgress:F3} " +
                              $"overlayShowing(beforeHide)={BattleLoadingOverlay.IsShowing} bgmMuted={GameBgm.IsLoadingMuted}");
                    // 【2026-10-16 主人拍板】回城收尾流程（TownAfterBattleRoutine）用 KeepVisible 按住 Loading：
                    // 等塔克剧情真正弹出后才收，主界面全程被盖住。BGM/音效解禁照常走，不跟 Hide 绑死。
                    if (!BattleLoadingOverlay.KeepVisible)
                        BattleLoadingOverlay.Hide();
                    GameBgm.UnmuteAfterLoading();
                    GameAudio.UnmuteAfterLoading();
                    // 片头还没播时留下黑幕，避免 Loading 关掉后先闪一帧公会大厅。
                    if (_target == LoadTarget.Town && !GuildHallUI.ShouldHideTownForIntro)
                        TownIntroVeil.ForceDestroy();
                    _active = false;
                    _finishRequested = false;
                    _realProgress = 0f;
                    _displayProgress = 0f;
                    _tickRunning = false;
                    Debug.Log("[LoadDiag] End（正常走完 100%）");
                    ReportGameStartOnce();
                    yield break;
                }
            }

            yield return null;
        }

        _tickRunning = false;
    }

    static bool _gameStartReported;

    /// <summary>
    /// 官方启动留存上报：首次 Loading 走完、玩家进入核心玩法（新手引导/大厅）时上报一次 WX.ReportGameStart，
    /// 供 Loader 启动漏斗收口（不调用则插件打印「请使用自定义上报能力 WX.ReportGameStart」且启动完成留存缺失）。
    /// </summary>
    static void ReportGameStartOnce()
    {
#if UNITY_WECHATMINIGAME && !UNITY_EDITOR
        if (_gameStartReported) return;
        _gameStartReported = true;
        try
        {
            WeChatWASM.WX.ReportGameStart();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[SceneLoadingCoordinator] WX.ReportGameStart 上报失败（已吞掉）：" + e.Message);
        }
#endif
    }

    static LoadingProgressRunner EnsureRunner()
    {
        if (_runner != null) return _runner;
        var go = new GameObject("SceneLoadingCoordinator");
        Object.DontDestroyOnLoad(go);
        _runner = go.AddComponent<LoadingProgressRunner>();
        return _runner;
    }

    sealed class LoadingProgressRunner : MonoBehaviour { }
}
