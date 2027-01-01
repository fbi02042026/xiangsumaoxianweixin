using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 角色页（CharacterUI）**专属**的背包「显示 / 容量」系统。
/// <para>与战斗背包 <see cref="BattleBagSystem"/>（4 列 × 4 行，GameConfig.BACKPACK_*）**完全解耦**，
/// 两边互不影响：这里只是「角色页自己的显示容量」，8 列 × 4 行 = 32 格，**不是第二套存档**，
/// 不新增任何 SaveData 字段，也不写存档。</para>
    /// <para>数据源只读：<see cref="SaveSystem"/> 的全量装备池 legacyEquipPool（角色页 = 持久仓库视图）。
    /// 【2026-10-24 主人拍板·去串味】**不再**回退去读战斗背包 BattleBagSystem（局内背包，出局清零），
    /// 两者彻底解耦，角色页绝不许显示战斗里的东西。出战斗后获得的道具走 settlement →
    /// SaveData.townBagItems（AppendTownDisplays 已显示），与 legacyEquipPool 互不影响。</para>
/// <para>以后想扩容量：只改这里的常量或 HeroVaultGrid.unlockedDisplayRows（3 → 24 格，4 → 32 格），
/// 一行 8 格，**不要动 GameConfig，也不要动战斗/弹窗背包**。</para>
/// </summary>
public static class HeroVaultSystem
{
    /// <summary>角色页网格的默认列数（兜底；实际值由 <see cref="ConfigureLayout"/> 按预制体 GridContainer 读入）。</summary>
    public const int DefaultColumns = 7;
    /// <summary>角色页每页显示行数（兜底；实际值由预制体一屏格子数 ÷ 列数算入）。</summary>
    public const int DefaultRowsPerPage = 3;
    /// <summary>默认解锁行数：2 行（底部余下显示行上锁）。</summary>
    public const int DefaultUnlockedRows = 2;
    /// <summary>2026-12-20：当前显示列数（真源 = 预制体 Content/BackpackPanel/GridContainer 实际摆的格子）。</summary>
    public static int Columns { get; private set; } = DefaultColumns;
    /// <summary>每页显示行数（= 一屏格子数 ÷ 列数）。</summary>
    public static int RowsPerPage { get; private set; } = DefaultRowsPerPage;
    /// <summary>全局逻辑行数上限 = 每页行数 × 页数（3 页 × 3 行 = 9，与 GameConfig.HERO_VAULT_TOTAL_SLOTS 同源）。</summary>
    public static int RowsMax => RowsPerPage * GameConfig.HERO_VAULT_PAGE_COUNT;
    /// <summary>总页数（唯一出处 GameConfig.HERO_VAULT_PAGE_COUNT）。</summary>
    public static int PageCount => GameConfig.HERO_VAULT_PAGE_COUNT;

    /// <summary>
    /// 2026-12-20 / 2026-12-24：角色页网格布局按预制体实际摆法配置（列数 = GridLayoutGroup.constraintCount，
    /// 每页行数 = 一屏格子数 ÷ 列数）。铺格坐标口径跟着走，不再写死列数。
    /// </summary>
    public static void ConfigureLayout(int columns, int rowsPerPage)
    {
        Columns = columns > 0 ? columns : DefaultColumns;
        RowsPerPage = rowsPerPage > 0 ? rowsPerPage : DefaultRowsPerPage;
    }

    /// <summary>已解锁格数（全局连续前缀 N，唯一出口 GameConfig.GetHeroVaultUnlockedSlots）。</summary>
    public static int UnlockedSlots()
    {
        return GameConfig.GetHeroVaultUnlockedSlots(SaveSystem.Instance?.Data);
    }

    /// <summary>全局格序号 → 所在页索引（0 基）。</summary>
    public static int PageOfSlot(int globalSlot)
    {
        return globalSlot / (Columns * RowsPerPage);
    }

    /// <summary>可放格掩码：全局序号 &lt; 已解锁连续前缀 N；false 的格子在 Collect 里预先占住，不可放展示位。</summary>
    static bool[,] BuildUnlockedMask(SaveData data)
    {
        int n = GameConfig.GetHeroVaultUnlockedSlots(data);
        var mask = new bool[Columns, RowsMax];
        for (int y = 0; y < RowsMax; y++)
            for (int x = 0; x < Columns; x++)
                mask[x, y] = (y * Columns + x) < n;
        return mask;
    }

