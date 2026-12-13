using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 装备洗练（2026-12-11）：局外对单件装备重随"随机词条段"，锁定的词条保留。
/// <para>边界（职责单一）：</para>
/// <para>· 只重随 <see cref="EquipInstance.baseAttrCount"/> 之后的随机词条；基础属性/品质/星级/部位/名字一律不碰。</para>
/// <para>· 数值掷点唯一出口 = WeaponAffixSystem / ArmorAffixSystem 的 RollAffixForReforge（复用池/钳制，不另造随机）。</para>
/// <para>· 扣费唯一出口 = ResourceWallet.TrySpend（强化石 + 金币）；次数存 SaveData，跨天按 DayKeyUtil 清零。</para>
/// <para>· 不碰 prefab、不写 UI。界面（另一 AI 拼）只调本类公开 API + EquipReforgeDefs 的公示文案。</para>
/// </summary>
public static class EquipReforgeSystem
{
    public struct ReforgeResult
    {
        public bool success;
        public string message;
        public EquipInstance equip;
        /// <summary>本次被洗成核心的词条下标（attrBonus 下标），UI 据此播★特效。</summary>
        public List<int> coreIndices;
    }

    /// <summary>下一次洗练的强化石消耗（供 UI 显示；跨天自动按首次算）。</summary>
    public static int NextStoneCost
    {
        get
        {
            var d = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            if (d == null) return EquipReforgeDefs.StoneCostAt(0);
            EnsureDay(d);
            return EquipReforgeDefs.StoneCostAt(d.reforgeUsedToday);
        }
    }

    /// <summary>今日剩余洗练次数（跨天自动视为满额，不写存档）。</summary>
    public static int RemainingToday
    {
        get
        {
            var d = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            if (d == null) return 0;
            EnsureDay(d);
            return Mathf.Max(0, EquipReforgeDefs.DAILY_LIMIT - d.reforgeUsedToday);
        }
    }

