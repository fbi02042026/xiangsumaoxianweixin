using System.Collections.Generic;
using UnityEngine;

// 战斗编排器 partial —— 执照考核结算（2026-12-11 由 Settlement 链路拆出，职责单一：升档 + 回城）
// 【2027-01-01 主人「领取执照奖励一定要在考执照的界面领取」】结算不再当场发奖：
// 只记通过档位，奖励转为「待领取」，回执照弹窗点「领取奖励」时由 LicenceSystem.ClaimPendingRewards → LicenceRewards 发放。
public partial class BattleManager
{
    /// <summary>
    /// 执照考核结算（2026-12-11 主人拍板「执照改为挑战考官考出来」；2027-01-01 改为界面领奖）：
    /// ① LicenceSystem.Pass(档) 升档（只升不降，重复/跳档天然拦截）；
    /// ② 奖励不发 → 记「待领取」，toast 指路「回执照界面点领取奖励」；
    /// ③ 回城（照竞技场口径，不推进主线）。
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
            // 已过该档（重复结算防御）：不重复记档、直接回城
            Debug.Log($"[Licence] 档 {exam.Id} 已过（重复结算防御），直接回城");
            EndRunAndReturnToTown();
            return;
        }

        GuildHallUI.RefreshAllHudStatic();
        UIManager.Instance?.ShowToast($"{exam.Name}考核通过！回执照界面点「领取奖励」", true);
        EndRunAndReturnToTown();
    }

    /// <summary>
    /// 胜利面板的考核奖励格（结果界面展示用；发放真源在 LicenceRewards，此处只摆展示）。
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
            cells.Add(new SettlementRewardCell { label = LicenceRewards.MilestoneWeaponName(), count = 1, icon = null });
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
}
