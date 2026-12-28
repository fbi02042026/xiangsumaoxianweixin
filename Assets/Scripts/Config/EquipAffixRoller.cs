using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 词条品质（2026-12-27 新增，《词条池与洗炼统一规则》）。
/// <para>数值 1~5 与 <see cref="Rarity"/> 枚举同号（普通=Common / 优秀=Uncommon / 稀有=Rare / 史诗=Epic / 传奇=Legendary），
/// UI 分色可直接 <c>RarityPalette.Get((Rarity)(int)q)</c>；0 = 未标记（老存档词条 / 非随机词条）。</para>
/// </summary>
public enum AffixQuality
{
    None = 0,
    Normal = 1,
    Uncommon = 2,
    Rare = 3,
    Epic = 4,
    Legend = 5,
}

/// <summary>
/// 词条统一抽取出口（2026-12-27，掉落与洗炼共用）：
/// 同一章节、同部位 → 同属性池 / 同词条品质概率 / 同数值区间（第一章掉的什么档，第一章洗的就是什么档）。
/// <para>流程：先按 affix_quality_rules 抽词条品质 → 按 affix_pool（章节闸/品质闸/职业白名单/已占用属性）加权抽属性
/// → 按 affix_value_band 对应品质区间抽数值。</para>
/// <para>数值 = 区间随机 × 品质 valueMul × 装备品质 affixMul × 章节成长（百分比/速率类不乘，判据 RiftEquipGenerator.IsRateAttr）
/// → 掉落加成（非百分比/非射程）→ 保底平移（StarterFloor）→ 难度系数；
/// 洗炼「传奇词条 = 核心词条」（<see cref="AttrBonusData.isCore"/>）。</para>
/// <para>⚠ 掉落侧（RiftEquipGenerator）与洗炼侧（EquipReforgeSystem）只许调本类，不许各自再写一套池/区间。</para>
/// </summary>
public static class EquipAffixRoller
{
    /// <summary>「不低于初级装备」下限用的基准（与 RiftEquipGenerator.CaptureStarterBaseline 同口径）。</summary>
    public struct StarterBounds
    {
        public float Attack;
        public float Defense;
    }

    static bool _warnedFallback;

    // ============================== 词条品质 ==============================

    /// <summary>该词条品质在该章的有效权重（第 1 章史诗/传奇强制 0，双保险防调表误配）。</summary>
    public static float QualityWeight(int quality, int chapter)
    {
        var rule = AffixPoolTables.QualityOf(quality);
        if (rule == null) return 0f;
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        if (ch <= 1 && quality >= (int)AffixQuality.Epic) return 0f;
        return Mathf.Max(0f, rule.ChapterWeights[ch - 1]);
    }

    /// <summary>按章节权重抽词条品质；deterministic=true 取权重最高档（引导局确定性，不掷随机）。</summary>
    public static AffixQuality RollQuality(int chapter, bool deterministic = false)
    {
        AffixPoolTables.EnsureLoaded();
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        if (deterministic)
        {
            int bestQ = (int)AffixQuality.Normal;
            float bestW = -1f;
            for (int q = 1; q <= AffixPoolTables.QualityCount; q++)
            {
                float w = QualityWeight(q, ch);
                if (w > bestW) { bestW = w; bestQ = q; }
            }
            return (AffixQuality)bestQ;
        }
        float total = 0f;
        for (int q = 1; q <= AffixPoolTables.QualityCount; q++) total += QualityWeight(q, ch);
        if (total <= 0f) return AffixQuality.Normal;   // 表缺失：AffixPoolTables 已 LogError
        float roll = Random.value * total;
        float acc = 0f;
        for (int q = 1; q <= AffixPoolTables.QualityCount; q++)
        {
            acc += QualityWeight(q, ch);
            if (roll < acc) return (AffixQuality)q;
        }
        return AffixQuality.Normal;
    }

    /// <summary>该章洗出「传奇词条（=核心词条）」的概率（0~1），供概率公示文案与测试用。</summary>
    public static float LegendChance(int chapter)
    {
        float total = 0f, legend = 0f;
        for (int q = 1; q <= AffixPoolTables.QualityCount; q++)
        {
            float w = QualityWeight(q, chapter);
            total += w;
            if (q == (int)AffixQuality.Legend) legend += w;
        }
        return total > 0f ? legend / total : 0f;
    }

