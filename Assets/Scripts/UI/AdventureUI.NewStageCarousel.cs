using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险页 Newstage 章节列表的「聚焦轮播」层（2026-12-04 主人拍板：把网页预览的交互效果接进项目）。
/// <para>【12-05 主人「右侧整体是滑动列表，选中哪个哪个显示焦点那个模式的图，在当前滑动列表的位置」】
/// 焦点卡不再钉在框顶：整块右侧只剩一条列表，选中行在列表原位长高成焦点卡（其余行 90 高原样），
/// 卡片挂进选中行铺满；列表占满框内（视口顶 = 框顶），进页滚到当前选中章。</para>
/// <para>【12-04 口径保留】① 选中行缩放 1.0、未选中 0.95；② 透明度按「距视口中心」算，
/// 选中行保底 0.85；③ 已解锁未选中 = 原色不罩（12-05 主人去掉白×0.78 染色）；未解锁 = 轻微压暗 + 锁（LockVeil 灰罩 12-05 已删）；
/// ④ 点击定位（"哒哒"音）+ 自由滚动（拖到哪停哪，不吸附）；章名居中黑描边。</para>
/// <para>不碰：顶部资源条 / 左侧模式 Tab / 底部 DetailPanel / prefab 已下发节点（FocusCard/SelectHint 只绑定不改结构）。</para>
/// <para>回退：删掉本文件并还原 NewStage.cs / NewStageScroll.cs 的小改即回 12-03 静态滚动列表。</para>
/// </summary>
public partial class AdventureUI
{
    const string NewStageFocusNodeName = "FocusCard";
    /// <summary>列表上方「选择章节」提示文字节点（2026-12-04 已落进 prefab，只加这一个节点）。</summary>
    const string NewStageSelectHintNodeName = "SelectHint";
    /// <summary>缩放分母：scale = 1 - (格数/14)，即每往外一格约缩 7%（主人「每格缩5%-10%」落在区间内）。</summary>
    internal const float NewStageZoomDenominator = 14f;
    /// <summary>缩放下钳（预览 0.60 口径）。</summary>
    internal const float NewStageZoomMin = 0.6f;
    /// <summary>透明度每格衰减量（预览 1-d/620 ≈ 每格 -11%）。</summary>
    internal const float NewStageAlphaPerPitch = 0.11f;
    /// <summary>透明度下钳（预览 0.62 口径）。</summary>
    internal const float NewStageAlphaMin = 0.62f;
    /// <summary>【12-05 主人「去掉白色遮罩」】已解锁未选中行的白×0.78 染色已去掉（保持原色），
    /// 此常量暂无引用，留档不清理。</summary>
    internal const float NewStageDimNoSel = 0.78f;
    /// <summary>
    /// 【12-05 主人「未解锁的不能变灰吗」→ 同日主人「把LockVeil这个删掉」】未解锁行亮度：
    /// 灰罩 LockVeil 已整条删除（主人拍板），锁定态只剩这一档轻微压暗 0.85。
    /// </summary>
    internal const float NewStageLockBrightness = 0.85f;
    /// <summary>吸附"哒哒"音量（复用 ui_click 素材，比全局点击音 0.7 轻）。</summary>
    const float NewStageTickVolume = 0.4f;
    /// <summary>滚动速度低于该值（content 像素/秒）视为惯性结束，开始吸附。</summary>
    internal const float NewStageSnapVelocity = 40f;
    /// <summary>【12-05 主人「右侧整体是滑动列表」】列表行间距（像素，Content 局部坐标）。</summary>
    const float NewStageListRowGap = 6f;

    RectTransform _newStageFocus;
    Image _newStageFocusArt;
    Text _newStageFocusLabel;
    Text _newStageFocusState;
    /// <summary>焦点卡底条：章节进度（X/Y 动态）与「点击探索 ▸ / 先通关上一章」提示。</summary>
    Text _newStageFocusProgress;
    Text _newStageFocusGoHint;
    /// <summary>列表上方「选择章节」提示文字（prefab 节点，运行时只定位）。</summary>
    Text _newStageSelectHint;
    /// <summary>焦点卡的细金边框（预览同款，运行时补，常显）。</summary>
    RectTransform _newStageFocusBorder;
    /// <summary>【12-05 主人拍板】探索度 100% 时焦点卡上的宝箱图标（运行时创建，可点领取钻石）。</summary>
    Image _newStageFocusChest;
    Button _newStageFocusChestBtn;
    /// <summary>焦点卡当前显示的章号（宝箱点击时按它找存档条目）。</summary>
    int _newStageFocusChapter;
    NewStageSnapAgent _newStageSnap;
    AudioClip _newStageTickClip;
    bool _newStageCarouselWired;
    /// <summary>【12-05】每行原始高度（prefab 90）：选中行放大成焦点卡，其余行还原这个高。</summary>
    float[] _rowBaseHeights;
    /// <summary>【12-05】每行章节名（选中行隐藏，名字由焦点卡 TopBar 显示）。</summary>
    Text[] _rowNames;
    /// <summary>【12-05】焦点卡高度（选中行高度同值），进页时按视口高算一次。</summary>
    float _newStageFocusCardH = 150f;

