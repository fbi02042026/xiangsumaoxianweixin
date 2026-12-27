using UnityEngine;
using UnityEngine.UI;

// 角色页 partial —— 2026-10-18 由 CharacterUI.cs 纯位移拆出（无逻辑改动）
// 职责：背包面板（点外收起层、8列宽规格、瘦屏防溢出自适应、翻页）
public partial class CharacterUI
{

    /// <summary>
    /// D：点面板外任意处收起。【2026-10-26 起退役】随身仓库常显（主人拍板）后不再有调用方，
    /// 点击层永不创建/点亮；方法与层保留，开关要还原把 EnsureBagAlwaysOpen 里的出口接回来即可。
    /// 运行时建一层全屏透明点击层（Image alpha 0、raycastTarget=1），
    /// 插在 BackpackPanel <b>之前</b>（即之下），所以绝不会挡住面板自己的按钮与格子。
    /// 写法参考 RewardPopupUI.SetupTapAnywhereToClose。
    /// </summary>
    void EnsureBagTapLayer()
    {
        if (!tapOutsideToCloseBag || bagPanelRoot == null) return;
        if (_bagTapLayer != null)
        {
            KeepTapLayerBehindPanel();
            return;
        }

        var parent = bagPanelRoot.parent;
        if (parent == null) return;

        var go = new GameObject("BagTapAnywhereLayer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var img = go.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f);
        img.raycastTarget = true;

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.None;
        btn.interactable = true;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(CloseBackpackPanel);

        _bagTapLayer = go;
        go.SetActive(false);   // 新建对象默认 active，先关掉，等 OpenBackpack 打开面板时才亮
        KeepTapLayerBehindPanel();
    }

    /// <summary>保证点击层排在 BackpackPanel 之前（之下），不挡面板本身。</summary>
    void KeepTapLayerBehindPanel()
    {
        if (_bagTapLayer == null || bagPanelRoot == null) return;
        int panelIdx = bagPanelRoot.GetSiblingIndex();
        if (_bagTapLayer.transform.parent != bagPanelRoot.parent) return;
        if (_bagTapLayer.transform.GetSiblingIndex() > panelIdx)
            _bagTapLayer.transform.SetSiblingIndex(panelIdx);
    }

    void SetBagTapLayerActive(bool active)
    {
        if (_bagTapLayer == null) return;
        if (_bagTapLayer.activeSelf != active)
            _bagTapLayer.SetActive(active);
        if (active) KeepTapLayerBehindPanel();
    }

    /// <summary>
    /// B：角色页背包网格的显示规格 —— 从预制体 GridLayoutGroup 读实际列数，从绑定后的格子数算行数。
    /// 只写本组件上的角色页专属网格（HeroVaultGrid）的字段，
    /// 不碰 GameConfig、物品放置逻辑与存档格式，也不碰共用组件 TownBackpackGrid。
    /// 2026-09-25：主人已经在预制体 Content/BackpackPanel/GridContainer 里手摆好格子
    /// （Cell_{显示行}_{显示列}）并调好了 GridLayoutGroup，所以这里**不再重建** —— 只绑定；
    /// 只有预制体里确实没有 GridContainer 时才兜底重建。
    /// 2026-12-20：不再硬编码列数/行数，改为从预制体实际布局读取，主人改预制体即生效。
    /// </summary>
    void ApplyWideBackpackGrid()
    {
        if (backpackGrid == null) return;

        var bag = backpackGrid as HeroVaultGrid;

        // 2026-12-20：列数必须在任何 BindFromHierarchy 之前读。BindFromHierarchy → EnsureLayoutConstraints
        // 会拿 bag.columns 回写 GridLayoutGroup.constraintCount；之前 Bind 里先绑了一次，默认 8 列
        // 把主人预制体手调的 7 列盖成了 8（21 格排成 8/8/5）。
        if (bag != null && useWideBackpackGrid)
        {
            var gridContainer = FindDeep(transform, "GridContainer");
            var gl = gridContainer != null ? gridContainer.GetComponent<GridLayoutGroup>() : null;
            if (gl != null && gl.constraintCount > 0)
                bag.columns = gl.constraintCount;
            if (bag.columns <= 0) bag.columns = WideBackpackColumns; // 兜底
        }

        // 绑定预制体里摆好的格子（全工程只此一处 BindFromHierarchy）
        backpackGrid.BindFromHierarchy(transform);

        if (bag != null)
        {
            if (useWideBackpackGrid)
            {
                int cols = bag.columns > 0 ? bag.columns : WideBackpackColumns;
                int totalRows = backpackGrid.cells.Count > 0
                    ? Mathf.Max(1, Mathf.CeilToInt((float)backpackGrid.cells.Count / cols))
                    : WideBackpackUnlockedRows;
                // 铺格坐标跟着预制体实际行列走（7 列 × 3 行 = 21 格/页），不再写死列数
                HeroVaultSystem.ConfigureLayout(cols, totalRows);
                // 2026-12-24：新机制锁判定走全局逐格前缀，不再用「整行上锁」；字段保留序列化兼容
                bag.unlockedDisplayRows = totalRows;
            }
            else
            {
                // 关掉宽规格：两个值置 0，子类会回退基类默认（4 列 / 存档真值）
                bag.columns = 0;
                bag.unlockedDisplayRows = 0;
                HeroVaultSystem.ConfigureLayout(HeroVaultSystem.DefaultColumns, HeroVaultSystem.DefaultRowsPerPage);
            }
            bag.page = 0;
        }
        _bagPage = 0;

        // 只有预制体里真的没有 GridContainer（绑定没拿到）时才兜底重建
        if (backpackGrid.gridContainer == null)
            backpackGrid.BuildGrid(bagPanelRoot != null ? bagPanelRoot : backpackGrid.transform);
        backpackGrid.Refresh();
    }

    /// <summary>背包面板左右至少留出的屏内安全边距（逻辑像素）：0＝贴边。</summary>
    const float BagPanelSideMargin = 0f;

    /// <summary>面板底边与运行时量到的底栏可见图标顶边之间的呼吸间隙（逻辑像素）：0＝齐平贴住。</summary>
    const float BagPanelBottomGap = 0f;

    /// <summary>量不到运行时底栏时的兜底留白（BottomReserve=150 + 此值）。</summary>
    const float BagPanelBottomFallbackGap = 10f;

    bool _bagPageBtnBaseCaptured;
    float _bagLeftBaseX, _bagRightBaseX;
    int _bagFitLastW = -1, _bagFitLastH = -1;

    /// <summary>屏幕尺寸变化（切分辨率 / 横竖屏 / 编辑器改视口）时自动重算，不写死任何分辨率数值。</summary>
    void LateUpdate()
    {
        if (bagPanelRoot == null || !bagPanelRoot.gameObject.activeSelf) return;
        if (Screen.width == _bagFitLastW && Screen.height == _bagFitLastH) return;
        _bagFitLastW = Screen.width;
        _bagFitLastH = Screen.height;
        ApplyBackpackPanelFit();
    }

    /// <summary>
    /// 背包窗体自适应：每次先从主人手摆的原始值重算（幂等，任何分辨率来回切换都不残留），
    /// 不写死目标分辨率，全部按父级可视区与运行时底栏实际位置推导。
    /// a) 格子自适应：算出来的格子宽度比主人调的 82 小才缩小，**只缩小不放大**；
    /// b) 面板完整可见：只有顶边超出父级顶边、或底边超出父级底边时才把 anchoredPosition.y 钳回来；
    /// c) 横向防裁（所有屏都做）：面板宽超过「父级可视宽 - 左右安全边距」时收窄到可视宽内并贴边，
    ///    同时把居中锚的 left / right 按收窄量往内补偿半宽，保持预制体相对边框的边距不变；
    /// d) 底栏避让（所有屏都做）：运行时量底栏可见图标顶边（含 SafeAreaFitter 底部内缩），
    ///    面板底边随该顶边走；量不到才回退 BottomReserve + 底部安全区 + 兜底留白。
    /// 开关关掉 → 把主人手摆的原始值完整还原后 return。
    /// 绝不改 BackpackPanel 的 anchor / pivot（都是主人手摆的）；sizeDelta.x 只在超宽时收窄。
    /// </summary>
    void ApplyBackpackPanelFit()
    {
        if (backpackGrid == null || bagPanelRoot == null) return;
        var panelRt = bagPanelRoot as RectTransform;
        var gridRt = backpackGrid.gridContainer;
        if (panelRt == null || gridRt == null) return;

        var gl = gridRt.GetComponent<GridLayoutGroup>();

        // 首次进来先把主人手摆的原始值记下来，后面还原用
        if (!_bagFitCaptured)
        {
            _bagFitBase.panelAnchorMin = panelRt.anchorMin;
            _bagFitBase.panelAnchorMax = panelRt.anchorMax;
            _bagFitBase.panelPivot = panelRt.pivot;
            _bagFitBase.panelSizeDelta = panelRt.sizeDelta;
            _bagFitBase.panelPos = panelRt.anchoredPosition;
            _bagFitBase.gridAnchorMin = gridRt.anchorMin;
            _bagFitBase.gridAnchorMax = gridRt.anchorMax;
            _bagFitBase.gridPivot = gridRt.pivot;
            _bagFitBase.gridSizeDelta = gridRt.sizeDelta;
            _bagFitBase.gridPos = gridRt.anchoredPosition;
            if (gl != null)
            {
                _bagFitBase.cellSize = gl.cellSize;
                _bagFitBase.spacing = gl.spacing;
                if (gl.padding != null)
                {
                    _bagFitBase.hasPadding = true;
                    _bagFitBase.padL = gl.padding.left;
                    _bagFitBase.padR = gl.padding.right;
                    _bagFitBase.padT = gl.padding.top;
                    _bagFitBase.padB = gl.padding.bottom;
                }
            }
            var leftRt = bagPanelRoot.Find("left") as RectTransform;
            var rightRt = bagPanelRoot.Find("right") as RectTransform;
            _bagPageBtnBaseCaptured = leftRt != null && rightRt != null;
            if (_bagPageBtnBaseCaptured)
            {
                _bagLeftBaseX = leftRt.anchoredPosition.x;
                _bagRightBaseX = rightRt.anchoredPosition.x;
            }
            _bagFitCaptured = true;
        }

        // 每次从主人手摆的原始值重算，保证同一分辨率重复调用与跨分辨率来回切换都幂等
        RestoreBackpackFit(panelRt, gridRt, gl);
        if (!enableBackpackFit) return;

        if (UiLayoutStretch.IsThinnerScreen())
        {
            // a) 格子自适应：只缩小不放大，绝不盖掉主人调好的 82
            if (gl != null)
            {
                int cols = BagDisplayColumns();
                if (cols > 0)
                {
                    float padLR = gl.padding != null ? gl.padding.left + gl.padding.right : 0f;
                    float w = (gridRt.rect.width - padLR - (cols - 1) * gl.spacing.x) / cols;
                    if (w > 0f && w < gl.cellSize.x)
                        gl.cellSize = new Vector2(w, w);
                }
            }

            // b) 面板完整可见：超出父级才钳 y（父级矩形用父级 rect 算）
            var parentRt = panelRt.parent as RectTransform;
            if (parentRt != null)
            {
                var corners = new Vector3[4];
                panelRt.GetWorldCorners(corners);
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    float y = parentRt.InverseTransformPoint(corners[i]).y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
                float dy = 0f;
                if (maxY > parentRt.rect.yMax) dy = parentRt.rect.yMax - maxY;
                else if (minY < parentRt.rect.yMin) dy = parentRt.rect.yMin - minY;
                if (dy > 0.5f || dy < -0.5f)
                    panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x, panelRt.anchoredPosition.y + dy);
            }
        }

        // c) 横向防裁：所有屏都做。面板宽超出父级可视宽才收窄（不放大），
        //    720 宽屏 → 720（贴边）；宽屏（逻辑宽 > 800 + 边距）保持主人设的 800 不动。
        var popupParentRt = panelRt.parent as RectTransform;
        if (popupParentRt != null)
        {
            float maxW = popupParentRt.rect.width - BagPanelSideMargin * 2f;
            if (maxW > 0f && panelRt.sizeDelta.x > maxW)
                panelRt.sizeDelta = new Vector2(maxW, panelRt.sizeDelta.y);

            // left/right 是居中锚，面板收窄时不会跟着左右边走 → 按收窄量往内补偿半宽，
            // 保持预制体里相对面板左右边框的 48/50px 边距，不与金边角饰重叠。
            if (_bagPageBtnBaseCaptured)
            {
                float shrink = _bagFitBase.panelSizeDelta.x - panelRt.sizeDelta.x;
                var leftRt = bagPanelRoot.Find("left") as RectTransform;
                var rightRt = bagPanelRoot.Find("right") as RectTransform;
                if (leftRt != null)
                    leftRt.anchoredPosition = new Vector2(_bagLeftBaseX + shrink * 0.5f, leftRt.anchoredPosition.y);
                if (rightRt != null)
                    rightRt.anchoredPosition = new Vector2(_bagRightBaseX - shrink * 0.5f, rightRt.anchoredPosition.y);
            }

            // 收窄后仍越界（非居中锚点等）才钳 x，与 b) 同口径
            var corners = new Vector3[4];
            panelRt.GetWorldCorners(corners);
            float minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float x = popupParentRt.InverseTransformPoint(corners[i]).x;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
            float dx = 0f;
            if (maxX > popupParentRt.rect.xMax) dx = popupParentRt.rect.xMax - maxX;
            else if (minX < popupParentRt.rect.xMin) dx = popupParentRt.rect.xMin - minX;
            if (dx > 0.5f || dx < -0.5f)
                panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x + dx, panelRt.anchoredPosition.y);
        }

