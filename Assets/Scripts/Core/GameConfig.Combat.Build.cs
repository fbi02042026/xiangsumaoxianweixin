using UnityEngine;

// GameConfig partial —— 局内构筑/蓝条/难度曲线/装备掉落数值（纯位移拆出，无逻辑改动）
public static partial class GameConfig
{
    // ============================================================
    // 局内构筑 V6：技能能量（每个技能独立充能）
    // ============================================================

    /// <summary>
    /// 技能能量注入倍率。技能能量由「共享单条」改为「每个技能一条」后，同一份受击回充会分摊到多条，
    /// 总释放频率约为改造前的 3~4 倍，用它把整体频率压回来。
    /// <b>这是本机的手感主旋钮</b>：放得太频繁往下调（0.35），太冷往上调。
    /// 只作用于 BattleManager.AddCombatSkillEnergy 的玩家分支，佣兵能量不受影响。
    /// </summary>
    public const float SKILL_ENERGY_CHARGE_MUL = 0.5f;

    /// <summary>
    /// 技能冷却缩减读取的属性上限（防天赋堆叠到 100% 冷却）。
    /// 见 AttrSystem.SkillCooldown → AttrType.CooldownReduce，SkillSystem.UseSkill 消费。
    /// </summary>
    public const float SKILL_COOLDOWN_REDUCE_CAP = 0.5f;

    /// <summary>
    /// 技能冷却总倍率。2026-10-10 主人拍板：<b>以配表 CD 为准 → 值为 1f，配表值即实机值，不要再乘</b>。
    /// （历史：2026-09-26 曾要求 CD 延长 1 倍，后又反馈「恢复还是太快」再延长 1 倍 → ×4；现已回退到 ×1。）
    /// 单点旋钮：玩家技能在 PlayerSkillDefs 装载完统一乘（表 / Fallback / UI 文案同源）。
    /// ⚠️ 佣兵技能<b>不再</b>走本常量 —— 2026-10-10 起改走 <see cref="MERC_SKILL_COOLDOWN_MUL"/>（维持 ×4）。
    /// 决定「玩家/佣兵技能多久能再放一次」的就是它（叠加在 CSV/表的基础 CD 之上）。
    /// </summary>
    public const float SKILL_COOLDOWN_MUL = 1f;

    /// <summary>
    /// 佣兵技能冷却总倍率。<b>与 SKILL_COOLDOWN_MUL 已分家</b>：
    /// 玩家技能 CD 以配表为准 → SKILL_COOLDOWN_MUL = 1f（表值即实机值，不要再乘）；
    /// 佣兵技能 CD 维持历史 ×4 → 本常量 = 4f（表值 × 4），不跟随玩家侧回退。
    /// 2026-10-10 主人拍板：玩家侧回退到 1f 后「佣兵 CD 不要减」，故拆出本常量单独保住 ×4。
    /// 唯一消费点：MercSkillCaster.Bind 的 _normalCooldown。要调佣兵 CD 只改这一个值。
    /// </summary>
    public const float MERC_SKILL_COOLDOWN_MUL = 4f;

    /// <summary>
    /// 佣兵开场首发技能冷却（秒）。2026-11-12 主人拍板：不再按满冷却进场，
    /// 开打（UnitsCanAct 解冻）后先走这么久再放第一发；之后每轮仍走技能固有 CD。
    /// 唯一消费点：MercSkillCaster.Bind。
    /// </summary>
    public const float MERC_SKILL_OPENING_CD = 5f;

    // ============================================================
    // 蓝条（MP）数值 —— 2026-10-06 主人拍板
    // 口径：自然回复 / 耗蓝进技能表 / CD+MP 双门槛 / 每关开局回满。
    // 全部数值只此一处，业务里不许再写数字；公式见 MpProfile。
    // 设计演算：Docs/蓝条数值设计_职业与佣兵_2026-10-06.md §2 / §5
    // ============================================================

    /// <summary>治疗型（类型分类=恢复）基础 MP 池。满池只存 1.25~1.5 发，★1 连喷是不可能的 —— 紧张感的根。</summary>
    public const float MP_POOL_HEAL = 150f;

    /// <summary>法术型（类型分类=法术）基础 MP 池。</summary>
    public const float MP_POOL_MAGIC = 150f;

    /// <summary>玩家（牧师 / 法师，4 个技能共用一条）基础 MP 池。只有佣兵的 2 倍却要供 4 个技能 → 天然更紧。</summary>
    public const float MP_POOL_PLAYER = 300f;

    /// <summary>治疗型每秒回复。回满一发要 83~100 秒（比一关还长）—— 主人拍板「回蓝不要太快」。</summary>
    public const float MP_REGEN_HEAL = 1.2f;

    /// <summary>法术型每秒回复。</summary>
    public const float MP_REGEN_MAGIC = 1.3f;

    /// <summary>玩家每秒回复。</summary>
    public const float MP_REGEN_PLAYER = 1.8f;

    /// <summary>
    /// 【2026-10-10 主人拍板】玩家 MP 池随「攻击」成长的系数：每点攻击 +1 点上限。
    /// 公式：玩家 MP 池上限 = MpProfile.Pool(星级, 等级) + 当前职业攻击 × MP_POOL_PER_ATTACK + 智力 × MP_POOL_PER_INTELLIGENCE。
    /// <b>与智力项叠加（不是替换）</b>：攻击项与智力项各算一份，同时在最终池里生效。
    /// 攻击属性键由 PlayerJobBaseStats.CurrentAttackAttr() 按职业决定，读法见 BattleManager.PlayerAttackPower。
    /// 参考量级（曲线+攻击项）：★1 Lv1 攻击 25 → 325；★5 Lv40 攻击 346 → 1024。
    /// ⚠️ 只对玩家生效：佣兵走 Heal / Magic 原型，仍吃 MP_GROWTH_PER_STAR，与本常量无关。
    /// 叠加在 MpProfile 星级/等级曲线之上，不是替换：攻击项只是附加项，不得整体替换原曲线。
    /// </summary>
    public const float MP_POOL_PER_ATTACK = 1.0f;

    /// <summary>
    /// 【2026-10-10 主人拍板】玩家回蓝随「攻击」成长的系数：每点攻击 +0.015 点/秒。
    /// 公式：玩家回蓝速度 = MpProfile.Regen(星级) + 当前职业攻击 × MP_REGEN_PER_ATTACK + 智力 × MP_REGEN_PER_INTELLIGENCE。
    /// <b>与智力项叠加（不是替换）</b>：攻击项与智力项各算一份，同时在最终回蓝里生效。
    /// 参考量级（曲线+攻击项）：★1 Lv1 攻击 25 → 2.18；★5 Lv40 攻击 346 → 7.85 点/秒。
    /// ⚠️ 只对玩家生效：佣兵回蓝仍走 Heal / Magic 基值 × MP_GROWTH_PER_STAR，与本常量无关。
    /// 叠加在 MpProfile 星级/等级曲线之上，不是替换：攻击项只是附加项；回复曲线当前只随星级成长。
    /// </summary>
    public const float MP_REGEN_PER_ATTACK = 0.015f;