    /// <summary>
    /// 背包排序开关（角色页「整理」按钮切换，纯显示层，不碰存档）：
    /// false = 默认**获得顺序**（同类物品先沾满前面的格子到 99，再按获得顺序往后占格）；
    /// true = **整理态**（2026-12-24 主人拍板「按 1 种类 2 品质」）：
    ///   第一关键字「种类」升序聚拢（装备整体 = 种类 0 排最前，展示位按 DisplayEntry.category 0..4 依次排后），
    ///   第二关键字「品质」降序（装备按 rarity、展示位按 rarityRank，同种类同品质按获得顺序稳定决胜）。
    /// 装备段先铺、展示位段后铺的两段式，种类键天然把两者分开，等价于全仓库统一按「种类→品质」排序。
    /// </summary>
    public static bool SortByRarity;

    /// <summary>随身仓库未穿戴装备 + 其在 legacyEquipPool 中的下标（点击回调据此定位穿戴）。</summary>
    struct UnwornEquip
    {
        public EquipInstance eq;
        public int poolIndex;
    }

    /// <summary>
    /// 按全局解锁前缀（0..N-1）收纳装备与展示位，返回**当前页**的铺设清单。
    /// 全程 try/catch 兜底：出错返回空列表，绝不把异常抛到 UI。
    /// 坐标是全局 7 列 × 9 行坐标（行优先，globalSlot = y*Columns + x），
    /// 只保留 y 落在本页 [page*RowsPerPage, (page+1)*RowsPerPage) 的条目；
    /// 由 HeroVaultGrid 的 FindCellRect 按 (gridX, gridY) 匹配到对应格子。
    /// </summary>
    public static List<BackpackGridVisual.ItemPlacement> Collect(int page)
    {
        var result = new List<BackpackGridVisual.ItemPlacement>();
        try
        {
            if (page < 0) page = 0;
            if (page >= PageCount) return result;
            // 【2026-12-24 主人拍板「抽到装备先进背包，玩家点它决定装上/替换」】推翻 11-19「随身仓库不铺装备格」：
            // 随身仓库铺出「未穿戴」装备格（tags 无 worn 标记），穿戴件（worn）只在装备栏显示、不重复铺格。
            // 点未穿戴装备格 → 弹「装上/替换」（TownEquipWearSystem.PromptEquip）；道具/展示位逻辑不变。
            var equips = new List<UnwornEquip>();
            var rawPool = SaveSystem.Instance?.Data?.legacyEquipPool;
            if (rawPool != null)
            {
                for (int i = 0; i < rawPool.Count; i++)
                {
                    var d = rawPool[i];
                    if (d == null || TownEquipWearSystem.IsWornRecord(d)) continue;
                    var eq = TownBackpackGrid.ToEquipInstance(d);
                    if (eq != null) equips.Add(new UnwornEquip { eq = eq, poolIndex = i });
                }
            }
            // 【2026-12-24 主人拍板「1 种类 2 品质」】装备整体归为一个种类（排在最前，种类键 0），
            // 段内无更细种类 → 第二关键字「品质」按稀有度降序；同品质按下标决胜=稳定排序。
            if (SortByRarity && equips.Count > 1)
            {
                var order = new List<int>(equips.Count);
                for (int i = 0; i < equips.Count; i++) order.Add(i);
                order.Sort((a, b) =>
                {
                    int ra = equips[a].eq != null ? (int)equips[a].eq.rarity : -1;
                    int rb = equips[b].eq != null ? (int)equips[b].eq.rarity : -1;
                    if (ra != rb) return rb - ra;
                    return a - b;
                });
                var sorted = new List<UnwornEquip>(equips.Count);
                for (int i = 0; i < order.Count; i++) sorted.Add(equips[order[i]]);
                equips = sorted;
            }
            var occupied = new bool[Columns, RowsMax];
            // 2026-12-20：未解锁格（含底部锁行里未单格解锁的）先标成已占，找空位时天然跳过；
            // 单格钻石解锁过的格子视同已解锁，可放展示位、计入容量。
            bool[,] unlockedMask = BuildUnlockedMask(SaveSystem.Instance?.Data);
            for (int y = 0; y < RowsMax; y++)
                for (int x = 0; x < Columns; x++)
                    if (!unlockedMask[x, y]) occupied[x, y] = true;
            // 【2026-10-24 主人拍板·修「随身仓库空白」】装备池为空**不再提前 return** ——
            // 原来这里 equips.Count==0 直接返回，把下面的城镇道具/日志碎片/天赋石/徽记/卷轴
            // 展示位全部跳过（存档 legacyEquipPool=0 时整个仓库永远空白，且无任何告警）。
            // 现在：装备有就铺装备，没有就跳装备段，展示位照常铺设。
            // 【2026-12-24 主人拍板「装备都按一个格占，没有占多格的设定了」】
            // 装备统一 1×1，不再读 eq.gridWidth / eq.gridHeight、也不再有跨页/超宽裁剪。
            for (int i = 0; i < equips.Count; i++)
            {
                var eq = equips[i].eq;
                if (eq == null) continue;
                const int w = 1, h = 1;
                int px, py;
                if (!TryFindSlot(occupied, w, h, out px, out py)) continue;  // 放不下 → 跳过
                MarkOccupied(occupied, px, py, w, h, true);
                int capturedIndex = equips[i].poolIndex;
                result.Add(new BackpackGridVisual.ItemPlacement
                {
                    x = px, y = py, w = w, h = h, equip = eq, equipped = false,
                    onClick = () => TownEquipWearSystem.PromptEquip(capturedIndex)
                });
            }

            // 2026-10-21 主人需求：出战斗后在角色页也要能看到「战斗里获得的」东西——
            // 城镇道具（局内道具结算时转入 SaveData.townBagItems）+ 日志碎片（存档总持有）+ 天赋石（钱包总持有）。
            // 全为纯展示位：图标 + 数量角标，点击弹告知框，不可使用/丢弃/拖拽。
            AppendTownDisplays(result, occupied);

            // 2026-10-31：把「真实占用的格子数」记下来（装备按占格算，展示位按 1 格算）。
            // 角色页容量文案与「格子快满」引导都用它 —— 原来只数"有装备的格子"，
            // 背包被天赋石/碎片/道具占满时显示 0/16，判定也不准。
            int occupiedCells = 0;
            for (int y = 0; y < occupied.GetLength(1); y++)
                for (int x = 0; x < occupied.GetLength(0); x++)
                    if (occupied[x, y] && unlockedMask[x, y]) occupiedCells++;   // 预占的锁格不算占用
            LastOccupiedCells = occupiedCells;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[HeroVaultSystem] 收集角色页背包失败：" + e.Message);
            LastOccupiedCells = 0;
            return new List<BackpackGridVisual.ItemPlacement>();
        }
        // 铺格用全局 7×9 坐标；这里只挑出当前页、并把 y 换算成页内坐标（0..RowsPerPage-1），
        // 与 HeroVaultGrid 的页内 cell.gridY 对齐（FindCellRect 命中）。
        int pageStart = page * RowsPerPage;
        int pageEnd = pageStart + RowsPerPage;
        var pageResult = new List<BackpackGridVisual.ItemPlacement>();
        for (int i = 0; i < result.Count; i++)
        {
            var p = result[i];
            if (p.y < pageStart || p.y >= pageEnd) continue;
            p.y -= pageStart;
            pageResult.Add(p);
        }
        return pageResult;
    }

