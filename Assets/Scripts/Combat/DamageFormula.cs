using UnityEngine;

/// <summary>
/// 统一伤害结算：ATK/技能伤害 → 暴击 → 减伤/防御 → 下限 1。
/// 普攻与 SkillSystem 都走这里，避免多处公式漂移。
/// </summary>
public static class DamageFormula
{
    public const float MinDamage = 1f;

    /// <summary>
    /// 乘法减伤公式的常数 K：reduction = def / (def + DefenseK)。
    /// 2026-10-09 主人拍板：当前取 100（主人原话「为什么要加几百，先加100看看」）。
    /// 想调平衡**只改这一个数**：调小 → 同样防御减伤更多；调大 → 减伤更少、更平缓。
    /// </summary>
    public const float DefenseK = 100f;

    /// <summary>
    /// 减伤率上限 0.75（最多减掉 75%，剩下 25% 的伤害必打进去）。
    /// 2026-09-28 主人拍板定的口径，防御再高也不会免疫。
    /// </summary>
    public const float MaxReductionRatio = 0.75f;

    /// <summary>
    /// 总减伤上限 0.85（2026-10-21 主人拍板「要封顶」）：物/魔防减伤与装备减伤（AttrType.DamageReduce）
    /// 乘叠后的总减伤率封顶，至少 15% 的伤害必打进去，防止高防+多件减伤装叠到逆天。
    /// 想调平衡只改这一个数。
    /// </summary>
    public const float MaxTotalReductionRatio = 0.85f;

    /// <summary>
    /// 伤害结算错误码。2026-09-27 主人拍板：**不要静默兜底，有问题直接报错码**。
    /// 出现这些码说明配置/初始化缺真值，按码去补，不要改公式绕过去。
    /// </summary>
    public static class Err
    {
        /// <summary>DF-001：要结算减防，但 defender（目标属性系统）是空。</summary>
        public const string NoDefender = "DF-001";
        /// <summary>DF-002：物理伤害结算，但目标属性表里没有 Defense 键（属性系统没初始化该属性）。</summary>
        public const string NoDefense = "DF-002";
        /// <summary>DF-003：魔法伤害结算，但目标属性表里没有 MagicDefense 键（属性系统没初始化该属性）。</summary>
        public const string NoMagicDefense = "DF-003";
        /// <summary>DF-004：魔法单位起手，但攻击者属性表里没有 MagicAttack（或值为 0）。</summary>
        public const string NoMagicAttack = "DF-004";
    }

    /// <summary>
    /// 暴击倍率：优先攻击者 AttrType.CritDamage；未写入时回退 GameConfig.CRIT_MULTIPLIER。
    /// 2026-09-26 主人拍板统一 = 2（PlayerJobBaseStats 不再写职业表的 150%~180%）。critDamageBonus 为额外加算。
    /// </summary>
    public static float CritMultiplier(AttrSystem attacker = null, float critDamageBonus = 0f)
    {
        float fromAttr = attacker != null ? attacker.GetAttr(AttrType.CritDamage) : 0f;
        float baseMul = fromAttr > 0.01f ? fromAttr : GameConfig.DefaultCritMultiplier;
        return baseMul + Mathf.Max(0f, critDamageBonus);
    }

    /// <summary>是否暴击。</summary>
    public static bool RollCrit(AttrSystem attacker, float bonus = 0f)
    {
        if (attacker == null) return false;
        return Random.value < attacker.GetAttr(AttrType.CritRate) + bonus;
    }

