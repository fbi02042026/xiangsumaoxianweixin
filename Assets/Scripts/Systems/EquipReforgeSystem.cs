using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 装备洗练（2026-12-11）：局外对单件装备重随"随机词条段"，锁定的词条保留。
/// <para>边界（职责单一）：</para>
/// <para>· 只重随 <see cref="EquipInstance.baseAttrCount"/> 之后的随机词条；基础属性/品质/星级/部位/名字一律不碰。</para>
/// <para>· 【2026-12-27 主人拍板「按每个装备都能洗炼」】没有随机词条段的装备（普通白装等）也能洗：
/// 本次洗练为其新增 1 条随机词条（池子/钳制/核心概率同口径），之后每次洗练重随该词条。</para>
/// <para>· 数值掷点唯一出口 = <see cref="EquipAffixRoller"/>（2026-12-27 词条池统一：与掉落 RiftEquipGenerator 同池、同词条品质概率、同数值区间；按装备掉落章节取池，老档回退当前章）。</para>
/// <para>· 核心词条 = 传奇词条（2026-12-27：原独立 2% 抽签并入词条品质，洗出传奇词条即 isCore）。</para>
/// <para>· 扣费唯一出口 = ResourceWallet.TrySpend（洗练石按「单件装备品质基数 × 该装备第 n 次 + 锁定另加（锁 1 条 +1 / 锁 2 条 +5 / 锁 3 条 +10）」+ 金币）；
/// 次数记在装备自己身上（<see cref="EquipInstance.reforgeCount"/> → EquipmentData.reforgeCount），不按天、不重置；
/// 每件装备最多洗 <see cref="EquipReforgeDefs.MAX_REFORGE_COUNT"/> 次（2026-12-27 主人拍板 5 次），达上限拒绝洗练。</para>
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

    /// <summary>兼容旧调用（普通品质首次、不锁定的消耗）。</summary>
    public static int NextStoneCost => EquipReforgeDefs.StoneCost(Rarity.Common, 0, 0);

    /// <summary>指定装备下一次洗练的洗练石消耗（按该装备自身已洗练次数累加，锁定另加：锁 1 条 +1 / 锁 2 条 +5 / 锁 3 条 +10）。</summary>
    public static int NextStoneCostFor(EquipInstance equip, int lockedCount = 0)
    {
        if (equip == null) return EquipReforgeDefs.StoneCost(Rarity.Common, 0, lockedCount);
        return EquipReforgeDefs.StoneCost(equip.rarity, equip.reforgeCount, lockedCount);
    }

    /// <summary>指定品质 / 已洗练次数 / 锁定条数下的洗练石消耗（无装备实例时用）。</summary>
    public static int NextStoneCostFor(Rarity rarity, int usedCount, int lockedCount = 0)
        => EquipReforgeDefs.StoneCost(rarity, usedCount, lockedCount);

    /// <summary>指定装备下一次洗练的金币消耗（按该装备自身已洗练次数累加：第 1 次 100、第 2 次 300、第 3 次 500…）。</summary>
    public static int NextGoldCostFor(EquipInstance equip)
    {
        if (equip == null) return EquipReforgeDefs.GoldCost(0);
        return EquipReforgeDefs.GoldCost(equip.reforgeCount);
    }

    /// <summary>该装备是否已达洗练次数上限（2026-12-27 主人拍板：每件装备最多洗 5 次）。</summary>
    public static bool IsReforgeMaxed(EquipInstance equip)
        => equip != null && Mathf.Max(0, equip.reforgeCount) >= EquipReforgeDefs.MAX_REFORGE_COUNT;

    /// <summary>该装备剩余可洗练次数（0 = 已满）。</summary>
    public static int RemainingReforges(EquipInstance equip)
        => equip == null ? 0 : Mathf.Max(0, EquipReforgeDefs.MAX_REFORGE_COUNT - Mathf.Max(0, equip.reforgeCount));

    /// <summary>洗一次：校验 → 扣费 → 重随未锁词条 → 记该装备洗练次数 → 落盘。equip 为运行时实例，调用方负责写回仓库。</summary>
    /// <param name="equip">目标装备实例（须已挂 template）。</param>
    /// <param name="lockedIndices">锁定的词条下标集合（attrBonus 下标；null=不锁）。基础属性段即使传进来也会被忽略。</param>
    /// <param name="jobHint">装备归属职业（存档 EquipmentData.job，-1 = 未知 → 按模板/当前职业推导）；决定武器走哪个职业词条池。</param>
    public static ReforgeResult Reforge(EquipInstance equip, HashSet<int> lockedIndices = null, int jobHint = -1)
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
        // 【2026-12-27 主人拍板「一个装备可以最多洗5次」】达到上限直接拒绝，不掷点不扣费不改装备。
        if (IsReforgeMaxed(equip))
        {
            result.message = "该装备已达洗练上限（" + EquipReforgeDefs.MAX_REFORGE_COUNT + " 次）";
            return result;
        }

        // 可洗词条 = 随机词条段（baseAttrCount 之后）；锁定的保留。
        // 【2026-12-27 主人拍板「按每个装备都能洗炼」】无随机词条段的装备（如普通白装 baseAttrCount == Count）
        // 不再拒绝：本次洗练为其新增 1 条随机词条；有随机词条段但全锁定才提示解锁。
        int start = Mathf.Clamp(equip.baseAttrCount, 0, equip.attrBonus.Count);
        var rollable = new List<int>();
        int lockedCount = 0;
        for (int i = start; i < equip.attrBonus.Count; i++)
        {
            var b = equip.attrBonus[i];
            if (b == null) continue;
            if (lockedIndices != null && lockedIndices.Contains(i))
            {
                lockedCount++;
                continue;
            }
            rollable.Add(i);
        }
        bool appendNewAffix = start >= equip.attrBonus.Count;
        if (rollable.Count == 0 && !appendNewAffix)
        {
            result.message = "已锁定的词条无法洗练，请至少解锁一条";
            return result;
        }

        // 先掷点：结果全部落进临时表，任何一条生成失败即整单中止（不扣费、不改原装备、不记次数）。
        // 【2026-12-27 词条池统一】改调 EquipAffixRoller（与掉落同池同品质概率同区间）：
        // 洗炼章节 = 装备掉落章节（老档回退玩家当前章）；词条品质按章节权重抽；传奇词条即核心词条（isCore）。
        PlayerJobId job = EquipAffixRoller.ResolveJob(equip, jobHint);
        // 主手武器槽位按装备归属职业（jobHint = 存档 rec.job）取池：装备栏跨职业标签点哪件洗哪件也不串池
        string slotId = EquipAffixRoller.ResolveSlotId(equip, jobHint);
        if (string.IsNullOrEmpty(slotId))
        {
            result.message = "装备部位无法识别，洗练中止";
            return result;
        }
        int chapter = EquipAffixRoller.ResolveChapter(equip);
        float chapterGrowth = EquipAffixRoller.ChapterEndGrowth(chapter);
        var starterBounds = EquipAffixRoller.DefaultStarterBounds(job);
        // 已占用属性（含被重随的那条，洗炼与旧口径一致不重复同一属性；本次多行之间也互斥）
        var used = new HashSet<string>();
        for (int i = 0; i < equip.attrBonus.Count; i++)
        {
            var b = equip.attrBonus[i];
            if (b == null) continue;
            string aid = AffixPoolTables.AttrIdOf(b.attrType);
            if (!string.IsNullOrEmpty(aid)) used.Add(aid);
        }

        var staged = new List<StagedRoll>();
        if (appendNewAffix)
        {
            var fresh = EquipAffixRoller.RollOne(slotId, job, chapter, chapterGrowth, equip.rarity, used,
                GameConfig.RIFT_DROP_ATTR_BONUS, 1f, starterBounds);
            if (fresh == null)
            {
                Debug.LogError("[EquipReforge] 新增随机词条失败，整单中止（未扣费）：" + slotId + " / " + (equip.templateId ?? "?"));
                result.message = "词条生成失败，本次未扣费";
                return result;
            }
            staged.Add(new StagedRoll { index = -1, affix = fresh });
        }
        else
        {
            for (int k = 0; k < rollable.Count; k++)
            {
                int idx = rollable[k];
                var fresh = EquipAffixRoller.RollOne(slotId, job, chapter, chapterGrowth, equip.rarity, used,
                    GameConfig.RIFT_DROP_ATTR_BONUS, 1f, starterBounds);
                if (fresh == null)
                {
                    Debug.LogError("[EquipReforge] 词条重随失败，整单中止（未扣费）：" + slotId + " / " + (equip.templateId ?? "?"));
                    result.message = "词条生成失败，本次未扣费";
                    return result;
                }
                staged.Add(new StagedRoll { index = idx, affix = fresh });
            }
        }

        // 扣费：全部掷点成功后才扣；石消耗 = 品质基数 × 该装备本次是第几次 + 锁定另加（不按天、不重置），
        // 金币同样按该装备次数累加（第 1 次 100、第 2 次 300、第 3 次 500…，每次 +200，不固定）；
        // 先石后金，金币不足则原路退石，不记次数。
        // 【2026-12-27 主人拍板】不是按天，按单个装备；数量根据次数累加（第一次1个第二次2个）；
        // 锁单独另加一定的数量（锁 1 条 +1、锁 2 条 +5、锁 3 条 +10，固定加数、不随次数翻倍）。
        int stoneCost = EquipReforgeDefs.StoneCost(equip.rarity, equip.reforgeCount, lockedCount);
        int goldCost = EquipReforgeDefs.GoldCost(equip.reforgeCount);
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.EnchantStone, stoneCost, save: false, notify: false))
        {
            result.message = "洗练石不足（需 " + stoneCost + "）";
            return result;
        }
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, goldCost, save: false, notify: false))
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, stoneCost, save: false, notify: false);
            result.message = "金币不足（需 " + goldCost + "）";
            return result;
        }

        // 提交：写回词条（index < 0 = 新增词条追加到末尾）+ 收集核心下标给 UI 播特效（核心 = 传奇词条，RollOne 已打标）。
        for (int k = 0; k < staged.Count; k++)
        {
            var s = staged[k];
            if (s.index < 0)
            {
                equip.attrBonus.Add(s.affix);
                if (s.affix.isCore) result.coreIndices.Add(equip.attrBonus.Count - 1);
                continue;
            }
            equip.attrBonus[s.index] = s.affix;
            if (s.affix.isCore) result.coreIndices.Add(s.index);
        }

        // 该装备自己的洗练次数 +1（按装备累加，不按天；随装备存档记录落盘）
        equip.reforgeCount = Mathf.Max(0, equip.reforgeCount) + 1;
        saveSys.Save();

        result.success = true;
        result.equip = equip;
        result.message = (appendNewAffix ? "洗练完成，新增 1 条随机词条" : "洗练完成")
                         + (result.coreIndices.Count > 0 ? "，出现核心词条！" : "");
        return result;
    }

    struct StagedRoll
    {
        public int index;
        public AttrBonusData affix;
    }
}
