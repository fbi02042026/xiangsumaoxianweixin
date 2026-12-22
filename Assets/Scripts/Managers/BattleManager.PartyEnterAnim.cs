using UnityEngine;

/// <summary>
/// BattleManager 的「队伍进场动画时间模式」分片（2026-12-17 引导入场滑步修复）。
/// 唯一职责：CoPartyWalkInFromLeft 走场期间统一编排玩家 / 佣兵 / 宠物的 Animator 更新时间。
/// 背景：走场位移用 Time.unscaledDeltaTime 推进，走场期间临时切 UnscaledTime 对齐时间源，
/// 防止 timeScale 被压住时「人平移滑入、没有走路动作」；走场结束配对恢复。
/// 【2026-12-22】引导开场剧情已改到进场站定后才播，走场期 timeScale 不再被剧情压 0；
/// 该配对切换保持无副作用，留作时间源对齐保险，不删。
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
