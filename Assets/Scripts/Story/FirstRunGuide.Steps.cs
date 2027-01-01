using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// FirstRunGuide 分步引导协程（2026-12-29 从 FirstRunGuide.cs 纯位移拆出，内容原样未改）。
/// 各步骤协程 / CoPoint 气泡驱动 / 位置探测小工具。
/// </summary>
public partial class FirstRunGuide
{
    // ---- 0) 欢迎 + 世界观（无目标：居中气泡 + 半透明全屏遮罩，点任意处推进）----

    IEnumerator CoWelcome()
    {
        // 【2026-10-17 主人拍板】开头白砍到一句：欢迎 + 出师承诺，别繁琐
        // 【2026-10-18 主人拍板】引导全程换前台小姐口吻；【同日再拍板】人设定稿＝御姐傲娇（原可爱版口径作废）
        // 【2026-11-23 修「本末倒置」】此时玩家已经过完起名 + 赛琳报备职业（她本人早登场说过话），
        // 到主界面再喊「欢迎来到《像素冒险：裂隙之刃》…第一次来？」＝重复且顺序倒置。
        // 这一步的枚举序号进存档（GuideStep.Welcome=0），不能删/不能挪，改成承接职业报备的带路话。
        // 【2026-12-24 主人拍板】选完职业后不再重复寒暄（赛琳 todayWrap 已说过「先熟悉下公会大厅」），
        //   一句「接下来带你熟悉一下别的功能」直接引出后续引导。
        const string text = "接下来带你熟悉一下别的功能";

        yield return CoPoint(text, null, null, true, 0f);   // 【2026-11-04】不自动走，等玩家点
        FinishStep(GuideStep.Welcome, "欢迎页");
    }

    // ---- 1) 底栏「冒险」 ----

    IEnumerator CoAdventure()
    {
        TryFallbackNav(MainNavTab.Adventure);
        yield return CoPoint("点「冒险」去新人关～有我在，放心。",
            () => NavRect(MainNavTab.Adventure),
            AdventurePageOpen,
            false, 0f);   // 【2026-11-04】不自动走
        FinishStep(GuideStep.Adventure, "打开冒险页");
    }

    // ---- 2) 冒险页「开始冒险」：进战斗即算完成 ----

    IEnumerator CoFirstBattle()
    {
        // 【2026-11-21 主人拍板】11-20 起职业改起名后首次定、进本不再弹职业窗，
        // 原「选个顺眼的职业」是下线流程残留；这里只留「点开始冒险」引导，保留傲娇尾巴。
        // 【2026-11-24 主人拍板】页没开 / 已开两种状态各说各的话，别再一句文案盖两个画面。
        // 【2026-11-24 修回归】判定用 AdventurePageStable(0.5s 防抖)，不用单帧 AdventurePageOpen：
        // 进镇预热会把冒险页点亮一帧再藏回，单帧判定会误判「页已开」跳过本段 → 主界面没引导。
        // 【2026-11-25 修「点了冒险又弹一次」】上一拍点洞后本拍立刻进入，页开不足 0.5s 会被
        // AdventurePageStable 误判「没开」→ 又指一次底栏冒险；玩家亲手点中洞即认账，不等防抖。
        if (!(AdventurePageStable() || (_holeTriggered && AdventurePageOpen())))
        {
            // done 带 _holeTriggered：点中底栏「冒险」立刻判成，不等 0.5s 防抖
            yield return CoPoint("点底栏「冒险」开地图～",
                () => NavRect(MainNavTab.Adventure),
                () => _holeTriggered || AdventurePageStable(),
                false, 0f);   // 【2026-11-04】不自动走
        }
        yield return CoPoint("点「开始冒险」，出发吧～",
            () => ButtonRect(AdventureStartBtn()),
            InBattleOrLeaving,
            false, 0f,   // 【2026-11-04】不自动走
            bindTimeoutOverride: BindTimeoutBattle);
        FinishStep(GuideStep.FirstBattle, "进入首场战斗");
    }

    // ---- 3) 角色页 → 天赋 → 点一个节点 ----

