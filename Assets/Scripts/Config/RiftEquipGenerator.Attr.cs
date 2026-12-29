using System.Collections.Generic;
using UnityEngine;

// 裂缝装备生成 partial —— 词条加权/主属性/属性数值（纯位移拆出，无逻辑改动）
public static partial class RiftEquipGenerator
{
    /// <summary>只从已落地词条里抽，未映射 ID 不占词条位、不进实例。
    /// 2026-09-26 主人拍板：毒伤只给游侠，职业白名单走表，不写死——非本职业白名单的词缀（如毒）直接不 roll。</summary>
    static string PickWeightedLanded(List<RiftEquipTables.WeightedAttr> pool, PlayerJobId job, HashSet<string> exclude = null, bool fixedForTutorial = false)
    {
        if (pool == null || pool.Count == 0) return null;
        int total = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            string id = pool[i].AttrId;
            if (exclude != null && exclude.Contains(id)) continue;
            if (!RiftEquipTables.IsCombatLanded(id)) continue;
            if (!RiftEquipTables.IsAttrAllowedForJob(id, job)) continue;
            total += Mathf.Max(0, pool[i].Weight);
        }
        if (total <= 0) return null;

        // 引导确定性化：取权重最大的落地词条（并列取表序第一）—— 武器主池即 ATK，跨次运行一致。
        if (fixedForTutorial)
        {
            int bestW = -1;
            string bestId = null;
            for (int i = 0; i < pool.Count; i++)
            {
                string id = pool[i].AttrId;
                if (exclude != null && exclude.Contains(id)) continue;
                if (!RiftEquipTables.IsCombatLanded(id)) continue;
                if (!RiftEquipTables.IsAttrAllowedForJob(id, job)) continue;
                int w = Mathf.Max(0, pool[i].Weight);
                if (w > bestW) { bestW = w; bestId = id; }
            }
            return bestId;
        }

