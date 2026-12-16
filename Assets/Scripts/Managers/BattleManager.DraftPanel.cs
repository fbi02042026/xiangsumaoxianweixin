using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 战斗编排器 partial —— 2026-11-30 由 BattleManager.Settlement.cs 纯位移拆出（手法 B，无逻辑改动）：进关抽奖面板 + 待继续辅助 + 引导底框
public partial class BattleManager
{
    #region 进关抽奖面板
    /// <summary>
    /// 进关抽奖（2026-09-29 第二版）：面板在开战前**常驻**，四个按钮（随机 / 佣兵 / 装备 / 技能）。
    ///
    /// · 点四个按钮之一 = **买**：扣抽奖币，立刻出 1 张结果并生效、弹提示，**不弹三选一**。
    ///   玩家买的是「结果」不是「选择」，所以一秒都不等（抽奖就图个快）。
    /// · 「再来一次」触发 = **送**：免费老虎机走个形式 → 弹该类型的三选一，玩家在这里才做选择。
    /// · 只要抽奖币够就能一直抽；点「开始战斗」或超时才关面板开打。
    ///
    /// 🔴 战斗一开始必须完全隐藏抽奖面板 —— 战斗画面里只留战斗，不留任何抽奖入口。
    /// 这里在循环结束后统一调 <see cref="BattleEntryDraftPanel.Hide"/> 兜底，不管从哪条路退出。
    ///
    /// 引导关（Rules.GuideEntryDraft）开局会圈住「随机抽奖」按钮强制引导一次，抽完收起提示，
    /// 之后按 TutorialDirector 的既有节拍一步一步走。
    /// 由 <see cref="CoPreBattleStoryThenFirstWave"/> 在「剧情播完之后、首波之前」调用。
    /// </summary>

    /// <summary>
    /// 最近一抽「到底获得了什么」的文案（<see cref="CoInstantPick"/> 发奖成功后写入）。
    ///
    /// <para>为什么要单独存一份：<c>CoInstantPick</c> 是协程、拿不到返回值，
    /// 而 <see cref="WaitForContinue"/> 的硬引导文案必须<b>带上这件东西的名字</b> ——
    /// 只弹一句「奖励到手了」玩家根本不知道自己拿到了啥（2026-10-06 主人反馈）。</para>
    /// <para>为什么不能只靠 Toast：Toast 会被硬引导遮罩盖住 / 一闪而过，等于没提示。</para>
    /// </summary>
    string _lastDrawRewardMsg;

    /// <summary>
    /// 【2026-10-06 主人拍板】抽完奖励<b>不许自动继续</b> —— 引导局 / 正式关一律等玩家点「继续」。
    ///
    /// <para>· <paramref name="lockDraw"/> = true：这一拍不能再抽（引导局一次一抽、中途抽一次一抽）。<br/>
    /// · <paramref name="guideText"/> = null：不弹硬引导（正式关玩家自己知道点「继续」）。<br/>
    /// · 面板上跑 <c>BattleEntryDraftPanel.ContinueCountdownSec</c> 秒倒计时，
    ///   归零自动当作玩家点了继续 —— 只做「挂着不动」的兜底，不是第二条流程。</para>
    /// </summary>
    /// <summary>
    /// 「等玩家点继续」那句引导的<b>前半段</b> —— 必须是「这一抽拿到了什么」，
    /// 不能只是「奖励到手了」（2026-10-06 主人反馈）。
    /// <para>拿不到记录说明发奖链路没走到，按铁律 14 打 Error 报出来，不静默糊一句。</para>
    /// </summary>
    string RewardTip()
    {
        if (string.IsNullOrEmpty(_lastDrawRewardMsg))
        {
            Debug.LogError("[BattleManager] 要弹「奖励到手」却没记下获得了什么 —— 玩家看不到奖励内容");
            return "奖励到手了";
        }
        return _lastDrawRewardMsg;
    }

