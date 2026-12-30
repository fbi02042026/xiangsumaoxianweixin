using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 背景音乐：双声道交叉淡入淡出。
/// Resources 路径（不带扩展名）：
/// · Audio/BGM/bgm_login    —— 登录界面
/// · Audio/BGM/bgm_town     —— 主场景（公会大厅等）
/// · Audio/BGM/bgm_tavern   —— 酒吧/酒馆
/// · Audio/BGM/bgm_battle   —— 普通战斗
/// · Audio/BGM/bgm_boss     —— 首领战/精英战/竞技场对战（2026-10-31 主人换成「boss战.wav」，精英/竞技场并入此曲）
/// · Audio/BGM/bgm_special  —— 恢复/锻造/附魔关
/// · Audio/BGM/bgm_intro    —— 开头引导剧情（城镇开场，与战斗内剧情曲分开）
/// · Audio/BGM/bgm_story    —— 战斗内剧情对话（2026-10-11 主人换成「战后余息.mp3」）
/// · Audio/BGM/bgm_stage_select —— 关卡选择 / 关卡图 / 老虎机（2026-10-11 主人给的新曲「战后小歇.mp3」）
/// · Audio/BGM/bgm_slime_farm —— 史莱姆农场弹窗（2026-12-21 主人给的「Farm Exploration.mp3」，开窗时顶掉大厅曲）
/// Loading / 片头等演出期间强制静音；结束后再按当前场景/关卡切回来。
/// </summary>
public static class GameBgm
{
    public enum Track
    {
        None = 0,
        Login,
        Town,
        Tavern,
        Battle,
        Boss,
        Special,
        Story,
        Intro,
        /// <summary>【2026-10-11 主人拍板】关卡选择（关卡图 / 老虎机）专用曲：战后小歇.mp3。</summary>
        StageSelect,
        /// <summary>【2026-12-21 主人拍板】史莱姆农场弹窗专用曲：Farm Exploration.mp3（这是打开史莱姆农场的背景音乐）。</summary>
        SlimeFarm
    }

    const string ResRoot = "Audio/BGM/";
    const float DefaultFade = 0.85f;
    /// <summary>BGM 目标响度档；GameSting 胜负曲同用此档（2026-10-31 接入胜负曲，同值单一出口）。
    /// 【2026-11-14 主人报「背景音乐声音有点大、点击音效听不见」】0.72 → 0.50（-3.2dB）。
    /// 实测素材 mean：bgm_town -14.4dB / bgm_battle -12.5dB，0.72 档下与 UI 点击音只差约 3dB 峰值，
    /// 点击音被完全掩蔽；降档后两者拉开约 16dB。胜负曲随此档同降，不另开第二档。</summary>
    public const float DefaultVolume = 0.5f;

    static readonly Dictionary<Track, string> Paths = new Dictionary<Track, string>
    {
        { Track.Login, "bgm_login" },
        { Track.Town, "bgm_town" },
        { Track.Tavern, "bgm_tavern" },
        { Track.Battle, "bgm_battle" },
        { Track.Boss, "bgm_boss" },
        { Track.Special, "bgm_special" },
        { Track.Story, "bgm_story" },
        // 【2026-12-21 包体瘦身】bgm_intro 与 bgm_stage_select 是同一首（md5 一致），合并复用一份，省一个音频流
        { Track.Intro, "bgm_stage_select" },
        { Track.StageSelect, "bgm_stage_select" },
        // 【2026-12-21】农场弹窗曲：开窗时由 SlimeFarmDrawUI 显式切曲，关窗恢复大厅曲
        { Track.SlimeFarm, "bgm_slime_farm" }
    };

    static AudioSource _a;
    static AudioSource _b;
    static AudioSource _active;
    static Track _current = Track.None;
    static Track _pendingAfterLoading = Track.None;
    static Track _restoreAfterStory = Track.None;
    static int _storyHold;
    static Coroutine _endStoryCo;
    static bool _loadingMuted;
    static bool _cutsceneMuted;
    /// <summary>【2026-11-15】当前战斗是否已刷出精英/Boss 波，Boss/精英关选曲的唯一真源。</summary>
    static bool _battleStrongWave;
    static Coroutine _fadeCo;
    // 【2026-12-30 E1】顿帧 BGM 短压低（只压音乐声道，不压音效）
    static Coroutine _duckCo;
    static float _duckUntil;
    static float _duckBaseA;
    static float _duckBaseB;
    static bool _ducking;
    static BgmRunner _runner;
    static readonly Dictionary<Track, AudioClip> _cache = new Dictionary<Track, AudioClip>();

