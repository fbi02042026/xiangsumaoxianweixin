using System.Collections.Generic;
using UnityEngine;

// 裂缝装备生成 partial —— 槽位/稀有度映射、名称与外观模板挑选（纯位移拆出，无逻辑改动）
public static partial class RiftEquipGenerator
{
    static EquipSlotType MapSlotType(string slotId, PlayerJobId job)
    {
        switch (slotId)
        {
            case "HEAD": return EquipSlotType.Head;
            case "CHEST": return EquipSlotType.Chest;
            case "HAND": return EquipSlotType.Hands;
            case "FOOT": return EquipSlotType.Feet;
            case "WEAPON_SWORD":
                return EquipSlotType.MainHand;
            // 【2026-10-11 主人拍板】副手武器独立成槽：抽到 / 掉到就是一件副手武器，不再挤进主手。
            case "WEAPON_OFFHAND":
                return EquipSlotType.OffHand;
            default:
                return EquipSlotType.MainHand;
        }
    }

    static Rarity MapToEngineRarity(string id)
    {
        switch (id)
        {
            case "UNCOMMON": return Rarity.Uncommon;   // 2026-11-23：缺这行绿会显示成白
            case "RARE": return Rarity.Rare;
            case "LEGEND": return Rarity.Legendary;
            default: return Rarity.Common;
        }
    }

    /// <summary>
    /// 2026-10-11 主人拍板「以后都统一这种命名规则，不管是什么」：
    /// 裂隙装备不再用自己那套前缀词库（equip_rarity_rules.csv 的「传说的|远古的|神圣的|毁灭的」），
    /// 一律改走全项目唯一出口 <see cref="WeaponAffixSystem.RarityPrefix"/>，
    /// 与掉落 / 初始装 / 剧情武器同一个写法（普通无前缀、稀有「稀有·」、传奇「传奇·」）。
    /// 旧词库列在 csv 里留着不动（数据列，不影响运行），但代码不再读它。
    /// </summary>
    static string BuildName(RiftEquipTables.RarityRule rarity, RiftEquipTables.SlotPool slot, EquipTemplate visual)
    {
        string body = slot != null ? slot.SlotName : "装备";
        if (visual != null && !string.IsNullOrEmpty(visual.equipName))
            body = visual.equipName;
        return WeaponAffixSystem.RarityPrefix(MapToEngineRarity(rarity != null ? rarity.Id : null)) + body;
    }

    /// <summary>
    /// 这件模板算不算「传奇档」—— 决定它能不能被传奇/非传奇品质抽到。
    ///
    /// <para>判据顺序：<c>isLegendary</c> 字段 → <c>globalBonus</c> 有真实数值 → <c>skillPassives</c> 非空。
    /// ⚠ 现网 16 件传奇武器模板的 <c>isLegendary</c> 实测仍是 0（历史遗留死字段，只报告未动），
    /// 所以真正起作用的是后两条 —— 也正是「白送吸血被动」的那两条。
    /// 将来若把 <c>isLegendary</c> 补成 1，这里自然以它为准，无需改调用方。</para>
    /// <para>【2026-10-18 主人拍板】globalBonus 判定必须带 value != 0：
    /// Unity 会把 YAML 里的占位零值（attrType:0 value:0，见见习短剑等普通模板）反序列化成非空对象，
    /// 旧写法 t.globalBonus != null 因此把**全部 61 个模板**都判成传奇档 → 同档池永远为空 →
    /// 「稀有/普通不套传奇模板」的 10-12 拍板完全失效，第一章就抽到「稀有·王庭礼剑」白送攻击+64 和吸血7%。
    /// 吸血被动是极稀有词条，只允许传奇品质掉落。</para>
    /// </summary>
    static bool IsLegendaryTemplate(EquipTemplate t)
    {
        if (t == null) return false;
        if (t.isLegendary) return true;
        if (t.globalBonus != null && t.globalBonus.value != 0) return true;
        return t.skillPassives != null && t.skillPassives.Count > 0;
    }

