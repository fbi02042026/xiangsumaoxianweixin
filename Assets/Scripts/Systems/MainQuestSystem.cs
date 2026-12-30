using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>主线任务运行时视图（给 UI 用，不进存档）。</summary>
public class MainQuestView
{
    public MainQuestDef def;
    public int progress;
    public int need;
    public bool done;
    /// <summary>本章当前该做的那一条。</summary>
    public bool isCurrent;

    public string Desc => MainQuestDefs.AutoDesc(def);

    public string ProgressText => need > 1 ? progress + "/" + need : "";
}

/// <summary>每日任务运行时视图。</summary>
public struct DailyQuestView
{
    public string id;
    public string title;
    public string desc;
    public int progress;
    public int need;
    public string rewardText;
    public bool done;
    public bool claimable;
}

/// <summary>
/// 主线任务系统（2026-09-19 新增）。
///
/// 只做三件事：读进度 → 判完成 → 发反馈。不碰战斗，不改章节推进规则。
///
    /// 持久化方案（2026-09-20 已迁移）：
    ///   非战斗任务的完成状态现在落在 SaveData 的 mainQuestDone / mainQuestCnt /
    ///   mainQuestBase（双写：List 镜像 + [NonSerialized] 运行时集合），随云存档走；
    ///   战斗类（ClearStage）仍复用存档已有的 clearedStages（chapter_stageIndex），不额外存。
    ///   老档（PlayerPrefs 的 mq_v1_*）首次启动由 EnsureMigrated 一次性搬入 SaveData，
    ///   PP 原值不删除，留作退路。对外接口不变。
/// </summary>
public static class MainQuestSystem
{
    const string PP_DONE = "mq_v1_done_";
    const string PP_CNT = "mq_v1_cnt_";
    const string PP_BASE = "mq_v1_base_";
    const string PP_MIGRATED = "mq_v1_migrated";

    /// <summary>任务状态变化（完成/领取）→ HUD 与面板刷新。</summary>
    public static event Action OnChanged;

    static SaveData Data => SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;

    // 迁移一次性标记（本会话内）。存档未就绪时静默跳过，下次访问再试。
    static bool _migrated = false;

    static void Persist() => SaveSystem.Instance?.Save();

    static bool IsDoneId(string id)
    {
        var d = Data;
        if (d == null || d.mainQuestDone == null) return false;
        return d.mainQuestDone.Contains(id);
    }

    static void MarkDone(string id)
    {
        var d = Data;
        if (d == null) return;
        if (d.mainQuestDone == null) d.mainQuestDone = new HashSet<string>();
        if (d.mainQuestDone.Add(id)) Persist();
    }

    static int GetCnt(string id)
    {
        var d = Data;
        if (d == null || d.mainQuestCnt == null) return 0;
        return d.mainQuestCnt.TryGetValue(id, out int v) ? v : 0;
    }

    static void BumpCnt(string id, int need)
    {
        var d = Data;
        if (d == null) return;
        if (d.mainQuestCnt == null) d.mainQuestCnt = new Dictionary<string, int>();
        d.mainQuestCnt[id] = need;
        Persist();
    }

    static int ReadBase(string id, int current)
    {
        var d = Data;
        if (d == null) return current;
        if (d.mainQuestBase == null) d.mainQuestBase = new Dictionary<string, int>();
        if (d.mainQuestBase.TryGetValue(id, out int v)) return v;
        d.mainQuestBase[id] = current;
        Persist();
        return current;
    }

    /// <summary>
    /// 旧档迁移：把 PlayerPrefs 的 mq_v1_* 进度一次性搬到 SaveData（只搬一次，靠 PP 标记防重）。
    /// 存档未就绪时静默跳过，下次访问再试。不删除 PP 原值，留作退路。
    /// </summary>
    static void EnsureMigrated()
    {
        if (_migrated) return;
        var d = Data;
        if (d == null) return; // 存档还没好，等下次
        if (PlayerPrefs.GetInt(PP_MIGRATED, 0) > 0) { _migrated = true; return; }

        if (d.mainQuestDone == null) d.mainQuestDone = new HashSet<string>();
        if (d.mainQuestCnt == null) d.mainQuestCnt = new Dictionary<string, int>();
        if (d.mainQuestBase == null) d.mainQuestBase = new Dictionary<string, int>();

        for (int i = 0; i < MainQuestDefs.All.Length; i++)
        {
            var def = MainQuestDefs.All[i];
            if (string.IsNullOrEmpty(def.id)) continue;
            if (PlayerPrefs.GetInt(PP_DONE + def.id, 0) > 0)
                d.mainQuestDone.Add(def.id);
            if (PlayerPrefs.HasKey(PP_CNT + def.id))
                d.mainQuestCnt[def.id] = PlayerPrefs.GetInt(PP_CNT + def.id, 0);
            if (PlayerPrefs.HasKey(PP_BASE + def.id))
                d.mainQuestBase[def.id] = PlayerPrefs.GetInt(PP_BASE + def.id, 0);
        }

        PlayerPrefs.SetInt(PP_MIGRATED, 1);
        PlayerPrefs.Save();
        _migrated = true;
        Persist(); // 把搬迁结果落盘
    }

