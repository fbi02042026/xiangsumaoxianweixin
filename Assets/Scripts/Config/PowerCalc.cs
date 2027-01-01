using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 战力换算唯一真源：抽卡卡面显示的「+N 战力」与本局实际入账（RunLoadout.TotalPower）
/// 必须共用同一套函数，禁止各写各的。
/// <para>口径（主人 2026-10-12 拍板，2026-10-17 修订）：
/// DPS = 攻击 × (1 + 暴击率) × 每秒攻击次数；
/// Power = POWER_BASE + POWER_PER_DPS × DPS + POWER_PER_HP × 血量 + POWER_PER_DEF × (物防+魔防)。
/// 底盘 POWER_BASE 是纯常数（无等级）；血量/防御 2026-10-17 起计入权重（主人：涨的少不能不涨），
/// 暴击伤害/移速等其余属性仍不计。</para>
/// <para>2026-10-20 方案 B：装备类提示值升级为换装真值 <see cref="EquipSwapPowerDelta"/>
/// （副本 AttrSystem 全链路模拟，与头顶飘字/TotalPower 同源）；<see cref="EquipPowerDelta"/>
/// 保留为城镇等非战斗环境的卡面预估分支与技能/佣兵权重的底座。</para>
/// </summary>
public static class PowerCalc
{
    /// <summary>战力系数：1 点 DPS 折合多少战力。与 RunLoadout.TotalPower 共用同一份字面量，不许两处各写。</summary>
    public const float POWER_PER_DPS = 4.42267f;

    /// <summary>战力系数：1 点生命上限折合多少战力（2026-10-17 主人拍板：血量计入战力）。</summary>
    public const float POWER_PER_HP = 0.15f;

    /// <summary>战力系数：1 点防御（物防/魔防同系数）折合多少战力（2026-10-17 主人拍板）。</summary>
    public const float POWER_PER_DEF = 2.5f;

    /// <summary>战力底盘（纯常数，无等级）。与 RunLoadout.TotalPower 共用同一份字面量。</summary>
    public const float POWER_BASE = 130.50f;

    // ============================================================
    // 【2026-12-20】主线关卡入口「推荐战力」（冒险页 DetailPanel 一行）
    // ============================================================
    /// <summary>
    /// 战力不足临界战力比：当前战力 &lt; 推荐 × 此值 ⇔ 估计战胜机率 &lt; 60%（2026-12-26 主人拍板：
    /// 「真的战力不足的话应该战胜机率不足 60%」）。真源 = combat_tuning 的 POWER_REC_WARN_RATIO（0.75）；
    /// 本常量是缺表时的回退值（与表内值同源）。0.75 的由来：新档三职业起步战力（剑盾≈254 / 游侠≈215 /
    /// 法师≈207）对第 1 章推荐 260 的比例最低 0.785，保证「什么都没做」也能正常打第 1 章。
    /// </summary>
    public const float POWER_REC_WARN_RATIO = 0.75f;

    /// <summary>【2026-12-26】主线章节「战力不足」临界估计胜率：低于此值才标红（主人拍板 60%）。</summary>
    public const float POWER_WIN_RATE_MIN = 0.60f;

    /// <summary>
    /// 【2026-12-26】达到章节推荐战力时的估计胜率（线性模型锚点）。
    /// 与 <see cref="POWER_WIN_RATE_MIN"/>、<see cref="RecommendedPowerWarnRatio"/> 共同决定斜率：
    /// 表内 0.75 时 = 战力比每低 25% 胜率低 10%（推荐战力 = 70% 胜率，0.75×推荐 = 60% 胜率）。
    /// </summary>
    public const float POWER_WIN_RATE_AT_REC = 0.70f;

    /// <summary>
    /// 8 章推荐战力缺表回退值（与 combat_tuning 的 POWER_REC_CH1..8 同源；改数值改表，不动这里）。
    /// 锚点 = LicenceDefs 考核战力门槛（城镇口径 TownPlayerPower）：E 400(通1章)/D 800/C 1300/B 2000/A 2800/S 3800(通6章)；
    /// CH1 = 初始剑盾 + 初始武器（攻 5+12、HP 220、双防 10.5）城镇战力 ≈263；CH7/CH8 按 +37% 外推。
    /// </summary>
    static readonly float[] DefaultChapterRecommendedPower = { 260f, 400f, 800f, 1300f, 2000f, 2800f, 3800f, 5200f };

    /// <summary>
    /// 第 chapter 章（1~8）推荐战力：真源 = combat_tuning 的 POWER_REC_CH{n}，缺表/缺 key 回退
    /// <see cref="DefaultChapterRecommendedPower"/>（与表内值同源）；越界返回 0（调用方据此隐藏）。
    /// 对比口径 = <see cref="TownTeamPower"/>（城镇出战总战力：主角含装备 + 上阵技能 + 队伍佣兵）。
    /// </summary>
    public static int ChapterRecommendedPower(int chapter)
    {
        if (chapter < 1 || chapter > DefaultChapterRecommendedPower.Length) return 0;
        return Mathf.RoundToInt(CombatTuningTable.Get("POWER_REC_CH" + chapter, DefaultChapterRecommendedPower[chapter - 1]));
    }

    /// <summary>战力不足临界比（combat_tuning 的 POWER_REC_WARN_RATIO，缺表回退 <see cref="POWER_REC_WARN_RATIO"/>）。</summary>
    public static float RecommendedPowerWarnRatio()
        => CombatTuningTable.Get("POWER_REC_WARN_RATIO", POWER_REC_WARN_RATIO);

