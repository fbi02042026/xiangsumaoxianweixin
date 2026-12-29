using System;
using UnityEngine;

/// <summary>
/// UnitAnimation 受击闪白协程 / 低血闪烁 / 重置（2026-12-29 从 UnitAnimation.cs 纯位移拆出，内容原样未改）。
/// </summary>
public partial class UnitAnimation
{
    static bool IsShadowRenderer(SpriteRenderer sr)
    {
        if (sr == null || sr.gameObject == null) return false;
        if (HeroWeaponRig.IsShieldRenderer(sr)) return false;
        string n = sr.gameObject.name;
        return n.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    System.Collections.IEnumerator ProcDamagedFlash()
    {
        int gen = ++_spumFlashGen;
        _hitFlashRunning = true;
        if (_sr == null)
        {
            if (gen == _spumFlashGen) _hitFlashRunning = false;
            yield break;
        }
        Color baseColor;
        if (_procBaseValid) baseColor = _procBaseColor;
        else { EnsureProcBase(); baseColor = _procBaseColor; }
        Color hitColor = new Color(1f, 0.3f, 0.3f, baseColor.a);
        _sr.color = hitColor;
        float dur = DamagedFlashFadeSeconds;
        float t = 0f;
        while (t < dur)
        {
            if (gen != _spumFlashGen || _isDead || _sr == null)
            {
                if (gen == _spumFlashGen) _hitFlashRunning = false;
                yield break;
            }
            t += Time.unscaledDeltaTime;
            _sr.color = Color.Lerp(hitColor, baseColor, Mathf.Clamp01(t / dur));
            yield return null;
        }
        if (gen == _spumFlashGen && _sr != null && !_isDead)
            _sr.color = baseColor;
        if (gen == _spumFlashGen) _hitFlashRunning = false;
    }

    /// <summary>
    /// 程序化单位的原始色基准：只在「非闪红」状态下采集一次，之后永远以它为还原目标。
    /// 若以当前色为基准，连续受击会把脏红采成基准 → 全身卡红不还原。
    /// </summary>
    void EnsureProcBase()
    {
        if (_procBaseValid || _sr == null) return;
        _procBaseColor = _sr.color;
        _procBaseValid = true;
    }

    /// <summary>
    /// 【2026-10-26 词缀怪】显式设置程序化闪白的还原基准色。
    /// 词缀怪染色后调这一口，防止受击闪白结束后按旧基准（白）还原、把染色洗掉。
    /// </summary>
    public void SetProcBaseColor(Color c)
    {
        _procBaseColor = c;
        _procBaseValid = true;
    }

    /// <summary>
    /// 强制清掉低血红 / 受击闪的残留染色。
    /// 剧情结算（牧师入队疗伤）等场合用：血量已回满，但染色可能因协程中断卡住。
    /// </summary>
    public void ForceClearTint()
    {
        _lowHpFlashOn = false;
        _spumFlashGen++;          // 让还在跑的闪白/闪红协程下次判断即退出
        _hitFlashRunning = false;
        RestoreSpumFlashFromBaseline();
        if (_sr != null)
        {
            EnsureProcBase();
            _sr.color = _procBaseColor;
        }
    }

    /// <summary>
    /// 关闭低血闪红并还原染色（2026-09-28 主人拍板：玩家不再身上闪红，改屏幕边缘闪红）。
    /// 不动受击白闪：HitFlashRunning / 协程一概不碰，白闪每帧重写颜色，这里还原不会打断它。
    /// </summary>
    public void CancelLowHpFlash()
    {
        if (!_lowHpFlashOn) return;
        _lowHpFlashOn = false;
        RestoreSpumFlashFromBaseline();
        if (_sr != null) { EnsureProcBase(); _sr.color = _procBaseColor; }
    }

    /// <summary>
    /// 低血脉冲红。受击白闪进行中让路；脱离低血时还原。
    /// </summary>
    public void TickLowHpFlash(float hpRatio, bool dead)
    {
        // 主人定死（2026-09-26）：只有血量 <= 20% 才闪红。任何改动前必须经主人确认。
        // 这里是“引导佣兵低血红闪”第 3 次复发的染色修复入口；以后改染色还原逻辑时不要顺手改这个数。
        bool want = !dead && hpRatio <= GameConfig.LOW_HP_WARN_RATIO + 0.0001f;
        if (!want)
        {
            if (_lowHpFlashOn)
            {
                _lowHpFlashOn = false;
                // 原先这里被 `!_hitFlashRunning` 挡住：一旦 _hitFlashRunning 因场景切换/
                // 协程被中断而卡在 true，低血红就永远退不掉（剧情打完引导佣兵一身红）。
                // 受击闪的协程每帧都会重写颜色，这里无条件还原不会打断它。
                RestoreSpumFlashFromBaseline();
                // 程序化单位：上面那句对无 SPUM 的单位是空操作，必须自己还原，否则低血红不退
                if (_sr != null) { EnsureProcBase(); _sr.color = _procBaseColor; }
            }
            return;
        }

        if (_hitFlashRunning || InDamagedRecovery())
            return;

        if (_spum != null)
        {
            if (_spumFlashBaseline == null || _spumFlashSrs == null || _spumFlashSrs.Length == 0)
                CacheSpumFlashRenderers();
            var srs = _spumFlashSrs;
            if (srs == null || _spumFlashBaseline == null) return;
            _lowHpFlashOn = true;
            float pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f));
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] == null || IsShadowRenderer(srs[i])) continue;
                var baseC = _spumFlashBaseline[i];
                var red = new Color(1f, 0.35f, 0.35f, baseC.a);
                srs[i].color = Color.Lerp(baseC, red, pulse);
            }
        }
        else if (_sr != null)
        {
            _lowHpFlashOn = true;
            EnsureProcBase();
            float pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f));
            var baseC = _procBaseColor;
            var red = new Color(1f, 0.35f, 0.35f, baseC.a);
            _sr.color = Color.Lerp(baseC, red, pulse);
        }
    }

    /// <summary>
    /// 重置到站立状态（复活/重置时调用）
    /// </summary>
    public void ResetToIdle()
    {
        _isDead = false;
        _isMoving = false;
        _attackAnimLock = 0;
        _hitAnimLock = 0f;
        _damagedRecoveryUntil = 0f;
        _procDeathTime = 0f;
        _procDeathCritKill = false;

        // 【2026-11-05 主人报「头部闪白不退」】复活/池化复用重置：上一世可能死在白闪里（协程随
        // 失活中断、部件停在白色），这里按基准拉回，并推进 gen 让任何残存白闪协程立刻退场。
        _spumFlashGen++;
        _hitFlashRunning = false;
        RestoreSpumFlashFromBaseline();

        // 程序化模式：恢复缩放、旋转、颜色
        if (_procMode && _sr != null)
        {
            _squashUntil = 0f;
            _sr.transform.localScale = _procBaseScale;
            _sr.transform.localRotation = Quaternion.identity;
            _sr.color = Color.white;
        }

        if (_spum != null && _spum.OverrideController != null)
        {
            try
            {
                _spum.PlayAnimation(PlayerState.IDLE, 0);
            }
            catch { }
        }
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                _animator.speed = 1f;
                PlayMonsterClip("idle");
            }
            else
            {
                _animator.SetBool("isDeath", false);
                _animator.SetBool("1_Move", false);
            }
        }
    }

    /// <summary>
    /// 安全设置Trigger（参数不存在时静默跳过）
    /// </summary>
    void SetTriggerSafe(string paramName)
    {
        if (_animator == null) return;
        foreach (var param in _animator.parameters)
        {
            if (param.name == paramName && param.type == AnimatorControllerParameterType.Trigger)
            {
                _animator.SetTrigger(paramName);
                return;
            }
        }
    }

    /// <summary>
    /// 设置攻击动画持续时间
    /// </summary>
    public void SetAttackDuration(float duration)
    {
        _attackAnimDuration = duration;
        _baseAttackDuration = duration;
    }

    public bool IsDead => _isDead;
    public bool IsMoving => _isMoving;
    public bool IsProcMode => _procMode || _monsterClipMode;
    public bool IsProceduralAnim => _procMode;
    public bool UsesFlipXFacing => _flipXFacing;
}
