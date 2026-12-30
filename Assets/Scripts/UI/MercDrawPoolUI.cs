using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 佣兵池（抽奖池）界面：上方 5 格上阵队列 + 下方已获得/未获得大列表。
/// <para>【2026-10-23 主人拍板】本文件只留：字段 / 生命周期 / 节点绑定与事件 / 刷新主流程。
/// 队列交互见 .Swap.cs，展示绘制见 .Art.cs，列表卡见 .Cards.cs，流式布局见 .Flow.cs，槽位见 .Slots.cs。</para>
/// </summary>
public partial class MercDrawPoolUI : MonoBehaviour
{
    static MercDrawPoolUI _instance;

    GameObject _root;
    Text _poolCountText;
    Text _ownedCountText;
    readonly List<GameObject> _poolSlots = new List<GameObject>();
    RectTransform _ownedContent;
    readonly List<GameObject> _ownedCards = new List<GameObject>();
    /// <summary>【2026-11-16】已获得列表卡按 hireId 索引（MercSwapHint 要指到某张卡上，不靠节点名字反查）。</summary>
    readonly Dictionary<string, RectTransform> _ownedCardRects = new Dictionary<string, RectTransform>();
    readonly List<GameObject> _lockedCards = new List<GameObject>();
    /// <summary>
    /// 【2026-10-23 主人拍板】列表卡复用池：刷新时不再 Destroy 几十张卡再重建，
    /// 隐藏后留着下次复用。安全前提：FillTemplateCard 每轮全量重填内容，
    /// 且按钮监听先 RemoveAllListeners 再绑（见 Cards.cs），复用不会累积回调。
    /// </summary>
    readonly List<GameObject> _ownedCardPool = new List<GameObject>();
    readonly List<GameObject> _lockedCardPool = new List<GameObject>();

    // 替换弹窗（旧方案：池满弹面板选换下谁；2026-10-17 二次拍板废弃不弹，改为直接点队列格子，
    // 节点与绑定保留不删，仅不再 Show）
    GameObject _replacePanel;
    Text _replaceTitle;
    RectTransform _replaceContent;
    string _replacingInId;
    /// <summary>【2026-10-17 二次拍板】替换点选态：true = 等玩家点上方队列格子换下谁（不弹任何窗体）。</summary>
    bool _swapSelecting;
    /// <summary>【2026-11-23】点选态下方中间的「取消替换」按钮（运行时建树，Refresh 控显隐）。</summary>
    GameObject _cancelSwapBtn;

    // 点选态动态效果：队列已上阵格子绕中心左右旋转（2026-10-18 主人拍板：不再左右位移），退出点选态必须还原角度
    Coroutine _swapSwayCo;
    readonly Dictionary<GameObject, float> _swapSwayBase = new Dictionary<GameObject, float>();    // 基准 = 格子自身旋转 Z
    readonly Dictionary<GameObject, float> _swapSwayPhase = new Dictionary<GameObject, float>();   // 每卡独立相位（2026-10-18）
    const float SwapSwayAmpDeg = 6f;  // 晃动角度幅度（度，绕格子中心左右摆）
    const float SwapSwaySpeed = 6f;   // 晃动角速度（弧度/秒，周期约 1 秒）

    // 列表卡模板（预制体 Panel/Slot；2026-10-18 主人拍板：点卡一次直接弹详情弹窗，
    // 卡上「查看/替换」双钮不再接线、仅保持隐藏；【2026-10-22 主人拍板】卡上新增「升阶」钮
    // 由代码在克隆路径绑定（见 Cards.cs FillTemplateCard））
    GameObject _listTemplate;

    /// <summary>本地编辑态（每次操作后从存档重读，改动即时写盘）。
    /// 【2026-10-20 主人拍板】保序 List：队列按玩家放置顺序展示，不再按稀有度自动排序。</summary>
    readonly List<string> _picked = new List<string>();

    const int GridCols = 5;
    const float CardW = 200f;
    const float CardH = 150f;
    const float GridGap = 10f;
    const float GridPad = 10f;

    public static MercDrawPoolUI Instance => _instance;
    public bool IsOpen => _root != null && _root.activeSelf;

    /// <summary>预制体路径（Resources 相对）。2026-10-15 主人拍板：抽奖池改预制体实例化；缺失时回落运行时建树并报错（不静默）。</summary>
    const string PrefabPath = "Prefabs/Town/MercDrawPoolUI";