    IEnumerator WaitForContinue(bool lockDraw, string guideText, System.Func<bool> isDone)
    {
        var panel = BattleEntryDraftPanel.Instance;
        if (panel == null) yield break;      // 面板都没了就没得等，直接放玩家走（绝不卡死）

        if (lockDraw) panel.SetDrawLocked(true);
        if (!string.IsNullOrEmpty(guideText))
        {
            // 【2026-10-13 修「引导三拍中途抽，点继续卡死」】
            // 引导局倒计时被冻住、只靠玩家点「继续」推进；若硬遮罩与「继续」按钮存在坐标偏移，
            // 按钮会被暗带盖住、点击被吞 → 永久卡（只能干等 300s 兜底）。
            // 引导局的「继续」引导改用<b>软引导</b>（不挡点击）：手指照常指向「继续」，
            // 但按钮始终可直接点，杜绝卡死。正式关仍走硬遮罩 + 倒计时自动继续（不受影响）。
            if (IsTutorialRun)
                TutorialHintUI.Ensure().Show(guideText, panel.ContinueButtonRect, -1f);
            else
                TutorialHintUI.Ensure().ShowHard(guideText, panel.ContinueButtonRect);
        }
        // 【2026-10-06 主人二次拍板】这里<b>不再起表</b> —— 倒计时早在面板弹出（Begin）那一刻就开走了，
        // 抽奖/结算期间被冻住，到这里只是<b>解冻接着走剩下的秒数</b>。
        // 原写法在这里 StartContinueCountdown() = 抽完又把 30s 补满，玩家看到的正是
        // 「怎么还是抽完才开始计时」。
        //
        // 【2026-10-08 主人拍板】引导局**全程不催**：倒计时保持冻住，玩家想看多久看多久，
        // 只有他自己点「继续」才往下走。正式关照常解冻、接着走剩下的秒数（30s 总预算是正式关的玩法）。
        if (!IsTutorialRun)
            panel.SetCountdownPaused(false);

        // 300s 只是异常兜底（倒计时本身会先归零走 DoContinue）
        // 【2026-10-18】局已收尾（撤离/死亡）→ 当场退场，不再等（面板收起后 choice 永远不会变）
        float guard = 0f;
        while (!isDone() && guard < 300f && !_runClosed)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }
        TutorialHintUI.Instance?.Hide();
    }

    /// <summary>抽奖引导底框（主人给的「像素风空白对话框指针」，Resources/UI/Art/Common/）。
    /// 静态缓存一次，重复 Show 不重复 Load。导入类型不是 Sprite 时回退 Texture2D 建 Sprite
    /// （同 BattleWaveAnnounceUI.SpriteFromTexture 先例），真机不至于空底框。</summary>
    static Sprite _draftHintBubble;

    /// <summary>抽奖引导底框（「像素风空白对话框指针」）。<c>public</c>：LiveMode 战斗内那条
    /// 「币够了没抽」引导（<c>BattleEntryDraftPanel.TickLiveDrawHint</c>）也要用同一张图，
    /// 图片加载仍只在这里一份，不另开第二条加载路径。</summary>
    public static Sprite DraftHintBubble
    {
        get
        {
            if (_draftHintBubble != null) return _draftHintBubble;
            _draftHintBubble = Resources.Load<Sprite>("UI/Art/Common/像素风空白对话框指针");
            if (_draftHintBubble == null)
            {
                var tex = Resources.Load<Texture2D>("UI/Art/Common/像素风空白对话框指针");
                if (tex != null)
                    _draftHintBubble = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f), 100f);
            }
            return _draftHintBubble;
        }
    }

    IEnumerator CoStageEntryDraft()
    {
        // 【2026-12-16 主人拍板「局内取消抽奖」】抽奖总开关关闭：进关抽奖面板一律不弹、直接开打。
        // 裂隙的记录点装备恢复 / 免费额度重置副作用保留（它们与抽奖面板解耦）；下线≠删除。
        if (!SlotMachineDefs.RUN_DRAFT_ENABLED)
        {
            if (IsEndlessRift)
            {
                SlotMachineSystem.ResetStageFreeDraws();
                EndlessRiftCheckpoint.RestoreEquipsOnce();
            }
            BattleEntryDraftPanel.Hide();
            TutorialHintUI.Instance?.Hide();
            yield break;
        }
        // 【2026-10-31 主人拍板「一场战斗只出现一次」】引导是否已弹过的标记走**本协程局部变量**：
        // CoStageEntryDraft 每场战斗只跑一次（裂隙每层各跑一次但免费抽不弹引导），
        // 局部变量天然每场从 false 开始 —— BattleManager 是 DontDestroyOnLoad 常驻单例，
        // 实例字段不会随战斗重置，static 又会跨战斗残留，都不如局部变量干净。
        bool drawHintShown = false;

        // 【2026-10-21 主人拍板：关卡商店暂时注释，等想好再开。】
        // 重新开启时口径已改：**不是每关都弹，是随机出现**（掷概率，概率主人定）——
        // 实现（CoStageShop / BuildStageShopItems / RollStageShopEquips / StageShopPopupUI）都在，取消下面注释即可接入。
        //yield return CoStageShop();

        // ⚠ 启动抽奖币**不在这里补**（2026-10-05 主人拍板：「开始金币是每局的，不是每关的」）。
        // 原来挂在这里 = 每关进关都补一次，成了「每关地板」，通关产出的取舍就失效了。
        // 现在挪到 RunDraftDirector.OnRunStart，只有开新局（resumed=false）那一关才补。

        // 【2026-10-29 主人拍板·裂隙每层三抽】免费额度**每层重置**（每层开始都抽 3 次），
        // 真源仍 = RunDraftDirector.OnRunStart 那次整局清 + 这里每层清。抽奖**价格**不走层
        // —— 按本局已抽数递增（DrawIndex 跨层累计，每抽 +10，见 SlotMachineSystem.DrawPrice）。
        if (IsEndlessRift) SlotMachineSystem.ResetStageFreeDraws();

        // 【2026-11-02 主人拍板·解卡层死锁】记录点装备恢复：技能/佣兵已由 RunLoadout 续局自动带回，
        // 装备在这里补穿（BattleBagSystem 此时必然就绪）。内部有"每次进本只做一次"的闸门，每层调安全。
        if (IsEndlessRift) EndlessRiftCheckpoint.RestoreEquipsOnce();

        var cats = SlotMachineSystem.AvailableCategories();
        if (cats.Count == 0)
        {
            // 2026-09-30：不静默跳过 —— 池子全空就等于面板压根不出现，控制台必须能看到原因
            Debug.LogError("[BattleManager] 抽奖池全空（技能 / 佣兵 / 装备都取不到内容），进关抽奖不弹出");
            yield break;
        }

        // 【2026-10-05 主人拍板「不要摇杆了」→ 整条链路停用，先注释不删】
        // BattleJoystick.Instance?.SetVisible(false);   // 抽奖期间收起摇杆
        // 【2026-10-10 主人拍板】价跟**本局已抽数**走（2026-10-23 起 40 起、每抽 +10），不再跟关卡走 ——
        // 与 CoMidBattleDraft 同一出口（SlotMachineSystem.DrawPrice），别再写第二套算法。
        // ⚠ 价必须**每轮重算**，见循环内（2026-10-11 修「连抽价格不涨」）。

        // 2026-10-05 主人拍板：金币本开局免费抽 N 次（额度写在模式上）。进关清零，一关一算。
        // ⚠ 这行已于 2026-10-07 上移到 CoStartBattle 的「引导 / 正式」分叉之前（唯一入口，见那里）；
        //    引导关不再进 CoStageEntryDraft，额度仍要清，别在这里再加一次。

        // 引导局：这一拍只抽一次就开打（唯一判定见 OneDrawPerBeat）
        bool onceOnly = OneDrawPerBeat;
        // 引导局这一拍「抽了但没生效」的重试次数（见下方 break 处说明）
        int beatRetry = 0;
        // 引导硬提示只弹一次（重试那一圈不再重复弹遮罩）
        bool guideHintShown = false;

        // 【2026-11-02 主人拍板·裂隙每层三抽】提示每层都弹（每层都送 3 次免费抽）；
        // 定向抽裂隙不开启（面板已隐藏三定向按钮，见 BattleEntryDraftPanel.AddSlot）。
        // 旧字段 _endlessEntryHintShown（每局只提示一次）已随之删除。
        // 【2026-11-02 晚·一键直达】跳层补偿的注入必须在这里（L771 的 ResetStageFreeDraws 每层清零，
        // 注入必须在它后面才不会被清）；提示 toast 也**合并成一条** —— GlobalToastUI 后条顶前条，
        // 同帧弹两条只有最后一条被看见，而且「本层免费抽 N 次」的 N 不含补偿，直达场景下数字是错的。
        int autoDrawLeft = 0;
        int catchUpGranted = 0;
        if (IsEndlessRift)
        {
            catchUpGranted = EndlessRiftRules.TakeCatchUpDraws();
            if (catchUpGranted > 0)
            {
                SlotMachineSystem.GrantBonusFreeDraw(catchUpGranted);
                autoDrawLeft = catchUpGranted;
                Debug.Log($"[BattleManager] 裂隙跳层补偿：本次进本注入 {catchUpGranted} 次免费抽并自动连抽");
            }
        }
        // 额度为 0 时的兜底（2026-11-15 口径每层恒 3 抽，正常不会命中）：直接开打，不空等抽奖面板。
        // 上面已跑过 ResetStageFreeDraws / RestoreEquipsOnce，装备与额度状态不丢。
        if (IsEndlessRift && catchUpGranted <= 0 && SlotMachineSystem.TotalFreeDraws() <= 0)
        {
            BattleEntryDraftPanel.EnterLiveStart(null);
            TutorialHintUI.Instance?.Hide();
            yield break;
        }
        if (IsEndlessRift)
        {
            int freeTotal = SlotMachineSystem.TotalFreeDraws();
            if (freeTotal > 0)
            {
                // 【2026-11-02 晚·主人拍板「都可以」】直达进本的过场加一行激励：
                // 目标层 = 生涯最高出生点 + 1，正是「重返巅峰战场」—— 一条 toast 两行，不互顶。
                GlobalToastUI.Show(catchUpGranted > 0
                    ? $"跳层补偿 {catchUpGranted} 次 + 本层免费抽 {freeTotal} 次\n重返巅峰战场，继续冲刺！"
                    : $"本层免费抽 {freeTotal} 次，抽完开打！", true);
            }
            else if (catchUpGranted > 0)
                GlobalToastUI.Show($"跳层补偿：额外 {catchUpGranted} 次免费抽，正在自动抽取…", true);
        }

        // 【2026-10-29 主人拍板·裂隙每层三抽改版】本层已抽到手的卡数（**只数出货**）：
        // 「再来一次」没出货、抽了但没生效（landed=false）都不占名额，回面板重抽 ——
        // 名额 = 玩家实际拿到的卡数，不跟点击走。抽满 TotalFreeDraws()（=3）收面板开打。
        int layerDraws = 0;

        // 自动抽节奏（每张间隔，给玩家看清卡面的时间）
        const float AutoDrawIntervalSec = 0.22f;
        float autoDrawTimer = 0f;
        // 这一抽是不是跳层补偿的自动抽（决定：摘掉装备方向、跳过「再来一次」）
        bool autoRound = false;

        while (true)
        {
            DraftCategory? picked = null;
            int choice = 0;
            // 【2026-10-11 修】价必须**每轮重算**：每抽一次本局抽数 +1，下一抽贵 10（2026-10-23 拍板；
            // 原 10-10 口径是 +10% 复利，主人原话「每抽一次奖增加下一次抽奖花费的金币 每次+10%」）。
            // 旧写法把 price / focusPrice 算在 while 外面，面板连抽 N 次都还是同一个价 ——
            // 主人反馈「抽了一次奖后 花费没有增长」就是这个。
            int price = SlotMachineSystem.DrawPrice();
            int focusPrice = SlotMachineSystem.DrawFocusPrice();
            // 还有免费额度 → 随机抽 0 币；【2026-10-19 主人拍板】定向不吃免费，面板永远显示原价
            int freeLeft = SlotMachineSystem.FreeDrawsLeft();
            int showPrice = freeLeft > 0 ? 0 : price;
            int showFocus = focusPrice;
            // 2026-09-30 主人改版：抽奖按钮长在战斗 HUD 底部的 BackpackPanel 里
            //（BackpackPanel 收起 600 / 展开 750），不再弹居中面板 SlotOfferUI。
            BattleEntryDraftPanel.Show(showPrice, showFocus, cats, currentGold,
                c => { picked = c; choice = 1; },
                () => choice = 2, freeLeft);

            // 【防卡死兜底】面板构建失败（缺节点 / 缺图）时不会展开 —— 玩家看到的就是
            // 「画面冻住、卡牌没加载出来」，只能退游戏白扣体力（2026-10-18 玩家反馈）。
            // Begin 内 SetExpanded 是同步置位，健康路径当帧就开；3 秒还没开就不再冻场干等 300 秒，
            // 报错 + 提示后直接开战（与 Show 自身「拿不到面板就直接开战」同一口径）。
            float openGuard = 0f;
            while (!BattleEntryDraftPanel.IsLotteryOpen && openGuard < 3f)
            {
                openGuard += Time.unscaledDeltaTime;
                yield return null;
            }
            if (!BattleEntryDraftPanel.IsLotteryOpen)
            {
                Debug.LogError("[BattleManager] 进关抽奖面板 3 秒内没弹出来（构建失败），跳过抽奖直接开战，不再冻场");
                UIManager.Instance?.ShowToast("抽奖面板没加载出来，已跳过这次抽奖");
                break;
            }

            // 同上（CoMidBattleDraft 那份）：引导局不催，面板一弹出就冻住倒计时。
            // 现在引导局已跳过进关抽奖，这行是给「以后引导又走这条路」兜的同一道保险。
            if (IsTutorialRun)
                BattleEntryDraftPanel.Instance?.SetCountdownPaused(true);

            // 引导关：开局先教玩家抽奖，圈住「随机抽奖」按钮
            if (onceOnly && !guideHintShown)
            {
                guideHintShown = true;
                var rect = BattleEntryDraftPanel.Instance != null
                    ? BattleEntryDraftPanel.Instance.NormalButtonRect : null;
                // 【2026-10-08 主人拍板】原文案「先抽一次奖，开局白拿一个强化。」作废 ——
                //   主人原话「引导文字不要说开局白拿一个抽奖」：引导现在也不再从开局白送，
                //   第一抽是**打完第一波才给**的（见 TutorialDirector 1c 那一拍）。
                //   文案只说「抽一次」，不提白拿、不剧透类别。
                TutorialHintUI.Ensure().ShowHard("先抽一次奖，看看能开出什么。", rect);
            }

            // 【2026-10-31 主人拍板「抽奖币够了但是没有抽的话 给一个引导框告诉玩家可以抽」】
            // 触发条件（四个都满足才弹，宁缺勿滥）：
            // ① 非引导局（引导有自己那份 ShowHard 硬引导）；
            // ② 没有免费额度（裂隙每层免费抽已有 toast 提示，不叠加）；
            // ③ 本场战斗一次都没抽过（SlotMachineSystem.DrawIndex == 0）；
            // ④ 余额够随机抽一抽（currentGold >= price）。
            // → 圈住「随机抽奖」按钮弹引导框（Show 非 hard：不遮罩不挡点，玩家照常可直接点「继续」开打）。
            // 【2026-10-31 二次拍板】出现 5 秒后自动消失；点抽奖按钮立刻消失；
            // 一场战斗只出现一次（drawHintShown 局部标记）；底框用主人给的「像素风空白对话框指针」。
            // 【2026-11-09】资源副本抽奖全免费、顶栏无币条，「币够没抽」的币引导不适用，整段排除。
            if (!onceOnly && freeLeft <= 0 && !IsResourceDungeon && SlotMachineSystem.DrawIndex == 0
                && currentGold >= price && !drawHintShown
                && BattleEntryDraftPanel.IsDrawHintStageAllowed()   // 【2026-11-14】前 3 关只弹一次，之后（裂隙等）不再弹
                && !SettingsPopupUI.IsBlockingSoftGuide)   // 设置弹窗开着不弹（2026-11-01 主人）
            {
                drawHintShown = true;
                var coinHintRect = BattleEntryDraftPanel.Instance != null
                    ? BattleEntryDraftPanel.Instance.NormalButtonRect : null;
                var hint = TutorialHintUI.Ensure();
                hint.SetBannerSpriteOnce(DraftHintBubble);   // 一次性：Hide 后还原默认底框
                hint.Show(BattleEntryDraftPanel.DrawHintText(false), coinHintRect, 5f);
                hint.ApplyBattleTalkTextStyle();
                if (hint.IsVisible) BattleEntryDraftPanel.MarkDrawHintShownOnce();
            }

            // 面板常驻，给足看构筑的时间；不点就一直不开战（上限 5 分钟防卡死）
            // 【2026-10-18 主人报「撤离结算下面还能点抽奖」】面板常驻期间玩家可从暂停菜单撤离，
            // isInBattle 此时还是 false（首波没刷，不能当退场判据）—— 用 _runClosed 当场退场：
            // 不再等满 300s，也不再走后面的扣币/出货/开战流程。
        float offerGuard = 0f;
        while (choice == 0 && offerGuard < 300f && !_runClosed)
        {
            offerGuard += Time.unscaledDeltaTime;
            // 【2026-11-02 主人拍板「中间的抽奖全部自动抽」】跳层补偿自动连抽：
            // 面板展开后按固定节奏自动点「随机抽」，玩家看到的是正常的抽卡演出，只是不用自己点。
            // 抽满 autoDrawLeft 就停手，剩下的免费抽/付费抽仍由玩家自己决定。
            if (autoDrawLeft > 0 && BattleEntryDraftPanel.IsLotteryOpen)
            {
                autoDrawTimer += Time.unscaledDeltaTime;
                if (autoDrawTimer >= AutoDrawIntervalSec)
                {
                    autoDrawTimer = 0f;
                    autoDrawLeft--;
                    autoRound = true;
                    picked = null;   // 走随机抽（0 币，吃刚注入的免费额度）
                    choice = 1;
                }
            }
            yield return null;
        }
        if (choice != 1) break;

        // 【2026-10-31 主人拍板「玩家点击抽奖按钮后也消失」】点了抽奖按钮引导框立刻收掉（不等出货结果；
        // 就算这一抽没生效回面板重来，本场也不再出现 —— drawHintShown 已置位）
        TutorialHintUI.Instance?.Hide();

        // 【2026-10-06 主人二次拍板】玩家一按抽奖就<b>冻结</b>倒计时：接下来是扣币 / 老虎机 /
        // 三选一 / 换装备弹窗这一串结算，这段时间不该催玩家点「继续」。
        // ⚠ 冻的是<b>剩余秒数</b>，不重新起表 —— 结算完接着走剩下的，绝不给它偷偷补满。
        if (BattleEntryDraftPanel.Instance != null)
            BattleEntryDraftPanel.Instance.SetCountdownPaused(true);

        // 每一轮都重算一次可抽类型：上一抽可能把技能槽 / 佣兵位占满，
        // 用旧列表会随机到一个已经发不出去的类型（2026-10-05）。
        cats = SlotMachineSystem.AvailableCategories();

            // 【2026-11-02】跳层补偿的自动抽**摘掉装备方向**：装备卡会弹「要不要替换」的确认窗
            // （CoApplyEquipCard 是异步的），那会把整条自动连抽打断成「点几十次弹窗」。
            // 技能 / 佣兵 / 金币三个方向都是同步生效，自动抽零打扰。
            // ⚠ 摘完只剩装备（技能槽/佣兵位全满的极端局）→ 自动抽停手，换不换装备留给玩家自己决定，
            //   剩余补偿额度保留在面板里（免费字样还在），玩家处理完弹窗后照常手动抽。
            if (autoRound && cats.Contains(DraftCategory.Equip))
            {
                var autoFiltered = new List<DraftCategory>(cats);
                autoFiltered.Remove(DraftCategory.Equip);
                if (autoFiltered.Count > 0)
                    cats = autoFiltered;
                else
                    autoDrawLeft = 0;
            }

            // null = 点的是随机；有值 = 点的是定向
            var target = picked.HasValue ? picked.Value : SlotMachineSystem.ResolveCategory(cats);
            // 定向价按类型各自的币种算（佣兵 = 佣兵币价，装备 / 技能 = 抽奖币价）。
            // 【2026-10-19 主人拍板】正式关：免费次数只惠及随机抽（null）；定向永远按价扣币，
            // 也不消耗免费额度（cost>0 走 SpendBattleGold，免费额度只在 cost==0 时才被吃）。
            // ⚠ 资源副本不适用上一句：本副本所有抽奖都免费，且都占 5 次总名额（见紧邻的下段注释）。
            // 2026-11-09 口径调整：资源副本（金币/徽记/卷轴/礼物）全免费，
            // 所有抽奖共用 5 次总名额，定向另受每类 1 次限制（真源 SlotMachineSystem.ActivityFocusLeft），
            // 都不扣币；额度用完由面板置灰挡在前面，这里再拦一道（回面板重选，不静默吞点击）。
            int cost;
            if (IsResourceDungeon)
            {
                bool allowed = SlotMachineSystem.FreeDrawsLeft() > 0
                    && (!picked.HasValue || SlotMachineSystem.ActivityFocusLeft(picked.Value) > 0);
                if (!allowed)
                {
                    UIManager.Instance?.ShowToast(SlotMachineSystem.FreeDrawsLeft() <= 0
                        ? "免费抽奖次数已用完" : "该方向本场只能抽一次");
                    continue;
                }
                cost = 0;
            }
            else
            {
                cost = !picked.HasValue && freeLeft > 0 ? 0
                     : (picked.HasValue ? SlotMachineSystem.FocusPrice(picked.Value) : price);
            }
            // 只在这里「查余额」；真正的扣款挪进 CoInstantPick，等结果确认能生效了才扣
            // （2026-10-05：原来先扣后出结果，槽位/背包满时会白扣钱）
            // 免费抽 cost = 0，余额检查自然通过，也不会扣币。币种口径见 CanAffordDraw。
            if (!CanAffordDraw(picked, cost, out string shortBy))
            {
                UIManager.Instance?.ShowToast(shortBy + "不足");
                // 【2026-10-20 修·主人报「抽奖金币不足 直接就开始了 不让选择了」】
                // 旧写法这里 break = 没收面板直接开战，玩家连「继续」都点不着。
                // 改成回面板重来一轮：按钮按真实余额置灰（红字「还差 N」），
                // 玩家自己点「继续」才开打。这不是成功抽取的那条 10-12 固定预算链路
                //（没扣币、定序没动），面板重开补一次倒计时是失败重试，不算违反「不补满」。
                continue;
            }


            // 买了就直接给结果，不走三选一。
            // 「这一抽到底生效没有」唯一真源 = 保底定序有没有往前走（生效才 NoteDraw）。
            int drawsBefore = SlotMachineSystem.DrawIndex;
            bool wasAutoRound = autoRound;
            // 【2026-11-09 主人拍板「活动副本抽奖统一」】资源副本这里玩家点定向 = 认账该方向
            //（定向「本场限 1 次」按玩家点的方向查/扣，真源 ActivityFocusLeft）；
            // 【2026-11-10】实时抽已改为按玩家点的方向传值（见 CoLiveDraw）；引导/自动抽仍 false，零行为变化。
            yield return CoInstantPick(target, cost, picked.HasValue);
            autoRound = false;   // 自动抽只影响这一轮（下一轮由等待循环重新置位）
            bool landed = SlotMachineSystem.DrawIndex > drawsBefore;
            // 【2026-10-29 主人拍板·裂隙每层三抽改版】只有真出货才占每层名额（reroll / 没生效不占）
            if (landed) layerDraws++;
            // 【2026-11-09 主人拍板】「再来一次」= 抽中东西后再白送一抽，一次拿到两次抽奖。
            // 出货成功（landed）后才掷，命中在奖品之外额外送一次免费抽（不扣币、不涨下一抽价格）；
            // 沿用既有排除口径：引导局、跳层补偿自动抽、定向抽不参与。
            if (landed && !onceOnly && !wasAutoRound && !picked.HasValue && SlotMachineSystem.RollReroll())
            {
                SlotMachineSystem.GrantBonusFreeDraw();
                var rerollPanel = BattleEntryDraftPanel.Instance;
                if (rerollPanel != null)
                {
                    rerollPanel.SetCountdownPaused(true);
                    rerollPanel.RefreshFreeLeft(currentGold, SlotMachineSystem.FreeDrawsLeft());
                }
                UIManager.Instance?.ShowToast("再来一次！这一抽免费");
                SlotMachineAgainBanner.Show();
                yield return new WaitForSecondsRealtime(1.55f);
                if (rerollPanel != null) rerollPanel.SetCountdownPaused(false);
            }

            // 引导局：这一拍**只抽一次**就开打 —— 不进「再来一次」、也不再回到面板。
            // 面板常驻连抽是正式关的玩法；引导这里若让玩家一口气把三次抽完，
            // 后面「打完两波抽佣兵 / 再两波抽技能」两拍就吃不到保底定序了（序号是本局累计的）。
            //
            // ⚠ 唯一例外：这一抽**没生效**（池空 / 技能槽满 / 佣兵位满 / 玩家不肯换装备）时定序不推进，
            //   放它过去 = 引导三拍会缺一件（缺的往往是最后那件本命技能，引导直接断在半路）。
            //   → 让它再点一次；最多重试 1 次，池子真出不了卡时不把玩家卡在面板里。
            // ⚠ 「只抽一次」的判定只用 OneDrawPerBeat 一处，别在别处加第二个。
            // 【2026-10-06 主人拍板】引导局：只有「这一抽没生效」才放它再点一次（最多重试 1 次，
            // 否则引导三拍会缺一件）；抽到了就往下走，进「等玩家点继续」。
            if (onceOnly && !landed && ++beatRetry <= 1)
                continue;

            if (onceOnly)
            {
                // 引导局 = 一次一抽：锁住抽奖按钮（只剩「继续」能点），引导指向「继续」，
                // 等玩家点继续 / 倒计时归零。
                yield return WaitForContinue(true, $"{RewardTip()}\n点「继续」开打。", () => choice == 2);
                break;
            }

            // 正式关：**连抽仍然是玩法** —— 抽完回到面板，玩家想再抽就再抽；
            // 不想抽、或者币不够（按钮会自动置灰）时，点「继续」就继续战斗。
            // ⚠ 不是「每抽一次就得点一次继续」：这里不锁按钮、不 break。
            //
            // ⚠【2026-10-12 纠正一处「记反了」的归因，主人当天又报了一次】
            // 旧注释写的是「2026-10-11 主人拍板：抽一次重置一次计时」，但它**自己引用的主人原话**
            // 是「时间是固定的 不是抽一次重置一次计时」—— 引文和结论正好相反，是当时的误记，
            // 而且主人 2026-10-12 明确又强调了一遍（原话「不是说过倒计时不要抽一次重置一次吗」）。
            // 按归因纪律纠正：主人从头到尾要的都是 **总预算固定 = 面板弹出时那 30s**。
            // → 这一抽结算完只**解冻**（接着走剩下的秒数），**绝不补满重来**。
            //   与 2026-10-06 那份口径一致，不存在「以 10-11 为准」这回事，别再改回 StartContinueCountdown。
            var entryPanel = BattleEntryDraftPanel.Instance;
            if (entryPanel != null) entryPanel.SetCountdownPaused(false);

            // 【2026-10-29 主人拍板·裂隙每层三抽改版】无限裂隙抽满本层名额 → 收面板直接开打，
            // 这一层中间不再有任何抽奖入口（战斗中实时抽本就被 TryLiveDraw 的裂隙守卫拦着）；
            // 打通黑屏进下一层（AdvanceEndlessRiftStage）再弹新一层的三抽。
            // 【2026-11-02】判定从「layerDraws ≥ TotalFreeDraws」换成「免费额度真的用完」
            // （FreeDrawsLeft ≤ 0）—— 跳层补偿注进的是 bonus 额度，不计入 TotalFreeDraws，
            // 用旧口径会在补偿抽完的那一刻立刻收面板，把模式给的免费抽一起吞掉。
            // 另加 autoDrawLeft ≤ 0：自动连抽还没跑完时绝不收面板。
            if (IsEndlessRift && autoDrawLeft <= 0 && SlotMachineSystem.FreeDrawsLeft() <= 0)
            {
                Debug.Log($"[BattleManager] 无限裂隙第 {EndlessRiftStage} 层免费抽已用完（layerDraws={layerDraws}），收面板开打");
                break;
            }

            // 【2026-11-09 主人拍板】「再来一次」判定已挪到出货之后（见本循环上方 landed 处）：
            //   命中 = 在类型奖品之外额外白送一次免费抽，可与类型奖品叠加；不再提前掷、不顶掉这一抽。
            //   引导局 / 跳层补偿自动抽 / 定向抽沿用既有排除口径，不参与。
        }

        // 退出循环 = 要开战了。【2026-11-12 主人拍板「全部常显」】不再 Hide 收掉抽奖面板，
        // 改为就地切 LiveMode 常显：抽奖按钮战斗中继续可点（走 TryLiveDraw，免费额度同源）；
        // onFight 传 null = 已开打，BeginLive 会自动藏掉「继续/开始战斗」按钮。引导局不走本协程。
        BattleEntryDraftPanel.EnterLiveStart(null);
        TutorialHintUI.Instance?.Hide();
    }
    #endregion
}
