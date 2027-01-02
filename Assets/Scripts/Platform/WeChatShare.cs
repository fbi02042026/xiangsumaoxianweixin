using System;
using System.Runtime.InteropServices;
using AOT;
using UnityEngine;

/// <summary>
/// 【2026-11-02 主人拍板「接上你说的那个没做的功能」】微信小游戏转发桥（C# 门面 → jslib → 微信官方 wx 接口）。
///
/// 这是「分享拉新」里**唯一零合规风险**的那一条：玩家自己从右上角菜单转发，项目不给任何奖励，
/// 不构成运营规范 2.5.1 的「利益诱导分享」。分享得钻那套已于同日整体下线（见 ShareService 类头）。
///
/// 设计（照 <see cref="WeChatAd"/> 同款桥接模式）：
/// · 仅 <c>UNITY_WECHATMINIGAME</c> 构建内走真实调用；编辑器/安卓构建 Available=false，调用直接返回。
/// · 启动时 <see cref="WeChatShareBootstrap"/> 自动 SetupShareMenu 一次（幂等），玩家右上角「...」→ 转发
///   出去的卡片带自定义标题 + 5:4 封面 + query 归因参数。
/// · 封面：优先取 <see cref="CoverResPath"/>（主人 2026-11-02 给的 5:4 宣传图 980×785）→ 降采样 500×400
///   → EncodeToJPG → jslib 写进 wx.env.USER_DATA_PATH → 该路径当 imageUrl。
///   取不到才退回 <see cref="ShareService.ShareImageResPath"/>（竖图 940×1672）居中裁 5:4 兜底。
///   任一步失败只 LogError，退化为「不传图」（微信用小游戏默认图），不阻塞启动。
/// · 主动转发 <see cref="Share"/> 备着（将来若要加「分享给好友」按钮走它），当前无入口。
///
/// 【口径】wx.shareAppMessage 的 success 只代表「调起了转发界面」——微信 2021 年后取消了「是否真的发出去」
/// 的判定，所以本类**只回传调起成败**，不做也不该做「分享成功发奖」。
/// </summary>
public static class WeChatShare
{
    /// <summary>是否处于微信小游戏运行时（编译期宏，非微信构建恒 false）。</summary>
    public static bool Available
    {
        get
        {
#if UNITY_WECHATMINIGAME && !UNITY_EDITOR
            return true;
#else
            return false;
#endif
        }
    }

    /// <summary>转发归因参数（只用于统计来源，不发奖、不判定成功）。</summary>
    public const string DefaultQuery = "from=menu";

    /// <summary>
    /// 转发封面（5:4，主人 2026-11-02 提供的宣传图 980×785）。
    /// 微信转发卡片按 5:4 显示，用这张**不用裁**，只做降采样；取不到才退回竖图裁剪兜底。
    /// </summary>
    public const string CoverResPath = "UI/Art/分享/分享封面5x4";

    /// <summary>
    /// 打开右上角菜单转发 + 设置卡片内容（幂等：重复调只更新标题/query）。
    /// title 建议直接传 <see cref="ShareService.ShareText"/>（单一出处，文案不带任何奖励字样）。
    /// </summary>
    public static void SetupShareMenu(string title, string query)
    {
        if (!Available) return;
#if UNITY_WECHATMINIGAME
        try
        {
            PrepareCoverOnce();
            if (WXShareSetupMenu(title ?? "", query ?? "") == 0)
                Debug.LogError("[WeChatShare] 转发菜单设置失败（jslib 返回 0，看控制台 console.error）");
        }
        catch (Exception e)
        {
            Debug.LogError("[WeChatShare] 设置转发菜单异常: " + e);
        }
#endif
    }

    /// <summary>
    /// 主动拉起转发（有按钮入口时才用；当前项目无入口）。
    /// onDone(true) 只代表「转发界面调起成功」，不代表玩家发出去了。
    /// </summary>
    public static void Share(Action<bool> onDone)
    {
        if (!Available)
        {
            onDone?.Invoke(false);
            return;
        }
#if UNITY_WECHATMINIGAME
        try
        {
            _pending = onDone;
            IntPtr cb = Marshal.GetFunctionPointerForDelegate((Action<int>)OnShareDone);
            WXShareAppMessage(cb);
        }
        catch (Exception e)
        {
            Debug.LogError("[WeChatShare] 主动转发异常: " + e);
            _pending = null;
            onDone?.Invoke(false);
        }
#endif
    }

#if UNITY_WECHATMINIGAME
    [DllImport("__Internal")]
    private static extern int WXShareSetupMenu(string title, string query);

    [DllImport("__Internal")]
    private static extern int WXShareSetCover(IntPtr data, int length);

    [DllImport("__Internal")]
    private static extern void WXShareAppMessage(IntPtr onDone);

    [MonoPInvokeCallback(typeof(Action<int>))]
    private static void OnShareDone(int ok)
    {
        var cb = _pending;
        _pending = null;
        try { cb?.Invoke(ok == 1); }
        catch (Exception e) { Debug.LogError("[WeChatShare] 转发回调异常: " + e); }
    }

    [NonSerialized]
    private static Action<bool> _pending;

    static bool _coverDone;
    static bool _coverRunning;