    // ============================================================
    // 对外入口（唯一）
    // ============================================================

    public static void Show()
    {
        Ensure().Open();
    }

    static MercDrawPoolUI Ensure()
    {
        if (_instance != null) return _instance;

        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab != null)
        {
            var inst = Object.Instantiate(prefab);
            inst.name = "MercDrawPoolUI";
            DontDestroyOnLoad(inst);
            var ui = inst.GetComponent<MercDrawPoolUI>();
            if (ui != null)
            {
                ui.BindFromHierarchy();
                _instance = ui;
                return _instance;
            }
            Debug.LogError("[MercDrawPoolUI] 预制体缺 MercDrawPoolUI 组件，回落运行时建树");
            Object.Destroy(inst);
        }
        else
        {
            Debug.LogError("[MercDrawPoolUI] 预制体缺失（Resources/" + PrefabPath + "），回落运行时建树");
        }

        var go = new GameObject("MercDrawPoolUI");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<MercDrawPoolUI>();
        return _instance;
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    void Open()
    {
        TownSaveAlign.AlignAll();

        // 【2026-10-17 主人报「所有弹窗都有几率变大」】画布参数只在创建时（BindFromHierarchy）套过一次，
        // 场景切换的 RefreshDdolCanvases 只换 worldCamera 不重套缩放，城镇/战斗相机来回切后
        // 弹窗会带着烙死的旧映射渲染整块变大。按 UICanvasSetup.RefreshPopup 的既有口径
        // （「DDOL 弹窗每次 Show/Open 时调用」）每次开界面重套一遍，与 PlayerJobSelectUI 一同修复。
        var popupCanvas = GetComponent<Canvas>();
        if (popupCanvas != null)
            UICanvasSetup.RefreshPopup(popupCanvas, GameConfig.UiSort.TownPopup);

        // 【2026-10-16 重写时序】必须先激活、再收编、最后填数据：
        // 旧版先 Refresh（触发大滚动收编）后 SetActive(true)，未激活节点不参与布局，
        // 收编量到的世界矩形全错 → 内容被 RectMask2D 整体裁光（弹窗只剩标题/分割线）。
        if (_root != null)
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }

        if (!_masterReady && _restructurePanel != null)
        {
            SetupMasterList(_restructurePanel);
            // 成功才清；失败（缺节点/未激活）保留，下次 Open 再试
            if (_masterReady) _restructurePanel = null;
        }

        // 【2026-12-13 主人拍板】开窗先记队列基线：老档进队列时若已成型，不补弹「羁绊达成」，
        // 只认「本次打开后从无到有凑成」那一刻。
        BondAchievePopupUI.MarkQueueBaseline();
        ReloadPicked();
        Refresh();
        // 每次打开列表都回到顶部（收编当帧收编流程里也设了一次；这里兜重开场景）
        if (_masterScroll != null) _masterScroll.verticalNormalizedPosition = 1f;
        GameFonts.ApplyToHierarchy(transform);

        // 【2026-10-24 主人拍板「提取顶条资源条，哪个界面要显示就显示」】招募队列弹窗也显示
        // 金币/钻石两列（全局唯一 ResourceStrip，开窗借来、关窗归还主界面；升阶嵌套见 RefreshForAscendClosed）。
        if (_root != null)
            ResourceStrip.Show(_root.transform, ResourceStrip.Mode.GoldDia);

