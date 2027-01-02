using UnityEngine;

/// <summary>
/// 玩家 / 佣兵主动技施放。BattleManager 只接线与扣能量。
/// 佣兵分派走 <see cref="MercSkillExecutor"/>（表 Category/Target/Formula），无 SK### if。
/// 玩家战斗数走 player_skills Cook 表，不读 Ally SO 的伤害/治疗/Buff。
/// </summary>
public sealed class SkillCastService
{
    readonly BattleManager bm;

    public SkillCastService(BattleManager host)
    {
        bm = host;
    }

    Hero hero => bm.hero;
    System.Collections.Generic.List<UnitBase> allyUnits => bm.allyUnits;
    System.Collections.Generic.List<UnitBase> monsters => bm.monsters;
    BattleRunStats RunStats => bm.RunStats;

    void RecordAllyHeal(UnitBase healer, float amount) => bm.RecordAllyHeal(healer, amount);


    // ============================================================
    // 玩家技能释放（由头像点击触发）
    // ============================================================

    /// <summary>
    /// 释放玩家技能（自动链唯一出口）。
    /// 【2026-12-24 主人拍板「不要可调整顺序的设定了 技能满足条件就可以释放」】
    /// 不再有「槽序=优先级」：按固定槽序逐个尝试所有满足条件的携带技能槽（冷却好 + 触发条件满足 + 蓝够），
    /// 某个槽因场上无目标 / 治疗满血等被拒绝时继续试下一个，
    /// 避免靠前的槽卡住后面已经满足条件的技能。任意两次释放仍受 PLAYER_SKILL_GCD 限制（每次只放一个）。
    /// 【2026-12-24 主人拍板「职业技能也是玩家手动释放」】职业技能（槽 0）不进自动链，
    /// 只由玩家点击技能栏槽 0（TryUsePlayerSkillSlot(slot, manual: true)）手动施放。
    /// </summary>
    public bool TryUsePlayerSkill()
    {
        var sys = SkillSystem.Instance;
        if (sys == null) return false;
        var skills = sys.GetPlayerSkills();
        if (skills == null) return false;
        int count = Mathf.Min(bm.playerSkillEnergy.Length, skills.Count);
        for (int i = 0; i < count; i++)
        {
            var s = skills[i];
            if (s != null && RunLoadout.IsCareerSkillId(s.skillId)) continue;
            if (!bm.IsPlayerSkillSlotReady(i)) continue;
            if (TryUsePlayerSkillSlot(i)) return true;
        }
        return false;
    }

    /// <summary>释放指定技能槽的技能（slot 来自 BattleManager.FindReadySkillSlot / IsPlayerSkillSlotReady）。</summary>
    public bool TryUsePlayerSkillSlot(int slot, bool manual = false)
        => TryUsePlayerSkillSlot(slot, manual, out _);

    /// <summary>
    /// 手动点击释放入口：失败时通过 <paramref name="failReason"/> 回传具体原因，供 UI 给明确提示。
    /// 【2026-12-28 主人拍板】放不出去不再一律弹技能详情，改为提示原因。
    /// </summary>
    public bool TryUsePlayerSkillSlot(int slot, bool manual, out string failReason)
    {
        // 【2026-11-18】读条期间施法独占：任何技能都点不动（防攻击技插队抢在奶前出特效/左侧条）。
        // 读条本身由 HealCastBar 推进，committed 重入走 Internal 不吃这道闸。
        if (HealCastBar.IsCasting(hero))
        {
            failReason = "正在读条，稍等一下";
            return false;
        }
        return TryUsePlayerSkillSlotInternal(slot, false, manual, out failReason);
    }

