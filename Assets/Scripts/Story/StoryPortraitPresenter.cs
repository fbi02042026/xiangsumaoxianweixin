using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 剧情立绘唯一布局入口：原图像素尺寸 × 屏幕系数（720×1280 为基准，只放大不缩小）+ RectMask 裁切；单/双仅槽位不同。
/// 2026-09-28 前的旧规「禁止按屏幕比例缩放」已被主人推翻：大分辨率机型立绘要跟着放大。
/// </summary>
public static class StoryPortraitPresenter
{
    public enum Slot
    {
        Left,
        Right,
        Center
    }

    public struct LayoutSnapshot
    {
        public Vector2 amin, amax, pivot, pos;
        public Vector3 scale;
    }

    public struct Context
    {
        public RectTransform CanvasRt;
        public Image DialogueBox;
        public float MobileLiftY;
        public Action<Transform> PlaceBehindDialogueBox;
        /// <summary>
        /// 立绘内容归一化开关（2026-10-15 主人）：把「角色内容」缩放到统一高、脚底对齐，
        /// 抵消各图透明留白差异。默认 false —— 只有情报对话开启，主线剧情排版完全不受影响。
        /// </summary>
        public bool NormalizeSize;
    }

    public static LayoutSnapshot Capture(Image img)
    {
        var lay = new LayoutSnapshot();
        if (img == null) return lay;
        var rt = img.rectTransform;
        lay.amin = rt.anchorMin;
        lay.amax = rt.anchorMax;
        lay.pivot = rt.pivot;
        lay.pos = rt.anchoredPosition;
        lay.scale = rt.localScale;
        if (lay.scale.sqrMagnitude < 1e-6f)
            lay.scale = Vector3.one;
        return lay;
    }

    public static void RestoreLayout(Image img, LayoutSnapshot lay)
    {
        if (img == null) return;
        var rt = img.rectTransform;
        rt.anchorMin = lay.amin;
        rt.anchorMax = lay.amax;
        rt.pivot = lay.pivot;
        rt.anchoredPosition = lay.pos;
        rt.localScale = lay.scale.sqrMagnitude < 1e-6f ? Vector3.one : lay.scale;
        img.gameObject.SetActive(true);
    }

    public static void ResetHost(Image img, LayoutSnapshot lay)
    {
        if (img == null) return;
        var rt = img.rectTransform;
        if (rt.parent != null && rt.parent.name == "PortraitClip")
        {
            var clip = rt.parent;
            var originalParent = clip.parent as RectTransform;
            int sib = clip.GetSiblingIndex();
            rt.SetParent(originalParent, false);
            rt.SetSiblingIndex(sib);
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(clip.gameObject);
            else
                UnityEngine.Object.DestroyImmediate(clip.gameObject);
        }
        RestoreLayout(img, lay);
    }

    public static void ApplyDual(
        Image left, Image right,
        Sprite leftSp, Sprite rightSp,
        LayoutSnapshot leftLay, LayoutSnapshot rightLay,
        StoryPortraitLayout.Profile profile,
        Context ctx,
        string leftPortraitId, string rightPortraitId)
    {
        ResetHost(left, leftLay);
        ResetHost(right, rightLay);
        ApplySlot(left, leftSp, Slot.Left, profile, ctx, leftPortraitId);
        ApplySlot(right, rightSp, Slot.Right, profile, ctx, rightPortraitId);
    }

    public static void ApplySolo(
        Image center, Image hideSide,
        Sprite sp,
        LayoutSnapshot centerLay, LayoutSnapshot hideLay,
        StoryPortraitLayout.Profile profile,
        Context ctx,
        string portraitId)
    {
        ResetHost(center, centerLay);
        ResetHost(hideSide, hideLay);
        if (hideSide != null)
            hideSide.gameObject.SetActive(false);
        ApplySlot(center, sp, Slot.Center, profile, ctx, portraitId);
    }

