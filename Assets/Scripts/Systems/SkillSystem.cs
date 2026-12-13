using System;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 技能系统：管理技能数值和弹幕特效
/// 技能分为主动技能和被动技能
/// </summary>
public class SkillSystem : Singleton<SkillSystem>, ICombatBoundSingleton
{
    private List<ActiveSkill> _skills = new List<ActiveSkill>();
    private Dictionary<string, float> _cooldowns = new Dictionary<string, float>();

    /// <summary>
    /// 技能数据
    /// </summary>
    [System.Serializable]
    public class ActiveSkill
    {
        public string skillId;
        public string skillName;
        public float baseDamage;        // 基础伤害
        public float damageMultiplier;  // 伤害倍率（基于攻击力）
        public float cooldown;          // 冷却时间
        public SkillType skillType;     // 技能类型
        public int projectileCount;     // 弹幕数量
        public float projectileSpeed;   // 弹幕速度
        public float aoeRadius;         // 范围伤害半径
        /// <summary>AOE / 连锁单次最多命中几个目标；0 = 不限（2026-10-11 削弱天雷裁决：1 星 3 个，每星 +1）。</summary>
        public int aoeMaxTargets;
        /// <summary>本技能的星级伤害步长（覆盖全局 <c>SkillDraftMeta.StarDamageStep</c>）；&lt;=0 = 用全局。</summary>
        public float starDamageStep;
        public Sprite icon;             // 技能图标

        // ===== 治疗 / 增益数值（2026-09-15 加入）=====
        // 以前只有 SkillConfig 上有这些值，星级乘数改不到它们身上，
        // 导致治疗量与增益幅度完全不吃升星。现在搬到这里，由 RunDraftDirector.BuildRunSkill 乘星级。
        public float healBase;          // 治疗：固定值
        public float healPercentOfMax;  // 治疗：目标最大生命的百分比
        public float healAtkMul;        // 治疗：施法者攻击力的倍率
        public AttrType buffAttr;       // 增益属性
        public float buffValue;         // 增益数值（buffIsPercent 时 0.5 = +50%）
        public bool buffIsPercent;
        public float duration;          // 增益持续秒数
    }

    public enum SkillType
    {
        SingleTarget,   // 单体
        Projectile,     // 弹幕
        AOE,            // 范围
        Buff,           // 增益
        Chain,          // 连锁
        MoveAoe         // 移动判定范围（2026-11-05 风龙卷/火龙卷：判定跟锚点走，每目标限 1 次）
    }

    readonly List<string> _cooldownKeyBuffer = new List<string>(8);

    void Update()
    {
        if (_cooldowns.Count == 0) return;

        _cooldownKeyBuffer.Clear();
        foreach (var kv in _cooldowns)
            _cooldownKeyBuffer.Add(kv.Key);

        float dt = Time.deltaTime;
        for (int i = 0; i < _cooldownKeyBuffer.Count; i++)
        {
            string key = _cooldownKeyBuffer[i];
            if (!_cooldowns.TryGetValue(key, out float cd)) continue;
            cd -= dt;
            if (cd <= 0f)
                _cooldowns.Remove(key);
            else
                _cooldowns[key] = cd;
        }
    }

