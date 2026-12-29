using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// 首次进城镇播放的片头视频遮罩。点击可跳过，播完自毁；视频自带音轨，期间仅关 BGM。
/// </summary>
public class OpeningIntroOverlay : MonoBehaviour
{
    public static OpeningIntroOverlay Instance { get; private set; }

    public bool IsFinished { get; private set; }

    public static bool IsPlaying =>
        Instance != null && Instance.gameObject.activeInHierarchy && !Instance.IsFinished;

    CanvasGroup _group;
    VideoPlayer _videoPlayer;
    AudioSource _videoAudio;
    RawImage _rawImage;
    RenderTexture _renderTexture;
    AspectRatioFitter _aspectFitter;
    bool _skipRequested;
    bool _bgmMutedForCutscene;
    bool _firstFrameShown;
    VideoPlayer.FrameReadyEventHandler _frameReadyHandler;
    bool _fpsBoosted;
    int _prevTargetFps;
    int _prevVSync;

    // 黑屏优化：后台预热的播放器（预热即用 RenderTexture 最终配置），Show 时整体接管
    static VideoPlayer _prewarmPlayer;
    static GameObject _prewarmRoot;
    static RenderTexture _prewarmRt;

    /// <summary>
    /// 预热已就绪或根本没在预热（老玩家不播片头 / 路径不合法没建播放器 / 已被 Show 接管）→ true。
    /// 给 Town 进城 Loading 用：false 时按住 Loading 等后台 Prepare，别让 Loading 收了以后纯黑干等。
    /// </summary>
    public static bool PrewarmReadyOrIdle =>
        _prewarmPlayer == null || _prewarmPlayer.isPrepared;

    /// <summary>
    /// 提前建播放器后台 Prepare，把 Prepare 耗时藏进进城镇 Loading 的时间里，
    /// 消除首次进城镇片头前的纯黑秒数。路径不合法直接不动。
    /// </summary>
    public static void Prewarm(string videoPath)
    {
        if (_prewarmPlayer != null) return;
        bool pathOk = !string.IsNullOrEmpty(videoPath)
                      && (videoPath.Contains("://") || File.Exists(videoPath));
        if (!pathOk) return;
        _prewarmRoot = new GameObject("OpeningIntroPrewarm");
        DontDestroyOnLoad(_prewarmRoot);
        // 预热即按最终配置建 RenderTexture：Show 接管后 renderMode/targetTexture 都不再变，
        // prepared 因此保持有效，RunRoutine 无需重新 Prepare（重复 Prepare 正是黑屏几秒的根因）。
        var rt = new RenderTexture(720, 1280, 0, RenderTextureFormat.ARGB32);
        rt.Create();
        var player = _prewarmRoot.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = rt;
        player.source = VideoSource.Url;
        player.url = videoPath;
        player.isLooping = false;
        player.skipOnDrop = true;
        player.Stop();
        player.Prepare();
        _prewarmPlayer = player;
        _prewarmRt = rt;
    }

    public static OpeningIntroOverlay Show(string videoPath)
    {
#if UNITY_WECHATMINIGAME
        // 【2026-11-02 P3-A】微信小游戏 WebGL 下 VideoPlayer 不可用，直接跳过片头。
        // 调用方 TutorialDirector.Town.PlayOpeningIntroIfNeeded 已对 null 返回做处理（yield break）。
        Debug.Log("[OpeningIntro] 微信小游戏：跳过片头视频");
        return null;
#endif
        // 2026-09-28：Android 的 StreamingAssets 是 jar:// URL，File.Exists 对 URL 恒 false，
        // 会把真机片头静默跳掉 —— URL 一律视为存在，交给 VideoPlayer 自己报错。
        bool pathOk = !string.IsNullOrEmpty(videoPath)
                      && (videoPath.Contains("://") || File.Exists(videoPath));
        if (!pathOk)
        {
            Debug.LogWarning("[OpeningIntro] 片头文件不存在: " + videoPath);
            return null;
        }

        var leftovers = Object.FindObjectsOfType<OpeningIntroOverlay>();
        for (int i = 0; i < leftovers.Length; i++)
        {
            if (leftovers[i] != null)
                Object.Destroy(leftovers[i].gameObject);
        }

        // 接管预热播放器；URL 对不上就废弃预热走老路
        VideoPlayer adopted = _prewarmPlayer;
        RenderTexture adoptedRt = _prewarmRt;
        _prewarmPlayer = null;
        _prewarmRoot = null;
        _prewarmRt = null;
        if (adopted != null && adopted.url != videoPath)
        {
            Destroy(adopted.gameObject);
            if (adoptedRt != null) { adoptedRt.Release(); Destroy(adoptedRt); }
            adopted = null;
            adoptedRt = null;
        }

        GameObject root = adopted != null ? adopted.gameObject : new GameObject("OpeningIntroOverlay");
        root.name = "OpeningIntroOverlay";
        var driver = root.AddComponent<OpeningIntroOverlay>();
        driver.Build(videoPath, adopted, adoptedRt);
        driver.BeginCutsceneMute();
        driver.StartCoroutine(driver.RunRoutine());
        return driver;
    }

