using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 局内构筑导演（肉鸽影子的落地点）：
/// 1) 进战把 <see cref="RunLoadout"/> 的技能/佣兵灌进战斗；
/// 2) 升级时弹「方向 → 三选一」（技能 / 佣兵 / 装备）；
/// 3) 技佣兵与技能全部走本局构筑，不写城镇酒馆存档；本局结束即作废，金币/天赋石照常保留。
/// 佣兵不再随关卡自动升级，只能靠抽卡升。
/// </summary>
public class RunDraftDirector : MonoBehaviour
{
    public static RunDraftDirector Instance { get; private set; }

    /// <summary>局内佣兵相对玩家脚下的生成偏移（屏外走入不可用时回落的兜底偏移）。</summary>
    const float MercSpawnOffsetX = 1.6f;

    /// <summary>抽到佣兵屏外走入：相机左缘再往外扩的世界单位（保证整只都在屏外，量级同开战入场 PARTY_ENTER_FROM=1.15）。</summary>
    const float MercWalkInOffscreenPad = 1.1f;

    public static RunDraftDirector Ensure(BattleManager bm)
    {
        if (Instance != null) return Instance;
        var go = new GameObject("RunDraftDirector");
        if (bm != null) go.transform.SetParent(bm.transform, false);
        return go.AddComponent<RunDraftDirector>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ============================================================
    // 进战
    // ============================================================

    public void OnRunStart()
    {
        var job = PlayerJobDefs.GetSelected();

        // 引导局：走内存模式构筑，不读不写 PlayerPrefs，撤离后整包丢掉
        bool tutorial = BattleManager.Instance != null
            && BattleManager.Instance.Rules != null
            && BattleManager.Instance.Rules.EnableRunDraft;

        // 【2026-10-31 主人拍板「竞技场中途退出不要显示上次战斗中途退出」】竞技场照引导局同一口径
        // 走**内存模式**：单场挑战的构筑只在内存里，进盘不落 PlayerPrefs —— 中途杀进程什么都不留，
        // 下次启动既没有中断快照（BattleStateSaver 竞技场同样不写）也没有可续局，
        // 「继续上一局 / 重新开始」弹窗与「按撤离失败结算金币」提示都无从触发；
        // 构筑也绝不会串进下一场主线局（此前中途退出后盘上残留竞技场构筑会被主线静默续走）。
        bool arenaMemory = BattleManager.Instance != null
            && BattleManager.Instance.Mode != null
            && BattleManager.Instance.Mode.Id == BattleModeId.Arena;

        bool resumed = false;
        if (tutorial || arenaMemory)
            RunLoadout.BeginMemoryMode(job);
        else
        {
            // 【2026-10-31 收口】上一局若残留内存态（异常退出没走 EndRunLoadout），
            // 主线进本前先退干净 —— 否则 MemoryMode 会让 ResumeOrBegin 开出的主线局全程不落盘
            //（中断局/构筑全丢）。非内存态时本调用是无害空转。
            RunLoadout.EndMemoryMode();
            // 【2026-11-12 主人拍板「不要续局这个功能，一律全新开局」】非裂隙一律 BeginNew，
            // 不再读盘续「上一局」：技能/佣兵/装备/抽数/局内金币池全部从零起，
            // 下方 !resumed 分支会把启动金、免费抽额度、保底计数一并重置。
            // 裂隙例外：它的「每 10 层记录点」快照由 EndlessRiftCheckpoint.WriteSnapshotToPrefs
            // 顶到盘上，必须靠 ResumeOrBegin 读回（不是中断续局，是玩法本身的存档点）。
            var bm = BattleManager.Instance;
            if (bm != null && bm.IsEndlessRift)
                resumed = RunLoadout.ResumeOrBegin(job);
            else
            {
                RunLoadout.BeginNew(job);
                resumed = false;
            }
        }

        // 开局启动金：**每局只补一次**（2026-10-05 主人拍板「开始金币是每局的，不是每关的」）。
        // 续关（resumed=true）不再补。
        // 【2026-10-10 主人拍板】不再发另一套抽奖币 —— 直接进局内金币钱包（BattleManager.currentGold），
        // 「进战斗只带启动金」：城镇金币不带进战斗，HUD 上那个数就是本局能花的钱，抽一次立刻看得见在减。
        // ⚠ 2026-10-05 主人最终口径：**战斗内的都是局内的** —— 所以下面几笔都是「进得来、带不走」的
        //   局内金币（走 BattleManager.AddRunGold(n, false)，抬高本局起点 → 结算差额不含它们）。
        //   局外金币 Gold **只有**结算界面按通过关卡数发（StageGoldDefs）＋ 局内真正赚到的那部分。
        //   局内金币的全部来源（**就这三条，别处不再有第二个给币口径**）：
    //     ① 每局启动金：**正式关 200 / 引导局 270**（GrantRunStarterGold，2026-10-14 主人拍板；
    //       2026-10-23 拍板引导局也归 200）+ 初始资金天赋每级 80
    //       【2026-10-29 主人拍板】正式关档 200 → **100**（「正式关卡每关给100抽奖币」；10-24 打完就清后每关=一局）。
        //     ② 每关通关：50 起，**每关 ×1.4 递增**，单关封顶 200（GrantStageCoins，
        //        金币本不发 —— Mode.GrantsRunCoins=false）
        //     ③ 抽中「金币」安慰奖（一抽价 × 0.8，首抽 40 → 32；2026-11-25 主人拍板「返还当次抽奖的80%」）
        //   ⚠【2026-10-10 主人拍板】抽价每抽 ×1.1 不封顶、通关产出每关 ×1.4 复利 →
        //     前期紧、后期松（单关产出第 6 关起触顶 200，之后每关都够抽 1~2 次）。
        //   ⚠【2026-10-13 主人拍板】启动金 270 → 200（「正式关的金币改成200 / 抽的太容易了」），
        //     开局只够 2 抽、第 2 关进关差一抽 —— 前期更紧是主人要的口径。
        //   ⚠【2026-10-14 主人拍板】引导局启动金保持 270，三拍照常**扣钱**、不送免费抽（旧免费额度已删）。
        //     【2026-10-23 主人拍板】抽价改 40 起、每抽 +10 后引导金也归 200（三拍 150，仍兜得住）。
        if (!resumed)
        {
            // 金币本免费抽额度每局重算（ResetStageFreeDraws，金币本 FreeEntryDraws=5）：
            // _freeDrawsUsed 跨局不清会串到下一局 → 每局进关统一清一次（续关不清，行为同从前）。
            SlotMachineSystem.ResetStageFreeDraws();
            // 【2026-10-19 主人拍板】本局抽中抽奖币的次数也每局清零（上限见 SlotMachineDefs.MAX_GOLD_PRIZE_PER_RUN）。
            SlotMachineSystem.ResetRunGoldPrizeCount();
            // 【2026-10-20 主人拍板】本局已抽中装备指纹清零（抽奖不再重复出同一把武器；续关不清）。
            DraftPool.ResetDrawnEquipTemplates();
            // 【2026-11-25 主人拍板】「上一次抽到的部位」每局清零（不跨局压制武器概率；续关不清）。
            RiftEquipGenerator.ResetLastSlotMemory();
            // 【2026-10-24 主人拍板】保底稀有计数每局清零（续关不清，同抽奖币计数口径）。
            SlotMachineSystem.ResetRunEquipWhiteStreak();
            // 【2026-11-25 主人报「一进战斗场景抽奖币不是 100」】开局发装的折币先入了池，
            // 发启动金前先清 0，保证进场余额 = 启动金（正式关 100 + 天赋）。
            // 【2026-11-25 主人拍板】只主线正式关 + 支线岛这样；引导局/裂隙/竞技场/各资源副本/
            //   羁绊本/终章追查关按各自设定，不清（各自模式判定出口见 BattleManager.State.cs）。
            var entryBm = BattleManager.Instance;
            if (entryBm != null && (entryBm.IsFormalMainRun || entryBm.IsSideIsland))
                entryBm.ClearPoolGoldBeforeStageStart();
            // ⛔【2026-12-16 主人拍板「局内取消抽奖、去掉抽奖币」】启动金下线（T6，下线≠删除）：
            // 局内不再有抽奖币这个单位，也不再发启动金；改回 SlotMachineDefs.RUN_DRAFT_ENABLED=true 时恢复。
            if (SlotMachineDefs.RUN_DRAFT_ENABLED)
                SlotMachineSystem.GrantRunStarterGold(tutorial);
        }

        // 【2026-10-25 主人拍板】局内等级复活：每次进战斗都从存档永久账本回填等级/经验
        // （新档 playerLevel=1、引导局自然 =1，均无操作）。
        RestoreHeroProgress();
        // 【2026-11-12 主人拍板「不要续局」】resumed 现在只剩一种来源：无限裂隙「每 10 层记录点」快照
        //（EndlessRiftCheckpoint.RestoreToPrefs 写盘 → ResumeOrBegin 读回）。中断局弹窗已下线，
        // 不再有 ConfirmResumeInterruptedRun 接回金币池的路径；快照里 runGold 被强制归 0，
        // 启动金由 BattleManager 在 _endlessCheckpointRestored 分支单独补发（防杀进程刷启动金）。
        if (resumed) RestoreRunGoldPool();

        // 【2026-12-13 主人拍板】「角色页上阵最多两个技能，同步到所有战斗」：
        // 新局开打前把上阵技能灌进本局构筑（局内抽卡再补剩余槽位）；续局已有技能，不动。
        // 引导局也带（内存模式），否则新手第一场没有技能可手动释放。
        if (!resumed) CarriedSkills.SeedIntoRun();

        RebuildPlayerSkills();
        // 【2026-12-16 主人拍板「技能是一开始就带的 不是掉落出来的」】自带技能刚灌进本局构筑，立刻刷一次底部技槽：
        // 开局（含引导局）就在槽里显示，不能等掉落 / 下一次刷新才出现。
        BattleUI.Instance?.UpdateRunSkillSlots();
        if (!resumed && !tutorial && !arenaMemory) SeedDefaultRunMercs();
        // 【2026-12-02 · 新版战斗 B2】进本喊一次当前小队羁绊（只打日志，不做 UI；被动在伤害结算里生效）
        SquadBondRuntime.Announce();
        SquadBondActive.ResetForNewRun();
        RestoreRunMercs();
        EnsureBondMercInLoadout();   // 【2026-10-27 主人拍板】羁绊副本：该佣兵强制进玩家队伍
        RunLoadout.Save();

        RunSkillBarUI.Ensure();
        RunSkillBarUI.Refresh();

        if (tutorial) return;

        // 【2026-11-12 主人拍板「不要续局这个功能，中途退出一律按失败」】中断标记照打，但用途已变：
        // 它只是「这局没打完」的兼容旁证，下次启动由 BattleStateSaver.SettleInterruptedRun 静默按撤离
        // 失败结算并清档，**不再有「继续上一局 / 重新开始」弹窗，也不会接回关号与金币池**。
        // （BattleStateSaver 的中断快照走自己的心跳写盘，全程不读 RunLoadout.midBattle。）
        // 【2026-10-30 收口】只有主线 Normal 局才打标记：竞技场/金币本等独立进本是单场局，
        // 打了标记会在杀进程后被接回主线章（快照 chapter/stage 接回 = 构筑串局）。
        var markBm = BattleManager.Instance;
        if (markBm == null || markBm.Mode == null || markBm.Mode.Id == BattleModeId.Normal)
            RunLoadout.MarkBattleBegun();

        // ⛔【2026-11-12 下线】原「继续上一局 · 第X章」toast 整块已删除：续局弹窗与中断恢复都没了，
        // 非裂隙 resumed 恒 false；裂隙记录点本来就被排除（章号对裂隙无意义）。现已无任何触发路径。
        // 新局：不再弹「本局构筑已生成：XX · 技能N」（同上，主人拍板去掉）。
        // 开场氛围交给进战斗那张章节卡（ChapterSplashOverlay：章节标题 + 开场正文 + 引言），
        // 已经有开场白了，别在这里再抄一份数据。
    }

    /// <summary>
    /// 进战斗回填局内等级（2026-10-25 主人拍板「升级提示 + 每职业倾向加成」复活局内等级；
    /// 2026-10-25 矫正：真源 = 存档永久账本 SaveData.playerLevel/playerExp，跨关/跨章累计）：
    /// Hero.InitNewRun 会把 level 归 1，这里从 LevelSystem（存档真源）回填 level/exp，
    /// 并把「倾向属性 × (level-1)」重放到 attr（InitNewRun 已 ResetToBase，不重放会丢成长）。
    /// 引导局新档自然 =1 → no-op。
    /// </summary>
    void RestoreHeroProgress()
    {
        var hero = Hero.Instance;
        if (hero == null) return;
        hero.pendingLevelUps = 0;
        if (!RunLoadout.IsActive || RunLoadout.Data == null) return;
        if (BattleLootMode.Active) return;
        LevelSystem.RestoreHeroLevel(hero);
    }

    /// <summary>
    /// 【2026-10-24 建立，2026-11-12 收窄】还原局内金币池：现在**只**服务无限裂隙记录点续局。
    /// 【2026-11-12 主人拍板「不要续局」】中断局弹窗路径已下线，不再有
    /// ConfirmResumeInterruptedRun 从中断快照接回 runGold 的调用；记录点快照的 runGold 在
    /// EndlessRiftCheckpoint.RestoreToPrefs 里被强制归 0（局内金币不跨局，防刷钱），
    /// 所以这里实际是归零复位，启动金由 BattleManager 的 _endlessCheckpointRestored 分支补发。
    /// </summary>
    void RestoreRunGoldPool()
    {
        if (RunLoadout.Data == null) return;
        BattleManager.Instance?.RestoreRunGoldPool(RunLoadout.Data.runGold);
    }

    /// <summary>每帧检查升级队列（由 BattleManager.Update 调用）。</summary>
    public void Tick()
    {
        if (LevelUpDraftUI.IsShowing) return;

        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle) return;
        if (bm.IsTutorialRun)
        {
            // 引导关的三选一由 TutorialDirector 脚本化触发（打完精英后那一次），
            // 这里不再自然插卡；升级队列要清掉，否则引导一结束会连弹好几次。
            ClearTutorialLevelUpQueue();
            return;
        }
        if (!bm.UnitsCanAct) return;
        if (BattleLootMode.Active) return;
        // 传送门已开（等玩家走进去）时不再插卡，避免打断撤离节奏
        if (bm.PortalWalkMode) return;

        var hero = Hero.Instance;
        if (hero == null || hero.isDead) return;

        // 等级系统已停用：不再有升级抽卡，队列直接清零（属性成长只走城镇天赋 + 存档等级回填）
        if (hero.pendingLevelUps > 0) hero.pendingLevelUps = 0;
        return;
    }

