using UnityEngine;

/// <summary>
/// 主角「自动 / 手动」总开关（2026-11-24 立；2026-12-13 默认手动；2026-12-24 主人拍板统一管理三件事）。
///
/// <para><b>勾选（自动）= 自动打怪 + 自动放技能 + 自动行走</b>（追怪 / 并道 / 清场推图）；
/// <b>不勾选（手动）= 摇杆控制方向走（不自动追怪、不自动推图走）+ 靠近敌人自动普攻 + 手动点技能放技能</b>。
/// 勾选自动时按住虚拟摇杆仍可手动干预移动，松手短停顿后恢复自动（跟以前一样）。</para>
///
/// <para>解锁门槛：<b>通关全局第 5 关</b>（<see cref="FeatureUnlock.AutoBattleOpen"/>）后勾选框才可点亮；
/// 引导局与第 5 关通关前恒手动、勾选框置灰。佣兵始终自动打怪、自动放技能，不受本开关影响。</para>
///
/// <para>UI 真源 = BattleUI 预制体 <c>SkillBar/自动</c>：外观是标准 Toggle 结构
/// （<c>AgreeToggle/Background</c> + <c>AgreeToggle/Checkmark</c>），但<b>没有 Toggle 组件</b>，
/// 点击层由 <see cref="BattleUI"/> 运行时补（同 WireSkillSlotClick 范式，不改成预制体）。
/// 勾选态的视觉 = <c>AgreeToggle/Checkmark</c> 的 SetActive。</para>
///
/// <para>🔴 唯一状态出口：其他文件禁止直读 PlayerPrefs 键，一律走 <see cref="IsManual"/>；
/// 行为判定（能不能自动打/放技能/走）一律走 <see cref="IsAutoEnabled(BattleManager)"/>。</para>
/// </summary>
public static class PlayerSkillCastMode
{
    // 【2026-12-13 主人拍板】默认改手动。键名加 _v2：老设备 PlayerPrefs 里存的是 0（自动），
    // 沿用旧键会让新默认值永远不生效 —— 改名相当于强制重置一次，所有人拉到手动。
    const string PrefsKey = "settings.player_skill_manual_v2";

    /// <summary>true = 手动（默认，取消勾选）；false = 已勾选自动。仅代表勾选框状态，能否生效请看 <see cref="IsAutoEnabled"/>。</summary>
    public static bool IsManual => PlayerPrefs.GetInt(PrefsKey, 1) == 1;

    public static void SetManual(bool manual)
    {
        PlayerPrefs.SetInt(PrefsKey, manual ? 1 : 0);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// 当前战斗里主角「自动」（自动打怪 + 自动放技能 + 自动行走）是否真正生效的唯一判定出口：
    /// 引导局恒 false；账号未通关全局第 5 关恒 false；其余看勾选框（<see cref="IsManual"/> 取反）。
    /// </summary>
    public static bool IsAutoEnabled(BattleManager bm = null)
    {
        if (bm == null) bm = BattleManager.InstanceQuiet;
        if (bm != null)
        {
            if (bm.IsTutorialRun) return false;
            if (bm.Rules != null && bm.Rules.Active) return false;
        }

        var save = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (!FeatureUnlock.AutoBattleOpen(save)) return false;

        return !IsManual;
    }

    /// <summary>清档复位：回到默认「手动」。由 <see cref="NewGameReset"/> 调用。</summary>
    public static void ResetToDefault()
    {
        PlayerPrefs.SetInt(PrefsKey, 1);
    }
}