    /// <summary>
    /// 使用技能
    /// <para>registerCooldown=false = 外部自管 CD（小队羁绊主动）：不查也不写本类按 skillId 索引的 CD 字典。
    /// 羁绊技复用佣兵技能 id（SK001 等），若走这里的裸 key，会和佣兵个人技 CD 串味，故由 SquadBondActive 独立计时。</para>
    /// </summary>
    public bool UseSkill(ActiveSkill skill, UnitBase caster, bool registerCooldown = true)
    {
        if (registerCooldown && IsOnCooldown(skill.skillId))
        {
            Debug.Log($"[SkillSystem] {skill.skillName} 冷却中");
            return false;
        }

        if (registerCooldown)
            _cooldowns[CdKey(skill.skillId)] = ApplyCooldownReduce(skill.cooldown);

        switch (skill.skillType)
        {
            case SkillType.SingleTarget:
                ExecuteSingleTarget(skill, caster);
                break;
            case SkillType.Projectile:
                ExecuteProjectile(skill, caster);
                break;
            case SkillType.AOE:
                ExecuteAOE(skill, caster);
                break;
            case SkillType.Buff:
                ExecuteBuff(skill, caster);
                break;
            case SkillType.Chain:
                ExecuteChain(skill, caster);
                break;
            case SkillType.MoveAoe:
                ExecuteMoveAoe(skill, caster);
                break;
        }

        return true;
    }

    private void ExecuteSingleTarget(ActiveSkill skill, UnitBase caster)
    {
        UnitBase target = caster.FindNearestEnemy();
        if (target == null) return;

        float damage = DamageFormula.ApplyCrit(CalculateDamage(skill, caster), caster.attr, out bool isCrit);
        damage = DamageFormula.ApplyAttackerSpecials(damage, caster, target);
        target.TakeDamage(damage, isCrit, false, true, caster.GetVfxFacingDir(), caster);
    }

    private void ExecuteProjectile(ActiveSkill skill, UnitBase caster)
    {
        List<UnitBase> enemies = GetEnemiesInRange(caster, 10f);
        if (enemies.Count == 0 || caster == null) return;

        float damage = CalculateDamage(skill, caster);
        // 【2026-11-01 主人拍板「竞技场对方弓手和我方用同一种子弹」】弹道阵营唯一出口：
        // 竞技场敌方佣兵（projectileVfxAsAlly）的技能弹也取我方套；真怪物照旧 Enemy。
        VfxFaction faction = caster.ResolveProjectileFaction();
        Vector3 firePos = caster.GetFirePosition();

        int vfxDir = caster.GetVfxFacingDir();
        for (int i = 0; i < skill.projectileCount && i < enemies.Count; i++)
        {
            UnitBase target = enemies[i];
            if (target == null || target.isDead) continue;
            float finalDamage = DamageFormula.ApplyCrit(damage, caster.attr, out bool isCrit);
            finalDamage = DamageFormula.ApplyAttackerSpecials(finalDamage, caster, target);
            UnitBase locked = target;
            UnitBase src = caster;
            float dmg = finalDamage;
            bool crit = isCrit;

            if (BattleVFXSystem.Instance != null)
            {
                var cfg = SkillRegistry.Instance != null
                    ? SkillRegistry.Instance.Get(skill.skillId) : null;
                AttackVfxKit kit = SkillNaming.ResolveProjectileKit(cfg, skill.skillId);
                if (caster != null && SkillNaming.IsRangedKit(caster.GetBasicAttackVfxKit())
                    && !SkillNaming.IsRangedKit(kit))
                    kit = caster.GetBasicAttackVfxKit();
                GameObject impactOverride = SkillRegistry.Instance != null
                    ? SkillRegistry.Instance.GetSkillVfxPrefab(skill.skillId) : null;
                // 远程前摇：游侠（P004，且释放者为 Hero）用更大的 0.35，其他远程统一 0.2
                float rangedDelay = SkillNaming.IsRangedKit(kit)
                    ? (caster is Hero && PlayerJobDefs.GetSelected() == PlayerJobId.Ranger
                        ? GameConfig.RANGED_FIRE_RELEASE_DELAY_RANGER
                        : GameConfig.RANGED_FIRE_RELEASE_DELAY)
                    : 0f;
                if (rangedDelay > 0.001f)
                    StartCoroutine(CoRangedSkillProjectile(
                        src, locked, faction, vfxDir, kit, impactOverride, dmg, crit, rangedDelay));
                else
                {
                    Vector3 hitPos = target.GetHitPosition();
                    BattleVFXSystem.Instance.PlaySkillProjectile(
                        faction, firePos, hitPos, vfxDir, locked.transform, kit,
                        impactOverride, 1f, 1f,
                        () =>
                        {
                            if (locked == null || locked.isDead) return;
                            locked.TakeDamage(dmg, crit, false, true, vfxDir, src);
                        }, caster: caster);
                }
            }
            else
            {
                target.TakeDamage(finalDamage, isCrit, false, true, vfxDir, caster);
            }
        }
    }

