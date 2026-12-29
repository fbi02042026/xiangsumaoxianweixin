using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

// 冒险界面 partial —— 竖屏适配：主线列表瘦屏重排 + 左列模式按钮紧凑化（纯位移拆出，无逻辑改动）
public partial class AdventureUI
{
    // ────────────────────────────────────────────────────
    // 主线列表瘦屏拉伸（2026-10-23 主人「右边这个是个列表，手机高度拉长时右边也要相应拉长，
    // 不要跟下面的关卡信息有太大空隙」）
    //
    // 病根（prefab 实测）：主线 / 关卡 / 槽位全是 center 单点锚，槽位中心 root y = H/2 + 本地 y，
    //   瘦屏时整列随屏幕中心往下漂；而 DetailPanel 底端锚定沉底不动，
    //   列底与详情面板之间、列顶与标题栏之间的空隙随屏高越拉越大。
    // 治法（只重排不缩放，保持预制体排版节奏）：
    //   · TitleBar 上移 (H-设计高)/2 —— 钉住「距 RightContent 顶」的设计间距；
    //   · WorldMapBtn 下移 (H-设计高)/2 —— 钉回设计屏的绝对位置（与沉底 DetailPanel 间距不变）；
    //   · 槽位列 + 支线岛在「DetailPanel 顶 + 设计底间距 ~ TitleBar 底 - 设计顶间距」带内，
    //     按预制体 y 节奏等比插值重排（底槽贴面板、顶槽贴标题栏，中间保持原比例）；
    //   · 支线岛容器与关卡容器同锚同位 → 同一参考系，frac 沿主列跨度插值。
    // 幂等：全部从 CaptureAdventureBase 的预制体 base 解析，重复调用不累积；
    //       标准屏 / 关开关由 ApplyAdventureFit 的 restore 分支还原（含槽位/岛浮动基准）。
    // 注意：WorldMapBtn 的旧跟随逻辑 FitWorldMapBtnToMap 因 MapRoot 已不在预制体而长期 no-op，
    //       本方法接手它的纵向钉位；将来若 MapRoot 回归需二选一，别双写。
    // ────────────────────────────────────────────────────

    /// <summary>主线列表重排的缺失/异常只报一次（不影响幂等——重排本身始终从 base 重算）。</summary>
    bool _mainColumnStretchWarned;

    /// <summary>主列重排诊断只打一次（瘦屏槽位容量排查）。</summary>
    bool _mainColDiagLogged;

    void WarnMainColumnOnce(string reason)
    {
        if (_mainColumnStretchWarned) return;
        _mainColumnStretchWarned = true;
        Debug.LogError($"[AdventureFit] 主线列表瘦屏拉伸不生效：{reason}（缺真值不兜底）");
    }

    /// <summary>RightContent 顶边在 root 帧 y（bottom-origin；RC 垂直方向从无 fit 改动，base 即当前）。</summary>
    float ResolveRightTopY(RectTransform right, float H)
    {
        var rb = CaptureAdventureBase(right);
        return Mathf.Lerp(0f, H, rb.anchorMax.y) + rb.offsetMax.y;
    }

