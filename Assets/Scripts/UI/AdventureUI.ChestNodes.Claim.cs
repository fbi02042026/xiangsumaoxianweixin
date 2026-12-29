using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// 冒险界面 partial —— 主线宝箱节点：领奖弹窗消费与领取/揭示动效（纯位移拆出，无逻辑改动）
public partial class AdventureUI
{
    // ────────────────────────────────────────────────────
    // 「获得奖励」弹窗消费（2026-10-22 新增；2026-10-24 主人拍板改造：
    //   进页不再自动弹，改为玩家点击宝箱时按关取用 AdventureRewardNotice.Take；
    //   Boss 关（金箱）首通 +3 钻并入同一张弹窗一起发）
    // ────────────────────────────────────────────────────

    /// <summary>
    /// 按单关掉落构建「获得奖励」条目（口径与旧进页自动弹一致：金币 ≥2 才上格、
    /// 天赋石/强化材料、装备逐件列）；bossDiamond=true 追加「钻石 ×3」一条。
    /// </summary>
    List<RewardPopupUI.Entry> BuildChestRewardEntries(AdventureRewardNotice.StageClear n, bool bossDiamond)
    {
        var entries = new List<RewardPopupUI.Entry>();
        if (n != null)
        {
            // 金币 ≥2 才上格（与结算同口径：1 个金币视为没获得）
            if (n.gold >= 2)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_gold"), $"金币 ×{n.gold}"));
            if (n.talent > 0)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_talent_stone"), $"天赋石 ×{n.talent}"));
            if (n.mats > 0)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_decompose_mat"), $"强化材料 ×{n.mats}"));
            // 【2026-12-27 主人拍板「装备和道具只有通关后掉落，在获得奖励界面显示」】本关洗练石（按稀有档展示）
            if (n.enchantStones > 0)
            {
                var stoneEntry = new RewardPopupUI.Entry(CommonIconSprites.Load("icon_weapon_enhance"), $"洗练石 ×{n.enchantStones}");
                stoneEntry.nameColor = RarityPalette.Get(Rarity.Rare);
                entries.Add(stoneEntry);
            }
            for (int i = 0; i < n.equips.Count; i++)
            {
                var g = n.equips[i];
                if (g == null) continue;
                entries.Add(new RewardPopupUI.Entry(
                    g.icon,
                    string.IsNullOrEmpty(g.name) ? "装备 ×1" : $"{g.name} ×1"));
            }
        }
        // 首通钻只有 Boss 关给（2026-10-24 主人拍板：每关首通 +3 钻口径废除，并入 Boss 金箱弹窗）
        if (bossDiamond)
            entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_diamond_blue"), $"钻石 ×{ChestClaimDiamond}"));
        return entries;
    }

    // ────────────────────────────────────────────────────
    // 宝箱领取 lifecycle（2026-10-23 主人拍板：通关未领=开启图可点；领取完变灰停一拍→下移消失、
    // 上面槽位补位滑动；轮到新当前关=从小到大开启）
    // ────────────────────────────────────────────────────

    /// <summary>进页清残留领取/揭示动画标志（页面 SetActive(false) 会杀协程，标志不清刷新会永远早退）。ShowPage 调。</summary>
    public void ClearStaleClaimAnim()
    {
        _claimRoutine = null;
        _openRevealRoutine = null;
        _revealPlayedThisVisit = false;
        _claimStartedAt = -1f;    // 【2026-10-26】看门狗时间戳一并复位
        _revealStartedAt = -1f;
    }

    /// <summary>槽位节奏（相邻基准间距）：Fit 拉伸后取当前基准间距，否则取预制体间距。</summary>
    float SlotRhythm()
    {
        if (_slotFloatBasePos.Count >= 2) return Mathf.Abs(_slotFloatBasePos[1].y - _slotFloatBasePos[0].y);
        if (_slotPrefabBasePos.Count >= 2) return Mathf.Abs(_slotPrefabBasePos[1].y - _slotPrefabBasePos[0].y);
        return 146f;
    }

