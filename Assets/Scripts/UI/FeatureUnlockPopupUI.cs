using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 新功能开启独立弹窗（2026-12-15 主人拍板：「以后新功能开启都用这个图片，然后再下面加上开启的功能名称」，
/// 且「这个界面要是单独的，不要和其他界面变成一个界面」）。
///
/// 形态：独立 Canvas（Screen Space - Camera，UICanvasSetup.ApplyPopup，排序 UiSort.FeatureUnlockPopup），
/// 不挂在任何其他界面节点下；只画「新功能开启」图 + 图下方铭牌区里的功能名称，不接射线、不挡下层点击。
/// 用法：任意时机调 <see cref="Show"/>（返回横幅 RectTransform，需要引导时把它当锚点）；
/// 生命周期由调用方管理：界面关闭时调 <see cref="Hide"/>；同 owner 重复 Show 会先销毁旧窗再建。
/// 后续新功能需要引导：在对应模块自行触发引导（如 PetFeatureGuide），本类只负责展示，不承载引导逻辑。
/// </summary>
public static class FeatureUnlockPopupUI
{
    /// <summary>根节点名。</summary>
    public const string RootName = "FeatureUnlockPopupUI";

    /// <summary>底图：新功能开启.png（标题已画在图里，下方留空白铭牌写功能名）。换图只改这里。</summary>
    const string FrameRes = "UI/新功能开启/新功能开启";
    const float BannerWidth = 540f;
    /// <summary>缺图时按原图 700×375 的宽高比兜底，保证纯色底形状不乱。</summary>
    const float FallbackAspect = 375f / 700f;
    /// <summary>【2026-12-15】战斗结果界面的落点（逻辑坐标，中心锚）：720×1280 下位于确定按钮下方，底部留约 15px。</summary>
    public const float BattleResultPosY = -480f;
    /// <summary>默认落点 = 屏幕正中（城镇等其它场景的通用功能开启提示用）。</summary>
    const float DefaultPosY = 0f;

    /// <summary>图下方空白铭牌区的归一化锚点（按 700×375 原图量得：左右避开两侧菱形宝石，上下留出金边）。</summary>
    const float TextAreaMinX = 0.17f;
    const float TextAreaMaxX = 0.83f;
    const float TextAreaMinY = 0.115f;
    const float TextAreaMaxY = 0.385f;
    /// <summary>功能名字号：BestFit 上限/下限（长清单自动缩字/折行，绝不溢出铭牌区）。</summary>
    const int FontSize = 26;
    const int FontMinSize = 16;
    static readonly Color FallbackBgColor = new Color(0.10f, 0.10f, 0.13f, 0.94f);   // 缺图兜底纯色
    /// <summary>功能名颜色：浅紫铭牌上用深靛蓝，对比清晰。</summary>
    static readonly Color TextColor = new Color(0.23f, 0.16f, 0.45f, 1f);

    static GameObject _root;
    static Transform _owner;

    /// <summary>当前是否有弹窗在显示。</summary>
    public static bool IsShowing => _root != null;

    /// <summary>
    /// 弹出一条「新功能开启」独立窗。
    /// </summary>
    /// <param name="unlockText">开启的功能名称（文案真源 = FeatureUnlock.NewlyUnlockedText）。</param>
    /// <param name="owner">归属方（如战斗结果界面），<see cref="Hide"/> 时按它匹配，防误关别人的窗。</param>
    /// <param name="posY">纵向落点（逻辑坐标，中心锚，默认屏幕正中 <see cref="DefaultPosY"/>）。</param>
    /// <param name="autoHideSeconds">自动关闭秒数（&gt;0 才启用；城镇里的开启提示用，战斗结果界面传 0 = 跟着界面关）。</param>
    /// <returns>横幅 RectTransform（引导需要锚点时用）；空文案返回 null。</returns>
    public static RectTransform Show(string unlockText, Transform owner = null, float posY = DefaultPosY,
                                     float autoHideSeconds = 0f)
    {
        if (string.IsNullOrEmpty(unlockText)) return null;

        // 幂等：已有旧窗先销毁（同 owner 重入或换 owner 都只保留最新一条）
        Hide(null);

        var go = new GameObject(RootName, typeof(RectTransform), typeof(Canvas));
        // 【2026-12-15】先挂一个全屏透明 Dim（不接射线）再 ApplyPopup：
        // ApplyPopup 的通用适配会给「无背景画布 + 瘦屏」垫全屏黑底，Dim 命中背景层检测即跳过（照 TalentUI.BubbleCard 口径）；
        // 横幅节点等 ApplyPopup 之后才建，因此不会被通用竖屏重锚搬走（位置/尺寸全部在本类自管）。
        var dimGo = new GameObject("Dim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        dimGo.transform.SetParent(go.transform, false);
        var dimRt = (RectTransform)dimGo.transform;
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = dimRt.offsetMax = Vector2.zero;
        var dimImg = dimGo.GetComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0f);
        dimImg.raycastTarget = false;

        var canvas = go.GetComponent<Canvas>();
        // 统一适配出口（AGENTS.md §4.6）：ScreenSpaceCamera + 排序 + 根铺满
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.FeatureUnlockPopup);
        _root = go;
        _owner = owner;

