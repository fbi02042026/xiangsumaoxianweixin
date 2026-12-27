using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 背包多格装备：在 GridContainer 上铺 Overlay，图标视觉铺满占格区域。
/// 已穿戴的装备仍显示在背包，变暗并叠「已装备」。
/// </summary>
public static class BackpackGridVisual
{
    const string LayerName = "ItemOverlayLayer";
    const float IconPad = 2f;

    /// <summary>碎片视觉 X 偏移真源（2026-11-11 主人指令往右 3；2026-11-24 主人「又偏左，往右 2」再 +2 = 5）。
    /// 只覆盖角色页本命碎片展示位卡（OwnerFragCard，仍挂在 Overlay 宿主下）；
    /// 单格道具/展示位图标已改用主人预制体里摆好的 Icon 节点，位置真源归预制体，
    /// 不允许任何代码偏移再写到那个节点上。数量角标/锁标不跟。</summary>
    const float FragmentOffsetX = 5f;
    const string LockOverlayName = "LockedOverlay";
    const string LockIconName = "LockIcon";

    /// <summary>单格图标复用预制体 Icon 时的原值快照：下次刷新原样还原，绝不破坏主人摆好的节点。</summary>
    struct BoundCellIcon
    {
        public Image img;
        public Sprite sprite;
        public bool enabled, raycast, active;
        public Color color;
        public Vector3 scale;
        public Material material;
    }
    /// <summary>按 Overlay 层分组保存借用记录：城镇 / 战斗两个界面各自独立，刷新时只还原自己的格子。</summary>
    class CellIconBindings
    {
        public readonly List<BoundCellIcon> Icons = new List<BoundCellIcon>();
        public readonly List<GameObject> Children = new List<GameObject>();
    }
    static readonly Dictionary<Transform, CellIconBindings> _bindings =
        new Dictionary<Transform, CellIconBindings>();

    static CellIconBindings BindingsFor(Transform owner)
    {
        CellIconBindings b;
        if (!_bindings.TryGetValue(owner, out b))
        {
            b = new CellIconBindings();
            _bindings[owner] = b;
        }
        return b;
    }

    /// <summary>
    /// 【2026-11-05 根治】展示位图标相对格子的缩放真源：全项目只此一处。
    /// None=0 保留给非展示位（struct 默认值），收集层只传类型语义，不再背像素参数。
    /// 【2026-11-08 主人当场「碎片放大一点」】碎片倍率 1.0815 → 1.18（再放大约 9%）：
    /// 上轮 1.05 → 1.0815 只把可见框体从 57.3px 推到 59.05px（+1.7px），被基缩放 0.78
    /// 与预制体内 70/100 的可见占比两层折算吃掉，肉眼几乎看不出，所以这轮按可见尺寸给量。
    /// 卡根 100×100 × 基缩放 0.78 × 1.18 = 92.04 > 82 格，透明 root 每边越界约 5.0px；
    /// 可见框体 70×70 缩放后约 64.4px 仍在格内，spacing=0 且无 Mask 也不会压到邻格可见内容；
    /// 卡内三图 raycast 已关、数量角标挂在宿主上不随卡缩放，越界不影响点击与角标位置。
    /// ⚠ 已知红灯：Editor/UiLayoutInvariantSelfCheck.cs 的 0.82 断言未同步放宽，
    ///    跑 Tools/自检/UI 布局不变式 会 FAIL（主人 2026-11-08 拍板「自检先不动」）。
    /// </summary>
    public enum DisplayIconKind { None = 0, Fragment = 1, JobBadge = 2, Scroll = 3, LogFragment = 4, Other = 5 }

    static readonly float[] IconScaleByKind = { 1f, 1.18f, 0.95f, 1f, 1f, 1f };   // 2026-11-08 晚 碎片 1.0815 → 1.18，其余档位不动

    static float ResolveIconScale(DisplayIconKind kind)
    {
        int i = (int)kind;
        return i >= 0 && i < IconScaleByKind.Length ? IconScaleByKind[i] : 1f;
    }

    public struct ItemPlacement
    {
        public int x, y, w, h;
        public EquipInstance equip;
        /// <summary>道具。2026-09-15 起背包格子主要就是装它；与 equip 互斥。</summary>
        public ItemInstance item;
        public bool equipped;