    /// <summary>
    /// 焦点卡骨架（幂等）。【2026-12-04 主人授权改 prefab】骨架（FocusCard + SelectHint）已直接落进
    /// 预制体（只加这两个节点，Newstage 其余节点一个没动）——优先绑定预制节点；
    /// 整卡缺失（旧 prefab）才走运行时创建兜底；绑到了但缺部件只 LogError 不静默。
    /// </summary>
    void EnsureNewStageFocusCard()
    {
        if (_newStageFocus != null) return;
        var stage = transform.Find("RightContent/" + NewStageNodeName) as RectTransform;
        if (stage == null) return;

        var bound = stage.Find(NewStageFocusNodeName) as RectTransform;
        if (bound != null)
        {
            _newStageFocus = bound;
            // 【12-04 主人拍板「图放大不要看到原来的框」】章节图盖满焦点卡、cover 放大 1.12 倍，
            // 原图自带金框整圈出界被裁掉：Art 排到 TopBar/BottomBar 之下（文字仍可见），
            // FocusCard 运行时挂 RectMask2D 裁掉放大后出界的边。旧结构无 Art 回落卡本体。
            var artNode = bound.Find("Art") as RectTransform;
            if (artNode != null)
            {
                artNode.SetAsFirstSibling();
                if (bound.GetComponent<RectMask2D>() == null) bound.gameObject.AddComponent<RectMask2D>();
                var boundArtImg = artNode.GetComponent<Image>();
                if (boundArtImg != null) boundArtImg.raycastTarget = false;
                _newStageFocusArt = boundArtImg;
            }
            else
                _newStageFocusArt = bound.GetComponent<Image>();
            // 【12-05 主人「红线里那个框露出来」】边框排到最后（最上层渲染），加粗 3→5px，
            // 确保 cover 放大后的图边缘不会吃掉细边框线。
            var borderNode = bound.Find("Border") as RectTransform;
            if (borderNode != null)
            {
                borderNode.SetAsLastSibling();
                // prefab 的 Border 节点可能没有子节点（空壳）→ 补 4 条边
                if (borderNode.childCount == 0) BuildNewStageGoldBorder(borderNode, 5f);
            }
            _newStageFocusBorder = borderNode != null ? borderNode : BuildNewStageGoldBorder(bound, 5f);
            if (_newStageFocusBorder != null) _newStageFocusBorder.SetAsLastSibling();
            var bar = bound.Find("TopBar");
            _newStageFocusLabel = bar != null ? bar.Find("NameText")?.GetComponent<Text>() : null;
            _newStageFocusState = bar != null ? bar.Find("StateText")?.GetComponent<Text>() : null;
            var bottomBar = bound.Find("BottomBar");
            _newStageFocusProgress = bottomBar != null ? bottomBar.Find("ProgressText")?.GetComponent<Text>() : null;
            _newStageFocusGoHint = bottomBar != null ? bottomBar.Find("GoHintText")?.GetComponent<Text>() : null;
            if (_newStageFocusArt == null || _newStageFocusLabel == null || _newStageFocusState == null
                || _newStageFocusProgress == null || _newStageFocusGoHint == null)
                Debug.LogError("[AdventureUI] Newstage/FocusCard 预制节点缺部件：需要 Image + TopBar(NameText/StateText) + BottomBar(ProgressText/GoHintText)");
            EnsureNewStageChest(bound);
            var hint = stage.Find(NewStageSelectHintNodeName);
            _newStageSelectHint = hint != null ? hint.GetComponent<Text>() : null;
            if (_newStageSelectHint == null)
                Debug.LogError("[AdventureUI] Newstage 缺 SelectHint 提示文字节点（prefab 已下发，别删）");
            // 【12-05 主人「右侧整体是滑动列表」】列表占满整块右侧，旧「选择章节」提示没有位置：只藏不删。
            else _newStageSelectHint.gameObject.SetActive(false);
            return;
        }

        var baseText = stage.GetComponentInChildren<Text>(true);
        if (baseText == null || baseText.font == null)
        {
            Debug.LogError("[AdventureUI] Newstage 找不到可复用字体的 Text（ChapterTitle 缺失？），焦点卡无法建立");
            return;
        }

        var go = new GameObject(NewStageFocusNodeName, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(stage, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        var icon = stage.Find("icon");
        rt.SetSiblingIndex(icon != null ? icon.GetSiblingIndex() : stage.childCount - 1);

        var art = go.GetComponent<Image>();
        art.raycastTarget = false;
        // 【17:0x 与 prefab 版同口径】底图半透（上下黑条不再死黑）；Art 区上下对称 30.5，
        // 图 354x89 正好铺满 Art 区，自带金框线贴边完整可见（prefab 版焦点卡正常时走不到这）。
        art.color = new Color(0.04f, 0.07f, 0.06f, 0.55f);
        // Art 子节点：图限制在上下黑条之间、保比例，图自带的金色边框完整可见。
        var artGo = new GameObject("Art", typeof(RectTransform), typeof(Image));
        var artRt = (RectTransform)artGo.transform;
        artRt.SetParent(rt, false);
        artRt.anchorMin = Vector2.zero;
        artRt.anchorMax = Vector2.one;
        artRt.offsetMin = new Vector2(0f, 30.5f);
        artRt.offsetMax = new Vector2(0f, -30.5f);
        var artImg = artGo.GetComponent<Image>();
        artImg.raycastTarget = false;
        artImg.preserveAspect = true;
        BuildNewStageGoldBorder(rt, 5f);   // 【12-05】与 prefab 路径同口径：5px 加粗

        // 【12-05 主人「选中的不用再显示章节和地点名字」】TopBar 不创建，标签置空。
        _newStageFocusLabel = null;
        _newStageFocusState = null;

        // 底条：章节进度 + 进入提示（与 prefab 版同构）。
        var bottomGo = new GameObject("BottomBar", typeof(RectTransform), typeof(Image));
        var bottom = (RectTransform)bottomGo.transform;
        bottom.SetParent(rt, false);
        bottom.anchorMin = new Vector2(0f, 0f);
        bottom.anchorMax = new Vector2(1f, 0f);
        bottom.pivot = new Vector2(0.5f, 0f);
        bottom.sizeDelta = new Vector2(0f, 26f);
        bottom.anchoredPosition = new Vector2(0f, 6.1f);   // 【12-05】与 prefab 同口径：离底边 6.1，和顶栏对称
        var bottomImg = bottomGo.GetComponent<Image>();
        bottomImg.color = new Color(0.02f, 0.055f, 0.047f, 0.68f);
        bottomImg.raycastTarget = false;
        _newStageFocusProgress = CreateNewStageOverlayText(bottom, baseText.font, 18f,
            new Color(0.84f, 0.89f, 0.80f, 1f), TextAnchor.MiddleLeft,
            new Vector2(10f, 0f), new Vector2(-140f, 0f));
        _newStageFocusGoHint = CreateNewStageRightText(bottom, baseText.font, 18f,
            new Color(0.94f, 0.81f, 0.48f, 1f), TextAnchor.MiddleRight);

        // 「选择章节」提示（旧 prefab 兜底路径也建，名字与 prefab 版一致）。
        var hintGo = new GameObject(NewStageSelectHintNodeName, typeof(RectTransform), typeof(Text));
        var hintRt = (RectTransform)hintGo.transform;
        hintRt.SetParent(stage, false);
        hintRt.anchorMin = hintRt.anchorMax = new Vector2(0.5f, 0.5f);
        hintRt.pivot = new Vector2(0.5f, 0.5f);
        hintRt.sizeDelta = new Vector2(354f, 24f);
        var hintText = hintGo.GetComponent<Text>();
        hintText.font = baseText.font;
        hintText.fontSize = 18;
        hintText.color = new Color(0.91f, 0.86f, 0.72f, 1f);
        hintText.alignment = TextAnchor.MiddleCenter;
        hintText.raycastTarget = false;
        _newStageSelectHint = hintText;
        hintGo.SetActive(false);   // 【12-05】列表占满右侧，提示无位置：只藏不删

        _newStageFocus = rt;
        _newStageFocusArt = artImg;
        EnsureNewStageChest(rt);
    }

    /// <summary>
    /// 【12-05 主人拍板】焦点卡宝箱图标：探索度 100% 且未领取时显示金箱（可点领取钻石），
    /// 领取后显示空箱。prefab 里有 Chest 节点就绑，没有就运行时建。
    /// </summary>
    void EnsureNewStageChest(RectTransform focusCard)
    {
        if (_newStageFocusChest != null || focusCard == null) return;
        var chestNode = focusCard.Find("Chest") as RectTransform;
        if (chestNode != null)
        {
            _newStageFocusChest = chestNode.GetComponent<Image>();
            if (_newStageFocusChest == null) _newStageFocusChest = chestNode.gameObject.AddComponent<Image>();
            _newStageFocusChest.color = Color.white;
            _newStageFocusChest.raycastTarget = false;
            _newStageFocusChest.preserveAspect = true;
            _newStageFocusChestBtn = chestNode.GetComponent<Button>();
            if (_newStageFocusChestBtn == null) _newStageFocusChestBtn = chestNode.gameObject.AddComponent<Button>();
            _newStageFocusChestBtn.transition = Selectable.Transition.None;
            _newStageFocusChestBtn.onClick.AddListener(OnNewStageChestClicked);
            return;
        }
        // 运行时创建：宝箱图标放在底条右侧、GoHint 左边。
        var go = new GameObject("Chest", typeof(RectTransform), typeof(Image), typeof(Button));
        var rt = (RectTransform)go.transform;
        rt.SetParent(focusCard, false);
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(36f, 36f);
        rt.anchoredPosition = new Vector2(-80f, 13f);
        var img = go.GetComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = false;
        img.preserveAspect = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(OnNewStageChestClicked);
        _newStageFocusChest = img;
        _newStageFocusChestBtn = btn;
        go.SetActive(false);   // 初始隐藏，OnNewStageCenterChanged 按探索度显隐
    }

    /// <summary>【12-05】宝箱点击：发钻石 + 标记已领取 + 刷新焦点卡 + 自动跳到下一章。</summary>
    void OnNewStageChestClicked()
    {
        if (_newStageFocusChest == null) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        var entry = data.GetGridExploreEntry(_newStageFocusChapter);
        if (entry == null || entry.chestClaimed) return;
        if (entry.visitedCount < entry.totalWalkable || entry.totalWalkable <= 0)
        {
            Debug.LogError("[AdventureUI] 宝箱点击但探索度未满，拒绝发放");
            return;
        }
        entry.chestClaimed = true;
        ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, 3, save: true, notify: true);
        SaveSystem.Instance?.Save();
        Debug.Log($"[AdventureUI] 第 {_newStageFocusChapter} 章探索宝箱领取：钻石 +3");
        // 【12-05 主人「宝箱出现后自动跳到下一个章节」】领完自动切到下一章（选中行本身就是焦点卡，标题在卡内 TopBar）
        int next = _newStageFocusChapter + 1;
        if (next <= 8 && NewStageRowUnlocked(next - 1))
        {
            _selectedChapter = next;
            OnNewStageCenterChanged(next);
            if (_newStageSnap != null) _newStageSnap.ScrollRowToCenter(next);
        }
        else
        {
            OnNewStageCenterChanged(_newStageFocusChapter);   // 没有下一章，刷新为空箱
        }
    }

    /// <summary>
    /// 【12-05 主人「右侧整体是滑动列表，选中哪个哪个显示焦点那个模式的图，在当前滑动列表的位置」】
    /// 焦点卡不再钉在框顶：整块右侧只剩一条列表，选中行在列表原位长高成焦点卡（其余行 90 高原样），
    /// 卡片直接挂进选中行铺满 —— 滚到哪跟到哪，不再有「顶上一张卡、下面又是同一章」的重复感。
    /// 调用时机：包完视口后首排一次 + 每次切换选中章（OnNewStageCenterChanged 尾部）。
    /// </summary>
    void ApplyNewStageListFocus()
    {
        if (_newStageScroll == null || _newStageFocus == null) return;
        var content = _newStageScroll.content;
        if (content == null || _newStageRows[0] == null) return;
        int n = _newStageRows.Length;
        int sel = Mathf.Clamp(_selectedChapter - 1, 0, n - 1);

        // 行高：选中行 = 焦点卡高，其余 = 原始高；宽度沿用行自身宽（prefab 350）。
        float w = ((RectTransform)_newStageRows[0].transform).rect.width;
        if (w <= 1f) w = 350f;
        float total = 0f;
        for (int i = 0; i < n; i++)
        {
            if (_newStageRows[i] == null) continue;
            total += RowHeightFor(i, sel);
            if (i > 0) total += NewStageListRowGap;
        }
        // 顶对齐堆叠（Content 点锚、中心枢轴：顶行顶边 = +total/2）。
        float cursor = total * 0.5f;
        for (int i = 0; i < n; i++)
        {
            var row = _newStageRows[i] != null ? (RectTransform)_newStageRows[i].transform : null;
            if (row == null) continue;
            float h = RowHeightFor(i, sel);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.sizeDelta = new Vector2(w, h);
            row.anchoredPosition = new Vector2(0f, cursor - h * 0.5f);
            cursor -= h + NewStageListRowGap;
            // 选中行内容由焦点卡代劳：行自己的章节图 / 章名 / 锁都藏，切走后还原。
            // （旧 prefab 回落结构里 arts[i] 就是行本体，藏它会连卡片一起藏 → 只处理独立 Art 子节点）
            var artGo = _newStageRowArts[i] != null ? _newStageRowArts[i].gameObject : null;
            if (artGo != null && artGo != row.gameObject)
            {
                bool wantArt = i != sel;
                if (artGo.activeSelf != wantArt) artGo.SetActive(wantArt);
            }
            if (_rowNames != null && _rowNames[i] != null)
            {
                bool wantName = i != sel;
                if (_rowNames[i].gameObject.activeSelf != wantName) _rowNames[i].gameObject.SetActive(wantName);
            }
            var lockNode = row.Find(NewStageLockNodeName);
            if (lockNode != null)
            {
                bool want = i != sel && !NewStageRowUnlocked(i);
                if (lockNode.gameObject.activeSelf != want) lockNode.gameObject.SetActive(want);
            }
        }
        // 【12-05 主人「第八章被挡住」】content 高度变了要同步位置：选中行长高后 total 增大，
        // 不调 anchoredPosition 会让内容底部沉到视口下沿之外，第八章被 RectMask2D 裁掉。
        // 口径：保持从顶部对齐位置的滚动偏移不变（total 增大 → 中心下移 (total-oldH)/2）。
        float oldContentH = content.rect.height;
        content.sizeDelta = new Vector2(w, total);
        content.anchoredPosition = new Vector2(content.anchoredPosition.x,
            content.anchoredPosition.y - (total - oldContentH) * 0.5f);

        // 焦点卡挂进选中行、铺满（选中行缩放恒 1.0：卡片跟着列表滚、跟着视口裁）。
        var selRow = (RectTransform)_newStageRows[sel].transform;
        if (_newStageFocus.parent != selRow) _newStageFocus.SetParent(selRow, false);
        _newStageFocus.anchorMin = Vector2.zero;
        _newStageFocus.anchorMax = Vector2.one;
        _newStageFocus.pivot = new Vector2(0.5f, 0.5f);
        _newStageFocus.offsetMin = Vector2.zero;
        _newStageFocus.offsetMax = Vector2.zero;
        _newStageFocus.SetAsLastSibling();
        // 父级尺寸变了：cover 放大按新父矩形重算（否则沿用旧父级尺寸算出的 sizeDelta）。
        if (_newStageFocusArt != null && _newStageSprites != null)
            ApplyNewStageFocusCover(_newStageFocusArt.rectTransform, _newStageSprites[sel]);
    }

    /// <summary>列表里第 i 行的目标高度（选中 = 焦点卡高，其余 = 原始高）。</summary>
    float RowHeightFor(int i, int sel)
    {
        if (i == sel) return _newStageFocusCardH;
        if (_rowBaseHeights != null && i < _rowBaseHeights.Length && _rowBaseHeights[i] > 1f)
            return _rowBaseHeights[i];
        return 90f;
    }

    /// <summary>【12-05 主人「加个描边」】章名黑描边：居中压在章节图上也能看清（已挂就不重复加）。</summary>
    static void EnsureNewStageTextOutline(Text t)
    {
        if (t == null || t.GetComponent<Outline>() != null) return;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(1.2f, -1.2f);
        o.useGraphicAlpha = true;
    }

    /// <summary>
    /// 【12-04 主人拍板「图放大不要看到原来的框」】焦点卡图 cover 放大：
    /// 按 FocusCard 矩形把图等比 cover 铺满，再乘放大系数让原图自带的金框整圈出界，
    /// 超出的边由 FocusCard 上的 RectMask2D 裁掉（不拉伸变形、不显示边框）。
    /// </summary>
    const float NewStageFocusArtZoom = 1.3f;   // 【12-05 主人「不要露出原来那个金框」】1.12→1.3：原图自带金框整圈裁出，只露程序生成边框
    static void ApplyNewStageFocusCover(RectTransform artRt, Sprite sp)
    {
        if (artRt == null || sp == null) return;
        var parent = artRt.parent as RectTransform;
        if (parent == null) return;
        float pw = parent.rect.width, ph = parent.rect.height;
        float sw = sp.rect.width, sh = sp.rect.height;
        if (pw <= 1f || ph <= 1f || sw <= 1f || sh <= 1f) return;
        float s = Mathf.Max(pw / sw, ph / sh) * NewStageFocusArtZoom;
        artRt.anchorMin = artRt.anchorMax = new Vector2(0.5f, 0.5f);
        artRt.pivot = new Vector2(0.5f, 0.5f);
        artRt.sizeDelta = new Vector2(sw * s, sh * s);
        artRt.anchoredPosition = Vector2.zero;
    }

    /// <summary>横向拉伸文字（左对齐信息条）。</summary>
    static Text CreateNewStageOverlayText(RectTransform parent, Font font, float size, Color color,
        TextAnchor align, Vector2 offMin, Vector2 offMax)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = Mathf.RoundToInt(size);
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>右锚固定宽文字（状态角标）。</summary>
    static Text CreateNewStageRightText(RectTransform parent, Font font, float size, Color color, TextAnchor align)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(130f, 0f);   // 【12-04】110→130：「已解锁 · 进入」7 字不裁
        rt.anchoredPosition = new Vector2(-10f, 0f);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = Mathf.RoundToInt(size);
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>
    /// 聚焦轮播层（幂等）：给 8 条补 CanvasGroup / 细金边框，并在视口上挂吸附代理。
    /// 首次接线时把 _selectedChapter 无动画对中。
    /// </summary>
    void EnsureNewStageCarousel()
    {
        if (_newStageScroll == null) return;
        var vp = _newStageScroll.viewport;
        if (vp == null) return;

        if (_newStageSnap == null)
        {
            int n = _newStageRows.Length;
            var rows = new RectTransform[n];
            var groups = new CanvasGroup[n];
            var imgs = new Image[n];
            var arts = new Image[n];
            _rowBaseHeights = new float[n];
            _rowNames = new Text[n];
            for (int i = 0; i < n; i++)
            {
                var img = _newStageRows[i];
                if (img == null) continue;
                var rt = (RectTransform)img.transform;
                rows[i] = rt;
                imgs[i] = img;
                _rowBaseHeights[i] = rt.rect.height > 1f ? rt.rect.height : 90f;
                groups[i] = img.GetComponent<CanvasGroup>();
                if (groups[i] == null) groups[i] = img.gameObject.AddComponent<CanvasGroup>();
                // 【12-04 四轮】行 = 底图(行本体) + Art(章节图)：状态色（暖金/压暗/锁灰）画在 Art 上，
                // 底图保持 prefab 深色不变；旧结构（无 Art）回落到行本体。
                arts[i] = img.transform.Find("Art")?.GetComponent<Image>();
                if (arts[i] == null) arts[i] = img;
                // 【12-05 主人「已选中间那个字也看不清 能不能加个描边」】章名黑描边。
                _rowNames[i] = img.transform.Find("RowName")?.GetComponent<Text>();
                EnsureNewStageTextOutline(_rowNames[i]);
            }
            _newStageSnap = vp.gameObject.AddComponent<NewStageSnapAgent>();
            _newStageSnap.Setup(this, _newStageScroll, rows, groups, imgs, arts);
            // 【12-05】焦点卡高度按视口高算（沿用旧口径 26%，钳 90~150）：选中行长高成卡片就用它。
            _newStageFocusCardH = Mathf.Clamp(vp.rect.height * 0.26f, 90f, 150f);
        }

        if (!_newStageCarouselWired)
        {
            _newStageCarouselWired = true;
            if (_newStageTickClip == null)
            {
                _newStageTickClip = Resources.Load<AudioClip>("Audio/SFX/ui_click");
                if (_newStageTickClip == null)
                    Debug.LogError("[AdventureUI] 缺少吸附音效素材：Resources/Audio/SFX/ui_click（不兜底不静默）");
            }
            // 【12-04 修复「没有变」】首刷时布局可能还没落定（Layout 组件本帧末才重排），
            // 立即 SnapNow 会拿垃圾几何把对中丢掉 → 列表停在顶部、看不到金色聚焦画面。
            // 改为延迟 3 帧再对中；延迟期内代理不做吸附/变色（避免拿无效几何乱摆）。
            // 【12-05 主人「选中哪个哪个显示焦点图，在当前滑动列表的位置」】首刷滚到当前选中章：
            // 选中行本身就是焦点卡，必须一进来就在视口里（第 1 章时由 Clamp 自然钳在列表顶部）。
            _newStageSnap.RequestDeferredSnap(_selectedChapter, 3);
            OnNewStageCenterChanged(_selectedChapter);   // 焦点卡首刷（不播声）
            Debug.Log("[AdventureUI] 聚焦轮播已接管 Newstage 章节列表（当前章 " + _selectedChapter + "）");
        }
        // 【12-05】每次刷新都同步一次：其它入口改了 _selectedChapter 后，卡片跟着换行、行高跟着重排。
        ApplyNewStageListFocus();
    }

    /// <summary>拖拽中标记（代理需要：拖动期间不吸附、不改焦点）。</summary>
    internal bool NewStageDragNow
    {
        get { return _newStageDrag != null && _newStageDrag.IsDraggingNow; }
    }

    /// <summary>章节 i（0 基）当前解锁态（RefreshNewStage 每刷重算，代理每帧读）。</summary>
    internal bool NewStageRowUnlocked(int index)
    {
        return _newStageUnlocked != null && index >= 0 && index < _newStageUnlocked.Length && _newStageUnlocked[index];
    }

    /// <summary>
    /// 当前选中章（0 基）。【12-04 主人口径「选中的是最大的，依次往上下缩小」】
    /// 聚焦缩放以此行为锚：选中行恒为 1.0，按列表位置向上下每格缩 1/14 —— 不再按视口中心算
    /// （第一章选中时它贴视口顶也能保持最大，从第二章才开始缩）。
    /// </summary>
    internal int NewStageSelectedIndex0 => _selectedChapter - 1;

    /// <summary>
    /// 预览同款细金边框（主人 12-04）：4 条 Image 细条拼成 Top/Bottom/Left/Right，
    /// 不新增美术、不用 Outline（描边在大图上几乎看不见）。返回边框根节点（铺满父级）。
    /// </summary>
    static RectTransform BuildNewStageGoldBorder(RectTransform parent, float thickness)
    {
        var root = new GameObject("Border", typeof(RectTransform));
        var rt = (RectTransform)root.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        BuildBorderStrip(rt, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, thickness));
        BuildBorderStrip(rt, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, thickness));
        BuildBorderStrip(rt, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            new Vector2(thickness, 0f));
        BuildBorderStrip(rt, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
            new Vector2(thickness, 0f));
        return rt;
    }

    /// <summary>边框单条：Image 细条，不收射线。</summary>
    static void BuildBorderStrip(RectTransform root, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pivot, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(root, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.sizeDelta = sizeDelta;
        rt.anchoredPosition = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.color = new Color(1f, 0.78f, 0.4f, 1f);
        img.raycastTarget = false;
    }

    /// <summary>吸附"哒哒"：复用 ui_click 素材，小音量；缺素材已建层时报过错，这里静默跳过不炸。</summary>
    internal void NewStageTick()
    {
        if (_newStageTickClip == null) return;
        GameAudio.PlaySfx(_newStageTickClip, NewStageTickVolume);
    }

    /// <summary>居中章节变化（滚动中实时）：焦点卡与章节标题跟随，不整页刷新。</summary>
    internal void OnNewStageCenterChanged(int chapter)
    {
        if (chapter < 1 || chapter > 8) return;
        _newStageFocusChapter = chapter;
        if (_newStageFocusArt != null && _newStageSprites != null)
        {
            var sp = _newStageSprites[chapter - 1];
            _newStageFocusArt.sprite = sp;
            _newStageFocusArt.color = Color.white;   // Art 子节点独立于底图，白色着色不被染暗
            _newStageFocusArt.preserveAspect = false; // 【12-04 主人拍板】改 cover 放大裁掉自带金框
            ApplyNewStageFocusCover(_newStageFocusArt.rectTransform, sp);
        }
        string mapName = GameConfig.GetChapterMapName(chapter);
        if (_newStageFocusLabel != null) _newStageFocusLabel.text = "第 " + chapter + " 章 · " + mapName;
        bool unlocked = NewStageRowUnlocked(chapter - 1);
        // 【12-05 主人「右上角的已解锁还要」】StateText = 已解锁（不含「· 进入」）；未解锁留空。
        if (_newStageFocusState != null) _newStageFocusState.text = unlocked ? "已解锁" : "";
        // 【12-05 主人拍板】两个指标并存：章节进度 = 任务完成；探索度 = 格子地图走访率。
        int questDone = 0, questTotal = 0;
        MainQuestSystem.ChapterMainQuestProgress(chapter, out questDone, out questTotal);
        int visited = 0, total = 0;
        bool chestClaimed = false;
        var data = SaveSystem.Instance?.Data;
        if (data != null)
        {
            var entry = data.GetGridExploreEntry(chapter);
            if (entry != null)
            {
                visited = entry.visitedCount;
                total = entry.totalWalkable;
                chestClaimed = entry.chestClaimed;
            }
        }
        if (_newStageFocusProgress != null)
        {
            _newStageFocusProgress.text = "章节进度 " + questDone + "/" + questTotal;
        }
        if (_newStageFocusGoHint != null)
        {
            int pct = total > 0 ? Mathf.RoundToInt(visited * 100f / total) : 0;
            _newStageFocusGoHint.text = unlocked ? "探索度 " + pct + "%" : "先通关上一章";
        }
        // 【12-05 主人拍板】宝箱显隐：探索度 100% 且未领取 → 显示金箱可点；已领取 → 空箱。
        UpdateNewStageChest(chapter, visited, total, chestClaimed);
        var stage = transform.Find("RightContent/" + NewStageNodeName);
        var title = stage != null ? stage.Find("TitleBar/ChapterTitle") : null;
        var titleText = title != null ? title.GetComponent<Text>() : null;
        if (titleText != null) titleText.text = mapName;
        // 【12-05 主人「右侧整体是滑动列表」】选中章变了：列表行高重排 + 焦点卡挂到新选中行。
        ApplyNewStageListFocus();
    }

    /// <summary>【12-05】焦点卡宝箱图标显隐 + 换图（100% 未领取=金箱可点，已领取=空箱，其余隐藏）。</summary>
    void UpdateNewStageChest(int chapter, int visited, int total, bool claimed)
    {
        if (_newStageFocusChest == null) return;
        bool full = total > 0 && visited >= total;
        if (!full)
        {
            _newStageFocusChest.gameObject.SetActive(false);
            return;
        }
        _newStageFocusChest.gameObject.SetActive(true);
        var sp = Resources.Load<Sprite>(claimed
            ? "UI/Art/Adventure/宝箱/金箱领取后"
            : "UI/Art/Adventure/宝箱/金箱开启");
        if (sp != null) _newStageFocusChest.sprite = sp;
        // 未领取时可点领取，已领取后不可再点
        if (_newStageFocusChestBtn != null)
            _newStageFocusChestBtn.interactable = !claimed;
    }
}

