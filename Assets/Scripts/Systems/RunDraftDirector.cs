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
public partial class RunDraftDirector : MonoBehaviour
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
    // 战力可视化
    // ============================================================

    public static void RefreshSkillPower()
    {
        RunSkillBarUI.Refresh();
    }
}