    IEnumerator CoRangedSkillProjectile(
        UnitBase caster, UnitBase target, VfxFaction faction, int vfxDir,
        AttackVfxKit kit, GameObject impactOverride, float dmg, bool crit, float delay)
    {
        // 前摇内目标可能死亡或被回收：出手前锁死落点与挂点，出弹不因目标失效被吞。
        // 伤害结算由下方 onImpact 的 locked 存亡判断兜住。
        Vector3 lockedHitPos = target.GetHitPosition();
        Transform lockedHitTf = target.transform;

        if (delay > 0.001f)
            yield return new WaitForSeconds(delay);
        if (caster == null || caster.isDead)
            yield break;
        if (BattleVFXSystem.Instance == null)
        {
            // 无飞行体时的纯结算路径：目标已失效就不结算，行为不变。
            if (target != null && !target.isDead)
                target.TakeDamage(dmg, crit, false, true, vfxDir, caster);
            yield break;
        }
        Vector3 from = caster.GetFirePosition();
        Vector3 to = lockedHitPos;
        UnitBase locked = target;
        UnitBase src = caster;
        BattleVFXSystem.Instance.PlaySkillProjectile(
            faction, from, to, vfxDir, lockedHitTf, kit,
            impactOverride, 1f, 1f,
            () =>
            {
                if (locked == null || locked.isDead) return;
                locked.TakeDamage(dmg, crit, false, true, vfxDir, src);
            }, caster: caster);
    }

    private void ExecuteAOE(ActiveSkill skill, UnitBase caster)
    {
        float damage = CalculateDamage(skill, caster);
        // 2026-09-15：落点从「施法者自身」改为「射程内的敌人密集处」。
        // 原来以 caster 为中心取敌人，半径 6~9 —— 游侠/法师/牧师必须走进怪堆才能放 AOE，
        // 也就是「让脆皮冲进怪里」。现在中心敌人必须在攻击距离内：
        // 近战职业落点仍在身边，远程职业可以隔着大半屏砸。
        Vector2 center = PickAoeCenter(caster, skill.aoeRadius);
        List<UnitBase> enemies = GetEnemiesInRangeAt(caster, center, skill.aoeRadius);

        // 【2026-10-11 主人拍板】AOE 命中目标封顶：天雷裁决原本「半径 8 内全体通吃」，
        // 怪一多就是全屏清场 → 改成最多 3 个（表末列 aoeMaxTargets）。
        // 0 = 不限，保持旧行为（别的 AOE 技能填 0，不受影响）。
        // 超额时取**离落点最近**的那几个 —— 让伤害集中在真正被砸中的那一坨，不是随机挑。
        if (skill.aoeMaxTargets > 0 && enemies.Count > skill.aoeMaxTargets)
        {
            enemies.Sort((a, b) =>
                Vector2.Distance(center, a.transform.position)
                    .CompareTo(Vector2.Distance(center, b.transform.position)));
            enemies.RemoveRange(skill.aoeMaxTargets, enemies.Count - skill.aoeMaxTargets);
        }

        int vfxDir = caster.GetVfxFacingDir();
        // 【2026-11-16 主人「被重斩劈死的怪要有击退效果」】只对重斩这一刀加致死击退，其余 AOE 技能行为不变。
        // 运行时 skillId 是 ally_* 别名 → 先求真 id 再比（与触发条件表同口径）。
        bool deathKb = PlayerSkillDefs.ResolveRealSkillId(skill.skillId) == "heavy_cleave";
        // 【2026-11-24 主人拍板】技能命中 >=3 目标时补一次震屏：AOE 清场的爽点放大。
        // 只我方施法者触发，单/双目标不震（避免每下都晃）；触发频率 = 技能释放次数，天然稀疏。
        int aoeHitCount = enemies.Count;
        foreach (var enemy in enemies)
        {
            float finalDamage = DamageFormula.ApplyCrit(damage, caster.attr, out bool isCrit);
            finalDamage = DamageFormula.ApplyAttackerSpecials(finalDamage, caster, enemy);
            enemy.TakeDamage(finalDamage, isCrit, false, true, vfxDir, caster);
            // 【2026-11-24】重斩命中打断读条：复用上方 heavy_cleave 判定（deathKb），
            // 只在目标攒槽期生效（TryInterruptCast 内部判 _hpSkillCharging / _skillEnergy>0），其余空操作、不惩罚。
            if (deathKb) enemy.TryInterruptCast();
            // 这一刀打死的才击退；方向从 AOE 落点往外推，落点重合时回退施法者朝向。
            if (deathKb && enemy.isDead)
            {
                float kbDir = Mathf.Sign(enemy.transform.position.x - center.x);
                if (Mathf.Abs(kbDir) < 0.5f) kbDir = caster.GetVfxFacingDir();
                enemy.ApplyDeathKnockback(kbDir, GameConfig.HEAVY_CLEAVE_DEATH_KNOCKBACK);
            }
        }
        // 【2026-11-24 主人拍板】AOE 命中 >=3 目标 -> 震一次屏（只我方施法者）。
        if (aoeHitCount >= 3 && caster != null && caster.isAlly)
            CombatJuice.Shake(0.15f, 0.22f);
    }