    public static Track Current => _current;
    public static bool IsLoadingMuted => _loadingMuted;
    public static bool IsCutsceneMuted => _cutsceneMuted;

    /// <summary>
    /// 【2026-11-07 主人报「删除数据后已经重新开始了但是背景音乐没有及时切断」】
    /// 清档/开新档：立刻切断当前曲目，并把待恢复曲目钉成登录曲。
    /// 根因：GoLogin 是同步 LoadScene，不走 SceneLoadingCoordinator，清档前
    /// _pendingAfterLoading 残留 Town/Battle；登录片头结束时 UnmuteAfterCutscene
    /// 会按它把旧曲播回来，旧 BGM 就一路拖到登录页。清档统一复位只走这一处。
    /// 登录界面原地清档（不切场景）时也要有 BGM，所以切断后直接淡入登录曲；
    /// 若正处于静音期，Play 会被拦下，后续 Unmute 仍按已钉好的 Login 恢复。
    /// </summary>
    public static void ResetForNewGame()
    {
        EnsureHost();
        if (_fadeCo != null) { _runner.StopCoroutine(_fadeCo); _fadeCo = null; }
        if (_endStoryCo != null) { _runner.StopCoroutine(_endStoryCo); _endStoryCo = null; }
        _storyHold = 0;
        _restoreAfterStory = Track.None;
        StopImmediate();                      // 两个声道一起停，不等淡出
        _pendingAfterLoading = Track.Login;   // 之后任何 Unmute / 加载恢复只能拿登录曲
        Play(Track.Login);
    }

    /// <summary>
    /// 【2026-11-15 主人拍板「只在精英或者 boss 出现的波次里才换 boss 背景音乐」】
    /// 波级选曲状态：进关清 false，刷到精英/Boss 波置 true。
    /// 所有按关卡类型选曲的出口（进关 / 场景猜测 / 复活恢复 / 音乐开关恢复）都走 TrackForStage，
    /// 由这一个状态决定 Boss/精英关此刻该播哪首，不再整关从第一波就铺 boss 曲。
    /// </summary>
    public static void SetBattleStrongWave(bool on)
    {
        _battleStrongWave = on;
    }

    /// <summary>按关卡类型选曲：战斗/首领/功能关。
    /// 【2026-10-31 主人拍板】精英关与首领关共用 bgm_boss（新曲「boss战」）；普通关用 bgm_battle。
    /// 【2026-11-15 主人拍板】Boss/精英关不再整关播 boss 曲：只有已刷出精英/Boss 波
    /// （_battleStrongWave=true）才用 Boss，其余时候与普通关一样用 bgm_battle。
    /// 状态由波刷出单一出口写、进关清零，别在别处另设开关。</summary>
    public static Track TrackForStage(StageType type)
    {
        switch (type)
        {
            case StageType.Boss:
            case StageType.Elite: return _battleStrongWave ? Track.Boss : Track.Battle;
            // 【2026-12-21 包体瘦身】恢复关 10-21 已下线（Rest 类型不再产出），bgm_special 无调用已挪走；万一 Rest 回来先按普通战斗曲走
            case StageType.Rest: return Track.Battle;
            default: return Track.Battle;
        }
    }

    /// <summary>
    /// 【2026-12-30 E1】顿帧瞬间把 BGM 短暂压低 strength 比例（只压两路音乐声道，不影响音效）。
    /// 切歌/淡出/静音/无曲时直接跳过；连续触发只延长结束时刻，不会叠加压低。
    /// </summary>
    public static void DuckForHitStop(float strength, float durationUnscaled)
    {
        if (strength <= 0f || durationUnscaled <= 0f) return;
        EnsureHost();
        if (_runner == null || !GameAudio.MusicEnabled) return;
        if (_loadingMuted || _cutsceneMuted || _fadeCo != null) return;
        if (_active == null || !_active.isPlaying || _current == Track.None) return;
        if (!_ducking)
        {
            _duckBaseA = _a != null ? _a.volume : 0f;
            _duckBaseB = _b != null ? _b.volume : 0f;
            _ducking = true;
            _duckCo = _runner.StartCoroutine(CoDuck(strength, durationUnscaled));
        }
        else if (_duckUntil < Time.unscaledTime + durationUnscaled)
        {
            _duckUntil = Time.unscaledTime + durationUnscaled;
        }
    }

