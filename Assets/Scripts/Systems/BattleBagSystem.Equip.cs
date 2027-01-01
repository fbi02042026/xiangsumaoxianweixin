using System.Collections.Generic;
using UnityEngine;
using System.Linq;

// 格子背包 partial —— 掉落/装备穿戴流程（纯位移拆出，无逻辑改动）
public partial class BattleBagSystem
{
    void ConsumeBagLogicalWeapon(EquipSlotType logicalSlot)
    {
        var old = GetEquippedInLogicalSlot(logicalSlot);
        if (old != null)
            ScrapBagEquip(old);
    }

    // 背包已满时自动让位：与「替换/丢掉直接分解」是同一套，统一走 ScrapEquip
    void ScrapBagEquip(EquipInstance equip) => ScrapEquip(equip);

    /// <summary>同部位替换折币（【2026-10-18 主人拍板】拆分旧武器改发局内币，不再发分解材料）：按当前职业给一点口吻。
    /// 【2026-10-31 主人拍板】文案统一叫「抽奖币」（折的是局内抽奖币池，与 10-18 战斗内货币命名口径一致）。
    /// 【2026-12-16 主人拍板「局内取消抽奖、去掉抽奖币这个单位」】单位名跟 <see cref="SlotMachineDefs.RUN_DRAFT_ENABLED"/> 走：
    /// 关闭时 <see cref="WeaponLoadoutRules.GrantScrapGold"/> 实际发的是<b>强化石</b>，文案同步改「强化石」；
    /// 改回 true 时恢复「抽奖币」。与 RunDraftDirector.CoApplyEquipCard 的 scrapLabel 同一口径。</summary>
    static string BuildScrapToast(EquipInstance equip, int gold)
    {
        string name = equip != null && !string.IsNullOrEmpty(equip.equipName) ? equip.equipName : "旧装备";
        string goldTxt = gold > 0 ? $" +{gold}" : "";
        string unit = SlotMachineDefs.RUN_DRAFT_ENABLED ? "抽奖币" : "强化石";
        switch (PlayerJobDefs.GetSelected())
        {
            case PlayerJobId.SwordShield:
                return $"盾墙换防！{name} 折成{unit}{goldTxt}";
            case PlayerJobId.Heavy:
                return $"沉甸甸的不要了——{name} 折成{unit}{goldTxt}";
            case PlayerJobId.Berserker:
                return $"旧货碍手！{name} 折成{unit}{goldTxt}";
            case PlayerJobId.Ranger:
                return $"换新的更好射——{name} 折成{unit}{goldTxt}";
            case PlayerJobId.Mage:
                return $"魔力重组：{name} → {unit}{goldTxt}";
            case PlayerJobId.Priest:
                return $"旧物归尘，化为{unit}{goldTxt}（原：{name}）";
            default:
                return $"{name} 折成{unit}{goldTxt}";
        }
    }

