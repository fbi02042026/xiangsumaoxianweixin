using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 局外角色页「穿上 / 替换」穿戴系统（2026-12-24 主人拍板「抽到的装备先进背包，玩家点它决定装上或替换」）。
///
/// <para><b>不新增存档字段</b>：穿戴态复用 <see cref="EquipmentData.tags"/> 里的 <see cref="WornTag"/> 标记
/// （tags 已是 JsonUtility 序列化字段，老档缺该 key 时保留默认空列表）。每个 (job, 逻辑槽) 至多一件 worn。</para>
///
/// <para><b>老档兼容</b>：<see cref="EnsureLegacyMigrated"/> 只在存档加载后 <see cref="SaveData.SyncRuntimeFromLists"/>
/// 调一次——池里没有任何 worn 标记时，按旧语义「每槽最后一件 = 穿戴」给那几件打上 worn 并落盘。
/// 之后新抽装备一律不带 worn → 进「随身仓库」不自动上身；玩家点背包装备弹「装上 / 替换」。</para>
///
/// <para><b>替换闭环</b>：点背包装备 X（未穿戴）→ 弹确认框 → 确认后：
/// 同槽当前穿戴件 Y 按 <see cref="GameConfig.EquipScrapDraftCoin"/> 数值（整十、几十到几百）
/// 折成金币并从池移除；X 打 worn 标记 → 从背包格消失、上装备栏、下局进战注入。
/// 折金/刷新全部走项目既有出口，不造第二套。</para>
/// </summary>
public static class TownEquipWearSystem
{
    /// <summary>穿戴标记：写进 EquipmentData.tags 表示这件是当前该槽的穿戴件。</summary>
    public const string WornTag = "worn";
    /// <summary>体系初始化标记：写进 tags 表示这件是在「显式穿戴」体系下入池的，无需再按老档语义迁移。
    /// 老档缺此标记 → 载入时按旧语义「每槽最后一件」补标 worn；新发放/带出件都带此标记 → 永不误迁移。</summary>
    const string InitTag = "worninit";

    static bool IsWorn(EquipmentData d)
    {
        return d != null && d.tags != null && d.tags.Contains(WornTag);
    }

    static void SetWorn(EquipmentData d, bool on)
    {
        if (d == null) return;
        d.tags ??= new List<string>();
        if (on)
        {
            if (!d.tags.Contains(WornTag)) d.tags.Add(WornTag);
        }
        else
        {
            d.tags.Remove(WornTag);
        }
    }

    static void AddTag(EquipmentData d, string tag)
    {
        if (d == null) return;
        d.tags ??= new List<string>();
        if (!d.tags.Contains(tag)) d.tags.Add(tag);
    }

    static bool HasAnyInit(List<EquipmentData> pool)
    {
        if (pool == null) return false;
        for (int i = 0; i < pool.Count; i++)
            if (pool[i] != null && pool[i].tags != null && pool[i].tags.Contains(InitTag)) return true;
        return false;
    }

    /// <summary>新发放/带出装备入池时打初始化标记（不带 worn → 进背包不自动上身）。</summary>
    public static void MarkInitialized(EquipmentData rec) => AddTag(rec, InitTag);