    // ============================================================
    // 章节
    // ============================================================

    /// <summary>玩家当前应推进的章节：唯一真源 = ChapterRouteTable.CurrentChapterToAdvance
    /// （clearedStages 最高已开打篇 + 真通关口径；2026-11-05 主人拍板，不再自写一套）。</summary>
    public static int CurrentChapter()
    {
        var d = Data;
        if (d == null) return 1;
        return ChapterRouteTable.CurrentChapterToAdvance(d);
    }

    /// <summary>本章已首次通关的关卡数（长线牵引："快到头了"）。</summary>
    public static int ChapterClearedCount(int chapter)
    {
        var d = Data;
        return d == null ? 0 : d.ClearedStageCountInChapter(chapter);
    }

    public static int ChapterStageTotal => GameConfig.STAGES_PER_CHAPTER;

    /// <summary>
    /// 该篇是否**已到达/已解锁**（主线任务「通关第 X 章」的展示与完成口径）。
    /// 【2026-11-05】主线任务只认普通进度：难度局不写 clearedChapterIds（见 ChapterManager.OnStageComplete
    /// 的 runDiff 守卫），所以这里天然只看到普通；「已解锁」只增不减（AGENTS 2026-11-03 禁止静默回滚），
    /// 普通新档只在整篇小关全清时写入，与真通关恒等。
    /// </summary>
    public static bool IsChapterCleared(int chapter)
    {
        var d = Data;
        return d != null && d.HasClearedChapter(chapter);
    }

    // ============================================================
    // 主线任务视图
    // ============================================================

    /// <summary>某章全部任务视图；第一条未完成的标 isCurrent。</summary>
    public static List<MainQuestView> ChapterViews(int chapter)
    {
        var list = new List<MainQuestView>();
        var defs = MainQuestDefs.QuestsOf(chapter);
        bool currentAssigned = false;

        for (int i = 0; i < defs.Count; i++)
        {
            var def = defs[i];
            int need = NeedOf(def);
            int prog = Math.Min(need, ProgressOf(def));
            bool done = IsDone(def);

            var v = new MainQuestView
            {
                def = def,
                need = need,
                progress = done ? need : prog,
                done = done,
                isCurrent = false
            };
            if (!done && !currentAssigned)
            {
                v.isCurrent = true;
                currentAssigned = true;
            }
            list.Add(v);
        }
        return list;
    }

    /// <summary>
    /// 【2026-12-04 主人拍板】章节进度（单一出口）：该章已完成主线任务数 / 该章主线任务总数。
    /// 分母取 quest.csv 的 chapter 归属（不写死，后期加任务只改表）；分子与任务面板页头「本章 X/Y」同源。
    /// </summary>
    public static void ChapterMainQuestProgress(int chapter, out int done, out int total)
    {
        var views = ChapterViews(chapter);
        total = views.Count;
        done = 0;
        for (int i = 0; i < views.Count; i++)
            if (views[i].done) done++;
    }

    /// <summary>
    /// 当前这一条挑战（线性链：困难 1→8）。
    /// 「当前」= 链上第一条**还没结算过**的（mainQuestDone 里没有它），**不是**「进度未达成」——
    /// 否则玩家刚打完、Tick 还没发奖时就会被跳过，直接漏发一条。
    /// 全链做完返回 null。调用前会先做老档基线（<see cref="EnsureChallengeBaseline"/>）。
    /// </summary>
    public static MainQuestDef? CurrentChallenge()
    {
        EnsureChallengeBaseline();
        var arr = MainQuestDefs.Challenge;
        for (int i = 0; i < arr.Length; i++)
            if (!IsDoneId(arr[i].id)) return arr[i];
        return null;
    }

