using System.Collections.Generic;
using UnityEngine;
using System;

/// <summary>
/// 装备实例：运行时掉落的装备都是实例，同模板可以生成不同星级/等级/词条/品质的装备，图标复用模板
/// 优先级：品质 > 星级 > 等级
/// </summary>
[Serializable]
public class EquipInstance
{
    public string templateId;
    [NonSerialized] public EquipTemplate template;

    public Rarity rarity;
    public int star;
    /// <summary>强化等级 +0～+10（与星级独立；影响基础属性乘区）。</summary>
    public int enhanceLevel;
    /// <summary>attrBonus 中前 N 条为基础属性（可吃强化/稀有度系数），其后为随机词条。</summary>
    public int baseAttrCount;
    /// <summary>该装备已洗练次数（2026-12-27 主人拍板按单件装备累加洗练石消耗，不按天；落盘见 EquipmentData.reforgeCount）。</summary>
    public int reforgeCount;
    /// <summary>
    /// 掉落来源章节（1~8，2026-12-27 词条池统一）：洗炼按「装备掉落章节」取词条池与数值区间（第一章掉的就在第一章池子里洗）。
    /// 0 = 老档/模板生成件未记录 → 洗炼回退玩家当前章节（见 EquipAffixRoller.ResolveChapter）。
    /// </summary>
    public int sourceChapter;
    public int requireLevel;
    public List<AttrBonusData> attrBonus = new List<AttrBonusData>();
    public List<EnchantData> enchants = new List<EnchantData>();
    public int gridWidth;
    public int gridHeight;
    public string equipName;
    public Sprite icon;
    public AttrBonusData globalBonus;

    // === 槽位信息 ===
    public EquipSlotType slotType;
    public WeaponType weaponType;
    public WeaponHandSlot weaponHand;
    public string grantSkillId;
    public List<AttrBonusData> skillPassives = new List<AttrBonusData>();
    public WeaponAttackType weaponAttackType;
    public ArmorPrefix armorPrefix;
    /// <summary>外观资源映射表 ID（IMG_*）</summary>
    public string appearanceId;
    /// <summary>解析后的 SPUM 名；优先于 template.spumName</summary>
    public string spumNameOverride;
    /// <summary>实例级武器逻辑类型覆盖（-1=跟模板/路径推断）。职业发装可写死，避免污染 EquipTemplate SO。</summary>
    public int weaponKindOverride = -1;

    public string ResolveSpumName()
    {
        if (!string.IsNullOrEmpty(spumNameOverride))
            return spumNameOverride;
        string fromMap = EquipAppearanceTables.ResolveSpumName(appearanceId, null);
        if (!string.IsNullOrEmpty(fromMap))
            return fromMap;
        return template != null ? template.spumName : null;
    }

