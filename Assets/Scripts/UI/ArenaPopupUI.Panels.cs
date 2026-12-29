using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ArenaPopupUI 子面板（2026-12-29 从 ArenaPopupUI.cs 纯位移拆出，内容原样未改）。
/// 排行奖励提示、竞技商店、对战记录面板。
/// </summary>
public partial class ArenaPopupUI
{
    /// <summary>排行奖励面板（2026-10-29 深夜主人拍板：面板节点已搭进主预制体，节点名沿用通用弹窗皮
    /// EvacuateConfirmPopup——自带 Root/Dim 黑底(0.6) + 5 档奖励行 + 确定钮）。
    /// 档位数值真源在 ArenaRules（已按预制体档位同值更新）；面板文案/排版一律以预制体为准，代码只管开关。</summary>
    void ShowRewardInfo()
    {
        if (_rewardRoot == null) return;   // 缺节点在 BuildRewardPanel 已 LogError，这里不重复也不兜底
        _rewardRoot.SetActive(true);
    }

    /// <summary>关闭排行奖励面板（确定钮 / 点黑底空白都走这里）。</summary>
    void CloseReward()
    {
        if (_rewardRoot != null) _rewardRoot.SetActive(false);
    }

    // ───────────────────────── 竞技商店（2026-10-30 积分版） ─────────────────────────
    // 页面结构（主人手摆，名字/层级可改、美术排版保持原样）：
    // 竞技商店(全屏页) > RecordsBox(689×739) > 人 / 底框 / RTitle / 积分icon>Text(余额) / RCloseBtn / 商品(示例单元)
    // 货架 10 件 = ArenaShopGoods.AllGoods（1 弓 + 3 佣兵 + 1 金币包 + 2 徽记包 + 3 礼物），运行时纵向滚动列表单列排。
    // 【2026-11-13 徽记分家】徽记包只卖游侠/剑盾；法系徽记在里程商店，狂战/重武留后期。

    // 货架滚动区（RecordsBox 中心锚坐标）：顶部让开余额行（积分icon 底 ≈ y137），底部到框底 y-345。
    const float ShopShelfTopY = 137f;
    const float ShopShelfBottomY = -315f;   // 2026-11-01 主人报「滑动列表超出下面的框」：底边 -345 上收 30
    /// <summary>行间距 = 行高 + 12（沿用榜单 8px 行距的呼吸感，行卡更高取 12）。</summary>
    const float ShopRowGap = 12f;

    void BuildShop()
    {
        if (_shopRoot != null) return;
        var pageT = UiFind.Deep(transform, ShopPageName);
        if (pageT == null)
        {
            Debug.LogError("[Arena] 预制体缺节点：" + ShopPageName + "（竞技商店页）");
            _bindFailed = true;
            return;
        }
        _shopRoot = pageT.gameObject;

        var boxT = UiFind.Deep(pageT, "RecordsBox");
        if (boxT == null)
        {
            Debug.LogError("[Arena] 商店页缺节点：RecordsBox（货架容器）");
            _bindFailed = true;
            return;
        }
        _shopBox = (RectTransform)boxT;

        // 【2026-11-11 主人报「点弹窗中间那条竖缝就把整个竞技商店关了」】根因：页根那条全屏 Dim
        //（黑底 Image，raycastTarget=1）上挂了 Button 做「点空白关页」的口子——弹窗内凡是自己没有
        // 点击处理的装饰/空白（中缝竖条、金框、人物插图、行间空隙）点下去都会沿层级冒泡到它 → 关页。
        // 改为只认落点：点击点落在弹窗矩形（RecordsBox）内一律不关；只有点矩形外的遮罩才关。
        // 用 EventTrigger 取得到 PointerEventData.position（Button.onClick 拿不到坐标），组件是
        // Unity 内置的，不新增脚本；根上原有的 Button 保留但不再接任何 onClick。
        var pageBtn = pageT.GetComponent<Button>();
        if (pageBtn != null) pageBtn.onClick.RemoveAllListeners();   // 拆掉旧的「点任意空白即关页」
        var outsideCloser = pageT.GetComponent<EventTrigger>();
        if (outsideCloser == null) outsideCloser = pageT.gameObject.AddComponent<EventTrigger>();
        var clickEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        clickEntry.callback.AddListener(e =>
        {
            var ped = e as PointerEventData;
            if (ped == null || _shopBox == null) return;
            // 落点在弹窗矩形内 → 不关（含中缝竖条 / 装饰 / 空白处）
            if (RectTransformUtility.RectangleContainsScreenPoint(_shopBox, ped.position, ped.pressEventCamera)) return;
            CloseShop();
        });
        outsideCloser.triggers.Add(clickEntry);

        // 关闭钮：页内搜索（对战记录面板也有同名 RCloseBtn，不能全树搜）。
        // 2026-10-31 主人报「点关闭无反应」：静态核对（prefab 有 Button interactable=1、无遮挡、Editor.log 无报错）
        // 未找到断链根因 → 按主弹窗 CloseBtn 同款口径（2026-10-30 同症状已修）补 AddComponent 兜底 + CloseShop 落日志，待真机复验。
        var closeT = UiFind.Deep(pageT, "RCloseBtn");
        var closeBtn = closeT != null ? closeT.GetComponent<Button>() : null;
        if (closeBtn == null && closeT != null) closeBtn = closeT.gameObject.AddComponent<Button>();
        if (closeBtn != null) closeBtn.onClick.AddListener(CloseShop);
        else { Debug.LogError("[Arena] 商店页缺节点：RCloseBtn（或无 Button）"); _bindFailed = true; }

        // 余额：积分icon 下的数字文本（订阅 ArenaRules.Changed → Refresh → RefreshShop 即时刷新）
        var balT = UiFind.Deep(pageT, "积分icon");
        _shopBalanceText = balT != null ? balT.GetComponentInChildren<Text>(true) : null;
        if (_shopBalanceText == null)
        {
            Debug.LogError("[Arena] 商店页缺节点：积分icon/Text（积分余额显示）");
            _bindFailed = true;
        }

        BuildShopUnits();
        _shopRoot.SetActive(false);   // 运行时接线建树完成即藏（红线：Build 末尾 SetActive(false)）
    }