    /// <summary>
    /// 【2026-10-10 追加澄清·恢复】玩家 MP 池随「智力」成长的系数：每点智力 +8 点上限。
    /// 主人澄清：装备上的「智力」词条仍然有效，继续派生魔攻（AttrSystem.ApplyDerivedAttributes 里
    /// MagicPower = intel × 0.01，本轮不动），<b>并且继续喂蓝条</b>；天赋左列简化成攻击只是天赋侧的口径变化。
    /// 智力的来源 = 基础 5 + 每级 +1 + 披风(2 + rarity) + 装备 INTELLIGENCE 词条
    /// （⚠️ 天赋左列自 2026-10-10 起已不再喂智力，改投 Attack / MagicAttack）。
    /// <b>叠加项</b>：最终玩家 MP 池 = MpProfile.Pool(星级, 等级) + 攻击 × MP_POOL_PER_ATTACK + 智力 × 本常量，
    /// 攻击项与智力项<b>各算一份</b>，谁也不替换谁，两者都不是 MpProfile 曲线的替代品。
    /// </summary>
    public const float MP_POOL_PER_INTELLIGENCE = 8f;

    /// <summary>
    /// 【2026-10-10 追加澄清·恢复】玩家回蓝随「智力」成长的系数：每点智力 +0.03 点/秒。
    /// <b>叠加项</b>：最终玩家回蓝 = MpProfile.Regen(星级) + 攻击 × MP_REGEN_PER_ATTACK + 智力 × 本常量。
    /// ⚠️ 为什么恢复时是 0.03 而<b>不是</b>原值 0.1：耗蓝事实（player_skills.csv「耗蓝」列）里 6 个玩家技能
    /// 只有 2 个耗蓝 —— 治愈之泉 100（CD 12s）、天雷裁决 120（CD 25s），其余 4 个耗蓝为 0；
    /// 两个都装时平均需求 ≈ (100+120)/25 = 8.8 蓝/秒。攻击项已经贡献了大部分回蓝，
    /// 若智力仍按 0.1，Lv40★5 法系回蓝会到 ≈14.85/秒，远超 8.8/秒 的实际需求
    /// → 蓝条彻底不再是瓶颈、CD 一好就能放。取 0.03 后 ≈9.95/秒，略高于需求，
    /// 体感是「后期不卡蓝但不溢出」。（14.85 / 9.95 均含：曲线 + 攻击项 + 智力项）
    /// </summary>
    public const float MP_REGEN_PER_INTELLIGENCE = 0.03f;

    /// <summary>每升 1 级，MP 池 +这么多（回复不随等级涨）。</summary>
    public const float MP_POOL_PER_LEVEL = 6f;

    /// <summary>每升 1 星，池与回复各 +12%（对基础值线性叠加，★5 = ×1.48）。</summary>
    public const float MP_GROWTH_PER_STAR = 0.12f;

    // ============================================================
    // 佣兵阵亡惩罚（2026-10-06 主人拍板）
    // 旧行为：阵亡只是从 allyUnits 摘掉，下一关 RestoreRunMercs 重新 spawn → 满血满蓝复活，
    // 等于阵亡零成本。现在改成带惩罚复活：血 20% 起步、每过一关 +30%，最多 3 关养回满血。
    // ⚠ 蓝不动（每关照常灌满）：蓝池只够 1.2~1.5 发，再砍蓝治疗佣兵复活后连一发奶都放不出 → 全队雪崩。
    // ============================================================

    /// <summary>阵亡佣兵下一关的复活血比例（20%）。</summary>
    public const float MERC_REVIVE_HP_BASE = 0.2f;

    /// <summary>阵亡后每通过一关，复活血比例 +30%。</summary>
    public const float MERC_REVIVE_HP_PER_STAGE = 0.3f;

    /// <summary>阵亡后需要通过几关才养回满血（0.2 + 0.3×3 = 1.1 → 封顶 1.0）。</summary>
    public const int MERC_REVIVE_STAGES_TO_FULL = 3;

    /// <summary>
    /// 圣盾壁垒（holy_barrier）护盾量 = 最大生命 × 本系数（抵扣型护盾：先扣盾、再扣血）。
    /// 2026-09-26 主人拍板：holy_barrier 从「防御+35%」改成抵扣型护盾。后期升级只改这个系数。
    /// </summary>
    public const float HOLY_BARRIER_SHIELD_RATIO = 0.35f;

    /// <summary>
    /// 圣盾壁垒（holy_barrier）护盾持续秒数。2026-09-26 主人拍板：原「防御+35%」改用护盾后，
    /// 覆盖时长单独提成常量，后期升级可改这里延长/缩短。
    /// </summary>
    public const float HOLY_BARRIER_SHIELD_DURATION = 5f;

    /// <summary>
    /// 护盾抵扣比例唯一真源：玩家 holy_barrier 每次受伤只吸收 75% 伤害（剩 25% 照常扣血），
    /// 塔克 SK008 完全吸收 100%（盾没破不掉血）。盾值按实际吸收量减少，过期/耗尽逻辑不变。
    /// </summary>
    public const float HOLY_BARRIER_SHIELD_ABSORB = 0.75f;
    public const float MERC_TEAM_SHIELD_ABSORB = 1f;

    // ============================================================
    // 玩家被动技能：纯冷却制（2026-09-15 改版）
    // 去掉能量槽，改为「开局错峰给初始 CD → CD 好按槽序放一个 → 放完重进自己 CD」。
    // 想整包退回能量制：PLAYER_SKILL_USE_ENERGY = true 且 PLAYER_SKILL_GCD = 0。
    // ============================================================

    /// <summary>玩家技能是否走能量制。false = 纯冷却制（当前方案）。</summary>
    public const bool PLAYER_SKILL_USE_ENERGY = false;

    /// <summary>
    /// 全局释放间隔 GCD（秒）：放完任意一个技能（玩家技 / 羁绊主动）后，至少间隔这么久才能放下一个。
    /// 防止多个技能同时冷却完毕时在同一瞬间全部炸出来。
    /// 时间轴用 Time.time（与 SkillSystem 冷却递减的 Time.deltaTime 同轴），
    /// 顿帧/暂停时两者同步停走，解冻后不会补放。
    /// </summary>
    // 2026-12-13 主人拍板：2.4 → 1（羁绊主动与玩家技共用同一闸门，SquadBondActive 释放后也调 ArmPlayerSkillGcd）
    // 2026-12-28 主人确认保留 1 秒短公共 CD（防连放）；职业技能自身冷却改为按品质取 SkillDraftMeta.CooldownOf
    public const float PLAYER_SKILL_GCD = 1f;

    /// <summary>
    /// 【2027-01-01 主人拍板「开局每个技能都走一遍公共CD」】开局统一初始冷却（秒）：
    /// 所有玩家技能（含槽 0 职业技能）进战先走这同一个 3 秒，之后释放再进各自的完整冷却。
    /// 原 PLAYER_SKILL_SLOT0_OPENING_CD（3f，仅槽 0 用）与 PLAYER_SKILL_OPENING_CD_MUL 错峰倍率作废。
    /// </summary>
    public const float PLAYER_SKILL_OPENING_COMMON_CD = 3f;

    /// <summary>⚠ 2026-09-27 起停用、2027-01-01 起彻底作废：开局错峰倍率（下标=槽位）已无任何消费方，常量保留仅供回退。</summary>
    public static readonly float[] PLAYER_SKILL_OPENING_CD_MUL = { 0f, 0.33f, 0.66f, 1f };

