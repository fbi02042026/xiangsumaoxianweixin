/// <summary>
/// 功能开启顺序 · **唯一出口**。
///
/// 【2027-01-01 22:30 主人「尽量都往前面开启」→ 22:35 主人「不要每关或者每级都开新的功能，
/// 中间要隔一关给玩家试新的功能的时间」】定稿节奏（覆盖 22:20 旧表、作废 22:25 的「按等级每级开」版）：
/// ├ 全部玩法功能一律回到**关卡门槛（全局关号 1~80）**，**隔一关解锁一次**（解锁关号 3/5/7/9/11/13/15/17/19/21/23/25），
/// │   单关最多 2 个功能；解锁后下一关不塞新东西，给玩家试功能的时间。
/// ├ 引导结束 → 佣兵队列 + 日常 / 周常任务
/// ├ 第 3 关 → 每日登录 · 宠物（塔克是第 5 关数值墙的硬前排）
/// ├ 第 5 关 → 史莱姆农场 · 「自动」勾选 · 挂机宝箱（同门槛）
/// ├ 第 6 关 → 支线岛（按剧情提示，不占本清单，不算解锁事件）
/// ├ 第 7 关 → 佣兵招募 · 佣兵羁绊（第 5 关小白入队后再开招募；首通另送一次免费三选一）
/// ├ 第 9 关 → 装备洗炼
/// ├ 第 11 关 → 试炼场
/// ├ 第 13 关 → 进阶升星 · 徽记副本
/// ├ 第 15 关 → 无限裂隙
/// ├ 第 17 关 → 金币副本
/// ├ 第 19 关 → 卷轴副本
/// ├ 第 21 关 → 礼物副本
/// ├ 第 23 关 → 佣兵情报
/// └ 第 25 关 → 换职业（账号级深度，判定真源在 TalentSystem.CHANGE_JOB_*，同值）
/// 🔴 第 1 关不开任何功能（2027-01-01 22:40 主人「怎么第一关就开招募了」）——D1 只开第 3/5 关两次。
///
/// 执照（判定真源 LicenceDefs，不在本类判）：F6 / E20 / D35 / C50 / B70 / A90 / S110 ——
/// F 落在 D2 开局（D1 收工 5 级 99/109，领挂机升 6 级即开），其余按等级错峰，做 D3 以后的次日钩子。
/// 解锁日另发一份「一次体验」试用包（真源 <see cref="FeatureTrialDefs"/>，幂等 + 老档补发）。
///
/// 老档天然兼容（判定实时推导 HasStageCleared，已通关关数不变，已解锁不回收）。
///
/// 🔴 本文件只做**判定**，不改存档、不碰 UI、不写文案以外的副作用。
/// 🔴 提示文案与判定同源：文案里的关号一律用 GlobalStageOf(常量) 算，不许再写死数字。
/// </summary>
public static class FeatureUnlock
{
    // ────────────────────────────────────────────────────────────────
    // 门槛常量（全局关号 1~80；改顺序 = 改这里，全链生效）
    // 节奏铁律：相邻两次解锁之间至少隔 1 关（解锁关号两两相差 ≥ 2），单关最多 2 个功能。
    // ────────────────────────────────────────────────────────────────

    /// <summary>佣兵招募：全局第 7 关（第 1 章下标 0 基 6）。第 5 关小白入队后再开；首通另送一次免费三选一。</summary>
    public const int MERC_RECRUIT_CHAPTER = 1;
    public const int MERC_RECRUIT_SUB0 = 6;

    /// <summary>佣兵羁绊：全局第 7 关（随招募同批开启；闲话是输入，羁绊是出口）。</summary>
    public const int MERC_BOND_CHAPTER = 1;
    public const int MERC_BOND_SUB0 = 6;

    /// <summary>
    /// 每日登录：全局第 4 关开启 = 通关第 3 关（第 1 章下标 0 基 2）。
    /// 【2026-12-13 主人拍板】第 5 关起是数值墙，塔克（D1 稀有剑盾）必须卡在第 4 关前放出来。
    /// </summary>
    public const int DAILY_LOGIN_CHAPTER = 1;
    public const int DAILY_LOGIN_SUB0 = 2;