    void BuildShopUnits()
    {
        if (_shopUnitTemplate != null || _shopBox == null) return;
        var unitT = UiFind.Deep(_shopBox, "商品") as RectTransform;
        if (unitT == null)
        {
            Debug.LogError("[Arena] 商店页缺节点：商品（示例单元，克隆源）");
            _bindFailed = true;
            return;
        }
        _shopUnitTemplate = unitT.gameObject;
        _shopUnitTemplate.SetActive(false);   // 模板恒隐藏（防手滑；同 RowTemplate 口径）

        // ── 运行时搭纵向滚动列表（预制体里只有模板单元，滚动结构代码建；同 BuildRecords 口径）──
        // ShopList(ScrollRect) > ShopViewport(RectMask2D + 透明 Image 接收拖拽) > ShopContent(顶中锚)
        float shelfH = ShopShelfTopY - ShopShelfBottomY;
        var listRt = NewUINode(_shopBox, "ShopList", typeof(ScrollRect));
        listRt.anchorMin = listRt.anchorMax = new Vector2(0.5f, 0.5f);
        listRt.pivot = new Vector2(0.5f, 0.5f);
        listRt.sizeDelta = new Vector2(_shopBox.sizeDelta.x, shelfH);
        listRt.anchoredPosition = new Vector2(0f, (ShopShelfTopY + ShopShelfBottomY) * 0.5f);

        var viewportRt = NewUINode(listRt, "ShopViewport", typeof(RectMask2D), typeof(Image));
        Stretch(viewportRt);
        viewportRt.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);   // 透明，只做拖拽 raycast（ScrollRect 标准摆法）
        var contentRt = NewUINode(viewportRt, "ShopContent");

        var scroll = listRt.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 15f;
        scroll.viewport = viewportRt;
        scroll.content = contentRt;
        _shopScroll = scroll;

        // 行几何以预制体模板实测为准（榜单 RowTemplate 同口径）：行高取横条高（缺则取单元高），步进 = 行高 + 间隙
        var stripT = UiFind.Deep(_shopUnitTemplate.transform, "横条") as RectTransform;
        float rowH = stripT != null ? stripT.sizeDelta.y : unitT.sizeDelta.y;
        float rowStep = rowH + ShopRowGap;
        float firstOffset = ShopShelfTopY - unitT.anchoredPosition.y;   // 模板摆在哪，首行就在哪（距视口顶）

        // 货架显示顺序按稀有度排列（2026-11-01 主人拍板「让商品按稀有度排列」）：
        // 传奇 → 稀有 → 普通；同档保持 AllGoods 定义顺序（分桶追加，稳定不乱序）。
        // 只动货架显示顺序，AllGoods 定义与购买链一概不动。
        var goods = new List<ArenaShopGoods.Good>(ArenaShopGoods.AllGoods.Length);
        for (int r = (int)MercRosterDefs.MercRarity.Legendary; r >= (int)MercRosterDefs.MercRarity.Common; r--)
            foreach (var g in ArenaShopGoods.AllGoods)
                if ((int)g.frameRarity == r) goods.Add(g);
        contentRt.anchorMin = contentRt.anchorMax = contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(listRt.sizeDelta.x, firstOffset + (goods.Count - 1) * rowStep + rowH * 0.5f + 20f);

        for (int i = 0; i < goods.Count; i++)
        {
            var good = goods[i];
            var row = Object.Instantiate(_shopUnitTemplate, contentRt);
            row.name = "ShopUnit_" + good.id;
            row.SetActive(true);
            var rt = (RectTransform)row.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);   // 保持模板中心锚语义：anchoredPosition 即行中心
            rt.anchoredPosition = new Vector2(unitT.anchoredPosition.x, -(firstOffset + i * rowStep));
            rt.localScale = Vector3.one;
            _shopUnits.Add(row);
            _shopGoods.Add(good);