    IEnumerator CoTalent()
    {
        int before = TalentUI.LeftUnlockedCount();
        float retryLogAt = -10f;

        // 【2026-12-27】必须真正点亮 1 个左列天赋才推进：任一拍目标绑定不到 / 天赋页没开都重弹，
        // 撤掉 cc184d5c 遗留的 SkipStep 静默放行（没点亮就跳过＝这段引导白做）。
        while (TalentUI.LeftUnlockedCount() <= before)
        {
            // 【2026-10-19 修复】门槛改用带防抖的 CharacterPageOpen：预热闪现一帧不再被误判
            // 「已在角色页」而跳过①步（玩家反馈：引导到点角色时没有抠图和手指）
            if (!CharacterPageOpen())
            {
                TryFallbackNav(MainNavTab.Character);
                // ① 底栏「角色」
                // 【2026-10-22 修复】点完引导洞立刻判成，不等 CharacterPageOpen 的 0.5s 防抖：
                // 防抖只防「进镇预热闪现一帧」的假阳性，玩家亲手点中洞时不存在该场景，
                // 原样等防抖会让「点天赋」的下一条引导框晚半秒才弹（主人报「有延迟」）。
                // 【2026-12-24 主人拍板】「回来了！」是旧流程（打完第一关回城再点天赋）残留，删；
                // 天赋段开场先点明「天赋界面＝提升自身属性的主要途径」，具体点角色/点天赋/点节点由下面几拍承接。
                yield return CoPoint("接下来看看天赋界面 这是提升自身属性的主要途径哦",
                    () => NavRect(MainNavTab.Character), () => _holeTriggered || CharacterPageOpen(), false, 0f);   // 【2026-11-04】不自动走
            }

            if (TalentUI.Instance == null || !TalentUI.Instance.IsOpen)
            {
                // ② 角色页里的「天赋」按钮
                // 【2026-12-24 主人反馈】此步只是打开天赋界面，属性生效是下一步点节点的事，别说「属性马上生效」。
                yield return CoPoint("点「天赋」，打开天赋界面～",
                    TalentButtonRect, TalentPageOpen, false, 0f);   // 【2026-11-04】不自动走
            }

            if (TalentUI.Instance != null && TalentUI.Instance.IsOpen)
            {
                // ③ 具体的天赋节点
                // 【2026-10-27 主人拍板】①话术改「激活这个天赋」口径；②本步不设超时（timeout=0=一直等玩家亲手点）：
                // 原先 45s 超时放行会让引导整体跳完，「教完了」气泡盖在还开着的天赋界面上（主人截图实锤）。
                yield return CoPoint("点节点，激活天赋～",
                    () => TalentNodeRect(before),
                    () => TalentUI.LeftUnlockedCount() > before,
                    false, 0f, bubbleAbove: true, hideOnHoleClick: false);   // 【2026-11-24 主人拍板】气泡在节点上方，别压住天赋面板
            }

            Hide();
            if (TalentUI.LeftUnlockedCount() > before) break;

            // 重弹等待期间喂挂屏看门狗，别把「等玩家点亮」误判成挂屏卡死
            _shownAt = Time.unscaledTime;
            if (Time.unscaledTime - retryLogAt > 5f)
            {
                retryLogAt = Time.unscaledTime;
                Debug.LogWarning("[Guide] 天赋尚未点亮，重弹引导等待玩家亲手点…");
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        Advance(GuideStep.Talent, null);
        // 【2026-11-23 主人反馈】天赋点亮后直接进「点冒险日志领奖」引导：
        // 旧版这里还逼玩家点「公会」回主界面，把日志引导顶到回主界面之后（多余的闸门）。
        UIManager.Instance?.ShowToastPersona("不错嘛，一点就通——看来本小姐没看错人。");

        // 收掉还开着的天赋面板露出底栏，好让玩家点「日志」（收尾链也依赖面板已关）。
        var talentUi = TalentUI.Instance;
        if (talentUi != null && talentUi.IsOpen) talentUi.Hide();
    }

    // ---- 4) 顶部「当前目标」条（纯文字第 2 步：只告知，不指向实物）----

    IEnumerator CoQuestBar()
    {
        // 方案 B：此时任务条（QuestHudBar）因显示条件 TutorialDone 还未挂出，不做实物高亮，
        // 也不去查找它的 Rect（找不到会 null）。只弹一行纯文字气泡讲清「顶部任务条」的用途。
        // target 传 null → CoPoint 走「无目标」分支：全屏半透遮罩 + 居中气泡，代码可容忍 null，不会空引用崩。
        yield return CoPoint("顶部「任务条」点一下就能直接跳转～记住啦？",
            null, null, true, 0f);   // 【2026-11-04】不自动走
        FinishStep(GuideStep.QuestBar, "任务条说明");
    }

    // ---- 5) 酒馆 → 认识老板娘 ----

    IEnumerator CoTavern()
    {
        if (TavernUI.Instance == null || !IsVisibleHierarchy(TavernUI.Instance.gameObject))
        {
            yield return CoPoint("最后一站「酒馆」，去见老板娘招佣兵～",
                () => NavRect(MainNavTab.Tavern), TavernPageOpen, false, 0f);   // 【2026-11-04】不自动走
        }

        bool entered = TavernPageOpen();
        if (!entered)
        {
            // 底栏按不到（整条导航都不在）：交给 QuestJumpRouter 跳转，保证这一步还能走完
            entered = QuestJumpRouter.GuideOpenTavern();
            yield return null;
        }

        Hide();
        if (!entered)
        {
            SkipStep(GuideStep.Tavern, "酒馆入口不可用（可能被禁入或界面未就绪）");
            yield break;
        }

        yield return CoPlayLandlady();
        Advance(GuideStep.Tavern, null);
    }

    // ---- 6) 【2026-11-22 主人追加】冒险日志领「第一份委托」奖励 ----
    // 三拍：底栏「日志」进日志页（默认停主线页）→ 高亮 C1_Q0 行的可领取按钮 → 进里程商店再关掉。
    // 【2026-12-27】判据一律认真实结果（日志页真开 / C1_Q0 真领 / 进店且已关），不再认点中洞就算过；
    // 任一拍未完成或绑定失败就 yield break，由 Drive 的 CoRunUntilAdvanced 重跑整步，绝不静默跳过。

    IEnumerator CoLogReward()
    {
        // 【2026-11-23 主人反馈】天赋后直接指底栏「日志」；预热可能已建过日志页，
        // 仍让玩家亲手点一次底栏（CoPoint 开头已满足会直接过）。
        yield return CoPoint("点「日志」领本小姐留的委托～",
            () => NavRect(MainNavTab.Log),
            LogPageOpen,
            false, 0f);
        if (!_pointOk) yield break;

        // 任务达成后必须重建日志页行表：AdventureLogUI 不订阅 OnChanged，
        // 不刷新的话 _rowData 里 C1_Q0 还是未达成 → ClaimButtonRect 拿不到目标 → 引导秒结束。
        MainQuestSystem.RefreshGuideTask();
        AdventureLogUI.Instance?.RefreshMainForGuide();   // 轻量：只重建主线行表，不跑 ShowPage 整套
        yield return null;                      // 等一帧：行重建 + 领奖按钮激活

        // 【2026-12-24 主人反馈】去掉傲娇尾巴「哼，才不是特意留的」，只留操作提示。
        yield return CoPoint("点「可领取」拿第一份委托奖励～",
            ClaimButtonRect,
            () => QuestRewardClaim.IsClaimedMain("C1_Q0"),
            false, 0f);
        if (!_pointOk) yield break;

        // 【2026-11-25 主人追加】领完奖顺带看一眼里程商店：点侧栏 Emblem 进店，看完自己关掉回日志页。
        // 【2026-11-29 主人反馈「把这句话放到里程商店那里 不要出来后再说了」】
        // 原「关店后再弹收尾气泡」整段删除；收尾话并进本步引导气泡，点图标前说完。
        // 【2026-11-29 主人再反馈「引导最后那个还是用引导框，不要用 toast」】
        // 店铺 900 层盖住气泡 620 层，店内弹不出气泡 → 话放在进店前这一步的气泡里，
        // 不再走 ShowPersona toast。完成判据仍＝进过店且已关掉（_mileageShopVisited && !MileageShopOpen）。
        // 【2026-12-27】进店标记提为字段：整步重跑时已进过/已关掉直接过，不再要求重新进店。
        yield return CoPoint("点这个图标进里程商店，攒点数换好东西～\n"
            + "以后有事随时找我～",
            MileageShopEmblemRect,
            () =>
            {
                bool open = MileageShopOpen();
                if (open) _mileageShopVisited = true;
                return _mileageShopVisited && !open;
            },
            false, 0f, keepBubbleAfterHoleClick: true);

        Hide();
        FinishStep(GuideStep.LogReward, "第一份委托领奖引导");
    }

    /// <summary>【2026-12-27】CoLogReward 第三拍「进过里程商店」标记：跨整步重跑保留。</summary>
    bool _mileageShopVisited;

    /// <summary>认识老板娘：直接复用主线的老板娘文案（与任务面板里点出来的那一套同源）。</summary>
    static IEnumerator CoPlayLandlady()
    {
        var beats = MainQuestDialogues.NpcTalk(MainQuestDefs.NpcInnkeeper, 1);
        var dir = StoryDirector.Ensure();
        if (dir == null || beats == null || beats.Count == 0) yield break;

        bool done = false;
        dir.Play(beats, () => done = true);
        float t = 0f;
        while (!done && t < 30f)
        {
            // 【2026-10-19 修复】切后台回来一帧烧穿 30s 守卫 → 剧情没播完就放行推进
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            yield return null;
        }
    }

    // ============================================================
    // 单步执行器
    // ============================================================

    /// <summary>
    /// 显示「遮罩 + 高亮圈 + 气泡」→ 等待完成条件（或点「继续」）→ 收起。
    /// 不碰步骤游标，结果写在 <see cref="_pointOk"/> 里，由外层决定推进（false 时交回重跑，不静默跳过）。
    /// 目标控件拿不到、或超时未达成，一律返回 false 并打日志；是否重弹由 CoRunUntilAdvanced 决定。
    /// 【2026-10-27 主人拍板】timeout &lt;= 0 = 不设超时，一直等完成条件/玩家亲手点（配合挂屏看门狗喂狗）。
    /// </summary>
    IEnumerator CoPoint(string text, Func<RectTransform> target, Func<bool> isDone,
        bool tapToAdvance, float timeout, float bindTimeoutOverride = BindTimeout, bool bubbleAbove = false,
        bool hideOnHoleClick = true, bool instantClose = false, bool keepBubbleAfterHoleClick = false)
    {
        _pointOk = false;
        _hiddenByStory = false;   // 上一步可能残留（完成/超时/切场景路径不会走到恢复分支）
        _holeTriggered = false;   // 2026-10-20：洞点击信号只对当前步骤有效，每步重置
        _holeHitTarget = null;    // 2026-11-23：点击目标同步作废，别拿上一步的点击压住这一步的气泡
        _swallowTaps = 0;         // 【2027-01-01 D3】被吞点击计数按步清零

        // 条件已经满足（比如目标页这会儿就是开着的）→ 不用再指一遍
        if (!tapToAdvance && Safe(isDone))
        {
            _pointOk = true;
            yield break;
        }

        float bindTimeout = bindTimeoutOverride > 0f ? bindTimeoutOverride : BindTimeout;
        RectTransform follow = null;
        float bind = 0f;
        bool needTarget = target != null;
        while (needTarget && follow == null && bind < bindTimeout)
        {
            follow = Safe(target);
            if (follow == null)
            {
                // 【2026-10-19 修复】切后台回来第一帧 unscaledDeltaTime＝整个后台时长，
                // 不加钳制会把 8s 绑定窗一帧烧穿 → 目标绑定静默跳过（玩家：切出再回来引导就乱）
                bind += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                yield return null;
                continue;
            }
            break;
        }

        if (needTarget && follow == null)
        {
            Debug.LogWarning("[Guide] 目标控件拿不到，跳过本次引导展示");
            Hide();
            yield break;
        }

        if (!tapToAdvance && Safe(isDone))
        {
            _pointOk = true;
            yield break;
        }

        _tapDone = false;
        Show(follow, text, tapToAdvance, bubbleAbove, instantClose);

        float t = 0f;
        float lostAccum = 0f;   // 目标连续丢失计时（自愈用，超过 2s 收遮罩放行点击）
        while (true)
        {
            // 【2026-10-14 修复】塔克收尾剧情开播时收遮罩让位：遮罩(620)会盖住 DialogueUI(500)
            // 的 AdvanceClick，剧情点不动、TownAfterBattleRoutine 的 while(!done) 死等 → 全屏卡死。
            // 让位期间本步骤不推进、不计时；剧情播完重新弹回继续等玩家。
            if (StoryBusy())
            {
                if (_visible) { Hide(); _hiddenByStory = true; }
                yield return null;
                continue;
            }
            if (_hiddenByStory)
            {
                // 剧情播完了：把遮罩弹回来（Show 内部会清 _tapDone / 重开打字机 / 重新定位）。
                // 【2026-10-19 修复】弹回前重新解析目标：旧 follow 可能已随切页/藏页失效，
                // 带失效目标 Show 会落进「无目标分支」（全屏遮罩无洞）→ 全屏锁点卡死。
                _hiddenByStory = false;
                if (needTarget)
                {
                    follow = Safe(target);
                    if (follow != null) Show(follow, text, tapToAdvance, bubbleAbove, instantClose);
                    // 目标暂不可用就先不弹，交给下方「目标丢失自愈」在恢复时重新弹出
                }
                else
                {
                    Show(follow, text, tapToAdvance, bubbleAbove, instantClose);
                }
            }

            // 【2026-10-20 修复】玩家已通过洞点中目标按钮：立刻收掉遮罩气泡让玩家看打开的界面，
            // 只等完成条件确认（如角色页 CharacterPageOpen 的 0.5s 防抖）；done/超时仍走下方统一判定。
            // 【2026-11-26 主人拍板】天赋步（hideOnHoleClick=false）点中节点后不许收遮罩：
            // 玩家点别处也不能让遮罩消失，必须真正点亮天赋才收。只关射线让卡按钮可点、藏气泡框别挡卡。
            if (_holeTriggered && _visible)
            {
                // 【2026-11-30 主人拍板「进店前留到关店」】里程商店收尾话：点图标后气泡不收，
                // 一直留到完成判据（进过店且已关店）成立，由下方 done 分支统一 Hide。
                if (keepBubbleAfterHoleClick) { }
                else if (hideOnHoleClick) Hide();
                else
                {
                    _holdOverlay = true;
                    // 【2026-11-26 更正】只关洞自身射线让点击穿到气泡卡；遮罩四条射线必须留着，
                    // 否则整页天赋节点都没遮拦、能随便点解锁（主人报「引导只能解锁第一个」）。
                    if (_holeImg != null) _holeImg.raycastTarget = false;
                    if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(false);
                }
            }

            // 切页会把整页内容重建，旧引用会失效：每帧重新定位，丢的那几帧沿用上一次量到的矩形
            RectTransform liveTarget = needTarget ? Safe(target) : null;
            // 【2026-10-22 修】目标按钮中途置灰（interactable=false）时洞还盖在上面吞点击＝死区：
            // 按丢失处理 → 2s 后收遮罩放行点击，按钮恢复可点后走既有重弹逻辑自动回来。
            if (liveTarget != null)
            {
                var lb = liveTarget.GetComponent<Button>();
                if (lb == null) lb = liveTarget.GetComponentInParent<Button>();
                if (lb != null && !lb.interactable) liveTarget = null;
            }
            if (needTarget) SetTarget(liveTarget);

            // 【2026-11-23 修「点进冒险界面不引导了」】本步目标换了控件（底栏「冒险」→ 页内「开始冒险」），
            // 说明上一次洞点击打的是旧目标：_holeTriggered 若还留着，会一直压住新目标的气泡不再弹，
            // 玩家站在已经打开的页面上却没有任何指引（日志实测 step=FirstBattle、target=StartBtn、visible=False）。
            // 目标换人 = 本步还没被真正点中，清掉标记让重弹逻辑按新目标继续指。
            if (_holeTriggered && liveTarget != null && liveTarget != _holeHitTarget) _holeTriggered = false;

            // 【2026-10-19 修复】目标丢失自愈：目标连续 2s 拿不到（藏页/切页/重建失败），
            // 收掉遮罩放开点击——玩家可以自己把页面点回来，目标恢复后引导自动重新弹出。
            // 不再停在「全屏遮罩+无洞」的锁死态干等超时（玩家截图的卡死态）。
            if (needTarget && liveTarget == null)
            {
                lostAccum += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                if (lostAccum > 2f && _visible)
                {
                    Hide();
                    // 【2026-11-26】天赋步玩家中途关页 → 目标丢失收引导；清点击标记，
                    // 再打开天赋页时重弹引导重新指节点（否则标记压着重弹条件，步骤永久无指引）。
                    if (!hideOnHoleClick) _holeTriggered = false;
                }
            }
            else
            {
                // 【2026-10-19 修复】选职弹窗（TownPopup 900）开着时不复弹：气泡在 620 层被弹窗盖住，
                // 玩家看不见但 _visible 会翻回 true → 选完剑盾后 ShowTutorialEnterRift 的
                // IsOverlayVisible 让位检查误判，「再点进入裂隙」提示弹不出来，卡在已选中的卡上。
                // 【2026-10-20 修复】_holeTriggered（玩家已点中目标）期间也不重弹：
                // 否则遮罩刚收掉又被这行弹回来，防抖确认的半秒里气泡反复挂屏。
                // 【2027-01-01 D3】被吞点击自愈收场后 SwallowReshowDelay 内不复弹，给玩家留时间点别的界面。
                if (needTarget && liveTarget != null && !_visible && !_hiddenByStory
                    && !PlayerJobSelectUI.IsOpen && !_holeTriggered
                    && Time.unscaledTime >= _suppressReshowUntil)
                {
                    follow = liveTarget;
                    Show(follow, text, tapToAdvance, bubbleAbove, instantClose);
                }
                lostAccum = 0f;
            }

            // 【2027-01-01 修问题④】点击被吞自愈：遮罩在屏、还没点中目标、又不是打字机吞点击时段，
            // 玩家每点一次却始终没触发 OnHoleClicked（没有「洞点击」日志）→ 计数；连点达到上限说明
            // 洞点不到（被错位/被别的隐形层挡），强制收遮罩放开全界面 + 打 Error 快照（含射线顶层节点，直指遮挡物）。
            if (_visible && !tapToAdvance && !_holeTriggered && !_typing && ScreenTapped())
            {
                _swallowTaps++;
                if (_swallowTaps >= SwallowTapLimit)
                {
                    _swallowTaps = 0;
                    _suppressReshowUntil = Time.unscaledTime + SwallowReshowDelay;
                    string topInfo = "EventSystem缺失";
                    if (EventSystem.current != null)
                    {
                        var ped = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
                        var hits = new List<RaycastResult>();
                        EventSystem.current.RaycastAll(ped, hits);
                        if (hits.Count > 0)
                        {
                            var c = hits[0].gameObject.GetComponentInParent<Canvas>();
                            topInfo = hits[0].gameObject.name + "(sort=" + (c != null ? c.sortingOrder : -1) + ",层数=" + hits.Count + ")";
                        }
                        else topInfo = "无任何射线目标";
                    }
                    Debug.LogError("[Guide] 连续 " + SwallowTapLimit + " 次点击未进洞（点击被吞）→ 强制收遮罩放行 "
                        + SwallowReshowDelay + "s。快照：stepIndex=" + _stepIndex
                        + " target=" + (_target != null ? _target.name : "null")
                        + " holeVis=" + (_holeRt != null && _holeRt.gameObject.activeSelf)
                        + " holeRay=" + (_holeImg != null && _holeImg.raycastTarget)
                        + " top=" + topInfo);
                    Hide();
                    if (!hideOnHoleClick) _holeTriggered = false;
                }
            }

            bool done = tapToAdvance ? _tapDone : Safe(isDone);
            if (done)
            {
                Hide();
                _pointOk = true;
                yield break;
            }

            // 场景已经切走（比如点了开始冒险）→ 收起遮罩，别把 loading 盖住
            if (tapToAdvance == false && !GameSceneGate.IsTown)
            {
                Hide();
                _pointOk = Safe(isDone);
                yield break;
            }

            // 【2026-10-19 修复】同绑定窗：切后台一帧会烧穿 45s 超时 → 回前台步骤被瞬间跳过
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // 【2026-10-27 主人拍板】timeout<=0 = 本步不设超时，一直等玩家自己点（如「激活天赋」步）；
            // 顺带喂挂屏看门狗（_shownAt）：协程活着就不强制收场；协程若死了没人喂，看门狗照常兜底防锁屏。
            if (timeout <= 0f) _shownAt = Time.unscaledTime;
            if (timeout > 0f && t >= timeout)
            {
                Hide();
                Debug.LogWarning("[Guide] 引导步骤等待超时，放行不卡流程");
                yield break;
            }
            yield return null;
        }
    }

    void FinishStep(GuideStep step, string label)
    {
        Hide();
        if (_pointOk)
        {
            Advance(step, null);
            return;
        }
        // 【2026-12-27】未完成不再 SkipStep 放行：游标不动、打日志，由 CoRunUntilAdvanced 重跑本步，
        // 直到玩家真的做成（与天赋步同口径）。
        Debug.LogWarning("[Guide] " + label + " 未完成，重弹引导等待玩家完成…");
    }

    /// <summary>【2026-12-27】反复跑一步直到游标真的前进：没完成/绑定失败都重弹，绝不静默跳过。</summary>
    IEnumerator CoRunUntilAdvanced(GuideStep step, Func<IEnumerator> runner)
    {
        while (_stepIndex == (int)step)
        {
            if (!CanRun(step))   // 非城镇/剧情中/加载中：先等，别空转重弹
            {
                if (_visible) Hide();
                yield return null;
                continue;
            }
            yield return runner();
            if (_stepIndex == (int)step) yield return null;   // 隔一帧再重试，防同步空转
        }
    }

    void Advance(GuideStep step, string note)
    {
        if (_stepIndex != (int)step) return;      // 游标已经动过：别重复推进
        _stepIndex = (int)step + 1;
        Persist();
        Debug.Log("[Guide] 完成 " + step + " → " + (GuideStep)_stepIndex
                  + (string.IsNullOrEmpty(note) ? "" : " (" + note + ")"));
    }

    void SkipStep(GuideStep step, string reason)
    {
        if (_stepIndex != (int)step) return;
        _stepIndex = (int)step + 1;
        Persist();
        Debug.LogWarning("[Guide] 跳过 " + step + "：" + reason);
    }

    static bool Safe(Func<bool> f) => f != null && f();

    static RectTransform Safe(Func<RectTransform> f) => f != null ? f() : null;

    static bool IsVisibleHierarchy(GameObject go) => go != null && go.activeInHierarchy;

    // ============================================================
    // 条件 / 目标控件（一律运行时按名查找，拿不到返回 null）
    // ============================================================

    static bool InBattleOrLeaving() => GameSceneGate.IsBattle || !GameSceneGate.IsTown;

    // 单帧判定：2026-11-24 起「页是否已开」的正判定走下方 AdventurePageStable(防预热闪一帧)；
    // 2026-11-25 起 CoFirstBattle 入场另用它做「玩家点中洞即认账」的辅助条件。
    static bool AdventurePageOpen() => IsVisibleHierarchy(AdventureUI.Instance?.gameObject);

    // 【2026-11-24 修回归】进镇预热 CoWarmupPages 把冒险页点亮一帧再藏回，
    // 单帧 AdventurePageOpen 会骗过 FirstBattle 的「页没开→先指底栏冒险」判定。
    // 连续可见 0.5s 才算开页，与 CharacterPageOpen 同款口径；仅 FirstBattle 使用。
    static float _advOpenSince = -1f;
    static bool AdventurePageStable()
    {
        var go = AdventureUI.Instance?.gameObject;
        if (go == null || !IsVisibleHierarchy(go)) { _advOpenSince = -1f; return false; }
        if (_advOpenSince < 0f) { _advOpenSince = Time.unscaledTime; return false; }
        return Time.unscaledTime - _advOpenSince >= 0.5f;
    }

    // 【2026-11-22 主人追加·里程奖励引导】日志页与里程商店入口（节点路径与 AdventureLogUI 绑定处同源）。
    static bool LogPageOpen() => IsVisibleHierarchy(AdventureLogUI.Instance?.gameObject);

    static RectTransform MileageShopEmblemRect()
    {
        var log = AdventureLogUI.Instance;
        if (log == null || !IsVisibleHierarchy(log.gameObject)) return null;
        // 【2026-11-25 修「领完奖不引导点商店、等几秒引导自己结束」】原写法把整条路径交给
        // TownSharedChrome.FindDeep，而它落到 UiFind.Deep 是「按节点名递归匹配」——
        // 名字要正好等于 "Root/Frame/Sidebar/Emblem" 才命中，实际节点名只是 "Emblem"，
        // 所以恒返回 null：CoPoint 绑定 8s 超时 → 跳过本拍 → 游标直奔 Done。
        // 走和 AdventureLogUI 绑定商店入口（AdventureLogUI.cs:712）同一条路径查找。
        var t = log.transform.Find("Root/Frame/Sidebar/Emblem") as RectTransform;
        return IsVisibleHierarchy(t != null ? t.gameObject : null) ? t : null;
    }

    /// <summary>【2026-11-22 加固】按任务 id 精确取「第一份委托」的可领取按钮。
    /// 旧写法遍历所有行找第一个激活的 ClaimButton —— 多个任务同时可领时会指到别人身上。
    /// 现在只认 AdventureLogUI 按 questId 命中的那一行；不可见/不可领返回 null，按 CoPoint 既有口径跳过。</summary>
    static RectTransform ClaimButtonRect()
    {
        var btn = AdventureLogUI.QuestClaimButtonRect("C1_Q0");
        return IsVisibleHierarchy(btn != null ? btn.gameObject : null) ? btn : null;
    }

    /// <summary>里程商店面板是否可见：面板节点由 AdventureLogPhase3Panel 运行时 Ensure 创建。
    /// 查真正的开关节点 Phase3Panel（开关时 SetActive），不查恒 active 的 Phase3Root 容器根。</summary>
    static bool MileageShopOpen()
    {
        var log = AdventureLogUI.Instance;
        if (log == null) return false;
        var panel = TownSharedChrome.FindDeep(log.transform, "Phase3Panel");
        return IsVisibleHierarchy(panel != null ? panel.gameObject : null);
    }

    // 【2026-10-19 修复】单帧可见判定会被进镇预热「点亮一帧再藏」骗到（TownHubController.CoWarmupPages
    // 每次进镇都把角色页闪现一帧）：角色步骤被假完成/跳过 → 玩家看不到「角色」高亮（没有抠图和手指）。
    // 改为连续可见 0.5s 才算开页；切后台恢复/重启重进时的时序抖动也不再误判。
    static float _charOpenSince = -1f;
    static bool CharacterPageOpen()
    {
        var go = CharacterUI.Instance?.gameObject;
        if (go == null || !IsVisibleHierarchy(go)) { _charOpenSince = -1f; return false; }
        if (_charOpenSince < 0f) { _charOpenSince = Time.unscaledTime; return false; }
        return Time.unscaledTime - _charOpenSince >= 0.5f;
    }

    static bool TavernPageOpen() => IsVisibleHierarchy(TavernUI.Instance?.gameObject);

    static bool TalentPageOpen() => TalentUI.Instance != null && TalentUI.Instance.IsOpen;

    static Button AdventureStartBtn()
    {
        var adv = AdventureUI.Instance;
        return adv != null ? adv.startBtn : null;
    }

    /// <summary>顶部任务条本体（QuestHudBar 运行时建的「Bar」节点）。</summary>
    static RectTransform QuestBarRect()
    {
        var hud = QuestHudBar.Instance;
        if (hud == null) return null;
        var bar = TownSharedChrome.FindDeep(hud.transform, "Bar") as RectTransform;
        return IsVisibleHierarchy(bar != null ? bar.gameObject : null) ? bar : null;
    }

    static RectTransform NavRect(MainNavTab tab)
    {
        var nav = MainBottomNav.Instance;
        if (nav == null) return null;
        Button btn = null;
        if (tab == MainNavTab.Guild) btn = nav.guildButton;
        else if (tab == MainNavTab.Adventure) btn = nav.adventureButton;
        else if (tab == MainNavTab.Character) btn = nav.characterButton;
        else if (tab == MainNavTab.Tavern) btn = nav.tavernButton;
        else if (tab == MainNavTab.Log) btn = nav.logButton;   // 【2026-11-22 里程奖励引导】
        return ButtonRect(btn);
    }

    /// <summary>
    /// 兜底导航：按名字找不到底栏按钮时（整个底栏都不在），退回 QuestJumpRouter 的跳转能力，
    /// 保证这一步还能走完。**只做「切页」，不替玩家点最终按钮。**
    /// </summary>
    static bool TryFallbackNav(MainNavTab tab)
    {
        if (NavRect(tab) != null) return false;   // 能指到按钮就让玩家自己点
        if (tab == MainNavTab.Adventure) return QuestJumpRouter.GuideOpenAdventure(1);
        if (tab == MainNavTab.Tavern) return QuestJumpRouter.GuideOpenTavern();
        if (tab == MainNavTab.Character) return QuestJumpRouter.GuideOpenTalent();
        return false;
    }

    static RectTransform ButtonRect(Button btn)
    {
        if (btn == null) return null;
        if (!IsVisibleHierarchy(btn.gameObject)) return null;
        return btn.GetComponent<RectTransform>();
    }

    static RectTransform TalentButtonRect()
    {
        var ch = CharacterUI.Instance;
        return ButtonRect(ch != null ? ch.talentButton : null);
    }

    static RectTransform TalentNodeRect(int index0)
    {
        var ui = TalentUI.Instance;
        if (ui == null || !ui.IsOpen) return null;
        var rt = ui.GetLeftNode(index0);
        return IsVisibleHierarchy(rt != null ? rt.gameObject : null) ? rt : null;
    }
}