    /// <summary>
    /// 主线子节点的两个参考点在 root 帧 y（bottom-origin）：
    ///   anchorY = 节点锚点位置（其子节点 anchoredPosition 的参考点）；
    ///   pivotY  = 节点 pivot 参考点位置（= anchorY + anchoredPosition.y，即美术摆的「节点位置」）。
    /// 链：RightContent(base) → 主线(base) → 节点(base)；base 均为预制体原始值（主线子树无其它 fit 改动）。
    /// H 传当前逻辑高 / 设计高，分别得现在值 / 设计值。
    /// 节点须为垂直单点锚（anchorMin.y == anchorMax.y），否则返回 false（调用方 no-op，不静默错排）。
    /// </summary>
    bool TryResolveMainChildFrames(RectTransform right, RectTransform mainNode, RectTransform node,
                                   float H, out float anchorY, out float pivotY)
    {
        anchorY = 0f; pivotY = 0f;
        if (right == null || mainNode == null || node == null) return false;
        var rb = CaptureAdventureBase(right);
        var mb = CaptureAdventureBase(mainNode);
        var nb = CaptureAdventureBase(node);
        if (Mathf.Abs(nb.anchorMin.y - nb.anchorMax.y) > 1e-4f) return false;

        float rcMin = Mathf.Lerp(0f, H, rb.anchorMin.y) + rb.offsetMin.y;
        float rcMax = Mathf.Lerp(0f, H, rb.anchorMax.y) + rb.offsetMax.y;
        float mMin = Mathf.Lerp(rcMin, rcMax, mb.anchorMin.y) + mb.offsetMin.y;
        float mMax = Mathf.Lerp(rcMin, rcMax, mb.anchorMax.y) + mb.offsetMax.y;
        anchorY = Mathf.Lerp(mMin, mMax, nb.anchorMin.y);
        // 单点锚：offsetMin = anchoredPosition - pivot * sizeDelta → 反推 anchoredPosition.y
        float h = nb.offsetMax.y - nb.offsetMin.y;
        pivotY = anchorY + nb.offsetMin.y + nb.pivot.y * h;
        return true;
    }

