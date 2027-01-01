/// <summary>
/// 运行时资源与数据路径。调用方只走这里，不写散落的中文路径。
/// ScriptableObject 仍用 Unity 序列化（编辑器可改）；进包表与存档走加密字节。
/// </summary>
public static class ContentPaths
{
    public static class Data
    {
        public const string TablesRoot = "Data/Tables";
        public const string MonsterAttackStyle = "Data/Tables/monster_attack_style";
        public const string MercSkills = "Data/Tables/merc_skills";
        /// <summary>玩家技能元数据 + 战斗数值。Ally SO 仅 VFX。</summary>
        public const string PlayerSkills = "Data/Tables/player_skills";
        public const string MercSkillMap = "Data/Tables/merc_skill_map";
        public const string MercLines = "Data/Tables/merc_lines";
        public const string IntelQuiz = "Data/Tables/intel_quiz";
        public const string IntelDaily = "Data/Tables/intel_daily";
        public const string MonsterSpriteOpaque = "Data/Tables/monster_sprite_opaque";
        public const string EquipAnchors = "Data/Tables/equip_anchors";
        public const string ConfigFingerprint = "Data/Tables/config_fingerprint";
        public const string MonsterStats = "Data/Tables/monster_stats";
        /// <summary>怪物层级视觉/反馈规格（2026-12-29 新增，见 monster_tier_visual.csv）：场景血条分档 / JY 光环显隐 / 受击缩放 / 击杀震屏；加载器 MonsterTierVisualTable.cs。</summary>
        public const string MonsterTierVisual = "Data/Tables/monster_tier_visual";
        /// <summary>普通小怪血量档（2026-12-29 新增，见 mob_durability.csv）：无词缀普通怪按精灵分「脆皮/耐打」血量倍率；加载器 MonsterDurabilityTable.cs。</summary>
        public const string MobDurability = "Data/Tables/mob_durability";
        public const string ChapterThemeMap = "Data/Tables/chapter_theme_map";
        public const string IntruderEvent = "Data/Tables/intruder_event";
        /// <summary>章节路线：主线 1→(2/3/4 通关第1章后随机派定一条)→5→6→7→8</summary>
        public const string ChapterRoute = "Data/Tables/chapter_route";
        /// <summary>章节属性倍率（章基准，与旧 CHAPTER_STAT_SCALE 同源）。</summary>
        public const string ChapterStatScale = "Data/Tables/chapter_stat_scale";
        /// <summary>
        /// 章内关卡属性倍率（2026-10-05 新增）。最终倍率 = 章倍率 × 章内倍率。
        /// 表：<c>Assets/Data/Source/Tables/stage_stat_scale.csv</c>。
        /// </summary>
        public const string StageStatScale = "Data/Tables/stage_stat_scale";
        public const string MonsterUnlockTier = "Data/Tables/monster_unlock_tier";
        /// <summary>道具定义表（2026-09-15 新增；背包格子已改为只装道具）。</summary>
        public const string ItemDefs = "Data/Tables/item_defs";
        public const string StageSpawn = "Data/Tables/stage_spawn";
        /// <summary>关卡掉落：徽记掉落率 / 本命碎片来源（2026-09-18 新增，见 stage_drop.csv）。</summary>
        public const string StageDrop = "Data/Tables/stage_drop";
        /// <summary>主线关卡掉落规则（2026-12-27 新增，见 stage_drop_rule.csv）：按章 × 关型配置钻石/天赋石/卷轴/诱饵/乱入卷轴；发放与「可能掉落」预览同源。</summary>
        public const string StageDropRule = "Data/Tables/stage_drop_rule";
        /// <summary>活动/支线/竞技场掉落规则（2026-12-27 新增，见 activity_drop.csv）：金币本/徽记本/卷轴本/礼物本/羁绊本/支线岛/竞技场；加载器 ActivityDropTable.cs。</summary>
        public const string ActivityDrop = "Data/Tables/activity_drop";
        /// <summary>外观属性表（2027-01-01 新增，见 appearance_stats.csv）：执照外观件（翅膀/光环/战马）属性加成；加载器 LicenceAppearanceTable.cs。</summary>
        public const string LicenceAppearance = "Data/Tables/appearance_stats";
        /// <summary>主线击杀掉落表（2027-01-01 新增，见 loot_drop.csv）：金币/洗练石/强化材料/钻石/招募卷；加载器 LootDropTable.cs。</summary>
        public const string LootDrop = "Data/Tables/loot_drop";
        public const string TutorialBattle = "Data/Tables/tutorial_battle";
        public const string BattleQuest = "Data/Tables/battle_quest";
        /// <summary>任务表（主线 + 日常，2026-10-26 新增）：CSV → .bytes，见 quest.csv。
        /// 支线不进表（走支线岛运行时）。加载器 QuestTable.cs；缺表 LogError 不兜底。</summary>
        public const string Quest = "Data/Tables/quest";
        public const string StageRollerWeights = "Data/Tables/stage_roller_weights";
        public const string SpritePickWeight = "Data/Tables/sprite_pick_weight";
        /// <summary>波次槽：奇偶近战/远程（spriteIndex=0 走加权）。未匹配 slot 仍回退奇偶。</summary>
        public const string WaveSlot = "Data/Tables/wave_slot";
        /// <summary>波次原型：进场方向 / 近远编成 / 出怪间隔 / 精英额度。优先于 wave_slot。</summary>
        public const string WaveArchetype = "Data/Tables/wave_archetype";
        /// <summary>关卡模式：每关随机抽一个，决定本关的波次原型序列（章内不重复）。</summary>
        public const string StageMode = "Data/Tables/stage_mode";
        /// <summary>关卡事件层：波间随机插入的有取舍事件（id/权重/起始章节/预告/效果参数）。</summary>
        public const string StageEvent = "Data/Tables/stage_event";
        public const string ChapterBranch = "Data/Tables/chapter_branch";
        public const string ChapterBranchRules = "Data/Tables/chapter_branch_rules";
        public const string EquipSlotPools = "Data/Tables/equip_slot_pools";
        public const string EquipRarityRules = "Data/Tables/equip_rarity_rules";
        public const string EquipAttrRanges = "Data/Tables/equip_attr_ranges";
        /// <summary>词条池（2026-12-27 新增，见 affix_pool.csv）：属性池唯一真源，掉落与洗炼共用。加载器 AffixPoolTables.cs。</summary>
        public const string AffixPool = "Data/Tables/affix_pool";
        /// <summary>词条品质 × 章节概率（2026-12-27 新增，见 affix_quality_rules.csv）。</summary>
        public const string AffixQualityRules = "Data/Tables/affix_quality_rules";
        /// <summary>属性 × 词条品质数值区间（2026-12-27 新增，见 affix_value_band.csv）。</summary>
        public const string AffixValueBand = "Data/Tables/affix_value_band";
        /// <summary>主属性池（2026-12-28 新增，见 equip_main_pool.csv）：按章节/品质分池的主属性真源，加载器 AffixPoolTables.cs。</summary>
        public const string EquipMainPool = "Data/Tables/equip_main_pool";
        /// <summary>未启用：无运行时读取，已移出 CookAll。</summary>
        public const string RiftEquipGenSteps = "Data/Tables/rift_equip_gen_steps";
        public const string PlayerJobBaseStats = "Data/Tables/player_job_base_stats";
        public const string AttackRange = "Data/Tables/attack_range";
        public const string JobWeapons = "Data/Tables/job_weapons";
        public const string PlayerPassives = "Data/Tables/player_passives";
        public const string HiddenLevelRules = "Data/Tables/hidden_level_rules";
        public const string EquipAppearanceMap = "Data/Tables/equip_appearance_map";
        /// <summary>右列天赋重制表（CSV → .bytes，见 talent_right.csv）。缺表时 TalentDefs 回退硬编码。</summary>
        public const string TalentRight = "Data/Tables/talent_right";
        /// <summary>佣兵花名册（CSV → .bytes，见 merc_roster.csv）。缺表时 MercRosterDefs 回退硬编码。</summary>
        public const string MercRoster = "Data/Tables/merc_roster";
        /// <summary>战斗调参表（CSV → .bytes，见 combat_tuning.csv）。缺表时 GameConfig 回退硬编码。</summary>
        public const string CombatTuning = "Data/Tables/combat_tuning";
        /// <summary>Boss 关变体：Boss 波的亲卫 / 软性限时涌怪（CSV → .bytes，见 boss_stage_variant.csv）。缺表时回退「只有 Boss 本体」。</summary>
        public const string BossStageVariant = "Data/Tables/boss_stage_variant";
        /// <summary>每日登录奖励（CSV → .bytes，见 daily_login.csv）。starter/cycle/streak 三表合一，用 table 列区分。缺表 / 空表时 DailyLoginDefs 回退硬编码数组（D4=佣兵、D8=碎片由表覆盖）。</summary>
        public const string DailyLogin = "Data/Tables/daily_login";
        /// <summary>节日 / 特定日登录奖励覆盖（CSV → .bytes，见 daily_login_special.csv）。仅覆盖新手格当天奖励，命中当天整条替换；date 支持 MM-DD（年年生效）与 YYYY-MM-DD（仅该年）。</summary>
        public const string DailyLoginSpecial = "Data/Tables/daily_login_special";
        /// <summary>登录发装备配置表（CSV → .bytes，见 login_equip.csv）：哪天发哪把武器、锚定第几章属性（配表不写死）。加载器 LoginEquipTable.cs。</summary>
        public const string LoginEquip = "Data/Tables/login_equip";
        /// <summary>跑酷配表（run_track.csv）：地形 / 数值 / 7 种波次模板，加载器 RunTrackTable.cs。</summary>
        public const string RunTrack = "Data/Tables/run_track";
        /// <summary>无限裂隙奖励分配表（CSV → .bytes，见 endless_reward.csv）。缺表时 EndlessRewardTable 回退公式行（= 当前拍板硬编码）。</summary>
        public const string EndlessReward = "Data/Tables/endless_reward";
        /// <summary>城镇入口大地图派遣掉落表（CSV → .bytes，见 slg_drop.csv）。加载器 SlgDropTable.cs。</summary>
        public const string SlgDrop = "Data/Tables/slg_drop";
    }

