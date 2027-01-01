using System;
using UnityEngine;

/// <summary>
/// 持久背包（角色页「随身仓库」）发放入口 —— 唯一、正确的发放点。
/// <para>⚠ 铁律：所有「给玩家发道具 / 装备」都必须走这里，绝不能直接 new 一个 List 塞进 SaveData：
/// - 道具 → SaveData.townBagItems（运行时字典），存盘时由 SaveData 自动 sync 回 townBagItemEntries 落盘；
/// - 装备 → SaveData.legacyEquipPool（直接序列化字段）。
/// 两者都会经 SaveSystem.Save() 落盘，重载后 CharacterUI 的随身仓库能正确显示。</para>
/// <para>战斗局内背包（BattleBagSystem）是另一套、出局清零，与此处<b>完全无关</b>。</para>
/// </summary>
public static class ItemGrantSystem
{
    /// <summary>
    /// 给玩家发道具（入随身仓库 townBagItems）。返回是否成功。
    /// defId 必须是 item_defs.csv 里存在的道具 id；amount &lt;= 0 直接忽略。
    /// </summary>
    public static bool GrantItem(string defId, int amount)
    {
        if (string.IsNullOrEmpty(defId) || amount <= 0) return false;
        var def = ItemDefs.Get(defId);
        if (def == null)
        {
            Debug.LogError("[ItemGrant] 道具不存在，无法发放：" + defId);
            return false;
        }
        try
        {
            var data = SaveSystem.Instance?.Data;
            if (data == null) return false;
            data.TownBagAdd(defId, amount);
            SaveSystem.Instance.Save();
            Debug.Log($"[ItemGrant] 发放道具 {defId} ×{amount} → 随身仓库");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[ItemGrant] 发放道具失败：" + e.Message);
            return false;
        }
    }

    /// <summary>
    /// 给玩家发装备（入仓库 legacyEquipPool）。返回是否成功。
    /// equipId 必须能在 EquipTemplate 表里查到；rarity 用 <see cref="Rarity"/> 枚举值 1~5
    /// （【2026-11-23 修正】旧注释写 0~4，实际一路直接落进 EquipmentData.rarity，
    ///   读取侧 <see cref="PersistentEquipConverter.FromPersistent"/> 是 (Rarity)d.rarity，
    ///   按 0~4 传会整体错一档：2 变绿装、4 变紫装、5 被旧 clamp 截成紫），star 默认 0。
    /// </summary>
    public static bool GrantEquip(string equipId, int rarity, int star = 0)
    {
        if (string.IsNullOrEmpty(equipId)) return false;
        // 运行时模板（竞技场冠军限定武器 + 竞技场商店逐风长弓）在此保证已注册 ——
        // 邮件领取若查不到模板，附件会被标已领导致武器永久丢失，所以在唯一发放入口先补注册（幂等）。
        ArenaSeasonWeapons.EnsureRegistered();
        ArenaShopGoods.EnsureRegistered();
        var tpl = ConfigManager.Instance != null ? ConfigManager.Instance.GetEquipTemplate(equipId) : null;
        if (tpl == null)
        {
            Debug.LogError("[ItemGrant] 装备模板不存在，无法发放：" + equipId);
            return false;
        }
        try
        {
            var data = SaveSystem.Instance?.Data;
            if (data == null) return false;
            data.legacyEquipPool ??= new System.Collections.Generic.List<EquipmentData>();
            var rec = new EquipmentData
            {
                equipId = equipId,
                rarity = Mathf.Clamp(rarity, (int)Rarity.Common, (int)Rarity.Legendary),
                star = star,
                isLegacy = true,
            };
            // 【2026-12-24 显式穿戴体系】新发装备进随身仓库、不自动穿戴；打 worninit 防老档迁移误标。
            TownEquipWearSystem.MarkInitialized(rec);
            data.legacyEquipPool ??= new System.Collections.Generic.List<EquipmentData>();
            // 【2026-12-28 主人「补」】发放侧同模板也只留一件；返回 false = 已有同模板穿戴件、本次不重复入池
            //（仍算领取成功，不误报发放失败）。
            bool added = TownEquipWearSystem.TryAddUnique(data.legacyEquipPool, rec);
            SaveSystem.Instance.Save();
            Debug.Log($"[ItemGrant] 发放装备 {equipId}（稀有度{rarity}） → " +
                      (added ? "随身仓库" : "已有同模板穿戴件，本次不重复入池"));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[ItemGrant] 发放装备失败：" + e.Message);
            return false;
        }
    }

