using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 战斗内关卡图 partial —— 石墩旗子三态/类型图标与描边（纯位移拆出，无逻辑改动）
public partial class BattleStageMapUI
{
    // ===== 旗子三态唯一出口（2026-10-11 主人拍板）=====
    // 旧口径（已通关=ClearedMark 灰旗 / 转到的下一关=Banner 白旗）作废。
    // 主人原话：「没有老虎机时不显示旗子 转到后出现旗子用 ClearedMark 节点
    //            打败后用 Banner 节点然后颜色调暗」（参考色 #646464）。

    /// <summary>旗子上的「关卡类型」文字标签节点名（运行时补建，不落预制体）。</summary>
    const string TypeLabelName = "StageTypeLabel";

    /// <summary>
    /// 【2026-10-12 主人拍板】旗子上必须看得出这一关是**什么类型**（主人原话「老虎机也会出现的精英关卡」）。
    ///
    /// <para>上一轮为了修「旗子里有个旗子」把类型**图标**整段去掉了 ——
    /// <c>Art/UI/关卡/stage_*.png</c> 本身画的就是**一整面旗子**，贴到旗面中央等于叠了两面旗。
    /// 但代价是：老虎机转出精英 / 恢复 / 首领关之后，旗子长得跟普通关一模一样，
    /// 玩家（含主人）根本看不出转到了什么 —— 老虎机演出等于白演。</para>
    ///
    /// <para>这里改成**文字标签**：不依赖任何新美术，也不再往旗面上贴图。
    /// 【2026-10-17 主人要求】字不再压在旗面上，挪到**旗子正上方**（贴旗顶居中悬浮），
    /// 旗面恢复干净原样。等美术给出**纯标志图**（只有骷髅 / 图标、不含旗面）再接回 <c>ApplyTypeIcon</c>，本方法随之删除。</para>
    /// </summary>
    void SetFlagTypeLabel(PedestalRefs p, StageType type)
    {
        // 挂到当前真正显示的那面旗下（转到=ClearedMark，已打败=Banner）
        Transform host = null;
        if (p.clearedMark != null && p.clearedMark.activeSelf) host = p.clearedMark.transform;
        else if (p.banner != null && p.banner.gameObject.activeSelf) host = p.banner.transform;
        if (host == null) return;

        var exist = host.Find(TypeLabelName);
        var t = exist != null ? exist.GetComponent<Text>() : null;
        if (t == null)
        {
            var go = new GameObject(TypeLabelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(host, false);
            go.transform.SetAsLastSibling();
            t = go.GetComponent<Text>();
            t.fontSize = 20;
            t.alignment = TextAnchor.MiddleCenter;
            t.raycastTarget = false;                       // 不吃射线，别抢旗子按钮的点击
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var f = GameFonts.GetChinese();
            if (f != null) t.font = f;
            var ol = go.AddComponent<Outline>();           // 描边：悬在空中也看得清
            ol.effectColor = new Color(0f, 0f, 0f, 0.9f);
            ol.effectDistance = new Vector2(1f, -1f);
        }
        // 【2026-10-17 主人要求】每次都重摆矩形：关卡图 DontDestroyOnLoad，
        // 同一场对局里按旧锚点（压旗面）建出来的节点也能被校正到旗顶上方。
        ApplyTypeLabelRect(t.rectTransform);
        t.text = StageRoller.Label(type);
        // 与老虎机结果名同款配色（Color.Lerp 到白 0.55）：精英紫 / 首领红 / 恢复绿 / 普通蓝
        t.color = Color.Lerp(StageRoller.Tint(type), Color.white, 0.55f);
        t.gameObject.SetActive(true);
    }

    /// <summary>类型标签矩形：贴旗顶（anchor 0.5,1）居中悬浮在旗子正上方，宽度放宽 + 不换行。</summary>
    static void ApplyTypeLabelRect(RectTransform rt)
    {
        if (rt == null) return;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 2f);
        rt.sizeDelta = new Vector2(220f, 32f);
    }

    /// <summary>取第 index 关在关卡表里的类型（取不到就按普通关，不另造一套真源）。</summary>
    static StageType TypeOfStage(int index)
    {
        var cm = ChapterManager.Instance;
        if (cm == null || cm.stageMap == null || index < 0 || index >= cm.stageMap.Count)
            return StageType.Normal;
        var s = cm.stageMap[index];
        return s != null ? s.type : StageType.Normal;
    }

    /// <summary>没转老虎机（下一关未定）→ 什么旗都不显示。</summary>
    void SetFlagNone(PedestalRefs p)
    {
        if (p.banner != null) p.banner.gameObject.SetActive(false);
        if (p.clearedMark != null) p.clearedMark.SetActive(false);
    }

    /// <summary>老虎机转到后 → 显示 ClearedMark 节点（颜色用预制体里美术摆的，不改色）。</summary>
    void SetFlagTurned(PedestalRefs p)
    {
        SetFlagNone(p);
        if (p.clearedMark != null) p.clearedMark.SetActive(true);
    }

    /// <summary>打败后 → 显示 Banner 节点，颜色调暗到 #646464（100,100,100）。</summary>
    void SetFlagDefeated(PedestalRefs p)
    {
        SetFlagNone(p);
        if (p.banner != null)
        {
            p.banner.gameObject.SetActive(true);
            p.banner.color = new Color(100f / 255f, 100f / 255f, 100f / 255f, 1f);
        }
    }