    /// <summary>
    /// 封面只准备成功一次（每次启动写一次沙箱文件）。
    /// 封面图被 UOS AutoStreaming 标为 onDemandDownload：首次 Resources.Load 拿到的是 32×26 ASTC 占位图，
    /// 真图异步下载后才替换进去；因此放到协程里轮询真图就绪再编码，写进沙箱后 jslib 下次转发自动带上。
    /// </summary>
    static void PrepareCoverOnce()
    {
        if (_coverDone || _coverRunning) return;
        _coverRunning = true;
        var go = new GameObject("WeChatShareCoverRunner");
        go.hideFlags = HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<CoverRunner>();
    }

    sealed class CoverRunner : MonoBehaviour
    {
        System.Collections.IEnumerator Start()
        {
            try
            {
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    if (attempt > 0) yield return new WaitForSecondsRealtime(0.5f);
                    if (!TryBuildAndWriteCover(out bool retryLater))
                    {
                        if (retryLater) continue;
                        break;
                    }
                    break;
                }
            }
            finally
            {
                _coverRunning = false;
                UnityEngine.Object.Destroy(gameObject);
            }
        }

        bool TryBuildAndWriteCover(out bool retryLater)
        {
            retryLater = false;

            // 【2026-11-02】优先用主人给的 5:4 宣传图，取不到退回竖图裁剪兜底
            var tex = Resources.Load<Texture2D>(CoverResPath);
            if (tex == null)
                tex = Resources.Load<Texture2D>(ShareService.ShareImageResPath);
            if (tex == null)
            {
                Debug.LogWarning("[WeChatShare] 转发封面一张都取不到，转发卡片将用微信默认图");
                return false;
            }

            // AutoStreaming 占位图最长边 32：等真图流式替换进来再编码，避免糊图/压缩格式问题
            if (tex.width <= 32 || tex.height <= 32)
            {
                retryLater = true;
                return false;
            }

            byte[] jpg;
            try
            {
                jpg = BuildFiveByFourJpg(tex);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WeChatShare] 封面裁成 5:4 / 编码失败，转发卡片将用微信默认图：" + e.Message);
                return false;
            }
            if (jpg == null || jpg.Length == 0)
            {
                Debug.LogWarning("[WeChatShare] 封面编码结果为空，转发卡片将用微信默认图");
                return false;
            }

            IntPtr ptr = Marshal.AllocHGlobal(jpg.Length);
            try
            {
                Marshal.Copy(jpg, 0, ptr, jpg.Length);
                if (WXShareSetCover(ptr, jpg.Length) == 0)
                {
                    Debug.LogWarning("[WeChatShare] 封面写微信沙箱失败，转发卡片将用微信默认图");
                    return false;
                }
                _coverDone = true;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WeChatShare] 封面传给 jslib 失败: " + e.Message);
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }

    /// <summary>
    /// 居中裁成 5:4 再编码 JPG（500×400）。
    /// 用 GPU Blit 缩放进非压缩 RenderTexture 再 ReadPixels，不直接 GetPixels 源图：
    /// 源图在 WebGL 是 ASTC_6x6（textureFormat 50）压缩格式，GetPixels 读压缩块会抛
    /// "writing outside the target buffer bounds"，与 meta isReadable 无关。
    /// </summary>
    static byte[] BuildFiveByFourJpg(Texture2D src)
    {
        int w = src.width;
        int h = Mathf.RoundToInt(w * 4f / 5f);   // 以宽为基准算高
        if (h > src.height)                       // 图太矮 → 改以高为基准算宽
        {
            h = src.height;
            w = Mathf.RoundToInt(h * 5f / 4f);
        }
        float x0 = Mathf.Max(0, (src.width - w) / 2) / (float)src.width;
        float y0 = Mathf.Max(0, (src.height - h) / 2) / (float)src.height;

        int outW = CoverTargetWidth;
        int outH = Mathf.RoundToInt(CoverTargetWidth * 4f / 5f);

        RenderTexture prev = RenderTexture.active;
        RenderTexture rt = RenderTexture.GetTemporary(outW, outH, 0, RenderTextureFormat.ARGB32);
        var outTex = new Texture2D(outW, outH, TextureFormat.RGB24, false);
        try
        {
            Graphics.Blit(src, rt, new Vector2(w / (float)src.width, h / (float)src.height), new Vector2(x0, y0));
            RenderTexture.active = rt;
            outTex.ReadPixels(new Rect(0, 0, outW, outH), 0, 0);
            outTex.Apply();
            return outTex.EncodeToJPG(85);
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(outTex);
        }
    }

    /// <summary>转发封面目标宽度（5:4 → 500×400，微信官方示例尺寸）。</summary>
    const int CoverTargetWidth = 500;
#endif
}

/// <summary>
/// 转发桥启动接线（2026-11-02）：游戏起来就把右上角菜单转发打开、卡片内容设好。
/// 用 <c>RuntimeInitializeOnLoadMethod</c> 而不是塞进某个界面 —— 与登录/主城/战斗场景解耦，
/// 玩家在任何界面点右上角转发都能拿到同一张卡片。幂等，重复调用无副作用。
/// </summary>
public static class WeChatShareBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (!WeChatShare.Available) return;
        // 文案单一出处 = ShareService.ShareText（改文案只改那一处；该文案不含任何奖励字样，合规）
        WeChatShare.SetupShareMenu(ShareService.ShareText, WeChatShare.DefaultQuery);
    }
}