    /// <summary>
    /// 【2027-01-01 v2 主人拍板「背包满了放到邮件里」】发道具：背包有位 → 入随身仓库；
    /// 没位 → 自动转系统邮件（item 附件，玩家在邮箱领取）。返回 true = 已入包或已发邮件（都不丢）。
    /// 满判定 = SaveData.TownBagHasRoomFor（已有同类可堆叠 / 格子数未满）。
    /// </summary>
    public static bool GrantItemOrMail(string defId, int amount, string mailTitle, string mailBody)
    {
        if (string.IsNullOrEmpty(defId) || amount <= 0) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (data.TownBagHasRoomFor(defId)) return GrantItem(defId, amount);

        var mail = new MailEntry
        {
            id = System.Guid.NewGuid().ToString("N"),
            title = mailTitle,
            body = mailBody,
            createTime = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            sender = "系统",
            type = MailType.Reward,
            attachments = new System.Collections.Generic.List<MailAttachment>
            {
                new MailAttachment { type = "item", defId = defId, amount = amount }
            }
        };
        MailSystem.Enqueue(mail, notifyToast: true);
        SaveSystem.Instance.Save();
        Debug.Log($"[ItemGrant] 背包已满，{defId} ×{amount} 转入邮件「{mailTitle}」");
        return true;
    }

    /// <summary>
    /// 发一件<b>已构造好的完整装备实例</b>入随身仓库（legacyEquipPool，全字段含 attrBonus）。
    /// 【2026-11-29 D8 传奇剑 · A 方案】用于「属性写死在配表、造好实例再发」的场景：
    /// 与上面的 GrantEquip（只写 equipId/rarity/star、会丢属性）不同，本方法走
    /// PersistentEquipConverter.ToPersistent 整条映射，attrBonus / 槽位 / 命名全随存档固化，
    /// 出战 FromPersistent 还原时属性不缩水。调用方先经 LoginEquipTable.BuildInstance 造实例。
    /// </summary>
    public static bool GrantEquipInstance(EquipInstance inst)
    {
        if (inst == null || string.IsNullOrEmpty(inst.templateId))
        {
            Debug.LogError("[ItemGrant] 发放装备实例失败：实例为空或缺 templateId");
            return false;
        }
        try
        {
            var data = SaveSystem.Instance?.Data;
            if (data == null) return false;
            // 与 BattleBagSystem 带出快照同一口径：job 取当前职业，qualityScore 按稀有度滚。
            int job = (int)PlayerJobDefs.GetSelected();
            var rec = PersistentEquipConverter.ToPersistent(inst, job,
                PersistentEquipConverter.RollQualityScore(inst.rarity, 0));
            if (rec == null)
            {
                Debug.LogError("[ItemGrant] 发放装备实例失败：ToPersistent 返回 null（" + inst.templateId + "）");
                return false;
            }
            rec.isLegacy = true;
            // 【2026-12-24 显式穿戴体系】新发装备进随身仓库、不自动穿戴；打 worninit 防老档迁移误标。
            TownEquipWearSystem.MarkInitialized(rec);
            data.legacyEquipPool ??= new System.Collections.Generic.List<EquipmentData>();
            // 【2026-12-28 主人「补」】发放侧同模板也只留一件；返回 false = 已有同模板穿戴件、本次不重复入池
            //（仍算领取成功，不误报发放失败）。
            bool added = TownEquipWearSystem.TryAddUnique(data.legacyEquipPool, rec);
            SaveSystem.Instance.Save();
            Debug.Log($"[ItemGrant] 发放装备实例 {inst.equipName}（{inst.templateId}，稀有度{(int)inst.rarity}）"
                      + (added ? $" → 随身仓库，{inst.attrBonus?.Count ?? 0} 条属性随存档固化"
                               : " → 已有同模板穿戴件，本次不重复入池"));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[ItemGrant] 发放装备实例失败：" + e.Message);
            return false;
        }
    }
}
