using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 进关抽奖面板 partial —— 2026-10-18 由 BattleEntryDraftPanel.cs 纯位移拆出（无逻辑改动）
// 职责：两态动画与诊断（SetExpanded/ApplyState、map 与世界层位移、SetPivotLocalY、FindDeep/LogState）
public partial class BattleEntryDraftPanel
{
    /// <summary>抽奖按钮容器 + 「继续」按钮的显隐。开战后彻底隐藏，战斗画面里不留抽奖入口。</summary>
    void SetDraftVisible(bool on)
    {
        if (_draftRoot != null) _draftRoot.gameObject.SetActive(on);
        // 【2026-12-20】去掉「开始战斗」按钮：LiveMode 下 continueBtn 恒隐藏，任何 SetDraftVisible(true)
        // 都不再把它点亮；开打由 BattleManager 在进关演出结束后自动触发，不再等玩家点击。
        // 旧面板模式（裂隙/资源副本）仍按 on 显示「继续」，不受影响。
        if (_continueBtn != null) _continueBtn.gameObject.SetActive(on && !_liveMode && _liveDrawInFlight <= 0);
    }

    /// <summary>
    /// 600 ↔ 750 整套两态切换 —— 本类唯一的展开/收起出口，只改 <c>_animK</c> 目标值，
    /// 所有节点的数值都由 ApplyState 按同一条进度插值写出来，不会出现某个节点漏掉不同步。
    /// </summary>
    public void SetExpanded(bool expanded)
    {
        _expanded = expanded;
        if (_panel == null) return;
        // ⚠ 遮罩 zhezhao 不在这里动 —— 它归 BattleUI.TickBattleMask() 独家管（每帧按 IsLotteryOpen 判）。
        // 两边都改过一次，结果就是遮罩把抽奖按钮/装备/背包一起压掉（2026-10-05 根因）。
        LogMapBaseOnce();
        float to = expanded ? 1f : 0f;
        if (_animCo != null) StopCoroutine(_animCo);
        // 【2026-10-20 玩家反馈修复】宿主父链未激活时 StartCoroutine 会直接抛异常
        //（"game object is inactive"），把调用方协程一起带死。这里不走动画、
        // 直接 ApplyState 同步落位：两态数值一步到位，面板照样出来/收起，只是没有过渡。
        if (!gameObject.activeInHierarchy)
        {
            Debug.LogWarning("[BattleEntryDraftPanel] 两态切换时宿主未激活，跳过动画直接落位");
            _animCo = null;
            ApplyState(to);
            return;
        }
        _animCo = StartCoroutine(CoAnimState(to));
    }

