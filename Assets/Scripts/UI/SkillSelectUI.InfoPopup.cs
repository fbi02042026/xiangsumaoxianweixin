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
    /// 【2026-12-28 主人拍板】未拥有（未解锁）技能也能点开技能信息框 ——
    /// 但<b>不用先点购买再弹确认框</b>：点格子直接进 <see cref="SkillUnlockPopup.Show"/>，
    /// 由它复用「获得技能」弹窗（huodejineng 同一张皮）一次显示技能介绍 + 获得途径行 +
    /// 居中购买按钮，点空白（Dim）关闭、无取消按钮。
    /// <para>非商店途径（章节 / 天赋 / 成就）没有购买语义：只显示途径文案、无按钮，点空白关闭。</para>
    /// </summary>
    void OpenLockedSkillInfoPopup(PlayerSkillDefs.Def def)
    {
        if (def == null) return;

        SkillUnlockPopup.Show(def, () =>
        {
            RebuildSlotOrder();   // 解锁后要并入「已解锁段」并重排
            RefreshSlots();
            int slot = SlotOfAllIndex(PlayerSkillDefs.IndexOf(def.id));
            _selected = slot;
            Select(slot);
            onSkillSelected?.Invoke(slot);
        });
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