    /// <summary>史莱姆农场：全局第 5 关 = 第 1 章下标 0 基 4（与第 5 关小白剧情入队同关开放）。</summary>
    public const int SLIME_FARM_CHAPTER = 1;
    public const int SLIME_FARM_SUB0 = 4;

    /// <summary>「自动」勾选 + 挂机宝箱：**通关**全局第 5 关（第 1 章下标 0 基 4）。</summary>
    public const int AUTO_BATTLE_CHAPTER = 1;
    public const int AUTO_BATTLE_SUB0 = 4;

    /// <summary>早档：通关第 6 关（第 1 章节下标 0 基 5）—— 现只有支线岛（按剧情提示，不算解锁事件）。</summary>
    public const int EARLY_GATE_SUB0 = 5;

    /// <summary>装备洗炼：全局第 9 关（第 1 章下标 0 基 8）。开启时发 1 次洗炼试用包。</summary>
    public const int REFINE_CHAPTER = 1;
    public const int REFINE_SUB0 = 8;

    /// <summary>试炼场：全局第 11 关（第 2 章下标 0 基 0）。</summary>
    public const int ARENA_UNLOCK_CHAPTER = 2;
    public const int ARENA_UNLOCK_SUB0 = 0;

    /// <summary>中档：全局第 13 关（第 2 章下标 0 基 2）—— 进阶升星 + 徽记副本（配对同批）。</summary>
    public const int MID_GATE_CHAPTER = 2;
    public const int MID_GATE_SUB0 = 2;

    /// <summary>主档：全局第 15 关（第 2 章下标 0 基 4）—— 无限裂隙。</summary>
    public const int MAIN_GATE_CHAPTER = 2;
    public const int MAIN_GATE_SUB0 = 4;

    /// <summary>金币副本：全局第 17 关（第 2 章下标 0 基 6）。</summary>
    public const int DUNGEON_CHAPTER = 2;
    public const int DUNGEON_SUB0 = 6;

    /// <summary>卷轴副本：全局第 19 关（第 2 章下标 0 基 8）。</summary>
    public const int DUNGEON_LATE_CHAPTER = 2;
    public const int DUNGEON_LATE_SUB0 = 8;

    /// <summary>礼物副本：全局第 21 关（第 3 章下标 0 基 0）—— 与卷轴副本拆开。</summary>
    public const int GIFT_GATE_CHAPTER = 3;
    public const int GIFT_GATE_SUB0 = 0;

    /// <summary>佣兵社交档（情报）：全局第 23 关（第 3 章下标 0 基 2）。</summary>
    public const int MERC_SOCIAL_CHAPTER = 3;
    public const int MERC_SOCIAL_SUB0 = 2;

    /// <summary>账号级深度档：全局第 25 关（第 3 章下标 0 基 4）—— 换职业；判定真源在 TalentSystem.CHANGE_JOB_*（同值）。</summary>
    public const int DEEP_CHAPTER = 3;
    public const int DEEP_SUB0 = 4;

    // ────────────────────────────────────────────────────────────────
    // 判定（业务代码只调这些）
    // ────────────────────────────────────────────────────────────────

    /// <summary>早档：通关第 6 关。</summary>
    static bool EarlyGate(SaveData data)
        => data != null && data.HasStageCleared(1, EARLY_GATE_SUB0);

    /// <summary>中档：通关第 13 关（进阶升星 + 徽记副本）。</summary>
    static bool MidGate(SaveData data)
        => data != null && data.HasStageCleared(MID_GATE_CHAPTER, MID_GATE_SUB0);

    /// <summary>金币副本：通关第 17 关。</summary>
    static bool DungeonGate(SaveData data)
        => data != null && data.HasStageCleared(DUNGEON_CHAPTER, DUNGEON_SUB0);

    /// <summary>卷轴副本：通关第 19 关。</summary>
    static bool DungeonLateGate(SaveData data)
        => data != null && data.HasStageCleared(DUNGEON_LATE_CHAPTER, DUNGEON_LATE_SUB0);

