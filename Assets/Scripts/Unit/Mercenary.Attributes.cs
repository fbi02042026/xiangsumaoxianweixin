using UnityEngine;

/// <summary>
/// 属性与形态：近战判定、射程档、属性初始化、升星/养成/本局临时加成、攻击类型与特效。
/// 【2026-10-23 主人拍板】原 Mercenary.cs 已 1025 行（项目约定 >600 行必须拆），
/// 按职责切成 4 个 partial，本文件是其中之一。代码为原样搬运，逻辑未改。
/// </summary>
public partial class Mercenary : UnitBase
{
    public static bool IsMeleeRoleId(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        // 2026-10-23 主人拍板：前缀/职业名判定唯一出口 = MercRosterDefs.JobKindOf，本类不再抄第二份。
        var kind = MercRosterDefs.JobKindOf(id);
        // 【2026-10-24 主人拍板】Berserker 也算近战（拆档只改射程，不改近战/远程判定与特效）。
        return kind == MercRosterDefs.MercJobKind.Melee
            || kind == MercRosterDefs.MercJobKind.Polearm
            || kind == MercRosterDefs.MercJobKind.Berserker;
    }

    /// <summary>
    /// 该佣兵是否用法术攻击（魔攻）。hireId / assetId 都吃。
    /// <para>「获得佣兵」弹窗属性行二选一（攻击/魔攻、防御/魔防）的<b>唯一判据</b>——
    /// 与 <see cref="GetAttackType"/> 同源，UI 侧不许自己复制前缀表。</para>
    /// </summary>
    public static bool UsesMagicAttack(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        // 2026-10-23 主人拍板：与 IsMeleeRoleId 同源，都走 JobKindOf。
        return MercRosterDefs.JobKindOf(id) == MercRosterDefs.MercJobKind.Magic;
    }

    static bool IsMeleeMercId(string id) => IsMeleeRoleId(id);

    void ApplyMeleeRangeVsPlayer()
    {
        if (!IsMeleeMercId(mercId)) return;
        float playerRange = GameConfig.RangeSword;
        if (Hero.Instance?.attr != null)
            playerRange = Hero.Instance.attr.GetAttr(AttrType.AttackRange);
        if (GameConfig.IsRangedAttackRange(playerRange)) return;
        attr.SetAttr(AttrType.AttackRange, playerRange * 0.8f);
    }

    // Face() 已在 UnitBase