    /// <summary>
    /// 【2026-12-26 主人拍板「真的战力不足的话应该战胜机率不足 60%」】主线第 chapter 章估计战胜机率（0~1）：
    /// 线性战力比模型 —— 战力比（我 / 推荐）= 1 时为 <see cref="POWER_WIN_RATE_AT_REC"/>（70%），
    /// = <see cref="RecommendedPowerWarnRatio"/>（表内 0.75）时恰为 <see cref="POWER_WIN_RATE_MIN"/>（60%）。
    /// 只用于冒险页「战力不足」红字与点击冒险确认框门禁，不参与任何战斗结算。
    /// </summary>
    public static float EstimateChapterWinRate(int myPower, int chapter)
    {
        int rec = ChapterRecommendedPower(chapter);
        if (rec <= 0 || myPower <= 0) return 0f;
        float ratio = (float)myPower / rec;
        float warnRatio = Mathf.Clamp(RecommendedPowerWarnRatio(), 0.05f, 0.95f);
        float slope = (POWER_WIN_RATE_AT_REC - POWER_WIN_RATE_MIN) / (1f - warnRatio);
        return Mathf.Clamp(POWER_WIN_RATE_AT_REC + (ratio - 1f) * slope, 0.05f, 0.95f);
    }

    /// <summary>主线第 chapter 章是否「战力不足」：估计战胜机率 &lt; <see cref="POWER_WIN_RATE_MIN"/>（60%）。</summary>
    public static bool IsPowerInsufficientForChapter(int myPower, int chapter)
        => myPower > 0 && ChapterRecommendedPower(chapter) > 0
           && EstimateChapterWinRate(myPower, chapter) < POWER_WIN_RATE_MIN - 0.0001f;

    /// <summary>
    /// 吸血折等效生命用的「一场战斗秒数」假设（2026-10-26 加进战力口径时定）。
    /// 依据：主线单场战斗 30~60 秒，取中位 45。吸血每秒回 DPS×ratio，T 秒累计 = 等效生命。
    /// 只影响吸血词条的战力读数，不影响战斗本身。
    /// </summary>
    public const float POWER_LIFESTEAL_BATTLE_SEC = 45f;

    // 统计的属性：四类输出属性 + 血量/防御生存属性（2026-10-17 起血防计入）。
    // 2026-10-26 主人拍板「加了属性肯定得加战力」两批放行：
    //   力量/智力 → Accumulate 只累计平量，折算段按职业 ×2 折进攻击/魔攻（与 AttrSystem 派生同口径）；
    //   减伤/闪避/吸血/暴伤/火冰 → 折算段按真实结算折等效防御/等效血量/期望乘区（与 PlayerPowerSegment 同式）。
    static bool IsCountedAttr(AttrType t)
        => t == AttrType.Attack || t == AttrType.MagicAttack
        || t == AttrType.CritRate || t == AttrType.AttackSpeed
        || t == AttrType.MaxHp || t == AttrType.Defense || t == AttrType.MagicDefense
        || t == AttrType.Vitality // 体质派生 +10 血 +1 防（AttrSystem.ApplyDerivedAttributes），按增量折算计入
        || t == AttrType.Strength || t == AttrType.Intelligence // 2026-10-26 起成长段 ×2 折攻/魔攻
        || t == AttrType.DamageReduce || t == AttrType.Dodge || t == AttrType.LifeSteal
        || t == AttrType.CritDamage || t == AttrType.FireDamage || t == AttrType.IceDamage; // 2026-10-26 生存/输出乘区批

