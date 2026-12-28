using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 佣兵抽奖池 UI · 列表结构（2026-12-28 主人拍板「未获得和已获得标题不要移动，只有佣兵列表上下滑动」）：
/// <para>① top 招募池（ScrollIco/PoolHead/PoolCount/PoolGrid 五槽）<b>固定不动</b>，代码只填头像/名字；</para>
/// <para>② 上下两块<b>各自独立滚动</b>：center/OwnedScroll（已获得卡）+ down/LockedScroll（未获得卡）；</para>
/// <para>③ 两个段头（yiyongyou/OwnedHead/jiantou/PoolCount1 与 weiyongyou/LockedHead）留在 center/down 上
///        <b>不随列表滚动</b>，每刷按块位置摆一次；分割线隐藏；</para>
/// <para>④ 已获得块高度按卡数自适应（0 张时只留段头），最多占可用区 <see cref="OwnedViewportMaxShare"/>，
///        未获得块吃掉剩余高度，最少保证能看到大半行卡。</para>
/// </summary>
public partial class MercDrawPoolUI
{
    // —— 列表区（center 局部坐标；center 是 100×100 壳、pivot 0.5，与 Panel 中心同轴，数值即面板坐标）——
    // 顶不写死：搭列表时量招募池五槽（含名字牌下垂）最低沿，再留 PoolToListGap；底沿用预制体原 LockedScroll 底。
    const float ListViewBottomY = -485f;
    const float ListViewWidth = 634f;
    const float PoolToListGap = 12f;     // 招募池最低沿与列表区顶的间隙

    // 【2026-12-28 主人要求「间隔再大点 / 立绘挡住上面名字」】行距按「上排名字牌外凸 + 下排立绘外凸 + 净空」计算，
    // 不再只按卡框高度；下面几个值是额外净空。
    const float RowGap = 11.52f;                 // 上排名字牌底与下排立绘顶之间的净空（2026-12-28 主人两轮「减40%」：32 → 19.2 → 11.52）
    const float GapSection = 48f;                // 已获得块与未获得块之间的间隔（原 24 → 40 → 48）
    const float HeadToCardsGap = 22f;            // 段头与其下滚动视口的间隔（原 8 → 16 → 22）
    const float RarityGroupGap = 14.4f;          // 未获得列表传奇/稀有/普通三组之间的额外间隔（2026-12-28 同减 40%：24 → 14.4）
    const float CardTopPad = 10f;                // 首行立绘最高点离视口顶的净空（防「头部出了滑动列表」被裁）
    const float CardMinViewportHeight = 150f;    // 未获得区再矮也保留约大半个卡框，避免整个列表消失
    const float OwnedViewportMaxShare = 0.55f;   // 已获得块最多占「可用区」的比例

    /// <summary>一段固定段头：节点 + 原始摆位 + 量到的簇高（center 局部）。段头不随列表滚动，只整体平移。</summary>
    class HeadCluster
    {
        public readonly List<RectTransform> nodes = new List<RectTransform>();
        public readonly List<Vector2> basePos = new List<Vector2>();
        public float h;
        public float baseTop;
        public bool ready;
    }

    readonly HeadCluster _ownedHead = new HeadCluster();
    readonly HeadCluster _lockedHead = new HeadCluster();

    Transform _restructurePanel;
    bool _masterReady;
    RectTransform _center;
    RectTransform _ownedViewport;
    RectTransform _lockedViewport;
    RectTransform _ownedScrollContent;
    RectTransform _lockedScrollContent;
    ScrollRect _masterScroll;     // 已获得区滚动（Open 回顶用）
    ScrollRect _lockedScroll;     // 未获得区滚动（Open 回顶用）
    float _listTopY;              // 列表区顶（center 局部）