    /// <summary>
    /// 模板自带的攻击类数值（baseAttr 里 Attack / MagicAttack 的非百分比项）。
    /// 【2026-10-18 方案A】武器主属性数值锚 —— 旧路径模板数值完全不参与实例，55 攻外观出 4 点面板。
    /// preferMagic：魔法职业武器优先取 MagicAttack，物理取 Attack；模板没配该类时回退另一种攻击值，
    /// 都没有（旧模板/盾/防具）返回 false → 调用方走旧区间 roll 兜底。
    /// </summary>
    static bool TryGetTemplateAttack(EquipTemplate t, bool preferMagic, out float atk)
    {
        atk = 0f;
        if (t == null || t.baseAttr == null) return false;
        var primary = preferMagic ? AttrType.MagicAttack : AttrType.Attack;
        var fallback = preferMagic ? AttrType.Attack : AttrType.MagicAttack;
        float fb = -1f;
        for (int i = 0; i < t.baseAttr.Count; i++)
        {
            var b = t.baseAttr[i];
            if (b == null || b.isPercent) continue;
            if (b.attrType == primary)
            {
                if (b.value > 0f) { atk = b.value; return true; }
                return false;
            }
            if (b.attrType == fallback && b.value > 0f && fb < 0f) fb = b.value;
        }
        if (fb > 0f) { atk = fb; return true; }
        return false;
    }

    /// <summary>武器模板品质分档阈值（方案A）：普通档只出 ATK≤此值的模板。</summary>
    const float TemplateTierNormalMax = 15f;
    /// <summary>武器模板品质分档阈值（方案A）：稀有档只出 ATK≤此值的模板，更高档留给传奇。</summary>
    const float TemplateTierRareMax = 25f;