    /// <summary>
    /// 老档一次性迁移（只在 <see cref="SaveData.SyncRuntimeFromLists"/> 调用）：
    /// 池里没有任何 worninit 标记时，按旧口径「每个 (job, 逻辑槽) 取最后一件 = 穿戴」给那几件打 worn，
    /// 并给所有记录打 worninit（幂等，重启不会重复迁移、也不会把新抽装备误标成穿戴）。
    /// </summary>
    public static void EnsureLegacyMigrated(SaveData data)
    {
        var pool = data?.legacyEquipPool;
        if (pool == null || pool.Count == 0 || HasAnyInit(pool)) return;

        // 复用旧 CharacterEquipBar 的槽判据：还原成 EquipInstance → ResolveLogicalSlot，每槽记最后一件下标
        var lastBySlot = new Dictionary<string, int>();
        for (int i = 0; i < pool.Count; i++)
        {
            var rec = pool[i];
            if (rec == null || rec.job < 0) continue;
            var inst = PersistentEquipConverter.FromPersistent(rec);
            if (inst == null) continue;
            var slot = WeaponLoadoutRules.ResolveLogicalSlot(inst);
            string key = rec.job + ":" + (int)slot;
            lastBySlot[key] = i;   // 后者覆盖前者（与旧 BuildPersistentSlots 同口径）
        }
        for (int i = 0; i < pool.Count; i++)
        {
            AddTag(pool[i], InitTag);
        }
        foreach (var kv in lastBySlot) SetWorn(pool[kv.Value], true);
        // 只改内存标记，不主动 Save（加载流程中避免重入）；后续任意一次 Save 自然落盘。
        Debug.Log("[TownEquipWear] 老档穿戴标记迁移完成：穿戴 " + lastBySlot.Count + " 件 / 池 " + pool.Count + " 件");
    }

    /// <summary>装备栏数据出口：当前职业每槽的穿戴件（只认 worn 标记，还原失败 LogError 不静默兜底）。</summary>
    public static Dictionary<EquipSlotType, EquipInstance> BuildWornSlots(PlayerJobId job)
    {
        var map = new Dictionary<EquipSlotType, EquipInstance>();
        var pool = SaveSystem.Instance?.Data?.legacyEquipPool;
        if (pool == null) return map;
        int jobInt = (int)job;
        for (int i = 0; i < pool.Count; i++)
        {
            var rec = pool[i];
            if (rec == null || rec.job != jobInt || !IsWorn(rec)) continue;
            var inst = PersistentEquipConverter.FromPersistent(rec);
            if (inst == null) continue;
            var slot = WeaponLoadoutRules.ResolveLogicalSlot(inst);
            map[slot] = inst;   // 理论上每槽至多一件 worn；多件取最后一件兜底
        }
        return map;
    }

    /// <summary>池里指定记录是否为穿戴件（随身仓库据此决定铺不铺装备格：穿戴件只在装备栏显示）。</summary>
    public static bool IsWornRecord(EquipmentData d) => IsWorn(d);

    /// <summary>进战注入过滤：只把带 worn 标记的记录交给进战注入，未穿戴的背包装备不带进战斗。</summary>
    public static bool ShouldInjectToBattle(EquipmentData d) => IsWorn(d);

    /// <summary>
    /// 带出装备写池后打 worn 标记（延续局内穿戴），并清掉同 (job, 逻辑槽) 的旧 worn 标记
    /// （否则装备栏/进战注入同一槽会有两件 worn；带出件在池尾，自然覆盖旧件）。
    /// </summary>
    public static void MarkWornOnCarryOut(List<EquipmentData> pool, EquipmentData rec)
    {
        if (pool == null || rec == null || rec.job < 0) return;
        var inst = PersistentEquipConverter.FromPersistent(rec);
        if (inst == null) return;
        var slot = WeaponLoadoutRules.ResolveLogicalSlot(inst);
        for (int i = 0; i < pool.Count; i++)
        {
            var d = pool[i];
            if (d == null || d == rec || d.job != rec.job || !IsWorn(d)) continue;
            var other = PersistentEquipConverter.FromPersistent(d);
            if (other != null && WeaponLoadoutRules.ResolveLogicalSlot(other) == slot)
                SetWorn(d, false);   // 旧穿戴件退回随身仓库（不折金，仅是带出新件顶替）
        }
        SetWorn(rec, true);
        AddTag(rec, InitTag);
        // 【2026-12-28 主人拍板「一样的留一件就行」】带出件已打 worn 且是池尾最新件，
        // 此刻去重会优先保住它，把池里同 (job, equipId) 的旧记录（含刚退回背包的旧穿戴件）删掉，
        // 从源头杜绝「每打一局就多一条同模板记录」的堆积。
        DeduplicatePool(pool);
    }

