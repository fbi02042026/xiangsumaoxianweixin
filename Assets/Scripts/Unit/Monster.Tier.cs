/// <summary>
/// 怪物层级（2026-12-29 新增）：视觉与反馈链路的唯一层级读数。
/// 0 普通 / 1 词缀 / 2 精英 / 3 首领；优先级 首领 &gt; 精英 &gt; 词缀 &gt; 普通。
/// 旧数值链路（血 / 攻 / 掉落 / 波次）不读这里，保持各自原判据。
/// </summary>
public enum MonsterTier
{
    Normal = 0,
    Affix = 1,
    Elite = 2,
    Boss = 3,
}

public partial class Monster
{
    /// <summary>当前层级（Init 末尾由 AssignTier 写入，回池归 Normal）。</summary>
    public MonsterTier TierValue { get; private set; }

    /// <summary>Init 末尾调用：判据沿用既有 _isBossUnit / _eliteWave / hasFixedAffix，不新增分类逻辑。</summary>
    internal void AssignTier(bool hasFixedAffix)
    {
        if (_isBossUnit) TierValue = MonsterTier.Boss;
        else if (_eliteWave) TierValue = MonsterTier.Elite;
        else if (hasFixedAffix) TierValue = MonsterTier.Affix;
        else TierValue = MonsterTier.Normal;
    }
}