    /// <summary>
    /// 开/关某槽宝箱的点击领奖（Button；on 只管挂/摘点击，射线恒开）。
    /// 【2026-10-26 修「列表手动滑不了」】点领奖废除后宝箱图是列表里唯一的射线面，
    /// 射线一关 ScrollRect 就收不到拖动事件 → 列表滑不动。故射线常开：
    /// 拖动事件向上冒泡给 ScrollRect 正常滚列表；点击无 Button 监听无效果，也不挡翻章（翻章手势不在本列表内）。
    /// </summary>
    void SetChestClaimable(int slot, bool on)
    {
        if (slot < 0 || slot >= _slotChestImgs.Count) return;
        var chestImg = _slotChestImgs[slot];
        if (chestImg == null) return;
        chestImg.raycastTarget = true;   // 恒开：列表拖动滚动的唯一射线面（见上注释）
        var btn = chestImg.GetComponent<Button>();
        if (on)
        {
            if (btn == null)
            {
                btn = chestImg.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;   // 灰/亮全由刷新控制
            }
            btn.onClick.RemoveAllListeners();
            int captured = slot;   // 按值捕获槽位号
            btn.onClick.AddListener(() => OnClickChestClaim(captured));
        }
        else if (btn != null)
        {
            btn.onClick.RemoveAllListeners();
        }
    }

    /// <summary>
    /// 点宝箱领奖（2026-10-24 主人拍板改造）：
    /// · 该关有待领掉落（AdventureRewardNotice.Take）→ 弹「获得奖励」弹窗（单关内容）；
    /// · Boss 关（金箱）首通 +3 钻并入同一张弹窗一起发；普通关不再发钻；
    /// · 发放后标记已领（防重复发奖）→ 变灰停一拍 → 下滑淡出消失（补位滑动）。
    /// </summary>
    void OnClickChestClaim(int slot)
    {
        // 【2026-10-26 修「点宝箱无反应」】每个早退分支都落一行原因日志，报问题时一眼定位卡在哪
        if (_claimRoutine != null || _openRevealRoutine != null)
        {
            Debug.Log($"[AdventureUI][宝箱] 点击忽略：动效占用中（领取退场={_claimRoutine != null}，开启揭示={_openRevealRoutine != null}，槽{slot}）");
            return;
        }
        if (slot < 0 || slot >= _slotStage.Count || _slotStage[slot] <= 0)
        {
            Debug.LogWarning($"[AdventureUI][宝箱] 点击忽略：槽位上没有关卡（槽{slot}，stage={(slot >= 0 && slot < _slotStage.Count ? _slotStage[slot] : -1)}）");
            return;
        }
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogWarning("[AdventureUI][宝箱] 点击忽略：存档未就绪");
            return;
        }
        // 【2026-10-26 跨章连续列】按「槽位自己的章」取关，不再全列当 _selectedChapter
        int slotCh = slot < _slotChapter.Count ? _slotChapter[slot] : -1;
        if (slotCh <= 0)
        {
            Debug.LogWarning($"[AdventureUI][宝箱] 点击忽略：槽位章号异常（槽{slot}，chapter={slotCh}）");
            return;
        }
        int stage1 = _slotStage[slot];   // 1 起关号
        // 【2026-10-29 修「1-1 未通 1-2 已标领取后」】精确判单关，不再用最大通关号推断
        //（该点击路径当前射线已关、属领取制退役代码，口径仍修一致防将来复用复发）。
        bool cleared = data.HasStageClearedAtDiff(slotCh, stage1 - 1, _selectedDiff);
        if (!cleared || data.IsChestClaimed(slotCh, stage1 - 1))
        {
            Debug.LogWarning($"[AdventureUI][宝箱] 点击忽略：章{slotCh} 关{stage1} 未通关或已领（已领={data.IsChestClaimed(slotCh, stage1 - 1)}）");
            return;
        }
        Debug.Log($"[AdventureUI][宝箱] 领取：章{slotCh} 关{stage1}（槽{slot}）");