    /// <summary>
    /// 【2026-12-28 主人拍板「一样的留一件就行」】同 (job, equipId) 的重复记录只留一件：
    /// 优先留<b>带 worn 的最后一件</b>（穿戴态必须保住，否则装备栏/进战注入会丢装备）；
    /// 该组没有 worn 时留最后一件（最新发放）。其余记录直接从池里移除，返回移除件数。
    /// <para>为什么不按「同槽」去重：主人要的是「一样的」= 同一个模板，而不是同一个逻辑槽；
    /// 同槽不同模板（例如两把不同的主手武器）仍应各自留在背包里供玩家替换。</para>
    /// <para>调用点：带出写池后（防新增重复）+ 存档加载后（清老档已堆出的重复）。幂等，可重复调用。
    /// 主动发放侧不在这里去重，改用 <see cref="TryAddUnique"/> 在入池前判重（避免挤掉已穿戴件）。</para>
    /// </summary>
    public static int DeduplicatePool(List<EquipmentData> pool)
    {
        if (pool == null || pool.Count < 2) return 0;

        // 每个 (job, equipId) 组要保留的下标：先记最后一件，遇到 worn 就覆盖成它（worn 优先）。
        var keep = new Dictionary<string, int>();
        var wornKeep = new HashSet<string>();
        for (int i = 0; i < pool.Count; i++)
        {
            var d = pool[i];
            if (d == null || string.IsNullOrEmpty(d.equipId)) continue;
            string key = d.job + ":" + d.equipId;
            bool worn = IsWorn(d);
            if (!keep.ContainsKey(key) || worn)
            {
                keep[key] = i;
                if (worn) wornKeep.Add(key);
                else wornKeep.Remove(key);
            }
            // 已有 worn 保底时，后面的非 worn 不覆盖（保住穿戴态）
            else if (!wornKeep.Contains(key))
            {
                keep[key] = i;
            }
        }

        int removed = 0;
        for (int i = pool.Count - 1; i >= 0; i--)
        {
            var d = pool[i];
            if (d == null || string.IsNullOrEmpty(d.equipId)) continue;
            string key = d.job + ":" + d.equipId;
            if (keep.TryGetValue(key, out int keepAt) && keepAt != i)
            {
                pool.RemoveAt(i);
                removed++;
            }
        }
        if (removed > 0)
            Debug.Log("[TownEquipWear] 同模板装备去重：移除 " + removed + " 件，池剩余 " + pool.Count + " 件");
        return removed;
    }

    /// <summary>
    /// 【2026-12-28 主人「补」：发放侧也收敛】主动发装备（抽奖 / 邮件 / 商店）入池前的唯一判重出口。
    /// 同 (job, equipId) 只留一件，且**绝不挤掉已穿戴件**：
    /// · 同组已有 worn 穿戴件 → 本次发放算重复，不入池、不改动穿戴态（返回 false，调用方按「已拥有」正常收场）；
    /// · 同组只有未穿戴件 → 移除旧的那几条，把新件（最新发放）加进池尾（返回 true）；
    /// · 同组无记录 → 直接加（返回 true）。
    /// <para>返回值 = 是否真的把新件加进池了，<b>不是「发放失败」</b>：false 表示「已拥有同模板穿戴件，
    /// 本次奖励不重复入池」，调用方仍应视为领取成功（否则 DailyLoginSystem 等会误报 LogError）。</para>
    /// <para>为什么不在 Add 后调 <see cref="DeduplicatePool"/>：那边 worn 优先会把刚发的奖励删掉；
    /// 而 preferLast 式保留新件又会把 worn 穿戴件删掉导致装备栏空槽。入池前判重是唯一两者兼顾的口径。</para>
    /// </summary>
    public static bool TryAddUnique(List<EquipmentData> pool, EquipmentData rec)
    {
        if (pool == null || rec == null || string.IsNullOrEmpty(rec.equipId)) return false;

        bool hasWorn = false;
        for (int i = pool.Count - 1; i >= 0; i--)
        {
            var d = pool[i];
            if (d == null || d.job != rec.job || d.equipId != rec.equipId) continue;
            if (IsWorn(d)) { hasWorn = true; break; }
            pool.RemoveAt(i);   // 旧的同模板未穿戴件 → 让位给新发的这一件
        }
        if (hasWorn) return false;

        pool.Add(rec);
        return true;
    }

