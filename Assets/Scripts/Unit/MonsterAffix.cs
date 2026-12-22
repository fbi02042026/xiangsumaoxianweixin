using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 挂在精英 / Boss 身上的词缀组件（V6）。
/// 全部是<b>纯数值乘子 + 一个死亡事件</b>：不引入新 AI、不需要新美术。
/// 由 <see cref="RollAndAttach"/> 在 Monster 属性初始化末尾生成。
/// </summary>
public class MonsterAffix : MonoBehaviour
{
    readonly List<MonsterAffixId> _ids = new List<MonsterAffixId>();
    Monster _owner;
    bool _splitDone;
    // 【2026-11-12 主人拍板：迅捷表定词缀怪打一下拉开距离再回来打；只表定怪生效，精英/Boss 掷到 Swift 不触发】
    float _kiteUntil;
    const float KITE_SECONDS = 0.6f;
    // 【2026-12-22 主人拍板】铁壁「举盾 → 破盾 → 破防窗口」一次性机制：
    // 盾量 = MaxHp × ShieldHpRatio；破盾瞬间开 VulnWindow 秒窗口（减伤失效 + 受伤 ×VulnMul）；
    // 一次性：盾破后不再生盾，窗口结束恢复普通减伤。状态必须在 ResetState 清（池化复用不串味）。
    float _shieldHp;
    float _vulnUntil;
    // 【2026-12-22 扩充词条】再生/召唤协程句柄（ResetState 必须停，防池化复用串味）
    Coroutine _regenCo;
    Coroutine _summonCo;
    int _summonedTotal;

    /// <summary>受到伤害的乘子（&lt;1 = 减伤）。Monster.TakeDamage 会读它。</summary>
    public float DamageTakenMul { get; private set; } = 1f;
    /// <summary>【2026-12-22 铁壁机制】当前护盾剩余量（0 = 无盾/已破）。</summary>
    public float ShieldHp => _shieldHp;
    /// <summary>【2026-12-22 铁壁机制】是否处于破盾后的破防窗口（窗口内减伤失效、受伤 ×VulnMul）。</summary>
    public bool IsVulnerableWindow => _vulnUntil > Time.time;
    /// <summary>【2026-12-22 铁壁机制】破防窗口剩余秒数。</summary>
    public float VulnWindowRemaining => Mathf.Max(0f, _vulnUntil - Time.time);
    /// <summary>【2026-12-22 铁壁机制】破防窗口内受伤乘子（来自 Def.VulnMul，无铁壁词缀恒 1）。</summary>
    public float VulnDamageMul { get; private set; } = 1f;
    /// <summary>【2026-12-22 物免】物理伤害受伤乘子（魔法伤害不受影响）。</summary>
    public float ArmorPierceTakenMul { get; private set; } = 1f;
    /// <summary>【2026-12-22 嘲讽】攻击附带眩晕秒数（0 = 无嘲讽）。</summary>
    public float TauntStun { get; private set; }
    /// <summary>【2026-12-22 嘲讽重型版】强制我方打它的存续秒数（每次命中刷新；坦克免疫）。</summary>
    public float TauntDuration { get; private set; }
    /// <summary>反弹给近战攻击者的比例。</summary>
    public float ThornsRatio { get; private set; }
    /// <summary>造成伤害时回血的比例。</summary>
    public float LeechRatio { get; private set; }
    /// <summary>攻击暴击概率（0 = 无暴击词缀，2026-10-26 词缀怪）。</summary>
    public float CritChance { get; private set; }
    /// <summary>暴击伤害倍率。</summary>
    public float CritDamageMul { get; private set; } = 1f;
    /// <summary>是否按词缀色着色（表定词缀怪「看着加点不同」，2026-10-26）。</summary>
    public bool VisualTinted { get; private set; }

    public static MonsterAffix Get(Monster m)
    {
        return m != null ? m.GetComponent<MonsterAffix>() : null;
    }