    /// <summary>
    /// 一次性搭好列表结构。【调用前提】Root 已激活（Open 先 SetActive(true)），否则放弃下次重试。
    /// 只做：丢分割线 / 启用两块滚动 / 视口与 Content 规整 / 量两段头。top 招募池一律不碰。
    /// </summary>
    void SetupMasterList(Transform panel)
    {
        if (_root == null || !_root.activeInHierarchy)
        {
            Debug.LogError("[MercDrawPoolUI] 列表搭建时 Root 未激活 → 本次放弃，下次打开重试");
            return;
        }

        _center = panel.Find("center") as RectTransform;
        var down = _center != null ? _center.Find("down") as RectTransform : null;
        _ownedViewport = _center != null ? _center.Find("OwnedScroll") as RectTransform : null;
        _lockedViewport = down != null ? down.Find("LockedScroll") as RectTransform : null;
        _ownedScrollContent = _ownedViewport != null ? _ownedViewport.Find("Content") as RectTransform : null;
        _lockedScrollContent = _lockedViewport != null ? _lockedViewport.Find("Content") as RectTransform : null;
        if (_center == null || down == null || _ownedViewport == null || _lockedViewport == null
            || _ownedScrollContent == null || _lockedScrollContent == null)
        {
            Debug.LogError("[MercDrawPoolUI] 列表缺节点 center/down/OwnedScroll/LockedScroll/Content → 保持预制体原样");
            return;
        }

        // 1) 合并大滚动时代的分隔线与旧停用状态作废：两块滚动都启用（2026-12-28 拍板还原成上下两块）
        var divider = _center.Find("分割线");
        if (divider != null) divider.gameObject.SetActive(false);
        _ownedViewport.gameObject.SetActive(true);
        _lockedViewport.gameObject.SetActive(true);
        _masterScroll = _ownedViewport.GetComponent<ScrollRect>();
        _lockedScroll = _lockedViewport.GetComponent<ScrollRect>();

        // 未获得滚动区（自带深色底）挪到段头前面：否则它会把「未获得佣兵」标题整块盖住
        _lockedViewport.SetAsFirstSibling();

        // 2) 视口统一「锚顶边、宽 634、向下定高」；Content 顶拉伸铺满视口宽，高度每刷重算
        NormalizeViewport(_ownedViewport);
        NormalizeViewport(_lockedViewport);
        NormalizeContent(_ownedScrollContent);
        NormalizeContent(_lockedScrollContent);

        Canvas.ForceUpdateCanvases();

        // 3) 列表区顶 = 招募池五槽最低沿（含名字牌）再留间隙
        _listTopY = PoolLowestY(_center) - PoolToListGap;

        // 4) 两段头只量一次（激活状态下量得准），之后每刷按块位置整体平移，不随列表滚
        CollectHead(_ownedHead, new[]
        {
            _center.Find("yiyongyou") as RectTransform,
            _center.Find("OwnedHead") as RectTransform,
            _center.Find("jiantou") as RectTransform,
            _center.Find("PoolCount1") as RectTransform,
        }, "已获得段头");
        CollectHead(_lockedHead, new[]
        {
            down.Find("weiyongyou") as RectTransform,
            down.Find("LockedHead") as RectTransform,
        }, "未获得段头");

        MeasureCardMetrics(_ownedScrollContent);

        Canvas.ForceUpdateCanvases();
        _masterReady = true;
        if (_masterScroll != null) _masterScroll.verticalNormalizedPosition = 1f;
        if (_lockedScroll != null) _lockedScroll.verticalNormalizedPosition = 1f;

#if UNITY_EDITOR
        _flowChecked = false;
#endif
    }

    static void NormalizeViewport(RectTransform vp)
    {
        vp.anchorMin = new Vector2(0.5f, 1f);
        vp.anchorMax = new Vector2(0.5f, 1f);
        vp.pivot = new Vector2(0.5f, 1f);
    }

    static void NormalizeContent(RectTransform content)
    {
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
    }