    // ============================================================
    // 敌人集中调参区：public static 便于实机热改与单点回退。
    // 敌人数值只能靠手感，出问题改这里的值即可，不要散落到各处硬编码。
    // ============================================================
    public static class EnemyTuning
    {
        // 2026-09-21：本节 12 项已迁 combat_tuning 表，`=> CombatTuningTable.Get(...)`；
        // 默认值 = 原硬编码值，表缺失/构造期读表被拒时行为与硬编码完全一致。
        // 2026-09-21 删除 5 个「全工程零引用」死字段（主人：「没用的都删掉」），真值去向已记录：
        //   · StageGrowthPerStage        → 真值在 Monster.cs:702 `waveMul = 1f + waveNum * 0.05f`
        //   · WaveCapBonusPerChapter / WaveCapMax → 真值走 STAGE_WAVE_MAX + StageModeTable.RollWaveCount（WavePlanner:643/666-677）
        //   · BossPhase2HpRatio / BossPhase2DmgMul → 真值 = BOSS_PHASE2_HP_RATIO / BOSS_PHASE2_DAMAGE_MUL（已迁表）
        // 2026-09-20 删除：MonsterHpGlobalMul / MonsterDmgGlobalMul 全工程零引用（死代码）。
        // 怪物强度现在一律由 monster_stats 表决定，不再提供全局倍率（主人：「让怪硬什么已经没用了，现在都读表了」）。

        /// <summary>精英/Boss 词缀：第几章开始有几率出 2 个词缀。</summary>
        public static int AffixSecondFromChapter => CombatTuningTable.GetInt("AFFIX_SECOND_FROM_CHAPTER", 4);
        /// <summary>精英/Boss 词缀：出第 2 个词缀的概率。</summary>
        public static float AffixSecondChance => CombatTuningTable.Get("AFFIX_SECOND_CHANCE", 0.3f);

        // ===== V3.0 随机波次：只调波数与每波人数，不改敌人数值 =====
        /// <summary>压力阀总开关。关掉后波数完全由模式表决定。</summary>
        public static bool PressureEnabled => CombatTuningTable.GetBool("PRESSURE_ENABLED", true);
        /// <summary>连续 N 关「无死亡且通关血量 &gt; PressureHpRatio」后，下一关波数 +1。</summary>
        public static int PressureStreakThreshold => CombatTuningTable.GetInt("PRESSURE_STREAK_THRESHOLD", 2);
        /// <summary>加压上限：最多额外加几波。</summary>
        public static int PressureWaveCap => CombatTuningTable.GetInt("PRESSURE_WAVE_CAP", 2);
        /// <summary>上一关死亡过 → 下一关波数 −1（且首波延后）。</summary>
        public static bool PressureMercyOnDeath => CombatTuningTable.GetBool("PRESSURE_MERCY_ON_DEATH", true);
        /// <summary>判定「轻松通关」的血量线。</summary>
        public static float PressureHpRatio => CombatTuningTable.Get("PRESSURE_HP_RATIO", 0.70f);
        /// <summary>职业 × 模式矩阵标「高」时，该关波数 −1。</summary>
        public static bool ModeHandicapByJob => CombatTuningTable.GetBool("MODE_HANDICAP_BY_JOB", true);
        /// <summary>每章每波人数的递增步长（第 1 章 1.00 → 第 8 章 1.21）。</summary>
        public static float ChapterCountStep => CombatTuningTable.Get("CHAPTER_COUNT_STEP", 0.03f);
        /// <summary>章内每关每波人数的递增步长（第 1 关 1.00 → 第 10 关 1.45）。</summary>
        public static float StageCountStep => CombatTuningTable.Get("STAGE_COUNT_STEP", 0.05f);
        /// <summary>每波人数随机浮动下限 / 上限。</summary>
        public static float CountJitterMin => CombatTuningTable.Get("COUNT_JITTER_MIN", 0.85f);
        public static float CountJitterMax => CombatTuningTable.Get("COUNT_JITTER_MAX", 1.15f);
    }

    /// <summary>
    /// 所有弹道飞行速度倍率，0.8 = 全弹道放慢 20%（飞行时间 ×1.25）。
    /// 作用在 BattleVFXSystem.ProjectileFlightCoroutine 的速度计算上，六种弹道统一生效。
    /// 注意：飞行时间不再被 maxFlightTime 截断，否则怪物慢速弹道会顶格、降速对它无效。
    /// 2026-09-18：由 0.8 改为 0.4，弹道（箭/法球等六种）再降速 50%。
    /// </summary>
    public const float PROJECTILE_SPEED_GLOBAL_MUL = 0.4f;

    /// <summary>
    /// 章节属性倍率已迁到 chapter_stat_scale 表。此数组仅作缺表 Fallback，数字必须与表 1:1。
    /// </summary>
    public static readonly float[] CHAPTER_STAT_SCALE = ChapterStatScaleTable.Fallback;

    /// <summary>按游戏章取属性倍率（读 chapter_stat_scale；缺表回退 Fallback）。</summary>
    public static float GetChapterStatScale(int gameChapter)
    {
        return ChapterStatScaleTable.Get(gameChapter);
    }

    /// <summary>5 小关 → 10 档的等距映射（旧写死版，仅剩无章上下文的存量调用在用）。
    /// 【2026-11-03 方案A】有章上下文的调用一律走 <see cref="GetStageStatScale(int,int)"/> 按节数摊档
    /// —— B3 改节数 5/8/10 后旧表只盖 5 节，第 2 章小关 6-8、第 3 章起小关 6-10 全吃尾档 1.50 无缓坡。</summary>
    static readonly int[] StageSubToRampRow = { 0, 2, 4, 7, 9 };

    /// <summary>
    /// 按「章内第几关」取章内爬坡倍率（读 stage_stat_scale；缺表回退 Fallback）。
    /// 2026-10-05 新增：主人要求「每章里面的关卡也是如此」递增。
    /// <para>【2026-10-24 主人拍板「后期爬坡按报告方案」】把 5 小关等距摊到 10 档。
    /// ⚠ 超出 0~4 的序号按尾档 1.50 结算 —— B3 后 8/10 节章的 6+ 节都会命中此分支，
    /// 有章上下文的调用请改走 <see cref="GetStageStatScale(int,int)"/>。</para>
    /// </summary>
    /// <param name="stageIndex0Based">章内第几小关（0 起，0~4）。</param>
    public static float GetStageStatScale(int stageIndex0Based)
    {
        if (stageIndex0Based < 0) stageIndex0Based = 0;
        if (stageIndex0Based < StageSubToRampRow.Length)
            return StageStatScaleTable.Get0Based(StageSubToRampRow[stageIndex0Based]);
        return StageStatScaleTable.Get0Based(StageSubToRampRow.Length - 1);
    }