    /// <summary>
    /// 治疗技读条重入口：committed=true 表示读条已满、本次为真结算，直接落到下方扣蓝与特效段；
    /// committed=false 是首次点击，走满所有闸后启动读条，读满回调再以 true 重入。
    /// </summary>
    bool TryUsePlayerSkillSlotInternal(int slot, bool committed, bool manual, out string failReason)
    {
        failReason = null;
        if (slot < 0) { failReason = "技能槽无效"; return false; }
        // 纯冷却制下不再看能量（PLAYER_SKILL_USE_ENERGY 置 true 可退回原行为）
        if (GameConfig.PLAYER_SKILL_USE_ENERGY && bm.GetPlayerSkillEnergy(slot) < 0.99f)
        { failReason = "技能能量不足"; return false; }
        // 权威闸：早退闸只在 PlayerSkillPassive 里，任何别的调用方都必须在这里被挡住，
        // 保证任意两次玩家技能释放至少隔 GameConfig.PLAYER_SKILL_GCD 秒（短公共 CD，防连放）。
        // 【2026-12-28】与技能自身冷却区分文案，玩家能看出是「公共 CD」还是「这个技能还在转」。
        if (!bm.IsPlayerSkillGcdReady) { failReason = "技能公共冷却中，稍等片刻"; return false; }
        if (hero == null || hero.isDead) { failReason = "当前无法释放技能"; return false; }

        // 严格按槽取技能：取不到就本次不放（不放别的技能替补，避免清错能量）
        var skill = ResolvePlayerSkillAt(slot);
        if (skill == null) { failReason = "这一格还没有技能"; return false; }

        // 【2026-11-24】手动链补冷却检查（single source of truth）：自动链走 FindReadySkillSlot
        // 已先查过 IsOnCooldown 才选中槽位；手动链（BattleManager.TryUsePlayerSkillAt）跳过了它，
        // 直接进这里 → 点冷却中的技能会绕过 CD：攻击技走 fallback 打假释放 + 上 GCD，治疗/buff 技
        // 更是直接绕过冷却生效。这里统一拦截：冷却中直接返回 false，由调用方退回弹技能详情。
        // （治疗读条重入口 committed=true 时冷却尚未注册，本检查不拦它，结算后才在下方 RegisterCooldown。）
        if (SkillSystem.Instance != null && SkillSystem.Instance.IsOnCooldown(skill.skillId))
        { failReason = $"「{skill.skillName}」冷却中"; return false; }

        // 2026-10-10：运行时 skillId 是 ally_* 别名（SkillRegistry 按别名索引 VFX）。
        // 查表（耗蓝/触发/冷却）一律用真 id，只有下面 PlaySkillVfx 继续用别名。
        string realId = PlayerSkillDefs.ResolveRealSkillId(skill.skillId);

        // 【2026-12-24 主人拍板】槽 0 = 玩家职业技能（career_charge / career_scatter / career_orb）：
        // 演出与伤害走 CareerSkillExecutor（不走通用 UseSkill，否则破阵冲锋/散射/大法球会退化成普通 AOE）；
        // 冷却按真 id 注册进 SkillSystem，供底部槽倒计时遮罩与 FindReadySkillSlot 的 IsOnCooldown 共用。
        var jobDef = PlayerJobDefs.Get(PlayerJobDefs.GetSelected());
        if (!string.IsNullOrEmpty(jobDef.CareerSkillId) && realId == jobDef.CareerSkillId)
        {
            if (CareerSkillExecutor.IsCharging) { failReason = "冲锋中暂不能释放"; return false; }
            if (!CareerSkillExecutor.Cast(hero, jobDef.Id, realId))
            { failReason = "当前无法释放职业技能"; return false; }
            if (SkillSystem.Instance != null)
                SkillSystem.Instance.RegisterCooldown(realId, skill.cooldown);
            bm.ArmPlayerSkillGcd();
            TutorialDirector.Instance?.NotifyPlayerSkillUsed();
            Debug.Log($"[BattleManager] 职业技能释放: {skill.skillName} ({realId})");
            return true;
        }

        // 【2026-11-28 主人拍板「所有技能都走 CD」】玩家技能同样只走冷却：
        // 不再查耗蓝、不再因蓝不足拒绝释放（原 MpCostOf + TrySpendPlayerMp 两道闸整段删除）。
        UnitBase healTarget = null;
        bool isHeal = IsHealSkill(skill);
        bool isBuff = skill.skillType == SkillSystem.SkillType.Buff;

        // 2026-10-18 主人拍板：攻击技在场上没有目标时不释放 ——
        // 不扣蓝、不进冷却、不播特效；治疗/增益/圣盾护盾类目标是自己人，不受此限。
        // 判空用 FindNearestEnemy（带索敌范围/屏幕过滤），与 SkillSystem 结算时的索敌同口径，屏外怪不算目标。
        // 【2027-01-02 主人「释放技能自动识别怪的方向，移动后也不往反方向放」】
        // 摇杆移动后朝向残留在最后一次移动方向（Hero.cs 摇杆分支只写 facingDir 不看怪），
        // 技能链路（SkillSystem.UseSkill / 尾部 PlaySkillVfx / fallback）全读 GetVfxFacingDir，
        // 原样放就往反方向出。这里释放瞬间按最近怪的方位转身一次（Face 无死区，出手前纠偏），
        // 一处转身全链路生效；治疗/增益/圣盾目标是自己人，不转身。
        UnitBase playerAtkTarget = null;
        if (!isHeal && !isBuff && realId != "holy_barrier")
        {
            playerAtkTarget = hero.FindNearestEnemy();
            if (playerAtkTarget == null)
            {
                failReason = "场上没有可攻击的目标";
                Debug.Log($"[SkillCast] 场上无目标，攻击技 {skill.skillName} ({realId}) 不释放（不扣蓝不进冷却）");
                return false;
            }
            hero.Face(UnitBase.GetCombatX(playerAtkTarget) >= UnitBase.GetCombatX(hero) ? 1 : -1);
        }
        // 2026-10-21 主人拍板：治疗技也给玩家上残血闸 —— 全员血量 ≥92% 且没有待救的引导眩晕
        // 佣兵时不放：不扣蓝、不进冷却、不播特效（与佣兵治疗 :174 的 0.92 闸同口径）。
        // 必须放在 TrySpendPlayerMp 之前，挡住时一分蓝都不动。
        if (isHeal)
        {
            var stunMerc = FindPreferredHealTarget() as Mercenary;
            if ((stunMerc == null || !stunMerc.TutorialStunned) && !AllyBelowHpRatio(0.92f))
            {
                failReason = "全员血量充足，无需治疗";
                Debug.Log($"[SkillCast] 全员接近满血，治疗技 {skill.skillName} ({realId}) 不释放（不扣蓝不进冷却）");
                return false;
            }
        }
        // 【2026-11-18 主人拍板】治疗技读满 1 秒才结算：扣蓝 / 回血 / CD / 特效 / 左侧通知全部延到读满后。
        // 首次点击（committed=false）启动读条；读满回调以 committed=true 重入，跳过本段直接落原结算。
        // 读条期间施法者定身（HealCastBar.IsCasting 挡移动）、禁再点技能（挡重入）。
        // 眩晕/死亡/切关导致读条取消 → 回调不触发 → 不扣蓝、不进 CD、不出特效。
        // 【2026-12-18 主人拍板】手动点击（manual=true）免读条、点了立即回血；自动链（manual=false）照旧读条。
        if (isHeal && GameConfig.HEAL_CAST_SEC > 0f && !committed && !manual)
        {
            if (HealCastBar.IsCasting(hero)) { failReason = "正在读条，稍等一下"; return false; }
            HealCastBar.Begin(hero, () =>
            {
                // 读满这一帧复核：人没了 / 切关 / 又被眩晕 → 结算作废（回调仍在则条未取消，这里再兜一层）。
                if (hero == null || hero.isDead || hero.IsStunned) return;
                TryUsePlayerSkillSlotInternal(slot, true, manual, out _);
            });
            return true;
        }
        // 【2026-11-28】纯 CD 制：不再扣玩家蓝

        // 2026-09-26 主人拍板：holy_barrier 改为「抵扣型护盾」——先扣盾、再扣血，不再走防御+35% buff 分支。
        // 【2026-11-12 主人拍板】只给玩家自己上盾（每次受伤抵 75%），与佣兵 SK008 全队盾分成两层、互不覆盖；
        // 不再走 ApplyTeamShieldBuff（那条路会给全队挂盾，且和塔克共用同一层被后放覆盖）。
        // 2026-10-10：ratio/duration 改读 player_skills 表（buffValue / duration），不再写死 GameConfig 常量
        // ——写死时改 CSV 不生效，而且它是 6 个技能里唯一升星只减 CD、护盾量与时长纹丝不动的。
        // 口径与其它增益技一致：优先用本局构筑算好的 skill.buffValue / skill.duration
        // （RunDraftDirector.BuildRunSkill 已乘过 StarBuffMul / 星级流派亲和 / StarDurationMul），
        // 取不到才回退表里原始值；连表都没有才回退 GameConfig 常量（仅作缺表兜底）。
        if (realId == "holy_barrier")
        {
            var barrierDef = PlayerSkillDefs.GetById(realId);
            if (barrierDef == null)
                Debug.LogError($"[SkillCast] holy_barrier 在 player_skills 里查不到（id={realId}）→ 回退 GameConfig 常量");
            float shieldRatio = skill.buffValue > 0f
                ? skill.buffValue
                : (barrierDef != null ? barrierDef.buffValue : GameConfig.HOLY_BARRIER_SHIELD_RATIO);
            float shieldDuration = skill.duration > 0f
                ? skill.duration
                : (barrierDef != null ? barrierDef.duration : GameConfig.HOLY_BARRIER_SHIELD_DURATION);
            ApplyPlayerSelfShield(shieldRatio, shieldDuration, GameConfig.HOLY_BARRIER_SHIELD_ABSORB);
            PlayShieldVfxForSelf(skill.skillId);
        }
        else if (isHeal)
        {
            healTarget = FindPreferredHealTarget();
            ExecuteAllySkillFallback(hero, skill, healTarget);
        }
        else
        {
            bool ok = !isBuff
                && SkillSystem.Instance != null
                && SkillSystem.Instance.UseSkill(skill, hero);
            if (!ok)
                ExecuteAllySkillFallback(hero, skill);
        }

        // Buff / 治疗类不走 SkillSystem.UseSkill，冷却在此补齐，避免随能量反复刷屏。
        // 2026-10-10：冷却键用真 id —— 与 SkillSystem / UI（BattleUI.Skills.cs）/ 触发条件同一套键。
        if ((isHeal || isBuff) && SkillSystem.Instance != null
            && !SkillSystem.Instance.IsOnCooldown(realId))
            SkillSystem.Instance.RegisterCooldown(realId, skill.cooldown);

        Vector3 vfxPos = healTarget != null ? healTarget.GetHitPosition() : hero.GetHitPosition();
        Transform vfxAttach = healTarget != null ? healTarget.transform : hero.transform;
        // 星落是定点大范围 AOE：特效落在伤害一侧（最近敌人，与上方索敌闸同口径），不钉在施法者身上
        if (realId == "starfall")
        {
            UnitBase starfallTarget = hero.FindNearestEnemy();
            if (starfallTarget != null)
            {
                vfxPos = starfallTarget.GetHitPosition();
                vfxAttach = null;
            }
        }
        // VFX 仍走别名：SkillRegistry 是按 SO 装配的 ally_* id 索引特效的，换成真 id 会丢特效。
        // 移动判定 AOE（MoveAoe）：VFX 由 MoveAoeExecutor 挂在移动锚点上随行，不在这里钉在施法者身上
        if (realId != "holy_barrier" && skill.skillType != SkillSystem.SkillType.MoveAoe)
            SkillRegistry.Instance?.PlaySkillVfx(skill.skillId, vfxPos, true, hero.GetVfxFacingDir(), vfxAttach);

        // #region agent log
        DebugAgentLog.Log("H5", "BattleManager.TryUsePlayerSkill", "skill_vfx_facing",
            $"{{\"facingDir\":{hero.facingDir},\"vfxDir\":{hero.GetVfxFacingDir()},\"scaleX\":{hero.transform.localScale.x:F3},\"skill\":\"{realId}\"}}");
        // #endregion

        // V6：只清这一个技能槽的能量，其它槽照保留（纯冷却制下这步不生效）
        if (GameConfig.PLAYER_SKILL_USE_ENERGY)
        {
            bm.SetPlayerSkillEnergy(slot, 0f);
            BattleUI.Instance?.UpdateSkillEnergy(0, bm.PlayerSkillEnergyPeak);
        }
        // 上膛：接下来 PLAYER_SKILL_GCD 秒内不再放下一个技能
        bm.ArmPlayerSkillGcd();
        TutorialDirector.Instance?.NotifyPlayerSkillUsed();
        // 左侧技能释放通知：图标走本局技能 id（realId），名字取运行时技能名
        SkillCastNotifyController.PushPlayerSkill(realId, skill.skillName);
        Debug.Log($"[BattleManager] 玩家技能释放: {skill.skillName} ({realId}) → {(healTarget != null ? healTarget.name : "default")}");
        return true;
    }