    static IEnumerator CoDuck(float strength, float dur)
    {
        _duckUntil = Time.unscaledTime + dur;
        float mul = Mathf.Clamp01(1f - strength);
        while (Time.unscaledTime < _duckUntil)
        {
            if (_fadeCo != null || _loadingMuted || _cutsceneMuted || _current == Track.None
                || _active == null || !GameAudio.MusicEnabled)
            {
                _ducking = false;
                _duckCo = null;
                yield break;
            }
            if (_a != null) _a.volume = _duckBaseA * mul;
            if (_b != null) _b.volume = _duckBaseB * mul;
            yield return null;
        }
        if (_fadeCo == null && _current != Track.None && !_loadingMuted && !_cutsceneMuted && GameAudio.MusicEnabled)
        {
            if (_a != null) _a.volume = _duckBaseA;
            if (_b != null) _b.volume = _duckBaseB;
        }
        _ducking = false;
        _duckCo = null;
    }

    static void CancelDuck(bool restoreVolumes)
    {
        if (_duckCo != null && _runner != null)
            _runner.StopCoroutine(_duckCo);
        _duckCo = null;
        bool was = _ducking;
        _ducking = false;
        if (restoreVolumes && was)
        {
            if (_a != null) _a.volume = _duckBaseA;
            if (_b != null) _b.volume = _duckBaseB;
        }
    }

    /// <summary>淡入指定曲目；同曲且正在播就不重复切。</summary>
    public static void Play(Track track, float fadeSeconds = DefaultFade)
    {
        EnsureHost();
        CancelDuck(true);
        Debug.Log($"[BgmDiag] Play enter track={track} current={_current} loadingMuted={_loadingMuted} cutsceneMuted={_cutsceneMuted} pending={_pendingAfterLoading}");
        if (_loadingMuted || _cutsceneMuted)
        {
            // 2026-10-04 主人拍板：静音期间 UI 级 Play 会覆盖流程显式 SetPending 的目标曲。
            // 保持「谁显式指定谁说了算」，别再改回无条件赋值。
            // 【2026-10-06 主人拍板】诊断用：只有被拦下时才打调用栈，日志量可控。
            Debug.Log($"[BgmDiag] Play 被静音拦下 track={track}\n{UnityEngine.StackTraceUtility.ExtractStackTrace()}");
            return;
        }
        if (!GameAudio.MusicEnabled)
        {
            _pendingAfterLoading = track;
            StopImmediate();
            return;
        }
        if (track == Track.None)
        {
            Stop(fadeSeconds);
            return;
        }

        AudioClip clip = LoadClip(track);
        if (clip == null)
        {
            Debug.LogWarning($"[GameBgm] 找不到曲目 {track}，请确认 Resources/{ResRoot}{Paths[track]} 已导入");
            return;
        }
        if (track == _current && _active != null && _active.isPlaying && _active.clip == clip)
            return;

        // 【2026-10-06 主人拍板】诊断用：真正开始出声的时刻 + 调用栈。
        // 主人反馈「Loading 没走完就有城镇曲」→ 只要这条出现在 [LoadDiag] Hide+Unmute 之前，元凶就是它。
        Debug.Log($"[BgmDiag] Play switch {_current} -> {track} loadingMuted={_loadingMuted} " +
                  $"cutsceneMuted={_cutsceneMuted} overlayShowing={BattleLoadingOverlay.IsShowing}\n" +
                  UnityEngine.StackTraceUtility.ExtractStackTrace());
        AudioSource next = (_active == _a) ? _b : _a;
        AudioSource prev = _active;

        next.clip = clip;
        next.loop = true;
        next.volume = 0f;
        next.mute = false;
        next.Play();

        _current = track;
        // 2026-09-27 主人反馈：点得快时，登录 BGM 进了主界面还在放。
        // 根因：UI 级的 Play（LoginUI 每次 OnEnable 都会调）会顺手把 pending 写成「当前曲=Login」，
        // 把载入流程显式 SetPending(Town) 冲掉 → 加载结束恢复播放时取的还是 Login。
        // 修法：**Loading 静音期间一律不许 UI 级 Play 改 pending**（此时 pending 已由流程指定），
        // 保证「谁显式指定谁说了算」，UI 不得抢。不要再改回无条件赋值。
        // 2026-10-04 主人拍板：片头静音也会让 UI 级 Play 抢写 pending，必须与 Loading 一并保护。
        // 只在完全未静音时同步 pending，别再改回无条件赋值。
        if (!_loadingMuted && !_cutsceneMuted)
            _pendingAfterLoading = track;
        _active = next;

        if (_fadeCo != null) _runner.StopCoroutine(_fadeCo);
        _fadeCo = _runner.StartCoroutine(CrossFade(prev, next, Mathf.Max(0.05f, fadeSeconds)));
    }

