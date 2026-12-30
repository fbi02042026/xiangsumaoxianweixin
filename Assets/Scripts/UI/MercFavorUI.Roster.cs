using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 佣兵好感界面 partial —— 左列名册滚动/行布局与对话气泡节点（纯位移拆出，无逻辑改动）
public partial class MercFavorUI
{
    // —— 左列表滑动支持（2026-10-27 主人拍板：可滑动，超出 6 个克隆 Row_0 补行）——
    // 行几何一律从 prefab 行实测（2026-10-31 校对：主人手摆 Row_0 y=280、步距 110、x=-195、行高 108），
    // 不再自造常量。旧实现两处错：①视口（裁剪框）套在 头像 100×100 哑容器上——行手摆位置本来就
    // 溢出哑容器（Row_0 y=280），结果整列行被裁进 100×100 小框 = 左列表"消失"；②自造顶部留白 10，
    // 把首行从手摆的 y=280 压到 y=-14。现改为：视口挂 Panel/Left（整列裁剪）+ 首行保持手摆位向下排。
    float _rowX = -195f;       // 左列横位（SetupRosterScroll 时以 prefab 行实测覆写）
    float _row0LocalY = 280f;  // 首行中心 y（相对 头像 中心，prefab 手摆值）
    float _rowStepY = 110f;    // 行步距（prefab 实测）
    float _rowH = 108f;        // 行高（prefab 实测）
    float _rosterClipH;        // 左列裁剪区高度（= Panel/Left rect，SetupRosterScroll 时缓存）

