using System.Collections;
using System.Collections.Generic;   // 【2026-11-28】冲撞命中去重用 HashSet<UnitBase>
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// 怪物单位 partial —— 2026-10-17 由 Monster.cs 纯位移拆出（无逻辑改动）
// 职责：主动技能（充能/预警/精英跳跃/结算/弹道）、攻击风格（SwingStyle）、预警图元生成
public partial class Monster
{
    private string _skillId;
    private bool _canUseActiveSkill;
    private float _skillEnergy = 0f;
    private float _skillCooldown = 0f;
    /// <summary>【2026-11-16】精英 / Boss 下一次血量触发的血量比例：Init 置 1-STEP，每触发一次降一档。
    /// 血量跌破它 → 启动一次「攒槽」（不是立刻放招）；降到 0 以下自然停止，不会再触发。</summary>
    private float _nextSkillHpRatio = 1f;
    /// <summary>【2026-11-16】本次血量触发的攒槽进行中：true 时槽从 0 涨到 1（头顶进度条可见）、普攻停手。</summary>
    private bool _hpSkillCharging;
    // 【2026-11-16 主人「近战 boss 攒槽和红圈应该是同步的，不要攒槽完了还再来一遍红圈」】
    // 近战 Boss 攒槽期间就铺好的地面双圈（浅色范围圈 + 深色进度圈）：进度圈由 _skillEnergy 驱动、
    // 与头顶条同一个进度，槽满当帧直接拿这两个圈结算，不再补第二遍 4 秒红圈。
    // 远程 Boss / 精英不建（仍走原「攒完再红圈」链路），字段保持 null。
    GameObject _hpChargeDisc;
    GameObject _hpChargeProgress;
    Vector3 _hpChargeBaseScale = Vector3.one;
    Vector3 _hpChargeCenter;
    float _hpChargeRadius;
    /// <summary>【2026-11-26】临门一脚（最后 16% 染色 + 短震）每次预警只触发一次；建圈 / 收圈时清零。</summary>
    bool _telegraphTerminalFired;
    private MonsterAttackStyle _swingStyle = MonsterAttackStyle.Melee;
    /// <summary>
    /// 【2026-11-05 主人拍板「近战 boss 不要出现闪现」】Init 时表给的原始攻击风格（掷骰前），终身不变。
    /// 精英 / Boss 掷骰成魔法型会把 _attackStyle 强制改 Ranged，若按它判「远程专属」，表上是近战的
    /// Boss 也会遁走闪现。瞬移遁走只认 _baseAttackStyle：Melee 一律不闪现，Bow / Ranged 照旧。
    /// </summary>
    MonsterAttackStyle _baseAttackStyle = MonsterAttackStyle.Melee;
    bool _skillTelegraphing;

    // ===== 【2026-11-28】前期肉盾 Boss「石灵」专属直线冲撞（mon_charge）=====
    // 长条预警演出中：锁方向 → 长条从 0 涨到满 → 沿条冲刺 → 矩形走廊逐帧判定。
    // 与砸地共用 _skillEnergy（头顶条）+ 血量档触发 + AI 演出闸门，只把「双圈」换成「双条」。
    bool _bossCharging;
    GameObject _chargeLaneRange;   // 满长度铺底的浅红长条
    GameObject _chargeLaneFill;    // 条内从左端 0→满的深红填充
    Vector3 _chargeLaneStart;      // 预警瞬间锁定的走廊起点（Boss 当时位置）
    float _chargeLaneDir;          // ±1：预警瞬间锁定的 X 方向，冲刺中不再追踪
    float _chargeLaneHalfHeight;   // 走廊半高（判定与演出同位）
    Vector3 _chargeLaneBaseScale;  // 填充条满尺寸基准缩放

    /// <summary>当前主动技是否为「直线冲撞」（石灵专属）。</summary>
    bool IsChargeSkill => _skillId == SkillRegistry.MonsterChargeSkillId;

    /// <summary>【只读】主动技能演出进行中（红圈聚力 → 精英蓄力跳 → 落地砸地结算，finally 里才清）。
    /// 引导遗言靠它等精英落地再开口，避免气泡挂在半空、判死后尸体也悬空。</summary>
    public bool IsSkillPerforming => _skillTelegraphing;
    /// <summary>【只读】主动技能充能 0~1（Boss/精英头顶充能条的唯一数据源）。
    /// 放招后归零、冷却期间不涨；不在 UI 侧另算一份。2026-11-14 主人「只有 boss 和精英有」。</summary>
    public float SkillEnergy01 => Mathf.Clamp01(_skillEnergy);

    /// <summary>
    /// 【2026-11-16 主人拍板「不要一上来就走攒槽，血量触发 → 走 CD → 再等血量触发；攒槽期间停手、要有进度条」】
    /// 精英 / Boss 的技能上台分两步（普通小怪不走这里，仍是按时间攒槽）：
    /// ① 本方法每帧查血量档位：跌破 _nextSkillHpRatio 且 CD 已好 → 启动一次攒槽（槽归零、档位下移）；
    /// ② AdvanceHpSkillCharge 把槽按 0.28/s 涨到满，期间普攻停手（见 Monster.Attack），
    ///    满了由 Attack / 弹幕的既有闸门释放，放完清槽 + 走 _skillCooldown，再回到 ①。
    /// 入场走位 / 剧情冻场期间不启动也不涨槽（沿用 ShouldHoldSkillCharge 同一道闸）。
    /// </summary>
    void UpdateHpTriggeredSkill()
    {
        if (_hpSkillCharging) return;        // 正在攒，别重复启动
        // 【2026-11-16】Boss 二阶段切换自己就有一套 4 秒红圈：等它砸完再启动攒槽，
        // 否则两套圈会叠在地上同一个位置（玩家看到的就是「红圈来两遍」）。
        if (_bossPhaseShiftBusy) return;
        if (_skillCooldown > 0f) return;     // CD 中：等 CD 走完再看血量
        if (ShouldHoldSkillCharge(BattleManager.Instance, _eliteWave, _isBossUnit)) return;
        if (attr == null) return;
        float maxHp = attr.GetAttr(AttrType.MaxHp);
        if (maxHp < 1f) return;
        if (currentHp / maxHp > _nextSkillHpRatio) return;
        _hpSkillCharging = true;
        _skillEnergy = 0f;                   // 从头攒，头顶进度条从空开始涨
        _nextSkillHpRatio -= GameConfig.MONSTER_HP_SKILL_STEP;
        // 【2026-11-16】红圈不在这里铺：攒槽有两条来源（血量触发 / 按时间），统一交给 SyncSkillChargeBar
        // 「槽一涨就铺」，避免走另一条来源时不铺圈、条和圈又变成前后两遍。
    }

    /// <summary>
    /// 【2026-11-16】血量触发的攒槽推进：3 秒涨到满（主人 11-16「进度条时间改成 3 秒」）；
    /// 冻场 / 入场走位期间暂停（墙钟照走、条子不涨）。
    /// 攒满后本方法自然空转，等释放闸门把槽清掉、_hpSkillCharging 复位。
    /// </summary>
    void AdvanceHpSkillCharge(float dt)
    {
        if (!_hpSkillCharging || _skillEnergy >= 1f) return;
        if (ShouldHoldSkillCharge(BattleManager.Instance, _eliteWave, _isBossUnit)) return;
        // 【2026-12-12 主人拍板】Boss 读条 1.5 秒（与预警红圈同一个常量，条满＝圈满＝当帧砸）；精英仍 3 秒。
        float chargeSec = _isBossUnit ? GameConfig.TELEGRAPH_BOSS_SEC : 3f;
        _skillEnergy = Mathf.Min(1f, _skillEnergy + dt * (1f / chargeSec));
        float grow = Mathf.Clamp01(_skillEnergy);
        // 【2026-11-16】进度圈跟槽走（与头顶条同一个数）：圈涨满＝槽满＝当帧砸，一次预警只走一遍
        if (_hpChargeProgress != null)
        {
            _hpChargeProgress.transform.localScale =
                new Vector3(_hpChargeBaseScale.x * grow, _hpChargeBaseScale.y * grow, 1f);
        }
        // 【2026-11-28】冲撞长条：条内填充与头顶条同一个数，涨满＝当帧冲，只走一遍预警。
        if (_chargeLaneFill != null) SyncChargeLaneFill(grow);
        // 【2026-11-26 主人拍板「预警要读秒」】攒槽进最后窗口 → 双圈染醒目色 + 一次轻震。
        // 与头顶条同一进度数，不另算计时；染色只改 RGB，alpha 不动。
        if (IsChargeSkill)
            TryFireTelegraphTerminal(grow, _chargeLaneRange, _chargeLaneFill);
        else
            TryFireTelegraphTerminal(grow, _hpChargeDisc, _hpChargeProgress);
    }

    /// <summary>【2026-11-24】打断惩罚冷却：被打断后本次技能作废，且这段时间内不能重新攒槽（与放招冷却同量级）。</summary>
    const float SkillInterruptLockoutSec = 5f;

    /// <summary>
    /// 【2026-11-24】打断读条（只断「攒槽期」）：Boss / 精英的血量触发攒槽（_hpSkillCharging）、
    /// 普通小怪按时间攒的充能（_skillEnergy>0）都算。条满进入演出（_skillTelegraphing）后不再打断
    /// —— 落地伤害已结算，吞掉观感怪（主人拍板「只断攒槽期」）。
    /// 行为：清零能量、结束本次攒槽、收掉地面红圈、进 SkillInterruptLockoutSec 冷却作为惩罚（本次作废）。
    /// 头顶条由 SyncSkillChargeBar 每帧读 SkillEnergy01，能量归零会自动收起（同死亡/放招口径，不另写 UI）。
    /// 没在读条时返回 false、不进冷却，避免空放惩罚。
    /// 【2026-11-24 主人拍板】Boss 狂暴（_enraged，血量≤40%）后免疫打断——狂暴阶段读条不被打断，给 Boss 保底大招。
    /// </summary>
    public override bool TryInterruptCast()
    {
        if (isDead) return false;
        if (_enraged) return false;   // Boss 狂暴阶段免疫打断（2026-11-24 主人拍板）；精英/小怪 _enraged 恒 false，不受影响
        if (!_hpSkillCharging && _skillEnergy <= 0.001f) return false;   // 没在读条：不触发惩罚
        _hpSkillCharging = false;
        _skillEnergy = 0f;
        ClearHpChargeTelegraph();
        _skillCooldown = Mathf.Max(_skillCooldown, SkillInterruptLockoutSec);   // 打断惩罚：本次作废 + 冷却
        return true;
    }

    /// <summary>
    /// 【2026-11-16 主人「近战 boss 攒槽和红圈应该是同步的，不要攒槽完了还再来一遍红圈」】
    /// 近战 Boss 攒槽启动时就把双圈铺出去：圆心取当时主目标位置（与旧「预警开始锁圆心」同口径，
    /// 攒槽期跑出圈就是真躲开），进度圈交给 AdvanceHpSkillCharge 按槽驱动。
    /// 只有近战 Boss 建圈 —— 远程 Boss / 精英不建，保持原链路。
    /// </summary>
    void StartHpChargeTelegraph()
    {
        ClearHpChargeTelegraph();
        // 没技能（不放招）就别铺圈，否则槽满没人接、圈会常驻在地上
        if (!(_isBossUnit || _eliteWave) || !_canUseActiveSkill || string.IsNullOrEmpty(_skillId)) return;
        if (MonsterAttackStyleTable.IsRanged(_attackStyle)) return;
        // 【2026-11-28】石灵专属冲撞：攒槽期铺「长条预警」而不是红圈。
        // 方向在预警瞬间锁定（玩家当时在哪边就往哪边冲），之后玩家换道/绕后都能真躲。
        if (IsChargeSkill)
        {
            StartChargeLaneTelegraph();
            return;
        }
        Vector3 center = target != null
            ? new Vector3(target.transform.position.x, GROUND_Y + 0.02f, target.transform.position.z)
            : new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
        _hpChargeCenter = center;
        _hpChargeRadius = ResolveSkillRadius(SkillRegistry.Instance?.GetActiveSkill(_skillId));
        Color? telegraphTint = _isBossUnit && GetBossPhase() >= 2 ? GameConfig.TELEGRAPH_ENRAGED_COLOR : (Color?)null;
        _hpChargeBaseScale = CreateTelegraphPair(center, _hpChargeRadius,
            out _hpChargeDisc, out _hpChargeProgress, telegraphTint);
    }