    /// <summary>找同 (job, 逻辑槽) 当前穿戴件在池里的下标（最后一个 worn）；没有返回 -1。</summary>
    static int FindWornIndexOfSlot(List<EquipmentData> pool, int job, EquipSlotType slot)
    {
        int found = -1;
        for (int i = 0; i < pool.Count; i++)
        {
            var d = pool[i];
            if (d == null || d.job != job || !IsWorn(d)) continue;
            var inst = PersistentEquipConverter.FromPersistent(d);
            if (inst != null && WeaponLoadoutRules.ResolveLogicalSlot(inst) == slot)
                found = i;
        }
        return found;
    }

    /// <summary>点随身仓库里的装备格 → 弹「装上 / 替换」确认框。
    /// 【2026-12-27】改回复用项目现成的装备替换弹窗（EquipReplaceConfirmUI，预制体 EquipReplaceConfirmPopup：
    /// 新旧两栏 + 品质框 + 属性对比），不再借通用文字确认框 StaminaConfirmPopup。</summary>
    public static void PromptEquip(int poolIndex)
    {
        var data = SaveSystem.Instance?.Data;
        var pool = data?.legacyEquipPool;
        if (pool == null || poolIndex < 0 || poolIndex >= pool.Count) return;
        var rec = pool[poolIndex];
        if (rec == null || IsWorn(rec)) return;

        var inst = PersistentEquipConverter.FromPersistent(rec);
        if (inst == null) return;
        var slot = WeaponLoadoutRules.ResolveLogicalSlot(inst);
        int oldIdx = FindWornIndexOfSlot(pool, rec.job, slot);
        var oldRec = oldIdx >= 0 ? pool[oldIdx] : null;
        var oldInst = oldRec != null ? PersistentEquipConverter.FromPersistent(oldRec) : null;

        string newName = !string.IsNullOrEmpty(inst.equipName) ? inst.equipName : inst.templateId;
        string okLabel;
        string title;
        string hint;
        int gold = oldInst != null ? GameConfig.EquipScrapDraftCoin(oldInst.rarity, slot) : 0;
        bool shown;
        if (oldInst != null)
        {
            title = "替换装备";
            okLabel = "替换";
            // 【2026-12-31 主人拍板】「取消」改「卖出」：不想替换就把这件新装备折成金币卖掉（旧穿戴件不动）。
            // 卖价与旧件折算同源 EquipScrapDraftCoin（同弹窗内两按钮口径一致，普通主手=20 金币）。
            int sellGold = GameConfig.EquipScrapDraftCoin(inst.rarity, slot);
            hint = "替换：旧装备折算 " + gold + " 金币　卖出：获得 " + sellGold + " 金币";
            shown = EquipReplaceConfirmUI.ShowTown(inst, oldInst, title, okLabel, hint,
                () => ApplyEquip(poolIndex, oldIdx, inst, gold),
                () => SellUnworn(poolIndex, inst, sellGold),
                "卖出");
        }
        else
        {
            // 【2026-12-29 主人拍板】空槽（新部位）点背包装备 → 弹单装备弹窗（EquipSlotNewConfirmPopup），
            // 玩家可点取消不强制装备；点「装备」才真正穿上。
            title = "装上装备";
            okLabel = "装备";
            hint = "确认穿上「" + newName + "」吗？";
            shown = EquipReplaceConfirmUI.ShowTownSlotNew(inst, title, okLabel, hint,
                () => ApplyEquip(poolIndex, -1, inst, 0),
                null);
        }
        if (!shown)
            Debug.LogError("[TownEquipWear] 替换弹窗建不起来，本次穿戴取消");
    }