/// <summary>
/// 章节列表聚焦轮播代理：挂在 Newstage 滚动视口上（运行时组件，不写回 prefab）。
/// <para>【12-05 主人口径】① 选中行恒 1.0、未选中 0.95（选中行就是焦点卡本体）；
/// ② 透明度按「距视口中心」算，选中行保底 0.85 不被淡没；</para>
/// <para>③ 三档色：选中 = 暖金；已解锁未选中 = 原色（12-05 主人去掉白×0.78 白罩）；未解锁 = 轻微压暗 0.85（LockVeil 灰罩 12-05 已删）；</para>
/// <para>④ 自由滚动（拖到哪停哪）+ 点击定位（"哒哒"音）。NewStageRowPop 弹跳期间让出 localScale。</para>
/// </summary>
public class NewStageSnapAgent : MonoBehaviour
{
    ScrollRect _scroll;
    RectTransform _content;
    RectTransform _vp;
    RectTransform[] _rows;
    CanvasGroup[] _groups;
    Image[] _imgs;      // 行本体（底图，prefab 深色，不再参与状态变色）
    Image[] _arts;      // 章节图（状态色画在这里：暖金 / 压暗 / 锁灰）
    NewStageRowPop[] _pops;
    AdventureUI _owner;

    readonly Vector3[] _corners = new Vector3[4];
    float[] _dy;
    float[] _sortBuf;
    int _clickTarget = -1;
    int _pendingSnap = -1;       // 【12-04 修复】延迟对中：等布局落定（倒数帧数）再 SnapNow
    int _pendingSnapFrames = -1;

