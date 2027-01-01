using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.UI;
#endif
#if UNITY_WECHATMINIGAME
using WeChatWASM;
#endif

/// <summary>
/// 史莱姆农场 · 全屏抽奖演出视频（2026-12-23 主人拍板）。
/// <para>口径：点「抽奖」播一次全屏视频、点「10连抽」播 10 连全屏视频；共 4 段 =
/// 单抽普通 / 单抽史诗 / 10连普通 / 10连史诗（稀有归普通，史诗档 = 本场奖励含 Tier≥2 的史诗道具或传说装备）。</para>
/// <para>形式：微信原生 <c>wx.createVideo</c> 全屏盖住游戏画面（<c>underGameView=false</c>），
/// 自适应高度 + 保持比例（<c>objectFit="contain"</c>），无控件 / 无进度条 / 无中央播放钮，
/// 播放结束（OnEnded / OnError / 超时兜底）销毁视频层后回调 → 发奖 + 弹获得窗回农场界面。</para>
/// <para>2026-12-27 主人换入 4 段正式片（详见常量区映射表）：本地放 <c>CustomCloudAssets/video/</c>，
/// 编辑器直接播；微信端须上传 UOS 桶 <c>CUS/video/</c> 后生效。选片与发奖同源 <c>PreRolledPrizes</c>。</para>
/// <para>托管：4 段 mp4 放 UOS CDN 桶（与首包 / 流式资源同桶同域名 <c>a.unity.cn</c>，不新增 CDN、不分散充值），
/// 微信后台 <c>request</c> 与 <c>downloadFile</c> 合法域名均须加齐 4 条 UOS 域名（<c>a.unity.cn</c> /
/// <c>a.unity3dcloud.cn</c> / <c>a2.unity3dcloud.cn</c> / <c>a3.unity3dcloud.cn</c>，见 Docs/UOS_CDN上传操作_待办任务清单_2026-12-23.md S5）。</para>
/// <para>编辑器测试（2026-12-23 主人「我要在编辑器下也能测试」）：<c>#if UNITY_EDITOR</c> 走 Unity
/// <c>VideoPlayer</c> + 全屏 RawImage，读 <c>CustomCloudAssets/video/</c> 下与 UOS <c>CUS/video/</c> 同名的 mp4，
/// 与微信端共用同一套选片 / 播完发奖 / 看门狗 / 收尾逻辑；本地缺片时 <see cref="TryPlayDrawVideo"/> 返回 false，回退压扁流程。</para>
/// <para>降级：非微信构建且非编辑器，或视频文件名未配置（空）/本地缺片时 <see cref="TryPlayDrawVideo"/> 返回 false，
/// 调用方回退到原「压扁史莱姆」流程，不影响编辑器调试与视频未到位前的可玩性。</para>
/// </summary>
public partial class SlimeFarmDrawUI
{
    // ── UOS CDN 根路径（桶 xiangsumaoxian / Badge v1，见 Docs/UOS_CDN上传操作_待办任务清单_2026-12-23.md）──
    const string UosVideoRoot = "https://a.unity.cn/client_api/v1/buckets/3ca89a04-adee-40c6-8667-e40fce30695c/release_by_badge/v1/content/";

    // ── 4 段视频绑定（本地 CustomCloudAssets/video/ ↔ UOS 桶 CUS/video/；见 Docs/史莱姆农场全屏抽奖视频_待办任务清单_2026-12-23.md）──
    // 2026-12-27 主人换入 4 段正式片，逐段按结尾画面定档（金色史莱姆王＝史诗、蓝色史莱姆＝普通）：
    //   单抽史诗.mp4                    → draw_single_epic.mp4     → 金色小史莱姆王
    //   单抽史诗普通.mp4（实为单抽普通） → draw_single_normal.mp4   → 蓝色史莱姆
    //   10连史诗.mp4                    → draw_ten_epic.mp4        → 大金色史莱姆王
    //   10连普通.mp4                    → draw_ten_normal.mp4      → 蓝色史莱姆群
    // 统一规格：720×1280 / 9:16 / H.264 Main / yuv420p / ≈1.6~1.8Mbps / AAC LC 96k 44100Hz 2ch / faststart / ~8.1s。
    // 上传 UOS 桶 CUS/video/ 后微信真机生效；未上传前微信端请求会 404 → OnError 直接发奖（跳过动画）。
    const string FileSingleNormal = "CUS/video/draw_single_normal.mp4";
    const string FileSingleEpic   = "CUS/video/draw_single_epic.mp4";
    const string FileTenNormal    = "CUS/video/draw_ten_normal.mp4";
    const string FileTenEpic      = "CUS/video/draw_ten_epic.mp4";

