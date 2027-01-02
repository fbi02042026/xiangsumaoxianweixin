using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家职业固定基础属性（无账号等级成长；成长列留待专属武器强化二期）。
/// 战斗攻击距离只走 <see cref="AttackRangeTable"/>；CSV「攻击距离」列仅策划对照，已弃用于战斗。
/// </summary>
public static class PlayerJobBaseStats
{
    public struct Row
    {
        public string ConfigId;
        public string Name;
        public float BaseHp;
        public float BaseAtk;
        public float BaseDef;
        public float BaseMoveSpeed;
        public float CritRate;
        public float CritDamage;
        /// <summary>CSV 攻击距离（像素），仅对照；战斗勿用。</summary>
        public float AttackRangePx;
        /// <summary>CSV「攻击间隔」列，单位秒（0.5=半秒）。写入 AttrType.AttackSpeed=1/间隔。</summary>
        public float AttackInterval;
        public float CollisionScale;
        public string StarterWeaponId;
        /// <summary>2026-09-26 新增表列：起步主手武器模板 id（第 14 列）。空 = 回退 PlayerJobDefs 里的写死值。</summary>
        public string StarterMainTemplateId;
        /// <summary>2026-09-26 新增表列：起步副手武器模板 id（第 15 列）。空 = 该职业不发副手。</summary>
        public string StarterOffTemplateId;
        /// <summary>
        /// 2026-09-26 主人拍板新增表列：职业伤害类型（第 16 列）—— "magic"=魔法职业(法师/牧师)，其余(空/"physical")=物理职业。
        /// 决定武器掉落按物理/魔法分池（主人要求「魔法职业只掉魔法装备」），配表不写死。
        /// </summary>
        public string DamageType;
        /// <summary>
        /// 2026-09-27 主人拍板新增表列：基础魔法防御（第 17 列）。
        /// 主人说「把防御分成物理和魔法的」→ 物防走 BaseDef、魔防走本列，两条独立不再互相换算。
        /// 初始值暂与「基础防御」同值（保持现有手感不变），主人想调直接改表，不用改代码。
        /// </summary>
        public float BaseMagicDef;
    }

    static readonly Dictionary<string, Row> _byConfigId = new Dictionary<string, Row>();
    static readonly Dictionary<PlayerJobId, Row> _byJob = new Dictionary<PlayerJobId, Row>();
    static bool _loaded;

