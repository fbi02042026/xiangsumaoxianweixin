using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 战斗结果界面 partial —— 胜利/复活选择/竞技场失败演出与结算流程（纯位移拆出，无逻辑改动）
public partial class BattleResultScreenUI
{
    /// <summary>
    /// 【2026-10-25 主人拍板】胜利新时间轴：弹出胜利节点（中部）→ 上移到预制体拍板位（≈250，
    /// 读预制体值不写死）→ 奖励 Panel 淡入（0→1）→ 等点【确定】或点任意处跳过 → 淡出 → onDone
    /// （确认与跳过同一个出口，结算 → 回冒险界面链照旧）。全程 unscaled（战斗结束可能定格/慢动作）。
    /// </summary>
    IEnumerator CoPlayVictory()
    {
        Vector3 baseScale = _victoryNode.localScale;      // 读预制体基准值只做倍乘（铁律 2/32，不写死 1）
        Vector2 targetPos = _victoryRt.anchoredPosition;  // 拍板位读预制体（≈上移到250），代码不写死
        _victoryRt.anchoredPosition = new Vector2(targetPos.x, 0f);   // 从中部弹出（只动 y，纵向必要介入；x 不碰）

        // 段一：淡入 + 胜利图弹出（【2026-10-31 主人拍板】从小(0.5)放大到峰值 1.15 再回原大小(1)，
        // 两段线性、全程 InDur=0.28s 跑完 —— 快节奏，过冲比原 EaseOutBack 更看得出来）
        float t = 0f;
        while (t < InDur && !_skipped)
        {
            t += Dt();
            float k = Mathf.Clamp01(t / InDur);
            _cg.alpha = k;
            float s = k < VictoryPopUpFrac
                ? Mathf.Lerp(0.5f, VictoryPopPeak, k / VictoryPopUpFrac)
                : Mathf.Lerp(VictoryPopPeak, 1f, (k - VictoryPopUpFrac) / (1f - VictoryPopUpFrac));
            _victoryNode.localScale = baseScale * s;
            yield return null;
        }
        _cg.alpha = 1f;
        _victoryNode.localScale = baseScale;

        // 段一点五：停顿 —— 【2026-10-29 主人拍板「先出来胜利图片 有个停顿在上移出现物品框」】
        // 胜利图独自停留一拍，再开始上移 + 奖励 Panel 淡入（点任意处跳过仍有效）
        t = 0f;
        while (t < VictoryHoldDur && !_skipped)
        {
            t += Dt();
            yield return null;
        }

        // 段二：上移到拍板位
        if (targetPos.y > 1f)
        {
            t = 0f;
            while (t < MoveUpDur && !_skipped)
            {
                t += Dt();
                float k = Mathf.Clamp01(t / MoveUpDur);
                _victoryRt.anchoredPosition = new Vector2(targetPos.x, Mathf.Lerp(0f, targetPos.y, k));
                yield return null;
            }
            _victoryRt.anchoredPosition = targetPos;
        }

        // 段三：奖励 Panel 淡入（默认 0 → 1，拍板口径）
        if (_rewardCg != null)
        {
            t = 0f;
            while (t < RewardInDur && !_skipped)
            {
                t += Dt();
                _rewardCg.alpha = Mathf.Clamp01(t / RewardInDur);
                yield return null;
            }
            _rewardCg.alpha = 1f;
        }

        // 【2026-11-12 主人拍板「奖励展示完再弹升级窗」】奖励 Panel 淡入完成后回调
        //（FinishStageAfterPortalReached 传 LevelUpPopup.FlushPending）：升级窗(996)盖在本界面(985)上，
        // 点黑幕逐级看完才露出本界面继续点确定/下一关。
        // 【2026-11-14 修误点】奖励演完前的点任意处已在 Skip() 里作废，故此处 _skipped 恒为 false，
        // 升级窗一定在本界面上弹出并看完，不会再退化成「跳过→回城后弹到冒险界面」。
        if (!_skipped)
            _onRewardsShown?.Invoke();
        // 【2026-12-15 主人拍板「新功能开启是单独的界面」】独立弹窗展示，不再嵌在奖励面板里。
        // 【2026-12-29 主人拍板「结算界面只弹新功能开启，不要引导手/指路气泡」】
        // 旧版「回角色界面开启宠物上阵」指路气泡（锚确定按钮 + 引导手）已下线：
        // 时序改为 战斗胜利 → 新功能开启弹窗 → 玩家升级（升级窗底部加一行「新功能·宠物系统」）
        // → 回城后再出佣兵上阵那种气泡指路（PetFeatureGuideDriver 接管）。
        // 【2026-12-31 主人拍板「这个界面回城后再弹，先升级窗弹完关闭后再弹新功能」】
        // 结算页不再即时弹功能窗：只把文案存进挂起队列（QueuePendingUnlockText），
        // 回城后由 TownFeatureUnlockDriver 在升级窗全部看完关闭后再统一弹出（动效因此不再被升级窗压在底下播完）。
        QueuePendingUnlockText();
        // 奖励演完 → 放开「点任意处跳过」（之后照旧可跳过收窗）；升级窗显示期间仍由 Skip() 挡住。
        _blockEarlySkip = false;

        // 段四：等【确定】或点击任意处跳过（不自动收 —— 奖励要看清）
        while (!_confirmed && !_skipped)
            yield return null;

        // 段五：淡出 → 销毁 → onDone（回冒险界面链照旧）。
        // 跳过走缩短版；从当前 alpha 归位再淡（中途跳过不闪帧，同旧 CoPlay 口径）
        _victoryNode.localScale = baseScale;
        float outDur = _skipped ? SkipOutDur : OutDur;
        float startAlpha = _cg.alpha;
        t = 0f;
        while (t < outDur)
        {
            t += Dt();
            float k = Mathf.Clamp01(t / outDur);
            _cg.alpha = Mathf.Lerp(startAlpha, 0f, k);
            yield return null;
        }
        _cg.alpha = 0f;
        _finished = true;
        Destroy(gameObject);
        // 【2026-11-12 主人拍板「下一关」】点了【下一关】走 _onNextStage（ContinueToNextStageInPlace：
        // 不回城，黑底字幕直进）；确定/跳过照旧 _onDone（回城链）。失败/选择/竞技场模式不设 _onNextStage。
        if (_nextStageChosen) _onNextStage?.Invoke();
        else _onDone?.Invoke();
    }