        /// <summary>通用展示位（2026-10-21）：日志碎片 / 天赋石 / 城镇道具等<b>非背包实体</b>的纯展示条目，
        /// 只占一格画图标+数量，点击弹通用告知框看说明；与 item/equip 互斥。</summary>
        public string displayName;
        /// <summary>点击展示位时弹告知框的正文（配方 / 说明等）。</summary>
        public string displayInfo;
        public int displayCount;
        /// <summary>展示位图标（由收集方加载好塞进来）；null 时走名字兜底。</summary>
        public Sprite displayIcon;
        /// <summary>
        /// 2026-10-24 主人拍板：展示位是「佣兵本命碎片」时填 hireId（item_frag_ 前缀反解），
        /// 铺格时直接实例化主人的碎片预制体（yongbingsuipian：稀有度框体 + Mask 裁剪佣兵头像），
        /// 谁的碎片用谁的头像；为空走普通展示位图标。
        /// </summary>
        public string displayFragHireId;
        /// <summary>展示位类型（2026-11-05 根治）：None=0 = 非展示位/不缩放；倍率见 IconScaleByKind。</summary>
        public DisplayIconKind displayIconKind;

        /// <summary>【2026-12-24 显式穿戴体系】角色页随身仓库的未穿戴装备格点击回调（弹「装上/替换」）。
        /// 非空时该格开射线、挂 Button 走此回调，不挂 BattleBackpackItemDrag（角色页装备格不可拖拽）。</summary>
        public System.Action onClick;

        public bool IsItem => item != null;
        public bool IsDisplay => !string.IsNullOrEmpty(displayName);
    }

    // ===== 背包美术图：与战斗侧预制体同一批 =====
    // 战斗侧 3 张图原身在 Assets/Art/UI/... 下，是 BattleUI.prefab 里直接引用（GUID 直连），
    // 运行时代码侧 Resources.Load 取不到，所以在 Assets/Resources/UI/Battle 下放了同名副本。
    // 加载失败一律返回 null，调用方保留原来的纯色块兜底（颜色/尺寸/层级都不动）。
    // 【2026-12-27 主人口径】背包格底图统一走默认道具图标框（无品质道具/空白格用这个；
    // 有品质的装备仍由 EquipRarityRim 描边表达档位，不走方框图，避免跨格装备留空）。
    const string PanelBgRes = "UI/Battle/恢复底框";
    const string GridBgRes = "UI/Battle/图层 8";

    static Sprite _cellBgSprite;
    static Sprite _panelBgSprite;
    static Sprite _gridBgSprite;

    // ===== 日志碎片图标（2026-10-21 碎片进背包展示用，收集方调这里）=====
    // 日志碎片图标：三种碎片原本共用这一张现成的图。
    // 2026-11-13 碎片合成整体下线，图标方法保留供旧档 / 回退，运行时不再投放。
    // 以后美术出分图后各自替换即可。取不到资源按纪律直接 LogError，不做兜底。
    const string FragmentIconRes = "UI/Icons/Item/icon_log_fragment";
    static Sprite _fragmentIcon;

    public static Sprite LogFragmentIcon()
    {
        if (_fragmentIcon == null)
        {
            _fragmentIcon = Resources.Load<Sprite>(FragmentIconRes);
            if (_fragmentIcon == null)
                Debug.LogError("[BackpackGridVisual] 日志碎片图标加载失败：Resources/" + FragmentIconRes);
        }
        return _fragmentIcon;
    }

    /// <summary>格子底图（唯一出口）：统一走主人 2026-12-27 的道具图标框，替代旧「装备格.png」。</summary>
    public static Sprite CellBgSprite()
    {
        if (_cellBgSprite == null) _cellBgSprite = EquipRarityFrame.DefaultIconFrame();
        return _cellBgSprite;
    }

    /// <summary>背包面板底框：与战斗预制体 BackpackPanel 同款（恢复底框.png）。</summary>
    public static Sprite PanelBgSprite()
    {
        if (_panelBgSprite == null) _panelBgSprite = Resources.Load<Sprite>(PanelBgRes);
        return _panelBgSprite;
    }

    /// <summary>网格底板：与战斗预制体 GridContainer/bg 同款（图层 8.png）。</summary>
    public static Sprite GridBgSprite()
    {
        if (_gridBgSprite == null) _gridBgSprite = Resources.Load<Sprite>(GridBgRes);
        return _gridBgSprite;
    }