    private void ExecuteBuff(ActiveSkill skill, UnitBase caster)
    {
        // Buff类技能：给自身加临时属性
        // 2026-09-29：按施法者自己的伤害类型分流（Hero 走职业、Merc 走武器），
        // 否则法师/牧师的加攻 buff 打在物攻上 = 白加。
        BattleManager.Instance.tempBuffs.Add(new AttrBonusData
        {
            attrType = (caster != null && caster.IsMagicDamageDealer()) ? AttrType.MagicAttack : AttrType.Attack,
            value = skill.damageMultiplier,
            isPercent = true
        });
        Hero.Instance.RecalcAttr();
    }

    private void ExecuteChain(ActiveSkill skill, UnitBase caster)
    {
        float damage = CalculateDamage(skill, caster);
        // 以前硬编码 8f，不吃表里的 aoeRadius —— thunder_chain 只是恰好也是 8，
        // 别的连锁技填了半径也不会生效。改成读表，没填才回退 8。
        float radius = skill.aoeRadius > 0f ? skill.aoeRadius : 8f;
        Vector2 center = PickAoeCenter(caster, radius);
        List<UnitBase> enemies = GetEnemiesInRangeAt(caster, center, radius);

        // 连锁伤害递减
        float chainMultiplier = 1f;
        int vfxDir = caster.GetVfxFacingDir();
        foreach (var enemy in enemies)
        {
            float finalDamage = DamageFormula.ApplyCrit(damage, caster.attr, out bool isCrit) * chainMultiplier;
            finalDamage = DamageFormula.ApplyAttackerSpecials(finalDamage, caster, enemy);
            enemy.TakeDamage(finalDamage, isCrit, false, true, vfxDir, caster);
            chainMultiplier *= 0.6f; // 每次连锁递减40%
            if (chainMultiplier < 0.2f) break;
        }
    }

