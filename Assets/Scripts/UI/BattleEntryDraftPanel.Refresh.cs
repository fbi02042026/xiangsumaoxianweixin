using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 进关抽奖面板 partial —— 2026-10-18 由 BattleEntryDraftPanel.cs 纯位移拆出（无逻辑改动）
// 职责：刷新与点击（Refresh 价格/置灰/免费、抽奖与继续点击、清「新」标、锁抽）
public partial class BattleEntryDraftPanel
{
    /// <summary>
    /// 【2026-12-16 主人报「抽奖按钮暗了但按钮名字和抽奖数没跟着变」】引导局常驻灰时，
    /// 名称文字与价格数字随按钮一起变灰；恢复时读缓存原色原样还回，不永久覆盖主人调好的美术。
    /// 色值复用 <see cref="PurchasePriceStyle.BuyDisabledColor"/>（11-10 全界面统一禁用灰），不新造色。
    /// 与 <see cref="Refresh"/> 的 <c>_holdVisible</c> 判据同源，两条刷新路不打架。
    /// </summary>
    void ApplyGrayTint(DraftSlot s, bool gray)
    {
        Color tint = PurchasePriceStyle.BuyDisabledColor;
        // 只在「当前不是禁用灰」时缓存原色：防止某个调用顺序下先灰后缓存，把灰误当成美术原色再也还不回去。
        if (s.NameText != null)
        {
            if (!s.NameColorDefault.HasValue && s.NameText.color != tint) s.NameColorDefault = s.NameText.color;
            s.NameText.color = gray ? tint : (s.NameColorDefault ?? tint);
        }
        if (s.CostText != null)
        {
            if (!s.CostColorDefault.HasValue && s.CostText.color != tint) s.CostColorDefault = s.CostText.color;
            s.CostText.color = gray ? tint : (s.CostColorDefault ?? tint);
        }
    }

    /// <summary>
    /// 【2026-10-11 主人拍板】「再来一次」命中后<b>立刻</b>把按钮金额刷成免费，不重开面板。
    /// 主人原话：「抽中再来一次时 抽奖按钮上的金额变成免费一次」。
    /// 用 <see cref="Begin"/> 记下的同一组参数重刷，绝不在这里另算一套（与「抽完锁按钮」同一口径）。
    /// </summary>
    public void RefreshFreeLeft(long coins, int freeLeft)
        => Refresh(_lastRandomPrice, _lastFocusPrice, _lastCats, coins, freeLeft);

