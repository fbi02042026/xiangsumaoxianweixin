using System.Collections.Generic;

/// <summary>
/// 玩家技能的「局内抽卡元数据」：稀有度 / 流派 / 职业亲和。
/// 刻意不放进 player_skills CSV，避免 Cook 流程与旧存档兼容负担；
/// 表内显式登记已知技能，未登记的走启发式兜底（保证加技能不会漏抽卡权重）。
/// </summary>
public static class SkillDraftMeta
{
    public struct Meta
    {
        public SkillRarity Rarity;
        public SynergyTag Tag;
        /// <summary>亲近职业（PlayerJobId 的整数值）；-1 = 通用，任何职业都能吃满亲和加成。</summary>
        public int JobAffinity;
        /// <summary>是否进入局内抽卡池。</summary>
        public bool InDraftPool;
    }

    /// <summary>职业亲和加成：伤害 ×1.2，冷却 ×0.85。</summary>
    public const float AffinityDamageMul = 1.2f;
    public const float AffinityCooldownMul = 0.85f;

    /// <summary>
    /// 稀有度登记表的**唯一真源**。
    /// <para>2026-10-05 主人拍板：**没有史诗品质**（品质统一三档 普通 / 稀有 / 传奇，
    /// 跟装备表 NORMAL/RARE/LEGEND、佣兵三档对齐）→ 原来的 5 个史诗技能已并进「传说」。</para>
    /// <para>🔴 2026-11-05 主人拍板：技能图标自带稀有度边框，数值与边框对齐 ——
    /// 普通档(白) = 护盾(圣盾壁垒) / 加血(治愈之泉)；
    /// 【2026-11-25 主人拍板：新增优秀(绿)档，边框用装备绿框 zhuangbeilv 同色系】
    /// 优秀档(绿) = 攻击提升(战意爆发) / 暴击(致命专注)；
    /// 稀有档(蓝) = 重劈(重斩) / 攻击加速(疾风架势)；
    /// **其余（天雷裁决/风龙卷/星落）为传奇档**。
    /// 改稀有度只动本表；抽卡权重 / 概率公示 / 升星上限 / 卡面战力全部由本表派生，不另改第二处。</para>
    /// </summary>
    static readonly Dictionary<string, Meta> Table = new Dictionary<string, Meta>
    {
        // —— 基础 6 技（普通 3 + 稀有 2 + 传奇 1，与图标边框一致）——
        { "heal_spring",     M(SkillRarity.Common,    SynergyTag.Guard,   (int)PlayerJobId.Priest) },
        { "holy_barrier",    M(SkillRarity.Common,    SynergyTag.Guard,   (int)PlayerJobId.SwordShield) },
        { "battle_surge",    M(SkillRarity.Uncommon,  SynergyTag.Combo,   (int)PlayerJobId.Berserker) },
        { "gale_stance",     M(SkillRarity.Rare,      SynergyTag.Combo,   (int)PlayerJobId.Heavy) },
        { "deadly_focus",    M(SkillRarity.Uncommon,  SynergyTag.Combo,   (int)PlayerJobId.Ranger) },
        { "thunder_verdict", M(SkillRarity.Legendary, SynergyTag.Thunder, (int)PlayerJobId.Mage) },

        // —— 2026-11-05 pixelfx 新技（主人边框分类：重劈=稀有(蓝)，龙卷/星落=传奇）——
        { "heavy_cleave",    M(SkillRarity.Rare,      SynergyTag.Combo,   (int)PlayerJobId.Berserker) },
        { "whirlwind",       M(SkillRarity.Legendary, SynergyTag.Combo,   (int)PlayerJobId.Heavy) },
        { "starfall",        M(SkillRarity.Legendary, SynergyTag.Summon,  (int)PlayerJobId.Ranger) },

        // —— 2026-11-13 职业自带技能：走独立攒槽通道，不进局内抽卡池 ——
        // 不登记会走 FallbackMeta(InDraftPool=true) 被 DraftPool 抽出来；M() 工厂写死 true，这里直接构造。
        { "career_charge",  new Meta { Rarity = SkillRarity.Rare, Tag = SynergyTag.Combo,  JobAffinity = (int)PlayerJobId.SwordShield, InDraftPool = false } },
        { "career_scatter", new Meta { Rarity = SkillRarity.Rare, Tag = SynergyTag.Combo,  JobAffinity = (int)PlayerJobId.Ranger,      InDraftPool = false } },
        { "career_orb",     new Meta { Rarity = SkillRarity.Rare, Tag = SynergyTag.Summon, JobAffinity = (int)PlayerJobId.Mage,        InDraftPool = false } },

        // 🔴 2026-11-05 主人确认「没让做过」：原 2026-09-15「技能池 13→24」扩充的 18 个技能
        // （flame_burst/thunder_chain/wolf_volley/war_banner/iron_wall/frost_nova/blood_harvest/
        //   swift_mend/sacred_revival/stone_skin/aegis_oath/bull_rush/quake_slam/hawk_eye/
        //   arrow_storm/spirit_wolf/blade_storm/arcane_flame）在技能数值迁 player_skills.csv 时
        // **没有对应表行**，抽卡池（只遍历 PlayerSkillDefs.All）永远刷不出来 = 死登记，已整批删除。
        // 以后加新技能：player_skills.csv 加行 + Cook 出 bytes + 本表登记稀有度，三处齐才算进池。
    };