    void BeginCutsceneMute()
    {
        if (_bgmMutedForCutscene) return;
        _bgmMutedForCutscene = true;
        GameBgm.MuteForCutscene(0.2f);
    }

    void ReleaseCutsceneMute()
    {
        if (!_bgmMutedForCutscene) return;
        _bgmMutedForCutscene = false;
        GameBgm.UnmuteAfterCutscene(0.55f);
    }

    void Build(string videoPath, VideoPlayer adopted, RenderTexture adoptedRt)
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        BoostFramePaceForVideo();

        var canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.FullscreenFx);

        gameObject.AddComponent<GraphicRaycaster>();

        _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 1f;
        _group.blocksRaycasts = true;
        _group.interactable = true;

        var bgGo = new GameObject("Black", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(transform, false);
        var bg = bgGo.GetComponent<Image>();
        // 保留纯黑依据：首次进城镇的片头视频遮罩（垫在视频 RawImage 下，仅 prepare/淡隐瞬间可见），
        // 开场演出期间城镇 UI 全部隐藏，底下无 UI 可遮；纯黑是为避免露出未加载完的空场景。
        bg.color = Color.black;
        bg.raycastTarget = true;
        Stretch(bg.rectTransform);

        var videoGo = new GameObject("Video", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(AspectRatioFitter));
        videoGo.transform.SetParent(transform, false);
        _rawImage = videoGo.GetComponent<RawImage>();
        _rawImage.color = Color.white;
        _rawImage.raycastTarget = false;
        UiLayoutStretch.ApplyFitWidthRawImage(_rawImage.rectTransform, 9f / 16f);
        _aspectFitter = videoGo.GetComponent<AspectRatioFitter>();
        _aspectFitter.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
        _aspectFitter.aspectRatio = 9f / 16f;

        if (adoptedRt != null)
        {
            // 接管预热播放器和它已 Prepare 好的 RT：不再改 renderMode/targetTexture，prepared 保持有效。
            _renderTexture = adoptedRt;
            if (_rawImage != null) _rawImage.texture = _renderTexture;
            _videoPlayer = adopted;
        }
        else
        {
            RecreateRenderTexture(720, 1280);
            if (adopted != null)
            {
                _videoPlayer = adopted;
                _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                _videoPlayer.targetTexture = _renderTexture;
            }
            else
            {
                _videoPlayer = gameObject.AddComponent<VideoPlayer>();
                _videoPlayer.playOnAwake = false;
                _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                _videoPlayer.targetTexture = _renderTexture;
                _videoPlayer.source = VideoSource.Url;
                _videoPlayer.url = videoPath;
                _videoPlayer.isLooping = false;
                _videoPlayer.skipOnDrop = true;
            }
        }

        _videoAudio = gameObject.AddComponent<AudioSource>();
        _videoAudio.playOnAwake = false;
        _videoAudio.loop = false;
        _videoAudio.spatialBlend = 0f;
        _videoAudio.volume = GameAudio.AudioEnabled ? 1f : 0f;
        _videoAudio.mute = !GameAudio.AudioEnabled;

        _videoPlayer.controlledAudioTrackCount = 1;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _videoAudio);
        EnableVideoAudioTrack();
    }

    IEnumerator RunRoutine()
    {
        IsFinished = false;
        // 复用预热播放器时它已是最终配置且 prepared，别再 Prepare（重复 Prepare 会重新解码 → 黑屏几秒）。
        if (!_videoPlayer.isPrepared) _videoPlayer.Prepare();
        Debug.Log("[IntroDiag] PrepareStart@" + Time.realtimeSinceStartup.ToString("F3") + " prepared=" + _videoPlayer.isPrepared);
        float prepareT = 0f;
        while (!_videoPlayer.isPrepared && prepareT < 10f && !_skipRequested)
        {
            prepareT += Time.unscaledDeltaTime;
            if (Clicked()) _skipRequested = true;
            yield return null;
        }

        if (_skipRequested || !_videoPlayer.isPrepared)
        {
            if (_rawImage != null)
                _rawImage.color = new Color(1f, 1f, 1f, 0f);
            yield return null;
            FinishNow();
            yield break;
        }

        Debug.Log("[IntroDiag] Prepared@" + Time.realtimeSinceStartup.ToString("F3") + " wall=" + prepareT.ToString("F2") + " prepared=" + _videoPlayer.isPrepared);
        ApplyPreparedVideoSize();
        EnableVideoAudioTrack();
        if (_videoPlayer.texture != null)
            _rawImage.texture = _videoPlayer.texture;

        _videoPlayer.Play();
        Debug.Log("[IntroDiag] Play@" + Time.realtimeSinceStartup.ToString("F3") + " length=" + _videoPlayer.length.ToString("F2"));

        // 首帧门控（替代写死的 0.6 秒预滚）：Play 后视频时钟立即跑、首帧解码有不确定延迟，
        // 固定时长去覆盖它，短了露黑帧、长了吃开头。改成首帧真正就绪（frameReady）才露画面、
        // 开声音，黑屏窗口随真实首帧收敛。超时是防线：事件不来也不能永久黑屏，报警后照常放行。
        if (!_skipRequested)
        {
            Color vidCol = _rawImage != null ? _rawImage.color : Color.white;
            if (_rawImage != null)
                _rawImage.color = new Color(vidCol.r, vidCol.g, vidCol.b, 0f);
            if (_videoAudio != null)
                _videoAudio.mute = true;

            _firstFrameShown = false;
            _frameReadyHandler = (src, frameIdx) =>
            {
                if (frameIdx < 0) return;
                _firstFrameShown = true;
                Debug.Log("[IntroDiag] FirstFrameEvent@" + Time.realtimeSinceStartup.ToString("F3") + " frameIdx=" + frameIdx);
            };
            _videoPlayer.sendFrameReadyEvents = true;
            _videoPlayer.frameReady += _frameReadyHandler;

            float gateT = 0f;
            const float gateMax = 2f;
            while (!_firstFrameShown && !_skipRequested && _videoPlayer.isPlaying && gateT < gateMax)
            {
                gateT += Time.unscaledDeltaTime;
                if (Clicked()) _skipRequested = true;
                yield return null;
            }
            bool timedOut = !_firstFrameShown && !_skipRequested;
            Debug.Log("[IntroDiag] FirstFrameGateEnd@" + Time.realtimeSinceStartup.ToString("F3") + " wall=" + gateT.ToString("F2") + " frame=" + _videoPlayer.frame + " time=" + _videoPlayer.time.ToString("F2") + " tex=" + (_videoPlayer.texture != null) + " shown=" + _firstFrameShown + " timeout=" + timedOut + " skip=" + _skipRequested);
            if (timedOut)
                Debug.LogWarning("[OpeningIntro] 首帧事件超时(" + gateMax.ToString("F1") + "s)，强制露画面；请检查 VideoPlayer.frameReady 是否正常触发");

            _videoPlayer.frameReady -= _frameReadyHandler;
            _videoPlayer.sendFrameReadyEvents = false;
            _frameReadyHandler = null;

            if (_videoAudio != null)
                _videoAudio.mute = !GameAudio.AudioEnabled;
            if (_rawImage != null && !_skipRequested)
                _rawImage.color = vidCol;

            if (_skipRequested)
            {
                FinishNow();
                yield break;
            }
        }

        while (_videoPlayer.isPlaying && !_skipRequested)
        {
            if (Clicked()) _skipRequested = true;
            yield return null;
        }

        if (_skipRequested)
            StopVideoPlayback();

        // 视频淡出，黑底留下交给 TownIntroVeil，避免露出空场景。
        float fade = 0.55f;
        float t = 0f;
        Color videoCol = _rawImage != null ? _rawImage.color : Color.white;
        while (t < fade)
        {
            t += Time.unscaledDeltaTime;
            float a = 1f - Mathf.Clamp01(t / fade);
            if (_rawImage != null)
                _rawImage.color = new Color(videoCol.r, videoCol.g, videoCol.b, a);
            yield return null;
        }

        FinishNow();
    }

    void FinishNow()
    {
        StopVideoPlayback();
        ReleaseCutsceneMute();
        IsFinished = true;
        Destroy(gameObject);
    }

    void StopVideoPlayback()
    {
        if (_videoPlayer == null) return;
        if (_videoPlayer.isPlaying)
            _videoPlayer.Stop();
        if (_videoAudio != null)
            _videoAudio.Stop();
    }

    void EnableVideoAudioTrack()
    {
        if (_videoPlayer == null) return;
        if (_videoPlayer.audioTrackCount <= 0) return;

        _videoPlayer.EnableAudioTrack(0, GameAudio.AudioEnabled);
        if (_videoAudio != null)
        {
            _videoAudio.mute = !GameAudio.AudioEnabled;
            _videoAudio.volume = GameAudio.AudioEnabled ? 1f : 0f;
        }
    }

    void ApplyPreparedVideoSize()
    {
        if (_videoPlayer == null) return;

        uint w = _videoPlayer.width;
        uint h = _videoPlayer.height;
        if (w == 0 || h == 0)
        {
            var tex = _videoPlayer.texture;
            if (tex != null)
            {
                w = (uint)tex.width;
                h = (uint)tex.height;
            }
        }

        if (w == 0 || h == 0) return;

        float ar = (float)w / h;
        if (_aspectFitter != null)
            _aspectFitter.aspectRatio = ar;
        if (_rawImage != null)
            UiLayoutStretch.ApplyFitWidthRawImage(_rawImage.rectTransform, ar);
        if (_renderTexture == null || _renderTexture.width != (int)w || _renderTexture.height != (int)h)
            RecreateRenderTexture((int)w, (int)h); // 尺寸没变就不重建，消掉起播第一下顿卡
    }

    void RecreateRenderTexture(int width, int height)
    {
        width = Mathf.Max(16, width);
        height = Mathf.Max(16, height);

        if (_renderTexture != null)
        {
            _videoPlayer.targetTexture = null;
            _renderTexture.Release();
            Destroy(_renderTexture);
        }

        _renderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        _renderTexture.Create();
        if (_rawImage != null) _rawImage.texture = _renderTexture;
        if (_videoPlayer != null) _videoPlayer.targetTexture = _renderTexture;
    }

    static bool Clicked()
    {
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
        return false;
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }

    /// <summary>
    /// 卡顿修复：全局锁 30fps 且关垂直同步时，主循环帧间隔抖动，视频播放会一顿一顿。
    /// 播放期间临时提速帧节奏（编辑器下 vSync 锁显示器刷新，真机下走 60fps 目标），播完在 OnDestroy 还原。
    /// 只影响片头这几秒，全局 30fps 性能锁不动。
    /// </summary>
    void BoostFramePaceForVideo()
    {
        if (_fpsBoosted) return;
        _fpsBoosted = true;
        _prevTargetFps = Application.targetFrameRate;
        _prevVSync = QualitySettings.vSyncCount;
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 1;
    }

    void RestoreFramePace()
    {
        if (!_fpsBoosted) return;
        _fpsBoosted = false;
        Application.targetFrameRate = _prevTargetFps;
        QualitySettings.vSyncCount = _prevVSync;
    }

    void OnDestroy()
    {
        RestoreFramePace();
        if (Instance == this) Instance = null;
        ReleaseCutsceneMute();
        if (_videoPlayer != null)
        {
            _videoPlayer.targetTexture = null;
        }
        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }
        IsFinished = true;
    }
}
