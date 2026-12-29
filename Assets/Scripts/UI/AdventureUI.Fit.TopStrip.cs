using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

// 冒险界面 partial —— 竖屏适配：顶部资源条让位下移（纯位移拆出，无逻辑改动）
public partial class AdventureUI
{
    // ────────────────────────────────────────────────────
    // 顶部让位资源条（2026-10-26 主人「冒险界面的资源条没有适配」）：
    // 病根：共享资源条（GuildHall 的 TopBar）挂 SafeAreaFitter.Offset，整条下移
    // TotalTopInsetUnits（安全区顶 + 微信胶囊预留 + 固定呼吸量）；冒险页顶部的
    // 「主线冒险」横幅（Top）与左列模式按钮容器（LeftSidebar）还是预制体贴顶位。
    // 治法：算出资源条本帧避让总量 dodge，顶部几块同步下移同一距离 —— 预制体手调节奏保持，
    // 任何刘海机型都不会出现「资源条下去了、页面顶还吊在原位」。位移口径 = SafeAreaFitter
    // 的 TotalTopInsetUnits，不量世界坐标（10-26 量世界坐标会把藏在条底透明区的横幅再推 ~140，
    // 10-27 +688 抬出屏顶事故也源于这条路）。
    // 【2026-11-02 改口径（主人「冒险界面右侧的正式关卡有点偏下，1-1 的岛被下面的信息框挡住了」）】
    // 旧口径把「主线/无限/活动副本整列」一起下移，可主列在此之前已被 FitMainColumnStretch 排进
    // 「标题栏 ~ 详情面板」带内，带底（= 面板顶）没跟着让位 → 整列再压下去 dodge，列底越过面板顶，
    // 滚到最底那格（1-1）就被盖住。现改为：
    //   · Top / LeftSidebar / 活动副本横条：仍整体下移（都在面板上方，不碰关卡列）；
    //   · 主线 / 无限的关卡列：不再整体下移。瘦屏由 FitMainColumnStretch 把 shift 吃进带顶
    //     （带底贴面板顶不动，列底不再侵入）；标准屏只下移 TitleBar，槽位保持预制体位。
    // 幂等：全部从 CaptureAdventureBase 的 base 重算，不累积；一键回退见 EnableTopShiftBelowStrip。
    // ────────────────────────────────────────────────────

    /// <summary>【2026-11-01 退役】旧口径「对齐到资源条底+此间距」已改为同步下移，常量保留防外部引用。</summary>
    const float TopStripGapUnits = 16f;

    /// <summary>顶部让位位移总开关（2026-10-27 紧急回退 → 2026-11-01 重开；口径见上方注释）。</summary>
    public static bool EnableTopShiftBelowStrip = true;

    /// <summary>本帧顶部让位量（负 = 下移；无资源条 / 关开关 / 取值异常 = 0）。</summary>
    float _topStripShift;
    /// <summary>本帧是否已求解过让位量（主列重排与顶部两块共用同一个数，不重复量）。</summary>
    bool _topStripShiftResolved;

    /// <summary>
    /// 顶部让位量求解：返回负值 = 整体下移的距离（0 = 不让位）。
    /// 资源条真源 TownSharedChrome.CachedTopBar（顶条实际显隐/避让用的同一节点），深找只作回退
    ///（深搜可能命中别页内层同名 "TopBar"，量出位置换算进页根会落在顶边上方 685）。
    /// </summary>
    float ResolveTopStripShift()
    {
        if (_topStripShiftResolved) return _topStripShift;
        _topStripShiftResolved = true;
        _topStripShift = 0f;
        if (!EnableTopShiftBelowStrip) return 0f;

        Transform strip = TownSharedChrome.CachedTopBar;
        if (strip == null || !strip.gameObject.activeInHierarchy)
        {
            if (GuildHallUI.Instance != null)
                strip = FindDeepChild(GuildHallUI.Instance.transform, "TopBar");
            if (strip == null)
                strip = FindDeepChild(transform, "TopBar") ?? FindDeepChild(transform, "SharedResourceBar");
        }
        var stripRt = strip as RectTransform;
        if (stripRt == null) return 0f;

        float dodge = SafeAreaFitter.TotalTopInsetUnits(stripRt);
        // 护栏：避让总量正常 ≤ 屏高 ~8%（刘海 + 胶囊 + 呼吸）；量出异常（找错节点 / scaleFactor 失真）不动页面。
        if (dodge > 300f)
        {
            Debug.LogError($"[AdventureFit] 让位量到异常避让量 {dodge:F0}（>300，疑似找错 TopBar），本次不让位。");
            return 0f;
        }
        _topStripShift = -dodge;
        return _topStripShift;
    }

    void FitAdventureTopBelowResourceStrip(RectTransform rootRt)
    {
        if (rootRt == null || rootRt.rect.height <= 0f) return;

        var topBanner = transform.Find("Top") as RectTransform;
        var sidebar = transform.Find("LeftSidebar") as RectTransform;
        var rc = transform.Find("RightContent") as RectTransform;
        var mainNode = rc != null ? rc.Find(MainNodeName) as RectTransform : null;
        var endlessNode = rc != null ? rc.Find(EndlessNodeName) as RectTransform : null;
        var activityNode = rc != null ? rc.Find(ActivityNodeName) as RectTransform : null;
        var titleBar = mainNode != null ? mainNode.Find("TitleBar") as RectTransform : null;
        var riftTitle = endlessNode != null ? endlessNode.Find("TitleBar") as RectTransform : null;

        // 一键回退：还原本段写过的偏移（未处理过 = no-op），整页回预制体位。
        if (!EnableTopShiftBelowStrip)
        {
            if (topBanner != null) RestoreAdventureBase(topBanner);
            if (sidebar != null) RestoreAdventureBase(sidebar);
            if (mainNode != null) RestoreAdventureBase(mainNode);
            if (endlessNode != null) RestoreAdventureBase(endlessNode);
            if (activityNode != null) RestoreAdventureBase(activityNode);
            if (titleBar != null) RestoreAdventureBase(titleBar);
            if (riftTitle != null) RestoreAdventureBase(riftTitle);
            return;
        }

        float shift = ResolveTopStripShift();

        ApplyTopNodeShift(topBanner, shift);
        ApplyTopNodeShift(sidebar, shift);
        // 活动副本横条在右列最上方，不在关卡列里，整体下移安全（不碰详情面板）。
        ApplyTopNodeShift(activityNode, shift);

        // 瘦屏：标题栏的让位已由 FitMainColumnStretch 算进 tbShift（带顶 / 视口顶一起走），
        // 这里再写一次会把它覆盖回去 → 只在标准屏（不跑主列重排）补这一手。
        if (!UiLayoutStretch.IsThinnerScreen())
        {
            ApplyTopNodeShift(titleBar, shift);
            ApplyTopNodeShift(riftTitle, shift);
        }
    }

    /// <summary>顶部块整体平移 shift（负 = 下移），offset 从 base 重算保证幂等。null 安全。</summary>
    void ApplyTopNodeShift(RectTransform rt, float shift)
    {
        if (rt == null) return;
        var b = CaptureAdventureBase(rt);
        rt.offsetMin = new Vector2(b.offsetMin.x, b.offsetMin.y + shift);
        rt.offsetMax = new Vector2(b.offsetMax.x, b.offsetMax.y + shift);
        b.applied = true;
        _adventureUiBase[rt.GetInstanceID()] = b;
    }
}
