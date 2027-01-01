using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>佣兵雇佣队列 UI · 列表卡克隆建卡（Panel/Slot 为模板，点卡一次直接弹详情弹窗）与角色图标。</summary>
public partial class MercDrawPoolUI : MonoBehaviour
{
    // ============================================================
    // 模板克隆建卡（2026-10-15 主人拍板：已拥有/未拥有直接复制 top 卡组模板）
    // ============================================================

    /// <summary>列表卡模板（Panel/Slot，BindFromHierarchy 绑定时已隐藏；缺失由 BuildTemplateCards 报错）。</summary>
    GameObject CardTemplate() => _listTemplate;

    /// <summary>
    /// 卡的【视觉尺寸】= 模板 sizeDelta × 模板 localScale，全部取局部序列化值，不做世界测量推算。
    /// （2026-10-16 主人拍板：列表卡必须和招募池槽位一模一样大，只复制 Slot0、只换头像和名字。）
    /// </summary>
    static Vector2 TemplateVisualSize(RectTransform tmpl)
    {
        if (tmpl == null) return new Vector2(120f, 180f);
        var s = tmpl.sizeDelta;
        var sc = tmpl.localScale;
        return new Vector2(Mathf.Abs(s.x * sc.x), Mathf.Abs(s.y * sc.y));
    }

    /// <summary>
    /// 列距：读 top 池 Slot0→Slot1 在【同一父级】里的 anchoredPosition.x 差（主人摆的槽位中心距），
    /// 再按父级→Content 的缩放比换算；读不到退回 卡视觉宽 + GridGap。纯局部值，不做世界测量。
    /// </summary>
    static float TemplateColPitch(GameObject tmpl, RectTransform content, float fallback)
    {
        var s0 = tmpl != null ? tmpl.transform as RectTransform : null;
        var s1 = tmpl != null && tmpl.transform.parent != null
            ? tmpl.transform.parent.Find("Slot1") as RectTransform : null;
        if (s0 == null || s1 == null || content == null) return fallback;
        float parentK = s0.parent.lossyScale.x / content.lossyScale.x;
        if (parentK < 0.0001f || content.lossyScale.x < 0.0001f) return fallback;
        float pitch = Mathf.Abs(s1.anchoredPosition.x - s0.anchoredPosition.x) * parentK;
        return pitch > 1f ? pitch : fallback;
    }

    /// <summary>名字牌（namebg）伸出卡框底边的距离（Content 局部；没伸出返回 0）—— 行距要用它，否则下一行压名字。</summary>
    float _cardNameDrop;
    /// <summary>立绘遮罩（Iconmask）高出卡框顶边的距离（Content 局部）—— 下一行立绘会往上伸，行距必须把它算进去。</summary>
    float _cardTopOverhang;
    /// <summary>卡框视觉高（Content 局部）。</summary>
    float _cardFrameH = 180f;
    /// <summary>相邻两行「卡框顶」的间距 = 卡框高 + 名字牌外凸 + 下排立绘外凸 + 净空。</summary>
    float _cardRowPitch = 240f;
    /// <summary>第一行卡框顶距 Content 顶的距离（含首行立绘外凸 + 顶部净空）。</summary>
    float _cardFirstFrameTop = 40f;
    /// <summary>末行名字牌底到 Content 底的留白。</summary>
    const float ContentBottomPad = 12f;
    bool _cardMetricsReady;