    /// <summary>
    /// 刷新价格与可用状态：池子空或币不够 → 置灰，绝不自动扣钱。
    /// <para>⚠ <paramref name="focusPrice"/> <b>已不再使用</b>（2026-10-07）：定向价改由循环里按
    /// <c>slot.Cat</c> 各自的币种算（佣兵 = 佣兵币价，装备 / 技能 = 抽奖币价），
    /// 参数保留只是为了不动三个调用点的签名。<paramref name="coins"/> 只用于「普通」随机按钮。</para>
    /// </summary>
    void Refresh(int randomPrice, int focusPrice, List<DraftCategory> cats, long coins, int freeLeft = 0)
    {
        // 记下这一组参数：抽完锁按钮时要按同一组重刷，绝不另算一套（2026-10-06）
        _lastRandomPrice = randomPrice;
        _lastFocusPrice = focusPrice;
        _lastFreeLeft = freeLeft;
        _lastCoins = coins;
        _lastCats = cats;

        // 【2026-10-21 主人拍板「抽奖数都在顶部」】原按钮上方 _poolChipText 刷新已拆，
        // 余额显示只在顶栏 DraftDisplay（NotifyPoolGoldChanged → BattleUI.UpdateDraftCoin）。

        // 2026-10-05：金币本开局送的免费抽 —— 还有额度时「普通」按钮上写「免费」，不看余额也能点。
        // 【2026-10-19 主人拍板】免费次数只惠及普通随机抽；三个定向（佣兵/装备/技能）永远按价扣币。
        // 🔴【2026-10-31 主人拍板「金币也不用了 改成剩余几次」】竞技场例外：四类按钮统一吃
        // 5 次额度、不吃金币 —— 价格位显示「剩余N次」，额度用完整排置灰（真源 = FreeDrawsLeft）。
        // 【2026-11-10 补】三个定向另受每场 1 次限制（真源 ActivityFocusLeft），抽过即变灰显示「-」。
        bool free = freeLeft > 0;
        bool arenaQuotaMode = BattleManager.Instance != null && BattleManager.Instance.IsArena;
        // 【2026-11-09 主人拍板「活动副本抽奖统一」】资源副本（金币/徽记/卷轴/礼物）全免费：
        // 所有抽奖（随机 + 三个定向）共用模式给的 5 次总名额，定向另受每类 1 次限制
        //（真源 SlotMachineSystem.ActivityFocusLeft）；名额用完即置灰，全程不显示币价/币图标/「还差N」。
        bool activityQuotaMode = BattleManager.Instance != null && BattleManager.Instance.IsResourceDungeon;
        for (int i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            if (s.Btn == null) continue;
            bool isRandom = !s.Cat.HasValue;
            bool has = isRandom || (cats != null && cats.Contains(s.Cat.Value));
            // 【2026-11-10】免费额度模式（资源副本 / 竞技场）的三个定向每场各限 1 次，抽过即不可再抽；
            // 付费模式恒 true（那里 ActivityFocusLeft 返回 0，不能拿它判，否则定向全锁死）。
            bool focusOk = isRandom || !(arenaQuotaMode || activityQuotaMode)
                           || SlotMachineSystem.ActivityFocusLeft(s.Cat.Value) > 0;
            bool slotFree = activityQuotaMode
                ? has && freeLeft > 0 && focusOk
                : free && (arenaQuotaMode ? focusOk : isRandom);
            // 价格与余额都按<b>各自币种</b>算：
            // 佣兵定向 = 佣兵币的价与余额；装备/技能定向 = 抽奖币的价与余额。
            int price = isRandom ? randomPrice : SlotMachineSystem.FocusPrice(s.Cat.Value);
            // 【2026-10-20 修·主人报「抽奖金币不足 直接就开始了」】余额一律用调用方传进来的
            // coins（= BattleManager.currentGold 局内抽奖币池）—— 真扣费唯一出口是
            // SpendBattleGold(currentGold)，面板判「买得起吗」必须跟它同一本账。
            // 旧写法走 SlotMachineSystem.Balance(FocusCurrency(cat)) = 局外存档金币，
            // 局外有钱 → 定向按钮没置灰，玩家一点 → BattleManager 查局内不够 → toast 后面板被收、直接开战。
            long wallet = coins;
            // 2026-10-06：本拍已抽完（引导局一次一抽）→ 全部置灰，玩家只剩「继续」可点。
            // 【2026-10-29 实时抽 CD】LiveMode 的 CD 进行中同样全部置灰（防连点，主人拍板 5 秒）。
            // 【2026-10-31 竞技场】额度模式下只认剩余次数（金币余额无关），用完即置灰。
            // 【2026-12-13 主人报「抽奖没有变灰」】引导局常驻态下四按钮恒灰：
            // KeepVisibleGrayedInternal 置灰后，每拍 Begin 的 Refresh 会按余额把 interactable 刷回 true
            //（_drawLocked 在 Begin 里被清），玩家抽的过程中看到的就是亮的。加这一道判据后
            // Refresh / RefreshLive / RefreshFromRunState 三条路在引导局统一保持灰，正式关不受影响。
            // 【2026-12-16】抽奖总开关关闭：按钮恒置灰（即使节点被隐藏，interactable 也保持 false，
            // 任何 anyClickable 判据都不会误判成可抽）
            bool on = SlotMachineDefs.RUN_DRAFT_ENABLED && !_holdVisible && !_drawLocked && !_cdActive && has
                      && (activityQuotaMode ? slotFree
                      : arenaQuotaMode ? (freeLeft > 0 && focusOk)
                      : (slotFree || wallet >= price));
            // 置灰交给 Button.interactable —— 它会按 disabledColor 作用在 icon 上；
            // 文字颜色仅在引导局常驻灰时跟着变（下方 ApplyGrayTint），其余情况仍是主人调好的美术。
            s.Btn.interactable = on;
            // 【2026-12-16】引导局常驻灰时名字 / 价格数字跟着按钮一起变灰（与下面「不足红」互斥，不叠加）。
            // 正式关 / 竞技场 _holdVisible=false → 原样还原主人调好的颜色，零影响。
            ApplyGrayTint(s, _holdVisible);
            if (s.NameText != null) s.NameText.text = Name(s.Cat);
            bool insufficient = !arenaQuotaMode && !activityQuotaMode && !slotFree && wallet < price;
            if (s.CostText != null)
            {
                // 【2026-10-18 主人拍板】免费抽按钮只写「免费」两字：后面不带次数（×N / 一次都不要），
                // 且「免费」要居中显示（见下方对齐处理）；有价数字仍按原样显示。
                // 【2026-11-09】资源副本用完的方向显示「-」（已置灰，无价可显）。
                s.CostText.text = !has ? "-"
                               : arenaQuotaMode ? (focusOk ? $"剩余{freeLeft}次" : "-")
                               : activityQuotaMode ? (slotFree ? "免费" : "-")
                               : slotFree ? "免费"
                               : price.ToString();
                // 【2026-10-18 主人拍板】「免费」居中；非免费恢复预制体原对齐（懒缓存，不永久覆盖美术）。
                if (!s.CostAlignDefault.HasValue) s.CostAlignDefault = s.CostText.alignment;
                s.CostText.alignment = slotFree ? TextAnchor.MiddleCenter : s.CostAlignDefault.Value;
                // 【2026-10-13 #7】币不够：价格数字变红；够了恢复主人调好的原色（懒缓存，不永久覆盖）。
                // 【2026-12-16】引导局常驻灰优先于「不足红」：上面 ApplyGrayTint 已写灰，这里只在非灰态叠红。
                // 原色懒缓存已并入 ApplyGrayTint，不再重复写以免把灰态色误缓存成原色。
                if (!_holdVisible && insufficient) s.CostText.color = new Color(1f, 0.42f, 0.42f);
                PurchasePriceStyle.Apply(s.CostText);   // 2026-11-08：抽取消耗统一描边；默认不动颜色，不覆盖美术
            }
            // 【2026-10-13 #7】币不够：价格下方红字「还差 N」（与价格数字三态互斥思路一致）。
            if (s.ShortfallText != null)
            {
                bool showSf = insufficient && has && !_holdVisible;   // 引导局常驻灰：按钮都点不动，不弹「还差N」红字
                s.ShortfallText.gameObject.SetActive(showSf);
                if (showSf) s.ShortfallText.text = $"还差 {price - wallet}";
            }
            // 免费抽不扣任何币 → 货币图标跟着一起隐（要改成「一直显示」只改这一处）。
            // 竞技场额度模式全程不显示货币图标（不吃金币，主人 2026-10-31 拍板）。
            if (s.CoinIcon != null)
            {
                bool showIcon = has && !slotFree && !arenaQuotaMode && !activityQuotaMode && s.CoinIcon.sprite != null;
                if (s.CoinIcon.gameObject.activeSelf != showIcon)
                    s.CoinIcon.gameObject.SetActive(showIcon);
            }
        }
    }