    /// <summary>礼物副本：通关第 21 关。</summary>
    static bool GiftGate(SaveData data)
        => data != null && data.HasStageCleared(GIFT_GATE_CHAPTER, GIFT_GATE_SUB0);

    /// <summary>佣兵情报：通关第 23 关。</summary>
    static bool MercSocialGate(SaveData data)
        => data != null && data.HasStageCleared(MERC_SOCIAL_CHAPTER, MERC_SOCIAL_SUB0);

    /// <summary>装备洗炼：通关第 9 关；开启时由 FeatureTrialDefs 发 1 次洗炼试用包。</summary>
    public static bool RefineOpen(SaveData data)
        => data != null && data.HasStageCleared(REFINE_CHAPTER, REFINE_SUB0);

    /// <summary>主档：通关第 15 关。无限裂隙。</summary>
    static bool MainGate(SaveData data)
        => data != null && data.HasStageCleared(MAIN_GATE_CHAPTER, MAIN_GATE_SUB0);

    /// <summary>无限裂隙是否开放（标签可切 + 可进本，两者必须同源，否则就是假开门）。</summary>
    public static bool RiftOpen(SaveData data) => MainGate(data);

    /// <summary>竞技场（试炼场）：通关第 11 关。</summary>
    public static bool ArenaOpen(SaveData data)
        => data != null && data.HasStageCleared(ARENA_UNLOCK_CHAPTER, ARENA_UNLOCK_SUB0);

    /// <summary>每日登录是否开启：通关第 3 关（= 打到第 4 关）。判定唯一出口，业务代码不许自己写 HasStageCleared。</summary>
    public static bool DailyLoginOpen(SaveData data)
        => data != null && data.HasStageCleared(DAILY_LOGIN_CHAPTER, DAILY_LOGIN_SUB0);

    /// <summary>史莱姆农场是否开启：通关全局第 5 关（第 1 章下标 0 基 4）。判定唯一出口。</summary>
    public static bool SlimeFarmOpen(SaveData data)
        => data != null && data.HasStageCleared(SLIME_FARM_CHAPTER, SLIME_FARM_SUB0);

    /// <summary>「自动」勾选是否解锁：通关全局第 5 关（第 1 章下标 0 基 4）。判定唯一出口。</summary>
    public static bool AutoBattleOpen(SaveData data)
        => data != null && data.HasStageCleared(AUTO_BATTLE_CHAPTER, AUTO_BATTLE_SUB0);

    /// <summary>世界地图入口是否显示（入口已整体隐藏，判定保留供其它调用，不列进新开启文案）。</summary>
    public static bool WorldMapOpen(SaveData data) => MainGate(data);

    /// <summary>支线岛是否可派岛：通关第 6 关（按剧情提示触发）。</summary>
    public static bool SideIslandOpen(SaveData data) => EarlyGate(data);

    /// <summary>某类活动副本所属章节（兼容旧调用；无实际调用点，保持旧值不破坏）。</summary>
    public static int DungeonGateChapter(ActivityDungeonKind kind) => 1;

    /// <summary>某类活动副本是否已解锁（只判关卡门槛，不管开放日）。
    /// 徽记 = 第 13 关（随升阶），金币 = 第 17 关，卷轴 = 第 19 关，礼物 = 第 21 关（2027-01-01 拆开）。</summary>
    public static bool DungeonOpen(SaveData data, ActivityDungeonKind kind)
    {
        switch (kind)
        {
            case ActivityDungeonKind.Badge: return MidGate(data);
            case ActivityDungeonKind.Gold: return DungeonGate(data);
            case ActivityDungeonKind.Scroll: return DungeonLateGate(data);
            case ActivityDungeonKind.Gift:
            default: return GiftGate(data);
        }
    }

    /// <summary>活动副本标签页是否可切：任一副本已解锁即可（否则切进去是一片空白横条）。</summary>
    public static bool AnyDungeonOpen(SaveData data)
        => DungeonOpen(data, ActivityDungeonKind.Gold)
        || DungeonOpen(data, ActivityDungeonKind.Badge)
        || DungeonOpen(data, ActivityDungeonKind.Scroll)
        || DungeonOpen(data, ActivityDungeonKind.Gift);

