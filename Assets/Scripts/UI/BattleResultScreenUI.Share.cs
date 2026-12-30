using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 战斗结果界面 partial —— 分享节点绑定/分享奖励行与奖励格子（纯位移拆出，无逻辑改动）
public partial class BattleResultScreenUI
{
    /// <summary>
    /// 【2026-10-29 主人拍板 v4（预制体手摆版）】绑主人预制体手摆的分享节点（缺了 LogError 不静默，铁律 14）：
    /// · 奖励 Panel 下「分享按钮」：主人已摆好 Image（图=分享按钮1，guid 引用已落盘）+ Button + 子Text「分享」，
    ///   代码只接线 <see cref="OnShareClicked"/> → SharePanelUI.Show()，图/字/摆位一律不动（铁律 9/32）；
    /// · 胜利节点下「分享」说明：主人预制体里的字只是示例（2026-10-29 14:18 主人拍板「那个说明文字你
    ///   可以修改我只是示例」）→ 代码动态写文案，钻数直引 <see cref="GameConfig.SHARE_REWARD_DIAMOND"/>
    ///   （先例 = 佣兵概率公示直引权重常量，改常量文案自动跟）；字号/颜色/摆位以预制体为准，代码只填字。
    /// 两节点都不克隆、不设图 —— 预制体本有图，不再开第二条加载路径（AGENTS §4 分界线）。
    /// </summary>
    void BindShareNodes(Transform victoryNode, Transform rewardPanel)
    {
        _shareBtnT = rewardPanel.Find("分享按钮");
        _shareTipT = victoryNode.Find("分享");
        if (_shareBtnT == null)
        {
            Debug.LogError("[BattleResultScreen] 奖励 Panel 下缺「分享按钮」节点（预制体结构被改过？），分享入口不显示");
        }
        else
        {
            var btn = _shareBtnT.GetComponent<Button>();
            if (btn == null)
                Debug.LogError("[BattleResultScreen] 「分享按钮」上没有 Button（预制体结构被改过？），分享钮不可点");
            else
            {
                btn.onClick.RemoveAllListeners();
                // 【2026-11-02 主人拍板「去掉分享的按钮和功能」】开关关着就不接线：节点由
                // RefreshShareLayout 整颗隐藏，这里连点击都不挂，防别的路径误触。
                if (ShareFeatureEnabled) btn.onClick.AddListener(OnShareClicked);
            }
        }
        if (_shareTipT == null)
        {
            Debug.LogError("[BattleResultScreen] 胜利节点下缺「分享」说明节点（预制体结构被改过？），分享提示不显示");
        }
        else
        {
            // 说明文案动态写（预制体里的字只是主人示例）：格式照主人示例「分享获得100钻石，每日一次」
            // 【2026-11-02 分享下线】开关关着不再写「分享得钻」文案（节点整颗隐藏，但文案也别留诱导字样）
            var tipText = _shareTipT.GetComponent<Text>();
            if (tipText != null && ShareFeatureEnabled)
                tipText.text = $"分享获得{GameConfig.SHARE_REWARD_DIAMOND}钻石，每日一次";
        }
    }

