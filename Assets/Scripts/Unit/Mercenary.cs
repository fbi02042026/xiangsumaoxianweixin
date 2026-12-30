using UnityEngine;
using System.Collections;

/// <summary>
/// 佣兵 AI：索敌交战，但拴在玩家附近——过远或偏远打太久会收队回玩家再战。
/// <para>【2026-10-23 主人拍板】本文件只留：字段 / 生命周期 / 受伤与被动接线 / 队形与阵亡 / AI 策略选择。
/// 名牌见 .NameLabel.cs、属性与形态见 .Attributes.cs、AI 行为见 .AI.cs。</para>
/// </summary>
public partial class Mercenary : UnitBase
{
    public string mercId;
    public string hireId;
    public int mercLevel = 1;
    /// <summary>
    /// 佣兵星级 1~5（2026-10-06 新增）：MP 池与回复的成长真源。
    /// 由局内佣兵生成处（RunDraftDirector.SpawnRunMerc / RefreshMercUnit）写入；
    /// 非局内来源（城镇/教程）保持 1 星 —— 花名册里 ★1 就是最低档，不是兜底值。
    /// </summary>
    public int mercStar = 1;
    public string DisplayName { get; private set; }
    /// <summary>本局佩戴主动技能（来自存档；空则无主动技）</summary>
    public string equippedSkillId;

    public MercSkillCaster SkillCaster { get; private set; }
    public MercPassiveRunner PassiveRunner { get; private set; }

    private int _partyIndex = -1;
    /// <summary>索敌距内粘滞目标：进距先锁谁打谁，死/出距才换。</summary>
    UnitBase _acquireLock;
    /// <summary>收队回玩家中：到再入距前不索敌。</summary>
    bool _recallingToHero;
    /// <summary>相对玩家偏远时持续交战计时。</summary>
    float _awayFightTimer;
    /// <summary>【2026-12-24】上一只交战目标：它死亡 / 丢失时判「刚打完当前怪」→ 离玩家远就先归队（Mercenary.AI.RefreshAcquireTarget）。</summary>
    UnitBase _lastEngagedTarget;
    /// <summary>【2026-10-20】牧师「站住等自动奶」已定身时长，超过 MERC_HEAL_WAIT_MAX_SEC 强制恢复跟队。</summary>
    float _healWaitTimer;
    /// <summary>【2026-11-18】本次交战已放弃「站定等奶」：蓝不足 / 表缺耗蓝导致技能放不出、CD 恒 ≤0 时，
    /// 超时后闭锁，不再每隔 1.5 秒又站桩；技能真正放出（CD>0）或切关复用时解除。</summary>
    bool _healWaitAbandoned;
    /// <summary>引导：原地眩晕，不跑 AI，受击不死。</summary>
    public bool TutorialStunned { get; private set; }
    float _stunAnimTimer;
    Transform _nameLabelRoot;
    TextMesh _nameLabel;
    MeshRenderer _nameLabelRenderer;
    TextMesh[] _nameOutlineLabels;
    MeshRenderer[] _nameOutlineRenderers;
    const float NameScaleMul = 1.2f;
    const float NameCharSizeBase = 0.1008f;
    static readonly Vector2[] NameOutlineDirs =
    {
        new Vector2(-1f, 0f), new Vector2(1f, 0f),
        new Vector2(0f, -1f), new Vector2(0f, 1f)
    };

    protected override void Awake()
    {
        firePointOffset = new Vector3(0.3f, 0.32f, 0f);
        hitPointOffset = new Vector3(0f, 0.55f, 0f);

        base.Awake();
        isAlly = true;
        spriteDefaultFacesRight = false;
        KillComboAfterimage.Ensure(this);
    }