    /// <summary>
    /// 【2026-11-05 主人拍板】挑战链结算：只从「当前这条」开始检测，达成 → 立即完成 + 弹提示 + 发金币，
    /// 再推进到下一条；下一条若也已达成则连锁处理，每条只发一次（Complete 里靠 mainQuestDone 去重）。
    /// 未达成就立刻停，**不会扫后面未轮到的挑战**（避免玩家先打噩梦几章就跳过前面）。
    /// 调用时机：Tick（每 0.5s）+ 任务面板要渲染挑战小节之前（「轮到即出现」时结算）。
    /// </summary>
    public static void SettleChallengeChain()
    {
        EnsureChallengeBaseline();
        var arr = MainQuestDefs.Challenge;
        while (true)
        {
            MainQuestDef? cur = null;
            for (int i = 0; i < arr.Length; i++)
            {
                if (!IsDoneId(arr[i].id)) { cur = arr[i]; break; }
            }
            if (!cur.HasValue) return;                       // 全链完成
            if (ProgressOf(cur.Value) < NeedOf(cur.Value)) return;   // 当前这条还没达成
            Complete(cur.Value);
        }
    }

    /// <summary>
    /// 面板用：**同一时间只返回一条**（当前这条挑战），未轮到的完全不显示。
    /// 与主线链无关，也不占主线「本章 X/Y」计数。
    /// </summary>
    public static List<MainQuestView> ChallengeViews()
    {
        var list = new List<MainQuestView>();
        var cur = CurrentChallenge();
        if (!cur.HasValue) return list;

        var def = cur.Value;
        int need = NeedOf(def);
        list.Add(new MainQuestView
        {
            def = def,
            need = need,
            progress = Math.Min(need, ProgressOf(def)),
            done = false,
            isCurrent = false
        });
        return list;
    }

    const string CHALLENGE_BASELINE_ID = "__challenge_baseline_v1";

    /// <summary>
    /// 【2026-11-05 主人拍板】挑战任务的一次性「启用基线」。
    ///
    /// 背景：挑战完成判定读难度真源（clearedStageDiffKeys），老档里历史已通的困难章末立刻满足；
    /// 若直接结算，首次进游戏会一次性补发最多 8 条金币（合计 1224）。
    ///
    /// 口径：本版本第一次接触挑战体系时（面板打开 / Tick），把**此刻已经达成**的挑战
    /// 静默记进 mainQuestDone（只标已结算，**不发奖、不弹 toast、不埋点**），
    /// 再用哨兵 id 记「基线已做」。之后（启用后）新打通的（包括超前打的）才轮到即结算发奖。
    /// 玩家侧表现：老档首进不会看到任何挑战金币；代价是历史通关不再补发
    /// ——宁可少发一次，也不要在老档里一次性注入一笔钱（经济会失真）。
    /// 老档兼容：不新增存档字段，只用 mainQuestDone 里一个哨兵 id；
    /// 字段缺失（老档/旧版本）就按「历史全部算已结算」处理，正是我们要的。
    /// 新档同样走这一步，但此时一条都没达成，等价于空操作。
    /// </summary>
    static void EnsureChallengeBaseline()
    {
        EnsureMigrated();
        var d = Data;
        if (d == null) return;
        if (d.mainQuestDone == null) d.mainQuestDone = new HashSet<string>();
        if (d.mainQuestDone.Contains(CHALLENGE_BASELINE_ID)) return;

        var challenge = MainQuestDefs.Challenge;
        for (int i = 0; i < challenge.Length; i++)
        {
            var def = challenge[i];
            if (string.IsNullOrEmpty(def.id)) continue;
            if (d.mainQuestDone.Contains(def.id)) continue;
            if (ProgressOf(def) >= NeedOf(def))
                d.mainQuestDone.Add(def.id);   // 静默标记：不发奖、不弹提示、不埋点
        }
        d.mainQuestDone.Add(CHALLENGE_BASELINE_ID);
        Persist();   // 哨兵必须落盘，否则下次启动会再跑一遍
    }

    /// <summary>当前该做的那一条；本章全做完（或未配表）返回 null。</summary>
    public static MainQuestView CurrentView()
    {
        var list = ChapterViews(CurrentChapter());
        for (int i = 0; i < list.Count; i++)
            if (list[i].isCurrent) return list[i];
        return null;
    }