    // 视频兜底超时（秒）：防 OnEnded / OnError 因网络或系统策略迟迟不触发把流程卡死。
    const float VideoWatchdogSec = 60f;
    // 【2026-12-24】点击跳过保护窗（秒）：视频刚起的这一小段忽略点击，避免点「抽奖」按钮那一下的余波误跳过。
    const float VideoSkipGuardSec = 0.6f;

#if UNITY_WECHATMINIGAME
    WXVideo _wxVideo;
#endif
#if UNITY_EDITOR
    GameObject _editorVideoGo;
    UnityEngine.Video.VideoPlayer _editorVideoPlayer;
    RenderTexture _editorVideoRt;
#endif
    Coroutine _videoWatchdogCo;
    Action _videoDoneCb;
    bool _videoCompleted;
    float _videoSkipReadyAt;   // 保护窗结束时刻（unscaledTime）；此前忽略点击跳过

    /// <summary>本场奖励是否含「史诗」档（Tier≥2：史诗道具 Tier2 / 传说装备 Tier3；稀有 Tier1 归普通）。</summary>
    public static bool HasEpicPrizes(List<TownDrawPrize> prizes)
    {
        if (prizes == null) return false;
        for (int i = 0; i < prizes.Count; i++)
            if (prizes[i] != null && prizes[i].Tier >= 2) return true;
        return false;
    }

    static string VideoFile(bool ten, bool epic)
    {
        return ten ? (epic ? FileTenEpic : FileTenNormal) : (epic ? FileSingleEpic : FileSingleNormal);
    }

    static string VideoUrl(bool ten, bool epic)
    {
        string f = VideoFile(ten, epic);
        return string.IsNullOrEmpty(f) ? null : UosVideoRoot + f;
    }

#if UNITY_EDITOR
    /// <summary>编辑器测试路径：UOS 相对路径 "CUS/video/xxx.mp4" → 项目根 CustomCloudAssets/video/xxx.mp4。</summary>
    static string EditorLocalVideoPath(bool ten, bool epic)
    {
        string f = VideoFile(ten, epic);
        if (string.IsNullOrEmpty(f)) return null;
        // UOS 相对路径 "CUS/video/xxx.mp4"（CUS = 云端 CustomCloudAssets 目录）→ 项目根 CustomCloudAssets/video/xxx.mp4
        string rel = f.StartsWith("CUS/") ? "CustomCloudAssets/" + f.Substring(4) : f;
        string root = System.IO.Directory.GetParent(Application.dataPath).FullName;
        return System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }
#endif

    /// <summary>当前这场是否具备播视频条件（微信端 URL 已配置 / 编辑器本地文件存在）。</summary>
    public static bool DrawVideoReady(bool ten, bool epic)
    {
#if UNITY_EDITOR
        string p = EditorLocalVideoPath(ten, epic);
        return !string.IsNullOrEmpty(p) && System.IO.File.Exists(p);
#elif UNITY_WECHATMINIGAME
        return !string.IsNullOrEmpty(VideoUrl(ten, epic));
#else
        return false;
#endif
    }

