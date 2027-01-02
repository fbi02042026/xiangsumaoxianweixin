using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// TutorialDirector.Battle.cs partial —— 2026-10-17 由 TutorialDirector.cs 纯位移拆出（无逻辑改动）
// 职责：引导战斗主流程 —— BattleRoutine、战斗 Notify/运行时重置、台词工具、刷怪步进、点佣兵头像步

public partial class TutorialDirector
{
    /// <summary>P3 用：本段是否已经观察到玩家技能真的放出去了。</summary>
    bool _sawPlayerSkillCast;
    public static bool ManualHealTutorialOpen;

    /// <summary>【2026-12-17】开场剧情是否已启动过；防止重复启动。</summary>
    bool _openingStoryPlayed;
    /// <summary>开场剧情协程句柄：BattleRoutine 用它等剧情播完，保留「播完才开打」节奏。</summary>
    Coroutine _openingStoryCo;

    /// <summary>引导战重进时重置运行时状态（背包另由 StoryProgress 清）。</summary>
    public void ResetBattleTutorialRuntime()
    {
        if (_flow != null)
        {
            StopCoroutine(_flow);
            _flow = null;
        }
        // 掐掉共享 _flow 时同步释放城镇忙标记，避免把未跑完的城镇收尾 busy 带进战斗后永久挂起
        _townFlowBusy = false;
        _townFlowBusySince = -1f;
        _battleTutorialFlowStarted = false;
        // ShowMercHud 是只读推导（2026-12-12 起真源＝RunLoadout 里塔克在不在队），这里的赋值删掉。
        WaitingEvacuate = false;
        SkillUsedThisStep = false;
        AllowBattleSkillClick = false;
        _sawPlayerSkillCast = false;
        _openingStoryPlayed = false;
        _openingStoryCo = null;
    }

    /// <summary>已废弃：引导改为打开冒险页再开战，不再从底栏直进战斗。</summary>
    public bool TryEnterTutorialBattleFromNav() => false;

    public void NotifyBattleSplashFinished()
    {
        if (BattleManager.Instance == null || !BattleManager.Instance.IsTutorialRun) return;
        // 过场若重复回调，不要把进行中的引导协程掐断（会留下气泡/卡流程）
        if (_battleTutorialFlowStarted && _flow != null) return;
        if (_flow != null) StopCoroutine(_flow);
        _battleTutorialFlowStarted = true;
        _flow = StartCoroutine(BattleRoutine());
    }

    /// <summary>
    /// 【2026-12-22 主人拍板·覆盖 12-17】由 BattleStartSequenceCoroutine 在队伍走进场、开战位停下后
    /// （FinishBattleIntro 之后）调用，弹出引导开场剧情。只播剧情、不碰战斗流程；
    /// 用独立协程跑（不占用 _flow，避免和引导主流程互相掐断），播一次即置位去重。
    /// </summary>
    public void PlayOpeningStoryEarly()
    {
        if (BattleManager.Instance == null || !BattleManager.Instance.IsTutorialRun) return;
        if (_openingStoryPlayed) return;
        _openingStoryCo = StartCoroutine(CoOpeningStoryLine());
    }

    public void NotifyPlayerSkillUsed()
    {
        SkillUsedThisStep = true;
        _sawPlayerSkillCast = true;
    }