    static Meta M(SkillRarity r, SynergyTag tag, int jobAffinity)
    {
        return new Meta { Rarity = r, Tag = tag, JobAffinity = jobAffinity, InDraftPool = true };
    }

    /// <summary>未知 id 的兜底元数据（仍在抽卡池内，权重按稀有）。</summary>
    static readonly Meta FallbackMeta = new Meta
    {
        Rarity = SkillRarity.Rare,
        Tag = SynergyTag.None,
        JobAffinity = -1,
        InDraftPool = true
    };

    public static Meta Get(string skillId)
    {
        if (!string.IsNullOrEmpty(skillId) && Table.TryGetValue(skillId, out var m))
            return m;
        return FallbackMeta;
    }

    public static SkillRarity Rarity(string skillId) => Get(skillId).Rarity;
    public static SynergyTag Tag(string skillId) => Get(skillId).Tag;
    public static bool InDraftPool(string skillId) => Get(skillId).InDraftPool;

    /// <summary>
    /// 技能品质 → 基础冷却秒数（唯一出口）。
    /// 【2026-12-28 主人拍板「技能冷却时间有点短 按品质来定 注意还要有个短的公共cd 防止连放」】
    /// 职业技能（底部槽 0）冷却不再用 player_skills 表里的 2.5~4 秒（可连放），统一按品质从本表取值；
    /// 品质越高技能越强 → 冷却越长。携带技能（抽卡池）仍按表内各自的 15~24 秒，不在此覆盖。
    /// 公共 CD（任意两次技能释放的最小间隔）另见 <see cref="GameConfig.PLAYER_SKILL_GCD"/>。
    /// </summary>
    public static float CooldownOf(SkillRarity r)
    {
        switch (r)
        {
            case SkillRarity.Legendary: return 12f;
            case SkillRarity.Epic: return 8f;       // 已废弃档，保留兜底
            case SkillRarity.Rare: return 8f;
            case SkillRarity.Uncommon: return 6f;
            default: return 5f;
        }
    }

    /// <summary>当前所选职业是否吃满该技能的亲和加成。</summary>
    public static bool IsAffinity(string skillId, PlayerJobId job)
    {
        int affinity = Get(skillId).JobAffinity;
        return affinity < 0 || affinity == (int)job;
    }

    /// <summary>每星伤害增幅：线性 +18%/星（1 星 = 1.0）。
    /// 2026-09-15 由 +28% 下调：技能从能量制改纯 CD 制后释放频率大增，原曲线会滚雪球。</summary>
    public const float StarDamageStep = 0.18f;

    /// <summary>每星冷却缩减：线性 -6%/星（1 星 = 1.0，越高越短）。
    /// 【2026-10-21 主人拍板】已停用：星级不再减 CD，见 <see cref="StarCooldownMul"/> 仅供回退。</summary>
    public const float StarCooldownStep = 0.06f;

    /// <summary>每星增益幅度：线性 +18%/星，与伤害同曲线（1 星 = 1.0）。
    /// 2026-09-15 起治疗量与增益幅度也吃星级，不再只涨冷却。</summary>
    public const float StarBuffStep = 0.18f;

    /// <summary>每星增益持续：线性 +6%/星（1 星 = 1.0），与冷却缩减对称，上限 2.0 倍。</summary>
    public const float StarDurationStep = 0.06f;

    /// <summary>星级 → 伤害倍率（1 星 = 1.0）。</summary>
    public static float StarDamageMul(int star)
    {
        int s = star < 1 ? 1 : star;
        return 1f + (s - 1) * StarDamageStep;
    }

    /// <summary>
    /// 星级 → 伤害倍率，**步长可覆盖**（1 星 = 1.0）。
    /// <para>【2026-10-11 主人拍板】天雷裁决削弱后单独定成长曲线：每星只 +10%（表列 <c>starDamageStep</c>），
    /// 比全局的 +18% 低 —— 别的技能不受影响。<c>step &lt;= 0</c> 时回退全局 <see cref="StarDamageStep"/>。</para>
    /// </summary>
    public static float StarDamageMul(int star, float step)
    {
        int s = star < 1 ? 1 : star;
        float k = step > 0f ? step : StarDamageStep;
        return 1f + (s - 1) * k;
    }

    /// <summary>
    /// 星级 → 冷却倍率（1 星 = 1.0，越高越短）。
    /// 【2026-10-21 主人拍板】星级不再减 CD —— <c>RunDraftDirector.BuildRunSkill</c> 与
    /// <c>DraftRewardDetailUI</c> 已摘调用，本方法仅供回退，别再接新调用点。
    /// </summary>
    public static float StarCooldownMul(int star)
    {
        int s = star < 1 ? 1 : star;
        float mul = 1f - (s - 1) * StarCooldownStep;
        return mul < 0.6f ? 0.6f : mul;
    }

    /// <summary>星级 → 治疗量 / 增益幅度倍率（1 星 = 1.0）。与伤害同曲线。</summary>
    public static float StarBuffMul(int star)
    {
        int s = star < 1 ? 1 : star;
        return 1f + (s - 1) * StarBuffStep;
    }

    /// <summary>星级 → 增益持续秒数倍率（1 星 = 1.0，越高越久，封顶 2.0）。</summary>
    public static float StarDurationMul(int star)
    {
        int s = star < 1 ? 1 : star;
        float mul = 1f + (s - 1) * StarDurationStep;
        return mul > 2f ? 2f : mul;
    }
}