    /// <summary>把一行（prefab 行或克隆行）注册进平行 List，并绑定「点击 = 选该下标佣兵」。
    /// idx 用闭包捕获当前下标（绑定时即正确；列表与 _mercIds 1:1）。</summary>
    void RegisterRow(GameObject go)
    {
        var btn = go.GetComponent<Button>();
        var bg = go.GetComponent<Image>();
        var iconT = go.transform.Find("mask/Icon");
        var icon = iconT != null ? iconT.GetComponent<Image>() : null;
        if (btn == null || icon == null)
            Debug.LogError(LogTag + "左列表行 " + go.name + " 缺 Button 或 mask/Icon（结构被改过？）");
        else
        {
            int idx = _rowBtns.Count;   // 当前下标 = 入列顺序
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => Select(idx));
        }
        if (bg != null && _rowBgs.Count == 0) _rowOrigColor = bg.color;   // 取首个行的 prefab 原色作基准
        _rowGos.Add(go);
        _rowBtns.Add(btn);
        _rowIcons.Add(icon);
        _rowBgs.Add(bg);
        var pctT = go.transform.Find("FavorPct");
        _rowPcts.Add(pctT != null ? pctT.GetComponent<Text>() : null);   // 没跑第三批构建时为 null，渲染时跳过
    }

    /// <summary>运行时给左列表套 ScrollRect（照 AdventureLogPhase3Panel.BuildRowScroll 同款结构：ScrollRect→Viewport(RectMask2D)→Content），
    /// 行 reparent 进 Content；头像节点保持原样，不被改动布局。</summary>
    void SetupRosterScroll()
    {
        if (_rosterRoot == null || _rosterContent != null) return;

        // 先实测 prefab 行几何（此刻行还在 头像 下、保持主人手摆的局部坐标）
        var row0 = _rowGos.Count > 0 && _rowGos[0] != null ? _rowGos[0].GetComponent<RectTransform>() : null;
        if (row0 != null)
        {
            _rowX = row0.anchoredPosition.x;
            _row0LocalY = row0.anchoredPosition.y;
            if (row0.rect.height > 0) _rowH = row0.rect.height;
            if (_rowGos.Count > 1 && _rowGos[1] != null)
            {
                float y1 = ((RectTransform)_rowGos[1].transform).anchoredPosition.y;
                if (Mathf.Abs(_row0LocalY - y1) > 0.01f) _rowStepY = Mathf.Abs(_row0LocalY - y1);
            }
        }

        // ScrollRect 容器：挂 Panel/Left（左列整列裁剪）。头像是 100×100 哑容器，行手摆位置本来就
        // 溢出它，视口若套在哑容器上会把行全裁没（2026-10-31 校对修复）
        var clipRt = _rosterRoot.parent as RectTransform;
        var scroll = new GameObject("RowScroll", typeof(RectTransform), typeof(ScrollRect));
        scroll.transform.SetParent(clipRt, false);
        var srt = scroll.GetComponent<RectTransform>();
        srt.anchorMin = Vector2.zero;
        srt.anchorMax = Vector2.one;
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;
        _rosterClipH = clipRt != null ? clipRt.rect.height : 0f;
        // 垫到 头像 之上、装饰1/装饰2 之下：滚动行压不住主人摆的边角装饰
        scroll.transform.SetSiblingIndex(_rosterRoot.GetSiblingIndex() + 1);

        var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        vp.transform.SetParent(srt, false);
        var vrt = vp.GetComponent<RectTransform>();
        vrt.anchorMin = Vector2.zero;
        vrt.anchorMax = Vector2.one;
        vrt.offsetMin = Vector2.zero;
        vrt.offsetMax = Vector2.zero;

        var content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(vrt, false);
        _rosterContent = content.GetComponent<RectTransform>();
        _rosterContent.anchorMin = new Vector2(0.5f, 1f);
        _rosterContent.anchorMax = new Vector2(0.5f, 1f);
        _rosterContent.pivot = new Vector2(0.5f, 1f);
        _rosterContent.anchoredPosition = Vector2.zero;
        _rosterContent.sizeDelta = new Vector2(0f, 0f);   // 高度后续按行数设

        // 已注册的 prefab 行 reparent 进 Content（本地方位不变，只换挂靠点）
        for (int i = 0; i < _rowGos.Count; i++)
            if (_rowGos[i] != null) _rowGos[i].transform.SetParent(_rosterContent, false);

        var sr = scroll.GetComponent<ScrollRect>();
        sr.content = _rosterContent;
        sr.viewport = vrt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 15f;
        sr.inertia = true;
        sr.decelerationRate = 0.135f;
        _rosterScroll = sr;
    }

    /// <summary>保证行数 = n（已拥有佣兵数）：超出当前池时克隆 Row_0 补行；多余行隐藏。随后布位 / 设内容高 / 滚到选中。</summary>
    void EnsureRowCount(int n)
    {
        GameObject template = _rowGos.Count > 0 ? _rowGos[0] : null;
        for (int i = _rowGos.Count; i < n; i++)
        {
            if (template == null) { Debug.LogError(LogTag + "左列表缺克隆模板 Row_0，无法补行"); break; }
            var clone = Object.Instantiate(template);
            clone.name = "Row_0 (clone " + i + ")";
            clone.SetActive(true);
            var rt = clone.GetComponent<RectTransform>();
            rt.SetParent(_rosterContent, false);
            RegisterRow(clone);   // 注册到平行 List 并绑定 Select(i)
        }
        for (int i = n; i < _rowGos.Count; i++)
            if (_rowGos[i] != null) _rowGos[i].SetActive(false);
        LayoutRosterRows(n);
        UpdateRosterContentHeight(n);
        ScrollSelectedIntoView();
        // 【2026-12-30】左列滑动列表入场错峰
        UiListStagger.Play(this, _rosterContent);
    }

    /// <summary>行布位：首行保持主人手摆位（Row_0 y=280 相对 头像 中心），向下按 prefab 步距排；
    /// content 顶锚在视口顶，故 y = 手摆y − 视口半高（2026-10-31 校对：不再自造顶部留白）。</summary>
    void LayoutRosterRows(int n)
    {
        float halfVp = RosterClipHalfHeight();
        for (int i = 0; i < n && i < _rowGos.Count; i++)
        {
            if (_rowGos[i] == null) continue;
            var rt = _rowGos[i].GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(_rowX, (_row0LocalY - _rowStepY * i) - halfVp);
        }
    }

    /// <summary>左列视口半高：优先用缓存的 Panel/Left rect，取不到再读运行时视口（同一尺寸）。</summary>
    float RosterClipHalfHeight()
    {
        float h = _rosterClipH > 0f ? _rosterClipH
            : _rosterScroll != null && _rosterScroll.viewport != null ? _rosterScroll.viewport.rect.height : 0f;
        return h * 0.5f;
    }

    /// <summary>内容高度随行数伸缩：顶留白（视口半高 − 首行手摆y）+ 末行高度；≤一屏不滚，超出可滚。</summary>
    void UpdateRosterContentHeight(int n)
    {
        if (_rosterContent == null) return;
        float halfVp = RosterClipHalfHeight();
        float h = (halfVp - _row0LocalY) + _rowH + (Mathf.Max(1, n) - 1) * _rowStepY;
        _rosterContent.sizeDelta = new Vector2(0f, h);
    }

    /// <summary>滚动让当前选中行进入视口（居中优先，越界夹到顶/底）。</summary>
    void ScrollSelectedIntoView()
    {
        if (_rosterScroll == null || _rosterScroll.viewport == null || _rosterContent == null || _selected < 0) return;
        float vp = RosterClipHalfHeight() * 2f;
        float contentH = _rosterContent.sizeDelta.y;
        if (contentH <= vp) { _rosterScroll.verticalNormalizedPosition = 1f; return; }
        float rowCenter = (vp * 0.5f - _row0LocalY) + _selected * _rowStepY;   // 距 content 顶
        float offset = rowCenter - vp * 0.5f;
        float norm = 1f - Mathf.Clamp(offset, 0f, contentH - vp) / (contentH - vp);
        _rosterScroll.verticalNormalizedPosition = Mathf.Clamp(norm, 0f, 1f);
    }

    // —— 运行时建图（2026-10-27 主人点名：问题对话框；锚点比例摆位，不碰 prefab 节点）——

    /// <summary>
    /// 问题对话框：盖在立绘框上方的条形泡（2026-11-16 主人拍板：底用半透黑纯色块，不用装饰框），
    /// 文本用 prefab 佣兵名字同款字体 + BestFit 自适应。
    /// </summary>
    void BuildQuestionBubble(Transform standRoot)
    {
        if (standRoot == null || _nameText == null) return;
        var bubble = NewUiImage(standRoot, "QuestionBubble", null,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0.6f), -1);
        if (bubble == null) return;

        // 2026-10-27 美术给值：气泡盖立绘框上方，世界框 y≈[293,337]、x≈立绘框宽的 0.05~0.95。
        // 换算（挂点 Panel/Right/Top 是 100×100 哑容器、中心 (-4,-10)、scale=1；早期给的比例锚点
        // (0.05,0.78)~(0.95,0.98) 是按立绘框矩形算的，直接用在哑容器上会落到屏幕中部，故改中心锚点）：
        // 立绘框 bg/mask（835×470、scale 0.45、本地 (73,244)）→ 世界 rect 中心 (69,234)、375.75×211.5；
        // 取 x 0.05~0.95、y [293,337] → 世界 center (69,315)、338×44 → 本地 pos (73,325)、sizeDelta (338,44)。
        var bubbleRt = bubble.GetComponent<RectTransform>();
        bubbleRt.pivot = new Vector2(0.5f, 0.5f);
        bubbleRt.sizeDelta = new Vector2(338f, 44f);
        bubbleRt.anchoredPosition = new Vector2(73f, 325f);

        var textGo = new GameObject("QuestionText", typeof(RectTransform), typeof(Text));
        var textT = textGo.GetComponent<RectTransform>();
        textT.SetParent(bubble.transform, false);
        textT.anchorMin = Vector2.zero;
        textT.anchorMax = Vector2.one;
        textT.offsetMin = new Vector2(14f, 4f);
        textT.offsetMax = new Vector2(-14f, -4f);
        var text = textGo.GetComponent<Text>();
        text.font = _nameText.font;
        text.fontSize = 24;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.resizeTextForBestFit = true;              // 框高随屏幕适配，字号自适应不写死
        text.resizeTextMinSize = 14;
        text.resizeTextMaxSize = 26;
        text.raycastTarget = false;
        _questionText = text;

        // 【2026-11-16 主人拍板】0/60 数值用 prefab 里主人手加的 haogan 节点（BindNodes 已绑定），
        // 代码不再动态建 FavorValueText——避免屏幕出现两个 0/60、位置以主人 prefab 摆的为准。
    }

    /// <summary>建一个带 Image 的 UI 子节点（锚点用比例；siblingIndex 0 = 垫底，-1 = 最上层）。</summary>
    GameObject NewUiImage(Transform parent, string name, string spritePath,
        Vector2 anchorMin, Vector2 anchorMax, Color color, int siblingIndex)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        if (siblingIndex < 0) rt.SetAsLastSibling();
        else rt.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, parent.childCount - 1));
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        if (spritePath != null)
        {
            var sp = Resources.Load<Sprite>(spritePath);
            if (sp == null)
            {
                Debug.LogError(LogTag + "进度条底图加载失败：Resources/" + spritePath +
                               "（好感度素材在但没进 Resources？）；改用纯色底不静默");
                // 素材缺 → 纯色底照样能看（进度条仍可用），但错误必须留在日志里（铁律 14）
                img.color = new Color(0.10f, 0.13f, 0.22f, 0.92f);
            }
            else
            {
                img.sprite = sp;
                img.color = color;
            }
        }
        else img.color = color;
        img.raycastTarget = false;
        return go;
    }
}