    /// <summary>
    /// 移动判定 AOE（2026-11-05 主人拍板「风龙卷是移动的，所有范围也是移动的」）。
    /// 伤害在这里先算好（含攻击基底），生成 MoveAoeExecutor 锚点后由其周期性重叠检测结算（每目标限 1 次）。
    /// VFX 不在这里播：由 MoveAoeExecutor 挂在移动锚点上随行，SkillCastService 对 MoveAoe 跳过 PlaySkillVfx。
    /// </summary>
    private void ExecuteMoveAoe(ActiveSkill skill, UnitBase caster)
    {
        float damage = CalculateDamage(skill, caster);
        MoveAoeExecutor.Spawn(skill, caster, damage);
    }

    /// <summary>
    /// 计算技能伤害
    /// </summary>
    private float CalculateDamage(ActiveSkill skill, UnitBase caster)
    {
        if (skill == null || caster == null || caster.attr == null) return DamageFormula.MinDamage;
        // 2026-09-29：伤害类型与普攻/扣防口径一致 —— 魔法单位取 MagicAttack 作基底，
        // 否则法师/牧师的技能伤害会被锁死在 baseDamage（攻击力全在 MagicAttack 上）。
        return DamageFormula.BuildSkillBase(skill.baseDamage, skill.damageMultiplier, caster.attr, caster.IsMagicDamageDealer());
    }

    /// <summary>
    /// 获取范围内的敌人（以施法者自身为中心）。旧接口，仅供不想改落点的调用点使用。
    /// </summary>
    private List<UnitBase> GetEnemiesInRange(UnitBase caster, float range)
    {
        return GetEnemiesInRangeAt(caster, caster != null ? (Vector2)caster.transform.position : Vector2.zero, range);
    }

    /// <summary>以指定坐标为中心取敌人。</summary>
    private List<UnitBase> GetEnemiesInRangeAt(UnitBase caster, Vector2 center, float range)
    {
        List<UnitBase> enemies = new List<UnitBase>();
        if (caster == null) return enemies;
        var enemyList = caster.isAlly ? BattleManager.Instance.monsters : BattleManager.Instance.allyUnits;
        if (enemyList == null) return enemies;

        foreach (var enemy in enemyList)
        {
            if (enemy == null || enemy.isDead) continue;
            if (!GameConfig.IsInCombatViewport(enemy)) continue;
            float dist = Vector2.Distance(center, enemy.transform.position);
            if (dist <= range)
                enemies.Add(enemy);
        }
        return enemies;
    }

    /// <summary>
    /// AOE / 连锁的落点：在施法者攻击距离内，挑一个覆盖敌人最多的敌人位置。
    /// 2026-09-15 新增。之前直接用施法者自身坐标，导致远程职业必须贴脸才能放 AOE。
    /// 取不到任何合法中心时回退到自身（保持旧行为，不会打空）。
    /// </summary>
    private Vector2 PickAoeCenter(UnitBase caster, float radius)
    {
        if (caster == null) return Vector2.zero;
        Vector2 self = caster.transform.position;

        float reach = GetCasterReach(caster);
        float maxDist = reach > 0f ? reach : radius;

        var enemyList = caster.isAlly ? BattleManager.Instance.monsters : BattleManager.Instance.allyUnits;
        if (enemyList == null || enemyList.Count == 0) return self;

        Vector2 best = self;
        int bestCount = 0;
        float bestDist = float.MaxValue;

        for (int i = 0; i < enemyList.Count; i++)
        {
            var e = enemyList[i];
            if (e == null || e.isDead) continue;
            if (!GameConfig.IsInCombatViewport(e)) continue;

            Vector2 c = e.transform.position;
            float d = Vector2.Distance(self, c);
            if (d > maxDist) continue;

            int n = 0;
            for (int j = 0; j < enemyList.Count; j++)
            {
                var o = enemyList[j];
                if (o == null || o.isDead) continue;
                if (Vector2.Distance(c, o.transform.position) <= radius) n++;
            }

            // 覆盖敌人数优先；一样多时取离自己近的那个（近战不会因为"最密集"而跑偏）
            if (n > bestCount || (n == bestCount && d < bestDist))
            {
                bestCount = n;
                best = c;
                bestDist = d;
            }
        }
        return best;
    }