    /// <param name="cellAt">按 (x,y) 取真实格子；有它就不依赖 GridLayoutGroup 的数值。</param>
    public static void ClearAndPlace(
        RectTransform gridContainer,
        GridLayoutGroup layout,
        IList<ItemPlacement> items,
        Func<int, int, RectTransform> cellAt = null,
        bool enableDrag = false)
    {
        if (gridContainer == null) return;
        var layer = EnsureLayer(gridContainer);
        ResetBoundCellIcons(layer);
        var bound = BindingsFor(layer);
        ClearLayer(layer);

        if (items == null) return;
        bool canUseCells = cellAt != null && cellAt(0, 0) != null;
        if (layout == null && !canUseCells)
        {
            Debug.LogWarning("[BackpackGridVisual] 既没有 GridLayoutGroup 也取不到格子，装备无法定位");
            return;
        }

        float cellW = layout != null ? layout.cellSize.x : 0f;
        float cellH = layout != null ? layout.cellSize.y : 0f;
        float spacingX = layout != null ? layout.spacing.x : 0f;
        float spacingY = layout != null ? layout.spacing.y : 0f;
        int padL = layout != null ? layout.padding.left : 0;
        int padT = layout != null ? layout.padding.top : 0;

        for (int i = 0; i < items.Count; i++)
        {
            var p = items[i];
            float iconScale = ResolveIconScale(p.displayIconKind);   // 2026-11-05 缩放真源只此一处
            bool isItem = p.item != null;
            if (p.w < 1 || p.h < 1) continue;
            if (!isItem && p.equip == null && !p.IsDisplay) continue;

            var go = new GameObject($"Item_{p.x}_{p.y}", typeof(RectTransform));
            go.transform.SetParent(layer, false);
            var rt = go.GetComponent<RectTransform>();

            if (canUseCells && TryPlaceByCells(rt.parent as RectTransform ?? gridContainer, cellAt, p, rt))
            {
                // 用真实格子中心对齐到 Overlay 层，避免角色页/战斗页坐标空间不一致
            }
            else
            {
                float left = padL + p.x * (cellW + spacingX);
                float top = padT + p.y * (cellH + spacingY);
                float totalW = p.w * cellW + (p.w - 1) * spacingX;
                float totalH = p.h * cellH + (p.h - 1) * spacingY;

                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(left + IconPad, -(top + IconPad));
                rt.sizeDelta = new Vector2(Mathf.Max(0f, totalW - IconPad * 2f), Mathf.Max(0f, totalH - IconPad * 2f));
            }

            // 2026-10-24 主人拍板：展示位里的佣兵本命碎片直接实例化主人的碎片预制体
            //（yongbingsuipian：稀有度框体 + Mask 裁剪佣兵头像，谁的碎片用谁的头像）。
            // 预制体加载不到时返回 false，回退走原框体图路径 —— 绝不手搭节点替身。
            bool hasIcon = false;
            // 【2026-10-24 编译修复】iconImg 提到 if 块外声明：走碎片预制体路径（ownerFragCard）时没有图标 Image，interactive 段只对图标路径生效
            Image iconImg = null;
            bool ownerFragCard = p.IsDisplay && !string.IsNullOrEmpty(p.displayFragHireId)
                && TryAddOwnerFragmentCard(go.transform, rt, p.displayFragHireId, iconScale);

            if (!ownerFragCard)
            {
                Sprite sprite;
                if (p.IsDisplay) sprite = p.displayIcon;
                else if (isItem) sprite = ItemDefs.LoadIcon(p.item.defId);
                else { EquipIcons.Resolve(p.equip); sprite = p.equip.icon; }

                hasIcon = sprite != null;

                // 【2026-11-15 主人拍板】单格图标一律塞进预制体里摆好的 Icon 节点：
                // 代码不再 new Icon、不再写任何坐标/尺寸（位置真源 = 预制体）；
                // 多格装备仍走 Overlay 跨格占位，口径一字未动。
                Image cellIcon = (p.w == 1 && p.h == 1 && canUseCells)
                    ? FindCellIcon(cellAt(p.x, p.y)) : null;
                Image img;
                Transform iconParent;
                if (cellIcon != null)
                {
                    bound.Icons.Add(new BoundCellIcon
                    {
                        img = cellIcon,
                        sprite = cellIcon.sprite,
                        enabled = cellIcon.enabled,
                        raycast = cellIcon.raycastTarget,
                        active = cellIcon.gameObject.activeSelf,
                        color = cellIcon.color,
                        scale = cellIcon.rectTransform.localScale,
                        material = cellIcon.material
                    });
                    cellIcon.sprite = sprite;
                    cellIcon.enabled = true;
                    cellIcon.raycastTarget = false;
                    cellIcon.gameObject.SetActive(true);   // Refresh 开头的 GridCellUI.Clear() 会关掉它
                    // 缩放真源仍是 ResolveIconScale（主人拍板的碎片放大 / 盾牌 -20%），其余几何一字不写
                    cellIcon.rectTransform.localScale = Vector3.one *
                        (ShouldShrinkShieldIcon(isItem ? null : p.equip) ? 0.8f : 1f) * iconScale;
                    img = cellIcon;
                    iconParent = cellIcon.transform;
                }
                else
                {
                    if (p.w == 1 && p.h == 1 && canUseCells)
                        Debug.LogError("[BackpackGridVisual] 格子缺 Icon 节点，单格图标仍走 Overlay：cell=(" + p.x + "," + p.y + ")");
                    // 图标画在子节点上，宿主只负责跨格占位；多格时子节点按宽等比后垂直居中
                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    iconGo.transform.SetParent(go.transform, false);
                    var iconRt = iconGo.GetComponent<RectTransform>();
                    var newImg = iconGo.GetComponent<Image>();
                    newImg.sprite = sprite;
                    newImg.raycastTarget = false;
                    newImg.type = Image.Type.Simple;
                    newImg.enabled = true;
                    PlaceIconInHost(rt, iconRt, newImg, sprite, p.h, isItem ? null : p.equip, iconScale);
                    img = newImg;
                    iconParent = iconGo.transform;
                }
                iconImg = img;

                // 2026-10-22 主人拍板（施工单 T2）：本命碎片格（item_frag_ 前缀）在框体图标上叠佣兵头像，
                // 只加子节点不改任何几何；头图取不到按纪律 LogError 不兜底
                if (isItem) AddMercFragHeadOverlay(iconParent, p.item.defId,
                    cellIcon != null ? bound.Children : null);

                if (isItem || p.IsDisplay)
                {
                    img.color = Color.white;
                }
                else
                {
                    // 【2026-11-05 主人指令】传奇（金色）装备图标挂 SSU Shine 流光
                    // （EquipRarityMaterials UI 品质重载：传奇才挂材质，其余仍内置默认材质）；
                    // 稀有度描边照旧走 EquipRarityRim.Apply，两者不混用。
                    EquipRarityMaterials.Apply(img, p.equip != null ? p.equip.rarity : (Rarity?)null);
                    img.color = !hasIcon
                        ? (p.equipped ? new Color(0.35f, 0.35f, 0.4f, 0.95f) : new Color(0.45f, 0.5f, 0.62f, 0.95f))
                        : (p.equipped ? new Color(0.55f, 0.55f, 0.55f, 1f) : Color.white);
                }
            }

            // 稀有度描边：只有装备有稀有度，道具/展示位不画。压在图标之上、角标之下（所以放在角标之前）。
            EquipRarityRim.Apply(go.transform, (isItem || p.IsDisplay) ? (Rarity?)null : p.equip.rarity);

            // ownerFragCard 路径整卡就是视觉本体，不走名字兜底
            // 【2026-11-01 修 NRE】展示位（IsDisplay）没有 equip，原三元 false 分支直接取 p.equip.rarity
            // 必空引用 → 铺格循环中断、后面格子全不渲染（角色页每次刷新报 BackpackGridVisual.cs:203 的真凶）。
            // 修正：非装备位一律传 null 稀有度。
            if (!ownerFragCard && !hasIcon)
                AddNameFallback(go.transform,
                    p.IsDisplay ? p.displayName
                        : isItem ? (p.item.Name ?? "道具") : (EquipUiText.EquipTitleWithHand(p.equip) ?? "装备"),
                    isItem || p.IsDisplay ? (Rarity?)null : p.equip.rarity);

            if (p.IsDisplay)
            {
                // 展示位恒显数量（×1 也显示，进度是玩家关心的）
                AddCountBadge(go.transform, p.displayCount);
            }
            else if (isItem)
            {
                // 可叠加道具显示右下角数量
                if (p.item.count > 1) AddCountBadge(go.transform, p.item.count);
            }
            else
            {
                if (WeaponLoadoutRules.IsLoadoutItem(p.equip))
                    AddHandBadge(go.transform, p.equip);

                if (p.equipped)
                    AddEquippedBadge(go.transform, p.h);
            }

            // 道具恒开射线（要点开「使用/丢弃」浮层）；展示位开射线但只弹告知（不可使用/丢弃/拖拽）；
            // 拖拽本身仍只在开箱整理阶段生效
            bool interactive = enableDrag || isItem || p.IsDisplay || p.onClick != null;
            if (interactive)
            {
                if (iconImg != null) iconImg.raycastTarget = true;
                var hostImg = go.GetComponent<Image>();
                if (hostImg == null)
                {
                    hostImg = go.AddComponent<Image>();
                    hostImg.color = new Color(1f, 1f, 1f, 0.01f);
                }
                hostImg.raycastTarget = true;

                if (p.onClick != null)
                {
                    // 【2026-12-24 显式穿戴体系】角色页未穿戴装备格：点开弹「装上/替换」，不可拖拽。
                    var btn = go.GetComponent<Button>();
                    if (btn == null) btn = go.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.RemoveAllListeners();
                    var cb = p.onClick;
                    btn.onClick.AddListener(() => cb?.Invoke());
                }
                else if (p.IsDisplay)
                {
                    // 【2026-10-21 主人需求「可以查看但是不能使用」】展示位只弹通用告知框看说明，
                    // 不挂 BattleBackpackItemDrag → 没有拖拽、没有使用/丢弃浮层，天然不可用。
                    var btn = go.GetComponent<Button>();
                    if (btn == null) btn = go.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.RemoveAllListeners();
                    string dispTitle = p.displayName, dispInfo = p.displayInfo;
                    // 【2026-12-27 主人拍板】所有道具图标点开的告知窗统一走道具专用排版（标题上提/按钮下压）
                    btn.onClick.AddListener(() =>
                        StaminaConfirmPopup.ShowItemNotice(dispTitle, dispInfo, "知道了", null));
                }
                else
                {
                    var drag = go.GetComponent<BattleBackpackItemDrag>();
                    if (drag == null) drag = go.AddComponent<BattleBackpackItemDrag>();
                    drag.Equip = isItem ? null : p.equip;
                    drag.Item = isItem ? p.item : null;
                    drag.GridX = p.x;
                    drag.GridY = p.y;
                    drag.Width = p.w;
                    drag.Height = p.h;
                }
            }
        }
    }