    void SetupAttributes(string id, int level)
    {
        attr.ResetToBase();
        _outStarApplied = false;   // 【2026-10-22 T8】基底重建后加成要重挂（SetHireId/下方出口会再调）
        _growApplied = false;      // 【2026-10-23 施工单 T4】养成资质加成同款幂等闸，与升星并联互不干扰
        level = Mathf.Max(1, level);

        // 【2026-10-31 T5 方案 B】优先按 hireId 取行：共用 asset 的佣兵各吃各的花名册行
        // （艾拉 H015 vs 米娅 H005 共用 gongshou101，asset 首行是米娅）。hireId 在 Init 阶段
        // 还没设（出场链路都是 Init → SetHireId），此时退回 asset 首行；SetHireId 发现
        // hire 行 ≠ asset 首行会重建一次基底（见 SetHireId），整条加成链幂等重挂。
        // out 变量预初始化（C# 明确赋值分析要求，见 MercObtainPopupUI.Fill 同款注释）。
        float hp = 0f, atk = 0f, def = 0f, atkSpd = 0f, move = 0f, range = 0f;
        bool byHire = !string.IsNullOrEmpty(hireId)
            && MercRosterDefs.TryApplyCombatStatsByHire(hireId, level,
                out hp, out atk, out def, out atkSpd, out move, out range);
        bool hasAssetRow = byHire || MercRosterDefs.TryGetByAssetId(id, out _);
        if (!byHire && hasAssetRow)
        {
            MercRosterDefs.ApplyCombatStats(id, level,
                out hp, out atk, out def, out atkSpd, out move, out range);
        }
        if (hasAssetRow)
        {
            attr.SetBaseAndCurrent(AttrType.MaxHp, hp);
            attr.SetBaseAndCurrent(AttrType.Attack, atk);
            attr.SetBaseAndCurrent(AttrType.Defense, def);
            // 2026-09-27 主人拍板：防御拆物/魔两条，佣兵同样登记魔防键（伤害公式缺键会报 DF-003）
            attr.SetBaseAndCurrent(AttrType.MagicDefense, def);
            attr.SetBaseAndCurrent(AttrType.MagicAttack, GetAttackType() == WeaponAttackType.Magic ? atk : 0f);
            attr.SetBaseAndCurrent(AttrType.AttackSpeed, atkSpd);
            attr.SetBaseAndCurrent(AttrType.MoveSpeed, move);
            attr.SetBaseAndCurrent(AttrType.AttackRange, range);
            attr.SetBaseAndCurrent(AttrType.CritRate, GameConfig.BASE_CRIT_RATE);
            currentHp = attr.GetAttr(AttrType.MaxHp);
            ApplyMeleeRangeVsPlayer();
            // 【2026-10-22 主人拍板 v4.1】石像赐福等局内 buff（tempBuffs）佣兵也要吃到：
            // 装配时机 = 属性基底写完后统一叠加，与主角 Hero.RecalcAttr 的 extraBonus 同款口径。
            ApplyRunTempBuffs();
            ApplyOutStarBonus();   // 【2026-10-22 施工单 T8】局外星攻防加成（hireId 已设时在此生效，未设等 SetHireId）
            ApplyGrowBonus();      // 【2026-10-23 施工单 T4】养成资质加成（外层乘区，与升星并联）
            return;
        }

        bool advanced = GameConfig.GetMercTier(id) == MercTier.Advanced;
        float baseHp, baseAtk, baseDef, atkInterval;
        // 【2026-10-24 主人拍板】射程唯一出口 = MercRosterDefs.ResolveRange，与上方花名册路径同源；
        // AttackRangeTable.GetMercWorld 是它的旧孪生实现（同一语义两个出口，违反铁律13），已删。
        float atkRange = MercRosterDefs.ResolveRange(id);

        if (id.StartsWith("dunbing"))
        {
            if (advanced) { baseHp = 550; baseAtk = 18; baseDef = 20; atkInterval = 1.1f; }
            else { baseHp = 300; baseAtk = 10; baseDef = 10; atkInterval = 1.2f; }
        }
        else if (id.StartsWith("gongshou"))
        {
            if (advanced) { baseHp = 280; baseAtk = 35; baseDef = 5; atkInterval = 0.85f; }
            else { baseHp = 150; baseAtk = 20; baseDef = 3; atkInterval = 0.9f; }
        }
        else if (id.StartsWith("kuangzhan"))
        {
            if (advanced) { baseHp = 280; baseAtk = 35; baseDef = 5; atkInterval = 0.85f; }
            else { baseHp = 150; baseAtk = 20; baseDef = 3; atkInterval = 0.9f; }
        }
        else if (id.StartsWith("naima") || id.StartsWith("fashi") || id.StartsWith("mushi"))
        {
            if (advanced) { baseHp = 320; baseAtk = 15; baseDef = 8; atkInterval = 1.3f; }
            else { baseHp = 180; baseAtk = 8; baseDef = 4; atkInterval = 1.5f; }
        }
        else if (id.StartsWith("zhongzhan"))
        {
            if (advanced) { baseHp = 360; baseAtk = 22; baseDef = 10; atkInterval = 1f; }
            else { baseHp = 200; baseAtk = 12; baseDef = 5; atkInterval = 1.1f; }
        }
        else
        {
            if (advanced) { baseHp = 360; baseAtk = 22; baseDef = 10; atkInterval = 1f; }
            else { baseHp = 200; baseAtk = 12; baseDef = 5; atkInterval = 1.1f; }
        }

        float hpMul = 1f + (level - 1) * 0.1f;
        float atkAdd = (level - 1) * 2f;
        attr.SetBaseAndCurrent(AttrType.MaxHp, baseHp * hpMul);
        attr.SetBaseAndCurrent(AttrType.Attack, baseAtk + atkAdd);
        attr.SetBaseAndCurrent(AttrType.Defense, baseDef);
        // 2026-09-27 主人拍板：防御拆物/魔两条，佣兵同样登记魔防键（伤害公式缺键会报 DF-003）
        attr.SetBaseAndCurrent(AttrType.MagicDefense, baseDef);
        attr.SetBaseAndCurrent(AttrType.MagicAttack, GetAttackType() == WeaponAttackType.Magic ? (baseAtk + atkAdd) : 0f);
        attr.SetBaseAndCurrent(AttrType.AttackSpeed, 1f / Mathf.Max(0.2f, atkInterval));
        attr.SetBaseAndCurrent(AttrType.MoveSpeed, GameConfig.BASE_MOVE_SPEED);
        attr.SetBaseAndCurrent(AttrType.AttackRange, atkRange);
        attr.SetBaseAndCurrent(AttrType.CritRate, GameConfig.BASE_CRIT_RATE);

        currentHp = attr.GetAttr(AttrType.MaxHp);
        ApplyMeleeRangeVsPlayer();
        // 【2026-10-22 主人拍板 v4.1】石像赐福等局内 buff（tempBuffs）佣兵也要吃到（与上面花名册分支同口径）。
        ApplyRunTempBuffs();
        ApplyOutStarBonus();
        ApplyGrowBonus();      // 【2026-10-23 施工单 T4】养成资质加成（外层乘区，与升星并联）
    }