    /// <param name="overrideRarity">true 时用 forcedRarity 覆盖模板品质。</param>
    public static EquipInstance GenerateFromTemplate(EquipTemplate template, int bonusStar = 0, int heroLevel = 1, bool overrideRarity = false, Rarity forcedRarity = Rarity.Common)
    {
        EquipInstance inst = new EquipInstance();
        template.ResolveIcon();
        inst.template = template;
        inst.templateId = template.templateId;
        inst.icon = template.icon;
        // 【2026-12-24 主人拍板「装备都按一个格占，没有占多格的设定了」】
        // 全项目装备实例统一 1×1，不再从模板读 gridWidth/gridHeight（模板字段保留兼容配置指纹，但不再影响占格）。
        inst.gridWidth = 1;
        inst.gridHeight = 1;
        inst.equipName = template.equipName;
        inst.globalBonus = template.globalBonus;
        inst.enhanceLevel = 0;

        // 槽位信息
        inst.slotType = template.slotType;
        inst.weaponType = template.weaponType;
        inst.weaponHand = template.weaponHand;
        inst.grantSkillId = template.grantSkillId;
        inst.skillPassives = CopySkillPassives(template.skillPassives);
        inst.weaponAttackType = template.weaponAttackType;
        inst.weaponKindOverride = template.weaponKindOverride;
        if (WeaponLoadoutRules.IsLoadoutItem(inst))
            inst.slotType = WeaponLoadoutRules.ResolveLogicalSlot(inst);
        inst.armorPrefix = template.armorPrefix;

        // 品质和星级
        inst.rarity = overrideRarity ? forcedRarity : template.baseRarity;
        int maxStar = (int)inst.rarity;
        inst.star = UnityEngine.Random.Range(0, Mathf.Min(3, maxStar)) + bonusStar;
        inst.star = Mathf.Clamp(inst.star, 0, maxStar);

        inst.requireLevel = Mathf.Max(1, heroLevel + UnityEngine.Random.Range(-3, 2));

        // 基础属性（星级 × 稀有度系数）
        float starMultiplier = 1 + inst.star * 0.1f;
        float rarityMul = EquipDropRules.RarityBaseMul(inst.rarity);
        foreach (var baseAttr in template.baseAttr)
        {
            inst.attrBonus.Add(new AttrBonusData
            {
                attrType = baseAttr.attrType,
                value = baseAttr.value * starMultiplier * rarityMul,
                isPercent = baseAttr.isPercent
            });
        }
        inst.baseAttrCount = inst.attrBonus.Count;

        // 武器：按 Kind 词条池 + 稀有度词条数 + 前缀命名
        if (inst.slotType == EquipSlotType.MainHand || inst.slotType == EquipSlotType.OffHand)
        {
            ApplyTableDrivenWeaponAttack(inst, template, starMultiplier, rarityMul);
            EquipRollCeiling.ClampInstanceBaseAttrs(inst);
            if (!template.isAnchor)
                WeaponAffixSystem.ApplyWeaponRoll(inst);
            else
                // 2026-10-11 主人拍板「以后都统一这种命名规则，不管是什么」：
                // 锚点装备（初始装）不走词条命名，但稀有度前缀照样要加，不能成为唯一的例外。
                inst.equipName = WeaponAffixSystem.RarityPrefix(inst.rarity)
                                 + EquipNameGen.DisplayName(template);
            return inst;
        }

        // 旧版装甲前缀（双属性）仍保留
        if (IsArmorSlot(inst.slotType) && inst.armorPrefix != ArmorPrefix.None)
        {
            GeneratePrefixAttr(inst);
        }

        if (inst.slotType == EquipSlotType.Cape)
        {
            GenerateCapeAttr(inst);
        }

        EquipRollCeiling.ClampInstanceBaseAttrs(inst);

        // 设计文档：防具按稀有度滚词条 + 前缀命名（覆盖旧的高星随机）
        if (!template.isAnchor)
            ArmorAffixSystem.ApplyArmorRoll(inst);
        else
            inst.equipName = WeaponAffixSystem.RarityPrefix(inst.rarity)
                             + EquipNameGen.DisplayName(template);
        return inst;
    }