    static EquipTemplate PickVisualTemplate(EquipSlotType slot, PlayerJobId job, bool fixedForTutorial = false, bool wantLegendary = false, string rarityId = null)
    {
        var templates = Resources.LoadAll<EquipTemplate>(ContentPaths.Config.Equips);
        if (templates == null || templates.Length == 0) return null;

        // 【2026-10-12 主人拍板】外观模板必须与稀有度**同档**：稀有 / 普通品质不得套传奇武器模板。
        // 起因：主人抽到「稀有·誓约法杖」却带【被动】吸血 —— 根因就是这里不按稀有度筛模板，
        // 稀有品质抽中了传奇武器模板，把它的 skillPassives / globalBonus 一起白送了
        // （主人原话「怎么前期就能抽中这么好的　两个属性还有被动技能」）。
        // tierMismatch = 档位不符的模板，**只在同档池为空时**兜底 —— 否则某些职业
        // （典型是"武器模板全是传奇"）会挑不到任何外观 → 武器直接不掉、抽奖出不了卡。
        var pool = new List<EquipTemplate>();
        var tierMismatch = new List<EquipTemplate>();
        for (int i = 0; i < templates.Length; i++)
        {
            var t = templates[i];
            // 【2026-10-11 主人拍板】副手武器模板（equip_offhand_*）全是锚点装备（isAnchor=1），
            // 旧口径一律跳过锚点 → 副手池永远是空的 → 「抽奖能抽到副手」根本落不了地。
            // 只给副手槽放行锚点；主手 / 防具的锚点过滤一字未改。
            if (t == null) continue;
            if (t.isAnchor && slot != EquipSlotType.OffHand) continue;
            var bucket = IsLegendaryTemplate(t) == wantLegendary ? pool : tierMismatch;
            if (slot == EquipSlotType.MainHand)
            {
                if (t.weaponType == WeaponType.None) continue;
                if (!PlayerJobDefs.TemplateMatchesJob(t, job)) continue;
                // 【2026-10-18 方案A 主人拍板】武器模板按 ATK 分档与品质对齐：
                // 普通 ≤15（sword_1/06/12/01/02/axe/bow 等低档）、稀有 15~25（03/04/05/07/08/sword_3~5 等）、
                // 传奇不限（30~55 高档 + 带被动模板）。档不符进 tierMismatch（同档空时兜底，宁越档不可没外观）。
                // 起因：旧逻辑普通品质能抽到 42~55 攻的高档外观模板，面板却是 4~5 点 roll —— 「抽的还不如初始的」。
                // 盾/防具不走此分支；引导确定性化不分档（固定模板序列不能变）。
                if (!fixedForTutorial && !string.IsNullOrEmpty(rarityId)
                    && TryGetTemplateAttack(t, PlayerJobBaseStats.IsMagicJob(job), out float tAtk))
                {
                    // 【2026-11-23】绿档与普通同档（低攻外观），只有稀有起才要求 15~25 档。
                    bool tierMismatchByAtk =
                        ((rarityId == "NORMAL" || rarityId == "UNCOMMON") && tAtk > TemplateTierNormalMax)
                        || (rarityId == "RARE" && (tAtk > TemplateTierRareMax || tAtk <= TemplateTierNormalMax));
                    if (tierMismatchByAtk)
                    {
                        // t 可能已因 IsLegendaryTemplate 分进 tierMismatch —— 防重复 Add（重复会让选中概率翻倍）
                        if (!tierMismatch.Contains(t)) tierMismatch.Add(t);
                        pool.Remove(t);
                        continue;
                    }
                }
                bucket.Add(t);
            }
            else if (slot == EquipSlotType.OffHand)
            {
                // 【2026-10-18 主人拍板】副手槽只给盾牌：offhand 剑/匕/斧这类「副手武器」不再进抽奖池，
                // 选剑盾只能获得剑与盾，副手替换弹窗只会盾对盾。盾是否匹配职业走 TemplateMatchesJob（盾仅剑盾）。
                // 2026-10-11「放行锚点让副手武器能抽到」随狂战下架作废；以后双持职业回归再在此放开。
                // 【2026-10-19 主人报「抽到旅人外套却跟盾牌替换」根因修复】只挡武器挡不住防具：
                //   防具模板（外套/帽子/手套…）weaponType 也是 None，而 TemplateMatchesJob 对防具
                //   一律「通用可掉」放行 → 全套防具漏进副手池，抽到的槽位是副手、名字图标却是外套。
                //   副手只认真盾牌模板（判定与职业过滤同源 PlayerJobDefs.IsShieldTemplate，不另抄一份）。
                if (t.weaponType != WeaponType.None) continue;           // 副手武器（非盾）一律排除
                if (!PlayerJobDefs.IsShieldTemplate(t)) continue;        // 防具一律排除，只留盾
                if (!PlayerJobDefs.TemplateMatchesJob(t, job)) continue; // 盾仅剑盾（原有判定不变）
                // 【2026-11-12 主人拍板「每个稀有度的盾都补几个」】盾按模板 baseRarity 与掉落品质对齐。
                // 起因：盾没有攻击值，套不了 652 行那套 ATK 分档（TryGetTemplateAttack 对盾恒 false）→
                //   旧行为下普通 / 稀有 / 传奇三档共用同一批盾外观；且盾模板 baseRarity 只配到 Epic(4)、
                //   传奇档 0 件 → 传奇品质掉盾时静默走 693 行兜底，拿一件普通盾当传奇外观。
                // 现口径（模板 baseRarity 是真源，Rarity 枚举：Common=1 / Uncommon=2 / Rare=3 / Epic=4 / Legendary=5）：
                //   普通 → 只出 Common；稀有 → 只出 Uncommon~Epic；传奇 → 上方 642 行已按 isLegendary 分进传奇桶。
                // 越档模板进 tierMismatch，复用 693 行兜底（本档真的一件都没有时仍能出外观，但绝不跨到传奇模板）。
                // 引导确定性化不分档（fixedForTutorial），固定序列不能变。
                if (!fixedForTutorial && !wantLegendary && !string.IsNullOrEmpty(rarityId))
                {
                    int tplRar = (int)t.baseRarity;
                    bool tierMismatchByRarity =
                        (rarityId == "NORMAL" || rarityId == "UNCOMMON") ? (tplRar != (int)Rarity.Common)
                        : rarityId == "RARE" ? (tplRar < (int)Rarity.Uncommon || tplRar > (int)Rarity.Epic)
                        : false;
                    if (tierMismatchByRarity)
                    {
                        // t 此时必在 pool（非传奇模板 + 非传奇品质），防重复 Add 与 MainHand 分支同款
                        if (!tierMismatch.Contains(t)) tierMismatch.Add(t);
                        pool.Remove(t);
                        continue;
                    }
                }
                bucket.Add(t);
            }
            else
            {
                if (t.slotType != slot) continue;
                // 【2026-10-20 主人拍板「其他部位也不要混」】头/胸/手/脚池双保险：
                // 武器（wt≠None）与盾（OffHand）即使将来模板 slotType 配错也绝不混进防具池。
                // 当前 120+ 模板扫描零交叉（武器全 slot=5、盾全 slot=6、防具 0~3），此行只防新增配错。
                if (t.weaponType != WeaponType.None) continue;
                if (t.slotType == EquipSlotType.OffHand) continue;
                bucket.Add(t);
            }
        }
        if (pool.Count == 0 && tierMismatch.Count > 0)
        {
            // 【2026-11-12 主人拍板】非传奇品质绝不套传奇模板：
            // 兜底池先把传奇档模板（IsLegendaryTemplate）整批剔掉，再退到不限档。
            // 根因：弓（1-2 面板攻击+54）/ 枪 没有稀有档模板 → 同档池恒空 → 旧的
            // 「pool = tierMismatch」把 42 攻的风暴长弓当稀有发出去
            //（54 = 模板42 × roll1.1 × 章0.88 × 关1.03 × 抽奖1.3）。
            // 现在宁可退到低档外观，也不给非传奇品质塞传奇模板；真的一件都没有就报错不掉，
            // 不静默造外观（不兜底，出错要看得见）。
            pool = new List<EquipTemplate>();
            bool magicJobForBand = PlayerJobBaseStats.IsMagicJob(job);
            // 品质档攻击上限：普通 15 / 稀有 25 / 传奇不限（与上方 652 行的分档阈值同源）。
            float bandMax = wantLegendary
                ? float.MaxValue
                : (rarityId == "RARE" ? TemplateTierRareMax : TemplateTierNormalMax);
            for (int i = 0; i < tierMismatch.Count; i++)
            {
                var t = tierMismatch[i];
                if (t == null) continue;
                if (!wantLegendary && IsLegendaryTemplate(t)) continue;
                // 双保险：即便将来出现「高攻但没写 globalBonus/被动」的模板，也不许越过本档上限。
                if (!wantLegendary && TryGetTemplateAttack(t, magicJobForBand, out float tAtk) && tAtk > bandMax)
                    continue;
                pool.Add(t);
            }
            if (pool.Count == 0)
            {
                Debug.LogError($"[RiftEquipGenerator] 槽位 {slot} / 职业 {job} 无可用{(wantLegendary ? "传奇" : "非传奇")}武器模板，本次不掉落 —— 请补 equip 模板");
                return null;
            }
        }
        // 2026-09-26 主人拍板：武器按职业伤害类型分池——魔法职业(法师/牧师)只掉魔法武器，物理职业只掉物理武器。
        // 判定走表（player_job_base_stats.伤害类型），不写死职业。
        // 【2026-10-20 主人拍板「物理不掉法术、法术不掉物理」】优先改**强制**：伤害类型不符的武器
        // 绝不进池（旧「优先池空回退职业池」分支删除 —— 9-26 注释预留的开关正式启用）。
        // 池空时宁可这件不掉（走下方 return null 兜底），实测当前各职业同型池均非空：
        // 魔法 Staff 8 件（magic_weapon×7 + 符文法杖 + 暮火之杖），物理 Sword/Bow/Greatsword 足量。
        // ⚠ 青锋法杖(equip_new_weapon_03) 名为杖但 weaponAttackType=Physical，强制化后法系再也抽不到它。
        if (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand)
        {
            bool wantMagic = PlayerJobBaseStats.IsMagicJob(job);
            var forced = new List<EquipTemplate>();
            for (int i = 0; i < pool.Count; i++)
            {
                var t = pool[i];
                if (t == null) continue;
                bool isMagicWeapon = t.weaponAttackType == WeaponAttackType.Magic;
                if (isMagicWeapon == wantMagic) forced.Add(t);
            }
            pool = forced;
        }

        if (pool.Count == 0)
        {
            // 2026-09-26：武器池按职业过滤后为空 → 宁可这件不掉，也绝不退回「不过滤」的随机武器
            // （旧兜底正是重武者/法师开到别职业武器的原因）。防具部位无职业限制，保持原兜底。
            if (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand) return null;
            for (int i = 0; i < templates.Length; i++)
            {
                var t = templates[i];
                if (t == null || t.isAnchor) continue;
                if (t.slotType == slot)
                    pool.Add(t);
            }
        }
        if (pool.Count == 0) return null;
        // 引导确定性化：按 templateId 字典序取第一（Resources.LoadAll 顺序不稳，排序后才跨次运行一致）。
        if (fixedForTutorial)
        {
            pool.Sort((a, b) => string.CompareOrdinal(a.templateId, b.templateId));
            var fixedPick = pool[0];
            fixedPick.ResolveIcon();
            return fixedPick;
        }
        var pick = pool[Random.Range(0, pool.Count)];
        pick.ResolveIcon();
        return pick;
    }

    /// <summary>按品质 ID 找稀有度规则（引导确定性化用，找不到回落 NORMAL 兜底规则）。</summary>
    static RiftEquipTables.RarityRule FindRarityRule(string id)
    {
        var rules = RiftEquipTables.Rarities;
        if (rules != null)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] != null && rules[i].Id == id) return rules[i];
            }
        }
        return FallbackRarity();
    }
}
