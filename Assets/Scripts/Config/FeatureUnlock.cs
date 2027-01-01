/// <summary>
/// 【2026-10-31 立；2026-11-27 / 12-13 / 12-15 / 12-20 多次重排；2026-12-27 主人拍板「洗炼放第 10 关 + 其他功能分散往后」】
/// 功能开启顺序 · **唯一出口**。
///
/// 起因（历史）：B2 关卡层落地后 HasClearedChapter(N) 语义从「打完 5 关」变成「打完 50 关」，
/// 所有挂在它上面的功能门槛集体后移，出现「标签能点、进本被拦」的假开门状态。
/// 故把所有门槛收成一处，业务代码不许再自己写 HasClearedChapter(N) 判功能开没开。
///
/// 关卡一律用**全局关号 1~80**（路线 B：8 章 × 每章 10 关）。
/// 【2026-12-27 定稿节奏】单关最多开 2 个功能、隔一关解锁一次，每个功能都有前置关卡；
/// 开启时另发一份「一次体验」试用包（真源 <see cref="FeatureTrialDefs"/>，幂等 + 老档补发）：
/// ├ 引导结束 → 佣兵队列 + 日常 / 周常任务
/// ├ 第 3 关 → 宠物（通关第 3 关开；结算独立弹窗列「宠物」，指路气泡另挂）
/// ├ 第 4 关（= 通关第 3 关）→ 每日登录（D1 送塔克，第 5 关数值墙前必须领了才打得过）
/// ├ 第 5 关 → 小白剧情入队 + 史莱姆农场 + 「自动」勾选
/// ├ 第 6 关 → 支线岛（按剧情提示，不占本清单）
/// ├ 第 8 关 → 佣兵招募 · 佣兵羁绊（没招募就没羁绊对象，同批开；首通另送一次免费三选一）
/// ├ 第 10 关 → 装备洗炼（打完第一章 Boss 拿好装备后开，配 1 次洗炼试用包）
/// ├ 第 12 关 → 试炼场
/// ├ 第 14 关 → 进阶升星 · 徽记副本（升阶 + 徽记配对）
/// ├ 第 16 关 → 无限裂隙
/// ├ 第 18 关 → 金币副本
/// ├ 第 20 关 → 卷轴副本 · 礼物副本
/// ├ 第 22 关 → 佣兵情报
/// └ 第 24 关 → 换职业（账号级深度，最末；「抽池第 4 格」已作废）
///
/// 老档天然兼容（判定实时推导 HasStageCleared，已通关关数不变，已解锁不回收）。
///
/// 🔴 本文件只做**判定**，不改存档、不碰 UI、不写文案以外的副作用。
/// 🔴 提示文案与判定同源：文案里的关号一律用 GlobalStageOf(常量) 算，不许再写死数字。
/// </summary>
public static class FeatureUnlock
{
    // ────────────────────────────────────────────────────────────────
    // 门槛常量（全局关号，改顺序 = 改这里，全链生效）
    // ────────────────────────────────────────────────────────────────

    /// <summary>佣兵招募：全局第 8 关（第 1 章节下标 0 基 7）。2026-12-13 主人拍板「招募放第 8 关」。</summary>
    public const int MERC_RECRUIT_CHAPTER = 1;
    public const int MERC_RECRUIT_SUB0 = 7;

    /// <summary>装备洗炼：全局第 10 关（第 1 章下标 0 基 9 = 打完第一章 Boss）。
    /// 【2026-12-27 主人拍板】「可以在第一章以后，玩家打完第一章获得一件好的装备后再开启」——
    /// 通关第 10 关解锁；开启时发 1 次洗炼的试用包（洗练石 + 金币，见 <see cref="FeatureTrialDefs"/>）。</summary>
    public const int REFINE_CHAPTER = 1;
    public const int REFINE_SUB0 = 9;

    /// <summary>
    /// 每日登录：全局第 4 关开启 = 通关第 3 关（第 1 章下标 0 基 2）。
    /// 【2026-12-13 主人拍板】「第 4 关开启每日登录功能，让玩家能领取塔克；如果没有领取，大概率打不过」——
    /// 第 5 关起是数值墙，塔克（D1 稀有剑盾）是玩家能拿到的最硬前排，所以登录入口必须卡在第 4 关前放出来。
    /// </summary>
    public const int DAILY_LOGIN_CHAPTER = 1;
    public const int DAILY_LOGIN_SUB0 = 2;