    /// <summary>
    /// 从攻击者攻击力生成「击中前」伤害（已含暴击；尚未扣防）。
    /// magicAttack：本次是魔法伤害（法师/牧师、法球怪）→ 取 MagicAttack；取不到（未登记或为 0）报 DF-004 错误码。
    /// </summary>
    public static float BuildAttackRaw(AttrSystem attacker, out bool isCrit, float critRateBonus = 0f, bool magicAttack = false)
    {
        isCrit = false;
        if (attacker == null) return MinDamage;
        float damage = attacker.GetAttr(AttrType.Attack);
        // 2026-09-27：魔法伤害单位取魔法攻击力。取不到（没登记 / 为 0）时**不再静默沿用物攻**，
        // 报 DF-004 让主人看到——按主人「不要兜底、有问题直接给错误码」的口径。
        // 这里仍以 Attack 继续算（否则伤害会掉到下限 1，战斗直接崩坏），但错误一定会打出来。
        if (magicAttack)
        {
            float mag = attacker.HasAttr(AttrType.MagicAttack) ? attacker.GetAttr(AttrType.MagicAttack) : 0f;
            if (mag > 0f) damage = mag;
            else
                Debug.LogError($"[{Err.NoMagicAttack}] 魔法单位起手但没有 MagicAttack（Attack={damage}）。" +
                               "已暂时用物理攻击力继续结算，**这不是正常状态**：请把该单位的魔法攻击力配进属性/配表。");
        }
        // 【2026-10-24 主人拍板】《魔法强度普攻化》T1 落地（2026-10-21 拍板，之前一直未落地）：
        // 魔法伤害单位的普攻也吃 (1 + MagicPower) 乘区，与 BuildSkillBase 的 mag 项同口径——
        // 暮火杖「魔法强度 +25%」词条从此放大普攻（玩家攻略已按此承诺）。
        // 仅 magicAttack 分支生效：物理普攻、技能、怪物伤害均不变（怪物不登记 MagicPower，
        // GetAttr 返回 0，乘区恒 1）；智力派生魔强（1 智力=+0.01）按文档默认一起进乘区。
        if (magicAttack)
            damage *= 1f + attacker.GetAttr(AttrType.MagicPower);
        isCrit = RollCrit(attacker, critRateBonus);
        if (isCrit)
            damage *= CritMultiplier(attacker);
        return Mathf.Max(MinDamage, damage);
    }

    /// <summary>
    /// 技能基础伤害（未暴击）：base + ATK * mul * (1+物魔强)。
    /// <para>2026-09-29：新增 <paramref name="magic"/> —— 魔法伤害技能取 <see cref="AttrType.MagicAttack"/>
    /// 作基底，与普攻（<see cref="BuildAttackRaw"/>）口径一致。之前无条件取 Attack(物攻)，
    /// 攻击力分流到 MagicAttack 之后法师/牧师的技能会直接塌成 baseDamage。</para>
    /// </summary>
    public static float BuildSkillBase(float baseDamage, float atkMul, AttrSystem attacker, bool magic = false)
    {
        if (attacker == null) return Mathf.Max(MinDamage, baseDamage);
        float attack = attacker.GetAttr(magic ? AttrType.MagicAttack : AttrType.Attack);
        float phy = attacker.GetAttr(AttrType.PhyPower);
        float mag = attacker.GetAttr(AttrType.MagicPower);
        return Mathf.Max(MinDamage, baseDamage + attack * atkMul * (1f + phy + mag));
    }

    /// <summary>对技能基础伤害应用暴击。</summary>
    public static float ApplyCrit(float baseDamage, AttrSystem attacker, out bool isCrit)
    {
        isCrit = RollCrit(attacker);
        if (!isCrit) return Mathf.Max(MinDamage, baseDamage);
        return Mathf.Max(MinDamage, baseDamage * CritMultiplier(attacker));
    }

    /// <summary>
    /// 类型克制加成（2026-10-24 主人拍板「类型克制·双向」）：攻击方与目标的伤害类型**不同**
    /// （物攻单位打魔法型目标 / 魔攻单位打物理型目标）→ 最终伤害 ×(1+本值)；同型对轰无加成。
    /// ⚠️ 平衡已知项（拍板时已知情）：多数怪是物理型 → 魔攻玩家普遍吃到 +10%（法系整体加强约一成）；
    /// 怪打玩家的方向同型对轰是常态（物怪打战士、魔怪打法师），基本不触发。
    /// 想调平衡只改这一个数。
    /// </summary>
    public const float CrossTypeDamageBonus = 0.1f;