    // ============================================================
    // 【2026-10-22 施工单 T8】局外升星加成进战斗
    // ============================================================

    /// <summary>本次属性基底是否已挂过局外星加成（SetupAttributes 置 false，ApplyOutStarBonus 置 true，防重复乘区）。</summary>
    bool _outStarApplied;

    /// <summary>
    /// 局外星（outStar）加成：每星 物攻(Attack)/物防(Defense)/魔攻(MagicAttack)/魔防(MagicDefense) +15%、
    /// 生命(MaxHp) +15%（2026-11-11 主人拍板，物魔统一且血入乘区，覆盖 2026-10-22「攻8%/魔7%、血不动」）。
    /// 外层乘区（attr.AddAttr isPercent，与局内 tempBuffs 同一条乘法链）；移速不动；
    /// 不改 MercRosterDefs.ApplyCombatStats 内部。
    /// hireId 未设（Init 时序）或非花名册佣兵 → 跳过且<b>不置位</b>，等 SetHireId 再来；
    /// 首次获得 1 星即吃一档加成（2026-11-30 拍板，老档 0→1 平移后战力相应上一档）。数值唯一真源 = MercStarDefs。
    /// </summary>
    public void ApplyOutStarBonus()
    {
        if (attr == null || _outStarApplied) return;
        string hid = !string.IsNullOrEmpty(hireId) ? hireId : mercId;
        int outStar = MercStarSystem.OutStarOf(hid);
        if (outStar < 0) return;   // 解析不到（hireId 未设 / 非花名册）：不置位，等 SetHireId 再补
        _outStarApplied = true;
        if (outStar <= 0) return;

        attr.AddAttr(AttrType.Attack,      MercStarDefs.AtkPctPerStar * outStar, true);
        attr.AddAttr(AttrType.Defense,     MercStarDefs.AtkPctPerStar * outStar, true);
        attr.AddAttr(AttrType.MagicAttack, MercStarDefs.MagicPctPerStar * outStar, true);
        attr.AddAttr(AttrType.MagicDefense, MercStarDefs.MagicPctPerStar * outStar, true);
        attr.AddAttr(AttrType.MaxHp, MercStarDefs.HpPctPerStar * outStar, true);
        // 出生满血口径：currentHp 在 SetupAttributes 里按加成前基底赋满（:81/:141），
        // 血乘区挂上后这里同步拉满；RecalcAttr（石像赐福重算）外层会按旧血量钳回
        // （只钳上限不回满，见 RecalcAttr），不受本行影响 —— 全部调用点都是基底刚建好的出生时序。
        currentHp = attr.GetAttr(AttrType.MaxHp);
        Debug.Log($"[Mercenary] 局外星加成生效：{hid} ★{outStar} → 攻/防 +{MercStarDefs.AtkPctPerStar * outStar:0%}，魔攻/魔防 +{MercStarDefs.MagicPctPerStar * outStar:0%}，生命 +{MercStarDefs.HpPctPerStar * outStar:0%}");
    }