    /// <summary>
    /// 播一段全屏无 UI 抽奖视频；播完（或失败 / 超时）只回调一次 <paramref name="onFinished"/>。
    /// 返回 false 表示未启用视频（非微信 / 缺片），调用方走原流程。
    /// </summary>
    bool TryPlayDrawVideo(bool ten, bool epic, Action onFinished)
    {
#if UNITY_EDITOR
        string local = EditorLocalVideoPath(ten, epic);
        if (string.IsNullOrEmpty(local) || !System.IO.File.Exists(local))
        {
            Debug.LogWarning("[SlimeFarmVideo] 编辑器本地视频缺失：" + local);
            return false;
        }
        AbortDrawVideo();
        _videoCompleted = false;
        _videoDoneCb = onFinished;
        _videoSkipReadyAt = Time.unscaledTime + VideoSkipGuardSec;
        if (!StartEditorVideo(local, ten, epic))
        {
            AbortDrawVideo();
            return false;
        }
        _videoWatchdogCo = StartCoroutine(CoVideoWatchdog());
        return true;
#elif UNITY_WECHATMINIGAME
        string url = VideoUrl(ten, epic);
        if (string.IsNullOrEmpty(url)) return false;

        AbortDrawVideo();
        _videoCompleted = false;
        _videoDoneCb = onFinished;
        _videoSkipReadyAt = Time.unscaledTime + VideoSkipGuardSec;

        // 微信 createVideo 的宽高用逻辑像素（与 wx.getWindowInfo().windowWidth/Height 同系），
        // 全屏铺满 + objectFit="contain" 自适应高度、保比例不裁切（如需铺满可改 "cover"）。
        float w = 720f, h = 1280f;
        try
        {
            var info = WX.GetWindowInfo();
            if (info != null)
            {
                if (info.windowWidth > 0) w = (float)info.windowWidth;
                if (info.windowHeight > 0) h = (float)info.windowHeight;
            }
        }
        catch (Exception e) { Debug.LogWarning("[SlimeFarmVideo] GetWindowInfo 失败，用默认尺寸: " + e.Message); }

        var opt = new CreateVideoOption
        {
            src = url,
            x = 0f,
            y = 0f,
            width = w,
            height = h,
            objectFit = "contain",
            controls = false,
            showProgress = false,
            showCenterPlayBtn = false,
            enableProgressGesture = false,
            enablePlayGesture = false,
            autoplay = true,
            loop = false,
            muted = false,
            underGameView = false,   // 视频层盖在游戏画布之上 = 全屏、无 UI
        };

        try
        {
            _wxVideo = WX.CreateVideo(opt);
            if (_wxVideo == null)
            {
                Debug.LogError("[SlimeFarmVideo] WX.CreateVideo 返回 null：" + url);
                AbortDrawVideo();
                return false;
            }
            _wxVideo.OnEnded(() => FinishDrawVideoOnce("OnEnded"));
            _wxVideo.OnError(_ => FinishDrawVideoOnce("OnError"));
            _videoWatchdogCo = StartCoroutine(CoVideoWatchdog());
            Debug.Log("[SlimeFarmVideo] 播放 " + (ten ? "10连" : "单抽") + (epic ? "史诗" : "普通") + "：" + url);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[SlimeFarmVideo] 播放异常：" + e);
            AbortDrawVideo();
            return false;
        }
#else
        return false;
#endif
    }

#if UNITY_EDITOR
    /// <summary>编辑器全屏播放：独立 Canvas（FullscreenFx 12000）+ 黑底 + 9:16 RawImage + VideoPlayer(RenderTexture)。
    /// 与 OpeningIntroOverlay 同构；播完 / 报错由 VideoPlayer 事件回调 FinishDrawVideoOnce。</summary>
    bool StartEditorVideo(string path, bool ten, bool epic)
    {
        try
        {
            var go = new GameObject("SlimeFarmDrawVideo_Editor", typeof(RectTransform));
            _editorVideoGo = go;
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.FullscreenFx);

            // 黑底铺满：contain 留边 + 挡点击穿透到农场按钮
            var bgGo = new GameObject("Black", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bgGo.transform.SetParent(go.transform, false);
            var bg = bgGo.GetComponent<Image>();
            bg.color = Color.black;
            bg.raycastTarget = true;
            StretchEditorRect(bg.rectTransform);

            var videoGo = new GameObject("Video", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(AspectRatioFitter));
            videoGo.transform.SetParent(go.transform, false);
            var raw = videoGo.GetComponent<RawImage>();
            raw.color = Color.white;
            raw.raycastTarget = false;
            UiLayoutStretch.ApplyFitWidthRawImage(raw.rectTransform, 9f / 16f);

            _editorVideoRt = new RenderTexture(720, 1280, 0, RenderTextureFormat.ARGB32);
            _editorVideoRt.Create();
            raw.texture = _editorVideoRt;

            var vp = go.AddComponent<UnityEngine.Video.VideoPlayer>();
            _editorVideoPlayer = vp;
            vp.playOnAwake = false;
            vp.renderMode = UnityEngine.Video.VideoRenderMode.RenderTexture;
            vp.targetTexture = _editorVideoRt;
            vp.source = UnityEngine.Video.VideoSource.Url;
            vp.url = new System.Uri(path).AbsoluteUri;
            vp.isLooping = false;
            vp.skipOnDrop = false;

            var audio = go.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            audio.volume = GameAudio.AudioEnabled ? 1f : 0f;
            audio.mute = !GameAudio.AudioEnabled;
            vp.controlledAudioTrackCount = 1;
            vp.audioOutputMode = UnityEngine.Video.VideoAudioOutputMode.AudioSource;
            vp.SetTargetAudioSource(0, audio);
            vp.prepareCompleted += _ =>
            {
                for (ushort i = 0; i < vp.audioTrackCount; i++)
                    vp.EnableAudioTrack(i, GameAudio.AudioEnabled);
            };

            vp.loopPointReached += _ => FinishDrawVideoOnce("编辑器 OnEnded");
            vp.errorReceived += (_, msg) => FinishDrawVideoOnce("编辑器 OnError: " + msg);
            vp.Prepare();
            vp.Play();
            Debug.Log("[SlimeFarmVideo] 编辑器播放 " + (ten ? "10连" : "单抽") + (epic ? "史诗" : "普通") + "：" + path);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[SlimeFarmVideo] 编辑器播放异常：" + e);
            return false;
        }
    }