    void SetClickable(PedestalRefs p, bool on, int index)
    {
        // 【2026-10-12 主人报「点旗子无反应 只能点石墩」】
        // 预制体里 Pedestal_i 根 / Banner / ClearedMark **各挂了一个 Button**，旧代码只给根那个绑监听，
        // 而根 Button 的命中区 = 石墩那块（targetGraphic 是 Stone）→ 点到旗子（在石墩上方）就没反应。
        // 现在把**旗子上的 Button 也一起绑上**，点石墩和点旗子等价。不动预制体（铁律 3）。
        FlagButtons(p, _reusedBtnList);
        if (_reusedBtnList.Count == 0) return;

        int capture = index;
        for (int i = 0; i < _reusedBtnList.Count; i++)
        {
            var b = _reusedBtnList[i];
            b.onClick.RemoveAllListeners();
            b.interactable = on;
            if (!on) continue;

            // 【2026-10-11 主人拍板】石墩**不要跟着放大/缩放**（主人原话「点击石墩的时候旗子放大就行
            // 石墩不要跟着放大」）→ 屏蔽通用按压反馈（UiButtonPressFeedback 会把按钮压到 0.94 再弹回）。
            var f = b.GetComponent<UiButtonPressFeedback>();
            if (f == null) f = b.gameObject.AddComponent<UiButtonPressFeedback>();
            f.suppress = true;

            b.onClick.AddListener(() => OnPedestalClicked(capture));
        }
    }

    /// <summary>石墩按钮收集复用列表，避免每次刷新都 new（SetClickable 每拍都跑）。</summary>
    readonly List<Button> _reusedBtnList = new List<Button>();

    /// <summary>收集这个石墩上**所有**能点的按钮：根 + 两面旗（转到的看 ClearedMark，打败后看 Banner）。</summary>
    static void FlagButtons(PedestalRefs p, List<Button> dst)
    {
        dst.Clear();
        if (p == null) return;
        if (p.button != null) dst.Add(p.button);
        if (p.banner != null)
        {
            var b = p.banner.GetComponent<Button>();
            if (b != null) dst.Add(b);
        }
        if (p.clearedMark != null)
        {
            var b = p.clearedMark.GetComponent<Button>();
            if (b != null) dst.Add(b);
        }
    }

    /// <summary>
    /// 关卡类型图标 —— 【2026-10-11 主人：「石墩只有一个图没有类型 只有旗子有类型」】
    /// 石墩（Stone）就一张底图、不带类型；类型只画在<b>旗子</b>上。
    /// 预制体里旗子（ClearedMark / Banner）没有 Icon 子节点 → 代码在旗下补一个（不动预制体，铁律 3）。
    /// 两面旗都挂：转到时看 ClearedMark，打败后看 Banner（暗旗），类型一路跟着走。
    ///
    /// <para>⚠【2026-10-12 已停用】唯一调用点（RefreshPedestals 转到分支）已删 ——
    /// 本方法贴的是 <c>Art/UI/关卡/stage_*.png</c>，而那批图**本身就是一整面旗子**，
    /// 贴到旗子中央就是「旗子里套一面旗」（主人报「现在变成旗子里面有个旗子了」）。
    /// 主人要「跟最下面的那个一样是个骷髅」= 旗子保持预制体原样。
    /// <b>要恢复旗子显示类型，必须先用纯标志图（不含旗面）替换 stage_*，再接回调用点</b>；
    /// 方法本体留着是为了保留这段结论，不是要用它。别直接把它接回去。</para>
    /// </summary>
    void ApplyTypeIcon(PedestalRefs p, StageType type)
    {
        Sprite sp = LoadStageIcon(type);
        if (sp == null)
        {
            Debug.LogError($"[BattleStageMap] 关卡类型图取不到：Art/UI/关卡/{StageRoller.IconName(type)} —— 旗子上就没有类型了");
            return;
        }
        ApplyTypeIconToFlag(p.clearedMark, sp);
        ApplyTypeIconToFlag(p.banner != null ? p.banner.gameObject : null, sp);
    }

    static void ApplyTypeIconToFlag(GameObject flagGo, Sprite sp)
    {
        if (flagGo == null) return;
        var exist = flagGo.transform.Find("TypeIcon");
        Image img = exist != null ? exist.GetComponent<Image>() : null;
        if (img == null)
        {
            var go = new GameObject("TypeIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(flagGo.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(48f, 48f);
            rt.anchoredPosition = new Vector2(0f, 6f);
            img = go.GetComponent<Image>();
            img.raycastTarget = false;
        }
        img.sprite = sp;
        img.color = Color.white;
        img.preserveAspect = true;
        img.gameObject.SetActive(true);
    }

    void ApplyCurrentOutline(int index)
    {
        if (index < 0 || index >= pedestals.Count) return;
        var p = pedestals[index];
        if (p == null) return;

        Image target = p.outlineTarget;
        if (target == null) target = p.banner != null ? p.banner : p.stone;
        if (target == null) return;

        Material mat = ResolveBtn06();
        if (mat == null)
        {
            Debug.LogWarning("[BattleStageMap] 找不到 btn06 材质，请在组件上拖入 currentOutlineMaterial");
            return;
        }
        if (!_savedMats.ContainsKey(target))
            _savedMats[target] = target.material;
        target.material = mat;
    }

    void ClearAllOutlines()
    {
        foreach (var kv in _savedMats)
        {
            if (kv.Key != null)
                kv.Key.material = kv.Value;
        }
        _savedMats.Clear();
    }

    Material ResolveBtn06()
    {
        if (currentOutlineMaterial != null) return currentOutlineMaterial;
        if (_btn06 != null) return _btn06;
        _btn06 = Resources.Load<Material>("Materials/btn06");
        if (_btn06 == null) _btn06 = Resources.Load<Material>("btn06");
        return _btn06;
    }
}