    // ============================================================
    // 【2026-10-23 主人拍板 C2=A / 施工单 T4】佣兵升阶（局外养成等级）资质加成进战斗
    // ============================================================

    /// <summary>本次属性基底是否已挂过养成资质加成（与 _outStarApplied 同款幂等闸，互不干扰）。</summary>
    bool _growApplied;

    /// <summary>
    /// 【2026-10-23 主人拍板 C2=A / 施工单 T4】佣兵升阶（局外养成等级）资质加成：
    /// 按 MercGrowSystem 累计资质（升级时掷定即存，本函数只读乘一次）做<b>外层乘区</b>
    /// （attr.AddAttr isPercent，与升星加成并联叠乘、互不干扰）；
    /// 🔴 不改 MercRosterDefs.ApplyCombatStats 内部公式（施工红线）。
    /// 口径：物攻/魔攻 ← aptAtk（魔攻与物攻同口径，Q7 拍板）；物防/魔防 ← aptDef；血 ← aptHp。
    /// 数值为 0 的项不调 AddAttr（省日志噪音）；无养成记录（Lv1）→ 数值与改动前完全一致。
    /// hireId 未设 / 非花名册（Get 返回 null）→ 跳过且<b>不置位</b>，等 SetHireId 再补。
    /// 数值唯一真源 = MercGrowSystem（存档累计值）。
    /// </summary>
    public void ApplyGrowBonus()
    {
        if (attr == null || _growApplied) return;
        string hid = !string.IsNullOrEmpty(hireId) ? hireId : mercId;
        var entry = MercGrowSystem.Get(hid);
        if (entry == null) return;   // 解析不到 hireId（Init 时序）或无养成记录：不置位，等 SetHireId 再补
        _growApplied = true;

        float atkPct = MercGrowSystem.AptitudePct(hid, 0);
        float defPct = MercGrowSystem.AptitudePct(hid, 1);
        float hpPct  = MercGrowSystem.AptitudePct(hid, 2);
        if (atkPct != 0f)
        {
            attr.AddAttr(AttrType.Attack,      atkPct, true);
            attr.AddAttr(AttrType.MagicAttack, atkPct, true);   // 魔攻与物攻同口径（Q7 拍板）
        }
        if (defPct != 0f)
        {
            attr.AddAttr(AttrType.Defense,      defPct, true);
            attr.AddAttr(AttrType.MagicDefense, defPct, true);
        }
        if (hpPct != 0f)
            attr.AddAttr(AttrType.MaxHp, hpPct, true);
        Debug.Log($"[Mercenary] 养成资质加成生效：{hid} Lv{MercGrowSystem.LevelOf(hid)} → 攻/魔攻 +{atkPct:0%}，防/魔防 +{defPct:0%}，血 +{hpPct:0%}");
        // 【2026-11-25 主人拍板「升星/等级对战斗属性不要算错或漏算」】养成血乘区挂上后同步拉满：
        // SetupAttributes 的满血是在<b>基底阶段</b>赋的（:141），星级那层自己带了一句拉满
        //（见 ApplyOutStarBonus），养成这层原来漏了 → 有养成记录但 0 星级的佣兵出生时
        // 上限涨了、当前血还停在基底值（血条不满）。RecalcAttr 在外层用 hpBefore 钳回
        //（只钳上限不回满），所以石像赐福重算不受本行影响。
        currentHp = attr.GetAttr(AttrType.MaxHp);
    }