    /// <summary>招募池五槽的最低沿（center 局部 y，含名字牌下垂；量不到退回 69 = 预制体原段头顶沿）。</summary>
    float PoolLowestY(Transform center)
    {
        float lowest = float.MaxValue;
        bool any = false;
        for (int i = 0; i < _poolSlots.Count; i++)
        {
            var rt = _poolSlots[i] != null ? _poolSlots[i].transform as RectTransform : null;
            if (rt == null) continue;
            EatBottom(rt, center, ref lowest, ref any);
            var namebg = rt.Find("namebg") as RectTransform;
            if (namebg != null) EatBottom(namebg, center, ref lowest, ref any);
        }
        return any ? lowest : 69f;
    }

    static void EatBottom(RectTransform rt, Transform center, ref float lowest, ref bool any)
    {
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        var local = center.InverseTransformPoint((c[0] + c[3]) * 0.5f);  // 底边中点
        if (local.y < lowest) lowest = local.y;
        any = true;
    }

    /// <summary>量一段固定段头：记录各节点原 anchoredPosition 与簇顶/簇高（center 局部）。缺节点打 Error（不静默）。</summary>
    void CollectHead(HeadCluster cluster, RectTransform[] nodes, string label)
    {
        cluster.nodes.Clear();
        cluster.basePos.Clear();
        cluster.ready = false;
        var missing = new List<string>();
        float top = float.MinValue, bottom = float.MaxValue;
        for (int i = 0; i < nodes.Length; i++)
        {
            var rt = nodes[i];
            if (rt == null)
            {
                missing.Add("第" + (i + 1) + "个节点");
                continue;
            }
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            float t = _center.InverseTransformPoint(c[1]).y;   // [1] = 左上
            float b = _center.InverseTransformPoint(c[0]).y;   // [0] = 左下
            if (t > top) top = t;
            if (b < bottom) bottom = b;
            cluster.nodes.Add(rt);
            cluster.basePos.Add(rt.anchoredPosition);
        }
        if (missing.Count > 0)
            Debug.LogError("[MercDrawPoolUI] " + label + "缺节点: " + string.Join(", ", missing.ToArray()) + " → 按剩余节点搭建");
        if (cluster.nodes.Count == 0) return;
        cluster.h = Mathf.Max(0f, top - bottom);
        cluster.baseTop = top;
        cluster.ready = true;
    }

    /// <summary>把一簇段头整体挪到指定簇顶（center 局部 y）。段头父级（center/down）与 center 同缩放，直接改 anchoredPosition。</summary>
    void PlaceHead(HeadCluster cluster, float topY)
    {
        if (cluster == null || !cluster.ready || _center == null) return;
        float worldDelta = (topY - cluster.baseTop) * _center.lossyScale.y;
        for (int i = 0; i < cluster.nodes.Count; i++)
        {
            var rt = cluster.nodes[i];
            if (rt == null) continue;
            var p = rt.parent as RectTransform;
            float k = p != null ? p.lossyScale.y : 1f;
            if (Mathf.Abs(k) < 0.0001f) continue;
            rt.anchoredPosition = cluster.basePos[i] + new Vector2(0f, worldDelta / k);
        }
    }

    /// <summary>摆一块滚动视口：顶边 = topLocalY（center 局部），高 = height（向下）。</summary>
    static void SetViewport(RectTransform vp, float topLocalY, float height)
    {
        var p = vp != null ? vp.parent as RectTransform : null;
        if (p == null) return;
        vp.anchoredPosition = new Vector2(0f, topLocalY - p.rect.yMax);
        vp.sizeDelta = new Vector2(ListViewWidth, Mathf.Max(0f, height));
    }