    /// <summary>主线列表瘦屏重排总入口（ApplyAdventureFit 调，须在 FitAdventureDetailPanel 之后）。</summary>
    void FitMainColumnStretch(RectTransform right, RectTransform detail, float topShift = 0f)
    {
        // Transform.Find 返回 Transform（不是 RectTransform）→ as 转一次给帮手传参用
        var mainNode = right.Find(MainNodeName) as RectTransform;
        if (mainNode == null || detail == null) return;   // 缺主线时 EnsureChestNodes/EnsureBranchIslands 已报过

        // 绑定（幂等）：槽位 / 支线岛列表就绪（RefreshAll 已跑过，这里兜一次）
        EnsureChestNodes();
        EnsureBranchIslands();

        // 【2026-10-24】关卡容器被滑动列表包裹后搬到 主线/关卡Viewport/关卡：
        // 帧解析改用视口（中心=原关卡容器预制体帧中心，纵向按列占高/分辨率带撑出），槽位换算走内容实际中心（见 3.5）。
        var guankaFrame = mainNode.Find(ChestViewportName) as RectTransform;
        if (guankaFrame == null)
            guankaFrame = mainNode.Find("关卡") as RectTransform;   // 未包裹（异常路径）兜查
        var titleBar = mainNode.Find("TitleBar") as RectTransform;
        var wmBtn = mainNode.Find("WorldMapBtn") as RectTransform;
        var rootRt = right.parent as RectTransform;
        float H = rootRt != null && rootRt.rect.height > 0f ? rootRt.rect.height : GameConfig.DESIGN_HEIGHT;
        float designH = GameConfig.DESIGN_HEIGHT;

        // ── 1) TitleBar：钉「距 RC 顶」的设计间距（= 上移 (H-设计高)/2）──
        float rcTopNow = ResolveRightTopY(right, H);
        float rcTopDesign = ResolveRightTopY(right, designH);
        if (!TryResolveMainChildFrames(right, mainNode, titleBar, H, out _, out float tbPivotNow)
            || !TryResolveMainChildFrames(right, mainNode, titleBar, designH, out _, out float tbPivotDesign))
        {
            WarnMainColumnOnce("找不到 主线/TitleBar 或其锚型不是垂直单点锚");
            return;
        }
        // topShift（负 = 下移）= 资源条让位量：标题栏跟着让，带顶随之下移，带底（面板顶）不动
        float tbPivotTarget = rcTopNow - (rcTopDesign - tbPivotDesign) + topShift;
        float tbShift = tbPivotTarget - tbPivotNow;
        var tbBase = CaptureAdventureBase(titleBar);
        titleBar.offsetMin = new Vector2(tbBase.offsetMin.x, tbBase.offsetMin.y + tbShift);
        titleBar.offsetMax = new Vector2(tbBase.offsetMax.x, tbBase.offsetMax.y + tbShift);
        tbBase.applied = true;
        _adventureUiBase[titleBar.GetInstanceID()] = tbBase;

        // ── 2) WorldMapBtn：钉回设计屏绝对位置（= 下移 (H-设计高)/2；与沉底 DetailPanel 间距不变）──
        if (wmBtn != null
            && TryResolveMainChildFrames(right, mainNode, wmBtn, H, out _, out float wmPivotNow)
            && TryResolveMainChildFrames(right, mainNode, wmBtn, designH, out _, out float wmPivotDesign))
        {
            float wmShift = wmPivotDesign - wmPivotNow;   // 瘦屏为负 = 下移
            var wmBase = CaptureAdventureBase(wmBtn);
            wmBtn.offsetMin = new Vector2(wmBase.offsetMin.x, wmBase.offsetMin.y + wmShift);
            wmBtn.offsetMax = new Vector2(wmBase.offsetMax.x, wmBase.offsetMax.y + wmShift);
            wmBase.applied = true;
            _adventureUiBase[wmBtn.GetInstanceID()] = wmBase;
        }

        // ── 3) 槽位列 + 支线岛：带内按预制体节奏插值重排 ──
        var prefabPos = SlotPrefabBasePos;
        if (prefabPos == null || prefabPos.Count < 2)
        {
            WarnMainColumnOnce("主线槽位节点不足 2 个，无法定插值节奏");
            return;
        }
        if (!TryResolveMainChildFrames(right, mainNode, guankaFrame, H, out float gAnchorNow, out float gPivotNow)
            || !TryResolveMainChildFrames(right, mainNode, guankaFrame, designH, out _, out float gPivotDesign))
        {
            WarnMainColumnOnce("找不到 主线/关卡Viewport（原关卡容器帧）或其锚型不是垂直单点锚");
            return;
        }

        // DetailPanel 顶（fit 后，root 帧）——照 FitAdventureMapRootCentered 的现成口径（含整块缩放）。
        var detailBase = CaptureAdventureBase(detail);
        float detailTopNow = DetailVisualTopInParent(detail);
        // 设计屏的 DetailPanel 顶（base 解析；底端锚与屏高无关）
        float detailTopDesign = Mathf.Lerp(0f, designH, detailBase.anchorMax.y) + detailBase.offsetMax.y;

        // 设计口径间距（解析自 base，不硬编码）：底槽中心在面板顶上方多少、TitleBar 顶在顶槽中心上方多少。
        // 槽位 anchoredPosition 的参考点：包裹滑动列表后 = 内容矩形中心（比原容器 pivot 点低 ChestScrollRefShift），
        // 设计间距按原容器口径算 → prefabPos 减掉 ChestScrollRefShift 还原成「相对原 pivot」的值。
        float refShift = ChestScrollRefShift;
        float colBottomDesign = gPivotDesign + prefabPos[0].y - refShift;
        float colTopDesign = gPivotDesign + prefabPos[prefabPos.Count - 1].y - refShift;
        float bottomGap = colBottomDesign - detailTopDesign;
        float topGap = tbPivotDesign - colTopDesign;

        // 瘦屏目标带：底 = 面板顶(fit后) + 设计底间距；顶 = TitleBar(钉顶后)顶 - 设计顶间距
        float bandBottom = detailTopNow + bottomGap;
        float bandTop = (tbPivotNow + tbShift) - topGap;
        if (bandTop - bandBottom < 1f)
        {
            WarnMainColumnOnce($"重排带异常（bandBottom={bandBottom:F0} bandTop={bandTop:F0}）");
            return;
        }

        // 预制体节奏（平均槽间距）
        float spanPrefab = prefabPos[prefabPos.Count - 1].y - prefabPos[0].y;
        float rhythmPrefab = spanPrefab / (prefabPos.Count - 1);

        // 2026-10-23 主人「岛屿之间的间隔再大 50%」：节奏 ×1.5（见 MainSlotSpacingBoost）。
        // 上限压点按「可见带 5 关」算（2026-10-26 跨章连续列：列里常态 15 槽，只把可见 5 关排进带，
        // 多出的槽位向下溢出视口成滚动余量——若按 15 槽算节奏会把可见 5 关挤成密不透风）：
        // 带里装得下整章 5 关时无需更大间隔，间隔最多压回「5 关正好排满带」的值；
        // 带特别矮时最多压回预制体节奏，再矮的部分被详情面板挡住（窗口语义）。
        float rhythm = Mathf.Clamp((bandTop - bandBottom) / Mathf.Max(1, GameConfig.STAGES_PER_GRAND - 1),
                                   rhythmPrefab, rhythmPrefab * MainSlotSpacingBoost);

        // 窗口槽位拉满跨章数（2026-10-26 跨章连续列：15 槽铺 3 章，可见 5 关按带排，其余滚出来）
        int slotsBefore = _slotNodes.Count;
        int slotCount = EnsureSlotCount(MaxSlotCount);
        // 一次性诊断（真机把这条发回来即可核对节奏与带高）
        if (!_mainColDiagLogged)
        {
            _mainColDiagLogged = true;
            Debug.Log($"[AdventureFit] 主列重排诊断 H={H:F0} bandBottom={bandBottom:F0} bandTop={bandTop:F0} " +
                      $"rhythmPrefab={rhythmPrefab:F0} rhythm={rhythm:F0} slotCount={slotCount} prefab={prefabPos.Count}");
        }

        // 根帧槽位目标 y（顶槽贴 bandTop 往下铺；先算根帧，再按内容实际中心换算本地 y）
        var ysRoot = new List<float>(slotCount);
        for (int i = 0; i < slotCount; i++)
            ysRoot.Add(bandTop - (slotCount - 1 - i) * rhythm);

        // ── 3.5) 关卡Viewport 按分辨率拉伸 + 滑动内容高度自适应
        // 【2026-10-24 主人拍板「滑动列表显示区域太小，要根据分辨率进行拉伸」】
        // 视口顶边钉 TitleBar（保持设计间距，随钉顶平移）、底边钉 DetailPanel 顶（保持设计间距）；
        // 内容高度 = max(视口高, 列占高)（列超出视口的部分才滚得动）；
        // 槽位换算直接用内容实际中心（视口顶 − 内容高/2，内容顶边恒钉视口顶），不依赖 refShift 恒等式。
        // 幂等：base 恒为原值，rt 每次从 base + 本轮参考值重算；标准屏/关开关由 ApplyAdventureFit 顶部还原。
        var vpBase = CaptureAdventureBase(guankaFrame);
        float vpPivotY = vpBase.pivot.y;
        float vpH0 = vpBase.offsetMax.y - vpBase.offsetMin.y;
        float vpTopDesign = gPivotDesign + (1f - vpPivotY) * vpH0;
        float vpBotDesign = gPivotDesign - vpPivotY * vpH0;
        float vpTopTarget = (tbPivotNow + tbShift) - (tbPivotDesign - vpTopDesign);
        float vpBotTarget = detailTopNow + (vpBotDesign - detailTopDesign);
        float vpHNew = vpTopTarget - vpBotTarget;
        float vpTopUsed, vpHUsed;
        if (Mathf.Abs(vpPivotY - 0.5f) > 0.01f)
        {
            WarnMainColumnOnce($"关卡Viewport pivot.y={vpPivotY:F2} 非 0.5，放弃拉伸（槽位换算按中心锚推导）");
            vpTopUsed = gPivotNow + (1f - vpPivotY) * vpH0;
            vpHUsed = vpH0;
        }
        else if (vpHNew < 1f)
        {
            WarnMainColumnOnce($"视口拉伸异常（bottom={vpBotTarget:F0} top={vpTopTarget:F0}），保持原视口");
            vpTopUsed = gPivotNow + (1f - vpPivotY) * vpH0;
            vpHUsed = vpH0;
        }
        else
        {
            guankaFrame.offsetMin = new Vector2(vpBase.offsetMin.x, vpBotTarget - gAnchorNow);
            guankaFrame.offsetMax = new Vector2(vpBase.offsetMax.x, vpTopTarget - gAnchorNow);
            vpBase.applied = true;
            _adventureUiBase[guankaFrame.GetInstanceID()] = vpBase;
            vpTopUsed = vpTopTarget;
            vpHUsed = vpHNew;
        }

        // 滑动内容高度自适应：max(视口高, 列占高+上下半格余量)，拉伸锚下 sizeDelta.y = 高度 − 视口高
        float spanRoot = ysRoot[ysRoot.Count - 1] - ysRoot[0] + 180f;   // 90=单格视觉半径（SlotColumnSpan 同口径）
        float contentH = Mathf.Max(vpHUsed, spanRoot);
        var contentRt = _chestScroll != null ? _chestScroll.content : null;
        if (contentRt != null)
            contentRt.sizeDelta = new Vector2(contentRt.sizeDelta.x, contentH - vpHUsed);

        // 内容实际中心（root 帧）= 视口顶 − 内容高/2（内容顶边恒钉视口顶）
        float contentCenterY = vpTopUsed - contentH * 0.5f;
        var ys = new List<float>(slotCount);
        for (int i = 0; i < slotCount; i++)
            ys.Add(ysRoot[i] - contentCenterY);
        ApplySlotColumnStretchY(ys);
        // 槽位增补后内容窗口变了（2026-10-26 跨章列常态一次增补 11 槽）：立刻刷新把各关三态铺上。
        // 放在 ApplySlotColumnStretchY 之后——此时基准/内容高已定稿，刷新里算的滚动余量与定位不会被再覆盖。
        if (slotCount != slotsBefore)
            RefreshChestNodes();
        // 基准/内容高重写后滚动余量变了：把当前关重新滚进视口（无标识或内容不比视口高时内部 no-op）
        ScrollChestToCurrent(_markerCurrentSlot);

        // ── 3.6) 无限页关卡列与主线同带重排【2026-11-08 主人拍板「无限的列表偏上了 要和关卡一样位置的」；
        //          同日 16:0x 起改为 5 个岛，与主线可见 5 关同位，排行榜靠右不挡中间的岛】
        // 无限/关卡 与 主线/关卡 同构（1-1..1-4 同名同基准），主线列瘦屏被拉进带内后无限列还在预制体位 → 位置对不齐。
        // 修 = 无限/TitleBar 随主线同一 tbShift 钉顶；无限槽位按序号对齐主线可见带的根帧位
        // （5 槽铺 bandTop … bandTop-4r，顶槽与主线顶关同位；补槽由 RefreshRiftPage.EnsureRiftSlotCount 负责）。x 不动。
        // 幂等：槽位基准首触记录、目标每次从 bandTop/rhythm 现算；标准屏/关开关由 RestoreRiftColumnFit 还原。
        var endlessNode = right.Find(EndlessNodeName) as RectTransform;
        if (endlessNode != null)
        {
            var riftTitle = endlessNode.Find("TitleBar") as RectTransform;
            if (riftTitle != null)
            {
                var rtb = CaptureAdventureBase(riftTitle);
                riftTitle.offsetMin = new Vector2(rtb.offsetMin.x, rtb.offsetMin.y + tbShift);
                riftTitle.offsetMax = new Vector2(rtb.offsetMax.x, rtb.offsetMax.y + tbShift);
                rtb.applied = true;
                _adventureUiBase[riftTitle.GetInstanceID()] = rtb;
            }
            var riftGuanKa = endlessNode.Find("关卡") as RectTransform;
            if (riftGuanKa != null)
            {
                // 【2026-11-08 修「无限列表偏上、与关卡列不对齐」】补槽必须发生在本次同带重排之前：
                // 主线模式进页时 RefreshAll 不跑 RefreshRiftPage，预制体只有 4 槽 → 本段只排了 4 槽；
                // 等切到无限标签，RefreshRiftPage 才克隆第 5 槽，按「顶槽 + 当前节奏」往上堆，
                // 绕过了重排 → 顶牌顶进 TitleBar、整列往上偏。EnsureRiftSlotCount 幂等，
                // 在这里补一次即可让 Fit 一次把 5 张牌全排进主线同带；切页时那边发现已够 5 槽直接 return。
                EnsureRiftSlotCount(riftGuanKa, GameConfig.STAGES_PER_GRAND);
                if (TryResolveMainChildFrames(right, endlessNode, riftGuanKa, H, out _, out float eCenterNow))
                {
                    var riftSlots = CollectNumberedSlots(riftGuanKa);
                    EnsureRiftSlotBase(riftSlots);
                    // 5 槽与主线可见 5 关同位：bandTop, bandTop-r … bandTop-4r。
                    // 老 4 槽的 y 与改前逐项相同（bandTop-4r … bandTop-r），只多出最上面一档 bandTop，
                    // 底槽不动 → 出生点头像箭头零位移；排行榜与顶槽齐平靠右，不再压岛也不撞 TitleBar。
                    int n = Mathf.Min(riftSlots.Count, GameConfig.STAGES_PER_GRAND);
                    for (int i = 0; i < n; i++)
                    {
                        var srt = riftSlots[i];
                        float bandYRoot = bandTop - (n - 1 - i) * rhythm;
                        float targetY = bandYRoot - eCenterNow;   // 槽位中心锚：根帧目标 − 容器中心
                        var p = srt.anchoredPosition;
                        if (!Mathf.Approximately(p.y, targetY))
                            srt.anchoredPosition = new Vector2(p.x, targetY);
                    }
                }
            }
        }

        // 岛屿 x 一律用预制体数值（2026-10-23 晚主人「直接用我的预制体的数值吧」：
        // ×3 错位放大已删——放大后左右不均且首尾槽没动，主人不要）。

        // 支线岛不参与瘦屏重排（2026-10-23 主人拍板：按示例摆位，间距不变），
        // 若此前被拉伸过（旧版本改动）这里复位一次。
        RestoreBranchIslandBaseY();

        // 槽位挪完位重铺岛屿连接点（2026-10-23 主人「岛屿之间加上点连接起来」）
        RebuildSlotConnectors();
    }