    /// <summary>
    /// 按「章内第几节（0 起）+ 本章节数」取章内爬坡倍率（【2026-11-03 方案A】B3 遗留修复）。
    /// 第 1 章（subs=5）缓坡 1.00/1.03/1.06/1.11/1.18（2026-11-11 主人拍板「第一章不要太卡」）；
    /// 8/10 节章仍摊满 10 档：首节恒行0（1.00）、末节 Boss 恒行9（1.50 卡点3），
    /// 中间节等距取样（Mathf.RoundToInt 半偶舍入）。
    /// </summary>
    public static float GetStageStatScale(int stageIndex0Based, int subsPerGrand)
    {
        if (stageIndex0Based < 0) stageIndex0Based = 0;
        if (subsPerGrand < 1) subsPerGrand = 1;
        if (stageIndex0Based >= subsPerGrand) stageIndex0Based = subsPerGrand - 1;
        // 【2026-11-11 主人拍板「第一章不要太卡 最后boss可以稍微卡一下」】第 1 章章内缓坡：
        //   1.00/1.03/1.06/1.11/1.18（旧行 {0,2,4,7,9} 让每座大关都冲到 1.50，10 个 Boss 全是墙）。
        //   仅第 1 章（subs=5 唯一对应）；8/10 节章的等距摊档不动。
        //   副本/竞技场/支线岛进本 currentStageIndex 恒 0 → 落行 0，两条映射结果相同，零影响。
        if (subsPerGrand == 5)
        {
            return StageStatScaleTable.Get0Based(Mathf.Clamp(stageIndex0Based, 0, 4));
        }
        // ⚠ 尾行号必须取 stage_stat_scale 表的行数（10 档，行9 = 1.50）——
        // 不能拿 StageSubToRampRow.Length（那是 5 元素旧映射）当行数，否则全部钳到 1.18。
        int lastRow = StageStatScaleTable.Fallback.Length - 1;
        int row = Mathf.RoundToInt((float)stageIndex0Based * lastRow / (subsPerGrand - 1));
        row = Mathf.Clamp(row, 0, lastRow);
        return StageStatScaleTable.Get0Based(row);
    }

    /// <summary>
    /// <b>装备产出专用</b>：章内爬坡的<b>单调版</b>（取本章到此为止的最高档）。
    /// <para>【2026-11-24 主人拍板「曲线要有起伏」】stage_stat_scale 改成波浪（峰/谷交替）后，
    /// 装备若直接读波浪值，谷关（关4/6/9）掉的装备会比刚打完的峰关更差 ——
    /// 玩家在关4 看到的三选一全是垃圾，观感是「越打装备越烂」，与「打完精英变强了」直接打架。</para>
    /// <para>语义：装备水平 = <b>你已经到达过的最高难度</b>。打过关3 精英之后，关4 起掉的装备
    /// 一律按 1.22 算，不会因为进了谷就回退；到关5 再抬到 1.30，依此类推。</para>
    /// <para>只给 <c>RiftEquipGenerator</c> 用；怪物侧走波浪版 <see cref="GetStageStatScale(int,int)"/>。</para>
    /// </summary>
    public static float GetStageStatScaleMonotonic(int stageIndex0Based, int subsPerGrand)
    {
        if (stageIndex0Based < 0) stageIndex0Based = 0;
        float best = 0f;
        for (int i = 0; i <= stageIndex0Based; i++)
        {
            float v = GetStageStatScale(i, subsPerGrand);
            if (v > best) best = v;
        }
        return best > 0f ? best : GetStageStatScale(stageIndex0Based, subsPerGrand);
    }

    /// <summary>
    /// <b>怪物属性总倍率的唯一出口</b> = 章倍率 × 章内倍率。
    /// <para>2026-10-05 主人拍板：难度曲线「每章都上升、有高有低，章内关卡也是如此」。
    /// 拆成两张表（chapter_stat_scale / stage_stat_scale）后，<b>相乘只有这一处</b> ——
    /// 谁要算最终倍率就调这里，绝不许在别处自己把两个数乘一遍（那才是「多入口」）。</para>
    /// </summary>
    /// <param name="gameChapter">第几章（1 起）</param>
    /// <param name="stageIndex0Based">章内第几小关（0 起，0~4；B1 后一章=一座大关）</param>
    public static float GetStatScale(int gameChapter, int stageIndex0Based)
    {
        return GetChapterStatScale(gameChapter) * GetStageStatScale(stageIndex0Based);
    }

    /// <summary>
    /// 【2026-11-26 主人拍板「第一章难度还原、只稍微提高精英和 Boss，第二章再整体提高」】
    /// 第一章<b>普通怪</b>专用的 11-24 章内属性曲线（含旧关5墙 1.10）。
    /// 11-25 把 stage_stat_scale 的峰谷放大（关3 1.22→1.30 / 关5 1.30→1.42 / 关8 1.38→1.46）
    /// 作用到了全章全怪，是「普通怪也变肉」的一半原因。本次只让第一章普通怪走回旧曲线；
    /// 第一章精英/Boss 与第二章起的所有怪继续吃现行表曲线（血略高 = 稍微更难）。
    /// <para>唯一消费点 = <c>Monster.Init</c> 的 statScale（血 / 攻同时生效）；
    /// 装备产出走 <see cref="GetStageStatScaleMonotonic"/>，不受本函数影响。</para>
    /// </summary>
    static readonly float[] CH1_LEGACY_STAGE_SCALE =
    {
        1.00f, 1.06f, 1.22f, 1.08f, 1.30f, 1.14f, 1.20f, 1.38f, 1.26f, 1.50f
    };

    public static float Chapter1LegacyStatScale(int stageIndex0Based)
    {
        int i = Mathf.Clamp(stageIndex0Based, 0, CH1_LEGACY_STAGE_SCALE.Length - 1);
        // 卡点墙走全局真源（第一章整章已回 1.10），本路径不再写第二份墙数字
        return GetChapterStatScale(1) * CH1_LEGACY_STAGE_SCALE[i] * GetGrandWallBonus(1, 1, i);
    }

    /// <summary>
    /// 普通小怪的<b>按章血量补偿</b>，乘在 <see cref="MONSTER_HP_GLOBAL_MUL"/> 之上。
    /// 只作用于主线正式关的<b>普通怪</b>（Monster.Init 门禁：formalMainRun &amp;&amp; !endlessRift
    /// &amp;&amp; !isTutorialRun &amp;&amp; !eliteWave &amp;&amp; !bossUnit）—— 精英 / Boss 血量另走
    /// chapterFirstHpRule + Boss 专属系数，不在这里叠加。
    /// <para>【2026-11-26 主人拍板「第一章难度还原、只稍微提高精英和 Boss，第二章再整体提高」】
    /// 第一章回到 11-24 口径：1-1 ×3 / 1-2 ×2 / 1-3 起 ×1（开局木剑剑盾约 2 刀一只）；
    /// 第二章起继续吃 11-25 提高后的曲线（整体更难），不受本次回退影响。</para>
    /// <para>历史：11-25 曾把第一章改成「首关3 / 其余全4」，按「中等偏上装备」算目标 2.4 刀；
    /// 但开局只有木剑（攻 5+6.6），实际拖到 8~9 刀，主人反馈「剑盾一个小怪也打不死」。</para>
    /// </summary>
    public static float EarlyChapterHpCurveMul(int gameChapter, int stageIndex0Based)
    {
        switch (gameChapter)
        {
            // 【2026-11-26 还原】1-1 ×3 / 1-2 ×2 / 1-3 起 ×1，恢复 11-24 手感；第二章起维持 11-25 高难度
            // 【2027-01-01 主人报「打了几关怪都太简单」】1-3 起 ×1 → ×1.8：原口径 1-2 ×2 到 1-3 ×1 断崖腰斩，
            // 普通怪血掉到 1~2、被法球清屏；1-1/1-2 保持 3/2 不动，只把 1-3 以后接回 ≈1-2 的水平。
            case 1: return stageIndex0Based == 0 ? 3.0f : (stageIndex0Based == 1 ? 2.0f : 1.8f);
            case 2: return 5.0f;
            case 3: return 5.3f;
            case 4: return 3.4f;
            case 5: return 2.65f;
            case 6: return 1.75f;
            case 7: return 1.6f;
            case 8: return 1.55f;
            default: return 1.55f;
        }
    }