    IEnumerator BattleRoutine()
    {
        var bm = BattleManager.Instance;
        var hint = TutorialHintUI.Ensure();
        var ui = BattleUI.Instance;
        var headTalk = BattleHeadTalkUI.Ensure();
        SkillUsedThisStep = false;
        AllowBattleSkillClick = false;
        WaitingEvacuate = false;

        // 【2026-12-13 主人拍板「引导局抽奖按钮全程显示」】从引导战第一帧起按钮就在画面上（置灰不可点）。
        // Prewarm 时若 Rules.Active 还没置位，Build 的引导分支不会走 —— 这里补一次，幂等。
        BattleEntryDraftPanel.KeepVisibleGrayed();

        // —— 0) 进关先明示启动金（2026-10-18 主人拍板；同日二次拍板：并入引导步骤播）——
        // 玩家对账懵的根因：城镇金币不带入战斗，进关发启动金（引导局现为 200），
        // HUD 从 500 跳启动金
        // 像「被扣了 300」；三拍扣的 40/50/60 花的又全是启动金——其实城镇存款一分没动。
        // 原来走 GlobalToastUI 飘过即逝，现在改成引导第 0 步气泡：先把第一波刷出来站好，
        // 启动金说明压 3 秒让玩家读完，再接「先打一波」——读字时不打架；怪的进场走位
        // 仍由 CoTeachControls 的读字空档负责（最多 5 秒，玩家一推摇杆即提前结束）。
        // 停留 3 秒想调就调这一处。
        if (bm != null) bm.UnitsCanAct = false;
        HaltUnit(Hero.Instance);
        yield return EnsureTutorialStep(bm, 1);
        // 【2026-12-16 主人拍板「局内取消抽奖、去掉抽奖币」】引导局特殊处理：不再有启动金 / 抽奖，
        // 「本局启动金 200 抽奖币…」这一步整段跳过（下线保留代码；三拍抽奖已改为脚本掉落 CoTutorialDropBeat）。
        if (SlotMachineDefs.RUN_DRAFT_ENABLED)
        {
            hint.Show(
                "本局启动金 " + SlotMachineSystem.RunStarterGold(true) + " 抽奖币（自带金币不带入战斗）· 抽价每抽 +10，抽完还剩 50",
                null, 3f);
            yield return new WaitForSecondsRealtime(3f);
        }

        // —— 0) 第一波进场 + 自动技能（选职已在冒险页完成）——
        // 【2026-10-09】摇杆已于 2026-10-05 整条链路停用（BattleJoystick 永不创建，见 BattleUI.Backpack.cs:386），
        //   这里只剩「借 3.2 秒读字时间让怪走进场」，不再有教走路这一步（第一波已在上一步刷）。
        //   冻结已提到上方「启动金说明」步骤开头，此处不再重复。
        // 【2026-12-17 主人拍板·定稿 / 2026-12-22 时机改版】开场为「黑幕 → 剧情弹窗（赛琳介绍 + 玩家回应）」：
        //   黑幕由开场章节卡承担（标题「暮影森林试炼场」，见 ChapterSplashOverlay.ShowBattleChapter）；
        //   剧情弹窗在 BattleStartSequenceCoroutine 队伍走进场、开战位停下后播（主人「等玩家走到前面停下再出现」），
        //   剧情前不再叠第二道短线黑幕（CoOpeningStoryLine 首拍 SkipReveal）。
        //   这里若发现那次还在播就等它播完（保留「播完才开打」节奏、且不重复播）；两处都没走到才兜底播一次。
        if (_openingStoryCo != null)
        {
            yield return _openingStoryCo;
            _openingStoryCo = null;
        }
        else
            yield return CoOpeningStoryLine();
        // 第一波已在上方「启动金说明」步骤里刷（EnsureTutorialStep 不看是否已刷过，
        // 重复调用会多排一波），这里 preloadStep 传 0，只保留摇杆教学空档。
        yield return CoTeachControls(bm, hint, ui, preloadStep: 0);

        // —— 1) 首波清场后进入宝箱剧情（不再刷第二小波）——
        // 2026-09-27 主人反馈「引导到自动攻击时怪还没出来」→ **先刷怪、再弹提示**。
        // 2026-09-28 再提前：第 1 波已在开场「启动金说明」步骤里刷（见上方 EnsureTutorialStep），
        // 借读字 + 3.2 秒空档走完进场，这里不再重复刷
        // （EnsureTutorialStep 不看是否已刷过，重复调用会多排一波）。
        TutorialBattleTable.EnsureLoaded();
        // 【2026-12-17 口径收口】原「热身」气泡已下线，开场台词与铺垫的唯一源是上方 CoOpeningStoryLine，
        //   想改措辞/顺序改那一处即可（旧注释指向已删除的 hint.Show，已失效）。
        if (bm != null) bm.UnitsCanAct = true;
        yield return WaitFieldClear();

        yield return WaitFieldClear(strict: true);
        if (bm != null && bm.GetAliveMonsterCount() > 0)
        {
            // 【2026-12-24】主角不自动追怪：提示推摇杆凑近才能打到远处的漏网怪
            hint.Show("还有几只漏网之鱼想溜！推摇杆追上去补刀，可别放跑它们～", null, 3f);
            yield return WaitFieldClear(strict: true);
        }

        // —— 1c) 第一抽：走正式入口 CoMidBattleDraft（冻场 → 弹面板 → 抽一次 → 解冻）。
        // 抽奖是主玩法，不是引导脚本 —— 这里的节拍只是「什么时候弹」，规则在 SlotMachineSystem。
        // 【2026-10-07 主人拍板】文案不剧透类别（主人原话「不要说这次抽的是佣兵，要给玩家惊喜」），
        // 三拍统一用 TutorialDrawBeatText —— 类别按 SlotMachineDefs.TutorialDrawOrder 定序。
        // 引导三拍的钱只有开局那 200（40+50+60=150，抽完剩 50 留本局钱包）；不再有任何中途补贴 ——
        // 2026-10-05 主人拍板「清零 + 不要总打补丁」，TUTORIAL_WAVE_BONUS_COINS 整条链路已删。
        //
        // 【2026-10-08 主人拍板】这一拍的<b>位置</b>：原来排在「打完两波（order=1 + order=2）」之后，
        //   玩家还没拿过装备、也还没体会过换装前后的差别就抽了 —— 看不出「换了装备」。
        //   现在<b>前移到第一波（order=1）清场之后</b>：先用初始武器打完一波 → 抽到装备换上 →
        //   紧接着压场波，换装带来的变强立刻看得见。【2026-12-13】总计三抽，全装备（技能默认自带，不抽）。
        // 【2026-12-16 主人拍板】局内取消抽奖后：第一件装备改成「打第 2 个怪当场掉落」（BattleManager.EquipDrop
        //   TryDropTutorialOnKill，首波 order=1 正好 2 只怪）；这里这一拍只等那件掉落链走完再放行压场波
        //   （CoTutorialDropBeat 不再重复掉）；第二、三拍照旧各掉一件。
        if (bm != null)
            yield return bm.CoMidBattleDraft(TutorialDrawBeatText);
        // 抽后刷一次头像栏（塔克在救场戏后由 EnlistTutorialMerc 入队，那里也会刷；此行保底）。
        ui?.UpdateCharacterSlots();

        // —— 1c.1)【2026-12-28 主人拍板】第二波（压场波 / 塔克剧情）之前加一波 4 只纯近战怪，引导点技能释放 ——
        // 节奏：第一波操作摇杆 → 第一抽换装 → 本波 4 近战引导放技能 → 清场 + 技能冷却 → 第三波压场波 / 塔克剧情。
        // 波次数据在 tutorial_battle.csv order=8（count=4, rangedCount=0）。
        yield return EnsureTutorialStep(bm, 8);
        yield return CoTeachSkillCast(bm, hint, ui);
        yield return WaitFieldClear(strict: true);
        // 等职业技能冷却走完再进压场波（职业技能 CD 8s，清场期间已走大半；最多再等 3s 不卡流程）
        float skillCdWait = 0f;
        while (skillCdWait < 3f && bm != null
               && ((SkillSystem.Instance != null && SkillSystem.Instance.GetPlayerSkillCooldownRemaining(0) > 0f)
                   || !bm.IsPlayerSkillGcdReady))
        {
            skillCdWait += Time.unscaledDeltaTime;
            yield return null;
        }

        // —— 1c+) 【2026-12-13 主人拍板「装备是保留的」】原来这里那句
        //   「装备是本局构筑，出战斗就清空……伙伴我给你留着，下次的你会更强。」
        //   与现在的保留口径不符，已删掉，不再弹这条提示。
        //   ⚠ 要补新台词就由主人给内容，别自己编设定。

        // —— 1d) 【2026-10-08 主人拍板】抽中武器以为能大展身手，结果十几只小怪压上来 ——
        // 主人原话：「抽中一个武器 以为大展身手的时候到了 结果来了十几个小怪
        //   正在玩家感觉要死了的时候 佣兵闪亮登场」。
        // 这一波（tutorial_battle.csv order=7）只给**数量**压迫：12 只、单体血 20~24
        // 比主流波 38~40 低，换装后一刀一只也清不完一轮，被围住自然就「要死了」。
        yield return EnsureTutorialStep(bm, 7);
        // 【2026-10-09 主人拍板】这里**不等清场** —— 等的是「被围住快撑不住」这个时刻：
        // 主人要的节奏是「十几只压上来 → 玩家觉得要死了 → 这时候塔克才登场」，
        // 真等玩家把 12 只都打完（WaitFieldClear），塔克就变成「清完场才姗姗来迟」，整段演出废掉。
        // ① 先等 12 只全部进场站定（波次是异步进场的，不能怪还没露面就开始吐槽）；
        // 【2026-12-16 主人先拍板「引导第二波剧情时间提前点」→ 再报「第二波有点太提前了，还没打就开始说了」】
        //   1.2 秒上限太短：第一只怪约 1.7 秒才走到玩家身边，所以空场就开说了。
        //   改为「至少 3 只怪已进场开打」就放行（上限 3 秒）：仍比原来等 18 只全员站定早，又不会没打就吐槽。
        yield return WaitMonstersFinishedEnter(bm, 3.0f, 3);
        // ② 【2026-10-14 主人拍板·恢复压力等待】「让玩家的血再掉少点再出现剧情」（主人原话
        //    「不是打的太狠 是打的再狠点」）—— 怪围殴把玩家血打到阈值才进躺尸剧情，
        //    「要死了」的感觉才够。10-12 曾拍板「不用打直接弹剧情」作废；
        //    阈值/超时真源在 CoWaitAmbushPressure，要调只调那里。
        //    【2026-10-16 主人拍板】阈值 20% → 40%（原话「把玩家打到40%的血塔克出现」）。
        yield return CoWaitAmbushPressure(bm);

        // —— 1e)【2026-10-09 主人拍板】第 4~9 步：十几只压上来 → 玩家躺平 → 塔克天降一趟清场 → 玩家看傻 ——
        // 主人 10-08 口述：抽到武器以为能大展身手，结果十几只压上来；正当玩家觉得要死了的时候，佣兵闪亮登场。
        // 这一段 Hero **只被冻结，绝不改写坐标**（只能等，不能推着英雄走 / 瞬移）。
        // 【2026-10-09 主人拍板删除】压场波（order=7）后面原本还接着一条 order=2 混编波拍，
        //   主人定稿的 14 步里这里是直接接塔克天降戏，中间没有「再打一波」的位置 —— 整段删掉；
        //   正常波由后面的 order=5 那一段负责。
        hint.Hide();
        if (bm != null)
        {
            bm.UnitsCanAct = false;
            HaltUnit(Hero.Instance);
        }
        // 第 4 步：吐槽一句（搞笑档：下面这三句是唯一文案源，想改措辞改这里即可）
        // 【2026-12-18 主人拍板】最前面加一句「不是说没有那么多怪吗？」（吐槽压场波才几只）。
        yield return TalkBlock(bm, headTalk, restoreAct: false,
            new TalkLine(Hero.Instance, "不是说没有那么多怪吗？", 2.4f),
            new TalkLine(Hero.Instance, "我才刚握上新装备……这就结束了？", 2.4f),
            // 第 5 步：躺尸 —— Hero 没有倒地 / 躺下动画（只有死亡动画，不能用），
            // 所以这一步只用「冻结 + 自暴自弃的台词 + 停顿」表达放弃挣扎，不变动画、不碰 transform。
            new TalkLine(Hero.Instance, "算了，我躺一会儿——你们随意。", 2.4f));
        headTalk?.HideNow();
        yield return new WaitForSecondsRealtime(0.5f);

        // 第 6~8 步：塔克天降 → 丢下「躲在我后面。」→ 一趟跑完全场，直接停在怪的身后，全体一起死。
        // 这段之前必须把场上所有怪也冻住，否则它们会在塔克跑动时追着玩家改写坐标。
        if (bm != null && bm.monsters != null)
        {
            for (int i = 0; i < bm.monsters.Count; i++)
                HaltUnit(bm.monsters[i]);
        }
        Mercenary rescuer = null;
        // CoTutorialRescueBeat 内部：① 抛物线跳进来（原样保留）② 落地丢一句「躲在我后面。」
        // ③ 逛一圈扫完直接统一判死（2026-10-12 起不再回原位，见方法内注释）。
        // ⚠ 第 7 步「躲在我后面。」放在清场**之前**（写在 CoTutorialRescueBeat 里、落地之后、起跑之前）：
        //   主人定稿的顺序是「天降 → 丢话 → 清场」，先护住玩家再动手才顺 —— 所以这里**不再**重复说第二遍。
        yield return CoTutorialRescueBeat(bm, m => rescuer = m, headTalk);

        // 第 9 步：玩家惊呆（这一句是唯一文案源，想改措辞改这里即可）
        // 【2026-10-14 主人补拍板】演出已改成「幻影一击全清」（不再挨个打），旧词
        //「他刚才是不是把所有人打了一遍？」与画面矛盾 —— 换成没看清出手的落差感。
        // 【2026-10-16 主人拍板】换成「我勒个豆」流行梗，主打崇拜+惊讶。
        yield return TalkBlock(bm, headTalk, restoreAct: false,
            new TalkLine(Hero.Instance, "我勒个豆？！", 2.4f));
        headTalk?.HideNow();

        // —— 3b)【2026-12-12 主人拍板】塔克不再抽奖：救场剧情演完直接上阵 ——
        // 天降那位替身由 RunDraftDirector.EnlistTutorialMerc 走 SpawnRunMerc 原地转正，
        // 塔克全程不消失、也不会出现两个。佣兵抽整拍删除（2026-12-13 起定序三拍全装备）。
        // 冻结的战斗在这里恢复：原来「第二抽 CoMidBattleDraft 结束」那一行的职责由本行接手，
        // 否则玩家和佣兵会一直不动、干等 WaitMonstersFinishedEnter 超时。
        hint.Hide();
        if (bm != null) bm.UnitsCanAct = true;
        RunDraftDirector.Instance?.EnlistTutorialMerc();
        ui?.UpdateCharacterSlots();   // 入队当拍就亮头像（不留到下次刷新）

        // 【2026-12-13 主人拍板】剧情明说「塔克临时加入队伍」——引导期口径：只入队本局、不写永久解锁。
        // 必须停留在点头像步之前：下一步 CoWaitMercAvatarTap 的 ShowHard 会立刻盖掉这句。
        hint.Show("塔克临时加入队伍啦，这下热闹了！", null, 2.4f);
        yield return new WaitForSecondsRealtime(2.4f);

        // —— 3c)【2026-10-15 主人拍板】引导新一步：点佣兵头像看新伙伴 ——
        // 获得佣兵弹窗已不随抽奖默认弹出（改点头像弹，见 BattleUI.OnMercAvatarClicked），
        // 这里高亮佣兵头像教玩家点一次：点了弹详情，关掉后继续；
        // 【2026-12-27】不再 60s 超时放行——没点中就重弹/继续等，必须亲手点（与天赋步同口径）。
        yield return CoWaitMercAvatarTap(hint, ui);
        hint.Hide();
        // 【2026-12-24 主人拍板】原「组队之后…不用你动手」去掉，换成贴合现在设定的组队说明
        // （佣兵自动打，主角摇杆手动走 + 靠近自动普攻）。补 3 秒停留，避免被紧跟的 hint.Hide() 同帧收掉。
        hint.Show("塔克会自动打怪放技能～你尽管用摇杆走位，靠近怪自动普攻！", null, 3f);
        yield return new WaitForSecondsRealtime(3f);

        // —— 4) 第三波：塔克已在队，跟着一起打 ——
        // 2026-10-07 主人拍板：塔克第 2 抽就招募入队了，原来这段
        //「牧师在前方眩晕被围殴 → 清场 → 三段对白 → 入队」**整段删除**，第 4 拍改成普通波次。
        hint.Hide();
        ui?.ApplySoloBattleHudPublic();
        ui?.UpdateCharacterSlots();

        // 塔克已经在队里了：这里只从佣兵管理器取场上那个单位（精英宿敌对白 / 压轴 / 撤离要用）
        var activeMercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        // 【2026-10-15 主人拍板】「跟紧我，别走散」必须**塔克**说：按引导佣兵 hireId（H003）
        // 从在场佣兵里点名，不再按槽位 [0] 取（防以后在场顺序变化把台词安到别人头上）。
        // 找不到 hireId 精确命中时退第一只（引导局在场的本来就是塔克）；一只都没有 → 报出来，台词由 TalkBlock 跳过。
        var merc = (Mercenary)null;
        if (activeMercs != null)
        {
            string tutHireId = StoryProgress.TutorialMercHireId;
            for (int i = 0; i < activeMercs.Count; i++)
            {
                var m0 = activeMercs[i];
                if (m0 == null) continue;
                if (merc == null) merc = m0;
                if (!string.IsNullOrEmpty(tutHireId) && m0.hireId == tutHireId) { merc = m0; break; }
            }
        }
        if (merc == null)
            Debug.LogError("[Tutorial] 「跟紧我，别走散」找不到在场塔克（引导佣兵没在场），台词会被跳过");

        // 【2026-10-07 主人拍板「数据表最好不要为了引导改动」】
        // 这一拍直接用表里现成的 **order=5 普通波**（4 只，含 1 远程），一个数字都不改；
        // 表上含 1 精英的 order=4 留给后面的宿敌戏（见下）。
        bm?.QueueTutorialStep(5);

        // 【2026-10-12 主人报「第三波还是看不到敌人就弹对话框」】先等这波怪进场站定再弹提示
        // （波次异步入场，原来 Queue 完立刻 hint.Show，玩家看到对话框时场上还没怪）。
        yield return WaitMonstersFinishedEnter(bm);

        // 【2026-10-14 主人拍板·方案 A】「跟紧我，别走散。」从「整波清完之后」**提到这里** ——
        //   原位置排在 WaitFieldClear + 30s 清场守卫之后，玩家得先把这一波怪全打完才看到这句，
        //   主人原话「打完之后才弹剧情跟紧我」。现在怪一进场站定就说。
        //   【2026-10-14 二次修正】解冻已提前到第二抽 CoMidBattleDraft 结束（本方法上方新增的那行）：
        //   主人报「继续后玩家和佣兵都不动，按说应该继续往前走」。现在点完继续人就恢复战斗，
        //   怪也能正常进场（不再干等 10s 超时）；本对话播的时候 TalkBlock 自行短暂冻结、播完即恢复。
        // 【2026-10-07 主人反馈「佣兵说的话太快了，没看到」】停留 0.75 → 1.9。
        yield return TalkBlock(bm, headTalk,
            new TalkLine(merc, "跟紧我，别走散。", 2.4f)); // 2026-11-23 统一：1.9→2.4 防没看清

        // 不冻结战斗：玩家可随时上前清怪。
        // 2026-09-18：这里原本会直接改写 Hero 坐标把玩家往前推（最高 18/秒），
        // 触发瞬间看起来就是「被瞬移」。只等待，绝不动画家坐标。
        if (bm != null) bm.UnitsCanAct = true;
        // 【2026-10-17 主人拍板】敌人按距离打所有我方单位（玩家/佣兵），不再全程锁英雄。
        // 波刷出时已带 hero 锁（flank 波自动 target=hero），战斗恢复前解锁，塔克也会被怪打。
        bm.ClearMonsterForcedTargets();
        // 【2026-10-16 主人拍板】删与开场重复的「自动攻击」教学，顺接塔克「跟紧我」（第三波已组队）
        // 【2026-12-24 主人拍板】贴合新设定：摇杆手动走位靠近后自动普攻，塔克自动搭把手
        hint.Show("又来一波啦！推摇杆凑近就开打，塔克会给你搭把手的～", null, 5f);
        yield return WaitFieldClear(strict: true);
        // 清场兜底：WaitFieldClear 靠「存活数 + 未刷出波次」连读 0.45s 判定已清，
        // 遇到刷怪空窗 / 存活数同帧缓存会提前返回。
        // 这里再按现成的存活怪计数确认一次，确保场上真的清空了才继续（上限 30s，不会卡死流程）。
        float clearGuard = 0f;
        while (bm != null && clearGuard < 30f
               && (bm.GetAliveMonsterCount() > 0 || bm.HasPendingWaves))
        {
            clearGuard += Time.unscaledDeltaTime;
            yield return null;
        }
        bm.ClearMonsterForcedTargets();

        // —— 3b+)【2026-12-18 主人拍板】原「普通波清完再送一件」整块已删除：
        // 第二件装备改到精英波对白说完、放手开打时掉落（见下方精英段末尾）。
        // 原来的引导句「打出感觉了吧？再送一件趁手的。」与 2.5s 等 toast 一并删掉。
        ui?.UpdateCharacterSlots();

        AllowBattleSkillClick = false;

        // 【2026-10-14 主人拍板·方案 A】「跟紧我，别走散。」已提到上面 WaitMonstersFinishedEnter 之后，
        //   这里不再重复播 —— 原位置在清场守卫之后，玩家要打完一整波才看到这句话。
        headTalk?.HideNow();
        hint.Hide();

        // —— 第三次抽（技能）【2026-12-13 主人拍板·已下线】——
        // 主人原话「不是说了只能抽到装备」：引导局抽奖只出装备，技能默认出战自带（CarriedSkills 默认 heal_spring），
        // 不再从抽奖出。TutorialDrawOrder 同步改为 3 拍全装备，启动金 220 → 150（40+50+60）。
        // 原固定发「治愈之泉」的 DraftPool.CollectNewSkills 引导分支保留不删（正式关随机池不受影响，勿再启用这一拍）。
        // if (bm != null)
        //     yield return bm.CoMidBattleDraft(TutorialDrawBeatText);
        // if (bm != null) bm.UnitsCanAct = true;

        // —— 5) 精英宿敌：认出塔克 → 放狠话 → 打到残血留遗言 ——
        // 【2026-10-07 主人拍板】精英和塔克有过节：出场点名挑衅，被塔克打死前留一句
        //「我不过是个小杂鱼……你前面的路将会是一片黑暗」，然后塔克「……」「走吧」收尾。
        // 用表里现成的 **order=4**（本来就是「含 1 精英」那波，HP 档 55~65），不新增、不改数值。
        var stepElite = TutorialBattleTable.GetStepOrDefault(4);
        if (stepElite.eliteCount > 0)
        {
            // 【2026-11-23 主人拍板】玩家这句挪到精英进场后、与精英/塔克对白同一次 TalkBlock 串行播：
            // 原先排在 Boss 大图之前，大图砸下来时气泡已被 TalkBlock 收掉，玩家「还没看清就没了」。
            // 这里只留 Boss 大图；台词见下方 CoFindWaveElite 之后的 TalkBlock。
            // 2026-10-09 主人拍板：Boss 大图 wave_boss_incoming 本来就写着「首领来袭」，
            // 这里再传副标题 = 上面图片 + 下面文字两个提示（主人口中的"上下 2 个首领来袭"）。
            // 去掉文字，只留大图；Boss 波一律不叠副标题（与 BattleManager 2026-10-07 口径一致）。
            yield return BattleWaveAnnounceUI.CoPlay(BattleWaveAnnounceUI.Kind.Boss);
        }
        // 2026-10-09 主人拍板：order=4 是 around 波，QueueTutorialStep 里 around 缺 forcedTarget
        // 会直接 return（"跳过以免围空点"）→ 这波根本没排上，场上没有精英，主人才"没见到精英怪就结束了"。
        // 这里补上围杀目标（英雄），让这波真正刷出、含 1 只放大精英（eliteCount=1）。
        // 【2026-10-17 主人拍板】forcedTarget 只当 around 波的定位锚点用，刷出后立即解锁 ——
        // 精英和小怪都按距离打玩家/塔克，不再全程锁英雄。
        // 【2026-10-28 主人拍板「精英出现后先说话，再开始准备放技能」】精英波入场走「剧情前置暂停」窗：
        // 冻场（UnitsCanAct=false）但放行进场（AllowMonsterMapEnter=true）—— 怪只走到屏幕边缘站定，
        // 不提前贴脸开打/放技能（原来 UnitsCanAct=true 放开进场，远程精英攻击距离远，
        // 进场途中就提前结束进场开打，宿敌对白弹在它还飘在天上的时候）。
        // 精英进镜头站定后先说宿敌对白（下方 TalkBlock），说完才放开动手 + 充技能。
        if (bm != null)
        {
            bm.UnitsCanAct = false;
            bm.AllowMonsterMapEnter = true;
        }
        yield return EnsureTutorialStep(bm, 4, forcedTarget: Hero.Instance);
        bm.ClearMonsterForcedTargets();
        // 【2026-11-29 主人拍板】塔克的全队盾前面普通波一直留住，到精英波才放行：
        // 放行后靠原有自动 CD 链放出（对白解冻即放），不额外多放一发、不改 CD 数值。
        merc?.SkillCaster?.ReleaseTeamShieldHold();
        // 【2026-10-16】「组队后佣兵会自动战斗」已提前到塔克入队后（本方法上方二抽头像步收尾处），
        // 这里不再重复 Show —— 原位置压在精英波预告之后，主人报「有点靠后了」。

        Monster rival = null;
        // 【2026-10-19 主人拍板「血条到底再弹遗言」】宿敌一找到就挂「死亡门」（holdAtDeathDoor）：
        // 血量被打到底不判死（钳在 1 点、血条到底），遗言说完解除后由下方判死收尾 ——
        // 遗言永远不会被玩家抢先打死而跳过，且弹出时机必然是血条到底那一刻。
        yield return CoFindWaveElite(bm, m =>
        {
            rival = m;
            if (rival != null) rival.holdAtDeathDoor = true;
        });

        if (rival != null && !rival.isDead)
        {
            // 【2026-12-13 主人拍板「精英入场就是放砸地技能，放完后再弹对话」】
            // 放在对白之前：进场站定 → 原地砸一发（跳过来砸）→ 砸完冻回 → 再走下面的宿敌对白。
            yield return CoEliteEntrySlam(bm, rival);

            // 【2026-10-07 / 2026-11-23】气泡停留一律往 2 秒以上给。
            // 【2026-11-23 主人定稿·本版】玩家吐槽 → 精英点名（老大交代/使盾的）→ 塔克反问「你认识我？」→
            // 精英「我看你也没什么特别的。」→「让我来试试你的实力吧。」（后两句是以前那版的原话）。
            // 原「说的就是你，别装了！」「嘴倒是挺硬。」两句本版删除（主人 2026-11-23 给的顺序里没有）。
            // 塔克红线：不得出现「本小姐」等女性自称（赛琳的口头禅，见 TutorialDirector.Town.cs:607）。
            // 「老大特意交代过：当心那个使盾的」= 塔克线的起点：有人知道塔克下裂隙在查什么，所以让手下防着他。
            // 这个坑在第一章最后 Boss 后由 Chapter1Story.PlayTuckerClosure 填（带塔克才播，不抢主线）。
            // 【2026-11-23 主人拍板「分成每句一个气泡」】一句台词 = 一个 TalkLine = 一个气泡，
            // 禁止再用 \n 把多句塞进同一个气泡（气泡宽锁死 260、26 号字一行约 8 字，
            // 塞 3 句会被折成 5 行、字贴边框，主人原话「怎么和在一起了 这么难看」）。要加长台词就多加一拍。
            yield return TalkBlock(bm, headTalk, restoreAct: false,
                new TalkLine(Hero.Instance, "好家伙，来了个更大的？！", 2.4f),
                new TalkLine(rival, "老大特意交代过：", 2.2f),
                new TalkLine(rival, "当心那个使盾的。", 2.2f),
                new TalkLine(merc, "你认识我？", 2.4f),
                new TalkLine(rival, "我看你也没什么特别的。", 2.4f),
                new TalkLine(rival, "让我来试试你的实力吧。", 2.6f));
            // 【2026-10-28 主人拍板】对白说完才放开：关掉进场暂停窗，怪从屏幕边缘推进到交战位开打；
            // 技能 Energy 由下一步 CoWatchPlayerSkill 充满 →「先说话，再开始准备放技能」。
            if (bm != null)
            {
                bm.UnitsCanAct = true;
                bm.AllowMonsterMapEnter = false;
            }
        }
        else
        {
            Debug.LogError("[Tutorial] 精英波没找到精英单位（order=4 的 eliteCount 是不是写 0 了？），宿敌对白跳过");
            // 【2026-10-28】精英没刷出来也要解冻关窗，否则全场永久冻结、引导卡死
            if (bm != null)
            {
                bm.UnitsCanAct = true;
                bm.AllowMonsterMapEnter = false;
            }
        }

        // —— V6 P3：这一波充满能量，让玩家看见技能自动放出去 ——
        yield return CoWatchPlayerSkill(bm, hint);

        if (rival != null)
        {
            yield return CoEliteLastWords(bm, headTalk, rival);
            // 【2026-10-14 主人拍板】遗言播完**立即播死亡动画**，塔克不再冲上来补一刀 ——
            // 原「塔克收头」演出（CoTuckerFinishElite：冻场 → 冲身侧 → 挥剑+闪电 → 判死）整段删除。
            // 现在遗言说完直接判死，精英走自己的死亡动画。
            if (rival != null && !rival.isDead)
            {
                // 死亡门已在 CoEliteLastWords 的 finally 里解除，这刀演出伤害能正常判死
                bool canActBefore = bm.UnitsCanAct;
                bm.UnitsCanAct = false;
                rival.TakeDamage(TutorialRescueDamage, false, true, true, 0, merc, suppressDamageText: true);
                Debug.Log("[Tutorial] 精英宿敌：遗言完直接判死（不演塔克收头）");
                bm.UnitsCanAct = canActBefore;
            }
        }

        yield return WaitFieldClear(strict: true);

        // —— 第 5 拍【2026-12-12 新增·第 3 次装备抽】：精英清完、回城前的战利品 ——
        hint.Show("漂亮，打赢啦！战利品挑一件带走～", null, 3f);
        if (bm != null)
        {
            yield return bm.CoMidBattleDraft(TutorialDrawBeatText);
            bm.UnitsCanAct = true;
        }

        // 【2026-11-23 主人拍板·一个气泡一句】原「……」+「走吧。」两个气泡合并成一句，塔克不说话直接走。
        yield return TalkBlock(bm, headTalk,
            new TalkLine(merc, "走吧。", 2.4f)); // 2026-11-23 统一：2.0→2.4 防没看清
        headTalk?.HideNow();
        hint.Hide();

        // —— 14)【2026-11-01 主人拍板】引导结尾不再进传送门（主人原话「不要有进传送门这个了，直接出结果」）：
        // 塔克「走吧」说完停 0.6 秒，直接接引导撤离结算（战斗结果界面 → 点确定回城接剧情）。
        // 旧的「开门 → 全员走入门 → 结算」链（BeginTutorialPortalExit）保留不再被引导调用。
        yield return new WaitForSecondsRealtime(0.6f);
        if (bm != null)
            bm.TriggerTutorialEvacuateWithSettlement();
        else
            Debug.LogError("[Tutorial] 引导收尾失败：BattleManager 为空，无法接撤离结算");

        _battleTutorialFlowStarted = false;
        _flow = null;
    }