    /// <summary>
    /// 失败选择模式：摆失败节点（不接跳过）+ 接主人手摆的预制钮 + 开播等抉择。
    /// 【2026-10-25 主人拍板「战斗失败按我摆的按钮」】双钮 = 失败节点下的「确定」（右，钻石 icon +
    /// 价格文本，语义=复活）/「取消」（左，文本「返回」，语义=放弃）——改用预制钮，
    /// 2026-10-25 早前的运行时建钮方案（BuildChoiceButton）整段删除。预制体里两钮只有 Image
    /// 没挂 Button → 运行时补 Button（transition None 不改观感，先例 = SpeechBubbleTalker
    /// EnsureBoardPokeButton），只接线与同步价格文本，摆位/图标/字体一律以预制体为准（铁律 32）。
    /// </summary>
    public void PlayChoice(int revivePrice, Func<bool> onRevive, Action onGiveUp,
        string reviveLabel = null, bool useAdIcon = false)
    {
        _choiceMode = true;
        _onRevive = onRevive;
        _onGiveUp = onGiveUp;
        BattleResultScreen._activeChoice = this;   // 广告异步回调收窗用（ForceCloseChoice）

        UICanvasSetup.ApplyPopup(GetComponent<Canvas>(), GameConfig.UiSort.BattleResult);

        var rootT = transform.Find("Root");
        var panelT = rootT != null ? rootT.Find("Panel") : null;
        _panel = panelT as RectTransform;
        var showNode = panelT != null ? panelT.Find("失败") : null;
        var hideNode = panelT != null ? panelT.Find("胜利") : null;
        if (rootT == null || _panel == null || showNode == null || hideNode == null)
        {
            Debug.LogError("[BattleResultScreen] 预制体缺 Root/Panel/失败/胜利 节点，跳过复活选择直接死亡收尾");
            Destroy(gameObject);
            onGiveUp?.Invoke();
            return;
        }
        ShiftPanelUp(_panel);   // 【2026-11-01 主人拍板】整体上移 40
        BindSprite(showNode, victory: false);
        showNode.gameObject.SetActive(true);
        hideNode.gameObject.SetActive(false);
        ShiftFailNodeUp(showNode as RectTransform);   // 【2026-10-31 主人拍板「战斗失败节点往上挪100」】

        // 选择模式：Dim 与失败大图上的钮一律不接「点击任意处」（防误触放弃复活机会）
        var dimBtn = rootT.Find("Dim") != null ? rootT.Find("Dim").GetComponent<Button>() : null;
        dimBtn?.onClick.RemoveAllListeners();
        var imgBtn = showNode.GetComponent<Button>();
        imgBtn?.onClick.RemoveAllListeners();

        // 双钮接线 = 主人手摆的预制钮：确定（右）= 复活（钻石 icon + 价格文本，主人口径按预制体观感），
        // 取消（左）= 返回（文本主人已写好「返回」）。缺钮 = 结构被改过，LogError 后直接死亡收尾（不兜底）。
        var confirmT = showNode.Find("确定");
        var cancelT = showNode.Find("取消");
        if (confirmT == null || cancelT == null)
        {
            Debug.LogError("[BattleResultScreen] 失败节点下缺 确定/取消 预制钮（预制体结构被改过？），跳过复活选择直接死亡收尾");
            Destroy(gameObject);
            onGiveUp?.Invoke();
            return;
        }
        WireChoiceButton(confirmT.gameObject, OnReviveClicked);
        WireChoiceButton(cancelT.gameObject, OnGiveUpClicked);
        // 【2026-10-31 主人拍板】复活选择窗的 确定/返回 钮放大 30%（与失败直出同一口径）
        EnlargeResultButton(confirmT);
        EnlargeResultButton(cancelT);
        // 【2026-11-28 主人拍板「失败了的话把新开功能那个框换成可提升战力的方式」】
        // 在双钮下方挂「提升战力」金框（内容按存档已开放系统自动挑 + 一颗「去提升」钮）。
        // 【2026-11-28 主人「这个框再往下 移到最下面」】已改为钉在屏幕底部，不再依赖按钮位置。
        BuildPowerUpBanner(showNode);
        // 价格文本同步真源（主人手摆格式「20复活」→ 用传入的 revivePrice，防预制体占位价过期）；
        // 广告档（2026-10-25 主人拍板）传 reviveLabel=「看广告复活」直接替换整段文案；
        // 【2026-10-29 主人拍板】广告档把确认钮上主人摆的钻石 icon **换成广告图**（AdIconUI：
        // 只换 sprite 不动位置/尺寸，preserveAspect 防变形，文字不挪 —— 不挡字），
        // 结掉 10-25 报过的「广告档下钻石 icon 观感不匹配」遗留；钻石档保持钻石 icon 原样。
        var priceLbl = confirmT.GetComponentInChildren<Text>(true);
        if (priceLbl != null)
        {
            priceLbl.text = reviveLabel ?? $"{revivePrice}复活";
            PurchasePriceStyle.Apply(priceLbl);   // 2026-11-08：复活价格统一描边（文字色仍是预制体摆的）
        }
        // 【2026-11-28 主人「我说的一共有多少钻石要放到按钮上面的text 不要放到按钮里面」】
        // 余额提示独立成一条 Text，挂在复活钮正下方（父级 = 复活钮，跟着它的缩放/位置走）；
        // 按钮里只留「{价}复活」主价签。广告档没有钻石消耗 → 不显示余额。
        if (string.IsNullOrEmpty(reviveLabel))
            BuildReviveHaveLabel(confirmT);
        if (useAdIcon)
        {
            if (!AdIconUI.Apply(confirmT))
                Debug.LogError("[BattleResultScreen] 复活钮广告图贴不上（见上一条 Error），广告档维持文字态");
        }

        _cg = gameObject.AddComponent<CanvasGroup>();
        _cg.alpha = 0f;
        // 【2026-10-31 主人拍板】失败选择窗（复活/返回）同样先播失败曲（战斗 BGM 由 GameSting 淡出，
        // 复活成功回战斗时 OnDestroy 里恢复战斗曲）
        GameSting.PlayBattleResult(false, this);
        StartCoroutine(CoPlayChoice());
    }