    /// <summary>
    /// 本命碎片格叠佣兵头像（2026-10-22 主人拍板，施工单 T2）：
    /// 道具图标仍是 ItemDefs 配的稀有度框体图，在其图标子节点内铺一层
    /// MercPortraitSprites.GetHead 头像 Image（铺满图标区、preserveAspect、不接射线，
    /// 点击仍落在宿主上走使用/丢弃浮层）。非碎片道具直接返回。
    /// </summary>
    static void AddMercFragHeadOverlay(Transform iconParent, string defId, List<GameObject> runtimeChildren = null)
    {
        string hireId = MercStarDefs.HireIdOfFragmentItem(defId);
        if (string.IsNullOrEmpty(hireId)) return;

        var head = MercPortraitSprites.GetHead(hireId);
        if (head == null)
        {
            Debug.LogError("[BackpackGridVisual] 佣兵头像加载失败，碎片格只显示框体图：Resources/Icons/MercHead/" + hireId);
            return;
        }

        var go = new GameObject("MercHead", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(iconParent, false);
        // 复用预制体 Icon 时这层是挂在持久节点上的，登记好让下次刷新连同它一起销毁
        if (runtimeChildren != null) runtimeChildren.Add(go);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = head;
        img.preserveAspect = true;
        img.raycastTarget = false;
    }

    /// <summary>
    /// 展示位铺主人的碎片预制体（2026-10-24 主人拍板）：谁的碎片用谁的头像。
    /// 走 <see cref="MercFragmentCardUI.Create"/>（只换 sprite，预制体内部 suipianicon/mask/HeadIcon
    /// 的尺寸、位置、锚点一个值不动）；唯一例外是对根节点做**等比**缩放适配格子
    /// （主人定版 100×100，随身仓库格子 82×82，不缩会压到邻格）。
    /// 同时关掉卡内三张图的 raycast —— 点击要落在宿主上走告知框。
    /// 预制体加载失败返回 false，由调用方回退原框体图路径（不手搭节点）。
    /// </summary>
    static bool TryAddOwnerFragmentCard(Transform host, RectTransform hostRt, string hireId, float iconScale = 1f)
    {
        var rarity = MercRosterDefs.TryGetByHireId(hireId, out var md)
            ? md.Rarity : MercRosterDefs.MercRarity.Common;
        var card = MercFragmentCardUI.Create(host, "OwnerFragCard", rarity, hireId);
        if (card == null || card.Rect == null) return false;

        if (card.Frame != null) card.Frame.raycastTarget = false;
        if (card.MaskGraphic != null) card.MaskGraphic.raycastTarget = false;
        if (card.Head != null) card.Head.raycastTarget = false;

        float side = Mathf.Min(hostRt.rect.width, hostRt.rect.height);
        if (side > 1f)
            card.Rect.localScale = Vector3.one * Mathf.Min(1f, side / 100f) * iconScale;   // 碎片倍率由真源表给出（2026-11-08 起再 +3%）
        // 碎片整体往右 3（2026-11-11 主人指令，偏移真源见 FragmentOffsetX）：只动卡根，预制体内部不动
        card.Rect.localPosition += Vector3.right * FragmentOffsetX;
        return true;
    }

    /// <summary>
    /// 用左上格与右下格的世界角点，换算到图标父节点（Overlay）空间，按格子并集的正中心摆放。
    /// </summary>
    static bool TryPlaceByCells(RectTransform space,
        Func<int, int, RectTransform> cellAt, ItemPlacement p, RectTransform rt)
    {
        RectTransform first = cellAt(p.x, p.y);
        if (first == null || space == null) return false;
        RectTransform last = cellAt(p.x + p.w - 1, p.y + p.h - 1) ?? first;

        var corners = new Vector3[4];
        float minX = float.MaxValue, minY = float.MaxValue;
        float maxX = float.MinValue, maxY = float.MinValue;

        AccumulateLocalBounds(space, first, corners, ref minX, ref minY, ref maxX, ref maxY);
        if (last != first)
            AccumulateLocalBounds(space, last, corners, ref minX, ref minY, ref maxX, ref maxY);

        if (maxX <= minX || maxY <= minY) return false;

        Vector2 center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);

        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(
            Mathf.Max(0f, (maxX - minX) - IconPad * 2f),
            Mathf.Max(0f, (maxY - minY) - IconPad * 2f));
        // Overlay 层 pivot 在正中：父空间 (0,0) 就是格子区域中心，图标 pivot 也在正中，直接对上
        rt.anchoredPosition = center;
        rt.localScale = Vector3.one;
        return true;
    }