    public void SetTutorialStunned(bool on)
    {
        TutorialStunned = on;
        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null)
        {
            unitAnim.SetMove(false, facingDir);
            if (on) unitAnim.PlayDebuff();
            else unitAnim.ClearDebuff();
        }
        _stunAnimTimer = 0f;
    }

    /// <summary>围殴结束：停眩晕循环动画，但仍可保持 TutorialStunned 定身到对话完。</summary>
    public void StopTutorialStunAnim()
    {
        _stunAnimTimer = 9999f; // 阻止 AIUpdate 里循环 PlayDebuff
        if (unitAnim != null)
            unitAnim.ClearDebuff();
    }

    public void SetupBattleSkills(string activeId, string passiveId)
    {
        equippedSkillId = activeId;
        if (SkillCaster == null) SkillCaster = gameObject.GetComponent<MercSkillCaster>();
        if (SkillCaster == null) SkillCaster = gameObject.AddComponent<MercSkillCaster>();
        if (PassiveRunner == null) PassiveRunner = gameObject.GetComponent<MercPassiveRunner>();
        if (PassiveRunner == null) PassiveRunner = gameObject.AddComponent<MercPassiveRunner>();
        SkillCaster.Bind(this, activeId);
        PassiveRunner.Bind(this, passiveId);
        WirePassiveOnAttack();
    }

    /// <summary>队友（含自己）血量低于约 92% 时需要治疗。
    /// 【2026-10-30 竞技场】敌方佣兵只看敌方队友（bm.monsters 里的敌方佣兵），不许把玩家方当治疗对象。</summary>
    bool AllyNeedsHeal()
    {
        if (!isAlly)
        {
            var bmEnemy = BattleManager.Instance;
            if (bmEnemy == null) return false;
            if (attr != null)
            {
                float maxSelf = attr.GetAttr(AttrType.MaxHp);
                if (maxSelf > 0.01f && currentHp / maxSelf < 0.92f)
                    return true;
            }
            for (int i = 0; i < bmEnemy.monsters.Count; i++)
            {
                var m = bmEnemy.monsters[i] as Mercenary;
                if (m == null || m.isDead || m.isAlly || m == this || m.attr == null) continue;
                float max = m.attr.GetAttr(AttrType.MaxHp);
                if (max > 0.01f && m.currentHp / max < 0.92f)
                    return true;
            }
            return false;
        }

        if (attr != null)
        {
            float max = attr.GetAttr(AttrType.MaxHp);
            if (max > 0.01f && currentHp / max < 0.92f)
                return true;
        }
        var bm = BattleManager.Instance;
        if (bm?.hero != null && !bm.hero.isDead && bm.hero.attr != null)
        {
            float max = bm.hero.attr.GetAttr(AttrType.MaxHp);
            if (max > 0.01f && bm.hero.currentHp / max < 0.92f)
                return true;
        }
        var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        if (mercs == null) return false;
        for (int i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            if (m == null || m.isDead || m.attr == null) continue;
            float max = m.attr.GetAttr(AttrType.MaxHp);
            if (max > 0.01f && m.currentHp / max < 0.92f)
                return true;
        }
        return false;
    }

    public override void TakeDamage(float damage, bool isCrit, bool ignoreDefense = false, bool showHitVfx = true, int hitVfxFacing = 0, UnitBase source = null, bool suppressDamageText = false, float knockbackDistanceOverride = -1f)
    {
        if (TutorialStunned)
        {
            // 【2026-10-24 主人拍板】对齐正式局公式：旧码走 2026-10-09 已废弃的减法减伤
            // Max(1, dmg - defense)，只读物防、不吃装备减伤、不过 FinalHit，引导演出窗口
            // 内的防御表现与正式局不一致。改走标准 FinalHit（物/魔分流由 source 类型定，
            // 与 UnitBase.TakeDamage 同口径），×0.35 演出系数与钳血 1 不变。
            float finalDamage = DamageFormula.FinalHit(
                damage, attr, ignoreDefense,
                source != null && source.IsMagicDamageDealer(),
                IsMagicDamageDealer());
            currentHp = Mathf.Max(1f, currentHp - finalDamage * 0.35f);
            // 与 UnitBase 同口径： suppressDamageText 时不飘字（引导演出判死专用，正式关默认 false）
            if (!suppressDamageText)
                DamageTextSystem.Instance?.SpawnDamageText(GetHitPosition(), Mathf.RoundToInt(finalDamage * 0.35f), isCrit, true, hitVfxFacing);
            PlayHitReaction();
            _stunAnimTimer = 0.35f;
            return;
        }

        if (PassiveRunner != null)
            damage = PassiveRunner.ModifyIncomingDamage(damage);

        // —— E 档反伤：洛恩考官正面受击 → 反弹 ×1.5 打回攻击者，考官不受伤 ——
        if (IsExaminerReflectExaminer() && source != null && source.isAlly && !source.isDead && damage > 0f)
        {
            Vector2 mercFacing = new Vector2(facingDir, 0f);
            Vector2 atkFacing = new Vector2(source.facingDir, 0f);
            if (Vector2.Dot(mercFacing, atkFacing) < 0f)   // 面对面 = 正面受击
            {
                float reflected = damage * ExaminerReflectMul;
                damage = 0f;
                source.TakeDamage(reflected, false, true, true, 0, null);
                SpawnCounterLabel("反伤");
            }
        }

        // —— A 档反击窗口：考官前摇中我方命中 → 大伤 ×2.5 + 金色「反击」飘字，窗口随即关闭 ——
        if (IsCounterWindow && source != null && source.isAlly && !source.isDead && damage > 0f)
        {
            damage *= CounterDmgMul;
            EndCounterWindow();
            SpawnCounterLabel("反击");
        }

        float before = currentHp;
        base.TakeDamage(damage, isCrit, ignoreDefense, showHitVfx, hitVfxFacing, source, suppressDamageText, knockbackDistanceOverride);
        if (PassiveRunner != null && !Mathf.Approximately(before, currentHp))
            PassiveRunner.OnHpChanged();
    }

    /// <summary>
    /// 受击一律播 DAMAGED 动画 + 白闪（2026-10-15：原先走路只闪白、站立才播，现统一播放）。
    /// 轮到攻击时攻击动画立即打断 DAMAGED（PlayAttack→InterruptDamaged）。
    /// </summary>
    protected override void PlayHitReaction()
    {
        if (unitAnim == null) return;
        unitAnim.PlayDamaged(playHitAnim: true);
        _stunAnimTimer = 0.35f;
    }

    void WirePassiveOnAttack()
    {
        OnAttack -= OnPassiveBasicAttackHit;
        OnAttack += OnPassiveBasicAttackHit;
    }

    void OnPassiveBasicAttackHit(UnitBase target, float damage, bool isCrit)
    {
        if (PassiveRunner != null && target != null && !target.isDead && damage > 0f)
            PassiveRunner.OnBasicAttackHit(target, attr != null ? attr.GetAttr(AttrType.Attack) : 0f);
        // 【2026-11-26】阿刃专属：命中即记一次 → 下次索敌换脆皮（Mercenary.Bandit.cs）；其余单位零开销早退。
        if (banditRole == BanditRole.Arens && damage > 0f)
            OnBanditTargetHit(target);
    }

    public void Init(string id, int level = 1)
    {
        mercId = id;
        mercLevel = level;
        gameObject.name = "Merc_" + id;

        ResetForReuse();

        if (sr == null) sr = GetComponentInChildren<SpriteRenderer>();

        SetupAttributes(id, level);
        Face(1);
        WirePassiveOnAttack();
        ApplyLegendaryFx();   // 【2026-11-05】传奇佣兵战斗特效（脚下光环；形象流光 11-09 已停用，见 Mercenary.LegendaryFx.cs）

        Debug.Log($"[Mercenary:{id}] Init完成 | isAlly={isAlly} | facingDir={facingDir} | pos={transform.position}");
    }

    /// <summary>
    /// 带星级的 Init 重载（2026-10-30 竞技场真战斗新增，唯一调用方 = ArenaEnemySpawner 敌方佣兵生成）：
    /// lv 与 ★ 两维都真进属性计算——★1 为基准档（花名册最低档口径），每多一星按 PowerCalc.MercPowerDelta
    /// 的权重（lv×70+★×110）折算等效等级 110/70 级，与等级走同一条 SetupAttributes 成长链（血/攻随等级抬）。
    /// mercStar 同时是 MP 池/回复的真源（与局内抽到的佣兵同口径）。
    /// </summary>
    public void Init(string id, int level, int star)
    {
        mercStar = Mathf.Clamp(star, 1, 5);
        int effectiveLevel = Mathf.Max(1, level) + Mathf.RoundToInt((mercStar - 1) * 110f / 70f);
        Init(id, effectiveLevel);
    }

    public override void ResetForReuse()
    {
        base.ResetForReuse();
        _acquireLock = null;
        _lastEngagedTarget = null;
        _healWaitTimer = 0f;
        _healWaitAbandoned = false;
        HealCastBar.Cancel(this);   // 切关/对象池复用：上一局没读完的奶条不许留到新关
        ResetBanditState();         // 【2026-11-26】强盗打标/闪现互斥/命中计数随复用归零（详见 Mercenary.Bandit.cs）
        // 【2026-12-20 A 档】反击窗口随复用归零：关窗收掉金色闪光，防上一局残留到新关
        EndCounterWindow();
        _lastHintTime = -10f;
        _lastSkillCd = -1f;
    }

    public void SetHireId(string id)
    {
        hireId = id;
        // 【2026-10-31 T5 方案 B】Init 时 hireId 还没到，基底按 asset 首行取的（共用 asset 的佣兵
        // 可能不是自己那行，如艾拉 H015 vs 米娅 H005 共用 gongshou101）。hireId 到手后发现
        // 自己的花名册行 ≠ asset 首行 → 重建一次基底：SetupAttributes 现已优先按 hireId 取行，
        // 临时buff/升星/养成/羁绊在 rebuild 内幂等重挂，非共用 asset 的佣兵零开销不走这里。
        if (!string.IsNullOrEmpty(id)
            && !string.IsNullOrEmpty(mercId)
            && MercRosterDefs.TryGetByHireId(id, out var hireDef)
            && MercRosterDefs.TryGetByAssetId(mercId, out var assetDef)
            && hireDef.HireId != assetDef.HireId)
        {
            SetupAttributes(mercId, Mathf.Max(1, mercLevel));
        }
        // 【2026-10-22 施工单 T8】局外星加成的装配时机：所有出场链路（RunDraftDirector.SpawnRunMerc /
        // RefreshMercUnit / PromoteMerc、BattleManager 出战队伍、引导替身）都是 Init → SetHireId 顺序，
        // 在这里统一补挂加成最稳 —— 幂等（_outStarApplied 挡重复），0 星是无操作。
        ApplyOutStarBonus();
        // 【2026-10-23 施工单 T4】养成资质加成同款补挂时机（幂等：_growApplied 挡重复，无养成记录是无操作）。
        ApplyGrowBonus();
        // 【2026-11-09】羁绊乘区已并入 MercRosterDefs 属性公式（按 hireId 判），战斗侧不再补挂；
        // 共用 asset 行不同时会重建基底，加成随之重算。
        ApplyLegendaryFx();   // 【2026-11-05】hireId 到手后重判传奇（共用 asset 的佣兵稀有度可能不同）
    }

    /// <summary>
    /// 佣兵名字的<b>唯一出口</b>：只认真名（displayName）。
    /// <para>【2026-10-11 主人拍板】旧实现是「有昵称就用昵称，没有就退回职业名」三级取用，
    /// 于是同一个 H005 在<b>抽奖提示</b>写「米娅」、<b>场景头顶</b>写「小红」、<b>头像栏</b>写着「游侠」，
    /// 主人反馈「佣兵的名字还是没有统一」—— 玩家会当成三个人。
    /// 现在一律用真名；昵称（小红）只在<b>明确并排展示</b>的地方出现
    /// （冒险日志 / 商店 / 抽卡卡面那种「米娅·小红」），不再顶替主名字。</para>
    /// </summary>
    public void SetDisplayName(string displayName)
    {
        if (!string.IsNullOrEmpty(displayName))
        {
            DisplayName = displayName;
        }
        else
        {
            // 真源缺名字 → fail closed：报出来让主人看见，不拿职业名 / 编号悄悄顶上（铁律 14）。
            Debug.LogError($"[Mercenary] 佣兵 {mercId}（hireId={hireId}）没有 displayName，名字条留空" +
                           "—— 去 MercRosterDefs / merc_roster.csv 补名字，别拿职业名顶替");
            DisplayName = string.Empty;
        }
        RefreshNameLabel();
    }

    protected override float GetFormationLaneOffset()
    {
        if (_partyIndex == 0) return -0.15f;
        if (_partyIndex == 1) return 0.45f;
        return 0f;
    }

    protected override void OnDeathRelease()
    {
        // 【2026-10-17 诊断日志】死亡动画播完 → Destroy 的最终退场时刻，与 OnMercenaryDead 配对
        Debug.LogWarning($"[Mercenary] 退场销毁：{DisplayName}({mercId}) 死亡动画已播完");
        HideNameLabel();
        Destroy(gameObject);
    }

    int ResolvePartyIndex()
    {
        if (_partyIndex >= 0) return _partyIndex;
        var mm = MercenaryManager.Instance;
        if (mm == null) return 0;
        var list = mm.GetActiveMercs();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == this) { _partyIndex = i; return i; }
        }
        return 0;
    }

    public void SetPartyIndex(int index) => _partyIndex = index;

    public int GetPartyIndexOrZero() => ResolvePartyIndex();

    /// <summary>
    /// 【2026-11-24 主人拍板】离场表现：转向左 + 播走路动画。
    /// 位移与销毁由调用方（<see cref="RunDraftDirector.LeaveMerc"/> 的撤离协程）负责，
    /// 这里只负责「看起来是在走」，不改任何战斗属性。
    /// </summary>
    public void PlayWalkOutLeft()
    {
        Face(-1);
        if (unitAnim != null) unitAnim.SetMove(true, -1);
    }

    MercAiPolicy.Policy _aiPolicy;
    string _cachedJob;
    MercRosterDefs.MercRarity _cachedRarity = MercRosterDefs.MercRarity.Common;
    bool _aiPolicyReady;

    // —— A 档反击窗口（凯恩考官，2026-12-20 主人拍板「高闪避＋反击，考配装」）——
    // 考官（敌方 H010，执照考核 A 档 Mechanic=5）出招前摇时开反击窗口：
    /// <summary>考官出招前摇中：我方（玩家/佣兵）命中 → 大伤 ×2.5 并飘金色「反击」。</summary>
    public bool IsCounterWindow { get; private set; }
    /// <summary>当前反击窗口剩余时间（秒）；≤0 即关窗。</summary>
    float _counterWindowTimer;
    /// <summary>「反击窗口」提示字节流：距上次飘出不足 1.2s 不重复飘（前摇连开时防刷屏）。</summary>
    float _lastHintTime = -10f;
    /// <summary>头顶金色闪光圆（代码生成，无新增美术）。</summary>
    GameObject _counterFlashGo;
    SpriteRenderer _counterFlashSr;
    /// <summary>技能施法检测：上一帧冷却值（初值 -1；>0 → ≤0 → 再 >0 的跳变 = 刚施放）。</summary>
    float _lastSkillCd = -1f;
    /// <summary>反击窗口时长（前摇）：普攻 0.55s / 技能 0.75s。</summary>
    const float CounterWindowSec = 0.55f;
    const float CounterSkillWindowSec = 0.75f;
    /// <summary>反击伤害倍率（命中窗口内）。</summary>
    const float CounterDmgMul = 2.5f;
    /// <summary>考官硬刚反杀倍率（窗口超时未被反击 → 考官反击一击）。</summary>
    const float ExaminerCounterMul = 1.5f;

    /// <summary>
    /// 是否本场反击窗口机制的考官：敌方 H010 + 执照考核 A 档（Mechanic=5 反击窗口）。
    /// 判据用 mercId 不用 hireId：SpawnEnemyMercenary 故意不调 SetHireId（防局外加成），
    /// 敌方考官的 hireId 为空、真实 id 落在 mercId（LicenceExamSpawner 传 exam.AvatarHireId）。
    /// 我方 H010（isAlly=true）与其它敌方佣兵零开销早退。
    /// </summary>
    bool IsCounterWindowExaminer()
    {
        if (isAlly || string.IsNullOrEmpty(mercId) || mercId != "H010") return false;
        var bm = BattleManager.Instance;
        return bm != null && LicenceDefs.Of(bm.LicenceExamIdx).Mechanic == 5;
    }

    // —— E 档反伤（洛恩考官，2026-12-20 主人拍板「格挡与反伤按佣兵分开」）——
    // 洛恩（H002）正面受击 → 反弹 ×1.5 打回攻击者，考官不受伤；绕背正常受伤。
    // 我方 H002（isAlly=true）零开销早退，不影响 H002 作为我方佣兵的格挡（SK006）。
    const float ExaminerReflectMul = 1.5f;

    /// <summary>是否本场反伤机制的考官：敌方 H002 + 执照考核 E 档（Mechanic=1 反伤）。</summary>
    bool IsExaminerReflectExaminer()
    {
        if (isAlly || string.IsNullOrEmpty(mercId) || mercId != "H002") return false;
        var bm = BattleManager.Instance;
        return bm != null && LicenceDefs.Of(bm.LicenceExamIdx).Mechanic == 1;
    }

    /// <summary>考官出招：开反击窗口（前摇），随后走原有普攻链路（伤害系统一字不动）。</summary>
    protected override void Attack(UnitBase target)
    {
        if (IsCounterWindowExaminer() && target != null && !target.isDead)
            BeginCounterWindow(CounterWindowSec);
        base.Attack(target);
    }

    /// <summary>开反击窗口：金色闪光亮 + 头顶飘金色「反击窗口」提示字（1.2s 节流防刷屏）。</summary>
    void BeginCounterWindow(float seconds)
    {
        IsCounterWindow = true;
        _counterWindowTimer = seconds;
        if (Time.time - _lastHintTime >= 1.2f)
        {
            _lastHintTime = Time.time;
            SpawnCounterLabel("反击窗口");
        }
        EnsureCounterFlash();
        if (_counterFlashGo != null) _counterFlashGo.SetActive(true);
    }

    /// <summary>关窗（被反击 / 前摇结束 / 死亡复用统一走这里）。</summary>
    void EndCounterWindow()
    {
        IsCounterWindow = false;
        _counterWindowTimer = 0f;
        if (_counterFlashGo != null) _counterFlashGo.SetActive(false);
    }

    protected override void Update()
    {
        base.Update();
        TickMoveAnimSpeed();
        TickCounterWindow();
    }

    /// <summary>
    /// 反击窗口每帧驱动：① 考官技能施法检测（冷却 >0 → ≤0 的跳变 = 刚施放，开技能前摇窗）；
    /// ② 窗口倒计时（金色闪光呼吸）→ 超时未被反击 = 硬刚，考官反击一击 ×1.5（被反杀）。
    /// 非考官单位首行早退，零开销。
    /// </summary>
    void TickCounterWindow()
    {
        if (!IsCounterWindowExaminer()) return;

        // 技能施法开窗：TryCast 成功即把冷却灌回正值（普攻不走这里，普攻在 Attack 覆写里开窗）。
        // _lastSkillCd 初值 -1：开场 CD 首次灌值那帧不算子（须先见过冷却走完一轮）。
        if (SkillCaster != null && SkillCaster.HasActiveSkill)
        {
            float cd = SkillCaster.CooldownRemain;
            if (_lastSkillCd >= 0f && _lastSkillCd <= 0.01f && cd > 0.01f)
                BeginCounterWindow(CounterSkillWindowSec);
            _lastSkillCd = cd;
        }

        if (!IsCounterWindow) return;

        _counterWindowTimer -= Time.deltaTime;
        // 金色闪光呼吸：缩放/透明度脉动，玩家一眼看到「现在打他」
        if (_counterFlashGo != null)
        {
            float pulse = 0.9f + 0.25f * Mathf.Sin(Time.time * 12f);
            _counterFlashGo.transform.localScale = Vector3.one * pulse;
            if (_counterFlashSr != null)
                _counterFlashSr.color = new Color(1f, 0.85f, 0.29f, 0.55f + 0.35f * (0.5f + 0.5f * Mathf.Sin(Time.time * 12f)));
        }

        if (_counterWindowTimer <= 0f)
        {
            EndCounterWindow();
            // 硬刚（不反击）→ 被反杀：考官反击一击 ×1.5，走现有伤害系统（TakeDamage）
            ExaminerCounterStrike();
        }
    }

    /// <summary>考官硬刚反击：窗口超时未被反击 → 对当前目标打一发 ×1.5 的反击（复用 BuildAttackRaw + TakeDamage）。</summary>
    void ExaminerCounterStrike()
    {
        var t = target;
        if (t == null || t.isDead || attr == null) return;
        if (!IsInBasicAttackRange(t)) return;
        float raw = DamageFormula.BuildAttackRaw(attr, out bool isCrit, GetLowHpCritRateBonus(), IsMagicDamageDealer());
        t.TakeDamage(raw * ExaminerCounterMul, isCrit, false, true, GetVfxFacingDir(), this);
    }

    /// <summary>头顶金色闪光圆：代码生成径向渐变纹理（不新增美术资产），挂头顶随本体移动。</summary>
    void EnsureCounterFlash()
    {
        if (_counterFlashGo != null) return;
        _counterFlashGo = new GameObject("CounterFlash");
        _counterFlashGo.transform.SetParent(transform, false);
        _counterFlashGo.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        _counterFlashSr = _counterFlashGo.AddComponent<SpriteRenderer>();
        _counterFlashSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        _counterFlashSr.sortingOrder = GameConfig.SORT_VFX + 3;
        _counterFlashSr.sprite = BuildGoldCircleSprite();
        _counterFlashSr.color = new Color(1f, 0.85f, 0.29f, 0.8f);
        _counterFlashGo.transform.localScale = Vector3.one * 0.85f;
        _counterFlashGo.SetActive(false);
    }

    /// <summary>32×32 径向渐变金色圆（Sprite.Create 生成，无美术资产依赖）。</summary>
    Sprite BuildGoldCircleSprite()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var cx = size * 0.5f;
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cx)) / cx;
                float a = Mathf.Clamp01(1f - d);
                px[y * size + x] = new Color(1f, 0.85f, 0.29f, a * a);
            }
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size * 2f);
    }

    /// <summary>金色提示飘字（「反击窗口」/「反击」）：代码生成 TextMesh，上飘淡出（与伤害飘字同层）。</summary>
    void SpawnCounterLabel(string text)
    {
        var go = new GameObject("CounterLabel");
        go.transform.position = transform.position + Vector3.up * 1.45f;
        var tm = go.AddComponent<TextMesh>();
        tm.text = text;
        tm.fontSize = 46;
        tm.characterSize = 0.14f;
        tm.color = new Color(1f, 0.85f, 0.29f, 1f);
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        var font = GameFonts.GetChinese();
        var mr = go.GetComponent<MeshRenderer>();
        if (font != null)
        {
            tm.font = font;
            if (mr != null && font.material != null) mr.sharedMaterial = font.material;
        }
        if (mr != null)
        {
            mr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            mr.sortingOrder = GameConfig.SORT_VFX + 4;
        }
        StartCoroutine(FloatCounterLabel(go));
    }

    /// <summary>提示字上飘淡出协程（0.8s unscaled，战斗收尾不卡）。</summary>
    System.Collections.IEnumerator FloatCounterLabel(GameObject go)
    {
        float t = 0f;
        Vector3 start = go.transform.position;
        while (t < 0.8f)
        {
            t += Time.unscaledDeltaTime;
            go.transform.position = start + Vector3.up * (1.6f * t / 0.8f);
            var tm = go.GetComponent<TextMesh>();
            if (tm != null) tm.color = new Color(1f, 0.85f, 0.29f, Mathf.Clamp01(1f - t / 0.8f));
            yield return null;
        }
        Destroy(go);
    }

    void EnsureAiPolicy()
    {
        string job = null;
        MercRosterDefs.MercRarity rarity = MercRosterDefs.MercRarity.Common;
        if (!string.IsNullOrEmpty(hireId) && MercRosterDefs.TryGetByHireId(hireId, out var byHire))
        {
            job = byHire.JobName;
            rarity = byHire.Rarity;
        }
        else if (MercRosterDefs.TryGetByAssetId(mercId, out var byAsset))
        {
            job = byAsset.JobName;
            rarity = byAsset.Rarity;
        }

        // 【2026-10-23 主人拍板】不再每帧拼 "job|rarity" 字符串比较 key
        //（原实现即使命中缓存也每帧分配 GC），改为 job 引用/内容比较 + rarity 枚举比较。
        if (_aiPolicyReady && _cachedJob == job && _cachedRarity == rarity) return;
        _cachedJob = job;
        _cachedRarity = rarity;
        _aiPolicy = MercAiPolicy.Get(job, rarity);
        _aiPolicyReady = true;
    }

}