    /// <summary>
    /// 给精英/Boss 掷词缀并挂上。普通小怪传 eliteOrBoss=false 直接跳过（避免视觉噪音）。
    /// 复用语义：池化怪 Init 开头必先 ResetForReuse → ResetState，组件状态保证是干净的，
    /// 这里直接重置后重挂（旧版「已挂过直接返回」会把上一只怪的词缀带进这一只，2026-10-26 改掉）。
    /// </summary>
    public static MonsterAffix RollAndAttach(Monster m, int chapter, bool eliteOrBoss)
    {
        if (m == null || !eliteOrBoss) return null;
        var comp = m.GetComponent<MonsterAffix>();
        if (comp == null)
        {
            comp = m.gameObject.AddComponent<MonsterAffix>();
            comp._owner = m;
        }
        comp.ResetState();
        comp.Apply(MonsterAffixDefs.Roll(chapter), m, chapter);
        return comp;
    }

    /// <summary>
    /// 【2026-10-26 词缀怪】按 monster_stats.affix 列给普通小怪挂<b>固定</b>词缀（不掷骰）。
    /// 与 <see cref="RollAndAttach"/> 互斥：精英/Boss/签名怪仍走掷骰（调用方在 Monster.Init 里分流）。
    /// 复用语义同 RollAndAttach：Init 前置 ResetState，这里重置后重挂。ids 为空返回 null（不挂组件）。
    /// </summary>
    public static MonsterAffix AttachFixed(Monster m, List<MonsterAffixId> ids, int chapter)
    {
        if (m == null || ids == null || ids.Count == 0) return null;
        var comp = m.GetComponent<MonsterAffix>();
        if (comp == null)
        {
            comp = m.gameObject.AddComponent<MonsterAffix>();
            comp._owner = m;
        }
        comp.ResetState();
        comp.VisualTinted = true; // 表定词缀怪上色，让玩家一眼看出「这只不一样」
        comp.Apply(ids, m, chapter);
        comp.ApplyTint();
        return comp;
    }