    /// <summary>
    /// 【2026-11-12 主人拍板】当前该做的、且是「找 NPC 聊聊」的任务；没有返回 null。
    /// 给酒馆点 NPC 立绘这类「不经过任务栏前往」的入口用，供它们复用同一段任务对话。
    /// 只认当前这一条：主线是线性链，后面章节/后面顺位的对话任务不该被提前点掉。
    /// </summary>
    public static MainQuestDef? PendingTalkQuest()
    {
        var cur = CurrentView();
        if (cur == null || cur.done) return null;
        if (cur.def.type != MainQuestType.TalkNpc) return null;
        return cur.def;
    }

    public static bool IsDone(MainQuestDef def)
    {
        EnsureMigrated();
        if (string.IsNullOrEmpty(def.id)) return false;
        if (IsDoneId(def.id)) return true;

        // 整章已通关 → 该章任务一律算完成，避免老玩家被非战斗任务卡住
        // 🔴 2026-11-05 只对普通任务生效：挑战任务（difficulty>0）必须按难度真源逐条判定，
        //    否则「普通第 X 章通关」会把该章困难/噩梦挑战直接白送（普通任务口径零变化）。
        if (def.difficulty <= 0 && IsChapterCleared(def.chapter)) return true;

        return ProgressOf(def) >= NeedOf(def);
    }

    static int NeedOf(MainQuestDef def)
    {
        if (def.type == MainQuestType.ClearStage) return 1;
        if (def.type == MainQuestType.GuideLogReached) return 1;
        return def.targetCount > 0 ? def.targetCount : 1;
    }

    /// <summary>
    /// 各类任务的完成判定：
    ///   ClearStage    → 普通任务读 clearedStages（"章_关卡下标"）；
    ///                   挑战任务（difficulty&gt;0，2026-11-05）读难度真源 clearedStageDiffKeys
    ///                   （<see cref="SaveData.HasStageClearedAtDiff"/>），普通进度不能替难度结算
    ///   TalkNpc       → 播完对话后 NotifyTalk 写计数
    ///   （WatchStory 已废：2026-11-01 主人拍板「不要回顾剧情这个模式」，任务行全删，见 NotifyTalk 下方注）
    ///   RecruitMerc   → 已解锁佣兵数 - 接任务时的基线（不入侵 TavernUnlockUI，只轮询）
    ///   UpgradeTalent → 接任务时的天赋石基线 - 当前天赋石（不入侵 TalentUI，只轮询）
    /// </summary>
    static int ProgressOf(MainQuestDef def)
    {
        EnsureMigrated();
        var d = Data;
        if (d == null) return 0;

        switch (def.type)
        {
            case MainQuestType.ClearStage:
            {
                int idx = MainQuestDefs.StageIndexOf(def);
                // 【2026-11-05】难度真源分支：困难/噩梦挑战只认该难度下的通关记录，
                // 不读普通 clearedStages（两套进度互不顶替，与 ChapterManager/AdventureUI 同一口径）。
                if (def.difficulty > 0)
                    return d.HasStageClearedAtDiff(def.chapter, idx, def.difficulty) ? 1 : 0;
                return (d.clearedStages != null && d.clearedStages.Contains(def.chapter + "_" + idx)) ? 1 : 0;
            }

            case MainQuestType.ClearStages:
            {
                // 密度行（2026-10-26）：基线 = 首次评估时本章已通关数，之后每多通一关 +1。
                // 不新增存档字段，复用 mainQuestBase 基线机制（Tick 轮询达标即结算）。
                int cur = d.ClearedStageCountInChapter(def.chapter);
                return Math.Max(0, cur - Baseline(def.id, cur));
            }

            case MainQuestType.TalkNpc:
            case MainQuestType.WatchStory:
                return GetCnt(def.id);

            case MainQuestType.RecruitMerc:
            {
                int cur = d.unlockedMercIds != null ? d.unlockedMercIds.Count : 0;
                return Math.Max(0, cur - Baseline(def.id, cur));
            }

            case MainQuestType.UpgradeTalent:
            {
                // 【2026-11-04 主人拍板「可以独立计数」】改按天赋点击次数（talentClickTotal，累计），
                // 不再用天赋石消耗量——旧口径一次点击花多石会一次完成任务。基线键加 "_click" 后缀换轨，
                // 旧石数基线不迁移：老档从改版后第一次点击起算（ReadBase 首见记当前值，接手前的点击不计）。
                int cur = (int)Math.Min(d.talentClickTotal, int.MaxValue);
                return Math.Max(0, cur - Baseline(def.id + "_click", cur));
            }

            case MainQuestType.GuideLogReached:
                return d.guideStep >= (int)FirstRunGuide.GuideStep.LogReward ? 1 : 0;

            case MainQuestType.IdleChest:
                // 【2026-12-19】领取挂机宝箱计数（mainQuestCnt 真源，NotifyIdleChestClaim 递增）
                return GetCnt(def.id);
        }
        return 0;
    }

