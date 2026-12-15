using System.Collections.Generic;
using UnityEngine;

// 战斗编排器 partial —— 执照考核结算（2026-12-11 由 Settlement 链路拆出，职责单一：升档 + 定稿发奖 + 回城）
public partial class BattleManager
{
    /// <summary>
    /// 执照考核结算（2026-12-11 主人拍板「执照改为挑战考官考出来」）：
    /// ① LicenceSystem.Pass(档) 升档（只升不降，重复/跳档天然拦截）；
    /// ② 按 LicenceDefs 定稿表发奖（钻/金币/卷/里程武器/传奇佣兵，一次性首通）；
    /// ③ 集齐七档（考过 S）→ 终极大奖：称号「七照通」+ 500 钻 + 高级卷 ×5；
    /// ④ 回城（照竞技场口径，不推进主线）。
    /// 打输不走这里（死亡链收尾，免费重打不掉资源 —— 定稿 §6 设计线）。
    /// </summary>
    public void SettleLicenceExam()
    {
        int idx = LicenceExamIdx;
        if (idx < 0 || idx >= LicenceDefs.Count)
        {
            Debug.LogError($"[Licence] 结算档下标异常：{idx}（进本捕获错或不认识本局是考核），直接回城不发奖");
            EndRunAndReturnToTown();
            return;
        }

        var exam = LicenceDefs.Of(idx);
        bool passed = LicenceSystem.Pass(idx);
        if (!passed)
        {
            // 已过该档（重复结算防御）：不重复发奖，直接回城
            Debug.Log($"[Licence] 档 {exam.Id} 已过（重复结算防御），不发奖直接回城");
            EndRunAndReturnToTown();
            return;
        }

        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[Licence] 升档成功但存档未就绪，奖励未发（不静默）——执照已记录，重进可见");
            EndRunAndReturnToTown();
            return;
        }

        string summary = exam.Name + "执照考核通过！";

