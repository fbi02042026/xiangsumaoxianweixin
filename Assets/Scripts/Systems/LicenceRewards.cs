using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 执照考核奖励发放（2027-01-01 从 BattleManager.LicenceExam 抽出，原因：主人定「通过后回执照界面点领取奖励才发」，
/// 发奖不再发生在战斗结算里，而发生在 LicenceUI 点按钮时 → 需要一份不依赖 BattleManager 的静态发奖入口）。
/// <para>唯一发奖真源，数据全读 LicenceDefs 表（钻 / 金币 / 卷 / 里程武器 / 传奇佣兵 / 集齐五档大奖）。</para>
/// </summary>
public static class LicenceRewards
{
    /// <summary>
    /// 领取 [from, to] 闭区间内所有档位的奖励，返回发放汇总文案（无内容返回空串）。
    /// 调用方（LicenceSystem.ClaimPendingRewards）负责记已领档位与落盘。
    /// </summary>
    public static string ClaimRange(SaveData data, int from, int to)
    {
        var all = new List<string>();
        int lo = Mathf.Max(0, from);
        int hi = Mathf.Min(to, LicenceDefs.Count - 1);
        for (int i = lo; i <= hi; i++)
        {
            string one = GrantOne(data, i);
            if (!string.IsNullOrEmpty(one)) all.Add(one);
        }
        return string.Join("  ", all);
    }