    static void ApplyTableDrivenWeaponAttack(EquipInstance inst, EquipTemplate template, float starMultiplier, float rarityMul)
    {
        if (inst?.attrBonus == null || template == null) return;
        // 【2026-10-25 主人拍板「把副手的随机攻击属性去掉」】副手（抽奖池里只有盾，2026-10-18 拍板）
        // 不再掷攻击条目：盾牌只保留模板自带属性（防御）与副手词条池（防御/血量/闪避/吸血，本就无攻击）。
        // 运行时封顶 EquipStatRollup.CapOffHandAttack 保留 —— 兼容旧存档里已生成的副手攻击词条。
        if (inst.slotType == EquipSlotType.OffHand) return;
        // 仅训练剑用普通档 70%；其它按稀有度掷 equip_attr_ranges
        bool isStarter = !string.IsNullOrEmpty(template.templateId)
            && template.templateId.IndexOf("training", System.StringComparison.OrdinalIgnoreCase) >= 0;
        // 2026-10-09 主人拍板：武器主攻击值按职业取表行。
        // 旧写法 RollAttrFlat("ATK") 写死，导致法师/牧师的魔攻走 equip_attr_ranges.csv 的 ATK 行，
        // 该表专为法系设的 MAGIC_ATK 行（区间 52~74）在「路径B：正式/回退武器」从未被读。
        // 按当前职业分流：法系取 "MAGIC_ATK"，物理取 "ATK"（与下方 CurrentAttackAttr 写入的属性对齐）。
        // 注：训练剑(isStarter)是引导用物理武器，CommonMid("ATK") 保持不动；仅正式/回退武器走职业分流。
        float tableAtk = isStarter
            ? RiftEquipTables.CommonMid("ATK", 0.7f)
            : RiftEquipTables.RollAttrFlat(PlayerJobBaseStats.CurrentAttackAttr() == AttrType.MagicAttack ? "MAGIC_ATK" : "ATK", inst.rarity, 1f);
        if (tableAtk <= 0.01f) return;
        float finalAtk = tableAtk * starMultiplier * rarityMul;
        // [BALANCE-TEMP] 打印每件主手实际贡献的平攻（2026-10-25 起副手不掷攻击、不走此日志）
        Debug.Log($"[BALANCE] equip={template?.templateId} slot={inst.slotType} rarity={inst.rarity} " +
                  $"isStarter={isStarter} tableAtk={tableAtk:F2} star={starMultiplier:F2} " +
                  $"rarityMul={rarityMul:F2} finalAtk={finalAtk:F2}");
        // 2026-09-29：武器攻击力按**当前职业**分流 —— 法师/牧师落 MagicAttack，其余落 Attack。
        // 之前一律写 Attack，导致法师拿法杖只涨物攻、魔攻纹丝不动（暮火之杖 21 点全给了物攻）。
        // 按职业而不是按武器类型：主人已拍板「中途不能换职业」，且掉落池本就按职业分
        // （RiftEquipGenerator），这样跨类型穿装也不会把攻击力加到用不上的那一侧。
        AttrType atkAttr = PlayerJobBaseStats.CurrentAttackAttr();
        bool wrote = false;
        for (int i = 0; i < inst.attrBonus.Count; i++)
        {
            var b = inst.attrBonus[i];
            if (b == null || b.attrType != atkAttr || b.isPercent) continue;
            b.value = finalAtk;
            wrote = true;
            break;
        }
        if (!wrote)
        {
            inst.attrBonus.Insert(0, new AttrBonusData { attrType = atkAttr, value = finalAtk, isPercent = false });
            inst.baseAttrCount = Mathf.Max(inst.baseAttrCount, 1);
        }
    }


    static List<AttrBonusData> CopySkillPassives(List<AttrBonusData> src)
    {
        var dst = new List<AttrBonusData>();
        if (src == null) return dst;
        for (int i = 0; i < src.Count; i++)
        {
            var b = src[i];
            if (b == null) continue;
            dst.Add(new AttrBonusData
            {
                attrType = b.attrType,
                value = b.value,
                isPercent = b.isPercent
            });
        }
        return dst;
    }

    /// <summary>
    /// 判断是否是防具槽位
    /// </summary>
    private static bool IsArmorSlot(EquipSlotType slot)
    {
        return slot == EquipSlotType.Head || slot == EquipSlotType.Chest ||
               slot == EquipSlotType.Hands || slot == EquipSlotType.Feet;
    }