    public static void PlayForStage(StageType type, float fadeSeconds = DefaultFade)
    {
        Play(TrackForStage(type), fadeSeconds);
    }

    /// <summary>战斗剧情对话开始：切到剧情曲；可嵌套，结束时再切回战斗曲。</summary>
    public static void BeginBattleStory(float fadeSeconds = DefaultFade)
    {
        EnsureHost();
        if (_endStoryCo != null)
        {
            _runner.StopCoroutine(_endStoryCo);
            _endStoryCo = null;
        }
        _storyHold++;
        if (_current != Track.Story && _current != Track.None)
            _restoreAfterStory = _current;
        else if (_restoreAfterStory == Track.None)
            _restoreAfterStory = GuessTrackFromScene();
        Play(Track.Story, fadeSeconds);
    }

    /// <summary>战斗剧情对话结束：短延迟后恢复原战斗曲，避免句间来回切。</summary>
    public static void EndBattleStory(float fadeSeconds = DefaultFade)
    {
        EnsureHost();
        _storyHold = Mathf.Max(0, _storyHold - 1);
        if (_storyHold > 0) return;
        if (_endStoryCo != null) _runner.StopCoroutine(_endStoryCo);
        _endStoryCo = _runner.StartCoroutine(RestoreAfterStoryDelay(fadeSeconds));
    }

    static IEnumerator RestoreAfterStoryDelay(float fadeSeconds)
    {
        yield return new WaitForSecondsRealtime(0.28f);
        _endStoryCo = null;
        if (_storyHold > 0 || _loadingMuted) yield break;
        // 【2026-11-14 主人报「从剧情回来后胜利音乐和战斗音乐重叠了」】战后剧情收窗时这边定了
        // 0.28 秒后恢复战斗曲，但结果界面常在这窗口内弹出 → GameSting.PlayBattleResult 已停 BGM
        // 接管情绪；0.28 秒一到再把战斗曲铺回去 = 胜利曲叠战斗曲。jingle 在播就不恢复，
        // 后续交给结果界面收窗 / 场景切换的既有流程。
        if (GameSting.IsPlaying) yield break;
        Track want = _restoreAfterStory;
        _restoreAfterStory = Track.None;
        if (want == Track.None || want == Track.Story)
            want = GuessTrackFromScene();
        if (want != Track.None)
            Play(want, fadeSeconds);
    }

    public static void Stop(float fadeSeconds = DefaultFade)
    {
        EnsureHost();
        _current = Track.None;
        if (_fadeCo != null) _runner.StopCoroutine(_fadeCo);
        _fadeCo = _runner.StartCoroutine(FadeOutAll(Mathf.Max(0.05f, fadeSeconds)));
    }

    /// <summary>Loading 期间预登记结束后要播的曲（切场景时用）。</summary>
    public static void SetPending(Track track)
    {
        _pendingAfterLoading = track;
    }