    /// <summary>
    /// 量模板真实外凸尺寸（【2026-12-28 主人截图】下一排立绘顶会伸进上一排名字牌，
    /// 首行立绘顶也会被视口裁掉，所以行距/首行偏移都不能只按 200×300 卡框算）。
    /// 测量时临时激活模板：隐藏节点的 WorldCorners/布局可能还是旧值，量完立刻还原隐藏。
    /// </summary>
    void MeasureCardMetrics(RectTransform content)
    {
        var tmplGo = CardTemplate();
        var tmpl = tmplGo != null ? tmplGo.GetComponent<RectTransform>() : null;
        if (tmpl == null || content == null) return;
        bool wasActive = tmplGo.activeSelf;
        tmplGo.SetActive(true);
        Canvas.ForceUpdateCanvases();
        try
        {
            var visual = TemplateVisualSize(tmpl);
            _cardFrameH = visual.y;
            float ky = content.lossyScale.y;
            if (ky < 0.0001f) return;

            var cardCorners = new Vector3[4];
            tmpl.GetWorldCorners(cardCorners);
            float cardBottomY = cardCorners[0].y;
            float cardTopY = cardCorners[1].y;

            var nameBg = tmplGo.transform.Find("namebg") as RectTransform;
            if (nameBg != null)
            {
                var nb = new Vector3[4];
                nameBg.GetWorldCorners(nb);
                _cardNameDrop = Mathf.Max(0f, (cardBottomY - nb[0].y) / ky);
            }
            else _cardNameDrop = 0f;

            // 立绘实际会伸出卡框的部分以 Iconmask 为准（Icon 在遮罩内，超出部分被裁掉）
            var mask = tmplGo.transform.Find("Iconmask") as RectTransform;
            if (mask != null)
            {
                var mc = new Vector3[4];
                mask.GetWorldCorners(mc);
                _cardTopOverhang = Mathf.Max(0f, (mc[1].y - cardTopY) / ky);
            }
            else _cardTopOverhang = 0f;

            _cardRowPitch = _cardFrameH + _cardNameDrop + _cardTopOverhang + RowGap;
            _cardFirstFrameTop = CardTopPad + _cardTopOverhang;
            _cardMetricsReady = true;
        }
        finally
        {
            tmplGo.SetActive(wasActive);
        }
    }

    /// <summary>n 行卡片占用的 Content 高度（含首行顶部外凸和末行名字牌外凸），供 Flow 算视口高度。</summary>
    float CardRowsHeight(int cardCount)
    {
        if (cardCount <= 0) return 0f;
        int rows = Mathf.CeilToInt(cardCount / (float)GridCols);
        return _cardFirstFrameTop + (rows - 1) * _cardRowPitch + _cardFrameH + _cardNameDrop + ContentBottomPad;
    }