    static void ApplySlot(Image img, Sprite sp, Slot slot, StoryPortraitLayout.Profile profile, Context ctx, string portraitId)
    {
        if (img == null) return;
        img.sprite = sp;
        img.enabled = sp != null;
        img.gameObject.SetActive(sp != null);
        if (sp == null) return;

        img.color = Color.white;
        var portraitRt = img.rectTransform;
        float anchorX = slot == Slot.Left ? 0.18f : slot == Slot.Right ? 0.82f : 0.5f;
        // 仅 X 朝向翻转，禁止沿用预制体 0.9 等缩放（会显得被拉大/压扁）
        float faceX = slot == Slot.Right ? -1f : 1f;
        portraitRt.localScale = new Vector3(faceX, 1f, 1f);
        portraitRt.anchorMin = portraitRt.anchorMax = new Vector2(anchorX, 0f);
        portraitRt.pivot = new Vector2(0.5f, 0f);
        portraitRt.anchoredPosition = Vector2.zero;

        // 原图像素尺寸 × 屏幕系数；仅 RectMask 裁切，不拉伸变形
        // 2026-09-28 主人拍板：以 720×1280 设计分辨率的效果为标准，逻辑画布更高（更瘦屏）时
        // 立绘等比放大，标准屏保持原效果；系数下限 1，**只放大不缩小**（修「大分辨率机上立绘偏小」）。
        float scale = ResolvePortraitScale(ctx);
        // 【2026-12-20 用户反馈「高分辨率下人物有点低有点小」】瘦屏补偿因子：标准屏 k=1 恒 0，
        // 只作用于半身构图分支；口径与 ResolvePortraitScale 同源（逻辑画布高/设计高 - 1）。
        float bustTallK = 0f;
        if (ctx.CanvasRt != null && ctx.CanvasRt.rect.height > 64f)
            bustTallK = Mathf.Max(0f, ctx.CanvasRt.rect.height / GameConfig.DESIGN_HEIGHT - 1f);
        ApplyNativePixelSize(img, scale, out float w, out float h);
        // 【2026-11-05 主人报「引导的这两个立绘太大」】额外缩放表（StoryPortraitLayout.PortraitExtraScale）：
        // 引导坐姿两图随归一化放大到 968 高后过大，统一缩 20%；只缩尺寸，遮罩/位置旋钮不动。
        float extraScale = StoryPortraitLayout.GetExtraScale(portraitId);
        if (!Mathf.Approximately(extraScale, 1f))
        {
            w *= extraScale;
            h *= extraScale;
            img.rectTransform.sizeDelta = new Vector2(w, h);
        }

        // 【2026-12-25 主人拍板】剧情立绘一律按「整张图片分辨率（sprite 原图像素 × 屏幕系数）」显示，
        // 不按图内角色形象的内容包围盒拉到统一高；归一化分支停用（代码留档供回退）。
        // 所有调用点传入的 normalizePortraitSize 随之失效，统一以此为准。
        // fit 仅用于半身构图的定位反解（belowFrac / charHeightFrac），不参与任何尺寸归一化。
        float footAdjustPx = 0f;
        StoryPortraitLayout.PortraitContentFit fit = default;
        bool hasFit = false;   // 内容包围盒归一化开关（留档恒 false，见下方旧分支）
        bool hasFitData = StoryPortraitLayout.TryGetContentFit(portraitId, out fit);

        float clipFrac = StoryPortraitLayout.GetClipHeightFrac(portraitId);
        // 【2026-12-25 主人「还是小，我要视觉上跟以前一样大」】站立立绘在按整图分辨率定尺寸后，
        // 再乘 StandingResolutionBustScale 放大回旧半身构图视觉体量；坐姿不命中、尺寸完全不变。
        // 裁切窗尺寸与 bustImgY 都吃这个 h，须在 EnsureClipMask 之前应用。
        // 【2026-12-31 主人「剧情立绘应该都是一致的，除了引导那个」】分支判定不再依赖表内是否有该 ID：
        // 所有非坐姿（站立）剧情立绘一律走同一套半身构图；表外 ID 只回退到「整图即内容」的默认包围盒，
        // 不允许再因为漏登表而掉进 ResolveBottomY 旧全路径（那套不放大、裁切位不跟对话框顶 → 大小/位置飘）。
        bool standingBust = clipFrac < 0.99f && StoryPortraitLayout.StandingBustFramingEnabled;
        if (standingBust && !hasFitData)
        {
            fit = new StoryPortraitLayout.PortraitContentFit { charHeightFrac = 1f, belowFrac = 0f };
        }
        if (standingBust)
        {
            float bustScale = StoryPortraitLayout.StandingResolutionBustScale;
            w *= bustScale;
            h *= bustScale;
            img.rectTransform.sizeDelta = new Vector2(w, h);
        }
        EnsureClipMask(img, clipFrac, w, h);

        // 【2026-11-09 主人「立绘往上，mask 不跟着往上」】只把立绘图片在遮罩里往上挪 50；
        // PortraitClip（裁切窗）的位置 / 尺寸一律不动 —— 裁切线仍贴对话框顶，脚不会被抬出来。
        // 必须放在 EnsureClipMask 之后：该方法会把图片锚点设为父顶、anchoredPosition 归零。
        // 直接赋值（不累加）：ResetHost 每次重建 clip，重复调用不会越抬越高。
        float standingLift = StoryPortraitLayout.GetStandingLiftPx(portraitId);
        if (standingLift > 0f)
        {
            var p = portraitRt.anchoredPosition;
            portraitRt.anchoredPosition = new Vector2(p.x, standingLift);
        }

        var hostRt = GetHostRt(img);
        hostRt.pivot = new Vector2(0.5f, 0f);
        hostRt.anchorMin = hostRt.anchorMax = new Vector2(anchorX, 0f);
        float bottomY;
        if (standingBust)
        {
            // 【2026-12-17 主人「再小点、再往下点、改成半身像」】半身构图定位。
            // 裁切窗 pivot=(0.5,0)，hostRt.anchoredPosition.y 就是最终硬裁切线的画布 Y
            // （ExpandClipEdges 只把窗顶/左右撑出屏，底边原地不动）。
            float canvasH = ctx.CanvasRt != null ? ctx.CanvasRt.rect.height : GameConfig.DESIGN_HEIGHT;
            if (canvasH < 64f) canvasH = GameConfig.DESIGN_HEIGHT;
            float cutY = canvasH * StoryPortraitLayout.StandingBustNoBoxCutScreenFrac;
            if (ctx.DialogueBox != null)
            {
                var boxRt = ctx.DialogueBox.rectTransform;
                Canvas.ForceUpdateCanvases();
                // 框顶用世界角点换算到 clip 父坐标系（再减父矩形底边 yMin）。
                // 禁止 anchoredPosition.y + rect.height：DialogueBox 的 pivot 不一定在底边，
                // 那样会把框顶算高 → mask 下限悬在面板上方 → 立绘和面板之间露一条缝。
                var boxCorners = new Vector3[4];
                boxRt.GetWorldCorners(boxCorners); // 0=左下 1=左上 2=右上 3=右下
                var parentRt = hostRt.parent as RectTransform;
                if (parentRt == null) parentRt = ctx.CanvasRt;
                float boxTop = parentRt.InverseTransformPoint(boxCorners[1]).y - parentRt.rect.yMin;
                cutY = boxTop + StoryPortraitLayout.StandingBustCutVsBoxTopPx * scale;
            }
            // 图片锚点/pivot 在裁切窗顶 (0.5,1)。脚底相对窗底的距离 =
            // h*(clipFrac - 1 + belowFrac) + imgY；要求脚底在裁切线下方 cropBody*charH
            // （即裁切线落在身高 cropBody 处）→ 反解 imgY 覆盖前面的 +50 站立上抬。
            // 角色内容高 = 放大后的整图高 × 实测内容比例，不做内容包围盒归一化（保持按图片分辨率口径）
            float charH = h * fit.charHeightFrac;
            // 【2026-12-20】瘦屏裁切位下移（cropBody 减小＝露出更多＝头顶更高）；标准屏恒 0。
            float cropBody = Mathf.Clamp01(StoryPortraitLayout.StandingBustCropBodyFrac
                                           - bustTallK * StoryPortraitLayout.TallScreenBustCropReduce);
            // 【2026-12-20 修正】上移量只能加在「图片自己」的 anchoredPosition.y 上，
            // 绝不能加到 bottomY（遮罩底边）——遮罩底边 = 对话框顶的硬裁切线，
            // 一挪就和对话框脱开露缝。图片上移后脚底离裁切线更远 = 视觉上人物整体上移。
            float bustImgY = h * (1f - clipFrac - fit.belowFrac) - cropBody * charH
                             + StoryPortraitLayout.StandingBustVerticalNudgePx * scale;
            portraitRt.anchoredPosition = new Vector2(portraitRt.anchoredPosition.x, bustImgY);
            bottomY = cutY;
        }
        else if (hasFit && clipFrac < 0.99f)
        {
        // 【2026-12-17 主人拍板「剧情立绘对齐脚底」】表内站立立绘改按「角色脚底」统一定位：
        // 旧口径按图片顶边封顶（maxY = top - clipH，clipH 随图高变）+ footAdjustPx 未补 (1-clipFrac)*h，
        // 玩家/赛琳脚底错位约 100 设计像素。脚底相对 clip 底边 = h*(clipFrac - 1 + belowFrac) + standingLift
        // （ExpandClipEdges 只撑大裁切窗、底边不动）。坐姿/表外角色仍走 ResolveBottomY 原逻辑，一行不动。
            float canvasH = ctx.CanvasRt != null ? ctx.CanvasRt.rect.height : GameConfig.DESIGN_HEIGHT;
            if (canvasH < 64f) canvasH = GameConfig.DESIGN_HEIGHT;
            float footTarget = canvasH * profile.bottomScreenFrac;
            if (ctx.DialogueBox != null)
            {
                var boxRt = ctx.DialogueBox.rectTransform;
                Canvas.ForceUpdateCanvases();
                float boxTop = boxRt.anchoredPosition.y + boxRt.rect.height;
                // 间隙按 scale 等比：gap 是立绘相对基准，随立绘一起放大缩小（gap=0 时无影响）
                footTarget = Mathf.Max(footTarget, boxTop + StoryPortraitLayout.FootBaselineGapPx * scale);
            }
            // 顶封顶统一按归一化内容高（charH 与角色无关），不用 GetTopMaxLiftPx 个体化，否则瘦屏又会错位；
            // 顶边安全距同乘 scale，和立绘一起随分辨率放大缩小
            float charH = StoryPortraitLayout.GetTargetCharHeightPx(portraitId) * scale;
            float topMargin = StoryPortraitLayout.StandingPortraitTopMarginPx * scale;
            float footY = Mathf.Min(footTarget, canvasH - topMargin - charH);
            float footFromClipBottom = h * (clipFrac - 1f + fit.belowFrac) + standingLift;
            bottomY = footY - footFromClipBottom;
            bottomY += StoryPortraitLayout.GetTutorialDeskLiftPx(portraitId); // 站立恒 0，保留口径
        }
        else
        {
            // 【2026-10-15 主人，2026-11-07 下调 20，2026-12-12 再下调 10】引导局坐姿立绘（会长/前台小姐）额外上抬 50；其他人物不在名单、恒 0，位置照旧
            bottomY = ResolveBottomY(hostRt, profile, ctx, portraitId);
            bottomY += StoryPortraitLayout.GetTutorialDeskLiftPx(portraitId);
            bottomY += footAdjustPx;
            // 【2026-12-25 主人「连脚底的位置都没对齐」】按整图分辨率显示、不缩放尺寸，
            // 但各图底部透明留白不同（前台 26px vs 玩家 67px），整图底边同线会让脚底与对话框裁切错位；
            // 这里只按实测 belowFrac 做纯位置补偿，把角色脚底对齐到同一条线（坐姿 clipFrac=1 不参与）。
            if (clipFrac < 0.99f && StoryPortraitLayout.TryGetContentFit(portraitId, out var footFit))
                bottomY += h * (StoryPortraitLayout.FootBaselineBelowFrac - footFit.belowFrac);
        }
        hostRt.anchoredPosition = new Vector2(0f, bottomY);
        ctx.PlaceBehindDialogueBox?.Invoke(hostRt);
        ClampInsideCanvas(hostRt, ctx.CanvasRt);

        // 【2026-11-09 主人「上和左右的裁边都到屏幕外，只有下面的裁边保持跟原来设定一致」】
        // 放在最后：ResolveBottomY / PlaceBehindDialogueBox / ClampInsideCanvas 都已按原尺寸裁切窗算完，
        // 底边 y 与 11-04 定稿完全一致；这里只把裁切窗上 / 左 / 右三边推到画布外，底边原地不动。
        ExpandClipEdges(hostRt, portraitRt, ctx.CanvasRt);
    }