    /// <summary>
    /// 【2026-10-26 词缀怪】回池/复用前清空全部词缀状态（池化怪复用，旧词缀与染色不能带到下一只）。
    /// 不 Destroy 组件：Destroy 延迟到帧末，同帧 Init 的挂词缀路径会拿到「将死组件」误判已挂。
    /// </summary>
    public void ResetState()
    {
        bool hadTint = VisualTinted;
        _ids.Clear();
        DamageTakenMul = 1f;
        ThornsRatio = 0f;
        LeechRatio = 0f;
        CritChance = 0f;
        CritDamageMul = 1f;
        _splitDone = false;
        _kiteUntil = 0f;   // 池化复用：清掉上一只的打带跑状态
        _shieldHp = 0f;    // 【2026-12-22 铁壁机制】池化复用：上一只的盾/窗口不能带到新单位
        _vulnUntil = 0f;
        VulnDamageMul = 1f;
        ArmorPierceTakenMul = 1f;
        TauntStun = 0f;
        TauntDuration = 0f;
        TauntForcer.Clear(_owner);   // 【2026-12-22 嘲讽重型版】池化复用：注销全局嘲讽，防串味
        _summonedTotal = 0;
        if (_regenCo != null) { StopCoroutine(_regenCo); _regenCo = null; }
        if (_summonCo != null) { StopCoroutine(_summonCo); _summonCo = null; }
        VisualTinted = false;
        if (hadTint && _owner != null)
            _owner.ClearAffixTint();
    }    void Apply(List<MonsterAffixId> ids, Monster m, int chapter)
    {
        _ids.Clear();
        if (ids == null || ids.Count == 0) return;
        if (m == null || m.attr == null) return;

        float atkSpeed = 1f, moveSpeed = 1f, taken = 1f;
        for (int i = 0; i < ids.Count; i++)
        {
            var d = MonsterAffixDefs.Get(ids[i]);
            _ids.Add(ids[i]);
            if (d.AtkSpeedMul > 0f) atkSpeed *= d.AtkSpeedMul;
            if (d.MoveSpeedMul > 0f) moveSpeed *= d.MoveSpeedMul;
            if (d.DamageTakenMul > 0f) taken *= d.DamageTakenMul;
            if (d.ThornsRatio > ThornsRatio) ThornsRatio = d.ThornsRatio;
            if (d.LeechRatio > LeechRatio) LeechRatio = d.LeechRatio;
            if (d.CritChance > CritChance) CritChance = d.CritChance;
            CritDamageMul = Mathf.Max(CritDamageMul, d.CritDamageMul);
        }
        // 【2026-11-24 主人拍板「随章放大」】词条机制强度按章递增（第 1 章 1.0 → 第 8 章 1.42）：
        // 减伤向 0 收敛（铁壁 0.80 → 第 8 章 ≈0.72）、攻速/移速增益放大、荆棘/吸血/暴击率等比放大并封顶。
        // 只放大「机制强度」，血攻防三项走下方 HpMul / AtkMul / DefMul 各自路径，不在此处叠。
        {
            float grow = MonsterAffixDefs.ChapterGrow(chapter);
            if (grow > 1.0001f)
            {
                taken = Mathf.Lerp(1f, taken, grow);
                atkSpeed = Mathf.Lerp(1f, atkSpeed, grow);
                moveSpeed = Mathf.Lerp(1f, moveSpeed, grow);
                ThornsRatio *= grow;
                LeechRatio = Mathf.Min(0.90f, LeechRatio * grow);
                CritChance = Mathf.Min(0.60f, CritChance * grow);
            }
        }
        DamageTakenMul = taken;

        // 属性已在 Monster 里按表算完，这里只做乘子叠加
        if (!Mathf.Approximately(atkSpeed, 1f))
            m.attr.SetAttr(AttrType.AttackSpeed, m.attr.GetAttr(AttrType.AttackSpeed) * atkSpeed);
        if (!Mathf.Approximately(moveSpeed, 1f))
            m.attr.SetAttr(AttrType.MoveSpeed, m.attr.GetAttr(AttrType.MoveSpeed) * moveSpeed);

        // 【2026-11-14 主人拍板「要让带词条的怪比普通怪难打」→ 覆盖 2026-11-12 的「掷骰词缀属性一律不动」】
        // 旧口径只有表定词缀怪（VisualTinted）吃 HpMul/AtkMul/DefMul，精英/Boss 掷骰词缀完全不加血攻
        // → 玩家在普通关顺手打死的随机词缀怪，血攻和普通怪一模一样，「带词条更难打」根本不成立。
        // 现口径：两类都吃；表定全额，掷骰按 RollAttrScale（0.6）向 1 收敛（精英/Boss 本身够厚，避免叠过头）。
        {
            float attrScale = VisualTinted ? 1f : MonsterAffixDefs.RollAttrScale;
            float hpMul = 1f, atkMul = 1f, defMul = 1f;
            for (int i = 0; i < ids.Count; i++)
            {
                var d = MonsterAffixDefs.Get(ids[i]);
                if (d.HpMul > 0f) hpMul *= Mathf.Lerp(1f, d.HpMul, attrScale);
                if (d.AtkMul > 0f) atkMul *= Mathf.Lerp(1f, d.AtkMul, attrScale);
                if (d.DefMul > 0f) defMul *= Mathf.Lerp(1f, d.DefMul, attrScale);
            }
            // 【2026-11-14 主人拍板「词条怪就要比普通硬」】表定词缀怪整体再乘一层强度档
            // （【2026-11-15 口径】血 ×3 / 攻 ×2，真源 MonsterAffixDefs.FixedAffix*），叠在各词条自己的乘子之上；
            // 精英/Boss 掷骰词缀不吃这层（VisualTinted=false）。
            // 基准说明：这里乘的 m.attr 是 Monster.Init 按当前章/座/节 + 当前波算完的属性，
            // 跟着当前关的小怪一起爬坡；不取第一章表值、不写死常量。
            if (VisualTinted)
            {
                hpMul *= MonsterAffixDefs.FixedAffixHpMulFor(chapter);
                atkMul *= MonsterAffixDefs.FixedAffixAtkMul;
            }
            if (!Mathf.Approximately(hpMul, 1f))
            {
                m.attr.SetAttr(AttrType.MaxHp, m.attr.GetAttr(AttrType.MaxHp) * hpMul);
                // Monster.Init.cs:441 在挂词缀（:481）之前就把 currentHp 锁死了，不同步会出现血条满但实际血没涨。
                m.currentHp = m.attr.GetAttr(AttrType.MaxHp);
            }
            if (!Mathf.Approximately(atkMul, 1f))
            {
                m.attr.SetAttr(AttrType.Attack, m.attr.GetAttr(AttrType.Attack) * atkMul);
                m.attr.SetAttr(AttrType.MagicAttack, m.attr.GetAttr(AttrType.MagicAttack) * atkMul);
            }
            if (!Mathf.Approximately(defMul, 1f))
            {
                m.attr.SetAttr(AttrType.Defense, m.attr.GetAttr(AttrType.Defense) * defMul);
                m.attr.SetAttr(AttrType.MagicDefense, m.attr.GetAttr(AttrType.MagicDefense) * defMul);
            }
        }

        // 【2026-12-22 主人拍板】铁壁一次性护盾：属性全部算完之后按当前 MaxHp 定盾量。
        // 所有带铁壁词缀的单位生效（表定怪按 ×3 档后的血量算，掷骰精英按其自身血量算）。
        if (Has(MonsterAffixId.Bulwark))
        {
            var bd = MonsterAffixDefs.Get(MonsterAffixId.Bulwark);
            VulnDamageMul = bd.VulnMul > 0f ? bd.VulnMul : 1f;
            if (bd.ShieldHpRatio > 0f)
                _shieldHp = m.attr.GetAttr(AttrType.MaxHp) * bd.ShieldHpRatio;
        }

        // 【2026-12-22 扩充词条】物免/嘲讽：纯乘子，直接读取
        if (Has(MonsterAffixId.ArmorPierce))
        {
            var ad = MonsterAffixDefs.Get(MonsterAffixId.ArmorPierce);
            ArmorPierceTakenMul = ad.ArmorPierceTakenMul > 0f ? ad.ArmorPierceTakenMul : 1f;
        }
        if (Has(MonsterAffixId.Taunt))
        {
            var td = MonsterAffixDefs.Get(MonsterAffixId.Taunt);
            TauntStun = td.TauntStun;
            TauntDuration = td.TauntDuration > 0f ? td.TauntDuration : 0f;
        }

        // 【2026-12-22 扩充词条】再生：每 1 秒回 MaxHp × 2%（协程，ResetState 停）
        if (Has(MonsterAffixId.Regen) && _regenCo == null)
            _regenCo = StartCoroutine(RegenCo());

        // 【2026-12-22 扩充词条】召唤：每 SummonInterval 秒召 SummonCount 只（上限 SummonMax，ResetState 停）
        if (Has(MonsterAffixId.Summon) && _summonCo == null)
            _summonCo = StartCoroutine(SummonCo());
    }

