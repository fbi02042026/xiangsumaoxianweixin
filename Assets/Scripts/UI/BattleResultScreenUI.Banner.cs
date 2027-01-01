using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 战斗结果界面 partial —— 下一关解锁预告与提升战力横幅（纯位移拆出，无逻辑改动）
public partial class BattleResultScreenUI
{
    // —— 【2026-12-22 主人拍板】胜利界面「下一关 / 第几关解锁什么功能」预告 ──
    // 【2026-12-27 主人「这个提示要在往下 居中并大一些」】下移（离按钮行底边 14→52）、
    // 字号 24→34、行高 38→52；x 保持 0 + MiddleCenter 即居中，不动预制体摆位。
    // 【2026-12-28 主人「解锁这个字可以再打一点点」】字号 34→38，其余排版不动。
    // 【2026-12-29 主人「怎么还是没有往下并放大一点」】幅度太小看不出变化：空隙 52→110、行高 52→66、
    // 字号 38→48（BestFit 下限 24→32），字整体再下移约 47、明显更大。
    // 【2027-01-01 主人「下一关解锁放到第一行 功能放到第二行 和新功能一致」】预告一律改两行版式（同新功能字）：
    // 第一行 = 解锁前缀（不带冒号）、第二行 = 功能名；行高常量随之恒取两行值。
    const float NextUnlockPreviewW = 600f;
    const float NextUnlockPreviewH = 66f;
    const float NextUnlockPreviewTwoLineH = 132f; // 两行版式的高度（2027-01-01 起预告一律两行）
    const float NextUnlockPreviewGapY = 110f;     // 文字顶边离按钮行底边的空隙
    const int NextUnlockPreviewFontSize = 48;
    const int NextUnlockPreviewFontMin = 32;