    // ============================================================
    // 【2026-10-15 主人拍板】引导新一步：点佣兵头像看新伙伴
    // 获得佣兵弹窗改为点头像弹出（不再抽中默认弹，见 BattleUI.OnMercAvatarClicked /
    // MercObtainPopupUI.ShowFromEntry）。引导局在二抽（塔克入队）后高亮佣兵头像，
    // 等玩家点一次；BattleUI.OnMercAvatarClicked 点到人后回调 NotifyMercAvatarTapped()。
    // 【2027-01-02 主人批准】加 20s 超时护栏：期间照旧等玩家亲手点（1.5s 重弹指引），超时未点中则自动放行防云测死等。
    // ============================================================
    bool _mercAvatarTapped;
    const float MercAvatarTapTimeoutSec = 20f;

    /// <summary>BattleUI.OnMercAvatarClicked 点佣兵头像后回调（引导这一步等的就是这一下）。</summary>
    public void NotifyMercAvatarTapped() => _mercAvatarTapped = true;

    IEnumerator CoWaitMercAvatarTap(TutorialHintUI hint, BattleUI ui)
    {
        _mercAvatarTapped = false;
        WaitingMercAvatarTap = true;   // 【2026-11-20】开闸：仅这一步允许点头像
        var slotRt = (ui != null && ui.mercSlot1 != null && ui.mercSlot1.root != null)
            ? ui.mercSlot1.root.transform as RectTransform : null;
        // 2026-12-13 字数统一：压到 23 字，气泡两行收尾，末行不留孤字。
        hint.ShowHard("快点点新伙伴的头像！底细如何，本小姐全打听好啦～", slotRt);
        float retryAt = Time.unscaledTime;
        float waitedSec = 0f;
        while (!_mercAvatarTapped && waitedSec < MercAvatarTapTimeoutSec)
        {
            waitedSec += Time.unscaledDeltaTime;
            // 【2026-12-27】气泡被同屏其它提示收掉时重弹（1.5s 节流），直到玩家真的点中头像
            if (hint != null && !hint.IsVisible && Time.unscaledTime - retryAt >= 1.5f)
            {
                retryAt = Time.unscaledTime;
                hint.ShowHard("快点点新伙伴的头像！底细如何，本小姐全打听好啦～", slotRt);
            }
            yield return null;
        }
        if (!_mercAvatarTapped)
        {
            MercObtainPopupUI.CloseIfOpen();
            Debug.LogWarning($"[Guide] 点佣兵头像超过 {MercAvatarTapTimeoutSec:F0}s 未点中，超时护栏放行后续引导");
        }
        WaitingMercAvatarTap = false;  // 【2026-11-20】关闸：引导其它时刻点头像一律吞掉
    }