    /// <summary>给主人手摆的预制钮补 Button 并接线（预制体里只有 Image；transition None 不改观感；
    /// 预制体若日后自己挂了 Button，原样复用只重绑回调）。</summary>
    static void WireChoiceButton(GameObject go, UnityEngine.Events.UnityAction action)
    {
        var btn = go.GetComponent<Button>() != null ? go.GetComponent<Button>() : go.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
    }

    /// <summary>
    /// 【2026-11-28 主人「我说的一共有多少钻石要放到按钮上面的text 不要放到按钮里面」】
    /// 复活钮正下方挂一条余额提示「共 N 钻」：父级 = 复活钮（跟着 1.3 倍缩放与摆位走），
    /// 顶对齐 + 顶边距按钮底边 <see cref="ReviveHaveGapY"/>；按钮内只剩「{价}复活」主价签。
    /// 数值走 <see cref="ResourceWallet"/> 钻石真源，与扣费同源；raycastTarget=false 不挡点击。
    /// </summary>
    void BuildReviveHaveLabel(Transform confirmT)
    {
        if (confirmT == null) return;
        var old = confirmT.Find(ReviveHaveLabelName);
        if (old != null) Destroy(old.gameObject);   // 幂等：重复调用不叠字

        long have = 0;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data != null) have = ResourceWallet.Get(data, ResourceWallet.ResourceType.Diamond);