    /// <summary>
    /// 一件装备带来的战力增量（不含底盘 POWER_BASE，底盘是固定的，涨跌只算 ΔDPS 部分）。
    /// <para>ΔDPS = (A+ΔA)×(1+Cr+ΔCr)×(S+ΔS) − A×(1+Cr)×S。</para>
    /// <para>基础值 A / Cr / S：
    /// ① 优先用 <see cref="Hero.Instance"/>.attr 实时取（与 RunLoadout.TotalPower 同口径，法系自动走 MagicAttack）；
    /// ② 取不到时（城镇抽卡等非战斗场景——这是<b>正常设计分支，不是异常</b>）改用职业表静态值，
    ///    攻击再叠上本装备自身攻击增量作为 A 的估算。此分支<b>不 LogError</b>，注释已标明是卡面预估、非运行时兜底。</para>
    /// <para>ΔA / ΔCr / ΔS 从 eq.attrBonus（含 globalBonus）累加；比例条目按「对基础值加成」折算成等效平量（卡面预估）。
    /// 力量/智力 2026-10-26 起按职业 ×2 折进攻击（与 AttrSystem 成长段派生同口径），城镇预估与战斗真值一致。</para>
    /// </summary>
    public static int EquipPowerDelta(EquipInstance eq)
    {
        if (eq == null) return 0;

        // 副手(OffHand)的攻击在生成期已按 EquipStatRollup.OffHandAttackCapRatio 封顶
        // （见 EquipInstance.ApplyTableDrivenWeaponAttack），运行时汇总再走 EquipStatRollup.CapOffHandAttack，
        // 因此这里直接读 eq.attrBonus 不重复乘封顶比例——否则会与 RunLoadout 实际入账对不上。
        // （OffHandAttackCapRatio 常量由 EquipStatRollup 统一定义，本函数不另写 0.85 字面量。）
        bool isOffHand = eq.slotType == EquipSlotType.OffHand;

        float flatA = 0f, pctA = 0f;
        float flatCr = 0f, pctCr = 0f;
        float flatS = 0f, pctS = 0f;
        float flatHp = 0f, pctHp = 0f;
        float flatDef = 0f, pctDef = 0f;
        float flatVit = 0f;
        float flatStr = 0f, flatInt = 0f;
        // 2026-10-26 生存/输出乘区批（全部加算小数/点值，掉落与模板两条路径口径已统一）
        float flatRed = 0f, flatDodge = 0f, flatLifeSteal = 0f, flatCritDmg = 0f, flatFire = 0f, flatIce = 0f;

        Accumulate(eq.globalBonus, isOffHand, ref flatA, ref pctA, ref flatCr, ref pctCr, ref flatS, ref pctS,
            ref flatHp, ref pctHp, ref flatDef, ref pctDef, ref flatVit, ref flatStr, ref flatInt,
            ref flatRed, ref flatDodge, ref flatLifeSteal, ref flatCritDmg, ref flatFire, ref flatIce);
        if (eq.attrBonus != null)
        {
            for (int i = 0; i < eq.attrBonus.Count; i++)
                Accumulate(eq.attrBonus[i], isOffHand, ref flatA, ref pctA, ref flatCr, ref pctCr, ref flatS, ref pctS,
                    ref flatHp, ref pctHp, ref flatDef, ref pctDef, ref flatVit, ref flatStr, ref flatInt,
                    ref flatRed, ref flatDodge, ref flatLifeSteal, ref flatCritDmg, ref flatFire, ref flatIce);
        }

        float A, Cr, S, HP, DF;
        var hero = Hero.Instance;
        if (hero != null && hero.attr != null)
        {
            // 优先：实时属性（与 RunLoadout.TotalPower 同口径，法系自动走 MagicAttack）
            A = hero.attr.GetAttr(PlayerJobBaseStats.CurrentAttackAttr());
            Cr = hero.attr.GetAttr(AttrType.CritRate);
            S = hero.attr.GetAttr(AttrType.AttackSpeed);
            HP = hero.attr.GetAttr(AttrType.MaxHp);
            DF = hero.attr.GetAttr(AttrType.Defense) + hero.attr.GetAttr(AttrType.MagicDefense);
        }
        else
        {
            // 城镇等非战斗场景：Hero 取不到是正常设计分支（抽卡在城镇进行），不是异常，不 LogError。
            // 这是卡面预估分支、非运行时兜底：用职业表静态基础值，攻击再叠上本装备自身攻击增量作为 A 的估算。
            if (PlayerJobBaseStats.TryGet(PlayerJobDefs.GetSelected(), out var row))
            {
                A = Mathf.Max(1f, row.BaseAtk + GameConfig.HERO_BASE_ATTACK_OFFSET);
                Cr = row.CritRate;
                S = row.AttackInterval > 0.05f ? 1f / row.AttackInterval : GameConfig.BASE_ATTACK_SPEED;
                HP = row.BaseHp;
                DF = row.BaseDef + row.BaseMagicDef;
            }
            else
            {
                // 表都没加载（极端情况）：给一个不崩的保守估计，仍不 LogError（非异常分支）。
                A = 1f; Cr = 0f; S = 1f; HP = 0f; DF = 0f;
            }
        }

        // 比例增量折算到基础值（近似真实属性系统的折算，卡面预估）
        // 【2026-10-26 主人拍板「加了属性肯定得加战力」】力量/智力按 AttrSystem.ApplyDerivedAttributes 同口径
        // 折进攻击：成长段 ×2（装备词条全是成长段，不存在基底部分）。物理系折力量、法系折智力 ——
        // 装备池已按职业过滤（equip_attr_ranges 第 12 列）两侧互斥，但模板件路径仍做个分流保险。
        // ⚠ 必须与 AttrSystem 派生系数同步改：那边 ×2 这边才 ×2，否则城镇预估与战斗真值两套数字。
        bool magicJob = PlayerJobBaseStats.IsMagicJob(PlayerJobDefs.GetSelected());
        float dA = flatA + pctA * A + (magicJob ? flatInt : flatStr) * 2f;
        float dCr = flatCr + pctCr * Cr;
        float dS = flatS + pctS * S;
        // 血量/防御增量（2026-10-17 起计入战力）；体质平量按派生口径折算（+10 血 +1 防）
        float dHp = flatHp + pctHp * HP + flatVit * 10f;
        float dDef = flatDef + pctDef * DF + flatVit * 1f;

        // 【2026-10-26 乘区批】与 PlayerPowerSegment 四个乘区同式（城镇无 Hero → 本装备增量≈全量，近似成立）：
        // 暴击期望（暴伤词条加算在默认倍率上）；元素（火/冰取大）；减伤/闪避折等效防御；吸血折等效生命。
        float critMulBase = GameConfig.DefaultCritMultiplier;
        float dpsMulBefore = 1f + Cr * (critMulBase - 1f);
        float dpsMulAfter = 1f + (Cr + dCr) * (critMulBase + flatCritDmg - 1f);
        float eleAfter = Mathf.Max(flatFire, flatIce) * GameConfig.FIRE_BONUS_PER_POINT;
        float dpsBefore = A * dpsMulBefore * S;
        float dpsAfter = (A + dA) * dpsMulAfter * (S + dS) * (1f + eleAfter);
        float dDps = dpsAfter - dpsBefore;

        float rd = Mathf.Min(0.5f, Mathf.Clamp01(flatRed) + Mathf.Clamp01(flatDodge));
        float defBaseEq = DF + DamageFormula.DefenseK;
        float defEq = defBaseEq * defBaseEq / 100f * rd;
        float hpEq = dpsAfter * Mathf.Max(0f, flatLifeSteal) * POWER_LIFESTEAL_BATTLE_SEC;

        return Mathf.RoundToInt(POWER_PER_DPS * dDps
            + POWER_PER_HP * (dHp + hpEq) + POWER_PER_DEF * (dDef + defEq));
    }

    /// <summary>
    /// 技能带来的战力增量：稀有度权重 90，星级权重 140（与 RunLoadout.TotalPower 技能段同口径）。
    /// 新技能 star 传 1；技能升星传下一星。
    /// </summary>
    public static int SkillPowerDelta(SkillRarity rar, int star)
        => SkillRarityUtil.Rank(rar) * 90 + Mathf.Max(1, star) * 140;
        // 2026-11-25 技能加优秀（绿）档：档位高低一律走 SkillRarityUtil.Rank，
        // 原来直接 (int)rar 会让绿档（枚举值 4，追加在尾部）战力反超传说。

