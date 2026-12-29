using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 本局战斗统计快照（结算界面）。
/// </summary>
[Serializable]
public class BattleRunStats
{
    public const string PlayerMvpKey = "player";
    public const float MvpDamageWeight = 1f;
    public const float MvpHealWeight = 0.5f;
    /// <summary>每击杀折合固定分（约一只小怪血量量级）。</summary>
    public const float MvpKillScore = 80f;

    public int KillCount;
    public int EliteKillCount;
    public int BossKillCount;
    public float DamageDealt;
    public float BossDamageDealt;
    public float DamageTaken;
    public float BattleTimeSec;
    public int CritCount;
    public int MaxKillCombo;
    public float HealingReceived;
    public long GoldGained;
    /// <summary>【2026-10-18 主人反馈「通关没给金币」】本局毛收入记账：任务金/宝箱/首通/装备折金/拆分币
    /// 等所有进账都记一笔（不扣抽奖花费）。【2026-10-18 双钱包拆分】顶部 HUD 与结算「金币」栏都显示它，
    /// 写回城镇的也是它 —— 抽奖花的是抽奖币池（currentGold），碰不到这本账。</summary>
    public long GoldEarned;
    public int TalentGained;
    /// <summary>本局实际入账的洗练石（2026-12-27：通关掉落 / 拆解掉落，结算与「获得奖励」展示用）。</summary>
    public int EnchantStoneGained;
    /// <summary>本关实际发放的玩家经验量（唯一来源 = LevelSystem.AddStageClearExp 返回值）</summary>
    public int ExpGained;
    public int EquipCount;
    public int DecomposeMatDelta;
    public bool IsDeath;
    public bool IsVictory;
    /// <summary>强退/杀进程导致本局中断，按撤离失败结算（金币保留、构筑清空）。</summary>
    public bool IsEvacFailed;
    public int Chapter;
    public string StageTitle;

    /// <summary>本场最佳：player 或佣兵 hireId。</summary>
    public string MvpKey = PlayerMvpKey;
    public string MvpDisplayName = "冒险者";
    public float MvpScore;

    [Serializable]
    public class AllyContribution
    {
        public string key;
        public string displayName;
        public float damage;
        public int kills;
        public float healingDone;

        public float Score =>
            damage * MvpDamageWeight + kills * MvpKillScore + healingDone * MvpHealWeight;
    }

    public List<AllyContribution> AllyContributions = new List<AllyContribution>();

    /// <summary>本局实际获得的装备（弹出「恭喜获得」时记一笔）。</summary>
    public List<EquipGainEntry> EquipGains = new List<EquipGainEntry>();

    /// <summary>
    /// 【2026-11-10 主人拍板「徽记 卷轴 礼物都要进奖励格」】活动副本本局实际产出的奖励格，
    /// 由各副本发放链写入，结算界面 BuildRewardCells 统一追加（数据出口唯一）。
    /// </summary>
    public List<SettlementRewardCell> ActivityRewardCells = new List<SettlementRewardCell>();

    /// <summary>活动副本奖励格唯一写入口：同名合并数量，同类只占一格。</summary>
    public void AddActivityReward(string label, int count, Sprite icon)
    {
        if (string.IsNullOrEmpty(label) || count <= 0) return;
        for (int i = 0; i < ActivityRewardCells.Count; i++)
        {
            var c = ActivityRewardCells[i];
            if (c != null && c.label == label)
            {
                c.count += count;
                return;
            }
        }
        ActivityRewardCells.Add(new SettlementRewardCell
        {
            label = label,
            count = count,
            icon = icon
        });
    }

    public void AddEquipGain(EquipInstance eq)
    {
        if (eq == null) return;
        // 2026-10-09 主人拍板：结算物品图标走装备取图唯一入口 EquipIcons.Resolve（模板→iconFileName→templateId 全链）。
        // 旧写法只试 eq.icon 与 template.iconFileName，无模板的裂缝件必然拿不到图 → 结算格子露空。
        Sprite icon = EquipIcons.Resolve(eq);
        EquipGains.Add(new EquipGainEntry
        {
            name = string.IsNullOrEmpty(eq.equipName) ? "装备" : eq.equipName,
            icon = icon,
            rarity = eq.rarity
        });
    }

    public void Reset()
    {
        KillCount = 0;
        EliteKillCount = 0;
        BossKillCount = 0;
        DamageDealt = 0f;
        BossDamageDealt = 0f;
        DamageTaken = 0f;
        BattleTimeSec = 0f;
        CritCount = 0;
        MaxKillCombo = 0;
        HealingReceived = 0f;
        GoldGained = 0;
        GoldEarned = 0;
        TalentGained = 0;
        EnchantStoneGained = 0;
        ExpGained = 0;
        EquipCount = 0;
        DecomposeMatDelta = 0;
        IsDeath = false;
        IsVictory = false;
        IsEvacFailed = false;
        Chapter = 1;
        StageTitle = "";
        MvpKey = PlayerMvpKey;
        MvpDisplayName = "冒险者";
        MvpScore = 0f;
        AllyContributions.Clear();
        EquipGains.Clear();
        ActivityRewardCells.Clear();
    }

    public AllyContribution EnsureAlly(string key, string displayName)
    {
        if (string.IsNullOrEmpty(key)) key = PlayerMvpKey;
        for (int i = 0; i < AllyContributions.Count; i++)
        {
            if (AllyContributions[i] != null && AllyContributions[i].key == key)
            {
                if (!string.IsNullOrEmpty(displayName))
                    AllyContributions[i].displayName = displayName;
                return AllyContributions[i];
            }
        }
        var c = new AllyContribution
        {
            key = key,
            displayName = string.IsNullOrEmpty(displayName) ? key : displayName
        };
        AllyContributions.Add(c);
        return c;
    }

    /// <summary>综合分最高者；平分优先玩家。</summary>
    public void ResolveMvp()
    {
        AllyContribution best = null;
        float bestScore = -1f;
        for (int i = 0; i < AllyContributions.Count; i++)
        {
            var c = AllyContributions[i];
            if (c == null) continue;
            float s = c.Score;
            bool better = s > bestScore + 0.01f
                || (Mathf.Abs(s - bestScore) <= 0.01f && c.key == PlayerMvpKey);
            if (better)
            {
                bestScore = s;
                best = c;
            }
        }
        if (best == null)
        {
            MvpKey = PlayerMvpKey;
            MvpDisplayName = "冒险者";
            MvpScore = 0f;
            return;
        }
        MvpKey = best.key;
        MvpDisplayName = string.IsNullOrEmpty(best.displayName) ? best.key : best.displayName;
        MvpScore = bestScore;
    }
}

/// <summary>结算奖励格（运行时填充，不含经验）。</summary>
[Serializable]
public class SettlementRewardCell
{
    public string label;
    public int count;
    public Sprite icon;
    public Color frameColor = new Color(0.55f, 0.45f, 0.25f, 1f);
    /// <summary>图标上方的小标签（如「悬赏」）；空 = 不显示。用于把同类资源（金币）的不同来源单独标识。</summary>
    public string topTag;
    /// <summary>topTag 的字色；默认醒目橙红，与普通金币格区分。</summary>
    public Color topTagColor = new Color(0.95f, 0.45f, 0.15f, 1f);
}

/// <summary>本局获得的一件装备（结算奖励格用）。</summary>
[Serializable]
public class EquipGainEntry
{
    public string name;
    public Sprite icon;
    public Rarity rarity;
}