    /// <summary>
    /// 施法者的攻击距离（世界单位）。用于限制 AOE 落点别超出手够得着的地方。
    /// 我方统一按当前所选职业取（佣兵与玩家射程量级接近，误差可接受）；
    /// 敌方返回 0 → 走 radius 兜底，等价于旧行为。
    /// </summary>
    private static float GetCasterReach(UnitBase caster)
    {
        if (caster == null || !caster.isAlly) return 0f;
        return AttackRangeTable.GetJobWorld(PlayerJobDefs.GetSelected());
    }

    /// <summary>
    /// 按索引使用技能（供UI按钮调用）
    /// </summary>
    public bool UseSkill(int index)
    {
        if (index < 0 || index >= _skills.Count) return false;
        UnitBase caster = Hero.Instance;
        if (caster == null) return false;
        return UseSkill(_skills[index], caster);
    }

    /// <summary>
    /// 添加技能
    /// </summary>
    public void AddSkill(ActiveSkill skill)
    {
        if (skill != null) _skills.Add(skill);
    }

    /// <summary>
    /// 获取已装备技能列表
    /// </summary>
    public List<ActiveSkill> GetSkills() => _skills;

    // ============================================================
    // 玩家本局携带技能（局内构筑：0..N 个，各自独立冷却）
    // ============================================================

    private readonly List<ActiveSkill> _playerSkills = new List<ActiveSkill>();

    /// <summary>玩家本局携带的主动技（0 号为职业初始技）。</summary>
    public List<ActiveSkill> GetPlayerSkills() => _playerSkills;

    public void SetPlayerSkills(List<ActiveSkill> skills)
    {
        _playerSkills.Clear();
        if (skills == null) return;
        for (int i = 0; i < skills.Count; i++)
            if (skills[i] != null) _playerSkills.Add(skills[i]);
    }

    [Obsolete("语义陷阱：误调用会直接清空玩家技能列表。2026-09-26 已确认零调用，若真需要请走显式的技能管理入口。")]
    public void ClearPlayerSkills() => _playerSkills.Clear();

    /// <summary>取第一个不在冷却中的玩家技能；全部冷却中返回 null。</summary>
    public ActiveSkill GetReadyPlayerSkill()
    {
        for (int i = 0; i < _playerSkills.Count; i++)
        {
            var s = _playerSkills[i];
            if (s == null) continue;
            if (!IsOnCooldown(s.skillId)) return s;
        }
        return null;
    }

    public bool HasReadyPlayerSkill() => GetReadyPlayerSkill() != null;

    /// <summary>玩家技能冷却比例 0~1（1=冷却中，用于技能条填充）。</summary>
    public float GetPlayerSkillCooldownRatio(int index)
    {
        if (index < 0 || index >= _playerSkills.Count) return 0f;
        var s = _playerSkills[index];
        if (s == null || s.cooldown <= 0.01f) return 0f;
        float remain = GetCooldownRemaining(s.skillId);
        return Mathf.Clamp01(remain / s.cooldown);
    }

    public bool IsOnCooldown(string skillId)
    {
        string key = CdKey(skillId);
        return _cooldowns.ContainsKey(key) && _cooldowns[key] > 0;
    }

    /// <summary>
    /// 冷却键归一化（2026-10-10）：玩家技能的运行时 <c>ActiveSkill.skillId</c> 是 ally_* 别名
    /// （<see cref="PlayerSkillTable.BuildRuntimeConfig"/> 写进去的，VFX 需要），
    /// 而耗蓝表 / 触发条件 / 本类的冷却键统一用玩家<b>真 id</b>。
    /// 这里归一化，保证「写入方（SkillCastService 传真 id）」与「读取方（UI / FindReadySkillSlot 传别名）」
    /// 落在同一个键上 —— 否则 UI 转的圈和真实冷却是两套，或者干脆永远读不到冷却。
    /// 佣兵 / 怪物技能 id 在 PlayerSkillDefs 里查不到 → 原样返回，行为不变。
    /// </summary>
    static string CdKey(string skillId) => PlayerSkillDefs.ResolveRealSkillId(skillId);