    // 【2026-11-09】羁绊乘区已并入 MercRosterDefs 属性公式唯一出口（按 hireId 判），
    // 战斗侧补挂乘区整条删除，避免出现双乘 2.25；此处不再有幂等闸与补挂逻辑。

    // ============================================================
    // 【2026-10-22 主人拍板 v4.1】石像赐福：佣兵也吃 BattleManager.tempBuffs
    // ============================================================

    /// <summary>
    /// 【2026-10-22 主人拍板 v4.1】把 BattleManager.tempBuffs（石像赐福 / 局内强化卡，与主角同款口径：
    /// 读同一份 tempBuffs 列表，逐条 AttrBonusData 叠加）叠进佣兵属性。
    /// 装配时机 = SetupAttributes 基底写完后，所以中途抽奖入队 / 阵亡复活（SpawnMercenary → Init）
    /// 的新佣兵生成时自然带上，无需额外接线。
    /// </summary>
    void ApplyRunTempBuffs()
    {
        var bm = BattleManager.Instance;
        if (bm == null || bm.tempBuffs == null || bm.tempBuffs.Count == 0 || attr == null) return;
        for (int i = 0; i < bm.tempBuffs.Count; i++)
        {
            var b = bm.tempBuffs[i];
            if (b == null) continue;
            attr.AddAttr(b.attrType, b.value, b.isPercent);
        }
        currentHp = Mathf.Min(currentHp, attr.GetAttr(AttrType.MaxHp));
    }

    /// <summary>
    /// 【2026-10-22 主人拍板 v4.1】赐福瞬间对在场佣兵触发的重算入口：
    /// 全量重建基底（SetupAttributes）后由 ApplyRunTempBuffs 统一叠加 tempBuffs —— 幂等，
    /// 不会与既有加成算重；当前血量保持绝对值（与 Hero.RecalcAttr 同口径，只钳上限不回满）。
    /// 死亡/复活不回退：复活链 SpawnMercenary → Init → SetupAttributes 会重新带上全部 tempBuffs。
    /// </summary>
    public void RecalcAttr()
    {
        if (attr == null || string.IsNullOrEmpty(mercId)) return;
        float hpBefore = currentHp;
        SetupAttributes(mercId, Mathf.Max(1, mercLevel));
        currentHp = Mathf.Min(hpBefore, attr.GetAttr(AttrType.MaxHp));
    }

    protected override WeaponAttackType GetAttackType()
        => UsesMagicAttack(mercId) ? WeaponAttackType.Magic : WeaponAttackType.Physical;

    protected override AttackVfxKit GetAttackVfxKit()
    {
        // 2026-10-23 主人拍板：形态 → 特效只在这一处映射，判定走 JobKindOf。
        switch (MercRosterDefs.JobKindOf(mercId))
        {
            case MercRosterDefs.MercJobKind.Bow: return AttackVfxKit.Bow;
            case MercRosterDefs.MercJobKind.Magic: return AttackVfxKit.Orb;
            default: return AttackVfxKit.MeleeSlash;
        }
    }

    /// <summary>
    /// 队形车道（相对玩家 0）。【2026-10-11 主人拍板】原值 -0.35 / +0.35：
    /// 0 号站在最下面那条，被底部 UI（背包 / 技能条）挡住，主人原话「招募到的佣兵位置往上移点 现在在最下面被挡住了」。
    /// 现在整体往上抬到 -0.15 / +0.45（仍在可行走区 -0.809 ~ 0.526 内，超出由 BattleLaneBounds 自己钳）。
    /// 想再调只改这两个数，别在别处另写一套队形。
    /// </summary>
}
