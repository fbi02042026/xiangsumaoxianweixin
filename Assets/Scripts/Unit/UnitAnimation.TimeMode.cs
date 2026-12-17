using UnityEngine;

/// <summary>
/// UnitAnimation 的「动画器更新时间模式」分片（2026-12-17 引导入场滑步修复）。
/// 职责单一：仅在队伍进场走场期间临时把 Animator 切到 UnscaledTime，
/// 与 CoPartyWalkInFromLeft 的 unscaled 位移时间源对齐；走场结束必须配对恢复。
/// 不碰任何动画参数与状态机，也不替代 SetMove/SetAttack 等播放接口。
/// </summary>
public partial class UnitAnimation
{
    AnimatorUpdateMode? _savedMainAnimatorMode;
    AnimatorUpdateMode? _savedSpumAnimatorMode;

    /// <summary>
    /// true=本单位动画器临时按真实时间更新（剧情把 Time.timeScale 压 0 时走路动画照常播）；
    /// false=精确恢复切换前的更新模式。重复 true 不会覆盖已保存的原值，false 幂等。
    /// 主 Animator 与 SPUM 的 _anim 通常是同一组件，引用相同时只保存/设置一次。
    /// </summary>
    public void SetAnimatorUnscaled(bool unscaled)
    {
        ApplyAnimatorMode(_animator, unscaled, ref _savedMainAnimatorMode);

        if (_spum != null && _spum._anim != null &&
            !ReferenceEquals(_spum._anim, _animator))
        {
            ApplyAnimatorMode(_spum._anim, unscaled, ref _savedSpumAnimatorMode);
        }
    }

    static void ApplyAnimatorMode(Animator animator, bool unscaled, ref AnimatorUpdateMode? savedMode)
    {
        if (animator == null) return;

        if (unscaled)
        {
            if (savedMode.HasValue) return;   // 已在覆盖中：保留最初的原值，避免把 UnscaledTime 当成原值存下
            savedMode = animator.updateMode;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
        else if (savedMode.HasValue)
        {
            animator.updateMode = savedMode.Value;
            savedMode = null;
        }
    }
}