    /// <summary>各章核心（传奇）词条概率公示串：第1章 0% / 第2章 0% / … / 第8章 24%。</summary>
    public static string LegendChanceText()
    {
        var sb = new StringBuilder();
        for (int ch = 1; ch <= AffixPoolTables.MaxChapter; ch++)
        {
            if (ch > 1) sb.Append(" / ");
            sb.Append("第").Append(ch).Append("章 ")
              .Append(Mathf.RoundToInt(LegendChance(ch) * 100f)).Append("%");
        }
        return sb.ToString();
    }

    // ============================== 属性抽取 ==============================

    /// <summary>
    /// 按部位 × 职业 × 章节 × 词条品质抽一条属性（加权，不重复已占用）。
    /// 回退阶梯：① 正常过滤 → ② 忽略品质闸（某槽该品质无候选，告警一次）→ ③ 允许重复已占用 → ④ 两者都放开；
    /// 全部为空返回 false（调用方按 fail closed 处理：掉落提前结束该件、洗炼整单中止不扣费）。
    /// </summary>
    public static bool TryPickAttr(string slotId, PlayerJobId job, int chapter, AffixQuality quality,
        ICollection<string> exclude, bool deterministic, out string attrId)
    {
        attrId = null;
        AffixPoolTables.EnsureLoaded();
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        int q = Mathf.Clamp((int)quality, 1, AffixPoolTables.QualityCount);
        if (TryPick(slotId, job, ch, q, exclude, true, true, deterministic, out attrId)) return true;
        if (TryPick(slotId, job, ch, q, exclude, false, true, deterministic, out attrId))
        {
            WarnFallback(slotId, ch, q);
            return true;
        }
        if (TryPick(slotId, job, ch, q, exclude, true, false, deterministic, out attrId)) return true;
        if (TryPick(slotId, job, ch, q, exclude, false, false, deterministic, out attrId))
        {
            WarnFallback(slotId, ch, q);
            return true;
        }
        return false;
    }