    /// <summary>
    /// 【2026-12-22 再生】每秒回复 MaxHp × RegenPerSec，钳到上限；死亡/回池即停（ResetState 句柄停）。
    /// </summary>
    System.Collections.IEnumerator RegenCo()
    {
        var d = MonsterAffixDefs.Get(MonsterAffixId.Regen);
        float ratio = d.RegenPerSec > 0f ? d.RegenPerSec : 0f;
        if (ratio <= 0f || _owner == null || _owner.attr == null) yield break;
        while (!_owner.isDead)
        {
            yield return new WaitForSeconds(1f);
            if (_owner == null || _owner.isDead || _owner.attr == null) yield break;
            float maxHp = Mathf.Max(1f, _owner.attr.GetAttr(AttrType.MaxHp));
            _owner.currentHp = Mathf.Min(maxHp, _owner.currentHp + maxHp * ratio);
        }
    }

    /// <summary>
    /// 【2026-12-22 召唤】每 SummonInterval 秒在自身周围召 SummonCount 只普通小怪，
    /// 累计召满 SummonMax 只后停止（轻量口径：不追踪崽存活数，用累计上限挡无限召）。
    /// 复用 Split 的 SpawnMonsterAt 通道；崽不带词缀（同 Split 口径）。
    /// </summary>
    System.Collections.IEnumerator SummonCo()
    {
        var d = MonsterAffixDefs.Get(MonsterAffixId.Summon);
        float interval = d.SummonInterval > 0f ? d.SummonInterval : 8f;
        int count = d.SummonCount > 0 ? d.SummonCount : 2;
        int max = d.SummonMax > 0 ? d.SummonMax : 6;
        while (!_owner.isDead && _summonedTotal < max)
        {
            yield return new WaitForSeconds(interval);
            if (_owner == null || _owner.isDead || _owner.config == null) yield break;
            var bm = BattleManager.Instance;
            var planner = bm != null ? bm.Planner : null;
            if (planner == null) yield break;
            int stageIdx = bm.currentStage != null ? bm.currentStage.stageIndex : 0;
            for (int i = 0; i < count && _summonedTotal < max; i++)
            {
                var p = _owner.transform.position + new Vector3((i % 2 == 0 ? -1f : 1f) * 0.8f * (1 + i / 2), 0f, 0f);
                var child = planner.SpawnMonsterAt(_owner.config, stageIdx, p, 0.3f);
                if (child != null)
                {
                    var childAffix = child.GetComponent<MonsterAffix>();
                    if (childAffix != null) childAffix.ResetState();
                    child.HideAffixHeadLabel();
                }
                _summonedTotal++;
            }
        }
    }