    /// <summary>
    /// 防具前缀生成双属性
    /// </summary>
    private static void GeneratePrefixAttr(EquipInstance inst)
    {
        switch (inst.armorPrefix)
        {
            case ArmorPrefix.Berserk:
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Strength, value = 2 + (int)inst.rarity, isPercent = false });
                // 2026-09-29：防具不区分武器类型，攻击% 按**当前职业**分流（法师/牧师 → MagicAttack）
                inst.attrBonus.Add(new AttrBonusData { attrType = PlayerJobBaseStats.CurrentAttackAttr(), value = 0.1f + (int)inst.rarity * 0.02f, isPercent = true });
                break;
            case ArmorPrefix.Arcane:
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Intelligence, value = 2 + (int)inst.rarity, isPercent = false });
                // 2026-10-10：isPercent true → false。MagicPower 是「加成量」（基础值恒为 0、乘算恒等于 0），
                // 防具前缀 Arcane（秘法）原来完全无效。改加算后与派生口径一致（+0.10 ~ +0.18）。
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.MagicPower, value = 0.1f + (int)inst.rarity * 0.02f, isPercent = false });
                break;
            case ArmorPrefix.Holy:
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Vitality, value = 2 + (int)inst.rarity, isPercent = false });
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.MaxHp, value = 0.1f + (int)inst.rarity * 0.03f, isPercent = true });
                break;
            case ArmorPrefix.Steadfast:
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Vitality, value = 2 + (int)inst.rarity, isPercent = false });
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Defense, value = 0.1f + (int)inst.rarity * 0.03f, isPercent = true });
                break;
            case ArmorPrefix.Sage:
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Intelligence, value = 2 + (int)inst.rarity, isPercent = false });
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.CooldownReduce, value = 0.05f + (int)inst.rarity * 0.01f, isPercent = true });
                break;
            case ArmorPrefix.Swift:
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Agility, value = 2 + (int)inst.rarity, isPercent = false });
                inst.attrBonus.Add(new AttrBonusData { attrType = AttrType.Dodge, value = 0.03f + (int)inst.rarity * 0.01f, isPercent = true });
                break;
        }
    }

    /// <summary>
    /// 披风独立生成属性
    /// </summary>
    private static void GenerateCapeAttr(EquipInstance inst)
    {
        // 披风随机给一个基础属性加成
        AttrType[] capeAttrs = { AttrType.Strength, AttrType.Intelligence, AttrType.Agility, AttrType.Vitality };
        AttrType randomAttr = capeAttrs[UnityEngine.Random.Range(0, capeAttrs.Length)];
        inst.attrBonus.Add(new AttrBonusData
        {
            attrType = randomAttr,
            value = 1 + (int)inst.rarity * 0.5f,
            isPercent = false
        });
    }

    /// <summary>
    /// 获取可随机到的属性列表（按槽位过滤）
    /// </summary>
    private static List<AttrType> GetRollableAttrs(EquipSlotType slot)
    {
        List<AttrType> attrs = new List<AttrType>();
        if (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand)
        {
            // 武器可随机到的属性
            // 2026-09-29：攻击条目按职业取 Attack 或 MagicAttack，不要两侧都放进去
            // （否则物理职业会随机到一条永远用不上的魔攻词条）
            attrs.AddRange(new[] { PlayerJobBaseStats.CurrentAttackAttr(), AttrType.AttackSpeed, AttrType.CritRate,
                AttrType.FireDamage, AttrType.IceDamage, AttrType.LifeSteal,
                AttrType.PhyPower, AttrType.MagicPower });
        }
        else
        {
            // 防具可随机到的属性
            attrs.AddRange(new[] { AttrType.MaxHp, AttrType.Defense, AttrType.MoveSpeed,
                AttrType.Dodge, AttrType.LifeSteal, AttrType.CooldownReduce,
                AttrType.ExpBonus, AttrType.GoldBonus });
        }
        return attrs;
    }

    private static float RandomAttrValue(AttrType attr, Rarity rarity)
    {
        float rarityMultiplier = (int)rarity * 0.5f;
        switch (attr)
        {
            case AttrType.Attack: return 2 + UnityEngine.Random.Range(1, 5) * rarityMultiplier;
            // 2026-09-29：与 Attack 同档，否则随机到魔攻会落进 default
            case AttrType.MagicAttack: return 2 + UnityEngine.Random.Range(1, 5) * rarityMultiplier;
            case AttrType.MaxHp: return 10 + UnityEngine.Random.Range(5, 20) * rarityMultiplier;
            case AttrType.AttackSpeed: return 0.05f + UnityEngine.Random.Range(0.02f, 0.1f) * rarityMultiplier;
            case AttrType.CritRate: return 0.02f + UnityEngine.Random.Range(0.01f, 0.05f) * rarityMultiplier;
            case AttrType.MoveSpeed: return 0.1f + UnityEngine.Random.Range(0.05f, 0.2f) * rarityMultiplier;
            case AttrType.Defense: return 2 + UnityEngine.Random.Range(1, 4) * rarityMultiplier;
            case AttrType.LifeSteal: return 0.03f + UnityEngine.Random.Range(0.01f, 0.03f) * rarityMultiplier;
            case AttrType.Dodge: return 0.02f + UnityEngine.Random.Range(0.01f, 0.04f) * rarityMultiplier;
            case AttrType.FireDamage: return 3 + UnityEngine.Random.Range(1, 6) * rarityMultiplier;
            case AttrType.IceDamage: return 3 + UnityEngine.Random.Range(1, 6) * rarityMultiplier;
            case AttrType.CooldownReduce: return 0.05f + UnityEngine.Random.Range(0.02f, 0.08f) * rarityMultiplier;
            case AttrType.PhyPower: return 0.05f + UnityEngine.Random.Range(0.02f, 0.1f) * rarityMultiplier;
            case AttrType.MagicPower: return 0.05f + UnityEngine.Random.Range(0.02f, 0.1f) * rarityMultiplier;
            case AttrType.ExpBonus: return 0.05f + UnityEngine.Random.Range(0.02f, 0.1f) * rarityMultiplier;
            case AttrType.GoldBonus: return 0.05f + UnityEngine.Random.Range(0.02f, 0.1f) * rarityMultiplier;
            default: return 1;
        }
    }

    /// <summary>
    /// 【2026-12-27 战力口径统一】深拷贝一份可用实例（属性/词条/被动/附魔/全局加成全部独立）：
    /// 城镇战力与开战发装共用同一份标准掷点母本（见 PlayerJobDefs.GetCanonical*），
    /// 取出时必须拷贝，避免战斗改 requireLevel/slotType/词条时污染母本导致下次城镇读数漂移。
    /// </summary>
    public EquipInstance CloneForUse()
    {
        var c = (EquipInstance)MemberwiseClone();
        c.attrBonus = new List<AttrBonusData>();
        if (attrBonus != null)
        {
            for (int i = 0; i < attrBonus.Count; i++)
            {
                var b = attrBonus[i];
                c.attrBonus.Add(b == null ? null : new AttrBonusData
                {
                    attrType = b.attrType, value = b.value, isPercent = b.isPercent, isCore = b.isCore,
                    affixQuality = b.affixQuality
                });
            }
        }
        c.skillPassives = new List<AttrBonusData>();
        if (skillPassives != null)
        {
            for (int i = 0; i < skillPassives.Count; i++)
            {
                var b = skillPassives[i];
                c.skillPassives.Add(b == null ? null : new AttrBonusData
                {
                    attrType = b.attrType, value = b.value, isPercent = b.isPercent, isCore = b.isCore,
                    affixQuality = b.affixQuality
                });
            }
        }
        c.enchants = new List<EnchantData>();
        if (enchants != null)
        {
            for (int i = 0; i < enchants.Count; i++)
            {
                var e = enchants[i];
                c.enchants.Add(e == null ? null : new EnchantData
                {
                    enchantName = e.enchantName, attrType = e.attrType, value = e.value, isPercent = e.isPercent
                });
            }
        }
        if (globalBonus != null)
        {
            var g = globalBonus;
            c.globalBonus = new AttrBonusData
            {
                attrType = g.attrType, value = g.value, isPercent = g.isPercent, isCore = g.isCore,
                affixQuality = g.affixQuality
            };
        }
        return c;
    }

    public int GetSortWeight()
    {
        return (int)rarity * 100 + star * 10 + requireLevel;
    }
}