    public static bool HasData
    {
        get
        {
            EnsureLoaded();
            return _byJob.Count > 0;
        }
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        string raw = GameTableStore.LoadText(ContentPaths.Data.PlayerJobBaseStats);
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogError("[PlayerJobBaseStats] 战斗表加载失败: Resources/" + ContentPaths.Data.PlayerJobBaseStats
                + " （空或缺失），using defaults。");
            return;
        }
        var rows = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 12) continue;
            var row = new Row
            {
                ConfigId = c[0].Trim(),
                Name = c[1].Trim(),
                StarterWeaponId = c[11].Trim()
            };
            GameTableCsv.TryFloat(c[2], out row.BaseHp);
            GameTableCsv.TryFloat(c[3], out row.BaseAtk);
            GameTableCsv.TryFloat(c[4], out row.BaseDef);
            GameTableCsv.TryFloat(c[5], out row.BaseMoveSpeed);
            row.CritRate = ParsePercent(c[6]);
            row.CritDamage = ParsePercent(c[7]);
            GameTableCsv.TryFloat(c[8], out row.AttackRangePx);
            GameTableCsv.TryFloat(c[9], out row.AttackInterval);
                GameTableCsv.TryFloat(c[10], out row.CollisionScale);
                // 起步武器模板 id：旧表没有这两列，缺列时留空（回退写死值）
                if (c.Length > 13) row.StarterMainTemplateId = c[13].Trim();
                if (c.Length > 14) row.StarterOffTemplateId = c[14].Trim();
                // 2026-09-26 主人拍板：伤害类型列（第 16 列）——magic=魔法职业，缺列留空=物理
                if (c.Length > 15) row.DamageType = c[15].Trim();
                // 2026-09-27 主人拍板：基础魔防列（第 17 列），缺列=0
                if (c.Length > 16) GameTableCsv.TryFloat(c[16], out row.BaseMagicDef);
                _byConfigId[row.ConfigId] = row;
            if (TryMapJob(row.ConfigId, out PlayerJobId job))
                _byJob[job] = row;
        }
        if (_byJob.Count <= 0)
            Debug.LogError("[PlayerJobBaseStats] 战斗表加载失败: Resources/" + ContentPaths.Data.PlayerJobBaseStats
                + " （解析 0 条），using defaults。");
    }

    public static bool TryGet(PlayerJobId job, out Row row)
    {
        EnsureLoaded();
        return _byJob.TryGetValue(job, out row);
    }

    /// <summary>
    /// 2026-09-26 主人拍板：该职业是否魔法职业——**读表第 16 列 damageType**，不写死。
    /// "magic"=魔法（法师/牧师）→ 武器掉落走魔法池；其余=物理。
    /// 表缺失时兜底：Mage/Priest 算魔法（与表里 P005/P006 填的一致）。
    /// </summary>
    public static bool IsMagicJob(PlayerJobId job)
    {
        if (TryGet(job, out var row) && !string.IsNullOrEmpty(row.DamageType))
            return row.DamageType.Equals("magic", System.StringComparison.OrdinalIgnoreCase);
        return job == PlayerJobId.Mage || job == PlayerJobId.Priest;
    }

    /// <summary>
    /// 2026-09-29 主人拍板：该职业的**攻击力属性键**——魔法职业走 MagicAttack，其余走 Attack。
    /// 一切「加攻击」的入口（升级 / 武器基础 ATK / 词缀 / 被动 / 临时 buff）都该走这里，
    /// 不要再硬写 <see cref="AttrType.Attack"/>，否则法师/牧师吃完初始魔攻后就再也涨不动。
    /// </summary>
    public static AttrType AttackAttrOf(PlayerJobId job)
        => IsMagicJob(job) ? AttrType.MagicAttack : AttrType.Attack;

    /// <summary>
    /// 当前选中职业的攻击力属性键。非战斗期（如城镇装备预览）也可用。
    /// <para>🔴 主人口径「不要兜底」：这里**不做**「表没加载就看枚举」的静默降级 ——
    /// 表加载失败就该让 <see cref="EnsureLoaded"/> 把错误打出来。
    /// 若启动期崩在构造期读表（坑④：Resources.Load 抛 UnityException），说明调用链有问题，要修调用点而不是在这降级。</para>
    /// </summary>
    public static AttrType CurrentAttackAttr()
        => AttackAttrOf(PlayerJobDefs.GetSelected());

    /// <summary>开战套用固定基础属性（覆盖当前战斗属性核心项）。</summary>
    public static void ApplyToHero(Hero hero)
    {
        if (hero == null || hero.attr == null) return;
        ApplyToAttr(hero.attr, PlayerJobDefs.GetSelected());
        hero.currentHp = hero.attr.GetAttr(AttrType.MaxHp);
    }

    /// <summary>把职业表写入当前属性（射程只读 AttackRangeTable）。</summary>
    public static void ApplyToAttr(AttrSystem attr, PlayerJobId job)
    {
        WriteCombat(attr, job, toBase: false);
    }

    /// <summary>职业表直接写入基底，避免先写 GameConfig.BASE_* 再覆盖。</summary>
    public static bool TryWriteCombatBases(AttrSystem attr, PlayerJobId job)
    {
        return WriteCombat(attr, job, toBase: true);
    }

    static bool WriteCombat(AttrSystem attr, PlayerJobId job, bool toBase)
    {
        if (attr == null) return false;
        EnsureLoaded();
        if (!TryGet(job, out Row row)) return false;

        void W(AttrType type, float value)
        {
            if (toBase) attr.SetBaseAndCurrent(type, value);
            else attr.SetAttr(type, value);
        }

        W(AttrType.MaxHp, row.BaseHp);
        W(AttrType.Attack, Mathf.Max(1f, row.BaseAtk + GameConfig.HERO_BASE_ATTACK_OFFSET));
        W(AttrType.Defense, row.BaseDef);
        // 2026-09-27 主人拍板：防御拆成物理(Defense) / 魔法(MagicDefense) 两条独立属性，
        // 魔防读表第 17 列，**不由物防换算**。伤害公式取不到键会报 DF-003，所以这里必须写。
        W(AttrType.MagicDefense, row.BaseMagicDef);
        // 魔法职业（法师/牧师）的攻击力**同时**登记为 MagicAttack：
        // 伤害公式 BuildAttackRaw(magicAttack:true) 取 MagicAttack，取不到会报 DF-004。
        // 物理职业写 0（键照样登记，表示「不会魔法伤害」），不是兜底。
        bool magicJob = IsMagicJob(job);
        W(AttrType.MagicAttack, magicJob ? Mathf.Max(1f, row.BaseAtk + GameConfig.HERO_BASE_ATTACK_OFFSET) : 0f);
        // 【2026-10-11 主人拍板】玩家移速换算对齐佣兵。
        // 两边配表**量纲不同**：
        //   玩家 player_job_base_stats.基础移速 = 40~60 的「百分比」量纲；
        //   佣兵 merc_roster.MoveSpeed        = 2.8~4.3 的「设计单位」量纲（除 3.5 得倍率）。
        // 旧换算 /100 → 玩家只有 0.38~0.58，而佣兵是 0.77~1.18 → **玩家只有佣兵的一半**，
        // 推图时佣兵冲在前面（主人反馈「玩家的移动速度要和佣兵的一致」）。
        // 改 /50 后玩家 0.77~1.15，与佣兵同区间；职业之间的快慢差异（重武慢 / 游侠快）仍留在配表里。
        // 【2027-01-02 主人「移动感觉也快了 移速降 30%」】配表「基础移速」列全体 ×0.7（45/40/57.5/60/50 → 31.5/28/40.25/42/35），
        // 除数不动：玩家 0.54~0.81 世界单位/秒（原 0.77~1.15）。佣兵战斗中跟主角 attr.MoveSpeed 一起降。
        // 【2027-01-02 追加「降的太多了 提升到刚才降的一半」】降幅 30% → 15%：配表按原始值 ×0.85
        // （38.25/34/48.875/51/42.5），玩家 0.65~0.98 世界单位/秒；手动/自动/上下同一速度（HERO_MANUAL_MOVE_X_MUL=1）。
        // ⚠ 要再调快慢只改这个除数（或改配表那列）—— 别在 UnitBase 里偷偷乘系数
        //   （2026-09-28 那条 Hero ×1.1 已按主人这次拍板删掉）。
        const float MoveSpeedDivisor = 50f;
        float ms = GameConfig.BASE_MOVE_SPEED * (row.BaseMoveSpeed / MoveSpeedDivisor);
        W(AttrType.MoveSpeed, ms);
        W(AttrType.CritRate, row.CritRate);
        // 2026-09-26 主人拍板：暴击倍率统一 = 2，不再读本表「暴击伤害」列（原 150%~180%）。
        // 表里那一列已同步改成 200%，这里仍以 GameConfig.CRIT_MULTIPLIER 为准，避免以后改表又漂回去。
        W(AttrType.CritDamage, GameConfig.CRIT_MULTIPLIER);
        if (row.AttackInterval > 0.05f)
            W(AttrType.AttackSpeed, 1f / row.AttackInterval);
        else if (toBase)
            W(AttrType.AttackSpeed, GameConfig.BASE_ATTACK_SPEED);
        W(AttrType.AttackRange, AttackRangeTable.GetJobWorld(job));
        return true;
    }

    static float ParsePercent(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        s = s.Trim().Replace("%", "");
        float.TryParse(s, out float v);
        return v * 0.01f;
    }

    static bool TryMapJob(string configId, out PlayerJobId job)
    {
        switch (configId)
        {
            case "P001": job = PlayerJobId.SwordShield; return true;
            case "P002": job = PlayerJobId.Heavy; return true;
            case "P003": job = PlayerJobId.Berserker; return true;
            case "P004": job = PlayerJobId.Ranger; return true;
            case "P005": job = PlayerJobId.Mage; return true;
            case "P006": job = PlayerJobId.Priest; return true;
            default:
                job = PlayerJobId.SwordShield;
                return false;
        }
    }
}