    static bool TryPick(string slotId, PlayerJobId job, int chapter, int quality, ICollection<string> exclude,
        bool gateQuality, bool gateExclude, bool deterministic, out string attrId)
    {
        attrId = null;
        var rows = AffixPoolTables.PoolOf(slotId);
        if (rows == null || rows.Count == 0) return false;
        string jobName = PlayerJobDefs.Get(job).DisplayName;

        int total = 0;
        string bestId = null;
        int bestW = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!Eligible(r, job, jobName, chapter, quality, exclude, gateQuality, gateExclude)) continue;
            if (deterministic)
            {
                if (r.Weight > bestW) { bestW = r.Weight; bestId = r.AttrId; }
            }
            else
            {
                total += r.Weight;
            }
        }
        if (deterministic)
        {
            attrId = bestId;
            return !string.IsNullOrEmpty(bestId);
        }
        if (total <= 0) return false;

        int roll = Random.Range(0, total);
        int acc = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!Eligible(r, job, jobName, chapter, quality, exclude, gateQuality, gateExclude)) continue;
            acc += r.Weight;
            if (roll < acc) { attrId = r.AttrId; return true; }
        }
        return false;
    }

    static bool Eligible(AffixPoolTables.PoolRow r, PlayerJobId job, string jobName, int chapter, int quality,
        ICollection<string> exclude, bool gateQuality, bool gateExclude)
    {
        if (r.Weight <= 0) return false;
        if (chapter < r.FromChapter || chapter > r.ToChapter) return false;
        if (gateQuality && (quality < r.MinQuality || quality > r.MaxQuality)) return false;
        if (!string.IsNullOrEmpty(r.Jobs) && !ContainsToken(r.Jobs, jobName)) return false;
        if (!RiftEquipTables.IsCombatLanded(r.AttrId)) return false;
        if (!RiftEquipTables.IsAttrAllowedForJob(r.AttrId, job)) return false;
        if (gateExclude && exclude != null && exclude.Contains(r.AttrId)) return false;
        return true;
    }

    static bool ContainsToken(string list, string token)
    {
        if (string.IsNullOrEmpty(list) || string.IsNullOrEmpty(token)) return false;
        var parts = list.Split('|');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].Trim() == token) return true;
        return false;
    }

    static void WarnFallback(string slotId, int chapter, int quality)
    {
        if (_warnedFallback) return;
        _warnedFallback = true;
        Debug.LogWarning("[EquipAffixRoller] 词条池 slot=" + slotId + " 第" + chapter + "章 词条品质" + quality +
                         " 无候选，已回退忽略品质闸/已占用过滤 —— 请检查 affix_pool.csv 每槽×章×品质至少留一行");
    }

    // ============================== 统一入口 ==============================

    /// <summary>
    /// 抽一条随机词条（掉落随机词条段与洗炼共用；返回 null = 池/区间缺数据，调用方 fail closed）。
    /// <param name="chapterGrowth">章节成长倍率（由调用方按自己的主/副关上下文算好传入，保证掉落与洗炼同一套公式）。</param>
    /// <param name="excludeAttrs">已占用属性 ID（同件不重复）；命中后会写回集合。</param>
    /// <param name="lowestOfTier">保底升档件：按装备品质同号词条品质取区间下限（不掷随机）。</param>
    /// <param name="deterministic">引导局确定性：品质取最高权重档、属性取最大权重、数值取区间中值。</param>
    /// </summary>
    public static AttrBonusData RollOne(
        string slotId,
        PlayerJobId job,
        int chapter,
        float chapterGrowth,
        Rarity equipRarity,
        HashSet<string> excludeAttrs,
        float attrBonus,
        float difficultyMul,
        StarterBounds starterBounds,
        bool deterministic = false,
        bool lowestOfTier = false)
    {
        AffixPoolTables.EnsureLoaded();
        if (string.IsNullOrEmpty(slotId)) return null;
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        AffixQuality quality = lowestOfTier
            ? QualityForEquipRarity(equipRarity)
            : RollQuality(ch, deterministic);
        // 第 1 章硬闸（双保险：表权重为 0 之外，强制任何入口都掷不出史诗/传奇，含 lowestOfTier 保底路径）
        if (ch <= 1 && quality >= AffixQuality.Epic) quality = AffixQuality.Rare;
        if (!TryPickAttr(slotId, job, ch, quality, excludeAttrs, deterministic, out string attrId)) return null;
        if (!TryRollValue(attrId, quality, equipRarity, chapterGrowth, attrBonus, difficultyMul,
                starterBounds, deterministic, lowestOfTier, out float value)) return null;
        if (!RiftEquipGenerator.TryMapAttr(attrId, value, job, out var bonus)) return null;
        bonus.affixQuality = (int)quality;
        // 2026-12-27 主人拍板：原「核心词条 2%」并入传奇词条 —— 洗出传奇词条即核心词条（isCore 供 UI 上金牌/呼吸特效）。
        bonus.isCore = quality == AffixQuality.Legend;
        if (excludeAttrs != null) excludeAttrs.Add(attrId);
        return bonus;
    }

    static AffixQuality QualityForEquipRarity(Rarity rarity)
    {
        switch (rarity)
        {
            case Rarity.Uncommon: return AffixQuality.Uncommon;
            case Rarity.Rare: return AffixQuality.Rare;
            case Rarity.Epic: return AffixQuality.Epic;
            case Rarity.Legendary: return AffixQuality.Legend;
            default: return AffixQuality.Normal;
        }
    }

    static bool TryRollValue(string attrId, AffixQuality quality, Rarity equipRarity, float chapterGrowth,
        float attrBonus, float difficultyMul, StarterBounds starterBounds, bool deterministic, bool lowestOfTier,
        out float value)
    {
        value = 0f;
        if (!AffixPoolTables.TryGetBand(attrId, (int)quality, out var band)) return false;
        float ruleMul = AffixPoolTables.ValueMulOf((int)quality);
        float equipMul = RiftEquipTables.AffixMulOf(equipRarity);
        float lo = band.Min;
        float hi = band.Max < lo ? lo : band.Max;
        float roll = deterministic ? (lo + hi) * 0.5f
                   : lowestOfTier ? lo
                   : lo + (hi - lo) * Random.value;
        bool rate = RiftEquipGenerator.IsRateAttr(attrId);
        float scale = rate ? 0.01f : 1f;
        // 2026-12-28 调装备成长：防具类平属性（HP/DEF/MAGIC_DEF/力量/智力）成长压缩，与主属性同一出口 GrowthOfAttr
        float growth = RiftEquipGenerator.GrowthOfAttr(attrId, chapterGrowth);
        float v = roll * ruleMul * equipMul * scale * growth;
        v = RiftEquipGenerator.ApplyDropBonus(attrId, v, attrBonus);
        float minVal = lo * ruleMul * equipMul * scale * growth;
        if (attrBonus != 0f && !rate && attrId != "RANGE") minVal += attrBonus;
        float floor = RiftEquipGenerator.StarterFloorFor(attrId, starterBounds.Attack, starterBounds.Defense);
        v = RiftEquipGenerator.LiftToStarterFloor(v, minVal, floor);
        v *= difficultyMul;
        value = v;
        return true;
    }

    // ============================== 洗炼侧解析 ==============================

    /// <summary>装备 → 词条池 slotId（HEAD/CHEST/HAND/FOOT/CAPE/WEAPON_*）；识别不了返回 null（洗炼 fail closed）。
    /// jobHint（存档 EquipmentData.job）决定主手武器走哪个职业池；-1 = 未知按模板/当前职业推导。</summary>
    public static string ResolveSlotId(EquipInstance equip, int jobHint = -1)
    {
        if (equip == null) return null;
        switch (equip.slotType)
        {
            case EquipSlotType.Head: return "HEAD";
            case EquipSlotType.Chest: return "CHEST";
            case EquipSlotType.Hands: return "HAND";
            case EquipSlotType.Feet: return "FOOT";
            case EquipSlotType.Cape: return "CAPE";
            case EquipSlotType.OffHand: return "WEAPON_OFFHAND";
            case EquipSlotType.MainHand: return WeaponSlotIdOfJob(ResolveJob(equip, jobHint));
            default: return null;
        }
    }

    /// <summary>职业主武器池 ID（读 equip_slot_pools 的适用职业列，不写死第二份）；查不到返回 null。</summary>
    public static string WeaponSlotIdOfJob(PlayerJobId job)
    {
        string jobName = PlayerJobDefs.Get(job).DisplayName;
        var slots = RiftEquipTables.Slots;
        if (slots != null)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s == null || !s.IsWeapon || s.SlotId == "WEAPON_OFFHAND") continue;
                if (!string.IsNullOrEmpty(s.JobFilter) && s.JobFilter.Contains(jobName)) return s.SlotId;
            }
        }
        return null;
    }

    /// <summary>装备归属职业：jobHint（存档 EquipmentData.job）优先；其次按模板匹配职业（当前职业优先），最后回退当前职业。</summary>
    public static PlayerJobId ResolveJob(EquipInstance equip, int jobHint = -1)
    {
        if (jobHint >= 0 && jobHint <= (int)PlayerJobId.Heavy) return (PlayerJobId)jobHint;
        PlayerJobId cur = PlayerJobDefs.GetSelected();
        if (equip != null && equip.template != null
            && (equip.slotType == EquipSlotType.MainHand || equip.slotType == EquipSlotType.OffHand))
        {
            if (PlayerJobDefs.TemplateMatchesJob(equip.template, cur)) return cur;
            for (int j = 0; j <= (int)PlayerJobId.Heavy; j++)
            {
                var pj = (PlayerJobId)j;
                if (PlayerJobDefs.TemplateMatchesJob(equip.template, pj)) return pj;
            }
        }
        return cur;
    }

    /// <summary>洗炼取池章节 = 装备掉落章节（sourceChapter）；老档/模板件未记录（0）回退玩家当前章。</summary>
    public static int ResolveChapter(EquipInstance equip)
    {
        if (equip != null && equip.sourceChapter >= 1)
            return Mathf.Clamp(equip.sourceChapter, 1, AffixPoolTables.MaxChapter);
        int ch = 1;
        var cm = ChapterManager.Instance;
        if (cm != null) ch = cm.currentChapter;
        return Mathf.Clamp(ch, 1, AffixPoolTables.MaxChapter);
    }

    /// <summary>洗炼用的章节成长倍率：取该章章末上限（与副本/裂隙等非主线来源同一口径；洗炼不依赖玩家当前打到章内第几关）。</summary>
    public static float ChapterEndGrowth(int chapter)
    {
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        int subs = Mathf.Max(1, GameConfig.StagesPerGrandOf(ch));
        return ChapterStatScaleTable.Get(ch) * GameConfig.GetStageStatScaleMonotonic(subs - 1, subs);
    }

    /// <summary>洗炼用「不低于初级装备」基准：与掉落侧无背包时的默认基准一致（不读玩家当前穿戴，避免随换装漂移）。</summary>
    public static StarterBounds DefaultStarterBounds(PlayerJobId job)
    {
        string atkId = PlayerJobBaseStats.IsMagicJob(job) ? "MAGIC_ATK" : "ATK";
        return new StarterBounds
        {
            Attack = RiftEquipGenerator.CommonBound(atkId, false, 6f) * 1.05f,
            Defense = RiftEquipGenerator.CommonBound("DEF", true, 2.5f)
        };
    }
}