    // ── 佣兵功能（判定）────────────────────────────────────────────

    /// <summary>佣兵队列 + 日常任务同批：新手引导结束即开。</summary>
    public static bool MercQueueOpen(SaveData data) => data != null && data.tutorialDone;

    /// <summary>佣兵招募（三选一）：第 7 关；首通另送一次免费三选一（SaveData.pendingFreeMercRecruit）。</summary>
    public static bool MercRecruitOpen(SaveData data)
        => data != null && data.HasStageCleared(MERC_RECRUIT_CHAPTER, MERC_RECRUIT_SUB0);

    /// <summary>佣兵情报（每日答题）：第 23 关。</summary>
    public static bool MercIntelOpen(SaveData data) => MercSocialGate(data);

    /// <summary>进阶 / 升星：第 13 关（与徽记副本同批）。</summary>
    public static bool MercAscendOpen(SaveData data) => MidGate(data);

    /// <summary>佣兵羁绊 / 酒馆闲话：第 7 关（随招募同批开启）。</summary>
    public static bool MercBondOpen(SaveData data)
        => data != null && data.HasStageCleared(MERC_BOND_CHAPTER, MERC_BOND_SUB0);

    // ────────────────────────────────────────────────────────────────
    // 提示文案（与判定同源，不许各写一份；全局关号 1~80）
    // ────────────────────────────────────────────────────────────────

    /// <summary>门槛常量 → 全局关号 1~80（文案统一走这里，改常量自动跟着改，不许写死数字）。</summary>
    public static int GlobalStageOf(int chapter, int sub0) => ActProgressionDefs.GlobalStageNumber(chapter, sub0);

    public static string RiftLockHint() => "通关第 " + GlobalStageOf(MAIN_GATE_CHAPTER, MAIN_GATE_SUB0) + " 关后开启无限裂隙";
    public static string ArenaLockHint() => "通关第 " + GlobalStageOf(ARENA_UNLOCK_CHAPTER, ARENA_UNLOCK_SUB0) + " 关后开启试炼场";
    public static string RefineLockHint() => "通关第 " + GlobalStageOf(REFINE_CHAPTER, REFINE_SUB0) + " 关后开启装备洗炼";
    /// <summary>活动标签页锁定提示：标签页判据是 AnyDungeonOpen，最早开的是徽记副本（第 13 关随升阶），
    /// 故这里写第 13 关，不是金币/卷轴/礼物的第 17/19/21 关。单个副本的下标仍走 <see cref="DungeonLockHint"/>。</summary>
    public static string ActivityTabLockHint() => "通关第 " + GlobalStageOf(MID_GATE_CHAPTER, MID_GATE_SUB0) + " 关后开启活动副本";

    public static string DungeonLockHint(ActivityDungeonKind kind)
    {
        int stage;
        switch (kind)
        {
            case ActivityDungeonKind.Badge: stage = GlobalStageOf(MID_GATE_CHAPTER, MID_GATE_SUB0); break;
            case ActivityDungeonKind.Gold: stage = GlobalStageOf(DUNGEON_CHAPTER, DUNGEON_SUB0); break;
            case ActivityDungeonKind.Scroll: stage = GlobalStageOf(DUNGEON_LATE_CHAPTER, DUNGEON_LATE_SUB0); break;
            case ActivityDungeonKind.Gift: stage = GlobalStageOf(GIFT_GATE_CHAPTER, GIFT_GATE_SUB0); break;
            default: stage = GlobalStageOf(DUNGEON_CHAPTER, DUNGEON_SUB0); break;
        }
        return "通关第 " + stage + " 关后开启" + ActivityDungeonRules.DungeonName(kind);
    }