    /// <summary>首次评估时记下基线（雇佣数 / 天赋石），之后 progress = 变化量。</summary>
    static int Baseline(string id, int current)
    {
        return ReadBase(id, current);
    }

    // ============================================================
    // 完成
    // ============================================================

    /// <summary>每 0.5s 由 QuestHudBar 驱动：轮询类任务（雇人/点天赋）达标即结算。</summary>
    public static void Tick()
    {
        var views = ChapterViews(CurrentChapter());
        for (int i = 0; i < views.Count; i++)
        {
            var v = views[i];
            if (v.done) continue;
            if (ProgressOf(v.def) >= v.need)
                Complete(v.def);
        }

        // 挑战任务（2026-11-05）：线性链，**只结算当前这一条**（达成后连锁推进下一条）。
        // 不扫全 8 条 —— 玩家先打了后面（比如后面章的困难 Boss）不能越过前面的挑战直接结算。
        SettleChallengeChain();
    }

    /// <summary>对话播完：把本章对应的 TalkNpc 任务计数 +1。</summary>
    public static void NotifyTalk(string npcId)
    {
        BumpCount(def => def.type == MainQuestType.TalkNpc && def.param == npcId);
    }

    /// <summary>引导游标到达日志页时推进「第一份委托」：唯一公开出口，内部仍走 BumpCount。</summary>
    public static void RefreshGuideTask()
    {
        BumpCount(def => def.type == MainQuestType.GuideLogReached);
    }

    /// <summary>领取挂机宝箱一次（IdleChestSystem.Claim 成功处调；mainQuestCnt 计数 +1 并结算）。</summary>
    public static void NotifyIdleChestClaim()
    {
        BumpCount(def => def.type == MainQuestType.IdleChest);
    }

    // NotifyStory（WatchStory 完成回调）已删（2026-11-01 主人拍板「不要回顾剧情这个模式」）：
    // watch_story 任务行全部出表，剧情并入各章战前剧情，无回调入口。

    static void BumpCount(Func<MainQuestDef, bool> match)
    {
        EnsureMigrated();
        var defs = MainQuestDefs.QuestsOf(CurrentChapter());
        for (int i = 0; i < defs.Count; i++)
        {
            var def = defs[i];
            if (!match(def)) continue;
            if (IsDone(def)) continue;

            int need = NeedOf(def);
            BumpCnt(def.id, need);
            Complete(def);
            return;
        }
    }

    // 奖励改为在冒险日志手动领取，完成时只标记 done 与完成提示。
    static void Complete(MainQuestDef def)
    {
        EnsureMigrated();
        if (string.IsNullOrEmpty(def.id)) return;
        if (IsDoneId(def.id)) return;

        MarkDone(def.id);
        // 【2026-12-28 主人拍板】左侧横幅只写「完成任务 / 任务名称」，不写奖励。
        // 主线奖励在冒险日志或主界面任务条手动领取（见 QuestRewardClaim.ClaimMain）。
        QuestDoneToast.Show(def.title);

        Debug.Log("[MainQuest] done: " + def.id);
        // 埋点在领取时上报，完成时不再上报
        OnChanged?.Invoke();
    }

    // ============================================================
    // 每日任务
    // ============================================================

    /// <summary>今日已通关关数（跨天归零；存档只在通关时刷新日期键，这里补一次判定）。</summary>
    public static int TodayClearCount()
    {
        var d = Data;
        if (d == null) return 0;
        string today = DayKeyUtil.TodayKey();
        if (d.dailyStageClearDayKey != today) return 0;
        return d.dailyStageClearCount;
    }