    /// <summary>Loading 开始：立刻淡出并静音，记住要恢复的曲目。</summary>
    public static void MuteForLoading(float fadeSeconds = 0.35f)
    {
        EnsureHost();
        // 【2026-10-06 主人拍板】主人反馈「登录进主城 Loading 没走完就有城镇曲」→ 先只加诊断日志、不改行为。
        // 这里记录「静音那一刻的真实状态」，与 [LoadDiag] / [BgmDiag] Unmute 三条对齐即可定位是谁提前放的。
        Debug.Log($"[BgmDiag] MuteForLoading enter current={_current} pending={_pendingAfterLoading} " +
                  $"loadingMuted(before)={_loadingMuted} cutsceneMuted={_cutsceneMuted} " +
                  $"scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
        _storyHold = 0;
        _restoreAfterStory = Track.None;
        CancelDuck(false);
        if (_endStoryCo != null)
        {
            _runner.StopCoroutine(_endStoryCo);
            _endStoryCo = null;
        }
        _loadingMuted = true;
        if (_fadeCo != null) _runner.StopCoroutine(_fadeCo);
        _fadeCo = _runner.StartCoroutine(FadeOutAll(Mathf.Max(0.05f, fadeSeconds), pauseWhenDone: true));
    }

    /// <summary>Loading 结束：按 pending / 当前场景恢复播放。</summary>
    public static void UnmuteAfterLoading(float fadeSeconds = DefaultFade)
    {
        EnsureHost();
        // 【2026-10-06 主人拍板】诊断用：解除静音的那一刻，把「是谁触发的」记清楚。
        Debug.Log($"[BgmDiag] UnmuteAfterLoading enter loadingMuted(before)={_loadingMuted} " +
                  $"cutsceneMuted={_cutsceneMuted} pending={_pendingAfterLoading} current={_current} " +
                  $"overlayShowing={BattleLoadingOverlay.IsShowing} " +
                  $"scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
        _loadingMuted = false;
        if (!GameAudio.MusicEnabled)
        {
            StopImmediate();
            return;
        }

        if (ShouldDeferTownBgmForIntro())
        {
            _cutsceneMuted = true;
            _pendingAfterLoading = Track.Town;
            StopImmediate();
            return;
        }

        Track want = _pendingAfterLoading;
        if (want == Track.None)
            want = GuessTrackFromScene();
        Debug.Log($"[BgmDiag] UnmuteAfterLoading want={want} pending={_pendingAfterLoading}");

        _current = Track.None; // 强制重新淡入
        if (want != Track.None)
            Play(want, fadeSeconds);
    }

    /// <summary>片头 / 剧情演出开始：淡出 BGM，记住待恢复曲目。</summary>
    public static void MuteForCutscene(float fadeSeconds = 0.25f)
    {
        EnsureHost();
        if (_cutsceneMuted) return;
        _cutsceneMuted = true;
        RememberPendingTrack();
        if (_fadeCo != null) _runner.StopCoroutine(_fadeCo);
        _fadeCo = _runner.StartCoroutine(FadeOutAll(Mathf.Max(0.05f, fadeSeconds), pauseWhenDone: true));
    }

    /// <summary>片头 / 剧情演出结束：按 pending 恢复 BGM。</summary>
    public static void UnmuteAfterCutscene(float fadeSeconds = DefaultFade)
    {
        EnsureHost();
        if (!_cutsceneMuted) return;
        _cutsceneMuted = false;
        if (_loadingMuted) return;
        if (!GameAudio.MusicEnabled)
        {
            StopImmediate();
            return;
        }

        Track want = _pendingAfterLoading;
        if (want == Track.None)
            want = GuessTrackFromScene();
        Debug.Log($"[BgmDiag] UnmuteAfterCutscene want={want} pending={_pendingAfterLoading}");

        _current = Track.None;
        if (want != Track.None)
            Play(want, fadeSeconds);
    }

    /// <summary>音乐总开关变化时调用：关=静音，开=按 pending 恢复。</summary>
    public static void OnMusicToggleChanged()
    {
        EnsureHost();
        if (!GameAudio.MusicEnabled)
        {
            if (_a != null) { _a.mute = true; _a.volume = 0f; }
            if (_b != null) { _b.mute = true; _b.volume = 0f; }
            return;
        }
        if (_loadingMuted || _cutsceneMuted) return;
        Track want = _pendingAfterLoading != Track.None ? _pendingAfterLoading : _current;
        if (want == Track.None) want = GuessTrackFromScene();
        _current = Track.None;
        if (want != Track.None) Play(want, 0.4f);
    }

    static Track GuessTrackFromScene()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.name == GameSceneManager.BOOT_SCENE)
            return Track.Login;
        if (scene.name == GameSceneManager.TOWN_SCENE)
            return Track.Town;
        if (scene.name == GameSceneManager.BATTLE_SCENE)
        {
            var st = BattleManager.Instance?.currentStage;
            if (st != null) return TrackForStage(st.type);
            return Track.Battle;
        }
        return Track.None;
    }

    static void RememberPendingTrack()
    {
        if (_pendingAfterLoading != Track.None) return;
        if (_current != Track.None)
            _pendingAfterLoading = _current;
        else
            _pendingAfterLoading = GuessTrackFromScene();
    }

    static bool ShouldDeferTownBgmForIntro()
    {
        if (StoryProgress.TutorialDone || StoryProgress.TutorialIntroDone) return false;
        if (StoryProgress.OpeningIntroPlayed) return false;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        return scene.name == GameSceneManager.TOWN_SCENE;
    }