    /// <summary>
    /// 引导局：清掉自然升级队列。这里丢的只是"要不要弹抽卡"的计数，不会让玩家少拿属性。
    /// </summary>
    static void ClearTutorialLevelUpQueue()
    {
        var hero = Hero.Instance;
        if (hero == null || hero.pendingLevelUps <= 0) return;
        hero.pendingLevelUps = 0;
    }

    // ============================================================
    // 通关：只记录进度（不再自动升级佣兵、不再额外出三选一）
    // ============================================================

    /// <summary>阶段推进时的落档：章节/关卡进度写进本局构筑，供「继续上一局」。</summary>
    public void NoteStageProgress()
    {
        if (!RunLoadout.IsActive || RunLoadout.Data == null) return;

        var ch = ChapterManager.Instance;
        if (ch != null) RunLoadout.Data.chapter = Mathf.Max(1, ch.currentChapter);

        var bm = BattleManager.Instance;
        if (bm != null && bm.currentStage != null)
            RunLoadout.Data.stageIndex = bm.currentStage.stageIndex;

        RunLoadout.Save();
        RestoreRunMercs();
        // 【2026-11-26】原「SyncRunMercLevels」已删：等级只能在局内抽到同一个佣兵时 +1，
        // 那一刻就由 MercLevelUp 分支即时刷新，不存在「练了要等下一关才生效」的延迟。
        RefreshSkillPower();
    }

    // ============================================================
    // 选卡结算
    // ============================================================

    /// <summary>
    /// 一张卡落地的<b>统一出口</b>：生效 + 存档 + 刷 HUD + toast。
    /// 【2026-11-24】由 private 改 public —— 供外部选卡链复用同一套「选完卡之后刷什么」。
    /// 2026-12-13 波间三选一已删，当前无调用方；保留为统一出口备用。
    /// </summary>
    public void OnCardPicked(DraftCard card)
    {
        string msg = ApplyCard(card);
        RunLoadout.Save();
        RunSkillBarUI.Refresh();
        // 2026-10-10 主人反馈：抽中佣兵的 toast 弹出时，底部头像槽 / 佣兵技能槽还是空的。
        // 根因是「先弹 toast、后刷 UI」—— 这里改成先刷底部 HUD，再弹 toast，玩家一眼能同时看到两处。
        if (BattleUI.Instance != null)
        {
            BattleUI.Instance.UpdateCharacterSlots();
            BattleUI.Instance.UpdateMercSkillSlots();
            BattleUI.Instance.UpdateSkillAvatars();
        }
        if (!string.IsNullOrEmpty(msg))
            GlobalToastUI.Show(msg, true);   // 2026-10-06 主人拍板：物品/技能/佣兵获得，force 弹出
    }

    /// <summary>
    /// 按技能 id 造一张「获得新技能」卡（教程固定卡组用，不随机）。
    /// id 无效时返回 IsValid=false 的卡，调用方自己过滤。
    /// </summary>
    public static DraftCard BuildSkillCardById(string id)
    {
        var def = PlayerSkillDefs.GetById(id);
        if (def == null || string.IsNullOrEmpty(def.id)) return default;

        var rar = SkillDraftMeta.Rarity(id);
        var tag = SkillDraftMeta.Tag(id);
        string tagName = SynergyTagUtil.DisplayName(tag);
        string prefix = string.IsNullOrEmpty(tagName) ? "" : "[" + tagName + "] ";
        string body = string.IsNullOrEmpty(def.numbers) ? def.desc : def.numbers;

        return new DraftCard
        {
            Kind = DraftCardKind.SkillNew,
            Id = id,
            Title = def.displayName,
            Desc = prefix + body,
            Rarity = rar,
            Tag = tag,
            Star = 1,
            IsAffinity = SkillDraftMeta.IsAffinity(id, PlayerJobDefs.GetSelected()),
            PowerDelta = PowerCalc.SkillPowerDelta(rar, 1)
        };
    }

