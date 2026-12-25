using UnityEngine;

// 怪物单位 partial —— 2026-12-25 新增
// 职责：怪物小队战术 AI 的「单位侧」实现（协调器见 Combat/MonsterSquadAI.cs）：
//   01/02/04 外围徘徊 + 分离排斥 + 站距/侧翼；03/06 普攻前摇（快刀/重刀）与头顶预警；
//   07 情绪后撤（惊慌 / 残血）；05 喊话钩子；令牌/场次状态懒重置。
// 只对「正式战斗里的普通怪物」生效；引导局 / 精英 / Boss 全走原逻辑（CanEngage / IsSquadBattle 兜底）。
public partial class Monster
{
    // ===== 令牌 / 场次状态 =====
    internal bool SquadHasToken { get; private set; }
    internal int TacticsGen { get; private set; }

    internal void SquadSetToken(bool on) => SquadHasToken = on;

    // ===== 情绪后撤（07）=====
    float _panicUntil;
    float _selfRetreatUntil;
    float _selfRetreatCd;

    internal bool IsRetreating => Time.time < _panicUntil || Time.time < _selfRetreatUntil;

    // ===== 04 被普攻还手（临时还手窗口，不吃令牌位）=====
    float _revengeUntil;

    /// <summary>被普攻命中后的短时还手窗口内：CanEngage 放行，可正常走位/读条/出刀。</summary>
    internal bool SquadRevengeActive => Time.time < _revengeUntil;

    /// <summary>开启/刷新还手窗口（不缩短已有窗口）。</summary>
    internal void SquadGrantRevenge(float seconds)
    {
        float until = Time.time + seconds;
        if (_revengeUntil < until) _revengeUntil = until;
    }

    /// <summary>同伴阵亡惊慌：后撤一小段（不叠加刷新成超长）。</summary>
    internal void SquadBeginPanic(float seconds)
    {
        float until = Time.time + seconds;
        if (_panicUntil < until) _panicUntil = until;
        // 【2026-12-25】惊慌后撤即作废未结算的普攻前摇（否则会带着「!!」后撤、撤完凭空结算）
        CancelBasicAttackWindup();
    }

    // ===== 普攻前摇（03 装瞎延迟 / 06 快慢刀）=====
    float _windupUntil;
    UnitBase _windupTarget;
    float _windupHitMul = 1f;
    int _attackCounter;

    // 外围徘徊（05 喊话去重）
    float _hoverSince;
    bool _squadWaitSaid;

    /// <summary>换场次懒重置：池化怪跨场次复用时把前摇/令牌/情绪/喊话状态清干净（不依赖 Init 改动）。</summary>
    internal void EnsureTacticsGen()
    {
        if (TacticsGen != MonsterSquadAI.Generation) ResetTacticsState();
    }

    /// <summary>重置全部战术状态（回池 ResetForReuse 与换场次共用）。</summary>
    void ResetTacticsState()
    {
        CancelBasicAttackWindup();
        SquadHasToken = false;
        _attackCounter = 0;
        _panicUntil = 0f;
        _selfRetreatUntil = 0f;
        _selfRetreatCd = 0f;
        _revengeUntil = 0f;
        _hoverSince = 0f;
        _squadWaitSaid = false;
        TacticsGen = MonsterSquadAI.Generation;
    }

    // ============================================================
    // 07 情绪反应：惊慌 / 残血后撤（远离目标、保持面向目标，不转身）
    // ============================================================
    bool TryRunEmotionalRetreat(UnitBase tgt)
    {
        if (tgt == null || _isBossUnit || _eliteWave) return false;
        if (!MonsterSquadAI.IsSquadBattle()) return false;

        if (IsRetreating)
        {
            DriveRetreat(tgt);
            return true;
        }
        // 自身残血：后撤一次（带冷却），让玩家看到「怪也怕死」
        if (Time.time >= _selfRetreatCd && attr != null)
        {
            float maxHp = attr.GetAttr(AttrType.MaxHp);
            if (maxHp > 0f && currentHp / maxHp <= GameConfig.MONSTER_SQUAD_SELF_RETREAT_HP_RATIO)
            {
                // 【2026-12-25】残血后撤即作废未结算的普攻前摇（与惊慌同口径）
                CancelBasicAttackWindup();
                _selfRetreatUntil = Time.time + GameConfig.MONSTER_SQUAD_SELF_RETREAT_SEC;
                _selfRetreatCd = Time.time + GameConfig.MONSTER_SQUAD_SELF_RETREAT_CD;
                DriveRetreat(tgt);
                return true;
            }
        }
        return false;
    }