    /// <summary>
    /// 立绘屏幕系数：逻辑画布高 / 设计高（720×1280 为基准）。
    /// 标准屏=1（维持美术定稿效果）；更瘦屏（如 1240×2772 逻辑高≈1610）≈1.26 等比放大；
    /// 更宽/更矮屏钳回 1，只放大不缩小。裁切窗用缩放后的尺寸，比例关系不变。
    /// 瘦屏再叠一层自适应放大（StoryPortraitLayout.TallScreenScaleBoost，按 k-1 线性，
    /// 2026-10-19 主人：大分辨率手机立绘偏下 → 放大+上移试试水）；标准屏 k=1 该层恒为 0。
    /// 最后统一乘 StoryPortraitLayout.PortraitGlobalScale（2026-12-25 全局放大旋钮）。
    /// </summary>
    static float ResolvePortraitScale(Context ctx)
    {
        float canvasH = ctx.CanvasRt != null ? ctx.CanvasRt.rect.height : 0f;
        if (canvasH < 64f) canvasH = GameConfig.DESIGN_HEIGHT;
        float k = canvasH / Mathf.Max(1f, GameConfig.DESIGN_HEIGHT);
        if (k > 1f)
            k *= 1f + (k - 1f) * StoryPortraitLayout.TallScreenScaleBoost;
        return Mathf.Max(1f, k) * StoryPortraitLayout.PortraitGlobalScale;
    }