        if (!data.MarkChestClaimed(slotCh, stage1 - 1)) return;   // 防重复发奖
        // 先标记再取/发：保证只发一次；Take 返回 null = 该关没有记录（重复通关补领），不弹窗直接退场
        var notice = AdventureRewardNotice.Take(slotCh, stage1 - 1);
        // 【路线 B】Boss 箱 = 关5小boss / 关10大boss（真源 BossKindOfStage）
        bool isBossChest = ActProgressionDefs.BossKindOfStage(stage1 - 1) != 0;
        var entries = BuildChestRewardEntries(notice, bossDiamond: isBossChest);
        if (isBossChest)
        {
            // 【2026-12-28 主人拍板「不用弹两个」】钻石已在下方 entries 里展示，静默入账避免 toast 与弹窗重叠
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, ChestClaimDiamond, save: false, notify: false);
        }
        if (entries.Count > 0)
        {
            // 【2026-10-31 结算双倍】有本关金币可翻时，弹窗上多一颗「看广告 · 金币×2」
            //（每日 3 次，走 SettleDoubleAd；不满足条件就退回原弹窗，界面零变化）。
            long doubleGold = notice != null ? notice.gold : 0;
            if (SettleDoubleAd.CanOffer(doubleGold))
                RewardPopupUI.Show(entries, onResult => SettleDoubleAd.Request(doubleGold, onResult));
            else
                RewardPopupUI.Show(entries);
        }
        SaveSystem.Instance?.Save();

        _claimRoutine = StartCoroutine(ChestClaimExitAnim(slot));
        _claimStartedAt = Time.unscaledTime;
    }

    /// <summary>
    /// 领取退场两段式：先变灰停一拍（看得清「已领取」）→ 自己下滑淡出 + 上面槽位重排补位滑动
    /// → 收尾全量刷新（新内容铺进空槽、边沿淡出/徽章/浮动槽位重算）。
    /// </summary>
    System.Collections.IEnumerator ChestClaimExitAnim(int slot)
    {
        var rt = _slotNodes[slot];
        var chestImg = slot < _slotChestImgs.Count ? _slotChestImgs[slot] : null;
        var cg = rt != null ? rt.GetComponent<CanvasGroup>() : null;
        float alpha0 = cg != null ? cg.alpha : 1f;

        // 段一：变灰停一拍（原地不动，点击关掉）
        SetChestClaimable(slot, false);
        if (chestImg != null) chestImg.color = ChestClearedTint;
        yield return new WaitForSecondsRealtime(BranchGrayHoldDur);

        // 段二：自己下滑淡出（改浮动基准走 Update，不硬写 anchoredPosition 不打架）；
        // 同时上面槽位重排（内容下移一档 + 滑动偏移）
        var data = SaveSystem.Instance?.Data;
        RebuildSlotContents(slot, data);
        float exitFrom = slot < _slotFloatBasePos.Count ? _slotFloatBasePos[slot].y : 0f;
        float t = 0f;
        while (t < BranchExitDur && rt != null)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / BranchExitDur);
            float e = k * k;   // 越走越快，像被收走
            if (slot < _slotFloatBasePos.Count)
            {
                var fb = _slotFloatBasePos[slot];
                fb.y = exitFrom - BranchExitSlide * e;
                _slotFloatBasePos[slot] = fb;
            }
            if (cg != null) cg.alpha = alpha0 * (1f - e);
            yield return null;
        }
        if (rt != null) rt.gameObject.SetActive(false);
        if (cg != null) cg.alpha = 1f;
        if (slot < _slotFloatBasePos.Count)   // 基准复位（Fit/还原不受退场残影影响）
        {
            var fb = _slotFloatBasePos[slot];
            fb.y = exitFrom;
            _slotFloatBasePos[slot] = fb;
        }

        _claimRoutine = null;
        _claimStartedAt = -1f;
        RefreshChestNodes();
    }

    /// <summary>
    /// 刚通关那格宝箱的「关闭→开启」揭示（2026-10-24 主人拍板）：
    /// 关闭图 → 左右快速晃 + 慢慢缩小（约 2 秒）→ 猛地放大（过冲）峰值切开启图 → 回基准大小
    /// → 收尾才开射线可点领奖。只动「宝箱」子图 scale/rotation/sprite，不碰槽位根
    /// （槽位根由 Update 浮动系统每帧驱动，动根必打架）。玩家切章则协程立即还原退出。
    /// </summary>
    System.Collections.IEnumerator ChestOpenRevealAnim(int slot)
    {
        _revealChapter = _selectedChapter;
        var chestImg = slot >= 0 && slot < _slotChestImgs.Count ? _slotChestImgs[slot] : null;
        var rt = slot >= 0 && slot < _slotNodes.Count ? _slotNodes[slot] : null;
        if (chestImg == null || rt == null)
        {
            _openRevealRoutine = null;
            yield break;
        }
        var tr = chestImg.transform;
        int stage1 = slot < _slotStage.Count ? _slotStage[slot] : -1;
        int chSlot = slot < _slotChapter.Count ? _slotChapter[slot] : -1;
        string[] paths = stage1 > 0 && chSlot > 0 ? ChestPathsForStage(chSlot, stage1) : null;
        var closedSp = paths != null ? LoadChestSprite(paths[ChestStateClosed]) : null;
        var openSp = paths != null ? LoadChestSprite(paths[ChestStateOpen]) : null;
        if (closedSp == null || openSp == null)
        {
            // 素材缺失要被看见（不兜底，铁律 15）：LogError 后按开启图定场，可点交还玩家
            Debug.LogError($"[AdventureUI] 宝箱开启动效素材缺失：{paths?[ChestStateClosed]} / {paths?[ChestStateOpen]}");
            if (openSp != null) chestImg.sprite = openSp;
            SetChestClaimable(slot, true);
            _openRevealRoutine = null;
            yield break;
        }

        // 基准缓存（宝箱子图自身，动画结束/被打断全还原）
        Vector3 baseScale = tr.localScale;
        Quaternion baseRot = tr.localRotation;
        SetChestClaimable(slot, false);   // 动效全程不可点
        chestImg.sprite = closedSp;       // 从关闭图起跳

        // 段一：左右快速晃 + 慢慢缩小
        float t = 0f;
        while (t < RevealShakeDur && rt != null)
        {
            t += Time.unscaledDeltaTime;
            if (_selectedChapter != _revealChapter)
            {
                tr.localScale = baseScale; tr.localRotation = baseRot;
                _openRevealRoutine = null;
                yield break;
            }
            float k = Mathf.Clamp01(t / RevealShakeDur);
            tr.localRotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * RevealShakeSpeed) * RevealShakeAmp);
            tr.localScale = baseScale * Mathf.Lerp(1f, RevealShrinkTo, k);
            yield return null;
        }

        // 段二：猛地放大（过冲再回落），峰值处切成开启图
        t = 0f;
        bool swapped = false;
        while (t < RevealPopDur && rt != null)
        {
            t += Time.unscaledDeltaTime;
            if (_selectedChapter != _revealChapter)
            {
                tr.localScale = baseScale; tr.localRotation = baseRot;
                _openRevealRoutine = null;
                yield break;
            }
            float k = Mathf.Clamp01(t / RevealPopDur);
            if (!swapped && k >= 0.5f)
            {
                swapped = true;
                chestImg.sprite = openSp;
            }
            tr.localScale = baseScale * Mathf.Lerp(RevealShrinkTo, RevealPopOver, EaseOutBack(k));
            tr.localRotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 30f) * 2f);
            yield return null;
        }
        tr.localScale = baseScale;
        tr.localRotation = baseRot;
        chestImg.sprite = openSp;

        // 收尾：最新通关未领 = 开启图可点（与 WriteSlotContent 口径一致）
        SetChestClaimable(slot, true);
        _openRevealRoutine = null;
        _revealStartedAt = -1f;
        Debug.Log($"[AdventureUI][宝箱] 开启揭示完成：槽{slot} 已可点领取");
    }

    /// <summary>
    /// 轮到新当前关的开启动画：整槽从小到大（ease-out-back 微冲过头）+ 透明到出现。
    /// 【2026-10-23 主人「宝箱上面不用要那个感叹号 只有剧情关才有」】主线槽位不再挂「可打」徽章
    /// （支线岛剧情节点的「可接」徽章保留，见 BranchIslands）。
    /// </summary>
    System.Collections.IEnumerator ChestCurrentGrowAnim(int slot)
    {
        var rt = _slotNodes[slot];
        if (rt == null) yield break;
        var cg = rt.GetComponent<CanvasGroup>();
        if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
        var baseScale = _slotBaseScales.TryGetValue(rt, out var bs) ? bs : rt.localScale;
        float alpha1 = cg.alpha;   // 刷新刚写过边沿淡出，以它为终点

        float t = 0f;
        while (t < BranchGrowDur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / BranchGrowDur);
            rt.localScale = baseScale * SlotCurrentScale * Mathf.Lerp(BranchGrowFromScale, 1f, EaseOutBack(k));
            cg.alpha = alpha1 * Mathf.Clamp01(k * 1.6f);   // 前 60% 走完透明→出现
            yield return null;
        }
        rt.localScale = baseScale * SlotCurrentScale;
        cg.alpha = alpha1;
    }

    /// <summary>ease-out-back：终点前轻微冲过头再回落，给「长出来」一点弹性。</summary>
    static float EaseOutBack(float k)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float x = k - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }
}