    // ────────────────────────────────────────────────────
    // 左列模式按钮紧凑化（2026-10-23 晚主人「直接用我的预制体的数值」）：
    // 病根不是适配代码（被冤枉半天）——主人把 5 钮调成 95 等距（0/-95/-190/-285/-380），
    // 但隐藏的每日副本/BOSS挑战占住 1/3 号位，可见的 0/2/4 号中心距 = 190，视觉上「还是分的开」。
    // 治法：瘦屏下把可见钮按主人节奏（全钮平均间距）自顶钮往下紧凑排——首钮钉预制体位，
    // 第 2/3 颗填进隐藏钮的槽位（= 0 / -95 / -190）。标准屏 / 关开关走 RestoreAdventureSidebarEven 还原。
    // ────────────────────────────────────────────────────

    /// <summary>紧凑化处理过的模式按钮（还原用）。</summary>
    readonly List<RectTransform> _sidebarEvenBtns = new List<RectTransform>();

    /// <summary>
    /// 左列模式按钮紧凑化——【2026-10-27 晚重新启用（主人「左边的间隔大了」）】。
    /// 之前禁用的原因（标签消失）事后查明真凶是 FitAdventureTopBelowResourceStrip 的 +688 位移，
    /// 不是本方法；TopShift 已关（EnableTopShiftBelowStrip=false）后间隔问题重新露出
    /// （隐藏的每日/BOSS 占住 1/3 号位，可见 0/2/4 号中心距 190）→ 恢复紧凑排，实现与 cd6809b7^ 一致。
    /// 【2026-11-01 起标准 9:16 屏也排】（主人「左边的标签又拉开空隙了」，见 ApplyAdventureFit 还原分支）；
    /// 本方法本身无瘦屏依赖，rect 未就绪时内部 no-op。
    /// </summary>
    void FitSidebarEvenSpacing()
    {
        var left = transform.Find("LeftSidebar");
        var rootRt = transform as RectTransform;
        if (left == null || rootRt == null || rootRt.rect.height <= 0f) return;
        float H = rootRt.rect.height;
        _sidebarEvenBtns.Clear();

        // 全部 ModeBtn（含隐藏的）预制体中心 y（bottom-origin root 帧）→ 全钮平均间距 = 主人节奏
        var lb = CaptureAdventureBase(left as RectTransform);
        float lsMin = Mathf.Lerp(0f, H, lb.anchorMin.y) + lb.offsetMin.y;
        float lsMax = Mathf.Lerp(0f, H, lb.anchorMax.y) + lb.offsetMax.y;
        var allY = new List<float>();
        var visible = new List<(RectTransform rt, float y)>();
        for (int i = 0; i < left.childCount; i++)
        {
            var c = left.GetChild(i) as RectTransform;
            if (c == null || !c.name.StartsWith("ModeBtn_", StringComparison.Ordinal)) continue;
            var b = CaptureAdventureBase(c);
            if (Mathf.Abs(b.anchorMin.y - b.anchorMax.y) > 1e-4f) continue;   // 非垂直单点锚不动，防错排
            float anchorY = Mathf.Lerp(lsMin, lsMax, b.anchorMin.y);
            float h = b.offsetMax.y - b.offsetMin.y;
            float centerY = anchorY + b.offsetMin.y + b.pivot.y * h;
            allY.Add(centerY);
            if (c.gameObject.activeInHierarchy) visible.Add((c, centerY));
        }
        if (visible.Count < 2 || allY.Count < 2) return;
        allY.Sort();
        float step = (allY[allY.Count - 1] - allY[0]) / (allY.Count - 1);
        visible.Sort((a, b) => b.y.CompareTo(a.y));   // 屏幕高 → 低

        // 首钮（主线冒险）钉在预制体位，其余往下按主人节奏填隐藏钮的空位
        for (int k = 0; k < visible.Count; k++)
        {
            var rt = visible[k].rt;
            _sidebarEvenBtns.Add(rt);
            float target = visible[0].y - k * step;
            float delta = target - visible[k].y;
            if (Mathf.Abs(delta) < 0.5f) continue;
            var b = CaptureAdventureBase(rt);
            rt.offsetMin = new Vector2(b.offsetMin.x, b.offsetMin.y + delta);
            rt.offsetMax = new Vector2(b.offsetMax.x, b.offsetMax.y + delta);
            b.applied = true;
            _adventureUiBase[rt.GetInstanceID()] = b;
        }
    }

    /// <summary>左列紧凑化回退：把处理过的按钮还原到预制体位（没处理过则 no-op）。</summary>
    void RestoreAdventureSidebarEven()
    {
        for (int i = 0; i < _sidebarEvenBtns.Count; i++)
        {
            if (_sidebarEvenBtns[i] != null) RestoreAdventureBase(_sidebarEvenBtns[i]);
        }
        _sidebarEvenBtns.Clear();
    }
}
