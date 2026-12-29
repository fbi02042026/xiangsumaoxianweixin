using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险页「Newstage」章节选择器（2026-12-02 主人新增 prefab 节点）。
/// <para>节点：RightContent/Newstage/{di (1), kuang, icon(Viewport/Content/1..8), TitleBar/ChapterTitle}。</para>
/// <para>唯一职责：8 个章节条的绑定、解锁灰态、选中高亮、点选落位；
/// 不碰关卡详情、不碰进本流程（进格子地图由 AdventureUI.GridMap.cs 负责）。</para>
/// <para>图片按路径加载：NewStage 目录 8 张图的 .meta 是 56 字符 guid（§2.3 口径：不修 guid，一律路径加载）；
/// 预制体里那 8 条 sprite 引用是空壳，加载失败 LogError 不兜底。</para>
/// </summary>
public partial class AdventureUI
{
    const string NewStageNodeName = "Newstage";
    const string NewStageSpriteDir = "UI/Art/Adventure/NewStage/";
    // 8 条图的中文名与章节号同源；不用表、不猜，缺图即报错。
    static readonly string[] NewStageSpriteNames =
    {
        "1森林", "2墓园", "3雨林", "4草原", "5海岸", "6洞穴", "7熔岩", "8冰川"
    };

    /// <summary>未解锁章节条的压灰系数（对齐活动横条 0.45 口径；聚焦轮播层也按此算未解锁色）。</summary>
    internal const float NewStageLockGray = 0.45f;
    /// <summary>已解锁但未选中：正常白；选中：暖色高亮（代码变色，不加新美术）。</summary>
    static readonly Color NewStageNormalColor = new Color(1f, 1f, 1f, 1f);
    /// <summary>【2026-12-04】改 internal：聚焦轮播层（AdventureUI.NewStageCarousel.cs）每帧按此算选中色。</summary>
    internal static readonly Color NewStageSelectedColor = new Color(1f, 0.92f, 0.62f, 1f);

    readonly Image[] _newStageRows = new Image[8];
    /// <summary>【2026-12-04 四轮】每行章节图（行子节点 Art，preserveAspect）；旧行结构无 Art 时回落行本体。</summary>
    readonly Image[] _newStageRowArts = new Image[8];
    /// <summary>【2026-12-04 四轮】每行左上角章名（行子节点 RowName）。</summary>
    readonly Text[] _newStageRowNames = new Text[8];
    Sprite[] _newStageSprites;
    bool _newStageWired;
    /// <summary>【2026-12-04】解锁态缓存：RefreshNewStage 每刷重算，聚焦轮播层每帧按此算三档色。</summary>
    bool[] _newStageUnlocked;
    /// <summary>【12-05】StartBtn 的预制体基准 y（首次懒记）。无难度显示时上移、恢复时回到此值，幂等不累积。</summary>
    float _startBtnBaseY = float.NaN;
    /// <summary>【12-29】DetailPanel 预制体原始高度（首次懒记）。有难度显示时加高腾推荐战力行空间、主线模式还原，幂等不累积。</summary>
    float _detailPanelBaseH = float.NaN;