        // ── 钻石（定稿表）──
        if (exam.Diamond > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, exam.Diamond, save: false, notify: false);
            summary += $" 钻石+{exam.Diamond}";
        }
        // ── 金币（F 2000 / S 20000）──
        if (exam.Gold > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, exam.Gold, save: false, notify: false);
            summary += $" 金币+{exam.Gold}";
        }
        // ── 招募卷（E 普通×3 / C 高级×2）──
        if (exam.ScrollCommon > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.ScrollCommon, exam.ScrollCommon, save: false, notify: false);
            summary += $" 普通招募卷+{exam.ScrollCommon}";
        }
        if (exam.ScrollLegendary > 0)
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.ScrollLegendary, exam.ScrollLegendary, save: false, notify: false);
            summary += $" 高级招募卷+{exam.ScrollLegendary}";
        }

        // ── B 档：里程武器 ×1（按职业发死：剑盾=钢骨盾 / 游侠=猎手长弓 / 法师=暮火之杖，橙档）──
        if (exam.RewardKind == 1)
        {
            string granted = GrantLicenceMilestoneWeapon();
            if (granted != null) summary += " " + granted;
        }

        // ── A 档：传奇佣兵「奥蕾莉亚」直接入队（H024，唯一可抗可加血）──
        if (exam.RewardKind == 2)
        {
            bool isNew = data.UnlockMerc("H024");
            if (isNew) summary += " 传奇佣兵奥蕾莉亚入队！";
            else Debug.Log("[Licence] 奥蕾莉亚已在队（重复结算防御），不再重复入队");
        }

        // ── 集齐七档大奖（考过 S 才触发；Pass 只升不降 → 天然只发一次）──
        if (idx == LicenceDefs.Count - 1)
            GrantLicenceGrandPrize();

        SaveSystem.Instance?.Save();
        GuildHallUI.RefreshAllHudStatic();
        UIManager.Instance?.ShowToast(summary, true);

        EndRunAndReturnToTown();
    }

    /// <summary>
    /// 胜利面板的考核奖励格（结果界面展示用；发放真源在 <see cref="SettleLicenceExam"/>，此处只摆展示）。
    /// 缺图标 LogError 不静默（该格留灰块，与竞技场积分格同口径）。
    /// </summary>
    List<SettlementRewardCell> SettleLicenceExamCells()
    {
        var cells = new List<SettlementRewardCell>();
        var exam = LicenceDefs.Of(LicenceExamIdx);
        if (exam.Diamond > 0)
        {
            var icon = CommonIconSprites.Load("icon_diamond_blue");
            if (icon == null) Debug.LogError("[Licence] 钻石图标缺失：CommonIconSprites/icon_diamond_blue（格留灰块）");
            cells.Add(new SettlementRewardCell { label = "+" + exam.Diamond, count = 1, icon = icon });
        }
        if (exam.Gold > 0)
        {
            var icon = CommonIconSprites.Load("icon_gold");
            if (icon == null) Debug.LogError("[Licence] 金币图标缺失：CommonIconSprites/icon_gold（格留灰块）");
            cells.Add(new SettlementRewardCell { label = "+" + exam.Gold, count = 1, icon = icon });
        }
        if (exam.ScrollCommon > 0)
        {
            var icon = CommonIconSprites.Load("icon_hire_scroll");
            if (icon == null) Debug.LogError("[Licence] 招募卷图标缺失：CommonIconSprites/icon_hire_scroll（格留灰块）");
            cells.Add(new SettlementRewardCell { label = "+" + exam.ScrollCommon, count = 1, icon = icon });
        }
        if (exam.ScrollLegendary > 0)
        {
            var icon = CommonIconSprites.Load("icon_hire_scroll");
            if (icon == null) Debug.LogError("[Licence] 招募卷图标缺失：CommonIconSprites/icon_hire_scroll（格留灰块）");
            cells.Add(new SettlementRewardCell { label = "+" + exam.ScrollLegendary, count = 1, icon = icon });
        }
        if (exam.RewardKind == 1)
        {
            cells.Add(new SettlementRewardCell { label = LicenceMilestoneWeaponName(), count = 1, icon = null });
        }
        else if (exam.RewardKind == 2)
        {
            cells.Add(new SettlementRewardCell { label = "奥蕾莉亚入队", count = 1, icon = null });
        }
        if (LicenceExamIdx == LicenceDefs.Count - 1)
        {
            var dia = CommonIconSprites.Load("icon_diamond_blue");
            cells.Add(new SettlementRewardCell { label = "+500", count = 1, icon = dia });
            var scroll = CommonIconSprites.Load("icon_hire_scroll");
            cells.Add(new SettlementRewardCell { label = "+5", count = 1, icon = scroll });
        }
        return cells;
    }

    /// <summary>B 档按当前职业会拿到的武器名（结果格文案；与 GrantLicenceMilestoneWeapon 同一职业判定）。</summary>
    static string LicenceMilestoneWeaponName()
    {
        int job = (int)PlayerJobDefs.GetSelected();
        if (job == (int)PlayerJobId.SwordShield) return "钢骨盾";
        if (job == (int)PlayerJobId.Ranger) return "猎手长弓";
        return SpecialWeapons.DisplayName;   // 法师：暮火之杖
    }

    /// <summary>B 档里程武器发货（按当前职业定死，橙档 tier=4）：生成实例 → 直接装备 → 局外池同模板回写 → 记档位。
    /// 照 AdventureLogMileage.TryUpgradeMilestone 口径，只是不扣里程点（考核奖励免费发）。成功返回 toast 片段，失败 null。</summary>
    string GrantLicenceMilestoneWeapon()
    {
        if (BattleBagSystem.Instance == null)
        {
            Debug.LogError("[Licence] B 档武器发货失败：BattleBagSystem 未就绪（不静默）");
            return null;
        }
        int heroLevel = Hero.Instance != null ? Hero.Instance.level : 1;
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

    /// <summary>集齐七档终极大奖（2026-12-11 定稿）：称号「七照通」+ 钻石 ×500 + 高级招募卷 ×5。</summary>
    void GrantLicenceGrandPrize()
    {
        ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, 500, save: false, notify: false);
        ResourceWallet.Add(ResourceWallet.ResourceType.ScrollLegendary, 5, save: false, notify: false);
        TitleSystem.Unlock("seven_badges", notify: false);
        Debug.Log("[Licence] 集齐七枚徽章：终极大奖已发（称号「七照通」+ 钻石×500 + 高级招募卷×5）");
    }

    /// <summary>钢骨盾实例（橙档；CreateShieldBattleInstance 的档位版，tier 显式指定）。</summary>
    static EquipInstance CreateShieldWeaponInstance(int heroLevel)
    {
        for (int i = 0; i < AdventureLogMileage.WeaponMilestones.Length; i++)
            if (AdventureLogMileage.WeaponMilestones[i].GrantKey == AdventureLogMileage.ShieldGrantKey)
                return AdventureLogMileage.CreateMilestoneInstance(AdventureLogMileage.WeaponMilestones[i], heroLevel,
                    SpecialWeapons.StaffTierOrange);
        Debug.LogError("[Licence] 钢骨盾里程碑条目缺失，B 档武器无法生成");
        return null;
    }

    /// <summary>猎手长弓实例（橙档；CreateBowBattleInstance 的档位版，tier 显式指定）。</summary>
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