    /// <summary>
    /// 最终扣血量：raw 已含暴击；再减防御。
    /// <para>2026-09-27 主人拍板 —— **物理与魔法彻底两条，不走一套、不兜底**：</para>
    /// <list type="bullet">
    /// <item>物理伤害 → 只扣 <see cref="AttrType.Defense"/>，与魔防无关；</item>
    /// <item>魔法伤害 → 只扣 <see cref="AttrType.MagicDefense"/>，与物防无关；
    ///       目标魔防是 0 就是 0（全额吃伤害），**不再拿物理防御换算**。</item>
    /// </list>
    /// 属性压根没登记（不是"登记了但值为 0"）→ 打 DF-002 / DF-003 错误码，按 0 结算，绝不静默套用另一套防御。
    /// ignoreDefense：引导等特殊命中，直接免减防。
    /// <para>2026-10-24 主人拍板「类型克制·双向」：isMagic（攻击方类型）与 targetIsMagic（目标类型）
    /// 不同 → 伤害 ×(1+CrossTypeDamageBonus)，同型无加成。targetIsMagic 由调用方传
    /// 目标单位的 IsMagicDamageDealer()；缺省 false 保持旧调用行为（旧调用点会陆续补传）。</para>
    /// <para>2026-12-02 · 小队羁绊：<paramref name="defenseMul"/> 是对「目标防御」的乘区（破甲 &lt;1、防御加成 &gt;1），
    /// 缺省 1 保持旧行为；只影响减防公式，不影响装备减伤 / 克制 / ignoreDefense。</para>
    /// </summary>
    public static float FinalHit(float rawDamage, AttrSystem defender, bool ignoreDefense = false, bool isMagic = false, bool targetIsMagic = false, float defenseMul = 1f)
    {
        // 类型克制乘区提前算好：三条返回路径统一吃（含 ignoreDefense 引导命中——
        // 克制是「命中性质」，与扣不走防无关；defender 为空的错误路径同样吃）
        float crossMul = isMagic != targetIsMagic ? 1f + CrossTypeDamageBonus : 1f;
        float dmg = Mathf.Max(0f, rawDamage);
        if (ignoreDefense) return Mathf.Max(MinDamage, dmg * crossMul);

        if (defender == null)
        {
            Debug.LogError($"[{Err.NoDefender}] 结算伤害时目标属性系统为空（raw={dmg}, isMagic={isMagic}），" +
                           "无法取防御。已按不减防处理 —— 请检查调用方是不是漏传了目标。");
            return Mathf.Max(MinDamage, dmg * crossMul);
        }

        float def;
        if (isMagic)
        {
            if (!defender.HasAttr(AttrType.MagicDefense))
                Debug.LogError($"[{Err.NoMagicDefense}] 魔法伤害结算，但目标属性表里**没有 MagicDefense 这个属性**" +
                               "（属性系统初始化没写入）。已按 0 结算，不沿用物理防御 —— 请把魔防补进属性初始化/配表。");
            def = defender.GetAttr(AttrType.MagicDefense);
        }
        else
        {
            if (!defender.HasAttr(AttrType.Defense))
                Debug.LogError($"[{Err.NoDefense}] 物理伤害结算，但目标属性表里**没有 Defense 这个属性**" +
                               "（属性系统初始化没写入）。已按 0 结算 —— 请把物防补进属性初始化/配表。");
            def = defender.GetAttr(AttrType.Defense);
        }

        // 2026-10-09 主人拍板：减法减伤改成**乘法减伤**（reduction = def / (def + DefenseK)），
        // 解决「防御 ≥ 怪物伤害时一律保底掉 1 血」的问题。
        // def 理论上非负，这里用 Max(0f, def) 兜住：负数会算出负减伤率，反而把伤害放大。
        // 【2026-12-02 · 小队羁绊】破甲 / 防御加成的唯一消费点（1 = 无变化，旧行为逐字不变）
        float defSafe = Mathf.Max(0f, def) * Mathf.Max(0f, defenseMul);
        float defRed = Mathf.Min(MaxReductionRatio, defSafe / (defSafe + DefenseK));
        // 2026-10-21 主人拍板：装备「减伤」词条（AttrType.DamageReduce，0.08 = 减伤 8%）作为**最终减伤**
        // 与物/魔防减伤乘叠，物魔两侧都吃；总减伤封顶 MaxTotalReductionRatio。
        // 旧口径把 DMG_RED 错接成 Defense 百分比（物防×1.08），名义 8% 在 80 防时实际只减 3.4%、对魔伤零效果，已废弃。
        float gearRed = Mathf.Clamp01(defender.GetAttr(AttrType.DamageReduce));
        float totalRed = Mathf.Min(MaxTotalReductionRatio, 1f - (1f - defRed) * (1f - gearRed));
        // 2026-10-24 主人拍板「类型克制·双向」：跨类型命中在全部减伤结算完后再乘克制加成
        return Mathf.Max(MinDamage, dmg * (1f - totalRed) * crossMul);
    }

    /// <summary>主角特殊武器对目标的倍率（暮火之杖等）。</summary>
    public static float ApplyAttackerSpecials(float damage, UnitBase caster, UnitBase target)
    {
        if (caster is Hero)
            return Mathf.Max(MinDamage, damage * SpecialWeapons.GetDamageMultiplier(target));
        return damage;
    }
}