    /// <summary>
    /// 【2026-12-13 主人报「刚上来的时候抽奖按钮显示的数字不对，后来才刷新」】
    /// 按本局<b>真实现状</b>（价 / 余额 / 免费额度 / 可抽类别）刷一次按钮，不要求任何模式已就绪。
    /// <para>根因：<see cref="Build"/> 只落显隐与几何，从没写过价格 —— 按钮此刻显示的是预制体里的
    /// 示例文字，要等 <c>Begin</c> / <c>BeginLive</c> 才刷成真价。按钮既然一建出来就可见
    /// （正式关默认展开 / 引导局常驻），就必须在 Build 末尾先写一遍。</para>
    /// <para>四大参数与 <c>RefreshLive</c> 同一份出口（<see cref="SlotMachineSystem"/> + <c>currentGold</c>），
    /// 不另算一套；不复制 RefreshLive 的 <c>_liveMode</c> 门槛与竞技场顶栏那半段（Build 时还没有模式）。</para>
    /// </summary>
    internal void RefreshFromRunState()
    {
        var bm = BattleManager.InstanceQuiet;
        if (bm == null) return;
        Refresh(SlotMachineSystem.DrawPrice(), SlotMachineSystem.DrawFocusPrice(),
                SlotMachineSystem.AvailableCategories(), bm.currentGold, SlotMachineSystem.FreeDrawsLeft());
    }

