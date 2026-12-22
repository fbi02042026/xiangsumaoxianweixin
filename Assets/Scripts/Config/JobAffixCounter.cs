using System.Collections.Generic;

/// <summary>
/// 【2026-12-22 主人拍板】职业 × 词条相克矩阵（有向图，不强制闭环）。
/// 设计原则：压力环强就给双压力、扛线弱势单压力；每个职业都有明确解法，无死角。
/// 消费点：WavePlanner 签名怪配怪（GetSignatureMonster）、AffixMonsterNoticeUI 弹窗提示。
/// </summary>
public static class JobAffixCounter
{
    /// <summary>第 1~2 章只出这些中性词条（先易后难的教学期），不出现任何克制词条。</summary>
    public static readonly MonsterAffixId[] NeutralAffixes =
    {
        MonsterAffixId.Frenzy,
        MonsterAffixId.Crit,
        MonsterAffixId.Thorns,
        MonsterAffixId.Split,
        MonsterAffixId.Swift,   // 迅捷机制简单（就是跑），教学期友好
    };

    /// <summary>
    /// 该职业被哪些词条克制（压力列表，按压力强度排）。
    /// 剑盾（扛线弱势）→ 只被铁壁单克；游侠（风筝强势）→ 吸血+物免双克；
    /// 法师（爆发强势）→ 迅捷+再生+召唤+嘲讽四克（远程脆皮是全场靶子，压力最大）；
    /// 狂战/重装（近战物理）→ 铁壁+毒雾；牧师（远程魔法治疗）→ 迅捷+召唤（后排被围殴）。
    /// </summary>
    public static MonsterAffixId[] ChallengeAffixesFor(PlayerJobId job)
    {
        switch (job)
        {
            case PlayerJobId.SwordShield: return new MonsterAffixId[] { MonsterAffixId.Bulwark };
            case PlayerJobId.Berserker:   return new MonsterAffixId[] { MonsterAffixId.Bulwark, MonsterAffixId.PoisonMist };
            case PlayerJobId.Ranger:      return new MonsterAffixId[] { MonsterAffixId.Leech, MonsterAffixId.ArmorPierce };
            case PlayerJobId.Mage:        return new MonsterAffixId[] { MonsterAffixId.Swift, MonsterAffixId.Regen, MonsterAffixId.Summon, MonsterAffixId.Taunt };
            case PlayerJobId.Priest:      return new MonsterAffixId[] { MonsterAffixId.Swift, MonsterAffixId.Summon };
            case PlayerJobId.Heavy:       return new MonsterAffixId[] { MonsterAffixId.PoisonMist, MonsterAffixId.Bulwark };
            default: return new MonsterAffixId[0];
        }
    }

    /// <summary>该职业最优先出的克制词条（签名怪 bias 用，取压力列表第一个）。</summary>
    public static string PrimaryChallengeAffix(PlayerJobId job)
    {
        var list = ChallengeAffixesFor(job);
        return list.Length > 0 ? MonsterAffixIdToName(list[0]) : null;
    }

    /// <summary>轮换池 = 中性词条 + 该职业克制词条（克制词条权重高，主压力优先出）。</summary>
    public static List<string> BiasPoolFor(PlayerJobId job, int chapter)
    {
        var pool = new List<string>();
        for (int i = 0; i < NeutralAffixes.Length; i++)
            pool.Add(MonsterAffixIdToName(NeutralAffixes[i]));
        if (chapter >= 3)
        {
            var challenge = ChallengeAffixesFor(job);
            for (int i = 0; i < challenge.Length; i++)
                pool.Add(MonsterAffixIdToName(challenge[i]));
        }
        return pool;
    }

    static string MonsterAffixIdToName(MonsterAffixId id)
    {
        switch (id)
        {
            case MonsterAffixId.Frenzy:       return "Frenzy";
            case MonsterAffixId.Bulwark:      return "Bulwark";
            case MonsterAffixId.Thorns:       return "Thorns";
            case MonsterAffixId.Swift:        return "Swift";
            case MonsterAffixId.Leech:         return "Leech";
            case MonsterAffixId.Split:         return "Split";
            case MonsterAffixId.Crit:         return "Crit";
            case MonsterAffixId.ArmorPierce:  return "ArmorPierce";
            case MonsterAffixId.Regen:        return "Regen";
            case MonsterAffixId.PoisonMist:   return "PoisonMist";
            case MonsterAffixId.Summon:       return "Summon";
            case MonsterAffixId.Taunt:        return "Taunt";
            default: return null;
        }
    }

    /// <summary>该词条是否克制玩家当前职业（弹窗提示行用）。</summary>
    public static bool IsChallengeForCurrentJob(MonsterAffixId affixId)
    {
        var job = PlayerJobDefs.GetSelected();
        var list = ChallengeAffixesFor(job);
        for (int i = 0; i < list.Length; i++)
            if (list[i] == affixId) return true;
        return false;
    }
}