    /// <summary>
    /// 佣兵带来的战力增量：等级权重 70，星级权重 110（与 RunLoadout.TotalPower 佣兵段同口径）。
    /// </summary>
    public static int MercPowerDelta(int level, int star)
        => Mathf.Max(1, level) * 70 + Mathf.Max(1, star) * 110;

    // ============================================================
    // 战力真值（2026-10-20 主人拍板「提示增加的战力必须与实际一致」）
    // ============================================================

    /// <summary>
    /// 穿上 newEq（顶掉同槽旧件）后的战力差 —— <b>与头顶飘字 / RunLoadout.TotalPower 同一真值</b>。
    /// 用一次性 <see cref="AttrSystem"/> 副本按 Hero.RecalcAttr 完整链路重算：
    /// 职业表 + 天赋 + 传说武器 + 装备表（强化倍率/副手封顶/技能被动）+ tempBuffs + 武器类型攻速乘区，
    /// 玩家段与 RunLoadout.TotalPower 同式同取整。副本算完即弃，不碰 Hero / 背包本体状态
    /// （这是抽卡/弹窗时的确定性模拟，不是运行时兜底）。
    /// <para>非战斗环境（城镇等取不到 Hero/背包）回退卡面预估 <see cref="EquipPowerDelta"/>
    /// —— 正常设计分支，非异常。</para>
    /// <para>已知残余差异：玩家头顶挂着定时攻击 buff 时，飘字读数含 buff 缩放，本函数给的是
    /// 去 buff 真值；buff 过期后两者一致。</para>
    /// </summary>
    public static int EquipSwapPowerDelta(EquipInstance newEq)
    {
        if (newEq == null) return 0;
        var bag = BattleBagSystem.Instance;
        var hero = Hero.Instance;
        if (bag == null || hero == null || hero.attr == null)
            return EquipPowerDelta(newEq);   // 城镇等非战斗场景：卡面预估分支（正常设计，不是异常）

        int segAfter = SimPlayerSegment(bag, newEq);    // 换上新件（快照内部顶掉同槽旧件）
        int segBefore = SimPlayerSegment(bag, null);    // 当前穿戴（同一模拟器，口径自洽）
        return segAfter - segBefore;
    }

    /// <summary>
    /// 用副本 AttrSystem 重算给定换装方案下的玩家属性段战力。
    /// 链路必须与 Hero.RecalcAttr 逐项对齐：BuildBonusListForSet（装备表）→ tempBuffs →
    /// RecalcAllAttr → 武器类型攻速乘区。两侧都用副本，天然剔除定时 buff 层的随机干扰。
    /// </summary>
    static int SimPlayerSegment(BattleBagSystem bag, EquipInstance newEq)
    {
        var set = bag.SnapshotEquippedAfterSwap(newEq, out _);
        var bonus = EquipStatRollup.BuildBonusListForSet(set);
        var bm = BattleManager.Instance;
        if (bm != null && bm.tempBuffs != null)
            bonus.AddRange(bm.tempBuffs);               // 与 Hero.RecalcAttr 同链路（强化卡参与重算）

        var replica = new AttrSystem(AttrOwnerKind.Player);
        // 【2026-10-26】补等级倾向（基底 + level-1）：之前副本只写 BASE_*，高等级玩家（狂战力量/
        // 法师智力/游侠敏捷/剑盾体质）模拟侧吃不到 → 随属性放大的词条净差偏低。
        // 与 LevelSystem.RestoreHeroLevel 对 hero.attr 的回填同源同口径。
        LevelSystem.ApplyTendencyToAttr(replica, LevelSystem.CurrentLevel);
        replica.RecalcAllAttr(bonus);
        ApplyWeaponAttackSpeedMul(replica, set);
        return PlayerPowerSegment(replica);
    }

    /// <summary>
    /// 玩家属性段战力：与 <see cref="RunLoadout.TotalPower"/> 玩家段同一函数（TotalPower 直接调这里，不许再抄一份）。
    /// <para>2026-10-26 主人拍板「加了属性肯定得加战力」升级，四个乘区全部对齐真实结算（DamageFormula / UnitBase.Combat）：
    /// ① 暴击期望 = 1 + Cr×(暴伤倍率-1) —— 暴伤=默认 2.0 时退化为旧式 (1+Cr)，装备「暴击伤害」词条从此计入；
    /// ② 元素 = ×(1 + max(火,冰)×0.01) —— UnitBase.Combat.ResolveElementalBonus 只取较大一系，这里同样 max 不相加；
    /// ③ 减伤/闪避折等效防御 —— 二者都是受击期望乘区，EHP ×1/(1-r)，一阶等效防御点数 = (def+100)²/100 × r，
    ///    加进防御段（def=DamageFormula.DefenseK=100 的减伤公式基准，def 取当前双防合计，r 上限闸 0.5 防极端堆叠）；
    /// ④ 吸血折等效生命 = DPS×ratio×一场战斗秒数（POWER_LIFESTEAL_BATTLE_SEC），加进血量段。</para>
    /// <para>🔴 向后兼容：不穿减伤/闪避/吸血/暴伤/元素装备时，①③④ 全部退化为旧式，数字与旧口径完全一致。</para>
    /// </summary>
    public static int PlayerPowerSegment(AttrSystem a)
    {
        float attack = a.GetAttr(PlayerJobBaseStats.CurrentAttackAttr());
        float critRate = a.GetAttr(AttrType.CritRate);
        float attackSpeed = a.GetAttr(AttrType.AttackSpeed);

        // ① 暴击期望乘区（CritMultiplier 的战力侧复刻：基底默认 2.0，装备暴伤加算在其上）
        float critMul = a.GetAttr(AttrType.CritDamage);
        if (critMul <= 1.01f) critMul = GameConfig.DefaultCritMultiplier;

        // ② 元素乘区（火/冰取大，与 ResolveElementalBonus 同口径）
        float ele = Mathf.Max(a.GetAttr(AttrType.FireDamage), a.GetAttr(AttrType.IceDamage))
                    * GameConfig.FIRE_BONUS_PER_POINT;

        float dps = attack * (1f + critRate * (critMul - 1f)) * attackSpeed * (1f + ele);

        float defTotal = a.GetAttr(AttrType.Defense) + a.GetAttr(AttrType.MagicDefense);

        // ③ 减伤/闪避 → 等效防御（一阶：r+d ≤ 0.5 内误差可忽略；闸住防极端堆叠把战力顶飞）
        float rd = Mathf.Min(0.5f,
            Mathf.Clamp01(a.GetAttr(AttrType.DamageReduce)) + Mathf.Clamp01(a.GetAttr(AttrType.Dodge)));
        float defBase = defTotal + DamageFormula.DefenseK;
        float defEq = defBase * defBase / 100f * rd;

        // ④ 吸血 → 等效生命
        float lifeSteal = Mathf.Max(0f, a.GetAttr(AttrType.LifeSteal));
        float hpEq = dps * lifeSteal * POWER_LIFESTEAL_BATTLE_SEC;

        float hp = a.GetAttr(AttrType.MaxHp);
        return Mathf.RoundToInt(POWER_BASE + POWER_PER_DPS * dps
            + POWER_PER_HP * (hp + hpEq) + POWER_PER_DEF * (defTotal + defEq));
    }