        var frame = Resources.Load<Sprite>(FrameRes);
        float aspect = FallbackAspect;
        if (frame != null && frame.rect.width > 0f)
            aspect = frame.rect.height / frame.rect.width;
        float h = BannerWidth * aspect;

        var bannerGo = new GameObject("Banner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bannerGo.transform.SetParent(go.transform, false);
        var rt = (RectTransform)bannerGo.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(BannerWidth, h);
        rt.anchoredPosition = new Vector2(0f, posY);

        var bg = bannerGo.GetComponent<Image>();
        if (frame != null)
        {
            bg.sprite = frame;
            bg.type = Image.Type.Simple;
            bg.preserveAspect = true;
            bg.color = Color.white;
        }
        else
        {
            Debug.LogError("[FeatureUnlockPopupUI] 新功能框底图缺失：Resources/" + FrameRes +
                           ".png（应放在 Resources/UI/新功能开启/ 下），退回纯色底");
            bg.color = FallbackBgColor;   // 缺图兜底纯色，不静默
        }
        bg.raycastTarget = false;

        // 功能名称写进图下方预留的空白铭牌区（归一化锚点，换图只改上面几个比例）
        var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(bannerGo.transform, false);
        var txtRt = (RectTransform)txtGo.transform;
        txtRt.anchorMin = new Vector2(TextAreaMinX, TextAreaMinY);
        txtRt.anchorMax = new Vector2(TextAreaMaxX, TextAreaMaxY);
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        var txt = txtGo.GetComponent<Text>();
        txt.font = GameFonts.GetChinese();
        txt.fontSize = FontSize;
        txt.fontStyle = FontStyle.Normal;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = TextColor;
        txt.raycastTarget = false;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Truncate;
        txt.lineSpacing = 1.05f;
        txt.resizeTextForBestFit = true;
        txt.resizeTextMinSize = FontMinSize;
        txt.resizeTextMaxSize = FontSize;
        txt.text = unlockText;

        if (autoHideSeconds > 0f)
        {
            var ah = go.AddComponent<AutoHideDriver>();
            ah.Init(go, autoHideSeconds);
        }
        return rt;
    }

    /// <summary>独立 Canvas 自管倒计时：到点只关自己这一窗（若已被新窗顶掉则什么都不做）。</summary>
    class AutoHideDriver : MonoBehaviour
    {
        GameObject _self;
        float _left;

        public void Init(GameObject self, float seconds)
        {
            _self = self;
            _left = seconds;
        }

        void Update()
        {
            _left -= Time.unscaledDeltaTime;
            if (_left > 0f) return;
            if (_root == _self) Hide(null);
        }
    }

    /// <summary>关闭弹窗。<paramref name="owner"/> 为 null = 无条件关；否则只在当前窗归属该 owner 时才关。</summary>
    public static void Hide(Transform owner = null)
    {
        if (_root == null)
        {
            _owner = null;
            return;
        }
        if (owner != null && _owner != owner) return;
        _root.SetActive(false);   // 先灭掉，Destroy 延迟到帧末，防同一帧新旧两窗同时可见
        Object.Destroy(_root);
        _root = null;
        _owner = null;
    }
}
