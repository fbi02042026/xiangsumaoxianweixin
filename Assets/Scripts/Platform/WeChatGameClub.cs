using UnityEngine;
#if UNITY_WECHATMINIGAME
using WeChatWASM;
#endif

/// <summary>
/// 【2026-11-27 主人拍板「③加游戏圈」】微信游戏圈入口桥（官方玩家社区，合规替代 QQ 群导流）。
///
/// 口径：
/// - 游戏圈 = 微信官方玩家社区（wx.createGameClubButton），基础库 2.0.3+ 原生支持，
///   **不需要在 MP 后台单独申请开通**；官方鼓励接入，圈内容管理在 MP 后台「能力地图 → 游戏圈」。
/// - 原生按钮（非 Unity UI）：挂在画面最上层，坐标是**屏幕 CSS 像素、左上角原点**，
///   不会跟随 Unity 布局 —— 由调用方给一个 RectTransform 锚点，本类每次换算重建。
///   （采用「销毁重建」而非缓存实例：弹窗每次打开重算坐标，规避旧实例漂移与回调悬挂。）
/// - 仅 UNITY_WECHATMINIGAME 生效；其它平台 Available=false，调用方不应显示入口。
/// - 创建失败（基础库 &lt; 2.0.3 / 客户端不支持）官方返回 undefined → 本类收到 null 时 LogError 不静默。
///
/// 用法（SettingsPopupUI）：弹窗 Open 后下一帧 ShowAt(锚点)，Close/OnDestroy 时 Hide()。
/// </summary>
public static class WeChatGameClub
{
    /// <summary>是否处于微信小游戏运行时（编译期宏，非微信构建恒 false）。</summary>
    public static bool Available
    {
        get
        {
#if UNITY_WECHATMINIGAME
            return true;
#else
            return false;
#endif
        }
    }

#if UNITY_WECHATMINIGAME
    /// <summary>当前存活的原生游戏圈按钮（单实例；Hide/重建前先销毁旧的）。</summary>
    static WXGameClubButton _btn;
#endif

    /// <summary>
    /// 在 anchor（Unity RectTransform）覆盖的屏幕位置重建一个原生游戏圈按钮。
    /// 弹窗布局刚激活时 Canvas 布局未跑完，调用方应在下一帧再调本方法。
    /// </summary>
    public static void ShowAt(RectTransform anchor)
    {
#if UNITY_WECHATMINIGAME
        if (anchor == null)
        {
            Debug.LogError("[WeChatGameClub] ShowAt 的锚点为空，游戏圈入口不建");
            return;
        }
        DestroyButton();

        // Unity 屏幕物理像素（左下原点）→ 微信 CSS 像素（左上原点）
        var cam = UICanvasSetup.ResolveUiCamera();
        var corners = new Vector3[4];
        anchor.GetWorldCorners(corners);
        Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);

        // 【2026-12-16 修·主人报「GetSystemInfoSync 返回 null，无法换算游戏圈按钮坐标」】
        // 根因：wx.getSystemInfoSync 在新版基础库已废弃，客户端可能返回 undefined → SDK 反序列化成 null；
        // 旧代码直接 return，原生按钮整块消失。官方替代是 wx.getWindowInfo —— SDK 自带 JS 适配层
        //（ad.js / screen-adapter.js）同样走「getWindowInfo 优先、旧接口兜底」，这里对齐同一口径。
        // 两条路都取不到时退回 Screen 尺寸按 1:1 换算：坐标可能有偏差，但入口不会整个消失。
        float cssW = 0f, cssH = 0f;
        try
        {
            var win = WX.GetWindowInfo();   // 需基础库 2.25.3+
            if (win != null) { cssW = (float)win.windowWidth; cssH = (float)win.windowHeight; }
        }
        catch (System.Exception) { /* 低版本基础库无 getWindowInfo，转下一条 */ }
        if (cssW <= 0f || cssH <= 0f)
        {
            try
            {
                var sys = WX.GetSystemInfoSync();
                if (sys != null) { cssW = (float)sys.windowWidth; cssH = (float)sys.windowHeight; }
            }
            catch (System.Exception) { /* 两个接口都不可用，走下面的 Screen 兜底 */ }
        }
        if (cssW <= 0f || cssH <= 0f)
        {
            cssW = Screen.width;
            cssH = Screen.height;
            Debug.LogWarning("[WeChatGameClub] 取不到微信窗口信息，按 Screen 尺寸 1:1 换算游戏圈按钮坐标");
        }
        // 窗口尺寸 / Unity 屏幕像素 —— 都用 CSS 像素口径，显式 float 避免 double 运算（CS0266）。
        float sx = cssW / Mathf.Max(1, Screen.width);
        float sy = cssH / Mathf.Max(1, Screen.height);
        // 【2026-12-30 主人报「设置界面游戏圈没居中、要往右一些」】
        // 锚点宽 240（逻辑像素），而原生 text 按钮实际只显示「游戏圈」三字（fontSize 20，
        // 约 60 CSS px）；部分基础库 textAlign=center 未把文字推到 240 宽框中心，
        // 按钮左边缘落在屏幕中线左侧，视觉明显偏左。改为在 CSS 像素空间直接按文字宽度居中：
        // 用锚点中心 x 对齐屏幕中线，按钮左边缘 = 中线 - 文字半宽 + 内边距补偿。
        const float ClubTextWidthCss = 72f;
        const float ClubHorizontalNudgeCss = 6f;
        float centerX = (bl.x + tr.x) * 0.5f * sx;
        float left = centerX - ClubTextWidthCss * 0.5f + ClubHorizontalNudgeCss;
        float width = ClubTextWidthCss;
        float height = Mathf.Max(28f, (tr.y - bl.y) * sy);
        float top = cssH - tr.y * sy;   // 顶边向下偏移（左上原点）

        _btn = WX.CreateGameClubButton(new WXCreateGameClubButtonParam
        {
            type = GameClubButtonType.text,
            text = "游戏圈",
            // 【2026-12-29 主人拍板】只要「游戏圈」三个字，不要蓝色底框：透明背景 + 无边框，
            // 字色沿用金黄、水平居中，与设置弹窗文字对齐。
            style = new GameClubButtonStyle
            {
                left = (int)left,
                top = (int)top,
                width = (int)width,
                height = (int)height,
                backgroundColor = "#00000000",
                borderColor = "#00000000",
                borderWidth = 0,
                borderRadius = 0,
                color = "#ffe66e",
                fontSize = 20,
                textAlign = GameClubButtonTextAlign.center,
                lineHeight = (int)height,
            },
        });
        if (_btn == null)
        {
            Debug.LogError("[WeChatGameClub] CreateGameClubButton 返回 null（基础库 < 2.0.3 或客户端不支持），游戏圈入口没建出来");
            return;
        }
        _btn.Show();
#endif
    }

    /// <summary>收起并销毁当前按钮（弹窗关闭 / 场景切换时必须调，防原生按钮残留在画面上）。</summary>
    public static void Hide()
    {
#if UNITY_WECHATMINIGAME
        DestroyButton();
#endif
    }

#if UNITY_WECHATMINIGAME
    static void DestroyButton()
    {
        if (_btn == null) return;
        try
        {
            _btn.Hide();
            _btn.Destroy();
        }
        catch (System.Exception e)
        {
            // 官方按钮回调时机不可控，销毁异常只记录不再抛（按钮生命周期由微信侧持有）
            Debug.LogError("[WeChatGameClub] 销毁游戏圈按钮异常: " + e);
        }
        _btn = null;
    }
#endif
}
