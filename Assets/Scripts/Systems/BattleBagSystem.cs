using System.Collections.Generic;
using UnityEngine;
using System.Linq;

/// <summary>
/// 格子背包系统：支持装备占多格，按槽位穿戴，同部位不重复
/// </summary>
public class BattleBagSystem : Singleton<BattleBagSystem>
{
    private bool[,] _grid = new bool[GameConfig.BACKPACK_WIDTH, GameConfig.BACKPACK_HEIGHT_MAX];
    // 按槽位索引的装备字典，key为EquipSlotType
    private Dictionary<EquipSlotType, EquipInstance> _equippedBySlot = new Dictionary<EquipSlotType, EquipInstance>();
    private List<BackpackItem> _items = new List<BackpackItem>();
    public event System.Action OnBackpackChanged;
    public event System.Action OnCostumeChanged; // 换装事件

    public class BackpackItem
    {
        public EquipInstance equip;
        /// <summary>
        /// 道具。2026-09-15：背包 12 格改为**只装道具**——
        /// 装备直接穿、替换下来的自动分解，不再占格子。
        /// </summary>
        public ItemInstance item;
        public int x;
        public int y;
        public int width;
        public int height;

        /// <summary>这一格装的是道具（而非装备）。</summary>
        public bool IsItem => item != null;
    }

    /// <summary>撤离/死亡回城：清空局内背包与已装备（裂缝装备不带出）。
    /// 2026-10-21 主人需求：清空前先把局内获得的<b>道具</b>转入城镇背包（角色页可见）。</summary>
    /// <param name="carryOut">
    /// 是否执行「穿戴装备入持久池」快照。默认 true＝正常收尾（死亡/撤离/通关/直进下一关/重开）。
    /// 唯一传 false 的是<b>引导局阵亡重进</b>（<c>BattleManager.RestartTutorialBattle</c>）：
    /// 那不是收尾而是重打，若照常快照会把同一批装备反复塞进仓库（可刷装备）。
    /// </param>
    public void ClearRunEquipment(bool carryOut = true)
    {
        MoveItemsToTownBag();
        if (carryOut) SnapshotEquippedToPersistent();   // T2：清零前先快照穿戴装备入持久池（含死亡/撤离/直进/重开）
        InitNewRun();
    }