    // ===== 【2026-10-31 B2 落地】篇内多座大关的爬坡 =====
    /// <summary>
    /// 每多打一座大关，怪物属性额外 +6%（1 + 0.06×(大关-1)，封顶 ×1.60）。
    /// 为什么需要：B2 后一篇有 10~20 座大关，章倍率只按「篇」变，
    /// 若不加这层，同篇 20 座大关的怪数值完全一样（体检报告 F1/F2 的「同质化」问题会放大 20 倍）。
    /// 【2026-11-14 主人拍板 0.02 → 0.06】主人报「2-1 难度跟 1-1 差不多」：+2%/座体感为零，
    /// 提到 +6%/座（第 2 座 ×1.06、第 5 座 ×1.24、第 10 座 ×1.54）。
    /// 想调手感只改这两个常量；设 GRAND_STAT_STEP=0 即恢复「篇内全平」的旧口径。
    /// </summary>
    public const float GRAND_STAT_STEP = 0.06f;
    /// <summary>大关爬坡封顶（防止第 20 座大关叠到离谱）。</summary>
    public const float GRAND_STAT_MAX = 1.60f;

    /// <summary>篇内第几座大关的额外倍率（1 起；1 = 无加成）。</summary>
    public static float GetGrandStatScale(int grandIndex1Based)
    {
        if (grandIndex1Based <= 1) return 1f;
        return Mathf.Min(GRAND_STAT_MAX, 1f + GRAND_STAT_STEP * (grandIndex1Based - 1));
    }

    // ===== 【2026-11-03 主人拍板「每章最少 2 关卡玩家」】章级卡点关 =====
    /// <summary>
    /// 卡点关额外倍率：每章两关 —— <b>第 5 关（stageIdx=4）小 Boss</b> 与
    /// <b>第 10 关（stageIdx=9）大 Boss</b>，在正常爬坡之上再 +10%，做成「要多试几次」的明显墙。
    /// 【路线 B】grand 恒 1，原「grand==5||grand==10」判定失效，改按关号 stageIdx 判；只加成 Boss 关本身。
    /// 非主线（副本/裂隙/支线岛 currentStageIndex 恒 0、无限裂隙走独立分支）不命中，零影响。
    /// 想调手感只改 GRAND_WALL_STEP；设 0 = 关闭章级卡点，回到纯线性爬坡。
    /// </summary>
    public const float GRAND_WALL_STEP = 0.10f;

    /// <summary>
    /// 【2026-11-18 主人拍板「尽量血少攻高，这样玩家才有就差一点的感觉，只是运气不好、再多打一下就能过」】
    /// 第一章逐关递进倍率（下标 = 0 基关号）——<b>本表只管血量侧的卡点</b>：
    ///   关 1~4 不额外加；关 5（小 Boss）1.10 与第 2~8 章的半程卡点同档（+10%）；
    ///   关 6~9 顺次抬（1.14/1.18/1.22/1.27）保证单调递增，不出现「后一关比前一关容易」的倒挂；
    ///   <b>关 10 回到 1.00 —— 章末大 Boss 血量不加</b>，血薄才打得快、才看得到血条一路掉。
    /// 关 10 的难度不靠血，靠攻：见 <see cref="CH1_FINAL_BOSS_ATK_DEV"/>（只作用于攻击维度）。
    /// 关 5 不做硬墙的原因：佣兵招募（FeatureUnlock.MercRecruitOpen）的门槛就是「通第 5 关」，
    ///   这一战之前玩家还招不了新人，设太硬会卡死在「无法变强」的死循环里；真墙留给关 10（那时已能招人）。
    /// 只作用于第一章主线；2~8 章仍走 GRAND_WALL_STEP，副本/裂隙/支线 stageIdx 恒 0 取 [0]=1f 零影响。
    /// 想调手感只改本数组；实跑后按「Boss 挥几刀/剩多少血」回标。
    /// </summary>
    // 【2026-11-24 主人拍板「曲线要有峰有谷，且下个高潮比上一个更高」】关 6~9 的逐关递增归 1：
    //   旧值 1.14/1.18/1.22/1.27 是给「直线爬坡」补味道的，现在 stage_stat_scale 已经是波浪
    //   （关6 谷2 1.14 / 关7 1.20 / 关8 峰3 1.38 / 关9 谷3 1.26），两层同向叠乘后实算：
    //     关8 精英 1.38×1.22 = 1.684、关9 普通 1.26×1.27 = 1.600，而关10 大 Boss 只有 1.50×1.00 = 1.500
    //   → 关 9 比章末大 Boss 还厚，「大高潮收尾」直接失效（关9 成最高点）。
    //   归 1 之后：关3 精英 1.22 → 关8 精英 1.38（精英渐强）、关5 小Boss 1.30 → 关10 大Boss 1.50（Boss 渐强），
    //   每个峰后面都紧接谷（关4 1.08 / 关6 1.14 / 关9 1.26），关10 重新成为全章最高。
    //   本数组只保留关 5（半程小 Boss）的卡点；关 10 维持 1f ——
    //   关10 的难度走 CH1_FINAL_BOSS_ATK_DEV / CH1_FINAL_BOSS_HP_MUL（只作用于大 Boss 本体）。
    //   【2026-11-25 曾 1.10 → 1.20；2026-11-26 主人拍板「第一章还原、精英/Boss 只稍微提高」已回 1.10】
    //   1.20 会让关5 小 Boss 在「新 stage 曲线 + 章攻 0.45」之上再多 9% 血攻，合计远超「稍微」；
    //   现在第一章整章墙回到 1.10，精英/Boss 的加强只由章攻 0.45 与新 stage 曲线承担。
    //   第二章起的卡点关走 GetGrandWallBonus 里的 GRAND_WALL_STEP，不受本数组影响。
    static readonly float[] CH1_STAGE_WALL = { 1f, 1f, 1f, 1f, 1.10f, 1f, 1f, 1f, 1f, 1f };

    /// <summary>
    /// 【2026-11-18 立 / 2026-11-25 主人重定「第一章第10关要能卡住人，死 1~4 次」】
    /// 第一章关 10 大 Boss（forest_110 石灵）<b>专属攻击系数</b>，只乘攻击、不乘血量。
    /// 为什么单独开一条：全局 <see cref="BOSS_ATTACK_MUL"/> 会影响 8 章所有 Boss；
    ///   这里只补第一章关 10 这一个点。
    /// 【1.8 → 1.3 的原因】<see cref="ChapterAtkMulTable"/> 第 1 章已由 0.35 抬到 0.90（×2.57），
    ///   再乘 1.8 会变成一击必杀（无解）；1.3 时净效果 ≈ 改前的 ×1.86：
    ///   每下 ≈196（玩家 360 血 + 30% 防减 ⇒ 约 2.6 刀倒）—— 前半场还能扛、狂暴后才致命，
    ///   「血量下降 → 狂暴 → 暴击/攻速飙升」才是这次的主要压力来源，攻击只做底噪。
    /// 【2026-11-25 主人拍板「加难度不要加血、靠机制」】血量侧保持改前（<see cref="CH1_FINAL_BOSS_HP_MUL"/> 0.85、
    ///   <see cref="BOSS_HP_MUL"/> 2.0），Boss 血仍 ≈1700（7 秒打完）；
    ///   40% 血进入狂暴：攻速 ×<see cref="BOSS_ENRAGE_ATK_SPEED_MUL"/>、暴击率 → <see cref="BOSS_ENRAGE_CRIT_RATE"/>，攻击不加。
    /// ⚠ 别再拿 monster_stats 的 attackRange 判远近：Boss 的 atkRange 在 Monster.Init 里恒取 Ranged 世界值；
    ///   唯一真源是 monster_attack_style.csv 的 style。
    /// 调法：只改这一个数；实跑后按「玩家能扛几刀 / Boss 差多少血没死」回标。
    /// </summary>
    // 【2026-11-26 主人拍板】1.3 → 1.5：第一章普通怪已还原 0.35 章攻，精英/Boss 走 0.45（+29%）；
    // 章末大 Boss 再乘本值 1.5，净攻击 ≈ 11-24 的 1.15 倍 —— 只比原版稍强，不是 11-25 的碾压档。
    public const float CH1_FINAL_BOSS_ATK_DEV = 1.5f;