    /// <summary>
    /// 治疗类主动技「有人需要奶吗」——结算闸与读条前预判共用的<b>唯一出口</b>。
    /// 【2026-11-25 主人报「路加站着不动、头顶条一截一截退涨」】原来这道闸只在读满 1 秒后的结算里判：
    /// 满血 → 返回 false → CD 不进 → 0.25 秒重试 → 又读 1 秒，头顶条无限重来，每轮还白扣一次蓝。
    /// 现在读条前先问一句，没人需要奶就根本不启动读条。
    /// </summary>
    public bool MercHealHasPatient(Mercenary merc)
    {
        if (merc == null || merc.isDead) return false;
        var healTarget = merc.isAlly ? FindPreferredHealTarget() : FindLowestHpEnemyTeammate(merc);
        return MercHealWorth(merc, healTarget);
    }

    /// <summary>治疗结算口径：目标正在引导眩晕待救，或施法方队伍有人 &lt; 92% 血。</summary>
    bool MercHealWorth(Mercenary merc, UnitBase healTarget)
    {
        var stunMerc = healTarget as Mercenary;
        if (stunMerc != null && stunMerc.TutorialStunned) return true;
        return merc.isAlly ? AllyBelowHpRatio(0.92f) : EnemyTeammateBelowHpRatio(merc, 0.92f);
    }