    static void StretchEditorRect(RectTransform rt)
    {
        if (rt == null) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
#endif

    /// <summary>是否已过保护窗且本帧有点击 / 触摸按下（点击跳过视频）。</summary>
    bool VideoSkipClicked()
    {
        if (_videoCompleted || Time.unscaledTime < _videoSkipReadyAt) return false;
#if UNITY_EDITOR || UNITY_WECHATMINIGAME
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
        }
#endif
        return false;
    }

    IEnumerator CoVideoWatchdog()
    {
        float t = 0f;
        while (t < VideoWatchdogSec)
        {
            if (_videoCompleted) yield break;
            if (VideoSkipClicked())
            {
                FinishDrawVideoOnce("点击跳过");
                yield break;
            }
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!_videoCompleted) FinishDrawVideoOnce("超时兜底");
    }

    void FinishDrawVideoOnce(string reason)
    {
        if (_videoCompleted) return;
        _videoCompleted = true;
        var cb = _videoDoneCb;
        _videoDoneCb = null;
        AbortDrawVideo();
        Debug.Log("[SlimeFarmVideo] 收尾（" + reason + "）");
        try { cb?.Invoke(); }
        catch (Exception e) { Debug.LogError("[SlimeFarmVideo] 播放完成回调异常: " + e); }
    }

    /// <summary>销毁视频层 + 停看门狗（关窗 / 异常 / 播完调用；幂等）。</summary>
    void AbortDrawVideo()
    {
        if (_videoWatchdogCo != null) { StopCoroutine(_videoWatchdogCo); _videoWatchdogCo = null; }
        _videoDoneCb = null;        // 关窗/销毁后迟到的 OnEnded 不再触发发奖回调
        _videoCompleted = true;
#if UNITY_EDITOR
        if (_editorVideoPlayer != null)
        {
            try { _editorVideoPlayer.Stop(); } catch (Exception e) { Debug.LogWarning("[SlimeFarmVideo] Stop 异常: " + e.Message); }
            _editorVideoPlayer = null;
        }
        if (_editorVideoRt != null)
        {
            _editorVideoRt.Release();
            Destroy(_editorVideoRt);
            _editorVideoRt = null;
        }
        if (_editorVideoGo != null)
        {
            Destroy(_editorVideoGo);
            _editorVideoGo = null;
        }
#elif UNITY_WECHATMINIGAME
        if (_wxVideo != null)
        {
            try { _wxVideo.Destroy(); }
            catch (Exception e) { Debug.LogWarning("[SlimeFarmVideo] Destroy 异常: " + e.Message); }
            _wxVideo = null;
        }
#endif
    }
}