    static void ApplyNativePixelSize(Image img, float scale, out float w, out float h)
    {
        w = 0f;
        h = 0f;
        if (img == null) return;
        img.preserveAspect = true;
        img.type = Image.Type.Simple;
        img.pixelsPerUnitMultiplier = 1f;
        var sp = img.sprite;
        if (sp == null)
        {
            img.enabled = false;
            return;
        }
        img.enabled = true;
        // 直接用 Sprite 源像素矩形，避免错误导入 / PPU 导致变形
        w = sp.rect.width;
        h = sp.rect.height;
        if (w < 1f) w = sp.texture != null ? sp.texture.width : 1f;
        if (h < 1f) h = sp.texture != null ? sp.texture.height : 1f;
        img.rectTransform.sizeDelta = new Vector2(w * scale, h * scale);
    }

    static float ResolveBottomY(RectTransform hostRt, StoryPortraitLayout.Profile profile, Context ctx, string portraitId)
    {
        float canvasH = ctx.CanvasRt != null ? ctx.CanvasRt.rect.height : GameConfig.DESIGN_HEIGHT;
        if (canvasH < 64f) canvasH = GameConfig.DESIGN_HEIGHT;

        float desired = canvasH * profile.bottomScreenFrac + ctx.MobileLiftY;
        if (ctx.DialogueBox != null)
        {
            var boxRt = ctx.DialogueBox.rectTransform;
            Canvas.ForceUpdateCanvases();
            float boxTop = boxRt.anchoredPosition.y + boxRt.rect.height;
            desired = Mathf.Max(desired, boxTop + profile.dialogueTopGapPx);
        }
        desired += profile.bottomOffsetPx;
        desired += StoryPortraitLayout.GetBottomOffsetPx(portraitId);

        // 【2026-11-09 口径更新：仅剧情对话立绘这块覆盖 10-15「遮罩永远不要动」；别处遮罩照旧、不要动】
        // 本链路裁切窗的上 / 左 / 右三边由 ExpandClipEdges 统一推到画布外，只留底边裁切；
        // 底边 y 仍由本方法算，一律不要挪。本文件只服务 DialogueUI 的剧情对话立绘，其它界面不走这里。
        // 下移补偿只保留给基准窗高=整图的坐姿立绘（会长/前台小姐）：不补则 0.72 基准的可见顶边
        // 整体上浮（522 高 ≈146px）。站立立绘基准窗高已在 0.72 原位（脚从来是底边切线在框后裁掉的），
        // 不再做任何补偿——10-15 主人报「脚露出来」即窗被开到整图所致，回 0.72 原位即愈；
        // 禁止钳窗底 / 挪遮罩底边来凑位置（上一版那么修已被主人否掉）。
        float hostH = hostRt != null ? hostRt.sizeDelta.y : 0f;
        float maskFrac = Mathf.Clamp(StoryPortraitLayout.GetClipHeightFrac(portraitId), 0.01f, 1f);
        if (hostH > 1f && maskFrac >= 0.99f && profile.clipHeightFrac > 0.01f && profile.clipHeightFrac < 1f)
        {
            float fullH = hostH / maskFrac;
            desired -= fullH * (1f - profile.clipHeightFrac);
        }

        float top = canvasH - 24f;
        // 【2026-10-19 主人：大分辨率手机立绘偏下 → 放大+上移试试水】
        // 瘦屏（逻辑高>1280）按 k-1 线性自适应上移；顶部封顶线同步放宽——
        // 否则立绘顶贴着 24px 安全线，上移量会被下方 maxY 钳制原封吃掉。
        // 放宽量封顶 TallScreenTopMaxLiftPx（防独眼等头顶留白小的图裁发梢）。
        // 标准屏 k=1 时 lift 恒 0，封顶线照旧，效果与现在完全一致。
        // 【2026-10-23 主人拍板：瘦屏立绘再上抬】封顶从一刀切 48 改为按各图头顶留白个体化：
        // 留白大的图（玩家 213px）吃满 lift，留白小的图（独眼 25px）维持 48 防裁发梢，
        // 表外立绘返回 48 照旧。scale 与 ApplySlot 定尺寸同源（ResolvePortraitScale）。
        float kLift = canvasH / Mathf.Max(1f, GameConfig.DESIGN_HEIGHT);
        float lift = kLift > 1f ? (kLift - 1f) * StoryPortraitLayout.TallScreenLiftPx : 0f;
        desired += lift;
        // 【2026-12-25 主人拍板「按图片分辨率、不按形象内容」】封顶不再按各图头顶透明留白个体化：
        // 同分辨率的两张图（引导第一幕前台/玩家均 1171×1345）必须同尺寸、同位置、同裁切线；
        // GetTopMaxLiftPx 按留白分叉会让前台被压低、玩家相对抬高/裁切错位。统一用 TallScreenTopMaxLiftPx 兜底。
        top += Mathf.Min(lift, StoryPortraitLayout.TallScreenTopMaxLiftPx);
        float maxY = top - hostRt.sizeDelta.y;
        // 只封顶（顶边不入屏顶 24px 安全区），放开 0 下限：整图高度可超画布，
        // 底部允许垂到画布外/对话框后面；保留 0 下限会把超高立绘整体压到 y=0、顶边反被屏幕裁掉。
        return Mathf.Min(desired, maxY);
    }