    /// <summary>佣兵主动技施放入口（自动/手动共用）</summary>
    /// <remarks>
    /// 分派只看 merc_skills 的 Category / TargetType / Formula（<see cref="MercSkillExecutor"/>）。
    /// 禁止再加 <c>if (skillId == "SKxxx")</c>。
    /// </remarks>
    public bool TryCastMercActiveSkill(Mercenary merc, string skillId, bool manual, bool bondCast = false)
    {
        if (merc == null || merc.isDead || string.IsNullOrEmpty(skillId)) return false;
        // 眩晕/被控期间禁止施放主动技（含引导「原地眩晕」的引导佣兵 H003 塔克：TutorialStunned）
        if (merc.IsStunned || merc.TutorialStunned) return false;
        if (MercSkillTable.IsPassive(skillId)) return false;
        // 2026-09-26 主人拍板：传奇限定类技能（适用佣兵稀有度=传奇）只对传奇佣兵生效。
        // 配置驱动：读 merc_skills 表「适用佣兵稀有度」列 + 佣兵实际稀有度，无需在技能逻辑里硬编码。
        // 【2026-12-13 羁绊主动】bondCast=true 时跳过稀有度门槛：羁绊配方只认职位组合、白卡也能凑成，
        // 主动技是「小队借这一招」而非佣兵个人的，施法载体是谁不构成门槛（SK003/SK008/SK013 要求稀有及以上）。
        if (!bondCast && !MercSkillTable.MercCanUseSkill(merc.mercId, skillId))
        {
            Debug.LogWarning($"[SkillCast] 佣兵 {merc.mercId} 稀有度不满足技能 {skillId} 的适用门槛，跳过施放");
            return false;
        }

        // 【2026-12-13 羁绊主动】bondCast 时数值锁定技能表原值，不吃施法载体的个人成长档
        // （羁绊强度由配方/技能表决定，与「恰好谁活着当代价载体」解耦）。
        var skill = bondCast ? ResolveSkill(skillId, null) : ResolveSkill(skillId, merc);   // 【2026-10-23 施工单 T5】把 merc 传进去，按强化档乘效果数值
        if (skill == null) return false;

        UnitBase healTarget = null;
        bool skipTailVfx = false;
        var kind = MercSkillExecutor.Resolve(skillId);
        if (kind == MercSkillExecutor.Kind.HealSingle || kind == MercSkillExecutor.Kind.HealTeam)
        {
            // 【2026-10-30 竞技场】敌方佣兵牧师只奶敌方队友（bm.monsters 里的敌方佣兵），不许奶玩家；
            // 满血空放闸同理只看敌方队伍。己方路径一行不动（isAlly 分支新增）。
            bool enemyCaster = !merc.isAlly;
            healTarget = enemyCaster ? FindLowestHpEnemyTeammate(merc) : FindPreferredHealTarget();
            // 全员接近满血且无人眩晕待救时，不空放治疗。
            // 【2026-11-25】判定抽成 MercHealWorth：读条前的预判（MercSkillCaster）吃同一口径，不各写一份 0.92。
            if (!MercHealWorth(merc, healTarget)) return false;
            float atk = merc.attr != null ? merc.attr.GetAttr(AttrType.Attack) : 0f;
            var cfg = SkillRegistry.Instance?.Get(skillId);
            float mul = MercSkillExecutor.HealAtkMul(cfg);
            if (kind == MercSkillExecutor.Kind.HealTeam)
            {
                ApplyHealToTeam(atk * mul, merc, enemyCaster);
                PlayHealVfxForTeam(skillId, merc, enemyCaster);
                skipTailVfx = true;
            }
            else
                ApplyHealToUnit(healTarget ?? merc, atk * mul, merc);
            if (merc.PassiveRunner != null)
                merc.PassiveRunner.OnOwnerHealed(atk * mul);
        }
        else if (kind == MercSkillExecutor.Kind.SelfDefBuff)
        {
            if (merc.PassiveRunner != null)
                merc.PassiveRunner.ApplySelfDefBuff(MercSkillExecutor.SelfDefDuration(skillId));
            SkillRegistry.Instance?.PlaySkillVfx(skillId, merc.GetHitPosition(), true, merc.GetVfxFacingDir(), merc.transform);
            skipTailVfx = true;
        }
        else if (kind == MercSkillExecutor.Kind.TeamShield)
        {
            // 【2026-10-30 竞技场】护盾目标 = 玩家方全体，敌方佣兵不放（直接返回 false 不扣蓝不进冷却）
            // 【2026-11-12】塔克 SK008 仍是全队盾（10%/6s/100%），与玩家圣盾壁垒（仅自己/35%/5s/75%）两层独立。
            if (!merc.isAlly) return false;
            MercSkillExecutor.TeamShieldParams(skillId, out float ratio, out float duration);
            ApplyTeamShieldBuff(ratio, duration, GameConfig.MERC_TEAM_SHIELD_ABSORB);
            PlayShieldVfxForTeam(skillId);
            skipTailVfx = true;
        }
        else if (kind == MercSkillExecutor.Kind.TeamHealAtk)
        {
            // 【2026-10-30 竞技场】群体治疗/无敌目标 = 玩家方，敌方佣兵不放（同上，fail closed）
            if (!merc.isAlly) return false;
            float atk = merc.attr != null ? merc.attr.GetAttr(AttrType.Attack) : 0f;
            ApplyHealToTeam(atk * MercSkillExecutor.TeamHealAtkMul(skillId), merc);
            // 【2026-10-19 主人拍板】SK010 神圣庇佑补齐表里的「全体无敌 1.5 秒」段：时长读表 duration
            //（缺表回退 1.5s）。只免疫敌方伤害（基类 TakeDamage 入口统一拦截，关卡机制不免疫）。
            float invuln = MercSkillExecutor.InvulnDuration(skillId);
            Hero.Instance?.ApplyInvulnerability(invuln);
            var blessed = MercenaryManager.Instance?.GetActiveMercs();
            if (blessed != null)
            {
                for (int i = 0; i < blessed.Count; i++)
                {
                    var b = blessed[i];
                    if (b == null || b.isDead) continue;
                    b.ApplyInvulnerability(invuln);
                }
            }
            // 圣光效果：治疗光效在每位受祝福队友（玩家+佣兵）身上各放一份，
            // 复用技能现走的治疗特效链（GetSkillVfxPrefab → 共享治疗 kit），不新增美术。
            var vfx = SkillRegistry.Instance;
            if (vfx != null)
            {
                if (Hero.Instance != null && !Hero.Instance.isDead)
                    vfx.PlaySkillVfx(skillId, Hero.Instance.GetHitPosition(), true, 1, Hero.Instance.transform);
                if (blessed != null)
                {
                    for (int i = 0; i < blessed.Count; i++)
                    {
                        var b = blessed[i];
                        if (b == null || b.isDead) continue;
                        vfx.PlaySkillVfx(skillId, b.GetHitPosition(), true, 1, b.transform);
                    }
                }
            }
            skipTailVfx = true;
        }
        else if (kind == MercSkillExecutor.Kind.FearThenFallback)
        {
            UnitBase t = merc.FindNearestEnemy();
            if (t != null && merc.PassiveRunner != null)
                merc.PassiveRunner.ApplyFearDebuff(t, MercSkillExecutor.FearDuration(skillId));
            // 2026-10-18 数值走表：SK018 威慑凝视同步为纯减益（Buff 型 + 负 buffValue）后，
            // 不能再落 ExecuteAllySkillFallback —— Buff 型在 fallback 里 buffValue<=0 不生效，
            // 会穿到伤害段变「全场 AOE」（aoeRadius=0 不过滤距离），与表文案「单体减攻」相悖。
            bool pureDebuff = skill.skillType == SkillSystem.SkillType.Buff && skill.buffValue < 0f;
            if (!pureDebuff)
                ExecuteAllySkillFallback(merc, skill);
        }
        else if (kind == MercSkillExecutor.Kind.InterruptSingle)
        {
            // 【2026-11-24】打断读条技：最近敌人 → 单体物伤（与 SkillSystem.ExecuteSingleTarget 同口径：
            // BuildSkillBase + 暴击 + 攻击者特攻）→ 打断其攒槽（只在攒槽期生效，其余空操作、不惩罚）。
            // 无目标返回 false 不放（与 MercSkillCaster.MercSkillNeedsTarget 同口径二次保险）。
            UnitBase t = merc.FindNearestEnemy();
            if (t == null) return false;
            float raw = DamageFormula.BuildSkillBase(skill.baseDamage, skill.damageMultiplier, merc.attr, merc.IsMagicDamageDealer());
            float final = DamageFormula.ApplyCrit(raw, merc.attr, out bool isCrit);
            final = DamageFormula.ApplyAttackerSpecials(final, merc, t);
            t.TakeDamage(final, isCrit, false, true, merc.GetVfxFacingDir(), merc);
            t.TryInterruptCast();
        }
        else if (skill.skillType == SkillSystem.SkillType.Buff)
            ExecuteAllySkillFallback(merc, skill);
        else
        {
            // 【2026-10-19 深挖补漏】SK003 横扫千军表写「最多 3 个敌人」但 merc 表无目标数列：
            // 扇形技能统一补 3 上限，由 SkillSystem 主路径的 aoeMaxTargets 消费（与天雷同口径）。
            if (MercSkillExecutor.IsFrontalAoe(skillId) && skill.aoeMaxTargets <= 0)
                skill.aoeMaxTargets = 3;
            // bondCast：CD 由 SquadBondActive 按羁绊独立计时，不写 SkillSystem 按 skillId 索引的裸 CD
            if (!(SkillSystem.Instance != null && SkillSystem.Instance.UseSkill(skill, merc, !bondCast)))
                ExecuteAllySkillFallback(merc, skill);
        }

        Vector3 vfxFrom = merc.GetFirePosition();
        Vector3 vfxTo = healTarget != null
            ? healTarget.GetHitPosition()
            : (FindMercSkillVfxTarget(merc)?.GetHitPosition() ?? merc.GetHitPosition());
        Transform vfxAttach = healTarget != null ? healTarget.transform : FindMercSkillVfxTarget(merc)?.transform;
        int face = merc.GetVfxFacingDir();
        if (vfxAttach != null)
        {
            float dx = vfxTo.x - vfxFrom.x;
            if (Mathf.Abs(dx) > 0.05f) face = dx > 0f ? 1 : -1;
        }
        // 移动判定 AOE（MoveAoe）：VFX 随 MoveAoeExecutor 锚点走，不钉在命中点
        if (skill.skillType != SkillSystem.SkillType.MoveAoe && !skipTailVfx)
        {
            // 【2026-11-26 主人拍板】夜薇专属：主动技 VFX 换成玩家星落（复用 ally_starfall 现成资源，
            // 只换表现不改伤害/冷却/蓝耗）。其它单位 BanditSkillVfxAlias 返回 null → 走原技能特效，零影响。
            string banditVfx = merc.BanditSkillVfxAlias(skill.skillId);
            if (!string.IsNullOrEmpty(banditVfx))
            {
                // 🔴 星落是定点 AOE：落在命中点、不挂目标（与玩家 starfall 同口径 vfxAttach=null）。
                // 🔴 kit 必须传 None —— 夜薇是法师（Orb），传 Orb 会命中 SkillRegistry 的
                // 「远程放物攻技能跳过特效」闸 `!(rangedCaster && kit != Heal)`，星落会根本播不出来。
                SkillRegistry.Instance?.PlaySkillVfx(
                    banditVfx, vfxTo, vfxTo, true, face, null, AttackVfxKit.None);
            }
            else
            {
                SkillRegistry.Instance?.PlaySkillVfx(
                    skill.skillId, vfxFrom, vfxTo, true, face, vfxAttach, merc.GetBasicAttackVfxKit());
            }
        }

        // 【2026-11-26 主人拍板】技能条按阵营分家：我方佣兵左侧、敌方佣兵（强盗 / 竞技场）右侧敌人条。
        // 旧版无条件 PushMercSkill → 敌方放技能也冒在我方一侧；图标走敌人自身形象，与怪物技能条同口径。
        if (merc.isAlly)
            SkillCastNotifyController.PushMercSkill(merc.mercId, merc.DisplayName, skill.skillId, skill.skillName);
        else
        {
            // 【2026-11-28 主人「三个强盗的头像绑下代码（技能条等按其他单位一样取图）」】
            // 强盗放技能时技能条显示 MercHead/bandit_* 专属头像；非强盗（普通敌 / 竞技场）仍用自身模型 sprite，零影响。
            Sprite enemyIcon = merc.BanditHeadSprite ?? (merc.sr != null ? merc.sr.sprite : null);
            // 【2026-11-30 主人拍板】强盗专属头像按「方头像」处理：与我方条同款框等比缩入（不拉伸、不比左边大一圈）；
            // 竞技场敌方佣兵/普通怪仍用自身模型图、按怪的模式塞满自身模板框。
            SkillCastNotifyController.PushEnemySkill(skill.skillId, merc.DisplayName, enemyIcon, merc.IsBandit);
        }
        Debug.Log($"[BattleManager] 佣兵技能释放: {merc.mercId} → {skill.skillName} ({skill.skillId}) manual={manual}");
        return true;
    }