    /// <summary>试炼场：全局第 12 关（第 2 章下标 0 基 1）。【2026-12-27 主人拍板】第 10 关让位给装备洗炼，
    /// 试炼场后移到第 12 关（隔一关解锁一次，单关最多 2 个功能）。</summary>
    public const int ARENA_UNLOCK_CHAPTER = 2;
    public const int ARENA_UNLOCK_SUB0 = 1;

    /// <summary>史莱姆农场（金币抽奖 / 诱饵经营）：全局第 5 关 = 第 1 章下标 0 基 4。
    /// 【2026-12-23 主人拍板「史莱姆农场不是后面才开吗，怎么引导完就有了」】
    /// 与第 5 关小白剧情入队同关开放，入口未达标整颗隐藏。</summary>
    public const int SLIME_FARM_CHAPTER = 1;
    public const int SLIME_FARM_SUB0 = 4;

    /// <summary>「自动」勾选（自动打怪 + 自动放技能 + 自动行走）：**通关**全局第 5 关（第 1 章下标 0 基 4）。
    /// 【2026-12-24 主人拍板】「当第5关通关以后勾选自动后可以自动打怪 自动放技能 自动行走」——
    /// 是通关第 5 关（<c>HasStageCleared(1,4)</c>），不是进入第 5 关。</summary>
    public const int AUTO_BATTLE_CHAPTER = 1;
    public const int AUTO_BATTLE_SUB0 = 4;

    /// <summary>早档：通关第 6 关（第 1 章节下标 0 基 5）—— 现只有支线岛（按剧情提示）。</summary>
    public const int EARLY_GATE_SUB0 = 5;

    /// <summary>中档：通关第 14 关（第 2 章下标 0 基 3）—— 进阶升星 + 徽记副本（配对）。
    /// 【2026-12-27 主人拍板】原第 10 关 → 第 14 关（第 10 关给装备洗炼，节奏隔一关一解锁）。</summary>
    public const int MID_GATE_CHAPTER = 2;
    public const int MID_GATE_SUB0 = 3;

    /// <summary>活动副本档（金币副本）：全局第 18 关 = 第 2 章下标 0 基 7 —— 金币副本。
    /// 【2026-12-27 主人拍板】原 16 关三本同开 → 拆两批：金币本 18 关、卷轴+礼物 20 关（单关≤2 个功能）。</summary>
    public const int DUNGEON_CHAPTER = 2;
    public const int DUNGEON_SUB0 = 7;

    /// <summary>活动副本后档（卷轴副本 + 礼物副本）：全局第 20 关 = 第 2 章下标 0 基 9。</summary>
    public const int DUNGEON_LATE_CHAPTER = 2;
    public const int DUNGEON_LATE_SUB0 = 9;

    /// <summary>佣兵社交档（情报）：全局第 22 关 = 第 3 章下标 0 基 1 —— 佣兵情报（靠后）。
    /// 【2026-12-27 主人拍板】原 18 关 → 第 22 关（随整体节奏后移）。</summary>
    public const int MERC_SOCIAL_CHAPTER = 3;
    public const int MERC_SOCIAL_SUB0 = 1;

    /// <summary>佣兵羁绊：全局第 8 关 = 第 1 章节下标 0 基 7 —— 随招募同批开启（没招募就没羁绊对象）。</summary>
    public const int MERC_BOND_CHAPTER = 1;
    public const int MERC_BOND_SUB0 = 7;

    /// <summary>账号级深度档：全局第 24 关 = 第 3 章下标 0 基 3 —— 换职业（抽池第 4 格已作废，队列恒 3 固定）。
    /// 【2026-12-27 主人拍板】原 20 关 → 第 24 关；判定真源在 TalentSystem.CHANGE_JOB_* 常量（同值）。</summary>
    public const int DEEP_CHAPTER = 3;
    public const int DEEP_SUB0 = 3;

    /// <summary>主档：全局第 16 关 = 第 2 章下标 0 基 5 —— 无限裂隙。
    /// 【2026-12-27 主人拍板】原 14 关 → 第 16 关（随整体节奏后移）。</summary>
    public const int MAIN_GATE_CHAPTER = 2;
    public const int MAIN_GATE_SUB0 = 5;
    public const int MAIN_GATE_GRAND = 1;  // 退役兼容常量，判定走 MAIN_GATE_CHAPTER/SUB0

