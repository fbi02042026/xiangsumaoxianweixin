/// <summary>
/// 战斗模式标识。<b>模式身份的唯一真源</b>——不得再用中文标签解析（如"活动"）
/// 或魔数（如 mode == 4）来反推这是哪种玩法。
///
/// <para>为什么要有这个枚举：</para>
/// 目前「金币本」是靠 <c>IsGoldDungeon</c> 一个 bool 表达的，而这个 bool 散落在
/// BattleManager（建关 / 关卡任务 / 结算 / 通关流程）、ChapterManager、Monster、
/// BattleStateSaver 共 8 处。以后每加一种玩法（无限关卡 / 世界boss / PVP），
/// 就要在同样这 8 处各加一个分支和又一个 bool —— 这正是「改一处牵连另一处出错」的来源。
///
/// <para>以后加玩法只需三步（核心一行不动）：</para>
/// 1. 本枚举加一个成员；
/// 2. 新建一个 <see cref="BattleMode"/> 子类，把它这一套差异写在自己类里；
/// 3. 在 <see cref="BattleModes"/> 注册表挂上去。
/// </summary>
public enum BattleModeId
{
    /// <summary>占位：该入口尚未实现玩法（UI 上显示"即将开放"）。</summary>
    None = 0,

    /// <summary>主线冒险：正常章节推进，掉装备。</summary>
    Normal,

    /// <summary>金币副本：单场战斗，只掉金币，不推进主线。</summary>
    GoldDungeon,

    /// <summary>
    /// 新手引导：不走 UI 入口，由 <c>StoryProgress.ShouldStartTutorialBattle()</c> 触发。
    /// 特例旗标集中在 <see cref="TutorialRules.Tutorial"/>。
    /// </summary>
    Tutorial,

    /// <summary>
    /// 无限关卡（冒险界面按钮「迷宫探索」，下标 2）。
    /// 2026-09-27 主人定位：这条路就是无限关卡。玩法还没做，先立位置、锁住入口。
    /// </summary>
    Endless,

    /// <summary>
    /// 世界 BOSS（冒险界面按钮「BOSS挑战」，下标 3）。
    /// 2026-09-27 主人定位：这条路就是世界 boss。玩法还没做，先立位置、锁住入口。
    /// </summary>
    WorldBoss,

    /// <summary>
    /// 徽记副本（2026-10-23 主人拍板「活动副本一拆二」）：
    /// 通关只掉随机职业徽记，不占冒险界面按钮位（SlotTable 不加位），
    /// 入口走 <c>AdventureUI.EnterBadgeDungeon()</c>（本期 UI 不开放）。
    /// </summary>
    BadgeDungeon,

    /// <summary>
    /// 卷轴副本（2026-10-24 主人拍板「第三章通关开启 · 每周五 · 每次15体力 · 每日2次」）：
    /// 单场 Elite 战斗，通关只掉招募卷轴（发放走 <c>MercGrowInventory.GrantScrollDungeonDrops</c>），
    /// 不推进主线。不占 SlotTable 位，入口 = 冒险页活动列表「卷轴」横条（prefab 已摆，文案「招募卷轴每周五开启」）。
    /// </summary>
    ScrollDungeon,

    /// <summary>
    /// 礼物副本（2026-10-26 主人拍板「新加一个掉落礼物的活动副本周六开启」）：
    /// 单场 Elite 战斗，通关只掉好感礼物（发放走 <c>MercGrowInventory.GrantGiftDungeonDrops</c>），
    /// 不推进主线。不占 SlotTable 位，入口 = 冒险页活动列表「礼物」横条（代码克隆卷轴条生成，文案「好感礼物每周六开启」）。
    /// </summary>
    GiftDungeon,

    /// <summary>
    /// 支线岛（2026-10-23 合并方案）：单 Boss 特殊关，10 体力/次，产出 = 固定局外金币 + 天赋石 + 装备。
    /// 不占冒险界面按钮位，入口 = 冒险页支线岛点击（AdventureUI.BranchIslands）。
    /// </summary>
    SideIsland,

    /// <summary>
    /// 终章追查关（2026-10-23 主人拍板「最后一关后剧情二选一，选完再出几关进完整剧情」）：
    /// 选「追查真相」后解锁的 2 个旁挂剧情关（FinaleDefs），打完接完整揭底演出。
    /// 不占冒险界面按钮位，入口 = 冒险页追查入口（解锁后出现）。
    /// </summary>
    Finale,

    /// <summary>
    /// 羁绊副本（2026-10-20 主人拍板「照礼物副本框架」）：好感满的佣兵专属单场 Elite 关；
    /// 该佣兵强制进玩家队伍，难度固定（不开放选择，≈5~7 章强度），一次性通关后该佣兵全属性永久 ×1.5 + 奖励钻石。
    /// 不推进主线、不掉落。入口 = 好感界面「羁绊地图」按钮（MercFavorUI.OnBondClicked 置 PendingBondDungeon）。
    /// </summary>
    BondDungeon,

    /// <summary>
    /// 竞技场挑战（2026-10-30 主人拍板「竞技场真战斗」）：单场战斗，胜负=真实战斗（掷骰/保底/熔断停用），
    /// 敌方 = 机器人佣兵镜像小队（ArenaEnemySpawner 生成，替代常规怪波）；
    /// 打赢换位+积分（无金币），打输掉分不掉名（无复活）。入口 = 竞技场弹窗「对战」（ArenaPopupUI 置 PendingArenaRowIdx）。
    /// </summary>
    Arena,

    /// <summary>
    /// 冒险执照考核（2026-12-11 主人拍板「执照不再由等级自动给，改为挑战考官考出来」）：
    /// 单场考核战，考官 = 该档指定佣兵镜像（人形 KindMerc）或该章 Boss（怪物 KindBoss），
    /// 难度锚 = 该档 Chapter（LicenceDefs 表）。通关 = 执照升档 + 一次性首通奖励（F~S 定稿表）。
    /// 入口 = 角色页「执照」→ LicenceUI「考核」（置 PendingLicenceExam）。
    /// </summary>
    LicenceExam
}
