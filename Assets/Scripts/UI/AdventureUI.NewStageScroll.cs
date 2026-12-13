using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 冒险页 Newstage 章节列表的「滑动」层（2026-12-03）。
/// <para>主人 12-03 口径：prefab 摆什么就是什么，代码不改结构 → 这里在运行时补一层
/// ScrollViewport(RectMask2D + 透明 Image) / Content，把 icon 下已有的 1..8 搬进 Content，
/// di / kuang / TitleBar / icon 的属性一个不碰，只多出裁剪与滚动。</para>
/// <para>视口贴着 prefab 里的 kuang 框算：左右同框，上沿让开 TitleBar、下沿内缩避边框，
/// 主人以后挪框或挪标题都不用改代码。</para>
/// <para>【2026-12-03 框高自适应（主人拍板「保持条大小，自动铺满框内」）】主人只改 kuang 高度
/// （700→900）时，TitleBar/8 条是静态坐标不会自己跟上 → FitNewStageRowsToFrame 在包视口前把
/// TitleBar 顶到框顶、8 条在框内区间居中铺满（间距钳到 ≥ prefab 间距，框变矮不重叠）；
/// 视口下沿再顶到 DetailPanel 上沿，被面板盖住的行靠往下滑从面板后面钻出来。
/// 顺序敏感：铺满 → 缩放定位 → 包视口（视口换算 DetailPanel 要用最终缩放）。</para>
/// <para>只做滚动：不自动定位章节、不加动效；灰态与选中高亮仍归 AdventureUI.NewStage.cs。</para>
/// </summary>
public partial class AdventureUI
{
    /// <summary>运行时补的视口节点名（只在内存里，不写回 prefab）。</summary>
    const string NewStageScrollViewportName = "ScrollViewport";
    /// <summary>视口下沿在框底内侧的留白，避开边框美术（像素）。</summary>
    const float NewStageScrollBottomPad = 6f;
    /// <summary>【2026-12-03 框高自适应】视口下沿收到 DetailPanel 上沿之上时留的缝（像素）：
    /// 框体照常沉到面板后面当装饰，行只出现在面板上沿以上，往下滑再钻出来。</summary>
    const float NewStageScrollPanelPad = 2f;
    /// <summary>
    /// 整块放大后再收的比例（2026-12-03 主人「太宽了，缩小 10%」）。
    /// 1 = 铺满右侧内容区；0.9 = 在铺满基础上再收 10%（宽约屏宽 69%）。
    /// 只改这一个数，框 / 8 条 / 标题同步等比变，位置仍自动对齐容器。
    /// </summary>
    const float NewStageWidthRatio = 0.9f;

    // 【2026-12-03 主人】整块向右挪一点：章节条别挤到左侧「主线冒险」标签。
    const float NewStageRightShift = 26f;
    // 【2026-12-03 主人】框下面还有空隙，整块再往下放一点：让第 8 章露头，玩家看得出有第八章。
    const float NewStageDownShift = 22f;

    ScrollRect _newStageScroll;
    /// <summary>自己记的拖动状态（这个版本的 ScrollRect 没有公开 isDragging）。</summary>
    NewStageScrollDragState _newStageDrag;
    float _newStageFitWidth = -1f;   // 上次适配用的容器宽（尺寸没变就不重算）
    float _newStageFitKuangH = -1f;  // 【2026-12-03 框高自适应】上次适配用的 kuang 高（主人只改高度也要重算 stage.y）
    float _newStageTitleBaseSize = -1f;   // 标题原始字号（缩放后按比例重算，避免位图拉伸发糊）