    void DriveRetreat(UnitBase tgt)
    {
        float away = GetCombatX(this) >= GetCombatX(tgt) ? 1f : -1f;
        // 【2026-12-25】逃跑移速加快 20%（0.9 × FLEE_SPEED_MUL = 1.08 × MoveSpeed）
        float spd = attr.GetAttr(AttrType.MoveSpeed) * 0.9f * GameConfig.MONSTER_SQUAD_FLEE_SPEED_MUL;
        if (rb != null) rb.velocity = new Vector2(away * spd, rb.velocity.y);
        FaceToward(tgt);
        if (unitAnim != null) unitAnim.SetMove(true, facingDir);
        ApplyLaneY(Time.deltaTime);
        // 【2026-12-25】撤退出屏即消失（防被一路推出战场/拖出镜头）
        TryVanishIfRetreatOffScreen();
    }

    /// <summary>
    /// 【2026-12-25】撤退/后退出屏 → 静默退场（不算击杀、不掉落、不触发喊话与惊慌）。
    /// 只对正式战斗（非引导）的普通怪生效；撤退路径只有 DriveRetreat（07 情绪后撤）与 RunSquadHover 的后退分支。
    /// 判定用实际相机可视半宽（cam.orthographicSize × aspect）+ 屏外余量：整只完全出屏才判，贴边/跟镜滞后不误杀。
    /// </summary>
    bool TryVanishIfRetreatOffScreen()
    {
        if (isDead || _isBossUnit || _eliteWave) return false;
        if (!MonsterSquadAI.IsSquadBattle()) return false;
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return false;
        float halfW = cam.orthographicSize * Mathf.Max(0.2f, cam.aspect);
        float cx = cam.transform.position.x;
        float margin = GameConfig.MONSTER_SQUAD_RETREAT_OFFSCREEN_MARGIN;
        float x = GetCombatX(this);
        if (x >= cx - halfW - margin && x <= cx + halfW + margin) return false;
        var bm = BattleManager.Instance;
        if (bm == null) return false;
        bm.DespawnMonsterSilently(this);
        return true;
    }

    // ============================================================
    // 01/02/04 外围徘徊：没拿到令牌的普通怪保持站距、互相推开、走侧翼
    // ============================================================
    void RunSquadHover(UnitBase tgt)
    {
        if (tgt == null) return;
        FaceToward(tgt);

        float tx = GetCombatX(tgt);
        float myX = GetCombatX(this);
        float standoff = GetEffectiveAttackRange() + GameConfig.MONSTER_SQUAD_HOVER_GAP;
        float dist = Mathf.Abs(myX - tx);
        float side = myX >= tx ? 1f : -1f;   // 待在自己这一侧（从右侧进场就在右侧外围）
        float spd = attr.GetAttr(AttrType.MoveSpeed) * GameConfig.MONSTER_SQUAD_HOVER_SPEED_MUL;

        float vx = 0f;
        bool moving = false;
        bool backingOff = false;
        if (dist < standoff - 0.05f)
        {
            // 太近：退到站距之外（保持面向目标倒退）；【2026-12-25】后退逃跑同样加快 20%
            vx = side * spd * GameConfig.MONSTER_SQUAD_FLEE_SPEED_MUL;
            moving = true;
            backingOff = true;
        }
        else if (dist > standoff + 0.5f)
        {
            vx = -side * spd;         // 太远：靠回站距
            moving = true;
        }
        if (rb != null) rb.velocity = new Vector2(vx, rb.velocity.y);

        // 01 分离排斥：X/Y 邻域内的怪互相把对方往反方向推，站成扇形而不是叠肉球
        float push = ComputeSquadSeparationLanePush(tgt);
        if (Mathf.Abs(push) > 0.002f)
        {
            float wantLane = BattleLaneBounds.ClampLaneOffset(LaneY + push);
            SetLaneY(Mathf.MoveTowards(LaneY, wantLane, spd * 0.9f * GameConfig.LANE_ALIGN_SPEED_MUL * Time.deltaTime));
        }

        if (unitAnim != null) unitAnim.SetMove(moving, facingDir);
        ApplyLaneY(Time.deltaTime);

        // 【2026-12-25】后退出了屏幕 → 静默消失（先于喊话，消失后不再调 TrySayWait）
        if (backingOff && TryVanishIfRetreatOffScreen()) return;

        // 05 假装交流：刚被挤到外围待命的怪偶尔喊一句（纯演出，不改任何走位/出手逻辑）
        if (!_squadWaitSaid)
        {
            if (_hoverSince <= 0f) _hoverSince = Time.time;
            else if (Time.time - _hoverSince > 1.1f)
            {
                if (MonsterSquadAI.TrySayWait(this))
                    _squadWaitSaid = true;
                else if (MonsterSquadAI.WaitSaid)
                    _squadWaitSaid = true;          // 别的怪已经喊过，本怪不再试
                else
                    _hoverSince = Time.time;        // 气泡忙/冷却中：隔 1.1s 再试
            }
        }
    }