        var go = new GameObject(ReviveHaveLabelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(confirmT, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);   // 按钮底边中点为锚
        rt.pivot = new Vector2(0.5f, 1f);                       // 文字顶边对齐锚点
        rt.sizeDelta = new Vector2(ReviveHaveLabelW, ReviveHaveFontSize + 8f);
        rt.anchoredPosition = new Vector2(0f, -ReviveHaveGapY);

        var t = go.GetComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = ReviveHaveFontSize;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = ReviveHaveColor;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.text = "共" + have + "钻";
        PurchasePriceStyle.Apply(t);   // 压在大图上，统一描边保证可读
    }

    /// <summary>复活钮上方余额提示的节点名（重建时按名字清旧节点）。</summary>
    const string ReviveHaveLabelName = "钻石总数";

    /// <summary>
    /// 竞技场失败·仅返回（2026-10-31 主人拍板）：失败图 + 【取消】钮（文本主人已写好「返回」）一个出口。
    /// · 【确定】（复活钮）整颗隐藏 —— 竞技场没有复活（ArenaBattleMode.OffersRevive=false 同拍板）；
    /// · Dim / 失败大图一律不接「点击任意处跳过」（旧 holdUntilTap 点任意处回城口径作废）；
    /// · 缺【取消】钮 = 预制体结构被改过，LogError 后退回 Dim 点击收尾（出口必须留一个，不锁死玩家）。
    /// </summary>
    public void PlayArenaFailure(Action onReturn)
    {
        _arenaReturn = onReturn;

        UICanvasSetup.ApplyPopup(GetComponent<Canvas>(), GameConfig.UiSort.BattleResult);

        var rootT = transform.Find("Root");
        var panelT = rootT != null ? rootT.Find("Panel") : null;
        _panel = panelT as RectTransform;
        var showNode = panelT != null ? panelT.Find("失败") : null;
        var hideNode = panelT != null ? panelT.Find("胜利") : null;
        if (rootT == null || _panel == null || showNode == null || hideNode == null)
        {
            Debug.LogError("[BattleResultScreen] 预制体缺 Root/Panel/失败/胜利 节点，竞技场失败界面不播直接收尾");
            Destroy(gameObject);
            onReturn?.Invoke();
            return;
        }
        ShiftPanelUp(_panel);   // 【2026-11-01 主人拍板】整体上移 40
        BindSprite(showNode, victory: false);
        showNode.gameObject.SetActive(true);
        hideNode.gameObject.SetActive(false);
        ShiftFailNodeUp(showNode as RectTransform);   // 【2026-10-31 主人拍板「战斗失败节点往上挪100」】

        // 唯一出口 = 主人手摆的【取消】钮（文本「返回」）；【确定】（复活钮）整颗隐藏
        var confirmT = showNode.Find("确定");
        if (confirmT != null) confirmT.gameObject.SetActive(false);
        var cancelT = showNode.Find("取消");
        if (cancelT == null)
        {
            Debug.LogError("[BattleResultScreen] 失败节点下缺【取消】预制钮（预制体结构被改过？），退回 Dim 点击收尾");
            var dimT = rootT.Find("Dim");
            if (dimT == null)
            {
                Debug.LogError("[BattleResultScreen] Dim 也没有，竞技场失败界面无出口，直接收尾");
                Destroy(gameObject);
                onReturn?.Invoke();
                return;
            }
            WireChoiceButton(dimT.gameObject, OnArenaReturnClicked);
        }
        else
        {
            WireChoiceButton(cancelT.gameObject, OnArenaReturnClicked);
            EnlargeResultButton(cancelT);   // 【2026-10-31 主人拍板】竞技场失败【返回】钮放大 30%
            // 【2026-11-01 主人报「按钮歪了」】竞技场失败只剩【返回】一颗钮：预制体里 取消x=-124/确定x=+129
            // 是双钮对称摆位，【确定】隐藏后单钮留在左位不居中 → x 归 0（只动 x，y/缩放/尺寸不动；
            // 先例 = 胜利确定钮「分享过后 x 归中」同文件同手法）。复活选择窗双钮态不走此处，不受影响。
            if (cancelT is RectTransform cancelRt)
                cancelRt.anchoredPosition = new Vector2(0f, cancelRt.anchoredPosition.y);
            // Dim 不接跳过：失败只有「返回」一个出口（拍板口径）
            var dimBtn = rootT.Find("Dim") != null ? rootT.Find("Dim").GetComponent<Button>() : null;
            if (dimBtn != null) dimBtn.onClick.RemoveAllListeners();
            var imgBtn = showNode.GetComponent<Button>();
            if (imgBtn != null) imgBtn.onClick.RemoveAllListeners();
        }

        _cg = gameObject.AddComponent<CanvasGroup>();
        _cg.alpha = 0f;
        GameSting.PlayBattleResult(false, this);
        StartCoroutine(CoPlayArenaFailure());
    }