    static void AccumulateLocalBounds(RectTransform space, RectTransform target, Vector3[] corners,
        ref float minX, ref float minY, ref float maxX, ref float maxY)
    {
        target.GetWorldCorners(corners);
        for (int i = 0; i < 4; i++)
        {
            Vector3 local = space.InverseTransformPoint(corners[i]);
            if (local.x < minX) minX = local.x;
            if (local.x > maxX) maxX = local.x;
            if (local.y < minY) minY = local.y;
            if (local.y > maxY) maxY = local.y;
        }
    }

    /// <summary>把上次刷新时借用过的预制体 Icon 原样还原（含挂上去的头像层），再交给 ClearLayer 清 Overlay。</summary>
    static void ResetBoundCellIcons(Transform owner)
    {
        CellIconBindings bound;
        if (!_bindings.TryGetValue(owner, out bound)) return;

        for (int i = 0; i < bound.Children.Count; i++)
        {
            var child = bound.Children[i];
            if (child != null) UnityEngine.Object.Destroy(child);
        }
        bound.Children.Clear();

        for (int i = 0; i < bound.Icons.Count; i++)
        {
            var b = bound.Icons[i];
            if (b.img == null) continue;   // 场景切换后引用已销毁，跳过即可
            b.img.sprite = b.sprite;
            b.img.enabled = b.enabled;
            b.img.raycastTarget = b.raycast;
            b.img.color = b.color;
            b.img.material = b.material;
            b.img.rectTransform.localScale = b.scale;
            b.img.gameObject.SetActive(b.active);
        }
        bound.Icons.Clear();
    }