    /// <summary>幂等绑定：从 prefab 层级找 8 条；缺节点 LogError 不静默。</summary>
    void BindNewStage()
    {
        if (_newStageWired) return;
        var stage = transform.Find("RightContent/" + NewStageNodeName);
        if (stage == null)
        {
            Debug.LogError("[AdventureUI] RightContent 下找不到 Newstage 节点，章节列表不可用");
            return;
        }
        // 【2026-12-03 主人拍板】prefab 一律以主人摆的为准，代码不许改结构：
        // 有 ScrollRect(icon/Viewport/Content) 就用；没有就直接认 icon 下的 1..8。
        var content = stage.Find("icon/Viewport/Content");
        if (content == null) content = stage.Find("icon");
        if (content == null)
        {
            Debug.LogError("[AdventureUI] Newstage/icon 缺失，章节列表无法绑定");
            return;
        }
        for (int i = 0; i < 8; i++)
        {
            var row = content.Find((i + 1).ToString());
            if (row == null)
            {
                Debug.LogError("[AdventureUI] Newstage 章节条 " + (i + 1) + " 缺失");
                continue;
            }
            var img = row.GetComponent<Image>();
            if (img == null)
            {
                Debug.LogError("[AdventureUI] Newstage 章节条 " + (i + 1) + " 没有 Image");
                continue;
            }
            _newStageRows[i] = img;
            // 【12-04 主人「不要黑色方块遮罩，只是条变暗就行」】行本体底色全透明：
            // 深色方块底（原 0.62→0.35）整块去掉，只靠 Art 章节图上的 col 压暗表示未选中/锁定。
            // 节点与 Button targetGraphic 都保留（透明图仍可点），只是不再画黑块。
            img.color = Color.clear;
            // 【2026-12-04 四轮主人新结构】行 = 底图(行本体 Image，深色) + Art(章节图) + RowName(左上角章名)。
            // 旧结构（行本体就是图）走回落：Art 缺失时图仍画在行本体上，兼容不炸。
            var art = img.transform.Find("Art")?.GetComponent<Image>();
            _newStageRowArts[i] = art != null ? art : img;
            // 【12-05 主人「章节名字在条上的位置应该居中」】RowName 布局与居中对齐已写进 prefab
            //（横 stretch / 垂直居中 / MiddleCenter），代码只取引用，不再覆盖位置。
            _newStageRowNames[i] = img.transform.Find("RowName")?.GetComponent<Text>();
        }
        // 8 条 prefab 没挂 Button：运行时补，改点击不改排版（与活动横条同口径）。
        for (int i = 0; i < 8; i++)
        {
            var img = _newStageRows[i];
            if (img == null) continue;
            var btn = img.GetComponent<Button>();
            if (btn == null) btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            // 【2026-12-03】按钮不改色：灰态由代码按解锁算，若留着默认 ColorTint，
            // interactable=false 时会被 Button 的 disabledColor 覆盖（表现就是「不灰」）。
            btn.transition = Selectable.Transition.None;
            // 【2026-12-03 主人「选中章节给个点击效果」】挂点击弹跳：只动 localScale，不改 color/位置/prefab；
            // 组件内部会抑制同节点的全项目按压反馈（缩小+变暗），避免两个组件抢缩放、压掉选中暖色。
            if (img.GetComponent<NewStageRowPop>() == null)
                img.gameObject.AddComponent<NewStageRowPop>();
            int chapter = i + 1;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnNewStageChapterClicked(chapter));
        }
        _newStageWired = true;
    }

    /// <summary>进页/切模式时刷一次：图片按路径钉死 + 解锁灰态 + 选中高亮。</summary>
    void RefreshNewStage()
    {
        if (!_newStageWired) BindNewStage();
        // 【2026-12-03 框高自适应】顺序敏感：①标题/行按框高自动铺满 → ②整块缩放定位 → ③包滑动视口
        //（视口要把 DetailPanel 盖住的范围裁掉，换算要用最终缩放，所以必须最后建）。
        // 【2026-12-04 聚焦轮播】焦点卡骨架最先建（FitNewStageRowsToFrame 要给它让位）；
        // 吸附代理在包完视口后接上（EnsureNewStageCarousel）。prefab 仍一个字节不改。
        // prefab 一个字节不改：主人只拖 kuang 高度，标题贴框顶、8 条自动铺满、底部靠滑动看。
        EnsureNewStageFocusCard();
        FitNewStageRowsToFrame();
        FitNewStageToContainer();
        EnsureNewStageScroll();
        var stage = transform.Find("RightContent/" + NewStageNodeName);
        if (stage != null)
        {
            // 【2026-12-20 主人拍板「关卡要换成岛屿的」】Newstage 章节横幅退役：主线模式改回旧「关卡」岛屿列
            //（口径A：只还原视觉，进本仍走「开始冒险」按钮）。节点不删，随时可再启用。
            stage.gameObject.SetActive(false);
            // 【2026-12-04 主人「把我做的那个框去掉吧」】只藏 kuang 大框的显示；
            // 节点保留：视口宽 / 整块缩放 / 焦点卡定位都拿它当布局锚点，藏了不影响排版。
            var kuangGo = stage.Find("kuang");
            if (kuangGo != null && kuangGo.gameObject.activeSelf) kuangGo.gameObject.SetActive(false);
            // 【12-04 主人拍板「顶部菱形去掉」】焦点卡已显示「第 N 章 · 地图名」，顶部重复标题只藏显示：
            // 节点保留 —— FitNewStageRowsToFrame / EnsureNewStageScroll 仍拿它的 RectTransform 当布局锚点。
            var titleBar = stage.Find("TitleBar");
            if (titleBar != null && titleBar.gameObject.activeSelf) titleBar.gameObject.SetActive(false);
            // 【2026-12-20 主人拍板「关卡要换成岛屿的」】旧「主线」下三块恢复显示（仅主线模式；
            // 无限/活动副本照旧隐藏）。节点一直都在，只是被 12-13 起藏了。
            // 刷新顺序：RefreshAll → RefreshChapterChrome(RefreshMapLayers 会开旧「主线」) → 本方法，故这里最后落位。
            var oldMain = transform.Find("RightContent/" + MainNodeName);
            if (oldMain != null)
            {
                bool oldMainMode = IsMainMode(_selectedMode);
                var oldStages = oldMain.Find("关卡");
                if (oldStages != null) oldStages.gameObject.SetActive(oldMainMode);
                var oldTitle = oldMain.Find("TitleBar");
                if (oldTitle != null) oldTitle.gameObject.SetActive(oldMainMode);
                var worldMap = oldMain.Find("WorldMapBtn");
                if (worldMap != null) worldMap.gameObject.SetActive(oldMainMode);
            }

            // 【2026-12-03】底部 DetailPanel：zuo=关卡名/掉落、you=体力/剩余次数 —— 主人「为什么都没字了」，
            // 上一版把它们藏了导致整块面板空白，现已恢复常显（字和图都在里面，藏了就没字）。
            // 只藏旧「选小关」的三档难度（普通/困难/噩梦），主线难度走格子地图，不在这块选；
            // StartBtn 原位保留，进图流程不动；切到裂隙/活动模式难度按钮照原样恢复。
            var detail = transform.Find("DetailPanel");
            if (detail != null)
            {
                bool keepLegacy = !IsMainMode(_selectedMode);
                SetDetailChildActive(detail, "Diff_普通", keepLegacy);
                SetDetailChildActive(detail, "Diff_困难", keepLegacy);
                SetDetailChildActive(detail, "Diff_噩梦", keepLegacy);
                // 【12-05 主人「没有难度显示的地方可以把开始冒险按钮往上移」】同一出口：
                // 三档难度藏起时按钮上移占那一行的位置，有难度时回预制体原位。
                SetStartBtnForHiddenDifficulty(detail, !keepLegacy);
                // 【12-29 主人「有难度显示时把窗口拉高，推荐战力字不跟难度按钮重叠」】
                // 有难度显示（活动/裂隙）：推荐战力行落在按钮正上方 18px，正好压到难度按钮行 →
                // DetailPanel 整体加高一行（推荐行高 + 间隙），给推荐行腾位置；主线模式难度已藏，不加高。
                RaiseDetailPanelForRecommendRow(detail, keepLegacy);
            }
        }

        if (_newStageSprites == null)
        {
            _newStageSprites = new Sprite[8];
            for (int i = 0; i < 8; i++)
            {
                var sp = Resources.Load<Sprite>(NewStageSpriteDir + NewStageSpriteNames[i]);
                if (sp == null)
                    Debug.LogError("[AdventureUI] NewStage 图片缺失：" + NewStageSpriteDir + NewStageSpriteNames[i]);
                _newStageSprites[i] = sp;
            }
        }

        var data = SaveSystem.Instance?.Data;
        bool useDiff = IsMainMode(_selectedMode) && _selectedDiff > 0;
        if (_newStageUnlocked == null) _newStageUnlocked = new bool[8];
        for (int i = 0; i < 8; i++)
        {
            var img = _newStageRows[i];
            if (img == null) continue;
            int chapter = i + 1;
            bool unlocked = useDiff
                ? ChapterRouteTable.CanEnterAtDiff(chapter, _selectedDiff, data)
                : ChapterRouteTable.CanEnter(chapter, data);
            _newStageUnlocked[i] = unlocked;

            if (_newStageSprites[i] != null)
            {
                var artTarget = _newStageRowArts[i] != null ? _newStageRowArts[i] : img;
                artTarget.sprite = _newStageSprites[i];
                // 【12-04 主人「不要黑方块遮罩，只把条压暗」】Art 铺满整行（stretch），
                // 不再保比例留边露出深色底；未选中/锁定只靠 col 压暗，不再有黑块。
                artTarget.preserveAspect = false;
            }
            // 左上角章名【12-04 主人「带第几章」】：地图名 → 现成的 GetChapterTitleText（「第一章  暮影森林」）
            if (_newStageRowNames[i] != null)
                _newStageRowNames[i].text = GameConfig.GetChapterTitleText(chapter);
            // 【2026-12-03 主人】未解锁也要能点：锁着时保持可点，点击里给「未开放」提示。
            // 原来 interactable=false 会让 onClick 根本不触发，玩家点下去一点反馈都没有。
            var btn = img.GetComponent<Button>();
            if (btn != null) btn.interactable = true;
            // 锁图标：未解锁才显示，解锁的直接隐藏（节点首建在章节条下，跟着滚动/缩放走）。
            ApplyNewStageLock(img, !unlocked);
        }
        // 【2026-12-04 聚焦轮播】色 / 缩放 / 选中高亮统一由 AdventureUI.NewStageCarousel.cs 的
        // SnapAgent 每帧按「距视口中心距离」计算：选中=暖金+金描边、已解锁未选中=原色（12-05 去白罩）、
        // 未解锁=×0.45 灰（原静态色逻辑移交，勿在此处再设 img.color 与选中色，避免双源打架）。
        // 【12-04 修复「没有变」】接线必须放在解锁态算完之后：首刷时 _newStageUnlocked 才有值，
        // 否则焦点卡状态/三档色全按「未开放」灰。
        EnsureNewStageCarousel();
        // 【2026-12-04 主人拍板】模糊背景：选中章横图铺底层，切章 0.45s 交叉渐变不瞬切。
        // 放在 EnsureNewStageCarousel 之后：_newStageSprites 已加载、选中章已定，喂图才有据。
        EnsureNewStageBackdrop();

        var title = stage != null ? stage.Find("TitleBar/ChapterTitle")?.GetComponent<Text>() : null;
        if (title != null)
            title.text = GameConfig.GetChapterMapName(_selectedChapter);
    }

    /// <summary>只按需切换 DetailPanel 里某个子节点的显隐（已是目标状态就不碰，避免无谓 SetActive 打断动画）。</summary>
    static void SetDetailChildActive(Transform detail, string childName, bool on)
    {
        // 【12-05 主人重构层级】Diff_* 从 DetailPanel 顶层挪进「难度」容器；顶层找不到就往里找，旧 prefab 仍走原路径。
        var n = detail.Find(childName) ?? detail.Find("难度/" + childName);
        if (n != null && n.gameObject.activeSelf != on) n.gameObject.SetActive(on);
    }

    /// <summary>
    /// 【12-05 主人「没有难度显示的地方可以把开始冒险按钮往上移」】主线隐藏三档难度时，
    /// StartBtn 上移到原难度行位置（真源取同容器的 Diff_普通，两者锚点/pivot 一致），
    /// 有难度显示时回到 prefab 基准 y。只写 y，x / 尺寸 / 缩放一概不碰，缺真源就回基准不猜坐标。
    /// </summary>
    void SetStartBtnForHiddenDifficulty(Transform detail, bool difficultyHidden)
    {
        var btnT = detail.Find("难度/StartBtn") ?? detail.Find("StartBtn");
        var btn = btnT as RectTransform;
        if (btn == null) return;
        if (float.IsNaN(_startBtnBaseY)) _startBtnBaseY = btn.anchoredPosition.y;

        float targetY = _startBtnBaseY;
        if (difficultyHidden)
        {
            var diffT = detail.Find("难度/Diff_普通") ?? detail.Find("Diff_普通");
            var diff = diffT as RectTransform;
            // 不同父级 / 锚点 / pivot 就不套用别人的 y，避免旧 prefab 或 Build 自建 UI 错位。
            if (diff != null && diff.parent == btn.parent &&
                diff.anchorMin.y == btn.anchorMin.y && diff.anchorMax.y == btn.anchorMax.y &&
                diff.pivot.y == btn.pivot.y)
                targetY = diff.anchoredPosition.y;
            // 「冒险入口」标签常显且就在难度行左侧，按钮上去不能压住它：顶到标签底边为止。
            var labelT = detail.Find("难度/难度选择") ?? detail.Find("难度选择");
            var label = labelT as RectTransform;
            if (label != null && label.parent == btn.parent)
            {
                float labelBottom = label.anchoredPosition.y - label.rect.height * label.localScale.y * 0.5f;
                // 【12-06 主人反馈「按钮有点偏上」】终点在标签底边基础上再下移 30，
                // 上移量 64.55→34.55，按钮上下留白接近；有难度显示仍回 prefab 基准，不碰 x/尺寸。
                float upperLimit = labelBottom - 30f;
                if (targetY > upperLimit) targetY = upperLimit;
            }
        }
        if (Mathf.Abs(btn.anchoredPosition.y - targetY) < 0.01f) return;
        var pos = btn.anchoredPosition;
        pos.y = targetY;
        btn.anchoredPosition = pos;
    }

    /// <summary>【12-29 主人「有难度显示时把窗口拉高」】有难度显示（活动/裂隙模式）时，
    /// DetailPanel 整体加高一行（推荐行高 RecPowerRowHeight(36) + 按钮间隙 RecPowerBtnGap(18) + 6px 余量 = 60），
    /// 给「推荐战力」行腾出空间，避免文字压到 Diff_普通/困难/噩梦按钮。主线模式难度已藏、不加高。
    /// 幂等：首次懒记预制体原始高度，有难度时加高、切回主线还原，不累积。
    /// 【2026-12-29 修「第一次打开冒险界面下面的面板跑出屏幕外」】
    /// 旧写法直接写 anchoredPosition.y = 预制体基准 -364 + extra × pivot.y，只在预制体几何（锚 0.5 / pivot 0.5）成立；
    /// 瘦屏 FitAdventureDetailPanel 会把面板重锚成贴底 + pivot (0,0)（anchoredPosition.y = 底距），再写 -364
    /// 就把面板底边顶到屏幕下方 364px（ShowPage 后任何一次 RefreshAll 触发：引导/任务 FocusChapter、切模式、切章）。
    /// 改为「底边不动、只改高度」：底边 = anchoredPosition.y − pivot.y × 高，按当前 pivot 反推后重算目标 y，
    /// 预制体几何下与旧式等价（-364 + extra×0.5），Fit 后几何下保持底距不动、只向上长。</summary>
    void RaiseDetailPanelForRecommendRow(Transform detail, bool difficultyShown)
    {
        var rt = detail as RectTransform;
        if (rt == null) return;
        if (float.IsNaN(_detailPanelBaseH)) _detailPanelBaseH = rt.sizeDelta.y;

        float extra = difficultyShown ? (RecPowerRowHeight + RecPowerBtnGap + 6f) : 0f;
        float targetH = _detailPanelBaseH + extra;
        float bottomEdge = rt.anchoredPosition.y - rt.pivot.y * rt.sizeDelta.y;
        float targetY = bottomEdge + rt.pivot.y * targetH;

        if (Mathf.Abs(rt.sizeDelta.y - targetH) >= 0.01f)
        {
            var sd = rt.sizeDelta;
            sd.y = targetH;
            rt.sizeDelta = sd;
        }
        if (Mathf.Abs(rt.anchoredPosition.y - targetY) >= 0.01f)
        {
            var pos = rt.anchoredPosition;
            pos.y = targetY;
            rt.anchoredPosition = pos;
        }
    }

    void OnNewStageChapterClicked(int chapter)
    {
        // 正在拖列表时不切章：否则滑一下松手会顺手进到滑过的那一章（Button 不会自己忽略拖动）。
        if (_newStageDrag != null && _newStageDrag.IsDraggingNow) return;
        var data = SaveSystem.Instance?.Data;
        bool ok = _selectedDiff > 0
            ? ChapterRouteTable.CanEnterAtDiff(chapter, _selectedDiff, data)
            : ChapterRouteTable.CanEnter(chapter, data);
        if (!ok)
        {
            Toast(_selectedDiff > 0 ? ChapterRouteTable.DiffChapterLockHint : "未开放：先通关上一章");
            return;
        }
        if (_selectedChapter == chapter) return;
        _selectedChapter = chapter;
        // 【17:0x 主人口径「最上面那个显示当前选择的」】焦点卡/标题跟选中章走，点选立即刷，
        // 不等滚动（自由滚动不再有「中心行变化」回调，原来焦点卡是跟视口中心的，已改）。
        OnNewStageCenterChanged(chapter);
        RefreshAll();
        // 【2026-12-04 聚焦轮播】点选后把该章平滑滚到视口中心（吸附由代理接管；弹跳仍归 NewStageRowPop）。
        if (_newStageSnap != null) _newStageSnap.ScrollRowToCenter(chapter);
    }
}