    public static string MercRecruitLockHint() => "通关第 " + GlobalStageOf(MERC_RECRUIT_CHAPTER, MERC_RECRUIT_SUB0) + " 关后开启佣兵招募（免费三选一）";
    public static string MercQueueLockHint() => "完成新手引导后开启佣兵队列";
    /// <summary>每日登录未开启提示：判定 = 通关第 3 关（第 4 关开启）。</summary>
    public static string DailyLoginLockHint() => "通关第 " + GlobalStageOf(DAILY_LOGIN_CHAPTER, DAILY_LOGIN_SUB0) + " 关后开启每日登录";
    public static string DailyLoginLockDesc() => "通关第 " + GlobalStageOf(DAILY_LOGIN_CHAPTER, DAILY_LOGIN_SUB0) + " 关开启";
    public static string AutoBattleLockHint() => "通关第 " + GlobalStageOf(AUTO_BATTLE_CHAPTER, AUTO_BATTLE_SUB0) + " 关后开启自动战斗";
    public static string MercIntelLockHint() => "通关第 " + GlobalStageOf(MERC_SOCIAL_CHAPTER, MERC_SOCIAL_SUB0) + " 关后开启佣兵情报";
    public static string MercAscendLockHint() => "通关第 " + GlobalStageOf(MID_GATE_CHAPTER, MID_GATE_SUB0) + " 关后开启佣兵进阶";
    public static string MercBondLockHint() => "通关第 " + GlobalStageOf(MERC_BOND_CHAPTER, MERC_BOND_SUB0) + " 关后开启佣兵羁绊";

    public static string MercRecruitLockDesc() => "通关第 " + GlobalStageOf(MERC_RECRUIT_CHAPTER, MERC_RECRUIT_SUB0) + " 关后开启";
    public static string MercQueueLockDesc() => "完成新手引导开启";
    public static string MercIntelLockDesc() => "通关第 " + GlobalStageOf(MERC_SOCIAL_CHAPTER, MERC_SOCIAL_SUB0) + " 关开启";
    public static string MercBondLockDesc() => "通关第 " + GlobalStageOf(MERC_BOND_CHAPTER, MERC_BOND_SUB0) + " 关开启";

    // ────────────────────────────────────────────────────────────────
    // 通关结算「本关新开启」清单（2026-11-27 主人拍板：结算界面下方加一条框写开启的功能）
    // ────────────────────────────────────────────────────────────────

    /// <summary>
    /// 本关（普通难度首通）**新开启**的功能清单，多行文本；没有解锁任何东西 → null。
    /// 与上面门槛常量同源：改门槛时这里一起改，不许各写一份。
    /// 难度局不解锁功能。
    /// 🔴 隐藏入口一律不报：世界地图（冒险页图标整体隐藏）、城镇入口 SLG（主界面入口 EntryEnabled=false）；
    ///    支线岛按剧情提示，不列本清单。
    /// </summary>
    public static string NewlyUnlockedText(int chapter, int stageIndex0, int difficulty)
    {
        if (difficulty > 0) return null;
        if (chapter == 1)
        {
            switch (stageIndex0)
            {
                case DAILY_LOGIN_SUB0:          // 第 3 关：每日登录 · 宠物
                    return "每日登录 · 宠物";
                case SLIME_FARM_SUB0:           // 第 5 关：史莱姆农场 · 自动战斗
                    return "史莱姆农场 · 自动战斗";
                case MERC_RECRUIT_SUB0:         // 第 7 关：佣兵招募 · 佣兵羁绊
                    return "佣兵招募 · 佣兵羁绊";
                case REFINE_SUB0:               // 第 9 关：装备洗炼
                    return "装备洗炼";
                default:
                    return null;
            }
        }
        if (chapter == 2)
        {
            switch (stageIndex0)
            {
                case ARENA_UNLOCK_SUB0:         // 第 11 关：试炼场
                    return "试炼场";
                case MID_GATE_SUB0:             // 第 13 关：进阶升星 · 徽记副本
                    return "进阶升星 · 徽记副本";
                case MAIN_GATE_SUB0:            // 第 15 关：无限裂隙
                    return "无限裂隙";
                case DUNGEON_SUB0:              // 第 17 关：金币副本
                    return "金币副本";
                case DUNGEON_LATE_SUB0:         // 第 19 关：卷轴副本
                    return "卷轴副本";
                default:
                    return null;
            }
        }
        if (chapter == 3)
        {
            switch (stageIndex0)
            {
                case GIFT_GATE_SUB0:            // 第 21 关：礼物副本
                    return "礼物副本";
                case MERC_SOCIAL_SUB0:          // 第 23 关：佣兵情报
                    return "佣兵情报";
                case DEEP_SUB0:                 // 第 25 关：换职业
                    return "换职业";
                default:
                    return null;
            }
        }
        return null;
    }