        int roll = Random.Range(0, total);
        int acc = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            string id = pool[i].AttrId;
            if (exclude != null && exclude.Contains(id)) continue;
            if (!RiftEquipTables.IsCombatLanded(id)) continue;
            if (!RiftEquipTables.IsAttrAllowedForJob(id, job)) continue;
            acc += Mathf.Max(0, pool[i].Weight);
            if (roll < acc) return id;
        }
        return null;
    }

    // ============================================================================
    // 【2026-12-28 主属性池按章节分池】唯一真源 = equip_main_pool.csv（AffixPoolTables.MainPoolOf）。
    //   过滤顺序：部位 → 章节闸(fromChapter ≤ 章节 ≤ toChapter) → 装备品质闸(minRarity ≤ 品质 ≤ maxRarity)
    //             → 已落地(IsCombatLanded) + 职业白名单(IsAttrAllowedForJob) → 按 weight 加权抽 1 条。
    //   引导局 fixedForTutorial：取权重最大（并列取表序第一）→ 跨次运行结果确定。
    //   表缺口（缺表 / 槽位无行 / 某章某品质过滤后空池）：Debug.LogError 报位置（同一键只报一次），
    //   按 ① 严格 → ② 忽略品质闸 → ③ 忽略章节闸 → ④ 都不闸 → ⑤ 旧 equip_slot_pools 主属性池 逐级回退，
    //   保证不会因为配表缺口让整件装备掉空；正常配满时永远不会走到回退分支。
    // ============================================================================

    static readonly HashSet<string> _mainPoolWarned = new HashSet<string>();

    /// <summary>装备品质 ID → 主属性池品质档 1..5（普通/优秀/稀有/史诗/传奇，与 Rarity 同号）。</summary>
    static int MainRarityTier(string rarityId)
    {
        switch (rarityId)
        {
            case "UNCOMMON": return 2;
            case "RARE": return 3;
            case "EPIC": return 4;
            case "LEGEND": return 5;
            default: return 1;   // NORMAL / 缺省
        }
    }

    /// <summary>
    /// 主属性池抽取公开出口（2026-12-28）：按 槽位 × 职业 × 章节 × 装备品质 抽 1 条主属性。
    /// 返回 false = equip_main_pool 无此槽位行（缺表/漏配），调用方走旧池回退。
    /// 某章某品质过滤后空池时按 ① 严格 → ② 忽略品质闸 → ③ 忽略章节闸 → ④ 双闸放开 逐级回退并 LogError 报位置
    /// （同一键只报一次），保证不会因为配表缺口让整件装备掉空；正常配满时永远走严格分支。
    /// </summary>
    public static bool TryPickMainAttr(string slotId, PlayerJobId job, int chapter, Rarity equipRarity, bool deterministic, out string attrId)
    {
        attrId = null;
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        int tier = Mathf.Clamp((int)equipRarity, 1, AffixPoolTables.QualityCount);
        var rows = AffixPoolTables.MainPoolOf(slotId);
        if (rows == null || rows.Count == 0)
        {
            // 槽位在 equip_main_pool 里没配行（新加部位忘了补表 / 表未 Cook）→ 报位置，让调用方回退旧池
            WarnMainPoolOnce("missing|" + slotId,
                "[RiftEquipGenerator] equip_main_pool 缺槽位 " + slotId + " 的主属性行 → 回退 equip_slot_pools.csv 旧主属性池");
            return false;
        }
        string picked = PickMainFromRows(rows, job, ch, tier, true, true, deterministic);
        if (!string.IsNullOrEmpty(picked)) { attrId = picked; return true; }

        // ① 忽略品质闸（保留章节闸）：该品质没配行时也不出章节外属性
        picked = PickMainFromRows(rows, job, ch, tier, true, false, deterministic);
        if (!string.IsNullOrEmpty(picked))
        {
            WarnMainPoolOnce("gate|" + slotId + "|" + ch + "|" + tier,
                "[RiftEquipGenerator] equip_main_pool 槽位 " + slotId + " 第" + ch + "章 品质档" + tier +
                " 无候选（品质闸），已忽略品质闸回退：" + picked);
            attrId = picked;
            return true;
        }
        // ② 忽略章节闸（保留品质闸）：该章没配行时也不越品质出超前属性
        picked = PickMainFromRows(rows, job, ch, tier, false, true, deterministic);
        if (!string.IsNullOrEmpty(picked))
        {
            WarnMainPoolOnce("gate|" + slotId + "|" + ch + "|" + tier,
                "[RiftEquipGenerator] equip_main_pool 槽位 " + slotId + " 第" + ch + "章 品质档" + tier +
                " 无候选（章节闸），已忽略章节闸回退：" + picked);
            attrId = picked;
            return true;
        }
        // ③ 两闸都放开（仍保留已落地 + 职业白名单）
        picked = PickMainFromRows(rows, job, ch, tier, false, false, deterministic);
        if (!string.IsNullOrEmpty(picked))
        {
            WarnMainPoolOnce("gate|" + slotId + "|" + ch + "|" + tier,
                "[RiftEquipGenerator] equip_main_pool 槽位 " + slotId + " 第" + ch + "章 品质档" + tier +
                " 无候选（章节闸+品质闸），已忽略双闸回退：" + picked);
            attrId = picked;
            return true;
        }
        return false;
    }

    /// <summary>主属性抽取（生产入口）：先走 equip_main_pool 新池，槽位无行时回退旧 equip_slot_pools 主属性池；
    /// 返回 null = 表与旧池都无候选（调用方兜底 ATK/HP）。</summary>
    static string PickMainAttr(string slotId, RiftEquipTables.SlotPool slot, PlayerJobId job, int chapter, string rarityId, bool fixedForTutorial = false)
    {
        int tier = MainRarityTier(rarityId);
        var rarity = (Rarity)Mathf.Clamp(tier, 1, AffixPoolTables.QualityCount);
        if (TryPickMainAttr(slotId, job, chapter, rarity, fixedForTutorial, out string picked))
            return picked;
        // 旧池回退（equip_slot_pools.csv 主属性池，与改造前行为一致）
        return PickWeightedLanded(slot != null ? slot.MainPool : null, job, null, fixedForTutorial);
    }

    static string PickMainFromRows(List<AffixPoolTables.MainPoolRow> rows, PlayerJobId job, int chapter, int rarityTier,
        bool gateChapter, bool gateRarity, bool fixedForTutorial)
    {
        int total = 0;
        string bestId = null;
        int bestW = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!MainRowEligible(r, job, chapter, rarityTier, gateChapter, gateRarity)) continue;
            if (fixedForTutorial)
            {
                // 引导确定性：权重最大（并列取表序第一）
                if (r.Weight > bestW) { bestW = r.Weight; bestId = r.AttrId; }
            }
            else
            {
                total += Mathf.Max(0, r.Weight);
            }
        }
        if (fixedForTutorial) return bestId;
        if (total <= 0) return null;

        int roll = Random.Range(0, total);
        int acc = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!MainRowEligible(r, job, chapter, rarityTier, gateChapter, gateRarity)) continue;
            acc += Mathf.Max(0, r.Weight);
            if (roll < acc) return r.AttrId;
        }
        return null;
    }

    static bool MainRowEligible(AffixPoolTables.MainPoolRow r, PlayerJobId job, int chapter, int rarityTier,
        bool gateChapter, bool gateRarity)
    {
        if (r.Weight <= 0) return false;
        if (gateChapter && (chapter < r.FromChapter || chapter > r.ToChapter)) return false;
        if (gateRarity && (rarityTier < r.MinRarity || rarityTier > r.MaxRarity)) return false;
        if (!RiftEquipTables.IsCombatLanded(r.AttrId)) return false;
        if (!RiftEquipTables.IsAttrAllowedForJob(r.AttrId, job)) return false;
        return true;
    }

    static void WarnMainPoolOnce(string key, string msg)
    {
        if (!_mainPoolWarned.Add(key)) return;
        Debug.LogError(msg);
    }

    /// <param name="lowestOfTier">2026-11-23 保底稀有用：取该品质区间下限，不掷随机。</param>
    static float RollAttrValue(string attrId, string rarityId, float mul, bool isAffix, bool fixedForTutorial = false, bool lowestOfTier = false)
    {
        if (!RiftEquipTables.TryGetRange(attrId, out var range))
            // 无表兜底区间同样确定性化：中值 20（原 10~30 随机）；保底取下限 10。
            return (fixedForTutorial ? 20f : lowestOfTier ? 10f : 10f + Random.Range(0f, 20f)) * mul;

        float min, max;
        switch (rarityId)
        {
            // 【2026-11-23】绿档独立区间（表第 13/14 列），与白/蓝严格不重叠
            case "UNCOMMON":
                min = range.UncommonMin;
                max = range.UncommonMax;
                break;
            case "RARE":
                min = range.RareMin;
                max = range.RareMax;
                break;
            case "LEGEND":
                min = range.LegendMin;
                max = range.LegendMax;
                break;
            default:
                min = range.CommonMin;
                max = range.CommonMax;
                break;
        }
        if (max < min) max = min;
        // 引导确定性化：区间中值（跨次运行一致）；2026-11-23 保底升档：区间下限。
        float v = fixedForTutorial ? (min + max) * 0.5f : lowestOfTier ? min : min + (max - min) * Random.value;
        v *= mul;
        // 百分比表内已是百分点数字（如 5 = 5%），运行时 CritRate 用 0~1
        if (IsRateAttr(attrId))
            v *= 0.01f;
        return v;
    }

    /// <summary>是否为「百分比/速率」类词条（表里存百分点，运行时 ×0.01 且不乘章节成长）。真源唯一，EquipAffixRoller 复用。</summary>
    public static bool IsRateAttr(string id)
    {
        // 【2026-10-12 主人拍板】MS（移速）必须按百分比折算：装备移速基准是 0.96 世界单位/秒
        // （GameConfig.BASE_MOVE_SPEED），表里 MS 区间 1.5~12.5 若按「点」直加到速度上
        // 就是十几倍速（主人报「移速加12的鞋 走的跟飞一样快」）。×0.01 后 = 1.5%~12.5%，
        // 与天赋移速（AttrSystem:494 同口径）一致。
        // 【2026-10-19 主人拍板】POISON 进名单：游侠弓随机池「中毒:10」此前卷出 5~10 未除 100，
        // 且 isPercent=true 进 AttrSystem 走乘算（基础毒 0 ×(1+7)=0）→ 词条实战零效果、面板虚标 +700%。
        // ÷100 后 0.05~0.10（0.10 = 10%，AttrType.Poison 注释口径），TryMapAttr 同时强制改加算。
        // 【2026-10-19 主人拍板】ELE_DMG 出名单：火/冰结算一直按「点」×0.01（UnitBase.Combat
        // FIRE/ICE_BONUS_PER_POINT，09-26 拍板「词缀值 5 = +5%」），÷100 会让掉落火伤存 0.08 再进
        // 乘算 → 0×1.08=0 完全无效。现在掉落存点值 3~30（CSV 百分比 = 点值）→ TryMapAttr 强制加算
        // → 实战 +3%~30%，与抽奖词缀（3~9 点）、林语法杖模板（8.4 点）三处口径统一。
        return id == "CRIT_RATE" || id == "CRIT_DMG" || id == "ATK_SPD" || id == "DMG_RED"
            || id == "DODGE" || id == "LIFE_STEAL" || id == "POISON" || id == "HEAL"
            || id == "HP_REGEN" || id == "CONTROL_RES" || id == "ANTI_CRIT" || id == "MS";
    }

    /// <summary>
    /// 【2026-12-28 调装备成长】是否走「防具成长压缩」的平属性：HP / DEF / MAGIC_DEF / 力量 / 智力。
    /// 这五类是按章节线性膨胀最厉害、且（防御）受 def/(def+100) 封顶 75% 限制的生存/基础属性；
    /// ATK / MAGIC_ATK（武器锚定敌人均值）与速率类（IsRateAttr 恒 1）不在名单内。
    /// </summary>
    public static bool IsArmorGrowthAttr(string attrId)
        => attrId == "HP" || attrId == "DEF" || attrId == "MAGIC_DEF" || attrId == "STRENGTH" || attrId == "INTELLIGENCE";

    /// <summary>
    /// 装备平属性的章节成长倍率（2026-12-28 调装备成长；主属性、随机词条、洗炼三处共用本出口）：
    /// <para>· 速率类（IsRateAttr）→ 1（百分比不随章节放大，原口径）；</para>
    /// <para>· 防具类平属性（IsArmorGrowthAttr）→ 1 + (chapterGrowth − 1) × EQUIP_ARMOR_GROWTH_FACTOR（combat_tuning，缺省 0.5）；</para>
    /// <para>· 其余（ATK / MAGIC_ATK / 射程等）→ chapterGrowth 原口径。</para>
    /// </summary>
    public static float GrowthOfAttr(string attrId, float chapterGrowth)
    {
        if (IsRateAttr(attrId)) return 1f;
        if (IsArmorGrowthAttr(attrId))
            return 1f + (chapterGrowth - 1f) * GameConfig.EquipArmorGrowthFactor;
        return chapterGrowth;
    }

    // ============================================================================
    // 【2026-11-13 主人拍板】「所有战斗中掉落的装备不能比玩家自带的初级装备属性更低」
    // 根因（三处折扣叠加，只发生在掉落路径 RiftEquipGenerator）：
    //   ① equip_rarity_rules.csv 普通品质 BaseMul = 0.9；② 第一章 chapterGrowth = 0.88；
    //   ③ 方案A 武器锚定取模板攻击值，普通档模板不少只有 6.6（甚至更低）。
    //   → Ch1 普通武器攻击常掉到 3.5~5.8、防具 DEF 掉到 2 点上下。
    //   而初始武器走 GenerateFromTemplate → ApplyTableDrivenWeaponAttack，取 Common 区间
    //   4.5~6、不吃 0.9 / 0.88，所以「抽到很多都比初始还低」。两条生成路径数值口径分叉。
    // 口径（只抬下限，不改概率曲线 / 品质 / 词条条数 / 上限封顶 / 引导确定性）：
    //   实现方式 =「整条随机分布平移」，不是把低值硬钳到下限；这样下限达标且随机区间宽度不变，
    //   不会重演 2026-10-20「两次抽出同一个武器 数值都一样」。
    //   · 攻击 / 魔攻：下限 = 本局开局发的初级主手武器实际攻击值，钳在普通档上限
    //     （CommonMax = 6）以内 —— 玩家换上更强装备后，下限不会跟着水涨船高；
    //     引导局 / 取不到实例时用 CommonMax（确定性，且保证首抽也 ≥ 任意初始武器）。
    //   · 防御 / 魔防：下限 = 初始副手盾实际防御（同样钳在普通档内），没盾就取普通档下限。
    //   · 其它数值属性：下限 = 该属性普通档区间下限（equip_attr_ranges.csv），
    //     把 0.9 × 0.88 压到「初级档」以下的那部分补回来；稀有 / 传奇区间远高于此，不受影响。
    //   · 百分比 / 速率类：RollAttrValue 里已 ×0.01，下限同步 ×0.01；射程等小数类按表内原值。
    // 唯一生效点：本文件 GenerateOne（关卡结算掉落 / 无限裂隙宝箱 / 抽奖池 / 引导宝箱 / 局内商店
    // 全部走它），故所有战斗内产出的装备一次性覆盖，不用逐个调用点补。
    // ============================================================================
    struct StarterBaseline
    {
        public float Attack;
        public float Defense;
    }

    /// <summary>采集「初级装备」基准：每生成一件读一次当前穿戴，不缓存、不跨局、不写存档。</summary>
    static StarterBaseline CaptureStarterBaseline(PlayerJobId job, bool fixedForTutorial)
    {
        bool magic = PlayerJobBaseStats.IsMagicJob(job);
        string atkId = magic ? "MAGIC_ATK" : "ATK";
        // 【2026-11-13 主人拍板「抽到的必须比初始武器好」】攻击基准上界 = 普通档上限 ×1.05
        //（真源 equip_attr_ranges 表 CommonMax，不再写死 6）：初始武器走 Common 区间 4.5~6，
        // 任何初始值 ≤ CommonMax，×1.05 即严格好于初始；换上更强装备也不会水涨船高。
        float atkCap = CommonBound(atkId, false, 6f) * 1.05f;
        float defCap = CommonBound("DEF", false, 6f);
        float defMin = CommonBound("DEF", true, 2.5f);

        // 引导局必须确定性（2026-10-12「每次引导战力一样」）：不读随机生成的初始武器数值。
        var baseline = new StarterBaseline { Attack = atkCap, Defense = defMin };
        if (fixedForTutorial) return baseline;

        // InstanceQuiet：战斗外 / 系统未装配时返回 null，不建空物体、不刷 Error。
        var bag = BattleBagSystem.InstanceQuiet;
        if (bag == null) return baseline;

        var main = bag.GetEquippedInLogicalSlot(EquipSlotType.MainHand);
        float starterAtk = MaxFlatAttr(main, magic ? AttrType.MagicAttack : AttrType.Attack);
        if (starterAtk > 0f)
            baseline.Attack = Mathf.Min(starterAtk, atkCap);

        var off = bag.GetEquippedInSlot(EquipSlotType.OffHand);
        float starterDef = MaxFlatAttr(off, AttrType.Defense);
        if (starterDef > 0f)
            baseline.Defense = Mathf.Clamp(starterDef, defMin, defCap);
        return baseline;
    }

    /// <summary>
    /// 【2026-11-13 主人拍板「按章节的平均值加系数」】本章普通怪（排除 Boss）baseAttack 平均值。
    /// 真源 monster_stats 表；失败 LogError 不静默兜底（返回 0 → 调用方退回模板锚定口径，错误可见）。
    /// </summary>
    static float EnemyAvgBaseAtk(int chapter)
    {
        if (!MonsterStatsTable.TryGetChapterAverage(chapter, out _, out float avgAtk) || avgAtk <= 0f)
        {
            Debug.LogError($"[RiftEquipGenerator] 第 {chapter} 章取不到普通怪平均攻击（monster_stats 缺数据？），本次攻击退回模板锚定口径");
            return 0f;
        }
        return avgAtk;
    }

    public static float CommonBound(string attrId, bool min, float fallback)
    {
        return RiftEquipTables.TryGetRange(attrId, out var r) ? (min ? r.CommonMin : r.CommonMax) : fallback;
    }

    static float MaxFlatAttr(EquipInstance eq, AttrType type)
    {
        if (eq == null || eq.attrBonus == null) return 0f;
        float best = 0f;
        for (int i = 0; i < eq.attrBonus.Count; i++)
        {
            var b = eq.attrBonus[i];
            if (b == null || b.isPercent || b.attrType != type) continue;
            if (b.value > best) best = b.value;
        }
        return best;
    }

    /// <summary>该属性 id 的「不低于初级装备」下限（StarterFloor 的同源可复用版，供 EquipAffixRoller 洗炼侧使用）；返回 0 = 不钳。</summary>
    public static float StarterFloorFor(string attrId, float attack, float defense)
    {
        if (string.IsNullOrEmpty(attrId)) return 0f;
        if (!RiftEquipTables.TryGetRange(attrId, out var r)) return 0f;
        float scale = IsRateAttr(attrId) ? 0.01f : 1f;   // 速率类在 RollAttrValue 里已折算成小数
        float floor = r.CommonMin * scale;
        switch (attrId)
        {
            case "ATK":
            case "MAGIC_ATK": floor = Mathf.Max(floor, attack); break;
            case "DEF":
            case "MAGIC_DEF": floor = Mathf.Max(floor, defense); break;
        }
        return floor;
    }

    /// <summary>该属性 id 的「不低于初级装备」下限；返回 0 = 不钳（无表 / 未落地词条）。</summary>
    static float StarterFloor(string attrId, StarterBaseline baseline)
        => StarterFloorFor(attrId, baseline.Attack, baseline.Defense);

    /// <summary>本次 roll 的理论最小值（与 RollAttrValue 同口径：品质档 + 品质修正 + 速率折算 + 章节成长）。</summary>
    static float RolledMin(string attrId, string rarityId, float mul, float growth)
    {
        if (!RiftEquipTables.TryGetRange(attrId, out var r)) return 0f;
        float lo = rarityId == "UNCOMMON" ? r.UncommonMin
                 : rarityId == "RARE" ? r.RareMin
                 : rarityId == "LEGEND" ? r.LegendMin
                 : r.CommonMin;
        return lo * mul * growth * (IsRateAttr(attrId) ? 0.01f : 1f);
    }

    /// <summary>
    /// 把低于下限的整条随机分布平移上来，而不是把每个低值硬钳到下限。
    /// 因为 value 恒 ≥ rolledMin，平移后恒 ≥ floor；rolledMin 本就达标时原样返回
    ///（稀有 / 传奇、后期章节、模板高攻武器一律不受影响）。
    /// </summary>
    public static float LiftToStarterFloor(float value, float rolledMin, float floor)
    {
        if (floor <= 0f || rolledMin >= floor) return value;
        return value + (floor - rolledMin);
    }

    /// <summary>
    /// 掉落装备属性整体加成：非百分比、非射程词条数值 +bonus。
    /// 速率/百分比类（暴击、攻速、吸血、射程…）不参与，避免 +10 变成 +1000%。
    /// </summary>
    public static float ApplyDropBonus(string attrId, float value, float bonus)
    {
        if (bonus == 0f) return value;
        if (string.IsNullOrEmpty(attrId)) return value;
        if (IsRateAttr(attrId)) return value;
        if (attrId == "RANGE") return value; // 【2026-10-20】射程已是身位小数（0.15~0.8），掉落加成（+10 级别）不能往上叠
        return value + bonus;
    }

    /// <summary>
    /// 2026-09-26 主人拍板：毒伤只给游侠，职业白名单走表，不写死。
    /// 用带职业参数的 TryResolveCombatAttr：不在本职业白名单内的词缀（如毒）映射直接失败，不进 EquipInstance。
    /// </summary>
    public static bool TryMapAttr(string attrId, float value, PlayerJobId job, out AttrBonusData bonus)
    {
        bonus = null;
        if (!RiftEquipTables.TryResolveCombatAttr(attrId, job, out AttrType type, out bool isPercent))
            return false;
        // 【2026-10-20 主人拍板】RANGE 改「身位」口径：equip_attr_ranges.csv 的区间
        // 现在直接存世界单位（普通 0.15~0.3 / 传奇 0.5~0.8），不再 ÷100 像素换算
        //（旧写法把表值当像素 ÷100，5 点 → 0.05 世界单位，穿上无感、面板显示「射程+0」）。
        // 【2026-10-19 主人拍板】Poison / FireDamage 与暴击系同口径强制改加算：
        // 两者基础值都是 0（加成量属性），isPercent=true 会走 AttrSystem 乘算 0×(1+v)=0 —— 词条直接失效
        //（WeaponAffixSystem.cs 10-10 注释里 PhyPower / MagicPower 踩过同一个坑）。
        // Poison 存小数（0.10 = 10%）、FireDamage 存点值（5 = +5%），加算后各自与结算口径一致。
        if (type == AttrType.CritRate || type == AttrType.CritDamage || type == AttrType.Dodge || type == AttrType.LifeSteal
            || type == AttrType.Poison || type == AttrType.FireDamage)
            isPercent = false;
        if (type == AttrType.AttackSpeed)
            isPercent = true;
        bonus = new AttrBonusData { attrType = type, value = value, isPercent = isPercent };
        return true;
    }
}