    /// <summary>
    /// 【2026-12-22 毒雾/嘲讽】攻击命中钩子（Monster.Attack 在 base.Attack 后调用）：
    /// 毒雾 = 目标中毒 4 秒（每秒跳 MaxHp × 3%，钳到 1 血不判死，正常攻击收割）；
    /// 嘲讽重型版 = 登记全局嘲讽（强制我方打它 TauntDuration 秒，每次命中刷新）+ 眩晕打断读条；
    /// 剑盾/重装坦克免疫（主人拍板「嘲讽对高防坦克无效」，判定在 TauntForcer.IsImmune）。
    /// </summary>
    public void OnAttackHit(UnitBase target)
    {
        if (target == null || target.isDead) return;
        if (Has(MonsterAffixId.PoisonMist))
        {
            var pd = MonsterAffixDefs.Get(MonsterAffixId.PoisonMist);
            if (pd.PoisonRatio > 0f) PoisonMistRunner.Apply(target, pd.PoisonRatio);
        }
        if (Has(MonsterAffixId.Taunt) && TauntStun > 0f && !TauntForcer.IsImmune(target))
        {
            target.ApplyStun(TauntStun);
            // 【2026-12-22 重型版】强制我方打它；首次激活时嘲讽怪闪烁警示橙（美术反馈跟上）
            if (TauntForcer.Register(_owner, TauntDuration))
                StartCoroutine(TauntFlashCo());
        }
    }

    /// <summary>
    /// 【2026-12-22 嘲讽重型版】嘲讽激活瞬间闪烁警示橙 0.4 秒，随后还原词缀色（FirstTint 与 ApplyTint 同源）。
    /// 池化安全：闪烁期间回池则 ClearAffixTint 已把颜色归白，这里按当前词缀重断言，不残留。
    /// </summary>
    System.Collections.IEnumerator TauntFlashCo()
    {
        yield return new WaitForSeconds(0.4f);
        if (_owner == null) yield break;
        if (Has(MonsterAffixId.Taunt) && !_owner.isDead)
            _owner.ApplyAffixTint(FirstTint);
        else
            _owner.ClearAffixTint();
    }