            // 图框按稀有度设图（2026-10-31 主人拍板「商品图框按稀有度换」）——只设图，不动主人摆的位置尺寸。
            // 【2026-10-31 修「图标框不对 比例也不对」】首版误用 LoadRarityFrame（三选一高卡插画底
            // 219×789），preserveAspect 塞进 70×70 方框被压成 19×70 细条。照佣兵池列表卡/获得佣兵弹窗
            // 同款修法：换 LoadTavernCardFrame 酒馆池格三档框（传奇金/稀有蓝/普通银）+ Sliced，
            // 九宫边框厚度不随格子尺寸变形，正好包住 60×60 图标。
            var frameT = UiFind.Deep(row.transform, "商品图框");
            // 【2026-11-11 主人报「商品图标太小，看不出是什么图」】icon 是「商品图框」的子节点：
            // 图框为把原生 204×248 的酒馆头像框塞进 70×70，会把自身 localScale 缩到 70/248≈0.282，
            // 子节点跟着缩 → 60×60 图标只剩 ≈17 逻辑像素。这里记下图框的实际缩放/显示尺寸，
            // 图标段按「框内镂空」反推尺寸并把父级缩放除回去。
            float frameScale = 1f;
            Vector2 frameVisual = frameT is RectTransform frameRtRaw ? frameRtRaw.sizeDelta : new Vector2(70f, 70f);
            var frameImg = frameT != null ? frameT.GetComponent<Image>() : null;
            if (frameImg != null)
            {
                // 【2026-11-11 主人拍板「以后装备必走稀有度框体 统一下」】装备类商品（逐风长弓）
                // 图框换装备框三档图（金/蓝/白，按装备模板稀有度，与替换弹窗/装备快捷槽同套美术）；
                // 佣兵/金币/徽记等非装备商品仍走酒馆头像框（佣兵稀有度口径），两套框图不混。
                Sprite frameSp;
                if (good.kind == ArenaShopGoods.GoodKind.Bow)
                {
                    var bowTpl = ArenaShopGoods.BowTemplate();
                    frameSp = EquipRarityFrame.SpriteOf(bowTpl != null ? bowTpl.baseRarity : Rarity.Rare);
                }
                else
                {
                    frameSp = MercHireSession.LoadTavernCardFrame(good.frameRarity);
                }
                if (frameSp == null)
                    Debug.LogError($"[Arena] 稀有度底框缺失：酒馆头像框（{good.frameRarity}，商品 {good.id}，底框留空可见）");
                else
                {
                    // 【2026-11-01 主人拍板「要原始的大小 然后缩放 不要改宽高」】Sliced 把框拉到格子
                    // 尺寸会变形：改 Simple + SetNativeSize 用贴图原始尺寸，再按主人摆的框**等比**缩放
                    // 包进去（min 比例），宽高一概不写、只动 localScale。
                    var frameRt = frameImg.rectTransform;
                    Vector2 frameBox = frameRt.sizeDelta;   // 主人摆的目标框，只当缩放基准用
                    frameImg.sprite = frameSp;
                    frameImg.type = Image.Type.Simple;
                    frameImg.preserveAspect = false;
                    frameImg.SetNativeSize();
                    float fs = Mathf.Min(
                        frameSp.rect.width > 0.5f ? frameBox.x / frameSp.rect.width : 1f,
                        frameSp.rect.height > 0.5f ? frameBox.y / frameSp.rect.height : 1f);
                    frameRt.localScale = new Vector3(fs, fs, 1f);
                    frameScale = fs;
                    frameVisual = new Vector2(frameSp.rect.width * fs, frameSp.rect.height * fs);
                }
            }
            else
                Debug.LogError("[Arena] 商品单元缺节点/组件：商品图框（无 Image，稀有度底框挂不上）");

            // 点图标（图框）弹信息框（2026-10-31 主人拍板「点击图标弹出信息框」；点 icon 子节点会冒泡到图框按钮）
            if (frameT != null)
            {
                var iconBtn = frameT.GetComponent<Button>();
                if (iconBtn == null) iconBtn = frameT.gameObject.AddComponent<Button>();
                var capturedIcon = good;
                iconBtn.onClick.AddListener(() => OnShopUnitClicked(capturedIcon));
            }

            // 图标（按货架类型取图，缺图不兜底）
            var iconImg = UiFind.Deep(row.transform, "icon")?.GetComponent<Image>();
            if (iconImg != null)
            {
                var sp = ShopIconFor(good);
                if (sp == null)
                    Debug.LogError($"[Arena] 商品图标缺失：{good.id}（不兜底，格内留灰块可见）");
                else
                {
                    // 【2026-11-11 主人报「图标太小，看不出来用的是什么图」】取图链路没取错，问题在尺寸：
                    // icon 是「商品图框」的子节点，图框把自己缩到 ≈0.282 塞进 70×70，子节点跟着缩，
                    // 60×60 图标实际只有 ≈17 逻辑像素（1080 屏约 25 物理像素）→ 看不出画的是什么。
                    // 修法：图标目标尺寸按图框**实际显示的内镂空宽度**算（酒馆头像框原生 204×248，
                    // 左右边框各约 18px，实测内区宽 168/204≈82%），再把父级缩放除回去（icon 是子节点，
                    // 不除会被继承缩放再压一次）。图框本身宽高/位置一个像素没动 → 商品名、购买钮、
                    // 行卡几何全部不受影响；只是框里的图从 ≈17 放大到 ≈47 逻辑像素。
                    var iconRt = iconImg.rectTransform;
                    iconImg.sprite = sp;
                    iconImg.preserveAspect = false;
                    iconImg.SetNativeSize();
                    float iconSide = Mathf.Min(frameVisual.x, frameVisual.y) * 0.82f;
                    float isc = Mathf.Min(
                        sp.rect.width > 0.5f ? iconSide / sp.rect.width : 1f,
                        sp.rect.height > 0.5f ? iconSide / sp.rect.height : 1f);
                    if (frameScale > 0.0001f) isc /= frameScale;   // 抵掉「商品图框」继承下来的缩放
                    iconRt.localScale = new Vector3(isc, isc, 1f);
                }
            }