    /// <summary>车道排斥推力（世界 Y 偏移量）：邻居越近推得越狠；同时不站在目标正后方（让近战令牌位与侧翼分开）。</summary>
    float ComputeSquadSeparationLanePush(UnitBase tgt)
    {
        float push = 0f;
        var bm = BattleManager.Instance;
        if (bm == null || bm.monsters == null) return 0f;
        float sepDx = GameConfig.MONSTER_SQUAD_SEP_DX;
        float sepDy = GameConfig.MONSTER_SQUAD_SEP_DY;
        float myX = GetCombatX(this);
        int myId = GetInstanceID();
        for (int i = 0; i < bm.monsters.Count; i++)
        {
            if (!(bm.monsters[i] is Monster o) || o == this || o.isDead) continue;
            if (o.IsEnteringMap) continue;
            float dx = Mathf.Abs(GetCombatX(o) - myX);
            if (dx > sepDx) continue;
            float dy = LaneY - o.LaneY;
            float ady = Mathf.Abs(dy);
            if (ady >= sepDy) continue;
            float w = (sepDy - ady) * (1f - dx / sepDx) * 0.9f;
            int tie = myId >= o.GetInstanceID() ? 1 : -1;
            float sign = ady < 0.01f ? tie : (dy > 0f ? 1f : -1f);
            push += sign * w;
        }
        if (tgt != null)
        {
            float dyT = LaneY - tgt.GetWorldLaneOffset();
            if (Mathf.Abs(dyT) < 0.26f)
            {
                int tie = myId >= tgt.GetInstanceID() ? 1 : -1;
                float sign = Mathf.Abs(dyT) < 0.01f ? tie : (dyT > 0f ? 1f : -1f);
                push += sign * (0.26f - Mathf.Abs(dyT));
            }
        }
        return Mathf.Clamp(push, -0.35f, 0.35f);
    }