    IEnumerator CoAnimState(float to)
    {
        float from = _animK;
        if (Mathf.Approximately(from, to))
        {
            ApplyState(to);
            yield break;
        }
        float t = 0f;
        while (t < AnimSec)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / AnimSec);
            // 整套两态只走<b>一条</b>进度：所有节点同一个 k，绝不出现谁快谁慢、谁先到位。
            ApplyState(Mathf.Lerp(from, to, EaseOut(p)));
            yield return null;
        }
        ApplyState(to);
        // 2026-10-05 主人报「zhuangshi 动对了，抽奖按钮没移到上面来」：
        // 数值层面 draftY 一直是按真值表写下去的（Begin 日志可证），所以只能落在
        // 「看不见」上 —— 要不没激活、要不落在屏幕外、要不动画结束后被别处拽回去。
        // 这里在动画跑完后再量一次真实屏幕位置，一次把三种可能分开。
        LogState(to >= 1f ? "展开完成" : "收回完成");
        if (to >= 1f) StartCoroutine(CoVerifyDraftOnScreen());
    }

    /// <summary>展开动画结束后 0.6s 再量一次，看抽奖容器有没有被别处拽回原位。</summary>
    IEnumerator CoVerifyDraftOnScreen()
    {
        yield return new WaitForSecondsRealtime(0.6f);
        LogState("展开后0.6s");
        LogDraftLocalRect();
    }

    /// <summary>
    /// 在<b>面板本地坐标</b>里量抽奖容器的落点。
    ///
    /// <para>⚠ 2026-10-05 教训：上一版量的是「世界/屏幕 Y」，但战斗画布不是 Overlay，
    /// 世界单位跟像素不是一个量纲（面板 750 量出来只有 6 个单位），数字根本没法比。
    /// 这里一律换算到面板本地——「离面板底边多少逻辑像素」，跟主人在团结里看到的是同一把尺子。</para>
    /// </summary>
    void LogDraftLocalRect()
    {
        if (_draftRt == null || _panel == null)
        {
            Debug.LogError("[BattleEntryDraftPanel] 抽奖容器/面板缺失，无法量落点");
            return;
        }
        // 先强制布局算完，否则量到的是上一帧的旧矩形
        LayoutRebuilder.ForceRebuildLayoutImmediate(_panel);
        Rect pr = _panel.rect;

        // DraftRoot 中心换算到面板本地
        float centerY = _panel.InverseTransformPoint(_draftRt.position).y - pr.yMin;

        // 首个按钮的图标：上下边也换算到面板本地
        float iconLo = -1f, iconHi = -1f;
        bool hasIcon = false;
        var icon = _slots.Count > 0 && _slots[0].Root != null ? FindDeep(_slots[0].Root, "icon") : null;
        var ic = icon as RectTransform;
        if (ic != null)
        {
            var w = new Vector3[4];
            ic.GetWorldCorners(w);
            iconLo = Mathf.Min(_panel.InverseTransformPoint(w[0]).y, _panel.InverseTransformPoint(w[1]).y) - pr.yMin;
            iconHi = Mathf.Max(_panel.InverseTransformPoint(w[0]).y, _panel.InverseTransformPoint(w[1]).y) - pr.yMin;
            hasIcon = true;
        }

        // 【2026-12-13 主人拍板「以预制体为准」】展开态目标 = 预制体里 DraftRoot 的本地 Y，原样不推。
        // ApplyPanelState 若启用底部收带量（当前 0），目标同口径扣掉，日志才不误报越界。
        float target = _baseCaptured ? _baseDraftY - _noDraftBottomCut : centerY;
        bool landedRight = Mathf.Abs(centerY - target) < 12f;

        Debug.Log(        $"[BattleEntryDraftPanel] 落点实测 面板h={pr.height:F0}({pr.yMin:F0}~{pr.yMax:F0})" +
                  $" 面板锚点y={_panel.anchorMin.y:F2} | DraftRoot 实测中心={centerY:F0}" +
                  $" 目标={target:F0}（预制体基准）" +
                  (landedRight ? " ✓正确" : " ✗不对") +
                  $"（本地坐标，离面板底边） 当前PosY={_draftRt.anchoredPosition.y:F0}" +
                  $" amin.y={_draftRt.anchorMin.y:F2} pivot.y={_draftRt.pivot.y:F2}" +
                  (hasIcon ? $" 图标 {iconLo:F0}~{iconHi:F0}" : "（图标缺失）") +
                  $" | 遮罩={(IsLotteryOpen ? "关" : "开(会压住)")}");

        // fail closed：抽奖按钮没落在面板里就是看不见，必须报出来，不许静默过去。
        float lo = hasIcon ? iconLo : centerY;
        float hi = hasIcon ? iconHi : centerY;
        if (hi <= 0f || lo >= pr.height)
        {
            Debug.LogError($"[BattleEntryDraftPanel] 抽奖按钮落在面板外面（看不见）：" +
                           $"图标 {lo:F0}~{hi:F0}，面板 0~{pr.height:F0}，" +
                           $"DraftRoot 中心={centerY:F0}（应接近预制体基准 {target:F0}），" +
                           $"amin.y={_draftRt.anchorMin.y:F2}。" +
                           $"若仍越界说明面板/容器的锚点或高度被别处改过 —— 报给主人，不要私自加补偿。");
        }
    }

    /// <summary>
    /// 按两态真值表插值写值。k=0 完全是收起态、k=1 完全是展开态。
    /// ⚠ 值全部来自上面那组主人拍板常量 / map 的运行时原值，不许在这里做任何推算。
    /// </summary>
    void ApplyState(float k)
    {
        _animK = k;
        ApplyPanelState(k);

        // 【2026-11-09 主人拍板】map 不再随两态变化：恒写终态（中心Y 350 / scale 1.4）。
        // 预制体已直接摆在该位置，运行时只做「防适配重锚」的恒定写回。
        // 写的是「Pos Y / 中心 Y」这把尺子，不是「离父级底边多少」—— 换算错尺子会把 map 顶飞。
        ApplyMapState(1f);

        // 【2026-11-11 主人拍板 A：取消世界层 +0.85 抬升，原 ApplyWorldLift(1f) 已删净】
        // 预制体本身就是「map 350 + unit 原始 y」这组自洽状态；11-09 把 map 定死在展开位、
        // 去掉 250→350 过渡后，10-06 那笔「配平 map 上移 100 像素」的抬升就失去对象 ——
        // 它只把 unitRoot 抬高 0.85，而 PlacePartyAt 按世界坐标把玩家/佣兵钉回 GROUND_Y，
        // 结果人相对地面/背景偏下 0.85，正是「一进战斗玩家位置变一下」。
        // 现在 unitRoot 恒在 GROUND_Y，玩家、佣兵、怪物、地面同一条线；不留开关。
    }

    /// <summary>
    /// 【2026-11-06 主人报「进战斗背景卡一下」】ApplyState 拆出的<b>面板 UI 部分</b>
    /// （面板高 / 内容位移 / DraftRoot 落位），不含 map 与世界层。
    /// <para>LiveMode 的 BeginLive 一步落位只写这一部分（2026-10-31 拍板「不走动画」不变），
    /// map/世界层 2026-11-09 起恒在终态、不再有任何过渡（主人拍板去掉滑动）。</para>
    /// </summary>
    void ApplyPanelState(float k)
    {
        // 【2026-12-16 主人拍板「局内取消抽奖，按预制体还原外框」】抽奖总开关关闭 = 没有抽奖按钮要藏，
        // 收起态真值表（面板 -150 / zhuangshi -133 / DraftRoot -93）会把主人手摆的 632.5 底框缩成 482.5、
        // 内容整体下沉 133 被挤出屏底。抽奖下线期间恒按预制体展开态（k=1）落位：外框尺寸/位置与预制体一致，
        // map 的抬升量由 ResolveMapLiftAboveBackpack 按面板当前顶边现算，会随之重新匹配。
        if (!SlotMachineDefs.RUN_DRAFT_ENABLED) k = 1f;

        CaptureBase();

        // 面板高：展开态 = 预制体高（原样），收起态 = 预制体高 - 150。
        // 底部收带量当前为 0，面板高度完全按预制体（含主人换过的底框）；非 0 仅是回退口径。
        float panelH = _basePanelH + Mathf.Lerp(PanelDeltaCollapsed, 0f, k) - _noDraftBottomCut;
        if (_panel != null)
            _panel.sizeDelta = new Vector2(_panel.sizeDelta.x, panelH);

        // 内容整体上移：zhuangshi 是唯一位移真源。
        // 【2026-11-14 修「点下一关面板内容整组顶到面板上方、下半屏只剩黑底」】
        // 旧写法 SetY 直接写 anchoredPosition.y —— 竖屏适配会把 zhuangshi 的锚点从 0.5 重锚成
        // 贴顶/贴底（同 2026-10-05 DraftRoot 实测 amin.y 0.5→0），锚点一变，「中心往上 80」就变成
        // 「面板顶再往上 80」→ CharacterBar / zhuangbei / SkillBar 整组被顶出面板，与「开始战斗」
        // 按钮重叠，玩家看到上半屏挤成一团、下半屏只剩面板黑底、找不到开打按钮。
        // 与 DraftRoot 同一把尺子：先定「离面板底边多少」的本地落点，再按当时真实锚点反算回 Pos Y。
        // 【2026-12-13 主人拍板「以预制体为准」】展开态落点 = 预制体里 zhuangshi 的本地 Y，不再推算。
        // 收起态按下面的增量下移；底部收带量当前为 0，不再额外挪内容。
        float contentY = _baseContentY + Mathf.Lerp(ContentDeltaCollapsed, 0f, k) - _noDraftBottomCut;
        SetPivotLocalY(_contentRt, contentY, panelH);

        // 【2026-11-11 主人拍板「背包弹窗固定在屏幕中间就行」】覆盖 2026-10-05
        // 「GridContainer 与 zhuangshi 走同一个位移量」口径：网格背包不再随两态上移，
        // 恒钉在屏幕正中，与面板 600/750、屏高（标准 1280 / 瘦屏更高）全部无关。
        // 推导：父 BackpackPanel 锚点(0.5,0)、pivot(0.5,0) 贴屏幕底边，父 rect 为 0~panelH；
        // 子节点取点锚点 a 时，屏幕 y = -屏高/2 + a×panelH + PosY，令 y=0 得
        // PosY = 屏高/2 - a×panelH。屏高取父 RectTransform 当前 rect，禁写死 DESIGN_HEIGHT；
        // a 取子节点当时的 anchorMin.y（竖屏重锚可能把 0.5 改成 0/1，见 SetPivotLocalY 注释）。
        // _followers 里目前只有 GridContainer；BaseY 因此不再参与计算（死字段只报告不清理）。
        // 【2026-11-28 修「拿不到战斗 UI 根的逻辑高」刷 Error】Build / BeginLive 都在 BattleUI.Awake 之后、
        // Canvas 首次布局与 BattleViewportFit 适配之前跑，此刻父 RectTransform 的 rect 可能还是 0
        // （实测每场刷两条 Error，这一关背包弹窗就没钉在屏幕中间）。
        // 兜底顺序：父节点 rect → 根 Canvas rect → 屏幕高 / scaleFactor，三级全是实测值，
        // 仍然不写死 DESIGN_HEIGHT；三级都拿不到才报错。
        var parentRt = _panel != null ? _panel.parent as RectTransform : null;
        float rootH = parentRt != null ? parentRt.rect.height : 0f;
        if (rootH <= 1f)
        {
            var anyCanvas = _panel != null ? _panel.GetComponentInParent<Canvas>() : null;
            if (anyCanvas != null)
            {
                var rootCanvas = anyCanvas.rootCanvas;   // BackpackPanel 自己挂着子 Canvas，必须取 rootCanvas
                var rootCanvasRt = rootCanvas.transform as RectTransform;
                if (rootCanvasRt != null) rootH = rootCanvasRt.rect.height;
                if (rootH <= 1f)
                {
                    float sf = rootCanvas.scaleFactor;
                    if (sf <= 0.0001f) sf = 1f;
                    rootH = Screen.height / sf;
                }
            }
        }
        if (rootH <= 1f)
        {
            Debug.LogError("[BattleEntryDraftPanel] 拿不到战斗 UI 根的逻辑高，背包弹窗无法固定屏幕中间");
        }
        else
        {
            float halfScreenH = rootH * 0.5f;
            for (int i = 0; i < _followers.Count; i++)
            {
                var f = _followers[i];
                if (f == null || f.Rt == null) continue;
                SetY(f.Rt, halfScreenH - f.Rt.anchorMin.y * panelH);
            }
        }

        // 抽奖容器：展开态原样留在预制体位置，收起态从基准沉 93（整组落到面板下方看不见）。
        // 底部收带量当前为 0，不为 0 时这里只为尺子一致跟着减（容器本身整组隐藏）。
        float draftY = _baseDraftY + Mathf.Lerp(DraftDeltaCollapsed, 0f, k) - _noDraftBottomCut;
        SetPivotLocalY(_draftRt, draftY, panelH);
    }

    /// <summary>
    /// 【2026-12-13 主人拍板「以预制体为准」】抓一次预制体当前的几何当两态基准 ——
    /// 面板高 / zhuangshi 本地 Y / DraftRoot 本地 Y。只抓一次：之后所有 ApplyPanelState
    /// 都从这组基准推，绝不把已写过的值当新基准（否则每帧叠一次就漂了）。
    /// </summary>
    void CaptureBase()
    {
        if (_baseCaptured) return;
        _baseCaptured = true;

        _basePanelH = _panel != null ? _panel.sizeDelta.y : 0f;
        if (_basePanelH <= 1f)
        {
            Debug.LogError("[BattleEntryDraftPanel] 面板预制体高度读不到（<=1），" +
                           "按 700 兜底；请检查 BackpackPanel 的 SizeDelta.y");
            _basePanelH = 700f;
        }

        _baseContentY = _contentRt != null ? PivotLocalY(_contentRt) : _basePanelH * 0.5f;
        _baseDraftY = _draftRt != null ? PivotLocalY(_draftRt) : -_basePanelH * 0.5f;

        Debug.Log($"[BattleEntryDraftPanel] 预制体基准 面板h={_basePanelH:F0}" +
                  $" zhuangshi本地Y={_baseContentY:F0} DraftRoot本地Y={_baseDraftY:F0}" +
                  $"（展开态原样使用，收起态 = 基准 + ({PanelDeltaCollapsed:F0}/{ContentDeltaCollapsed:F0}/{DraftDeltaCollapsed:F0})）");
    }

    // 【2026-11-11 主人拍板 A】原 `WorldLiftY = 0.85f` 与 `ApplyWorldLift(k)` 已整体删除。
    // 理由见 ApplyState 末尾注释：11-09 把 map 定死在展开位后，抬升的配平对象消失，
    // 只留下「unitRoot 抬高、玩家被 PlacePartyAt 钉回 GROUND_Y」的 0.85 错位。
    // 站立线真源恢复为唯一一条：UnitBase.GROUND_Y（= 预制体 unit.y）。

    static void SetY(RectTransform rt, float y)
    {
        if (rt == null) return;
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
    }

    /// <summary>
    /// 把节点 rt 的 <b>pivot</b> 摆到「<c>rt.parent</c> 的 rect 空间」的 <c>localY</c>（底边为 0）。
    /// <para>· 点锚点（<c>anchorMin.y == anchorMax.y</c>）：
    ///   <c>anchorRef = parent.rect.yMin + anchorMin.y × 父高</c>，pivot 本地 Y = <c>anchorRef + apos.y</c>
    ///   ⇒ <b><c>apos.y = localY - anchorRef</c></b>。
    ///   pivot 已经在 apos 的定义里了，<b>绝不能再加减 <c>pivot.y × 高</c></b> —— 2026-10-05 就是
    ///   多算了这一项，把 -250 写成 -200，抽奖按钮直接掉到面板外面（主人报「一个也没改」）。</para>
    /// <para>· 竖向拉伸锚点（<c>anchorMin.y != anchorMax.y</c>）：<c>anchoredPosition.y</c> 无效，
    ///   改成按差值整体推 <c>offsetMin/offsetMax</c>。</para>
    /// <remarks>⚠ 尺子恒为「节点自己的父级」。竖屏适配会把锚点重锚成贴底（实测 amin.y 0.5→0），
    /// 同一个 Pos Y 的含义就变了，所以只能先定本地落点、再按当时锚点反算。</remarks>
    /// </summary>
    static void SetPivotLocalY(RectTransform rt, float localY, float parentH = -1f)
    {
        if (rt == null) return;
        var parent = rt.parent as RectTransform;
        if (parent == null) return;

        if (!Mathf.Approximately(rt.anchorMin.y, rt.anchorMax.y))
        {
            // 拉伸锚点：整体平移差值（offsetMin/offsetMax 一起推，矩形才不会被拉变形）
            float d = localY - PivotLocalY(rt);
            rt.offsetMin = new Vector2(rt.offsetMin.x, rt.offsetMin.y + d);
            rt.offsetMax = new Vector2(rt.offsetMax.x, rt.offsetMax.y + d);
            return;
        }

        float h = parentH > 0f ? parentH : parent.rect.height;
        float anchorRef = parent.rect.yMin + rt.anchorMin.y * h;
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, localY - anchorRef);
    }

    /// <summary>rt 的 pivot 在「它自己父级 rect 空间」里的 Y（底边为 0），与 <see cref="SetPivotLocalY"/> 同一把尺子。</summary>
    static float PivotLocalY(RectTransform rt)
    {
        if (rt == null) return 0f;
        var parent = rt.parent as RectTransform;
        if (parent == null) return 0f;
        return parent.InverseTransformPoint(rt.position).y - parent.rect.yMin;
    }

    /// <summary>ease-out：起步快、末端平滑收住。</summary>
    static float EaseOut(float x)
    {
        float u = 1f - Mathf.Clamp01(x);
        return 1f - u * u;
    }

    static string Name(DraftCategory? c)
    {
        // 【2026-12-13 主人拍板「文字也一起改成装备」】随机按钮现在抽的就是装备（池里只剩装备），
        // 名字直接写「装备」，不再叫「普通」。
        if (!c.HasValue) return "装备";
        switch (c.Value)
        {
            case DraftCategory.Merc: return "佣兵";
            case DraftCategory.Equip: return "装备";
            case DraftCategory.Skill: return "技能";
            default: return "装备";
        }
    }

    // ============================================================
    // 小工具
    // ============================================================

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        var direct = root.Find(name);
        if (direct != null) return direct;
        for (int i = 0; i < root.childCount; i++)
        {
            var hit = FindDeep(root.GetChild(i), name);
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>
    /// 2026-10-04 主人拉的两态数值（改代码前先对着这组值核一遍）：
    ///   收起：面板 600 / zhuangshi 0 / DraftRoot PosY -400（本地 -100，藏在面板下）/ map 中心Y 250、scale 1.13
    ///   展开：面板 750 / zhuangshi 80 / DraftRoot PosY -250（本地 125）/ map 中心Y 350、scale 1
    ///   （map 的中心 Y = Inspector 的 Pos Y；拉伸锚点下看日志的 <c>mapPosY</c>，
    ///    <c>mapBottom / mapTop</c> 是离父级底/顶的距离，是另一把尺子，别拿来对 250/350）
    ///   （DraftRoot 的 -400 / -250 是 <b>Inspector 的 Pos Y</b>，锚点 0.5 —— 见常量处注释）
    /// 遮罩 zhezhao 不在本表内 —— 它归 BattleUI.TickBattleMask() 管（展开时由本类的
    /// <see cref="IsLotteryOpen"/> 通知它让开）。
    /// </summary>
    void LogState(string tag)
    {
        float draftLocal = _draftRt != null ? PivotLocalY(_draftRt) : -9999f;
        Debug.Log($"[BattleEntryDraftPanel] {tag} k={_animK:F2}" +
                  $" panelH={(_panel != null ? _panel.sizeDelta.y : -1f)}" +
                  $" contentY={(_contentRt != null ? _contentRt.anchoredPosition.y : -9999f)}" +
                  $" draftPosY={(_draftRt != null ? _draftRt.anchoredPosition.y : -9999f)}" +
                  $" draft本地Y={draftLocal:F0}" +
                  $" draftActive={(_draftRoot != null && _draftRoot.gameObject.activeSelf)}" +
                  $" mapBottom={(_mapRt != null ? _mapRt.offsetMin.y : -9999f)}" +
                  $" mapTop={(_mapRt != null ? -_mapRt.offsetMax.y : -9999f)}" +
                  $" mapPosY={(_mapRt != null ? _mapRt.anchoredPosition.y : -9999f)}" +
                  $" mapScale={(_mapRt != null ? _mapRt.localScale.x : -1f):F3}");
    }
}