        // 【2026-11-16】开窗先收掉可能占屏的外层气泡（主界面「去酒馆」/酒馆页「进队列」），
        // 否则 TutorialHintUI.IsVisible 被占，第②条指卡气泡会被 TryShow 挡掉（主人报「队列里没提示」）。
        MercSwapHint.DismissOuterOnPopup(rollback: false);   // 玩家已进队列=③使命完成，标记保持，关窗不再弹
        // 【2026-11-16 主人需求】队列里「点替换可以把谁换下来」箭头气泡：等一帧让卡布局量准再指。
        StartCoroutine(CoSwapHintAfterLayout());
    }

    void ReloadPicked()
    {
        _picked.Clear();
        var data = SaveSystem.Instance?.Data;
        if (data?.mercDrawPool == null) return;
        foreach (string hireId in data.mercDrawPool)
            if (!string.IsNullOrEmpty(hireId) && !_picked.Contains(hireId)) _picked.Add(hireId);
    }

    /// <summary>单次改动落盘 + 重读 + 全量刷新（改动即时生效，无「确定」步骤）。</summary>
    void Commit()
    {
        SaveSystem.Instance?.Save();
        ReloadPicked();
        Refresh();
        // 【2026-12-13 主人拍板】队列凑成配方从无 → 有（「上阵」＝进队列）→ 弹羁绊达成；
        // 判定与去重都在弹窗侧（SquadBondDefs.Resolve 唯一真源），这里只发「变了」一个信号。
        BondAchievePopupUI.NotifyQueueChanged();
    }

    void Close()
    {
        if (_replacePanel != null) _replacePanel.SetActive(false);
        ExitSwapSelecting();   // 替换点选态跟窗口一起收
        if (BattleHeadTalkUI.Instance != null && BattleHeadTalkUI.Instance.IsShowing)
            BattleHeadTalkUI.Instance.HideNow();   // 【2026-11-24】关窗收掉上阵气泡，防飘到别的界面
        ResourceStrip.Release();   // 【2026-10-24】资源条归还主界面顶条（与 Open 的 Show 成对）
        if (_root != null) _root.SetActive(false);
    }

    // ============================================================
    // 队列内换人箭头提示（2026-11-16 主人需求）
    // ============================================================

    /// <summary>取某张「已获得」列表卡的 RectTransform（MercSwapHint 指卡用）。
    /// 索引每次 RefreshOwned 重填；卡没建出来 / 不在已获得段返回 null。
    public RectTransform GetOwnedCardRect(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return null;
        return _ownedCardRects.TryGetValue(hireId, out var rt) && rt != null ? rt : null;
    }

    /// <summary>开窗后等一帧（卡 RectTransform 才量得准）再试一次换人箭头气泡；关窗则作罢。
    /// 一次性标记由 MercSwapHint 自己管，这里重复调用无副作用。</summary>
    System.Collections.IEnumerator CoSwapHintAfterLayout()
    {
        yield return null;
        if (!IsOpen) yield break;
        MercSwapHint.TryShowRosterCard(this);
    }

    // ============================================================
    // 预制体实例化：层级回绑 + 事件重绑
    // ============================================================

    /// <summary>
    /// 预制体实例化后调用：从层级按名回填字段 + 重绑画布（摄像机模式）+ 重绑按钮事件。
    /// 2026-10-15 主人拍板改预制体路线；私有 List 字段不进 prefab，全靠按名回找。
    /// </summary>
    void BindFromHierarchy()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownPopup);

        _root = transform.Find("Root")?.gameObject;
        var panel = _root != null ? _root.transform.Find("Panel") : null;

        _poolCountText = panel != null ? panel.Find("top/PoolCount")?.GetComponent<Text>() : null;

        // 【2026-12-22 主人拍板】「当前已有 X/Y 佣兵」改动态真实数（节点 center/PoolCount1）
        _ownedCountText = panel != null ? panel.Find("center/PoolCount1")?.GetComponent<Text>() : null;

        var poolGrid = panel != null ? panel.Find("top/PoolGrid") : null;
        if (poolGrid != null)
        {
            // 【2026-12-12 主人拍板「砍到 3 固定」】队列恒 3 格：预制体多出的 Slot3/Slot4 隐藏
            for (int i = 0; i < poolGrid.childCount; i++)
            {
                var slotGo = poolGrid.GetChild(i).gameObject;
                if (i >= SaveData.DrawPoolMaxSlots) slotGo.SetActive(false);
                _poolSlots.Add(slotGo);
            }
        }

        _ownedContent = panel != null ? panel.Find("center/OwnedScroll/Content")?.GetComponent<RectTransform>() : null;

        _replacePanel = panel != null ? panel.Find("ReplacePanel")?.gameObject : null;
        if (_replacePanel != null)
        {
            var box = _replacePanel.transform.Find("Box");
            _replaceTitle = box != null ? box.Find("RTitle")?.GetComponent<Text>() : null;
            _replaceContent = box != null ? box.Find("RViewport/RContent")?.GetComponent<RectTransform>() : null;
        }

        // 列表卡模板（2026-10-17 主人拍板：Panel/Slot 自带「查看/替换」双钮，列表卡全克隆它）
        _listTemplate = panel != null ? panel.Find("Slot")?.gameObject : null;
        if (_listTemplate != null) _listTemplate.SetActive(false);
        else Debug.LogError("[MercDrawPoolUI] 列表卡模板 Panel/Slot 缺失 → 列表无法建卡");

        // 列表结构（【2026-12-28 主人拍板】上下两块各自滚动、段头固定不动）：
        // top 招募池固定不动；center/OwnedScroll 滚已获得卡，down/LockedScroll 滚未获得卡，
        // 两段头留在 center/down 上不随列表滚。搭建必须等 Root 激活后（见 Open）。
        _restructurePanel = panel;

        WireClicks();

        // 【2026-11-23 主人要求】点选态下方中间的「取消替换」按钮：运行时建树（不动预制体），
        // 复用 Art.cs 的 MakeBtn 统一外观；显隐由 Refresh 一处按 _swapSelecting 控制，点它走 ExitSwapSelecting。
        if (panel != null)
        {
            var cancelSwapBtn = MakeBtn(panel.transform, "BtnCancelSwap", "取消", new Vector2(0.5f, 0.06f), ExitSwapSelecting);
            // 【2026-11-24 主人拍板】按钮底图换用现成「取消按钮」（深红圆角，100×33≈150×48 比例），文字只留「取消」并上移 2px
            SetBtnSprite(cancelSwapBtn, ArtCommon + "取消按钮");
            var cancelLabelRt = cancelSwapBtn != null ? cancelSwapBtn.transform.Find("Label") as RectTransform : null;
            if (cancelLabelRt != null)
            {
                cancelLabelRt.offsetMin = new Vector2(cancelLabelRt.offsetMin.x, cancelLabelRt.offsetMin.y + 2f);
                cancelLabelRt.offsetMax = new Vector2(cancelLabelRt.offsetMax.x, cancelLabelRt.offsetMax.y + 2f);
            }
            _cancelSwapBtn = cancelSwapBtn != null ? cancelSwapBtn.gameObject : null;
        }
        if (_cancelSwapBtn != null) _cancelSwapBtn.SetActive(false);

        if (_root != null) _root.SetActive(false);
    }

    /// <summary>按钮事件重绑（预制体实例化路；prefab 序列化不存匿名监听，必须代码补绑）。</summary>
    void WireClicks()
    {
        if (_root == null) return;
        var panel = _root.transform.Find("Panel");
        if (panel == null) return;

        var dimBtn = _root.transform.Find("Dim")?.GetComponent<Button>();
        if (dimBtn != null)
        {
            dimBtn.onClick.RemoveAllListeners();
            dimBtn.onClick.AddListener(Close);
        }

        var closeBtn = panel.Find("BtnCloseX")?.GetComponent<Button>();
        if (closeBtn != null)
        {
            closeBtn.onClick.RemoveAllListeners();
            closeBtn.onClick.AddListener(Close);
        }

        // 【2026-10-22 主人拍板】窗口级「Btn进阶」入口作废：升阶按钮已由主人挪进佣兵卡片 Slot 里
        // （查看/替换/升阶三钮），绑定改到每张克隆卡上，见 Cards.cs FillTemplateCard。
        // 【2026-10-23 主人拍板】队列格右上角红「−」下架钮（quxiao）整体作废：队列中的佣兵不许取消，
        // 换人只能点已拥有列表卡详情弹窗的「替换」——防玩家下架让抽奖池变小。OnRemoveClick 一并删除。

        for (int i = 0; i < _poolSlots.Count; i++)
        {
            // 预制体 SlotN 只有 Image（无 Button），运行时补：点格 = 看图鉴 / 锁格提示
            var slotImg = _poolSlots[i].GetComponent<Image>();
            if (slotImg != null) slotImg.raycastTarget = true;
            var btn = _poolSlots[i].GetComponent<Button>();
            if (btn == null) btn = _poolSlots[i].AddComponent<Button>();
            if (btn.targetGraphic == null && slotImg != null) btn.targetGraphic = slotImg;
            int idx = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnPoolSlotClick(idx));
        }
        Debug.Log("[MercDrawPoolUI] 事件重绑：池格=" + _poolSlots.Count
            + " 关闭钮=" + (closeBtn != null) + " 暗区钮=" + (dimBtn != null)
            + " 替换弹窗=" + (_replacePanel != null));

        if (_replacePanel != null)
        {
            var rpDim = _replacePanel.GetComponent<Button>();
            if (rpDim != null)
            {
                rpDim.onClick.RemoveAllListeners();
                rpDim.onClick.AddListener(() => _replacePanel.SetActive(false));
            }
            var rpBox = _replacePanel.transform.Find("Box")?.GetComponent<Button>();
            if (rpBox != null)
            {
                rpBox.onClick.RemoveAllListeners();
                rpBox.onClick.AddListener(() => { });
            }
            var rpCancel = _replacePanel.transform.Find("Box/RCancel")?.GetComponent<Button>();
            if (rpCancel != null)
            {
                rpCancel.onClick.RemoveAllListeners();
                rpCancel.onClick.AddListener(() => _replacePanel.SetActive(false));
            }
        }
    }

    // 列表结构字段（_restructurePanel/_masterReady/_masterContent/_masterScroll/
    // _flowOwnedHeadNodes/_flowLockedHeadNodes/_hOwnedHead/_hLockedHead/_flowLockedCardsY 等）
    // 统一在 MercDrawPoolUI.Flow.cs（整体大滚动：top 以下整块一条 ScrollRect，两段头收进 Content 跟随滚动）

    // ============================================================
    // 刷新
    // ============================================================

    /// <summary>
    /// 升星弹窗（MercAscendUI）关闭后的回调入口：酒馆队列界面正开着才重刷，
    /// 让卡内「升阶」钮的亮/灰（材料+资金够不够）与最新星级同步（2026-10-23 二改口径）；未开界面时零开销。
    /// </summary>
    public static void RefreshForAscendClosed()
    {
        // 2026-11-08：升星消耗了碎片/徽记/资金，入口红点（酒馆页队列图标 + 底部导航酒馆）要同步灭。
        MercStarRedDot.Refresh();
        if (_instance != null && _instance.gameObject.activeInHierarchy)
        {
            _instance.Refresh();
            // 【2026-10-24】升阶关窗把资源条 Release 回了主界面顶条；队列弹窗还开着就把条借回来
            //（嵌套链：队列 Show → 升阶 Show 迁走 → 升阶 Release 归主界面 → 这里再 Show 回队列）。
            if (_instance._root != null && _instance._root.activeSelf)
                ResourceStrip.Show(_instance._root.transform, ResourceStrip.Mode.GoldDia);
        }
    }

    void Refresh()
    {
        // 大滚动收编已移到 Open()：先激活 Root，再收编，再首次 Refresh（见 Open 注释）。
        var data = SaveSystem.Instance?.Data;
        int slots = data != null ? data.DrawPoolSlots : SaveData.DrawPoolDefaultSlots;

        // 【2026-12-22 主人拍板】删「当前可配置 X/Y 佣兵」文案（代码赋值已移除，预制体静态文本也清空）

        // 队列不自动排序：按玩家放置顺序展示（2026-10-20 主人拍板，覆盖早前「按稀有度自动排列」口径）
        var ordered = _picked;

        for (int i = 0; i < _poolSlots.Count; i++)
        {
            bool open = i < slots;
            string hireId = i < ordered.Count ? ordered[i] : null;
            RefreshPoolSlot(_poolSlots[i], i, open, hireId);
        }

        // 替换点选态：队列已上阵格子盖黄底高亮，点谁换谁（2026-10-17 二次拍板：不弹替换面板）
        if (_swapSelecting) ApplySwapSelectMarks();
        // 【2026-11-23】「取消替换」按钮显隐只认点选态，一处控制不遗漏（进/出/关窗重开都经 Refresh）
        if (_cancelSwapBtn != null) _cancelSwapBtn.SetActive(_swapSelecting);

        RefreshOwned();
        RefreshLocked();
        // 【2026-12-30 主人拍板】列表入场动效：每张卡从下依次淡入（位移 8px，不大）。
        // 复用项目统一入口 UiListStagger：自动取 Content 前 12 张卡，alpha 0→1 + 从下 8px 滑回。
        // filter 只动卡（名字 OwnedCard/LockedCard 开头），段头（yiyongyou/OwnedHead/weiyongyou/LockedHead）保持原样。
        // 与 RefreshOwned/RefreshLocked 同口径：_masterContent 为空时回退 _ownedContent（同一个 Content 节点）。
        var animContent = _masterContent != null ? _masterContent : _ownedContent;
        if (animContent != null)
            UiListStagger.Play(this, animContent, step: 0.03f, duration: 0.22f, offsetPx: 8f,
                filter: t => t.name.StartsWith("OwnedCard") || t.name.StartsWith("LockedCard"));
#if UNITY_EDITOR
        CheckFlowLayout();   // 布局自检（每会话一次）：内容飞出视口当场报错，不许静默空白
#endif
    }

    void RefreshOwned()
    {
        RecycleCards(_ownedCards, _ownedCardPool);
        _ownedCardRects.Clear();   // 【2026-11-16】索引跟着本轮重建的卡走，旧卡已回收
        var data = SaveSystem.Instance?.Data;

        // 【2026-12-22 主人拍板】「当前已有 X/Y 佣兵」动态显示真实拥有数
        if (_ownedCountText != null)
        {
            int owned = data?.unlockedMercIds != null ? data.unlockedMercIds.Count : 0;
            int total = 0;
            var all = MercRosterDefs.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (string.IsNullOrEmpty(all[i].HireId)) continue;
                if (GameConfig.GetMercTier(all[i].AssetId) == MercTier.Npc) continue;
                total++;
            }
            _ownedCountText.text = "当前已有" + owned + "/" + total + "佣兵";
        }

        var content = _masterContent != null ? _masterContent : _ownedContent;
        if (!_cardMetricsReady && content != null) MeasureCardMetrics(content);

        // 【2026-12-30 还原整体大滚动】已获得段头 = 大滚动第一个元素（跟随滚动），未获得段头紧跟已获得卡底。
        // 卡片 startY 用 _hOwnedHead + HeadToCardsGap：段头占 Content 顶部 h，卡从段头之下开始排。
        PlaceCluster(_flowOwnedHeadNodes, 0f);
        float ownedEnd = _hOwnedHead;

        var ordered = data?.unlockedMercIds != null ? SortByRarity(data.unlockedMercIds) : new List<string>();
        if (ordered.Count > 0 && content != null)
            ownedEnd = BuildTemplateCards(content, ordered, true, _hOwnedHead + HeadToCardsGap);

        // 未获得段头跟着已获得段结束位置（卡数变化每刷重摆）
        PlaceCluster(_flowLockedHeadNodes, ownedEnd + GapSection);
        _flowLockedCardsY = ownedEnd + GapSection + _hLockedHead + HeadToCardsGap;
    }

    void RefreshLocked()
    {
        RecycleCards(_lockedCards, _lockedCardPool);
        var data = SaveSystem.Instance?.Data;
        IReadOnlyList<MercRosterDefs.Def> all = MercRosterDefs.All;
        // 【2026-11-03 主人拍板】未获得佣兵按稀有度单开一行：分三组（传奇/稀有/普通）各自独立建卡，
        // 组内照旧 5 列流式（超过 5 个自然折到本组第二行），组间强制另起新行，不再连排混排。
        var byRarity = new List<List<string>>
        {
            new List<string>(),   // 传奇
            new List<string>(),   // 稀有
            new List<string>(),   // 普通
        };
        for (int i = 0; i < all.Count; i++)
        {
            var def = all[i];
            if (string.IsNullOrEmpty(def.HireId)) continue;
            if (data != null && data.unlockedMercIds != null && data.unlockedMercIds.Contains(def.HireId)) continue;
            // 剧情 NPC 不进图鉴视野（与局内池同口径）
            if (GameConfig.GetMercTier(def.AssetId) == MercTier.Npc) continue;
            int group = def.Rarity == MercRosterDefs.MercRarity.Legendary ? 0
                : def.Rarity == MercRosterDefs.MercRarity.Rare ? 1
                : 2;
            byRarity[group].Add(def.HireId);
        }

        var content = _masterContent != null ? _masterContent : _ownedContent;
        float end = _flowLockedCardsY;
        bool hasGroupBefore = false;
        for (int g = 0; g < byRarity.Count; g++)
        {
            var ordered = SortByRarity(new HashSet<string>(byRarity[g]));
            if (ordered.Count == 0) continue;
            // 不同稀有度分组之间强制另起一行并多留一道间隔：end 是上组名字牌底，
            // 下组立绘还会向卡框上方外凸，所以要把这段外凸也补进净空里。
            if (hasGroupBefore) end += _cardTopOverhang + RarityGroupGap;
            end = BuildTemplateCards(content, ordered, false, end);
            hasGroupBefore = true;
        }
        LayoutContent(content, end + ContentBottomPad);
    }

    // ============================================================
    // 交互（全部即时生效：改存档 → Save → 重读 → 刷新）
    // ============================================================
}