        // d) 底栏避让：运行时量底栏可见图标顶边（含 SafeAreaFitter 底部内缩），
        //    面板底边随该顶边走；量不到才回退 BottomReserve + 底部安全区 + 兜底留白。
        if (popupParentRt != null)
        {
            var corners = new Vector3[4];
            panelRt.GetWorldCorners(corners);
            float minY = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                float y = popupParentRt.InverseTransformPoint(corners[i]).y;
                if (y < minY) minY = y;
            }
            float navTopY = ResolveBottomNavTopY(popupParentRt);
            float minAllowedY = !float.IsNaN(navTopY)
                ? navTopY + BagPanelBottomGap
                : popupParentRt.rect.yMin + BottomReserve
                  + SafeAreaFitter.BottomInsetUnits(panelRt) + BagPanelBottomFallbackGap;
            float lift = minAllowedY - minY;
            if (lift > 0.5f)
                panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x, panelRt.anchoredPosition.y + lift);
        }
    }

    /// <summary>
    /// 量运行时底栏可见图标顶边，换算到 parentRt 本地 Y（与 GetWorldCorners/InverseTransformPoint 同口径，
    /// 相对父级 pivot，可直接与 minY 比较）；量不到返回 float.NaN。
    /// 口径与 AdventureUI.Fit.ResolveBottomNavReserved 一致：取 BottomNav 下 Nav* 图标的最低顶边，
    /// 避开选中态 NavBg 放大 1.2 的抬高。只量不改，任何分辨率 / 安全区 / 底栏高度都自动跟上。
    /// </summary>
    static float ResolveBottomNavTopY(RectTransform parentRt)
    {
        var nav = MainBottomNav.Instance != null ? MainBottomNav.Instance.transform as RectTransform : null;
        if (nav == null || parentRt == null) return 0f;

        RectTransform bar = null;
        for (int i = 0; i < nav.childCount; i++)
        {
            var c = nav.GetChild(i) as RectTransform;
            if (c != null && c.name == "BottomNav") { bar = c; break; }
        }
        if (bar == null) return 0f;

        var corners = new Vector3[4];
        float lowestTop = float.PositiveInfinity;
        for (int i = 0; i < bar.childCount; i++)
        {
            var icon = bar.GetChild(i) as RectTransform;
            if (icon == null || icon.name == "NavBg" || !icon.gameObject.activeInHierarchy) continue;
            icon.GetWorldCorners(corners);
            float iconTop = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                float y = parentRt.InverseTransformPoint(corners[k]).y;
                if (y > iconTop) iconTop = y;
            }
            if (iconTop < lowestTop) lowestTop = iconTop;
        }
        return lowestTop < float.PositiveInfinity ? lowestTop : float.NaN;
    }

    /// <summary>把背包面板 / 网格 / 翻页按钮还原成主人手摆的原始值（每次重算前与开关关闭时走这里）。</summary>
    void RestoreBackpackFit(RectTransform panelRt, RectTransform gridRt, GridLayoutGroup gl)
    {
        if (!_bagFitCaptured) return;
        panelRt.anchorMin = _bagFitBase.panelAnchorMin;
        panelRt.anchorMax = _bagFitBase.panelAnchorMax;
        panelRt.pivot = _bagFitBase.panelPivot;
        panelRt.sizeDelta = _bagFitBase.panelSizeDelta;
        panelRt.anchoredPosition = _bagFitBase.panelPos;
        gridRt.anchorMin = _bagFitBase.gridAnchorMin;
        gridRt.anchorMax = _bagFitBase.gridAnchorMax;
        gridRt.pivot = _bagFitBase.gridPivot;
        gridRt.sizeDelta = _bagFitBase.gridSizeDelta;
        gridRt.anchoredPosition = _bagFitBase.gridPos;
        if (_bagPageBtnBaseCaptured && bagPanelRoot != null)
        {
            var leftRt = bagPanelRoot.Find("left") as RectTransform;
            var rightRt = bagPanelRoot.Find("right") as RectTransform;
            if (leftRt != null)
                leftRt.anchoredPosition = new Vector2(_bagLeftBaseX, leftRt.anchoredPosition.y);
            if (rightRt != null)
                rightRt.anchoredPosition = new Vector2(_bagRightBaseX, rightRt.anchoredPosition.y);
        }
        if (gl != null)
        {
            gl.cellSize = _bagFitBase.cellSize;
            gl.spacing = _bagFitBase.spacing;
            if (_bagFitBase.hasPadding)
                gl.padding = new RectOffset(_bagFitBase.padL, _bagFitBase.padR, _bagFitBase.padT, _bagFitBase.padB);
        }
    }

    /// <summary>
    /// 拿角色页专属网格实例。预制体上可能同时挂着通用 TownBackpackGrid 与 HeroVaultGrid，
    /// GetComponent&lt;TownBackpackGrid&gt;() 的返回顺序不确定，所以遍历全部：
    /// 只认 HeroVaultGrid，其余通用组件运行时停用（enabled = false，不写盘、不改预制体），
    /// 避免两个组件抢同一个 GridContainer。
    /// </summary>
    HeroVaultGrid ResolveBagGrid()
    {
        HeroVaultGrid bag = null;
        var all = GetComponents<TownBackpackGrid>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is HeroVaultGrid b) bag = b;
            else all[i].enabled = false;        // 停用预制体上自带的通用组件
        }
        if (bag == null) bag = gameObject.AddComponent<HeroVaultGrid>();
        backpackGrid = bag;                     // 字段类型保持 TownBackpackGrid 不变
        return bag;
    }

    /// <summary>
    /// C：格子下面的左右翻页按钮。预制体优先（2026-12-26 新资源：BackpackPanel/left、BackpackPanel/right，
    /// 只带 Image 没有 Button，这里运行时补挂 Button；旧名 PrevPageButton/NextPageButton、上一页/下一页 仍兼容），
    /// 都找不到才在 GridContainer 同级、它之后运行时创建。
    /// </summary>
    void EnsureBagPageButtons()
    {
        if (bagPanelRoot == null) return;

        // 角色页 32 格（8 列 × 4 显示行）一页就把 16 个逻辑格全显示完了，第 2 页没有新内容 →
        // 翻页没有意义：只有 BagPageCount() > 1 时才创建 / 显示按钮，否则找到也隐藏，绝不新建无用按钮。
        if (BagPageCount() <= 1)
        {
            if (bagPrevPageButton == null) bagPrevPageButton = FindBagPageBtn(PrevBagPageNames);
            if (bagNextPageButton == null) bagNextPageButton = FindBagPageBtn(NextBagPageNames);
            if (bagPrevPageButton != null && bagPrevPageButton.gameObject.activeSelf)
                bagPrevPageButton.gameObject.SetActive(false);
            if (bagNextPageButton != null && bagNextPageButton.gameObject.activeSelf)
                bagNextPageButton.gameObject.SetActive(false);
            return;
        }

        if (bagPrevPageButton == null) bagPrevPageButton = FindBagPageBtn(PrevBagPageNames);
        if (bagNextPageButton == null) bagNextPageButton = FindBagPageBtn(NextBagPageNames);

        if (bagPrevPageButton != null && !bagPrevPageButton.gameObject.activeSelf)
            bagPrevPageButton.gameObject.SetActive(true);
        if (bagNextPageButton != null && !bagNextPageButton.gameObject.activeSelf)
            bagNextPageButton.gameObject.SetActive(true);

        // 2026-12-24：3 页翻页按钮挪到面板左右两侧（x=±285，宽 96），
        // 让出中间 [-170,170] 给体力药水条目（同在 BagPageButtonY 行），互不重叠、不裁切。
        if (bagPrevPageButton == null) bagPrevPageButton = BuildBagPageBtn("PrevPageButton", "◀", -285f);
        if (bagNextPageButton == null) bagNextPageButton = BuildBagPageBtn("NextPageButton", "▶", 285f);

        if (bagPrevPageButton != null)
        {
            bagPrevPageButton.onClick.RemoveAllListeners();
            bagPrevPageButton.onClick.AddListener(PrevBagPage);
        }
        if (bagNextPageButton != null)
        {
            bagNextPageButton.onClick.RemoveAllListeners();
            bagNextPageButton.onClick.AddListener(NextBagPage);
        }
        EnsureBagPageLabel();
        RefreshBagPageLabel();
    }

    // 翻页按钮节点名候选（按序找第一个命中的）：新资源 left/right 在前，旧英文/中文名兜底
    static readonly string[] PrevBagPageNames = { "left", "Left", "PrevPageButton", "上一页" };
    static readonly string[] NextBagPageNames = { "right", "Right", "NextPageButton", "下一页" };

    Button FindBagPageBtn(string[] names)
    {
        if (bagPanelRoot == null || names == null) return null;
        for (int i = 0; i < names.Length; i++)
        {
            var tf = bagPanelRoot.Find(names[i]);
            if (tf == null) continue;
            // 2026-12-26：新资源箭头节点只给了 Image（raycastTarget=1），没有 Button → 运行时补挂
            var btn = tf.GetComponent<Button>();
            if (btn == null) btn = tf.gameObject.AddComponent<Button>();
            if (btn.targetGraphic == null) btn.targetGraphic = tf.GetComponent<Image>();
            return btn;
        }
        return null;
    }

    Button BuildBagPageBtn(string name, string label, float x)
    {
        if (bagPanelRoot == null) return null;
        var img = CreateImg(bagPanelRoot, name, new Color(0.45f, 0.36f, 0.2f, 0.95f));
        Set(img.rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, x, BagPageButtonY, 96f, 44f);
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var tx = CreateTxt(img.transform, "Label", label, 26, new Color(1f, 0.95f, 0.8f));
        Stretch(tx.rectTransform);
        return btn;
    }

    /// <summary>
    /// 页码标签「第X/3页」：2026-12-26 主人新资源已在面板左上放好底框 BackpackPanel/yeshu 与
    /// 子节点 Text (Legacy)，这里优先绑它（不改节点位置/字号/颜色）；只有预制体确实没有时才运行时建树兜底。
    /// </summary>
    void EnsureBagPageLabel()
    {
        if (_bagPageLabel != null || _bagPageLabelMissing || bagPanelRoot == null) return;

        // 1) 新预制体：yeshu 下的 Text (Legacy)
        var yeshu = bagPanelRoot.Find("yeshu");
        if (yeshu != null)
        {
            var prefabTxt = yeshu.GetComponentInChildren<Text>(true);
            if (prefabTxt != null)
            {
                _bagPageLabel = prefabTxt;
                return;
            }
            // 缺节点只 LogError 不兜底：不再建第二份运行时页码盖在 yeshu 底框上
            _bagPageLabelMissing = true;
            Debug.LogError("[CharacterUI] 背包页码底框 yeshu 下没有 Text，页码不显示（不兜底建第二份）");
            return;
        }

        // 2) 旧运行时建过的 BagPageLabel
        var existing = bagPanelRoot.Find("BagPageLabel");
        if (existing != null)
        {
            var old = existing.GetComponent<Text>();
            if (old != null) { _bagPageLabel = old; return; }
            Destroy(existing.gameObject);
        }
        // 3) 兜底：运行时建（旧预制体布局坐标）
        var tx = CreateTxt(bagPanelRoot, "BagPageLabel", "", 22, new Color(1f, 0.94f, 0.76f));
        // 与预制体 BackpackPanel/Image（标题条）同高：面板高 476、中心 238，标题中心距顶 29.5 → 居中锚 y=208.5
        Set(tx.rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, -250f, 208.5f, 140f, 40f);
        GameFonts.ApplyToHierarchy(tx.transform);
        _bagPageLabel = tx;
    }

    void RefreshBagPageLabel()
    {
        if (_bagPageLabel == null) EnsureBagPageLabel();
        if (_bagPageLabel != null)
            _bagPageLabel.text = $"第{_bagPage + 1}/{BagPageCount()}页";
    }

    /// <summary>
    /// 【2026-12-24 主人拍板】背包有效页数固定 3 页（每页 21 格，共 63 格）。
    /// 翻页查看自由、不受解锁进度限制：哪怕第 1 页只开了一半，也能翻到第 2、3 页去看（那边格子全锁），
    /// 只有「开格子」才按全局严格顺序（见 BackpackCellUnlockPopup.ShowHeroVaultSlot）。
    /// 返回值恒为 GameConfig.HERO_VAULT_PAGE_COUNT(3)，绝不返回 0。
    /// </summary>
    int BagPageCount()
    {
        return GameConfig.HERO_VAULT_PAGE_COUNT;
    }

    /// <summary>背包网格的显示行数（总格数 ÷ 显示列数）。</summary>
    int BagDisplayRowCount()
    {
        int cols = BagDisplayColumns();
        if (backpackGrid == null || cols <= 0) return 0;
        return Mathf.CeilToInt((float)backpackGrid.cells.Count / cols);
    }

    /// <summary>背包网格的显示列数（角色页 8 列；基类 / 弹窗为 GameConfig.BACKPACK_WIDTH）。</summary>
    int BagDisplayColumns()
    {
        if (backpackGrid is HeroVaultGrid bag && bag.columns > 0) return bag.columns;
        return GameConfig.BACKPACK_WIDTH;
    }

    public void PrevBagPage() => StepBagPage(-1);
    public void NextBagPage() => StepBagPage(1);

    /// <summary>
    /// 右上角「整理」按钮 = 排序开关（纯显示层重排，不动画、不动存档）。
    /// 【2026-12-24 主人拍板「按 1 种类 2 品质」】开：先按种类聚拢（装备在最前，其后本命碎片 / 职业徽记 /
    /// 招募卷轴 / 日志碎片 / 其他道具），同类内按品质（稀有度）从高到低；
    /// 关：恢复默认获得顺序（同类物品先沾满前面的格子到 99，再按获得顺序往后占格）。
    /// </summary>
    void ToggleBagSort()
    {
        _bagSortedByRarity = !_bagSortedByRarity;
        HeroVaultSystem.SortByRarity = _bagSortedByRarity;
        UIManager.Instance?.ShowToast(_bagSortedByRarity ? "已整理：按种类、品质排序" : "已恢复获得顺序");
        RefreshBag();
    }

    /// <summary>翻页：只改显示用的页索引并刷新，绝不移动/删除任何存档道具。</summary>
    void StepBagPage(int delta)
    {
        int pages = BagPageCount();
        if (pages <= 1)
        {
            UIManager.Instance?.ShowToast("没有更多页");
            return;
        }

        int next = Mathf.Clamp(_bagPage + delta, 0, pages - 1);
        if (next == _bagPage)
        {
            UIManager.Instance?.ShowToast("没有更多页");
            return;
        }

        _bagPage = next;
        if (backpackGrid is HeroVaultGrid bag) bag.page = next;
        RefreshBag();
        RefreshBagPageLabel();
    }
}