    static IEnumerator CrossFade(AudioSource from, AudioSource to, float seconds)
    {
        float t = 0f;
        float fromStart = from != null ? from.volume : 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / seconds;
            float e = Mathf.Clamp01(t);
            if (to != null) to.volume = DefaultVolume * e;
            if (from != null && from != to) from.volume = fromStart * (1f - e);
            yield return null;
        }
        if (to != null) to.volume = DefaultVolume;
        if (from != null && from != to)
        {
            from.Stop();
            from.clip = null;
            from.volume = 0f;
        }
        _fadeCo = null;
    }

    static IEnumerator FadeOutAll(float seconds, bool pauseWhenDone = false)
    {
        float a0 = _a != null ? _a.volume : 0f;
        float b0 = _b != null ? _b.volume : 0f;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / seconds;
            float e = 1f - Mathf.Clamp01(t);
            if (_a != null) _a.volume = a0 * e;
            if (_b != null) _b.volume = b0 * e;
            yield return null;
        }
        if (pauseWhenDone)
        {
            if (_a != null) { _a.Pause(); _a.volume = 0f; }
            if (_b != null) { _b.Pause(); _b.volume = 0f; }
        }
        else
            StopImmediate();
        _fadeCo = null;
    }

    static void StopImmediate()
    {
        CancelDuck(false);
        if (_a != null) { _a.Stop(); _a.clip = null; _a.volume = 0f; }
        if (_b != null) { _b.Stop(); _b.clip = null; _b.volume = 0f; }
        _active = null;
        _current = Track.None;
    }

    static AudioClip LoadClip(Track track)
    {
        if (_cache.TryGetValue(track, out var cached) && cached != null)
            return cached;
        if (!Paths.TryGetValue(track, out string name)) return null;
        var clip = Resources.Load<AudioClip>(ResRoot + name);
        if (clip != null) _cache[track] = clip;
        return clip;
    }

    static void EnsureHost()
    {
        if (_runner != null) return;
        // 【2026-11-14 主人报「大厅的和战斗背景音乐重叠了」】运行中重编译会触发 Domain Reload：
        // static 字段全部清回 null，但 DontDestroyOnLoad 的 "GameBgm" 宿主 GameObject 不会被销毁、
        // 旧曲还在响。旧 EnsureHost 这时直接 new 一个新宿主 → 两个宿主各播一首 = 大厅曲叠战斗曲。
        // 先接管现成宿主（连同它的两个 AudioSource），只有真的找不到才新建。
        // 【2026-11-14 补】接管时把**所有**残留宿主收敛成一个：只取一个的话，之前已经叠出来的
        // 第二份宿主会继续响（主人报「还是重叠」就是这个残留）。
        var existingHosts = Object.FindObjectsOfType<BgmRunner>();
        BgmRunner existing = null;
        for (int i = 0; i < existingHosts.Length; i++)
        {
            if (existingHosts[i] == null) continue;
            if (existing == null) { existing = existingHosts[i]; continue; }
            Object.Destroy(existingHosts[i].gameObject);   // 多出来的 = 上一次遗留，整份销毁
        }
        if (existing != null)
        {
            _runner = existing;
            var arr = existing.GetComponents<AudioSource>();
            _a = arr.Length > 0 && arr[0] != null ? arr[0] : existing.gameObject.AddComponent<AudioSource>();
            _b = arr.Length > 1 && arr[1] != null ? arr[1] : existing.gameObject.AddComponent<AudioSource>();
            // resetVolume:false —— 接管时不能把正在响的音量清零，留给下次 Play 的 CrossFade 平滑接走
            SetupSource(_a, resetVolume: false);
            SetupSource(_b, resetVolume: false);
            // 谁在响谁就是当前声道；另一个强停，避免残留声道继续出声
            _active = (_b.isPlaying && _b.volume > _a.volume) ? _b : _a;
            var idle = _active == _a ? _b : _a;
            idle.Stop();
            idle.clip = null;
            idle.volume = 0f;
            return;
        }
        var go = new GameObject("GameBgm");
        Object.DontDestroyOnLoad(go);
        _runner = go.AddComponent<BgmRunner>();
        _a = go.AddComponent<AudioSource>();
        _b = go.AddComponent<AudioSource>();
        SetupSource(_a);
        SetupSource(_b);
        _active = _a;
    }

    static void SetupSource(AudioSource s, bool resetVolume = true)
    {
        if (s == null) return;
        s.playOnAwake = false;
        s.loop = true;
        s.spatialBlend = 0f;
        s.priority = 0;
        if (resetVolume) s.volume = 0f;
    }

    sealed class BgmRunner : MonoBehaviour { }
}