    /// <summary>
    /// 某条日常行今天该不该出现 / 该不该结算（2026-11-25 新增，展示与发奖的**唯一**判定出口）。
    /// ① 出现日：quest.csv 的 weekdays 列（空 = 每天；"16" = 周一/周六，"456" = 周四五六）；
    /// ② 功能门槛：依赖的系统还没开就不显示，别让新手看到做不了的任务（门槛全部走 FeatureUnlock 唯一出口，
    ///    以前 daily_recruit 在 1-3~1-4 会提前露出来，招募其实 1-5 才开，这次一并收口）。
    /// 日常整体开启门槛（1-3 通关）不在这里，由 DailyViews 开头与 DailyTaskSystem.Settle 各自先判一次。
    /// </summary>
    public static bool DailyRowActiveToday(QuestTable.Row row)
    {
        if (!QuestTable.AppearsToday(row)) return false;
        var d = Data;
        if (d == null) return false;
        switch (row.targetType)
        {
            case "daily_recruit": return FeatureUnlock.MercRecruitOpen(d);
            case "daily_merc_starup": return FeatureUnlock.MercAscendOpen(d);
            case "daily_merc_talk": return FeatureUnlock.MercBondOpen(d);
            case "daily_activity_clear": return FeatureUnlock.AnyDungeonOpen(d);
            case "daily_rift_clear": return FeatureUnlock.RiftOpen(d);
            case "daily_arena_battle": return FeatureUnlock.ArenaOpen(d);   // 2026-11-25 加回；2026-12-27 门槛重排（试炼场第 12 关，FeatureUnlock 唯一出口）
            default: return true;
        }
    }

    public static List<DailyQuestView> DailyViews()
    {
        var list = new List<DailyQuestView>();
        var d = Data;

        // 【2026-12-15 主人拍板「引导结束后开放任务」】未开启返回空表：
        // 任务栏日常行、任务面板日常页、任务条补充行、跳转全部跟随这一处，不各自判门槛。
        // 门槛真源 = SaveData.DailyTasksUnlocked（新手引导结束，与佣兵队列同批）。
        if (d == null || !d.DailyTasksUnlocked) return list;

        // 文案/参数来自 quest.csv（2026-10-26 任务体系单独成模块）；缺行 LogError 不兜底。
        // 【2026-10-29 扩编】表驱动：全部日常行按 order 升序输出（简单→困难）。
        // 今日通关保留专属链路（ChapterManager 发石）；其余全走通用计数视图（含每日登录：
        // 2026-10-29 主人拍板「不要强制玩家点击每日登录领取 只要每天打开游戏就给奖励」→
        // 进度=GetTaskCounter(daily_login)=loginLastDay==今天，DailyTaskSystem 自动发奖，
        // 不再有手动领取入口、也不再判 DailyLoginSystem.ClaimedToday），
        // 计数器真源 = SaveData.GetTaskCounter(targetType)，奖励由 DailyTaskSystem 达标自动发。
        var rows = QuestTable.RowsOfCategory("日常");
        bool sawLogin = false, sawClear = false;

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];

            // 【2026-11-25】限定日（weekdays）+ 功能门槛：今天不该出现的行直接跳过。
            // 结算侧 DailyTaskSystem.SettleRows 调同一个出口，避免"看不见却发奖"。
            if (!DailyRowActiveToday(row)) continue;

            // ① 每日登录走通用计数视图（2026-10-29 主人拍板「不要强制玩家点击每日登录领取
            //    只要每天打开游戏就给奖励」：进度=GetTaskCounter(daily_login)=loginLastDay==今天，
            //    打开游戏 1 秒后 OnEnterGame 落 loginLastDay 即达标，DailyTaskSystem 自动发经验，
            //    不再有手动领取入口、也不再判 ClaimedToday）。这里只记 sawLogin 供缺行断言。
            if (row.id == "daily_login") sawLogin = true;

            // ② 通关 3 关：ChapterManager.OnStageComplete 里达标自动发 5 石，这里只显示进度。
            //    need 真源 = SaveData.DAILY_CLEAR_TASK_NEED（发奖同一处）；表里 target_count 仅为参照。
            if (row.id == "daily_clear")
            {
                sawClear = true;
                int need = SaveData.DAILY_CLEAR_TASK_NEED;
                int cur = Math.Min(need, TodayClearCount());
                bool clearClaimed = d != null && d.dailyClearTaskClaimDayKey == DayKeyUtil.TodayKey();
                list.Add(new DailyQuestView
                {
                    id = row.id,
                    title = row.title,
                    desc = string.Format(row.desc, cur, need),
                    progress = cur,
                    need = need,
                    rewardText = row.rewardText,
                    done = clearClaimed || cur >= need,
                    // 【2026-12-30 主人拍板「每日任务改手动领取」】达标未领 → 可领取（任务条显示完成态，点一下领）
                    claimable = cur >= need && !clearClaimed
                });
                continue;
            }

