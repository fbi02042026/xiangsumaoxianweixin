using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// FirstRunGuide 布局与帧更新（2026-12-29 从 FirstRunGuide.cs 纯位移拆出，内容原样未改）。
/// Update、遮罩泄漏清理、PulseRing、RefreshLayout/Measure、气泡摆放与小工具。
/// </summary>
public partial class FirstRunGuide
{
    /// <summary>
    /// 【2026-10-22 加】遮罩泄漏检测：引导已隐藏（_visible=false）时，遮罩条/选中圈/洞
    /// 任何一个还活着、或 CanvasGroup 还在挡射线，都算泄漏（吃点击但看不见）。
    /// </summary>
    bool IsAnyBlockerActive()
    {
        if (_group != null && _group.blocksRaycasts) return true;
        if (_holeRt != null && _holeRt.gameObject.activeSelf) return true;
        for (int i = 0; i < _maskRt.Length; i++)
            if (_maskRt[i] != null && _maskRt[i].gameObject.activeSelf) return true;
        for (int i = 0; i < _ringRt.Length; i++)
            if (_ringRt[i] != null && _ringRt[i].gameObject.activeSelf) return true;
        return false;
    }

    /// <summary>
    /// 【2026-10-22 加】遮罩泄漏强制收场：全部收掉 + 报错快照（泄漏路径实锤，回传 logcat 定位）。
    /// 收完本帧起 IsAnyBlockerActive 变 false，不会重复报。
    /// </summary>
    void ForceClearAllBlockers()
    {
        Debug.LogError(
            "[Guide] 遮罩泄漏：引导已隐藏但 MaskTop 等遮挡物还在吃点击（真机「界面正常点哪都没反应」的直接原因），已强制收场。快照："
            + $"stepIndex={_stepIndex} driveNull={_drive == null} tapAdv={_tapAdv}"
            + $" outShownAt={_outroShownAt:F1} now={Time.unscaledTime:F1}"
            + "（此日志＝泄漏路径实锤，请回传完整 logcat 定位是哪条路径漏收）");
        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;
        }
        SetAllActive(_maskRt, false);
        SetAllActive(_ringRt, false);
        if (_holeRt != null) _holeRt.gameObject.SetActive(false);
        if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(false);
        StopTyping();
    }

    void Update()
    {
        if (!_visible)
        {
            // 【2026-10-22 加】遮罩泄漏自愈：Hide 之后任何遮罩条/洞/选中圈还活着＝有路径漏收。
            // 真机「界面正常点哪都没反应」实锤＝MaskTop（FirstRunGuideRoot 620）全屏吃射线
            // （2026-10-22 logcat 34 连击全部命中 MaskTop）。这里强制收干净并报错留证，
            // 玩家立刻解冻；泄漏路径凭这条 Error 的快照再做精准修。
            if (IsAnyBlockerActive()) ForceClearAllBlockers();
            return;
        }
        // 场景已经切走（点了开始冒险等）：立刻收掉遮罩，别把战斗 Loading 盖住
        if (!GameSceneGate.IsTown)
        {
            Hide();
            return;
        }

        // 【2026-10-22 加】挂屏看门狗：任何一次 Show 的合法最长寿命是 60s（CoPoint 超时上限），
        // 超过 90s 还挂着＝状态机已经卡死（真机复现：引导收尾后 MaskTop 挂屏、点哪都没反应）。
        // 强制收场放行 + 全量状态快照，绝不永久锁屏。
        if (Time.unscaledTime - _shownAt > 90f)
        {
            Debug.LogError(
                "[Guide] 气泡挂屏超过 90 秒未完成，强制收场。快照："
                + $"stepIndex={_stepIndex} driveNull={_drive == null} tapAdv={_tapAdv} typing={_typing}"
                + $" target={(_target != null ? _target.name : "null")}"
                + $" StoryDirector.IsPlaying={(StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)}"
                + $" DialogueUI.IsVisible={(DialogueUI.Instance != null && DialogueUI.Instance.IsVisible)}"
                + "（此日志＝卡死根因实锤，请回传完整 logcat）");
            Hide();
            return;
        }

        // 2026-09-22：点任意处进入下一步（只对原本用「继续」按钮的步骤生效）。
        // 【2026-10-20 主人拍板】打字机没播完时点一下＝全文立刻出完（不推进），
        // 再点一下才推进/关闭——与剧情对话框同款手感，不再「点了没反应」。
        // 【2026-10-14】剧情/对话在播时不吃点击：玩家点的是剧情推进，不该顺带推掉引导步骤。
        if (_tapAdv && ScreenTapped())
        {
            if (StoryBusy())
            {
                // 【2026-10-22 加】手机端「收尾气泡点不掉、全屏卡死」实锤取证：
                // 气泡在屏、玩家点了、但被剧情占屏闸吞掉——是谁卡成 StoryBusy，一击即中。
                if (Time.unscaledTime - _gateLogAt > 1f)
                {
                    _gateLogAt = Time.unscaledTime;
                    Debug.LogError(
                        "[Guide] 气泡在屏但点击被剧情占屏闸吞掉："
                        + $"StoryDirector.IsPlaying={(StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)} "
                        + $"DialogueUI.IsVisible={(DialogueUI.Instance != null && DialogueUI.Instance.IsVisible)} "
                        + $"driveNull={_drive == null}（此日志＝卡死根因实锤，请把整段 logcat 交回）");
                }
            }
            else if (DailyLoginUI.PopupVisible)
            {
                // 【2026-10-22 修】脏档边缘态：引导游标<Done 但 TutorialDone=true 的存量档，
                // 每日登录弹窗(900) 盖着引导(620)——这里的点击检测是裸输入，会把玩家点弹窗的
                // 手误判成「推进引导」。弹窗开着＝点击归弹窗，引导不推进不收场（超时/看门狗仍兜底）。
            }
            else if (_typing) CompleteGuideTyping();         // 第一击：全文出完，不推进
            else if (_drive != null) _tapDone = true;        // 第二击：才推进/关闭（步骤内由 CoPoint 消费）
            else { Hide(); return; }                         // 收尾单发气泡（PlayOutro）：点任意处直接关闭
            // 【2026-10-22 修·点快了卡引导根因】上面 Hide 后必须 return：
            // 原先 fall-through 到 RefreshLayout，无目标分支 :1413 会用残留的 _tapAdv=true
            // 把 blocksRaycasts 重新打开 → alpha=0 的隐形全屏吃点击＝「点哪都没反应」卡死态
            // （2026-10-22 10:06 logcat 泄漏 Error 实锤：outShownAt 后 0.9s 触发自愈）。
        }

        // 【2026-10-22 加】收尾气泡防卡死底线：它是纯展示层（点任意处关闭），正常一击即收；
        // 真机上出现过「气泡挂屏、点哪都不消」的冻结（2026-10-22 主人截图实锤）。
        // 挂超过 20s 就强制收场放行玩家，同时留下取证据日志定位根因——只对收尾单发气泡生效
        // （_drive==null），正常步骤气泡仍由 CoPoint 自己的超时与点击链路管理，行为不变。
        if (_tapAdv && _drive == null && _outroShownAt > 0f
            && Time.unscaledTime - _outroShownAt > 20f)
        {
            Debug.LogWarning(
                "[Guide] 收尾气泡 20 秒没被点掉，强制收场放行（防卡死底线）。"
                + $"快照：StoryDirector.IsPlaying={(StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)} "
                + $"DialogueUI.IsVisible={(DialogueUI.Instance != null && DialogueUI.Instance.IsVisible)}");
            Hide();
            // 【2026-10-22 补】必须 return：Hide 后 fall-through 到 RefreshLayout 会把 MaskTop
            // 重新激活（同「点快了卡引导根因」，:1366 那处已修），下一帧误触发泄漏自愈打 Error。
            return;
        }

        RefreshLayout();
        PulseRing();
    }

    void PulseRing()
    {
        float a = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.283185f * RingPulseHz));
        for (int i = 0; i < _ring.Length; i++)
        {
            if (_ring[i] == null) continue;
            _ring[i].color = new Color(RingColor.r, RingColor.g, RingColor.b, a);
        }
    }

    void RefreshLayout()
    {
        var root = transform as RectTransform;
        if (root == null) return;
        if (root.rect.width <= 0f || root.rect.height <= 0f) return;

        float minX, maxX, minY, maxY;
        bool measured = TryMeasure(out minX, out maxX, out minY, out maxY);
        if (measured)
        {
            _lastRect = new Vector4(minX, maxX, minY, maxY);
            _hasLastRect = true;
        }
        else if (_hasLastRect)
        {
            minX = _lastRect.x;
            maxX = _lastRect.y;
            minY = _lastRect.z;
            maxY = _lastRect.w;
        }

        if (!measured && !_hasLastRect)
        {
            // 没有目标（欢迎步骤）：全屏半透明遮罩 + 居中气泡
            SetAllActive(_ringRt, false);
            if (_holeRt != null) _holeRt.gameObject.SetActive(false);
            SetAllActive(_maskRt, false);
            PlaceStrip(_maskRt[0], root.rect.xMin, root.rect.xMax, root.rect.yMin, root.rect.yMax);
            // 【2026-10-19 修复】需要点目标的步骤落到无目标分支时，遮罩不再挡点击：
            // 原先「全屏遮罩+无洞+blocksRaycasts」= 全屏锁点，玩家连底栏都点不了 → 卡死态。
            // tapToAdvance 步骤（欢迎/收尾）保持原样，靠全屏点击推进。
            // 【2026-10-22 修】隐藏态不允许借 RefreshLayout 复活吃点击（保险 1/2）
            // 【2026-11-26 更正】天赋步让位期间遮罩射线不再关（要挡整页节点），只压洞射线防复活。
            if (_group != null) _group.blocksRaycasts = _visible && _tapAdv;
            if (_holeImg != null) _holeImg.raycastTarget = !_holdOverlay;
            PlaceBubbleCenter(root);
            return;
        }
        // 有目标（或沿用上次量到的矩形）：恢复遮罩挡点击（Show 里设过 true，这里兜底还原）
        // 【2026-10-22 修】隐藏态不允许借 RefreshLayout 复活吃点击（保险 2/2）
        // 【2026-11-26 更正】天赋步让位期间遮罩四条射线保持 true（挡住洞外所有天赋节点）；
        // 只压洞射线（raycastTarget=false），点洞区域穿透到卡；Show/Hide 复位防泄漏。
        if (_group != null) _group.blocksRaycasts = _visible;
        if (_holeImg != null) _holeImg.raycastTarget = !_holdOverlay && _visible;

        float pad = TargetPad;
        float x0 = minX - pad;
        float x1 = maxX + pad;
        float y0 = minY - pad;
        float y1 = maxY + pad;
        // 【2026-11-26 主人拍板】天赋步点中节点后气泡卡弹在节点正上方。洞**只贴合卡本身**（不是节点+卡的竖长条）：
        // 洞外（含所有天赋节点）全被遮罩四条挡住 → 只能解锁第一个；洞内只有卡、洞射线关 → 点解锁按钮穿到卡。
        // 口径与 TalentUI.BubbleCard 同源：卡 340×400 ×0.75、卡底距节点顶 8px、卡心=节点顶+8+半高。
        if (_holdOverlay)
        {
            const float cardHalfW = 340f * 0.75f * 0.5f;   // ≈127.5
            const float cardHalfH = 400f * 0.75f * 0.5f;   // =150
            const float cardGap = 8f;
            float cx = (minX + maxX) * 0.5f;
            float cardCy = maxY + cardGap + cardHalfH;
            x0 = cx - cardHalfW - pad;
            x1 = cx + cardHalfW + pad;
            y0 = cardCy - cardHalfH - pad;
            y1 = cardCy + cardHalfH + pad;
        }
        float left = root.rect.xMin;
        float right = root.rect.xMax;
        float bot = root.rect.yMin;
        float top = root.rect.yMax;

        // 遮罩：四条留出中间的洞
        PlaceStrip(_maskRt[0], left, right, y1, top);
        PlaceStrip(_maskRt[1], left, right, bot, y0);
        PlaceStrip(_maskRt[2], left, x0, y0, y1);
        PlaceStrip(_maskRt[3], x1, right, y0, y1);

        // 高亮圈：抠在洞口边上
        PlaceStrip(_ringRt[0], x0 - RingWidth, x1 + RingWidth, y1, y1 + RingWidth);
        PlaceStrip(_ringRt[1], x0 - RingWidth, x1 + RingWidth, y0 - RingWidth, y0);
        PlaceStrip(_ringRt[2], x0 - RingWidth, x0, y0, y1);
        PlaceStrip(_ringRt[3], x1, x1 + RingWidth, y0, y1);

        // 洞：点它＝点目标控件
        PlaceStrip(_holeRt, x0, x1, y0, y1);
        if (_holeRt != null && !measured) _holeRt.gameObject.SetActive(false);

        if (!measured) SetAllActive(_ringRt, false);

        PlaceBubbleNearTarget(root, y0, y1);
        // 【2026-11-25】目标矩形已量到，补显形（与 Show 的首帧收起配对）。
        // 【2026-11-26】天赋步点中节点后 _holdOverlay 期间不再显形：气泡框会挡住弹出的气泡卡。
        if (_bubbleRt != null && !_bubbleRt.gameObject.activeSelf && !_holdOverlay)
            _bubbleRt.gameObject.SetActive(true);
    }

    bool TryMeasure(out float minX, out float maxX, out float minY, out float maxY)
    {
        if (Measure(out minX, out maxX, out minY, out maxY)) return true;
        if (_target != null)
        {
            // 目标节点常被整体重建，那一帧 LayoutGroup 还没回流，强刷一次再量
            LayoutRebuilder.ForceRebuildLayoutImmediate(_target);
            return Measure(out minX, out maxX, out minY, out maxY);
        }
        return false;
    }

    /// <summary>测量诊断只打一次（瘦屏引导圈偏位排查用：把真机上的画布/相机口径发回来定位）。</summary>
    static bool _measureDiagLogged;

    bool Measure(out float minX, out float maxX, out float minY, out float maxY)
    {
        minX = maxX = minY = maxY = 0f;
        var root = transform as RectTransform;
        if (root == null || _target == null) return false;
        if (!IsVisibleHierarchy(_target.gameObject)) return false;

        // 2026-10-23 主人报「引导让点击的位置也偏了」：
        // 反变换（屏幕→引导根本地）必须用「真正渲染引导根的那个画布」的相机 ——
        // 引导根自带画布用其 worldCamera；嵌在宿主页里没有自己的画布时用宿主画布的 worldCamera；
        // Overlay 画布传 null（API 走覆盖分支）。旧逻辑兜底 ResolveUiCamera()（=Camera.main），
        // 它和引导/目标画布实际渲染相机不同时，两次坐标换算走不同投影，瘦屏/异形屏上引导圈会错位。
        var followCanvas = _target.GetComponentInParent<Canvas>();
        Camera followCam = followCanvas != null
            ? (followCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : followCanvas.worldCamera)
            : null;
        Canvas hostCanvas = _canvas != null ? _canvas : GetComponentInParent<Canvas>();
        Camera hintCam;
        if (hostCanvas == null)
            hintCam = UICanvasSetup.ResolveUiCamera();
        else if (hostCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            hintCam = null;   // 覆盖画布：null 才是它真实的屏幕映射
        else
            hintCam = hostCanvas.worldCamera != null && hostCanvas.worldCamera.isActiveAndEnabled
                ? hostCanvas.worldCamera
                : UICanvasSetup.ResolveUiCamera();
        if (followCam == null && followCanvas != null
            && followCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            followCam = hintCam;   // 目标画布是 SSC 但没绑相机：退回引导侧相机，总比 null 强
        if (followCam == null && hintCam == null && followCanvas != null
            && followCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            return false;

        var corners = new Vector3[4];
        _target.GetWorldCorners(corners);
        minX = minY = float.MaxValue;
        maxX = maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(followCam, corners[i]);
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, hintCam, out local))
                return false;
            minX = Mathf.Min(minX, local.x);
            maxX = Mathf.Max(maxX, local.x);
            minY = Mathf.Min(minY, local.y);
            maxY = Mathf.Max(maxY, local.y);
        }
        if (!_measureDiagLogged)
        {
            _measureDiagLogged = true;
            Debug.Log($"[FirstRunGuide] 测量诊断 target={_target.name} " +
                      $"follow=({followCanvas?.name},{followCanvas?.renderMode},{(followCam != null ? followCam.name : "null")}) " +
                      $"host=({hostCanvas?.name},{hostCanvas?.renderMode},{(hintCam != null ? hintCam.name : "null")}) " +
                      $"rootRect={root.rect} hole=({minX:F0},{minY:F0})-({maxX:F0},{maxY:F0}) " +
                      $"screen={Screen.width}x{Screen.height}");
        }
        return maxX > minX && maxY > minY;
    }

    void PlaceBubbleCenter(RectTransform root)
    {
        if (_bubbleRt == null) return;
        SizeBubble(root);
        // 【2026-10-29 主人拍板】只调主界面（城镇大厅）的引导气泡：0.18→0.32。
        // 本气泡只在主界面出现（CanRun 要求 IsTown+大厅可见；PlayOutro 也在主界面收尾链弹）。
        // 0.32 = TutorialHintUI 无目标横幅的既有高度（对齐参照，TutorialHintUI 未改动）；
        // 战斗/结算界面的横幅、贴目标的气泡（PlaceBubbleNearTarget）均不在本次范围，原样不动。
        _bubbleRt.anchoredPosition = new Vector2(0f, root.rect.height * 0.32f);
    }

    /// <summary>气泡贴着目标放：优先下方，下方塞不下就翻到上方，最后夹在屏幕内。</summary>
    void PlaceBubbleNearTarget(RectTransform root, float holeMinY, float holeMaxY)
    {
        if (_bubbleRt == null) return;
        SizeBubble(root);

        const float gap = 20f;
        float half = BubbleHeight * 0.5f;
        float y;
        if (_bubbleAboveOnce)
            y = holeMaxY + gap + half;   // 【2026-11-24】天赋节点步：气泡摆到节点上方
        else
        {
            y = holeMinY - gap - half;
            if (y - half < root.rect.yMin + 8f)
                y = holeMaxY + gap + half;
        }
        y = Mathf.Clamp(y, root.rect.yMin + half + 8f, root.rect.yMax - half - 8f);
        _bubbleRt.anchoredPosition = new Vector2(0f, y);
    }

    void SizeBubble(RectTransform root)
    {
        if (_bubbleRt == null) return;
        _bubbleRt.sizeDelta = new Vector2(Mathf.Max(280f, root.rect.width - BubbleSideInset * 2f), BubbleHeight);
    }

    // ============================================================
    // UI 小工具
    // ============================================================

    static void SetAllActive(RectTransform[] arr, bool on)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null) arr[i].gameObject.SetActive(on);
        }
    }

    static void PlaceStrip(RectTransform rt, float xmin, float xmax, float ymin, float ymax)
    {
        if (rt == null) return;
        float w = Mathf.Max(0f, xmax - xmin);
        float h = Mathf.Max(0f, ymax - ymin);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2((xmin + xmax) * 0.5f, (ymin + ymax) * 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.gameObject.SetActive(w > 0.5f && h > 0.5f);
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt, resetPivot: true);
    }

    static Image NewImage(Transform parent, string name, Color color)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFactory.NewImage(parent, name, color);
    }

    static Text NewText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        return t;
    }
}