    /// <summary>
    /// 按已获得卡数摆上下两块（每刷一次）：段头固定不动，只钉位置；两块视口高度按内容自适应，各自独立滚动。
    /// </summary>
    void ApplyListLayout(int ownedCount)
    {
        if (!_masterReady) return;
        float areaH = Mathf.Max(0f, _listTopY - ListViewBottomY);

        // 已获得块要几行；卡多时封顶在可用区的一定比例，把剩下的高度让给未获得块。
        // 高度按「首行顶部外凸 + 行距 + 末行名字牌外凸」算，和真正建卡同一套度量。
        float need = ownedCount > 0 ? CardRowsHeight(ownedCount) : 0f;
        float chrome = _ownedHead.h + HeadToCardsGap + GapSection + _lockedHead.h + HeadToCardsGap;
        float cap = Mathf.Max(0f, (areaH - chrome) * OwnedViewportMaxShare);
        float ownedH = Mathf.Min(need, cap);

        PlaceHead(_ownedHead, _listTopY);
        float ownedTop = _listTopY - _ownedHead.h - HeadToCardsGap;
        SetViewport(_ownedViewport, ownedTop, ownedH);

        // 未获得段头钉在已获得块之下，未获得视口接到底（至少留大半行，方便看出还能滚）
        float lockedHeadTop = ownedTop - ownedH - GapSection;
        PlaceHead(_lockedHead, lockedHeadTop);
        float lockedTop = lockedHeadTop - _lockedHead.h - HeadToCardsGap;
        float lockedH = Mathf.Max(CardMinViewportHeight, lockedTop - ListViewBottomY);
        SetViewport(_lockedViewport, lockedTop, lockedH);
    }

    /// <summary>按占用高度算 content 高（至少撑满视口）。</summary>
    static void LayoutContent(RectTransform content, float used)
    {
        if (content == null) return;
        float viewH = content.parent != null ? content.parent.GetComponent<RectTransform>().rect.height : 0f;
        content.sizeDelta = new Vector2(0f, Mathf.Max(used, viewH));
    }

    /// <summary>内容变矮后把越界的滚动位置拉回合法区间（不然会停在空白处直到玩家再拖一次）。</summary>
    static void ClampScrollTop(ScrollRect sr)
    {
        if (sr == null) return;
        sr.verticalNormalizedPosition = Mathf.Clamp01(sr.verticalNormalizedPosition);
    }

#if UNITY_EDITOR
    static bool _flowChecked;
    /// <summary>布局自检（每次打开跑一次）：卡片世界矩形与所在区滚动视口横向无交集 = 渲染必空，当场报错给数字。</summary>
    void CheckFlowLayout()
    {
        if (_flowChecked || !_masterReady) return;
        _flowChecked = true;
        CheckRegion(_ownedScrollContent, _ownedCards, "已获得");
        CheckRegion(_lockedScrollContent, _lockedCards, "未获得");
    }

    static void CheckRegion(RectTransform content, List<GameObject> cards, string label)
    {
        if (content == null || content.parent == null) return;
        var view = content.parent as RectTransform;
        if (view == null) return;
        var vc = new Vector3[4];
        view.GetWorldCorners(vc);
        if (vc[2].x - vc[0].x < 1f)
        {
            Debug.Log("[MercDrawPoolUI] " + label + "区视口宽为 0（视口高 0 属正常）");
            return;
        }
        float minX = float.MaxValue, maxX = float.MinValue;
        bool any = false;
        for (int i = 0; i < cards.Count; i++)
        {
            var rt = cards[i] != null ? cards[i].transform as RectTransform : null;
            if (rt == null) continue;
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            any = true;
            minX = Mathf.Min(minX, c[0].x);
            maxX = Mathf.Max(maxX, c[2].x);
        }
        if (!any) return;   // 该区没卡（如 0 张已获得），正常
        bool xOverlap = minX < vc[2].x && maxX > vc[0].x;
        Debug.Log("[MercDrawPoolUI] " + label + "区自检：卡 x[" + minX.ToString("F0") + "," + maxX.ToString("F0")
            + "]，视口 x[" + vc[0].x.ToString("F0") + "," + vc[2].x.ToString("F0") + "]"
            + (xOverlap ? "（横向有交集，正常）" : " ←【横向无交集：卡全在视口侧外，显示必错】"));
        if (!xOverlap)
            Debug.LogError("[MercDrawPoolUI] " + label + "区卡片整体在视口侧外 → 按上面数字定位");
    }
#endif
}