    /// <summary>
    /// 【2026-12-22 主人拍板】胜利界面「下一关解锁什么 / 第几关解锁什么」预告文案。
    /// 从刚通关的 (chapter, stageIndex0) 往后按全局关序找第一处非空的解锁：
    /// · 落在紧邻的下一关 → "下一关解锁：XXX"；
    /// · 落在更后面的关 → "第 N 关解锁：XXX"（N = 全局关号 1~80）；
    /// · 后面再没有解锁 / 难度局 → null（不显示）。
    /// 改门槛只需改 <see cref="NewlyUnlockedText"/>，本预告自动跟着走，不另存一份表。
    /// </summary>
    public static string NextUnlockedPreviewText(int chapter, int stageIndex0, int difficulty = 0)
    {
        if (difficulty > 0) return null;
        int c0 = chapter < 1 ? 1 : chapter;
        int s0 = stageIndex0 < 0 ? 0 : stageIndex0;

        // 紧邻的下一关（章末打完 → 下一章第 1 关）
        int nextC = c0;
        int nextS = s0 + 1;
        if (nextS >= ActProgressionDefs.SubsPerGrandOf(c0))
        {
            nextC = c0 + 1;
            nextS = 0;
        }

        int actCount = ActProgressionDefs.ActCount;
        for (int c = c0; c <= actCount; c++)
        {
            int subs = ActProgressionDefs.SubsPerGrandOf(c);
            int from = c == c0 ? s0 + 1 : 0;
            for (int s = from; s < subs; s++)
            {
                string t = NewlyUnlockedText(c, s, 0);
                if (string.IsNullOrEmpty(t)) continue;
                if (c == nextC && s == nextS) return "下一关解锁：" + t;
                return "第 " + ActProgressionDefs.GlobalStageNumber(c, s) + " 关解锁：" + t;
            }
        }
        return null;
    }

    // ────────────────────────────────────────────────────────────────
    // 内部
    // ────────────────────────────────────────────────────────────────

    /// <summary>
    /// 【2026-11-28 主人拍板「失败了的话把新开功能那个框换成可提升战力的方式」】
    /// 战斗失败界面「提升战力」框的提升途径清单：按存档实际<b>已开放</b>的系统，挑出现在就能做的。
    /// 只留真实存在的四条线：天赋 / 佣兵升星 / 招募佣兵 / 解锁宠物；返回<b>短词组列表</b>（横向分列排版）。
    /// 与上面门槛判定同源；恒返回至少 1 条（天赋那条永远在）。
    /// </summary>
    public static System.Collections.Generic.List<string> PowerUpAdviceItems(SaveData data)
    {
        var items = new System.Collections.Generic.List<string>(4);
        // ① 天赋：有剩点 = 去加点，没剩点 = 去解锁新天赋
        items.Add(data != null && data.talentPoints > 0 ? "天赋加点" : "解锁天赋");
        // ② 佣兵升星：第 13 关随「进阶升星」一起开
        if (MercAscendOpen(data)) items.Add("佣兵升星");
        // ③ 招募新佣兵：第 7 关开
        if (MercRecruitOpen(data)) items.Add("招募佣兵");
        // ④ 宠物：通关第 3 关开放（与 PetFeatureGuide 同一判据），且确实还有没解锁的本体
        if (PetAdviceAvailable(data)) items.Add("解锁宠物");
        return items;
    }

    /// <summary>失败建议里「解锁强力宠物」是否该出现：宠物功能已开（通关第 3 关，与 PetFeatureGuide 同源）
    /// 且还有未解锁的本体（皮肤不计）。</summary>
    static bool PetAdviceAvailable(SaveData data)
    {
        if (data == null || !data.HasStageCleared(1, 2)) return false;
        var bodies = PetDefs.Bodies;
        if (bodies == null) return false;
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i] != null && !data.IsPetUnlocked(bodies[i].id)) return true;
        return false;
    }
}
