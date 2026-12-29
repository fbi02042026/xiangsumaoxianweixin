using System;
using UnityEngine;

/// <summary>
/// UnitAnimation 攻击/技能/死亡/受击表现（2026-12-29 从 UnitAnimation.cs 纯位移拆出，内容原样未改）。
/// InterruptDamaged / PlayAttack / PlaySkillCast / PlayDeath / PlayDebuff / PlayDamaged / 白闪。
/// </summary>
public partial class UnitAnimation
{
    /// <summary>攻击出手时打断受击白闪、recovery 与 DAMAGED 动画（轮到攻击立即切攻击动作）。</summary>
    public void InterruptDamaged()
    {
        _damagedRecoveryUntil = 0f;
        // 直接清 0：攻击动画立刻接管，不触发 Update 里「受击锁自然结束 → 回 IDLE」的恢复
        _hitAnimLock = 0f;
        _spumFlashGen++;
        _hitFlashRunning = false;
        RestoreSpumFlashColors();
        FlushPendingSpumRecache();   // 白闪被攻击打断 = 已回基准色，补采换装挂起的基准（2026-11-05）
        if (!_isMoving)
            ApplyAnimatorSpeed(1f);
    }

    /// <summary>
    /// 播放攻击动画。传入武器套装可选中 SPUM 里的弓/法术专用挥击。
    /// speedMul>1 时加速播放并把动画锁同步压短（2026-10-10 引导演出用；默认 1 不改变任何现有行为）；
    /// forceRestart 允许在攻击锁内打断重播（SPUM 同状态重触发需先从其它态过一遍）。
    /// </summary>
    public void PlayAttack(AttackVfxKit kit = AttackVfxKit.MeleeSlash, bool isCritAmp = false, float lockCap = -1f,
        float speedMul = 1f, bool forceRestart = false)
    {
        if (_isDead) return;
        InterruptDamaged();
        if (_attackAnimLock > 0 && !forceRestart) return; // 动画锁定中
        _attackSpeedMul = Mathf.Max(1f, speedMul);
        float lockDur = _baseAttackDuration;
        // 攻速表间隔短于默认 0.5s 锁时，钳锁时长，否则游侠 0.5s 间隔会被动画锁吃掉
        if (lockCap > 0.05f)
            lockDur = Mathf.Clamp(Mathf.Min(_baseAttackDuration, lockCap), 0.18f, _baseAttackDuration);
        // 加速播放时锁同步压短：动画播完即解锁，不占后续节奏
        lockDur /= _attackSpeedMul;
        _attackAnimDuration = lockDur;
        _attackAnimLock = lockDur;
        _procAttackKit = kit;
        _procAmp = isCritAmp ? GameConfig.ALLY_MELEE_CRIT_AMP : 1f;
        _procLunge = 0f;

        // SPUM模式
        if (_spum != null && _spum.OverrideController != null)
        {
            ResyncWeaponBeforeSpumAttack();
            int atkIdx = ResolveSpumAttackIndex(kit);
            try
            {
                if (forceRestart)
                    ForcePlaySpum(PlayerState.ATTACK, atkIdx); // 锁内重播：先从其它态过一遍，强触发 ATTACK
                else
                    _spum.PlayAnimation(PlayerState.ATTACK, atkIdx);
            }
            catch { }
            ResyncWeaponBeforeSpumAttack();
            // 弓/法 clip 常长于默认 0.5s；锁对齐片段，避免末帧定格歪身
            float clipLen = GetSpumAttackClipLength(atkIdx, _baseAttackDuration);
            if (kit == AttackVfxKit.Bow || kit == AttackVfxKit.Orb)
                clipLen = Mathf.Max(clipLen, _baseAttackDuration * 1.35f);
            // 加速播放：锁跟片段一起压短
            clipLen /= _attackSpeedMul;
            _attackAnimDuration = clipLen;
            _attackAnimLock = clipLen;
        }
        // 原生Animator模式
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                PlayMonsterClip("attack");
                _attackAnimDuration = GetMonsterClipLength("attack", _baseAttackDuration) / _attackSpeedMul;
                _attackAnimLock = _attackAnimDuration;
            }
            else
            {
                SetTriggerSafe("2_Attack");
                SetTriggerSafe("Attack");
                SetTriggerSafe("attack");
            }
        }
        // 程序化模式：Update自动处理攻击拉伸
    }

    float GetSpumAttackClipLength(int attackIndex, float fallback)
    {
        var list = _spum != null ? _spum.ATTACK_List : null;
        if (list == null || attackIndex < 0 || attackIndex >= list.Count || list[attackIndex] == null)
            return Mathf.Max(0.2f, fallback);
        float len = list[attackIndex].length;
        return len > 0.05f ? len : Mathf.Max(0.2f, fallback);
    }

    [Header("技能动作（怪物放技能时的夸张程度）")]
    [Tooltip("放技能时的幅度倍率：1=和普攻一样")]
    public float procSkillAmp = 2.2f;
    [Tooltip("放技能时向前扑的距离（世界单位）")]
    public float procSkillLunge = 0.22f;
    [Tooltip("放技能的动作时长")]
    public float procSkillDuration = 0.6f;

    /// <summary>
    /// 释放技能的动作：比普攻幅度大一截，外加一个向前扑的位移。
    /// 位移只作用在精灵子节点上，不动根节点，免得和 AI 寻路打架。
    /// 技能必须能打断普攻动画锁，否则刚普攻完放技能会看不到动作。
    /// </summary>
    public void PlaySkillCast(AttackVfxKit kit = AttackVfxKit.MeleeSlash, float ampMul = 1f)
    {
        if (_isDead) return;

        // 技能出手同样要立即打断 DAMAGED（与普攻 PlayAttack 同口径）
        InterruptDamaged();

        _attackAnimDuration = Mathf.Max(0.2f, procSkillDuration);
        _attackAnimLock = _attackAnimDuration;
        _procAttackKit = kit;
        _procAmp = Mathf.Max(1f, procSkillAmp * Mathf.Max(0.1f, ampMul));
        // 远程施法原地不动更合理，近战才往前扑
        _procLunge = kit == AttackVfxKit.MeleeSlash ? procSkillLunge : procSkillLunge * 0.35f;

        if (_spum != null && _spum.OverrideController != null)
        {
            ResyncWeaponBeforeSpumAttack();
            try { _spum.PlayAnimation(PlayerState.ATTACK, ResolveSpumAttackIndex(kit)); }
            catch { }
            ResyncWeaponBeforeSpumAttack();
        }
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                PlayMonsterClip("attack");
                _attackAnimDuration = GetMonsterClipLength("attack", procSkillDuration);
                _attackAnimLock = _attackAnimDuration;
            }
            else
            {
                SetTriggerSafe("3_Skill");
                SetTriggerSafe("2_Attack");
                SetTriggerSafe("Attack");
            }
        }
    }

    // 套装 → ATTACK_List 下标，首次解析后缓存
    readonly System.Collections.Generic.Dictionary<AttackVfxKit, int> _spumAttackIndex
        = new System.Collections.Generic.Dictionary<AttackVfxKit, int>();

    /// <summary>
    /// 在 SPUM 的 ATTACK 片段里按名字挑对应武器的挥击。
    /// SPUM 命名形如 0_Attack_Bow / 1_Skill_Bow / 0_Attack_Magic / 0_Attack_Normal。
    /// </summary>
    int ResolveSpumAttackIndex(AttackVfxKit kit)
    {
        if (_spumAttackIndex.TryGetValue(kit, out int cached)) return cached;

        int index = 0;
        var list = _spum != null ? _spum.ATTACK_List : null;
        if (list != null && list.Count > 1)
        {
            string[] keys = KeywordsFor(kit);
            int fallback = -1;
            for (int i = 0; i < list.Count && index == 0; i++)
            {
                if (list[i] == null) continue;
                string n = list[i].name.ToLowerInvariant();
                for (int k = 0; k < keys.Length; k++)
                {
                    if (n.IndexOf(keys[k], System.StringComparison.Ordinal) < 0) continue;
                    // 优先普攻片段（Attack_），技能片段（Skill_）只作备选
                    if (n.IndexOf("skill", System.StringComparison.Ordinal) >= 0)
                    {
                        if (fallback < 0) fallback = i;
                    }
                    else
                    {
                        index = i;
                    }
                    break;
                }
            }
            if (index == 0 && fallback >= 0) index = fallback;
        }

        _spumAttackIndex[kit] = index;
        return index;
    }

    static string[] KeywordsFor(AttackVfxKit kit)
    {
        switch (kit)
        {
            case AttackVfxKit.Bow: return new[] { "bow", "arrow", "range" };
            case AttackVfxKit.Orb: return new[] { "magic", "staff", "wand", "cast" };
            default: return new[] { "normal", "sword", "melee" };
        }
    }

    /// <summary>
    /// 播放死亡动画（facingDir 用于程序化后倒方向）
    /// </summary>
    public void PlayDeath(int facingDir = 0, bool isCritKill = false)
    {
        _isDead = true;
        _isMoving = false;
        _hitAnimLock = 0f;
        _damagedRecoveryUntil = 0f;
        _procDeathTime = 0f;
        _procDeathCritKill = isCritKill;
        if (facingDir != 0) _lastFacingDir = facingDir;

        if (_spum != null && _spum.OverrideController != null)
        {
            try
            {
                _spum.PlayAnimation(PlayerState.DEATH, 0);
            }
            catch { }
        }
        else if (_animator != null)
        {
            if (_monsterClipMode)
            {
                PrepareMonsterClipDeathFacing(facingDir);
                PlayMonsterClip("dead");
            }
            else
            {
                _animator.SetBool("isDeath", true);
                _animator.SetBool("IsDead", true);
                SetTriggerSafe("Death");
                SetTriggerSafe("3_Death");
            }
        }
    }

    void PrepareMonsterClipDeathFacing(int facingDir)
    {
        if (_sr == null) return;
        _sr.flipX = false;
        Transform body = GetMonsterBodyTransform();
        if (body == null) return;
        // 朝向已在 Monster Visual 根节点镜像，此处保持 Monsters 子节点 scale 为正，避免死亡动画双重翻转
        float absX = Mathf.Max(0.001f, Mathf.Abs(body.localScale.x));
        body.localScale = new Vector3(absX, body.localScale.y, body.localScale.z);
    }

    public void SetFlipXFacing(bool on) => _flipXFacing = on;

    /// <summary>
    /// 播放眩晕/Debuff 动画（SPUM 的 DEBUFF）。
    /// </summary>
    public void PlayDebuff()
    {
        if (_isDead) return;
        if (_spum != null && _spum.OverrideController != null)
        {
            try
            {
                _spum.PlayAnimation(PlayerState.DEBUFF, 0);
            }
            catch { }
            if (_animator != null)
                _animator.SetBool("5_Debuff", true);
        }
        else if (_animator != null)
        {
            _animator.SetBool("5_Debuff", true);
            SetTriggerSafe("Debuff");
            SetTriggerSafe("5_Debuff");
        }
    }

    public void ClearDebuff()
    {
        if (_animator != null)
            _animator.SetBool("5_Debuff", false);
        if (_spum != null && _spum.OverrideController != null)
        {
            try { _spum.PlayAnimation(PlayerState.IDLE, 0); }
            catch { }
        }
    }

    /// <summary>
    /// 播放受伤。playHitAnim=false 时只闪白不播 DAMAGED 动画。
    /// DAMAGED 播放期间轮到攻击：PlayAttack/PlaySkillCast 会立即打断它改播攻击动画。
    /// </summary>
    public void PlayDamaged(bool playHitAnim = true)
    {
        if (_isDead) return;

        // 正在出手（攻击动画锁内）受击：只闪白，绝不反向打断攻击动画
        if (playHitAnim && _attackAnimLock > 0f)
            playHitAnim = false;

        // 播受击动画、或站立仅闪白：短硬直防滑步；走路仅闪白不锁移动
        bool lockRecovery = playHitAnim || !_isMoving;
        if (lockRecovery)
        {
            float recovery = DamagedFlashFadeSeconds / Mathf.Max(0.01f, GameConfig.DAMAGED_ANIM_SPEED);
            _damagedRecoveryUntil = Time.unscaledTime + recovery;
        }
        else
            _damagedRecoveryUntil = 0f;

        if (playHitAnim)
        {
            bool clipPlayed = false;
            float hitLen = HitAnimFallbackDuration;
            // SPUM模式（玩家、佣兵）
            if (_spum != null && _spum.OverrideController != null)
            {
                var damagedList = _spum.DAMAGED_List;
                try
                {
                    _spum.PlayAnimation(PlayerState.DAMAGED, 0);
                    clipPlayed = damagedList != null && damagedList.Count > 0 && damagedList[0] != null;
                    if (clipPlayed && damagedList[0].length > 0.05f)
                        hitLen = damagedList[0].length;
                }
                catch { clipPlayed = false; }
            }
            // 原生Animator模式（触发器对怪物片段控制器是安全空操作，保持旧行为照刷）
            else if (_animator != null)
            {
                SetTriggerSafe("Damaged");
                SetTriggerSafe("4_Damaged");
                SetTriggerSafe("Hit");
                // 怪物片段控制器没有 DAMAGED 状态：不武装受击动画锁，只保留旧的提速/闪白
                clipPlayed = !_monsterClipMode;
            }

            if (clipPlayed)
            {
                // 动画锁与受击速率（1.2 倍速）对齐：播完前不许 SetMove 切走，自然播完自动接回 IDLE/MOVE
                _hitAnimDuration = hitLen / Mathf.Max(0.01f, GameConfig.DAMAGED_ANIM_SPEED);
                _hitAnimLock = _hitAnimDuration;
            }
            ApplyAnimatorSpeed(GameConfig.DAMAGED_ANIM_SPEED);
        }

        // 程序化模式：受伤时短暂闪烁
        if (_procMode && _sr != null)
        {
            StartCoroutine(ProcDamagedFlash());
        }
        // SPUM/Hero：身体贴图白闪
        else if (_spum != null)
        {
            StartCoroutine(SpumDamagedFlash());
        }
    }

    public void RestoreSpumFlashColors()
    {
        if (_spum == null) return;
        // 禁止在此重采 baseline：白闪/脏色会被当成永久发色
        RestoreSpumFlashFromBaseline();
    }

    /// <summary>换装完成后重新采集 SPUM 基准色。</summary>
    public void RecacheSpumFlashBaseline()
    {
        if (_spum == null) return;
        // 【2026-11-05 主人报「头部闪白不退」】白闪进行中部件全是闪白色，此刻重采会把白写成
        // 永久基准（还原永远停在白）。挂起到白闪协程收尾 / 攻击打断 / 复用重置时再采。
        if (_hitFlashRunning) { _recachePending = true; return; }
        _recachePending = false;
        CacheSpumFlashRenderers();
    }

    /// <summary>白闪彻底收尾（gen 未被接管）后消费挂起的基准重采。</summary>
    void FlushPendingSpumRecache()
    {
        if (!_recachePending) return;
        _recachePending = false;
        CacheSpumFlashRenderers();
    }

    System.Collections.IEnumerator SpumDamagedFlash()
    {
        int gen = ++_spumFlashGen;
        _hitFlashRunning = true;
        // 闪白期间禁止把白闪采成基准，否则还原会永远停在白色
        if (_spumFlashBaseline == null || _spumFlashSrs == null || _spumFlashSrs.Length == 0)
            CacheSpumFlashRenderers();
        var srs = _spumFlashSrs;
        if (srs == null || srs.Length == 0 || _spumFlashBaseline == null)
        {
            if (gen == _spumFlashGen) _hitFlashRunning = false;
            yield break;
        }

        // 叠击：先回到基准再瞬间拉白，避免从半白继续错基准
        RestoreSpumFlashFromBaseline();

        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            if (IsShadowRenderer(srs[i])) continue;
            var c = _spumFlashBaseline[i];
            srs[i].color = new Color(1f, 1f, 1f, c.a);
        }

        float dur = DamagedFlashFadeSeconds;
        float t = 0f;
        while (t < dur)
        {
            if (gen != _spumFlashGen || _isDead)
            {
                if (gen == _spumFlashGen) _hitFlashRunning = false;
                yield break;
            }
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] == null) continue;
                if (IsShadowRenderer(srs[i])) continue;
                var baseC = _spumFlashBaseline[i];
                var white = new Color(1f, 1f, 1f, baseC.a);
                srs[i].color = Color.Lerp(white, baseC, u);
            }
            yield return null;
        }

        if (gen != _spumFlashGen || _isDead)
        {
            if (gen == _spumFlashGen) _hitFlashRunning = false;
            yield break;
        }
        RestoreSpumFlashFromBaseline();
        _hitFlashRunning = false;
        FlushPendingSpumRecache();
    }
}