    /// <summary>
    /// 【2026-12-22 铁壁机制】盾吸收本次伤害（Monster.TakeDamage 在减伤之后、扣血之前调用）。
    /// 返回盾吃剩后真正打进血量的伤害；盾破瞬间开破防窗口（飘字 + 变色）。
    /// </summary>
    public float AbsorbShield(float damage)
    {
        if (_shieldHp <= 0f || damage <= 0f) return damage;
        float absorbed = Mathf.Min(_shieldHp, damage);
        _shieldHp -= absorbed;
        float rest = damage - absorbed;
        if (_shieldHp <= 0f) OnShieldBroken();
        return rest;
    }

    /// <summary>
    /// 【2026-12-22 铁壁机制】盾破瞬间：开破防窗口 + 飘「盾破！」+ 红警染色（窗口结束协程还原词缀色）。
    /// </summary>
    void OnShieldBroken()
    {
        var bd = MonsterAffixDefs.Get(MonsterAffixId.Bulwark);
        _vulnUntil = Time.time + Mathf.Max(0f, bd.VulnWindow);
        if (_owner == null) return;
        _owner.ApplyAffixTint(new Color(1f, 0.45f, 0.32f));   // 破防窗口红警染色（复用词缀染色通道）
        DamageTextSystem.Instance?.SpawnCustomText(_owner.GetHitPosition(), "盾破！", victimIsAlly: false, forceUp: true);
        StartCoroutine(RestoreTintAfterVuln());
    }

    System.Collections.IEnumerator RestoreTintAfterVuln()
    {
        var bd = MonsterAffixDefs.Get(MonsterAffixId.Bulwark);
        yield return new WaitForSeconds(Mathf.Max(0f, bd.VulnWindow));
        if (_owner == null) yield break;
        // 还原词缀蓝；若期间回池复用成了别的怪，直接清染色，不留红
        if (Has(MonsterAffixId.Bulwark) && !_owner.isDead)
            _owner.ApplyAffixTint(bd.Tint);
        else
            _owner.ClearAffixTint();
    }

    /// <summary>血条后缀，如「·狂暴·铁壁」；无词缀返回空串。</summary>
    public string Suffix
    {
        get
        {
            if (_ids.Count == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < _ids.Count; i++)
                sb.Append('·').Append(MonsterAffixDefs.Name(_ids[i]));
            return sb.ToString();
        }
    }

    /// <summary>第一个词缀的展示色（无词缀返回白色）。【2026-11-05】头顶词条标签用它，与染色/血条后缀同源。</summary>
    public Color FirstTint
    {
        get
        {
            if (_ids.Count == 0) return Color.white;
            return MonsterAffixDefs.Get(_ids[0]).Tint;
        }
    }

    public int Count => _ids.Count;

    /// <summary>词缀「吸血」：造成伤害后按比例回血（UnitBase.TakeDamage 里回调）。</summary>
    public void OnDealtDamage(float finalDamage)
    {
        if (LeechRatio <= 0f || finalDamage <= 0f) return;
        if (_owner == null || _owner.isDead || _owner.attr == null) return;

        float maxHp = Mathf.Max(1f, _owner.attr.GetAttr(AttrType.MaxHp));
        // 【2026-11-05 主人拍板「boss吸血可以高点 和小怪分开」】Boss 走独立比例 60%，
        // 小怪/精英维持 Def.LeechRatio=30%；Boss 无吸血词缀时本方法不会进来（LeechRatio 早退）。
        float ratio = _owner.IsBossUnit ? MonsterAffixDefs.BossLeechRatio : LeechRatio;
        float heal = finalDamage * ratio;
        float before = _owner.currentHp;
        _owner.currentHp = Mathf.Min(maxHp, before + heal);
        // 【2026-11-05 主人拍板「吸血打一下要看到绿色 +XX」】飘字按理论回血量显示：
        // 旧口径只在实际回血 ≥1 时飘 —— 满血怪回血为 0，而吸血怪多为远程站后排打不到，
        // 全程满血 → 主人实测「从来没见过吸血回血」。改为理论值四舍五入 ≥1 即飘；血仍只加到上限。
        int show = Mathf.RoundToInt(heal);
        if (show >= 1)
            DamageTextSystem.Instance?.SpawnHealText(_owner.GetHitPosition(), show);
    }

