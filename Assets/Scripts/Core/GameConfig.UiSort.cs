/// <summary>
/// GameConfig 的 UI Canvas sortingOrder 分层表（2026-12-29 从 GameConfig.Combat.cs 纯位移拆出，数值与注释一字未改）。
/// </summary>
public static partial class GameConfig
{
    /// <summary>UI Canvas sortingOrder 分层（Screen Space - Camera 统一用此表）。</summary>
    public static class UiSort
    {
        public const int TownPage = 5;
        public const int TownBootstrap = 100;
        public const int TownVeil = 200;
        /// <summary>
        /// 【2026-10-19 主人报：第 2 章剧情被进关抽奖面板 4 个按钮盖住且点不动 → timeScale=0 全场定格，只能退出重进】
        /// 【2026-10-20 主人拍板「剧情永远置顶」：1500 实测仍被技能槽（当时 955，2026-12-13 起为 135）挡 —— 不纠结同层 order，
        /// 直接挪进全项目最高 sorting layer「Effects」+ order 13000（高于 FullscreenFx 12000），
        /// 整层压过 Default 层的一切（战斗 HUD/技能槽/抽奖面板/Toast/Loading 全在 Default）。
        /// 配套：剧情期间战斗底部技能槽由 StoryDirector 隐藏、收窗还原。】
        /// </summary>
        public const int StoryDialogue = 13000;
        /// <summary>全项目最高 sorting layer（TagManager 顺序：Default &lt; Background &lt; Ground &lt; Monster &lt; Player &lt; Effects）。剧情窗专用。</summary>
        public const string TopLayer = "Effects";
        /// <summary>Unity 默认 sorting layer：战斗人物气泡降层用（2026-11-24）。</summary>
        public const string DefaultLayer = "Default";
        public const int StoryNaming = 560;
        /// <summary>
        /// 软引导（TutorialHintUI）：【2026-12-13】600 → BattlePopup + 2（=302）。
        /// 口径：引导必须压在<b>战斗 HUD 最高者</b>之上 —— 技能栏嵌套 Canvas 为盖住抽奖面板，
        /// 固定抬到 max(父链+1, BattlePopup+1) = <b>301</b>（实测日志「SkillBar 嵌套 Canvas 已抬到 301」），
        /// 所以引导取 302 才能稳定压过技能栏（2026-12-13 主人报「引导框被技能栏挡住了」）。
        /// 代价：302 略高于抽奖面板(300)，面板打开时引导浮在面板之上（题目本来就是「引导要看得见」）；
        /// 仍低于替换确认(305) 起的各弹窗与结算(365)，后面这批弹窗照旧压住引导。
        /// </summary>
        public const int TutorialHint = BattlePopup + 2;
        /// <summary>战斗人物头顶气泡（BattleHeadTalkUI）：2026-11-24 主人拍板「不要比佣兵信息等弹窗层级高」，
        /// 从 Effects/13001 降到 Default/260 —— 【2026-12-13】战斗段整体下移到 130~375：旧值 899 反而高于结算 365，
        /// 与「弹窗压住气泡」关系反转，故随段压到 BattlePopup(300) 之下；弹窗开着时由弹窗压住气泡。</summary>
        public const int BattleHeadTalk = 260;
        public const int TownPopup = 900;
        /// 通用「获得奖励」弹窗：必须高于 TownPopup(900)——否则与每日登录界面同为 900 时排序不定、会被盖住；低于 BattlePopup(300) 与 Toast(11000)。
        public const int RewardPopup = 905;
        /// <summary>
        /// 【2026-10-19 主人报：设置弹窗点「清除数据」后确认框看得见点不动】
        /// 通用确认弹窗（清除数据 / 体力领取等，StaminaConfirmPopup）：必须严格高于 TownPopup(900) 与 RewardPopup(905)——
        /// 从设置弹窗（同为 900）里打开时排序不定，点击射线被设置弹窗全屏 Dim 吃掉；低于 BattlePopup(300)。
        /// </summary>
        public const int TownConfirm = 910;
        /// <summary>
        /// 图鉴 / 怪物·佣兵信息框（CodexInfoPopupUI）：从冒险日志面板(900)、里程商店(900)点开，
        /// 必须高于 900 否则被日志面板整片压住；同时兼作任务详情框与商店商品信息框。
        /// 【2026-12-13】原借用 BattleLegacyChoose(960)，战斗段下移到 130~375 后会掉到 900 之下 → 独立为城镇段 915。
        /// </summary>
        public const int TownCodexPopup = TownPopup + 15;
        /// <summary>
        /// 转职确认窗（PlayerJobSelectUI 内的通用确认弹窗）：转职弹窗本体是 <see cref="TownConfirm"/>(910)，
        /// 同层 910 排序不定、确认窗的全屏 Dim 会吃掉转职弹窗的点击射线 → 必须严格高于 910。
        /// 【2026-12-13】原借用 BattlePopup(920)，战斗段下移后确认窗会掉到 300 被转职弹窗压住 → 独立为城镇段 920。
        /// </summary>
        public const int TownJobConfirm = TownPopup + 20;
        /// <summary>
        /// 从城镇弹窗（如史莱姆农场 TownPopup=900）点「!」打开的抽奖概率公示弹窗（复用 DraftOddsPopup 预制体）：
        /// 必须严格高于 TownJobConfirm(920)，否则被农场弹窗整片压住 / 点击射线被全屏 Dim 吃掉；低于 Toast(11000)。
        /// 仅农场调用 <see cref="UI.DraftOddsPopupUI.ToggleWith"/> 传入本层；局内 / 酒馆公示仍走默认 DraftOddsPopup(310)。
        /// </summary>
        public const int TownOddsPopup = TownPopup + 25;
        /// <summary>
        /// 战斗关卡图（BattleStageMapUI / 石墩地图，当前流程 dormant）：
        /// 【2026-12-13 战斗段下移】880 → 250，压过 HUD(130)/击败字(135)，低于抽奖面板(300)。
        /// ⚠ 与旧值相比有一处关系变更：原 880 低于 HUD(950)，现 250 高于 HUD(130) —— 关卡图是全屏选择界面，盖住 HUD 合理，实机验收确认。
        /// </summary>
        public const int BattleStageMap = 250;
        /// <summary>进关抽奖面板 / 老虎机（BattleEntryDraftPanel / SlotMachineUI）：【2026-12-13】920 → 300。战斗弹窗段之首，须盖住 HUD(130) 与击败字(135)。</summary>
        public const int BattlePopup = 300;
        /// <summary>
        /// 【2026-11-11 主人拍板「一进战斗的半透剧情提示」】战斗开场氛围横幅（BattleAmbienceBanner）：
        /// 半透遮罩 + 本章铺垫句，须盖住战斗 HUD(130) 与抽奖面板(300)，仍低于剧情窗(13000)——
        /// 横幅播完才弹战前剧情窗，两层不重叠出现。取 315：弹窗段之内、EquipReplaceConfirm(305) 之上。
        /// </summary>
        public const int BattleAmbience = 315;
        /// <summary>
        /// 【2026-11-20 主人拍板「黑夜不能压面板，面板要独立」】昼夜径向暗图专用层：
        /// 只压场景（map 10 / 单位 15 / 特效 <=82），停在底部面板(100)之下 → 头像、抽奖按钮、装备栏夜战不被压暗。
        /// 面板独立靠的是暗图让路；不再抬面板 Canvas 去躲暗图（两条嵌套 Canvas 同为 935 会排序冲突、吞掉头像与抽奖内容）。
        /// 【2026-12-13 现状】战斗段整体下移到 130~375 后，本层仍为 90：依旧压在场景/单位/特效之上、
        /// 在 HUD(130) 与全部战斗面板(300+)之下，「暗图不压面板」的既有关系不变 —— 值 90 不动。
        /// </summary>
        public const int BattleNightVignette = 90;
        /// <summary>
        /// 【2026-10-20 主人报「技能槽怎么又跑到前面来了」】恢复关「生命恢复」弹窗。
        /// 技槽嵌套 Canvas 固定抬在 BattlePopup 之上（=301），弹窗用 300 会被技槽穿到前面；
        /// 且恢复关已改为在关卡界面上直接弹（不进战斗），须同时盖住关卡图(250)与老虎机(900)。
        /// 取 320：高于技槽(301)与 EquipReplaceConfirm(305)，仍属弹窗段。
        /// </summary>
        public const int RestStagePopup = 320;
        /// <summary>
        /// 【2026-10-06 主人拍板】替换装备确认弹窗（Resources/Prefabs/Battle/EquipReplaceConfirmPopup）。
        /// 必须高于 <see cref="BattlePopup"/>（抽奖面板那一层 300），否则宣布白拿的弹窗会被压在面板下面看不见。【2026-12-13】925 → 305。
        /// </summary>
        public const int EquipReplaceConfirm = 305;
        /// <summary>
        /// 【2026-10-11】抽奖概率公示弹窗（Resources/Prefabs/Battle/DraftOddsPopup）。
        /// 从抽奖面板（BattlePopup 300）上的「!」按钮打开 → 必须高于 300，否则被面板压住看不见。【2026-12-13】926 → 310。
        /// </summary>
        public const int DraftOddsPopup = 310;
        /// <summary>佣兵遗物池弹窗：【2026-12-13】940 → 325（战斗弹窗段内，层级关系不变）。</summary>
        public const int BattleLegacyPool = 325;
        /// <summary>
        /// 战斗血条 / HUD 底栏（BattleSideHud、CharacterBar 等派生层之锚）：【2026-12-13 战斗 UI 整段下移】950 → 130。
        /// 战斗段现为 130~375：高于场景/单位/特效（≤90），低于城镇(900~996)与全局段(10000+)。
        /// </summary>
        public const int BattleHud = 130;
        /// <summary>
        /// 【2026-12-13】右上角「击败 ×N」字（BattleSideHud）：= BattleHud+5 = 135，
        /// 压过血条(130)与头像栏(131)，低于抽奖面板(300) —— 弹窗打开时照旧被面板压住。
        /// </summary>
        public const int BattleSideHudOrder = BattleHud + 5;
        /// <summary>
        /// 【2026-12-13】技能释放通知条（SkillCastNotifyController 的 SkillUI / SkillUI1）：= BattleHud+5 = 135，
        /// 压过血条(130)与头像栏(131)，低于抽奖面板(300) —— 与原击败字同层，硬编码 955 收敛到此。
        /// </summary>
        public const int SkillNotifyOrder = BattleHud + 5;
        /// <summary>
        /// 进关抽奖面板 / 老虎机（BattleEntryDraftPanel / SlotMachineUI）：2026-10-15 改摄像机模式后，
        /// 层级须高于 <see cref="BattleHud"/>(130) 才盖得住 HUD（2026-09-30 主人实测「看不见抽奖按钮」），
        /// 低于 BattleMilestone(340)。常量名沿用旧面板 SlotOfferUI（2026-10-17 已删）。【2026-12-13】965 → 335。
        /// </summary>
        public const int SlotOffer = 335;
        /// <summary>战斗遗物三选一（BattleLegacyChoosePopup）：【2026-12-13】960 → 330。</summary>
        public const int BattleLegacyChoose = 330;
        /// <summary>战斗里程碑播报（BattleMilestonePopup）：【2026-12-13】970 → 340。</summary>
        public const int BattleMilestone = 340;
        /// <summary>
        /// 【2026-12-02 · B2e】羁绊说明弹窗（BondInfoPopupUI）：从战斗 HUD(130) 的羁绊槽点开，
        /// 须盖住 HUD 与抽奖面板(335)，低于撤离确认(350) / 结算(365)。【2026-12-13】975 → 345。
        /// </summary>
        public const int BondInfoPopup = 345;
        /// <summary>
        /// 【2026-12-13 主人拍板】羁绊达成弹窗（BondAchievePopupUI）：队列凑成配方瞬间全屏播报，
        /// 须盖过战斗 HUD(130) / 撤离确认(350) / 战斗结果(355) / 结算(365)，低于升级弹窗(996)与 Toast(11000)。
        /// 【2026-12-13 战斗段下移】992 → 370。
        /// </summary>
        public const int BondAchieve = 370;
        /// <summary>战斗撤离确认弹窗（BattleEvacuateConfirmPopup）：【2026-12-13】980 → 350。</summary>
        public const int BattleEvacuate = 350;
        /// <summary>
        /// 【2026-10-24 主人拍板】战斗结果界面（预制体 Resources/Prefabs/Battle/战斗结果，BattleResultScreen 驱动）：
        /// 胜利/失败大图 + 特效，战斗结束先播它再进各自结算。高于 BattleHud(130)/BattleEvacuate(350)，
        /// 低于 BattleSettlement(365)（播完即毁，不与结算面板叠）。【2026-12-13 战斗段下移】985 → 355。
        /// ⚠ 与预制体粒子 Sorting Order 耦合：画布=355 →「界面下」粒子 354、「界面上」粒子 356（随本次改造同步）。
        /// </summary>
        public const int BattleResult = 355;
        /// <summary>
        /// 【2026-12-15 主人拍板「新功能开启是单独的界面」】新功能开启独立弹窗（FeatureUnlockPopupUI）：
        /// 独立 Canvas，盖过战斗结果(355)与其界面粒子(356)。
        /// 【2026-12-28 主人「新功能开启界面是单独的界面，不要在获得奖励弹窗下面」】
        /// 抬到 BattleSettlement(365) 之上（=367），以半透明暗幕 + 居中横幅作为独立弹窗盖在结算/奖励页之上；
        /// 低于「佣兵入队」横幅(375)/升级窗(996)/Toast(11000)。
        /// </summary>
        public const int FeatureUnlockPopup = BattleSettlement + 2;
        /// <summary>
        /// 通用分享界面（SharePanelUI，2026-10-25 主人拍板）：盖过战斗结果(355)（从胜利界面点「分享」弹出）、
        /// 低于结算面板(365)。预制体 meta 的 sortingOrder 由 ApplyPopup 覆盖到此值（meta 原写 985，随本次同步为 355）。
        /// 【2026-12-13】987 → 360。
        /// </summary>
        public const int SharePanel = 360;
        /// <summary>战斗结算面板（BattleSettlementPanel）：【2026-12-13】990 → 365。</summary>
        public const int BattleSettlement = 365;
        /// <summary>
        /// 「佣兵入队」横幅（MercJoinBannerUI，2026-10-12 新增）：抽中佣兵瞬间播一次，
        /// 须盖住抽奖面板(335)/结算(365)等一切 → 抬嵌套 Canvas 到结算之上。【2026-12-13】995 → 375（战斗段顶）。
        /// 【2026-10-18】原写死 995 魔数，收敛为常量（铁律：不许魔数）。
        /// </summary>
        public const int MercJoinBanner = 375;
        /// <summary>
        /// 「恭喜升级」弹窗（LevelUpPopup，2026-10-25 主人拍板「接玩家升级」）：
        /// 战斗结算挂起、回到冒险界面（Town 就绪）才弹出，须盖住主界面各功能页，低于 Toast(11000)。
        /// </summary>
        public const int LevelUpPopup = 996;
        public const int Loading = 10000;
        public const int Toast = 11000;
        /// <summary>「获得佣兵」全屏演出（2026-10-20 主人拍板）：盖过 Toast 与奖励弹窗，低于剧情(Effects 层 13000)。</summary>
        public const int MercGainCinematic = 11500;
        public const int FullscreenFx = 12000;
    }
}