    static UnitBase FindMercSkillVfxTarget(Mercenary merc)
    {
        if (merc == null) return null;
        var locked = merc.CurrentTarget;
        if (locked != null && !locked.isDead && locked.isAlly != merc.isAlly)
            return locked;
        return merc.FindNearestEnemy();
    }


    /// <summary>
    /// 【2026-11-12 主人拍板】圣盾壁垒只给玩家自己挂盾，不给任何佣兵；
    /// 与 ApplyTeamShieldBuff（塔克 SK008 全队盾）分开，两层在 PlayerPassiveCombat 里独立存放、互不覆盖。
    /// </summary>
    void ApplyPlayerSelfShield(float ratio, float duration, float absorbRatio)
    {
        PlayerPassiveCombat.Instance?.ApplySelfShieldFromSkill(ratio, duration, absorbRatio);
        BattleUI.Instance?.RefreshShieldBars();
    }

    /// <summary>圣盾壁垒特效只播玩家一份（塔克 SK008 仍走 PlayShieldVfxForTeam 逐人播）。</summary>
    void PlayShieldVfxForSelf(string skillId)
    {
        var vfx = SkillRegistry.Instance;
        if (vfx == null)
        {
            Debug.LogError("[SkillCast] SkillRegistry.Instance is null, self shield VFX skipped");
            return;
        }
        if (Hero.Instance != null && !Hero.Instance.isDead)
            vfx.PlaySkillVfx(skillId, Hero.Instance.GetHitPosition(), true, 1, Hero.Instance.transform);
    }