    /// <summary>
    /// 最近一次 <see cref="Collect"/> 铺完后真实占用的格子数（含装备占格 + 各展示位各 1 格）。
    /// 只给 UI 读（容量文案 / 快满引导），不写存档。
    /// </summary>
    public static int LastOccupiedCells { get; private set; }

    /// <summary>【2026-12-24 十连容量预检】当前随身仓库剩余可用格数（不写存档、不改显示）。
    /// 内部跑一次 Collect 刷新全局 LastOccupiedCells，再以全局已解锁格数 N 相减。</summary>
    public static int FreeCells()
    {
        Collect(0);
        return Mathf.Max(0, UnlockedSlots() - LastOccupiedCells);
    }

    /// <summary>展示位收集条目：先按获得顺序收集，再按需排序，最后统一铺格。</summary>
    struct DisplayEntry
    {
        /// <summary>类型组：0 本命碎片 / 1 职业徽记 / 2 招募卷轴 / 3 日志碎片 / 4 其他道具。</summary>
        public int category;
        /// <summary>组内稀有度（高 = 更稀有）；无稀有度概念的条目 = 0，排序时保持原相对顺序。</summary>
        public int rarityRank;
        public string name, info, fragHireId;
        public Sprite icon;
        public int count;
        /// <summary>【2027-01-01 v2】可消耗展示道具（经验书）的「使用」回调；null = 纯展示。</summary>
        public System.Action useAction;
    }