    /// <summary>【2026-11-16】收掉攒槽预铺的双圈：死亡 / 对象池复用 / 转交给释放协程前统一走这里。</summary>
    void ClearHpChargeTelegraph()
    {
        if (_hpChargeDisc != null) { Destroy(_hpChargeDisc); _hpChargeDisc = null; }
        if (_hpChargeProgress != null) { Destroy(_hpChargeProgress); _hpChargeProgress = null; }
        ClearChargeLane();
        _hpChargeRadius = 0f;
        ResetTelegraphTerminal();
    }

    /// <summary>【2026-11-28】铺冲撞长条：起点 = Boss 当前位置，方向 = 预警瞬间玩家所在一侧。
    /// 两条叠在同一走廊上：浅色满长度底条 + 深红从左端 0 涨到满的填充条（由 AdvanceHpSkillCharge 驱动）。</summary>
    void StartChargeLaneTelegraph()
    {
        ClearChargeLane();
        float length = Mathf.Max(1f, GameConfig.BOSS_CHARGE_LENGTH);
        _chargeLaneHalfHeight = Mathf.Max(0.2f, GameConfig.BOSS_CHARGE_HALF_HEIGHT);
        // 起点用 Boss 自己（不是玩家），走廊从脚下往玩家方向铺出去；只认 X 左右，Y 走车道。
        Vector3 foot = new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
        _chargeLaneStart = foot;
        float dx = target != null ? target.transform.position.x - foot.x : 0f;
        _chargeLaneDir = Mathf.Abs(dx) < 0.05f ? GetVfxFacingDir() : Mathf.Sign(dx);
        if (Mathf.Abs(_chargeLaneDir) < 0.5f) _chargeLaneDir = 1f;
        Vector3 center = foot + Vector3.right * (_chargeLaneDir * length * 0.5f);
        float visualH = _chargeLaneHalfHeight * 2f;   // 世界高度 = 判定半高 ×2，演出与判定同位
        _chargeLaneBaseScale = new Vector3(length, visualH, 1f);

        Color? tint = _isBossUnit && GetBossPhase() >= 2 ? GameConfig.TELEGRAPH_ENRAGED_COLOR : (Color?)null;
        _chargeLaneRange = CreateChargeLaneBar("SkillChargeLaneRange", center,
            _chargeLaneBaseScale, GameConfig.CHARGE_LANE_RANGE_ALPHA, tint, false);
        // 填充条：初速 scale=0，由 AdvanceHpSkillCharge 同步 _skillEnergy；每帧把左端钉在 _chargeLaneStart。
        _chargeLaneFill = CreateChargeLaneBar("SkillChargeLaneFill", foot,
            Vector3.zero, GameConfig.CHARGE_LANE_PROGRESS_ALPHA, tint, true);
        ResetTelegraphTerminal();
    }