    /// <summary>
    /// 【2026-12-22 主人拍板「把战斗胜利后下一关解锁什么加到界面上，排版要合适：
    /// 胜利界面显示下一关或者第几关解锁什么功能」】在奖励区下方动态建一条预告文字。
    /// · 文案真源 = <see cref="FeatureUnlock.NextUnlockedPreviewText"/>（调用方算好传进 _nextUnlockText），本类只负责画；
    /// · 位置：建在奖励 Panel 下（跟着奖励区一起淡入），按确定钮缩放后的实际底边往下排，不压按钮/奖励格；
    /// · 本关自己有「新功能开启」独立弹窗时不再画这条（一次只说一条，防底部两框挤在一起）；
    /// · 只画字不接射线、不碰预制体 rect；压在暗幕上统一补描边保证可读。
    /// </summary>
    void BuildNextUnlockPreview(Transform rewardPanel)
    {
        if (rewardPanel == null) return;
        if (string.IsNullOrEmpty(_nextUnlockText)) return;
        if (!string.IsNullOrEmpty(_unlockText)) return;   // 本关有开启弹窗 → 不同时报下一条
        if (_confirmRt == null) return;

        // 按钮实际半高 = sizeDelta.y × |localScale.y| / 2（按钮已被 EnlargeResultButton 缩放过，按实际算）
        float btnHalfH = _confirmRt.rect.height * Mathf.Abs(_confirmRt.localScale.y) * 0.5f;
        float btnBottomY = _confirmRt.anchoredPosition.y - btnHalfH;

        var go = new GameObject("下一关解锁预告", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(rewardPanel, false);
        // 【2027-01-01 主人「下一关解锁放到第一行 功能放到第二行 和新功能一致」】
        // 不再按「·」判长短：一律两行、版式照抄 BuildUnlockSubtitle（宽 600、两行高 132+28、
        // 行距 1.3、加粗、前缀「下一关解锁/第 N 关解锁」上亮青蓝、功能名留暖金），中心落点不变。
        float h = NextUnlockPreviewTwoLineH + 28f;
        float centerOffset = NextUnlockPreviewGapY + NextUnlockPreviewH * 0.5f;
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(NextUnlockPreviewW, h);
        rt.anchoredPosition = new Vector2(0f, btnBottomY - centerOffset);

        var t = go.GetComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = NextUnlockPreviewFontSize;
        t.fontStyle = FontStyle.Bold;   // 与「新功能」两行字同款加粗
        t.alignment = TextAnchor.MiddleCenter;
        t.color = PowerTitleColor;   // 功能名留暖金（与「新功能」两行字同一配色分工）
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = NextUnlockPreviewFontMin;
        t.resizeTextMaxSize = NextUnlockPreviewFontSize;
        t.lineSpacing = 1.3f;
        t.supportRichText = true;   // 前缀「下一关解锁」单独上色（口径同 BuildUnlockSubtitle）
        int colon = _nextUnlockText.IndexOf('：');
        t.text = colon >= 0
            ? "<color=#" + ColorUtility.ToHtmlStringRGB(UnlockPrefixColor) + ">"
                + _nextUnlockText.Substring(0, colon) + "</color>\n" + _nextUnlockText.Substring(colon + 1)
            : _nextUnlockText;
        PurchasePriceStyle.Apply(t);   // 压在大图/暗幕上，统一描边保证可读（同复活余额提示口径）
    }

    /// <summary>
    /// 【2026-12-30 主人报修「新功能开启的时候没有弹出新功能开启界面」】恢复弹出
    /// FeatureUnlockPopupUI 独立模态窗，同时保留胜利界面确定按钮下方的「新功能 / 功能名」两行字。
    /// 文案真源仍是 <see cref="FeatureUnlock.NewlyUnlockedText"/>（调用方算好传进 _unlockText）。
    /// 时序：胜利界面先出 → 升级窗盖在上面 → 独立弹窗展示 → 关掉弹窗后仍见下方两行字。
    /// 【2026-12-31 主人拍板「这个界面回城后再弹，先升级窗弹完关闭后再弹新功能」】
    /// 结算页不再即时弹功能窗：只把文案存进 TownFeatureUnlockDriver 的挂起队列
    /// （Town 就绪后由它等升级窗全部看完再弹）；本方法改名 QueuePendingUnlockText，
    /// 「确定钮下方两行字」（BuildUnlockSubtitle）照旧在结算页画，与独立弹窗不再同屏抢戏。
    /// </summary>
    void QueuePendingUnlockText()
    {
        if (string.IsNullOrEmpty(_unlockText)) return;
        TownFeatureUnlockDriver.QueuePending(_unlockText);
        BuildUnlockSubtitle();
    }

    /// <summary>
    /// 【2026-12-30 主人「不要只显示一个新功能名字，第一行显示新功能，第二行显示功能的名字」】
    /// 把「新功能 / 功能名」两行画在胜利界面确定按钮下方，版式复用 BuildNextUnlockPreview
    /// （宽 600、两行高 132、暖金色 PowerTitleColor、描边走 PurchasePriceStyle）。
    /// 与「下一关解锁预告」互斥（本关有开启字就不再画预告，一次只说一条）。
    /// </summary>
    void BuildUnlockSubtitle()
    {
        if (_confirmRt == null || _rewardPanel == null)
        {
            // 【2026-12-29 P5】缺节点不静默：按项目「不静默」口径报错，方便发现预制体结构被改
            Debug.LogError("[BattleResultScreen] 新功能开启文字缺节点：_confirmRt=" + (_confirmRt != null)
                + " _rewardPanel=" + (_rewardPanel != null) + "，本关新功能开启文字不显示");
            return;
        }
        // 按钮实际半高 = sizeDelta.y × |localScale.y| / 2（按钮已被 EnlargeResultButton 缩放过，按实际算）
        float btnHalfH = _confirmRt.rect.height * Mathf.Abs(_confirmRt.localScale.y) * 0.5f;
        float btnBottomY = _confirmRt.anchoredPosition.y - btnHalfH;

        var go = new GameObject("新功能开启", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(_rewardPanel, false);   // 与 BuildNextUnlockPreview 同坐标系
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(NextUnlockPreviewW, NextUnlockPreviewTwoLineH + 28f);   // 行距 1.3 后加高，避免 BestFit 缩字
        // 中心保持单行时的落点，两行向上下各扩半高（同 BuildNextUnlockPreview 的两行口径）
        rt.anchoredPosition = new Vector2(0f, btnBottomY - NextUnlockPreviewGapY - NextUnlockPreviewH * 0.5f);

        var t = go.GetComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = NextUnlockPreviewFontSize;
        t.fontStyle = FontStyle.Bold;   // 【2026-12-29 主人「注意字的大小和排版」】开启字比预告字更醒目：加粗
        t.alignment = TextAnchor.MiddleCenter;
        t.color = PowerTitleColor;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = NextUnlockPreviewFontMin;
        t.resizeTextMaxSize = NextUnlockPreviewFontSize;
        t.lineSpacing = 1.3f;   // 2026-12-31「新功能和功能上下要有间隔」：两行之间拉开行距
        t.supportRichText = true;   // 前缀「新功能」单独上色（2026-12-31）
        t.text = "<color=#" + ColorUtility.ToHtmlStringRGB(UnlockPrefixColor) + ">新功能</color>\n" + _unlockText;
        PurchasePriceStyle.Apply(t);
    }

    /// <summary>
    /// 【2026-11-28 主人拍板「失败了的话把新开功能那个框换成可提升战力的方式」】
    /// 失败界面下方挂金框（2026-12-12 起底图独立，2026-12-28 改引导底框，与新功能框分开）：标题「提升战力」+ 按存档已开放系统挑出的 2~3 条提升途径
    /// （文案真源 = <see cref="FeatureUnlock.PowerUpAdviceItems"/>，本类只负责画），底部一颗「去提升」钮。
    /// 【2026-11-28 主人「分成4列 有几种就分几列」】清单由「逐条换行」改成「一行 N 列」：
    /// N = 当前已开放的途径数（1~4），列宽 = 安全区宽 / N，列间一条暗金细线；框高因此不再随条数变化。
    /// 「去提升」= 放弃复活（与【返回】同一条收尾）+ 回城后自动打开角色页（TownHubController.PendingOpenCharacter）。
    /// 与 BuildUnlockBanner 同套路：运行时建树、不碰预制体。
    /// </summary>
    void BuildPowerUpBanner(Transform parent)
    {
        // 【2026-11-30 主人拍板「引导关不要有提升弹窗」】引导局不建本框。
        // 真源 BattleManager.IsTutorialRun（= Rules.Active）；唯一出口在此，
        // 胜利态 / 失败复活窗两条调用路一并覆盖，其余模式零改动。
        if (BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun) return;
        if (parent == null) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var items = FeatureUnlock.PowerUpAdviceItems(data);
        if (items == null || items.Count == 0) return;
        int cols = Mathf.Clamp(items.Count, 1, PowerMaxCols);

        // 【2026-12-12 主人「这个框不好看 换个别的」】底框换成通用窗体2：深藏青底 + 四角金铜包角，
        // 比原角色_图层-7（暗橄榄底+细金角）干净、金黄字压在深底上对比更强；九宫格边已配好，拉伸不变形。
        // 【2026-12-28 主人「这个面板有点难看 优化排版或换素材」】换引导底框：粗金边 + 蓝宝石镶嵌，
        // 与外围主界面同一套装饰语言；同时字号/按钮放大、标题加描边、间距匀称，修掉单条建议时的空旷感。
        // 九宫格边宽（x=左 y=下 z=右 w=上，单位=UI 像素）：引导底框 = 93/55/92/45，缺图时按此兜底。
        // 内边距必须按 border 实算，写死小数值就会压边（旧版踩过）。
        var frame = Resources.Load<Sprite>(PowerUpFrameRes);
        float bL = 93f, bB = 55f, bR = 92f, bT = 45f;
        if (frame != null) { bL = frame.border.x; bB = frame.border.y; bR = frame.border.z; bT = frame.border.w; }
        float padL = bL + PowerInnerPadX, padR = bR + PowerInnerPadX;
        float padT = bT + PowerInnerPadY, padB = bB + PowerInnerPadY;

        // 【2026-11-28 主人「分成4列 有几种就分几列」】清单只占一行：N 列横排，框高不再随条数变
        float h = padT + PowerTitleH + PowerTitleGap + PowerBodyLineH + PowerBtnGap + PowerBtnH + padB;

        var go = new GameObject("提升战力", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        // 【2026-11-28 主人「这个框再往下 移到最下面」】不再跟着按钮行排（框顶正好压在角色立绘上），
        // 直接钉在屏幕底部：父级改 Root（全屏、随安全区适配），底对齐 + 底边留 PowerBottomMarginY。
        // Root 的子级顺序是 Dim → Panel → 本框（SetAsLastSibling），所以画在失败大图之上。
        var rootRt = transform.Find("Root") as RectTransform;
        go.transform.SetParent(rootRt != null ? rootRt : parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(PowerBannerWidth, h);
        rt.anchoredPosition = new Vector2(0f, PowerBottomMarginY);
        rt.SetAsLastSibling();

        // 【2026-11-30 主人拍板「按钮不要半透 战力框挡住即可」】清场后抽奖按钮被抬到
        // BattleResult+1(986)；本框再抬一层到 +2(987) 才盖得住重叠部分。
        // 与 SetDraftAboveResultScreen 同款嵌套 Canvas：照抄父 Canvas 相机参数
        // （全 UI 走 ScreenSpaceCamera，禁野 ScreenSpaceOverlay 根）+ GraphicRaycaster（铁律10）。
        var hostCanvas = GetComponent<Canvas>();
        var frameCanvas = go.AddComponent<Canvas>();
        if (hostCanvas != null)
        {
            frameCanvas.renderMode = hostCanvas.renderMode;
            frameCanvas.worldCamera = hostCanvas.worldCamera;
            frameCanvas.planeDistance = hostCanvas.planeDistance;
        }
        go.AddComponent<GraphicRaycaster>();
        frameCanvas.overrideSorting = true;
        frameCanvas.sortingOrder = GameConfig.UiSort.BattleResult + 2;

        var bg = go.GetComponent<Image>();
        if (frame != null)
        {
            bg.sprite = frame;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
        }
        else
        {
            Debug.LogError("[BattleResultScreen] 战力框底图缺失：Resources/" + PowerUpFrameRes + ".png，退回纯色底");
            bg.color = UnlockBannerBg;
        }
        bg.raycastTarget = false;

        // 位置已在上面钉死（屏幕底部），不再按按钮行底边推算

        // 标题：单独一条，字号比正文大、颜色更亮，跟清单拉开层级
        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleGo.transform.SetParent(go.transform, false);
        var titleRt = (RectTransform)titleGo.transform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        // 一次写死：左右内边距 padL/padR；上边离框顶 padT，下边再往下 PowerTitleH
        titleRt.offsetMin = new Vector2(padL, -(padT + PowerTitleH));
        titleRt.offsetMax = new Vector2(-padR, -padT);

        var title = titleGo.GetComponent<Text>();
        title.font = GameFonts.GetChinese();
        title.fontSize = PowerTitleFontSize;
        title.fontStyle = FontStyle.Normal;
        title.alignment = TextAnchor.MiddleCenter;
        title.color = PowerTitleColor;
        title.raycastTarget = false;
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        title.verticalOverflow = VerticalWrapMode.Overflow;
        title.text = PowerBannerTitle;
        // 【2026-12-28】2px 深紫褐四向描边，像素字在深底上更锐利（口径同 FeatureUnlockPopupUI）
        var titleOutline = titleGo.AddComponent<Outline>();
        titleOutline.effectColor = PowerTitleOutlineColor;
        titleOutline.effectDistance = new Vector2(PowerTitleOutlineDistance, -PowerTitleOutlineDistance);
        titleOutline.useGraphicAlpha = true;

        // 清单：一行 N 列（N = 当前已开放的途径数，最多 4），列间一条细分隔线
        var rowGo = new GameObject("Items", typeof(RectTransform));
        rowGo.transform.SetParent(go.transform, false);
        var rowRt = (RectTransform)rowGo.transform;
        rowRt.anchorMin = new Vector2(0f, 1f);
        rowRt.anchorMax = new Vector2(1f, 1f);
        rowRt.pivot = new Vector2(0.5f, 1f);
        rowRt.offsetMin = new Vector2(padL, -(padT + PowerTitleH + PowerTitleGap + PowerBodyLineH));
        rowRt.offsetMax = new Vector2(-padR, -(padT + PowerTitleH + PowerTitleGap));

        float innerW = PowerBannerWidth - padL - padR;
        float colW = innerW / cols;
        for (int i = 0; i < cols; i++)
        {
            var cellGo = new GameObject("Item" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            cellGo.transform.SetParent(rowGo.transform, false);
            var cellRt = (RectTransform)cellGo.transform;
            cellRt.anchorMin = cellRt.anchorMax = new Vector2(0.5f, 0.5f);
            cellRt.pivot = new Vector2(0.5f, 0.5f);
            cellRt.sizeDelta = new Vector2(colW, PowerBodyLineH);
            cellRt.anchoredPosition = new Vector2(-innerW * 0.5f + colW * (i + 0.5f), 0f);

            var cell = cellGo.GetComponent<Text>();
            cell.font = GameFonts.GetChinese();
            // 【2026-12-28】1~3 列时列宽充足，字号放到 24 填住空白；4 列仍用 20 防挤
            cell.fontSize = cols <= 3 ? PowerColFontSizeFew : PowerColFontSize;
            cell.fontStyle = FontStyle.Normal;
            cell.alignment = TextAnchor.MiddleCenter;
            cell.color = PowerBodyColor;
            cell.raycastTarget = false;
            cell.horizontalOverflow = HorizontalWrapMode.Overflow;   // 每条都是短词组，不折行
            cell.verticalOverflow = VerticalWrapMode.Overflow;
            cell.text = items[i];

            // 列间分隔线（最后一列右侧不加）
            if (i < cols - 1)
            {
                var sepGo = new GameObject("Sep", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                sepGo.transform.SetParent(rowGo.transform, false);
                var sepRt = (RectTransform)sepGo.transform;
                sepRt.anchorMin = sepRt.anchorMax = new Vector2(0.5f, 0.5f);
                sepRt.pivot = new Vector2(0.5f, 0.5f);
                sepRt.sizeDelta = new Vector2(1f, PowerBodyLineH * 0.55f);
                sepRt.anchoredPosition = new Vector2(-innerW * 0.5f + colW * (i + 1), 0f);
                var sep = sepGo.GetComponent<Image>();
                sep.color = PowerSepColor;
                sep.raycastTarget = false;
            }
        }

        BuildPowerUpButton(go.transform, padB);
    }

    /// <summary>「去提升」钮：底图与预制体 确定/取消 同一张（绿底、深褐字），尺寸 168×56 并抬离金边。</summary>
    void BuildPowerUpButton(Transform parent, float bottomPad)
    {
        var btnGo = new GameObject("去提升", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image), typeof(Button));
        btnGo.transform.SetParent(parent, false);
        var brt = (RectTransform)btnGo.transform;
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0f);
        brt.pivot = new Vector2(0.5f, 0f);
        brt.sizeDelta = new Vector2(PowerBtnW, PowerBtnH);
        brt.anchoredPosition = new Vector2(0f, bottomPad);

        var img = btnGo.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(PowerBannerBtnRes);
        if (sp != null)
        {
            img.sprite = sp;
            img.type = Image.Type.Simple;
            img.color = Color.white;
        }
        else
        {
            Debug.LogError("[BattleResultScreen] 去提升钮底图缺失：Resources/" + PowerBannerBtnRes + ".png，退回纯色底");
            img.color = UnlockBannerBg;
        }
        img.raycastTarget = true;

        var btn = btnGo.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;   // 与 WireChoiceButton 同口径：不改观感
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnPowerUpClicked);

        var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(btnGo.transform, false);
        var trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        var t = txtGo.GetComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = PowerBtnFontSize;                    // 24 号：168×56 的钮上留得出呼吸
        t.fontStyle = FontStyle.Normal;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = PowerBannerBtnTextColor;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.text = PowerBannerBtnText;
    }

    /// <summary>
    /// 【2026-11-28 主人拍板】失败态「去提升」：放弃复活（与【返回】同一条收尾 → 回城），
    /// 并置一次性旗让城镇页起来后直接打开角色界面（装备/佣兵/天赋都在那）。
    /// 【2026-11-29 主人拍板「赢了也可以显示」】胜利态也挂本框，按钮改走胜利收尾：
    /// 等同点【确定】收下奖励 → 正常 onDone（回冒险/结算链）+ 打开角色页，
    /// 绝不走 _chosen / OnGiveUpClicked 那条失败放弃链（胜利态 _chosen 无人消费会卡住界面）。
    /// </summary>
    void OnPowerUpClicked()
    {
        if (_choiceMode)
        {
            if (_chosen) return;
            TownHubController.PendingOpenCharacter = true;
            OnGiveUpClicked();
            return;
        }
        // 胜利态：收下奖励走正常 onDone + 打开角色页；判重沿用 OnConfirmClicked 内的 _finished 守卫
        if (!_victoryFlow || _finished) return;
        TownHubController.PendingOpenCharacter = true;
        OnConfirmClicked();
    }

    // ── 新功能开启框（2026-12-15 起独立成 FeatureUnlockPopupUI.cs，样式常量随类迁走，本类不再画）──
    // 原 UnlockFrameRes / UnlockBannerWidth / UnlockGapY / UnlockShiftDownY / 字号色值等整组迁到
    // FeatureUnlockPopupUI，避免两处维护同一套观感。
    /// <summary>缺图兜底纯色（深底，同开奖卡底）：战力框 / 去提升钮缺素材时使用（原与功能开启框共用此常量）。</summary>
    static readonly Color UnlockBannerBg = new Color(0.10f, 0.10f, 0.13f, 0.94f);

    // ── 失败界面「提升战力」框（2026-11-28 主人拍板：失败时把「新功能」框换成可提升战力的方式）─────
    // 【2026-12-12 主人「换个别的框」】本框底图独立成 PowerUpFrameRes（通用窗体2），
    // 与「新功能开启」独立弹窗（FeatureUnlockPopupUI）分开，换本框观感不牵连那条；文案/按钮/位置逻辑全部不动。
    // 原与新功能框同一套底图/金黄字，只换文案 + 底部多一颗「去提升」钮（点了放弃复活回城并开角色页）。
    // 【2026-11-28 主人截图「这个排版就不能优化下吗」】内边距不再写死：底框素材九宫格边宽是 左66/下32/右83/上29，
    // 一律按 border 实算再加余量，标题与正文拆成两个 Text 做层级，按钮放大并抬离底边。
    // 【2026-11-28 18:42 主人「这个框小点」】整框等比收一圈：600×283 → 560×235，
    // 字号 36/24/26 → 30/20/22，纵向间距 26/32 → 18/22，内边距 10/12 → 8/8。
    // 收完 4 列仍放得下（内宽 395 ÷ 4 ≈ 99，4 字 ×20 号 = 80，留 19 的呼吸位）。
    // 【2026-12-12 换框为通用窗体2】该素材九宫格边 = 左40/下57/右46/上62（原角色_图层-7 是 66/32/83/29），
    // 上边更厚（62），标题要往下让一点；下边更厚（57），按钮底衬随之抬高，故纵向余量统一给到 10。
    // 【2026-12-28 主人「这个面板有点难看 优化排版/换素材」】换引导底框：九宫格边 = 左93/下55/右92/上45，
    // 粗金边 + 蓝宝石镶嵌，与外围主界面同族；框高 283 → 272（padT 52 + 38 + 16 + 30 + 18 + 56 + padB 62），
    // 标题/正文/按钮字号与按钮尺寸同步放大，单条建议时不再空旷。
    /// <summary>本框专用底图：引导底框（粗金边 + 蓝宝石镶嵌，九宫格边已配好）。与新功能开启独立弹窗分开。</summary>
    const string PowerUpFrameRes  = "UI/Art/引导/引导底框";
    const float PowerBannerWidth  = 560f;   // 原 600（与失败大图同宽）；收 40 让整框不那么压屏
    const float PowerInnerPadX    = 9f;     // 金边内侧再留的横向余量（实际 padX = border.x + 本值）；4 列时内宽 357
    const float PowerInnerPadY    = 7f;     // 同上，纵向；引导底框上下边 45/55，留 7 字不贴金边
    const float PowerTitleH       = 38f;    // 标题行高（32 号字）
    /// <summary>标题与清单的间距。
    /// 【2026-11-28】原 2 → 26；18:42「框小点」收到 18。
    /// 【2026-12-12「排版优化」】原 18 → 12，收掉标题与清单间的一段空档。
    /// 【2026-12-28】12 → 16，与新框和放大后的字号重新配平呼吸位。</summary>
    const float PowerTitleGap     = 16f;
    const float PowerBodyLineH    = 30f;    // 清单行高（N 列横排，只有一行）
    const int   PowerTitleFontSize = 32;
    /// <summary>清单每列的字号（4 列时）：列宽约 89，4 字 × 20 号 = 80 刚好留出呼吸位。</summary>
    const int   PowerColFontSize  = 20;
    /// <summary>清单 1~3 列时的字号：列宽 ≥119，4 字 × 24 号 = 96 仍留足呼吸，填住单条建议时的空白。</summary>
    const int   PowerColFontSizeFew = 24;
    /// <summary>最多分几列（现在最多 4 条途径：天赋 / 升星 / 招募 / 宠物）。</summary>
    const int   PowerMaxCols      = 4;
    /// <summary>框底边离屏幕底边的距离。
    /// 【2026-11-28 主人「这个框再往下 移到最下面」】原 `PowerBannerGapY=18`（框顶贴按钮行底边）作废，
    /// 现在整框钉在屏幕底部。48 = 给刘海机底部小黑条留的安全量（本界面预制体没挂 SafeAreaFitter，
    /// 24 那种小值在真机会压到 home indicator 上）；要更贴底只改这一个常量。
    /// 【2026-11-29 主人截图「这个框往上50」】48 → 98（底边留白 +50 = 整框上移 50 逻辑像素）。</summary>
    const float PowerBottomMarginY = 98f;
    const float PowerBtnW         = 168f;   // 【2026-12-28】150×50 → 168×56，宽高比 3.0 ≈ 素材 100×33 的 3.03
    const float PowerBtnH         = 56f;
    /// <summary>清单与按钮的纵向间距。
    /// 【2026-11-28】原 12 → 32；18:42「框小点」收到 22。
    /// 【2026-12-12「排版优化」】原 22 → 14，清单与按钮收紧，配合新框更紧凑。
    /// 【2026-12-28】14 → 18，配合放大后的按钮留匀呼吸位。</summary>
    const float PowerBtnGap       = 18f;
    const int   PowerBtnFontSize  = 24;
    /// <summary>按钮底图：与失败界面的 确定/取消 同一张（绿底圆角，文字浅黄）。</summary>
    const string PowerBannerBtnRes = "UI/Art/Common/确定按钮";
    /// <summary>框内标题（固定一句，正文随存档状态变）。
    /// 【2026-11-28 主人「战力不足改成提升战力 不要否定 多肯定」】原「战力不足」带否定意味，改正向表述。</summary>
    const string PowerBannerTitle = "提升战力";
    /// <summary>按钮文字（2026-11-28 主人拍板：点了回城并直接打开角色界面）。</summary>
    const string PowerBannerBtnText = "去提升";
    /// <summary>标题色：比正文更亮一档，拉开层级。</summary>
    static readonly Color PowerTitleColor = new Color(1f, 0.95f, 0.72f, 1f);
    /// <summary>「新功能」前缀色（2026-12-31）：亮青蓝，与下方暖金功能名区分。</summary>
    static readonly Color UnlockPrefixColor = new Color(0.55f, 0.88f, 1f, 1f);
    /// <summary>标题描边色（2026-12-28）：深紫褐，衬暖金白字；口径同 FeatureUnlockPopupUI。</summary>
    static readonly Color PowerTitleOutlineColor = new Color(0.22f, 0.10f, 0.30f, 1f);
    const float PowerTitleOutlineDistance = 2f;
    /// <summary>正文色：2026-12-28 提亮一档，与标题仍保持层次。</summary>
    static readonly Color PowerBodyColor  = new Color(1f, 0.91f, 0.66f, 1f);
    /// <summary>列间分隔线色：暗金半透明，只做视觉分栏。</summary>
    static readonly Color PowerSepColor   = new Color(0.79f, 0.64f, 0.15f, 0.45f);
    /// <summary>按钮文字色。
    /// 【2026-11-28 主人「按钮上的字不太明显换个颜色」】原「复活」钮同款浅黄（1, 0.98, 0.54）
    /// 压在绿底上几乎糊成一片 → 改成深褐 0.16/0.10/0.03：绿底上对比最强，也贴合界面的木金配色。
    /// 同款绿底钮在别处（复活/返回）仍用浅黄，这里只改「提升战力」框这颗，不联动。</summary>
    static readonly Color PowerBannerBtnTextColor = new Color(0.16f, 0.10f, 0.03f, 1f);
}