    // 旧常量保留兼容（外部若有引用不断链）；判定一律走上面各档，不再读这些值。
    public const int RIFT_GRAND_GATE = MAIN_GATE_GRAND;
    public const int WORLD_MAP_GRAND_GATE = MAIN_GATE_GRAND;
    public const int SIDE_ISLAND_GRAND_GATE = MAIN_GATE_GRAND;
    public const int GOLD_DUNGEON_CHAPTER_GATE = 1;
    public const int BADGE_DUNGEON_CHAPTER_GATE = 1;
    public const int SCROLL_DUNGEON_CHAPTER_GATE = 1;
    public const int GIFT_DUNGEON_CHAPTER_GATE = 1;
    public const int MERC_RECRUIT_GRAND_GATE = 1;         // 退役兼容常量
    public const int MERC_INTEL_CHAPTER_GATE = 1;         // 退役兼容常量，判定见 MercIntelOpen
    public const int MERC_ASCEND_CHAPTER_GATE = 1;        // 退役兼容常量，判定见 MercAscendOpen
    public const int MERC_BOND_CHAPTER_GATE = 1;          // 退役兼容常量，判定见 MercBondOpen

    // ────────────────────────────────────────────────────────────────
    // 判定（业务代码只调这些）
    // ────────────────────────────────────────────────────────────────

    /// <summary>早档：通关第 6 关。</summary>
    static bool EarlyGate(SaveData data)
        => data != null && data.HasStageCleared(1, EARLY_GATE_SUB0);

    /// <summary>中档：通关第 14 关（进阶升星 + 徽记副本）。</summary>
    static bool MidGate(SaveData data)
        => data != null && data.HasStageCleared(MID_GATE_CHAPTER, MID_GATE_SUB0);

    /// <summary>活动副本档（金币副本）：通关第 18 关。</summary>
    static bool DungeonGate(SaveData data)
        => data != null && data.HasStageCleared(DUNGEON_CHAPTER, DUNGEON_SUB0);

    /// <summary>活动副本后档（卷轴副本 + 礼物副本）：通关第 20 关。</summary>
    static bool DungeonLateGate(SaveData data)
        => data != null && data.HasStageCleared(DUNGEON_LATE_CHAPTER, DUNGEON_LATE_SUB0);

    /// <summary>佣兵社交档（情报）：通关第 22 关（情报）。</summary>
    static bool MercSocialGate(SaveData data)
        => data != null && data.HasStageCleared(MERC_SOCIAL_CHAPTER, MERC_SOCIAL_SUB0);

    /// <summary>装备洗炼：通关第 10 关（第 1 章 Boss）解锁；开启时由 FeatureTrialDefs 发 1 次洗炼试用包。</summary>
    public static bool RefineOpen(SaveData data)
        => data != null && data.HasStageCleared(REFINE_CHAPTER, REFINE_SUB0);

    // 注：账号级深度档（第 24 关 = 换职业；抽池第 4 格已作废）的真源分别在
    // SaveData.DrawPoolSlots 与 TalentSystem.CanChangeJobByProgress 各自判 HasStageCleared(DEEP_CHAPTER, DEEP_SUB0)，
    // 本文件只提供常量与「新开启」文案，不放判定（避免 SaveData 反向依赖本类）。

    /// <summary>主档：全局第 16 关 = 第 2 章下标 0 基 5。无限裂隙。2026-12-27 主人拍板随整体节奏后移。</summary>
    static bool MainGate(SaveData data)
        => data != null && data.HasStageCleared(MAIN_GATE_CHAPTER, MAIN_GATE_SUB0);

    /// <summary>无限裂隙是否开放（标签可切 + 可进本，两者必须同源，否则就是假开门）。</summary>
    public static bool RiftOpen(SaveData data) => MainGate(data);