    /// <summary>
    /// 【2026-10-31 主人拍板「在分享按钮下面加上一行字 +100钻石的图标」】
    /// 在奖励 Panel 下、分享按钮<b>正下方</b>动态建一行「钻石图标 + 『+100钻石』」。
    /// · 摆位：以分享按钮为锚算 —— x 跟按钮一致，y = 按钮<b>实际</b>底边（rect.height × localScale，缩放改过也算得准）
    ///   − <see cref="ShareRewardRowGap"/> − 半行高；不写死绝对坐标（铁律 32 口径的延伸）。
    /// · 图标：<see cref="CommonIconSprites"/> 的 <c>icon_diamond_blue</c>（唯一出口，缺图由它报缺，不自造兜底）。
    /// · 文字：钻数直引 <see cref="GameConfig.SHARE_REWARD_DIAMOND"/>（改常量文案自动跟）；
    ///   字号/颜色对齐上方手摆的「分享获得100钻石，每日一次」说明（22 号、暖白；晚拍板 ×1.2 后为 26 号）。
    /// · 显隐不在这里管 —— 由 <see cref="RefreshShareLayout"/> 跟分享钮一起切（已领/引导局一并隐藏）。
    /// 上面那行说明保留不动（主人 2026-10-31 明确「保留，下面另加一行」）。
    /// </summary>
    void BuildShareRewardRow(Transform rewardPanel)
    {
        // 【2026-11-02 分享下线】不建这一行了 —— 建出来也是隐藏，白搭一次动态节点。
        if (!ShareFeatureEnabled) return;
        if (rewardPanel == null || _shareBtnT == null) return;
        var btnRt = _shareBtnT as RectTransform;
        if (btnRt == null) return;

        var rowGo = new GameObject("分享奖励", typeof(RectTransform));
        rowGo.transform.SetParent(rewardPanel, false);
        var rowRt = (RectTransform)rowGo.transform;
        rowRt.anchorMin = rowRt.anchorMax = new Vector2(0.5f, 0.5f);
        rowRt.pivot = new Vector2(0.5f, 0.5f);
        rowRt.sizeDelta = new Vector2(ShareRewardRowW, ShareRewardRowH);
        // 按钮实际半高 = sizeDelta.y × |localScale.y| / 2（按钮已被 EnlargeResultButton 缩放过，按实际算）
        float btnHalfH = btnRt.rect.height * Mathf.Abs(btnRt.localScale.y) * 0.5f;
        float btnBottomY = btnRt.anchoredPosition.y - btnHalfH;
        rowRt.anchoredPosition = new Vector2(btnRt.anchoredPosition.x,
                                             btnBottomY - ShareRewardRowGap - ShareRewardRowH * 0.5f);

        // 钻石图标（左）+ 文字（右）
        var iconGo = new GameObject("DiamondIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(rowGo.transform, false);
        var iconRt = (RectTransform)iconGo.transform;
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(ShareRewardIconSize, ShareRewardIconSize);
        var iconImg = iconGo.GetComponent<Image>();
        iconImg.raycastTarget = false;    // 别挡点击
        iconImg.preserveAspect = true;    // 图标不拉伸
        iconImg.sprite = CommonIconSprites.Load(ShareRewardIconName);

        var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(rowGo.transform, false);
        var txtRt = (RectTransform)txtGo.transform;
        txtRt.anchorMin = txtRt.anchorMax = new Vector2(0.5f, 0.5f);
        txtRt.pivot = new Vector2(0.5f, 0.5f);
        txtRt.sizeDelta = new Vector2(ShareRewardRowW, ShareRewardRowH);
        var txt = txtGo.GetComponent<Text>();
        txt.font = GameFonts.GetChinese();
        txt.fontSize = ShareRewardFontSize;   // 【2026-10-31 晚 拍板】原 22 ×1.2
        txt.fontStyle = FontStyle.Normal;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(0.95f, 0.93f, 0.88f, 1f);   // 与上方手摆说明同色
        txt.raycastTarget = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.text = $"+{GameConfig.SHARE_REWARD_DIAMOND}";   // 【2026-10-31 晚 拍板】不要「钻石」二字，钻石含义由图标表达

        // 按文字实际渲染宽度把「图标 + 文字」整体水平居中（不靠估宽：换字号/改文案自动对齐）
        // 下限 60：字体首帧未就绪时 preferredWidth 可能给 0，防止图标和文字叠在一起
        float textW = Mathf.Max(txt.preferredWidth, 60f);
        float totalW = ShareRewardIconSize + ShareRewardIconGap + textW;
        txtRt.sizeDelta = new Vector2(textW, ShareRewardRowH);
        iconRt.anchoredPosition = new Vector2(-totalW * 0.5f + ShareRewardIconSize * 0.5f, 0f);
        txtRt.anchoredPosition = new Vector2(
            -totalW * 0.5f + ShareRewardIconSize + ShareRewardIconGap + textW * 0.5f, 0f);

        _shareRewardRow = rowGo.transform;
    }

    /// <summary>
    /// 【2026-11-02 主人拍板「去掉分享的按钮和功能」】分享整体下线：<see cref="ShareFeatureEnabled"/>=false 时
    /// 分享按钮/说明/+100钻石行<b>一律隐藏</b>，确定钮 x 归 0 居中（y/scale/尺寸不动）。
    /// 恢复分享只需把开关改 true —— 下面这套「可分享 / 分享过后」排版逻辑原样还在，不用重写。
    /// </summary>
    void RefreshShareLayout(bool isTutorial)
    {
        // 【2026-11-12 主人拍板「下一关」】下一关态前置分支：「分享按钮」节点已复用为【下一关】钮 →
        // 强制显示它、确定钮回双钮并排基线（_confirmBaseX）；分享说明/钻石行照旧隐藏。
        // 原 shareable 逻辑零改动（分享回归时删掉本分支即可）。
        if (_nextStageActive)
        {
            if (_shareBtnT != null) _shareBtnT.gameObject.SetActive(true);
            if (_shareTipT != null) _shareTipT.gameObject.SetActive(false);
            if (_shareRewardRow != null) _shareRewardRow.gameObject.SetActive(false);
            if (_confirmRt != null)
                _confirmRt.anchoredPosition = new Vector2(_confirmBaseX, _confirmRt.anchoredPosition.y);
            return;
        }
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        bool shareable = ShareFeatureEnabled && !isTutorial && !ShareService.IsRewardClaimedToday(data);

        if (_shareBtnT != null) _shareBtnT.gameObject.SetActive(shareable);
        if (_shareTipT != null) _shareTipT.gameObject.SetActive(shareable);
        // 【2026-10-31】分享钮下面的「钻石图标 +100钻石」行跟分享入口同生共死
        if (_shareRewardRow != null) _shareRewardRow.gameObject.SetActive(shareable);
        if (_confirmRt != null)
            _confirmRt.anchoredPosition = new Vector2(shareable ? _confirmBaseX : 0f, _confirmRt.anchoredPosition.y);

        if (shareable && !_shareEntryReported)
        {
            _shareEntryReported = true;
            GameAnalytics.ReportShareEntryShow("victory");   // 埋点：分享入口曝光（可分享态才算曝光）
        }
    }

    /// <summary>ShareService 当日发奖成功回调（本次点分享领完回来）：切「分享过后」排版。界面已收尾则忽略。</summary>
    void OnShareRewardGranted()
    {
        if (_finished) return;
        bool isTutorial = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun;
        RefreshShareLayout(isTutorial);
    }

    /// <summary>【分享】钮点击（v4 绑主人预制体手摆的「分享按钮」节点）：打开通用分享界面（SharePanelUI），
    /// 发钻/日键/埋点在分享界面内完成；发奖成功由 ShareService.ShareRewardGranted 事件驱动本界面
    /// 切「分享过后」排版（隐藏分享钮、确定居中）。结果界面不关。
    /// 【2026-11-02 分享下线】开关关着时这里直接 return —— 接线处已经不挂了，这道是防外部路径误调。</summary>
    void OnShareClicked()
    {
        if (!ShareFeatureEnabled) return;
        SharePanelUI.Show();
    }

    /// <summary>
    /// 克隆 CellTemplate 填本局奖励格（数据口径同 BattleSettlementUI.BuildRewardCells：
    /// 金币/天赋石/强化材料/装备，图标走 CommonIconSprites 唯一出口）。
    /// 【2026-10-30 竞技场】extraCells（调用方组装好的追加格，如积分格）拼在 stats 格之后；
    /// 默认 null = 原行为零改动。克隆格摆位：横向一排、以模板位置为基准居中，间距/尺寸全读模板值
    /// （铁律 32，不碰预制体 rect）；模板本身 SetActive(false) 只当母版。没奖励就不上格（奖励 Panel 照常淡入，留 装饰+确定）。
    /// </summary>
    void BuildRewardCells(Transform rewardPanel, BattleRunStats stats, List<SettlementRewardCell> extraCells = null)
    {
        var tmplT = rewardPanel.Find("CellTemplate");
        if (tmplT == null)
        {
            Debug.LogError("[BattleResultScreen] 奖励 Panel 下缺 CellTemplate，奖励格不上（不静默）");
            return;
        }
        var cells = stats != null ? BattleSettlementUI.BuildRewardCells(stats) : new List<SettlementRewardCell>();
        if (extraCells != null)
            cells.AddRange(extraCells);   // 追加格（icon/label 调用方组装好，这里只负责克隆展示）
        if (cells.Count == 0)
        {
            tmplT.gameObject.SetActive(false);
            return;
        }

        var tmplRt = (RectTransform)tmplT;
        float cellW = tmplRt.sizeDelta.x;
        float total = cells.Count * cellW + (cells.Count - 1) * RewardCellGap;
        // 行基线 = 模板拍板位（10-29 分享钮挪去与确定并排后，10-26 的 +46 上抬作废，回模板基线）
        Vector2 rowCenter = new Vector2(tmplRt.anchoredPosition.x - total * 0.5f + cellW * 0.5f,
                                        tmplRt.anchoredPosition.y);

        for (int i = 0; i < cells.Count; i++)
        {
            var data = cells[i];
            var cell = Instantiate(tmplT.gameObject, rewardPanel);
            cell.name = "RewardCell";
            var rt = (RectTransform)cell.transform;
            rt.anchoredPosition = rowCenter + new Vector2(i * (cellW + RewardCellGap), 0f);
            cell.SetActive(true);

            var frame = cell.GetComponent<Image>();
            if (frame != null) frame.color = data.frameColor;

            var iconTf = cell.transform.Find("Icon");
            var icon = iconTf != null ? iconTf.GetComponent<Image>() : null;
            if (icon != null)
            {
                if (data.icon != null)
                {
                    icon.sprite = data.icon;
                    icon.color = Color.white;
                    icon.enabled = true;
                }
                else
                {
                    // 缺图标不静默留灰块让主人看见（不自己造图，同 BattleSettlementUI 口径）
                    Debug.LogError($"[BattleResultScreen] 奖励格「{data.label}」缺图标，留灰块（不静默不造图）");
                    icon.color = new Color(0.3f, 0.28f, 0.35f, 1f);
                }
                icon.preserveAspect = true;
            }

            var labelTf = cell.transform.Find("Label");
            var label = labelTf != null ? labelTf.GetComponent<Text>() : null;
            if (label != null)
            {
                if (data.count > 1)
                {
                    // 【2026-12-30】奖励数量滚动 0→目标
                    label.text = $"{data.label}×0";
                    UiNumberRoll.Play(this, data.count, n => { if (label != null) label.text = $"{data.label}×{n}"; });
                }
                else label.text = data.label;
                // 【2026-10-31 晚 主人拍板「战斗胜利获得的道具下面的字放大30%」】在预制体字号基础上 ×1.3，不写死
                label.fontSize = Mathf.RoundToInt(label.fontSize * 1.3f);
                // 【2026-12-30 主人拍板「数字也没显示全」】悬赏格的「金币×N」允许单行溢出，不因预制体 Label 宽 130 折行裁掉数字
                if (data.topTag == "悬赏") label.horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            // 【2026-12-29】胜利奖励格与结算格同一出口：图标上方挂「悬赏」等来源小标签（空 = 不画）
            BattleSettlementUI.EnsureTopTag(cell, data);

            GameFonts.ApplyToHierarchy(cell.transform);
        }
        tmplT.gameObject.SetActive(false);   // 模板只当克隆母版，不自己显示（防多一个假格子）
    }
}