            // ③ 其余日常（每日登录/财源广进/除害/招贤纳士/清剿/讨伐首领）：通用计数视图
            int cntNeed = row.targetCount > 0 ? row.targetCount : 1;
            int cnt = Math.Min(cntNeed, d != null ? d.GetTaskCounter(row.targetType) : 0);
            bool cntClaimed = d != null && d.IsTaskRewardClaimed(row.id, int.Parse(DayKeyUtil.TodayKey()));
            list.Add(new DailyQuestView
            {
                id = row.id,
                title = row.title,
                desc = string.Format(row.desc, cnt, cntNeed),
                progress = cnt,
                need = cntNeed,
                rewardText = row.rewardText,
                done = cntClaimed || cnt >= cntNeed,
                // 【2026-12-30 主人拍板「每日任务改手动领取」】达标未领 → 可领取
                claimable = cnt >= cntNeed && !cntClaimed
            });
        }

        if (!sawLogin) Debug.LogError("[MainQuest] quest.csv 缺 daily_login 行（日常列表少一条）");
        if (!sawClear) Debug.LogError("[MainQuest] quest.csv 缺 daily_clear 行（日常列表少一条）");
        return list;
    }

    /// <summary>
    /// 周常任务视图（2026-10-29 扩编：周一刷新，进度读周计数器，奖励 DailyTaskSystem 达标自动发钻石）。
    /// 与日常同结构；任务面板在日常页签尾部带小节头追加展示，任务栏（FirstOpenDaily）不含周常。
    /// </summary>
    public static List<DailyQuestView> WeeklyViews()
    {
        var list = new List<DailyQuestView>();
        var d = Data;
        // 【2026-11-25】周常与日常同一个页签，门槛同步走 DailyTasksUnlocked：未开启时页签整体不出现。
        if (d != null && !d.DailyTasksUnlocked) return list;
        var rows = QuestTable.RowsOfCategory("周常");
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int need = row.targetCount > 0 ? row.targetCount : 1;
            int cur = Math.Min(need, d != null ? d.GetTaskCounter(row.targetType) : 0);
            bool claimed = d != null && d.IsTaskRewardClaimed(row.id, SaveData.WeekMondayKey());
            list.Add(new DailyQuestView
            {
                id = row.id,
                title = row.title,
                desc = string.Format(row.desc, cur, need),
                progress = cur,
                need = need,
                rewardText = row.rewardText,
                done = claimed || cur >= need,
                claimable = false
            });
        }
        return list;
    }

    /// <summary>每日还有没做完的（条上切到每日时用）。</summary>
    public static DailyQuestView? FirstOpenDaily()
    {
        var list = DailyViews();
        for (int i = 0; i < list.Count; i++)
            if (!list[i].done) return list[i];
        return null;
    }

    /// <summary>
    /// 【2026-12-30 主人拍板「每日任务改手动领取」】第一条「已达标未领取」的日常（没有返回 null）。
    /// 任务栏日常行优先显示它（完成态：变暗 + ✓ 图标），点击领取后换下一条。
    /// </summary>
    public static DailyQuestView? FirstClaimableDaily()
    {
        var list = DailyViews();
        for (int i = 0; i < list.Count; i++)
            if (list[i].claimable) return list[i];
        return null;
    }

    public static void NotifyChanged() => OnChanged?.Invoke();

    /// <summary>第三级兜底：是否还有未领取的成就（里程）奖励。只新增，不改既有行为。</summary>
    public static bool HasOpenAchievement()
    {
        var sys = AchievementSystem.Instance;
        return sys != null && sys.HasUnclaimedMilestone();
    }

    /// <summary>第三级兜底：是否还有未首次查看/记录的图鉴条目。只新增，不改既有行为。</summary>
    public static bool HasUnrecordedCodex()
    {
        return AdventureCodex.HasUnviewedCodex();
    }
}