    /// <summary>佣兵团队护盾（SK008 等）：玩家 + 全部出战佣兵各挂一层。玩家技能 holy_barrier 不走这里。</summary>
    void ApplyTeamShieldBuff(float ratio, float duration, float absorbRatio)
    {
        // 玩家（英雄）也要吃到这层护盾：以前只遍历佣兵，玩家开了技能一点减伤都没有。
        PlayerPassiveCombat.Instance?.ApplyTeamShieldFromActive(ratio, duration, absorbRatio);
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count; i++)
            {
                if (mercs[i]?.PassiveRunner != null)
                    mercs[i].PassiveRunner.ApplyTeamShieldFromActive(ratio, duration, absorbRatio);
            }
        }
        BattleUI.Instance?.RefreshShieldBars();
    }

    void PlayShieldVfxForTeam(string skillId)
    {
        var vfx = SkillRegistry.Instance;
        if (vfx == null)
        {
            Debug.LogError("[SkillCast] SkillRegistry.Instance is null, team shield VFX skipped");
            return;
        }
        if (Hero.Instance != null && !Hero.Instance.isDead)
            vfx.PlaySkillVfx(skillId, Hero.Instance.GetHitPosition(), true, 1, Hero.Instance.transform);
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count; i++)
            {
                var m = mercs[i];
                if (m == null || m.isDead) continue;
                vfx.PlaySkillVfx(skillId, m.GetHitPosition(), true, 1, m.transform);
            }
        }
    }

    void PlayHealVfxForTeam(string skillId, UnitBase healer, bool enemyTeam)
    {
        var vfx = SkillRegistry.Instance;
        if (vfx == null)
        {
            Debug.LogError("[SkillCast] SkillRegistry.Instance is null, team heal VFX skipped");
            return;
        }
        if (enemyTeam)
        {
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i] as Mercenary;
                if (m == null || m.isDead || m.isAlly) continue;
                vfx.PlaySkillVfx(skillId, m.GetHitPosition(), true, 1, m.transform);
            }
            return;
        }
        if (Hero.Instance != null && !Hero.Instance.isDead)
            vfx.PlaySkillVfx(skillId, Hero.Instance.GetHitPosition(), true, 1, Hero.Instance.transform);
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count; i++)
            {
                var m = mercs[i];
                if (m == null || m.isDead) continue;
                vfx.PlaySkillVfx(skillId, m.GetHitPosition(), true, 1, m.transform);
            }
        }
    }


    /// <summary>
    /// 取指定技能槽的运行时技能（V6）。索引与 RunLoadout.SkillIds() 一一对应，
    /// 由 <see cref="RunDraftDirector"/> 重建时按序灌入 SkillSystem。
    /// </summary>
    SkillSystem.ActiveSkill ResolvePlayerSkillAt(int slot)
    {
        var sys = SkillSystem.Instance;
        if (sys == null || slot < 0) return null;
        var list = sys.GetPlayerSkills();
        if (list == null || slot >= list.Count) return null;
        return list[slot];
    }

    SkillSystem.ActiveSkill ResolvePlayerSkill()
    {
        // 局内构筑：优先取第一个不在冷却中的技能；全部冷却中则返回 null（本次不放，能量不消耗）
        var sys = SkillSystem.Instance;
        if (sys != null && sys.GetPlayerSkills().Count > 0)
            return sys.GetReadyPlayerSkill();

        // 回退：未灌入本局构筑时走旧的单技能路径
        string id = SkillRegistry.Instance != null
            ? SkillRegistry.Instance.GetPlayerSkillId()
            : null;
        return ResolveSkill(id);
    }


    public SkillSystem.ActiveSkill ResolveSkill(string skillId, Mercenary merc = null)
    {
        var fromReg = SkillRegistry.Instance?.GetActiveSkill(skillId);
        // 【2026-10-23 施工单 T5】佣兵升阶技能强化：拿到 ActiveSkill 副本后按该佣兵强化档乘效果数值。
        // GetActiveSkill → SkillConfig.ToActiveSkill() 每次 new 一份副本，改副本不污染缓存；
        // 🔴 不能插在 MercSkillTable.BuildRuntimeConfig（结果被 SkillRegistry._runtimeMerc[id] 按 skillId
        //    全局缓存，不同佣兵不同档位会互相串值）。
        // merc == null（主角旧回退路径 :339 / BattleManager.MonsterDeath.cs:179 转发壳）→ 原样返回不乘；
        // 主角技能走 ResolvePlayerSkillAt（RunDraftDirector.BuildRunSkill 预灌入），完全不经过这里，不受影响。
        if (fromReg != null) return ApplyMercGrowStrengthen(fromReg, merc);
        Debug.LogError("[BattleManager] 技能配置缺失，拒绝释放: "
            + (string.IsNullOrEmpty(skillId) ? "(empty)" : skillId));
        return null;
    }

    /// <summary>
    /// 【2026-10-23 施工单 T5】佣兵升阶（局外养成等级）技能强化：
    /// 按该佣兵强化档（MercGrowSystem.SkillTierOf，0~3）把技能<b>效果数值</b> × MercGrowDefs.StrengthenMul[tier]。
    /// 只乘六个效果字段：baseDamage / damageMultiplier / healBase / healPercentOfMax / healAtkMul / buffValue；
    /// 🔴 <b>绝不动</b> cooldown / duration / aoeRadius / aoeMaxTargets（冷却与范围规格不变；
    ///    cooldown 会被 SkillSystem.UseSkill:91 注册进 CD 字典，改了会破坏冷却）。
    /// merc == null 或 tier &lt;= 0 → 原样返回不乘；tier 越界钳到数组范围内。
    /// buffValue 为负（减益）时乘正系数 = 幅度等比放大，口径正确。
    /// </summary>
    static SkillSystem.ActiveSkill ApplyMercGrowStrengthen(SkillSystem.ActiveSkill skill, Mercenary merc)
    {
        if (skill == null || merc == null) return skill;
        string hid = !string.IsNullOrEmpty(merc.hireId) ? merc.hireId : merc.mercId;
        int tier = MercGrowSystem.SkillTierOf(hid);
        if (tier <= 0) return skill;
        var mulTable = MercGrowDefs.StrengthenMul;
        if (mulTable == null || mulTable.Length == 0) return skill;
        if (tier >= mulTable.Length) tier = mulTable.Length - 1;   // 越界钳到数组范围内
        float mul = mulTable[tier];
        skill.baseDamage *= mul;
        skill.damageMultiplier *= mul;
        skill.healBase *= mul;
        skill.healPercentOfMax *= mul;
        skill.healAtkMul *= mul;
        skill.buffValue *= mul;
        Debug.Log($"[SkillCast] 佣兵技能强化生效：{hid} 技能 {skill.skillId} 档位 {tier}，效果数值 ×{mul:0.00}");
        return skill;
    }


    void ExecuteAllySkillFallback(UnitBase caster, SkillSystem.ActiveSkill skill, UnitBase forcedHealTarget = null)
    {
        var cfg = SkillRegistry.Instance?.Get(skill.skillId);

        if (skill.skillType == SkillSystem.SkillType.Buff || IsHealSkill(skill))
        {
            // 优先用本局构筑算好的数值（含星级/流派/亲和），取不到才回退 SkillConfig 底稿。
            // 2026-09-15：治疗与增益改吃星级后，必须读 ActiveSkill，否则星级乘数无效。
            float healBase = skill.healBase > 0f
                ? skill.healBase
                : (cfg != null ? cfg.healBase : 0f);
            float pct = skill.healPercentOfMax > 0f
                ? skill.healPercentOfMax
                : (cfg != null ? cfg.healPercentOfMax : 0f);
            float atkMul = skill.healAtkMul > 0f
                ? skill.healAtkMul
                : (cfg != null ? cfg.healAtkMul : 0f);

            if (pct > 0f || healBase > 0f || atkMul > 0f || IsHealSkill(skill))
            {
                UnitBase target = forcedHealTarget != null ? forcedHealTarget : FindPreferredHealTarget();
                if (target == null) target = caster;
                float maxHp = 0f;
                if (target.attr != null)
                    maxHp = target.attr.GetAttr(AttrType.MaxHp);
                float casterAtk = caster.attr != null ? caster.attr.GetAttr(AttrType.Attack) : 0f;
                float heal = maxHp * pct + casterAtk * atkMul + healBase;
                // 三项全为 0 又被判定为治疗技（历史数据），给个保底 30% 最大生命
                if (heal <= 0f && IsHealSkill(skill))
                    heal = maxHp * 0.3f;
                ApplyHealToUnit(target, heal, caster);
                return;
            }

            if (cfg != null && cfg.buffValue > 0)
            {
                ApplyTeamBuff(skill, cfg);
                return;
            }
        }

        float damage = caster.attr.GetAttr(AttrType.Attack) * Mathf.Max(1f, skill.damageMultiplier);
        int vfxDir = caster.GetVfxFacingDir();
        if (skill.skillType == SkillSystem.SkillType.SingleTarget)
        {
            UnitBase t = caster is Mercenary m ? m.FindNearestEnemy() : FindNearestMonster();
            if (t != null) t.TakeDamage(damage, false, false, true, vfxDir, caster);
        }
        else
        {
            // 【2026-10-19】兜底 AOE 也尊重目标数上限（与 SkillSystem 主路径同口径，cap<=0 不限）
            int cap = skill.aoeMaxTargets;
            int hitCount = 0;
            for (int i = monsters.Count - 1; i >= 0; i--)
            {
                if (monsters[i] == null || monsters[i].isDead) continue;
                float dist = Mathf.Abs(monsters[i].transform.position.x - caster.transform.position.x);
                if (skill.aoeRadius > 0 && dist > skill.aoeRadius) continue;
                if (cap > 0 && hitCount >= cap) break;
                monsters[i].TakeDamage(damage, false, false, true, vfxDir, caster);
                hitCount++;
            }
        }
    }


    // 【2026-10-21 主人拍板】private → public：波清全队回血（BattleManager.HealPartyOnWaveCleared）
    // 复用佣兵治疗技同款回血原语（钳制上限 / 治疗飘字 / 治疗量统计），不另写第二份回血。
    public void ApplyHealToUnit(UnitBase unit, float heal, UnitBase healer = null)
    {
        if (unit == null || unit.isDead || unit.attr == null) return;
        float before = unit.currentHp;
        float maxHp = unit.attr.GetAttr(AttrType.MaxHp);
        unit.currentHp = Mathf.Min(maxHp, unit.currentHp + heal);
        int gained = Mathf.RoundToInt(unit.currentHp - before);
        if (gained > 0)
        {
            RunStats.HealingReceived += gained;
            if (healer != null)
                RecordAllyHeal(healer, gained);
            DamageTextSystem.Instance?.SpawnHealText(unit.GetHitPosition(), gained);
        }
    }


    void ApplyHealToTeam(float heal, UnitBase healer = null, bool enemyTeam = false)
    {
        // 【2026-10-30 竞技场】敌方佣兵的群体治疗只奶敌方队友（bm.monsters 里的敌方佣兵），不碰玩家方
        if (enemyTeam)
        {
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i] as Mercenary;
                if (m == null || m.isDead || m.isAlly) continue;
                ApplyHealToUnit(m, m == healer ? heal : heal * 0.8f, healer);
            }
            return;
        }

        ApplyHealToUnit(hero, heal, healer);
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
        {
            foreach (var m in mercs)
                ApplyHealToUnit(m, heal * 0.8f, healer);
        }
        // 【2026-11-28 主人拍板「让加血也给宠物加」】宠物不在 GetActiveMercs 列表里，
        // 团队治疗必须额外补一份（系数与佣兵一致 0.8），否则宠物永远吃不到奶。
        if (bm != null) bm.ForEachAlivePet(p => ApplyHealToUnit(p, heal * 0.8f, healer));
    }

    /// <summary>
    /// 【2026-10-30 竞技场】敌方佣兵队伍里血量比例最低的队友（含施法者自己）；找不到回施法者。
    /// 只扫 bm.monsters 里的敌方佣兵，绝不把玩家/己方佣兵算进来。
    /// </summary>
    UnitBase FindLowestHpEnemyTeammate(Mercenary caster)
    {
        UnitBase best = caster;
        float worstRatio = 2f;
        for (int i = 0; i < monsters.Count; i++)
        {
            var m = monsters[i] as Mercenary;
            if (m == null || m.isDead || m.isAlly || m.attr == null) continue;
            float maxHp = m.attr.GetAttr(AttrType.MaxHp);
            if (maxHp <= 1f) continue;
            float ratio = m.currentHp / maxHp;
            if (ratio < worstRatio)
            {
                worstRatio = ratio;
                best = m;
            }
        }
        return best;
    }

    /// <summary>【2026-10-30 竞技场】敌方佣兵队伍（含施法者）是否有人血量低于 ratio（治疗空放闸）。</summary>
    bool EnemyTeammateBelowHpRatio(Mercenary caster, float ratio)
    {
        for (int i = 0; i < monsters.Count; i++)
        {
            var m = monsters[i] as Mercenary;
            if (m == null || m.isDead || m.isAlly || m.attr == null) continue;
            float maxHp = m.attr.GetAttr(AttrType.MaxHp);
            if (maxHp > 1f && m.currentHp / maxHp < ratio) return true;
        }
        return false;
    }


    // 团队攻速 buff 的计时状态。attr.AddAttr 是永久写值，技能表里的 duration 从未被消费，
    // 导致 gale_stance 放一次 +35% 攻速永久生效（现存 bug）。攻速改走这里的到期时间：
    // 由 UnitBase.GetAttackCooldown 按倍率消耗，到期自动失效；残影也用同一标志判断「攻速技能是否生效中」。
    static float _teamAtkSpdBuffUntil = -1f;
    static float _teamAtkSpdMul = 1f;

    /// <summary>攻速增益技能是否处于生效期（残影与攻速计算共用的唯一判据）。</summary>
    public static bool IsTeamAttackSpeedBuffActive => Time.time < _teamAtkSpdBuffUntil;

    /// <summary>攻速增益倍率，过期返回 1（无增益）。</summary>
    public static float GetTeamAttackSpeedMul() => IsTeamAttackSpeedBuffActive ? _teamAtkSpdMul : 1f;

    void ApplyTeamBuff(SkillSystem.ActiveSkill skill, SkillConfig cfg)
    {
        // 数值以本局构筑为准（含星级/流派/亲和），SkillConfig 只作缺省兜底。
        float buffValue = skill != null && skill.buffValue > 0f ? skill.buffValue : (cfg != null ? cfg.buffValue : 0f);
        bool isPercent = skill != null ? skill.buffIsPercent : (cfg != null && cfg.buffIsPercent);
        float duration = skill != null && skill.duration > 0f ? skill.duration : (cfg != null ? cfg.duration : 0f);
        var buffAttr = skill != null ? skill.buffAttr : (cfg != null ? cfg.buffAttr : AttrType.Attack);

        // 攻速类增益不再走 AddAttr（无法回收），改为计时倍率，duration 才真正生效。
        if (buffAttr == AttrType.AttackSpeed && isPercent && duration > 0f)
        {
            _teamAtkSpdMul = 1f + Mathf.Max(0f, buffValue);
            _teamAtkSpdBuffUntil = Time.time + duration;
            GamePerf.Log($"[SkillCast] 团队攻速增益 {_teamAtkSpdMul:0.##}x，持续 {duration}s");
            return;
        }

        // 攻击 / 防御 / 暴击：走 AttrSystem 的定时增益层（到期自动失效、后放覆盖先放永不叠加）。
        // 以前这里用 attr.AddAttr 永久写值，表里 duration 完全没被消费 —— 纯冷却制下会无限叠加。
        if ((buffAttr == AttrType.Attack || buffAttr == AttrType.Defense
             || buffAttr == AttrType.CritRate) && duration > 0f)
        {
            void ApplyTimed(UnitBase u)
            {
                if (u == null || u.isDead || u.attr == null) return;
                // 2026-10-21 主人拍板：攻击增益按承受者自己的伤害类型分流——法系吃 MagicAttack，
                // 否则法师的战意爆发打在物攻上 = 白加（AttrSystem 已补 MagicAttack 计时层，
                // DamageFormula.BuildAttackRaw 对魔法单位读的就是 GetAttr(MagicAttack)）。
                AttrType effAttr = buffAttr == AttrType.Attack && u.IsMagicDamageDealer()
                    ? AttrType.MagicAttack
                    : buffAttr;
                u.attr.ApplyTimedBuff(effAttr, buffValue, isPercent, duration);
            }
            ApplyTimed(hero);
            var team = MercenaryManager.Instance?.GetActiveMercs();
            if (team != null)
                foreach (var m in team) ApplyTimed(m);
            GamePerf.Log($"[SkillCast] 团队增益 {buffAttr} ×{(1f + buffValue):0.##}，持续 {duration}s");
            return;
        }

        void Apply(UnitBase u)
        {
            if (u == null || u.isDead || u.attr == null) return;
            u.attr.AddAttr(buffAttr, buffValue, isPercent);
        }
        Apply(hero);
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
            foreach (var m in mercs) Apply(m);
    }


    static bool IsHealSkill(SkillSystem.ActiveSkill skill)
    {
        if (skill == null) return false;
        if (skill.skillId != null && skill.skillId.IndexOf("heal", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        if (MercSkillTable.IsHealActiveId(skill.skillId))
            return true;
        var cfg = SkillRegistry.Instance?.Get(skill.skillId);
        return cfg != null && (cfg.healPercentOfMax > 0f || cfg.healBase > 0f);
    }


    /// <summary>引导中优先救眩晕牧师；否则血量比例最低的队友。</summary>
    UnitBase FindPreferredHealTarget()
    {
        if (allyUnits != null)
        {
            for (int i = 0; i < allyUnits.Count; i++)
            {
                if (allyUnits[i] is Mercenary merc && merc.TutorialStunned && !merc.isDead)
                    return merc;
            }
        }
        return FindLowestHpAlly() ?? hero;
    }


    bool AllyBelowHpRatio(float ratio)
    {
        bool Check(UnitBase u)
        {
            if (u == null || u.isDead || u.attr == null) return false;
            float maxHp = u.attr.GetAttr(AttrType.MaxHp);
            return maxHp > 1f && u.currentHp / maxHp < ratio;
        }
        if (Check(hero)) return true;
        if (allyUnits != null)
        {
            for (int i = 0; i < allyUnits.Count; i++)
                if (Check(allyUnits[i])) return true;
        }
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count; i++)
                if (Check(mercs[i])) return true;
        }
        return false;
    }


    UnitBase FindLowestHpAlly()
    {
        UnitBase best = null;
        float worstRatio = 2f;

        void Consider(UnitBase u)
        {
            if (u == null || u.isDead || u.attr == null) return;
            float maxHp = u.attr.GetAttr(AttrType.MaxHp);
            if (maxHp <= 1f) return;
            float ratio = u.currentHp / maxHp;
            if (ratio < worstRatio)
            {
                worstRatio = ratio;
                best = u;
            }
        }

        Consider(hero);
        if (allyUnits != null)
        {
            for (int i = 0; i < allyUnits.Count; i++)
                Consider(allyUnits[i]);
        }
        var mercs = MercenaryManager.Instance?.GetActiveMercs();
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count; i++)
                Consider(mercs[i]);
        }
        return best;
    }


    UnitBase FindNearestMonster()
    {
        UnitBase nearest = null;
        float best = float.MaxValue;
        for (int i = 0; i < monsters.Count; i++)
        {
            if (monsters[i] == null || monsters[i].isDead) continue;
            float d = Mathf.Abs(monsters[i].transform.position.x - hero.transform.position.x);
            if (d < best) { best = d; nearest = monsters[i]; }
        }
        return nearest;
    }

}