    /// <summary>词缀「分裂」：死亡时分裂出残血小怪（Monster.TakeDamage 里回调）。</summary>
    public void NotifyDead()
    {
        if (_splitDone) return;
        _splitDone = true;
        if (_owner == null) return;
        if (!Has(MonsterAffixId.Split)) return;

        int n = MonsterAffixDefs.Get(MonsterAffixId.Split).SplitCount;
        if (n <= 0) return;

        var bm = BattleManager.Instance;
        var planner = bm != null ? bm.Planner : null;
        if (planner == null) return;
        if (_owner.config == null) return;

        Vector3 pos = _owner.transform.position;
        for (int i = 0; i < n; i++)
        {
            // 左右各偏一点，避免完全重叠
            var p = pos + new Vector3((i % 2 == 0 ? -1f : 1f) * 0.6f * (1 + i / 2), 0f, 0f);
            var child = planner.SpawnMonsterAt(_owner.config, bm.currentStage != null ? bm.currentStage.stageIndex : 0, p, 0.3f);
            // 【2026-11-05 主人拍板「分裂后的小怪不带词条」】词条只有当前怪有：
            // Boss/精英掷到 Split 时分裂体在 Init 里会重新掷词缀（Boss 体走掷骰路径），
            // 这里统一清空（含染色复位）并隐藏头顶词条，保证分裂体完全无词缀、链式分裂彻底断绝。
            if (child != null)
            {
                var childAffix = child.GetComponent<MonsterAffix>();
                if (childAffix != null) childAffix.ResetState();
                child.HideAffixHeadLabel();
            }
        }
    }

    public bool Has(MonsterAffixId id)
    {
        for (int i = 0; i < _ids.Count; i++)
            if (_ids[i] == id) return true;
        return false;
    }

    /// <summary>
    /// 【2026-10-26 词缀怪】按词缀色给本体精灵上色（白 → 词缀色 40% 混合，浅色不糊美术原画）。
    /// 走 Monster.ApplyAffixTint：同步程序化闪白基准，防止受击闪白把染色洗掉。
    /// 只动 SpriteRenderer.color，不碰贴图/scale/位置（铁律 2）。
    /// </summary>
    public void ApplyTint()
    {
        if (!VisualTinted || _owner == null || _ids.Count == 0) return;
        _owner.ApplyAffixTint(MonsterAffixDefs.Get(_ids[0]).Tint);
    }

    /// <summary>打带跑状态：仅迅捷表定词缀怪攻击后 KITE_SECONDS 秒内为 true（子模型 3 消费）。</summary>
    public bool IsKiting => VisualTinted && Has(MonsterAffixId.Swift) && Time.time < _kiteUntil;

    public void NotifyAttackForKite()
    {
        if (VisualTinted && Has(MonsterAffixId.Swift)) _kiteUntil = Time.time + KITE_SECONDS;
    }

    /// <summary>头顶词条标签用：还有没看过的词条种类就显示；SaveData 为 null 按未看过处理，空 ids 返回 false。</summary>
    public bool HasUnseenAffixKind()
    {
        if (_ids.Count == 0) return false;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        for (int i = 0; i < _ids.Count; i++)
        {
            if (data == null || !data.HasSeenAffixKind(_ids[i])) return true;
        }
        return false;
    }
}