    /// <summary>洗一次：校验 → 扣费 → 重随未锁词条 → 记录次数 → 落盘。equip 为运行时实例，调用方负责写回仓库。</summary>
    /// <param name="equip">目标装备实例（须已挂 template）。</param>
    /// <param name="lockedIndices">锁定的词条下标集合（attrBonus 下标；null=不锁）。基础属性段即使传进来也会被忽略。</param>
    public static ReforgeResult Reforge(EquipInstance equip, HashSet<int> lockedIndices = null)
    {
        var result = new ReforgeResult { coreIndices = new List<int>() };
        var saveSys = SaveSystem.Instance;
        var d = saveSys != null ? saveSys.Data : null;
        if (d == null)
        {
            result.message = "存档未就绪，洗练中止";
            return result;
        }
        if (equip == null || equip.template == null || equip.attrBonus == null)
        {
            result.message = "装备数据异常，洗练中止";
            return result;
        }

        EnsureDay(d);
        if (d.reforgeUsedToday >= EquipReforgeDefs.DAILY_LIMIT)
        {
            result.message = "今日洗练次数已用完";
            return result;
        }

        // 可洗词条 = 随机词条段（baseAttrCount 之后）；没有随机词条的装备直接拒绝，不白扣钱。
        int start = Mathf.Clamp(equip.baseAttrCount, 0, equip.attrBonus.Count);
        var rollable = new List<int>();
        for (int i = start; i < equip.attrBonus.Count; i++)
        {
            var b = equip.attrBonus[i];
            if (b == null) continue;
            if (lockedIndices != null && lockedIndices.Contains(i)) continue;
            rollable.Add(i);
        }
        if (rollable.Count == 0)
        {
            result.message = "没有可洗练的词条（全锁定或该装备无随机词条）";
            return result;
        }

        // 先掷点：结果全部落进临时表，任何一条生成失败即整单中止（不扣费、不改原装备、不记次数）。
        // 【2026-12-11 修正】核心判定 = 先掷 2% 决定"这条是否核心"，命中后再从可掷池挑核心资格属性，
        // 不再"先随机属性再碰运气"——那样实际命中率只有 0.3%，与公示的 2% 不符（合规）。
        var staged = new List<StagedRoll>();
        var pool = PoolOf(equip);
        for (int k = 0; k < rollable.Count; k++)
        {
            int idx = rollable[k];
            var old = equip.attrBonus[idx];
            bool isCore = Random.value < EquipReforgeDefs.CORE_CHANCE;
            AttrType attr = PickAttr(equip, old, isCore, pool);
            var fresh = RollOne(equip, attr, EquipReforgeDefs.ValueMul(isCore));
            if (fresh == null)
            {
                Debug.LogError("[EquipReforge] 词条重随失败，整单中止（未扣费）：" + attr + " / " + (equip.templateId ?? "?"));
                result.message = "词条生成失败，本次未扣费";
                return result;
            }
            fresh.isCore = isCore;
            staged.Add(new StagedRoll { index = idx, affix = fresh, isCore = isCore });
        }

        // 扣费：全部掷点成功后才扣；石消耗按当日第 n 次递增，先石后金，金币不足则原路退石，不记次数。
        int stoneCost = EquipReforgeDefs.StoneCostAt(d.reforgeUsedToday);
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.EnchantStone, stoneCost, save: false, notify: false))
        {
            result.message = "强化石不足（需 " + stoneCost + "）";
            return result;
        }
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, EquipReforgeDefs.COST_GOLD, save: false, notify: false))
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, stoneCost, save: false, notify: false);
            result.message = "金币不足（需 " + EquipReforgeDefs.COST_GOLD + "）";
            return result;
        }

        // 提交：写回词条 + 打标 + 收集核心下标给 UI 播特效。
        for (int k = 0; k < staged.Count; k++)
        {
            var s = staged[k];
            equip.attrBonus[s.index] = s.affix;
            if (s.isCore) result.coreIndices.Add(s.index);
        }

        d.reforgeUsedToday++;
        d.reforgeDayKey = DayKeyUtil.TodayKey();
        saveSys.Save();

        result.success = true;
        result.equip = equip;
        result.message = "洗练完成" + (result.coreIndices.Count > 0 ? "，出现核心词条！" : "");
        return result;
    }

    /// <summary>跨天重置：日键不一致则清零并写入今日键（不落盘，由 Reforge 末尾 Save 统一收口）。</summary>
    static void EnsureDay(SaveData d)
    {
        if (d == null) return;
        string today = DayKeyUtil.TodayKey();
        if (d.reforgeDayKey != today)
        {
            d.reforgeDayKey = today;
            d.reforgeUsedToday = 0;
        }
    }

    struct StagedRoll
    {
        public int index;
        public AttrBonusData affix;
        public bool isCore;
    }

    /// <summary>本装备可掷属性池（武器/防具分派，复制一份避免改动原始池）。</summary>
    static List<AttrType> PoolOf(EquipInstance equip)
    {
        return equip.slotType == EquipSlotType.MainHand || equip.slotType == EquipSlotType.OffHand
            ? WeaponAffixSystem.RollableAttrsForReforge(equip)
            : ArmorAffixSystem.RollableAttrsForReforge(equip);
    }

    /// <summary>
    /// 选属性：核心命中→只在"核心资格 ∩ 可掷池"里挑（挑不到则本条降级为普通，仍改公示口径内的普通词条）；
    /// 普通→全池挑且优先避开已有属性。池空回退原属性（fail closed 由 RollOne 的池校验兜住）。
    /// </summary>
    static AttrType PickAttr(EquipInstance equip, AttrBonusData old, bool wantCore, List<AttrType> pool)
    {
        if (pool == null || pool.Count == 0) return old != null ? old.attrType : AttrType.MaxHp;

        var used = new HashSet<AttrType>();
        for (int i = 0; i < equip.attrBonus.Count; i++)
            if (equip.attrBonus[i] != null) used.Add(equip.attrBonus[i].attrType);

        if (wantCore)
        {
            var corePool = pool.FindAll(a => EquipReforgeDefs.IsCoreEligible(a) && !used.Contains(a));
            if (corePool.Count == 0) corePool = pool.FindAll(a => EquipReforgeDefs.IsCoreEligible(a));
            if (corePool.Count > 0) return corePool[Random.Range(0, corePool.Count)];
        }

        var fresh = pool.FindAll(a => !used.Contains(a));
        var pickFrom = fresh.Count > 0 ? fresh : pool;
        return pickFrom[Random.Range(0, pickFrom.Count)];
    }

    /// <summary>掷点唯一转发：按槽位分派到武器/防具原语，复用现有池与钳制。</summary>
    static AttrBonusData RollOne(EquipInstance equip, AttrType attr, float valueMul)
    {
        bool weapon = equip.slotType == EquipSlotType.MainHand || equip.slotType == EquipSlotType.OffHand;
        return weapon
            ? WeaponAffixSystem.RollAffixForReforge(attr, equip, valueMul)
            : ArmorAffixSystem.RollAffixForReforge(attr, equip, valueMul);
    }
}