            // 名字：建格写一次（DisplayName；价格随 RefreshShop 动态刷「商品名 (1)」）
            var nameText = UiFind.Deep(row.transform, "商品名")?.GetComponent<Text>();
            if (nameText != null) nameText.text = good.DisplayName;
            else Debug.LogError("[Arena] 商品单元缺文本节点：商品名（名字不显示）");

            // 购买钮（prefab 无 Button，运行时补；点它 → 商品信息弹窗，与点图标同一条出口）
            var buyT = UiFind.Deep(row.transform, "购买");
            if (buyT != null)
            {
                var buyBtn = buyT.GetComponent<Button>();
                if (buyBtn == null) buyBtn = buyT.gameObject.AddComponent<Button>();
                var captured = good;
                buyBtn.onClick.AddListener(() => OnShopUnitClicked(captured));
                // 【2026-11-11 主人报「购买钮还是太大」】尺寸真源在预制体：「购买」节点自带
                // m_LocalScale = 0.3（sizeDelta 308×99 → 实际 ≈ 92×30，行卡横条 350 宽，右侧留白）。
                // 11-01 的「放大 20%」写成 Vector3.one*1.2、11-10 又写成 Vector3.one，两次都把预制体
                // 的 0.3 覆盖掉 → 实际按 308×99 渲染（≈3.3 倍），所以再怎么改预制体都不生效。
                // 正确口径：只乘在预制体自身比例上（0.3 → 0.36 ≈ 111×36），尺寸真源仍是预制体。
                buyT.localScale = buyT.localScale * 1.2f;
            }
            else
                Debug.LogError("[Arena] 商品单元缺节点：购买（购买钮不显示）");