    /// <summary>
    /// 幂等：首次刷新时把章节条包进可滚动视口。
    /// 已补过（同一实例再刷）/ prefab 自己带了 ScrollRect → 直接用，不重复造。
    /// </summary>
    void EnsureNewStageScroll()
    {
        if (_newStageScroll != null) return;

        var stage = transform.Find("RightContent/" + NewStageNodeName) as RectTransform;
        if (stage == null) return;

        var built = stage.Find(NewStageScrollViewportName) as RectTransform;
        if (built != null)
        {
            _newStageScroll = built.GetComponent<ScrollRect>();
            return;
        }

        // prefab 里若已经有一层 ScrollRect（主人以后自己加），认他的，不重复造。
        var existing = stage.GetComponentInChildren<ScrollRect>(true);
        if (existing != null)
        {
            _newStageScroll = existing;
            return;
        }

        var icon = stage.Find("icon") as RectTransform;
        var kuang = stage.Find("kuang") as RectTransform;
        if (icon == null || kuang == null || CountBoundNewStageRows() == 0)
        {
            Debug.LogError("[AdventureUI] Newstage 缺 icon/kuang 或章节条未绑定，滑动无法建立");
            return;
        }

        // ---- 视口矩形：与 kuang 同宽同位，上沿贴框顶（整块右侧都是列表）、下沿内缩 ----
        float kuangTop = kuang.anchoredPosition.y + kuang.sizeDelta.y * (1f - kuang.pivot.y);
        float kuangBottom = kuang.anchoredPosition.y - kuang.sizeDelta.y * kuang.pivot.y;
        // 【12-05 主人「右侧整体是滑动列表」】视口顶直接贴框顶：不再给焦点卡 /「选择章节」提示 /
        // 隐藏的 TitleBar 留位 —— 选中章的焦点内容已改为挂在列表选中行里（见 NewStageCarousel）。
        float top = kuangTop;
        float bottom = kuangBottom + NewStageScrollBottomPad;
        // 【2026-12-03 框高自适应】视口下沿顶到 DetailPanel 上沿：框体照常沉到面板后面当装饰，
        // 行只出现在面板上沿以上，往下滑再从面板后面钻出来。
        // 不收的话内容正好等于视口高 → ScrollRect 没有滚动余量，被面板盖住的行永远看不到。
        var detail = transform.Find("DetailPanel") as RectTransform;
        if (detail != null)
        {
            var cs = new Vector3[4];
            detail.GetWorldCorners(cs);   // cs[1]=左上、cs[2]=右上
            float detailTopLocal = stage.transform.InverseTransformPoint((cs[1] + cs[2]) * 0.5f).y;
            float capped = detailTopLocal + NewStageScrollPanelPad;
            if (capped > bottom) bottom = capped;
        }
        else
        {
            Debug.LogWarning("[AdventureUI] 找不到 DetailPanel，Newstage 视口不按面板上沿收（底部行会被面板盖住且滚不出来）");
        }
        if (bottom >= top - 1f) bottom = top - 1f;

        var vpGo = new GameObject(NewStageScrollViewportName, typeof(RectTransform));
        var vp = (RectTransform)vpGo.transform;
        vp.SetParent(stage, false);
        vp.anchorMin = vp.anchorMax = new Vector2(0.5f, 0.5f);
        vp.pivot = new Vector2(0.5f, 0.5f);
        vp.anchoredPosition = new Vector2(kuang.anchoredPosition.x, (top + bottom) * 0.5f);
        vp.sizeDelta = new Vector2(kuang.sizeDelta.x, top - bottom);
        vp.SetSiblingIndex(icon.GetSiblingIndex());   // 压在地块/框上、标题下

        SyncNewStageViewportToPanel();   // 【12-05 主人「第八章被下面面板挡住」】创建后立刻按当前面板位置校一次

        // 透明 Image：ScrollRect 要有 Graphic 才收得到拖动；点空白处不产生任何效果。
        var hit = vpGo.AddComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0f);
        hit.raycastTarget = true;
        vpGo.AddComponent<RectMask2D>();