    /// <summary>
    /// 在角色页背包追加纯展示位（出战斗后也能看到战斗里获得的）：
    /// ① 城镇道具（局内道具结算转入 SaveData.townBagItems）② 日志碎片（存档总持有）
    /// ③ 天赋石 ④ 重生护符 ⑤ 职业徽记 ⑥ 招募卷轴。全部占 1×1，图标 + 数量角标，点开弹告知框。
    /// 【2026-10-24 主人拍板·两段式】先按**获得顺序**收集（同类先沾满前面的格子到 99，
    /// 再按获得顺序往后占格 —— 由收集顺序 + TryAddDisplay 的 99 分格天然保证）；
    /// SortByRarity=true（点「整理」）时改为**同类型聚拢、组内稀有度高的在前**，无稀有度保持原顺序。
    /// 容量 = rows × Columns，放不下整条放弃并 LogWarning（不静默吞，也不超框）。
    /// </summary>
    static void AppendTownDisplays(List<BackpackGridVisual.ItemPlacement> result, bool[,] occupied)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;

        var entries = new List<DisplayEntry>();

        // ① 城镇道具（字典迭代顺序 = 领取顺序；本命碎片（item_frag_）走主人的碎片预制体，谁的碎片用谁的头像）
        if (data.townBagItems != null)
        {
            foreach (var kv in data.townBagItems)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0) continue;
                var def = ItemDefs.Get(kv.Key);
                if (def == null)
                {
                    Debug.LogWarning("[HeroVaultSystem] 城镇道具不在 item_defs 表里，跳过：" + kv.Key);
                    continue;
                }
                bool isFrag = kv.Key.StartsWith(MercStarDefs.FragmentIdPrefix);
                // 【2026-12-27 主人拍板「诱饵要等史莱姆农场开放后才会出现这个道具」】农场未开放时
                // 旧存档里已持有的诱饵也不上架（数据保留在 townBagItems，农场一开自动显示），
                // 与 FarmBaitDrop.RollAndGrant / SlimeFarmEntryUI 同源 FeatureUnlock.SlimeFarmOpen。
                if (ItemNoticeText.IsFarmBait(kv.Key) && !FeatureUnlock.SlimeFarmOpen(data)) continue;
                // 【2027-01-01 v2 主人拍板】经验书 = 可消耗展示道具：点开告知框带「使 用」按钮
                //（走 LevelSystem.UseExpBook 单一出口，用完刷新角色页与格子数量）。
                bool isExpBook = kv.Key == LevelSystem.ExpBookItemId;
                System.Action useAction = isExpBook ? UseExpBookFromVault : (System.Action)null;
                // 2026-10-27 统一模板：说明 + 数量行（ItemNoticeText 唯一出口）
                // 【2026-12-27 主人拍板】诱饵写明「用于史莱姆农场放诱饵」，其余沿用道具表 desc
                string info = ItemNoticeText.Build(ItemNoticeText.DescForItem(kv.Key, def.desc), "持有", kv.Value);
                entries.Add(new DisplayEntry
                {
                    category = isFrag ? 0 : 4,
                    rarityRank = isFrag ? MercRarityRank(MercStarDefs.HireIdOfFragmentItem(kv.Key)) : 0,
                    name = def.name ?? kv.Key,
                    info = info,
                    icon = ItemDefs.LoadIcon(kv.Key),
                    count = kv.Value,
                    fragHireId = isFrag ? MercStarDefs.HireIdOfFragmentItem(kv.Key) : null,
                    useAction = useAction
                });
            }
        }

        // ② 日志碎片（存档总持有，点开看配方进度）
        var recipes = AdventureLogFragments.Recipes;
        if (recipes != null)
        {
            for (int i = 0; i < recipes.Length; i++)
            {
                var r = recipes[i];
                int have = AdventureLogFragments.GetCount(r.FragmentId);
                if (have <= 0) continue;
                entries.Add(new DisplayEntry
                {
                    category = 3,
                    rarityRank = 0,
                    name = AdventureLogFragments.DisplayName(r.FragmentId),
                    info = ItemNoticeText.Build(AdventureLogFragments.FormatRecipeLine(i), "持有", have),
                    icon = BackpackGridVisual.LogFragmentIcon(),
                    count = have
                });
            }
        }

        // ③ 天赋石（钱包总持有）
        long stones = ResourceWallet.Get(data, ResourceWallet.ResourceType.TalentPoint);
        if (stones > 0)
        {
            entries.Add(new DisplayEntry
            {
                category = 4,
                rarityRank = 0,
                name = "天赋石",
                // 【2026-12-27 主人拍板】只说用途 + Boss 关卡掉落，尽量简化（与战斗背包同口径）
                info = ItemNoticeText.Build(ItemNoticeText.TalentStoneDesc, "持有", stones),
                icon = CommonIconSprites.Load("icon_talent_stone"),
                count = (int)stones
            });
        }

        // ③-b 洗练石（钱包总持有；2026-12-27 主人拍板补齐三条来源：高品质装备拆解 / 关卡 / 史莱姆农场抽奖）
        long enchantStones = ResourceWallet.Get(data, ResourceWallet.ResourceType.EnchantStone);
        if (enchantStones > 0)
        {
            entries.Add(new DisplayEntry
            {
                category = 4,
                rarityRank = 1,
                name = "洗练石",
                info = ItemNoticeText.Build(ItemNoticeText.EnchantStoneDesc, "持有", enchantStones),
                icon = CommonIconSprites.Load("icon_weapon_enhance"),
                count = (int)enchantStones
            });
        }

        // 【2026-11-13 主人拍板「没有重生护符这个道具了」】原「④ 重生护符（当前持有）」展示位整段删除；
        // 道具表行已删、reviveCharms 载入即清零，城镇仓库不再有这一格。

        // ⑤ 职业徽记（佣兵升星材料；数据真源 = SaveData.mercGrowItems 的 badge:{职业key}:{档位}，
        //    升星扣费读写同仓；此处只做展示，键解析不出就 LogWarning 跳过（不静默吞））
        if (data.mercGrowItems != null)
        {
            foreach (var kv in data.mercGrowItems)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0) continue;
                if (!kv.Key.StartsWith("badge:")) continue;
                var parts = kv.Key.Substring(6).Split(':');
                if (parts.Length < 2 || string.IsNullOrEmpty(parts[0]))
                {
                    Debug.LogWarning("[HeroVaultSystem] 徽记键口径异常，跳过：" + kv.Key);
                    continue;
                }
                string jobKey = parts[0], tier = parts[1];
                string tierName = tier == "传奇" ? "高级" : tier == "稀有" ? "中级" : tier == "普通" ? "低级" : tier;
                entries.Add(new DisplayEntry
                {
                    category = 1,
                    rarityRank = tier == "传奇" ? 2 : tier == "稀有" ? 1 : 0,
                    name = jobKey + "·" + tierName + "徽记",
                    // 【2026-12-27 主人拍板】信息框写明是「佣兵徽记」；掉落来源补主线（第 2 章起精英关/Boss 关）
                    info = ItemNoticeText.Build("佣兵徽记，用于佣兵升星。\n徽记副本与主线掉落。", "持有", kv.Value),
                    // 图标路径与 MercGrowSprites.LoadBadge 同源：Icons/JobBadge/{jobKey}{档位}
                    icon = Resources.Load<Sprite>(ContentPaths.Icons.JobBadge + "/" + jobKey + tier),
                    count = kv.Value
                });
            }
        }

        // ⑥ 招募卷轴（存档独立字段 mercScrollCommon / mercScrollLegendary；
        //    酒馆招募：普通=金币、稀有=普通卷、传奇=高级卷，卷轴不抵扣金币；邮件补偿、里程商店、Boss 掉落可获得）
        if (data.mercScrollCommon > 0)
        {
            entries.Add(new DisplayEntry
            {
                category = 2,
                rarityRank = 0,
                name = "普通招募卷轴",
                info = ItemNoticeText.Build("用于酒馆普通卷招募。", "持有", data.mercScrollCommon),
                icon = ItemDefs.LoadIcon("item_scroll_merc_common"),
                count = data.mercScrollCommon
            });
        }
        if (data.mercScrollLegendary > 0)
        {
            var advIcon = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
            entries.Add(new DisplayEntry
            {
                category = 2,
                rarityRank = 1,
                name = "高级招募卷轴",
                info = ItemNoticeText.Build("用于酒馆高级卷招募。", "持有", data.mercScrollLegendary),
                icon = advIcon != null ? advIcon : ItemDefs.LoadIcon("item_scroll_merc_common"),
                count = data.mercScrollLegendary
            });
        }

        // 【2026-12-24 主人拍板「1 种类 2 品质」】整理态：第一关键字「种类」= category 升序聚拢成片
        // （0 本命碎片 / 1 职业徽记 / 2 招募卷轴 / 3 日志碎片 / 4 其他道具），
        // 第二关键字「品质」= rarityRank 降序；同种类同品质按下标决胜 = 稳定排序，保持获得顺序。
        // 默认态不排 = 纯获得顺序。
        if (SortByRarity && entries.Count > 1)
        {
            var order = new List<int>(entries.Count);
            for (int i = 0; i < entries.Count; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                if (entries[a].category != entries[b].category)
                    return entries[a].category - entries[b].category;
                if (entries[a].rarityRank != entries[b].rarityRank)
                    return entries[b].rarityRank - entries[a].rarityRank;
                return a - b;
            });
            var sorted = new List<DisplayEntry>(entries.Count);
            for (int i = 0; i < order.Count; i++) sorted.Add(entries[order[i]]);
            entries = sorted;
        }

        // 【2026-10-24 主人拍板·修「徽记/别的道具不显示」】单个展示位放不下**只跳过它自己**，
        // 绝不 return 挡后面的条目 —— 原来洛恩碎片要 11 格装不下就整条 return，
        // 排在后面的徽记/天赋石/卷轴全被掐死（仓库还有空格也铺不上去）。
        // 放不下的仍由 TryAddDisplay 内部 LogWarning（不静默吞），继续铺下一条。
        // 【2026-11-05 根治】收集层只传展示位类型语义，±5% 的像素倍率真源在
        // BackpackGridVisual.IconScaleByKind 一处；category 0..4 -> DisplayIconKind 1..5，None=0 保留给非展示位。
        foreach (var e in entries)
        {
            var kind = (BackpackGridVisual.DisplayIconKind)(e.category + 1);
            TryAddDisplay(result, occupied, e.name, e.info, e.icon, e.count, e.fragHireId, kind, e.useAction);
        }
    }

    /// <summary>本命碎片稀有度排序档（高 = 更稀有）：传奇 2 / 稀有 1 / 普通 0；识别不出按普通。</summary>
    static int MercRarityRank(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        if (!MercRosterDefs.TryGetByHireId(hireId, out var def)) return 0;
        switch (def.Rarity)
        {
            case MercRosterDefs.MercRarity.Legendary: return 2;
            case MercRosterDefs.MercRarity.Rare: return 1;
            default: return 0;
        }
    }

    /// <summary>
    /// 在已占用网格里找空格塞 1×1 展示位；满则 LogWarning 并返回 false。
    /// 【2026-10-24 主人拍板】一格最多 99，超了就**分格**：99 / 99 / … / 余数各占一格
    /// （例 250 → ×99 ×99 ×52 三格）。先数空格，装不下整条放弃——绝不摆一半冒充全量。
    /// 【类型不混排】分格优先找**同一行的连续空段**整段落下（同道具连成一片）；
    /// 没有整段（装备留了散洞）才退回逐格找洞，按扫描顺序尽量靠前。
    /// fragHireId 非空 = 本命碎片展示位，铺格时实例化主人的碎片预制体叠佣兵头像。
    /// </summary>
    static bool TryAddDisplay(List<BackpackGridVisual.ItemPlacement> result, bool[,] occupied,
        string name, string info, Sprite icon, int count, string fragHireId = null,
        BackpackGridVisual.DisplayIconKind iconKind = BackpackGridVisual.DisplayIconKind.None,
        System.Action useAction = null)
    {
        const int PerCellCap = 99;
        int remaining = Mathf.Max(1, count);
        int chunks = (remaining + PerCellCap - 1) / PerCellCap;

        int freeCells = 0;
        for (int y = 0; y < RowsMax; y++)
            for (int x = 0; x < Columns; x++)
                if (!occupied[x, y]) freeCells++;
        if (freeCells < chunks)
        {
            Debug.LogWarning("[HeroVaultSystem] 角色页背包已满，「" + name + "」要分 " + chunks +
                             " 格只空 " + freeCells + " 格，放弃展示");
            return false;
        }

        // 优先：同一行连续空段整段落下，分格绝不被别的类型插开
        if (chunks > 1 && TryFindRun(occupied, chunks, out int rx, out int ry))
        {
            for (int c = 0; c < chunks; c++)
            {
                int chunk = Mathf.Min(PerCellCap, remaining);
                remaining -= chunk;
                MarkOccupied(occupied, rx + c, ry, 1, 1, true);
                result.Add(new BackpackGridVisual.ItemPlacement
                {
                    x = rx + c, y = ry, w = 1, h = 1,
                    displayName = name, displayInfo = info, displayIcon = icon, displayCount = chunk,
                    displayFragHireId = fragHireId,
                    displayIconKind = iconKind,
                    displayUseAction = useAction
                });
            }
            return true;
        }

        // 退路：逐格找空位（散洞场景），同道具格子仍按扫描顺序连续领取
        for (int c = 0; c < chunks; c++)
        {
            int px = 0, py = 0;
            if (!TryFindSlot(occupied, 1, 1, out px, out py))
            {
                Debug.LogWarning("[HeroVaultSystem] 角色页背包已满，「" + name + "」没有空格可展示");
                return false;
            }
            MarkOccupied(occupied, px, py, 1, 1, true);
            int chunk = Mathf.Min(PerCellCap, remaining);
            remaining -= chunk;
            result.Add(new BackpackGridVisual.ItemPlacement
            {
                x = px, y = py, w = 1, h = 1,
                displayName = name, displayInfo = info, displayIcon = icon, displayCount = chunk,
                displayFragHireId = fragHireId,
                displayIconKind = iconKind,
                displayUseAction = useAction
            });
        }
        return true;
    }

    /// <summary>【2027-01-01 v2】角色页经验书「使 用」按钮：扣 1 本 → 直接加冒险经验（升级弹窗当场弹）。
    /// 成功后刷新角色页（格子数量角标/条目即时更新）+ toast；失败（没有书）toast 提示。</summary>
    static void UseExpBookFromVault()
    {
        bool ok = LevelSystem.UseExpBook();
        if (ok)
        {
            UIManager.Instance?.ShowToast("使用了经验书 +" + LevelSystem.ExpBookExpPerUnit + " 经验");
            CharacterUI.Instance?.RefreshAll();
        }
        else
        {
            UIManager.Instance?.ShowToast("没有可用的经验书", true);
        }
    }

    /// <summary>
    /// 找「同一行里 runLen 个连续空格」的整段位置（行优先扫描，取最靠前的）。
    /// 分格展示位用它保证同道具的格子横向连排；找不到返回 false。
    /// </summary>
    static bool TryFindRun(bool[,] occupied, int runLen, out int px, out int py)
    {
        px = 0;
        py = 0;
        if (runLen <= 1) return TryFindSlot(occupied, 1, 1, out px, out py);
        for (int y = 0; y < RowsMax; y++)
        {
            int run = 0;
            for (int x = 0; x < Columns; x++)
            {
                if (!occupied[x, y])
                {
                    run++;
                    if (run >= runLen)
                    {
                        px = x - runLen + 1;
                        py = y;
                        return true;
                    }
                }
                else run = 0;
            }
        }
        return false;
    }

    /// <summary>
    /// 行优先找第一个能放下 w × h 的空位（occupied 里已预占未解锁格，故只会在可放格里找）。
    /// 2026-12-24：多格装备必须整件落在**同一页**内（不跨页），否则 Collect 按页过滤时会被裁断。
    /// </summary>
    static bool TryFindSlot(bool[,] occupied, int w, int h, out int px, out int py)
    {
        px = 0;
        py = 0;
        int maxY = occupied.GetLength(1), maxX = occupied.GetLength(0);
        for (int y = 0; y + h <= maxY; y++)
        {
            if (h > 1 && y / RowsPerPage != (y + h - 1) / RowsPerPage) continue;  // 不跨页
            for (int x = 0; x + w <= maxX; x++)
            {
                if (!IsFree(occupied, x, y, w, h)) continue;
                px = x;
                py = y;
                return true;
            }
        }
        return false;
    }

    static bool IsFree(bool[,] occupied, int x, int y, int w, int h)
    {
        for (int dy = 0; dy < h; dy++)
        for (int dx = 0; dx < w; dx++)
            if (occupied[x + dx, y + dy]) return false;
        return true;
    }

    static void MarkOccupied(bool[,] occupied, int x, int y, int w, int h, bool flag)
    {
        for (int dy = 0; dy < h; dy++)
        for (int dx = 0; dx < w; dx++)
            occupied[x + dx, y + dy] = flag;
    }
}