    public static RectTransform GetHostRtPublic(Image portrait) => GetHostRt(portrait);

    static RectTransform GetHostRt(Image portrait)
    {
        if (portrait == null) return null;
        var rt = portrait.rectTransform;
        if (rt.parent != null && rt.parent.name == "PortraitClip")
            return rt.parent as RectTransform;
        return rt;
    }

    static void EnsureClipMask(Image portrait, float clipHeightFrac, float clipWidth, float displayHeight)
    {
        if (portrait == null || portrait.sprite == null) return;

        var rt = portrait.rectTransform;
        RectTransform clipRt;
        if (rt.parent != null && rt.parent.name == "PortraitClip")
        {
            clipRt = rt.parent as RectTransform;
        }
        else
        {
            var originalParent = rt.parent as RectTransform;
            var clipGo = new GameObject("PortraitClip", typeof(RectTransform), typeof(RectMask2D));
            clipRt = clipGo.GetComponent<RectTransform>();
            clipRt.SetParent(originalParent, false);
            clipRt.anchorMin = rt.anchorMin;
            clipRt.anchorMax = rt.anchorMax;
            clipRt.pivot = rt.pivot;
            clipRt.anchoredPosition = rt.anchoredPosition;
            clipRt.sizeDelta = rt.sizeDelta;
            clipRt.localScale = Vector3.one;
            int sib = rt.GetSiblingIndex();
            rt.SetParent(clipRt, false);
            rt.SetSiblingIndex(0);
            clipRt.SetSiblingIndex(sib);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
        }

        clipRt.pivot = new Vector2(0.5f, 0f);
        float h = displayHeight > 1f ? displayHeight : rt.sizeDelta.y;
        if (h < 1f) h = portrait.sprite.rect.height;
        // 裁切窗宽=原图宽，高=原图高×裁切比例；不把图拉进更大的框
        clipRt.sizeDelta = new Vector2(Mathf.Max(1f, clipWidth), h * Mathf.Clamp01(clipHeightFrac));
    }

