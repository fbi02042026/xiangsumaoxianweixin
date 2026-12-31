using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 新功能开启独立弹窗（2026-12-15 主人拍板：「以后新功能开启都用这个图片，然后再下面加上开启的功能名称」，
/// 且「这个界面要是单独的，不要和其他界面变成一个界面」）。
///
/// 形态：独立 Canvas（Screen Space - Camera，UICanvasSetup.ApplyPopup，排序 UiSort.FeatureUnlockPopup），
/// 不挂在任何其他界面节点下；半透明暗幕 + 居中「新功能开启」图 + 图下方铭牌区里的功能名称，
/// 【2026-12-28】以独立模态弹窗盖在结算/奖励页之上，不再贴在奖励页下方；
/// 暗幕吃射线并自带点击关闭：点任意处关掉本窗后，才能操作下面的界面。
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
    /// <summary>横幅宽（逻辑像素）。
    /// 【2026-12-31 主人「有点小」】540 → 620：瘦屏逻辑宽恒 720，原 540 只占 75% 偏小；
    /// 620/720 ≈ 86%，左右各留约 50 安全边，按原图 700×370 比例自动等比拉高（h = 620 × 370/700 ≈ 328），
    /// 铭牌区归一化锚点（TextAreaMin/Max）不动，换图只改本值。</summary>
    const float BannerWidth = 620f;
    /// <summary>缺图时按原图 700×370（2026-12-27 主人换用裁切版）的宽高比兜底，保证纯色底形状不乱。</summary>
    const float FallbackAspect = 370f / 700f;
    /// <summary>【2026-12-28】独立弹窗居中：不再用 BattleResultPosY 贴在奖励页下方。</summary>
    public const float BattleResultPosY = 0f;
    /// <summary>默认落点 = 屏幕正中（城镇等其它场景的通用功能开启提示用）。</summary>
    const float DefaultPosY = 0f;

    /// <summary>图下方空白铭牌区的归一化锚点（按 700×370 裁切版原图量得：左右收进内层蓝条、避开两侧菱形宝石，上下留出亮边）。</summary>
    const float TextAreaMinX = 0.205f;
    const float TextAreaMaxX = 0.795f;
    const float TextAreaMinY = 0.135f;
    const float TextAreaMaxY = 0.365f;
    /// <summary>功能名字号：BestFit 上限/下限（长清单自动缩字/折行，绝不溢出铭牌区）。</summary>
    const int FontSize = 26;
    const int FontMinSize = 16;
    static readonly Color FallbackBgColor = new Color(0.10f, 0.10f, 0.13f, 0.94f);   // 缺图兜底纯色
    /// <summary>功能名颜色（2026-12-27）：黄白（暖金白），在浅紫蓝铭牌上醒目，与上方金色标题呼应。</summary>
    static readonly Color TextColor = new Color(1f, 0.95f, 0.68f, 1f);
    /// <summary>描边色（2026-12-27）：深紫褐，衬黄白字；四向描边距离（逻辑像素）。</summary>
    static readonly Color OutlineColor = new Color(0.22f, 0.10f, 0.30f, 1f);
    const float OutlineDistance = 2f;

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
        // 全屏半透明暗幕（2026-12-28：独立模态弹窗，压住结算/奖励页并吃掉下层点击）；
        // 【2026-12-28 主人「点击任意关了第一个界面才能操作下面的界面」】暗幕自带 Button：
        // 点任意处只 Hide 本窗（不碰下层结算页），本窗销毁后下面界面才恢复可操作 —— 真·模态一步。
        // 先挂再 ApplyPopup：ApplyPopup 的通用适配会给「无背景画布 + 瘦屏」垫全屏黑底，
        // Dim 命中背景层检测即跳过（照 TalentUI.BubbleCard 口径）；GraphicRaycaster 由 ApplyPopup 统一挂。
        // 横幅节点等 ApplyPopup 之后才建，因此不会被通用竖屏重锚搬走（位置/尺寸全部在本类自管）。
        var dimGo = new GameObject("Dim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
                                   typeof(Button));
        dimGo.transform.SetParent(go.transform, false);
        var dimRt = (RectTransform)dimGo.transform;
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = dimRt.offsetMax = Vector2.zero;
        var dimImg = dimGo.GetComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.62f);
        dimImg.raycastTarget = true;
        var dimBtn = dimGo.GetComponent<Button>();
        dimBtn.transition = Selectable.Transition.None;   // 纯关闭热区，不做按压反馈
        dimBtn.onClick.AddListener(() => Hide(null));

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
        txt.fontStyle = FontStyle.Bold;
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

        // 【2026-12-27】黄白粗字 + 深紫褐描边，浅色蓝条上也醒目
        var outline = txtGo.AddComponent<Outline>();
        outline.effectColor = OutlineColor;
        outline.effectDistance = new Vector2(OutlineDistance, -OutlineDistance);
        outline.useGraphicAlpha = true;

        // 【2026-12-27 主人「有没有那种展开的然后下面的字再出现」】走「展开式」：
        // 横幅从中间向两边展开（轻过冲）→ 展开大半后下方蓝条里的功能名再弹出。不改其它节点布局。
        var cg = bannerGo.AddComponent<CanvasGroup>();
        cg.alpha = 1f;
        cg.blocksRaycasts = false;
        cg.interactable = false;
        var txtCg = txtGo.AddComponent<CanvasGroup>();
        txtCg.alpha = 0f;
        txtCg.blocksRaycasts = false;
        txtCg.interactable = false;
        var pop = bannerGo.AddComponent<FeatureEntranceDriver>();
        pop.Init(rt, cg, txtRt, txtCg, posY);

        if (autoHideSeconds > 0f)
        {
            var ah = go.AddComponent<AutoHideDriver>();
            ah.Init(go, autoHideSeconds);
        }
        return rt;
    }

    // ── 入场动效参数（2026-12-27 · 展开式：先展开横幅、字后出现；2026-12-28 拉长时长让动效看得清）──
    const float UnfoldStartX = 0.05f;      // 横幅展开起始横向缩放（压成一条缝）
    const float UnfoldStartY = 0.72f;      // 横幅展开起始纵向缩放（略扁，展开时纵向也撑开）
    const float UnfoldDuration = 0.42f;    // 横幅展开时长（EaseOutBack 轻过冲；原 0.26 太快易错过）
    const float UnfoldOvershoot = 1.6f;    // 展开过冲量（越大回弹越明显）
    const float TextDelay = 0.34f;         // 字出现延迟：等横幅展开大半再冒出来（原 0.20）
    const float TextPopDuration = 0.32f;   // 字出场时长（0.55→1 过冲缩放 + 快速淡入；原 0.24）
    const float TextStartScale = 0.55f;    // 字起始缩放
    const float TextOvershoot = 2.0f;      // 字弹出过冲量
    /// <summary>帧步长封顶（同 BattleResultScreen.Dt）：切后台回来首帧 unscaledDeltaTime 可能数秒，防一步跳到终态。</summary>
    static float PopDt() => Mathf.Min(Time.unscaledDeltaTime, 0.05f);

    /// <summary>ease-out-back 缓动：中段越过 1 再回来（展开/弹出的小过冲）。</summary>
    static float EaseOutBack(float u, float c1)
    {
        float c3 = c1 + 1f;
        float p = u - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    /// <summary>
    /// 横幅入场动效（展开式）：
    /// ① 横幅从中间向左右展开（scaleX 0.05→1 轻过冲，scaleY 0.72→1，同步淡入）；
    /// ② 延迟 0.20s 后，下方蓝条里的功能名从 0.55→1 过冲缩放出场 + 淡入。
    /// 只动横幅/文字自身的 localScale 与 CanvasGroup.alpha，结束必回基准值（scale 1 / alpha 1）。
    /// </summary>
    class FeatureEntranceDriver : MonoBehaviour
    {
        RectTransform _rt;
        CanvasGroup _cg;
        RectTransform _txtRt;
        CanvasGroup _txtCg;
        Vector2 _basePos;
        float _t;
        const float TotalDuration = TextDelay + TextPopDuration;

        public void Init(RectTransform rt, CanvasGroup cg, RectTransform txtRt, CanvasGroup txtCg, float baseY)
        {
            _rt = rt;
            _cg = cg;
            _txtRt = txtRt;
            _txtCg = txtCg;
            _basePos = new Vector2(0f, baseY);
            _t = 0f;
            Apply(0f);
            Debug.Log("[FeatureUnlockPopupUI] 展开式入场动效启动（展开 " + UnfoldDuration +
                      "s → 延迟 " + TextDelay + "s 文字弹出 " + TextPopDuration + "s）");
        }

        void Update()
        {
            _t += PopDt();
            if (_t >= TotalDuration) { Settle(); return; }
            Apply(_t);
        }

        void Apply(float t)
        {
            // ① 横幅展开段（结束后保持基准）
            if (t < UnfoldDuration)
            {
                float u = UnfoldDuration <= 0f ? 1f : Mathf.Clamp01(t / UnfoldDuration);
                float e = EaseOutBack(u, UnfoldOvershoot);
                float sx = Mathf.Max(0.02f, Mathf.LerpUnclamped(UnfoldStartX, 1f, e));
                float sy = Mathf.LerpUnclamped(UnfoldStartY, 1f, e);
                _rt.localScale = new Vector3(sx, sy, 1f);
                _cg.alpha = Mathf.Clamp01(u * 4f);   // 前 25% 内淡入，避免展开中途还是全透明
            }
            else
            {
                _rt.localScale = Vector3.one;
                _cg.alpha = 1f;
            }

            // ② 字出场段：横幅展开大半后才开始
            if (t < TextDelay)
            {
                _txtRt.localScale = Vector3.one * TextStartScale;
                _txtCg.alpha = 0f;
                return;
            }
            float k = Mathf.Clamp01((t - TextDelay) / TextPopDuration);
            float e2 = EaseOutBack(k, TextOvershoot);
            _txtRt.localScale = Vector3.one * Mathf.Max(0.01f, Mathf.LerpUnclamped(TextStartScale, 1f, e2));
            _txtCg.alpha = Mathf.Clamp01(k * 3f);    // 前 1/3 段快速淡入，后段只做缩放回弹
        }

        void Settle()
        {
            _rt.localScale = Vector3.one;
            _rt.anchoredPosition = _basePos;
            _rt.localRotation = Quaternion.identity;
            _cg.alpha = 1f;
            _txtRt.localScale = Vector3.one;
            _txtCg.alpha = 1f;
            enabled = false;
        }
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