    /// <summary>
    /// 城镇口径「出战装备集」唯一出口（2026-12-26）：与开战发装 / 角色页装备栏同一口径 ——
    /// 当前职业已穿戴的持久装备（<see cref="TownEquipWearSystem.BuildWornSlots"/>，tags:worn）优先；
    /// 主/副手槽没有穿戴件时补起步套（含已购/已领专属武器覆盖）。
    /// 【2026-12-27】起步套 / 专属武器改走 <see cref="PlayerJobDefs.GetCanonicalStartupOverrideWeapon"/> /
    /// <see cref="PlayerJobDefs.GetCanonicalStarterInstance(PlayerJobId, bool)"/> 标准实例缓存：
    /// 与开战发装（PlayerJobDefs.ApplyForBattle）同一份掷点、同一等级真源，进本瞬间战力 HUD 与冒险页「我方战力」同数。
    /// 城镇里 <see cref="BattleBagSystem"/> 是空的（局内装备回城即清），不能拿它算城镇战力。
    /// </summary>
    public static List<EquipInstance> BuildTownEquipSet(PlayerJobId job)
    {
        var set = new List<EquipInstance>();
        var worn = TownEquipWearSystem.BuildWornSlots(job);
        bool hasMain = false, hasOff = false;
        foreach (var kv in worn)
        {
            var eq = kv.Value;
            if (eq == null) continue;
            set.Add(eq);
            if (kv.Key == EquipSlotType.MainHand) hasMain = true;
            else if (kv.Key == EquipSlotType.OffHand) hasOff = true;
        }
        if (!hasMain)
        {
            var main = PlayerJobDefs.GetCanonicalStartupOverrideWeapon(job, offHand: false)
                       ?? PlayerJobDefs.GetCanonicalStarterInstance(job, offHand: false);
            if (main != null) set.Add(main);
        }
        if (!hasOff)
        {
            var off = PlayerJobDefs.GetCanonicalStartupOverrideWeapon(job, offHand: true)
                      ?? PlayerJobDefs.GetCanonicalStarterInstance(job, offHand: true);
            if (off != null) set.Add(off);
        }
        return set;
    }

    /// <summary>
    /// 城镇口径<b>主角单人</b>战力（等级 + 天赋 + 当前职业穿戴件 / 起步套，不含技能与佣兵）：
    /// 与 <see cref="PlayerPowerSegment"/> 同一套公式；取数走存档永久账，见 <see cref="BuildTownEquipSet"/>，不含局内上下文。
    /// <para>【2026-12-27 自检】对外「我方战力」统一口径是 <see cref="TownTeamPower"/>（主角 + 上阵技能 + 佣兵）：
    /// 冒险页「战力 N」/ 推荐战力对比 / 战力不足确认框 / 执照考核报名门槛（LicenceSystem）全部走它；
    /// 本函数仅作队伍战力构成的第一段（主角段），不要再直接拿去和任何玩法门槛比较。</para>
    /// 【2026-12-26 修】原实现读城镇 BattleBagSystem（回城即清空 → 装备全不算，新档只有 230，
    /// 导致第 1 章就红字战力不足），现改为与开战发装同源的装备集。
    /// 取不到 SaveSystem → LogError + return 0（不兜底）。
    /// </summary>
    public static int TownPlayerPower()
    {
        var attr = BuildTownPlayerAttr();
        if (attr == null)
        {
            Debug.LogError("[PowerCalc] TownPlayerPower 失败：SaveSystem 为空，城镇战力按 0 显示");
            return 0;
        }
        return PlayerPowerSegment(attr);
    }

    /// <summary>
    /// 城镇口径玩家属性（唯一构建口）：与 <see cref="TownPlayerPower"/> 同一链路
    /// （等级倾向 + 当前职业穿戴件/起步套 + 武器攻速乘区），供敌方战力「一击闸」等只读调用。
    /// SaveSystem 为空返回 null（调用方自行处理，不静默兜底）。
    /// </summary>
    public static AttrSystem BuildTownPlayerAttr()
    {
        var save = SaveSystem.Instance;
        if (save == null || save.Data == null) return null;

        var job = PlayerJobDefs.GetSelected();
        var set = BuildTownEquipSet(job);
        var attr = new AttrSystem(AttrOwnerKind.Player);
        LevelSystem.ApplyTendencyToAttr(attr, LevelSystem.CurrentLevel);
        var bonuses = EquipStatRollup.BuildBonusListForSet(set);
        // 【2027-01-01 外观系统】执照外观（翅膀/光环/战马）属性并入城镇口径，与战斗内 RecalcAttr 同源
        var appearanceBonus = LicenceAppearanceSystem.BuildBonusList();
        if (appearanceBonus.Count > 0) bonuses.AddRange(appearanceBonus);
        attr.RecalcAllAttr(bonuses);
        ApplyWeaponAttackSpeedMul(attr, set);
        return attr;
    }