    EquipInstance FindBagEquipByArmorSlot(EquipSlotType slot)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            var e = _items[i]?.equip;
            if (e == null || WeaponLoadoutRules.IsLoadoutItem(e)) continue;
            if (e.slotType == slot) return e;
        }
        return null;
    }

    BackpackItem PlaceItemInGrid(EquipInstance equip, int x, int y)
    {
        var item = new BackpackItem
        {
            equip = equip,
            x = x, y = y,
            width = equip.gridWidth, height = equip.gridHeight
        };
        OccupyGrid(x, y, equip.gridWidth, equip.gridHeight, true);
        _items.Add(item);
        return item;
    }

    void ConsumeLoadoutInLogicalSlot(EquipSlotType logicalSlot, HeroWeaponRig.HandRig rig)
    {
        EquipSlotType wearSlot = logicalSlot;
        if (rig.IsValid)
        {
            wearSlot = logicalSlot == EquipSlotType.OffHand ? rig.SecondarySlot : rig.AttackSlot;
        }

        if (!_equippedBySlot.TryGetValue(wearSlot, out var old) || old == null)
        {
            // 兜底：双手武器可能只记在攻击槽
            if (logicalSlot == EquipSlotType.OffHand) return;
            wearSlot = logicalSlot;
            if (!_equippedBySlot.TryGetValue(wearSlot, out old) || old == null)
                return;
        }

        ConsumeLoadoutEquip(old, wearSlot);
    }

    void ConsumeLoadoutEquip(EquipInstance equip, EquipSlotType wearSlot)
    {
        if (equip == null) return;

        var bi = FindBackpackItemByEquip(equip);
        if (bi != null)
        {
            OccupyGrid(bi.x, bi.y, bi.width, bi.height, false);
            _items.Remove(bi);
        }

        if (equip.weaponType == WeaponType.TwoHand)
        {
            var rig = GetHeroHandRig();
            if (rig.IsValid)
            {
                if (_equippedBySlot.TryGetValue(rig.AttackSlot, out var a) && a == equip)
                    _equippedBySlot.Remove(rig.AttackSlot);
                if (_equippedBySlot.TryGetValue(rig.SecondarySlot, out var s) && s == equip)
                    _equippedBySlot.Remove(rig.SecondarySlot);
            }
            else
            {
                if (_equippedBySlot.TryGetValue(EquipSlotType.MainHand, out var m) && m == equip)
                    _equippedBySlot.Remove(EquipSlotType.MainHand);
                if (_equippedBySlot.TryGetValue(EquipSlotType.OffHand, out var o) && o == equip)
                    _equippedBySlot.Remove(EquipSlotType.OffHand);
            }
        }
        else
        {
            _equippedBySlot.Remove(wearSlot);
        }

        // 【2026-11-08 主人拍板】折币进「战斗中用于抽奖的资源」（GrantScrapGold 唯一出口）。
        // 返回 0 = 没发币（无限裂隙不折币），此时不弹折币提示 —— 裂隙只弹「替换成功」，装备增减照常。
        // 【2026-12-17 主人拍板】去掉「XX 折成强化石 +N」toast：强化石照发，
        // 换新带来的属性净增并入头顶「战力提升 XX」飘字（BattleManager.EquipDrop 链）。
        // BuildScrapToast 保留不删，便于回退。
        WeaponLoadoutRules.GrantScrapGold(equip, save: false);
        // 【2026-12-27 主人拍板「高品质装备拆解后有几率掉」】消耗/顶掉旧件同走拆解掉洗练石（稀有及以上）
        EnchantStoneSource.OnDecompose(equip.rarity, save: false, notify: true);
        Hero.Instance?.RecalcAttr();
    }

    public BackpackItem FindItem(EquipInstance equip)
    {
        if (equip == null) return null;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i]?.equip == equip) return _items[i];
        }
        return null;
    }

    /// <summary>按道具实例回查背包条目。overlay 重建后旧引用可能失效，用实例比对最稳。</summary>
    public BackpackItem FindItemByItem(ItemInstance it)
    {
        if (it == null) return null;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i] != null && ReferenceEquals(_items[i].item, it)) return _items[i];
        }
        return null;
    }

    BackpackItem FindBackpackItemByEquip(EquipInstance equip) => FindItem(equip);

    private bool FindEmptyPosition(int w, int h, out int outX, out int outY)
    {
        outX = -1; outY = -1;
        // 战斗内只开放前 BATTLE_BACKPACK_ROWS(2) 行，与战斗背包 UI 的锁定行数保持一致
        //（否则道具会被放进战斗中根本看不到的第 3 行）。城镇 / 角色页仍走存档真值 3~4 行。
        int unlockedRows = GameSceneGate.IsBattle
            ? GameConfig.GetBattleBackpackRows(SaveSystem.Instance?.Data)
            : GameConfig.GetUnlockedBackpackRows(SaveSystem.Instance?.Data);
        int maxY = Mathf.Min(GameConfig.BACKPACK_HEIGHT_MAX, unlockedRows);
        if (h > maxY) return false;
        for (int y = 0; y <= maxY - h; y++)
            for (int x = 0; x <= GameConfig.BACKPACK_WIDTH - w; x++)
                if (IsAreaEmpty(x, y, w, h)) { outX = x; outY = y; return true; }
        return false;
    }

    private bool IsAreaEmpty(int x, int y, int w, int h)
    {
        for (int i = x; i < x + w; i++)
            for (int j = y; j < y + h; j++)
                if (_grid[i, j]) return false;
        return true;
    }

    private void OccupyGrid(int x, int y, int w, int h, bool occupy)
    {
        for (int i = x; i < x + w; i++)
            for (int j = y; j < y + h; j++)
                _grid[i, j] = occupy;
    }

    public void DropItem(BackpackItem item)
    {
        if (item == null) return;
        if (item.equip != null && IsEquipped(item.equip))
            UnequipItem(item.equip.slotType);
        OccupyGrid(item.x, item.y, item.width, item.height, false);
        _items.Remove(item);
        Hero.Instance?.RecalcAttr();
        OnBackpackChanged?.Invoke();
    }

    /// <summary>通关奖励：只入包（同部位唯一），不穿槽。</summary>
    public bool TryEquipFromReward(EquipInstance equip)
    {
        if (equip == null) return false;
        if (!TryAddUniqueBySlot(equip, out _))
        {
            UIManager.Instance?.ShowToast("背包已满，无法获得装备", true);
            return false;
        }
        string nm = string.IsNullOrEmpty(equip.equipName) ? "装备" : equip.equipName;
        UIManager.Instance?.ShowToast($"获得 {nm}", true);
        return true;
    }

    HeroWeaponRig.HandRig GetHeroHandRig()
    {
        if (Hero.Instance != null && Hero.Instance.costumeManager != null)
        {
            Hero.Instance.costumeManager.EnsureRigReady();
            return Hero.Instance.costumeManager.HandRig;
        }
        if (HeroCostumeManager.Instance != null)
        {
            HeroCostumeManager.Instance.EnsureRigReady();
            return HeroCostumeManager.Instance.HandRig;
        }
        var townPreview = TownHeroCostumePreview.ActiveCostumeManager;
        if (townPreview != null)
        {
            townPreview.EnsureRigReady();
            return townPreview.HandRig;
        }
        return default;
    }

    /// <summary>
    /// HandRig 就绪后把误挂在逻辑槽位的武器挪到攻击手/副手实际槽，修复「主手空、副手双剑」。
    /// </summary>
    public void RemapWeaponWearSlots(in HeroWeaponRig.HandRig rig)
    {
        if (!rig.IsValid || _equippedBySlot.Count == 0) return;

        var moves = new List<(EquipInstance eq, EquipSlotType from, EquipSlotType to)>();
        foreach (var kv in _equippedBySlot)
        {
            EquipInstance eq = kv.Value;
            if (!WeaponLoadoutRules.IsLoadoutItem(eq)) continue;

            EquipSlotType target = WeaponLoadoutRules.ResolveWearSlot(eq, rig);
            if (eq.weaponType == WeaponType.TwoHand)
                target = rig.AttackSlot;
            if (kv.Key == target) continue;
            moves.Add((eq, kv.Key, target));
        }

        if (moves.Count == 0) return;

        for (int i = 0; i < moves.Count; i++)
        {
            var move = moves[i];
            if (!_equippedBySlot.TryGetValue(move.from, out var current) || current != move.eq)
                continue;
            _equippedBySlot.Remove(move.from);
        }

        for (int i = 0; i < moves.Count; i++)
        {
            var move = moves[i];
            _equippedBySlot[move.to] = move.eq;
            move.eq.slotType = move.to;
        }

        Debug.Log($"[GridBackpack] 武器穿戴槽已按 HandRig 重映射 {moves.Count} 件");
    }

    /// <summary>
    /// 穿戴装备：仍留在背包格子里显示，仅标记槽位；已装备的会在 UI 上变暗并标「已装备」。
    /// 武器槽按 HeroWeaponRig 解析：攻击武器→攻击手，盾→另一只手。
    /// </summary>
    public bool EquipItem(BackpackItem item)
    {
        if (item == null || item.equip == null) return false;
        if (Hero.Instance != null && item.equip.requireLevel > Hero.Instance.level)
        {
            UIManager.Instance?.ShowToast($"等级不足，需要{item.equip.requireLevel}级才能装备");
            return false;
        }

        var rig = GetHeroHandRig();
        EquipSlotType slot = rig.IsValid
            ? WeaponLoadoutRules.ResolveWearSlot(item.equip, rig)
            : WeaponLoadoutRules.ResolveLogicalSlot(item.equip);
        item.equip.slotType = slot;

        // #region agent log
        if (WeaponLoadoutRules.IsLoadoutItem(item.equip))
        {
            DebugAgentLog.Log("H8", "BattleBagSystem.EquipItem", "weapon_equip",
                $"{{\"wearSlot\":\"{slot}\",\"weaponHand\":\"{item.equip.weaponHand}\",\"rigAttack\":\"{(rig.IsValid ? rig.AttackSlot.ToString() : "invalid")}\",\"rigSecondary\":\"{(rig.IsValid ? rig.SecondarySlot.ToString() : "invalid")}\",\"tpl\":\"{item.equip.templateId}\"}}");
        }
        // #endregion

        if (WeaponLoadoutRules.IsLoadoutItem(item.equip))
        {
            if (item.equip.weaponType == WeaponType.TwoHand)
            {
                if (rig.IsValid)
                    _equippedBySlot[rig.AttackSlot] = item.equip;
                else
                    _equippedBySlot[EquipSlotType.MainHand] = item.equip;
            }
            else
            {
                _equippedBySlot[slot] = item.equip;
            }
            PurgeStaleWeaponSlotKeys(item.equip, slot, rig);
            if (rig.IsValid)
                RemapWeaponWearSlots(rig);
        }
        else
        {
            ClearSlotIfOccupied(item.equip.slotType, item.equip);
            _equippedBySlot[item.equip.slotType] = item.equip;
        }

        Hero.Instance?.RecalcAttr();
        // 【2027-01-01 诊断问题②「失败结算换装冻结」】冻结锚点链①：日志止于「换装刷新完成」后，
        // 第二条 RecalcAttr 未见 —— 在 OnBackpackChanged / NotifyCostumeChanged 两段各留一个界碑定位卡点。
        Debug.Log($"[GridBackpack] EquipItem：属性重算完成，开始 OnBackpackChanged（订阅数见下一条）");
        OnBackpackChanged?.Invoke();
        Debug.Log("[GridBackpack] EquipItem：OnBackpackChanged 完成，开始 NotifyCostumeChanged");
        NotifyCostumeChanged();
        Debug.Log("[GridBackpack] EquipItem：完成（槽=" + item.equip.slotType + "）");
        return true;
    }

    /// <summary>
    /// 掉落/奖励装备「直接穿上」，**不进背包格子**。
    /// 2026-09-15 需求：装备永不进背包，12 个格子留给道具；被替换下来的旧件自动分解。
    /// 复用 EquipItem 的穿戴逻辑（含武器实际槽位解析与 SPUM 时装刷新），这里只包一层。
    /// </summary>
    /// <param name="countsAsObtain">
    /// 【2026-11-12 主人报「战斗开局又自动 +20 金币」→ 修·主人拍板方案 A】是否计入「获得装备」统计
    /// （AchievementSystem 的 equip_collect_* 与冒险日志 A007）。
    /// 职业起步武器每局开局都会重发一套（PlayerJobDefs.ApplyForBattle），那是「重置」不是「获得」，
    /// 计入会凭空推进成就：累计到 10 件时发 equip_collect_10 奖励 = 金币 ×20 → 一进战斗就弹
    /// 「获得 金币 +20」的 toast。所以开局发装的调用点必须传 false。
    /// 真获得（抽奖 / 掉落 / 通关宝箱 / 日志里程 / 商店 / 裂隙记录点）保持默认 true，行为不变。
    /// </param>
    public bool TryEquipDirect(EquipInstance equip, bool countsAsObtain = true)
    {
        if (equip == null) return false;

        var rig = GetHeroHandRig();
        EquipSlotType slot = rig.IsValid
            ? WeaponLoadoutRules.ResolveWearSlot(equip, rig)
            : WeaponLoadoutRules.ResolveLogicalSlot(equip);
        // 【2026-10-07 主人报「抽中装备后主手武器消失」→ 修】
        // 这里<b>必须</b>用 GetEquippedInSlot：slot 可能是 Chest / Feet 这类<b>防具槽</b>。
        // 改前用的是 GetEquippedInLogicalSlot —— 那是「查逻辑主手 / 副手的<b>武器</b>」专用 API，
        // 内部 MatchesLogicalWeaponSlot 对非 OffHand 一律 return true（根本不看传进去的槽），
        // 于是拿 Chest 去问，它会把<b>主武器</b>当成 Chest 的旧件返回 → ScrapEquip 当场把剑分解了。
        // 换下谁，先记下来（穿成功后再分解它）
        var old = GetEquippedInSlot(slot);

        // 【2026-11-22 动态难度】战力增量必须在 EquipItem 之前取：穿上后当前穿戴已含新件，
        // EquipSwapPowerDelta 差值会归零。真获得才算（开局发装 countsAsObtain=false 不算）。
        int adaptivePowerGain = countsAsObtain ? AdaptiveDifficulty.PowerGainBeforeEquip(equip) : 0;

        var tmp = new BackpackItem
        {
            equip = equip,
            x = 0, y = 0,
            width = equip.gridWidth,
            height = equip.gridHeight
        };
        if (!EquipItem(tmp)) return false;
        // 【2027-01-01 诊断问题②】冻结锚点链②：EquipItem 完成、获得统计未开始
        Debug.Log("[GridBackpack] TryEquipDirect：EquipItem 完成，进入获得统计/拆旧链");

        // 与入包穿戴同一套统计：拿到装备就算数（不进背包也要记）
        // 【2026-11-12 修「开局自动 +20 金币」】开局重发的起步武器不算「获得」，见 countsAsObtain 参数说明。
        if (countsAsObtain)
        {
            AchievementSystem.Instance?.OnObtainEquip(equip.rarity);
            AdventureLogAchievements.OnEquipPicked();
            // 【2026-11-22 动态难度】战力涨幅达标 → 接下来两局冒险放水（真源 AdaptiveDifficulty）。
            // 复用 countsAsObtain 闸：开局系统发装/还原不算「获得」，不触发。
            AdaptiveDifficulty.OnEquipGained(adaptivePowerGain);
        }

        if (old != null && old != equip)
            // 【2026-11-19 主人拍板】进战注入（countsAsObtain:false，系统发装/还原）顶掉起步武器时
            // 不弹「XX 折成抽奖币」——玩家还没抽奖就冒替换提示，莫名其妙（文档 T3 第90行预警的
            // 「多一次折币 Toast」）。玩家主动抽奖替换走默认 countsAsObtain:true，照旧弹。
            ScrapEquip(old, silent: !countsAsObtain);

        // 【2026-10-06 主人报「我的主武器怎么没了」→ 诊断日志】
        // 奖励装备走这条「直接穿上」的链，会把同槽旧件 <b>分解成强化石</b>（主人定的规则：低级的变成材料）。
        // 旧件没了是<b>设计如此</b>；要盯的是新件到底有没有真正落进穿戴槽 —— 落不进去就会表现为「空手」。
        // 出问题时看这一行：槽位、rig、旧件、穿完后两个槽各是谁，一眼能分清楚。
        Debug.Log($"[GridBackpack] 奖励装备直接穿上：新={equip.equipName}({equip.templateId}) " +
                  $"槽={slot} rig有效={rig.IsValid} 攻击槽={rig.AttackSlot} 图标={(equip.icon != null ? "有" : "空")} " +
                  $"spum={equip.ResolveSpumName()}｜顶掉并分解的旧件=" +
                  $"{(old != null ? old.equipName + "(" + old.templateId + ")" : "无")}" +
                  $"｜穿完 主手={SlotDesc(EquipSlotType.MainHand)} 副手={SlotDesc(EquipSlotType.OffHand)}");
        return true;
    }
}