    static void HaltUnit(UnitBase u)
    {
        if (u == null || u.rb == null) return;
        u.rb.velocity = Vector2.zero;
    }

    /// <summary>放技能的点击目标：锚技能栏里「治愈之泉」那一格（找不到则整条技能栏）。</summary>
    static RectTransform ResolvePlayerSkillTarget(BattleUI ui)
    {
        if (ui == null) return null;

        // 【2026-12-14 主人报「引导让点技能却指着头像」】文案说「点右下角的技能图标」，
        // 手指必须落在技能栏槽上，不再锚玩家头像（旧「点头像放技能」设计已废）。
        if (ui.runSkillSlots != null && ui.runSkillSlots.Count > 0)
        {
            // 2026-12-24：槽 0 是职业技能，携带技能从槽 1 起 —— 必须按底部槽位表取下标。
            var ids = RunLoadout.IsActive ? RunLoadout.SkillBarIds() : null;
            int idx = -1;
            if (ids != null)
            {
                for (int i = 0; i < ids.Count && i < ui.runSkillSlots.Count; i++)
                {
                    if (string.IsNullOrEmpty(ids[i])) continue;
                    if (PlayerSkillDefs.ResolveRealSkillId(ids[i]) == "heal_spring") { idx = i; break; }
                }
            }
            if (idx >= 0)
            {
                var rt = ResolveSkillSlotTarget(ui, idx);
                if (rt != null) return rt;
            }
        }

        // 兜底：整条技能栏（仍指向底部技能区，绝不回退到头像）。
        if (ui.skillSlotRoot != null && ui.skillSlotRoot.gameObject.activeInHierarchy)
            return ui.skillSlotRoot as RectTransform;
        return null;
    }