    /// <summary>
    /// 【2026-11-09 主人拍板】把裁切窗的上 / 左 / 右三边推到画布外，只留底边裁切。
    /// clip 的 pivot=(0.5,0)，改 sizeDelta 只会让顶边往上扩、左右往外扩，底边原地不动；
    /// 底边 y 由 ResolveBottomY 定（本方法在它之后调用，不改它的输入）。
    /// 图片顶边原本贴裁切窗顶边（anchor/pivot=(0.5,1)），窗变高后必须按差值把图片拉回原屏幕位置，
    /// 否则人物会被一起顶到画布外；拉回时保留外面已设好的站立上抬量（p.y）。
    /// </summary>
    static void ExpandClipEdges(RectTransform clipRt, RectTransform imageRt, RectTransform canvasRt)
    {
        if (clipRt == null || canvasRt == null) return;
        float span = Mathf.Max(canvasRt.rect.width, canvasRt.rect.height);
        if (span < 64f) span = GameConfig.DESIGN_HEIGHT;

        float oldH = clipRt.sizeDelta.y;
        float newW = Mathf.Max(clipRt.sizeDelta.x, span * 3f);
        float newH = Mathf.Max(oldH, span * 2f);
        clipRt.sizeDelta = new Vector2(newW, newH);

        if (imageRt != null)
        {
            var p = imageRt.anchoredPosition;
            imageRt.anchoredPosition = new Vector2(p.x, p.y - (newH - oldH));
        }
    }

    static void ClampInsideCanvas(RectTransform rt, RectTransform canvasRt)
    {
        if (rt == null || canvasRt == null) return;
        Canvas.ForceUpdateCanvases();
        var corners = new Vector3[4];
        var canvasCorners = new Vector3[4];
        rt.GetWorldCorners(corners);
        canvasRt.GetWorldCorners(canvasCorners);
        float pad = 8f;
        float minCx = canvasCorners[0].x + pad;
        float maxCx = canvasCorners[2].x - pad;

        float minX = corners[0].x, maxX = corners[0].x;
        for (int i = 1; i < 4; i++)
        {
            if (corners[i].x < minX) minX = corners[i].x;
            if (corners[i].x > maxX) maxX = corners[i].x;
        }

        Vector3 shift = Vector3.zero;
        if (minX < minCx) shift.x += minCx - minX;
        if (maxX > maxCx) shift.x -= maxX - maxCx;
        if (shift.sqrMagnitude > 1e-6f)
            rt.position += shift;
    }
}