    /// <summary>1×1 世界尺寸白图专用（PPU=贴图宽），保证 scale.x 就是世界长度。</summary>
    static Sprite _chargeLaneSprite;
    static Sprite ChargeLaneWhite()
    {
        if (_chargeLaneSprite != null) return _chargeLaneSprite;
        var tex = Texture2D.whiteTexture;
        _chargeLaneSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), tex.width);
        return _chargeLaneSprite;
    }

    /// <summary>生成一条长条图元（代码生成白图，不新增美术资源）。isFill 决定层级：底条 11 / 填充 12。</summary>
    static GameObject CreateChargeLaneBar(string name, Vector3 pos, Vector3 scale, float alpha,
                                          Color? tint, bool isFill)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = ChargeLaneWhite();
        Color rgb = tint.HasValue ? tint.Value : new Color(0.9f, 0.07f, 0.06f, 1f);
        sr.color = new Color(rgb.r, rgb.g, rgb.b, alpha);
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_MAPROOT + (isFill ? 2 : 1);
        return go;
    }

    /// <summary>把填充条按进度 grow 铺出去：左端始终钉在 _chargeLaneStart，往锁定方向延伸。</summary>
    void SyncChargeLaneFill(float grow)
    {
        if (_chargeLaneFill == null) return;
        float len = Mathf.Max(0.001f, _chargeLaneBaseScale.x * Mathf.Clamp01(grow));
        _chargeLaneFill.transform.localScale = new Vector3(len, _chargeLaneBaseScale.y, 1f);
        _chargeLaneFill.transform.position = _chargeLaneStart
            + Vector3.right * (_chargeLaneDir * len * 0.5f);
    }

    /// <summary>收掉冲撞长条； Death / 转交协程 / 对象池复用统一走这里。</summary>
    void ClearChargeLane()
    {
        if (_chargeLaneRange != null) { Destroy(_chargeLaneRange); _chargeLaneRange = null; }
        if (_chargeLaneFill != null) { Destroy(_chargeLaneFill); _chargeLaneFill = null; }
    }

    /// <summary>
    /// 红圈半径唯一出口（原先散在 UseActiveSkill 内）：精英读表 aoeRadius 并夹上限，
    /// Boss 按自身不透明宽 × 2（2026-11-18 新口径）；二阶段再 ×1.3 —— 攒槽预铺圈与正式释放必须同一口径。
    /// </summary>
    float ResolveSkillRadius(SkillSystem.ActiveSkill skill)
    {
        float radius;
        if (_isBossUnit)
        {
            // 【2026-11-18 主人拍板】Boss 圈半径 = 不透明宽 × 2：按自身体型定圈，不再读表 aoeRadius、不再用 4.5 硬下限。
            radius = Mathf.Max(GetOpaqueFootprintHalfWidth() * GameConfig.TELEGRAPH_BOSS_RADIUS_MUL, 1.2f);
        }
        else
        {
            radius = skill != null && skill.aoeRadius > 0 ? skill.aoeRadius : 5f;
            radius = Mathf.Min(radius, GameConfig.TELEGRAPH_ELITE_RADIUS);   // 精英分支保持原样
        }
        // 【2026-11-25】二阶段范围倍率改读调参表真源（BOSS_PHASE2_RADIUS_MUL，1.5）；
        // 旧版把 1.3 写死在这里、注释却写「不再叠加」，表里怎么调都不生效 —— 本次接回单一出口。
        if (_isBossUnit && GetBossPhase() >= 2) radius *= GameConfig.BOSS_PHASE2_RADIUS_MUL;
        return radius;
    }

    /// <summary>
    /// 【2026-11-16 主人「进度条和红圈时间一致了，但 boss 还会卡一会才砸地」】
    /// 槽/圈满了就直接砸，不再等 AI 把 Boss 走到攻击距离里才调 Attack()：
    /// Attack 只在 Monster.AI 判定「够得着 + 攻击 CD 到 + 不在普攻动作锁」时才会被调用，
    /// 玩家一直跑的时候 Boss 会先追人、圈满还悬着不肯落 —— 看起来就是「卡一会才砸」。
    /// 只对「地上已经铺着攒槽红圈」的近战精英 / Boss 生效（远程与普通小怪 _hpChargeDisc 恒 null，走原链路）。
    /// 冻场 / 入场放行窗与 Attack 同闸：原地等，解冻才砸，不在对白里越权出手。
    /// </summary>
    void TryReleaseChargedSkill()
    {
        // 【2026-11-28】石灵冲撞铺的是长条不是圈：两种预铺都算「槽满当帧就放」，不能漏掉冲撞。
        if (_hpChargeDisc == null && _chargeLaneFill == null) return;   // 没铺圈/条（远程 / 普通小怪）：不接管
        if (_skillTelegraphing) return;                    // 已在演出中
        if (!_canUseActiveSkill || string.IsNullOrEmpty(_skillId)) return;
        if (BattleManager.Instance != null
            && (!BattleManager.Instance.UnitsCanAct || BattleManager.Instance.AllowMonsterMapEnter))
            return;
        var primary = target;
        _swingStyle = ResolveSwingStyle(primary);
        UseActiveSkill(primary);
        attackCd = GetAttackCooldown();
    }
    /// <summary>【2026-10-20 保险】演出协程冻场等待上限（真实秒）：连续冻结超过该时长视为冻场异常，
    /// 放弃本次技能演出并走 finally 清理标志，绝不让 _skillTelegraphing/_leaping 卡死成永久站桩。
    /// 正常对白冻场只有几秒，永不触发；正常路径行为零变化。</summary>
    const float SkillFrozenBailoutSec = 10f;
    /// <summary>【2026-11-18 看门狗】演出标志占用上限（游戏秒，timeScale=0 暂停/剧情/抽奖期间不计时）：Boss 预警 4s + 冻场保险上限 SkillFrozenBailoutSec(10s) + 余量，
    /// 正常演出绝不会到 18s；超时视为协程被强停（切场景/SetActive(false)/StopAllCoroutines），由 AIUpdate 统一自愈，不靠 finally。</summary>
    const float SKILL_BUSY_WATCHDOG_SEC = 18f;
    /// <summary>【2026-11-18 看门狗】最近一次任意演出标志置位的时刻（与 CareerSkillExecutor._chargeBusyUntil 同口径，用 Time.time；timeScale=0（暂停/剧情/抽奖）期间不计时，避免误清）；0=当前无占用。</summary>
    float _skillBusySince = 0f;
    /// <summary>【2026-10-20 保险】蓄力跳被冻场保险中断时置位：外层据此跳过砸地结算（防冻场中越权出伤害）。</summary>
    bool _leapAborted;
    /// <summary>【2026-10-17 主人拍板】精英蓄力跳滞空中：AI 提前返回时跳过归道（ApplyLaneY），
    /// 否则身体 Y 每帧被拉回 FootY、跳跃演出起不来。置位/复位只在 CoSkillTelegraphThenCast 内。</summary>
    bool _leaping;
    /// <summary>【2026-10-20 主人拍板】远程专属反应技「瞬移遁走」演出中：AI 提前返回（不追人、
    /// 不归道、不普攻），置位在触发判定、复位只在 CoMonsterBlinkAway 的 finally。</summary>
    bool _teleporting;
    /// <summary>瞬移冷却倒计时（秒），AIUpdate 每帧递减；触发时置满，放弃落点时清零允许下帧重试。</summary>
    float _blinkCd;
    // 【2026-10-20 主人拍板】远程精英/Boss 专属双弹幕技：扇形弹幕 / 追踪弹幕（各 20s 冷却）
    float _fanVolleyCd;
    float _homingBarrageCd;
    /// <summary>是否携带扇形弹幕：远程 Boss 恒带；远程精英随机二选一（2026-10-20 主人拍板，Init 里定）。</summary>
    bool _fanVolleyOwned;
    /// <summary>是否携带追踪弹幕：远程 Boss 恒带；远程精英只在与扇形二选一时才带。</summary>
    bool _homingBarrageOwned;
    /// <summary>扇形弹幕单发弹道缩放（比单体技能弹略小，5 发同屏不糊）。</summary>
    const float FanProjectileScale = 1.3f;
    static Sprite _circleSprite;
    static Sprite _ringSprite;
    const float SkillProjectileScale = 1.6f;
    // 2026-09-21：MONSTER_SKILL_PROJECTILE_SPEED_MUL 已迁 combat_tuning 表（运行时读），
    // 右值不再是编译期常量 → const 改 static readonly（仅此一处引用，行为不变）。
    static readonly float SkillProjectileSpeedMul = GameConfig.MONSTER_SKILL_PROJECTILE_SPEED_MUL;

    // ==================== 头顶技能充能条（2026-11-14 主人「只放精英和 boss 头顶，不要放别处」）====================
    // 只给 IsBossUnit / IsEliteWave 在怪头顶（世界空间、跟怪走）建条子；普通小怪连节点都不建，
    // 屏幕 BossBar 或其它 UI 一律不挂。挂点/缩放补偿照抄 Monster.AffixLabel 与 MonsterHealthBar 的现成口径，
    // 条子本体用系统自带 Texture2D.whiteTexture + 项目 EnsureChildBar 的 Filled Horizontal 做法，不造图、不改 prefab。
    static Sprite _chargeWhiteSprite;
    // 【2026-11-15】条子长度缩到原来的 2/3（只缩长边，厚度不变）。
    const float SKILL_CHARGE_BAR_LEN_MUL = 2f / 3f;

    /// <summary>
    /// 【2026-11-15 全局口径】精英/Boss 头顶充能条「出场从零攒、开打才亮」的唯一判据。
    /// hold 三件事：入场走位中（IsEnteringMap，所有玩法刷怪都走）、剧情前置暂停 / 对白冻场
    /// （UnitsCanAct=false）、入场放行窗（AllowMonsterMapEnter）。走到交战位且解冻后才开始攒。
    /// 普通小怪恒 false，攒槽节奏逐字不变。
    /// </summary>
    bool ShouldHoldSkillCharge(BattleManager bm, bool elite, bool boss)
        => (elite || boss)
        && (IsEnteringMap || (bm != null && (!bm.UnitsCanAct || bm.AllowMonsterMapEnter)));
    GameObject _chargeRoot;
    RectTransform _chargeRt;
    Image _chargeFill;
    float _chargeFlashT;
    bool _chargeHidden;
    bool _chargeSpent;
    const float SKILL_CHARGE_FLASH_SEC = 0.25f;
    static readonly Color SkillChargeColor = new Color(1f, 0.72f, 0.42f, 1f);

    static Sprite SkillChargeWhite()
    {
        if (_chargeWhiteSprite != null) return _chargeWhiteSprite;
        var tex = Texture2D.whiteTexture;   // 系统自带白图，不新增美术资源
        _chargeWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
        return _chargeWhiteSprite;
    }

    /// <summary>Init 末尾调用：只有精英 / Boss 头顶挂条子；对象池复用的普通小怪把旧节点收掉。</summary>
    void EnsureSkillChargeBar()
    {
        ClearHpChargeTelegraph();   // 【2026-11-16】对象池复用 / 重进关：上一轮的攒槽圈不许留到新关
        bool strong = _isBossUnit || _eliteWave;
        if (!strong || _chargeRoot != null)
        {
            if (strong) ApplyChargeBarWidth();   // 对象池复用换怪：按新体型重算宽度，不串上一只
            _chargeFlashT = 0f;
            _chargeSpent = false;
            SetSkillChargeVisual(false);
            return;
        }

        var body = GetBodyTransform();
        var go = new GameObject("SkillChargeBar", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(body, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        canvas.sortingOrder = GameConfig.SORT_VFX + 9;   // 与世界血条 +8 同层略高，避免被压
        var rt = go.GetComponent<RectTransform>();
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.anchoredPosition = Vector2.zero;
        var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(go.transform, false);
        var bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        var bg = bgGo.GetComponent<Image>();
        bg.sprite = SkillChargeWhite();
        bg.color = new Color(0.06f, 0.06f, 0.09f, 0.85f);
        bg.raycastTarget = false;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(bgGo.transform, false);
        var fRt = fillGo.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;
        var fill = fillGo.GetComponent<Image>();
        fill.sprite = SkillChargeWhite();                 // Filled 必须有 sprite，fillAmount 才生效
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;
        fill.color = SkillChargeColor;
        fill.raycastTarget = false;

        _chargeRoot = go;
        _chargeRt = rt;
        _chargeFill = fill;
        ApplyChargeBarWidth();
        _chargeFlashT = 0f;
        _chargeSpent = false;
        SetSkillChargeVisual(false);
    }

    /// <summary>条子宽度 = 单位头顶血条宽（现读派生，不写死尺寸），高度取其 10%。</summary>
    void ApplyChargeBarWidth()
    {
        if (_chargeRt == null) return;
        float w = Mathf.Max(0.16f, GetHpBarWorldWidth());
        // 【2026-11-15】长度缩到 2/3；高度仍按未缩短的 w 取 10%，厚度不变。
        _chargeRt.sizeDelta = new Vector2(w * SKILL_CHARGE_BAR_LEN_MUL, w * 0.10f);
    }

    void SetSkillChargeVisual(bool on)
    {
        if (_chargeRoot != null && _chargeRoot.activeSelf != on) _chargeRoot.SetActive(on);
        _chargeHidden = !on;
    }

    /// <summary>
    /// 每帧由 Monster.LateUpdate 驱动：头顶跟随 + 0→1 攒槽 → 满槽闪一下 → 整条消失 → 放招。
    /// 放招与充能清零仍走 UseActiveSkill 原链路，这里不触发；冷却期间保持隐藏，重新攒才亮起。
    /// </summary>
    void SyncSkillChargeBar()
    {
        if (isDead) ClearHpChargeTelegraph();   // 【2026-11-16】攒槽半路死掉：地面红圈一并收掉，不留常驻（放在早退之前）
        if (_chargeRoot == null || _chargeFill == null) return;
        if (isDead || !(_isBossUnit || _eliteWave))
        {
            if (!_chargeHidden) SetSkillChargeVisual(false);
            return;
        }

        var body = GetBodyTransform();
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(body.lossyScale.y));
        float fixX = body.lossyScale.x < 0f ? -1f : 1f;   // 防 Visual 镜像把条子翻反
        _chargeRt.localScale = new Vector3(fixX / rootAbs, 1f / rootAbs, 1f / rootAbs);
        GetFootprintBounds(out _, out _, out _, out float topY);
        _chargeRt.position = new Vector3(body.position.x, topY + 0.12f, body.position.z);

        float e = SkillEnergy01;
        // 【2026-12-19 主人报「开始剧情了精英不要再显示读条」】对白/遗言冻场（TalkBlock→UnitsCanAct=false）
        // 期间，攒槽停在半途 _skillEnergy>0，头顶条会一直挂着。这里按「冻场就收条」处理：
        // 不清零能量，解冻后能量还在则自然续显。
        // 只查 UnitsCanAct、不复用 ShouldHoldSkillCharge——后者含 IsEnteringMap / AllowMonsterMapEnter，
        // 而精英入场砸地那一段是临时解冻 + 仍在入场走位（UnitsCanAct=true），误用会把砸地蓄力条藏掉、
        // 破坏 12-15「红圈读秒→跳过来」演出。
        var bmCharge = BattleManager.Instance;
        if ((_eliteWave || _isBossUnit) && bmCharge != null && !bmCharge.UnitsCanAct)
        {
            if (!_chargeHidden) SetSkillChargeVisual(false);
            return;
        }
        // 【2026-11-16 主人「不要先走一遍进度条再走红圈」】近战精英/Boss：槽一开始涨就把地面红圈铺出去，
        // 进度圈由 AdvanceHpSkillCharge 按同一个 _skillEnergy 驱动 —— 条涨完＝圈涨满＝当帧砸，只走一遍。
        // 挂在这里而不是血量触发处：攒槽有两个来源（血量触发 / 按时间），这里两条都能覆盖。
        if (!MonsterAttackStyleTable.IsRanged(_attackStyle)
            && e > 0.001f && e < 0.999f && _hpChargeDisc == null && _chargeLaneFill == null)
            StartHpChargeTelegraph();
        if (_chargeFlashT > 0f)
        {
            _chargeFlashT -= Time.unscaledDeltaTime;
            _chargeFill.color = Color.Lerp(SkillChargeColor, Color.white,
                Mathf.Clamp01(_chargeFlashT / SKILL_CHARGE_FLASH_SEC));
            if (_chargeFlashT <= 0f) SetSkillChargeVisual(false);
            return;
        }
        if (e <= 0.001f)
        {
            _chargeSpent = false;                        // 放招清零 / 冷却中：本轮结束，等下一轮
            ClearHpChargeTelegraph();                    // 【2026-11-16】槽被清零却没走释放协程（被打断等）：圈一并收掉
            if (!_chargeHidden) SetSkillChargeVisual(false);
            return;
        }
        if (_chargeSpent) return;                        // 已满过槽、条子收起中，等放招清零
        if (e >= 0.999f)
        {
            _chargeSpent = true;
            _chargeFlashT = SKILL_CHARGE_FLASH_SEC;
            _chargeFill.fillAmount = 1f;
            _chargeFill.color = Color.white;
            if (_chargeHidden) SetSkillChargeVisual(true);
            return;
        }
        if (_chargeHidden) SetSkillChargeVisual(true);
        _chargeFill.color = SkillChargeColor;
        _chargeFill.fillAmount = e;
    }

    MonsterAttackStyle ResolveSwingStyle(UnitBase target)
    {
        // 【2026-10-19 主人拍板】Boss 只允许一种攻击方式：表上是远程就全程远程（贴脸也射），
        // 近战就全程近战 —— 不做「贴脸临时改挥砍」的兜底，杜绝又远程又近战的混用。
        return _attackStyle;
    }

    /// <summary>?????Boss ??????????</summary>
    /// <summary>?????????????Bow=???Ranged=????/summary>
    protected override AttackVfxKit GetAttackVfxKit()
    {
        if (!_isBossUnit)
            return MonsterAttackStyleTable.GetVfxKit(_attackStyle);
        return MonsterAttackStyleTable.GetVfxKit(_swingStyle);
    }

    /// <summary>
    /// 【2026-12-13 主人拍板】强制立刻施放一次主动技（引导局精英入场砸地用）。
    /// <para>只绕过「血量档 / CD」两道<b>入口闸</b>，数值与分流完全复用 <see cref="UseActiveSkill"/>：
    /// 远程精英照样瞬发弹道 —— 不动 2026-10-20「砸地与远程互斥」那条。</para>
    /// <para><b>不动 <c>_nextSkillHpRatio</c></b>：入场这一发不消耗血量档，80% 那一档仍会自己触发第二发
    ///（主人 2026-12-13 明确「放」，入场一发放完照旧保留血量触发那一发）。</para>
    /// <para>冻场期间<b>不能</b>调用：<c>CoSkillTelegraphThenCast</c> 的预警循环在 <c>UnitsCanAct=false</c> 时不推进，
    /// 会原地卡住（超过保险上限还会放弃本次技能）。调用方负责临时解冻。</para>
    /// </summary>
    public void ForceCastActiveSkillNow(UnitBase target, bool skipTelegraph = false, bool trackTargetOnLand = false)
    {
        if (this == null || isDead) return;
        // 正在攒槽 / 已经有一套技能演出在跑：不叠第二发
        if (_hpSkillCharging || _skillTelegraphing || _bossCharging) return;
        if (!_canUseActiveSkill || string.IsNullOrEmpty(_skillId))
        {
            Debug.LogWarning($"[Tutorial] 精英入场砸地跳过：主动技不可用（canUse={_canUseActiveSkill}, skillId={_skillId}）");
            return;
        }
        // 【2026-12-15 主人拍板】入场这一发要「红圈 → 跳过来」看得见：先收掉可能残留的攒槽圈，
        // 否则 CoSkillTelegraphThenCast 会把旧圈当「已预警完成」直接接管、跳过读秒又变瞬移。
        if (!skipTelegraph) ClearHpChargeTelegraph();
        UseActiveSkill(target != null ? target : Hero.Instance, skipTelegraph, trackTargetOnLand);
    }

    void UseActiveSkill(UnitBase primaryTarget, bool skipTelegraph = false, bool trackTargetOnLand = false)
    {
        _skillEnergy = 0f;
        _hpSkillCharging = false;   // 【2026-11-16】大招放完，本次血量触发的攒槽结束，回到「等下一次掉血」
        _skillCooldown = (_isBossUnit || _eliteWave) ? 2.5f + 3f : 5f;
        // Attack() 已 ResolveSwingStyle；此处复用（Boss _swingStyle = 表 style，全程一种攻击方式）

        var skill = SkillRegistry.Instance?.GetActiveSkill(_skillId);
        float mult = skill != null ? skill.damageMultiplier : 2.2f;
        float extra = skill != null ? skill.baseDamage : 0f;
        float tier = _isBossUnit ? GameConfig.BOSS_SKILL_DAMAGE_MUL
                     : _eliteWave ? 1f
                     : GameConfig.MONSTER_NORMAL_SKILL_DAMAGE_MUL;
        float damage = (GetMainAttackStat() * mult + extra) * tier;
        // 【2026-11-09 主人拍板】红圈分类：精英小一点 / Boss 大一点；精英 3 秒、Boss 4 秒。
        // 表里的 aoeRadius 仍作基准，只按分类夹上下限，不另起一套数值。
        // 【2026-11-16】半径口径收进 ResolveSkillRadius（攒槽预铺圈与这里必须同值）。
        float radius = ResolveSkillRadius(skill);
        float telegraph = _isBossUnit ? GameConfig.TELEGRAPH_BOSS_SEC : GameConfig.TELEGRAPH_ELITE_SEC;

        if (_isBossUnit && GetBossPhase() >= 2)
            damage *= GameConfig.BOSS_PHASE2_DAMAGE_MUL;

        AttackVfxKit kit = MonsterAttackStyleTable.GetVfxKit(_isBossUnit ? _swingStyle : _attackStyle);

        if (_isBossUnit)
        {
            var skillCfg = SkillRegistry.Instance?.Get(_skillId);
            if (skillCfg != null && skillCfg.attackKit != AttackVfxKit.None)
                kit = skillCfg.attackKit;
            // 【2026-10-20 主人拍板「砸地与远程互斥」】Boss 技能形态必须与攻击风格同边：
            // 近战 Boss 的砸地绝不放远程弹道 —— 表配 Bow/Orb 也不采用，回退近战刀光；
            // 远程 Boss 全程弹道（本就不跳不砸地）。治疗套与互斥无关，不纠偏。
            bool styleRanged = MonsterAttackStyleTable.IsRanged(_swingStyle);
            if (kit != AttackVfxKit.Heal && SkillNaming.IsRangedKit(kit) != styleRanged)
                kit = MonsterAttackStyleTable.GetVfxKit(_swingStyle);
        }

        // 精英 / Boss 分流【2026-10-20 主人拍板「砸地与远程互斥」补全】：红圈砸地预警是近战专属演出
        // —— 远程风格不走红圈蓄力（主人报：远程怪也出红圈、原地站桩 2~3 秒像在攒槽，观感混乱），
        //     直接瞬发弹道（与普通远程怪同一条瞬发链路，弹道飞行本身就是反应窗口）；
        // 近战保持「红圈预警 → 蓄力压扁/跳砸 → 砸地结算」不变。
        // 【2026-11-14 主人「远程怪蓄力不要也走红圈，红圈是砸地专属的，远程 cd 好了直接释放」】
        // 远程判定改用最终风格真源 _attackStyle（含魔法型强制 Ranged），不再用 _swingStyle 的表风格快照：
        // 后者是 Init / Attack 时才同步的中间量，判「远程」应以最终风格为准（与弹幕技、索敌同口径）。
        // 【2026-11-28】石灵冲撞：攒槽期已铺长条，槽满直接沿条冲刺，不再进红圈/跳砸协程。
        // 长条理论上必已铺好（TryReleaseChargedSkill 就认它）；这里只做防御性补铺，保证石灵永远不出砸地。
        if (IsChargeSkill)
        {
            if (_chargeLaneFill == null) StartChargeLaneTelegraph();
            StartCoroutine(CoBossChargeDash(damage));
            return;
        }
        if ((_isBossUnit || _eliteWave) && !MonsterAttackStyleTable.IsRanged(_attackStyle))
        {
            StartCoroutine(CoSkillTelegraphThenCast(primaryTarget, damage, radius, kit, telegraph, skipTelegraph, trackTargetOnLand));
            return;
        }

        ExecuteActiveSkillNow(primaryTarget, damage, radius, kit);
    }

    /// <summary>
    /// 【2026-11-28】石灵专属「直线冲撞」冲刺段：槽满当帧起跑，沿预警瞬间锁定的长条冲到头。
    /// <para>判定＝矩形走廊（X 在已冲过的区间、Y 在长条半高内），逐个命中一次，走 TakeDamage（自带击退）+ ApplyStun。</para>
    /// <para>冻场 / 死亡 / 剧情打断一律在 finally 里收干净，绝不让 _bossCharging 卡死成站桩。</para>
    /// </summary>
    IEnumerator CoBossChargeDash(float damage)
    {
        _bossCharging = true;
        _skillTelegraphing = true;
        _skillBusySince = Time.time;
        // 长条从攒槽协程转交给本协程：先摘引用，finally 统一销毁，避免两条路径各 Destroy 一次。
        GameObject laneRange = _chargeLaneRange;
        GameObject laneFill = _chargeLaneFill;
        _chargeLaneRange = null;
        _chargeLaneFill = null;
        Vector3 start = _chargeLaneStart;
        float dir = Mathf.Abs(_chargeLaneDir) < 0.5f ? 1f : _chargeLaneDir;
        float length = Mathf.Max(1f, _chargeLaneBaseScale.x);
        float halfH = Mathf.Max(0.2f, _chargeLaneHalfHeight);
        Vector3 end = start + Vector3.right * (dir * length);
        float speed = Mathf.Max(0.1f,
            (attr != null ? attr.GetAttr(AttrType.MoveSpeed) : GameConfig.BASE_MOVE_SPEED)
            * GameConfig.BOSS_CHARGE_SPEED_MUL);
        var hit = new HashSet<UnitBase>();
        int faceDir = dir >= 0f ? 1 : -1;
        facingDir = faceDir;
        ApplyFacing(faceDir);
        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null) unitAnim.SetMove(false, facingDir);
        CombatJuice.Shake(GameConfig.BOSS_SKILL_RELEASE_SHAKE_AMP, GameConfig.BOSS_SKILL_RELEASE_SHAKE_DUR);

        try
        {
            float t = 0f;
            float dur = Mathf.Max(0.05f, length / speed);
            while (t < dur)
            {
                if (isDead || this == null || !gameObject.activeInHierarchy) yield break;
                // 冻场（剧情 / 对白 / 抽奖）：不推进、不越权出伤害，解冻才继续。
                if (BattleManager.Instance != null && !BattleManager.Instance.UnitsCanAct)
                {
                    yield return null;
                    continue;
                }
                t += Time.deltaTime;
                Vector3 next = Vector3.Lerp(start, end, Mathf.Clamp01(t / dur));
                GameConfig.SetWorldPosition(transform, next);
                ApplyChargeHits(next, halfH, faceDir, damage, hit);
                yield return null;
            }
            if (!isDead && gameObject.activeInHierarchy)
                ApplyChargeHits(end, halfH, faceDir, damage, hit);
        }
        finally
        {
            if (laneRange != null) Destroy(laneRange);
            if (laneFill != null) Destroy(laneFill);
            _bossCharging = false;
            _skillTelegraphing = false;
            if (!_leaping && !_teleporting && !_bossPhaseShiftBusy)
                _skillBusySince = 0f;
        }
    }

    /// <summary>冲撞逐帧命中：矩形走廊（X 已冲过区间 + Y 在半高内）；每人只中一次。</summary>
    void ApplyChargeHits(Vector3 cursor, float halfH, int faceDir, float damage, HashSet<UnitBase> hit)
    {
        if (this == null || isDead || !gameObject.activeInHierarchy) return;
        var allies = BattleManager.Instance?.allyUnits;
        if (allies == null || allies.Count == 0) return;
        float minX = Mathf.Min(_chargeLaneStart.x, cursor.x) - 0.35f;
        float maxX = Mathf.Max(_chargeLaneStart.x, cursor.x) + 0.35f;
        float laneY = _chargeLaneStart.y;
        for (int i = 0; i < allies.Count; i++)
        {
            var u = allies[i];
            if (u == null || u.isDead || hit.Contains(u)) continue;
            Vector3 p = u.transform.position;
            if (p.x < minX || p.x > maxX) continue;
            if (Mathf.Abs(p.y - laneY) > halfH) continue;   // 上下换道 = 真躲开
            hit.Add(u);
            bool crit = attr != null && Random.value < attr.GetAttr(AttrType.CritRate);
            float dmg = crit ? damage * DamageFormula.CritMultiplier(attr) : damage;
            // TakeDamage 内置击退（精英/Boss 打我方 → KNOCKBACK_ALLY），冲撞不用另写位移。
            u.TakeDamage(dmg, crit, false, true, faceDir, this);
            // 【2026-11-28】眩晕走统一出口（SPUM DEBUFF 动画 + 停 AI + 头顶 xuanyun 转圈星星）。
            if (!u.isDead) u.ApplyStun(GameConfig.BOSS_CHARGE_STUN_SEC);
        }
    }

    IEnumerator CoSkillTelegraphThenCast(UnitBase primaryTarget, float damage, float radius, AttackVfxKit kit, float telegraphSec, bool skipTelegraph = false, bool trackTargetOnLand = false)
    {
        // 【保险 2026-11-14】红圈是近战砸地专属：任何调用路径都不许远程进本协程蓄力读条，
        // 直接走瞬发弹道（与 UseActiveSkill 的远程分流同一出口），保证「远程 cd 好了直接释放」。
        if (MonsterAttackStyleTable.IsRanged(_attackStyle))
        {
            ExecuteActiveSkillNow(primaryTarget, damage, radius, kit);
            yield break;
        }
        _skillTelegraphing = true;
        _skillBusySince = Time.time;
        // 【2026-10-17 主人拍板】只有精英加「蓄力压扁 → 高跳快落」演出；Boss 节奏一律不动。
        // 【2026-10-20 主人拍板「砸地与远程互斥」】本协程只接待近战：远程精英/Boss 在 UseActiveSkill
        // 分流瞬发弹道、根本不进来。近战精英蓄力跳，落地直接砸地近战结算（kit 同为近战刀光，
        // 绝不出弹道）—— 修复引导精英「跳到最高下落还放远程、落点拖沓」。
        bool eliteLeap = _eliteWave && !_isBossUnit && !MonsterAttackStyleTable.IsRanged(_attackStyle);
        Vector3 center = primaryTarget != null
            ? new Vector3(primaryTarget.transform.position.x, GROUND_Y + 0.02f, primaryTarget.transform.position.z)
            : new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);

        // 【2026-11-16 主人「近战 boss 攒槽和红圈应该是同步的，不要攒槽完了还再来一遍红圈」】
        // 近战 Boss 攒槽期间已经把双圈铺出去了（StartHpChargeTelegraph）：这里直接接管那两个圈，
        // 圆心 / 半径用攒槽起点锁定的值，跳过下面整段等待 —— 槽满当帧就砸，整场预警只走一遍。
        bool preCharged = _hpChargeDisc != null || _hpChargeProgress != null;
        GameObject disc = null;
        GameObject progressDisc = null;
        Vector3 baseScale = Vector3.one;
        if (preCharged)
        {
            disc = _hpChargeDisc;
            progressDisc = _hpChargeProgress;
            baseScale = _hpChargeBaseScale;
            if (_hpChargeRadius > 0.01f) radius = _hpChargeRadius;
            center = _hpChargeCenter;
            _hpChargeDisc = null;      // 交给本协程 finally 统一销毁，避免两条路径各 Destroy 一次
            _hpChargeProgress = null;
        }
        else if (!skipTelegraph)
        {
            // 【2026-10-19 主人拍板「圆心锁定+统一红圈」】精英/Boss 预警一律画目标点红圈（取消脚下扇形）：
            // 伤害圆心 = 本红圈位置，预警期跑出圈即真躲开 —— 演出与判定同位（修复「躲了照样挨打」）。
            // 【2026-11-09 主人拍板】双圈：浅色范围圈第一秒就亮（完整范围），
            // 深色进度圈从中心缩放 0 线性放大到跟范围一样大，用时＝预警时长。
            Color? telegraphTint = _isBossUnit && GetBossPhase() >= 2 ? GameConfig.TELEGRAPH_ENRAGED_COLOR : (Color?)null;
            baseScale = CreateTelegraphPair(center, radius, out disc, out progressDisc, telegraphTint);
            ResetTelegraphTerminal();   // 新一轮协程预警，临门一脚标志从头计
        }
        // 【2026-10-16】冻场（UnitsCanAct=false）期间不计时，红圈原地等，解冻才继续；砸下瞬间出波纹扩散。
        // 蓄力底账：身体缩放（精英 ×2.0 根缩放含在内）与玩家影子 —— 任何退出路径都在 finally 里还原
        Vector3 bodyScale0 = MoveRoot.localScale;
        Transform shadowRoot = Hero.Instance != null ? Hero.Instance.transform : null;
        if (eliteLeap)
        {
            // 蓄力开始：玩家影子 alpha ×0.8（主人原话「玩家的shadow透明降20%」，落地还原）
            UnitShadowAlpha.SetPlayerShadowDim(shadowRoot);
        }
        float t = 0f;
        float warn = Mathf.Max(0.5f, telegraphSec);
        float frozenReal = 0f;   // 【保险】连续冻场真实时间累计
        try
        {
            // 攒槽已同步铺圈：本次不进等待段（槽满当帧直接砸），红圈不再补第二遍
            while (!skipTelegraph && !preCharged
                   && (t < warn || (BattleManager.Instance != null && !BattleManager.Instance.UnitsCanAct)))
            {
                if (isDead || this == null) yield break;   // 收尾统一走 finally
                // 冻场不倒数（红圈原地等待），解冻才继续计时
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    frozenReal = 0f;
                }
                else
                {
                    // 【保险】冻场超上限：放弃本次技能（走 finally 销毁红圈、还原标志），不砸地不越权
                    frozenReal += Time.unscaledDeltaTime;
                    if (frozenReal >= SkillFrozenBailoutSec)
                    {
                        Debug.LogWarning($"[Monster.Skills] 冻场超 {SkillFrozenBailoutSec}s，预警协程保险中断（放弃本次技能）");
                        yield break;
                    }
                }
                // 【2026-11-09 主人拍板】深色进度圈：从中心缩放 0 放大到与范围圈一样大，
                // 用时＝预警时长；冻场时 t 不推进，圈也停在原地。
                if (progressDisc != null)
                {
                    float grow = Mathf.Clamp01(t / warn);
                    progressDisc.transform.localScale = new Vector3(baseScale.x * grow, baseScale.y * grow, 1f);
                }
                // 【2026-11-26 主人拍板「预警要读秒」】固定秒数预警同样在最后窗口染色 + 一次轻震
                TryFireTelegraphTerminal(Mathf.Clamp01(t / warn), disc, progressDisc);
                // 蓄力压扁：身体 Y 随预警进度线性压到 ELITE_LEAP_SQUASH（主人原话「慢慢缩小Y轴」；
                // X/Z 不动，精英 ×2.0 根缩放不破坏；JY 光环是根直子节点不受影响）
                if (eliteLeap && MoveRoot != null)
                {
                    float sq = Mathf.Lerp(1f, GameConfig.ELITE_LEAP_SQUASH, Mathf.Clamp01(t / warn));
                    MoveRoot.localScale = new Vector3(bodyScale0.x, bodyScale0.y * sq, bodyScale0.z);
                }
                yield return null;
            }
            // 【2026-11-16】精英的「蓄力压扁」原本在下面那段等待循环里逐帧做；攒槽期已接管跳过等待，
            // 这里补一小段压扁再起跳 —— 蓄力观感保留，但不再多等一遍红圈。
            if (!skipTelegraph && preCharged && eliteLeap && MoveRoot != null)
            {
                const float squashSec = 0.15f;
                float st = 0f;
                while (st < squashSec)
                {
                    if (isDead || this == null) yield break;
                    if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                        st += Time.deltaTime;
                    float k = Mathf.Clamp01(st / squashSec);
                    MoveRoot.localScale = new Vector3(bodyScale0.x,
                        bodyScale0.y * Mathf.Lerp(1f, GameConfig.ELITE_LEAP_SQUASH, k), bodyScale0.z);
                    yield return null;
                }
            }
            if (disc != null) { Destroy(disc); disc = null; }
            if (progressDisc != null) { Destroy(progressDisc); progressDisc = null; }

            if (!isDead && gameObject.activeInHierarchy)
            {
                if (eliteLeap)
                {
                    // 蓄力结束 → 起跳：身体弹回原比例，抛物线高跳快落到目标点（升慢降快）
                    _leaping = true;
                    _skillBusySince = Time.time;
                    if (rb != null) rb.velocity = Vector2.zero;
                    if (MoveRoot != null) MoveRoot.localScale = bodyScale0;
                    _leapAborted = false;
                    yield return CoEliteLeapArc(center, trackTargetOnLand ? primaryTarget : null);
                    // 【保险】跳跃被冻场保险中断：不砸地不结算（防冻场中越权出伤害），走 finally 清理
                    if (_leapAborted) yield break;
                }
                // 砸下瞬间：红圈位置一圈波纹快速外扩、渐隐
                StartCoroutine(CoTelegraphBurst(center, radius * 2f));
                // 预警结束、技能真正释放瞬间触发一次震屏（仅首次释放；Boss 阶段2 连砸不再震）
                CombatJuice.Shake(
                    _isBossUnit ? GameConfig.BOSS_SKILL_RELEASE_SHAKE_AMP : GameConfig.ELITE_SKILL_RELEASE_SHAKE_AMP,
                    _isBossUnit ? GameConfig.BOSS_SKILL_RELEASE_SHAKE_DUR : GameConfig.ELITE_SKILL_RELEASE_SHAKE_DUR);
                // 落地还原玩家影子（主人拍板：蓄力期降 20%，落地恢复）
                UnitShadowAlpha.RestorePlayerShadowDim(shadowRoot);
                if (trackTargetOnLand && primaryTarget != null)
                    center = new Vector3(primaryTarget.transform.position.x, GROUND_Y + 0.02f, primaryTarget.transform.position.z);
                ExecuteActiveSkillNow(primaryTarget, damage, radius, kit, center);
                // Boss 阶段 2：连砸第二下（0.35s 间隙同样感知冻场，防演出中插刀）
                if (_isBossUnit && GetBossPhase() >= 2 && !MonsterAttackStyleTable.IsRanged(_swingStyle))
                {
                    float t2 = 0f;
                    while (t2 < 0.35f)
                    {
                        if (isDead || this == null) break;
                        if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                            t2 += Time.deltaTime;
                        yield return null;
                    }
                    if (!isDead)
                        ExecuteActiveSkillNow(primaryTarget, damage * 0.75f, radius * 0.85f, kit, center);
                }
            }
        }
        finally
        {
            // 协程任何路径退出（冻场中被杀 / 被停协程 / 正常收尾）都收尾干净：
            // 红圈物体销毁（否则死亡中断时预警盘泄漏常驻）、身体与影子还原
            // —— 参照 2026-10-17 波次闸门 try/finally 教训，标志位绝不许卡死
            if (disc != null) Destroy(disc);
            if (progressDisc != null) Destroy(progressDisc);
            if (this != null && MoveRoot != null)
                MoveRoot.localScale = bodyScale0;
            UnitShadowAlpha.RestorePlayerShadowDim(shadowRoot);
            _leaping = false;
            _skillTelegraphing = false;
            if (!_skillTelegraphing && !_leaping && !_teleporting && !_bossPhaseShiftBusy)
                _skillBusySince = 0f;
        }
    }

    /// <summary>
    /// 精英蓄力跳的滞空段（2026-10-17 主人拍板）：从当前位置抛物线跳到 center.x 落地。
    /// 升段 EaseOut（跳得高）、降段 EaseIn 平方（落得迅速）。只动 MoveRoot（与入场走位同一节点），
    /// 落点 Y = FootY 保持自身车道不串排；期间 AI 因 _leaping 提前返回，不与归道/追敌打架。
    /// </summary>
    IEnumerator CoEliteLeapArc(Vector3 center, UnitBase followTarget = null)
    {
        var body = MoveRoot;
        if (body == null) yield break;

        Vector3 from = body.position;
        float toX = center.x;
        float toY = FootY;
        float z = from.z;

        if (rb != null) rb.velocity = Vector2.zero;
        // 起跳朝向落点
        if (Mathf.Abs(toX - from.x) > 0.05f)
        {
            facingDir = toX > from.x ? 1 : -1;
            ApplyFacing(facingDir);
        }

        float rise = Mathf.Max(0.05f, GameConfig.ELITE_LEAP_RISE_SEC);
        float fall = Mathf.Max(0.05f, GameConfig.ELITE_LEAP_FALL_SEC);
        float frozenReal = 0f;   // 【保险】连续冻场真实时间累计
        // 【2026-12-18】顶点前移到落点前方 40% 处（peakX），下落段继续前冲到落点，
        // 消除「到顶点水平速度瞬间归零再垂直砸」的折角，轨迹成平滑抛物线弧。
        float peakX = from.x + (toX - from.x) * 0.6f;

        // ① 上升：EaseOut（起步猛、到顶收住），顶点高 = 落点上方 ELITE_LEAP_HEIGHT。
        // 冻场感知与预警同口径：UnitsCanAct=false 期间原地悬停不前移，解冻才继续跳。
        float t = 0f;
        while (t < rise)
        {
            if (isDead || this == null) yield break;
            if (followTarget != null) toX = followTarget.transform.position.x;
            if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
            {
                t += Time.deltaTime;
                frozenReal = 0f;
                float k = Mathf.Clamp01(t / rise);
                float e = 1f - (1f - k) * (1f - k);
                float x = Mathf.Lerp(from.x, peakX, k);
                float y = Mathf.Lerp(from.y, toY, k) + Mathf.Sin(e * Mathf.PI * 0.5f) * GameConfig.ELITE_LEAP_HEIGHT;
                GameConfig.SetWorldPosition(body, new Vector3(x, y, z));
            }
            else if ((frozenReal += Time.unscaledDeltaTime) >= SkillFrozenBailoutSec)
            {
                // 【保险】冻场超上限：直接落到落点收尾，置 _leapAborted 让外层跳过砸地（不越权出伤害）
                _leapAborted = true;
                GameConfig.SetWorldPosition(body, new Vector3(toX, toY, z));
                Debug.LogWarning("[Monster.Skills] 蓄力跳升段冻场超上限，保险中断（直接落地、跳过砸地）");
                yield break;
            }
            yield return null;
        }

        // ② 下落：EaseIn（越落越快 —— 主人原话「落得迅速点」）；同样感知冻场
        float topY = toY + GameConfig.ELITE_LEAP_HEIGHT;
        t = 0f;
        while (t < fall)
        {
            if (isDead || this == null) yield break;
            if (followTarget != null) toX = followTarget.transform.position.x;
            if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
            {
                t += Time.deltaTime;
                frozenReal = 0f;
                float k = Mathf.Clamp01(t / fall);
                float y = Mathf.Lerp(topY, toY, k * k);
                // 【2026-12-18】下落段从顶点 peakX 继续前冲 Lerp 到落点，轨迹无折角
                GameConfig.SetWorldPosition(body, new Vector3(Mathf.Lerp(peakX, toX, k), y, z));
            }
            else if ((frozenReal += Time.unscaledDeltaTime) >= SkillFrozenBailoutSec)
            {
                // 【保险】同升段：直接落到落点收尾，外层跳过砸地
                _leapAborted = true;
                GameConfig.SetWorldPosition(body, new Vector3(toX, toY, z));
                Debug.LogWarning("[Monster.Skills] 蓄力跳降段冻场超上限，保险中断（直接落地、跳过砸地）");
                yield break;
            }
            yield return null;
        }
        GameConfig.SetWorldPosition(body, new Vector3(toX, toY, z));
    }

    // ==================== 远程专属反应技「瞬移遁走」（2026-10-20 主人拍板） ====================
    // 被玩家/佣兵贴脸 → 竖向压扁消失（scale.y→0）→ 远离威胁者的落点原地复原（scale.y→1）。
    // 纯位移演出，不出伤害不出弹道，与「砸地与远程互斥」不冲突（近战靠砸地，远程靠拉开距离）。
    // 【2026-10-20 主人拍板】仅远程精英/Boss 携带，靠冷却控频；近战怪与远程小怪均无此技。

    /// <summary>场上最近的威胁者（玩家或佣兵，按战斗距离）。无存活我方单位返回 null。</summary>
    UnitBase FindNearestThreat()
    {
        UnitBase nearest = null;
        float nd = float.MaxValue;
        var allies = BattleManager.Instance != null ? BattleManager.Instance.allyUnits : null;
        if (allies != null)
        {
            for (int i = 0; i < allies.Count; i++)
            {
                var u = allies[i];
                if (u == null || u.isDead) continue;
                float d = GetCombatDist(this, u);
                if (d < nd) { nd = d; nearest = u; }
            }
        }
        return nearest;
    }

    /// <summary>
    /// 远程被贴脸时尝试触发瞬移遁走。返回 true = 已启动协程，调用方本帧直接返回。
    /// 触发线/冷却/互斥（冻场、主动技能预警、跳跃、普攻出手锁）都在这里把关。
    /// </summary>
    bool TryBlinkAwayIfCrowded()
    {
        // 远程专属：近战怪靠贴脸砍，永不遁走（2026-10-20 主人拍板）
        // 【2026-11-05 主人拍板「近战 boss 不要出现闪现」】判据改用表给的原始风格（掷骰前）：
        // 精英 / Boss 掷骰成魔法型会把 _attackStyle 强制改 Ranged，按它判会让近战 Boss 也闪现。
        // _baseAttackStyle 记住表 style，Melee 一律不遁走；Bow / Ranged 的远程精英与 Boss 照旧。
        if (!MonsterAttackStyleTable.IsRanged(_baseAttackStyle)) return false;
        // 【2026-10-20 主人拍板】远程小怪不带瞬移：只有远程精英/Boss 保留遁走技
        if (!_isBossUnit && !_eliteWave) return false;
        if (_blinkCd > 0f) return false;
        if (_teleporting || _skillTelegraphing || _leaping || _bossPhaseShiftBusy) return false;
        if (unitAnim != null && unitAnim.InAttackLock) return false;
        if (BattleManager.Instance != null && !BattleManager.Instance.UnitsCanAct) return false;

        UnitBase threat = FindNearestThreat();
        if (threat == null) return false;
        if (GetCombatDist(this, threat) > GameConfig.MONSTER_BLINK_TRIGGER_DIST) return false;

        _blinkCd = GameConfig.MONSTER_BLINK_COOLDOWN;
        _teleporting = true;
        _skillBusySince = Time.time;
        StartCoroutine(CoMonsterBlinkAway(threat));
        return true;
    }

    /// <summary>
    /// 瞬移遁走三段演出（节奏刻意放缓）：① 压扁遁地 0.30s（scale.y 1→0，EaseIn）
    /// → ② 隐形挪移 0.10s（完全消失，中点换位）→ ③ 原地复原 0.35s（scale.y 0→1，EaseOut）
    /// → 收势停顿 0.10s 才恢复行动。落点 = 远离威胁者随机位移，钳回战场可视范围，
    /// 一边贴墙换另一边，两边都挤不出最小位移则放弃（清冷却下帧重试）。
    /// 车道 Y 不变（= FootY，不串排）；精英 ×2.0 根缩放按比例压（记 bodyScale0 不写死）。
    /// 全程感知冻场：UnitsCanAct=false 时画面定住不推进。
    /// </summary>
    IEnumerator CoMonsterBlinkAway(UnitBase threat)
    {
        var body = MoveRoot;
        float toX;
        Vector3 bodyScale0 = body != null ? body.localScale : Vector3.one;
        try
        {
            if (body == null || threat == null) yield break;

            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);

            // 落点：沿远离威胁者的 X 方向随机位移；钳回可视范围，贴墙换向，双向都挤不出就放弃
            float fromX = body.position.x;
            float dir = GetCombatX(this) >= GetCombatX(threat) ? 1f : -1f;
            float hop = Random.Range(GameConfig.MONSTER_BLINK_MIN_DIST, GameConfig.MONSTER_BLINK_MAX_DIST);
            BattleManager.GetBattleVisibleX(out float vMin, out float vMax);
            toX = Mathf.Clamp(fromX + dir * hop, vMin, vMax);
            if (Mathf.Abs(toX - fromX) < GameConfig.MONSTER_BLINK_MIN_DIST)
            {
                toX = Mathf.Clamp(fromX - dir * hop, vMin, vMax);
                if (Mathf.Abs(toX - fromX) < GameConfig.MONSTER_BLINK_MIN_DIST)
                {
                    _blinkCd = 0f;   // 两边都出不去，放弃本次，下帧可重试
                    yield break;
                }
            }

            float toY = FootY;
            float z = body.position.z;
            // 遁走朝向：面向落点；复原后打谁的转身由 AI FaceToward 接管
            ApplyFacing(toX >= fromX ? 1 : -1);

            // ① 压扁遁地：scale.y → 0（EaseIn 越压越快），X/Z 不动
            float t = 0f;
            while (t < GameConfig.MONSTER_BLINK_SQUASH_SEC)
            {
                if (isDead || this == null) yield break;
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    float k = Mathf.Clamp01(t / GameConfig.MONSTER_BLINK_SQUASH_SEC);
                    float sy = Mathf.Lerp(1f, 0f, k * k);
                    body.localScale = new Vector3(bodyScale0.x, bodyScale0.y * sy, bodyScale0.z);
                }
                yield return null;
            }
            body.localScale = new Vector3(bodyScale0.x, 0f, bodyScale0.z);
            // 【2026-10-20 主人拍板】复用传送门的「传送」特效：原地消失时放一次
            PortalGate.PlayTeleportVfx(body.position);

            // ② 隐形挪移：完全消失的空窗，中点把 X 直接改到落点（瞬移本体）
            t = 0f;
            bool moved = false;
            while (t < GameConfig.MONSTER_BLINK_HIDE_SEC)
            {
                if (isDead || this == null) yield break;
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    if (!moved && t >= GameConfig.MONSTER_BLINK_HIDE_SEC * 0.5f)
                    {
                        moved = true;
                        GameConfig.SetWorldPosition(body, new Vector3(toX, toY, z));
                        // 复用传送特效：新位置出现时再放一次
                        PortalGate.PlayTeleportVfx(new Vector3(toX, toY, z));
                        // 【2026-10-20 主人拍板】传送后的方向始终对着敌人：换位瞬间即转身，
                        // 复原冒出来时已面向威胁者（压扁遁地阶段仍面向遁走方向）
                        ApplyFacing(GetCombatX(threat) >= toX ? 1 : -1);
                    }
                }
                yield return null;
            }

            // ③ 原地复原：scale.y 0 → 1（EaseOut 先快后慢弹出）
            t = 0f;
            while (t < GameConfig.MONSTER_BLINK_RESTORE_SEC)
            {
                if (isDead || this == null) yield break;
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                {
                    t += Time.deltaTime;
                    float k = Mathf.Clamp01(t / GameConfig.MONSTER_BLINK_RESTORE_SEC);
                    float e = 1f - (1f - k) * (1f - k);
                    float sy = Mathf.Lerp(0f, 1f, e);
                    body.localScale = new Vector3(bodyScale0.x, bodyScale0.y * sy, bodyScale0.z);
                }
                yield return null;
            }

            // 收势停顿：停稳才恢复行动
            t = 0f;
            while (t < GameConfig.MONSTER_BLINK_SETTLE_SEC)
            {
                if (isDead || this == null) yield break;
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                    t += Time.deltaTime;
                yield return null;
            }
        }
        finally
        {
            // 协程任何路径退出（冻场中被杀/被停协程/正常收尾）都还原缩放与标志位，
            // 标志位绝不许卡死（参照 2026-10-17 波次闸门 try/finally 教训）
            if (this != null && MoveRoot != null)
                MoveRoot.localScale = bodyScale0;
            _teleporting = false;
            if (!_skillTelegraphing && !_leaping && !_teleporting && !_bossPhaseShiftBusy)
                _skillBusySince = 0f;
        }
    }

    // ==================== 远程精英/Boss 专属双弹幕技（2026-10-20 主人拍板） ====================
    // ① 扇形弹幕：一次朝目标方向扇形齐射多条弹道，单发伤害 = 普攻 × 80%，飞满距离在终点爆开，
    //    命中按爆点小圆判定（走位可躲）。
    // ② 追踪弹幕：连续发射 3~5 发追踪弹（随机），每发随机锁定一名存活玩家/佣兵，单发伤害 = 普攻 × 80%，
    //    弹体实时跟人、命中才结算。
    // 精英两技各 20s 冷却（GameConfig 可调）；Boss 扇形另走 BOSS_FAN_VOLLEY_COOLDOWN(40s)，2026-11-13 拍板。
    // 仅远程风格精英/Boss 携带，与主动技能/瞬移/跳跃互斥。
    // 携带与解锁进程（2026-10-20 主人拍板，2026-11-13 拉长 Boss 散射间隔，2026-11-14 精英恒带散射）：
    // 远程精英恒带扇形散射、追踪弹幕五五开，整场不变（保证至少放出一次散射，长 CD 防连放）；
    // 远程 Boss 两种全带（恒带扇形散射，首发延到 BOSS_FAN_VOLLEY_FIRST_DELAY、
    // 之后每 BOSS_FAN_VOLLEY_COOLDOWN 一次），
    // 追踪弹幕要血量降到二阶段线（BOSS_PHASE2_HP_RATIO = 70%，触发时伴随 Boss 变身演出）才解锁。

    /// <summary>弹幕单发伤害 = 普攻 raw × 80%（主人定）；暴击在命中时逐目标掷（与 ApplySkillDamage 同口径）。</summary>
    float VolleyBasicDamage()
    {
        float raw = DamageFormula.BuildAttackRaw(attr, out _, GetLowHpCritRateBonus(), IsMagicDamageDealer());
        return raw * GameConfig.MONSTER_VOLLEY_DAMAGE_MUL;
    }

    /// <summary>
    /// 双弹幕技触发把关：远程 + 精英/Boss、有活目标、已进射击站位（射程内）、能行动、
    /// 不在任何演出/出手锁中。两技同时转好先放扇形（Init 里首发已错开 2.5s，之后永远错峰）。
    /// 返回 true = 本帧已起手某技，调用方直接返回。
    /// </summary>
    bool TryCastRangedVolleySkill(UnitBase target)
    {
        if (!MonsterAttackStyleTable.IsRanged(_attackStyle)) return false;
        if (!_isBossUnit && !_eliteWave) return false;
        // 【2026-11-16 主人拍板「精英BOSS应该攒槽完了再放技能」】弹幕技与主动技能共用头顶同一条槽：
        // 槽没满一律不放。此前只判 CD，远程精英进射程 1.2s 就先甩散射，头顶槽才三分之一。
        if (_skillEnergy < 0.99f) return false;
        if (target == null || target.isDead) return false;
        if (!IsInBasicAttackRange(target)) return false;
        if (_teleporting || _skillTelegraphing || _leaping || _bossPhaseShiftBusy) return false;
        if (unitAnim != null && unitAnim.InAttackLock) return false;
        if (BattleManager.Instance != null
            && (!BattleManager.Instance.UnitsCanAct || BattleManager.Instance.AllowMonsterMapEnter)) return false;
        if (!GameConfig.IsInCombatViewport(target)) return false;

        // 携带判定：远程精英恒带扇形散射、追踪五五开（2026-11-14 改），Boss 两种全带按进程解锁——
        // Boss 扇形恒带、但 2026-11-13 起首发 8s、之后每 BOSS_FAN_VOLLEY_COOLDOWN(40s) 一次；
        // Boss 追踪要血量降到二阶段线（≤ BOSS_PHASE2_HP_RATIO = 70%）才开启；
        // 精英带追踪不受阶段限制（含被贴图编号误判成 _isBossUnit 的精英）。没带/没转好的不出手。
        bool fanReady = _fanVolleyOwned && _fanVolleyCd <= 0f;
        bool homingReady = _homingBarrageOwned && _homingBarrageCd <= 0f
            && (!_isBossUnit || _eliteWave || GetBossPhase() >= 2);
        if (!fanReady && !homingReady) return false;
        // 【2026-11-16 主人拍板】放出去就吃槽：与 UseActiveSkill 同口径清零，头顶条随之收起重攒。
        _skillEnergy = 0f;
        _hpSkillCharging = false;   // 弹幕也算大招：放完同样结束本次攒槽，等下一次掉血

        if (fanReady)
        {
            // 【2026-11-13 主人拍板】Boss 单独一档更长的 CD（20s→BOSS_FAN_VOLLEY_COOLDOWN），
            // 否则长时间 Boss 战里扇形散射显得一直在放；精英仍走 20s 不动。
            // 【2026-11-14】只对「真 Boss」吃长 CD；精英即便被判成 _isBossUnit 也走 20s，
            // 保证短精英战里至少能放出一次散射。
            _fanVolleyCd = (_isBossUnit && !_eliteWave)
                ? GameConfig.BOSS_FAN_VOLLEY_COOLDOWN
                : GameConfig.MONSTER_FAN_VOLLEY_COOLDOWN;
            Debug.Log($"[Monster.Skills] 扇形散射起手 elite={_eliteWave} boss={_isBossUnit} 下次CD={_fanVolleyCd:0.0}s");
            StartCoroutine(CoFanVolley(target));
            return true;
        }
        _homingBarrageCd = GameConfig.MONSTER_HOMING_BARRAGE_COOLDOWN;
        StartCoroutine(CoHomingBarrage(target));
        return true;
    }

    /// <summary>① 扇形弹幕：以目标方向为基准，一次齐射多条弹道（Boss 5 发/精英 3 发），等角扇形展开。</summary>
    IEnumerator CoFanVolley(UnitBase target)
    {
        FaceToward(target);
        AttackVfxKit kit = MonsterAttackStyleTable.GetVfxKit(_attackStyle);
        if (unitAnim != null) unitAnim.PlaySkillCast(kit, 1.15f);
        SkillCastNotifyController.PushEnemySkill("fan_volley", SkillNotifyName(), sr != null ? sr.sprite : null);

        float delay = GameConfig.RANGED_FIRE_RELEASE_DELAY;
        if (delay > 0.001f) yield return new WaitForSeconds(delay);
        if (this == null || isDead) yield break;

        Vector3 firePos = GetFirePosition();
        int facing = GetVfxFacingDir();
        Vector3 aim = target != null && !target.isDead
            ? target.GetHitPosition()
            : firePos + Vector3.right * facing * 8f;
        Vector2 baseDir = new Vector2(aim.x - firePos.x, aim.y - firePos.y);
        if (baseDir.sqrMagnitude < 1e-6f) baseDir = new Vector2(facing, 0f);
        float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;

        // 【2026-10-22 主人拍板】弹道数分流：Boss 5 发、精英 3 发
        int count = _isBossUnit
            ? GameConfig.MONSTER_FAN_VOLLEY_COUNT
            : GameConfig.MONSTER_FAN_VOLLEY_COUNT_ELITE;
        float step = GameConfig.MONSTER_FAN_VOLLEY_ANGLE_STEP;
        float damage = VolleyBasicDamage();
        float hitRadius = GameConfig.MONSTER_FAN_VOLLEY_HIT_RADIUS;
        // 【2026-10-22 修「弹幕爆点必然出屏」】竖屏战场可视宽仅 ~6.7 单位，旧版飞满 RANGE(11) 才爆，
        // 爆点/命中圈永远在屏幕外、技能永远打不中人。改为：每条弹道沿各自扇形角度飞到
        // 「发射瞬间目标所在距离」（上限仍钳 RANGE），爆点必在屏内贴着目标站位，走位可躲成立。
        float flyDist = target != null && !target.isDead
            ? Mathf.Min(
                new Vector2(aim.x - firePos.x, aim.y - firePos.y).magnitude,
                GameConfig.MONSTER_FAN_VOLLEY_RANGE)
            : GameConfig.MONSTER_FAN_VOLLEY_RANGE;
        for (int i = 0; i < count; i++)
        {
            float ang = (baseAngle + (i - (count - 1) * 0.5f) * step) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector3 end = firePos + (Vector3)(dir * flyDist);
            if (BattleVFXSystem.Instance != null)
            {
                BattleVFXSystem.Instance.PlaySkillProjectile(
                    VfxFaction.Enemy, firePos, end, facing, null, kit, null,
                    FanProjectileScale, SkillProjectileSpeedMul,
                    () => ApplySkillDamage(damage, hitRadius, null, end),
                    caster: this);
            }
            else
                ApplySkillDamage(damage, hitRadius, null, end);
        }
    }

    /// <summary>② 追踪弹幕：连续 3~5 发（随机），每发随机锁定一名存活玩家/佣兵，追踪弹飞行中实时跟人。</summary>
    IEnumerator CoHomingBarrage(UnitBase target)
    {
        FaceToward(target);
        AttackVfxKit kit = MonsterAttackStyleTable.GetVfxKit(_attackStyle);
        if (unitAnim != null) unitAnim.PlaySkillCast(kit, 1.15f);
        SkillCastNotifyController.PushEnemySkill("homing_barrage", SkillNotifyName(), sr != null ? sr.sprite : null);

        float delay = GameConfig.RANGED_FIRE_RELEASE_DELAY;
        if (delay > 0.001f) yield return new WaitForSeconds(delay);

        int count = Random.Range(GameConfig.MONSTER_HOMING_BARRAGE_MIN, GameConfig.MONSTER_HOMING_BARRAGE_MAX + 1);
        float damage = VolleyBasicDamage();
        for (int i = 0; i < count; i++)
        {
            // 连发间隔感知冻场：UnitsCanAct=false 时画面定住不推进（与瞬移/预警同口径）
            float t = 0f;
            while (t < GameConfig.MONSTER_HOMING_BARRAGE_GAP)
            {
                if (this == null || isDead) yield break;
                if (BattleManager.Instance == null || BattleManager.Instance.UnitsCanAct)
                    t += Time.deltaTime;
                yield return null;
            }
            if (this == null || isDead) yield break;

            UnitBase tgt = PickRandomAliveAlly();
            if (tgt == null) yield break;
            Vector3 firePos = GetFirePosition();
            int facing = GetVfxFacingDir();
            if (BattleVFXSystem.Instance != null)
            {
                BattleVFXSystem.Instance.PlayHomingProjectile(
                    VfxFaction.Enemy, firePos, tgt, kit,
                    SkillProjectileScale, GameConfig.MONSTER_HOMING_BARRAGE_SPEED_MUL,
                    () =>
                    {
                        if (this == null || isDead || tgt == null || tgt.isDead) return;
                        bool crit = Random.value < attr.GetAttr(AttrType.CritRate);
                        // 【2026-10-24 主人拍板】暴击倍率统一走 DamageFormula.CritMultiplier(attr)：
                        // 原硬编码 ×1.5 与普攻/弹幕（BuildAttackRaw→CritDamage=2.0）同怪不同倍率；
                        // 统一后怪物技能暴击伤害 ×2.0（较旧 +33%，Boss 技能更痛，真机验收关注）。
                        tgt.TakeDamage(crit ? damage * DamageFormula.CritMultiplier(attr) : damage, crit, false, true, facing, this);
                    }, caster: this);
            }
            else if (tgt != null && !tgt.isDead)
                tgt.TakeDamage(damage, false, false, true, facing, this);
        }
    }

    /// <summary>随机挑一名存活我方单位（玩家或佣兵），轮转起点随机；无存活返回 null。</summary>
    UnitBase PickRandomAliveAlly()
    {
        var allies = BattleManager.Instance != null ? BattleManager.Instance.allyUnits : null;
        if (allies == null || allies.Count == 0) return null;
        int n = allies.Count;
        int start = Random.Range(0, n);
        for (int k = 0; k < n; k++)
        {
            var u = allies[(start + k) % n];
            if (u != null && !u.isDead) return u;
        }
        return null;
    }

    /// <summary>创建一个红圈：isProgress=true 为深色进度圈（初始缩放 0），false 为浅色范围圈（初始全尺寸）。</summary>
    static GameObject CreateTelegraphDisc(Vector3 center, float radius, bool isProgress, Color? tint = null)
    {
        var go = new GameObject(isProgress ? "SkillTelegraphProgress" : "SkillTelegraphRange");
        go.transform.position = center;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MakeCircleSprite();
        // 【2026-11-18 主人拍板】二阶段可传深血红；tint 只覆盖 RGB，alpha 仍用各自原值（不让圈变不透明）
        Color rgb = tint.HasValue ? tint.Value : new Color(0.9f, 0.07f, 0.06f, 1f);
        sr.color = new Color(rgb.r, rgb.g, rgb.b,
            isProgress ? GameConfig.TELEGRAPH_PROGRESS_ALPHA : GameConfig.TELEGRAPH_RANGE_ALPHA);
        // 【2026-10-19 主人拍板】红圈不挡玩家：地图(10) 之上、所有单位(15+) 之下。
        // 范围圈 11、进度圈 12、砸下波纹 13，三层依次叠，不互相抢。
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_MAPROOT + (isProgress ? 2 : 1);
        float dia = Mathf.Max(1.2f, radius * 2f);
        go.transform.localScale = isProgress
            ? Vector3.zero
            : new Vector3(dia, dia * GameConfig.TELEGRAPH_DISC_Y_RATIO, 1f);
        return go;
    }

    /// <summary>一次建好双圈，返回满尺寸基准缩放（供进度圈逐帧放大）。tint 为 null 时用默认红。</summary>
    static Vector3 CreateTelegraphPair(Vector3 center, float radius, out GameObject rangeDisc, out GameObject progressDisc, Color? tint = null)
    {
        rangeDisc = CreateTelegraphDisc(center, radius, false, tint);
        progressDisc = CreateTelegraphDisc(center, radius, true, tint);
        float dia = Mathf.Max(1.2f, radius * 2f);
        return new Vector3(dia, dia * GameConfig.TELEGRAPH_DISC_Y_RATIO, 1f);
    }

    /// <summary>
    /// 【2026-11-26 主人拍板「预警要读秒」】预警进度进最后窗口时：双圈染醒目色 + 一次短震（幂等）。
    /// <para>两条预警路径（近战 Boss 攒槽圈 / 固定秒数协程）都调这里，标志在本单位内共享，
    /// 每次预警只染一次、震一次；建圈 / 收圈 / 对象池复用时由 <see cref="ResetTelegraphTerminal"/> 清零。</para>
    /// <para>只改 SpriteRenderer 的 RGB，alpha 保持各圈原值（范围圈 0.28 / 进度圈 0.85），
    /// 避免最后一下糊成实心盘挡住地面；不改预警时长 / 圆心 / 判定。</para>
    /// </summary>
    void TryFireTelegraphTerminal(float progress01, GameObject rangeDisc, GameObject progressDisc)
    {
        if (_telegraphTerminalFired) return;
        if (GameConfig.TELEGRAPH_TERMINAL_WINDOW_RATIO <= 0f) return;
        if (progress01 < 1f - GameConfig.TELEGRAPH_TERMINAL_WINDOW_RATIO) return;

        _telegraphTerminalFired = true;
        Color c = GameConfig.TELEGRAPH_TERMINAL_COLOR;
        // 范围圈
        var srRange = rangeDisc != null ? rangeDisc.GetComponent<SpriteRenderer>() : null;
        if (srRange != null)
        {
            Color a = srRange.color;
            srRange.color = new Color(c.r, c.g, c.b, a.a);
        }
        // 进度圈
        var srProg = progressDisc != null ? progressDisc.GetComponent<SpriteRenderer>() : null;
        if (srProg != null)
        {
            Color a = srProg.color;
            srProg.color = new Color(c.r, c.g, c.b, a.a);
        }
        CombatJuice.Shake(GameConfig.TELEGRAPH_TERMINAL_SHAKE_AMP, GameConfig.TELEGRAPH_TERMINAL_SHAKE_DUR);
    }

    /// <summary>新一轮预警开始前清掉临门一脚标志（建圈 / 收圈 / 复用统一走这里）。</summary>
    void ResetTelegraphTerminal() => _telegraphTerminalFired = false;

    static Sprite MakeCircleSprite()
    {
        if (_circleSprite != null) return _circleSprite;
        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float dx = (x - c) / c;
            float dy = (y - c) / c;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = d <= 1f ? Mathf.Clamp01(1.15f - d) : 0f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        _circleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        return _circleSprite;
    }

    /// <summary>预警砸下瞬间的一圈波纹：从中心快速外扩、渐隐（2026-10-16 主人要求「扩散效果」）。</summary>
    IEnumerator CoTelegraphBurst(Vector3 center, float dia)
    {
        var go = new GameObject("SkillTelegraphBurst");
        go.transform.position = center;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MakeRingSprite();
        sr.color = new Color(0.95f, 0.12f, 0.1f, 0.85f);
        // 【2026-11-09】三层依次叠：范围圈 11 / 进度圈 12 / 波纹 13，都在单位(15+) 之下
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_MAPROOT + 3;
        const float dur = 0.35f;
        float t = 0f;
        while (t < dur && sr != null)
        {
            float k = Mathf.Clamp01(t / dur);
            float s = dia * (0.35f + 0.85f * k);
            go.transform.localScale = new Vector3(s, s * 0.35f, 1f);
            var c = sr.color;
            c.a = 0.85f * (1f - k);
            sr.color = c;
            t += Time.deltaTime;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    static Sprite MakeRingSprite()
    {
        if (_ringSprite != null) return _ringSprite;
        const int s = 96;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float dx = (x - c) / c;
            float dy = (y - c) / c;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            // 环带中心 0.82、半宽 0.16，两侧软边（ppu=s → 贴图世界尺寸 1×1，scale=dia 即世界直径）
            float a = d <= 1f ? Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.16f) : 0f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        _ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        return _ringSprite;
    }

    void ExecuteActiveSkillNow(UnitBase primaryTarget, float damage, float radius, AttackVfxKit kit, Vector3? lockedCenter = null)
    {
        // 【2026-10-19 圆心锁定】预警技能（Boss/精英）传入红圈锁定点：伤害/VFX/弹道全部落在红圈位置，
        // 不再取目标「砸下瞬间」的当前位置 —— 预警期跑出圈即真躲开。瞬发技能不传参，保持旧行为。
        Vector3 hitPos = lockedCenter
            ?? (primaryTarget != null ? primaryTarget.GetHitPosition() : GetFirePosition());

        if (unitAnim != null)
            unitAnim.PlaySkillCast(kit, (_isBossUnit || _eliteWave) ? 1.15f : 1f);

        if (kit == AttackVfxKit.Bow || kit == AttackVfxKit.Orb)
        {
            StartCoroutine(CoRangedSkillProjectile(primaryTarget, damage, radius, kit, lockedCenter));
            return;
        }

        // 【2026-12-20 主人报「最后一击的伤害红光跑到人物前面」】技能爆发红光不挂怪物节点：
        // 怪物根带 ApplyUnitSorting 的 SortingGroup(order≈155)，VFX 挂进去会被组接管、
        // 连 SORT_VFX(50) 一起失效被抬到人物前面；改留世界根走 SORT_VFX(50)，稳定排在人物(155)之下，
        // 与红圈本体(11/12/13)同侧。落点用世界坐标 hitPos，不挂父级不影响位置。
        SkillRegistry.Instance?.PlaySkillVfx(_skillId, hitPos, false, GetVfxFacingDir(), null);
        // 右侧镜像技能释放通知：与玩家侧同一模板，x 取反（不翻 scale.x，文字不镜像）
        // 【2026-10-19 主人报白框】怪物技能 id 在玩家图标表里没图 → 白框；改传怪物自身 sprite 当图标
        SkillCastNotifyController.PushEnemySkill(_skillId, SkillNotifyName(), sr != null ? sr.sprite : null);
        // 【2026-11-18 主人拍板】近战 Boss 砸地才眩晕（可打断治疗读条）；远程弹道走上面的协程，不晕。
        ApplySkillDamage(damage, radius, primaryTarget, hitPos, _isBossUnit);
    }

    /// <summary>技能通知上的敌人名：副本专属名 → 模板怪物名 → 模板 id → 节点名。</summary>
    string SkillNotifyName()
    {
        // 【2026-11-09 主人拍板】金币/徽记本按槽位显专属名（宝箱怪/金宝箱/宝箱王等），
        // 修「金币副本宝箱怪放技能显示森野蘑菇」（原逻辑直读章节模板 config.monsterName）。
        string dungeonName = HudDisplayName();
        if (!string.IsNullOrEmpty(dungeonName)) return dungeonName;
        if (config != null)
        {
            if (!string.IsNullOrEmpty(config.monsterName)) return config.monsterName;
            if (!string.IsNullOrEmpty(config.id)) return config.id;
        }
        return name;
    }

    /// <summary>
    /// HUD 显示名（2026-11-09 主人拍板）：金币/徽记本返回 <see cref="ActivityDungeonDefs"/> 专属名，
    /// 其余模式回退模板怪物名（无 config / 无名时返回 null，调用方走自己的回退链）。
    /// 技能通知条（SkillNotifyName）与 Boss/精英血条名牌（BattleBossHpBar.UpdateAffixText）共用本出口。
    /// </summary>
    public string HudDisplayName()
    {
        var bm = BattleManager.Instance;
        if (bm != null)
        {
            string dn = ActivityDungeonDefs.DisplayName(bm.IsGoldDungeon, bm.IsBadgeDungeon, _isBossUnit, _eliteWave);
            if (!string.IsNullOrEmpty(dn)) return dn;
            // 【2026-11-12 主人拍板「都用正式名」】引导局精英贴图固定 Forest-07，模板却是随机抽的普通怪，
            // 血条/技能通知会显示成小怪名。这里按贴图编号回查表的正式名，不硬编码、不换数值与攻击风格。
            if (bm.IsTutorialRun && _eliteWave)
            {
                var rival = MonsterStatsTable.Get(1, GameConfig.TUTORIAL_ELITE_SPRITE_ID);
                if (rival != null && !string.IsNullOrEmpty(rival.monsterName)) return rival.monsterName;
            }
        }
        return config != null && !string.IsNullOrEmpty(config.monsterName) ? config.monsterName : null;
    }

    IEnumerator CoRangedSkillProjectile(
        UnitBase primaryTarget, float damage, float radius, AttackVfxKit kit, Vector3? lockedCenter = null)
    {
        float delay = GameConfig.RANGED_FIRE_RELEASE_DELAY;
        if (delay > 0.001f)
            yield return new WaitForSeconds(delay);
        if (this == null || isDead)
            yield break;

        // 【2026-10-19 圆心锁定】弹道飞向红圈锁定点并原地爆炸；瞬发（无锁定）保持旧行为。
        Vector3 firePos = GetFirePosition();
        Vector3 hitPos = lockedCenter ?? (primaryTarget != null && !primaryTarget.isDead
            ? primaryTarget.GetHitPosition() : firePos);
        GameObject impact = SkillRegistry.Instance?.GetSkillVfxPrefab(_skillId);
        Transform targetTf = primaryTarget != null ? primaryTarget.transform : null;
        if (BattleVFXSystem.Instance != null)
        {
            BattleVFXSystem.Instance.PlaySkillProjectile(
                VfxFaction.Enemy, firePos, hitPos, GetVfxFacingDir(), targetTf, kit,
                impact, SkillProjectileScale, SkillProjectileSpeedMul,
                () => ApplySkillDamage(damage, radius, primaryTarget, hitPos),
                caster: this);
        }
        else
            ApplySkillDamage(damage, radius, primaryTarget, hitPos);
    }

    /// <summary>
    /// 技能结算：AoE 圆心由调用方锁定 —— 预警技能（Boss/精英）= 红圈位置，跑出圈即躲开；
    /// 瞬发技能 = 出手瞬间目标点（2026-10-19 主人拍板「圆心锁定+统一红圈」）。
    /// </summary>
    void ApplySkillDamage(float damage, float radius, UnitBase primaryTarget, Vector3 center, bool stunOnHit = false)
    {
        if (this == null || isDead || !gameObject.activeInHierarchy) return;

        int vfxDir = GetVfxFacingDir();
        // 【2026-11-09 主人拍板】二维距离判定：Y 按扁椭圆视觉比例折算，
        // 上下跑出圈也能真躲开；判定与红圈演出同位（修「只判 X → 点上方照样挨打」）。
        float yr = Mathf.Max(0.01f, GameConfig.TELEGRAPH_DISC_Y_RATIO);
        float r2 = radius * radius;
        var allies = BattleManager.Instance?.allyUnits;
        if (allies != null && allies.Count > 0)
        {
            for (int i = 0; i < allies.Count; i++)
            {
                var u = allies[i];
                if (u == null || u.isDead) continue;
                float dx = u.transform.position.x - center.x;
                float dy = (u.transform.position.y - center.y) / yr;
                if (dx * dx + dy * dy > r2) continue;
                bool crit = Random.value < attr.GetAttr(AttrType.CritRate);
                // 【2026-10-24 主人拍板】与普攻统一暴击倍率（原硬编码 ×1.5 → attr.CritDamage=2.0）
                // 【2026-10-26 词缀怪】补传 source：词缀「暴击/吸血」靠 source 回溯怪物本体。
                u.TakeDamage(crit ? damage * DamageFormula.CritMultiplier(attr) : damage, crit, false, true, vfxDir, this);
                // 【2026-11-18 主人拍板】近战 Boss 砸地命中即眩晕（打断治疗读条）；只晕活着的我方。
                // 眩晕在 TakeDamage 之后施加：被砸死的单位不再晕；读条组件下一帧自检 IsStunned 即取消。
                if (stunOnHit && !u.isDead)
                    u.ApplyStun(GameConfig.BOSS_SLAM_STUN_SEC);
            }
            return;
        }
        if (primaryTarget != null && !primaryTarget.isDead)
        {
            float dx = primaryTarget.transform.position.x - center.x;
            float dy = (primaryTarget.transform.position.y - center.y) / yr;
            if (dx * dx + dy * dy > r2) return;
            primaryTarget.TakeDamage(damage, false, false, true, vfxDir, this);
        }
    }
}