    /// <summary>把一张卡的效果真正落进本局构筑（教程三选一也走这里，确保和正式局同一条链路）。</summary>
    public string ApplyCard(DraftCard card)
    {
        TryApplyCard(card, out string msg);
        return msg;
    }

    /// <summary>
    /// 同 <see cref="ApplyCard"/>，但<b>明确告诉调用方「到底生效了没有」</b>。
    ///
    /// <para>2026-10-05 补：抽奖是<b>先扣钱、后发奖</b>的，原来只有一句文案，
    /// 调用方分不清「技能槽已满 / 背包已满 / 佣兵位已满」是失败还是成功 ——
    /// 于是出现「钱扣了、东西没拿到」的漏洞。现在判据只有这一个出口，
    /// 抽奖侧拿到 false 就<b>不扣钱、不推进保底定序</b>。</para>
    ///
    /// <para><paramref name="msg"/>：成功 = 获得文案，失败 = 失败原因（可直接弹给玩家）。</para>
    /// </summary>
    public bool TryApplyCard(DraftCard card, out string msg)
    {
        msg = null;
        switch (card.Kind)
        {
            case DraftCardKind.SkillNew:
                if (!RunLoadout.TryAddSkill(card.Id)) { msg = "技能槽已满"; return false; }
                RebuildPlayerSkills();
                // 【2026-10-06 主人拍板】新获得的技能打「新」标记，点「继续」才消失。
                NewLootMarks.Mark(NewLootMarks.KindSkill, card.Id);
                msg = $"获得技能：{card.Title}";
                return true;

            case DraftCardKind.SkillUp:
                if (!RunLoadout.TryUpgradeSkill(card.Id)) { msg = $"{card.Title} 已满星"; return false; }
                RebuildPlayerSkills();
                msg = $"{card.Title} 升至 ★{card.Star}";
                return true;

            case DraftCardKind.MercRecruit:
                return RecruitMerc(card, out msg);

            case DraftCardKind.MercLevelUp:
            {
                // 【2026-11-28 主人拍板】抽到同一个佣兵 = 给一份经验（当前级所需的一半），
                // 不再是抽一次直接 +1 级；经验满才升级。真源唯一 = MercLevelSystem（存档）。
                if (RunLoadout.FindMerc(card.Id) == null) { msg = "佣兵已离队"; return false; }
                if (MercLevelSystem.IsMaxLevel(card.Id))
                {
                    msg = $"{card.Title} 已满级 Lv{MercLevelSystem.MaxLevel}";
                    return false;
                }
                string expKey = !string.IsNullOrEmpty(card.HireId) ? card.HireId : card.Id;
                int need = MercLevelSystem.ExpForLevel(MercLevelSystem.LevelOf(expKey));
                int gain = Mathf.Max(1, need / 2);
                int lv = MercLevelSystem.AddExp(expKey, gain, out int levelsGained);
                SaveSystem.Instance?.Save();   // 战斗内等级/经验：抽到即落盘
                RefreshMercUnit(card.Id);   // 内部已强制 BattleUI.UpdateCharacterSlots() 刷 LV 数字
                // 【2026-11-26 主人追加】抽到队内重复佣兵 = 升级，但入场仪式照旧：
                // 先播「佣兵上阵」横幅，再在对应头像叠升级特效。参数与 RecruitMerc 同一套真源，
                // 不另写稀有度映射；card.HireId 为空时退 card.Id（CollectMercLevelCards 已按 hireId 优先取 key）。
                string levelBannerHireId = !string.IsNullOrEmpty(card.HireId) ? card.HireId : card.Id;
                bool hasLevelBannerRoster = MercRosterDefs.TryGetByHireId(levelBannerHireId, out var levelBannerRd);
                MercJoinBannerUI.Show(levelBannerHireId,
                    !string.IsNullOrEmpty(card.Title) ? card.Title : levelBannerHireId,
                    hasLevelBannerRoster ? levelBannerRd.Rarity : MercRosterDefs.MercRarity.Common);
                // 【2026-11-26 主人拍板】升级不再弹详情窗，改为在对应头像上把美术摆的 effect 播一次。
                // 【2026-11-28】只有真升级才播特效；没攒满经验时只给经验提示。
                // 放在 RefreshMercUnit 之后：等级数字先落定，特效再盖上去。
                if (levelsGained > 0) BattleUI.Instance?.PlayMercLevelUpEffect(card.Id);
                msg = levelsGained > 0 ? $"{card.Title} 升至 Lv{lv}" : $"{card.Title} 获得 {gain} 经验";
                return true;
            }

            // 【2026-10-20 主人拍板】战斗佣兵升星暂时注释：不会抽取一样的佣兵，升星卡已不进池（DraftPool.BuildWeightedPool），
            // 此分支自然不可达。恢复时连同 DraftPool 两处注释放开即可。
            //case DraftCardKind.MercStarUp:
            //    if (!RunLoadout.TryUpgradeMercStar(card.Id)) { msg = $"{card.Title} 已满星"; return false; }
            //    RefreshMercUnit(card.Id);
            //    msg = $"{card.Title} 升至 ★{card.Star}（Lv 同时 +1）";
            //    return true;

            case DraftCardKind.Equip:
                // 2026-10-05 主人拍板：装备替换必须弹窗问玩家，不能直接塞进去。
                // 弹窗是异步的，所以装备一律走 CoApplyEquipCard（协程）；
                // 这里 fail closed —— 谁在协程外偷偷调用都会立刻暴露，绝不会静默走无确认的旧路径。
                msg = "装备奖励必须走替换确认流程（CoApplyEquipCard）";
                return false;

            case DraftCardKind.Gold:
            {
                // 主人拍板「抽中的金币是当局抽奖用的」→ 进局内金币钱包（本局能继续抽），带不出裂隙。
                // 【2026-10-10 主人拍板】抽奖与启动金统一成局内金币，不再有第二套抽奖币。
                // 【2026-10-19 主人拍板】生效才计数（本局抽中次数上限的唯一记账点，
                // 见 SlotMachineDefs.MAX_GOLD_PRIZE_PER_RUN / SlotMachineSystem.GoldAllowed）。
                if (card.Amount <= 0) { msg = "抽奖币奖励数值异常"; return false; }
                var bm = BattleManager.Instance;
                if (bm == null) { msg = "抽奖币奖励发放失败：不在战斗中"; return false; }
                bm.AddRunGold(card.Amount, false);
                SlotMachineSystem.NoteGoldPrize();
                msg = $"获得抽奖币 ×{card.Amount}";
                return true;
            }

            // ⚠【2026-10-05 已删除】case DraftCardKind.Material —— 主人拍板「强化石不能抽奖得到」，
            // 强化石只剩铁匠铺 / 分解两条路。走到 default 会 LogError 报错，不会静默当成功。

            case DraftCardKind.PowerUp:
            {
                // 强化卡要写 BattleManager.tempBuffs，不在战斗中就什么都没加上 —— 算失败，别当成功吞掉
                string m = ApplyPowerUp(card.Id, card.Title);
                if (string.IsNullOrEmpty(m)) { msg = "强化未能生效（不在战斗中）"; return false; }
                msg = m;
                return true;
            }

            default:
                msg = "无法识别的奖励";
                return false;
        }
    }

