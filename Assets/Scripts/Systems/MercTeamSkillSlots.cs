using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 队伍主动技位（名额 + 分配）。2026-11-30 主人拍板：佣兵不再人手一个主动技。
/// <para><b>名额</b>（<see cref="CapacityOf"/>）：1 人 = 0 位、2 人 = 1 位、3 人 = 2 位；
/// 队里只要有传奇，名额至少 1（1 人传奇也能放）。</para>
/// <para><b>谁占位</b>：稀有度 传奇＞稀有＞普通，同级按入队顺序（前占先得）。
/// 传奇不额外加位，只是"优先占"——3 人 2 位时传奇锁 1 个，普通抢剩下 1 个。</para>
/// <para><b>只压主动技</b>：被动技每人照旧（不动 <c>passiveSkillId</c>）。</para>
/// <para><b>唯一出口 = <see cref="Apply"/></b>：队伍构成变化（入队 / 换人 / 离队 / 进关 / 升级刷新）后调一次。
/// 只对"分配结果变了"的人重绑 —— 重绑会重挂开场 CD，无条件重绑等于白送冷却。</para>
/// </summary>
public static class MercTeamSkillSlots
{
    /// <summary>
    /// 引导局破例：塔克是 Rare（H003），单人上场按规则会是 0 主动技，
    /// 教学首战直接变纯普攻。所以引导局保留各自技能，不参与名额压缩。
    /// </summary>
    const bool TutorialKeepsAll = true;

    /// <summary>技能位名额：人数 - 1，有传奇保底 1，封顶人数。</summary>
    public static int CapacityOf(int mercCount, bool anyLegendary)
    {
        if (mercCount <= 0) return 0;
        int cap = mercCount - 1;
        if (anyLegendary) cap = Mathf.Max(cap, 1);
        return Mathf.Clamp(cap, 0, mercCount);
    }

    /// <summary>
    /// 算出本轮"谁能放技能"：键 = hireId（无则 mercId），值 = 该佣兵要绑的主动技 id；
    /// 值为 null = 这轮没分到技位（要收起主动技）。
    /// </summary>
    /// <returns>null = 引导局破例，不接管（各自保留技能）。</returns>
    public static Dictionary<string, string> ResolveAssignment()
    {
        if (TutorialKeepsAll && TutorialDirector.IsTutorialBattle) return null;

        var map = new Dictionary<string, string>();
        var entries = RunLoadout.Mercs();
        if (entries == null || entries.Count == 0) return map;

        bool anyLegendary = false;
        var candidates = new List<int>();   // 有主动技的条目下标
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (e == null) continue;
            if (RarityOf(e) == MercRosterDefs.MercRarity.Legendary) anyLegendary = true;
            if (!string.IsNullOrEmpty(SkillIdOf(e))) candidates.Add(i);
            map[KeyOf(e.hireId, e.mercId)] = null;   // 默认这轮不绑
        }

        // 稀有度降序、同级入队顺序升序（前占先得）
        candidates.Sort((a, b) =>
        {
            int ra = (int)RarityOf(entries[a]);
            int rb = (int)RarityOf(entries[b]);
            return ra != rb ? rb.CompareTo(ra) : a.CompareTo(b);
        });

        int cap = CapacityOf(entries.Count, anyLegendary);
        for (int i = 0; i < candidates.Count && i < cap; i++)
        {
            var e = entries[candidates[i]];
            map[KeyOf(e.hireId, e.mercId)] = SkillIdOf(e);
        }
        return map;
    }

    /// <summary>
    /// 把规则落到场上单位：只给分配结果变了的佣兵重绑，没变的保留当前冷却。
    /// 不在本局名单的单位（引导演出替身 / 正在离场的旧佣兵）一律不接管。
    /// </summary>
    public static void Apply()
    {
        if (!RunLoadout.IsActive) return;
        var map = ResolveAssignment();
        if (map == null) return;                    // 引导局：保留各自技能，不接管
        var mm = MercenaryManager.Instance;
        if (mm == null) return;

        var units = mm.GetActiveMercs();
        for (int i = 0; i < units.Count; i++)
        {
            var u = units[i];
            if (u == null || u.SkillCaster == null) continue;
            string key = KeyOf(u.hireId, u.mercId);
            if (!map.TryGetValue(key, out var desired)) continue;   // 不在名单：不接管

            if (SameSkill(u.SkillCaster.ActiveSkillId, desired)) continue;
            u.SkillCaster.Bind(u, desired);
            Debug.Log(string.IsNullOrEmpty(desired)
                ? $"[MercTeamSkill] 收起主动技 → {u.DisplayName}（本轮没分到技位）"
                : $"[MercTeamSkill] 分配主动技 {desired} → {u.DisplayName}");
        }
    }

    /// <summary>
    /// 该佣兵是否"在队、自己有主动技、但本轮没分到技位"（HUD 置灰用）。
    /// 表里本来就没配主动技的佣兵返回 false —— 那是"这个人没技能"，不是"被挤掉"。
    /// </summary>
    public static bool IsBenched(Mercenary m)
    {
        if (m == null || m.SkillCaster == null) return false;
        if (m.SkillCaster.HasActiveSkill) return false;
        return !string.IsNullOrEmpty(CandidateSkillId(m.hireId, m.mercId));
    }

    /// <summary>该佣兵自身的主动技 id（被挤掉时 HUD 用它画灰图标；表里没配返回 null）。</summary>
    public static string CandidateSkillId(string hireId, string mercId)
    {
        var entry = RunLoadout.IsActive ? RunLoadout.FindMerc(!string.IsNullOrEmpty(hireId) ? hireId : mercId) : null;
        if (entry != null)
        {
            string own = SkillIdOf(entry);
            if (!string.IsNullOrEmpty(own)) return own;
        }
        if (!TryGetDef(hireId, mercId, out var def)) return null;
        return def.ActiveSkillId;
    }

    // ============================================================
    // 内部小工具（都只服务本类，别外传）
    // ============================================================

    static string KeyOf(string hireId, string mercId)
        => !string.IsNullOrEmpty(hireId) ? hireId : mercId;

    /// <summary>条目自带的主动技（招募时已从花名册写入）；缺了回退花名册表列。</summary>
    static string SkillIdOf(RunMercEntry e)
    {
        if (e == null) return null;
        if (!string.IsNullOrEmpty(e.skillId)) return e.skillId;
        return TryGetDef(e.hireId, e.mercId, out var def) ? def.ActiveSkillId : null;
    }

    static MercRosterDefs.MercRarity RarityOf(RunMercEntry e)
    {
        if (e == null) return MercRosterDefs.MercRarity.Common;
        return TryGetDef(e.hireId, e.mercId, out var def) ? def.Rarity : MercRosterDefs.MercRarity.Common;
    }

    static bool TryGetDef(string hireId, string mercId, out MercRosterDefs.Def def)
    {
        def = default;
        if (!string.IsNullOrEmpty(hireId) && MercRosterDefs.TryGetByHireId(hireId, out def)) return true;
        if (!string.IsNullOrEmpty(mercId) && MercRosterDefs.TryGetByAssetId(mercId, out def)) return true;
        return false;
    }

    static bool SameSkill(string a, string b)
    {
        bool ea = string.IsNullOrEmpty(a), eb = string.IsNullOrEmpty(b);
        if (ea || eb) return ea && eb;
        return string.Equals(a, b, System.StringComparison.Ordinal);
    }
}
