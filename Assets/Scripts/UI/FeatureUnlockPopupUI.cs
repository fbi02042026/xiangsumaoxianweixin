using System.Collections.Generic;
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
    /// 铭牌区归一化锚点（TextAreaMin/Max）不动，换图只改本值。
    /// 【2026-12-31 主人又「还是有点小」】620 → 690（720 逻辑宽左右各留 15）：放大到几乎满屏宽，
    /// 同步把字号 26 → 34（min 16 → 20）。</summary>
    const float BannerWidth = 690f;
    /// <summary>缺图时按原图 700×370（2026-12-27 主人换用裁切版）的宽高比兜底，保证纯色底形状不乱。</summary>
    const float FallbackAspect = 370f / 700f;
    /// <summary>【2026-12-28】独立弹窗居中：不再用 BattleResultPosY 贴在奖励页下方。</summary>
    public const float BattleResultPosY = 0f;
    /// <summary>默认落点（城镇等其它场景的通用功能开启提示用）。
    /// 【2026-12-31 主人「这个界面往上点」】0 → 80：从屏幕正中整体上移一点。</summary>
    const float DefaultPosY = 80f;

    /// <summary>图下方空白铭牌区的归一化锚点（按 700×370 裁切版原图量得：左右收进内层蓝条、避开两侧菱形宝石，上下留出亮边）。</summary>
    const float TextAreaMinX = 0.205f;
    const float TextAreaMaxX = 0.795f;
    const float TextAreaMinY = 0.135f;
    const float TextAreaMaxY = 0.365f;
    /// <summary>功能名字号：BestFit 上限/下限（长清单自动缩字/折行，绝不溢出铭牌区）。
    /// 【2026-12-31 横幅放大到 690 同步字放大】26 → 34、16 → 20。</summary>
    const int FontSize = 34;
    const int FontMinSize = 20;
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
        Hide(null, false);   // 替换旧窗不算「玩家关窗」，不触发 TownFeatureUnlockDriver 的关闭回调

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

        // 【2027-01-01 主人「加点背景特效 那个旋转的光芒 四散的粒子 改成对应的颜色」】
        // 必须在 Banner 之前建：sibling 落在 Dim 之后、Banner 之前 → 特效永远渲染在弹窗图背后（不挡字、不挡点击）
        BuildBackgroundFx(go.transform, posY, h);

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

    // ═══════════════════════════════════════════════════════════════════════
    // 背景特效（2027-01-01 主人「加点背景特效 那个旋转的光芒 四散的粒子 改成对应的颜色」）
    // 素材一律复用项目现有 VFX 贴图（Resources/VFX/Skills/_Deps/Textures，与 RewardPopup 十连同源），
    // 不新造图、不改 .meta、不碰 prefab；全部 UI RawImage（raycastTarget=false）插在 Banner 之下渲染。
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>特效贴图真源目录（Default 纹理，RawImage 直接贴，不经 Sprite）。</summary>
    const string FxTexRoot = "VFX/Skills/_Deps/Textures/";
    /// <summary>光芒射线贴图：lightray2（1024×1024，水平光束，右端亮头 + 大光球、左端渐隐）。</summary>
    const string FxRayTex = FxTexRoot + "lightray2";
    /// <summary>底光晕贴图：glow（圆形柔光）。</summary>
    const string FxGlowTex = FxTexRoot + "glow";
    /// <summary>粒子贴图：sparkle（带柔光四角星，对应底图上的金/蓝星点）、sparkle2（细十字星）。</summary>
    const string FxSparkTex = FxTexRoot + "sparkle";
    const string FxSpark2Tex = FxTexRoot + "sparkle2";

    /// <summary>lightray2 的射线裁剪区（归一化 uvRect）：只取光束本体 x≈100..680 / y≈390..630，
    /// 右端 688 起的大光球不取（否则多条叠在中心会糊成一大团亮斑）。</summary>
    static readonly Rect FxRayUv = new Rect(100f / 1024f, 390f / 1024f, 580f / 1024f, 240f / 1024f);

    // 配色取自底图采样：翼/星金 (254,223,109)、紫雾 (204,191,252)、淡蓝 (131,177,252)
    static readonly Color FxGoldCol = new Color(1f, 0.90f, 0.50f, 1f);
    static readonly Color FxPurpleCol = new Color(0.80f, 0.75f, 0.99f, 1f);
    static readonly Color FxBlueCol = new Color(0.62f, 0.76f, 1f, 1f);
    /// <summary>粒子取色池（金 2 : 蓝 1 : 紫 1 → 以底图里的金/蓝星点为主）。</summary>
    static readonly Color[] FxSparkCols = { FxGoldCol, FxGoldCol, FxBlueCol, FxPurpleCol };

    // 光芒几何 / 透明度（按 BannerWidth=690 定）：外圈 8 条紫蓝长芒 + 内圈 6 条暖金短芒
    const int FxFarRayCount = 8;
    const int FxNearRayCount = 6;
    const float FxFarRayLen = 470f;
    const float FxFarRayWid = 80f;
    const float FxNearRayLen = 370f;
    const float FxNearRayWid = 58f;
    const float FxFarRayAlpha = 0.24f;
    const float FxNearRayAlpha = 0.20f;
    const float FxGlowAlpha = 0.30f;
    const float FxSparkAlpha = 0.88f;
    const int FxSparkCount = 14;

    /// <summary>贴图缓存（Resources.Load 结果，跨弹窗复用）。</summary>
    static readonly Dictionary<string, Texture2D> _fxTexCache = new Dictionary<string, Texture2D>();

    static Texture2D LoadFxTexture(string resPath)
    {
        if (_fxTexCache.TryGetValue(resPath, out var cached) && cached != null) return cached;
        var tex = Resources.Load<Texture2D>(resPath);
        if (tex == null)
        {
            Debug.LogError("[FeatureUnlockPopupUI] 背景特效贴图缺失：Resources/" + resPath + "（对应光效关闭，不造图兜底）");
            return null;
        }
        _fxTexCache[resPath] = tex;
        return tex;
    }

    /// <summary>背景特效（旋转光芒 + 呼吸光晕 + 四散粒子）。必须在 Banner 之前建 —— sibling 落在 Dim 之后、
    /// Banner 之前，天然渲染在弹窗图背后（不挡字、不挡点击）。</summary>
    static void BuildBackgroundFx(Transform canvasRoot, float centerY, float bannerH)
    {
        var fxRt = NewFxNode(canvasRoot, "Fx");
        fxRt.anchoredPosition = new Vector2(0f, centerY);   // 与 Banner 同心

        var glowTex = LoadFxTexture(FxGlowTex);
        var rayTex = LoadFxTexture(FxRayTex);
        var sparkTex = LoadFxTexture(FxSparkTex);
        var spark2Tex = LoadFxTexture(FxSpark2Tex);
        if (glowTex == null && rayTex == null && sparkTex == null && spark2Tex == null) return;

        // ① 底光晕（铺在光芒后面，呼吸）：柔光圆压成贴横幅的椭圆（宽≈横幅宽 0.95、高=宽 0.70）
        RawImage glow = null;
        if (glowTex != null)
        {
            float gw = BannerWidth * 0.95f;
            glow = NewFxRaw(fxRt, "Glow", glowTex, new Vector2(gw, gw * 0.70f),
                            new Color(FxPurpleCol.r, FxPurpleCol.g, FxPurpleCol.b, 0f), new Rect(0f, 0f, 1f, 1f));
        }

        // ② 旋转光芒：整组绕弹窗中心慢转（两层错速才有层次，不用粒子系统 → 无排序/合批问题）
        RectTransform farRoot = null, nearRoot = null;
        CanvasGroup farCg = null, nearCg = null;
        if (rayTex != null)
        {
            farRoot = NewFxNode(fxRt, "RaysFar");
            farCg = NewFxGroupAlpha(farRoot);
            for (int i = 0; i < FxFarRayCount; i++)
                NewFxRay(farRoot, "FarRay" + i, rayTex, FxFarRayLen, FxFarRayWid,
                         new Color(FxPurpleCol.r, FxPurpleCol.g, FxPurpleCol.b, 1f),
                         i * (360f / FxFarRayCount) + 10f);

            nearRoot = NewFxNode(fxRt, "RaysNear");
            nearCg = NewFxGroupAlpha(nearRoot);
            for (int i = 0; i < FxNearRayCount; i++)
                NewFxRay(nearRoot, "NearRay" + i, rayTex, FxNearRayLen, FxNearRayWid,
                         new Color(FxGoldCol.r, FxGoldCol.g, FxGoldCol.b, 1f),
                         i * (360f / FxNearRayCount) + 35f);
        }

        // ③ 四散粒子：固定 14 颗循环复用（不即时生成/销毁），1/3 细十字星、2/3 四角星
        RawImage[] sparks = null;
        if (sparkTex != null || spark2Tex != null)
        {
            var sparkRoot = NewFxNode(fxRt, "Sparks");
            sparks = new RawImage[FxSparkCount];
            for (int i = 0; i < FxSparkCount; i++)
            {
                var tex = (i % 3 == 2) ? (spark2Tex ?? sparkTex) : (sparkTex ?? spark2Tex);
                sparks[i] = NewFxRaw(sparkRoot, "Spark" + i, tex, new Vector2(16f, 16f),
                                     new Color(1f, 1f, 1f, 0f), new Rect(0f, 0f, 1f, 1f));
            }
        }

        var fx = fxRt.gameObject.AddComponent<FeatureFxDriver>();
        fx.Init(farRoot, farCg, nearRoot, nearCg, glow, sparks, bannerH);
    }

    /// <summary>建一个空特效容器（锚点中心、零尺寸，子节点按中心坐标排）。</summary>
    static RectTransform NewFxNode(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.zero;
        rt.anchoredPosition = Vector2.zero;
        return rt;
    }

    /// <summary>给特效组挂 CanvasGroup（只用来整组控透明度；不接射线）。</summary>
    static CanvasGroup NewFxGroupAlpha(RectTransform rt)
    {
        var cg = rt.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f;
        cg.blocksRaycasts = false;
        cg.interactable = false;
        return cg;
    }

    /// <summary>建一个纯视觉特效 RawImage（raycastTarget=false，绝不挡弹窗点击）。</summary>
    static RawImage NewFxRaw(Transform parent, string name, Texture2D tex, Vector2 size, Color color, Rect uv)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        var raw = go.GetComponent<RawImage>();
        raw.raycastTarget = false;
        raw.texture = tex;
        raw.uvRect = uv;
        raw.color = color;
        return raw;
    }

    /// <summary>建一根放射光芒：lightray2 裁出光束段（亮头在右端），pivot 挪到右端中点并锚在组中心 →
    /// 亮头朝中心、向外渐隐；整组慢转即「旋转的光芒」。</summary>
    static RawImage NewFxRay(RectTransform parent, string name, Texture2D tex, float length, float width, Color color, float deg)
    {
        var raw = NewFxRaw(parent, name, tex, new Vector2(length, width), color, FxRayUv);
        var rt = raw.rectTransform;
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localRotation = Quaternion.Euler(0f, 0f, deg);
        return raw;
    }

    /// <summary>背景特效驱动（旋转光芒 / 呼吸光晕 / 四散粒子）：挂在 Fx 节点上随弹窗一起销毁。
    /// 一律 Time.unscaledDeltaTime（弹窗可能弹在 timeScale=0 的结算/暂停态）。</summary>
    class FeatureFxDriver : MonoBehaviour
    {
        // 参数三件套：默认值 / 推荐区间 / 改了会怎样
        const float FadeInSec = 0.35f;       // 整体淡入（0.20~0.50）；再短发突兀、再长像慢慢浮出
        const float FarSpinDeg = 8f;         // 外圈转速 °/s（4~12）；再快就抢视线
        const float NearSpinDeg = 14f;       // 内圈转速 °/s（8~18）；与外圈错速才会两层错动
        const float GlowPulseAmp = 0.06f;    // 光晕呼吸幅度（0.03~0.09，叠在 FxGlowAlpha 上）
        const float GlowPulseHz = 0.36f;     // 光晕呼吸频率 Hz（0.25~0.5 ≈ 2~4s 一次）
        const float SparkSpeedMin = 70f;     // 粒子外飞速度 px/s（60~160）
        const float SparkSpeedMax = 150f;
        const float SparkLifeMin = 0.9f;     // 单颗寿命 s（0.8~1.8）
        const float SparkLifeMax = 1.7f;
        const float SparkSizeMin = 11f;      // 粒子边长 px（10~24）
        const float SparkSizeMax = 22f;

        RectTransform _farRoot, _nearRoot;
        CanvasGroup _farCg, _nearCg;
        RawImage _glow;
        RawImage[] _sparks;
        float[] _age, _life, _theta, _speed, _size, _spin, _rot, _ecc;
        Color[] _base;
        float _ellipseA, _ellipseB;
        float _t;

        public void Init(RectTransform farRoot, CanvasGroup farCg, RectTransform nearRoot, CanvasGroup nearCg,
                         RawImage glow, RawImage[] sparks, float bannerH)
        {
            _farRoot = farRoot; _farCg = farCg;
            _nearRoot = nearRoot; _nearCg = nearCg;
            _glow = glow;
            _sparks = sparks;
            _ellipseA = BannerWidth * 0.5f + 6f;   // 粒子起点：横幅椭圆边缘（宽半轴 351）
            _ellipseB = bannerH * 0.5f + 6f;       // 高半轴 = 横幅半高 + 6
            int n = sparks != null ? sparks.Length : 0;
            _age = new float[n]; _life = new float[n]; _theta = new float[n]; _speed = new float[n];
            _size = new float[n]; _spin = new float[n]; _rot = new float[n]; _ecc = new float[n];
            _base = new Color[n];
            for (int i = 0; i < n; i++)
            {
                Respawn(i, true);
                ApplySpark(i, 0f, 0f);
            }
        }

        void Respawn(int i, bool randomAge)
        {
            _theta[i] = Random.Range(0f, Mathf.PI * 2f);
            _ecc[i] = Random.Range(0.94f, 1.06f);
            _speed[i] = Random.Range(SparkSpeedMin, SparkSpeedMax);
            _life[i] = Random.Range(SparkLifeMin, SparkLifeMax);
            _size[i] = Random.Range(SparkSizeMin, SparkSizeMax);
            _spin[i] = Random.Range(-70f, 70f);
            _rot[i] = Random.Range(0f, 360f);
            _base[i] = FxSparkCols[Random.Range(0, FxSparkCols.Length)];
            _age[i] = randomAge ? Random.Range(0f, _life[i]) : 0f;
            if (_sparks[i] != null)
                _sparks[i].rectTransform.sizeDelta = new Vector2(_size[i], _size[i]);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);   // 帧步长封顶（同 PopDt）
            _t += dt;
            float master = Mathf.Clamp01(_t / FadeInSec);
            master = master * master * (3f - 2f * master);         // smoothstep

            // ① 光芒：整组绕中心慢转 + 整体淡入（alpha 走组 CanvasGroup，单根颜色不逐帧改）
            if (_farRoot != null)
                _farRoot.localRotation = Quaternion.Euler(0f, 0f, _farRoot.localEulerAngles.z + FarSpinDeg * dt);
            if (_nearRoot != null)
                _nearRoot.localRotation = Quaternion.Euler(0f, 0f, _nearRoot.localEulerAngles.z + NearSpinDeg * dt);
            if (_farCg != null) _farCg.alpha = master * FxFarRayAlpha;
            if (_nearCg != null) _nearCg.alpha = master * FxNearRayAlpha;

            // ② 光晕：呼吸
            if (_glow != null)
            {
                float a = FxGlowAlpha + GlowPulseAmp * Mathf.Sin(_t * 2f * Mathf.PI * GlowPulseHz);
                var c = _glow.color;
                c.a = Mathf.Max(0f, a) * master;
                _glow.color = c;
            }

            // ③ 四散粒子：沿横幅椭圆边缘向外飞、淡出、循环重生
            if (_sparks != null)
            {
                for (int i = 0; i < _sparks.Length; i++)
                {
                    if (_sparks[i] == null) continue;
                    _age[i] += dt;
                    if (_age[i] >= _life[i]) Respawn(i, false);
                    ApplySpark(i, master, dt);
                }
            }
        }

        void ApplySpark(int i, float master, float dt)
        {
            var img = _sparks[i];
            float p = Mathf.Clamp01(_age[i] / _life[i]);
            float th = _theta[i];
            float c = Mathf.Cos(th), s = Mathf.Sin(th);
            float sx = c * _ellipseA * _ecc[i];          // 起点：横幅椭圆边缘外一点（从图边冒出）
            float sy = s * _ellipseB * _ecc[i];
            var nrm = new Vector2(c / _ellipseA, s / _ellipseB).normalized;   // 椭圆外法向
            float dist = _speed[i] * _age[i] * (0.6f + 0.4f * p);             // 越飞越快，有“散开”的劲
            var rt = img.rectTransform;
            rt.anchoredPosition = new Vector2(sx, sy) + nrm * dist;
            _rot[i] += _spin[i] * dt;
            rt.localRotation = Quaternion.Euler(0f, 0f, _rot[i]);
            float sc = p < 0.16f ? Mathf.Lerp(0.45f, 1f, p / 0.16f) : Mathf.Lerp(1f, 0.30f, (p - 0.16f) / 0.84f);
            rt.localScale = new Vector3(sc, sc, 1f);
            float a = p < 0.16f ? p / 0.16f : (p > 0.55f ? (1f - p) / 0.45f : 1f);   // 前 16% 淡入、后 45% 淡出
            var b = _base[i];
            img.color = new Color(b.r, b.g, b.b, a * master * FxSparkAlpha);
        }
    }

    // ── 入场动效参数（2026-12-27 · 展开式：先展开横幅、字后出现；2026-12-31 主人「没有弹出效果」加码）──
    const float PopStartDelay = 0.06f;     // 起步静默：Show 当帧/首帧常带加载卡顿，先让出一帧再起，防动效被吞
    const float UnfoldStartX = 0.03f;      // 横幅展开起始横向缩放（压成一条缝）
    const float UnfoldStartY = 0.55f;      // 横幅展开起始纵向缩放（压扁得更明显，展开时撑开的弹感更强）
    const float UnfoldDuration = 0.50f;    // 横幅展开时长（EaseOutBack 过冲；原 0.42）
    const float UnfoldOvershoot = 2.2f;    // 展开过冲量（越大回弹越明显；原 1.6）
    const float TextDelay = 0.40f;         // 字出现延迟：等横幅展开大半再冒出来（原 0.34）
    const float TextPopDuration = 0.38f;   // 字出场时长（过冲缩放 + 快速淡入；原 0.32）
    const float TextStartScale = 0.30f;    // 字起始缩放（原 0.55：起点更小，弹出更明显）
    const float TextOvershoot = 2.4f;      // 字弹出过冲量（原 2.0）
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
        const float TotalDuration = PopStartDelay + TextDelay + TextPopDuration;

        public void Init(RectTransform rt, CanvasGroup cg, RectTransform txtRt, CanvasGroup txtCg, float baseY)
        {
            _rt = rt;
            _cg = cg;
            _txtRt = txtRt;
            _txtCg = txtCg;
            _basePos = new Vector2(0f, baseY);
            _t = -PopStartDelay;   // 先停在初始态，静默一小段再开始推进
            Apply(0f);
            Debug.Log("[FeatureUnlockPopupUI] 展开式入场动效启动（静默 " + PopStartDelay + "s → 展开 " + UnfoldDuration +
                      "s → 延迟 " + TextDelay + "s 文字弹出 " + TextPopDuration + "s）");
        }

        void Update()
        {
            _t += PopDt();
            if (_t >= TotalDuration) { Settle(); return; }
            Apply(Mathf.Max(0f, _t));   // 静默期 t<0 保持初始态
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

    /// <summary>关闭弹窗。<paramref name="owner"/> 为 null = 无条件关；否则只在当前窗归属该 owner 时才关。
    /// <paramref name="notifyClosed"/> = 真正被玩家/自动关闭时通知城镇调度器（补开让位的冒险页）；Show 内部替换旧窗传 false。</summary>
    public static void Hide(Transform owner = null, bool notifyClosed = true)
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
        if (notifyClosed) TownFeatureUnlockDriver.OnPopupClosed();
    }
}