    /// <summary>
    /// 【2026-12-27 敌人战力·一击闸】城镇口径玩家<b>有效血量</b>：
    /// MaxHp ÷ (1 − 总减伤)，总减伤 = 1 − (1 − 防御减伤) × (1 − 装备减伤)，
    /// 防御减伤 = min(<see cref="DamageFormula.MaxReductionRatio"/>, 双防合计 / (双防合计 + DefenseK))，
    /// 装备减伤 = clamp01(<see cref="AttrType.DamageReduce"/>)，总减伤封顶
    /// <see cref="DamageFormula.MaxTotalReductionRatio"/>（与 DamageFormula.FinalHit 同式）。
    /// 取不到存档返回 0（一击闸自动跳过）。
    /// </summary>
    public static float TownPlayerEffectiveHp()
    {
        var attr = BuildTownPlayerAttr();
        if (attr == null) return 0f;
        float hp = Mathf.Max(0f, attr.GetAttr(AttrType.MaxHp));
        float defTotal = Mathf.Max(0f, attr.GetAttr(AttrType.Defense))
                         + Mathf.Max(0f, attr.GetAttr(AttrType.MagicDefense));
        float defRed = Mathf.Min(DamageFormula.MaxReductionRatio,
            defTotal / (defTotal + DamageFormula.DefenseK));
        float gearRed = Mathf.Clamp01(attr.GetAttr(AttrType.DamageReduce));
        float totalRed = Mathf.Min(DamageFormula.MaxTotalReductionRatio, 1f - (1f - defRed) * (1f - gearRed));
        return hp / Mathf.Max(0.01f, 1f - totalRed);
    }

    /// <summary>
    /// 【2026-12-27 主人拍板「队伍有佣兵要把佣兵战力也加进去，还有装备和技能」】
    /// 城镇出战总战力 —— 冒险页「我方战力」、推荐战力对比/战力不足确认框的唯一口径。
    /// <para>构成（与 <see cref="RunLoadout.TotalPower"/> 进本瞬间同范围，不含局内后续成长）：
    /// ① 主角城镇战力 <see cref="TownPlayerPower"/>：等级倾向 + 天赋 + 当前职业穿戴装备/起步套
    ///    （<see cref="BuildTownEquipSet"/>，装备已含在内，禁止再叠一遍 EquipPowerDelta）；
    /// ② 上阵技能：<see cref="CarriedSkills.Ids"/>，过滤与 <see cref="CarriedSkills.SeedIntoRun"/> 同源，
    ///    城镇无局内升星，按 1 星 <see cref="SkillPowerDelta"/> 计；
    /// ③ 队伍佣兵：<see cref="MercHireSession.GetDeployedMercHireIds"/>（酒馆编队队列 mercDrawPool，
    ///    与战斗开局播种 RunDraftDirector.SeedDefaultRunMercs、冒险页「玩家信息」头像同源），
    ///    等级走 <see cref="MercLevelSystem.LevelOf"/>（与入队真源同源），战力走
    ///    <see cref="MercPowerOf"/> 唯一出口 —— 与战斗内佣兵段同一函数、同一个数字。</para>
    /// <para>不含局内抽奖新增的技能/佣兵与主题协同（城镇阶段尚未获得）。</para>
    /// </summary>
    public static int TownTeamPower()
    {
        int power = TownPlayerPower();
        var save = SaveSystem.Instance?.Data;

        var ids = CarriedSkills.Ids();
        for (int i = 0; i < ids.Count; i++)
        {
            string id = PlayerSkillDefs.ResolveRealSkillId(ids[i]);
            if (string.IsNullOrEmpty(id) || RunLoadout.IsCareerSkillId(id)) continue;
            var def = PlayerSkillDefs.GetById(id);
            if (def == null || !def.hasCombat) continue;
            if (save != null && !PlayerSkillDefs.IsUnlocked(def, save)) continue;
            power += SkillPowerDelta(SkillDraftMeta.Rarity(id), 1);
        }

        // 【2026-12-27 修「战斗里战力和冒险界面不一致」】佣兵段改读出战编队队列（mercDrawPool），
        // 不再读 MercHireSession.GetHired()（hiredMercs 回城即 ClearHired 清空、城镇恒为空 → 冒险页漏算佣兵段，
        // 进战斗后 SeedDefaultRunMercs 却从 mercDrawPool 播种 → 两个数字必然对不上）。
        var deployed = MercHireSession.GetDeployedMercHireIds(save);
        for (int i = 0; i < deployed.Count; i++)
        {
            string hid = deployed[i];
            if (!MercRosterDefs.TryGetByHireId(hid, out var def)) continue;
            int level = Mathf.Max(1, MercLevelSystem.LevelOf(hid));
            power += MercPowerOf(hid, def.AssetId, level);
        }
        return power;
    }

