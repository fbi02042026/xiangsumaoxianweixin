using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 佣兵养成道具仓库：**职业徽记** + **本命碎片**（2026-09-18 新增）。
///
/// 存档口径（SaveData.mercGrowItems，List&lt;StringIntEntry&gt; 双写）：
///   徽记     badge:{职业key}:{档位}   例 badge:剑盾:传奇
///   本命碎片 frag:{hireId}            例 frag:H001
///
/// 来源：
///   徽记     关卡掉落（StageDropTable，见 stage_drop.csv）
///   本命碎片 **商店买重复佣兵转化**（MercGrowInventory.ConvertDuplicateMerc）—— 掉落表里不给
///
/// 消耗口径见 Docs/佣兵养成_随机化与抗性_2026-09-17.md §6（养成面板做的时候再接）。
/// </summary>
public static class MercGrowInventory
{
    public const string BadgePrefix = "badge:";
    public const string FragPrefix = "frag:";

    // 【2026-10-22 施工单 T3】旧 DUP_FRAG_*（8/20/50）已被 MercStarDefs.DupFragCount（10/5/1）替代，原常量删除。

    /// <summary>统一发碎片入口的结果：进城镇背包多少（碎片一律进背包，字典无上限、不存在邮件溢出）。</summary>
    public struct FragGrantResult
    {
        public int bagCount;
        public int Total => bagCount;
    }

    public static string BadgeId(string jobKey, string tier)
    {
        if (string.IsNullOrEmpty(jobKey)) return null;
        return BadgePrefix + jobKey + ":" + (string.IsNullOrEmpty(tier) ? "普通" : tier);
    }

    /// <summary>
    /// 徽记职业 key 全集（6 职业等权，key 与 MercGrowSprites.JobKey 返回值同套字符串）。
    /// 【2026-10-24 主人拍板】原 GrantBadgeDungeonDrops 内联数组提为公共真源，福利邮件（DevGiftMail）共用。
    /// </summary>
    public static readonly string[] BadgeJobKeys = { "剑盾", "狂战", "游侠", "法师", "牧师", "重武" };

    public static string FragmentId(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return null;
        return FragPrefix + hireId;
    }

