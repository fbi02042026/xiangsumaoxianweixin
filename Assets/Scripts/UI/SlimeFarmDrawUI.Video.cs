using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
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
/// <para>托管：4 段 mp4 放 UOS CDN 桶（与首包 / 流式资源同桶同域名 <c>a.unity.cn</c>，不新增 CDN、不分散充值），
/// 微信后台 <c>request</c> 与 <c>downloadFile</c> 合法域名均须加齐 4 条 UOS 域名（<c>a.unity.cn</c> /
/// <c>a.unity3dcloud.cn</c> / <c>a2.unity3dcloud.cn</c> / <c>a3.unity3dcloud.cn</c>，见 Docs/UOS_CDN上传操作_待办任务清单_2026-12-23.md S5）。</para>
/// <para>降级：非微信构建或视频文件名未配置（空）时 <see cref="TryPlayDrawVideo"/> 返回 false，
/// 调用方回退到原「压扁史莱姆」流程，不影响编辑器调试与视频未到位前的可玩性。</para>
/// </summary>
public partial class SlimeFarmDrawUI
{
    // ── UOS CDN 根路径（桶 xiangsumaoxian / Badge v1，见 Docs/UOS_CDN上传操作_待办任务清单_2026-12-23.md）──
    const string UosVideoRoot = "https://a.unity.cn/client_api/v1/buckets/3ca89a04-adee-40c6-8667-e40fce30695c/release_by_badge/v1/content/";

    // ── 4 段视频相对路径（上传到 UOS 桶后填入，格式如 "CUS/video/draw_single_normal.mp4"）──
    // 留空 = 视频尚未到位，自动降级回原压扁流程；4 段齐备后自动切全屏视频。
    const string FileSingleNormal = "";
    const string FileSingleEpic = "";
    const string FileTenNormal = "";
    const string FileTenEpic = "";

    // 视频兜底超时（秒）：防 OnEnded / OnError 因网络或系统策略迟迟不触发把流程卡死。
    const float VideoWatchdogSec = 60f;

#if UNITY_WECHATMINIGAME
    WXVideo _wxVideo;
#endif
    Coroutine _videoWatchdogCo;
    Action _videoDoneCb;
    bool _videoCompleted;

    /// <summary>本场奖励是否含「史诗」档（Tier≥2：史诗道具 Tier2 / 传说装备 Tier3；稀有 Tier1 归普通）。</summary>
    public static bool HasEpicPrizes(List<TownDrawPrize> prizes)
    {
        if (prizes == null) return false;
        for (int i = 0; i < prizes.Count; i++)
            if (prizes[i] != null && prizes[i].Tier >= 2) return true;
        return false;
    }

    static string VideoUrl(bool ten, bool epic)
    {
        string f = ten ? (epic ? FileTenEpic : FileTenNormal) : (epic ? FileSingleEpic : FileSingleNormal);
        return string.IsNullOrEmpty(f) ? null : UosVideoRoot + f;
    }

    /// <summary>当前这场是否具备播视频条件（微信端 + 对应 URL 已配置）。</summary>
    public static bool DrawVideoReady(bool ten, bool epic)
    {
#if UNITY_WECHATMINIGAME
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
#if UNITY_WECHATMINIGAME
        string url = VideoUrl(ten, epic);
        if (string.IsNullOrEmpty(url)) return false;

        AbortDrawVideo();
        _videoCompleted = false;
        _videoDoneCb = onFinished;

        // 微信 createVideo 的宽高用逻辑像素（与 wx.getWindowInfo().windowWidth/Height 同系），
        // 全屏铺满 + objectFit="contain" 自适应高度、保比例不裁切（如需铺满可改 "cover"）。
        float w = 720f, h = 1280f;
        try
        {
            var info = WX.GetWindowInfo();
            if (info != null)
            {
                if (info.windowWidth > 0f) w = info.windowWidth;
                if (info.windowHeight > 0f) h = info.windowHeight;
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

    IEnumerator CoVideoWatchdog()
    {
        float t = 0f;
        while (t < VideoWatchdogSec)
        {
            if (_videoCompleted) yield break;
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
#if UNITY_WECHATMINIGAME
        if (_wxVideo != null)
        {
            try { _wxVideo.Destroy(); }
            catch (Exception e) { Debug.LogWarning("[SlimeFarmVideo] Destroy 异常: " + e.Message); }
            _wxVideo = null;
        }
#endif
    }
}