    public static class Icons
    {
        public const string MercSkill = "UI/Icons/MercSkill";
        public const string MercHead = "UI/Icons/MercHead";
        public const string MercStand = "UI/Icons/MercStand";
        public const string PlayerSkill = "UI/Icons/SkillIcon";
        /// <summary>职业徽记：6 职业 × 普通/稀有/传奇。Art 源 Assets/Art/UI/Icons/徽章。</summary>
        public const string JobBadge = "UI/Icons/JobBadge";
        /// <summary>佣兵本命碎片底版：普通/稀有/传奇。Art 源 Assets/Art/UI/Icons/人物碎片。</summary>
        public const string MercFragmentBase = "UI/Icons/MercFragmentBase";
    }

    public static class Config
    {
        public const string Equips = "Config/Equips";
        public const string Monsters = "Config/Monsters";
        public const string Talents = "Config/Talents";
        public const string SkillsAlly = "Config/Skills/Ally";
        public const string SkillsMonster = "Config/Skills/Monster";
        public const string SkillsPlayerLegacy = "Config/Skills/Player";
        public const string SkillsMercLegacy = "Config/Skills/Merc";
        public const string CharacterRegistry = "Config/CharacterRegistry";
        public const string BattleBackgrounds = "Config/BattleBackgroundRegistry";
        public const string MonsterSprites = "Config/MonsterSpriteRegistry";
    }

    public static class Story
    {
        public const string Root = "Story";
        public const string Portraits = "Portraits";
        public const string Backgrounds = "Backgrounds";
        public const string Props = "Props";
    }

    public static class Prefab
    {
        public const string GuildHall = "Prefabs/Town/GuildHallUI";
        public const string PlayerNaming = "Prefabs/Town/PlayerNamingUI";
        public const string Dialogue = "Prefabs/Dialogue/DialogueUI";
        public const string Login = "Prefabs/Login/LoginUI";
        public const string HealthNotice = "Prefabs/Boot/HealthNoticeUI";
    }

    public static class Ui
    {
        public const string PlayerNaming = "UI/PlayerNaming";
        /// <summary>开机工作室 Logo（Resources，无扩展名）。</summary>
        public const string StudioLogo = "UI/Boot/studio_logo";
        /// <summary>登录前动画视频（Resources/UI/Boot/登录动画）。</summary>
        public const string LoginIntro = "UI/Boot/登录动画";
    }

    public static class Source
    {
        public const string Tables = "Assets/Data/Source/Tables";
    }
}