        // ---- 内容包围盒（相对视口中心）：先算再建父节点，搬完不用再挪 ----
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < _newStageRows.Length; i++)
        {
            var img = _newStageRows[i];
            if (img == null) continue;
            var rt = (RectTransform)img.transform;
            var r = rt.rect;
            for (int c = 0; c < 4; c++)
            {
                float cx = (c == 0 || c == 2) ? r.xMin : r.xMax;
                float cy = (c < 2) ? r.yMin : r.yMax;
                Vector2 p = vp.InverseTransformPoint(rt.TransformPoint(new Vector3(cx, cy, 0f)));
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
        }

        // 【12-05 主人「滑动列表一上来就第四章 / 应该显示第一章」】去掉上下半屏余量：
        // 旧 pad 让首章能吸附到视口正中，代价是列表顶部留半屏空白、初始位置停在中间（看着像第四章开头）。
        // 去掉后 ClampContentY 标准 [-over, over]：初始 content 顶对齐视口顶 → 第一章就在最上面。
        var contentGo = new GameObject("Content", typeof(RectTransform));
        var content = (RectTransform)contentGo.transform;
        content.SetParent(vp, false);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
        content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(maxX - minX, maxY - minY);
        // 竖向：装得下就居中，装不下就停在顶部（第 1 章完整可见），横向始终居中。
        // 不调 verticalNormalizedPosition —— 刚 AddComponent 时 ScrollRect 的 bounds 还没算，写它会被丢。
        float contentY = content.sizeDelta.y > vp.sizeDelta.y
            ? (vp.sizeDelta.y - content.sizeDelta.y) * 0.5f
            : (minY + maxY) * 0.5f;
        content.anchoredPosition = new Vector2((minX + maxX) * 0.5f, contentY);

        // 搬进 Content：worldPositionStays=true → 屏幕位置零位移，只是多出裁剪与滚动。
        for (int i = 0; i < _newStageRows.Length; i++)
        {
            var img = _newStageRows[i];
            if (img == null) continue;
            img.transform.SetParent(content, true);
        }

        var scroll = vpGo.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = vp;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.elasticity = 0.1f;
        scroll.inertia = true;
        scroll.decelerationRate = 0.06f;   // 【12-05 主人「不太好滑动」】0.135→0.06：松手后滑得更远更顺
        scroll.scrollSensitivity = 30f;

        _newStageDrag = vpGo.AddComponent<NewStageScrollDragState>();
        _newStageScroll = scroll;
    }

    /// <summary>
    /// 【12-05 主人「第八章还是滑不上来，一直被下面的面板挡住；滑动列表的框的下限应该在面板的上面」】
    /// 视口下沿跟随 DetailPanel 最终位置：视口【下沿】必须始终在面板【上沿】之上（留 NewStageScrollPanelPad 缝）。
    /// <para>为什么需要单独一个方法：EnsureNewStageScroll 只在首次建视口时算一次下沿，而 ShowPage 的顺序是
    /// RefreshAll（含建视口）→ ApplyAdventureFit 在后面才跑 —— 瘦屏下 FitAdventureDetailPanel 会把面板
    /// 抬高（给底部导航留位），面板上沿升到视口下沿之上，视口下部整段被面板盖住，第八章滚到底永远停在面板后面。
    /// 适配跑完必须再校一次视口下沿（幂等：没变化就不写）。</para>
    /// <para>只改视口高/位，不动 kuang / 行 / 内容；标准屏下面板原位，重算结果与原值一致，零变化。</para>
    /// </summary>
    void SyncNewStageViewportToPanel()
    {
        if (_newStageScroll == null) return;
        var vp = _newStageScroll.viewport as RectTransform;
        var stage = transform.Find("RightContent/" + NewStageNodeName) as RectTransform;
        var kuang = stage != null ? stage.Find("kuang") as RectTransform : null;
        if (vp == null || kuang == null) return;

        float top = kuang.anchoredPosition.y + kuang.sizeDelta.y * (1f - kuang.pivot.y);
        float bottom = kuang.anchoredPosition.y - kuang.sizeDelta.y * kuang.pivot.y + NewStageScrollBottomPad;
        var detail = transform.Find("DetailPanel") as RectTransform;
        if (detail != null)
        {
            var cs = new Vector3[4];
            detail.GetWorldCorners(cs);   // cs[1]=左上、cs[2]=右上
            float detailTopLocal = stage.transform.InverseTransformPoint((cs[1] + cs[2]) * 0.5f).y;
            float capped = detailTopLocal + NewStageScrollPanelPad;
            if (capped > bottom) bottom = capped;
        }
        if (bottom >= top - 1f) bottom = top - 1f;

        float newY = (top + bottom) * 0.5f;
        float newH = top - bottom;
        // 幂等：目标没变就不写（避免每帧/每次刷新无谓赋值）。
        if (Mathf.Abs(vp.anchoredPosition.y - newY) < 0.5f && Mathf.Abs(vp.sizeDelta.y - newH) < 0.5f) return;
        vp.anchorMin = vp.anchorMax = new Vector2(0.5f, 0.5f);
        vp.pivot = new Vector2(0.5f, 0.5f);
        vp.anchoredPosition = new Vector2(vp.anchoredPosition.x, newY);
        vp.sizeDelta = new Vector2(vp.sizeDelta.x, newH);
    }

    /// <summary>
    /// 【2026-12-03 主人拍板】整个 Newstage 按界面比例放大：宽度铺满右侧内容区、框顶对齐容器顶，
    /// 子节点（kuang / di / 8 条 / TitleBar）跟着 localScale 等比放大，比例一点不变 —— 不是只放大图。
    /// <para>像素不写死：容器（RightContent）宽变了（换分辨率、旋转）就按新宽重算，所以是跟界面适配走的。</para>
    /// <para>只在尺寸变化时重算，避免每次刷新都写 localScale。</para>
    /// </summary>
    void FitNewStageToContainer()
    {
        var stage = transform.Find("RightContent/" + NewStageNodeName) as RectTransform;
        if (stage == null) return;
        var kuang = stage.Find("kuang") as RectTransform;
        var container = stage.parent as RectTransform;
        if (kuang == null || container == null) return;

        float baseW = kuang.rect.width;        // 预制体摆出来的基准宽（370），rect 不受 localScale 影响
        float baseH = kuang.rect.height;       // 【2026-12-03 框高自适应】高也进缓存键：主人只改高度也要重算 stage.y
        float targetW = container.rect.width;  // 右侧内容区实际宽
        if (baseW <= 0.01f || targetW <= 0.01f) return;
        if (Mathf.Abs(targetW - _newStageFitWidth) < 0.01f
            && Mathf.Abs(baseH - _newStageFitKuangH) < 0.01f) return;
        _newStageFitWidth = targetW;
        _newStageFitKuangH = baseH;

        float s = targetW / baseW * NewStageWidthRatio;
        stage.localScale = new Vector3(s, s, 1f);

        // 横向：框中心对齐容器中心；纵向：框顶对齐容器顶（只往下长，不顶出屏幕上沿）。
        // 乘了 NewStageWidthRatio 之后框比容器窄，左右自然留白，不用再单独居中算宽度。
        float topLocal = kuang.anchoredPosition.y + kuang.rect.height * (1f - kuang.pivot.y);
        stage.anchoredPosition = new Vector2(
            -kuang.anchoredPosition.x * s + NewStageRightShift,
            container.rect.height * (1f - container.pivot.y) - topLocal * s - NewStageDownShift);

        // 标题字号按同一比例重算：localScale 放大的是位图，不重算字号会糊。
        var title = stage.Find("TitleBar/ChapterTitle") as RectTransform;
        var titleText = title != null ? title.GetComponent<Text>() : null;
        if (titleText != null)
        {
            if (_newStageTitleBaseSize < 0f) _newStageTitleBaseSize = titleText.fontSize;
            titleText.fontSize = Mathf.Max(1, Mathf.RoundToInt(_newStageTitleBaseSize * s));
        }
    }

    /// <summary>
    /// 【2026-12-03 主人拍板「保持条大小，自动铺满框内」】主人只改 prefab 里 kuang 的高度（700→900）时，
    /// TitleBar 与 8 条章节行是静态坐标不会自己跟上 → 这里在包滑动视口【之前】做一次运行时适配：
    /// ① TitleBar 顶到框顶（pivot (0.5,1)，y=框顶；x 留 prefab 值 —— prefab 里单独挪标题 y 不再生效，要挪就挪框顶）；
    /// ② 8 条先在「框顶 → 框底+6」区间按 prefab 行高铺一遍当初始值；
    ///    【12-05】真正的行高（选中行 = 焦点卡高）由 NewStageCarousel.ApplyNewStageListFocus
    ///    包完视口后在 Content 坐标系里重排，这里只保证包裹前 bbox 合理。
    /// 只在首次包视口前生效（包完行已搬进 Content，坐标系不同不能再按 icon 局部摆）；
    /// prefab 一个字节不改，主人以后只拖框高，标题与列表自动铺满。
    /// </summary>
    void FitNewStageRowsToFrame()
    {
        if (_newStageScroll != null) return;   // 已包视口：行归 Content 坐标系管，不再动
        var stage = transform.Find("RightContent/" + NewStageNodeName) as RectTransform;
        if (stage == null) return;
        var kuang = stage.Find("kuang") as RectTransform;
        var title = stage.Find("TitleBar") as RectTransform;
        if (kuang == null || title == null) return;

        int bound = CountBoundNewStageRows();
        if (bound < 2) return;
        var rows = new List<RectTransform>(bound);
        for (int i = 0; i < _newStageRows.Length; i++)
            if (_newStageRows[i] != null) rows.Add((RectTransform)_newStageRows[i].transform);
        rows.Sort((a, b) => a.anchoredPosition.y.CompareTo(b.anchoredPosition.y));   // 底→顶

        // 标题贴框顶（titleBottom 与 EnsureNewStageScroll 同口径：sizeDelta×pivot，不引入第二套数字）
        float kuangTop = kuang.anchoredPosition.y + kuang.sizeDelta.y * (1f - kuang.pivot.y);
        float kuangBottom = kuang.anchoredPosition.y - kuang.sizeDelta.y * kuang.pivot.y;
        title.anchoredPosition = new Vector2(title.anchoredPosition.x, kuangTop);

        // 行父节点（icon）必须是点锚，局部换算才成立；prefab 结构变了就报出来，不静默
        var rowParent = rows[0].transform.parent as RectTransform;
        if (rowParent == null || rowParent.anchorMin != rowParent.anchorMax)
        {
            Debug.LogWarning("[AdventureUI] Newstage 章节行的父节点不是点锚（prefab 结构变了？），框内铺满跳过（标题仍贴框顶）");
            return;
        }
        float parentY = rowParent.anchoredPosition.y;

        float rowH = rows[0].rect.height;
        // 【12-05 主人「右侧整体是滑动列表」】不再给焦点卡 /「选择章节」提示留位：
        // 行从框顶铺起；选中行的焦点卡高度由 NewStageCarousel 包完视口后按行重排决定。
        float interiorTop = kuangTop;
        float interiorBottom = kuangBottom + NewStageScrollBottomPad;
        float span = interiorTop - interiorBottom;
        float fillPitch = (span - rowH) / (rows.Count - 1);
        // 行距 = 框内铺满间距（下限钳一行高防重叠）；首行顶对齐见下方 rowTop。
        float pitch = Mathf.Max(fillPitch, rowH + 2f);
        // 【12-04 主人「列表最上面第一章被裁一半」】旧口径 centerY + (i-3.5)*pitch 是「居中铺满」：
        // pitch 被下限 rowH+2 撑大后，8 行总高超框，首行顶被顶到视口上沿之上 → 第一章裁一半。
        // 改为「顶对齐」：第一行（rows 已按 y 升序=底→顶，最后一项是第 1 章）顶边贴 interiorTop，
        // 其余依次向下排；超出的底部行靠滚动看，不再把首行挤出视口。
        float rowTop = interiorTop;
        for (int i = 0; i < rows.Count; i++)
        {
            float y = rowTop - (rows.Count - 1 - i) * pitch - rowH * 0.5f;
            var p = rows[i].anchoredPosition;
            rows[i].anchoredPosition = new Vector2(p.x, y - parentY);
        }
    }

    int CountBoundNewStageRows()
    {
        int n = 0;
        for (int i = 0; i < _newStageRows.Length; i++)
            if (_newStageRows[i] != null) n++;
        return n;
    }
}

