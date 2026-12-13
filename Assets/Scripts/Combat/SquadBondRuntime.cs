using UnityEngine;
// 【2026-12-02】职位枚举是 MercRosterDefs 的嵌套类型（项目统一写全名），这里起个别名只为行内可读
using MercJobKind = MercRosterDefs.MercJobKind;

/// <summary>
/// 小队羁绊的运行时结算（2026-12-02，B2 被动部分）。
/// <para>职责：从 <see cref="RunLoadout"/> 的佣兵表 的职位组合认出当前配方，向战斗提供四个乘区：
/// 造成伤害 / 受到伤害 / 防御 / 受击反弹。除了这四个读数，别处不许再算羁绊。</para>
/// <para>🔴 总开关 <see cref="Enabled"/>：置 false 全部乘区回 1、不反弹，等于羁绊未上线。
/// 回退 = 关开关，或删本文件 + SquadBondDefs.cs + 撤销 UnitBase.Damage.cs / DamageFormula.cs 的四处读数。</para>
/// <para>不做的事：不选队、不改属性面板、不做主动技（B2b）、不做 UI。缓存按队伍签名自动失效，换人/离队不用通知。</para>
/// </summary>
public static class SquadBondRuntime
{
    /// <summary>总开关（整体回退用）。</summary>
    public const bool Enabled = true;

    /// <summary>
    /// 「全队」是否包含玩家本人。
    /// <para>true = 玩家 + 3 佣兵都吃被动（按字面「全队」）；false = 只有 3 名佣兵吃（方案 §2.3「小队 = 纯佣兵」的严格读法）。</para>
    /// <para>2026-12-02 待主人拍板，先按 true（否则加成落在非主 C 身上，实机几乎看不出变化）。</para>
    /// </summary>
    public const bool IncludePlayer = true;

    static SquadBondId _combo = SquadBondId.None;
    static int _sigCount = -1;
    static string _sig0, _sig1, _sig2;

    /// <summary>当前配方（自动按队伍变化刷新）。</summary>
    public static SquadBondId Combo
    {
        get { EnsureFresh(); return _combo; }
    }

    /// <summary>当前配方定义；野队返回 null。</summary>
    public static SquadBondDef Def
    {
        get { EnsureFresh(); return SquadBondDefs.Get(_combo); }
    }

    /// <summary>
    /// 按队伍重算配方。缓存键 = 人数 + 前 3 人的 mercId/hireId，
    /// 换人 / 离队 / 开新局都会自然失效，调用方不需要在别处通知。
    /// </summary>
    public static void EnsureFresh()
    {
        if (!Enabled)
        {
            _combo = SquadBondId.None;
            return;
        }

        // 没开局（城镇/结算等）直接当野队，避免 Mercs() 在 _data 为空时每帧 new 一个空表
        if (RunLoadout.Data == null)
        {
            _combo = SquadBondId.None;
            _sigCount = -1;
            return;
        }

        var mercs = RunLoadout.Mercs();
        int n = mercs != null ? mercs.Count : 0;
        string s0 = KeyAt(mercs, 0);
        string s1 = KeyAt(mercs, 1);
        string s2 = KeyAt(mercs, 2);
        if (n == _sigCount && s0 == _sig0 && s1 == _sig1 && s2 == _sig2) return;

        _sigCount = n;
        _sig0 = s0;
        _sig1 = s1;
        _sig2 = s2;

        var jobs = new MercJobKind[SquadBondDefs.RecipeSize];
        int used = 0;
        for (int i = 0; i < n && used < jobs.Length; i++)
        {
            string key = KeyAt(mercs, i);
            if (string.IsNullOrEmpty(key)) continue;
            jobs[used++] = MercRosterDefs.JobKindOf(key);
        }
        // 不足 3 人 = 凑不成配方（Resolve 内部也会判，这里显式写出来便于读）
        _combo = used < SquadBondDefs.RecipeSize ? SquadBondId.None : SquadBondDefs.Resolve(jobs);
        Debug.Log($"[SquadBond] 队伍 → {(_combo == SquadBondId.None ? "野队（无羁绊）" : SquadBondDefs.Get(_combo).Name)}（{n} 人）");
    }