    /// <summary>确认装上 / 替换：旧穿戴件按品质折金并从池移除，新件打 worn → 上装备栏，落盘并刷新界面。</summary>
    static void ApplyEquip(int poolIndex, int oldIdx, EquipInstance newInst, int scrapGold)
    {
        var data = SaveSystem.Instance?.Data;
        var pool = data?.legacyEquipPool;
        if (pool == null || poolIndex < 0 || poolIndex >= pool.Count) return;
        if (oldIdx >= 0 && oldIdx < pool.Count)
        {
            var oldRec = pool[oldIdx];
            if (oldRec != null)
            {
                if (scrapGold > 0) ResourceWallet.Add(ResourceWallet.ResourceType.Gold, scrapGold);
                pool.RemoveAt(oldIdx);
                if (poolIndex > oldIdx) poolIndex--;
            }
        }
        var rec = pool[poolIndex];
        SetWorn(rec, true);
        SaveSystem.Instance?.Save();

        // 刷新角色页 + 城镇 HUD + 战力重新换算（Hero 属性重算 / 角色页属性面板 / 冒险页我方战力）
        NotifyEquipChanged();

        string name = newInst != null && !string.IsNullOrEmpty(newInst.equipName)
            ? newInst.equipName : (newInst != null ? newInst.templateId : "装备");
        UIManager.Instance?.ShowToast(scrapGold > 0
            ? "已替换「" + name + "」，旧装备折算 " + scrapGold + " 金币"
            : "已装上「" + name + "」");
        Debug.Log("[TownEquipWear] 装上/替换：" + name + "，旧件折金 " + scrapGold);
    }

    /// <summary>【2026-12-31 主人拍板】替换弹窗点「卖出」：把未穿戴的这件新装备按 EquipScrapDraftCoin 折金币，
    /// 从池里移除、落盘并刷新界面（旧穿戴件保持不动；与 ApplyEquip 的旧件折算同一价格口径）。</summary>
    static void SellUnworn(int poolIndex, EquipInstance inst, int gold)
    {
        var data = SaveSystem.Instance?.Data;
        var pool = data?.legacyEquipPool;
        if (pool == null || poolIndex < 0 || poolIndex >= pool.Count) return;
        var rec = pool[poolIndex];
        if (rec == null || IsWorn(rec)) return;   // 已穿戴件绝不能被卖掉
        pool.RemoveAt(poolIndex);
        if (gold > 0) ResourceWallet.Add(ResourceWallet.ResourceType.Gold, gold);
        SaveSystem.Instance?.Save();
        NotifyEquipChanged();

        string name = inst != null && !string.IsNullOrEmpty(inst.equipName)
            ? inst.equipName : (inst != null ? inst.templateId : "装备");
        UIManager.Instance?.ShowToast("已卖出「" + name + "」，获得 " + gold + " 金币");
        Debug.Log("[TownEquipWear] 卖出：" + name + "，得金币 " + gold);
    }

    /// <summary>
    /// 局外装备数据变化（洗练 / 换上·替换）后的统一刷新出口（2026-12-27 主人拍板「装备属性洗炼后战力要重新换算，
    /// 替换装备后也要重新换算」）：战力真源 <see cref="PowerCalc.TownTeamPower"/> / <see cref="PowerCalc.TownPlayerPower"/>
    /// 每次现读存档穿戴件，这里负责把已经显示出来的数字与面板立即跟上：
    /// ① 战内 Hero 属性重算（与 <see cref="EquipEnhanceSystem.TryEnhance"/> 同口径）→ ② 角色页装备栏
    /// → ③ 角色页属性面板（若在屏）→ ④ 随身仓库（若在屏）→ ⑤ 城镇 HUD → ⑥ 冒险页「我方战力」（若在屏）。
    /// </summary>
    public static void NotifyEquipChanged()
    {
        Hero.Instance?.RecalcAttr();
        CharacterEquipBar.RefreshIfBound();
        CharacterUI.RefreshAttrsIfOpen();
        CharacterUI.RefreshBagIfOpen();
        GuildHallUI.RefreshAllHudStatic();
        AdventureUI.RefreshPowerIfOpen();
    }
}
