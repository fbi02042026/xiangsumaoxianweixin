using System;
using UnityEngine;

/// <summary>
/// UnitAnimation 怪物动画控制器清洗与装配（2026-12-29 从 UnitAnimation.cs 纯位移拆出，内容原样未改）。
/// 识别 Monster controller、剥离根位移/空事件、时长查询。
/// </summary>
public partial class UnitAnimation
{
    static bool IsMonsterClipController(RuntimeAnimatorController ctrl)
    {
        if (ctrl == null) return false;
        if (ctrl.name == "Monster") return true;
        if (ctrl is AnimatorOverrideController over)
        {
            var baseCtrl = over.runtimeAnimatorController;
            return baseCtrl != null && baseCtrl.name == "Monster";
        }
        return false;
    }

    static RuntimeAnimatorController LoadMonsterClipController()
    {
        if (_monsterClipController == null)
            _monsterClipController = Resources.Load<RuntimeAnimatorController>("Prefabs/Monster/ani/Monster");
        return _monsterClipController;
    }

    /// <summary>拷贝 ani 片段并去掉空事件；z 钳制由 .anim 内烘焙的常 0 曲线 + LateUpdate 的 StabilizeMonsterBodyTransform 兜底。</summary>
    static RuntimeAnimatorController LoadSanitizedMonsterClipController()
    {
        if (_sanitizedMonsterClipController != null && _monsterSanitizeVersionApplied == MonsterSanitizeVersion)
            return _sanitizedMonsterClipController;

        _sanitizedMonsterClipController = null;
        var baseCtrl = LoadMonsterClipController();
        if (baseCtrl == null) return null;

        var over = new AnimatorOverrideController(baseCtrl);
        var clips = over.animationClips;
        for (int i = 0; i < clips.Length; i++)
        {
            var src = clips[i];
            if (src == null) continue;
            over[src.name] = SanitizeMonsterTransformClip(src);
        }
        _sanitizedMonsterClipController = over;
        _monsterSanitizeVersionApplied = MonsterSanitizeVersion;
        return _sanitizedMonsterClipController;
    }

    static AnimationClip SanitizeMonsterTransformClip(AnimationClip source)
    {
        if (source == null) return null;

        // 运行时 SetCurve 对非 Legacy 片段无效（只会刷报错）；z=0 已由 .anim 内烘焙曲线保证
        var clip = UnityEngine.Object.Instantiate(source);
        clip.name = source.name;
        StripEmptyAnimationEvents(clip);
        return clip;
    }

    void ConfigureMonsterClipAnimator(Animator animator)
    {
        if (animator == null) return;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var ctrl = LoadSanitizedMonsterClipController();
        if (ctrl != null)
            animator.runtimeAnimatorController = ctrl;
        SanitizeMonsterClipEvents(animator.runtimeAnimatorController);
        PlayMonsterClip("idle");
        StabilizeMonsterBodyTransform();
    }

    /// <summary>ani 片段里若留了空 AnimationEvent，Unity 会刷报错。</summary>
    static void SanitizeMonsterClipEvents(RuntimeAnimatorController ctrl)
    {
        if (ctrl == null) return;
        var clips = ctrl.animationClips;
        if (clips == null) return;
        for (int i = 0; i < clips.Length; i++)
            StripEmptyAnimationEvents(clips[i]);
    }

    static void StripEmptyAnimationEvents(AnimationClip clip)
    {
        if (clip == null) return;
        var evts = clip.events;
        if (evts == null || evts.Length == 0) return;
        int keep = 0;
        for (int i = 0; i < evts.Length; i++)
        {
            if (!string.IsNullOrEmpty(evts[i].functionName))
                keep++;
        }
        if (keep == evts.Length) return;
        if (keep == 0)
        {
            clip.events = System.Array.Empty<AnimationEvent>();
            return;
        }
        var filtered = new AnimationEvent[keep];
        int w = 0;
        for (int i = 0; i < evts.Length; i++)
        {
            if (!string.IsNullOrEmpty(evts[i].functionName))
                filtered[w++] = evts[i];
        }
        clip.events = filtered;
    }

    Transform GetMonsterBodyTransform()
    {
        if (_monsterBody != null) return _monsterBody;
        if (_sr != null)
        {
            _monsterBody = _sr.transform;
            return _monsterBody;
        }
        _monsterBody = transform.Find("Monsters");
        return _monsterBody;
    }

    /// <summary>
    /// ani 片段已按 scale=1 录制；仅修正 Visual 内 Monsters 贴图节点 z=0。
    /// 战斗位移在 MonsterBody 父级，互不干扰。
    /// </summary>
    public void StabilizeMonsterBodyTransform()
    {
        if (!_monsterClipMode) return;
        Transform body = GetMonsterBodyTransform();
        if (body == null) return;

        // 只钉 z，不覆盖 Animator 驱动的 scale/xy/rotation
        Vector3 lp = body.localPosition;
        if (Mathf.Abs(lp.z) > 0.0001f)
            body.localPosition = new Vector3(lp.x, lp.y, 0f);
    }

    void PlayMonsterClip(string stateName)
    {
        if (!_monsterClipMode || _animator == null || string.IsNullOrEmpty(stateName)) return;
        _animator.Play(stateName, 0, 0f);
    }

    float GetMonsterClipLength(string stateName, float fallback)
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return fallback;
        var clips = _animator.runtimeAnimatorController.animationClips;
        if (clips == null) return fallback;
        for (int i = 0; i < clips.Length; i++)
        {
            var c = clips[i];
            if (c != null && c.name == stateName)
                return Mathf.Max(0.05f, c.length);
        }
        return fallback;
    }
}