    public void Setup(AdventureUI owner, ScrollRect scroll, RectTransform[] rows,
        CanvasGroup[] groups, Image[] imgs, Image[] arts)
    {
        _owner = owner;
        _scroll = scroll;
        _vp = scroll.viewport;
        _content = scroll.content;
        _rows = rows;
        _groups = groups;
        _imgs = imgs;
        _arts = arts;
        int n = rows.Length;
        _dy = new float[n];
        _sortBuf = new float[n];
        _pops = new NewStageRowPop[n];
        for (int i = 0; i < n; i++)
            _pops[i] = rows[i] != null ? rows[i].GetComponent<NewStageRowPop>() : null;
    }

    /// <summary>点击某条：平滑滚到中心（点击已有全局点击音，这里只负责位移）。</summary>
    public void ScrollRowToCenter(int chapter)
    {
        _clickTarget = chapter - 1;
        if (_scroll != null) _scroll.StopMovement();
    }

    /// <summary>无动画直接把某章对中（进页首刷用，不播声不回调）。</summary>
    public void SnapNow(int chapter)
    {
        int i = chapter - 1;
        if (_content == null || _rows == null || i < 0 || i >= _rows.Length || _rows[i] == null) return;
        float dy = RowCenterY(_rows[i]);
        var p = _content.anchoredPosition;
        _content.anchoredPosition = new Vector2(p.x, ClampContentY(p.y - dy));
        _clickTarget = -1;
    }

