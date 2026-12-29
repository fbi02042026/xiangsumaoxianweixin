using System.Collections.Generic;
using UnityEngine;
using System.Linq;

/// <summary>
/// 格子背包系统：支持装备占多格，按槽位穿戴，同部位不重复
/// </summary>
public partial class BattleBagSystem : Singleton<BattleBagSystem>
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