    /// <summary>
    /// 装备卡的生效流程 —— **异步**，因为要先问玩家换不换。
    ///
    /// <para>2026-10-05 主人拍板：「只会抽中高级的直接替换低级的，然后低级的变成材料，
    /// 不过需要弹出个弹窗告诉玩家是否替换」。</para>
    ///
    /// 两条路都算「生效了」（玩家拿到了东西，就该扣钱）：
    /// <list type="bullet">
    /// <item>换上新的 → 新件入包，旧件由 <see cref="BattleBagSystem.TryEquipFromReward"/> 折成强化石；</item>
    /// <item>留着旧的 → 新件同样折成强化石（不占背包，也不白抽）。</item>
    /// </list>
    /// 【2026-10-14 主人拍板】同部位没有旧件时**也弹窗**（右侧栏显示「无」），不再直接入包。
    /// 🔴【2026-10-29 主人拍板·实时抽改版，覆盖 10-14 口径】同部位**没有旧件 → 不再弹窗**，
    /// 自动穿上 + Toast（Toast 由 CoInstantPick 统一弹，文案见下方 done 调用处）；
    /// 有旧件 → 照旧弹替换确认。实时抽不冻结战斗，空槽再弹「无→换上」两步确认纯属打断。
    /// </summary>
    /// <param name="done">(是否生效, 给玩家看的文案)。</param>
    public IEnumerator CoApplyEquipCard(DraftCard card, System.Action<bool, string> done)
    {
        var eq = card.Equip;
        if (eq == null)
        {
            done?.Invoke(false, "装备数据缺失");
            yield break;
        }

        // 【2026-10-20 主人拍板】抽奖给出的装备记一笔：本局后续抽奖避开同模板，
        // 不再出现「两次抽出同一个武器、数值还一模一样」（见 DraftPool.NoteDrawnEquip）。
        DraftPool.NoteDrawnEquip(eq);

        var bag = BattleBagSystem.Instance;
        if (bag == null)
        {
            done?.Invoke(false, "背包系统未就绪");
            yield break;
        }

        // 谁会被顶掉 —— 判据只有 BattleBagSystem.FindSameSlotEquip 一处
        var old = bag.FindSameSlotEquip(eq);
        // 【2026-11-08 主人拍板】无限裂隙抽中同部位装备：不折抽奖币、不弹折币提示，
        // 只弹「替换成功」，战斗内装备增减照常（裂隙每层免费抽、币无消费出口）。
        // 空槽（old == null）不受影响 —— 那是「自动穿上」，本来就没有折币这一步。
        var bm = BattleManager.Instance;
        bool riftSameSlotReplace = old != null && bm != null && bm.IsEndlessRift;
        bool replace = true;
        // 【2026-10-29 主人拍板·实时抽改版】空槽（old == null）→ 跳过弹窗直接穿（replace 保持 true）；
        // 有旧件才弹确认（old != eq 防同实例重入的语义保留）。
        if (old != null && old != eq)
        {
            // 【2026-11-23 主人报「点下一关的时候能带到下一关替换上装备」】三态收场：
            // Discarded = 局已收尾（换关/回城/死亡/撤离），本次抽奖整笔作废 ——
            // 不落装备、不折币、不回调 done（调用方已按 _runClosed 静默退场）。
            var outcome = EquipReplaceConfirmUI.Outcome.KeepOld;
            yield return EquipReplaceConfirmUI.CoShow(eq, old, r => outcome = r);
            if (outcome == EquipReplaceConfirmUI.Outcome.Discarded) yield break;
            replace = outcome == EquipReplaceConfirmUI.Outcome.Replace;
        }

        if (replace)
        {
            // 【2026-10-06 主人报「抽到的钉锤没换到装备栏、也没换到玩家形象上」——根因修复】
            //
            // 旧写法 <c>TryEquipFromReward</c> → <c>TryAddUniqueBySlot</c> → <c>TryAcquireLoadoutItem</c>，
            // 那条链的注释白纸黑字写着「**只入包不穿槽**」：武器只落进背包格子，
            // 不写 <c>_equippedBySlot</c>（=装备栏），<c>NotifyCostumeChanged</c> 这条刷新 SPUM 的
            // 链路自然也就读不到它 —— 装备栏与玩家形象两处都纹丝不动，符合主人看到的现象。
            //
            // 真正「穿上」的出口是 <c>TryEquipDirect</c>：走 <c>EquipItem</c> → 写穿戴槽 +
            // <c>NotifyCostumeChanged()</c>（内含 <c>HeroCostumeManager.RefreshCostume</c> 刷 SPUM 时装），
            // 顺带把顶下来的旧件 <c>ScrapEquip</c> 折成抽奖币（2026-10-18 拆分改币，不再发材料）——
            // 正好就是主人定的「低级的变成钱」。裂隙里 GrantScrapGold 返回 0，只移除旧件不发币。
            if (!bag.TryEquipDirect(eq))
            {
                done?.Invoke(false, $"{NameOf(card, eq)} 穿戴失败");
                yield break;
            }
            var hero = Hero.Instance;
            if (hero != null) hero.RecalcAttr();
            // 【2026-10-06 主人拍板】换上的新装备打「新」标记，点「继续」才消失。
            NewLootMarks.Mark(NewLootMarks.KindEquip, eq.templateId);
            // 2026-10-10 主人拍板：装备到账文案统一「恭喜获得 XXX」（原「获得装备：XXX」）
            // 2026-10-12 主人拍板：装备名按稀有度上色（色值统一走 RarityPalette，别再抄）。
            // 这条 msg 同时喂三处出口：战斗内抽奖 Toast + 「等玩家点继续」硬引导文案 + 通关结算 Toast。
            // 【2026-10-29 主人拍板·实时抽改版】空槽自动穿上时文案明说「已自动穿上」，
            // 让玩家知道这件为什么没弹窗就直接装身了（有旧件走弹窗，文案不带这句）。
            // 【2026-11-08】裂隙同部位替换统一文案「替换成功」，不再提折币（根本没折）。
            done?.Invoke(true, riftSameSlotReplace
                ? "替换成功"
                : old == null
                    // 【2026-11-30 主人「抽中的装备要一行写装备名，第二行写已自动装备」】改成两行，
                    // 名字单独一行（稀有度色照旧），第二行说明为什么没弹窗就直接穿上了。
                    ? $"{ColoredName(card, eq)}\n已自动装备"
                    : $"恭喜获得 {ColoredName(card, eq)}");
            yield break;
        }

        // 玩家选择留着旧的：新件折成抽奖币（【2026-10-18 主人拍板】拆分改币，ScrapEquip → GrantScrapGold
        // 自带发币与提示；不再发 DecomposeMat）。
        // 【2026-11-08 主人拍板】裂隙里 GrantScrapGold 返回 0 → 不发币、不弹折币提示，
        // 装备照常丢弃，统一只弹「替换成功」。
        bag.ScrapEquip(eq);
        // 【2026-12-16】抽奖币下线：折币提示改口径为折强化石（与 WeaponLoadoutRules.GrantScrapGold 同步）
        string scrapLabel = SlotMachineDefs.RUN_DRAFT_ENABLED ? "抽奖币" : "强化石";
        done?.Invoke(true, riftSameSlotReplace
            ? "替换成功"
            : $"{NameOf(card, eq)} 已折成{scrapLabel}");
    }

    static string NameOf(DraftCard card, EquipInstance eq)
    {
        if (!string.IsNullOrEmpty(card.Title)) return card.Title;
        if (eq != null && !string.IsNullOrEmpty(eq.equipName)) return eq.equipName;
        return "装备";
    }

    /// <summary>
    /// 装备名按稀有度包富文本颜色（2026-10-12 主人：获得装备时名字颜色按稀有度来）。
    /// 色值唯一来源 = <see cref="RarityPalette.Get(Rarity)"/>；eq 缺失时退回纯名字（不猜颜色）。
    /// 出口（GlobalToastUI / TutorialHintUI）都是 UnityEngine.UI.Text，默认吃 <c>&lt;color&gt;</c> 富文本。
    /// </summary>
    static string ColoredName(DraftCard card, EquipInstance eq)
    {
        string name = NameOf(card, eq);
        if (eq == null) return name;
        Color c = RarityPalette.Get(eq.rarity);
        return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + name + "</color>";
    }

    string ApplyPowerUp(string id, string title)
    {
        var bm = BattleManager.Instance;
        if (bm == null) return null;

        switch (id)
        {
            case "pow_hp":
                bm.tempBuffs.Add(new AttrBonusData { attrType = AttrType.MaxHp, value = 0.12f, isPercent = true });
                break;
            case "pow_spd":
                bm.tempBuffs.Add(new AttrBonusData { attrType = AttrType.AttackSpeed, value = 0.10f, isPercent = true });
                break;
            default:
                // 2026-09-29：攻击% 按职业分流（法师/牧师 → MagicAttack）
                bm.tempBuffs.Add(new AttrBonusData { attrType = PlayerJobBaseStats.CurrentAttackAttr(), value = 0.14f, isPercent = true });
                break;
        }

        var hero = Hero.Instance;
        if (hero != null) hero.RecalcAttr();
        return $"{title} 已生效";
    }