    // ============================================================
    // 03 装瞎延迟 / 06 快慢刀：近战普攻先读条（头顶预警），到点才真正落刀
    // ============================================================
    /// <summary>是否由前摇接管本次普攻。false = 走旧逻辑立刻出手（远程 / 精英 / Boss / 引导局 / 总开关关）。</summary>
    bool TryStartBasicAttackWindup(UnitBase tgt, bool melee)
    {
        if (!melee || _isBossUnit || _eliteWave || tgt == null) return false;
        if (!MonsterSquadAI.IsSquadBattle()) return false;
        // 【2026-12-25】攒满槽的主动技能由 Monster.Attack 直接放：不进普攻前摇（否则头顶「!」提示普攻却放出技能）
        if (_canUseActiveSkill && _skillEnergy >= 0.99f && !string.IsNullOrEmpty(_skillId)) return false;

        _attackCounter++;
        int heavyEvery = GameConfig.MONSTER_SQUAD_HEAVY_EVERY;
        bool heavy = heavyEvery > 0 && (_attackCounter % heavyEvery) == 0;
        float dur = heavy ? GameConfig.MONSTER_SQUAD_HEAVY_WINDUP : GameConfig.MONSTER_SQUAD_FAST_WINDUP;
        _windupUntil = Time.time + dur;
        _windupTarget = tgt;
        _windupHitMul = heavy ? GameConfig.MONSTER_SQUAD_HEAVY_DAMAGE_MUL : 1f;

        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null) unitAnim.SetMove(false, facingDir);
        ShowWindupMark(heavy);
        if (heavy) MonsterSquadAI.TryCallout(this, "看刀！", 7f);
        return true;
    }

    /// <summary>前摇读条推进。返回 true = 本帧仍被前摇占用（站定不动）；到点结算后同样返回 true 接管本帧。</summary>
    bool TickBasicAttackWindup()
    {
        if (_windupUntil <= 0f) return false;
        if (isDead || IsStunned || _windupTarget == null || _windupTarget.isDead)
        {
            CancelBasicAttackWindup();
            return false;
        }
        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null) unitAnim.SetMove(false, facingDir);
        ApplyLaneY(Time.deltaTime);
        if (Time.time < _windupUntil) return true;

        UnitBase tgt = _windupTarget;
        _windupUntil = 0f;
        _windupTarget = null;
        HideWindupMark();
        // 到点仍在射程内且目标在战斗镜头内才落刀（与 UnitBase.Attack 的进距/视口双闸同口径，早退不会白扣冷却）
        if (tgt != null && !tgt.isDead && IsInBasicAttackRange(tgt) && GameConfig.IsInCombatViewport(tgt))
        {
            // 真正落刀（重刀伤害倍率经 GetBasicAttackDamageMul 传入 base.Attack）
            Attack(tgt);
            // 与 base.Attack 里 PlayAttack 的动画锁同源（GetAttackCooldown），不再额外 ×1.15 制造冷却/动画锁不一致
            attackCd = GetAttackCooldown();
            var affix = MonsterAffix.Get(this);
            if (affix != null) affix.NotifyAttackForKite();
        }
        else
        {
            // 落空：玩家读招走位躲开慢刀，给一个短收招硬直
            attackCd = 0.35f;
        }
        _windupHitMul = 1f;
        return true;
    }

    protected override float GetBasicAttackDamageMul()
    {
        return _windupHitMul > 0f ? _windupHitMul : 1f;
    }

    internal void CancelBasicAttackWindup()
    {
        _windupUntil = 0f;
        _windupTarget = null;
        _windupHitMul = 1f;
        HideWindupMark();
    }

    // ===== 头顶预警标记（复用词缀标签同款 TextMesh + 四向描边，挂 Body 防镜像反字）=====
    Transform _windupMarkRoot;
    TextMesh _windupMark;
    MeshRenderer _windupMarkRenderer;
    TextMesh[] _windupMarkOutlines;
    MeshRenderer[] _windupMarkOutlineRenderers;

    const int WindupMarkFontSize = 24;
    const float WindupMarkCharSize = 0.16f;
    const float WindupMarkTopPad = 0.78f;   // 压在词缀标签（+0.46）上方，互不遮挡

    void ShowWindupMark(bool heavy)
    {
        EnsureWindupMark();
        if (_windupMarkRoot == null) return;
        string text = heavy ? "!!" : "!";
        var font = GameFonts.GetChinese();
        if (font != null)
        {
            font.RequestCharactersInTexture(text, WindupMarkFontSize, FontStyle.Normal);
            _windupMark.font = font;
            if (_windupMarkRenderer != null && font.material != null)
                _windupMarkRenderer.sharedMaterial = font.material;
            if (_windupMarkOutlines != null)
            {
                for (int i = 0; i < _windupMarkOutlines.Length; i++)
                {
                    var o = _windupMarkOutlines[i];
                    if (o == null) continue;
                    o.font = font;
                    if (_windupMarkOutlineRenderers != null && i < _windupMarkOutlineRenderers.Length
                        && _windupMarkOutlineRenderers[i] != null && font.material != null)
                        _windupMarkOutlineRenderers[i].sharedMaterial = font.material;
                }
            }
        }
        _windupMark.text = text;
        _windupMark.color = heavy ? new Color(1f, 0.28f, 0.22f, 1f) : new Color(1f, 0.86f, 0.25f, 1f);
        if (_windupMarkOutlines != null)
        {
            for (int i = 0; i < _windupMarkOutlines.Length; i++)
                if (_windupMarkOutlines[i] != null) _windupMarkOutlines[i].text = text;
        }
        RefreshWindupMarkLayout();
        _windupMarkRoot.gameObject.SetActive(true);
    }

    void HideWindupMark()
    {
        if (_windupMarkRoot != null) _windupMarkRoot.gameObject.SetActive(false);
    }

    void EnsureWindupMark()
    {
        if (_windupMark != null && _windupMarkOutlines != null && _windupMarkOutlines.Length > 0) return;
        if (_windupMarkRoot != null) Destroy(_windupMarkRoot.gameObject);
        _windupMark = null;
        _windupMarkRenderer = null;
        _windupMarkOutlines = null;
        _windupMarkOutlineRenderers = null;

        _windupMarkRoot = new GameObject("WindupMark").transform;
        Transform labelParent = GetBodyTransform() != null ? GetBodyTransform() : transform;
        _windupMarkRoot.SetParent(labelParent, false);

        _windupMarkOutlines = new TextMesh[AffixOutlineDirs.Length];
        _windupMarkOutlineRenderers = new MeshRenderer[AffixOutlineDirs.Length];
        for (int i = 0; i < AffixOutlineDirs.Length; i++)
        {
            var oGo = new GameObject("Outline" + i, typeof(TextMesh));
            oGo.transform.SetParent(_windupMarkRoot, false);
            var o = oGo.GetComponent<TextMesh>();
            o.text = "!";
            o.fontSize = WindupMarkFontSize;
            o.anchor = TextAnchor.MiddleCenter;
            o.alignment = TextAlignment.Center;
            o.color = new Color(0f, 0f, 0f, 0.9f);
            o.richText = false;
            _windupMarkOutlines[i] = o;
            _windupMarkOutlineRenderers[i] = oGo.GetComponent<MeshRenderer>();
        }
        var fillGo = new GameObject("Fill", typeof(TextMesh));
        fillGo.transform.SetParent(_windupMarkRoot, false);
        _windupMark = fillGo.GetComponent<TextMesh>();
        _windupMark.text = "!";
        _windupMark.fontSize = WindupMarkFontSize;
        _windupMark.anchor = TextAnchor.MiddleCenter;
        _windupMark.alignment = TextAlignment.Center;
        _windupMark.color = Color.white;
        _windupMark.richText = false;
        _windupMarkRenderer = fillGo.GetComponent<MeshRenderer>();
    }

    void RefreshWindupMarkLayout()
    {
        if (_windupMarkRoot == null || _windupMark == null) return;
        Transform body = GetBodyTransform() != null ? GetBodyTransform() : transform;
        float labelY = 0.85f + WindupMarkTopPad;
        if (sr != null && sr.sprite != null)
        {
            var topLocal = body.InverseTransformPoint(sr.bounds.max);
            labelY = Mathf.Max(labelY, topLocal.y + 0.12f + WindupMarkTopPad);
        }
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(body.lossyScale.y));
        _windupMarkRoot.localPosition = new Vector3(0f, labelY / rootAbs, 0f);
        float fixX = body.lossyScale.x < 0f ? -1f : 1f;
        _windupMarkRoot.localScale = new Vector3(fixX, 1f, 1f);
        float charSize = WindupMarkCharSize / rootAbs;
        _windupMark.characterSize = charSize;
        if (_windupMarkRenderer != null)
        {
            _windupMarkRenderer.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            _windupMarkRenderer.sortingOrder = GameConfig.SORT_VFX + 34;
        }
        float outlineStep = charSize * 0.2f;
        if (_windupMarkOutlines == null) return;
        for (int i = 0; i < _windupMarkOutlines.Length; i++)
        {
            var o = _windupMarkOutlines[i];
            if (o == null) continue;
            o.characterSize = charSize;
            var dir = AffixOutlineDirs[i];
            o.transform.localPosition = new Vector3(dir.x * outlineStep, dir.y * outlineStep, 0.002f);
            if (_windupMarkOutlineRenderers != null && i < _windupMarkOutlineRenderers.Length
                && _windupMarkOutlineRenderers[i] != null)
            {
                _windupMarkOutlineRenderers[i].sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                _windupMarkOutlineRenderers[i].sortingOrder = GameConfig.SORT_VFX + 33;
            }
        }
    }
}
