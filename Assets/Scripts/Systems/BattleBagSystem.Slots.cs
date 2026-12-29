using System.Collections.Generic;
using UnityEngine;
using System.Linq;

// 格子背包 partial —— 穿戴槽查询/分解/卸下（纯位移拆出，无逻辑改动）
public partial class BattleBagSystem
{
    /// <summary>给诊断日志用：某个穿戴槽现在装着谁（没有就写「空」）。</summary>
    string SlotDesc(EquipSlotType slot)
    {
        if (_equippedBySlot != null && _equippedBySlot.TryGetValue(slot, out var e) && e != null)
            return $"{e.equipName}({e.templateId})";
        return "空";
    }

    /// <summary>
    /// 直接分解一件装备，**不要求它在背包里**（替换下来的旧件、没穿的掉落件都走这里）。
    /// 【2026-10-18 主人拍板】产出 = 局内币（GrantScrapGold 统一出口）；不会回流背包。
    /// 【2026-11-08 主人拍板】无限裂隙不发币（GrantScrapGold 返回 0）：装备照常移除，
    /// 折币提示也一并跳过，只由抽奖结果弹「替换成功」。
    /// 分解即消失，不做二次确认（2026-09-15 需求）。
    /// </summary>
    public void ScrapEquip(EquipInstance equip, bool silent = false)
    {
        if (equip == null) return;

        // 万一它还在背包格子里，先把格子清出来
        var bi = FindBackpackItemByEquip(equip);
        if (bi != null)
        {
            OccupyGrid(bi.x, bi.y, bi.width, bi.height, false);
            _items.Remove(bi);
        }
        // 清掉可能残留的已装备标记
        var keys = new List<EquipSlotType>(_equippedBySlot.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            if (_equippedBySlot.TryGetValue(keys[i], out var cur) && cur == equip)
                _equippedBySlot.Remove(keys[i]);
        }

        // 【2026-11-08 主人拍板】折币进「战斗中用于抽奖的资源」（GrantScrapGold 唯一出口）。
        // 返回 0 = 没发币（无限裂隙不折币），此时不弹折币提示 —— 裂隙只弹「替换成功」，装备增减照常。
        // 【2026-12-17 主人拍板】去掉「XX 折成强化石 +N」toast：强化石照发，
        // 换新带来的属性净增并入头顶「战力提升 XX」飘字（BattleManager.EquipDrop 链）。
        WeaponLoadoutRules.GrantScrapGold(equip, save: false);
        // 【2026-12-27 主人拍板「高品质装备拆解后有几率掉」】战斗内替换/分解旧件同走拆解掉洗练石（稀有及以上）
        EnchantStoneSource.OnDecompose(equip.rarity, save: false, notify: true);
        OnBackpackChanged?.Invoke();
    }

    void ClearSlotIfOccupied(EquipSlotType slot, EquipInstance keep)
    {
        if (!_equippedBySlot.TryGetValue(slot, out var old) || old == null || old == keep)
            return;
        // 双手武器占两槽：一并清掉
        if (old.weaponType == WeaponType.TwoHand)
        {
            if (_equippedBySlot.TryGetValue(EquipSlotType.MainHand, out var m) && m == old)
                _equippedBySlot.Remove(EquipSlotType.MainHand);
            if (_equippedBySlot.TryGetValue(EquipSlotType.OffHand, out var o) && o == old)
                _equippedBySlot.Remove(EquipSlotType.OffHand);
        }
        else
            _equippedBySlot.Remove(slot);
    }

    void PurgeStaleWeaponSlotKeys(EquipInstance equip, EquipSlotType wearSlot, HeroWeaponRig.HandRig rig)
    {
        if (equip == null) return;
        var keys = new List<EquipSlotType>(_equippedBySlot.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            EquipSlotType key = keys[i];
            if (key == wearSlot) continue;
            if (_equippedBySlot.TryGetValue(key, out var cur) && cur == equip)
                _equippedBySlot.Remove(key);
        }
    }