    /// <summary>
    /// 佣兵单体战力（2026-11-18 主人拍板）：与 <see cref="PlayerPowerSegment"/>
    /// <b>同一套系数与取整</b>，只是属性来源换成佣兵（等级/稀有度成长/局外星/养成资质，
    /// 由 <see cref="MercPowerOf"/> 取好再传进来）。
    /// <para>佣兵没有装备词条 → 暴伤/元素/减伤/闪避/吸血四个乘区天然为 0 或 1，
    /// 公式退化成「暴击期望 × 攻速」的旧式；系数一律读本类常量，不另写字面量。</para>
    /// <para>🔴 <b>进</b> <see cref="RunLoadout.TotalPower"/>：本局总战力的佣兵段直接累加这个值
    /// （取数走 <see cref="MercPowerOf"/>），所以「佣兵信息面板显示的战力」与「他给队伍加的战力」
    /// 是同一个数字 —— 玩家看得懂，也能横向比。旧权重口径 <see cref="MercPowerDelta"/>
    /// （等级×70 + 星级×110）自 2026-11-18 起不再参与总战力。</para>
    /// </summary>
    /// <param name="atk">最终攻击（法系佣兵 = 魔攻，两者同值，见 MercRosterDefs 赋 def/atk 口径）</param>
    /// <param name="atkSpeed">每秒攻击次数</param>
    /// <param name="hp">最终生命上限</param>
    /// <param name="defense">最终物防</param>
    /// <param name="magicDefense">最终魔防（佣兵与物防同值，各自吃自己的星级乘区）</param>
    public static int MercPowerSegment(float atk, float atkSpeed, float hp, float defense, float magicDefense)
    {
        // 佣兵暴击 = 项目基础值、暴伤 = 默认倍率（Mercenary.Attributes 只登记 BASE_CRIT_RATE，不吃装备词条）
        float dps = Mathf.Max(0f, atk)
                    * (1f + GameConfig.BASE_CRIT_RATE * (GameConfig.DefaultCritMultiplier - 1f))
                    * Mathf.Max(0.01f, atkSpeed);
        return Mathf.RoundToInt(POWER_BASE + POWER_PER_DPS * dps
            + POWER_PER_HP * Mathf.Max(0f, hp)
            + POWER_PER_DEF * (Mathf.Max(0f, defense) + Mathf.Max(0f, magicDefense)));
    }

    /// <summary>
    /// 【2026-11-25 主人拍板「升星对战斗内有等级的属性不要算错或漏算」】佣兵<b>最终战斗属性</b>唯一出口：
    /// 花名册等级基底 → 局外星乘区 → 养成资质乘区，与 <see cref="Mercenary.SetupAttributes"/> 的战斗链逐段对齐
    /// （只差局内 tempBuffs —— 那层只有战斗中才有，面板口径不含）。
    /// <para>🔴 所有 UI 显示佣兵属性必须走这里。不要直接拿
    /// <see cref="MercRosterDefs.ApplyCombatStats"/> 的裸基底当最终值：那是「只随等级」的口径，
    /// 升星 / 养成看起来会像没生效，与战斗实际、与战力三处对不上（2026-11-25 主人点名）。
    /// <see cref="MercPowerOf"/> 内部也调本方法 → 「面板属性」「战斗力」「战斗实际」同一个数。</para>
    /// 取不到花名册行（表里没这佣兵）返回 false，各 out 全 0，调用方自己处理（不静默当 0 星）。
    /// </summary>
    public static bool TryMercFinalStats(string hireId, string assetId, int level,
        out float hp, out float atk, out float defense, out float magicDefense,
        out float atkSpd, out float move, out float range)
    {
        hp = atk = defense = magicDefense = atkSpd = move = range = 0f;
        int lv = Mathf.Max(1, level);
        float rawHp = 0f, rawAtk = 0f, rawDef = 0f;
        bool byHire = !string.IsNullOrEmpty(hireId)
            && MercRosterDefs.TryApplyCombatStatsByHire(hireId, lv,
                out rawHp, out rawAtk, out rawDef, out atkSpd, out move, out range);
        if (!byHire)
        {
            if (string.IsNullOrEmpty(assetId) || !MercRosterDefs.TryGetByAssetId(assetId, out _))
                return false;
            MercRosterDefs.ApplyCombatStats(assetId, lv,
                out rawHp, out rawAtk, out rawDef, out atkSpd, out move, out range);
        }
        if (rawHp <= 0f) return false;

        string id = string.IsNullOrEmpty(hireId) ? assetId : hireId;

        // 局外星 1~4：每星 攻/防/魔攻/魔防/血 各 +15%（MercStarDefs 唯一真源）
        int star = MercStarSystem.OutStarOf(id);
        if (star < 0)
        {
            Debug.LogError("[PowerCalc] 查不到局外星：" + id + "（非花名册佣兵，属性按无加成算）");
            star = 0;
        }
        star = Mathf.Clamp(star, 0, MercStarDefs.MaxOutStar);
        float atkMul = 1f + MercStarDefs.AtkPctPerStar * star;
        float magMul = 1f + MercStarDefs.MagicPctPerStar * star;
        float hpMul = 1f + MercStarDefs.HpPctPerStar * star;

        // 养成资质：0=攻（魔攻同档） 1=防（魔防同档） 2=血；无记录返回 0，Lv1 与未养成完全一致
        float aptAtk = MercGrowSystem.AptitudePct(id, 0);
        float aptDef = MercGrowSystem.AptitudePct(id, 1);
        float aptHp = MercGrowSystem.AptitudePct(id, 2);

        atk = rawAtk * atkMul * (1f + aptAtk);
        hp = rawHp * hpMul * (1f + aptHp);
        // 佣兵魔防与物防同值（MercRosterDefs.ApplyCombatStatsCore 同源赋 def），各吃自己的星级乘区
        defense = rawDef * atkMul * (1f + aptDef);
        magicDefense = rawDef * magMul * (1f + aptDef);
        return true;
    }