    /// <summary>
    /// 【2026-12-13 主人拍板「引导局全程显示按钮」】把四个抽奖按钮统一置灰 / 恢复可点，
    /// <b>不</b>改价格与余额的<b>数值</b> —— 用在「还没进抽奖拍」和「本拍已抽完」这两种没有 Refresh 参数的时刻。
    /// <para>置灰语义与 <see cref="Refresh"/> 一致：<c>Button.interactable</c> + 名称/价格文字一起走统一禁用灰
    ///（2026-12-16 补，主人报「按钮暗了但名字和抽奖数没跟着变」），不另开第二套灰色/遮罩。
    /// 进抽奖拍时 <see cref="Begin"/> 的 Refresh 会按真实余额覆盖回正确状态。</para>
    /// <para>⚠ 只给常驻显示用（引导局）；正式关 / 裂隙的置灰仍走 <c>_drawLocked</c> + Refresh。</para>
    /// </summary>
    internal void SetSlotsGray(bool gray)
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            if (s.Btn != null) s.Btn.interactable = !gray;
            ApplyGrayTint(s, gray);   // 名字 + 价格数字跟着按钮一起变灰 / 复原
        }
    }

    void OnDraftClicked(int idx)
    {
        // 🔴【2026-10-29 主人拍板·实时抽改版】LiveMode 下按钮直连 BattleManager.TryLiveDraw：
        // 点抽即抽、不冻结、立即生效（防连点 CD / 扣币 / 保底全在 BattleManager 侧统一管）。
        // 不走旧面板的 _onPick 回调链（那是 Begin/倒计时/继续那套，裂隙与引导局还在用）。
        if (_liveMode)
        {
            if (idx < 0 || idx >= _slots.Count) return;
            // 【2026-10-31 主人拍板】点了抽奖 → 「币够了没抽」引导立刻收掉、本场不再弹
            //（不等出货结果；就算这一抽没生效，也不再追着提示）
            _liveDrawnThisStage = true;
            _liveDrawHintTimer = 0f;
            if (_liveDrawHintShown)
            {
                _liveDrawHintShown = false;
                TutorialHintUI.Instance?.Hide();
            }
            BattleManager.Instance?.TryLiveDraw(_slots[idx].Cat);
            return;
        }
        if (!_draftActive || idx < 0 || idx >= _slots.Count) return;
        _comboCount++;            // 【2026-10-13 #9】每点一次抽奖 +1
        RefreshCombo();
        // 【2026-10-18 二次拍板】玩家抽了：收掉当前手指（可能还指着抽奖按钮）、重走 5 秒计时——
        // 抽完后又间隔 5 秒无操作，才再指引点「继续」；不是抽完立刻切目标。
        _hasDrawnThisPanel = true;
        RestartIdleTimerKeepState();
        var cb = _onPick;
        var cat = _slots[idx].Cat;
        cb?.Invoke(cat);
    }

    /// <summary>
    /// 玩家抽了：收掉当前手指、重走 5 秒计时（不清 _hasDrawnThisPanel，归零后按「抽过」口径指「继续」）。
    /// 引导局不启这套（新手引导还是原来的设计，与 RestartIdleGuide 同一口径）。
    /// </summary>
    void RestartIdleTimerKeepState()
    {
        var bm = BattleManager.Instance;
        if (bm != null && bm.IsTutorialRun) return;
        StopIdleGuide();
    }

    void OnContinueClicked()
    {
        DoContinue();
    }

    /// <summary>
    /// 「继续」的<b>唯一出口</b> —— 玩家点按钮、倒计时归零，两条路都走这里。
    /// <para>2026-10-06 主人拍板：抽完奖励<b>不许自动继续</b>，必须有明确动作；
    /// 倒计时只是「玩家挂着不动」的兜底，不是第二条流程。</para>
    /// </summary>
    void DoContinue()
    {
        // 🔴【2026-10-29 主人拍板·实时抽改版】LiveMode 的「继续」= 开始战斗（进关阶段手动开打）：
        // 点一次即失效（_onFight 清空防重复触发首波），抽奖按钮**保持常显**（战斗中实时抽）。
        if (_liveMode)
        {
            if (_onFight == null) return;
            var liveCb = _onFight;
            _onFight = null;
            if (_continueBtn != null) _continueBtn.gameObject.SetActive(false);
            ClearNewLootBadges();
            liveCb?.Invoke();
            return;
        }
        if (!_draftActive) return;
        StopContinueCountdown();
        // 【2026-10-06 主人拍板】点「继续」→ 本拍抽奖打上的「新」标记一次性清掉，角标跟着消失。
        ClearNewLootBadges();
        var cb = _onFight;
        cb?.Invoke();
    }

    /// <summary>
    /// 【2026-10-06 主人拍板】清「新」的<b>唯一出口</b>：玩家点「继续」、倒计时归零两条路都走
    /// <see cref="DoContinue"/> → 这里。别处一律不许清，免得「新」字提前消失（或永远不消失）。
    /// <para>顺序不能反：<b>先清标记，再刷 UI</b> —— 反了刷出来的还是带标记的那一版。</para>
    /// <para>没有标记就什么都不做（不无故刷 UI）。</para>
    /// </summary>
    void ClearNewLootBadges()
    {
        if (NewLootMarks.Count <= 0) return;
        NewLootMarks.ClearAll();
        var ui = BattleUI.Instance;
        if (ui == null) return;
        ui.UpdateRunSkillSlots();
        ui.UpdateMercSkillSlots();
        ui.UpdateEquipQuickSlots();
    }

    /// <summary>
    /// 抽完之后锁住抽奖按钮（<b>只置灰，不动显隐 / 不动美术</b>），这一拍玩家只剩「继续」可点。
    /// 正式关连抽本身就是玩法 → <b>不要拿它锁「抽完一拍」</b>（主人 2026-10-06：正式关抽完也要点继续，但还能接着抽）。
    /// 【2026-11-14】进关剧情冻结是另一回事：由 BattleStartSequenceCoroutine 在进关第一帧锁、剧情播完解锁，
    /// 同一出口、同一语义（不让点抽），不新增第二个开关。
    /// </summary>
    public void SetDrawLocked(bool locked)
    {
        _drawLocked = locked;
        // 【2026-11-14】LiveMode（常显实时抽）下 _draftActive 恒为 false（BeginLive 置的），
        // 只写字段不刷新的话四个按钮仍是可点态 —— 进关剧情冻结等于没冻。
        // 走 RefreshLive 现算出价/余额同一口径，不另算一套。
        if (_liveMode) { RefreshLive(); return; }
        if (!_draftActive) return;
        // 按上一次 Refresh 的同一组参数重刷，不另算一套
        Refresh(_lastRandomPrice, _lastFocusPrice, _lastCats, _lastCoins, _lastFreeLeft);
    }

}