    /// <summary>竞技场（试炼场）：第 12 关（2026-12-27 随整体节奏后移，原第 10 关让位给装备洗炼）。</summary>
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
    /// 徽记 = 第 14 关（随升阶），金币 = 第 18 关，卷轴 / 礼物 = 第 20 关（2026-12-27 拆两批）。</summary>
    public static bool DungeonOpen(SaveData data, ActivityDungeonKind kind)
    {
        switch (kind)
        {
            case ActivityDungeonKind.Badge:
                return MidGate(data);
            case ActivityDungeonKind.Gold:
                return DungeonGate(data);
            case ActivityDungeonKind.Scroll:
            case ActivityDungeonKind.Gift:
            default:
                return DungeonLateGate(data);
        }
    }

    /// <summary>活动副本标签页是否可切：任一副本已解锁即可（否则切进去是一片空白横条）。</summary>
    public static bool AnyDungeonOpen(SaveData data)
        => DungeonOpen(data, ActivityDungeonKind.Gold)
        || DungeonOpen(data, ActivityDungeonKind.Badge)
        || DungeonOpen(data, ActivityDungeonKind.Scroll)
        || DungeonOpen(data, ActivityDungeonKind.Gift);

    // ── 佣兵功能（判定）────────────────────────────────────────────

    /// <summary>【2026-12-15】佣兵队列 + 日常任务同批：新手引导结束即开；
    /// 此时队列可能还是空的（第一位佣兵第 5 关剧情给、塔克第 4 关登录领、第 8 关免费三选一补位）。</summary>
    public static bool MercQueueOpen(SaveData data) => data != null && data.tutorialDone;

    /// <summary>佣兵招募（三选一）：第 8 关（2026-12-13 主人拍板「招募放第 8 关」）；
    /// 首通该关另送一次免费三选一（SaveData.pendingFreeMercRecruit），玩家必须挑一位才关窗。</summary>
    public static bool MercRecruitOpen(SaveData data)
        => data != null && data.HasStageCleared(MERC_RECRUIT_CHAPTER, MERC_RECRUIT_SUB0);

    /// <summary>佣兵情报（每日答题）：第 22 关（靠后）。</summary>
    public static bool MercIntelOpen(SaveData data) => MercSocialGate(data);

    /// <summary>进阶 / 升星：第 14 关（与徽记副本同批）。</summary>
    public static bool MercAscendOpen(SaveData data) => MidGate(data);

    /// <summary>佣兵羁绊 / 酒馆闲话：第 8 关（随招募同批开启；闲话是输入，羁绊是出口）。</summary>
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
    /// <summary>活动标签页锁定提示：标签页判据是 AnyDungeonOpen，最早开的是徽记副本（第 14 关随升阶），
    /// 故这里写第 14 关，不是金币/卷轴/礼物的第 18/20 关。单个副本的下标仍走 <see cref="DungeonLockHint"/>。</summary>
    public static string ActivityTabLockHint() => "通关第 " + GlobalStageOf(MID_GATE_CHAPTER, MID_GATE_SUB0) + " 关后开启活动副本";