    void OnArenaReturnClicked()
    {
        if (_arenaReturned) return;
        _arenaReturned = true;
    }

    /// <summary>竞技场失败时间轴：淡入弹出 → 等【返回】 → 淡出 → onReturn（toast 扣分 + 回城 + 重开竞技场弹窗）。</summary>
    IEnumerator CoPlayArenaFailure()
    {
        Vector3 baseScale = _panel.localScale;   // 读预制体基准值只做倍乘（铁律 2/32，不写死 1）

        // 段一：淡入 + 弹出（与失败直出同一手感）
        float t = 0f;
        while (t < InDur)
        {
            t += Dt();
            float k = Mathf.Clamp01(t / InDur);
            _cg.alpha = k;
            _panel.localScale = baseScale * Mathf.Lerp(0.5f, 1f, BackOut(k));
            yield return null;
        }
        _cg.alpha = 1f;
        _panel.localScale = baseScale;

        // 段二：等玩家点【返回】（唯一出口，不自动收）
        while (!_arenaReturned)
            yield return null;

        // 段三：淡出 → 销毁 → onReturn
        t = 0f;
        while (t < OutDur)
        {
            t += Dt();
            _cg.alpha = 1f - Mathf.Clamp01(t / OutDur);
            yield return null;
        }
        _cg.alpha = 0f;
        _finished = true;
        Destroy(gameObject);
        _arenaReturn?.Invoke();
    }

    void OnReviveClicked()
    {
        if (_chosen) return;
        // 返回 false = 未立即复活（钻石不足 toast 已提示 / 广告档拉起中，异步回调成功走 ForceCloseChoice）
        // → 界面停留，可再点或点【返回】
        if (_onRevive == null || !_onRevive()) return;
        _chosen = true;
        _choseGiveUp = false;
    }

    void OnGiveUpClicked()
    {
        if (_chosen) return;
        _chosen = true;
        _choseGiveUp = true;
    }

    /// <summary>
    /// 广告核验通过后的强制收窗（2026-10-25 广告版）：等效「复活钮点击成功」——
    /// 置 _chosen 走正常淡出、不触发 onGiveUp（死亡收尾），战斗由 BattleManager.DoReviveHero 恢复。
    /// 仅选择模式且尚未选定时有意义；其余情况静默忽略（调用方有 _reviveChoiceOpen 前置守卫）。
    /// internal：唯一调用方 = 同文件 BattleResultScreen.ForceCloseChoice（广告回调收窗单一出口）。
    /// </summary>
    internal void ForceCloseReviveChosen()
    {
        if (!_choiceMode || _chosen) return;
        _chosen = true;
        _choseGiveUp = false;
    }
}