    /// <summary>
    /// 卸下装备：只清槽位标记，装备继续留在背包格子。
    /// </summary>
    public bool UnequipItem(EquipSlotType slot)
    {
        if (!_equippedBySlot.TryGetValue(slot, out var equip) || equip == null) return false;

        if (equip.weaponType == WeaponType.TwoHand)
        {
            var rig = GetHeroHandRig();
            if (rig.IsValid)
            {
                if (_equippedBySlot.TryGetValue(rig.AttackSlot, out var m) && m == equip)
                    _equippedBySlot.Remove(rig.AttackSlot);
            }
            else if (_equippedBySlot.TryGetValue(EquipSlotType.MainHand, out var m) && m == equip)
                _equippedBySlot.Remove(EquipSlotType.MainHand);
        }
        else
            _equippedBySlot.Remove(slot);

        Hero.Instance?.RecalcAttr();
        OnBackpackChanged?.Invoke();
        NotifyCostumeChanged();
        return true;
    }

    /// <summary>穿脱后立刻刷新英雄 SPUM 外观（事件 + 直调，避免订阅时机漏掉）。</summary>
    void NotifyCostumeChanged()
    {
        OnCostumeChanged?.Invoke();
        var hero = Hero.Instance;
        if (hero != null && hero.costumeManager != null)
            hero.costumeManager.RefreshCostume();
        else if (HeroCostumeManager.Instance != null)
            HeroCostumeManager.Instance.RefreshCostume();
        // 城镇角色页预览（无战斗 Hero 时）
        if (CharacterUI.Instance != null)
            TownHeroCostumePreview.EnsureOn(CharacterUI.Instance)?.RefreshCostume();
        // 2026-10-09 主人拍板：换装（穿上/换下/替换）后本局战力会变（RunLoadout.TotalPower 已计入已穿戴装备），
        // 必须通知头顶战力 HUD 重算，否则玩家拿到装备看不到战斗力变化。
        PlayerPowerHud.NotifyPowerChanged();
    }

    public bool IsEquipped(EquipInstance equip)
    {
        if (equip == null || !WeaponLoadoutRules.IsLoadoutItem(equip)) return false;
        var logical = WeaponLoadoutRules.ResolveLogicalSlot(equip);
        return GetEquippedInLogicalSlot(logical) == equip;
    }

    /// <summary>
    /// 获取所有生效装备：直接穿戴字典 + 背包内按同部位唯一约束生效的装备。
    /// </summary>
    public List<EquipInstance> GetEquippedItems()
    {
        var list = new List<EquipInstance>();
        var seen = new HashSet<EquipInstance>();
        // 1) 直接穿戴
        foreach (var kv in _equippedBySlot)
        {
            var e = kv.Value;
            if (e == null || !seen.Add(e)) continue;
            list.Add(e);
        }
        // 2) 背包内生效装备
        for (int i = 0; i < _items.Count; i++)
        {
            var e = _items[i]?.equip;
            if (e == null || !seen.Add(e)) continue;
            list.Add(e);
        }
        return list;
    }