    /// <summary>
    /// 取主人预制体格子里摆好的图标槽位：城镇 CharacterUI 叫 Icon，战斗 BattleUI 叫 ItemIcon，
    /// 与 GridCellUI.itemIcon 的绑定口径一致（不按别的节点名猜图）。取不到返回 null 由调用方 LogError。
    /// </summary>
    static Image FindCellIcon(RectTransform cellRoot)
    {
        if (cellRoot == null) return null;
        var imgs = cellRoot.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < imgs.Length; i++)
        {
            string n = imgs[i].gameObject.name;
            if (n == "Icon" || n == "ItemIcon") return imgs[i];
        }
        return null;
    }

    /// <summary>
    /// 宿主负责跨格占位；图标子节点在宿主内居中。
    /// 多格装备按宽度等比缩放，避免 Image.preserveAspect 在高矩形里视觉贴顶。
    /// 盾牌图标再缩 20%，格子占位不变。
    /// </summary>
    static void PlaceIconInHost(RectTransform host, RectTransform iconRt, Image img, Sprite sprite, int gridH, EquipInstance equip = null, float iconScale = 1f)
    {
        if (host == null || iconRt == null || img == null) return;

        if (sprite == null || gridH <= 1)
        {
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            img.preserveAspect = true;
            float baseScale = ShouldShrinkShieldIcon(equip) ? 0.8f : 1f;
            iconRt.localScale = Vector3.one * baseScale * iconScale;   // 2026-11-05 职业徽记 -5% 由真源表给出
            return;
        }

        float hostW = Mathf.Max(1f, host.rect.width);
        float hostH = Mathf.Max(1f, host.rect.height);
        float sprW = Mathf.Max(1f, sprite.rect.width);
        float sprH = Mathf.Max(1f, sprite.rect.height);
        float aspect = sprW / sprH;

        float drawW = hostW;
        float drawH = drawW / aspect;
        if (drawH > hostH)
        {
            drawH = hostH;
            drawW = drawH * aspect;
        }

        if (ShouldShrinkShieldIcon(equip))
        {
            drawW *= 0.8f;
            drawH *= 0.8f;
        }

        img.preserveAspect = false;
        iconRt.localScale = Vector3.one * iconScale;
        iconRt.anchorMin = new Vector2(0.5f, 0.5f);
        iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(drawW, drawH);
        iconRt.anchoredPosition = Vector2.zero;
    }

    static bool ShouldShrinkShieldIcon(EquipInstance equip)
    {
        if (equip == null) return false;
        if (WeaponLoadoutRules.IsShield(equip)) return true;
        return equip.slotType == EquipSlotType.OffHand
               && equip.gridWidth == 2 && equip.gridHeight == 2;
    }

    /// <summary>没图标时兜底显示名字。<paramref name="rarity"/> 非空则字色跟稀有度走（2026-10-11 主人拍板）。</summary>
    static void AddNameFallback(Transform parent, string name, Rarity? rarity = null)
    {
        var go = new GameObject("NameFallback", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = string.IsNullOrEmpty(name) ? "装备" : name;
        t.alignment = TextAnchor.MiddleCenter;
        t.fontSize = 14;
        t.color = rarity.HasValue ? RarityPalette.Get(rarity.Value) : Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(4f, 4f);
        tr.offsetMax = new Vector2(-4f, -4f);
    }

    static void AddHandBadge(Transform parent, EquipInstance equip)
    {
        string badge = EquipUiText.WeaponHandBadge(equip);
        if (string.IsNullOrEmpty(badge)) return;

        var go = new GameObject("HandBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var bg = go.GetComponent<Image>();
        bg.color = new Color(0.1f, 0.12f, 0.2f, 0.75f);
        bg.raycastTarget = false;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(2f, -2f);
        rt.sizeDelta = new Vector2(68f, 24f);

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var t = textGo.AddComponent<Text>();
        t.text = badge;
        t.alignment = TextAnchor.MiddleCenter;
        t.fontSize = 18;
        t.color = new Color(0.85f, 0.95f, 1f, 1f);
        t.raycastTarget = false;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = Vector2.zero;
        tr.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// 堆叠道具/展示位右下角的数量，如「×12」。2026-10-24 主人拍板：字号 15 → 22（原来看不清）。
    /// 上限规则归收集方管（一格最多 99，超了分格），这里只照实画数。
    /// </summary>
    static void AddCountBadge(Transform parent, int count)
    {
        var go = new GameObject("CountBadge", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = "×" + count;
        t.alignment = TextAnchor.LowerRight;
        t.fontSize = 22;
        t.color = Color.white;
        t.raycastTarget = false;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();

        // 描边，保证压在任何道具/装备底图上都能看清
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(1.2f, -1.2f);

        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(2f, 1f);
        tr.offsetMax = new Vector2(-3f, -1f);
    }

    /// <summary>
    /// 「已装备」贴在跨格区域顶部。多格装备（如 1×2 剑）图标因 preserveAspect 落在上格，
    /// 原先贴底会看起来像空下格上的标签。
    /// </summary>
    static void AddEquippedBadge(Transform parent, int gridH = 1)
    {
        var go = new GameObject("EquippedBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var bg = go.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.55f);
        bg.raycastTarget = false;
        var rt = go.GetComponent<RectTransform>();
        // 多格：贴在上半格底边附近（图标常见位置）；单格：贴底
        if (gridH > 1)
        {
            rt.anchorMin = new Vector2(0.08f, 0.5f);
            rt.anchorMax = new Vector2(0.92f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 22f);
        }
        else
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 22f);
        }

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var t = textGo.AddComponent<Text>();
        t.text = "已装备";
        t.alignment = TextAnchor.MiddleCenter;
        t.fontSize = 14;
        t.color = new Color(1f, 0.92f, 0.55f, 1f);
        t.raycastTarget = false;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = Vector2.zero;
        tr.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// 未解锁行格子的外观：半透明黑遮罩 + 居中锁图标。
    /// 锁图优先复用项目现有的 Resources/UI/Common/锁（RuntimeLockSprite 内部已做了
    /// “有图用图、无图代码画”的兜底）；不新建美术资源、不改预制体。
    /// 返回的遮罩默认隐藏，由调用方按“行号 >= 已解锁行数”决定是否显示。
    /// </summary>
    public static GameObject EnsureLockOverlay(Transform cell)
    {
        if (cell == null) return null;

        var exist = FindDirectChild(cell, LockOverlayName);
        if (exist != null)
        {
            EnsureLockIcon(exist);
            return exist.gameObject;
        }

        var go = new GameObject(LockOverlayName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(cell, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var mask = go.GetComponent<Image>();
        mask.sprite = null;
        mask.color = new Color(0f, 0f, 0f, 0.55f);
        // 吃掉点击：未解锁格不可点、不可放物品（数据层本就拒绝，这里只补上交互层）
        mask.raycastTarget = true;

        EnsureLockIcon(go.transform);
        go.SetActive(false);
        return go;
    }

    /// <summary>
    /// 锁图标按格子的 44% 占比居中；用锚点而非 sizeDelta，
    /// 这样即使创建时 GridLayout 还没重建、rect 为 0 也不会缩成一点。
    /// </summary>
    static void EnsureLockIcon(Transform overlay)
    {
        if (overlay == null) return;
        if (FindDirectChild(overlay, LockIconName) != null) return;

        var go = new GameObject(LockIconName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(overlay, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.28f, 0.28f);
        rt.anchorMax = new Vector2(0.72f, 0.72f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var img = go.GetComponent<Image>();
        img.sprite = RuntimeLockSprite.Get();
        img.color = Color.white;
        img.preserveAspect = true;
        img.raycastTarget = false;
    }

    static Transform FindDirectChild(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c != null && c.name == name) return c;
        }
        return null;
    }

    static Transform EnsureLayer(RectTransform gridContainer)
    {
        var exist = gridContainer.Find(LayerName);
        if (exist != null)
        {
            EnsureLayerStretched(exist as RectTransform);
            return exist;
        }
        var go = new GameObject(LayerName, typeof(RectTransform));
        go.transform.SetParent(gridContainer, false);
        EnsureLayerStretched(go.GetComponent<RectTransform>());
        go.transform.SetAsLastSibling();
        return go.transform;
    }

    /// <summary>
    /// Overlay 层必须铺满 GridContainer。
    /// GridContainer 上有 GridLayoutGroup 时，这一层会被当成一个格子塞进去压成小方块，
    /// 装备就全跑到左上角第一格里看不见了 —— 所以必须 ignoreLayout。
    /// </summary>
    static void EnsureLayerStretched(RectTransform rt)
    {
        if (rt == null) return;
        var le = rt.GetComponent<LayoutElement>();
        if (le == null) le = rt.gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = true;

        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.localScale = Vector3.one;
    }

    static void ClearLayer(Transform layer)
    {
        if (layer == null) return;
        for (int i = layer.childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(layer.GetChild(i).gameObject);
    }
}