    /// <summary>
    /// 【2026-11-18 立 / 2026-11-25 主人重定「不要加血，血多拖长战斗让人烦躁」】
    /// 第一章关 10 大 Boss（forest_110 石灵）<b>专属血量系数</b>，只乘血量、不乘攻击。
    /// 【1.55 → 0.85 回退】战斗时长回到 ≈7 秒；本次加难全部走攻击 / 出招频率 / 预警，
    ///   不再用「堆血换试错次数」的做法。
    /// 【2027-01-01 主人报「Boss 扛不了几下」】0.85 → 1.30：CH1_HP_MUL 改为 1.4 并解除大 Boss 排除后，
    ///   0.85 会让关 10 大 Boss 薄于 1-5 小 Boss（763 vs 1188）；1.30 后大 Boss ≈1167，恢复「关 10 比关 5 肉」。
    /// 副本 / 裂隙 / 支线 / 竞技场零影响（条件含 IsFormalMainRun + BossKindOfStage==2）。
    /// </summary>
    public const float CH1_FINAL_BOSS_HP_MUL = 1.30f;

    public static float GetGrandWallBonus(int gameChapter, int grandIndex1Based, int stageIndex0Based)
    {
        // 【2026-11-18 主人拍板「不要硬加，前面几个可以有个提升」+「关 5 可以加」+「尽量血少攻高」】
        // 第一章改为逐关递进：关 1~4 不加、关 5（半程小 Boss）1.10 起逐关抬升、关 10 回到 1.00 血量不加。
        // 关 10 的卡点不在血量维度，而由 CH1_FINAL_BOSS_ATK_DEV 只加攻击 —— 「血薄打得快、一刀很痛」。
        // 只命中第一章，2~8 章逻辑原样保留。
        // 【路线 B】按关号 stageIdx 判（grand 恒 1 已失效）；副本/裂隙/支线 stageIdx 恒 0 → 取 [0]=1f，零影响。
        if (gameChapter == 1)
            return CH1_STAGE_WALL[Mathf.Clamp(stageIndex0Based, 0, CH1_STAGE_WALL.Length - 1)];
        if (stageIndex0Based != 4 && stageIndex0Based != 9) return 1f;   // 只有关5/关10
        return 1f + GRAND_WALL_STEP;
    }

    /// <summary>
    /// <b>怪物属性总倍率的唯一出口（带大关）</b> = 章倍率 × 大关爬坡 × 章内节台阶 × 章级卡点关。
    /// B2 落地后主线正式关一律走这个重载；副本/裂隙/支线岛传 grand=1（零影响）。
    /// 【2026-11-03 方案A】章内节台阶改按本章节数摊满 10 档（8/10 节章第 6 节起不再吃尾档）；
    /// 【2026-11-03 主人拍板】叠加每章 2 个卡点关（半程 Boss + 章末 Boss，各 +10%）。
    /// </summary>
    public static float GetStatScale(int gameChapter, int grandIndex1Based, int stageIndex0Based)
    {
        int subs = ActProgressionDefs.SubsPerGrandOf(gameChapter);
        return GetChapterStatScale(gameChapter)
             * GetGrandStatScale(grandIndex1Based)
             * GetStageStatScale(stageIndex0Based, subs)
             * GetGrandWallBonus(gameChapter, grandIndex1Based, stageIndex0Based);
    }

    // ===== 【2026-11-14 主人拍板「属性分维度爬坡 + 数个小高潮，不要一马平川」】=====
    // 正式主线关<b>逐关属性轮动偏差层</b>：叠在既有 章×座×节 曲线之上，让每一关都有
    // 「某一项明显涨了」的体感，而不是三项一起匀速爬：
    //   血 = 奇数关（第2/4关）+6% —— 肉度隔关涨，打得变久；
    //   攻 = 精英关 +10%（小高潮①）、末节 Boss 关 +8%（高潮②），其余关回落 —— 尖峰之间有呼吸；
    //   防 = 精英关 +5%、Boss 关 +6%。
    // 篇级大高潮不在这里（座5 半程墙 / 座10 章末墙 +10% 已有 GetGrandWallBonus）。
    // 唯一消费方 = Monster.Init 写 attr 三处（血/攻/防）；裂隙 / 副本 / 支线岛 / 引导不吃。
    // 【2026-11-24 主人拍板「要峰要谷，不要一马平川」】血量偏差<b>停用</b>（0）：
    //   原「奇数关 +6%」与关型无关，恰好把谷1(关4)/谷2(关6) 抬了回去、把峰3(关8)又推高 6%，
    //   等于削平新波浪。现在起伏<b>只在 stage_stat_scale 一张表里</b>（单点可调、可整体回退）。
    //   攻/防偏差<b>保留</b>：它们只在精英/Boss 关抬，方向与波浪一致（峰上加峰），不冲突。
    //   要恢复旧手感把 0f 改回 0.06f 即可。
    /// <summary>血偏差：奇数关 +6%（0 基 idx 1/3/5…）。2026-11-24 停用（0），起伏交给 stage_stat_scale。</summary>
    public const float STAGE_DEV_HP_ODD = 0f;
    /// <summary>攻偏差：精英关 +10%（小高潮①）。</summary>
    public const float STAGE_DEV_ATK_ELITE = 0.10f;
    /// <summary>攻偏差：末节 Boss 关 +8%（高潮②）。</summary>
    public const float STAGE_DEV_ATK_FINAL = 0.08f;
    /// <summary>防偏差：精英关 +5%。</summary>
    public const float STAGE_DEV_DEF_ELITE = 0.05f;
    /// <summary>防偏差：末节 Boss 关 +6%。</summary>
    public const float STAGE_DEV_DEF_FINAL = 0.06f;

    public static float GetStageStatDevHp(int stageIdx0Based)
        => Mathf.Max(0, stageIdx0Based) % 2 == 1 ? 1f + STAGE_DEV_HP_ODD : 1f;

    public static float GetStageStatDevAtk(bool eliteStage, bool finalStage)
        => 1f + (eliteStage ? STAGE_DEV_ATK_ELITE : 0f) + (finalStage ? STAGE_DEV_ATK_FINAL : 0f);

    public static float GetStageStatDevDef(bool eliteStage, bool finalStage)
        => 1f + (eliteStage ? STAGE_DEV_DEF_ELITE : 0f) + (finalStage ? STAGE_DEV_DEF_FINAL : 0f);
    // ===== 【2026-11-13 主人拍板「按章节的平均值加系数、必须比初始武器好」】装备攻击三档区间 =====
    /// <summary>档位系数下限（×本章普通怪平均 baseAttack）。真源 combat_tuning 表 EQUIP_ATK_TIER_*，缺表回退此处默认。</summary>
    public static float EquipAtkTierLo(string rarityId) =>
        rarityId == "UNCOMMON" ? CombatTuningTable.Get("EQUIP_ATK_TIER_UNCOMMON_LO", 2.05f)
        : rarityId == "RARE" ? CombatTuningTable.Get("EQUIP_ATK_TIER_RARE_LO", 2.6f)
        : rarityId == "LEGEND" ? CombatTuningTable.Get("EQUIP_ATK_TIER_LEGEND_LO", 4.8f)
        : CombatTuningTable.Get("EQUIP_ATK_TIER_NORMAL_LO", 1.2f);