    /// <summary>
    /// T2 带出接线（契约 7.4-T2）：把本局穿戴的全部装备（武器+防具）转成持久记录写入
    /// SaveData.legacyEquipPool 并落盘，按当前职业分库。必须在 InitNewRun() 清零之前调用；
    /// 转换 / 写入 / 落盘失败一律 Debug.LogError 暴露，不静默。
    /// </summary>
    void SnapshotEquippedToPersistent()
    {
        // 【2026-12-16 主人拍板「引导走完剧情出师才算过」】引导胜利时穿戴的装备不直接进随身仓库，
        // 先写 <c>SaveData.pendingTutorialEquip</c> 暂存；只有走到 StoryProgress.MarkTutorialDone()
        //（回城剧情 + 起名 + 职业三选一全部完成）才转入正池 legacyEquipPool。
        // 效果：打赢引导战但没走完剧情就强退 → 装备停在暂存，角色页看不到、下局也不注入（＝引导没过不保留装备）。
        // 旧口径【2026-11-23「引导装备也要带出去」】的出师后结果不变，只是入池时机从「引导胜利」推迟到「出师」。
        // 引导局 Mode 仍是 Normal ⇒ IsFormalMainRun 天然为真，仍走本方法同一出口，只是替换写入目标池。
        // 【第九节 R1 / 2026-11-19 + 第十节 / 2026-11-19 主人拍板】带出范围：主线正式关（三难度）+ 支线岛 + 终章。
        // 主线困难/噩梦 Mode 仍是 Normal，IsFormalMainRun 天然包含；支线岛/终章按主人拍板「算主线可带出」纳入。
        // 竞技场/裂隙/资源本/羁绊本仍排除（但进战注入无玩法守卫，照样穿主线带出的装备）。
        // 🔴 不直接改 IsFormalMainRun 定义：它还管 Boss 加成/结算等主线专属门禁，改了会连带放开。
        // InstanceQuiet 只读查询已有实例，不建物、不刷 Error；战斗收尾期可用。
        var bm = BattleManager.InstanceQuiet;
        bool carryScope = bm != null
                          && (bm.IsFormalMainRun || bm.IsSideIsland || bm.IsFinale);
        if (!carryScope)
        {
            Debug.Log("[GridBackpack] 本玩法不在带出范围（竞技场/裂隙/资源本/羁绊本不带出）");
            return;
        }

        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[GridBackpack] 带出快照失败：存档未就绪，本局穿戴装备无法入池");
            return;
        }
        int job = (int)PlayerJobDefs.GetSelected();
        // 【2026-12-16】引导局未出师 → 写暂存池，出师时由 MarkTutorialDone 转入正池；其余照旧直接入正池。
        bool tutorialHold = bm != null && bm.IsTutorialRun && !StoryProgress.TutorialDone;
        var destPool = tutorialHold
            ? (data.pendingTutorialEquip ??= new List<EquipmentData>())
            : (data.legacyEquipPool ??= new List<EquipmentData>());
        var equipped = GetEquippedItems();
        int carried = 0;
        for (int i = 0; i < equipped.Count; i++)
        {
            var eq = equipped[i];
            if (eq == null || string.IsNullOrEmpty(eq.templateId)) continue;
            try
            {
                var rec = PersistentEquipConverter.ToPersistent(eq, job, PersistentEquipConverter.RollQualityScore(eq.rarity, bm != null ? bm.BattleDifficulty : 0));
                if (rec == null)
                {
                    Debug.LogError($"[GridBackpack] 带出快照：{eq.equipName}({eq.templateId}) 转换返回 null，未入池");
                    continue;
                }
                destPool.Add(rec);
                // 【2026-12-24 显式穿戴体系】带出件延续局内穿戴 → 打 worn，并清同槽旧 worn（退回随身仓库）。
                TownEquipWearSystem.MarkWornOnCarryOut(destPool, rec);
                carried++;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[GridBackpack] 带出快照：{eq.equipName}({eq.templateId}) 转换/写入异常：{e}");
            }
        }
        try
        {
            SaveSystem.Instance?.Save();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[GridBackpack] 带出快照：落盘失败：{e}");
        }
        Debug.Log($"[GridBackpack] 带出快照：本局穿戴装备入{(tutorialHold ? "引导暂存池（待出师转仓）" : "随身仓库")} {carried}/{equipped.Count} 件（职业 job={job}）");
    }

    /// <summary>
    /// 回城转移：把局内背包里的道具合并进 <c>SaveData.townBagItems</c>（角色页背包数据源）。
    /// 装备本就不带出（替换分解口径不变），这里只搬道具。转移成功即存档。
    /// </summary>
    void MoveItemsToTownBag()
    {
        if (_items == null || _items.Count == 0) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[GridBackpack] 回城转移失败：存档未就绪，本局道具丢失无法入账");
            return;
        }
        data.townBagItems ??= new Dictionary<string, int>();
        int moved = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            var bip = _items[i];
            if (bip?.item == null || bip.item.count <= 0) continue;
            // 【2026-11-02】招募卷是「存档计数字段」而不是背包条目：
            // 裂隙每 10 层宝箱把它作为道具发进战斗背包（让玩家在背包里摸得到），
            // 回城时必须折回 mercScrollCommon / mercScrollLegendary，否则酒馆认不到（两套账对不上）。
            if (TryFoldScrollToSave(data, bip.item.defId, bip.item.count))
            {
                moved += bip.item.count;
                continue;
            }
            data.townBagItems.TryGetValue(bip.item.defId, out int cur);
            data.townBagItems[bip.item.defId] = cur + bip.item.count;
            moved += bip.item.count;
        }
        if (moved > 0)
        {
            SaveSystem.Instance?.Save();
            Debug.Log($"[GridBackpack] 回城转移：本局道具 {moved} 个 → 城镇背包（角色页可见）");
        }
    }

    /// <summary>
    /// 招募卷道具 → 存档计数字段的折算出口（唯一）。返回 true = 已折算，不要再塞 townBagItems。
    /// <para>rare（稀有）那一档 2026 年已废弃（SaveData 里会一次性折进普通卷轴并清零），
    /// 所以这里也折进 <c>mercScrollCommon</c>，保持与酒馆口径一致。</para>
    /// </summary>
    static bool TryFoldScrollToSave(SaveData data, string defId, int count)
    {
        if (data == null || string.IsNullOrEmpty(defId) || count <= 0) return false;
        switch (defId)
        {
            case "item_scroll_merc_common":
            case "item_scroll_merc_rare":
                data.mercScrollCommon += count;
                return true;
            case "item_scroll_merc_legendary":
                data.mercScrollLegendary += count;
                return true;
            default:
                return false;
        }
    }

    // ===== 本局获得口径（2026-10-21 主人需求：战斗背包只显示当前战斗里获得的东西）=====

    /// <summary>开局时的天赋石快照；RunGainedTalents = 现值 - 快照。</summary>
    long _runTalentBase;
    /// <summary>开局时的金币快照；RunGainedGold = 现值 - 快照。</summary>
    long _runGoldBase;

    /// <summary>本局获得的天赋石（精英/Boss 掉落、记录点首通等都算）。</summary>
    public long RunGainedTalents
    {
        get
        {
            long cur = ResourceWallet.Get(SaveSystem.Instance?.Data, ResourceWallet.ResourceType.TalentPoint);
            return cur > _runTalentBase ? cur - _runTalentBase : 0;
        }
    }

    /// <summary>本局获得的金币（掉落/首通奖励/宝箱等都算）。</summary>
    public long RunGainedGold
    {
        get
        {
            long cur = ResourceWallet.Get(SaveSystem.Instance?.Data, ResourceWallet.ResourceType.Gold);
            return cur > _runGoldBase ? cur - _runGoldBase : 0;
        }
    }

    public void InitNewRun()
    {
        _grid = new bool[GameConfig.BACKPACK_WIDTH, GameConfig.BACKPACK_HEIGHT_MAX];
        _equippedBySlot.Clear();
        _items.Clear();
        // 开新局 = 「本局获得」清零口径的唯一出口（StartNewRun / 引导重置都走这里）
        _runTalentBase = ResourceWallet.Get(SaveSystem.Instance?.Data, ResourceWallet.ResourceType.TalentPoint);
        _runGoldBase = ResourceWallet.Get(SaveSystem.Instance?.Data, ResourceWallet.ResourceType.Gold);
        AdventureLogFragments.ResetRunGains();
        OnBackpackChanged?.Invoke();
    }

    /// <summary>
    /// 教程/开局：把默认武器装到普攻手（自动检测 Left/Right）。
    /// </summary>
    public bool EnsureStarterWeapon()
    {
        if (GetEquippedInLogicalSlot(EquipSlotType.MainHand) != null) return false;

        EquipTemplate tpl = ConfigManager.Instance != null
            ? ConfigManager.Instance.GetEquipTemplate("equip_training_sword")
            : null;
        if (tpl == null)
            tpl = Resources.Load<EquipTemplate>(ContentPaths.Config.Equips + "/equip_training_sword");
        if (tpl == null)
        {
            Debug.LogWarning("[GridBackpack] 缺少 equip_training_sword，跳过默认武器");
            return false;
        }

        tpl.ResolveIcon();
        int lv = Hero.Instance != null ? Hero.Instance.level : 1;
        var eq = EquipInstance.GenerateFromTemplate(tpl, 0, lv, true, Rarity.Common);
        // 2026-10-11：这行原是直接拿模板纯名覆盖，会把 GenerateFromTemplate 刚加上的稀有度前缀抹掉。
        // 主人拍板「以后都统一这种命名规则，不管是什么」，所以这里也要走同一个前缀出口。
        eq.equipName = WeaponAffixSystem.RarityPrefix(eq.rarity) + tpl.equipName;
        if (eq.icon == null) eq.icon = tpl.icon ?? EquipIcons.Get(tpl.iconFileName);

        if (!TryEquipDirect(eq))
        {
            Debug.LogWarning($"[GridBackpack] 默认武器无法装备: {eq.equipName}");
            return false;
        }

        Debug.Log($"[GridBackpack] 已装备默认武器到普攻手: {eq.equipName} hand={eq.weaponHand}");
        return true;
    }

    [System.Obsolete("Use EnsureStarterWeapon")]
    public bool EnsureStarterOffHandWeapon() => EnsureStarterWeapon();

    // ===== 道具（2026-09-15：背包格子只装道具，装备不再入包）=====

    /// <summary>
    /// 往背包放一份道具，能叠就叠（受 stackMax 限制），全部放不下返回 false。
    /// 道具一律 1×1。
    /// </summary>
    public bool TryAddItemStack(string defId, int count, out BackpackItem placed, bool notify = true)
    {
        return TryAddItemStackLeftover(defId, count, out placed, out _, notify);
    }

    /// <summary>
    /// 2026-10-22 新增（佣兵碎片入包 T5）：与 <see cref="TryAddItemStack"/> 同一套堆叠算法，
    /// 但把「没放下的余量」带出去 —— 碎片不许作废，余量由调用方（统一发碎片入口）转邮件。
    /// placed = 第一份被塞进去的条目（纯堆叠进旧堆时也指向那堆）；一个都没放下时为 null。
    /// </summary>
    public bool TryAddItemStackLeftover(string defId, int count, out BackpackItem placed, out int leftover, bool notify = true)
    {
        placed = null;
        leftover = 0;
        if (string.IsNullOrEmpty(defId) || count <= 0) return false;

        var def = ItemDefs.Get(defId);
        if (def == null)
        {
            Debug.LogWarning($"[背包] 未知道具 id：{defId}（道具表里没有这一行）");
            return false;
        }

        int left = count;

        // 1) 先往已有堆叠里塞
        if (def.stackMax > 1)
        {
            for (int i = 0; i < _items.Count && left > 0; i++)
            {
                var it = _items[i];
                if (it?.item == null || it.item.defId != defId) continue;
                if (it.item.count >= def.stackMax) continue;
                int add = Mathf.Min(def.stackMax - it.item.count, left);
                it.item.count += add;
                left -= add;
                if (placed == null) placed = it;
            }
        }

        // 2) 剩下的开新格
        while (left > 0)
        {
            if (!FindEmptyPosition(1, 1, out int x, out int y)) break;
            int add = def.stackMax > 1 ? Mathf.Min(def.stackMax, left) : 1;
            var bi = new BackpackItem
            {
                item = new ItemInstance(defId, add),
                x = x, y = y, width = 1, height = 1
            };
            OccupyGrid(x, y, 1, 1, true);
            _items.Add(bi);
            left -= add;
            if (placed == null) placed = bi;
        }

        if (placed == null)
        {
            leftover = left;   // 一个都没放下：余量 = 全部（碎片不许作废，调用方走邮件）
            return false;
        }
        leftover = left;
        NotifyBackpackChanged();
        if (notify)
        {
            int got = count - left;
            if (got > 0)
                UIManager.Instance?.ShowToast($"获得 {def.name} ×{got}", true);   // 2026-10-06 主人拍板：物品获得 force 弹
        }
        return true;
    }

    /// <summary>
    /// 预检：defId 的 count 个能否全部装进背包（不真正入账）。
    /// 碎片邮件领取前的容量预检用（2026-10-22 新增）——碎片不许作废，装不下就不发。
    /// 容量 = 已有同 id 堆的剩余空间 + 空格数 × stackMax（行解锁口径与 FindEmptyPosition 一致）。
    /// </summary>
    public bool CanFitItemStack(string defId, int count)
    {
        if (string.IsNullOrEmpty(defId) || count <= 0) return true;
        var def = ItemDefs.Get(defId);
        if (def == null) return false;

        long capacity = 0;
        if (def.stackMax > 1)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it?.item == null || it.item.defId != defId) continue;
                capacity += def.stackMax - it.item.count;
            }
        }
        capacity += (long)CountFreeCells() * Mathf.Max(1, def.stackMax);
        return capacity >= count;
    }

    /// <summary>当前解锁行数内的空格数（战斗内只开放战斗行，与 FindEmptyPosition 同口径）。</summary>
    int CountFreeCells()
    {
        int unlockedRows = GameSceneGate.IsBattle
            ? GameConfig.GetBattleBackpackRows(SaveSystem.Instance?.Data)
            : GameConfig.GetUnlockedBackpackRows(SaveSystem.Instance?.Data);
        int maxY = Mathf.Min(GameConfig.BACKPACK_HEIGHT_MAX, unlockedRows);
        int free = 0;
        for (int y = 0; y < maxY; y++)
            for (int x = 0; x < GameConfig.BACKPACK_WIDTH; x++)
                if (!_grid[x, y]) free++;
        return free;
    }

    /// <summary>按 defId 统计背包里该道具的总持有数（跨堆叠；升星扣碎片 / 满星降权判定用）。2026-10-22 新增。</summary>
    public int CountItemStack(string defId)
    {
        if (string.IsNullOrEmpty(defId)) return 0;
        int total = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it?.item == null || it.item.defId != defId) continue;
            total += it.item.count;
        }
        return total;
    }

    /// <summary>
    /// 按 defId 跨堆扣数量（佣兵升星扣本命碎片用，2026-10-22 新增）。
    /// 数量不足返回 false 且不动任何数据（fail closed）；扣完清空的堆会释放格子。
    /// </summary>
    public bool ConsumeItemStack(string defId, int count)
    {
        if (string.IsNullOrEmpty(defId) || count <= 0) return false;
        if (CountItemStack(defId) < count) return false;

        int left = count;
        for (int i = _items.Count - 1; i >= 0 && left > 0; i--)
        {
            var bi = _items[i];
            if (bi?.item == null || bi.item.defId != defId) continue;
            int take = Mathf.Min(bi.item.count, left);
            bi.item.count -= take;
            left -= take;
            if (bi.item.count <= 0)
                RemoveItemCell(bi);   // 释放格子
        }
        if (left > 0)
        {
            // 理论不可达（上面查过总量）；真发生说明状态被并发改坏 —— 报出来，不静默
            Debug.LogError($"[GridBackpack] ConsumeItemStack({defId}) 扣除后仍剩 {left} 未扣 —— 数据异常");
            return false;
        }
        NotifyBackpackChanged();
        return true;
    }

    /// <summary>
    /// 使用一份道具。【2026-10-31】效果派发收口到 <see cref="ItemUseService"/>（useEffect 的唯一执行出口）。
    /// 失败一律不扣数量 —— 宁可"点了没反应 + 报错"，也不能"道具没了但什么都没发生"。
    /// </summary>
    public bool UseItem(BackpackItem bi)
    {
        if (bi?.item == null) return false;
        var def = bi.item.Def;
        if (def == null || !def.IsUsable) return false;

        if (!ItemUseService.TryApply(def, out string msg))
        {
            Debug.LogWarning($"[背包] 道具 {def.name}({def.id}) 使用失败：{msg}");
            if (!string.IsNullOrEmpty(msg))
                UIManager.Instance?.ShowToast(msg);
            return false;
        }

        ConsumeItem(bi, 1);
        if (!string.IsNullOrEmpty(msg))
            UIManager.Instance?.ShowToast($"使用 {def.name}：{msg}");
        return true;
    }

    /// <summary>整格丢弃。任务道具等 canDrop=false 的返回 false（UI 应直接不显示丢弃按钮）。</summary>
    public bool DropItemStack(BackpackItem bi)
    {
        if (bi?.item == null) return false;
        var def = bi.item.Def;
        if (def != null && !def.canDrop) return false;
        RemoveItemCell(bi);
        NotifyBackpackChanged();
        return true;
    }

    void ConsumeItem(BackpackItem bi, int n)
    {
        if (bi?.item == null) return;
        bi.item.count -= n;
        if (bi.item.count > 0)
        {
            NotifyBackpackChanged();
            return;
        }
        RemoveItemCell(bi);
        NotifyBackpackChanged();
    }

    void RemoveItemCell(BackpackItem bi)
    {
        if (bi == null) return;
        OccupyGrid(bi.x, bi.y, bi.width, bi.height, false);
        _items.Remove(bi);
    }

    void NotifyBackpackChanged()
    {
        OnBackpackChanged?.Invoke();
        BattleUI.Instance?.UpdateBackpackGrid();
    }

    public bool TryAddItem(EquipInstance equip, out BackpackItem item)
    {
        item = null;
        if (equip == null) return false;
        if (Hero.Instance != null && equip.requireLevel > Hero.Instance.level)
        {
            UIManager.Instance?.ShowToast($"等级不足！{equip.equipName}需要{equip.requireLevel}级才能装备");
            return false;
        }

        if (WeaponLoadoutRules.IsLoadoutItem(equip))
            return TryAcquireLoadoutItem(equip, out item);

        // 防具：同部位唯一
        return TryAddUniqueBySlot(equip, out item);
    }

    /// <summary>
    /// 武器组入包：按 weaponHand 替换对应部位；双手清空主+副；旧件直接变强化石。只入包不穿槽。
    /// </summary>
    public bool TryAcquireLoadoutItem(EquipInstance equip, out BackpackItem item)
    {
        item = null;
        if (equip == null) return false;

        WeaponLoadoutRules.GetSlotsToReplace(equip, out bool clearMain, out bool clearOff);

        if (clearMain)
            ConsumeBagLogicalWeapon(EquipSlotType.MainHand);
        if (clearOff)
            ConsumeBagLogicalWeapon(EquipSlotType.OffHand);

        equip.slotType = WeaponLoadoutRules.ResolveLogicalSlot(equip);
        if (!FindEmptyPosition(equip.gridWidth, equip.gridHeight, out int x, out int y))
        {
            UIManager.Instance?.ShowToast($"背包空间不足！{equip.equipName}需要{equip.gridWidth}x{equip.gridHeight}格空间");
            return false;
        }

        item = PlaceItemInGrid(equip, x, y);
        Hero.Instance?.RecalcAttr();
        OnBackpackChanged?.Invoke();
        NotifyCostumeChanged();
        AchievementSystem.Instance?.OnObtainEquip(equip.rarity);
        AdventureLogAchievements.OnEquipPicked();
        return true;
    }

    /// <summary>掉落/通关选中：同部位最多 1 件，只进背包（无穿戴槽）。</summary>
    public bool TryAddUniqueBySlot(EquipInstance equip, out BackpackItem item)
    {
        item = null;
        if (equip == null) return false;
        if (WeaponLoadoutRules.IsLoadoutItem(equip))
            return TryAcquireLoadoutItem(equip, out item);

        // 同部位防具：旧件折强化石
        var old = FindBagEquipByArmorSlot(equip.slotType);
        if (old != null && old != equip)
            ScrapBagEquip(old);

        if (FindEmptyPosition(equip.gridWidth, equip.gridHeight, out int x, out int y))
        {
            item = PlaceItemInGrid(equip, x, y);
            Hero.Instance?.RecalcAttr();
            OnBackpackChanged?.Invoke();
            NotifyCostumeChanged();
            AchievementSystem.Instance?.OnObtainEquip(equip.rarity);
            AdventureLogAchievements.OnEquipPicked();
            return true;
        }
        UIManager.Instance?.ShowToast($"背包空间不足！{equip.equipName}需要{equip.gridWidth}x{equip.gridHeight}格空间");
        return false;
    }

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
        OnBackpackChanged?.Invoke();
        NotifyCostumeChanged();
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

    public void DecomposeItem(BackpackItem item)
    {
        if (item?.equip != null && IsEquipped(item.equip))
            UnequipItem(item.equip.slotType);
        int gold = GameConfig.EquipScrapGold(item.equip.rarity, item.equip.star);
        if (BattleManager.Instance != null)
            BattleManager.Instance.GrantRunGold(gold);   // 2026-10-18：走进账唯一出口（结算毛额同账）
        else
        {
            // 城镇分解：发局外金币
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, gold, save: false, notify: true);
        }
        DropItem(item);
        // 【2026-12-27 主人拍板「高品质装备拆解后有几率掉」】主动分解同走拆解掉洗练石（稀有及以上）
        EnchantStoneSource.OnDecompose(item.equip.rarity, save: false, notify: true);
        // 【2026-10-18 双钱包拆分】战斗内分解走 GrantRunGold →「本局获得金币」，与城镇分解同叫金币
        UIManager.Instance?.ShowToast($"分解{item.equip.equipName}获得{gold}金币", true);
    }

    public List<BackpackItem> GetAllBackpackItems() => _items;

    /// <summary>开箱整理：把物品挪到新格子（不重叠）。</summary>
    public bool TryMoveItem(BackpackItem item, int newX, int newY)
    {
        if (item == null || (item.equip == null && item.item == null)) return false;
        int unlockedRows = GameConfig.GetUnlockedBackpackRows(SaveSystem.Instance?.Data);
        int maxY = Mathf.Min(GameConfig.BACKPACK_HEIGHT_MAX, unlockedRows);
        if (newX < 0 || newY < 0 || newX + item.width > GameConfig.BACKPACK_WIDTH || newY + item.height > maxY)
            return false;

        OccupyGrid(item.x, item.y, item.width, item.height, false);
        if (!IsAreaEmpty(newX, newY, item.width, item.height))
        {
            OccupyGrid(item.x, item.y, item.width, item.height, true);
            return false;
        }
        item.x = newX;
        item.y = newY;
        OccupyGrid(newX, newY, item.width, item.height, true);
        OnBackpackChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 整理背包：大件靠左、小件靠右，均从上往下排，尽量腾出右侧空地。
    /// </summary>
    public void OrganizeBackpack()
    {
        if (_items.Count == 0)
        {
            OnBackpackChanged?.Invoke();
            return;
        }

        var pending = new List<BackpackItem>(_items);
        _items.Clear();
        _grid = new bool[GameConfig.BACKPACK_WIDTH, GameConfig.BACKPACK_HEIGHT_MAX];

        // 面积大优先，其次高/宽，尽量先占左侧
        pending.Sort((a, b) =>
        {
            int areaA = a.width * a.height;
            int areaB = b.width * b.height;
            if (areaA != areaB) return areaB.CompareTo(areaA);
            if (a.height != b.height) return b.height.CompareTo(a.height);
            return b.width.CompareTo(a.width);
        });

        var failed = new List<BackpackItem>();
        for (int i = 0; i < pending.Count; i++)
        {
            var bip = pending[i];
            if (bip == null || bip.equip == null) continue;
            bip.width = bip.equip.gridWidth;
            bip.height = bip.equip.gridHeight;
            if (FindEmptyPosition(bip.width, bip.height, out int x, out int y))
            {
                bip.x = x;
                bip.y = y;
                OccupyGrid(x, y, bip.width, bip.height, true);
                _items.Add(bip);
            }
            else
            {
                failed.Add(bip);
            }
        }

        // 极端情况放不下的仍尝试塞回（保持不丢装备）
        for (int i = 0; i < failed.Count; i++)
        {
            var bip = failed[i];
            if (FindEmptyPosition(bip.width, bip.height, out int x, out int y))
            {
                bip.x = x;
                bip.y = y;
                OccupyGrid(x, y, bip.width, bip.height, true);
                _items.Add(bip);
            }
            else
            {
                Debug.LogWarning($"[Backpack] 整理后无法放置: {bip.equip?.equipName}");
                _items.Add(bip);
            }
        }

        OnBackpackChanged?.Invoke();
        UIManager.Instance?.ShowToast("背包已整理");
    }

    static bool MatchesLogicalWeaponSlot(EquipInstance eq, EquipSlotType logicalSlot)
    {
        if (eq == null || !WeaponLoadoutRules.IsLoadoutItem(eq)) return false;
        // 【2026-10-07 主人拍板】fail closed：本函数<b>只</b>在「逻辑主手 / 副手」这组武器槽里做判断。
        // 传进 Chest / Feet 等防具槽 → 一律不匹配。
        // 改前末尾 `return !offHandRole;` 完全不看 logicalSlot，拿 Chest 来问会把主武器
        // 当成同槽旧件交出去，被 TryEquipDirect 分解掉（主人报「主武器没了 / 抽中装备后消失」）。
        if (logicalSlot != EquipSlotType.MainHand && logicalSlot != EquipSlotType.OffHand)
            return false;
        bool offHandRole = WeaponLoadoutRules.IsShield(eq) || WeaponLoadoutRules.IsOffHandWeapon(eq);
        if (logicalSlot == EquipSlotType.OffHand) return offHandRole;
        return !offHandRole;
    }

    /// <summary>
    /// 获取所有已装备的属性加成
    /// </summary>
    public List<AttrBonusData> GetAllEquippedBonus()
    {
        List<AttrBonusData> allBonus = new List<AttrBonusData>();
        foreach (var equip in GetEquippedItems())
        {
            if (equip?.attrBonus == null) continue;
            float enhanceMul = EquipEnhanceSystem.GetMultiplier(equip);
            int baseCount = Mathf.Clamp(equip.baseAttrCount, 0, equip.attrBonus.Count);
            for (int i = 0; i < equip.attrBonus.Count; i++)
            {
                var b = equip.attrBonus[i];
                if (b == null) continue;
                float v = b.value;
                if (i < baseCount && enhanceMul > 1.001f)
                    v *= enhanceMul;
                allBonus.Add(new AttrBonusData
                {
                    attrType = b.attrType,
                    value = v,
                    isPercent = b.isPercent
                });
            }
            if (equip.enchants != null)
            {
                foreach (var enchant in equip.enchants)
                {
                    if (enchant == null) continue;
                    allBonus.Add(new AttrBonusData { attrType = enchant.attrType, value = enchant.value, isPercent = enchant.isPercent });
                }
            }
        }
        return allBonus;
    }

    public List<EquipInstance> GetAllItemsForLegacy()
    {
        List<EquipInstance> all = _items.Select(i => i.equip).Where(e => e != null).Distinct().ToList();
        all = all.OrderByDescending(e => e.GetSortWeight()).ToList();
        return all;
    }
}