            // 【2026-11-01 主人报「点条的中间部分弹窗竟然关闭了」】横条行底原来不接点击，
            // 点中间落空冒泡到页根 Button（点空白关页）→ 整页被关。改为横条整条可点 →
            // 打开商品信息框（与点图框/购买钮同一条出口 OnShopUnitClicked）。
            var rowStrip = UiFind.Deep(row.transform, "横条");
            if (rowStrip != null)
            {
                var stripImg = rowStrip.GetComponent<Image>();
                if (stripImg != null) stripImg.raycastTarget = true;
                var stripBtn = rowStrip.GetComponent<Button>();
                if (stripBtn == null) stripBtn = rowStrip.gameObject.AddComponent<Button>();
                var capturedRow = good;
                stripBtn.onClick.AddListener(() => OnShopUnitClicked(capturedRow));
            }
            else
                Debug.LogError("[Arena] 商品单元缺节点：横条（行底整条点击接不上，点中间仍会关页）");
        }
    }

    /// <summary>运行时建 UI 节点（带 RectTransform；extra 组件随建，SetParent(false) 保持本地值）。</summary>
    static RectTransform NewUINode(Transform parent, string name, params System.Type[] extra)
    {
        var types = new System.Type[extra.Length + 1];
        types[0] = typeof(RectTransform);
        for (int i = 0; i < extra.Length; i++) types[i + 1] = extra[i];
        var go = new GameObject(name, types);
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    /// <summary>商品图标按货架类型取图（缺图返回 null 由调用方 LogError）。</summary>
    static Sprite ShopIconFor(ArenaShopGoods.Good good)
    {
        switch (good.kind)
        {
            case ArenaShopGoods.GoodKind.Bow:
                return ArenaShopGoods.BowIcon();
            case ArenaShopGoods.GoodKind.Merc:
            {
                var sp = MercPortraitSprites.GetHead(good.hireId);
                if (sp == null) Debug.LogError("[Arena] 佣兵头像加载失败：" + good.hireId);
                return sp;
            }
            case ArenaShopGoods.GoodKind.Gold:
            {
                var sp = CommonIconSprites.Load("icon_gold");
                if (sp == null) Debug.LogError("[Arena] 金币图标缺失：CommonIconSprites/icon_gold");
                return sp;
            }
            case ArenaShopGoods.GoodKind.Badge:
            {
                var sp = MercGrowSprites.LoadJobBadge(good.badgeJobKey, good.frameRarity);
                if (sp == null) Debug.LogError($"[Arena] 职业徽记加载失败：{good.badgeJobKey}/{good.badgeTier}");
                return sp;
            }
            case ArenaShopGoods.GoodKind.Gift:
            {
                // 【2026-11-13 主人拍板】好感礼物货：图标路径真源 = MercFavorDefs.GiftDef.IconPath（按路径加载）
                if (!MercFavorDefs.TryGetGift(good.giftId, out var gift))
                {
                    Debug.LogError($"[Arena] 礼物查不到：{good.giftId}（商品 {good.id}）");
                    return null;
                }
                var sp = Resources.Load<Sprite>(gift.IconPath);
                if (sp == null) Debug.LogError($"[Arena] 礼物图标缺失：Resources/{gift.IconPath}（商品 {good.id}）");
                return sp;
            }
            default:
                return null;
        }
    }

    /// <summary>点「购买」→ 商品信息弹窗（2026-10-31 主人拍板「按照技能那个信息弹窗来」：
    /// 走 ArenaShopInfoPopupUI（同「获得技能」弹窗皮），弹窗带 价格行 + 现有商店分（主人要求
    /// 「弹窗上要加个价格」「也要玩家的积分总量」）。置灰两档（键仍可点，点击 toast 不入账）：
    /// ① 商店分不足；② 佣兵满星（判定与 TryBuy 拦截同源）。确认回调里做购买（判定/扣账仍在这边）。</summary>
    void OnShopUnitClicked(ArenaShopGoods.Good good)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return;
        int price = ArenaShopGoods.PriceOf(data, good);
        bool afford = data.arenaShopPoints >= price;
        bool fullStar = good.kind == ArenaShopGoods.GoodKind.Merc
            && ArenaShopGoods.IsOwned(data, good)
            && MercStarSystem.OutStarOf(good.hireId) >= MercStarDefs.MaxOutStar;
        // 弹窗正文：效果/规则 + 周限进度（价格已独立成价格行，正文不再重复写价）
        string body = good.BuildConfirmBody(data);
        if (good.weeklyLimit > 0)
            body += $"\n本周已购 {ArenaShopGoods.WeekBuyCount(data, good.id)}/{good.weeklyLimit} 次";
        ArenaShopInfoPopupUI.Show("商品信息", good.DisplayName,
            $"价格 {price} 积分 · 现有 {data.arenaShopPoints}", body,
            ShopIconFor(good), !afford || fullStar, () =>
        {
            // 复验日志（照 2026-10-31「点关闭无反应」落日志先例）：确认回调有没有进来、走了哪条分支
            var d2 = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            if (d2 == null) { Debug.LogWarning("[Arena] 确认购买回调：存档未就绪，忽略"); return; }
            int pay = ArenaShopGoods.PriceOf(d2, good);
            if (d2.arenaShopPoints < pay)
            {
                Debug.Log($"[Arena] 确认购买 {good.id}：商店分不足（现有 {d2.arenaShopPoints} < 应付 {pay}）");
                // force=true：购买反馈必须让玩家看到，不被对话/气泡压制吞掉（同 GlobalToastUI 物品变动口径）
                GlobalToastUI.Show("积分不足", true);
                return;
            }
            bool bought = ArenaShopGoods.TryBuy(good.id, out string msg);   // 满星拦截在 TryBuy 内（不扣分）
            Debug.Log($"[Arena] 确认购买 {good.id}：TryBuy={(!string.IsNullOrEmpty(msg) ? msg : "成功")}");
            if (!bought)
            {
                if (!string.IsNullOrEmpty(msg)) GlobalToastUI.Show(msg, true);
            }
            else
            {
                // 【2026-11-12 主人拍板】商店购买统一走「获得奖励」窗，图标与商品信息弹窗同源
                Sprite frame = null;
                Color? nameColor = null;
                if (good.kind == ArenaShopGoods.GoodKind.Bow)
                {
                    // 逐风长弓是装备：框体走稀有度框唯一出口（2026-11-11 主人拍板）
                    nameColor = RarityPalette.Get(Rarity.Rare);
                    frame = EquipRarityFrame.SpriteOf(Rarity.Rare);
                }
                RewardPopupUI.ShowClaimGoods(ShopIconFor(good), good.DisplayName + " ×1", nameColor, frame);
            }
            RefreshShop();
        });
    }

    void ShowShop()
    {
        if (_shopRoot == null) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        ArenaRules.EnsurePeriods(data);   // 幂等：跨天/跨月对齐（顺带注册逐风长弓模板）
        // 【2026-10-31 修「滑动列表时整个弹窗缩小一下」】页根自带 Button（点空白关页），
        // UICanvasSetup 会给它自动挂按压反馈（缩到 0.94）：在货架列表上按下/拖动时，
        // 按下事件沿层级冒泡到页根 Selectable → 整页缩一下再弹回。页根只当点空白关页用，
        // 不该有视觉反馈 → 关掉（Open→RefreshPopup 已先挂好组件，此处必定 suppress 得上）。
        UiButtonPressFeedback.Suppress(_shopRoot);
        _shopRoot.SetActive(true);
        _shopRoot.transform.SetAsLastSibling();
        if (_shopScroll != null) _shopScroll.verticalNormalizedPosition = 1f;   // 每次打开回顶部
        RefreshShop();
    }

    void CloseShop()
    {
        Debug.Log("[Arena] 商店页关闭");   // 2026-10-31 主人报「点关闭无反应」：落一行日志，复验时看这条有没有打出来
        if (_shopRoot != null) _shopRoot.SetActive(false);
    }

    /// <summary>商店页刷新：余额（订阅 Changed 即时刷新）+ 各格价格/买断变灰。
    /// （2026-10-31 主人拍板：赛季末清零横幅撤掉，这里不再刷横幅。）</summary>
    void RefreshShop()
    {
        if (_shopRoot == null) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return;
        ArenaShopGoods.EnsureWeek(data);

        if (_shopBalanceText != null) _shopBalanceText.text = data.arenaShopPoints.ToString();

        for (int i = 0; i < _shopUnits.Count && i < _shopGoods.Count; i++)
        {
            var good = _shopGoods[i];
            var unit = _shopUnits[i];
            var priceT = UiFind.Deep(unit.transform, "商品名 (1)")?.GetComponent<Text>();
            if (priceT == null) continue;
            bool owned = ArenaShopGoods.IsOwned(data, good);
            bool soldOut = owned && good.repurchasePrice <= 0;   // 买断（弓）→ 变灰「已拥有」
            int price = ArenaShopGoods.PriceOf(data, good);
            priceT.text = soldOut ? "已拥有" : price.ToString();
            priceT.color = soldOut ? new Color(0.6f, 0.6f, 0.6f, 1f) : PurchasePriceStyle.NormalColor;
            PurchasePriceStyle.Apply(priceT);   // 2026-11-08：商店价格统一暖金 + 描边（已拥有灰不变）

            // 【2026-11-10 主人拍板「不能购买时应该是灰的，所有界面里都是，统一化」】
            // 判据与 OnShopUnitClicked / ArenaShopGoods.TryBuy 同源：买断 / 周限用完 / 满星 / 积分不足。
            bool weekFull = good.weeklyLimit > 0
                            && ArenaShopGoods.WeekBuyCount(data, good.id) >= good.weeklyLimit;
            bool fullStar = good.kind == ArenaShopGoods.GoodKind.Merc && owned
                            && !string.IsNullOrEmpty(good.hireId)
                            && MercStarSystem.OutStarOf(good.hireId) >= MercStarDefs.MaxOutStar;
            bool canBuy = !soldOut && !weekFull && !fullStar && data.arenaShopPoints >= price;
            var buyBtn = UiFind.Deep(unit.transform, "购买")?.GetComponent<Button>();
            if (buyBtn != null) PurchasePriceStyle.ApplyBuyable(buyBtn, canBuy);
            else Debug.LogError($"[Arena] 商品 {good.id} 缺「购买」按钮，不能购买时无法置灰");
        }
    }
    // ───────────────────────── 档案详情弹窗（已整条删除，2026-10-31 主人拍板） ─────────────────────────
    // 拍板记录：早「点其他玩家那个条无反应就行」→ ShowDetailForRow + 行 Button 删除；
    // 晚「点前三名的卡也不用弹信息」→ ShowDetailForRank + 领奖台卡 Button 删除；
    // 两个入口都收掉后机器人档案弹窗零调用 → ShowBotDetail / CloseDetail / BuildBotDetail /
    // FillLoadout / ClearDetailRows / SectionName 与 _detailRoot 等字段全部删除（铁律 10 不留死代码）。
    // 注意：ArenaRules.BuildBotLoadout / GetBotPower / RankOfIndex 仍在（数据侧，不在本文件职责内）。

    // ───────────────────────── 对战记录（2026-10-29 晚主人拍板新增） ─────────────────────────
    // 只记 对手头像/名字/胜败/分值/时间（数据真源 SaveData.arenaBattleRecords，写入在 ArenaRules.ApplyBattleOutcome）。
    // 2026-10-29 深夜主人拍板：入口按钮、记录弹窗、排行奖励面板三样都手摆进主预制体，代码只接线+填行。

    /// <summary>行间距步进（行高/行宽以预制体 RecRowTemplate 为准，代码只按步进摆行）。</summary>
    const float RecRowStep = 72f;

    /// <summary>胜/败语义色（截图口径：胜=绿、败=红；分值同色）。</summary>
    readonly Color _recWin = new Color(0.24f, 0.72f, 0.38f, 1f);
    readonly Color _recLose = new Color(0.86f, 0.32f, 0.32f, 1f);

    /// <summary>
    /// 记录弹窗（2026-10-29 深夜主人拍板：面板已整块搭进主预制体，节点名 ArenaBattleRecords）。
    /// ⚠ 不再 Resources.Load 独立预制体——主预制体里已自带一份，再实例化会同时存在两个记录弹窗。
    /// 结构/排版以预制体为准；底框图是 56 字符 guid 美术进不了 prefab 引用 → 代码按路径设（同 ApplyArt 口径）。
    /// </summary>
    void BuildRecords()
    {
        if (_recordsRoot != null) return;
        var root = UiFind.Deep(transform, RecordsNodeName);
        if (root == null)
        {
            Debug.LogError("[Arena] 预制体缺节点：" + RecordsNodeName + "（对战记录面板）");
            _bindFailed = true;
            return;
        }
        _recordsRoot = root.gameObject;

        var dimBtn = root.GetComponent<Button>();
        if (dimBtn != null) dimBtn.onClick.AddListener(CloseRecords);   // 点暗罩空白关闭

        var box = UiFind.Deep(root.transform, "RecordsBox")?.GetComponent<Image>();
        if (box != null)
        {
            var boxSp = LoadArt("_0000_底框", 40f);   // 与主面板同款底框（9-slice）
            if (boxSp != null)
            {
                box.sprite = boxSp;
                box.type = Image.Type.Sliced;
            }
        }
        else Debug.LogError("[Arena] 记录弹窗预制体缺节点：RecordsBox");

        var close = UiFind.Deep(root.transform, "RCloseBtn");
        var closeBtn = close != null ? close.GetComponent<Button>() : null;
        if (closeBtn != null) closeBtn.onClick.AddListener(CloseRecords);
        else Debug.LogError("[Arena] 记录弹窗预制体缺节点：RCloseBtn（或无 Button）");

        var viewport = UiFind.Deep(root.transform, "RecViewport");
        if (viewport != null && viewport.GetComponent<RectMask2D>() == null)
            viewport.gameObject.AddComponent<RectMask2D>();   // 裁剪遮罩运行时补挂（幂等）
        var scroll = viewport != null ? viewport.GetComponent<ScrollRect>() : null;
        _recordContent = UiFind.Deep(root.transform, "RecContent") as RectTransform;
        if (scroll != null && _recordContent != null)
        {
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 15f;
            scroll.viewport = viewport as RectTransform;
            scroll.content = _recordContent;
        }
        else Debug.LogError("[Arena] 记录弹窗预制体缺 RecViewport/ScrollRect/RecContent");

        _recordsRoot.SetActive(false);   // 建完即藏
    }

    /// <summary>
    /// 排行奖励面板（2026-10-29 深夜主人拍板：节点已搭进主预制体，节点名沿用通用弹窗皮 EvacuateConfirmPopup）。
    /// 面板自带 Root/Dim 黑底(0.6) + Title「排行奖励」+ 5 档奖励行（RowTemplate1~5）+ 确定钮；
    /// 档位数值真源在 ArenaRules（已按预制体档位同值更新），代码只管接线与开关，不动预制体排版与文案。
    /// </summary>
    void BuildRewardPanel()
    {
        var root = UiFind.Deep(transform, RewardPanelName);
        if (root == null)
        {
            Debug.LogError("[Arena] 预制体缺节点：" + RewardPanelName + "（排行奖励面板）");
            _bindFailed = true;
            return;
        }
        _rewardRoot = root.gameObject;

        // 【2026-10-30 主人报「黑底没生效」· 根因与修法】
        // 这颗节点拖进主预制体后是 anchor(0.5,0.5) + sizeDelta(0,0) → 它自己就是 0×0；
        // 它下面 Root / Dim 都是 stretch(0,0~1,1)，而 stretch 是相对父级算的，父是 0×0
        // → 整条链算出来 0 像素，Dim 的 (0,0,0,0.6) 配得再对也看不见——改颜色是治不好的。
        // 运行时四边贴父级即可（唯一出口 UiLayoutStretch.ApplyFillScreen，改锚点不动 .prefab）。
        UiLayoutStretch.ApplyFillScreen(root as RectTransform);

        // 奖励面板皮与 5 行行条的 prefab 精灵引用已死链（对战美术 56 字符重签）→ 照 BuildRecords 口径路径补图
        var rPanelImg = UiFind.Deep(root.transform, "Panel")?.GetComponent<Image>();
        if (rPanelImg != null)
        {
            var panelSp = LoadArt("_0000_底框", 40f);
            if (panelSp != null) { rPanelImg.sprite = panelSp; rPanelImg.type = Image.Type.Sliced; }
        }
        // 2026-11-08 主人报「这个底框的横条右边比例不对」「可以参考排行榜的横条」：
        // 原 _0008_条2 只有 83×33、meta 切片 28/10/32/12，代码却按均匀 10f 建 9-slice，
        // 右端装饰被划进拉伸区，再拉到 prefab 行的 488.1×60 → 右端比例变形。改排行榜行同款
        // _0009_条1（488×106，切片照 meta 68/38/79/36），与 BuildRows 同参数同缓存。
        var rowStripSp = LoadArt("_0009_条1", new Vector4(68f, 38f, 79f, 36f));
        for (int ri = 1; ri <= 5; ri++)
        {
            var rowImg = UiFind.Deep(root.transform, "RowTemplate" + ri)?.GetComponent<Image>();
            if (rowImg != null && rowStripSp != null) { rowImg.sprite = rowStripSp; rowImg.type = Image.Type.Sliced; }
        }

        // 第 1 名行：数值走 ArenaRules（与预制体档位同值），末尾补当月冠军武器名——
        // 武器每月轮换，写死在预制体没意义（主人 2026-10-30 拍板「可以加个武器名」）。
        var row1 = UiFind.Deep(root, "RowTemplate1");
        var row1Txt = row1 != null ? UiFind.Deep(row1, "NameText")?.GetComponent<Text>() : null;
        if (row1Txt != null)
            row1Txt.text = $"金币×{ArenaRules.SeasonGoldRank1} + 钻石×{ArenaRules.SeasonDiamondRank1} + "
                           + ArenaSeasonWeapons.WeaponName(ArenaSeasonWeapons.CurrentSeasonWeaponId());
        else
            Debug.LogError("[Arena] 排行奖励面板缺节点：RowTemplate1/NameText（冠军武器名没地方写）");

        // 确定钮（面板沿用弹窗皮的 EvacuateButton 节点名）
        var ok = UiFind.Deep(root, "EvacuateButton");
        var okBtn = ok != null ? ok.GetComponent<Button>() : null;
        if (okBtn != null) okBtn.onClick.AddListener(CloseReward);
        else Debug.LogError("[Arena] 排行奖励面板缺节点：EvacuateButton（确定钮，或无 Button）");

        // 黑底（Dim）：主人要的「黑底」就是它——预制体里已是 0,0,0,0.6 全屏遮罩；点空白关闭
        var dim = UiFind.Deep(root, "Dim");
        if (dim == null)
        {
            Debug.LogError("[Arena] 排行奖励面板缺节点：Dim（黑底遮罩）");
        }
        else
        {
            var dimBtn = dim.GetComponent<Button>();
            if (dimBtn == null) dimBtn = dim.gameObject.AddComponent<Button>();   // 只在实例上补，不改预制体
            var dimImg = dim.GetComponent<Image>();
            if (dimImg != null) dimBtn.targetGraphic = dimImg;
            dimBtn.onClick.AddListener(CloseReward);
        }

        _rewardRoot.SetActive(false);   // 建完即藏
    }

    /// <summary>打开记录弹窗并按存档重建行（新→旧；行 = 预制体 RecRowTemplate 克隆，排版以预制体为准）。</summary>
    void ShowRecords()
    {
        if (_recordsRoot == null || _recordContent == null) return;
        // 同 ShowShop：页根「点空白关页」Button 不做按压反馈，防在记录列表上按下/拖动时整页缩一下
        UiButtonPressFeedback.Suppress(_recordsRoot);
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var list = data?.arenaBattleRecords;

        for (int i = _recordContent.childCount - 1; i >= 0; i--)
        {
            var child = _recordContent.GetChild(i);
            if (child.name == "RecRowTemplate") continue;   // 模板不删（克隆源）
            Destroy(child.gameObject);
        }

        var rowTmpl = UiFind.Deep(_recordContent, "RecRowTemplate");
        if (rowTmpl == null)
        {
            Debug.LogError("[Arena] 记录弹窗预制体缺节点：RecRowTemplate（记录行不出）");
            _recordsRoot.SetActive(true);
            return;
        }
        // 模板恒隐藏：主预制体里这行是主人手摆的「示例」（对手名字 / 胜 / +10 / 2026-10-29 21:00），
        // 编辑器里开着是为了看排版，运行时它只是克隆源——不隐藏会永远多出一条假记录
        // （同 BuildRows 里 RowTemplate 的口径）。
        rowTmpl.gameObject.SetActive(false);
        var rowRt = (RectTransform)rowTmpl;
        float rowW = rowRt.sizeDelta.x;

        int n = list != null ? list.Count : 0;
        _recordContent.sizeDelta = new Vector2(rowW, Mathf.Max(1, n) * RecRowStep);
        if (n == 0)
        {
            var empty = UiFactory.NewTextColored(_recordContent, "Empty", "还没有对战记录，先去打一场吧！", 24,
                TextAnchor.MiddleCenter, _txtSub);
            SetRT(empty.rectTransform, V2(0.5f, 1f), V2(0.5f, 1f), V2(0.5f, 1f), V2(0f, -100f), V2(rowW, 40f));
            _recordsRoot.SetActive(true);
            return;
        }

        for (int i = 0; i < n; i++)
        {
            var rec = list[i];
            if (rec == null) continue;

            var row = Object.Instantiate(rowTmpl, _recordContent).GetComponent<RectTransform>();
            row.name = "Rec_" + i;
            row.anchoredPosition = new Vector2(0f, -(i * RecRowStep + 4f));
            row.gameObject.SetActive(true);

            // 2026-11-08 主人「对战记录不要横条了 只要字就行了」：行底条整块停用——不再 LoadArt 铺条，
            // 直接关掉行自身的 Image（prefab 里这颗 Image 还带着旧 sprite 引用，只不设图会露出底图，必须关 enabled）。
            // 子节点的字 / 头像 / 胜败章一律不动，不改预制体、不改任何尺寸与坐标。
            var rowImg = row.GetComponent<Image>();
            if (rowImg != null) rowImg.enabled = false;
            else Debug.LogError("[Arena] 记录行缺 Image（行底条关不掉，报主人）");

            var head = UiFind.Deep(row, "Head")?.GetComponent<Image>();
            if (head != null)
            {
                var headSp = MercPortraitSprites.GetHead("H" + rec.avatar.ToString("D3"));
                if (headSp == null) Debug.LogError("[Arena] 记录头像加载失败：H" + rec.avatar.ToString("D3"));
                else head.sprite = headSp;
            }
            var name = UiFind.Deep(row, "Name")?.GetComponent<Text>();
            if (name != null) name.text = rec.name;

            var badge = UiFind.Deep(row, "Badge")?.GetComponent<Image>();
            if (badge != null) badge.color = rec.won ? _recWin : _recLose;
            var badgeText = badge != null ? badge.GetComponentInChildren<Text>(true) : null;
            // 防守记录章「守」（守住）/「破」（被攻破），与主动挑战的「胜/败」区分（2026-11-11 防守有输有赢拍板）
            if (badgeText != null) badgeText.text = rec.isDefense ? (rec.won ? "守" : "破") : (rec.won ? "胜" : "败");

            var score = UiFind.Deep(row, "Pts")?.GetComponent<Text>();
            if (score != null)
            {
                score.text = rec.points >= 0 ? "+" + rec.points : rec.points.ToString();
                score.color = rec.won ? _recWin : _recLose;   // 带符号分值，胜绿/败红
            }

            var timeT = UiFind.Deep(row, "Time")?.GetComponent<Text>();
            if (timeT != null)
                timeT.text = System.DateTimeOffset.FromUnixTimeSeconds(rec.time).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
        }

        _recordsRoot.SetActive(true);
    }

    void CloseRecords()
    {
        if (_recordsRoot != null) _recordsRoot.SetActive(false);
    }
}