    /// <summary>档位系数上限（×本章普通怪平均 baseAttack）。</summary>
    public static float EquipAtkTierHi(string rarityId) =>
        rarityId == "UNCOMMON" ? CombatTuningTable.Get("EQUIP_ATK_TIER_UNCOMMON_HI", 2.5f)
        : rarityId == "RARE" ? CombatTuningTable.Get("EQUIP_ATK_TIER_RARE_HI", 3.6f)
        : rarityId == "LEGEND" ? CombatTuningTable.Get("EQUIP_ATK_TIER_LEGEND_HI", 6.8f)
        : CombatTuningTable.Get("EQUIP_ATK_TIER_NORMAL_HI", 2.0f);

    /// <summary>
    /// 【2026-12-28 调装备成长】防具类平属性（HP / DEF / MAGIC_DEF / STRENGTH / INTELLIGENCE）的章节成长系数：
    /// 实际成长 = 1 + (chapterGrowth − 1) × 本值（1 = 原口径吃满；0 = 完全不吃章节成长）。
    /// 真源 combat_tuning 的 EQUIP_ARMOR_GROWTH_FACTOR，缺表回退 0.5。
    /// 攻击类（ATK / MAGIC_ATK）与速率类（IsRateAttr）不走这里，口径不变。
    /// 消费点唯一：RiftEquipGenerator.GrowthOfAttr（主属性 + 随机词条 + 洗炼共用）。
    /// </summary>
    public static float EquipArmorGrowthFactor => Mathf.Clamp01(CombatTuningTable.Get("EQUIP_ARMOR_GROWTH_FACTOR", 0.5f));

    // ===== 【2026-11-22 主人拍板「降数值 / 第一章不要有高过里程武器的」】第一章关卡掉落武器上限 =====
    // 真源 combat_tuning 表，缺表回退默认值（= 改动前不钳的上限值，行为不变可随时回退）。
    // 只在关卡结算掉落调用点（BattleManager.Settlement 传 capToMilestone:true）生效，
    // 抽奖 / 裂隙宝箱 / 局内商店 / 引导宝箱沿用 GenerateOne 默认 false，曲线一字不动。
    /// <summary>第一章关卡掉落武器主属性（攻 / 魔攻）上限。默认 10 = 里程暮火之杖模板魔攻 9.57×稀有系数附近。</summary>
    public static float Chapter1DropWeaponMainCap => CombatTuningTable.Get("CHAPTER1_DROP_WEAPON_MAIN_CAP", 10f);
    /// <summary>第一章关卡掉落武器火伤词条上限。默认 7 = 略低于里程暮火随机火伤 8 点。</summary>
    public static float Chapter1DropWeaponFireCap => CombatTuningTable.Get("CHAPTER1_DROP_WEAPON_FIRE_CAP", 7f);

    // ===== 2026-09-21：以下 15 项已迁 combat_tuning 表，默认值 = 原硬编码值（零行为变化）=====
    /// <summary>精英额外 TTK 血量倍率（叠在章节系数上）</summary>
    public static float ELITE_TTK_HP_MUL => CombatTuningTable.Get("ELITE_TTK_HP_MUL", 1.15f);
    /// <summary>Boss 额外 TTK 血量倍率</summary>
    public static float BOSS_TTK_HP_MUL => CombatTuningTable.Get("BOSS_TTK_HP_MUL", 1.35f);
    /// <summary>
    /// Boss 额外 TTK【攻击】倍率。原先只有血量加成没有攻击加成，
    /// 第 8 章 Boss 攻击反而低于自家远程杂兵，故补上（2026-09-18 用户拍板）。
    /// 剧情 Boss 想更狠就单独调 monster_stats 表里的 baseAtk，不要把这里往上堆。
    /// </summary>
    public static float BOSS_TTK_ATK_MUL => CombatTuningTable.Get("BOSS_TTK_ATK_MUL", 1.35f);
    /// <summary>
    /// 精英血量 = 本章普通怪平均 baseHp × 本值。
    /// 原先写死 MONSTER_ELITE_HP=105，第 3 章起精英比本章杂兵还脆（第 8 章只剩 19%），
    /// 改为按章推导后自动跟随数值表（2026-09-18 用户拍板）。表缺数据时回退旧常量。
    /// </summary>
    public static float ELITE_HP_FROM_CHAPTER_AVG => CombatTuningTable.Get("ELITE_HP_FROM_CHAPTER_AVG", 2.6f);
    /// <summary>精英攻击 = 本章普通怪平均 baseAttack × 本值</summary>
    public static float ELITE_ATK_FROM_CHAPTER_AVG => CombatTuningTable.Get("ELITE_ATK_FROM_CHAPTER_AVG", 1.6f);
    /// <summary>Boss 进入阶段 2 的血量比例（≤ 则换招）</summary>
    public static float BOSS_PHASE2_HP_RATIO => CombatTuningTable.Get("BOSS_PHASE2_HP_RATIO", 0.75f);
    public static float BOSS_PHASE2_DAMAGE_MUL => CombatTuningTable.Get("BOSS_PHASE2_DAMAGE_MUL", 1.4f);
    public static float BOSS_PHASE2_RADIUS_MUL => CombatTuningTable.Get("BOSS_PHASE2_RADIUS_MUL", 1.5f);
    public static float BOSS_PHASE2_TELEGRAPH => CombatTuningTable.Get("BOSS_PHASE2_TELEGRAPH", 1.7f);
    /// <summary>Boss 一阶段技能预警时长</summary>
    public static float BOSS_PHASE1_TELEGRAPH => CombatTuningTable.Get("BOSS_PHASE1_TELEGRAPH", 2.4f);
    /// <summary>Boss 阶段切换时的预警时长</summary>
    public static float BOSS_PHASE_SHIFT_TELEGRAPH => CombatTuningTable.Get("BOSS_PHASE_SHIFT_TELEGRAPH", 2.5f);

