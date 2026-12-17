using UnityEngine;

/// <summary>
/// BattleManager 的「队伍进场动画时间模式」分片（2026-12-17 引导入场滑步修复）。
/// 唯一职责：CoPartyWalkInFromLeft 走场期间统一编排玩家 / 佣兵 / 宠物的 Animator 更新时间。
/// 背景：引导开场剧情被提前到进场前并行播放，StoryDirector 开播即把 Time.timeScale 压 0，
/// 而走场位移用 Time.unscaledDeltaTime 照常推进；Animator 默认 Normal 更新被冻结，
/// 表现为「人平移滑入、没有走路动作」。走场期间临时切 UnscaledTime 即可对齐时间源。
/// 与 SetPartyWalkAnim 遍历同一支队伍，只管 updateMode，不碰动画参数 / 位移 / 镜头。
/// </summary>
public partial class BattleManager
{
    /// <summary>
    /// true=玩家 / 佣兵 / 宠物的动画器临时切 UnscaledTime（走场开始时调）；
    /// false=配对恢复各动画器原更新模式（走场结束时调）。
    /// </summary>
    void SetPartyAnimatorUnscaled(bool unscaled)
    {
        SetUnitAnimatorUnscaled(hero, unscaled);

        // 宠物走路走 Pet 自己的 Animator 状态名（不经 UnitAnimation 参数），单独开口，与 SetPartyWalkAnim 同构。
        var pet = GetDeployedPet();
        if (pet != null) pet.SetAnimatorUnscaled(unscaled);

        var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        if (mercs == null) return;
        for (int i = 0; i < mercs.Count; i++)
            SetUnitAnimatorUnscaled(mercs[i], unscaled);
    }

    static void SetUnitAnimatorUnscaled(UnitBase unit, bool unscaled)
    {
        if (unit == null) return;
        var anim = unit.GetComponent<UnitAnimation>();
        if (anim != null) anim.SetAnimatorUnscaled(unscaled);
    }
}