    /// <summary>【12-04 修复】延迟 frames 帧后再 SnapNow（等 Layout 落定，几何才有效）。</summary>
    public void RequestDeferredSnap(int chapter, int frames)
    {
        _pendingSnap = chapter - 1;
        _pendingSnapFrames = Mathf.Max(1, frames);
    }

    void LateUpdate()
    {
        if (_rows == null || _vp == null || _content == null || _owner == null) return;
        if (!_vp.gameObject.activeInHierarchy) return;

        // 【12-04 修复】延迟对中等待期：几何未落定，跳过缩放/吸附避免拿垃圾数据乱摆。
        if (_pendingSnap >= 0)
        {
            if (--_pendingSnapFrames <= 0)
            {
                SnapNow(_pendingSnap + 1);
                _pendingSnap = -1;
            }
            return;
        }

        int best = -1;
        float bestAbs = float.MaxValue;
        for (int i = 0; i < _rows.Length; i++)
        {
            if (_rows[i] == null) { _dy[i] = float.MaxValue; continue; }
            float dy = RowCenterY(_rows[i]);
            _dy[i] = dy;
            float a = Mathf.Abs(dy);
            if (a < bestAbs) { bestAbs = a; best = i; }
        }
        if (best < 0) return;

        float pitch = CurrentPitch();
        // 【12-04 主人口径】缩放/金框以「选中章」为锚：选中恒最大，向上下按列表距离依次缩小。
        int sel = _owner.NewStageSelectedIndex0;
        float lerpT = 1f - Mathf.Pow(0.85f, Time.unscaledDeltaTime * 60f);
        for (int i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            if (row == null) continue;
            // 【12-05 主人「选中的是现在这么大，没选中的缩小5%」】选中行 1.0、未选中 0.95，
            // 微弱缩放区分选中态；点击弹跳（popping）仍保留，不改它。
            bool popping = _pops[i] != null && _pops[i].IsAnimating;
            if (!popping)
            {
                float targetScale = i == sel ? 1f : 0.95f;
                float s = Mathf.Lerp(row.localScale.x, targetScale, lerpT);
                row.localScale = new Vector3(s, s, 1f);
            }
            // 透明度仍按视口远近（滚动的层次感）；选中行保底 0.85，不让它在边缘被淡没。
            float alpha = Mathf.Clamp(
                1f - (Mathf.Abs(_dy[i]) / Mathf.Max(1f, pitch)) * AdventureUI.NewStageAlphaPerPitch,
                AdventureUI.NewStageAlphaMin, 1f);
            bool unlocked = _owner.NewStageRowUnlocked(i);
            bool isSel = i == sel;
            if (isSel) alpha = Mathf.Max(alpha, 0.85f);
            if (_groups[i] != null) _groups[i].alpha = alpha;
            // 【12-05 主人「去掉白色遮罩」】未选中行不再叠白×0.78：章节图保持原色，
            // 选中/未选中只靠缩放 1.0/0.95 与透明度区分；未解锁走下方 ×0.85 轻微压暗（LockVeil 灰罩已删）。
            Color col = isSel ? AdventureUI.NewStageSelectedColor : Color.white;
            if (!unlocked)
                col = new Color(col.r * AdventureUI.NewStageLockBrightness, col.g * AdventureUI.NewStageLockBrightness,
                                col.b * AdventureUI.NewStageLockBrightness, 1f);
            // 【12-04 四轮】状态色画在 Art（章节图）上，底图保持深色；旧结构 arts[i]=行本体回落。
            if (_arts[i] != null) _arts[i].color = col;
        }

        // 【17:0x 主人口径「最上面那个显示当前选择的」】焦点卡只跟选中章（点击才变，默认=打到的章），
        // 不再跟视口中心滚动刷新（原 if (best != _center) 段已删）——自由滚动时不抢焦点卡。

        if (!_owner.NewStageDragNow && _clickTarget >= 0)
        {
            if (_clickTarget >= _rows.Length || _rows[_clickTarget] == null) { _clickTarget = -1; return; }
            float target = ClampContentY(_content.anchoredPosition.y - _dy[_clickTarget]);
            float t = 1f - Mathf.Pow(0.82f, Time.unscaledDeltaTime * 60f);
            float y = Mathf.Lerp(_content.anchoredPosition.y, target, t);
            _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, y);
            if (Mathf.Abs(y - target) < 1.5f)
            {
                _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, target);
                _clickTarget = -1;
                _scroll.StopMovement();
            }
            return;
        }

        // 【17:0x 主人口径「下面的滑动列表不要写死」】松手吸附最近行的逻辑整段删除：
        // 列表就是普通自由滚动（弹性 + 惯性），拖到哪停哪；只有点击行才平滑滚到中心。
        // 旧逻辑会在松手后把列表拉回最近行——主人实测「一滑动就回到现在为止了」就是它。
    }

    /// <summary>行中心在视口局部系的 y（视口中心 = 0）。</summary>
    float RowCenterY(RectTransform row)
    {
        row.GetWorldCorners(_corners);
        return _vp.InverseTransformPoint((_corners[0] + _corners[2]) * 0.5f).y;
    }

    /// <summary>相邻行距（用当前 dy 排序后的平均差；缩放不改 anchoredPosition，节奏稳定）。</summary>
    float CurrentPitch()
    {
        int n = 0;
        for (int i = 0; i < _rows.Length; i++)
            if (_rows[i] != null && _dy[i] != float.MaxValue) _sortBuf[n++] = _dy[i];
        if (n < 2) return 100f;
        System.Array.Sort(_sortBuf, 0, n);
        float sum = 0f;
        int c = 0;
        for (int i = 1; i < n; i++) { sum += _sortBuf[i] - _sortBuf[i - 1]; c++; }
        float avg = sum / Mathf.Max(1, c);
        return avg > 1f ? avg : 100f;
    }

    /// <summary>content 可移动范围（pivot/anchor 都是中心点锚：±(内容高-视口高)/2；装得下则恒居中）。</summary>
    /// <summary>【12-05 主人「滑动列表应该显示第一章」】恢复标准 clamp [-over, over]：
    /// 旧 bottomLimit=-(over-vpH/2) 钳到 [0, over] 导致内容只能往下移、第一章永远不可见。</summary>
    float ClampContentY(float y)
    {
        float over = (_content.rect.height - _vp.rect.height) * 0.5f;
        if (over <= 0f) return 0f;
        return Mathf.Clamp(y, -over, over);
    }
}