    /// <summary>
    /// 按底部槽位下标取技能栏真正挂 Button 的 SkillSlotClick（硬遮罩挖洞点击转发目标）。
    /// 【2026-12-19 主人报「引导点技能没反应」】TutorialHintUI.OnHoleClicked 只在 highlight 自身/父链找 Button；
    /// 技槽 Button 挂在子节点 SkillSlotClick 上，返回 slot.root 会让转发落空 → 必须指到 SkillSlotClick。
    /// </summary>
    static RectTransform ResolveSkillSlotTarget(BattleUI ui, int slotIndex)
    {
        if (ui == null || ui.runSkillSlots == null
            || slotIndex < 0 || slotIndex >= ui.runSkillSlots.Count) return null;
        var slot = ui.runSkillSlots[slotIndex];
        if (slot == null || slot.root == null || !slot.root.activeInHierarchy) return null;
        var clickRt = slot.root.transform.Find("SkillSlotClick");
        return (clickRt != null ? clickRt : slot.root.transform) as RectTransform;
    }

    struct TalkLine
    {
        public UnitBase speaker;
        public string text;
        public float hold;
        public TalkLine(UnitBase s, string t, float h) { speaker = s; text = t; hold = h; }
    }

    /// <summary>
    /// 一段对话只冻一次全场；台词直接 yield CoPlayLine，点一下跳字、再点跳句。
    /// 说话人缺失则跳过该句，不卡流程。
    /// restoreAct=false 时对话结束后保持冻结（入队等关键段用）。
    /// </summary>
    static IEnumerator TalkBlock(BattleManager bm, BattleHeadTalkUI talk, params TalkLine[] lines)
    {
        yield return TalkBlock(bm, talk, true, lines);
    }