    /// <summary>进本时主动喊一次，让 Console 能直接看到这局匹配到哪套（不做 UI）。</summary>
    public static void Announce()
    {
        EnsureFresh();
        var def = SquadBondDefs.Get(_combo);
        if (def == null)
        {
            Debug.Log("[SquadBond] 本局是野队：无羁绊技，纯属性硬解");
            return;
        }
        Debug.Log($"[SquadBond] 本局羁绊：{def.Name}（{def.Recipe}）| 被动：{def.PassiveText} | 主动：{def.ActiveText}");
    }

    /// <summary>全队造成伤害的乘区（只有菜刀队 &gt; 1）。</summary>
    public static float DamageDealtMul(UnitBase source)
    {
        if (!Enabled || source == null || !source.isAlly) return 1f;
        EnsureFresh();
        var def = SquadBondDefs.Get(_combo);
        if (def == null || Mathf.Approximately(def.DamageDealtMul, 1f)) return 1f;
        if (!IncludePlayer && !(source is Mercenary)) return 1f;
        return def.DamageDealtMul;
    }

    /// <summary>全队受到伤害的乘区（只有万金油/野路/双法队 &lt; 1）。</summary>
    public static float IncomingMul(UnitBase victim)
    {
        if (!Enabled || victim == null || !victim.isAlly) return 1f;
        EnsureFresh();
        var def = SquadBondDefs.Get(_combo);
        float passive = def != null ? def.IncomingMul : 1f;
        if (Mathf.Approximately(passive, 1f)) return 1f;
        if (!IncludePlayer && !(victim is Mercenary)) return 1f;
        return passive;
    }

    /// <summary>
    /// 本次结算里「目标防御」的乘区，两个方向合成一个数：
    /// 菜刀队打人 → 目标防御 ×0.8（破甲）；防反队挨打 → 自己防御 ×1.2。
    /// </summary>
    public static float DefenseMul(UnitBase attacker, UnitBase victim)
    {
        if (!Enabled) return 1f;
        EnsureFresh();
        float mul = 1f;

        var atkDef = SquadBondDefs.Get(_combo);
        if (atkDef != null && atkDef.ArmorPenetration > 0f
            && attacker != null && attacker.isAlly
            && (IncludePlayer || attacker is Mercenary))
        {
            mul *= Mathf.Clamp01(1f - atkDef.ArmorPenetration);
        }

        if (atkDef != null && atkDef.DefenseMul > 1f
            && victim != null && victim.isAlly
            && (IncludePlayer || victim is Mercenary))
        {
            mul *= atkDef.DefenseMul;
        }

        return mul;
    }

    /// <summary>
    /// 我方受击后的反弹。只有防反队有；按「实际扣血量」的比例弹回攻击者。
    /// <para>⚠ 反弹以 source = null 调对方 TakeDamage，与怪物「荆棘」词缀同口径 ——
    /// 传来源会互弹成死循环。</para>
    /// </summary>
    public static void TryReflect(UnitBase victim, UnitBase attacker, float actualDamage)
    {
        if (!Enabled || actualDamage <= 0f) return;
        if (victim == null || attacker == null) return;
        if (!victim.isAlly || attacker.isAlly || attacker.isDead) return;

        EnsureFresh();
        var def = SquadBondDefs.Get(_combo);
        if (def == null || def.ThornsRatio <= 0f) return;
        if (!IncludePlayer && !(victim is Mercenary)) return;

        // 【2026-12-13】铁壁阵随蓄能制一起废弃，反弹回到纯被动倍率
        float back = actualDamage * def.ThornsRatio;
        if (back < 1f) return;
        attacker.TakeDamage(back, false, true, true, 0, null);
    }

    static string KeyAt(System.Collections.Generic.List<RunMercEntry> mercs, int index)
    {
        if (mercs == null || index < 0 || index >= mercs.Count) return null;
        var m = mercs[index];
        if (m == null) return null;
        return !string.IsNullOrEmpty(m.mercId) ? m.mercId : m.hireId;
    }
}