    /// <summary>
    /// 外部登记冷却。Buff/治疗类玩家技能不走 <see cref="UseSkill"/>（走 BattleManager 的兜底分支），
    /// 冷却必须在这里补上，否则同一增益会随能量反复刷屏。
    /// </summary>
    public void RegisterCooldown(string skillId, float seconds)
    {
        if (string.IsNullOrEmpty(skillId) || seconds <= 0f) return;
        // 与 UseSkill 同样享受冷却缩减（Buff/治疗类走这条路，不进 UseSkill）
        _cooldowns[CdKey(skillId)] = ApplyCooldownReduce(seconds);
    }

    /// <summary>
    /// 把「冷却缩减」真正应用到冷却时长上。
    /// 来源：天赋 R10（AttrSystem.SkillCooldown）+ 装备词缀（ArmorAffixSystem/WeaponAffixSystem 都会写 CooldownReduce）。
    /// 之前这两个来源写进了属性却<b>没有任何地方读取</b> —— 点了天赋看不到变化，问题就在这里。
    /// 读取英雄属性：佣兵技能也走 SkillSystem，所以佣兵同样会吃到（与文案不冲突，属可接受范围）。
    /// </summary>
    public float ApplyCooldownReduce(float baseCooldown)
    {
        if (baseCooldown <= 0f) return baseCooldown;
        var hero = Hero.Instance;
        float reduce = hero != null && hero.attr != null
            ? hero.attr.GetAttr(AttrType.CooldownReduce)
            : 0f;
        reduce = Mathf.Clamp(reduce, 0f, GameConfig.SKILL_COOLDOWN_REDUCE_CAP);
        return baseCooldown * (1f - reduce);
    }

    public float GetCooldownRemaining(string skillId)
    {
        return _cooldowns.TryGetValue(CdKey(skillId), out var cd) ? Mathf.Max(0, cd) : 0;
    }

    /// <summary>
    /// 按槽位取玩家技能的<b>剩余冷却秒数</b>（不是比例）。
    /// HUD 的冷却文字要显示 "7.3s" 这种真秒数，用 GetPlayerSkillCooldownRatio 会把 0~1 的比例当秒打出来。
    /// </summary>
    public float GetPlayerSkillCooldownRemaining(int index)
    {
        if (index < 0 || index >= _playerSkills.Count) return 0f;
        var s = _playerSkills[index];
        return s == null ? 0f : GetCooldownRemaining(s.skillId);
    }

    /// <summary>
    /// 按槽位取玩家技能的<b>总冷却时长</b>（秒），与写入冷却同一口径走 ApplyCooldownReduce，
    /// 保证「剩余/总时长」比例不失真。HUD 的冷却遮罩用这个算填充比例。
    /// </summary>
    public float GetPlayerSkillCooldownTotal(int index)
    {
        if (index < 0 || index >= _playerSkills.Count) return 0f;
        var s = _playerSkills[index];
        return s == null ? 0f : ApplyCooldownReduce(s.cooldown);
    }

    /// <summary>清掉玩家所有技能的冷却（教程钩子：保证玩家立刻能看到技能依次放出来）。</summary>
    public void ClearPlayerSkillCooldowns()
    {
        for (int i = 0; i < _playerSkills.Count; i++)
        {
            var s = _playerSkills[i];
            if (s == null || string.IsNullOrEmpty(s.skillId)) continue;
            _cooldowns.Remove(CdKey(s.skillId));
        }
    }
}