    static IEnumerator TalkBlock(BattleManager bm, BattleHeadTalkUI talk, bool restoreAct, params TalkLine[] lines)
    {
        if (talk == null || lines == null || lines.Length == 0)
            yield break;

        TutorialHintUI.Instance?.Hide();

        bool prev = bm == null || bm.UnitsCanAct;
        if (bm != null) bm.UnitsCanAct = false;

        try
        {
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.speaker == null || line.speaker.isDead || string.IsNullOrEmpty(line.text))
                    continue;
                yield return talk.CoPlayLine(line.speaker, line.text, line.hold);
            }
        }
        finally
        {
            talk.HideNow();
            // 【2026-10-20 保险】只解自己冻的场：进场时场已被冻（prev=false）说明冻场归别人管，
            // 结束后不接管——否则若对白期间第三方已解冻，这里会把场重新压死成永久冻结
            // （精英残血站桩、流程停摆的成因）。正常路径（prev=true）行为完全不变。
            if (bm != null && prev)
                bm.UnitsCanAct = restoreAct;
        }
    }

    /// <summary>单句兼容入口。</summary>
    static IEnumerator TalkHeld(BattleManager bm, BattleHeadTalkUI talk, UnitBase speaker,
        string content, float hold)
    {
        yield return TalkBlock(bm, talk, new TalkLine(speaker, content, hold));
    }

    /// <summary>
    /// 【2026-12-17 主人拍板·定稿】引导开场：黑幕字幕（场景）→ 剧情弹窗（前台赛琳介绍 + 玩家回应），
    /// 说完关窗再放行首波。单一职责：只负责「播这段 + 等关窗」，不碰刷怪 / 冻场（仍留在 BattleRoutine 原流程）。
    /// 异常 / 超时一律放行，绝不能把引导卡在剧情窗里（沿用 BattleManager.StageStory.cs 的成熟兜底口径）。
    /// </summary>
    IEnumerator CoOpeningStoryLine()
    {
        // 已播过就不再重播（进场站定后 BattleStartSequenceCoroutine 会先调一次 PlayOpeningStoryEarly）。
        if (_openingStoryPlayed) yield break;
        _openingStoryPlayed = true;

        bool done = false;
        bool playing = false;
        // 引导战从 Boot 直进、跳过 Town，玩家 / 前台立绘未必预热过；播前预热，避免首帧同步加载卡顿。
        StoryPortraits.Warmup(StoryPortraits.Player, StoryPortraits.Receptionist);
        try
        {
            // 【2026-12-17 主人拍板·定稿】黑幕已由开场章节卡承担（标题「暮影森林试炼场」，见 ChapterSplashOverlay），
            // 剧情前不再叠第二道短线黑幕（首拍 SkipReveal 让 PlayRoutine 跳过 PlayIntroVeil，避免连出两次黑幕）。
            // 文案形态改为主持人（前台赛琳）介绍 + 玩家回应两句，替换原先那批「氛围铺垫」：
            //   主人拍板删掉原先那两句前后不搭的氛围描述，
            //   改为赛琳介绍训练场「简单、怪不多」→ 玩家「昨天申请今天就通过，太顺利了吧……只好上了」，
            //   收尾点名「等着我，艾丽娅，我会找到你的」（原来不点名，本次主人定稿点名）。
            var beats = new List<StoryBeat>
            {
                StoryDirector.Solo("赛琳", "这里是为新手准备的训练场。放心，很简单，不会有很多怪的。", StoryPortraits.Receptionist).SkipReveal(),
                StoryDirector.Solo("你", "昨天刚申请今天就通过了，这也太顺利了吧。算了，只好上了。等着我，艾丽娅，我会找到你的。", StoryPortraits.Player),
            };
            StoryDirector.Ensure().Play(beats, () => done = true);
            playing = true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Tutorial] 开场剧情播放异常，直接放行首波: " + e.Message);
            // 剧情可能已开播（timeScale 被压 0）：强制收干净再放行，别把引导定格在黑屏。
            StoryDirector.Ensure().StopPlaying();
            var dlg = DialogueUI.Instance;
            if (dlg != null) dlg.Hide();
        }
        if (!playing) yield break;

        float watchdog = 0f;
        while (!done)
        {
            watchdog += Time.unscaledDeltaTime;
            if (watchdog >= 60f)
            {
                Debug.LogWarning("[Tutorial] 开场剧情回调 60 秒未完成，强制放行首波");
                StoryDirector.Ensure().StopPlaying();
                break;
            }
            yield return null;
        }
    }

    /// <summary>
    /// 进战后的开场：借读字空档教「在下面板滑动走位 + 自动普攻」，同时让第一波怪走进场。
    /// 【2026-12-25 主人拍板】引导第一步：复用下面板已有 zhezhao 压暗面板 → 面板中央显示摇杆 →
    /// 手指贴着摇杆球画圈演示；软提示不锁点击，玩家真滑动面板即提前收尾，超时兜底放行。
    /// </summary>
    /// <param name="preloadStep">&gt;0 时在技能提示之前先把这一波刷出来（让怪借读字时间进场）。</param>
    static IEnumerator CoTeachControls(BattleManager bm, TutorialHintUI hint, BattleUI ui, int preloadStep = 0)
    {
        // 【2026-12-22 主人拍板】等黑幕（章节卡）收完再继续，避免引导框抢在黑幕前面。
        while (ChapterSplashOverlay.Current != null && !ChapterSplashOverlay.Current.IsFinished)
            yield return null;

        if (bm != null) bm.UnitsCanAct = true;

        yield return null;   // 等一帧让下面板布局 / 演示区量好再指过去
        const float TeachMaxWait = 5f;
        // 【2026-12-27】与每关开战提醒共用同一套演示视觉 / 文案（turns<=0 保持引导原有超时或玩家接管收尾）
        BattleJoystick.BeginDemoVisual(-1f, TeachMaxWait);

        try
        {
            // 2026-09-28 主人反馈「第一波的敌人出来的还是晚，再早点」：
            // 把第 1 波的刷怪提到技能提示之前，利用读字空档让怪走进场。
            if (preloadStep > 0)
                yield return EnsureTutorialStep(bm, preloadStep);

            // 玩家真推摇杆就提前结束演示（再留 0.4 秒让他走两步），没推满 TeachMaxWait 兜底放行。
            bool tried = false;
            float waited = 0f;
            while (waited < TeachMaxWait)
            {
                if (BattleJoystick.Instance != null && BattleJoystick.Instance.IsHeld)
                {
                    tried = true;
                    break;
                }
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (tried)
                yield return new WaitForSecondsRealtime(0.4f);
        }
        finally
        {
            BattleJoystick.EndDemoVisual();
        }

        // 【2026-12-24 修「摇杆只能滑一下就消失」】这里绝不写 UnitsCanAct=false + HaltUnit：
        // 下方 BattleRoutine 紧接着就把 UnitsCanAct 改回 true，那两行只会把正在按住推摇杆的玩家
        // 触发 BattleJoystick.TickAutoVisibility → ForceRelease 收掉摇杆并停住主角。
        // 收掉演示气泡即可，玩家手指不松摇杆继续跟手，接下来清场阶段保持可操作。
        if (bm != null) bm.UnitsCanAct = true;
    }

    /// <summary>
    /// 【2026-12-28 主人拍板】order=8（4 只纯近战）技能点击引导：等本波怪进屏、职业技能就绪时，
    /// 高亮底部槽 0 引导玩家亲手点一次释放（与后段 CoWatchPlayerSkill 的「受伤回血」形成递进）。
    /// 复用 ManualHealTutorialOpen（点技能教学窗：屏蔽摇杆/自动链）+ ShowHard 挖洞转发点击；
    /// 玩家点了立即收，超时 / 英雄阵亡 / 战斗结束即放行，绝不卡引导流程。
    /// </summary>
    IEnumerator CoTeachSkillCast(BattleManager bm, TutorialHintUI hint, BattleUI ui)
    {
        if (bm == null || hint == null) yield break;
        var ids = RunLoadout.IsActive ? RunLoadout.SkillBarIds() : null;
        if (ids == null || ids.Count == 0 || !RunLoadout.IsCareerSkillId(ids[0]))
            yield break;   // 槽 0 不是职业技能时跳过，避免高亮空槽 / 放不出去的技能

        // 等首波怪进屏且可行动（最多 4 秒），借这段让怪走到可打距离
        float waitMonster = 0f;
        while (waitMonster < 4f)
        {
            if (bm.UnitsCanAct && Hero.Instance != null && !Hero.Instance.isDead
                && !CareerSkillExecutor.IsCharging && bm.IsPlayerSkillGcdReady
                && HasVisibleMonster(bm))
                break;
            waitMonster += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!bm.UnitsCanAct || Hero.Instance == null || Hero.Instance.isDead || !HasVisibleMonster(bm))
            yield break;

        // 清冷却 + 重置 GCD + 刷技能栏：保证引导这一刻图标可点（与 CoWatchPlayerSkill 同口径）
        SkillSystem.Instance?.ClearPlayerSkillCooldowns();
        bm.ResetPlayerSkillGcd();
        RunSkillBarUI.Refresh();
        yield return null;

        var target = ResolveSkillSlotTarget(ui, 0);
        if (target == null) yield break;

        _sawPlayerSkillCast = false;
        ManualHealTutorialOpen = true;
        bool casted = false;
        try
        {
            hint.ShowHard("别光顾着走位啦～点一下右下角亮着的技能，让它尝尝厉害！", target);
            float t = 0f;
            const float wait = 8f;
            while (t < wait)
            {
                if (_sawPlayerSkillCast) break;
                if (Hero.Instance == null || Hero.Instance.isDead || !bm.isInBattle) break;
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            casted = _sawPlayerSkillCast;
        }
        finally
        {
            ManualHealTutorialOpen = false;
            hint.Hide();
        }
        if (casted)
        {
            hint.Show("就是这样！技能好了就点一下，别攒着～", null, 2f);
            yield return new WaitForSecondsRealtime(1.5f);
        }
    }

    /// <summary>场上是否有活且在战斗视口内的怪（与 CareerSkillExecutor.PickTarget 同口径）。</summary>
    static bool HasVisibleMonster(BattleManager bm)
    {
        var list = bm.monsters;
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (m != null && !m.isDead && m.gameObject.activeInHierarchy && GameConfig.IsInCombatViewport(m))
                return true;
        }
        return false;
    }

    /// <summary>清场后：教程内直接刷下一波，不播正式关的波次预告（避免剩最后一只怪时卡住感）。</summary>
    static IEnumerator CoTutorialNextWave(BattleManager bm, TutorialHintUI hint, float delaySec, int order)
    {
        hint.Hide();
        yield return EnsureTutorialStep(bm, order);
    }

    /// <summary>
    /// 教程刷怪兜底：最多重试 3 次，每次等两帧看有没有真出怪。
    /// 导演只点步进号；人数/进场/HP 由 QueueTutorialStep 读表。
    /// </summary>
    static IEnumerator EnsureTutorialStep(BattleManager bm, int order, float? anchorX = null, UnitBase forcedTarget = null)
    {
        if (bm == null) yield break;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            bm.QueueTutorialStep(order, anchorX, forcedTarget);
            yield return null;
            yield return null;
            if (bm.GetAliveMonsterCount() > 0)
            {
                Debug.Log($"[Tutorial] 刷怪成功 step={order} attempt={attempt + 1} alive={bm.GetAliveMonsterCount()}");
                yield break;
            }
            Debug.LogWarning($"[Tutorial] 刷怪未出怪 step={order} attempt={attempt + 1}，重试");
            yield return new WaitForSecondsRealtime(0.25f);
        }
        Debug.LogError($"[Tutorial] 连续 3 次刷怪失败 step={order}，跳过本波以免卡流程");
    }

    /// <summary>
    /// 引导三拍抽奖的统一文案（2026-10-07 立；2026-12-13 收敛为三拍全装备，文案口径不变）。
    ///
    /// <para>① <b>不剧透类别</b>：原来写的是「这次是伙伴 / 这次是本命技能」，
    /// 主人原话「不是说过不要说这次抽的是佣兵吗，要给玩家惊喜」——抽到什么自己开出来才有惊喜感。</para>
    /// <para>② <b>三拍同一句</b>：文案只有这一个出口，别在三处各写一份（铁律「不多入口」）。</para>
    /// </summary>
    // 【2026-10-16 主人拍板】「奖励你抽一次」→「奖励一抽」，前半加一句夸（三拍仍同一句出口）
    // 【2026-10-18 主人拍板】引导全程换前台小姐口吻；同日人设定稿＝御姐傲娇（原可爱版口径作废）
    // 2026-12-13 字数优化：原句「清得漂亮。奖励一抽——开出什么全看手气。」换行后第二行只剩「气。」
    // → 删破折号与「开出什么」，缩到 14 字，弹窗一行放得下；不剧透类别 / 三拍同一出口的口径不变。
    const string TutorialDrawBeatText = "清得漂亮！奖励一抽，全看手气。";
}