    /// <summary>
    /// 克隆模板建一列表卡：按稀有度排好序传入，**5 列**网格（与 top 池同宽同口径，整行居中）。
    /// 【2026-12-28】startY = 第一行卡框顶距 Content 顶的距离；行距含上排名字牌与下排立绘的外凸量。
    /// 【尺寸铁律 2026-10-16】克隆卡显式复制 Slot0 的 sizeDelta/localScale/锚点/pivot，
    /// 视觉与招募池槽位分毫不差；代码只写位置 + 换头像/名字。返回末行名字牌底的 y。
    /// </summary>
    float BuildTemplateCards(RectTransform content, List<string> orderedIds, bool owned, float startY)
    {
        if (content == null || orderedIds == null || orderedIds.Count == 0) return startY;
        var tmplGo = CardTemplate();
        var tmpl = tmplGo != null ? tmplGo.GetComponent<RectTransform>() : null;
        if (tmpl == null || tmplGo.transform.Find("Iconmask") == null)
        {
            Debug.LogError("[MercDrawPoolUI] 找不到列表卡模板 Panel/Slot（含 Iconmask），列表无法建卡");
            return startY;
        }
        if (!_cardMetricsReady) MeasureCardMetrics(content);
        tmplGo.SetActive(false);   // 模板本体强制隐藏（每次重建前再按一遍，防开窗时亮着演示位）

        Vector2 visual = TemplateVisualSize(tmpl);
        float pitchX = TemplateColPitch(tmplGo, content, visual.x + GridGap);
        float rowPitch = _cardRowPitch;
        int cols = GridCols;
        float cw = content.rect.width;
        if (cw < 100f) cw = ListViewWidth;               // 布局未跑时按大滚动视口宽兜底（只影响首帧居中）
        float rowW = (cols - 1) * pitchX + visual.x;
        float x0 = Mathf.Max(0f, (cw - rowW) * 0.5f);
        float halfW = visual.x * 0.5f;
        float halfH = visual.y * 0.5f;

        for (int i = 0; i < orderedIds.Count; i++)
        {
            int col = i % cols;
            int row = i / cols;
            bool hasDef = MercRosterDefs.TryGetByHireId(orderedIds[i], out var def);
            // 【2026-10-23 主人拍板】优先复用池里的卡，池空才 Instantiate（刷新不再全量重建）
            var card = TakeCard(owned ? _ownedCardPool : _lockedCardPool, tmplGo);
            card.SetActive(true);   // 模板是隐藏的，克隆体/复用体都要点亮
            card.name = owned ? "OwnedCard" : "LockedCard";
            card.transform.SetParent(content, false);
            var crt = card.GetComponent<RectTransform>();
            // 显式复制模板几何（与 Slot0 完全一致：200×300 @ scale0.6 = 120×180 视觉）
            crt.anchorMin = new Vector2(0.5f, 1f);
            crt.anchorMax = new Vector2(0.5f, 1f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = tmpl.sizeDelta;
            crt.localScale = tmpl.localScale;
            // 卡中心定位（anchor 参考点=Content 顶边中点）；startY 是该行卡框顶
            crt.anchoredPosition = new Vector2(
                -cw * 0.5f + x0 + col * pitchX + halfW,
                -(startY + row * rowPitch + halfH));
            FillTemplateCard(card, orderedIds[i], def, hasDef, owned);
            if (owned) _ownedCards.Add(card);
            if (owned) _ownedCardRects[orderedIds[i]] = crt;   // 【2026-11-16】换人箭头气泡指卡用
            else _lockedCards.Add(card);
        }
    /// <summary>取一张列表卡：复用池里有就拿出来（内容随后由 FillTemplateCard 全量重填），没有才克隆模板。</summary>
    static GameObject TakeCard(List<GameObject> pool, GameObject tmplGo)
    {
        if (pool != null)
        {
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                var reuse = pool[i];
                pool.RemoveAt(i);
                if (reuse != null) return reuse;
            }
        }
        return Object.Instantiate(tmplGo);
    }

        int rows = (orderedIds.Count + cols - 1) / cols;
        float lastFrameTop = startY + (rows - 1) * rowPitch;
        return lastFrameTop + visual.y + _cardNameDrop;
    }