    bool RecruitMerc(DraftCard card, out string msg)
    {
        msg = null;
        // 【2026-11-26 主人拍板】等级真源 = 存档永久等级（局内升级卡已下线）：入队直接取存档数，
        // 不再用 card.MercLevel（卡面值，恒 1 的那套随升级卡一起作废）。
        int savedLevel = Mathf.Max(1, MercLevelSystem.LevelOf(
            !string.IsNullOrEmpty(card.HireId) ? card.HireId : card.Id));
        var data = BuildMercData(card.Id, card.HireId, savedLevel, card.Star);
        if (data == null) { msg = "佣兵数据缺失"; return false; }

        var entry = new RunMercEntry
        {
            hireId = data.hireId,
            mercId = data.mercId,
            displayName = data.displayName,
            nickname = data.nickname,
            level = data.level,
            star = data.star,
            skillId = data.skillId,
            passiveSkillId = data.passiveSkillId
        };
        // 【2026-11-26 主人拍板】「本局级数记忆」整段下线：等级真源唯一 = 存档 MercLevelSystem
        //（抽到同一个佣兵才 +1），不存在「本局练到几级」这回事。11-25 的继承代码已删，别再恢复。
        //
        // 【2026-11-24 主人拍板】满员抽到**不同**佣兵：不直接拒绝，弹「换下谁」（新佣兵 + 现有几位）。
        // 满员时两类卡分工（2026-11-26 定稿，主人原话「抽奖池还是战斗队列中任意的佣兵」）：
        //   · 换人卡 = 队列里还没入队的人 → 抽到就弹「换下谁」；
        //   · 升级卡 = 队里那几位 → 抽到就加一份经验。
        // 两类同池，权重 3:2（队内略高），老虎机付费抽 / 波间三选一 / 免费三选一 / 通关奖励全部一致，
        // 不再有「满员只能抽到相同卡」这回事。
        // ⚠ 2026-11-30：队上限 2 → 3（RunLoadout.MaxRunMercs），换人窗也随队伍人数长到「新 + 3」四栏。
        if (RunLoadout.IsMercFull)
        {
            MercReplaceConfirmUI.Show(entry, idx =>
            {
                if (idx < 0)
                {
                    Debug.Log("[RunDraft] 满员替换：玩家选择「不要了」，本次佣兵作废");
                    return;
                }
                ReplaceRunMercAt(idx, entry);
            });
            return true;
        }
        if (!RunLoadout.TryAddMerc(entry)) { msg = "佣兵位已满"; return false; }
        // 【2026-10-29 主人需求】战斗抽到佣兵：从左边屏外走到玩家身后的编队位，不再原地闪现。
        SpawnRunMerc(entry, walkInFromLeft: true);
        // 【2026-10-24 主人拍板「钩子肯定需要」】N-1 佣兵参战计数：常规肉鸽局的佣兵都从这里入队，
        // 每次入队算一次参战（S006/S007/S008「参战 10 次」喂食口）。唯一出口见 OnMercBattled。
        AdventureLogAchievements.OnMercBattled(entry.hireId);
        // 【2026-10-07 主人拍板】抽中佣兵要**报喜**，不要干巴巴一句「佣兵加入：XXX」。
        // 主人原话：「显示恭喜抽中史诗佣兵 实力大增什么的」—— 引导第 2 抽开出来的就是这位。
        // 稀有度名字只有 SkillRarityUtil 一个真源（与 SlotMachineSystem.BuildGuaranteedMercCard 同款写法），
        // 不许在这里另写一套「Rare→稀有」的枚举映射。
        // 花名册查一次，喜报名与横幅稀有度共用同一结果（不多入口）
        bool hasRoster = MercRosterDefs.TryGetByHireId(entry.hireId, out var rd);
        string rarityName = hasRoster
            ? SkillRarityUtil.DisplayName(SkillRarityUtil.FromMerc(rd.Rarity))
            : "";
        // 【2026-10-10 主人拍板】喜报只写真名（塔克），不带花名（重盾）。
        string fullName = !string.IsNullOrEmpty(entry.displayName)
            ? entry.displayName : entry.nickname;
        // 【2026-10-12 主人拍板】入队横幅：抽中瞬间从左侧划入 → 慢滑 → 快速右消失（同「再来一次」横幅）。
        // 节点是主人在 BattleUI 预制体摆的「佣兵入队」（立绘 + 名字 + 「— 加入小队 —」），代码只驱动。
        // 名字颜色按稀有度走 RarityPalette（主人：名字要和稀有度对齐）；不在战斗中时控制器自行 LogError。
        // 【2026-10-20 主人拍板】拥有状态口径（主人明确别搞错）：
        // ① 引导战斗**临时入队 ≠ 已拥有**——只进本局队伍，不写永久解锁；回城后每日登录 D1 点领取才是真正拥有；
        // ② 普通三选一**购买完成 = 已拥有**——首次抽到该佣兵：写永久解锁 + 自动补池 + 弹「获得佣兵」演出（取代横幅）；
        //    已拥有的佣兵再抽到只算本局入队，照旧横幅，不弹"第二次获得"。
        bool inTutorial = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun;
        bool newlyOwned = false;
        if (!inTutorial)
        {
            var d = SaveSystem.Instance?.Data;
            if (d != null && d.UnlockMerc(entry.hireId))
            {
                d.EnsurePoolFilled();        // 照 MailSystem 先例：解锁后自动补全抽奖池
                SaveSystem.Instance.Save();
                newlyOwned = true;
            }
        }
        if (newlyOwned)
            MercGainCinematicUI.Show(entry.hireId, null);
        else
            MercJoinBannerUI.Show(entry.hireId, fullName,
                hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common);
        // 【2026-06 主人拍板】佣兵技能一样要标「新」（主人点名：不管是佣兵技能还是装备）。
        NewLootMarks.Mark(NewLootMarks.KindSkill, entry.skillId);
        // 【2026-10-14 主人拍板】喜报里佣兵名字按稀有度上色（富文本包住名字，其它字不变色）。
        // 颜色走 RarityPalette 真源，与横幅名字、入队弹窗名字同一张色表，不另写一套映射。
        string coloredName = "<color=#" + ColorUtility.ToHtmlStringRGB(
            RarityPalette.Get(hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common))
            + ">" + fullName + "</color>";
        msg = string.IsNullOrEmpty(rarityName)
            ? $"恭喜抽中佣兵·{coloredName}，实力大增！"
            : $"恭喜抽中{rarityName}佣兵·{coloredName}，实力大增！";
        return true;
    }

    static MercenaryData BuildMercData(string assetId, string hireId, int level, int star)
    {
        if (string.IsNullOrEmpty(assetId)) return null;
        if (!MercRosterDefs.TryGetByAssetId(assetId, out var def))
            return null;

        var data = new MercenaryData
        {
            mercId = string.IsNullOrEmpty(def.AssetId) ? assetId : def.AssetId,
            hireId = string.IsNullOrEmpty(hireId) ? def.HireId : hireId,
            displayName = def.Name,
            nickname = def.Nickname,
            level = Mathf.Max(1, level),
            star = Mathf.Clamp(star < 1 ? 1 : star, 1, 5),
            favorLevel = 1,
            skillId = def.ActiveSkillId,
            passiveSkillId = def.PassiveSkillId
        };
        if (!string.IsNullOrEmpty(data.hireId) && string.IsNullOrEmpty(data.displayName))
            data.displayName = data.hireId;
        MercSkillMigrate.AlignMercenary(data);
        return data;
    }

    // ============================================================
    // 技能装配
    // ============================================================

    /// <summary>
    /// 按「底部 4 槽」重建 SkillSystem：槽 0 = 职业技能（<see cref="RunLoadout.SkillBarIds"/> 槽 0），
    /// 槽 1~3 = 玩家局外手动选择上阵的 3 个技能（<see cref="CarriedSkills.Ids"/> 顺序，由 SkillBarIds 统一出口）。
    /// 【2026-12-24 主人拍板「不要可调整顺序的设定了」】不再有拖拽调序/释放优先级；技能满足自身条件就释放。
    /// </summary>
    public void RebuildPlayerSkills()
    {
        var sys = SkillSystem.Instance;
        if (sys == null) return;

        var job = PlayerJobDefs.GetSelected();
        var ids = RunLoadout.SkillBarIds();
        var list = new List<SkillSystem.ActiveSkill>(ids.Count);
        for (int i = 0; i < ids.Count; i++)
        {
            var sk = BuildBarSkill(ids[i], job);
            if (sk != null) list.Add(sk);
        }
        sys.SetPlayerSkills(list);
    }

    /// <summary>
    /// 底部技能栏单个槽的运行时技能：职业技能直接取技能表原值（不吃星级/亲和/流派势能，
    /// 与旧 CareerSkillAccumulator 的 CD 口径一致，伤害与演出由 CareerSkillExecutor 自己读表）；
    /// 其余携带技能走 <see cref="BuildRunSkill"/>（星级 + 势能 + 亲和）。
    /// </summary>
    public static SkillSystem.ActiveSkill BuildBarSkill(string skillId, PlayerJobId job)
    {
        if (string.IsNullOrEmpty(skillId)) return null;
        if (RunLoadout.IsCareerSkillId(skillId))
            return SkillRegistry.Instance != null ? SkillRegistry.Instance.GetActiveSkill(skillId) : null;
        return BuildRunSkill(skillId, job);
    }

    /// <summary>星级 + 流派势能 + 职业亲和 → 本局实际技能数值。</summary>
    public static SkillSystem.ActiveSkill BuildRunSkill(string skillId, PlayerJobId job)
    {
        var active = SkillRegistry.Instance != null ? SkillRegistry.Instance.GetActiveSkill(skillId) : null;
        if (active == null) return null;

        int star = RunLoadout.StarOf(skillId);
        var tag = SkillDraftMeta.Tag(skillId);
        // 【2026-10-11 主人拍板】星级伤害步长可 per-skill 覆盖（表列 starDamageStep）：
        // 天雷裁决削弱后单独定成每星 +10%，其余技能不填 → 回退全局 +18%。
        float dmgMul = SkillDraftMeta.StarDamageMul(star, active.starDamageStep) * RunLoadout.ThemeDamageMul(tag);
        // 【2026-10-21 主人拍板】升星不再减 CD —— 星级只强在伤害/增益/持续，冷却恒为 1 星值；
        // 职业亲和 ×0.85 保留（亲和是职业匹配奖励，不是升星成长）。
        float cdMul = 1f;
        if (SkillDraftMeta.IsAffinity(skillId, job))
        {
            dmgMul *= SkillDraftMeta.AffinityDamageMul;
            cdMul *= SkillDraftMeta.AffinityCooldownMul;
        }

        active.damageMultiplier *= dmgMul;
        active.baseDamage *= dmgMul;
        active.cooldown = Mathf.Max(0.6f, active.cooldown * cdMul);

        // 【2026-10-11 主人拍板】AOE 命中数随星级涨：表里填的是 **1 星** 的值，每多 1 星 +1。
        // 半径不变（aoeRadius 不参与星级）→ 变强的是「砸中几个」，不是「砸多大一片」。
        // 0 = 不限的技能不受影响（继续保持半径内全体）。
        if (active.aoeMaxTargets > 0)
            active.aoeMaxTargets += Mathf.Max(0, star - 1);

        // 治疗 / 增益也吃星级：以前只涨冷却，治疗量与增益幅度永远停在 1 星数值。
        // 治疗 = 目标最大生命 × healPercentOfMax + 施法者攻击 × healAtkMul，两段一起涨。
        float buffMul = SkillDraftMeta.StarBuffMul(star) * RunLoadout.ThemeDamageMul(tag);
        if (SkillDraftMeta.IsAffinity(skillId, job))
            buffMul *= SkillDraftMeta.AffinityDamageMul;
        active.healBase *= buffMul;
        active.healPercentOfMax *= buffMul;
        active.healAtkMul *= buffMul;
        active.buffValue *= buffMul;
        if (active.duration > 0f)
            active.duration *= SkillDraftMeta.StarDurationMul(star);
        return active;
    }