    static Dictionary<string, int> Map(bool create = false)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return null;
        if (data.mercGrowItems == null)
        {
            if (!create) return null;
            data.mercGrowItems = new Dictionary<string, int>();
        }
        return data.mercGrowItems;
    }

    public static int Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0;
        var m = Map();
        int v;
        return m != null && m.TryGetValue(id, out v) ? v : 0;
    }

    public static int BadgeCount(string jobKey, string tier) => Get(BadgeId(jobKey, tier));

    public static int FragmentCount(string hireId) => Get(FragmentId(hireId));

    public static void Add(string id, int count)
    {
        if (string.IsNullOrEmpty(id) || count <= 0) return;
        var m = Map(true);
        if (m == null) return;
        int cur;
        m.TryGetValue(id, out cur);
        m[id] = cur + count;
    }

    public static bool TrySpend(string id, int count)
    {
        if (string.IsNullOrEmpty(id) || count <= 0) return false;
        if (Get(id) < count) return false;
        var m = Map();
        if (m == null) return false;
        m[id] = m[id] - count;
        if (m[id] <= 0) m.Remove(id);
        return true;
    }

    /// <summary>
    /// 关卡结算发放掉落：徽记 / 本命碎片 / 道具。
    /// 返回本次拿到的总个数（0 = 没掉，调用方可以不弹提示）。
    /// firstClear 传「本章是否首次通关」，用来触发徽记保底。
    /// monsterTypeBias 传本关主导怪物类型（null=不限制），供 stage_drop.csv 按类型分池。
    /// </summary>
    public static int GrantStageDrops(int gameChapter, string stageType, bool firstClear)
    {
        return GrantStageDrops(gameChapter, stageType, firstClear, null);
    }

    public static int GrantStageDrops(int gameChapter, string stageType, bool firstClear, string monsterTypeBias)
    {
        var drops = StageDropTable.RollDrops(gameChapter, stageType, firstClear, monsterTypeBias);
        if (drops == null || drops.Count <= 0) return 0;

        int total = 0;
        for (int i = 0; i < drops.Count; i++)
        {
            var d = drops[i];
            if (d.type == StageDropTable.DropType.Item)
            {
                // 道具进背包（jobKey 列复用为 itemId）
                var gb = BattleBagSystem.Instance;
                if (gb != null && gb.TryAddItemStack(d.id, d.count, out BattleBagSystem.BackpackItem placed, notify: false))
                    total += d.count;
            }
            else if (d.id != null && d.id.StartsWith(FragPrefix))
            {
                // 本命碎片：2026-10-22 起改走统一发碎片入口（背包优先→邮件），不再进 mercGrowItems
                GrantFragments(d.id.Substring(FragPrefix.Length), d.count, "stage-drop");
                total += d.count;
            }
            else
            {
                // Badge / 其余走本命养成仓库（id 已是 badge: 口径）
                Add(d.id, d.count);
                // 【2026-11-10 主人拍板「徽记 卷轴 礼物都要进奖励格」】主线掉的徽记也记一格（照徽记副本口径）
                var stats = BattleManager.Instance != null ? BattleManager.Instance.RunStats : null;
                if (stats != null)
                {
                    // id 口径 = badge:{职业key}:{档位}（如 badge:剑盾:传奇）；解析失败只影响记格，不影响上面的入账
                    var parts = d.id != null && d.id.StartsWith(BadgePrefix) ? d.id.Split(':') : null;
                    if (parts == null || parts.Length < 3)
                    {
                        Debug.LogError($"[MercGrow] 关卡掉落徽记奖励格：徽记 id 格式非法（{d.id}），该格不上（不静默）");
                    }
                    else
                    {
                        string jobKey = parts[1];
                        string tier = parts[2];
                        var rarity = tier == "传奇" ? MercRosterDefs.MercRarity.Legendary
                                   : tier == "稀有" ? MercRosterDefs.MercRarity.Rare
                                   : MercRosterDefs.MercRarity.Common;
                        stats.AddActivityReward(jobKey + "徽记", d.count, MercGrowSprites.LoadJobBadge(jobKey, rarity));
                    }
                }
                total += d.count;
            }
        }
        SaveSystem.Instance?.Save();
        Debug.Log($"[MercGrow] 关卡掉落 ch{gameChapter} {stageType} first={firstClear} → {total} 个（徽记/碎片/道具）");
        return total;
    }

    // ── 徽记副本发放（2026-10-23 主人拍板「活动副本一拆二」，施工单 T6/T8）──────────
    //
    // 【2026-12-27 起真源 = activity_drop.csv】档位概率 / 数量区间全在表里（mode=BadgeDungeon, key=难度，
    //   dropType=Badge, param=档位, rate=档位权重, countMin..countMax=数量区间）；本函数只负责查表掷骰与发放。
    //   原硬编码挡位：普通 90/10；困难 55/40/5；噩梦 25/60/15；数量 普通3~5 / 稀有2~4 / 传奇1~2（已迁入表）。
    // 🔴 只发徽记：不给金币、不给碎片、不给道具（金币本专属金币，徽记本专属徽记）。
    // 职业 key 与 MercGrowSprites.JobKey 同套字符串（badge:{职业key}:{档位}，档位 = 普通/稀有/传奇）。

    /// <summary>
    /// 徽记副本通关发放：随机一个职业（6 职业等权）→ 按难度掷档位 → 按档位区间随机数量，
    /// Add 进养成仓库 + 落盘 + Toast。返回本次发放个数（0 = 异常，调用方可以不弹）。
    /// </summary>
    public static int GrantBadgeDungeonDrops(int difficulty)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return 0;
        if (difficulty < 0 || difficulty > 2) difficulty = 0;   // 2026-10-23 拍板：越界按普通难度处理

        // 6 职业等权随机（真源 = BadgeJobKeys，2026-10-24 提为公共字段供 DevGiftMail 共用）
        string jobKey = BadgeJobKeys[Random.Range(0, BadgeJobKeys.Length)];

        // 档位 / 数量口径 = activity_drop.csv（mode=BadgeDungeon, key=难度, dropType=Badge；
        // param=档位 普通/稀有/传奇，rate=档位权重，countMin..countMax=数量区间）。
        // 【2026-12-27 主人「整理到数据表里 不要写死到代码里」】原先写死在这的 90/10、55/40/5、25/60/15 概率与 3~5/2~4/1~2 数量全部移入表。
        var tierRows = ActivityDropTable.FindAll(ActivityDropTable.ModeBadgeDungeon, difficulty.ToString(), ActivityDropTable.DropKind.Badge);
        var pick = ActivityDropTable.PickWeighted(tierRows);
        if (pick == null)
        {
            Debug.LogError("[MercGrow] 徽记副本掉落失败：activity_drop.csv 缺 BadgeDungeon 难度" + difficulty + " 的 Badge 行（缺真值不发，铁律 14）");
            return 0;
        }
        string tier = pick.param;
        int n = ActivityDropTable.RollCount(pick);
        if (n <= 0)
        {
            Debug.LogError("[MercGrow] 徽记副本掉落失败：activity_drop.csv 的 BadgeDungeon 难度" + difficulty + " 行数量为 0（缺真值不发，铁律 14）");
            return 0;
        }

        Add(BadgeId(jobKey, tier), n);
        SaveSystem.Instance?.Save();
        GlobalToastUI.Show("获得 " + jobKey + "徽记 ×" + n, true);   // 2026-10-23 拍板：掉落获得 force 弹（照 GrantStageDrops 风格）
        // 【2026-11-10 主人拍板「徽记 卷轴 礼物都要进奖励格」】按实际掷出的职业/档位取图，记一格
        var stats = BattleManager.Instance != null ? BattleManager.Instance.RunStats : null;
        if (stats != null)
        {
            var rarity = tier == "传奇" ? MercRosterDefs.MercRarity.Legendary
                       : tier == "稀有" ? MercRosterDefs.MercRarity.Rare
                       : MercRosterDefs.MercRarity.Common;
            stats.AddActivityReward(jobKey + "徽记", n, MercGrowSprites.LoadJobBadge(jobKey, rarity));
        }
        Debug.Log($"[MercGrow] 徽记副本掉落 难度{difficulty} → {jobKey}徽记({tier}) ×{n}");
        return n;
    }

    // ── 卷轴副本发放（2026-10-24 主人拍板「第三章通关开启 · 每周五 · 每次15体力 · 每日2次」）──────────
    //
    // 🔴 只发招募卷轴：不给金币、不给碎片、不给道具、不给装备（金币本专属金币、徽记本专属徽记、卷轴本专属卷轴）。
    // 【2026-12-27 起真源 = activity_drop.csv】（mode=ScrollDungeon, key=难度；dropType=ScrollCommon / ScrollLegendary，
    //   countMin..countMax=数量区间，没有该行 = 该难度不掉该卷）。原拍板口径 普通 普通3~5 / 困难 普通3~5+高级0~1 /
    //   噩梦 高级1~3 已原样迁入表。
    // （difficulty 越界按 0 处理，照 GrantBadgeDungeonDrops 口径。）

    /// <summary>
    /// 卷轴副本通关发放：按难度掉普通/高级招募卷轴（口径见 activity_drop.csv）。
    /// 加存档计数 + 落盘 + Toast。
    /// </summary>
    public static void GrantScrollDungeonDrops(int difficulty)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[MercGrow] 卷轴副本掉落失败：存档未就绪（缺真值不发，铁律 14）");
            return;
        }
        if (difficulty < 0 || difficulty > 2) difficulty = 0;   // 越界按普通难度处理（照徽记本口径）

        // 【2026-12-27 主人「整理到数据表里 不要写死到代码里」】普通/高级数量区间移入 activity_drop.csv
        //（mode=ScrollDungeon, key=难度；ScrollCommon / ScrollLegendary 行，没有该行 = 该难度不掉该卷）。
        int common = ActivityDropTable.Roll(ActivityDropTable.ModeScrollDungeon, difficulty.ToString(), ActivityDropTable.DropKind.ScrollCommon);
        int legendary = ActivityDropTable.Roll(ActivityDropTable.ModeScrollDungeon, difficulty.ToString(), ActivityDropTable.DropKind.ScrollLegendary);
        if (common <= 0 && legendary <= 0)
        {
            Debug.LogError("[MercGrow] 卷轴副本掉落失败：activity_drop.csv 缺 ScrollDungeon 难度" + difficulty + " 的卷轴行或数量为 0（缺真值不发，铁律 14）");
            return;
        }
        string msg;
        if (common > 0 && legendary > 0)
            msg = "获得 普通招募卷轴 ×" + common + "、高级招募卷轴 ×" + legendary;
        else if (legendary > 0)
            msg = "获得 高级招募卷轴 ×" + legendary;
        else
            msg = "获得 普通招募卷轴 ×" + common;

        if (common > 0) data.mercScrollCommon += common;
        if (legendary > 0) data.mercScrollLegendary += legendary;
        SaveSystem.Instance?.Save();
        GlobalToastUI.Show(msg, true);
        // 【2026-11-10 主人拍板「徽记 卷轴 礼物都要进奖励格」】普通/高级各记一格，图标照
        // HeroVaultSystem 持有列表同款口径（高级卷轴新图，缺图回落普通卷图）
        var stats = BattleManager.Instance != null ? BattleManager.Instance.RunStats : null;
        if (stats != null)
        {
            if (common > 0)
                stats.AddActivityReward("普通招募卷轴", common, ItemDefs.LoadIcon("item_scroll_merc_common"));
            if (legendary > 0)
            {
                var advIcon = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
                stats.AddActivityReward("高级招募卷轴", legendary,
                    advIcon != null ? advIcon : ItemDefs.LoadIcon("item_scroll_merc_common"));
            }
        }
        Debug.Log($"[MercGrow] 卷轴副本掉落 难度{difficulty} → 普通×{common} 高级×{legendary}");
    }

    // ── 礼物副本发放（2026-10-26 主人拍板「新加一个掉落礼物的活动副本周六开启」）──────────
    //
    // 🔴 只发好感礼物：不给金币、不给碎片、不给道具、不给装备（金币本专属金币、礼物本专属礼物）。
    // 【2026-12-27 起真源 = activity_drop.csv】（mode=GiftDungeon, key=难度, dropType=Gift；原 普通2/困难3/噩梦4 已迁入表）。
    // （difficulty 越界按 0 处理，照 GrantBadgeDungeonDrops 口径。）

    /// <summary>
    /// 礼物副本通关发放：按难度随机掉好感礼物（数量见 activity_drop.csv）。
    /// 发放/Toast/落盘全走 <c>MercFavorSystem.GrantRandomGifts</c> 唯一出口（一次结算一条 Toast）。
    /// </summary>
    public static void GrantGiftDungeonDrops(int difficulty)
    {
        if (difficulty < 0 || difficulty > 2) difficulty = 0;   // 越界按普通难度处理（照徽记/卷轴口径）
        // 【2026-12-27 主人「整理到数据表里 不要写死到代码里」】礼物数量移入 activity_drop.csv
        //（mode=GiftDungeon, key=难度, dropType=Gift；原先写死的 普通2/困难3/噩梦4）。
        int n = ActivityDropTable.Roll(ActivityDropTable.ModeGiftDungeon, difficulty.ToString(), ActivityDropTable.DropKind.Gift);
        if (n <= 0)
        {
            Debug.LogError("[MercGrow] 礼物副本掉落失败：activity_drop.csv 缺 GiftDungeon 难度" + difficulty + " 的 Gift 行或数量为 0（缺真值不发，铁律 14）");
            return;
        }
        // 礼物副本是「副本」来源：允许掉传奇（includeLegendary=true）；传奇只在副本 / 里程商店获得
        var granted = MercFavorSystem.GrantRandomGifts(n, true);
        // 【2026-11-10 主人拍板「徽记 卷轴 礼物都要进奖励格」】按实际掷出的礼物逐种记一格（同名合并）
        var stats = BattleManager.Instance != null ? BattleManager.Instance.RunStats : null;
        if (stats != null && granted != null)
        {
            foreach (var kv in granted)
            {
                if (!MercFavorDefs.TryGetGift(kv.Key, out var def))
                {
                    Debug.LogError($"[MercGrow] 礼物副本奖励格：礼物表查不到 {kv.Key}，该格不上（不静默）");
                    continue;
                }
                stats.AddActivityReward(def.Name, kv.Value, Resources.Load<Sprite>(def.IconPath));
            }
        }
        Debug.Log($"[MercGrow] 礼物副本掉落 难度{difficulty} → 礼物×{(granted != null ? n : 0)}");
    }

    /// <summary>该佣兵买重复能转多少本命碎片（UI 卡面显示用）。数值真源 = MercStarDefs（2026-10-22 拍板 10/5/1）。</summary>
    public static int DupFragCountOf(MercRosterDefs.Def def)
    {
        // Def 是 struct，不能判 null —— 用 HireId 空否判断是不是默认（无效）值
        if (string.IsNullOrEmpty(def.HireId)) return 0;
        return MercStarDefs.DupFragCount(def.Rarity);
    }

    // ── 统一发碎片入口（2026-10-22 施工单 T5）──────────────────────────────
    //
    // 🔴 红线：所有碎片来源（酒馆重复转化 / 每日登录 / 关卡掉落 / 旧存档迁移）只准走这一个
    //    入口，禁止各写各的。【2026-10-23 主人拍板】口径 = 一律进战斗外背包（townBagItems，
    //    无容量上限），碎片不许作废；旧存档 frag:{hireId} 迁移也走这里。

    /// <summary>
    /// 发佣兵本命碎片（唯一入口）。【2026-10-23 主人拍板】碎片一律进<b>战斗外背包</b>
    /// （SaveData.townBagItems，角色页可见）——不再进局内战斗背包、不再走邮件溢出
    /// （城镇背包是字典无容量上限，不存在装不下）。升星（MercStarSystem）读写同仓，不再断链。
    /// hireId 非法或 item_defs.csv 缺对应碎片行时 fail closed（LogError 带路径，不发不吞）。
    /// </summary>
    public static FragGrantResult GrantFragments(string hireId, int amount, string reason)
    {
        var r = new FragGrantResult();
        if (string.IsNullOrEmpty(hireId) || amount <= 0) return r;
        if (!MercRosterDefs.TryGetByHireId(hireId, out var def))
        {
            Debug.LogError($"[MercGrow] 发碎片失败：花名册查不到 {hireId}（reason={reason}），本次碎片未发放");
            return r;
        }
        string itemId = MercStarDefs.FragmentItemId(hireId);
        if (ItemDefs.Get(itemId) == null)
        {
            Debug.LogError($"[MercGrow] 发碎片失败：item_defs.csv 缺行 {itemId}（reason={reason}）——请补表并 Cook，本次碎片未发放");
            return r;
        }

        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError($"[MercGrow] 发碎片失败：存档未就绪（reason={reason}），本次碎片未发放");
            return r;
        }
        data.TownBagAdd(itemId, amount);
        r.bagCount = amount;
        SaveSystem.Instance?.Save();
        // 【2026-11-08】碎片到账即重算「有佣兵能升星」入口红点（唯一出口 MercStarRedDot.Refresh），
        // 覆盖战斗掉落 / 酒馆重复招募 / 邮件 / 每日登录等所有发放路径，不用等回城或重进酒馆页。
        MercStarRedDot.Refresh();
        // 【2026-11-01 主人拍板】提示里的道具名用 item_defs 真名（如「塔克碎片」），不再写「塔克·重盾的本命碎片」；
        // 查不到道具名才回退花名册旧文案（防御，正常配表都能查到）。
        var itemDef = ItemDefs.Get(itemId);
        string itemName = itemDef != null && !string.IsNullOrEmpty(itemDef.name)
            ? itemDef.name
            : def.Name + "的本命碎片";
        // 【2026-11-24 主人拍板「本命碎片也按奖励发放」】只记关卡掉落（stage-drop）；
        // 酒馆重复 / 邮件 / 登录 / 迁移等城镇来源不混进战斗奖励格。
        if (reason == "stage-drop")
        {
            var battleStats = BattleManager.Instance != null ? BattleManager.Instance.RunStats : null;
            if (battleStats != null)
                battleStats.AddActivityReward(itemName, amount, MercGrowSprites.LoadFragmentBase(def.Rarity));
        }
        UIManager.Instance?.ShowToast($"获得 {itemName} ×{amount}", true);   // 2026-10-06 主人拍板：物品获得 force 弹
        Debug.Log($"[MercGrow] 发碎片 {def.Name}({hireId}) ×{amount} → 城镇背包（reason={reason}）");
        return r;
    }

    /// <summary>
    /// 买重复佣兵 → 转本命碎片（2026-10-22 新口径：走统一发碎片入口，一律进城镇背包；满星不给，调用方先拦）。
    /// 在 TavernUnlockUI.TryUnlock 里命中「已解锁」时调用。
    /// </summary>
    public static FragGrantResult ConvertDuplicateMerc(MercRosterDefs.Def def)
    {
        int n = DupFragCountOf(def);
        if (n <= 0) return default;
        return GrantFragments(def.HireId, n, "tavern-duplicate");
    }

    /// <summary>
    /// 旧存档迁移（2026-10-22 施工单 T6）：mercGrowItems 里的 frag:{hireId} 存量一次性换算成
    /// 城镇背包碎片（不进邮件）；badge: 徽记条目不动。迁移标记 = SaveData.mercFragMigrated（防重复执行）。
    /// 进城镇后调（TownSceneBootstrap），此时背包系统已就绪、碎片能真正落格。
    /// </summary>
    public static void MigrateLegacyFragmentsToBag()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.mercFragMigrated) return;

        var items = data.mercGrowItems;
        int migrated = 0;
        if (items != null && items.Count > 0)
        {
            // 先收集再删，避免遍历中改字典
            var legacy = new List<KeyValuePair<string, int>>();
            foreach (var kv in items)
            {
                if (kv.Key == null || !kv.Key.StartsWith(FragPrefix)) continue;
                if (kv.Value <= 0) continue;
                legacy.Add(new KeyValuePair<string, int>(kv.Key.Substring(FragPrefix.Length), kv.Value));
            }
            foreach (var kv in legacy)
            {
                var r = GrantFragments(kv.Key, kv.Value, "legacy-migrate");
                migrated += r.bagCount;
                items.Remove(FragPrefix + kv.Key);
            }
        }
        data.mercFragMigrated = true;   // 只跑一次：即使本次一条存量都没有也置位
        SaveSystem.Instance.Save();
        if (migrated > 0)
            Debug.Log($"[MercGrow] 旧存档碎片迁移完成：入包 {migrated}（标记 mercFragMigrated=true）");
        else
            Debug.Log("[MercGrow] 旧存档碎片迁移：无 frag: 存量，仅置迁移标记");
    }
}