    /// <summary>
    /// 模板克隆卡填数据（【2026-10-16 主人拍板】只复制 Slot，只替换头像和名字，
    /// 不换框、不换职业徽记、不改任何尺寸）：隐藏池专用 quxiao / suo；
    /// 立绘（GetStand 全身，null 则不显示，不造图）、名字、点击事件（点卡一次直接弹详情弹窗）。
    /// </summary>
    /// <param name="hasDef">花名册是否查到该佣兵（Def 是 struct，用 TryGet 返回值判断，不能比 null）。</param>
    void FillTemplateCard(GameObject card, string hireId, MercRosterDefs.Def def, bool hasDef, bool owned)
    {
        var qx = card.transform.Find("quxiao");
        if (qx != null) qx.gameObject.SetActive(false);
        var suo = card.transform.Find("suo");
        if (suo != null) suo.gameObject.SetActive(false);

        // 【2026-11-09】羁绊角标：列表卡左上角，与战斗内佣兵头像左上角同款（共用 BondBadge 出口）。
        // 卡片走 _ownedCardPool 复用，Apply 内每轮显式复位显隐，不残留、不重复叠。
        BondBadge.Apply(card.GetComponent<RectTransform>(), hireId);

        // 【2026-10-16 主人拍板】列表卡边框按稀有度换三档卡框（传奇金 / 稀有蓝 / 普通银，
        // 与池格同款：Resources/Art/UI/Tavern/酒馆头像/，唯一入口 MercHireSession.LoadTavernCardFrame）。
        // 模板根图就是卡框（Sliced）；首版误用三选一高卡插画底（frame_common 等，219×789），
        // 压到 200×300 上半身像下面会空一行——主人 22:56 截图指出，已换同款框。
        // 【2026-10-17 主人拍板】已上阵（已在雇佣队列）的已获得卡灰显；未入队的正常亮
        bool inQueue = owned && _picked.Contains(hireId);

        var cardImg = card.GetComponent<Image>();
        if (cardImg != null)
        {
            var frameSp = hasDef ? MercHireSession.LoadTavernCardFrame(def.Rarity) : null;
            if (frameSp != null)
            {
                cardImg.sprite = frameSp;
                cardImg.type = Image.Type.Sliced;
                cardImg.color = Color.white;
            }
            else
            {
                Debug.LogError("[MercDrawPoolUI] 列表卡换稀有度框失败：hireId=" + hireId
                    + "（hasDef=" + hasDef + "，酒馆卡框图加载为空）");
            }
        }

        // 已上阵的卡框整体压灰一档（稀有度框图不变，只调色；与未入队的已获得卡区分）
        if (inQueue && cardImg != null)
            cardImg.color = new Color(0.72f, 0.72f, 0.72f, 1f);

        var icon = card.transform.Find("Iconmask/Icon")?.GetComponent<Image>();
        // 【2026-10-16 主人纠正】卡上放全身立绘（GetStand），不是头像；尺寸/取景保持模板原样
        var sp = MercPortraitSprites.GetStand(hireId);
        if (sp == null && !string.IsNullOrEmpty(def.AssetId)) sp = MercPortraitSprites.GetStand(def.AssetId);
        if (icon != null)
        {
            icon.sprite = sp;
            icon.enabled = sp != null;
            // 【2026-11-07 主人拍板「不要加材质球效果 只是把颜色给到全黑就行」】
            // 未获得卡不挂任何材质球：传奇流光材质不带 UI Mask 的 stencil，挂上后 Iconmask
            // 裁剪失效，立绘的腿脚会画到卡框外（主人报的「下面的脚都露出来了」）。
            // 已获得（含已上阵）的传奇立绘仍走 ApplyPortraitShine 单一出口，每次刷新按稀有度复位。
            MercRarityFx.ApplyPortraitShine(icon, owned ? hireId : null);
            // 未获得=纯黑；已上阵=立绘压灰一档；未入队的已获得=正常亮（2026-10-17 主人拍板）
            icon.color = !owned ? Color.black
                : inQueue ? new Color(0.45f, 0.45f, 0.45f, 1f)
                : Color.white;
            // 【2026-10-16 主人拍板】只替换形象，尺寸/取景一律保持模板原样（主人已调好），不做适配
        }

        var nameT = card.transform.Find("namebg/Name")?.GetComponent<Text>();
        // 【2026-10-18 主人拍板】未获得也显示佣兵名字（真名），缺数据才回落「未获得」
        // 【2026-10-20 主人拍板】名字颜色与稀有度对齐（全局唯一色表 RarityPalette），
        // 与上方队列上阵格同口径——不再吃模板序列化色（模板是紫的，上阵格是白的，两边不一致）
        if (nameT != null)
        {
            nameT.text = hasDef && !string.IsNullOrEmpty(def.Name) ? def.Name : "未获得";
            if (hasDef) nameT.color = RarityPalette.Get(def.Rarity);
        }

        // 【2026-10-16 主人拍板】名字底牌也按稀有度换三档图（传奇/稀有/普通名字框，与卡框同目录），
        // 只换图不代码改色；取不到报错不静默。
        var nameBgImg = card.transform.Find("namebg")?.GetComponent<Image>();
        var namePlate = hasDef ? MercHireSession.LoadTavernNamePlate(def.Rarity) : null;
        if (nameBgImg != null && namePlate != null)
        {
            nameBgImg.sprite = namePlate;
            nameBgImg.type = Image.Type.Sliced;
            nameBgImg.color = Color.white;
        }
        else if (hasDef)
        {
            Debug.LogError("[MercDrawPoolUI] 列表卡换稀有度名字底牌失败：hireId=" + hireId
                + "（namebg 图加载为空）");
        }

        // 2026-10-16 主人拍板：已获得里在队的佣兵，卡片正中「已入队」标，避开右上角升阶提示（原「已上架」，2026-10-17 改名）；2026-11-08 去底色只写字、淡黄字样式照三选一界面；文案与字号按 2026-11-08 主人当场指令改回「已入队」并调大
        // 【2026-11-09】列表卡走 _ownedCardPool 复用（RecycleCards 只隐藏不销毁），旧标会随卡留下来；
        // MakeText 每次都 new 一个同名节点，未入队时不隐藏就残留、反复刷新还会叠字。
        // 改法：每轮先把所有同名标隐藏，只复用其中一个（没有才建），显隐只认 inQueue 这一个出口。
        Text tag = null;
        for (int i = 0; i < card.transform.childCount; i++)
        {
            var child = card.transform.GetChild(i);
            if (child == null || child.name != "OnShelfTag") continue;
            child.gameObject.SetActive(false);
            if (tag == null) tag = child.GetComponent<Text>();
        }
        if (inQueue)
        {
            if (tag == null) tag = MakeText(card.transform, "OnShelfTag", "已入队", 32);
            var trt = tag.rectTransform;
            trt.anchorMin = new Vector2(0.5f, 0.5f);
            trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = Vector2.zero;
            trt.sizeDelta = new Vector2(110f, 36f);
            tag.color = new Color(0.990566f, 0.98382103f, 0.54668033f, 1f);
            tag.gameObject.SetActive(true);
        }

        // 【2026-12-06 主人需求】列表卡加一行羁绊被动属性字（真源 = 该佣兵所属小队的 SquadBondDef.PassiveText）。
        // 卡走复用池：先把所有同名节点隐藏、只复用其中一个，未编队/无羁绊则整行隐藏，防残留叠字（同 OnShelfTag 口径）。
        Text bondLine = null;
        for (int i = 0; i < card.transform.childCount; i++)
        {
            var child = card.transform.GetChild(i);
            if (child == null || child.name != "BondLine") continue;
            child.gameObject.SetActive(false);
            if (bondLine == null) bondLine = child.GetComponent<Text>();
        }
        var squad = MercSquadDefs.Of(hireId);
        var bondDef = squad != null ? SquadBondDefs.Get(squad.Bond) : null;
        if (bondDef != null)
        {
            if (bondLine == null) bondLine = MakeText(card.transform, "BondLine", "", 16);
            bondLine.text = bondDef.PassiveText;
            var brt = bondLine.rectTransform;
            brt.anchorMin = new Vector2(0.5f, 0f);
            brt.anchorMax = new Vector2(0.5f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = new Vector2(0f, 52f);   // 卡底上方，避开 namebg 名字牌
            brt.sizeDelta = new Vector2(190f, 30f);        // 卡宽 200 局部、缩放 0.6：16 号字可容下最长 11 字文案
            bondLine.horizontalOverflow = HorizontalWrapMode.Overflow;  // 长文案单行显示，不被行高裁断
            bondLine.color = new Color(0.990566f, 0.98382103f, 0.54668033f, 1f);
            bondLine.gameObject.SetActive(true);
        }

        // 模板本身没有 Button（Slot 只有 Image），克隆后运行时补：
        // 【2026-10-18 主人拍板】已获得/未获得都是点卡一次直接弹「获得佣兵」详情弹窗
        // （未入队的已获得佣兵弹窗右下带「替换」钮，见 ShowOwnedDetail / MercObtainPopupUI）。
        var img = card.GetComponent<Image>();
        if (img != null) img.raycastTarget = true;
        var btn = card.GetComponent<Button>();
        if (btn == null) btn = card.AddComponent<Button>();
        if (btn.targetGraphic == null && img != null) btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        string hid = hireId;
        if (owned) btn.onClick.AddListener(() => ShowOwnedDetail(hid));
        else btn.onClick.AddListener(() => ShowMercDetail(hid, def));

        // 模板自带的「查看/替换」双钮：入口已改到详情弹窗（上条拍板），不再接线，只保持隐藏
        // （预制体节点不删；克隆体可能继承模板的激活态，这里显式压一遍防残留）。
        var viewNode = card.transform.Find("查看");
        if (viewNode != null) viewNode.gameObject.SetActive(false);
        var swapNode = card.transform.Find("替换");
        if (swapNode != null) swapNode.gameObject.SetActive(false);

        // ---- 卡内「升阶」钮（2026-10-23 主人拍板二改：没碎片也能打开看，够了才在卡片上有提示）----
        // 已拥有且未满星就显示「升阶」钮（不看材料）；材料+资金全够时钮正常亮（= 主人要的卡片提示），
        // 不够时压灰但仍可点 → 照常开 MercAscendUI 看预览，窗内点升阶才逐项 Toast 缺什么。
        var ascendNode = card.transform.Find("升阶");
        if (ascendNode != null)
        {
            bool canShow = CanShowAscendButton(hireId, owned);
            ascendNode.gameObject.SetActive(canShow);
            if (canShow)
            {
                var aImg = ascendNode.GetComponent<Image>();
                if (aImg != null) aImg.raycastTarget = true;
                var aBtn = ascendNode.GetComponent<Button>();
                if (aBtn == null) aBtn = ascendNode.gameObject.AddComponent<Button>();   // 无 Button 运行时补（先例同 quxiao）
                if (aBtn.targetGraphic == null && aImg != null) aBtn.targetGraphic = aImg;
                aBtn.onClick.RemoveAllListeners();
                // 2026-11-08 需求：可升星时给这个升阶标志加缩放呼吸 + 流光；判定只算一次，
                // 与上面亮/灰同一个值，状态唯一出口 = MercAscendBadgeFx.SetState。
                // 红点不在这里：只挂入口（酒馆页队列图标 + 底部导航酒馆），见 MercStarRedDot。
                bool canAscend = CanActuallyAscend(hireId);
                if (aImg != null) aImg.color = canAscend ? Color.white : AscendDimColor;
                var fx = ascendNode.GetComponent<MercAscendBadgeFx>();
                if (fx == null) fx = ascendNode.gameObject.AddComponent<MercAscendBadgeFx>();
                fx.SetState(canAscend);
                string ascHid = hireId;   // 与上方查看钮的 hid 同名会撞 CS0136，故单名
                aBtn.onClick.AddListener(() => MercAscendUI.Show(ascHid));
            }
        }
        else
        {
            Debug.LogError("[MercDrawPoolUI] 列表卡缺「升阶」节点（主人预制体 Slot 内应有三钮）");
        }

        // 【2026-11-23 主人要求】替换点选态：下方列表卡变暗且不可点，只留上方队列格可点换下。
        // CanvasGroup 一处办到三件事：alpha 变暗 / interactable=false 禁用卡及卡内升阶钮的点击 /
        // blocksRaycasts 保持 true 吃掉射线，不穿透到暗区误关窗。列表卡走复用池、Fill 每轮全量重填，
        // 进出点选态都经 Refresh→FillTemplateCard，这里每次显式写值，不残留。
        var listCg = card.GetComponent<CanvasGroup>();
        if (listCg == null) listCg = card.AddComponent<CanvasGroup>();
        listCg.alpha = _swapSelecting ? 0.45f : 1f;
        listCg.interactable = !_swapSelecting;
        listCg.blocksRaycasts = true;
    }

    /// <summary>卡内「升阶」钮材料不够时的压灰色（只调色不动图，同 inQueue 灰显口径）。</summary>
    static readonly Color AscendDimColor = new Color(0.5f, 0.5f, 0.5f, 1f);

    /// <summary>
    /// 卡内「升阶」钮的显示条件（2026-10-23 主人拍板二改：没碎片也能打开看）：
    /// 只剩两关 —— 已拥有（SaveData.IsMercUnlocked 由 owned 传入）+ 未满星（outStar &lt; 3）。
    /// 材料/资金够不够不再决定显隐，改用钮的亮/灰表达（CanActuallyAscend），点了照常开窗。
    /// </summary>
    bool CanShowAscendButton(string hireId, bool owned)
    {
        if (!owned || string.IsNullOrEmpty(hireId)) return false;
        // 【2026-10-31 主人拍板】佣兵功能分先后开：进阶/升星排第三（抽到重复碎片才用得上），
        // 门槛 = 通第 13 关（FeatureUnlock.MercAscendOpen 唯一出口，与详情弹窗「进阶」钮同源）。
        if (!FeatureUnlock.MercAscendOpen(SaveSystem.Instance?.Data)) return false;
        int cur = MercStarSystem.OutStarOf(hireId);
        if (cur < 0) cur = 0;
        return cur < MercStarDefs.MaxOutStar;
    }

    /// <summary>
    /// 升阶材料 + 资金是否全够（真源唯一：碎片/徽记/拥有/满星走 MercStarSystem.CanStarUp 权威，
    /// 金币/钻石读表算，与 MercAscendUI.OnStarUpClick 同口径，规则不抄第二遍）。
    /// 全够 → 卡内「升阶」钮正常亮（2026-10-23 主人原话「碎片够了会在卡片有提示」）；
    /// 缺 → 钮压灰（AscendDimColor）但仍可点开窗。
    /// </summary>
    bool CanActuallyAscend(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (!MercStarSystem.CanStarUp(hireId, out _)) return false;

        if (!MercRosterDefs.TryGetByHireId(hireId, out var def)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        int cur = MercStarSystem.OutStarOf(hireId);
        int targetStar = (cur < 0 ? 0 : cur) + 1;
        long goldCost = MercStarDefs.GoldCost(def.Rarity, targetStar);
        long diaCost = MercStarDefs.DiamondCost(def.Rarity, targetStar);
        if (goldCost > 0 && ResourceWallet.Get(data, ResourceWallet.ResourceType.Gold) < goldCost) return false;
        if (diaCost > 0 && ResourceWallet.Get(data, ResourceWallet.ResourceType.Diamond) < diaCost) return false;
        return true;
    }

    /// <summary>隐藏 Role 节点（空格/锁格用，不留上一张的图）。</summary>
    static void HideRoleIcon(Transform cardRoot)
    {
        var roleTr = cardRoot.Find("Role");
        if (roleTr == null) return;
        var rimg = roleTr.GetComponent<Image>();
        if (rimg != null)
        {
            rimg.sprite = null;
            rimg.enabled = false;
        }
        roleTr.gameObject.SetActive(false);
    }

    /// <summary>
    /// 【2026-10-23 主人拍板】列表卡回收：隐藏后进复用池（不 Destroy），下次刷新直接复用。
    /// pool = null 时才真销毁（要彻底清场用这个口）。
    /// </summary>
    void RecycleCards(List<GameObject> list, List<GameObject> pool)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var card = list[i];
            if (card == null) continue;
            if (pool != null)
            {
                card.SetActive(false);
                pool.Add(card);
            }
            else Destroy(card);
        }
        list.Clear();
    }
}