    // ============================================================
    // 佣兵装配
    // ============================================================

    void RestoreRunMercs()
    {
        var bm = BattleManager.Instance;
        var mm = MercenaryManager.Instance;
        if (bm == null || mm == null) return;

        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null) continue;
            if (IsMercAlreadyOut(e)) continue;
            SpawnRunMerc(e);
        }
    }

    /// <summary>
    /// 按花名册 hireId 组一条局内佣兵账本项（等级/星级真源仍走存档）。
    /// 两个调用方：开局播种玩家配置好的战队、引导塔克剧情后直接上阵。
    /// </summary>
    static RunMercEntry BuildRunMercEntry(string hid)
    {
        if (string.IsNullOrEmpty(hid)) return null;
        if (!MercRosterDefs.TryGetByHireId(hid, out var def)) return null;
        int level = Mathf.Max(1, MercLevelSystem.LevelOf(hid));
        int star = MercStarSystem.InRunStarOf(hid);
        var md = BuildMercData(def.AssetId, hid, level, star);
        if (md == null) return null;
        return new RunMercEntry
        {
            hireId = md.hireId,
            mercId = md.mercId,
            displayName = md.displayName,
            nickname = md.nickname,
            level = md.level,
            star = md.star,
            skillId = md.skillId,
            passiveSkillId = md.passiveSkillId
        };
    }

    /// <summary>
    /// 【2026-12-15 主人拍板「默认两白去掉」】开局只带玩家在酒馆已配置的战队（SaveData.mercDrawPool）。
    /// 🔴 不再有硬编码 fallback：新档空队列就是空队伍，第一位佣兵由第 5 关小白剧情给、
    /// 第二位由第 8 关酒馆三选一免费抽，塔克走第 4 关每日登录 D1（且要玩家手动上阵）。
    /// 老档已配好的队列照旧生效。
    /// </summary>
    void SeedDefaultRunMercs()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        // 【2026-12-27】名单唯一出口收敛到 MercHireSession.GetDeployedMercHireIds：
        // 与城镇战力 PowerCalc.TownTeamPower、冒险页队伍头像同源，避免进本瞬间战力佣兵段跳变。
        IList<string> candidates = MercHireSession.GetDeployedMercHireIds(data);
        if (candidates == null || candidates.Count == 0) return;
        for (int i = 0; i < candidates.Count; i++)
        {
            string hid = candidates[i];
            if (RunLoadout.IsMercFull) break;
            if (RunLoadout.FindMerc(hid) != null) continue;
            var entry = BuildRunMercEntry(hid);
            if (entry == null) continue;
            RunLoadout.TryAddMerc(entry);
        }
    }

    /// <summary>
    /// 【2026-12-12 主人拍板】引导局塔克不再靠「第二抽保底」招募：
    /// 天降救场剧情结束后直接上阵。复用 SpawnRunMerc 里既有的「引导替身原地转正」出口，
    /// 场上那位塔克不会消失、也不会出现两个。只动局内账本，不写永久解锁（沿用引导期佣兵口径）。
    /// </summary>
    public bool EnlistTutorialMerc()
    {
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsTutorialRun) return false;
        string hid = StoryProgress.TutorialMercHireId;
        if (string.IsNullOrEmpty(hid)) return false;
        if (RunLoadout.FindMerc(hid) != null) return true;   // 幂等：重进剧情不重复入队

        var entry = BuildRunMercEntry(hid);
        if (entry == null)
        {
            Debug.LogError("[RunDraft] 引导塔克直接上阵失败：花名册取不到 " + hid);
            return false;
        }
        if (!RunLoadout.TryAddMerc(entry))
        {
            Debug.LogError("[RunDraft] 引导塔克直接上阵失败：局内队伍已满或账本异常 " + hid);
            return false;
        }
        SpawnRunMerc(entry);   // 替身原地转正（非重新生成）
        RunLoadout.Save();
        if (MercRosterDefs.TryGetByHireId(hid, out var rd))
        {
            string fullName = !string.IsNullOrEmpty(entry.displayName)
                ? entry.displayName : entry.nickname;
            MercJoinBannerUI.Show(hid, fullName, rd.Rarity);
        }
        AdventureLogAchievements.OnMercBattled(hid);
        Debug.Log("[RunDraft] 引导塔克剧情后直接上阵：" + hid);
        return true;
    }

    /// <summary>
    /// 【2026-12-15 小白剧情】剧情发放佣兵后当场进本局队伍（永久解锁由调用方先写存档）。
    /// 与 EnlistTutorialMerc 同构，但不局限引导局：正式主线第 5 关战前剧情结束即上阵，
    /// 不从左侧重新入场（此时首波未刷，按编队位直接生成）。
    /// </summary>
    public bool EnlistStoryMerc(string hireId, bool showJoinBanner = true)
    {
        var bm = BattleManager.Instance;
        if (bm == null || string.IsNullOrEmpty(hireId)) return false;
        if (RunLoadout.FindMerc(hireId) != null) return true;   // 幂等
        var entry = BuildRunMercEntry(hireId);
        if (entry == null)
        {
            Debug.LogError("[RunDraft] 剧情佣兵上阵失败：花名册取不到 " + hireId);
            return false;
        }
        if (!RunLoadout.TryAddMerc(entry))
        {
            Debug.LogError("[RunDraft] 剧情佣兵上阵失败：本局队伍已满或账本异常 " + hireId);
            return false;
        }
        SpawnRunMerc(entry);
        RunLoadout.Save();
        if (showJoinBanner && MercRosterDefs.TryGetByHireId(hireId, out var rd))
        {
            string fullName = !string.IsNullOrEmpty(entry.displayName)
                ? entry.displayName : entry.nickname;
            MercJoinBannerUI.Show(hireId, fullName, rd.Rarity);
        }
        AdventureLogAchievements.OnMercBattled(hireId);
        Debug.Log("[RunDraft] 剧情佣兵入队：" + hireId);
        return true;
    }

    static bool IsMercAlreadyOut(RunMercEntry e)
    {
        var mm = MercenaryManager.Instance;
        if (mm == null || e == null) return false;
        var active = mm.GetActiveMercs();
        for (int i = 0; i < active.Count; i++)
        {
            var m = active[i];
            if (m == null) continue;
            if (!string.IsNullOrEmpty(e.hireId) && m.hireId == e.hireId) return true;
            if (m.mercId == e.mercId) return true;
        }
        return false;
    }

    /// <summary>
    /// 【2026-10-27 主人拍板】羁绊副本：把该佣兵强制塞进本局队伍（"该佣兵已经上阵了"）。
    /// 已在队 → 跳过；有空位 → 加入并上场；满员 → 顶掉最后一位，保证羁绊佣兵必在场上。
    /// hireId 取自 BattleManager.BondMercHireId（进本时由好感界面 PendingBondHireId 捕获）。
    /// </summary>
    void EnsureBondMercInLoadout()
    {
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsBondDungeon) return;
        string hid = bm.BondMercHireId;
        if (string.IsNullOrEmpty(hid) || !MercRosterDefs.TryGetByHireId(hid, out var def)) return;

        // 【T7 2026-11-09】队伍只有玩家 + 该佣兵：RestoreRunMercs 恢复出来的其它佣兵
        // 连账本带场上单位一起清掉（ClearAllMercs 只清佣兵，不碰玩家 Hero）。
        var existing = RunLoadout.Mercs();
        RunMercEntry bond = null;
        for (int i = 0; i < existing.Count; i++)
            if (existing[i] != null && existing[i].hireId == hid) { bond = existing[i]; break; }
        existing.Clear();
        MercenaryManager.Instance?.ClearAllMercs();

        RunMercEntry entry = bond;
        if (entry == null)
        {
            // 【2026-11-03 修正】养成等级不再塞进局内 level：局内基底恒 Lv1，养成等级只由 trainLevel 承载；
            // 养成收益唯一生效口 = Mercenary.ApplyGrowBonus（按 hireId 读存档累计资质），避免等级基底与资质乘区双吃。
            int trainLevel = Mathf.Max(1, MercGrowSystem.LevelOf(hid));
            // 星级与战斗抽卡同一出口（MercStarSystem.InRunStarOf）：未拥有按 ★1 档，已拥有按 1~4 星入场；
            // 局外星级带来的攻防加成另由 Mercenary.ApplyOutStarBonus 按存档 outStar 乘。
            int star = MercStarSystem.InRunStarOf(hid);
            var md = BuildMercData(def.AssetId, hid, 1, star);
            if (md == null) return;
            entry = new RunMercEntry
            {
                hireId = md.hireId, mercId = md.mercId, displayName = md.displayName,
                nickname = md.nickname, level = md.level, star = md.star, trainLevel = trainLevel,
                skillId = md.skillId, passiveSkillId = md.passiveSkillId
            };
        }

        if (!RunLoadout.TryAddMerc(entry))
        {
            Debug.LogError("[RunDraftDirector] 羁绊副本清空队伍后仍无法加入 " + hid + "（账本被改过？）");
            return;   // 缺真值 LogError，不兜底
        }
        SpawnRunMerc(entry);
    }

    static Mercenary FindOutMerc(string hireIdOrMercId)
    {
        var mm = MercenaryManager.Instance;
        if (mm == null || string.IsNullOrEmpty(hireIdOrMercId)) return null;
        var active = mm.GetActiveMercs();
        for (int i = 0; i < active.Count; i++)
        {
            var m = active[i];
            if (m == null) continue;
            if (m.hireId == hireIdOrMercId || m.mercId == hireIdOrMercId) return m;
        }
        return null;
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】佣兵离开本局：战斗头像详情弹窗的「离开」按钮走这条。
    /// <para>顺序钉死：先摘账本（头像栏下一帧就按新名单重排，不会留着已走的人）→
    /// 剩下的人重排编队位 → 场上单位往左走出后销毁。已阵亡的没有场上单位，就只掉账本 + 头像，不播动画。</para>
    /// <para>不碰存档已拥有状态：走掉的佣兵之后还能再被抽到。</para>
    /// </summary>
    public void LeaveMerc(int index)
    {
        var mercs = RunLoadout.Mercs();
        if (mercs == null || index < 0 || index >= mercs.Count) return;
        var e = mercs[index];
        if (e == null) return;

        string key = !string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId;
        Mercenary unit = FindOutMerc(key);          // 先找场上单位：账本摘掉后就查不到了

        var removed = RunLoadout.RemoveMercAt(index);
        if (removed == null) return;

        ReindexRunMercs();
        if (unit != null) StartCoroutine(CoWalkOutAndDespawn(unit));
        BattleUI.Instance?.UpdateCharacterSlots();
        Debug.Log($"[RunDraft] 佣兵离开：{removed.displayName}({key})，队伍剩 {RunLoadout.Mercs().Count}/{RunLoadout.MaxRunMercs}");
        // 少一个人 → 名额可能变（2 人 1 位 → 1 人 0 位），重算技位；走人的那个已不在名单，不会被接管。
        MercTeamSkillSlots.Apply();
    }

    /// <summary>离开/替换后按新名单重排编队位（阵型下标唯一真源 = RunLoadout 的下标）。</summary>
    void ReindexRunMercs()
    {
        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null) continue;
            var m = FindOutMerc(!string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId);
            if (m != null) m.SetPartyIndex(i);
        }
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】满员替换：把第 <paramref name="index"/> 位换成 <paramref name="entry"/>。
    /// 旧人往左走出 → 新人从屏外走入站到同一个坑 → 重排编队位 → 刷头像栏。
    /// 拥有状态与正常入队同口径（首获写永久解锁 + 补池），但不再弹全屏获得演出（避免连着两个大弹窗）。
    /// </summary>
    public void ReplaceRunMercAt(int index, RunMercEntry entry)
    {
        var mercs = RunLoadout.Mercs();
        if (mercs == null || entry == null || index < 0 || index >= mercs.Count) return;

        var old = mercs[index];
        string oldKey = old == null ? null : (!string.IsNullOrEmpty(old.hireId) ? old.hireId : old.mercId);
        Mercenary oldUnit = string.IsNullOrEmpty(oldKey) ? null : FindOutMerc(oldKey);

        RunLoadout.ReplaceMercAt(index, entry);
        RunLoadout.Save();

        if (oldUnit != null) StartCoroutine(CoWalkOutAndDespawn(oldUnit));
        SpawnRunMerc(entry, walkInFromLeft: true, slotOverride: index);
        ReindexRunMercs();
        BattleUI.Instance?.UpdateCharacterSlots();
        // 与正常入队同口径：替换上场也算一次「参战」（S006/S007/S008 喂食口）
        AdventureLogAchievements.OnMercBattled(entry.hireId);

        bool newlyOwned = false;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsTutorialRun)
        {
            var d = SaveSystem.Instance?.Data;
            if (d != null && d.UnlockMerc(entry.hireId))
            {
                d.EnsurePoolFilled();
                SaveSystem.Instance.Save();
                newlyOwned = true;
            }
        }

        bool hasRoster = MercRosterDefs.TryGetByHireId(entry.hireId, out var rd);
        string fullName = !string.IsNullOrEmpty(entry.displayName) ? entry.displayName : entry.nickname;
        MercJoinBannerUI.Show(entry.hireId, fullName,
            hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common);

        Debug.Log($"[RunDraft] 满员替换：{oldKey} → {entry.hireId}（第 {index + 1} 位）"
                  + (newlyOwned ? "，首次拥有" : ""));
    }

    /// <summary>
    /// 往左走出屏幕后销毁。停 AI 的方式 = 关掉单位组件（UnitBase.Update 不再改写速度/朝向），
    /// 位移仍交给刚体速度，观感与平时走路一致，不瞬移。
    /// </summary>
    IEnumerator CoWalkOutAndDespawn(Mercenary merc)
    {
        const float walkSpeed = 6.5f;
        const float walkSec = 0.85f;
        if (merc == null) yield break;
        merc.enabled = false;
        if (merc.rb != null) merc.rb.velocity = new Vector2(-walkSpeed, 0f);
        merc.PlayWalkOutLeft();

        float t = 0f;
        while (t < walkSec && merc != null)
        {
            t += Time.deltaTime;
            yield return null;
        }
        if (merc != null) MercenaryManager.Instance?.DespawnMercenary(merc);
    }

    /// <summary>
    /// 升级/升星后：把场上该佣兵按新等级重算（Init 会重置满血，视为顺带补血）。
    /// 【2026-11-28】打怪升级也要刷（BattleManager.GrantMercKillExp），故从 private 放开为 internal。
    /// </summary>
    internal void RefreshMercUnit(string hireIdOrMercId)
    {
        var merc = FindOutMerc(hireIdOrMercId);
        var entry = RunLoadout.FindMerc(hireIdOrMercId);
        if (merc == null || entry == null) return;

        string lvKey = !string.IsNullOrEmpty(entry.hireId) ? entry.hireId : entry.mercId;
        entry.level = Mathf.Max(1, MercLevelSystem.LevelOf(lvKey));
        merc.Init(entry.mercId, Mathf.Max(1, entry.level));
        // 【2026-11-25 主人拍板恢复局内升级】Init → ResetForReuse 会把 OnDead 清空（UnitBase.Damage.cs:266），
        // 升级刷新后必须按 PromoteMerc 同款「先摘再挂」补回来，否则这只佣兵之后阵亡
        // 不会通知 BattleManager（阵亡标记 / 惩罚复活 / 复活读条整条失效）。
        var bm = BattleManager.Instance;
        if (bm != null)
        {
            merc.OnDead -= bm.OnMercenaryDead;
            merc.OnDead += bm.OnMercenaryDead;
        }
        merc.mercStar = Mathf.Clamp(entry.star, 1, 5);   // 2026-10-06：MP 池/回复的星级真源
        merc.SetupBattleSkills(entry.skillId, entry.passiveSkillId);
        merc.SetDisplayName(entry.displayName);
        if (!string.IsNullOrEmpty(entry.hireId)) merc.SetHireId(entry.hireId);
        if (!string.IsNullOrEmpty(entry.displayName))
            merc.gameObject.name = "Merc_" + entry.displayName;
        // 【2026-11-25】升级后强制刷一次头像栏：UpdateCharacterSlots 是全量刷（不判血量变化），
        // 否则满血升级时 currentHp 数值没变 → RefreshLiveBars 的差异闸拦掉 → 卡面等级停在旧值。
        BattleUI.Instance?.UpdateCharacterSlots();
        Debug.Log($"[RunDraft] 佣兵刷新：{entry.displayName} Lv{entry.level} ★{entry.star}");
        // 升级/升星会把技能按条目原样重绑，这里必须再走一次技位分配，否则被挤掉的佣兵会"复活"技能。
        MercTeamSkillSlots.Apply();
    }

    /// <summary>
    /// 生成局内佣兵。
    /// <paramref name="walkInFromLeft"/> = true（抽奖入队）时从相机左缘屏外生成，
    /// 走入编队位交给佣兵 AI 自带的拴绳回队完成（屏外点距玩家必然超过 MERC_LEASH_RADIUS
    /// → BeginRecallToHero → FollowHeroOrIdle 走到 GetMercDesiredCombatX 的编队位：
    /// 远程站玩家身后、近战站身前；走路动画由 AI 的 SetMove 播放，无需新写移动代码）。
    /// 还原 / 羁绊进本等其余路径保持原样：按编队位直接生成。
    /// </summary>
    void SpawnRunMerc(RunMercEntry e, bool walkInFromLeft = false, int slotOverride = -1)
    {
        var bm = BattleManager.Instance;
        var mm = MercenaryManager.Instance;
        if (bm == null || mm == null || e == null || string.IsNullOrEmpty(e.mercId)) return;

        // 【2026-11-26 主人拍板】等级 = 存档永久等级（全局唯一）：生成前把账本同步成存档数，
        // 属性基底、头像栏、信息框、战力四处拿的是同一个值。战场上练的新等级在这里生效。
        string lvKey = !string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId;
        e.level = Mathf.Max(1, MercLevelSystem.LevelOf(lvKey));

        // 【2026-10-10 主人拍板】引导局：场上天降的塔克替身**直接转正**，不再"收掉 → 重新生成"
        // （主人反馈「第二次抽奖时塔克消失了但名字还在，不要让塔克消失」）。
        // 判据 = 引导局 && 场上已有同 hireId 佣兵（引导局只此一位，正式局不受影响）。
        if (bm.IsTutorialRun)
        {
            var actives = mm.GetActiveMercs();
            Mercenary standIn = null;
            for (int i = 0; i < actives.Count; i++)
            {
                var m = actives[i];
                if (m != null && !string.IsNullOrEmpty(m.hireId) && m.hireId == e.hireId) { standIn = m; break; }
            }
            if (standIn != null)
            {
                int slot0 = Mathf.Max(0, actives.Count - 1);   // 替身已占一个 active 名额
                PromoteMerc(standIn, e, slot0);
                Debug.Log($"[RunDraft] 引导替身转正：{e.displayName}({e.hireId}) 原地入队，不重新生成");
                return;
            }
        }

        var hero = bm.hero != null ? bm.hero : Hero.Instance;
        float z = bm.unitRoot != null ? bm.unitRoot.position.z : 0f;
        int slot = slotOverride >= 0 ? slotOverride : mm.GetActiveMercs().Count;
        // 【2026-11-24】满员替换要顶到同一个坑：场上老单位还在走人，active 数量不可靠 → 由调用方给下标。
        float baseX;
        // 【2026-10-31 主人拍板「抽到佣兵要从左侧入场，不许瞬现」】两条路都屏外生成、走入到编队位：
        // · 开打前抽到（首波未刷，LiveStart 抽奖阶段）：屏外生成 + BeginMapEnter(walkWhileFrozen:true)，
        //   冻场期间由代码驱动走回编队位 —— 早上报修「没有立即上阵」的真因是屏外生成后被冻住看不见，
        //   正确修法是让它走出来，不是瞬现（瞬现口径废弃）。
        // · 战斗中抽到（首波已刷）：屏外生成 + 拴绳回队（10-29 拍板口径不变，AI 自行走回来）。
        float enterX = 0f;   // CS0165：短路时 TryGetMercWalkInX 可能不执行，显式初始化
        bool walkInOffscreen = walkInFromLeft && hero != null && TryGetMercWalkInX(hero, out enterX);
        if (walkInOffscreen)
            baseX = enterX;                                  // 屏外左走入（开打前/战斗中抽奖入队共用起点）
        else if (hero != null)
            baseX = UnitCrowd.GetMercDesiredCombatX(hero, null, slot);   // 编队位直接生成（还原/羁绊等非走入路径共用）
        else
            baseX = MercSpawnOffsetX;                        // 无英雄参照时的兜底（同旧口径）

        var merc = mm.SpawnMercenary(e.mercId, new Vector3(baseX, UnitBase.GROUND_Y, z), Mathf.Max(1, e.level));
        if (merc == null) return;

        // 开打前抽到：冻场也照走，走到编队位收队（战斗中抽到走拴绳回队，不进走入段）
        if (walkInOffscreen && !bm._firstWaveSpawned)
        {
            float slotX = UnitCrowd.GetMercDesiredCombatX(hero, null, slot);
            merc.BeginMapEnter(slotX, 1, walkWhileFrozen: true);
        }
        else if (walkInOffscreen && bm._firstWaveSpawned)
        {
            // 【2026-11-06 主人拍板】战斗中抽到/获得佣兵：以更高移速冲到玩家身边，
            // 接近到 MERC_RUSH_STOP_DIST 后自动恢复正常移速（阵型/站位规则不变）。
            merc.BeginRushToHero();
        }

        merc.mercStar = Mathf.Clamp(e.star, 1, 5);       // 2026-10-06：MP 池/回复的星级真源

        // 2026-10-06 主人拍板：阵亡过的佣兵**带惩罚复活**（血 20% 起步，每通过一关 +30%）。
        // SpawnMercenary → Init 会重置满血，所以惩罚必须在这里补砍回去。
        float reviveRatio = RunLoadout.MercReviveHpRatio(e);
        if (reviveRatio < 1f && merc.attr != null)
        {
            float maxHp = merc.attr.GetAttr(AttrType.MaxHp);
            merc.currentHp = Mathf.Max(1f, maxHp * reviveRatio);
            Debug.Log($"[RunDraft] 佣兵 {e.displayName} 阵亡复活：血量 {reviveRatio * 100f:0.}%（蓝条照常灌满）");
        }

        merc.SetupBattleSkills(e.skillId, e.passiveSkillId);
        merc.SetPartyIndex(slot);
        merc.SetDisplayName(e.displayName);
        if (!string.IsNullOrEmpty(e.hireId))
            merc.SetHireId(e.hireId);
        if (!string.IsNullOrEmpty(e.displayName))
            merc.gameObject.name = "Merc_" + e.displayName;

        if (!bm.allyUnits.Contains(merc))
            bm.allyUnits.Add(merc);
        merc.OnDead += bm.OnMercenaryDead;
        merc.Face(1);

        Debug.Log($"[RunDraft] 局内佣兵出场：{e.displayName}({e.mercId}) Lv{e.level} ★{e.star}"
            + (e.trainLevel > 1 ? $"（局外养成 Lv{e.trainLevel}，仅记录，不参与 level 基底）" : ""));
        // 队伍构成变了 → 重算主动技位（名额按人数给，见 MercTeamSkillSlots）。只改分配变化者，不刷冷却。
        MercTeamSkillSlots.Apply();
    }

    /// <summary>
    /// 抽到佣兵的屏外走入起点：取「镜头左缘再外扩」与「玩家左侧超出拴绳半径」两者更靠左者。
    /// 两个条件都要满足：
    /// ① 在画面外 —— 镜头左缘外扩（任何屏幕比例都成立，竖屏宽屏都照走）；
    /// ② 距玩家 &gt; MERC_LEASH_RADIUS —— 生成瞬间拴绳即触发回队（BeginRecallToHero），
    ///    回队途中不索敌开打，保证佣兵先走到玩家身后的编队位，不会半途被怪引走。
    /// 相机缺失 / 非正交时返回 false，调用方回落到按编队位直接生成（不兜底强造坐标）。
    /// </summary>
    static bool TryGetMercWalkInX(Hero hero, out float walkInX)
    {
        walkInX = 0f;
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return false;
        float halfW = cam.orthographicSize * cam.aspect;
        float cameraLeftX = cam.transform.position.x - halfW - MercWalkInOffscreenPad;
        float leashX = UnitBase.GetCombatX(hero) - (GameConfig.MERC_LEASH_RADIUS + 0.6f);
        walkInX = Mathf.Min(cameraLeftX, leashX);
        return true;
    }

    /// <summary>
    /// 引导局专用：把天降演出替身**原地转正**为正式入队佣兵（2026-10-10 主人拍板「不要让塔克消失」）。
    /// 只重绑局内数据（星级/技能/站位/名字），不重新生成实例 —— 全程塔克不消失。
    /// </summary>
    void PromoteMerc(Mercenary merc, RunMercEntry e, int slot)
    {
        var bm = BattleManager.Instance;
        if (merc == null || e == null) return;
        merc.mercStar = Mathf.Clamp(e.star, 1, 5);
        merc.SetupBattleSkills(e.skillId, e.passiveSkillId);
        merc.SetPartyIndex(slot);
        merc.SetDisplayName(e.displayName);
        if (!string.IsNullOrEmpty(e.hireId))
            merc.SetHireId(e.hireId);
        if (!string.IsNullOrEmpty(e.displayName))
            merc.gameObject.name = "Merc_" + e.displayName;
        if (bm != null)
        {
            if (!bm.allyUnits.Contains(merc))
                bm.allyUnits.Add(merc);
            merc.OnDead -= bm.OnMercenaryDead;   // 替身阶段已挂过一次，先摘再挂，防重复订阅
            merc.OnDead += bm.OnMercenaryDead;
        }
        merc.Face(1);
        // 引导替身转正后也要过一遍技位规则（引导局内部破例：保留各自技能）。
        MercTeamSkillSlots.Apply();
    }

    // ============================================================
    // 战力可视化
    // ============================================================

    public static void RefreshSkillPower()
    {
        RunSkillBarUI.Refresh();
    }
}
