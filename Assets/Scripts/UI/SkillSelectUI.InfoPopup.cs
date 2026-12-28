using UnityEngine;

/// <summary>
/// 技能信息框（2026-12-28 主人拍板）：
/// 点击已解锁技能 → 弹「技能名 + 技能介绍 + 上阵/下阵 + 取消」。
/// 复用全项目默认弹窗（<see cref="StaminaConfirmPopup.ShowChoice"/>，与 SkillUnlockPopup 同一套皮），
/// 不另建弹窗 host / 美术。
/// </summary>
public partial class SkillSelectUI
{
    void OpenSkillInfoPopup(int slot, PlayerSkillDefs.Def def)
    {
        if (def == null) return;
        bool carried = CarriedSkills.IsCarried(def.id);
        StaminaConfirmPopup.ShowChoice(
            def.displayName,
            PlayerSkillDefs.FormatDetail(def),
            carried ? "下阵" : "上阵",
            "取消",
            onOk: () => ToggleCarryFromPopup(slot, def),
            onCancel: null,
            icon: BattleUI.LoadRunSkillIcon(def.id),
            titleColor: SkillRarityUtil.Tint(SkillDraftMeta.Rarity(def.id)));
    }

    /// <summary>
    /// 2026-12-28 主人拍板：未拥有（未解锁）技能也能点开技能信息框 —— 同样显示技能介绍，
    /// 但只有<b>一个</b>按钮（商店技能「购买」/ 其它解锁途径「解锁」），点空白关闭信息框；
    /// 点按钮才进原购买确认框（<see cref="SkillUnlockPopup"/>）。
    /// </summary>
    void OpenLockedSkillInfoPopup(PlayerSkillDefs.Def def)
    {
        if (def == null) return;

        string body = PlayerSkillDefs.FormatDetail(def);
        string hint = PlayerSkillDefs.FormatUnlockHint(def);
        if (!string.IsNullOrEmpty(hint)) body += "\n" + hint;

        bool shop = def.unlockSource == PlayerSkillDefs.UnlockSource.Shop;
        StaminaConfirmPopup.ShowNotice(
            def.displayName,
            body,
            shop ? "购买" : "解锁",
            onClose: () => SkillUnlockPopup.Show(def, () =>
            {
                RebuildSlotOrder();   // 解锁后要并入「已解锁段」并重排
                RefreshSlots();
                int slot = SlotOfAllIndex(PlayerSkillDefs.IndexOf(def.id));
                _selected = slot;
                Select(slot);
                onSkillSelected?.Invoke(slot);
            }),
            icon: BattleUI.LoadRunSkillIcon(def.id),
            titleColor: SkillRarityUtil.Tint(SkillDraftMeta.Rarity(def.id)));
    }

    /// <summary>技能信息框点「上阵 / 下阵」：切换 → toast → 存盘 → 主面板重刷 → 通知角色页。</summary>
    void ToggleCarryFromPopup(int slot, PlayerSkillDefs.Def def)
    {
        if (def == null) return;
        bool changed = CarriedSkills.TryToggle(def.id, out _, out string hint);
        if (!string.IsNullOrEmpty(hint))
            UIManager.Instance?.ShowToast(hint);
        else if (changed)
            UIManager.Instance?.ShowToast(CarriedSkills.IsCarried(def.id) ? "已上阵" : "已下阵");

        if (changed) SaveSystem.Instance?.Save();

        RefreshSlots();
        onSkillSelected?.Invoke(slot);
    }
}