    /// <summary>发一档奖励（定稿表）；返回本档发放明细文案，空返回 null。</summary>
    static string GrantOne(SaveData data, int idx)
    {
        var exam = LicenceDefs.Of(idx);
        var parts = new List<string>();

        if (exam.Diamond > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, exam.Diamond, save: false, notify: false);
            parts.Add($"钻石+{exam.Diamond}");
        }
        if (exam.Gold > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, exam.Gold, save: false, notify: false);
            parts.Add($"金币+{exam.Gold}");
        }
        if (exam.ScrollCommon > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.ScrollCommon, exam.ScrollCommon, save: false, notify: false);
            parts.Add($"普通招募卷+{exam.ScrollCommon}");
        }
        if (exam.ScrollLegendary > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.ScrollLegendary, exam.ScrollLegendary, save: false, notify: false);
            parts.Add($"高级招募卷+{exam.ScrollLegendary}");
        }

        // B 档：里程武器 ×1（按职业发死：剑盾=钢骨盾 / 游侠=猎手长弓 / 法师=暮火之杖，橙档）
        if (exam.RewardKind == 1)
        {
            string granted = GrantMilestoneWeapon();
            if (granted != null) parts.Add(granted);
        }
        // A 档：传奇佣兵「奥蕾莉亚」直接入队（H024）
        if (exam.RewardKind == 2 && data != null)
        {
            bool isNew = data.UnlockMerc("H024");
            if (isNew) parts.Add("传奇佣兵奥蕾莉亚入队");
            else Debug.Log("[Licence] 奥蕾莉亚已在队（防御），不再重复入队");
        }
        // 集齐五档大奖（考过 S 才触发；领奖记档位只领一次 → 天然只发一次）
        if (idx == LicenceDefs.Count - 1)
            parts.Add(GrantGrandPrize());

        return parts.Count > 0 ? exam.Name + "：" + string.Join(" ", parts) : null;
    }

    /// <summary>B 档按当前职业会拿到的武器名（胜利面板展示格文案）。</summary>
    public static string MilestoneWeaponName()
    {
        int job = (int)PlayerJobDefs.GetSelected();
        if (job == (int)PlayerJobId.SwordShield) return "钢骨盾";
        if (job == (int)PlayerJobId.Ranger) return "猎手长弓";
        return SpecialWeapons.DisplayName;   // 法师：暮火之杖
    }

    /// <summary>B 档里程武器发货（按当前职业定死，橙档 tier=4）：生成实例 → 直接装备 → 局外池同模板回写 → 记档位。
    /// 照 AdventureLogMileage.TryUpgradeMilestone 口径，只是不扣里程点（考核奖励免费发）。成功返回片段，失败 null。</summary>
    static string GrantMilestoneWeapon()
    {
        if (BattleBagSystem.Instance == null)
        {
            Debug.LogError("[Licence] B 档武器发货失败：BattleBagSystem 未就绪（不静默）");
            return null;
        }
        int heroLevel = Hero.Instance != null ? Hero.Instance.level : (SaveSystem.Instance?.Data?.playerLevel ?? 1);
        int job = (int)PlayerJobDefs.GetSelected();
        EquipInstance inst = null;
        string grantKey = null;
        if (job == (int)PlayerJobId.SwordShield)
        {
            inst = CreateShieldWeaponInstance(heroLevel);
            grantKey = AdventureLogMileage.ShieldGrantKey;
        }
        else if (job == (int)PlayerJobId.Ranger)
        {
            inst = CreateBowWeaponInstance(heroLevel);
            grantKey = AdventureLogMileage.BowGrantKey;
        }
        else
        {
            inst = SpecialWeapons.CreateTwilightStaff(heroLevel, SpecialWeapons.StaffTierOrange);
            grantKey = SpecialWeapons.GrantKey;
        }
        if (inst == null)
        {
            Debug.LogError("[Licence] B 档武器生成失败（模板缺失），实物未发（不静默）");
            return null;
        }
        if (!BattleBagSystem.Instance.TryEquipDirect(inst))
        {
            Debug.LogError($"[Licence] B 档武器「{inst.equipName}」装备失败，实物未发（不静默）");
            return null;
        }
        AdventureLogMileage.SetMilestoneTier(grantKey, SpecialWeapons.StaffTierOrange);
        PersistentEquipConverter.ReplacePoolSameTemplate(inst, job,
            PersistentEquipConverter.RollQualityScore(inst.rarity, 0));
        return $"获得{inst.equipName}";
    }

    /// <summary>集齐五档终极大奖（2027-01-01 23:45 由七档改五档，数量不变）：称号「五照通」+ 钻石 ×500 + 高级招募卷 ×5。</summary>
    static string GrantGrandPrize()
    {
        ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, 500, save: false, notify: false);
        ResourceWallet.Add(ResourceWallet.ResourceType.ScrollLegendary, 5, save: false, notify: false);
        TitleSystem.Unlock("seven_badges", notify: false);
        Debug.Log("[Licence] 集齐五枚徽章：终极大奖已发（称号「五照通」+ 钻石×500 + 高级招募卷×5）");
        return "集齐五照：钻石+500 高级招募卷+5 称号「五照通」";
    }

    /// <summary>钢骨盾实例（橙档；tier 显式指定）。</summary>
    static EquipInstance CreateShieldWeaponInstance(int heroLevel)
    {
        for (int i = 0; i < AdventureLogMileage.WeaponMilestones.Length; i++)
            if (AdventureLogMileage.WeaponMilestones[i].GrantKey == AdventureLogMileage.ShieldGrantKey)
                return AdventureLogMileage.CreateMilestoneInstance(AdventureLogMileage.WeaponMilestones[i], heroLevel,
                    SpecialWeapons.StaffTierOrange);
        Debug.LogError("[Licence] 钢骨盾里程碑条目缺失，B 档武器无法生成");
        return null;
    }

    /// <summary>猎手长弓实例（橙档；tier 显式指定）。</summary>
    static EquipInstance CreateBowWeaponInstance(int heroLevel)
    {
        for (int i = 0; i < AdventureLogMileage.WeaponMilestones.Length; i++)
            if (AdventureLogMileage.WeaponMilestones[i].GrantKey == AdventureLogMileage.BowGrantKey)
                return AdventureLogMileage.CreateMilestoneInstance(AdventureLogMileage.WeaponMilestones[i], heroLevel,
                    SpecialWeapons.StaffTierOrange);
        Debug.LogError("[Licence] 猎手长弓里程碑条目缺失，B 档武器无法生成");
        return null;
    }
}