/// <summary>
/// 记录 Newstage 章节列表是否正在被拖动。
/// <para>团结这版 ScrollRect 没有公开的拖动状态，又不能让点击落到别的系统上，
/// 只能在同一节点的拖动链路上自己打标记。</para>
/// <para>时机：松手那一帧 Button 的 pointerUp/click 比 ScrollRect 的 OnEndDrag 先到，
/// 所以点击里读到 Dragging==true 就能拦住「滑一下顺手进章节」。</para>
/// </summary>
public class NewStageScrollDragState : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public bool Dragging;
    float _lastDragTick;

    public void OnBeginDrag(PointerEventData eventData) { Dragging = true; _lastDragTick = Time.unscaledTime; }
    public void OnDrag(PointerEventData eventData) { _lastDragTick = Time.unscaledTime; }
    public void OnEndDrag(PointerEventData eventData) { Dragging = false; }

    // 拖动中被隐藏/销毁（切页签、关面板）时复位，避免标记卡住把后续点击全吞掉。
    void OnDisable() { Dragging = false; }

    /// <summary>
    /// 当前是否在拖。1.5 秒收不到任何拖动事件（切后台、来电把 OnEndDrag 丢了）就当已结束，
    /// 否则一次意外就把章节条的点击永久吞掉。
    /// </summary>
    public bool IsDraggingNow
    {
        get
        {
            if (Dragging && Time.unscaledTime - _lastDragTick > 1.5f) Dragging = false;
            return Dragging;
        }
    }
}