    /// <summary>
    /// 单个佣兵的战力（<b>唯一出口</b>）：佣兵信息面板显示、本局总战力入账、抽卡卡面「+N 战力」
    /// 三处全部调这里，数字必须一致，禁止另写一份。
    /// <para>取数链条与战斗侧逐段对齐：花名册等级属性（<see cref="MercRosterDefs.TryApplyCombatStatsByHire"/>，
    /// 含稀有度成长/羁绊）→ 局外星乘区（<see cref="MercStarDefs"/>，与 Mercenary.ApplyOutStarBonus 同源）
    /// → 养成资质乘区（<see cref="MercGrowSystem.AptitudePct"/>，与 Mercenary.ApplyGrowBonus 同源）。
    /// 【2026-11-25】这三段已抽到 <see cref="TryMercFinalStats"/>，本方法只做战力换算，不再自己算一遍。</para>
    /// <para>不叠局内 tempBuffs（石像赐福）：这是「这个佣兵本身多强」的比较口径，不是战斗实时面板 ——
    /// 否则同一佣兵在不同局里数字会变，没法横向比。</para>
    /// <para>🔴 局内星级不进本函数：<see cref="RunMercEntry.star"/> 的初值就是局外星
    /// （<see cref="MercStarSystem.InRunStarOf"/>），星级增益已通过上面的属性乘区体现；
    /// 局内升星只加 MP 池/回复（MpProfile），不加血攻防，因此不重复计战力。</para>
    /// </summary>
    /// <param name="hireId">花名册 hireId（H001…；为空或查不到时按 assetId 取首行）</param>
    /// <param name="assetId">贴图/职业 assetId（如 dunbing101）</param>
    /// <param name="level">佣兵等级（局外面板 = 卡面 MercLevel；局内 = RunMercEntry.level，与实际战斗属性同源）</param>
    public static int MercPowerOf(string hireId, string assetId, int level)
    {
        // 【2026-11-25】三段取数（等级基底 / 星级 / 养成）统一走 TryMercFinalStats，
        // 本方法只做战力换算 —— 避免属性行与战力各算一遍、口径漂移。
        if (!TryMercFinalStats(hireId, assetId, level,
                out float hp, out float atk, out float def, out float mdef,
                out float atkSpd, out _, out _)
            || hp <= 0f || atk <= 0f || atkSpd <= 0f)
        {
            Debug.LogError("[PowerCalc] 佣兵战力取不到属性：hireId=" + hireId
                + " assetId=" + assetId + " Lv" + Mathf.Max(1, level) + "（该佣兵战力按 0 计）");
            return 0;
        }
        return MercPowerSegment(atk, atkSpd, hp, def, mdef);
    }

    /// <summary>复刻 Hero.RecalcAttr 的武器类型攻速乘区（SetAttr 覆盖，Hero.cs L259-265），模拟侧必须同样打上。</summary>
    static void ApplyWeaponAttackSpeedMul(AttrSystem attr, List<EquipInstance> set)
    {
        var weapon = TryWeaponInSet(set);
        if (weapon?.template == null) return;
        float swordSpd = WeaponCombatTable.GetBaseAttackSpeed(WeaponCombatTable.WeaponKind.Sword);
        float kindSpd = WeaponCombatTable.GetBaseAttackSpeed(WeaponCombatTable.ResolveKind(weapon));
        float mul = swordSpd > 0.01f ? kindSpd / swordSpd : 1f;
        attr.SetAttr(AttrType.AttackSpeed, Mathf.Max(0.2f, attr.GetAttr(AttrType.AttackSpeed) * mul));
    }

    /// <summary>复刻 Hero.TryGetEquippedWeaponInstance 的挑武器规则（主手优先、副手兜底），作用在模拟穿戴集上。</summary>
    static EquipInstance TryWeaponInSet(List<EquipInstance> set)
    {
        EquipStatRollup.PickLogicalWeapons(set, out var main, out var off);
        if (main?.template != null && (main.weaponType != WeaponType.None || main.slotType == EquipSlotType.MainHand))
            return main;
        if (off?.template != null && off.weaponType != WeaponType.None) return off;
        return null;
    }

    static void Accumulate(AttrBonusData b, bool isOffHand,
        ref float flatA, ref float pctA, ref float flatCr, ref float pctCr, ref float flatS, ref float pctS,
        ref float flatHp, ref float pctHp, ref float flatDef, ref float pctDef, ref float flatVit,
        ref float flatStr, ref float flatInt,
        ref float flatRed, ref float flatDodge, ref float flatLifeSteal, ref float flatCritDmg,
        ref float flatFire, ref float flatIce)
    {
        if (b == null || !IsCountedAttr(b.attrType)) return;
        bool isAttack = b.attrType == AttrType.Attack || b.attrType == AttrType.MagicAttack;
        if (b.isPercent)
        {
            if (isAttack) pctA += b.value;
            else if (b.attrType == AttrType.CritRate) pctCr += b.value;
            else if (b.attrType == AttrType.AttackSpeed) pctS += b.value;
            else if (b.attrType == AttrType.MaxHp) pctHp += b.value;
            else if (b.attrType == AttrType.Defense || b.attrType == AttrType.MagicDefense) pctDef += b.value;
            // 减伤/闪避/吸血/暴伤/火冰/力/智装备池不出百分比档（掉落 TryMapAttr 与 ArmorAffixSystem.IsPercent
            // 都强制这些加算），万一配出会被静默丢进这里不计 —— 要放行先去 AttrSystem 补派生/结算口径。
        }
        else
        {
            if (isAttack) flatA += b.value;
            else if (b.attrType == AttrType.CritRate) flatCr += b.value;
            else if (b.attrType == AttrType.AttackSpeed) flatS += b.value;
            else if (b.attrType == AttrType.MaxHp) flatHp += b.value;
            else if (b.attrType == AttrType.Defense || b.attrType == AttrType.MagicDefense) flatDef += b.value;
            else if (b.attrType == AttrType.Vitality) flatVit += b.value;
            else if (b.attrType == AttrType.Strength) flatStr += b.value;
            else if (b.attrType == AttrType.Intelligence) flatInt += b.value;
            else if (b.attrType == AttrType.DamageReduce) flatRed += b.value;
            else if (b.attrType == AttrType.Dodge) flatDodge += b.value;
            else if (b.attrType == AttrType.LifeSteal) flatLifeSteal += b.value;
            else if (b.attrType == AttrType.CritDamage) flatCritDmg += b.value;
            else if (b.attrType == AttrType.FireDamage) flatFire += b.value;
            else if (b.attrType == AttrType.IceDamage) flatIce += b.value;
        }
    }
}