    /// <summary>
    /// 换装模拟专用（<see cref="PowerCalc.EquipSwapPowerDelta"/> 战力真值模拟）：
    /// <b>只读快照</b>，不改背包任何状态。镜像 TryEquipDirect → EquipItem → ScrapEquip 的真实结果：
    /// 直接穿戴段在前（新件占旧件键位；空槽新穿插在直接穿戴段尾，与 EquipItem 写字典顺序一致），
    /// 背包生效段在后（被顶旧件若是背包件，随真实 ScrapEquip 一样移出生效集）。
    /// replacedOld = 被顶掉的旧件（与 <see cref="FindSameSlotEquip"/> 同一判据，唯一出口）。
    /// </summary>
    public List<EquipInstance> SnapshotEquippedAfterSwap(EquipInstance newEq, out EquipInstance replacedOld)
    {
        replacedOld = newEq != null ? FindSameSlotEquip(newEq) : null;
        var ordered = new List<EquipInstance>();
        var seen = new HashSet<EquipInstance>();
        bool swapped = false;
        // 1) 直接穿戴段：新件顶旧件键位（字典替换值不改键序，与真实 EquipItem 行为一致）
        foreach (var kv in _equippedBySlot)
        {
            var e = kv.Value;
            if (e == null || !seen.Add(e)) continue;
            if (!swapped && replacedOld != null && e == replacedOld)
            {
                ordered.Add(newEq);
                swapped = true;
            }
            else
            {
                ordered.Add(e);
            }
        }
        if (newEq != null && !swapped)
            ordered.Add(newEq);   // 空槽新穿 / 旧件在背包段：新键追加在直接穿戴段尾（与 EquipItem 写新键同序）
        // 2) 背包内生效装备：原样接在后面（真实顺序 = GetEquippedItems 的第二段）；
        //    被顶旧件若来自背包，真实流程 ScrapEquip 会把它移出 _items，这里同样跳过
        for (int i = 0; i < _items.Count; i++)
        {
            var e = _items[i]?.equip;
            if (e == null || e == replacedOld || !seen.Add(e)) continue;
            ordered.Add(e);
        }
        return ordered;
    }

    /// <summary>
    /// 获取指定槽位的装备。优先读穿戴字典，再兜底查背包。
    /// </summary>
    /// <summary>
    /// 这件装备装上去会顶掉谁（同部位的旧件）；没有旧件返回 null。
    /// 2026-10-05：抽奖 / 通关拿到新装备要先弹窗问玩家「换不换新」，
    /// 「谁会被顶掉」只在这里算一处 —— 武器走逻辑槽、防具走部位槽，
    /// 别让 UI 层再猜一遍槽位规则（猜错就是顶错人）。
    /// </summary>
    public EquipInstance FindSameSlotEquip(EquipInstance newEq)
    {
        if (newEq == null) return null;
        if (WeaponLoadoutRules.IsLoadoutItem(newEq))
            return GetEquippedInLogicalSlot(WeaponLoadoutRules.ResolveLogicalSlot(newEq));
        return GetEquippedInSlot(newEq.slotType);
    }

    public EquipInstance GetEquippedInSlot(EquipSlotType slot)
    {
        var rig = GetHeroHandRig();
        if (rig.IsValid)
        {
            if (slot == rig.AttackSlot)
                return GetEquippedInLogicalSlot(EquipSlotType.MainHand);
            if (slot == rig.SecondarySlot)
                return GetEquippedInLogicalSlot(EquipSlotType.OffHand);
        }

        // 1) 直接穿戴字典
        if (_equippedBySlot.TryGetValue(slot, out var direct) && direct != null)
            return direct;

        // 2) 背包内按 slotType 匹配
        for (int i = 0; i < _items.Count; i++)
        {
            var e = _items[i]?.equip;
            if (e == null) continue;
            if (e.slotType == slot) return e;
        }
        return null;
    }

    /// <summary>
    /// 按逻辑主手/副手查当前生效武器。
    /// 优先读穿戴字典（TryEquipDirect / EquipItem 写入），再兜底查背包格子。
    /// </summary>
    public EquipInstance GetEquippedInLogicalSlot(EquipSlotType logicalSlot)
    {
        // 1) 直接穿戴的装备（不进背包）
        foreach (var kv in _equippedBySlot)
        {
            var e = kv.Value;
            if (e == null || !WeaponLoadoutRules.IsLoadoutItem(e)) continue;
            if (MatchesLogicalWeaponSlot(e, logicalSlot))
                return e;
        }
        // 2) 背包里的武器（旧路径 / 奖励入包）
        for (int i = 0; i < _items.Count; i++)
        {
            var e = _items[i]?.equip;
            if (e == null || !WeaponLoadoutRules.IsLoadoutItem(e)) continue;
            if (MatchesLogicalWeaponSlot(e, logicalSlot))
                return e;
        }
        return null;
    }
}