    public static string DungeonLockHint(ActivityDungeonKind kind)
    {
        int stage;
        switch (kind)
        {
            case ActivityDungeonKind.Badge: stage = GlobalStageOf(MID_GATE_CHAPTER, MID_GATE_SUB0); break;
            case ActivityDungeonKind.Gold: stage = GlobalStageOf(DUNGEON_CHAPTER, DUNGEON_SUB0); break;
            default: stage = GlobalStageOf(DUNGEON_LATE_CHAPTER, DUNGEON_LATE_SUB0); break;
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
    /// 【2026-11-27 主人拍板】与上面门槛常量同源：改门槛时这里一起改，不许各写一份。
    /// 门槛跨到第二章，故本章普通难度都判（不再只 chapter==1）；难度局不解锁功能。
    /// 🔴 隐藏入口一律不报：世界地图（冒险页图标整体隐藏）、城镇入口 SLG（主界面入口 EntryEnabled=false）——
    ///    报了玩家也点不进去。支线岛/宠物按剧情提示，不列本清单。
    /// 【2026-12-15 重排】宠物已回到通关第 3 关开放：【2026-12-15 主人拍板「所有的功能开启都是单独的这个界面加文字」】
    /// 宠物也列本清单（独立弹窗显示「宠物」），指路气泡仍由 PetFeatureGuide 另挂、锚确定按钮不重叠；
    /// 第 5 关通关开启「史莱姆农场 · 自动战斗」（2026-12-23 / 2026-12-24 主人拍板）。
    /// </summary>
    public static string NewlyUnlockedText(int chapter, int stageIndex0, int difficulty)
    {
        if (difficulty > 0) return null;
        if (chapter == 1)
        {
            switch (stageIndex0)
            {
                case 2:                         // 全局第 3 关：每日登录 + 宠物（每日登录 = 通关第 3 关开启，与 DAILY_LOGIN_SUB0 同源；宠物营救剧情同关开；引导气泡另挂）
                    return "每日登录 · 宠物";
                case SLIME_FARM_SUB0:           // 全局第 5 关：史莱姆农场 + 自动战斗勾选（2026-12-24）
                    return "史莱姆农场 · 自动战斗";
                case MERC_RECRUIT_SUB0:         // 全局第 8 关（2026-12-27 主人拍板文案：佣兵招募 · 佣兵羁绊）
                    return "佣兵招募 · 佣兵羁绊";
                case REFINE_SUB0:               // 全局第 10 关：装备洗炼（2026-12-27 主人拍板）
                    return "装备洗炼";
                default:
                    return null;
            }
        }
        if (chapter == 2)
        {
            switch (stageIndex0)
            {
                case ARENA_UNLOCK_SUB0:           // 全局第 12 关：试炼场（原第 10 关让位给洗炼）
                    return "试炼场";
                case MID_GATE_SUB0:               // 全局第 14 关：进阶升星 + 徽记副本
                    return "进阶升星 · 徽记副本";
                case MAIN_GATE_SUB0:              // 全局第 16 关：无限裂隙
                    return "无限裂隙";
                case DUNGEON_SUB0:                // 全局第 18 关：金币副本
                    return "金币副本";
                case DUNGEON_LATE_SUB0:           // 全局第 20 关：卷轴副本 + 礼物副本
                    return "卷轴副本 · 礼物副本";
                default:
                    return null;
            }
        }
        if (chapter == 3)
        {
            switch (stageIndex0)
            {
                case MERC_SOCIAL_SUB0:            // 全局第 22 关：佣兵情报
                    return "佣兵情报";
                case DEEP_SUB0:                   // 全局第 24 关：换职业（抽池第 4 格已作废）
                    return "换职业";
                default:
                    return null;
            }
        }
        return null;
    }

    /// <summary>
    /// 【2026-12-22 主人拍板】胜利界面「下一关解锁什么 / 第几关解锁什么」预告文案。
    /// 从刚通关的 (chapter, stageIndex0) 往后按全局关序（章 × 10 关，与 <see cref="NewlyUnlockedText"/> 同源）
    /// 找第一处非空的解锁：
    /// · 落在紧邻的下一关（含章末 → 下一章第 1 关）→ "下一关解锁：XXX"；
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
    /// 【2026-11-28 主人纠正「没有强化装备」】只留真实存在的四条线：天赋 / 佣兵升星 / 招募佣兵 / 解锁宠物。
    /// 【2026-11-28 主人「分成4列 有几种就分几列」】改成返回<b>短词组列表</b>（每条 4 字，横向分列排版），
    /// 不再返回带换行的长句；调用方按 Count 分列。
    /// 与上面门槛判定同源（不各写一份）；恒返回至少 1 条（天赋那条永远在）。
    /// </summary>
    public static System.Collections.Generic.List<string> PowerUpAdviceItems(SaveData data)
    {
        var items = new System.Collections.Generic.List<string>(4);
        // ① 天赋：有剩点 = 去加点，没剩点 = 去解锁新天赋
        items.Add(data != null && data.talentPoints > 0 ? "天赋加点" : "解锁天赋");
        // ② 佣兵升星：第 14 关随「进阶升星」一起开
        if (MercAscendOpen(data)) items.Add("佣兵升星");
        // ③ 招募新佣兵：第 8 关开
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

    /// <summary>第 1 篇已通关大关数是否 ≥ 门槛。路线 B 每章 1 座大关 = 10 关，
    /// 故 GrandCleared(data,1) = 第一章通关 = 全局第 10 关。
    /// 🔴 一律从 clearedStages 实时推导，不读 grandProgress 缓存（缓存可能脏导致提前解锁）。</summary>
    static bool GrandCleared(SaveData data, int grandGate)
        => data != null && data.DerivedGrandProgressFromClearedStages(1) >= grandGate;
}