    // ===== 【2026-11-09 主人拍板】红圈双圈 + 分类（精英小/3秒，Boss 大/4秒）=====
    /// <summary>浅色范围圈：预警第一秒就显示完整范围。</summary>
    public const float TELEGRAPH_RANGE_ALPHA = 0.28f;
    /// <summary>深色进度圈：从中心缩放 0 放大到与范围圈一样大，用时＝预警时长。</summary>
    public const float TELEGRAPH_PROGRESS_ALPHA = 0.85f;
    /// <summary>红圈视觉椭圆的 Y 压扁比例；伤害判定按同一比例折算，保证演出与判定同位。</summary>
    public const float TELEGRAPH_DISC_Y_RATIO = 0.35f;
    /// <summary>精英红圈半径上限（小一点）。</summary>
    public const float TELEGRAPH_ELITE_RADIUS = 2.6f;
    /// <summary>【已废弃 2026-11-18】Boss 红圈半径下限（大一点）。新口径见 TELEGRAPH_BOSS_RADIUS_MUL；本常量仅保留给尚未迁移的引用点，勿在新逻辑使用。</summary>
    public const float TELEGRAPH_BOSS_RADIUS = 4.5f;
    /// <summary>【2026-11-18 主人拍板】Boss 红圈半径 = 不透明宽 × 本值，替代原 4.5 硬下限。</summary>
    public const float TELEGRAPH_BOSS_RADIUS_MUL = 2f;
    /// <summary>【2026-11-18 主人拍板】Boss 二阶段红圈深血红。仅 RGB；alpha 仍由 TELEGRAPH_PROGRESS_ALPHA / TELEGRAPH_RANGE_ALPHA 决定。</summary>
    public static readonly Color TELEGRAPH_ENRAGED_COLOR = new Color(1f, 0.02f, 0.02f, 1f);
    /// <summary>
    /// 【2026-11-26 主人拍板「预警要读秒，别让玩家看久了钝掉」】预警最后这段比例内切到醒目色 + 一次短震：
    /// 进度 ≥ (1 - 本值) 时双圈染成 TERMINAL 色，跨线那一帧轻震一下。只改视觉，不动预警时长 / 判定 / 圆心。
    /// 两条预警路径共用：近战 Boss 攒槽圈（AdvanceHpSkillCharge）与固定秒数协程（CoSkillTelegraphThenCast）。
    /// 设 0 即关闭整个临门一脚。
    /// </summary>
    public const float TELEGRAPH_TERMINAL_WINDOW_RATIO = 0.16f;
    /// <summary>临门一脚的醒目色（仅 RGB，alpha 仍走原圈 alpha，避免圈突然变实心糊住地面）。</summary>
    public static readonly Color TELEGRAPH_TERMINAL_COLOR = new Color(1f, 0.82f, 0.12f, 1f);
    /// <summary>跨线短震的幅度 / 时长（很轻，只是"要砸了"的一记提示，不与释放震叠加成一坨）。</summary>
    public const float TELEGRAPH_TERMINAL_SHAKE_AMP = 0.045f;
    public const float TELEGRAPH_TERMINAL_SHAKE_DUR = 0.09f;
    // ===== 【2026-11-28】前期肉盾 Boss「石灵」专属直线冲撞（mon_charge）=====
    /// <summary>冲撞长条长度（世界单位）：预警长条 = 冲刺走廊总长。</summary>
    public static float BOSS_CHARGE_LENGTH => CombatTuningTable.Get("BOSS_CHARGE_LENGTH", 9f);
    /// <summary>冲撞长条半高（Y，世界单位）：Y 方向跑出这条走廊即可真躲开。</summary>
    public static float BOSS_CHARGE_HALF_HEIGHT => CombatTuningTable.Get("BOSS_CHARGE_HALF_HEIGHT", 0.75f);
    /// <summary>冲撞移动速度 = 自身移速 × 本倍率。</summary>
    public static float BOSS_CHARGE_SPEED_MUL => CombatTuningTable.Get("BOSS_CHARGE_SPEED_MUL", 4.5f);
    /// <summary>冲撞命中眩晕时长（秒）：与砸地共用同一个眩晕出口，不另起数值。</summary>
    public const float BOSS_CHARGE_STUN_SEC = 1.0f;
    /// <summary>长条视觉底色 alpha（满长度铺底的浅红）。</summary>
    public const float CHARGE_LANE_RANGE_ALPHA = 0.28f;
    /// <summary>长条内进度填充 alpha（从左端 0 涨到满的深红）。</summary>
    public const float CHARGE_LANE_PROGRESS_ALPHA = 0.85f;

    /// <summary>精英预警时长（秒）。</summary>
    public const float TELEGRAPH_ELITE_SEC = 3f;
    /// <summary>Boss 预警时长（秒）。【2026-12-12 主人拍板】2.4 → 1.5。</summary>
    /// 这是<b>唯一真正生效</b>的 Boss 预警开关（`Monster.Skills` / `Monster.Boss` 共用）；
    /// 表里 `BOSS_PHASE1/2_TELEGRAPH` 两个键没有被任何代码消费，别再按那两行调。
    public const float TELEGRAPH_BOSS_SEC = 1.5f;
    /// <summary>Boss 主动技伤害倍率（相对精英 tier=1f 再乘一次）。【2026-11-24 主人拍板】+20% → 1.2f。</summary>
    public const float BOSS_SKILL_DAMAGE_MUL = 1.2f;
    /// <summary>精英/Boss 红圈/扇形预警结束、技能真正释放时的震屏：Boss 震屏幅度</summary>
    public static float BOSS_SKILL_RELEASE_SHAKE_AMP => CombatTuningTable.Get("BOSS_SKILL_RELEASE_SHAKE_AMP", 0.18f);
    /// <summary>精英/Boss 红圈/扇形预警结束、技能真正释放时的震屏：Boss 震屏时长</summary>
    public static float BOSS_SKILL_RELEASE_SHAKE_DUR => CombatTuningTable.Get("BOSS_SKILL_RELEASE_SHAKE_DUR", 0.26f);

    // ===== Boss 狂暴机制（只加这一种；仅改攻击间隔，不动伤害/属性缩放）=====
    /// <summary>Boss 狂暴总开关（安全阀）。false=完全关闭；true=二阶段按 BOSS_ENRAGE_ATK_SPEED_MUL 加速。</summary>
    public static bool BOSS_ENRAGE_ENABLED => CombatTuningTable.GetBool("BOSS_ENRAGE_ENABLED", true);
    /// <summary>【已废弃 2026-11-18】狂暴起始章节：章节门槛已取消，所有 Boss 二阶段均生效。常量保留兼容配置表，勿在新逻辑使用。</summary>
    public static int BOSS_ENRAGE_MIN_CHAPTER => CombatTuningTable.GetInt("BOSS_ENRAGE_MIN_CHAPTER", 5);
    /// <summary>触发狂暴的血量阈值（当前/最大 ≤ 此值触发）。0.40=低于 40%。</summary>
    public static float BOSS_ENRAGE_HP_RATIO => CombatTuningTable.Get("BOSS_ENRAGE_HP_RATIO", 0.40f);
    /// <summary>【2026-11-18 主人拍板】Boss 狂暴攻速倍率（原 1.5 线性曲线已废弃，见 HpScaledAttackSpeedMul）。攻击间隔 ÷本值。</summary>
    /// 【2026-11-25 主人拍板「靠机制加难度：狂暴 = 暴击 + 攻速，攻击不加」】判据改为「狂暴」（40% 血）时刻；默认回退值同步到表值 1.8。
    public static float BOSS_ENRAGE_ATK_SPEED_MUL => CombatTuningTable.Get("BOSS_ENRAGE_ATK_SPEED_MUL", 1.8f);
    /// <summary>
    /// 【2026-11-25 主人拍板】狂暴时 Boss 的暴击率<b>目标绝对值</b>（基础 0.05 → 0.30）。
    /// 消费点唯一 = <c>Monster.Boss.GetLowHpCritRateBonus</c>（返回差值，接普攻 / 技能两条伤害链），
    /// 不直接写 attr，避免 RecalcAllAttr 把绝对值冲回基础值。
    /// 攻击力不动 —— 压力来自「更快的暴击连击」，玩家靠走位/护盾规避，而不是被数值碾。
    /// </summary>
    public static float BOSS_ENRAGE_CRIT_RATE => CombatTuningTable.Get("BOSS_ENRAGE_CRIT_RATE", 0.30f);
}
